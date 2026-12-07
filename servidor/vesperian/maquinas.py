"""Cria e controla as VMs do VirtualBox onde os agentes trabalham.

Tudo pelo VBoxManage: cria a VM, instala o Windows sem ninguém clicar (instalação desatendida do VirtualBox) e, no
fim da instalação, a VM baixa o agente deste servidor e já entra conectada.
"""
import asyncio
import os
import secrets
import shutil
import time
from dataclasses import dataclass, field
from pathlib import Path

import httpx

ISO_PADRAO = "https://go.microsoft.com/fwlink/?linkid=2289301&clcid=0x416&culture=pt-br&country=br"
ENDERECO_DO_COMPUTADOR = "10.0.2.2"   # como a VM (rede NAT do VirtualBox) enxerga o computador


def achar_vboxmanage() -> str | None:
    candidatos = [shutil.which("VBoxManage") or "", shutil.which("vboxmanage") or ""]
    for base in (os.environ.get("ProgramFiles", r"C:\Program Files"), os.environ.get("VBOX_MSI_INSTALL_PATH", "")):
        if base:
            candidatos.append(str(Path(base) / "Oracle" / "VirtualBox" / "VBoxManage.exe"))
            candidatos.append(str(Path(base) / "VBoxManage.exe"))
    return next((c for c in candidatos if c and Path(c).is_file()), None)


@dataclass
class Criacao:
    nome: str
    etapa: str = "começando"
    log: list[str] = field(default_factory=list)
    terminou: bool = False
    erro: str | None = None

    def anotar(self, texto: str) -> None:
        self.etapa = texto
        self.log.append(time.strftime("%H:%M:%S ") + texto)


class Maquinas:
    def __init__(self, pasta: Path, agentes, porta: int):
        self.pasta = pasta / "vms"
        self.pasta.mkdir(parents=True, exist_ok=True)
        self.agentes = agentes
        self.porta = porta
        self.criacoes: dict[str, Criacao] = {}
        self._convites: dict[str, dict] = {}

    # informações

    def situacao(self) -> dict:
        vbox = achar_vboxmanage()
        return {"virtualbox": bool(vbox), "iso_baixada": (self.pasta / "windows.iso").exists(),
                "criacoes": {n: vars(c) for n, c in self.criacoes.items()}}

    async def _vbox(self, *args: str, aceitar_erro: bool = False) -> str:
        vbox = achar_vboxmanage()
        if not vbox:
            raise RuntimeError("VirtualBox não encontrado. Instale pelo site virtualbox.org e tente de novo.")
        proc = await asyncio.create_subprocess_exec(vbox, *args, stdout=asyncio.subprocess.PIPE,
                                                    stderr=asyncio.subprocess.STDOUT)
        saida, _ = await proc.communicate()
        texto = saida.decode(errors="replace")
        if proc.returncode != 0 and not aceitar_erro:
            raise RuntimeError(f"VBoxManage {args[0]} falhou: {texto.strip()[-400:]}")
        return texto

    async def listar(self) -> list[dict]:
        if not achar_vboxmanage():
            return []
        todas = await self._vbox("list", "vms")
        ligadas = await self._vbox("list", "runningvms")
        vms = []
        for linha in todas.splitlines():
            if linha.startswith('"vesperian-'):
                nome = linha.split('"')[1]
                vms.append({"nome": nome, "ligada": f'"{nome}"' in ligadas})
        return vms

    # criar

    def criar(self, nome: str, iso: str = "", memoria_mb: int = 4096, cpus: int = 2, disco_gb: int = 64) -> str:
        nome = "vesperian-" + "".join(c for c in nome.lower() if c.isalnum() or c == "-")[:30]
        if nome in self.criacoes and not self.criacoes[nome].terminou:
            raise ValueError("Essa VM já está sendo criada.")
        c = Criacao(nome)
        self.criacoes[nome] = c
        asyncio.get_running_loop().create_task(self._criar(c, iso, memoria_mb, cpus, disco_gb))
        return nome

    async def _baixar_iso(self, c: Criacao) -> Path:
        destino = self.pasta / "windows.iso"
        if destino.exists():
            return destino
        c.anotar("baixando o Windows 11 de avaliação da Microsoft (uns 5 GB, pode demorar)")
        parcial = destino.with_suffix(".parcial")
        async with httpx.AsyncClient(follow_redirects=True, timeout=None) as cliente:
            async with cliente.stream("GET", ISO_PADRAO) as r:
                r.raise_for_status()
                total = int(r.headers.get("content-length") or 0)
                feito, ultimo = 0, 0.0
                with open(parcial, "wb") as f:
                    async for pedaco in r.aiter_bytes(1024 * 1024):
                        f.write(pedaco)
                        feito += len(pedaco)
                        if total and time.time() - ultimo > 5:
                            ultimo = time.time()
                            c.etapa = f"baixando o Windows: {feito * 100 // total}%"
        parcial.replace(destino)
        return destino

    async def _criar(self, c: Criacao, iso: str, memoria_mb: int, cpus: int, disco_gb: int) -> None:
        try:
            imagem = Path(iso) if iso else await self._baixar_iso(c)
            if not imagem.is_file():
                raise RuntimeError(f"Arquivo ISO não encontrado: {imagem}")
            id_agente, passe = self.agentes.criar(c.nome.removeprefix("vesperian-"))
            self.agentes.banco.executar("update agente set vm = ? where id = ?", (c.nome, id_agente))
            convite = secrets.token_urlsafe(24)
            senha = secrets.token_urlsafe(12)
            self._convites[convite] = {"passe": passe, "senha": senha, "validade": time.time() + 6 * 3600}

            pasta_vm = self.pasta / c.nome
            disco = pasta_vm / f"{c.nome}.vdi"
            c.anotar("criando a VM")
            await self._vbox("createvm", "--name", c.nome, "--ostype", "Windows11_64", "--register",
                             "--basefolder", str(self.pasta))
            await self._vbox("modifyvm", c.nome, "--memory", str(memoria_mb), "--cpus", str(cpus), "--firmware", "efi",
                             "--tpm-type", "2.0", "--graphicscontroller", "vboxsvga", "--vram", "128", "--nic1", "nat",
                             "--audio-driver", "none", "--clipboard-mode", "disabled", "--drag-and-drop", "disabled")
            await self._vbox("createmedium", "disk", "--filename", str(disco), "--size", str(disco_gb * 1024))
            await self._vbox("storagectl", c.nome, "--name", "SATA", "--add", "sata", "--controller", "IntelAhci")
            await self._vbox("storageattach", c.nome, "--storagectl", "SATA", "--port", "0", "--device", "0",
                             "--type", "hdd", "--medium", str(disco))

            url = f"http://{ENDERECO_DO_COMPUTADOR}:{self.porta}/instalar/{convite}.ps1"
            pos = (f'powershell -NoProfile -ExecutionPolicy Bypass -Command "iex (iwr -UseBasicParsing {url}).Content"')
            c.anotar("preparando a instalação automática do Windows")
            await self._vbox("unattended", "install", c.nome, f"--iso={imagem}", "--user=vesperian",
                             f"--password={senha}", "--full-user-name=Vesperian", "--locale=pt_BR", "--country=BR",
                             "--time-zone=E. South America Standard Time", "--install-additions",
                             f"--post-install-command={pos}", "--start-vm=headless")
            c.anotar("instalando o Windows na VM (uns 30 a 60 minutos). O agente aparece sozinho em Agentes no fim.")
            while time.time() < self._convites[convite]["validade"]:
                if self.agentes.no_ar(id_agente):
                    c.anotar("pronta: o agente da VM está conectado")
                    break
                await asyncio.sleep(20)
            else:
                raise RuntimeError("A VM não conectou em 6 horas. Abra a VM no VirtualBox para ver o que aconteceu.")
        except Exception as e:
            c.erro = str(e)
            c.anotar("erro: " + str(e))
        finally:
            c.terminou = True

    # ligar, desligar, apagar

    async def ligar(self, nome: str, com_janela: bool = False) -> None:
        await self._vbox("startvm", nome, "--type", "gui" if com_janela else "headless")

    async def desligar(self, nome: str) -> None:
        await self._vbox("controlvm", nome, "acpipowerbutton")

    async def apagar(self, nome: str) -> None:
        await self._vbox("controlvm", nome, "poweroff", aceitar_erro=True)
        await asyncio.sleep(2)
        await self._vbox("unregistervm", nome, "--delete")

    # o que a VM baixa no fim da instalação

    def script_de_instalacao(self, convite: str) -> str | None:
        dados = self._convites.get(convite)
        if not dados or time.time() > dados["validade"]:
            return None
        base = f"http://{ENDERECO_DO_COMPUTADOR}:{self.porta}"
        return SCRIPT_DA_VM.format(base=base, passe=dados["passe"], senha=dados["senha"])


SCRIPT_DA_VM = r"""
$ErrorActionPreference = 'Stop'
$pasta = 'C:\Vesperian'
New-Item -ItemType Directory -Force $pasta | Out-Null
New-Item -ItemType Directory -Force 'C:\VesperianEntregas' | Out-Null
Invoke-WebRequest -UseBasicParsing '{base}/baixar/VesperianAgent.exe' -OutFile "$pasta\VesperianAgent.exe"

# Entra sozinho na conta da VM ao ligar (a VM é só do agente).
$w = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $w AutoAdminLogon '1'
Set-ItemProperty $w DefaultUserName 'vesperian'
Set-ItemProperty $w DefaultPassword '{senha}'

# Tela e PC sempre ligados.
powercfg /change monitor-timeout-ac 0
powercfg /change standby-timeout-ac 0

# Na primeira entrada o agente guarda o passe (cifrado para a conta da VM) e o arquivo é apagado.
Set-Content "$pasta\primeiro.txt" '{passe}'
$iniciar = @'
$p = 'C:\Vesperian'
if (Test-Path "$p\primeiro.txt") {{
    Get-Content "$p\primeiro.txt" | & "$p\VesperianAgent.exe" /servidor:{base} /passe:- /entregas:C:\VesperianEntregas /so-configurar | Out-Null
    Remove-Item "$p\primeiro.txt" -Force
}}
Start-Process "$p\VesperianAgent.exe"
'@
Set-Content "$pasta\iniciar.ps1" $iniciar
$acao = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File $pasta\iniciar.ps1"
$gatilho = New-ScheduledTaskTrigger -AtLogOn -User 'vesperian'
Register-ScheduledTask -TaskName 'Vesperian' -Action $acao -Trigger $gatilho -RunLevel Limited -User 'vesperian' -Force | Out-Null
Restart-Computer -Force
"""

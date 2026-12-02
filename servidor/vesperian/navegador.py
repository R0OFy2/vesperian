"""Navegador Chrome controlado pelo protocolo de depuração (CDP), sem dependência além de websockets."""
import asyncio
import ipaddress
import itertools
import json
import os
import re
import shutil
import tempfile
from pathlib import Path
from urllib.parse import urlparse

import httpx
import websockets

from .ferramentas import COMUNS, DO_NAVEGADOR, PrecisaDePermissao, acao_seria

LARGURA, ALTURA = 1366, 800

CAMINHOS = [
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser", "/opt/pw-browsers/chromium",
]

TECLAS = {
    "enter": ("Enter", 13, "\r"), "tab": ("Tab", 9, ""), "esc": ("Escape", 27, ""), "escape": ("Escape", 27, ""),
    "backspace": ("Backspace", 8, ""), "delete": ("Delete", 46, ""), "up": ("ArrowUp", 38, ""),
    "down": ("ArrowDown", 40, ""), "left": ("ArrowLeft", 37, ""), "right": ("ArrowRight", 39, ""),
    "home": ("Home", 36, ""), "end": ("End", 35, ""), "pageup": ("PageUp", 33, ""), "pagedown": ("PageDown", 34, ""),
    "space": (" ", 32, " "), "f5": ("F5", 116, ""), "minus": ("-", 189, ""), "plus": ("+", 187, ""),
}
MODIFICADORES = {"alt": 1, "ctrl": 2, "control": 2, "meta": 4, "shift": 8}

LER_PAGINA = r"""
(() => {
  const vis = e => { const r = e.getBoundingClientRect(); return r.width > 2 && r.height > 2 && r.bottom > 0 && r.top < innerHeight; };
  const itens = [];
  for (const e of document.querySelectorAll('a,button,input,select,textarea,[role=button],[role=link],[onclick],summary,label')) {
    if (!vis(e) || itens.length >= 120) continue;
    const r = e.getBoundingClientRect();
    const senha = e.type === 'password';
    let t = (e.innerText || e.value || e.placeholder || e.getAttribute('aria-label') || e.title || '').trim().slice(0, 80);
    if (senha) t = '(campo de senha)';
    itens.push(`${e.tagName.toLowerCase()}${e.type ? '[' + e.type + ']' : ''} "${t}" em (${Math.round(r.x + r.width / 2)},${Math.round(r.y + r.height / 2)})`);
  }
  const captcha = !!document.querySelector('iframe[src*="recaptcha"],iframe[src*="hcaptcha"],iframe[src*="turnstile"],.g-recaptcha,.h-captcha');
  return JSON.stringify({titulo: document.title, endereco: location.href, captcha,
    texto: document.body ? document.body.innerText.slice(0, 6000) : '', itens});
})()
"""

NO_PONTO = r"""
((x, y) => { const e = document.elementFromPoint(x, y); if (!e) return '';
  const a = e.closest('a,button,input,[role=button]') || e;
  return (a.innerText || a.value || a.getAttribute('aria-label') || '').trim().slice(0, 80); })(%d, %d)
"""

FOCO_EM_SENHA = "document.activeElement && document.activeElement.type === 'password'"


def achar_chrome(preferido: str = "") -> str | None:
    for c in [preferido] + CAMINHOS + [shutil.which(n) or "" for n in ("chrome", "google-chrome", "chromium", "msedge")]:
        if c and Path(c).is_file():
            return c
    pw = Path("/opt/pw-browsers")
    if pw.is_dir():
        for p in sorted(pw.glob("chromium-*/chrome-linux*/chrome")):
            return str(p)
    return None


def endereco_permitido(url: str) -> str | None:
    """Devolve o motivo da recusa, ou None. Nada de arquivos locais nem da rede interna (protege o próprio servidor)."""
    p = urlparse(url)
    if p.scheme not in ("http", "https"):
        return "Só endereços http e https."
    host = (p.hostname or "").lower()
    if not host or host == "localhost" or host.endswith(".local"):
        return "Endereços da própria máquina ou da rede local não são abertos."
    try:
        ip = ipaddress.ip_address(host)
        if ip.is_private or ip.is_loopback or ip.is_link_local or ip.is_reserved:
            return "Endereços da rede local não são abertos."
    except ValueError:
        pass
    return None


class Navegador:
    def __init__(self, caminho: str, pasta_perfil: Path):
        self.caminho = caminho
        self.pasta = pasta_perfil
        self._proc = None
        self._ws = None
        self._ids = itertools.count(1)
        self._esperando: dict[int, asyncio.Future] = {}
        self._leitor = None

    async def abrir(self) -> None:
        self.pasta.mkdir(parents=True, exist_ok=True)
        self._proc = await asyncio.create_subprocess_exec(
            self.caminho, "--headless=new", "--remote-debugging-port=0", f"--user-data-dir={self.pasta}",
            f"--window-size={LARGURA},{ALTURA}", "--no-first-run", "--no-default-browser-check",
            *(["--no-sandbox"] if os.name != "nt" and os.geteuid() == 0 else []), "about:blank",
            stdout=asyncio.subprocess.DEVNULL, stderr=asyncio.subprocess.PIPE)
        porta = None
        while porta is None:
            linha = await asyncio.wait_for(self._proc.stderr.readline(), 30)
            if not linha:
                raise RuntimeError("O Chrome fechou ao abrir.")
            m = re.search(rb"ws://127\.0\.0\.1:(\d+)/", linha)
            if m:
                porta = int(m.group(1))
        async with httpx.AsyncClient() as c:
            alvos = (await c.get(f"http://127.0.0.1:{porta}/json/list")).json()
        pagina = next(a for a in alvos if a.get("type") == "page")
        self._ws = await websockets.connect(pagina["webSocketDebuggerUrl"], max_size=50 * 1024 * 1024)
        self._leitor = asyncio.get_running_loop().create_task(self._ler())
        await self.cdp("Page.enable")
        await self.cdp("Emulation.setDeviceMetricsOverride", width=LARGURA, height=ALTURA, deviceScaleFactor=1, mobile=False)

    async def _ler(self) -> None:
        try:
            async for msg in self._ws:
                d = json.loads(msg)
                f = self._esperando.pop(d.get("id"), None)
                if f and not f.done():
                    f.set_result(d)
        except websockets.ConnectionClosed:
            pass

    async def cdp(self, metodo: str, **params) -> dict:
        id_ = next(self._ids)
        f = asyncio.get_running_loop().create_future()
        self._esperando[id_] = f
        await self._ws.send(json.dumps({"id": id_, "method": metodo, "params": params}))
        d = await asyncio.wait_for(f, 60)
        if "error" in d:
            raise RuntimeError(d["error"].get("message", "erro do Chrome"))
        return d.get("result", {})

    async def avaliar(self, js: str):
        r = await self.cdp("Runtime.evaluate", expression=js, returnByValue=True)
        return (r.get("result") or {}).get("value")

    async def fechar(self) -> None:
        if self._leitor:
            self._leitor.cancel()
        if self._ws:
            await self._ws.close()
        if self._proc and self._proc.returncode is None:
            self._proc.terminate()
            try:
                await asyncio.wait_for(self._proc.wait(), 10)
            except asyncio.TimeoutError:
                self._proc.kill()
        shutil.rmtree(self.pasta, ignore_errors=True)


class MesaDoNavegador:
    def __init__(self, navegador: Navegador):
        self.nav = navegador
        self.ultimo_alvo = ""

    def ferramentas(self):
        return COMUNS + DO_NAVEGADOR

    async def fechar(self) -> None:
        await self.nav.fechar()

    async def _estado(self) -> str:
        titulo = await self.nav.avaliar("document.title") or ""
        url = await self.nav.avaliar("location.href") or ""
        return f"Página: \"{titulo}\" ({url})."

    async def foto(self):
        await asyncio.sleep(0.4)
        r = await self.nav.cdp("Page.captureScreenshot", format="jpeg", quality=70)
        return await self._estado(), {"mime": "image/jpeg", "dados": r["data"]}

    async def _mouse(self, tipo: str, x: int, y: int, **extra) -> None:
        await self.nav.cdp("Input.dispatchMouseEvent", type=tipo, x=x, y=y, **extra)

    async def _tecla(self, combinacao: str) -> None:
        partes = combinacao.lower().replace(" ", "").split("+")
        mods = sum(MODIFICADORES.get(p, 0) for p in partes[:-1])
        chave = partes[-1]
        nome, codigo, texto = TECLAS.get(chave, (chave.upper() if len(chave) == 1 else chave, ord(chave.upper()[0]), chave if len(chave) == 1 and not mods else ""))
        base = {"key": nome, "windowsVirtualKeyCode": codigo, "modifiers": mods}
        await self.nav.cdp("Input.dispatchKeyEvent", type="keyDown", text=texto, **base)
        await self.nav.cdp("Input.dispatchKeyEvent", type="keyUp", **base)

    async def executar(self, nome: str, a: dict, modo_seguro: bool, permitido: bool):
        if nome == "ir_para":
            url = str(a["endereco"]).strip()
            if not re.match(r"^[a-z]+://", url):
                url = "https://" + url
            motivo = endereco_permitido(url)
            if motivo:
                return "Erro: " + motivo, False
            await self.nav.cdp("Page.navigate", url=url)
            await asyncio.sleep(1.5)
            return await self._estado(), True
        if nome == "voltar":
            await self.nav.avaliar("history.back()")
            await asyncio.sleep(1)
            return await self._estado(), True
        if nome == "ler_pagina":
            d = json.loads(await self.nav.avaliar(LER_PAGINA))
            aviso = "\nATENÇÃO: a página tem captcha. Use pedir_ajuda." if d["captcha"] else ""
            return (f"Página \"{d['titulo']}\" ({d['endereco']}){aviso}\nElementos:\n" + "\n".join(d["itens"])
                    + "\n\nTexto:\n" + d["texto"]), False
        if nome == "clicar":
            x, y = int(a["x"]), int(a["y"])
            self.ultimo_alvo = await self.nav.avaliar(NO_PONTO % (x, y)) or ""
            if modo_seguro and not permitido and acao_seria(self.ultimo_alvo):
                raise PrecisaDePermissao(f"clicar em \"{self.ultimo_alvo}\"")
            botao = {"direito": "right", "meio": "middle"}.get(a.get("botao"), "left")
            vezes = int(a.get("vezes") or 1)
            await self._mouse("mouseMoved", x, y)
            for i in range(1, vezes + 1):
                await self._mouse("mousePressed", x, y, button=botao, clickCount=i)
                await self._mouse("mouseReleased", x, y, button=botao, clickCount=i)
            return await self._estado(), True
        if nome == "digitar":
            if await self.nav.avaliar(FOCO_EM_SENHA):
                return "Erro: O foco está num campo de senha: só a pessoa digita senha. Use pedir_ajuda.", False
            await self.nav.cdp("Input.insertText", text=str(a["texto"])[:2000])
            return await self._estado(), True
        if nome == "tecla":
            for _ in range(max(1, min(100, int(a.get("repetir") or 1)))):
                await self._tecla(str(a["teclas"]))
            return await self._estado(), True
        if nome == "rolar":
            await self._mouse("mouseWheel", int(a["x"]), int(a["y"]), deltaX=0, deltaY=int(a["passos"]) * 120)
            return await self._estado(), True
        if nome == "arrastar":
            await self._mouse("mouseMoved", int(a["x1"]), int(a["y1"]))
            await self._mouse("mousePressed", int(a["x1"]), int(a["y1"]), button="left", clickCount=1)
            await self._mouse("mouseMoved", int(a["x2"]), int(a["y2"]), button="left")
            await self._mouse("mouseReleased", int(a["x2"]), int(a["y2"]), button="left", clickCount=1)
            return await self._estado(), True
        if nome == "esperar":
            await asyncio.sleep(max(0.5, min(15, float(a.get("segundos") or 2))))
            return await self._estado(), True
        return f"Ferramenta desconhecida: {nome}", False


def fabrica(pasta_de_dados: Path, chrome_preferido: str = ""):
    async def criar(tarefa_id: str) -> MesaDoNavegador:
        caminho = achar_chrome(chrome_preferido)
        if not caminho:
            raise RuntimeError("Chrome não encontrado. Instale o Google Chrome ou informe o caminho nas Configurações.")
        nav = Navegador(caminho, Path(tempfile.mkdtemp(prefix="vesperian-", dir=pasta_de_dados)))
        await nav.abrir()
        return MesaDoNavegador(nav)
    return criar

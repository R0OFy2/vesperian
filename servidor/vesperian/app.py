import base64
import hmac
import os
import sys
from pathlib import Path

from fastapi import Depends, FastAPI, HTTPException, Request, Response
from fastapi.responses import FileResponse, PlainTextResponse
from fastapi.staticfiles import StaticFiles
from pydantic import BaseModel

from . import __version__
from . import config as configuracao
from .agentes import Agentes
from .aprendizado import Aprendizado
from .banco import Banco
from .llm import LLM, PRESETS, ErroDaLLM
from .maquinas import Maquinas
from .navegador import fabrica as fabrica_do_navegador
from .tarefas import Tarefas

WEB = Path(__file__).parent / "web"


def caminho_do_agente() -> Path | None:
    candidatos = [os.environ.get("VESPERIAN_AGENTE", "")]
    base = Path(sys.executable).parent if getattr(sys, "frozen", False) else Path(__file__).resolve().parents[2]
    candidatos += [str(base / "agente" / "VesperianAgent.exe"), str(base / "agente-windows" / "VesperianAgent.exe")]
    return next((Path(c) for c in candidatos if c and Path(c).is_file()), None)


class NovaTarefa(BaseModel):
    modo: str = "direto"
    pedido: str
    agente_id: str | None = None


class NovoAgente(BaseModel):
    nome: str


class NovaMaquina(BaseModel):
    nome: str
    iso: str = ""
    memoria_mb: int = 4096
    cpus: int = 2


class Mapa(BaseModel):
    texto: str


class Texto(BaseModel):
    texto: str = ""


def criar_app(pasta: Path | None = None, porta: int = 8765, fabrica_llm=None) -> FastAPI:
    pasta = pasta or configuracao.pasta_de_dados()
    banco = Banco(pasta / "vesperian.db")
    agentes = Agentes(banco)
    aprendizado = Aprendizado(banco)
    cfg_inicial = configuracao.carregar()
    tarefas = Tarefas(banco, agentes, aprendizado, fabrica_llm=fabrica_llm,
                      fabrica_navegador=fabrica_do_navegador(pasta, cfg_inicial.chrome))
    maquinas = Maquinas(pasta, agentes, porta)
    tarefas.ao_ligar()
    app = FastAPI(title="Vesperian", version=__version__, docs_url=None, redoc_url=None)
    app.state.tarefas, app.state.agentes, app.state.banco = tarefas, agentes, banco

    # O painel exige o token (vem no endereço que o servidor abre ao ligar). Não dá para liberar por endereço:
    # as VMs do VirtualBox chegam ao servidor como se fossem 127.0.0.1.

    def painel(request: Request) -> None:
        token = request.headers.get("x-token") or request.cookies.get("vesperian") or ""
        if not hmac.compare_digest(token, configuracao.carregar().token_do_painel):
            raise HTTPException(401, "Abra o painel pelo atalho do Vesperian (o endereço leva o token).")

    def agente(request: Request) -> dict:
        auth = request.headers.get("authorization", "")
        a = agentes.pelo_passe(auth[7:].strip() if auth.startswith("Agente ") else "")
        if not a:
            raise HTTPException(401, "passe inválido")
        return a

    # agente do Windows

    @app.post("/api/agente/entrar")
    async def ag_entrar(corpo: dict, a=Depends(agente)):
        return agentes.entrar(a, corpo)

    @app.post("/api/agente/proximo")
    async def ag_proximo(a=Depends(agente)):
        return await agentes.proximo(a)

    @app.post("/api/agente/resultado")
    async def ag_resultado(corpo: dict, a=Depends(agente)):
        agentes.resultado(a, corpo)
        return {}

    @app.post("/api/agente/quadro")
    async def ag_quadro(corpo: dict, a=Depends(agente)):
        agentes.guardar_quadro(a, base64.b64decode(corpo.get("jpeg", "")))
        return {}

    @app.post("/api/agente/fluxo")
    async def ag_fluxo(request: Request, a=Depends(agente)):
        dados = await request.body()
        if len(dados) > 400 * 1024:
            raise HTTPException(413)
        return agentes.guardar_quadro(a, dados)

    @app.get("/instalar/{convite}.ps1")
    async def instalar(convite: str):
        script = maquinas.script_de_instalacao(convite)
        if not script:
            raise HTTPException(404)
        return PlainTextResponse(script)

    @app.get("/baixar/VesperianAgent.exe")
    async def baixar_agente():
        caminho = caminho_do_agente()
        if not caminho:
            raise HTTPException(404, "O VesperianAgent.exe não está junto do servidor.")
        return FileResponse(caminho, filename="VesperianAgent.exe")

    # painel

    @app.get("/api/estado", dependencies=[Depends(painel)])
    async def estado():
        cfg = configuracao.carregar()
        return {"versao": __version__, "configurado": bool(cfg.chave or cfg.provedor in ("ollama", "lmstudio")),
                "config": cfg.publica(), "agentes": agentes.listar()}

    @app.get("/api/provedores", dependencies=[Depends(painel)])
    async def provedores():
        return PRESETS

    @app.get("/api/config", dependencies=[Depends(painel)])
    async def ler_config():
        return configuracao.carregar().publica()

    @app.put("/api/config", dependencies=[Depends(painel)])
    async def gravar_config(novos: dict):
        cfg = configuracao.carregar()
        for campo in ("provedor", "endereco", "modelo", "modo_seguro", "passos_maximos", "fotos_na_conversa", "chrome",
                      "certificado_liberado", "aparencia_modo", "aparencia"):
            if campo in novos:
                setattr(cfg, campo, type(getattr(cfg, campo))(novos[campo]))
        if novos.get("chave") and not str(novos["chave"]).startswith("•"):
            cfg.chave = str(novos["chave"]).strip()
        if novos.get("apagar_chave"):
            cfg.chave = ""
        configuracao.salvar(cfg)
        return cfg.publica()

    @app.post("/api/config/testar", dependencies=[Depends(painel)])
    async def testar_config():
        try:
            llm = fabrica_llm() if fabrica_llm else LLM.da_configuracao(configuracao.carregar())
            r = await llm.responder("Responda só: ok", [{"papel": "usuario", "texto": "teste"}], [])
            return {"ok": True, "resposta": r.texto[:200]}
        except ErroDaLLM as e:
            return {"ok": False, "erro": str(e)}

    @app.get("/api/agentes", dependencies=[Depends(painel)])
    async def listar_agentes():
        return agentes.listar()

    @app.post("/api/agentes", dependencies=[Depends(painel)])
    async def criar_agente(novo: NovoAgente):
        id_, passe = agentes.criar(novo.nome)
        return {"id": id_, "passe": passe}

    @app.delete("/api/agentes/{id_}", dependencies=[Depends(painel)])
    async def remover_agente(id_: str):
        agentes.remover(id_)
        return {}

    @app.put("/api/agentes/{id_}/aparencia", dependencies=[Depends(painel)])
    async def mudar_aparencia(id_: str, corpo: Texto):
        banco.executar("update agente set aparencia = ? where id = ?", (corpo.texto.strip()[:60] or None, id_))
        return {}

    @app.post("/api/agentes/{id_}/assistir", dependencies=[Depends(painel)])
    async def assistir(id_: str):
        agentes.assistir(id_)
        return {}

    @app.get("/api/agentes/{id_}/tela", dependencies=[Depends(painel)])
    async def tela(id_: str):
        c = agentes.conexao(id_)
        if not c.quadro:
            return Response(status_code=204)
        return Response(c.quadro, media_type="image/jpeg", headers={"Cache-Control": "no-store"})

    @app.get("/api/tarefas", dependencies=[Depends(painel)])
    async def listar_tarefas():
        return tarefas.listar()

    @app.post("/api/tarefas", dependencies=[Depends(painel)])
    async def criar_tarefa(nova: NovaTarefa):
        try:
            return {"id": tarefas.criar(nova.modo, nova.pedido, nova.agente_id)}
        except ValueError as e:
            raise HTTPException(400, str(e))

    @app.get("/api/tarefas/{id_}", dependencies=[Depends(painel)])
    async def ver_tarefa(id_: str):
        t = tarefas.detalhe(id_)
        if not t:
            raise HTTPException(404)
        return t

    @app.post("/api/tarefas/{id_}/mensagem", dependencies=[Depends(painel)])
    async def mensagem(id_: str, corpo: Texto):
        if not corpo.texto.strip():
            raise HTTPException(400, "mensagem vazia")
        try:
            return {"resposta": await tarefas.mensagem(id_, corpo.texto)}
        except KeyError:
            raise HTTPException(404)

    @app.post("/api/tarefas/{id_}/{decisao}", dependencies=[Depends(painel)])
    async def decidir(id_: str, decisao: str, corpo: Texto | None = None):
        if decisao not in ("continuar", "permitir", "negar", "parar"):
            raise HTTPException(400)
        try:
            tarefas.sinalizar(id_, decisao, corpo.texto if corpo else "")
        except KeyError:
            raise HTTPException(404)
        return {}

    @app.get("/api/aprendizado", dependencies=[Depends(painel)])
    async def ver_aprendizado():
        return {"licoes": banco.todos("select * from licao order by criada_em desc limit 300"),
                "mapas": banco.todos("select * from mapa order by programa"),
                "caminhos": tarefas.caminhos.listar()}

    @app.delete("/api/caminhos/{id_}", dependencies=[Depends(painel)])
    async def esquecer_caminho(id_: int):
        tarefas.caminhos.esquecer(id_)
        return {}

    @app.delete("/api/licoes/{id_}", dependencies=[Depends(painel)])
    async def apagar_licao(id_: int):
        banco.executar("delete from licao where id = ?", (id_,))
        return {}

    @app.put("/api/mapas/{programa}", dependencies=[Depends(painel)])
    async def editar_mapa(programa: str, mapa: Mapa):
        aprendizado.guardar_mapa(programa, mapa.texto)
        return {}

    @app.delete("/api/mapas/{programa}", dependencies=[Depends(painel)])
    async def apagar_mapa(programa: str):
        banco.executar("delete from mapa where programa = ?", (programa,))
        return {}

    @app.get("/api/maquinas", dependencies=[Depends(painel)])
    async def listar_maquinas():
        return {**maquinas.situacao(), "vms": await maquinas.listar(), "agente_pronto": bool(caminho_do_agente())}

    @app.post("/api/maquinas", dependencies=[Depends(painel)])
    async def criar_maquina(nova: NovaMaquina):
        try:
            return {"nome": maquinas.criar(nova.nome, nova.iso, nova.memoria_mb, nova.cpus)}
        except ValueError as e:
            raise HTTPException(400, str(e))

    @app.post("/api/maquinas/{nome}/{acao}", dependencies=[Depends(painel)])
    async def acao_maquina(nome: str, acao: str):
        if not nome.startswith("vesperian-"):
            raise HTTPException(400)
        try:
            if acao == "ligar":
                await maquinas.ligar(nome)
            elif acao == "ver":
                await maquinas.ligar(nome, com_janela=True)
            elif acao == "desligar":
                await maquinas.desligar(nome)
            elif acao == "apagar":
                await maquinas.apagar(nome)
            else:
                raise HTTPException(400)
        except RuntimeError as e:
            raise HTTPException(409, str(e))
        return {}

    app.mount("/", StaticFiles(directory=WEB, html=True), name="painel")
    return app

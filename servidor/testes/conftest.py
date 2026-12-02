import asyncio
import base64
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from vesperian.agentes import Agentes  # noqa: E402
from vesperian.aprendizado import Aprendizado  # noqa: E402
from vesperian.banco import Banco  # noqa: E402
from vesperian.llm import Chamada, Resposta  # noqa: E402
from vesperian.tarefas import Tarefas  # noqa: E402

FOTO = base64.b64encode(b"\xff\xd8\xff\xe0jpeg-de-teste").decode()


@pytest.fixture(autouse=True)
def dados(tmp_path, monkeypatch):
    monkeypatch.setenv("VESPERIAN_DADOS", str(tmp_path))
    return tmp_path


class LLMRoteiro:
    """LLM de mentira: devolve as respostas na ordem e guarda o que recebeu."""

    def __init__(self, respostas):
        self.respostas = list(respostas)
        self.recebido = []

    async def responder(self, sistema, mensagens, ferramentas):
        self.recebido.append({"sistema": sistema, "mensagens": [dict(m) for m in mensagens],
                              "ferramentas": [f.nome for f in ferramentas]})
        if not self.respostas:
            return Resposta(chamadas=[Chamada("fim", "terminar", {"resumo": "acabou", "deu_certo": True})])
        r = self.respostas.pop(0)
        return r if isinstance(r, Resposta) else Resposta(chamadas=[Chamada(f"c{len(self.recebido)}", r[0], r[1])])


class PCDeMentira:
    """Simula o VesperianAgent.exe: pega comandos pelo "proximo" e responde."""

    def __init__(self, agentes: Agentes, agente: dict, alvo: str = "OK"):
        self.agentes = agentes
        self.agente = agente
        self.alvo = alvo
        self.comandos = []
        self._tarefa = None

    def ligar(self):
        self.agentes.entrar(self.agente, {"maquina": "TESTE", "capacidades": ["alvo", "esperar_estavel", "janelas"],
                                          "tela": {"l": 1366, "a": 768}})
        self._tarefa = asyncio.get_running_loop().create_task(self._laco())

    async def _laco(self):
        while True:
            r = await self.agentes.proximo(self.agente)
            c = r["comando"]
            if not c:
                continue
            self.comandos.append(c)
            res = {"id": c["id"], "ok": True, "janela": {"titulo": "Bloco de Notas", "processo": "notepad"}}
            if c["tipo"] in ("foto", "esperar_estavel"):
                res.update(foto=FOTO, fotoMime="image/jpeg")
            if c["tipo"] == "alvo":
                res["alvo"] = {"nome": self.alvo}
            if c["tipo"] == "digitar" and "senha" in c["args"].get("texto", ""):
                res.update(ok=False, erro="campo_de_senha")
            self.agentes.resultado(self.agente, res)

    def desligar(self):
        self._tarefa.cancel()


@pytest.fixture
def mundo(dados):
    banco = Banco(dados / "teste.db")
    agentes = Agentes(banco)
    aprendizado = Aprendizado(banco)
    return banco, agentes, aprendizado


def montar(mundo, llm, navegador=None):
    banco, agentes, aprendizado = mundo
    return Tarefas(banco, agentes, aprendizado, fabrica_llm=lambda: llm, fabrica_navegador=navegador)

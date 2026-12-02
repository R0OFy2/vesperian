"""Ponte entre o servidor e os agentes do Windows (VesperianAgent.exe).

O agente só faz pedidos de saída: entrar, proximo (espera longa), resultado e, enquanto alguém assiste no painel,
quadro/fluxo com a tela ao vivo. Cada comando enviado espera o resultado num Future.
"""
import asyncio
import hashlib
import json
import secrets
import time
import uuid
from dataclasses import dataclass, field

from .banco import Banco

ESPERA_DO_PROXIMO = 25.0
ASSISTIR_POR = 60.0


class AgenteForaDoAr(Exception):
    pass


def hash_do_passe(passe: str) -> str:
    return hashlib.sha256(passe.encode()).hexdigest()


@dataclass
class Conexao:
    id: str
    fila: asyncio.Queue = field(default_factory=asyncio.Queue)
    esperando: dict = field(default_factory=dict)
    quadro: bytes | None = None
    quadro_em: float = 0.0
    assistir_ate: float = 0.0
    ocupado_por: str | None = None
    ultimo_estado: dict = field(default_factory=dict)


class Agentes:
    def __init__(self, banco: Banco):
        self.banco = banco
        self._conexoes: dict[str, Conexao] = {}

    # cadastro

    def criar(self, nome: str) -> tuple[str, str]:
        id_ = uuid.uuid4().hex[:12]
        passe = "agt_" + secrets.token_urlsafe(24)
        self.banco.executar("insert into agente (id, nome, passe_hash, criado_em) values (?, ?, ?, ?)",
                            (id_, nome.strip()[:60] or "Agente", hash_do_passe(passe), time.time()))
        return id_, passe

    def remover(self, id_: str) -> None:
        self.banco.executar("delete from agente where id = ?", (id_,))
        self._conexoes.pop(id_, None)

    def pelo_passe(self, passe: str) -> dict | None:
        if not passe or not passe.startswith("agt_"):
            return None
        return self.banco.um("select * from agente where passe_hash = ?", (hash_do_passe(passe),))

    def listar(self) -> list[dict]:
        agentes = self.banco.todos("select id, nome, criado_em, visto_em, maquina, capacidades, tela, vm, aparencia "
                                   "from agente order by criado_em")
        for a in agentes:
            a["no_ar"] = self.no_ar(a["id"])
            c = self._conexoes.get(a["id"])
            a["ocupado_por"] = c.ocupado_por if c else None
            a["capacidades"] = json.loads(a["capacidades"] or "[]")
            a["tela"] = json.loads(a["tela"] or "null")
        return agentes

    def no_ar(self, id_: str) -> bool:
        a = self.banco.um("select visto_em from agente where id = ?", (id_,))
        return bool(a and a["visto_em"] and time.time() - a["visto_em"] < 60)

    def conexao(self, id_: str) -> Conexao:
        if id_ not in self._conexoes:
            self._conexoes[id_] = Conexao(id_)
        return self._conexoes[id_]

    def livres(self) -> list[str]:
        return [a["id"] for a in self.listar() if a["no_ar"] and not a["ocupado_por"]]

    def reservar(self, id_: str, tarefa_id: str) -> bool:
        c = self.conexao(id_)
        if c.ocupado_por and c.ocupado_por != tarefa_id:
            return False
        c.ocupado_por = tarefa_id
        return True

    def liberar(self, id_: str, tarefa_id: str) -> None:
        c = self.conexao(id_)
        if c.ocupado_por == tarefa_id:
            c.ocupado_por = None

    def capacidades(self, id_: str) -> set[str]:
        a = self.banco.um("select capacidades from agente where id = ?", (id_,))
        return set(json.loads((a or {}).get("capacidades") or "[]"))

    # protocolo do agente

    def entrar(self, agente: dict, corpo: dict) -> dict:
        self.banco.executar(
            "update agente set visto_em = ?, maquina = ?, capacidades = ?, tela = ? where id = ?",
            (time.time(), str(corpo.get("maquina", ""))[:80], json.dumps(corpo.get("capacidades", [])[:100]),
             json.dumps(corpo.get("tela")), agente["id"]))
        self.conexao(agente["id"])
        return {"pcId": agente["id"], "nome": agente["nome"], "intervaloMs": 0, "atalhos": []}

    def _visto(self, id_: str) -> None:
        self.banco.executar("update agente set visto_em = ? where id = ?", (time.time(), id_))

    def _quadros(self, c: Conexao) -> dict:
        ativo = time.time() < c.assistir_ate
        return {"ativo": ativo, "intervaloMs": 1000, "fluxo": ativo, "assumido": False,
                "qps": 5, "qualidade": 60, "lado": 1280}

    async def proximo(self, agente: dict) -> dict:
        self._visto(agente["id"])
        c = self.conexao(agente["id"])
        try:
            comando = await asyncio.wait_for(c.fila.get(), ESPERA_DO_PROXIMO)
        except asyncio.TimeoutError:
            comando = None
        self._visto(agente["id"])
        return {"comando": comando, "quadros": self._quadros(c)}

    def resultado(self, agente: dict, corpo: dict) -> None:
        self._visto(agente["id"])
        c = self.conexao(agente["id"])
        futuro = c.esperando.pop(str(corpo.get("id")), None)
        estado = {k: corpo.get(k) for k in ("janela", "tela", "sessao")}
        c.ultimo_estado = estado
        if futuro and not futuro.done():
            futuro.set_result(corpo)

    def guardar_quadro(self, agente: dict, jpeg: bytes) -> dict:
        self._visto(agente["id"])
        c = self.conexao(agente["id"])
        c.quadro, c.quadro_em = jpeg, time.time()
        continuar = time.time() < c.assistir_ate
        return {"qps": 5, "qualidade": 60, "lado": 1280, "visores": 1 if continuar else 0,
                "continuar": continuar, "descartado": False}

    def assistir(self, id_: str) -> None:
        self.conexao(id_).assistir_ate = time.time() + ASSISTIR_POR

    # comandos

    async def comando(self, id_: str, tipo: str, args: dict | None = None, espera: float = 90.0) -> dict:
        if not self.no_ar(id_):
            raise AgenteForaDoAr(id_)
        c = self.conexao(id_)
        cid = uuid.uuid4().hex[:16]
        futuro = asyncio.get_running_loop().create_future()
        c.esperando[cid] = futuro
        await c.fila.put({"id": cid, "tipo": tipo, "args": args or {}})
        try:
            return await asyncio.wait_for(futuro, espera)
        except asyncio.TimeoutError:
            c.esperando.pop(cid, None)
            raise AgenteForaDoAr(id_)

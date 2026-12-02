import json
import sqlite3
import threading
import time
from pathlib import Path

ESQUEMA = """
create table if not exists agente (
    id text primary key,
    nome text not null,
    passe_hash text not null,
    criado_em real not null,
    visto_em real,
    maquina text,
    capacidades text,
    tela text,
    vm text,
    aparencia text
);
create table if not exists tarefa (
    id text primary key,
    modo text not null,
    pedido text not null,
    situacao text not null,
    agente_id text,
    pai_id text,
    criada_em real not null,
    atualizada_em real not null,
    resultado text,
    erro text,
    retomada text,
    pergunta text
);
create table if not exists passo (
    id integer primary key autoincrement,
    tarefa_id text not null,
    numero integer not null,
    tipo text not null,
    detalhe text,
    ok integer,
    em real not null
);
create index if not exists passo_tarefa on passo(tarefa_id, numero);
create table if not exists licao (
    id integer primary key autoincrement,
    assunto text not null,
    palavras text not null,
    texto text not null,
    deu_certo integer not null,
    usos integer not null default 0,
    criada_em real not null
);
create table if not exists caminho (
    id integer primary key autoincrement,
    objetivo text not null,
    exemplo text not null,
    passos text not null,
    pontos integer not null default 0,
    acertos integer not null default 0,
    erros integer not null default 0,
    atualizado_em real not null
);
create index if not exists caminho_objetivo on caminho(objetivo);
create table if not exists resposta (
    id integer primary key autoincrement,
    palavras text not null,
    pergunta text not null,
    texto text not null,
    em real not null
);
create table if not exists mural (
    id integer primary key autoincrement,
    tarefa_id text not null,
    autor text not null,
    texto text not null,
    em real not null
);
create table if not exists mapa (
    programa text primary key,
    texto text not null,
    atualizado_em real not null
);
"""


class Banco:
    def __init__(self, caminho: Path | str):
        self._con = sqlite3.connect(str(caminho), check_same_thread=False)
        self._con.row_factory = sqlite3.Row
        self._trava = threading.Lock()
        with self._trava:
            self._con.executescript(ESQUEMA)
            colunas = {l[1] for l in self._con.execute("pragma table_info(agente)")}
            if "aparencia" not in colunas:
                self._con.execute("alter table agente add column aparencia text")
            self._con.commit()

    def executar(self, sql: str, parametros: tuple = ()) -> int:
        with self._trava:
            cur = self._con.execute(sql, parametros)
            self._con.commit()
            return cur.lastrowid

    def um(self, sql: str, parametros: tuple = ()) -> dict | None:
        with self._trava:
            linha = self._con.execute(sql, parametros).fetchone()
            return dict(linha) if linha else None

    def todos(self, sql: str, parametros: tuple = ()) -> list[dict]:
        with self._trava:
            return [dict(l) for l in self._con.execute(sql, parametros).fetchall()]

    # tarefas

    def criar_tarefa(self, id_: str, modo: str, pedido: str, agente_id: str | None, pai_id: str | None = None) -> None:
        agora = time.time()
        self.executar(
            "insert into tarefa (id, modo, pedido, situacao, agente_id, pai_id, criada_em, atualizada_em) "
            "values (?, ?, ?, 'na_fila', ?, ?, ?, ?)", (id_, modo, pedido, agente_id, pai_id, agora, agora))

    def atualizar_tarefa(self, id_: str, **campos) -> None:
        if not campos:
            return
        if "retomada" in campos and not isinstance(campos["retomada"], (str, type(None))):
            campos["retomada"] = json.dumps(campos["retomada"], ensure_ascii=False)
        nomes = ", ".join(f"{k} = ?" for k in campos)
        self.executar(f"update tarefa set {nomes}, atualizada_em = ? where id = ?",
                      (*campos.values(), time.time(), id_))

    def tarefa(self, id_: str) -> dict | None:
        t = self.um("select * from tarefa where id = ?", (id_,))
        if t and t.get("retomada"):
            t["retomada"] = json.loads(t["retomada"])
        return t

    def registrar_passo(self, tarefa_id: str, tipo: str, detalhe: str, ok: bool | None = None) -> None:
        n = self.um("select coalesce(max(numero), 0) + 1 as n from passo where tarefa_id = ?", (tarefa_id,))["n"]
        self.executar("insert into passo (tarefa_id, numero, tipo, detalhe, ok, em) values (?, ?, ?, ?, ?, ?)",
                      (tarefa_id, n, tipo, detalhe[:2000], None if ok is None else int(ok), time.time()))

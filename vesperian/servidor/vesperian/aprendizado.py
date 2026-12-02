"""O que o Vesperian aprende sozinho com as próprias tarefas: lições curtas e mapas de programas.

Nada vem de observar pessoas. Toda lição nasce de uma tarefa que ele mesmo fez (deu certo ou não) ou de uma nota
que ele escreveu durante o trabalho. As mais parecidas com o pedido voltam no começo das próximas tarefas.
"""
import re
import time
import unicodedata

from .banco import Banco

VAZIAS = set("a o e as os de da do das dos em no na nos nas um uma para por com que se ao à é".split())
MAXIMO_NO_PROMPT = 6


def palavras(texto: str) -> set[str]:
    t = "".join(c for c in unicodedata.normalize("NFD", texto.lower()) if unicodedata.category(c) != "Mn")
    return {p for p in re.findall(r"[a-z0-9]{3,}", t) if p not in VAZIAS}


class Aprendizado:
    def __init__(self, banco: Banco):
        self.banco = banco

    def anotar(self, assunto: str, texto: str, deu_certo: bool = True) -> None:
        texto = texto.strip()[:1500]
        if not texto:
            return
        chave = " ".join(sorted(palavras(assunto + " " + texto)))
        repetida = self.banco.um("select id from licao where assunto = ? and texto = ?", (assunto[:80], texto))
        if repetida:
            return
        self.banco.executar("insert into licao (assunto, palavras, texto, deu_certo, criada_em) values (?, ?, ?, ?, ?)",
                            (assunto.strip()[:80] or "geral", chave, texto, int(deu_certo), time.time()))

    def relevantes(self, pedido: str) -> list[dict]:
        alvo = palavras(pedido)
        if not alvo:
            return []
        notas = []
        for l in self.banco.todos("select * from licao order by criada_em desc limit 500"):
            comum = len(alvo & set(l["palavras"].split()))
            if comum:
                notas.append((comum + (0.5 if l["deu_certo"] else 0), l))
        notas.sort(key=lambda x: -x[0])
        escolhidas = [l for _, l in notas[:MAXIMO_NO_PROMPT]]
        for l in escolhidas:
            self.banco.executar("update licao set usos = usos + 1 where id = ?", (l["id"],))
        return escolhidas

    def guardar_mapa(self, programa: str, texto: str) -> None:
        self.banco.executar("insert into mapa (programa, texto, atualizado_em) values (?, ?, ?) "
                            "on conflict(programa) do update set texto = excluded.texto, atualizado_em = excluded.atualizado_em",
                            (programa.strip()[:80], texto[:20000], time.time()))

    def mapas_do_pedido(self, pedido: str) -> list[dict]:
        alvo = palavras(pedido)
        return [m for m in self.banco.todos("select * from mapa") if palavras(m["programa"]) & alvo]

    def bloco_para_o_prompt(self, pedido: str) -> str:
        partes = []
        for m in self.mapas_do_pedido(pedido):
            partes.append(f"<mapa programa=\"{m['programa']}\">\n{m['texto'][:6000]}\n</mapa>")
        licoes = self.relevantes(pedido)
        if licoes:
            linhas = [f"- [{l['assunto']}] {'' if l['deu_certo'] else '(não funcionou) '}{l['texto']}" for l in licoes]
            partes.append("<licoes>\n" + "\n".join(linhas) + "\n</licoes>")
        return "\n\n".join(partes)

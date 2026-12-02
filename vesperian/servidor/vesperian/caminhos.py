"""Caminhos com dopamina: o jeito de chegar num objetivo que já deu certo ganha pontos e vira o preferido.

Cada tarefa terminada vira um caminho (abrir programa, clicar em tal botão, apertar tal tecla...). Se deu certo, o
mesmo caminho ganha pontos; um caminho novo mais curto que o preferido nasce com um ponto a mais. Se falhou, o
preferido daquele objetivo perde um ponto e, com o tempo, outro passa na frente. O texto digitado nunca entra no
caminho, só o fato de ter digitado.
"""
import json
import re
import time
from urllib.parse import urlparse

from .aprendizado import palavras
from .banco import Banco

PONTOS_DO_ACERTO = 2
PONTOS_DO_ERRO = 1
PASSOS_MAXIMOS = 40
VERBOS_DO_PEDIDO = {"abra", "abrir", "faca", "fazer", "favor", "para", "pela", "pelo", "como", "depois", "entao",
                    "quero", "preciso", "pode", "voce"}
NAO_SAO_SISTEMA = {"http", "https", "www", "com", "br", "org", "net", "login", "index", "html", "exe", "app"}


def objetivo(pedido: str) -> str:
    """As palavras que importam do pedido, em ordem alfabética: o mesmo objetivo escrito de outro jeito bate igual."""
    return " ".join(sorted(p for p in palavras(pedido) if len(p) >= 4 and not p.isdigit()
                           and p not in VERBOS_DO_PEDIDO)[:12])


def passo_do_caminho(nome: str, a: dict, alvo: str = "") -> str | None:
    """Um passo legível e sem dado digitado, ou None quando a ação não faz parte do caminho."""
    if nome == "abrir_programa":
        return f"abrir o programa {a.get('nome', '')}".strip()
    if nome in ("abrir_site", "ir_para"):
        return f"abrir {_endereco(str(a.get('endereco', '')))}"
    if nome == "ativar_janela":
        return f"ir para a janela {a.get('titulo', '')}"
    if nome == "clicar":
        return f"clicar em \"{alvo}\"" if alvo else None
    if nome == "tecla":
        return f"apertar {a.get('teclas', '')}"
    if nome == "digitar":
        return "digitar o texto"
    return None


def _endereco(texto: str) -> str:
    u = urlparse(texto if "://" in texto else "https://" + texto)
    caminho = u.path.rstrip("/")
    return (u.hostname or texto) + (caminho if len(caminho) <= 40 else "")


def sistema(texto: str) -> set[str]:
    return {p for p in palavras(re.sub(r"[./:_-]", " ", texto)) if p not in NAO_SAO_SISTEMA}


class Caminhos:
    def __init__(self, banco: Banco):
        self.banco = banco

    def registrar(self, pedido: str, passos: list[str], deu_certo: bool) -> None:
        alvo = objetivo(pedido)
        if not alvo:
            return
        preferido = self.preferido(alvo)
        if not deu_certo:
            if preferido:
                self.banco.executar("update caminho set pontos = pontos - ?, erros = erros + 1, atualizado_em = ? "
                                    "where id = ?", (PONTOS_DO_ERRO, time.time(), preferido["id"]))
            return
        passos = _sem_repeticao(passos)[:PASSOS_MAXIMOS]
        if not passos:
            return
        texto = json.dumps(passos, ensure_ascii=False)
        igual = self.banco.um("select id from caminho where objetivo = ? and passos = ?", (alvo, texto))
        if igual:
            self.banco.executar("update caminho set pontos = pontos + ?, acertos = acertos + 1, exemplo = ?, "
                                "atualizado_em = ? where id = ?", (PONTOS_DO_ACERTO, pedido[:200], time.time(), igual["id"]))
            return
        mais_curto = preferido and len(passos) < len(json.loads(preferido["passos"]))
        self.banco.executar("insert into caminho (objetivo, exemplo, passos, pontos, acertos, atualizado_em) "
                            "values (?, ?, ?, ?, 1, ?)",
                            (alvo, pedido[:200], texto, PONTOS_DO_ACERTO + (1 if mais_curto else 0), time.time()))

    def preferido(self, alvo: str) -> dict | None:
        return self.banco.um("select * from caminho where objetivo = ? order by pontos desc, atualizado_em desc limit 1",
                             (alvo,))

    def parecidos(self, pedido: str, limite: int = 3) -> list[dict]:
        """Os caminhos do mesmo objetivo ou com duas palavras em comum, do melhor para o pior."""
        alvo = set(objetivo(pedido).split())
        if not alvo:
            return []
        achados = []
        for c in self.banco.todos("select * from caminho where pontos > 0 order by pontos desc limit 500"):
            comum = len(alvo & set(c["objetivo"].split()))
            if c["objetivo"] == " ".join(sorted(alvo)) or comum >= 2:
                achados.append((comum, c["pontos"], c))
        achados.sort(key=lambda x: (-x[0], -x[1]))
        return [c for _, _, c in achados[:limite]]

    def bloco_para_o_prompt(self, pedido: str) -> str:
        c = self.parecidos(pedido, 1)
        if not c:
            return ""
        return (f"<caminho_preferido pontos=\"{c[0]['pontos']}\" exemplo=\"{c[0]['exemplo']}\">\n"
                + _linhas(json.loads(c[0]["passos"])) + "\n</caminho_preferido>")

    def consultar(self, pergunta: str) -> str:
        achados = self.parecidos(pergunta, 3)
        if not achados:
            return "Ainda não tenho caminho para isso. Descubra pela tela."
        return "\n\n".join(f"Caminho com {c['pontos']} pontos ({c['acertos']} acertos, {c['erros']} erros), "
                           f"usado em \"{c['exemplo']}\":\n" + _linhas(json.loads(c["passos"])) for c in achados)

    def mapa_do_sistema(self, nome: str) -> str:
        """A árvore dos caminhos que passam pelo programa ou site que acabou de abrir."""
        chave = sistema(nome)
        if not chave:
            return ""
        caminhos = []
        for c in self.banco.todos("select * from caminho where pontos > 0 order by pontos desc limit 300"):
            passos = json.loads(c["passos"])
            for i, p in enumerate(passos):
                if p.startswith(("abrir", "ir para")) and chave & sistema(p):
                    caminhos.append((passos[i + 1:], c))
                    break
        if not caminhos:
            return ""
        raiz: dict = {}
        for resto, c in caminhos[:12]:
            no = raiz
            for p in resto[:12]:
                no = no.setdefault(p, {})
            no.setdefault(f"= {c['exemplo'][:60]} ({c['pontos']} pontos)", {})
        return "Mapa da memória deste sistema:\n" + "\n".join(_arvore(raiz, 0))

    def listar(self) -> list[dict]:
        linhas = self.banco.todos("select * from caminho order by pontos desc, atualizado_em desc limit 300")
        for c in linhas:
            c["passos"] = json.loads(c["passos"])
        return linhas

    def esquecer(self, id_: int) -> None:
        self.banco.executar("delete from caminho where id = ?", (id_,))


def _sem_repeticao(passos: list[str]) -> list[str]:
    limpos = []
    for p in passos:
        if p and (not limpos or limpos[-1] != p):
            limpos.append(p)
    return limpos


def _linhas(passos: list[str]) -> str:
    return "\n".join(f"{i + 1}. {p}" for i, p in enumerate(passos))


def _arvore(no: dict, nivel: int) -> list[str]:
    linhas = []
    for passo, filhos in no.items():
        corrente = [passo]
        while len(filhos) == 1 and not passo.startswith("="):
            passo, filhos = next(iter(filhos.items()))
            corrente.append(passo)
        linhas.append("  " * nivel + "- " + " → ".join(corrente))
        linhas.extend(_arvore(filhos, nivel + 1))
    return linhas

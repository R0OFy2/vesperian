"""Ferramentas que a LLM pode usar e como cada uma vira comando no computador (agente do Windows ou Chrome)."""
import re
import unicodedata

from .agentes import Agentes
from .llm import Ferramenta

LADO = 1366

PALAVRAS_SERIAS = (
    "enviar", "envia", "transmitir", "excluir", "apagar", "deletar", "remover", "pagar", "pagamento", "comprar",
    "finalizar compra", "confirmar", "assinar", "publicar", "send", "submit", "delete", "remove", "pay", "purchase",
    "buy", "confirm", "publish", "sign",
)


def sem_acento(s: str) -> str:
    return "".join(c for c in unicodedata.normalize("NFD", s or "") if unicodedata.category(c) != "Mn").lower()


def acao_seria(nome: str) -> bool:
    n = sem_acento(nome)
    return any(re.search(r"\b" + re.escape(p) + r"\b", n) for p in PALAVRAS_SERIAS)


def _obj(propriedades: dict, obrigatorios: list[str]) -> dict:
    return {"type": "object", "properties": propriedades, "required": obrigatorios}


X = {"type": "integer", "description": "coordenada x na foto"}
Y = {"type": "integer", "description": "coordenada y na foto"}

COMUNS = [
    Ferramenta("ver_tela", "Tira uma foto da tela atual.", _obj({}, [])),
    Ferramenta("clicar", "Clica num ponto da tela.", _obj({
        "x": X, "y": Y,
        "botao": {"type": "string", "enum": ["esquerdo", "direito", "meio"]},
        "vezes": {"type": "integer", "description": "1, 2 (duplo) ou 3"},
    }, ["x", "y"])),
    Ferramenta("digitar", "Digita um texto onde está o cursor. Nunca use para senhas.",
               _obj({"texto": {"type": "string"}}, ["texto"])),
    Ferramenta("tecla", "Aperta uma tecla ou combinação, ex.: enter, tab, ctrl+s, alt+f4, f5.",
               _obj({"teclas": {"type": "string"}, "repetir": {"type": "integer"}}, ["teclas"])),
    Ferramenta("rolar", "Rola a tela no ponto indicado. Passos positivos descem.",
               _obj({"x": X, "y": Y, "passos": {"type": "integer"}}, ["x", "y", "passos"])),
    Ferramenta("arrastar", "Arrasta de um ponto a outro.",
               _obj({"x1": X, "y1": Y, "x2": X, "y2": Y}, ["x1", "y1", "x2", "y2"])),
    Ferramenta("esperar", "Espera a tela parar de mudar (até alguns segundos).", _obj({"segundos": {"type": "number"}}, [])),
]

DO_PC = [
    Ferramenta("abrir_programa", "Abre um programa instalado pelo nome (ex.: Excel, Bloco de Notas).",
               _obj({"nome": {"type": "string"}}, ["nome"])),
    Ferramenta("abrir_site", "Abre um site no navegador padrão (endereço ou nome conhecido).",
               _obj({"endereco": {"type": "string"}}, ["endereco"])),
    Ferramenta("janelas", "Lista as janelas abertas.", _obj({}, [])),
    Ferramenta("ativar_janela", "Traz para a frente a janela cujo título contém o texto.",
               _obj({"titulo": {"type": "string"}}, ["titulo"])),
    Ferramenta("ler_janela", "Lê os textos da janela da frente com a posição de cada um.", _obj({}, [])),
    Ferramenta("arquivos", "Lista os arquivos da pasta de entregas do computador.", _obj({}, [])),
]

DO_NAVEGADOR = [
    Ferramenta("ir_para", "Abre um endereço no navegador.", _obj({"endereco": {"type": "string"}}, ["endereco"])),
    Ferramenta("ler_pagina", "Lê o texto e os elementos clicáveis da página.", _obj({}, [])),
    Ferramenta("voltar", "Volta para a página anterior.", _obj({}, [])),
]

CONTROLE = [
    Ferramenta("pedir_ajuda", "Para e pede ajuda: senha, PIN, captcha, código por SMS, dúvida ou algo que você não "
               "consegue fazer. A resposta volta como texto; confira a tela depois.",
               _obj({"motivo": {"type": "string"}}, ["motivo"])),
    Ferramenta("como_ja_fiz", "Consulta na memória os caminhos que já deram certo para um objetivo, com os pontos de "
               "cada um. Use antes de procurar pela tela.",
               _obj({"objetivo": {"type": "string"}}, ["objetivo"])),
    Ferramenta("anotar", "Guarda algo que você aprendeu sobre um programa ou site para as próximas tarefas.",
               _obj({"assunto": {"type": "string", "description": "programa ou site"},
                     "nota": {"type": "string"}}, ["assunto", "nota"])),
    Ferramenta("terminar", "Encerra a tarefa com o resultado. Use só quando o pedido estiver feito ou impossível.",
               _obj({"resumo": {"type": "string"}, "deu_certo": {"type": "boolean"}}, ["resumo", "deu_certo"])),
]


class PrecisaDePermissao(Exception):
    def __init__(self, descricao: str):
        super().__init__(descricao)
        self.descricao = descricao


class MesaDoPC:
    """Executa as ferramentas num agente do Windows."""

    def __init__(self, agentes: Agentes, agente_id: str):
        self.agentes = agentes
        self.id = agente_id
        self.caps = agentes.capacidades(agente_id)
        self.ultimo_alvo = ""

    def ferramentas(self) -> list[Ferramenta]:
        return COMUNS + DO_PC

    async def _cmd(self, tipo: str, args: dict | None = None, espera: float = 90.0) -> dict:
        return await self.agentes.comando(self.id, tipo, args or {}, espera)

    async def foto(self) -> tuple[str, dict | None]:
        r = await self._cmd("esperar_estavel", {"ateMs": 4000, "quietoMs": 500, "comFoto": True, "ladoMaximo": LADO}) \
            if "esperar_estavel" in self.caps else await self._cmd("foto", {"ladoMaximo": LADO})
        if not r.get("ok"):
            return _erro(r), None
        return _estado(r), {"mime": r.get("fotoMime") or "image/jpeg", "dados": r["foto"]}

    async def nome_no_ponto(self, x: int, y: int) -> str:
        if "alvo" not in self.caps:
            return ""
        r = await self._cmd("alvo", {"x": x, "y": y, "ladoMaximo": LADO})
        a = r.get("alvo") or {}
        return a.get("nome") or ""

    async def executar(self, nome: str, a: dict, modo_seguro: bool, permitido: bool) -> tuple[str, bool]:
        """Devolve (texto para a LLM, mudou_a_tela)."""
        if nome == "clicar":
            x, y = int(a["x"]), int(a["y"])
            self.ultimo_alvo = await self.nome_no_ponto(x, y)
            if modo_seguro and not permitido and acao_seria(self.ultimo_alvo):
                raise PrecisaDePermissao(f"clicar em \"{self.ultimo_alvo}\"")
            r = await self._cmd("clicar", {"x": x, "y": y, "botao": a.get("botao") or "esquerdo",
                                           "vezes": int(a.get("vezes") or 1), "ladoMaximo": LADO})
        elif nome == "digitar":
            r = await self._cmd("digitar", {"texto": str(a["texto"])[:2000]})
        elif nome == "tecla":
            teclas = str(a["teclas"]).lower()
            r = await self._cmd("tecla", {"teclas": teclas, "repetir": max(1, min(100, int(a.get("repetir") or 1)))})
        elif nome == "rolar":
            r = await self._cmd("rolar", {"x": int(a["x"]), "y": int(a["y"]),
                                          "passos": max(-20, min(20, int(a["passos"]))), "ladoMaximo": LADO})
        elif nome == "arrastar":
            r = await self._cmd("arrastar", {k: int(a[k]) for k in ("x1", "y1", "x2", "y2")} | {"ladoMaximo": LADO})
        elif nome == "esperar":
            ms = int(max(0.5, min(15, float(a.get("segundos") or 2))) * 1000)
            r = await self._cmd("esperar_estavel", {"ateMs": ms, "quietoMs": 500}) if "esperar_estavel" in self.caps \
                else await self._cmd("esperar", {"ms": min(ms, 10000)})
        elif nome == "abrir_programa":
            r = await self._cmd("abrir_programa", {"atalho": str(a["nome"])})
        elif nome == "abrir_site":
            r = await self._cmd("abrir_site", {"alvo": str(a["endereco"])})
        elif nome == "janelas":
            r = await self._cmd("janelas")
            if r.get("ok"):
                return "Janelas: " + "; ".join(
                    f"{j.get('titulo')} ({j.get('processo')}){' [frente]' if j.get('daFrente') else ''}"
                    for j in r.get("janelas", [])), False
        elif nome == "ativar_janela":
            r = await self._cmd("ativar_janela", {"tituloContem": str(a["titulo"])})
        elif nome == "ler_janela":
            r = await self._cmd("ler_janela", {"maximo": 150, "ladoMaximo": LADO})
            if r.get("ok"):
                return "Textos da janela: " + "; ".join(
                    f"\"{i.get('texto')}\" {i.get('papel')} em ({i.get('x')},{i.get('y')})" for i in r.get("itens", [])), False
        elif nome == "arquivos":
            r = await self._cmd("arquivos", {"acao": "listar"})
            if r.get("ok"):
                return "Arquivos: " + "; ".join(f"{f['nome']} ({f['bytes']} bytes)" for f in r.get("arquivos", [])), False
        else:
            return f"Ferramenta desconhecida: {nome}", False
        return (_estado(r) if r.get("ok") else _erro(r)), True


def _estado(r: dict) -> str:
    j = r.get("janela") or {}
    partes = [f"Janela da frente: \"{j.get('titulo', '')}\" ({j.get('processo', '')})."]
    if r.get("opcoes"):
        partes.append("Opções: " + ", ".join(r["opcoes"]))
    return " ".join(partes)


ERROS = {
    "campo_de_senha": "O foco está num campo de senha: só a pessoa digita senha. Use pedir_ajuda.",
    "janela_proibida": "Essa janela é proibida (terminal, registro, gerenciador). Troque de janela.",
    "tecla_proibida": "Essa tecla é proibida.",
    "parado_na_tela": "A pessoa apertou Parar no computador.",
    "sessao_sem_tela": "O computador está sem tela (sessão desconectada ou bloqueada).",
    "programa_nao_encontrado": "Não achei esse programa instalado.",
}


def _erro(r: dict) -> str:
    e = r.get("erro") or "falha"
    return "Erro: " + ERROS.get(e, e) + (" " + _estado(r) if r.get("janela") else "")

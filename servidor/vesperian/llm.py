"""Conversa com a LLM escolhida no painel.

Dois formatos cobrem quase tudo: o da Anthropic e o da OpenAI. O segundo também serve para OpenRouter, Gemini,
Groq, Mistral, DeepSeek, Ollama, LM Studio e qualquer servidor compatível (basta trocar o endereço).

Mensagens usam um formato neutro:
    {"papel": "usuario", "texto": "...", "imagens": [{"mime": "image/jpeg", "dados": "<base64>"}]}
    {"papel": "assistente", "texto": "...", "chamadas": [Chamada, ...]}
    {"papel": "ferramenta", "resultados": [{"id": "...", "texto": "...", "imagem": {...} | None}]}
"""
import asyncio
import json
from dataclasses import dataclass, field

import httpx

PRESETS = {
    "anthropic": {"formato": "anthropic", "endereco": "https://api.anthropic.com", "modelo": "claude-opus-5-5"},
    "openai": {"formato": "openai", "endereco": "https://api.openai.com/v1", "modelo": ""},
    "openrouter": {"formato": "openai", "endereco": "https://openrouter.ai/api/v1", "modelo": ""},
    "gemini": {"formato": "openai", "endereco": "https://generativelanguage.googleapis.com/v1beta/openai", "modelo": ""},
    "groq": {"formato": "openai", "endereco": "https://api.groq.com/openai/v1", "modelo": ""},
    "deepseek": {"formato": "openai", "endereco": "https://api.deepseek.com/v1", "modelo": ""},
    "mistral": {"formato": "openai", "endereco": "https://api.mistral.ai/v1", "modelo": ""},
    "ollama": {"formato": "openai", "endereco": "http://localhost:11434/v1", "modelo": ""},
    "lmstudio": {"formato": "openai", "endereco": "http://localhost:1234/v1", "modelo": ""},
    "compativel": {"formato": "openai", "endereco": "", "modelo": ""},
}

TENTATIVAS = 3


class ErroDaLLM(Exception):
    def __init__(self, mensagem: str, passageiro: bool = False):
        super().__init__(mensagem)
        self.passageiro = passageiro


@dataclass
class Chamada:
    id: str
    nome: str
    argumentos: dict


@dataclass
class Resposta:
    texto: str = ""
    chamadas: list[Chamada] = field(default_factory=list)
    tokens_entrada: int = 0
    tokens_saida: int = 0


@dataclass
class Ferramenta:
    nome: str
    descricao: str
    parametros: dict


class LLM:
    def __init__(self, provedor: str, chave: str = "", modelo: str = "", endereco: str = "",
                 cliente: httpx.AsyncClient | None = None):
        preset = PRESETS.get(provedor, PRESETS["compativel"])
        self.formato = preset["formato"]
        self.endereco = (endereco or preset["endereco"]).rstrip("/")
        self.modelo = modelo or preset["modelo"]
        self.chave = chave
        self._cliente = cliente
        if not self.endereco:
            raise ErroDaLLM("Informe o endereço da API nas Configurações.")
        if not self.modelo:
            raise ErroDaLLM("Informe o modelo nas Configurações.")

    @classmethod
    def da_configuracao(cls, cfg) -> "LLM":
        return cls(cfg.provedor, cfg.chave, cfg.modelo, cfg.endereco)

    async def responder(self, sistema: str, mensagens: list[dict], ferramentas: list[Ferramenta]) -> Resposta:
        if self.formato == "anthropic":
            url = self.endereco + "/v1/messages"
            corpo = self._corpo_anthropic(sistema, mensagens, ferramentas)
            cabecalhos = {"x-api-key": self.chave, "anthropic-version": "2023-06-01"}
        else:
            url = self.endereco + "/chat/completions"
            corpo = self._corpo_openai(sistema, mensagens, ferramentas)
            cabecalhos = {"Authorization": f"Bearer {self.chave}"} if self.chave else {}
        dados = await self._enviar(url, corpo, cabecalhos)
        return self._ler_anthropic(dados) if self.formato == "anthropic" else self._ler_openai(dados)

    async def _enviar(self, url: str, corpo: dict, cabecalhos: dict) -> dict:
        cliente = self._cliente or httpx.AsyncClient(timeout=300)
        try:
            for tentativa in range(TENTATIVAS):
                try:
                    r = await cliente.post(url, json=corpo, headers=cabecalhos)
                except httpx.HTTPError as e:
                    erro = ErroDaLLM(f"Sem conexão com a API ({e.__class__.__name__}).", passageiro=True)
                else:
                    if r.status_code < 400:
                        return r.json()
                    erro = _erro_http(r)
                if not erro.passageiro or tentativa == TENTATIVAS - 1:
                    raise erro
                await asyncio.sleep(2 ** tentativa * 2)
        finally:
            if self._cliente is None:
                await cliente.aclose()
        raise ErroDaLLM("Falha na API.")

    # formato Anthropic

    def _corpo_anthropic(self, sistema, mensagens, ferramentas) -> dict:
        msgs = []
        for m in mensagens:
            if m["papel"] == "usuario":
                conteudo = [_imagem_anthropic(i) for i in m.get("imagens", [])]
                if m.get("texto"):
                    conteudo.append({"type": "text", "text": m["texto"]})
                msgs.append({"role": "user", "content": conteudo})
            elif m["papel"] == "assistente":
                conteudo = [{"type": "text", "text": m["texto"]}] if m.get("texto") else []
                conteudo += [{"type": "tool_use", "id": c.id, "name": c.nome, "input": c.argumentos}
                             for c in m.get("chamadas", [])]
                msgs.append({"role": "assistant", "content": conteudo})
            else:
                blocos = []
                for r in m["resultados"]:
                    dentro = [{"type": "text", "text": r.get("texto") or "ok"}]
                    if r.get("imagem"):
                        dentro.append(_imagem_anthropic(r["imagem"]))
                    blocos.append({"type": "tool_result", "tool_use_id": r["id"], "content": dentro,
                                   "is_error": bool(r.get("erro"))})
                msgs.append({"role": "user", "content": blocos})
        return {
            "model": self.modelo,
            "max_tokens": 16000,
            "system": sistema,
            "messages": msgs,
            "tools": [{"name": f.nome, "description": f.descricao, "input_schema": f.parametros} for f in ferramentas],
        }

    @staticmethod
    def _ler_anthropic(dados: dict) -> Resposta:
        if dados.get("stop_reason") == "refusal":
            raise ErroDaLLM("O modelo recusou o pedido.")
        r = Resposta()
        for b in dados.get("content", []):
            if b.get("type") == "text":
                r.texto += b.get("text", "")
            elif b.get("type") == "tool_use":
                r.chamadas.append(Chamada(b["id"], b["name"], b.get("input") or {}))
        uso = dados.get("usage") or {}
        r.tokens_entrada, r.tokens_saida = uso.get("input_tokens", 0), uso.get("output_tokens", 0)
        return r

    # formato OpenAI (e compatíveis)

    def _corpo_openai(self, sistema, mensagens, ferramentas) -> dict:
        msgs = [{"role": "system", "content": sistema}]
        for m in mensagens:
            if m["papel"] == "usuario":
                partes = [{"type": "text", "text": m.get("texto") or ""}]
                partes += [_imagem_openai(i) for i in m.get("imagens", [])]
                msgs.append({"role": "user", "content": partes})
            elif m["papel"] == "assistente":
                msg = {"role": "assistant", "content": m.get("texto") or None}
                if m.get("chamadas"):
                    msg["tool_calls"] = [{"id": c.id, "type": "function",
                                          "function": {"name": c.nome, "arguments": json.dumps(c.argumentos)}}
                                         for c in m["chamadas"]]
                msgs.append(msg)
            else:
                imagens = []
                for r in m["resultados"]:
                    msgs.append({"role": "tool", "tool_call_id": r["id"], "content": r.get("texto") or "ok"})
                    if r.get("imagem"):
                        imagens.append(r["imagem"])
                # Nem toda API aceita imagem no resultado de ferramenta: a foto vai numa mensagem do usuário logo depois.
                if imagens:
                    msgs.append({"role": "user", "content": [{"type": "text", "text": "Tela atual:"}]
                                 + [_imagem_openai(i) for i in imagens]})
        corpo = {"model": self.modelo, "messages": msgs, "max_tokens": 4096}
        if ferramentas:
            corpo["tools"] = [{"type": "function", "function": {"name": f.nome, "description": f.descricao,
                                                                "parameters": f.parametros}} for f in ferramentas]
        return corpo

    @staticmethod
    def _ler_openai(dados: dict) -> Resposta:
        escolhas = dados.get("choices") or []
        if not escolhas:
            raise ErroDaLLM("A API respondeu sem conteúdo.")
        msg = escolhas[0].get("message") or {}
        r = Resposta(texto=msg.get("content") or "")
        for c in msg.get("tool_calls") or []:
            fn = c.get("function") or {}
            try:
                args = json.loads(fn.get("arguments") or "{}")
            except json.JSONDecodeError:
                args = {}
            r.chamadas.append(Chamada(c.get("id") or fn.get("name", ""), fn.get("name", ""), args if isinstance(args, dict) else {}))
        uso = dados.get("usage") or {}
        r.tokens_entrada, r.tokens_saida = uso.get("prompt_tokens", 0), uso.get("completion_tokens", 0)
        return r


def _imagem_anthropic(i: dict) -> dict:
    return {"type": "image", "source": {"type": "base64", "media_type": i["mime"], "data": i["dados"]}}


def _imagem_openai(i: dict) -> dict:
    return {"type": "image_url", "image_url": {"url": f"data:{i['mime']};base64,{i['dados']}"}}


def _erro_http(r: httpx.Response) -> ErroDaLLM:
    try:
        detalhe = r.json()
        detalhe = (detalhe.get("error") or {}).get("message") if isinstance(detalhe.get("error"), dict) else detalhe.get("error") or detalhe
    except ValueError:
        detalhe = r.text[:300]
    s = r.status_code
    if s in (401, 403):
        return ErroDaLLM("A chave da API foi recusada. Confira nas Configurações.")
    if s == 404:
        return ErroDaLLM(f"Modelo ou endereço não encontrado: {detalhe}")
    if s == 429 or s >= 500:
        return ErroDaLLM(f"A API está ocupada ({s}). Tentando de novo.", passageiro=True)
    return ErroDaLLM(f"A API recusou o pedido ({s}): {detalhe}")

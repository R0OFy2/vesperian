import asyncio
import json

import httpx
import pytest

from vesperian.llm import LLM, Chamada, ErroDaLLM, Ferramenta

FERR = [Ferramenta("clicar", "Clica", {"type": "object", "properties": {"x": {"type": "integer"}}, "required": ["x"]})]
IMG = {"mime": "image/jpeg", "dados": "QUJD"}
CONVERSA = [
    {"papel": "usuario", "texto": "Pedido", "imagens": [IMG]},
    {"papel": "assistente", "texto": "vou clicar", "chamadas": [Chamada("t1", "clicar", {"x": 1})]},
    {"papel": "ferramenta", "resultados": [{"id": "t1", "texto": "ok", "imagem": IMG}]},
]


def cliente(resposta: dict, guardar: list, status=200):
    def tratar(req: httpx.Request):
        guardar.append((str(req.url), dict(req.headers), json.loads(req.content)))
        return httpx.Response(status, json=resposta)
    return httpx.AsyncClient(transport=httpx.MockTransport(tratar))


def test_formato_anthropic():
    pedidos = []
    resp = {"content": [{"type": "text", "text": "ok"}, {"type": "tool_use", "id": "t2", "name": "clicar", "input": {"x": 5}}],
            "stop_reason": "tool_use", "usage": {"input_tokens": 10, "output_tokens": 3}}
    llm = LLM("anthropic", "chave-x", cliente=cliente(resp, pedidos))
    r = asyncio.run(llm.responder("sis", CONVERSA, FERR))
    url, cab, corpo = pedidos[0]
    assert url.endswith("/v1/messages") and cab["x-api-key"] == "chave-x"
    assert corpo["model"] == "claude-opus-5-5" and "temperature" not in corpo
    assert corpo["messages"][2]["content"][0]["type"] == "tool_result"
    assert corpo["tools"][0]["input_schema"]["required"] == ["x"]
    assert r.chamadas[0].argumentos == {"x": 5} and r.texto == "ok"


def test_formato_openai_compativel():
    pedidos = []
    resp = {"choices": [{"message": {"content": None, "tool_calls": [
        {"id": "c1", "type": "function", "function": {"name": "clicar", "arguments": "{\"x\": 7}"}}]}}]}
    llm = LLM("ollama", modelo="qwen-vl", cliente=cliente(resp, pedidos))
    r = asyncio.run(llm.responder("sis", CONVERSA, FERR))
    url, cab, corpo = pedidos[0]
    assert url == "http://localhost:11434/v1/chat/completions" and "authorization" not in cab
    papeis = [m["role"] for m in corpo["messages"]]
    assert papeis == ["system", "user", "assistant", "tool", "user"], "a foto do resultado vai numa mensagem do usuário"
    assert r.chamadas[0].nome == "clicar" and r.chamadas[0].argumentos == {"x": 7}


def test_chave_recusada():
    llm = LLM("openai", "errada", modelo="m", cliente=cliente({"error": {"message": "bad"}}, [], status=401))
    with pytest.raises(ErroDaLLM, match="chave"):
        asyncio.run(llm.responder("s", CONVERSA, []))


def test_sem_modelo():
    with pytest.raises(ErroDaLLM):
        LLM("openai", "k")

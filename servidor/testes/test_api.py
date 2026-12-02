import asyncio

import httpx

from conftest import FOTO, LLMRoteiro
from vesperian import config
from vesperian.app import criar_app


def test_fluxo_http_do_agente_e_painel(dados):
    async def cenario():
        llm = LLMRoteiro([("tecla", {"teclas": "enter"})])
        app = criar_app(dados, fabrica_llm=lambda: llm)
        token = config.carregar().token_do_painel
        transporte = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transporte, base_url="http://t") as c:
            assert (await c.get("/api/estado")).status_code == 401
            c.headers["x-token"] = token
            r = await c.put("/api/config", json={"provedor": "openai", "modelo": "m", "chave": "sk-segredo-1234"})
            assert r.json()["chave"].endswith("1234") and "segredo" not in r.text
            passe = (await c.post("/api/agentes", json={"nome": "vm1"})).json()["passe"]
            ag = {"Authorization": "Agente " + passe}
            assert (await c.post("/api/agente/entrar", json={"capacidades": []})).status_code == 401
            r = await c.post("/api/agente/entrar", json={"maquina": "VM", "capacidades": [], "tela": {"l": 1366, "a": 768}}, headers=ag)
            assert r.json()["nome"] == "vm1"

            async def pc():
                while True:
                    cmd = (await c.post("/api/agente/proximo", headers=ag)).json()["comando"]
                    if cmd:
                        res = {"id": cmd["id"], "ok": True, "janela": {"titulo": "x"}}
                        if cmd["tipo"] == "foto":
                            res.update(foto=FOTO)
                        await c.post("/api/agente/resultado", json=res, headers=ag)

            laco = asyncio.create_task(pc())
            id_t = (await c.post("/api/tarefas", json={"modo": "direto", "pedido": "Aperte enter"})).json()["id"]
            for _ in range(200):
                t = (await c.get(f"/api/tarefas/{id_t}")).json()
                if t["situacao"] == "feita":
                    break
                await asyncio.sleep(0.05)
            laco.cancel()
            return t

    t = asyncio.run(asyncio.wait_for(cenario(), 30))
    assert t["situacao"] == "feita"
    assert any(p["tipo"] == "tecla" for p in t["passos"])


def test_chave_nunca_volta_inteira(dados):
    cfg = config.carregar()
    cfg.chave = "sk-abcdefghijk"
    config.salvar(cfg)
    assert "abcdef" not in str(config.carregar().publica())

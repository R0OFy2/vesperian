import asyncio
import tempfile
from pathlib import Path

import pytest

from vesperian.ferramentas import PrecisaDePermissao
from vesperian.navegador import MesaDoNavegador, Navegador, achar_chrome, endereco_permitido

PAGINA = """data:text/html,<html><title>Teste</title><body style='margin:0'>
<input id=t style='position:absolute;left:10px;top:10px;width:200px;height:30px'>
<input id=s type=password style='position:absolute;left:10px;top:60px;width:200px;height:30px'>
<button id=b onclick="document.title='clicou'" style='position:absolute;left:10px;top:110px;width:120px;height:40px'>Enviar</button>
</body></html>"""


def test_enderecos_internos_sao_recusados():
    assert endereco_permitido("http://localhost:8765/api")
    assert endereco_permitido("http://10.0.2.2:8765")
    assert endereco_permitido("file:///c:/windows")
    assert endereco_permitido("https://example.com") is None


@pytest.mark.skipif(not achar_chrome(), reason="sem Chrome")
def test_navegador_de_verdade():
    async def cenario():
        nav = Navegador(achar_chrome(), Path(tempfile.mkdtemp()))
        await nav.abrir()
        mesa = MesaDoNavegador(nav)
        try:
            await nav.cdp("Page.navigate", url=PAGINA)
            await asyncio.sleep(1)
            estado, foto = await mesa.foto()
            assert "Teste" in estado and foto["dados"]
            await mesa.executar("clicar", {"x": 50, "y": 25}, True, False)
            await mesa.executar("digitar", {"texto": "olá"}, True, False)
            assert await nav.avaliar("document.getElementById('t').value") == "olá"
            await mesa.executar("clicar", {"x": 50, "y": 75}, True, False)
            texto, _ = await mesa.executar("digitar", {"texto": "x"}, True, False)
            assert "senha" in texto
            with pytest.raises(PrecisaDePermissao):
                await mesa.executar("clicar", {"x": 50, "y": 130}, True, False)
            await mesa.executar("clicar", {"x": 50, "y": 130}, True, True)
            assert await nav.avaliar("document.title") == "clicou"
            pagina, _ = await mesa.executar("ler_pagina", {}, True, False)
            assert "(campo de senha)" in pagina and "Enviar" in pagina
        finally:
            await mesa.fechar()

    asyncio.run(asyncio.wait_for(cenario(), 60))

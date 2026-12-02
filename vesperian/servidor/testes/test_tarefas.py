import asyncio


from conftest import LLMRoteiro, PCDeMentira, montar
from vesperian.llm import Resposta


def rodar(coro):
    return asyncio.run(asyncio.wait_for(coro, 20))


def test_modo_direto_executa_e_termina(mundo):
    async def cenario():
        banco, agentes, _ = mundo
        id_a, passe = agentes.criar("vm1")
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
        pc.ligar()
        llm = LLMRoteiro([
            ("abrir_programa", {"nome": "Bloco de Notas"}),
            ("digitar", {"texto": "lista de compras"}),
            ("tecla", {"teclas": "ctrl+s"}),
            ("terminar", {"resumo": "Lista escrita e salva.", "deu_certo": True}),
        ])
        tarefas = montar(mundo, llm)
        id_t = tarefas.criar("direto", "Escreva uma lista de compras no Bloco de Notas")
        t = await tarefas.esperar(id_t)
        pc.desligar()
        return t, pc.comandos, llm, banco

    t, comandos, llm, banco = rodar(cenario())
    assert t["situacao"] == "feita"
    assert t["resultado"] == "Lista escrita e salva."
    tipos = [c["tipo"] for c in comandos]
    assert "abrir_programa" in tipos and "digitar" in tipos and "tecla" in tipos
    assert llm.recebido[0]["mensagens"][0]["imagens"], "a primeira mensagem leva a foto da tela"
    assert "terminar" in llm.recebido[0]["ferramentas"]
    licao = banco.um("select * from licao")
    assert licao and "salva" in licao["texto"], "o resultado vira lição para as próximas tarefas"


def test_acao_seria_pede_permissao_e_negar_nao_clica(mundo):
    async def cenario():
        _, agentes, _ = mundo
        _, passe = agentes.criar("vm1")
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe), alvo="Enviar")
        pc.ligar()
        llm = LLMRoteiro([("clicar", {"x": 10, "y": 20})])
        tarefas = montar(mundo, llm)
        id_t = tarefas.criar("direto", "Mande o formulário")
        for _ in range(100):
            await asyncio.sleep(0.05)
            if tarefas.banco.tarefa(id_t)["situacao"] == "esperando_permissao":
                break
        t = tarefas.banco.tarefa(id_t)
        tarefas.sinalizar(id_t, "negar")
        final = await tarefas.esperar(id_t)
        pc.desligar()
        return t, final, pc.comandos

    t, final, comandos = rodar(cenario())
    assert t["situacao"] == "esperando_permissao"
    assert "Enviar" in t["pergunta"]
    assert not [c for c in comandos if c["tipo"] == "clicar"], "negado: o clique não acontece"
    assert final["situacao"] == "feita"


def test_pedir_ajuda_espera_a_pessoa(mundo):
    async def cenario():
        _, agentes, _ = mundo
        _, passe = agentes.criar("vm1")
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
        pc.ligar()
        llm = LLMRoteiro([("pedir_ajuda", {"motivo": "A página pede senha."})])
        tarefas = montar(mundo, llm)
        id_t = tarefas.criar("direto", "Entre no site")
        for _ in range(100):
            await asyncio.sleep(0.05)
            if tarefas.banco.tarefa(id_t)["situacao"] == "esperando_voce":
                break
        meio = tarefas.banco.tarefa(id_t)
        tarefas.sinalizar(id_t, "continuar")
        final = await tarefas.esperar(id_t)
        pc.desligar()
        return meio, final

    meio, final = rodar(cenario())
    assert meio["pergunta"] == "A página pede senha."
    assert final["situacao"] == "feita"


def test_repeticao_e_barrada(mundo):
    async def cenario():
        _, agentes, _ = mundo
        _, passe = agentes.criar("vm1")
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
        pc.ligar()
        llm = LLMRoteiro([("tecla", {"teclas": "f5"})] * 3)
        tarefas = montar(mundo, llm)
        t = await tarefas.esperar(tarefas.criar("direto", "Atualize"))
        pc.desligar()
        return t, pc.comandos, llm

    t, comandos, llm = rodar(cenario())
    assert len([c for c in comandos if c["tipo"] == "tecla"]) == 2
    ultimo = llm.recebido[3]["mensagens"][-1]["resultados"][0]["texto"]
    assert "repetiu" in ultimo


def test_continuar_de_onde_parou(mundo):
    async def cenario():
        banco, agentes, _ = mundo
        _, passe = agentes.criar("vm1")
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
        pc.ligar()
        tarefas = montar(mundo, LLMRoteiro([]))
        banco.criar_tarefa("t1", "direto", "Preencha a planilha", None)
        banco.atualizar_tarefa("t1", situacao="rodando", retomada={"passos": 7, "notas": ["Já abri a planilha."]})
        tarefas.ao_ligar()
        parada = banco.tarefa("t1")["situacao"]
        llm = LLMRoteiro([])
        tarefas.fabrica_llm = lambda: llm
        tarefas.sinalizar("t1", "continuar")
        final = await tarefas.esperar("t1")
        pc.desligar()
        return parada, final, llm

    parada, final, llm = rodar(cenario())
    assert parada == "interrompida"
    primeira = llm.recebido[0]["mensagens"][0]["texto"]
    assert "Já abri a planilha." in primeira and "Continue de onde parou" in primeira
    assert final["situacao"] == "feita"


def test_gerente_divide_entre_computadores(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = []
        for n in ("vm1", "vm2"):
            _, passe = agentes.criar(n)
            pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
            pc.ligar()
            pcs.append(pc)
        plano = Resposta(texto='[{"pedido": "Parte A", "modo": "direto"}, {"pedido": "Parte B", "modo": "direto"}]')
        llm = LLMRoteiro([plano])
        tarefas = montar(mundo, llm)
        id_g = tarefas.criar("gerente", "Faça A e B")
        t = await tarefas.esperar(id_g)
        await asyncio.sleep(0.1)
        detalhe = tarefas.detalhe(id_g)
        for pc in pcs:
            pc.desligar()
        return t, detalhe

    t, detalhe = rodar(cenario())
    assert t["situacao"] == "feita"
    assert [p["pedido"] for p in detalhe["partes"]] == ["Parte A", "Parte B"]
    assert len({p["agente_id"] for p in detalhe["partes"]}) == 2, "cada parte num computador"


def test_parar(mundo):
    async def cenario():
        _, agentes, _ = mundo
        tarefas = montar(mundo, LLMRoteiro([]))
        id_t = tarefas.criar("direto", "Sem computador no ar, fica na fila")
        await asyncio.sleep(0.1)
        tarefas.sinalizar(id_t, "parar")
        return await tarefas.esperar(id_t)

    assert rodar(cenario())["situacao"] == "parada"

import asyncio

from conftest import LLMRoteiro, PCDeMentira, montar
from vesperian import config as configuracao
from vesperian.llm import Resposta


def rodar(coro):
    return asyncio.run(asyncio.wait_for(coro, 30))


def ligar_pcs(agentes, nomes):
    pcs = []
    for n in nomes:
        _, passe = agentes.criar(n)
        pc = PCDeMentira(agentes, agentes.pelo_passe(passe))
        pc.ligar()
        pcs.append(pc)
    return pcs


def plano(*partes):
    return Resposta(texto="[" + ", ".join(f'{{"pedido": "{p}", "modo": "direto"}}' for p in partes) + "]")


def test_gerente_responde_a_duvida_sem_chamar_a_pessoa(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        llm = LLMRoteiro([
            plano("Exporte o relatório"),
            ("pedir_ajuda", {"motivo": "Qual menu uso para exportar?"}),
            Resposta(texto='{"resposta": "Use Arquivo > Exportar."}'),
            ("terminar", {"resumo": "Exportado.", "deu_certo": True}),
            Resposta(texto='{"ok": true}'),
        ])
        tarefas = montar(mundo, llm)
        id_g = tarefas.criar("gerente", "Exporte o relatório")
        t = await tarefas.esperar(id_g)
        for pc in pcs:
            pc.desligar()
        return t, llm

    t, llm = rodar(cenario())
    assert t["situacao"] == "feita"
    supervisor = llm.recebido[2]
    assert "Qual menu" in supervisor["mensagens"][0]["texto"] and supervisor["mensagens"][0]["imagens"]
    resposta = llm.recebido[3]["mensagens"][-1]["resultados"][0]["texto"]
    assert "Arquivo > Exportar" in resposta


def test_sem_avanco_o_gerente_remaneja_para_outro_pc(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1", "vm2"])
        duvida = ("pedir_ajuda", {"motivo": "Não acho o botão de exportar."})
        sup = Resposta(texto='{"resposta": "Procure no menu Arquivo."}')
        llm = LLMRoteiro([plano("Exporte"), duvida, sup, duvida, sup, duvida, sup, duvida])
        tarefas = montar(mundo, llm)
        id_g = tarefas.criar("gerente", "Exporte")
        t = await tarefas.esperar(id_g)
        for pc in pcs:
            pc.desligar()
        return t, tarefas.detalhe(id_g), llm, [len(p.comandos) for p in pcs]

    t, detalhe, llm, comandos = rodar(cenario())
    assert t["situacao"] == "feita"
    assert any(p["tipo"] == "remanejar" for p in detalhe["passos"])
    assert all(comandos), "a parte passou pelos dois computadores"
    recomeco = llm.recebido[8]["mensagens"][0]["texto"]
    assert "Instrução do gerente" in recomeco and "outro caminho" in recomeco


def test_gerente_confere_e_manda_completar(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        llm = LLMRoteiro([
            plano("Baixe os relatórios de janeiro e fevereiro"),
            ("terminar", {"resumo": "Baixei janeiro.", "deu_certo": True}),
            Resposta(texto='{"ok": false, "falta": "o relatório de fevereiro"}'),
            ("terminar", {"resumo": "Baixei fevereiro também.", "deu_certo": True}),
            Resposta(texto='{"ok": true}'),
        ])
        tarefas = montar(mundo, llm)
        t = await tarefas.esperar(tarefas.criar("gerente", "Baixe os relatórios"))
        for pc in pcs:
            pc.desligar()
        return t, llm

    t, llm = rodar(cenario())
    assert t["situacao"] == "feita" and "fevereiro também" in t["resultado"]
    assert "Ainda falta completar: o relatório de fevereiro" in llm.recebido[3]["mensagens"][0]["texto"]


def test_nada_feito_nao_vira_terminei(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        llm = LLMRoteiro([plano("Parte única"), ("terminar", {"resumo": "O site não abriu.", "deu_certo": False})])
        tarefas = montar(mundo, llm)
        t = await tarefas.esperar(tarefas.criar("gerente", "Faça a parte única"))
        for pc in pcs:
            pc.desligar()
        return t

    t = rodar(cenario())
    assert t["situacao"] == "parada" and "Nenhuma parte" in t["erro"]


def test_mural_responde_com_o_andamento(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        llm = LLMRoteiro([("terminar", {"resumo": "Feito.", "deu_certo": True}), Resposta(texto="Já terminei.")])
        tarefas = montar(mundo, llm)
        id_t = tarefas.criar("direto", "Abra a calculadora")
        await tarefas.esperar(id_t)
        resposta = await tarefas.mensagem(id_t, "falta muito?")
        for pc in pcs:
            pc.desligar()
        return resposta, llm, tarefas.detalhe(id_t)

    resposta, llm, detalhe = rodar(cenario())
    assert resposta == "Já terminei."
    assert "1 de 1 partes feitas" in llm.recebido[1]["mensagens"][0]["texto"]
    assert [m["autor"] for m in detalhe["mural"]] == ["pessoa", "gerente"]


def test_resposta_da_pessoa_volta_da_memoria(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        duvida = ("pedir_ajuda", {"motivo": "Em qual pasta devo salvar o relatório mensal?"})
        llm = LLMRoteiro([duvida])
        tarefas = montar(mundo, llm)
        id_1 = tarefas.criar("direto", "Salve o relatório")
        for _ in range(100):
            await asyncio.sleep(0.05)
            if tarefas.banco.tarefa(id_1)["situacao"] == "esperando_voce":
                break
        tarefas.sinalizar(id_1, "continuar", "Salve em Documentos\\Relatórios")
        await tarefas.esperar(id_1)
        llm2 = LLMRoteiro([duvida])
        tarefas.fabrica_llm = lambda: llm2
        t2 = await tarefas.esperar(tarefas.criar("direto", "Salve o relatório de novo"))
        for pc in pcs:
            pc.desligar()
        return t2, llm2

    t2, llm2 = rodar(cenario())
    assert t2["situacao"] == "feita"
    assert "Documentos" in llm2.recebido[1]["mensagens"][-1]["resultados"][0]["texto"]


def test_certificado_liberado_nao_para(mundo):
    async def cenario():
        cfg = configuracao.carregar()
        cfg.certificado_liberado = True
        configuracao.salvar(cfg)
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        llm = LLMRoteiro([("pedir_ajuda", {"motivo": "Posso entrar pelo certificado digital?"})])
        tarefas = montar(mundo, llm)
        t = await tarefas.esperar(tarefas.criar("direto", "Entre no portal"))
        for pc in pcs:
            pc.desligar()
        return t, llm

    t, llm = rodar(cenario())
    assert t["situacao"] == "feita"
    assert "Autorizado" in llm.recebido[1]["mensagens"][-1]["resultados"][0]["texto"]
    assert "Login por certificado digital está autorizado" in llm.recebido[0]["sistema"]


def test_caminho_que_deu_certo_ganha_pontos_e_vira_mapa(mundo):
    async def cenario():
        _, agentes, _ = mundo
        pcs = ligar_pcs(agentes, ["vm1"])
        passos = [("abrir_programa", {"nome": "Calculadora"}), ("clicar", {"x": 5, "y": 5}),
                  ("terminar", {"resumo": "ok", "deu_certo": True})]
        tarefas = montar(mundo, LLMRoteiro(list(passos)))
        await tarefas.esperar(tarefas.criar("direto", "Some dois números na calculadora"))
        tarefas.fabrica_llm = lambda: LLMRoteiro(list(passos))
        await tarefas.esperar(tarefas.criar("direto", "Some dois números na calculadora"))
        llm3 = LLMRoteiro(list(passos))
        tarefas.fabrica_llm = lambda: llm3
        await tarefas.esperar(tarefas.criar("direto", "Calcule a média na calculadora"))
        for pc in pcs:
            pc.desligar()
        return tarefas.caminhos.listar(), llm3

    caminhos, llm3 = rodar(cenario())
    assert caminhos[0]["pontos"] == 4 and caminhos[0]["passos"] == ["abrir o programa Calculadora", 'clicar em "OK"']
    abriu = llm3.recebido[1]["mensagens"][-1]["resultados"][0]["texto"]
    assert "Mapa da memória" in abriu and 'clicar em "OK"' in abriu

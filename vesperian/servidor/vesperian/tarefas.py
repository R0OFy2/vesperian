"""Roda as tarefas: Modo Direto, Modo Explorar, Navegador e Gerente."""
import asyncio
import json
import math
import re
import time
import uuid
from dataclasses import dataclass, field

from . import config as configuracao
from .agentes import AgenteForaDoAr, Agentes
from .aprendizado import Aprendizado, palavras
from .banco import Banco
from .caminhos import Caminhos, passo_do_caminho
from .ferramentas import CONTROLE, MesaDoPC, PrecisaDePermissao, sem_acento
from .llm import LLM, ErroDaLLM, Ferramenta
from .prompts import CONFERENCIA, MURAL, SUPERVISOR, prompt_do_gerente, prompt_do_sistema

ATIVAS = ("na_fila", "rodando", "esperando_voce", "esperando_permissao")
REPETICOES_MAXIMAS = 3
RESPOSTAS_SEM_FERRAMENTA = 2
RESPOSTAS_DO_GERENTE = 40
SEM_AVANCO_PARA_REMANEJAR = 3
PASSOS_DE_AVANCO = 3
REMANEJOS_MAXIMOS = 3
CONFERENCIAS_MAXIMAS = 2
SEMELHANCA_DA_RESPOSTA = 0.7
ABRE_SISTEMA = ("abrir_programa", "abrir_site", "ir_para", "ativar_janela")

SO_DA_PESSOA = re.compile(r"senha|\bpin\b|captcha|nao sou (?:um )?robo|\bsms\b|codigo (?:de )?(?:verificacao|seguranca|"
                          r"acesso|confirmacao)|codigo enviado|autenticador|duas etapas|\btoken\b")
SESSAO_EXPIRADA = re.compile(r"sessao (?:expirada|expirou|encerrada|finalizada)|login expirado|faca (?:o )?login novamente|"
                             r"entre novamente")
LOGIN_POR_CERTIFICADO = re.compile(r"certificado digital|selecione um certificado|escolha um certificado")


def so_da_pessoa(texto: str) -> bool:
    return bool(SO_DA_PESSOA.search(sem_acento(texto)))


def dica_da_tela(estado: str, certificado: bool) -> str:
    tela = sem_acento(estado)
    if SESSAO_EXPIRADA.search(tela):
        return ("A sessão expirou: clique em Continuar (ou Entrar novamente) e entre de novo"
                + (", pelo certificado digital se o site oferecer." if certificado else "."))
    if certificado and LOGIN_POR_CERTIFICADO.search(tela):
        return ("Login por certificado autorizado: entre por \"certificado digital\" e confirme o certificado instalado. "
                "PIN e senha ficam com a pessoa.")
    return ""


@dataclass
class Controle:
    acordar: asyncio.Event = field(default_factory=asyncio.Event)
    decisao: str | None = None   # continuar | permitir | negar | parar
    texto: str = ""              # a resposta da pessoa, quando ela escreve
    parar: bool = False


class TarefaParada(Exception):
    pass


class Remanejar(Exception):
    """O gerente tira a parte do agente travado e entrega a outro computador, com uma instrução nova."""


class Tarefas:
    def __init__(self, banco: Banco, agentes: Agentes, aprendizado: Aprendizado, fabrica_llm=None, fabrica_navegador=None):
        self.banco = banco
        self.agentes = agentes
        self.aprendizado = aprendizado
        self.caminhos = Caminhos(banco)
        self.fabrica_llm = fabrica_llm or (lambda: LLM.da_configuracao(configuracao.carregar()))
        self.fabrica_navegador = fabrica_navegador
        self._controles: dict[str, Controle] = {}
        self._rodando: dict[str, asyncio.Task] = {}

    # pedidos do painel

    def criar(self, modo: str, pedido: str, agente_id: str | None = None, pai_id: str | None = None) -> str:
        if modo not in ("direto", "explorar", "navegador", "gerente"):
            raise ValueError("modo inválido")
        if not pedido.strip():
            raise ValueError("pedido vazio")
        id_ = uuid.uuid4().hex[:12]
        self.banco.criar_tarefa(id_, modo, pedido.strip()[:8000], agente_id, pai_id)
        self.iniciar(id_)
        return id_

    def iniciar(self, id_: str) -> None:
        if id_ in self._rodando and not self._rodando[id_].done():
            return
        self._controles[id_] = Controle()
        self._rodando[id_] = asyncio.get_running_loop().create_task(self._rodar(id_))

    def sinalizar(self, id_: str, decisao: str, texto: str = "") -> None:
        t = self.banco.tarefa(id_)
        if not t:
            raise KeyError(id_)
        if decisao == "continuar" and t["situacao"] in ("interrompida", "falhou", "parada"):
            self.banco.atualizar_tarefa(id_, situacao="na_fila", erro=None)
            self.iniciar(id_)
            return
        c = self._controles.get(id_)
        if not c:
            return
        if decisao == "parar":
            c.parar = True
            for filho in self.banco.todos("select id from tarefa where pai_id = ?", (id_,)):
                self.sinalizar(filho["id"], "parar")
        c.decisao = decisao
        c.texto = texto.strip()[:2000]
        c.acordar.set()

    def ao_ligar(self) -> None:
        """Tarefas que estavam andando quando o servidor desligou ficam esperando um "Continuar"."""
        for t in self.banco.todos("select id from tarefa where situacao in (%s)" % ",".join("?" * len(ATIVAS)), ATIVAS):
            self.banco.atualizar_tarefa(t["id"], situacao="interrompida")

    def listar(self, limite: int = 100) -> list[dict]:
        return self.banco.todos("select id, modo, pedido, situacao, agente_id, pai_id, criada_em, atualizada_em, "
                                "resultado, erro, pergunta from tarefa order by criada_em desc limit ?", (limite,))

    def detalhe(self, id_: str) -> dict | None:
        t = self.banco.tarefa(id_)
        if t:
            t["passos"] = self.banco.todos("select numero, tipo, detalhe, ok, em from passo where tarefa_id = ? "
                                           "order by numero", (id_,))
            t["partes"] = self.banco.todos("select id, pedido, situacao, resultado, agente_id from tarefa "
                                           "where pai_id = ? order by criada_em", (id_,))
            t["mural"] = self.banco.todos("select autor, texto, em from mural where tarefa_id = ? order by id", (id_,))
        return t

    async def esperar(self, id_: str) -> dict:
        tarefa = self._rodando.get(id_)
        if tarefa:
            await tarefa
        return self.banco.tarefa(id_)

    # execução

    async def _rodar(self, id_: str) -> None:
        t = self.banco.tarefa(id_)
        try:
            if t["modo"] == "gerente":
                await self._gerente(t)
            else:
                await self._laco(t)
        except Remanejar as r:
            self.banco.atualizar_tarefa(id_, situacao="remanejar", erro=str(r), pergunta=None)
        except TarefaParada:
            self.banco.atualizar_tarefa(id_, situacao="parada", pergunta=None)
            self.banco.registrar_passo(id_, "parada", "Parada pela pessoa.")
        except ErroDaLLM as e:
            self.banco.atualizar_tarefa(id_, situacao="falhou", erro=str(e), pergunta=None)
        except AgenteForaDoAr:
            self.banco.atualizar_tarefa(id_, situacao="interrompida", erro="O computador saiu do ar.", pergunta=None)
        except Exception as e:  # nunca deixa a tarefa "rodando" para sempre
            self.banco.atualizar_tarefa(id_, situacao="falhou", erro=str(e) or e.__class__.__name__, pergunta=None)

    def _conferir_parada(self, id_: str) -> None:
        if self._controles[id_].parar:
            raise TarefaParada()

    async def _esperar_pessoa(self, id_: str, situacao: str, pergunta: str) -> str:
        c = self._controles[id_]
        c.acordar.clear()
        c.decisao = None
        c.texto = ""
        self.banco.atualizar_tarefa(id_, situacao=situacao, pergunta=pergunta)
        await c.acordar.wait()
        self._conferir_parada(id_)
        self.banco.atualizar_tarefa(id_, situacao="rodando", pergunta=None)
        return c.decisao or "continuar"

    async def _escolher_agente(self, t: dict) -> str:
        while True:
            self._conferir_parada(t["id"])
            candidatos = [t["agente_id"]] if t["agente_id"] else self.agentes.livres()
            evitar = (t.get("retomada") or {}).get("evitar")
            if evitar in candidatos and len([a for a in candidatos if self.agentes.no_ar(a)]) > 1:
                candidatos.remove(evitar)
            for a in candidatos:
                if a and self.agentes.no_ar(a) and self.agentes.reservar(a, t["id"]):
                    self.banco.atualizar_tarefa(t["id"], agente_id=a)
                    return a
            await asyncio.sleep(2)

    async def _laco(self, t: dict) -> None:
        id_ = t["id"]
        cfg = configuracao.carregar()
        llm = self.fabrica_llm()
        agente_id = None
        if t["modo"] == "navegador":
            if not self.fabrica_navegador:
                raise ErroDaLLM("O Chrome não está disponível neste servidor.")
            mesa = await self.fabrica_navegador(id_)
        else:
            agente_id = await self._escolher_agente(t)
            mesa = MesaDoPC(self.agentes, agente_id)
        self.banco.atualizar_tarefa(id_, situacao="rodando")
        try:
            await self._conversar(t, cfg, llm, mesa)
        finally:
            if agente_id:
                self.agentes.liberar(agente_id, id_)
            if hasattr(mesa, "fechar"):
                await mesa.fechar()

    async def _conversar(self, t: dict, cfg, llm: LLM, mesa) -> None:
        id_ = t["id"]
        ferramentas: list[Ferramenta] = mesa.ferramentas() + CONTROLE
        conhecimento = "\n\n".join(x for x in (self.caminhos.bloco_para_o_prompt(t["pedido"]),
                                               self.aprendizado.bloco_para_o_prompt(t["pedido"])) if x)
        sistema = prompt_do_sistema(t["modo"], conhecimento, navegador=t["modo"] == "navegador",
                                    certificado=cfg.certificado_liberado)
        memoria = dict(t.get("retomada") or {})
        passos = int(memoria.get("passos", 0))
        notas: list[str] = list(memoria.get("notas", []))
        caminho: list[str] = list(memoria.get("caminho", []))
        mapas_vistos: set[str] = set()

        texto_inicial = f"Pedido: {t['pedido']}"
        if passos:
            texto_inicial += (f"\n\nVocê já trabalhou nesta tarefa ({passos} ações) e foi interrompido. O que você "
                              "anotou até agora:\n- " + "\n- ".join(notas[-8:] or ["(nada)"]) +
                              "\nContinue de onde parou, a partir da tela atual, sem refazer o que já foi feito.")
        if memoria.get("instrucao"):
            texto_inicial += f"\n\nInstrução do gerente: {memoria['instrucao']}"
        estado, foto = await mesa.foto()
        ultima_dica = dica_da_tela(estado, cfg.certificado_liberado)
        mensagens = [{"papel": "usuario", "texto": texto_inicial + "\n\n" + estado + _linha(ultima_dica),
                      "imagens": [foto] if foto else []}]
        repetidas: list[str] = []
        sem_ferramenta = 0

        while passos < cfg.passos_maximos:
            self._conferir_parada(id_)
            _podar_fotos(mensagens, cfg.fotos_na_conversa)
            resp = await llm.responder(sistema, mensagens, ferramentas)
            mensagens.append({"papel": "assistente", "texto": resp.texto, "chamadas": resp.chamadas})
            if resp.texto.strip():
                notas.append(resp.texto.strip()[:300])
                self.banco.registrar_passo(id_, "pensamento", resp.texto.strip())

            if not resp.chamadas:
                sem_ferramenta += 1
                if sem_ferramenta > RESPOSTAS_SEM_FERRAMENTA:
                    self._finalizar(t, resp.texto or "Terminou sem resumo.", True, caminho)
                    return
                mensagens.append({"papel": "usuario", "texto": "Use uma ferramenta para agir, ou terminar se acabou."})
                continue
            sem_ferramenta = 0

            resultados = []
            mudou = False
            for ch in resp.chamadas:
                self._conferir_parada(id_)
                passos += 1
                a = ch.argumentos or {}
                if ch.nome == "terminar":
                    self._finalizar(t, str(a.get("resumo") or ""), bool(a.get("deu_certo", True)), caminho)
                    return
                if ch.nome == "anotar":
                    self.aprendizado.anotar(str(a.get("assunto") or "geral"), str(a.get("nota") or ""))
                    self.banco.registrar_passo(id_, "anotar", f"{a.get('assunto')}: {a.get('nota')}", True)
                    resultados.append({"id": ch.id, "texto": "Anotado."})
                    continue
                if ch.nome == "como_ja_fiz":
                    resposta = self.caminhos.consultar(str(a.get("objetivo") or t["pedido"]))
                    self.banco.registrar_passo(id_, "como_ja_fiz", resposta, True)
                    resultados.append({"id": ch.id, "texto": resposta})
                    continue
                if ch.nome == "pedir_ajuda":
                    motivo = str(a.get("motivo") or "Preciso de ajuda.")
                    self.banco.registrar_passo(id_, "pedir_ajuda", motivo)
                    resposta = await self._ajuda(t, motivo, mesa, memoria)
                    resultados.append({"id": ch.id, "texto": resposta})
                    mudou = True
                    continue
                if ch.nome == "ver_tela":
                    resultados.append({"id": ch.id, "texto": "Foto a seguir."})
                    mudou = True
                    continue

                assinatura = ch.nome + json.dumps(a, sort_keys=True)
                repetidas = (repetidas + [assinatura])[-REPETICOES_MAXIMAS:]
                if len(repetidas) == REPETICOES_MAXIMAS and len(set(repetidas)) == 1:
                    resultados.append({"id": ch.id, "texto": "Você repetiu a mesma ação 3 vezes seguidas sem efeito. "
                                       "Tente outro caminho ou use pedir_ajuda.", "erro": True})
                    repetidas = []
                    continue

                try:
                    texto, mudou_agora = await mesa.executar(ch.nome, a, cfg.modo_seguro, permitido=False)
                except PrecisaDePermissao as p:
                    self.banco.registrar_passo(id_, "permissao", f"Pedindo permissão para {p.descricao}.")
                    decisao = await self._esperar_pessoa(id_, "esperando_permissao", f"Posso {p.descricao}?")
                    if decisao == "permitir":
                        texto, mudou_agora = await mesa.executar(ch.nome, a, cfg.modo_seguro, permitido=True)
                    else:
                        texto, mudou_agora = "A pessoa não permitiu essa ação. Siga sem ela ou termine.", False
                ok = not texto.startswith("Erro")
                self.banco.registrar_passo(id_, ch.nome, _descrever(ch.nome, a) + " → " + texto, ok)
                if ok:
                    passo = passo_do_caminho(ch.nome, a, getattr(mesa, "ultimo_alvo", ""))
                    if passo:
                        caminho.append(passo)
                    if ch.nome in ABRE_SISTEMA:
                        nome = str(a.get("nome") or a.get("endereco") or a.get("titulo") or "")
                        mapa = "" if nome in mapas_vistos else self.caminhos.mapa_do_sistema(nome)
                        if mapa:
                            mapas_vistos.add(nome)
                            texto += "\n" + mapa
                resultados.append({"id": ch.id, "texto": texto, "erro": not ok})
                mudou = mudou or mudou_agora

            if mudou and resultados:
                estado, foto = await mesa.foto()
                dica = dica_da_tela(estado, cfg.certificado_liberado)
                resultados[-1]["texto"] += "\n" + estado + ("" if dica == ultima_dica else _linha(dica))
                resultados[-1]["imagem"] = foto
                ultima_dica = dica
            mensagens.append({"papel": "ferramenta", "resultados": resultados})
            memoria.update(passos=passos, notas=notas[-12:], caminho=caminho[-60:])
            self.banco.atualizar_tarefa(id_, retomada=memoria)

        self._finalizar(t, f"Parei depois de {passos} ações sem terminar (limite nas Configurações).", False, caminho)

    def _finalizar(self, t: dict, resumo: str, deu_certo: bool, caminho: list[str]) -> None:
        id_ = t["id"]
        self.banco.atualizar_tarefa(id_, situacao="feita" if deu_certo else "falhou", resultado=resumo, pergunta=None,
                                    erro=None if deu_certo else resumo)
        self.banco.registrar_passo(id_, "terminar", resumo, deu_certo)
        if t["modo"] == "explorar":
            if deu_certo and resumo.strip():
                self.aprendizado.guardar_mapa(_programa_do_pedido(t["pedido"]), resumo)
            return
        self.caminhos.registrar(t["pedido"], caminho, deu_certo)
        if resumo.strip():
            self.aprendizado.anotar(t["pedido"][:80], resumo[:600], deu_certo)

    # ajuda: memória, certificado, gerente e, por último, a pessoa

    async def _ajuda(self, t: dict, motivo: str, mesa, memoria: dict) -> str:
        id_ = t["id"]
        if not so_da_pessoa(motivo):
            if configuracao.carregar().certificado_liberado and "certificado" in sem_acento(motivo):
                self.banco.registrar_passo(id_, "resposta", "Login por certificado autorizado nas Configurações.", True)
                return "Autorizado: entre pelo certificado digital instalado e siga com o pedido."
            lembrada = self._resposta_parecida(motivo, memoria.setdefault("lembradas", []))
            if lembrada:
                self.banco.registrar_passo(id_, "memoria", lembrada, True)
                return f"Você já recebeu esta resposta para uma dúvida parecida: {lembrada}"
            if t.get("pai_id"):
                resposta = await self._supervisor(t, motivo, mesa, memoria)
                if resposta:
                    return resposta
        await self._esperar_pessoa(id_, "esperando_voce", motivo)
        texto = self._controles[id_].texto
        if texto:
            self.banco.executar("insert into resposta (palavras, pergunta, texto, em) values (?, ?, ?, ?)",
                                (" ".join(sorted(palavras(motivo))), motivo[:500], texto, time.time()))
            self.banco.registrar_passo(id_, "resposta", texto, True)
            return f"A pessoa respondeu: {texto}\nConfira a tela e siga."
        return "A pessoa resolveu e mandou continuar. Confira a tela."

    def _resposta_parecida(self, motivo: str, usadas: list) -> str:
        alvo = palavras(motivo)
        if len(alvo) < 3:
            return ""
        for r in self.banco.todos("select * from resposta order by em desc limit 300"):
            dela = set(r["palavras"].split())
            if r["id"] not in usadas and len(alvo & dela) / len(alvo | dela) >= SEMELHANCA_DA_RESPOSTA:
                usadas.append(r["id"])
                return r["texto"]
        return ""

    async def _supervisor(self, t: dict, motivo: str, mesa, memoria: dict) -> str | None:
        """O gerente responde a dúvida do agente olhando a tela. None = só a pessoa resolve."""
        id_ = t["id"]
        feitos = self.banco.um("select count(*) as n from passo where tarefa_id = ? and ok = 1 and tipo not in "
                               "('gerente', 'resposta', 'memoria', 'como_ja_fiz', 'anotar')", (id_,))["n"]
        respostas = int(memoria.get("respostas", 0))
        parado = respostas > 0 and feitos - int(memoria.get("passos_vistos", 0)) < PASSOS_DE_AVANCO
        memoria["sem_avanco"] = int(memoria.get("sem_avanco", 0)) + 1 if parado else 0
        memoria["passos_vistos"] = feitos
        if memoria["sem_avanco"] >= SEM_AVANCO_PARA_REMANEJAR or respostas >= RESPOSTAS_DO_GERENTE:
            raise Remanejar(f"As respostas anteriores do gerente não destravaram \"{motivo[:300]}\". Faça por outro "
                            "caminho (outro menu, a busca, aba nova, entrar de novo) e siga sem parar.")
        memoria["respostas"] = respostas + 1
        pai = self.banco.tarefa(t["pai_id"]) or {}
        _, foto = await mesa.foto()
        entrada = (f"PEDIDO: <<<{pai.get('pedido', '')}>>>\nPARTE DO AGENTE: <<<{t['pedido']}>>>\n"
                   f"DÚVIDA DO AGENTE: <<<{motivo[:1500]}>>>")
        try:
            resp = await self.fabrica_llm().responder(
                SUPERVISOR, [{"papel": "usuario", "texto": entrada, "imagens": [foto] if foto else []}], [])
            j = _ler_json(resp.texto)
        except ErroDaLLM:
            j = None
        if j and j.get("pessoa") and so_da_pessoa(str(j.get("motivo", ""))):
            return None
        resposta = str((j or {}).get("resposta") or "").strip() or (
            "Decida e siga: se falta um dado, consulte mais uma vez; se não vier, anote \"PENDENTE: motivo\" e passe "
            "para o próximo item. Se é escolha de caminho, siga o que confere com o pedido e com a tela.")
        self.banco.registrar_passo(id_, "gerente", resposta, True)
        self.aprendizado.anotar(t["pedido"][:80], f"Dúvida: {motivo[:300]} → {resposta[:600]}")
        return f"O gerente respondeu: {resposta}"

    # gerente

    async def _gerente(self, t: dict) -> None:
        id_ = t["id"]
        self.banco.atualizar_tarefa(id_, situacao="rodando")
        llm = self.fabrica_llm()
        computadores = max(1, len([a for a in self.agentes.listar() if a["no_ar"]]))
        resp = await llm.responder(prompt_do_gerente(computadores), [{"papel": "usuario", "texto": t["pedido"]}], [])
        partes = _ler_partes(resp.texto) or [{"pedido": t["pedido"], "modo": "direto"}]
        self.banco.registrar_passo(id_, "plano", "\n".join(f"{i + 1}. {p['pedido']}" for i, p in enumerate(partes)))
        filhos = [self.criar(p["modo"], p["pedido"], pai_id=id_) for p in partes]
        contas = {f: {"remanejos": 0, "conferencias": 0} for f in filhos}
        ativos = set(filhos)
        while ativos:
            esperando = {self._rodando[f]: f for f in ativos}
            prontos, _ = await asyncio.wait(esperando, return_when=asyncio.FIRST_COMPLETED)
            self._conferir_parada(id_)
            for pronto in prontos:
                f = esperando[pronto]
                filho, conta, numero = self.banco.tarefa(f), contas[f], filhos.index(f) + 1
                if filho["situacao"] == "remanejar":
                    if conta["remanejos"] < REMANEJOS_MAXIMOS:
                        conta["remanejos"] += 1
                        self.banco.registrar_passo(id_, "remanejar", f"Parte {numero} vai para outro computador: "
                                                                    f"{filho['erro']}")
                        self._recomecar(filho, filho["erro"], evitar=filho["agente_id"])
                        continue
                    self.banco.atualizar_tarefa(f, situacao="falhou")
                elif filho["situacao"] == "feita" and conta["conferencias"] < CONFERENCIAS_MAXIMAS:
                    falta = await self._conferir(t, filho, llm)
                    if falta:
                        conta["conferencias"] += 1
                        self.banco.registrar_passo(id_, "conferir", f"Parte {numero} está incompleta: {falta}")
                        self._recomecar(filho, f"Ainda falta completar: {falta}")
                        continue
                ativos.discard(f)
        finais = [self.banco.tarefa(f) for f in filhos]
        linhas = [f"{i + 1}. {'✓' if f['situacao'] == 'feita' else '✗'} {f['pedido']}\n   "
                  f"{f.get('resultado') or f.get('erro') or ''}" for i, f in enumerate(finais)]
        feitas = [f for f in finais if f["situacao"] == "feita"]
        if not feitas:
            self.banco.atualizar_tarefa(id_, situacao="parada", resultado="\n".join(linhas),
                                        erro="Nenhuma parte foi feita. Veja o motivo de cada uma.")
        else:
            self.banco.atualizar_tarefa(id_, situacao="feita" if len(feitas) == len(finais) else "falhou",
                                        resultado="\n".join(linhas))

    def _recomecar(self, filho: dict, instrucao: str, evitar: str | None = None) -> None:
        memoria = dict(filho.get("retomada") or {})
        memoria.update(instrucao=instrucao, evitar=evitar, respostas=0, sem_avanco=0)
        self.banco.atualizar_tarefa(filho["id"], situacao="na_fila", erro=None, agente_id=None, retomada=memoria)
        self.iniciar(filho["id"])

    async def _conferir(self, t: dict, filho: dict, llm: LLM) -> str:
        entrada = (f"PEDIDO: <<<{t['pedido']}>>>\nPARTE: <<<{filho['pedido']}>>>\n"
                   f"RESULTADO DO AGENTE: <<<{(filho.get('resultado') or '')[:4000]}>>>")
        try:
            j = _ler_json((await llm.responder(CONFERENCIA, [{"papel": "usuario", "texto": entrada}], [])).texto)
        except ErroDaLLM:
            return ""
        if j and j.get("ok") is False and str(j.get("falta") or "").strip():
            return str(j["falta"]).strip()[:600]
        return ""

    # mural: a pessoa pergunta, o gerente responde com o andamento real

    async def mensagem(self, id_: str, texto: str) -> str:
        t = self.banco.tarefa(id_)
        if not t:
            raise KeyError(id_)
        texto = texto.strip()[:1000]
        self.banco.executar("insert into mural (tarefa_id, autor, texto, em) values (?, 'pessoa', ?, ?)",
                            (id_, texto, time.time()))
        andamento = self.andamento(t)
        try:
            resp = await self.fabrica_llm().responder(
                MURAL, [{"papel": "usuario", "texto": f"ANDAMENTO:\n<<<{andamento}>>>\n\nMENSAGEM: <<<{texto}>>>"}], [])
            resposta = resp.texto.strip() or andamento
        except ErroDaLLM:
            resposta = andamento
        self.banco.executar("insert into mural (tarefa_id, autor, texto, em) values (?, 'gerente', ?, ?)",
                            (id_, resposta, time.time()))
        return resposta

    def andamento(self, t: dict) -> str:
        agora = time.time()
        partes = self.banco.todos("select * from tarefa where pai_id = ? order by criada_em", (t["id"],)) or [t]
        linhas, duracoes = [], []
        for i, p in enumerate(partes):
            n = self.banco.um("select count(*) as n from passo where tarefa_id = ?", (p["id"],))["n"]
            linhas.append(f"{i + 1}. {p['pedido'][:100]}: {p['situacao']}, {n} passos")
            if p["situacao"] == "feita":
                duracoes.append(p["atualizada_em"] - p["criada_em"])
        feitas = len(duracoes)
        resumo = f"{feitas} de {len(partes)} partes feitas, {int((agora - t['criada_em']) / 60)} min desde o começo."
        restantes = len([p for p in partes if p["situacao"] in ATIVAS])
        if duracoes and restantes:
            paralelo = max(1, len(self.agentes.livres()) + len([a for a in self.agentes.listar() if a["ocupado_por"]]))
            minutos = sum(duracoes) / len(duracoes) / 60 * math.ceil(restantes / paralelo)
            resumo += f" Estimativa para o resto: uns {max(1, round(minutos))} min."
        elif restantes:
            resumo += " Sem estimativa ainda: nenhuma parte terminou."
        return resumo + "\n" + "\n".join(linhas)


def _linha(dica: str) -> str:
    return f"\n{dica}" if dica else ""


def _ler_json(texto: str) -> dict | None:
    inicio, fim = texto.find("{"), texto.rfind("}")
    if inicio < 0 or fim <= inicio:
        return None
    try:
        j = json.loads(texto[inicio:fim + 1])
    except json.JSONDecodeError:
        return None
    return j if isinstance(j, dict) else None


def _ler_partes(texto: str) -> list[dict]:
    inicio, fim = texto.find("["), texto.rfind("]")
    if inicio < 0 or fim <= inicio:
        return []
    try:
        lista = json.loads(texto[inicio:fim + 1])
    except json.JSONDecodeError:
        return []
    partes = []
    for item in lista[:10]:
        if isinstance(item, str):
            item = {"pedido": item}
        if isinstance(item, dict) and str(item.get("pedido", "")).strip():
            modo = item.get("modo") if item.get("modo") in ("direto", "navegador") else "direto"
            partes.append({"pedido": str(item["pedido"]).strip(), "modo": modo})
    return partes


def _podar_fotos(mensagens: list[dict], manter: int) -> None:
    """Só as últimas fotos ficam na conversa; as antigas viram uma linha de texto (economiza tokens)."""
    vistas = 0
    for m in reversed(mensagens):
        alvos = m.get("imagens", []) if m["papel"] == "usuario" else [r for r in m.get("resultados", []) if r.get("imagem")]
        if m["papel"] == "usuario":
            if alvos:
                if vistas >= manter:
                    m["imagens"] = []
                    m["texto"] = (m.get("texto") or "") + "\n[foto antiga removida]"
                vistas += len(alvos)
        else:
            for r in alvos:
                if vistas >= manter:
                    r["imagem"] = None
                    r["texto"] += "\n[foto antiga removida]"
                vistas += 1


def _descrever(nome: str, a: dict) -> str:
    if nome == "digitar":
        return f"digitar ({len(str(a.get('texto', '')))} letras)"
    partes = ", ".join(f"{k}={v}" for k, v in a.items())
    return f"{nome}({partes})"


def _programa_do_pedido(pedido: str) -> str:
    return pedido.strip().split("\n")[0][:60]

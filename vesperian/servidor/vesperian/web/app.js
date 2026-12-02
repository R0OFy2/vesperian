const $ = (sel, raiz = document) => raiz.querySelector(sel);
const tela = $("#tela");
let relogio = null;

// O endereço aberto pelo atalho traz o token; ele vira um cookie e some da barra de endereço.
(() => {
  const token = new URLSearchParams(location.search).get("token");
  if (token) {
    document.cookie = `vesperian=${encodeURIComponent(token)}; path=/; max-age=31536000; SameSite=Strict`;
    history.replaceState(null, "", location.pathname + location.hash);
  }
})();

async function api(caminho, opcoes = {}) {
  const r = await fetch("/api" + caminho, {
    method: opcoes.metodo || (opcoes.corpo ? "POST" : "GET"),
    headers: opcoes.corpo ? { "Content-Type": "application/json" } : {},
    body: opcoes.corpo ? JSON.stringify(opcoes.corpo) : undefined,
  });
  if (r.status === 204) return null;
  const dados = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(dados.detail || `Erro ${r.status}`);
  return dados;
}

function avisar(texto) {
  const a = $("#aviso");
  a.textContent = texto;
  a.hidden = false;
  clearTimeout(avisar.t);
  avisar.t = setTimeout(() => (a.hidden = true), 5000);
}

const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const quando = t => new Date(t * 1000).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });
const NOMES = {
  na_fila: "na fila", rodando: "trabalhando", esperando_voce: "esperando você", esperando_permissao: "pede permissão",
  feita: "feita", falhou: "não deu", parada: "parada", interrompida: "interrompida",
};
const selo = s => `<span class="selo ${s}">${NOMES[s] || s}</span>`;

// A equipe (agentes e aparência escolhida) para desenhar o bichinho certo de cada agente.
const EQUIPE = { agentes: [], config: {} };

async function carregarEquipe() {
  const [agentes, config] = await Promise.all([api("/agentes"), api("/config")]);
  Object.assign(EQUIPE, { agentes, config });
}

function aparenciaDoAgente(agente, indice) {
  const { aparencia_modo: modo, aparencia } = EQUIPE.config;
  if (agente?.aparencia) return agente.aparencia;
  if (modo === "todos_iguais") return aparencia || APARENCIA_PADRAO;
  if (modo === "misturado") return aparenciaSorteada(agente?.id || String(indice));
  return APARENCIA_PADRAO;
}

function bicho(agenteId, situacao, tamanho) {
  const indice = Math.max(0, EQUIPE.agentes.findIndex(a => a.id === agenteId));
  const agente = EQUIPE.agentes[indice];
  return avatar(aparenciaDoAgente(agente, indice), situacao, tamanho, agente ? indice : 7);
}

function opcoesDaGaleria(escolhida, primeira = "") {
  return primeira + GRUPOS_DA_GALERIA.map(g => `<optgroup label="${g}">${GALERIA.filter(a => a.grupo === g)
    .map(a => `<option value="${a.id}" ${a.id === escolhida ? "selected" : ""}>${esc(a.nome)}</option>`).join("")}</optgroup>`).join("");
}

// telas

const TELAS = {
  async inicio() {
    const e = await api("/estado");
    const temAgente = e.agentes.length > 0;
    const tarefas = await api("/tarefas");
    const passos = [
      { feito: e.configurado, titulo: "Escolha a inteligência", texto: "Em Configurações, escolha o provedor (Claude, OpenAI, Gemini, OpenRouter, Ollama…), o modelo e cole a sua chave. Ela fica só neste computador.", ir: "configuracoes" },
      { feito: temAgente, titulo: "Prepare um computador para ele", texto: "Em Computadores, clique em Criar VM: o Vesperian monta uma máquina virtual no VirtualBox, instala o Windows e conecta o agente sozinho. Também dá para usar o Chrome deste computador sem VM.", ir: "computadores" },
      { feito: tarefas.length > 0, titulo: "Peça a primeira tarefa", texto: "Em Tarefas, descreva o que quer. Ex.: “Abra o Bloco de Notas e escreva uma lista de compras”. Acompanhe cada passo e a tela ao vivo.", ir: "tarefas" },
    ];
    tela.innerHTML = `
      <div class="linha"><div>${avatar(APARENCIA_PADRAO, "acenando", 72)}</div>
        <div><h1>Olá! Eu sou o Vesperian.</h1><p class="sub">Eu uso o computador por você: clico, digito, abro programas e sites, e aprendo com cada tarefa.</p></div></div>
      <div class="cartao">${passos.map((p, i) => `
        <div class="passo-tutorial ${p.feito ? "feito" : ""}" style="margin:10px 0">
          <div class="numero">${p.feito ? "✓" : i + 1}</div>
          <div class="cresce"><b>${p.titulo}</b><p class="sub" style="margin:4px 0 8px">${p.texto}</p>
            <button class="secundario pequeno" onclick="location.hash='${p.ir}'">Ir para ${p.ir === "configuracoes" ? "Configurações" : p.ir === "computadores" ? "Computadores" : "Tarefas"}</button></div>
        </div>`).join("")}
      </div>
      <h2>Os quatro modos</h2>
      <div class="grade" style="grid-template-columns: repeat(auto-fill, minmax(200px, 1fr))">
        <div class="cartao"><b>Direto</b><p class="sub">Uma tarefa num computador, do começo ao fim.</p></div>
        <div class="cartao"><b>Explorar</b><p class="sub">Percorre um programa sem mudar nada e escreve um mapa das telas, usado nas próximas tarefas.</p></div>
        <div class="cartao"><b>Gerente</b><p class="sub">Divide um pedido grande em partes e espalha entre vários computadores ao mesmo tempo.</p></div>
        <div class="cartao"><b>Navegador</b><p class="sub">Trabalha num Chrome deste computador, sem precisar de VM.</p></div>
      </div>
      <h2>Regras que não mudam</h2>
      <div class="cartao"><p class="sub" style="margin:0">Senha, PIN, captcha e códigos por SMS são sempre seus: ele para e chama você. Com o modo seguro ligado, pede permissão antes de enviar, apagar ou pagar. Nada sai deste computador além da conversa com a inteligência que você escolheu.</p></div>
      <h2>Como ele fica melhor sozinho</h2>
      <div class="cartao"><p class="sub" style="margin:0">Cada caminho que deu certo ganha pontos e vira o preferido; quando falha, perde pontos. Ao abrir um programa ou site, ele recebe o mapa dos caminhos que já conhece ali. No modo Gerente, o gerente olha a tela de cada agente, responde as dúvidas, troca de computador quem travou e confere o resultado antes de aceitar.</p></div>`;
  },

  async tarefas() {
    const [lista, agentes] = await Promise.all([api("/tarefas"), api("/agentes"), carregarEquipe()]);
    const modo = TELAS.tarefas.modo || "direto";
    const opcoesAgente = agentes.map(a => `<option value="${a.id}">${esc(a.nome)}${a.no_ar ? "" : " (fora do ar)"}</option>`).join("");
    tela.innerHTML = `
      <h1>Tarefas</h1><p class="sub">Descreva o que o Vesperian deve fazer.</p>
      <div class="cartao">
        <div class="modos">${[["direto", "Direto", "num computador"], ["explorar", "Explorar", "mapear um programa"], ["gerente", "Gerente", "dividir entre vários"], ["navegador", "Navegador", "Chrome daqui"]]
          .map(([m, n, d]) => `<button class="${m === modo ? "escolhido" : ""}" data-modo="${m}"><b>${n}</b><small>${d}</small></button>`).join("")}</div>
        <label>${modo === "explorar" ? "Programa ou site para explorar" : "Pedido"}</label>
        <textarea id="pedido" placeholder="${modo === "explorar" ? "Ex.: LibreOffice Calc" : "Ex.: Abra o Excel, crie uma planilha com os meses do ano e salve em Documentos"}"></textarea>
        <div class="linha" style="margin-top:10px">
          ${modo === "direto" || modo === "explorar" ? `<select id="agente" class="cresce"><option value="">Qualquer computador livre</option>${opcoesAgente}</select>` : '<span class="cresce"></span>'}
          <button id="pedir">Pedir</button>
        </div>
      </div>
      <div class="cartao lista-tarefas">${lista.length ? lista.filter(t => !t.pai_id).map(t => `
        <div class="item" data-id="${t.id}">${bicho(t.agente_id, t.situacao, 34)}
          <span class="pedido">${esc(t.pedido)}</span><small>${t.modo}</small>${selo(t.situacao)}<small>${quando(t.criada_em)}</small></div>`).join("")
        : '<div class="vazio">Nenhuma tarefa ainda.</div>'}</div>`;
    tela.querySelectorAll("[data-modo]").forEach(b => b.onclick = () => { TELAS.tarefas.modo = b.dataset.modo; TELAS.tarefas(); });
    tela.querySelectorAll(".item").forEach(i => i.onclick = () => (location.hash = "tarefa/" + i.dataset.id));
    $("#pedir").onclick = async () => {
      const pedido = $("#pedido").value.trim();
      if (!pedido) return avisar("Escreva o pedido.");
      try {
        const r = await api("/tarefas", { corpo: { modo, pedido, agente_id: $("#agente")?.value || null } });
        location.hash = "tarefa/" + r.id;
      } catch (e) { avisar(e.message); }
    };
  },

  async tarefa(id) {
    const [t] = await Promise.all([api("/tarefas/" + id), EQUIPE.agentes.length ? null : carregarEquipe()]);
    const ativa = ["na_fila", "rodando", "esperando_voce", "esperando_permissao"].includes(t.situacao);
    const passos = t.passos.map(p => `<li class="${p.ok === 1 ? "ok" : p.ok === 0 ? "erro" : ""}"><span class="tipo">${esc(p.tipo)}</span>${esc(p.detalhe)}</li>`).join("");
    const pergunta = t.pergunta ? `<div class="pergunta"><b>${t.situacao === "esperando_permissao" ? "Ele pede permissão" : "Ele precisa de você"}</b><p>${esc(t.pergunta)}</p>
      <div class="linha">${t.situacao === "esperando_permissao"
        ? `<button data-acao="permitir">Permitir</button><button class="secundario" data-acao="negar">Não permitir</button>`
        : `<input id="resposta" class="cresce" placeholder="Responder (opcional)"><button data-acao="continuar">Continuar</button>`}</div></div>` : "";
    const mural = t.mural.map(m => `<div class="mensagem ${m.autor}"><b>${m.autor === "pessoa" ? "Você" : "Gerente"}</b> ${esc(m.texto)}</div>`).join("");
    tela.innerHTML = `
      <p><a href="#tarefas">← Tarefas</a></p>
      <div class="linha">${bicho(t.agente_id, t.situacao, 56)}<div class="cresce"><h1>${esc(t.pedido.slice(0, 120))}</h1>
        <div class="linha">${selo(t.situacao)}<small>${t.modo}</small></div></div>
        ${ativa ? '<button class="perigo" data-acao="parar">Parar</button>' : ""}
        ${["interrompida", "falhou", "parada"].includes(t.situacao) && t.modo !== "gerente" ? '<button data-acao="continuar">Continuar de onde parou</button>' : ""}</div>
      ${pergunta}
      ${t.resultado ? `<div class="cartao"><b>Resultado</b><pre>${esc(t.resultado)}</pre></div>` : ""}
      ${t.erro && t.erro !== t.resultado ? `<div class="cartao"><b>Problema</b><p>${esc(t.erro)}</p></div>` : ""}
      ${t.partes.length ? `<div class="cartao"><b>Partes</b>${t.partes.map(p => `<div class="linha" style="margin:6px 0">${bicho(p.agente_id, p.situacao, 28)}${selo(p.situacao)}<a href="#tarefa/${p.id}">${esc(p.pedido)}</a></div>`).join("")}</div>` : ""}
      ${t.modo === "gerente" || mural ? `<div class="cartao"><b>Falar com o gerente</b>${mural}
        <div class="linha" style="margin-top:10px"><input id="mural" class="cresce" placeholder="Ex.: falta muito?"><button class="secundario" id="enviar-mural">Perguntar</button></div></div>` : ""}
      <div class="grade" style="grid-template-columns: 1.2fr 1fr">
        <div class="cartao"><b>Passo a passo</b><ul class="passos">${passos || '<li>Começando…</li>'}</ul></div>
        ${t.agente_id ? `<div class="cartao"><b>Tela ao vivo</b><img class="tela-ao-vivo" id="ao-vivo" alt="Tela do computador"></div>` : ""}
      </div>`;
    tela.querySelectorAll("[data-acao]").forEach(b => b.onclick = async () => {
      await api(`/tarefas/${id}/${b.dataset.acao}`, { corpo: { texto: $("#resposta")?.value || "" } }).catch(e => avisar(e.message));
      TELAS.tarefa(id);
    });
    const enviar = $("#enviar-mural");
    if (enviar) enviar.onclick = async () => {
      const texto = $("#mural").value.trim();
      if (!texto) return;
      enviar.disabled = true;
      await api(`/tarefas/${id}/mensagem`, { corpo: { texto } }).catch(e => avisar(e.message));
      TELAS.tarefa(id);
    };
    const lista = $(".passos");
    if (lista) lista.scrollTop = lista.scrollHeight;
    if (t.agente_id && ativa) {
      api(`/agentes/${t.agente_id}/assistir`, { corpo: {} }).catch(() => {});
      $("#ao-vivo").src = `/api/agentes/${t.agente_id}/tela?${Date.now()}`;
    }
    if (ativa && !document.activeElement?.matches("input")) agendar(() => TELAS.tarefa(id), 2500);
    else if (ativa) agendar(() => TELAS.tarefa(id), 8000);
  },

  async computadores() {
    const [agentes, maq] = await Promise.all([api("/agentes"), api("/maquinas"), carregarEquipe()]);
    const criando = Object.values(maq.criacoes).filter(c => !c.terminou || c.erro);
    tela.innerHTML = `
      <h1>Computadores</h1><p class="sub">Onde o Vesperian trabalha. O ideal é uma VM só para ele.</p>
      <h2>Criar uma VM</h2>
      <div class="cartao">
        ${maq.virtualbox ? "" : '<div class="pergunta">O VirtualBox não está instalado. Instale pelo <a href="https://www.virtualbox.org/wiki/Downloads" target="_blank">site do VirtualBox</a> e volte aqui.</div>'}
        ${maq.agente_pronto ? "" : '<div class="pergunta">O arquivo VesperianAgent.exe não está junto do servidor. Reinstale o Vesperian.</div>'}
        <div class="grade">
          <div><label>Nome</label><input id="vm-nome" value="vm${maq.vms.length + 1}"></div>
          <div><label>Memória (MB)</label><input id="vm-memoria" type="number" value="4096" min="2048" step="512"></div>
          <div><label>Processadores</label><input id="vm-cpus" type="number" value="2" min="1" max="16"></div>
        </div>
        <label>Imagem do Windows (ISO). Vazio = baixar o Windows 11 de avaliação gratuita da Microsoft.</label>
        <input id="vm-iso" placeholder="C:\\Users\\voce\\Downloads\\Windows.iso">
        <p class="sub" style="margin:10px 0">Leva de 30 a 60 minutos. Pode fechar esta página: o agente aparece sozinho na lista quando terminar.</p>
        <button id="criar-vm" ${maq.virtualbox ? "" : "disabled"}>Criar VM</button>
      </div>
      ${criando.map(c => `<div class="cartao"><b>${esc(c.nome)}</b> — ${esc(c.etapa)}<pre>${esc(c.log.slice(-6).join("\n"))}</pre></div>`).join("")}
      ${maq.vms.length ? `<h2>VMs</h2><div class="cartao">${maq.vms.map(v => `
        <div class="linha" style="margin:6px 0"><b class="cresce">${esc(v.nome)}</b>${v.ligada ? '<span class="selo no-ar">ligada</span>' : '<span class="selo">desligada</span>'}
          <button class="secundario pequeno" data-vm="${v.nome}" data-acao="${v.ligada ? "desligar" : "ligar"}">${v.ligada ? "Desligar" : "Ligar"}</button>
          <button class="secundario pequeno" data-vm="${v.nome}" data-acao="ver">Abrir janela</button>
          <button class="perigo pequeno" data-vm="${v.nome}" data-acao="apagar">Apagar</button></div>`).join("")}</div>` : ""}
      <h2>Agentes</h2>
      <div class="cartao">${agentes.length ? agentes.map((a, i) => `
        <div class="linha" style="margin:8px 0">${bicho(a.id, a.ocupado_por ? "rodando" : a.no_ar ? "parado" : "dormindo", 40)}<b class="cresce">${esc(a.nome)}</b>
          <small>${esc(a.maquina || "")}</small>${a.no_ar ? '<span class="selo no-ar">no ar</span>' : '<span class="selo">fora do ar</span>'}
          <select class="pequeno" data-aparencia="${a.id}" title="Aparência">${opcoesDaGaleria(a.aparencia, '<option value="">Aparência da equipe</option>')}</select>
          <button class="perigo pequeno" data-remover="${a.id}">Remover</button></div>`).join("") : '<div class="vazio">Nenhum agente ainda.</div>'}
        <details style="margin-top:12px"><summary>Conectar um computador que já existe</summary>
          <p class="sub">Copie o VesperianAgent.exe para o computador, abra e cole o endereço deste servidor e o passe gerado aqui.</p>
          <div class="linha"><input id="novo-agente" class="cresce" placeholder="Nome do computador"><button id="gerar-passe">Gerar passe</button></div>
          <pre id="passe" hidden></pre></details></div>`;
    $("#criar-vm").onclick = async () => {
      try {
        await api("/maquinas", { corpo: { nome: $("#vm-nome").value, iso: $("#vm-iso").value.trim(), memoria_mb: +$("#vm-memoria").value, cpus: +$("#vm-cpus").value } });
        avisar("Criando a VM. Acompanhe aqui.");
        TELAS.computadores();
      } catch (e) { avisar(e.message); }
    };
    tela.querySelectorAll("[data-vm]").forEach(b => b.onclick = async () => {
      if (b.dataset.acao === "apagar" && !confirm(`Apagar a VM ${b.dataset.vm} e o disco dela?`)) return;
      await api(`/maquinas/${b.dataset.vm}/${b.dataset.acao}`, { corpo: {} }).catch(e => avisar(e.message));
      setTimeout(TELAS.computadores, 1500);
    });
    tela.querySelectorAll("[data-aparencia]").forEach(s => s.onchange = async () => {
      await api(`/agentes/${s.dataset.aparencia}/aparencia`, { metodo: "PUT", corpo: { texto: s.value } });
      TELAS.computadores();
    });
    tela.querySelectorAll("[data-remover]").forEach(b => b.onclick = async () => {
      if (!confirm("Remover este agente? O passe dele deixa de valer.")) return;
      await api("/agentes/" + b.dataset.remover, { metodo: "DELETE" });
      TELAS.computadores();
    });
    $("#gerar-passe").onclick = async () => {
      const r = await api("/agentes", { corpo: { nome: $("#novo-agente").value || "Computador" } });
      const p = $("#passe");
      p.hidden = false;
      p.textContent = `Servidor: http://<ip-deste-computador>:${location.port || 80}\nPasse: ${r.passe}\n\nGuarde o passe agora: ele não aparece de novo.`;
    };
    if (criando.some(c => !c.terminou)) agendar(TELAS.computadores, 5000);
  },

  async aprendizado() {
    const a = await api("/aprendizado");
    tela.innerHTML = `
      <h1>Aprendizado</h1><p class="sub">O que o Vesperian aprendeu sozinho com as próprias tarefas. Você pode apagar ou corrigir.</p>
      <h2>Mapas de programas</h2>
      ${a.mapas.length ? a.mapas.map(m => `<div class="cartao"><div class="linha"><b class="cresce">${esc(m.programa)}</b>
        <button class="secundario pequeno" data-editar="${esc(m.programa)}">Editar</button><button class="perigo pequeno" data-apagar-mapa="${esc(m.programa)}">Apagar</button></div>
        <pre>${esc(m.texto)}</pre></div>`).join("") : '<div class="cartao vazio">Use o modo Explorar para criar mapas.</div>'}
      <h2>Caminhos com dopamina</h2>
      <div class="cartao">${a.caminhos.length ? a.caminhos.map(c => `<div class="caminho">
        <div class="linha"><span class="selo ${c.pontos > 0 ? "feita" : "falhou"}">${c.pontos} pontos</span><b class="cresce">${esc(c.exemplo)}</b>
          <small>${c.acertos} acertos, ${c.erros} erros</small><button class="perigo pequeno" data-esquecer="${c.id}">Esquecer</button></div>
        <ol>${c.passos.map(p => `<li>${esc(p)}</li>`).join("")}</ol></div>`).join("") : '<div class="vazio">Cada tarefa que dá certo vira um caminho aqui.</div>'}</div>
      <h2>Lições</h2>
      <div class="cartao">${a.licoes.length ? a.licoes.map(l => `<div class="linha" style="margin:8px 0">
        <span class="selo ${l.deu_certo ? "feita" : "falhou"}">${l.deu_certo ? "funcionou" : "não funcionou"}</span>
        <span class="cresce"><b>${esc(l.assunto)}</b> — ${esc(l.texto)}</span><small>usada ${l.usos}x</small>
        <button class="perigo pequeno" data-apagar-licao="${l.id}">Apagar</button></div>`).join("") : '<div class="vazio">Nada ainda.</div>'}</div>`;
    tela.querySelectorAll("[data-esquecer]").forEach(b => b.onclick = async () => { await api("/caminhos/" + b.dataset.esquecer, { metodo: "DELETE" }); TELAS.aprendizado(); });
    tela.querySelectorAll("[data-apagar-licao]").forEach(b => b.onclick = async () => { await api("/licoes/" + b.dataset.apagarLicao, { metodo: "DELETE" }); TELAS.aprendizado(); });
    tela.querySelectorAll("[data-apagar-mapa]").forEach(b => b.onclick = async () => { await api("/mapas/" + encodeURIComponent(b.dataset.apagarMapa), { metodo: "DELETE" }); TELAS.aprendizado(); });
    tela.querySelectorAll("[data-editar]").forEach(b => b.onclick = async () => {
      const m = a.mapas.find(x => x.programa === b.dataset.editar);
      const texto = prompt("Mapa (Markdown):", m.texto);
      if (texto !== null) { await api("/mapas/" + encodeURIComponent(m.programa), { metodo: "PUT", corpo: { texto } }); TELAS.aprendizado(); }
    });
  },

  async configuracoes() {
    const [cfg, presets] = await Promise.all([api("/config"), api("/provedores")]);
    const nomes = { anthropic: "Anthropic (Claude)", openai: "OpenAI", openrouter: "OpenRouter", gemini: "Google Gemini", groq: "Groq",
      deepseek: "DeepSeek", mistral: "Mistral", ollama: "Ollama (local, grátis)", lmstudio: "LM Studio (local, grátis)", compativel: "Outro compatível com OpenAI" };
    tela.innerHTML = `
      <h1>Configurações</h1><p class="sub">Escolha qualquer LLM. A chave fica guardada só neste computador.</p>
      <div class="cartao">
        <label>Provedor</label><select id="provedor">${Object.keys(presets).map(p => `<option value="${p}" ${p === cfg.provedor ? "selected" : ""}>${nomes[p] || p}</option>`).join("")}</select>
        <label>Modelo</label><input id="modelo" value="${esc(cfg.modelo)}">
        <label>Chave da API</label><input id="chave" type="password" autocomplete="off" placeholder="${cfg.chave ? cfg.chave : "cole a chave aqui"}">
        <label>Endereço da API (vazio = padrão do provedor)</label><input id="endereco" value="${esc(cfg.endereco)}">
        <p class="sub" style="margin-top:10px">O modelo precisa enxergar imagens e usar ferramentas (function calling).</p>
        <div class="linha"><button id="salvar">Salvar</button><button class="secundario" id="testar">Testar</button><span id="resultado-teste" class="sub"></span></div>
      </div>
      <div class="cartao">
        <label class="linha" style="color:var(--texto)"><input type="checkbox" id="modo_seguro" style="width:auto" ${cfg.modo_seguro ? "checked" : ""}> Modo seguro: pedir permissão antes de enviar, apagar ou pagar</label>
        <div class="grade">
          <div><label>Máximo de ações por tarefa</label><input id="passos_maximos" type="number" value="${cfg.passos_maximos}"></div>
          <div><label>Fotos antigas mantidas na conversa</label><input id="fotos_na_conversa" type="number" value="${cfg.fotos_na_conversa}" min="1" max="10"></div>
        </div>
        <label class="linha" style="color:var(--texto)"><input type="checkbox" id="certificado_liberado" style="width:auto" ${cfg.certificado_liberado ? "checked" : ""}> Pode entrar nos sites pelo certificado digital instalado (PIN e senha continuam com você)</label>
        <label>Caminho do Chrome (vazio = procurar sozinho)</label><input id="chrome" value="${esc(cfg.chrome)}">
      </div>
      <div class="cartao">
        <b>Aparência dos agentes</b>
        <div class="modos" style="grid-template-columns: repeat(3, 1fr); margin-top:10px">${[["cada_um", "Um por agente", "inseto de máscara na cor de cada um"], ["todos_iguais", "Todos iguais", "o escolhido abaixo"], ["misturado", "Misturado", "um bichinho diferente para cada"]]
          .map(([m, n, d]) => `<button class="${m === cfg.aparencia_modo ? "escolhido" : ""}" data-aparencia-modo="${m}"><b>${n}</b><small>${d}</small></button>`).join("")}</div>
        <p class="sub" style="margin:8px 0">Dá para trocar a de um agente só em Computadores.</p>
        <div class="galeria">${GRUPOS_DA_GALERIA.map(g => `<div class="galeria-grupo">${g}</div>${GALERIA.filter(a => a.grupo === g).map(a => `
          <button class="galeria-item" data-aparencia="${a.id}" aria-pressed="${a.id === cfg.aparencia && cfg.aparencia_modo === "todos_iguais"}">${avatar(a.id, "parado", 48)}<span>${esc(a.nome)}</span></button>`).join("")}`).join("")}</div>
      </div>`;
    const atualizarModelo = () => { const p = presets[$("#provedor").value]; $("#modelo").placeholder = p.modelo || "nome do modelo"; $("#endereco").placeholder = p.endereco || "https://…/v1"; };
    $("#provedor").onchange = atualizarModelo;
    atualizarModelo();
    const salvar = () => api("/config", { metodo: "PUT", corpo: {
      provedor: $("#provedor").value, modelo: $("#modelo").value.trim(), endereco: $("#endereco").value.trim(), chave: $("#chave").value.trim(),
      modo_seguro: $("#modo_seguro").checked, passos_maximos: +$("#passos_maximos").value, fotos_na_conversa: +$("#fotos_na_conversa").value, chrome: $("#chrome").value.trim(),
      certificado_liberado: $("#certificado_liberado").checked } });
    const aparencia = async corpo => { await api("/config", { metodo: "PUT", corpo }); await carregarEquipe(); TELAS.configuracoes(); };
    tela.querySelectorAll("[data-aparencia-modo]").forEach(b => b.onclick = () => aparencia({ aparencia_modo: b.dataset.aparenciaModo }));
    tela.querySelectorAll("[data-aparencia]").forEach(b => b.onclick = () => aparencia({ aparencia_modo: "todos_iguais", aparencia: b.dataset.aparencia }));
    $("#salvar").onclick = async () => { await salvar(); avisar("Salvo."); TELAS.configuracoes(); };
    $("#testar").onclick = async () => {
      await salvar();
      $("#resultado-teste").textContent = "Testando…";
      const r = await api("/config/testar", { corpo: {} });
      $("#resultado-teste").textContent = r.ok ? "Funcionou! A LLM respondeu." : r.erro;
    };
  },
};

function agendar(fn, ms) {
  clearTimeout(relogio);
  relogio = setTimeout(fn, ms);
}

async function navegar() {
  clearTimeout(relogio);
  const [nome, id] = (location.hash.slice(1) || "inicio").split("/");
  document.querySelectorAll(".lateral nav a").forEach(a => a.classList.toggle("ativo", a.dataset.tela === (nome === "tarefa" ? "tarefas" : nome)));
  try {
    await (TELAS[nome] || TELAS.inicio)(id);
  } catch (e) {
    tela.innerHTML = `<div class="cartao"><b>Não consegui abrir esta tela.</b><p class="sub">${esc(e.message)}</p></div>`;
  }
}

$("#marca-inseto").innerHTML = avatar(APARENCIA_PADRAO, "parado", 30);
carregarEquipe().catch(() => {});
api("/estado").then(e => ($("#versao").textContent = "versão " + e.versao)).catch(() => {});
addEventListener("hashchange", navegar);
navegar();

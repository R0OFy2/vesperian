<div align="center">

<img src="docs/mascote.png" width="140" alt="Mascote do Vesperian">

# Vesperian

**Agentes de I.A que usam o computador como uma pessoa:<br>veem a tela, clicam, digitam e terminam a tarefa.**

[![Testes](https://github.com/R0OFy2/vesperian/actions/workflows/testes.yml/badge.svg)](https://github.com/R0OFy2/vesperian/actions/workflows/testes.yml)
[![Versão](https://img.shields.io/github/v/release/R0OFy2/vesperian?label=vers%C3%A3o&color=8b5cf6)](https://github.com/R0OFy2/vesperian/releases)
[![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-22c55e)](LICENSE)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?logo=windows&logoColor=white)
![Python 3.10+](https://img.shields.io/badge/Python-3.10%2B-3776ab?logo=python&logoColor=white)

[**Baixar**](https://github.com/R0OFy2/vesperian/releases/latest) ·
[Instalação](docs/instalacao.md) ·
[Como funciona](docs/como-funciona.md) ·
[Segurança](docs/seguranca.md) ·
[Contribuir](CONTRIBUTING.md)

<br>

<img src="docs/insetos.png" width="640" alt="Agentes do Vesperian: insetinhos de máscara branca">

</div>

---

O Vesperian é **gratuito e de código aberto**. Você descreve o que quer em português, escolhe o computador e ele faz:
abre programas, preenche telas, navega em sites, baixa e organiza arquivos. Cada agente é um insetinho de máscara
branca que aparece na tela enquanto trabalha.

> **Exemplo:** _"Abra o Excel, crie uma planilha com os meses do ano e salve em Documentos."_

## 📸 Por dentro

<p align="center">
  <img src="docs/telas/inicio.png" width="860" alt="Tela inicial do painel do Vesperian com o tutorial de três passos">
</p>

<table>
<tr>
<td width="50%" align="center">
  <img src="docs/telas/tarefas.png" alt="Tela de tarefas: escolha o modo e descreva o pedido"><br>
  <sub><b>Tarefas</b> — escolha o modo, descreva o pedido e acompanhe ao vivo</sub>
</td>
<td width="50%" align="center">
  <img src="docs/telas/configuracoes.png" alt="Tela de configurações: provedor, modelo e chave da I.A"><br>
  <sub><b>Configurações</b> — qualquer I.A, a chave fica só no seu computador</sub>
</td>
</tr>
</table>

<p align="center">
  <img src="docs/telas/galeria.png" width="720" alt="Galeria de aparências: insetos, robôs e outros bichinhos"><br>
  <sub>Mais de 100 bichinhos para vestir os agentes</sub>
</p>

## ✨ O que ele faz

<table>
<tr>
<td width="50%" valign="top">

**🎯 Modo direto**<br>
Você pede, ele executa passo a passo no computador escolhido.

</td>
<td width="50%" valign="top">

**🧭 Explorar**<br>
Percorre um programa ou site, entende as telas e guarda um mapa para as próximas tarefas.

</td>
</tr>
<tr>
<td valign="top">

**🌐 Navegador**<br>
Tarefas na web num Chrome separado, sem mexer no seu.

</td>
<td valign="top">

**🧑‍💼 Gerente**<br>
Divide um pedido grande entre vários computadores, responde as dúvidas dos agentes, troca de máquina quem travou e
confere o resultado antes de aceitar.

</td>
</tr>
<tr>
<td valign="top">

**🔁 Continua de onde parou**<br>
Se o computador desligar ou a tarefa cair, ele retoma do último ponto.

</td>
<td valign="top">

**🧠 Aprende sozinho**<br>
Cada tarefa vira lição. O caminho que deu certo ganha pontos e vira o preferido; quando falha, perde.

</td>
</tr>
<tr>
<td valign="top">

**💪 Não para à toa**<br>
Sessão expirada, página travada e login por certificado (se você liberar) ele resolve. Senha, PIN e captcha ficam
com você.

</td>
<td valign="top">

**🖥️ Cria máquinas virtuais**<br>
Com o VirtualBox, gera uma VM com Windows pronta para os agentes, sem você configurar nada.

</td>
</tr>
<tr>
<td valign="top">

**🐞 Aparência**<br>
Mais de 100 bichinhos animados para escolher, um por agente, todos iguais ou misturados.

</td>
<td valign="top">

**🔌 Qualquer I.A**<br>
Claude, OpenAI, Gemini, OpenRouter, Groq, DeepSeek, Mistral, Ollama, LM Studio ou qualquer serviço compatível.

</td>
</tr>
</table>

## 🚀 Instalação

1. Baixe o `Vesperian-Setup-x.y.z.exe` na página de [versões](https://github.com/R0OFy2/vesperian/releases/latest).
2. Abra o arquivo. Como o instalador não é assinado, o Windows pode mostrar _"O Windows protegeu o computador"_:
   clique em **Mais informações** → **Executar assim mesmo**.
3. Siga o instalador. Marque **Instalar o VirtualBox** se quiser que ele crie VMs.
4. O painel abre no navegador. Em **Configurações**, escolha a I.A, o modelo e cole a sua chave.

O tutorial da tela inicial guia o resto. Requisitos e detalhes em [docs/instalacao.md](docs/instalacao.md).

## 🔒 Segurança

| | |
|---|---|
| 🔑 **Sua chave fica com você** | Nada sai do seu computador além das chamadas para a I.A que você escolheu. Sem telemetria. |
| 🙅 **Não digita senhas** | Senha, PIN, captcha e códigos por SMS ficam com você, que é chamado na hora. |
| 🪪 **Certificado digital** | Desligado por padrão. Se ligar, ele escolhe o certificado instalado, mas nunca digita o PIN. |
| 🛡️ **Modo seguro** | Ligado por padrão: pede licença antes de enviar, excluir, pagar e afins. |
| 🚪 **Painel protegido** | Exige código de acesso, mesmo no próprio computador. |
| ⏸️ **Freio de mão** | **Parar** no painel ou **Ctrl+Alt+Pause** no computador. |

Mais em [docs/seguranca.md](docs/seguranca.md). Encontrou uma falha? Veja [SECURITY.md](SECURITY.md).

## 🧩 Como funciona

```mermaid
flowchart LR
    P[Painel<br>no navegador] --> S[Servidor<br>Vesperian]
    S <--> IA[(I.A escolhida)]
    S <--> A1[Agente<br>PC 1]
    S <--> A2[Agente<br>PC 2]
    S <--> C[Chrome<br>do servidor]
```

A cada passo o servidor pede uma foto da tela ao agente, manda para a I.A junto com as lições e mapas que já conhece,
recebe a próxima ação (clicar, digitar…), confere as travas e o modo seguro, e o agente executa. Os agentes sempre
abrem a conexão com o servidor, então funcionam atrás de NAT e firewall.
Detalhes em [docs/como-funciona.md](docs/como-funciona.md).

## 🛠️ Para desenvolvedores

```
servidor/         painel e cérebro (Python 3.10+, FastAPI)
agente-windows/   agente que roda em cada Windows (C#, .NET Framework 4)
instalador/       gera o Vesperian-Setup.exe (PyInstaller + Inno Setup)
docs/             documentação
```

Rodar o servidor sem instalar:

```bash
cd servidor
pip install -e ".[testes]"
python -m vesperian   # painel em http://localhost:8765
pytest
```

Gerar o instalador no Windows: `instalador\gerar.ps1`. Ao criar uma tag `v*`, o GitHub Actions gera e publica o
instalador sozinho. Quer ajudar? Leia o [CONTRIBUTING.md](CONTRIBUTING.md).

## 📄 Licença

[MIT](LICENSE) — use, modifique e distribua à vontade.

<div align="center">
<br>
<sub>Feito com 🐞 e muita paciência com telas de sistema.</sub>
</div>

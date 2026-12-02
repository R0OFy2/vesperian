<p align="center"><img src="docs/mascote.png" width="160" alt="Vesperian"></p>

<h1 align="center">Vesperian</h1>

<p align="center">Agentes de I.A que usam o computador como uma pessoa: veem a tela, clicam, digitam e terminam a tarefa.</p>

---

O Vesperian é gratuito e de código aberto (MIT). Você descreve o que quer em português, escolhe o computador e ele faz:
abre programas, preenche telas, navega em sites, baixa e organiza arquivos. Cada agente é um insetinho de máscara branca
que aparece na tela enquanto trabalha.

## O que ele faz

- **Modo direto**: você pede, ele executa passo a passo no computador escolhido.
- **Explorar**: ele percorre um programa ou site, entende as telas e guarda um mapa para usar nas próximas tarefas.
- **Navegador**: tarefas na web num Chrome separado, sem mexer no seu.
- **Gerente**: divide um pedido grande em partes e distribui entre vários computadores ao mesmo tempo. Ele olha a
  tela de cada agente, responde as dúvidas, passa para outro computador quem travou, confere o resultado antes de
  aceitar e responde quando você pergunta "falta muito?".
- **Continua de onde parou**: se o computador desligar ou a tarefa cair, ele retoma do último ponto.
- **Aprende sozinho**: cada tarefa terminada vira uma lição, e o caminho que deu certo ganha pontos e vira o
  preferido (quando falha, perde pontos). Ao abrir um programa ou site, ele recebe o mapa dos caminhos que já conhece.
- **Não para à toa**: sessão expirada, página travada e login por certificado digital (se você liberar) ele resolve
  sozinho. Senha, PIN e captcha continuam com você.
- **Aparência**: mais de 100 bichinhos animados para escolher, um por agente, todos iguais ou misturados.
- **Cria máquinas virtuais**: com o VirtualBox, gera uma VM com Windows pronta para os agentes, sem você configurar nada.
- **Qualquer I.A**: Claude, OpenAI, Gemini, OpenRouter, Groq, DeepSeek, Mistral, Ollama, LM Studio ou qualquer serviço compatível.

## Instalação

1. Baixe o `Vesperian-Setup.exe` na página de [versões](../../releases).
2. Abra o arquivo. O Windows pode mostrar "O Windows protegeu o computador", porque o instalador não é assinado.
   Clique em **Mais informações** e depois em **Executar assim mesmo**.
3. Siga o instalador. Marque "Instalar o VirtualBox" se quiser que ele crie VMs.
4. O painel abre no navegador. Em **Configurações**, escolha a I.A, o modelo e cole a sua chave.

O tutorial da tela inicial guia o resto. Mais detalhes em [docs/instalacao.md](docs/instalacao.md).

## Segurança

- A chave da I.A fica só no seu computador. O Vesperian não envia nada para lugar nenhum além da I.A que você escolheu.
- Ele não digita senhas: campos de senha, PIN, captcha e códigos por SMS ficam com você, que é chamado na hora.
- O login por certificado digital vem desligado. Se você ligar, ele escolhe o certificado já instalado, mas nunca
  digita o PIN.
- No **modo seguro** (ligado por padrão), ele pede licença antes de clicar em botões como enviar, excluir ou pagar.
- O painel exige um código de acesso, mesmo no próprio computador.

Veja [docs/seguranca.md](docs/seguranca.md).

## Para desenvolvedores

```
servidor/         painel e cérebro (Python 3.10+, FastAPI)
agente-windows/   agente que roda em cada Windows (C#, .NET Framework 4)
instalador/       gera o Vesperian-Setup.exe (PyInstaller + Inno Setup)
```

Rodar o servidor sem instalar:

```
cd servidor
pip install -e .[testes]
python -m vesperian
pytest
```

Gerar o instalador no Windows: `instalador\gerar.ps1`. Ao criar uma tag `v*`, o GitHub Actions gera e publica o
instalador sozinho. Como as peças conversam: [docs/como-funciona.md](docs/como-funciona.md).

## Licença

MIT. Veja [LICENSE](LICENSE).

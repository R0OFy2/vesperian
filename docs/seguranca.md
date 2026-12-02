# Segurança

O Vesperian controla mouse e teclado de verdade. Use em computadores e contas em que você tem permissão para isso,
de preferência numa VM.

## O que ele nunca faz

- Digitar em campos de senha. Quando precisa de login, ele para e chama você.
- Resolver captcha ou digitar PIN de certificado.
- Escolher certificado digital sem você ligar essa opção em Configurações.
- Abrir endereços da rede local ou arquivos do disco pelo navegador dele.
- Enviar dados para outro lugar além da I.A configurada. Não há telemetria.

## Modo seguro

Ligado por padrão. Antes de clicar em algo com nome de ação séria (enviar, excluir, pagar, transferir, confirmar,
assinar e parecidos), a tarefa para e pergunta. Você permite ou nega no painel.

## Gerente

No modo Gerente, as dúvidas dos agentes vão primeiro para o gerente, que olha a tela e responde. Ele só chama você
para senha, PIN, captcha ou código por SMS.

## Travas

- A mesma ação repetida três vezes sem mudar nada na tela é bloqueada.
- Cada tarefa tem limite de passos (Configurações).
- O botão **Parar** interrompe na hora. No computador, **Ctrl+Alt+Pause** pausa o agente.

## Painel

O painel sempre pede o código de acesso, que fica em `%APPDATA%\Vesperian\config.json`. O atalho do Vesperian já abre
o painel com ele. Cada agente tem o próprio passe, guardado apenas como hash no servidor.

## Encontrou uma falha?

Veja o [SECURITY.md](../SECURITY.md): use o aviso privado de vulnerabilidade do GitHub, sem detalhes em issues públicas.

# Como funciona

```
 painel (navegador) ──► servidor Vesperian ──► I.A escolhida
                              │
                 ┌────────────┼────────────┐
            agente PC 1   agente PC 2   Chrome do servidor
```

## Servidor (`servidor/vesperian`)

| Arquivo          | Papel                                                        |
|------------------|--------------------------------------------------------------|
| `app.py`         | rotas do painel e dos agentes                                |
| `tarefas.py`     | laço de cada tarefa: foto, I.A decide, agente executa        |
| `llm.py`         | adaptadores dos provedores (formato Anthropic e OpenAI)      |
| `ferramentas.py` | ferramentas que a I.A pode usar e regras do modo seguro      |
| `aprendizado.py` | lições e mapas das telas                                     |
| `caminhos.py`    | caminhos com pontos (dopamina) e mapa da memória             |
| `agentes.py`     | fila de comandos de cada agente                              |
| `navegador.py`   | Chrome via DevTools para o modo navegador                    |
| `maquinas.py`    | criação das VMs no VirtualBox                                |
| `banco.py`       | SQLite                                                       |

## Protocolo do agente

O agente abre conexões com o servidor (nunca o contrário), então funciona atrás de NAT e firewall.
Todas as chamadas levam `Authorization: Agente <passe>`.

| Rota                         | Uso                                                      |
|------------------------------|----------------------------------------------------------|
| `POST /api/agente/entrar`    | anuncia nome, tela e capacidades                         |
| `POST /api/agente/proximo`   | espera até 25 s pelo próximo comando                     |
| `POST /api/agente/resultado` | devolve o resultado de um comando                        |
| `POST /api/agente/quadro`    | miniatura da tela para o painel                          |

Comandos principais: `foto`, `clicar`, `digitar`, `tecla`, `rolar`, `arrastar`, `esperar_estavel`, `abrir_programa`,
`abrir_site`, `janelas`, `ativar_janela`, `ler_janela`, `alvo`, `elementos`, `clicar_elemento`, `arquivos`.
As coordenadas são sempre na escala da foto (lado maior 1366).

## Uma tarefa

1. O servidor pede uma foto ao agente.
2. Manda à I.A o pedido, as lições que combinam, os mapas e as últimas fotos.
3. A I.A responde com uma ferramenta (clicar, digitar…). O servidor confere o modo seguro e as travas.
4. O agente executa e devolve o resultado. Volta ao passo 1.
5. Em `terminar`, a tarefa vira lição e o caminho ganha (ou perde) pontos. A cada passo, um ponto de retomada é
   salvo.

## Gerente

1. Divide o pedido em partes e cria uma tarefa para cada uma.
2. Quando um agente usa `pedir_ajuda`, o gerente recebe a dúvida com a foto da tela e responde. Só chama a pessoa
   para senha, PIN, captcha ou SMS.
3. Três respostas seguidas sem o agente avançar: a parte recomeça de onde parou em outro computador, com instrução
   nova (até 3 vezes).
4. Parte terminada é conferida contra o pedido; se falta algo, volta para completar (até 2 vezes).
5. Se nenhuma parte foi feita, a tarefa fica "parada" com o motivo, nunca "feita".

## VMs

`maquinas.py` usa o `VBoxManage`: cria a VM com EFI e TPM, faz instalação desassistida do Windows e, no primeiro
logon, roda um script que baixa o agente de `http://10.0.2.2:<porta>` e entra com um passe de uso único.

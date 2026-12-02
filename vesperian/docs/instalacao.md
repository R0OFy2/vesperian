# Instalação

## Requisitos

- Windows 10 ou 11, 64 bits.
- Uma chave de alguma I.A (ou o Ollama/LM Studio rodando no próprio computador).
- Para criar VMs: VirtualBox 7 (o instalador oferece instalar), 8 GB de RAM livres e 64 GB de disco.

## Aviso do Windows

O instalador não é assinado digitalmente, então o Windows avisa que o editor é desconhecido.

- Tela azul "O Windows protegeu o computador": clique em **Mais informações** e **Executar assim mesmo**.
- Se o navegador bloquear o download: abra os downloads, clique em **Manter** e depois em **Manter mesmo assim**.

Quem preferir pode gerar o próprio instalador a partir do código (`instalador\gerar.ps1`).

## Primeiro uso

1. Abra o Vesperian pelo atalho. O painel abre em `http://localhost:8765`.
2. **Configurações**: escolha o provedor, o modelo e cole a chave. Use **Testar** para conferir.
3. **Computadores**: escolha uma opção.
   - **Criar VM**: o Vesperian baixa a imagem de avaliação do Windows direto da Microsoft (ou usa uma ISO sua),
     instala tudo e liga o agente sozinho. Leva de 20 a 40 minutos.
   - **Este computador ou outro da rede**: gere um passe, baixe o agente em `http://<servidor>:8765/baixar/VesperianAgent.exe`,
     abra e cole o endereço do servidor e o passe.
4. **Tarefas**: escreva o pedido, escolha o modo e o computador.

## Onde ficam os dados

`%APPDATA%\Vesperian`: configuração, banco de tarefas e lições. Para começar do zero, feche o Vesperian e apague a pasta.

## Desinstalar

Painel de Controle > Programas > Vesperian. As VMs ficam no VirtualBox e podem ser apagadas por lá ou pelo painel.

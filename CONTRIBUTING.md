# Contribuindo

Valeu pelo interesse! Ajuda é bem-vinda em código, documentação, bichinhos novos e relatos de uso.

## Ambiente

```bash
cd servidor
python -m venv .venv
source .venv/bin/activate      # no Windows: .venv\Scripts\activate
pip install -e ".[testes]"
python -m vesperian            # abre o painel em http://localhost:8765
pytest
```

O agente do Windows compila com o C# que já vem no sistema:

```powershell
.\agente-windows\compilar.ps1
```

## Antes do pull request

- Rode `pytest` no `servidor/`.
- Escreva código, nomes e mensagens em português, como o resto do projeto.
- Mudanças grandes: abra uma issue antes para conversarmos.
- Nunca inclua chaves, passes ou dados de tarefas reais.

Como as peças se encaixam: [docs/como-funciona.md](docs/como-funciona.md).

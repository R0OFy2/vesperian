import argparse
import os
import socket
import threading
import webbrowser

import uvicorn

from . import config as configuracao
from .app import criar_app


def main() -> None:
    p = argparse.ArgumentParser(prog="vesperian", description="Servidor e painel do Vesperian")
    p.add_argument("--porta", type=int, default=int(os.environ.get("VESPERIAN_PORTA", 8765)))
    p.add_argument("--host", default=os.environ.get("VESPERIAN_HOST", "0.0.0.0"))
    p.add_argument("--sem-navegador", action="store_true", help="não abre o painel no navegador ao ligar")
    a = p.parse_args()
    cfg = configuracao.carregar()
    url = f"http://localhost:{a.porta}"
    painel = f"{url}/?token={cfg.token_do_painel}"
    if _porta_ocupada(a.porta):
        # Já está rodando (atalho aberto de novo): só mostra o painel.
        webbrowser.open(painel)
        return
    print(f"Dados em: {configuracao.pasta_de_dados()}")
    print(f"Painel: {painel}")
    if not a.sem_navegador:
        threading.Timer(1.5, lambda: webbrowser.open(painel)).start()
    uvicorn.run(criar_app(porta=a.porta), host=a.host, port=a.porta, log_level="warning")


def _porta_ocupada(porta: int) -> bool:
    with socket.socket() as s:
        s.settimeout(0.5)
        return s.connect_ex(("127.0.0.1", porta)) == 0


if __name__ == "__main__":
    main()

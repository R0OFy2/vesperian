"""Ponto de entrada do vesperian.exe (empacotado pelo PyInstaller, sem janela de console)."""
import sys

from vesperian import config

if sys.stdout is None or sys.stderr is None:
    log = open(config.pasta_de_dados() / "vesperian.log", "a", encoding="utf-8", buffering=1)
    sys.stdout = sys.stdout or log
    sys.stderr = sys.stderr or log

from vesperian.__main__ import main  # noqa: E402

main()

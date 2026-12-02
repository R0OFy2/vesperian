import json
import os
import secrets
import threading
from dataclasses import asdict, dataclass, field
from pathlib import Path


def pasta_de_dados() -> Path:
    if os.environ.get("VESPERIAN_DADOS"):
        p = Path(os.environ["VESPERIAN_DADOS"])
    elif os.name == "nt":
        p = Path(os.environ.get("APPDATA", Path.home())) / "Vesperian"
    else:
        p = Path.home() / ".vesperian"
    p.mkdir(parents=True, exist_ok=True)
    return p


@dataclass
class Configuracao:
    provedor: str = "anthropic"          # anthropic | openai (e qualquer API compatível)
    endereco: str = ""                   # vazio = endereço padrão do provedor
    modelo: str = ""
    chave: str = ""
    modo_seguro: bool = True             # pede permissão antes de enviar, apagar ou pagar
    passos_maximos: int = 150
    fotos_na_conversa: int = 3           # quantas fotos antigas ficam na conversa com a LLM
    chrome: str = ""                     # caminho do Chrome; vazio = procura sozinho
    certificado_liberado: bool = False   # pode entrar nos sites pelo certificado digital instalado no computador
    aparencia_modo: str = "cada_um"      # cada_um | todos_iguais | misturado
    aparencia: str = "inseto"            # a aparência de todos no modo todos_iguais
    token_do_painel: str = field(default_factory=lambda: secrets.token_urlsafe(24))

    def publica(self) -> dict:
        d = asdict(self)
        d["chave"] = ("•" * 8 + self.chave[-4:]) if self.chave else ""
        d.pop("token_do_painel")
        return d


_trava = threading.Lock()


def _arquivo() -> Path:
    return pasta_de_dados() / "config.json"


def carregar() -> Configuracao:
    with _trava:
        arq = _arquivo()
        if arq.exists():
            dados = json.loads(arq.read_text(encoding="utf-8"))
            conhecidos = Configuracao.__dataclass_fields__
            cfg = Configuracao(**{k: v for k, v in dados.items() if k in conhecidos})
        else:
            cfg = Configuracao()
        for campo, variavel in (("chave", "VESPERIAN_CHAVE"), ("provedor", "VESPERIAN_PROVEDOR"),
                                ("modelo", "VESPERIAN_MODELO"), ("endereco", "VESPERIAN_ENDERECO")):
            if os.environ.get(variavel):
                setattr(cfg, campo, os.environ[variavel])
        if not arq.exists():
            _gravar(cfg)
        return cfg


def _gravar(cfg: Configuracao) -> None:
    arq = _arquivo()
    tmp = arq.with_suffix(".tmp")
    tmp.write_text(json.dumps(asdict(cfg), indent=2, ensure_ascii=False), encoding="utf-8")
    try:
        os.chmod(tmp, 0o600)
    except OSError:
        pass
    tmp.replace(arq)


def salvar(cfg: Configuracao) -> None:
    with _trava:
        _gravar(cfg)

"""Saída (texto ou JSON), cores, erros e pequenas ajudas comuns."""

import json
import os
import re
import sys
import time


class LdrErro(Exception):
    """Erro que o usuário entende: a mensagem vai para a tela, sem traceback. codigo: o código de saída."""

    def __init__(self, msg, codigo=2, dica=None):
        super().__init__(msg)
        self.codigo = codigo
        self.dica = dica


def _cores():
    if os.environ.get("NO_COLOR") or not sys.stdout.isatty():
        return False
    if os.name == "nt":  # liga as cores ANSI no terminal do Windows 10+
        try:
            import ctypes

            k = ctypes.windll.kernel32
            h = k.GetStdHandle(-11)
            modo = ctypes.c_uint32()
            if k.GetConsoleMode(h, ctypes.byref(modo)):
                k.SetConsoleMode(h, modo.value | 0x0004)
        except Exception:
            return False
    return True


COR = _cores()
# a paleta do Donnie no launcher: rosa #FF2F93, laranja do Donnie AMD #FF8A2A
_COD = {"rosa": "38;2;255;47;147", "laranja": "38;2;255;138;42", "verde": "32", "amarelo": "33", "vermelho": "31",
        "cinza": "90", "negrito": "1"}


def cor(texto, nome):
    return f"\x1b[{_COD[nome]}m{texto}\x1b[0m" if COR and nome in _COD else str(texto)


def titulo(texto):
    return cor(texto, "rosa") if COR else texto


def veredito_cor(v):
    return {"aprovar": "verde", "ok": "verde", "passou": "verde", "reprovar": "vermelho", "falhou": "vermelho",
            "atencao": "amarelo", "aviso": "amarelo", "faltam_dados": "cinza"}.get(v, "negrito")


def tabela(linhas, colunas, titulos=None):
    """Tabela de texto simples: linhas = lista de dicts; colunas = chaves."""
    titulos = titulos or colunas
    txt = [[fmt(r.get(c)) for c in colunas] for r in linhas]
    larg = [max([len(t)] + [len(x[i]) for x in txt]) for i, t in enumerate(titulos)]
    out = ["  ".join(t.ljust(larg[i]) for i, t in enumerate(titulos)), "  ".join("-" * w for w in larg)]
    out += ["  ".join(x[i].ljust(larg[i]) for i in range(len(colunas))) for x in txt]
    return "\n".join(out)


def fmt(v):
    if v is None:
        return "-"
    if isinstance(v, bool):
        return "sim" if v else "não"
    if isinstance(v, float):
        return f"{v:.3f}".rstrip("0").rstrip(".") if abs(v) < 1 else f"{v:.1f}"
    return str(v)


def pct(v, casas=1):
    return "-" if v is None else f"{v * 100:.{casas}f}%"


def emitir(dados, texto=None, como_json=False):
    """Imprime o resultado: JSON (agentes, --json) ou o texto feito por texto(dados)."""
    if como_json or texto is None:
        print(json.dumps(dados, ensure_ascii=False, indent=2, default=str))
    else:
        s = texto(dados)
        if s:
            print(s)


def duracao(s):
    """'7d', '12h', '30m', '2w' ou um número de dias -> segundos."""
    m = re.fullmatch(r"\s*(\d+(?:\.\d+)?)\s*([smhdw]?)\s*", str(s))
    if not m:
        raise LdrErro(f"duração inválida: {s} (use 7d, 12h, 30m)")
    n, u = float(m[1]), m[2] or "d"
    return n * {"s": 1, "m": 60, "h": 3600, "d": 86400, "w": 7 * 86400}[u]


def iso(ts=None):
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(ts if ts is not None else time.time()))


def versao_tupla(v):
    """'v0.2.10' / 'donnie-v0.2.1' / '0.2.1-teste.3' -> tupla comparável (0, 2, 1, 3)."""
    nums = re.findall(r"\d+", re.sub(r"^[^\d]*", "", str(v)))
    return tuple(int(n) for n in nums) or (0,)


def so_versao(tag):
    """'donnie-v0.2.0' -> '0.2.0'; 'donnieteste-v0.2.1.2' -> '0.2.1.2'."""
    m = re.search(r"v?(\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?)$", str(tag))
    return m[1] if m else str(tag)

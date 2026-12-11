"""Põe no pacote do Clancy os runtimes que o launcher dele baixaria: D3D12 (Agility SDK), FSR e DLSS.

  python3 -I clancy_runtimes.py <apps/clancy-launcher/src/deps.rs da versão> <pasta bin do pacote>

Os endereços e o SHA-256 de cada arquivo saem do próprio código do Clancy daquela versão (as constantes do deps.rs):
cada arquivo vem da fonte (nuget.org da Microsoft, GitHub da AMD e da NVIDIA) e só entra se o SHA-256 bater. Se o
deps.rs mudar de formato, o script para com erro (o backup falha e avisa) em vez de montar um pacote pela metade.
Ficam de fora os opcionais que o launcher deles só baixa a pedido (XeSS, SDL3, Streamline).
"""
import hashlib
import io
import pathlib
import re
import sys
import urllib.request
import zipfile


def texto(fonte, nome):
    m = re.search(rf'const {nome}: &str\s*=\s*"([^"]+)";', fonte)
    if not m:
        raise SystemExit(f"o deps.rs não tem a constante {nome}")
    return m.group(1)


def arquivos(fonte, nome):
    m = re.search(rf"const {nome}: \[\(&str, &str\); \d+\]\s*=\s*\[(.*?)\];", fonte, re.S)
    if not m:
        raise SystemExit(f"o deps.rs não tem a lista {nome}")
    pares = re.findall(r'\("([^"]+)",\s*"([0-9A-Fa-f]{64})"\)', m.group(1))
    if not pares:
        raise SystemExit(f"a lista {nome} do deps.rs veio vazia")
    for arq, _ in pares:
        if not re.fullmatch(r"[A-Za-z0-9_.-]+\.dll", arq):
            raise SystemExit(f"nome estranho em {nome}: {arq}")
    return pares


def baixar(url):
    if not url.startswith(("https://www.nuget.org/", "https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/", "https://raw.githubusercontent.com/NVIDIA/")):
        raise SystemExit(f"endereço fora das fontes esperadas: {url}")
    pedido = urllib.request.Request(url, headers={"User-Agent": "backup-clancy"})
    with urllib.request.urlopen(pedido, timeout=300) as r:
        return r.read()


def conferir(dados, sha, o_que):
    tem = hashlib.sha256(dados).hexdigest()
    if tem.lower() != sha.lower():
        raise SystemExit(f"SHA-256 de {o_que}: {tem}, e não {sha}")


def main(deps, bin_dir):
    fonte = pathlib.Path(deps).read_text(encoding="utf-8")
    bin_dir = pathlib.Path(bin_dir)
    origem = []

    url = texto(fonte, "AGILITY_URL")
    pacote = baixar(url)
    conferir(pacote, texto(fonte, "AGILITY_SHA"), url)
    with zipfile.ZipFile(io.BytesIO(pacote)) as z:
        for nome, sha in arquivos(fonte, "AGILITY_FILES"):
            dados = z.read(f"build/native/bin/x64/{nome}")
            conferir(dados, sha, nome)
            (bin_dir / "D3D12").mkdir(parents=True, exist_ok=True)
            (bin_dir / "D3D12" / nome).write_bytes(dados)
        for licenca in ("LICENSE.txt", "LICENSE-CODE.txt"):
            if licenca in z.namelist():
                (bin_dir / "D3D12" / licenca).write_bytes(z.read(licenca))
    origem.append(f"D3D12\\  Microsoft DirectX 12 Agility SDK: {url}")

    for pasta, base_nome, lista in (("fsr", "FSR_BASE", "FSR_FILES"), ("dlss", "DLSS_BASE", "DLSS_FILES")):
        base = texto(fonte, base_nome)
        for nome, sha in arquivos(fonte, lista):
            dados = baixar(base + nome)
            conferir(dados, sha, nome)
            (bin_dir / pasta).mkdir(parents=True, exist_ok=True)
            (bin_dir / pasta / nome).write_bytes(dados)
        origem.append(f"{pasta}\\  {base}")

    (bin_dir / "RUNTIMES-ORIGEM.txt").write_text(
        "Arquivos de terceiros postos aqui pelo backup do Launcher do Rafa, cada um baixado da fonte e conferido com o\n"
        "SHA-256 que o código do Clancy desta versão fixa (apps/clancy-launcher/src/deps.rs). Cada um segue a licença do\n"
        "autor dele (Microsoft, AMD, NVIDIA).\n\n" + "\n".join(origem) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])

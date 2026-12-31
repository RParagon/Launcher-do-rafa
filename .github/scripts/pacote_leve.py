"""Divide um pacote do larp em dois: o leve (o que muda a cada versão) e as DLLs grandes (DLSS, FSR, D3D12, SDL).

  python3 -I pacote_leve.py <pacote completo.zip> <pasta de saída>

Grava na pasta de saída:
  larp-leve.zip    tudo menos as DLLs de 1 MB ou mais
  larp-leve.json   todos os arquivos do pacote completo: caminho, tamanho, SHA-256 e se está no leve

O launcher só usa o leve quando cada DLL que ficou de fora já está instalada com o mesmo SHA-256. Se uma delas mudou
(ou falta), baixa o pacote completo, como antes.
"""
import hashlib
import json
import pathlib
import sys
import zipfile

GRANDE = 1 << 20
PROGRAMAS = ("larp.exe", "vodka.exe", "clancy.exe", "whiskey.exe", "vodka-continued.exe", "tequila.exe", "kovak.exe", "yotikz.exe", "palmline.exe", "kelvaroq-engine.exe")


def dividir(pacote, saida):
    saida = pathlib.Path(saida)
    arquivos = []
    with zipfile.ZipFile(pacote) as cheio, \
            zipfile.ZipFile(saida / "larp-leve.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as leve:
        for item in cheio.infolist():
            if item.is_dir():
                continue
            nome = item.filename
            if "\\" in nome or ":" in nome or nome.startswith("/") or ".." in nome.split("/"):
                raise SystemExit(f"caminho estranho no pacote: {nome}")
            dados = cheio.read(item)
            no_leve = not (nome.lower().endswith(".dll") and len(dados) >= GRANDE)
            arquivos.append({"caminho": nome, "tamanho": len(dados), "sha256": hashlib.sha256(dados).hexdigest(), "leve": no_leve})
            if no_leve:
                leve.writestr(zipfile.ZipInfo(nome, item.date_time), dados, zipfile.ZIP_DEFLATED, 9)
    if len({a["caminho"].lower() for a in arquivos}) != len(arquivos):
        raise SystemExit("o pacote tem arquivos repetidos")
    # o programa de cada port: o Whiskey e o Project Kovak são o VODKA com outro nome (sem eles na lista, o pacote leve
    # deles nunca saía e o job "leve" falhava a cada backup)
    if not any(a["leve"] and a["caminho"].lower().endswith(PROGRAMAS) for a in arquivos):
        raise SystemExit("o pacote não tem o programa do port (" + ", ".join(PROGRAMAS) + ")")
    (saida / "larp-leve.json").write_text(json.dumps({"formato": 1, "arquivos": arquivos}, indent=0), encoding="utf-8")
    return arquivos


if __name__ == "__main__":
    dividir(sys.argv[1], sys.argv[2])

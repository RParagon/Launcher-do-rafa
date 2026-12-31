"""O pacote leve do larp: só as DLLs grandes ficam de fora, e a lista descreve o pacote completo."""
import hashlib
import json
import pathlib
import tempfile
import unittest
import zipfile

from pacote_leve import GRANDE, dividir


class PacoteLeve(unittest.TestCase):
    def dividir(self, arquivos):
        with tempfile.TemporaryDirectory() as pasta:
            pasta = pathlib.Path(pasta)
            with zipfile.ZipFile(pasta / "cheio.zip", "w") as z:
                for nome, dados in arquivos.items():
                    z.writestr(nome, dados)
            dividir(pasta / "cheio.zip", pasta)
            with zipfile.ZipFile(pasta / "larp-leve.zip") as z:
                leve = {n: z.read(n) for n in z.namelist()}
            return leve, json.loads((pasta / "larp-leve.json").read_text(encoding="utf-8"))

    def test_divide(self):
        cheio = {"Larp/bin/larp.exe": b"e" * (GRANDE + 1), "Larp/bin/dlss/nvngx.dll": b"d" * GRANDE, "Larp/bin/pequena.dll": b"p",
                 "Larp/bin/shader-replace/a.dxil": b"s"}
        leve, lista = self.dividir(cheio)
        self.assertEqual(set(cheio) - set(leve), {"Larp/bin/dlss/nvngx.dll"})
        self.assertEqual(lista["formato"], 1)
        self.assertEqual({a["caminho"]: a["sha256"] for a in lista["arquivos"]}, {n: hashlib.sha256(d).hexdigest() for n, d in cheio.items()})
        self.assertTrue(all(a["leve"] == (a["caminho"] in leve) for a in lista["arquivos"]))

    def test_vodka_com_outro_nome(self):
        for exe in ("whiskey.exe", "vodka-continued.exe", "tequila.exe", "kovak.exe", "vodka.exe", "clancy.exe", "yotikz.exe", "palmline.exe", "native/kelvaroq-engine.exe"):
            leve, _ = self.dividir({exe: b"e", "D3D12/D3D12Core.dll": b"d" * GRANDE})
            self.assertEqual(set(leve), {exe})

    def test_recusa(self):
        for ruim in ({"leia.txt": b"x"}, {"../larp.exe": b"x"}, {"a/larp.exe": b"x", "A/larp.exe": b"y"}):
            with self.assertRaises(SystemExit):
                self.dividir(ruim)


if __name__ == "__main__":
    unittest.main()

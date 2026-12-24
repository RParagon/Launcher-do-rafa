"""O 4 Players Co-op: a base de cada versão, o pacote do port (sobre o larp) e os arquivos do mod menu, nos formatos novos."""
import hashlib
import os
import pathlib
import re
import subprocess
import sys
import tempfile
import unittest
import zipfile

AQUI = os.path.dirname(os.path.abspath(__file__))
FLUXOS = pathlib.Path(AQUI).parent / "workflows"
SHVI = {"runtime/shvi/coop.ini": b"clones = 3", "runtime/shvi/shvi_core.dll": b"MZcore",
        "runtime/shvi/natives/1794606036.json": b"{}", "runtime/shvi/plugins/story_probe.asi": b"MZasi"}
PAPEIS = {"LICENSE": b"gpl", "README.md": b"r", "CONTROLS.md": b"c", "PROVENANCE.json": b"{}", "THIRD_PARTY_NOTICES.md": b"t",
          "docs/GTAVI-Coop-Image1.jpg": b"j", "licenses/rust/x-1.0/LICENSE-MIT.md": b"l", "Play-Coop.cmd": b"p", "scripts/launch-coop.ps1": b"s"}
V10 = SHVI | {"larp-coop.exe": b"MZcoop", "README.md": b"r", "Play-Coop.cmd": b"p", "scripts/launch-coop.ps1": b"s"}
V11 = SHVI | PAPEIS | {"bin/larp-coop.exe": b"MZcoop"}
V21 = SHVI | PAPEIS | {"vodka-coop.exe": b"MZvodka"}
LARP = {"Larp/bin/larp.exe": b"MZlarp", "Larp/LICENSE": b"gpl do larp", "Larp/SHA256SUMS.txt": b"do larp"}


class Caso(unittest.TestCase):
    def setUp(self):
        t = tempfile.TemporaryDirectory()
        self.addCleanup(t.cleanup)
        self.d = pathlib.Path(t.name)

    def zip(self, nome, arquivos, somas=False):
        with zipfile.ZipFile(self.d / nome, "w") as z:
            for n, b in arquivos.items():
                z.writestr(n, b)
            if somas:
                z.writestr("SHA256SUMS.txt", "".join(f"{hashlib.sha256(b).hexdigest()}  {n}\n" for n, b in arquivos.items()))
        return str(self.d / nome)

    def roda(self, script, *args, entrada=None):
        return subprocess.run([sys.executable, "-I", os.path.join(AQUI, script), *args], input=entrada, capture_output=True,
                              env=os.environ | {"PYTHONUTF8": "1"})


class Base(Caso):
    def base(self, tag, readme):
        r = self.roda("coop4_base.py", tag, entrada=readme.encode())
        return r.stdout.decode().strip() if r.returncode == 0 else None

    def test_cada_versao(self):
        self.assertEqual(self.base("v1.0.0", "sem versão"), "larp v1.2.4")
        self.assertEqual(self.base("v1.1.0", "# 4PlayersCoop v1.1.0 for LarpCity 1.2.4"), "larp v1.2.4")
        self.assertEqual(self.base("v2.1.0", "Stable release for **VODKA v0.7.3**\n> **Using LarpCity 1.2.4?** use v1.1.0"), "vodka v0.7.3")
        self.assertIsNone(self.base("v3.0.0", "nada"))


class Pacote(Caso):
    def monta(self, mod, somas=False):
        saida = self.d / "s.zip"
        r = self.roda("coop4_pacote.py", self.zip("larp.zip", LARP), self.zip("mod.zip", mod, somas), str(saida), "v1.1.0", "v1.2.4")
        if r.returncode:
            return None
        with zipfile.ZipFile(saida) as z:
            return {n: z.read(n) for n in z.namelist()}

    def test_os_dois_formatos_do_larp(self):
        for mod, somas in ((V10, False), (V11, True)):
            p = self.monta(mod, somas)
            self.assertIsNotNone(p)
            self.assertEqual(p["bin/larp-coop.exe"], b"MZcoop")
            self.assertEqual(p["LICENSE"], b"gpl do larp")  # os do larp ficam como estão
            self.assertEqual(p["SHA256SUMS.txt"], b"do larp")
            self.assertNotIn("scripts/launch-coop.ps1", p)
        self.assertEqual(p["4PlayersCoop/LICENSE"], b"gpl")

    def test_o_do_vodka_nao_entra(self):
        self.assertIsNone(self.monta(V21, True))


class ModMenu(Caso):
    def tira(self, mod, somas=True):
        r = self.roda("coop4_modmenu.py", self.zip("m.zip", mod, somas), str(self.d / "saida"), "v1.1.0")
        return r.returncode

    def test_so_os_quatro_arquivos(self):
        for mod, somas in ((V10, False), (V11, True)):
            self.assertEqual(self.tira(mod, somas), 0)
            achados = {p.relative_to(self.d / "saida").as_posix() for p in (self.d / "saida").rglob("*") if p.is_file()}
            self.assertEqual(achados, {n[len("runtime/"):] for n in SHVI} | {"LEIA-ME.txt"})

    def test_o_do_vodka_o_trocado_e_o_desconhecido_param(self):
        self.assertNotEqual(self.tira(V21), 0)
        self.assertNotEqual(self.tira(V11 | {"outro.dll": b"MZ"}), 0)
        self.assertNotEqual(self.tira(V11 | {"SHA256SUMS.txt": b"0" * 64 + b"  runtime/shvi/shvi_core.dll\n"}, False), 0)


class Fluxos(unittest.TestCase):
    def test_o_backup_ve_os_dois_nomes_e_nao_o_codigo(self):
        filtro = re.search(r'test\("(\^4PlayersCoop[^"]+)"\)', (FLUXOS / "backup-coop4.yml").read_text(encoding="utf-8"))[1]
        for nome, vale in (("4PlayersCoop-v1.0-Release.zip", True), ("4PlayersCoop-v1.1.0-Windows-x64.zip", True),
                           ("4PlayersCoop-v2.1.0-Windows-x64.zip", True), ("4PlayersCoop-v2.1.0-Corresponding-Source.zip", False)):
            self.assertEqual(bool(re.search(filtro, nome)), vale, nome)

    def test_o_mod_menu_fica_numa_versao_que_nao_pede_o_vodka(self):
        texto = (FLUXOS / "mod-menu.yml").read_text(encoding="utf-8")
        tag = re.search(r"COOP4_TAG: v(\S+)", texto)[1]
        self.assertLess(int(tag.split(".")[0]), 2)
        self.assertIn(f"4PlayersCoop-v{tag}-", re.search(r"COOP4_ZIP: (\S+)", texto)[1])


if __name__ == "__main__":
    unittest.main()

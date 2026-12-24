"""O pacote do Larp More Better (larpmb_pacote.py): os dois nomes e os dois formatos, cada arquivo conferido."""
import hashlib
import os
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import larpmb_pacote as lp  # noqa: E402


def anexo(nome, tamanho=10, sha=None):
    a = {"name": nome, "size": tamanho, "browser_download_url": "https://x/" + nome}
    return a | ({"digest": "sha256:" + sha} if sha else {})


def release(tag, *nomes, **k):
    return {"tag_name": tag, "draft": False, "prerelease": False, "assets": [n if isinstance(n, dict) else anexo(n) for n in nomes]} | k


class Lista(unittest.TestCase):
    def um(self, *a, **k):
        achados = lp.escolhe([release(*a, **k)])
        return achados[0] if achados else None

    def test_o_nome_novo_da_0_8(self):
        tag, pre, nome, tamanho, partes, somas, sha = self.um(
            "v0.8.1", "larp-more-better-0.8.1-dropin.zip", "LarpMoreBetter-0.8.1-dropin.zip", "LarpMoreBetter-0.8.1.SHA256SUMS.txt",
            anexo("LarpMoreBetter-0.8.1.zip", 227, "ab"), "Source.zip")
        self.assertEqual((tag, pre, nome, tamanho, sha), ("v0.8.1", "false", "LarpMoreBetter-0.8.1.zip", "227", "ab"))
        self.assertEqual(partes, "https://x/LarpMoreBetter-0.8.1.zip")
        self.assertEqual(somas, "https://x/LarpMoreBetter-0.8.1.SHA256SUMS.txt")

    def test_as_partes_da_0_6_3_na_ordem(self):
        z = "larp-more-better-v0.6.3-universal.zip"
        achado = self.um("v0.6.3", anexo(z + ".002", 5), anexo(z + ".001", 7), "larp-more-better-v0.6.3-shaders-universal.zip", "SHA256SUMS.txt")
        self.assertEqual(achado[2:5], (z, "12", f"https://x/{z}.001 https://x/{z}.002"))
        self.assertEqual(achado[6], "-")

    def test_fora_rascunho_teste_e_o_que_nao_e_pacote(self):
        self.assertIsNone(self.um("v0.9.0", "LarpMoreBetter-0.9.0.zip", draft=True))
        self.assertIsNone(self.um("v0.9.0-rc1", "LarpMoreBetter-0.9.0.zip"))
        self.assertIsNone(self.um("v0.9.0", "LarpMoreBetter-0.9.0-rc1.zip", "LarpMoreBetter-0.9.0-source.zip"))
        self.assertEqual(self.um("v0.9.0", "LarpMoreBetter-0.9.0.zip", prerelease=True)[1], "true")


class Monta(unittest.TestCase):
    def monta(self, arquivos, lista, cima=""):
        with tempfile.TemporaryDirectory() as d:
            origem, saida = os.path.join(d, "o.zip"), os.path.join(d, "s.zip")
            with zipfile.ZipFile(origem, "w") as z:
                for n, dados in arquivos.items():
                    z.writestr(cima + n, dados)
                if lista:
                    z.writestr(cima + lista, "".join(f"{hashlib.sha256(b).hexdigest()}  {n}\n" for n, b in arquivos.items()) if isinstance(lista, str) else "")
            lp.monta(origem, saida)
            with zipfile.ZipFile(saida) as z:
                return {n: z.read(n) for n in z.namelist()}

    def test_formato_novo_com_a_lista_na_bin(self):
        a = {"bin/larp.exe": b"MZ1", "bin/version.json": b"{}", "larp-launcher.exe": b"MZ2"}
        saida = self.monta(a, "bin/SHA256SUMS.txt", "LarpMoreBetter-0.8.1/")
        self.assertEqual({k: v for k, v in saida.items() if k in a}, a)
        self.assertIn("bin/SHA256SUMS.txt", saida)

    def test_formato_antigo_com_a_lista_na_raiz(self):
        self.assertIn("bin/larp.exe", self.monta({"bin/larp.exe": b"MZ", "options.ini": b"x"}, "SHA256SUMS.txt"))

    def test_sem_a_lista_ou_com_arquivo_trocado_para(self):
        with self.assertRaises(SystemExit):
            self.monta({"bin/larp.exe": b"MZ"}, None)
        with self.assertRaises(SystemExit):
            self.monta({"larp.exe": b"MZ"}, "SHA256SUMS.txt")
        with tempfile.TemporaryDirectory() as d:
            origem = os.path.join(d, "o.zip")
            with zipfile.ZipFile(origem, "w") as z:
                z.writestr("bin/larp.exe", b"MZ")
                z.writestr("bin/SHA256SUMS.txt", "0" * 64 + "  bin/larp.exe\n")
            with self.assertRaisesRegex(SystemExit, "não confere"):
                lp.monta(origem, os.path.join(d, "s.zip"))


if __name__ == "__main__":
    unittest.main()

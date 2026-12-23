"""O pacote do Yotikz (yotikz_pacote.py): os SETS do libraries.rs deles, cada arquivo conferido, sem o app deles."""
import hashlib
import io
import os
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import yotikz_pacote as yp  # noqa: E402

DLSS, FG, FFX = b"dlss-dll", b"sl-interposer", b"ffx-loader"
SL_ZIP = io.BytesIO()
with zipfile.ZipFile(SL_ZIP, "w") as z:
    z.writestr("bin/x64/sl.interposer.dll", FG)
    z.writestr("bin/x64/sl.common.dll", b"c")
    z.writestr("license.txt", b"nvidia streamline")
SL = SL_ZIP.getvalue()
h = lambda b: hashlib.sha256(b).hexdigest()  # noqa: E731

LIBS = f'''
pub const SETS: [Set; 3] = [
    Set {{
        name: "dlss",
        what: "NVIDIA DLSS 310.9.16 (upscaling on RTX cards)",
        size: "59 MB",
        source: Source::Files {{
            base: "https://github.com/NVIDIA/DLSS/raw/9981c6350dc58c0ce21f024fd65e31e851c31689/lib/Windows_x86_64/rel",
        }},
        files: &[("nvngx_dlss.dll", "{h(DLSS)}")],
    }},
    Set {{
        name: "streamline",
        what: "NVIDIA Streamline",
        size: "276 MB",
        source: Source::Archive {{
            url: "https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip",
            sha256: "{h(SL)}",
            inside: "bin/x64/",
        }},
        files: &[
            ("sl.interposer.dll", ""),
            ("sl.common.dll", ""),
        ],
    }},
    Set {{
        name: "fsr",
        what: "AMD FidelityFX",
        size: "84 MB",
        source: Source::Files {{
            base: "https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/raw/7539ae8b6568ad29ed78a753404351daf3b5cca7/Kits/FidelityFX/signedbin",
        }},
        files: &[
            ("amd_fidelityfx_loader_dx12.dll", "{h(FFX)}"),
        ],
    }},
];
'''

WEB = {
    "https://github.com/NVIDIA/DLSS/raw/9981c6350dc58c0ce21f024fd65e31e851c31689/lib/Windows_x86_64/rel/nvngx_dlss.dll": DLSS,
    "https://github.com/NVIDIA/DLSS/raw/9981c6350dc58c0ce21f024fd65e31e851c31689/LICENSE.txt": b"nvidia dlss license",
    "https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip": SL,
    "https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/raw/7539ae8b6568ad29ed78a753404351daf3b5cca7/Kits/FidelityFX/signedbin/amd_fidelityfx_loader_dx12.dll": FFX,
}


def web(url):
    if url not in WEB:
        raise OSError("404")
    return WEB[url]


def deles(pasta, top=""):
    z = io.BytesIO()
    with zipfile.ZipFile(z, "w") as f:
        for n, d in {"Yotikz.exe": b"app", "bin/yotikz.exe": b"layer", "bin/D3D12/D3D12Core.dll": b"d3d", "bin/SDL3.dll": b"sdl",
                     "bin/shader-replace/a.dxil": b"s", "LICENSE": b"gpl"}.items():
            f.writestr(top + n, d)
    p = os.path.join(pasta, "deles.zip")
    open(p, "wb").write(z.getvalue())
    return p


class YotikzPacoteTests(unittest.TestCase):
    def test_sets(self):
        sets = yp.bibliotecas(LIBS)
        self.assertEqual([s["name"] for s in sets], ["dlss", "streamline", "fsr"])
        self.assertEqual(sets[1]["inside"], "bin/x64/")
        self.assertEqual([f for f, _ in sets[1]["files"]], ["sl.interposer.dll", "sl.common.dll"])

    def test_mfg_fica_de_fora(self):
        mfg = f'''    Set {{
        name: "mfg",
        what: "MFG Unlocker",
        size: "1 MB",
        source: Source::Archive {{
            url: "https://github.com/x/y/releases/download/v1/m.zip",
            sha256: "{h(b'm')}",
            inside: "",
        }},
        files: &[("MFGUnlocker.dll", "")],
    }},
];
'''
        libs = LIBS.rstrip()[:-2] + mfg
        self.assertEqual([s["name"] for s in yp.bibliotecas(libs)], ["dlss", "streamline", "fsr"])

    def test_monta(self):
        for top in ("", "yotikz-v2.7-windows-x64/"):
            with tempfile.TemporaryDirectory() as t:
                out = os.path.join(t, "pacote.zip")
                nomes = yp.montar(deles(t, top), LIBS, out, web)
                self.assertNotIn("Yotikz.exe", nomes, "sem o app deles")
                with zipfile.ZipFile(out) as z:
                    self.assertEqual(z.read("bin/yotikz.exe"), b"layer")
                    self.assertEqual(z.read("bin/dlss/nvngx_dlss.dll"), DLSS)
                    self.assertEqual(z.read("bin/streamline/sl.interposer.dll"), FG)
                    self.assertEqual(z.read("bin/fsr/amd_fidelityfx_loader_dx12.dll"), FFX)
                    self.assertIn("bin/dlss/LICENSE.txt", z.namelist())
                    self.assertIn("bin/streamline/license.txt", z.namelist())

    def test_recusa(self):
        with tempfile.TemporaryDirectory() as t:
            errado = dict(WEB)
            errado[next(k for k in WEB if k.endswith("nvngx_dlss.dll"))] = b"outra"
            with self.assertRaises(SystemExit):
                yp.montar(deles(t), LIBS, os.path.join(t, "p.zip"), errado.__getitem__)
            with self.assertRaises(SystemExit):
                yp.bibliotecas(LIBS.replace('name: "fsr"', 'name: "xess"'))
            with self.assertRaises(SystemExit):
                yp.bibliotecas(LIBS.replace(f'"{h(DLSS)}"', '""'))


if __name__ == "__main__":
    unittest.main()

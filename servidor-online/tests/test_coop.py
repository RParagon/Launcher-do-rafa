"""O co-op de ponta a ponta, num servidor de verdade nesta máquina:  python -m unittest discover -s tests"""

import base64
import http.client
import json
import os
import socket
import struct
import sys
import tempfile
import threading
import time
import unittest
from http.server import ThreadingHTTPServer

os.environ["DATA_DIR"] = tempfile.mkdtemp(prefix="coop-teste-")
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import coop  # noqa: E402
import online  # noqa: E402


class Cliente:
    """O que o launcher faz: WebSocket com máscara."""

    def __init__(self, porta, codigo, nome="Rafa", chave="", v=1, ola=True, id=""):
        self.s = socket.create_connection(("127.0.0.1", porta), 5)
        self.s.sendall((f"GET /coop/{codigo}/ws HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                        f"Sec-WebSocket-Key: {base64.b64encode(os.urandom(16)).decode()}\r\nSec-WebSocket-Version: 13\r\n\r\n").encode())
        self.buf = b""
        while b"\r\n\r\n" not in self.buf:
            self.buf += self.s.recv(4096)
        self.resposta, self.buf = self.buf.split(b"\r\n\r\n", 1)
        if ola:
            self.manda(1, json.dumps({"v": v, "nome": nome, "chave": chave, "id": id}).encode())

    def manda(self, tipo, dados):
        m = os.urandom(4)
        n = len(dados)
        cab = struct.pack("!BB", 0x80 | tipo, 0x80 | n) if n < 126 else struct.pack("!BBH", 0x80 | tipo, 0x80 | 126, n)
        self.s.sendall(cab + m + bytes(b ^ m[i % 4] for i, b in enumerate(dados)))

    def estado(self, dados, de=0, destinos=15):
        self.manda(2, bytes([destinos, de]) + dados)

    def le(self, espera=5):
        """(tipo, dados) do próximo quadro; None se fechou ou não veio nada."""
        self.s.settimeout(espera)
        try:
            while True:
                if len(self.buf) >= 2:
                    n, p = self.buf[1], 2
                    if n == 126 and len(self.buf) >= 4:
                        n, p = struct.unpack_from("!H", self.buf, 2)[0], 4
                    if self.buf[1] != 126 or len(self.buf) >= 4:
                        if len(self.buf) >= p + n:
                            q = self.buf[0] & 15, self.buf[p:p + n]
                            self.buf = self.buf[p + n:]
                            return q
                veio = self.s.recv(65536)
                if not veio:
                    return None
                self.buf += veio
        except OSError:
            return None

    def sala(self, quantos=None):
        """A próxima mensagem de texto (pulando até a sala ter `quantos`)."""
        while (q := self.le()) is not None:
            if q[0] == 1:
                m = json.loads(q[1])
                if quantos is None or len(m.get("jogadores", [])) == quantos:
                    return m
        return None

    def fecha(self):
        self.s.close()


class Coop(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.srv = ThreadingHTTPServer(("127.0.0.1", 0), online.Handler)
        cls.srv.daemon_threads = True
        cls.porta = cls.srv.server_address[1]
        threading.Thread(target=cls.srv.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.srv.shutdown()

    def setUp(self):
        coop._por_ip.clear()

    def pede(self, metodo, caminho, corpo=None, **cab):
        c = http.client.HTTPConnection("127.0.0.1", self.porta, timeout=5)
        c.request(metodo, caminho, corpo, cab)
        r = c.getresponse()
        try:
            return r.status, r.read().decode()
        finally:
            c.close()

    def cria(self):
        st, txt = self.pede("POST", "/coop", "{}")
        self.assertEqual(st, 200, txt)
        return json.loads(txt)

    def test_dois_amigos_trocam_estados(self):
        s = self.cria()
        self.assertRegex(s["codigo"], coop.CODIGO_RE)
        self.assertTrue(s["link"].endswith("/coop/" + s["codigo"]))
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"])
        self.assertIn(b"101", a.resposta)
        self.assertEqual(a.sala()["voce"], 0)
        b = Cliente(self.porta, s["codigo"], "Zé ~r~<b>")
        m = b.sala(2)
        self.assertEqual((m["voce"], m["anfitriao"]), (1, 0))
        self.assertEqual([j["nome"] for j in m["jogadores"]], ["Rafa", "Zé rb"])
        a.sala(2)
        for n in range(20):
            estado = bytes([n]) * coop.TAMANHO
            a.estado(estado)
            self.assertEqual(b.le(), (2, b"\0" + estado))
            b.estado(estado, 1)
            self.assertEqual(a.le(), (2, b"\1" + estado))
        a.fecha()  # o dono saiu: o outro vira o anfitrião
        self.assertEqual(b.sala(1)["anfitriao"], 1)
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"])  # e voltou
        self.assertEqual(b.sala(2)["anfitriao"], 0)
        a.fecha(), b.fecha()

    def test_sala_cheia_codigo_errado_e_versao(self):
        s = self.cria()
        gente = [Cliente(self.porta, s["codigo"], "Ana") for _ in range(4)]
        nomes = [j["nome"] for j in gente[3].sala(4)["jogadores"]]
        self.assertEqual(nomes, ["Ana", "Ana 2", "Ana 3", "Ana 4"])
        self.assertEqual(Cliente(self.porta, s["codigo"]).sala()["erro"], "cheia")
        self.assertEqual(Cliente(self.porta, "ZZZZZZ").sala()["erro"], "nao_existe")
        self.assertEqual(Cliente(self.porta, s["codigo"], v=99).sala()["erro"], "versao")
        for g in gente:
            g.fecha()

    def test_quem_volta_tira_a_conexao_velha(self):
        s = self.cria()
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"])
        velha = Cliente(self.porta, s["codigo"], "Ana", id="a" * 32)
        a.sala(2)
        nova = Cliente(self.porta, s["codigo"], "Ana", id="a" * 32)  # a velha não fechou: a internet dela caiu
        m = nova.sala()
        self.assertEqual([(j["lugar"], j["nome"]) for j in m["jogadores"]], [(0, "Rafa"), (1, "Ana")])
        velha.fecha()
        a.estado(b"x" * coop.TAMANHO)  # e o fim da velha não leva a nova junto
        while (q := nova.le()) is not None and q[0] != 2:
            pass
        self.assertEqual(q, (2, b"\0" + b"x" * coop.TAMANHO))
        outra = Cliente(self.porta, s["codigo"], "Ana", id="b" * 32)  # outra pessoa com o mesmo nome é outra pessoa
        self.assertEqual(len(outra.sala()["jogadores"]), 3)
        a.fecha(), nova.fecha(), outra.fecha()

    def test_o_servidor_apresenta_o_anfitriao_e_cada_amigo(self):
        s = self.cria()
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"], id="a" * 32)
        b, c = Cliente(self.porta, s["codigo"], "Bia", id="b" * 32), Cliente(self.porta, s["codigo"], "Caio", id="c" * 32)
        a.sala(3), b.sala(3), c.sala(3)
        b.manda(1, json.dumps({"tipo": "enderecos", "lista": ["8.8.4.4:5000", "8.8.4.4:5000", "127.0.0.1:5000", "x", 3, "224.0.0.1:5000",
                                                             "1.1.1.1:80", "[2001:DB8::1]:6000", "[fe80::1]:6000", "999.1.1.1:5000"]}).encode())
        ma, mb, mc = a.sala(3), b.sala(3), c.sala(3)
        de = lambda m, lugar: m["jogadores"][lugar]
        self.assertEqual(de(ma, 1)["enderecos"], ["8.8.4.4:5000", "[2001:db8::1]:6000"])
        self.assertEqual(de(ma, 1)["par"], de(mb, 0)["par"])
        self.assertEqual(de(ma, 2)["par"], de(mc, 0)["par"])
        self.assertNotEqual(de(ma, 1)["par"], de(ma, 2)["par"])
        self.assertRegex(de(ma, 1)["par"], "^[0-9a-f]{64}$")
        for m, outro in ((mb, 2), (mc, 1), (ma, 0), (mb, 1)):  # amigo com amigo, e cada um consigo: nada
            self.assertEqual(set(de(m, outro)), {"lugar", "nome"})
        a.fecha()  # o anfitrião saiu: a Bia é a nova, com outra chave
        mb, mc = b.sala(2), c.sala(2)
        self.assertEqual(mb["anfitriao"], 1)
        self.assertEqual(mb["jogadores"][1]["par"], mc["jogadores"][0]["par"])
        self.assertNotEqual(mb["jogadores"][1]["par"], de(ma, 2)["par"])
        self.assertEqual(mc["jogadores"][0]["enderecos"], ["8.8.4.4:5000", "[2001:db8::1]:6000"])
        b.fecha(), c.fecha()

    def test_repasse_so_para_quem_precisa(self):
        s = self.cria()
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"])
        b, c = Cliente(self.porta, s["codigo"], "Bia"), Cliente(self.porta, s["codigo"], "Caio")
        a.sala(3), b.sala(3), c.sala(3)
        x = b"x" * coop.TAMANHO
        b.estado(x, 1, 1)  # só para o anfitrião
        self.assertEqual(a.le(), (2, b"\1" + x))
        a.estado(x, 1, 4)  # o anfitrião passa o da Bia para o Caio
        self.assertEqual(c.le(), (2, b"\1" + x))
        b.estado(x, 0)     # a Bia não fala pelo Rafa, nem pelo Caio
        b.estado(x, 2)
        self.assertIsNone(c.le(0.4))
        self.assertIsNone(a.le(0.1))
        a.fecha(), b.fecha(), c.fecha()

    def test_repasse_cheio_avisa_e_libera(self):
        s = self.cria()
        a, b = Cliente(self.porta, s["codigo"], "Rafa", s["chave"]), Cliente(self.porta, s["codigo"], "Bia")
        a.sala(2), b.sala(2)
        x = b"x" * coop.TAMANHO
        antes, coop.MAX_REPASSE = coop.MAX_REPASSE, 1
        try:
            with coop._lock:
                coop._repasse.clear()
            a.estado(x)
            self.assertEqual(b.le(), (2, b"\0" + x))
            b.estado(x, 1)
            self.assertEqual(b.sala(), {"tipo": "sem_repasse"})
            a.fecha()
            b.sala(1)
            fim = time.monotonic() + 3
            while coop._repasse and time.monotonic() < fim:
                time.sleep(0.02)
            self.assertFalse(coop._repasse)
        finally:
            coop.MAX_REPASSE = antes
        b.fecha()

    def test_uma_sala_nao_ouve_a_outra(self):
        s1, s2 = self.cria(), self.cria()
        a, b = Cliente(self.porta, s1["codigo"]), Cliente(self.porta, s2["codigo"])
        a.sala(), b.sala()
        a.estado(b"x" * coop.TAMANHO)
        self.assertIsNone(b.le(0.5))
        a.fecha(), b.fecha()

    def test_lixo_derruba_so_quem_mandou(self):
        s = self.cria()
        bom, outro = Cliente(self.porta, s["codigo"]), Cliente(self.porta, s["codigo"])
        bom.sala(2), outro.sala(2)
        outro.manda(2, b"curto")  # tamanho errado: ignorado
        self.assertIsNone(bom.le(0.5))
        for lixo in (b"\x82\x05abcde", b"\x82\xff" + b"\xff" * 12, b"\x02\x80aaaa", b"\xf2\x80aaaa"):
            ruim = Cliente(self.porta, s["codigo"])
            ruim.sala(3)
            ruim.s.sendall(lixo)
            while ruim.le(3):
                pass
            self.assertEqual(ruim.buf, b"")
            bom.sala(3), bom.sala(2)
        ruim = Cliente(self.porta, s["codigo"], ola=False)
        ruim.manda(1, b"[" * 900)
        self.assertIsNone(ruim.le(3))
        outro.estado(b"k" * coop.TAMANHO, 1)
        self.assertEqual(bom.le()[0], 2)
        bom.fecha(), outro.fecha()

    def test_quem_nao_le_nao_segura_os_outros(self):
        s = self.cria()
        a, parado, c = (Cliente(self.porta, s["codigo"]) for _ in range(3))
        a.sala(3), c.sala(3)
        coop.MAX_POR_SEGUNDO, antes = 10 ** 9, coop.MAX_POR_SEGUNDO
        try:
            t = time.monotonic()
            for _ in range(4000):  # 1,3 MB: enche o socket de quem não lê
                a.estado(b"z" * coop.TAMANHO)
                self.assertEqual(c.le()[0], 2)
            print(f"\n4000 estados para 2 pessoas em {time.monotonic() - t:.2f} s")
        finally:
            coop.MAX_POR_SEGUNDO = antes
        a.fecha(), parado.fecha(), c.fecha()

    def test_teto_por_segundo(self):
        s = self.cria()
        a, b = Cliente(self.porta, s["codigo"]), Cliente(self.porta, s["codigo"])
        a.sala(2), b.sala(2)
        for _ in range(200):
            b.estado(b"z" * coop.TAMANHO, 1)
        n = 0
        while a.le(0.7):
            n += 1
        self.assertLessEqual(n, 2 * coop.MAX_POR_SEGUNDO)
        a.fecha(), b.fecha()

    def test_pagina_e_info(self):
        s = self.cria()
        st, p = self.pede("GET", "/coop/" + s["codigo"].lower(), **{"Accept-Language": "pt-BR,pt;q=0.9"})
        self.assertEqual(st, 200)
        self.assertIn(f'href="launcherdorafa://coop/{s["codigo"]}"', p)
        self.assertIn("Te chamaram", p)
        self.assertNotIn(s["chave"], p)
        self.assertIn("You're invited".replace("'", "&#x27;"), self.pede("GET", "/coop/" + s["codigo"], **{"Accept-Language": "de"})[1])
        st, p = self.pede("GET", "/coop/%3Cscript%3E")
        self.assertEqual(st, 404)
        self.assertNotIn("<script", p.lower())
        self.assertEqual(json.loads(self.pede("GET", f"/coop/{s['codigo']}/info")[1]), {"existe": True, "jogadores": 0, "max": 4})
        self.assertEqual(self.pede("GET", "/coop/AAAAAA/info")[0], 404)
        self.assertEqual(self.pede("GET", f"/coop/{s['codigo']}/ws")[0], 400)

    def test_limites_por_ip(self):
        for _ in range(coop.SALAS_POR_HORA):
            s = self.cria()
        self.assertEqual(self.pede("POST", "/coop", "{}")[0], 429)
        for _ in range(coop.ERROS_POR_HORA):
            self.pede("GET", "/coop/AAAAAA/info")
        self.assertEqual(self.pede("GET", f"/coop/{s['codigo']}/info")[0], 404)  # chutou demais: nem a certa

    def test_a_sala_sobrevive_a_um_deploy(self):
        s = self.cria()
        with coop._lock:
            coop._salas.clear()
            coop._carregado[0] = False
        a = Cliente(self.porta, s["codigo"], "Rafa", s["chave"])
        self.assertEqual(a.sala()["anfitriao"], 0)
        with open(coop.ARQUIVO, encoding="utf-8") as f:
            self.assertNotIn(s["chave"], f.read())  # só o hash da chave vai para o disco
        a.fecha()


if __name__ == "__main__":
    unittest.main()

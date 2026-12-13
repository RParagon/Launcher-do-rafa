"""O assistente de IA (ia.py), com um provedor de mentira:  python -m unittest discover -s tests"""

import http.client
import json
import os
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

os.environ.setdefault("DATA_DIR", tempfile.mkdtemp(prefix="ia-teste-"))
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import ia  # noqa: E402
import online  # noqa: E402

PC = "abcd1234-ef56"
MSGS = [{"role": "system", "content": "Você é o suporte."}, {"role": "user", "content": "O jogo não abre"}]
TOOLS = [{"type": "function", "function": {"name": "ler_log", "description": "lê o log", "parameters": {"type": "object", "properties": {}}}}]


def resposta(texto="Tente atualizar o driver.", modelo="m", **mais):
    msg = {"role": "assistant", "content": texto, "refusal": None, "reasoning": "pensando...", **mais}
    return 200, json.dumps({"id": "gen-1", "provider": "X", "model": modelo, "object": "chat.completion",
                            "usage": {"prompt_tokens": 10}, "choices": [{"index": 0, "logprobs": None, "finish_reason": "stop",
                                                                         "native_finish_reason": "STOP", "message": msg}]})


class Falso:
    """O provedor de mentira: cada modelo devolve o que estiver em `por_modelo` (uma lista, consumida em ordem)."""

    def __init__(self, por_modelo):
        self.por_modelo = {k: list(v) for k, v in por_modelo.items()}
        self.pedidos = []

    def __call__(self, url, cab, corpo, tempo):
        d = json.loads(corpo)
        self.pedidos.append((url, cab, d, tempo))
        fila = self.por_modelo.get(d["model"]) or [(500, "{}")]
        r = fila.pop(0) if len(fila) > 1 else fila[0]
        if isinstance(r, BaseException):
            raise r
        return r


class Base(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="ia-teste-")
        self.env = patch.dict(os.environ, {"DATA_DIR": self.dir, "OPENROUTER_API_KEY": "sk-teste", "IA_MODELOS": "a,b,c",
                                           "IA_LIMITE_HORA": "20", "IA_LIMITE_DIA": "60", "IA_LIMITE_GLOBAL_DIA": "900",
                                           "IA_DESLIGADO": "", "IA_LANCADO": "1", "IA_BASE_URL": "", "IA_LIMITE_IP_HORA": "", "IA_LIMITE_IP_DIA": "",
                                           "GROQ_API_KEY": "", "CEREBRAS_API_KEY": "", "GEMINI_API_KEY": "", "MISTRAL_API_KEY": "", "IA_PROVEDORES": ""})
        self.env.start()
        ia._reinicia()

    def tearDown(self):
        self.env.stop()
        ia._reinicia()

    def chat(self, falso, ip="1.2.3.4", **corpo):
        data = {"pc": PC, "launcher": "4.0.3", "idioma": "pt", "messages": MSGS, "tools": TOOLS, **corpo}
        with patch.object(ia, "http_post", falso):
            return ia.chat(data, ip)


class Validacao(Base):
    def test_pc_faltando_ou_errado(self):
        f = Falso({"a": [resposta()]})
        for pc in (None, "", "curto", "x" * 65, "tem espaço!", 12345678):
            st, obj = self.chat(f, pc=pc)
            self.assertEqual((st, obj["codigo"]), (400, "pedido_invalido"), pc)
            self.assertTrue(obj["erro"])
        self.assertEqual(f.pedidos, [])  # nada chegou ao provedor
        self.assertEqual(ia.painel()["hoje"]["pedidos"], 0)

    def test_mensagens_quebradas(self):
        f = Falso({"a": [resposta()]})
        for msgs in ([], "oi", [{"role": "hacker", "content": "x"}], [{"role": "user", "content": {"a": 1}}],
                     [{"role": "user"}], [{"role": "tool", "content": "x"}],
                     [{"role": "assistant", "content": None, "tool_calls": [{"id": "1", "function": "x"}]}]):
            st, obj = self.chat(f, messages=msgs)
            self.assertEqual((st, obj["codigo"]), (400, "pedido_invalido"), msgs)
        st, obj = self.chat(f, tools=[{"type": "function"}])
        self.assertEqual(st, 400)
        st, obj = ia.chat(None, "1.2.3.4")
        self.assertEqual((st, obj["codigo"]), (400, "pedido_invalido"))

    def test_tamanhos(self):
        f = Falso({"a": [resposta()]})
        st, obj = self.chat(f, messages=[{"role": "user", "content": "oi"}] * 41)
        self.assertEqual((st, obj["codigo"]), (413, "grande_demais"))
        st, obj = self.chat(f, messages=[{"role": "user", "content": "x" * (24 * 1024 + 1)}])
        self.assertEqual((st, obj["codigo"]), (413, "grande_demais"))
        st, obj = self.chat(f, tools=TOOLS * 25)
        self.assertEqual((st, obj["codigo"]), (413, "grande_demais"))
        self.assertEqual(f.pedidos, [])
        # no limite passa; a mensagem de sistema do launcher é cortada em 16 KB (não recusada)
        st, obj = self.chat(f, messages=[{"role": "system", "content": "s" * 40000}] + [{"role": "user", "content": "x" * (24 * 1024)}] * 39,
                            tools=TOOLS * 24)
        self.assertEqual(st, 200, obj)
        enviadas = f.pedidos[0][2]["messages"]
        self.assertEqual(len(enviadas), 41)
        self.assertIn("Launcher do Rafa", enviadas[0]["content"])  # a instrução do servidor vem primeiro
        self.assertEqual(enviadas[1]["content"], "s" * 16384)

    def test_o_que_vai_para_o_provedor(self):
        f = Falso({"a": [resposta()]})
        msgs = MSGS + [{"role": "assistant", "content": None, "extra": 1,
                        "tool_calls": [{"id": "c1", "type": "function", "function": {"name": "ler_log", "arguments": "{}"}}]},
                       {"role": "tool", "tool_call_id": "c1", "name": "ler_log", "content": "log"}]
        st, _ = self.chat(f, messages=msgs)
        self.assertEqual(st, 200)
        url, cab, corpo, tempo = f.pedidos[0]
        self.assertEqual(url, "https://openrouter.ai/api/v1/chat/completions")
        self.assertEqual(cab["Authorization"], "Bearer sk-teste")
        self.assertEqual(cab["HTTP-Referer"], "https://launcherdorafa.netlify.app")
        self.assertEqual(cab["X-Title"], "Launcher do Rafa")
        self.assertEqual((corpo["max_tokens"], corpo["temperature"]), (1200, 0.3))
        self.assertEqual(corpo["tools"], TOOLS)
        self.assertLessEqual(tempo, 60)
        self.assertEqual([m["role"] for m in corpo["messages"]], ["system", "system", "user", "assistant", "tool"])
        self.assertNotIn("extra", corpo["messages"][3])
        self.assertEqual(corpo["messages"][4]["tool_call_id"], "c1")


class Modelos(Base):
    def test_ordem_e_queda_para_o_proximo(self):
        f = Falso({"a": [(429, '{"error":{"message":"rate limited"}}')], "b": [(503, "")],
                   "c": [resposta(modelo="c-real")]})
        st, obj = self.chat(f)
        self.assertEqual(st, 200, obj)
        self.assertEqual([p[2]["model"] for p in f.pedidos], ["a", "b", "c"])
        self.assertEqual(obj["model"], "c-real")
        self.assertEqual(ia.painel()["hoje"]["por_modelo"], {"c-real": 1})

    def test_tempo_esgotado_e_vazio_tambem_passam_adiante(self):
        f = Falso({"a": [TimeoutError("lento")], "b": [(200, json.dumps({"choices": []}))], "c": [resposta(modelo="c")]})
        st, obj = self.chat(f)
        self.assertEqual(st, 200)
        self.assertEqual([p[2]["model"] for p in f.pedidos], ["a", "b", "c"])
        f = Falso({"a": [resposta(texto="  ")], "b": [(200, "não é json")], "c": [resposta(modelo="c")]})
        self.assertEqual(self.chat(f)[0], 200)
        self.assertEqual(len(f.pedidos), 3)

    def test_todos_falham(self):
        f = Falso({"a": [(500, "")], "b": [(429, "")], "c": [OSError("caiu")]})
        st, obj = self.chat(f)
        self.assertEqual((st, obj["codigo"]), (502, "provedor"))
        self.assertTrue(obj["erro"])
        h = ia.painel()["hoje"]
        self.assertEqual((h["pedidos"], h["erros"], h["ok"]), (1, 1, 0))  # chegou ao provedor: conta no limite

    def test_chave_errada_para_logo(self):
        f = Falso({"a": [(401, "")], "b": [resposta()]})
        self.assertEqual(self.chat(f)[0], 502)
        self.assertEqual(len(f.pedidos), 1)

    def test_modelo_sem_ferramentas_tenta_de_novo_sem_elas(self):
        f = Falso({"a": [(400, '{"error":{"message":"tools is not supported"}}'), resposta(modelo="a")]})
        st, obj = self.chat(f)
        self.assertEqual(st, 200, obj)
        self.assertEqual([("tools" in p[2], p[2]["model"]) for p in f.pedidos], [(True, "a"), (False, "a")])
        self.assertEqual(ia.painel()["hoje"]["sem_ferramentas"], 1)
        # só uma vez: se sem ferramentas também falha, vai para o próximo modelo
        f = Falso({"a": [(400, "function calling not supported"), (400, "function calling not supported")], "b": [resposta(modelo="b")]})
        st, obj = self.chat(f)
        self.assertEqual([("tools" in p[2], p[2]["model"]) for p in f.pedidos], [(True, "a"), (False, "a"), (True, "b")])
        # um 400 que não fala de ferramentas não repete o mesmo modelo
        f = Falso({"a": [(400, "bad request")], "b": [resposta(modelo="b")]})
        self.chat(f)
        self.assertEqual([p[2]["model"] for p in f.pedidos], ["a", "b"])

    def test_resposta_recortada(self):
        chamada = [{"id": "call_1", "type": "function", "index": 0, "function": {"name": "ler_log", "arguments": '{"n":1}'}}]
        f = Falso({"a": [resposta(texto=None, tool_calls=chamada)]})
        st, obj = self.chat(f)
        self.assertEqual(st, 200, obj)
        self.assertEqual(set(obj), {"choices", "model", "restante_hora", "restante_dia"})
        self.assertEqual(obj["choices"], [{"message": {"role": "assistant", "content": None, "tool_calls": [
            {"id": "call_1", "type": "function", "function": {"name": "ler_log", "arguments": '{"n":1}'}}]},
            "finish_reason": "tool_calls"}])
        self.assertEqual((obj["restante_hora"], obj["restante_dia"]), (19, 59))
        f = Falso({"a": [resposta()]})
        st, obj = self.chat(f)
        self.assertEqual(obj["choices"], [{"message": {"role": "assistant", "content": "Tente atualizar o driver."}, "finish_reason": "stop"}])
        self.assertEqual(obj["model"], "m")


class Limites(Base):
    def test_por_pc_por_hora_e_persistencia(self):
        os.environ["IA_LIMITE_HORA"] = "3"
        f = Falso({"a": [resposta()]})
        restos = [self.chat(f)[1]["restante_hora"] for _ in range(3)]
        self.assertEqual(restos, [2, 1, 0])
        st, obj = self.chat(f)
        self.assertEqual((st, obj["codigo"]), (429, "limite"))
        self.assertTrue(0 < obj["tentar_em"] <= 3601)
        self.assertEqual(len(f.pedidos), 3)  # o barrado não chegou ao provedor
        ia._reinicia()  # um deploy: as contas voltam do arquivo
        self.assertEqual(self.chat(f)[0], 429)
        self.assertEqual(self.chat(f, pc="outro-pc-123")[0], 200)  # outro PC tem a conta dele
        with open(os.path.join(self.dir, "ia-contas.json"), encoding="utf-8") as fh:
            gravado = fh.read()
        self.assertNotIn(PC, gravado)  # PC e IP só em hash
        self.assertNotIn("1.2.3.4", gravado)
        self.assertNotIn("driver", gravado)  # e nada da conversa
        h = ia.painel()["hoje"]
        self.assertEqual((h["pedidos"], h["ok"], h["limitados"], h["pcs"]), (4, 4, 2, 2))

    def test_por_dia_por_ip_e_global(self):
        os.environ.update({"IA_LIMITE_DIA": "2", "IA_LIMITE_HORA": "10"})
        f = Falso({"a": [resposta()]})
        self.assertEqual([self.chat(f)[1]["restante_dia"] for _ in range(2)], [1, 0])
        st, obj = self.chat(f)
        self.assertEqual(st, 429)
        self.assertTrue(obj["tentar_em"] <= 86401)
        # o mesmo IP com códigos de PC inventados: o teto do IP (3x o do PC) segura
        oks = [self.chat(f, pc=f"pc-inventado-{i}")[0] for i in range(10)]
        self.assertEqual(oks.count(200), 4)
        # o teto do dia para todo mundo
        os.environ["IA_LIMITE_GLOBAL_DIA"] = "7"
        self.assertEqual(self.chat(f, pc="mais-um-pc", ip="9.9.9.9")[0], 200)
        st, obj = self.chat(f, pc="mais-outro", ip="8.8.8.8")
        self.assertEqual((st, obj["codigo"]), (429, "limite"))
        self.assertIn("todo mundo", obj["erro"])

    def test_invalido_nao_conta(self):
        os.environ["IA_LIMITE_HORA"] = "1"
        f = Falso({"a": [resposta()]})
        for _ in range(3):
            self.chat(f, messages=[])
        self.assertEqual(self.chat(f)[0], 200)


class Desligado(Base):
    def test_sem_chave(self):
        os.environ["OPENROUTER_API_KEY"] = ""
        self.assertEqual(ia.status(), {"ativo": False, "lancado": True, "modelos": ["a", "b", "c"], "limite_hora": 20,
                                       "limite_dia": 60})
        st, obj = self.chat(Falso({}))
        self.assertEqual((st, obj["codigo"]), (503, "desligado"))

    def test_chave_de_desligar(self):
        self.assertTrue(ia.status()["ativo"])
        os.environ["IA_DESLIGADO"] = "1"
        self.assertFalse(ia.status()["ativo"])
        f = Falso({"a": [resposta()]})
        self.assertEqual(self.chat(f)[1]["codigo"], "desligado")
        self.assertEqual(f.pedidos, [])

    def test_em_breve_antes_do_lancamento(self):
        for valor in ("", "0", "sim", "true"):
            os.environ["IA_LANCADO"] = valor
            self.assertFalse(ia.status()["lancado"], valor)
            self.assertTrue(ia.status()["ativo"])  # a chave está lá: "ativo" não muda
            f = Falso({"a": [resposta()]})
            st, obj = self.chat(f)
            self.assertEqual((st, obj["codigo"], obj["erro"]), (503, "em_breve", "O assistente de IA chega em breve."))
            self.assertEqual(f.pedidos, [])
        self.assertEqual(ia.painel()["hoje"]["pedidos"], 0)
        self.assertFalse(ia.painel()["lancado"])
        os.environ.pop("IA_LANCADO")  # sem a variável: não lançado
        self.assertFalse(ia.config()["lancado"])
        os.environ["IA_LANCADO"] = "1"
        self.assertTrue(ia.status()["lancado"])
        self.assertEqual(self.chat(Falso({"a": [resposta()]}))[0], 200)

    def test_em_breve_vem_antes_de_desligado(self):
        os.environ["IA_LANCADO"] = ""
        os.environ["OPENROUTER_API_KEY"] = ""
        self.assertEqual(self.chat(Falso({}))[1]["codigo"], "em_breve")

    def test_modelos_padrao(self):
        os.environ["IA_MODELOS"] = ""
        self.assertEqual(ia.status()["modelos"], ia.MODELOS_PADRAO)
        self.assertEqual(ia.MODELOS_PADRAO[-1], "openrouter/free")


class VariosProvedores(Base):
    """Groq, Gemini e OpenRouter juntos: um no limite fica de lado um tempo e os pedidos seguem pelos outros."""

    def setUp(self):
        super().setUp()
        os.environ.update({"GROQ_API_KEY": "gsk-teste", "GEMINI_API_KEY": "g-teste", "IA_MODELOS_GROQ": "g1,g2", "IA_MODELOS_GEMINI": "m1"})

    def test_ordem_e_config(self):
        c = ia.config()
        self.assertEqual([p["id"] for p in c["provedores"]], ["groq", "gemini", "openrouter"])
        self.assertEqual(c["modelos"][:3], ["g1", "g2", "m1"])
        os.environ["IA_PROVEDORES"] = "openrouter,groq"
        self.assertEqual([p["id"] for p in ia.config()["provedores"]], ["openrouter", "groq"])

    def test_limite_pula_o_provedor_e_pausa(self):
        f = Falso({"g1": [(429, '{"error":"rate"}')], "m1": [resposta(modelo="m1")]})
        st, obj = self.chat(f)
        self.assertEqual((st, obj["model"]), (200, "m1"))
        self.assertEqual([d["model"] for _, _, d, _ in f.pedidos], ["g1", "m1"])  # o g2 nem foi tentado (limite da conta)
        self.assertTrue(f.pedidos[0][0].startswith("https://api.groq.com/openai/v1/"))
        self.assertEqual(f.pedidos[0][1]["Authorization"], "Bearer gsk-teste")
        # o próximo pedido já começa pelo Gemini (o Groq está de pausa)
        f2 = Falso({"m1": [resposta(modelo="m1")], "g1": [resposta(modelo="g1")]})
        self.assertEqual(self.chat(f2)[1]["model"], "m1")
        self.assertEqual(f2.pedidos[0][2]["model"], "m1")
        p = {x["id"]: x for x in ia.painel()["provedores"]}
        self.assertTrue(p["groq"]["pausa"] > 0)
        self.assertEqual(ia.painel()["hoje"]["por_provedor"]["groq"]["limite"], 1)

    def test_todos_de_pausa_ainda_tenta(self):
        for pid in ("groq", "gemini", "openrouter"):
            ia._pausa_provedor(pid, 60)
        f = Falso({"g1": [resposta(modelo="g1")]})
        self.assertEqual(self.chat(f)[0], 200)

    def test_chave_errada_de_um_passa_para_o_outro(self):
        f = Falso({"g1": [(401, "")], "m1": [resposta(modelo="m1")]})
        self.assertEqual(self.chat(f)[1]["model"], "m1")
        self.assertEqual([d["model"] for _, _, d, _ in f.pedidos], ["g1", "m1"])

class Http(Base):
    """Pelo servidor de verdade (online.Handler): os 413, o JSON quebrado, o chunked do .NET e o painel."""

    @classmethod
    def setUpClass(cls):
        cls.srv = online.Server(("127.0.0.1", 0), online.Handler)
        cls.porta = cls.srv.server_address[1]
        threading.Thread(target=cls.srv.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.srv.shutdown()
        cls.srv.server_close()

    def pede(self, metodo, caminho, corpo=None, cab=None):
        c = http.client.HTTPConnection("127.0.0.1", self.porta, timeout=10)
        try:
            c.request(metodo, caminho, corpo, cab or {}, encode_chunked="Transfer-Encoding" in (cab or {}))
            r = c.getresponse()
            return r.status, json.loads(r.read() or b"null")
        finally:
            c.close()

    def test_rotas(self):
        st, obj = self.pede("GET", "/api/ia/status")
        self.assertEqual((st, obj["ativo"]), (200, True))
        corpo = json.dumps({"pc": PC, "messages": MSGS}).encode()
        with patch.object(ia, "http_post", Falso({"a": [resposta()]})):
            st, obj = self.pede("POST", "/api/ia/chat", corpo, {"Content-Type": "application/json"})
            self.assertEqual(st, 200, obj)
            # sem Content-Length, em pedaços (o PostAsJsonAsync do .NET)
            st, obj = self.pede("POST", "/api/ia/chat", iter([corpo[:10], corpo[10:]]), {"Transfer-Encoding": "chunked"})
            self.assertEqual(st, 200, obj)
        st, obj = self.pede("POST", "/api/ia/chat", b"{quebrado", {"Content-Type": "application/json"})
        self.assertEqual((st, obj["codigo"]), (400, "pedido_invalido"))
        st, obj = self.pede("POST", "/api/ia/chat", b"[1,2]")
        self.assertEqual((st, obj["codigo"]), (400, "pedido_invalido"))
        grande = json.dumps({"pc": PC, "messages": [{"role": "user", "content": "x" * 20000}] * 6}).encode()
        st, obj = self.pede("POST", "/api/ia/chat", grande)
        self.assertEqual((st, obj["codigo"]), (413, "grande_demais"))
        st, obj = self.pede("POST", "/api/ia/chat", iter([grande[:50000], grande[50000:]]), {"Transfer-Encoding": "chunked"})
        self.assertEqual((st, obj["codigo"]), (413, "grande_demais"))
        os.environ["IA_DESLIGADO"] = "1"
        st, obj = self.pede("POST", "/api/ia/chat", corpo)
        self.assertEqual((st, obj["codigo"]), (503, "desligado"))
        self.assertFalse(self.pede("GET", "/api/ia/status")[1]["ativo"])

    def test_em_breve(self):
        os.environ["IA_LANCADO"] = ""
        st, obj = self.pede("GET", "/api/ia/status")
        self.assertEqual((st, obj["ativo"], obj["lancado"]), (200, True, False))
        corpo = json.dumps({"pc": PC, "messages": MSGS}).encode()
        f = Falso({"a": [resposta()]})
        with patch.object(ia, "http_post", f):
            st, obj = self.pede("POST", "/api/ia/chat", corpo, {"Content-Type": "application/json"})
            self.assertEqual((st, obj["codigo"]), (503, "em_breve"))
            os.environ["IA_LANCADO"] = "1"
            self.assertTrue(self.pede("GET", "/api/ia/status")[1]["lancado"])
            st, obj = self.pede("POST", "/api/ia/chat", corpo, {"Content-Type": "application/json"})
            self.assertEqual(st, 200, obj)
        self.assertEqual(len(f.pedidos), 1)

    def test_painel_pede_senha(self):
        with patch.object(online.relatorios, "ADMIN_KEY", "senha-de-teste-bem-comprida"):
            self.assertEqual(self.pede("GET", "/api/ia")[0], 403)
            st, obj = self.pede("GET", "/api/ia", cab={"X-Painel-Key": "senha-de-teste-bem-comprida"})
            self.assertEqual(st, 200)
            self.assertEqual(set(obj["hoje"]) >= {"pedidos", "ok", "erros", "limitados", "por_modelo"}, True)


if __name__ == "__main__":
    unittest.main()

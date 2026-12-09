"""O co-op do LDR Menu: as salas, o repasse entre os jogadores e a página do convite.

Cada jogador fala só com este servidor (ninguém vê o IP de ninguém). O launcher abre um WebSocket e manda o estado do
jogador dele (posição, carro, roupa: um pacote binário de tamanho fixo); o servidor põe na frente o número do lugar de
quem mandou e repassa aos outros da sala, sem guardar nada.

    POST /coop            → {"codigo": "K7M2QX", "chave": "<32 hex>", "link": "https://.../coop/K7M2QX"}
    GET  /coop/<codigo>   a página do convite (o passo a passo e o botão que abre o launcher)
    GET  /coop/<codigo>/info → {"existe": true, "jogadores": 1, "max": 4}
    GET  /coop/<codigo>/ws   WebSocket. A primeira mensagem é um texto: {"v": 1, "nome": "...", "chave": "...", "id": "<32 hex>"}
         texto do servidor:  {"tipo": "sala", "voce": 0, "anfitriao": 0, "jogadores": [{"lugar": 0, "nome": "..."}]}
                             {"tipo": "erro", "erro": "cheia|nao_existe|versao|lotado"} e fecha
         binário do launcher: o estado (TAMANHO bytes) · binário do servidor: 1 byte com o lugar + o estado

Os códigos das salas ficam num arquivo em DATA_DIR: um deploy no meio do jogo derruba as conexões, os launchers
reconectam e a sala ainda existe. Nada de nome, IP ou posição vai para o disco.
"""

import base64
import hashlib
import html
import json
import os
import re
import secrets
import select
import struct
import threading
import time

VERSAO = 1
TAMANHO = 536           # o pacote de estado (mods/zrox/lrafa-menu/src/coop_proto.rs e LauncherDoRafa/Coop.cs)
MAX_JOGADORES = 4
LETRAS = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"  # sem I, L, O, 0 e 1: o código também é ditado por voz
CODIGO_RE = re.compile(f"^[{LETRAS}]{{6}}$")
CHAVE_RE = re.compile(r"^[0-9a-f]{32}$")
MAX_SALAS = 5000                                             # códigos guardados (uma sala vazia custa umas dezenas de bytes)
MAX_CONEXOES = int(os.environ.get("COOP_MAX_JOGADORES", "80"))  # cada uma é uma thread; suba olhando a CPU da VPS
VALE_VAZIA = 24 * 3600  # sala sem ninguém por um dia: o código morre
SALAS_POR_HORA = 20     # por IP
ERROS_POR_HORA = 60     # códigos errados por IP: ninguém acha sala no chute
MAX_POR_SEGUNDO = 30    # estados por jogador (o launcher manda até 15)
PARADO = 60             # s sem nada do launcher (ele manda um sinal a cada 10)
AVISO = 10              # de quanto em quanto tempo o servidor manda a sala de novo (o launcher vê que a conexão vive)
MAX_PENDENTE = 64 * 1024
ARQUIVO = os.path.join(os.environ.get("DATA_DIR", os.path.dirname(os.path.abspath(__file__))), "coop-salas.json")

_lock = threading.Lock()
_salas = {}             # código -> Sala
_conexoes = [0]
_por_ip = {}            # (o quê, ip) -> [hora, quantos]
_carregado = [False]


class Sala:
    __slots__ = ("codigo", "chave", "usada", "lugares")

    def __init__(self, codigo, chave, usada):
        self.codigo, self.chave, self.usada = codigo, chave, usada
        self.lugares = [None] * MAX_JOGADORES

    def gente(self):
        return [j for j in self.lugares if j]

    def anfitriao(self):
        """O dono da sala (quem tem a chave); sem ele, quem está há mais tempo."""
        gente = self.gente()
        dono = [j for j in gente if j.dono]
        return (dono or sorted(gente, key=lambda j: j.entrou) or [None])[0]


def _hash(chave):
    return hashlib.sha256(chave.encode()).hexdigest()


def _carrega():
    """Chamar com o _lock na mão."""
    if _carregado[0]:
        return
    _carregado[0] = True
    try:
        with open(ARQUIVO, encoding="utf-8") as f:
            for codigo, (chave, usada) in json.load(f).items():
                if CODIGO_RE.match(codigo) and time.time() - usada < VALE_VAZIA:
                    _salas[codigo] = Sala(codigo, str(chave), float(usada))
    except (OSError, ValueError, TypeError, AttributeError):
        pass  # sem arquivo (primeira vez) ou quebrado: começa sem salas


def _guarda():
    """Chamar com o _lock na mão."""
    try:
        with open(ARQUIVO + ".tmp", "w", encoding="utf-8") as f:
            json.dump({c: [s.chave, s.usada] for c, s in _salas.items()}, f)
        os.replace(ARQUIVO + ".tmp", ARQUIVO)
    except OSError:
        pass  # sem disco: as salas valem até o próximo deploy


def _limpa(agora):
    """Chamar com o _lock na mão."""
    for codigo in [c for c, s in _salas.items() if not s.gente() and agora - s.usada > VALE_VAZIA]:
        del _salas[codigo]


def _conta(tipo, ip, teto, soma=1):
    """Passou do teto por hora deste IP? Chamar com o _lock na mão."""
    hora = int(time.time() // 3600)
    h, n = _por_ip.get((tipo, ip), (hora, 0))
    if h != hora:
        n = 0
    if n >= teto:
        return False
    _por_ip[(tipo, ip)] = (hora, n + soma)
    if len(_por_ip) > 50_000:
        for k in [k for k, v in _por_ip.items() if v[0] != hora]:
            del _por_ip[k]
    return True


def cria(ip, base):
    """Uma sala nova. Devolve (código HTTP, resposta)."""
    with _lock:
        _carrega()
        agora = time.time()
        _limpa(agora)
        if len(_salas) >= MAX_SALAS:
            return 503, {"erro": "lotado"}
        if not _conta("cria", ip, SALAS_POR_HORA):
            return 429, {"erro": "muitas salas"}
        while True:
            codigo = "".join(secrets.choice(LETRAS) for _ in range(6))
            if codigo not in _salas:
                break
        chave = secrets.token_hex(16)
        _salas[codigo] = Sala(codigo, _hash(chave), agora)
        _guarda()
    return 200, {"codigo": codigo, "chave": chave, "link": f"{base}/coop/{codigo}"}


def info(codigo, ip):
    with _lock:
        _carrega()
        sala = _procura(codigo, ip)
        if sala is None:
            return 404, {"existe": False}
        return 200, {"existe": True, "jogadores": len(sala.gente()), "max": MAX_JOGADORES}


def _procura(codigo, ip):
    """A sala, ou None (código errado conta no limite do IP). Chamar com o _lock na mão."""
    if not _conta("erro", ip, ERROS_POR_HORA, 0):
        return None
    sala = _salas.get(codigo) if CODIGO_RE.match(codigo) else None
    if sala is None:
        _conta("erro", ip, ERROS_POR_HORA)
    return sala


def limpa_nome(nome):
    """O nome que aparece no mapa dos amigos: letras visíveis, até 20, sem os ~códigos~ e <marcas> dos textos do jogo."""
    nome = "".join(c for c in str(nome or "") if c.isprintable() and c not in "~<>|")
    return " ".join(nome.split())[:20].strip() or "Amigo"


# ---------------------------------------------------------------------------------------------------------------------
# WebSocket (RFC 6455), só o que o co-op usa: mensagens curtas, sem compressão e sem fragmentos.

TEXTO, BINARIO, FECHA, PING, PONG = 1, 2, 8, 9, 10
MAX_QUADRO = 1024


def quadro(tipo, dados):
    n = len(dados)
    return (struct.pack("!BB", 0x80 | tipo, n) if n < 126 else struct.pack("!BBH", 0x80 | tipo, 126, n)) + dados


def abre_quadro(buf):
    """O primeiro quadro de `buf` (um bytearray), já tirado dele: (tipo, dados). None = ainda falta. ValueError = fora da regra."""
    if len(buf) < 2:
        return None
    a, b = buf[0], buf[1]
    if a & 0x70 or not a & 0x80 or not b & 0x80:
        raise ValueError("quadro com extensão, em pedaços ou sem máscara")
    n, pos = b & 0x7F, 2
    if n == 126:
        if len(buf) < 4:
            return None
        n, pos = struct.unpack_from("!H", buf, 2)[0], 4
    if n > MAX_QUADRO or b & 0x7F == 127:  # 127 = tamanho em 64 bits
        raise ValueError("quadro grande demais")
    if len(buf) < pos + 4 + n:
        return None
    mascara = bytes(buf[pos:pos + 4])
    dados = bytes(buf[pos + 4:pos + 4 + n])
    del buf[:pos + 4 + n]
    if n:
        # um XOR de inteiros só: bem mais rápido que byte a byte
        m = (mascara * (n // 4 + 1))[:n]
        dados = (int.from_bytes(dados, "little") ^ int.from_bytes(m, "little")).to_bytes(n, "little")
    return a & 0x0F, dados


def _pronto(sock, escrever, espera):
    """(dá para ler, dá para escrever). Com poll no Linux: o select não aceita descritor acima de 1023."""
    if hasattr(select, "poll"):
        p = select.poll()
        p.register(sock, select.POLLIN | (select.POLLOUT if escrever else 0))
        ev = p.poll(espera * 1000)
        e = ev[0][1] if ev else 0
        return bool(e & ~select.POLLOUT), bool(e & select.POLLOUT)
    r, w, _ = select.select([sock], [sock] if escrever else [], [], espera)
    return bool(r), bool(w)


class Jogador:
    """Uma conexão. O socket não bloqueia: quem está com a internet ruim perde estados, sem segurar os outros."""

    def __init__(self, sock):
        self.sock = sock
        self.lugar, self.nome, self.dono, self.id, self.entrou = 0, "", False, "", time.time()
        self.trava = threading.Lock()
        self.pendente = bytearray()
        self.morto = False

    def manda(self, dados, descartavel=False):
        with self.trava:
            if self.morto or (descartavel and self.pendente):
                return  # ainda tem coisa na fila: este estado já nasceria velho
            self.pendente += dados
            if len(self.pendente) > MAX_PENDENTE:
                self.morto = True
                return
            self._escoa()

    def escoa(self):
        with self.trava:
            self._escoa()

    def _escoa(self):
        try:
            while self.pendente:
                n = self.sock.send(self.pendente)
                del self.pendente[:n]
        except (BlockingIOError, InterruptedError):
            pass
        except OSError:
            self.morto = True

    def texto(self, obj):
        self.manda(quadro(TEXTO, json.dumps(obj, separators=(",", ":"), ensure_ascii=False).encode()))


def _retrato(sala, jogador):
    """A mensagem da sala para um jogador. Chamar com o _lock na mão."""
    dono = sala.anfitriao()
    return {"tipo": "sala", "voce": jogador.lugar, "anfitriao": dono.lugar if dono else 0,
            "jogadores": [{"lugar": j.lugar, "nome": j.nome} for j in sala.gente()]}


def _avisa_sala(sala):
    """Manda a lista da sala para todos dela. Chamar com o _lock na mão (o envio não bloqueia)."""
    for j in sala.gente():
        j.texto(_retrato(sala, j))


def _entra(codigo, jogador, ola, ip):
    """Põe o jogador na sala. Devolve (sala, None) ou (None, erro)."""
    if not isinstance(ola, dict) or ola.get("v") != VERSAO:
        return None, "versao"
    with _lock:
        _carrega()
        sala = _procura(codigo, ip)
        if sala is None:
            return None, "nao_existe"
        chave = str(ola.get("chave") or "")
        jogador.dono = bool(CHAVE_RE.match(chave)) and secrets.compare_digest(_hash(chave), sala.chave)
        jogador.id = str(ola.get("id") or "") if CHAVE_RE.match(str(ola.get("id") or "")) else ""
        # voltou (a internet caiu e o servidor ainda não viu): a conexão velha sai, e o lugar dela é o primeiro livre
        for j in sala.gente():
            if (jogador.dono and j.dono) or (jogador.id and j.id == jogador.id):
                j.morto = True
                sala.lugares[j.lugar] = None
        livre = next((i for i, j in enumerate(sala.lugares) if j is None), None)
        if livre is None:
            return None, "cheia"
        jogador.lugar, nome = livre, limpa_nome(ola.get("nome"))
        # dois com o mesmo nome: o menu do jogo acha o amigo pelo nome que está na tela
        usados, n = {j.nome for j in sala.gente()}, 1
        jogador.nome = nome
        while jogador.nome in usados:
            n += 1
            jogador.nome = f"{nome[:18]} {n}"
        sala.lugares[livre] = jogador
        sala.usada = time.time()
        _avisa_sala(sala)
    return sala, None


def _sai(sala, jogador):
    with _lock:
        if sala.lugares[jogador.lugar] is jogador:
            sala.lugares[jogador.lugar] = None
            sala.usada = time.time()
            _avisa_sala(sala)
            if not sala.gente():
                _guarda()


def websocket(handler, codigo, ip):
    """O GET /coop/<codigo>/ws. Fica aqui até a conexão cair."""
    h = handler.headers
    chave = h.get("Sec-WebSocket-Key", "")
    if h.get("Upgrade", "").lower() != "websocket" or not re.match(r"^[A-Za-z0-9+/]{22}==$", chave):
        handler.reply(400, {"erro": "pedido inválido"})
        return
    if h.get("Origin"):
        handler.reply(403, {"erro": "só pelo launcher"})  # o launcher não manda Origin; uma página da internet manda
        return
    with _lock:
        if _conexoes[0] >= MAX_CONEXOES:
            cheio = True
        else:
            cheio = False
            _conexoes[0] += 1
    if cheio:
        handler.reply(503, {"erro": "lotado"})
        return
    handler.close_connection = True
    sock = handler.connection
    jogador, sala = Jogador(sock), None
    try:
        aceite = base64.b64encode(hashlib.sha1((chave + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").encode()).digest()).decode()
        handler.wfile.write(("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                             f"Sec-WebSocket-Accept: {aceite}\r\n\r\n").encode())
        handler.wfile.flush()
        sock.setblocking(False)
        buf = bytearray()
        inicio = ouvido = avisado = time.monotonic()
        janela, quantos = int(inicio), 0
        while not jogador.morto:
            ler, escrever = _pronto(sock, bool(jogador.pendente), 1.0)
            agora = time.monotonic()
            if escrever:
                jogador.escoa()
            if agora - ouvido > PARADO or (sala is None and agora - inicio > 10):
                break
            if sala is not None and agora - avisado >= AVISO:
                avisado = agora
                with _lock:
                    jogador.texto(_retrato(sala, jogador))
            if not ler:
                continue
            try:
                veio = sock.recv(16384)
            except (BlockingIOError, InterruptedError):
                continue
            if not veio:
                break
            ouvido = agora
            buf += veio
            while (q := abre_quadro(buf)) is not None:
                tipo, dados = q
                if tipo == FECHA:
                    jogador.manda(quadro(FECHA, dados[:2]))
                    return
                if tipo == PING:
                    jogador.manda(quadro(PONG, dados[:125]))
                elif sala is None:
                    if tipo != TEXTO:
                        return
                    sala, erro = _entra(codigo, jogador, json.loads(dados), ip)
                    if erro:
                        jogador.texto({"tipo": "erro", "erro": erro})
                        jogador.manda(quadro(FECHA, struct.pack("!H", 1000)))
                        return
                elif tipo == BINARIO and len(dados) == TAMANHO:
                    if int(agora) != janela:
                        janela, quantos = int(agora), 0
                    quantos += 1
                    if quantos <= MAX_POR_SEGUNDO:
                        pronto = quadro(BINARIO, bytes([jogador.lugar]) + dados)
                        for outro in list(sala.lugares):
                            if outro is not None and outro is not jogador:
                                outro.manda(pronto, descartavel=True)
    except (OSError, ValueError, RecursionError):
        pass  # caiu, ou mandou o que não devia
    finally:
        if sala is not None:
            _sai(sala, jogador)
        with _lock:
            _conexoes[0] -= 1


# ---------------------------------------------------------------------------------------------------------------------
# A página do convite.

BAIXAR = "https://github.com/RParagon/Launcher-do-rafa/releases/latest"

TEXTOS = {
    "pt": {
        "titulo": "Te chamaram para jogar junto", "sub": "Co-op do LDR Menu, pelo Launcher do Rafa",
        "codigo": "Código da sala", "abrir": "ABRIR NO LAUNCHER", "baixar": "BAIXAR O LAUNCHER",
        "p1": "Tenha o Launcher do Rafa atualizado, com o seu jogo já abrindo por ele.",
        "p2": "Clique em ABRIR NO LAUNCHER. Se nada acontecer, abra o launcher, vá em Co-op e digite o código.",
        "p3": "Clique em ENTRAR e depois em JOGAR. Carregue o seu modo história.",
        "p4": "No jogo, aperte F4 e vá em Co-op > Ir até o amigo.",
        "nota": "O launcher não traz o jogo: cada um usa a sua cópia. O co-op está em teste; missões e pedestres não são divididos.",
        "fim": "Esta sala não existe mais", "fimsub": "Peça um convite novo para quem te mandou o link.",
    },
    "en": {
        "titulo": "You're invited to play together", "sub": "LDR Menu co-op, through Launcher do Rafa",
        "codigo": "Room code", "abrir": "OPEN IN THE LAUNCHER", "baixar": "GET THE LAUNCHER",
        "p1": "Have Launcher do Rafa up to date, with your game already starting through it.",
        "p2": "Click OPEN IN THE LAUNCHER. If nothing happens, open the launcher, go to Co-op and type the code.",
        "p3": "Click JOIN, then PLAY. Load your story mode.",
        "p4": "In the game, press F4 and go to Co-op > Go to friend.",
        "nota": "The launcher doesn't include the game: everyone uses their own copy. Co-op is being tested; missions and pedestrians aren't shared.",
        "fim": "This room no longer exists", "fimsub": "Ask whoever sent you the link for a new invite.",
    },
    "es": {
        "titulo": "Te invitaron a jugar juntos", "sub": "Co-op del LDR Menu, con Launcher do Rafa",
        "codigo": "Código de la sala", "abrir": "ABRIR EN EL LAUNCHER", "baixar": "DESCARGAR EL LAUNCHER",
        "p1": "Ten Launcher do Rafa actualizado, con tu juego ya abriendo desde él.",
        "p2": "Haz clic en ABRIR EN EL LAUNCHER. Si no pasa nada, abre el launcher, ve a Co-op y escribe el código.",
        "p3": "Haz clic en ENTRAR y luego en JUGAR. Carga tu modo historia.",
        "p4": "En el juego, pulsa F4 y ve a Co-op > Ir hasta el amigo.",
        "nota": "El launcher no incluye el juego: cada uno usa su copia. El co-op está en prueba; las misiones y los peatones no se comparten.",
        "fim": "Esta sala ya no existe", "fimsub": "Pide una invitación nueva a quien te mandó el enlace.",
    },
    "ru": {
        "titulo": "Вас зовут играть вместе", "sub": "Кооператив LDR Menu через Launcher do Rafa",
        "codigo": "Код комнаты", "abrir": "ОТКРЫТЬ В ЛАУНЧЕРЕ", "baixar": "СКАЧАТЬ ЛАУНЧЕР",
        "p1": "Обновите Launcher do Rafa; игра уже должна запускаться через него.",
        "p2": "Нажмите ОТКРЫТЬ В ЛАУНЧЕРЕ. Если ничего не произошло, откройте лаунчер, раздел «Кооп», и введите код.",
        "p3": "Нажмите ВОЙТИ, затем ИГРАТЬ. Загрузите сюжетный режим.",
        "p4": "В игре нажмите F4 и выберите «Кооп» > «К другу».",
        "nota": "Игры в лаунчере нет: у каждого своя копия. Кооператив тестируется; миссии и прохожие не общие.",
        "fim": "Этой комнаты больше нет", "fimsub": "Попросите новое приглашение у того, кто прислал ссылку.",
    },
}


def idioma(aceita):
    """O primeiro idioma do Accept-Language que existe aqui; sem nenhum, inglês (o Discord não manda: português)."""
    if not aceita:
        return "pt"
    for parte in aceita[:200].split(","):
        lingua = parte.split(";")[0].strip().lower()[:2]
        if lingua in TEXTOS:
            return lingua
    return "en"


def pagina(codigo, base, aceita, ip):
    """(código HTTP, a página do convite)."""
    codigo = codigo.upper()
    with _lock:
        _carrega()
        existe = _procura(codigo, ip) is not None
    lingua = idioma(aceita)
    t = {k: html.escape(v) for k, v in TEXTOS[lingua].items()}
    b = html.escape(base, quote=True)
    if existe:
        titulo = t["titulo"]
        meio = f"""<p class="sub">{t['sub']}</p>
<div class="cod"><span>{t['codigo']}</span><b>{codigo}</b></div>
<a class="btn" href="launcherdorafa://coop/{codigo}">{t['abrir']}</a>
<a class="btn b2" href="{BAIXAR}" rel="noopener">{t['baixar']}</a>
<ol><li>{t['p1']}</li><li>{t['p2']}</li><li>{t['p3']}</li><li>{t['p4']}</li></ol>
<p class="nota">{t['nota']}</p>"""
        url = f"{b}/coop/{codigo}"
    else:
        titulo, url = t["fim"], f"{b}/"
        meio = f'<p class="sub">{t["fimsub"]}</p>'
    return (200 if existe else 404), f"""<!doctype html>
<html lang="{lingua}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>{titulo} · Launcher do Rafa</title>
<meta property="og:site_name" content="Launcher do Rafa">
<meta property="og:title" content="{titulo}">
<meta property="og:description" content="{t['sub']}">
<meta property="og:url" content="{url}">
<meta name="theme-color" content="#FF2A6D">
<style>
body{{margin:0;background:#0b0912;color:#eee;font-family:system-ui,Segoe UI,Roboto,sans-serif;line-height:1.5}}
main{{max-width:520px;margin:0 auto;padding:48px 20px}}
h1{{font-size:28px;line-height:1.2;margin:0 0 4px}}
.sub{{color:#b7afc6;margin:0 0 24px}}
.cod{{background:#171126;border:1px solid #33264f;border-radius:14px;padding:16px;text-align:center;margin-bottom:14px}}
.cod span{{display:block;color:#b7afc6;font-size:13px}}
.cod b{{font:700 34px ui-monospace,Consolas,monospace;letter-spacing:6px;margin-right:-6px;user-select:all}}
.btn{{display:block;text-align:center;padding:14px;border-radius:12px;background:#d81b56;color:#fff;font-weight:700;text-decoration:none;margin-bottom:10px}}
.btn:hover{{background:#f0266a}} .btn:focus-visible{{outline:3px solid #ffd166;outline-offset:2px}}
.b2{{background:#231a38}} .b2:hover{{background:#30244c}}
ol{{padding-left:22px;margin:26px 0}} li{{margin-bottom:10px}}
.nota{{color:#b7afc6;font-size:14px}}
</style></head><body><main>
<h1>{titulo}</h1>
{meio}
</main></body></html>"""

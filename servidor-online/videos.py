"""
Vídeos dos ports: quem joga manda um vídeo seu jogando (com o áudio do jogo e o launcher aparecendo), que vira o
"trailer" do port na página dele, com as especificações do PC de quem gravou. Tudo aprovado à mão no painel.

Regras (para não lotar o servidor):
  - até VIDEO_MAX_MB (300) MB, MP4;
  - um vídeo por PC por port (o código anônimo do launcher, guardado só como hash). O dono pode trocar quando quiser
    (VIDEO_REPLACE_DAYS, 0 = sem espera; o padrão): o novo passa por aprovação de novo, e o antigo continua no ar até lá;
  - aprovados por port: sem limite (VIDEO_MAX_APPROVED = 0, o padrão). Com um número, o port fecha para quem ainda não
    tem vídeo nele ao chegar nele (o launcher manda para o canal de specs e prints do Discord). Era 3 até 09/12: com o
    larp AMD cheio, quem testou foi mandado para o canal do Discord e caiu no modo lento;
  - no máximo VIDEO_MAX_PENDING (10) esperando aprovação, somando todos os ports;
  - com o Mercado Pago ligado (MP_ACCESS_TOKEN) e VIDEO_PIX diferente de 0: um Pix de R$ 1 pago por envio (o
    servidor confere o pagamento, que é dele e de vídeo, e que não foi usado antes). O launcher só pede o Pix depois
    de o servidor dizer que o envio vai ser aceito.

Arquivos em DATA_DIR/videos/<id>.mp4 (o volume /data no Easypanel).

    GET  /videos?port=&uid=                 os aprovados do port, se aceita envio agora, e o estado do envio deste PC
    POST /videos/pix {"port","uid"}         confere se pode enviar e cria o Pix de R$ 1 (o /doar/status diz quando caiu)
    POST /videos/enviar?port=&uid=&pid=&nick=   o vídeo no corpo (video/mp4); especificações no cabeçalho X-Specs
                                            (JSON em base64)
    POST /videos/parte?port=&uid=&pid=&nick=&envio=&pos=&total=   o mesmo vídeo em partes de até 4 MB, em ordem. O
                                            proxy do Easypanel corta um pedido aos 60 s (504), e um vídeo de 200 MB
                                            não passava inteiro em internet comum (report #70, 08/12). Uma parte fora
                                            de ordem responde 409 com "pos": de onde continuar
    GET  /videos/arquivo/<id>               o vídeo aprovado (com Range: dá para pular no player)
    GET  /videos/miniatura/<id>             a miniatura (JPEG, feita com o ffmpeg ao receber o vídeo)
    painel (senha): /api/videos · /api/videos/arquivo?id= · /api/videos/decidir?id=&ok=1|0
                    /api/videos/pacote?id=&qtd=&valor=   cobra um pacote de envios do PC que mandou o vídeo <id>
                    /api/videos/pacote/liberar?id=&qtd=&valor=   põe o pacote já pago por fora (sem Pix) nesse PC

Pacote de envios (créditos), pedido em 18/12/2026: quem quer mandar vários vídeos paga um valor só (ex.: R$ 80 por 10
envios). O painel cria o Pix do pacote ligado ao PC do vídeo escolhido; quando o Mercado Pago confirma que aquele Pix
(com a descrição do pacote e o valor certo) foi pago, o servidor põe os créditos sozinho, uma vez só. Com saldo, o
/videos/pix desse PC responde "sem_pix" (o launcher já sabe enviar assim) e o envio gasta um crédito em vez do Pix de
R$ 1; um vídeo recusado devolve o crédito. Continua valendo um vídeo por PC por port e a aprovação no painel.
O pacote pago por fora (o primeiro, R$ 80 por 10 envios, pago antes de o Pix do pacote existir) o painel libera direto:
os créditos entram na hora no PC do vídeo escolhido, e o pacote fica na lista como pago, com o valor informado.
"""

import base64
import hashlib
import json
import os
import re
import shutil
import subprocess
import threading
import time

import doacao
import relatorios

MAX_MB = int(os.environ.get("VIDEO_MAX_MB", "300"))
MAX_BYTES = MAX_MB * 1024 * 1024
MAX_APPROVED = int(os.environ.get("VIDEO_MAX_APPROVED", "0"))  # 0 = sem limite
MAX_PENDING = int(os.environ.get("VIDEO_MAX_PENDING", "10"))
REPLACE_DAYS = float(os.environ.get("VIDEO_REPLACE_DAYS", "0"))
PIX_ON = os.environ.get("VIDEO_PIX", "1") != "0"
PRICE = 1.0
DESCRIPTION = "Video do port - Launcher do Rafa"
PACK_DESCRIPTION = "Video do port - pacote de envios - Launcher do Rafa"  # começa como o do vídeo: entra nos recebimentos
PACK_MAX = 50                # envios num pacote
PACK_WAIT_HOURS = 24         # um Pix de pacote que não caiu nesse tempo deixa de ser conferido (o Pix expira em 30 min)
PORTS = {"nvidia", "amd", "sixmoon", "donnie", "donnieamd", "darner", "coolfox", "foxhound", "vamd", "mandy", "jaxenv", "scarlett", "revictory", "oldwolf", "belobug", "revive", "larp", "larpamd", "larpice", "larpdilih", "vodka", "clancy", "gellhorn", "sherex", "whiskey", "vodkacont", "tequila", "vodkardna", "kovak", "coop4", "sixmoon3", "donniealpha", "donniealphaamd", "bogdy", "sandbar", "minivi", "turing", "leila", "whipamd", "whipnv", "xmem", "larpxmem", "pengvin", "yotikz", "palmline", "larpmb", "kelvaroq", "radeoncity"}
DIR = os.path.join(relatorios.DATA_DIR, "videos")
UPLOADS_PER_IP_HOUR = 3

_lock = threading.Lock()
MAX_PART = 4 * 1024 * 1024
MAX_OPEN_PARTS = 12          # envios em partes guardados ao mesmo tempo (cada um ocupa até MAX_MB no disco)
PART_IDLE_HOURS = 12         # parado há mais que isso: sai
ENVIO_RE = re.compile(r"^[0-9a-f]{32}$")

_done = {}                   # envio -> (id do vídeo, hora): a resposta da última parte pode se perder no caminho
_uploading = set()           # (port, uid) com envio em andamento: um de cada vez
_by_ip = {}


def pix_required():
    return PIX_ON and doacao.active()


def _uid(uid):
    uid = str(uid or "").strip()[:64]
    return hashlib.sha256(("video:" + uid).encode()).hexdigest()[:24] if len(uid) >= 8 else None


def _db():
    c = relatorios.db()
    c.execute("""CREATE TABLE IF NOT EXISTS videos (
        id INTEGER PRIMARY KEY AUTOINCREMENT, port TEXT, uid TEXT, pid TEXT UNIQUE, nick TEXT, specs TEXT,
        ts REAL, size INTEGER, status TEXT, decided REAL)""")
    if "credito" not in {r[1] for r in c.execute("PRAGMA table_info(videos)")}:
        c.execute("ALTER TABLE videos ADD COLUMN credito INTEGER DEFAULT 0")  # 1 = pago com crédito de pacote
    c.execute("CREATE TABLE IF NOT EXISTS video_creditos (uid TEXT PRIMARY KEY, saldo INTEGER, comprados INTEGER, ts REAL)")
    c.execute("""CREATE TABLE IF NOT EXISTS video_pacotes (
        pid TEXT PRIMARY KEY, uid TEXT, qtd INTEGER, valor REAL, ts REAL, status TEXT, pago REAL, video INTEGER, nick TEXT)""")
    return c


def _path(vid):
    return os.path.join(DIR, f"{int(vid)}.mp4")


def _thumb(vid):
    return os.path.join(DIR, f"{int(vid)}.jpg")


def make_thumb(vid):
    """A miniatura do vídeo (um quadro a 5 s, ou o primeiro se for curto), 640 de largura, com o ffmpeg. Sem ffmpeg,
    o launcher mostra a arte do port no lugar."""
    ff = shutil.which("ffmpeg")
    if not ff:
        return False
    for at in ("5", "1", "0"):
        try:
            subprocess.run([ff, "-y", "-loglevel", "error", "-ss", at, "-i", _path(vid), "-frames:v", "1",
                            "-vf", "scale=640:-2", "-q:v", "4", _thumb(vid)], timeout=60, check=True,
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if os.path.isfile(_thumb(vid)) and os.path.getsize(_thumb(vid)) > 0:
                return True
        except (subprocess.SubprocessError, OSError):
            continue
    return False


def _clean(s, n):
    s = re.sub(r"[\x00-\x1f\x7f]", " ", str(s or ""))
    s = re.sub(r"(https?://|www\.)\S*", "", s, flags=re.I)
    return re.sub(r"\s+", " ", s).strip()[:n]


def _specs(raw):
    """As especificações que o launcher manda (placa, processador, RAM, Windows, versão do port, preset, FPS): só
    textos curtos e números, no máximo 16 itens."""
    try:
        d = json.loads(base64.b64decode(raw or "", validate=False).decode("utf-8", "replace")) if raw else {}
    except Exception:
        d = {}
    out = {}
    if isinstance(d, dict):
        for k, v in list(d.items())[:16]:
            key = _clean(k, 24)
            if not key:
                continue
            out[key] = v if isinstance(v, (int, float)) and not isinstance(v, bool) else _clean(v, 80)
    return out


def _check(c, port, me):
    """Pode enviar agora? (ok, motivo, código). Chamar com o lock na mão."""
    if port not in PORTS:
        return False, "port desconhecido", "port"
    if me is None:
        return False, "launcher sem código", "uid"
    mine = c.execute("SELECT status, ts FROM videos WHERE port=? AND uid=? ORDER BY ts DESC", (port, me)).fetchall()
    if any(r["status"] == "pendente" for r in mine):
        return False, "o seu vídeo está esperando aprovação", "pendente"
    if REPLACE_DAYS > 0 and mine and time.time() - mine[0]["ts"] < REPLACE_DAYS * 86400:
        return False, f"dá para trocar o seu vídeo a cada {REPLACE_DAYS:g} dias", "espera"
    has_approved = any(r["status"] == "aprovado" for r in mine)
    approved = c.execute("SELECT COUNT(*) FROM videos WHERE port=? AND status='aprovado'", (port,)).fetchone()[0]
    if 0 < MAX_APPROVED <= approved and not has_approved:
        return False, f"este port já tem {MAX_APPROVED} vídeos", "cheio"
    if c.execute("SELECT COUNT(*) FROM videos WHERE status='pendente'").fetchone()[0] >= MAX_PENDING:
        return False, "a fila de aprovação está cheia agora: tente daqui a alguns dias", "fila"
    return True, "", ""


def _settle(me=None):
    """Confere no Mercado Pago os Pix de pacote que ainda esperam (de um PC, ou todos) e põe os créditos dos pagos. Um
    pacote só passa de "esperando" para "pago" uma vez (o UPDATE com o status antigo no WHERE), e só aí soma o saldo."""
    if not doacao.active():
        return
    with relatorios._db_lock:
        c = _db()
        q = "SELECT pid, uid, qtd, valor, ts FROM video_pacotes WHERE status='esperando'" + (" AND uid=?" if me else "")
        waiting = [dict(r) for r in c.execute(q, (me,) if me else ())]
    now = time.time()
    for p in waiting:
        r = doacao.payment(p["pid"])
        paid = bool(r) and r.get("status") == "approved" and str(r.get("description", "")) == PACK_DESCRIPTION \
            and float(r.get("transaction_amount") or 0) >= p["valor"] - 0.001
        if paid:
            doacao._record(r)
        with relatorios._db_lock:
            c = _db()
            if paid:
                cur = c.execute("UPDATE video_pacotes SET status='pago', pago=? WHERE pid=? AND status='esperando'", (now, p["pid"]))
                if cur.rowcount == 1:
                    c.execute("INSERT INTO video_creditos (uid, saldo, comprados, ts) VALUES (?,?,?,?) "
                              "ON CONFLICT(uid) DO UPDATE SET saldo=saldo+excluded.saldo, comprados=comprados+excluded.comprados, ts=excluded.ts",
                              (p["uid"], p["qtd"], p["qtd"], now))
            elif now - p["ts"] > PACK_WAIT_HOURS * 3600 or (r and r.get("status") in ("cancelled", "rejected", "refunded", "charged_back")):
                c.execute("UPDATE video_pacotes SET status='vencido' WHERE pid=? AND status='esperando'", (p["pid"],))
            c.commit()


def _balance(c, me):
    """Os créditos de pacote deste PC. Chamar com o lock na mão."""
    if me is None:
        return 0
    r = c.execute("SELECT saldo FROM video_creditos WHERE uid=?", (me,)).fetchone()
    return max(0, int(r["saldo"])) if r else 0


def _credit_mode(c, me, pid):
    """Este envio vai com crédito? Só com o Pix exigido, sem Pix de vídeo no pedido e com saldo."""
    return pix_required() and not str(pid or "").isdigit() and _balance(c, me) > 0


def _spend(c, me):
    """Gasta um crédito (dentro da mesma transação do INSERT do vídeo). False = acabou o saldo."""
    return c.execute("UPDATE video_creditos SET saldo=saldo-1, ts=? WHERE uid=? AND saldo>0", (time.time(), me)).rowcount == 1


def listing(port, uid):
    """Os vídeos aprovados do port, se ele aceita envio deste PC agora e o envio deste PC."""
    me = _uid(uid)
    if me and _waiting(me):
        _settle(me)
    with relatorios._db_lock:
        c = _db()
        credits = _balance(c, me)
        rows = c.execute("SELECT id, nick, specs, ts, size FROM videos WHERE port=? AND status='aprovado' ORDER BY ts",
                         (port,)).fetchall()
        ok, why, code = _check(c, port, me)
        mine = c.execute("SELECT id, status, ts FROM videos WHERE port=? AND uid=? ORDER BY ts DESC LIMIT 1",
                         (port, me)).fetchone() if me else None
    meu = None
    if mine:
        meu = {"id": mine["id"], "status": mine["status"], "ts": mine["ts"],
               "pode_em": mine["ts"] + REPLACE_DAYS * 86400}
    return {"videos": [{"id": r["id"], "nick": r["nick"], "specs": json.loads(r["specs"] or "{}"), "ts": r["ts"],
                        "mb": round(r["size"] / 1048576, 1), "thumb": os.path.isfile(_thumb(r["id"]))} for r in rows],
            "aberto": ok, "motivo": why, "codigo": code, "meu": meu, "pix": pix_required() and credits == 0, "preco": PRICE,
            "creditos": credits,
            "partes": True, "max_mb": MAX_MB, "max": MAX_APPROVED, "troca_dias": REPLACE_DAYS}


def create_pix(port, uid, ip):
    """Confere se pode enviar e cria o Pix de R$ 1."""
    me = _uid(uid)
    if me and _waiting(me):
        _settle(me)
    with relatorios._db_lock:
        c = _db()
        ok, why, code = _check(c, port, me)
        credits = _balance(c, me)
    if not ok:
        return 409, {"erro": why, "codigo": code}
    if not pix_required():
        return 200, {"sem_pix": True}
    if credits > 0:  # pacote pago: o launcher envia sem Pix e o envio gasta um crédito
        return 200, {"sem_pix": True, "creditos": credits}
    return doacao.create(PRICE, ip, DESCRIPTION)


def _waiting(me):
    with relatorios._db_lock:
        return _db().execute("SELECT 1 FROM video_pacotes WHERE uid=? AND status='esperando'", (me,)).fetchone() is not None


def _paid(pid):
    """O Pix foi pago, é de vídeo, do valor certo? (sem Pix exigido: sempre)"""
    if not pix_required():
        return True
    if not str(pid or "").isdigit():
        return False
    r = doacao.payment(pid)
    if r:
        doacao._record(r)  # o Pix do vídeo também entra nos recebimentos do painel
    return bool(r) and r.get("status") == "approved" and str(r.get("description", "")) == DESCRIPTION \
        and float(r.get("transaction_amount") or 0) >= PRICE


def upload(port, uid, pid, nick, specs_raw, length, rfile, ip):
    """Recebe o vídeo (o corpo do pedido, `length` bytes) e guarda como pendente. Devolve (código, resposta)."""
    me = _uid(uid)
    if length <= 0:
        return 411, {"erro": "sem tamanho"}
    if length > MAX_BYTES:
        return 413, {"erro": f"o vídeo passa de {MAX_MB} MB"}
    now = time.time()
    with _lock:
        hits = [t for t in _by_ip.get(ip, []) if now - t < 3600]
        if len(hits) >= UPLOADS_PER_IP_HOUR:
            return 429, {"erro": "muitos envios nesta hora"}
        if (port, me) in _uploading:
            return 409, {"erro": "já tem um envio deste PC em andamento"}
        _uploading.add((port, me))
    try:
        with relatorios._db_lock:
            c = _db()
            ok, why, code = _check(c, port, me)
            credit = _credit_mode(c, me, pid)
            used = pix_required() and not credit and c.execute("SELECT 1 FROM videos WHERE pid=?", (str(pid),)).fetchone()
        if not ok:
            return 409, {"erro": why, "codigo": code}
        if used:
            return 409, {"erro": "esse Pix já foi usado num envio"}
        if not credit and not _paid(pid):
            return 402, {"erro": "o Pix de R$ 1 ainda não caiu"}
        os.makedirs(DIR, exist_ok=True)
        tmp = os.path.join(DIR, f"recebendo-{os.getpid()}-{threading.get_ident()}.part")
        got = 0
        head = b""
        try:
            with open(tmp, "wb") as f:
                while got < length:
                    chunk = rfile.read(min(1 << 20, length - got))
                    if not chunk:
                        break
                    if len(head) < 12:
                        head += chunk[:12 - len(head)]
                    f.write(chunk)
                    got += len(chunk)
            if got != length:
                raise ValueError("o envio parou no meio")
            if head[4:8] != b"ftyp":
                raise ValueError("o arquivo não é um vídeo MP4")
            with _lock:
                _by_ip[ip] = hits + [now]
            with relatorios._db_lock:
                c = _db()
                if credit and not _spend(c, me):
                    raise ValueError("os créditos do pacote acabaram")
                cur = c.execute("INSERT INTO videos (port, uid, pid, nick, specs, ts, size, status, credito) VALUES (?,?,?,?,?,?,?,?,?)",
                                (port, me, str(pid) if pix_required() and not credit else None, _clean(nick, 24) or "Anônimo",
                                 json.dumps(_specs(specs_raw), ensure_ascii=False), time.time(), got, "pendente", 1 if credit else 0))
                vid = cur.lastrowid
                c.commit()
            os.replace(tmp, _path(vid))
            threading.Thread(target=make_thumb, args=(vid,), daemon=True).start()
            return 200, {"ok": True, "id": vid}
        except (OSError, ValueError) as e:
            try:
                os.remove(tmp)
            except OSError:
                pass
            return 400, {"erro": str(e) if isinstance(e, ValueError) else "não deu para guardar o vídeo agora"}
    finally:
        with _lock:
            _uploading.discard((port, me))


def _part_path(port, me, envio):
    return os.path.join(DIR, f"parte-{port}-{me}-{envio}.part")


def _clean_parts(port, me, envio):
    """Tira os envios parados e os outros deste PC neste port. Devolve quantos continuam abertos (fora o deste PC)."""
    still = 0
    for name in os.listdir(DIR):
        if not (name.startswith("parte-") and name.endswith(".part")):
            continue
        p = os.path.join(DIR, name)
        try:
            if name.startswith(f"parte-{port}-{me}-"):
                if p != _part_path(port, me, envio):
                    os.remove(p)
            elif time.time() - os.path.getmtime(p) > PART_IDLE_HOURS * 3600:
                os.remove(p)
            else:
                still += 1
        except OSError:
            pass
    return still


def upload_part(port, uid, pid, nick, specs_raw, envio, pos, total, length, rfile, ip):
    """Uma parte do vídeo. A última (pos + length == total) guarda o vídeo como pendente. Devolve (código, resposta)."""
    # a parte inteira antes de qualquer resposta: respondendo sem ler, a conexão cai e o launcher não vê o motivo (nem de
    # onde continuar). E uma conexão que cai no meio não deixa meia parte no arquivo.
    body = rfile.read(length) if 0 < length <= MAX_PART else b""
    me = _uid(uid)
    if port not in PORTS or me is None or not ENVIO_RE.match(str(envio or "")):
        return 400, {"erro": "pedido inválido"}
    if total > MAX_BYTES:
        return 413, {"erro": f"o vídeo passa de {MAX_MB} MB"}
    if not 0 < length <= MAX_PART or pos < 0 or pos + length > total:
        return 400, {"erro": "pedido inválido"}
    if len(body) != length:
        return 400, {"erro": "o envio parou no meio"}
    now = time.time()
    key = (port, me)
    with _lock:
        for k in [k for k, v in _done.items() if now - v[1] > 3600]:
            del _done[k]
        done = _done.get((port, me, envio))
        if done:
            return 200, {"ok": True, "id": done[0]}
        hits = [t for t in _by_ip.get(ip, []) if now - t < 3600]
        if pos == 0 and len(hits) >= UPLOADS_PER_IP_HOUR:
            return 429, {"erro": "muitos envios nesta hora"}
        if key in _uploading:
            return 423, {"erro": "já tem um envio deste PC em andamento"}
        _uploading.add(key)
    try:
        os.makedirs(DIR, exist_ok=True)
        part = _part_path(port, me, envio)
        have = os.path.getsize(part) if os.path.isfile(part) else 0
        if pos != have:
            return 409, {"erro": "parte fora de ordem", "pos": have}
        last = pos + length == total
        # quem pode enviar e o Pix: na primeira parte (antes de guardar qualquer coisa) e de novo na última
        if pos == 0 or last:
            with relatorios._db_lock:
                c = _db()
                ok, why, code = _check(c, port, me)
                credit = _credit_mode(c, me, pid)
                used = pix_required() and not credit and c.execute("SELECT 1 FROM videos WHERE pid=?", (str(pid),)).fetchone()
            if not ok:
                return 409, {"erro": why, "codigo": code}
            if used:
                return 409, {"erro": "esse Pix já foi usado num envio"}
            if not credit and not _paid(pid):
                return 402, {"erro": "o Pix de R$ 1 ainda não caiu"}
        if pos == 0 and _clean_parts(port, me, envio) >= MAX_OPEN_PARTS:
            return 429, {"erro": "muitos envios agora: tente daqui a pouco"}
        if pos == 0 and body[4:8] != b"ftyp":
            return 400, {"erro": "o arquivo não é um vídeo MP4"}
        try:
            with open(part, "ab") as f:
                f.write(body)
        except OSError:
            try:
                os.truncate(part, have)  # disco cheio no meio da parte: volta para onde estava
            except OSError:
                pass
            return 400, {"erro": "não deu para guardar o vídeo agora"}
        if not last:
            return 200, {"pos": pos + length}
        with relatorios._db_lock:
            c = _db()
            if credit and not _spend(c, me):
                return 402, {"erro": "os créditos do pacote acabaram"}
            cur = c.execute("INSERT INTO videos (port, uid, pid, nick, specs, ts, size, status, credito) VALUES (?,?,?,?,?,?,?,?,?)",
                            (port, me, str(pid) if pix_required() and not credit else None, _clean(nick, 24) or "Anônimo",
                             json.dumps(_specs(specs_raw), ensure_ascii=False), time.time(), total, "pendente", 1 if credit else 0))
            vid = cur.lastrowid
            try:
                os.replace(part, _path(vid))  # antes do commit: sem o arquivo no lugar, o vídeo não entra na lista
                c.commit()
            except Exception:
                c.rollback()
                raise
        with _lock:
            _by_ip[ip] = hits + [now]
            _done[(port, me, envio)] = (vid, now)
        threading.Thread(target=make_thumb, args=(vid,), daemon=True).start()
        return 200, {"ok": True, "id": vid}
    finally:
        with _lock:
            _uploading.discard(key)


def file_of(vid, admin=False):
    """O caminho do vídeo (aprovado; no painel, qualquer um). None se não existe."""
    try:
        vid = int(vid)
    except (TypeError, ValueError):
        return None
    with relatorios._db_lock:
        r = _db().execute("SELECT status FROM videos WHERE id=?", (vid,)).fetchone()
    if not r or (not admin and r["status"] != "aprovado"):
        return None
    p = _path(vid)
    return p if os.path.isfile(p) else None


def share_page(vid, base):
    """
    A página de um vídeo aprovado para mandar no Discord (/v/<id>): as etiquetas Open Graph que o Discord lê (título,
    o PC, a miniatura e o próprio MP4, que ele toca ali mesmo) e, aberta no navegador, o player com o PC e o convite
    para o launcher. None = não existe ou não está aprovado. `base` = o endereço público do servidor.
    """
    import html
    try:
        vid = int(vid)
    except (TypeError, ValueError):
        return None
    with relatorios._db_lock:
        r = _db().execute("SELECT id, port, nick, specs, ts, size, status FROM videos WHERE id=?", (vid,)).fetchone()
    if not r or r["status"] != "aprovado" or not os.path.isfile(_path(vid)):
        return None
    specs = json.loads(r["specs"] or "{}")
    port = relatorios.PORT_NAMES.get(r["port"], r["port"])
    gpu = re.sub(r"^(NVIDIA GeForce|AMD Radeon|NVIDIA|AMD)\s+", "", str(specs.get("Placa", "")))
    fps = specs.get("FPS médio")
    title = f"{r['nick'] or 'Alguém'} jogando o {port}"
    line = " · ".join(x for x in [gpu, str(specs.get("RAM", "")), f"{fps} FPS" if fps not in (None, "") else ""] if x)
    desc = (line + " · " if line else "") + "Vídeo da comunidade do Launcher do Rafa"
    e = lambda s: html.escape(str(s), quote=True)
    video = f"{base}/videos/arquivo/{vid}"
    thumb = f"{base}/videos/miniatura/{vid}"
    has_thumb = os.path.isfile(_thumb(vid)) or make_thumb(vid)
    rows = "".join(f"<tr><th>{e(k)}</th><td>{e(v)}</td></tr>" for k, v in specs.items())
    og_img = (f'<meta property="og:image" content="{e(thumb)}">\n<meta property="og:image:width" content="1280">\n'
              f'<meta property="og:image:height" content="720">\n') if has_thumb else ""
    return f"""<!doctype html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{e(title)}</title>
<meta name="description" content="{e(desc)}">
<meta property="og:site_name" content="Launcher do Rafa">
<meta property="og:type" content="video.other">
<meta property="og:title" content="{e(title)}">
<meta property="og:description" content="{e(desc)}">
<meta property="og:url" content="{e(base)}/v/{vid}">
{og_img}<meta property="og:video" content="{e(video)}">
<meta property="og:video:secure_url" content="{e(video)}">
<meta property="og:video:type" content="video/mp4">
<meta property="og:video:width" content="1280">
<meta property="og:video:height" content="720">
<meta name="twitter:card" content="player">
<meta name="theme-color" content="#FF2A6D">
<style>
body{{margin:0;background:#0b0912;color:#eee;font-family:system-ui,Segoe UI,Roboto,sans-serif}}
main{{max-width:960px;margin:0 auto;padding:20px 16px 40px}}
h1{{font-style:italic;font-weight:900;font-size:26px;margin:6px 0 2px;background:linear-gradient(90deg,#ff6fa6,#ffa45c 55%,#ffd45c);-webkit-background-clip:text;background-clip:text;color:transparent}}
.sub{{color:#b7afc6;font-size:14px;margin-bottom:14px}}
video{{width:100%;border-radius:14px;background:#000;border:1px solid #2a2140}}
table{{margin-top:14px;border-collapse:collapse;font-size:14px}}th{{text-align:left;color:#b7afc6;font-weight:600;padding:3px 14px 3px 0}}
a.btn{{display:inline-block;margin-top:18px;padding:10px 18px;border-radius:10px;background:linear-gradient(90deg,#ff2a6d,#ff8a3d);color:#fff;font-weight:900;text-decoration:none;letter-spacing:.5px}}
</style></head><body><main>
<div class="sub">LAUNCHER DO RAFA · VÍDEOS DA COMUNIDADE</div>
<h1>{e(title)}</h1>
<div class="sub">{e(line)}</div>
<video controls preload="metadata" playsinline src="{e(video)}"{f' poster="{e(thumb)}"' if has_thumb else ""}></video>
<table>{rows}</table>
<a class="btn" href="https://github.com/RParagon/Launcher-do-rafa/releases/latest">BAIXAR O LAUNCHER DO RAFA</a>
</main></body></html>"""


def thumb_of(vid):
    """A miniatura de um vídeo aprovado (feita na hora se ainda não existir). None se não tem."""
    p = file_of(vid)
    if not p:
        return None
    t = _thumb(int(vid))
    return t if os.path.isfile(t) or make_thumb(int(vid)) else None


def admin_list():
    with relatorios._db_lock:
        c = _db()
        waiting = c.execute("SELECT 1 FROM video_pacotes WHERE status='esperando'").fetchone() is not None
    if waiting:
        _settle()
    with relatorios._db_lock:
        c = _db()
        rows = c.execute("SELECT id, port, uid, nick, specs, ts, size, status, decided, credito FROM videos "
                         "WHERE status IN ('pendente','aprovado') ORDER BY status='pendente' DESC, ts DESC").fetchall()
        saldo = {r["uid"]: (r["saldo"], r["comprados"]) for r in c.execute("SELECT uid, saldo, comprados FROM video_creditos")}
        packs = [dict(r) for r in c.execute("SELECT pid, uid, qtd, valor, ts, status, pago, video, nick FROM video_pacotes "
                                            "ORDER BY ts DESC LIMIT 50")]
    out = []
    for r in rows:
        d = dict(r)
        d["specs"] = json.loads(d["specs"] or "{}")
        d["mb"] = round(d.pop("size") / 1048576, 1)
        d["creditos"], d["comprados"] = saldo.get(d["uid"], (0, 0))
        out.append(d)
    for p in packs:
        p["creditos"], p["comprados"] = saldo.get(p["uid"], (0, 0))
    return {"videos": out, "max": MAX_APPROVED, "max_pendentes": MAX_PENDING, "pacotes": packs,
            "pacote_ligado": pix_required(), "pacote_max": PACK_MAX}


def create_pack(vid, qtd, valor, ip):
    """Painel: o Pix de um pacote de `qtd` envios por `valor` reais, para o PC que mandou o vídeo `vid`. Os créditos
    entram quando o Mercado Pago confirmar o pagamento (_settle), não antes."""
    try:
        vid, qtd, valor = int(vid), int(qtd), round(float(valor), 2)
    except (TypeError, ValueError):
        return 400, {"erro": "id, quantidade ou valor inválido"}
    if not 1 <= qtd <= PACK_MAX:
        return 400, {"erro": f"a quantidade vai de 1 a {PACK_MAX}"}
    if not pix_required():
        return 503, {"erro": "o Pix do Mercado Pago está desligado: os envios já são de graça"}
    with relatorios._db_lock:
        r = _db().execute("SELECT uid, nick FROM videos WHERE id=?", (vid,)).fetchone()
    if not r or not r["uid"]:
        return 404, {"erro": "esse vídeo não existe"}
    code, pix = doacao.create(valor, ip, PACK_DESCRIPTION)
    if code != 200:
        return code, pix
    with relatorios._db_lock:
        c = _db()
        c.execute("INSERT INTO video_pacotes (pid, uid, qtd, valor, ts, status, video, nick) VALUES (?,?,?,?,?,?,?,?)",
                  (pix["id"], r["uid"], qtd, pix["valor"], time.time(), "esperando", vid, r["nick"]))
        c.commit()
    return 200, {**pix, "qtd": qtd, "nick": r["nick"]}


def grant_pack(vid, qtd, valor):
    """Painel: um pacote que a pessoa já pagou por fora. Os `qtd` créditos entram agora no PC que mandou o vídeo `vid`
    (servem em qualquer port, um envio cada), e o pacote fica registrado como pago."""
    try:
        vid, qtd, valor = int(vid), int(qtd), round(float(valor), 2)
    except (TypeError, ValueError):
        return 400, {"erro": "id, quantidade ou valor inválido"}
    if not 1 <= qtd <= PACK_MAX:
        return 400, {"erro": f"a quantidade vai de 1 a {PACK_MAX}"}
    if valor < 0:
        return 400, {"erro": "valor inválido"}
    now = time.time()
    with relatorios._db_lock:
        c = _db()
        r = c.execute("SELECT uid, nick FROM videos WHERE id=?", (vid,)).fetchone()
        if not r or not r["uid"]:
            return 404, {"erro": "esse vídeo não existe"}
        pid = "manual-" + hashlib.sha256(f"{vid}:{now}:{os.urandom(8).hex()}".encode()).hexdigest()[:16]
        c.execute("INSERT INTO video_pacotes (pid, uid, qtd, valor, ts, status, pago, video, nick) VALUES (?,?,?,?,?,?,?,?,?)",
                  (pid, r["uid"], qtd, valor, now, "pago", now, vid, r["nick"]))
        c.execute("INSERT INTO video_creditos (uid, saldo, comprados, ts) VALUES (?,?,?,?) "
                  "ON CONFLICT(uid) DO UPDATE SET saldo=saldo+excluded.saldo, comprados=comprados+excluded.comprados, ts=excluded.ts",
                  (r["uid"], qtd, qtd, now))
        c.commit()
        saldo = _balance(c, r["uid"])
    return 200, {"qtd": qtd, "valor": valor, "nick": r["nick"], "creditos": saldo}


def decide(vid, approve):
    """Aprovar (o anterior aprovado do mesmo dono no mesmo port sai e é apagado) ou recusar (o arquivo é apagado)."""
    try:
        vid = int(vid)
    except (TypeError, ValueError):
        return 400, {"erro": "id inválido"}
    with relatorios._db_lock:
        c = _db()
        r = c.execute("SELECT port, uid, status, credito FROM videos WHERE id=?", (vid,)).fetchone()
        if not r or r["status"] != "pendente":
            return 404, {"erro": "esse vídeo não está esperando aprovação"}
        gone = []
        if approve:
            old = c.execute("SELECT id FROM videos WHERE port=? AND uid=? AND status='aprovado'", (r["port"], r["uid"])).fetchall()
            others = c.execute("SELECT COUNT(*) FROM videos WHERE port=? AND status='aprovado' AND uid<>?",
                               (r["port"], r["uid"])).fetchone()[0]
            if 0 < MAX_APPROVED <= others:
                return 409, {"erro": f"o port já tem {MAX_APPROVED} vídeos aprovados de outras pessoas"}
            for o in old:
                c.execute("UPDATE videos SET status='substituido', decided=? WHERE id=?", (time.time(), o["id"]))
                gone.append(o["id"])
            c.execute("UPDATE videos SET status='aprovado', decided=? WHERE id=?", (time.time(), vid))
        else:
            c.execute("UPDATE videos SET status='recusado', decided=? WHERE id=?", (time.time(), vid))
            if r["credito"]:  # pago com crédito de pacote: o crédito volta
                c.execute("UPDATE video_creditos SET saldo=saldo+1, ts=? WHERE uid=?", (time.time(), r["uid"]))
            gone.append(vid)
        c.commit()
    for g in gone:
        for f in (_path(g), _thumb(g)):
            try:
                os.remove(f)
            except OSError:
                pass
    return 200, {"ok": True}


def remove(vid):
    """Tirar do ar um vídeo aprovado (painel): o arquivo é apagado e a vaga do port abre."""
    try:
        vid = int(vid)
    except (TypeError, ValueError):
        return 400, {"erro": "id inválido"}
    with relatorios._db_lock:
        c = _db()
        c.execute("UPDATE videos SET status='removido', decided=? WHERE id=? AND status='aprovado'", (time.time(), vid))
        c.commit()
    for f in (_path(vid), _thumb(vid)):
        try:
            os.remove(f)
        except OSError:
            pass
    return 200, {"ok": True}

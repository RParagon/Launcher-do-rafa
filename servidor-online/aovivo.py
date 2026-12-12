"""
Os ouvintes do /stream (Server-Sent Events), todos numa thread só.

Antes cada launcher aberto segurava uma thread, que acordava uma vez por segundo e a cada pessoa que entrava ou saía:
com 800 launchers eram 800 threads disputando o processador com os pedidos de verdade. Aqui o pedido é aceito como
sempre, e depois do cabeçalho a conexão passa para esta thread (a do pedido termina): ela manda a conta nova no máximo
a cada EVERY segundos, um sinal a cada KEEPALIVE e percebe na hora quem fechou.
"""
import selectors
import socket
import threading
import time
from collections import deque

EVERY = 2.0        # junta as mudanças: uma conta nova no máximo a cada 2 s
KEEPALIVE = 15     # um comentário vazio a cada 15 s: o proxy não fecha e uma conexão morta aparece
STUCK = 20         # não recebe nada há 20 s (rede caída, PC suspenso): sai


class _Client:
    __slots__ = ("sock", "uid", "pending", "stuck_since", "last_write", "sent")

    def __init__(self, sock, uid):
        self.sock, self.uid = sock, uid
        self.pending, self.stuck_since, self.last_write, self.sent = b"", 0.0, 0.0, None


class Broadcaster:
    def __init__(self, snapshot, on_close):
        """snapshot() devolve o JSON de agora; on_close(uid) roda quando uma conexão acaba."""
        self._snapshot, self._on_close = snapshot, on_close
        self._new = deque()
        self._clients = set()
        self._sel = None
        self._start_lock = threading.Lock()
        self._wake_r = self._wake_w = None

    def add(self, sock, uid):
        """Assume a conexão (já com o cabeçalho mandado)."""
        with self._start_lock:
            if self._sel is None:
                self._sel = selectors.DefaultSelector()
                self._wake_r, self._wake_w = socket.socketpair()
                self._wake_r.setblocking(False)
                self._wake_w.setblocking(False)
                self._sel.register(self._wake_r, selectors.EVENT_READ, None)
                threading.Thread(target=self._run, daemon=True, name="aovivo").start()
        sock.setblocking(False)
        self._new.append(_Client(sock, uid))
        try:
            self._wake_w.send(b"x")
        except OSError:
            pass  # já tem aviso na fila

    def _run(self):
        next_tick = time.monotonic() + EVERY
        while True:
            try:
                for key, mask in self._sel.select(max(0.0, next_tick - time.monotonic())):
                    if key.data is None:
                        self._drain_wake()
                    else:
                        self._event(key.data, mask)
                if self._new:
                    self._admit()
                now = time.monotonic()
                if now >= next_tick:
                    next_tick = now + EVERY
                    self._tick(now)
            except Exception as e:
                print(f"aovivo: {e!r}", flush=True)  # nunca para: os outros ouvintes dependem desta thread
                time.sleep(0.5)

    def _drain_wake(self):
        try:
            while self._wake_r.recv(4096):
                pass
        except OSError:
            pass

    def _admit(self):
        data = self._snapshot()
        frame = f"data: {data}\n\n".encode()
        while self._new:
            c = self._new.popleft()
            try:
                self._sel.register(c.sock, selectors.EVENT_READ, c)
            except (OSError, ValueError, KeyError):
                self._close(c)
                continue
            self._clients.add(c)
            c.sent = data
            self._send(c, frame, time.monotonic())

    def _tick(self, now):
        if not self._clients:
            return
        data = self._snapshot()
        frame = f"data: {data}\n\n".encode()
        for c in list(self._clients):
            if c.pending:
                if now - c.stuck_since > STUCK:
                    self._close(c)
                continue  # ainda recebendo a anterior: pega a mais nova na próxima vez
            if c.sent != data:
                c.sent = data
                self._send(c, frame, now)
            elif now - c.last_write >= KEEPALIVE:
                self._send(c, b": ka\n\n", now)

    def _event(self, c, mask):
        if mask & selectors.EVENT_READ:
            try:
                if not c.sock.recv(4096):
                    self._close(c)
                    return
            except (BlockingIOError, InterruptedError):
                pass
            except OSError:
                self._close(c)
                return
        if mask & selectors.EVENT_WRITE and c.pending:
            rest, c.pending = c.pending, b""
            self._send(c, rest, time.monotonic(), resumed=True)

    def _send(self, c, data, now, resumed=False):
        try:
            n = c.sock.send(data)
        except (BlockingIOError, InterruptedError):
            n = 0
        except OSError:
            self._close(c)
            return
        if n:
            c.last_write = now
        if n < len(data):
            c.pending = data[n:]
            if n or not resumed:
                c.stuck_since = now
            if not resumed:
                self._sel.modify(c.sock, selectors.EVENT_READ | selectors.EVENT_WRITE, c)
        elif resumed:
            self._sel.modify(c.sock, selectors.EVENT_READ, c)

    def _close(self, c):
        self._clients.discard(c)
        try:
            self._sel.unregister(c.sock)
        except (KeyError, ValueError, OSError):
            pass
        try:
            c.sock.close()
        except OSError:
            pass
        self._on_close(c.uid)

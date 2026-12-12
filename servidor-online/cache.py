"""
Cache na memória para as contas pesadas do banco (a lista de versões de um port, o resumo do painel, os PCs do mês).

Três idades de uma resposta:
  - nova (até `fresh` segundos): sai direto;
  - passada (até `keep`): sai direto também, e uma conta nova começa em segundo plano, então ninguém espera;
  - velha demais, ou que ainda não existe: um pedido calcula e os outros iguais esperam por ele (uma conta só).
No máximo HEAVY contas ao mesmo tempo: com centenas de launchers abrindo juntos, o resto do servidor (os "estou aqui", o
/stream, o mural) continua respondendo.
"""
import threading
import time

HEAVY = 2
_heavy = threading.BoundedSemaphore(HEAVY)
_refresh_slots = threading.BoundedSemaphore(HEAVY)


class Cache:
    def __init__(self, max_entries=5000):
        self.max_entries = max_entries
        self._data = {}      # chave -> (quando, valor)
        self._locks = {}     # chave -> a trava de quem está calculando
        self._lock = threading.Lock()

    def get(self, key, fresh, keep, fn):
        hit = self._data.get(key)
        age = time.monotonic() - hit[0] if hit else None
        if hit and age < fresh:
            return hit[1]
        with self._lock:
            klock = self._locks.setdefault(key, threading.Lock())
        if hit and age < keep:
            if klock.acquire(blocking=False):  # ninguém está refazendo essa conta: começa (a trava sai na outra thread)
                # Limita também as threads esperando uma conta pesada, não só as contas em execução.
                if not _refresh_slots.acquire(blocking=False):
                    klock.release()
                    return hit[1]
                try:
                    threading.Thread(target=self._refresh, args=(key, klock, fn), daemon=True, name="cache").start()
                except RuntimeError:  # sem thread agora: fica para o próximo pedido
                    _refresh_slots.release()
                    klock.release()
            return hit[1]
        with klock:
            now_hit = self._data.get(key)
            if now_hit and now_hit is not hit:
                return now_hit[1]  # quem chegou antes já calculou
            return self._compute(key, fn)

    def _compute(self, key, fn):
        with _heavy:
            value = fn()
        with self._lock:
            if len(self._data) >= self.max_entries and key not in self._data:
                for old in sorted(self._data, key=lambda k: self._data[k][0])[:max(1, self.max_entries // 10)]:
                    del self._data[old]
                    if old in self._locks and not self._locks[old].locked():
                        del self._locks[old]
            self._data[key] = (time.monotonic(), value)
        return value

    def _refresh(self, key, klock, fn):
        try:
            self._compute(key, fn)
        except Exception as e:  # fica a resposta passada; o próximo pedido tenta de novo
            print(f"cache: não deu para refazer {key} ({e})", flush=True)
        finally:
            klock.release()
            _refresh_slots.release()

    def clear(self):
        with self._lock:
            self._data.clear()

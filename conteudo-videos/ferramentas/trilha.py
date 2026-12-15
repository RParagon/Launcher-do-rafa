"""Trilha original gerada por síntese (sem samples de terceiros): pad, baixo, arpejo, kick e hats.

uso: python trilha.py <saida.wav> <segundos> <bpm> <tom> <clima>
  tom: nota MIDI da tônica (ex.: 45 = Lá)
  clima: "pulso" (boletim, dados), "calmo" (mural), "tenso" (crash), "epico" (árvore)
"""
import sys
import numpy as np
from scipy.signal import butter, sosfilt

SR = 48000


def midi_hz(n):
    return 440.0 * 2 ** ((n - 69) / 12)


def lp(x, fc, order=2):
    return sosfilt(butter(order, min(fc, SR * 0.45) / (SR / 2), "low", output="sos"), x)


def hp(x, fc, order=2):
    return sosfilt(butter(order, fc / (SR / 2), "high", output="sos"), x)


def env_adsr(n, a, d, s, r):
    a, d, r = int(a * SR), int(d * SR), int(r * SR)
    e = np.full(n, s, dtype=np.float64)
    a = min(a, n)
    e[:a] = np.linspace(0, 1, a, endpoint=False)
    dd = min(d, max(0, n - a))
    e[a:a + dd] = np.linspace(1, s, dd, endpoint=False)
    rr = min(r, n)
    e[n - rr:] *= np.linspace(1, 0, rr)
    return e


def saw(f, n, phase=0.0):
    t = np.arange(n) / SR
    return 2 * ((t * f + phase) % 1.0) - 1


def pad_chord(notes, n, rng):
    out = np.zeros((n, 2))
    for k, m in enumerate(notes):
        for det in (-0.09, 0.0, 0.08):
            f = midi_hz(m + det * 0.1) * (1 + det * 0.004)
            s = saw(f, n, rng.random())
            pan = 0.5 + 0.35 * np.sin(k * 1.7 + det * 10)
            out[:, 0] += s * (1 - pan)
            out[:, 1] += s * pan
    out /= len(notes) * 3
    return out


def main():
    out_path, secs, bpm, root, mood = sys.argv[1], float(sys.argv[2]), float(sys.argv[3]), int(sys.argv[4]), sys.argv[5]
    rng = np.random.default_rng(7)
    n = int(secs * SR)
    mix = np.zeros((n, 2))
    beat = 60.0 / bpm
    bar = beat * 4
    # progressões (graus relativos à tônica, menor natural)
    progs = {
        "pulso": [[0, 3, 7, 10], [-4, 0, 3, 7], [-2, 2, 5, 9], [-5, -1, 2, 7]],
        "calmo": [[0, 4, 7, 11], [-3, 0, 4, 7], [-7, -3, 0, 4], [-5, -1, 2, 7]],
        "tenso": [[0, 3, 7, 10], [0, 3, 6, 10], [-4, 0, 3, 7], [-2, 1, 5, 8]],
        "epico": [[0, 3, 7, 12], [-4, 0, 3, 8], [-2, 2, 5, 10], [-5, -1, 2, 7]],
    }[mood]
    nbars = int(np.ceil(secs / bar))
    # ---- pad
    for b in range(nbars):
        ch = progs[b % len(progs)]
        st = int(b * bar * SR)
        ln = min(int(bar * SR * 1.15), n - st)
        if ln <= 0:
            break
        p = pad_chord([root + 12 + c for c in ch], ln, rng)
        e = env_adsr(ln, bar * 0.35, 0.2, 0.85, bar * 0.3)[:, None]
        mix[st:st + ln] += p * e * 0.22
    # filtro do pad abrindo com o tempo
    w = (np.clip(np.arange(n) / (n * 0.6), 0, 1) ** 1.5)[:, None]
    dark = lp(mix.T, 650).T
    bright = lp(mix.T, 2600).T
    mix = dark * (1 - w) + bright * w
    # ---- baixo (oitavas em colcheias)
    t8 = beat / 2
    intro = bar * (2 if mood != "calmo" else 1)
    bass = np.zeros(n)
    for i in range(int(secs / t8)):
        t0 = i * t8
        if t0 < intro:
            continue
        b = int(t0 / bar)
        m = root - 12 + progs[b % len(progs)][0]
        if mood == "calmo" and i % 2:
            continue
        st, ln = int(t0 * SR), int(t8 * 0.9 * SR)
        ln = min(ln, n - st)
        tt = np.arange(ln) / SR
        s = np.sin(2 * np.pi * midi_hz(m + (12 if (i % 4 == 3 and mood == "pulso") else 0)) * tt)
        s += 0.3 * np.sign(s) * np.abs(s) ** 0.5
        s *= np.minimum(1, tt / 0.004)
        bass[st:st + ln] += s * env_adsr(ln, 0.005, 0.08, 0.6, 0.04) * 0.32
    bass = lp(bass, 420)
    mix += bass[:, None]
    # ---- arpejo (pluck)
    arp = np.zeros((n, 2))
    t16 = beat / 4 if mood in ("pulso", "tenso") else beat / 2
    pattern = [0, 2, 1, 3, 2, 1, 3, 2]
    for i in range(int(secs / t16)):
        t0 = i * t16
        if t0 < bar * (1 if mood == "calmo" else 4):
            continue
        b = int(t0 / bar)
        ch = progs[b % len(progs)]
        m = root + 24 + ch[pattern[i % 8] % len(ch)]
        st, ln = int(t0 * SR), int(0.35 * SR)
        ln = min(ln, n - st)
        tt = np.arange(ln) / SR
        s = (np.sin(2 * np.pi * midi_hz(m) * tt) + 0.35 * np.sin(4 * np.pi * midi_hz(m) * tt)) * np.exp(-tt * 11) * np.minimum(1, tt / 0.003) * np.linspace(1, 0, ln) ** 0.3
        pan = 0.5 + 0.3 * np.sin(i * 0.9)
        arp[st:st + ln, 0] += s * (1 - pan) * 0.10
        arp[st:st + ln, 1] += s * pan * 0.10
    # eco simples
    d = int(beat * 0.75 * SR)
    arp[d:, 0] += arp[:-d, 1] * 0.35
    arp[d:, 1] += arp[:-d, 0] * 0.35
    mix += arp
    # ---- bateria
    if mood != "calmo":
        kick = np.zeros(n)
        hat = np.zeros(n)
        for i in range(int(secs / beat)):
            t0 = i * beat
            if t0 < intro:
                continue
            st = int(t0 * SR)
            ln = min(int(0.4 * SR), n - st)
            tt = np.arange(ln) / SR
            f = 48 + 90 * np.exp(-tt * 30)
            k = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt * 9) * np.minimum(1, tt / 0.002) * np.linspace(1, 0, ln) ** 0.5
            if mood == "epico" or i % 2 == 0 or mood == "pulso":
                kick[st:st + ln] += k * 0.55
            # hat no contratempo
            ht = int((t0 + beat / 2) * SR)
            hl = min(int(0.06 * SR), n - ht)
            if hl > 0:
                hat[ht:ht + hl] += rng.standard_normal(hl) * np.exp(-np.arange(hl) / SR * 70) * 0.06
        hat = hp(hat, 7000)
        mix += kick[:, None] + hat[:, None]
        # sidechain no pad/arpejo pelo kick
        sc = np.ones(n)
        for i in range(int(secs / beat)):
            st = int(i * beat * SR)
            ln = min(int(beat * 0.6 * SR), n - st)
            if ln > 0 and i * beat >= intro:
                tt2 = np.arange(ln) / SR
                sc[st:st + ln] = 1 - 0.35 * np.exp(-tt2 * 7) * np.minimum(1, tt2 / 0.012)
        mix *= sc[:, None]
    # ---- reverb curto (somas de atrasos)
    rv = np.zeros_like(mix)
    for dl, g in ((0.029, 0.32), (0.041, 0.27), (0.067, 0.22), (0.089, 0.18), (0.131, 0.12)):
        k = int(dl * SR)
        rv[k:, 0] += mix[:-k, 1] * g
        rv[k:, 1] += mix[:-k, 0] * g
    mix += lp(rv.T, 3500).T * 0.6
    # fade in/out e normalização
    fi, fo = int(1.2 * SR), int(2.5 * SR)
    mix[:fi] *= np.linspace(0, 1, fi)[:, None]
    mix[-fo:] *= np.linspace(1, 0, fo)[:, None]
    mix = np.tanh(mix * 1.2)
    mix /= np.max(np.abs(mix)) + 1e-9
    mix *= 0.89
    from scipy.io import wavfile
    wavfile.write(out_path, SR, (mix * 32767).astype(np.int16))


if __name__ == "__main__":
    main()

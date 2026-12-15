"""Tira dos JSON do painel (dados/*.json, baixados do servidor-online) os números que aparecem nos vídeos.

Saída: estudio/src/dados/painel.json. Nada aqui é digitado à mão: se os dados mudarem, rode de novo.
"""
import collections
import datetime
import json
import os
import re

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.dirname(AQUI)
D = os.path.join(RAIZ, "dados")


def carrega(n):
    return json.load(open(os.path.join(D, n + ".json"), encoding="utf-8"))


r = carrega("resumo")
b = carrega("boletim")
mural = carrega("mural")["mensagens"]
videos = carrega("videos")["videos"]
N = r["port_names"]

# ---- boletim (24 h)
emb = b["mensagem"]["embeds"][0]
num = lambda s: int(s.replace(".", ""))
desc = emb["description"]
pcs24 = num(re.search(r"\*\*([\d.]+)\*\* PCs", desc).group(1))
partidas24 = num(re.search(r"\*\*([\d.]+)\*\* partidas", desc).group(1))
horas24 = num(re.search(r"\*\*([\d.]+)\*\* horas", desc).group(1))
pico_on = num(re.search(r"Pico de \*\*([\d.]+)\*\* online", desc).group(1))
pico_jog = num(re.search(r"de \*\*([\d.]+)\*\* jogando", desc).group(1))
ports24 = []
placas24 = []
for f in emb["fields"]:
    v = f["value"]
    if f["name"].startswith("Placas"):
        for m in re.finditer(r"\*\*(.+?)\*\* · (\d+) PCs · ~(\d+) FPS", v):
            placas24.append({"gpu": m.group(1), "pcs": int(m.group(2)), "fps": int(m.group(3))})
        continue
    m = re.search(r"\*\*(\d+)%\*\* das partidas.*?\n(\d+) PCs · (\d+) partidas", v, re.S)
    fps = re.search(r"~\*\*(\d+) FPS", v)
    if m:
        ports24.append({"port": f["name"], "semCair": int(m.group(1)), "pcs": int(m.group(2)), "partidas": int(m.group(3)),
                        "fps": int(fps.group(1)) if fps else None})
ports24.sort(key=lambda x: -x["pcs"])

# ---- 30 dias
tot = r["totals"]
diario = [{"dia": d["day"], "pcs": d["pcs"], "partidas": d["sessions"]} for d in r["daily"]]
hoje = datetime.date.fromtimestamp(r["generated"]).isoformat()
diario = [d for d in diario if d["dia"] != hoje]  # o dia de hoje ainda está pela metade


def placa(key, minimo=15):
    rows = [c for c in r["compat"] if c["gpu_key"] == key and c["pcs"] >= minimo and c["fps"]]
    rows.sort(key=lambda c: -c["fps"])
    return {
        "partidas": sum(c["sessions"] for c in r["compat"] if c["gpu_key"] == key),
        "ports": [{"port": N.get(c["port"], c["port"]), "chave": c["port"], "fps": c["fps"], "fpsBaixo": c["fps_low"],
                   "pcs": c["pcs"], "minutos": c["minutes"]} for c in rows],
    }


# ---- erros com causa conhecida
NOMES = {"comando_invalido": "Comando recusado pela placa", "arquivos_jogo": "Arquivos do jogo", "driver_caiu": "Driver de vídeo parou",
         "driver_amd_shader": "Shader do driver AMD", "sem_memoria": "Sem memória", "tamanho_imagem": "Tamanho da imagem",
         "larp_fg": "Geração de quadros", "placa_sem_barreiras": "Placa sem recurso"}
conhecidos = collections.Counter()
for e in r["errors"]:
    if e.get("known"):
        conhecidos[e["known"]] += e["count"]
total_erros = sum(e["count"] for e in r["errors"])
oom = max((e for e in r["errors"] if e.get("known") == "sem_memoria" and "oldwolf" in e["ports"]), key=lambda e: e["count"])
fechou = collections.Counter()
for p in r["closed_early_by_port"].values():
    for k, v in p["reasons"].items():
        fechou[k] += v

# ---- mural
def msg(i):
    m = next(x for x in mural if x["id"] == i)
    return {"id": i, "nick": m["nick"], "msg": m["msg"], "data": datetime.date.fromtimestamp(m["ts"]).strftime("%d/%m"),
            "reacoes": sum(m["reacoes"].values())}


parede = [msg(x["id"]) for x in sorted(mural, key=lambda x: -sum(x["reacoes"].values())) if not x["hidden"]][:40]

# ---- vídeos dos jogadores (créditos)
vid = {str(v["id"]): {"nick": v["nick"], "placa": v["specs"].get("Placa", "").replace("NVIDIA GeForce ", "").replace("AMD Radeon ", ""),
                      "port": v["specs"].get("Port", ""), "fps": v["specs"].get("FPS médio")} for v in videos}

out = {
    "geradoEm": hoje,
    "boletim": {"pcs": pcs24, "partidas": partidas24, "horas": horas24, "picoOnline": pico_on, "picoJogando": pico_jog,
                "ports": ports24[:6], "placas": placas24},
    "mes": {"pcs": tot["pcs"], "partidas": tot["sessions"], "semCair": round(100 * tot["ok"] / tot["sessions"]), "diario": diario},
    "rtx4060": placa("rtx 4060"),
    "rtx3060": placa("rtx 3060"),
    "erros": {"conhecidos": [{"chave": k, "nome": NOMES.get(k, k), "n": v} for k, v in conhecidos.most_common(5)],
              "pctConhecido": round(100 * sum(conhecidos.values()) / total_erros),
              "oom": {"linha": oom["message"], "n": oom["count"], "pcs": oom["pcs"]},
              "fechouCedo": [{"motivo": k, "n": v} for k, v in fechou.most_common()]},
    "mural": {"total": len(mural), "manoChorao": msg(101), "tasca": msg(8), "allan": msg(2), "parede": parede},
    "videos": vid,
    "nPorts": len(r["port_names"]),
    "portNomes": list(r["port_names"].values()),
}
json.dump(out, open(os.path.join(RAIZ, "estudio", "src", "dados", "painel.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps({k: out[k] for k in ("boletim", "mes")}, ensure_ascii=False)[:900])
print(out["erros"])
print([(p["port"], p["fps"]) for p in out["rtx4060"]["ports"][:4]], out["rtx4060"]["partidas"])

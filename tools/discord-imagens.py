# Gera docs/discord-imagens/: uma imagem 1024x1024 por port, com o nome do asset do Discord (Rich Presence > Art Assets).
# Uso: python tools/discord-imagens.py <raiz do repositório>. Port novo: entra sozinho pelo site/data/ports.json.
import json, sys, math, re, glob, os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
R = sys.argv[1]; OUT = R + "/docs/discord-imagens"
ports = json.load(open(R + "/site/data/ports.json"))
extra = [("jaxenv","jaxe NVIDIA","#76B900","nvidia"),("belobug","Belobug","#3DDC84","amd"),("sandbar","SandBar","#E9C46A","nvidia")]
items = [(p["key"], p["name"].split(" · ")[0], p["color"], p["vendor"]) for p in ports] + extra
FONT = R + "/LauncherDoRafa/Assets/Fonts/BebasNeue-Regular.ttf"
S = 1024
def hexc(h): h=h.lstrip('#'); return tuple(int(h[i:i+2],16) for i in (0,2,4))
VEND = {"nvidia":"NVIDIA","amd":"AMD","both":"NVIDIA · AMD","linux":"LINUX"}
def lines_for(name):
    w = name.upper().replace("-TURING"," TURING").split()
    if len(w) == 1: return [w[0]]
    # equilibra em 2 linhas (3 se muito longo)
    best=None
    for i in range(1,len(w)):
        a=" ".join(w[:i]); b=" ".join(w[i:]); m=max(len(a),len(b))
        if best is None or m<best[0]: best=(m,[a,b])
    return best[1]
# a mesma regra do launcher (MainWindow.PortPage.cs: PortArtOrder, PortArtFile e PortCardArtFile)
src = open(R + "/LauncherDoRafa/MainWindow.PortPage.cs", encoding="utf-8").read()
order_src = re.search(r"PortArtOrder = \[(.*?)\];", src, re.S).group(1)
count = int(re.search(r"PortArtCount = (\d+)", src).group(1))
consts = {}
for f in glob.glob(R + "/LauncherDoRafa/*.cs"):
    cls = os.path.basename(f)[:-3]
    for m in re.finditer(r'const string (\w+) = "([^"]+)"', open(f, encoding="utf-8").read()):
        consts[cls + "." + m.group(1)] = m.group(2)
    for m in re.finditer(r'const string (\w+) = "([^"]+)", (\w+) = "([^"]+)"', open(f, encoding="utf-8").read()):
        consts[cls + "." + m.group(3)] = m.group(4)
order = [consts[t] if not t.startswith('"') else t.strip('"') for t in (x.strip() for x in order_src.split(",")) if t]
DONNIE = {"donnie", "donnieamd", "donniealpha", "donniealphaamd"}
def art_file(key):
    if key in ("donniealpha", "donniealphaamd"): return "donnie-capa.jpg"
    if key in DONNIE: return "donnie-capa.jpg"
    rest = [k for k in order if k not in DONNIE and k != "nvidia"]
    if key == "nvidia": i = 0
    elif key in rest: i = rest.index(key) + 1
    else:
        h = 0
        for ch in key: h = (h * 31 + ord(ch)) & 0x7FFFFFFF
        i = 1 + h % (count - 1)
    return "art/p%02d.jpg" % (i % count + 1)
def cover(im):
    w, h = im.size; s = min(w, h)
    return im.crop(((w - s) // 2, (h - s) // 2, (w - s) // 2 + s, (h - s) // 2 + s)).resize((S, S), Image.LANCZOS)
def make(key,name,color,vendor):
    c = hexc(color)
    img = cover(Image.open(R + "/LauncherDoRafa/Assets/" + art_file(key)).convert("RGB"))
    # escurece de baixo para cima, para o nome aparecer
    shade = Image.new("L", (1, S))
    for y in range(S): shade.putpixel((0, y), int(235 * max(0, (y - S * 0.30) / (S * 0.70)) ** 1.3))
    img = Image.composite(Image.new("RGB", (S, S), (10, 6, 18)), img, shade.resize((S, S)))
    d = ImageDraw.Draw(img)
    # moldura arredondada na cor
    d.rounded_rectangle((28,28,S-28,S-28), radius=120, outline=c, width=14)
    # a arte do Donnie já traz o logo escrito: só o selo, com o que diferencia cada um
    ls = [] if key in DONNIE else lines_for(name)
    if key in DONNIE: vendor = ("ALPHA · " if "alpha" in key else "") + ("AMD" if key.endswith("amd") else "NVIDIA")
    # tamanho da fonte para caber em 820 px de largura
    size = 230 if len(ls)==1 else 170
    while ls:
        f = ImageFont.truetype(FONT, size)
        wmax = max(d.textbbox((0,0),l,font=f)[2] for l in ls)
        if wmax <= 860 or size < 90: break
        size -= 8
    lh = int(size*0.92)
    total = lh*len(ls)
    y = S - 250 - total
    for l in ls:
        bb = d.textbbox((0,0),l,font=f); w = bb[2]-bb[0]
        x = (S-w)//2 - bb[0]
        d.text((x+6,y+8-bb[1]), l, font=f, fill=(0,0,0))
        d.text((x,y-bb[1]), l, font=f, fill=(255,255,255))
        y += lh
    # selo do fabricante embaixo, à esquerda do centro (o canto direito fica para o logo pequeno do Discord)
    vf = ImageFont.truetype(FONT, 80); t = VEND.get(vendor, vendor)
    bb = d.textbbox((0,0),t,font=vf); w = bb[2]-bb[0]
    x = (S-w)//2 - bb[0]; yb = S-200
    d.rounded_rectangle((x-36, yb-14, x+w+36, yb+(bb[3]-bb[1])+30), radius=40, fill=c)
    d.text((x, yb-bb[1]+2), t, font=vf, fill=(14,9,24))
    img.save(f"{OUT}/{key}.jpg", quality=90, optimize=True, progressive=True)
for it in items: make(*it)
Image.open(R+"/LauncherDoRafa/Assets/icon.png").convert("RGBA").resize((1024,1024), Image.LANCZOS).save(OUT+"/logo.png", optimize=True)
print(len(items)+1, "imagens")

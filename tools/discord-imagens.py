# Gera docs/discord-imagens/: uma imagem 1024x1024 por port, com o nome do asset do Discord (Rich Presence > Art Assets).
# Uso: python tools/discord-imagens.py <raiz do repositório>. Port novo: entra sozinho pelo site/data/ports.json.
import json, sys, math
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
def make(key,name,color,vendor):
    c = hexc(color)
    img = Image.new("RGB",(S,S),(14,9,24))
    # brilho radial da cor do port
    glow = Image.new("RGB",(S,S),(0,0,0)); g = ImageDraw.Draw(glow)
    g.ellipse((-200,-260,S+200,S-60), fill=tuple(int(v*0.55) for v in c))
    glow = glow.filter(ImageFilter.GaussianBlur(170))
    img = Image.blend(img, Image.eval(glow, lambda v: v), 0.0)
    img = Image.fromarray if False else img
    from PIL import ImageChops
    img = ImageChops.add(img, glow)
    d = ImageDraw.Draw(img)
    # moldura arredondada na cor
    d.rounded_rectangle((28,28,S-28,S-28), radius=120, outline=c, width=14)
    ls = lines_for(name)
    # tamanho da fonte para caber em 820 px de largura
    size = 420 if len(ls)==1 else 300
    while True:
        f = ImageFont.truetype(FONT, size)
        wmax = max(d.textbbox((0,0),l,font=f)[2] for l in ls)
        if wmax <= 820 or size < 90: break
        size -= 8
    lh = int(size*0.92)
    total = lh*len(ls)
    y = (S-total)//2 - 40
    for l in ls:
        bb = d.textbbox((0,0),l,font=f); w = bb[2]-bb[0]
        x = (S-w)//2 - bb[0]
        d.text((x+6,y+8-bb[1]), l, font=f, fill=(0,0,0))
        d.text((x,y-bb[1]), l, font=f, fill=(255,255,255))
        y += lh
    # selo do fabricante embaixo, à esquerda do centro (o canto direito fica para o logo pequeno do Discord)
    vf = ImageFont.truetype(FONT, 96); t = VEND.get(vendor, vendor.upper())
    bb = d.textbbox((0,0),t,font=vf); w = bb[2]-bb[0]
    x = (S-w)//2 - bb[0]; yb = S-230
    d.rounded_rectangle((x-36, yb-14, x+w+36, yb+(bb[3]-bb[1])+30), radius=40, fill=c)
    d.text((x, yb-bb[1]+2), t, font=vf, fill=(14,9,24))
    img.save(f"{OUT}/{key}.png", optimize=True)
for it in items: make(*it)
Image.open(R+"/LauncherDoRafa/Assets/icon.png").convert("RGBA").resize((1024,1024), Image.LANCZOS).save(OUT+"/logo.png", optimize=True)
print(len(items)+1, "imagens")

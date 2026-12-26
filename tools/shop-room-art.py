"""What stands around the computer at Tony's (LAB "shoppc", PcRoomShop.cs): the tiled wall, the counter's laminate, the menu
board, pizza boxes, order slips, the tip cup. All drawn here; every name is the game's own.
python tools/shop-room-art.py -> Resources/Devices/PcRoom/shopwall.png, shopcounter.png (both repeat in U and V), shop.png (an atlas; pixel places are repeated in PcRoomShop.cs)"""
import os, sys, math, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "PSXRacing", "Resources", "Devices", "PcRoom")
rng = np.random.default_rng(1451)
def font(n, s): return ImageFont.truetype(os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", n), s)
AR, AB, ARI, HAND, SER = "arial.ttf", "arialbd.ttf", "arialbi.ttf", "segoepr.ttf", "georgiab.ttf"
def cloud(n, cells, seed):
    """Soft noise that wraps on both axes, 0..1."""
    r = np.random.default_rng(seed); g = r.random((cells, cells)); t = np.arange(n) * cells / n; i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells; i %= cells
    a = g[np.ix_(i, i)]; b = g[np.ix_(i, j)]; c = g[np.ix_(j, i)]; d = g[np.ix_(j, j)]; fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy
def save(a, name): Image.fromarray(np.clip(a, 0, 255).astype("uint8")).save(os.path.join(out, name)); print(name)

# ---- the wall: 8 x 8 glazed tiles on 1024 (a tile is 150 mm), each joint half on both sides of the edge ----
N, C = 1024, 8; T = N // C; y, x = np.mgrid[0:N, 0:N]
cx, cy = ((x + T // 2) // T) % C, ((y + T // 2) // T) % C; u, v = ((x + T // 2) % T) / T, ((y + T // 2) % T) / T
edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v)) * T
tone = np.random.default_rng(7).normal(0, 1, (C, C)); base = np.array([226, 219, 200.0]) + tone[cy, cx][..., None] * np.array([3.4, 3.6, 4.4])
row = cy == 5; base = np.where(row[..., None], np.array([158, 40, 34.0]) + tone[cy, cx][..., None] * 5, base)   # one red course, as pizza shops have it
gl = cloud(N, 6, 3) * .6 + cloud(N, 11, 4) * .4
shade = 1 + (.5 - v) * .035 + (gl - .5) * .055 + rng.standard_normal((N, N)) * .006
bev = np.clip((edge - 2.2) / 4.0, 0, 1); hi = np.exp(-((edge - 5.0) / 1.6) ** 2)
img = base * (shade * (.80 + .20 * bev))[..., None] + (hi * np.where((v < .5) | (u < .5), 9, -7))[..., None]
gr = np.clip(1 - (edge - 1.6) / 1.1, 0, 1); dirt = cloud(N, 7, 9) * .7 + cloud(N, 23, 10) * .3
grout = np.array([150, 140, 122.0]) * (.78 + .36 * dirt)[..., None] + rng.standard_normal((N, N, 1)) * 5
img = img * (1 - gr[..., None]) + grout * gr[..., None]
stain = np.clip(cloud(N, 4, 21) * 1.2 - .62, 0, 1) * np.clip(1.5 - edge / 26, .35, 1); img *= 1 - stain[..., None] * np.array([.06, .08, .12])
save(img, "shopwall.png")

# ---- the counter: speckled laminate, worn ----
n = 512; a = np.ones((n, n, 3)) * np.array([176, 170, 158.0]); a *= (1 + (cloud(n, 5, 31) - .5) * .07 + rng.standard_normal((n, n)) * .012)[..., None]
im = Image.fromarray(np.clip(np.tile(a, (3, 3, 1)), 0, 255).astype("uint8")); d = ImageDraw.Draw(im); r = np.random.default_rng(12)
for c, k in (((92, 88, 82), 1500), ((216, 212, 202), 1200), ((150, 56, 46), 420)):
    for _ in range(k):
        px, py, s, e = r.random() * n, r.random() * n, r.uniform(.6, 1.9), r.uniform(.6, 1.6)
        for i in range(3):
            for j in range(3): d.ellipse((px + i * n - s, py + j * n - s * e, px + i * n + s, py + j * n + s * e), fill=c)
im = im.filter(ImageFilter.GaussianBlur(.5)).crop((n, n, 2 * n, 2 * n)); a = np.asarray(im).astype(float)
for k in range(26):   # fine scratches, wrapped
    px, py, t, l = r.random() * n, r.random() * n, r.random() * 6.28, r.uniform(20, 90); s = np.arange(0, l, .5); a[(py + np.sin(t) * s).astype(int) % n, (px + np.cos(t) * s).astype(int) % n] += r.choice([-14, 12])
save(a, "shopcounter.png")

# ---- the atlas, 1024 x 1024 ----
sheet = Image.new("RGB", (1024, 1024), (120, 112, 98))
def text(d, xy, s, f, fill, anchor="la"): d.text(xy, s, font=f, fill=fill, anchor=anchor)
def worn(im, amount, seed):
    a = np.asarray(im).astype(float); h, w = a.shape[:2]; r = np.random.default_rng(seed)
    k = np.asarray(Image.fromarray((r.random((h // 40 + 2, w // 40 + 2)) * 255).astype("uint8")).resize((w, h), Image.BICUBIC)) / 255.
    yy, xx = np.mgrid[0:h, 0:w]; e = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
    return Image.fromarray(np.clip(a * (1 - .07 * amount * k + r.standard_normal((h, w)) * .012 - .18 * amount * np.exp(-e / 6.))[..., None], 0, 255).astype("uint8"))
RED, CREAM, DARK = (170, 34, 28), (240, 231, 208), (38, 30, 26)
def slice_(d, cx, cy, s):
    d.polygon([(cx - s * .62, cy - s * .55), (cx + s * .62, cy - s * .55), (cx, cy + s)], fill=(232, 176, 74)); d.pieslice((cx - s * .72, cy - s * .86, cx + s * .72, cy - s * .30), 180, 360, fill=(188, 116, 50)); d.rounded_rectangle((cx - s * .72, cy - s * .70, cx + s * .72, cy - s * .48), s * .1, fill=(188, 116, 50))
    for px, py, q in ((-.24, -.22, .16), (.24, -.16, .16), (0, .22, .15), (.02, -.36, .09)): d.ellipse((cx + px * s - q * s, cy + py * s - q * s, cx + px * s + q * s, cy + py * s + q * s), fill=(176, 44, 30))
# the menu, 512 x 736: a plastic board, white letters pressed in
m = Image.new("RGB", (512, 736), (24, 24, 27)); d = ImageDraw.Draw(m)
for yy in range(150, 700, 6): d.line((22, yy, 490, yy), fill=(17, 17, 19), width=2)
d.rectangle((0, 0, 511, 735), outline=(150, 146, 138), width=12); d.rectangle((12, 12, 499, 128), fill=RED); slice_(d, 70, 66, 42)
text(d, (300, 54), "TONY'S", font(ARI, 62), CREAM, "mm"); text(d, (300, 102), "SLICE HOUSE", font(AB, 26), CREAM, "mm")
rows = [("SLICE", "1.50"), ("PEPPERONI SLICE", "1.75"), ("", ""), ("LARGE CHEESE", "8.99"), ("PEPPERONI", "10.49"), ("SAUSAGE + PEPPER", "11.49"), ("THE WORKS", "13.99"), ("", ""), ("2 LITER", "1.99"), ("GARLIC KNOTS", "2.49")]
yy = 160
for a_, b_ in rows:
    if a_: text(d, (34, yy), a_, font(AB, 32), (236, 232, 220)); text(d, (478, yy), b_, font(AB, 32), (240, 200, 92), "ra")
    yy += 50 if a_ else 20
text(d, (256, 690), "WE DELIVER TILL WE DROP", font(AB, 24), (240, 200, 92), "mm"); sheet.paste(worn(m, .5, 1), (0, 0))
# the box's lid, 512 x 512
b = Image.new("RGB", (512, 512), (226, 216, 194)); d = ImageDraw.Draw(b); d.rectangle((14, 14, 497, 497), outline=RED, width=7); d.rectangle((28, 28, 483, 483), outline=RED, width=2)
text(d, (256, 118), "TONY'S", font(ARI, 104), RED, "mm"); text(d, (256, 186), "SLICE HOUSE", font(AB, 34), (40, 92, 52), "mm"); slice_(d, 256, 316, 86); text(d, (256, 446), "HOT.  FAST.  MOSTLY ROUND.", font(AB, 24), RED, "mm")
b = worn(b, 1, 2); d = ImageDraw.Draw(b, "RGBA")
for px, py, q, al in ((392, 92, 34, 46), (420, 118, 20, 40), (96, 402, 42, 36), (130, 372, 18, 30)): d.ellipse((px - q, py - q * .8, px + q, py + q * .8), fill=(140, 96, 40, al))
sheet.paste(b, (512, 0))
# its front edge, 512 x 64: lid over tray
e = Image.new("RGB", (512, 64), (214, 203, 178)); d = ImageDraw.Draw(e); d.rectangle((0, 0, 511, 6), fill=(232, 223, 202)); d.line((0, 38, 511, 38), fill=(120, 104, 78), width=3); d.rectangle((0, 41, 511, 63), fill=(200, 188, 160))
text(d, (256, 22), "TONY'S  -  TONY'S  -  TONY'S", font(AB, 24), RED, "mm"); d.rectangle((0, 0, 5, 63), fill=(180, 166, 136)); d.rectangle((506, 0, 511, 63), fill=(180, 166, 136)); sheet.paste(worn(e, .6, 3), (512, 512))
# the tip cup's paper, 512 x 160, goes round
c = Image.new("RGB", (512, 160), CREAM); d = ImageDraw.Draw(c)
for i in range(16): d.rectangle((i * 32, 0, i * 32 + 15, 159), fill=RED)
for k in (0, 1): d.rounded_rectangle((44 + k * 256, 34, 212 + k * 256, 122), 8, fill=(246, 242, 230)); text(d, (128 + k * 256, 78), "TIPS", font(HAND, 54), (28, 34, 78), "mm")
sheet.paste(c, (512, 576))
# a card on the wall, 512 x 288
k = Image.new("RGB", (512, 288), (236, 226, 190)); d = ImageDraw.Draw(k); d.rectangle((0, 0, 511, 56), fill=(28, 74, 48)); text(d, (256, 28), "DRIVERS", font(AB, 40), CREAM, "mm")
for i, s in enumerate(("1. READ THE TICKET", "2. LOOK AT THE MAP", "3. PRINT IT", "4. DON'T DROP IT", "5. SMILE")): text(d, (34, 72 + i * 41), s, font(AB, 31), DARK)
sheet.paste(worn(k, .8, 4), (512, 736))
# four slips off the pad, 128 x 288 each
for i, (no, lines) in enumerate((("0412", ("2 lg", "1 pep", "1 plain", "2 liter")), ("0413", ("1 works", "no onion", "!!", "")), ("0414", ("3 lg", "extra", "sauce", "party")), ("0415", ("1 pep", "+ knots", "call", "back")))):
    s = Image.new("RGB", (128, 288), (246, 240, 214) if i % 2 else (238, 232, 236)); d = ImageDraw.Draw(s); text(d, (64, 22), "ORDER", font(AB, 19), (60, 74, 120), "mm"); text(d, (64, 44), "No. " + no, font(AB, 17), RED, "mm")
    for yy in range(66, 280, 30): d.line((8, yy, 120, yy), fill=(150, 166, 200), width=1)
    for j, w in enumerate(lines): text(d, (14, 72 + j * 44), w, font(HAND, 23), (30, 36, 92))
    d.line((14, 262, 112, 256), fill=(30, 36, 92), width=2); sheet.paste(worn(s, .9, 10 + i), (i * 128, 736))
sheet.save(os.path.join(out, "shop.png")); print("shop.png")

"""The letters, the discs in their cases and the road atlas on the desk of the home computer (LAB "deskset", PcRoom.cs).
All drawn here; every sender is the game's own. python tools/desk-papers.py -> Resources/Devices/PcRoom/papers.png
Pixel places are repeated in PcRoom.cs (Px2). 2048 x 1024."""
import os, sys, math, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "PSXRacing", "Resources", "Devices", "PcRoom")
rng = np.random.default_rng(144)
def font(n, s): return ImageFont.truetype(os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", n), s)
AR, AB, ARI, HAND, SER = "arial.ttf", "arialbd.ttf", "arialbi.ttf", "segoepr.ttf", "georgiab.ttf"
sheet = Image.new("RGB", (2048, 1024), (120, 116, 108))
def put(im, x, y): sheet.paste(im, (x, y))
def worn(im, amount=1.0, seed=0):
    """A little gray along the edges, clouds in the paper, a fold or two."""
    a = np.asarray(im).astype(float); h, w = a.shape[:2]; r = np.random.default_rng(seed)
    n = np.asarray(Image.fromarray((r.random((h // 24 + 2, w // 24 + 2)) * 255).astype("uint8")).resize((w, h), Image.BICUBIC)) / 255.0
    f = r.standard_normal((h, w)) * .010
    y, x = np.mgrid[0:h, 0:w]; e = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y))
    k = 1 - .055 * amount * (n - .3) + f - .16 * amount * np.exp(-e / 5.0)
    return Image.fromarray(np.clip(a * k[..., None], 0, 255).astype("uint8"))
def text(d, xy, s, f, fill, anchor="la"): d.text(xy, s, font=f, fill=fill, anchor=anchor)
def stamp(im, x, y, w=62, h=74, tone=(36, 62, 118)):
    s = Image.new("RGB", (w, h), (243, 240, 230)); d = ImageDraw.Draw(s)
    d.rectangle((6, 6, w - 7, h - 7), fill=tone); d.polygon([(6, h - 26), (w * .38, h * .42), (w * .62, h * .60), (w - 7, h * .36), (w - 7, h - 7), (6, h - 7)], fill=(24, 40, 70)); d.ellipse((w * .58, 12, w * .58 + 14, 26), fill=(240, 196, 90))
    text(d, (w / 2, h - 10), "33c", font(AB, 15), (250, 246, 232), "mb")
    p = ImageDraw.Draw(s)
    for i in range(0, w, 7): p.ellipse((i - 2, -2, i + 2, 2), fill=im.getpixel((x, y))); p.ellipse((i - 2, h - 3, i + 2, h + 1), fill=im.getpixel((x, y)))
    for i in range(0, h, 7): p.ellipse((-2, i - 2, 2, i + 2), fill=im.getpixel((x, y))); p.ellipse((w - 3, i - 2, w + 1, i + 2), fill=im.getpixel((x, y)))
    im.paste(s, (x, y)); d = ImageDraw.Draw(im); ink = (70, 72, 84)
    cx, cy = x - 46, y + 34; d.ellipse((cx - 33, cy - 33, cx + 33, cy + 33), outline=ink, width=2); d.ellipse((cx - 23, cy - 23, cx + 23, cy + 23), outline=ink, width=1)
    text(d, (cx, cy - 27), "CHARLOTTE", font(AR, 9), ink, "mm"); text(d, (cx, cy), "199X", font(AB, 13), ink, "mm"); text(d, (cx, cy + 27), "NC", font(AR, 9), ink, "mm")
    for i in range(4):
        d.line([(x - 10 + t, y + 14 + i * 13 + 4 * math.sin(t / 7.0)) for t in range(0, w + 6, 3)], fill=ink, width=2)
def envelope(kind, seed):
    """512 x 286: 165 x 92 mm. The address side."""
    W, H = 512, 286
    base = {"bill": (238, 237, 232), "notice": (228, 214, 178), "invite": (244, 236, 214), "street": (38, 38, 42), "pizza": (240, 236, 226), "track": (222, 230, 236)}[kind]
    im = Image.new("RGB", (W, H), base); d = ImageDraw.Draw(im); ink = (44, 46, 58)
    def to(x, y, f, c=ink, step=22):
        for i, s in enumerate(("CURRENT RESIDENT", "THE HOUSE WITH THE CARS", "CHARLOTTE, NC 28205")): text(d, (x, y + i * step), s, f, c)
    if kind == "bill":
        d.rectangle((0, 0, W, 9), fill=(28, 70, 122)); text(d, (20, 24), "HOUSEHOLD BILLS", font(AB, 19), (28, 70, 122)); text(d, (20, 47), "CHARLOTTE, NC", font(AR, 14), ink)
        d.rounded_rectangle((52, 142, 330, 232), 9, fill=(226, 229, 226), outline=(176, 178, 172), width=2); to(66, 156, font(AR, 17), step=23)
        d.rectangle((352, 196, 496, 230), fill=(176, 36, 32)); text(d, (424, 213), "PAYMENT DUE", font(AB, 16), (250, 244, 232), "mm"); stamp(im, 432, 22, tone=(110, 40, 44))
        for i in range(46): x = 352 + i * 3; d.line((x, 262 - (8 if (i * 7) % 5 < 2 else 4), x, 266), fill=ink, width=1)
    elif kind == "notice":
        d.rectangle((0, H - 26, W, H), fill=(92, 78, 52)); text(d, (20, 22), "NOTICE", font(AB, 34), (120, 40, 24)); text(d, (20, 62), "OPEN AT ONCE", font(AB, 16), (92, 78, 52)); to(176, 142, font(AR, 18), step=24); stamp(im, 432, 22, tone=(70, 90, 60))
    elif kind == "invite":
        d.rectangle((9, 9, W - 10, H - 10), outline=(150, 116, 46), width=3); d.rectangle((15, 15, W - 16, H - 16), outline=(190, 160, 96), width=1)
        text(d, (W / 2 - 24, 128), "You are invited", font(HAND, 38), (42, 40, 92), "mm"); text(d, (W / 2 - 24, 184), "to the guy with the car", font(HAND, 21), (42, 40, 92), "mm"); stamp(im, 424, 26, tone=(120, 84, 30))
        for i in range(8):
            for j in range(2): d.rectangle((30 + i * 11, 236 + j * 11, 40 + i * 11, 246 + j * 11), fill=(40, 40, 44) if (i + j) % 2 else (236, 228, 206))
    elif kind == "street":
        for i in range(24):
            for j in range(2): d.rectangle((i * 22, H - 44 + j * 22, i * 22 + 21, H - 23 + j * 22), fill=(222, 220, 212) if (i + j) % 2 else (24, 24, 27))
        text(d, (W / 2, 98), "NO RETURN ADDRESS", font(AB, 22), (214, 170, 52), "mm"); text(d, (W / 2, 158), "you know what this is", font(HAND, 28), (230, 226, 214), "mm")
    elif kind == "pizza":
        for i in range(0, W + 40, 40): d.polygon([(i, 0), (i + 20, 0), (i, 18), (i - 20, 18)], fill=(184, 40, 32))
        text(d, (20, 36), "TONY'S PIZZA", font(ARI, 30), (184, 40, 32)); text(d, (20, 72), "from the office", font(HAND, 17), ink); to(176, 148, font(AR, 18), step=24); stamp(im, 432, 28, tone=(150, 60, 40))
    else:
        d.rectangle((0, 0, 14, H), fill=(214, 96, 24)); text(d, (30, 24), "TRACK TIMES", font(ARI, 28), (28, 40, 58)); text(d, (30, 58), "MONTHLY RESULTS", font(AB, 14), (214, 96, 24)); to(176, 148, font(AR, 18), step=24); stamp(im, 432, 22, tone=(30, 96, 110))
    return worn(im, 1.0, seed)
for i, k in enumerate(("bill", "notice", "invite", "street", "pizza", "track")): put(envelope(k, 10 + i), (i % 2) * 514, (i // 2) * 288)
# ---- a catalog at the bottom of the stack: 210 x 275 mm, 300 x 393 ----
m = Image.new("RGB", (300, 393), (176, 48, 34)); d = ImageDraw.Draw(m)
d.rectangle((0, 0, 300, 92), fill=(240, 232, 212)); text(d, (150, 34), "SPEED PARTS", font(ARI, 38), (176, 48, 34), "mm"); text(d, (150, 72), "SUMMER CATALOG 199X", font(AB, 17), (40, 40, 44), "mm")
for r, c in ((112, (30, 30, 34)), (84, (168, 170, 176)), (74, (70, 72, 78)), (30, (150, 152, 158))): d.ellipse((150 - r, 236 - r, 150 + r, 236 + r), fill=c)
for a in range(5):
    t = math.radians(a * 72 - 90); u = (math.cos(t), math.sin(t)); v = (-u[1], u[0])
    d.polygon([(150 + u[0] * 24 + v[0] * 11, 236 + u[1] * 24 + v[1] * 11), (150 + u[0] * 78 + v[0] * 15, 236 + u[1] * 78 + v[1] * 15), (150 + u[0] * 78 - v[0] * 15, 236 + u[1] * 78 - v[1] * 15), (150 + u[0] * 24 - v[0] * 11, 236 + u[1] * 24 - v[1] * 11)], fill=(188, 190, 196))
d.ellipse((136, 222, 164, 250), fill=(60, 62, 68)); text(d, (150, 372), "OVER 900 PARTS", font(AB, 20), (240, 232, 212), "mm"); put(worn(m, 1.2, 31).resize((191, 250), Image.LANCZOS), 1340, 256)
# ---- jewel cases: 142 x 125 mm, 284 x 250; the black hinge at the left, clear plastic round the insert ----
def case(title, line, tone, hand, seed):
    W, H = 284, 250; im = Image.new("RGB", (W, H), (196, 200, 202)); d = ImageDraw.Draw(im)
    d.rectangle((0, 0, 24, H), fill=(30, 31, 34))
    for y in range(6, H - 4, 7): d.line((4, y, 20, y), fill=(58, 60, 64), width=2)
    d.rectangle((28, 5, W - 6, H - 6), fill=tone); c = (240, 238, 228) if sum(tone) < 330 else (30, 32, 60)
    if hand:
        for i in range(5): d.line((42, 92 + i * 30, W - 20, 92 + i * 30), fill=tuple(int(v * .84) for v in tone), width=1)
        text(d, (44, 26), title, font(HAND, 32), c); text(d, (44, 98), line, font(HAND, 21), c)
    else:
        d.rectangle((28, 150, W - 6, H - 6), fill=tuple(int(v * .55) for v in tone)); d.ellipse((176, 40, 250, 114), fill=(236, 176, 74)); d.polygon([(28, 150), (90, 96), (140, 132), (196, 88), (W - 6, 150)], fill=tuple(int(v * .7) for v in tone)); text(d, (40, 168), title, font(ARI, 28), c); text(d, (40, 206), line, font(AR, 16), c)
    im = worn(im, .5, seed); g = Image.new("L", (W, H), 0); q = ImageDraw.Draw(g)   # light on the lid
    q.polygon([(150, 0), (206, 0), (96, H), (40, H)], fill=46); q.polygon([(222, 0), (236, 0), (126, H), (112, H)], fill=34); g = g.filter(ImageFilter.GaussianBlur(3))
    im = Image.composite(Image.new("RGB", (W, H), (255, 255, 255)), im, g); d = ImageDraw.Draw(im); d.rectangle((0, 0, W - 1, H - 1), outline=(226, 230, 232), width=3); d.rectangle((3, 3, W - 4, H - 4), outline=(132, 136, 140), width=1); return im
for i, (t, l, c, h) in enumerate((("RACE 1", "both cameras", (236, 233, 222), True), ("RACE 2", "best laps", (236, 233, 222), True), ("NIGHT RUN", "from the trunk", (240, 222, 120), True), ("LATE SHIFT", "songs to drive to", (44, 60, 104), False))): put(case(t, l, c, h, 40 + i), 1040 + (i % 3) * 290, (i // 3) * 256)
# ---- a case with a blank disc: no paper in it, so the disc is seen through the lid, in its black tray ----
def blank():
    W, H, S = 284, 250, 4; im = Image.new("RGB", (W * S, H * S), (38, 40, 44)); d = ImageDraw.Draw(im); at = lambda *v: tuple(int(q * S) for q in v)
    d.rectangle(at(0, 0, 24, H), fill=(30, 31, 34))
    for y in range(6, H - 4, 7): d.line(at(4, y, 20, y), fill=(58, 60, 64), width=2 * S)
    cx, cy, R = 154, 125, 117
    d.ellipse(at(cx - R - 3, cy - R - 3, cx + R + 3, cy + R + 3), fill=(24, 25, 28))
    n = R * 2 * S; q, p = np.mgrid[0:n, 0:n] / (n - 1) * 2 - 1; r = np.hypot(p, q); t = np.arctan2(q, p)
    a = np.zeros((n, n, 3)); a[:] = (214, 190, 122); a *= (.95 + .07 * np.cos(2 * t + .9))[..., None]          # the gold side of a disc to burn
    a[(r > .955)] = (196, 200, 204); a[r < .37] = (196, 200, 204); a[(r > .355) & (r < .372)] = (120, 110, 84); a[r < .150] = (52, 54, 58); a[r < .110] = (30, 31, 34)
    m = Image.fromarray(np.uint8((r < 1) * 255)); im.paste(Image.fromarray(np.clip(a, 0, 255).astype("uint8")), at(cx - R, cy - R), m)
    d = ImageDraw.Draw(im); ink = (70, 52, 26)
    text(d, at(cx, 42), "BLANK DISC", font(AB, 19 * S), ink, "mm"); text(d, at(cx, 62), "74 MINUTES", font(AR, 12 * S), ink, "mm")
    for y, w in ((184, 78), (202, 62), (220, 34)): d.line(at(cx - w, y, cx + w, y), fill=(128, 104, 58), width=S)
    im = im.resize((W, H), Image.LANCZOS); g = Image.new("L", (W, H), 0); q = ImageDraw.Draw(g)
    q.polygon([(150, 0), (206, 0), (96, H), (40, H)], fill=58); q.polygon([(222, 0), (236, 0), (126, H), (112, H)], fill=42); g = g.filter(ImageFilter.GaussianBlur(3))
    im = Image.composite(Image.new("RGB", (W, H), (255, 255, 255)), im, g); d = ImageDraw.Draw(im); d.line((26, 3, 26, H - 4), fill=(120, 124, 128), width=2)
    d.rectangle((0, 0, W - 1, H - 1), outline=(226, 230, 232), width=3); d.rectangle((3, 3, W - 4, H - 4), outline=(132, 136, 140), width=1); return im
put(blank(), 1560, 256)
# ---- their spines: 142 x 10.4 mm, 480 x 36 ----
for i, (t, c) in enumerate((("RACE 1", None), ("RACE 2", None), ("RACE 3 - RAIN", None), ("NIGHT RUN", (240, 222, 120)), ("LATE SHIFT", (44, 60, 104)), ("BLANK DISC", (206, 208, 212)))):
    im = Image.new("RGB", (480, 36), (160, 164, 168)); d = ImageDraw.Draw(im); c = c or (236, 233, 222)
    d.rectangle((0, 0, 479, 35), outline=(70, 72, 76), width=3); d.rectangle((26, 7, 452, 28), fill=c); d.line((0, 32, 480, 32), fill=(48, 50, 54), width=3); d.line((4, 3, 476, 3), fill=(236, 240, 242), width=2)
    text(d, (40, 18), t, font(HAND if i < 4 else AB, 17), (240, 238, 228) if sum(c) < 330 else (30, 32, 60), "lm"); put(im, 1040, 520 + i * 40)
# ---- a disc without its case: 120 mm, 300 ----
N = 300; y, x = np.mgrid[0:N * 2, 0:N * 2] / (N * 2 - 1) * 2 - 1; r = np.hypot(x, y); t = np.arctan2(y, x)
def hue(h): return np.stack([.5 + .5 * np.cos(2 * np.pi * (h + k)) for k in (0, .33, .67)], -1)
band = np.exp(-((np.mod(t + .5, np.pi / 1.0) - np.pi / 2) / .42) ** 2)[..., None]
a = np.array([186, 190, 197.0]) * (.93 + .05 * np.sin(r * 60))[..., None]; a = a * (1 - .55 * band) + (150 + 105 * hue(r * 1.15 + .1 * np.sin(2 * t))) * .55 * band + 26 * band
a[r < .39] = (206, 210, 214); a[(r > .36) & (r < .39)] = (150, 153, 160); a[r < .125] = (40, 36, 30); a[r > .985] = (120, 122, 128)
put(Image.fromarray(np.clip(a, 0, 255).astype("uint8")).resize((N, N), Image.LANCZOS), 1540, 520)
# ---- the road atlas under the phone: its spine 270 x 43 mm, 510 x 82; its cover 270 x 210 ----
im = Image.new("RGB", (510, 82), (22, 74, 70)); d = ImageDraw.Draw(im); d.rectangle((0, 10, 510, 14), fill=(222, 190, 92)); d.rectangle((0, 68, 510, 72), fill=(222, 190, 92)); text(d, (255, 42), "CAROLINAS ROAD ATLAS", font(AB, 32), (238, 230, 206), "mm"); put(worn(im, 1.6, 60), 1040, 770)
im = Image.new("RGB", (400, 310), (22, 74, 70)); d = ImageDraw.Draw(im)
for i in range(7): d.line([(p, 60 + i * 34 + 22 * math.sin(p / (46.0 + i * 9) + i)) for p in range(0, 401, 8)], fill=(60, 120, 108) if i % 3 else (222, 190, 92), width=3 if i % 3 else 5)
d.rectangle((60, 24, 340, 88), fill=(238, 230, 206)); text(d, (200, 56), "ROAD ATLAS", font(AB, 34), (22, 74, 70), "mm"); im = worn(im, 1.6, 61); put(im.resize((400, 200), Image.LANCZOS), 1560, 824)
# ---- paper edges: a stack of sheets from the side ----
e = np.zeros((40, 480, 3)); e[:] = (226, 221, 208); e *= (1 - .16 * rng.random((40, 1, 1))) * (1 - .05 * rng.random((40, 480, 1))); put(Image.fromarray(e.astype("uint8")), 1040, 860)
sheet.save(os.path.join(out, "papers.png"), optimize=True); print("papers", sheet.size)

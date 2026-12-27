"""Our own signs and prints for the rooms (envpacks-1224), in place of the adverts the bought packs come with (another company's name,
real makes, the year 2026). Drawn here so that no picture has to be in the repository.

    py tools/env-rooms-art.py <folder>      (tools/env-rooms.ps1 calls it with Assets/StoreAssets/FANNC/Own)

Names are the game's own: CRESTLINE MOTORS (the dealer), DELMAR AUTO (the mechanic). 1999: flat colour, paper and paint, no screens.
"""
import os, sys, math, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
F = r"C:\Windows\Fonts"
def font(n, s): return ImageFont.truetype(os.path.join(F, n), s)
NAVY, RED, PAPER, INK, GOLD = (24, 46, 92), (178, 34, 38), (238, 234, 222), (32, 34, 40), (214, 160, 52)

def mid(d, xy, t, f, c, spacing=0):
    if spacing:
        w = sum(d.textlength(ch, font=f) + spacing for ch in t) - spacing
        x = xy[0] - w / 2
        for ch in t:
            d.text((x, xy[1]), ch, font=f, fill=c, anchor="lm"); x += d.textlength(ch, font=f) + spacing
        return w
    d.text(xy, t, font=f, fill=c, anchor="mm"); return d.textlength(t, font=f)

def crest(d, cx, cy, s, a, b):
    """The dealer's mark: a ridge line with a road coming over it."""
    d.polygon([(cx - s, cy + .45 * s), (cx - .35 * s, cy - .42 * s), (cx - .05 * s, cy - .02 * s), (cx + .32 * s, cy - .55 * s), (cx + s, cy + .45 * s)], fill=a)
    d.polygon([(cx - .16 * s, cy + .45 * s), (cx + .30 * s, cy + .45 * s), (cx + .14 * s, cy + .12 * s), (cx + .26 * s, cy - .14 * s), (cx + .21 * s, cy - .15 * s), (cx - .02 * s, cy + .10 * s)], fill=b)

def wall_sign():
    W, H = 2048, 512
    im = Image.new("RGBA", (W * 2, H * 2), NAVY + (0,)); d = ImageDraw.Draw(im)
    crest(d, 330, 512, 250, RED + (255,), NAVY + (0,))
    d.text((700, 430), "CRESTLINE", font=font("GILB____.TTF", 560), fill=NAVY + (255,), anchor="lm")
    f = font("GIL_____.TTF", 190)
    right = 700 + d.textlength("CRESTLINE", font=font("GILB____.TTF", 560)) - 40   # as wide as the name over it
    gap = (right - 725 - sum(d.textlength(ch, font=f) for ch in "MOTORS")) / 5
    x = 725
    for ch in "MOTORS":
        d.text((x, 840), ch, font=f, fill=NAVY + (255,), anchor="lm"); x += d.textlength(ch, font=f) + gap
    im.resize((W, H), Image.LANCZOS).save(os.path.join(OUT, "crestline_wall.png"))

def scene(d, w, y0, y1, cols, seed):
    """Flat ridges behind a road, the way a nineties print shop did it."""
    r = random.Random(seed)
    d.rectangle([0, y0, w, y1], fill=cols[0])
    d.ellipse([w * .62, y0 + (y1 - y0) * .12, w * .62 + w * .2, y0 + (y1 - y0) * .12 + w * .2], fill=cols[1])
    for k in range(3):
        base = y0 + (y1 - y0) * (.42 + .16 * k); amp = (y1 - y0) * (.20 - .04 * k)
        pts = [(0, y1)]
        ph = r.random() * 6
        for x in range(0, w + 8, 8):
            t = x / w * 6.3
            pts.append((x, base - amp * (.5 * math.sin(t * 1.3 + ph) + .3 * math.sin(t * 2.9 + ph * 2) + .12 * math.sin(t * 7.1 + ph))))
        pts.append((w, y1)); d.polygon(pts, fill=cols[2 + k])
    d.polygon([(w * .30, y1), (w * .86, y1), (w * .60, y0 + (y1 - y0) * .80), (w * .66, y0 + (y1 - y0) * .69), (w * .63, y0 + (y1 - y0) * .69), (w * .50, y0 + (y1 - y0) * .80)], fill=(66, 66, 72))
    d.polygon([(w * .565, y1), (w * .585, y1), (w * .56, y0 + (y1 - y0) * .83), (w * .555, y0 + (y1 - y0) * .83)], fill=GOLD)

def poster(name, head, lines, cols, seed):
    W, H = 1024, 1448
    im = Image.new("RGB", (W, H), PAPER); d = ImageDraw.Draw(im)
    scene(d, W, 60, 900, cols, seed)
    d.rectangle([0, 0, W, 60], fill=PAPER); d.rectangle([0, 60, 44, 900], fill=PAPER); d.rectangle([W - 44, 60, W, 900], fill=PAPER)
    y = 1000
    for i, h in enumerate(head):
        s = 150
        while d.textlength(h, font=font("GILB____.TTF", s)) > W - 110: s -= 4
        mid(d, (W / 2, y), h, font("GILB____.TTF", s), NAVY); y += s + 8
    d.line([(120, y - 30), (W - 120, y - 30)], fill=RED, width=8); y += 26
    for l in lines:
        s = 54
        while d.textlength(l, font=font("GIL_____.TTF", s)) > W - 130: s -= 2
        mid(d, (W / 2, y), l, font("GIL_____.TTF", s), INK); y += 62
    crest(d, W / 2 - 150, H - 62, 44, RED, PAPER)
    d.text((W / 2 - 90, H - 60), "CRESTLINE MOTORS", font=font("GILB____.TTF", 40), fill=NAVY, anchor="lm")
    im.save(os.path.join(OUT, name + ".png"))

def sheet(name):
    """The card on the stand beside the car: what a dealer hangs there. It names no car, so it is true of any."""
    W, H = 768, 980
    im = Image.new("RGB", (W, H), (244, 243, 238)); d = ImageDraw.Draw(im)
    d.rectangle([0, 0, W, 190], fill=NAVY); crest(d, 120, 100, 78, (228, 226, 216), NAVY)
    d.text((230, 82), "CRESTLINE", font=font("GILB____.TTF", 88), fill=(244, 243, 238), anchor="lm")
    d.text((234, 150), "M O T O R S", font=font("GIL_____.TTF", 40), fill=(244, 243, 238), anchor="lm")
    y = 262
    for t, s, c in [("ASK US ABOUT THIS CAR", 50, RED), ("", 10, INK)]:
        mid(d, (W / 2, y), t, font("GILB____.TTF", s), c); y += 62
    for a in ["TEST DRIVES EVERY DAY", "TRADE-INS WELCOME", "PAY IT OFF BY THE MONTH", "ASK FOR THE KEYS", "SEE THE INSPECTION SHEET"]:
        d.rectangle([92, y - 15, 122, y + 15], outline=NAVY, width=5); d.line([(98, y), (106, y + 9), (128, y - 20)], fill=RED, width=7)
        d.text((150, y), a, font=font("GIL_____.TTF", 42), fill=INK, anchor="lm"); y += 78
    d.line([(70, y), (W - 70, y)], fill=(150, 150, 150), width=3); y += 60
    mid(d, (W / 2, y), "NEW AND USED CARS", font("GIL_____.TTF", 38), INK)
    im.save(os.path.join(OUT, name + ".png"))
    # the pack's stand reads a small window of a square map: the same card, laid where its uv set looks
    sq = Image.new("RGB", (2048, 2048), (235, 235, 232))
    sq.paste(im.resize((474, 510), Image.LANCZOS), (1000, 1518)); sq.save(os.path.join(OUT, name + "_uv.png"))

def painted_wall(out="delmar_wall", name="DELMAR AUTO", size=218, line="REPAIRS  -  TIRES  -  ALIGNMENT  -  INSPECTION"):
    """A shop's name on its wall, brushed on and a few years old. (QUEEN CITY DYNO's is in the repository: Resources/RoomSigns, EnvRoom.Sign.)"""
    W, H = 2048, 512
    im = Image.new("RGBA", (W, H), (150, 28, 26, 0)); d = ImageDraw.Draw(im)
    d.rectangle([0, 392, W, 420], fill=(28, 52, 104, 255)); d.rectangle([0, 436, W, 446], fill=(28, 52, 104, 255))
    d.text((W / 2, 190), name, font=font("ROCKEB.TTF", size), fill=(150, 28, 26, 255), anchor="mm")
    d.text((W / 2, 480), line, font=font("GILB____.TTF", 50), fill=(28, 52, 104, 255), anchor="mm")
    # wear: the brick or the steel comes through in spots
    r = random.Random(4); n = Image.new("L", (W // 4, H // 4), 255); nd = ImageDraw.Draw(n)
    for _ in range(420):
        x, y, s = r.random() * W / 4, r.random() * H / 4, r.random() ** 3 * 3.4
        nd.ellipse([x - s, y - s * .6, x + s, y + s * .6], fill=int(40 + r.random() * 120))
    n = n.filter(ImageFilter.GaussianBlur(.8)).resize((W, H), Image.BICUBIC)
    a = im.getchannel("A"); im.putalpha(Image.composite(a, Image.new("L", a.size, 0), n.point(lambda v: 255 if v > 150 else 0)))
    im.save(os.path.join(OUT, out + ".png"))

def board(name, title, rows, foot):
    W, H = 1024, 768
    im = Image.new("RGB", (W, H), (26, 40, 34)); d = ImageDraw.Draw(im)
    d.rectangle([12, 12, W - 12, H - 12], outline=(190, 188, 176), width=6)
    mid(d, (W / 2, 84), title, font("ROCKB.TTF", 76), (236, 226, 180))
    y = 176
    for a, b in rows:
        d.text((64, y), a, font=font("ROCK.TTF", 46), fill=(232, 232, 224), anchor="lm"); d.text((W - 64, y), b, font=font("ROCK.TTF", 46), fill=(236, 214, 140), anchor="rm"); y += 74
    mid(d, (W / 2, H - 62), foot, font("ROCK.TTF", 36), (214, 120, 96))
    im.save(os.path.join(OUT, name + ".png"))

def troffer():
    """A two by four foot ceiling fitting of the nineties: three tubes behind an eighteen-cell parabolic louvre, in its white frame."""
    W, H, Q = 256, 512, 2
    im = Image.new("RGB", (W * Q, H * Q), (150, 152, 148)); d = ImageDraw.Draw(im)
    x0, y0, x1, y1 = 12 * Q, 12 * Q, (W - 12) * Q, (H - 12) * Q
    d.rectangle([x0, y0, x1, y1], fill=(196, 202, 190))
    for i in range(3):
        cx = x0 + (x1 - x0) * (i + .5) / 3
        for w, c in ((60, (216, 224, 210)), (40, (238, 246, 234)), (22, (255, 255, 250))): d.rectangle([cx - w / 2 * Q, y0, cx + w / 2 * Q, y1], fill=c)
    for i in range(1, 3): d.rectangle([x0 + (x1 - x0) * i / 3 - 3 * Q, y0, x0 + (x1 - x0) * i / 3 + 3 * Q, y1], fill=(120, 126, 118))
    for k in range(1, 6): d.rectangle([x0, y0 + (y1 - y0) * k / 6 - 3 * Q, x1, y0 + (y1 - y0) * k / 6 + 3 * Q], fill=(126, 132, 124))
    im.filter(ImageFilter.GaussianBlur(3)).resize((W, H), Image.LANCZOS).save(os.path.join(OUT, "troffer.png"))

def pegboard(name="pegboard", lent=False):
    """a garage wall board with its tools drawn round, as people did; lent: one hammer is gone, its outline and the hooks are left"""
    W, H = 1024, 512; Q = 2
    im = Image.new("RGB", (W * Q, H * Q), (150, 116, 78)); d = ImageDraw.Draw(im)
    for y in range(8, H, 12):
        for x in range(8, W, 12): d.ellipse([(x - 1.6) * Q, (y - 1.6) * Q, (x + 1.6) * Q, (y + 1.6) * Q], fill=(84, 60, 38))
    def bar(x0, y0, x1, y1, w, c): d.line([x0 * Q, y0 * Q, x1 * Q, y1 * Q], fill=c, width=int(w * Q)); [d.ellipse([(x - w / 2) * Q, (y - w / 2) * Q, (x + w / 2) * Q, (y + w / 2) * Q], fill=c) for x, y in ((x0, y0), (x1, y1))]
    steel, dark, red, wood, yel = (176, 178, 180), (52, 52, 56), (170, 40, 32), (186, 140, 84), (214, 168, 40)
    for i in range(9):                                       # spanners, long to short
        x, l = 60 + i * 34, 210 - i * 17
        bar(x, 60, x, 60 + l, 8, steel); d.ellipse([(x - 13) * Q, 46 * Q, (x + 13) * Q, 72 * Q], fill=steel); d.ellipse([(x - 6) * Q, 53 * Q, (x + 6) * Q, 65 * Q], fill=(150, 116, 78))
        d.ellipse([(x - 13) * Q, (52 + l) * Q, (x + 13) * Q, (78 + l) * Q], fill=steel); d.polygon([((x - 6) * Q, (66 + l) * Q), ((x + 6) * Q, (66 + l) * Q), ((x + 9) * Q, (82 + l) * Q), ((x - 9) * Q, (82 + l) * Q)], fill=(150, 116, 78))
    for i in range(6):                                       # screwdrivers
        x = 400 + i * 36; bar(x, 64, x, 110, 17, (red, yel, dark)[i % 3]); bar(x, 118, x, 190 + (i % 2) * 24, 6, steel)
    if lent:                                                 # (the felt pen went round it once)
        x, c = 733, (74, 52, 34)
        d.line([(q * Q, r * Q) for q, r in ((x - 38, 52), (x + 34, 52), (x + 34, 90), (x + 10, 90), (x + 10, 256), (x - 10, 256), (x - 10, 90), (x - 38, 90), (x - 38, 52))], fill=c, width=3 * Q, joint="curve")
        for q in (x - 14, x + 14): bar(q, 92, q, 104, 4, (150, 152, 154)); bar(q, 104, q + 5, 108, 4, (150, 152, 154))
    for x in ((660,) if lent else (660, 724)):               # hammers
        bar(x, 80, x, 250, 12, wood); d.rectangle([(x - 34) * Q, 56 * Q, (x + 30) * Q, 86 * Q], fill=dark)
    for x in (800, 868):                                     # pliers
        bar(x - 4, 130, x - 16, 240, 12, red); bar(x + 4, 130, x + 16, 240, 12, red); d.polygon([((x - 12) * Q, 130 * Q), ((x + 12) * Q, 130 * Q), (x * Q + 5 * Q, 70 * Q), (x * Q - 5 * Q, 70 * Q)], fill=steel)
    d.arc([400 * Q, 270 * Q, 560 * Q, 430 * Q], 0, 360, fill=(200, 92, 26), width=13 * Q); d.arc([416 * Q, 286 * Q, 544 * Q, 414 * Q], 0, 360, fill=(180, 80, 22), width=10 * Q)   # an extension lead
    bar(610, 300, 880, 300, 12, steel); d.rectangle([600 * Q, 282 * Q, 628 * Q, 336 * Q], fill=steel); d.rectangle([700 * Q, 286 * Q, 730 * Q, 330 * Q], fill=dark)                          # a clamp
    bar(620, 390, 850, 390, 15, dark); bar(870, 390, 930, 390, 20, red)                                                                                                                       # a torque bar
    d.rectangle([60 * Q, 420 * Q, 330 * Q, 462 * Q], fill=(196, 198, 200)); d.polygon([(60 * Q, 420 * Q), (330 * Q, 420 * Q), (330 * Q, 452 * Q), (60 * Q, 440 * Q)], fill=(176, 178, 180)); d.rectangle([320 * Q, 408 * Q, 380 * Q, 470 * Q], fill=wood)
    im.resize((W, H), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))

troffer(); pegboard(); pegboard("pegboard_home", True)
wall_sign()
poster("poster_trade", ["WE TAKE TRADES"], ["Bring the car and the title.", "Leave in another one the same day."], [(126, 182, 196), (246, 214, 142), (92, 132, 148), (62, 98, 104), (38, 66, 60)], 3)
poster("poster_drive", ["DRIVE IT FIRST"], ["Test drives every day we are open.", "The salesman rides along."], [(238, 176, 124), (252, 230, 178), (176, 104, 98), (120, 70, 92), (66, 48, 82)], 8)
poster("poster_service", ["SERVICE + PARTS"], ["Round the back, by the big doors.", "Every make. Ask for a written price."], [(196, 210, 214), (250, 246, 228), (138, 156, 170), (96, 116, 138), (46, 62, 88)], 14)
sheet("car_sheet")
painted_wall()
board("labor_board", "LABOR", [("OIL + FILTER", "WHILE YOU WAIT"), ("BRAKES", "BY THE AXLE"), ("TIRES", "MOUNTED + BALANCED"), ("ALIGNMENT", "FRONT OR ALL FOUR"), ("STATE INSPECTION", "NO APPOINTMENT"), ("TOWING", "ASK")], "NO CUSTOMERS PAST THE YELLOW LINE")
print("env-rooms-art: ok, " + str(len(os.listdir(OUT))) + " files in " + OUT)

# the pack's grey rooms painted: its own pictures, brightened (they stay in the gitignored folder with the rest)
PACK = os.path.dirname(OUT.rstrip("/\\")) + "/Showroom/Textures/"
def repaint(src, name, gain, warm=(1.0, 0.985, 0.95), grey=0.0):
    if not os.path.exists(PACK + src): print("no", PACK + src); return
    import numpy as np
    a = np.asarray(Image.open(PACK + src).convert("RGB"), dtype=np.float32)
    g = a.mean(axis=2, keepdims=True); a = a + (g - a) * grey
    a = np.where(g < 12, a, a * gain * np.array(warm, np.float32))
    rng = np.random.default_rng(5); a += rng.normal(0, 1.1, a.shape[:2])[..., None]
    Image.fromarray(np.clip(a, 0, 236).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))
repaint("Wall_INT/Wall_INT_01_03_Diffuse.png", "wall_int", 2.12)
repaint("Roof_Floor/Roof_Floor_Diffuse.png", "roof_floor", 2.12, (1, 1, 0.985), 0.85)
repaint("Wall_INT_Door_Window/Wall_INT_Door_Window_Diffuse.png", "wall_int_door_window", 1.9)

def painted_deck(src, name, keep=0.34, to=(168, 170, 166)):
    """the shop's roof deck, sprayed white once: the ribs stay, but faint; as they came they drew rings like wood grain in every hood and windshield"""
    p = os.path.dirname(OUT.rstrip("/\\")) + "/Service/Textures/" + src
    if not os.path.exists(p): print("no", p); return
    import numpy as np
    a = np.asarray(Image.open(p).convert("RGB"), np.float32); g = a.mean(axis=2, keepdims=True)
    Image.fromarray(np.clip(np.array(to, np.float32) + (g - g.mean()) * keep, 0, 236).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))
painted_deck("Ceiling_01/Ceiling_01_Diffuse.png", "deck_service")

# ---- his garage at home: painted board, a six-panel door, a carton off the attic shelf ----
def soft(a, s):
    """a gaussian blur of plain numbers (Pillow blurs only bytes); it wraps round, which noise does not mind"""
    import numpy as np
    fy, fx = np.fft.fftfreq(a.shape[0])[:, None], np.fft.rfftfreq(a.shape[1])[None, :]
    return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (np.pi * s) ** 2 * (fy ** 2 + fx ** 2)), a.shape).astype(np.float32)
def board_wall(name, w_m=8.4, h_m=2.75, seed=11):
    """one wall of plasterboard, taped, rolled once and lived with: the seams a hand's breadth of shine, screws under the paint, a dirty foot"""
    import numpy as np
    W, H = 2048, 672; px = W / w_m; rng = np.random.default_rng(seed)
    blur = soft
    x = (np.arange(W) + .5) / px; y = h_m - (np.arange(H) + .5) / px   # metres from the left, from the floor
    v = np.zeros((H, W), np.float32)
    n = rng.normal(0, 1, (H, W)); v += blur(n, 1.2) * 6.0 + blur(n, 40) * 90 + blur(rng.normal(0, 1, (H, W)), 9) * 14
    for sx in np.arange(1.22, w_m, 1.22): d = (x - sx) / 0.045; v += (2.6 * np.exp(-d ** 2) - 1.8 * np.exp(-((x - sx - 0.07) / 0.03) ** 2))[None, :]
    d = (y - 1.22) / 0.05; v += (2.2 * np.exp(-d ** 2) - 1.4 * np.exp(-((y - 1.15) / 0.03) ** 2))[:, None]
    dots = np.zeros((H, W), np.float32)
    for sx in np.arange(0.2, w_m, 0.406):
        for sy in np.arange(0.15, h_m, 0.3):
            i, j = int((h_m - sy) * px), int(sx * px)
            if 0 <= i < H and 0 <= j < W and rng.random() < 0.8: dots[i, j] = 1
    v -= blur(dots, 2.2) * 34
    foot = np.exp(-np.clip(y, 0, None) / 0.22)[:, None] * (0.6 + 0.8 * np.clip(blur(rng.normal(0, 1, (H, W)), 26) * 26 + .5, 0, 1.4)); v -= foot * 26
    im = Image.new("L", (W, H), 0); dr = ImageDraw.Draw(im)
    for _ in range(46):   # scuffs: what leaned here, what was carried past
        cx, cy, l, a = rng.uniform(0, W), H - rng.gamma(2.2, 0.26) * px, rng.uniform(6, 70), rng.uniform(-0.5, 0.5)
        dr.line([(cx, cy), (cx + l * math.cos(a), cy + l * math.sin(a))], fill=int(rng.uniform(40, 130)), width=int(rng.integers(1, 3)))
    v -= np.asarray(im.filter(ImageFilter.GaussianBlur(1.0)), np.float32) * 0.16
    im = Image.new("L", (W, H), 0); dr = ImageDraw.Draw(im)
    for _ in range(34):   # at the foot: shoes, a broom, the corner of what stood here
        cx, cy, l = rng.uniform(0, W), H - (0.12 + rng.gamma(1.6, 0.09)) * px, rng.uniform(5, 34); a = rng.normal(0, 0.35)
        dr.line([(cx, cy), (cx + l * math.cos(a), cy + l * math.sin(a))], fill=int(rng.uniform(70, 210)), width=int(rng.integers(2, 5)))
    for cx, cy, l in ((2.35, 0.47, 0.62), (2.55, 0.53, 0.34), (6.9, 0.44, 0.5)):   # where a bumper touched
        for k in range(5): q = rng.uniform(-0.05, 0.05); dr.line([((cx + q) * px, H - (cy + k * 0.012) * px), ((cx + l + q) * px, H - (cy + k * 0.012 + rng.normal(0, 0.008)) * px)], fill=int(rng.uniform(50, 150)), width=2)
    v -= np.asarray(im.filter(ImageFilter.GaussianBlur(1.3)), np.float32) * 0.30
    for _ in range(3):    # a hole filled and never painted over
        cx, cy = rng.uniform(1, w_m - 1), rng.uniform(1.0, 2.0); r = np.hypot(x[None, :] - cx, (y[:, None] - cy) * 1.3); v += 5 * np.clip((0.055 - r) / 0.02, 0, 1)
    a = np.array([203, 197, 183], np.float32) + v[..., None] * np.array([1.0, 1.0, 1.06], np.float32)
    Image.fromarray(np.clip(a, 0, 238).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))
def panel_door(name):
    import numpy as np
    W, H = 432, 1024; a = np.full((H, W), 208, np.float32); m = W / 0.86
    cols = [(0.11, 0.40), (0.46, 0.75)]; rows = [(0.13, 0.36), (0.46, 1.12), (1.24, 1.80)]
    X, Y = np.meshgrid((np.arange(W) + .5) / m, (np.arange(H) + .5) / H * 2.03)
    for x0, x1 in cols:
        for y0, y1 in rows:
            for k, (b, s) in enumerate([(0.0, 1), (0.045, -1)]):   # the moulding in, the field out again: lit from above
                l, r, t, f = X - x0 - b, x1 - b - X, Y - y0 - b, y1 - b - Y; d = np.minimum(np.minimum(l, r), np.minimum(t, f)); on = (d > 0) & (d < 0.018)
                a += np.where(on, s * np.where(d == t, -34, np.where(d == f, 22, np.where(d == l, -14, 8))), 0)
    rng = np.random.default_rng(4); n = soft(rng.normal(0, 1, (H, W)), 14)
    a += n * 60 - 30 * np.exp(-((X - 0.79) ** 2 + (Y - 1.03) ** 2) / 0.012) * (0.5 + n * 6)   # hands, round the knob
    c = np.clip(a, 0, 240)[..., None] * np.array([1.0, 0.985, 0.94], np.float32)
    im = Image.fromarray(np.clip(c, 0, 240).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)); im.save(os.path.join(OUT, name + ".png"))
def carton(name, word):
    import numpy as np
    W, H = 512, 384; rng = np.random.default_rng(9); n = rng.normal(0, 1, (H, W)).astype(np.float32)
    g = soft(n, 20) * 120 + n * 2.0 + 3.0 * np.sin(np.arange(W) / 512 * 2 * np.pi * 64)[None, :]
    im = Image.fromarray(np.clip(np.array([164, 122, 78], np.float32) + g[..., None], 0, 235).astype(np.uint8)); d = ImageDraw.Draw(im, "RGBA")
    d.rectangle([0, 0, W, 44], fill=(196, 166, 116, 120)); d.line([(0, 45), (W, 45)], fill=(110, 78, 46, 170), width=2)
    f = font("comicbd.ttf" if os.path.exists(os.path.join(F, "comicbd.ttf")) else "arialbd.ttf", 104)
    t = Image.new("RGBA", (W, H), (0, 0, 0, 0)); mid(ImageDraw.Draw(t), (W // 2, 214), word, f, (28, 26, 30, 225)); t = t.rotate(4, Image.BICUBIC, center=(W // 2, 214)).filter(ImageFilter.GaussianBlur(0.9))
    im.paste(t, (0, 0), t); im.save(os.path.join(OUT, name + ".png"))
board_wall("wall_home"); panel_door("door_home"); carton("carton_xmas", "XMAS")
def yard(name):
    """What his garage window looks out on: his fence, the neighbour's house behind it, pines. Nothing in it knows the season (no bare crown,
    no green lawn). Drawn as it stands from where the camera is, 11.9 m in front of the card, eye 1.28 m up; a little out of focus.
    <name>.png by day, <name>_lit.png what burns at night: one window upstairs across the way."""
    import numpy as np
    W, H, PPM, X0, Y1 = 1024, 696, 204.8, -7.4, 3.65; K = 3; rng = np.random.default_rng(12)
    def at(x, h, L): k = 11.91 / L; return ((3.37 + (x - 3.37) * k - X0) * PPM * K, (Y1 - (1.28 + (h - 1.28) * k)) * PPM * K)
    y = np.linspace(0, 1, H * K)[:, None]; top, low = np.array([176, 196, 222], np.float32), np.array([226, 231, 234], np.float32)
    sky = np.repeat((top + (low - top) * np.clip(y * 1.5, 0, 1))[:, None, :], W * K, 1)
    im = Image.fromarray(sky.astype(np.uint8)); d = ImageDraw.Draw(im)
    for row, (L, col) in enumerate((((170, (112, 124, 116)), (125, (70, 84, 66))))):          # pines: a trunk, a ragged crown of tufts
        for x in np.arange(-190, 40, 3.4 if row else 4.2):
            x = x + rng.uniform(-1.6, 1.6); h = rng.uniform(13, 21); w = rng.uniform(1.8, 2.8)
            d.line([at(x, 0, L), at(x, h, L)], fill=tuple(int(c * 0.8) for c in col), width=max(2, int(0.35 * 11.91 / L * PPM * K)))
            limbs = [(rng.uniform(0.40, 0.98), rng.uniform(-1, 1)) for _ in range(17)]
            for t, s in limbs: reach = w * (1.18 - t) * 1.7 * s; d.line([at(x, h * t - 0.3, L), at(x + reach, h * t + 0.25, L)], fill=tuple(int(c * 0.72) for c in col), width=max(1, int(0.10 * 11.91 / L * PPM * K)))
            for t, s in sorted(limbs):                                                             # needles in loose bunches along each limb, lit from above
                for _ in range(26):
                    reach = w * (1.18 - t) * 1.7 * s * rng.uniform(0.25, 1.1); up = rng.normal(0.1, 0.33); cx, cy = at(x + reach + rng.normal(0, 0.25), h * t + up, L); r = rng.uniform(0.12, 0.34) * 11.91 / L * PPM * K
                    g = rng.uniform(0.82, 1.08) + 0.22 * up; d.ellipse([cx - r * 1.5, cy - r, cx + r * 1.5, cy + r], fill=tuple(int(np.clip(v * g, 0, 255)) for v in col))
    L = 60.0; a, b = -39.6, -28.1                                                              # the house: gable toward us, clapboards, two windows upstairs
    d.polygon([at(a, 0, L), at(a, 5.6, L), at((a + b) / 2, 8.3, L), at(b, 5.6, L), at(b, 0, L)], fill=(132, 143, 146))
    for i in range(46):
        h = i * 0.18
        if h > 5.6: k = (h - 5.6) / 2.7 * (b - a) / 2; p, q = at(a + k, h, L), at(b - k, h, L)
        else: p, q = at(a, h, L), at(b, h, L)
        d.line([p, q], fill=(113, 123, 127), width=K)
    o = 0.45; m = (a + b) / 2
    for s, e in ((a - o, m), (b + o, m)): d.line([at(s, 5.6 - o * 0.5, L), at(e, 8.45, L)], fill=(222, 221, 214), width=int(0.24 * 11.91 / L * PPM * K)); d.line([at(s, 5.85 - o * 0.5, L), at(e, 8.72, L)], fill=(74, 72, 72), width=int(0.30 * 11.91 / L * PPM * K))
    wins = [(a + 3.1, 4.7), (b - 3.1, 4.7)]
    for x, h in wins:
        d.rectangle([*at(x - 0.68, h + 1.55, L), *at(x + 0.68, h - 0.12, L)], fill=(224, 223, 216)); d.rectangle([*at(x - 0.52, h + 1.40, L), *at(x + 0.52, h, L)], fill=(58, 66, 76))
        d.line([at(x - 0.52, h + 0.7, L), at(x + 0.52, h + 0.7, L)], fill=(214, 213, 206), width=2 * K)
    d.rectangle([0, at(0, 0.9, 24.0)[1], W * K, H * K], fill=(128, 118, 90))                          # his lawn, asleep: only a low camera sees it
    L = 20.0; x = -26.0                                                                        # his fence: grey boards, no two alike
    while x < 6:
        c = rng.uniform(0.86, 1.1); h = 1.82 + rng.uniform(-0.015, 0.015); d.rectangle([*at(x, h, L), *at(x + 0.137, 0, L)], fill=tuple(int(v * c) for v in (122, 112, 99))); d.line([at(x + 0.141, h, L), at(x + 0.141, 0, L)], fill=(62, 56, 50), width=K); x += 0.145
    out = im.resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(2.6)); out.save(os.path.join(OUT, name + ".png"))
    im = Image.new("RGB", (W * K, H * K), (0, 0, 0)); d = ImageDraw.Draw(im); x, h = wins[0]; L = 60.0
    d.rectangle([*at(x - 0.52, h + 1.40, L), *at(x + 0.52, h, L)], fill=(250, 186, 104)); d.rectangle([*at(x - 0.52, h + 1.40, L), *at(x - 0.26, h, L)], fill=(196, 126, 62)); d.rectangle([*at(x + 0.26, h + 1.40, L), *at(x + 0.52, h, L)], fill=(196, 126, 62))
    d.line([at(x - 0.52, h + 0.7, L), at(x + 0.52, h + 0.7, L)], fill=(70, 45, 22), width=2 * K)
    im = im.resize((W, H), Image.LANCZOS); g = np.asarray(im.filter(ImageFilter.GaussianBlur(2.6)), np.float32) + 0.35 * np.asarray(im.filter(ImageFilter.GaussianBlur(16)), np.float32)
    Image.fromarray(np.clip(g, 0, 255).astype(np.uint8)).save(os.path.join(OUT, name + "_lit.png"))
yard("yard_home")

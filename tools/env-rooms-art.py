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

def painted_wall():
    """DELMAR AUTO on the shop's wall, brushed on and a few years old."""
    W, H = 2048, 512
    im = Image.new("RGBA", (W, H), (150, 28, 26, 0)); d = ImageDraw.Draw(im)
    d.rectangle([0, 392, W, 420], fill=(28, 52, 104, 255)); d.rectangle([0, 436, W, 446], fill=(28, 52, 104, 255))
    d.text((W / 2, 190), "DELMAR AUTO", font=font("ROCKEB.TTF", 218), fill=(150, 28, 26, 255), anchor="mm")
    d.text((W / 2, 480), "REPAIRS  -  TIRES  -  ALIGNMENT  -  INSPECTION", font=font("GILB____.TTF", 50), fill=(28, 52, 104, 255), anchor="mm")
    # wear: the brick or the steel comes through in spots
    r = random.Random(4); n = Image.new("L", (W // 4, H // 4), 255); nd = ImageDraw.Draw(n)
    for _ in range(420):
        x, y, s = r.random() * W / 4, r.random() * H / 4, r.random() ** 3 * 3.4
        nd.ellipse([x - s, y - s * .6, x + s, y + s * .6], fill=int(40 + r.random() * 120))
    n = n.filter(ImageFilter.GaussianBlur(.8)).resize((W, H), Image.BICUBIC)
    a = im.getchannel("A"); im.putalpha(Image.composite(a, Image.new("L", a.size, 0), n.point(lambda v: 255 if v > 150 else 0)))
    im.save(os.path.join(OUT, "delmar_wall.png"))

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

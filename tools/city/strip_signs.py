"""STRIP CENTRE SIGNS (2026-12-21): 24 shop signs with generic trade words, code-drawn (no brand, no business name, no photo), as
pieces of the building kit (CityPropKit.Bldg.cs kinds StripSign0..): a shallow lit cabinet each, on one 2048 x 1024 sheet.
The covered walks of Charlotte's strip centres stood under a blank panel; a row of shops without a sign reads as empty.

  py tools/city/strip_signs.py <kit staging folder>     -> strip_sign_00..23.kit.json/.kit.bin, bk_strip_signs.png, bk_strip_signs_night.png
  py tools/city/strip_signs.py <folder> --sheet x.png   -> also a contact sheet
  py tools/city/strip_signs.py <folder> --words         -> the words below; WITHOUT it the faces carry pack pictures only

PICTURES OR WORDS (2026-12-23). The recorded rule for business signs is "pack faces only", and whether plain trade words drawn by us may
stand on a shop is the owner's to say. So the default sheet has no lettering of ours: a coloured panel in a frame under a lamp bar, with whole
pack pictures where one fits the trade, and the owner's own three made-up shops (--shops <the 4096 x 1024 city_shops.png>, else the small one). The pieces, their places and their order are the same either way: changing over is one texture in the kit and a player build, never
a city bake.

Each sign: 4.4 x 1.1 m, 0.18 m deep; the face is one cell (512 x 128 px: 116 px a metre), the sides plain metal. After dark the
face glows in its own colours (PSX/Lit _NightFace; the mask says how bright: full on the letters and white panels, less on dark
grounds): 1990s fluorescent cabinets and lit letters, no LED.
"""
import json, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

out = sys.argv[1]; os.makedirs(out, exist_ok=True)
F = r"C:\Windows\Fonts"
CW, CH, S = 512, 128, 2
# words, font, style: c = white cabinet with coloured letters, p = coloured panel with light letters, l = lit letters on a dark fascia
SIGNS = [
    ("Nails", "BRUSHSCI.TTF", "c", (200, 30, 90), (250, 248, 240)), ("BARBER SHOP", "ROCKB.TTF", "c", (20, 50, 130), (250, 248, 240)),
    ("DRY CLEANERS", "framd.ttf", "p", (255, 255, 250), (20, 70, 150)), ("COIN LAUNDRY", "ariblk.ttf", "p", (255, 240, 90), (20, 90, 160)),
    ("PIZZA & SUBS", "COOPBL.TTF", "c", (190, 25, 25), (252, 246, 226)), ("HOT WINGS", "impact.ttf", "p", (255, 214, 40), (170, 24, 20)),
    ("BEAUTY SUPPLY", "GOTHICB.TTF", "p", (255, 250, 250), (120, 30, 110)), ("PHARMACY", "trebucbd.ttf", "c", (200, 24, 30), (252, 252, 250)),
    ("TAX SERVICE", "tahomabd.ttf", "p", (250, 250, 250), (25, 85, 55)), ("THRIFT STORE", "ROCKB.TTF", "p", (255, 236, 130), (28, 92, 70)),
    ("HARDWARE", "ariblk.ttf", "l", (255, 60, 40), (46, 44, 42)), ("DISCOUNT TOBACCO", "FRAMDCN.TTF", "p", (255, 220, 60), (24, 24, 28)),
    ("DONUTS", "COOPBL.TTF", "c", (120, 60, 30), (255, 238, 214)), ("TACOS", "GILSANUB.TTF", "p", (255, 250, 225), (196, 70, 18)),
    ("PHONE REPAIR", "bahnschrift.ttf", "l", (250, 250, 250), (36, 48, 70)), ("Hair Salon", "BRUSHSCI.TTF", "l", (255, 210, 235), (52, 40, 48)),
    ("CHINESE FOOD", "BRITANIC.TTF", "c", (185, 20, 20), (255, 236, 150)), ("PAWN SHOP", "impact.ttf", "p", (255, 255, 255), (150, 20, 24)),
    ("PET SUPPLIES", "trebucbd.ttf", "l", (255, 255, 250), (30, 80, 96)), ("FURNITURE", "georgiab.ttf", "l", (255, 236, 190), (60, 44, 34)),
    ("MATTRESSES", "ariblk.ttf", "p", (255, 255, 255), (30, 60, 140)), ("SHOE REPAIR", "ROCKB.TTF", "c", (70, 40, 20), (246, 236, 214)),
    ("FISH MARKET", "arialbd.ttf", "p", (255, 255, 255), (16, 110, 140)), ("DOLLAR DEALS", "impact.ttf", "p", (255, 236, 60), (20, 110, 60)),
]
assert len(SIGNS) == 24
WORDS = "--words" in sys.argv
rng = np.random.default_rng(1221)
W, H = CW * 4, 1024
sheet = Image.new("RGB", (W, H), (120, 120, 118)); mask = np.zeros((H, W), np.float64)


def draw(word, font, style, ink, ground):
    im = Image.new("RGB", (CW * S, CH * S), ground); d = ImageDraw.Draw(im); lit = Image.new("L", im.size, 0); dl = ImageDraw.Draw(lit)
    bd = 7 * S                                         # the retainer frame
    size = int(CH * S * 0.74)
    while size > 10:
        ft = ImageFont.truetype(os.path.join(F, font), size); b = d.textbbox((0, 0), word, font=ft)
        if b[2] - b[0] <= CW * S - bd * 2 - 26 * S and b[3] - b[1] <= CH * S * 0.62: break
        size -= 2
    x = (CW * S - (b[2] - b[0])) // 2 - b[0]; y = (CH * S - (b[3] - b[1])) // 2 - b[1]
    if style == "c":
        d.rectangle([bd * 1.6, bd * 1.6, CW * S - bd * 1.6, CH * S - bd * 1.6], outline=ink, width=3 * S)
        dl.rectangle([0, 0, CW * S, CH * S], fill=235)
    elif style == "p":
        dl.rectangle([0, 0, CW * S, CH * S], fill=150)
        k = tuple(int(c * 0.72) for c in ground); d.rectangle([0, CH * S * 0.80, CW * S, CH * S], fill=k)
    if style == "l":                                   # raised letters: a dark return under each
        d.text((x + 3 * S, y + 3 * S), word, font=ft, fill=tuple(int(c * 0.45) for c in ground))
    d.text((x, y), word, font=ft, fill=ink); dl.text((x, y), word, font=ft, fill=255)
    a = np.asarray(im).astype(np.float64); m = np.asarray(lit).astype(np.float64)
    yy = np.linspace(0, 1, a.shape[0])[:, None]; xx = np.linspace(0, 1, a.shape[1])[None, :]
    if style != "l":
        # three tubes behind the face: a soft banding; a panel seam; the lower edge a little dirty
        tubes = 0.93 + 0.07 * np.cos((yy * 3.0 - 0.5) * 2 * np.pi); a *= tubes[..., None]; m *= tubes
        a[:, int(a.shape[1] * 0.5) - S:int(a.shape[1] * 0.5)] *= 0.90
    a *= (1.0 - 0.10 * np.clip((yy - 0.75) / 0.25, 0, 1))[..., None]
    n = rng.random((a.shape[0] // 8, a.shape[1] // 8)); n = np.asarray(Image.fromarray((n * 255).astype(np.uint8)).resize((a.shape[1], a.shape[0]), Image.BICUBIC)) / 255.0
    a *= (0.965 + 0.07 * n)[..., None]
    im = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)); d = ImageDraw.Draw(im)
    fr = (74, 74, 76) if style != "l" else tuple(int(c * 0.8) for c in ground)
    d.rectangle([0, 0, CW * S - 1, CH * S - 1], outline=fr, width=int(bd * 0.55)); d.line([0, S, CW * S, S], fill=(128, 128, 130), width=S)
    m[:int(bd * 0.55)] = 0; m[-int(bd * 0.55):] = 0; m[:, :int(bd * 0.55)] = 0; m[:, -int(bd * 0.55):] = 0
    return im.resize((CW, CH), Image.LANCZOS), np.asarray(Image.fromarray(np.clip(m, 0, 255).astype(np.uint8)).resize((CW, CH), Image.LANCZOS)).astype(np.float64)


# ---- the faces without words. A row of blank panels reads as a strip where every shop has closed (the coordinator, 2026-12-23), so each one is a
# sign that is in use: a coloured panel in a frame, a lamp bar over it that lights it from above, and, wherever one fits the trade, whole pictures
# out of the city's own sign sheet (signs_atlas.py, composed of the owner's packs) or one of the owner's own three made-up shops (his edits of the
# pack's shop fronts, already on the city's walls: city_shops.png). NOTHING IS LETTERED HERE.
PIC = {   # x, y, w, h on CitySigns.png at 2048, and whether its ground is lifted off
    "banner": (1436, 40, 484, 224, 0), "burgers": (780, 1176, 232, 160, 0), "burger": (520, 1184, 240, 224, 1), "eat": (12, 920, 488, 244, 0), "eat2": (1548, 1180, 232, 142, 0),
    "pizza": (1036, 1180, 232, 232, 1), "pizza2": (1340, 1290, 136, 126, 1), "fruit": (1546, 1434, 236, 240, 1), "shirt": (1304, 1482, 88, 80, 1), "tv": (1416, 1480, 100, 84, 0),
    "radio": (280, 1751, 92, 57, 0), "drinks": (532, 1836, 100, 84, 1), "wheel": (1042, 1442, 102, 102, 1), "fries": (806, 1346, 176, 74, 1), "gold": (32, 1456, 192, 192, 0),
    "rx": (270, 1522, 232, 108, 0), "palms": (1804, 1234, 232, 174, 0), "desert": (1552, 624, 470, 272, 0), "waffle": (44, 1738, 48, 84, 0), "dance": (1832, 1436, 184, 236, 0),
}
OWN = {"curbkite": (8, 12, 1004, 204), "pawpixel": (2056, 212, 488, 240), "brickmoon": (2560, 28, 508, 420)}   # on city_shops.png at 4096 x 1024; each cell is a front 1.70 times as wide as it is drawn
CRM, WHT, DRK = (250, 244, 226), (246, 246, 242), (30, 30, 34)
FACES = {   # ground, second colour, frame inside the panel (l line, b bands at the ends, d diagonal stripes at the ends, t two-tone), pictures
    0: (CRM, (204, 44, 104), "b", []), 1: (WHT, (30, 56, 140), "d", []), 2: ((26, 78, 158), WHT, "l", ["shirt", "shirt", "shirt"]), 3: ((40, 134, 190), (250, 224, 90), "t", []),
    4: (WHT, (24, 120, 116), "b", ["banner"]), 5: ((236, 206, 120), (150, 30, 24), "l", ["burgers"]), 6: ((104, 34, 98), (244, 214, 236), "l", []), 7: (WHT, (170, 26, 32), "b", ["rx"]),
    8: (WHT, (28, 62, 120), "", ["brickmoon"]), 9: (CRM, (36, 104, 80), "l", ["shirt", "radio", "shirt"]), 10: ((58, 56, 54), (214, 66, 34), "b", ["wheel", "wheel", "wheel"]), 11: ((26, 26, 30), (214, 172, 62), "l", []),
    12: ((250, 238, 200), (130, 62, 30), "l", ["eat"]), 13: ((20, 84, 60), CRM, "l", ["burger", "drinks", "burger"]), 14: ((44, 58, 84), (150, 190, 230), "l", ["radio", "tv", "radio"]),
    15: ((58, 44, 54), (240, 190, 214), "l", ["dance", "palms", "dance"]), 16: ((24, 98, 52), CRM, "l", ["pizza", "pizza2"]), 17: ((120, 22, 26), (226, 184, 72), "l", ["gold", "radio", "gold"]),
    18: (WHT, (30, 90, 160), "", ["pawpixel"]), 19: ((74, 54, 40), (232, 208, 160), "l", ["desert", "palms"]), 20: ((32, 60, 136), WHT, "b", []), 21: ((38, 40, 60), WHT, "", ["curbkite"]),
    22: ((30, 104, 58), CRM, "l", ["fruit"]), 23: ((226, 178, 60), (150, 30, 24), "l", ["drinks", "shirt", "waffle", "fries"]),
}
_atlas = _own = None


def lift(q):
    """A picture off the plain ground it stands on: only the ground that reaches the edge goes, so nothing of it shows on another colour."""
    a = np.asarray(q).astype(np.float64); rim = np.concatenate([a[0], a[-1], a[:, 0], a[:, -1]]); g = np.median(rim, axis=0)
    near = np.abs(a - g).max(axis=2) < 26; out = np.zeros(near.shape, bool); out[0], out[-1], out[:, 0], out[:, -1] = near[0], near[-1], near[:, 0], near[:, -1]
    while True:
        k = out.copy(); k[1:] |= out[:-1]; k[:-1] |= out[1:]; k[:, 1:] |= out[:, :-1]; k[:, :-1] |= out[:, 1:]; k &= near
        if (k == out).all(): break
        out = k
    al = np.asarray(Image.fromarray(((~out) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))).astype(np.float64)
    return Image.fromarray(np.dstack([a, np.clip((al - 110) * 1.8, 0, 255)]).astype(np.uint8), "RGBA")


def picture(i, word, font, style, ink, ground):
    """Sign i without its word."""
    global _atlas, _own
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PSXRacing", "Art", "City")
    if _atlas is None:
        _atlas = Image.open(os.path.join(here, "Signs", "CitySigns.png")).convert("RGB"); assert _atlas.width == 2048, "signs_atlas.py first"
        p = sys.argv[sys.argv.index("--shops") + 1] if "--shops" in sys.argv else ""
        _own = Image.open(p if os.path.isfile(p) else os.path.join(here, "city_shops.png")).convert("RGB").resize((4096, 1024), Image.LANCZOS)
    g, k2, how, names = FACES[i]
    if names and names[0] in OWN:                        # the owner's own faces run out into a panel of their own colour
        x, y, w, h = OWN[names[0]]; g = tuple(int(v) for v in np.median(np.asarray(_own.crop((x + 4, y + h // 3, x + 14, y + h - h // 4))).reshape(-1, 3), axis=0) * 1.04)
    im, m = draw("", font, "p", ink, g); a = np.asarray(im).astype(np.float64)
    a[int(CH * 0.79):] = a[int(CH * 0.79) - 24:int(CH * 0.79) - 24 + 1]   # (no skirt)
    im = Image.fromarray(a.astype(np.uint8)); d = ImageDraw.Draw(im)
    top = 15                                             # under the lamp bar
    if how == "l":
        d.rectangle([12, top + 5, CW - 13, CH - 11], outline=k2, width=3)
    elif how == "b":
        d.rectangle([4, top, 44, CH - 5], fill=k2); d.rectangle([CW - 45, top, CW - 5, CH - 5], fill=k2); d.line([54, top, 54, CH - 5], fill=k2, width=3); d.line([CW - 55, top, CW - 55, CH - 5], fill=k2, width=3)
    elif how == "t":
        d.rectangle([4, int(CH * 0.60), CW - 5, CH - 5], fill=k2); d.line([4, int(CH * 0.54), CW - 5, int(CH * 0.54)], fill=k2, width=3)
    elif how == "d":
        st = Image.new("RGB", (120 * S, CH * S), WHT); ds = ImageDraw.Draw(st)
        for q in range(-2, 9):
            for w0, col in ((0, (184, 30, 36)), (22, (30, 56, 140))): x = (q * 44 + w0) * S; ds.polygon([(x, CH * S), (x + 12 * S, CH * S), (x + 60 * S, 0), (x + 48 * S, 0)], fill=col)
        st = st.resize((120, CH), Image.LANCZOS).crop((0, top, 120, CH - 5)); im.paste(st, (5, top)); im.paste(st, (CW - 125, top))
    y0, y1 = top + 11, CH - 17; pics = []
    for n in names:
        if n in OWN:
            x, y, w, h = OWN[n]; q = _own.crop((x, y, x + w, y + h)); q = q.resize((round(w * 1.70), h), Image.LANCZOS); y0, y1 = top + 1, CH - 6
        else:
            x, y, w, h, up = PIC[n]; q = _atlas.crop((x, y, x + w, y + h)); q = lift(q) if up else q
        pics.append(q)
    if pics:
        hh = y1 - y0; gap = 26; room = CW - 44 - (90 if how == "b" else 0); ws = [q.width * hh / q.height for q in pics]
        k = min(1.0, (room - gap * (len(pics) - 1)) / sum(ws)); x = (CW - sum(ws) * k - gap * (len(pics) - 1)) / 2
        for q, w in zip(pics, ws):
            z = q.resize((max(1, round(w * k)), max(1, round(hh * k))), Image.LANCZOS); at = (round(x), round((y0 + y1) / 2 - z.height / 2))
            im.paste(z, at, z if z.mode == "RGBA" else None); x += w * k + gap
    # the lamp bar over it, and its light falling down the face
    a = np.asarray(im).astype(np.float64); yy = np.clip((np.arange(CH) - top) / (CH - top), 0, 1)[:, None]
    fall = 1.10 - 0.20 * yy; a *= fall[..., None]; a[:top - 2] = (58, 58, 60); a[top - 2:top + 1] = (30, 30, 32); a[2:4] = (120, 120, 122)
    m = np.where(np.arange(CH)[:, None] >= top + 1, 235 - 120 * yy, 0) * np.ones((1, CW)); m[:, :4] = 0; m[:, -4:] = 0; m[-4:] = 0; a[:, :4] = (74, 74, 76); a[:, -4:] = (74, 74, 76); a[-4:] = (74, 74, 76)
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)), m


for i, sg in enumerate(SIGNS):
    im, m = draw(*sg) if WORDS else picture(i, *sg); cx, cy = (i % 4) * CW, (i // 4) * CH
    sheet.paste(im, (cx, cy)); mask[cy:cy + CH, cx:cx + CW] = m
# the cabinets' metal sides: a plain strip under the cells
r = np.asarray(sheet).copy(); r[24 // 4 * CH:] = (np.array([112, 112, 110]) * (0.94 + 0.1 * rng.random((H - 6 * CH, W, 1)))).astype(np.uint8)
Image.fromarray(r).save(os.path.join(out, "bk_strip_signs.png"))
g = np.zeros((H // 2, W // 2, 4), np.uint8); m2 = np.asarray(Image.fromarray(mask.astype(np.uint8)).resize((W // 2, H // 2), Image.BOX)); g[..., 0] = m2; g[..., 3] = 255; g[..., 1] = 60
Image.fromarray(g, "RGBA").save(os.path.join(out, "bk_strip_signs_night.png"))

# ---- the pieces: a box (front, top, bottom, two sides), its back open against the wall; x -2.2..2.2, y 0..1.1, z 0..0.18 (front +Z)
w, h, dp = 2.2, 1.1, 0.18
for i in range(24):
    e = 1.5
    u0, u1 = ((i % 4) * CW + e) / W, ((i % 4 + 1) * CW - e) / W; v1, v0 = 1 - ((i // 4) * CH + e) / H, 1 - ((i // 4 + 1) * CH - e) / H
    mu, mv = 0.5, 1 - (6 * CH + 60) / H
    P, N, U, T = [], [], [], []

    def quad(a, b, c, d, n, uv):
        k = len(P); P.extend([a, b, c, d]); N.extend([n] * 4); U.extend(uv)
        # Unity: the front is the side a clockwise triangle is seen from
        q = np.cross(np.subtract(b, a), np.subtract(c, a)); T.extend([k, k + 1, k + 2, k, k + 2, k + 3] if np.dot(q, n) > 0 else [k, k + 2, k + 1, k, k + 3, k + 2])
    m4 = [(mu, mv)] * 4
    # (seen from +Z in Unity's left-handed space, +X is on the LEFT: the word starts at +X)
    quad((w, 0, dp), (-w, 0, dp), (-w, h, dp), (w, h, dp), (0, 0, 1), [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    full = (P[:], N[:], U[:], T[:])
    quad((w, h, dp), (-w, h, dp), (-w, h, 0), (w, h, 0), (0, 1, 0), m4); quad((w, 0, 0), (-w, 0, 0), (-w, 0, dp), (w, 0, dp), (0, -1, 0), m4)
    quad((w, 0, 0), (w, 0, dp), (w, h, dp), (w, h, 0), (1, 0, 0), m4); quad((-w, 0, dp), (-w, 0, 0), (-w, h, 0), (-w, h, dp), (-1, 0, 0), m4)
    blob = bytearray(); lods = []
    for (p, n, u, t) in ((P, N, U, T), (P, N, U, T), full):
        rec = dict(verts=len(p), at=len(blob), subs=[])
        blob += np.array(p, "<f4").tobytes() + np.array(n, "<f4").tobytes() + np.array(u, "<f4").tobytes() + np.tile(np.array([128, 128, 128, 0], np.uint8), (len(p), 1)).tobytes()
        rec["subs"].append(dict(mat="bk_strip_signs", at=len(blob), n=len(t))); blob += np.array(t, "<i4").tobytes(); lods.append(rec)
    nm = f"strip_sign_{i:02d}"
    json.dump(dict(name=nm, lods=lods, mats=[dict(key="bk_strip_signs", tex="bk_strip_signs", wrap="clamp", mask=False, emit=False)], boxes=[]), open(os.path.join(out, nm + ".kit.json"), "w"))
    open(os.path.join(out, nm + ".kit.bin"), "wb").write(bytes(blob))
print("KIT signs: 24 pieces, 10 / 10 / 2 triangles, sheet 2048 x 1024")
if "--sheet" in sys.argv:
    Image.fromarray(r).save(sys.argv[sys.argv.index("--sheet") + 1])

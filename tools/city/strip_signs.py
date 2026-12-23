"""STRIP CENTRE SIGNS (2026-12-21): 24 shop signs with generic trade words, code-drawn (no brand, no business name, no photo), as
pieces of the building kit (CityPropKit.Bldg.cs kinds StripSign0..): a shallow lit cabinet each, on one 2048 x 1024 sheet.
The covered walks of Charlotte's strip centres stood under a blank panel; a row of shops without a sign reads as empty.

  py tools/city/strip_signs.py <kit staging folder>     -> strip_sign_00..23.kit.json/.kit.bin, bk_strip_signs.png, bk_strip_signs_night.png
  py tools/city/strip_signs.py <folder> --sheet x.png   -> also a contact sheet
  py tools/city/strip_signs.py <folder> --words         -> the words below; WITHOUT it the faces carry pack pictures only

PICTURES OR WORDS (2026-12-23). The recorded rule for business signs is "pack faces only", and whether plain trade words drawn by us may
stand on a shop is the owner's to say. So the default sheet has no lettering of ours: a pack picture on the trade's own colours, or a plain
cabinet. The pieces, their places and their order are the same either way: changing over is one texture in the kit and a player build, never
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


# ---- the faces without words: whole pictures out of the city's own sign sheet (signs_atlas.py, composed of the owner's packs), each on the
# ground it already stands on there
PIC = {   # x, y, w, h on CitySigns.png at 2048
    "pizza": (1028, 1172, 248, 248), "banner": (1396, 40, 556, 224), "burgers": (780, 1176, 232, 160), "burger": (520, 1184, 240, 224), "eat": (8, 920, 496, 240),
    "fruit": (1540, 1428, 248, 248), "shirt": (1298, 1478, 104, 88), "tv": (1414, 1478, 104, 88), "radio": (274, 1734, 104, 88), "drinks": (530, 1834, 104, 88), "wheel": (1040, 1440, 108, 108),
}
FACES = {4: ["banner"], 5: ["burgers"], 9: ["shirt", "shirt", "shirt"], 12: ["eat"], 13: ["burger", "burger"], 14: ["radio", "tv"], 16: ["pizza"], 18: ["fruit"], 19: ["tv"], 22: ["fruit"], 21: ["wheel"], 23: ["drinks", "shirt"]}
_atlas = None


def picture(i, word, font, style, ink, ground):
    """Sign i without its word: its pictures side by side, whole, or a plain cabinet with a band in the trade's second colour."""
    global _atlas
    if _atlas is None:
        _atlas = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PSXRacing", "Art", "City", "Signs", "CitySigns.png")).convert("RGB")
        assert _atlas.width == 2048, "signs_atlas.py first"
    names = FACES.get(i, [])
    pics = [_atlas.crop((x, y, x + w, y + h)) for x, y, w, h in (PIC[n] for n in names)]
    g = tuple(int(v) for v in np.median(np.asarray(pics[0])[:3].reshape(-1, 3), axis=0)) if pics else (ground if style != "l" else tuple(min(255, int(c * 1.5)) for c in ground))
    im, m = draw("", font, "p" if not pics else "c", g if pics else ink, g)
    d = ImageDraw.Draw(im)
    if not pics:
        d.rectangle([6, int(CH * 0.62), CW - 7, int(CH * 0.80)], fill=ink)
        return im, m
    hh = CH - 14; xs = sum(round(q.width * hh / q.height) for q in pics) + 18 * (len(pics) - 1); x = (CW - xs) // 2
    for q in pics:
        w_ = round(q.width * hh / q.height); im.paste(q.resize((w_, hh), Image.LANCZOS), (x, 7)); x += w_ + 18
    return im, m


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

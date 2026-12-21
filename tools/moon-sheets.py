"""The moon's review sheet from the game's own frames (Editor/MoonShots.cs): OLD | NEW, the disc cut out at its real
pixels, the phases, and the night's brightness in numbers against the dark-night targets.

  py -I tools/moon-sheets.py <sandbox> <out dir> [tier words for the caption]
"""
import os
import re
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sandbox, out = sys.argv[1], sys.argv[2]
TIER = sys.argv[3] if len(sys.argv) > 3 else "PC look, HD tier"
SH = os.path.join(sandbox, "Screenshots")
log = open(os.path.join(sandbox, "moon.log"), encoding="utf-8", errors="replace").read()
os.makedirs(out, exist_ok=True)


def font(size, bold=False):
    try:
        return ImageFont.truetype("arialbd.ttf" if bold else "arial.ttf", size)
    except OSError:
        return ImageFont.load_default()


F, FB, FT = font(20), font(24, True), font(34, True)
INK, DIM, BG = (236, 236, 236), (176, 176, 184), (14, 14, 18)
at = {}
for m in re.finditer(r"FRAME (\S+)\.png .*?moon at (-?[\d.]+) (-?[\d.]+) (\w+) radius ([\d.]+)", log):
    at[m[1]] = (float(m[2]), float(m[3]), m[4] == "front", float(m[5]))
note = {}
for m in re.finditer(r"\[Moon\] (\w+) (\w+) (\w+): (\d{4}-\d\d-\d\d \d\d:\d\d)  alt (\S+)  az (\S+)  lit (\S+) (\w+)  age (\S+)d", log):
    note[(m[1], m[2])] = f"{m[4]}, {m[7]} lit {m[8]}, real height {m[5]} deg"


def load(name):
    p = os.path.join(SH, name + ".png")
    return Image.open(p).convert("RGB") if os.path.exists(p) else None


def disc(name, box=150):
    """The moon cut out of a frame at the frame's own pixels: (crop, disc width in pixels)."""
    im = load(name)
    if im is None or name not in at or not at[name][2]:
        return None, 0
    x, y, _, r = at[name]
    cx, cy = x * im.width, y * im.height
    return im.crop((int(cx - box / 2), int(cy - box / 2), int(cx + box / 2), int(cy + box / 2))), round(2 * r * im.height)


def brightest(name, box=150):
    """The OLD disc: found by its light (it was part of the photograph)."""
    im = load(name)
    if im is None:
        return None, 0
    y = np.asarray(im).astype(np.float32) @ [0.299, 0.587, 0.114]
    top = y[: int(im.height * 0.55)]
    ys, xs = np.nonzero(top >= max(200.0, top.max() * 0.94))
    if len(ys) == 0:
        return None, 0
    cx, cy = np.median(xs), np.median(ys)
    return im.crop((int(cx - box / 2), int(cy - box / 2), int(cx + box / 2), int(cy + box / 2))), int(np.ptp(xs[np.abs(ys - cy) < 3]) + 1) if (np.abs(ys - cy) < 3).any() else 0


# ---- the night's brightness (colour_stats.py's "night" words: unlit road <= 12, sky 6-24, median <= 22, >= 45 % under 20)
rows = []
for f in sorted(os.listdir(SH)):
    if not f.startswith("moon_") or not f.endswith(".png") or "phase" in f or "_drv" in f:
        continue
    im = load(f[:-4])
    y = np.asarray(im).astype(np.float32) @ [0.299, 0.587, 0.114]
    h, w = y.shape
    rows.append(f"{f[:-4]:46s} median {np.median(y):5.1f}  under 20 {100 * (y < 20).mean():4.0f} %  sky top {np.median(y[: h // 8]):5.1f}  "
                f"verge left {np.median(y[int(h * .62):int(h * .78), : int(w * .16)]):5.1f}  verge right {np.median(y[int(h * .62):int(h * .78), int(w * .84):]):5.1f}  "
                f"beam {np.percentile(y[int(h * .55):int(h * .75), int(w * .35):int(w * .65)], 80):5.1f}")
open(os.path.join(out, "moon_frame_stats.txt"), "w").write("\n".join(rows) + "\n")

# ---- the sheet
W, P = 1240, 16
H = W * 9 // 16
blocks = []


def pair(title, a, b, la, lb):
    ia, ib = load(a), load(b)
    if ia is None or ib is None:
        print("missing", a if ia is None else b)
        return
    im = Image.new("RGB", (2 * W + 3 * P, H + 74), BG)
    d = ImageDraw.Draw(im)
    d.text((P, 4), title, font=FB, fill=INK)
    im.paste(ia.resize((W, H), Image.LANCZOS), (P, 66)); im.paste(ib.resize((W, H), Image.LANCZOS), (2 * P + W, 66))
    d.text((P, 38), la, font=F, fill=DIM); d.text((2 * P + W, 38), lb, font=F, fill=DIM)
    blocks.append(im)


V = [v for v in ("LakeLure", "Charlotte") if load(f"moon_{v}_oldbest_chase_old") or load(f"moon_{v}_default_chase_new")]
NAME = {"LakeLure": "LAKE LURE", "Charlotte": "CHARLOTTE"}
for v in V:
    pair(f"{NAME[v]}, NIGHT, chase camera", f"moon_{v}_oldbest_chase_old", f"moon_{v}_default_chase_new",
         "OLD: the same white disc, the same size and place every night", f"NEW: {note.get((v, 'default'), '')}")
    pair(f"{NAME[v]}, NIGHT, a low moon", f"moon_{v}_oldbest_driver_old", f"moon_{v}_lowamber_driver_new",
         "OLD: driver's eye", f"NEW: driver's eye, {note.get((v, 'lowamber'), '')}")

# the discs at the frame's own pixels, 3 times enlarged
cells = []
for v in V:
    c, n = brightest(f"moon_{v}_oldbest_chase_old")
    if c is not None:
        cells.append((c, f"OLD, {NAME[v].title()}: {n} px"))
for v in V:
    for tag, word in (("default", "nearly full"), ("lowamber", "low, waning"), ("wintfull", "full, winter"), ("half", "half, setting"),
                      ("duskcres", "crescent at dusk"), ("sunsetcres", "crescent at sunset"), ("dawncres", "crescent at dawn")):
        c, n = disc(f"moon_{v}_{tag}_chase_new")
        if c is not None:
            cells.append((c, f"NEW, {word}: {n} px"))
cells = cells[:12]
if cells:
    k = 6
    s = (2 * W + 3 * P - (k + 1) * P) // k
    n = (len(cells) + k - 1) // k
    im = Image.new("RGB", (2 * W + 3 * P, n * (s + 40) + 44), BG)
    d = ImageDraw.Draw(im)
    d.text((P, 4), "THE MOON CUT OUT OF THOSE 1920 x 1080 FRAMES, every pixel enlarged", font=FB, fill=INK)
    for i, (c, t) in enumerate(cells):
        x, y = P + (i % k) * (s + P), 40 + (i // k) * (s + 40)
        im.paste(c.resize((s, s), Image.NEAREST), (x, y))
        d.text((x, y + s + 6), t, font=F, fill=DIM)
    blocks.append(im)

names = [(f"moon_phase{i}", t) for i, t in enumerate(("new", "crescent", "first quarter", "gibbous", "full", "gibbous", "last quarter", "crescent"))]
names += [("moon_low", "low"), ("moon_high", "high"), ("moon_closest", "closest"), ("moon_farthest", "farthest")]
ims = [(load(n), t) for n, t in names]
ims = [(i, t) for i, t in ims if i is not None]
if ims:
    k = 6
    s = (2 * W + 3 * P - (k + 1) * P) // k
    im = Image.new("RGB", (2 * W + 3 * P, ((len(ims) + k - 1) // k) * (s + 40) + 44), BG)
    d = ImageDraw.Draw(im)
    d.text((P, 4), "NEW THROUGH A LONG LENS: the phases of one month, then low / high and closest / farthest (same lens)", font=FB, fill=INK)
    for i, (c, t) in enumerate(ims):
        q = min(c.width, c.height)
        c = c.crop(((c.width - q) // 2, (c.height - q) // 2, (c.width + q) // 2, (c.height + q) // 2)).resize((s, s), Image.LANCZOS)
        x, y = P + (i % k) * (s + P), 40 + (i // k) * (s + 40)
        im.paste(c, (x, y)); d.text((x, y + s + 6), t, font=F, fill=DIM)
    blocks.append(im)

head = Image.new("RGB", (2 * W + 3 * P, 92), BG)
d = ImageDraw.Draw(head)
d.text((P, 8), "THE MOON    OLD | NEW", font=FT, fill=INK)
d.text((P, 56), f"Game frames, 1920 x 1080, {TIER}. Look at the disc, the sky round it and the light on the land.", font=F, fill=DIM)
blocks.insert(0, head)
sheet = Image.new("RGB", (2 * W + 3 * P, sum(b.height for b in blocks) + P), BG)
y = 0
for b in blocks:
    sheet.paste(b, (0, y)); y += b.height
sheet.save(os.path.join(out, "Moon_OLD_NEW.png"))
print("sheet", sheet.size, "|", len(at), "frames with a moon,", len(rows), "measured")

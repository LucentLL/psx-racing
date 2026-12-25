"""The street outside the rooms' doors in summer and winter, made from the fall pictures (envpacks2-1224): the leaves are found in the noon
picture by their colour, turned green for summer, and for winter taken away: bare boughs drawn in the crown's own shape, sky between them.
A stand-in until the street is photographed again in both seasons (CityRefSpots.RoomView1224, PSX_RV_SEASONS=winter,summer).

    py tools/env-rooms-seasons.py <folder with street_main_fall_noon.png ...>
"""
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

D = sys.argv[1]
HOURS = ("dawn", "noon", "sunset", "night")
# where trees with leaves stand, in the picture's own pixels (3072 wide): brick is as red as an oak, so the walls stay out of it by hand
SPOTS = {"main": [(150, 330, 232, 400), (1735, 180, 1874, 380), (1874, 180, 2020, 318), (2075, 185, 2226, 322), (2840, 320, 3010, 392)],
         "service": [(1388, 270, 1548, 385), (1548, 255, 1745, 346), (2925, 290, 3014, 420)]}
rgb = lambda a: a[..., :3].astype(np.float32)
def soft(a, s): return np.asarray(Image.fromarray(np.clip(a * 255, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(s)), np.float32) / 255

def leaves(a, spots):
    c = rgb(a) / 255; mx, mn = c.max(-1), c.min(-1); sat = (mx - mn) / np.maximum(mx, 1e-3)
    m = (sat > 0.42) & (c[..., 0] > c[..., 2] * 1.5) & (c[..., 1] > c[..., 2] * 1.05) & (c[..., 0] > c[..., 1] * 1.04) & (a[..., 3] > 40)   # (a fir is greener than it is red: it stays)
    box = np.zeros(m.shape, bool)
    for x0, y0, x1, y1 in spots: box[y0:y1, x0:x1] = True
    m = (m & box).astype(np.float32)
    # closed over the dark between the leaves; wires and poles are as brown, but too thin to make a crown
    return np.clip((soft(m, 3.5) - 0.30) * 5, 0, 1) * np.clip(soft(m, 1.4) * 2.4, 0, 1) * box

def boughs(shape, mask, spots, seed):
    K = 3; h, w = shape; im = Image.new("L", (w * K, h * K), 0); d = ImageDraw.Draw(im); twi = Image.new("L", (w * K, h * K), 0); tw = ImageDraw.Draw(twi); rnd = random.Random(seed)
    def limb(x, y, a, l, r, n):
        for _ in range(3):
            x1, y1 = x + math.cos(a) * l / 3, y - math.sin(a) * l / 3
            d.line([(x * K, y * K), (x1 * K, y1 * K)], fill=255, width=max(1, int(r * K))); x, y = x1, y1; a += rnd.uniform(-0.16, 0.16)
        if n == 0: return
        for s in ((-1, 1) if n > 1 else (-1, 0, 1)): limb(x, y, a + s * rnd.uniform(0.28, 0.62) + 0.10 * math.cos(a), l * rnd.uniform(0.66, 0.84), r * 0.62, n - 1)
    for x0, y0, x1, y1 in spots:
        cols = np.where(mask[y0:y1, x0:x1].max(0) > 0.5)[0]
        if len(cols) == 0: continue
        for run in np.split(cols, np.where(np.diff(cols) > 6)[0] + 1):
            L, R = x0 + run[0], x0 + run[-1] + 1
            for part in range(max(1, round((R - L) / 90))):   # a wide run is a row of trees
                n = max(1, round((R - L) / 90)); a, b = L + (R - L) * part // n, L + (R - L) * (part + 1) // n
                rows = np.where(mask[y0:y1, a:b].max(1) > 0.5)[0]
                if len(rows) < 6: continue
                top, foot = y0 + rows[0], y0 + rows[-1]; H = foot - top
                for k in range(max(1, int((b - a) / max(H * 0.75, 12)))):
                    cx = a + (b - a) * (k + 0.5) / max(1, int((b - a) / max(H * 0.75, 12)))
                    limb(cx, foot + 2, math.pi / 2 + rnd.uniform(-0.06, 0.06), H * 0.30, max(1.0, H * 0.028), 6 if H > 60 else 5)
                # the twigs: short strokes that fan out from the trunk, as many as the crown has room for
                ys, xs = np.where(mask[top:foot, a:b] > 0.5); cx = (a + b) / 2
                for i in rnd.choices(range(len(xs)), k=int(len(xs) * 0.30)):
                    x, y = a + xs[i], top + ys[i]; t = math.atan2(foot - H * 0.12 - y, x - cx) + rnd.uniform(-0.55, 0.55); l = rnd.uniform(4, 11) * (H / 110 + 0.35)
                    tw.line([((x - math.cos(t) * l / 2) * K, (y + math.sin(t) * l / 2) * K), ((x + math.cos(t) * l / 2) * K, (y - math.sin(t) * l / 2) * K)], fill=rnd.randint(120, 255), width=2)
    return tuple(np.asarray(q.resize((w, h), Image.LANCZOS), np.float32) / 255 for q in (im, twi))

n = 0
for place, spots in SPOTS.items():
    f = os.path.join(D, "street_%s_fall_noon.png" % place)
    if not os.path.exists(f): print("no", f); continue
    noon = np.asarray(Image.open(f).convert("RGBA")); m = leaves(noon, spots); b, t = boughs(m.shape, m, spots, 7)
    wide = soft((m > 0.4).astype(np.float32), 3.0); b = b * np.clip(wide * 3, 0, 1)
    lum0 = (rgb(noon) @ np.array([.3, .59, .11], np.float32)); t = t * np.clip(wide * 2 - 0.3, 0, 1); ref = max(20.0, float((lum0 * m).sum() / max(m.sum(), 1)))
    # leaves the crown's mask left standing, at its rim and between the houses under it: as yellow as they are (brick is redder, a wall paler)
    c1 = rgb(noon) / 255; box = np.zeros(m.shape, bool); mx, mn = c1.max(-1), c1.min(-1)
    for x0, y0, x1, y1 in spots: box[y0:y1 + 46, max(0, x0 - 12):x1 + 12] = True
    left = ((mx - mn) / np.maximum(mx, 1e-3) > 0.36) & (c1[..., 0] > c1[..., 1]) & (c1[..., 0] < c1[..., 1] * 1.55) & (c1[..., 1] > c1[..., 2] * 1.15) & box
    left = np.clip(soft(left.astype(np.float32), 1.0) * 2.2, 0, 1) * (1 - m)
    # how deep in its crown a spot lies (0 at its top, 1 at its foot), tree by tree: the foot stands before houses and other trees, never before the sky
    deep = np.zeros(m.shape, np.float32)
    for x0, y0, x1, y1 in spots:
        on = m[y0:y1, x0:x1] > 0.4; some = on.any(0); hi = np.where(some, on.argmax(0), 0); lo = np.where(some, on.shape[0] - 1 - on[::-1].argmax(0), 1)
        k = np.ones(31) / 31; w8 = np.maximum(np.convolve(some.astype(float), k, "same"), 1e-3); hi, lo = np.convolve(hi * some, k, "same") / w8, np.convolve(lo * some, k, "same") / w8
        deep[y0:y1, x0:x1] = np.clip((np.arange(y1 - y0)[:, None] - hi) / np.maximum(lo - hi, 1), 0, 1)
    foot = np.clip((deep - 0.66) / 0.30, 0, 1); foot = foot * foot * (3 - 2 * foot); edge = np.clip(soft((m > 0.4).astype(np.float32), 11) * 2.4 - 1.05, 0, 1)
    rng = np.random.default_rng(3); grain = soft(rng.random(m.shape).astype(np.float32), 5)
    grain = np.clip((grain - 0.5) * 12 + 0.5, 0, 1)
    # (lawns: warm-season grass sleeps from November to April, straw with a little green left at the roots; the firs keep theirs)
    q = rgb(noon).astype(np.float32); lawn = np.clip(((q[..., 1] - np.maximum(q[..., 0], q[..., 2])) / (q[..., 1] + 1) - 0.10) / 0.12, 0, 1) * np.clip((lum0 - 52) / 20, 0, 1) * (1 - m)
    lawn = np.clip(soft(lawn, 1.2) * 1.3 - 0.1, 0, 1) * (0.68 + 0.22 * grain)
    for h in HOURS:
        p = os.path.join(D, "street_%s_fall_%s.png" % (place, h))
        if not os.path.exists(p): continue
        a = np.asarray(Image.open(p).convert("RGBA")).astype(np.float32); lum = rgb(a) @ np.array([.3, .59, .11], np.float32)
        # (a lamp's glare over the leaves stays as it is: it has blue in it, the leaves have none)
        glare = 1 - np.clip((a[..., :3].min(-1) - 70) / 50, 0, 1); mm = m * glare
        # summer: the same light on green leaves
        s = a.copy(); s[..., :3] += (np.stack([lum * 0.74, lum * 1.06, lum * 0.42], -1) - s[..., :3]) * mm[..., None]
        Image.fromarray(np.clip(s, 0, 255).astype(np.uint8)).save(os.path.join(D, "street_%s_summer_%s.png" % (place, h)), optimize=False)
        # winter: a crown is a haze of twigs in its own shape, thinner at its edge, boughs in it, the sky through it
        around = (soft(lum / 255 * mm, 9) * 255 + 0.5) / (soft(mm, 9) + 0.02) / ref
        dim = 0.85 + 0.25 * grain
        w = a.copy()
        haze = np.stack([around * 80, around * 71, around * 65], -1) * dim[..., None]; bark = np.stack([around * 62, around * 54, around * 48], -1)
        c = haze + (bark - haze) * b[..., None]; c = c * (1 - 0.42 * foot[..., None]); w[..., :3] += (c - w[..., :3]) * mm[..., None]
        w[..., :3] += (np.stack([lum * 1.17, lum * 1.03, lum * 0.70], -1) - w[..., :3]) * (lawn * (1 - mm))[..., None]
        w[..., :3] += (np.stack([lum * 0.80, lum * 0.72, lum * 0.66], -1) - w[..., :3]) * (left * glare)[..., None]
        inner = np.clip(soft(m, 7) * 1.5 - 0.35, 0, 1)
        # (lit from below by a street lamp a crown is a few bright twigs on black, no ball)
        dark = {"night": 0.50, "dawn": 0.80}.get(h, 1.0)
        cover = np.maximum(b * (0.55 + 0.45 * edge), (0.03 + 0.24 * inner * edge + 0.62 * t * (0.30 + 0.70 * edge)) * dark)
        cover = np.maximum(cover, foot * (0.80 + 0.20 * t))
        w[..., 3] = a[..., 3] * (1 - mm) + 255 * mm * np.clip(cover, 0, 1)
        Image.fromarray(np.clip(w, 0, 255).astype(np.uint8)).save(os.path.join(D, "street_%s_winter_%s.png" % (place, h)), optimize=False); n += 2
print("env-rooms-seasons: ok,", n, "pictures"); sys.exit(0 if n else 1)

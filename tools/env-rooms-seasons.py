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
# the line under which something stands behind the crowns (a roof, a wall, darker trees), read off the fall noon picture: no sky through a tree below it
BEHIND = {"main": [(150, 374), (179, 374), (183, 345), (232, 345), (1745, 352), (1760, 348), (1785, 335), (1800, 330), (1830, 322), (1860, 322), (1878, 318), (1890, 312), (1915, 310),
                   (1925, 311), (1945, 312), (1968, 312), (1980, 312), (1993, 302), (2004, 294), (2020, 294), (2075, 306), (2130, 306), (2140, 309), (2150, 311), (2165, 312), (2200, 307), (2226, 302),
                   (2865, 362), (2900, 362), (2920, 352), (2940, 348), (3010, 350)],
          "service": [(1385, 326), (1436, 326), (1465, 344), (1475, 344), (1505, 304), (1545, 304), (1560, 334), (1578, 341), (1582, 334), (1600, 330), (1635, 326), (1645, 321), (1718, 321),
                      (1724, 330), (1745, 334), (2925, 340), (2948, 340), (2952, 334), (3014, 334)]}
# poles, arms, wires and the tips of firs in front of the leaves or beside them: they stay (width, points)
KEEP = {"main": [(3, (171, 330), (171, 366)), (3, (179, 342), (179, 393)), (4, (1878, 260), (1878, 380)), (3, (1837, 279), (1837, 375)), (3, (1828, 281), (1846, 281)), (3, (1866, 262), (1890, 262)),
                 (3, (1848, 297), (1880, 298)), (2, (1838, 279), (1870, 261), (1914, 236), (1945, 211), (1971, 191)), (2, (1840, 282), (1860, 277), (1880, 267), (1915, 250), (1960, 222), (2023, 179)),
                 (2, (1838, 294), (1855, 291), (1880, 277), (1915, 262), (1960, 234), (2023, 192)), (3, (1962, 247), (2023, 249)), (9, (1999, 246), (2002, 262), (2008, 290)), (4, (2871, 328), (2871, 388)), (3, (2970, 336), (2970, 388))],
        "service": [(4, (1579, 270), (1579, 385)), (3, (1579, 271), (1660, 276), (1760, 281)), (3, (1586, 307), (1586, 340)), (2, (1582, 311), (1640, 315)), (5, (1561, 286), (1561, 310)), (6, (1668, 265), (1668, 285))]}
# scraps of green leaves the colour test misses; and what is no tree though it is red or yellow: a stop sign, brick, the road's lines
ALSO = {"main": [(6, (1804, 332), (1811, 316), (1819, 306)), (8, (2101, 293), (2101, 307))], "service": []}
NEVER = {"main": [(130, 394, 260, 424), (2840, 389, 3030, 424)], "service": [(2976, 372, 2996, 424), (3014, 260, 3072, 440), (2925, 398, 3072, 440)]}
def lines(shape, ls):
    im = Image.new("L", (shape[1] * 2, shape[0] * 2), 0); d = ImageDraw.Draw(im)
    for wide, *pts in ls: d.line([(x * 2 + 1, y * 2 + 1) for x, y in pts], fill=255, width=wide * 2)
    return np.asarray(im.resize((shape[1], shape[0]), Image.BOX), np.float32) / 255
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
    noon = np.asarray(Image.open(f).convert("RGBA")); m = leaves(noon, spots); m = np.maximum(m, lines(m.shape, ALSO[place]) * (noon[..., 3] > 40))
    for x0, y0, x1, y1 in NEVER[place]: m[y0:y1, x0:x1] = 0
    b, t = boughs(m.shape, m, spots, 7)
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
    rag = (soft(rng.random(m.shape).astype(np.float32), 2.2) - 0.5) * 70   # (a thicket ends in twigs, not at a ruler)
    xs, ys = zip(*BEHIND[place]); back = np.clip((np.arange(m.shape[0])[:, None] - np.interp(np.arange(m.shape[1]), xs, ys)[None] + 9 + rag) / 14, 0, 1).astype(np.float32); back = back * back * (3 - 2 * back)
    keep = lines(m.shape, KEEP[place]) * (m > 0.02); fir = lines(m.shape, [q for q in KEEP[place] if q[0] > 4])[..., None]
    never = np.zeros(m.shape, bool)
    for x0, y0, x1, y1 in NEVER[place]: never[y0:y1, x0:x1] = True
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
        c = haze + (bark - haze) * b[..., None]; c = c * (1 - back * (0.46 - 0.30 * t))[..., None]; w[..., :3] += (c - w[..., :3]) * mm[..., None]
        w[..., :3] += (np.stack([lum * 1.17, lum * 1.03, lum * 0.70], -1) - w[..., :3]) * (lawn * (1 - mm))[..., None]
        w[..., :3] += (np.stack([lum * 0.80, lum * 0.72, lum * 0.66], -1) - w[..., :3]) * (left * glare)[..., None]
        inner = np.clip(soft(m, 7) * 1.5 - 0.35, 0, 1)
        # (lit from below by a street lamp a crown is a few bright twigs on black, no ball)
        dark = {"night": 0.50, "dawn": 0.80}.get(h, 1.0)
        cover = np.maximum(b * (0.55 + 0.45 * edge), (0.03 + 0.24 * inner * edge + 0.62 * t * (0.30 + 0.70 * edge)) * dark)
        cover = np.maximum(cover, back)
        w[..., 3] = a[..., 3] * (1 - mm) + 255 * mm * np.clip(cover, 0, 1)
        w[..., :3] += (np.stack([lum * 0.62, lum * 0.60, lum * 0.58], -1) * (1 - fir) + np.stack([lum * 0.62, lum * 0.70, lum * 0.42], -1) * fir - w[..., :3]) * (keep * glare)[..., None]; w[..., 3] += (a[..., 3] - w[..., 3]) * keep
        w[never] = a[never]
        Image.fromarray(np.clip(w, 0, 255).astype(np.uint8)).save(os.path.join(D, "street_%s_winter_%s.png" % (place, h)), optimize=False); n += 2
print("env-rooms-seasons: ok,", n, "pictures"); sys.exit(0 if n else 1)

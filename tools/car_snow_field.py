"""THE SNOW FIELD (snowcar-1222): Resources/CarSnow/CarSnowField.png, read by PSXCarSnow.cginc (the snow on a
car's paint and glass, and on the cockpit's glass). Drawn by this script alone: no photograph, no pack art.

One seamless tile of SIZE x SIZE texels = TILE_M metres, linear, four fields:
  R, G  two populations of single flakes, as HEIGHTS: 0 bare, a flake's own peak (0.35 .. 1) at its core falling to
        its ragged rim. A threshold sweeping down and up makes each flake land and melt in its own time.
        Diameters 1.6 - 9.5 mm (log-normal, median 3.4): clumps of crystals, broken stars, needles.
  B     the settled film's ORDER: 0 where snow lies first .. 1 where it lies last, ranked over the tile, so "covered
        where B < d" covers the share d of the panel exactly. An even bed of small flakes with faint clumps of
        1 - 4 cm: anything larger is the shader's own, from A at another scale and angle, so the tile never shows
        (a first film with 6 - 20 cm clumps in it read as lichen, and as wallpaper at 2.7 mm a pixel).
  A     a soft low field (6 - 20 cm), ranked too: where drifts lie deeper, where the powder streams.

py -3.14 tools/car_snow_field.py [out.png]      (numpy, scipy, Pillow)
"""
import sys, os
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

SIZE, TILE_M = 1024, 0.40
MM = SIZE / (TILE_M * 1000.0)          # texels a millimetre
rng = np.random.default_rng(12221999)


def blur(a, s): return ndi.gaussian_filter(a, s, mode="wrap")


def rank(a):
    """The field's own order, 0..1 (uniform)."""
    r = np.empty(a.size, np.float64)
    r[np.argsort(a, axis=None, kind="stable")] = (np.arange(a.size) + 0.5) / a.size
    return r.reshape(a.shape)


def noise(sig):
    n = blur(rng.standard_normal((SIZE, SIZE)), sig)
    return (n - n.mean()) / n.std()


def stamp(dst, patch, cx, cy):
    """max() a square patch into dst round (cx, cy), wrapping."""
    h = patch.shape[0] // 2
    ys = np.arange(cy - h, cy - h + patch.shape[0]) % SIZE
    xs = np.arange(cx - h, cx - h + patch.shape[1]) % SIZE
    ix = np.ix_(ys, xs)
    dst[ix] = np.maximum(dst[ix], patch)


FINE = noise(0.8)                       # crystal texture, one for all


def flake(d_mm):
    """One flake's height patch, peak 1."""
    r = d_mm * MM * 0.5
    h = int(np.ceil(r * 1.35)) + 2
    y, x = np.mgrid[-h:h + 1, -h:h + 1].astype(np.float64)
    kind = rng.random()
    f = np.zeros_like(x)
    if kind < 0.68 or d_mm < 2.4:
        # a clump: a few crystals stuck together, off centre and unequal
        n = int(rng.integers(3, 6 + int(d_mm)))
        for _ in range(n):
            a, q = rng.random() * 6.2832, rng.random() ** 0.6 * 0.62 * r
            rb = r * rng.uniform(0.24, 0.50)
            el, ph = rng.uniform(0.55, 1.0), rng.random() * 3.1416
            dx, dy = x - np.cos(a) * q, y - np.sin(a) * q
            u, v = dx * np.cos(ph) + dy * np.sin(ph), -dx * np.sin(ph) + dy * np.cos(ph)
            f = np.maximum(f, np.clip(1.25 - (u * u + (v / el) ** 2) / (rb * rb), 0, 1) * rng.uniform(0.65, 1.0))
    elif kind < 0.92:
        # a star with broken arms
        th, rr = np.arctan2(y, x) + rng.random() * 6.2832, np.hypot(x, y)
        arm = np.abs(((th / 1.0472) % 1.0) - 0.5) * 2.0         # 0 between arms .. 1 on one
        k = (np.floor(th / 1.0472) % 6).astype(int)
        ln = rng.uniform(0.35, 1.0, 6)[k] * r
        wid = 0.55 * MM + 0.10 * rr
        across = (1.0 - arm) * 0.5236 * rr
        f = np.clip(1.3 - across / wid, 0, 1) * np.clip((ln - rr) / (0.25 * r) + 0.3, 0, 1)
        f = np.maximum(f, np.clip(1.3 - rr / (0.30 * r), 0, 1))
    else:
        # needles
        for _ in range(int(rng.integers(1, 4))):
            ph = rng.random() * 3.1416
            u, v = x * np.cos(ph) + y * np.sin(ph), -x * np.sin(ph) + y * np.cos(ph)
            f = np.maximum(f, np.clip(1.4 - np.abs(v) / (0.40 * MM), 0, 1) * np.clip((r - np.abs(u)) / (0.3 * r), 0, 1))
    oy, ox = rng.integers(0, SIZE - 2 * h - 2, 2)
    f = f * (0.80 + 0.16 * FINE[oy:oy + 2 * h + 1, ox:ox + 2 * h + 1])
    f = ndi.gaussian_filter(np.clip(f, 0, 1), 0.45)
    return f / max(f.max(), 1e-6)


def population(cell_mm, fill, med=3.4, sig=0.42, lo=1.6, hi=9.5, peak=(0.35, 1.0)):
    out = np.zeros((SIZE, SIZE))
    n = int(round(TILE_M * 1000.0 / cell_mm))
    cell = SIZE / n
    for j in range(n):
        for i in range(n):
            if rng.random() > fill:
                continue
            d = float(np.clip(med * np.exp(rng.standard_normal() * sig), lo, hi))
            cx = int((i + 0.5 + (rng.random() - 0.5) * 0.95) * cell)
            cy = int((j + 0.5 + (rng.random() - 0.5) * 0.95) * cell)
            stamp(out, flake(d) * rng.uniform(*peak), cx, cy)
    return out


R = population(6.7, 0.80)
G = population(6.7, 0.80)
# the film: a dense bed of small flakes on clumps, so its thin edge breaks into grains and not into contour lines
grain = np.maximum(population(3.2, 0.95, med=2.7, sig=0.30, lo=1.4, hi=5.0, peak=(0.5, 1.0)),
                   population(3.2, 0.95, med=2.4, sig=0.30, lo=1.2, hi=4.0, peak=(0.3, 0.9)))
grain = (grain - grain.mean()) / grain.std()
film = grain + 0.18 * FINE + 0.62 * noise(2.6 * MM) + 0.40 * noise(6.0 * MM) + 0.16 * noise(13.0 * MM)
B = 1.0 - rank(film)
A = rank(noise(26.0 * MM) + 0.55 * noise(11.0 * MM))

img = np.dstack([R, G, B, A])
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "Assets", "PSXRacing", "Resources", "CarSnow", "CarSnowField.png")
Image.fromarray((np.clip(img, 0, 1) * 255.0 + 0.5).astype(np.uint8), "RGBA").save(out, optimize=True)
for name, c in zip("RGBA", (R, G, B, A)):
    seam = np.abs(c[:, 0] - c[:, -1]).mean() / max(np.abs(np.diff(c, axis=1)).mean(), 1e-9)
    seamv = np.abs(c[0] - c[-1]).mean() / max(np.abs(np.diff(c, axis=0)).mean(), 1e-9)
    print(f"{name}: mean {c.mean():.3f}  share over 0.05 {np.mean(c > 0.05):.3f}  over 0.5 {np.mean(c > 0.5):.3f}  wrap step / inner step u {seam:.2f} v {seamv:.2f}")
print(out, os.path.getsize(out))

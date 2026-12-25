#!/usr/bin/env python3
"""THE DRIVABLE DECKS' FLOOR (decks3-1224): one sheet for PSX/DeckRoom, made of numbers alone (no pack art in it).

    py tools/deck_floor_art.py <out folder> [--check <folder for the repeat pictures>]

deck_floor.png, 2048 x 2048, linear, four channels:
  R  the power-trowelled slab as brightness round its own mean (0.5): 4 m a repeat on both axes = 512 texels a metre
  G  sixteen oil stains, 4 x 4 cells of 1 m, none of them reaching its cell's edge (placed one by one by the shader; the sheet as a whole wraps)
  B  the rubber of a lane, 9 m along it (across the sheet) and 3 m over it (up the sheet), nothing at its two long edges; wraps along the lane
  A  how polished the slab is, the same 4 m as R
R and A wrap on both axes, B along the lane; everything is laid on a ring, so no seam is ever blended.
"""
import os, sys
import numpy as np
from PIL import Image

N = 2048
rng = np.random.default_rng(1999)
fy = np.fft.fftfreq(N)[:, None]; fx = np.fft.rfftfreq(N)[None]


def noise(sx, sy=None, seed=None):
    """Periodic noise, its grain sx (and sy) texels, mean 0, spread 1."""
    sy = sx if sy is None else sy
    f = np.fft.rfft2(rng.standard_normal((N, N))) * np.exp(-2 * np.pi ** 2 * ((fx * sx) ** 2 + (fy * sy) ** 2))
    a = np.fft.irfft2(f, (N, N)); a -= a.mean(); return a / a.std()


def stamp(a, cx, cy, r, fn, mode=np.add):
    """fn(dx, dy) laid round (cx, cy) within r texels, wrapped."""
    x = np.arange(int(cx - r), int(cx + r) + 1); y = np.arange(int(cy - r), int(cy + r) + 1)
    ix = np.ix_(y % N, x % N); a[ix] = mode(a[ix], fn(x[None] - cx, y[:, None] - cy))


def line(a, pts, w, s, mode=np.add):
    """A thin line through pts, w texels wide."""
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        L = max(np.hypot(x1 - x0, y1 - y0), 1e-6); ux, uy = (x1 - x0) / L, (y1 - y0) / L; r = L / 2 + 3 * w + 2
        def f(dx, dy):
            t = dx * ux + dy * uy; d = np.abs(dx * uy - dy * ux); e = np.maximum(np.abs(t) - L / 2, 0)
            return s * np.exp(-(np.hypot(d, e) / w) ** 2)
        stamp(a, (x0 + x1) / 2, (y0 + y1) / 2, r, f, mode)


def slab():
    broad = 0.30 * noise(200) + 0.45 * noise(80) + 0.45 * noise(30)
    grain = 0.55 * noise(0.7) + 0.5 * noise(1.6) + 0.45 * noise(4.0) + 0.35 * noise(11)
    # the power trowel's arcs: fine rings of a blade, half a metre round, each patch of them faint
    tro = np.zeros((N, N))
    for _ in range(110):
        r = rng.uniform(170, 330); cx, cy = rng.uniform(0, N, 2); a0 = rng.uniform(0, 6.283); span = rng.uniform(0.5, 1.4); ph = rng.uniform(0, 6.28, 3); s = rng.uniform(0.3, 1.0) * rng.choice([-1, 1])
        def f(dx, dy):
            q = np.hypot(dx, dy); a = np.abs((np.arctan2(dy, dx) - a0 + np.pi) % (2 * np.pi) - np.pi)
            blade = np.exp(-((q - r) / 34) ** 2) * (0.5 + 0.5 * np.sin(q * 0.83 + ph[0]) * np.sin(q * 0.31 + ph[1]))
            return s * blade * np.clip((span - a) / 0.35, 0, 1)
        stamp(tro, cx, cy, 380, f)
    # pores and the stones that show through the skin
    pores = np.zeros((N, N))
    for _ in range(5200):
        cx, cy = rng.uniform(0, N, 2); r = rng.uniform(0.8, 2.2) if rng.random() < 0.9 else rng.uniform(2.2, 4.6); s = -rng.uniform(0.25, 1.0) if rng.random() < 0.72 else rng.uniform(0.2, 0.6)
        stamp(pores, cx, cy, 3 * r + 1, lambda dx, dy: s * np.exp(-((dx * dx + dy * dy) / (r * r)) ** 1.5))
    # hairline cracks
    crack = np.zeros((N, N))
    for _ in range(5):
        p = [tuple(rng.uniform(0, N, 2))]; a = rng.uniform(0, 6.283); turn = 0.0
        for _ in range(int(rng.uniform(50, 120))):
            turn = turn * 0.6 + rng.normal(0, 0.28); a += turn * 0.35; L = rng.uniform(7, 15); q = p[-1]
            p.append((q[0] + np.cos(a + turn) * L, q[1] + np.sin(a + turn) * L))
        line(crack, p, rng.uniform(0.9, 1.5), 1.0, np.maximum)
    crack *= np.clip(0.65 + 0.35 * noise(40), 0.15, 1)
    # scuffs and scratches
    scr = np.zeros((N, N))
    for _ in range(170):
        x, y = rng.uniform(0, N, 2); a = rng.uniform(0, 6.283); L = rng.uniform(30, 260); b = rng.normal(0, 0.12)
        line(scr, [(x, y), (x + np.cos(a) * L / 2, y + np.sin(a) * L / 2), (x + np.cos(a) * L / 2 + np.cos(a + b) * L / 2, y + np.sin(a) * L / 2 + np.sin(a + b) * L / 2)], rng.uniform(0.6, 1.3), rng.uniform(0.25, 0.9) * rng.choice([-1, 1, 1]))
    # where water stood: a faint darker pool with a pale rim
    pool = noise(120) + 0.35 * noise(30) + 0.08 * noise(8); wet = 1 / (1 + np.exp(-(pool - 1.15) * 14)); rim = np.exp(-((pool - 1.15) / 0.05) ** 2)
    l = 1 + 0.060 * broad + 0.095 * grain + 0.085 * tro + 0.36 * pores - 0.55 * np.clip(crack, 0, 1) + 0.15 * scr - 0.10 * wet + 0.075 * rim
    l *= 0.5 / l.mean()
    shine = 0.55 + 0.08 * noise(80) + 0.09 * noise(24) - 0.07 * grain + 0.10 * tro + 0.28 * np.minimum(pores, 0) - 0.5 * np.clip(crack, 0, 1) + 0.12 * wet
    return np.clip(l, 0.02, 1), np.clip(shine, 0, 1)


def stains():
    out = np.zeros((N, N)); c = N // 4; y, x = np.mgrid[0:c, 0:c]; X = (x + 0.5) / c - 0.5; Y = (y + 0.5) / c - 0.5; R0 = np.hypot(X, Y)
    f1, f2, f3, f4 = noise(30), noise(9), noise(3), noise(70)
    for k in range(16):
        cut = lambda f, j: np.roll(f, (int(j * 731 + k * 397) % N, int(j * 1213 + k * 911) % N), (0, 1))[:c, :c]
        a = np.zeros((c, c)); wx = X + 0.020 * cut(f1, 0) + 0.006 * cut(f2, 0); wy = Y + 0.020 * cut(f1, 1) + 0.006 * cut(f2, 1)
        n = 1 if k % 4 == 0 else int(rng.integers(3, 8)); base = (0.115, 0.075, 0.045, 0.09)[k % 4] * rng.uniform(0.8, 1.2)
        for i in range(n):
            px, py = (0, 0) if i == 0 else rng.normal(0, 0.095, 2); r = base * (1 if i == 0 else rng.uniform(0.2, 0.7)); d = np.hypot((wx - px) * rng.uniform(0.8, 1.25), wy - py) / r
            # a dark heart, a paler skirt that has soaked in, a rim where it stopped
            q = rng.uniform(0.45, 0.8) / (1 + np.exp(np.clip((d - 0.72) * 8, -30, 30))) + 0.26 / (1 + np.exp(np.clip((d - 1.25) * 12, -30, 30))) + 0.07 * np.exp(-((d - 1.22) / 0.10) ** 2)
            a = 1 - (1 - a) * (1 - np.clip(q, 0, 0.95))
        # the drops round it
        for _ in range(int(rng.integers(14, 70))):
            px, py = rng.normal(0, 0.14, 2); r = rng.uniform(0.002, 0.009) * (2.2 if rng.random() < 0.12 else 1.0)
            if np.hypot(px, py) > 0.38: continue
            a = np.maximum(a, rng.uniform(0.30, 0.85) / (1 + np.exp(np.clip((np.hypot(X - px, Y - py) / r - 1) * 5, -30, 30))))
        a *= np.clip(0.80 + 0.12 * cut(f2, 2) + 0.12 * cut(f3, 3) + 0.10 * cut(f4, 4), 0.1, 1.1)
        e = np.clip((0.47 - R0) / 0.10, 0, 1); a *= e * e * (3 - 2 * e)
        out[(k // 4) * c:(k // 4 + 1) * c, (k % 4) * c:(k % 4 + 1) * c] = a
    return np.clip(out, 0, 1)


def rubber():
    a = np.zeros((N, N)); v = (np.arange(N) + 0.5) / N * 3.0 - 1.5; u = np.arange(N) / N          # v in metres over the lane, u round the ring
    V = v[:, None]
    # what every car leaves: the two tracks, no edge to them
    for s in (-0.74, 0.74): a += 0.24 * np.exp(-((V - s) / 0.17) ** 2)
    a *= 1 + 0.22 * noise(300, 22) + 0.16 * noise(140, 7)
    # single marks: a tyre's width with its ribs, starting and ending softly, wandering a little
    for _ in range(30):
        s = rng.choice([-0.74, 0.74]) + rng.normal(0, 0.20); L = rng.uniform(0.16, 0.62); c0 = rng.uniform(0, 1); w = rng.uniform(0.085, 0.115); k = rng.uniform(0.08, 0.34)
        d = (u - c0 + 0.5) % 1 - 0.5; fade = np.clip((L / 2 - abs(d)) / (L * rng.uniform(0.25, 0.48)), 0, 1); fade = fade * fade * (3 - 2 * fade); path = s + rng.normal(0, 0.10) * np.sin(d * rng.uniform(4, 11) + rng.uniform(0, 6)) * (d / L)
        q = (V - path[None]) / w; ribs = 0.62 + 0.38 * np.clip(np.cos(q * np.pi * 3.0) * 2.2 + 0.7, 0, 1)
        a = a + k * (1 / (1 + np.exp((abs(q) - 1) * 22))) * ribs * fade[None] * (1 - a)
    a *= np.clip(0.90 + 0.14 * noise(60, 5) + 0.10 * noise(2.2), 0, 1.3)
    e = np.clip((1.5 - abs(V)) / 0.25, 0, 1); return np.clip(a * e * e * (3 - 2 * e), 0, 1)


def main():
    out = sys.argv[1]; os.makedirs(out, exist_ok=True)
    r, a = slab(); g, b = stains(), rubber()
    Image.fromarray((np.dstack([r, g, b, a]) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(out, "deck_floor.png"))
    for n, c in zip("RGBA", (r, g, b, a)):
        e = [abs(c[0] - c[-1]).mean(), abs(c[:, 0] - c[:, -1]).mean()]; i = [abs(np.diff(c, axis=0)).mean(), abs(np.diff(c, axis=1)).mean()]
        print(f"{n}: mean {c.mean():.3f} spread {c.std():.3f}; step at the wrap / inside: {e[0]:.4f}/{i[0]:.4f} down, {e[1]:.4f}/{i[1]:.4f} across")
    if "--check" in sys.argv:
        d = sys.argv[sys.argv.index("--check") + 1]; os.makedirs(d, exist_ok=True); w = Image.new("L", (4 * 600, 1800))
        for k, c in enumerate((r, g, b, a)):
            im = Image.fromarray((np.clip(c, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))
            t3 = np.tile(np.asarray(im.resize((200, 200), Image.LANCZOS)), (3, 3)); t8 = np.tile(np.asarray(im.resize((75, 75), Image.LANCZOS)), (8, 8))
            h = np.roll(np.asarray(im), (N // 2, N // 2), (0, 1))[N // 2 - 300:N // 2 + 300, N // 2 - 300:N // 2 + 300]
            for j, q in enumerate((t3, t8, h)): w.paste(Image.fromarray(q), (k * 600, j * 600))
        w.save(os.path.join(d, "deck_floor_repeat.png"))


main()

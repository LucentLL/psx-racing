"""GALVANIZED STEEL for the guardrails, their posts and the high masts of Charlotte
(uptown4 12-29): Resources/CitySteel.png, 512 x 256 for 1.94 x 0.90 m = 264 and 284 px a metre.

The cell it stands for (city_structure.png, u 0.504-0.746, v 0.006-0.119) was cut from
metal_roofing_pt_1, a corrugated roof sheet: its ribs read as planks on a rail.

Source: the owner's house pack metal the city's lamp posts wear (Art/LifeSim/House/Textures/
Metal.jpg). Its mottle is kept as the weathering; the zinc's spangle is laid over it, each crystal
one patch of the same metal with its own faint brightness. No streak and no direction, so the
sheet serves a beam laid along it and a post squeezed into it.

Seamless both ways: the source loses its jump at the borders (Moisan's periodic part), the
crystals are laid on a torus. steel_check.jpg (3 x 3, half offset, 8 x 8) goes to the given folder.

    py tools/city/steel_sheet.py <folder for the check picture>
"""
import os
import sys
import numpy as np
from PIL import Image

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "Assets", "PSXRacing", "Art", "LifeSim", "House", "Textures", "Metal.jpg")
OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Resources", "CitySteel.png")
W, H = 512, 256
WM, HM = 1.936, 0.904            # metres the sheet covers
ZINC = np.array([0.352, 0.366, 0.378])   # linear: sRGB about 160 163 165, weathered zinc


def blur(a, sx, sy):
    """a periodic gauss, by the spectrum"""
    fy, fx = np.fft.fftfreq(a.shape[0])[:, None], np.fft.fftfreq(a.shape[1])[None, :]
    g = np.exp(-2 * (np.pi ** 2) * ((fx * sx) ** 2 + (fy * sy) ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * g))


def periodic(a):
    """the picture without its jump at the borders: Moisan's periodic part"""
    h, w = a.shape
    v = np.zeros_like(a)
    v[0] += a[-1] - a[0]; v[-1] += a[0] - a[-1]
    v[:, 0] += a[:, -1] - a[:, 0]; v[:, -1] += a[:, 0] - a[:, -1]
    y, x = np.arange(h)[:, None], np.arange(w)[None, :]
    d = 2 * np.cos(2 * np.pi * y / h) + 2 * np.cos(2 * np.pi * x / w) - 4
    d[0, 0] = 1
    s = np.fft.fft2(v) / d
    s[0, 0] = 0
    return a - np.real(np.fft.ifft2(s))


def main(folder):
    rng = np.random.default_rng(1999)
    im = Image.open(SRC).convert("L")
    # square source, laid twice along the sheet's longer side at the same scale up and across
    k = im.resize((256, 256), Image.LANCZOS)
    m = periodic(np.asarray(k).astype(float) / 255.0)
    m = np.concatenate([m, np.roll(np.roll(m, 101, 0), 67, 1)], 1)
    m = periodic(m)
    m = m - m.mean()
    slow = blur(m, 9, 9); fine = m - blur(m, 2.2, 2.2)
    slow /= slow.std(); fine /= fine.std()
    # no broad band: the row and column means go
    slow -= slow.mean(0, keepdims=True); slow -= slow.mean(1, keepdims=True)

    # the spangle: crystals 8 to 20 mm across, on a torus, in metres so that they are round
    n = int(WM * HM / 0.00017)
    pts = np.stack([rng.random(n) * WM, rng.random(n) * HM], 1)
    tone = rng.normal(0, 1, n)
    yy, xx = np.mgrid[0:H, 0:W]
    px = (xx + 0.5) * WM / W; py = (yy + 0.5) * HM / H
    best = np.full((H, W), 1e9); who = np.zeros((H, W), int)
    for i in range(n):
        # only the pixels near a crystal's seed (a torus: the distance wraps)
        r = 0.045
        x0 = int((pts[i, 0] - r) * W / WM); x1 = int((pts[i, 0] + r) * W / WM) + 1
        y0 = int((pts[i, 1] - r) * H / HM); y1 = int((pts[i, 1] + r) * H / HM) + 1
        ix = np.arange(x0, x1) % W; iy = np.arange(y0, y1) % H
        dx = np.abs(px[0, ix] - pts[i, 0]); dx = np.minimum(dx, WM - dx)
        dy = np.abs(py[iy, 0] - pts[i, 1]); dy = np.minimum(dy, HM - dy)
        d = dx[None, :] ** 2 + dy[:, None] ** 2
        g = np.ix_(iy, ix)
        better = d < best[g]
        b, w_ = best[g], who[g]
        b[better] = d[better]; w_[better] = i
        best[g] = b; who[g] = w_
    spangle = blur(tone[who], 0.6, 0.6)
    spangle -= spangle.mean()

    v = 1.0 + 0.030 * slow + 0.022 * fine + 0.050 * spangle
    lin = np.clip(v, 0.6, 1.4)[..., None] * ZINC
    srgb = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * np.power(lin, 1 / 2.4) - 0.055)
    out = Image.fromarray(np.uint8(np.round(np.clip(srgb, 0, 1) * 255)))
    out.save(OUT, optimize=True)

    a = np.asarray(out).astype(float).mean(2)
    jump = lambda p, q: np.abs(p - q).mean()
    print("inside, neighbours across %.2f, up %.2f; over the border across %.2f, up %.2f" % (
        jump(a[:, 1:], a[:, :-1]), jump(a[1:], a[:-1]), jump(a[:, 0], a[:, -1]), jump(a[0], a[-1])))
    print("mean %.1f, spread %.1f; row means %.2f, column means %.2f" % (a.mean(), a.std(), a.mean(1).std(), a.mean(0).std()))
    big = Image.new("RGB", (W * 3, H * 3))
    for y in range(3):
        for x in range(3):
            big.paste(out, (x * W, y * H))
    half = Image.fromarray(np.roll(np.roll(np.asarray(out), W // 2, 1), H // 2, 0))
    small = out.resize((W // 4, H // 4), Image.BOX); far = Image.new("RGB", (W * 2, H * 2))
    for y in range(8):
        for x in range(8):
            far.paste(small, (x * W // 4, y * H // 4))
    s = Image.new("RGB", (W * 3, H * 5 + 20), (90, 0, 90))
    s.paste(big, (0, 0)); s.paste(half, (0, H * 3 + 10)); s.paste(far, (W + 10, H * 3 + 10))
    s.save(os.path.join(folder, "steel_check.jpg"), quality=93)


if __name__ == "__main__":
    main(sys.argv[1])

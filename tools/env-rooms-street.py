"""The street outside the rooms' windows (envpacks-1224): stitches the pictures Editor/CityRefSpots.RoomView1224.cs took of our own city
(three looks an hour, and the same against a green and a magenta sky) into one strip an hour with its sky cut out.

    py tools/env-rooms-street.py <Screenshots/roomview> <place> <folder Own> <preview.jpg> <set: main, service> <season: winter, summer, fall>

Strip: 180 degrees across, 14 under the horizon to 22 over it, 3072 x 612, a little soft (it stands behind the car and out of doors).
"""
import os, sys, math
import numpy as np
from PIL import Image, ImageFilter
src, place, out = sys.argv[1:4]
season = sys.argv[6].lower() if len(sys.argv) > 6 else "fall"
W, H, AZ, LO, HI, LENS, SOFT = 3072, 612, 180.0, -14.0, 22.0, 70.0, 0.9

# what is taken out of the finished strip, by place, in its own pixels (3072 x 612): x0, y0, x1, y1. Central Avenue: the signals that hang over the
# junction. Seen through a window they are loose boxes, and at night green spots in the glass and on the floor
OUT = {"central2": [(1600, 0, 1741, 152), (1741, 0, 1986, 191), (1986, 0, 2046, 150), (2046, 0, 2835, 185)]}
# ... and what stands in front of a wall: covered with the wall beside it (x0, y0, x1, y1, shift)
COVER = {"central2": [(1718, 150, 1742, 191, -26)]}

def load(h, k, bg): return np.asarray(Image.open(os.path.join(src, f"{place}_{season}_{h}_{k}_{bg}.png")).convert("RGB"), np.float32) / 255
def cut(h, k):
    s, g, m = load(h, k, "sky"), load(h, k, "green"), load(h, k, "magenta")
    full = np.array([-1.0, 1.0, -1.0]) * np.percentile(np.abs(g - m), 99.9, axis=(0, 1))
    a = 1 - np.clip(((g - m) @ full) / (full @ full), 0, 1)
    a = np.clip((a - 0.16) / 0.80, 0, 1)                         # (the lens darkens the corners of the plain sky too)
    c = ((g + m) / 2 - (1 - a[..., None]) * 0.5) / np.maximum(a[..., None], 0.05)
    c = np.where(a[..., None] > 0.97, s, np.clip(c, 0, 1))
    return np.dstack([c * a[..., None], a])                      # premultiplied while it is resampled

def bil(im, x, y):
    h, w = im.shape[:2]; x = np.clip(x, 0, w - 1.001); y = np.clip(y, 0, h - 1.001)
    i, j = x.astype(int), y.astype(int); f, g = (x - i)[..., None], (y - j)[..., None]
    return (im[j, i] * (1 - f) + im[j, i + 1] * f) * (1 - g) + (im[j + 1, i] * (1 - f) + im[j + 1, i + 1] * f) * g

def strip(h):
    S = 2
    az = np.radians((np.arange(W * S) + .5) / (W * S) * AZ - AZ / 2)[None, :]
    el = np.radians(HI - (np.arange(H * S) + .5) / (H * S) * (HI - LO))[:, None]
    dx, dy, dz = np.cos(el) * np.sin(az), np.sin(el) * np.ones_like(az), np.cos(el) * np.cos(az)
    acc = np.zeros((H * S, W * S, 4)); wt = np.zeros((H * S, W * S, 1))
    for k in range(3):
        im = cut(h, k); ih, iw = im.shape[:2]; r = math.radians((k - 1) * 60)
        x, z = dx * math.cos(r) - dz * math.sin(r), dx * math.sin(r) + dz * math.cos(r)
        t = math.tan(math.radians(LENS / 2)); ok = z > 0.05
        u, v = np.where(ok, x / np.maximum(z, .05) / t, 9), np.where(ok, dy / np.maximum(z, .05) / (t * ih / iw), 9)
        w = np.clip((1 - np.abs(u)) * 7, 0, 1) * (np.abs(v) < 1.0)
        acc += bil(im, (u + 1) / 2 * iw - .5, (1 - v) / 2 * ih - .5) * w[..., None]; wt += w[..., None]
    acc /= np.maximum(wt, 1e-4)
    # rows no picture reached (the lens is lower at its sides): the last that was
    for y in range(1, acc.shape[0]):
        miss = wt[y, :, 0] < 1e-3
        if y > acc.shape[0] // 2 and miss.any(): acc[y][miss] = acc[y - 1][miss]
    ch = [Image.fromarray(acc[..., i].astype(np.float32), "F").resize((W, H), Image.BOX).filter(ImageFilter.GaussianBlur(0)) for i in range(4)]
    a = np.dstack([np.asarray(c) for c in ch])
    if SOFT:
        n = 4; q = np.exp(-0.5 * (np.arange(-n, n + 1) / SOFT) ** 2); q /= q.sum()
        for ax in (0, 1): a = np.apply_along_axis(lambda m: np.convolve(np.pad(m, n, "edge"), q, "valid"), ax, a)
    rgb = a[..., :3] / np.maximum(a[..., 3:], 0.02)
    if h == "night": g = rgb @ np.array([.3, .59, .11]); rgb = g[..., None] + (rgb - g[..., None]) * 0.62   # (lamplight takes the colour out of a lawn)
    al = a[..., 3]
    for x0, y0, x1, y1 in OUT.get(place, []): al[y0:y1, x0:x1] = 0
    for x0, y0, x1, y1, dx in COVER.get(place, []): rgb[y0:y1, x0:x1] = rgb[y0:y1, x0 + dx:x1 + dx]; al[y0:y1, x0:x1] = al[y0:y1, x0 + dx:x1 + dx]
    # nothing of the sky's key colours at the edges: a see-through texel takes the colour of what stands by it
    return (np.dstack([np.clip(rgb, 0, 1), np.clip(a[..., 3], 0, 1)]) * 255 + .5).astype(np.uint8)

if __name__ == "__main__":
    hours = [h for h in ("dawn", "noon", "sunset", "night") if os.path.exists(os.path.join(src, f"{place}_{season}_{h}_0_sky.png"))]
    os.makedirs(out, exist_ok=True); show = []
    name = "_".join([sys.argv[5].lower() if len(sys.argv) > 5 else "main", season])   # street_service_winter_noon.png
    for h in hours:
        im = Image.fromarray(strip(h), "RGBA"); im.save(os.path.join(out, f"street_{name}_{h}.png"))
        bg = Image.new("RGBA", im.size, (120, 160, 205, 255) if h != "night" else (10, 12, 24, 255)); bg.alpha_composite(im); show.append(bg.convert("RGB"))
    if len(sys.argv) > 4 and show:
        s = Image.new("RGB", (W, H * len(show)))
        for i, im in enumerate(show): s.paste(im, (0, i * H))
        s.save(sys.argv[4], quality=92)
    print("env-rooms-street: ok,", place, hours)

"""Take the photographed moon out of the night panorama (moon-1221).

sky_night.png (Screaming Brain Studios Panorama_Sky_12, CC0) has a white disc and its glow baked in at image
azimuth 270, 8 to 10 degrees up, and its mirror image under the horizon. The game draws its own moon now
(MoonSky.cs, PSXMoon.cginc) at the real place for the date, so the photograph's would be a second moon.
This writes sky_night_nomoon.png beside it (the original stays: the old-moon LAB state uses it).

HOW (second try; the first took a radial glow profile away and left a dark disc with rings and a hard-edged
bright strip along the horizon): the columns round the moon are CLONED from the same rows of the same
photograph further round, where there is no moon - so the horizon's warm band, the dome's gradient and the
size of the cloud stay the photograph's own - and cross-faded into the rest over 28 degrees, on a line that
wanders by row so that it is no straight seam. Each row of the clone is first scaled to the brightness the
photograph itself has at the two edges of the cut, so the join has no step. WHICH part is cloned (mirrored or
not) is searched for: TimeOfDay turns the panorama so that this column faces the night's light, so the new
moon always stands in THIS piece of sky: it wants open sky at 4-24 degrees up in the middle, thin cloud round
it, and no copy of a big cloud the eye would know again.

Run:  py -I tools/sky/remove_baked_moon.py
"""
import os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SKY = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "Sky"))
img = np.asarray(Image.open(os.path.join(SKY, "sky_night.png")).convert("RGB")).astype(np.float32) / 255.0
H, W = img.shape[:2]
W_LUM = np.array([0.2126, 0.7152, 0.0722], np.float32)
lum = img @ W_LUM

# the disc: the centre of the brightest pixels above the horizon row
ys, xs = np.nonzero(lum[: H // 2] > 0.93)
cx, cy = float(xs.mean()), float(ys.mean())
print(f"disc at column {cx:.0f} row {cy:.0f}: {90 - cy / H * 180:.1f} deg up, {xs.max() - xs.min() + 1} px wide")


def blur1(a, s, axis, wrap):
    r = int(3 * s)
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / s) ** 2).astype(np.float32); k /= k.sum()
    pad = [(0, 0)] * a.ndim; pad[axis] = (r, r)
    p = np.pad(a, pad, mode="wrap" if wrap else "edge")
    out = np.zeros_like(a)
    n = a.shape[axis]
    for i in range(2 * r + 1):
        out += k[i] * (p[:, i:i + n] if axis == 1 else p[i:i + n])
    return out


# how much of the clone each pixel takes: 1 inside HALF columns of the moon, 0 past HALF + FADE
HALF, FADE = 104.0, 80.0
col = np.arange(W, dtype=np.float32)
dx = (col - cx + W / 2) % W - W / 2
rng = np.random.default_rng(7)
wander = blur1(rng.normal(size=(H, 1)).astype(np.float32), 22.0, 0, False)
wander = wander / (np.abs(wander).max() + 1e-6) * 24.0
a = np.clip((HALF + FADE - np.abs(dx[None, :] + wander)) / FADE, 0, 1)
a = a * a * (3 - 2 * a)

low = blur1(blur1(lum[..., None], 9, 1, True), 5, 0, False)[..., 0]
rowmed = np.median(lum, axis=1, keepdims=True)
cloud = np.clip(blur1(blur1(lum[..., None], 2, 1, True), 1.5, 0, False)[..., 0] - rowmed, 0, None)
w = a * (1 - a)
r0, r1 = int(H / 2 - 24 / 180 * H), int(H / 2 - 4 / 180 * H)
mid = np.abs(dx) < 42
ring = (np.abs(dx) > 42) & (np.abs(dx) < 110)
best = None
for flip in (False, True):
    for c in range(0, W, 6):
        off = np.rint(dx).astype(int)
        cols = (c + (-off if flip else off)) % W
        # none of the source may come from under the moon's own glow (130 columns round it)
        near = np.abs((cols - cx + W / 2) % W - W / 2) < 130
        if a[: H // 2, near].size and a[: H // 2, near].max() > 0.35:
            continue
        src = low[:, cols]
        rr = ((low + 1e-3) / (src + 1e-3) * w).sum(1) / (w.sum(1) + 1e-6)
        join = (np.abs(low - src * rr[:, None]) * w)[: H // 2 + 8].sum() / w[: H // 2 + 8].sum()
        cs = cloud[:, cols][r0:r1]
        e = join * 1.0 + cs[:, mid].mean() * 3.0 - min(cs[:, ring].mean(), 0.012) * 0.8 + max(cs[:, ring].max() - 0.12, 0) * 0.5
        if best is None or e < best[0]:
            best = (e, c, flip, join, cs[:, mid].mean(), cs[:, ring].mean())
_, c, flip, *info = best
print("cloned from column", c, "mirrored" if flip else "as it is", "| join, middle cloud, ring cloud:", [round(float(v), 4) for v in info])
off = np.rint(dx).astype(int)
src = img[:, (c + (-off if flip else off)) % W]
# the row's own level at the cut (smooth in the row, so a bright cloud at one row does not streak)
w = w[..., None]
gain = ((img * w).sum(1) + 1e-3) / ((src * w).sum(1) + 1e-3)
gain = blur1(gain, 9.0, 0, False)
print("row gain", gain[: H // 2].min(), gain[: H // 2].max())
src = np.clip(src * gain[:, None, :], 0, 1)
out = img * (1 - a[..., None]) + src * a[..., None]
print("max lum after:", float((out @ W_LUM)[: H // 2].max()))
Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(SKY, "sky_night_nomoon.png"))
print("wrote", os.path.join(SKY, "sky_night_nomoon.png"))

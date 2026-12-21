"""Take the photographed moon out of the night panorama (moon-1221).

sky_night.png (Screaming Brain Studios Panorama_Sky_12, CC0) has a white disc and its glow baked in at image
azimuth 270, 10 degrees up, and its mirror image under the horizon. The game draws its own moon now
(MoonSky.cs, PSXMoon.cginc) at the real place for the date, so the photograph's would be a second moon.
This writes sky_night_nomoon.png beside it (the original stays, the old-moon LAB state uses it): inside a
radius round each disc the sky's brightening is taken back to the cloud around it - the background is the
normalised blur of the picture with the moon region masked out, and only light ABOVE that background is
removed, so the cloud's own darker structure stays.

Run:  py -I tools/sky/remove_baked_moon.py
"""
import os
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SKY = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "Sky"))
src = Image.open(os.path.join(SKY, "sky_night.png")).convert("RGB")
img = np.asarray(src).astype(np.float32) / 255.0
H, W = img.shape[:2]

# find the discs: the brightest pixel above and below the horizon row
lum = img @ np.array([0.2126, 0.7152, 0.0722], np.float32)
top = np.unravel_index(np.argmax(lum[: H // 2]), (H // 2, W))
bot = np.unravel_index(np.argmax(lum[H // 2:]), (H - H // 2, W)); bot = (bot[0] + H // 2, bot[1])
print("discs at", top, bot, "lum", lum[top], lum[bot])

yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)


def blur(a, s):
    # separable Gaussian; u wraps round the panorama, v clamps
    r = int(3 * s)
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / s) ** 2).astype(np.float32); k /= k.sum()
    p = np.concatenate([a[:, -r:], a, a[:, :r]], 1)
    h = sum(k[i] * p[:, i:i + a.shape[1]] for i in range(2 * r + 1))
    p = np.concatenate([np.repeat(h[:1], r, 0), h, np.repeat(h[-1:], r, 0)], 0)
    return sum(k[i] * p[i:i + a.shape[0]] for i in range(2 * r + 1))


out = img.copy()
# The glow is RADIAL: its brightness at each distance from the disc is the median of the sky's luminance
# round that ring, less the median of the ring just outside it. Taking that profile (and the disc) away
# leaves the cloud's own light and structure; the horizon's warm band (rows near H/2) is left alone.
band = np.abs(yy - H / 2) < 5
for (cy, cx), R, core_r in ((top, 120.0, 13.0), (bot, 90.0, 11.0)):
    d = np.sqrt((yy - cy) ** 2 + (xx - cx) ** 2)
    # the sky's own brightness by ROW, from columns well away from the moon (the dome darkens upward)
    away = np.abs(((xx - cx + W / 2) % W) - W / 2) > 200
    rowbg = np.array([np.median(lum[r][away[r]]) for r in range(H)], np.float32)[:, None]
    ex = lum - rowbg
    prof = np.zeros(int(R) + 2, np.float32)
    for i in range(len(prof)):
        sel = (d >= i) & (d < i + 2.0) & ~band
        prof[i] = max(0.0, float(np.median(ex[sel]))) if sel.any() else 0.0
    for i in range(1, len(prof)):
        prof[i] = min(prof[i], prof[i - 1])          # never rises outward
    prof *= np.clip((R - np.arange(len(prof))) / (R * 0.3), 0, 1)   # and is gone by R
    p = np.interp(d, np.arange(len(prof)), prof, right=0.0).astype(np.float32) * 0.85
    keep = np.where(band, 0.35, 1.0)[..., None]
    out = out - p[..., None] * keep
    # the disc: a harmonic fill from its rim (no light of its own left behind)
    core = d < core_r
    f = out.copy()
    for _ in range(400):
        avg = 0.25 * (np.roll(f, 1, 0) + np.roll(f, -1, 0) + np.roll(f, 1, 1) + np.roll(f, -1, 1))
        f = np.where(core[..., None], avg, out)
    out = f
    out = np.maximum(out, img * 0.25)
print("max lum after:", float((out @ np.array([0.2126, 0.7152, 0.0722], np.float32))[: H // 2].max()))
Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(SKY, "sky_night_nomoon.png"))
print("wrote", os.path.join(SKY, "sky_night_nomoon.png"))

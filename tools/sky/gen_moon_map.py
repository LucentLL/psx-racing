"""Paint the game's moon map (moon-1221): Assets/PSXRacing/Resources/Sky/moon_albedo.png.

The owner, 2026-12-21: "the moon has no detail and is just a blank, dull white circle." No download: the near
side is painted here from what any atlas shows - the maria at their real places and sizes (selenographic
latitude / longitude, diameter in km at 30.3 km a degree), the bright highlands around them, craters on a
power law (more and fresher in the highlands than on the maria), and the ray craters (Tycho, Copernicus,
Kepler, Aristarchus) with their streaks. Seeded: the same map every run.

FORMAT (the texture slot: a better map can replace this file, same name, same layout):
  * square, the near side in ORTHOGRAPHIC projection as seen from the earth: the disc fills the square,
    lunar north UP, Mare Crisium on the RIGHT (the moon's east, the sky's west), the centre the sub-earth point
  * RGB = albedo (sRGB, the full moon's look: highlands ~0.62, maria ~0.30 of white before the shader's gain)
  * A   = height, 0.5 = mean, for the terminator's relief (PSXMoon.cginc reads it only near the terminator)
  * outside the disc: the limb's colour carried out, so mips and bilinear taps never pull in black

REFERENCE (owner, 2026-12-21: "Yes, download real public-domain moon to use for reference"): given the path
of the NASA SVS CGI Moon Kit colour map (equirectangular, public domain, credit NASA SVS / LRO; it lives in
the art folder's Reference_Photos/Sky and is NEVER copied into the repo), the ground's TONE is traced from it at
about two thirds of a degree - a pixel or two of the disc on a 1080-line screen - and the broad warm / cool cast
at 1.5; the small craters, the mottle and the height are painted here over that tone. (The first map traced only
a mask of the maria: at the game's size it read as round grey blots on a white ball.) Without the reference, the
hand-placed maria list below is used.

Run:  py -I tools/sky/gen_moon_map.py [size=512] [reference.jpg]
"""
import math, os, sys
import numpy as np
from PIL import Image

SIZE = int(sys.argv[1]) if len(sys.argv) > 1 else 512
REF = sys.argv[2] if len(sys.argv) > 2 else None
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "Sky", "moon_albedo.png"))
KM_PER_DEG = 30.33
rng = np.random.default_rng(19991024)

# ---- the sphere seen face-on -------------------------------------------------------------------
u = (np.arange(SIZE) + 0.5) / SIZE * 2 - 1
X, Y = np.meshgrid(u, -u)                     # x right (lunar east), y up (lunar north)
R2 = X * X + Y * Y
inside = R2 <= 1.0
scale = np.where(R2 > 0.999, 1.0 / np.sqrt(np.maximum(R2, 1e-9)) * 0.9995, 1.0)   # carry the limb outward
Xc, Yc = X * scale, Y * scale
Zc = np.sqrt(np.clip(1 - Xc * Xc - Yc * Yc, 0, 1))  # toward the earth
P = np.stack([Xc, Yc, Zc], -1)


def vec(lat, lon):
    la, lo = math.radians(lat), math.radians(lon)
    return np.array([math.cos(la) * math.sin(lo), math.sin(la), math.cos(la) * math.cos(lo)])


def ang(c):
    return np.arccos(np.clip(P @ c, -1, 1))   # radians from a centre


# smooth 3-D noise: random-phase sinusoids on the sphere (no grid, no seams, deterministic)
def fbm(oct=5, base=3.0, seed=0):
    g = np.random.default_rng(seed)
    out = np.zeros(P.shape[:2])
    amp, f = 1.0, base
    for _ in range(oct):
        for _k in range(6):
            d = g.normal(size=3); d /= np.linalg.norm(d)
            out += amp * np.sin(f * (P @ d) * math.pi + g.uniform(0, 2 * math.pi))
        amp *= 0.55; f *= 2.03
    return out / np.abs(out).max()


n_edge = fbm(5, 4.0, 1)
n_tone = fbm(6, 6.0, 2)
n_fine = fbm(5, 40.0, 3)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---- the maria (lat, lon, diameter km, darkness 0..1, blue-ness -1 brown .. +1 blue) ------------
MARIA = [
    ("Imbrium", 33.0, -16.0, 1145, 0.85, -0.2), ("Serenitatis", 28.0, 17.5, 707, 0.70, -0.3),
    ("Tranquillitatis", 8.5, 31.4, 873, 0.95, 0.8), ("Crisium", 17.0, 59.1, 556, 0.85, 0.2),
    ("Fecunditatis", -7.8, 51.3, 909, 0.75, 0.3), ("Nectaris", -15.2, 35.5, 333, 0.75, 0.1),
    ("Nubium", -21.3, -16.6, 715, 0.70, -0.1), ("Humorum", -24.4, -38.6, 389, 0.80, 0.0),
    ("Cognitum", -10.0, -23.1, 376, 0.70, 0.2), ("Insularum", 7.5, -30.9, 513, 0.65, 0.1),
    ("Vaporum", 13.3, 3.6, 245, 0.75, -0.2), ("Sinus Medii", 2.4, 1.7, 335, 0.55, 0.0),
    ("Sinus Iridum", 44.1, -31.5, 236, 0.75, 0.0), ("Sinus Aestuum", 10.9, -8.8, 290, 0.65, -0.1),
    ("Spumans", 1.1, 65.1, 139, 0.6, 0.2), ("Undarum", 6.8, 68.4, 243, 0.6, 0.2),
    ("Marginis", 13.3, 86.1, 420, 0.6, 0.1), ("Smythii", -1.3, 87.5, 373, 0.6, 0.1),
    ("Lacus Somniorum", 38.0, 29.2, 384, 0.5, -0.2), ("Palus Putredinis", 26.5, 0.4, 161, 0.5, -0.2),
    ("Sinus Roris", 54.0, -46.0, 300, 0.55, 0.0), ("Vaporum E", 18.0, 10.0, 200, 0.45, -0.2),
    # Oceanus Procellarum: the great irregular western sea, laid as overlapping lobes
    ("Procellarum 1", 18.0, -58.0, 820, 0.80, 0.6), ("Procellarum 2", 32.0, -52.0, 560, 0.75, 0.5),
    ("Procellarum 3", 2.0, -52.0, 640, 0.75, 0.6), ("Procellarum 4", -8.0, -60.0, 420, 0.70, 0.5),
    ("Procellarum 5", 44.0, -60.0, 420, 0.70, 0.4), ("Procellarum 6", 12.0, -42.0, 420, 0.65, 0.5),
    # Mare Frigoris: the long band across the north
    ("Frigoris 1", 57.0, -35.0, 300, 0.60, 0.0), ("Frigoris 2", 57.0, -12.0, 290, 0.65, 0.0),
    ("Frigoris 3", 57.0, 10.0, 280, 0.65, 0.0), ("Frigoris 4", 56.0, 32.0, 240, 0.55, 0.0),
    ("Australe", -46.0, 91.0, 600, 0.45, 0.0), ("Grimaldi", -5.2, -68.6, 172, 0.95, 0.0),
]
# Each sea is a FIELD (1 at its centre falling off past its radius), measured from a domain-warped point
# so its shore is ragged; the fields are SUMMED, then thresholded, so neighbouring seas run together
# through their straits as the real ones do (Serenitatis into Tranquillitatis, Imbrium into Procellarum)
# rather than standing as separate round blots.
wx, wy, wz = fbm(4, 5.0, 11), fbm(4, 5.0, 12), fbm(4, 5.0, 13)
Pw = P + 0.075 * np.stack([wx, wy, wz], -1)
Pw /= np.linalg.norm(Pw, axis=-1, keepdims=True)
field = np.zeros(P.shape[:2]); blue = np.zeros_like(field); best = np.zeros_like(field)
for name, la, lo, dkm, dark, bl in MARIA:
    r = math.radians(dkm / KM_PER_DEG / 2)
    d = np.arccos(np.clip(Pw @ vec(la, lo), -1, 1))
    f = np.exp(-(d / (r * 1.05)) ** 4) * dark          # flat-topped: a basin floor, then a shore
    blue = np.where(f > best, bl, blue); best = np.maximum(best, f)
    field += f
mare = smooth(0.45, 0.78, field + 0.12 * n_edge) * np.clip(0.75 + 0.35 * field, 0, 1.05)
mare = np.clip(mare, 0, 1)
cast = np.ones(P.shape[:2] + (3,), np.float32)
if REF:
    from PIL import ImageFilter
    im = Image.open(REF).convert("RGB")
    sig = im.size[0] / 360.0 * 1.5                    # blur to ~1.5 degrees: shapes, not detail
    ref = np.asarray(im.filter(ImageFilter.GaussianBlur(sig))).astype(np.float32) / 255.0
    rh, rw = ref.shape[:2]
    lat = np.degrees(np.arcsin(np.clip(P[..., 1], -1, 1))); lon = np.degrees(np.arctan2(P[..., 0], P[..., 2]))
    fx = (lon + 180.0) / 360.0 * rw - 0.5; fy = (90.0 - lat) / 180.0 * rh - 0.5
    x0 = np.clip(np.floor(fx).astype(int), 0, rw - 1); y0 = np.clip(np.floor(fy).astype(int), 0, rh - 1)
    x1 = np.clip(x0 + 1, 0, rw - 1); y1 = np.clip(y0 + 1, 0, rh - 1)
    tx = (fx - np.floor(fx))[..., None]; ty = (fy - np.floor(fy))[..., None]
    smp = (ref[y0, x0] * (1 - tx) + ref[y0, x1] * tx) * (1 - ty) + (ref[y1, x0] * (1 - tx) + ref[y1, x1] * tx) * ty
    rl = smp @ np.array([0.2126, 0.7152, 0.0722], np.float32)
    # dark = sea: the near side's 15th..50th luminance percentiles span shore to highland
    mare = np.clip(1.0 - smooth(0.36, 0.50, rl + 0.012 * n_edge), 0, 1)
    blue = np.clip((smp[..., 2] - smp[..., 0]) / np.maximum(rl, 1e-3) * 6.0, -1, 1)
    cast = smp / np.maximum(rl, 1e-3)[..., None]
    # the tone, finer: what the eye reads as the moon's face is the maria's own greys and their ragged shores
    ref2 = np.asarray(im.filter(ImageFilter.GaussianBlur(im.size[0] / 360.0 * 0.45))).astype(np.float32) / 255.0
    s2 = (ref2[y0, x0] * (1 - tx) + ref2[y0, x1] * tx) * (1 - ty) + (ref2[y1, x0] * (1 - tx) + ref2[y1, x1] * tx) * ty
    tone = np.clip((s2 @ np.array([0.2126, 0.7152, 0.0722], np.float32)) ** 2.2 * 1.50, 0.05, 0.86)
    cast = 1.0 + (cast / cast[inside].mean(0) - 1.0) * 0.8   # the broad warm / cool cast, a little softened

# ---- the albedo: highlands bright and mottled, maria dark with their own tone ---------------------
high = 0.60 + 0.07 * n_tone + 0.05 * n_fine
sea = 0.29 + 0.06 * n_tone + 0.02 * n_fine
if REF:
    # the reference's broad tone inside each terrain (Serenitatis paler than Tranquillitatis, the bright
    # southern uplands), and a fine speckle in the highlands: the crater-saturated ground read from afar
    sea = np.clip(0.20 + 0.9 * (rl - 0.33), 0.15, 0.34) + 0.03 * n_tone + 0.015 * n_fine
    high = np.clip(0.56 + 0.8 * (rl - 0.56), 0.42, 0.72) + 0.05 * n_tone + 0.03 * n_fine
    sp = rng.normal(size=P.shape[:2]).astype(np.float32)
    sp = (sp + np.roll(sp, 1, 0) + np.roll(sp, 1, 1) + np.roll(np.roll(sp, 1, 0), 1, 1)) * 0.25
    high = high + 0.045 * sp
alb = high * (1 - mare) + sea * mare
PAINT = 1.0                                       # how strongly the painted craters mark the albedo
if REF:
    alb = tone * (1.0 + (alb / np.maximum(0.60 * (1 - mare) + 0.24 * mare, 0.1) - 1.0) * 0.30)
    PAINT = 0.45                                  # the traced tone has the big rays and rims already
height = 0.03 * n_tone * (1 - mare) - 0.02 * mare      # maria lie low

# ---- craters -------------------------------------------------------------------------------------
def crater(la, lo, dkm, fresh, floor_dark=0.0, rays=0.0, ray_len=12.0, seed=0):
    global alb, height
    r = math.radians(dkm / KM_PER_DEG / 2)
    c = vec(la, lo)
    # pixel box around its projection
    cx, cy = c[0], c[1]
    rp = (r * 1.8 + (r * ray_len if rays > 0 else 0)) * 1.05
    x0 = int(max(0, (cx - rp + 1) / 2 * SIZE - 2)); x1 = int(min(SIZE, (cx + rp + 1) / 2 * SIZE + 3))
    y0 = int(max(0, (1 - (cy + rp)) / 2 * SIZE - 2)); y1 = int(min(SIZE, (1 - (cy - rp)) / 2 * SIZE + 3))
    if x1 <= x0 or y1 <= y0:
        return
    sub = P[y0:y1, x0:x1]
    d = np.arccos(np.clip(sub @ c, -1, 1))
    t = d / r
    amp = (dkm / 100.0) ** 0.6 * 0.10
    bowl = np.where(t < 1, -(1 - t * t), 0.0) * (0.35 if dkm > 60 else 0.9)
    rim = np.exp(-((t - 1.0) / 0.16) ** 2) * 0.35
    ejecta = np.where(t > 1, np.exp(-(t - 1) * 2.5) * 0.08, 0.0)
    height[y0:y1, x0:x1] += amp * (bowl + rim + ejecta)
    a = alb[y0:y1, x0:x1]
    a0 = a
    a = a + fresh * (0.10 * np.exp(-((t - 1.0) / 0.25) ** 2) + 0.06 * np.where(t > 1, np.exp(-(t - 1) * 1.8), 0.0)
                     + 0.05 * (t < 1))
    a = a - 0.04 * np.exp(-((t - 0.97) / 0.07) ** 2) * (1 - fresh)      # an old rim's shadowed inner wall
    if floor_dark > 0:
        a = np.where(t < 0.85, a * (1 - floor_dark) + 0.22 * floor_dark, a)
    if rays > 0:
        g = np.random.default_rng(seed)
        # bearing of each point around the centre, on the tangent plane
        e1 = np.cross(c, [0, 1, 0]); e1 /= np.linalg.norm(e1); e2 = np.cross(c, e1)
        th = np.arctan2(sub @ e2, sub @ e1)
        ray = np.zeros_like(t)
        for _ in range(int(14 + 10 * rays)):
            b = g.uniform(-math.pi, math.pi); wdt = g.uniform(0.02, 0.07); ln = g.uniform(0.3, 1.0) * ray_len
            dth = np.angle(np.exp(1j * (th - b)))
            ray += np.exp(-(dth / wdt) ** 2) * np.clip(1 - (t - 1) / ln, 0, 1) ** 1.5 * g.uniform(0.5, 1.0)
        ray = np.where(t > 1.0, ray, 0) + np.where(t > 1, np.exp(-(t - 1) * 1.2) * 0.6, 0)
        a = a + rays * 0.16 * np.clip(ray, 0, 1.3)
    alb[y0:y1, x0:x1] = a0 + (a - a0) * PAINT


# the random population: many small, few large; fewer and smaller on the maria (younger surface)
N = 1800
for i in range(N):
    zz = rng.uniform(-0.05, 1.0)           # the near side, a little past the limb
    phi = rng.uniform(0, 2 * math.pi)
    v = np.array([math.sqrt(1 - zz * zz) * math.cos(phi), math.sqrt(1 - zz * zz) * math.sin(phi), zz])
    la = math.degrees(math.asin(v[1])); lo = math.degrees(math.atan2(v[0], v[2]))
    # power law: diameters 6 - 180 km
    dkm = 11.0 * (1 - rng.uniform()) ** (-1 / 1.5)
    if dkm > 180:
        continue
    py, px = int((1 - v[1]) / 2 * (SIZE - 1)), int((v[0] + 1) / 2 * (SIZE - 1))
    on_mare = mare[min(py, SIZE - 1), min(px, SIZE - 1)] > 0.4
    if on_mare and (dkm > 40 or rng.uniform() < 0.7):
        continue
    fresh = rng.uniform() ** 3 * (1.0 if dkm < 40 else 0.4)
    crater(la, lo, dkm, fresh)

# HIGHLAND MICRO-RELIEF (MOON-2: "so they do not read as a smooth white ball at full moon"). The real
# highlands are saturated with 20-80 km craters - each a slightly darker floor or a brighter rim, a few
# texels at the game's mip - and that mottle is what makes a full moon's bright ground look rough.
for i in range(1400):
    zz = rng.uniform(0.0, 1.0); phi = rng.uniform(0, 2 * math.pi)
    v = np.array([math.sqrt(1 - zz * zz) * math.cos(phi), math.sqrt(1 - zz * zz) * math.sin(phi), zz])
    py, px = int((1 - v[1]) / 2 * (SIZE - 1)), int((v[0] + 1) / 2 * (SIZE - 1))
    if mare[min(py, SIZE - 1), min(px, SIZE - 1)] > 0.25:
        continue
    la = math.degrees(math.asin(v[1])); lo = math.degrees(math.atan2(v[0], v[2]))
    dkm = rng.uniform(18, 75)
    crater(la, lo, dkm, rng.uniform() ** 2 * 0.8, floor_dark=rng.uniform(0.0, 0.25))
# and a mottle a few texels across, in the highlands' albedo and height
mt = rng.normal(size=(SIZE // 4, SIZE // 4)).astype(np.float32)
mt = np.asarray(Image.fromarray(mt).resize((SIZE, SIZE), Image.BICUBIC))
hm = rng.normal(size=(SIZE // 2, SIZE // 2)).astype(np.float32)
hm = np.asarray(Image.fromarray(hm).resize((SIZE, SIZE), Image.BICUBIC))
alb = alb + 0.05 * PAINT * mt * (1 - mare)
height = height + 0.012 * hm * (1 - mare)

# the named ones (lat, lon, diameter km, fresh, dark floor, rays, ray length in radii)
NAMED = [
    ("Clavius", -58.4, -14.4, 225, 0.0, 0.0, 0.0, 0), ("Ptolemaeus", -9.3, -1.9, 153, 0.0, 0.25, 0.0, 0),
    ("Alphonsus", -13.4, -3.2, 108, 0.1, 0.1, 0.0, 0), ("Arzachel", -18.2, -1.9, 96, 0.2, 0.0, 0.0, 0),
    ("Plato", 51.6, -9.4, 101, 0.0, 0.75, 0.0, 0), ("Archimedes", 29.7, -4.0, 83, 0.1, 0.45, 0.0, 0),
    ("Theophilus", -11.4, 26.4, 100, 0.5, 0.0, 0.0, 0), ("Cyrillus", -13.2, 24.0, 98, 0.1, 0.0, 0.0, 0),
    ("Catharina", -18.1, 23.6, 100, 0.0, 0.0, 0.0, 0), ("Langrenus", -8.9, 61.0, 132, 0.6, 0.0, 0.3, 4),
    ("Petavius", -25.1, 60.4, 177, 0.3, 0.0, 0.0, 0), ("Maginus", -50.0, -6.2, 194, 0.0, 0.0, 0.0, 0),
    ("Copernicus", 9.6, -20.1, 93, 1.0, 0.0, 1.0, 9, ), ("Tycho", -43.3, -11.2, 85, 1.0, 0.0, 1.4, 16),
    ("Kepler", 8.1, -38.0, 31, 1.0, 0.0, 0.8, 10), ("Aristarchus", 23.7, -47.4, 40, 1.0, 0.0, 0.6, 6),
    ("Proclus", 16.1, 46.8, 28, 1.0, 0.0, 0.5, 7), ("Eratosthenes", 14.5, -11.3, 58, 0.3, 0.0, 0.0, 0),
    ("Gassendi", -17.5, -40.1, 110, 0.1, 0.2, 0.0, 0), ("Schickard", -44.3, -55.3, 206, 0.0, 0.2, 0.0, 0),
    ("Endymion", 53.9, 57.0, 123, 0.0, 0.5, 0.0, 0), ("Posidonius", 31.8, 29.9, 95, 0.0, 0.1, 0.0, 0),
    ("Manilius", 14.5, 9.1, 38, 0.8, 0.0, 0.2, 4), ("Menelaus", 16.3, 16.0, 26, 0.9, 0.0, 0.2, 4),
    ("Stevinus", -32.5, 54.2, 74, 0.9, 0.0, 0.4, 6), ("Furnerius", -36.0, 60.4, 135, 0.0, 0.0, 0.0, 0),
]
for i, (name, la, lo, dkm, fresh, fdark, rays, rlen) in enumerate(NAMED):
    crater(la, lo, dkm, fresh, fdark, rays, max(rlen, 1), seed=100 + i)

# ---- out -----------------------------------------------------------------------------------------
alb = np.clip(alb, 0.05, 1.0)
tint_r = 1.0 + 0.020 * (-blue) * mare
tint_b = 1.0 + 0.035 * blue * mare
rgb = np.stack([alb * 0.995 * tint_r, alb * 0.985, alb * 0.955 * tint_b], -1)
if REF:
    rgb = np.stack([alb, alb * 0.99, alb * 0.97], -1) * cast
rgb = np.clip(rgb, 0, 1) ** (1 / 2.2)                   # stored sRGB, as the import reads it
h = np.clip(0.5 + height * 2.2, 0, 1)
img = np.concatenate([rgb, h[..., None]], -1)
Image.fromarray((img * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT)
print("wrote", OUT, SIZE, "x", SIZE, " albedo highland/mare mean:",
      round(float(alb[inside & (mare < 0.1)].mean()), 3), round(float(alb[inside & (mare > 0.6)].mean()), 3))

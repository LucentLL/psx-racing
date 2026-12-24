# cars2-1221: the two corrections some deliveries' sheets need before the game can read them, used by BOTH the 512
# sheet (hd2sheet.py's input) and the HD stage (stage_carhd.py), so the two tiers never disagree.
#   SWATCH: a delivery whose windows wear an UNTEXTURED opaque material (Soarer v10 to v13: "exterior window tint", linear
#     0.0062 / 0.0105 / 0.014, metal 0.19, roughness 0.17). The game draws a body off ONE sheet, so the tint is
#     painted once into a block of the sheet no UV touches, and export_models.mjs pins the windows' UVs to its middle
#     (`uvPin.at`). x, y, n are pixels of the 2048 x 1024 sheet, row 0 at the top.
#   GLOSS: a delivery whose colour alpha is a finish weight (Accord sedan v11: 217 values) instead of the game's
#     class: 255 where it is glossy or the mask names glass / metal / paint, else 128 (matte).
#   PAD: a sheet whose islands have too little padding (CTR yellow v08: 3 px of yellow, then the blue car's own colour;
#     the sedan v11: about 6 px, then black). The game samples these sheets with mipmaps, so from the fourth-size mip on
#     the background bleeds in along every panel edge (blue lines on a yellow car). The islands' edge colours are grown
#     outward over texels NO face uses; no texel a face samples is touched. Colour only.
#   SHADE: a shadow baked into the paint that the model no longer has (rearglass-1223; the full-size sedan family v11: a
#     rectangle of paint x 0.69 round the number plate's recess, whose housing is a trapezoid now, so its corners stood
#     on the boot lid as a flat darker rectangle). The paint in the box is divided by the factor; `keep` = the bright
#     bar's own colour, which was never in the shadow.
#   STUB: bright trim cut to the same old rectangle (the same sedans: the strip over the plate's recess stood 9 texels, 4 cm,
#     past the frame on both sides). Each box goes back to the paint above and below it in colour, ORM and mask, and flat
#     in the normal map (with the strip's bevel round it); the strip over the frame stays.
#   CORNER: a body corner that wears the side view of the sheet instead of the rear view (r33_corner.py; the R33 v02's quarter behind
#     the lamps). `tone`: over these columns the side view's painted brightness runs into the rear view's constant one, so no step is
#     left where the two meet. `line`: the panel line round the lamps, drawn again on the side view in the profile of the delivery's
#     own door line (colour x 0.44, a groove in the normal map, AO, roughness and coat with it).
import os
import numpy as np
from PIL import Image, ImageDraw

SWATCH = {
    'lux_coupe_97': dict(x=840, y=8, n=48, rgb=(18, 26, 31), orm=(255, 43, 48, 224)),
}
GLOSS = {
    'sedan_98': 'Accord_Sedan_Traffic_v11/Maps/Accord_matmask_hd.png',
}

_CV = dict(x0=1421, x1=1567, y0=291, y1=350, k=0.69, keep=(170, 180, 187))
SHADE = {'crown_victoria': _CV, 'fullsize_taxi': _CV, 'fullsize_police': _CV, 'fullsize_trooper': _CV}

_CV_STUB = ((1419, 1430, 283, 290), (1558, 1569, 283, 290))   # x0, x1, y0, y1
STUB = {'crown_victoria': _CV_STUB, 'fullsize_taxi': _CV_STUB, 'fullsize_police': _CV_STUB, 'fullsize_trooper': _CV_STUB}

PAD = {
    'flatsix_coupe_87': ('flatsix_coupe_87_v08/flatsix_coupe_87_v08.obj', 32),
    'sedan_98': ('sedan_98_v11/sedan_98_v11.obj', 32),
}

def _covered(obj, w, h, skip_wheels):
    """Every texel a face of the converted OBJ samples (faces drawn with their outline, half a texel generous)."""
    im = Image.new('L', (w, h), 0); d = ImageDraw.Draw(im); vt = []; on = True
    for l in open(obj, encoding='utf-8'):
        if l.startswith('vt '): q = l.split(); vt.append((float(q[1]) * w - .5, (1 - float(q[2])) * h - .5))
        elif l.startswith('o '): on = not (skip_wheels and l[2:].startswith('Wheel_'))
        elif on and l.startswith('f '): d.polygon([vt[int(c.split('/')[1]) - 1] for c in l.split()[1:]], fill=255, outline=255)
    return np.asarray(im) > 0

def pad(key, rgba):
    if key not in PAD: return rgba
    rel, px = PAD[key]; obj = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'converted', *rel.split('/'))
    done = _covered(obj, rgba.shape[1], rgba.shape[0], os.path.exists(os.path.join(os.path.dirname(obj), 'wheel.png')))
    out = rgba.astype(np.float32)
    for _ in range(px):
        n = np.zeros_like(out); w = np.zeros(done.shape, np.float32)
        for ax, sh in ((0, 1), (0, -1), (1, 1), (1, -1)):
            r = np.roll(done, sh, ax).astype(np.float32); n += np.roll(out, sh, ax) * r[..., None]; w += r
        new = ~done & (w > 0); out[new] = n[new] / w[new][:, None]; done = done | new
    out = np.clip(np.round(out), 0, 255).astype(np.uint8)
    out[..., 3] = np.where(out[..., 3] >= 192, 255, 128) if set(np.unique(rgba[..., 3])) <= {128, 255} else out[..., 3]
    return out

def shade(key, rgba):
    s = SHADE.get(key)
    if s is None: return rgba
    out = rgba.copy(); b = out[s['y0']:s['y1'], s['x0']:s['x1'], :3]; c = b.astype(np.float32)
    lit = np.clip(np.round(c / s['k']), 0, 255)
    bar = np.abs(c - np.array(s['keep'], np.float32)).max(-1) <= 6
    b[:] = np.where(bar[..., None], c, lit).astype(np.uint8)
    return out

def stub(key, a, bevel=0):
    if key not in STUB: return a
    a = a.copy()
    for i, (x0, x1, y0, y1) in enumerate(STUB[key]):
        if bevel:
            a[y0 - bevel:y1 + bevel, x0 - (bevel if i == 0 else 0):x1 + (bevel if i else 0), :3] = (128, 128, 255); continue
        t = ((np.arange(y0, y1) - y0 + 1) / (y1 - y0 + 1.0))[:, None, None]
        up, down = a[y0 - 1, x0:x1].astype(np.float64)[None], a[y1, x0:x1].astype(np.float64)[None]
        a[y0:y1, x0:x1] = np.clip(np.round(up * (1 - t) + down * t), 0, 255).astype(a.dtype)
    return a

CORNER = {
    'gtr_97': dict(tone=(840, 925, 44, 122, 182.), line=((956.3, 81.3), (958.4, 83.0), (958.6, 84.7), (957.8, 86.4), (957.5, 88.0), (956.7, 89.7), (955.9, 91.4), (955.4, 96.5), (954.8, 101.5), (954.7, 108.3), (954.7, 121.0))),
}

def corner(key, a, kind):
    if key not in CORNER: return a
    s = CORNER[key]; h, w = a.shape[:2]; out = a.astype(np.float64); f = w / 2048.
    x0, x1, y0, y1, tone = s['tone']; c0, c1, r0, r1 = (int(round(q * f)) for q in (x0, x1, y0, y1))
    if kind == 'colour':
        end = int(1015 * f); ref = np.median(out[r0:r1, c0 - int(60 * f):c0, :3].mean(-1), 1); t = np.clip((np.arange(c0, end) + .5 - c0) / (c1 - c0), 0, 1); t = t * t * (3 - 2 * t)
        fade = np.clip((np.arange(r0, r1) + .5 - r0) / (8 * f), 0, 1) * np.clip((r1 - np.arange(r0, r1) - .5) / (5 * f), 0, 1)
        out[r0:r1, c0:end, :3] *= 1 + ((tone / ref - 1) * fade)[:, None, None] * t[None, :, None]
    q = np.array(s['line']); bx0, bx1, by0, by1 = int((q[:, 0].min() - 8) * f), int((q[:, 0].max() + 8) * f), int((q[:, 1].min() - 6) * f), int((q[:, 1].max() + 6) * f)
    X, Y = np.meshgrid((np.arange(bx0, bx1) + .5) / f, (np.arange(by0, by1) + .5) / f); best = np.full(X.shape, 1e9); dx = np.zeros(X.shape); dy = np.zeros(X.shape)
    for (ax, ay), (bx, by) in zip(q[:-1], q[1:]):
        L = np.hypot(bx - ax, by - ay); u = np.clip(((X - ax) * (bx - ax) + (Y - ay) * (by - ay)) / L ** 2, 0, 1); ex, ey = X - ax - u * (bx - ax), Y - ay - u * (by - ay); e = np.hypot(ex, ey); m = e < best
        best[m], dx[m], dy[m] = e[m], ex[m], ey[m]
    k = np.exp(-best ** 2 / (2 * .9 ** 2))[..., None]; b = out[by0:by1, bx0:bx1]
    if kind == 'colour': b[..., :3] *= 1 - .56 * k
    elif kind == 'orm': b[:] = b * (1 - k) + np.array([121, 114, 90, 147.][:b.shape[-1]]) * k
    else: b[..., 0] -= 42 * dx * k[..., 0]; b[..., 1] += 42 * dy * k[..., 0]; b[..., 2] = np.sqrt(np.maximum(127.5 ** 2 - (b[..., 0] - 127.5) ** 2 - (b[..., 1] - 127.5) ** 2, 0)) + 127.5
    return np.clip(np.round(out), 0, 255).astype(np.uint8)

def _block(key, a, value):
    s = SWATCH.get(key)
    if s is None: return a
    a = a.copy()
    a[s['y']:s['y'] + s['n'], s['x']:s['x'] + s['n']] = np.array(value, a.dtype)
    return a

def colour(key, rgba, cars):
    if key in GLOSS:
        m = np.asarray(Image.open(os.path.join(cars, GLOSS[key])).convert('RGBA'))
        gloss = (rgba[..., 3] >= 128) | (m[..., 0] >= 128) | (m[..., 1] >= 128) | (m[..., 3] >= 128)
        rgba = rgba.copy(); rgba[..., 3] = np.where(gloss, 255, 128)
    rgba = corner(key, stub(key, shade(key, pad(key, rgba))), 'colour')
    return _block(key, rgba, SWATCH[key]['rgb'] + (255,)) if key in SWATCH else rgba

def normal(key, rgb): return corner(key, rgb, 'normal') if key in CORNER else _block(key, stub(key, rgb, 5), (128, 128, 255) + (255,) * (rgb.shape[-1] - 3))
def orm(key, rgba): return _block(key, rgba, SWATCH[key]['orm']) if key in SWATCH else corner(key, stub(key, rgba), 'orm')
def matmask(key, rgba): return _block(key, stub(key, rgba), (255, 0, 0, 0))
def touched(key): return key in SWATCH or key in GLOSS or key in PAD or key in SHADE or key in CORNER

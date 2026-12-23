# WHEEL PAINT CHECK (12-23: the '96 pony coupe's tyres turned with big patches of blue body paint; its delivery had laid a
# door panel over the tyre's place in the sheet). Run before a build: py -I tools/wheel-paint-check.py
# exit 1 = a tyre takes body paint, or a rim does that is not in PAINTED_RIMS, or a wheel reads outside its sheet.
# A car's colour is its sheet, so this paints the sheet magenta wherever the BODY's paint lies and looks at the wheels:
#   1. every texel under a painted panel of the body (its UV triangles), whatever colour it is: black on black counts too
#   2. every texel the shell's material mask calls paint
#   3. every texel that follows the body's colour from sheet to sheet (shells with more than one)
#   4. on a shell with one colour: every texel in the hue of the body, when that is a real colour (this one also on a wheel
#      sheet of its own; with more colours rule 3 tells a painted texel from a brown one that happens to be near)
# and gives the share of the tyre's and the rim's area that comes out magenta, front and rear, over all sheets.
#   py -I tools/wheel-paint-check.py coupe_03 sedan_98    only these
#   ... --pictures DIR     DIR/wheel_paint.png: every wheel from outside, as it is and with the magenta
import sys, os, math
import numpy as np
from PIL import Image, ImageDraw
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + '/Assets/PSXRacing/'
MODELS, MASKS = ROOT + 'Art/Car/Models/', ROOT + 'Resources/CarMatMask/'
LIMIT = 0.002        # two thousandths of the area: a texel's edge
RULES = {}
PAINTED_RIMS = {}    # shell: why its rims wear the body's colour on purpose
N = 7; G = np.array([(a + 1/3, b + 1/3) for a in range(N) for b in range(N - a)] + [(a + 2/3, b + 2/3) for a in range(N - 1) for b in range(N - 1 - a)]) / N
BARY = np.stack([1 - G.sum(1), G[:, 0], G[:, 1]], 1)


def load(path):
    v, t, F = [], [], []
    for l in open(path, encoding='utf-8', errors='ignore'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('f '):
            f = [[int(x or 0) - 1 for x in q.split('/')[:2]] for q in l.split()[1:]]; F += [(f[0], f[a], f[a + 1]) for a in range(1, len(f) - 1)]
    F = np.array(F); return np.array(v)[F[..., 0]], np.array(t)[F[..., 1]]


def texel(U, shape):
    """(row, column) of the samples of faces; a U past the sheet wraps"""
    uv = np.einsum('sc,fck->fsk', BARY, U); H, W = shape[:2]
    return np.clip(((1 - uv[..., 1]) % 1 * H).astype(int), 0, H - 1), np.clip((uv[..., 0] % 1 * W).astype(int), 0, W - 1)


def hsv(a):
    a = a[..., :3].astype(float) / 255; hi, lo = a.max(-1), a.min(-1); c = hi - lo; d = np.where(c > 0, c, 1); r, g, b = a[..., 0], a[..., 1], a[..., 2]
    h = np.where(hi == r, (g - b) / d % 6, np.where(hi == g, (b - r) / d + 2, (r - g) / d + 4)) * 60; return h, c / np.maximum(hi, 1e-6), hi


def area(P): return np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / 2


def near(h, s, v, hue): return (np.abs((h - hue + 180) % 360 - 180) < 14) & (s > .33) & (v > .12)


def body_paint(key):
    """per body sheet: name, picture, magenta map; and the hues of the paints"""
    d = MODELS + key + '/textures/'; names = sorted(f[:-4] for f in os.listdir(d) if f.endswith('.png') and f != 'wheel.png')
    pics = [np.asarray(Image.open(d + n + '.png').convert('RGBA')) for n in names]; P, U = load(MODELS + key + '/' + key + '.obj'); A = area(P); out, hues = [], []
    n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    skin = (P.mean(1)[:, 1] > .3 * P[..., 1].max()) & (n[:, 1] > -.3)      # the outside of the car, not its floor
    same = [q for q in pics if q.shape == pics[0].shape]; moves = np.zeros(pics[0].shape[:2], bool)
    n_, hits = 0, np.zeros(pics[0].shape[:2], int)                              # rule 3: wears each sheet's own paint colour
    for q in same if len(same) > 1 else []:
        h, s, v = hsv(q); r, c = texel(U[skin], q.shape); k = np.where((s > .33) & (v > .12), (h // 24).astype(int), 20)[r, c]; b = np.bincount(k.ravel(), np.repeat(A[skin][:, None], len(BARY), 1).ravel(), 21)
        if b[:20].max() > .3 * b.sum(): t = b[:20].argmax(); on = k == t; n_ += 1; hits += near(h, s, v, float(np.median(h[r, c][on])))
    if n_ > 1: moves = hits >= .75 * n_
    m = MASKS + key + '_matmask.png'; mask = np.asarray(Image.open(m).convert('RGBA')) if os.path.exists(m) else None
    for name, pic in zip(names, pics):
        H, W = pic.shape[:2]; r, c = texel(U, pic.shape); h, s, v = hsv(pic); w = np.repeat(A[:, None], len(BARY), 1)[skin]
        # the paint: the colour most of the outside wears (what the mask calls paint, when there is one)
        q = pic[r, c, :3][skin].astype(int)
        if mask is not None:
            pa = np.asarray(Image.fromarray(mask[..., 3]).resize((W, H), Image.NEAREST))[r, c][skin] > 127
            if pa.any(): w = w * pa
        qh, qs, qv = hsv(q); k = np.where((qs > .33) & (qv > .12), 8 + (qh // 24).astype(int), np.minimum(qv * 8, 7).astype(int)); top = np.bincount(k.ravel(), w.ravel(), 24).argmax(); paint = np.average(q[k == top], 0, w[k == top])
        ph, ps, pv = (float(x[0]) for x in hsv(paint[None])); is_paint = np.zeros((H, W), bool)
        if ps > .33 and pv > .12: hues.append(ph); is_paint |= near(h, s, v, ph)
        else: is_paint |= np.abs(pic[..., :3].astype(int) - paint).max(-1) < 10    # a grey paint: only to find its panels, below
        if mask is not None: a = np.asarray(Image.fromarray(mask[..., 3]).resize((W, H), Image.NEAREST)) > 127; is_paint = is_paint | a if ps > .33 else a
        if moves.any() and pic.shape == pics[0].shape: is_paint = is_paint | moves
        panels = Image.new('L', (W, H), 0); dr = ImageDraw.Draw(panels); share = is_paint[r, c].mean(1)
        for f in np.nonzero(skin & (share >= .5))[0]:
            u = U[f] - np.floor(U[f].min(0) + 1e-6)
            dr.polygon([(float(x) * W - .5, float(1 - y) * H - .5) for x, y in u], fill=255)
        chroma = near(h, s, v, ph) if ps > .33 and pv > .12 and n_ < 2 else np.zeros((H, W), bool)
        under = np.asarray(panels) > 0; RULES[key, name] = dict(panel=under, hue=chroma, follows=moves, mask=a if mask is not None else None)
        mag = under | chroma | (moves if pic.shape == pics[0].shape else False)
        if mask is not None: mag = mag | a
        out.append((name, pic, mag))
    return out, hues


def wheels(key):
    for ax in 'fr':
        p = MODELS + key + '/%s_wheels_%s.obj' % (key, ax)
        if os.path.exists(p): yield ax, *load(p)


def tyre_part(P):
    """per face and sample: does it belong to the tyre? (its own piece of the wheel, or the outer quarter of a one-piece one)"""
    out = np.zeros((len(P), len(BARY)), bool); S = np.einsum('sc,fck->fsk', BARY, P); left = P[..., 0].mean(1) < 0; R0 = 0
    for side in (left, ~left):
        i = np.nonzero(side)[0]
        if not len(i): continue
        q = P[i].reshape(-1, 3); mid = (q.min(0) + q.max(0)) / 2; rad = np.hypot(P[i][..., 1] - mid[1], P[i][..., 2] - mid[2]); R = rad.max(); par = {}; R0 = R
        def f(a):
            while par.setdefault(a, a) != a: par[a] = par[par[a]]; a = par[a]
            return a
        K = [[tuple(np.round(p, 4)) for p in t] for t in P[i]]
        for t in K: par[f(t[0])] = f(t[1]); par[f(t[1])] = f(t[2])
        g = np.array([hash(f(t[0])) for t in K]); outer = {x for x in set(g.tolist()) if rad[g == x].max() > .985 * R}
        one = any(rad[g == x].min() < .5 * R for x in outer); r = np.hypot(S[i][..., 1] - mid[1], S[i][..., 2] - mid[2]) / R
        out[i] = r > .76 if one else np.isin(g, list(outer))[:, None]
    return out


def check(key):
    sheets, hues = body_paint(key); own = MODELS + key + '/textures/wheel.png'; res = []; worst = None
    if os.path.exists(own):
        pic = np.asarray(Image.open(own).convert('RGBA')); h, s, v = hsv(pic); mag = np.zeros(pic.shape[:2], bool)
        for u in hues: mag |= near(h, s, v, u)
        sheets = [('wheel', pic, mag)]
    for ax, P, U in wheels(key):
        ty = tyre_part(P); A = np.repeat(area(P)[:, None], len(BARY), 1)
        for name, pic, mag in sheets:
            r, c = texel(U, pic.shape); m = mag[r, c]
            t = (A * (m & ty)).sum() / max((A * ty).sum(), 1e-9); q = (A * (m & ~ty)).sum() / max((A * ~ty).sum(), 1e-9); res.append((ax, name, t, q))
            if worst is None or max(t, q) > worst[0]: worst = (max(t, q), ax, name, pic, mag, P, U)
    return res, worst, os.path.exists(own)


def draw(w, size=190):
    _, ax, name, pic, mag, P, U = w; i = P[..., 0].mean(1) > 0; P, U = P[i], U[i]; q = P.reshape(-1, 3); lo, hi = q.min(0), q.max(0); k = (size - 6) / (hi[1] - lo[1]); out = []
    X, Y, Z = (P[..., 2] - lo[2]) * k + 3, (hi[1] - P[..., 1]) * k + 3, P[..., 0]; zb = np.full((size, size), -1e9); a = np.zeros((size, size, 3), 'u1') + 90; b = a.copy(); H, W = pic.shape[:2]
    for x, y, z, u in zip(X, Y, Z, U):
        D = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0])
        if abs(D) < 1e-9: continue
        x0, x1, y0, y1 = max(int(x.min()), 0), min(int(x.max()) + 2, size), max(int(y.min()), 0), min(int(y.max()) + 2, size); gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
        b1 = ((gx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (gy - y[0])) / D; b2 = ((x[1] - x[0]) * (gy - y[0]) - (gx - x[0]) * (y[1] - y[0])) / D; b0 = 1 - b1 - b2; d = b0 * z[0] + b1 * z[1] + b2 * z[2]
        on = (b0 >= 0) & (b1 >= 0) & (b2 >= 0) & (d > zb[y0:y1, x0:x1]); uu = b0 * u[0, 0] + b1 * u[1, 0] + b2 * u[2, 0]; vv = b0 * u[0, 1] + b1 * u[1, 1] + b2 * u[2, 1]
        r, c = np.clip(((1 - vv) % 1 * H).astype(int), 0, H - 1), np.clip((uu % 1 * W).astype(int), 0, W - 1); zb[y0:y1, x0:x1][on] = d[on]
        a[y0:y1, x0:x1][on] = pic[r, c, :3][on]; t = np.where(mag[r, c][..., None], np.array([255, 0, 255], 'u1'), pic[r, c, :3]); b[y0:y1, x0:x1][on] = t[on]
    lift = lambda im: (255 * (im / 255.) ** .7).astype('u1')
    b2_ = lift(b); b2_[(b == [255, 0, 255]).all(-1)] = (255, 0, 255); return lift(a), b2_


if __name__ == '__main__':
    arg = sys.argv[1:]; pictures = arg[arg.index('--pictures') + 1] if '--pictures' in arg else None
    want = [a for a in arg if not a.startswith('--') and a != pictures]; keys = want or sorted(k for k in os.listdir(MODELS) if os.path.exists(MODELS + k + '/' + k + '.obj'))
    bad = 0; cells = []
    for key in keys:
        res, worst, own = check(key)
        if not res: print(f'{key:<20} no wheels of its own'); continue
        t, q = max(r[2] for r in res), max(r[3] for r in res); fail = t > LIMIT or (q > LIMIT and key not in PAINTED_RIMS); bad += fail
        at = max(res, key=lambda r: max(r[2], r[3]) if r[2] <= LIMIT else 1 + r[2])
        print(f'{key:<20} tyre {100 * t:5.1f} %   rim {100 * q:5.1f} %   {"own wheel sheet" if own else "on the body sheet"}' + (f'   FAIL ({at[1]}, {"front" if at[0] == "f" else "rear"})' if fail else f'   rims painted on purpose: {PAINTED_RIMS[key]}' if q > LIMIT else ''))
        cells.append((f'{key}  tyre {100 * t:.1f}  rim {100 * q:.1f} %', fail, worst))
    if pictures:
        os.makedirs(pictures, exist_ok=True); cells.sort(key=lambda c: -c[2][0]); n = 4 if len(cells) > 3 else len(cells); S = Image.new('RGB', (n * 400, (len(cells) + n - 1) // n * 216), (24, 24, 26)); d = ImageDraw.Draw(S)
        for i, (txt, fail, w) in enumerate(cells):
            a, b = draw(w); x, y = i % n * 400, i // n * 216; S.paste(Image.fromarray(a), (x + 4, y + 20)); S.paste(Image.fromarray(b), (x + 200, y + 20)); d.text((x + 6, y + 4), txt, fill=(255, 120, 120) if fail else (220, 220, 220))
        S.save(os.path.join(pictures, 'wheel_paint.png')); print(os.path.join(pictures, 'wheel_paint.png'))
    print(f'{len(keys)} bodies, {bad} with body paint on the wheels'); sys.exit(1 if bad else 0)

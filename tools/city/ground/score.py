# The ground scorecard: game OLD / NEW class rasters (CityAudit.RunGround) against NC OneMap aerials.
# score.py <run dir> [--fit]   -> <run>/scorecard.tsv, scorecard.txt, sheets in <run>/sheets
import os, sys, math, struct
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from geo import game_to_utm, game_to_ll

HERE = os.path.dirname(os.path.abspath(__file__))
AER = os.path.join(HERE, 'aerials')
run = sys.argv[1] if len(sys.argv) > 1 else ''
FIT = '--fit' in sys.argv
COL = {0: (96, 140, 64), 1: (196, 196, 190), 2: (72, 72, 78), 3: (150, 95, 65), 4: (35, 35, 38)}


def load_bin(p):
    d = open(p, 'rb').read()
    magic, W, H, x0, z0 = struct.unpack('<iiiff', d[:20])
    n = W * H; o = 20
    L = [np.frombuffer(d[o + k * n:o + (k + 1) * n], dtype=np.uint8).reshape(H, W) for k in range(4)]
    return W, H, x0, z0, L


def aerial_on_grid(jpg, W, H, x0, z0, step=1.0):
    E0, N0, E1, N1, IW, IH = [float(v) for v in open(jpg + '.box').read().split()]
    im = np.asarray(Image.open(jpg).convert('RGB')).astype(np.float32)
    IH2, IW2 = im.shape[:2]
    # the game grid's corners in UTM -> an affine (the frame turns ~0.1 deg)
    c00 = game_to_utm(x0, z0); c10 = game_to_utm(x0 + W * step, z0); c01 = game_to_utm(x0, z0 + H * step)
    gx, gz = np.meshgrid((np.arange(W) + 0.5) / W, (np.arange(H) + 0.5) / H)
    E = c00[0] + gx * (c10[0] - c00[0]) + gz * (c01[0] - c00[0])
    N = c00[1] + gx * (c10[1] - c00[1]) + gz * (c01[1] - c00[1])
    px = np.clip(((E - E0) / (E1 - E0) * IW2).astype(int), 0, IW2 - 1)
    py = np.clip(((N1 - N) / (N1 - N0) * IH2).astype(int), 0, IH2 - 1)
    # local texture: the luminance's standard deviation over 5x5 image pixels (2.5 m at 0.5 m a pixel)
    L = im.mean(axis=2)
    k = 2
    pad = np.pad(L, k, mode='edge')
    s1 = np.zeros_like(L); s2 = np.zeros_like(L)
    for dz in range(-k, k + 1):
        for dx in range(-k, k + 1):
            sh = pad[k + dz:k + dz + L.shape[0], k + dx:k + dx + L.shape[1]]
            s1 += sh; s2 += sh * sh
    n = (2 * k + 1) ** 2
    sd = np.sqrt(np.maximum(s2 / n - (s1 / n) ** 2, 0))
    out = np.concatenate([im[py, px], sd[py, px][..., None]], axis=-1)
    return out   # row z (south first); channels R, G, B, texture


WFILE = os.path.join(HERE, 'aerial_weights.npy')


def feats(x):
    R, G, B, T = x[..., 0], x[..., 1], x[..., 2], x[..., 3]
    L = (R + G + B) / 3; C = np.max(x[..., :3], axis=-1) - np.min(x[..., :3], axis=-1)
    return np.stack([np.ones_like(L), L / 100, C / 20, (2 * G - R - B) / 20, (R - B) / 20, T / 10, (T / 10) ** 2, (C / 20) ** 2, L * L / 1e4], axis=-1)


def classify(rgb):
    if os.path.exists(WFILE):
        w = np.load(WFILE)
        p = 1 / (1 + np.exp(-(feats(rgb) @ w)))
        lum = rgb[..., :3].mean(axis=-1)
        dark = lum < 40
        return (p < 0.5), dark   # 'veg' = unpaved
    R, G, B = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    lum = (R + G + B) / 3
    exg = 2 * G - R - B
    veg = (exg > 14) | ((G > R + 4) & (G > B + 2) & (lum < 110))
    dark = (lum < 48) & ~veg
    return veg, dark


def dilate(m, r):
    out = m.copy()
    for dz in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dz * dz > r * r: continue
            out |= np.roll(np.roll(m, dz, 0), dx, 1)
    return out


def chamfer(mask, cap=40):
    INF = 10 ** 6
    d = np.where(mask, 0, INF).astype(np.int32)
    H, W = d.shape
    for z in range(H):
        for x in range(W):
            if d[z, x] == 0: continue
            v = d[z, x]
            if x > 0: v = min(v, d[z, x - 1] + 10)
            if z > 0:
                v = min(v, d[z - 1, x] + 10)
                if x > 0: v = min(v, d[z - 1, x - 1] + 14)
                if x < W - 1: v = min(v, d[z - 1, x + 1] + 14)
            d[z, x] = v
    for z in range(H - 1, -1, -1):
        for x in range(W - 1, -1, -1):
            v = d[z, x]
            if x < W - 1: v = min(v, d[z, x + 1] + 10)
            if z < H - 1:
                v = min(v, d[z + 1, x] + 10)
                if x < W - 1: v = min(v, d[z + 1, x + 1] + 14)
                if x > 0: v = min(v, d[z + 1, x - 1] + 14)
            d[z, x] = v
    return np.minimum(d / 10.0, cap)


RATES = os.path.join(HERE, 'aerial_rates.txt')


def corr(obs):
    # Rogan-Gladen: the share the classifier's held-out hit / false-alarm rates imply
    if not os.path.exists(RATES): return obs
    tp, fp = [float(v) for v in open(RATES).read().split()]
    return float(min(1.0, max(0.0, (obs - fp) / (tp - fp))))


def colour(cls):
    img = np.zeros(cls.shape + (3,), np.uint8)
    for k, c in COL.items(): img[cls == k] = c
    return img


def main():
    global run, FIT
    places = [l.split('\t') for l in open(os.path.join(run, 'places.tsv')).read().splitlines()[1:]]
    rows = []; fitdata = []
    os.makedirs(os.path.join(run, 'sheets'), exist_ok=True)
    for pid, kind, cx, cz, x0, z0, size in places:
        jpg = os.path.join(AER, pid + '.jpg')
        if not os.path.exists(jpg + '.box'): continue
        W, H, gx0, gz0, (old, new, bk, fr) = load_bin(os.path.join(run, 'places', pid + '.bin'))
        rgb = aerial_on_grid(jpg, W, H, gx0, gz0)
        veg, dark = classify(rgb)
        road = dilate(old == 4, 2); bld = dilate(bk != 0, 1)
        openm = ~road & ~bld & ~dark
        n = openm.sum()
        if n < 200: continue
        a = corr(1 - veg[openm].mean())
        o = np.isin(old, (1, 2))[openm].mean(); nn = np.isin(new, (1, 2))[openm].mean()
        rows.append((pid, kind, n, o, nn, a))
        if FIT:
            dist = {g: chamfer(bk == g) for g in range(1, 8) if (bk == g).any()}
            fitdata.append((kind, openm, old == 2, dist, fr, veg))
        # the sheet: OLD | NEW | AERIAL, 3 px a metre, north up
        s = 3
        ims = [colour(old), colour(new), rgb[..., :3].clip(0, 255).astype(np.uint8)]
        sheet = Image.new('RGB', (3 * W * s + 40, H * s + 30), (255, 255, 255))
        for k, arr in enumerate(ims):
            im = Image.fromarray(arr[::-1]).resize((W * s, H * s), Image.NEAREST)
            sheet.paste(im, (k * (W * s + 20), 30))
        lat, lon = game_to_ll(float(cx), float(cz))
        ImageDraw.Draw(sheet).text((4, 4), f"{pid}  ({float(cx):.0f}, {float(cz):.0f})  {lat:.5f},{lon:.5f}   OLD {o*100:.0f}% | NEW {nn*100:.0f}% | AERIAL {a*100:.0f}% paved of open ground   [OLD | NEW | AERIAL, {W} m]", fill=(0, 0, 0))
        sheet.save(os.path.join(run, 'sheets', pid + '.png'))

    with open(os.path.join(run, 'scorecard.tsv'), 'w') as f:
        f.write('id\tkind\topen_m2\told\tnew\taerial\n')
        for r in rows: f.write(f"{r[0]}\t{r[1]}\t{r[2]}\t{r[3]:.3f}\t{r[4]:.3f}\t{r[5]:.3f}\n")
    kinds = []
    for r in rows:
        if r[1] not in kinds: kinds.append(r[1])
    lines = ['kind\tn\told\tnew\taerial\terr_old\terr_new']
    for k in kinds:
        R = [r for r in rows if r[1] == k]
        mo = np.mean([r[3] for r in R]); mn = np.mean([r[4] for r in R]); ma = np.mean([r[5] for r in R])
        eo = np.mean([abs(r[3] - r[5]) for r in R]); en = np.mean([abs(r[4] - r[5]) for r in R])
        lines.append(f"{k}\t{len(R)}\t{mo*100:.0f}%\t{mn*100:.0f}%\t{ma*100:.0f}%\t{eo*100:.0f}\t{en*100:.0f}")
    eo = np.mean([abs(r[3] - r[5]) for r in rows]); en = np.mean([abs(r[4] - r[5]) for r in rows])
    lines.append(f"ALL\t{len(rows)}\t\t\t\t{eo*100:.1f}\t{en*100:.1f}")
    open(os.path.join(run, 'scorecard.txt'), 'w').write('\n'.join(lines) + '\n')
    print('\n'.join(lines))

    if FIT:
        # coordinate descent over the apron widths by building group and the frontage
        groups = {1: 4, 2: 6, 3: 3, 4: 3, 5: 2, 6: 3, 7: 5}; F = (7, 7)
        cand = [0, 1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 25]

        def err(groups, F, by_kind=False):
            e = {};
            for kind, openm, lot, dist, fr, veg in fitdata:
                m = lot | (fr <= (F[1] if kind == 'uptown_block' else F[0]))
                for g, d in dist.items(): m = m | (d <= groups[g])
                v = abs(m[openm].mean() - corr(1 - veg[openm].mean()))
                e.setdefault(kind, []).append(v)
            if by_kind: return {k: np.mean(v) for k, v in e.items()}
            return np.mean([np.mean(v) for v in e.values()])   # each kind weighs the same
        for it in range(3):
            for g in groups:
                best = min(cand, key=lambda w: err({**groups, g: w}, F))
                groups[g] = best
            F = (min([0, 2, 4, 7, 10, 14], key=lambda f: err(groups, (f, F[1]))), F[1]); F = (F[0], min([0, 2, 4, 7, 10, 14, 20, 30], key=lambda f: err(groups, (F[0], f))))
        print('FIT groups (1 shop,2 works,3 school,4 worship,5 apartments,6 other,7 uptown):', groups, 'frontage (city, uptown)', F, 'err', round(err(groups, F) * 100, 1))
        print('fit err by kind', {k: round(v * 100, 1) for k, v in err(groups, F, True).items()})
        print('start err by kind', {k: round(v * 100, 1) for k, v in err({1: 4, 2: 6, 3: 3, 4: 3, 5: 2, 6: 3, 7: 5}, (7, 7), True).items()})


if __name__ == '__main__':
    main()

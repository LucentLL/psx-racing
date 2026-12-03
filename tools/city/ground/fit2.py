# Round 2's rule choice per parcel kind (commercial / retail / industrial): which yard rule has the least error
# against the aerials - parcel + canopy, parcel only, box (25 m round non-house buildings), none - and the
# Uptown core apron. Uses the r5 rasters (parcel kind + canopy layers). fit2.py <run>
import os, sys, struct
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from score import aerial_on_grid, classify, dilate, chamfer, corr

H = os.path.dirname(os.path.abspath(__file__)); run = sys.argv[1]
UP = (-2310.77 + 1200, 4727.54 + 1200)   # placeholder, replaced below from disc.bin
d = open(os.path.join(run, 'disc.bin'), 'rb').read(20); _, W, Hh, dx0, dz0 = struct.unpack('<iiiff', d)
UP = (dx0 + W / 2, dz0 + Hh / 2)


def load6(p):
    d = open(p, 'rb').read()
    _, W, H, x0, z0 = struct.unpack('<iiiff', d[:20]); n = W * H
    L = [np.frombuffer(d[20 + k * n:20 + (k + 1) * n], dtype=np.uint8).reshape(H, W) for k in range(6)]
    return W, H, x0, z0, L


data = []
for line in open(os.path.join(run, 'places.tsv')).read().splitlines()[1:]:
    pid, kind, cx, cz, x0, z0, size = line.split('\t')
    W, Hh, gx0, gz0, (old, new, bk, fr, pk, cn) = load6(os.path.join(run, 'places', pid + '.bin'))
    rgb = aerial_on_grid(os.path.join(H, 'aerials', pid + '.jpg'), W, Hh, gx0, gz0)
    veg, dark = classify(rgb)
    openm = ~dilate(old == 4, 2) & ~dilate(bk != 0, 1) & ~dark
    if openm.sum() < 200: continue
    a = corr(1 - veg[openm].mean())
    xs = gx0 + np.arange(W) + 0.5; zs = gz0 + np.arange(Hh) + 0.5
    du = np.hypot(xs[None, :] - UP[0], zs[:, None] - UP[1])
    dist = {g: chamfer(bk == g, 30) for g in range(1, 8) if (bk == g).any()}
    nonhouse = chamfer((bk >= 1) & (bk <= 7), 30)
    data.append(dict(pid=pid, kind=kind, openm=openm, a=a, lot=old == 2, new=new, dist=dist, nh=nonhouse, fr=fr, pk=pk, cn=cn, du=du, veg=veg))
print('places', len(data))
AP = {1: 4, 2: 3, 3: 6, 4: 2, 5: 4, 6: 3, 7: 3}


def model(D, rules, thr, need, core_apron, core_m=600, fr_up=7):
    m = D['lot'] | ((D['fr'] <= fr_up) & (D['du'] < 1100))
    for g, dd in D['dist'].items():
        w = AP[g]
        if g == 7: w = np.where(D['du'] < core_m, core_apron, AP[7])
        m = m | (dd <= w)
    kindp = D['pk'] & 3; hasb = (D['pk'] & 4) != 0
    for K in (1, 2, 3):
        r = rules[K]
        sel = (kindp == K) & (hasb | (not need)) & (D['du'] >= 1100)
        if r == 'parcel+canopy': m = m | (sel & (D['cn'] < thr * 100))
        elif r == 'parcel': m = m | sel
    if any(r == 'box' for r in rules.values()):
        m = m | ((D['nh'] <= 25) & (D['du'] >= 1100) & np.isin(kindp, [K for K, r in rules.items() if r == 'box']))
    return m


def err(rules, thr=0.3, need=True, core=3, by=False):
    e = {}
    for D in data:
        m = model(D, rules, thr, need, core)
        e.setdefault(D['kind'], []).append(abs(m[D['openm']].mean() - D['a']))
    if by: return {k: round(np.mean(v) * 100, 1) for k, v in e.items()}
    return np.mean([np.mean(v) for v in e.values()])


opts = ['none', 'parcel+canopy', 'parcel', 'box']
rules = {1: 'parcel+canopy', 2: 'parcel+canopy', 3: 'parcel+canopy'}
print('start', round(err(rules) * 100, 2))
for it in range(2):
    for K in (1, 2, 3):
        res = {o: err({**rules, K: o}) for o in opts}
        print('parcel kind', K, {o: round(v * 100, 2) for o, v in res.items()})
        rules[K] = min(res, key=res.get)
thr = min([0.1, 0.2, 0.3, 0.4, 0.5, 0.6], key=lambda t: err(rules, t)); print('canopy thr', thr, round(err(rules, thr) * 100, 2))
need = min([True, False], key=lambda n: err(rules, thr, n)); print('needs building', need, round(err(rules, thr, need) * 100, 2))
core = min([3, 5, 8, 10, 12, 15], key=lambda c: err(rules, thr, need, c)); print('uptown core apron', core, round(err(rules, thr, need, core) * 100, 2))
print('RULES', rules, 'thr', thr, 'need', need, 'core', core)
print('by kind', err(rules, thr, need, core, True))
# round 1's box everywhere, for the record
print('box everywhere', round(err({1: 'box', 2: 'box', 3: 'box'}, thr, need, core) * 100, 2), err({1: 'box', 2: 'box', 3: 'box'}, thr, need, core, True))

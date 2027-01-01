"""REAL PANEL GAPS THAT HOLD AT A DISTANCE (1 Jan 2027, second cut). A gap of 3 to 4 mm is thinner than a pixel from about 15 ft: each
pixel sees the dark joint or the skin by chance, and the line breaks into dashes that crawl. The gaps stay as they are; this makes a pixel
that falls into one look like the pixel beside it as soon as the gap is thinner than a pixel:

  gap     in the CLOSED bodies the walls and floors of every pit narrower than PIT mm between painted panels, and every dark strip narrower
          than STRIP mm that lies between two of them (a joint built flush, a lid's black edge), wear a GAP POINT of the sheet:
          the paint's own colour, darker by POINT: a little where no line can be painted beside the gap (lids: it all but disappears), more
          with a line on one side, most with lines on both (then it is their core). One colour at every distance, so nothing flickers. And it takes the normals of the skin at its edge: no wall catches
          the sun by itself; the thin bevels beside it get them too. Wider recesses (a door's lower corner, a lamp's opening) are shapes and keep their paint.
  lines   on the skin along both edges of a gap a soft shade (AMP at the edge, gone FADE mm further) in the colour, the occlusion and the
          roughness. Only on faces one can see, and not where a texel is stretched over more than TEXEL mm (a bumper's side: it would smear), not on shared swatches.
The open bodies and the panels themselves keep their painted edges (a door that stands open shows them).

!! BAKE TRAP. CarLampFinder reads the head lamps off the sheet: pale, and more than 0.16 away from the paint. A dark line on light paint can
   pass for lamp glass (the first cut's did: the Type X's lamp grew from .17 to .44 m, its bonnet edge rose 5 cm; on a car with FIXED head
   lamps, the Civic, the lamps themselves would move). AMP is kept under that step and the tool stops if a texel of the small sheet passes
   it, but ALWAYS compare headLamp, headLampNormal, headLampSize and skinColors in Resources/CarModels/<key>.prefab before and after.

Run AFTER export_models.mjs, paintmask.py, stage_carhd.py (each of them writes its files anew, without this) and floorcut.py, before the bake:
  py -3 tools/carmodels/gaplines.py <shell> <stage dir> [<project root, where the shell lies in another worktree>]
It works on untouched files only: a second run on its own output stops. CrashHard.bytes: crashhard.py afterwards.
A NEW CAR: a row in CARS. panels = its painted panels; beside = other parts a gap may lie against (a lamp); inside = parts one sees through a gap that has no floor; skin = where on the sheet lines
may be drawn (x0, y0, x1, y1 of the 2048 sheet); any constant below can be given per car in small letters (pit=14).
"""
import sys, os, json
import numpy as np
from concurrent.futures import ProcessPoolExecutor
from PIL import Image, PngImagePlugin
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE)); W, H = 2048, 1024
CARS = {'fastback_96': dict(src='fastback_96_1231', inside=('Body', 'LampReturn_L', 'LampReturn_R'), amp=.32, sheet='fastback_96_white_512x256', skin=(0, 0, 1024, 512), panels=('Body', 'Bumper_F', 'Bumper_R',
            'BumperShoulders', 'Door_L', 'Door_R', 'Fender_L', 'Fender_R', 'Hatch', 'Hood', 'Popup_L', 'Popup_R', 'Rocker_L', 'Rocker_R')),
        'civic_eg': dict(src='hatch_93_v59', inside=('Body', 'Floor_Painted'), sheet='hatch_93_red_512x256', skin=(0, 0, 1024, 1024), beside=('Headlight_Lenses', 'Taillight_Lenses', 'Tailgate_Lenses'), panels=('Body',
            'Door_L', 'Door_R', 'Hatch', 'Hood', 'Tailgate', 'Bumper_F', 'Bumper_R', 'Fender_L', 'Fender_R'))}
DEF = dict(near=9., fade=10., amp=.37, pit=12., deep=1.2, texel=8.5, strip=12., bevel=10., point=(.15, .3, .45))      # mm: two edges this close are one gap; the line's reach, its strength; a pit this narrow and at least this deep is a gap; the most a texel may cover across the line (along it: twice that); how wide a dark strip or a bevel may be
S = 32      # a gap point's side, texels


def read(path):
    v, vt, vn, f, lines = [], [], [], [], open(path, encoding='utf-8').read().split('\n')
    for i, l in enumerate(lines):
        s = l.split()
        if not s: continue
        if s[0] == 'v': v.append([float(x) for x in s[1:4]])
        elif s[0] == 'vt': vt.append([float(x) for x in s[1:3]])
        elif s[0] == 'vn': vn.append([float(x) for x in s[1:4]])
        elif s[0] == 'f': f.append((i, [[int(y) for y in x.split('/')] for x in s[1:4]]))
    return lines, np.array(v), np.array(vt), np.array(vn), [x[0] for x in f], np.array([x[1] for x in f]) - 1


def owners(root, key, pose, P):
    """the named part each face belongs to: by the count in the parts file where it fits, by its place in the converted model where the export split faces"""
    psx = os.path.join(root, 'Assets/PSXRacing/Art/Car/Models', key, key + '_parts.json'); js = json.load(open(psx)); cnt = {x['name']: x['tris'] for x in js['objects'] if x['set'] == 'closed'}
    if not pose and sum(cnt.values()) == len(P): return np.concatenate([[a] * b for a, b in cnt.items()])
    src = CARS[key]['src']; v, f, name, o = [], [], [], None
    for l in open(os.path.join(root, 'tools/carmodels/converted', src, src + ('_up' if pose else '') + '.obj'), encoding='utf-8'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('o '): o = l[2:].strip()
        elif l.startswith('f ') and o in cnt: f.append([int(x.split('/')[0]) - 1 for x in l.split()[1:4]]); name.append(o)
    d, i = cKDTree((np.array(v)[np.array(f)] * js['scale']).mean(1)).query(P.mean(1)); print('  %s%s: %d faces by their place, %.1f %% of them to the millimetre' % (key, pose, len(P), 100 * (d < .001).mean())); return np.array(name)[i]


def look(a):
    """from one side, parallel, 1.5 mm a pixel: per face how many pixels one sees and how many of them lie in a narrow pit, and on what kind of rim"""
    P, d, painted, width, deep = a; PX = .0015; d = np.array(d, float); d /= np.linalg.norm(d); r = np.cross([0, 1, 0] if abs(d[1]) < .9 else [1, 0, 0], d); r /= np.linalg.norm(r); u = np.cross(d, r)
    q = P.reshape(-1, 3); x, y = q @ r, q @ u; x0, y0 = x.min() - .02, y.min() - .02; w, h = int((x.max() - x0) / PX) + 14, int((y.max() - y0) / PX) + 14
    X = ((x - x0) / PX).reshape(-1, 3); Y = ((y - y0) / PX).reshape(-1, 3); Z = (q @ d).reshape(-1, 3); zb = np.full((h, w), -9., np.float32); ids = np.full((h, w), -1, np.int32)
    det = (X[:, 1] - X[:, 0]) * (Y[:, 2] - Y[:, 0]) - (Y[:, 1] - Y[:, 0]) * (X[:, 2] - X[:, 0]); lo = np.ceil(np.stack([X.min(1), Y.min(1)], 1) - .5).astype(int); hi = np.floor(np.stack([X.max(1), Y.max(1)], 1) - .5).astype(int) + 1
    for i in np.where((np.abs(det) > 1e-6) & (hi > lo).all(1))[0]:
        gx = np.arange(lo[i, 0], hi[i, 0]) + .5 - X[i, 0]; gy = (np.arange(lo[i, 1], hi[i, 1]) + .5 - Y[i, 0])[:, None]
        b = (gx * (Y[i, 2] - Y[i, 0]) - gy * (X[i, 2] - X[i, 0])) / det[i]; c = (gy * (X[i, 1] - X[i, 0]) - gx * (Y[i, 1] - Y[i, 0])) / det[i]; m = (b >= 0) & (c >= 0) & (b + c <= 1)
        box = (slice(lo[i, 1], hi[i, 1]), slice(lo[i, 0], hi[i, 0])); z = Z[i, 0] + b * (Z[i, 1] - Z[i, 0]) + c * (Z[i, 2] - Z[i, 0]); m &= z > zb[box]; zb[box][m] = z[m]; ids[box][m] = i
    n = int(round(width / 1000 / PX)) | 1; full = ndi.grey_closing(zb, size=(n, n)); pit = (full - zb > deep / 1000) & (ids >= 0)      # higher = nearer: what a closing fills is a narrow pit
    near = ndi.distance_transform_edt(pit, return_distances=False, return_indices=True); rim = ids[near[0], near[1]]; good = pit & (rim >= 0); good[good] = painted[rim[good]]; k = len(P)
    return np.bincount(ids[ids >= 0], minlength=k), np.bincount(ids[pit], minlength=k), np.bincount(ids[good], minlength=k)


def pits(P, painted, c):
    """the faces one only ever sees inside a narrow pit with a painted rim"""
    D = []
    for el in (0, 20, 45, 70): D += [(np.cos(np.radians(el)) * np.sin(a), np.sin(np.radians(el)), np.cos(np.radians(el)) * np.cos(a)) for a in np.radians(np.arange(0, 360, {0: 22.5, 20: 30, 45: 45, 70: 90}[el]) + 3)]
    D += [(.02, 1, .02), (np.sin(1.2), -.25, np.cos(1.2)), (np.sin(-1.2), -.25, np.cos(1.2)), (np.sin(1.9), -.25, np.cos(1.9)), (-np.sin(1.9), -.25, np.cos(1.9))]
    with ProcessPoolExecutor(8) as ex: R = list(ex.map(look, [(P, d, painted, c['pit'], c['deep']) for d in D]))
    a, p, g = (sum(x[i] for x in R) for i in range(3)); return (p > .7 * a) & (g > .5 * p) & (p > 3), a, p, g > .5 * p


def edges_of(P, faces):
    """the edges of some faces by place: {edge: [(face, corner)]}"""
    key = np.round(P.reshape(-1, 3) * 20000).astype(np.int64); _, w = np.unique(key, axis=0, return_inverse=True); w = w.reshape(-1, 3); out = {}
    for f in faces:
        for e in range(3):
            a, b = w[f, e], w[f, (e + 1) % 3]
            if a != b: out.setdefault((min(a, b), max(a, b)), []).append((f, e))
    return out


def along(P, f, e, step=.004):
    a, b = P[f, e], P[f, (e + 1) % 3]; n = max(2, int(np.linalg.norm(b - a) / step) + 1); return a + (b - a) * np.linspace(0, 1, n)[:, None]


def sort_out(P, T, N, own, paint, trim, before, c):
    """what every face is: gap (a narrow pit, or a narrow dark strip between two panels), bevel (thin paint beside a gap), broad (the skin). And the normals of the nearest broad skin for the first two."""
    masktrim = lambda t: trim[t[:, 1], t[:, 0]]; tx = np.clip(T.mean(1).astype(int), 0, [W - 1, H - 1]); pan = np.isin(own, c['panels']); painted = paint[tx[:, 1], tx[:, 0]] & pan; cr = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); area2 = np.linalg.norm(cr, axis=1); n = cr / np.maximum(area2, 1e-12)[:, None]
    wide = 1000 * area2 / np.maximum(np.max([np.linalg.norm(P[:, i] - P[:, (i + 1) % 3], axis=1) for i in range(3)], 0), 1e-9); lum = before[tx[:, 1], tx[:, 0]] @ [.3, .59, .11]; gap, seen, inpit, rim = pits(P, painted, c)
    big = painted & (wide > 15) & (seen > 0); col = np.median(before[tx[big, 1], tx[big, 0]], 0); dark = lum < .65 * (col @ [.3, .59, .11]); gap &= ~(big & (seen > 1.5 * inpit)); broad = painted & ~dark & (wide > c['bevel']) & (seen > 0) & ~gap
    bf = np.where(broad)[0]; q, qn, qo = [], [], []
    for f in bf:
        for e in range(3): a = along(P, f, e, .008); t = np.linspace(0, 1, len(a))[:, None]; q.append(a); qn.append(N[f, e] * (1 - t) + N[f, (e + 1) % 3] * t); qo += [own[f]] * len(a)
    q, qn, qo = np.concatenate(q), np.concatenate(qn), np.array(qo); qn /= np.maximum(np.linalg.norm(qn, axis=1), 1e-9)[:, None]; tree = cKDTree(q); mid = P.mean(1)
    lens = np.where(np.isin(own, c.get('beside', ())) & (seen > 0))[0]; lq = [along(P, f, e, .008) for f in lens for e in range(3)]; aq = np.concatenate([q] + lq); ao = np.concatenate([qo] + [['lens'] * len(a) for a in lq]); sides = {o: cKDTree(aq[ao == o]) for o in np.unique(ao)}
    D = np.sort(np.stack([t.query(mid)[0] for t in sides.values()]), 0); two = (D[0] < .06) & (D[1] < D[0] + .014)      # between two panels: the second one's skin is hardly further than the first's (a groove in one panel is no gap)
    inlamp = np.zeros(len(P), bool)
    if lq: inlamp = (cKDTree(np.concatenate(lq)).query(mid)[0] < .05) & ~painted & (masktrim(tx) < 128)      # what lies behind a lamp's clear cover is lamp
    gap &= two & ~inlamp & (painted | dark)
    behind = rim & (inpit > .75 * seen) & (seen > 15) & (D[0] >= .06) & ~inlamp & np.isin(own, c['inside'])      # what one sees only THROUGH a gap that has no floor (a sill's inside, a lamp's well)
    cand = np.where(dark & (wide < c['strip']) & (seen > 0) & ~gap & ~inlamp & ~np.isin(own, c.get('beside', ())))[0]; gap[cand] = (D[0][cand] < .014) & (D[1][cand] < .02); gap |= behind
    pair = np.array([(x[0], y[0]) for fs in edges_of(P, np.where(painted & ~dark)[0]).values() for x in fs for y in fs if x[0] != y[0] and n[x[0]] @ n[y[0]] > .95])      # two triangles of one plane are one thing: skin if the other is broad, else gap
    for _ in range(4):
        x, y = pair[gap[pair[:, 0]] & ~gap[pair[:, 1]]].T; wd = wide[y] > c['strip']; gap[y[~wd & two[y]]] = True; gap[x[wd]] = False
    broad = painted & ~dark & (wide > c['bevel']) & (seen > 0) & ~gap
    gp = np.concatenate([P[gap].reshape(-1, 3), mid[gap]]); near = cKDTree(gp).query(mid)[0]; near = np.minimum(near, cKDTree(gp).query(P.reshape(-1, 3))[0].reshape(-1, 3).min(1)); bevel = painted & (wide <= c['bevel']) & (seen > 0) & ~gap & (near < .004)
    by = {o: (cKDTree(q[qo == o]), qn[qo == o]) for o in np.unique(qo)}; turn = {}
    for f in np.where(gap | bevel)[0]:
        o = own[f] if bevel[f] and own[f] in by else qo[tree.query(mid[f])[1]]; t, nn = by[o]; turn[f] = nn[t.query(P[f])[1]]
    return gap, bevel, broad, seen, n, col, turn, D[0]


def joints(P, own, n, gap, seen, painted, c):
    """(face, corner e, from, to) of every visible painted edge at a gap: it borders on gap faces, or another panel's edge stands within NEAR mm of it"""
    E = edges_of(P, np.where(np.isin(own, c['panels'] + tuple(c.get('beside', ()))) | gap)[0]); out, q, who, sharp = [], [], [], []
    for k, fs in E.items():
        skin = [x for x in fs if not gap[x[0]] and painted[x[0]] and seen[x[0]] > 0]
        if skin and any(gap[x[0]] and (not painted[x[0]] or n[x[0]] @ n[skin[0][0]] < .9) for x in fs): out += [(f, e, 0., 1.) for f, e in skin]
        elif len(fs) == 1 or min(n[x[0]] @ n[y[0]] for x in fs for y in fs) < .77: a = along(P, *fs[0]); sharp.append((skin, own[fs[0][0]], a, fs[0])); q.append(a); who += [own[fs[0][0]]] * len(a)
    gt = cKDTree(np.concatenate([along(P, f, e) for f in np.where(gap)[0] for e in range(3)])); q, who = np.concatenate(q), np.array(who); tree = {o: (cKDTree(q[who != o]), q[who != o]) for o in np.unique(who)}
    for skin, o, a, first in sharp:
        if not skin: continue
        d, i = tree[o][0].query(a); hit = (d < c['near'] / 1000) & (d > 4e-4) & (gt.query(a)[0] < .005)      # (two sheets lying on each other are no gap: the gap's own faces must be there)
        if not hit.any(): continue
        g = tree[o][1][i[hit]] - a[hit]; g = (g / np.linalg.norm(g, axis=1)[:, None]).mean(0); t = np.linspace(0, 1, len(a))[hit]; t0, t1 = t.min(), t.max()
        for f, e in skin:
            if abs(n[f] @ g) < .6: out.append((f, e, t0, t1) if np.linalg.norm(P[first[0], first[1]] - P[f, e]) < 1e-4 else (f, e, 1 - t1, 1 - t0))
    at = np.array([P[f, e] + (P[f, (e + 1) % 3] - P[f, e]) * t for f, e, t0, t1 in out for t in (t0, t1)]); near = cKDTree(at); free = np.array([len(x) for x in near.query_ball_point(at, .002)]).reshape(-1, 2); L = np.linalg.norm(at[::2] - at[1::2], axis=1)
    return [x for x, k, l in zip(out, free, L) if not (k.min() == 1 and k.max() >= 3 and l < .03)]      # a short stub off a longer line (a crease that ends in the gap) is no joint


def main(key, stage, root):
    c = dict(DEF, **CARS[key]); PSX = os.path.join(root, 'Assets/PSXRacing'); base = os.path.join(PSX, 'Art/Car/Models', key, key)
    st = os.path.join(stage, key + '__' + c['sheet'] + '_hd'); note = os.path.join(PSX, 'Art/Car/Models', key, 'textures', c['sheet'] + '.png'); img = Image.open(st + '.png')
    if 'gaplines' in img.info: raise SystemExit('these sheets have the lines already: run stage_carhd.py first')
    col, orm = np.asarray(img).copy(), np.asarray(Image.open(st + '_orm.png')).copy(); small = np.asarray(Image.open(note)).copy(); before = col[..., :3].astype(float)
    mp = [os.path.join(PSX, 'Resources/CarMatMask', key + x) for x in ('_paintmask.png', '_matmask.png')] + [os.path.join(stage, key + '_matmask_hd.png')]; masks = [np.asarray(Image.open(p).convert('RGBA')).copy() for p in mp]; paint = masks[0][..., 3] > 200; trim = masks[0][..., 2].copy()
    def fill(t):      # the texels of one face
        x0, y0 = np.maximum(np.floor(t.min(0)).astype(int) - 1, 0); x1, y1 = np.minimum(np.ceil(t.max(0)).astype(int) + 1, [W, H])
        if x1 <= x0 or y1 <= y0: return None
        yy, xx = np.mgrid[y0:y1, x0:x1]; s = np.stack([(t[(i + 1) % 3, 0] - t[i, 0]) * (yy + .5 - t[i, 1]) - (t[(i + 1) % 3, 1] - t[i, 1]) * (xx + .5 - t[i, 0]) for i in range(3)]); return slice(y0, y1), slice(x0, x1), (s >= -.7).all(0) | (s <= .7).all(0), s
    used = np.zeros((H, W), bool)      # what of the sheet any body uses
    for f in sorted(os.listdir(os.path.dirname(base))):
        if not f.endswith('.obj'): continue
        _, _, t2, _, _, F2 = read(os.path.join(os.path.dirname(base), f)); t2 = t2[F2[:, :, 1]] * [W, H]; t2[:, :, 1] = H - t2[:, :, 1]
        for t in t2:
            r = fill(t)
            if r: used[r[0], r[1]] |= r[2]
    def body(pose):      # the closed body, and behind its faces the clear covers (own obj): a fender's gap may lie against one
        lines, v, vt, vn, at, F = read(base + pose + '.obj'); P, T, N = v[F[:, :, 0]], vt[F[:, :, 1]] * [W, H], vn[F[:, :, 2]]; own = owners(root, key, pose, P); k = base + '_covers.obj'
        if os.path.exists(k): _, v2, t2, n2, _, F2 = read(k); P = np.concatenate([P, v2[F2[:, :, 0]]]); T = np.concatenate([T, t2[F2[:, :, 1]] * [W, H]]); N = np.concatenate([N, n2[F2[:, :, 2]]]); own = np.concatenate([own, [c['beside'][0]] * len(F2)])
        T[:, :, 1] = H - T[:, :, 1]; return lines, vt, vn, at, F, own, P, T, N
    lines, vt, vn, at, F, own, P, T, N = body(''); x0, y0, x1, y1 = c['skin']; gap, bevel, broad, seen, n, skin, turn, deep = sort_out(P, T, N, own, paint, trim, before, c); painted = broad | bevel
    # ---- the lines
    pos = np.full((2, H, W, 3), np.nan, np.float32)      # where on the car a texel is seen (two places at most; left and right count as one)
    for f in np.where(painted)[0]:
        r = fill(T[f]); d = (T[f, 1, 0] - T[f, 0, 0]) * (T[f, 2, 1] - T[f, 0, 1]) - (T[f, 1, 1] - T[f, 0, 1]) * (T[f, 2, 0] - T[f, 0, 0])
        if not r or abs(d) < 1e-3: continue
        b = np.clip(np.stack([r[3][1], r[3][2], r[3][0]], -1) / d, 0, 1); b /= np.maximum(b.sum(-1, keepdims=True), 1e-9); p = (b @ P[f]) * 1.; p[..., 0] = np.abs(p[..., 0]); A, B = pos[0, r[0], r[1]], pos[1, r[0], r[1]]; free = np.isnan(A[..., 0]); A[r[2] & free] = p[r[2] & free]
        m = r[2] & ~free & (np.linalg.norm(A - p, axis=-1) > .025); B[m] = p[m]
    ss = 4; line = np.zeros((H, W), np.float32); E1, E2 = P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]; U1, U2 = T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]; det = U1[:, 0] * U2[:, 1] - U1[:, 1] * U2[:, 0]; ok = np.abs(det) > 1e-3; k = np.where(ok, 1000 / np.where(ok, det, 1), 0)
    J = np.stack([(E1 * U2[:, 1:] - E2 * U1[:, 1:]) * k[:, None], (E2 * U1[:, :1] - E1 * U2[:, :1]) * k[:, None]], 2); mmt = np.where(ok, np.linalg.svd(J, compute_uv=False)[:, 0], 1e9); drawn, left, lined = {}, {}, []      # mm of skin a texel covers, its longest way
    for f, e, t0, t1 in joints(P, own, n, gap, seen, painted, c):
        m2 = T[f].mean(0); a3, b3 = P[f, e], P[f, (e + 1) % 3]; a, b, o = T[f, e], T[f, (e + 1) % 3], T[f, (e + 2) % 3]; L3, L2 = np.linalg.norm(b3 - a3), np.linalg.norm(b - a); miss = mmt[f] > 2 * c['texel'] or not (x0 <= m2[0] < x1 and y0 <= m2[1] < y1) or L2 < 1e-6 or L3 < 1e-6
        if not miss: u = (b - a) / L2; nn = np.array([-u[1], u[0]]); h2 = (o - a) @ nn; nn = nn * np.sign(h2); mm = 1000 * np.linalg.norm(np.cross(b3 - a3, P[f, (e + 2) % 3] - a3)) / L3 / max(abs(h2), 1e-6); miss = abs(h2) < 1e-6 or mm > c['texel']
        if miss: left[str(own[f])] = left.get(str(own[f]), 0) + (t1 - t0) * L3; continue
        p, q = a + (b - a) * t0, a + (b - a) * t1; r = c['fade'] / mm + 2.5; lo = np.maximum(np.floor(np.minimum(p, q) - r).astype(int), 0); hi = np.minimum(np.ceil(np.maximum(p, q) + r).astype(int), [W, H])
        if (hi <= lo).any(): continue
        X, Y = np.meshgrid((np.arange(lo[0] * ss, hi[0] * ss) + .5) / ss, (np.arange(lo[1] * ss, hi[1] * ss) + .5) / ss); al = (X - p[0]) * u[0] + (Y - p[1]) * u[1]; into = (X - p[0]) * nn[0] + (Y - p[1]) * nn[1]
        over = np.maximum(0, np.maximum(-al, al - np.linalg.norm(q - p))); d = np.where(into >= 0, np.hypot(into, over) * mm, np.where((into > -2.2) & (over < 1), 0, 99)); s = np.clip(1 - d / c['fade'], 0, 1).reshape(hi[1] - lo[1], ss, hi[0] - lo[0], ss).mean((1, 3))
        cx = (np.stack(np.meshgrid(np.arange(lo[0], hi[0]) + .5, np.arange(lo[1], hi[1]) + .5), -1) - a) @ nn; box = (slice(lo[1], hi[1]), slice(lo[0], hi[0])); keep = (cx > -.5) | ~used[box]; a4, b4 = a3 * [np.sign(a3[0]) or 1, 1, 1], b3 * [np.sign(a3[0]) or 1, 1, 1]
        for w in pos[:, box[0], box[1]]: t = np.clip(((w - a4) @ (b4 - a4)) / L3 ** 2, 0, 1); keep &= ~(np.linalg.norm(w - a4 - t[..., None] * (b4 - a4), axis=-1) > (c['fade'] + 14) / 1000)      # the same texel somewhere else on the car: no line there
        line[box] = np.maximum(line[box], np.where(keep, s, 0)); drawn[str(own[f])] = drawn.get(str(own[f]), 0) + (t1 - t0) * L3; lined.append((a3 + (b3 - a3) * np.linspace(t0, t1, max(2, int(L3 / .004) + 1))[:, None], str(own[f])))
    line[y1:] = 0; line[:, x1:] = 0; line = np.where(paint | ~used, line, 0); lab, num = ndi.label(line > .02, np.ones((3, 3))); short = [i + 1 for i, b in enumerate(ndi.find_objects(lab)) if np.hypot(b[0].stop - b[0].start, b[1].stop - b[1].start) < 16]; line[np.isin(lab, short)] = 0      # a speck where two parts only touch for a moment is no joint
    line *= c['amp']; after = before * ((1 - .8 * line) ** .625)[..., None]; col[..., :3] = np.round(after); orm[..., 0] = np.round(orm[..., 0] * (1 - .8 * line)); coat = np.median(orm[paint & used], 0); orm[..., 1] = np.round(np.maximum(orm[..., 1], 255 * line))
    print('%s: lines, m of gap edge: %s. Without (stretched, a shared swatch): %s' % (key, {a: round(float(b), 1) for a, b in drawn.items()}, {a: round(float(b), 1) for a, b in left.items() if b > .05}))
    b0, b1 = [z.reshape(H // 4, 4, W // 4, 4, 3).mean((1, 3)) for z in (before, after)]; ch = np.abs(b1 - b0).max(-1) > .3; s0 = small[..., :3].astype(float); small[..., :3][ch] = np.clip(np.round(s0[ch] * (b1[ch] + .5) / (b0[ch] + .5)), 0, 255)
    ps = np.median(s0[ch], 0); far = (np.abs(small[..., :3] - s0).max(-1)[ch] / 255).max(); print('  the small sheet darkens by %.3f at most (CarLampFinder calls 0.16 a lamp on light paint)' % far)
    if far > .155 and skin.mean() > 128: raise SystemExit('a line could pass for lamp glass: take a smaller amp')
    # ---- the gap points: no line beside it, on one side, on both
    free = ~used & (line < .004); ii = np.pad(np.cumsum(np.cumsum(free, 0), 1), ((1, 0), (1, 0))); full = (ii[S:, S:] - ii[:-S, S:] - ii[S:, :-S] + ii[:-S, :-S] == S * S)[::16, ::16]; spots = []
    for y, x in np.argwhere(full) * 16:
        if all(abs(y - b) >= S or abs(x - a) >= S for a, b in spots): spots.append((int(x), int(y)))
        if len(spots) == 3: break
    if len(spots) < 3: raise SystemExit('no free place on the sheet for three points of %d texels' % S)
    for i, (x, y) in enumerate(spots):
        k = 1 - .8 * c['point'][i]; col[y:y + S, x:x + S, :3] = np.round(skin * k ** .625); orm[y:y + S, x:x + S, :3] = np.round([coat[0] * k, max(coat[1], 255 * c['point'][i]), coat[2]]); small[y // 4:(y + S) // 4, x // 4:(x + S) // 4, :3] = np.round(ps)
        if col.shape[2] == 4: col[y:y + S, x:x + S, 3] = 255
        if small.shape[2] == 4: small[y // 4:(y + S) // 4, x // 4:(x + S) // 4, 3] = 255
        for m in masks: z = W // m.shape[1]; m[y // z:(y + S) // z, x // z:(x + S) // z] = (0, 0, 0, 255)
    # ---- the gap's faces and the bevels beside them, in the closed bodies
    near = cKDTree(np.concatenate([q for q, _ in lined])); tag = np.concatenate([[o] * len(q) for q, o in lined])
    for pose in ('', '_lampsup'):
        if pose:
            if not os.path.exists(base + pose + '.obj'): continue
            lines, vt, vn, at, F, own, P, T, N = body(pose); gap, bevel, _, _, _, _, turn, deep = sort_out(P, T, N, own, paint, trim, before, c)
        new_n, told, cls = [], {}, [0, 0, 0]
        for f, vs in turn.items():
            if f >= len(F): continue
            k = len(vn) + len(new_n) + 1; new_n += list(vs); s = [x.split('/') for x in lines[at[f]].split()[1:]]
            if gap[f]: sides = min(len(set(tag[near.query_ball_point(P[f].mean(0), .02 if deep[f] < .1 else .35)])), 2); cls[sides] += 1; told[str(own[f])] = told.get(str(own[f]), 0) + 1
            lines[at[f]] = 'f ' + ' '.join('/'.join([x[0], str(len(vt) + 1 + sides) if gap[f] else x[1], str(k + j)]) for j, x in enumerate(s))
        vi = [i for i, l in enumerate(lines) if l.startswith('vt ')][-1]; ni = [i for i, l in enumerate(lines) if l.startswith('vn ')][-1]; lines[vi] += ''.join('\nvt %.6f %.6f' % ((x + S / 2) / W, 1 - (y + S / 2) / H) for x, y in spots); lines[ni] += ''.join('\nvn %.6f %.6f %.6f' % tuple(z) for z in new_n)
        open(base + pose + '.obj', 'w', encoding='utf-8', newline='\n').write('\n'.join(lines)); print('  %-9s %d faces are gap (lines beside it: none %d, one side %d, both %d), %d bevels  %s' % (pose or 'closed', gap.sum(), *cls, bevel.sum(), told))
    info = PngImagePlugin.PngInfo(); info.add_text('gaplines', '2'); Image.fromarray(col).save(st + '.png', pnginfo=info); Image.fromarray(orm).save(st + '_orm.png'); Image.fromarray(small).save(note); [Image.fromarray(m).save(p) for m, p in zip(masks, mp)]
    Image.fromarray((255 - line / c['amp'] * 255).astype(np.uint8)).save(os.path.join(stage, '..', key + '_gaplines_look.png')); print('  gap points at', spots, 'paint', np.round(skin), 'small', ps)


if __name__ == '__main__': main(sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else ROOT)

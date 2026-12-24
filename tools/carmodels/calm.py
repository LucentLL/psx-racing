"""CALM PAINT (12-23). Where the corner normals of a panel swing to and fro from one long thin face to the next, the light in the
paint gets a scalloped or toothed edge. For the shells in CALM this turns the paint's corner normals to the field that bends
least across the mesh's own edges (creases let go, a corner that wants to turn further than the limit is shape and keeps its
normal) and writes tools/carmodels/calm.json: place, old normal, new normal. export_models.mjs (calmPaint) puts them in; no
corner moves.

  py -I tools/carmodels/calm.py [shell ...]     on an export WITHOUT the cure: take the shell out of calm.json and export it first

CHOSEN BY PICTURE, not by the number: tried on 33 player bodies (12-23), it cleared the 22B's boot lid and the shoulders of the
98 sedan, changed nothing one could see on most and made the light's edge MORE pointed on sedan_98's boot lid, coupe_99,
civic_eg and rally_sedan_99. A coarse mesh needs more corners, not other normals. (The big teeth across the bumpers were the
car's own shadow: PSXCarPaint.shader, PSXCarOwnReach.)
"""
import sys, os, json, base64
import numpy as np
from PIL import Image
from scipy.sparse import csr_matrix, diags
from scipy.sparse.linalg import spsolve
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE)); OUT = os.path.join(HERE, 'calm.json')
MODELS = os.path.join(ROOT, 'Assets/PSXRacing/Art/Car/Models'); MASKS = os.path.join(ROOT, 'Assets/PSXRacing/Resources/CarMatMask')
# shell -> wave length scale (m), crease (deg per edge), most a corner may turn (deg), and where: None = all paint, or |x|, y, z ranges
CALM = {'rally_coupe_98': (.065, 3., 6., None),
        'sedan_98': (.09, 8., 14., ((.62, .95), (.84, 1.09), (1.35, 2.35))),
        # 12-24: the bright diamond behind the front wheel, where the wing ends and the door begins. The delivery splits its corners there
        # by up to 38 degrees: taken as one (weld), harder than elsewhere, in the box only. A box down to the floor took the sill's
        # pressed line with it, one up to the mirror bent the light's edge on the door.
        'coupe_03': (.3, 45., 60., ((.43, 1.27), (.36, .60), (-1.10, -.66)), 38., (.12, .07, .08))}
# shell -> single corners whose light points off the panel while the metal under them does not: place (|x|, y, z), how near (m), and the
# least angle to the mean light of the places it shares an edge with (deg). The corner takes that mean; nothing round it changes.
CORNERS = {'gtr_99': [((.615, .993, 1.496), .03, 12.)],          # the foot of the rear pillar: one corner lit 45 degrees backwards, a dark tick
           'hatch_83_popup': [((.750, .808, 1.653), .02, 8.)]}   # the rear quarter: one corner without the panel's lean, a dark dash
# shell -> boxes (|x|, y, z) where the delivery's corner normals lean off a panel that is flat: every corner that stands more than `least`
# degrees off the metal takes the metal's own direction there (the faces round it that meet within `crease` degrees, by area)
METAL = {'coupe_97': (30., 5., [((.35, .69), (.855, .91), (-1.09, -.74)),     # both corners of the bonnet at the windscreen: up to 32 degrees
                                ((.35, .70), (.90, .96), (1.49, 1.72))])}     # both corners of the boot lid at the rear glass: up to 22
# {key: [(|x|, y, z box), how far the light looks up at a height: (y, normal's y), ...]}: a long low moulding whose corners look up and down
# by turns: in the box the faces that look ahead or back (|z| of the metal over .85) take one light for one height
BAND = {'coupe_97': [(((0., .36), (.20, .30), (-2.19, -2.12)), ((.200, -.22), (.240, -.05), (.264, .12), (.275, .15), (.285, .14), (.300, .05)))]}
SAMPLES = np.array([(1/3, 1/3, 1/3), (.6, .2, .2), (.2, .6, .2), (.2, .2, .6), (.45, .45, .1), (.1, .45, .45), (.45, .1, .45)])
unit = lambda x: x / np.maximum(np.linalg.norm(x, axis=-1, keepdims=True), 1e-12)

def load(key):
    v, t, n, F = [], [], [], []
    for l in open(os.path.join(MODELS, key, key + '.obj'), encoding='utf-8-sig'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('vn '): n.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '):
            q = [[int(x or 0) - 1 for x in c.split('/')] for c in l.split()[1:]]; F += [(q[0], q[i], q[i + 1]) for i in range(1, len(q) - 1)]
    F = np.array(F); v, t, n = map(np.array, (v, t, n)); return v[F[..., 0]], t[F[..., 1]], unit(n[F[..., 2]])

def tap(im, uv):
    """the sheet as the game reads it, blended between texels"""
    h, w = im.shape[:2]; x = np.clip(uv[..., 0] % 1 * w - .5, 0, w - 1.001); y = np.clip((1 - uv[..., 1] % 1) * h - .5, 0, h - 1.001); i, j = x.astype(int), y.astype(int); p, q = (x - i)[..., None], (y - j)[..., None]
    k, l = np.minimum(i + 1, w - 1), np.minimum(j + 1, h - 1); return (im[j, i] * (1 - p) + im[j, k] * p) * (1 - q) + (im[l, i] * (1 - p) + im[l, k] * p) * q

def paint(key, U):
    """the faces that show body paint: the material mask, or without one what is not dark on the sheet"""
    uv = np.einsum('sc,fck->fsk', SAMPLES, U); f = os.path.join(MASKS, key + '_matmask.png')
    # (the 22B was judged with the sheet rule, before it had a mask)
    if key != 'rally_coupe_98' and os.path.exists(f): return ((tap(np.asarray(Image.open(f).convert('RGBA')), uv)[..., 3] > 127.5).sum(1)) >= 4
    d = os.path.join(MODELS, key, 'textures'); s = sorted((x for x in os.listdir(d) if x.endswith('.png') and not x.startswith('wheel')), key=lambda x: ('_silver_' not in x, x))[0]
    c = tap(np.asarray(Image.open(os.path.join(d, s)).convert('RGB')) / 255., uv); lin = np.where(c < .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
    lum = lin @ [.2126, .7152, .0722]; hi, lo = lin.max(-1), lin.min(-1); return ((lum > .035) | ((hi - lo) / np.maximum(hi, .02) > .55) & (hi > .03)).sum(1) >= 4

def few(key, P, U, N, spots):
    A = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / 2; G = unit(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0])); ok = paint(key, U) & (A > 1e-10); M = N.copy()
    at = np.unique(np.round(P.reshape(-1, 3) / 2e-4).astype(int), axis=0, return_inverse=True)[1].reshape(-1, 3); Q = np.abs(P * [1, 0, 0]) + P * [0, 1, 1]
    for place, near, least in spots:
        n = 0
        for i in np.unique(at[(np.linalg.norm(Q - place, axis=-1) < near) & ok[:, None]]):
            todo = [tuple(q) for q in np.argwhere((at == i) & ok[:, None])]
            while todo:
                me = N[todo[0]]; grp = [q for q in todo if N[q] @ me > .9995]; todo = [q for q in todo if q not in grp]
                ring = {at[f, (c + k) % 3]: N[f, (c + k) % 3] / max(np.linalg.norm(P[f, (c + k) % 3] - P[f, c]), .004) for f, c in grp for k in (1, 2)}; new = unit(sum(ring.values())); metal = unit(sum(G[f] * A[f] for f, _ in grp))
                deg = lambda a: np.degrees(np.arccos(np.clip(a @ new, -1, 1)))
                if deg(me) > least and deg(metal) < .8 * deg(me): n += 1; print(f'{key}: corner at', np.round(P[grp[0]], 3), f'stood {deg(me):.0f} degrees off, {len(grp)} faces'); M[tuple(np.array(grp).T)] = new
        assert n in (1, 2), f'{key}: {n} corners at {place}'
    return M

def metal(key, P, U, N, crease, least, boxes):
    c = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); A = np.linalg.norm(c, axis=1) / 2; G = unit(c); ok = paint(key, U) & (A > 1e-9); M = N.copy()
    at = np.unique(np.round(P.reshape(-1, 3) / 2e-4).astype(int), axis=0, return_inverse=True)[1].reshape(-1, 3); Q = np.abs(P * [1, 0, 0]) + P * [0, 1, 1]; by = {}
    for f in np.nonzero(ok)[0]:
        for q in at[f]: by.setdefault(q, []).append(f)
    for box in boxes:
        n, most = 0, 0.
        for f, q in np.argwhere(np.logical_and.reduce([(Q[..., i] >= lo) & (Q[..., i] <= hi) for i, (lo, hi) in enumerate(box)]) & ok[:, None]):
            L = np.array(by[at[f, q]]); L = L[G[L] @ G[f] > np.cos(np.radians(crease))]; new = unit((G[L] * A[L][:, None]).sum(0)); off = np.degrees(np.arccos(np.clip(new @ N[f, q], -1, 1)))
            if off > least: M[f, q] = new; n += 1; most = max(most, off)
        assert n, f'{key}: nothing leans in {box}'
        print(f'{key}: {n} corners of faces in {box} back on the metal, most {most:.0f} degrees')
    return M

def band(key, P, U, N, bands):
    c = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); G = unit(c); ok = paint(key, U) & (np.abs(G[:, 2]) > .85); Q = np.abs(P * [1, 0, 0]) + P * [0, 1, 1]; M = N.copy()
    for box, line in bands:
        m = np.logical_and.reduce([(Q[..., i] >= lo) & (Q[..., i] <= hi) for i, (lo, hi) in enumerate(box)]) & ok[:, None]; assert m.any(), f'{key}: nothing in {box}'
        y = np.interp(P[m][:, 1], *np.array(line).T); h = unit(N[m] * [1, 0, 1]); M[m] = np.stack([h[:, 0] * np.sqrt(1 - y * y), y, h[:, 2] * np.sqrt(1 - y * y)], 1)
        print(f'{key}: {m.sum()} corners of faces in {box} lit by their height, most {np.degrees(np.arccos(np.clip((M[m] * N[m]).sum(1), -1, 1))).max():.0f} degrees')
    return M

def nodes(P, N, A, weld=np.cos(np.radians(4))):
    """one node for one place and one direction (within 4 degrees), whatever the texture seams do"""
    p, n = P.reshape(-1, 3), N.reshape(-1, 3); _, at = np.unique(np.round(p, 4), axis=0, return_inverse=True); o = np.argsort(at.ravel(), kind='stable')
    node = np.full(len(p), -1); reps = []; here = []; was = -1
    for c in o:
        if at.ravel()[c] != was: here, was = [], at.ravel()[c]
        k = next((r for r, q in here if q @ n[c] > weld), -1)
        if k < 0: k = len(reps); reps.append(c); here.append((k, n[c]))
        node[c] = k
    S = np.zeros((len(reps), 3)); np.add.at(S, node, n * np.repeat(np.maximum(A, 1e-12), 3)[:, None]); return node.reshape(-1, 3), p[reps], unit(S), np.bincount(node, np.repeat(A / 3, 3), len(reps))

def calm(key, P, U, N, LEN, crease, limit, box, weld=4., fades=(.06, .04, .10)):
    g = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); A = np.linalg.norm(g, axis=1) / 2; F, X, S, a = nodes(P, N, A, np.cos(np.radians(weld))); ok = paint(key, U); E = {}; rows = []
    for i in np.nonzero(A >= 1e-9)[0]:
        for x, y, z in ((0, 1, 2), (1, 2, 0), (2, 0, 1)):
            k = (min(F[i, x], F[i, y]), max(F[i, x], F[i, y])); q = E.get(k)
            if q is None: E[k] = (i, F[i, z])
            elif q[1] != F[i, z]: rows.append((*k, q[1], F[i, z], q[0], i))
    p, q, c, d, f1, f2 = np.array(rows).T; L = X[q] - X[p]; l = np.linalg.norm(L, axis=1); s = l > 1e-5; p, q, c, d, f1, f2, L, l = [w[s] for w in (p, q, c, d, f1, f2, L, l)]
    def leg(o): t = ((X[o] - X[p]) * L).sum(1) / l ** 2; return t, np.maximum(np.linalg.norm(X[o] - X[p] - t[:, None] * L, axis=1), 1e-4)
    (t1, h1), (t2, h2) = leg(c), leg(d); r = np.arange(len(p)); hold = np.maximum(a, 1e-10) / LEN ** 4
    J = csr_matrix((np.concatenate([1 / h1, 1 / h2, -(1 - t1) / h1 - (1 - t2) / h2, -t1 / h1 - t2 / h2]), (np.concatenate([r] * 4), np.concatenate([c, d, p, q]))), (len(p), len(X)))
    free = np.zeros(len(X), bool); free[F[ok].ravel()] = True; pin = ~free; T = S.copy()
    for _ in range(4):
        D = np.where(pin, 1e4, 1.) * hold
        for _ in range(3):
            turn = np.degrees(np.linalg.norm(J @ T, axis=1) * np.minimum(np.minimum(h1, h2), .05)); w = l / ((h1 + h2) / 2) * (ok[f1] & ok[f2]) / (1 + (turn / crease) ** 2) ** 2
            K = (J.T @ diags(w) @ J + diags(D)).tocsc(); T = unit(np.stack([spsolve(K, D * S[:, k]) for k in range(3)], 1))
        new = (np.degrees(np.arccos(np.clip((S * T).sum(1), -1, 1))) > limit) & ~pin
        if not new.any(): break
        pin |= new; T[pin] = S[pin]
    if box:
        w = np.ones(len(X))
        for v, (lo, hi), fade in zip((np.abs(X[:, 0]), X[:, 1], X[:, 2]), box, fades): w *= np.clip((v - lo) / fade, 0, 1) * np.clip((hi - v) / fade, 0, 1)
        w = (w * w * (3 - 2 * w))[:, None]; T = unit(S * (1 - w) + T * w)
    return X, S, T, a

def passes(key, P, U, N, todo):
    """several passes, each on the last one's normals, corner by corner"""
    M = N.copy(); A = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / 2
    for q in todo:
        F = nodes(P, M, A, np.cos(np.radians(q[4] if len(q) > 4 else 4.)))[0]
        if q[3] is None: M = calm(key, P, U, M, *q)[2][F]
        else:   # outside the box a corner keeps its own normal, not its node's mean
            w = np.ones(P.shape[:2])
            for v, (lo, hi), fade in zip((np.abs(P[..., 0]), P[..., 1], P[..., 2]), q[3], q[5] if len(q) > 5 else (.06, .04, .10)): w *= np.clip((v - lo) / fade, 0, 1) * np.clip((hi - v) / fade, 0, 1)
            full = calm(key, P, U, M, *q[:3], None, *q[4:])[2]; w = (w * w * (3 - 2 * w))[..., None]; M = unit(M * (1 - w) + full[F] * w)
    return table(P, N, M, A)

def table(P, N, M, A):
    """what the corners were and became, one row for one place and one delivered normal (within a degree)"""
    F, X, S, a = nodes(P, N, A, np.cos(np.radians(1.))); T = np.zeros((len(X), 3)); np.add.at(T, F.ravel(), M.reshape(-1, 3) * np.repeat(np.maximum(A, 1e-12), 3)[:, None]); return X, S, unit(T), a

if __name__ == '__main__':
    J = json.load(open(OUT)) if os.path.exists(OUT) else {}
    for key in sys.argv[1:] or [*CALM, *CORNERS, *METAL]:
        if key in J: sys.exit(f'{key} is in calm.json: take it out and export it first, or the cure would be laid on the cure')
        P, U, N = load(key); A = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / 2
        if key in CORNERS: X, S, T, a = table(P, N, few(key, P, U, N, CORNERS[key]), A)
        elif key in METAL: X, S, T, a = table(P, N, band(key, P, U, metal(key, P, U, N, *METAL[key]), BAND.get(key, [])), A)
        elif len(CALM[key]) > 4: X, S, T, a = passes(key, P, U, N, [CALM[key]])   # with a weld: corner by corner
        else: X, S, T, a = calm(key, P, U, N, *CALM[key])
        d = np.degrees(np.arccos(np.clip((S * T).sum(1), -1, 1))); m = d > .2
        J[key] = base64.b64encode(np.concatenate([np.round(X[m] * 1e4), np.round(S[m] * 32767), np.round(T[m] * 32767)], 1).astype('<i2').tobytes()).decode()
        print(f'{key}: {m.sum()} of {len(X)} corners turned, {100 * a[d > 1].sum() / a.sum():.0f} % of the surface by more than 1 degree, most {d.max():.1f}')
    open(OUT, 'w', newline='\n').write('{\n' + ',\n'.join(f'{json.dumps(k)}: {json.dumps(v)}' for k, v in J.items()) + '\n}\n')

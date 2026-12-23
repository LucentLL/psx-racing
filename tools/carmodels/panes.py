"""SMOOTH PANES (12-23). A window whose file normals bend from triangle to triangle breaks one highlight into facets and
stair steps. For the panes named in PANES this finds the glass faces (the shell's own material mask, on the exported OBJ),
lays one smooth surface through their corners (least squares) and writes tools/carmodels/panes.json: the surface and the
faces, by their centres. export_models.mjs (smoothPanes) gives those faces the surface's normals; no corner moves.

  py -I tools/carmodels/panes.py            write panes.json for every shell in PANES
  py -I tools/carmodels/panes.py --check    every shell with a mask: how far each window's normals bend; writes nothing

Run it again when a listed shell gets a new delivery (the export stops with an error until then).
"""
import sys, os, json, math
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE))
MODELS = os.path.join(ROOT, 'Assets/PSXRacing/Art/Car/Models'); MASKS = os.path.join(ROOT, 'Assets/PSXRacing/Resources/CarMatMask')
# shell -> panes; chosen by picture (the highlight of one bright cloud), not by the angle alone
PANES = {'civic_eg': 'rear', 'roadster_na_popup': 'rear', 'rally_sedan_99': 'rear front', 'gtr_89': 'rear', 'fixed_roof_99': 'rear front',
         'gt_coupe_92': 'rear front', 'pony_coupe_96': 'front', 'roadster_99': 'front', 'sedan_98': 'rear front', 'liftback_95': 'front'}
SAMPLES = np.array([(1/3, 1/3, 1/3), (.6, .2, .2), (.2, .6, .2), (.2, .2, .6), (.45, .45, .1), (.1, .45, .45), (.45, .1, .45)])

def load(key):
    v, t, n, F = [], [], [], []
    for l in open(os.path.join(MODELS, key, key + '.obj')):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('vn '): n.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '): F.append([[int(x or 0) - 1 for x in q.split('/')] for q in l.split()[1:]])
    assert all(len(f) == 3 for f in F), key + ': not triangles'
    F = np.array(F); v, t, n = map(np.array, (v, t, n)); N = n[F[..., 2]]
    return v[F[..., 0]], t[F[..., 1]], N / np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-9)

def glass_share(key, U):
    m = np.asarray(Image.open(os.path.join(MASKS, key + '_matmask.png')).convert('RGBA'))[..., 0]; H, W = m.shape
    uv = np.einsum('sc,fck->fsk', SAMPLES, U)
    return (m[np.clip(((1 - uv[..., 1] % 1) * H).astype(int), 0, H - 1), np.clip((uv[..., 0] % 1 * W).astype(int), 0, W - 1)] > 127).sum(1)

def pane(key, view, P, U):
    """face numbers of the biggest window that looks up and back (rear) or up and forward (front): (surely glass, all of it)"""
    g = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); A = np.linalg.norm(g, axis=1); ok = A > 1e-10; g = g / np.maximum(A, 1e-12)[:, None]
    C = P.mean(1); z = 1 if view == 'rear' else -1; s = glass_share(key, U)
    may = ok & (C[:, 1] > .55 * P[..., 1].max()) & (g[:, 2] * z > .12) & (g[:, 1] > .12) & (np.abs(g[:, 0]) < .75)
    sure = np.nonzero(may & (s >= 4))[0]; par = {}
    def f(a):
        while par.setdefault(a, a) != a: par[a] = par[par[a]]; a = par[a]
        return a
    K = {t: [tuple(np.round(p, 4)) for p in P[t]] for t in np.nonzero(may)[0]}
    for t in sure:
        for q in K[t][1:]: par[f(K[t][0])] = f(q)
    G = {}
    for t in sure: G.setdefault(f(K[t][0]), []).append(t)
    if not G: return None, None, A
    best = max(G.values(), key=lambda q: A[q].sum())
    # ...grown over its own edge: glass that goes on with the same surface (a window that wraps round to the side)
    S, _ = surface(P, A, np.array(best)); X = P.reshape(-1, 3); off = np.abs((X - S['c']) @ S['n'] - basis(X[:, 0], (X - S['c']) @ S['e']) @ S['k']).reshape(-1, 3).max(1)
    more = ok & (s >= 4) & (off < .025) & ((g * normals(S, C)).sum(1) > .8); got = set(best); K = {t: K.get(t) or [tuple(np.round(p, 4)) for p in P[t]] for t in set(np.nonzero(more | may)[0]) | got}
    while True:
        on = {q for t in got for q in K[t]}; new = {t for t in np.nonzero(more)[0] if t not in got and sum(q in on for q in K[t]) >= 2}
        if not new: break
        got |= new
    best = sorted(got)
    # ...and the faces along that edge that are partly glass
    return np.array(best), np.array(sorted(set(best) | {t for t in np.nonzero((may | more) & (s >= 1))[0] if sum(q in on for q in K[t]) >= 2})), A

def basis(x, v): return np.stack([np.ones_like(x), v, v * v, v ** 3, x * x, x ** 4, x * x * v, x * x * v * v], -1)
def surface(P, A, q):
    X = P[q].reshape(-1, 3); w = np.repeat(A[q], 3); c = (X * w[:, None]).sum(0) / w.sum(); c[0] = 0
    n = np.cross(P[q][:, 1] - P[q][:, 0], P[q][:, 2] - P[q][:, 0]).sum(0); n[0] = 0; n /= np.linalg.norm(n); e = np.cross(n, [1., 0, 0])
    x, v, h = X[:, 0], (X - c) @ e, (X - c) @ n; W = np.sqrt(w / w.max() + .05)
    co = np.linalg.lstsq(basis(x, v) * W[:, None], h * W, rcond=None)[0]; return dict(c=c, n=n, e=e, k=co), h - basis(x, v) @ co
def normals(S, X):
    x, v, k = X[..., 0], (X - S['c']) @ S['e'], S['k']
    hx = 2 * k[4] * x + 4 * k[5] * x ** 3 + 2 * k[6] * x * v + 2 * k[7] * x * v * v; hv = k[1] + 2 * k[2] * v + 3 * k[3] * v * v + k[6] * x * x + 2 * k[7] * x * x * v
    n = S['n'] - np.array([1., 0, 0]) * hx[..., None] - S['e'] * hv[..., None]; return n / np.linalg.norm(n, axis=-1, keepdims=True)

if __name__ == '__main__':
    check = '--check' in sys.argv; out = {}
    keys = sorted(f[:-12] for f in os.listdir(MASKS) if f.endswith('_matmask.png')) if check else list(PANES)
    for key in keys:
        if not os.path.exists(os.path.join(MODELS, key, key + '.obj')): continue
        P, U, N = load(key)
        for view in ('rear', 'front'):
            if not check and view not in PANES[key]: continue
            sure, q, A = pane(key, view, P, U)
            if sure is None: print(f'{key:<18} {view:<5} no glass in the mask'); continue
            S, res = surface(P, A, sure); d = np.degrees(np.arccos(np.clip((N[q] * normals(S, P[q])).sum(-1), -1, 1)))
            print(f'{key:<18} {view:<5} {len(sure):3} faces + {len(q) - len(sure):2} at the edge, corners off the surface {1e3 * np.sqrt((res ** 2).mean()):.1f} mm (max {1e3 * np.abs(res).max():.1f}); file normals off it: half {np.median(d):.1f}, a tenth over {np.percentile(d, 90):.1f} deg' + ('   (smoothed by the export)' if check and view in PANES.get(key, '') else ''))
            if not check: out.setdefault(key, []).append(dict(pane=view, **{a: [round(float(x), 6) for x in S[a]] for a in 'cnek'}, faces=[int(round(1000 * float(x))) for x in P[q].mean(1).reshape(-1)]))
    if not check:
        open(os.path.join(HERE, 'panes.json'), 'w', newline='\n').write('{\n' + ',\n'.join(json.dumps(k) + ': [\n' + ',\n'.join(json.dumps(p, separators=(',', ':')) for p in v) + ']' for k, v in out.items()) + '\n}\n'); print('panes.json:', sum(len(v) for v in out.values()), 'panes')

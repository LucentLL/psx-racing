"""TURN THE FACES THAT ARE WOUND INSIDE OUT (cars2-1222; owner, 2026-12-22: "gaps in bumpers ... accord coupe front bumper through grill
and below license plate").

The game draws a body's OUTWARD faces only. In several delivered models the return strips of the openings (a grille slot's floor, a plate
pocket's edge, a mirror's cap) are wound the other way: they are there, but not drawn, and the road shows through. A viewer that draws both
sides hides it.

An item buffer over many outside views tells which faces are met BACK FIRST from outside:
  their front never seen from any view -> turned (winding and normals);
  both sides seen (a single sheet)     -> a turned copy is added (nothing that was visible changes).
Nothing moves, no face is removed, UVs stay. Wheels, clear covers and lamp-up doubles are only used as occluders, never changed.

usage:  py -I tools/carmodels/turn_inward_faces.py <converted .obj> [--write] [--skip <regex of groups/materials>] [--passes 3]
        (reads the exporter's source mesh: nose to -z, y up; then run export_models.mjs <key>)
"""
import math, re, sys
import numpy as np

try:
    import ctypes
    ctypes.windll.kernel32.SetPriorityClass(ctypes.windll.kernel32.GetCurrentProcess(), 0x4000)   # below normal
except Exception:
    pass

# yaw (0 = from ahead), eye height, distance, target height; metres for a 4.6 m car
VIEWS = [(0, .28, 5, .45), (0, .75, 5, .5), (0, 1.6, 5.5, .5), (0, 2.6, 5, .5), (0, .12, 4.5, .4), (-12, .9, 5, .5), (12, .9, 5, .5),
         (-30, .3, 5, .45), (30, .3, 5, .45), (-28, 1.1, 5.3, .5), (28, 1.1, 5.3, .5), (-55, .35, 5, .45), (55, .35, 5, .45),
         (-60, 1.5, 5.2, .5), (60, 1.5, 5.2, .5), (-90, .7, 5.5, .55), (90, .7, 5.5, .55), (-120, 1.5, 5.2, .5), (120, 1.5, 5.2, .5),
         (-125, .3, 5, .45), (125, .3, 5, .45), (-150, .3, 5, .45), (150, .3, 5, .45), (-150, 1.2, 5.3, .55), (150, 1.2, 5.3, .55),
         (180, .12, 4.5, .4), (180, .28, 5, .45), (180, .8, 5, .55), (180, 2.0, 6.2, .6), (180, 2.8, 5, .6), (-168, .9, 5, .5), (168, .9, 5, .5)]
# from underneath: only fronts count here (an outward floor is met by its front from below; it must never be turned because an open
# wheel arch lets one look down onto its back), and nothing seen by its back from below is a fault
BELOW = [(0, -2.2, 3.5, .3), (180, -2.2, 3.5, .3), (90, -2.2, 2.5, .3), (-90, -2.2, 2.5, .3), (20, -1, 4.5, .4), (-160, -1, 4.5, .4)]


def read(path):
    raw = open(path, newline='').read()
    nl = '\r\n' if '\r\n' in raw else '\n'
    lines = raw.replace('\r\n', '\n').split('\n')
    v, vn, faces, line, group = [], [], [], [], []
    g = m = ''
    for i, l in enumerate(lines):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vn '): vn.append([float(x) for x in l.split()[1:4]])
        elif l[:2] in ('o ', 'g '): g = l[2:].strip()
        elif l.startswith('usemtl'): m = l[6:].strip()
        elif l.startswith('f '):
            c = [t.split('/') for t in l.split()[1:]]
            if len(c) != 3: raise SystemExit('triangles only: line %d' % (i + 1))
            faces.append(c); line.append(i); group.append(g + '|' + m)
    return lines, nl, np.array(v), np.array(vn).reshape(-1, 3), faces, line, group


def seen(T, W=1300, H=780):
    """pixels in which each face is the nearest one, by its front and by its back"""
    n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); N = len(T); fs = np.zeros(N, int); bs = np.zeros(N, int)
    S = W * 1.02
    for at, (yaw, h, dist, th) in enumerate(VIEWS + BELOW):
        a = math.radians(yaw); f = np.array([math.sin(a), 0, -math.cos(a)]); eye = f * dist + [0, h, 0]
        w = np.array([0, th, 0]) - eye; w /= np.linalg.norm(w); r = np.cross(w, [0, 1, 0]); r /= np.linalg.norm(r); u = np.cross(r, w)
        q = T - eye; z = np.maximum(q @ w, .05); X = W / 2 + S * (q @ r) / z; Y = H / 2 - S * (q @ u) / z; iz = 1 / z
        front = (n * (eye - T[:, 0])).sum(1) > 0
        x0 = np.maximum(np.floor(X.min(1)).astype(int), 0); x1 = np.minimum(np.ceil(X.max(1)).astype(int), W - 1)
        y0 = np.maximum(np.floor(Y.min(1)).astype(int), 0); y1 = np.minimum(np.ceil(Y.max(1)).astype(int), H - 1)
        D = (Y[:, 1] - Y[:, 2]) * (X[:, 0] - X[:, 2]) + (X[:, 2] - X[:, 1]) * (Y[:, 0] - Y[:, 2])
        ib = np.full((H, W), -1, int); zb = np.zeros((H, W))
        for i in np.nonzero((abs(D) > 1e-6) & (x1 >= x0) & (y1 >= y0))[0]:
            gx = np.arange(x0[i], x1[i] + 1) + .0; gy = (np.arange(y0[i], y1[i] + 1) + .0)[:, None]
            A = ((Y[i, 1] - Y[i, 2]) * (gx - X[i, 2]) + (X[i, 2] - X[i, 1]) * (gy - Y[i, 2])) / D[i]
            B = ((Y[i, 2] - Y[i, 0]) * (gx - X[i, 2]) + (X[i, 0] - X[i, 2]) * (gy - Y[i, 2])) / D[i]
            C = 1 - A - B; Q = np.where((A >= 0) & (B >= 0) & (C >= 0), A * iz[i, 0] + B * iz[i, 1] + C * iz[i, 2], 0)
            s = zb[y0[i]:y1[i] + 1, x0[i]:x1[i] + 1]; k = Q > s + 1e-7
            if k.any(): s[k] = Q[k]; ib[y0[i]:y1[i] + 1, x0[i]:x1[i] + 1][k] = i
        c = np.bincount(ib[ib >= 0], minlength=N); fs += np.where(front, c, 0); bs += np.where(front, 0, c) * (at < len(VIEWS))
    return fs, bs


def main():
    path = sys.argv[1]; write = '--write' in sys.argv
    skip = re.compile(sys.argv[sys.argv.index('--skip') + 1] if '--skip' in sys.argv else r'wheel|rim_|tire|tyre|clear|lens|glass_outer|outer_glass', re.I)
    passes = int(sys.argv[sys.argv.index('--passes') + 1]) if '--passes' in sys.argv else 3
    lines, nl, v, vn, faces, line, group = read(path)
    I = np.array([[int(c[0]) - 1 for c in f] for f in faces]); own = np.array([not skip.search(g) for g in group])
    T = v[I].copy(); lo, hi = v.min(0), v.max(0); T -= [(lo[0] + hi[0]) / 2, lo[1], (lo[2] + hi[2]) / 2]
    turned, copied = set(), set(); extra = np.zeros((0, 3, 3))
    for p in range(passes):
        fs, bs = seen(np.concatenate([T, extra])); fs, bs = fs[:len(T)], bs[:len(T)]
        b = own & (bs >= 3) & ~np.isin(np.arange(len(T)), list(copied))
        one = np.nonzero(b & (fs <= .02 * bs))[0]; two = np.nonzero(b & (fs > .02 * bs) & (bs >= 6))[0]
        one = [i for i in one if i not in turned]
        print('pass %d: back first %d faces (%d px): turn %d, copy %d; other parts seen by the back: %d px' % (p + 1, b.sum(), bs[b].sum(), len(one), len(two), bs[~own].sum()), flush=True)
        if not one and not len(two): break
        T[one] = T[one][:, ::-1]; turned |= set(int(i) for i in one)
        copied |= set(int(i) for i in two); extra = T[sorted(copied)][:, ::-1] if copied else extra
    c = v[I].mean(1); e = np.cross(v[I][:, 1] - v[I][:, 0], v[I][:, 2] - v[I][:, 0]); ar = np.linalg.norm(e, axis=1) / 2
    print('turned %d faces, %.0f cm2; copied %d, %.0f cm2' % (len(turned), ar[list(turned)].sum() * 1e4, len(copied), ar[list(copied)].sum() * 1e4))
    for nm, S in (('turned', turned), ('copied', copied)):
        for i in sorted(S, key=lambda i: -ar[i])[:14]: print('  %s c %s n %s %.1f cm2 %s' % (nm, c[i].round(3), (e[i] / (2 * ar[i] + 1e-15)).round(2), ar[i] * 1e4, group[i]))
    if not write or not (turned or copied): return
    add, nn = [], len(vn)

    def back(i):   # the turned face's text: corners in the other order, each with its own normal turned (the flat one where the stored one was blended)
        geo = -e[i] / (2 * ar[i] + 1e-15); out = []
        for k in (0, 2, 1):
            s = -vn[int(faces[i][k][2]) - 1] if len(faces[i][k]) > 2 and faces[i][k][2] else geo
            add.append(s if s @ geo > .7 * np.linalg.norm(s) else geo)
            out.append('%s/%s/%d' % (faces[i][k][0], faces[i][k][1] if len(faces[i][k]) > 1 else '', nn + len(add)))
        return 'f ' + ' '.join(out)
    for i in turned: lines[line[i]] = back(i)
    for i in copied: lines[line[i]] += '\n' + back(i)
    last = max(i for i, l in enumerate(lines) if l.startswith('vn '))
    lines[last] += '\n' + '\n'.join('vn %.6f %.6f %.6f' % tuple(x) for x in add)
    open(path, 'w', newline='').write('\n'.join(lines).replace('\n', nl)); print('written', path)


main()

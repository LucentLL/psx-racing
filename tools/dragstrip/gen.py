"""Builds the drag strip's site (Resources/DragStrip/site.bytes) from layout.py and the ground it was measured on.
python gen.py [out.bytes]   (numpy; about a minute)"""
import math, os, struct, sys, time
from collections import defaultdict
import numpy as np
import layout as L, arr, ground as g
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(g.HERE, '../../Assets/PSXRacing/Resources/DragStrip/site.bytes')
ASPH, CONC, GRIP, CAST, SAND, METAL, SEAT, SIDING, ROOF, GLASS, BLACK, WHITE, YELLOW, LENS, ORANGE = range(15)
TILE = {ASPH: 12., CONC: 12., GRIP: 3., CAST: 2., SAND: 5., SEAT: 2., METAL: 2., SIDING: 3., ROOF: 4., GLASS: 3., BLACK: 2., WHITE: 1., YELLOW: 1., LENS: 1., ORANGE: 1.}
CS, CT = 200., 140.                                     # a piece of the site: metres along, across
PAVE, PAVECOL, UP, UPCOL, LINE = 0, 1, 2, 3, 4            # what a piece is: drawn paving, (unused), drawn things, their collision, paint
t00 = time.time()
def say(*a): print('%5.1f s ' % (time.time() - t00), *a, flush=True)

class Piece:
    def __init__(s): s.v = []; s.n = []; s.uv = []; s.idx = defaultdict(list); s.key = {}
pieces = defaultdict(Piece)
def piece(kind, s, t): return pieces[(kind, int((s + 700) // CS), int((t + 320) // CT))]
def P3(s, t, y): x, z = g.city(s, t); return np.array([x, y, z])
def vert(p, w, n, uv, key=None):
    if key is not None and key in p.key: return p.key[key]
    p.v.append(w); p.n.append(n); p.uv.append(uv); i = len(p.v) - 1
    if key is not None: p.key[key] = i
    return i
def quad(kind, m, q, uv=None, at=None):
    """Four corners [(s,t,y)], seen clockwise from the front."""
    w = [P3(*c) for c in q]; n = np.cross(w[1] - w[0], w[2] - w[0]); l = np.linalg.norm(n)
    if l < 1e-9: n = np.cross(w[2] - w[0], w[3] - w[0]); l = np.linalg.norm(n)
    if l < 1e-9: return
    n = n / l
    if uv is None:
        k = TILE[m]
        if abs(n[1]) > .7: uv = [(c[1] / k, c[0] / k) for c in q]
        else:
            e = w[1] - w[0]; e[1] = 0
            if np.linalg.norm(e) < 1e-6: e = w[2] - w[1]; e[1] = 0
            e /= np.linalg.norm(e); uv = [(((c - w[0]) @ e) / k, c[1] / k) for c in w]
    a = at or (sum(c[0] for c in q) / 4, sum(c[1] for c in q) / 4); p = piece(kind, *a)
    i = [vert(p, w[j], n, uv[j]) for j in range(4)]
    p.idx[m] += [i[0], i[1], i[2], i[0], i[2], i[3]]
def flat(kind, m, poly, y, down=False, at=None):
    """A level (or y(s,t)) face over a polygon."""
    if arr.area2(poly) < 0: poly = poly[::-1]
    f = y if callable(y) else (lambda s, t: y)
    A = [(round(a * 1000), round(b * 1000)) for a, b in poly]
    a = at or tuple(np.mean(poly, 0)); p = piece(kind, *a); k = TILE[m]
    n = np.array([0, -1. if down else 1., 0]); I = [vert(p, P3(s, t, f(s, t)), n, (t / k, s / k)) for s, t in poly]
    for T in arr.ears(A): p.idx[m] += [I[T[0]], I[T[2]], I[T[1]]] if down else [I[j] for j in T]
def wall(kind, m, poly, y0, y1, at=None, skip=()):
    """The sides of a prism. y0, y1: numbers or functions of (s, t)."""
    if arr.area2(poly) < 0: poly = poly[::-1]
    f0 = y0 if callable(y0) else (lambda s, t: y0); f1 = y1 if callable(y1) else (lambda s, t: y1)
    for i in range(len(poly)):
        if i in skip: continue
        a, b = poly[i], poly[(i + 1) % len(poly)]
        quad(kind, m, [(a[0], a[1], f0(*a)), (b[0], b[1], f0(*b)), (b[0], b[1], f1(*b)), (a[0], a[1], f1(*a))], at=at)
def box(kind, m, s, t, y0, y1, ls, lt, yaw=0., at=None):
    c, d = math.cos(yaw), math.sin(yaw)
    P = [(s + c * a - d * b, t + d * a + c * b) for a, b in ((-ls / 2, -lt / 2), (ls / 2, -lt / 2), (ls / 2, lt / 2), (-ls / 2, lt / 2))]
    wall(kind, m, P, y0, y1, at); flat(kind, m, P, y1, at=at)
    return P

# ==== the paving ===============================================================
LOOPS = g.outline(); say(len(LOOPS), 'loops of paving')
SANDP = [(1165, -18.5), (1228, -17), (1228, 14), (1165, 18.5)]
G4 = [(s, s2) for s, s2 in ((-19., 411.),)]
def rect(a, b, c, d): return [(a, c), (b, c), (b, d), (a, d)]
GRIPS = [rect(-19, 411, t - 3.1, t + 3.1) for t in L.LANE]
CONCP = rect(-25, 411, -18.5, 18.5)
CASTP = [g.grow(P, 1.2) for name, P, h in L.BLD if not name.startswith(('board', 'slip'))] + [g.grow(P, 1.) for name, P, h in L.STAND]
def in_paving(s, t): return sum(arr.inside(P, s, t) for P in LOOPS) % 2 == 1
segs = [q for P in LOOPS for q in arr.segs_of(P)] + arr.segs_of(SANDP) + [q for P in GRIPS for q in arr.segs_of(P)] + arr.segs_of(CONCP) + [q for P in CASTP for q in arr.segs_of(P)]
nearc = set()
for a, b in segs:
    for k in range(int(math.dist(a, b) // 4) + 2):
        u = k / (int(math.dist(a, b) // 4) + 1); nearc.add((int((a[0] + (b[0] - a[0]) * u + 700) // 10), int((a[1] + (b[1] - a[1]) * u + 320) // 10)))
cells = [(i, j) for i in range(0, 200) for j in range(0, 54) if (i, j) in nearc or in_paving(-695 + i * 10, -315 + j * 10) or arr.inside(SANDP, -695 + i * 10, -315 + j * 10)]
for i, j in cells:
    s, t = -700 + i * 10, -320 + j * 10
    segs += [((s, t), (s + 10, t)), ((s, t), (s, t + 10)), ((s + 10, t), (s + 10, t + 10)), ((s, t + 10), (s + 10, t + 10)), ((s, t), (s + 10, t + 10))]
for t0, t1 in ((-172, -134), (-34, 14)):
    for d in (0, .6, 2., 4., 7.): segs.append(((g.road_edge(t0) + d, t0), (g.road_edge(t1) + d, t1)))
say(len(cells), 'cells', len(segs), 'lines')
A = arr.Arrangement(segs); say(len(A.faces), 'faces', len(A.outer), 'outer loops')
tris = []                                               # (three points mm, material): the paint is laid on these
rim = {}; hole = 0
for f in A.faces:
    T = arr.ears(f)
    if not T: continue
    s, t = arr.point_in(f, T); m = None
    if in_paving(s, t):
        m = ASPH
        if any(arr.inside(P, s, t) for P in CASTP): m = CAST
        if arr.inside(CONCP, s, t): m = CONC
        if any(arr.inside(P, s, t) for P in GRIPS): m = GRIP
    elif arr.inside(SANDP, s, t): m = SAND
    if m is None: continue
    for i in range(len(f)): rim[(f[i - 1], f[i])] = m
    p = piece(PAVE, s, t); k = TILE[m]
    for tr in T:
        q = [f[i] for i in tr]; tris.append((q, m)); I = []
        for a in q:
            x, y = a[0] / 1000, a[1] / 1000
            w3 = P3(x, y, g.top(x, y)); uv = (w3[0] / 12., w3[2] / 12.) if m in (ASPH, CONC) else (y / k, x / k)      # (the city's lots lie so: one picture across the joint)
            I.append(vert(p, w3, g.normal(x, y), uv, (a, m)))
        p.idx[m] += I
bank = [(a, b, m) for (a, b), m in rim.items() if (b, a) not in rim]
SK = .35
for a, b, m in bank:
    s0, t0, s1, t1 = a[0] / 1000, a[1] / 1000, b[0] / 1000, b[1] / 1000; y0, y1 = g.top(s0, t0), g.top(s1, t1)
    quad(PAVE, m, [(s0, t0, y0 - SK), (s1, t1, y1 - SK), (s1, t1, y1), (s0, t0, y0)])
say(len(tris), 'triangles of paving,', round(sum(math.dist(a, b) for a, b, m in bank) / 1000), 'm of edge')

# ---- the lawn round it: a height and a distance every 4 m -----------------------
GS = 4.; ns, nt = int(2000 / GS) + 1, int(540 / GS) + 1
B0 = np.array([[a[0] / 1000, a[1] / 1000] for a, b, m in bank]); B1 = np.array([[b[0] / 1000, b[1] / 1000] for a, b, m in bank]); BD = B1 - B0; BL = (BD ** 2).sum(1)
def inside_all(P, S, T):
    P = np.array(P); c = np.zeros(S.shape, bool); xj, yj = P[-1]
    for xi, yi in P:
        if yi != yj: c ^= ((yi > T) != (yj > T)) & (S < (xj - xi) * (T - yi) / (yj - yi) + xi)
        xj, yj = xi, yi
    return c
def dist_row(S, t):
    out = np.zeros(len(S))
    for k, s in enumerate(S):
        q = np.array([s, t]); u = np.clip(((q - B0) * BD).sum(1) / BL, 0, 1); out[k] = math.sqrt((((B0 + BD * u[:, None]) - q) ** 2).sum(1).min())
    T = np.full(len(S), t); inn = inside_all(SANDP, S, T); c = np.zeros(len(S), bool)
    for P in LOOPS: c ^= inside_all(P, S, T)
    return np.where(inn | c, -out, out)
DG = np.zeros((nt, ns)); YG = np.zeros((nt, ns)); LOW = .05
for j in range(nt):
    DG[j] = dist_row(-700 + np.arange(ns) * GS, -320 + j * GS)
    for i in range(ns):
        s, t = -700 + i * GS, -320 + j * GS; d = DG[j, i]; h = g.top(s, t)
        if s < g.road_edge(t): YG[j, i] = g.road_y(t) - .06; continue
        if d <= 0: YG[j, i] = h - LOW; continue
        c = max(0, d - 5) / 3.5                              # a level shoulder, then a bank no steeper than 1 in 3.5
        YG[j, i] = min(max(g._pl(g.G, s, t), h - LOW - c), h - LOW + c) if s > g.road_edge(t) + 1 else h - LOW
# smooth the lawn a little, not at the edge
for _ in range(2):
    Q = YG.copy(); Q[1:-1, 1:-1] = (YG[1:-1, 1:-1] * 4 + YG[:-2, 1:-1] + YG[2:, 1:-1] + YG[1:-1, :-2] + YG[1:-1, 2:]) / 8
    w = np.clip((DG - 5) / 6, 0, 1); YG = YG * (1 - w) + Q * w
def lawn(s, t):
    a = min(max((s + 700) / GS, 0), ns - 1.0001); b = min(max((t + 320) / GS, 0), nt - 1.0001); i, j = int(a), int(b); u, v = a - i, b - j
    h00, h10, h01, h11 = YG[j, i], YG[j, i + 1], YG[j + 1, i], YG[j + 1, i + 1]
    return h00 + u * (h10 - h00) + v * (h11 - h10) if u >= v else h00 + v * (h01 - h00) + u * (h11 - h01)
# under the paving it stays under the paving: every triangle's corners, sides and middle
for rnd in range(6):
    bad = 0; worst = 0
    for q, m in tris:
        X = [(a[0] / 1000, a[1] / 1000) for a in q]; Y = [g.top(*x) for x in X]
        for w in ((1, 0, 0), (0, 1, 0), (0, 0, 1), (.5, .5, 0), (0, .5, .5), (.5, 0, .5), (.333, .333, .334), (.6, .2, .2), (.2, .6, .2), (.2, .2, .6)):
            s = sum(w[k] * X[k][0] for k in range(3)); t = sum(w[k] * X[k][1] for k in range(3)); y = sum(w[k] * Y[k] for k in range(3)); e = lawn(s, t) - (y - .035)
            if e > 0:
                bad += 1; worst = max(worst, e); i, j = int((s + 700) / GS), int((t + 320) / GS)
                for a, b in ((i, j), (i + 1, j), (i, j + 1), (i + 1, j + 1)): YG[b, a] -= e * .8
    say('lawn over the paving:', bad, 'places, worst %.3f m' % worst)
    if worst < .002: break
gap = [g.top(a[0] / 1000, a[1] / 1000) - lawn(a[0] / 1000, a[1] / 1000) for a, b, m in bank]
say('the paving\'s edge over the lawn, cm: median %.1f, 95 %% %.1f, worst %.1f' % tuple(100 * np.percentile(gap, q) for q in (50, 95, 100)))

# ==== paint =======================================================================
TH = defaultdict(list)
for n, (q, m) in enumerate(tris):
    xs = [a[0] / 1000 for a in q]; ys = [a[1] / 1000 for a in q]
    for i in range(int((min(xs)) // 10), int(max(xs) // 10) + 1):
        for j in range(int(min(ys) // 10), int(max(ys) // 10) + 1): TH[(i, j)].append(n)
def clip(P, a, b):
    out = []
    for i in range(len(P)):
        p, q = P[i - 1], P[i]; dp = (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]); dq = (b[0] - a[0]) * (q[1] - a[1]) - (b[1] - a[1]) * (q[0] - a[0])
        if (dp > 0) != (dq > 0): u = dp / (dp - dq); out.append((p[0] + (q[0] - p[0]) * u, p[1] + (q[1] - p[1]) * u))
        if dq > 0: out.append(q)
    return out
LIFT = .006; painted = 0
def paint(m, poly):
    """A convex polygon laid on the paving's own triangles."""
    global painted
    if arr.area2(poly) < 0: poly = poly[::-1]
    xs = [p[0] for p in poly]; ys = [p[1] for p in poly]; S = set()
    for i in range(int(min(xs) // 10), int(max(xs) // 10) + 1):
        for j in range(int(min(ys) // 10), int(max(ys) // 10) + 1): S.update(TH.get((i, j), ()))
    for n in S:
        q, _ = tris[n]; a, b, c = [(v[0] / 1000, v[1] / 1000) for v in q]; P = poly
        for u, v in ((a, b), (b, c), (c, a)):
            P = clip(P, u, v)
            if len(P) < 3: break
        if len(P) < 3 or abs(arr.area2(P)) < 2e-5: continue
        ya, yb, yc = g.top(*a), g.top(*b), g.top(*c); den = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
        def y(p):
            w1 = ((p[0] - a[0]) * (c[1] - a[1]) - (p[1] - a[1]) * (c[0] - a[0])) / den; w2 = ((b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])) / den
            return ya + (yb - ya) * w1 + (yc - ya) * w2
        pc = piece(LINE, *np.mean(P, 0)); nn = g.normal(*np.mean(P, 0)); I = [vert(pc, P3(p[0], p[1], y(p) + LIFT), nn, p) for p in P]
        for k in range(1, len(P) - 1): pc.idx[m] += [I[0], I[k], I[k + 1]]
        painted += 1
def line(m, a, b, w=.1):
    d = math.dist(a, b); u = ((b[0] - a[0]) / d, (b[1] - a[1]) / d); n = (-u[1] * w / 2, u[0] * w / 2)
    for k in range(max(1, int(d // 40 + 1))):
        q = max(1, int(d // 40 + 1)); p0 = (a[0] + u[0] * d * k / q, a[1] + u[1] * d * k / q); p1 = (a[0] + u[0] * d * (k + 1) / q, a[1] + u[1] * d * (k + 1) / q)
        paint(m, [(p0[0] + n[0], p0[1] + n[1]), (p1[0] + n[0], p1[1] + n[1]), (p1[0] - n[0], p1[1] - n[1]), (p0[0] - n[0], p0[1] - n[1])])
def path(m, P, w=.1):
    for a, b in zip(P, P[1:]): line(m, a, b, w)
SEG = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '7': 'abc', '8': 'abcdefg', '9': 'abfgcd'}
def digit(m, ch, s, t, h, fwd):
    """A block numeral, its foot at (s, t), read by a driver heading along fwd (a unit vector)."""
    r = (-fwd[1], fwd[0]); w = h * .5; k = h * .13      # (r: to the reader's right)
    P = {'a': (0, h, w, h), 'g': (0, h / 2, w, h / 2), 'd': (0, 0, w, 0), 'f': (0, h / 2, 0, h), 'e': (0, 0, 0, h / 2), 'b': (w, h / 2, w, h), 'c': (w, 0, w, h / 2)}
    for c in SEG[ch]:
        x0, y0, x1, y1 = P[c]; x0 -= w / 2; x1 -= w / 2
        if y0 == y1: x0 -= k / 2; x1 += k / 2
        line(m, (s + fwd[0] * y0 + r[0] * x0, t + fwd[1] * y0 + r[1] * x0), (s + fwd[0] * y1 + r[0] * x1, t + fwd[1] * y1 + r[1] * x1), k)
def arrow(m, s, t, fwd, h=3.):
    r = (-fwd[1], fwd[0]); at = lambda x, y: (s + fwd[0] * y + r[0] * x, t + fwd[1] * y + r[1] * x)
    line(m, at(0, 0), at(0, h * .62), .18); paint(m, [at(-.45, h * .6), at(0, h), at(.45, h * .6)])
Q = L.Q
for t in (-9.315, 9.315): line(YELLOW, (13.5, t), (1150, t), .15)
for t in (-17.95, -.65, .65, 17.95): line(WHITE, (0, t), (1150, t), .1)
for a, b in ((-17.9, -9.5), (-9.13, -.7), (.7, 9.13), (9.5, 17.9)):
    line(WHITE, (0, a), (0, b), .1); line(WHITE, (Q, a), (Q, b), .1)
    n = int((b - a) / .6); w = (b - a) / n
    for i in range(n):
        for j in (0, 1):
            if (i + j) % 2 == 0: paint(WHITE, rect(Q + .3 + j * .6, Q + .9 + j * .6, a + i * w, a + (i + 1) * w))
# the lines the cars wait in
for a, b in L.QUEUE:
    ts = [a + (b - a) * k / 12 for k in range(13)]
    for i in range(6): path(WHITE, [(L.row(i - .5, t), t) for t in ts], .1)
    for i in range(5):
        for t in (a + 3., b - 6.): digit(WHITE, str(i + 1), L.row(i, t), t, 1.8, (0, 1))
        for t in range(int(a) + 14, int(b) - 9, 24): arrow(WHITE, L.row(i, t), t, (0, 1))
    path(WHITE, [(L.row(-.5, b), b), (L.row(4.5, b), b)], .3)
# the drives: a double yellow middle, white edges
def drive(P, half):
    path(YELLOW, [(s, t - .1) for s, t in P], .1); path(YELLOW, [(s, t + .1) for s, t in P], .1)
    for k in (-half, half): path(WHITE, [(s, t + k) for s, t in P], .1)
drive([(-566, -153), (-205, -129), (-194, -128.4)], 6.4); drive([(-566, -10), (-207, -10)], 10.2)
drive([(-154, -11.5), (-117, -11.5)], 11.6)
for d in ((-573.5, -156.6),): path(WHITE, [(d[0], -159), (d[0], -153.6)], .5)
path(WHITE, [(-573.5, -20.4), (-573.5, -10.4)], .5)
# the pits: rows of 12 x 40 ft places on both sides of the lamp rows
for t0 in (-126., -190.):
    for sg in (-1, 1):
        for k in range(0, 158):
            s = 8 + k * 3.66
            if t0 + sg * 13.2 < -205 or (t0 == -126. and sg > 0 and s < 275): continue
            line(WHITE, (s, t0 + sg * 1.), (s, t0 + sg * 13.2), .1)
for k in range(0, 100): line(WHITE, (60 + k * 3.66, 92), (60 + k * 3.66, 104.2), .1)
say(painted, 'pieces of paint')

# ==== walls and things ============================================================
def surf(s, t): return g.top(s, t)
for name, t, spans in L.WALLS:
    for a, b in spans:
        w = .3 if name == 'centre' else .2; n = int((b - a) // 10) + 1; S = [a + (b - a) * i / n for i in range(n + 1)]
        for i, (s0, s1) in enumerate(zip(S, S[1:])):
            h0 = h1 = 1.05
            y00, y01 = surf(s0, t), surf(s1, t)
            for kind in (UP, UPCOL):
                at = ((s0 + s1) / 2, t)
                quad(kind, CAST, [(s0, t - w, y00 - .3), (s1, t - w, y01 - .3), (s1, t - w * .8, y01 + h1), (s0, t - w * .8, y00 + h0)], at=at)
                quad(kind, CAST, [(s1, t + w, y01 - .3), (s0, t + w, y00 - .3), (s0, t + w * .8, y00 + h0), (s1, t + w * .8, y01 + h1)], at=at)
                quad(kind, CAST, [(s0, t - w * .8, y00 + h0), (s1, t - w * .8, y01 + h1), (s1, t + w * .8, y01 + h1), (s0, t + w * .8, y00 + h0)], at=at)
                if i == 0: quad(kind, CAST, [(s0, t + w, y00 - .3), (s0, t - w, y00 - .3), (s0, t - w * .8, y00 + h0), (s0, t + w * .8, y00 + h0)], at=at)
                if i == n - 1: quad(kind, CAST, [(s1, t - w, y01 - .3), (s1, t + w, y01 - .3), (s1, t + w * .8, y01 + h1), (s1, t - w * .8, y01 + h1)], at=at)
def prism(poly, h, m, roof, bands=(), base=None):
    if arr.area2(poly) < 0: poly = poly[::-1]
    c = tuple(np.mean(poly, 0)); y0 = min(surf(*p) for p in poly); f = max(surf(*p) for p in poly)
    for kind in (UP, UPCOL): wall(kind, m, poly, y0 - .3, f + h, c); flat(kind, roof, poly, f + h, at=c)
    # a parapet's cap, and the glass a hand's breadth proud of the wall
    cap = g.grow(poly, .15); wall(UP, METAL, cap, f + h - .35, f + h + .12, c); ring(cap, poly, f + h + .12, c); flat(UP, METAL, cap, f + h - .35, down=True, at=c)
    for a, b in bands:
        q = g.grow(poly, .08); wall(UP, GLASS, q, f + a, f + b, c)
        for y in (a, b): e = g.grow(poly, .14); wall(UP, METAL, e, f + y - .07, f + y + .07, c); ring(e, poly, f + y + .07, c)
def ring(o, i, y, at):
    for k in range(len(o)):
        a, b, c, d = o[k], o[(k + 1) % len(o)], i[(k + 1) % len(o)], i[k]; quad(UP, METAL, [(a[0], a[1], y), (b[0], b[1], y), (c[0], c[1], y), (d[0], d[1], y)], at=at)
for name, P, h in L.BLD:
    if name.startswith('board'): continue
    B = {'tower': ((4.3, 6.3), (8.2, 10.4), (12.2, 14.9)), 'tower wing': ((4.3, 6.3), (8.2, 10.8)), 'suites': ((15.2, 17.6), (18.9, 21.3)), 'ticket hall': ((1.1, 2.6),), 'office': ((1.1, 2.4),), 'tech shed': ()}.get(name, ())
    if name == 'slip booth':
        prism(P, 2.7, SIDING, ROOF, ((1.05, 2.05),)); continue
    if name == 'tech shed':      # an open steel roof on posts
        y = max(surf(*p) for p in P); c = tuple(np.mean(P, 0)); q = g.grow(P, .8)
        flat(UP, ROOF, q, y + h, at=c); flat(UP, SIDING, q, y + h - .5, down=True, at=c); wall(UP, SIDING, q, y + h - .5, y + h, c)
        for s in np.linspace(-94, -65, 4):
            for t in np.linspace(-186, -149, 5):
                for kind in (UP, UPCOL): box(kind, METAL, s, t, surf(s, t) - .2, y + h - .5, .3, .3)
        continue
    prism(P, h, SIDING if name != 'suites' else CAST, ROOF, B)
def lerp(a, b, u): return a + (b - a) * u
def stand(S, F, K, rows, h, sg):
    """Bleachers: along S, their front at F, their back at K; sg: which way they rise in t."""
    r = (h - 1.2) / rows
    for (s0, s1), (f0, f1), (b0, b1) in zip(zip(S, S[1:]), zip(F, F[1:]), zip(K, K[1:])):
        n = max(1, round((s1 - s0) / 15.5))
        for q in range(n):
            u0, u1 = q / n, (q + 1) / n; a, b = lerp(s0, s1, u0), lerp(s0, s1, u1); fa, fb, ba, bb = lerp(f0, f1, u0), lerp(f0, f1, u1), lerp(b0, b1, u0), lerp(b0, b1, u1)
            ya, yb = surf(a, fa), surf(b, fb); at = ((a + b) / 2, (fa + ba) / 2); ga = (1.1 / (b - a))
            def T(u, k): return (lerp(a, b, u), lerp(lerp(fa, ba, k / rows), lerp(fb, bb, k / rows), u))
            def Y(u, k): return lerp(ya, yb, u) + 1.2 + k * r
            def face(m, u0, k0, y0, u1, k1, y1, up=0):
                p, q_ = T(u0, k0), T(u1, k0); p2, q2 = T(u0, k1), T(u1, k1)
                c = [(p[0], p[1], lerp(ya, yb, u0) + y0), (q_[0], q_[1], lerp(ya, yb, u1) + y0), (q2[0], q2[1], lerp(ya, yb, u1) + y1), (p2[0], p2[1], lerp(ya, yb, u0) + y1)]
                if sg < 0: c = [c[1], c[0], c[3], c[2]]
                quad(UP, m, c, at=at)
            face(CAST, 0, 0, -.3, 1, 0, 1.2)
            for k in range(rows):
                y = 1.2 + k * r
                face(CAST, 0, k, y, 1, k + 1, y)                       # the walk
                face(CAST, 0, k + 1, y, 1, k + 1, y + r)                # the riser
                m1 = k + .62; g0, g1 = ga * .5, 1 - ga * .5              # the bench, an aisle each side
                face(SEAT, g0, m1, y + .43, g1, k + .92, y + .43); face(SEAT, g0, m1, y + .36, g1, m1, y + .43); 
            for m, y0, y1 in ((SIDING, -.3, 1.2 + rows * r + 1.1),):
                p, q_ = T(0, rows), T(1, rows); c = [(q_[0], q_[1], surf(*q_) - .3), (p[0], p[1], surf(*p) - .3), (p[0], p[1], ya + y1), (q_[0], q_[1], yb + y1)]
                if sg < 0: c = [c[1], c[0], c[3], c[2]]
                quad(UP, m, c, at=at); quad(UPCOL, m, c, at=at)
                c = [(p[0], p[1], ya + y1 - 1.1), (q_[0], q_[1], yb + y1 - 1.1), (q_[0], q_[1], yb + y1), (p[0], p[1], ya + y1)]
                if sg < 0: c = [c[1], c[0], c[3], c[2]]
                quad(UP, m, c, at=at)
            # its solid: a front wall and a ramp
            p, q_, p2, q2 = T(0, 0), T(1, 0), T(0, rows), T(1, rows)
            for c in ([(p[0], p[1], ya - .3), (q_[0], q_[1], yb - .3), (q_[0], q_[1], yb + 1.2), (p[0], p[1], ya + 1.2)], [(p[0], p[1], ya + 1.2), (q_[0], q_[1], yb + 1.2), (q2[0], q2[1], yb + 1.2 + rows * r), (p2[0], p2[1], ya + 1.2 + rows * r)]):
                if sg < 0: c = [c[1], c[0], c[3], c[2]]
                quad(UPCOL, CAST, c, at=at)
    # the two ends
    for s, f, k, left in ((S[0], F[0], K[0], True), (S[-1], F[-1], K[-1], False)):
        y = surf(s, f)
        for i in range(rows):
            a, b = lerp(f, k, i / rows), lerp(f, k, (i + 1) / rows); yy = y + 1.2 + i * r + .9
            c = [(s, a, min(surf(s, a), y) - .3), (s, b, min(surf(s, b), y) - .3), (s, b, yy + r), (s, a, yy)]
            if (sg > 0) == left: c = [c[1], c[0], c[3], c[2]]
            for z in ((UP, UPCOL)): quad(z, SIDING, c, at=((S[0] + 20) if left else S[-1] - 20, f))
            quad(UP, SIDING, [c[1], c[0], c[3], c[2]], at=((S[0] + 20) if left else S[-1] - 20, f))
stand((-27, 52, 241), (-34.5, -42, -42), (-70, -78, -78), 34, 14.5, -1)
stand((-26, 51, 241), (34.5, 41.8, 41.8), (59.5, 67, 67), 21, 9.5, 1)
say('stands and buildings')
# score boards, facing the start
for t in (-28., 26.):
    y = surf(412.5, t); 
    for u in (-3., 3.):
        for kind in (UP, UPCOL): box(kind, METAL, 413.2, t + u, y - .3, y + 10.6, .35, .35)
    P = rect(412.55, 413., t - 4, t + 4); wall(UP, BLACK, P, y + 5.2, y + 11, (413, t)); flat(UP, BLACK, P, y + 11, at=(413, t)); flat(UP, BLACK, P, y + 5.2, down=True, at=(413, t))
# the tree of each pair of lanes: post and lamp housings (the lamps themselves: DragTree, step 2)
for t in (-9.3, 9.3):
    y = surf(12.2, t); box(UP, BLACK, 12.2, t, y - .1, y + 2.75, .16, .16); box(UP, METAL, 12.2, t, y - .1, y + .25, .5, .5)
    for u in (-.24, .24): box(UP, BLACK, 12.2, t + u, y + .75, y + 2.7, .22, .3)
# timing blocks at 60, 330, 660, 1000 and 1320 ft
for f in (60, 330, 660, 1000, 1320):
    for t in (-18.05, -9.3, -.62, .62, 9.3, 18.05): y = surf(f * .3048, t); box(UP, ORANGE, f * .3048, t, y - .02, y + .3, .3, .18)
# the net past the sand
for t in np.linspace(-16.5, 13.5, 7): y = surf(1229, t); box(UP, METAL, 1229.3, t, y - .5, y + 4., .2, .2)
for k in range(9):
    y = surf(1229, 0) + .3 + k * .45; P = rect(1229.05, 1229.13, -16.5, 13.5); wall(UP, BLACK, P, y, y + .06, (1225, 0))
yy = surf(1229, 0); quad(UPCOL, BLACK, [(1229, 14, yy - 1), (1229, -17, yy - 1), (1229, -17, yy + 4), (1229, 14, yy + 4)][::1], at=(1225, 0)); quad(UPCOL, BLACK, [(1229, -17, yy - 1), (1229, 14, yy - 1), (1229, 14, yy + 4), (1229, -17, yy + 4)], at=(1225, 0))
# lamp masts
lamps = []; boxes = []
for s, t in L.MAST:
    y = surf(s, t) if in_paving(s, t) else lawn(s, t); at = (s, t); hh = 20.
    pit = t < -100; aims = [(0, -1), (0, 1)] if pit else [(0, 1 if t < 0 else -1)]
    N = 6; ring0 = [(s + .24 * math.cos(2 * math.pi * k / N), t + .24 * math.sin(2 * math.pi * k / N)) for k in range(N)]; ring1 = [(s + .11 * math.cos(2 * math.pi * k / N), t + .11 * math.sin(2 * math.pi * k / N)) for k in range(N)]
    for k in range(N):
        a, b, c, d = ring0[k], ring0[(k + 1) % N], ring1[(k + 1) % N], ring1[k]; quad(UP, METAL, [(a[0], a[1], y - .3), (b[0], b[1], y - .3), (c[0], c[1], y + hh), (d[0], d[1], y + hh)], at=at)
    box(UP, CAST, s, t, y - .4, y + .7, .75, .75)
    box(UP, METAL, s, t, y + hh - .1, y + hh + .05, 3.4, .14)
    for ax, ay in aims:
        for u in (-1.45, -.5, .5, 1.45):
            c = (s + u, t + ay * .35); P = [(c[0] - .3, c[1] - .2), (c[0] + .3, c[1] - .2), (c[0] + .3, c[1] + .2), (c[0] - .3, c[1] + .2)]
            wall(UP, METAL, P, y + hh - .45, y + hh + .15, at); flat(UP, METAL, P, y + hh + .15, at=at); flat(UP, LENS, P, y + hh - .45, down=True, at=at)
        lamps.append((s, t + ay * .35, y + hh - .5, ax, ay))
    boxes.append((s, t, y + 1.2, .6, 3.2, .6))
for t in (-9.3, 9.3): boxes.append((12.2, t, surf(12.2, t) + 1.3, .35, 2.8, .5))
say(len(L.MAST), 'masts,', len(lamps), 'lamp heads')

# ==== the file ====================================================================
TILES = sorted({(int(x // 256), int(z // 256)) for j in range(nt) for i in range(ns) if DG[j, i] < 34 for x, z in [g.city(-700 + i * GS, -320 + j * GS)]})
b = bytearray(); w = lambda f, *a: b.extend(struct.pack('<' + f, *a))
w('4si', b'DRAG', 1); w('dddd', g.X0, g.Z0, *g.D)
w('iifff', ns, nt, -700., -320., GS); ymin = float(min(YG.min(), g.G.min())); w('f', ymin)
b += np.clip(np.rint((YG - ymin) * 500), 0, 65535).astype('<u2').tobytes(); b += np.clip(np.rint((DG + 20) * 4), 0, 255).astype('u1').tobytes()
GG = np.array([[g._pl(g.G, -700 + i * GS, -320 + j * GS) for i in range(ns)] for j in range(nt)]); b += np.clip(np.rint((GG - ymin) * 500), 0, 65535).astype('<u2').tobytes()
w('ff', -582.563, .00499)                               # the boulevard's edge: s = a + b t
w('i', len(L.POLES))
for a in L.POLES: w('ffff', *a)
w('i', len(TILES))
for a, c in TILES: w('ii', a, c)
LIST = sorted(k for k in pieces if pieces[k].v); w('i', len(LIST)); tot = defaultdict(lambda: [0, 0, 0])
for k in LIST:
    p = pieces[k]; V = np.array(p.v); o = np.round((V.min(0) + V.max(0)) / 2); V = (V - o).astype('<f4')
    n = np.array(p.n); n8 = np.zeros((len(n), 4), 'i1'); n8[:, :3] = np.clip(np.rint(n * 127), -127, 127)
    subs = sorted(p.idx); I = np.concatenate([p.idx[m] for m in subs]).astype('<i4')
    w('Bfff', k[0], *o); w('i', len(V)); b += V.tobytes(); b += n8.tobytes(); b += np.array(p.uv).astype('<f4').tobytes(); w('i', len(subs))
    for m in subs: w('Bi', m, len(p.idx[m]))
    b += I.tobytes(); c = tot[k[0]]; c[0] += 1; c[1] += len(V); c[2] += len(I) // 3
w('i', len(lamps))
for a in lamps: w('fffff', *a)
w('i', len(boxes))
for a in boxes: w('ffffff', *a)
WAYS = {**L.WAY, **{'map ' + k: P for k, P in L.MAP.items()}}
w('i', len(WAYS))
for name, P in WAYS.items():
    e = name.encode(); w('B', len(e)); b.extend(e); w('i', len(P))
    for s, t in P: w('fff', s, t, surf(s, t) if s > g.road_edge(t) else g.road_y(t))
os.makedirs(os.path.dirname(os.path.abspath(OUT)), exist_ok=True); open(OUT, 'wb').write(b)
for k in sorted(tot): print('  kind', k, 'pieces %d, vertices %d, triangles %d' % tuple(tot[k]))
say(len(TILES), 'tiles touched', TILES); say(round(len(b) / 1024), 'KB', OUT)

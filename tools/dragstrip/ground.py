"""The strip's frame, its design surface, and the pavement's outline."""
import math, os, sys
import numpy as np
import layout as L, arr
HERE = os.path.dirname(os.path.abspath(__file__))
# strip frame: s metres down the track from the start line, t metres to the right; city map metres x, z
HEAD = 60.896
_h = math.radians(HEAD); D = (math.sin(_h), math.cos(_h)); R = (D[1], -D[0])
X0 = 11935.351372806383 + D[0] * .4 - R[0] * .06; Z0 = 19614.225465614163 + D[1] * .4 - R[1] * .06
def city(s, t): return X0 + D[0] * s + R[0] * t, Z0 + D[1] * s + R[1] * t
S0, S1, T0, T1, ST = -700, 1300, -320, 220, 10
_d = np.load(os.path.join(HERE, 'site_ground.npz')); H = _d['H'].astype(float); G = _d['G'].astype(float); EDGE = _d['E']
def road_edge(t): return -582.563 + .00499 * t      # the boulevard's edge toward the site
def road_y(t): return float(np.interp(t, EDGE[:, 0], EDGE[:, 2]))
def _pl(A, s, t):
    a = min(max((s - S0) / ST, 0), A.shape[1] - 1.0001); b = min(max((t - T0) / ST, 0), A.shape[0] - 1.0001)
    i, j = int(a), int(b); u, v = a - i, b - j
    h00, h10, h01, h11 = A[j, i], A[j, i + 1], A[j + 1, i], A[j + 1, i + 1]
    return h00 + u * (h10 - h00) + v * (h11 - h10) if u >= v else h00 + v * (h01 - h00) + u * (h11 - h01)
def _bi(A, s, t):
    a = min(max((s - S0) / ST, 0), A.shape[1] - 1.0001); b = min(max((t - T0) / ST, 0), A.shape[0] - 1.0001)
    i, j = int(a), int(b); u, v = a - i, b - j
    return (A[j, i] * (1 - u) + A[j, i + 1] * u) * (1 - v) + (A[j + 1, i] * (1 - u) + A[j + 1, i + 1] * u) * v
def sm(a, b, x):
    u = min(max((x - a) / (b - a), 0), 1); return u * u * (3 - 2 * u)
def top(s, t):
    """The pavement's height."""
    y = _pl(H, s, t); d = s - road_edge(t)
    if d < 14: w = sm(0, 14, d); y = (road_y(t) - .004) * (1 - w) + y * w
    return y
def normal(s, t, f=None, e=5.):
    f = f or top
    gs = (f(s + e, t) - f(s - e, t)) / (2 * e); gt = (f(s, t + e) - f(s, t - e)) / (2 * e)
    n = np.array([-(gs * D[0] + gt * R[0]), 1., -(gs * D[1] + gt * R[1])]); return n / np.linalg.norm(n)

# ---- the outline -------------------------------------------------------------
IN = .4   # the drives run on this far inside the boulevard's slab
def mouth(tl, tr, r, s1, tl1, tr1):
    P = []; n = 8
    e = road_edge(tl - r); P.append((e - IN, tl - r))
    for k in range(n + 1):
        a = math.pi / 2 * k / n; P.append((road_edge(tl) + r - r * math.cos(a), tl - r + r * math.sin(a)))
    P += [(s1, tl1), (s1, tr1)]
    for k in range(n, -1, -1):
        a = math.pi / 2 * k / n; P.append((road_edge(tr) + r - r * math.cos(a), tr + r - r * math.sin(a)))
    P.append((road_edge(tr + r) - IN, tr + r)); return P
def circle(s, t, r, n=48): return [(s + r * math.cos(2 * math.pi * k / n), t + r * math.sin(2 * math.pi * k / n)) for k in range(n)]
def grow(P, m):
    """A convex-ish polygon pushed out by m."""
    if arr.area2(P) < 0: P = P[::-1]
    out = []; n = len(P)
    for i in range(n):
        a, b, c = P[i - 1], P[i], P[(i + 1) % n]
        u = (b[0] - a[0], b[1] - a[1]); v = (c[0] - b[0], c[1] - b[1]); lu, lv = math.hypot(*u), math.hypot(*v)
        n1 = (u[1] / lu, -u[0] / lu); n2 = (v[1] / lv, -v[0] / lv); k = max(1 + n1[0] * n2[0] + n1[1] * n2[1], .4)
        out.append((b[0] + m * (n1[0] + n2[0]) / k, b[1] + m * (n1[1] + n2[1]) / k))
    return out
def paved():
    out = []
    for kind, P in L.PAVE:
        if kind == 'road' and P[0][0] < -600: continue                    # the boulevard itself
        if kind == 'road' and P[0] == (-582, -164): P = P[1:-1]           # its mouth is drawn below
        if kind == 'road' and P[0] == (-581, -29): P = P[1:-1]
        out.append(P)
    out += [mouth(-160, -146, 10, -555, -159.7, -145.8), mouth(-21, 1, 11, -555, -21, 1), circle(L.ROUND[0], L.ROUND[1], L.ROUND[2])]
    out += [grow(P, 1.2) for name, P, h in L.BLD if not name.startswith(('board', 'slip'))] + [grow(P, 1.0) for name, P, h in L.STAND]
    return out + list(L.PAD)
ISLAND = circle(L.ROUND[0], L.ROUND[1], L.ROUND[3])
def round_loop(P, R=6.):
    out = []; n = len(P)
    for i in range(n):
        a, b, c = P[i - 1], P[i], P[(i + 1) % n]
        u = (a[0] - b[0], a[1] - b[1]); v = (c[0] - b[0], c[1] - b[1]); lu, lv = math.hypot(*u), math.hypot(*v)
        ang = math.pi - math.acos(max(-1, min(1, (u[0] * v[0] + u[1] * v[1]) / (lu * lv))))
        if ang < math.radians(7) or b[0] < -570 or (abs(b[1]) < 19 and b[0] > 1100): out.append(b); continue
        k = min(R * math.tan(ang / 2), .45 * lu, .45 * lv)
        p = (b[0] + u[0] / lu * k, b[1] + u[1] / lu * k); q = (b[0] + v[0] / lv * k, b[1] + v[1] / lv * k); m = max(2, int(math.degrees(ang) / 12))
        out += [((1 - x) ** 2 * p[0] + 2 * x * (1 - x) * b[0] + x * x * q[0], (1 - x) ** 2 * p[1] + 2 * x * (1 - x) * b[1] + x * x * q[1]) for x in [k2 / m for k2 in range(m + 1)]]
    return out
def outline():
    """The paved area's outline: loops, the paving on their left (holes run the other way)."""
    P = paved(); A = arr.Arrangement([q for p in P for q in arr.segs_of(p)] + arr.segs_of(ISLAND) +
        [((x, -240), (x, 120)) for x in range(-605, 1200, 10)] + [((-605, y), (1195, y)) for y in range(-235, 120, 10)])   # (cross lines: every loop hangs on the rest)
    edge = {}
    for f in A.faces:
        T = arr.ears(f)
        if not T: continue
        x, y = arr.point_in(f, T)
        inn = any(arr.inside(p, x, y) for p in P) and not arr.inside(ISLAND, x, y)
        if not inn: continue
        for i in range(len(f)): edge[(f[i - 1], f[i])] = 1
    B = {}
    for a, b in edge:
        if (b, a) not in edge: B.setdefault(a, []).append(b)
    loops = []
    while B:
        a = next(iter(B)); lp = []; p = a; prev = None
        while True:
            Q = B[p]
            if len(Q) > 1 and prev is not None:      # two corners meet in a point: turn hard left, the loops part there
                d0 = math.atan2(p[1] - prev[1], p[0] - prev[0]); Q.sort(key=lambda q: -((math.atan2(q[1] - p[1], q[0] - p[0]) - d0 + math.pi) % (2 * math.pi)))
            q = Q.pop(0)
            if not Q: del B[p]
            lp.append(p); prev, p = p, q
            if p == a: break
        loops.append([(x / arr.K, y / arr.K) for x, y in lp])
    out = []
    for lp in loops:
        # straight runs to one side, slivers away
        c = [b for i, b in enumerate(lp) for a, d in [(lp[i - 1], lp[(i + 1) % len(lp)])] if abs((b[0] - a[0]) * (d[1] - a[1]) - (b[1] - a[1]) * (d[0] - a[0])) > .002 * math.hypot(d[0] - a[0], d[1] - a[1])]
        if len(c) > 2 and abs(arr.area2(c)) / 2 > 12: out.append(round_loop(c))
    return out

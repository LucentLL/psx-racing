"""A planar arrangement: segments in, faces out (triangulated, every vertex shared: no T-joint, so no crack).
Coordinates are whole millimetres inside. numpy only."""
import math
from collections import defaultdict

K = 1000.0          # units per metre
CELL = 10000        # hash cell, units


def _cells(a, b):
    x0, x1 = sorted((a[0], b[0])); y0, y1 = sorted((a[1], b[1]))
    cx0, cx1, cy0, cy1 = (x0 - 3) // CELL, (x1 + 3) // CELL, (y0 - 3) // CELL, (y1 + 3) // CELL
    if cx0 == cx1 or cy0 == cy1:
        return [(i, j) for i in range(cx0, cx1 + 1) for j in range(cy0, cy1 + 1)]
    out = []
    dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy)
    for i in range(cx0, cx1 + 1):
        for j in range(cy0, cy1 + 1):
            cx, cy = (i + .5) * CELL, (j + .5) * CELL
            if abs((cx - a[0]) * dy - (cy - a[1]) * dx) / L <= CELL * .7072 + 5: out.append((i, j))
    return out


class Arrangement:
    def __init__(s, segs):
        """segs: [((x,y),(x,y))] in metres."""
        S = []
        seen = set()
        for a, b in segs:
            a = (round(a[0] * K), round(a[1] * K)); b = (round(b[0] * K), round(b[1] * K))
            if a == b or (a, b) in seen or (b, a) in seen: continue
            seen.add((a, b)); S.append((a, b))
        cut = [{a, b} for a, b in S]
        H = defaultdict(list)
        for i, (a, b) in enumerate(S):
            for c in _cells(a, b): H[c].append(i)
        done = set()
        for c, L in H.items():
            for p in range(len(L)):
                for q in range(p + 1, len(L)):
                    i, j = L[p], L[q]
                    if (i, j) in done: continue
                    done.add((i, j))
                    a, b = S[i]; u, v = S[j]
                    r = (b[0] - a[0], b[1] - a[1]); w = (v[0] - u[0], v[1] - u[1])
                    d = r[0] * w[1] - r[1] * w[0]
                    if d == 0: continue
                    e = (u[0] - a[0], u[1] - a[1])
                    k = (e[0] * w[1] - e[1] * w[0]) / d; m = (e[0] * r[1] - e[1] * r[0]) / d
                    if -1e-9 <= k <= 1 + 1e-9 and -1e-9 <= m <= 1 + 1e-9:
                        # an end that lies on the other segment keeps its own place
                        P = None
                        for z in (a, b, u, v):
                            if abs(a[0] + k * r[0] - z[0]) < 2.5 and abs(a[1] + k * r[1] - z[1]) < 2.5: P = z; break
                        if P is None: P = (round(a[0] + k * r[0]), round(a[1] + k * r[1]))
                        cut[i].add(P); cut[j].add(P)
        # a vertex within 2.5 mm of a segment is on it
        for _ in range(2):
            V = defaultdict(set)
            for C in cut:
                for p in C: V[(p[0] // CELL, p[1] // CELL)].add(p)
            for i, (a, b) in enumerate(S):
                dx, dy = b[0] - a[0], b[1] - a[1]; L2 = dx * dx + dy * dy; L1 = math.sqrt(L2)
                for c in _cells(a, b):
                    for p in V.get(c, ()):
                        if p in cut[i]: continue
                        k = ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / L2
                        if 0 < k < 1 and abs((p[0] - a[0]) * dy - (p[1] - a[1]) * dx) / L1 < 2.5: cut[i].add(p)
        nb = defaultdict(set)
        for i, (a, b) in enumerate(S):
            dx, dy = b[0] - a[0], b[1] - a[1]
            P = sorted(cut[i], key=lambda p: (p[0] - a[0]) * dx + (p[1] - a[1]) * dy)
            for p, q in zip(P, P[1:]):
                if p != q: nb[p].add(q); nb[q].add(p)
        # loose ends bound nothing
        todo = [p for p in nb if len(nb[p]) == 1]
        while todo:
            p = todo.pop()
            for q in list(nb[p]):
                nb[q].discard(p)
                if len(nb[q]) == 1: todo.append(q)
            nb[p] = set()
        s.nb = nb
        order = {p: sorted(Q, key=lambda q: math.atan2(q[1] - p[1], q[0] - p[0])) for p, Q in nb.items() if Q}
        at = {p: {q: i for i, q in enumerate(Q)} for p, Q in order.items()}
        used = set(); s.faces = []; s.outer = []
        for p in order:
            for q in order[p]:
                if (p, q) in used: continue
                loop = []; u, v = p, q
                while (u, v) not in used:
                    used.add((u, v)); loop.append(u)
                    Q = order[v]; w = Q[(at[v][u] - 1) % len(Q)]
                    u, v = v, w
                A = area2(loop)
                (s.faces if A > 0 else s.outer).append(loop)


def area2(P):
    return sum(P[i - 1][0] * P[i][1] - P[i][0] * P[i - 1][1] for i in range(len(P)))


def _cr(a, b, c): return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])


def ears(P):
    """Triangles (index triples into P) of a simple loop, counterclockwise; points on a straight side allowed."""
    I = list(range(len(P))); T = []
    while len(I) > 3:
        best = None
        n = len(I)
        for k in range(n):
            a, b, c = P[I[k - 1]], P[I[k]], P[I[(k + 1) % n]]
            A = _cr(a, b, c)
            if A <= 0: continue
            bad = False
            for m in I:
                p = P[m]
                if p in (a, b, c): continue
                if _cr(a, b, p) >= 0 and _cr(b, c, p) >= 0 and _cr(c, a, p) >= 0: bad = True; break
            if bad: continue
            e = max((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2, (c[0] - b[0]) ** 2 + (c[1] - b[1]) ** 2, (a[0] - c[0]) ** 2 + (a[1] - c[1]) ** 2)
            q = A / e
            if best is None or q > best[0]: best = (q, k)
        if best is None: break       # (what is left is a line)
        k = best[1]; T.append((I[k - 1], I[k], I[(k + 1) % n])); del I[k]
    if len(I) == 3 and _cr(P[I[0]], P[I[1]], P[I[2]]) > 0: T.append(tuple(I))
    return T


def inside(P, x, y):
    c = False; j = len(P) - 1
    for i in range(len(P)):
        xi, yi = P[i]; xj, yj = P[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi: c = not c
        j = i
    return c


def segs_of(P): return [(P[i], P[(i + 1) % len(P)]) for i in range(len(P))]


def point_in(loop, T):
    """A point well inside a face (metres): the middle of its best triangle."""
    b = max(T, key=lambda t: _cr(loop[t[0]], loop[t[1]], loop[t[2]]))
    return tuple(sum(loop[i][k] for i in b) / 3 / K for k in (0, 1))

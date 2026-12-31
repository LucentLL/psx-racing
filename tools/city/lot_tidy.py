# ROADSALL 12-23: the surveyed car parks' outlines made fit to be built.
#
#   py -3 tools\city\lot_tidy.py <in charlotte_lotplan.bytes> <out charlotte_lotplan.bytes> <lotways.txt> [<list.tsv>]
#
# The county's outline is true, and two things in it read as faults from the road (the owner's slides 19 and 20, n7842):
#   STEPS   a lot's edge that runs in small right-angle steps (bays set one behind the other along a bank, a digitiser's
#           corners): a run of edges under 6.5 m with five or more changes between a left and a right corner, nearly every
#           corner a change (a row of bays or short drives turns twice the same way each time: it stays). The run is drawn
#           with the fewest straight lines that stay within 2.5 m of it, where that makes no sharp corner.
#   BLIND   a drive up to 9 m wide that leaves a lot, comes within 14 m of a road and stops there: no mouth the game
#           builds (most often because it lies in a junction), no other paving, no building at its end. It read as a road
#           with a kerb round its end. It is cut off at the lot. A dead end inside a property stays.
# lotways.txt is the game's own answer to what a lot can lead to (CityRefSpots.RunRoadsAll, PSX_RA_PHASES=lotways, with
# this plan and the lane plan in place): mouths as built, the map's own lots, buildings, the roads' pavement.
# Everything else in the plan stays as it is, byte for byte. The plan holds county outlines: bake only, never in the repo.
import math, os, struct, sys
from collections import defaultdict

import numpy as np
import shapely
from shapely.geometry import Polygon, Point, LineString
from shapely.geometry.polygon import orient

SHORT, CORNER, CHANGES, SHARE, TOL = 6.5, 45.0, 5, 0.62, 2.5
ARM_W, ARM_L, REACH, ROAD = 9.0, 9.0, 2.0, 14.0


class Trims(list):
    """the trims, and behind them what soft_lots.py wrote ("FILL"): carried along, so that no writer loses it (12-30: one did, for the whole city)"""
    tail = b""


def read(path):
    d = open(path, "rb").read(); p = 0

    def u(f):
        nonlocal p
        v = struct.unpack_from("<" + f, d, p); p += struct.calcsize("<" + f); return v

    def rings(n):
        R = []
        for _ in range(n):
            nonlocal p
            c, = u("H"); R.append(np.frombuffer(d, "<f4", 2 * c, p).reshape(-1, 2).astype(float)); p += 8 * c
        return R
    if d[:4] != b"PLOT":
        raise SystemExit("not a lot plan: " + path)
    p = 4; u("ii"); _, _, _, gw, gh = u("fiiii"); p += (gw * gh + 7) // 8; head = d[:p]
    polys = []
    for _ in range(u("i")[0]):
        k, nr = u("BH"); R = rings(nr); a = p; n, = u("B"); p += 17 * n; polys.append([k, R, d[a:p]])
    a = p; mouths = [list(u("iifbffffB")) for _ in range(u("i")[0])]
    trims = Trims()
    for _ in range(u("i")[0]):
        li, n = u("iH"); P = []
        for _ in range(n):
            nr, = u("H"); P.append(rings(nr))
        trims.append([li, P])
    a = p
    if d[p:p + 4] == b"FILL":
        p += 4
        for _ in range(u("i")[0]):
            rings(u("BH")[1])
    trims.tail = d[a:p]
    if p != len(d):
        raise SystemExit("read %d of %d bytes" % (p, len(d)))
    return head, polys, mouths, trims


def write(path, head, polys, mouths, trims):
    o = bytearray(head)

    def rings(R):
        for c in R:
            o.extend(struct.pack("<H", len(c))); o.extend(np.asarray(c).astype("<f4").tobytes())
    o += struct.pack("<i", len(polys))
    for k, R, runs in polys:
        o += struct.pack("<BH", k, len(R)); rings(R); o += runs
    o += struct.pack("<i", len(mouths))
    for m in mouths:
        o += struct.pack("<iifbffffB", *m)
    o += struct.pack("<i", len(trims))
    for li, P in trims:
        o += struct.pack("<iH", li, len(P))
        for R in P:
            o += struct.pack("<H", len(R)); rings(R)
    if not isinstance(trims, Trims):
        raise SystemExit("write the trims that read() gave: the fill pieces behind them would be lost")
    o += trims.tail
    open(path, "wb").write(o); return len(o)


def dp(P, tol):
    if len(P) < 3:
        return P
    a, b = P[0], P[-1]; d = b - a; l = math.hypot(*d); q = P[1:-1] - a
    t = np.clip(q @ d / (l * l), 0, 1) if l > 1e-6 else np.zeros(len(q)); h = np.hypot(*(q - t[:, None] * d).T); i = int(np.argmax(h))
    return np.vstack([dp(P[:i + 2], tol)[:-1], dp(P[i + 1:], tol)]) if h[i] > tol else np.array([a, b])


def step_runs(C):
    """[(first vertex, number of edges)] of the runs of small right-angle steps of an open ring."""
    n = len(C); E = np.roll(C, -1, 0) - C; L = np.hypot(E[:, 0], E[:, 1]); A = np.degrees(np.arctan2(E[:, 1], E[:, 0]))
    T = (A - np.roll(A, 1) + 180.0) % 360.0 - 180.0   # the turn at vertex i
    short = L < SHORT
    if n < 6 or not short.any():
        return []
    s0 = 0 if short.all() else int(np.argmin(short)) + 1; out, i = [], 0
    while i < n:
        if not short[(s0 + i) % n]:
            i += 1; continue
        j = i
        while j < n and short[(s0 + j) % n]:
            j += 1
        sg = [(k, 1 if T[(s0 + k) % n] > 0 else -1) for k in range(i, j + 1) if CORNER <= abs(T[(s0 + k) % n]) <= 150.0]
        # the longest stretch whose changes follow each other without three corners of one sign (a comb of islands has them in twos)
        best = None; a = 0
        for b in range(1, len(sg) + 1):
            if b == len(sg) or (b >= 2 and b - a >= 2 and sg[b][1] == sg[b - 1][1] == sg[b - 2][1]) or (b < len(sg) and sg[b][0] - sg[b - 1][0] > 3):
                ch = sum(sg[q][1] != sg[q - 1][1] for q in range(a + 1, b))
                if ch >= CHANGES and ch >= SHARE * (b - 1 - a) and (best is None or ch > best[0]):
                    best = (ch, sg[a][0], sg[b - 1][0])
                a = b
        if best:
            k0, k1 = max(i, best[1] - 1), min(j, best[2] + 1); out.append(((s0 + k0) % n, k1 - k0))
        i = j + 1
    return out


def sharp(C):
    E = np.roll(C, -1, 0) - C; A = np.degrees(np.arctan2(E[:, 1], E[:, 0])); return int((np.abs((A - np.roll(A, 1) + 180.0) % 360.0 - 180.0) > 125.0).sum())


def straighten(C, hold):
    """The ring with its step runs drawn straight, and where; vertices in `hold` (a shape round the mouths) stay."""
    runs = step_runs(C)
    if not runs:
        return C, [], 0.0
    n = len(C); keep = np.ones(n, bool); at = []
    for a, m in runs:
        idx = [(a + k) % n for k in range(min(m, n - 1) + 1)]; cut = [0] + [k for k in range(1, len(idx) - 1) if hold is not None and hold.contains(Point(C[idx[k]]))] + [len(idx) - 1]; any_ = False
        for p, q in zip(cut, cut[1:]):
            if q - p < 2:
                continue
            P = C[idx[p:q + 1]]; D = dp(P, TOL); s = {tuple(v) for v in D}
            for k in range(p + 1, q):
                if tuple(C[idx[k]]) not in s:
                    keep[idx[k]] = False; any_ = True
        if any_:
            at.append(C[idx])
    N = C[keep]
    if len(N) < 3 or not Polygon(N).is_valid or sharp(N) > sharp(C) or shapely.hausdorff_distance(shapely.LinearRing(N), shapely.LinearRing(C)) < 1.2:
        return C, [], 0.0
    return N, at, abs(Polygon(N).area - Polygon(C).area)


def flat(g):
    """The areas of a shape, valid; no lines or points."""
    g = g if g.is_valid else shapely.make_valid(g); P = [q for q in (g.geoms if hasattr(g, "geoms") else [g]) if q.geom_type in ("Polygon", "MultiPolygon") and q.area > 0]
    return P[0] if len(P) == 1 else shapely.union_all(P) if P else Polygon()


def shape(R):
    return flat(Polygon(R[0], [r for r in R[1:] if len(r) >= 3]))


def main():
    src, dst, ways = sys.argv[1:4]; tsv = sys.argv[4] if len(sys.argv) > 4 else None
    head, polys, mouths, trims = read(src); log = []
    quads = defaultdict(list); lots, roads, houses = [], [], []
    trimmed = {t[0] for t in trims}
    for l in open(ways, encoding="utf-8"):
        w = l.split(); P = [tuple(map(float, q.split(","))) for q in w[3:] if q[0] in "-0123456789" and "," in q]
        if w[0] == "M":
            P = [tuple(map(float, q.split(","))) for q in w[4:]]
            if w[3] == "1":
                quads[int(w[2])].append(Polygon(P))
        elif len(P) >= 3:
            g = flat(Polygon(P))
            (lots if w[0] == "L" else roads if w[0] == "R" else houses).append(g)
    allm = [q for v in quads.values() for q in v]
    # ---- 1. steps
    n1 = n2 = 0; moved = 0.0; zones = []
    for i, (k, R, runs) in enumerate(polys):
        if k != 1:
            continue
        hold = shapely.union_all([q.buffer(3.0) for q in quads[i]]) if quads.get(i) else None
        for j in range(len(R)):
            N, at, a = straighten(R[j], hold)
            if not at:
                continue
            Q = [N if q == j else R[q] for q in range(len(R))]
            if Polygon(R[0], [r for r in R[1:] if len(r) >= 3]).is_valid and not Polygon(Q[0], [r for r in Q[1:] if len(r) >= 3]).is_valid:
                continue
            R[j] = N; n1 += 1; moved += a; zones += [(i, shapely.MultiPoint(q).convex_hull.buffer(3.0)) for q in at]; c = at[0].mean(0); log.append(("steps", i, c[0], c[1], len(at), a))
    # the map's own lots end 1 m outside the survey: along a run drawn straight they end 1 m outside the straight line
    zt = shapely.STRtree([z for _, z in zones])
    for t in trims:
        P = []
        for R in t[1]:
            g = flat(Polygon(R[0], [r for r in R[1:] if len(r) >= 3])); hit = [int(q) for q in zt.query(g, predicate="intersects")]
            for q in hit:
                i, z = zones[q]; g = flat(shapely.union(flat(shapely.difference(g, z, grid_size=0.001)), flat(shapely.intersection(flat(shapely.intersection(g, z, grid_size=0.001)), shape(polys[i][1]).buffer(1.0, join_style="mitre"), grid_size=0.001)), grid_size=0.001))
            if hit:
                n2 += 1
                for h in (g.geoms if hasattr(g, "geoms") else [g]):
                    if h.area >= 20.0:
                        h = orient(h.simplify(0.15, preserve_topology=True), 1.0); P.append([np.array(h.exterior.coords)[:-1]] + [np.array(q.coords)[:-1] for q in h.interiors])
                continue
            N, at, a = straighten(R[0], None)
            if at:
                R[0] = N; n2 += 1; moved += a; c = at[0].mean(0); log.append(("steps-maplot", t[0], c[0], c[1], len(at), a))
            P.append(R)
        if P:
            t[1] = P
    # ---- 2. blind arms
    G = [shape(R) if k == 1 else None for k, R, _ in polys]
    others = [g for g in G if g is not None]; own = [i for i, g in enumerate(G) if g is not None]
    drv = [shape(R) for k, R, _ in polys if k != 1]
    tp, tl, tr, th, tm, td = (shapely.STRtree(x) for x in (others, lots, roads, houses, allm, drv))
    arms = 0; am2 = 0.0

    def meets(g, me):
        if len(tm.query(g, predicate="dwithin", distance=0.5)) or len(tr.query(g, predicate="dwithin", distance=1.0)):
            return True
        if len(tl.query(g, predicate="dwithin", distance=REACH)) or len(td.query(g, predicate="dwithin", distance=REACH)) or len(th.query(g, predicate="dwithin", distance=4.0)):
            return True
        return any(own[q] != me for q in tp.query(g, predicate="dwithin", distance=REACH))
    for i, g in enumerate(G):
        if g is None or g.is_empty:
            continue
        if not len(tr.query(g, predicate="dwithin", distance=ROAD)):
            continue
        r = 0.5 * ARM_W
        body = g.buffer(-r).buffer(r + 0.05)
        body = flat(shapely.intersection(flat(body), g, grid_size=0.001))
        if body.is_empty:
            continue
        rest = flat(shapely.difference(g, flat(body.buffer(0.02)), grid_size=0.001)); cut = []
        for a in (rest.geoms if hasattr(rest, "geoms") else [rest]):
            if a.is_empty or a.geom_type != "Polygon" or a.area < 20.0:
                continue
            seam = a.buffer(0.1).intersection(body)
            parts = [s for s in (seam.geoms if hasattr(seam, "geoms") else [seam]) if s.area > 0.02]
            if len(parts) != 1:
                continue            # it joins the lot at two ends (a way round), or not at all
            far = max(parts[0].distance(Point(p)) for p in a.exterior.coords)
            if far < ARM_L:
                continue
            tip = a.difference(parts[0].buffer(4.0))
            if tip.is_empty or not len(tr.query(tip, predicate="dwithin", distance=ROAD)) or meets(tip, i):
                continue
            cut.append(a)
        if cut:
            q = flat(shapely.difference(g, flat(shapely.union_all([a.buffer(0.03) for a in cut])), grid_size=0.001)); q = max(q.geoms, key=lambda s: s.area) if hasattr(q, "geoms") else q
            if q.geom_type != "Polygon" or q.area < 0.25 * g.area:
                continue
            q = orient(q.simplify(0.15, preserve_topology=True), 1.0); polys[i][1] = [np.array(q.exterior.coords)[:-1]] + [np.array(h.coords)[:-1] for h in q.interiors]
            for a in cut:
                arms += 1; am2 += a.area; c = a.representative_point(); log.append(("blind", i, c.x, c.y, round(a.length / 2), a.area))
    n = write(dst, head, polys, mouths, trims)
    if tsv:
        open(tsv, "w").write("what\tlot\tx\tz\tn\tm2\n" + "\n".join("%s\t%d\t%.1f\t%.1f\t%s\t%.0f" % l for l in log) + "\n")
    print("lot plan tidied: %d surveyed outlines and %d of the map's own lots with steps drawn straight (%.0f m2 more or less), %d drives that stop short of a road cut (%.0f m2), of %d surveyed car parks; %d bytes -> %s" % (n1, n2, moved, arms, am2, len(own), n, dst))


if __name__ == "__main__":
    main()

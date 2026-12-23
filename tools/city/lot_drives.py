# ROADSALL-63 (12-23, the coordinator's rule): whose drive is it? The surveyed drives against the game's buildings.
#
#   py -3 tools\city\lot_drives.py <in charlotte_lotplan.bytes> <out charlotte_lotplan.bytes> <lotways.txt> [<list.tsv>]
#
# The county's drives lead to the county's houses. Where the game has another building, or none, they read as paved
# stripes across the grass (Barry Street: two or three before every shop front, and hardly any kerb left between them).
# A drive here = surveyed paving of kind 2, or of kind 3 up to WALK_M2, that a mouth leads to; pieces that touch are one.
#   * at a HOUSE (its nearest building, within AT_M): it stays; one a house, a long row of them one every ROW_M;
#   * at a building with a SHOP FRONT: it goes, its mouth with it;
#   * at any other building, or onto a car park: it stays;
#   * short of its house by up to REACH_M: it is laid on to the house, as wide as it is; if something stands between: it goes;
#   * at nothing: it goes. (The game's own rule gives no drive in the county's area either.)
# lotways.txt: CityRefSpots.RunRoadsAll, PSX_RA_PHASES=lotways, made with THIS lot plan (the mouths are named by its numbers).
import sys, struct
from collections import defaultdict, Counter

import numpy as np
import shapely
from shapely.geometry import Polygon, LineString
from shapely.geometry.polygon import orient
from shapely.ops import nearest_points

from lot_tidy import read, write, flat, shape

WALK_M2, AT_M, REACH_M, ROW_M = 150.0, 4.0, 15.0, 9.0


def main():
    src, dst, ways = sys.argv[1:4]; tsv = sys.argv[4] if len(sys.argv) > 4 else None
    head, polys, mouths, trims = read(src); log = []; B, what, lots, roads = [], [], [], []; built = set()
    for l in open(ways, encoding="utf-8"):
        w = l.split()
        if w[0] == "M":
            if w[3] == "1":
                built.add(int(w[1]))
            continue
        P = [tuple(map(float, q.split(","))) for q in w[3:] if "," in q]
        if len(P) < 3:
            continue
        g = flat(Polygon(P))
        if g.is_empty:
            continue
        if w[0] == "L":
            lots.append(g)
        elif w[0] == "R":
            roads.append(g)
        else:
            B.append(g); what.append("house" if w[2] == "1" else "shop" if w[2] == "2" else "other")
    G = [shape(R) if k != 1 else None for k, R, _ in polys]; com = [shape(R) for k, R, _ in polys if k == 1]
    of = defaultdict(list)
    for i, m in enumerate(mouths):
        of[m[0]].append(i)
    ids = [i for i, g in enumerate(G) if g is not None and not g.is_empty and (polys[i][0] == 2 or g.area <= WALK_M2)]
    up = {i: i for i in ids}

    def root(i):
        while up[i] != i:
            up[i] = up[up[i]]; i = up[i]
        return i
    T = shapely.STRtree([G[i] for i in ids])
    a, b = T.query([G[i] for i in ids], predicate="dwithin", distance=0.4)
    for x, y in zip(a, b):
        if x < y:
            up[root(ids[x])] = root(ids[y])
    grp = defaultdict(list)
    for i in ids:
        grp[root(i)].append(i)
    grp = {k: v for k, v in grp.items() if any(i in of for i in v)}
    tb, tl, tr = shapely.STRtree(B), shapely.STRtree(lots + com), shapely.STRtree(roads)
    gone = set(); at_house = defaultdict(list); n = Counter()
    for k, v in grp.items():
        g = shapely.union_all([G[i] for i in v]) if len(v) > 1 else G[v[0]]
        near = [(B[j].distance(g), j) for j in tb.query(g, predicate="dwithin", distance=REACH_M)]; c = g.representative_point()
        hit = min(near, default=None)
        if hit and hit[0] <= AT_M and what[hit[1]] == "house":
            at_house[hit[1]].append((k, g)); continue
        if hit and hit[0] <= AT_M and what[hit[1]] == "other" or len(tl.query(g, predicate="dwithin", distance=1.0)):
            n["other building or car park"] += 1; continue
        if hit and hit[0] <= AT_M:
            gone.update(v); n["shop front"] += 1; log.append(("shop", c.x, c.y, len(v), g.area)); continue
        hs = [q for q in near if what[q[1]] == "house"]
        if hs:
            j = min(hs)[1]; p, q = nearest_points(g, B[j]); d = np.array([q.x - p.x, q.y - p.y]); L = float(np.hypot(*d)); u = d / L
            half = float(np.clip(max(mouths[m][4] for i in v for m in of.get(i, [])), 1.3, 2.5))
            strip = LineString([(p.x - u[0] * 1.5, p.y - u[1] * 1.5), (q.x + u[0] * 0.3, q.y + u[1] * 0.3)]).buffer(half, cap_style="flat", join_style="mitre")
            i = min(v, key=lambda i: G[i].distance(p)); z = flat(shapely.difference(flat(shapely.union(G[i], strip, grid_size=0.01)), flat(B[j]), grid_size=0.01))
            if z.geom_type != "Polygon":
                z = max((x for x in z.geoms if x.geom_type == "Polygon"), key=lambda s: s.area)
            bad = len(tr.query(strip, predicate="intersects")) or any(q2 != j for q2 in tb.query(strip, predicate="intersects")) or z.area < G[i].area + 1.0
            if not bad and polys[i][2] == b"\0":
                z = orient(z.simplify(0.1, preserve_topology=True), 1.0); polys[i][1] = [np.array(z.exterior.coords)[:-1]] + [np.array(h.coords)[:-1] for h in z.interiors]
                at_house[j].append((k, g)); n["laid on to its house"] += 1; log.append(("on", c.x, c.y, len(v), z.area)); continue
        gone.update(v); n["short of its house, something between" if hs else "at nothing"] += 1; log.append(("short" if hs else "nothing", c.x, c.y, len(v), g.area))
    for j, l in at_house.items():
        r = B[j].minimum_rotated_rectangle; E = np.array(r.exterior.coords); side = max(np.hypot(*(E[1] - E[0])), np.hypot(*(E[2] - E[1])))
        most = max(1, int(side // ROW_M)) if side > 2 * ROW_M else 1
        l.sort(key=lambda t: (-any(m in built for i in grp[t[0]] for m in of.get(i, [])), -t[1].area))
        for k, g in l[:most]:
            n["at its house"] += 1
        for k, g in l[most:]:
            gone.update(grp[k]); n["a second one at a house"] += 1; c = g.representative_point(); log.append(("second", c.x, c.y, len(grp[k]), g.area))
    new = {}; P = []
    for i, q in enumerate(polys):
        if i not in gone:
            new[i] = len(P); P.append(q)
    M = []
    for m in mouths:
        if m[0] in new:
            m = list(m); m[0] = new[m[0]]; M.append(m)
    size = write(dst, head, P, M, trims)
    if tsv:
        open(tsv, "w").write("what\tx\tz\tn\tm2\n" + "\n".join("%s\t%.1f\t%.1f\t%d\t%.0f" % l for l in log) + "\n")
    print("drives: %d; %s; pieces %d -> %d, mouths %d -> %d; %d bytes -> %s" % (len(grp), dict(n), len(polys), len(P), len(mouths), len(M), size, dst))


if __name__ == "__main__":
    main()

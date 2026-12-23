# MEDIANS (12-23): what lies between the two carriageways of a divided street, from the county's surveyed pavement.
#
#   py -3 tools\city\median_plan.py <pairs.tsv> <Impervious_RightOfWay.gpkg> <out dir> [k/n]
#
# pairs.tsv: the game's own median pairs, every second metre along (Editor: CityRefSpots.RunMedianPairs): a point P on the one carriageway's
# map line, the way N across to the other, the distance D between the two lines, and the strip the game leaves between its two pavements (ra..rb).
# The survey maps PAVEMENT (concrete islands included: they are impervious) and leaves out what grows: so, along the line from P across,
#   a hole in the pavement between the two carriageways = a planted median, with its real edges and its real end;
#   pavement from one outer edge to the other           = no planted median: a narrow concrete island (or paint).
# Writes measured_<k>.tsv: chain, S, edge, s, twin, ts, ra, rb, ha, hb (the hole's edges, metres from P along N; empty: paved through),
#   oa, ob (the outer edges of the whole pavement: metres from P, ob from P too), walk (a surveyed walk crosses the strip here), ok (0: the
#   survey has no pavement under one of the two carriageways).
# The survey stays out of the repo and out of the player (county_pavement.py); only decisions made from it go into the game's plan.
import os, sys, time
import numpy as np, shapely
from shapely.ops import unary_union
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as CP

REACH = 16.0


def intervals(line_geom, P, N):
    out = []
    for g in getattr(line_geom, "geoms", [line_geom]):
        if g.is_empty or g.geom_type != "LineString": continue
        c = np.asarray(g.coords); d = (c - P) @ N; out.append((float(d.min()), float(d.max())))
    out.sort(); r = []
    for a, b in out:
        if r and a - r[-1][1] < 0.15: r[-1] = (r[-1][0], max(b, r[-1][1]))
        else: r.append((a, b))
    return r


def main():
    src, gp, out = sys.argv[1:4]; k, n = (int(q) for q in (sys.argv[4] if len(sys.argv) > 4 else "0/1").split("/"))
    rows = [l.split("\t") for l in open(src, encoding="utf-8").read().split("\n")[1:] if l]
    cty = CP.County(gp); blocks = {}
    for r in rows: blocks.setdefault((int(r[0]), int(float(r[1]) // 160)), []).append(r)
    keys = sorted(blocks)[k::n]; t0 = time.time(); os.makedirs(out, exist_ok=True); w = open(os.path.join(out, "measured_%d.tsv" % k), "w", newline="\n")
    w.write("c\tS\te\ts\ttw\tts\tra\trb\tha\thb\toa\tob\twalk\tok\tst\n"); done = 0
    for key in keys:
        b = blocks[key]; P = np.array([[float(r[6]), float(r[7])] for r in b]); N = np.array([[float(r[8]), float(r[9])] for r in b]); D = np.array([float(r[10]) for r in b])
        lo = np.minimum(P, P + N * D[:, None]).min(0) - REACH - 4; hi = np.maximum(P, P + N * D[:, None]).max(0) + REACH + 4
        got = cty.query(lo[0], lo[1], hi[0], hi[1]); box = shapely.box(lo[0], lo[1], hi[0], hi[1])
        pv = [shapely.intersection(g, box) for s, nm, g in got if s == "Edge-of-Pavement"]; wk = [shapely.intersection(g, box) for s, nm, g in got if s == "Sidewalk"]
        pave = unary_union(pv).buffer(0.05) if pv else None; walk = unary_union(wk) if wk else None
        if pave is not None:
            L = shapely.linestrings(np.stack([P - N * REACH, P + N * (D[:, None] + REACH)], axis=1)); shapely.prepare(pave); hit = shapely.intersection(L, pave); wh = shapely.intersection(L, walk) if walk is not None else None
        for i, r in enumerate(b):
            head = [r[0], r[1], r[2], r[3], r[4], r[5], r[11], r[12]]; d = D[i]; ra, rb = float(r[11]), float(r[12])
            if pave is None: w.write("\t".join(head + ["", "", "", "", "0", "0", r[13]]) + "\n"); continue
            iv = intervals(hit[i], P[i], N[i])
            # the own carriageway: the piece of pavement at the middle between its outer edge and the strip (the game's own place, a metre and a half about)
            ca, cb = 0.5 * (ra - float(r[14])), 0.5 * (rb + d + float(r[15])); A = [v for v in iv if v[0] <= ca + 1.5 and v[1] >= ca - 1.5]; B = [v for v in iv if v[0] <= cb + 1.5 and v[1] >= cb - 1.5]
            if not A or not B: w.write("\t".join(head + ["", "", "", "", "0", "0", r[13]]) + "\n"); continue
            a = min(A, key=lambda v: abs(0.5 * (v[0] + v[1]) - ca)); q = min(B, key=lambda v: abs(0.5 * (v[0] + v[1]) - cb)); ha = hb = ""; wa = "0"
            if a is not q and a[1] < q[0]: ha, hb = "%.2f" % a[1], "%.2f" % q[0]
            if wh is not None:
                for v in intervals(wh[i], P[i], N[i]):
                    if v[1] > ra + 0.2 and v[0] < rb - 0.2: wa = "1"
            w.write("\t".join(head + [ha, hb, "%.2f" % a[0], "%.2f" % q[1], wa, "1", r[13]]) + "\n")
        done += 1
        if len(cty.cache) > 6000: cty.cache.clear()
        if done % 200 == 0: print("%d / %d blocks, %.0f s" % (done, len(keys), time.time() - t0), flush=True)
    w.close(); print("done %d stations, %.0f s" % (sum(len(blocks[q]) for q in keys), time.time() - t0))


if __name__ == "__main__": main()

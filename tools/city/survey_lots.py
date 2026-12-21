# DRIVES-1221: the game's LOT PLAN from the county's surveyed driveways and commercial paving.
#
#   py -3 tools\city\survey_lots.py [--map <charlotte_city.bytes>] [--out <charlotte_lotplan.bytes>] [--box x0,z0,x1,z1]
#
# Reads the LOCAL copies of Mecklenburg County GIS "Impervious - Single Family" (subtheme Driveway) and "Impervious -
# Commercial" (subtheme Paved), EPSG:2264, and writes the plan PSX_CITY_SURVEYLOTS reads at a city bake
# (Scripts/City/CityMeshes.SurveyLots.cs):
#   * the paving polygons themselves (outer ring + holes, city metres, simplified to 0.15 m): residential driveways
#     (laid in the ground's pavement concrete) and commercial paving (laid in the lots' asphalt);
#   * the MOUTHS: where a polygon comes within reach of a street (map class 0-3, not a link, bridge or tunnel), the
#     street edge, the arc position, the side, the half width and how far from the centreline the polygon begins.
#     The county's parcel layers stop at the property line, so the paving across the verge and walk (the apron and the
#     curb cut) is the game's: it builds it from the mouth, from ITS road edge to the polygon;
#   * the COVERAGE: 64 m cells where the county surveyed impervious surface (a feature's middle in the cell, grown by
#     one cell). The game's own invented house driveways stay only outside it.
#
# THE PLAN HOLDS OUTLINE GEOMETRY: it is read at the bake only and never ships. It lives outside the repo
# (default C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked\) and is staged by tools\county-pavement.ps1
# -LotPlan into <project>\CityPlan\ (outside Assets: Unity never packs it into a player; gitignored). Credit:
# Mecklenburg County GIS. Never query the county's live map services.
#
# File "PLOT" v1, little-endian:
#   char[4] "PLOT"; int32 1; int32 nEdges (the map's; the reader refuses another)
#   coverage: float32 cell (64); int32 gx0, gz0, gw, gh (cell indices); uint8[(gw*gh+7)/8] bits, row-major (z then x),
#             bit (i & 7) of byte i >> 3
#   int32 nPolys; per poly: uint8 kind (1 commercial paving, 2 residential driveway); uint16 nRings (ring 0 outer,
#             anticlockwise from above; the rest holes); per ring: uint16 n; n x (float32 x, float32 z), open ring;
#             uint8 nRuns; per run: float32 foot x, z; float32 u x, z; uint8 n - a row of n stalls, as CityMap.Lot's runs
#             (separators 2.74 m apart along u, 5.49 m long toward u's left); only on a big, nearly rectangular lot
#   int32 nMouths; per mouth: int32 poly; int32 edge; float32 s; sbyte side (+1 left of travel A->B); float32 half;
#             float32 reach (centreline to where the polygon begins); float32 s0, s1 (the arc span the polygon fronts);
#             uint8 flags (1 frontage: the polygon fronts the street over more than 18 m, or with a row of narrow fingers,
#             so the mouth is placed by rule and gives way to an entrance the map already has)
#   int32 nTrims; per trim: int32 lot (the map's LOTS index); uint16 nPieces; per piece: uint16 nRings; rings as above -
#             the map's own lot cut to the surveyed paving (grown 1 m) where the survey covers it
import argparse, math, os, sqlite3, struct, sys, time
from collections import defaultdict

import numpy as np
import shapely
from shapely.geometry import Polygon, MultiPolygon

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp

RES = r"C:\Users\mcgee\PSXWork\dd\county_impervious_2026-12-20\residential\unzipped\Impervious_Singlefamily.gpkg"
COM = r"C:\Users\mcgee\PSXWork\dd\county_impervious_2026-12-20\commercial\unzipped\Impervious_Commercial.gpkg"
OUT = r"C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked\charlotte_lotplan.bytes"
CELL = 64.0
KIND_COM, KIND_DRV = 1, 2
SIMPLIFY = 0.15
MIN_AREA = {KIND_COM: 12.0, KIND_DRV: 6.0}
# a polygon whose nearest point lies within (half the road + GAP) of a street's centreline has a mouth on it
GAP = {KIND_COM: 12.0, KIND_DRV: 10.0}
# the points of the polygon's boundary within TOL of its nearest distance make the mouth's span
TOL = {KIND_COM: 1.5, KIND_DRV: 1.0}
FRONTAGE_M = 18.0
STALL_W, STALL_D, AISLE = 2.74, 5.49, 7.3
BAY = 2 * STALL_D + AISLE


def stall_runs(p):
    """Stall rows for a big lot that is nearly its own rectangle (1,500 m2 or more, 80 % of its minimum rectangle,
    18.3 m or more across): double rows back to back across the short side, along the long side, a 7.3 m aisle in each
    bay, centred; the game cuts every separator to the paving, so rows stop at the lot's edge, holes and islands."""
    if p.area < 1500.0:
        return []
    r = p.minimum_rotated_rectangle
    if p.area < 0.8 * r.area:
        return []
    c = np.asarray(r.exterior.coords)[:4]
    e1, e2 = c[1] - c[0], c[2] - c[1]
    u = e1 if np.linalg.norm(e1) >= np.linalg.norm(e2) else e2
    u = u / np.linalg.norm(u)
    v = np.array([-u[1], u[0]])
    P = np.asarray(p.exterior.coords)
    pu, pv = P @ u, P @ v
    u0, u1, v0, v1 = pu.min() + 1.0, pu.max() - 1.0, pv.min(), pv.max()
    nb = int((v1 - v0 - 1.0) // BAY)
    if nb < 1 or u1 - u0 < 4 * STALL_W:
        return []
    vb0 = v0 + 0.5 * ((v1 - v0) - nb * BAY)
    n = int((u1 - u0) // STALL_W)
    runs = []
    for b in range(nb):
        vb = vb0 + b * BAY
        for k0 in range(0, n, 255):
            k = min(255, n - k0)
            a = u0 + k0 * STALL_W
            # the near row: separators from the bay's edge toward +v; the far row: from the bay's far edge toward -v
            runs.append((u * a + v * vb, u, k))
            runs.append((u * (a + k * STALL_W) + v * (vb + BAY), -u, k))
    return runs


def load(path, subtheme, box):
    db = sqlite3.connect("file:" + path.replace("\\", "/") + "?mode=ro", uri=True)
    tn = db.execute("select table_name from gpkg_contents where data_type='features'").fetchone()[0]
    q = 'select t.shape from "%s" t' % tn
    args = ()
    if box is not None:
        xs, ys = cp.city_to_sp(np.array([box[0], box[2], box[0], box[2]]), np.array([box[1], box[1], box[3], box[3]]))
        q += ' join "rtree_%s_shape" r on t.OBJECTID = r.id where r.maxx >= ? and r.minx <= ? and r.maxy >= ? and r.miny <= ? and' % tn
        args = (float(xs.min()), float(xs.max()), float(ys.min()), float(ys.max()))
    else:
        q += " where"
    q += " t.subtheme = ?"
    blobs = [r[0] for r in db.execute(q, args + (subtheme,))]
    wkbs = []
    for b in blobs:
        env = (b[3] >> 1) & 7
        wkbs.append(bytes(b[8 + (0, 32, 48, 48, 64)[env]:]))
    g = shapely.from_wkb(np.array(wkbs, dtype=object))
    g = shapely.transform(g, cp.sp_to_city_xy)
    return g


def coverage_centres(path, box):
    """Middles of every feature's box (any subtheme), city metres."""
    db = sqlite3.connect("file:" + path.replace("\\", "/") + "?mode=ro", uri=True)
    tn = db.execute("select table_name from gpkg_contents where data_type='features'").fetchone()[0]
    a = np.array(db.execute('select (minx+maxx)/2, (miny+maxy)/2 from "rtree_%s_shape"' % tn).fetchall(), dtype=np.float64)
    lat, lon = cp.sp_to_ll(a[:, 0], a[:, 1])
    x, z = cp.ll_to_city(lat, lon)
    return np.column_stack([x, z])


def polys_of(g):
    if g is None or g.is_empty:
        return []
    if isinstance(g, Polygon):
        return [g]
    if isinstance(g, MultiPolygon):
        return list(g.geoms)
    if hasattr(g, "geoms"):
        out = []
        for h in g.geoms:
            out += polys_of(h)
        return out
    return []


# a part narrower than this no car uses (a campus walkway, a planting-strip seam): opened away (mitred, so lot corners stay square)
OPEN_M = {KIND_COM: 1.25, KIND_DRV: 1.0}


def clean(g, kind):
    if not g.is_valid:
        g = g.buffer(0)
    g = g.buffer(-OPEN_M[kind], join_style="mitre").buffer(OPEN_M[kind], join_style="mitre")
    g = g.simplify(SIMPLIFY, preserve_topology=True)
    out = []
    for p in polys_of(g):
        if p.area < MIN_AREA[kind]:
            continue
        p = shapely.geometry.polygon.orient(p, 1.0)   # outer anticlockwise, holes clockwise
        # a sliver (thinner than 1.2 m everywhere) is a kerb strip or a drawing seam, not paving a car uses
        if p.buffer(-0.6).is_empty:
            continue
        out.append(p)
    return out


def read_lots(path):
    """The map's own parking lots (section LOTS, CityMap.Parse), as shapely polygons (outer ring only)."""
    buf = open(path, "rb").read()
    magic, ver, nsec = struct.unpack_from("<IiI", buf, 0)
    sec = {}
    for i in range(nsec):
        tag, off, ln = struct.unpack_from("<4sii", buf, 12 + 12 * i)
        sec[tag.decode("ascii")] = off
    if "LOTS" not in sec:
        return []
    p = sec["LOTS"]
    raw, = struct.unpack_from("<I", buf, p); p += 4
    v2 = (raw & 0x80000000) != 0
    nl = raw & 0x7FFFFFFF
    out = []
    for i in range(nl):
        ox, oz, np_ = struct.unpack_from("<ffH", buf, p); p += 10
        q = np.frombuffer(buf, dtype="<i2", count=2 * np_, offset=p).reshape(-1, 2) * 0.05 + (ox, oz); p += 4 * np_
        p += 4   # u
        nr, = struct.unpack_from("<H", buf, p); p += 2
        p += nr * (5 + (4 if v2 else 0))
        aisle = False
        if v2:
            aisle = buf[p] != 0; p += 1
            nh, = struct.unpack_from("<H", buf, p); p += 2
            for h in range(nh):
                p += 1
                hp, = struct.unpack_from("<H", buf, p); p += 2 + 4 * hp
        g = None
        if np_ >= 3:
            g = Polygon(q)
            if not g.is_valid:
                g = g.buffer(0)
        out.append(g)   # one entry per map lot, in map order (None: not a polygon)
    return out


class Streets:
    def __init__(self, edges):
        segs, info = [], []
        for i, e in enumerate(edges):
            if e["cls"] > 3 or e["link"] or e["tunnel"] or e["bridge"] or e["a"] == e["b"] or len(e["pts"]) < 2:
                continue
            p = e["pts"]
            d = np.hypot(*np.diff(p, axis=0).T)
            acc = np.concatenate([[0], np.cumsum(d)])
            for k in range(len(p) - 1):
                if d[k] < 1e-6:
                    continue
                segs.append(shapely.linestrings([p[k], p[k + 1]]))
                info.append((i, acc[k], p[k][0], p[k][1], p[k + 1][0], p[k + 1][1], 0.5 * e["width"]))
        self.tree = shapely.STRtree(segs)
        self.info = np.array(info, dtype=np.float64)
        print("streets: %d segments" % len(segs), flush=True)

    def mouths(self, poly, kind):
        """[(edge, s, side, half, reach, s0, s1, flags)] for one polygon."""
        cand = self.tree.query(poly, predicate="dwithin", distance=GAP[kind] + 12.0)
        if len(cand) == 0:
            return []
        I = self.info[cand]
        ring = shapely.segmentize(poly.exterior, 0.5)
        P = np.asarray(ring.coords)[:-1]
        if len(P) == 0:
            return []
        ax, az, bx, bz = I[:, 2], I[:, 3], I[:, 4], I[:, 5]
        dx, dz = bx - ax, bz - az
        L2 = dx * dx + dz * dz
        L = np.sqrt(L2)
        t = ((P[:, None, 0] - ax) * dx + (P[:, None, 1] - az) * dz) / L2
        t = np.clip(t, 0.0, 1.0)
        qx, qz = ax + dx * t, az + dz * t
        dist = np.hypot(P[:, None, 0] - qx, P[:, None, 1] - qz)
        j = np.argmin(dist, axis=1)
        r = np.arange(len(P))
        dmin = dist[r, j]
        crs = dx[j] * (P[:, 1] - az[j]) - dz[j] * (P[:, 0] - ax[j])
        side = np.where(crs >= 0.0, 1, -1)
        edge = I[j, 0].astype(np.int64)
        s = I[j, 1] + t[r, j] * L[j]
        half = I[j, 6]
        groups = defaultdict(list)
        for k in range(len(P)):
            if dmin[k] <= half[k] + GAP[kind]:
                groups[(int(edge[k]), int(side[k]))].append(k)
        if not groups:
            return []
        best = {g: min(dmin[k] for k in ks) for g, ks in groups.items()}
        order = sorted(best, key=lambda g: best[g])
        if kind == KIND_DRV:
            order = order[:1]            # a house's driveway meets one street
        out = []
        for g in order:
            ks = groups[g]
            d0 = best[g]
            near = sorted(s[k] for k in ks if dmin[k] <= d0 + TOL[kind])
            if not near:
                continue
            hw = half[ks[0]]
            runs, a, b = [], near[0], near[0]
            for v in near[1:]:
                if v - b > 2.0:
                    runs.append((a, b)); a = v
                b = v
            runs.append((a, b))
            if kind == KIND_COM:
                # a row of narrow fingers (the front stalls between planting islands, all reaching the same line) is the
                # lot's frontage, not a row of entrances: three or more runs under 8 m wide, under 10 m apart -> one
                # frontage run (mouths placed by rule, giving way to an entrance the map already has)
                k = 0; merged = []
                while k < len(runs):
                    j = k
                    while j + 1 < len(runs) and runs[j + 1][0] - runs[j][1] < 10.0 and runs[j + 1][1] - runs[j + 1][0] < 8.0 and runs[j][1] - runs[j][0] < 8.0:
                        j += 1
                    if j - k + 1 >= 3:
                        merged.append((runs[k][0], max(runs[j][1], runs[k][0] + FRONTAGE_M + 0.1)))
                    else:
                        merged.extend(runs[k:j + 1])
                    k = j + 1
                runs = merged
            for (a, b) in runs:
                span = b - a
                # a lone corner of the polygon in reach is not a way in: a mouth needs an edge of 2 m (drive) / 3 m
                if span < (2.0 if kind == KIND_DRV else 3.6):
                    continue
                if kind == KIND_DRV:
                    w = min(max(span, 2.7), 7.5)
                    out.append((g[0], 0.5 * (a + b), g[1], 0.5 * w, d0, a, b, 0))
                elif span <= FRONTAGE_M:
                    w = min(max(span, 4.3), 12.0)
                    out.append((g[0], 0.5 * (a + b), g[1], 0.5 * w, d0, a, b, 0))
                else:
                    n = max(1, int(round(span / 70.0)))
                    for m in range(n):
                        out.append((g[0], a + span * (m + 0.5) / n, g[1], 4.5, d0, a, b, 1))
            if kind == KIND_COM and len(out) >= 6:
                break
        return out


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    ap = argparse.ArgumentParser()
    ap.add_argument("--map", default=os.path.join(here, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes"))
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--box", default="")
    ap.add_argument("--tsv", default="")
    a = ap.parse_args()
    if os.path.abspath(a.out).lower().startswith(os.path.abspath(os.path.join(here, "..", "..")).lower()):
        raise SystemExit("refusing to write county-derived geometry inside the repo: " + a.out)
    box = [float(v) for v in a.box.split(",")] if a.box else None
    t0 = time.time()
    nodes, ctl, edges, node_edges = cp.read_map(a.map)
    st = Streets(edges)
    osm = read_lots(a.map)
    osm_ok = [g for g in osm if g is not None and not g.is_empty]
    osm_tree = shapely.STRtree(osm_ok)
    print("map lots: %d" % len(osm), flush=True)

    # ---- coverage
    cen = np.vstack([coverage_centres(RES, box), coverage_centres(COM, box)])
    allp = np.concatenate([e["pts"] for e in edges])
    gx0, gz0 = int(math.floor(allp[:, 0].min() / CELL)) - 2, int(math.floor(allp[:, 1].min() / CELL)) - 2
    gx1, gz1 = int(math.floor(allp[:, 0].max() / CELL)) + 2, int(math.floor(allp[:, 1].max() / CELL)) + 2
    gw, gh = gx1 - gx0 + 1, gz1 - gz0 + 1
    cov = np.zeros((gh, gw), dtype=bool)
    ix = np.floor(cen[:, 0] / CELL).astype(int) - gx0
    iz = np.floor(cen[:, 1] / CELL).astype(int) - gz0
    ok = (ix >= 0) & (ix < gw) & (iz >= 0) & (iz < gh)
    cov[iz[ok], ix[ok]] = True
    grown = cov.copy()
    for dz in (-1, 0, 1):
        for dx in (-1, 0, 1):
            grown |= np.roll(np.roll(cov, dz, 0), dx, 1)
    cov = grown
    print("coverage: %d of %d cells (%.0f km2)  %.0f s" % (cov.sum(), cov.size, cov.sum() * CELL * CELL / 1e6, time.time() - t0), flush=True)

    # ---- polygons and mouths
    polys, mouths = [], []
    every = []   # every cleaned survey polygon, reached or not (the truth the map's own lots are trimmed to)
    stats = defaultdict(int)
    for kind, path, sub in ((KIND_COM, COM, "Paved"), (KIND_DRV, RES, "Driveway")):
        g = load(path, sub, box)
        print("%s %s: %d features  %.0f s" % (os.path.basename(path), sub, len(g), time.time() - t0), flush=True)
        cand, cms = [], []
        for n, geom in enumerate(g):
            if geom is None:
                continue
            for p in clean(geom, kind):
                if box is not None:
                    c = p.representative_point()
                    if not (box[0] <= c.x <= box[2] and box[1] <= c.y <= box[3]):
                        continue
                cand.append(p)
                every.append(p)
                cms.append(st.mouths(p, kind))
            if n % 50000 == 0 and n:
                print("  %d  %.0f s" % (n, time.time() - t0), flush=True)
        # laid only where the game can reach it: a mouth on one of its streets or (commercial) touching one of its own
        # lots, or (commercial) joined within 1.5 m to paving that is reached (a lot behind a lot); a survey drive to a
        # street the map does not have is not laid
        keep = [len(m) > 0 for m in cms]
        if kind == KIND_COM and cand:
            for i, p in enumerate(cand):
                if not keep[i] and len(osm_tree.query(p, predicate="dwithin", distance=3.0)) > 0:
                    keep[i] = True
            tree = shapely.STRtree(cand)
            front = [i for i in range(len(cand)) if keep[i]]
            while front:
                nxt = []
                for i in front:
                    for j in tree.query(cand[i], predicate="dwithin", distance=1.5):
                        if not keep[j]:
                            keep[j] = True; nxt.append(int(j))
                front = nxt
        for i, p in enumerate(cand):
            if not keep[i]:
                stats["unreached%d" % kind] += 1
                stats["unreached_m2_%d" % kind] += int(p.area)
                continue
            pi = len(polys)
            polys.append((kind, p))
            stats["polys%d" % kind] += 1
            stats["m2_%d" % kind] += int(p.area)
            for m in cms[i]:
                mouths.append((pi,) + m)
                stats["mouths%d" % kind] += 1
                if m[7] & 1:
                    stats["frontage"] += 1
    # ---- the map's own lots trimmed to the survey (where the survey covers them): a lot the survey paves 20 % or more
    # of, and leaves 10 % or more of as ground, keeps only its part on surveyed paving (grown 1 m)
    trims = []
    et = shapely.STRtree(every) if every else None
    for li, g in enumerate(osm):
        if g is None or g.is_empty or et is None or g.area < 30.0:
            continue
        c = g.representative_point()
        ix, iz = int(math.floor(c.x / CELL)) - gx0, int(math.floor(c.y / CELL)) - gz0
        if not (0 <= ix < gw and 0 <= iz < gh and cov[iz, ix]):
            continue
        idx = et.query(g)
        if len(idx) == 0:
            continue
        sv = shapely.union_all([every[i] for i in idx]).buffer(1.0, join_style="mitre")
        inter = g.intersection(sv)
        if inter.area < 0.2 * g.area or g.area - inter.area < 0.1 * g.area:
            continue
        pieces = [shapely.geometry.polygon.orient(q.simplify(SIMPLIFY, preserve_topology=True), 1.0) for q in polys_of(inter) if q.area >= 20.0]
        pieces = [q for q in pieces if q.is_valid and not q.is_empty and len(q.exterior.coords) >= 4]
        if not pieces:
            continue
        trims.append((li, pieces))
        stats["trimmed_lots"] += 1
        stats["trimmed_m2"] += int(g.area - sum(q.area for q in pieces))
    # ---- write
    out = bytearray(struct.pack("<4sii", b"PLOT", 1, len(edges)))
    out += struct.pack("<fiiii", CELL, gx0, gz0, gw, gh)
    flat = cov.reshape(-1)
    bits = np.packbits(flat, bitorder="little")
    out += bits.tobytes()
    out += struct.pack("<i", len(polys))
    for kind, p in polys:
        rings = [p.exterior] + list(p.interiors)
        rings = [r for r in rings if len(r.coords) >= 4]
        out += struct.pack("<BH", kind, len(rings))
        for r in rings:
            c = np.asarray(r.coords, dtype=np.float32)[:-1]
            out += struct.pack("<H", len(c))
            out += c.astype("<f4").tobytes()
        runs = stall_runs(p) if kind == KIND_COM else []
        stats["stall_runs"] += len(runs)
        stats["stall_lots"] += 1 if runs else 0
        out += struct.pack("<B", min(255, len(runs)))
        for (f, u, k) in runs[:255]:
            out += struct.pack("<ffffB", float(f[0]), float(f[1]), float(u[0]), float(u[1]), k)
    out += struct.pack("<i", len(mouths))
    for (pi, e, s, side, half, reach, s0, s1, fl) in mouths:
        out += struct.pack("<iifbffffB", pi, e, s, side, half, reach, s0, s1, fl)
    out += struct.pack("<i", len(trims))
    for (li, pieces) in trims:
        out += struct.pack("<iH", li, len(pieces))
        for q in pieces:
            rings = [r for r in [q.exterior] + list(q.interiors) if len(r.coords) >= 4]
            out += struct.pack("<H", len(rings))
            for r in rings:
                cc = np.asarray(r.coords, dtype=np.float32)[:-1]
                out += struct.pack("<H", len(cc)) + cc.astype("<f4").tobytes()
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    open(a.out, "wb").write(out)
    if a.tsv:
        with open(a.tsv, "w") as f:
            f.write("poly\tkind\tedge\ts\tside\thalf\treach\ts0\ts1\tflags\n")
            for (pi, e, s, side, half, reach, s0, s1, fl) in mouths:
                f.write("%d\t%d\t%d\t%.2f\t%d\t%.2f\t%.2f\t%.2f\t%.2f\t%d\n" % (pi, polys[pi][0], e, s, side, half, reach, s0, s1, fl))
    print("wrote %s (%d bytes): %s  %.0f s" % (a.out, len(out), dict(stats), time.time() - t0), flush=True)


if __name__ == "__main__":
    main()

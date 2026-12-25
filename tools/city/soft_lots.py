# soft_lots.py (GROUND-143): the grass tips between two pieces of paving, paved over.
#
# Where two surveyed lots meet at an angle, where a lot runs along a wall not quite parallel, or where one outline has a cleft, the lawn between
# them ends in a point as sharp as a needle: a mower never made that, a curb has a radius. This reads the lot plan (survey_lots.py), closes the
# paving and the walls over every gap of grass that is narrower than a tight curb return (radius R), keeps the real planting strips (wider than
# STRIP_W over more than STRIP_L) and appends what is left as FILLERS behind the plan's last section. The outlines themselves, the mouths and
# their numbers stay as they are; a reader that does not know the section never sees it.
#
#   appended: char[4] "FILL"; int32 n; per filler: uint8 kind (1 asphalt, 3 concrete); uint16 nRings; per ring: uint16 n; n x (float32 x, z)
#
# Offline, the machine's own files only; the plan stays outside the repo and never ships.
import argparse, os, struct, sys, time, collections
import numpy as np, shapely
from shapely.geometry import Polygon
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp, survey_lots as sl

R, STRIP_W, STRIP_L, OVER, NEAR_ROAD, MIN_M2 = 1.5, 0.6, 5.0, 0.04, 60.0, 0.25
END_W = 1.5      # a lawn or bed that narrows to a point ends, round, where it is this wide (a curb's return of 2.5 ft); a hedge that is narrow all along stays. 0 = off
ISLE_W = 1.2     # an island with paving all round it and a round spot this wide in it is a real one (a tree, a lamp): its points are rounded, it is never paved over
BED_M2 = 4.0     # ... and so is a bed of this size with such a round spot that hangs on the next lawn by less than ISLE_W. 0 = off
BODY_W, BODY_M2 = 1.7, 4.0     # what a filler would pave over a width of 5.6 ft and more on 43 sq ft and more is no needle: a parking finger with its lamp, the bed before a house. It stays grass

def body(g):
    """The wide body of a filler that stays grass (None: there is none)."""
    c = g.buffer(-0.5 * BODY_W, quad_segs=4)
    if c.is_empty: return None
    w = [q for q in parts(c.buffer(0.5 * BODY_W, quad_segs=4)) if q.area >= BODY_M2]
    return shapely.union_all(w) if w else None

def pack(k, g):
    rs = [r for r in [g.exterior] + list(g.interiors) if len(r.coords) >= 4]; out = struct.pack("<BH", k, len(rs))
    for r in rs: c = np.asarray(r.coords, dtype=np.float32)[:-1]; out += struct.pack("<H", len(c)) + c.astype("<f4").tobytes()
    return out

def thin(src, dst, places):
    """--thin: a finished plan without the wide bodies of its fillers; every other filler stays byte for byte. The places go to a list (x,z,m2)."""
    b = open(src, "rb").read(); _, _, end = read_plan(b); assert b[end:end + 4] == b"FILL"; n, = struct.unpack_from("<i", b, end + 4); o = end + 8; out = []; L = []; gone = 0
    for _ in range(n):
        s = o; k, nr = struct.unpack_from("<BH", b, o); o += 3; q = []
        for _ in range(nr): m, = struct.unpack_from("<H", b, o); o += 2; q.append(np.frombuffer(b, "<f4", 2 * m, o).reshape(-1, 2).astype(float)); o += 8 * m
        g = pg(q); w = body(g) if g.area >= BODY_M2 else None
        if w is None: out.append(b[s:o]); continue
        gone += 1; m = w.representative_point(); L.append("%.1f,%.1f,%.1f\n" % (m.x, m.y, w.area))
        for h in parts(g.difference(w.buffer(0.02, quad_segs=1))):
            if h.area >= MIN_M2: out.append(pack(k, shapely.geometry.polygon.orient(h.simplify(0.02), 1.0)))
    assert o == len(b)
    open(dst, "wb").write(b[:end] + struct.pack("<4si", b"FILL", len(out)) + b"".join(out)); open(places, "w").writelines(L)
    print(n, "fillers,", gone, "with a wide body, now", len(out), "fillers")

def read_plan(b):
    o = 4; assert b[:4] == b"PLOT"
    v, ne, cell, gx, gz, gw, gh = struct.unpack_from("<iifiiii", b, o); o += 28 + (gw * gh + 7) // 8
    def rings(o, n):
        q = []
        for _ in range(n):
            m, = struct.unpack_from("<H", b, o); o += 2; q.append(np.frombuffer(b, "<f4", 2 * m, o).reshape(-1, 2).astype(float)); o += 8 * m
        return q, o
    P = []; n, = struct.unpack_from("<i", b, o); o += 4
    for _ in range(n):
        k, nr = struct.unpack_from("<BH", b, o); o += 3; q, o = rings(o, nr); o += 1 + 17 * b[o]; P.append((k, q))
    n, = struct.unpack_from("<i", b, o); o += 4 + 30 * n
    T = []; n, = struct.unpack_from("<i", b, o); o += 4
    for _ in range(n):
        li, np_ = struct.unpack_from("<iH", b, o); o += 6; pc = []
        for _ in range(np_):
            nr, = struct.unpack_from("<H", b, o); o += 2; q, o = rings(o, nr); pc.append(q)
        T.append((li, pc))
    return P, T, o

def read_buildings(path):
    b = open(path, "rb").read(); ver, = struct.unpack_from("<i", b, 4); n, = struct.unpack_from("<i", b, 24); o = 28; out = []
    for _ in range(n):
        o += 5; part = False
        if ver >= 2:
            o += 4 if b[o] & 0x80 else 1
        if ver >= 3:
            x = b[o]; o += 1; part = bool(x & 3)
            if x & 0x80: o += 11
        m = b[o]; o += 1; p = np.frombuffer(b, "<f4", 2 * m, o).reshape(-1, 2).astype(float); o += 8 * m
        if not part and m >= 3: out.append(p)
    return out

def pg(q):
    try:
        g = Polygon(q[0], [h for h in q[1:] if len(h) >= 3])
        return g if g.is_valid else g.buffer(0)
    except Exception: return Polygon()

def parts(g): return [q for q in shapely.get_parts(g) if q.geom_type == "Polygon" and not q.is_empty]

def taper(q, near):
    """Does this narrow part of a lawn run out to a point? The third of it at the far end holds under 0.6 of what the third at the lawn's end holds. (A hedge: as much.)"""
    e = np.asarray(shapely.minimum_rotated_rectangle(q).exterior.coords) if q.area > 0 else None
    if e is None or len(e) < 5: return False
    u, v = e[1] - e[0], e[2] - e[1]; lu, lv = np.hypot(*u), np.hypot(*v); L, W, d = (lu, lv, u / max(lu, 1e-9)) if lu >= lv else (lv, lu, v / max(lv, 1e-9))
    if L < 2.0: return len(near.query(q, predicate="dwithin", distance=0.02)) == 1      # (the pointed nose of a bed; not the waist between two)
    n = np.array([-d[1], d[0]]); m = e[:4].mean(0)
    def third(k): a, b = m + d * L * (k / 3 - 0.5), m + d * L * ((k + 1) / 3 - 0.5); w = n * (W + 1); return q.intersection(Polygon([a - w, b - w, b + w, a + w]))
    A, B = third(0), third(2)
    if A.is_empty or B.is_empty: return False
    def to(g): return min(near.geometries[i].distance(g) for i in near.query_nearest(g))
    a, b = to(A), to(B)
    if a < 0.03 and b < 0.03: return False      # (a waist between two lawns)
    base, end = (A, B) if a < b else (B, A)
    return end.area < 0.6 * base.area

def main():
    here = os.path.dirname(os.path.abspath(__file__)); res = os.path.join(here, "..", "..", "Assets", "PSXRacing", "Resources")
    ap = argparse.ArgumentParser(); ap.add_argument("--plan", default=sl.OUT); ap.add_argument("--out", required=True); ap.add_argument("--box", default=""); ap.add_argument("--isles", default="", help="list of the small islands kept (x,z,m2)")
    ap.add_argument("--thin", default="", help="only take the wide bodies out of this finished plan; the places go to --isles")
    a = ap.parse_args()
    if a.thin: return thin(a.thin, a.out, a.isles or a.out + ".places")
    t0 = time.time(); b = open(a.plan, "rb").read(); P, T, end = read_plan(b)
    if b[end:end + 4] == b"FILL": b = b[:end]     # (made again from its own output)
    assert len(b) == end, (len(b), end)
    osm = sl.read_lots(os.path.join(res, "charlotte_city.bytes")); trimmed = {li: [pg(q) for q in pc] for li, pc in T}
    A = [pg(q) for _, q in P]; K = [k for k, _ in P]
    for i, g in enumerate(osm):
        for q in trimmed.get(i, [g] if g is not None else []): A.append(q); K.append(0)
    na = len(A); A += [pg([q]) for q in read_buildings(os.path.join(res, "charlotte_bld.bytes"))]; K += [9] * (len(A) - na)
    A = np.array(A, dtype=object); K = np.array(K); ok = ~shapely.is_empty(A); A, K = A[ok], K[ok]; tree = shapely.STRtree(A)
    edges = cp.read_map(os.path.join(res, "charlotte_city.bytes"))[2]
    lines = [shapely.LineString(e["pts"]) for e in edges if len(e["pts"]) > 1 and not e["tunnel"]]; roads = shapely.STRtree(lines)
    print("%d outlines, %d buildings, %d streets  %.0f s" % ((K < 9).sum(), (K == 9).sum(), len(lines), time.time() - t0), flush=True)
    B = shapely.bounds(A[K < 9]); C = 128.0; x0, z0, x1, z1 = [float(v) for v in a.box.split(",")] if a.box else (B[:, 0].min(), B[:, 1].min(), B[:, 2].max(), B[:, 3].max())
    F = []; st = collections.Counter(); ISLES = []
    for ix in range(int(np.floor(x0 / C)), int(np.floor(x1 / C)) + 1):
        if ix % 10 == 0: print("column %d of %d..%d, %d fillers, %.0f s" % (ix, np.floor(x0 / C), np.floor(x1 / C), len(F), time.time() - t0), flush=True)
        for iz in range(int(np.floor(z0 / C)), int(np.floor(z1 / C)) + 1):
            cell = shapely.box(ix * C, iz * C, ix * C + C, iz * C + C); wide = shapely.box(ix * C - 20, iz * C - 20, ix * C + C + 20, iz * C + C + 20)
            ids = tree.query(wide, predicate="intersects")
            if not len(ids) or not (K[ids] < 9).any() or not len(roads.query(cell, predicate="dwithin", distance=NEAR_ROAD)): continue
            H = shapely.union_all(shapely.intersection(A[ids], wide), grid_size=0.01)
            gap = H.buffer(R, quad_segs=3).buffer(-R, quad_segs=3).difference(H)
            isles = [shapely.Polygon(h) for q in parts(H) for h in q.interiors]
            isles = [(h, h.buffer(-0.5 * ISLE_W, quad_segs=3).buffer(0.5 * ISLE_W, quad_segs=3)) for h in isles if h.area < 60]
            isles = [(h, c) for h, c in isles if not c.is_empty and h.intersection(gap).area > 0.5 * h.area]
            if isles: gap = gap.difference(shapely.union_all([c for _, c in isles]))
            if BED_M2 > 0 and not gap.is_empty:      # a bed that is tied to the next lawn by a thread along a wall is no island on the plan, and as real as one
                U = wide.difference(H).buffer(-0.5 * ISLE_W, quad_segs=3)
                beds = [q for q in (p.buffer(0.5 * ISLE_W, quad_segs=3) for p in parts(U)) if BED_M2 <= q.area < 60 and q.intersection(gap).area > 0.7 * q.area]
                if beds: gap = gap.difference(shapely.union_all(beds)); st["beds kept"] += sum(ix * C <= q.centroid.x < ix * C + C and iz * C <= q.centroid.y < iz * C + C for q in beds)
                for q in beds:
                    m = q.centroid
                    if ix * C <= m.x < ix * C + C and iz * C <= m.y < iz * C + C: ISLES.append((m.x, m.y, -q.area))
            for h, c in isles:
                m = h.representative_point()
                if ix * C <= m.x < ix * C + C and iz * C <= m.y < iz * C + C: st["islands kept"] += 1; ISLES.append((m.x, m.y, h.area))
            tap = None
            if END_W > STRIP_W and not gap.is_empty:
                U = wide.difference(H); U2 = U.buffer(-0.5 * END_W, quad_segs=4).buffer(0.5 * END_W, quad_segs=4)
                near = shapely.STRtree(parts(U2)); tp = [q for q in parts(U.difference(U2)) if q.area > 0.12 and len(near.query(q, predicate="dwithin", distance=0.02)) and taper(q, near)]
                tp = [q for q in tp if q.intersection(gap).area > 0.6 * q.area]
                if tp: tap = shapely.union_all(tp).buffer(0.02, quad_segs=1); st["points of beds paved"] += sum(ix * C <= q.centroid.x < ix * C + C and iz * C <= q.centroid.y < iz * C + C for q in tp)
            for f in parts(gap):
                if f.area < MIN_M2: continue
                core = f.buffer(-0.5 * STRIP_W, quad_segs=2).buffer(0.5 * STRIP_W, quad_segs=2)
                for c in parts(core):      # a real planting strip stays (its pointed ends do not)
                    w = shapely.minimum_rotated_rectangle(c); e = np.asarray(w.exterior.coords) if w.geom_type == "Polygon" else np.zeros((3, 2))
                    if max(np.hypot(*(e[1] - e[0])), np.hypot(*(e[2] - e[1]))) <= STRIP_L: continue
                    if tap is not None: c = c.difference(tap)
                    f = f.difference(c); st["strips kept"] += 1
                for q in parts(f):
                    m = q.representative_point()
                    if q.area < MIN_M2: continue
                    if not (ix * C <= m.x < ix * C + C and iz * C <= m.y < iz * C + C): continue     # (each filler once: the cell that holds its middle)
                    n = tree.query(q, predicate="dwithin", distance=0.08); n = n[K[n] < 9]
                    if not len(n) or not len(roads.query(q, predicate="dwithin", distance=NEAR_ROAD)): st["no lot beside"] += 1; continue
                    # the paving it shares the longest edge with
                    band = q.buffer(0.1); L = {}
                    for i in n: L[K[i]] = L.get(K[i], 0) + A[i].boundary.intersection(band).length
                    k = 1 if max(L, key=L.get) < 2 else 3
                    g = q.buffer(OVER, join_style="mitre").simplify(0.03)
                    for g in parts(g):
                        F.append((k, shapely.geometry.polygon.orient(g, 1.0))); st["asphalt" if k == 1 else "concrete"] += 1; st["m2"] += g.area
    out = bytearray(b) + struct.pack("<4si", b"FILL", len(F))
    for k, g in F:
        out += pack(k, g)
    if a.isles: open(a.isles, "w").writelines("%.1f,%.1f,%.1f\n" % i for i in ISLES)
    open(a.out, "wb").write(out); print(len(F), "fillers", {k: round(v) for k, v in st.items()}, "%d corners" % sum(len(g.exterior.coords) - 1 for _, g in F), "%.0f s" % (time.time() - t0))
    thin(a.out, a.out, (a.isles or a.out) + ".bodies")

if __name__ == "__main__": main()

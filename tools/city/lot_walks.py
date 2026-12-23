# ROADSALL-16: the paved Uptown disc's private WALKS AND PLAZAS, taken out of the surveyed car parks.
#
#   py -3 tools\city\lot_walks.py <charlotte_lotplan.bytes> <out lotplan.bytes> [--map <charlotte_city.bytes>]
#
# The county's "Impervious - Commercial, Paved" holds every paved surface of a parcel: car parks, but also the strip
# behind the public walk, plaza paths and planters' rings. The game lays the whole class in the lots' asphalt. Uptown,
# where the block itself is paved, those strips stood as dark slivers in the concrete (n5507, n8590, n14362, n1235).
# Inside the disc CityMeshes.PavedRule paves (1000 m round the map's uptown point), and only there:
#   * a surveyed paving polygon keeps, as asphalt, what is WIDE_M wide or more (a row of stalls and its aisle; planters
#     do not count against it) and CORE_M2 large or more;
#   * the rest of it becomes kind 3: a private walk, laid in the ground's pavement concrete (no kerb of its own);
#   * a mouth (a curb cut and apron) stays only where it leads to asphalt: at the mouth itself, or straight on over the
#     same polygon within THROUGH_M. A mouth onto a walk or a plaza was a driveway to nowhere;
#   * a piece of the map's own lots that was trimmed to the survey loses its strips the same way (the block's paving
#     stays there), unless nothing of the lot would be left.
# In the whole city: such a trimmed piece was cut to the survey GROWN 1 m, and that metre lay as a strip of asphalt outside
# the surveyed lot's own kerb: the metre round every laid polygon is taken out of it. A map lot the survey (grown 1 m) covers to 90 %
# or more was never trimmed at all and stuck out the same way (n1547: the surveyed lot's kerb broke off wherever the map's
# lot lay behind it, "against another lot"): it is trimmed here.
# Same file format as survey_lots.py's ("PLOT" v1). A plan that already holds kind 3 is copied as it is. Offline.
import math, os, struct, sys

import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon

DISC_M, WIDE_M, CORE_M2, THROUGH_M, WALK_M2 = 1000.0, 10.0, 250.0, 25.0, 2.0
PLANTER_M2, CRUMB_M2 = 150.0, 60.0
HERE = os.path.dirname(os.path.abspath(__file__))


def polys_of(g):
    if g.is_empty: return []
    if g.geom_type == "Polygon": return [g]
    return [q for q in getattr(g, "geoms", []) for q in polys_of(q)]


def valid(g):
    return g if g.is_valid else g.buffer(0)


def wide(g):
    # judged with its planters filled (an aisle between two of them is not a walk); what the test cuts off a car park's
    # corners in crumbs goes back to it
    f = shapely.union_all([Polygon(q.exterior, [h for h in q.interiors if Polygon(h).area > PLANTER_M2]) for q in polys_of(g)])
    r = 0.5 * WIDE_M - 0.05
    c = f.buffer(-r, join_style="mitre").buffer(r + 0.02, join_style="mitre")
    c = [q for q in polys_of(c) if q.area >= CORE_M2]
    if not c: return Polygon()
    core = shapely.union_all(c).intersection(g); near = core.buffer(0.1)
    back = [q for q in polys_of(g.difference(core)) if q.area < CRUMB_M2 and q.intersects(near)]
    return valid(shapely.union_all([core] + [q.buffer(0.03) for q in back]).intersection(g))


def uptown(path):
    b = open(path, "rb").read(); n = struct.unpack_from("<Iii", b, 0)[2]
    for i in range(n):
        t, o, _ = struct.unpack_from("<4sii", b, 12 + 12 * i)
        if t == b"META":
            k = s = 0
            while True:
                c = b[o]; o += 1; k |= (c & 127) << s; s += 7
                if not c & 128: break
            return struct.unpack_from("<ff", b, o + k)
    raise SystemExit("no META in " + path)


def rings_of(p):
    p = shapely.geometry.polygon.orient(p, 1.0)
    out = []
    for r in [p.exterior] + list(p.interiors):
        c = np.asarray(r.coords, dtype="<f4")[:-1]
        if len(c) >= 3: out.append(c)
    return out


def pack_rings(rs):
    return struct.pack("<H", len(rs)) + b"".join(struct.pack("<H", len(r)) + r.astype("<f4").tobytes() for r in rs)


def main():
    a = sys.argv[1:]
    mp = os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes")
    if "--map" in a: i = a.index("--map"); mp = a[i + 1]; del a[i:i + 2]
    src, dst = a
    sys.path.insert(0, HERE); import lanes_census, survey_lots
    edges = lanes_census.read_city(mp)[1]
    disc = Point(*uptown(mp)).buffer(DISC_M, 64)
    b = open(src, "rb").read(); p = 0

    def take(f):
        nonlocal p
        v = struct.unpack_from("<" + f, b, p); p += struct.calcsize("<" + f); return v

    def rings():
        nonlocal p
        out = []
        for _ in range(take("H")[0]):
            m, = take("H"); out.append(np.frombuffer(b, "<f4", 2 * m, p).reshape(-1, 2)); p += 8 * m
        return out

    if b[:4] != b"PLOT": raise SystemExit("not a lot plan: " + src)
    p = 12; gw, gh = struct.unpack_from("<ii", b, p + 12); p += 20 + (gw * gh + 7) // 8
    head = b[:p]
    st = dict(polys=0, asphalt=0, m2_before=0.0, m2_asphalt=0.0, m2_walk=0.0, mouths=0, gone=0, onward=0, trims=0, rims=0, untrimmed=0, kept_on=0, rim_m2=0.0)
    new, pieces = [], {}   # the new polygons (raw bytes); old index -> [(new index, kind, shape)] where it was split
    first = {}; had = False; shapes = []
    n, = take("i")
    for i in range(n):
        q0 = p; kind, = take("B"); rs = rings(); nr, = take("B"); runs = b[p:p + 17 * nr]; p += 17 * nr
        had |= kind == 3
        g = valid(Polygon(rs[0], [r for r in rs[1:] if len(r) >= 3])) if rs and len(rs[0]) >= 3 else None
        if g is not None: shapes.append(g)
        if g is None or kind != 1 or not g.intersects(disc):
            first[i] = len(new); new.append(b[q0:p]); continue
        st["polys"] += 1; inn = g.intersection(disc)
        # judged whole (a car park across the disc's edge is not cut thin by it); outside the disc nothing is taken
        core = wide(g); walk = inn.difference(core); keep = g.difference(walk)
        st["m2_before"] += inn.area
        out = [(1, q) for q in polys_of(keep) if q.area >= WALK_M2] + [(3, q) for q in polys_of(walk) if q.area >= WALK_M2]
        if not any(k == 3 for k, _ in out):
            first[i] = len(new); new.append(b[q0:p]); st["asphalt"] += 1; st["m2_asphalt"] += inn.area; continue
        big = max((q.area for k, q in out if k == 1), default=0.0); got = []
        for k, q in out:
            own = k == 1 and q.area == big
            got.append((len(new), k, q))
            new.append(struct.pack("<B", k) + pack_rings(rings_of(q)) + (struct.pack("<B", nr) + runs if own else b"\0"))
            st["asphalt" if k == 1 else "walks"] = st.get("asphalt" if k == 1 else "walks", 0) + 1
            st["m2_asphalt" if k == 1 else "m2_walk"] += q.intersection(disc).area
        pieces[i] = got
    mouths = []
    for _ in range(take("i")[0]):
        m = list(take("iifbffffB"))
        if m[0] not in pieces:
            m[0] = first[m[0]]; mouths.append(m); continue
        st["mouths"] += 1; e = edges[m[1]]; pts, ss = e["pts"], e["s"]
        k = 1
        while k < len(ss) - 1 and ss[k] < m[2]: k += 1
        (x0, z0), (x1, z1) = pts[k - 1], pts[k]; L = math.dist(pts[k - 1], pts[k]) or 1.0
        t = (m[2] - ss[k - 1]) / L; ux, uz = (x1 - x0) / L, (z1 - z0) / L
        nx, nz = (-uz, ux) if m[3] > 0 else (uz, -ux); qx, qz = x0 + ux * L * t, z0 + uz * L * t
        at = lambda d: Point(qx + nx * d, qz + nz * d)
        best = None
        for idx, kd, g in pieces[m[0]]:
            if kd != 1: continue
            d = LineString([at(m[5] - 0.5), at(m[5] + THROUGH_M)]).intersection(g)
            if not d.is_empty:
                far = at(0.0).distance(d)
                if best is None or far < best[0]: best = (far, idx)
        if best is None:
            near = min(((at(m[5] + 0.5).distance(g), idx) for idx, kd, g in pieces[m[0]] if kd == 1), default=(9e9, -1))
            if near[0] <= 2.0: best = (m[5], near[1])
        # over what lies between, the way must run on this polygon's own paving
        if best is not None and best[0] > m[5] + 1.5:
            line = LineString([at(m[5] + 0.5), at(best[0])]); own = shapely.union_all([g for _, _, g in pieces[m[0]]]).buffer(0.3)
            if line.intersection(own).length < 0.9 * line.length: best = None
            else: st["onward"] += 1
        if best is None: st["gone"] += 1; continue
        m[0] = best[1]; mouths.append(m)
    trims = []; laid = shapely.STRtree(shapes); done = set()
    for _ in range(take("i")[0]):
        li, np_ = take("iH"); ps = [rings() for _ in range(np_)]
        gs = [valid(Polygon(r[0], [h for h in r[1:] if len(h) >= 3])) for r in ps]
        a0 = sum(g.area for g in gs); cut = []
        for g in gs:
            near = [shapes[k] for k in laid.query(g, predicate="dwithin", distance=1.2)]
            if near:
                u = shapely.union_all(near); g = g.difference(u.buffer(1.05, join_style="mitre").difference(u))
            cut += [q.simplify(0.05, preserve_topology=True) for q in polys_of(g) if q.area >= WALK_M2 and not q.buffer(-0.3).is_empty]
        if cut and sum(g.area for g in cut) < a0 - 0.5:
            st["rims"] += 1; st["rim_m2"] += a0 - sum(g.area for g in cut); gs = cut; ps = [rings_of(q) for q in gs]
        if any(g.intersects(disc) for g in gs):
            out = []
            for g in gs: out += [q for q in polys_of(g.difference(g.intersection(disc).difference(wide(g)))) if q.area >= WALK_M2]
            if out and sum(q.area for q in out) < sum(g.area for g in gs) - 1.0:
                st["trims"] += 1; ps = [rings_of(q) for q in out]
        trims.append(struct.pack("<iH", li, len(ps)) + b"".join(pack_rings(r) for r in ps))
        done.add(li)
    if p != len(b): raise SystemExit("read %d of %d bytes" % (p, len(b)))
    for li, g in enumerate(survey_lots.read_lots(mp)):
        if g is None or g.is_empty or li in done or g.area < 30.0: continue
        near = [shapes[k] for k in laid.query(g, predicate="dwithin", distance=1.2)]
        if not near: continue
        u = shapely.union_all(near)
        # (survey_lots.py's own measure, the survey grown 1 m: what it left alone as covered is what is trimmed here)
        if g.intersection(u.buffer(1.0, join_style="mitre")).area < 0.9 * g.area: continue
        # what the survey leaves out inside a lot (a planter, a building) is not the map lot's to pave either
        full = shapely.union_all([Polygon(q.exterior) for q in polys_of(u)])
        ring = u.buffer(1.05, join_style="mitre")
        # the rim goes where land lies behind it; where the lot's paving runs on past it (out to the street, at an entrance)
        # it stays, or a strip of concrete lay across the way in (n1547)
        on = [q for q in polys_of(g.difference(ring.union(full))) if q.area >= 20.0 and not q.buffer(-0.6).is_empty]
        h = g.intersection(u)
        if on:
            far = shapely.union_all(on); st["kept_on"] += 1
            h = shapely.union_all([h.buffer(0.01), far.buffer(0.01), g.intersection(ring).difference(full.difference(u)).intersection(far.buffer(1.3)).buffer(0.01)]).intersection(g)
        qs = [q.simplify(0.05, preserve_topology=True) for q in polys_of(h) if q.area >= 20.0 and not q.buffer(-0.6).is_empty]
        if not qs or g.area - sum(q.area for q in qs) < 0.5: continue
        st["untrimmed"] += 1; st["rim_m2"] += g.area - sum(q.area for q in qs)
        trims.append(struct.pack("<iH", li, len(qs)) + b"".join(pack_rings(rings_of(q)) for q in qs))
    if had: open(dst, "wb").write(b); print("already split, copied: " + dst); return
    o = head + struct.pack("<i", len(new)) + b"".join(new) + struct.pack("<i", len(mouths))
    o += b"".join(struct.pack("<iifbffffB", *m) for m in mouths) + struct.pack("<i", len(trims)) + b"".join(trims)
    open(dst, "wb").write(o)
    print("wrote %s (%d bytes, %d polygons, %d mouths): %s" % (dst, len(o), len(new), len(mouths), {k: round(v) for k, v in st.items()}))


if __name__ == "__main__":
    main()

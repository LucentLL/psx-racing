# ROADSALL (12-23): WHICH SURVEYED PAVING IS A CAR PARK. The county's "Impervious - Commercial, Paved" is every paved surface
# of a parcel; the game laid all of it in the lots' asphalt, so the plazas at Trade and Tryon stood as dark lots with ragged
# edges. A polygon stays asphalt only where something says that cars stand there or drive over it:
#   osm      the map's own parking (LOTS: OpenStreetMap amenity=parking) covers a fifth of it or 150 m2;
#   photo    an aerial photograph shows cars, stalls or a drive on it (lots_photo_cars.tsv, read by eye: every piece of
#            250 m2 or more inside I-277 without mapped parking, 152 of them);
# and outside the I-277 / I-77 loop also
#   finger   its own paving reaches a street in a throat of 16 m or less and is 1.6 times as wide behind it: a way in;
#   parcel   half of it lies in a mapped commercial, retail or industrial parcel (the game's own yards there are asphalt);
#   joined   it runs on over 4 m or more into a piece that is one of these;
#   large    it has 700 m2 or more (30 such pieces drawn at random, looked up on the photographs: 26 car parks, yards or drives).
# Everything else becomes kind 3: light paving, flat, without a kerb. Inside the loop its mouths go with it (a plaza has no
# curb cut); outside they stay (a town house's concrete drive).
#   py -3 tools\city\lot_cars.py <lotplan.bytes from lot_walks.py> <out> [--map <charlotte_city.bytes>] [--tsv <table>]
# Same file format ("PLOT" v1). Run after lot_walks.py. Offline.
import collections, math, os, struct, sys

import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
OSM_PART, OSM_M2, LARGE_M2, THROAT_M = 0.2, 150.0, 700.0, 16.0
SLIT_M = 1.5   # inside the loop: ground between light paving narrower than this is paved too (no slivers and spikes of grass on a plaza)
SQUARE = (-2310.0, 4739.0)
RING = ("I-277", "I-77", "John Belk Freeway", "Brookshire Freeway")


def valid(g): return g if g.is_valid else g.buffer(0)


def loop_of(edges):
    u = shapely.union_all([LineString(e["pts"]).buffer(14) for e in edges if e["name"] in RING and len(e["pts"]) > 1])
    for g in getattr(u, "geoms", [u]):
        for r in g.interiors:
            if Polygon(r).contains(Point(SQUARE)): return Polygon(r)
    raise SystemExit("the freeway loop does not close")


def parcels(path):
    b = open(path, "rb").read(); n, = struct.unpack_from("<i", b, 8); p = 12; out = []
    for _ in range(n):
        k, fl, c = struct.unpack_from("<BBH", b, p); o = struct.unpack_from("<ff", b, p + 4); p += 12
        d = np.frombuffer(b, "<i2", 2 * c, p).reshape(-1, 2) * 0.1 + np.array(o); p += 4 * c
        if fl == 0 and c > 2: out.append(valid(Polygon(d)))
    return out


def throat(e, m, g):
    import lot_walks
    x, z, ux, uz, nx, nz = lot_walks.foot({m[1]: e}, m); sp = m[7] - m[6]
    if m[8] & 1 or sp > 14: return False

    def width(d):
        ln = LineString([(x + nx * d - ux * 60, z + nz * d - uz * 60), (x + nx * d + ux * 60, z + nz * d + uz * 60)]).intersection(g); best = 0.0
        for q in getattr(ln, "geoms", [ln]):
            if q.geom_type != "LineString" or q.is_empty: continue
            t = [(c[0] - x) * ux + (c[1] - z) * uz for c in q.coords]
            if min(t) <= m[4] + 2 and max(t) >= -m[4] - 2: best = max(best, max(t) - min(t))
        return best
    w0 = max(2.5, width(m[5] + 1.5)); w = max(width(m[5] + d) for d in (6, 10, 15, 20))
    return w >= 1.6 * w0 and w >= 12 and w0 <= THROAT_M


def main():
    a = sys.argv[1:]; mp = os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes"); tsv = None
    if "--map" in a: i = a.index("--map"); mp = a[i + 1]; del a[i:i + 2]
    if "--tsv" in a: i = a.index("--tsv"); tsv = a[i + 1]; del a[i:i + 2]
    src, dst = a; import lanes_census, survey_lots
    edges = lanes_census.read_city(mp)[1]; loop = loop_of(edges)
    osm = [g for g in survey_lots.read_lots(mp) if g is not None and not g.is_empty]; ot = shapely.STRtree(osm)
    pr = parcels(os.path.join(os.path.dirname(mp), "charlotte_landuse.bytes")); pt = shapely.STRtree(pr)
    cars = [Point(float(q.split("\t")[0]), float(q.split("\t")[1])) for q in open(os.path.join(HERE, "lots_photo_cars.tsv"), encoding="utf-8") if q.strip() and q[0] != "#"]
    b = bytearray(open(src, "rb").read()); p = 0
    if b[:4] != b"PLOT": raise SystemExit("not a lot plan: " + src)
    gw, gh = struct.unpack_from("<ii", b, 24); p = 32 + (gw * gh + 7) // 8; n, = struct.unpack_from("<i", b, p); p += 4; G = {}; at = {}; W3 = {}
    for i in range(n):
        q0 = p; k = b[p]; nr, = struct.unpack_from("<H", b, p + 1); p += 3; rs = []
        for _ in range(nr): m, = struct.unpack_from("<H", b, p); rs.append(np.frombuffer(bytes(b[p + 2:p + 2 + 8 * m]), "<f4").reshape(-1, 2)); p += 2 + 8 * m
        r0 = p; p += 1 + 17 * b[p]
        if k == 3 and rs and len(rs[0]) > 2: W3[i] = valid(Polygon(rs[0], [r for r in rs[1:] if len(r) > 2]))
        if k == 1 and rs and len(rs[0]) > 2: G[i] = valid(Polygon(rs[0], [r for r in rs[1:] if len(r) > 2])); at[i] = (q0, r0, p)
    pm = p; nm, = struct.unpack_from("<i", b, p); p += 4; M = [struct.unpack_from("<iifbffffB", b, p + 30 * i) for i in range(nm)]; p += 30 * nm
    way = set(m[0] for m in M if m[0] in G and throat(edges[m[1]], m, G[m[0]]))
    why = {}; inn = {}
    for i, g in G.items():
        o = sum(osm[j].intersection(g).area for j in ot.query(g, predicate="intersects")); inn[i] = loop.contains(g.representative_point())
        if o >= OSM_PART * g.area or o > OSM_M2: why[i] = "osm"
        elif any(g.contains(c) for c in cars): why[i] = "photo"
        elif inn[i]: why[i] = "light"
        elif i in way: why[i] = "finger"
        elif sum(pr[j].intersection(g).area for j in pt.query(g, predicate="intersects")) >= 0.5 * g.area: why[i] = "parcel"
        else: why[i] = "light"
    ix = list(G); tr = shapely.STRtree([G[i] for i in ix]); front = [i for i in ix if why[i] != "light" and not inn[i]]
    while front:
        nx = []
        for i in front:
            for q in tr.query(G[i], predicate="dwithin", distance=1.0):
                j = ix[q]
                if why[j] == "light" and not inn[j] and G[j].boundary.intersection(G[i].buffer(1.2)).length >= 4.0: why[j] = "joined"; nx.append(j)
        front = nx
    for i in ix:
        if why[i] == "light" and not inn[i] and G[i].area >= LARGE_M2: why[i] = "large"
    # one plaza, not its survey's pieces: the slits and spikes between and in the light pieces inside the loop go to the piece they touch most
    lit = {i: G[i] for i in ix if why[i] == "light" and inn[i]}; lit.update({i: g for i, g in W3.items() if loop.contains(g.representative_point())}); new = {}
    if lit:
        li = list(lit); u = shapely.union_all([lit[i] for i in li]); r = 0.5 * SLIT_M; hard = shapely.union_all([G[i] for i in ix if i not in lit and inn[i]]).buffer(0.05)
        gap = u.buffer(r).buffer(-r - 0.01).difference(u).difference(hard); lt = shapely.STRtree([lit[i] for i in li]); add = {}
        for q in getattr(gap, "geoms", [gap]):
            if q.geom_type != "Polygon" or q.area < 0.05: continue
            z = q.buffer(0.03); best = max(((lit[li[j]].intersection(z).area, li[j]) for j in lt.query(z, predicate="intersects")), default=None)
            if best: add.setdefault(best[1], []).append(z)
        for i, zs in add.items():
            g = shapely.union_all([lit[i]] + zs).difference(hard).simplify(0.05); g = max(getattr(g, "geoms", [g]), key=lambda q: q.area)
            if g.geom_type == "Polygon" and g.is_valid and g.area >= lit[i].area - 0.5: new[i] = g
        print("inside the loop: %.0f m2 of slits and spikes between light paving closed, %d pieces" % (sum(new[i].area - lit[i].area for i in new), len(new)))
    def rings(g):
        rs = [g.exterior] + [h for h in g.interiors if Polygon(h).area >= 1.0]; o = struct.pack("<H", len(rs))
        for r in rs: c = np.asarray(r.coords, "<f4")[:-1]; o += struct.pack("<H", len(c)) + c.tobytes()
        return o
    out = bytearray(b[:struct.calcsize("<4siifiiii") + (gw * gh + 7) // 8]); out += struct.pack("<i", n); p = len(out)
    # the polygons as they are; a light one gets kind 3 and loses its stalls
    for i in range(n):
        q0 = p; nr, = struct.unpack_from("<H", b, p + 1); p += 3
        for _ in range(nr): p += 2 + 8 * struct.unpack_from("<H", b, p)[0]
        r0 = p; p += 1 + 17 * b[p]
        if i in new: out += b"\3" + rings(new[i]) + b"\0"; continue
        out += b"\3" + b[q0 + 1:r0] + b"\0" if why.get(i) == "light" else b[q0:p]
    keep = [m for m in M if not (why.get(m[0]) == "light" and inn[m[0]])]
    out += struct.pack("<i", len(keep)) + b"".join(struct.pack("<iifbffffB", *m) for m in keep) + b[pm + 4 + 30 * nm:]
    open(dst, "wb").write(out)
    for nme, sel in (("inside I-277", True), ("the rest of the city", False)):
        c = collections.Counter(); s = collections.Counter()
        for i, w in why.items():
            if inn[i] == sel: c[w] += 1; s[w] += G[i].area
        print("%s: %s" % (nme, ", ".join("%s %d (%.2f km2)" % (k, c[k], s[k] / 1e6) for k in sorted(c, key=lambda k: -s[k]))))
    print("wrote %s (%d bytes), mouths %d -> %d" % (dst, len(out), nm, len(keep)))
    if tsv:
        with open(tsv, "w") as f:
            f.write("poly\tloop\twhy\tm2\tx\tz\n")
            for i, w in why.items(): c = G[i].representative_point(); f.write("%d\t%d\t%s\t%.0f\t%.1f\t%.1f\n" % (i, inn[i], w, G[i].area, c.x, c.y))


if __name__ == "__main__":
    main()

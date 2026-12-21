# TRUTH-1220: the county's surveyed pavement, per map junction, in city metres.
#
#   py -3 tools\city\county_pavement.py --gpkg <Impervious_RightOfWay.gpkg> [--map <charlotte_city.bytes>]
#          [--places <fc_places_all.tsv>] [--out <dir>] [--limit n]
#
# Reads the LOCAL copy of Mecklenburg County GIS "Impervious - Edge of Pavement" (EPSG:2264, NC State Plane, US survey
# feet; subthemes Edge-of-Pavement and Sidewalk), unions the Edge-of-Pavement polygons (one polygon per named road, so a
# seam crosses every side street's mouth until unioned), reprojects to the city frame of tools/city/export_osm.mjs
# (x = (lon - LON0) * 111320 cos LAT0, z = (lat - LAT0) * 111132), simplifies to 5 cm, and writes for every map junction
# (a node with 3 or more arms, numbered as CityMap numbers map.nodes) the pavement within the junction's disc with its
# holes, the sidewalk rings, the kerb-return radii it can measure, and a quality flag.
#
# THE DATA STAYS OUT OF THE REPO: the county's terms allow reuse in a product but not redistribution of the data, and
# this repository is public. Default output: C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked\ (outside the repo).
# The staged copy in a Unity project (Assets/PSXRacing/Resources/county_pavement.bytes) is gitignored; the game ships only
# meshes built from it. Credit: Mecklenburg County GIS. Never query the county's live map services.
#
# Output (format: see the FORMAT note at the bottom of this file):
#   county_pavement.bytes   flat little-endian binary, one record per junction
#   county_pavement.tsv     one row per junction (node, x, z, kind, quality, reason, areas, radii)
#   coverage.txt            junctions usable by kind; road length with a county edge, by class
#
# Kinds: the census rule of Editor/CityRefSpots.FaultCensus.cs FcPlaces (T, branch, crossing, merge, split, ramp nose).
# Given --places (that tool's fc_places_all.tsv, PSX_FC_ALL=1) its kind and disc radius are used as they are; without it
# the same rule is applied here with the exporter's widths (the game's road profiles may differ by a few decimetres).
import argparse, math, os, sqlite3, struct, sys, time
from collections import Counter, defaultdict

import numpy as np
import shapely
from shapely import wkb
from shapely.geometry import Point, Polygon, MultiPolygon, LineString
from shapely.ops import unary_union

# ---------------------------------------------------------------- the city frame (export_osm.mjs L178-179)
LAT0, LON0 = 35.18456015184093, -80.81770185962013
M_LAT = 111132.0
M_LON = 111320.0 * math.cos(math.radians(LAT0))

# ---------------------------------------------------------------- EPSG:2264, NAD83 / North Carolina (ftUS), LCC 2SP
_A = 6378137.0
_F = 1 / 298.257222101            # GRS80
_E = math.sqrt(_F * (2 - _F))
_FT = 1200.0 / 3937.0             # US survey foot
_PHI1, _PHI2, _PHI0 = math.radians(36 + 10 / 60), math.radians(34 + 20 / 60), math.radians(33 + 45 / 60)
_LAM0 = math.radians(-79.0)
_FE, _FN = 609601.2192, 0.0       # metres (2,000,000 ftUS)


def _m(phi):
    return math.cos(phi) / math.sqrt(1 - (_E * math.sin(phi)) ** 2)


def _t(phi):
    s = math.sin(phi)
    return math.tan(math.pi / 4 - phi / 2) / ((1 - _E * s) / (1 + _E * s)) ** (_E / 2)


_N = (math.log(_m(_PHI1)) - math.log(_m(_PHI2))) / (math.log(_t(_PHI1)) - math.log(_t(_PHI2)))
_FF = _m(_PHI1) / (_N * _t(_PHI1) ** _N)
_RHO0 = _A * _FF * _t(_PHI0) ** _N


def sp_to_ll(xft, yft):
    """State plane (ftUS arrays) -> lat, lon degrees (NAD83; taken as WGS84, as OSM is: about 1 m, measured below)."""
    x = np.asarray(xft, dtype=np.float64) * _FT - _FE
    y = _RHO0 - (np.asarray(yft, dtype=np.float64) * _FT - _FN)
    rho = np.sign(_N) * np.sqrt(x * x + y * y)
    t = (rho / (_A * _FF)) ** (1 / _N)
    theta = np.arctan2(x, y)
    lam = theta / _N + _LAM0
    phi = np.pi / 2 - 2 * np.arctan(t)
    for _ in range(8):
        s = np.sin(phi)
        phi = np.pi / 2 - 2 * np.arctan(t * ((1 - _E * s) / (1 + _E * s)) ** (_E / 2))
    return np.degrees(phi), np.degrees(lam)


def ll_to_sp(lat, lon):
    phi, lam = np.radians(np.asarray(lat, dtype=np.float64)), np.radians(np.asarray(lon, dtype=np.float64))
    s = np.sin(phi)
    t = np.tan(np.pi / 4 - phi / 2) / ((1 - _E * s) / (1 + _E * s)) ** (_E / 2)
    rho = _A * _FF * t ** _N
    th = _N * (lam - _LAM0)
    return (_FE + rho * np.sin(th)) / _FT, (_FN + _RHO0 - rho * np.cos(th)) / _FT


def ll_to_city(lat, lon):
    return (np.asarray(lon) - LON0) * M_LON, (np.asarray(lat) - LAT0) * M_LAT


def city_to_ll(x, z):
    return LAT0 + np.asarray(z) / M_LAT, LON0 + np.asarray(x) / M_LON


def sp_to_city_xy(xy):
    lat, lon = sp_to_ll(xy[:, 0], xy[:, 1])
    x, z = ll_to_city(lat, lon)
    return np.column_stack([x, z])


def city_to_sp(x, z):
    lat, lon = city_to_ll(x, z)
    return ll_to_sp(lat, lon)


# ---------------------------------------------------------------- the GeoPackage
def gpkg_geom(blob):
    """GeoPackage binary (header + WKB) -> shapely geometry."""
    flags = blob[3]
    env = (flags >> 1) & 7
    off = 8 + (0, 32, 48, 48, 64)[env]
    return wkb.loads(bytes(blob[off:]))


class County:
    """The county file, read only, queried by city-metre boxes through its own rtree."""

    def __init__(self, path):
        uri = "file:" + path.replace("\\", "/") + "?mode=ro"
        self.db = sqlite3.connect(uri, uri=True)
        self.tn = self.db.execute("select table_name from gpkg_contents where data_type='features'").fetchone()[0]
        cols = [r[1] for r in self.db.execute('pragma table_info("%s")' % self.tn)]
        self.namecol = "t.ldplanname" if "ldplanname" in cols else "NULL"   # (the county's other impervious layers have no road name)
        self.cache = {}

    def query(self, x0, z0, x1, z1, subtheme=None):
        """Polygons (city metres) whose box meets the city box; list of (subtheme, name, geom)."""
        xs, ys = city_to_sp(np.array([x0, x1, x0, x1]), np.array([z0, z0, z1, z1]))
        q = ('select t.OBJECTID, t.subtheme, %s, t.shape from "%s" t join "rtree_%s_shape" r on t.OBJECTID = r.id '
             'where r.maxx >= ? and r.minx <= ? and r.maxy >= ? and r.miny <= ?' % (self.namecol, self.tn, self.tn))
        out = []
        for oid, sub, name, blob in self.db.execute(q, (float(xs.min()), float(xs.max()), float(ys.min()), float(ys.max()))):
            if subtheme and sub != subtheme:
                continue
            g = self.cache.get(oid)
            if g is None:
                g = shapely.transform(gpkg_geom(blob), sp_to_city_xy)
                if not g.is_valid:
                    g = g.buffer(0)
                self.cache[oid] = g
            out.append((sub, name, g))
        return out

    def all(self):
        q = 'select OBJECTID, subtheme, ldplanname, shape from "%s"' % self.tn
        for oid, sub, name, blob in self.db.execute(q):
            g = shapely.transform(gpkg_geom(blob), sp_to_city_xy)
            if not g.is_valid:
                g = g.buffer(0)
            yield sub, name, g


# ---------------------------------------------------------------- the map (CityMap.Parse, PSXC version 2)
def _str(buf, pos):
    n, sh = 0, 0
    while True:
        b = buf[pos]; pos += 1
        n |= (b & 0x7F) << sh; sh += 7
        if b < 0x80:
            break
    return buf[pos:pos + n].decode("utf-8"), pos + n


def read_map(path):
    buf = open(path, "rb").read()
    magic, ver, nsec = struct.unpack_from("<IiI", buf, 0)
    if magic != 0x43585350 or ver != 2:
        raise SystemExit("not a PSXC v2 map: " + path)
    sec = {}
    for i in range(nsec):
        tag, off, ln = struct.unpack_from("<4sii", buf, 12 + 12 * i)
        sec[tag.decode("ascii")] = off
    p = sec["NODE"]; nn, = struct.unpack_from("<i", buf, p); p += 4
    nodes = np.zeros((nn, 2)); ctl = np.zeros(nn, dtype=np.int32)
    for i in range(nn):
        x, z, c = struct.unpack_from("<ffB", buf, p); p += 9
        nodes[i] = (x, z); ctl[i] = c
    p = sec["NAME"]; ns, = struct.unpack_from("<i", buf, p); p += 4
    names = []
    for i in range(ns):
        s, p = _str(buf, p); names.append(s)
    p = sec["EDGE"]; ne, = struct.unpack_from("<i", buf, p); p += 4
    edges = []
    for i in range(ne):
        a, b, ni, cls, fl, lanes, layer, w, shl, shr, spd, way, npt = struct.unpack_from("<iiiBBBbfffBIH", buf, p); p += 35
        edges.append(dict(a=a, b=b, name=names[ni], cls=cls, link=bool(fl & 1), oneway=bool(fl & 2), bridge=bool(fl & 4),
                          tunnel=bool(fl & 8), turn=bool(fl & 16), lanes=max(1, lanes), layer=layer, width=w, way=way, npt=npt))
    p = sec["PNTS"]; tot, = struct.unpack_from("<i", buf, p); p += 4
    allp = np.frombuffer(buf, dtype="<f4", count=2 * tot, offset=p).reshape(-1, 2).astype(np.float64)
    k = 0
    node_edges = [[] for _ in range(nn)]
    for i, e in enumerate(edges):
        e["pts"] = allp[k:k + e["npt"]]; k += e["npt"]
        if 0 <= e["a"] < nn: node_edges[e["a"]].append(i)
        if 0 <= e["b"] < nn and e["b"] != e["a"]: node_edges[e["b"]].append(i)
    return nodes, ctl, edges, node_edges


def _point_at(pts, s):
    d = np.hypot(*np.diff(pts, axis=0).T)
    acc = np.concatenate([[0], np.cumsum(d)])
    s = min(max(s, 0.0), acc[-1])
    i = min(np.searchsorted(acc, s, side="right") - 1, len(d) - 1)
    f = 0.0 if d[i] < 1e-9 else (s - acc[i]) / d[i]
    return pts[i] + (pts[i + 1] - pts[i]) * f, acc[-1]


def arms_of(nodes, edges, node_edges, n):
    """Per arm: (edge index, from-A, unit direction, half width), as FcArmOf."""
    arms = []
    for ei in node_edges[n]:
        e = edges[ei]
        if e["a"] == e["b"] or len(e["pts"]) < 2:
            continue
        pts = e["pts"] if e["a"] == n else e["pts"][::-1]
        L = float(np.sum(np.hypot(*np.diff(pts, axis=0).T)))
        if L < 1.0:
            continue
        q, _ = _point_at(pts, min(6.0, L * 0.5))
        v = q - nodes[n]; l = np.hypot(*v)
        arms.append(dict(edge=ei, pts=pts, L=L, dir=v / l if l > 1e-6 else np.array([0, 1.0]), half=e["width"] * 0.5,
                         oneway=e["oneway"], link=e["link"], out=(e["a"] == n)))
    return arms


def classify(arms):
    na = len(arms)
    if na < 3:
        return None, 0.0
    maxW = max(a["half"] * 2 for a in arms)
    allOne = all(a["oneway"] for a in arms); anyLink = any(a["link"] for a in arms)
    outs = sum(1 for a in arms if a["out"]); ins = na - outs
    ta = tb = -1; best = -0.866
    for i in range(na):
        for j in range(i + 1, na):
            dt = float(np.dot(arms[i]["dir"], arms[j]["dir"]))
            sc = dt - 0.002 * (arms[i]["half"] + arms[j]["half"])
            if dt < -0.866 and sc < best:
                best, ta, tb = sc, i, j
    if anyLink and allOne: kind = "ramp nose"
    elif allOne and na == 3 and ins == 1 and outs == 2: kind = "split"
    elif allOne and na == 3 and ins == 2 and outs == 1: kind = "merge"
    elif na == 3:
        kind = "T"
        if ta >= 0:
            side = 3 - ta - tb
            c = max(float(np.dot(arms[side]["dir"], arms[ta]["dir"])), float(np.dot(arms[side]["dir"], arms[tb]["dir"])))
            if c > 0.766: kind = "branch"
    else: kind = "crossing"
    return kind, min(max(maxW + 8.0, 14.0), 30.0)


KINDS = ["T", "branch", "crossing", "merge", "split", "ramp nose"]
Q_USABLE, Q_NONE, Q_MISALIGNED, Q_ARMS = 0, 1, 2, 3
Q_NAMES = ["usable", "no county polygon", "misaligned", "arms do not match"]


# ---------------------------------------------------------------- measures
def rings_of(g):
    """[(outer ring coords, [hole coords...]), ...] of a (multi)polygon."""
    out = []
    for p in getattr(g, "geoms", [g]):
        if p.is_empty or p.geom_type != "Polygon":
            continue
        out.append((np.asarray(p.exterior.coords)[:-1], [np.asarray(h.coords)[:-1] for h in p.interiors]))
    return out


def kerb_radii(pave, centre, R, step=0.5):
    """Kerb returns on the pavement edge inside the disc: runs where the edge turns 40 degrees or more at a steady rate.
    Radius = run length / turned angle. Returns [(radius m, turned degrees, mid x, mid z)]."""
    res = []
    disc = Point(centre).buffer(R * 0.95, 32)
    for poly in getattr(pave, "geoms", [pave]):
        if poly.geom_type != "Polygon":
            continue
        for ring in [poly.exterior] + list(poly.interiors):
            L = ring.length
            if L < 4:
                continue
            n = int(L / step)
            pts = np.array([ring.interpolate(i * step).coords[0] for i in range(n)])
            d = np.diff(np.vstack([pts, pts[:1]]), axis=0)
            h = np.unwrap(np.arctan2(d[:, 1], d[:, 0]))
            # local curvature from a 4 m window
            w = 4
            k = (np.roll(h, -w) - np.roll(h, w))
            k = (k + np.pi) % (2 * np.pi) - np.pi
            k /= (2 * w * step)
            inside = shapely.contains_xy(disc, pts[:, 0], pts[:, 1])
            curved = (np.abs(k) > 1 / 60.0) & inside
            # runs of the same sign
            i = 0
            while i < n:
                if not curved[i]:
                    i += 1; continue
                sg = np.sign(k[i]); j = i
                while j + 1 < n and curved[j + 1] and np.sign(k[j + 1]) == sg:
                    j += 1
                turned = abs(float(np.sum(k[i:j + 1]) * step))
                if turned >= math.radians(40) and (j - i + 1) * step >= 2.0:
                    m = pts[(i + j) // 2]
                    res.append((round((j - i + 1) * step / turned, 1), round(math.degrees(turned)), float(m[0]), float(m[1])))
                i = j + 1
    res.sort(key=lambda r: -r[1])
    return res[:8]


def junction(county, nodes, edges, node_edges, n, kind, r, disc_k=1.5):
    c = nodes[n]; R = min(max(r * disc_k, 20.0), 45.0)
    disc = Point(c).buffer(R, 48)
    got = county.query(c[0] - R, c[1] - R, c[0] + R, c[1] + R)
    pv = [g for s, nm, g in got if s == "Edge-of-Pavement" and g.intersects(disc)]
    sw = [g for s, nm, g in got if s == "Sidewalk" and g.intersects(disc)]
    rec = dict(node=n, x=float(c[0]), z=float(c[1]), kind=kind, R=R, pave=None, side=None, radii=[], reason="", q=Q_NONE,
               inside=0.0, arms_map=0, arms_cty=0, area=0.0, holes=0)
    if not pv:
        rec["reason"] = "no Edge-of-Pavement polygon within %.0f m" % R
        return rec
    pave = unary_union(pv).intersection(disc).simplify(0.05)
    side = unary_union(sw).intersection(disc).simplify(0.05) if sw else None
    rec["pave"], rec["side"] = pave, side
    rec["area"] = pave.area; rec["holes"] = sum(len(h) for _, h in rings_of(pave))
    rec["radii"] = kerb_radii(pave, c, R)
    # the map's centrelines inside the pavement (every 1 m from the node out to 0.9 R)
    arms = arms_of(nodes, edges, node_edges, n)
    tot = ok = 0
    for a in arms:
        for s in np.arange(0.0, min(0.9 * R, a["L"]), 1.0):
            q, _ = _point_at(a["pts"], s); tot += 1
            ok += 1 if pave.buffer(0.3).contains(Point(q)) else 0
    rec["inside"] = ok / tot if tot else 0.0
    # arms: pavement runs crossing a circle of 0.8 R (2 m wide or more) against the map's arms
    ring = Point(c).buffer(R * 0.8, 180).exterior
    cut = ring.intersection(pave)
    if cut.geom_type == "MultiLineString":
        cut = shapely.line_merge(cut)   # a run across the ring's start point is one run
    runs = [g for g in getattr(cut, "geoms", [cut]) if not g.is_empty and g.length >= 2.0]
    # (G, 12-20 TRUTH-2) the map's arms that cross the 0.8 R circle within one paved run of each other count once:
    # a branch leaving at 20-40 degrees shares its host's opening there (the survey paves the gore). Arms are grouped
    # when their crossing points lie closer than the sum of their half widths plus 3 m.
    cross = []
    for a in arms:
        q, _ = _point_at(a["pts"], min(0.8 * R, a["L"]))
        cross.append((q, a["half"]))
    groups = list(range(len(cross)))
    def root(i):
        while groups[i] != i: i = groups[i]
        return i
    for i in range(len(cross)):
        for j in range(i + 1, len(cross)):
            if np.hypot(*(cross[i][0] - cross[j][0])) < cross[i][1] + cross[j][1] + 3.0:
                groups[root(i)] = root(j)
    expect = len(set(root(i) for i in range(len(cross))))
    rec["arms_map"] = expect; rec["arms_cty"] = len(runs)
    if rec["inside"] < 0.9:
        rec["q"] = Q_MISALIGNED; rec["reason"] = "%.0f%% of the map's centreline inside the pavement" % (100 * rec["inside"])
    elif rec["arms_cty"] < rec["arms_map"]:
        rec["q"] = Q_ARMS; rec["reason"] = "%d paved arms cross 0.8 R, the map has %d" % (rec["arms_cty"], rec["arms_map"])
    else:
        rec["q"] = Q_USABLE
        if rec["arms_cty"] > rec["arms_map"]:
            rec["reason"] = "%d paved openings at 0.8 R for %d arms (driveways, lots)" % (rec["arms_cty"], rec["arms_map"])
    return rec


# ---------------------------------------------------------------- output
def _w_polys(f, g):
    rs = rings_of(g) if g is not None and not g.is_empty else []
    f.write(struct.pack("<H", len(rs)))
    for outer, holes in rs:
        f.write(struct.pack("<H", 1 + len(holes)))
        for ring in [outer] + holes:
            f.write(struct.pack("<H", len(ring)))
            f.write(np.asarray(ring, dtype="<f4").tobytes())


def write_bytes(path, recs):
    with open(path, "wb") as f:
        f.write(struct.pack("<4sii", b"PCPV", 1, len(recs)))
        for r in recs:
            f.write(struct.pack("<iffBBf", r["node"], r["x"], r["z"], KINDS.index(r["kind"]), r["q"], r["R"]))
            f.write(struct.pack("<B", len(r["radii"])))
            for rad, deg, mx, mz in r["radii"]:
                f.write(struct.pack("<ffff", rad, deg, mx, mz))
            _w_polys(f, r["pave"]); _w_polys(f, r["side"])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gpkg", required=True)
    here = os.path.dirname(os.path.abspath(__file__))
    ap.add_argument("--map", default=os.path.join(here, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes"))
    ap.add_argument("--places", default=None)
    ap.add_argument("--out", default=r"C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked")
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--nodes", default="", help="comma list of node ids (a test run)")
    ap.add_argument("--walks", action="store_true", help="also (or with --walks-only, only) the per-edge road sides: county_walks.bytes")
    ap.add_argument("--walks-only", action="store_true")
    a = ap.parse_args()
    t0 = time.time()
    repo = os.path.abspath(os.path.join(here, "..", ".."))
    if os.path.abspath(a.out).lower().startswith(repo.lower()):
        raise SystemExit("refused: the county data may not be written inside the repo (%s)" % repo)
    os.makedirs(a.out, exist_ok=True)
    nodes, ctl, edges, node_edges = read_map(a.map)
    if a.walks or a.walks_only:
        L = walks_main(County(a.gpkg), edges, a.out)
        open(os.path.join(a.out, "coverage_walks.txt"), "w", encoding="utf-8").write("\n".join(L) + "\n")
        print("\n".join(L))
        if a.walks_only: return
    places = {}
    if a.places:
        import csv
        with open(a.places, encoding="utf-8") as fh:
            for r in csv.DictReader(fh, delimiter="\t"):
                if r["kind"] in KINDS:
                    places[int(r["node"])] = (r["kind"], float(r["r"]))
    todo = []
    for n in range(len(nodes)):
        if places:
            if n in places: todo.append((n,) + places[n])
        else:
            k, r = classify(arms_of(nodes, edges, node_edges, n))
            if k: todo.append((n, k, r))
    if a.nodes:
        want = set(int(s) for s in a.nodes.split(","))
        todo = [t for t in todo if t[0] in want]
    if a.limit:
        todo = todo[:a.limit]
    county = County(a.gpkg)
    recs = []
    for i, (n, k, r) in enumerate(todo):
        recs.append(junction(county, nodes, edges, node_edges, n, k, r))
        if len(county.cache) > 20000: county.cache.clear()
        if i % 500 == 0:
            print("  %d / %d junctions, %.0f s" % (i, len(todo), time.time() - t0), flush=True)
    write_bytes(os.path.join(a.out, "county_pavement.bytes"), recs)
    with open(os.path.join(a.out, "county_pavement.tsv"), "w", encoding="utf-8") as f:
        f.write("node\tx\tz\tkind\tsignal\tquality\treason\tdisc_m\tpave_m2\tholes\tcentreline_inside\tarms_map\tarms_county\tradii_m\n")
        for r in recs:
            f.write("%d\t%.2f\t%.2f\t%s\t%d\t%s\t%s\t%.1f\t%.1f\t%d\t%.2f\t%d\t%d\t%s\n" % (
                r["node"], r["x"], r["z"], r["kind"], 1 if ctl[r["node"]] == 4 else 0, Q_NAMES[r["q"]], r["reason"], r["R"], r["area"],
                r["holes"], r["inside"], r["arms_map"], r["arms_cty"], ",".join("%.1f" % x[0] for x in r["radii"])))
    # coverage
    L = []
    by = defaultdict(Counter)
    for r in recs:
        by[r["kind"]][Q_NAMES[r["q"]]] += 1
    L.append("junctions: %d (%s)" % (len(recs), ", ".join("%s %d" % (k, sum(by[k].values())) for k in KINDS)))
    for k in KINDS:
        c = by[k]; t = sum(c.values()) or 1
        L.append("  %-10s %5d: usable %5d (%.0f%%), no county polygon %d, misaligned %d, arms do not match %d" % (
            k, t, c["usable"], 100 * c["usable"] / t, c["no county polygon"], c["misaligned"], c["arms do not match"]))
    if not a.nodes and not a.limit:
        L += road_coverage(county, edges)
    L.append("time %.0f s" % (time.time() - t0))
    open(os.path.join(a.out, "coverage.txt"), "w", encoding="utf-8").write("\n".join(L) + "\n")
    print("\n".join(L))


CLS_NAMES = {}

# ---------------------------------------------------------------- E1 (12-20 TRUTH-2): the road's sides, per edge
WALK_STEP = 10.0


def _crossings(ray, geom, p):
    """Sorted distances from p of where the ray meets geom's boundary."""
    hit = ray.intersection(geom.boundary)
    ds = []
    for g in getattr(hit, "geoms", [hit]):
        if g.is_empty: continue
        for c in (g.coords if g.geom_type != "Point" else [g.coords[0]]):
            ds.append(float(np.hypot(c[0] - p[0], c[1] - p[1])))
    return sorted(ds)


def edge_sides(county, e):
    """Per sample every WALK_STEP m along the edge (first at half a step), per side (+1 left of travel a->b, -1 right):
    (data, edge distance m, planting strip m, walk width m) - data False where the centreline is not on county pavement."""
    p = e["pts"]
    if len(p) < 2: return []
    d = np.hypot(*np.diff(p, axis=0).T); acc = np.concatenate([[0], np.cumsum(d)]); L = acc[-1]
    if L < 1: return []
    n = max(1, int(L // WALK_STEP))
    s0 = (L - (n - 1) * WALK_STEP) / 2 if n > 1 else L / 2
    x0, z0 = p.min(0) - 45; x1, z1 = p.max(0) + 45
    got = county.query(x0, z0, x1, z1)
    pv = [g for s, nm, g in got if s == "Edge-of-Pavement"]
    sw = [g for s, nm, g in got if s == "Sidewalk"]
    pave = unary_union(pv) if pv else None
    walk = unary_union(sw) if sw else None
    if pave is not None:
        pave_in = pave.buffer(0.5); shapely.prepare(pave_in); shapely.prepare(pave)
    out = []
    for i in range(n):
        s = s0 + i * WALK_STEP
        j = min(np.searchsorted(acc, s, side="right") - 1, len(d) - 1)
        t = (p[j + 1] - p[j]) / max(d[j], 1e-9); q = p[j] + t * (s - acc[j])
        nl = np.array([-t[1], t[0]])
        if pave is None or not pave_in.contains(Point(q)):
            out.append(None); continue
        rec = []
        for side in (1, -1):
            nv = nl * side
            ray = LineString([q, q + nv * 40.0])
            ds = _crossings(ray, pave, q)
            if not ds:
                rec.append((float("nan"), 0.0, 0.0)); continue
            d0 = ds[0]; d1 = ds[1] if len(ds) > 1 else 99.0   # the pavement edge; the next pavement (another road)
            sw_w = sw_off = 0.0
            if walk is not None:
                r2 = LineString([q + nv * max(d0 - 0.5, 0), q + nv * min(d0 + 15.0, 40.0)])
                hit = r2.intersection(walk)
                runs = []
                for g in getattr(hit, "geoms", [hit]):
                    if g.is_empty or g.geom_type != "LineString": continue
                    o = [float(np.dot(np.asarray(c) - q, nv)) for c in g.coords]
                    runs.append((min(o), max(o)))
                runs.sort()
                if runs and runs[0][0] < d1 and runs[0][1] - runs[0][0] >= 0.6:
                    sw_off = max(0.0, runs[0][0] - d0); sw_w = runs[0][1] - runs[0][0]
                    # pieces of one walk split by a seam: join runs that touch
                    for a, b in runs[1:]:
                        if a - (runs[0][0] + sw_w) < 0.3: sw_w = b - runs[0][0]
            rec.append((d0, sw_off, sw_w))
        out.append(rec)
    return s0, out


def write_walks(path_bin, path_tsv, edges, res):
    """county_walks.bytes v1: "PCWK", int32 1, int32 nEdges (= map edges, in map order); per edge: uint16 n, float32 s0,
    float32 step; per sample: uint8 data (0/1); then side +1 (left of a->b) and side -1: uint16 edge_cm, uint16 strip_cm,
    uint16 walk_cm (65535 = unknown edge; walk_cm 0 = no walk)."""
    with open(path_bin, "wb") as f, open(path_tsv, "w", encoding="utf-8") as t:
        t.write("edge\tname\tcls\tlanes\toneway\tlength_m\tsamples\tdata_share\twalk_share_L\twalk_share_R\tedge_L_m\tedge_R_m\tstrip_L_m\tstrip_R_m\twalk_L_m\twalk_R_m\n")
        f.write(struct.pack("<4sii", b"PCWK", 1, len(edges)))
        for ei, e in enumerate(edges):
            r = res.get(ei)
            if not r:
                f.write(struct.pack("<Hff", 0, 0.0, WALK_STEP)); continue
            s0, out = r
            f.write(struct.pack("<Hff", len(out), s0, WALK_STEP))
            st = {1: [], -1: []}
            for smp in out:
                if smp is None:
                    f.write(struct.pack("<B", 0) + struct.pack("<HHH", 65535, 0, 0) * 2); continue
                f.write(struct.pack("<B", 1))
                for k, side in enumerate((1, -1)):
                    d0, so, sw = smp[k]
                    f.write(struct.pack("<HHH", 65535 if not np.isfinite(d0) else min(int(round(d0 * 100)), 65000),
                                        min(int(round(so * 100)), 65000), min(int(round(sw * 100)), 65000)))
                    st[side].append(smp[k])
            nd = len(st[1])
            med = lambda L, i: float(np.median([x[i] for x in L])) if L else float("nan")
            wl = [x for x in st[1] if x[2] > 0]; wr = [x for x in st[-1] if x[2] > 0]
            t.write("%d\t%s\t%d\t%d\t%d\t%.0f\t%d\t%.2f\t%.2f\t%.2f\t%.2f\t%.2f\t%.2f\t%.2f\t%.2f\t%.2f\n" % (
                ei, e["name"], e["cls"], e["lanes"], int(e["oneway"]), float(np.sum(np.hypot(*np.diff(e["pts"], axis=0).T))), len(out),
                nd / len(out), len(wl) / nd if nd else 0, len(wr) / nd if nd else 0, med([x for x in st[1] if np.isfinite(x[0])], 0),
                med([x for x in st[-1] if np.isfinite(x[0])], 0), med(wl, 1), med(wr, 1), med(wl, 2), med(wr, 2)))


def walks_main(county, edges, out_dir):
    res = {}
    t0 = time.time()
    km = defaultdict(lambda: [0.0, 0.0, 0.0, 0.0])   # cls -> no data, 0, 1, 2 sides
    for ei, e in enumerate(edges):
        if e["tunnel"] or len(e["pts"]) < 2: continue
        r = edge_sides(county, e)
        if not r: continue
        res[ei] = r
        for smp in r[1]:
            if smp is None: km[e["cls"]][0] += WALK_STEP
            else: km[e["cls"]][1 + (smp[0][2] > 0) + (smp[1][2] > 0)] += WALK_STEP
        if len(county.cache) > 20000: county.cache.clear()
        if ei % 2000 == 0: print("  walks: %d / %d edges, %.0f s" % (ei, len(edges), time.time() - t0), flush=True)
    write_walks(os.path.join(out_dir, "county_walks.bytes"), os.path.join(out_dir, "county_walks.tsv"), edges, res)
    L = ["road sides (every %.0f m along every edge, tunnels left out): km with a surveyed walk on 0 / 1 / 2 sides, and km with no county pavement under the centreline" % WALK_STEP]
    T = [0.0] * 4
    for c in sorted(km):
        v = km[c]; T = [a + b for a, b in zip(T, v)]
        L.append("  class %d: no data %.0f km; walk on 0 sides %.0f km, 1 side %.0f km, 2 sides %.0f km" % (c, v[0] / 1000, v[1] / 1000, v[2] / 1000, v[3] / 1000))
    L.append("  all: no data %.0f km; walk on 0 sides %.0f km, 1 side %.0f km, 2 sides %.0f km; surveyed walk length %.0f km" % (
        T[0] / 1000, T[1] / 1000, T[2] / 1000, T[3] / 1000, (T[2] + 2 * T[3]) / 1000))
    L.append("  walks time %.0f s" % (time.time() - t0))
    return L


def road_coverage(county, edges, step=5.0):
    """Road length whose centreline point lies on county Edge-of-Pavement (by map class)."""
    from shapely import STRtree
    geoms = [g for s, nm, g in county.all() if s == "Edge-of-Pavement"]
    tree = STRtree(geoms)
    tot, cov = Counter(), Counter()
    pts, cls = [], []
    for e in edges:
        p = e["pts"]
        if len(p) < 2 or e["tunnel"]:
            continue
        d = np.hypot(*np.diff(p, axis=0).T); acc = np.concatenate([[0], np.cumsum(d)])
        for s in np.arange(step / 2, acc[-1], step):
            i = min(np.searchsorted(acc, s, side="right") - 1, len(d) - 1)
            f = 0 if d[i] < 1e-9 else (s - acc[i]) / d[i]
            pts.append(p[i] + (p[i + 1] - p[i]) * f); cls.append(e["cls"])
    pts = np.array(pts); cls = np.array(cls)
    hit = np.zeros(len(pts), dtype=bool)
    idx = tree.query(shapely.points(pts), predicate="intersects")
    hit[np.unique(idx[0])] = True
    out = ["road length (centreline every %.0f m, tunnels left out): %.0f km, on county pavement %.0f km (%.0f%%)" % (
        step, len(pts) * step / 1000, hit.sum() * step / 1000, 100 * hit.mean())]
    for c in sorted(set(cls.tolist())):
        m = cls == c
        out.append("  class %d: %.0f km, on county pavement %.0f%%" % (c, m.sum() * step / 1000, 100 * hit[m].mean()))
    return out


if __name__ == "__main__":
    main()

# FORMAT (county_pavement.bytes, version 1; all little-endian; read with BinaryReader):
#   char[4] "PCPV"; int32 version (1); int32 count
#   per junction:
#     int32 node (CityMap node index); float32 x, z (city metres); uint8 kind (0 T, 1 branch, 2 crossing, 3 merge,
#     4 split, 5 ramp nose); uint8 quality (0 usable, 1 no county polygon, 2 misaligned, 3 arms do not match);
#     float32 disc radius (m)
#     uint8 nRadii; nRadii x (float32 radius m, float32 turned degrees, float32 mid x, float32 mid z)
#     PAVEMENT: uint16 nPolys; per poly: uint16 nRings (ring 0 = outer, the rest = holes: grass medians, islands);
#               per ring: uint16 nPts; nPts x (float32 x, float32 z), not closed (last != first)
#     SIDEWALK: the same layout
#   Rings are the county's, clipped to the disc: a ring edge along the disc's arc is a cut, not a kerb.

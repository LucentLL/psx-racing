# THE MISSING FLATS (SMALL BUILDINGS 11, agent BLDGCLT, 2026-12-22, PSX_CITY_SMALLBLDG3 letter a, OFF): the exporter keeps an untagged
# building=yes only under 120 m2 (a house) or from 500 m2 up, so Charlotte's garden apartments of 250 to 500 m2 - hundreds of blocks, tagged
# with nothing at all - are not in charlotte_bld.bytes and their complexes stand empty beside the road.
#
#   py -3 tools/city/flats.py [--cache <tools/city/cache>] [--list <csv>]        (numpy, scipy, shapely)
#
# Reads the cached Overpass snapshot only (buildings, parking lots and aisles, landuse; ODbL) and the map it shipped, and writes
# Assets/PSXRacing/Resources/charlotte_flats.txt: one line a block - complex, storeys, wall kind, outline. No names, no survey data.
#
# WHICH ARE FLATS. OSM does not say, so what is mapped has to: SCORE adds up, for a building of 250 to 500 m2 outside every shop, office and
# works zone, how near the next parking aisle or lot is, how long and how jogged the plan is, its size, how many like it stand within 140 m
# and how near the next block the import DID call flats is. The weights were set once so that the score agrees best with the land records'
# split of single houses from the rest; the records themselves are not read here and nothing of them is kept.
#
# CLEAR OF WHAT IS THERE. A block is left out when it stands nearer than ROAD_CLEAR to a pavement's edge, over 1 m2 of a building of ours or of
# another block, on a parking lot by more than LOT_SHARE of its plan, or within RAIL_CLEAR of a track (--list names each with the reason).
# Generated houses, trees and lamps ask the map for buildings and keep off by themselves.
import base64, csv, json, math, os, re, struct, sys
import numpy as np
from scipy.spatial import cKDTree
from shapely import STRtree
from shapely.geometry import LineString, Polygon
from shapely.geometry.polygon import orient

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE)); RES = os.path.join(ROOT, "Assets", "PSXRacing", "Resources")
sys.path.insert(0, HERE)
from county_pavement import read_map
cache = os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
if "--cache" in sys.argv: cache = sys.argv[sys.argv.index("--cache") + 1]
LAT0, LON0 = 35.18456015184093, -80.81770185962013
MX, MZ = 111320.0 * math.cos(math.radians(35.18456)), 111132.0
ROAD_NEAR, ROAD_CLEAR, LOT_SHARE, RAIL_CLEAR, COMPLEX_M, MIN_SCORE = 40.0, 3.0, 0.02, 10.0, 150.0, 0.8
SHORT_MIN, LONG_MAX, GROUP_M, GROUP_MIN = 8.5, 4.5, 120.0, 3
A_MIN, A_MAX = 250.0, 500.0
FLATS_B = {"apartments", "dormitory", "residential", "terrace"}
LANE = 3.6576


def xz(g): return ((g["lon"] - LON0) * MX, (g["lat"] - LAT0) * MZ)
def load(*p): return json.load(open(os.path.join(cache, *p), encoding="utf-8")).get("elements", [])


def outers(e):
    if e.get("geometry"): yield [xz(g) for g in e["geometry"]]
    for m in e.get("members", []) or []:
        if m.get("geometry") and m.get("role") == "outer": yield [xz(g) for g in m["geometry"]]


def every(line, step):
    for a, b in zip(line[:-1], line[1:]):
        n = max(1, int(math.dist(a, b) // step))
        for k in range(n): yield (a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n)
    yield line[-1]


def width(e):
    """the drawn pavement (CityRoadProfile's widths)"""
    c, l = e["cls"], e["lanes"]
    if not e["oneway"]:
        n = min(max(l, 2), 6)
        if e["turn"] and n % 2 == 0 and n < 6: n += 1
        return n * LANE + .6
    if e["link"]: return min(l, 3) * LANE + 2.4 if c >= 4 else min(l, 4) * LANE + .6
    if c >= 4 and l <= 1: return LANE + 2.4
    return min(max(l, 2), 6) * LANE + 4.2 if c >= 5 else min(max(l, 2), 4) * LANE + 3.3 if c == 4 else min(max(l, 1), 4) * LANE + .6


# ---- what is mapped
seen, cand, homes = set(), [], []
for fn in ("buildings_core.json", "buildings_city.json"):
    for e in load(fn):
        if (e["type"], e["id"]) in seen: continue
        seen.add((e["type"], e["id"])); t = e.get("tags", {}); b = t.get("building")
        if not b: continue
        for ring in outers(e):
            if len(ring) < 5: continue
            p = Polygon(ring)
            if not p.is_valid: p = p.buffer(0)
            if p.geom_type != "Polygon" or p.area < 30: continue
            if b in ("apartments", "dormitory"): homes.append((*p.centroid.coords[0], 0))
            if b == "yes" and A_MIN <= p.area < A_MAX and not any(k in t for k in ("name", "amenity", "shop", "office", "leisure", "tourism", "historic", "building:part")):
                cand.append((e["type"][0] + str(e["id"]), p, t.get("height", ""), t.get("building:levels", "")))
zones = [Polygon(r).buffer(0) for e in load("layers", "landuse.json") if (e.get("tags") or {}).get("landuse") for r in outers(e) if len(r) > 3]
zt = STRtree(zones)
cand = [c for c in cand if not len(zt.query(c[1].centroid, "within"))]
park, done = [], set()
for fn in ("lots_core.json", "lots_city.json"):
    for e in load(fn):
        if (e["type"], e["id"]) in done or not e.get("geometry"): continue
        done.add((e["type"], e["id"])); t = e.get("tags") or {}
        if t.get("amenity") == "parking" or t.get("service") == "parking_aisle": park += every([xz(g) for g in e["geometry"]], 8.0)
# (the blocks the import's own heights gave away: tools/city/feet.py's flats, 250 to 1,500 m2)
src = open(os.path.join(ROOT, "Assets", "PSXRacing", "Scripts", "City", "CityFeet.Data.cs"), encoding="utf-8").read()
blob = base64.b64decode("".join(re.findall(r'^\s+"([A-Za-z0-9+/=]+)",', src, re.M)))
homes += [(x * .1, z * .1, n) for x, z, n, k in struct.iter_unpack("<iiBB", blob) if k == 1]

# ---- the score
X = np.array([c[1].centroid.coords[0] for c in cand]); T = cKDTree(X); area = np.array([c[1].area for c in cand])
asp, fill, nv, short = [], [], [], []
for _, p, _, _ in cand:
    m = p.minimum_rotated_rectangle; q = list(m.exterior.coords); a, b = math.dist(q[0], q[1]), math.dist(q[1], q[2])
    asp.append(max(a, b) / max(1.0, min(a, b))); short.append(min(a, b)); fill.append(p.area / m.area); nv.append(len(p.simplify(0.15).exterior.coords) - 1)
asp, fill, nv, short = map(np.array, (asp, fill, nv, short)); H = np.array([h[:2] for h in homes]); TH = cKDTree(H); near = T.query_ball_point(X, 140.0); TP = cKDTree(np.array(park))
dpark = TP.query(X)[0]; npark = np.array([len(v) for v in TP.query_ball_point(X, 70.0)]); dhome = TH.query(X)[0]
twins = np.array([sum(1 for j in near[i] if j != i and abs(area[j] - area[i]) < .05 * area[i] and abs(asp[j] - asp[i]) < .07 * asp[i]) for i in range(len(X))])
longs = np.array([sum(1 for j in v if asp[j] >= 1.5) for v in near])
FEATURES = np.c_[np.log(dpark + 5), np.log(asp), fill, np.log(area), np.minimum(twins, 4), np.minimum(longs, 8), np.log(dhome + 20), np.log(nv), np.log1p(npark)]
WEIGHTS = np.array([-1.29, 3.01, 1.92, 6.25, 0.39, 0.02, -0.76, -0.34, 0.22, -29.06])   # (last: the constant)
score = 1 / (1 + np.exp(-(FEATURES @ WEIGHTS[:-1] + WEIGHTS[-1])))
if "--features" in sys.argv: np.savez(sys.argv[sys.argv.index("--features") + 1], F=FEATURES, X=X, ids=np.array([c[0] for c in cand])); sys.exit(0)
# a storage court's rows are longer and narrower; a lone block is a shop, a church, a clinic
like = (score >= MIN_SCORE) & (short >= SHORT_MIN) & (asp <= LONG_MAX)
group = np.array([like[a].sum() + len(b) for a, b in zip(T.query_ball_point(X, GROUP_M), TH.query_ball_point(X, GROUP_M))])
like &= group >= GROUP_MIN

# ---- what is there already
nodes, _, edges, _ = read_map(os.path.join(RES, "charlotte_city.bytes"))
roads, lines = [], []
for e in edges:
    if e["tunnel"] or len(e["pts"]) < 2: continue
    lines.append(LineString(e["pts"])); roads.append(width(e) * 0.5)
rt = STRtree(lines)


def lots():
    b = open(os.path.join(RES, "charlotte_city.bytes"), "rb").read(); n = struct.unpack_from("<I", b, 8)[0]
    o = next(off for tag, off, ln in (struct.unpack_from("<4sii", b, 12 + 12 * i) for i in range(n)) if tag == b"LOTS")
    raw, = struct.unpack_from("<I", b, o); o += 4; v2 = raw >> 31
    def ring(o, x, z):
        k, = struct.unpack_from("<H", b, o); q = np.frombuffer(b, "<i2", 2 * k, o + 2).reshape(-1, 2) * 0.05 + (x, z); return q, o + 2 + 4 * k
    for _ in range(raw & 0x7FFFFFFF):
        x, z = struct.unpack_from("<ff", b, o); r, o = ring(o + 8, x, z); o += 4
        k, = struct.unpack_from("<H", b, o); o += 2 + k * (9 if v2 else 5); aisle, holes = 0, []
        if v2:
            aisle, k = struct.unpack_from("<BH", b, o); o += 3
            for _ in range(k): h, o = ring(o + 1, x, z); holes.append(h)
        if len(r) > 2:
            p = Polygon(r).buffer(0)
            for h in holes:
                if len(h) > 2: p = p.difference(Polygon(h).buffer(0))
            yield p, aisle


lot = list(lots()); lt = STRtree([p for p, _ in lot])
b = open(os.path.join(RES, "charlotte_bld.bytes"), "rb").read(); n, = struct.unpack_from("<i", b, 24); o = 28; ours = []
for _ in range(n):
    sb, h, lb = struct.unpack_from("<BfB", b, o); o += 6 + (3 if lb & 0x80 else 0); xb = b[o]; o += 1 + (11 if xb & 0x80 else 0)
    k = b[o]; ours.append(Polygon(np.frombuffer(b, "<f4", 2 * k, o + 1).reshape(-1, 2).astype(float)).buffer(0)); o += 1 + 8 * k
ot = STRtree(ours)
rails = []
for l in open(os.path.join(RES, "charlotte_rail.txt"), encoding="utf-8"):
    if l.startswith("R ") and l.split()[2] in ("rail", "light_rail", "tram"): rails.append(LineString([tuple(map(float, q.split(","))) for q in l.split()[8:]]))
rail = STRtree(rails)


def feet(h):
    try: v = float(h.replace("'", "").replace("ft", "").strip())
    except ValueError: return 0.0
    return v * 0.3048 if v >= 12 else v


# the storeys: what the import measured on the complex's other blocks; else most complexes have two (24 feet to the ridge, the import's median), some three
def height(hv, lv, x, z):
    v = feet(hv)
    if v > 3: return v
    if lv.isdigit() and 1 < int(lv) < 5: return 1.2 + 3.05 * int(lv)
    n = sorted(homes[j][2] for j in TH.query_ball_point((x, z), COMPLEX_M) if 15 <= homes[j][2] <= 45)
    if n: return n[len(n) // 2] * 0.3048
    c = [j for j in T.query_ball_point((x, z), COMPLEX_M) if like[j]]; k = int(min(X[c, 0]) // 150) * 73856093 ^ int(min(X[c, 1]) // 150) * 19349663   # (one draw a complex)
    return 10.4 if k % 10 < 3 else 7.3


kept, listing = [], []
for i in np.argsort(-score):
    if not like[i]: continue
    (oid, p, hv, lv), s = cand[i], score[i]
    d = min((p.distance(lines[j]) - roads[j] for j in rt.query(p.buffer(ROAD_NEAR + 14))), default=999.0)
    if d > ROAD_NEAR: continue
    mine = sum(p.intersection(ours[j]).area for j in ot.query(p, "intersects")); other = sum(p.intersection(k[1]).area for k in kept if k[1].distance(p) < .01)
    if mine > 0.5 * p.area: continue   # (the map has it)
    lz = [(p.intersection(lot[j][0]).area, lot[j][1]) for j in lt.query(p, "intersects")]; la = sum(a for a, _ in lz)
    r = min((p.distance(rails[j]) for j in rail.query(p.buffer(RAIL_CLEAR + 1))), default=999.0)
    why = ""
    if d < ROAD_CLEAR: why = f"{d:.1f} m from a pavement"
    elif mine + other > 1: why = f"{mine + other:.0f} m2 over another building"
    elif la > LOT_SHARE * p.area: why = f"{la:.0f} m2 on a parking lot" + (" (an aisle's strip)" if all(q for _, q in lz) else "")
    elif r < RAIL_CLEAR: why = f"{r:.1f} m from a track"
    x, z = p.centroid.coords[0]; h = height(hv, lv, x, z)
    listing.append([oid, round(p.area), round(float(s), 2), round(h, 1), round(d, 1), round(la, 1), round(mine + other, 1), round(r, 1), why, hv, lv, round(z / MZ + LAT0, 6), round(x / MX + LON0, 6)])
    if not why: kept.append((oid, p, h))
if "--list" in sys.argv:
    with open(sys.argv[sys.argv.index("--list") + 1], "w", newline="", encoding="utf-8") as fo:
        w = csv.writer(fo); w.writerow("id area score h road_m lot_m2 building_m2 rail_m left_out height levels lat lon".split()); w.writerows(listing)
rows = []
for oid, p, h in kept:
    q = orient(p.simplify(0.25), 1.0).exterior.coords[:-1]
    rows.append((round(q[0][0] // 256), round(q[0][1] // 256), f"F {h:.1f} " + " ".join(f"{x:.2f},{z:.2f}" for x, z in q)))
head = ["# charlotte_flats: blocks of flats the footprint export leaves out (tools/city/flats.py; OpenStreetMap, ODbL), plan metres (x east, z north)",
        "# F <height m> <x,z> ... (counter-clockwise)"]
if "--check" not in sys.argv: open(os.path.join(RES, "charlotte_flats.txt"), "w", encoding="utf-8", newline="\n").write("\n".join(head + [r[2] for r in sorted(rows)]) + "\n")
print(len(listing), "blocks the map lacks within", ROAD_NEAR, "m of its roads;", len(kept), "kept;", len({r[:2] for r in rows}), "tiles; heights", sorted({round(k[2], 1) for k in kept}))

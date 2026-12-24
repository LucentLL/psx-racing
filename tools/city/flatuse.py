# FLATS THE EXPORT TOOK FOR SHOPS (SMALL BUILDINGS 14, agent BLDGCLT, 2026-12-23, PSX_CITY_SMALLBLDG3 letter a).
# OpenStreetMap's Charlotte buildings mostly say building=yes and nothing else, and export_osm.mjs makes every such building of 600 to 12,000 m2 a
# shop. Whole apartment complexes stood along the roads with a black shop front down their long side. The land records behind Mecklenburg County's
# commercial impervious survey say which of them are flats, condominiums or town houses.
#
#   py -3.14 tools/city/flatuse.py --survey <Impervious_Commercial.gpkg> [--cache <tools/city/cache>] [--list <csv>]     (numpy, shapely)
#
# The survey is a LOCAL FILE, read only: it never enters the repository or a build, and the county's live services are never asked. Kept from it is
# one answer a building. Writes Assets/PSXRacing/Resources/charlotte_flatuse.bytes: "FLU1", a count, then for each block a point inside it (x and z in
# 0.1 m, int32), one byte (1 flats, 2 a row of town houses) and one byte: its storeys. No names, no outlines.
# A building OSM itself calls something (a shop, an office, a school, a church, any amenity) is left alone whatever the records say.
# STOREYS: OSM's own tag where there is one, else by the plan: three in ten of three storeys, the rest two; blocks over 2,000 m2 three, over 3,500 m2 four.
# Credit: Mecklenburg County GIS; OpenStreetMap contributors.
import collections, csv, json, math, os, re, struct, sys, zlib
import numpy as np
from shapely import STRtree
from shapely.geometry import Point, Polygon

HERE = os.path.dirname(os.path.abspath(__file__)); RES = os.path.join(os.path.dirname(os.path.dirname(HERE)), "Assets", "PSXRacing", "Resources")
sys.path.insert(0, HERE)
import county_pavement as cp
def arg(n, d=None): return sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d
cache = arg("--cache") or os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
ROW = re.compile(r"\bTOWN ?(HOMES?|HOUSES?)\b"); HOME = re.compile(r"\b(APARTMENTS?|APTS?|CONDOMINIUMS?|CONDOS?|TOWN ?HOMES?|TOWN ?HOUSES?|VILLAS|DUPLEX(ES)?)\b")
SAYS = ("shop", "amenity", "office", "tourism", "leisure", "craft", "healthcare", "religion", "industrial", "historic")
PLAIN = {"yes", "residential", "apartments", "terrace", "house", "dormitory"}
MIN_COVER, MAX_H = 0.4, 20.0

# ---- our shop-class footprints (charlotte_bld.bytes, as CityMap.ParseFootprints reads it)
b = open(os.path.join(RES, "charlotte_bld.bytes"), "rb").read(); o = 24; n = struct.unpack_from("<i", b, o)[0]; o += 4; ours = []
for i in range(n):
    sb, h = struct.unpack_from("<Bf", b, o); o += 5
    if b[o] & 0x80: o += 4
    else: o += 1
    xb = b[o]; o += 1
    if xb & 0x80: o += 2 + 2 + 2 + 1 + 4
    k = b[o]; o += 1; p = np.frombuffer(b, "<f4", k * 2, o).reshape(-1, 2).astype(float); o += 8 * k
    if sb & 127 == 4 and not xb & 3 and h < MAX_H: ours.append((i, h, Polygon(p).buffer(0)))
ours = [q for q in ours if not q[2].is_empty]

# ---- what OSM says of each
seen = {}; els = []
for fn in ("buildings_core.json", "buildings_city.json"):
    for e in json.load(open(os.path.join(cache, fn), encoding="utf-8"))["elements"]:
        if (e["type"], e["id"]) in seen or not e.get("tags"): continue
        seen[(e["type"], e["id"])] = 1
        g = e.get("geometry") or next((m["geometry"] for m in e.get("members", []) if m.get("role") == "outer" and m.get("geometry")), None)
        if g and len(g) > 3: els.append((Polygon([tuple(map(float, cp.ll_to_city(q["lat"], q["lon"]))) for q in g]), e["tags"]))
tree = STRtree([q[0] for q in els]); CO = cp.County(arg("--survey")); rows = []; why = collections.Counter()
for i, h, P in ours:
    c = P.representative_point(); x0, z0, x1, z1 = P.bounds; best, name = 0.0, None
    for s, nm, g in CO.query(x0, z0, x1, z1, "Building"):
        a = P.intersection(g).area / P.area
        if a > best: best, name = a, nm
    if best < MIN_COVER or not name or not HOME.search(name.upper()): continue
    t = {}
    for j in tree.query(c):
        if els[j][0].is_valid and els[j][0].contains(c) and "building" in els[j][1]: t = els[j][1]; break
    if any(k in t for k in SAYS) or t.get("building", "yes") not in PLAIN: why["OSM says otherwise"] += 1; continue
    lv = re.fullmatch(r"\d+", t.get("building:levels", "")); a = P.area; key = zlib.crc32(name.strip().upper().encode()) % 100
    st = int(lv[0]) if lv else 4 if a > 3500 else 3 if a > 2000 or key < 30 else 2
    why["storeys tagged" if lv else "storeys by plan"] += 1
    rows.append((c.x, c.y, 2 if ROW.search(name.upper()) else 1, max(1, min(st, 6)), i, h, a, name))
out = os.path.join(RES, "charlotte_flatuse.bytes")
with open(out, "wb") as f:
    f.write(b"FLU1" + struct.pack("<i", len(rows)))
    for r in rows: f.write(struct.pack("<iiBB", round(r[0] * 10), round(r[1] * 10), r[2], r[3]))
if arg("--list"):
    with open(arg("--list"), "w", newline="", encoding="utf-8") as f: csv.writer(f).writerows([("x", "z", "kind", "storeys", "footprint", "height", "m2", "plan")] + [tuple(r) for r in rows])
print(len(ours), "shop-class buildings;", len(rows), "are homes:", sum(r[2] == 1 for r in rows), "flats,", sum(r[2] == 2 for r in rows), "rows of town houses; storeys", dict(collections.Counter(r[3] for r in rows)), dict(why), "->", os.path.getsize(out), "bytes")

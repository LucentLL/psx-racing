# THE HEIGHTS THAT ARE FEET (SMALL BUILDINGS 10, agent BLDGCLT, 2026-12-22): OpenStreetMap's Charlotte building import wrote heights as bare
# whole numbers IN FEET (a two-storey garden apartment height=24, a Hampton Inn 45, the coliseum 87); OSM's unit is the metre, and the exporter
# read them so: outside Uptown some 2,800 buildings stood 3.28 times too tall, two storeys as seven. CityMeshes.LowRise.cs mended the sheds,
# the shops and the big plain boxes in 2026-11; this file names the rest, for CityMeshes.Feet.cs.
#
#   py -3 tools/city/feet.py [--cache <tools/city/cache>] [--check] [--list <csv>]
#
# Reads the cached Overpass snapshot (buildings_core.json + buildings_city.json) and writes Assets/PSXRacing/Scripts/City/CityFeet.Data.cs: a point
# inside the outline (game decimetres), the number, what it is. No names (Docs: NO BRANDS).
#
# WHICH NUMBERS ARE FEET. A whole number of 12 or more, not within 1.3 km of Trade and Tryon (the towers there are in metres), and one of:
#   - it came with the import (BATCHES: the ids of its uploads). The proof of the unit: 165 of the import's ways were later marked by hand
#     (height=38'), in the same range as the unmarked ones; and of the 29 with a number of 12 and up AND a storey count from another mapper,
#     26 give 8 to 29 "metres" a storey and 2.5 to 8.8 m a storey as feet. The other three are new five- to seven-storey flats of the inner
#     wards, which a mapper redrew in metres: a number with levels is feet only at 7.8 and more a storey.
#   - another upload, and as metres the building would be a tower: higher than the square root of its footprint (a town house of 10 m by 10
#     "25 m" tall), or a house, a terrace.
# Mappers of the inner wards wrote metres (their one-storey shops are 4 to 9; the import has nothing under 11): where one in five of the small
# buildings round it says 10 or less, only a small plain building of 13 to 45 is taken for feet, never a block of flats, a hotel, a campus or
# a deck.
#
# WHAT A PLAIN building=yes IS. A shop when its own tags say so. Flats when it stands outside every shop, office and works zone (layers/
# landuse.json), 250-1,500 m2 and 18 feet or more, with three others like it within 130 m and no shed of 4,000 m2 within 220 m: the garden
# apartments, which the import drew by the hundred and tagged with nothing.
import base64, json, math, os, re, struct, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
cache = os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
if "--cache" in sys.argv: cache = sys.argv[sys.argv.index("--cache") + 1]
OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Scripts", "City", "CityFeet.Data.cs")
LAT0, LON0 = 35.18456015184093, -80.81770185962013
MX = 111320.0 * math.cos(math.radians(35.18456)); MZ = 111132.0
UPX, UPZ = (-80.8431 - LON0) * MX, (35.2271 - LAT0) * MZ
CORE_M, NEAR_M, MIN_N = 1300.0, 700.0, 12
PLAIN, HOMES, HOUSE, BIG, SHOP = 0, 1, 2, 3, 4
BATCHES = ((322147333, 322414807), (322612000, 322618000), (322786000, 322787000), (323079346, 323201917), (323383000, 323384000), (323571638, 323585690),
           (324376770, 324612294), (324774889, 324882544), (334353545, 334570087))
REL_BATCH = (4500000, 4530000)
HOMES_B = {"apartments", "dormitory", "residential", "terrace"}
HOUSE_B = {"house", "detached", "semidetached_house", "bungalow", "garage", "garages", "shed", "cabin"}
BIG_B = {"hotel", "hospital", "office", "university", "college", "stadium", "parking", "civic", "public", "government"}


SHOP_B = {"retail", "commercial", "supermarket", "kiosk"}
SHOP_A = {"restaurant", "fast_food", "cafe", "bar", "pub", "bank", "pharmacy", "fuel", "car_wash", "veterinary", "dentist", "clinic", "ice_cream", "cinema"}
NOT_A_SHOP = {"place_of_worship", "school", "library", "fire_station", "police", "community_centre", "kindergarten", "townhall", "social_facility"}


def xz(g): return ((g["lon"] - LON0) * MX, (g["lat"] - LAT0) * MZ)


def area(p): return abs(sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in range(len(p)))) * 0.5


def inside(poly, x, z):
    c = False
    for i in range(len(poly)):
        a, b = poly[i], poly[i - 1]
        if (a[1] > z) != (b[1] > z) and x < (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c


def inner_point(poly):
    cx, cz = sum(p[0] for p in poly) / len(poly), sum(p[1] for p in poly) / len(poly)
    if inside(poly, cx, cz): return cx, cz
    lo, hi = min(p[1] for p in poly), max(p[1] for p in poly); best = (0.0, cx, cz)
    for k in range(1, 12):
        z = lo + (hi - lo) * k / 12.0
        xs = sorted((b[0] - a[0]) * (z - a[1]) / (b[1] - a[1]) + a[0] for a, b in ((poly[i], poly[i - 1]) for i in range(len(poly))) if (a[1] > z) != (b[1] > z))
        for j in range(0, len(xs) - 1, 2):
            if xs[j + 1] - xs[j] > best[0]: best = (xs[j + 1] - xs[j], (xs[j] + xs[j + 1]) * 0.5, z)
    return best[1], best[2]


def outers(e):
    if e.get("geometry"): yield [xz(g) for g in e["geometry"]]
    for m in e.get("members", []) or []:
        if m.get("geometry") and m.get("role") == "outer": yield [xz(g) for g in m["geometry"]]


seen, cand = set(), []
for fn in ("buildings_core.json", "buildings_city.json"):
    for e in json.load(open(os.path.join(cache, fn), encoding="utf-8")).get("elements", []):
        if (e["type"], e["id"]) in seen: continue
        seen.add((e["type"], e["id"]))
        t = e.get("tags", {}); hv = t.get("height", "")
        if "building" not in t or not re.fullmatch(r"\s*\d+\s*", hv): continue
        lv = t.get("building:levels", ""); lv = float(lv) if re.fullmatch(r"\d+(\.\d+)?", lv) else 0.0
        came = REL_BATCH[0] <= e["id"] <= REL_BATCH[1] if e["type"] == "relation" else any(a <= e["id"] <= b for a, b in BATCHES)
        if t.get("building:levels") and not (came and lv > 0 and float(hv) / lv >= 7.8): continue
        b = t["building"]
        k = HOMES if b in HOMES_B else HOUSE if b in HOUSE_B else BIG if b in BIG_B or t.get("tourism") or t.get("amenity") in ("hospital", "university", "college", "parking") else SHOP if b in SHOP_B or t.get("shop") or t.get("amenity") in SHOP_A else PLAIN
        named = bool(t.get("amenity") in NOT_A_SHOP or t.get("name") or t.get("leisure") or t.get("office") or t.get("historic"))
        for poly in outers(e):
            if len(poly) < 4: continue
            if poly[0] == poly[-1]: poly = poly[:-1]
            x, z = inner_point(poly)
            cand.append((x, z, int(hv), k, area(poly), e["type"][0] + str(e["id"]), b, (t.get("name") or "").replace(",", " ")[:40], named, came, lv))

grid = {}
for i, c in enumerate(cand): grid.setdefault((int(c[0] // NEAR_M), int(c[1] // NEAR_M)), []).append(i)
zones = []
for e in json.load(open(os.path.join(cache, "layers", "landuse.json"), encoding="utf-8")).get("elements", []):
    if not (e.get("tags") or {}).get("landuse"): continue
    for poly in outers(e):
        if len(poly) > 3: zones.append((min(p[0] for p in poly), min(p[1] for p in poly), max(p[0] for p in poly), max(p[1] for p in poly), poly))


def in_zone(x, z): return any(q[0] <= x <= q[2] and q[1] <= z <= q[3] and inside(q[4], x, z) for q in zones)


def flat_like(c): return c[3] == HOMES or (c[3] == PLAIN and 250 <= c[4] <= 1500 and 18 <= c[2] <= 48 and not c[8])


rows, listing, mixed, blocks, left = [], [], 0, 0, []
for x, z, h, k, a, oid, b, name, named, came, lv in cand:
    if h < 12 or h > 120 or math.hypot(x - UPX, z - UPZ) < CORE_M: continue
    how = "levels" if lv else "import" if came else "proportion"
    if not came and k != HOUSE and b != "terrace" and h <= math.sqrt(a): left.append((oid, b, h, round(a), name, round(z / MZ + LAT0, 6), round(x / MX + LON0, 6))); continue
    near = [cand[j] for gx in (-1, 0, 1) for gz in (-1, 0, 1) for j in grid.get((int(x // NEAR_M) + gx, int(z // NEAR_M) + gz), ())]
    small = [c for c in near if c[4] < 1500 and math.hypot(c[0] - x, c[1] - z) < NEAR_M]
    low = sum(1 for c in small if c[2] <= 10)
    metric = len(small) >= 3 and low * 5 >= len(small)
    if metric and not lv:
        mixed += 1
        if k not in (PLAIN, SHOP) or a > 2500 or not 13 <= h <= 45: continue
    elif k == PLAIN and flat_like((x, z, h, k, a, oid, b, name, named)) and not in_zone(x, z):
        if sum(1 for c in near if flat_like(c) and math.hypot(c[0] - x, c[1] - z) < 130.0) >= 4 and not any(c[4] > 4000 and math.hypot(c[0] - x, c[1] - z) < 220.0 for c in near): k = HOMES; blocks += 1
    rows.append((int(round(x * 10)), int(round(z * 10)), h, k))
    listing.append((oid, b, h, round(h * 0.3048, 1), round(a), ("plain", "flats", "house", "big", "shop")[k] + (" in a metric ward" if metric else ""), how, name, round(z / MZ + LAT0, 6), round(x / MX + LON0, 6)))
rows.sort()
blob = b"".join(struct.pack("<iiBB", *r) for r in rows); b64 = base64.b64encode(blob).decode("ascii")
L = ["// GENERATED by tools/city/feet.py from the cached OpenStreetMap snapshot (ODbL; the game's credits name it).",
     "// Do not edit: run the tool. A row is a place, a number and a kind - no names (Docs: NO BRANDS).",
     "namespace PSXRacing.City", "{", "    public static partial class CityMeshes", "    {",
     "        /// <summary>Buildings whose mapped height is feet: rows of 10 bytes (int32 x, int32 z in decimetres, a point inside the outline; the",
     "        /// number; 0 plain, 1 flats, 2 a house, 3 a hotel, an office, a campus, a deck, 4 a shop), base64.</summary>",
     f"        const int FeetRowCount = {len(rows)};", "        static readonly string[] FeetRows =", "        {"]
L += [f'            "{b64[i:i + 120]}",' for i in range(0, len(b64), 120)] + ["        };", "    }", "}"]
text = "\n".join(L) + "\n"
print(f"heights in feet: {len(rows)} of {len(cand)} whole numbers ({len(left)} of other uploads left as metres; {mixed} stand in wards mapped in metres, {sum(1 for l in listing if "metric" in l[5])} of those taken); "
      f"plain {sum(r[3] == 0 for r in rows)}, flats {sum(r[3] == 1 for r in rows)} ({blocks} of them plain buildings in groups), houses {sum(r[3] == 2 for r in rows)}, big {sum(r[3] == 3 for r in rows)}, shops {sum(r[3] == 4 for r in rows)}")
if "--list" in sys.argv:
    with open(sys.argv[sys.argv.index("--list") + 1], "w", encoding="utf-8") as fo:
        fo.write("id,building,number,metres,area,why,how,name,lat,lon\n")
        for r in listing: fo.write(",".join(str(v) for v in r) + "\n")
    with open(sys.argv[sys.argv.index("--list") + 1].replace(".csv", "_left.csv"), "w", encoding="utf-8") as fo:
        fo.write("id,building,number,area,name,lat,lon\n")
        for r in left: fo.write(",".join(str(v) for v in r) + "\n")
if "--check" in sys.argv:
    sys.exit(0 if os.path.exists(OUT) and open(OUT, encoding="utf-8").read().replace("\r\n", "\n") == text else 1)
open(OUT, "w", encoding="utf-8", newline="\n").write(text)
print("wrote", OUT)

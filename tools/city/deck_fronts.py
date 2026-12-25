# EVERY PARKING DECK OF THE CITY (decks2-1224, 2026-12-24). tools/city/groundfloors.py lists the tagged buildings within 1.9 km of
# the Square, so only a deck inside the freeway loop is drawn as one; every other deck of the city (hospitals, SouthPark, the
# airport, the campus) wore an office front. This writes the rest: a point inside each deck's outline, its storeys, whether the
# overhead photo shows a deck there (deck_photo.tsv), and where driveways cross its outline.
#
#   py -3 tools/city/deck_fronts.py [--cache <tools/city/cache>] [--check]
#
# Reads the cached Overpass snapshot (buildings_core/_city.json, lots_core/_city.json, streets_core.json) and writes
# Assets/PSXRacing/Scripts/City/CityDeckFronts.Data.cs. Map data (c) OpenStreetMap contributors, ODbL. No names (Docs: NO BRANDS).
import json, math, os, re, sys, zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.argv, args = sys.argv[:1], sys.argv[1:]
ROOT = os.path.dirname(os.path.dirname(HERE))
cache = os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
if "--cache" in args: cache = args[args.index("--cache") + 1]
OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Scripts", "City", "CityDeckFronts.Data.cs")
LAT0, LON0 = 35.18456015184093, -80.81770185962013
MX = 111320.0 * math.cos(math.radians(35.18456)); MZ = 111132.0


def xz(lat, lon): return ((lon - LON0) * MX, (lat - LAT0) * MZ)


def geometry(e):
    if e.get("geometry"): return [xz(g["lat"], g["lon"]) for g in e["geometry"]]
    outer = [m for m in e.get("members", []) if m.get("geometry") and m.get("role") != "inner"]
    if outer: return [xz(g["lat"], g["lon"]) for g in max(outer, key=lambda m: len(m["geometry"]))["geometry"]]
    return None


def inside(poly, p):
    x, z = p; c = False
    for i in range(len(poly)):
        a, b = poly[i], poly[i - 1]
        if (a[1] > z) != (b[1] > z) and x < (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c


def inner_point(poly):
    cx = sum(p[0] for p in poly) / len(poly); cz = sum(p[1] for p in poly) / len(poly)
    if inside(poly, (cx, cz)): return cx, cz
    zs = [p[1] for p in poly]; lo, hi = min(zs), max(zs); best = None
    for k in range(1, 8):
        z = lo + (hi - lo) * k / 8.0; xs = []
        for i in range(len(poly)):
            a, b = poly[i], poly[i - 1]
            if (a[1] > z) != (b[1] > z): xs.append((b[0] - a[0]) * (z - a[1]) / (b[1] - a[1]) + a[0])
        xs.sort()
        for j in range(0, len(xs) - 1, 2):
            if best is None or xs[j + 1] - xs[j] > best[0]: best = (xs[j + 1] - xs[j], (xs[j] + xs[j + 1]) * 0.5, z)
    return (best[1], best[2]) if best else (cx, cz)


def seg_hit(p, q, a, b):
    r = (q[0] - p[0], q[1] - p[1]); s = (b[0] - a[0], b[1] - a[1]); den = r[0] * s[1] - r[1] * s[0]
    if abs(den) < 1e-9: return None
    t = ((a[0] - p[0]) * s[1] - (a[1] - p[1]) * s[0]) / den; u = ((a[0] - p[0]) * r[1] - (a[1] - p[1]) * r[0]) / den
    return (p[0] + r[0] * t, p[1] + r[1] * t) if 0 <= t <= 1 and 0 <= u <= 1 else None


def is_deck(t):
    if t.get("parking") in ("underground", "surface"): return False
    return t.get("parking") == "multi-storey" or t.get("building") == "parking"


def load(fn):
    p = os.path.join(cache, fn)
    return json.load(open(p, encoding="utf-8")).get("elements", []) if os.path.exists(p) else []


files = {fn: load(fn) for fn in ("buildings_core.json", "buildings_city.json", "lots_core.json", "lots_city.json", "streets_core.json")}
decks = {}
for fn in ("buildings_core.json", "buildings_city.json", "lots_core.json", "lots_city.json"):
    for e in files[fn]:
        t = e.get("tags", {}); key = (e["type"], e["id"])
        if key in decks or not is_deck(t): continue
        poly = geometry(e)
        if not poly or len(poly) < 4: continue
        if poly[0] == poly[-1]: poly = poly[:-1]
        lv = 0
        for k in ("building:levels", "parking:levels"):
            try: lv = max(lv, int(float(t.get(k, 0))))
            except ValueError: pass
        hm = re.fullmatch(r"\s*(\d+(?:\.\d+)?)\s*(m|'|ft)?\s*", t.get("height", "")); h = float(hm.group(1)) if hm else 0.0
        if hm and (hm.group(2) in ("'", "ft") or (h > 40 and not lv and math.hypot(poly[0][0] + 2310, poly[0][1] - 4728) > 1300)): h *= 0.3048   # (feet: tools/city/feet.py says why)
        decks[key] = (poly, lv, h)


def area(p): return abs(sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in range(len(p)))) * 0.5


def storeys(i, poly, lv, h):
    """Covered storeys under the open top: tagged, else the tagged height at 3.05 m a storey under a 1.05 m parapet, else by the size."""
    if lv: return max(1, min(lv, 12)), "levels"
    if h: return max(1, min(round((h - 1.05) / 3.05), 12)), "height"
    a, q = area(poly), zlib.crc32(str(i).encode())
    return (3 if a < 1200 else 4 + q % 2 if a < 2200 else 4 + q % 3 if a < 4500 else 4 + q % 2 if a < 9000 else 4), "size"


photo = {}
for l in open(os.path.join(HERE, "deck_photo.tsv"), encoding="utf-8"):
    c = l.rstrip("\n").split("\t")
    if len(c) > 1 and not l.startswith("#") and c[0] != "id": photo[c[0]] = c[1]
rows = []; how = {}
for (ty, i), (poly, lv, h) in decks.items():
    x, z = inner_point(poly); n, w = storeys(i, poly, lv, h); how[w] = how.get(w, 0) + 1
    v = photo.get(ty[0] + str(i), "loop"); rows.append((round(x, 1), round(z, 1), n, 0 if v == "no" else 1, i, v, w))
rows.sort()

boxes = [(min(p[0] for p in q) - 1, max(p[0] for p in q) + 1, min(p[1] for p in q) - 1, max(p[1] for p in q) + 1, q, i) for (ty, i), (q, lv, h) in decks.items()]
doors = []; seen = set()
for fn in ("streets_core.json", "lots_core.json", "lots_city.json"):
    for e in files[fn]:
        if e.get("type") != "way" or e.get("tags", {}).get("highway") != "service" or not e.get("geometry") or e["id"] in seen: continue
        seen.add(e["id"]); line = [xz(g["lat"], g["lon"]) for g in e["geometry"]]
        lx0, lx1, lz0, lz1 = min(p[0] for p in line), max(p[0] for p in line), min(p[1] for p in line), max(p[1] for p in line)
        for x0, x1, z0, z1, poly, did in boxes:
            if lx1 < x0 or lx0 > x1 or lz1 < z0 or lz0 > z1: continue
            for i in range(len(line) - 1):
                for j in range(len(poly)):
                    h = seg_hit(line[i], line[i + 1], poly[j], poly[j - 1])
                    if h and not any(d[3] == did and math.hypot(d[0] - h[0], d[1] - h[1]) < 12 for d in doors):
                        doors.append((round(h[0], 1), round(h[1], 1), e["id"], did))
doors.sort()
L = ["// GENERATED by tools/city/deck_fronts.py from the cached OpenStreetMap snapshot (ODbL; the game's credits name it).",
     "// Do not edit: run the tool. A row is a place - no names (Docs: NO BRANDS).",
     "namespace PSXRacing.City", "{", "    public static partial class CityMeshes", "    {",
     "        /// <summary>Every parking deck of the city: a point inside its outline (x east, z north, metres), its covered storeys, and 1 a deck / 0 left as it was (tools/city/deck_photo.tsv).</summary>",
     "        static readonly float[] DfDecks =", "        {"]
L += [f"            {x:.1f}f, {z:.1f}f, {n}, {ok},   // {i} {v}, {w}" for x, z, n, ok, i, v, w in rows]
L += ["        };", "        /// <summary>Where a driveway crosses a parking deck's outline: an entrance (x, z).</summary>",
      "        static readonly float[] DfDoors =", "        {"]
L += [f"            {x:.1f}f, {z:.1f}f,   // service way {w} into {d}" for x, z, w, d in doors]
L += ["        };", "    }", "}"]
text = "\n".join(L) + "\n"
print(f"deck fronts: {len(rows)} parking decks, {sum(r[3] for r in rows)} drawn as decks, storeys from {how}, {len(doors)} entrances into {len(set(d[3] for d in doors))} of them")
if "--check" in args:
    old = open(OUT, encoding="utf-8").read().replace("\r\n", "\n") if os.path.exists(OUT) else ""
    print("up to date" if old == text else "STALE: run it without --check"); sys.exit(0 if old == text else 1)
open(OUT, "w", encoding="utf-8", newline="\n").write(text); print("wrote", OUT)

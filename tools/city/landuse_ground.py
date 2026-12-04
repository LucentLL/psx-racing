# THE GROUND'S PARCELS (city-ground, 2026-12-03): OpenStreetMap landuse=commercial / retail / industrial
# outlines from the cached Overpass layer (layers/landuse.json, fetched by tools/city/fetch/fetch_layers.mjs,
# pinned to the road snapshot) into Assets/PSXRacing/Resources/charlotte_landuse.bytes, for the city ground's
# yards (CityMeshes.Ground2.cs): a yard is paved only inside its building's parcel.
#
#   py -3 tools/city/landuse_ground.py [--cache <tools/city/cache>]   (or PSX_CITY_CACHE; from a worktree
#   point it at the main checkout's cache, read only)
#
# PLND v1: u32 'PLND' | i32 1 | i32 rings | per ring: u8 kind (1 commercial, 2 retail, 3 industrial) |
# u8 flags (1 = an inner ring: a hole) | u16 n | f32 x0, z0 | n x (i16 dx, i16 dz) decimetres from (x0, z0).
# Game metres as tools/city/lowrise.py. Rings simplified (Douglas-Peucker, 0.5 m). No names or other tags.
# Data (c) OpenStreetMap contributors, ODbL 1.0.
import json, math, os, struct, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
cache = os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
if "--cache" in sys.argv: cache = sys.argv[sys.argv.index("--cache") + 1]
OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Resources", "charlotte_landuse.bytes")
LAT0, LON0 = 35.18456015184093, -80.81770185962013
MX = 111320.0 * math.cos(math.radians(35.18456)); MZ = 111132.0
KIND = {"commercial": 1, "retail": 2, "industrial": 3}


def xz(g): return ((g["lon"] - LON0) * MX, (g["lat"] - LAT0) * MZ)


def dp(pts, tol):
    if len(pts) < 3: return pts
    a, b = pts[0], pts[-1]; dx, dz = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dz)
    best, bi = -1.0, 0
    for i in range(1, len(pts) - 1):
        p = pts[i]
        d = abs(dx * (a[1] - p[1]) - dz * (a[0] - p[0])) / L if L > 1e-9 else math.hypot(p[0] - a[0], p[1] - a[1])
        if d > best: best, bi = d, i
    if best <= tol: return [a, b]
    return dp(pts[:bi + 1], tol)[:-1] + dp(pts[bi:], tol)


def simplify(ring):
    if ring[0] == ring[-1]: ring = ring[:-1]
    if len(ring) < 3: return None
    # split at the farthest point from the first, simplify both halves
    far = max(range(len(ring)), key=lambda i: (ring[i][0] - ring[0][0]) ** 2 + (ring[i][1] - ring[0][1]) ** 2)
    a = dp(ring[:far + 1], 0.5); b = dp(ring[far:] + [ring[0]], 0.5)
    out = a[:-1] + b[:-1]
    return out if len(out) >= 3 else None


def join(segs):
    """Join a relation's member lines into closed rings."""
    segs = [list(s) for s in segs if len(s) >= 2]
    rings = []
    while segs:
        cur = segs.pop(0)
        changed = True
        while cur[0] != cur[-1] and changed:
            changed = False
            for i, s in enumerate(segs):
                if s[0] == cur[-1]: cur += s[1:]
                elif s[-1] == cur[-1]: cur += s[::-1][1:]
                elif s[-1] == cur[0]: cur = s[:-1] + cur
                elif s[0] == cur[0]: cur = s[::-1][:-1] + cur
                else: continue
                segs.pop(i); changed = True; break
        if cur[0] == cur[-1] and len(cur) >= 4: rings.append(cur)
    return rings


src = os.path.join(cache, "layers", "landuse.json")
j = json.load(open(src, encoding="utf-8"))
rings = []
for e in j["elements"]:
    k = KIND.get(e.get("tags", {}).get("landuse"))
    if not k: continue
    if e["type"] == "way" and e.get("geometry"):
        g = [xz(p) for p in e["geometry"]]
        if g[0] == g[-1]: rings.append((k, 0, g))
    elif e["type"] == "relation":
        for role, flag in (("outer", 0), ("inner", 1)):
            segs = [[xz(p) for p in m["geometry"]] for m in e.get("members", []) if m.get("role") == role and m.get("geometry")]
            for r in join(segs): rings.append((k, flag, r))
buf = bytearray(struct.pack("<Iii", 0x444E4C50, 1, 0))
n = 0; verts = 0
for k, flag, r in rings:
    s = simplify(r)
    if not s: continue
    x0, z0 = s[0]
    if any(abs(p[0] - x0) > 3200 or abs(p[1] - z0) > 3200 for p in s): continue   # an i16 decimetre span; none this big in the cache
    buf += struct.pack("<BBHff", k, flag, len(s), x0, z0)
    for p in s: buf += struct.pack("<hh", int(round((p[0] - x0) * 10)), int(round((p[1] - z0) * 10)))
    n += 1; verts += len(s)
struct.pack_into("<i", buf, 8, n)
open(OUT, "wb").write(buf)
print(f"charlotte_landuse.bytes: {n} rings, {verts} vertices, {len(buf)} bytes, from {src} (osm_base {j.get('osm3s', {}).get('timestamp_osm_base')})")

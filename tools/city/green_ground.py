# THE GROUND'S GREEN OUTLINES (city-ground round 3, 2026-12-04, with the owner's yes): OpenStreetMap parks,
# mapped grass, pitches, playgrounds, gardens, recreation grounds, golf courses, nature reserves, cemeteries and
# school / college / university grounds from the cached Overpass layer (layers/green.json, fetched by
# tools/city/fetch/fetch_layers.mjs --only green, pinned to the road snapshot) into
# Assets/PSXRacing/Resources/charlotte_green.bytes: inside these the city ground is green (no asphalt yard, no
# yard rows, no concrete from a parcel rule; CityMeshes.Green.cs).
#
# THE OWNER'S CONDITION (2026-12-04): "do not make them too accurate out of respect for the cemeteries and to
# avoid issues with schools". So the file keeps ONE class (green) and the geometry only: no name, no tag, no
# kind (a cemetery, a school and a park are the same record), rings simplified to 2 m and stored in half
# metres, nothing under 150 m2. The JSON itself never ships and never goes into git.
#
#   py -3 tools/city/green_ground.py --src <dir that holds layers/green.json>   (or PSX_CITY_CACHE / tools/city/cache)
#
# PGRN v1: u32 'PGRN' | i32 1 | i32 rings | per ring: u8 class (1 = green) | u8 flags (1 = an inner ring: a hole)
# | u16 n | f32 x0, z0 | n x (i16 dx, i16 dz) half metres from (x0, z0). Game metres as tools/city/lowrise.py.
# Data (c) OpenStreetMap contributors, ODbL 1.0.
import json, math, os, struct, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
src_dir = os.environ.get("PSX_CITY_CACHE") or os.path.join(HERE, "cache")
if "--src" in sys.argv: src_dir = sys.argv[sys.argv.index("--src") + 1]
OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Resources", "charlotte_green.bytes")
LAT0, LON0 = 35.18456015184093, -80.81770185962013
MX = 111320.0 * math.cos(math.radians(35.18456)); MZ = 111132.0
TOL, MIN_M2, Q = 2.0, 150.0, 0.5
GREEN_LEISURE = {"park", "garden", "golf_course", "pitch", "playground", "recreation_ground", "nature_reserve", "dog_park"}
GREEN_LANDUSE = {"cemetery", "grass", "recreation_ground", "village_green", "meadow"}
GREEN_AMENITY = {"school", "grave_yard", "college", "university"}


def is_green(t):   # read only to choose; nothing of it is written
    return t.get("leisure") in GREEN_LEISURE or t.get("landuse") in GREEN_LANDUSE or t.get("amenity") in GREEN_AMENITY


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


def area(r): return 0.5 * abs(sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r))))


def simplify(ring):
    if ring[0] == ring[-1]: ring = ring[:-1]
    if len(ring) < 3: return None
    far = max(range(len(ring)), key=lambda i: (ring[i][0] - ring[0][0]) ** 2 + (ring[i][1] - ring[0][1]) ** 2)
    out = dp(ring[:far + 1], TOL)[:-1] + dp(ring[far:] + [ring[0]], TOL)[:-1]
    return out if len(out) >= 3 and area(out) >= MIN_M2 else None


def join(segs):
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


src = os.path.join(src_dir, "layers", "green.json")
j = json.load(open(src, encoding="utf-8"))
rings = []
for e in j["elements"]:
    if not is_green(e.get("tags", {})): continue
    if e["type"] == "way" and e.get("geometry"):
        g = [xz(p) for p in e["geometry"]]
        if g[0] == g[-1]: rings.append((0, g))
    elif e["type"] == "relation":
        for role, flag in (("outer", 0), ("inner", 1)):
            segs = [[xz(p) for p in m["geometry"]] for m in e.get("members", []) if m.get("role") == role and m.get("geometry")]
            for r in join(segs): rings.append((flag, r))
buf = bytearray(struct.pack("<Iii", 0x4E524750, 1, 0))
n = 0; verts = 0; skipped = 0
for flag, r in rings:
    s = simplify(r)
    if not s: skipped += 1; continue
    x0, z0 = round(s[0][0] / Q) * Q, round(s[0][1] / Q) * Q
    if any(abs(p[0] - x0) > 16000 or abs(p[1] - z0) > 16000 for p in s): skipped += 1; continue
    buf += struct.pack("<BBHff", 1, flag, len(s), x0, z0)
    for p in s: buf += struct.pack("<hh", int(round((p[0] - x0) / Q)), int(round((p[1] - z0) / Q)))
    n += 1; verts += len(s)
struct.pack_into("<i", buf, 8, n)
open(OUT, "wb").write(buf)
print(f"charlotte_green.bytes: {n} rings ({skipped} dropped: under {MIN_M2:.0f} m2 or unjoinable), {verts} vertices, {len(buf)} bytes; one class, no tags")

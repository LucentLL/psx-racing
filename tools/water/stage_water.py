# STAGE WATER (water3-1221): the lake's outline and the river's line of a mountain stage as a small runtime file,
# Resources/stagewater_<Scene>.json, from the stage's own world file (Art/<stage>/<pre>_world.json, tools/roads/bake_world.mjs:
# (c) OpenStreetMap contributors, ODbL, and USGS 3DEP). Scripts/StageWater.cs makes the water physics' surfaces from it in a
# scene that was built before WaterSurface; a scene built since carries its own and never reads it.
#   py -I tools/water/stage_water.py        (writes both files, and checks every station of each route dry)
import json, os
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PSXRacing")
STAGES = [("LakeLure", "Art/LakeLure/lure_world.json", "Resources/lure_stage.json"),
          ("ChimneyRock", "Art/ChimneyRock/chimney_world.json", "Resources/chimney_stage.json")]

def simplify(p, tol):
    if len(p) < 4: return p
    keep = [False] * len(p); keep[0] = keep[-1] = True; st = [(0, len(p) - 1)]
    while st:
        a, b = st.pop(); ax, az = p[a]; bx, bz = p[b]; dx, dz = bx - ax, bz - az; L = (dx * dx + dz * dz) ** .5
        worst, at = 0., -1
        for i in range(a + 1, b):
            x, z = p[i]; d = abs((x - ax) * dz - (z - az) * dx) / L if L > 1e-6 else ((x - ax) ** 2 + (z - az) ** 2) ** .5
            if d > worst: worst, at = d, i
        if worst > tol: keep[at] = True; st += [(a, at), (at, b)]
    return [q for q, k in zip(p, keep) if k]

def inside(x, z, rings):
    c = False
    for r in rings:
        j = len(r) - 1
        for i in range(len(r)):
            if (r[i][1] > z) != (r[j][1] > z) and x < r[i][0] + (z - r[i][1]) / (r[j][1] - r[i][1]) * (r[j][0] - r[i][0]): c = not c
            j = i
    return c

for scene, world, route in STAGES:
    d = json.load(open(os.path.join(ROOT, world), encoding="utf-8"))
    pairs = lambda a: [(a[i], a[i + 1]) for i in range(0, len(a) - 1, 2)]
    rings = [simplify(pairs(r["xz"]), 0.8) for r in d["lake"]]
    outer = [r for r, q in zip(rings, d["lake"]) if not q["hole"]]
    R = d["river"]; line = pairs(R["xz"]); last = len(line) - 1
    for i, (x, z) in enumerate(line):
        if inside(x, z, outer): last = i; break      # (the lake draws the rest, as the stage builder has it)
    n = last + 1
    out = {"lakeY": round(d["lakeLevelY"], 3),
           "lake": [{"xz": [round(v, 1) for q in r for v in q]} for r in rings],
           "river": {"xz": [round(v, 1) for q in line[:n] for v in q], "y": [round(v, 2) for v in R["y"][:n]],
                     "w": [round(v, 1) for v in R["w"][:n]], "speed": [round(v, 2) for v in R["speed"][:n]],
                     "white": [round(v, 2) for v in R["white"][:n]]}}      # (white: only the picture's, StageWater.DrawRiver)
    path = os.path.join(ROOT, "Resources", f"stagewater_{scene}.json")
    json.dump(out, open(path, "w", encoding="utf-8", newline="\n"), separators=(",", ":"))
    # every station of the route against it: is the road under the water anywhere?
    xyz = json.load(open(os.path.join(ROOT, route), encoding="utf-8"))["xyz"]; wet = over = 0; worst = (0, None)
    for i in range(0, len(xyz), 3):
        x, y, z = xyz[i:i + 3]; wy = None
        if inside(x, z, rings): wy = d["lakeLevelY"]
        else:
            for k in range(n - 1):
                (ax, az), (bx, bz) = line[k], line[k + 1]; ux, uz = bx - ax, bz - az; L2 = ux * ux + uz * uz
                t = max(0., min(1., ((x - ax) * ux + (z - az) * uz) / L2)) if L2 else 0.
                hw = R["w"][k] * .5 + 1.2
                if (x - ax - ux * t) ** 2 + (z - az - uz * t) ** 2 < hw * hw: wy = R["y"][k] + (R["y"][k + 1] - R["y"][k]) * t; break
        if wy is None: continue
        over += 1
        if wy > y + .02: wet += 1; worst = max(worst, (wy - y, i // 3))
    print(f"{scene}: {os.path.getsize(path) / 1024:.0f} kB, lake {[len(r) for r in rings]} points at y {out['lakeY']}, river {n} of {len(line)} stations; route {len(xyz) // 3} stations, {over} over water, {wet} UNDER it" + (f" (worst {worst[0]:.2f} m at {worst[1]})" if wet else ""))

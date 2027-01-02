# The car that opens (run inside civic_v59.py). What the delivery leaves to its running gear and its own floor sheet is made good here:
#   the cabin's floor, v39's flat one
#   dark panels between the front wheels and the open bay (an open hood showed the wheel and the road beside the car)
#   backs for the loose covers where one could look through them from behind
#   the slits beside the lower gate, which stays shut in the game
#   Engine_Mount as glb2parts.py wants it, and the seats of the stand-in kit: both v39's, the mount and the engine have not moved
UV_DARK = (240.0 / 1600, 1 - 771.0 / 800)      # dark and, in the paint mask, matte (the texel at 280, 765 mirrors the sky)
def add_tris(o, tris_w, uv=UV_DARK, off=None):   # world triangles into an object, one texel
    me = o.data; MI = o.matrix_world.inverted(); nn = [tuple(l.vector) for l in me.corner_normals]
    bm = bmesh.new(); bm.from_mesh(me); l0 = bm.loops.layers.uv.active; R = o.matrix_world.to_3x3().inverted()
    for t in tris_w:
        f = bm.faces.new([bm.verts.new(MI @ p) for p in t]); f.material_index = 0
        for i, l in enumerate(f.loops): l[l0].uv = uv if not isinstance(uv[0], tuple) else uv[i]
        n = (R @ (t[1] - t[0]).cross(t[2] - t[0]).normalized()).normalized(); nn += [tuple(n)] * 3
    bm.to_mesh(me); bm.free(); me.normals_split_custom_set(nn)
bay = sc.objects["Bay"]; well = sc.objects["TrunkWell"]
# ---- the cabin's floor: v39's flat one (below, with the dashboard). The game lays its own carpet and seats on it; the delivery's pan has ribs and a
# tunnel that come up through both, so its upper side stays out (its underside is the closed car's)
# ---- what the delivery leaves out and v39 had (same frame, same sheet): dashboard, steering wheel, rear bench, and the bay's painted metal
def add_faces(o, fs):   # (three corners, their places on the sheet, their normals or None) into an object
    me = o.data; MI = o.matrix_world.inverted(); R = o.matrix_world.to_3x3().inverted(); nn = [tuple(l.vector) for l in me.corner_normals]
    bm = bmesh.new(); bm.from_mesh(me); l0 = bm.loops.layers.uv.active
    for p, uv, nor in fs:
        f = bm.faces.new([bm.verts.new(MI @ q) for q in p]); f.material_index = 0
        for l, u in zip(f.loops, uv): l[l0].uv = u
        flat = (p[1] - p[0]).cross(p[2] - p[0]).normalized(); nn += [tuple((R @ Vector(n)).normalized()) for n in (nor or [flat] * 3)]
    bm.to_mesh(me); bm.free(); me.normals_split_custom_set(nn)
before = set(bpy.data.objects); bpy.ops.wm.obj_import(filepath=os.path.join(V39, "hatch_93_v39_open.obj"), forward_axis='NEGATIVE_Z', up_axis='Y')
old = [o for o in bpy.data.objects if o not in before]; O39 = {}
for o in old:
    uv = o.data.uv_layers.active.data; cn = o.data.corner_normals; M = o.matrix_world; R = M.to_3x3(); o.data.calc_loop_triangles()
    O39[o.name.split(".")[0]] = [([M @ o.data.vertices[v].co for v in t.vertices], [tuple(uv[l].uv) for l in t.loops], [tuple(R @ cn[l].vector) for l in t.loops]) for t in o.data.loop_triangles]
for o in old: bpy.data.objects.remove(o, do_unlink=True)
mid = lambda p: (p[0] + p[1] + p[2]) / 3
have = tree(tris_of([well])); cab = []
for f in O39["TrunkWell"]:
    c = mid(f[0])
    cargo = abs((f[0][1] - f[0][0]).cross(f[0][2] - f[0][0]).z) > 0.6 and 0.49 < c.z < 0.59     # the cargo floor, one board over the spare wheel: above and below
    if cargo: pass
    elif c.y < -0.98:   # behind the bench only the side trim, as far as it stands inside the new skin
        if abs(c.x) < 0.42 or c.z < 0.42 or c.z > 1.02: continue
        if any((h := skin_tree.find_nearest(q))[0] is not None and h[3] < 0.05 and (q - h[0]).dot(h[1]) > -0.004 for q in f[0] + [c]): continue
    elif c.z < 0.255 and (f[0][1] - f[0][0]).cross(f[0][2] - f[0][0]).normalized().z < 0.9 or c.z > (1.02 if -0.80 < c.y < -0.60 else 0.95): continue   # under the flat floor, the roof lining
    if all(have.find_nearest(q)[3] < 0.004 for q in f[0] + [c]): continue                         # the delivery has it
    cab.append(f)
add_faces(well, cab); print("PREP dashboard and bench from v39: %d triangles" % len(cab))

# the bay: v39's side panels, towers, front cross piece and cowl (body color) in place of the delivery's towers and bare rails
RED = None
for f in O39["Bay"]:
    x, y = [sum(u[k] for u in f[1]) / 3 for k in (0, 1)]
    if x * 1600 > 1500 and (1 - y) * 800 < 42: RED = tuple(f[1][0]); break
outer = [o for o in sc.objects if o.type == "MESH" and not o.name.startswith("Wheel") and o.name not in ("Bay", "Headlight_Lenses") and not o.name.startswith("Hood")]
near = tree(tris_of(outer)); new = []; random.seed(5)
def dirs(n):
    out = []
    for i in range(n):
        z = 1 - 2 * (i + .5) / n; r = math.sqrt(1 - z * z); a = i * 2.399963; out.append(Vector((r * math.cos(a), r * math.sin(a), z)))
    return out
ALL = dirs(240); UP = [d for d in ALL if d.z > 0.18]
def spots(p, n): return [p[0] * a + p[1] * b + p[2] * c + n * 0.0004 for a, b, c in ((1/3, 1/3, 1/3), (.8, .1, .1), (.1, .8, .1), (.1, .1, .8))]
def seen(p, bvh, D, flip=False):   # from how many of the directions somebody outside sees this side of it
    n = (p[1] - p[0]).cross(p[2] - p[0])
    if n.length < 2e-9: return 0.0
    n.normalize(); n = -n if flip else n; k = t = 0
    for q in spots(p, n):
        for d in D:
            if d.dot(n) < 0.05: continue
            t += 1; k += bvh.ray_cast(q, d, 9)[0] is None
    return k / max(1, t)
for f in O39["Bay"]: new.append(f)
n_bay = len(new); T39 = tree([(0, 0, f[0]) for f in O39["Bay"] + O39["Body"] + O39.get("Fender_L", [])])
for f in O39["Body"]:   # the front cross piece and the ledges under the hood's edge are v39's body
    c = mid(f[0]); x, y = [sum(u[k] for u in f[1]) / 3 for k in (0, 1)]
    if not (0.98 < c.y < 2.03 and abs(c.x) < 0.72 and c.z > 0.56) or not (1490 < x * 1600 and (1 - y) * 800 < 42 or 150 < x * 1600 < 350 and (1 - y) * 800 > 725): continue   # (one-color faces only: no piece of the old skin)
    if near.find_nearest(c)[3] < 0.004 or seen(f[0], T39, UP) < 0.01: continue   # the new skin has it; nobody sees it with the hood up
    new.append(f)
new = [f for f in new if not (near.find_nearest(mid(f[0]))[3] < 0.0025 and all(near.find_nearest(q)[3] < 0.004 for q in f[0]))]
covered = tree([(0, 0, f[0]) for f in new] + tris_of(outer))   # ahead of the radiator only what an open hood shows: the rest would stick out with the bumper gone
new = [f for f in new if mid(f[0]).y < 1.72 or seen(f[0], covered, UP) > 0.01]
print("PREP the bay's metal from v39: %d triangles of its bay (%d) and body" % (len(new), n_bay))
# the delivery's own frame stays where the metal hides it from above: it stands there when a fender or the bumper is gone, in body color
own = tris_of([bay]); full = tree([(0, 0, f[0]) for f in new] + tris_of(outer)); cut = set(); red = 0
for ob, pi, p in own:
    if seen(p, full, UP) > 0.0: cut.add(pi)
keep = [p for p in range(len(bay.data.polygons)) if p not in cut]; cut_faces(bay, cut); uvb = bay.data.uv_layers.active.data
for p in bay.data.polygons:
    x, y = sheet_at(bay.data, p)
    if 340 < x < 400 and y > 715:
        red += 1
        for l in p.loop_indices: uvb[l].uv = RED
print("PREP the delivery's frame: %d of %d faces stay under it, %d in body color" % (len(keep), len(keep) + len(cut), red))
# dark panels between the front wheels and the bay, where nothing of this stands
wall = []
for s in (-1, 1):
    X = 0.612 * s; q = [Vector(p) for p in ((X, 0.94, 0.17), (X, 1.63, 0.17), (X, 1.63, 0.66), (X, 0.94, 0.66))]
    for t in ((0, 1, 2), (0, 2, 3), (2, 1, 0), (3, 2, 0)): wall.append([q[i] for i in t])
wall = [p for p in wall if seen(p, full, UP) == 0.0]; add_tris(bay, wall); print("PREP dark panels beside the wheels: %d triangles" % len(wall))
# with a fender or the bumper gone the metal is seen from outside: it needs its other side
bare = tree([(0, 0, f[0]) for f in new] + tris_of([o for o in outer if not o.name.startswith(("Fender_", "Bumper_"))] + [bay])); back = []
SIDE = [d for d in ALL if abs(d.z) < 0.55]
for p, uv, nor in new:
    c = mid(p)
    if c.z < 0.16: continue
    if seen(p, bare, SIDE, True) > 0.02:
        n = (p[1] - p[0]).cross(p[2] - p[0]).normalized() * 0.002; back.append(([p[0] - n, p[2] - n, p[1] - n], [uv[0], uv[2], uv[1]], None))
with_back = tree([(0, 0, f[0]) for f in new + back] + tris_of([o for o in outer if not o.name.startswith(("Fender_", "Bumper_"))] + [bay]))
blind = {pi for ob, pi, p in tris_of([bay])} - {pi for ob, pi, p in tris_of([bay]) if seen(p, with_back, ALL) > 0}
cut_faces(bay, blind); print("PREP of the frame nobody ever sees: %d faces" % len(blind))
add_faces(bay, new + back); print("PREP other side of the metal: %d triangles" % len(back)); metal = tree([(0, 0, f[0]) for f in new])
# ---- v39's floor ends in the bumper's lip: that part goes with the bumper
me = floor.data; uvf = me.uv_layers.active.data; cnf = me.corner_normals; lip = []; cut = set(); me.calc_loop_triangles(); M = floor.matrix_world
for t in me.loop_triangles:
    c = M @ me.polygons[t.polygon_index].center
    if c.y > 1.70 or c.y > 1.52 and abs(c.x) > 0.50:
        cut.add(t.polygon_index); lip.append(([M @ me.vertices[v].co for v in t.vertices], [tuple(uvf[l].uv) for l in t.loops], [tuple(cnf[l].vector) for l in t.loops]))
add_faces(sc.objects["Bumper_F_Inner"], lip); cut_faces(floor, cut); print("PREP the floor's front lip goes with the bumper: %d triangles" % len(lip))
# ---- backs of the loose covers
random.seed(4); DIR = []
for i in range(80):
    z = 1 - 2 * (i + .5) / 80; r = math.sqrt(1 - z * z); a = i * 2.399963; DIR.append(Vector((r * math.cos(a), r * math.sin(a), z)))
for name in ("Fender_L", "Fender_R", "Bumper_F", "Bumper_R"):
    o = sc.objects[name]; inner = sc.objects[name + "_Inner"]; own = tris_of([o]); bv = tree(own + tris_of([inner])); back = []
    for ob, pi, p in own:
        n = (p[1] - p[0]).cross(p[2] - p[0])
        if n.length < 2e-7: continue
        n.normalize(); c = (p[0] + p[1] + p[2]) / 3 - n * 0.0005; free = tot = 0
        for d in DIR:
            if d.dot(n) > -0.15: continue
            tot += 1; free += bv.ray_cast(c, d, 3)[0] is None
        if free > (0.04 if name[0] == "F" else 0.12) * tot: back.append([p[0] - n * 0.003, p[2] - n * 0.003, p[1] - n * 0.003])
    add_tris(inner, back); print("PREP back of %s: %d triangles" % (name, len(back)))
# the covers' inner sides must not come out through the bay's metal: with the cover on, they are behind it
roofless = tree(tris_of([o for o in sc.objects if o.type == "MESH" and not o.name.startswith(("Wheel", "Hood")) and o.name != "Headlight_Lenses"])); n = 0
for name in ("Fender_L_Inner", "Fender_R_Inner", "Bumper_F_Inner"):
    o = sc.objects[name]; cut = set()
    for ob, pi, p in tris_of([o]):
        if mid(p).z > 0.35 and min(metal.find_nearest(q)[3] for q in p + [mid(p)]) < 0.015 and seen(p, roofless, UP) > 0: cut.add(pi)
    n += len(cut); cut_faces(o, cut)
print("PREP inner sides that came out through the bay: %d faces" % n)
# ---- beside the lower gate
lin = body_from("hatch_93_v39.obj"); slit = []
for p in lin.data.polygons:
    c = p.center
    if not (c.y < -1.60 and 0.60 < c.z < 0.93 and abs(c.x) > 0.48 and p.normal.y < -0.2): continue
    vs = [lin.data.vertices[v].co - p.normal * 0.016 for v in p.vertices]
    if any((h := skin_tree.find_nearest(q))[0] is not None and h[3] < 0.05 and (q - h[0]).dot(h[1]) > -0.003 for q in vs + [c - p.normal * 0.016]): continue
    for i in range(1, len(vs) - 1): slit.append([vs[0].copy(), vs[i].copy(), vs[i + 1].copy()])
bpy.data.objects.remove(lin, do_unlink=True); add_tris(well, slit); print("PREP behind the gate's slits: %d triangles" % len(slit))
# ---- the mount and the kit's seats (see civic_v39.py)
em = sc.objects["Engine_Mount"]
assert (em.matrix_world.translation - Vector((0.11, 1.47, 0.39))).length < 1e-3, "prep: the mount moved: %s" % em.matrix_world.translation
em["layout"] = "transverse"; em["clear_box_m"] = [0.525, 0.49, 0.385, 0.30, 0.385, 0.22]; em["downpipe_m"] = [0.0, 1.70, 0.22]; em["downpipe_side"] = "+X"
SEATS = {"Kit_Radiator": (0.0, 1.850, 0.215, 0), "Kit_Fan": (0.177, 1.795, 0.245, 0), "Kit_Overflow": (0.575, 1.775, 0.42, 0),
         "Kit_Battery": (0.335, 1.135, 0.36, 90), "Kit_BrakeMaster": (-0.43, 1.06, 0.62, 0), "Kit_PSReservoir": (-0.345, 1.16, 0.56, 0),
         "Kit_FuseBox": (-0.55, 1.78, 0.52, 0), "Kit_WasherBottle": (-0.575, 1.78, 0.30, 0), "Kit_Intercooler": (0.0, 1.925, 0.20, 0)}
for n, (x, y, z, yaw) in SEATS.items():
    e = bpy.data.objects.new(n, None); sc.collection.objects.link(e)
    e.location = (x, y, z); e.rotation_euler = (0, 0, math.radians(yaw)); e.parent = bay; e.matrix_parent_inverse = bay.matrix_world.inverted()

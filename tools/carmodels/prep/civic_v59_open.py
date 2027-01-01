# The car that opens (run inside civic_v59.py). What the delivery leaves to its running gear and its own floor sheet is made good here:
#   the cabin's floor (Floor_Cabin), turned to face up, in the sheet's dark texel
#   dark panels between the front wheels and the open bay (an open hood showed the wheel and the road beside the car)
#   backs for the loose covers where one could look through them from behind
#   the slits beside the lower gate, which stays shut in the game
#   Engine_Mount as glb2parts.py wants it, and the seats of the stand-in kit: both v39's, the mount and the engine have not moved
UV_DARK = (280.0 / 1600, 1 - 765.0 / 800)
def add_tris(o, tris_w, uv=UV_DARK, off=None):   # world triangles into an object, one texel
    me = o.data; MI = o.matrix_world.inverted(); nn = [tuple(l.vector) for l in me.corner_normals]
    bm = bmesh.new(); bm.from_mesh(me); l0 = bm.loops.layers.uv.active; R = o.matrix_world.to_3x3().inverted()
    for t in tris_w:
        f = bm.faces.new([bm.verts.new(MI @ p) for p in t]); f.material_index = 0
        for i, l in enumerate(f.loops): l[l0].uv = uv if not isinstance(uv[0], tuple) else uv[i]
        n = (R @ (t[1] - t[0]).cross(t[2] - t[0]).normalized()).normalized(); nn += [tuple(n)] * 3
    bm.to_mesh(me); bm.free(); me.normals_split_custom_set(nn)
bay = sc.objects["Bay"]; well = sc.objects["TrunkWell"]
# ---- the cabin's floor
for ob, pi, p in tris_of([floor]):   # beside the delivery's floor, out to the sills: the painted floor's back
    c = (p[0] + p[1] + p[2]) / 3
    if abs(c.x) > 0.5 and -1.0 < c.y < 0.94 and c.z < 0.33 and (p[1] - p[0]).cross(p[2] - p[0]).z < 0: CABIN.append([p[0] + Vector((0, 0, 0.002)), p[2] + Vector((0, 0, 0.002)), p[1] + Vector((0, 0, 0.002))])
add_tris(well, CABIN); print("PREP cabin floor: %d triangles" % len(CABIN))
# ---- dashboard, steering wheel and rear bench: the delivery has none, v39's cabin fits as it was (same frame, same sheet)
def v39_object(name):
    before = set(bpy.data.objects); bpy.ops.wm.obj_import(filepath=os.path.join(V39, "hatch_93_v39_open.obj"), forward_axis='NEGATIVE_Z', up_axis='Y')
    new = [o for o in bpy.data.objects if o not in before]; b = next(o for o in new if o.name.split(".")[0] == name)
    out = []; uv = b.data.uv_layers.active.data; M = b.matrix_world; b.data.calc_loop_triangles()
    for t in b.data.loop_triangles: out.append(([M @ b.data.vertices[v].co for v in t.vertices], [tuple(uv[l].uv) for l in t.loops]))
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    return out
have = tree(tris_of([well])); cab = []
for p, uv in v39_object("TrunkWell"):
    c = (p[0] + p[1] + p[2]) / 3
    if c.y < -0.98 or c.z < 0.255 or c.z > (1.02 if -0.80 < c.y < -0.60 else 0.95): continue   # behind the bench, the old floor plate, the roof lining
    if all(have.find_nearest(q)[3] < 0.004 for q in p + [c]): continue                            # the delivery has it
    cab.append((p, uv))
for p, uv in cab: add_tris(well, [p], uv)
print("PREP dashboard and bench from v39: %d triangles" % len(cab))
# ---- between wheel and bay
wall = []
for s in (-1, 1):
    X = 0.612 * s; q = [Vector(p) for p in ((X, 0.94, 0.17), (X, 1.63, 0.17), (X, 1.63, 0.66), (X, 0.94, 0.66))]
    q2 = [Vector(p) for p in ((X, 0.96, 0.66), (X, 1.60, 0.66), (0.775 * s, 1.60, 0.66), (0.775 * s, 0.96, 0.66))]   # and over the tyre, under the frame's upper ledge
    for k in (q, q2):
        for t in ((0, 1, 2), (0, 2, 3), (2, 1, 0), (3, 2, 0)): wall.append([k[i] for i in t])
add_tris(bay, wall)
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

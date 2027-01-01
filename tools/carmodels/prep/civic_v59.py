# The Civic's working model of 12-31 (Cars/_work/EG_Overhaul_v59/FilletFit.glb) made ready for glb2parts.py (CM_PREP; it runs right after the import).
# It is ONE file: the skin is cut open along real gaps, and everything behind the gaps lies in the "open" set. Two cars come out of it:
#   CIVIC_SHUT unset  the car that opens: skin, inner sides, jambs, bay, trunk well, crash bars. Engine, running gear, radiator and the
#                     delivery's own floor (a sheet of its own) go: the game stands its own engine and kit there (CarEngineBay).
#   CIVIC_SHUT=1      the car as it drives: the same skin and, behind its gaps, only the faces somebody outside can see (a ray test over
#                     420 directions), the least seen ones left out down to CIVIC_BUDGET triangles without the wheels.
# The floor of both, with its painted exhaust, and the shut car's wheel wells are v39's (converted/hatch_93_v39: same frame, same sheet):
# the delivery leaves the place under the engine open, for the running gear that is not in the game yet.
#   Tailgate          stays shut: the game's parts know one rear lid, the upper glass (Hatch). Its objects sit on Body.
#   WheelWell_Rear_*  renamed: a name that starts with "Wheel" and ends in RL is read as a wheel
# Blender frame: x right, y ahead, z up.
import bpy, bmesh, math, os, random
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sc = bpy.context.scene
SHUT = os.environ.get("CIVIC_SHUT") == "1"
BUDGET = int(os.environ.get("CIVIC_BUDGET", "15900"))
V39 = os.path.join(os.path.dirname(os.environ["CM_PREP"]), "..", "converted", "hatch_93_v39")
if not os.path.isdir(V39): V39 = os.environ["CIVIC_V39"]
INNER = lambda n: n.endswith("_Inner") or n.startswith(("Jamb_", "TrunkWell", "Crash_")) or n == "Bay"

# ---- what the game does not take
gone = [o for o in sc.objects if o.name.startswith(("Eng_", "RG_", "Bay_", "Kit_", "Port_", "RearSeat_", "StrutFoot_", "StrutTop_")) or o.name == "Floor_Cabin"]
assert len(gone) > 200 and sc.objects.get("Floor_Cabin"), "prep: %d objects to leave out, the delivery has changed" % len(gone)
names = {o.name for o in gone}
CABIN = []   # the delivery's cabin floor, its upper side
fl = sc.objects["Floor_Cabin"]; fl.data.calc_loop_triangles()
for t in fl.data.loop_triangles:
    q = [fl.matrix_world @ fl.data.vertices[v].co for v in t.vertices]
    CABIN.append(q if (q[1] - q[0]).cross(q[2] - q[0]).z > 0 else [q[0], q[2], q[1]])
for o in sc.objects:
    p = o.parent
    if o.name not in names and p and p.name in names: raise Exception("prep: %s hangs under %s" % (o.name, p.name))
for o in gone: bpy.data.objects.remove(o, do_unlink=True)
for s in ("RL", "RR"): bpy.data.objects.remove(sc.objects["WheelWell_Rear_" + s], do_unlink=True)   # (v39's wells are deeper and drawn)

# ---- v39's floor: every face of its body that the new skin does not have
mat = next(m for m in bpy.data.materials if m.name == "Civic_Atlas_Opaque")
def tris_of(obs):
    out = []
    for o in obs:
        M = o.matrix_world; o.data.calc_loop_triangles()
        for t in o.data.loop_triangles: out.append((o, t.polygon_index, [M @ o.data.vertices[v].co for v in t.vertices]))
    return out
def tree(ts): return BVHTree.FromPolygons([p for t in ts for p in t[2]], [(3 * i, 3 * i + 1, 3 * i + 2) for i in range(len(ts))])
skin = [o for o in sc.objects if o.type == "MESH" and not INNER(o.name) and not o.name.startswith("Wheel") and o.name != "Headlight_Lenses"]
skin_tree = tree(tris_of(skin))
def body_from(name):
    before = set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=os.path.join(V39, name), forward_axis='NEGATIVE_Z', up_axis='Y')
    new = [o for o in bpy.data.objects if o not in before]
    b = next(o for o in new if o.name.split(".")[0] == "Body")
    for o in new:
        if o is not b: bpy.data.objects.remove(o, do_unlink=True)
    bpy.context.view_layer.objects.active = b
    bpy.ops.object.select_all(action='DESELECT'); b.select_set(True); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    b.data.materials.clear(); b.data.materials.append(mat); return b
def cut_faces(o, cut):
    if not cut: return
    nn = [tuple(l.vector) for l in o.data.corner_normals]
    nn = [nn[li] for p in o.data.polygons if p.index not in cut for li in p.loop_indices]
    bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i in cut], context='FACES'); bm.to_mesh(o.data); bm.free()
    if len(o.data.polygons): o.data.normals_split_custom_set(nn)
def sheet_at(me, p):   # the middle of a face on the sheet, in pixels of 1600 x 800
    uv = me.uv_layers.active.data; n = len(p.loop_indices)
    return sum(uv[l].uv[0] for l in p.loop_indices) / n * 1600, 800 - sum(uv[l].uv[1] for l in p.loop_indices) / n * 800
PIPE = lambda c: abs(c.x - 0.44) < 0.06 and c.z < 0.31 and c.y < -1.70
def floor_from(name):
    b = body_from(name); me = b.data; cut = set()
    for p in me.polygons:
        x, y = sheet_at(me, p); c = p.center
        art = 1016 < x and not (x > 1490 and y < 42) or PIPE(c)   # the painted floor, its dark lips, the pipe's end
        dark = 150 < x < 350 and 725 < y or 800 < x < 1030                      # wells, returns
        h = skin_tree.find_nearest(c)
        if not art and not (dark and c.z < 0.72 and not (h[0] is not None and h[3] < 0.002 and h[1].dot(p.normal) > 0.5)): cut.add(p.index)
    cut_faces(b, cut); b.name = "Floor_Painted"
    return b
floor = floor_from("hatch_93_v39.obj" if SHUT else "hatch_93_v39_open.obj")
print("PREP floor from v39: %d faces" % len(floor.data.polygons))
if SHUT:
    # ---- behind a gap that has no floor of its own: v39's closed skin, 14 mm further in, in the sheet's dark texel. The ray test below
    # keeps the few faces somebody can see through a gap.
    lin = body_from("hatch_93_v39.obj"); lin.name = "Gap_Liner"; me = lin.data; uv = me.uv_layers.active.data
    DARK = (240.0 / 1600, 1 - 771.0 / 800)      # matte in the paint mask
    n_at = {}
    for p in me.polygons:
        for v in p.vertices: n_at.setdefault(tuple(round(x, 4) for x in me.vertices[v].co), []).append(p.normal * p.area)
    for v in me.vertices:
        n = Vector((0, 0, 0))
        for q in n_at.get(tuple(round(x, 4) for x in v.co), []): n += q
        if n.length > 1e-9: v.co = v.co - n.normalized() * 0.014
    me.update(); cut = set()
    for p in me.polygons:
        vs = [me.vertices[v].co for v in p.vertices]; c = p.center
        if PIPE(c): cut.add(p.index); continue
        for q in [c] + [c.lerp(v, 0.9) for v in vs] + [(vs[i] + vs[(i + 1) % len(vs)]) / 2 for i in range(len(vs))]:
            h = skin_tree.find_nearest(q)
            if h[0] is not None and h[3] < 0.05 and (q - h[0]).dot(h[1]) > -0.003: cut.add(p.index); break   # comes out through the new skin
        for l in p.loop_indices: uv[l].uv = DARK
    n0 = len(me.polygons); cut_faces(lin, cut); print("PREP liner behind the gaps: %d of %d faces stand inside the skin" % (n0 - len(cut), n0))
    # ---- the lower edges of the covers have one side only: their backs, 2 mm in, join the liner (the ray test keeps what is seen)
    bm = bmesh.new(); bm.from_mesh(lin.data); l0 = bm.loops.layers.uv.active; nn = [tuple(l.vector) for l in lin.data.corner_normals]; nb = 0; BACKS = len(bm.faces)
    for ob, pi, p in tris_of([sc.objects[n] for n in ("Bumper_F", "Bumper_R", "Fender_L", "Fender_R", "Floor_Painted")]):
        n = (p[1] - p[0]).cross(p[2] - p[0]); c = (p[0] + p[1] + p[2]) / 3
        if n.length < 2e-7 or c.z > 0.34 or ob.name == "Floor_Painted" and abs(c.y) < 1.45: continue
        n.normalize(); f = bm.faces.new([bm.verts.new(q - n * 0.002) for q in (p[0], p[2], p[1])]); nn += [tuple(-n)] * 3; nb += 1
        for l in f.loops: l[l0].uv = DARK
    bm.to_mesh(lin.data); bm.free(); lin.data.normals_split_custom_set(nn); print("PREP backs of the lower edges: %d" % nb)
    bay = sc.objects["Bay"]; M = bay.matrix_world   # the bay's cross plates hang under the painted floor: the shut car has that floor instead
    cut_faces(bay, {p.index for p in bay.data.polygons if (M @ p.center).z < 0.33 and abs((M @ p.center).x) < 0.62})

if SHUT:
    # ---- who is seen from outside
    obs = [o for o in sc.objects if o.type == "MESH" and not o.name.startswith("Wheel") and o.name != "Headlight_Lenses"]
    ts = tris_of(obs); bv = tree(ts); random.seed(3)
    N, D = 420, []
    for i in range(N):
        z = 1 - 2 * (i + .5) / N; r = math.sqrt(1 - z * z); a = i * 2.399963
        D.append((Vector((r * math.cos(a), r * math.sin(a), z)), 1.0 if z > -0.12 else 0.12))   # from under the car: only on its roof
    score = {}
    for o, pi, p in ts:
        n = (p[1] - p[0]).cross(p[2] - p[0]); area = n.length / 2
        if area < 1e-10: continue
        n.normalize(); S = [(1/3, 1/3, 1/3), (.8, .1, .1), (.1, .8, .1), (.1, .1, .8)]
        if INNER(o.name) or o.name == "Gap_Liner":
            for _ in range(2 * min(8, int(area / 0.0012) + 1)):
                a, b = random.random(), random.random()
                if a + b > 1: a, b = 1 - a, 1 - b
                S.append((a, b, 1 - a - b))
        S = [p[0] * s[0] + p[1] * s[1] + p[2] * s[2] + n * 0.0002 for s in S]; hit = 0.0
        for d, w in D:
            f = n.dot(d)
            if f < 0.03: continue
            hit += w * f * sum(bv.ray_cast(q, d, 12)[0] is None for q in S) / len(S)
        k = (o.name, pi); score[k] = score.get(k, 0.0) + hit * area * (50 if o.name == "Floor_Painted" else 20 if o.name == "Gap_Liner" and pi >= BACKS else 1)   # (never cut into the floor and the lips)
    for o in obs:   # the driver sits inside: what his eye sees of the mirrors (the inner side of the rim) no ray from outside finds
        if o.name.startswith("Mirror"): score.update({(o.name, p.index): 1e3 for p in o.data.polygons})
    count = {(o.name, p.index): len(p.vertices) - 2 for o in obs for p in o.data.polygons}
    lens = sum(len(p.vertices) - 2 for p in sc.objects["Headlight_Lenses"].data.polygons)
    seen = sorted((s, k) for k, s in score.items() if s > 0); total = sum(count[k] for s, k in seen) + lens; drop = set()
    print("PREP seen from outside: %d triangles, budget %d" % (total, BUDGET))
    for s, k in seen:
        if total <= BUDGET: break
        drop.add(k); total -= count[k]; last = s
    if drop: print("PREP least seen left out: %d faces, the last one counts %.3g m2 x directions" % (len(drop), last))
    for o in obs:
        cut = {p.index for p in o.data.polygons if score.get((o.name, p.index), 0) <= 0 or (o.name, p.index) in drop}; n0 = len(o.data.polygons)
        cut_faces(o, cut)
        print("PREP  %-22s %5d of %5d" % (o.name, n0 - len(cut), n0))
        if not len(o.data.polygons): bpy.data.objects.remove(o, do_unlink=True)
    bpy.data.objects.remove(sc.objects["Engine_Mount"], do_unlink=True)   # (the shut car's own _parts.json is not used)
else:
    exec(compile(open(os.path.join(os.path.dirname(os.environ["CM_PREP"]), "civic_v59_open.py")).read(), "civic_v59_open.py", "exec"))
bpy.context.view_layer.update()

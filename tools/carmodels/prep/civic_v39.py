# EG_Independent_Textured_v39/Inspection/Civic_B18_closed.glb made ready for glb2parts.py (CM_PREP; it runs right after the import).
# The delivery has the B18 and its bay pieces fitted on the ENGINE's sheet: the game stands its own engine (CarEngineBay, at
# Engine_Mount) and its own bay kit (at the Kit_ empties) there, so those objects go and their places stay as empties.
#   Eng_*, RG_*, Bay_*   left out
#   EG_aprons, WheelWell_Tower_FL / _FR, Floor_FrontPocket   one object, `Bay` (the name the game's tools know; a name that starts
#                        with "Wheel" would be read as a wheel)
#   Tailgate             stays shut: the game's parts know one rear lid, the upper glass (Hatch). Its objects sit on Body.
#   Engine_Mount         layout, clear box and downpipe as glb2parts wants them, measured in the delivery (Blender frame: x right,
#                        y ahead, z up; the mount's own +Y runs to the pulley end = the car's left, its +X ahead)
import bpy, math
from mathutils import Vector
sc = bpy.context.scene
def drop(o):
    for c in list(o.children):   # nothing of the car hangs under these
        raise Exception("prep: %s carries %s" % (o.name, c.name))
    bpy.data.objects.remove(o, do_unlink=True)
bays = {o.name: o for o in sc.objects if o.name.startswith("Bay_")}
want = {"Bay_Radiator", "Bay_Fan", "Bay_Battery", "Bay_Overflow"}
assert want <= set(bays), "prep: bay pieces missing: %s" % (want - set(bays))
for o in [o for o in sc.objects if o.name.startswith(("Eng_", "RG_", "Bay_"))]: drop(o)
# ---- the bay's sheet metal, one object
parts = [sc.objects[n] for n in ("EG_aprons", "WheelWell_Tower_FL", "WheelWell_Tower_FR", "Floor_FrontPocket")]
bpy.ops.object.select_all(action='DESELECT')
for p in parts: p.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
parts[0].name = "Bay"
# ---- the mount
em = sc.objects["Engine_Mount"]
assert (em.matrix_world.translation - Vector((0.11, 1.47, 0.39))).length < 1e-3, "prep: the mount moved: %s" % em.matrix_world.translation
em["layout"] = "transverse"
# front (pulley end: the car's left wall behind the tower), back (the car's right wall), left (the firewall), right (the fan), up (the hood), down
em["clear_box_m"] = [0.545, 0.49, 0.385, 0.30, 0.385, 0.22]
em["downpipe_m"] = [0.0, 1.70, 0.22]   # the merge of the four branches, ahead of the sump
em["downpipe_side"] = "+X"
# ---- the arch: the delivery leaves the lower half of the wheel well's inner wall open (its suspension study goes there), so an open
# hood showed the road on the other side of the car behind the front wheel. A dark panel just inside the tyre, both faces, shuts it, and
# the towers' wheel side takes the same dark texel: the well looks the same with the hood open as shut.
import bmesh
bay = parts[0]; body = sc.objects["Body"]
def dark_uv():
    m = body.data; uv = m.uv_layers.active.data; M = body.matrix_world; best = None
    for p in m.polygons:
        c = M @ p.center
        if abs(abs(c.x) - 0.62) < 0.03 and 1.38 < c.y < 1.62 and 0.22 < c.z < 0.45:
            a = sum(((M @ m.vertices[v].co) - c).length for v in p.vertices)
            if best is None or a < best[0]: best = (a, tuple(uv[p.loop_start].uv))
    assert best, "prep: no liner face to take the dark texel from"
    return best[1]
DARK = dark_uv()
M = bay.matrix_world.copy(); MI = M.inverted()
bm = bmesh.new(); bm.from_mesh(bay.data); uvl = bm.loops.layers.uv.active; n_t = 0
for f in bm.faces:
    c = M @ f.calc_center_median(); n = (M.to_3x3() @ f.normal).normalized(); s = 1 if c.x > 0 else -1
    if 0.36 < abs(c.x) < 0.60 and 0.95 < c.y < 1.75 and 0.40 < c.z < 0.75 and n.x * s > 0.25:   # looks at the wheel
        for l in f.loops: l[uvl].uv = DARK
        n_t += 1
for s in (-1, 1):
    X0, X1 = 0.605 * s, 0.44 * s
    wall = [(X0, 0.93, 0.17), (X0, 1.47, 0.17), (X0, 1.47, 0.50), (X0, 0.93, 0.50)]
    ledge = [(X0, 0.93, 0.50), (X0, 1.47, 0.50), (X1, 1.47, 0.50), (X1, 0.93, 0.50)]
    for q in (wall, ledge):
        for t in ((0, 1, 2), (0, 2, 3), (2, 1, 0), (3, 2, 0)):   # triangles: export_models.mjs reads three corners of a face
            f = bm.faces.new([bm.verts.new(MI @ Vector(q[i])) for i in t]); f.material_index = 0
            for l in f.loops: l[uvl].uv = DARK
bm.normal_update()
# ---- the cowl strip under the glass is a fan of flat facets: under a glossy paint every one mirrored another piece of the sky (hard bands,
# also in the delivery's own pictures). Its corners take the mean of the strip's faces that meet there.
strip = [f.index for f in bm.faces]   # (indices after the new faces)
bm.to_mesh(bay.data); bm.free(); me = bay.data
R = M.to_3x3(); nn = [tuple(l.vector) for l in me.corner_normals]; pick = []
for p in me.polygons:
    c = M @ p.center; n = (R @ p.normal).normalized()
    if abs(c.x) < 0.66 and 0.86 < c.y < 1.02 and 0.68 < c.z < 0.88 and n.y > 0.5 and abs(n.x) < 0.45: pick.append(p)
at = {}
key = lambda v: tuple(round(x, 4) for x in (M @ me.vertices[v].co))
for p in pick:
    for v in p.vertices: at.setdefault(key(v), []).append((p.normal * p.area))
for p in pick:
    for li in p.loop_indices:
        s = Vector((0, 0, 0))
        for q in at[key(me.loops[li].vertex_index)]: s += q
        nn[li] = tuple(s.normalized())
print("PREP cowl strip %d faces, tower faces darkened %d, dark uv %s" % (len(pick), n_t, DARK))
assert 8 <= len(pick) <= 200 and n_t > 0, "prep: the cowl strip or the towers are not where they were"
me.normals_split_custom_set(nn)
# ---- the kit's seats (bottom middle of each piece): radiator, fan, battery and bottle where the delivery has them, moved only as far
# as the game's own larger pieces need; the pieces the delivery has not, where the bay has room. Blender frame.
SEATS = {"Kit_Radiator": (0.0, 1.850, 0.215, 0), "Kit_Fan": (0.177, 1.795, 0.245, 0), "Kit_Overflow": (0.575, 1.775, 0.42, 0),
         "Kit_Battery": (0.335, 1.135, 0.36, 90), "Kit_BrakeMaster": (-0.43, 1.06, 0.62, 0), "Kit_PSReservoir": (-0.345, 1.16, 0.56, 0),
         "Kit_FuseBox": (-0.55, 1.78, 0.52, 0), "Kit_WasherBottle": (-0.575, 1.78, 0.30, 0), "Kit_Intercooler": (0.0, 1.925, 0.20, 0)}
for n, (x, y, z, yaw) in SEATS.items():
    e = bpy.data.objects.new(n, None); sc.collection.objects.link(e)
    e.location = (x, y, z); e.rotation_euler = (0, 0, math.radians(yaw)); e.parent = parts[0]
    e.matrix_parent_inverse = parts[0].matrix_world.inverted()
# (A finished kit that stands from the engine, engines147-1228, takes no notice of these seats: CarEngineBay's onEngine / ownSeats.)
bpy.context.view_layer.update()

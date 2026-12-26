"""The printer and the phone's charging base on the desk of the home computer (LAB "deskset", Scripts/Devices/PcRoom.cs).
Own modeling, in the color and finish of the RetroPC delivery beside them. Headless Blender 4.1, processor only:
    blender --background --python tools/desk-props.py -- OUT_DIR [SIZE] [preview]
writes OUT_DIR/props.bytes (the meshes, read by PcRoom.Pieces), props.png (color), props_grain.png (normal map, +Y) and
props_surface.png (red 0, green occlusion, alpha smoothness: the packing of RetroPC/Surface.png).
Authored x right, y away from the chair, z up, meters; written x, z, y for the game."""
import bpy, bmesh, sys, os, math, struct
import numpy as np
from mathutils import Vector, Matrix
argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]; SIZE = int(argv[1]) if len(argv) > 1 else 2048; PREVIEW = "preview" in argv
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 24
sc.render.threads_mode = "FIXED"; sc.render.threads = 8

# =================== materials: a color, how worn, how smooth ===================
IMG = {}
def target(name, noncolor):
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=False, float_buffer=False); im.colorspace_settings.name = "Non-Color" if noncolor else "sRGB"
    IMG[name] = im; return im
for n, c in (("color", False), ("normal", True), ("rough", True), ("ao", True)): target(n, c)
MATS = {}
def srgb(c): return tuple((v / 255 / 12.92) if v / 255 <= .04045 else ((v / 255 + .055) / 1.055) ** 2.4 for v in c) + (1,)
def mat(name, rgb, rough, worn=1.0, grain=1.0):
    """Plastic as the PC's: a cloudy tone, dirt where two faces meet, lighter where hands and years rub an edge."""
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; L = nt.links; N.clear()
    out = N.new("ShaderNodeOutputMaterial"); bs = N.new("ShaderNodeBsdfPrincipled"); em = N.new("ShaderNodeEmission")
    geo = N.new("ShaderNodeNewGeometry"); 
    big = N.new("ShaderNodeTexNoise"); big.inputs["Scale"].default_value = 9; big.inputs["Detail"].default_value = 5
    fine = N.new("ShaderNodeTexNoise"); fine.inputs["Scale"].default_value = 900; fine.inputs["Detail"].default_value = 2
    for t in (big, fine): L.new(geo.outputs["Position"], t.inputs["Vector"])
    ao = N.new("ShaderNodeAmbientOcclusion"); ao.inputs["Distance"].default_value = 0.018; ao.samples = 12
    bev = N.new("ShaderNodeBevel"); bev.inputs["Radius"].default_value = 0.0022; bev.samples = 8
    dot = N.new("ShaderNodeVectorMath"); dot.operation = "DOT_PRODUCT"; L.new(bev.outputs[0], dot.inputs[0]); L.new(geo.outputs["Normal"], dot.inputs[1])
    edge = N.new("ShaderNodeMapRange"); edge.inputs[1].default_value = .999; edge.inputs[2].default_value = .90; edge.inputs[3].default_value = 0; edge.inputs[4].default_value = 1; L.new(dot.outputs["Value"], edge.inputs[0])
    base = srgb(rgb)
    def mix(fac, a, b):
        x = N.new("ShaderNodeMix"); x.data_type = "RGBA"; x.blend_type = "MIX"
        if isinstance(fac, float): x.inputs[0].default_value = fac
        else: L.new(fac, x.inputs[0])
        for i, v in ((6, a), (7, b)):
            if isinstance(v, tuple): x.inputs[i].default_value = v
            else: L.new(v, x.inputs[i])
        return x.outputs[2]
    def rng(src, a, b, c, d):
        r = N.new("ShaderNodeMapRange"); L.new(src, r.inputs[0])
        for i, v in enumerate((a, b, c, d)): r.inputs[i + 1].default_value = v
        return r.outputs[0]
    c = mix(rng(big.outputs[0], .38, .66, 0, .75 * worn), base, tuple(v * k for v, k in zip(base[:3], (.90, .87, .78))) + (1,))   # (it has yellowed in clouds)
    c = mix(rng(fine.outputs[0], .30, .75, 0, .16), c, tuple(v * .80 for v in base[:3]) + (1,))
    c = mix(rng(ao.outputs["AO"], .98, .45, 0, .62 * worn), c, tuple(v * k for v, k in zip(base[:3], (.42, .37, .30))) + (1,))
    rub = N.new("ShaderNodeMath"); rub.operation = "MULTIPLY"; L.new(edge.outputs[0], rub.inputs[0]); L.new(rng(big.outputs[0], .35, .6, .10, .55 * worn), rub.inputs[1])
    c = mix(rub.outputs[0], c, tuple(min(1, v * 1.16 + .012) for v in base[:3]) + (1,))
    r = N.new("ShaderNodeMath"); r.operation = "ADD"; r.inputs[1].default_value = rough - .06; L.new(rng(big.outputs[0], .3, .7, 0, .12), r.inputs[0])
    bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = .10 * grain; bump.inputs["Distance"].default_value = .0004
    L.new(fine.outputs[0], bump.inputs["Height"]); L.new(bev.outputs[0], bump.inputs["Normal"])
    L.new(c, bs.inputs["Base Color"]); L.new(r.outputs[0], bs.inputs["Roughness"]); L.new(bump.outputs[0], bs.inputs["Normal"])
    L.new(bs.outputs[0], out.inputs[0])
    tex = N.new("ShaderNodeTexImage"); N.active = tex
    MATS[name] = dict(m=m, c=c, r=r.outputs[0], bs=bs, em=em, out=out, tex=tex); return m
def bake_only(which):
    for k in MATS.values():
        L = k["m"].node_tree.links
        for l in list(k["out"].inputs[0].links): L.remove(l)
        if which == "plain":   # (occlusion of the shape alone: no picture has to be worked out for it)
            for l in list(k["em"].inputs[0].links): L.remove(l)
            L.new(k["em"].outputs[0], k["out"].inputs[0]); continue
        if which == "bsdf": L.new(k["bs"].outputs[0], k["out"].inputs[0]); continue
        L.new(k[which], k["em"].inputs[0]); L.new(k["em"].outputs[0], k["out"].inputs[0])
beige = mat("beige", (205, 200, 184), .56); lid = mat("lid", (197, 192, 176), .56); gray = mat("gray", (128, 126, 120), .55, .7); dark = mat("dark", (30, 30, 31), .7, .4)
coal = mat("coal", (52, 54, 58), .50, .55); paper = mat("paper", (236, 233, 224), .85, .15, .3); green = mat("green", (70, 214, 110), .3, 0, 0); smoke = mat("smoke", (74, 72, 68), .32, .4, .3)
ink = [mat("ink" + str(i), c, .5, .2) for i, c in enumerate(((30, 122, 160), (176, 44, 100), (212, 176, 44)))]
legend = mat("legend", (92, 90, 84), .6, 0, .3)

# =================== shapes ===================
PARTS = {}
def finish(ob, part, m=None, bevel=0.0, seg=2, scale=1.0):
    if m is not None: ob.data.materials.clear(); ob.data.materials.append(m)
    bpy.context.view_layer.objects.active = ob
    if bevel > 0:
        b = ob.modifiers.new("b", "BEVEL"); b.width = bevel; b.segments = seg; b.limit_method = "ANGLE"; b.angle_limit = math.radians(32); b.use_clamp_overlap = True
    for md in list(ob.modifiers):
        with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]): bpy.ops.object.modifier_apply(modifier=md.name)
    ob["part"] = part; ob["texels"] = scale
    PARTS.setdefault(part, []).append(ob); return ob
def link(name, me): ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob); return ob
def box(name, x0, x1, y0, y1, z0, z1):
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts: v.co = Vector((x0 + (v.co.x + .5) * (x1 - x0), y0 + (v.co.y + .5) * (y1 - y0), z0 + (v.co.z + .5) * (z1 - z0)))
    bm.to_mesh(me); bm.free(); return link(name, me)
def extrude(name, pts, x0, x1):
    """A side view (y, z) drawn out from x0 to x1."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    a = [bm.verts.new((x0, y, z)) for y, z in pts]; b = [bm.verts.new((x1, y, z)) for y, z in pts]
    bm.faces.new(a); bm.faces.new(list(reversed(b)))
    for i in range(len(pts)): j = (i + 1) % len(pts); bm.faces.new((a[j], a[i], b[i], b[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free(); return link(name, me)
def cut(ob, *tools):
    for t in tools:
        md = ob.modifiers.new("c", "BOOLEAN"); md.operation = "DIFFERENCE"; md.object = t; md.solver = "EXACT"
        with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]): bpy.ops.object.modifier_apply(modifier=md.name)
        bpy.data.objects.remove(t)
    return ob
def lathe(name, prof, n=20):
    me = bpy.data.meshes.new(name); bm = bmesh.new(); rings = []
    for r, z in prof: rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z)) for i in range(n)] if r > 1e-6 else [bm.verts.new((0, 0, z))])
    for p, q in zip(rings, rings[1:]):
        for i in range(n):
            f = [p[i % len(p)], p[(i + 1) % len(p)], q[(i + 1) % len(q)], q[i % len(q)]]; f = list(dict.fromkeys(f))
            if len(f) > 2: bm.faces.new(f)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free(); return link(name, me)
def tube(name, pts, r, n=8):
    me = bpy.data.meshes.new(name); bm = bmesh.new(); P = [Vector(p) for p in pts]; prev = None
    for i, p in enumerate(P):
        d = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized(); s = d.cross(Vector((0, 0, 1)) if abs(d.z) < .9 else Vector((1, 0, 0))).normalized(); u = s.cross(d)
        ring = [bm.verts.new(p + r * (s * math.cos(2 * math.pi * k / n) + u * math.sin(2 * math.pi * k / n))) for k in range(n)]
        if prev: [bm.faces.new((prev[k], prev[(k + 1) % n], ring[(k + 1) % n], ring[k])) for k in range(n)]
        prev = ring
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free(); return link(name, me)
def words(name, text, size, x, y, z, turn=(0, 0, 0)):
    c = bpy.data.curves.new(name, "FONT"); c.body = text; c.size = size; c.align_x = "CENTER"; c.align_y = "CENTER"; c.extrude = .00015
    f = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", "arialbd.ttf")
    if os.path.exists(f): c.font = bpy.data.fonts.load(f)
    o = link(name, c); o.matrix_world = Matrix.Translation((x, y, z)) @ Matrix.Rotation(turn[0], 4, "X"); bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o); me.transform(o.matrix_world); bpy.data.objects.remove(o); return link(name, me)

# ---- the printer: an ink printer, paper standing in the back, the finished page coming out in front. 0.40 wide, its body 0.30 deep.
# Origin: the middle of the front edge, on the table. ----
P = "Printer"; W = .200
body = extrude("body", [(0, .006), (0, .094), (.300, .094), (.300, .006)], -W, W)
cut(body, box("slot", -.142, .142, -.01, .115, .030, .076), box("well", -.150, .150, .245, .33, .060, .11))
finish(body, P, beige, .0055, 3)
finish(box("inside", -.141, .141, .105, .113, .031, .075), P, dark)
finish(box("roller", -.120, .120, .080, .092, .050, .062), P, gray, .004, 2)
cover = extrude("cover", [(.0035, .0965), (.012, .121), (.060, .1445), (.190, .1500), (.236, .1500), (.236, .0965)], -W + .001, W - .001)
finish(cover, P, lid, .0060, 3)
rear = extrude("rear", [(.2385, .0965), (.2385, .1490), (.262, .1490), (.297, .1340), (.297, .0965)], -W + .001, W - .001)
cut(rear, box("feed", -.118, .118, .2470, .2640, .10, .2)); finish(rear, P, beige, .0040, 2)
a = math.radians(24)   # the paper support leans back
def lean(o, y=.2555, z=.100): o.data.transform(Matrix.Translation((0, y, z)) @ Matrix.Rotation(-a, 4, "X")); return o
finish(lean(extrude("support", [(.0045, 0), (.0045, .126), (.0085, .126), (.0085, 0)], -.106, .106)), P, smoke, .0014, 2)
finish(lean(box("supportrib", -.012, .012, .0085, .0125, .03, .119)), P, smoke, .0014, 1)
finish(lean(box("guide", .1085, .1165, -.0040, .0070, .035, .092)), P, gray, .0018, 2)
finish(lean(box("guide2", -.1165, -.1085, -.0040, .0070, .035, .092)), P, gray, .0018, 2)
finish(lean(box("feedpaper", -.1079, .1079, .0002, .0040, .0, .152)), P, paper)
# the tray for the finished page: a flat drawer pulled out, its rim higher at the sides
tray = extrude("tray", [(-.150, .0290), (-.154, .0330), (-.154, .0375), (.075, .0375), (.075, .0290)], -.128, .128)
cut(tray, box("traywell", -.118, .118, -.144, .08, .0330, .05)); finish(tray, P, gray, .0018, 2)
finish(box("traygrip", -.030, .030, -.150, -.143, .0328, .0360), P, dark, .001, 1)
# three keys and two lamps on the slope at the right, a little plate with the three inks at the left
sl = math.atan2(.1445 - .121, .060 - .012)
def onslope(o, x, t, up=0.0): o.data.transform(Matrix.Translation((x, .012 + t * .048, .121 + t * .0235)) @ Matrix.Rotation(sl, 4, "X") @ Matrix.Translation((0, 0, up))); return o
finish(onslope(box("panel", -.050, .050, -.017, .017, -.004, .0011), .135, .52), P, gray, .0012, 2)
for i, (dx, m) in enumerate(((-.034, beige), (-.012, beige), (.034, coal))):
    k = lathe("key", [(0, .0042), (.0052, .0042), (.0068, .0030), (.0072, 0)], 18); k.data.transform(Matrix.Diagonal((1.25, .8, 1, 1))); finish(onslope(k, .135 + dx, .52), P, m)
finish(onslope(words("legend0", "PAPER", .0052, 0, -.0112, .0011), .135 - .034, .52), P, legend)
finish(onslope(words("legend1", "INK", .0052, 0, -.0112, .0011), .135 - .012, .52), P, legend)
finish(onslope(words("legend2", "POWER", .0052, 0, -.0112, .0011), .135 + .034, .52), P, legend)
finish(onslope(lathe("lamp", [(0, .0022), (.0016, .0018), (.0022, .0008)], 12), .135 + .012, .52, .0008), "PrinterLamp", green)
for i, m in enumerate(ink): finish(onslope(box("ink", -.0055, .0055, -.0055, .0055, -.001, .0006), -.172 + .0135 * i, .52), P, m, .0004, 1)
finish(onslope(words("name", "COLOR INK PRINTER", .0072, 0, 0, .0003), -.085, .52), P, legend)
for i in range(9):   # the air slits in the side toward the chair's left, as on the PC's case
    finish(box("slit", -W - .0004, -W + .003, .175 + .0085 * i, .1785 + .0085 * i, .034, .078), P, dark)
finish(tube("lead", [(.15, .300, .030), (.15, .325, .026), (.158, .352, .008), (.19, .40, .0032), (.21, .52, .0032)], .0030, 8), P, coal)
S_ = "Stand"; sh = .054
stand = extrude("stand", [(.004, 0), (.004, sh), (.296, sh), (.296, 0)], -.196, .196)
cut(stand, box("hollow", -.184, .184, -.01, .284, -.01, sh - .009)); finish(stand, S_, smoke, .0030, 3)
finish(box("ream", -.150, .066, .022, .280, .0004, .030), S_, paper, .0004, 1)
finish(box("ream2", .080, .176, .040, .270, .0004, .021), S_, beige, .0012, 2)
# the page that lies in the tray (shown while there is a printed page): 8.5 by 11, a hair of curl
me = bpy.data.meshes.new("page"); bm = bmesh.new(); g = [[bm.verts.new((-.1079 + .2159 * i / 8, -.176 + .2794 * j / 10, .0345 + .010 * max(0, 1 - j / 4.0) ** 2 + .0010 * math.sin(i * .9))) for i in range(9)] for j in range(11)]
for j in range(10):
    for i in range(8): bm.faces.new((g[j][i], g[j][i + 1], g[j + 1][i + 1], g[j + 1][i]))
bm.to_mesh(me); bm.free(); finish(link("page", me), "Page", paper)

# ---- the charging base: 66 wide, 88 deep; the well 53 x 39 x 18 leans back 12 degrees. Origin: the middle of its foot. ----
B = "BaseBody"; t = math.radians(12)
prof = [(-.044, .002), (-.044, .012), (-.034, .0235), (.022, .0290), (.027, .0600), (.0315, .0625), (.040, .0600), (.044, .010), (.044, .002)]
base = extrude("base", prof, -.033, .033)
seat = Vector((0, -.004, .0085))
well = box("well", -.0265, .0265, -.0195, .0195, 0, .12); well.data.transform(Matrix.Translation(seat) @ Matrix.Rotation(-t, 4, "X"))
cut(base, well); finish(base, B, coal, .0032, 3, 2.4)
for sx in (-1, 1): finish(box("pin", sx * .006 - .0018, sx * .006 + .0018, seat.y - .003, seat.y + .003, seat.z - .001, seat.z + .0006), B, gray, 0, 1, 2.4)
fs = math.atan2(.0235 - .012, .010)
lampbed = lathe("bed", [(0, .0008), (.0034, .0008), (.0042, 0)], 16); lampbed.data.transform(Matrix.Translation((.020, -.039, .01775)) @ Matrix.Rotation(fs, 4, "X")); finish(lampbed, B, dark, 0, 1, 2.4)
lp = lathe("chargelight", [(0, .0024), (.0017, .0019), (.0024, .0006)], 14); lp.data.transform(Matrix.Translation((.020, -.039, .01775)) @ Matrix.Rotation(fs, 4, "X")); finish(lp, "ChargeLight", green, 0, 1, 2.4)
finish(tube("cable", [(.010, .042, .010), (.010, .056, .0095), (.014, .074, .0055), (.026, .095, .0030), (.045, .122, .0028), (.060, .150, .0026), (.064, .166, -.0060), (.064, .172, -.030), (.064, .175, -.060), (.064, .176, -.094)], .0024, 8), "Cable", coal, 0, 1, 1.4)

# =================== one atlas ===================
allobs = [o for l in PARTS.values() for o in l]
for o in allobs:
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4]); bm.normal_update()
    low = min((o.data.vertices[i].co.z for i in range(len(o.data.vertices))), default=0)
    if o["part"] in ("Printer", "BaseBody", "Stand"):   # (nobody sees it from below)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -.95 and f.calc_center_median().z < .0075], context="FACES")
    bm.to_mesh(o.data); bm.free()
bpy.ops.object.select_all(action="DESELECT")
for o in allobs:
    o.select_set(True); bpy.context.view_layer.objects.active = o
    for p in o.data.polygons: p.use_smooth = True
    if not o.data.uv_layers: o.data.uv_layers.new(name="UVMap")
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(36))
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=0.0, scale_to_bounds=False); bpy.ops.uv.select_all(action="SELECT"); bpy.ops.uv.average_islands_scale()
bpy.ops.object.mode_set(mode="OBJECT")
for o in allobs:
    k = o["texels"]
    for d in o.data.uv_layers.active.data: d.uv = d.uv * k
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.uv.select_all(action="SELECT")
bpy.ops.uv.pack_islands(rotate=True, scale=True, margin_method="FRACTION", margin=3.5 / SIZE, shape_method="AABB"); bpy.ops.object.mode_set(mode="OBJECT")

def bake(img, kind, which, samples):
    for k in MATS.values(): k["tex"].image = IMG[img]; k["m"].node_tree.nodes.active = k["tex"]
    bake_only(which); sc.cycles.samples = samples
    sc.render.bake.margin = 6; sc.render.bake.use_clear = False
    if kind == "NORMAL": sc.render.bake.normal_space = "TANGENT"
    bpy.ops.object.bake(type=kind); print("baked", img, flush=True)
# (the desk under them, so that what stands on it darkens toward its foot)
desk = box("desk", -.6, .6, -.4, .6, -.02, 0); desk.data.materials.append(MATS["dark"]["m"]); desk.select_set(False)
# (baked as one object: one picture pass, not one for every piece; which piece a face belongs to is written on the face)
NAMES = list(PARTS); BASE = {NAMES.index(n) for n in ("BaseBody", "ChargeLight", "Cable")}; AWAY = .9
for o in allobs:
    k = NAMES.index(o["part"]); at = o.data.attributes.new("piece", "INT", "FACE"); at.data.foreach_set("value", [k] * len(o.data.polygons))
    if k in BASE: o.data.transform(Matrix.Translation((AWAY, 0, 0)))
bpy.context.view_layer.objects.active = allobs[0]; bpy.ops.object.join(); ONE = bpy.context.view_layer.objects.active
desk2 = box("desk2", .8, 1.0, -.2, .2, -.02, 0); desk2.data.materials.append(MATS["dark"]["m"]); desk2.select_set(False)
bpy.context.view_layer.update()
bake("color", "EMIT", "c", 9); bake("rough", "EMIT", "r", 3); bake("normal", "NORMAL", "bsdf", 9); bake("ao", "AO", "plain", 24)
def arr(n): im = IMG[n]; a = np.empty(SIZE * SIZE * 4, np.float32); im.pixels.foreach_get(a); return a.reshape(SIZE, SIZE, 4)
def save(name, a):
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=a.shape[2] == 4 and name.endswith("surface")); im.colorspace_settings.name = "Non-Color"; im.alpha_mode = "CHANNEL_PACKED"
    q = np.ones((SIZE, SIZE, 4), np.float32); q[..., :a.shape[2]] = a; im.pixels.foreach_set(q.ravel()); im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = "PNG"; im.save()
os.makedirs(OUT, exist_ok=True)
save("props", arr("color")[..., :3]); save("props_grain", arr("normal")[..., :3])
r, o_ = arr("rough")[..., 0], arr("ao")[..., 0]; save("props_surface", np.dstack([np.zeros_like(r), .25 + .75 * o_, np.zeros_like(r), 1 - r]))

# =================== the meshes: name, vertices (x, z, y), normals, uv, triangles turned round for the left-handed game ===================
me = ONE.data; me.calc_loop_triangles(); uv = me.uv_layers.active.data; cn = me.corner_normals; piece = [d.value for d in me.attributes["piece"].data]
with open(os.path.join(OUT, "props.bytes"), "wb") as f:
    f.write(struct.pack("<i", len(NAMES)))
    for k, part in enumerate(NAMES):
        V, N_, U, T, seen = [], [], [], [], {}; dx = AWAY if k in BASE else 0
        for lt in me.loop_triangles:
            if piece[lt.polygon_index] != k: continue
            tri = []
            for li in lt.loops:
                v = me.vertices[me.loops[li].vertex_index].co; n = cn[li].vector; w = uv[li].uv
                key = (round(v.x, 6), round(v.y, 6), round(v.z, 6), round(n.x, 3), round(n.y, 3), round(n.z, 3), round(w.x, 5), round(w.y, 5))
                if key not in seen: seen[key] = len(V); V.append((v.x - dx, v.z, v.y)); N_.append((n.x, n.z, n.y)); U.append((w.x, w.y))
                tri.append(seen[key])
            T += [tri[0], tri[2], tri[1]]
        b = part.encode(); f.write(struct.pack("<i", len(b)) + b + struct.pack("<ii", len(V), len(T)))
        f.write(np.array(V, "<f4").tobytes() + np.array(N_, "<f4").tobytes() + np.array(U, "<f4").tobytes() + np.array(T, "<i4").tobytes())
        lo, hi = np.array(V).min(0), np.array(V).max(0); print("%-12s %5d vertices %5d triangles  %s .. %s" % (part, len(V), len(T) // 3, lo.round(4), hi.round(4)), flush=True)

if PREVIEW:
    bake_only("bsdf")
    for i_ in {v for p in me.polygons if piece[p.index] in BASE for v in p.vertices}: me.vertices[i_].co += Vector((.36 - AWAY, .10, .098))
    bpy.data.objects.remove(desk2); bx = box("books", .25, .47, .0, .27, 0, .098); bx.data.materials.append(MATS["ink2"]["m"])
    for i_ in {v for p in me.polygons if NAMES[piece[p.index]] in ("Printer", "PrinterLamp", "Page") for v in p.vertices}: me.vertices[i_].co.z += sh
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.30, .33, .38, 1); w.node_tree.nodes["Background"].inputs[1].default_value = .7
    s = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(s); s.data.energy = 2.6; s.data.angle = .1; s.rotation_euler = (math.radians(38), math.radians(-18), 0)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam; sc.cycles.samples = 20; sc.cycles.use_denoising = False; sc.view_settings.view_transform = "Standard"
    for n, at, to, fov, rx, ry in (("b", (.10, -.30, .36), (.36, .09, .13), 22, 1000, 900), ("c", (.17, -.15, .27), (.13, .03, .13), 28, 1000, 700)):
        cam.location = at; cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler(); cam.data.angle = math.radians(fov); sc.render.resolution_x = rx; sc.render.resolution_y = ry
        sc.render.filepath = os.path.join(OUT, "look_" + n + ".png"); bpy.ops.render.render(write_still=True)
print("DONE", flush=True)

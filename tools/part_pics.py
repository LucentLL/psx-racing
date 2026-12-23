# The parts shop's first pictures: every part line modelled here from plain shapes and rendered in one dark
# studio (grey metal, one amber accent), 1024 x 640, into Assets/PSXRacing/Resources/PartPics/<key>[_<stage>].jpg.
# No downloaded model, no logo, no lettering. A better picture replaces a file under the same name.
#
#   blender.exe --background --python tools/part_pics.py -- <out dir> [name,name,... | all] [samples] [threads] [percent]   (threads 0 = the graphics card)
import bpy, bmesh, math, sys, os, random
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "PSXRacing", "Resources", "PartPics")
WANT = argv[1].split(",") if len(argv) > 1 and argv[1] != "all" else None
SAMPLES = int(argv[2]) if len(argv) > 2 else 96
THREADS = int(argv[3]) if len(argv) > 3 else 8
PCT = int(argv[4]) if len(argv) > 4 else 100
if os.name == "nt":
    import ctypes; ctypes.windll.kernel32.SetPriorityClass(ctypes.c_void_p(-1), 0x4000)   # below normal: other work goes first
PI = math.pi
V = Vector
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
M = {}
parts = []


def mat(name, col, metal, rough, bump=0.0, scale=60.0, coat=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    n, l = m.node_tree.nodes, m.node_tree.links
    b = n["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    b.inputs["Coat Weight"].default_value = coat
    if bump > 0:
        t = n.new("ShaderNodeTexNoise"); t.inputs["Scale"].default_value = scale; t.inputs["Detail"].default_value = 6
        c = n.new("ShaderNodeTexCoord"); l.new(c.outputs["Object"], t.inputs["Vector"])
        p = n.new("ShaderNodeBump"); p.inputs["Strength"].default_value = bump; p.inputs["Distance"].default_value = 0.01
        l.new(t.outputs["Fac"], p.inputs["Height"]); l.new(p.outputs["Normal"], b.inputs["Normal"])
        r = n.new("ShaderNodeMapRange"); r.inputs["To Min"].default_value = max(0.05, rough - 0.12); r.inputs["To Max"].default_value = min(1, rough + 0.12)
        l.new(t.outputs["Fac"], r.inputs["Value"]); l.new(r.outputs["Result"], b.inputs["Roughness"])
    M[name] = m
    return m


def carbon():
    m = mat("carbon", (0.02, 0.02, 0.022), 0.0, 0.3, coat=1.0)
    n, l = m.node_tree.nodes, m.node_tree.links
    N = 8
    im = bpy.data.images.new("weave", N * 8, N * 8)
    px = []
    for y in range(N * 8):
        for x in range(N * 8):
            cx, cy = x // 8, y // 8
            warp = (cx + cy) % 4 < 2
            f = (x % 8) / 7.0 if warp else (y % 8) / 7.0
            v = (0.16 if warp else 0.045) * (0.55 + 0.45 * math.sin(f * PI))
            px += [v, v, v * 1.05, 1]
    im.pixels = px
    im.pack()
    t = n.new("ShaderNodeTexImage"); t.image = im; t.projection = "BOX"; t.projection_blend = 0.1
    c = n.new("ShaderNodeTexCoord"); mp = n.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (5, 5, 5)
    l.new(c.outputs["Object"], mp.inputs["Vector"]); l.new(mp.outputs["Vector"], t.inputs["Vector"])
    l.new(t.outputs["Color"], n["Principled BSDF"].inputs["Base Color"])


def materials():
    mat("steel", (0.62, 0.62, 0.64), 1, 0.26, 0.02, 300)
    mat("chrome", (0.8, 0.8, 0.82), 1, 0.09)
    mat("alu", (0.58, 0.59, 0.61), 1, 0.42, 0.14, 260)
    mat("iron", (0.17, 0.17, 0.18), 1, 0.44, 0.22, 200)
    mat("dark", (0.035, 0.035, 0.038), 0.6, 0.40, 0.08, 260)
    mat("plastic", (0.02, 0.02, 0.022), 0, 0.42, 0.15, 160)
    mat("rubber", (0.02, 0.02, 0.021), 0, 0.68, 0.25, 220)
    mat("amber", (0.90, 0.30, 0.012), 0.0, 0.28, coat=0.7)
    mat("brass", (0.72, 0.48, 0.16), 1, 0.28)
    mat("bluesteel", (0.34, 0.30, 0.36), 1, 0.3, 0.1, 30)
    mat("cloth", (0.045, 0.045, 0.05), 0, 0.95, 0.6, 500)
    mat("suede", (0.03, 0.03, 0.033), 0, 1.0, 0.4, 700)
    mat("filter", (0.42, 0.10, 0.05), 0, 0.9, 0.5, 300)
    mat("white", (0.6, 0.6, 0.58), 0, 0.5)
    mat("carpet", (0.10, 0.10, 0.11), 0, 1.0, 1.0, 900)
    g = mat("glass", (0.75, 0.85, 0.85), 0, 0.03)
    g.node_tree.nodes["Principled BSDF"].inputs["Transmission Weight"].default_value = 0.92
    # turned steel: the lathe's rings round the part's own axis
    d = mat("disc", (0.56, 0.56, 0.58), 1, 0.27)
    n, l = d.node_tree.nodes, d.node_tree.links
    c = n.new("ShaderNodeTexCoord"); w = n.new("ShaderNodeTexWave"); w.wave_type = "RINGS"; w.rings_direction = "Z"
    w.inputs["Scale"].default_value = 26; w.inputs["Distortion"].default_value = 1.2; w.inputs["Detail"].default_value = 3
    p = n.new("ShaderNodeBump"); p.inputs["Strength"].default_value = 0.10; p.inputs["Distance"].default_value = 0.004
    l.new(c.outputs["Object"], w.inputs["Vector"]); l.new(w.outputs["Fac"], p.inputs["Height"]); l.new(p.outputs["Normal"], n["Principled BSDF"].inputs["Normal"])
    carbon()


# ---------- shapes ----------
def keep(ob, m, smooth=True, bevel=0.0, seg=3):
    ob.data.materials.clear(); ob.data.materials.append(M[m])
    if bevel > 0:
        b = ob.modifiers.new("b", "BEVEL"); b.width = bevel; b.segments = seg; b.limit_method = "ANGLE"; b.angle_limit = math.radians(35)
        b.harden_normals = True
    if smooth and ob.type == "MESH":
        for p in ob.data.polygons: p.use_smooth = True
        ob.data.set_sharp_from_angle(angle=math.radians(38))
    parts.append(ob)
    return ob


def to_axis(d):
    return V(d).normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()


def mesh(name, bm, m, at=(0, 0, 0), axis=None, rot=None, bevel=0.0, seg=3):
    me = bpy.data.meshes.new(name); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    mw = Matrix.Translation(V(at))
    if axis is not None: mw = mw @ to_axis(axis)
    if rot is not None: mw = mw @ rot
    ob.matrix_world = mw
    return keep(ob, m, True, bevel, seg)


def cyl(r, d, at=(0, 0, 0), axis=Z, m="steel", n=64, bevel=0.0, r2=None):
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=n, radius1=r, radius2=r if r2 is None else r2, depth=d)
    return mesh("cyl", bm, m, at, axis, None, bevel)


def box(sx, sy, sz, at=(0, 0, 0), rot=None, m="alu", bevel=0.01, axis=None):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    return mesh("box", bm, m, at, axis, rot, bevel)


def ball(r, at, m="steel", sc=(1, 1, 1)):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=20, radius=r); bmesh.ops.scale(bm, vec=sc, verts=bm.verts)
    return mesh("ball", bm, m, at)


def lathe(prof, at=(0, 0, 0), axis=Z, m="alu", n=96, close=False, bevel=0.0):
    """prof = [(radius, height)...] turned round the axis; close joins the last to the first (a ring)."""
    bm = bmesh.new(); rings = []
    for r, z in prof:
        if r < 1e-6: rings.append([bm.verts.new((0, 0, z))])
        else: rings.append([bm.verts.new((r * math.cos(2 * PI * i / n), r * math.sin(2 * PI * i / n), z)) for i in range(n)])
    pairs = list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if close else [])
    for a, b in pairs:
        for i in range(n):
            j = (i + 1) % n
            q = [a[i % len(a)], a[j % len(a)], b[j % len(b)], b[i % len(b)]]
            u = []
            for v in q:
                if v not in u: u.append(v)
            if len(u) > 2: bm.faces.new(u)
    return mesh("lathe", bm, m, at, axis, None, bevel)


def prism(pts, d, at=(0, 0, 0), axis=Z, m="alu", bevel=0.01, rot=None, holes=None):
    """A flat outline (x, y), d thick along the axis."""
    bm = bmesh.new()
    a = [bm.verts.new((x, y, -d / 2)) for x, y in pts]; b = [bm.verts.new((x, y, d / 2)) for x, y in pts]
    bm.faces.new(a[::-1]); bm.faces.new(b)
    for i in range(len(pts)):
        j = (i + 1) % len(pts); bm.faces.new((a[i], a[j], b[j], b[i]))
    return mesh("prism", bm, m, at, axis, rot, bevel)


def tube(pts, r, m="steel", smooth=True, cyclic=False, res=12):
    cu = bpy.data.curves.new("tube", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = r; cu.bevel_resolution = 8; cu.resolution_u = res; cu.use_fill_caps = True
    if smooth:
        sp = cu.splines.new("NURBS"); sp.points.add(len(pts) - 1); sp.order_u = 4; sp.use_endpoint_u = not cyclic
        for p, q in zip(sp.points, pts): p.co = (*q, 1)
    else:
        sp = cu.splines.new("POLY"); sp.points.add(len(pts) - 1)
        for p, q in zip(sp.points, pts): p.co = (*q, 1)
    sp.use_cyclic_u = cyclic
    ob = bpy.data.objects.new("tube", cu); bpy.context.scene.collection.objects.link(ob)
    cu.materials.append(M[m]); parts.append(ob)
    for s in cu.splines: s.use_smooth = True
    return ob


def spring(r, wire, h, turns, at=(0, 0, 0), m="amber", axis=Z, r2=None):
    pts = []; n = int(turns * 28)
    mw = Matrix.Translation(V(at)) @ to_axis(axis)
    for i in range(n + 1):
        t = i / n; a = 2 * PI * turns * t
        # The end coils lie flat, as a ground spring's do.
        z = h * min(1, max(0, (t * turns - 0.6) / (turns - 1.2)))
        z += wire * 0.9 * min(t * turns, 0.6) / 0.6 - wire * 0.9 * min((1 - t) * turns, 0.6) / 0.6
        rr = r + ((r2 or r) - r) * t
        pts.append(mw @ V((rr * math.cos(a), rr * math.sin(a), z)))
    return tube(pts, wire, m, smooth=False)


def gear(r, w, n, tooth, at=(0, 0, 0), axis=Z, m="steel", helix=0.0, bore=0.0, cone=0.0, web=0.0, phase=0.0):
    """A spur, helical or bevel gear: tooth outline carried through the width in slices."""
    bm = bmesh.new(); S = 7 if helix else 2; rows = []
    out = []
    for i in range(n):
        for f, rr in ((-0.5, r - tooth), (-0.27, r - tooth), (-0.13, r), (0.13, r), (0.27, r - tooth)): out.append((2 * PI * (i + f) / n + phase, rr))
    for s in range(S):
        t = s / (S - 1); tw = helix * (t - 0.5); k = 1 - cone * t
        rows.append([bm.verts.new((rr * k * math.cos(a + tw), rr * k * math.sin(a + tw), w * (t - 0.5))) for a, rr in out])
    L = len(out)
    for a, b in zip(rows, rows[1:]):
        for i in range(L): bm.faces.new((a[i], a[(i + 1) % L], b[(i + 1) % L], b[i]))
    bm.faces.new(rows[0][::-1]); bm.faces.new(rows[-1])
    g = mesh("gear", bm, m, at, axis, None, 0.004 * r, 2)
    ax = V(axis).normalized()
    if web > 0:
        for sgn in (-1, 1):
            k = 1 - cone if sgn > 0 else 1
            lathe([(r * 0.40, 0.0), (r * 0.40, 0.012 * r), (r * 0.72 * k, 0.012 * r), (r * 0.72 * k, 0)], V(at) + ax * sgn * w * 0.5, ax * sgn, "iron", 64, True)
    if bore > 0:
        for sgn in (-1, 1): cyl(bore, 0.012 * r, V(at) + ax * sgn * (w * 0.5 + 0.004 * r), ax, "dark")
    return g


def bolt(at, axis=Z, r=0.03, h=0.02, m="steel"):
    a = V(axis).normalized()
    cyl(r * 1.5, h * 0.35, V(at) + a * h * 0.15, a, m, 24, h * 0.08)
    cyl(r, h, V(at) + a * h * 0.7, a, m, 6, r * 0.08)


def around(n, r, at=(0, 0, 0), axis=Z, off=0.0):
    q = to_axis(axis); c = V(at)
    return [c + (q @ V((r * math.cos(2 * PI * i / n + off), r * math.sin(2 * PI * i / n + off), 0))) for i in range(n)]


def moved(start, mw):
    """Everything made since parts[start:] carried by a matrix."""
    for o in parts[start:]: o.matrix_world = mw @ o.matrix_world


def loft(rows, m, thick=0.0, sub=2, at=(0, 0, 0)):
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rows]
    for a, b in zip(vs, vs[1:]):
        for i in range(len(a) - 1): bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    ob = mesh("loft", bm, m, at)
    if thick:
        s = ob.modifiers.new("s", "SOLIDIFY"); s.thickness = thick; s.offset = -1
    if sub:
        s = ob.modifiers.new("u", "SUBSURF"); s.levels = s.render_levels = sub
    return ob


# ---------- parts ----------
def turbo(at=(0, 0, 0), k=1.0, turn=0.0):
    s = len(parts)
    # compressor: volute in cast aluminium, a machined mouth with the wheel in it
    pts = []
    for i in range(41):
        a = -PI * 0.5 + 2 * PI * i / 40 * 0.93; r = 0.34 + 0.02 * i / 40
        pts.append((a, r, 0.075 + 0.075 * i / 40))
    bm = bmesh.new(); rows = []
    for a, r, t in pts:
        rows.append([bm.verts.new(((r + t * math.cos(b)) * math.cos(a), (r + t * math.cos(b)) * math.sin(a), t * math.sin(b))) for b in [2 * PI * j / 24 for j in range(24)]])
    for p, q in zip(rows, rows[1:]):
        for j in range(24): bm.faces.new((p[j], p[(j + 1) % 24], q[(j + 1) % 24], q[j]))
    bm.faces.new(rows[0]); bm.faces.new(rows[-1][::-1])
    mesh("volute", bm, "alu")
    a, r, t = pts[-1]
    end = V((r * math.cos(a), r * math.sin(a), 0)); d = V((-math.sin(a), math.cos(a), 0))
    cyl(t, 0.34, end + d * 0.15, d, "alu", 48, 0.01); lathe([(t * 1.0, -0.02), (t * 1.14, -0.02), (t * 1.14, 0.02), (t * 1.0, 0.02)], end + d * 0.3, d, "alu", 48, True)
    lathe([(0.33, -0.1), (0.36, 0.05), (0.30, 0.10), (0.255, 0.14), (0.25, 0.30), (0.272, 0.30), (0.272, 0.335), (0.235, 0.335), (0.205, 0.24), (0.2, 0.06)], (0, 0, 0), Z, "alu")
    lathe([(0.248, 0.337), (0.236, 0.339), (0.205, 0.245), (0.202, 0.08)], (0, 0, 0), Z, "steel")
    lathe([(0.0, 0.05), (0.2, 0.05)], (0, 0, 0), Z, "dark")
    for i in range(12):
        full = i % 2 == 0; bm = bmesh.new(); rows = []
        for u in range(7):
            f = u / 6; row = []
            for w in range(4):
                g = w / 3; rad = 0.045 + (0.188 - 0.045) * g; z = 0.06 + (0.20 if full else 0.13) * (1 - f) * (1 - 0.15 * g)
                an = 2 * PI * i / 12 + 1.0 * (1 - f) ** 1.6 * (0.55 + 0.45 * g)
                row.append(bm.verts.new((rad * math.cos(an), rad * math.sin(an), z)))
            rows.append(row)
        for p, q in zip(rows, rows[1:]):
            for j in range(3): bm.faces.new((p[j], p[j + 1], q[j + 1], q[j]))
        o = mesh("blade", bm, "steel"); so = o.modifiers.new("s", "SOLIDIFY"); so.thickness = 0.006
    lathe([(0.062, 0.05), (0.05, 0.2), (0.04, 0.27), (0.028, 0.285), (0.0, 0.29)], (0, 0, 0), Z, "steel", 32)
    cyl(0.022, 0.03, (0, 0, 0.3), Z, "brass", 6)
    # centre housing and turbine
    lathe([(0.30, -0.10), (0.30, -0.14), (0.16, -0.16), (0.15, -0.30), (0.24, -0.32), (0.24, -0.36)], (0, 0, 0), Z, "iron")
    for p in around(6, 0.33, (0, 0, -0.10), Z, 0.3): bolt(p, Z, 0.02, 0.03)
    cyl(0.05, 0.14, (0, 0.2, -0.23), Y, "brass", 32, 0.006)
    bm = bmesh.new(); rows = []
    for i in range(41):
        a = PI * 0.4 - 2 * PI * i / 40 * 0.92; r = 0.29; t = 0.085 + 0.07 * i / 40
        rows.append([bm.verts.new(((r + t * math.cos(b)) * math.cos(a), (r + t * math.cos(b)) * math.sin(a), t * math.sin(b) * 1.1 - 0.46)) for b in [2 * PI * j / 24 for j in range(24)]])
    for p, q in zip(rows, rows[1:]):
        for j in range(24): bm.faces.new((p[j], p[(j + 1) % 24], q[(j + 1) % 24], q[j]))
    bm.faces.new(rows[0]); bm.faces.new(rows[-1][::-1]); mesh("hot", bm, "iron")
    lathe([(0.30, -0.36), (0.24, -0.6), (0.21, -0.72), (0.25, -0.72), (0.25, -0.76), (0.18, -0.76)], (0, 0, 0), Z, "iron")
    cyl(0.17, 0.2, (0.36, -0.12, -0.46), Y, "iron", 4, 0.01); box(0.40, 0.04, 0.34, (0.36, -0.24, -0.46), None, "iron", 0.012)
    # wastegate can
    cyl(0.095, 0.10, (-0.42, 0.30, -0.18), Z, "brass", 48, 0.02); cyl(0.105, 0.012, (-0.42, 0.30, -0.18), Z, "steel", 48)
    tube([(-0.42, 0.30, -0.2), (-0.42, 0.28, -0.6)], 0.012, "steel", False)
    # stand it on its flange, the mouth to the front
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4) @ Matrix.Rotation(PI / 2, 4, "X"))


def intercooler(at=(0, 0, 0), w=1.5, h=0.42, d=0.16):
    s = len(parts)
    box(w, d, h, (0, 0, 0), None, "dark", 0.004)
    for i in range(9): box(w, d + 0.012, 0.014, (0, 0, -h / 2 + (i + 0.5) * h / 9), None, "alu", 0.002)
    n = 84
    for i in range(n): box(0.004, d + 0.004, h * 0.98, (-w / 2 + (i + 0.5) * w / n, 0, 0), Matrix.Rotation(0.35 if i % 2 else -0.35, 4, "Y") if False else None, "steel", 0)
    for sx in (-1, 1):
        rows = []
        prism([(0, -h / 2 - 0.01), (0.10 * 1, -h / 2 - 0.01), (0.2, -h * 0.2), (0.2, h * 0.32), (0.1, h / 2 + 0.01), (0, h / 2 + 0.01)], d + 0.03, (sx * w / 2, 0, 0), None, "alu", 0.03,
              Matrix.Rotation(PI / 2, 4, "X") @ Matrix.Scale(sx, 4, X))
        tube([(sx * (w / 2 + 0.14), 0, h * 0.05), (sx * (w / 2 + 0.26), 0, h * 0.05), (sx * (w / 2 + 0.36), -0.02, h * 0.18), (sx * (w / 2 + 0.38), -0.02, h * 0.62)], 0.075, "chrome")
        lathe([(0.078, -0.03), (0.09, -0.03), (0.09, 0.03), (0.078, 0.03)], (sx * (w / 2 + 0.38), -0.02, h * 0.55), Z, "plastic", 48, True)
    moved(s, Matrix.Translation(V(at)))


def cone_filter(at, axis, k=1.0):
    s = len(parts); n = 48; bm = bmesh.new(); rows = []
    for z, r in ((0, 0.24), (0.42, 0.165)):
        rows.append([bm.verts.new(((r - (0.022 if i % 2 else 0)) * math.cos(PI * i / n), (r - (0.022 if i % 2 else 0)) * math.sin(PI * i / n), z)) for i in range(2 * n)])
    for i in range(2 * n): bm.faces.new((rows[0][i], rows[0][(i + 1) % (2 * n)], rows[1][(i + 1) % (2 * n)], rows[1][i]))
    mesh("pleats", bm, "filter")
    lathe([(0.0, 0.47), (0.12, 0.47), (0.172, 0.45), (0.176, 0.40), (0.165, 0.40)], (0, 0, 0), Z, "chrome")
    lathe([(0.12, -0.16), (0.15, -0.16), (0.15, -0.05), (0.245, -0.03), (0.258, 0.0), (0.258, 0.03), (0.235, 0.03)], (0, 0, 0), Z, "rubber")
    lathe([(0.152, -0.14), (0.16, -0.14), (0.16, -0.09), (0.152, -0.09)], (0, 0, 0), Z, "chrome", 64, True)
    moved(s, Matrix.Translation(V(at)) @ to_axis(axis) @ Matrix.Scale(k, 4))


def piston_rod(at, k=1.0, lean=0.0, turn=0.0):
    s = len(parts)
    lathe([(0, 0.24), (0.10, 0.225), (0.17, 0.24), (0.215, 0.24), (0.22, 0.235), (0.22, 0.205), (0.205, 0.205), (0.205, 0.19), (0.22, 0.19), (0.22, 0.165), (0.205, 0.165), (0.205, 0.15),
           (0.22, 0.15), (0.22, 0.125), (0.205, 0.125), (0.205, 0.108), (0.22, 0.108), (0.22, 0.04), (0.19, 0.04), (0.19, 0.12), (0.0, 0.14)], (0, 0, 0), Z, "alu")
    for sx in (-1, 1): box(0.12, 0.3, 0.2, (sx * 0.12, 0, 0.02), None, "alu", 0.03)
    cyl(0.055, 0.40, (0, 0, 0.0), X, "chrome", 48, 0.006)
    lathe([(0.056, -0.05), (0.09, -0.05), (0.09, 0.05), (0.056, 0.05)], (0, 0, 0), X, "steel", 48, True, 0.006)
    prism([(-0.062, -0.07), (0.062, -0.07), (0.085, -0.50), (-0.085, -0.50)], 0.05, (0, 0, 0), None, "steel", 0.008, Matrix.Rotation(PI / 2, 4, "Y") @ Matrix.Rotation(PI / 2, 4, "Z"))
    for sx in (-1, 1):
        for sy in (-1, 1): prism([(sy * 0.05, -0.08), (sy * 0.066, -0.08), (sy * 0.092, -0.50), (sy * 0.07, -0.50)][::sy], 0.03, (sx * 0.03, 0, 0), None, "steel", 0.004, Matrix.Rotation(PI / 2, 4, "Y") @ Matrix.Rotation(PI / 2, 4, "Z"))
    lathe([(0.105, -0.055), (0.15, -0.055), (0.15, 0.055), (0.105, 0.055)], (0, 0, -0.60), X, "steel", 64, True, 0.006)
    lathe([(0.098, -0.05), (0.106, -0.05), (0.106, 0.05), (0.098, 0.05)], (0, 0, -0.60), X, "brass", 64, True)
    for sy in (-1, 1): cyl(0.03, 0.24, (0, sy * 0.15, -0.61), Z, "steel", 32, 0.004); cyl(0.022, 0.05, (0, sy * 0.15, -0.74), Z, "iron", 6)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(lean, 4, "Y") @ Matrix.Scale(k, 4))


def ecu(at, turn=0.0, k=1.0):
    s = len(parts)
    box(0.62, 0.46, 0.10, (0, 0, 0.05), None, "alu", 0.015)
    for i in range(9): box(0.5, 0.018, 0.03, (0, -0.17 + i * 0.042, 0.11), None, "alu", 0.004)
    for sx in (-1, 1): box(0.08, 0.5, 0.02, (sx * 0.34, 0, 0.012), None, "alu", 0.006); [bolt((sx * 0.35, y, 0.02), Z, 0.014, 0.02) for y in (-0.2, 0.2)]
    for x in (-0.15, 0.15):
        box(0.25, 0.08, 0.07, (x, -0.26, 0.05), None, "plastic", 0.01)
        for i in range(10):
            for j in range(2): cyl(0.006, 0.02, (x - 0.1 + i * 0.022, -0.305, 0.035 + j * 0.026), Y, "brass", 12)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4))


def crank(at, k=1.0):
    s = len(parts)
    for i in range(5): cyl(0.09, 0.09, (-0.8 + i * 0.4, 0, 0), X, "chrome", 48, 0.004)
    for i in range(4):
        up = 1 if i in (0, 3) else -1; x = -0.6 + i * 0.4
        cyl(0.075, 0.10, (x, 0, up * 0.14), X, "chrome", 48, 0.004)
        for sx in (-1, 1):
            prism([(-0.09, 0.24), (0.09, 0.24), (0.13, 0.05), (0.22, -0.10), (0.2, -0.22), (0.1, -0.28), (-0.1, -0.28), (-0.2, -0.22), (-0.22, -0.10), (-0.13, 0.05)], 0.07,
                  (x + sx * 0.09, 0, 0), None, "iron", 0.012, Matrix.Rotation(0 if up > 0 else PI, 4, "X") @ Matrix.Rotation(PI / 2, 4, "Y") @ Matrix.Rotation(PI / 2, 4, "Z"))
    cyl(0.2, 0.04, (0.9, 0, 0), X, "steel", 64, 0.006); [bolt(p, X, 0.018, 0.02) for p in around(6, 0.13, (0.92, 0, 0), X)]
    cyl(0.05, 0.2, (-0.92, 0, 0), X, "chrome", 48, 0.004)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Scale(k, 4))


def injector_rail(at, turn=0.0, k=1.0):
    s = len(parts)
    box(1.3, 0.11, 0.11, (0, 0, 0.42), None, "amber", 0.02)
    for sx in (-1, 1): cyl(0.05, 0.10, (sx * 0.69, 0, 0.42), X, "steel", 6, 0.006); cyl(0.035, 0.14, (sx * 0.76, 0, 0.42), X, "steel", 32, 0.004)
    for i in range(4):
        x = -0.48 + i * 0.32
        cyl(0.034, 0.10, (x, 0, 0.33), Z, "steel", 32, 0.004); cyl(0.05, 0.14, (x, 0, 0.24), Z, "plastic", 32, 0.008); box(0.05, 0.12, 0.07, (x, -0.07, 0.27), None, "plastic", 0.01)
        cyl(0.036, 0.12, (x, 0, 0.12), Z, "steel", 32, 0.004); cyl(0.022, 0.07, (x, 0, 0.035), Z, "chrome", 32, 0.004); lathe([(0.03, 0.05), (0.042, 0.055), (0.03, 0.06)], (x, 0, 0), Z, "rubber", 32)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4))


def gauge(at, k=1.0, turn=0.0):
    s = len(parts)
    cyl(0.24, 0.16, (0, 0, 0), Y, "plastic", 64, 0.02); lathe([(0.2, 0), (0.24, 0), (0.245, 0.03), (0.215, 0.05), (0.2, 0.02)], (0, -0.08, 0), -Y, "chrome", 96, True)
    cyl(0.2, 0.01, (0, -0.083, 0), Y, "plastic", 64)
    for i in range(19):
        a = math.radians(220 - i * 14.4); r = 0.165; big = i % 3 == 0
        box(0.05 if big else 0.028, 0.004, 0.009, (r * math.cos(a), -0.092, r * math.sin(a)), Matrix.Rotation(-a, 4, "Y"), "white" if i < 14 else "amber", 0)
    a = math.radians(70); box(0.17, 0.006, 0.012, (0.07 * math.cos(a), -0.1, 0.07 * math.sin(a)), Matrix.Rotation(-a, 4, "Y"), "amber", 0.002); cyl(0.028, 0.02, (0, -0.1, 0), Y, "plastic", 32, 0.004)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4) @ Matrix.Translation((0, 0, 0.245)))


def camshaft(at, turn=0.0, k=1.0):
    s = len(parts)
    cyl(0.045, 1.9, (0, 0, 0), X, "steel", 48)
    for i in range(5): cyl(0.075, 0.07, (-0.8 + i * 0.4, 0, 0), X, "chrome", 48, 0.004)
    for i in range(8):
        x = -0.68 + (i // 2) * 0.4 + (i % 2) * 0.16; a = [0, 0, 2, 2, 3, 3, 1, 1][i] * PI / 2 + 0.5
        pts = []
        for j in range(48):
            t = 2 * PI * j / 48; c = max(0, math.cos(t)); pts.append(((0.068 + 0.055 * c ** 3) * math.cos(t + a), (0.068 + 0.055 * c ** 3) * math.sin(t + a)))
        prism(pts, 0.075, (x, 0, 0), X, "chrome", 0.004)
    gear(0.26, 0.05, 40, 0.022, (-1.0, 0, 0), X, "alu"); cyl(0.10, 0.07, (-1.0, 0, 0), X, "amber", 48, 0.008)
    for p in around(5, 0.17, (-1.028, 0, 0), X): cyl(0.045, 0.004, p, X, "dark", 32)
    cyl(0.035, 0.03, (-1.05, 0, 0), X, "steel", 6, 0.003)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4))


def p_engine_na_1():
    cone_filter((-1.05, -0.15, 0.36), (-0.75, -0.6, 0.05), 1.15)
    tube([(-0.93, -0.05, 0.36), (-0.7, 0.14, 0.36), (-0.45, 0.3, 0.40), (-0.1, 0.3, 0.62), (0.15, 0.3, 0.68), (0.35, 0.3, 0.68)], 0.115, "chrome")
    s = len(parts)
    lathe([(0.0, -0.62), (0.2, -0.62), (0.26, -0.6), (0.28, -0.56), (0.28, 0.56), (0.26, 0.6), (0.2, 0.62), (0.0, 0.62)], (0, 0, 0), X, "steel")
    for x in (-0.58, 0.58): lathe([(0.275, -0.02), (0.295, -0.012), (0.295, 0.012), (0.275, 0.02)], (x, 0, 0), X, "chrome")
    tube([(0.6, 0, 0.02), (0.75, 0, 0.02), (0.95, 0, 0.02)], 0.09, "chrome"); lathe([(0.10, 0), (0.135, 0.02), (0.14, 0.3), (0.128, 0.31), (0.12, 0.29), (0.115, 0.0)], (0.92, 0, 0.02), X, "chrome")
    cyl(0.11, 0.01, (0.99, 0, 0.02), X, "dark")
    tube([(-0.6, 0, 0), (-0.8, 0, 0), (-1.0, 0.1, 0.0), (-1.2, 0.22, 0)], 0.075, "steel")
    moved(s, Matrix.Translation((0.45, -0.2, 0.28)) @ Matrix.Rotation(-0.45, 4, "Z") @ Matrix.Diagonal((1, 1.12, 0.88, 1)))


def p_engine_na_2():
    camshaft((0.1, 0.42, 0.27), 0.12); camshaft((0.1, -0.05, 0.27), 0.12); ecu((0.45, -0.62, 0), -0.25, 0.95)


def p_engine_na_3():
    # a head standing on its edge: chambers and valves to the camera
    s = len(parts)
    b = box(2.0, 0.36, 0.72, (0, 0, 0.36), None, "alu", 0.02)
    for i in range(4):
        x = -0.72 + i * 0.48
        cyl(0.2, 0.02, (x, -0.176, 0.36), Y, "bluesteel", 64); lathe([(0.2, -0.005), (0.215, -0.005), (0.215, 0.006), (0.2, 0.006)], (x, -0.18, 0.36), -Y, "steel", 64, True)
        for dx, dz, r in ((-0.085, 0.07, 0.078), (0.085, 0.07, 0.078), (-0.08, -0.09, 0.066), (0.08, -0.09, 0.066)):
            cyl(r, 0.02, (x + dx, -0.19, 0.36 + dz), Y, "steel", 48, 0.006); lathe([(r, 0), (r + 0.008, 0), (r + 0.008, 0.004), (r, 0.004)], (x + dx, -0.186, 0.36 + dz), -Y, "brass", 48, True)
        cyl(0.022, 0.03, (x, -0.19, 0.35), Y, "white", 24)
    for i in range(5):
        for z in (0.07, 0.65): cyl(0.03, 0.01, (-0.95 + i * 0.475, -0.179, z), Y, "dark", 32)
    for i in range(4):
        x = -0.72 + i * 0.48; prism([(-0.16, -0.07), (0.16, -0.07), (0.16, 0.05), (0.1, 0.09), (-0.1, 0.09), (-0.16, 0.05)], 0.05, (x, 0, 0.735), Z, "alu", 0.01); cyl(0.07, 0.01, (x, 0, 0.762), Z, "dark", 48)
    moved(s, Matrix.Rotation(-0.12, 4, "X"))
    for i in range(4):
        x = -0.55 + i * 0.36; s = len(parts)
        lathe([(0.0, 0), (0.12, 0), (0.125, 0.012), (0.10, 0.035), (0.03, 0.09), (0.02, 0.16), (0.02, 0.66), (0.0, 0.66)], (0, 0, 0), Z, "chrome" if i % 2 else "steel")
        moved(s, Matrix.Translation((x, -0.62 - 0.05 * (i % 2), 0.12)) @ Matrix.Rotation(PI / 2 + 0.03, 4, "Y") @ Matrix.Rotation(0.4, 4, "X"))


def p_engine_na_4():
    crank((0.05, 0.35, 0.28), 1.0)
    piston_rod((-0.75, -0.25, 0.72), 0.95, 0.0, 0.5); piston_rod((-0.15, -0.35, 0.72), 0.95, 0.0, 0.5); piston_rod((0.45, -0.45, 0.72), 0.95, 0.0, 0.5)


def p_engine_boost_1():
    ecu((-0.25, 0, 0), 0.35, 1.2); gauge((0.62, -0.12, 0), 1.0, 0.25); cyl(0.05, 0.16, (0.45, 0.42, 0.10), Z, "brass", 32, 0.01); box(0.18, 0.14, 0.2, (0.45, 0.42, 0.10), None, "plastic", 0.02)
    tube([(0.45, 0.42, 0.24), (0.45, 0.42, 0.40), (0.62, 0.40, 0.42), (0.85, 0.3, 0.2), (0.7, 0.12, 0.22)], 0.022, "rubber")


def p_boost_2():
    intercooler((0, 0.45, 0.28), 1.5, 0.5, 0.16); turbo((-0.12, -0.42, 0.42), 0.92, 0.35)


def p_boost_3():
    turbo((-0.35, 0.1, 0.5), 1.15, 0.45); injector_rail((0.62, -0.42, 0.0), -0.5, 0.85)


def p_boost_4():
    turbo((0.45, 0.25, 0.5), 1.15, -0.25); piston_rod((-0.65, 0.05, 0.72), 0.95, 0, 0.6); piston_rod((-0.2, -0.40, 0.72), 0.95, 0, 0.6)


def p_turbo_kit_1():
    turbo((0, 0, 0.45), 1.0, 0.45)
    tube([(0.55, 0.55, 0.09), (0.8, 0.45, 0.09), (1.05, 0.3, 0.09), (1.12, 0.0, 0.09), (0.98, -0.25, 0.09), (0.75, -0.42, 0.09)], 0.09, "chrome")
    lathe([(0.092, -0.03), (0.105, -0.03), (0.105, 0.03), (0.092, 0.03)], (0.80, -0.385, 0.09), (0.8, 0.6, 0), "steel", 48, True)


def p_supercharger():
    s = len(parts); L = 1.35
    pts = [(-0.36, 0.0), (-0.33, 0.24), (-0.2, 0.36), (0.2, 0.36), (0.33, 0.24), (0.36, 0.0), (0.30, -0.22), (-0.30, -0.22)]
    prism(pts, L, (0, 0, 0), None, "alu", 0.05, Matrix.Rotation(PI / 2, 4, "X") @ Matrix.Rotation(PI / 2, 4, "Y"))
    for i in range(10):
        x = -L / 2 + 0.12 + i * (L - 0.24) / 9
        prism([(p[0] * 1.07, p[1] * 1.07) for p in pts[:6]], 0.028, (x, 0, 0), None, "alu", 0.01, Matrix.Rotation(PI / 2, 4, "X") @ Matrix.Rotation(PI / 2, 4, "Y"))
    box(L + 0.12, 0.86, 0.06, (0, 0, -0.25), None, "alu", 0.015)
    for sy in (-1, 1):
        for i in range(6): bolt((-0.6 + i * 0.24, sy * 0.385, -0.22), Z, 0.02, 0.03)
    for sx in (-1, 1): prism([(p[0] * 1.1, p[1] * 1.1 - 0.0) for p in pts], 0.07, (sx * (L / 2 + 0.02), 0, 0), None, "steel", 0.02, Matrix.Rotation(PI / 2, 4, "X") @ Matrix.Rotation(PI / 2, 4, "Y"))
    lathe([(0.2, 0), (0.17, 0.05), (0.12, 0.12), (0.11, 0.36), (0.13, 0.38), (0.13, 0.42)], (-L / 2 - 0.05, 0, 0.06), -X, "alu")
    prof = [(0.06, -0.09)] + [(0.27 - (0.018 if i % 2 else 0), -0.085 + i * 0.017) for i in range(11)] + [(0.06, 0.09)]
    lathe(prof, (-L / 2 - 0.55, 0, 0.06), -X, "steel"); cyl(0.08, 0.03, (-L / 2 - 0.65, 0, 0.06), X, "amber", 48, 0.008); cyl(0.035, 0.05, (-L / 2 - 0.66, 0, 0.06), X, "steel", 6, 0.004)
    # the belt round it, going down out of the way
    r = 0.28; pts = []
    for i in range(25): a = PI * i / 24; pts.append((-L / 2 - 0.55, r * math.cos(a), 0.06 + r * math.sin(a)))
    pts = [(-L / 2 - 0.55, r * 0.8, -0.28)] + pts + [(-L / 2 - 0.55, -r * 0.8, -0.28)]
    bm = bmesh.new(); rows = []
    for p in pts: rows.append([bm.verts.new((p[0] + d, p[1], p[2])) for d in (-0.075, 0.075)])
    for a, b in zip(rows, rows[1:]): bm.faces.new((a[0], a[1], b[1], b[0]))
    o = mesh("belt", bm, "rubber"); so = o.modifiers.new("s", "SOLIDIFY"); so.thickness = 0.03; so.offset = 1
    tube([(L / 2 + 0.02, 0, 0.1), (L / 2 + 0.2, 0, 0.1), (L / 2 + 0.42, 0, 0.2), (L / 2 + 0.44, 0, 0.5)], 0.14, "chrome")
    moved(s, Matrix.Rotation(0.5, 4, "Z"))


def p_lsd():
    s = len(parts)
    lathe([(0.13, -0.62), (0.2, -0.62), (0.2, -0.42), (0.30, -0.36), (0.42, -0.30), (0.42, 0.02), (0.60, 0.04), (0.60, 0.14), (0.40, 0.14), (0.40, 0.20), (0.13, 0.20)], (0, 0, 0), Z, "steel")
    cyl(0.135, 0.02, (0, 0, -0.61), Z, "dark")
    for p in around(10, 0.52, (0, 0, 0.04), -Z): bolt(p, -Z, 0.03, 0.04, "iron")
    for i in range(4):
        a = 2 * PI * i / 4 + 0.4; box(0.12, 0.2, 0.16, (0.41 * math.cos(a), 0.41 * math.sin(a), -0.14), Matrix.Rotation(a, 4, "Z"), "dark", 0.03)
    moved(s, Matrix.Translation((-0.35, 0.1, 0.61)) @ Matrix.Rotation(-0.5, 4, "Z") @ Matrix.Rotation(PI / 2, 4, "Y") @ Matrix.Rotation(PI, 4, "X"))
    # the clutch pack laid out beside it
    for i in range(7):
        s = len(parts); steel = i % 2 == 0; m = "steel" if steel else "bluesteel"
        lathe([(0.2, -0.012), (0.36, -0.012), (0.36, 0.012), (0.2, 0.012)], (0, 0, 0), Z, m, 96, True)
        n = 6 if steel else 24; r = 0.37 if steel else 0.2
        for p in around(n, r): box(0.06 if steel else 0.03, 0.07 if steel else 0.02, 0.022, p, Matrix.Rotation(math.atan2(p.y, p.x), 4, "Z"), m, 0.003)
        moved(s, Matrix.Translation((0.42 + i * 0.075, -0.30 - i * 0.045, 0.385)) @ Matrix.Rotation(-0.52, 4, "Z") @ Matrix.Rotation(PI / 2, 4, "Y"))


def bevel_gear(at, axis, r, n, h, m="steel", k=0.62):
    s = len(parts); gear(r, h, n, r * 0.17, (0, 0, 0), Z, m, 0.0, 0.0, 1 - k)
    cyl(r * 0.45, h * 0.6, (0, 0, -h * 0.7), Z, m, 48, 0.01); cyl(r * 0.24, h * 0.02, (0, 0, h * 0.51), Z, "dark", 48); moved(s, Matrix.Translation(V(at)) @ to_axis(axis))


def p_welded_diff():
    # the four gears of an open diff, joined by weld beads: a cross you can see the crime in
    d = 0.44; c = V((0, 0, 0.62)); k = len(parts)
    bevel_gear((-d, 0, 0), X, 0.42, 16, 0.24); bevel_gear((d, 0, 0), -X, 0.42, 16, 0.24)
    bevel_gear((0, 0, d * 0.98), -Z, 0.36, 12, 0.24, "iron"); bevel_gear((0, 0, -d * 0.98), Z, 0.36, 12, 0.24, "iron")
    cyl(0.055, 1.5, (0, 0, 0), Z, "chrome", 48, 0.006)
    for sx in (-1, 1): cyl(0.13, 0.4, (sx * 0.78, 0, 0), X, "steel", 48, 0.01); [box(0.4, 0.02, 0.03, V((sx * 0.80, 0, 0)) + p, Matrix.Rotation(0, 4, "X"), "steel", 0.003) for p in around(16, 0.13, (0, 0, 0), X)]
    random.seed(4)
    for sx in (-1, 1):
        for sz in (-1, 1):
            for sy in (-1, 1):
                for i in range(9):
                    t = i / 8
                    p = V((sx * (0.27 + 0.02 * math.sin(i)), sy * (0.02 + 0.27 * t), sz * (0.27 - 0.05 * t * t))) + V((random.uniform(-.008, .008),) * 3)
                    ball(0.042, p, "bluesteel" if i % 3 else "brass", (1.1, 0.75, 1.1))
    moved(k, Matrix.Translation(c) @ Matrix.Rotation(0.5, 4, "Z"))
    lathe([(0.62, -0.03), (0.7, -0.03), (0.7, 0.03), (0.62, 0.03)], (0, 0, 0.03), Z, "iron", 96, True)


def p_final_drive():
    s = len(parts)
    gear(0.78, 0.2, 41, 0.07, (0, 0, 0), Z, "steel", 0.16, 0, 0.16)
    lathe([(0.40, 0.10), (0.56, 0.115), (0.56, -0.14), (0.40, -0.14)], (0, 0, 0), Z, "iron", 96, True, 0.01); cyl(0.40, 0.02, (0, 0, -0.05), Z, "dark")
    for p in around(10, 0.48, (0, 0, 0.115), Z): cyl(0.032, 0.01, p, Z, "dark", 32)
    moved(s, Matrix.Translation((-0.15, 0.15, 0.80)) @ Matrix.Rotation(0.35, 4, "Z") @ Matrix.Rotation(PI / 2 - 0.10, 4, "X"))
    s = len(parts)
    gear(0.21, 0.30, 10, 0.055, (0, 0, 0), Z, "steel", 0.7, 0, 0.28); cyl(0.10, 0.5, (0, 0, -0.38), Z, "steel", 48, 0.01); cyl(0.13, 0.12, (0, 0, -0.24), Z, "chrome", 48, 0.01)
    cyl(0.075, 0.3, (0, 0, -0.74), Z, "steel", 48, 0.01); [box(0.012, 0.02, 0.26, V((0, 0, -0.74)) + p, None, "steel", 0.002) for p in around(18, 0.077)]
    moved(s, Matrix.Translation((0.75, -0.45, 0.215)) @ Matrix.Rotation(-0.75, 4, "Z") @ Matrix.Rotation(-PI / 2, 4, "Y"))


def p_gear_set():
    z1, z2 = 0.98, 0.42; L = 2.3
    cyl(0.075, L, (0, 0, z1), X, "steel", 48, 0.01); cyl(0.075, L, (0, 0, z2), X, "steel", 48, 0.01)
    for i, (a, b) in enumerate(((0.17, 0.41), (0.23, 0.35), (0.28, 0.30), (0.325, 0.255), (0.365, 0.215))):
        x = -0.85 + i * 0.40; n1 = int(a * 78); n2 = int(b * 78)
        gear(a, 0.15, n1, 0.034, (x, 0, z1), X, "steel", 0.5, 0, 0, 0.012 if a > 0.25 else 0); gear(b, 0.15, n2, 0.034, (x, 0, z2), X, "steel", -0.5 * a / b, 0, 0, 0.012 if b > 0.25 else 0)
        if i < 4: gear(0.15, 0.07, 30, 0.014, (x + 0.2, 0, z1), X, "brass"); cyl(0.12, 0.06, (x + 0.2, 0, z2), X, "chrome", 48, 0.006)
    for x in (-1.1, 1.0):
        for z in (z1, z2):
            lathe([(0.085, -0.045), (0.115, -0.045), (0.115, 0.045), (0.085, 0.045)], (x, 0, z), X, "chrome", 64, True); lathe([(0.15, -0.05), (0.19, -0.05), (0.19, 0.05), (0.15, 0.05)], (x, 0, z), X, "steel", 64, True)
            [ball(0.024, p, "chrome") for p in around(11, 0.132, (x, 0, z), X)]


def shock(at, k=1.0, body="dark", lean=0.0):
    s = len(parts)
    lathe([(0.05, -0.05), (0.09, -0.05), (0.09, 0.05), (0.05, 0.05)], (0, 0, 0.09), X, "steel", 48, True, 0.01); lathe([(0.02, -0.055), (0.05, -0.055), (0.05, 0.055), (0.02, 0.055)], (0, 0, 0.09), X, "rubber", 48, True)
    lathe([(0.0, 0.17), (0.12, 0.17), (0.135, 0.19), (0.135, 0.98), (0.12, 1.0), (0.04, 1.0)], (0, 0, 0), Z, body); cyl(0.032, 0.62, (0, 0, 1.28), Z, "chrome", 48)
    lathe([(0.05, 1.42), (0.15, 1.44), (0.15, 1.47), (0.05, 1.50)], (0, 0, 0), Z, "steel"); cyl(0.024, 0.16, (0, 0, 1.6), Z, "steel", 32, 0.004); cyl(0.045, 0.04, (0, 0, 1.58), Z, "iron", 6, 0.004)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(lean, 4, "Y") @ Matrix.Scale(k, 4))


def coilover(at, k=1.0, res=False, turn=0.0):
    s = len(parts)
    lathe([(0.05, -0.05), (0.095, -0.05), (0.095, 0.05), (0.05, 0.05)], (0, 0, 0.09), X, "alu", 48, True, 0.01); ball(0.055, (0, 0, 0.09), "chrome")
    prof = [(0.0, 0.18), (0.13, 0.18)]
    for i in range(34): prof += [(0.13, 0.20 + i * 0.018), (0.12, 0.209 + i * 0.018)]
    lathe(prof + [(0.12, 0.83), (0.0, 0.83)], (0, 0, 0), Z, "alu")
    for z in (0.50, 0.57): lathe([(0.12, -0.025), (0.20, -0.025), (0.20, 0.025), (0.12, 0.025)], (0, 0, z), Z, "steel", 12, True, 0.006)
    lathe([(0.12, 0.595), (0.24, 0.60), (0.24, 0.625), (0.12, 0.64)], (0, 0, 0), Z, "steel")
    cyl(0.03, 0.8, (0, 0, 1.15), Z, "chrome", 48); lathe([(0.04, 0), (0.07, 0.01), (0.065, 0.12), (0.03, 0.14)], (0, 0, 1.0), Z, "rubber")
    spring(0.195, 0.026, 0.78, 7, (0, 0, 0.655), "amber")
    lathe([(0.03, 1.46), (0.24, 1.46), (0.24, 1.50), (0.12, 1.55), (0.1, 1.60), (0.03, 1.60)], (0, 0, 0), Z, "alu"); cyl(0.026, 0.14, (0, 0, 1.66), Z, "steel", 32, 0.004); cyl(0.045, 0.05, (0, 0, 1.64), Z, "steel", 6, 0.004); cyl(0.03, 0.05, (0, 0, 1.75), Z, "amber", 24, 0.006)
    if res:
        cyl(0.085, 0.5, (0.42, 0, 0.45), Z, "alu", 48, 0.02); cyl(0.09, 0.04, (0.42, 0, 0.30), Z, "steel", 48, 0.004); cyl(0.09, 0.04, (0.42, 0, 0.60), Z, "steel", 48, 0.004); cyl(0.05, 0.04, (0.42, 0, 0.72), Z, "amber", 32, 0.008)
        tube([(0.12, 0, 0.23), (0.24, -0.02, 0.18), (0.34, 0, 0.06), (0.42, 0, 0.08), (0.42, 0, 0.2)], 0.024, "steel")
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4))


def p_suspension_1():
    for x, y, h in ((-0.62, 0.22, 0.75), (-0.12, -0.12, 0.75), (0.38, 0.22, 0.62), (0.85, -0.1, 0.62)): spring(0.21, 0.034, h, 5.5 if h > 0.7 else 4.6, (x, y, 0.034), "amber", Z, 0.21 if h > 0.7 else 0.17)


def p_suspension_2():
    for i, (x, y) in enumerate(((-0.75, 0.25), (-0.25, -0.1), (0.25, 0.25), (0.75, -0.1))): shock((x, y, 0), 0.9, "amber" if False else "dark")
    for x, y in ((-0.75, 0.25), (-0.25, -0.1), (0.25, 0.25), (0.75, -0.1)): lathe([(0.1365, 0), (0.1385, 0.0), (0.1385, 0.06), (0.1365, 0.06)], (x, y, 0.55), Z, "amber", 64, True).matrix_world @= Matrix.Scale(0.9, 4)


def p_suspension_3():
    coilover((-0.45, 0.15, 0)); coilover((0.35, -0.1, 0))


def p_suspension_4():
    coilover((-0.55, 0.2, 0), 1, True, -0.5); coilover((0.35, -0.1, 0), 1, True, -0.5)


def p_sway_bars():
    for y, z, r, m, sc in ((0.45, 0.62, 0.05, "amber", 1.0), (-0.35, 0.30, 0.042, "amber", 0.86)):
        p = [(-1.15, -0.55), (-1.12, -0.42), (-1.0, -0.06), (-0.92, 0.0), (-0.7, 0.0), (0.7, 0.0), (0.92, 0.0), (1.0, -0.06), (1.12, -0.42), (1.15, -0.55)]
        tube([(a * sc, y + b * sc, z) for a, b in p], r, m)
        for sx in (-1, 1):
            cyl(r * 1.9, 0.12, (sx * 0.55 * sc, y, z), X, "rubber", 32, 0.02); box(0.07, 0.24, 0.02, (sx * 0.55 * sc, y, z - r * 2), None, "steel", 0.004); tube([(sx * 0.55 * sc, y + 0.1, z - r * 2), (sx * 0.55 * sc, y + 0.1, z), (sx * 0.55 * sc, y + 0.06, z + r * 2.1), (sx * 0.55 * sc, y - 0.06, z + r * 2.1), (sx * 0.55 * sc, y - 0.1, z), (sx * 0.55 * sc, y - 0.1, z - r * 2)], 0.02, "steel")
            ex, ey = sx * 1.15 * sc, y - 0.57 * sc
            box(0.05, 0.16, 0.10, (ex, ey, z), None, "steel", 0.02); cyl(0.022, z - 0.02, (ex + sx * 0.05, ey - 0.02, z * 0.5 + 0.03), Z, "steel", 32); ball(0.045, (ex + sx * 0.05, ey - 0.02, z), "chrome"); ball(0.05, (ex + sx * 0.05, ey - 0.02, 0.05), "chrome")


def p_steering_rack():
    s = len(parts); z = 0.4
    cyl(0.10, 1.5, (0, 0, z), X, "alu", 64, 0.01); cyl(0.13, 0.05, (-0.72, 0, z), X, "steel", 64, 0.01); cyl(0.13, 0.05, (0.72, 0, z), X, "steel", 64, 0.01)
    for sx in (-1, 1):
        prof = [(0.11, 0)]
        for i in range(8): prof += [(0.145 - i * 0.008, 0.02 + i * 0.05), (0.105 - i * 0.006, 0.045 + i * 0.05)]
        lathe(prof + [(0.05, 0.43), (0.03, 0.44)], (sx * 0.75, 0, z), X * sx, "rubber"); cyl(0.032, 0.5, (sx * 1.4, 0, z), X, "steel", 32); cyl(0.045, 0.10, (sx * 1.50, 0, z), X, "steel", 6, 0.004)
        cyl(0.06, 0.16, (sx * 1.65, 0, z), X, "iron", 32, 0.03); ball(0.09, (sx * 1.75, 0, z), "iron"); cyl(0.035, 0.22, (sx * 1.75, 0, z - 0.14), Z, "steel", 32, 0.004)
    box(0.26, 0.34, 0.26, (-0.42, -0.05, z + 0.02), None, "alu", 0.05); cyl(0.1, 0.24, (-0.42, -0.12, z + 0.22), (0.1, -0.25, 1), "alu", 48, 0.02); cyl(0.05, 0.34, (-0.405, -0.17, z + 0.42), (0.1, -0.25, 1), "steel", 48, 0.006); cyl(0.09, 0.06, (-0.40, -0.18, z + 0.36), (0.1, -0.25, 1), "amber", 48, 0.01)
    for x in (-0.05, 0.5): lathe([(0.10, -0.05), (0.135, -0.05), (0.135, 0.05), (0.10, 0.05)], (x, 0, z), X, "rubber", 48, True); box(0.10, 0.10, 0.18, (x, 0, z - 0.17), None, "steel", 0.02)
    tube([(-0.3, 0.1, z + 0.1), (-0.1, 0.16, z + 0.16), (0.3, 0.16, z + 0.16), (0.55, 0.12, z + 0.1)], 0.018, "chrome")
    moved(s, Matrix.Rotation(0.38, 4, "Z"))


def rotor(at, r=0.62, slots=0, holes=False, two=False, turn=0.0, tilt=0.0):
    s = len(parts); th = 0.035; inner = r * 0.58
    for z in (-0.045, 0.045):
        o = lathe([(inner, z - th / 2), (r, z - th / 2), (r, z + th / 2), (inner, z + th / 2)], (0, 0, 0), Z, "disc", 128, True)
        top = z + th / 2
        if slots and z > 0:
            for i in range(slots):
                a = 2 * PI * i / slots; p = V((r * 0.79 * math.cos(a), r * 0.79 * math.sin(a), top)); box(r * 0.40, 0.014, 0.002, p, Matrix.Rotation(a + 0.75, 4, "Z"), "plastic", 0)
        if holes and z > 0:
            for i in range(24):
                for j in range(3): a = 2 * PI * (i + j / 3.0) / 24; rr = r * (0.66 + 0.125 * j); cyl(0.0135, 0.002, (rr * math.cos(a), rr * math.sin(a), top), Z, "plastic", 24)
    for i in range(40):
        a = 2 * PI * i / 40; box(r - inner, 0.014, 0.06, ((r + inner) / 2 * math.cos(a), (r + inner) / 2 * math.sin(a), 0), Matrix.Rotation(a + 0.25, 4, "Z"), "iron", 0)
    hat = "dark" if two else "iron"
    lathe([(inner * 1.02, 0.03), (inner * 0.96, 0.05), (inner * 0.80, 0.06), (inner * 0.76, 0.20), (inner * 0.70, 0.215), (0.13, 0.215), (0.13, 0.17), (inner * 0.66, 0.17)], (0, 0, 0), Z, hat)
    for p in around(5, 0.215, (0, 0, 0.2155), Z): cyl(0.026, 0.004, p, Z, "plastic", 32)
    if two:
        for p in around(10, inner * 0.92, (0, 0, 0.055), Z): bolt(p, Z, 0.018, 0.026, "chrome")
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(PI / 2 - tilt, 4, "X"))


def caliper(r, m, pistons=2, a0=0.5, width=0.95, turn=0.0, at=(0, 0, 0), tilt=0.0):
    """A fixed caliper over the rotor's rim, on the same axis as rotor()."""
    s = len(parts)
    ro, ri = r * 1.13, r * 0.66
    for z, d in ((0.145, 0.13), (-0.145, 0.13)):
        out = []
        for i in range(15): a = a0 - width / 2 + width * i / 14; out.append((ro * math.cos(a), ro * math.sin(a)))
        for i in range(15): a = a0 + width / 2 - width * i / 14; q = ri + 0.05 * math.sin(PI * i / 14 * pistons) ** 2; out.append((q * math.cos(a), q * math.sin(a)))
        prism(out, d, (0, 0, z), None, m, 0.03)
    for a in (a0 - width * 0.42, a0, a0 + width * 0.42):
        box(0.10, 0.12, 0.4, (r * 1.10 * math.cos(a), r * 1.10 * math.sin(a), 0), Matrix.Rotation(a, 4, "Z"), m, 0.02)
        bolt((r * 1.06 * math.cos(a), r * 1.06 * math.sin(a), 0.212), Z, 0.02, 0.03)
    for i in range(pistons):
        a = a0 - width * 0.24 + width * 0.48 * (i / max(1, pistons - 1)); p = (r * 0.88 * math.cos(a), r * 0.88 * math.sin(a), 0.21); cyl(0.085, 0.03, p, Z, m, 48, 0.012); cyl(0.055, 0.045, p, Z, "steel", 48, 0.006)
    tube([(r * 0.75 * math.cos(a0 - width * .4), r * 0.75 * math.sin(a0 - width * .4), 0.215), (r * 0.72 * math.cos(a0), r * 0.72 * math.sin(a0), 0.25), (r * 0.75 * math.cos(a0 + width * .4), r * 0.75 * math.sin(a0 + width * .4), 0.215)], 0.012, "steel")
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(PI / 2 - tilt, 4, "X"))


def pad(at, turn=0.0, tilt=0.0, k=1.0):
    s = len(parts); o = []
    for i in range(13): a = PI / 2 - 0.42 + 0.84 * i / 12; o.append((0.9 * math.cos(a), 0.9 * math.sin(a) - 0.72))
    for i in range(13): a = PI / 2 + 0.42 - 0.84 * i / 12; o.append((0.6 * math.cos(a) * 1.18, 0.6 * math.sin(a) - 0.72))
    prism(o, 0.03, (0, 0, 0), None, "steel", 0.006); prism([(x * 0.93, y * 0.93 + 0.003) for x, y in o], 0.08, (0, 0, 0.05), None, "iron", 0.012); box(0.02, 0.4, 0.05, (0, 0.03, 0.075), None, "plastic", 0)
    for sx in (-1, 1): box(0.06, 0.05, 0.03, (sx * 0.38, 0.03, 0), None, "steel", 0.01)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(PI / 2 - tilt, 4, "X") @ Matrix.Scale(k, 4))


def p_brakes_1():
    pad((-0.48, 0.05, 0.27), 0.35, 0.28, 1.25); pad((0.12, -0.18, 0.27), 0.35, 0.28, 1.25)
    lathe([(0.0, 0.0), (0.2, 0.0), (0.21, 0.02), (0.21, 0.55), (0.19, 0.62), (0.09, 0.68), (0.085, 0.72)], (0.75, 0.2, 0), Z, "alu"); cyl(0.10, 0.09, (0.75, 0.2, 0.76), Z, "amber", 32, 0.01); lathe([(0.212, 0.14), (0.2125, 0.14), (0.2125, 0.44), (0.212, 0.44)], (0.75, 0.2, 0), Z, "amber")


def p_brakes_2():
    rotor((-0.3, 0.2, 0.62), 0.6, 8, False, False, 0.55, 0.12); rotor((0.55, -0.15, 0.62), 0.6, 8, False, False, 0.55, 0.12)


def p_brakes_3():
    a = dict(turn=0.45, at=(0, 0, 0.72), tilt=0.10); rotor((0, 0, 0.72), 0.7, 10, False, False, 0.45, 0.10); caliper(0.7, "alu", 2, 0.35, **a)


def p_brakes_4():
    a = dict(turn=0.45, at=(0, 0, 0.74), tilt=0.10); rotor((0, 0, 0.74), 0.72, 0, True, True, 0.45, 0.10); caliper(0.72, "amber", 3, 0.35, 1.15, **a)


def wheel(r, w, spokes, m="alu", split=False, z=0.0):
    s = len(parts)
    lathe([(r * 0.93, -w / 2), (r, -w / 2), (r, -w * 0.42), (r * 0.92, -w * 0.36), (r * 0.88, 0), (r * 0.90, w * 0.34), (r * 0.98, w * 0.42), (r, w / 2), (r * 0.95, w / 2 + 0.005), (r * 0.90, w * 0.40), (r * 0.86, 0.0), (r * 0.88, -w * 0.4)], (0, 0, 0), Z, m, 128, True)
    for i in range(spokes):
        for off in ((-0.13, 0.13) if split else (0,)):
            a = 2 * PI * i / spokes; b = a + off
            rows = []
            for t in (0, 0.25, 0.5, 0.75, 1.0):
                rad = r * (0.18 + 0.72 * t); wd = r * ((0.05 if split else 0.10) - 0.02 * t); zz = w * (0.20 + 0.20 * t * t); an = a + (b - a) * t
                c = V((rad * math.cos(an), rad * math.sin(an), 0)); d = V((-math.sin(an), math.cos(an), 0))
                rows.append([c - d * wd * 1.25 + Z * (zz - 0.10), c - d * wd + Z * zz, c + d * wd + Z * zz, c + d * wd * 1.25 + Z * (zz - 0.10)])
            loft(rows, m, 0, 2)
    lathe([(0.0, w * 0.26), (r * 0.09, w * 0.26), (r * 0.11, w * 0.24), (r * 0.12, w * 0.22), (r * 0.27, w * 0.22), (r * 0.29, w * 0.18), (r * 0.27, 0.0), (0, 0)], (0, 0, 0), Z, m, 64)
    for p in around(5, r * 0.2, (0, 0, w * 0.215), Z, 0.3): cyl(r * 0.035, 0.02, p, Z, "iron", 6, 0.003)
    return s


def tire_only(R, r, w, tread):
    ro = R - 0.03
    lathe([(r * 0.98, -w * 0.40), (r * 1.02, -w * 0.47), (r + (R - r) * 0.45, -w * 0.52), (R * 0.965, -w * 0.47), (ro, -w * 0.40), (ro + 0.004, 0), (ro, w * 0.40), (R * 0.965, w * 0.47), (r + (R - r) * 0.45, w * 0.52), (r * 1.02, w * 0.47), (r * 0.98, w * 0.40), (r * 0.96, 0)], (0, 0, 0), Z, "rubber", 160, True)
    for z in (w * 0.505,): lathe([(r + (R - r) * 0.30, z - 0.004), (r + (R - r) * 0.33, z + 0.012), (r + (R - r) * 0.36, z + 0.0)], (0, 0, 0), Z, "rubber", 128)
    # the tread: ribs of blocks (a slick is one band)
    ribs, n, skew, gap = tread
    for k in range(ribs):
        z0 = -w * 0.44 + k * w * 0.88 / ribs; z1 = z0 + w * 0.88 / ribs - (0.022 if ribs > 1 else 0)
        edge = k in (0, ribs - 1)
        if n == 0:
            lathe([(ro - 0.01, z0), (R, z0 + 0.004), (R + 0.002, (z0 + z1) / 2), (R, z1 - 0.004), (ro - 0.01, z1)], (0, 0, 0), Z, "rubber", 160); continue
        bm = bmesh.new(); m = n if edge or ribs < 4 else n
        for i in range(m):
            da = 2 * PI / m; g = gap * da; sk = skew * da * (1 if k % 2 else -1) * (0.35 if edge else 1)
            ring = []
            for z, dz in ((z0, -0.5), (z1, 0.5)):
                for q in range(4): a = i * da + g / 2 + (da - g) * q / 3 + sk * dz; ring.append((a, z))
            top = [bm.verts.new((R * math.cos(a), R * math.sin(a), z)) for a, z in ring]; bot = [bm.verts.new((ro * 0.99 * math.cos(a), ro * 0.99 * math.sin(a), z)) for a, z in ring]
            for q in range(3): bm.faces.new((top[q], top[q + 1], top[q + 5], top[q + 4]))
            loop = [0, 1, 2, 3, 7, 6, 5, 4]
            for u, v in zip(loop, loop[1:] + loop[:1]): bm.faces.new((top[u], bot[u], bot[v], top[v]))
        mesh("tread", bm, "rubber")


def tired_wheel(at, R, r, w, tread, turn=0.6, spokes=5, tilt=0.0):
    s = len(parts); wheel(r, w * 0.94, spokes); tire_only(R, r, w, tread)
    moved(s, Matrix.Translation(V(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(PI / 2 - tilt, 4, "X"))


def p_tires(n):
    R, r, w, t = [(0.66, 0.42, 0.42, (5, 44, 0.55, 0.22)), (0.66, 0.45, 0.50, (4, 30, 0.9, 0.16)), (0.66, 0.46, 0.54, (3, 16, 1.0, 0.09)), (0.66, 0.46, 0.60, (1, 0, 0, 0))][n - 1]
    tired_wheel((-0.42, 0.28, R), R, r, w, t, 0.95); tired_wheel((0.52, -0.12, R), R, r, w, t, 0.18)


def p_weight_1():
    # a rolled carpet, a small battery, a stripped rear trim panel
    pts = []; n = 150
    for i in range(n): a = 0.30 * i; r = 0.07 + 0.00138 * i; pts.append((r * math.cos(a), r * math.sin(a)))
    bm = bmesh.new(); rows = [[bm.verts.new((-0.75, x, y)), bm.verts.new((0.75, x, y))] for x, y in pts]
    for a, b in zip(rows, rows[1:]): bm.faces.new((a[0], a[1], b[1], b[0]))
    s = len(parts); o = mesh("roll", bm, "carpet"); so = o.modifiers.new("s", "SOLIDIFY"); so.thickness = 0.022
    for x in (-0.4, 0.4): lathe([(0.285, -0.03), (0.292, -0.03), (0.292, 0.03), (0.285, 0.03)], (x, 0, 0), X, "amber", 96, True)
    moved(s, Matrix.Translation((-0.35, 0.3, 0.27)) @ Matrix.Rotation(0.35, 4, "Z"))
    s = len(parts); box(0.42, 0.28, 0.30, (0, 0, 0.15), None, "plastic", 0.02); box(0.43, 0.29, 0.06, (0, 0, 0.31), None, "alu", 0.015)
    for sx, m in ((-1, "steel"), (1, "brass")): cyl(0.035, 0.07, (sx * 0.14, -0.06, 0.37), Z, m, 32, 0.006); cyl(0.055, 0.02, (sx * 0.14, -0.06, 0.345), Z, "plastic", 32)
    moved(s, Matrix.Translation((0.62, -0.42, 0)) @ Matrix.Rotation(-0.3, 4, "Z"))
    rows = []
    for i in range(6):
        z = i / 5; rows.append([(x, 0.03 * math.sin(3 * x) + 0.10 * z, 0.75 * z * (1 - 0.18 * max(0, x) ** 2)) for x in [-0.7 + 1.4 * j / 9 for j in range(10)]])
    s = len(parts); loft(rows, "plastic", 0.03, 2); box(0.5, 0.05, 0.10, (0.05, 0.0, 0.42), None, "cloth", 0.03); lathe([(0.13, 0), (0.15, 0.01), (0.15, 0.02), (0.0, 0.03)], (-0.42, -0.02, 0.3), (0, -1, 0.1), "dark"); moved(s, Matrix.Translation((0.55, 0.45, 0)) @ Matrix.Rotation(-0.25, 4, "Z"))


def p_weight_2():
    s = wheel(0.62, 0.46, 7, "alu", True); moved(s, Matrix.Translation((-0.3, 0.2, 0.62)) @ Matrix.Rotation(0.4, 4, "Z") @ Matrix.Rotation(PI / 2 - 0.12, 4, "X"))
    s = wheel(0.62, 0.46, 7, "alu", True); moved(s, Matrix.Translation((0.72, -0.05, 0.62)) @ Matrix.Rotation(-0.5, 4, "Z") @ Matrix.Rotation(PI / 2 - 0.12, 4, "X"))


def seat(at, bol=0.10, shell="cloth", pad="cloth", turn=0.0, k=1.0, wings=0.0, holes=False, stripe=True):
    """A seat as a U-shaped section swept from the knees to the head."""
    s = len(parts)
    #        y (fwd -)  z    half   lift of the sides
    path = [(-0.52, 0.34, 0.25, 0.7), (-0.50, 0.40, 0.255, 0.85), (-0.30, 0.41, 0.26, 1.0), (-0.06, 0.37, 0.26, 1.15), (0.06, 0.38, 0.255, 1.2), (0.12, 0.47, 0.25, 1.15), (0.16, 0.62, 0.255, 1.2),
            (0.21, 0.82, 0.265, 1.25), (0.26, 1.00, 0.24, 0.9), (0.29, 1.10, 0.17, 0.35 + wings * 0.6), (0.315, 1.22, 0.145, 0.25 + wings), (0.33, 1.34, 0.13, 0.2 + wings), (0.335, 1.40, 0.10, 0.1 + wings * 0.5)]
    def section(i, grow, back):
        y, z, h, l = path[i]; y0, z0 = path[max(0, i - 1)][:2]; y1, z1 = path[min(len(path) - 1, i + 1)][:2]
        t = V((0, y1 - y0, z1 - z0)).normalized(); nrm = V((0, -t.z, t.y)); c = V((0, y, z)) - nrm * back; b = bol * l
        half = h + grow
        return [c + X * (sx * f * half) + nrm * (b * u) for sx, f, u in ((-1, 1.22, 0.55), (-1, 1.16, 1.0), (-1, 1.02, 1.0), (-1, 0.80, 0.25), (-1, 0.55, 0.0), (0, 0, -0.03), (1, 0.55, 0.0), (1, 0.80, 0.25), (1, 1.02, 1.0), (1, 1.16, 1.0), (1, 1.22, 0.55))]
    rows = [section(i, 0, 0) for i in range(len(path))]
    loft(rows, pad, 0.055, 3)
    back = []
    for i in range(len(path)):
        r = section(i, 0.03, 0.06); back.append([r[0], r[0] + (r[4] - r[2]) * 0.2, r[4] - V((0, 0, 0)), r[5], r[6], r[10] + (r[6] - r[8]) * 0.2, r[10]])
    loft(back, shell, 0.03, 2)
    if stripe:
        for sx in (-1, 1):
            pts = [section(i, 0.008, 0.0)[0 if sx < 0 else 10] for i in range(len(path))]; tube(pts, 0.009, "amber")
    if holes:
        for sx in (-1, 1): p = V(section(9, 0, -0.004)[5]) + X * sx * 0.10; ball(0.05, p, "plastic", (1.2, 0.3, 0.6))
    for sx in (-1, 1): box(0.04, 0.72, 0.03, (sx * 0.20, -0.16, 0.10), None, "steel", 0.006); [box(0.03, 0.04, 0.16, (sx * 0.20, y, 0.19), None, "iron", 0.006) for y in (-0.42, 0.08)]
    moved(s, Matrix.Translation(V(at) - V((0, 0, 0.08))) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Scale(k, 4))


def p_weight_3():
    seat((-0.35, 0.05, 0), 0.17, "carbon", "suede", 0.55, 1, 0.3, True)
    rows = []
    for i in range(6): z = i / 5; rows.append([(x * (1 - 0.18 * z), 0.10 * z - 0.05 * x * x, 0.06 + 0.72 * z) for x in [-0.8 + 1.6 * j / 9 for j in range(10)]])
    s = len(parts); loft(rows, "glass", 0.012, 2); loft([rows[0], [(p[0], p[1], p[2] - 0.05) for p in rows[0]]], "rubber", 0.03, 2); moved(s, Matrix.Translation((0.85, 0.2, 0)) @ Matrix.Rotation(-0.35, 4, "Z") @ Matrix.Rotation(-0.25, 4, "X"))


def p_weight_4():
    rows = []
    for i in range(13):
        v = i / 12; rows.append([(x * (1 - 0.10 * v ** 2), 0, 0) for x in [0]]) if False else rows.append([V((u * (0.78 - 0.06 * v * v), -0.75 + 1.5 * v, 0.14 * math.sin(v * 1.4) + 0.05 * (1 - u ** 2) + 0.035 * math.exp(-((abs(u) - 0.45) / 0.10) ** 2) * min(1, 3 * v + 0.2))) for u in [-1 + 2 * j / 20 for j in range(21)]])
    s = len(parts); loft(rows, "carbon", 0.02, 2); moved(s, Matrix.Translation((-0.1, 0.1, 0.80)) @ Matrix.Rotation(0.35, 4, "Z") @ Matrix.Rotation(1.05, 4, "X"))
    rows = []
    for i in range(8): v = i / 7; rows.append([V((u * 0.62, 0.30 * v * v - 0.02 * u * u, 0.02 + 0.42 * v - 0.12 * v * v)) for u in [-1 + 2 * j / 12 for j in range(13)]])
    s = len(parts); loft(rows, "carbon", 0.02, 2); moved(s, Matrix.Translation((0.55, -0.75, 0)) @ Matrix.Rotation(-0.25, 4, "Z"))


def p_seat(n):
    b, sh, pd, wing, hol = [(0.09, "cloth", "cloth", 0.0, False), (0.15, "plastic", "cloth", 0.0, False), (0.20, "plastic", "suede", 0.25, True), (0.26, "carbon", "suede", 0.7, True)][n - 1]
    seat((0, 0, 0), b, sh, pd, 0.55, 1, wing, hol)


BUILD = {
    "engine_na_1": p_engine_na_1, "engine_na_2": p_engine_na_2, "engine_na_3": p_engine_na_3, "engine_na_4": p_engine_na_4,
    "engine_boost_1": p_engine_boost_1, "engine_boost_2": p_boost_2, "engine_boost_3": p_boost_3, "engine_boost_4": p_boost_4,
    "turbo_kit_1": p_turbo_kit_1, "turbo_kit_2": lambda: (intercooler((0.1, 0.5, 0.30), 1.5, 0.52, 0.16), turbo((0.25, -0.42, 0.42), 0.95, -0.15)),
    "turbo_kit_3": lambda: (turbo((0.4, 0.12, 0.52), 1.2, -0.1), injector_rail((-0.55, -0.30, 0.0), 0.25, 0.85)),
    "turbo_kit_4": lambda: (turbo((-0.45, 0.2, 0.55), 1.25, 0.4), piston_rod((0.42, -0.10, 0.72), 0.95, 0, 0.6), piston_rod((0.85, -0.45, 0.72), 0.95, 0, 0.6)),
    "supercharger": p_supercharger, "lsd": p_lsd, "welded_diff": p_welded_diff, "final_drive": p_final_drive, "gear_set": p_gear_set,
    "suspension_1": p_suspension_1, "suspension_2": p_suspension_2, "suspension_3": p_suspension_3, "suspension_4": p_suspension_4,
    "sway_bars": p_sway_bars, "steering_rack": p_steering_rack,
    "brakes_1": p_brakes_1, "brakes_2": p_brakes_2, "brakes_3": p_brakes_3, "brakes_4": p_brakes_4,
    "tires_1": lambda: p_tires(1), "tires_2": lambda: p_tires(2), "tires_3": lambda: p_tires(3), "tires_4": lambda: p_tires(4),
    "weight_1": p_weight_1, "weight_2": p_weight_2, "weight_3": p_weight_3, "weight_4": p_weight_4,
    "seat_1": lambda: p_seat(1), "seat_2": lambda: p_seat(2), "seat_3": lambda: p_seat(3), "seat_4": lambda: p_seat(4),
}
# camera: degrees round (0 = from the front, + = from the right), degrees up
VIEW = {"supercharger": (-12, 24), "gear_set": (-24, 16), "sway_bars": (-14, 30), "engine_na_2": (-24, 32), "engine_na_1": (-8, 24), "engine_na_4": (-18, 18), "engine_boost_1": (-6, 32), "final_drive": (-10, 14),
        "steering_rack": (-8, 28), "suspension_1": (-8, 16), "weight_1": (-6, 24), "weight_4": (-4, 14), "lsd": (22, 14)}


def light(loc, target, size, power, col=(1, 1, 1), sy=None):
    d = bpy.data.lights.new("a", "AREA"); d.energy = power; d.color = col; d.size = size
    if sy: d.shape = "RECTANGLE"; d.size_y = sy
    o = bpy.data.objects.new("a", d); bpy.context.scene.collection.objects.link(o); o.location = loc
    o.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler()


def gpu():
    if THREADS > 0: return "CPU"
    p = bpy.context.preferences.addons["cycles"].preferences
    for t in ("OPTIX", "CUDA"):
        try:
            p.compute_device_type = t; p.get_devices()
            if any(d.type == t for d in p.devices):
                for d in p.devices: d.use = d.type == t
                return "GPU"
        except Exception: pass
    return "CPU"


def render(name):
    bpy.ops.wm.read_factory_settings(use_empty=True); M.clear(); parts.clear(); materials()
    sc = bpy.context.scene
    BUILD[name]()
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get()
    def corners():
        r = []
        for o in parts:
            e = o.evaluated_get(dg); me = e.to_mesh()
            if me is None: continue
            step = max(1, len(me.vertices) // 400); r += [o.matrix_world @ me.vertices[i].co for i in range(0, len(me.vertices), step)]; e.to_mesh_clear()
        return r
    c = corners(); lo = V([min(p[i] for p in c) for i in range(3)]); hi = V([max(p[i] for p in c) for i in range(3)])
    k = 2.3 / max((hi - lo).length, 1e-3); mw = Matrix.Scale(k, 4) @ Matrix.Translation(-V(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z)))
    for o in bpy.data.objects:
        if o.type in {"MESH", "CURVE"} and o.parent is None: o.matrix_world = mw @ o.matrix_world
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get(); c = corners()
    top = (hi.z - lo.z) * k; mid = V((0, 0, top * 0.48))

    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=30); me = bpy.data.meshes.new("f"); bm.to_mesh(me); fl = bpy.data.objects.new("f", me); sc.collection.objects.link(fl)
    f = mat("floor", (0.012, 0.012, 0.014), 0.0, 0.42); me.materials.append(f)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.021, 0.025, 1)
    light((-2.6, -2.8, 3.4), mid, 2.4, 230, (1, 0.98, 0.95)); light((3.2, 1.6, 2.2), mid, 0.7, 260, (0.86, 0.92, 1), 2.6); light((-2.8, 2.6, 1.6), mid, 0.6, 150, (1, 0.72, 0.38), 2.0); light((0.3, 0.4, 4.2), mid, 2.8, 110)
    light((2.0, -4.0, 0.9), mid, 1.6, 45, (0.9, 0.95, 1))

    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam; cd.lens = 70; cd.sensor_width = 36
    az, el = VIEW.get(name, (-8, 17)); a, e = math.radians(az), math.radians(el)
    d = V((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))); cam.location = mid + d * 6; cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    sc.render.resolution_x, sc.render.resolution_y = 1024, 640; sc.render.resolution_percentage = PCT
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get()
    loc, _ = cam.camera_fit_coords(dg, [q for p in c for q in p]); cam.location = V(loc) + d * 0.55 + V((0, 0, -0.0))

    sc.render.engine = "CYCLES"; sc.cycles.device = gpu(); sc.cycles.samples = SAMPLES; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 6; sc.cycles.use_adaptive_sampling = True
    sc.render.threads_mode = "FIXED"; sc.render.threads = THREADS or 6
    sc.view_settings.view_transform = "Filmic"; sc.view_settings.look = "Medium High Contrast"; sc.view_settings.exposure = 0.35
    sc.render.image_settings.file_format = "JPEG"; sc.render.image_settings.quality = 93
    sc.render.filepath = os.path.join(OUT, name + ".jpg"); bpy.ops.render.render(write_still=True)
    print("PIC", name)


os.makedirs(OUT, exist_ok=True)
for n in BUILD:
    if WANT and n not in WANT: continue
    try: render(n)
    except Exception as ex:
        import traceback; traceback.print_exc(); print("PIC FAILED", n, ex)

# (runs inside Blender for pitkit.py) the pack's meshes, thinned, on the ground, in metres, their pictures' places moved into the one sheet
import bpy, struct, sys, os
from mathutils import Matrix, Vector
a = sys.argv[sys.argv.index('--') + 1:]; work, out, parts = a[0], a[1], a[2:]
KEEP = {'Tire': (900, .62), 'JerryCan': (700, None), 'AirCompressor': (2000, None), 'Cart': (742, None), 'Barell': (760, .88)}   # triangles; and its tallest side in metres, where the pack's is another
blob = b'DPK1' + struct.pack('<i', len(parts))
for p in parts:
    n, u0, v0, k = p.split(':'); u0, v0, k = float(u0), float(v0), float(k)
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=os.path.join(work, n + '.fbx')); o = [x for x in bpy.data.objects if x.type == 'MESH'][0]; me = o.data; me.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
    if n == 'Tire': me.transform(Matrix.Rotation(1.5707963, 4, 'Y'))                                                       # (it lies flat: its axle upright)
    lo = Vector([min(v.co[i] for v in me.vertices) for i in range(3)]); hi = Vector([max(v.co[i] for v in me.vertices) for i in range(3)]); want, size = KEEP[n]; f = size / max(hi - lo) if size else 1.
    me.transform(Matrix.Scale(f, 4) @ Matrix.Translation(-Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z)))); me.calc_loop_triangles(); had = len(me.loop_triangles)
    if had > want * 1.05:
        m = o.modifiers.new('d', 'DECIMATE'); m.ratio = want / had; bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier='d'); me = o.data; me.calc_loop_triangles()
    uv = me.uv_layers[0].data; seen = {}; V = []; I = []; cn = me.corner_normals; low = [9, 9]; top = [-9, -9]; back = 0
    for t in me.loop_triangles:
        c = []
        for li in t.loops:
            w = me.vertices[me.loops[li].vertex_index].co; q = cn[li].vector; q = q.normalized() if q.length > 1e-6 else Vector((0, 0, 1)); e = uv[li].uv; low = [min(low[i], e[i]) for i in (0, 1)]; top = [max(top[i], e[i]) for i in (0, 1)]
            key = (round(w.x, 4), round(w.z, 4), round(w.y, 4), round(q.x, 2), round(q.z, 2), round(q.y, 2), round(u0 + min(max(e[0], 0), 1) * k, 5), round(v0 + min(max(e[1], 0), 1) * k, 5))
            if key not in seen: seen[key] = len(V); V.append(key)
            c.append(seen[key])
        A, B, C = (Vector(V[i][:3]) for i in c); g = (B - A).cross(C - A); m = sum((Vector(V[i][3:6]) for i in c), Vector())
        if g.dot(m) < 0: c = [c[0], c[2], c[1]]; back += 1
        I += c
    dims = [max(v[i] for v in V) - min(v[i] for v in V) for i in range(3)]
    blob += struct.pack('<ii3f', len(V), len(I), *dims) + b''.join(struct.pack('<8f', *v) for v in V) + struct.pack('<%dH' % len(I), *I)
    print('PIT', n, 'triangles', had, '->', len(I) // 3, 'corners', len(V), 'turned', back, 'size %.2f %.2f %.2f' % tuple(dims), 'uv', [round(x, 2) for x in low + top])
open(out, 'wb').write(blob); print('PIT file', len(blob))

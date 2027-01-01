# The EG Civic's running gear out of the delivery (v59 and later) for GearKitBaker: parts at rest in the car's place, and who moves with whom.
#   py civic_gear.py <delivery.glb> <out folder>      writes gear.json, gear.bin, <Sheet>_Color/_Mask/_Normal.png
# The delivery gives every link two named ends (<part>_A, <part>_B); the ends of a front link hang on what carries them, the rear ones are
# named by their place only. Frame: metres, nose to -Z, Y up (the solver turns Z round). A follow of 1 = rides on the knuckle, 0 = on the body,
# between = bolted to a lower arm that far out.
import sys, json, struct, io, os
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
SRC, OUT = sys.argv[1], sys.argv[2]; os.makedirs(OUT, exist_ok=True)
b = open(SRC, 'rb').read(); L = struct.unpack_from('<I', b, 12)[0]; J = json.loads(b[20:20 + L]); O = 28 + L; N = J['nodes']
par = {c: i for i, n in enumerate(N) for c in n.get('children', [])}; idx = {n['name']: i for i, n in enumerate(N)}
T = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}; C = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}

def acc(i):
    a = J['accessors'][i]; v = J['bufferViews'][a['bufferView']]; t = np.dtype(T[a['componentType']]); n = C[a['type']]; o = O + v.get('byteOffset', 0) + a.get('byteOffset', 0); s = v.get('byteStride', 0) or t.itemsize * n
    if s == t.itemsize * n: return np.frombuffer(b, t, a['count'] * n, o).reshape(-1, n).astype(np.float64)
    return np.stack([np.frombuffer(b, t, n, o + k * s) for k in range(a['count'])]).astype(np.float64)
def world(i):
    n = N[i]; M = np.eye(4); x, y, z, w = n.get('rotation', [0, 0, 0, 1])
    R = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]); M[:3, :3] = R * np.array(n.get('scale', [1, 1, 1])); M[:3, 3] = n.get('translation', [0, 0, 0])
    return world(par[i]) @ M if i in par else M
def pt(name): return world(idx[name])[:3, 3]
def image(name, size=None):
    im = next(x for x in J['images'] if x['name'] == name); v = J['bufferViews'][im['bufferView']]; o = O + v.get('byteOffset', 0); return Image.open(io.BytesIO(b[o:o + v['byteLength']]))

# ---- the sheets: the game's mask is occlusion, roughness, metal, 0
FLAT = {'RG_Tank_Ecoat': (0.25, (0.024, 0.023, 0.022), 0.88, 0.04), 'RG_ZincStraps': (0.75, (0.53, 0.54, 0.545), 0.45, 0.43)}     # no sheet of their own: two halves of one small one
SHEET = {'Mechanical finish': 'Gear', 'RG_Underbody_hd': 'Under', 'Brake_EG6': 'Brake', 'RG_Floor_hd': 'Floor', 'RG_Tank_Ecoat': 'Plain', 'RG_ZincStraps': 'Plain'}
def sheets(tag, color, orm, normal):
    color.convert('RGB').save(f'{OUT}/{tag}_Color.png', optimize=True); r, g, m = orm.convert('RGB').split(); Image.merge('RGBA', (r, g, m, Image.new('L', r.size, 0))).save(f'{OUT}/{tag}_Mask.png', optimize=True)
    (normal.convert('RGB') if normal else Image.new('RGB', (16, 16), (128, 128, 255))).save(f'{OUT}/{tag}_Normal.png', optimize=True)
sheets('Gear', image('RG_Modular_Sound_overhaul1_hd'), image('RG_Modular_overhaul1_hd_orm'), image('RG_Modular_overhaul1_hd_normal'))
sheets('Under', image('RG_Underbody_Sound_overhaul1_hd'), image('RG_Underbody_overhaul1_hd_orm'), image('RG_Underbody_overhaul1_hd_normal'))
mr = image('Brake_EG6_MetalRough').convert('RGB').split(); sheets('Brake', image('Brake_EG6_BaseColor'), Image.merge('RGB', (Image.new('L', mr[0].size, 255), mr[1], mr[2])), None)
# The floor pan's UVs all lie on one point of its sheet: laid flat here, along the car, on the cabin strip (left of the top row)
W, H = image('Floor_Surface_overhaul1_hd').size; strip = (W // 2, 0, W, H // 4); sheets('Floor', *[image('Floor_Surface_overhaul1_hd' + x).crop(strip) for x in ('', '_orm', '_normal')])
lin = lambda c: round(255 * (1.055 * c ** (1 / 2.4) - 0.055 if c > 0.0031308 else 12.92 * c)); col = Image.new('RGB', (32, 16)); orm = Image.new('RGB', (32, 16))
for u, c, r, m in FLAT.values():
    x = 0 if u < 0.5 else 16; col.paste(tuple(lin(k) for k in c), (x, 0, x + 16, 16)); orm.paste((255, round(255 * r), round(255 * m)), (x, 0, x + 16, 16))
sheets('Plain', col, orm, None)

# ---- the parts
blob = bytearray(); nodes = []
def part(node, names):      # (a piece keeps its own name: the inspection page lights it by that)
    for name in names:
        by = {}; i = idx[name]; called = name.replace('RG_BrakeCaliper', 'RG_Caliper').replace('RG_BrakeRotor', 'RG_Hub'); M = world(i); R = np.linalg.inv(M[:3, :3]).T
        for p in J['meshes'][N[i]['mesh']]['primitives']:
            a = p['attributes']; mat = J['materials'][p['material']]['name']; v = acc(a['POSITION']) @ M[:3, :3].T + M[:3, 3]; n = acc(a['NORMAL']) @ R.T; n /= np.maximum(np.linalg.norm(n, axis=1), 1e-9)[:, None]; f = acc(p['indices']).astype(int).reshape(-1, 3)
            if np.linalg.det(M[:3, :3]) < 0: f = f[:, ::-1]
            if mat in FLAT: u = np.tile([FLAT[mat][0], 0.5], (len(v), 1))
            elif mat == 'RG_Floor_hd': u = np.stack([(v[:, 2] + 0.94) / 4.40 + 0.01, (v[:, 0] + 0.55) / 1.10 * 0.98 + 0.01], 1)      # 4.40 m along to 1.10 across, as the strip's pixels
            else: u = acc(a['TEXCOORD_0'])
            by.setdefault(SHEET[mat], []).append((v, n, u, f))
        for tag, q in by.items():
            k = 0; F = []
            for v, n, u, f in q: F.append(f + k); k += len(v)
            V, Nn, U, F = np.concatenate([x[0] for x in q]), np.concatenate([x[1] for x in q]), np.concatenate([x[2] for x in q]), np.concatenate(F)
            nodes.append({'node': node, 'name': called, 'sheet': tag, 'at': len(blob), 'verts': len(V), 'tris': len(F)}); blob.extend(V.astype('<f4').tobytes() + Nn.astype('<f4').tobytes() + U.astype('<f4').tobytes() + F.astype('<i4').tobytes())
vec = lambda p: {'x': round(float(p[0]), 5), 'y': round(float(p[1]), 5), 'z': round(float(p[2]), 5)}
COR = ('FL', 'FR', 'RL', 'RR'); links = []; ends = lambda n: (pt(n + '_A'), pt(n + '_B'))
def link(name, corner, a, b, fa=0., fb=0., names=None, **kw):
    links.append(dict(name=name, corner=corner, a=vec(a), b=vec(b), fa=round(float(fa), 4), fb=round(float(fb), 4), **kw)); part(name, names or [name])
have = lambda *n: [x for x in n if x in idx]
for c, k in enumerate(COR):
    front = c < 2
    part('RG_Knuckle_' + k, have('RG_Knuckle_' + k, 'RG_UpperBall_' + k, 'RG_LowerBall_' + k, 'RG_BrakeCaliper_' + k)); part('RG_Hub_' + k, have('RG_Hub_' + k, 'RG_BrakeRotor_' + k))
    la, lb = ends('RG_LowerArm_' + k); foot, top = (pt('RG_StrutBody_' + k + '_A'), pt('RG_StrutBody_' + k + '_B')); t = np.linalg.norm((foot - la)[[0, 2]]) / np.linalg.norm((lb - la)[[0, 2]])
    sa, sb = ends('RG_Spring_' + k); long = np.linalg.norm(top - foot); d = (top - foot) / long; ia, ib = (sa - foot) @ d, (top - sb) @ d
    assert np.linalg.norm(foot + ia * d - sa) < 0.004 and np.linalg.norm(top - ib * d - sb) < 0.004, ('the spring is not on its damper', k)
    link('RG_StrutBody_' + k, c, foot, top, t); link('RG_StrutRod_' + k, c, foot, top, t, atB=True); link('RG_Spring_' + k, c, foot, top, t, insetA=round(float(ia), 5), insetB=round(float(ib), 5), stretch=True)
    for n in have(*[x + k for x in ('RG_UpperArm_', 'RG_UpperArmRear_', 'RG_LowerArm_', 'RG_LowerArmRear_', 'RG_TrailingArm_')]): a, e = ends(n); link(n, c, a, e, 0, 1, stretch=True)
    if front:
        s = k[1]; a, e = ends('RG_TieRod_' + s); link('RG_TieRod_' + s, c, a, e, 0, 1, rackA=True, stretch=True); a, e = ends('RG_RackBoot_' + s); link('RG_RackBoot_' + s, c, a, e, rackB=True, stretch=True)
        a, e = ends('RG_HalfShaft_' + k); link('RG_HalfShaft_' + k, c, a, e, 0, 1, stretch=True, spin=True); link('RG_CVBoot_' + k + '_In', c, a, e, 0, 1, spin=True); link('RG_CVBoot_' + k + '_Out', c, a, e, 0, 1, spin=True, atB=True)
part('RG_RackBar', ['RG_RackBar'])
# the compensator between the body and the trailing arm's front bush stands still with both
STILL = [n for n in ('RG_Rack', 'RG_Subframe_F', 'RG_Exhaust', 'RG_MidPipe', 'RG_Muffler', 'RG_ExhaustMounts', 'RG_PanPressings', 'RG_FeedLines', 'RG_FuelTank', 'RG_TankStraps', 'RG_RearSeats_RL', 'RG_RearSeats_RR', 'RG_ToeLink_RL', 'RG_ToeLink_RR', 'Floor_Cabin', 'WheelWell_Rear_RL', 'WheelWell_Rear_RR')]
part('Still', STILL)
used = set(STILL) | {x for x in idx if any(x == l['name'] for l in links)}; left = [n['name'] for n in N if n['name'].startswith('RG_') and 'mesh' in n and n['name'] not in used and not n['name'].startswith(('RG_Knuckle', 'RG_Hub', 'RG_UpperBall', 'RG_LowerBall', 'RG_Brake', 'RG_RackBar'))]
assert not left, left
assert abs(pt('RG_Knuckle_FL') - pt('RG_Hub_FL')).max() < 1e-3
profile = {'version': 2, 'sockets': [vec(pt('RG_Hub_' + k)) for k in COR], 'drop': 0.085, 'rise': 0.045, 'lockDeg': 38, 'rack': vec(pt('RG_RackBar')), 'links': links}
json.dump({'profile': profile, 'nodes': nodes}, open(f'{OUT}/gear.json', 'w'), indent=1); open(f'{OUT}/gear.bin', 'wb').write(blob)
print('GEAR', len({n['node'] for n in nodes}), 'nodes', len(nodes), 'meshes', sum(n['tris'] for n in nodes), 'triangles', len(links), 'links', len(blob) // 1024, 'KB'); print({n['sheet']: sum(x['tris'] for x in nodes if x['sheet'] == n['sheet']) for n in nodes}); [print(f, os.path.getsize(f'{OUT}/{f}') // 1024, 'KB') for f in sorted(os.listdir(OUT)) if f.endswith('.png')]

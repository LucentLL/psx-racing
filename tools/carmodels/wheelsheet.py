# cars-1206: a delivery whose stock wheels are separate rim + tyre modules with
# their own materials (R34 v15, AE86 v20) -> the game's one-mesh-per-axle wheels
# on ONE dedicated wheel sheet (textures/wheel.png, CarModelBaker's "wheel"
# sheet, the jdm_pickup's path).
#   in : the glb2obj.py OBJ of the assembled car (objects Rim_FL.., Tire_FL..,
#        one `usemtl` per material) + the GLB (material colours and textures)
#   out: the same OBJ with each corner's rim and tyre merged into Wheel_FL..RR,
#        their UVs moved into the wheel sheet, and wheel.png (512x256 RGBA,
#        alpha = the game's material class: 255 reflective, 128 matte).
# Sheet layout (image pixels, row 0 at the top):
#   x 0..255,   y 0..255   the rim's texture (the alloy face), clamped
#   x 256..511, y 0..127   the tyre's texture (U around the tread), when it has one
#   x 256..511, y 128..255 8x8 swatches, one per untextured material (factor colour)
# A textured material's factor multiplies its texture (all 1 in these deliveries).
# Usage: py -I wheelsheet.py <in.obj> <car.glb> <out.obj> <out wheel.png>
import sys, json, struct, io, re
import numpy as np
from PIL import Image

src_obj, glb, out_obj, out_png = sys.argv[1:5]
b = open(glb, 'rb').read()
n = struct.unpack('<I', b[12:16])[0]
j = json.loads(b[20:20 + n])
binoff = 20 + n + 8

def image(idx):
    im = j['images'][idx]
    bv = j['bufferViews'][im['bufferView']]
    raw = b[binoff + bv.get('byteOffset', 0): binoff + bv.get('byteOffset', 0) + bv['byteLength']]
    return Image.open(io.BytesIO(raw)).convert('RGBA')

mats = {}
for m in j['materials']:
    pb = m.get('pbrMetallicRoughness', {})
    bt = pb.get('baseColorTexture')
    tex = j['textures'][bt['index']]['source'] if bt else None
    mats[m['name']] = {'factor': pb.get('baseColorFactor', [1, 1, 1, 1]), 'tex': tex,
                       'rough': pb.get('roughnessFactor', 1.0), 'metal': pb.get('metallicFactor', 1.0)}

lines = open(src_obj, encoding='utf-8').read().split('\n')
vt = [tuple(map(float, l.split()[1:3])) for l in lines if l.startswith('vt ')]
# Blender writes the material names with spaces as underscores? keep both spellings
def mat_of(name):
    if name in mats: return name
    for k in mats:
        if re.sub(r'[^A-Za-z0-9]', '_', k) == name: return k
    raise SystemExit('unknown material ' + name)

objs = []   # (name, [(mtl, [face corner strings])...])
cur = None; mtl = None; head = []; pools = []
for l in lines:
    if l.startswith('o '):
        cur = {'name': l[2:].strip(), 'faces': []}; objs.append(cur)
    elif l.startswith('usemtl '):
        mtl = l[7:].strip()
    elif l.startswith('f '):
        cur['faces'].append((mtl, l.split()[1:]))
    elif l.startswith(('v ', 'vt ', 'vn ')):
        pools.append(l)
    elif l.startswith(('mtllib', '#')):
        head.append(l)

corner = lambda nm: re.match(r'^(Rim|Tire)_(FL|FR|RL|RR)$', nm)
wheel_mats = sorted({mat_of(m) for o in objs if corner(o['name']) for m, _ in o['faces']})
textured = [m for m in wheel_mats if mats[m]['tex'] is not None]
flat = [m for m in wheel_mats if mats[m]['tex'] is None]
tex_ids = sorted({mats[m]['tex'] for m in textured})
if len(tex_ids) > 2: raise SystemExit('more than two wheel textures: %s' % tex_ids)

# which texture is the tyre's (used by a Tire_ object)
tyre_tex = {mats[mat_of(m)]['tex'] for o in objs if o['name'].startswith('Tire_') for m, _ in o['faces']} - {None}
rim_tex = [t for t in tex_ids if t not in tyre_tex]
sheet = np.zeros((256, 512, 4), np.uint8)
regions = {}   # texture id -> (u0, v0, du, dv) in OBJ uv space (v up)
if rim_tex:
    im = image(rim_tex[0]).resize((256, 256), Image.LANCZOS)
    sheet[0:256, 0:256] = np.asarray(im)
    regions[rim_tex[0]] = (0.0, 0.0, 0.5, 1.0)
for t in tyre_tex:
    im = image(t).resize((256, 128), Image.LANCZOS)
    sheet[0:128, 256:512] = np.asarray(im)
    regions[t] = (0.5, 0.5, 0.5, 0.5)
swatch = {}
for i, m in enumerate(flat):
    cx, cy = 256 + 8 * (i % 32), 128 + 8 * (i // 32)
    f = mats[m]['factor']
    lin = np.clip(np.array(f[:3]), 0, 1)
    srgb = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055)
    sheet[cy:cy + 8, cx:cx + 8, :3] = np.round(srgb * 255)
    sheet[cy:cy + 8, cx:cx + 8, 3] = 255
    swatch[m] = ((cx + 4) / 512.0, 1.0 - (cy + 4) / 256.0)
# alpha = material class: rubber (rough > 0.6, no metal) matte, the rest reflective
for m in textured:
    t = mats[m]['tex']
    u0, v0, du, dv = regions[t]
    x0, y0 = int(u0 * 512), int((1 - v0 - dv) * 256)
    # cars-props-1217 r3: the TYRE's texture is rubber whatever its factors say (a delivery with an ORM texture
    # carries factors of 1.0, which read as metal): matte. Other textured materials by their factors.
    a = 128 if (t in tyre_tex or (mats[m]['rough'] > 0.6 and mats[m]['metal'] < 0.1)) else 255
    sheet[y0:y0 + int(dv * 256), x0:x0 + int(du * 512), 3] = a
for m in flat:
    if mats[m]['rough'] > 0.6 and mats[m]['metal'] < 0.1:
        cx, cy = int(swatch[m][0] * 512) - 4, int((1 - swatch[m][1]) * 256) - 4
        sheet[cy:cy + 8, cx:cx + 8, 3] = 128
Image.fromarray(sheet, 'RGBA').save(out_png)

newvt = []
def add_vt(u, v):
    newvt.append('vt %.6f %.6f' % (u, v)); return len(vt) + len(newvt)
out_objs = []
wheels = {}
umin, umax = 9, -9
for o in objs:
    c = corner(o['name'])
    if not c:
        out_objs.append(o); continue
    w = wheels.setdefault(c.group(2), {'name': 'Wheel_' + c.group(2), 'faces': []})
    for m, f in o['faces']:
        mm = mat_of(m)
        fc = []
        for s in f:
            p = s.split('/')
            if mm in swatch:
                p[1] = str(add_vt(*swatch[mm]))
            else:
                u, v = vt[int(p[1]) - 1]
                umin, umax = min(umin, u), max(umax, u)
                u0, v0, du, dv = regions[mats[mm]['tex']]
                p[1] = str(add_vt(u0 + du * min(max(u, 0.0), 1.0), v0 + dv * min(max(v, 0.0), 1.0)))
            fc.append('/'.join(p))
        w['faces'].append((None, fc))
for k in ('FL', 'FR', 'RL', 'RR'):
    if k not in wheels: raise SystemExit('missing corner ' + k)
    out_objs.append(wheels[k])

out = head + pools + newvt
for o in out_objs:
    out.append('o ' + o['name'])
    last = None
    for m, f in o['faces']:
        mm = m if m is not None else 'Wheel'
        if mm != last: out.append('usemtl ' + mm); last = mm
        out.append('f ' + ' '.join(f))
open(out_obj, 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
print('wheel materials: textured %s, flat %s; textures rim %s tyre %s; source U range %.3f..%.3f' % (textured, flat, rim_tex, sorted(tyre_tex), umin, umax))
print('wrote', out_obj, out_png)

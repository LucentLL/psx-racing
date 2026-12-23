"""A WHEEL SHEET FROM A DELIVERY'S STOCK MODULES (12-23). SN95_AtlanticBlue_HD_v26 wears its wheels off the body sheet, and
its door panel lies over the tyre's place there: big blue patches on every tyre. The same wheels stand in the delivery a
second time as Stock/Rim_*.glb and Stock/Tire_*.glb with clean pictures of their own. This writes the game's wheel files from those modules (the same 1,000 triangles a wheel, set on
the old wheels' middle and size to the hundredth of a millimetre; it stops when a module's shape is another one) and lays the
two pictures on one sheet, wheel.png, the way 28 other shells have it (the baker takes it by its name).

  py -I tools/carmodels/stock_wheels.py <converted folder> <delivery>/Stock     e.g. converted/pony_coupe_96_v26

Sheet, 512 x 256, alpha 255 = bright metal, 128 = matte rubber: left half the rim (top) and a rubber swatch, right half the
tyre (its picture is 2:1: drawn at 256 x 128, below it once more plain rubber). Texels in a paint's colour in the pictures
(a blue frame round the tread) become rubber.
"""
import sys, os, json, struct, io, glob
import numpy as np
from PIL import Image

def glb(f):
    b = open(f, 'rb').read(); L = struct.unpack('<I', b[12:16])[0]; j = json.loads(b[20:20 + L]); o = 28 + L
    def acc(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; t = np.dtype({5126: '<f4', 5123: '<u2', 5125: '<u4', 5121: 'u1'}[a['componentType']]); n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
        s = v.get('byteStride') or t.itemsize * n; off = o + v.get('byteOffset', 0) + a.get('byteOffset', 0); return np.stack([np.frombuffer(b, t, n, off + k * s) for k in range(a['count'])])
    p = j['meshes'][0]['primitives'][0]; m = j['materials'][p['material']]; im = j['images'][j['textures'][m['pbrMetallicRoughness']['baseColorTexture']['index']]['source']]; v = j['bufferViews'][im['bufferView']]
    I = acc(p['indices']).reshape(-1, 3); pic = Image.open(io.BytesIO(b[o + v.get('byteOffset', 0):o + v.get('byteOffset', 0) + v['byteLength']])).convert('RGB')
    return acc(p['attributes']['POSITION'])[I].astype(float), acc(p['attributes']['TEXCOORD_0'])[I].astype(float), pic, acc(p['attributes']['NORMAL'])[I].astype(float)

folder, stock = sys.argv[1:3]; PLACE = {'Rim': (0, 0, 256, 128), 'Tire': (256, 0, 256, 128)}; sheet = Image.new('RGBA', (512, 256), (30, 30, 30, 128)); done = False
for ax, name in (('f', 'front'), ('r', 'rear')):
    path = glob.glob(folder + '/*_wheels_%s.obj' % ax)[0]; mtl = os.path.basename(path)[:-4]; old = [l.split() for l in open(path, encoding='utf-8')]
    v = np.array([[float(x) for x in l[1:4]] for l in old if l and l[0] == 'v']); P = v[np.array([[int(c.split('/')[0]) - 1 for c in l[1:]] for l in old if l and l[0] == 'f'])]
    mods = []
    for n in PLACE:
        q, uv, pic, nm = glb(f'{stock}/{n}_{name}.glb'); x, y, w, h = PLACE[n]
        if n == 'Tire':
            a = np.asarray(pic).astype(int); s = a.max(-1) - a.min(-1); hot = (s > 24) & (s > .33 * a.max(-1)); a[hot] = np.median(a[~hot], 0); pic = Image.fromarray(a.astype('u1'))
        if not done: t = pic.resize((w, h), Image.BOX).convert('RGBA'); t.putalpha(255 if n == 'Rim' else 128); sheet.paste(t, (x, y))
        # (the modules' V runs down, an OBJ's up; the half texel keeps a neighbour's colour out)
        u = np.stack([(x + np.clip(uv[..., 0] * w, .5, w - .5)) / 512, 1 - (y + np.clip(uv[..., 1] * h, .5, h - .5)) / 256], -1); mods.append((q, u, nm))
    done = True; Q, UV, N = (np.concatenate([m[i] for m in mods]) for i in range(3)); mid = lambda X: (X.reshape(-1, 3).min(0) + X.reshape(-1, 3).max(0)) / 2
    flip = (np.cross(Q[:, 1] - Q[:, 0], Q[:, 2] - Q[:, 0]) * N.sum(1)).sum(1) < 0; assert flip.mean() < .05, 'the modules are inside out'
    pools = {'v': {}, 'vt': {}, 'vn': {}}; faces = []; worst = 0; put = lambda k, t: pools[k].setdefault(t, len(pools[k]) + 1)
    for side in (1, -1):
        W = P[np.sign(P[..., 0].mean(1)) == side]; assert len(W) == len(Q), f'{path}: {len(W)} triangles, the modules have {len(Q)}'
        half = lambda X: (X.reshape(-1, 3).max(0) - X.reshape(-1, 3).min(0)) / 2; k = half(W) / half(Q); assert np.abs(k - 1).max() < .01, f'{path}: another size, x{k}'
        M = (Q - mid(Q)) * k * [side, 1, 1] + mid(W); worst = max(worst, max(np.sqrt(((M.reshape(-1, 3)[None] - c[:, None]) ** 2).sum(-1)).min(1).max() for c in np.array_split(np.unique(W.reshape(-1, 3), axis=0), 20)))
        for p, t, n in zip(M, UV, N * [side, 1, 1]):
            f = [f"{put('v', '%.6f %.6f %.6f' % tuple(p[c]))}/{put('vt', '%.6f %.6f' % tuple(t[c]))}/{put('vn', '%.4f %.4f %.4f' % tuple(n[c]))}" for c in ((0, 1, 2) if side > 0 else (0, 2, 1))]; faces.append('f ' + ' '.join(f))
    assert worst < .001, f'{path}: a corner of the old wheel is {1000 * worst:.1f} mm from the module'
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(['# PSX Racing car model: the stock rim and tyre modules (tools/carmodels/stock_wheels.py)', f'mtllib {mtl}.mtl'] + [f'{k} {t}' for k in pools for t in pools[k]] + [f'o {mtl}', f'usemtl {mtl}'] + faces) + '\n')
    print(f'{os.path.basename(path)}: {len(faces)} faces, every old corner at most {1000 * worst:.2f} mm from the module')
sheet.save(folder + '/wheel.png'); print(folder + '/wheel.png')

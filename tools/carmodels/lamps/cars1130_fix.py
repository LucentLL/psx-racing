# cars-1130 (2026-11-30): import-side correction to coupe_03's 512 lamp map (Accord_Coupe_HD_v18), after the
# self-test's lamp-map checks (CarLampMapCheck): the delivery's running channel (R) also paints the front
# amber parking / corner lamps, and its lens scatter (A) spills onto faces behind the nose. The game reads
# R/G as the red TAIL lamps (PSX/CarPaint lights them red) and B/A as the headlamps, so:
#   R/G texels on any face outside the rear fifth of the body, or on a face that does not look back -> 0
#   B/A texels on any face outside the front fifth of the body -> 0
# The HD lamp map takes the same corrections from the 512 map (stage_carhd.py).
# usage: py -I cars1130_fix.py <repo>
import os, sys
import numpy as np
from PIL import Image

repo = sys.argv[1]
key = 'coupe_03'
obj = os.path.join(repo, 'Assets', 'PSXRacing', 'Art', 'Car', 'Models', key, key + '.obj')
mask = os.path.join(repo, 'Assets', 'PSXRacing', 'Resources', 'CarLights', key + '_lightmask.png')
V, T, N, faces = [], [], [], []
for line in open(obj, encoding='utf-8'):
    if line.startswith('v '): V.append([float(x) for x in line.split()[1:4]])
    elif line.startswith('vt '): T.append([float(x) for x in line.split()[1:3]])
    elif line.startswith('vn '): N.append([float(x) for x in line.split()[1:4]])
    elif line.startswith('f '):
        idx = [p.split('/') for p in line.split()[1:]]
        for i in range(1, len(idx) - 1):
            faces.append([idx[0], idx[i], idx[i + 1]])
V = np.array(V); T = np.array(T); N = np.array(N) if N else None
im = np.array(Image.open(mask).convert('RGBA')).astype(np.int32)
H, W = im.shape[:2]
zmin, zmax = V[:, 2].min(), V[:, 2].max()
L = zmax - zmin
# which end is the nose: the side where the headlamp (B) texels' faces sit
cover = []   # (texel mask, z centre, normal z)
zsum = []
head = im[..., 2] > 0
for f in faces:
    vi = [int(p[0]) - 1 for p in f]; ti = [int(p[1]) - 1 for p in f]
    z = V[vi, 2].mean()
    if N is not None and len(f[0]) > 2 and f[0][2]:
        nz = N[[int(p[2]) - 1 for p in f], 2].sum()
    else:
        a, b, c = V[vi]; nz = np.cross(b - a, c - a)[2]
    uv = T[ti] * [W, H]; uv[:, 1] = H - uv[:, 1]
    x0, y0 = np.floor(uv.min(0)).astype(int); x1, y1 = np.ceil(uv.max(0)).astype(int)
    x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, W), min(y1, H)
    if x1 <= x0 or y1 <= y0: continue
    ys, xs = np.mgrid[y0:y1, x0:x1] + 0.5
    (ax, ay), (bx, by), (cx, cy) = uv
    d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(d) < 1e-12: continue
    l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / d
    l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / d
    inside = (l1 >= -1e-3) & (l2 >= -1e-3) & (1 - l1 - l2 >= -1e-3)
    if not inside.any(): continue
    cover.append((y0, y1, x0, x1, inside, z, nz))
    if head[y0:y1, x0:x1][inside].any(): zsum.append(z)
fs = np.sign(np.median(zsum) - (zmin + zmax) / 2)   # +1: nose at +z
print('nose at', '+z' if fs > 0 else '-z', 'length', round(L, 3))
badRG = np.zeros((H, W), bool); badBA = np.zeros((H, W), bool)
for y0, y1, x0, x1, inside, z, nz in cover:
    along = (z - zmin) / L if fs > 0 else (zmax - z) / L   # 0 = tail, 1 = nose
    if along > 0.2 or nz * fs >= 0: badRG[y0:y1, x0:x1] |= inside
    if along < 0.8: badBA[y0:y1, x0:x1] |= inside
before = [(im[..., c] > 0).sum() for c in range(4)]
for c, bad in ((0, badRG), (1, badRG), (2, badBA), (3, badBA)):
    im[..., c][bad] = 0
after = [(im[..., c] > 0).sum() for c in range(4)]
Image.fromarray(im.astype(np.uint8), 'RGBA').save(mask)
print('lit texels RGBA before', before, 'after', after)

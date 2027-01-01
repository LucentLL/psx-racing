"""The inside of an opening car is painted or bare metal WITHOUT a clear coat (12-24, Type X v20: the hood's
underside stood in the clear coat's class and mirrored the wood like smoked glass).

  py tools/carmodels/innermatte.py <shell> <converted .obj> [more .obj]   (the bodies lamps down and up)

The inner objects (Hood_Inner, Bay, ...) take their colour from single points of the sheet. For every point that NO
outer face uses (at most 1 cm2 of the closed car may read a trace of it, measured here), the texels that a sample there reads (2 x 2) get the mask's B (unpainted trim: 12 % of a coat's mirror,
CarMatMask.cs). A stays: body colour inside the bay still follows the car's paint. Nothing else of the mask changes.
CarMatMaskBaker.InnerMatte holds the same points (printed at the end), or the next bake of the masks loses them.
With the paint sliders' own mask (<shell>_paintmask.png, tools/carmodels/paintmask.py) run that tool again afterwards."""
import sys, os, math
import numpy as np
from PIL import Image

INNER = ('Hood_Inner', 'Hatch_Inner', 'Trunk_Inner', 'Bay',
         # the Type X of 12-31: frame rails, towers, jambs, crash bars and wheel wells are objects of their own
         'Bumper_F_Inner', 'Bumper_R_Inner', 'Door_L_Inner', 'Door_R_Inner', 'Fender_L_Inner', 'Fender_R_Inner', 'Jamb_L', 'Jamb_R', 'TrunkWell',
         'Crash_F', 'Crash_R', 'Well_L', 'Well_R', 'CoreSide_L', 'CoreSide_R', 'CornerPanel_L', 'CornerPanel_R', 'FrontTie', 'UpperTie',
         'HingePillar_L', 'HingePillar_R', 'LowerRail_L', 'LowerRail_R', 'UpperRail_L', 'UpperRail_R', 'TopMount_FL', 'TopMount_FR')
key, objs = sys.argv[1], sys.argv[2:]
path = os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'PSXRacing', 'Resources', 'CarMatMask', key + '_matmask.png')
m = np.asarray(Image.open(path).convert('RGBA')).copy()
H, W = m.shape[:2]
inner, outer, textured, faces = {}, set(), 0, []
for p in objs:
    vt, V, o = [], [], None
    for l in open(p):
        q = l.split()
        if not q: continue
        if q[0] == 'vt': vt.append((float(q[1]) % 1, float(q[2]) % 1))
        elif q[0] == 'v': V.append(tuple(map(float, q[1:4])))
        elif q[0] == 'o': o = q[1]
        elif q[0] == 'f' and not o.startswith('Wheel'):
            t = [vt[int(x.split('/')[1]) - 1] for x in q[1:4]]
            a = [np.array(V[int(x.split('/')[0]) - 1]) for x in q[1:4]]
            area = np.linalg.norm(np.cross(a[1] - a[0], a[2] - a[0])) / 2 / len(objs)
            if o not in INNER: outer |= set(t); faces.append(([(u * W, (1 - v) * H) for u, v in t], area)); continue
            if len(set(t)) > 1: textured += 1; continue
            inner[t[0]] = inner.get(t[0], 0) + area
rng = np.random.default_rng(1)
pts = np.vstack([np.eye(3), rng.dirichlet((1, 1, 1), 300)])


def seen(x0, y0):
    """cm2 of the outer faces that a sample of the 2 x 2 texels at x0, y0 reaches (two levels of 255 and more)."""
    cm2 = 0.0
    for t, area in faces:
        t = np.array(t)
        if t[:, 0].max() < x0 - 1 or t[:, 0].min() > x0 + 3 or t[:, 1].max() < y0 - 1 or t[:, 1].min() > y0 + 3: continue
        q = pts @ t
        w = np.clip(1.5 - np.abs(q[:, 0] - x0 - 1), 0, 1) * np.clip(1.5 - np.abs(q[:, 1] - y0 - 1), 0, 1)
        cm2 += area * 1e4 * (w > 0.008).mean()
    return cm2


n, points = 0, []
for (u, v), area in sorted(inner.items()):
    x, y = u * W - 0.5, (1 - v) * H - 0.5
    if (u, v) in outer: print('SHARED with an outer face, left alone: uv %.5f %.5f, %.3f m2' % (u, v, area)); continue
    was = m[int(round(y)) % H, int(round(x)) % W].tolist()
    if was[0] or was[1]: print('glass or metal, left alone: uv %.5f %.5f %s' % (u, v, was)); continue
    cm2 = seen(math.floor(x), math.floor(y))
    if cm2 > 1: print('%.1f cm2 of outer faces would read it, left alone: uv %.5f %.5f, %.3f m2 inside' % (cm2, u, v, area)); continue
    points += [math.floor(x), math.floor(y)]
    for yy in (math.floor(y), math.floor(y) + 1):
        for xx in (math.floor(x), math.floor(x) + 1):
            if m[yy % H, xx % W, 2] != 255: m[yy % H, xx % W, 2] = 255; n += 1
    print('uv %.5f %.5f: %.3f m2, class RGBA %s -> B 255 (outer faces %.1f cm2)' % (u, v, area, was, cm2))
Image.fromarray(m, 'RGBA').save(path, optimize=True)
print('%s: %d texels of %d changed; inner faces with a texture of their own: %d' % (os.path.basename(path), n, H * W, textured))
print('CarMatMaskBaker.InnerMatte: { "%s", new[] { %s } }' % (key, ', '.join(map(str, points))))

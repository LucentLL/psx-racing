# align_overview.py - a whole stage in plan over its near height grid: the race road, its start, every real road that meets it.
#   py align_overview.py <pre> <out.png> [--zoom x0,z0,size]
import json, sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__)); root = os.path.join(here, '..', '..', 'Assets', 'PSXRacing')
ART = dict(swa='Swiss226A', gap='Gillespie', mtm='MtMitchell', beech='BeechGap', chimney='ChimneyRock', brp='BRP', swiss='Switzerland', brock='BlowingRock', lure='LakeLure')
pre, out = sys.argv[1:3]; art = os.path.join(root, 'Art', ART[pre])
J = json.load(open(os.path.join(root, 'Resources', pre + '_stage.json'), encoding='utf8')); meta = json.load(open(os.path.join(art, pre + '_dem_meta.json')))
g = meta['near']; H = np.fromfile(os.path.join(art, pre + '_dem_near.bytes'), np.int16).reshape(g['rows'], g['cols']) * 0.1
xyz = np.array(J['xyz']).reshape(-1, 3); side = os.path.join(art, pre + '_side.json'); R = json.load(open(side))['roads'] if os.path.exists(side) else []
x0, x1, z0, z1 = xyz[:, 0].min() - 420, xyz[:, 0].max() + 420, xyz[:, 2].min() - 420, xyz[:, 2].max() + 420
if '--zoom' in sys.argv: a = [float(v) for v in sys.argv[sys.argv.index('--zoom') + 1].split(',')]; x0, x1, z0, z1 = a[0] - a[2] / 2, a[0] + a[2] / 2, a[1] - a[2] / 2, a[1] + a[2] / 2
S = min(2200 / (x1 - x0), 1700 / (z1 - z0)); W, Hh = int((x1 - x0) * S), int((z1 - z0) * S)
px = np.linspace(x0, x1, W); pz = np.linspace(z1, z0, Hh); fx = np.clip((px - g['originX']) / g['cell'], 0, g['cols'] - 1.01); fz = np.clip((pz - g['originZ']) / g['cell'], 0, g['rows'] - 1.01)
c, r = fx.astype(int), fz.astype(int); u, w = (fx - c)[None, :], (fz - r)[:, None]
h = (H[np.ix_(r, c)] * (1 - u) + H[np.ix_(r, c + 1)] * u) * (1 - w) + (H[np.ix_(r + 1, c)] * (1 - u) + H[np.ix_(r + 1, c + 1)] * u) * w
gy, gx = np.gradient(h, 1 / S); sh = np.clip(0.55 + (gx * 0.7 + -gy * -0.7) * 0.55, 0.12, 1)
im = Image.fromarray(np.stack([sh * 150 + 40, sh * 160 + 50, sh * 135 + 40], -1).astype(np.uint8)); d = ImageDraw.Draw(im)
f = ImageFont.truetype('arialbd.ttf', 17); f2 = ImageFont.truetype('arialbd.ttf', 30); P = lambda x, z: ((x - x0) * S, (z1 - z) * S)
pts = [P(a, b) for a, b in xyz[:, [0, 2]]]; pts += [pts[0]] if J.get('loop') else []
for q in R:
    l = [P(q['xz'][i], q['xz'][i + 1]) for i in range(0, len(q['xz']), 2)]; d.line(l, fill=(20, 20, 20), width=max(5, int(q['w'] * S) + 2)); d.line(l, fill=(255, 190, 90) if q['gravel'] else (120, 215, 255), width=max(3, int(q['w'] * S)))
d.line(pts, fill=(20, 20, 20), width=max(8, int(10 * S))); d.line(pts, fill=(255, 235, 60), width=max(5, int(7 * S)))
used = []
for q in sorted(R, key=lambda q: -(len(q['name']) > 0) * q['lenM']):
    nm = q['name'] or q['ref']
    if not nm and not q['lenM'] >= 150: continue
    k = len(q['xz']) // 2 * 2 - 2 if q['st2'] < 0 else (len(q['xz']) // 4) * 2; x, y = P(q['xz'][k], q['xz'][k + 1]); t = nm or q['cls']
    b = d.textbbox((x + 8, y - 10), t, font=f)
    if any(b[0] < v[2] and b[2] > v[0] and b[1] < v[3] and b[3] > v[1] for v in used): continue
    used.append(b); d.rectangle([b[0] - 3, b[1] - 2, b[2] + 3, b[3] + 2], fill=(25, 25, 30)); d.text((x + 8, y - 10), t, font=f, fill=(255, 255, 255))
x, y = pts[0]; d.ellipse([x - 9, y - 9, x + 9, y + 9], fill=(230, 40, 40)); d.text((x + 12, y + 8), 'START', font=f, fill=(255, 80, 80))
d.rectangle([0, 0, W, 46], fill=(20, 20, 24)); d.text((12, 6), f"{J['name'].replace(chr(0x2014), '-')}: yellow = the race road, blue = paved roads that meet it, orange = gravel ({len(R)} roads)", font=f2 if W > 1300 else f, fill=(240, 240, 240))
im.save(out); print(out, im.size)

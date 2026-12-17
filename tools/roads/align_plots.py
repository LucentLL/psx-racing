# align_plots.py - plan pictures of a stage's lines over the lidar ground (ALIGN-1217).
#   py align_plots.py <lines dir> <pre> <out.png> [--at m,m,m] [--size 200] [--old-only]
# Lines: white = the map, red = the old game line, green = the new one. Below each window: steering (curvature) along it.
import json, sys, os, subprocess, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
d, pre, out = sys.argv[1:4]
opt = lambda n, v: sys.argv[sys.argv.index(n) + 1] if n in sys.argv else v
J = json.load(open(os.path.join(d, pre + '_lines.json')))
size = float(opt('--size', '200')); SP = 4
import glob
sf = glob.glob(os.path.join(here, '..', '..', 'Assets', 'PSXRacing', 'Art', '*', pre + '_side.json')); SIDE = json.load(open(sf[0]))['roads'] if sf else []
X = lambda k: np.array([[p['x'], p['z']] for p in J[k]])
M, O, N = X('map'), X('old'), X('neu'); n = len(N)
if '--at' in sys.argv: at = [int(round(float(v) / SP)) for v in opt('--at', '').split(',')]
else:   # the worst: the largest steering swings the new line takes away, far apart
    ko, kn = np.array(J['kOld']), np.array(J['kNew']); m = min(len(ko), len(kn)); dk = np.abs(np.diff(ko[:m])) - np.abs(np.diff(kn[:m]))
    s = np.convolve(dk, np.ones(20), 'same'); at = []
    for _ in range(int(opt('--count', '3'))):
        i = int(np.argmax(s)); at.append(i); s[max(0, i - 60):i + 60] = -9
places = [f'w{i}:{N[i % n][0]:.1f}:{N[i % n][1]:.1f}' for i in at]
tmp = os.path.join(d, 'ras')
subprocess.run(['node', os.path.join(here, 'align_raster.mjs'), pre, tmp, str(size), *places], check=True)
px = 760; font = ImageFont.truetype('arial.ttf', 17); big = ImageFont.truetype('arialbd.ttf', 20)
W = Image.new('RGB', (px * len(at) + 10 * (len(at) - 1), px + 250), (24, 24, 26)); D = ImageDraw.Draw(W)
for q, i in enumerate(at):
    a = np.fromfile(os.path.join(tmp, f'{pre}_w{i}.f32'), np.float32); k = int(math.sqrt(len(a))); a = a.reshape(k, k); st = size / k
    gy, gx = np.gradient(np.nan_to_num(a, nan=np.nanmean(a)), st); sl = np.hypot(gx, gy); sh = (0.5 - 0.5 * (gx * -0.6 + gy * -0.6) / np.sqrt(1 + sl * sl))
    g = np.clip(235 - sl * 330, 40, 235) * 0.75 + np.clip(sh, 0, 1) * 50
    im = Image.fromarray(np.clip(g, 0, 255).astype(np.uint8)).convert('RGB').resize((px, px), Image.BICUBIC); dr = ImageDraw.Draw(im)
    cx, cz = N[i % n]; P = lambda p: ((p[0] - cx + size / 2) / size * px, (size / 2 - (p[1] - cz)) / size * px)
    def line(A, col, w):
        for s in range(i - 120, i + 120):
            if not J['loop'] and (s < 0 or s + 1 >= len(A)): continue
            dr.line([P(A[s % len(A)]), P(A[(s + 1) % len(A)])], fill=col, width=w)
    for q2 in SIDE:
        l = [P((q2['xz'][t], q2['xz'][t + 1])) for t in range(0, len(q2['xz']), 2)]
        if any(0 < x < px and 0 < y < px for x, y in l): dr.line(l, fill=(255, 170, 60) if q2['gravel'] else (70, 170, 255), width=3)
    line(M, (255, 255, 255), 2); line(O, (230, 40, 40), 3); line(N, (30, 200, 60), 3)
    for s in range(i - 120, i + 120, 5):
        if not J['loop'] and not 0 <= s < n: continue
        x, y = P(N[s % n])
        if 0 < x < px and 0 < y < px: dr.ellipse([x - 3, y - 3, x + 3, y + 3], fill=(30, 200, 60)); dr.text((x + 5, y - 8), str(s * SP), fill=(255, 220, 60), font=font) if s % 10 == 0 else None
    x0 = q * (px + 10); W.paste(im, (x0, 0)); D.text((x0 + 8, 8), f'{pre} {i * SP} m, {size:.0f} m across', fill=(20, 20, 160), font=big)
    # steering: curvature
    ya, yb = px + 20, px + 240; mid = (ya + yb) / 2; R = int(size / SP * 0.55)
    D.line([(x0, mid), (x0 + px, mid)], fill=(120, 120, 120))
    kk = max(0.02, max(abs(J['kOld'][s % len(O)]) for s in range(i - R, i + R) if J['loop'] or 0 <= s < len(O)))
    for key, col in (('kMap', (255, 255, 255)), ('kOld', (230, 60, 60)), ('kNew', (40, 210, 70))):
        v = J[key]; pr = None
        for s in range(i - R, i + R):
            if not J['loop'] and not 0 <= s < len(v): pr = None; continue
            p = (x0 + (s - i + R) / (2 * R) * px, mid - v[s % len(v)] / kk * 105)
            if pr: D.line([pr, p], fill=col, width=1 if key == 'kMap' else 3)
            pr = p
    D.text((x0 + 6, px + 4), f'steering (full height = R {1 / kk:.0f} m): red old, green new, white map', fill=(230, 230, 230), font=font)
W.save(out); print(out, [i * SP for i in at])

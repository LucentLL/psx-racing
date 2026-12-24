"""R33 (gtr_97), 12-24: three repairs of the CONVERTED mesh that the engine's pictures asked for. Run once on a fresh conversion
(glb2obj -> wheelsheet); a second run finds nothing to do. No corner moves.
  1. the faces round the tail lamps' outer corner that look more sideways than back wear the SIDE part of the sheet, not the rear
     one: there a texel was drawn up to 55 mm long, the panel line round the lamps came out ragged and the two parts' brightness
     met in a wedge. The line itself and the brightness: stage_carhd_fix.CORNER, whose path this prints.
  2. the narrow strip between the high brake lamp and the boot lid's edge is the lamp's dark frame (it was body paint on nine
     little faces that all look elsewhere: yellow and white splinters over the lens).
  3. the few-millimetre step at the foot of the rear pillars takes the panel's own direction (it lit up as a tick).
  py -I tools/carmodels/r33_corner.py [converted obj] [silver hd sheet]
"""
import os, sys
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); OBJ = sys.argv[1] if len(sys.argv) > 1 else HERE + '/converted/gtr_97_v02/gtr_97_v02.obj'
L = open(OBJ, encoding='utf-8').read().split('\n'); v, t, n = [], [], []; F = []; o = m = ''
for i, l in enumerate(L):
    if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
    elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]]); lt = i
    elif l.startswith('vn '): n.append([float(x) for x in l.split()[1:4]]); ln = i
    elif l.startswith('o '): o = l[2:].strip()
    elif l.startswith('usemtl '): m = l[7:].strip()
    elif l.startswith('f ') and not o.startswith('Wheel_'): F.append((i, [[int(x) - 1 for x in c.split('/')] for c in l.split()[1:]]))
assert all(len(f) == 3 for _, f in F); v, t, n = map(np.array, (v, t, n)); I = np.array([f for _, f in F])
P, T, N = v[I[..., 0]], t[I[..., 1]] * [2048, -1024] + [0, 1024], n[I[..., 2]]; g = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); G = g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-12); C, U = P.mean(1), T.mean(1); X = np.abs(C[:, 0])
newT, newN = {}, {}
# the sheet's flat views, from their own corners
side = (X > .6) & (U[:, 1] < 200) & (U[:, 0] < 1000) & (C[:, 2] > 1.3); a = np.polyfit(P[side][..., 2].ravel(), T[side][..., 0].ravel(), 1); b = np.polyfit(P[side][..., 1].ravel(), T[side][..., 1].ravel(), 1)
rear = (C[:, 0] > .1) & (U[:, 1] > 490) & (U[:, 1] < 600) & (U[:, 0] > 520) & (U[:, 0] < 1020) & (C[:, 2] > 1.9); c = np.polyfit(np.abs(P[rear][..., 0]).ravel(), T[rear][..., 0].ravel(), 1); d = np.polyfit(P[rear][..., 1].ravel(), T[rear][..., 1].ravel(), 1)
off = max(np.abs(np.polyval(k, P[s][..., q]) - T[s][..., w]).max() for k, s, q, w in ((a, side, 2, 0), (b, side, 1, 1), (d, rear, 1, 1))); print('side view', a.round(2), b.round(2), 'rear view', c.round(2), d.round(2), 'worst %.2f px' % off)
r2 = (X > .1) & (U[:, 1] > 490) & (U[:, 1] < 585) & (U[:, 0] > 520) & (U[:, 0] < 1020) & (C[:, 2] > 1.85) & (C[:, 1] > .76)
move = r2 & (np.abs(G[:, 0]) > np.abs(G[:, 2])) & (X > .70)
for i in np.nonzero(move)[0]:
    for k in range(3): newT[i, k] = (np.polyval(a, P[i, k, 2]), np.polyval(b, P[i, k, 1]))
# the lamp's frame: small faces over the lens, looking back and down, between the lens and the lid's edge
lens = (U[:, 0] > 1300) & (U[:, 1] > 570) & (U[:, 1] < 635) & (X < .2) & (C[:, 2] > 2.1) & (C[:, 1] > .9); hi = P[lens][..., 1].max() if lens.any() else 9
frame = (X < .2) & (C[:, 2] > 2.17) & (P[..., 1].min(1) > .995) & (G[:, 1] < -.1) & (G[:, 2] > .8) & (U[:, 1] < 340)
im = np.asarray(Image.open(sys.argv[2] if len(sys.argv) > 2 else HERE + '/converted/gtr_97_v02/gtr_97_silver_512x256.png').convert('RGBA')).astype(int); s4 = 2048 // im.shape[1]
used = {}
for i in np.nonzero(X < .8)[0]:
    q = (int(U[i, 0]) // s4 % im.shape[1], int(U[i, 1]) // s4 % im.shape[0]); e = im[q[1], q[0]]
    if U[i, 1] > 900 and e[:3].max() < 30: used.setdefault((int(U[i, 0]) // 40, int(U[i, 1]) // 40), []).append(i)
dark = max(used.values(), key=len); at = np.median(U[dark], 0); print('dark trim at', at.round(1), im[int(at[1]) // s4, int(at[0]) // s4], len(dark), 'faces wear it')
for i in np.nonzero(frame)[0]:
    for k in range(3): newT[i, k] = tuple(at); newN[i, k] = np.array([0, -.28, .96])
# the step at the pillar's foot
step = (X > .5) & (X < .85) & (C[:, 1] > .96) & (C[:, 1] < 1.14) & (C[:, 2] > 1.25) & (C[:, 2] < 1.62) & (G[:, 2] > .55) & (U[:, 1] < 600) & (np.abs(N - G[:, None]).max((1, 2)) < 2)
big = (X > .45) & (X < .95) & (C[:, 1] > .9) & (C[:, 1] < 1.2) & (C[:, 2] > 1.1) & (C[:, 2] < 1.8) & ~step & (G[:, 1] > .2) & (G[:, 2] < .5); bp, bn = P[big].reshape(-1, 3), N[big].reshape(-1, 3)
for i in np.nonzero(step)[0]:
    for k in range(3): r = np.linalg.norm(bp - P[i, k], axis=1); w = np.exp(-(r / max(r.min() + .002, .004)) ** 2); q = (bn * w[:, None]).sum(0); newN[i, k] = q / np.linalg.norm(q)
print('faces: corner', move.sum(), 'frame', frame.sum(), 'lens', lens.sum(), 'lens top %.3f' % hi, 'step', step.sum())
# the line round the lamps, off the rear view on to the body and down on the side view
hd = np.asarray(Image.open(sys.argv[2]).convert('L')).astype(float) if len(sys.argv) > 2 else None
if hd is not None:
    pts = []
    for y in range(519, 581, 2):
        r = hd[y, 868:930]; k = int(np.argmin(r)); w = np.maximum(170 - r[max(k - 4, 0):k + 5], 0); pts.append((868 + (np.arange(max(k - 4, 0), max(k - 4, 0) + len(w)) * w).sum() / w.sum(), y))
    x, y = (np.array(pts)[:, 0] + .5 - c[1]) / c[0], (np.array(pts)[:, 1] + .5 - d[1]) / d[0]; out = []
    for px, py in zip(x, y):
        z = []
        for i in np.nonzero(r2 & (C[:, 0] > 0))[0]:
            A, B, D = P[i][:, :2]; w = np.linalg.solve(np.array([B - A, D - A]).T + 1e-12 * np.eye(2), np.array([px, py]) - A) if abs(np.cross(B - A, D - A)) > 1e-10 else (9, 9)
            if w[0] > -.02 and w[1] > -.02 and w[0] + w[1] < 1.02: z.append(P[i][0, 2] + w[0] * (P[i][1, 2] - P[i][0, 2]) + w[1] * (P[i][2, 2] - P[i][0, 2]))
        if z: out.append((np.polyval(a, max(z)), np.polyval(b, py)))
    print('line on the side view:', ', '.join('(%.1f, %.1f)' % q for q in out))
if newT or newN:
    tt, nn = [], []
    for (i, k), q in newT.items(): tt.append('vt %.6f %.6f' % (q[0] / 2048, 1 - q[1] / 1024)); I[i, k, 1] = len(t) + len(tt) - 1
    for (i, k), q in newN.items(): nn.append('vn %.6f %.6f %.6f' % tuple(q)); I[i, k, 2] = len(n) + len(nn) - 1
    for j in {i for i, _ in list(newT) + list(newN)}: L[F[j][0]] = 'f ' + ' '.join('/'.join(str(x + 1) for x in q) for q in I[j])
    for at_, add in sorted(((lt, tt), (ln, nn)), key=lambda q: -q[0]): L[at_ + 1:at_ + 1] = add
    if '--write' in sys.argv: open(OBJ, 'w', encoding='utf-8', newline='\n').write('\n'.join(L)); print('written')

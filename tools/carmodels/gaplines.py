"""REAL PANEL GAPS THAT HOLD AT A DISTANCE (1 Jan 2027). A gap of 3 to 4 mm is thinner than a pixel from about 15 ft: the pixel sees the
dark joint or the white skin by chance, and the line breaks into dots that crawl. And the gap's walls are painted white: in the shade the
sun catches one here and there, bright dashes along the sill. The gaps stay as they are; this adds what painted lines did:

  lines   on the skin along both edges of every gap between two panels a soft dark line (about one texel of the 2048 sheet, fading away
          from the gap), in the colour, the occlusion and the roughness: the mips carry it where the gap itself is lost
  walls   in the CLOSED bodies the gap's bright walls and floors wear one dark matt point of the sheet. The open bodies and the
          panels themselves keep their painted edges (a door that stands open shows them)

Run AFTER export_models.mjs, paintmask.py, stage_carhd.py (each of them writes its files anew, without this) and floorcut.py, before the bake:
  py -3 -I tools/carmodels/gaplines.py <shell> <stage dir>
It works on untouched files only: a second run on its own output stops. CrashHard.bytes: crashhard.py afterwards.
"""
import sys, os, json
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE)); PSX = os.path.join(ROOT, 'Assets/PSXRacing')
W, H = 2048, 1024
CARS = {'fastback_96': dict(folder='fastback_96_1231', sheet='fastback_96_white_512x256', panels=('Body', 'Bumper_F', 'Bumper_R', 'BumperShoulders',
        'Door_L', 'Door_R', 'Fender_L', 'Fender_R', 'Hatch', 'Hood', 'Popup_L', 'Popup_R', 'Rocker_L', 'Rocker_R'), skin=(0, 0, 1024, 512))}      # skin: where on the sheet the painted skin lies (the swatches below are shared)
NEAR, FADE, DARK = 0.009, 5.5, 0.80      # two edges this close (m) are one gap; the line fades out over this (mm); how dark at the gap


def read(path):
    v, vt, f, lines = [], [], [], open(path, encoding='utf-8').read().split('\n')
    for i, l in enumerate(lines):
        s = l.split()
        if not s: continue
        if s[0] == 'v': v.append([float(x) for x in s[1:4]])
        elif s[0] == 'vt': vt.append([float(x) for x in s[1:3]])
        elif s[0] == 'f': f.append((i, [[int(y) for y in x.split('/')] for x in s[1:4]]))
    return lines, np.array(v), np.array(vt), [x[0] for x in f], np.array([x[1] for x in f]) - 1


def owners(key, pose, n):
    c = CARS[key]; parts = json.load(open(os.path.join(PSX, 'Art/Car/Models', key, key + '_parts.json'))); cnt, o = {}, None
    for l in open(os.path.join(HERE, 'converted', c['folder'], c['folder'] + ('_up' if pose else '') + '.obj'), encoding='utf-8'):
        if l.startswith('o '): o = l[2:].strip()
        elif l.startswith('f '): cnt[o] = cnt.get(o, 0) + 1
    own = np.concatenate([[x['name']] * cnt[x['name']] for x in parts['objects'] if x['set'] == 'closed'])
    if len(own) != n: raise SystemExit('%s%s: %d faces, its objects have %d' % (key, pose, n, len(own)))
    return own


def openness(P, N, tri, k=40):
    """the share of directions over each face's own side that leave the car (rays against every triangle)"""
    i = np.arange(k) + .5; z = i / k; r = np.sqrt(1 - z * z); a = np.pi * (1 + 5 ** .5) * i; loc = np.stack([r * np.cos(a), r * np.sin(a), z], 1)
    c = tri.mean(1); rad = np.linalg.norm(tri - c[:, None], axis=2).max(1); big = np.where(rad > .25)[0]; tree = cKDTree(c); out = np.zeros(len(P))
    for j, (p, n) in enumerate(zip(P, N)):
        u = np.cross(n, [0, 1, 0] if abs(n[1]) < .9 else [1, 0, 0]); u /= np.linalg.norm(u); D = loc @ np.stack([u, np.cross(n, u), n]); o = p + n * 2e-4
        m = np.array(tree.query_ball_point(p, .5), int); m = np.union1d(m[np.linalg.norm(c[m] - p, axis=1) < .3 + rad[m]], big[np.linalg.norm(c[big] - p, axis=1) < .3 + rad[big]]).astype(int)      # what stands within 30 cm is enough for a gap
        v0 = tri[m, 0]; e1 = tri[m, 1] - v0; e2 = tri[m, 2] - v0; s = o - v0; q = np.cross(s, e1); t2 = (e2 * q).sum(1)
        h = np.cross(D[:, None], e2[None]); det = (e1[None] * h).sum(2); ok = np.abs(det) > 1e-14; f = np.where(ok, 1 / np.where(ok, det, 1), 0)
        a, b, t = f * (s[None] * h).sum(2), f * (D @ q.T), f * t2; out[j] = 1 - (ok & (a >= 0) & (b >= 0) & (a + b <= 1) & (t > 1e-4)).any(1).mean()
    return out


def seams(P, own, panels):
    """(face, corner e) of every skin edge at a gap, with the share of it that has the other panel beside it"""
    key = np.round(P.reshape(-1, 3) * 20000).astype(np.int64); _, w = np.unique(key, axis=0, return_inverse=True); w = w.reshape(-1, 3)
    n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); L = np.linalg.norm(n, axis=1); n = n / np.maximum(L, 1e-12)[:, None]; edges = {}
    for o in panels:
        for f in np.where(own == o)[0]:
            if L[f] < 1e-9: continue
            for e in range(3):
                a, b = w[f, e], w[f, (e + 1) % 3]
                if a != b: edges.setdefault((o, min(a, b), max(a, b)), []).append((f, e))
    sharp = [(o, fs) for (o, _, _), fs in edges.items() if len(fs) == 1 or min(n[x[0]] @ n[y[0]] for x in fs for y in fs) < .77]
    pts, who = [], []
    for o, fs in sharp:
        f, e = fs[0]; a, b = P[f, e], P[f, (e + 1) % 3]; m = max(2, int(np.linalg.norm(b - a) / .004) + 1); pts.append(a + (b - a) * np.linspace(0, 1, m)[:, None]); who += [o] * m
    pts, who = np.concatenate(pts), np.array(who); tree = {o: (cKDTree(pts[who != o]), pts[who != o]) for o in panels}; out, gaps, wall = [], [], set()
    for o, fs in sharp:
        f, e = fs[0]; a, b = P[f, e], P[f, (e + 1) % 3]; m = max(2, int(np.linalg.norm(b - a) / .004) + 1); q = a + (b - a) * np.linspace(0, 1, m)[:, None]
        d, i = tree[o][0].query(q); hit = (d < NEAR) & (d > 4e-4)
        if not hit.any(): continue
        g = tree[o][1][i[hit]] - q[hit]; g = (g / np.linalg.norm(g, axis=1)[:, None]).mean(0); gaps.append(d[hit]); t = np.linspace(0, 1, m)[hit]
        for f, e2 in fs:
            if abs(n[f] @ g) < .6: out.append((f, e2, t.min(), t.max(), fs[0]))      # the skin
            elif n[f] @ g > 0: wall.add(f)      # it looks at the other panel: the gap's wall
    return out, n, np.concatenate(gaps), pts, wall


def main(key, stage):
    c = CARS[key]; base = os.path.join(PSX, 'Art/Car/Models', key, key); lines, v, vt, at, F = read(base + '.obj'); own = owners(key, '', len(F)); P, T = v[F[:, :, 0]], vt[F[:, :, 1]] * [W, H]; T[:, :, 1] = H - T[:, :, 1]
    st = os.path.join(stage, key + '__' + c['sheet'] + '_hd'); note = os.path.join(PSX, 'Art/Car/Models', key, 'textures', c['sheet'] + '.png')
    col, orm = [np.asarray(Image.open(st + x + '.png')).copy() for x in ('', '_orm')]; small = np.asarray(Image.open(note)).copy(); img = Image.open(st + '.png')
    if 'gaplines' in img.info: raise SystemExit('these sheets have the lines already: run stage_carhd.py first')
    mp = os.path.join(PSX, 'Resources/CarMatMask', key + '_paintmask.png'); mm = os.path.join(PSX, 'Resources/CarMatMask', key + '_matmask.png'); mask = np.asarray(Image.open(mp).convert('RGBA')).copy(); mat = np.asarray(Image.open(mm).convert('RGBA')).copy()
    # ---- what of the sheet any body uses
    used = np.zeros((H, W), bool)
    def fill(t, arr, val=True):
        x0, y0 = np.maximum(np.floor(t.min(0)).astype(int) - 1, 0); x1, y1 = np.minimum(np.ceil(t.max(0)).astype(int) + 1, [W, H])
        if x1 <= x0 or y1 <= y0: return
        yy, xx = np.mgrid[y0:y1, x0:x1]; p = np.stack([xx + .5, yy + .5], -1); s = []
        for i in range(3): a, b = t[i], t[(i + 1) % 3]; s.append((b[0] - a[0]) * (p[..., 1] - a[1]) - (b[1] - a[1]) * (p[..., 0] - a[0]))
        s = np.stack(s); arr[y0:y1, x0:x1][(s >= -.7).all(0) | (s <= .7).all(0)] = val
    for f in sorted(os.listdir(os.path.dirname(base))):
        if f.endswith('.obj') and '_wheels' not in f:
            _, _, t2, _, F2 = read(os.path.join(os.path.dirname(base), f)); t2 = t2[F2[:, :, 1]] * [W, H]; t2[:, :, 1] = H - t2[:, :, 1]
            for t in t2: fill(t, used)
    # ---- the lines
    sk, n, gap, pts, wall = seams(P, own, c['panels']); ss = 4; line = np.zeros((H, W), np.float32); island = np.zeros((H, W), bool); mm_len = 0; count = {}
    area = np.abs((T[:, 1, 0] - T[:, 0, 0]) * (T[:, 2, 1] - T[:, 0, 1]) - (T[:, 1, 1] - T[:, 0, 1]) * (T[:, 2, 0] - T[:, 0, 0]))
    for f, e, t0, t1, first in sk:
        m2 = T[f].mean(0); x0, y0, x1, y1 = c['skin']
        if area[f] < 1 or not (x0 <= m2[0] < x1 and y0 <= m2[1] < y1): continue
        a3, b3, c3 = P[f, e], P[f, (e + 1) % 3], P[f, (e + 2) % 3]; a, b, o = T[f, e], T[f, (e + 1) % 3], T[f, (e + 2) % 3]; L3, L2 = np.linalg.norm(b3 - a3), np.linalg.norm(b - a)
        if L2 < 1e-6 or L3 < 1e-6: continue
        if (f, e) != first and np.linalg.norm(P[first[0], first[1]] - a3) > 1e-4: t0, t1 = 1 - t1, 1 - t0      # the edge runs the other way in this face
        h3 = np.linalg.norm(np.cross(b3 - a3, c3 - a3)) / L3; u = (b - a) / L2; nn = np.array([-u[1], u[0]]); h2 = (o - a) @ nn
        if abs(h2) < 1e-6: continue
        if h2 < 0: nn, h2 = -nn, -h2
        mmt = min(1000 * h3 / h2, 12.); p, q = a + (b - a) * t0, a + (b - a) * t1; r = FADE / mmt + 2.5; lo = np.maximum(np.floor(np.minimum(p, q) - r).astype(int), 0); hi = np.minimum(np.ceil(np.maximum(p, q) + r).astype(int), [W, H])
        if (hi <= lo).any(): continue
        ys = (np.arange(lo[1] * ss, hi[1] * ss) + .5) / ss; xs = (np.arange(lo[0] * ss, hi[0] * ss) + .5) / ss; X, Y = np.meshgrid(xs, ys); along = (X - p[0]) * u[0] + (Y - p[1]) * u[1]; into = (X - p[0]) * nn[0] + (Y - p[1]) * nn[1]
        over = np.maximum(0, np.maximum(-along, along - np.linalg.norm(q - p))); d = np.where(into >= 0, np.hypot(into * mmt, over * mmt), np.where((into > -2.2) & (over < 1), 0, 99)); s = np.clip(1 - d / FADE, 0, 1)
        s = s.reshape(hi[1] - lo[1], ss, hi[0] - lo[0], ss).mean((1, 3)); box = line[lo[1]:hi[1], lo[0]:hi[0]]
        cx = (np.stack(np.meshgrid(np.arange(lo[0], hi[0]) + .5, np.arange(lo[1], hi[1]) + .5), -1) - a) @ nn; ok = (cx > -.5) | ~used[lo[1]:hi[1], lo[0]:hi[0]]      # past the edge only where nobody else's picture is
        np.maximum(box, np.where(ok, s, 0), out=box); mm_len += (t1 - t0) * L3; count[str(own[f])] = count.get(str(own[f]), 0) + 1
    paint = mask[..., 3] > 200; x0, y0, x1, y1 = c['skin']; line[y1:] = 0; line[:, x1:] = 0; line = np.where(paint | ~used, line, 0)
    from scipy import ndimage as ndi      # a speck where two parts only touch for a moment is no joint: dirt on the paint
    lab, num = ndi.label(line > .02, np.ones((3, 3))); short = [i + 1 for i, b in enumerate(ndi.find_objects(lab)) if np.hypot(b[0].stop - b[0].start, b[1].stop - b[1].start) < 16]; line[np.isin(lab, short)] = 0; print('  %d pieces, %d specks left out' % (num, len(short)))
    k = 1 - DARK * line; before = col[..., :3].astype(float); after = before * (k ** (1 / 1.6))[..., None]
    col[..., :3] = np.round(after); orm[..., 0] = np.round(orm[..., 0] * (1 - .8 * line)); orm[..., 1] = np.round(np.maximum(orm[..., 1], 255 * line))
    # ---- the dark matt point
    free = ~used & (line < .01); S = 20; ii = np.pad(np.cumsum(np.cumsum(free, 0), 1), ((1, 0), (1, 0))); full = ii[S:, S:] - ii[:-S, S:] - ii[S:, :-S] + ii[:-S, :-S] == S * S; yy, xx = np.where(full); g = (yy % 4 == 0) & (xx % 4 == 0)
    if not g.any(): raise SystemExit('no free place on the sheet'); 
    y, x = yy[g][0], xx[g][0]; col[y:y + S, x:x + S, :3] = 26
    if col.shape[2] == 4: col[y:y + S, x:x + S, 3] = 128
    orm[y:y + S, x:x + S, 0] = 90; orm[y:y + S, x:x + S, 1] = 255; orm[y:y + S, x:x + S, 2] = 0
    for m, z in ((mask, W // mask.shape[1]), (mat, W // mat.shape[1])): m[y // z:(y + S) // z, x // z:(x + S) // z] = (0, 0, 255, 0)
    b0 = before.reshape(256, 4, 512, 4, 3).mean((1, 3)); b1 = col[..., :3].astype(float).reshape(256, 4, 512, 4, 3).mean((1, 3)); ch = np.abs(b1 - b0).max(-1) > .3; small[..., :3][ch] = np.clip(np.round(small[..., :3][ch] * (b1[ch] + .5) / (b0[ch] + .5)), 0, 255); small[y // 4:(y + S) // 4, x // 4:(x + S) // 4, :3] = 26
    print('%s: %d skin edges at a gap, %.1f m of gap edge, gap %.1f / %.1f / %.1f mm (5, 50, 95 %%); dark point at %d, %d' % (key, len(sk), mm_len, *(1000 * np.percentile(gap, [5, 50, 95])), x + S // 2, y + S // 2)); print('  edges per panel', count)
    # ---- the walls, in the closed bodies
    uv = ((x + S / 2) / W, 1 - (y + S / 2) / H); near = cKDTree(pts)
    for pose in ('', '_lampsup'):
        if pose: lines, v, vt, at, F = read(base + pose + '.obj'); own = owners(key, pose, len(F)); P, T = v[F[:, :, 0]], vt[F[:, :, 1]] * [W, H]; T[:, :, 1] = H - T[:, :, 1]; sk, n, _, pts, wall = seams(P, own, c['panels']); near = cKDTree(pts)
        mid = P.mean(1); tx = np.clip(T.mean(1).astype(int), 0, [W - 1, H - 1]); bright = before[tx[:, 1], tx[:, 0]].max(-1) > 90; d = np.minimum(near.query(mid)[0], near.query(P.reshape(-1, 3))[0].reshape(-1, 3).min(1)); nl = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1)
        cand = np.where(bright & (d < .045) & (nl > 1e-10) & np.isin(own, c['panels']))[0]; op = openness(mid[cand], n[cand], P); take = cand[(op < .16) | (np.isin(cand, list(wall)) & (op < .6))]; told = {}
        vi = [i for i, l in enumerate(lines) if l.startswith('vt ')]; lines[vi[-1]] += '\nvt %.6f %.6f' % uv; new = len(vt) + 1
        for f in take:
            s = lines[at[f]].split(); lines[at[f]] = 'f ' + ' '.join('/'.join([p.split('/')[0], str(new)] + p.split('/')[2:]) for p in s[1:]); told[str(own[f])] = told.get(str(own[f]), 0) + 1
        open(base + pose + '.obj', 'w', encoding='utf-8', newline='\n').write('\n'.join(lines)); print('  %-9s %d of %d bright faces near a gap are its walls or floor: dark and matt  %s' % (pose or 'closed', len(take), len(cand), told))
    from PIL import PngImagePlugin
    info = PngImagePlugin.PngInfo(); info.add_text('gaplines', '1'); Image.fromarray(col).save(st + '.png', pnginfo=info); Image.fromarray(orm).save(st + '_orm.png'); Image.fromarray(small).save(note); Image.fromarray(mask).save(mp); Image.fromarray(mat).save(mm)
    Image.fromarray((255 - line * 255).astype(np.uint8)).save(os.path.join(stage, '..', key + '_gaplines_look.png'))


if __name__ == '__main__': main(sys.argv[1], sys.argv[2])

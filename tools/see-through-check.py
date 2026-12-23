# SEE-THROUGH CHECK (owner 12-22: gaps in bumpers no render sheet shows). Run before a build: python tools/see-through-check.py <project>
# exit 1 = a shell has more see-through pixels in some view than tools/see-through-known.txt allows, or a new shell is over the limit.
# The game draws outward faces only (Cull Back). A pixel counts when a face is there but only its BACK looks at the camera: the road
# shows through the car. 24 views round the car at a player's heights, body + clear covers + wheels, both lamp poses, 1000 x 600.
#   python tools/see-through-check.py . coupe_03 sedan_98     only these shells
#   ... --pictures DIR     a picture per failing view: the car grey, the see-through pixels red
#   ... --write            after repairs: lowers the known numbers (never raises one; new shells under the limit are added)
#   ... --accept KEY --why "what one sees, and why it may stay"     takes this shell's numbers as they are. Only after somebody has
#                          LOOKED at its pictures; the reason is written beside the numbers. No reason = refused, and a number over
#                          the limit for new shells that stands in the list without a reason is a fault (nobody raises one quietly)
# The numbers are what the shells have today, not what is right: the list at the end, worst first, is the work left.
import sys, os, glob, math
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image, ImageDraw

W, H = 1000, 600
MIN_BLOB = 12        # px: smaller spots are the edges of neighbouring faces, no gap
SLACK = 40           # px a view may differ from its known number (a re-export rounds corners)
NEW_LIMIT = 250      # px in any one view for a shell that is not in the list: a finger-wide slit half a metre long
# name, yaw (0 = from ahead, 180 = from behind), eye height, distance, height looked at
VIEWS = [('front_low', 0, .28, 5, .45), ('front_eye', 0, .75, 5, .5), ('front_high', 0, 1.6, 5.5, .5), ('fq_L_low', -32, .3, 5, .45),
         ('fq_R_low', 32, .3, 5, .45), ('fq_L', -28, 1.1, 5.3, .5), ('fq_R', 28, 1.1, 5.3, .5), ('side_L', -90, .7, 6, .55),
         ('side_R', 90, .7, 6, .55), ('side_L_low', -75, .35, 5.5, .5), ('side_R_low', 75, .35, 5.5, .5), ('rq_L_low', -148, .3, 5, .45),
         ('rq_R_low', 148, .3, 5, .45), ('rq_L', -150, 1.2, 5.3, .55), ('rq_R', 150, 1.2, 5.3, .55), ('rear_low', 180, .28, 5, .45),
         ('rear_eye', 180, .8, 5, .55), ('chase', 180, 2.0, 6.2, .6), ('top_front', 0, 2.6, 5, .5), ('top_rear', 180, 2.8, 5, .6),
         ('high_fL', -60, 1.5, 5.2, .5), ('high_fR', 60, 1.5, 5.2, .5), ('high_rL', -120, 1.5, 5.2, .5), ('high_rR', 120, 1.5, 5.2, .5)]


def load(path):
    v, f = [], []
    for l in open(path, encoding='utf-8', errors='ignore'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '):
            i = [int(t.split('/')[0]) for t in l.split()[1:]]; i = [k - 1 if k > 0 else len(v) + k for k in i]
            f += [(i[0], i[a], i[a + 1]) for a in range(1, len(i) - 1)]
    return np.array(v, float).reshape(-1, 3)[np.array(f, int).reshape(-1, 3)]


def camera(yaw, h, dist, th):
    a = math.radians(yaw); eye = np.array([math.sin(a) * dist, h, -math.cos(a) * dist]); w = np.array([0, th, 0]) - eye; w /= np.linalg.norm(w)
    r = np.cross(w, [0, 1, 0]); r /= np.linalg.norm(r); return eye, r, np.cross(r, w), w


def look(T, n, view):
    eye, r, u, w = camera(*view[1:]); q = T - eye; z = np.maximum(q @ w, .05); S = W * 1.02
    P = np.stack([W / 2 + S * (q @ r) / z, H / 2 - S * (q @ u) / z], -1); front = (n * (eye - T[:, 0])).sum(1) > 0
    fi, bi = Image.new('L', (W, H), 0), Image.new('L', (W, H), 0); df, db = ImageDraw.Draw(fi), ImageDraw.Draw(bi)
    for p, k in zip(P.reshape(-1, 6).tolist(), front): (df if k else db).polygon(p, fill=255)
    f = np.asarray(fi) > 0; return f, (np.asarray(bi) > 0) & ~f


def big(m):
    """the mask without its spots under MIN_BLOB pixels, and the size of the biggest one"""
    out = np.zeros_like(m); left = set(zip(*[a.tolist() for a in np.nonzero(m)])); most = 0
    while left:
        s = left.pop(); q = [s]; i = 0
        while i < len(q):
            y, x = q[i]; i += 1
            for t in ((y - 1, x - 1), (y - 1, x), (y - 1, x + 1), (y, x - 1), (y, x + 1), (y + 1, x - 1), (y + 1, x), (y + 1, x + 1)):
                if t in left: left.remove(t); q.append(t)
        if len(q) >= MIN_BLOB: a = np.array(q); out[a[:, 0], a[:, 1]] = True; most = max(most, len(q))
    return out, most


def measure(job):
    root, name, pictures = job
    try:
        import ctypes; ctypes.windll.kernel32.SetPriorityClass(ctypes.windll.kernel32.GetCurrentProcess(), 0x4000)   # below normal: he may be playing
    except Exception: pass
    key, up = (name[:-3], True) if name.endswith('+up') else (name, False); d = '%s/%s/%s' % (root, key, key)
    parts = [p for p in (d + ('_lampsup.obj' if up else '.obj'), d + ('_covers_up.obj' if up else '_covers.obj'), d + '_wheels_f.obj', d + '_wheels_r.obj') if os.path.exists(p)]
    T = np.concatenate([load(p) for p in parts]); n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); px = []; most = 0
    for v in VIEWS:
        f, m = look(T, n, v); m, b = big(m); px.append(int(m.sum())); most = max(most, b)
        if pictures and v[0] in pictures[1]:
            im = np.full((H, W, 3), 255, 'u1'); im[f] = 150; im[m] = (230, 0, 0); os.makedirs(pictures[0], exist_ok=True); Image.fromarray(im).save('%s/%s_%s.png' % (pictures[0], name, v[0]))
    return name, px, most


def main():
    a = sys.argv[1:]; opt = lambda o: a[a.index(o) + 1] if o in a else None
    pics, accept = opt('--pictures'), [a[i + 1] for i, x in enumerate(a) if x == '--accept']; write = '--write' in a or bool(accept)
    reason = (opt('--why') or '').replace('#', ' ').strip()
    if accept and len(reason) < 20: print('SEE-THROUGH CHECK FAILED: --accept needs --why "what one sees in the pictures, and why it may stay"'); return 1
    free = [x for i, x in enumerate(a) if not x.startswith('--') and (i == 0 or a[i - 1] not in ('--pictures', '--accept', '--why'))]
    project = free[0] if free else '.'; root = project + '/Assets/PSXRacing/Art/Car/Models'; only = set(free[1:]) | set(accept)
    listed = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'see-through-known.txt'); known = {}; why = {}
    if os.path.exists(listed):
        for l in open(listed):
            if l.startswith('#') or not l.strip(): continue
            k, _, r = l.partition(':'); r, _, w = r.partition('#'); known[k.strip()] = [int(x) for x in r.split()]
            if w.strip(): why[k.strip()] = w.strip()
    keys = sorted(os.path.basename(d) for d in glob.glob(root + '/*') if os.path.exists('%s/%s.obj' % (d, os.path.basename(d))))
    names = [n for k in keys if not only or k in only for n in ([k, k + '+up'] if os.path.exists('%s/%s/%s_lampsup.obj' % (root, k, k)) else [k])]
    if not names: print('SEE-THROUGH CHECK FAILED: no shell found under ' + root); return 1
    bad = {}; got = {}; most = {}
    with ProcessPoolExecutor(max_workers=max(1, min(6, (os.cpu_count() or 4) // 2))) as ex:
        for n, px, b in ex.map(measure, [(root, n, None) for n in names]): got[n] = px; most[n] = b
    for n in names:
        lim = [k + SLACK for k in known[n]] if n in known and len(known[n]) == len(VIEWS) else [NEW_LIMIT] * len(VIEWS)
        over = [(v[0], p, l) for v, p, l in zip(VIEWS, got[n], lim) if p > l]
        if over and n.replace('+up', '') not in accept: bad[n] = over
    mute = [n for n in names if n in known and max(known[n]) > NEW_LIMIT and n not in why and n.replace('+up', '') not in accept]
    for n in sorted(names, key=lambda n: -sum(got[n])): print('%-5s %-24s %6d px see-through in 24 views, biggest gap %5d px%s' % ('FAIL' if n in bad else 'ok', n, sum(got[n]), most[n], '' if n in known else '   (not in the list)'))
    for n in names:
        if n in why: print('allowed  %s, up to %d px in one view: %s' % (n, max(known.get(n, [0])), why[n]))
    for n in mute: print('FAIL  %s: %d px in one view stand in %s without a reason. Look at its pictures, then --accept %s --why "..."' % (n, max(known[n]), os.path.basename(listed), n.replace('+up', '')))
    for n, o in bad.items(): print('FAIL  %s: ' % n + ', '.join('%s %d px (allowed %d)' % x for x in o))
    if pics and bad:
        for n, o in bad.items(): measure((root, n, (pics, {x[0] for x in o})))
        print('pictures in ' + pics)
    gone = [] if only else [k for k in known if k not in got]
    if gone: print('in the list but no such shell: ' + ', '.join(gone))
    if write:
        for n in names:
            if n.replace('+up', '') in accept: known[n] = got[n]; why[n] = reason
            elif n in bad: continue
            else: known[n] = [min(x) for x in zip(known[n], got[n])] if n in known else got[n]
        for k in gone: known.pop(k)
        head = ['# see-through pixels per shell and view (see-through-check.py), in the order of its VIEWS. Written by the tool: --write only lowers, --accept KEY --why "..." raises.',
                '# Behind a #: why this shell may show more than %d px in one view. Without it such a number is a fault.' % NEW_LIMIT]
        open(listed, 'w', newline='\n').write('\n'.join(head + ['%s: %s' % (k, ' '.join(map(str, known[k]))) + ('   # ' + why[k] if k in why else '') for k in sorted(known)]) + '\n')
    out = set(bad) | set(mute)
    print('SEE-THROUGH CHECK %s: %d bodies measured, %d fail' % ('FAILED' if out else 'OK', len(names), len(out))); return 1 if out else 0


if __name__ == '__main__': sys.exit(main())

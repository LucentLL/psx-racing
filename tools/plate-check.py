"""Gate 5: is the number plate whole, and in its place. For every body with a row in Scripts/PlateLamps.Table.cs.

The game mounts one plate, at the back (CarLights.PlacePlate: the face 6 mm off the seat, along its normal). Measured on the
shell's own OBJ in the game's frame (axle middle at z 0, the body lowered with its smaller tyres):
  chase    share of the plate that the car's own bodywork hides from the chase camera (eye 1.75 m up, 2.62 m behind the tail)
  cut      share that the bodywork cuts off seen square on: a plate that sinks into the panel
  gap      how far the plate floats off the panel at its nearest, mm
  proud    how far it stands out of what lies above and below it (a plate on its bracket inside a recess may stand off the floor)
  floor    how far the middle of what lies behind the plate is from it, mm. More than 40 is a fault where the plate could sit at least
           10 mm deeper and still be whole (12-24: the S14's stood at the mouth of its recess, 74 mm off the floor, and passed). Of the
           72 bodies with a row 71 stand at 38 or less; the R32 of '89 stands at 58: any deeper and the lip hides it from the chase camera
  tilt     the panel's slope against the plate, degrees
  over     how far the plate passes the edge of its seat (the field round its middle that runs on without a step), mm: left,
           right, below, above; a fault only where there is room on the other side, so that it could sit inside
  under    how far the plate, or the black holder behind it, hangs below the bumper's lower edge beside it, as the chase camera
           sees it, mm (minus = above it); a fault on a body whose plate sits in a RECESS (panel deeper than the skin left and
           right). An old car's plate on its bracket under a chrome bumper has no recess and hangs as the real one does
and the plate is a US plate, 305 x 152 mm, on every car.
usage: py -I tools/plate-check.py [root] [shell ...]                 exit 1 = a fault
       py -I tools/plate-check.py --place shell[:y[:lean]] ...       put the plate into the middle of its seat (or at height y, m,
                                                                     leaning lean degrees toward the ground) and write the rows into the table
A seat lower than 152 mm is opened first: `plateSeat` in tools/carmodels/export_models.mjs.
"""
import sys, os, re, glob, numpy as np

HIDE, CUT, SIDE, FLOAT = 1.0, .5, 4., 15.            # %, %, mm, mm
OFF, IN = 40., 10.                                   # mm: this far off the floor asks for a reason; the least that counts as deeper
RECESS, UNDER = 8., 3.                               # mm: a recess is this much deeper than the skin on both sides; under the edge
STEP, EYE_Y, EYE_BACK, FACE = .002, 1.75, 2.62, .006

# where the drawn neighbours, not the panel's bend, say where the plate goes: no fault for the bend under it
KEEP = {'fixed_roof_99': 'between the two reversing lamps and on their height; the bumper bends 8 mm away under its lower edge'}

def verts(fn): return np.array([[float(x) for x in l.split()[1:4]] for l in open(fn, encoding='utf-8-sig') if l.startswith('v ')])

def tris(fn):
    v = verts(fn); F = []
    for l in open(fn, encoding='utf-8-sig'):
        if l.startswith('f '):
            t = [int(q.split('/')[0]) - 1 for q in l.split()[1:]]; F += [(t[0], t[i], t[i + 1]) for i in range(1, len(t) - 1)]
    return v[np.array(F)]

def frame(d, k):
    """CarModelBaker: the axle middle on the origin, hubs where tyres at 0.93 put them. Returns (sign of z, y offset, z offset)
    so that car = (s * x, y + dy, s * z + dz) with the car's REAR at +z here (the game's -z)"""
    f, r = verts(d + k + '_wheels_f.obj'), verts(d + k + '_wheels_r.obj'); fz, rz = (f[:, 2].min() + f[:, 2].max()) / 2, (r[:, 2].min() + r[:, 2].max()) / 2
    s = 1. if rz > fz else -1.; h = f[f[:, 0] * s > 0]; lo, hi = h.min(0), h.max(0); tyre = max(hi[1] - lo[1], hi[2] - lo[2]) / 2
    return s, .93 * tyre - (lo[1] + hi[1]) / 2, -s * (fz + rz) / 2

def table(root):
    s = open(root + '/Assets/PSXRacing/Scripts/PlateLamps.Table.cs', encoding='utf-8-sig').read()
    return {m[1]: [float(x.strip().rstrip('f')) for x in m[2].split(',')] for m in re.finditer(r'\{ "([^"]+)", new Vector4\(([^)]*)\)', s)}

def seat(t, k):
    """the plate in this frame: centre of its base, normal, the panel's up, width, height, holder"""
    y, z, ny, nz = t[k]; b = t.get(k + '#b', [0, .305, .152, 0]); h = t.get(k + '#h', [0, 0, 0, 0]); n = np.array([0, ny, -nz]); n /= np.linalg.norm(n)
    return np.array([b[0], y, -z]), n, np.array([0, n[2], -n[1]]), b[1], b[2], h[0], h[1]

def raster(P, W, H, best=-1e9):
    """hindmost value per pixel; P: triangles as (px, py, value), value linear on the screen"""
    Z = np.full((H, W), best)
    for t in P:
        x, y = t[:, 0], t[:, 1]
        if x.max() < 0 or y.max() < 0 or x.min() > W - 1 or y.min() > H - 1: continue
        a0, a1, b0, b1 = max(int(np.ceil(x.min())), 0), min(int(x.max()), W - 1), max(int(np.ceil(y.min())), 0), min(int(y.max()), H - 1); d = (y[1] - y[2]) * (x[0] - x[2]) + (x[2] - x[1]) * (y[0] - y[2])
        if abs(d) < 1e-9 or a1 < a0 or b1 < b0: continue
        X, Y = np.meshgrid(np.arange(a0, a1 + 1), np.arange(b0, b1 + 1)); a = ((y[1] - y[2]) * (X - x[2]) + (x[2] - x[1]) * (Y - y[2])) / d; b = ((y[2] - y[0]) * (X - x[2]) + (x[0] - x[2]) * (Y - y[2])) / d; g = 1 - a - b
        z = a * t[0, 2] + b * t[1, 2] + g * t[2, 2]; s = Z[b0:b1 + 1, a0:a1 + 1]; w = (a >= -1e-6) & (b >= -1e-6) & (g >= -1e-6) & (z > s); s[w] = z[w]
    return Z

def chase(T, p, n, up, w, h, tail):
    """share of the plate hidden from the chase eye, and the picture of it (plate's own rows, top first)"""
    e = np.array([0, EYE_Y, tail + EYE_BACK]); c = p + n * FACE; X = np.array([1., 0, 0])
    G = lambda u, v: c + X * u + up * v
    # everything between the eye and the plate, thrown from the eye onto the plate's plane: (u, v, nearness to the eye)
    N = T[((T - c) @ n).max(1) > .0005]; N = N[(np.abs(N[..., 0] - c[0]).min(1) < .5) & (N[..., 2].max(1) > c[2] - .3)]
    q = N - e; dn = (e - c) @ n; dep = dn - (N - c) @ n; keep = (dep > .05).all(1); q, dep = q[keep], dep[keep]; f = dn / dep
    u = (e[0] + q[..., 0] * f) - c[0]; vv = (e + q * f[..., None] - c) @ up
    W, H = int(round(w / STEP)), int(round(h / STEP)); P = np.stack([(u + w / 2) / STEP - .5, (vv + h / 2) / STEP - .5, f - 1.], 2)
    Z = raster(P, W, H); hid = Z > .0005 / dn
    return hid.mean() * 100, hid[::-1]

def under(T, tail, S):
    """mm the plate or its holder hangs below the lower edge of the skin beside it, seen from the chase eye: that skin is followed down
    from the plate's middle, 1 to 7 cm beside it, until it ends (nothing behind it for 60 cm, or a jump of 20 cm into the underfloor)"""
    p, n, up, w, h, hw, hh = S; has = hw > w + .01 or hh > h + .01; w, h = (max(hw, w + .02), max(hh, h + .02)) if has else (w, h); e = np.array([0, EYE_Y, tail + EYE_BACK])
    V = T[((e - T[:, 0]) * np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])).sum(1) > 0]; V = V[(np.abs(V[..., 0]).min(1) < .5) & (V[..., 2].max(1) > p[2] - .6)]
    c = p + n * FACE; dn = (e - c) @ n; q = V - e; dep = -(q @ n); k = (dep > .05).all(1); q = q[k]; f = dn / dep[k]
    Z = raster(np.stack([(q[..., 0] * f - c[0]) / STEP + 200, ((e + q * f[..., None] - c) @ up) / STEP + 200, f], 2), 401, 401, 0.); D = np.where(Z > 0, dn / np.maximum(Z, 1e-9), np.inf); E = []
    for s in (-1, 1):
        L = []
        for j in 200 + s * (int(w / 2 / STEP) + np.arange(6, 36)):
            i = 200
            if not np.isfinite(D[i, j]): continue
            while i > 0 and D[i - 1, j] - D[i, j] < .2: i -= 1
            L.append((i - 200) * STEP * 1000)
        E.append(np.median(L) if len(L) > 15 else np.nan)
    return np.nan if np.isnan(E).all() else h * 500 + np.nanmax(E)

def recess(D, w, h):
    """is the seat deeper than the skin on both sides of the plate, at its height"""
    a, b = int(w / 2 / STEP), int(h / 4 / STEP); r = slice(100 - b, 101 + b); floor = np.median(D[r, 135:216])
    return min(np.median(D[r, 175 - a - 55:175 - a - 3].max(1)), np.median(D[r, 178 + a:230 + a].max(1))) - floor >= RECESS

def field(T, p, n, up, w, h):
    """distance of the hindmost surface over the seat's plane, seen square on; W x H about the plate, mm"""
    N = T[(np.abs(T[..., 0] - p[0]).min(1) < .4) & (np.abs((T - p) @ up).min(1) < .3) & (np.abs((T - p) @ n).min(1) < .25)]
    q = N - p; W, H = 351, 201; P = np.stack([q[..., 0] / STEP + W // 2, q @ up / STEP + H // 2, (q @ n) * 1000], 2); return raster(P, W, H)

def flat(D, mouth=False):
    """the seat: the field round the plate's middle that runs on without a step (0.6 mm per mm) and stays within 6 mm of the slope
    it has at the middle (where a panel bends away the seat ends, step or not: the '76 hatch)"""
    if mouth: ok = D < FACE * 1000 + .3          # a plate on its bracket: what lies behind its own plane is the opening it stands in
    v = (np.arange(D.shape[0]) - 100.)[:, None]; C = D[80:121, 120:231]; b, a = np.polyfit(np.arange(-20., 21), np.median(C, 1), 1)
    if not mouth: ok = (D > -300) & ((np.abs(D - np.clip(a, -300, 300) - b * v) < 6) | (np.abs(v) < 20));
    gx = (np.abs(np.diff(D, axis=1)) < 1.2) | mouth; gy = (np.abs(np.diff(D, axis=0)) < 1.2) | mouth; m = np.zeros_like(ok); m[97:104, 170:181] = ok[97:104, 170:181]
    while True:
        q = m.copy(); q[:, 1:] |= m[:, :-1] & gx; q[:, :-1] |= m[:, 1:] & gx; q[1:] |= m[:-1] & gy; q[:-1] |= m[1:] & gy; q &= ok
        if (q == m).all(): return m
        m = q

def ends(m):
    """the seat's left, right, lower and upper end from the plate's middle, mm (positive = room that way)"""
    r = np.arange(m.shape[0]) - 100; c = np.arange(m.shape[1]) - 175; H = [r[m[:, x]] for x in range(120, 231, 5) if m[:, x].any()]; V = [c[m[y]] for y in range(80, 121, 4) if m[y].any()]
    if not H or not V: return 0, 0, 0, 0
    return tuple(float(x) * STEP * 1000 for x in (-np.median([v.min() for v in V]), np.median([v.max() for v in V]), -np.median([h.min() for h in H]), np.median([h.max() for h in H])))

def load(d, k, f):
    s, dy, dz = frame(d, k); T = tris(d + f + '.obj') * [s, 1, s] + [0, dy, dz]; return T, T[..., 2].max()

def measure(T, tail, S):
    p, n, up, w, h, hw, hh = S; hid, pic = chase(T, p, n, up, w, h, tail); D = field(T, p, n, up, w, h); a, b = int(round(w / 2 / STEP)), int(round(h / 2 / STEP)); R = D[100 - b:101 + b, 175 - a:176 + a]
    top = R[3:-3, 3:-3].max(); gap = FACE * 1000 - np.percentile(R, 98); m = flat(D, gap > FLOAT); l, r, lo, hi = ends(m); y, x = np.nonzero(m[60:141, 105:246]); z = D[60:141, 105:246][y, x]; tilt = np.degrees(np.arctan(np.polyfit((y - 40) * STEP * 1000, z, 1)[0])) if len(z) > 500 else 0.
    ring = np.concatenate([D[101 + b:131 + b, 175 - a:176 + a].max(0), D[70 - b:100 - b, 175 - a:176 + a].max(0)])     # what stands round it: the 6 cm above and below
    return dict(floor=FACE * 1000 - np.median(R), under=under(T, tail, S), recess=recess(D, w, h), proud=FACE * 1000 - np.median(np.sort(ring)[-len(ring) // 2:]), hid=hid, pic=pic, cut=(R > FACE * 1000 + .3).mean() * 100, D=D, gap=gap, top=top, over=(w * 500 - l, w * 500 - r, h * 500 - lo, h * 500 - hi), room=(l + r, lo + hi), tilt=tilt, m=m, S=S)

def faults(r, k=''):
    p, n, up, w, h, hw, hh = r['S']; o = r['over']; f = []
    if abs(w - .305) > .001 or abs(h - .152) > .001: f.append(f'plate {w*1000:.0f} x {h*1000:.0f}, not 305 x 152')
    if r['hid'] > HIDE: f.append(f"{r['hid']:.0f} % hidden from the chase camera")
    if r['cut'] > CUT: f.append(f"{r['cut']:.0f} % sunk into the panel")
    if r['cut'] <= CUT and r['top'] > FACE * 1000: f.append(f"the panel comes through the plate by {r['top'] - FACE * 1000:.1f} mm")
    for i, j, nm in ((0, 1, 'left'), (1, 0, 'right'), (2, 3, 'below'), (3, 2, 'above')):
        if k not in KEEP and o[i] > SIDE and -o[j] >= o[i] - SIDE: f.append(f'{o[i]:.0f} mm over the edge {nm}, {-o[j]:.0f} mm free on the other side')
    if r['recess'] and r['under'] > UNDER: f.append(f"hangs {r['under']:.0f} mm below the bumper's lower edge although the bumper has a recess for it")
    if r['gap'] > FLOAT and r['proud'] > 2: f.append(f"floats {r['gap']:.0f} mm off the panel and stands {r['proud']:.0f} mm out of what is round it")
    return f

def deeper(T, tail, S, floor):
    """the deepest place, IN mm or more nearer to the floor and at most 30 mm higher or lower, where the plate is still whole: (mm in, mm up)"""
    p, n, up = S[:3]
    for back in np.arange(5 * ((floor - FACE * 1000) // 5), IN - 1, -5):
        for dy in sorted(range(-30, 31, 3), key=abs):
            q = measure(T, tail, (p - n * back / 1000 + up * dy / 1000, *S[1:]))
            if q['hid'] <= HIDE and not faults(q): return back, dy
    return None

def place(T, tail, S, y=None, lean=None):
    """the plate back into the middle of its seat, on the seat's own slope, and out just as far as the chase camera needs"""
    p, n, up, w, h, hw, hh = S; w, h = .305, .152
    if y is not None: p = p + up * (y - p[1]) / up[1]
    for _ in range(3):
        D = field(T, p, n, up, w, h); m = flat(D); l, r, lo, hi = ends(m); yy, xx = np.nonzero(m); q = (np.abs(xx - 175) < 77) & (np.abs(yy - 100) < 100); z = D[yy, xx][q]; v = (yy[q] - 100) * STEP * 1000
        for _ in range(6): b, a = np.polyfit(v, z, 1); e = np.abs(z - a - b * v); g = e <= max(2., np.percentile(e, 90)); v, z = v[g], z[g]
        mid = (hi - lo) / 2 if y is None and lo + hi < 240 else 0.; b = np.clip(b, -.4, .4); p = p + (up * mid + n * (a + b * mid) + np.array([1., 0, 0]) * ((r - l) / 2 if abs(r - l) < 14 else 0.)) / 1000; n = n - b * up; n /= np.linalg.norm(n); up = np.array([0, n[2], -n[1]])
    if lean is not None: n = np.array([0, -np.sin(np.radians(lean)), np.cos(np.radians(lean))]); up = np.array([0, n[2], -n[1]])
    a, b = int(w / 2 / STEP) - 1, int(h / 2 / STEP) - 1; R = field(T, p, n, up, w, h)[100 - b:101 + b, 175 - a:176 + a]; L = max(0., np.percentile(R, 99.7) - 5.5)
    for i in range(60):
        S = (p + n * (min(L, 14.) + i * 2) / 1000, n, up, w, h, hw, hh); q = measure(T, tail, S)
        if q['hid'] <= .5 and q['cut'] == 0 and q['top'] < 5: break
    return S, q, min(L, 14.) + i * 2

def row(k, S):
    p, n, up, w, h, hw, hh = S; o = [f'            {{ "{k}", new Vector4({p[1]:.3f}f, {-p[2]:.3f}f, {n[1]:.3f}f, {-n[2]:.3f}f) }},', f'            {{ "{k}#b", new Vector4({p[0]:.3f}f, {w:.3f}f, {h:.3f}f, 0f) }},']
    return o + ([f'            {{ "{k}#h", new Vector4({hw:.3f}f, {hh:.3f}f, 0f, 0f) }},'] if hw else [])

if __name__ == '__main__':
    arg = sys.argv[1:]; root = arg.pop(0) if arg and os.path.isdir(arg[0]) else os.path.dirname(os.path.dirname(os.path.abspath(__file__))); D = root + '/Assets/PSXRacing/Art/Car/Models/'; t = table(root); bad = N = 0; none = []
    if arg[:1] == ['--place']:
        fn = root + '/Assets/PSXRacing/Scripts/PlateLamps.Table.cs'; src = open(fn, encoding='utf-8-sig', newline='').read(); nl = '\r\n' if '\r\n' in src else '\n'; L = src.split(nl)
        for a in arg[1:]:
            k, *o = a.split(':'); o = [float(x) if x else None for x in o] + [None, None]; S0 = seat(t, k); S, q, lift = place(*load(D + k + '/', k, k), S0, o[0], o[1]); at = [i for i, x in enumerate(L) if re.search(r'"%s(#b|#h)?"' % re.escape(k), x)]
            L[at[0]:at[-1] + 1] = row(k, S); print(f"{k:19s} y {S0[0][1]:.3f} -> {S[0][1]:.3f}  out {(S[0][2]-S0[0][2])*1000:4.0f} mm  lean {np.degrees(np.arcsin(-S0[1][1])):4.0f} -> {np.degrees(np.arcsin(-S[1][1])):4.0f}  off the floor {lift:3.0f}   hidden {q['hid']:.1f}%  {'; '.join(faults(q, k)) or 'ok'}")
        open(fn, 'w', encoding='utf-8', newline='').write(nl.join(L)); sys.exit()
    for d in sorted(glob.glob(D + '*/')):
        k = os.path.basename(os.path.dirname(d))
        if arg and k not in arg: continue
        for f in (k, k + '_lampsup'):
            if not os.path.exists(d + f + '.obj'): continue
            N += 1
            if k not in t: none.append(k); continue
            r = measure(*load(d, k, f), seat(t, k)); F = faults(r, k); at = deeper(*load(d, k, f), seat(t, k), r['floor']) if r['floor'] > OFF else None
            if at: F.append(f"stands {r['floor']:.0f} mm off its floor; whole {at[0]:.0f} mm deeper too ({at[1]:+d} mm in height)")
            bad += bool(F)
            print(f"{'FAIL ' if F else 'ok   '} {f:25s} chase {r['hid']:4.1f}%  cut {r['cut']:4.1f}%  gap {r['gap']:5.1f}  floor {r['floor']:3.0f}  tilt {r['tilt']:5.1f}  under {r['under']:4.0f}{' recess' if r['recess'] else '       '}  seat {r['room'][0]:4.0f} x {r['room'][1]:4.0f}  over l r b a " + ' '.join('%4.0f' % x for x in r['over']) + ('   ' + '; '.join(F) if F else ''))
    print(f"PLATE CHECK {'FAILED' if bad else 'OK'}: {N} bodies, {bad} with a plate that is not whole or not in its place; no row: {none}"); sys.exit(1 if bad else 0)

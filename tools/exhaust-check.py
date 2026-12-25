"""NO TAILPIPE HANGS FREE UNDER A CAR (12-23): gate 4, beside see-through, mirror-fit and wheel-paint.

The chase camera looks at the tail all day: twin pipes a hand's breadth under the bumper, with road round them, are seen at
once (Supra 3.0GT Turbo '88 in PC137). For every tailpipe of every body, seen from straight behind:
  free   the air between the top of its mouth and the lower edge of the bodywork over it, as a camera sees it that looks down
         by LOOK degrees (a mouth further in stands higher in that picture); 0 or less = the mouth meets the edge
  foot   how far the lowest point of the mouth lies under that edge
  out    how far the mouth ends behind (+) or before (-) the bumper's face over it

  py -I tools/exhaust-check.py [project] [shell ...]      exit 1 = free over LIMIT, or a mouth more than OUT behind the bumper
"""
import sys, os, glob
import numpy as np

STEP, LOOK, LIMIT, OUT = .002, 5., 12., 75.            # metres a pixel; degrees; millimetres
X0, Y0, W, H = -.95, .05, 950, 375                     # the picture: 1.90 m across, 0.05 .. 0.80 m over the road
# where the pipe is one mesh with the floor: {shell: (|x| from, to, height from, to, z from, to, side)}; it is cut out there
WELDED = {'liftback_95': (.27, .50, .15, .3185, 1.625, 2.2, 1), 'gt_liftback_97': (.40, .72, .10, .33, 1.9, 2.3, -1)}

# A bumper with a cut-out for its pipes, as the real car has it: there the air over the pipe is MEASURED on a reference and held
# from both sides, {shell: (free in mm, tolerance, what it was measured on)}. No free pass: out of that band the shell fails like
# any other, and LIMIT stays what it is for everybody else.
#   gtr_97 (12-24): the owner's reference model of the 1997 V-Spec, by this gate's own measure 56 and 52 mm (straight up 50 to 52);
#   his R33_HD_v10 has 46 and 42. Lifted to our 12 mm the pipes were pushed up into the cut-out.
MEASURED = {'gtr_97': (50., 10., "his reference model of the 1997 V-Spec: 56 and 52")}

def load(p):
    v, F = [], []
    for l in open(p, encoding='utf-8'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '):
            t = [int(q.split('/')[0]) - 1 for q in l.split()[1:]]; F += [(t[0], t[i], t[i + 1]) for i in range(1, len(t) - 1)]
    return np.array(v)[np.array(F)]

def pieces(T):
    _, ix = np.unique(T.reshape(-1, 3).round(4), axis=0, return_inverse=True); I = ix.reshape(-1, 3); par = np.arange(ix.max() + 1)
    def f(a):
        while par[a] != a: par[a] = par[par[a]]; a = par[a]
        return a
    for a, b, c in I: r = f(a); par[f(b)] = r; par[f(c)] = r
    return np.array([f(a) for a in I[:, 0]])

def exhaust(k, T):
    """the faces of the exhaust: small parts that hang low in the last half metre and are longer than a badge is deep, and
    the flat discs in their mouths"""
    own = np.zeros(len(T), bool); back = T[..., 2].max(); 
    if k in WELDED:
        b = WELDED[k]; a = T[..., 0] * b[6]; own = ((a > b[0]) & (a < b[1]) & (T[..., 1] > b[2]) & (T[..., 1] < b[3]) & (T[..., 2] > b[4]) & (T[..., 2] < b[5])).all(1); return own
    r = pieces(T); box = []; flat = []
    for p in np.unique(r):
        q = r == p; t = T[q].reshape(-1, 3); lo, hi = t.min(0), t.max(0)
        if hi[1] > .52 or hi[2] < back - .45 or lo[1] < .06 or hi[1] - lo[1] > .32 or hi[0] - lo[0] > 1.3: continue   # (over 1.3 m across: a bumper)
        if hi[2] - lo[2] > .05 and q.sum() >= 10: own |= q; box.append((lo, hi))
        elif hi[0] - lo[0] < .2: flat.append((lo, hi, q))
    for lo, hi, q in flat:
        if any((lo > l - .01)[:2].all() and (hi < h + .01)[:2].all() and hi[2] < h[2] + .02 for l, h in box): own |= q
    return own

def behind(T):
    """depth of the hindmost surface that faces backwards, per pixel (-9 = nothing)"""
    T = T[np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])[:, 2] > 0]; Z = np.full((H, W), -9.)
    for t in T:
        px = (t[:, 0] - X0) / STEP; py = (t[:, 1] - Y0) / STEP; a0, a1 = max(int(px.min()), 0), min(int(px.max()) + 1, W - 1); b0, b1 = max(int(py.min()), 0), min(int(py.max()) + 1, H - 1)
        d = (py[1] - py[2]) * (px[0] - px[2]) + (px[2] - px[1]) * (py[0] - py[2])
        if abs(d) < 1e-9 or a1 < a0 or b1 < b0: continue
        x, y = np.meshgrid(np.arange(a0, a1 + 1), np.arange(b0, b1 + 1)); a = ((py[1] - py[2]) * (x - px[2]) + (px[2] - px[1]) * (y - py[2])) / d; b = ((py[2] - py[0]) * (x - px[2]) + (px[0] - px[2]) * (y - py[2])) / d; g = 1 - a - b
        z = a * t[0, 2] + b * t[1, 2] + g * t[2, 2]; s = Z[b0:b1 + 1, a0:a1 + 1]; w = (a >= -1e-3) & (b >= -1e-3) & (g >= -1e-3) & (z > s); s[w] = z[w]
    return Z

def pipes(k, T):
    own = exhaust(k, T); out = []
    if not own.any(): return out
    back = T[..., 2].max(); ZB, ZP = behind(T[~own]), behind(T[own]); v = (ZP > back - .42) & (ZP > ZB); col = np.where(v, ZP, -9).max(0); cols = np.nonzero(col > -9)[0]
    if not len(cols): return out
    for g in np.split(cols, np.nonzero(np.diff(cols) > 4)[0] + 1):
        tip = g[col[g] > col[g].max() - .03]
        for t in np.split(tip, np.nonzero(np.diff(tip) > 4)[0] + 1):
            if not .02 <= len(t) * STEP <= .23: continue
            z = col[t].max(); m = np.nonzero((v[:, t] & (ZP[:, t] > z - .03)).any(1))[0]; top, foot = m.max(), m.min()
            f = np.median(ZB[top:top + 60, t].max(0)); o = z - f; mid = (top + foot) / 2; far = min(f, z) - .12
            # the lowest bodywork that a camera sees round the mouth, looking down by LOOK: what lies further in stands higher in the picture
            def low(C):
                q = [np.nonzero(ZB[:, c] > far)[0] for c in C if 0 <= c < W]
                return [(i + np.maximum(0, z - ZB[i, c]) * np.tan(np.radians(LOOK)) / STEP).min() for c, i in zip([c for c in C if 0 <= c < W], q) if len(i)]
            e = low([*range(t[0] - 20, t[0] - 7), *range(t[-1] + 8, t[-1] + 21), *t])
            if not e: continue
            ed = np.median(e)
            if mid > ed: continue                                                             # above the edge: a lamp, an overrider
            # the bodywork reaches down on both sides, each side measured at its own depth (a corner curves away): a pipe in its cut-out
            side = lambda C: [np.nonzero(ZB[:, c] > ZB[:, c].max() - .2)[0][0] for c in C if 0 <= c < W and ZB[:, c].max() > f - .35]
            if all(len(q) and np.median(q) < mid + 2 for q in (side(range(t[0] - 45, t[0] - 10)), side(range(t[-1] + 11, t[-1] + 46)))): ed = min(ed, top)
            out.append((t.mean() * STEP + X0, (ed - top) * STEP * 1000, (ed - foot) * STEP * 1000, o * 1000, (top + foot) / 2 * STEP + Y0))
    return out

if __name__ == '__main__':
    arg = sys.argv[1:]; root = arg.pop(0) if arg and os.path.isdir(arg[0]) else os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    D = root + '/Assets/PSXRacing/Art/Car/Models/'; bad = n = none = 0
    for d in sorted(glob.glob(D + '*/')):
        k = os.path.basename(os.path.dirname(d))
        if arg and k not in arg: continue
        for f in (k, k + '_lampsup'):
            if not os.path.exists(d + f + '.obj'): continue
            P = pipes(k, load(d + f + '.obj')); n += 1; none += not P
            m = MEASURED.get(k); fail = any((abs(p[1] - m[0]) > m[1] if m else p[1] > LIMIT) or p[3] > OUT for p in P) or bool(m and not P); bad += fail
            print(f"{'FAIL ' if fail else 'ok   '} {f:26s} " + (' | '.join('x %+.2f: free %3.0f, foot %3.0f, out %4.0f, middle %.3f' % p for p in P) or 'no tailpipe seen from behind') + (f'   (measured target: free {m[0]:.0f} +- {m[1]:.0f}, {m[2]})' if m else ''))
    print(f"EXHAUST CHECK {'FAILED' if bad else 'OK'}: {n} bodies measured, {bad} with a tailpipe that hangs free by more than {LIMIT:.0f} mm (or off its measured target: {', '.join(MEASURED)}) or stands out by more than {OUT:.0f}; {none} show none"); sys.exit(1 if bad else 0)

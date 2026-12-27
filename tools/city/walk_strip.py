# THE PLANTING STRIP (12-26): how far behind the curb each sidewalk lies, and how wide it is, evened out along each stretch.
#
#   py -3 tools\city\walk_strip.py <county_walks.bytes> <charlotte_walkplan.bytes> <charlotte_city.bytes> <out charlotte_walkstrip.bytes> [folder of the paint traces, zones.json beside them]
#
# county_walks.bytes (tools/city/county_pavement.py --walks, reopened_walks.py) has the surveyed strip between the pavement edge and the walk every
# 10 m; the walk plan (walk_plan.py) drops it. That file is the county's data and stays outside the repo; this writes the walk builder's decisions.
#
# The rule, per side of a street and along the street as long as it keeps its name (over the map's cuts between its pieces):
#   a strip under 3 ft, or none in the survey, is no strip: the walk lies at the curb;
#   samples at a junction (NEAR_M, or half the crossing street and CURVE_M) are not read, nor a paved corner (over WIDE_M wide): the corner's curve
#   bends the pavement's edge away. They take the stretch's value;
#   a stretch at the curb of one sample, or one with a strip of under three, goes with its neighbors;
#   within a stretch strip and walk keep one width until the survey's running median (7 samples) has left it by more than the tolerance: every step
#   along the street stands for a step in the survey, not for its wobble from sample to sample.
#   a corner the survey has paved from the curb to the walk's back (its last sample before the junction: no strip, and at least three quarters of strip and walk wide) is told.
# File "PWST" v2, little-endian: char[4] "PWST"; int32 1; int32 nEdges (the map's, in order); per edge uint16 n, float32 s0 (the walk plan's),
# then n x (uint8 strip L, strip R, walk L, walk R) in decimeters; walk 0: nothing said here; uint8 paved corners
# (1 at the A end on the left, 2 at A right, 4 at B left, 8 at B right). L = left of travel from the edge's A end.
import os, struct, sys
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp

MIN_M, NEAR_M, CURVE_M, WIDE_M, CARRY_M, MAX_M, TOL_S, TOL_W = 0.9, 14.0, 10.0, 4.0, 90.0, 5.0, 0.45, 0.25


def read_walks(path):
    b = open(path, 'rb').read(); m, v, ne = struct.unpack_from('<4sii', b, 0)
    if m != b'PCWK' or v != 1: raise SystemExit('not PCWK v1: ' + path)
    p, out = 12, []; dt = np.dtype([('d', 'u1'), ('v', '<u2', 6)])
    for _ in range(ne):
        n, s0, st = struct.unpack_from('<Hff', b, p); p += 10; out.append((n, s0, np.frombuffer(b, dt, n, p))); p += 13 * n
    return out


def read_plan(path):
    b = open(path, 'rb').read(); m, v, ne = struct.unpack_from('<4sii', b, 0)
    if m != b'PWPL' or v != 1: raise SystemExit('not PWPL v1: ' + path)
    p, out = 12, []
    for _ in range(ne):
        n, s0 = struct.unpack_from('<Hf', b, p); p += 10; out.append((n, s0, np.frombuffer(b, np.uint8, 2 * n, p).reshape(-1, 2))); p += 2 * n
    return out


def chains(edges, node_edges):
    """Streets followed through their nodes: lists of (edge, forwards)."""
    def ends(e):
        P = e['pts']; a, b = P[1] - P[0], P[-2] - P[-1]; return {0: a / max(1e-9, np.hypot(*a)), 1: b / max(1e-9, np.hypot(*b))}
    D = [ends(e) if len(e['pts']) > 1 else None for e in edges]; mate = {}
    for n, es in enumerate(node_edges):
        arms = []
        for i in es:
            e = edges[i]
            if D[i] is None or e['a'] == e['b'] or e['link'] or not e['name']: continue
            arms.append((i, 0 if e['a'] == n else 1))
        cand = []
        for x in range(len(arms)):
            for y in range(x + 1, len(arms)):
                (i, si), (j, sj) = arms[x], arms[y]; a, b = edges[i], edges[j]
                if a['name'] != b['name'] or a['oneway'] != b['oneway'] or (a['oneway'] and si == sj): continue
                d = float(np.dot(D[i][si], D[j][sj]))
                if d < -0.7: cand.append((d, arms[x], arms[y]))
        used = set()
        for d, x, y in sorted(cand):
            if x in used or y in used: continue
            used |= {x, y}; mate[x] = y; mate[y] = x
    seen, out = set(), []
    for i in range(len(edges)):
        if i in seen: continue
        cur, end, loop = i, 0, set()
        while (cur, end) in mate and cur not in loop: loop.add(cur); j, sj = mate[(cur, end)]; cur, end = j, 1 - sj   # back to the street's start
        ch = []
        while cur not in seen:
            seen.add(cur); ch.append((cur, end == 0)); far = (cur, 1 - end)
            if far not in mate: break
            cur, end = mate[far]
        out.append(ch)
    return out


def even(v, tol):
    """One value as long as the running median stays within tol of it."""
    n = len(v); med = np.median(np.lib.stride_tricks.sliding_window_view(np.pad(v, 3, mode='edge'), 7), axis=1); out = np.empty(n); a = 0
    if np.ptp(med) <= 2 * tol: return np.full(n, np.median(v))
    while a < n:
        lo = hi = med[a]; b = a + 1
        while b < n and max(hi, med[b]) - min(lo, med[b]) <= 2 * tol: lo, hi = min(lo, med[b]), max(hi, med[b]); b += 1
        out[a:b] = np.median(v[a:b]); a = b
    return out


def traced_crosswalks(folder):
    """The crosswalks of the places whose paint is traced from the photo (folder: LANES' trace files and zones.json, tools/city/roadpaint): from, to (map meters), half their width."""
    import glob, json, math
    zones = json.load(open(folder + '/zones.json')); o = []
    for name in sorted({v['file'] for v in zones.values()}):
        for f in glob.glob('%s/%s.txt' % (folder, name)):
            fr = None
            for l in open(f, encoding='utf-8'):
                t = l.split('#')[0].split()
                if t and t[0] == 'frame': fr = zones[t[1]]
                if not t or t[0] != 'CW': continue
                a = math.radians(fr['heading']); d = np.array([math.cos(a), math.sin(a)]); n = np.array([-d[1], d[0]])
                p = [np.array(fr['at'], float) + d * u + n * v for u, v in (map(float, w.split(',')) for w in t[1:] if '=' not in w and ',' in w)]
                if len(p) != 4: print('left out, %d corners:' % len(p), f, l.strip()[:80]); continue
                a, b = 0.5 * (p[0] + p[3]), 0.5 * (p[1] + p[2]); x = (b - a) / np.hypot(*(b - a)); w = p[3] - p[0]; o.append((*a, *b, 0.5 * abs(x[0] * w[1] - x[1] * w[0])))
    return o


def main():
    walks, plan = read_walks(sys.argv[1]), read_plan(sys.argv[2]); nodes, _, edges, ne = cp.read_map(sys.argv[3])
    for i in range(len(walks), len(plan)):   # streets added to the end of the map after the survey was sampled: nothing said there, the walk plan holds
        walks.append((plan[i][0], plan[i][1], np.zeros(plan[i][0], walks[0][2].dtype))); print('not sampled on the survey: street', i)
    if not (len(walks) == len(plan) == len(edges)): raise SystemExit('edges: walks %d, plan %d, map %d' % (len(walks), len(plan), len(edges)))
    bad = [i for i in range(len(edges)) if walks[i][0] != plan[i][0] or abs(walks[i][1] - plan[i][1]) > 0.01]
    for i in list(bad):   # nothing measured there: the walk plan's places, nothing said
        if not walks[i][2]['d'].any(): walks[i] = (plan[i][0], plan[i][1], np.zeros(plan[i][0], walks[i][2].dtype)); bad.remove(i)
    if bad: raise SystemExit('%d streets sampled differently, first %s' % (len(bad), bad[:5]))
    L = [float(np.hypot(*np.diff(e['pts'], axis=0).T).sum()) if len(e['pts']) > 1 else 0.0 for e in edges]
    S = [np.zeros((n, 2)) for n, _, _ in walks]; W = [np.zeros((n, 2)) for n, _, _ in walks]; steps = curb = strip = carried = 0
    def corner(n, i): return max([NEAR_M] + [0.5 * edges[x]['width'] + CURVE_M for x in ne[n] if edges[x]['name'] != edges[i]['name']])
    for ch in chains(edges, ne):
        for side in (0, 1):   # of the chain: 0 its left
            rec = []; at = 0.0   # edge, k, column, place along the chain, strip, walk, usable, near a junction
            for i, fwd in ch:
                n, s0, a = walks[i]; col = side if fwd else 1 - side; e = edges[i]; ja, jb = len(ne[e['a']]) >= 3, len(ne[e['b']]) >= 3
                for q in range(n):
                    k = q if fwd else n - 1 - q; s = s0 + 10.0 * k; near = (ja and s < 35.0) or (jb and L[i] - s < 35.0); hide = (ja and s < corner(e['a'], i)) or (jb and L[i] - s < corner(e['b'], i))
                    w = plan[i][2][k, col] * 0.1; raw = a['v'][k, 3 * col + 2] * 0.01 if a['d'][k] else 0.0
                    hide |= near and raw > WIDE_M; rec.append([i, k, col, at + (s if fwd else L[i] - s), a['v'][k, 3 * col + 1] * 0.01 if raw > 0 else np.nan, w, near, hide])
                at += L[i]
            if not rec: continue
            # runs of samples with a walk (a gap at a junction does not end one)
            at_ = np.array([r[3] for r in rec]); w = np.array([r[5] for r in rec]); st = np.array([r[4] for r in rec], float); near = np.array([r[6] for r in rec]); hide = np.array([r[7] for r in rec])
            on = w > 0; fill = on.copy()
            po = np.sort(at_[on])   # (at_ grows along the chain)
            for q in np.where(~on & near)[0] if len(po) else ():
                m = np.searchsorted(po, at_[q])
                if min(abs(po[x] - at_[q]) for x in (m - 1, m) if 0 <= x < len(po)) <= CARRY_M: fill[q] = True; carried += 1
            q = 0
            while q < len(rec):
                if not fill[q]: q += 1; continue
                r = q
                while r < len(rec) and fill[r]: r += 1
                ix = np.arange(q, r); know = ix[~np.isnan(st[ix]) & ~hide[ix]]
                if len(know) == 0: know = ix[~np.isnan(st[ix])]
                if len(know):
                    v = st[know]; grass = v >= MIN_M
                    for want, least in ((False, 2), (True, 3)):   # one sample at the curb, two with a strip: with the neighbors
                        a = 0
                        while a < len(grass):
                            b = a
                            while b < len(grass) and grass[b] == grass[a]: b += 1
                            if grass[a] == want and b - a < least and (a > 0 or b < len(grass)): grass[a:b] = not want
                            a = b
                    s2 = np.zeros(len(v)); a = 0
                    while a < len(v):
                        b = a
                        while b < len(v) and grass[b] == grass[a]: b += 1
                        if grass[a]:
                            u = v[a:b]; u = np.where(u >= MIN_M, u, np.median(u[u >= MIN_M]) if (u >= MIN_M).any() else 0.0); s2[a:b] = np.minimum(even(u, TOL_S), MAX_M)
                        a = b
                    ww = even(np.clip(w[know], 0, 4) if (w[know] > 0).all() else np.where(w[know] > 0, w[know], np.median(w[know][w[know] > 0]) if (w[know] > 0).any() else 1.5), TOL_W)
                    pk = at_[know]; m = np.clip(np.searchsorted(pk, at_[ix]), 1, max(1, len(pk) - 1)) if len(pk) > 1 else np.zeros(len(ix), int); j = np.where(at_[ix] - pk[m - 1] <= pk[m] - at_[ix], m - 1, m) if len(pk) > 1 else m; steps += int((np.abs(np.diff(s2[j])) > 0.05).sum())
                    for x, y in zip(ix, j):
                        i, k, col = rec[x][:3]; S[i][k, col] = s2[y]; W[i][k, col] = max(1.2, ww[y]); strip += s2[y] > 0; curb += s2[y] == 0
                q = r
    pave = [0] * len(edges); told = 0
    for i, e in enumerate(edges):
        n, s0, a = walks[i]
        for end in (0, 1):
            if n == 0 or len(ne[e['b' if end else 'a']]) < 3: continue
            far = s0 + 10.0 * np.arange(n); far = L[i] - far if end else far
            for col in (0, 1):
                ok = np.where((a['d'] > 0) & (a['v'][:, 3 * col + 2] > 0) & (far < 35.0) & (far > 0))[0]
                if not len(ok): continue
                k = ok[np.argmin(far[ok])]; s, w = a['v'][k, 3 * col + 1] * 0.01, a['v'][k, 3 * col + 2] * 0.01
                if S[i][k, col] > 0 and s < 0.6 and w >= 0.75 * (S[i][k, col] + W[i][k, col]): pave[i] |= (4 if end else 1) << col; told += 1
    out = bytearray(struct.pack('<4sii', b'PWST', 3, len(edges)))
    for i, (n, s0, _) in enumerate(walks):
        out += struct.pack('<Hf', n, s0)
        if n: out += np.clip(np.round(np.hstack([S[i], W[i]]) * 10), 0, 255).astype(np.uint8).tobytes()
        out.append(pave[i])
    cw = traced_crosswalks(sys.argv[5]) if len(sys.argv) > 5 else []; out += struct.pack('<i', len(cw)) + np.array(cw, '<f4').reshape(-1, 5).tobytes()
    open(sys.argv[4], 'wb').write(out)
    print('walk strip: %d streets; samples with a strip %d, at the curb %d (%.0f %% strip); %d filled in beside junctions; %d steps, one per %.0f m; %d paved corners; %d traced crosswalks; %d bytes' % (
        len(edges), strip, curb, 100.0 * strip / max(1, strip + curb), carried, steps, 10.0 * (strip + curb) / max(1, steps), told, len(cw), len(out)))


if __name__ == '__main__': main()

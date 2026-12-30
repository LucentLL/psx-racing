import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# plan_curbs.py charlotte_paintplan.bytes charlotte_islandplan.bytes charlotte_outlines.bytes OUT.bytes
# Adds the curbs of the painted places to the paint plan (its fourth list of curves): the outlines of the islands (IPLN v3) and of the junctions (JOUT v3, without
# the street mouths and without any piece that a traced car lane crosses) within 30 m of a zone. The rivals' line and their junction turns keep off them (CityMeshes.RaceLines.cs). Game-made places, no survey rows.
import struct, sys, numpy as np

class R:
    def __init__(s, b): s.b, s.p = b, 0
    def u(s, f):
        v = struct.unpack_from('<' + f, s.b, s.p); s.p += struct.calcsize('<' + f); return v if len(v) > 1 else v[0]

LANES = []   # the middle of every car lane, filled by paint()
BOX = []
def lane_over(a, b, on=0.):   # on: the lanes carried on straight by so much at both ends
    d = np.array(b) - a
    if len(BOX) != len(LANES): BOX[:] = [(q.min(0) - 16, q.max(0) + 16) for q in LANES]
    lo, hi = np.minimum(a, b), np.maximum(a, b)
    for q, (bl, bh) in zip(LANES, BOX):
        if hi[0] < bl[0] or hi[1] < bl[1] or lo[0] > bh[0] or lo[1] > bh[1]: continue
        if on: e0, e1 = q[0] - q[1], q[-1] - q[-2]; q = np.r_[[q[0] + e0 / np.hypot(*e0) * on], q, [q[-1] + e1 / np.hypot(*e1) * on]]
        p, e = q[:-1], np.diff(q, axis=0); den = d[0] * e[:, 1] - d[1] * e[:, 0]; den = np.where(abs(den) < 1e-9, 1e-9, den); w = p - a
        t, u = (w[:, 0] * e[:, 1] - w[:, 1] * e[:, 0]) / den, (w[:, 0] * d[1] - w[:, 1] * d[0]) / den
        if ((t > 0) & (t < 1) & (u > 0) & (u < 1)).any(): return True
    return False

def crosses(s, Q):   # s (2,2) properly across any of the pieces Q (n,2,2)
    p, d = s[0], s[1] - s[0]; e = Q[:, 1] - Q[:, 0]; w = Q[:, 0] - p; den = d[0] * e[:, 1] - d[1] * e[:, 0]; den = np.where(abs(den) < 1e-9, 1e-9, den)
    t, u = (w[:, 0] * e[:, 1] - w[:, 1] * e[:, 0]) / den, (w[:, 0] * d[1] - w[:, 1] * d[0]) / den; m = .2 / max(1e-6, np.hypot(*d))
    return bool(((t > m) & (t < 1 - m) & (u >= 0) & (u <= 1)).any())

def paint(fn):
    r = R(open(fn, 'rb').read()); assert r.u('Ii') == (0x4E4C5050, 1); Z = []
    for ps in range(2):
        for _ in range(r.u('i')):
            n, c = r.u('BB'); q = np.array([r.u('ff') for _ in range(n)]); r.u('ffffff')
            if ps == 0: Z.append(q)
    for k in range(3):
        if r.p >= len(r.b): return Z, r.p, True
        for _ in range(r.u('i')):
            n = r.u('i'); q = np.array([r.u('ff') for _ in range(n)])
            if k == 1: LANES.append(q)
    return Z, r.p, False   # what follows (an older curb list) is dropped

def islands(fn):
    r = R(open(fn, 'rb').read()); assert r.b[:4] == b'IPLN'; r.p = 4; assert r.u('i') == 3; nz, npc, ns = r.u('iii'); r.p += nz * 20; out = []
    for _ in range(npc):
        r.u('ihh'); kind, src, flat = r.u('BBB'); V = []
        for _ in range(r.u('H')):
            f = r.u('B'); p = r.u('ff'); r.u('B'); r.p += 20 if f & 2 else 12; V.append((p, f & 1))
        if kind == 3: continue
        for a, b in zip(V, V[1:] + V[:1]):
            if a[1]: out.append((a[0], b[0]))
    return out

def outlines(fn):
    r = R(open(fn, 'rb').read()); assert r.b[:4] == b'JOUT'; r.p = 4; assert r.u('i') == 3; ne, nn, cnt = r.u('iii'); out = []
    rl = lambda: [r.u('ff') for _ in range(r.u('i'))]
    for _ in range(cnt):
        r.u('i'); O = np.array(r.u('ff'))
        for _ in range(2): n = r.u('i'); r.p += 4 * n
        for _ in range(r.u('i')): r.u('ii'); r.u('f'); r.p += 16; r.u('i'); r.p += 8
        q = rl(); assert np.abs(q).max() < 300; m = [r.u('i') for _ in q]
        out += [(tuple(O + q[k]), tuple(O + q[(k + 1) % len(q)])) for k in range(len(q)) if not m[k]]
        for _ in range(r.u('i')):
            r.u('i'); h = rl(); out += [(tuple(O + h[k]), tuple(O + h[(k + 1) % len(h)])) for k in range(len(h))]
    return out

if __name__ == '__main__':
    Z, end, old = paint(sys.argv[1]); I = islands(sys.argv[2]); O = outlines(sys.argv[3])
    lo = np.array([q.min(0) for q in Z]) - 30; hi = np.array([q.max(0) for q in Z]) + 30
    near = lambda s: bool(((np.array(s[0]) > lo) & (np.array(s[0]) < hi)).all(1).any())
    S = [s for s in I + O if near(s) and s[0] != s[1]]; J = set(O); cut = [s for s in S if lane_over(*s, 15. if s in J else 0.)]; ct = set(cut); S = [s for s in S if s not in ct]; C = []
    # a curb never runs across an island's curb: such a piece of an outline is the side of its polygon under the island
    Q = np.array([s for s in I if near(s)], float).reshape(-1, 2, 2); under = [s for s in S if s in J and len(Q) and crosses(np.array(s, float), Q)]; un = set(under); S = [s for s in S if s not in un]
    for a, b in under: print('under an island, left out: %.1f,%.1f to %.1f,%.1f' % (*a, *b))
    for a, b in cut: print('a car lane crosses this piece, left out: %.1f,%.1f to %.1f,%.1f' % (*a, *b))
    for a, b in S:   # chains
        if C and np.hypot(C[-1][-1][0] - a[0], C[-1][-1][1] - a[1]) < .01: C[-1].append(b)
        else: C.append([a, b])
    b = open(sys.argv[1], 'rb').read()[:end]; assert not old, 'paint plan without lanes: run plan_bytes.py first'
    b += struct.pack('<i', len(C)) + b''.join(struct.pack('<i', len(c)) + np.array(c, '<f4').tobytes() for c in C)
    open(sys.argv[4], 'wb').write(b); print('%d curb lines, %d pieces (%d of islands)' % (len(C), len(S), sum(near(s) for s in I)))

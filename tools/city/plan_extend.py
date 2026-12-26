# REOPENED STREETS (12-25): the bake's plan files for a road file that only puts streets BEHIND the ones it had (reopened_ways.json).
#
#   py -3 tools\city\plan_extend.py <old charlotte_city.bytes> <new charlotte_city.bytes> <data folder> <out folder> <county_walks of the new streets>
#
#   py -3 tools\city\plan_extend.py lanes <old charlotte_city.bytes> <new charlotte_city.bytes> <lane plan> <lane plan for the new file>
#       (one PLNP v3 file under any name, e.g. charlotte_laneplan_read.bytes; what stands behind the records, TRNS and KSTP, comes through byte for byte)
#
# <data folder> holds Assets\PSXRacing\Resources and CityPlan as a bake has them (PSX_CITY_* plans, made for the old file); <out folder> gets the same
# plans for the new file. Every record of an old street stays byte for byte; the counts in the heads are the new file's; the new streets get:
#   walk plan  the survey's walks beside them, by walk_plan.py's own rule (county_walks, made for the new file: tools/city/reopened_walks.py)
#   lane plan  the plan's own rule at a junction: kerbs and lanes stand still from the last steady place of the street they go on from
#   the others (medians, mouths, crosswalks, patches, lots): nothing said about them, the game's own rules
# Not here, because they are made from the whole city: charlotte_keepground.bytes and charlotte_lotent*.bytes (made at the bake).
import json, os, struct, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lanes_census as LC


def lane_records(b):
    m, v, ne = struct.unpack_from('<4sii', b, 0)
    if m != b'PLNP' or v != 3: raise SystemExit('not PLNP v3')
    p, out = 12, []
    for _ in range(ne):
        q, fl = p, b[p + 2]; p += 3 + (5 if fl & 8 else 0) + (2 if fl & 32 else 0)
        if fl & 1: p += 6 + 6 * (struct.unpack_from('<H', b, p)[0] + 2)
        out.append(b[q:p])
    return out, b[p:]


def lane_go_on(rec, at_b, prof, length, fwd):
    """The record of a street that goes on from the end (b, or a) of one with this record, up to a junction: kerbs and lanes as they stand there.
    fwd: the new street runs the same way (else left and right change places)."""
    fl = rec[2]; p = 3
    head = b''
    if fl & 8:
        nF, nB, c, tF, tB = rec[p:p + 5]; p += 5; head += bytes((nF, nB, c, tF, tB) if fwd else (nB, nF, c, tB, tF))
    if fl & 32:
        o, = struct.unpack_from('<h', rec, p); p += 2; head += struct.pack('<h', o if fwd else -o)
    keep = fl & 6
    if not fwd: keep = (2 if fl & 4 else 0) | (4 if fl & 2 else 0)
    if not fl & 1: return struct.pack('<BBB', prof, rec[1], (fl & (8 | 16 | 32)) | keep) + head
    n, _ = struct.unpack_from('<Hf', rec, p); p += 6
    L, R, S = struct.unpack_from('<hhh', rec, p + 6 * (n + 1 if at_b else 0))
    if not fwd: L, R, S = R, L, -S
    m = max(1, int(length // 10.0)); s0 = (length - (m - 1) * 10.0) / 2
    return struct.pack('<BBB', prof, rec[1], (fl & (1 | 8 | 16 | 32)) | keep) + head + struct.pack('<Hf', m, s0) + struct.pack('<hhh', L, R, S) * (m + 2)


def lane_end(rec, at_b, fwd):
    """Left kerb, right kerb and lane middle at the end of a street, seen in the direction of the one that goes on from it; None: the plan says nothing."""
    fl = rec[2]; p = 3 + (5 if fl & 8 else 0) + (2 if fl & 32 else 0)
    if not fl & 1: return None
    n, _ = struct.unpack_from('<Hf', rec, p); L, R, S = struct.unpack_from('<hhh', rec, p + 6 + 6 * (n + 1 if at_b else 0)); return (L, R, S) if fwd else (R, L, -S)


def ends_of(e, at, E):
    """The old street of the same name that a new one goes on from, at its two ends: (street, at that street's end b, same direction)."""
    r = []
    for n, here_b in ((e['a'], False), (e['b'], True)):
        o = at.get(n, []); r.append((o[0][0], o[0][1], o[0][1] != here_b) if len(o) == 1 and E[o[0][0]]['name'] == e['name'] else None)
    return r


def ends_at(Eo):
    at = {}
    for e in Eo: at.setdefault(e['a'], []).append((e['i'], False)); at.setdefault(e['b'], []).append((e['i'], True))
    return at


SIDES_BACK_M = 20.0   # (reopened_sides.json) the plan's own sides come back over this far past the photo's


def sides_from_photo(rec, En):
    """tools/city/reopened_sides.json over the records: left edge, right edge and lane middle at every knot inside its reach."""
    f = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'reopened_sides.json')
    if os.environ.get('PSX_CITY_REOPENSIDES') == '0' or not os.path.exists(f): return
    at = lambda q, s, k: next((a[k] + (b[k] - a[k]) * (s - a[0]) / (b[0] - a[0]) for a, b in zip(q, q[1:]) if a[0] <= s <= b[0]), q[0][k] if s < q[0][0] else q[-1][k])
    for i, q in json.load(open(f, encoding='utf-8'))['streets'].items():
        i = int(i); r = rec[i]; fl = r[2]; p = 3 + (5 if fl & 8 else 0) + (2 if fl & 32 else 0)
        if not fl & 1: raise SystemExit('street %d has no sides in this plan' % i)
        n, s0 = struct.unpack_from('<Hf', r, p); L = En[i]['length']; m = 0; out = b''
        for j, s in enumerate([0.0] + [s0 + 10.0 * k for k in range(n)] + [L]):
            was = struct.unpack_from('<hhh', r, p + 6 + 6 * j); w = max(0.0, 1.0 - max(q[0][0] - s, s - q[-1][0], 0.0) / SIDES_BACK_M); m += w > 0
            out += struct.pack('<hhh', *(int(round(v * (1 - w) + 100 * at(q, s, k + 1) * w)) for k, v in enumerate(was)))
        rec[i] = r[:p + 6] + out; print('  street %d %s: sides from the photo at %d of %d places' % (i, En[i]['name'], m, n + 2))


def lanes(a, Eo, En):
    no, ne = len(Eo), len(En); rec, tail = lane_records(a)
    if len(rec) != no: raise SystemExit('lane plan: another number of streets')
    at = ends_at(Eo)
    for e in En[no:]:
        A, B = ends_of(e, at, Eo); o = A or B
        if o is None: rec.append(struct.pack('<BBB', e['prof'], 255, 0)); continue
        r = lane_go_on(rec[o[0]], o[1], e['prof'], e['length'], o[2]); print('  street %d %s, %.1f m, goes on from %d' % (e['i'], e['name'], e['length'], o[0]) + (' to %d' % B[0] if A and B else ''))
        va, vb = [lane_end(rec[q[0]], q[1], q[2]) if q else None for q in (A, B)]
        if va and vb and r[2] & 1:   # between two old ends: straight from the one to the other (Shopton Road: 2 m apart)
            p = 3 + (5 if r[2] & 8 else 0) + (2 if r[2] & 32 else 0); n, s0 = struct.unpack_from('<Hf', r, p); at_m = [0.0] + [s0 + 10.0 * k for k in range(n)] + [e['length']]
            r = r[:p + 6] + b''.join(struct.pack('<hhh', *(int(round(x + (y - x) * m / e['length'])) for x, y in zip(va, vb))) for m in at_m)
        rec.append(r)
    sides_from_photo(rec, En)
    return struct.pack('<4sii', b'PLNP', 3, ne) + b''.join(rec) + tail


def walk_records(b):
    p, r = 12, []
    for _ in range(struct.unpack_from('<4sii', b, 0)[2]): q = p; p += 10 + 2 * struct.unpack_from('<H', b, p)[0]; r.append(b[q:p])
    return r


def walks_between(rec, Eo, En):
    """A street between two old ends has their walks: the survey beside it may be a side street's mouth, which it takes for a walk 5 m wide (LaSalle Street)."""
    at = ends_at(Eo)
    for e in En[len(Eo):]:
        A, B = ends_of(e, at, Eo)
        if not (A and B): continue
        side = []
        for q in (0, 1):   # left, right
            w = []
            for i, at_b, fwd in (A, B):
                n = struct.unpack_from('<H', rec[i], 0)[0]; k = q if fwd else 1 - q; w.append((rec[i][10 + 2 * (n - 1 if at_b else 0) + k], rec[i][8 + k]) if n and rec[i][6 + k] == 1 else (0, 0))
            h = [v for v, m in w if v]; side.append(sum(h) // len(h) if h and w[0][1] and w[1][1] else 0)   # (a walk that only pauses at the joint goes on)
        n = struct.unpack_from('<H', rec[e['i']], 0)[0]; print('  walks of street %d %s: left %.1f, right %.1f m' % (e['i'], e['name'], side[0] / 10, side[1] / 10))
        rec[e['i']] = rec[e['i']][:6] + bytes((side[0] > 0, side[1] > 0, side[0], side[1])) + bytes(side) * n


ROUNDED_M = 1.0   # an old street's last meters may be rounded off into the piece that now goes on from them


def keeps(Eo, En):
    """Every old street keeps its number and its two nodes; its line may only be rounded at an end where a new piece goes on (the road file rounds the bend that was a dead end)."""
    no = ' '.join(['the new road file does not keep every old street:', '%s', 'make the plans anew'])
    if len(En) < len(Eo): raise SystemExit(no % 'fewer streets;')
    new = {n for e in En[len(Eo):] for n in (e['a'], e['b'])}
    for i, (a, b) in enumerate(zip(Eo, En)):
        if a['a'] != b['a'] or a['b'] != b['b']: raise SystemExit(no % ('street %d has other nodes;' % i))
        if a['pts'] == b['pts']: continue
        from shapely.geometry import LineString
        d = LineString(a['pts']).hausdorff_distance(LineString(b['pts']))
        if d > ROUNDED_M or not {a['a'], a['b']} & new: raise SystemExit(no % ('street %d (%s) moved by %.2f m;' % (i, a['name'], d)))
        print('  old street %d %s: end rounded by %.2f m, length %.2f -> %.2f m' % (i, a['name'], d, a['length'], b['length']))


def main():
    if sys.argv[1] == 'lanes':
        old, new, src, dst = sys.argv[2:6]; Eo, En = LC.read_city(old)[1], LC.read_city(new)[1]; keeps(Eo, En); a = open(src, 'rb').read(); b = lanes(a, Eo, En); open(dst, 'wb').write(b); print('%s %d -> %d bytes, %d -> %d streets' % (os.path.basename(dst), len(a), len(b), len(Eo), len(En))); return
    old, new, src, dst, walks = sys.argv[1:6]
    No, Eo, _, _ = LC.read_city(old); Nn, En, _, _ = LC.read_city(new); no, ne, nno, nn = len(Eo), len(En), len(No), len(Nn)
    keeps(Eo, En)
    R, C = os.path.join('Assets', 'PSXRacing', 'Resources'), 'CityPlan'
    for d in (R, C): os.makedirs(os.path.join(dst, d), exist_ok=True)
    def load(d, f): return open(os.path.join(src, d, f), 'rb').read()
    def save(d, f, b, a): open(os.path.join(dst, d, f), 'wb').write(b); print('%-34s %10d -> %d bytes' % (f, len(a), len(b)))
    for d, f, magic, ver, at in ((R, 'charlotte_medianplan.bytes', b'PMPL', (1,), 8), (R, 'charlotte_mouths.bytes', b'MTPL', (1,), 8), (R, 'charlotte_crosswalks.bytes', b'CWPL', (1,), 8),
                                 (R, 'charlotte_patchnodes.bytes', b'PNOD', (3,), 8), (C, 'charlotte_patchplan.bytes', b'PPLN', (2, 3), 8), (C, 'charlotte_lotplan.bytes', b'PLOT', (1,), 8)):
        a = load(d, f); m, v, e = struct.unpack_from('<4sii', a, 0)
        if m != magic or v not in ver or e != no: raise SystemExit('%s: %s v%d for %d streets' % (f, m, v, e))
        b = bytearray(a); struct.pack_into('<i', b, at, ne)
        if magic in (b'PNOD', b'PPLN'):
            if struct.unpack_from('<i', a, at + 4)[0] != nno: raise SystemExit(f + ': another number of junctions')
            struct.pack_into('<i', b, at + 4, nn)
        save(d, f, bytes(b), a)
    # the walks: walk_plan.py on the whole survey file, the old records from the plan as it is
    a = load(R, 'charlotte_walkplan.bytes'); tmp = os.path.join(dst, 'walks.tmp')
    import walk_plan; argv = sys.argv; sys.argv = ['', walks, tmp]; walk_plan.main(); sys.argv = argv
    t = open(tmp, 'rb').read(); os.remove(tmp)
    if struct.unpack_from('<4sii', a, 0) != (b'PWPL', 1, no) or struct.unpack_from('<4sii', t, 0) != (b'PWPL', 1, ne): raise SystemExit('walk plan: another number of streets')
    rec = walk_records(a) + walk_records(t)[no:]; walks_between(rec, Eo, En)
    save(R, 'charlotte_walkplan.bytes', struct.pack('<4sii', b'PWPL', 1, ne) + b''.join(rec), a)
    # the lanes
    a = load(R, 'charlotte_laneplan.bytes'); save(R, 'charlotte_laneplan.bytes', lanes(a, Eo, En), a)


if __name__ == '__main__': main()

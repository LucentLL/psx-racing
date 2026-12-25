"""photo_lots.py IN OUT CITY: the pieces of photo_lots.json into the lot plan (after soft_lots.py; IN never has them yet).
"lot": a car park with curb, stall rows and its ways in, behind the plan's last polygon; "fill": plain paving where lawn would lie, in the FILL section.
Every polygon, mouth and filler of the plan keeps its place and its number."""
import json, os, struct, sys
import numpy as np, shapely
from shapely.geometry import Polygon
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp, survey_lots as sl


def rings_of(p):
    out = struct.pack('<H', 1 + len(p.interiors))
    for r in [p.exterior] + list(p.interiors): c = np.asarray(r.coords, '<f4')[:-1]; out += struct.pack('<H', len(c)) + c.tobytes()
    return out


def way_in(st, p, w):
    """An entrance 9 m wide on the street nearest to a point: (edge, s, side, half, reach, s0, s1, flags), as survey_lots.py writes them."""
    w = np.array(w, float); I = st.info; a, b = I[:, 2:4], I[:, 4:6]; d = b - a; L = np.hypot(d[:, 0], d[:, 1])
    t = np.clip(((w - a) * d).sum(1) / L ** 2, 0, 1); q = a + d * t[:, None]; k = int(np.argmin(np.hypot(q[:, 0] - w[0], q[:, 1] - w[1]) - I[:, 6]))
    side = 1 if d[k, 0] * (w[1] - a[k, 1]) - d[k, 1] * (w[0] - a[k, 0]) >= 0 else -1; n = np.array([-d[k, 1], d[k, 0]]) / L[k] * side
    at = shapely.Point(q[k]); hit = shapely.LineString([q[k], q[k] + n * 40]).intersection(p); reach = at.distance(p if hit.is_empty else hit); s = I[k, 1] + t[k] * L[k]
    return int(I[k, 0]), float(s), side, 4.5, float(reach), float(s - 6), float(s + 6), 0


def main():
    b = open(sys.argv[1], 'rb').read(); gw, gh = struct.unpack_from('<ii', b, 24); o = 32 + (gw * gh + 7) // 8; at_np = o
    n0, = struct.unpack_from('<i', b, o); o += 4
    for _ in range(n0):
        nr, = struct.unpack_from('<H', b, o + 1); o += 3
        for _ in range(nr): o += 2 + 8 * struct.unpack_from('<H', b, o)[0]
        o += 1 + 17 * b[o]
    at_nm = o; nm, = struct.unpack_from('<i', b, o); end_m = o + 4 + struct.calcsize('<iifbffffB') * nm; at_f = b.rfind(b'FILL')
    if at_f < end_m: raise SystemExit('no FILL section: run soft_lots.py first')
    nf, = struct.unpack_from('<i', b, at_f + 4); st = sl.Streets(cp.read_map(sys.argv[3])[2]); polys = mouths = fill = b''; kp = km = kf = 0
    for q in json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'photo_lots.json'), encoding='utf-8'))['lots']:
        p = shapely.geometry.polygon.orient(Polygon(q['ring'], q.get('islands', [])), 1.0)
        if not p.is_valid: raise SystemExit('outline crosses itself: ' + q['name'])
        if q['as'] == 'fill': fill += struct.pack('<B', q['kind']) + rings_of(p); kf += 1; continue
        rows = [r for a in ([Polygon(r) for r in q['rows_in']] if 'rows_in' in q else [p]) for r in sl.stall_runs(a)][:255] if q.get('stalls', True) else []
        M = [way_in(st, p, w) for w in q['ways_in']]
        polys += struct.pack('<B', 1) + rings_of(p) + struct.pack('<B', len(rows)) + b''.join(struct.pack('<ffffB', float(f[0]), float(f[1]), float(u[0]), float(u[1]), k) for f, u, k in rows)
        for m in M: mouths += struct.pack('<iifbffffB', n0 + kp, *m); km += 1
        print('  %-60s %6.0f m2, %d stall rows, ways in (street, m from its start, m from its middle): %s' % (q['name'][:60], p.area, len(rows), [(m[0], round(m[1]), round(m[4], 1)) for m in M])); kp += 1
    out = b[:at_np] + struct.pack('<i', n0 + kp) + b[at_np + 4:at_nm] + polys + struct.pack('<i', nm + km) + b[at_nm + 4:end_m] + mouths + b[end_m:at_f] + b'FILL' + struct.pack('<i', nf + kf) + b[at_f + 8:] + fill
    open(sys.argv[2], 'wb').write(out); print('%d polygons + %d, %d mouths + %d, %d fillers + %d' % (n0, kp, nm, km, nf, kf))


main()

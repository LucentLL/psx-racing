# ROADSALL 12-23: the MENDING PLAN from the seat census's finds.
#
#   py -3 tools\city\mend_plan.py <out charlotte_mend.bytes> <fc_mend_*.tsv ...>
#
# The seat census (Editor/CityRefSpots.SeatCensus.cs, PSX_FC_MEND=1) writes for every hole in the pavement and every step standing
# free in the grass the triangles that close it, measured on the finished tiles. This joins the workers' files, takes one of the
# finds two places share, and packs them. The plan belongs to ONE state of the generator and its plans: measure, write, bake.
# "MEND" v1, little-endian: char[4], int32 1, int32 n; per piece uint8 kind (0 asphalt, 1 grass, 2 the sidewalk's triangles there are taken away), uint8 surface (Surface enum),
# int32 x, y, z (mm), uint16 vertices, then int16 dx, dy, dz (mm) each; three a triangle.
import glob, struct, sys


def main():
    out = sys.argv[1]; files = [f for a in sys.argv[2:] for f in sorted(glob.glob(a))]
    items, seen, n0 = [], {}, 0
    for f in files:
        for l in open(f, encoding='utf-8'):
            q = l.rstrip('\n').split('\t')
            if len(q) < 8: continue
            n0 += 1; kind = 0 if q[1] == 'H' else 2 if q[1] == 'R' else 1; x, y, z = (float(v) for v in q[3:6]); v = [tuple(int(c) for c in t.split(',')) for t in q[7].split()]
            cells = {(kind, round((x + a / 1000) / .3), round((z + c / 1000) / .3)) for a, b, c in v}
            if sum(c in seen for c in cells) >= 0.6 * len(cells): continue
            for c in cells: seen[c] = 1
            while v:   # (a large hole: pieces of at most 9000 vertices, none farther than 32 m)
                items.append((kind, int(q[2]), round(x * 1000), round(y * 1000), round(z * 1000), v[:9000])); v = v[9000:]
    items.sort(key=lambda i: (i[2] // 256000, i[4] // 256000, i[0], i[2], i[4])); b = bytearray(struct.pack('<4sii', b'MEND', 1, len(items)))
    for k, s, x, y, z, v in items:
        b += struct.pack('<BBiiiH', k, s, x, y, z, len(v))
        for t in v: b += struct.pack('<hhh', *t)
    open(out, 'wb').write(b); print('mend plan: %d finds, %d holes and %d steps closed, %d triangles, %d bytes -> %s' % (n0, sum(i[0] == 0 for i in items), sum(i[0] == 1 for i in items), sum(len(i[5]) for i in items) // 3, len(b), out))


if __name__ == '__main__':
    main()

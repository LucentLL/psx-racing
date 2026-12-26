"""mend_add.py IN OUT PLUGS.tsv: pieces added by hand to the mending plan (charlotte_mend.bytes, see mend_plan.py) without measuring the city again; every piece of IN stays as it is.
A line of PLUGS is a line of the seat census: id, kind (H hole in the asphalt, S step, R loose scrap), surface, x, y, z (m), size, then the triangles' corners dx,dy,dz (mm)."""
import struct, sys


def main():
    b = open(sys.argv[1], 'rb').read(); assert b[:4] == b'MEND' and struct.unpack_from('<i', b, 4)[0] == 1; n, = struct.unpack_from('<i', b, 8); o = 12; have = set()
    for _ in range(n):
        k, s, x, y, z, m = struct.unpack_from('<BBiiiH', b, o); have.add((k, x, y, z)); o += 16 + 6 * m
    assert o == len(b); add = b''; c = 0
    for l in open(sys.argv[3], encoding='utf-8'):
        q = l.rstrip('\n').split('\t')
        if len(q) < 8 or l[0] == '#': continue
        k = {'H': 0, 'R': 2}.get(q[1], 1); x, y, z = (round(float(v) * 1000) for v in q[3:6]); v = [tuple(int(a) for a in t.split(',')) for t in q[7].split()]
        if (k, x, y, z) in have: continue
        add += struct.pack('<BBiiiH', k, int(q[2]), x, y, z, len(v)) + b''.join(struct.pack('<hhh', *t) for t in v); c += 1
    open(sys.argv[2], 'wb').write(b[:8] + struct.pack('<i', n + c) + b[12:] + add); print('%d pieces + %d' % (n, c))


main()

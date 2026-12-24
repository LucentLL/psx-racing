# ROADSALL 12-23: today's crosswalks stay where the photo cannot tell.
#
#   py -3 tools\city\cw_keep.py <charlotte_crosswalks.bytes> <today's dump: pv_TAG.txt or cw_TAG.txt> <out.bytes>
#
# The photo plan ("CWPL" v1) says per arm: 1 = none there, 2 = one, and where. An arm it does not know was left to the game's rule, and the rule
# lost 145 crosswalks of today's city when the mouths and the walks moved. Those arms get state 3: a crosswalk, at the rule's own place.
import struct, sys
sys.path.insert(0, __file__.rsplit('cw_keep', 1)[0]); import lanes_census as LC


def main():
    src, dump, out = sys.argv[1:4]; nodes, edges, _, _ = LC.read_city(__file__.replace('\\', '/').rsplit('/tools/', 1)[0] + '/Assets/PSXRacing/Resources/charlotte_city.bytes')
    d = open(src, 'rb').read(); m, v, ne, n = struct.unpack_from('<4siii', d, 0); assert m == b'CWPL' and v == 1 and ne == len(edges); have = set(); p = 16; rec = []
    for i in range(n):
        q = struct.unpack_from('<iBhBb', d, p); p += 9
        if q[1] != 3: rec.append(q); have.add(q[0])
    add = []
    for l in open(dump):
        w = l.split()
        if not w or w[0] != 'W': continue
        e, nd = int(w[1]), int(w[2]); k = e << 1 | (1 if edges[e]['b'] == nd else 0)
        if k not in have: have.add(k); add.append((k, 3, 0, 30, 0))
    rec += add; b = bytearray(struct.pack('<4siii', b'CWPL', 1, ne, len(rec)))
    for q in rec: b += struct.pack('<iBhBb', *q)
    open(out, 'wb').write(b); print('%d arms of the photo plan, %d arms kept as today where it does not know -> %s, %d bytes' % (len(rec) - len(add), len(add), out, len(b)))


if __name__ == '__main__': main()

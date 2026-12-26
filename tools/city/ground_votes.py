"""The photo's votes on Uptown's ground (GROUND, 12-25): charlotte_groundvotes.bytes.

Where the county survey draws nothing, the State's overhead photo decides between lawn and paving, whole pieces at a time: 400 square metres at the least,
40 % of the piece in the sun, and three to one. The photo never draws an edge: the game asks this map only WHAT a stretch along a street is, and cuts the
stretch at the street's own lines. No photo and no survey data in the file, only the two answers on 2 m cells.
usage: ground_votes.py PIECES.npz OUT    (PIECES: planted, paved = bool maps of 1 m cells, x0, z0 = their corner; made outside the repo)
file: 'PGVT', version, x0, z0 (float), cell (float), width, height, then runs over the cells row by row: byte class (0 nothing, 1 planted, 2 paved), ushort length"""
import struct, sys
import numpy as np


def pack(planted, paved, x0, z0, c=2):
    h, w = (planted.shape[0] // c) * c, (planted.shape[1] // c) * c
    share = lambda m: m[:h, :w].reshape(h // c, c, w // c, c).mean((1, 3))
    g, p = share(planted), share(paved); k = np.where(g >= 0.5, 1, np.where(p >= 0.5, 2, 0)).ravel().astype(np.uint8)
    cut = np.flatnonzero(np.diff(k)) + 1; at = np.r_[0, cut, len(k)]; out = []
    for a, b in zip(at[:-1], at[1:]):
        while a < b: n = min(b - a, 65535); out.append(struct.pack('<BH', int(k[a]), int(n))); a += n
    return struct.pack('<4sifffii', b'PGVT', 1, x0, z0, c, w // c, h // c) + b''.join(out)


if __name__ == '__main__':
    q = np.load(sys.argv[1]); b = pack(q['planted'], q['paved'], float(q['x0']), float(q['z0'])); open(sys.argv[2], 'wb').write(b)
    print('%d bytes, planted %d m2, paved %d m2' % (len(b), q['planted'].sum(), q['paved'].sum()))

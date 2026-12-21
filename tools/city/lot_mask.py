# DRIVES-1221 round 3: the PAVED MASK - the game's own derived file that MAY ship (no survey geometry: only which 4 m
# cells of the city are surveyed paving the game lays), for the run-time readers that cannot have the lot plan:
# trees planted live on a device whose tree density differs from the bake's, and the far city's ground colour.
#
#   py -3 tools\city\lot_mask.py <charlotte_lotplan.bytes> <out charlotte_lotmask.bytes>
#
# A cell is set when its middle lies in a laid survey polygon (commercial paving or driveway, holes excluded).
# File "PLMK" v1, little-endian: char[4]; int32 1; float32 cell (4 m); int32 blockCells (16); int32 nBlocks;
#   per block: int32 bx, bz (block = 64 m: x0 = bx * 64); uint8[32] bits, row-major (z then x), bit (i & 7) of byte i >> 3.
# Staged by tools\county-pavement.ps1 -LotPlan into Assets\PSXRacing\Resources\ (gitignored: derived from county data).
import struct, sys
from collections import defaultdict

import numpy as np
import shapely

CELL, BC = 4.0, 16
BLOCK = CELL * BC


def read_polys(path):
    b = open(path, "rb").read(); p = 0
    magic, ver, ne = struct.unpack_from("<4sii", b, p); p += 12
    if magic != b"PLOT":
        raise SystemExit("not a lot plan: " + path)
    cell, gx0, gz0, gw, gh = struct.unpack_from("<fiiii", b, p); p += 20
    p += (gw * gh + 7) // 8
    n, = struct.unpack_from("<i", b, p); p += 4
    out = []
    for i in range(n):
        kind, nr = struct.unpack_from("<BH", b, p); p += 3
        rings = []
        for k in range(nr):
            m, = struct.unpack_from("<H", b, p); p += 2
            rings.append(np.frombuffer(b, "<f4", 2 * m, p).reshape(-1, 2).astype(float)); p += 8 * m
        nruns = b[p]; p += 1 + 17 * nruns
        if rings and len(rings[0]) >= 3:
            out.append(shapely.Polygon(rings[0], [r for r in rings[1:] if len(r) >= 3]))
    return out


def main():
    src, dst = sys.argv[1], sys.argv[2]
    polys = read_polys(src)
    blocks = defaultdict(lambda: np.zeros(BC * BC, dtype=bool))
    for g in polys:
        if not g.is_valid:
            g = g.buffer(0)
        x0, z0, x1, z1 = g.bounds
        ix0, ix1 = int(np.floor(x0 / CELL)), int(np.floor(x1 / CELL))
        iz0, iz1 = int(np.floor(z0 / CELL)), int(np.floor(z1 / CELL))
        xs, zs = np.meshgrid(np.arange(ix0, ix1 + 1), np.arange(iz0, iz1 + 1))
        cx, cz = (xs + 0.5) * CELL, (zs + 0.5) * CELL
        inside = shapely.contains_xy(g, cx.ravel(), cz.ravel())
        for ix, iz in zip(xs.ravel()[inside], zs.ravel()[inside]):
            bx, bz = ix // BC, iz // BC
            blocks[(bx, bz)][(iz - bz * BC) * BC + (ix - bx * BC)] = True
    out = bytearray(struct.pack("<4sifii", b"PLMK", 1, CELL, BC, len(blocks)))
    for (bx, bz), bits in sorted(blocks.items()):
        out += struct.pack("<ii", bx, bz) + np.packbits(bits, bitorder="little").tobytes()
    open(dst, "wb").write(out)
    cells = sum(int(v.sum()) for v in blocks.values())
    print("wrote %s: %d blocks, %d paved cells (%.1f km2), %d bytes" % (dst, len(blocks), cells, cells * CELL * CELL / 1e6, len(out)))


if __name__ == "__main__":
    main()

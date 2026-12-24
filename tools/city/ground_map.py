"""GROUND (12-24): counts and draws the ground map CityRefSpots.RunGroundMap writes (what lies on the ground, half a metre a cell).

  py -3 ground_map.py census OUT.tsv gm_TAG_*.bin            every patch of concrete, asphalt and lawn: size, place, what it touches
  py -3 ground_map.py cells OUT.tsv gm_TAG_*.bin             edges between two kinds of ground along the 8 m lattice (whole cells of the wrong kind)
  py -3 ground_map.py draw OUT.png x z half gm_TAG_*.bin     the map round a place, north up
  py -3 ground_map.py diff OUT.tsv A.bin.. -- B.bin..        cells that changed class
"""
import sys, glob, struct, collections
import numpy as np
from scipy import ndimage as nd

N = 512; T = 256.0; C = T / N
NAMES = {0: 'nothing', 1: 'lawn', 2: 'concrete', 3: 'asphalt', 4: 'road', 5: 'walk', 6: 'mulch', 7: 'water', 8: 'building', 9: 'drive', 10: 'other', 11: 'paver'}
COL = {0: (255, 0, 255), 1: (96, 140, 62), 2: (214, 205, 188), 3: (92, 92, 98), 4: (52, 52, 56), 5: (240, 238, 230), 6: (120, 72, 44), 7: (70, 110, 160), 8: (150, 60, 50), 9: (200, 190, 150), 10: (255, 160, 0), 11: (190, 120, 90)}


def read(files):
    """tile -> its N x N classes; what a neighbour lays over the edge counts where it is the higher"""
    raw = {}; O = 0
    for pat in files:
        for f in glob.glob(pat):
            b = open(f, 'rb').read(); assert b[:4] == b'GMP2', f
            n, O, c = struct.unpack('<iif', b[4:16]); o = 16; w = n + 2 * O
            while o + 8 + 3 * w * w <= len(b):
                k = struct.unpack('<ii', b[o:o + 8])
                raw[k] = (np.frombuffer(b, np.uint8, w * w, o + 8).reshape(w, w), np.frombuffer(b, '<u2', w * w, o + 8 + w * w).reshape(w, w)); o += 8 + 3 * w * w
    tiles = {}
    for (tx, tz) in raw:
        cls = np.zeros((N, N), np.uint8); top = np.zeros((N, N), np.uint16)
        for dz in (-1, 0, 1):
            for dx in (-1, 0, 1):
                t = raw.get((tx + dx, tz + dz))
                if t is None: continue
                # this tile's cells that lie in the neighbour's picture
                x0, x1 = max(0, dx * N - O), min(N, dx * N + N + O); z0, z1 = max(0, dz * N - O), min(N, dz * N + N + O)
                sx, sz = O - dx * N, O - dz * N
                kc, kt = t[0][z0 + sz:z1 + sz, x0 + sx:x1 + sx], t[1][z0 + sz:z1 + sz, x0 + sx:x1 + sx]
                m = kt > top[z0:z1, x0:x1]; cls[z0:z1, x0:x1][m] = kc[m]; top[z0:z1, x0:x1][m] = kt[m]
        tiles[(tx, tz)] = cls
    return tiles


def block(tiles, tx, tz, r):
    """the tile with r tiles round it, one array, and whether all of them are there"""
    w = 2 * r + 1; a = np.zeros((w * N, w * N), np.uint8)
    for dz in range(-r, r + 1):
        for dx in range(-r, r + 1):
            t = tiles.get((tx + dx, tz + dz))
            if t is not None: a[(dz + r) * N:(dz + r + 1) * N, (dx + r) * N:(dx + r + 1) * N] = t
    return a


def census(out, files):
    tiles = read(files); rows = []; area = collections.Counter()
    for (tx, tz) in sorted(tiles):
        for k in NAMES: area[k] += int((tiles[(tx, tz)] == k).sum())
        a = block(tiles, tx, tz, 1)
        for k in (2, 3, 1, 6):
            lab, n = nd.label(a == k)
            if n == 0: continue
            sl = nd.find_objects(lab)
            for i, s in enumerate(sl):
                z0, z1, x0, x1 = s[0].start, s[0].stop, s[1].start, s[1].stop
                if z0 == 0 or x0 == 0 or z1 == a.shape[0] or x1 == a.shape[1]: continue      # leaves the block: big
                m = lab[s] == i + 1; cells = int(m.sum())
                # owned by the tile that holds its first cell, so nothing is counted twice
                zz = z0; xx = x0 + int(np.argmax(m[0]))
                if not (N <= zz < 2 * N and N <= xx < 2 * N): continue
                m2 = cells * C * C
                if m2 > 4000: continue
                g = np.s_[max(0, z0 - 2):z1 + 2, max(0, x0 - 2):x1 + 2]
                mm = np.pad(m, ((z0 - max(0, z0 - 2), 2), (x0 - max(0, x0 - 2), 2)))[:a[g].shape[0], :a[g].shape[1]]
                rim = nd.binary_dilation(mm, iterations=1) & ~mm; c = collections.Counter(a[g][rim].tolist()); tot = max(1, sum(c.values()))
                # how thin: the widest circle inside
                thick = 2 * C * float(nd.distance_transform_edt(np.pad(m, 1)).max())
                cz, cx = [float(v.mean()) for v in np.nonzero(m)]
                wx = (tx - 1) * T + (x0 + cx + 0.5) * C; wz = (tz - 1) * T + (z0 + cz + 0.5) * C
                rows.append((NAMES[k], m2, thick, wx, wz, (x1 - x0) * C, (z1 - z0) * C, ' '.join(f'{NAMES[q]}:{100 * v // tot}' for q, v in c.most_common(5))))
    rows.sort(key=lambda r: (r[0], r[1]))
    with open(out, 'w') as f:
        f.write('class\tm2\twide\tx\tz\tdx\tdz\trim\n')
        for r in rows: f.write(f'{r[0]}\t{r[1]:.1f}\t{r[2]:.1f}\t{r[3]:.1f}\t{r[4]:.1f}\t{r[5]:.1f}\t{r[6]:.1f}\t{r[7]}\n')
    print(len(tiles), 'tiles;', ', '.join(f'{NAMES[k]} {v * C * C / 1e4:.1f} ha' for k, v in area.most_common()))
    for k in ('concrete', 'asphalt', 'lawn', 'mulch'):
        r = [x for x in rows if x[0] == k]; print(f'{k}: {len(r)} patches under 4000 m2;', ', '.join(f'under {lim} m2: {sum(1 for x in r if x[1] < lim)}' for lim in (2, 5, 10, 25, 50, 100, 400)))


def cellsides(out, files):
    """edges between two kinds of ground that run along the 8 m lattice for 5 m and more: nothing real does that, a whole cell of the wrong kind does"""
    tiles = read(files); K = 16; rows = []; tot = collections.Counter(); m = collections.Counter()
    for (tx, tz), a in sorted(tiles.items()):
        for axis in (0, 1):
            b = a if axis == 0 else a.T                       # rows along the line, columns across
            for i in range(0, N, K):
                if i == 0:
                    q = tiles.get((tx, tz - 1) if axis == 0 else (tx - 1, tz))
                    if q is None: continue
                    lo = (q if axis == 0 else q.T)[N - 1]
                else: lo = b[i - 1]
                hi = b[i]
                bad = (lo != hi) & (lo >= 1) & (lo <= 3) & (hi >= 1) & (hi <= 3)
                if not bad.any(): continue
                code = np.where(bad, lo.astype(np.int32) * 16 + hi, 0); cut = np.flatnonzero(np.diff(code)) + 1
                for j, k in zip(np.r_[0, cut], np.r_[cut, N]):
                    if code[j] == 0 or (k - j) * C < 5: continue
                    p, q = int(lo[j]), int(hi[j]); key = '|'.join(sorted((NAMES[p], NAMES[q]))); tot[key] += 1; m[key] += (k - j) * C
                    along = (j + k) / 2 * C; at = i * C
                    x, z = (tx * T + along, tz * T + at) if axis == 0 else (tx * T + at, tz * T + along)
                    rows.append((key, x, z, (k - j) * C, 'z' if axis == 0 else 'x'))
    with open(out, 'w') as f:
        f.write('pair\tx\tz\tm\tline\n')
        for r in rows: f.write(f'{r[0]}\t{r[1]:.1f}\t{r[2]:.1f}\t{r[3]:.1f}\t{r[4]}\n')
    print(len(tiles), 'tiles; straight edges along the lattice, 5 m and longer:', ', '.join(f'{k} {v} ({m[k]:.0f} m)' for k, v in tot.most_common()) or 'none')


def picture(tiles, x, z, half, px=1200):
    n = int(2 * half / C); im = np.zeros((n, n, 3), np.uint8)
    lut = np.zeros((256, 3), np.uint8)
    for k, v in COL.items(): lut[k] = v
    ix = np.floor((x - half) / C).astype(int); iz = int(np.floor((z - half) / C))
    for j in range(n):
        gz = iz + j; tz, cz = divmod(gz, N); gx = ix
        i = 0
        while i < n:
            tx, cx = divmod(gx + i, N); k = min(n - i, N - cx); t = tiles.get((tx, tz))
            if t is not None: im[n - 1 - j, i:i + k] = lut[t[cz, cx:cx + k]]
            i += k
    from PIL import Image
    return Image.fromarray(im).resize((px, px), Image.NEAREST)


def main():
    a = sys.argv
    if a[1] == 'census': census(a[2], a[3:])
    elif a[1] == 'cells': cellsides(a[2], a[3:])
    elif a[1] == 'draw': picture(read(a[6:]), float(a[3]), float(a[4]), float(a[5])).save(a[2]); print(a[2])
    elif a[1] == 'diff':
        i = a.index('--'); A, B = read(a[3:i]), read(a[i + 1:]); tot = collections.Counter()
        with open(a[2], 'w') as f:
            f.write('tx\ttz\tcells\twhat\n')
            for k in sorted(set(A) & set(B)):
                d = A[k] != B[k]; n = int(d.sum())
                if n:
                    c = collections.Counter(zip(A[k][d].tolist(), B[k][d].tolist())); tot.update(c)
                    f.write(f'{k[0]}\t{k[1]}\t{n}\t' + ' '.join(f'{NAMES[p]}>{NAMES[q]}:{v}' for (p, q), v in c.most_common(6)) + '\n')
        print(len(A), len(B), 'tiles;', ', '.join(f'{NAMES[p]} > {NAMES[q]} {v * C * C:.0f} m2' for (p, q), v in tot.most_common(12)) or 'identical')


if __name__ == '__main__': main()

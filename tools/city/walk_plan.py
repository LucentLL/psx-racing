# INTEG-1221: the game's WALK PLAN from the county's road sides.
#
#   py -3 tools\city\walk_plan.py <county_walks.bytes> <out charlotte_walkplan.bytes>
#
# county_walks.bytes (tools/city/county_pavement.py --walks; the county's data, never in the repo or a player) holds,
# per map edge every 10 m, the surveyed pavement edge, planting strip and walk width. The game needs none of that
# geometry: it needs the walk builder's DECISIONS. This writes them, exactly as CityMeshes.SurveyWalks decided them at
# load time until INTEG-1221 (the same rule, ported line by line):
#   an edge side is KNOWN when 1 or more of its samples, and half or more of them, lie on county pavement;
#   a sample without data takes the nearest sample with data; a one-sample gap between walks is walk; a lone walk
#   sample is not (and an end sample beside a non-walk on an edge of 3 or more samples);
#   the side's verdict: a walk run of 2 samples or more (1 on an edge of 1 or 2 samples) = walk, else none;
#   the side's width = the median of its walk samples.
# File "PWPL" v1, little-endian:
#   char[4] "PWPL"; int32 1; int32 nEdges (= the map's edges, in order)
#   per edge: uint16 n; float32 s0 (arc of sample 0; samples every 10 m); sbyte sideL, sideR (-1 unknown, 0 no walk,
#             1 walk); uint8 widthL, widthR (median walk width, decimetres); then n x (uint8 L, uint8 R): the walk width
#             at that sample in decimetres, 0 = no walk.
# Side L = +1, left of travel from the edge's A end (CityMeshes' side +1).
import struct, sys


def main():
    src, dst = sys.argv[1], sys.argv[2]
    b = open(src, "rb").read()
    magic, ver, ne = struct.unpack_from("<4sii", b, 0)
    if magic != b"PCWK" or ver != 1:
        raise SystemExit("not PCWK v1: " + src)
    p = 12
    out = bytearray(struct.pack("<4sii", b"PWPL", 1, ne))
    for e in range(ne):
        n, s0, _ = struct.unpack_from("<Hff", b, p); p += 10
        d, a = [], ([], [])
        for k in range(n):
            d.append(b[p] != 0); p += 1
            for side in range(2):
                _, _, w = struct.unpack_from("<HHH", b, p); p += 6
                a[side].append(w)
        data = sum(d)
        known = data >= 1 and data * 2 >= n
        verdict, width, samples = [], [], []
        for side in range(2):
            w = [a[side][k] if d[k] else -1 for k in range(n)]
            for k in range(n):
                if w[k] < 0:
                    for j in range(1, n):
                        if k - j >= 0 and d[k - j]: w[k] = a[side][k - j]; break
                        if k + j < n and d[k + j]: w[k] = a[side][k + j]; break
            w = [max(0, x) for x in w]
            s = list(w)
            for k in range(1, n - 1):
                if w[k] == 0 and w[k - 1] > 0 and w[k + 1] > 0: s[k] = (w[k - 1] + w[k + 1]) // 2
                if w[k] > 0 and w[k - 1] == 0 and w[k + 1] == 0: s[k] = 0
            if n >= 3 and w[0] > 0 and w[1] == 0: s[0] = 0
            if n >= 3 and w[n - 1] > 0 and w[n - 2] == 0: s[n - 1] = 0
            run = best = 0; ws = []
            for k in range(n):
                if s[k] > 0: run += 1; ws.append(s[k]); best = max(best, run)
                else: run = 0
            verdict.append(-1 if not known else (1 if best >= 2 or (n <= 2 and best >= 1) else 0))
            ws.sort()
            width.append(min(255, int(round(ws[len(ws) // 2] / 10))) if ws else 0)
            samples.append([min(255, int(round(x / 10))) if x > 0 else 0 for x in s])
        out += struct.pack("<HfbbBB", n, s0, verdict[0], verdict[1], width[0], width[1])
        for k in range(n):
            out += struct.pack("<BB", samples[0][k], samples[1][k])
    open(dst, "wb").write(out)
    print("walk plan: %d edges, %d bytes -> %s" % (ne, len(out), dst))


if __name__ == "__main__":
    main()

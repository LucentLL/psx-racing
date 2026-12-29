# GROUND 12-29: paving the county calls "commercial" that is a plaza on the photo, and driveways into it that are not there.
#
#   py -3 tools\city\lot_kinds.py <in charlotte_lotplan.bytes> <out charlotte_lotplan.bytes> [<list.tsv>]
#
# The county's class holds car parks and also the concrete before a building's door; survey_lots.py lays it all in asphalt and gives every polygon its
# curb cuts. Uptown's disc is sorted by a rule (lot_walks.py). Outside it a corner plaza stood as black asphalt round the building, with curb cuts between
# its street trees (Morehead at South Tryon: eight). A drive lane behind a shop is as narrow and really is asphalt, so no rule: lot_kinds.tsv names
# each one, read on the State's overhead photo (NC OneMap, latest):
#   plaza <x z inside it>    the polygon becomes kind 3 (concrete, no curb of its own) and loses all its driveways and its parking stalls
#   walk  <x z inside it>    kind 3 without stalls, its driveways stay
#   nodrive <x z of the curb cut at the street's edge>   that driveway goes, the lot stays as it is
# Lengths do not change (a kind is one byte, a driveway that goes gets polygon -1, which the game skips). Offline.
import os, struct, sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))


def inside(r, x, z):
    a, b = r, np.roll(r, -1, 0); k = (a[:, 1] > z) != (b[:, 1] > z)
    return bool((x < (b[k, 0] - a[k, 0]) * (z - a[k, 1]) / (b[k, 1] - a[k, 1]) + a[k, 0]).sum() & 1)


def main():
    a = sys.argv[1:]; mp = os.path.join(HERE, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes")
    if "--map" in a: i = a.index("--map"); mp = a[i + 1]; del a[i:i + 2]
    src, dst = a[:2]; lst = a[2] if len(a) > 2 else os.path.join(HERE, "lot_kinds.tsv")
    sys.path.insert(0, HERE); import lanes_census; from lot_walks import foot
    E = lanes_census.read_city(mp)[1]; b = bytearray(open(src, "rb").read())
    if b[:4] != b"PLOT": raise SystemExit("not a lot plan: " + src)
    gw, gh = struct.unpack_from("<ii", b, 24); p = 32 + (gw * gh + 7) // 8
    n, = struct.unpack_from("<i", b, p); p += 4; at, rings, runs = [], [], []
    for _ in range(n):
        at.append(p); nr, = struct.unpack_from("<H", b, p + 1); p += 3; R = []
        for _ in range(nr):
            m, = struct.unpack_from("<H", b, p); R.append(np.frombuffer(bytes(b[p + 2:p + 2 + 8 * m]), "<f4").reshape(-1, 2)); p += 2 + 8 * m
        rings.append(R); runs.append(p); p += 1 + 17 * b[p]
    nm, = struct.unpack_from("<i", b, p); p += 4; M = [(p + 30 * k, struct.unpack_from("<iifbffffB", b, p + 30 * k)) for k in range(nm)]
    done = dict(kinds=0, drives=0, stalls=0); bad = []
    for row in open(lst, encoding="utf-8"):
        if row.startswith("#") or not row.strip(): continue
        what, x, z, *note = row.rstrip("\n").split("\t"); x, z = float(x), float(z)
        if what in ("plaza", "walk"):
            g = [i for i in range(n) if rings[i] and len(rings[i][0]) > 2 and b[at[i]] in (1, 3) and inside(rings[i][0], x, z) and not any(inside(h, x, z) for h in rings[i][1:])]
            if len(g) != 1: bad.append((row.strip(), g)); continue
            b[at[g[0]]] = 3; done["kinds"] += 1; o = runs[g[0]]
            for k in range(b[o]): done["stalls"] += b[o + 17 * (k + 1)]; b[o + 17 * (k + 1)] = 0
            drop = [o for o, m in M if m[0] == g[0]] if what == "plaza" else []
        else:
            q = min(((np.hypot(f[0] + f[4] * (m[5] - 3) - x, f[1] + f[5] * (m[5] - 3) - z), o) for o, m in M if m[0] >= 0 for f in [foot(E, m)] if abs(f[0] - x) < 40 and abs(f[1] - z) < 40), default=(99, 0))
            if q[0] > 8: bad.append((row.strip(), "nearest %.1f m" % q[0])); continue
            drop = [q[1]]
        for o in drop: struct.pack_into("<i", b, o, -1); done["drives"] += 1
    if bad: raise SystemExit("not found: " + "; ".join(map(str, bad)))
    t = dst + ".tmp"; open(t, "wb").write(b); os.replace(t, dst); print(done, "->", dst)


if __name__ == "__main__": main()

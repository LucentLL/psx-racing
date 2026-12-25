# THE MISSING BUILDINGS OF UPTOWN (bldg144-1225, agent BLDGCLT, 2026-12-25, PSX_CITY_NEWBLD=1, OFF): twenty places inside and beside the freeway
# loop where the state's overhead photo of February 2023 shows a building and charlotte_bld.bytes has none (found by the ground vote: lawn in
# the game, a roof in the photo). The corners below were read by eye from that photo, in map metres; no photo and no survey data is in here.
#
#   py -3 tools/city/newbld.py        (numpy)
#
# writes Assets/PSXRacing/Resources/charlotte_newbld.txt (read by CityMeshes.NewBuildings.cs) and refuses an outline that crosses itself or
# stands more than OVERLAP_MAX m2 in a building the game has. HEIGHTS: from the length of the shadow in the photo where it falls on open
# ground ("shadow"), else a guess from the storeys such a building has ("guess"); 15 to 20 % is the best a shadow gives without the hour.
# A deck, a spire and a sign are not in this list: none of the twenty is a parking deck. No names, no brands: the practice hall's roof is plain.
#
# One line a building:   N h style use mat rhythm colour look kind roof roofH  x,z x,z ...      (counter-clockwise)
#        a part of it:   P minH h style use mat rhythm colour look kind roof roofH  x,z ...     (stands on the N before it)
#        a restyle:      R x,z style use mat rhythm colour look                                 (the shipped building whose middle is there)
# style, use, mat, rhythm, roof as in CityMap.Footprint; colour RRGGBB or -; look -1 or the wall's atlas column; kind 0 a building of the atlas,
# 1 windowless stone or concrete, 2 windowless sheet metal, 3 an open steel tower, 4 a cooling fan's ring, 5 an air-held hall, 6 a stone hall with tall windows.
import math, os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE)); OUT = os.path.join(ROOT, "Assets", "PSXRacing", "Resources", "charlotte_newbld.txt")
OVERLAP_MAX = 25.0
STONE, METAL, FRAME, FAN, TENT, HALL = 1, 2, 3, 4, 5, 6
PRECAST, BRICK, GRANITE, TANBRICK = 6, 4, 5, 14
B = []   # (name, line kind, fields, points)

def N(name, h, pts, style=1, use=1, mat=3, rhythm=0, col="-", look=-1, kind=0, roof=0, roofH=0.0): B.append((name, "N", (h, style, use, mat, rhythm, col, look, kind, roof, roofH), pts))
def P(name, minH, h, pts, style=1, use=1, mat=3, rhythm=0, col="C4C6C6", look=-1, kind=METAL, roof=0, roofH=0.0): B.append((name, "P", (minH, h, style, use, mat, rhythm, col, look, kind, roof, roofH), pts))
def R(name, at, style, use, mat, rhythm, col, look=-1): B.append((name, "R", (style, use, mat, rhythm, col, look), [at]))
def ring(c, r, n=16, a0=0.0): return [(c[0] + r * math.cos(a0 + 2 * math.pi * k / n), c[1] + r * math.sin(a0 + 2 * math.pi * k / n)) for k in range(n)]
def square(c, half, deg=45.0): return ring(c, half * math.sqrt(2), 4, math.radians(deg))

def silos(centres, r, step=22.5):
    """The outline round a block of touching silos: each one's arc between its two neighbours (centres counter-clockwise round the block)."""
    out = []; n = len(centres)
    for i, c in enumerate(centres):
        p, q = centres[i - 1], centres[(i + 1) % n]
        a = math.atan2(p[1] - c[1], p[0] - c[0]); b = math.atan2(q[1] - c[1], q[0] - c[0])
        while b <= a + 1e-6: b += 2 * math.pi
        # (from the point where it meets the one neighbour to the point where it meets the next; two that do not touch are joined by a straight wall)
        a += math.acos(min(1.0, math.dist(p, c) / 2 / r)); b -= math.acos(min(1.0, math.dist(q, c) / 2 / r))
        k = max(1, round(math.degrees(b - a) / step))
        out += [(c[0] + r * math.cos(a + (b - a) * j / k), c[1] + r * math.sin(a + (b - a) * j / k)) for j in range(k + 1)]
    # (the meeting point comes twice)
    return [p for i, p in enumerate(out) if math.dist(p, out[i - 1]) > 0.25]

def block(mid, deg, rows, cols, pitch):
    u = (math.cos(math.radians(deg)), math.sin(math.radians(deg))); v = (-u[1], u[0])
    at = lambda i, j: (mid[0] + u[0] * (i - (cols - 1) / 2) * pitch + v[0] * (j - (rows - 1) / 2) * pitch, mid[1] + u[1] * (i - (cols - 1) / 2) * pitch + v[1] * (j - (rows - 1) / 2) * pitch)
    return [at(i, 0) for i in range(cols)] + [at(cols - 1, j) for j in range(1, rows)] + [at(i, rows - 1) for i in range(cols - 2, -1, -1)] + [at(0, j) for j in range(rows - 2, 0, -1)]

def bar(mid, deg, length, width):
    u = (math.cos(math.radians(deg)), math.sin(math.radians(deg))); v = (-u[1], u[0]); L, W = length / 2, width / 2
    return [(mid[0] + u[0] * a + v[0] * b, mid[1] + u[1] * a + v[1] * b) for a, b in ((-L, -W), (L, -W), (L, W), (-L, W))]

# ---- 1: the long office tower, twin of the one the game has at (-3240,3880): the pair is one design, their shadows are equally long, so it takes
# the twin's height (51 m in the map; the shadow says 38 to 47) and both wear the same walls: white bands and ribbons of glass.
WHITE = "E4E6E6"
N("1 office tower, the twin", 51.0, [(-3324, 3904), (-3295.4, 3880.2), (-3279.8, 3896.3), (-3271, 3908.5), (-3264.9, 3920), (-3258, 3938.3), (-3248.2, 3955.3), (-3262.7, 3975.8)], rhythm=2, col=WHITE, look=PRECAST)
P("1 its equipment floor", 51.0, 55.0, [(-3298.1, 3898.8), (-3290, 3907), (-3281.1, 3918.6), (-3275.7, 3924.7), (-3266.8, 3942.4), (-3270.6, 3945.1), (-3287.9, 3924.7), (-3306.5, 3903.1)])
R("1 the twin itself", (-3240, 3880), 1, 1, 3, 2, WHITE, PRECAST)

# ---- 2, 3: the big church: the modern hall with its three corner turrets, the slate pyramid beside it, the lower wing with the round chapel, the east part.
LIME, SLATE = "D9D2C4", "5E656D"
N("2 church, the hall", 18.0, [(-2026.2, 4856.1), (-2020.1, 4845.9), (-2004, 4834.3), (-1999.2, 4835.2), (-1990.6, 4840.5), (-1983.7, 4849.6), (-1981.9, 4857.7), (-1996.5, 4875.1), (-1992.2, 4879.1),
                             (-2009.1, 4898), (-2023.3, 4886.1), (-2025.5, 4882.6), (-2013.1, 4868.4)], use=3, col=LIME, kind=HALL)
for k, c in enumerate([(-2009.1, 4897.2), (-1982.0, 4853.2), (-2003.9, 4835.2)]):
    P(f"2 turret {k + 1}", 0.0, 24.0, square(c, 2.7), use=3, col=LIME, kind=STONE, roof=1, roofH=4.0)
N("2 the slate pyramid", 20.0, [(-2026.2, 4857.3), (-2013.4, 4868.4), (-2025.5, 4882.3), (-2038.3, 4871.1)], use=3, col=LIME, kind=HALL, roof=1, roofH=9.0)
N("2 the lower wing", 11.0, [(-2066.9, 4928.2), (-2062.2, 4921.4), (-2056.2, 4914.2), (-2048.2, 4907.5), (-2043.7, 4900.5), (-2054.4, 4890.4), (-2050.9, 4885.9), (-2047.4, 4886.6), (-2038.2, 4877.3),
                           (-2026.2, 4887.1), (-2024.9, 4889.3), (-2014.2, 4900), (-2049.8, 4942)], use=3, col=LIME, kind=HALL)
P("2 the round chapel", 0.0, 9.0, ring((-2056.2, 4914.2), 9.1, 24), use=3, col=LIME, kind=HALL)
N("3 church, the east part", 10.0, [(-1964.4, 4912), (-1952.6, 4921.8), (-1963.3, 4938.6), (-1986, 4962), (-1997, 4953), (-2008, 4941), (-2007.5, 4936), (-1986.9, 4916.3), (-1977.8, 4923.6), (-1969.2, 4916)], use=3, col=LIME, kind=HALL)
N("3 its low row", 7.0, [(-1993.9, 4894.1), (-1969.4, 4915.8), (-1977.9, 4923.4), (-1986.9, 4916.1), (-2001.8, 4902.1)], use=3, col=LIME, kind=HALL)

# ---- 4, 5, 20: the tan office by the light rail with its rounded end, the cooling plant behind it, the low white offices on the corner.
N("4 office by the light rail", 22.0, [(-2513, 4254.5), (-2490, 4229.5), (-2486, 4228.5), (-2482.5, 4231.5), (-2443.9, 4267.5), (-2440.1, 4271.1), (-2436.9, 4274.8), (-2435.8, 4279.6), (-2437.4, 4285),
                                     (-2441.7, 4288.7), (-2454.6, 4293.5), (-2468, 4298.6), (-2510.8, 4259.5)], rhythm=2, col="CDBDA6", look=PRECAST)
N("5 cooling plant", 8.0, [(-2521.5, 4293.4), (-2502.3, 4272.2), (-2492.3, 4282), (-2510.3, 4302.6)], use=0, col="BDB7AA", kind=STONE, roofH=1.2)
for k, c in enumerate([(-2511, 4295.9), (-2515.1, 4292.2), (-2504.9, 4288.9), (-2508.9, 4285.5), (-2499, 4282.5), (-2503.1, 4278.7)]):
    P(f"5 fan {k + 1}", 6.8, 8.6, ring(c, 2.3, 20), use=0, col="A8A8A4", kind=FAN)
N("20 low white offices", 12.0, [(-2491.7, 4287.9), (-2483, 4295.9), (-2480.1, 4293), (-2470.6, 4302.3), (-2473, 4304.8), (-2464, 4313.3), (-2479.5, 4330), (-2482.6, 4327), (-2503.4, 4350), (-2500.4, 4353.2),
                               (-2508.4, 4361.8), (-2517.3, 4353.8), (-2519.9, 4356.6), (-2529.6, 4347.7), (-2526.6, 4344.5), (-2535.5, 4337), (-2522.6, 4327.9), (-2511.4, 4317.3), (-2507.1, 4304.8)], rhythm=2, col="E6E3DC", look=PRECAST)
P("20 its equipment floor", 12.0, 15.5, [(-2500.6, 4309.6), (-2496.4, 4313.9), (-2518.3, 4336.4), (-2523.2, 4331.6)])
N("20 its west wing", 5.0, [(-2539.7, 4312.8), (-2530.9, 4302.7), (-2511.6, 4317.1), (-2522.8, 4327.7)], rhythm=2, col="E6E3DC", look=PRECAST)

# ---- 6: the white podium round the foot of the tower by the light rail.
N("6 white podium", 12.0, [(-2329.8, 4304.1), (-2303.5, 4327.5), (-2311.2, 4334.8), (-2337.9, 4363.7), (-2344.6, 4362.9), (-2345.9, 4361.2), (-2345.9, 4353.2), (-2352.4, 4346.8), (-2360.1, 4346.8), (-2367.1, 4344.6),
                         (-2366.8, 4329.5), (-2344, 4303.8), (-2341.1, 4304.7), (-2335.3, 4309.9)], rhythm=2, col="ECE8E0", look=PRECAST)
P("6 stair head west", 12.0, 14.5, [(-2366, 4330.8), (-2360.4, 4326), (-2353.6, 4332), (-2359.4, 4336.9)], col="ECE8E0", kind=STONE)
P("6 stair head south", 12.0, 14.5, [(-2347.6, 4311.8), (-2341.3, 4305.6), (-2335.3, 4311.5), (-2341.2, 4317.9)], col="ECE8E0", kind=STONE)

# ---- 7: the corner tower. The low wedge behind it (the shipped building at (-2918,4289), drawn as a house) is its terrace: it takes the tower's stone.
PALE = "D9D5CB"
N("7 corner tower", 50.0, [(-2904.2, 4239.8), (-2884.8, 4266.4), (-2929.9, 4294), (-2942.9, 4263.4), (-2929.9, 4257.6), (-2916.2, 4249.4)], rhythm=1, col=PALE, look=GRANITE)
P("7 its equipment floor", 50.0, 54.0, [(-2937.4, 4274), (-2909.7, 4259), (-2905.2, 4270), (-2931.9, 4284.3)])
N("7 its lower half", 48.5, [(-2950, 4265.5), (-2943, 4263.5), (-2930, 4294), (-2933.2, 4295.6), (-2955.6, 4276.6), (-2949.6, 4268.9)], rhythm=1, col=PALE, look=GRANITE)
R("7 the terrace wedge", (-2918, 4289), 1, 1, 3, 1, PALE, GRANITE)

# ---- 8 to 11: the grain silos by the yard: two blocks of three rows of round concrete silos, five more at the east end, the galleries on top and the steel head house.
CONC, RUST = "CFC8BA", "B9AFA0"
R53 = 2.62
N("8 silos, north block", 30.0, silos(block((-2175.5, 5791.8), 28.0, 3, 6, 5.24), R53), use=0, col=CONC, kind=STONE)
P("8 its gallery", 30.0, 33.0, bar((-2175.3, 5791.6), 28.0, 29.0, 2.6), use=0, col=RUST)
N("9 silos, south block", 30.0, silos(block((-2167.9, 5772.5), 29.2, 3, 6, 5.24), R53), use=0, col=CONC, kind=STONE)
P("9 its gallery", 30.0, 32.6, bar((-2167.7, 5772.7), 29.2, 27.0, 2.2), use=0, col=RUST)
N("10 silos, the five", 30.0, silos([(-2148.5, 5803.4), (-2143.2, 5805.4), (-2139.6, 5808.9), (-2141.7, 5814.1), (-2151.2, 5810.6)], 3.0), use=0, col=CONC, kind=STONE)
P("10 its machine house", 30.0, 33.5, bar((-2145.6, 5810.6), 28.0, 4.2, 2.6), use=0, col=RUST)
N("11 head house", 40.0, [(-2200, 5787), (-2199, 5781), (-2192.2, 5781), (-2193.2, 5787.8)], use=0, col="9AA0A2", kind=FRAME)

# ---- 12: the eight-sided office by the freeway loop.
N("12 eight-sided office", 24.0, [(-2261.2, 3661.4), (-2250.1, 3661.3), (-2240.9, 3669.8), (-2240.9, 3680.8), (-2266.3, 3707.8), (-2278, 3707.9), (-2286.6, 3699.5), (-2287, 3688.5)], rhythm=2, col="D8D8D4", look=PRECAST)
P("12 its equipment floor", 24.0, 27.6, [(-2280, 3692.5), (-2256.5, 3667.8), (-2248, 3677.5), (-2270.8, 3701)], col="E6E6E4")

# ---- 13 to 15: the old commercial row: brick, flat roofs; shop fronts on the two pieces that stand at a street.
N("13 old row, street end", 8.5, [(-2417.6, 5322.4), (-2400.6, 5303.8), (-2393.2, 5310.8), (-2410.1, 5329)], style=4, use=0, mat=2)
N("13 old row, the long part", 8.0, [(-2406.1, 5301.1), (-2382.5, 5277.4), (-2371.6, 5287.1), (-2393.3, 5310.6), (-2400.6, 5303.6)], style=2, use=0, mat=2)
N("14 old row, pale roof", 6.0, [(-2421.4, 5287.6), (-2400.7, 5265.9), (-2382.6, 5277.3), (-2406.2, 5301)], style=2, use=0, mat=2)
N("15 old row, street side", 6.0, [(-2429.3, 5270.3), (-2413.6, 5250.9), (-2408.5, 5253.5), (-2407, 5261), (-2400.9, 5265.7), (-2417.3, 5281.7), (-2422.5, 5277)], style=4, use=0, mat=2)

# ---- 16: the practice hall: an air-held white roof, eaves 5 m, ridge 20 m from south-west to north-east; and its entrance wing.
N("16 practice hall", 20.0, [(-3245.9, 4930.5), (-3197.5, 4888.5), (-3148.6, 4943.1), (-3197.3, 4985.3)], use=0, col="F2F3F1", kind=TENT, roof=3, roofH=15.0)
N("16 entrance wing", 4.5, [(-3241.3, 4916.6), (-3212.5, 4891.5), (-3208.6, 4895.8), (-3237.4, 4920.9)], use=0, col="E8E8E4", kind=HALL)
# (its machine house on the south-east side is in the map already, 8 m high)

# ---- 17 to 19: the low brown-roofed school-like buildings: one floor, brick, white edge.
N("17 low slab", 5.0, [(-2195.2, 3773.1), (-2191.8, 3771.2), (-2180.2, 3769.9), (-2170.4, 3757.3), (-2175.1, 3753.1), (-2169, 3745.9), (-2163.9, 3749.4), (-2141.6, 3724.2), (-2130, 3734.1), (-2158.3, 3768), (-2161.4, 3765.5),
                      (-2166.2, 3771.9), (-2178.3, 3773.1), (-2187.6, 3784.7), (-2190.8, 3784.2), (-2193.2, 3782.1), (-2189.7, 3777.7)], style=2, use=3, mat=2, look=TANBRICK)
N("17 its passage", 3.6, [(-2139.3, 3701.6), (-2132.8, 3706.2), (-2135.1, 3710.4), (-2134.7, 3720.6), (-2138.8, 3726), (-2141.4, 3724), (-2138.1, 3719.2), (-2139.1, 3711.3), (-2143.9, 3707.6)], style=2, use=3, mat=2, look=TANBRICK)
N("18 north piece", 5.0, [(-2181.6, 3780.5), (-2170.4, 3789.8), (-2175, 3796), (-2186.7, 3786.1)], style=2, use=3, mat=2, look=TANBRICK)
N("19 square hall", 5.5, [(-2179.2, 3693), (-2160.2, 3669.6), (-2137.5, 3689.5), (-2156.5, 3711.8)], style=2, use=3, mat=2, look=TANBRICK)
N("19 the shed beside it", 3.6, [(-2178.6, 3696.9), (-2165.5, 3707.4), (-2170, 3712.3), (-2180.2, 3703.8)], style=2, use=0, mat=0, col="C9C9C4", kind=METAL)


def area(p): return 0.5 * sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))
def crosses(p):
    n = len(p); o = lambda a, b, c: (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    for i in range(n):
        for j in range(i + 2, n):
            if i == 0 and j == n - 1: continue
            a, b, c, d = p[i], p[(i + 1) % n], p[j], p[(j + 1) % n]
            if o(a, b, c) * o(a, b, d) < 0 and o(c, d, a) * o(c, d, b) < 0: return i, j
    return None
def cells(p, x0, z0, n, c):
    """The raster of polygon p on n x n cells of c m from (x0, z0): scan lines."""
    m = np.zeros((n, n), bool); k = len(p)
    for r in range(n):
        z = z0 + (r + .5) * c; xs = sorted(p[i][0] + (z - p[i][1]) / (p[(i + 1) % k][1] - p[i][1]) * (p[(i + 1) % k][0] - p[i][0]) for i in range(k) if (p[i][1] > z) != (p[(i + 1) % k][1] > z))
        for a, b in zip(xs[::2], xs[1::2]):
            i0, i1 = max(0, math.ceil((a - x0) / c - .5)), min(n, math.ceil((b - x0) / c - .5))
            if i1 > i0: m[r, i0:i1] = True
    return m

def main():
    sys.path.insert(0, HERE)
    ship = shipped(); bad = 0; lines = []; tot = 0.0; last = None
    for name, t, f, pts in B:
        if t == "R":
            d, i = min((math.dist(mid(s["pts"]), pts[0]), s["i"]) for s in ship)
            print(f"  R {name}: shipped building {i}, {d:.1f} m from the point, {ship[i]['h']:.1f} m high, style {ship[i]['style']}")
            if d > 6: bad += 1; print("    TOO FAR")
            lines.append("R " + f"{pts[0][0]:g},{pts[0][1]:g} " + " ".join(str(v) for v in f)); continue
        a = area(pts); x = crosses(pts); C = .5
        if a <= 0 or x: bad += 1; print(f"  {name}: area {a:.0f}, crosses {x} - WRONG")
        xs, zs = [p[0] for p in pts], [p[1] for p in pts]; n = int(max(max(xs) - min(xs), max(zs) - min(zs)) / C) + 4; x0, z0 = min(xs) - 1, min(zs) - 1; me = cells(pts, x0, z0, n, C); over = []
        for s in ship:
            q = s["pts"]
            if max(p[0] for p in q) < x0 or min(p[0] for p in q) > x0 + n * C or max(p[1] for p in q) < z0 or min(p[1] for p in q) > z0 + n * C: continue
            o = (me & cells(q, x0, z0, n, C)).sum() * C * C
            if o >= 2: over.append((s["i"], round(o)))
        if t == "N":
            tot += a; last = pts
            if sum(o for _, o in over) > OVERLAP_MAX: bad += 1; print("    IN A SHIPPED BUILDING")
        print(f"  {t} {name}: {a:.0f} m2, {len(pts)} corners, h {f[0] if t == 'N' else f[1]:g}" + (f", shipped buildings under it (number, m2): {over}" if over else ""))
        lines.append(t + " " + " ".join(f"{v:g}" if isinstance(v, float) else str(v) for v in f) + " " + " ".join(f"{p[0]:.2f},{p[1]:.2f}" for p in pts))
    if bad: sys.exit(f"{bad} outlines are wrong: nothing written")
    head = "# THE MISSING BUILDINGS OF UPTOWN, made by tools/city/newbld.py (the format is in its head). Outlines read from an overhead photo; heights from shadows or guessed. No names.\n"
    open(OUT, "w", encoding="ascii", newline="\n").write(head + "\n".join(lines) + "\n")
    print(f"{sum(b[1] == 'N' for b in B)} buildings, {sum(b[1] == 'P' for b in B)} parts, {sum(b[1] == 'R' for b in B)} restyled, {tot:.0f} m2 -> {OUT}")

def mid(p): return (sum(q[0] for q in p) / len(p), sum(q[1] for q in p) / len(p))
def shipped():
    import struct
    b = open(os.path.join(ROOT, "Assets", "PSXRacing", "Resources", "charlotte_bld.bytes"), "rb").read(); o = 0; out = []
    def u(f):
        nonlocal o
        v = struct.unpack_from("<" + f, b, o); o += struct.calcsize("<" + f); return v
    u("Ii"); u("4f"); n = u("i")[0]
    for i in range(n):
        sb, h, lb = u("B")[0], u("f")[0], u("B")[0]
        if lb & 128: u("3B")
        xb = u("B")[0]
        if xb & 128: u("HHhBi")
        k = u("B")[0]; v = u(f"{2 * k}f"); out.append(dict(i=i, h=h, style=sb & 127, hidden=bool(xb & 1), part=bool(xb & 2), pts=[(v[2 * j], v[2 * j + 1]) for j in range(k)]))
    assert o == len(b); return out

if __name__ == "__main__": main()

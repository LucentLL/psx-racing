# LANES-1 (12-21): how far the game's paved width is from the county's surveyed pavement, per map edge.
#
#   py -3 tools\city\lanes_census.py <charlotte_city.bytes> <county_walks.bytes> <out dir> [game_extents.bin]
#
# The game side: by default the line model's BASE extents (RoadProfiles row width, shoulders, the TAPR offset:
# LineModel.Init), which is what a steady stretch away from junction eases draws. With a 4th argument (written by
# the editor tool CityLanesDump, "PLXT" v1: per edge n, then per 10 m sample of county_walks the game's eMinus /
# ePlus as float32 pairs) the exact LineModel.Extents are used instead.
# Steady stretches only: 30 m from each junction node (3+ edges) left out, a sample at a driveway / lot opening left
# out (a game lot entrance within 8 m, or the surveyed edge 1.5 m or more beyond the median of its 2+2 neighbours).
# Writes lanes_edges.tsv (per edge) and lanes_table.txt (the table by class and profile, the 30 worst edges).
# The county's numbers never leave the scratch folder; the script holds none.
import math, os, struct, sys
from collections import defaultdict

LANE = 3.6576
PROFILES = [("tw2", 0, 2, 0.3, 0.3), ("tw3t", 0, 3, 0.3, 0.3), ("tw4", 0, 4, 0.3, 0.3), ("tw5t", 0, 5, 0.3, 0.3), ("tw6", 0, 6, 0.3, 0.3),
            ("ow1", 1, 1, 0.3, 0.3), ("ow2", 1, 2, 0.3, 0.3), ("ow3", 1, 3, 0.3, 0.3), ("ow4", 1, 4, 0.3, 0.3),
            ("ramp1", 1, 1, 0.6, 1.8), ("ramp2", 1, 2, 0.6, 1.8), ("ramp3", 1, 3, 0.6, 1.8),
            ("xw2", 1, 2, 0.9, 2.4), ("xw3", 1, 3, 0.9, 2.4), ("xw4", 1, 4, 0.9, 2.4),
            ("mw2", 1, 2, 1.2, 3.0), ("mw3", 1, 3, 1.2, 3.0), ("mw4", 1, 4, 1.2, 3.0), ("mw5", 1, 5, 1.2, 3.0), ("mw6", 1, 6, 1.2, 3.0),
            ("tw7t", 0, 7, 0.3, 0.3), ("ow5", 1, 5, 0.3, 0.3), ("xw5", 1, 5, 0.9, 2.4)]
CLS = ["0 residential", "1 tertiary", "2 secondary", "3 primary", "4 trunk", "5 motorway"]


def default_lanes(rank, link, oneway):
    if link: return 1
    return {5: 3, 4: 2 if oneway else 4, 3: 2 if oneway else 4, 2: 2, 1: 1 if oneway else 2}.get(rank, 2)


def index_for(cls, link, oneway, lanes, turn):
    if not oneway:
        n = max(2, min(6, lanes))
        if turn and n % 2 == 0 and n < 6: n += 1
        if n in (3, 5): return 1 if n == 3 else 3
        return 0 if n <= 2 else 2 if n == 4 else 4
    if link:
        if cls >= 4: return 9 + max(1, min(3, lanes)) - 1
        return 5 + max(1, min(4, lanes)) - 1
    if cls >= 4 and lanes <= 1: return 9
    if cls >= 5: return 15 + max(2, min(6, lanes)) - 2
    if cls == 4: return 12 + max(2, min(4, lanes)) - 2
    return 5 + max(1, min(4, lanes)) - 1


def read_city(path):
    b = open(path, "rb").read()
    _, ver, nsec = struct.unpack_from("<Iii", b, 0)
    tab = {}
    for i in range(nsec):
        tag, off, ln = struct.unpack_from("<4sii", b, 12 + 12 * i)
        tab[tag.decode("ascii")] = (off, ln)

    def rstr(p):
        n = sh = 0
        while True:
            c = b[p]; p += 1; n |= (c & 0x7f) << sh; sh += 7
            if not c & 0x80: break
        return b[p:p + n].decode("utf8"), p + n

    p = tab["NODE"][0]; nn, = struct.unpack_from("<i", b, p); p += 4
    nodes = [struct.unpack_from("<ff", b, p + 9 * i) for i in range(nn)]
    p = tab["NAME"][0]; ns, = struct.unpack_from("<i", b, p); p += 4
    names = []
    for i in range(ns):
        s, p = rstr(p); names.append(s)
    p = tab["EDGE"][0]; ne, = struct.unpack_from("<i", b, p); p += 4
    edges = []
    for i in range(ne):
        a, bb, nm, cls, fl, lanes, lay, _, shl, shr, spd, wid, npt = struct.unpack_from("<iiiBBBbfffBIH", b, p); p += 35
        oneway, link, turn = bool(fl & 2), bool(fl & 1), bool(fl & 16)
        lanes = max(1, lanes)
        edges.append(dict(i=i, a=a, b=bb, name=names[nm], cls=cls, link=link, oneway=oneway, bridge=bool(fl & 4), tunnel=bool(fl & 8),
                          turn=turn, roundabout=bool(fl & 32), lanes=lanes, spd=spd, npt=npt, way=wid, prof=index_for(cls, link, oneway, lanes, turn)))
    p = tab["PNTS"][0] + 4
    for e in edges:
        pts = [struct.unpack_from("<ff", b, p + 8 * k) for k in range(e["npt"])]; p += 8 * e["npt"]
        s = [0.0]
        for k in range(1, len(pts)): s.append(s[-1] + math.dist(pts[k - 1], pts[k]))
        e["pts"], e["s"], e["length"] = pts, s, s[-1]
    off = [0.0] * ne
    if "TAPR" in tab:
        p = tab["TAPR"][0]; nt, = struct.unpack_from("<i", b, p); p += 4 + nt * 24
        no, = struct.unpack_from("<i", b, p); p += 4
        for k in range(no):
            ei, o0, o1, _, _ = struct.unpack_from("<iffff", b, p + 20 * k)
            if 0 <= ei < ne: off[ei] = 0.5 * (o0 + o1)
    lent = defaultdict(list)
    if "LENT" in tab:
        p = tab["LENT"][0]; n2, = struct.unpack_from("<i", b, p); p += 4
        for k in range(n2):
            ei, s, side, half = struct.unpack_from("<ifbf", b, p); p += 13
            lent[ei].append((s, side, half))
    for e in edges:
        nm, ow, ln, shl, shr = PROFILES[e["prof"]]
        width = ln * LANE + shl + shr
        lh = (width - shl - shr) * 0.5
        e["width"], e["off"] = width, off[e["i"]]
        e["plus"], e["minus"] = lh + shl + off[e["i"]], lh + shr - off[e["i"]]
        e["pname"] = nm
        e["src"] = ("odd lanes tag -> TWLTL rule" if (not e["oneway"] and e["lanes"] % 2 == 1 and e["lanes"] >= 3) else
                    "class default (or a tag equal to it)" if e["lanes"] == default_lanes(e["cls"], e["link"], e["oneway"]) else "lanes tag")
    deg = [0] * nn
    for e in edges:
        if e["a"] != e["b"]: deg[e["a"]] += 1; deg[e["b"]] += 1
    return nodes, edges, lent, deg


def read_walks(path):
    b = open(path, "rb").read()
    magic, ver, ne = struct.unpack_from("<4sii", b, 0)
    assert magic == b"PCWK" and ver == 1
    p = 12; out = []
    for e in range(ne):
        n, s0, st = struct.unpack_from("<Hff", b, p); p += 10
        smp = []
        for k in range(n):
            d = b[p]; p += 1
            L = struct.unpack_from("<HHH", b, p)[0]; p += 6
            R = struct.unpack_from("<HHH", b, p)[0]; p += 6
            smp.append((d != 0, None if L == 65535 else L * 0.01, None if R == 65535 else R * 0.01))
        out.append((s0, st, smp))
    return out


def read_dump(path, ne):
    if not path: return None
    b = open(path, "rb").read()
    magic, ver, n = struct.unpack_from("<4sii", b, 0)
    assert magic == b"PLXT" and n == ne
    p = 12; out = []
    for e in range(ne):
        k, = struct.unpack_from("<H", b, p); p += 2
        out.append([struct.unpack_from("<ff", b, p + 8 * j) for j in range(k)]); p += 8 * k
    return out


def plan_sim(path, edges, W):
    """A PREVIEW of the switch ON from the lane plan alone (base extents: no junction eases): per edge and survey
    sample (eMinus, ePlus) = the plan's kerb line, never inside the planned lanes' band (lanes + the shift)."""
    b = open(path, "rb").read()
    magic, ver, ne = struct.unpack_from("<4sii", b, 0)
    assert magic == b"PLNP" and ne == len(edges)
    p = 12; out = []
    for ei in range(ne):
        e = edges[ei]
        fr, to, fl = struct.unpack_from("<BBB", b, p); p += (8 if fl & 8 else 3) + (2 if fl & 32 else 0)        # (v3: the line set of a photographed edge)
        s0w, stw, smp = W[ei]
        if not fl & 1:
            out.append([(e["minus"], e["plus"])] * len(smp)); continue
        n, s0 = struct.unpack_from("<Hf", b, p); p += 6
        kn = [struct.unpack_from("<hhh", b, p + 6 * k) for k in range(n + 2)]; p += 6 * (n + 2)
        pos = [0.0] + [s0 + 10.0 * k for k in range(n)] + [e["length"]]
        prof = e["prof"] if to == 255 else to
        nm, ow, ln_, shl, shr = PROFILES[prof]
        lh = ln_ * LANE * 0.5; off = e["off"] if to == 255 else 0.0
        def it(j, s):
            for k in range(1, len(pos)):
                if s <= pos[k] or k == len(pos) - 1:
                    t = (s - pos[k - 1]) / max(1e-6, pos[k] - pos[k - 1]); t = min(max(t, 0.0), 1.0)
                    return (kn[k - 1][j] + (kn[k][j] - kn[k - 1][j]) * t) / 100.0
        row = []
        for k in range(len(smp)):
            s = min(max(s0w + k * stw, 0.0), e["length"])
            sh = it(2, s)
            bandP, bandM = lh + off + sh, lh - off - sh
            gP = lh + shl + off + sh if kn[0][0] == -32768 else max(it(0, s), bandP)
            gM = lh + shr - off - sh if kn[0][1] == -32768 else max(it(1, s), bandM)
            row.append((gM, gP))
        out.append(row)
    return out


def spike(vals, k):
    v = vals[k]
    if v is None: return False
    nb = [vals[j] for j in range(k - 2, k + 3) if j != k and 0 <= j < len(vals) and vals[j] is not None]
    if len(nb) < 2: return False
    nb.sort(); m = nb[len(nb) // 2]
    return v - m >= 1.5


def main():
    city, walks, outd = sys.argv[1], sys.argv[2], sys.argv[3]
    dump_path = sys.argv[4] if len(sys.argv) > 4 else None
    os.makedirs(outd, exist_ok=True)
    nodes, edges, lent, deg = read_city(city)
    W = read_walks(walks)
    assert len(W) == len(edges), (len(W), len(edges))
    D = plan_sim(dump_path, edges, W) if dump_path and dump_path.endswith("laneplan.bytes") else read_dump(dump_path, len(edges))
    STEP = 10.0
    # per group: [steady km, within, wide, narrow, offc, other, nosurvey, shared]
    grp = defaultdict(lambda: [0.0] * 8)
    rows = []
    for e in edges:
        if e["a"] == e["b"] or e["length"] < 4 or e["bridge"] or e["tunnel"]: continue
        s0, st, smp = W[e["i"]]
        Ls = [x[1] if x[0] else None for x in smp]; Rs = [x[2] if x[0] else None for x in smp]
        jA, jB = deg[e["a"]] >= 3, deg[e["b"]] >= 3
        key = (e["cls"], e["pname"])
        c = dict(n=0, shared=0, within=0, wide=0, narrow=0, offc=0, other=0, nos=0, dL=[], dR=[], dW=[], gL=[], gR=[], sL=[], sR=[])
        for k in range(len(smp)):
            s = s0 + k * st
            if s < 0 or s > e["length"]: continue
            cut = 30.0 if e["length"] >= 90 else e["length"] / 3.0   # a short edge between junctions: its middle third
            if (jA and s < cut) or (jB and s > e["length"] - cut): continue
            if any(abs(s - ls) <= 8 + h for ls, _, h in lent.get(e["i"], [])): continue
            if D is not None and k < len(D[e["i"]]): gM, gP = D[e["i"]][k]
            else: gM, gP = e["minus"], e["plus"]
            c["n"] += 1
            L, R = Ls[k], Rs[k]
            if L is None or R is None or spike(Ls, k) or spike(Rs, k):
                if L is None or R is None: c["nos"] += 1
                else: c["n"] -= 1          # a driveway / lot opening sample: out
                continue
            dL, dR = gP - L, gM - R           # + game wider than the survey on that side
            # a one-way carriageway: a side whose survey runs 3 m or more past the game edge is pavement shared with
            # a twin carriageway, a ramp or a paved median - not this road's edge; counted apart
            if e["oneway"] and (dL <= -3.0 or dR <= -3.0):
                c["shared"] += 1; continue
            dW = dL + dR
            offc = abs(0.5 * (gP - gM) - 0.5 * (L - R))
            c["dL"].append(dL); c["dR"].append(dR); c["dW"].append(dW); c["gL"].append(gP); c["gR"].append(gM); c["sL"].append(L); c["sR"].append(R)
            if abs(dL) <= 0.5 and abs(dR) <= 0.5: c["within"] += 1
            elif dW >= 3.0: c["wide"] += 1
            elif dW <= -3.0: c["narrow"] += 1
            elif offc > 0.75: c["offc"] += 1
            else: c["other"] += 1
        if c["n"] == 0: continue
        g = grp[key]
        km = STEP / 1000.0
        g[0] += c["n"] * km; g[1] += c["within"] * km; g[2] += c["wide"] * km; g[3] += c["narrow"] * km; g[4] += c["offc"] * km; g[5] += c["other"] * km; g[6] += c["nos"] * km; g[7] += c["shared"] * km

        def med(a): a = sorted(a); return a[len(a) // 2] if a else float("nan")
        rows.append(dict(e=e, c=c, mdW=med(c["dW"]), mdL=med(c["dL"]), mdR=med(c["dR"]), gL=med(c["gL"]), gR=med(c["gR"]), sL=med(c["sL"]), sR=med(c["sR"]),
                         nsv=len(c["dW"])))
    # per edge TSV
    with open(os.path.join(outd, "lanes_edges.tsv"), "w", encoding="utf8") as f:
        f.write("edge\tname\tcls\tprofile\tlanes\tsrc\toneway\tlength_m\tsteady_samples\tsurveyed\tgame_L\tgame_R\tsurvey_L\tsurvey_R\td_L\td_R\td_width\twithin\twide\tnarrow\toffc\tother\tnosurvey\n")
        for r in rows:
            e, c = r["e"], r["c"]
            f.write(f"{e['i']}\t{e['name']}\t{e['cls']}\t{e['pname']}\t{e['lanes']}\t{e['src']}\t{int(e['oneway'])}\t{e['length']:.0f}\t{c['n']}\t{r['nsv']}\t"
                    f"{r['gL']:.2f}\t{r['gR']:.2f}\t{r['sL']:.2f}\t{r['sR']:.2f}\t{r['mdL']:.2f}\t{r['mdR']:.2f}\t{r['mdW']:.2f}\t{c['within']}\t{c['wide']}\t{c['narrow']}\t{c['offc']}\t{c['other']}\t{c['nos']}\n")
    # table
    out = []
    out.append("class / profile | steady km | compared km | within 0.5 m each side | too wide >= 3 m | too narrow >= 3 m | off-centre > 0.75 m | other | no survey | shared (one-way: twin / median) | lanes source (steady km)")
    bysrc = defaultdict(lambda: defaultdict(float))
    for r in rows:
        bysrc[(r["e"]["cls"], r["e"]["pname"])][r["e"]["src"]] += r["c"]["n"] * 0.01

    def line(label, g, srcs=""):
        cmp_ = g[0] - g[6] - g[7]
        pc = lambda v: f"{v:.1f} ({100 * v / max(cmp_, 1e-9):.0f} %)"
        return f"{label} | {g[0]:.1f} | {cmp_:.1f} | {pc(g[1])} | {pc(g[2])} | {pc(g[3])} | {pc(g[4])} | {g[5]:.1f} | {g[6]:.1f} | {g[7]:.1f} | {srcs}"
    tot = [0.0] * 8
    clsTot = defaultdict(lambda: [0.0] * 8)
    for key in sorted(grp):
        g = grp[key]
        for i in range(8): tot[i] += g[i]; clsTot[key[0]][i] += g[i]
    for cl in sorted(clsTot):
        out.append(line(f"CLASS {CLS[cl] if cl < len(CLS) else cl}", clsTot[cl]))
        for key in sorted(k for k in grp if k[0] == cl):
            g2 = grp[key]
            if g2[0] < 1.0: continue
            srcs = ", ".join(f"{s} {v:.0f}" for s, v in sorted(bysrc[key].items(), key=lambda x: -x[1]))
            out.append(line(f"   {key[1]}", g2, srcs))
    out.append(line("ALL", tot))
    out.append("")
    out.append("30 worst edges (|median width difference| x surveyed steady metres):")
    worst = sorted((r for r in rows if r["nsv"] >= 3), key=lambda r: -abs(r["mdW"]) * r["nsv"])[:30]
    for r in worst:
        e = r["e"]; x, z = e["pts"][len(e["pts"]) // 2]
        out.append(f"e{e['i']} {e['name'] or '(unnamed)'} cls {e['cls']} {e['pname']} ({e['src']}) {r['nsv'] * 10} m: game L {r['gL']:.1f} R {r['gR']:.1f} | survey L {r['sL']:.1f} R {r['sR']:.1f} | width {r['mdW']:+.1f} m at ({x:.0f}, {z:.0f})")
    out.append("")
    for want in (7716, 7717):
        for r in rows:
            if r["e"]["i"] == want:
                e, c = r["e"], r["c"]
                out.append(f"e{want} {e['name']} cls {e['cls']} {e['pname']} lanes {e['lanes']} ({e['src']}): steady {c['n']} samples, game L {r['gL']:.2f} R {r['gR']:.2f}, survey L {r['sL']:.2f} R {r['sR']:.2f}, width diff {r['mdW']:+.2f}; within {c['within']} wide {c['wide']} narrow {c['narrow']} offc {c['offc']} other {c['other']} nosurvey {c['nos']}")
    open(os.path.join(outd, "lanes_table.txt"), "w", encoding="utf8").write("\n".join(out) + "\n")
    print("\n".join(out))


if __name__ == "__main__":
    main()

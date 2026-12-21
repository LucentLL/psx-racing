# LANES-1 (12-21): the game's LANE PLAN from the county's road sides.
#
#   py -3 tools\city\lane_plan.py <charlotte_city.bytes> <county_walks.bytes> <out charlotte_laneplan.bytes> [report dir]
#
# county_walks.bytes (tools/city/county_pavement.py --walks; the county's data, never in the repo or a player) holds,
# per map edge every 10 m, the distance from the map line to the surveyed pavement edge each side. The game needs
# only its own DECISIONS, which this writes (read by CityMeshes.SurveyLanes.cs, PSX_CITY_SURVEYLANES=1):
#   - per edge a lane count no larger than the surveyed width holds at a real lane (3.0 m, 0.3 m tolerance), never
#     more than today's (the map's lanes come from the tag or the class default; a lane is only ever DROPPED, the
#     centre turn lane first: tw7t -> tw6 -> tw4 -> tw2, tw5t -> tw4, tw3t -> tw2, owN -> ow(N-1)), decided once per
#     RUN (edges joined through 2-arm nodes with one profile), on its steady samples (30 m off junction nodes, no
#     driveway spikes): the median surveyed width;
#   - per edge and 10 m the pavement edge each side the kerb should follow (cm off the map line, + = that side),
#     smoothed (median of 3), held through the junction zone from the nearest steady sample, eased no faster than
#     1 in 15 along the CHAIN (edges joined through 2-arm nodes), continuous across the chain's joints;
#   - per edge and 10 m the lanes' lateral shift (cm, + left of a->b) that puts the lane band's centre on the surveyed
#     pavement's centre (two-way streets), 0 at every junction node, eased no faster than 1 in 20 (a shifting taper).
# Scope: classes 0-3, not links, bridges, tunnels or roundabouts; one-way sides whose survey runs 3 m or more past
# today's edge (a twin carriageway / median / ramp shares the county polygon) are unknown; a two-way side 4 m past is
# unknown (a lot). Unknown samples ease back to today's edge.
# File "PLNP" v1, little-endian:
#   char[4] "PLNP"; int32 1; int32 nEdges (= the map's edges, in order)
#   per edge: uint8 fromProfile, toProfile (255 = keep the lanes); uint8 flags (1 = knots follow)
#     flags & 1: uint16 n; float32 s0 (arc of sample 0; samples every 10 m); then n + 2 knots - the A end (s = 0),
#     the n samples, the B end (s = length) - each int16 left, right, shift in cm (left / right -32768: today's edge)
# Side "left" = +1, left of travel from the edge's A end (CityMeshes' side +1, LineModel's plus).
import math, os, struct, sys
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lanes_census as LC

STEP = 10.0
REAL_LANE, LANE_TOL = 3.0, 0.3
WIDTH_SLOPE, SHIFT_SLOPE = 1.0 / 15.0, 1.0 / 20.0
JZ = 30.0
GAIN_RUN_M = 150.0
MAX_SHIFT = 2.0          # a centre further than this off the map line: the survey side is something else (unknown)
UNK = -32768
TW_DOWN = {20: 4, 4: 2, 3: 2, 2: 0, 1: 0}          # tw7t -> tw6, tw6 -> tw4, tw5t -> tw4, tw4 -> tw2, tw3t -> tw2
OW = {5: 1, 6: 2, 7: 3, 8: 4}


def lanes_of(p):
    return LC.PROFILES[p][2]


def read_splt(path):
    b = open(path, "rb").read()
    _, ver, nsec = struct.unpack_from("<Iii", b, 0)
    tab = {}
    for i in range(nsec):
        tag, off, ln = struct.unpack_from("<4sii", b, 12 + 12 * i)
        tab[tag.decode("ascii")] = (off, ln)
    nodes, edges = set(), set()
    if "SPLT" in tab:
        p = tab["SPLT"][0]; n, = struct.unpack_from("<i", b, p); p += 4
        for k in range(n):
            node, u, a, bb = struct.unpack_from("<iiii", b, p + 28 * k)
            nodes.add(node); edges.update((u, a, bb))
    return nodes, edges


def lipschitz(xs, vs, k, pin=None):
    """vs eased so |dv/dx| <= k (forward then backward clamp); pin: {index: value} held exactly."""
    v = list(vs)
    for i, val in (pin or {}).items(): v[i] = val
    for i in range(1, len(v)):
        d = k * (xs[i] - xs[i - 1]); v[i] = min(max(v[i], v[i - 1] - d), v[i - 1] + d)
        if pin and i in pin: v[i] = pin[i]
    for i in range(len(v) - 2, -1, -1):
        d = k * (xs[i + 1] - xs[i]); v[i] = min(max(v[i], v[i + 1] - d), v[i + 1] + d)
        if pin and i in pin: v[i] = pin[i]
    # a pin can leave a too-steep step after the backward pass: once more forward (pins hold)
    for i in range(1, len(v)):
        if pin and i in pin: continue
        d = k * (xs[i] - xs[i - 1]); v[i] = min(max(v[i], v[i - 1] - d), v[i - 1] + d)
    return v


CLASS_MPH = [25.0, 35.0, 40.0, 45.0, 55.0, 65.0]


def chain_mph(e):
    return e["spd"] / 1.609344 if e.get("spd") else CLASS_MPH[min(5, e["cls"])]


def med(a):
    a = sorted(a); return a[len(a) // 2] if a else None


def main():
    city, walks, dst = sys.argv[1], sys.argv[2], sys.argv[3]
    rep = sys.argv[4] if len(sys.argv) > 4 else None
    nodes, edges, lent, deg = LC.read_city(city)
    W = LC.read_walks(walks)
    assert len(W) == len(edges)
    spltNodes, spltEdges = read_splt(city)
    ne = len(edges)

    def eligible(e):
        return (e["a"] != e["b"] and e["length"] >= 4 and not e["bridge"] and not e["tunnel"] and not e["link"]
                and e["cls"] <= 3 and (e["prof"] <= 8 or e["prof"] == 20) and not e["roundabout"])

    elig = [eligible(e) for e in edges]
    nodeE = defaultdict(list)
    for e in edges:
        if e["a"] != e["b"]: nodeE[e["a"]].append(e["i"]); nodeE[e["b"]].append(e["i"])

    # ---- chains through 2-arm nodes (both arms eligible)
    seen = [False] * ne
    chains = []
    for e0 in edges:
        if not elig[e0["i"]] or seen[e0["i"]]: continue
        # walk back to a chain head
        cur, at = e0["i"], e0["a"]
        guard = 0
        while deg[at] == 2 and guard < 10000:
            o = [x for x in nodeE[at] if x != cur]
            if len(o) != 1 or not elig[o[0]] or o[0] == e0["i"]: break
            cur = o[0]; at = edges[cur]["a"] if edges[cur]["b"] == at else edges[cur]["b"]; guard += 1
        # walk forward from (cur, entering at 'at')
        ch = []; node = at
        while True:
            if seen[cur]: break
            seen[cur] = True
            fwd = edges[cur]["a"] == node
            ch.append((cur, fwd))
            far = edges[cur]["b"] if fwd else edges[cur]["a"]
            if deg[far] != 2: break
            o = [x for x in nodeE[far] if x != cur]
            if len(o) != 1 or not elig[o[0]] or seen[o[0]]: break
            cur, node = o[0], far
        chains.append(ch)

    plan = [None] * ne            # (from, to, s0, n, knots[(L, R, sh)])
    stats = defaultdict(float)
    dropLog = []

    def chain_samples(ch):
        # ---- samples in the chain frame
        x0 = 0.0
        S = []          # dict(x, ei, k, L, R, steady, jz)
        ends = []       # per chain edge: (x at its A end, x at its B end)
        for ei, fwd in ch:
            e = edges[ei]; ln = e["length"]
            s0, st, smp = W[ei]
            Ls = [x[1] if x[0] else None for x in smp]; Rs = [x[2] if x[0] else None for x in smp]
            jA, jB = deg[e["a"]] >= 3, deg[e["b"]] >= 3
            cut = JZ if ln >= 90 else ln / 3.0
            for k in range(len(smp)):
                s = s0 + k * st
                if s < 0 or s > ln: continue
                L, R = Ls[k], Rs[k]
                if L is not None and LC.spike(Ls, k): L = None
                if R is not None and LC.spike(Rs, k): R = None
                if any(abs(s - ls) <= 8 + h for ls, _, h in lent.get(ei, [])): L = R = None
                bP, bM = e["plus"], e["minus"]
                lim = 3.0 if e["oneway"] else 7.0
                hw = 0.5 * (bP + bM)          # (LANES-2) against the half width: a TAPR offset is not the survey's concern
                if L is not None and L > hw + lim: L = None
                if R is not None and R > hw + lim: R = None
                jz = (jA and s < cut) or (jB and s > ln - cut)
                x = x0 + (s if fwd else ln - s)
                cl, cr = (L, R) if fwd else (R, L)
                S.append(dict(x=x, ei=ei, k=k, s=s, L=cl, R=cr, jz=jz, fwd=fwd))
            ends.append((x0, x0 + ln) if fwd else (x0 + ln, x0))
            x0 += ln
        S.sort(key=lambda d: d["x"])

        return S, ends, x0

    # ---- the lane count, per ROAD: runs of one profile inside a chain, joined through junction nodes where the same
    # named road goes straight on with the same profile (LANES-2, the fault census: a road that gained lanes on one side
    # of a junction and not the other stepped in width at the mouth)
    CH = [chain_samples(ch) for ch in chains]
    runs = []                     # (profile, [edges], chain index)
    runOf = {}
    for ci, ch in enumerate(chains):
        for ei, fwd in ch:
            p = edges[ei]["prof"]
            if runs and runs[-1][2] == ci and runs[-1][0] == p: runs[-1][1].append(ei)
            else: runs.append((p, [ei], ci))
            runOf[ei] = len(runs) - 1
    parent = list(range(len(runs)))
    def find(a):
        while parent[a] != a: parent[a] = parent[parent[a]]; a = parent[a]
        return a
    def outdir(e, n):
        pts = e["pts"]
        if e["a"] == n: (x0_, z0_), (x1_, z1_) = pts[0], pts[min(len(pts) - 1, 1)]
        else: (x0_, z0_), (x1_, z1_) = pts[-1], pts[max(0, len(pts) - 2)]
        l = math.hypot(x1_ - x0_, z1_ - z0_) or 1.0
        return (x1_ - x0_) / l, (z1_ - z0_) / l
    for n in range(len(nodes)):
        if deg[n] < 3: continue
        es = [ei for ei in nodeE[n] if ei in runOf and edges[ei]["name"]]
        for i in range(len(es)):
            for j in range(i + 1, len(es)):
                a, b2 = edges[es[i]], edges[es[j]]
                if a["name"] != b2["name"] or a["prof"] != b2["prof"] or a["oneway"] != b2["oneway"]: continue
                da, db = outdir(a, n), outdir(b2, n)
                if da[0] * db[0] + da[1] * db[1] > -0.85: continue
                parent[find(runOf[es[i]])] = find(runOf[es[j]])
    groups = defaultdict(list)
    for ri in range(len(runs)): groups[find(ri)].append(ri)
    newProf = {}
    for e in edges: newProf[e["i"]] = e["prof"]
    for g, ris in groups.items():
        p = runs[ris[0]][0]
        eis = [ei for ri in ris for ei in runs[ri][1]]
        if any(ei in spltEdges for ei in eis): continue
        es = set(eis)
        steady = [d for ri in set(ris) for d in CH[runs[ri][2]][0] if d["ei"] in es and not d["jz"]]
        wv = [d["L"] + d["R"] for d in steady if d["L"] is not None and d["R"] is not None]
        if len(wv) < 1 or len(wv) * 2 < len(steady): continue
        Wm = med(wv)
        fit = int((Wm + LANE_TOL) / REAL_LANE)
        q = p
        if edges[eis[0]]["oneway"]:
            while lanes_of(q) > max(1, fit) and q in OW and OW[q] > 1: q -= 1
        else:
            while lanes_of(q) > max(2, fit) and q in TW_DOWN: q = TW_DOWN[q]
        # (LANES-2, the coordinator's rule) STANDARD CROSS-SECTIONS: a two-way street surveyed on both sides over a
        # steady run of 150 m or more whose width clearly holds more lanes gets them: 12.8 m or more paved = four
        # lanes, 16.5 m or more = four lanes and a centre turn lane; 9.5 - 12.8 m stays two lanes (a tagged centre
        # turn lane stays) and the extra width is parking / bike lane outside the edge line (the kerb line below).
        if not edges[eis[0]]["oneway"] and len(wv) * STEP >= GAIN_RUN_M:
            want = 3 if Wm >= 16.5 else 2 if Wm >= 12.8 else None
            if want is not None and lanes_of(want) > lanes_of(q) and not (q == 1 and want == 2):
                q = want
        if q != p:
            for ei in eis: newProf[ei] = q
            km = sum(edges[ei]["length"] for ei in eis) / 1000.0
            kind = "gain" if lanes_of(q) > lanes_of(p) else "drop"
            stats[f"{kind} {LC.PROFILES[p][0]} -> {LC.PROFILES[q][0]} km"] += km
            dropLog.append((eis, p, q, Wm, km))

    # (LANES-2, the line gate) a plan change may not make a NEW lane change at a plain 2-arm joint (the joint's taper
    # then has no record and no room: 4-65 m where MUTCD asks 70-250 m): a road group whose new lane count differs from
    # a joint neighbour's, where the original counts matched or the step grows, keeps its own lanes (until stable)
    changedG = {g: ris for g, ris in groups.items() if any(newProf[ei] != edges[ei]["prof"] for ri in ris for ei in runs[ri][1])}
    reverted = 0
    for _ in range(6):
        moved = False
        for g, ris in list(changedG.items()):
            eis = [ei for ri in ris for ei in runs[ri][1]]
            if all(newProf[ei] == edges[ei]["prof"] for ei in eis): continue
            es = set(eis); bad = False
            for ei in eis:
                e = edges[ei]
                for n in (e["a"], e["b"]):
                    if deg[n] != 2: continue
                    o = [x for x in nodeE[n] if x != ei]
                    if len(o) != 1 or o[0] in es: continue
                    oe = edges[o[0]]
                    if oe["oneway"] != e["oneway"]: continue
                    newStep = abs(lanes_of(newProf[ei]) - lanes_of(newProf[o[0]]))
                    oldStep = abs(lanes_of(e["prof"]) - lanes_of(oe["prof"]))
                    if newStep > 0 and newStep >= oldStep and not (newStep == oldStep and oldStep > 0): bad = True
            if bad:
                for ei in eis: newProf[ei] = edges[ei]["prof"]
                reverted += 1; moved = True
        if not moved: break
    stats["road groups kept (a new lane change at a joint)"] = reverted
    dropLog = [r for r in dropLog if newProf[r[0][0]] != edges[r[0][0]]["prof"]]
    for ci, ch in enumerate(chains):
        S, ends, x0 = CH[ci]
        # base extents after the plan, chain frame
        def base(ei, fwd):
            e = edges[ei]; p = newProf[ei]
            nm, ow, ln_, shl, shr = LC.PROFILES[p]
            lh = ln_ * LC.LANE * 0.5
            off = 0.0 if p != e["prof"] else e["off"]
            plus, minus = lh + shl + off, lh + shr - off
            return (plus, minus) if fwd else (minus, plus)

        bL = [base(d["ei"], d["fwd"])[0] for d in S]; bR = [base(d["ei"], d["fwd"])[1] for d in S]
        xs = [d["x"] for d in S]
        if not S: continue
        twoway = not edges[ch[0][0]]["oneway"]

        # ---- the shift (two-way): centre of the surveyed pavement less the base centre
        sh = [None] * len(S)
        # (LANES-2) one-way streets too, where both sides are surveyed (a twin's side is unknown already); a sample whose
        # surveyed CENTRE lies over MAX_SHIFT off the map line is something else (the shift itself may be larger: a TAPR offset)
        if True:
            raw = [((d["L"] - d["R"]) * 0.5 - (bL[i] - bR[i]) * 0.5) if (d["L"] is not None and d["R"] is not None and not d["jz"] and abs(d["L"] - d["R"]) * 0.5 <= MAX_SHIFT) else None for i, d in enumerate(S)]
            for i in range(len(S)):
                if raw[i] is None: continue
                nb = [raw[j] for j in range(i - 4, i + 5) if 0 <= j < len(S) and raw[j] is not None]   # (LANES-2) 90 m: no S-jogs
                sh[i] = med(nb)
        fill = lambda arr, i, lim: next((arr[j] for r in range(0, 6) for j in (i - r, i + r) if 0 <= j < len(arr) and arr[j] is not None and abs(xs[j] - xs[i]) <= lim), None)
        shv = [(fill(sh, i, 50.0) or 0.0) for i in range(len(S))]
        # pins: 0 at every junction node of the chain (its two ends unless a dead end ... the end is a node in both cases)
        X = [0.0] + xs + [x0]
        V = [0.0] + shv + [0.0]
        # (LANES-2, the line gate) the MUTCD shifting taper of the chain's fastest road: L = W S^2 / 60 to 40 mph, W S above
        mph = max(chain_mph(edges[ei]) for ei, _ in ch); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph)
        V = [0.0 if abs(v) < 0.3 else v for v in V]
        V = lipschitz(X, V, 1.0 / rate, pin={0: 0.0, len(X) - 1: 0.0})
        if max(abs(v) for v in V) < 0.25: V = [0.0] * len(X)
        shFull = V

        # ---- the pavement edges
        out = []
        for side in ("L", "R"):
            raw = [d[side] if not d["jz"] else None for d in S]
            sm = [None] * len(S)
            for i in range(len(S)):
                if raw[i] is None: continue
                nb = [raw[j] for j in range(i - 2, i + 3) if 0 <= j < len(S) and raw[j] is not None]
                sm[i] = med(nb)
            # (LANES-2, the line gate) a kerb line is smooth: the medians averaged over 50 m
            sm2 = list(sm)
            for i in range(len(S)):
                if sm[i] is None: continue
                nb = [sm[j] for j in range(i - 2, i + 3) if 0 <= j < len(S) and sm[j] is not None]
                sm2[i] = sum(nb) / len(nb)
            sm = sm2
            tv = []
            known = []
            bb = bL if side == "L" else bR
            for i in range(len(S)):
                f = fill(sm, i, 50.0)
                known.append(f is not None)
                tv.append(f if f is not None else bb[i] + (shFull[i + 1] if side == "L" else -shFull[i + 1]))
            if not any(known): out.append(None); continue
            # the chain's ends: today's base edge (+ shift) where the end sample is unknown, else held
            eA = tv[0]; eB = tv[-1]
            T = lipschitz(X, [eA] + tv + [eB], 1.0 / max(15.0, rate * 0.75))
            out.append((T, [False] + known + [False]))
        if out[0] is None and out[1] is None and max(abs(v) for v in shFull) == 0.0 and all(newProf[ei] == edges[ei]["prof"] for ei, _ in ch): continue

        # ---- back to the edges' own frames and grids
        for ei, fwd in ch:
            e = edges[ei]; ln = e["length"]; s0, st, smp = W[ei]
            xa, xb = ends[[c[0] for c in ch].index(ei)]
            def at(arr, x):
                # linear in the chain frame
                lo, hi = 0, len(X) - 1
                if x <= X[0]: return arr[0]
                if x >= X[-1]: return arr[-1]
                while hi - lo > 1:
                    m = (lo + hi) // 2
                    if X[m] <= x: lo = m
                    else: hi = m
                t = (x - X[lo]) / max(1e-6, X[hi] - X[lo]); return arr[lo] + (arr[hi] - arr[lo]) * t
            ks = [k for k in range(len(smp)) if 0 <= s0 + k * st <= ln]
            k0 = ks[0] if ks else 0
            pts = [0.0] + [s0 + k * st for k in ks] + [ln]
            knots = []
            for s in pts:
                x = (xa + s) if fwd else (xa - s)
                vL = at(out[0][0], x) if out[0] else None
                vR = at(out[1][0], x) if out[1] else None
                vS = at(shFull, x)
                if not fwd: vL, vR, vS = vR, vL, -vS
                q = lambda v: UNK if v is None else int(round(v * 20.0)) * 5
                knots.append((q(vL), q(vR), int(round(vS * 100.0))))
            frm, to = e["prof"], newProf[ei]
            plan[ei] = (frm, to if to != frm else 255, s0 + k0 * st, len(ks), knots)
            stats["edges planned"] += 1; stats["km planned"] += ln / 1000.0
            if to != frm: stats["edges with a lane dropped"] += 1

    buf = bytearray(struct.pack("<4sii", b"PLNP", 1, ne))
    for ei in range(ne):
        p = plan[ei]
        if p is None:
            buf += struct.pack("<BBB", edges[ei]["prof"], 255, 0); continue
        frm, to, s0, n, knots = p
        buf += struct.pack("<BBBHf", frm, to, 1, n, s0)
        for kn in knots: buf += struct.pack("<hhh", *kn)
    open(dst, "wb").write(buf)
    print(f"lane plan: {ne} edges, {len(buf)} bytes -> {dst}")
    for k in sorted(stats): print(f"  {k}: {stats[k]:.1f}")
    if rep:
        os.makedirs(rep, exist_ok=True)
        with open(os.path.join(rep, "laneplan_drops.tsv"), "w", encoding="utf8") as f:
            f.write("edges\tname\tcls\tfrom\tto\tsurvey_width_m\tkm\n")
            for eis, p, q, Wm, km in sorted(dropLog, key=lambda r: -r[4]):
                f.write(f"{','.join(map(str, eis))}\t{edges[eis[0]]['name']}\t{edges[eis[0]]['cls']}\t{LC.PROFILES[p][0]}\t{LC.PROFILES[q][0]}\t{Wm:.2f}\t{km:.2f}\n")


if __name__ == "__main__":
    main()

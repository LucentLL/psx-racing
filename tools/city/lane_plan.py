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
MIXED_TO_ONE = True
DEBUG_EDGES = set(int(x) for x in os.environ.get('LP_DEBUG', '').split(',') if x)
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
        return (e["a"] != e["b"] and e["length"] >= 4 and not e["tunnel"] and not e["link"]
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

    # ---- the lane count, per CHAIN (LANES-3): the edges between two real junctions (3+ arms) or dead ends keep ONE count
    # (the one their surveyed width holds over most of their length), so no 2-arm joint inside a chain ever changes lanes;
    # a chain whose end is a plain joint to a road outside the plan (a bridge, a link, a bigger class) changes only if
    # that neighbour already has the new count. A chain that already mixes counts (a tagged bay) changes only if its main
    # profile does, and then as one (the bays go: counted).
    CH = [chain_samples(ch) for ch in chains]
    newProf = {}
    for e in edges: newProf[e["i"]] = e["prof"]
    bays_gone = kept_end = 0
    for ci, ch in enumerate(chains):
        eis = [ei for ei, _ in ch]
        # (LANES-3) a split edge (an undivided road opening into carriageways) keeps its count: the chain changes only if it already has the new one
        lenBy = defaultdict(float)
        for ei in eis: lenBy[edges[ei]["prof"]] += edges[ei]["length"]
        p = max(lenBy, key=lambda k: lenBy[k]); mixed = len(lenBy) > 1
        S = CH[ci][0]
        steady = [d for d in S if not d["jz"]]
        wv = [d["L"] + d["R"] for d in steady if d["L"] is not None and d["R"] is not None]
        if len(wv) < 1 or len(wv) * 2 < len(steady): continue
        Wm = med(wv)
        fit = int((Wm + LANE_TOL) / REAL_LANE)
        q = p
        if edges[eis[0]]["oneway"]:
            while lanes_of(q) > max(1, fit) and q in OW and OW[q] > 1: q -= 1
        else:
            while lanes_of(q) > max(2, fit) and q in TW_DOWN: q = TW_DOWN[q]
        # STANDARD CROSS-SECTIONS (LANES-2, the coordinator's rule): a two-way street surveyed on both sides over a steady
        # 150 m or more: 12.8 m paved = four lanes, 16.5 m = four lanes and a centre turn lane; 9.5 - 12.8 m stays two
        # lanes (a tagged centre turn lane stays) and the extra is parking / bike lane outside the edge line
        if not edges[eis[0]]["oneway"] and len(wv) * STEP >= GAIN_RUN_M:
            want = 3 if Wm >= 16.5 else 2 if Wm >= 12.8 else None
            if want is not None and lanes_of(want) > lanes_of(q) and not (q == 1 and want == 2):
                q = want
        if DEBUG_EDGES & set(eis): print("DEBUG chain", eis[:6], "p", LC.PROFILES[p][0], "mixed", mixed, "Wm %.2f" % Wm, "wv", len(wv), "steady", len(steady), "q", LC.PROFILES[q][0])
        # (LANES-3) a mixed chain takes ONE count: the one its surveyed width holds over most of its length (bays go)
        if q == p and not (mixed and MIXED_TO_ONE): continue
        if q == p:
            # only where a run of it is plainly wrong for its own survey (Monroe Road's two-lane pieces at 18.8 m between
            # five-lane ones); a tagged turn bay that its own width holds stays, with its own taper record
            wrong = False
            runs_ = []
            for ei in eis:
                pr = edges[ei]["prof"]
                if runs_ and runs_[-1][0] == pr: runs_[-1][1].add(ei)
                else: runs_.append((pr, {ei}))
            for pr, es_ in runs_:
                if pr == p: continue
                st_ = [d for d in S if d["ei"] in es_ and not d["jz"]]
                w_ = [d["L"] + d["R"] for d in st_ if d["L"] is not None and d["R"] is not None]
                if not w_: continue
                wm_ = med(w_); f_ = int((wm_ + LANE_TOL) / REAL_LANE)
                if lanes_of(pr) > max(2 if not edges[eis[0]]["oneway"] else 1, f_): wrong = True
                if not edges[eis[0]]["oneway"] and len(w_) * STEP >= 50.0 and (wm_ >= 16.5 and lanes_of(pr) < 5 or wm_ >= 12.8 and lanes_of(pr) < 4): wrong = True
            if not wrong: continue
        if any(ei in spltEdges and edges[ei]["prof"] != q for ei in eis): continue
        ok = True
        for (ei0, fwd0), atEnd in ((ch[0], "first"), (ch[-1], "last")):
            e0 = edges[ei0]
            n = (e0["a"] if fwd0 else e0["b"]) if atEnd == "first" else (e0["b"] if fwd0 else e0["a"])
            if deg[n] != 2: continue
            o = [x for x in nodeE[n] if x != ei0]
            if len(o) == 1 and lanes_of(edges[o[0]]["prof"]) != lanes_of(q): ok = False
        if not ok: kept_end += 1; continue
        if mixed: bays_gone += 1
        for ei in eis: newProf[ei] = q
        km = sum(edges[ei]["length"] for ei in eis) / 1000.0
        kind = "gain" if lanes_of(q) > lanes_of(p) else "drop"
        stats[f"{kind} {LC.PROFILES[p][0]} -> {LC.PROFILES[q][0]} km"] += km
        dropLog.append((eis, p, q, Wm, km))
    # (LANES-3, the line gate) THROUGH a junction: where the same named road goes straight on (the line model mitres
    # it and tapers any lane change across the junction in the room there is), every chain of that road keeps one count:
    # a road whose chains were decided differently, or which meets a straight-on edge outside the plan with another
    # count, keeps its original lanes
    chainOf = {}
    for ci, ch in enumerate(chains):
        for ei, _ in ch: chainOf[ei] = ci
    parent = list(range(len(chains)))
    def find(a):
        while parent[a] != a: parent[a] = parent[parent[a]]; a = parent[a]
        return a
    def outdir(e, n):
        pts = e["pts"]
        if e["a"] == n: (x0_, z0_), (x1_, z1_) = pts[0], pts[min(len(pts) - 1, 1)]
        else: (x0_, z0_), (x1_, z1_) = pts[-1], pts[max(0, len(pts) - 2)]
        l = math.hypot(x1_ - x0_, z1_ - z0_) or 1.0
        return (x1_ - x0_) / l, (z1_ - z0_) / l
    outside = defaultdict(list)          # chain -> lane counts of straight-on edges outside the plan
    for n in range(len(nodes)):
        if deg[n] < 3: continue
        es = nodeE[n]
        for i in range(len(es)):
            for j in range(i + 1, len(es)):
                a, b2 = edges[es[i]], edges[es[j]]
                if a["oneway"] != b2["oneway"] or a["name"] != b2["name"] or not a["name"]: continue
                da, db = outdir(a, n), outdir(b2, n)
                if da[0] * db[0] + da[1] * db[1] > -0.5: continue   # (LANES-3) a road bending through a junction is still one road for its count
                ca, cb = chainOf.get(es[i]), chainOf.get(es[j])
                mainp = lambda ci: max(((edges[ei]["prof"]) for ei, _ in chains[ci]), key=lambda pr: sum(edges[ei]["length"] for ei, _ in chains[ci] if edges[ei]["prof"] == pr))
                if ca is not None and cb is not None and mainp(ca) != mainp(cb):
                    # a road that changes its lanes here already (a tagged change): not one road for the count
                    if lanes_of(a["prof"]) == lanes_of(b2["prof"]): outside[ca].append(es[j]); outside[cb].append(es[i])
                    continue
                if ca is not None and cb is not None: parent[find(ca)] = find(cb)
                elif ca is not None: outside[ca].append(es[j])
                elif cb is not None: outside[cb].append(es[i])
    grp = defaultdict(list)
    for ci in range(len(chains)): grp[find(ci)].append(ci)
    kept_through = 0
    for g, cis in grp.items():
        counts = {lanes_of(newProf[chains[ci][0][0]]) for ci in cis}
        changed = any(newProf[ei] != edges[ei]["prof"] for ci in cis for ei, _ in chains[ci])
        if not changed: continue
        if len(cis) > 1:
            # the road's ONE count, from all its chains' steady survey (the same rule as a chain's)
            lenBy = defaultdict(float)
            for ci in cis:
                for ei, _ in chains[ci]: lenBy[edges[ei]["prof"]] += edges[ei]["length"]
            pg = max(lenBy, key=lambda k: lenBy[k])
            wv = [d["L"] + d["R"] for ci in cis for d in CH[ci][0] if not d["jz"] and d["L"] is not None and d["R"] is not None]
            if wv:
                Wm = med(wv); fit = int((Wm + LANE_TOL) / REAL_LANE); qg = pg
                if edges[chains[cis[0]][0][0]]["oneway"]:
                    while lanes_of(qg) > max(1, fit) and qg in OW and OW[qg] > 1: qg -= 1
                else:
                    while lanes_of(qg) > max(2, fit) and qg in TW_DOWN: qg = TW_DOWN[qg]
                    if len(wv) * STEP >= GAIN_RUN_M:
                        want = 3 if Wm >= 16.5 else 2 if Wm >= 12.8 else None
                        if want is not None and lanes_of(want) > lanes_of(qg) and not (qg == 1 and want == 2): qg = want
                if all(not (ei in spltEdges and edges[ei]["prof"] != qg) for ci in cis for ei, _ in chains[ci]):
                    for ci in cis:
                        for ei, _ in chains[ci]: newProf[ei] = qg
                    counts = {lanes_of(qg)}
        bad = len(counts) > 1
        for ci in cis:
            for oe in outside.get(ci, []):
                if lanes_of(newProf[oe]) != lanes_of(newProf[chains[ci][0][0]]) and lanes_of(edges[oe]["prof"]) == lanes_of(edges[chains[ci][0][0]]["prof"]): bad = True
        if bad and DEBUG_EDGES & {ei for ci in cis for ei, _ in chains[ci]}:
            print("DEBUG road kept: counts", counts, "outside", [(oe, edges[oe]["name"], edges[oe]["pname"], lanes_of(edges[oe]["prof"])) for ci in cis for oe in outside.get(ci, [])], "chains", [[ei for ei, _ in chains[ci]][:3] for ci in cis][:8])
        if bad:
            kept_through += 1
            for ci in cis:
                for ei, _ in chains[ci]: newProf[ei] = edges[ei]["prof"]
    stats["roads kept (chains through a junction decided differently)"] = kept_through
    dropLog = [r for r in dropLog if newProf[r[0][0]] != edges[r[0][0]]["prof"]]
    stats["chains kept (a plain joint to a road outside the plan)"] = kept_end
    stats["chains that mixed counts made one (bays gone)"] = bays_gone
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
            eA = tv[0]; eB = tv[-1]; pins = {}
            # (LANES-3, the line gate) a chain that ends at a PLAIN joint (its neighbour outside the plan) meets it on the rule's own edge
            e0_, f0_ = ch[0]; e1_, f1_ = ch[-1]
            nA_ = edges[e0_]["a"] if f0_ else edges[e0_]["b"]; nB_ = edges[e1_]["b"] if f1_ else edges[e1_]["a"]
            if deg[nA_] == 2: eA = bb[0]; pins[0] = eA
            if deg[nB_] == 2: eB = bb[-1]; pins[len(X) - 1] = eB
            T = lipschitz(X, [eA] + tv + [eB], 1.0 / max(15.0, rate), pin=pins or None)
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
            plan[ei] = (frm, to if to != frm else 255, s0 + k0 * st, len(ks), None if e["bridge"] else knots)
            stats["edges planned"] += 1; stats["km planned"] += ln / 1000.0
            if to != frm: stats["edges with a lane dropped"] += 1

    buf = bytearray(struct.pack("<4sii", b"PLNP", 1, ne))
    for ei in range(ne):
        p = plan[ei]
        if p is None:
            buf += struct.pack("<BBB", edges[ei]["prof"], 255, 0); continue
        frm, to, s0, n, knots = p
        if knots is None:
            buf += struct.pack("<BBB", frm, to, 0); continue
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

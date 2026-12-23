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
#   - per edge and 10 m the lanes' centre (cm off the map line, + left of a->b): the surveyed pavement's centre, eased no
#     faster than the MUTCD shifting taper; at a junction the two straight-on pieces of a road meet at one place (LANES-4).
# Scope: classes 0-3, not links, bridges, tunnels or roundabouts; one-way sides whose survey runs 3 m or more past
# today's edge (a twin carriageway / median / ramp shares the county polygon) are unknown; a two-way side 4 m past is
# unknown (a lot). Unknown samples ease back to today's edge.
# File "PLNP" v3, little-endian:
#   char[4] "PLNP"; int32 3; int32 nEdges (= the map's edges, in order)
#   per edge: uint8 fromProfile, toProfile (255 = keep the lanes); uint8 flags (1 = knots follow; 2 / 4 = a parking or
#             bike lane on the left / right: that side keeps its edge line; 8 = the line set follows)
#     flags & 16 (LP_DIVIDED=1): a divided road's carriageway with its real edges, the game does not cut its kerb to the lane and 1.4 m
#     flags & 32: int16 the rule's place of its lanes off the map line in cm, + left (after the line set): one place for a run
#     flags & 64 / 128: at the a / b end the plan holds the shift of a run re-anchored at the junction: the game leaves its own out
#     flags & 8: uint8 lanes a->b, lanes b->a, centre (0 none, 1 double yellow, 2 two-way left-turn lane, 3 painted median),
#                turn-only bits a->b, b->a (bit 0 the leftmost lane): the lanes as photographed (lane_photos.tsv)
#     flags & 1: uint16 n; float32 s0 (arc of sample 0; samples every 10 m); then n + 2 knots - the A end (s = 0),
#     the n samples, the B end (s = length) - each int16 left, right, lanes' centre in cm (left / right -32768: today's edge)
# Side "left" = +1, left of travel from the edge's A end (CityMeshes' side +1, LineModel's plus).
import math, os, struct, sys
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lanes_census as LC
import turn_bays, lane_photos

STEP = 10.0
REAL_LANE, LANE_TOL = 3.0, 0.3
WIDTH_SLOPE, SHIFT_SLOPE = 1.0 / 15.0, 1.0 / 20.0
EDGE_MEETS = os.environ.get('LP_EDGEMEETS', '1') != '0'      # (LANES-15) the kerb goes straight on across a junction where the survey's does
CORNER_M = 12.0          # no survey sample nearer to a junction than this says where the kerb stands (a corner's radius)
JZ = 30.0
BRIDGE_HOLD_M = 16.0
KERB_EASE = float(os.environ.get('LP_KERB', '1.8'))      # a kerb moves no faster than 1 in (this x the MUTCD rate)
KERB_OPEN = float(os.environ.get('LP_KOPEN', '0'))       # (12-22, being measured: 1.3) opening in the direction of travel (a turn lane's bay): 1 in (this x the bay rate); 0: KERB_EASE
KERB_CLOSE = float(os.environ.get('LP_KCLOSE', '0'))     # (12-22, being measured: 1.3) closing (a lane's end): 1 in (this x the MUTCD rate); 0: KERB_EASE
KERB_SLOW = float(os.environ.get('LP_KSLOW', '0'))       # (12-22, being measured: 1.2) streets of 30 mph and less: 1 in (this x the MUTCD rate itself, 25 mph 10:1); 0: as every road (36:1 at 25 mph, and a parking bay's end ran 70 m past itself)
LANE_EASE = float(os.environ.get('LP_LANE', '2.0'))      # the lanes move sideways no faster than 1 in (this x the MUTCD rate)
KERB_TOL = float(os.environ.get('LP_KTOL', '0.25'))      # a kerb runs straight as long as it stays this near the survey (m): no weaving along its small bumps
LANE_TOL_M = float(os.environ.get('LP_LTOL', '0.30'))    # the lanes' place, the same
SKIP = os.environ.get('LP_SKIP', '')                    # edge numbers whose roads stay as they are
CHAINS = os.environ.get('LP_CHAINS', '')                # write the list of roads (chains) to this file
RELAYS = os.environ.get('LP_RELAYS', '')                # the game's list of relays (edge, end, length): the lanes stand still there
KEEP_MEDIANS = os.environ.get('LP_MEDIANS', '0') != '0'  # (12-22, being measured: 1) a divided road keeps the median it has today (0: only 0.6 m between the carriageways)
DIVIDED = os.environ.get('LP_DIVIDED', '0') != '0'       # (ROADSALL, 12-23) a divided road's inner edges at the real median (main: twin_of)
DIV_NARROW_M, DIV_MAX_M, DIV_SHIFT_M, DIV_OUT_M = 1.8, 9.0, 3.0, 4.5
DIV_RATE = float(os.environ.get('LP_DIVRATE', '0'))        # (LANES-8, the line gate) 0: a median edge follows the survey beside its lanes, without the bulges and dents that carry no lane, as slowly as any kerb; 4: 1 in 4 along every bay (as h5)
DENT_M, BULGE_CUT_M = 60.0, 250.0
ONE_PLACE = os.environ.get('LP_ONEPLACE', '1') != '0'      # (LANES-6, 12-23) pieces of one lane count share one offset (0: as before)
BULGE = os.environ.get('LP_BULGE', '1') != '0'             # (LANES-6) one side's bulge does not move the lanes (0: as before)
BULGE_M = 100.0
TAPER_KERB = os.environ.get('LP_TAPERKERB', '1') != '0'   # (LANES-8) the kerb beside a lane that opens or ends goes with the lane
SPLITCOUNT = os.environ.get('LP_SPLITCOUNT', '1') != '0' # a photograph's count is taken at a carriageway split too (the game lays the split from the two roads' own widths)
NARROWS = os.environ.get('LP_NARROWS', '1') != '0'      # a road that starts at a junction with fewer lanes than it has further on (photographed) starts with them
OPENINGS = os.environ.get('LP_OPENINGS', '1') != '0'    # a road that has its lanes sooner than the taper rule says (photographed) opens them there
CENTRE = os.environ.get('LP_CENTRE', '1') != '0'          # (LANES-8) a two-way centre lane ends in a pocket where photographed
BAYS = os.environ.get('LP_BAYS', '')                    # the game's list of merge zones (PSX_FC_WHY: <arrows>.zones.tsv): the mapped bays it lays
POCKETS = os.environ.get('LP_POCKETS', '')              # PHOTOLANES' table of turn pockets (photolanes_pockets.tsv)
JOINS = os.environ.get('LP_JOINS', '')                  # the game's list of shifts at joints (edge, end, metres): the plan carries the lanes there
HOLD_RUNS = os.environ.get('LP_HOLDRUNS', '1') != '0'      # (LANES-6) the plan carries the lanes where a run is re-anchored at a junction (0: as before)
GAIN_RUN_M = 150.0
FOUR_M = float(os.environ.get('LP_FOUR', '13.6'))
MIXED_TO_ONE = True
# (12-22, the coordinator's condition) WHERE A NEW LANE COUNT COMES FROM. A road's count changes only on a source named here:
#   halves  both carriageways of a short divided piece carry the whole road's lanes in the map and lie on top of each other (halves_of)
#   photo   somebody read the lanes off a photograph from above (tools/city/lane_photos.tsv; lane_photos.py)
#   between no photograph of the piece itself, but one of its neighbour and the same lanes on its other side, on the same pavement
#   nofit   the pavement is too narrow for the map's lanes at 2.6 m each (four real lanes stand on 10.9 m of N Graham Street)
#   width   the surveyed width alone. It is NO evidence: of the 31 roads read on 12-22 it had the lane count right on 5. Bike lanes,
#           painted medians, bays, shoulders, parking lanes and bus stops are paved as wide as lanes
# (the map's own tags are no change: the count stays). A road with a change on any other source stays as it is today, whole.
LOCAL_EDGE = int(os.environ.get('LP_LOCAL_EDGE', '0'))     # 1: an edge line on a local street as well, where its pavement is a metre wider than the lanes
SOURCES_OK = set(os.environ.get('LP_SOURCES', 'photo,between,halves').split(','))
SOURCE_LIST = os.environ.get('LP_SOURCELIST', '')       # write every changed piece with its source to this file
FIT_MIN_M = 2.6
GAIN_ALL = os.environ.get('LP_GAINALL', '1') == '1'; GAIN_LOG = os.environ.get('LP_GAINLOG', '')
DEBUG_EDGES = set(int(x) for x in os.environ.get('LP_DEBUG', '').split(',') if x)
MAX_SHIFT = 2.0          # a centre further than this off the map line: the survey side is something else (unknown)
UNK = -32768
TW_DOWN = {20: 4, 4: 2, 3: 2, 2: 0, 1: 0}          # tw7t -> tw6, tw6 -> tw4, tw5t -> tw4, tw4 -> tw2, tw3t -> tw2
OW = {5: 1, 6: 2, 7: 3, 8: 4}


def lanes_of(p):
    return LC.PROFILES[p][2]


SHIFT_REC = {}       # (edge, end) -> metres (+ left of a->b): a run re-anchored at a junction (TAPR flag 16)
TAPR_REC = []        # (edge, end, side, width, length): every lane taper the export planned


def read_splt(path):
    b = open(path, "rb").read()
    _, ver, nsec = struct.unpack_from("<Iii", b, 0)
    tab = {}
    for i in range(nsec):
        tag, off, ln = struct.unpack_from("<4sii", b, 12 + 12 * i)
        tab[tag.decode("ascii")] = (off, ln)
    nodes, edges, reach = set(), set(), {}
    if "SPLT" in tab:
        p = tab["SPLT"][0]; n, = struct.unpack_from("<i", b, p); p += 4
        for k in range(n):
            node, u, a, bb, offA, offB, rate = struct.unpack_from("<iiiifff", b, p + 28 * k)
            nodes.add(node); edges.update((u, a, bb)); reach[node] = min(180.0, max(30.5, max(10.0, rate) * max(abs(offA), abs(offB))))
    tapr = []           # (edge, end, taper?, length) - the line model's own sideways moves: lane tapers, re-anchored runs
    if "TAPR" in tab:
        p = tab["TAPR"][0]; n, = struct.unpack_from("<i", b, p); p += 4
        for k in range(n):
            ei, end, side, src, fl, dw, ln, room, off = struct.unpack_from("<iBBBBffff", b, p + 24 * k)
            tapr.append((ei, end, (fl & 16) == 0, max(30.5, ln))); TAPR_REC.append((ei, end, side, dw, ln)); (SHIFT_REC.__setitem__((ei, end), off) if fl & 16 else None)
    return nodes, edges, reach, tapr


def lipschitz(xs, vs, k, pin=None, low=False):
    """vs eased so |dv/dx| <= k (forward then backward clamp; low: never above vs, the kerb under a cap), then brought between the cones
    of the fixed places. pin: {index: value} held exactly; between two pins closer than their taper needs: the straight way across."""
    n = len(vs); v = list(vs)
    if low:
        for i in range(1, n): v[i] = min(v[i], v[i - 1] + k * (xs[i] - xs[i - 1]))
        for i in range(n - 2, -1, -1): v[i] = min(v[i], v[i + 1] + k * (xs[i + 1] - xs[i]))
    else:
        for i in range(1, n):
            d = k * (xs[i] - xs[i - 1]); v[i] = min(max(v[i], v[i - 1] - d), v[i - 1] + d)
        for i in range(n - 2, -1, -1):
            d = k * (xs[i + 1] - xs[i]); v[i] = min(max(v[i], v[i + 1] - d), v[i + 1] + d)
    if not pin: return v
    ps = sorted(pin)
    for i in range(n):
        if i in pin: v[i] = pin[i]; continue
        a = max((q for q in ps if q < i), default=None); b = min((q for q in ps if q > i), default=None)
        if a is not None and b is not None and abs(pin[a] - pin[b]) > k * (xs[b] - xs[a]):
            v[i] = pin[a] + (pin[b] - pin[a]) * (xs[i] - xs[a]) / (xs[b] - xs[a]); continue
        for q in (a, b):
            if q is None: continue
            d = k * abs(xs[i] - xs[q]); v[i] = min(max(v[i], pin[q] - d), pin[q] + d)
    return v


def lipschitz2(xs, vs, up, dn, pin=None, low=False):
    """lipschitz with one limit for a rise along xs and another for a fall: a kerb opens for a turn lane in the length a bay opens in
    (AASHTO 8:1 to 15:1) and closes over a lane's end in the MUTCD length, and which is which is the travel direction's to say."""
    if up == dn: return lipschitz(xs, vs, up, pin, low)
    n = len(vs); v = list(vs)
    for i in range(1, n):
        d = xs[i] - xs[i - 1]; v[i] = min(v[i], v[i - 1] + up * d)
        if not low: v[i] = max(v[i], v[i - 1] - dn * d)
    for i in range(n - 2, -1, -1):
        d = xs[i + 1] - xs[i]; v[i] = min(v[i], v[i + 1] + dn * d)
        if not low: v[i] = max(v[i], v[i + 1] - up * d)
    if not pin: return v
    ps = sorted(pin)
    for i in range(n):
        if i in pin: v[i] = pin[i]; continue
        a = max((q for q in ps if q < i), default=None); b = min((q for q in ps if q > i), default=None)
        if a is not None and b is not None:
            rise = pin[b] - pin[a]; L_ = xs[b] - xs[a]
            if rise > up * L_ or -rise > dn * L_: v[i] = pin[a] + rise * (xs[i] - xs[a]) / L_; continue
        lo_, hi_ = -1e9, 1e9
        if a is not None: d = xs[i] - xs[a]; lo_ = pin[a] - dn * d; hi_ = pin[a] + up * d
        if b is not None: d = xs[b] - xs[i]; lo_ = max(lo_, pin[b] - up * d); hi_ = min(hi_, pin[b] + dn * d)
        v[i] = min(max(v[i], lo_), hi_)
    return v


def bay_hosts(path, edges):
    """(LANES-8) {edge: [(left side?, s0, s1)]} where the game lays a mapped turn bay (a link beside the road) as the road's own extra lane: the game's
    list of merge zones (<arrows>.zones.tsv: node, branch, host, state) walked along the host for the bay's length. There the bay brings its own
    pavement: the plan's kerb keeps to the lanes, or the bay lies in pavement twice and loses its line, its arrows and its stop bar."""
    out = defaultdict(list)
    if not path or not os.path.exists(path): return out
    at = defaultdict(list)
    for i, e in enumerate(edges): at[e['a']].append(i); at[e['b']].append(i)
    def pts(i, frm): p = edges[i]['pts']; return p if edges[i]['a'] == frm else p[::-1]
    for l in open(path, encoding='utf-8-sig'):
        q = l.rstrip('\n').split('\t')
        if len(q) < 4 or not q[3].startswith('bay'): continue
        n, b, h = int(q[0]), int(q[1]), int(q[2]); line = []; ln = 0.0; cur, nd = b, n; seen_ = set()
        while cur is not None and cur not in seen_ and ln < 300.0:       # the bay's own way
            seen_.add(cur); line += pts(cur, nd); ln += edges[cur]['length']; nd = edges[cur]['b'] if edges[cur]['a'] == nd else edges[cur]['a']
            cur = next((o for o in at[nd] if edges[o]['way'] == edges[b]['way'] and o not in seen_), None)
        hp = pts(h, n); dx, dz = hp[-1][0] - hp[0][0], hp[-1][1] - hp[0][1]; m = line[len(line) // 2] if len(line) > 2 else line[-1]
        left = dx * (m[1] - hp[0][1]) - dz * (m[0] - hp[0][0]) > 0.0; run, cur, nd, name = 0.0, h, n, edges[h]['name']; seen_ = set()
        while cur is not None and cur not in seen_ and run < ln:
            seen_.add(cur); e = edges[cur]; fw = e['a'] == nd; k = min(e['length'], ln - run)
            out[cur].append((left == fw, 0.0 if fw else e['length'] - k, k if fw else e['length'])); run += e['length']
            nd2 = e['b'] if fw else e['a']; p = pts(cur, nd); u = (p[-1][0] - p[-2][0], p[-1][1] - p[-2][1]); best = (0.7, None)
            for o in at[nd2]:
                if o == cur or edges[o]['name'] != name or edges[o]['link'] or edges[o]['oneway'] and (edges[o]['a'] == nd2) != fw: continue
                w = pts(o, nd2); v = (w[1][0] - w[0][0], w[1][1] - w[0][1]); c = (u[0] * v[0] + u[1] * v[1]) / max(1e-6, math.hypot(*u) * math.hypot(*v))
                if c > best[0]: best = (c, o)
            cur, nd = best[1], nd2
    return out


def no_bulge(xs, vs, dent, bulge):
    """vs without inward dents shorter than `dent` metres and without outward bulges shorter than `bulge` metres (closing, then opening)."""
    def run(v, w, pick): return [pick(v[j] for j in range(len(v)) if abs(xs[j] - x) <= 0.5 * w + 0.01) for x in xs]
    v = run(run(vs, dent, max), dent, min)
    return run(run(v, bulge, min), bulge, max)


def kerb_run(mph, rate):
    """Metres along the road for one metre a kerb moves sideways."""
    if KERB_SLOW > 0 and mph <= 30.5: return max(10.0, KERB_SLOW * mph * mph / 60.0)
    return KERB_EASE * max(15.0, rate)


def bay_rate(mph): return 8.0 + 7.0 * max(0.0, min(1.0, (mph - 30.0) / 20.0))      # AASHTO Green Book 9.7.2.3, the gate's own


def taut(xs, lo, hi, v0=None, v1=None):
    """The straightest line through a tube: from gate to gate (lo[i] <= v <= hi[i] at xs[i]) the shortest path, as a string pulled tight.
    Of all the lines in the tube it has the fewest bends, the least sideways travel and the gentlest steepest place. v0 / v1: the value
    at an end, None: free (the string runs straight on into it)."""
    n = len(xs)
    if n < 2: return [0.5 * (a + b) for a, b in zip(lo, hi)]
    def free(order):
        a, b = lo[order[0]], hi[order[0]]
        for i in order[1:]:
            if lo[i] > b: return b                                     # the tube climbs away: leave it on its upper side
            if hi[i] < a: return a
            a, b = max(a, lo[i]), min(b, hi[i])
        return 0.5 * (a + b)
    if v0 is None: v0 = free(range(n))
    if v1 is None: v1 = free(range(n - 1, -1, -1))
    lo, hi = list(lo), list(hi); lo[0] = hi[0] = v0; lo[-1] = hi[-1] = v1
    pts = [(xs[0], v0)]; ax, av, i = xs[0], v0, 1; sl, sh, jl, jh = -1e9, 1e9, 0, 0
    while i < n:
        dx = xs[i] - ax
        if dx < 1e-6: i += 1; continue
        a, b = (lo[i] - av) / dx, (hi[i] - av) / dx
        if a > sh + 1e-12: j, v = jh, hi[jh]                            # it must bend up round the last upper gate
        elif b < sl - 1e-12: j, v = jl, lo[jl]
        else:
            if a >= sl: sl, jl = a, i
            if b <= sh: sh, jh = b, i
            i += 1; continue
        pts.append((xs[j], v)); ax, av, i = xs[j], v, j + 1; sl, sh, jl, jh = -1e9, 1e9, 0, 0
    pts.append((xs[-1], v1)); out, q = [], 0
    for x in xs:
        while q + 2 < len(pts) and pts[q + 1][0] < x - 1e-9: q += 1
        (x0, y0), (x1, y1) = pts[q], pts[q + 1]
        out.append(y0 + (y1 - y0) * (x - x0) / (x1 - x0) if x1 - x0 > 1e-6 else y1)
    return out


def straight(X, v, tol, pin=None, cap=None, floor=None):
    """v (a line that keeps its slope limit already) pulled straight within tol of itself; pin: {index: value} held; cap: never above; floor: never below."""
    if tol <= 0.0: return v
    lo, hi = [a - tol for a in v], [a + tol for a in v]
    if cap is not None: hi = [max(a, min(h, c)) for a, h, c in zip(v, hi, cap)]
    if floor is not None: lo = [min(a, max(l, f)) for a, l, f in zip(v, lo, floor)]
    if pin:
        for i, q in pin.items(): lo[i] = hi[i] = q
    return taut(X, lo, hi, v[0] if pin and 0 in pin else None, v[-1] if pin and len(X) - 1 in pin else None)


CLASS_MPH = [25.0, 35.0, 40.0, 45.0, 55.0, 65.0]


def chain_mph(e):
    return e["spd"] / 1.609344 if e.get("spd") else CLASS_MPH[min(5, e["cls"])]


def med(a):
    a = sorted(a); return a[len(a) // 2] if a else None


def main(today=frozenset(), sourced=None):
    city, walks, dst = sys.argv[1], sys.argv[2], sys.argv[3]
    rep = sys.argv[4] if len(sys.argv) > 4 else None
    nodes, edges, lent, deg = LC.read_city(city)
    W = LC.read_walks(walks)
    assert len(W) == len(edges)
    spltNodes, spltEdges, spltReach, taprRec = read_splt(city)
    ne = len(edges)

    def eligible(e):
        return (e["a"] != e["b"] and e["length"] >= 4 and not e["tunnel"] and not e["link"]
                and e["cls"] <= 3 and (e["prof"] <= 8 or e["prof"] == 20) and not e["roundabout"])

    elig = [eligible(e) for e in edges]
    nodeE = defaultdict(list)
    for e in edges:
        if e["a"] != e["b"]: nodeE[e["a"]].append(e["i"]); nodeE[e["b"]].append(e["i"])

    tgrid = defaultdict(list)
    for e in edges:
        if not e["oneway"] or e["link"] or e["a"] == e["b"] or not e["name"]: continue
        s_ = 0.0
        for (ax, az), (bx, bz) in zip(e["pts"], e["pts"][1:]):
            L_ = math.hypot(bx - ax, bz - az)
            if L_ > 1e-6:
                for cx in range(int(min(ax, bx) // 40), int(max(ax, bx) // 40) + 1):
                    for cz in range(int(min(az, bz) // 40), int(max(az, bz) // 40) + 1): tgrid[cx, cz].append((e["i"], ax, az, (bx - ax) / L_, (bz - az) / L_, L_, s_))
            s_ += L_
    def pt_at(e, s_):
        pts = e["pts"]
        for (ax, az), (bx, bz) in zip(pts, pts[1:]):
            L_ = math.hypot(bx - ax, bz - az)
            if L_ > 1e-6 and s_ <= L_: return ax + (bx - ax) * s_ / L_, az + (bz - az) * s_ / L_, (bx - ax) / L_, (bz - az) / L_
            s_ -= L_
        (ax, az), (bx, bz) = pts[-2], pts[-1]; L_ = math.hypot(bx - ax, bz - az) or 1.0
        return bx, bz, (bx - ax) / L_, (bz - az) / L_
    def twin_of(e, s_):
        # the other carriageway of a divided road beside place s_ of a one-way edge: (distance between the map lines, its edge, place there)
        x_, z_, tx, tz = pt_at(e, s_); best = None
        for cx in range(int(x_ // 40) - 1, int(x_ // 40) + 2):
            for cz in range(int(z_ // 40) - 1, int(z_ // 40) + 2):
                for oi, ax, az, ux, uz, L_, so in tgrid.get((cx, cz), ()):
                    if oi == e["i"] or edges[oi]["name"] != e["name"] or tx * ux + tz * uz > -0.8: continue
                    t_ = (x_ - ax) * ux + (z_ - az) * uz
                    if t_ < -0.5 or t_ > L_ + 0.5: continue
                    dl = (ax + ux * t_ - x_) * -tz + (az + uz * t_ - z_) * tx
                    if 0.0 < dl < 30.0 and (best is None or dl < best[0]): best = (dl, oi, so + max(0.0, min(L_, t_)))
        return best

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

    # (LANES-4, 12-22) roads left out of the plan by choice (LP_SKIP: a text file of edge numbers): the whole chain between two
    # junctions keeps the rule's lanes and edges, and what meets it eases back to the rule's section at the junction, as beside any
    # road the plan does not cover
    left_out = set()
    if SKIP:
        out_ = {int(q.lstrip('e')) for l_ in open(SKIP, encoding='utf-8') for q in l_.split('#')[0].replace(',', ' ').split() if q.lstrip('e').isdigit()}      # (after a #: why)
        left_out = set(out_)
        gone = [ch for ch in chains if any(ei in out_ for ei, _ in ch)]
        for ch in gone:
            for ei, _ in ch: elig[ei] = False
        chains = [ch for ch in chains if elig[ch[0][0]]]
        print('left out by choice: %d roads (chains), %d edges, %.1f km' % (len(gone), sum(len(c) for c in gone), sum(edges[ei]['length'] for c in gone for ei, _ in c) / 1000.0))
    if today:                                                       # roads whose new count would rest on their width alone
        for ch in chains:
            if any(ei in today for ei, _ in ch):
                for ei, _ in ch: elig[ei] = False
        chains = [ch for ch in chains if elig[ch[0][0]]]
    if CHAINS:                                                      # the roads as the tool sees them, for whoever chooses
        with open(CHAINS, 'w', encoding='utf-8', newline='\n') as f_:
            f_.write('chain\tin\tkm\tnodeA\tnodeB\tname\tedges\n')
            for k_, (ch, in_) in enumerate([(c, 1) for c in chains] + [(c, 0) for c in (gone if SKIP else [])]):
                (e0_, f0_), (e1_, f1_) = ch[0], ch[-1]
                f_.write('%d\t%d\t%.3f\t%d\t%d\t%s\t%s\n' % (k_, in_, sum(edges[ei]['length'] for ei, _ in ch) / 1000.0, edges[e0_]['a' if f0_ else 'b'],
                         edges[e1_]['b' if f1_ else 'a'], edges[e0_]['name'] or '-', ' '.join(str(ei) for ei, _ in ch)))
    plan = [None] * ne            # (from, to, s0, n, knots[(L, R, sh)])
    stats = defaultdict(float)
    dropLog = []

    divd = defaultdict(int)
    def chain_samples(ch):
        # ---- samples in the chain frame
        x0 = 0.0
        S = []          # dict(x, ei, k, L, R, steady, jz)
        ends = []       # per chain edge: (x at its A end, x at its B end)
        for ei, fwd in ch:
            e = edges[ei]; ln = e["length"]
            s0, st, smp = W[ei]
            Ls = [x[1] if x[0] else None for x in smp]; Rs = [x[2] if x[0] else None for x in smp]
            spikeL = {k for k in range(len(Ls)) if Ls[k] is not None and LC.spike(Ls, k)} if DIVIDED else ()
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
                rawL, rawR = L, R
                if L is not None and L > hw + lim: L = None
                if R is not None and R > hw + lim: R = None
                if DIVIDED and e["oneway"] and e["name"] and k not in spikeL:
                    # (ROADSALL, 12-23: the photograph of Fairview at Park South, 2 to 3 m of median, ours 10 m) the median side of a
                    # divided road: the survey's own median where it drew one; where it drew both carriageways as one pavement the real
                    # median is a narrow concrete one, and stands where the game's stands
                    tw_ = twin_of(e, s)
                    if tw_:
                        dl, oi, so = tw_; s1_, st1_, smp1_ = W[oi]; k1_ = int(round((so - s1_) / st1_)) if len(smp1_) else -1
                        Lo, Ro = smp1_[k1_][1:3] if 0 <= k1_ < len(smp1_) and smp1_[k1_][0] else (None, None)
                        gap_ = dl - e["plus"] - edges[oi]["plus"]
                        if rawL is not None and Lo is not None and rawL + Lo <= dl - 0.8 and rawL <= hw + DIV_MAX_M: L = rawL; divd["a median the survey drew"] += 1
                        elif (rawL is None or rawL >= dl - 1.0) and gap_ > DIV_NARROW_M + 0.4:
                            # one pavement right across: the ray from this side runs on past the other carriageway's line
                            if rawL is not None and rawL >= dl + 1.0 and 0.5 * (gap_ - DIV_NARROW_M) <= DIV_MAX_M:
                                L = e["plus"] + 0.5 * (gap_ - DIV_NARROW_M); divd["one pavement: a narrow median where the game's is"] += 1
                            else: divd["not known"] += 1
                    if R is None and rawR is not None and rawR <= hw + 7.0: R = rawR; divd["an outer edge 3 to 7 m out (a turn lane)"] += 1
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
    def four_beside(cis):
        # the same road carries four lanes or more where these chains end (a carriageway of two and more counts as half of them)
        own = {ei for ci in cis for ei, _ in chains[ci]}; nm = edges[chains[cis[0]][0][0]]["name"]
        if not nm: return False
        for ci in cis:
            for ei, _ in (chains[ci][0], chains[ci][-1]):
                for n in (edges[ei]["a"], edges[ei]["b"]):
                    for o in nodeE[n]:
                        if o not in own and edges[o]["name"] == nm and lanes_of(edges[o]["prof"]) >= (2 if edges[o]["oneway"] else 4): return True
        return False
    def road_m(cis): return sum(edges[ei]["length"] for ci in cis if ci in ownW for ei, _ in chains[ci])      # the surveyed blocks of one road
    def gain_of(Wm, cis):
        # (12-22, checked on the State's aerials) the lanes a surveyed width gives a two-way road the map gives fewer: 16.5 m four and
        # a centre turn lane; 13.6 m four (four lanes of 3.05 m and two gutters are 13.1 m); 12.8 - 13.6 m four only beside a piece
        # of the same road that has them. Atando Avenue: 12.9 and 13.4 m, two lanes in the photograph; Monroe Road: 14.1 m, four
        if all(edges[ei]["cls"] == 0 for ci in cis for ei, _ in chains[ci]): return None      # a residential street that wide has parked cars
        if Wm >= 16.5: return 3
        return 2 if Wm >= FOUR_M or Wm >= 12.8 and four_beside(cis) else None
    bays_gone = kept_end = 0; ownFit, ownW = {}, {}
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
        fit = int((Wm + LANE_TOL) / REAL_LANE); ownFit[ci] = fit; ownW[ci] = Wm
        q = p
        if edges[eis[0]]["oneway"]:
            while lanes_of(q) > max(1, fit) and q in OW and OW[q] > 1: q -= 1
        else:
            while lanes_of(q) > max(2, fit) and q in TW_DOWN: q = TW_DOWN[q]
        # STANDARD CROSS-SECTIONS (LANES-2, the coordinator's rule): a two-way street surveyed on both sides over a steady
        # 150 m or more: 13.6 m paved = four lanes, 16.5 m = four lanes and a centre turn lane (gain_of); 9.5 - 13.6 m stays two
        # lanes (a tagged centre turn lane stays) and the extra is parking / bike lane outside the edge line
        if not edges[eis[0]]["oneway"] and len(wv) * STEP >= GAIN_RUN_M:
            want = gain_of(Wm, [ci])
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
                if not edges[eis[0]]["oneway"] and len(w_) * STEP >= 50.0 and lanes_of(pr) < (lambda g_: 0 if g_ is None else lanes_of(g_))(gain_of(wm_, [ci])): wrong = True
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
    onPairs = defaultdict(list)          # chain -> (edge, edge) straight on through a junction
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
                if ca is not None: onPairs[ca].append((es[i], es[j]))
                if cb is not None and cb != ca: onPairs[cb].append((es[i], es[j]))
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
    kept_through = 0; own_ok = 0
    chainQ = dict(newProf)                                          # what each chain's own survey decided
    def count_changes(cis, prof):
        # how often the road changes its lane count along these chains (inside them, and straight on at their ends)
        c_, seen_ = 0, set()
        for ci in cis:
            for (ea, _), (eb, _) in zip(chains[ci], chains[ci][1:]): c_ += lanes_of(prof[ea]) != lanes_of(prof[eb])
            for pr_ in onPairs.get(ci, ()):
                if pr_ not in seen_: seen_.add(pr_); c_ += lanes_of(prof[pr_[0]]) != lanes_of(prof[pr_[1]])
            for (ei0, fwd0), first in ((chains[ci][0], True), (chains[ci][-1], False)):
                e0 = edges[ei0]; n = e0["a"] if fwd0 == first else e0["b"]
                if deg[n] == 2:
                    for oe in nodeE[n]:
                        if oe != ei0: c_ += lanes_of(prof[oe]) != lanes_of(prof[ei0])
        return c_
    tagged = {e["i"]: e["prof"] for e in edges}
    for g, cis in grp.items():
        counts = {lanes_of(newProf[chains[ci][0][0]]) for ci in cis}
        changed = any(newProf[ei] != edges[ei]["prof"] for ci in cis for ei, _ in chains[ci])
        if not changed and len(cis) > 1 and GAIN_ALL and not edges[chains[cis[0]][0][0]]["oneway"]:
            # (12-22) a road of short blocks: its 150 m are measured over the whole of it (Monroe Road's blocks at Buford Avenue)
            wv = [d["L"] + d["R"] for ci in cis for d in CH[ci][0] if not d["jz"] and d["L"] is not None and d["R"] is not None]
            if road_m(cis) >= GAIN_RUN_M and len(wv) >= 4:
                g_ = gain_of(med(wv), cis); changed = g_ is not None and lanes_of(g_) > max(counts)
                if changed: stats["roads of short blocks looked at for more lanes"] += 1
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
                    if road_m(cis) >= GAIN_RUN_M and len(wv) >= 4:
                        want = gain_of(Wm, cis)
                        if want is not None and lanes_of(want) > lanes_of(qg) and not (qg == 1 and want == 2):
                            # (12-22) lanes the map does not know are a guess from the width: they stand only where EVERY surveyed piece
                            # of the road is that wide (Atando Avenue: 13.2 m by a wide shoulder, 11.1 m past Leota Drive; the State
                            # aerial shows two lanes on both)
                            def thin_(w): return [ci for ci in cis if ci in ownW and ownW[ci] < (16.0 if w == 3 else 12.3) and sum(edges[ei]["length"] for ei, _ in chains[ci]) >= 60.0]
                            thin = thin_(want)
                            if thin and want == 3 and lanes_of(qg) < 4 and not thin_(2): want, thin = 2, []      # four fit all along it
                            if thin and GAIN_ALL: stats["roads not given more lanes (a piece of them is too narrow)"] += 1
                            else: qg = want
                            if GAIN_LOG: open(GAIN_LOG, 'a', encoding='utf-8').write('%s\t%s\t%d -> %d\t%.2f\t%s\t%s\n' % ('no' if thin else 'yes', edges[chains[cis[0]][0][0]]["name"], lanes_of(pg), lanes_of(want), Wm,
                                ' '.join('%.1f/%.0fm' % (ownW.get(ci, 0), sum(edges[ei]["length"] for ei, _ in chains[ci])) for ci in cis), ' '.join(str(chains[ci][0][0]) for ci in cis)))
                # (LANES-4) a piece whose own surveyed width carries the lanes it has never loses them to the rest of the road:
                # then the whole road keeps its tagged counts
                robbed = any(lanes_of(qg) < lanes_of(edges[ei]["prof"]) <= ownFit.get(ci, 0) for ci in cis for ei, _ in chains[ci])
                stats["roads kept (a piece's own width carries more lanes)"] += robbed
                if robbed: counts = {-1, -2}
                elif all(not (ei in spltEdges and edges[ei]["prof"] != qg) for ci in cis for ei, _ in chains[ci]):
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
            # (LANES-4) each piece by its own survey, where that changes the road's count no more often than the tags do; else the tags
            use = tagged
            if len(cis) > 1:
                a_, b_ = count_changes(cis, tagged), count_changes(cis, chainQ)
                if b_ <= a_: use = chainQ; own_ok += 1; kept_through -= 1
            for ci in cis:
                for ei, _ in chains[ci]: newProf[ei] = use[ei]
    stats["roads by each piece's own survey (no more changes of count than tagged)"] = own_ok
    stats["roads kept (chains through a junction decided differently)"] = kept_through
    # (ROADSALL) a piece whose turn lanes the map tags, and whose own surveyed width holds them, keeps them (tools/city/turn_bays.py)
    bays, bays_map, bays_narrow = turn_bays.keep_mapped_bays(city, edges, W, newProf, LC.PROFILES, LC.spike)
    stats["mapped turn bays kept: pieces"] = len(bays); stats["  of them on the map's word alone (not surveyed)"] = bays_map
    stats["mapped turn bays given up (the survey is too narrow)"] = bays_narrow; stats["mapped turn bays kept km"] = sum(edges[i]["length"] for i in bays) / 1000.0
    # ---- THE LANES SEEN IN A PHOTOGRAPH go before everything else, piece by piece. A photograph speaks for the piece it shows and for
    # the pieces of the same block (no junction between them) that carry the same tags on the same width
    edgeSeen, edgeNone, edgeOn, besideM = lane_photos.edge_lines(edges)

    def same_width(i, a, b):
        # the pavement of edge i outside a .. b (seen in a photograph) is as wide as inside, to a metre, on four samples of five
        s0, st, smp = W[i]; q = [(s0 + k * st, c[1] + c[2]) for k, c in enumerate(smp) if c[0] and c[1] is not None and c[2] is not None]
        ins, outs = [w for s, w in q if a <= s <= b], [w for s, w in q if not a <= s <= b]
        if not ins or len(outs) < 0.5 * (len(smp) - len(ins)): return False
        m = med(ins); return sum(abs(w - m) <= 1.0 for w in outs) >= 0.8 * len(outs)
    lset = turn_bays.read_lset(city); BAYHOST = bay_hosts(BAYS, edges)
    BAYOUT = defaultdict(list)                                      # (LANES-12) the lanes ramps add on the right of one-way pieces today (PSX_LR_BAYIN of a run with the plan off)
    if os.environ.get('LP_BAYOFF'):
        for l_ in open(os.environ['LP_BAYOFF'], encoding='utf-8'):
            q = l_.rstrip('\n').split('\t')
            if q[0].isdigit() and len(q) > 3 and float(q[3]) > 0.3: BAYOUT[int(q[0])].append((float(q[1]), float(q[3])))
    def count_now(i): p = LC.PROFILES[edges[i]["prof"]]; f, b_ = turn_bays.split_of(edges[i]["prof"], LC.PROFILES)[:2] if lset is None or p[1] else lset[i][:2]; return f, b_, p[2]
    def widths(i): s0, st, smp = W[i]; return [(s0 + k * st, c[1] + c[2]) for k, c in enumerate(smp) if c[0] and c[1] is not None and c[2] is not None]
    parts = os.environ.get("LP_PARTS", "1") == "1"
    photo = lane_photos.sections(edges, stats, same_width=same_width, today=count_now if parts else None, widths=widths); split, src, stay = {}, {}, set(); ext_m = 0.0
    def width_at(ci, ei):
        w_ = [d["L"] + d["R"] for d in CH[ci][0] if d["ei"] == ei and d["L"] is not None and d["R"] is not None]
        return med(w_) or 0.0
    if os.environ.get('LP_WIDTHS'):                                  # the surveyed pavement's width of every piece (its middle half's median), for readers
        with open(os.environ['LP_WIDTHS'], 'w', encoding='utf-8', newline='\n') as f_:
            f_.write('edge\twidth\n'); f_.writelines('%d\t%.1f\n' % (ei, width_at(ci, ei)) for ci, ch in enumerate(chains) for ei, _ in ch)
        if os.environ.get('LP_WIDTHS_ONLY'): return
    for ci, ch in enumerate(chains):
        have = [(ei, fwd) for ei, fwd in ch if ei in photo]
        if not have: continue
        for ei, fwd in ch:
            newProf[ei] = tagged[ei]
            p_ = photo.get(ei)
            if p_ is None:
                same = [(o, f_) for o, f_ in have if edges[o]["prof"] == edges[ei]["prof"] and (lset is None or sorted(lset[o]) == sorted(lset[ei]))
                        and (abs(width_at(ci, o) - width_at(ci, ei)) <= 1.5 or width_at(ci, ei) == 0.0)]
                if not same: continue
                at_ = [e_ for e_, _ in ch].index(ei); o, f_ = min(same, key=lambda q: abs([e_ for e_, _ in ch].index(q[0]) - at_))
                if photo[o]["block"] is None or lanes_of(photo[o]["block"]["prof"]) < lanes_of(photo[o]["prof"]) and lanes_of(photo[o]["block"]["prof"]) < lanes_of(edges[ei]["prof"]): continue
                p_ = dict(photo[o]["block"])
                if f_ != fwd: p_["nF"], p_["nB"], p_["tF"], p_["tB"] = p_["nB"], p_["nF"], p_["tB"], p_["tF"]
                p_["tF"] = p_["tB"] = 0; ext_m += edges[ei]["length"]
            was = (edges[ei]["prof"],) + turn_bays.split_of(edges[ei]["prof"], LC.PROFILES) if lset is None else (edges[ei]["prof"],) + tuple(lset[ei])
            if not SPLITCOUNT and ei in spltEdges and lanes_of(p_["prof"]) != lanes_of(edges[ei]["prof"]): stats["photo rows not used (the road splits there)"] += 1; continue
            if p_["prof"] == edges[ei]["prof"] and (p_["nF"], p_["nB"]) == was[1:] and p_["centre"] < 3 and ei not in photo: continue
            newProf[ei] = p_["prof"]; split[ei] = p_
            src[ei] = ("photo", lanes_of(edges[ei]["prof"]), lanes_of(p_["prof"]), width_at(ci, ei))
        # a piece nobody has photographed between a photographed one and one the map gives the SAME lanes (or another photographed one),
        # its pavement no narrower than theirs: the road does not lose its lanes for one piece (Ashley Road e8346: five lanes in the
        # photograph south of it, five in the map's tag north of it, 15.8 m like the northern one)
        for i_, (ei, fwd) in enumerate(ch):
            if ei in split or ei in photo or ei in spltEdges or edges[ei]["oneway"] or i_ == 0 or i_ == len(ch) - 1: continue
            (p0, f0), (p1, f1) = ch[i_ - 1], ch[i_ + 1]
            if not (p0 in split or p1 in split): continue
            n0, n1 = lanes_of(newProf[p0]), lanes_of(newProf[p1]); w0, w1, w = width_at(ci, p0), width_at(ci, p1), width_at(ci, ei)
            if n0 != n1 or n0 <= lanes_of(edges[ei]["prof"]) or w <= 0.0 or w < min(x_ for x_ in (w0, w1, 99.0) if x_ > 0.0) - 0.7: continue
            o, f_ = (p0, f0) if p0 in split and split[p0]["centre"] in (2, 3) or p1 not in split else (p1, f1); q_ = split[o] if o in split else None
            if q_ is None or q_["tF"] or q_["tB"]: continue
            p_ = dict(q_); p_["nF"], p_["nB"] = (q_["nF"], q_["nB"]) if f_ == fwd else (q_["nB"], q_["nF"])
            newProf[ei] = p_["prof"]; split[ei] = p_; ext_m += edges[ei]["length"]
            src[ei] = ("between", lanes_of(edges[ei]["prof"]), lanes_of(p_["prof"]), w)
    # (LANES-9) a short divided piece whose two halves each carry the lanes of the WHOLE road (the map's tag counted both ways): the two
    # carriageways lie on top of each other and their paint crosses (South Boulevard e16714 / e18510: four lanes each, 7 m apart, the
    # photograph has two each side of a narrow island). Each half takes its share of the road that goes on past the piece
    if os.environ.get('LP_HALVES', '1') != '0':
        where = {ei: (ci, fwd) for ci, ch in enumerate(chains) for ei, fwd in ch}; ends = defaultdict(list); at_n = defaultdict(list)
        for ei, e_ in enumerate(edges):
            at_n[e_["a"]].append(ei); at_n[e_["b"]].append(ei)
            if e_["oneway"] and e_["pname"][:2] == "ow": ends[e_["a"], e_["b"]].append(ei)
        for (a_, b_), es_ in sorted(ends.items()):
            if a_ >= b_ or len(es_) != 1 or len(ends.get((b_, a_), ())) != 1: continue
            i, j = es_[0], ends[b_, a_][0]; P_, Q_ = edges[i]["pts"], edges[j]["pts"]; m_ = P_[len(P_) // 2] if len(P_) > 2 else ((P_[0][0] + P_[-1][0]) / 2, (P_[0][1] + P_[-1][1]) / 2)
            apart = min(math.hypot(m_[0] - (u[0] + (v[0] - u[0]) * t), m_[1] - (u[1] + (v[1] - u[1]) * t)) for u, v in zip(Q_, Q_[1:]) for t in
                        [max(0.0, min(1.0, ((m_[0] - u[0]) * (v[0] - u[0]) + (m_[1] - u[1]) * (v[1] - u[1])) / max(1e-9, (v[0] - u[0]) ** 2 + (v[1] - u[1]) ** 2)))])
            on_ = [lanes_of(newProf[o]) for n_ in (a_, b_) for o in at_n[n_] if not edges[o]["oneway"] and edges[o]["name"] == edges[i]["name"]]
            if not on_ or max(edges[i]["length"], edges[j]["length"]) > 200.0: continue
            both = lanes_of(newProf[i]) + lanes_of(newProf[j])
            for ei in (i, j):
                have = lanes_of(newProf[ei]); share = max(1, (max(on_) + 1) // 2)
                if ei in photo or have <= share or apart > both * 1.83 + 0.5: continue
                newProf[ei] = lane_photos.OW[share]; split[ei] = dict(prof=lane_photos.OW[share], nF=share, nB=0, centre=0, tF=0, tB=0)
                src[ei] = ("halves", have, share, width_at(*(where[ei][0], ei)) if ei in where else 0.0); stats["halves that carried the whole road's lanes"] += 1
    stats["photographed lanes: pieces"] = len(split); stats["photographed lanes: km"] = sum(edges[ei]["length"] for ei in split) / 1000.0
    stats["photographed lanes: of it the rest of the same block km"] = ext_m / 1000.0
    # ---- the source of every other changed count; a road that changes on its width alone stays as it is today
    for g, cis in grp.items():
        for ci in cis:
            eis_ = [ei for ei, _ in chains[ci]]; w_ = defaultdict(list)
            if any(ei in photo for ei in eis_): continue
            for d in CH[ci][0]:
                if d["L"] is not None and d["R"] is not None: w_[edges[d["ei"]]["prof"]].append(d["L"] + d["R"])
            for ei in eis_:
                a_, b_ = lanes_of(edges[ei]["prof"]), lanes_of(newProf[ei])
                if a_ == b_ or ei in split: continue
                wm_ = med(w_[edges[ei]["prof"]]) or 0.0
                src[ei] = ("nofit" if b_ < a_ and 0.0 < wm_ < FIT_MIN_M * a_ else "width", a_, b_, wm_)
        cis = [ci for ci in cis if not any(ei in photo for ei, _ in chains[ci])]
        for ci in cis:                                              # a tagged bay of a road that keeps its count otherwise: the map's word stands
            es_ = [ei for ei, _ in chains[ci]]
            if any(ei in src and src[ei][0] not in SOURCES_OK for ei in es_) and len({edges[ei]["prof"] for ei in es_}) > 1 \
               and sum(edges[ei]["length"] for ei in es_ if ei not in src) > 0.5 * sum(edges[ei]["length"] for ei in es_):
                for ei in es_: newProf[ei] = tagged[ei]; src.pop(ei, None)
        if any(ei in src and src[ei][0] not in SOURCES_OK for ci in cis for ei, _ in chains[ci]): stay |= {ei for ci in cis for ei, _ in chains[ci]}
    sourced = dict(sourced or {}); sourced.update({ei: v_ for ei, v_ in src.items() if ei in stay})
    if stay:
        print('stay as today (the new lane count rests on the width alone): %d pieces, %.1f km' % (len(stay), sum(edges[ei]["length"] for ei in stay) / 1000.0), flush=True)
        return main(today | stay, sourced)
    sourced.update(src)
    if SOURCE_LIST:
        with open(SOURCE_LIST, 'w', encoding='utf-8', newline='\n') as f_:
            f_.write('edge\tname\tclass\tlanes map\tlanes new\twidth\tsource\tin the plan\tm\n')
            for ei, (k_, a_, b_, wm_) in sorted(sourced.items()):
                f_.write('%d\t%s\t%d\t%d\t%d\t%.1f\t%s\t%s\t%.0f\n' % (ei, edges[ei]["name"] or '-', edges[ei]["cls"], a_, b_, wm_, k_, 'no, as today' if ei in today else 'yes', edges[ei]["length"]))
    for ei, (k_, a_, b_, wm_) in sourced.items(): stats['lane count changed, source %s (%s) km' % (k_, 'left as today' if ei in today else 'in the plan')] += edges[ei]["length"] / 1000.0
    stats['km left as today with their roads (width only)'] = sum(edges[ei]["length"] for ei in today) / 1000.0
    dropLog = [r for r in dropLog if newProf[r[0][0]] != edges[r[0][0]]["prof"]]
    stats["chains kept (a plain joint to a road outside the plan)"] = kept_end
    stats["chains that mixed counts made one (bays gone)"] = bays_gone
    # ==================================================================================================================
    # (LANES-4) THE PAVEMENT AND THE LANES' PLACE. The game lays its junctions from this plan now, so nothing goes back to the
    # rule's edges at a junction: a road keeps its surveyed edges and its lanes' place to the node, and where the same road goes
    # straight on through it the two pieces' lanes meet at ONE place (the mean of the two), held over NODE_HOLD_M each side.
    # Only a neighbour the plan does not cover (a link, a bridge, a freeway straight on; the undivided road at a split) is met on
    # the rule's own line.
    # ==================================================================================================================
    for ci, ch in enumerate(chains):
        S, ends, x0 = CH[ci]
        extra = []
        for (ei, fwd), (xa, xb) in zip(ch, ends):
            if edges[ei]["bridge"]:
                for x_ in (min(xa, xb), max(xa, xb)): extra.append(dict(x=x_, ei=ei, k=None, s=0.0, L=None, R=None, jz=True, fwd=fwd))
        for d in S: d["br"] = edges[d["ei"]]["bridge"]
        for d in extra: d["br"] = True
        # (LANES-4) a deck is drawn a few metres past its map end: the approach keeps the bridge's own section that far
        brx = [(min(xa, xb) - BRIDGE_HOLD_M, max(xa, xb) + BRIDGE_HOLD_M) for (ei, fwd), (xa, xb) in zip(ch, ends) if edges[ei]["bridge"]]
        for end in (0, 1):
            ei, fwd = ch[0] if end == 0 else ch[-1]; n = (edges[ei]["a"] if fwd else edges[ei]["b"]) if end == 0 else (edges[ei]["b"] if fwd else edges[ei]["a"])
            if deg[n] == 2 and any(o != ei and edges[o]["bridge"] for o in nodeE[n]): brx.append((-1.0, BRIDGE_HOLD_M) if end == 0 else (x0 - BRIDGE_HOLD_M, x0 + 1.0))
        for d in S:
            if any(a_ <= d["x"] <= b_ for a_, b_ in brx): d["br"] = True
        if extra: S.extend(extra); S.sort(key=lambda d: d["x"])

    # (LANES-6, 12-23) ONE PLACE FOR THE LANES OF A RUN. The map gives a road that opens a lane on one side an offset of half a lane
    # (its OSM line stays on the through lanes); a road whose count changes here lost it, and its neighbour with the same lanes kept
    # it, so every line jumped half a lane at their joint (18 joints, all beside photographed pieces: Steele Creek Road, Sardis Road,
    # Matthews-Mint Hill Road, Ashley Road, Nations Ford Road ...). Pieces of one count that meet at plain joints share one offset
    # now, the one most of their length has.
    # (LANES-11, 12-23) WHERE A LANE IS NOT THERE YET. A block that starts at a junction with two lanes and ends in four (North Tryon e2269:
    # 470 of its 578 m) has no joint for a taper to stand at; the photographs give the place where each lane opens, and the plan takes it there
    # (trailer kinds 10 .. 13): the lanes' middle, the kerb's rule edge and the game's lines all follow the lanes that are there.
    def kerb_moves(ei, end, m):
        s0, st, smp = W[ei]; ln = edges[ei]["length"]; a_, b_ = [], []
        for k, c in enumerate(smp):
            if not c[0] or c[1] is None or c[2] is None: continue
            x = s0 + k * st if end == 0 else ln - s0 - k * st; (a_ if x < m - 10.0 else b_ if x > m + 2.0 else []).append((c[1], c[2]))
        if len(a_) < 2 or len(b_) < 2: return None
        dL, dR = (med([q[k] for q in b_]) - med([q[k] for q in a_]) for k in (0, 1))
        return None if abs(dL - dR) < 1.0 else 0 if dL > dR else 1
    NARROW = lane_photos.narrow_starts(os.environ.get('LP_STRIPS', ''), edges, split, kerb_moves) if NARROWS else {}
    def missing(ei, s):
        # the width of the lanes that are not there yet at place s of edge ei: (left, right) of a -> b
        L = R = 0.0
        for end in (0, 1):
            x = s if end == 0 else edges[ei]["length"] - s; w = [0.0, 0.0, 0.0]
            for sd, n, m in NARROW.get((ei, end), ()):
                t_ = min(m, max(12.0, n * LC.LANE * bay_rate(chain_mph(edges[ei])))); w[sd] = max(w[sd], n * LC.LANE * max(0.0, min(1.0, (m - x) / t_)))
            L = max(L, w[0] + 0.5 * w[2]); R = max(R, w[1] + 0.5 * w[2])
        return L, R
    offN = {ei: (0.0 if newProf[ei] != edges[ei]["prof"] else edges[ei]["off"]) for ei in range(ne)}; offSet = set()
    if ONE_PLACE:
        for ch in chains:
            runs_ = []
            for ei, fwd in ch:
                if runs_ and newProf[runs_[-1][-1][0]] == newProf[ei]: runs_[-1].append((ei, fwd))
                else: runs_.append([(ei, fwd)])
            for r_ in runs_:
                if not any(newProf[ei] != edges[ei]["prof"] for ei, _ in r_): continue
                votes = defaultdict(float)
                for ei, fwd in r_: votes[round(offN[ei] * (1 if fwd else -1), 2)] += edges[ei]["length"]
                if len(votes) < 2: continue
                w_ = max(votes, key=votes.get); w_ = next(offN[ei] * (1 if fwd else -1) for ei, fwd in r_ if abs(offN[ei] * (1 if fwd else -1) - w_) < 0.02)
                for ei, fwd in r_:
                    v_ = w_ * (1 if fwd else -1)
                    if abs(v_ - offN[ei]) > 0.02: offN[ei] = v_; offSet.add(ei)
        stats["pieces whose lanes keep the place of the pieces beside them"] = len(offSet)

    base = {}
    for ci, ch in enumerate(chains):
        S, ends, x0 = CH[ci]
        if not S: continue
        def ext(ei, fwd):
            e = edges[ei]; p_ = newProf[ei]
            nm, ow, ln_, shl, shr = LC.PROFILES[p_]
            lh = ln_ * LC.LANE * 0.5
            off = offN[ei]
            plus, minus = lh + shl + off, lh + shr - off
            return (plus, minus) if fwd else (minus, plus)
        base[ci] = [ext(d["ei"], d["fwd"]) for d in S]
    # the same edge with the lanes' own tapers in it: beside a joint where a lane opens or ends the wide piece starts at the narrow
    # one's width and has its own after the taper (the kerb's fixed places at bridges and splits stand on THIS edge)
    baseK = {ci: list(B) for ci, B in base.items()}; hereW = {}       # hereW: (chain, sample) -> the width missing on the chain's left, right
    if NARROW:
        thin = {ei for ei, _ in NARROW}
        for ci in base:
            for i, d in enumerate(CH[ci][0]):
                if d["ei"] not in thin: continue
                m_ = missing(d["ei"], d["s"]); m_ = m_ if d["fwd"] else m_[::-1]
                if max(m_) > 0.01: hereW[ci, i] = m_; baseK[ci][i] = tuple(b_ - q_ for b_, q_ in zip(baseK[ci][i], m_))
        stats["road ends where a lane is not there yet, as photographed"] = len(NARROW); stats["  samples in them"] = len(hereW)
    whereB = {}
    for ci, ch in enumerate(chains):
        if ci in base:
            for (ei, fwd), (xa, xb) in zip(ch, CH[ci][1]): whereB[ei] = (ci, fwd, xa, xb)
    def narrow(ei, end, side, dw, ln):
        ci, fwd, xa, xb = whereB[ei]; x_ = xa if end == 0 else xb; d_ = 1.0 if (xb > xa) == (end == 0) else -1.0; k_ = 0 if (side == 0) == fwd else 1
        for i, d in enumerate(CH[ci][0]):
            t_ = (d["x"] - x_) * d_
            if t_ < 0.0 or t_ >= ln or newProf[d["ei"]] != newProf[ei]: continue
            v = list(baseK[ci][i]); v[k_] = min(v[k_], base[ci][i][k_] - dw * (1.0 - t_ / ln)); baseK[ci][i] = tuple(v)
    for ei, end, side, dw, ln in TAPR_REC:
        if ei in whereB and ln > 1.0 and 0.0 < dw and newProf[ei] == edges[ei]["prof"]: narrow(ei, end, side, dw, ln)
    for n in range(len(nodes)):
        if deg[n] != 2 or len(nodeE[n]) != 2: continue
        a_, b_ = nodeE[n]; la, lb = lanes_of(newProf[a_]), lanes_of(newProf[b_])
        if la == lb or (newProf[a_] == edges[a_]["prof"] and newProf[b_] == edges[b_]["prof"]): continue
        w_, n_ = (a_, b_) if la > lb else (b_, a_)
        if w_ not in whereB: continue
        def sides(ei, into):
            e = edges[ei]; p_ = newProf[ei]; nm, ow, ln_, shl, shr = LC.PROFILES[p_]; lh = ln_ * LC.LANE * 0.5; off = offN[ei]
            pl_, mi_ = lh + shl + off, lh + shr - off
            return (pl_, mi_) if ((e["b"] == n) if into else (e["a"] == n)) else (mi_, pl_)
        W2, N2 = sides(w_, False), sides(n_, True); mph = chain_mph(edges[w_]); r_ = mph * mph / 60.0 if mph <= 40 else mph; out_ = edges[w_]["a"] == n
        for k_ in (0, 1):
            dw = W2[k_] - N2[k_]
            if dw > 0.3: narrow(w_, 0 if out_ else 1, k_ if out_ else 1 - k_, dw, min(170.0, dw * r_))

    def fillv(arr, xs, i, lim):
        return next((arr[j] for r in range(0, 6) for j in (i - r, i + r) if 0 <= j < len(arr) and arr[j] is not None and abs(xs[j] - xs[i]) <= lim), None)

    # ---- the straight-on partner of a chain's end at a junction: (other chain, its end, planned?) - each other's most opposite arm
    def best_opp(ei, n):
        a_ = edges[ei]; da = outdir(a_, n); best, bd = None, -0.85
        for oi in nodeE[n]:
            if oi == ei: continue
            o = edges[oi]
            if o["a"] == o["b"] or (o["link"] and not a_["link"]): continue
            do = outdir(o, n); d = da[0] * do[0] + da[1] * do[1]
            if d < bd: bd, best = d, oi
        return best

    def node_of(ci, end):
        ei, fwd = chains[ci][0] if end == 0 else chains[ci][-1]; e = edges[ei]
        return (e["a"] if fwd else e["b"]) if end == 0 else (e["b"] if fwd else e["a"])

    # the game's own test (CityMeshes.ComputeTrimsCore): a node whose other arms all hug one arm (within 60 degrees) is drawn
    # MITRED - the through road's two ribbons meet section to section - never as a junction slab
    def mitred(n):
        arms = [x for x in nodeE[n]]
        if len(arms) == 2: return True
        ds = [outdir(edges[x], n) for x in arms]; tp, best = None, 1.0
        for pas in (0, 1):
            if tp: break
            for i in range(len(arms)):
                for j in range(i + 1, len(arms)):
                    if pas == 0 and (edges[arms[i]]["link"] or edges[arms[j]]["link"]): continue
                    d = ds[i][0] * ds[j][0] + ds[i][1] * ds[j][1]
                    if d < best: best, tp = d, (i, j)
        if tp is None or best >= -0.85: return False
        for i in range(len(arms)):
            if i in tp: continue
            if not any(j != i and ds[i][0] * ds[j][0] + ds[i][1] * ds[j][1] >= 0.5 for j in range(len(arms))): return False
        return True

    def rule_edges(oi, n, into):
        # (left, right) of edge oi's rule section, travelling into n (into) or out of it
        e = edges[oi]; p_ = newProf[oi]; nm, ow, ln_, shl, shr = LC.PROFILES[p_]; lh = ln_ * LC.LANE * 0.5
        off = offN[oi]; plus, minus = lh + shl + off, lh + shr - off
        fwd = (e["b"] == n) if into else (e["a"] == n)
        return (plus, minus) if fwd else (minus, plus)

    # (LANES-15) LP_HANDS: where a photograph unrolled along the road gives the lanes' middle and both kerbs (edge, metres from node a, middle, left
    # kerb, right kerb; metres off the map line, + left of a -> b for the middle): it goes before the survey there, and 45 m on it has faded out
    HANDS = defaultdict(list)
    if os.environ.get('LP_HANDS'):
        for ln_ in open(os.environ['LP_HANDS'], encoding='utf-8'):
            q = ln_.split()
            if len(q) >= 5 and q[0].isdigit(): HANDS[int(q[0])].append((float(q[1]),) + tuple(None if v_ == '-' else float(v_) for v_ in q[2:5]))
        for q in HANDS.values(): q.sort()
    def by_hand(rows, s, vL, vR, vS):
        a_, b_ = rows[0][0], rows[-1][0]; w = 1.0 if a_ <= s <= b_ else max(0.0, 1.0 - (a_ - s if s < a_ else s - b_) / 45.0); out_ = []
        if w <= 0.0: return vL, vR, vS
        for k, v in ((2, vL), (3, vR), (1, vS)):
            pts_ = [(x[0], x[k]) for x in rows if x[k] is not None]
            h = pts_[0][1] if s <= pts_[0][0] else pts_[-1][1] if s >= pts_[-1][0] else next(p0[1] + (p1[1] - p0[1]) * (s - p0[0]) / (p1[0] - p0[0]) for p0, p1 in zip(pts_, pts_[1:]) if p0[0] <= s <= p1[0])
            out_.append(h if v is None else v + (h - v) * w)
        return tuple(out_)
    STRAIGHT = {}                   # (node, edge) -> metres that edge's lanes move to the left, travelling into the node (LP_STRAIGHT)
    if os.environ.get('LP_STRAIGHT'):
        for ln_ in open(os.environ['LP_STRAIGHT'], encoding='utf-8'):
            q = ln_.split('\t')
            if q[0].isdigit(): STRAIGHT[int(q[0]), int(q[1])] = float(q[2])
    HELD = {}                       # (ci, end) -> the re-anchored run's own shift there, in the chain's frame (+ left along it): in the plan, not the game's
    PART = {}                       # (ci, end) -> ("free",) | ("rule",) | ("pair", cj, endj)
    NEXT = {}                       # (ci, end) -> the straight-on edge the end meets section to section (mitred), or None
    for ci, ch in enumerate(chains):
        for end in (0, 1):
            n = node_of(ci, end); ei = (ch[0] if end == 0 else ch[-1])[0]
            if n in spltNodes: PART[ci, end] = ("rule",); continue
            if deg[n] == 1: PART[ci, end] = ("free",); continue
            if deg[n] == 2:                                            # a plain joint to a road outside the plan
                PART[ci, end] = ("rule",); o = [x for x in nodeE[n] if x != ei]
                if o: NEXT[ci, end] = o[0]
                continue
            o = best_opp(ei, n)
            if o is not None and best_opp(o, n) == ei and mitred(n): NEXT[ci, end] = o
            if o is None: PART[ci, end] = ("free",); continue
            cj = chainOf.get(o)
            if best_opp(o, n) != ei:                                   # the arm it lines up with goes on into another one
                PART[ci, end] = ("free",); continue
            if cj is None or cj not in base or edges[o]["oneway"] != edges[ei]["oneway"]:
                PART[ci, end] = ("free",) if edges[o]["link"] else ("rule",); continue
            PART[ci, end] = ("pair", cj, 0 if chains[cj][0][0] == o and node_of(cj, 0) == n else 1)

    # (LANES-6, 12-23) A RE-ANCHORED RUN. Where the map's offset changes at a junction the game starts the run where the lanes were and
    # eases it back onto its line (TAPR flag 16: half a lane to a lane and a half over 80 to 175 m). Beside a surveyed road that is a
    # second answer to the same question: the plan faded out wherever that shift was over 10 cm (Rocky River Road's lanes swung 2.4 m in
    # 8 m), and the two arms' places were compared as if their lines agreed. Now the pair is matched through the record's own offset and
    # the plan carries the lanes there alone (flags 64 / 128: the a / b end; the game leaves its own shift out).
    # The game does the same at every joint where a lane opens or the offsets differ (LineModel's HELD and CROSSED joins, six rules for the
    # side): it lists each shift itself (PSX_SL_JOINS=<file> on a run with the switch on; LP_JOINS), and the plan takes over exactly those
    # at its own joints, not at the splits. JE is each piece's step against its road's first one: the lanes are smoothed in A = shift + JE,
    # their real place, so a lane that opens on one side is no bend.
    JE = defaultdict(float); STEPS = defaultdict(list); heldBy = {} # heldBy: (ci, end) -> the edge ends the game leaves alone there
    def lay_steps(ci):
        d_ = defaultdict(float); j_ = 0.0
        for eb, v, ks_ in STEPS[ci]: d_[eb] += v
        for ei, _ in chains[ci]: j_ += d_.get(ei, 0.0); JE[ei] = j_
    if HOLD_RUNS and JOINS:
        js = defaultdict(float)
        for ln_ in sorted(set(open(JOINS))):                         # (a list written by several builds of the line model has each shift several times)
            q = ln_.split('\t')
            if len(q) == 3 and abs(float(q[2])) > 0.02: js[int(q[0]), int(q[1])] += float(q[2])
        for ci, ch in enumerate(chains):
            if ci not in base: continue
            for (ea, fa), (eb, fb) in zip(ch, ch[1:]):
                n = edges[ea]["b"] if fa else edges[ea]["a"]; ka, kb = (ea, 1 if fa else 0), (eb, 0 if fb else 1); st_ = STRAIGHT.get((n, ea), 0.0) + STRAIGHT.get((n, eb), 0.0)
                if st_ and n not in spltNodes and not edges[ea]["bridge"] and not edges[eb]["bridge"]: STEPS[ci].append((eb, st_, set())); stats["straight on: joints inside a road set right"] += 1
                if (ka in js or kb in js) and n not in spltNodes and not edges[ea]["bridge"] and not edges[eb]["bridge"]:
                    STEPS[ci].append((eb, (js.get(ka, 0.0) if fa else -js.get(ka, 0.0)) - (js.get(kb, 0.0) if fb else -js.get(kb, 0.0)), {k for k in (ka, kb) if k in js}))
            lay_steps(ci)
            for end in (0, 1):
                e_i, e_f = ch[0] if end == 0 else ch[-1]; n = node_of(ci, end); k = (e_i, 0 if edges[e_i]["a"] == n else 1)
                if k not in js or n in spltNodes or edges[e_i]["bridge"] or PART[ci, end][0] == "free" and deg[n] < 3: continue
                HELD[ci, end] = js[k] if e_f else -js[k]; heldBy[ci, end] = {k}
    SHORT_M, NODE_HOLD_M = 30.0, 26.0        # (the hold: past the longest junction trim, so the lanes stand straight in the mouth)
    raw_shift, Xs = {}, {}
    for ci, ch in enumerate(chains):
        if ci not in base: continue
        S, ends, x0 = CH[ci]; B = base[ci]; xs = [d["x"] for d in S]
        if NARROW: B = [tuple(b_ - q_ for b_, q_ in zip(v_, hereW[ci, i])) if (ci, i) in hereW else v_ for i, v_ in enumerate(B)]      # (the lanes that are there)
        short = x0 < SHORT_M and deg[node_of(ci, 0)] >= 3 and deg[node_of(ci, 1)] >= 3
        # (LANES-6, 12-23) WHAT LIES BESIDE THE LANES IS NOT THE LANES' MIDDLE. A hatched shoulder whose width the photograph gives (Rocky
        # River Road: 3.5 m of white hatching on one side only) is taken off that side; and where the pavement bulges for a stretch (a side
        # road's mouth, a bay, a turning place) while the lanes stay as many, the side that did not move holds them: Steele Creek Road e15731
        # swung 1.2 m in 16 m toward a driveway.
        LR = [None if d["L"] is None or d["R"] is None else (d["L"] - besideM.get((d["ei"], 0 if d["fwd"] else 1), 0.0), d["R"] - besideM.get((d["ei"], 1 if d["fwd"] else 0), 0.0)) for d in S]
        if BULGE and not short:
            wd = [None if q is None or S[i]["jz"] else q[0] + q[1] for i, q in enumerate(LR)]; out_LR = list(LR)
            for i in range(len(S)):
                if wd[i] is None: continue
                nb = [j for j in range(len(S)) if wd[j] is not None and abs(xs[j] - xs[i]) <= BULGE_M and newProf[S[j]["ei"]] == newProf[S[i]["ei"]] and abs(sum(hereW.get((ci, j), (0.0,))) - sum(hereW.get((ci, i), (0.0,)))) < 0.5]
                typ = med([wd[j] for j in nb])
                if wd[i] <= typ + 1.2: continue
                ok = [j for j in nb if abs(wd[j] - typ) <= 0.8]
                if not ok: continue
                j = min(ok, key=lambda q: abs(xs[q] - xs[i])); a_, b_ = LR[i]
                out_LR[i] = (min(a_, LR[j][0]) if a_ > LR[j][0] + 0.8 else a_, min(b_, LR[j][1]) if b_ > LR[j][1] + 0.8 else b_); stats["samples where one side bulges (the other holds the lanes)"] += 1
            LR = out_LR
        def div_shift(i, d):
            # (ROADSALL, 12-23) a carriageway of a divided road between its real edges: a pavement a lane wider than its lanes has that lane on the
            # median side (a left turn's, painted when a photograph has told its count), so the through lanes stand by the outer kerb; else the middle
            mi_, mo_ = hereW.get((ci, i), (0.0, 0.0)) if d["fwd"] else hereW.get((ci, i), (0.0, 0.0))[::-1]
            e_ = edges[d["ei"]]; lw = LC.PROFILES[newProf[d["ei"]]][2] * LC.LANE - mi_ - mo_; inn, out_ = (d["L"], d["R"]) if d["fwd"] else (d["R"], d["L"])
            if DIV_RATE <= 0:
                # (LANES-8, the line gate) the outer kerb without its short bulges (a right turn's bay does not move the lanes: West W T Harris Boulevard
                # e6392 swung 2 m), and no jump between "in the middle" and "by the outer kerb" where the pavement passes a lane's width more
                if outK[i] is not None: out_ = min(out_, outK[i])
                slack = inn + out_ - lw
                # (LANES-12) the lane to spare is a ramp's, on the right, where the game lays one today: not a left turn's (West W T Harris Boulevard
                # e2211: its three lanes went over by a lane and the ramp found its own taken)
                if slack > 0.3: rl_ = min(slack, max((w for x, w in BAYOUT.get(d["ei"], ()) if abs(x - d["s"]) <= 80.0), default=0.0)); out_ -= rl_; slack -= rl_; divd["a ramp's lane on the right"] += rl_ > 1.0
                if slack > 2.2: v = -(out_ - max(0.6, 1.1 - 0.5 * (slack - 2.2) / 1.1) - 0.5 * lw) + 0.5 * (mi_ - mo_) - offN[d["ei"]]; divd["lanes by the outer kerb"] += 1
                else: v = (inn - out_) * 0.5 - (B[i][0] - B[i][1]) * 0.5 * (1.0 if d["fwd"] else -1.0)
            elif inn + out_ - lw < 3.3: v = (inn - out_) * 0.5 - (B[i][0] - B[i][1]) * 0.5 * (1.0 if d["fwd"] else -1.0)
            else: v = -(out_ - 0.6 - 0.5 * lw) + 0.5 * (mi_ - mo_) - offN[d["ei"]]; divd["lanes by the outer kerb"] += 1
            return (v if d["fwd"] else -v) if abs(v) <= DIV_SHIFT_M else None
        if DIVIDED and not short and edges[ch[0][0]]["oneway"] and edges[ch[0][0]]["name"]:
            iK = [i for i, d in enumerate(S) if d["L"] is not None and d["R"] is not None and not d["jz"]]; outK = [None] * len(S)
            if iK:
                for i, v_ in zip(iK, no_bulge([xs[i] for i in iK], [S[i]["R" if S[i]["fwd"] else "L"] for i in iK], DENT_M, BULGE_CUT_M)): outK[i] = v_
            raw = [div_shift(i, d) if d["L"] is not None and d["R"] is not None and not d["jz"] else None for i, d in enumerate(S)]
        else: raw = [None if short else ((LR[i][0] - LR[i][1]) * 0.5 - (B[i][0] - B[i][1]) * 0.5) if (LR[i] is not None and not d["jz"] and abs(LR[i][0] - LR[i][1]) * 0.5 <= MAX_SHIFT) else None for i, d in enumerate(S)]
        sh = [None] * len(S)
        for i in range(len(S)):
            if raw[i] is None: continue
            nb = [raw[j] for j in range(i - 4, i + 5) if 0 <= j < len(S) and raw[j] is not None]   # (LANES-2) 90 m: no S-jogs
            sh[i] = med(nb)
        known = any(v is not None for v in sh)
        # a stretch the survey does not cover keeps the nearest known place (a road's lanes do not swing back to the map line)
        shv = []
        idx = [i for i in range(len(S)) if sh[i] is not None]
        for i in range(len(S)):
            if sh[i] is not None: shv.append(sh[i]); continue
            j = min(idx, key=lambda q: abs(xs[q] - xs[i])) if idx else None
            shv.append(sh[j] if j is not None else 0.0)
        X = [0.0] + xs + [x0]; Xs[ci] = X
        raw_shift[ci] = ([shv[0]] + shv + [shv[-1]] if shv else [0.0, 0.0], known, short)

    # ---- a divided road's two carriageways: each one-way sample's distance to the other one's map line on its left, so that the
    # plan never lays their inner edges over each other (TWIN_GAP_M between them, or what the rule has where that is less)
    TWIN = {}                                                       # (ci, sample) -> (distance, other edge, its s)
    for ci in raw_shift:
        for i, d in enumerate(CH[ci][0]):
            e = edges[d["ei"]]
            if not e["oneway"] or d["k"] is None or not e["name"]: continue
            best = twin_of(e, d["s"])
            if best: TWIN[ci, i] = best
    whereE = {}
    for ci, ch in enumerate(chains):
        for (ei, fwd), (xa, xb) in zip(ch, CH[ci][1]): whereE[ei] = (ci, fwd, xa)
    def sampled(tab, oi, so, pick):
        # tab[ci] on the chain's X at place so of edge oi
        w_ = whereE.get(oi)
        if w_ is None or w_[0] not in tab: return None
        ci, fwd, xa = w_; x_ = xa + so if fwd else xa - so; X = Xs[ci]; arr = pick(tab[ci], fwd)
        if arr is None: return None
        lo = max((q for q in range(len(X)) if X[q] <= x_ + 1e-6), default=0); hi = min(lo + 1, len(X) - 1)
        t_ = (x_ - X[lo]) / (X[hi] - X[lo]) if X[hi] - X[lo] > 1e-6 else 0.0
        return arr[lo] + (arr[hi] - arr[lo]) * max(0.0, min(1.0, t_)), fwd
    def left_lanes(oi):                                             # the lanes' left (inner) edge + shoulder off the map line, one-way, unshifted
        nm, ow, ln_, shl, shr = LC.PROFILES[newProf[oi]]; return ln_ * LC.LANE * 0.5 + shl + offN[oi]
    # (LANES-4, 12-22) what of the median must stay between the two: today's gap, unless the survey has BOTH inner edges and a
    # narrower one (then that, but never under MED_MIN_M: a kerbed median the game has today is not paved over). Where the county
    # drew both carriageways as one pavement the inner edges are not known, and the lanes keep off a narrow median altogether.
    TWIN_GAP_M, MED_MIN_M = 0.6, 1.2
    HALVES_APART = os.environ.get('LP_APART', '1') == '1'; HALVES_GAP_M, HALVES_PUSH_M = 0.1, 2.5
    def inner_survey(oi, so):
        w_ = whereE.get(oi)
        if w_ is None: return None
        c_, f_, xa = w_; x_ = xa + so if f_ else xa - so; b_ = min(CH[c_][0], key=lambda d: abs(d['x'] - x_) + (0.0 if d['ei'] == oi else 1e6), default=None)
        return None if b_ is None or b_['ei'] != oi or abs(b_['x'] - x_) > 8.0 else b_['L' if f_ else 'R']
    def inner_room(d, dl, oi, so):
        # how much the two inner edges (lanes + shoulder) may reach towards each other in all
        base_ = left_lanes(d['ei']) + left_lanes(oi); today = dl - edges[d['ei']]['plus'] - edges[oi]['plus']
        if HALVES_APART and dl - base_ <= TWIN_GAP_M:
            # (LANES-11, 12-23) two halves whose lanes do not fit between the map's two lines (South Boulevard: 7 m apart, two lanes each) no
            # longer lie over each other: their inner shoulders shrink to a line's own width and what is still missing the lanes go outwards
            return dl - HALVES_GAP_M + sum(max(0.0, LC.PROFILES[newProf[q_]][3] - 0.15) for q_ in (d['ei'], oi))
        if today <= TWIN_GAP_M or not KEEP_MEDIANS: return max(dl - TWIN_GAP_M, min(base_, dl + 50.0))
        a_, b_ = d['L' if d['fwd'] else 'R'], inner_survey(oi, so)
        if a_ is None or b_ is None: return dl - min(today, max(today - 1.0, 3.0))          # (a wide median may lose a metre)
        return dl - min(today, max(dl - a_ - b_ - 0.3, MED_MIN_M))
    ROOM = {k_: inner_room(CH[k_[0]][0][k_[1]], *v_) for k_, v_ in TWIN.items()}
    cut_sh = 0; newV = {}; DBG_TWIN = os.environ.get('LP_DBGTWIN', '').split()
    for (ci, i), (dl, oi, so) in TWIN.items():
        d = CH[ci][0][i]; V = raw_shift[ci][0]; me = V[i + 1] if d["fwd"] else -V[i + 1]
        r_ = sampled(raw_shift, oi, so, lambda t, f: t[0]); ot = 0.0 if r_ is None else (r_[0] if r_[1] else -r_[0])
        room = ROOM[ci, i] - (left_lanes(d["ei"]) + left_lanes(oi)) + (missing(d["ei"], d["s"])[0] + missing(oi, so)[0] if NARROW else 0.0)     # (LANES-15: a lane that is not there yet takes no room)
        ex = me + ot - room
        if str(d["ei"]) in DBG_TWIN: print('twin e%d s %.0f beside e%d s %.0f: lines %.2f apart, lanes %.2f + %.2f, shifts %.2f %.2f, room %.2f, too much %.2f, survey inner %s known %s short %s pins %s' % (d["ei"], d["s"], oi, so, dl, left_lanes(d["ei"]), left_lanes(oi), me, ot, room, ex, d['L' if d['fwd'] else 'R'], raw_shift[ci][1], raw_shift[ci][2], [PART[ci, q_][0] for q_ in (0, 1)]), flush=True)
        if ex <= 0.01: continue
        in_ = max(0.0, me) + max(0.0, ot); out_ = min(HALVES_PUSH_M, 0.5 * (ex - in_)) if HALVES_APART and ex > in_ else 0.0
        if me <= 0.0 and out_ <= 0.01: continue
        if out_ > 0.0: stats["samples: lanes pushed outwards off the other carriageway"] += 1
        cap_ = min(me, 0.0) - out_ if out_ > 0.0 else me - ex * me / in_; newV.setdefault(ci, []).append((i + 1, cap_ if d["fwd"] else -cap_, d["fwd"])); cut_sh += 1
    for ci, lst in newV.items():
        V, known, short = raw_shift[ci]; V = list(V); X = Xs[ci]
        mph = max(chain_mph(edges[ei]) for ei, _ in chains[ci]); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph); k_ = 1.0 / (LANE_EASE * rate)
        for j, c_, f_ in lst:
            for q in range(len(X)):
                b_ = k_ * abs(X[q] - X[j])
                V[q] = min(V[q], c_ + b_) if f_ else max(V[q], c_ - b_)
        raw_shift[ci] = (V, known, short)
    stats["samples: lanes kept off the other carriageway"] = cut_sh

    def into_sign(end): return 1.0 if end == 1 else -1.0       # a chain-frame value (+ left along the chain) in the frame of travel INTO the node
    # (LANES-15, 12-23) THE MIDDLE OF THE LANES THAT ARE THERE. Where a lane of the road is not open yet at its end, the plan's place (the middle of all
    # its lanes) stands half a lane beside the middle of the lanes there; the two arms of a crossing shared the first, so South Boulevard's four lanes
    # stood 1.8 m to the right on one side of n7424 and 1.8 m to the left on the other.
    for (ci, end), part in sorted(PART.items()):
        if ci not in raw_shift or part[0] != "pair" or not CH[ci][0]: continue
        mL, mR = hereW.get((ci, 0 if end == 0 else len(CH[ci][0]) - 1), (0.0, 0.0)); z_ = 0.5 * (mL - mR)
        if abs(z_) < 0.3: continue
        ei = (chains[ci][0] if end == 0 else chains[ci][-1])[0]; k_ = (ei, 0 if edges[ei]["a"] == node_of(ci, end) else 1)
        HELD[ci, end] = HELD.get((ci, end), 0.0) + z_; heldBy.setdefault((ci, end), {k_} if HOLD_RUNS and JOINS and k_ in js else set()); stats["ends where the lanes that are there hold the middle"] += 1
    # (LANES-15, 12-23) LANE AGAINST LANE ACROSS A JUNCTION. Two one-way arms that share one MIDDLE miss each other by half a lane wherever their
    # counts differ by one: three lanes of McDowell Street ran onto two that stood 1.8 m aside (54 junctions). Their lanes stand on one grid now;
    # which of the possible places: the one nearest to where the two pavements lie, a painted bay on the larger arm counting for its side.
    if os.environ.get('LP_LANEGRID', '1') == '1':
        def grid_end(ci, end):
            ei, fwd = chains[ci][0] if end == 0 else chains[ci][-1]; i_ = into_sign(end); V = raw_shift[ci][0]; v = V[-1] if end == 1 else V[0]
            return ei, i_, i_ * offN[ei] * (1.0 if fwd else -1.0), i_ * v, i_ * HELD.get((ci, end), 0.0), (edges[ei]["b"] == node_of(ci, end))
        for (ci, end), part in sorted(PART.items()):
            if part[0] != "pair" or ci not in raw_shift or part[1] not in raw_shift or (part[1], part[2]) < (ci, end): continue
            ea, ia, oa, va, ha, arrA = grid_end(ci, end); eb, ib, ob, vb, hb, arrB = grid_end(part[1], part[2])
            if not edges[ea]["oneway"] or not edges[eb]["oneway"] or edges[ea]["link"] or edges[eb]["link"]: continue
            na, nb_ = lanes_of(newProf[ea]), lanes_of(newProf[eb]); g = (oa + ha) + (ob + hb); r_ = (oa + va) + (ob + vb)      # A's middle - B's, + left, travelling into the node along A
            half = LC.LANE * 0.5; ds_ = [half * k for k in range(-abs(na - nb_), abs(na - nb_) + 1, 2)]
            if min(abs(g - d_) for d_ in ds_) <= 0.3: continue
            big = ea if na > nb_ else eb; bias = 0.0
            if na != nb_ and split.get(big) and (arrA if big == ea else arrB):                       # the larger arm arrives here with its bays painted
                tb = split[big].get("tF", 0); nF_ = split[big].get("nF", 0); lft, rgt = bin(tb & ((1 << max(1, nF_ // 2 + nF_ % 2)) - 1)).count('1'), bin(tb >> max(1, nF_ // 2 + nF_ % 2)).count('1')
                bias = 1.0 if lft > rgt else -1.0 if rgt > lft else 0.0                          # (a bay on the left: its middle lies left of the through lanes')
            want = min(ds_, key=lambda d_: abs(d_ - r_) - (0.9 if bias * d_ > 0 else 0.0)); c_ = want - g
            if abs(c_) > 3.0: stats["one-way arms more than 3 m off the lane grid: left"] += 1; continue
            for (cx, ex), ex_i, ei_ in (((ci, end), ia, ea), ((part[1], part[2]), ib, eb)):
                k_ = (ei_, 0 if edges[ei_]["a"] == node_of(cx, ex) else 1)
                HELD[cx, ex] = HELD.get((cx, ex), 0.0) + 0.5 * c_ * ex_i; heldBy.setdefault((cx, ex), {k_} if HOLD_RUNS and JOINS and k_ in js else set())
            stats["junctions of a one-way street whose lanes stand on one grid now"] += 1
    # (LANES-15, 12-23) WHAT THE LINE GATE'S OWN CHECK MEASURED: STRAIGHT (CityAudit.StraightOn) lists for every junction how far the lanes that
    # leave stand beside the lanes that arrive, in the state an earlier plan gave. The list splits it between the two arms so that both keep to
    # the surveyed pavement; a road whose two directions want opposite moves (a turn lane on one side only) is left in the middle.
    asked = {}                                                          # (ci, end) -> the part of HELD that list asked for
    if STRAIGHT:
        for (ci, end), part in sorted(PART.items()):
            if ci not in raw_shift: continue
            n = node_of(ci, end); ei = (chains[ci][0] if end == 0 else chains[ci][-1])[0]
            v = STRAIGHT.get((n, ei), 0.0)
            # (where a divided road leaves its undivided one the game tapers the halves itself, with the widths the map has: where the plan gives the
            # undivided road a lane more or less, each half starts as far aside and comes back to the game's taper before that ends)
            if not v or n in spltNodes and not edges[ei]["oneway"]: continue
            if n in spltNodes: stats["straight on: halves that start aside at their split"] += 1
            if part[0] == "free":                                       # (an end that nothing held stands from now on where it stood, and as far aside as the list says)
                PART[ci, end] = ("own",); stats["straight on: ends that nothing held, held now"] += 1
            k_ = (ei, 0 if edges[ei]["a"] == n else 1); HELD[ci, end] = HELD.get((ci, end), 0.0) + v * into_sign(end); asked[ci, end] = v * into_sign(end); heldBy.setdefault((ci, end), {k_} if HOLD_RUNS and JOINS and k_ in js and n not in spltNodes else set())     # (at a split the game's own taper stays, this comes on top)
            stats["straight on: arms moved so that lane meets lane"] += 1
    PASSES = 40 if STRAIGHT else 12
    for pass_ in range(PASSES):
        pins = defaultdict(dict)
        for (ci, end), part in PART.items():
            if ci not in raw_shift: continue
            V, known, short = raw_shift[ci]; vi = V[-1] if end == 1 else V[0]
            o_ = HELD.get((ci, end), 0.0)
            if part[0] == "rule": pins[ci][end] = o_; continue
            if part[0] == "free": continue
            if part[0] == "own": pins[ci][end] = (vi if known else 0.0) + o_; continue
            cj, ej = part[1], part[2]
            Vj, knj, shj = raw_shift[cj]; vj = Vj[-1] if ej == 1 else Vj[0]
            a_ = (vi - o_) * into_sign(end); b_ = -(vj - HELD.get((cj, ej), 0.0)) * into_sign(ej)         # both in the frame of travel into the node along ci
            if known and knj: m_ = 0.5 * (a_ + b_)
            elif known: m_ = a_
            elif knj: m_ = b_
            else: m_ = 0.0
            pins[ci][end] = m_ * into_sign(end) + o_

        # where the line model moves the lanes itself - a lane opens or ends, a run is re-anchored past a junction, a carriageway leaves
        # its undivided road - the plan's lanes stand still, so a driver meets one taper at a time and each keeps its own length
        HOLDZ = defaultdict(list)                                       # chain -> [(x lo, x hi, value or None)]
        where = {}
        for ci, ch in enumerate(chains):
            for (ei, fwd), (xa, xb) in zip(ch, CH[ci][1]): where[ei] = (ci, xa, xb)
        def zone(ei, endA, L, v=None):
            if ei not in where: return
            ci, xa, xb = where[ei]; x_ = xa if endA else xb; d = 1.0 if (xb > xa) == endA else -1.0
            a_, b_ = sorted((x_ - 8.0 * d, x_ + L * d)); HOLDZ[ci].append((a_, b_, v if v is None else v + JE[ei]))
        heldRec = {q for S_ in STEPS.values() for s_ in S_ for q in s_[2]} | {q for me in HELD for q in heldBy[me]}
        for ei, end, taper, ln in taprRec:
            if not taper and (ei, end) in heldRec: continue
            if 0 <= ei < ne and newProf[ei] == edges[ei]["prof"]: zone(ei, end == 0, ln + 6.0)
        for n, L in spltReach.items():
            for ei in nodeE[n]:
                w_ = where.get(ei); me = None if w_ is None else next(((w_[0], e_) for e_ in (0, 1) if (w_[0], e_) in asked and (chains[w_[0]][0] if e_ == 0 else chains[w_[0]][-1])[0] == ei and node_of(w_[0], e_) == n), None)
                if me is None or abs(asked[me]) < 0.02: zone(ei, edges[ei]["a"] == n, L, 0.0); continue
                ci, xa, xb = w_; mph = max(chain_mph(edges[e_]) for e_, _ in chains[ci]); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph)
                from_ = min(NODE_HOLD_M, 0.3 * Xs[ci][-1]) + abs(HELD.get(me, 0.0)) * LANE_EASE * rate + 1.0; atA = edges[ei]["a"] == n; x_ = xa if atA else xb; dr_ = 1.0 if (xb > xa) == atA else -1.0
                if from_ < L - 5.0: a_, b_ = sorted((x_ + from_ * dr_, x_ + L * dr_)); HOLDZ[ci].append((a_, b_, JE[ei]))
        # (LANES-4, 12-22) a RELAY: two pieces of one width whose lanes are split differently (2 + 1 against 1 + 2); the line model runs
        # the lines across on both arms. Its list comes from the game itself (PSX_SL_RELAYS=<file> on a run with the switch on writes
        # edge, end, length); without it the plan is built as before.
        if RELAYS:
            for ln_ in open(RELAYS):
                q = ln_.split('\t')
                if len(q) == 3 and float(q[2]) > 0.5: zone(int(q[0]), q[1] == '0', float(q[2]) + 4.0)
        for n in range(len(nodes)):
            if deg[n] != 2 or len(nodeE[n]) != 2: continue
            a_, b_ = nodeE[n]; la, lb = lanes_of(newProf[a_]), lanes_of(newProf[b_])
            if la == lb or (newProf[a_] == edges[a_]["prof"] and newProf[b_] == edges[b_]["prof"]): continue
            w_ = a_ if la > lb else b_; mph = chain_mph(edges[w_]); r_ = mph * mph / 60.0 if mph <= 40 else mph
            zone(w_, edges[w_]["a"] == n, min(170.0, 3.66 * r_ * max(1, abs(la - lb) // (1 if edges[w_]["oneway"] else 2)) + 6.0))

        # two fixed places closer together than the taper needs (a bridge and a junction, two junctions): the junctions' shared places give
        # way, both sides of each alike, until every piece has room for its taper
        def relax(get, put, spans, rounds=80):
            # spans: (var a or None, sign, value a, var b or None, sign, value b, limit); vars hold ONE value (chain value = sign * var + value)
            for r_ in range(rounds):
                worst = 0.0
                for va, sa, fa, vb, sb, fb, lim_ in spans:
                    a_ = sa * get(va) + fa if va is not None else fa; b_ = sb * get(vb) + fb if vb is not None else fb
                    ex = abs(a_ - b_) - lim_
                    if ex <= 0.005: continue
                    worst = max(worst, ex); g_ = ex if a_ > b_ else -ex
                    if va is not None and vb is not None: put(va, sa * (a_ - 0.5 * g_ - fa)); put(vb, sb * (b_ + 0.5 * g_ - fb))
                    elif va is not None: put(va, sa * (a_ - g_ - fa))
                    elif vb is not None: put(vb, sb * (b_ + g_ - fb))
                if worst < 0.01: break
            return worst
        def merged(ci):
            # the stretches of a chain that keep ONE place across (tapers, splits, short pieces): [x lo, x hi, the game's own place or None]
            zs, x0 = [], Xs[ci][-1]
            for a_, b_, v_ in sorted(HOLDZ.get(ci, []), key=lambda q: (q[0], q[1])):
                a_, b_ = max(0.0, a_), min(x0, b_)
                if b_ <= a_: continue
                if zs and a_ <= zs[-1][1] + 5.0: zs[-1] = [zs[-1][0], max(zs[-1][1], b_), v_ if v_ is not None else zs[-1][2]]
                else: zs.append([a_, b_, v_])
            return zs
        def own_zones(ci):
            # the stretches of a chain where its lanes stand on the game's own place: (x lo, x hi)
            z_ = [(a_, b_, v_) for a_, b_, v_ in HOLDZ.get(ci, []) if v_ is not None]
            for d in CH[ci][0]:
                if d["br"]: z_.append((d["x"], d["x"], JE[d["ei"]]))
            return z_
        svar = {}; sval = {}                                            # (ci, end) -> (var id, sign); var id -> value, travelling into the node along the lower chain
        for (ci, end), part in PART.items():
            if part[0] != "pair" or ci not in pins or end not in pins[ci]: continue
            me = (ci, end); ot = (part[1], part[2]); key = min(me, ot)
            if key not in sval: sval[key] = (pins[key[0]][key[1]] - HELD.get(key, 0.0)) * into_sign(key[1]) if key[1] in pins[key[0]] else (pins[ci][end] - HELD.get(me, 0.0)) * into_sign(end) * (1.0 if key == me else -1.0)
            svar[me] = (key, into_sign(end) * (1.0 if key == me else -1.0))
        spans = []; who = []
        for ci in raw_shift:
            X = Xs[ci]; x0 = X[-1]; V, known, short = raw_shift[ci]
            mph = max(chain_mph(edges[ei]) for ei, _ in chains[ci]); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph); k_ = 1.0 / (LANE_EASE * rate)
            h_ = min(NODE_HOLD_M, 0.3 * x0); ha = hb = h_; z_ = own_zones(ci); e0, e1 = svar.get((ci, 0)), svar.get((ci, 1))
            r0, r1 = PART[ci, 0][0] == "rule", PART[ci, 1][0] == "rule"
            for a_, b_, v_ in merged(ci):                                # a held stretch at a junction carries the junction's place to its far end
                if v_ is not None: continue
                if a_ <= h_ + 5.0: ha = max(ha, b_)
                if b_ >= x0 - h_ - 5.0: hb = max(hb, x0 - a_)
            if (e0 or r0) and (e1 or r1):
                spans.append((e0[0] if e0 else None, e0[1] if e0 else 0, HELD.get((ci, 0), 0.0), e1[0] if e1 else None, e1[1] if e1 else 0, HELD.get((ci, 1), 0.0) + JE[chains[ci][-1][0]], k_ * max(0.0, x0 - ha - hb)))
                who.append(((ci, 0), (ci, 1)))
            for a_, b_, v_ in z_:
                if e0 or r0: spans.append((e0[0] if e0 else None, e0[1] if e0 else 0, HELD.get((ci, 0), 0.0), None, 0, v_, k_ * max(0.0, a_ - ha))); who.append(((ci, 0),))
                if e1 or r1: spans.append((None, 0, v_, e1[0] if e1 else None, e1[1] if e1 else 0, HELD.get((ci, 1), 0.0) + JE[chains[ci][-1][0]], k_ * max(0.0, x0 - hb - b_))); who.append(((ci, 1),))
        stats["lanes' places at junctions still too close (m)"] = relax(sval.get, sval.__setitem__, spans)
        # a run that has no room for its bend between two fixed places stays the game's own (its shift runs on through the next pieces)
        drop_ = set(); dropS = set(); less = {}
        for (va, sa, fa, vb, sb, fb, lim_), w_ in zip(spans, who):
            a_ = sa * sval[va] + fa if va is not None else fa; b_ = sb * sval[vb] + fb if vb is not None else fb
            if abs(a_ - b_) > lim_ + 0.10:
                # (LANES-15) what the straight-on list asked for gives way first, and only as far as the bend needs
                g_ = a_ - b_; q_ = [me for me in w_ if abs(asked.get(me, 0.0)) > 0.02 and (asked[me] > 0.0) == ((g_ > 0.0) == (me[1] == 0))]
                if q_ and pass_ < PASSES - 1:
                    me = max(q_, key=lambda me: abs(asked[me])); less[me] = max(less.get(me, 0.0), min(abs(asked[me]), abs(g_) - lim_ + 0.02)); continue
                q_ = [me for me in w_ if abs(HELD.get(me, 0.0)) > 0.05]
                if q_: drop_.add(max(q_, key=lambda me: abs(HELD[me])))
                elif STEPS[w_[0][0]]: dropS.add(w_[0][0])
        for me, v in less.items():
            if me in HELD and me not in drop_: v = v if asked[me] > 0.0 else -v; HELD[me] -= v; asked[me] -= v
        stats["straight on: arms that gave way for a bend"] = stats.get("straight on: arms that gave way for a bend", 0) + len(less)
        if (drop_ or dropS or less) and pass_ < PASSES - 1:
            for me in drop_: HELD.pop(me); heldBy.pop(me); asked.pop(me, None); stats["re-anchored runs left to the game (no room for the bend)"] += 1
            for ci in dropS: STEPS[ci].remove(max(STEPS[ci], key=lambda q: abs(q[1]))); lay_steps(ci); stats["re-anchored runs: joints inside a road left to the game (no room)"] += 1
            continue
        for me, (key, sg_) in svar.items(): pins[me[0]][me[1]] = sg_ * sval[key] + HELD.get(me, 0.0)
        break

    if os.environ.get('LP_ENDS'):                                       # every chain end: node, edge, kind, what the list asked for, what it holds, its place, split, the chain's own place at that end
        with open(os.environ['LP_ENDS'], 'w', encoding='utf-8') as f_:
            for (ci, end), part in sorted(PART.items()):
                n = node_of(ci, end); ei = (chains[ci][0] if end == 0 else chains[ci][-1])[0]; rs_ = raw_shift.get(ci)
                f_.write('%d\t%d\t%s\t%.2f\t%.2f\t%s\t%d\t%s\t%.3f\n' % (n, ei, part[0], STRAIGHT.get((n, ei), 0.0), HELD.get((ci, end), 0.0), '%.2f' % pins[ci][end] if end in pins.get(ci, {}) else '-', n in spltNodes, '-' if rs_ is None else '%.2f%s%s x%.0f' % (rs_[0][-1 if end else 0], ' known' if rs_[1] else '', ' short' if rs_[2] else '', Xs[ci][-1]), asked.get((ci, end), 0.0) * into_sign(end)))
    stats["re-anchored runs held by the plan"] = len(HELD); stats["re-anchored runs: joints inside a road"] = sum(len(v) for v in STEPS.values())
    for ci in raw_shift:                                            # from here on in A, the lanes' real place (JE), and back at the end
        if 1 in pins[ci]: pins[ci][1] += JE[chains[ci][-1][0]]

    SHIFT = {}; SHA = {}
    for ci, ch in enumerate(chains):
        if ci not in raw_shift: continue
        X = Xs[ci]; V, known, short = raw_shift[ci]; JX = [JE[ch[0][0]]] + [JE[d["ei"]] for d in CH[ci][0]] + [JE[ch[-1][0]]]; V = [v + j for v, j in zip(V, JX)]
        mph = max(chain_mph(edges[ei]) for ei, _ in ch); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph)
        pn = {}
        x0 = X[-1]
        for i, d in enumerate(CH[ci][0]):
            if d["br"]: pn[i + 1] = JX[i + 1]
        if 0 in pins[ci]:
            for i, x in enumerate(X):
                if x <= min(NODE_HOLD_M, 0.3 * x0): pn[i] = pins[ci][0]
        if 1 in pins[ci]:
            for i, x in enumerate(X):
                if x >= x0 - min(NODE_HOLD_M, 0.3 * x0): pn[i] = pins[ci][1]
        k_rate = 1.0 / (LANE_EASE * rate)
        prev = None
        for a_, b_, v_ in merged(ci):
            ii = [i for i, x in enumerate(X) if a_ <= x <= b_]
            if not ii: continue
            fixed = [pn[i] for i in ii if i in pn]
            if fixed: v = fixed[0] if v_ is None else v_
            elif v_ is not None: v = v_
            else:
                v = med([V[i] for i in ii])
                if 0 in pins[ci]: d_ = max(0.0, a_ - NODE_HOLD_M) * k_rate; v = min(max(v, pins[ci][0] - d_), pins[ci][0] + d_)
                if prev: d_ = max(0.0, a_ - prev[0]) * k_rate; v = min(max(v, prev[1] - d_), prev[1] + d_)
                if 1 in pins[ci]: d_ = max(0.0, x0 - NODE_HOLD_M - b_) * k_rate; v = min(max(v, pins[ci][1] - d_), pins[ci][1] + d_)
            prev = (b_, v)
            for i in ii:
                if i not in pn: pn[i] = v
        if short or not known:
            # no place of its own: from one end's to the other's
            v0, v1 = pins[ci].get(0), pins[ci].get(1)
            if v0 is None: v0 = v1 if v1 is not None else 0.0
            if v1 is None: v1 = v0
            # (LANES-15, 12-23) and from a bridge to the next one: the deck keeps the game's own place, so the road has to meet it there (Pleasant
            # Road's lanes stood 4 m beside the bridge's: the road outside the county's survey ran straight from one far junction to the other)
            at_ = {0: v0, len(X) - 1: v1}; at_.update({i: v for i, v in pn.items() if 0 < i < len(X) - 1 and CH[ci][0][i - 1]["br"]}); ia = sorted(at_)
            if len(ia) > 2 and 0 not in pins[ci]: at_[0] = at_[ia[1]]
            if len(ia) > 2 and 1 not in pins[ci]: at_[ia[-1]] = at_[ia[-2]]
            V = [0.0] * len(X)
            for ja, jb in zip(ia, ia[1:]):
                for i in range(ja, jb + 1): V[i] = at_[ja] + (at_[jb] - at_[ja]) * ((X[i] - X[ja]) / (X[jb] - X[ja]) if X[jb] - X[ja] > 1e-6 else 0.0)
        else: V = straight(X, lipschitz(X, V, k_rate, pin=pn or None), LANE_TOL_M, pin=pn or None)
        if max(abs(v) for v in V) < 0.15 and not any(JX): V = [0.0] * len(X)
        SHA[ci] = V; SHIFT[ci] = [v - j for v, j in zip(V, JX)]
    # (LANES-11, 12-23) THE TWO HALVES OF A ROAD LIE BESIDE EACH OTHER. The limit above holds each piece's own wish; what moves the lanes
    # after it - a run re-anchored at a joint, a place shared at a junction - could still lay one half's lanes over the other's (Sharon Road
    # e3343 / e5403 by 2.5 m). Checked where the lanes stand now, and what is too much goes outwards, along the road and through its plain
    # junctions, never faster than lanes ease; a split's own taper, a bridge and the end at a road outside the plan stay where they are.
    if HALVES_APART:
        # (where a piece's lanes stand off its own map line is A - JE: a step the game lays at a joint is run out before the piece's middle)
        def place_of(r_, oi): return 0.0 if r_ is None else (r_[0] - JE[oi]) * (1.0 if r_[1] else -1.0)
        inn = {ci: (1.0 if ch[0][1] else -1.0) for ci, ch in enumerate(chains) if ci in SHA and edges[ch[0][0]]["oneway"]}
        def lanes_in(ei, s): return left_lanes(ei) - max(0.0, LC.PROFILES[newProf[ei]][3] - 0.15) - (missing(ei, s)[0] if NARROW else 0.0)
        # (LANES-12) and the left-turn bay the game itself lays beside them there (PSX_LR_BAYIN: edge, s, metres), which the plan does not draw
        BAYIN = defaultdict(list)
        if os.environ.get('LP_BAYIN'):
            for l_ in open(os.environ['LP_BAYIN'], encoding='utf-8'):
                q = l_.split('\t')
                if q[0].isdigit() and float(q[2]) > 0.05: BAYIN[int(q[0])].append((float(q[1]), float(q[2])))
        def bay_in(ei, s): return max((w for x, w in BAYIN.get(ei, ()) if abs(x - s) <= 7.0), default=0.0)
        def half_edge(ei, s): return lanes_in(ei, s) + bay_in(ei, s)
        def near_split(ei, s): return any(n_ in spltNodes and (s if edges[ei]["a"] == n_ else edges[ei]["length"] - s) < max(25.0, spltReach.get(n_, 0.0)) for n_ in (edges[ei]["a"], edges[ei]["b"]))
        fix = {}; rateOf = {}
        for ci in inn:
            mph = max(chain_mph(edges[ei]) for ei, _ in chains[ci]); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph); rateOf[ci] = 1.0 / (LANE_EASE * rate); X = Xs[ci]; f_ = set()
            for end in (0, 1):
                if PART[ci, end][0] == "rule": f_.add(0 if end == 0 else len(X) - 1)
            for i, d in enumerate(CH[ci][0]):
                if d["br"] or near_split(d["ei"], d["s"]): f_.add(i + 1)
            fix[ci] = f_
        # (LANES-12) beside a split the count above says nothing (its own taper is not known here): there, what the game drew over the other half
        # with a plan that did not push there (LP_LAPS: edge, s, the other, metres), taken off by both, the node itself left where it is
        LAPS = defaultdict(list)
        if os.environ.get('LP_LAPS'):
            for l_ in open(os.environ['LP_LAPS'], encoding='utf-8'):
                q = l_.split('\t')
                if q[0].isdigit() and 0.05 < float(q[3]) < 2.5: LAPS[int(q[0]), int(q[2])].append((float(q[1]), float(q[3])))
        def lap_at(ei, s, oi): return max((v for x, v in LAPS.get((ei, oi), ()) if abs(x - s) <= 7.0), default=0.0)
        lapped = 0
        for (ci, i), (dl, oi, so) in TWIN.items():
            if ci in inn and lap_at(CH[ci][0][i]["ei"], CH[ci][0][i]["s"], oi) > 0.0 and (near_split(CH[ci][0][i]["ei"], CH[ci][0][i]["s"]) or near_split(oi, so)): fix[ci].discard(i + 1); lapped += 1
        stats["samples beside a split pushed off what the game drew there"] = lapped
        first = {ci: list(SHA[ci]) for ci in inn}; moved = set(); worst_ = 0.0
        def lap_first(oi, so, cj):
            r_ = sampled(first, oi, so, lambda t, f: t) if cj in inn else None
            return place_of(r_, oi)
        for turn in range(12):
            caps = defaultdict(list); worst_ = 0.0
            for (ci, i), (dl, oi, so) in TWIN.items():
                if ci not in inn: continue
                d = CH[ci][0][i]; w_ = whereE.get(oi); cj = w_[0] if w_ else None; share = {edges[oi]["a"], edges[oi]["b"]} & {edges[d["ei"]]["a"], edges[d["ei"]]["b"]}
                lap_ = None
                if near_split(d["ei"], d["s"]) or near_split(oi, so):
                    lap_ = lap_at(d["ei"], d["s"], oi)
                    if lap_ <= 0.0: continue
                elif any((d["s"] if edges[d["ei"]]["a"] == n_ else edges[d["ei"]]["length"] - d["s"]) < 25.0 for n_ in share) and deg[next(iter(share))] >= 3 and dl < 8.0: continue
                ot = 0.0
                if cj in inn: r_ = sampled(SHA, oi, so, lambda t, f: t); ot = place_of(r_, oi)
                me = inn[ci] * (SHA[ci][i + 1] - JE[d["ei"]]); ex = half_edge(d["ei"], d["s"]) + half_edge(oi, so) + me + ot - (dl - HALVES_GAP_M)
                if lap_ is not None: ex = lap_ + HALVES_GAP_M + (me - inn[ci] * (first[ci][i + 1] - JE[d["ei"]])) + (ot - lap_first(oi, so, cj))
                if ex <= 0.02 or ex > 6.0: continue
                worst_ = max(worst_, ex); a_ = max(0.0, me); b_ = max(0.0, ot) if cj in inn else 0.0
                give = ex if cj not in inn else ex * a_ / (a_ + b_) if a_ + b_ >= ex else a_ + 0.5 * (ex - a_ - b_)
                if give > 0.01: caps[ci].append((i + 1, inn[ci] * SHA[ci][i + 1] - give))
            if not caps or worst_ < 0.05: break
            hit = set(caps)
            for ci, lst in caps.items():
                X = Xs[ci]; A = [inn[ci] * v for v in SHA[ci]]; k_ = rateOf[ci]
                for j, c_ in lst:
                    for q in range(len(X)): A[q] = min(A[q], c_ + k_ * abs(X[q] - X[j]))
                SHA[ci] = [inn[ci] * v for v in A]
            for hop in range(6):                                       # the place two pieces share at a junction is one place still
                nxt = set()
                for ci in hit:
                    for end in (0, 1):
                        part = PART[ci, end]
                        if part[0] != "pair" or part[1] not in inn: continue
                        cj, ej = part[1], part[2]; i0, j0 = (0 if end == 0 else len(Xs[ci]) - 1), (0 if ej == 0 else len(Xs[cj]) - 1)
                        dn = inn[ci] * (first[ci][i0] - SHA[ci][i0]); dj = inn[cj] * (first[cj][j0] - SHA[cj][j0])
                        if dn <= dj + 0.02: continue
                        c_ = inn[cj] * first[cj][j0] - dn; X = Xs[cj]; k_ = rateOf[cj]; SHA[cj] = [inn[cj] * min(inn[cj] * v, c_ + k_ * abs(x - X[j0])) for v, x in zip(SHA[cj], X)]; nxt.add(cj)
                hit = nxt
                if not hit: break
            for ci in inn:                                             # what does not move holds the lanes beside it
                if not fix[ci] or SHA[ci] == first[ci]: continue
                X = Xs[ci]; k_ = rateOf[ci]; A = [inn[ci] * v for v in SHA[ci]]; F_ = [inn[ci] * v for v in first[ci]]
                for q in range(len(X)): A[q] = max(A[q], max(F_[j] - k_ * abs(X[q] - X[j]) for j in fix[ci]))
                SHA[ci] = [inn[ci] * v for v in A]
        for ci in inn:
            if max(abs(a_ - b_) for a_, b_ in zip(SHA[ci], first[ci])) > 0.05:
                moved.add(ci); JX = [JE[chains[ci][0][0]]] + [JE[d["ei"]] for d in CH[ci][0]] + [JE[chains[ci][-1][0]]]; SHIFT[ci] = [v - j for v, j in zip(SHA[ci], JX)]
        stats["halves moved off the other half: roads (chains)"] = len(moved); stats["  most still too much (m)"] = worst_
        for k_, (dl, oi, so) in TWIN.items():                          # and the kerbs: past the other half's nowhere, whatever lay over it before
            d = CH[k_[0]][0][k_[1]]
            if dl - left_lanes(d["ei"]) - left_lanes(oi) <= TWIN_GAP_M: ROOM[k_] = dl - HALVES_GAP_M

    # ---- the pavement edges, chain frame: (T with ends, known samples) per side
    PAVE = {}; twinCap = {}; holdPin = set(); edgePin = {}         # edgePin[(ci, end, k)]: the kerb's place there (chain frame, k 0 left / 1 right)
    def pave_long(ci):
        ch = chains[ci]; S, ends, x0 = CH[ci]; B = baseK[ci]; X = Xs[ci]; V = SHIFT[ci]; xs = X[1:-1]
        mph = max(chain_mph(edges[ei]) for ei, _ in ch); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph)
        out = []
        for side in ("L", "R"):
            raw = [d[side] if not d["jz"] else None for d in S]
            sm = [None] * len(S)
            for i in range(len(S)):
                if raw[i] is None: continue
                sm[i] = med([raw[j] for j in range(i - 2, i + 3) if 0 <= j < len(S) and raw[j] is not None])
            # (LANES-2, the line gate) a kerb line is smooth: the medians averaged over 50 m
            sm2 = list(sm)
            for i in range(len(S)):
                if sm[i] is None: continue
                nb = [sm[j] for j in range(i - 2, i + 3) if 0 <= j < len(S) and sm[j] is not None]
                sm2[i] = sum(nb) / len(nb)
            sm = sm2; k_ = 0 if side == "L" else 1; sg = 1.0 if side == "L" else -1.0
            rule = [B[i][k_] + sg * V[i + 1] for i in range(len(S))]
            tv, known = [], []
            for i in range(len(S)):
                f = fillv(sm, xs, i, 50.0); known.append(f is not None); tv.append(f if f is not None else rule[i])
            if not any(known) and EDGE_MEETS:
                # (LANES-15) a block whose middle the survey could not measure (Rozzelles Ferry e7596: 15.5 m of pavement on both sides of it, 8 m on
                # it): its samples near the two junctions, no nearer than a corner's radius, say it
                for i, d in enumerate(S):
                    if d[side] is not None and min(d["s"], edges[d["ei"]]["length"] - d["s"]) >= CORNER_M: sm[i] = d[side]
                got_ = [v_ for v_ in sm if v_ is not None]
                if got_:
                    m_ = med(got_); sm = [None if v_ is None else m_ for v_ in sm]; stats["kerb sides known from the samples near a junction only"] += 1
                    tv, known = [], []
                    for i in range(len(S)):
                        f = fillv(sm, xs, i, 120.0); known.append(f is not None); tv.append(f if f is not None else rule[i])
            if not any(known): out.append(None); continue
            twin_ = DIVIDED and edges[ch[0][0]]["oneway"] and (k_ == 0) == ch[0][1] and any((ci, i) in TWIN for i in range(len(S)))
            if twin_ and DIV_RATE <= 0:
                # (LANES-8) a bay in the median that no lane of the plan uses is not opened: bare asphalt swinging out and back beside the lanes;
                # where a lane does open there, the lane's own taper carries the edge out (rule) and the strip beside it keeps its width
                rs_ = no_bulge(xs, [a_ - b_ for a_, b_ in zip(tv, rule)], DENT_M, BULGE_CUT_M); tv = [b_ + r_ for b_, r_ in zip(rule, rs_)]; stats["median edges without the bays no lane uses"] += 1
            if BAYHOST:
                # (LANES-8) beside a mapped bay the kerb keeps to the lanes (bay_hosts), and comes in to them no faster than a kerb does
                q_ = [i for i, d in enumerate(S) if any(((k_ == 0) == d["fwd"]) == lf_ and a_ - 5.0 <= d["s"] <= b_ + 5.0 for lf_, a_, b_ in BAYHOST.get(d["ei"], ()))]
                if q_:
                    stats["kerb sides that leave a mapped bay to the game"] += 1; kB_ = 1.0 / kerb_run(mph, rate)
                    for i in range(len(S)): tv[i] = min(tv[i], rule[i] + kB_ * min(abs(xs[i] - xs[j]) for j in q_)); known[i] = known[i] or i in q_
            eA, eB, pn = tv[0], tv[-1], {}; own = set()               # own: knots where the game's own edge stands (its tapers in it)
            for i, d in enumerate(S):
                if d["br"]: pn[i + 1] = B[i][k_]; own.add(i + 1)       # a bridge keeps the rule's section
            for a_, b_, v_ in HOLDZ.get(ci, []):
                if v_ is None: continue                                # a split's taper: the carriageway's own section rides it
                for i, d in enumerate(S):
                    if a_ <= d["x"] <= b_: pn[i + 1] = B[i][k_]; own.add(i + 1)
            for end in (0, 1):
                v = edgePin.get((ci, end, k_)); ix = 0 if end == 0 else len(X) - 1
                if DIVIDED and v is None and PART[ci, end][0] == "rule" and deg[node_of(ci, end)] >= 3 and node_of(ci, end) not in spltNodes and S and k_ == (0 if S[0 if end == 0 else -1]["fwd"] else 1) and (ci, 0 if end == 0 else len(S) - 1) in TWIN:
                    continue                                           # the median side at a crossing with an undivided road: the survey's place, not the rule's
                if v is None and PART[ci, end][0] == "rule":
                    v = B[0 if end == 0 else -1][k_] + ((1.0 if k_ == 0 else -1.0) * SHIFT[ci][ix] if (ci, end) in asked else 0.0); own.add(ix)
                    if (ci, end) in NEXT:                              # never wider than the piece it meets there
                        nb_ = rule_edges(NEXT[ci, end], node_of(ci, end), into=(end == 0))[k_]; v = nb_ if deg[node_of(ci, end)] == 2 else min(v, nb_)
                if v is None: continue
                if end == 0: eA = v
                else: eB = v
                pn[ix] = v
                if (ci, end, k_) in holdPin:                           # (as far as the junction's own pavement reaches, or the kerb is somewhere else where the ribbon ends)
                    for q_, xq in enumerate(X):
                        if abs(xq - X[ix]) <= min(NODE_HOLD_M - 2.0, 0.45 * X[-1]): pn[q_] = v
            # which way the traffic beside this kerb runs: the chain's own way on its right side and on both sides of a one-way road
            ow_ = edges[ch[0][0]]["oneway"]; with_ = ch[0][1] if ow_ else k_ == 1; kE = 1.0 / kerb_run(mph, rate)
            kO = 1.0 / max(10.0, KERB_OPEN * bay_rate(mph)) if KERB_OPEN > 0 else kE; kC = 1.0 / (KERB_CLOSE * max(15.0, rate)) if KERB_CLOSE > 0 else kE
            up_, dn_ = (kO, kC) if with_ else (kC, kO)
            if twin_ and DIV_RATE > 0: up_ = dn_ = 1.0 / DIV_RATE      # a turn bay in the median opens and closes in 15 m or so
            T0 = lipschitz2(X, [eA] + tv + [eB], up_, dn_, pin=pn or None)
            T = straight(X, T0, KERB_TOL, pin=pn or None)
            # a parking or bike lane (a metre and more past the rule's own shoulder over most of the road between two junctions)
            # keeps its edge line: decided once for the whole of it
            # (a stretch of the road with one lane count at a time: where the count changes, the lines change anyway)
            run, runs = {}, []
            for ei, _ in ch:
                if not runs or newProf[runs[-1][-1]] != newProf[ei]: runs.append([])
                runs[-1].append(ei); run[ei] = len(runs) - 1
            wd = defaultdict(list)
            for i, d in enumerate(S):
                if known[i]: wd[run[d["ei"]]].append(T[i + 1] - rule[i])
            keep = {}
            for ei, _ in ch:
                w_ = sorted(wd[run[ei]]); keep[ei] = bool(w_) and w_[len(w_) // 2] >= 1.0
            # (nobody parks on a divided road's median side: there the pavement ends a shoulder's width outside the lane)
            for i, d in enumerate(S):
                if (k_ == 0) == d["fwd"] and (ci, i) in TWIN: keep[d["ei"]] = False
            # (the line gate) a stretch with no edge line of its own: the kerb lane is never wider than 5.1 m, so a local bulge of
            # the survey (a bus bay, a drive's flare) is cut to a kerb 1.4 m outside the lane
            capped = False; Tc = list(T0); cap = [1e9] * len(X)
            for i, d in enumerate(S):
                if i + 1 in pn: continue
                sh_ = LC.PROFILES[newProf[d["ei"]]][3 if (k_ == 0) == d["fwd"] else 4]
                lim_ = rule[i] - sh_ + max(3.6 if keep[d["ei"]] else 1.4, sh_)   # (a parking lane outside an edge line: 3.6 m at most)
                if DIVIDED and edges[d["ei"]]["oneway"] and edges[d["ei"]]["name"] and raw[i] is not None:
                    if DIV_RATE > 0: lim_ = 1e8 if (k_ == 0) == d["fwd"] and (ci, i) in TWIN else max(lim_, rule[i] - sh_ + DIV_OUT_M)
                    # (LANES-8, the line gate) a strip outside the lanes is a shoulder, 4 m at the most, and it has its edge line; without one 1.4 m
                    elif (k_ == 0) == d["fwd"] and (ci, i) in TWIN: lim_ = rule[i] - sh_ + 3.8
                    elif keep[d["ei"]]: lim_ = max(lim_, rule[i] - sh_ + 3.8)
                elif DIVIDED and (k_ == 0) == d["fwd"] and (ci, i) in TWIN: lim_ = 1e8 if DIV_RATE > 0 else rule[i] - sh_ + 3.8
                lim_ = min(lim_, max(twinCap.get((ci, i, k_), 1e9), rule[i] - sh_ + 0.15))
                # (LANES-8, the line gate) beside a lane that is still opening or already ending the kerb goes with the lane, as today: the survey's
                # full width there is a lane with no line (Eastway Drive e18900: 7 m from the last line to the kerb)
                if TAPER_KERB and base[ci][i][k_] - B[i][k_] > 0.05 and not keep[d["ei"]]: lim_ = min(lim_, rule[i] - sh_ + max(sh_, 0.6)); stats["samples: the kerb goes with a lane's taper"] += 1
                cap[i + 1] = lim_
                if T[i + 1] > lim_ + 0.005 or Tc[i + 1] > lim_ + 0.005: Tc[i + 1] = min(Tc[i + 1], lim_); capped = True
            if capped:
                stats["kerb sides with a local bulge cut"] += 1
                T0 = lipschitz2(X, Tc, up_, dn_, pin=pn or None, low=True)
                T = straight(X, T0, KERB_TOL, pin=pn or None, cap=cap)
            # where a lane opens the kerb opens with it (at the lane's own rate), as far as the survey has the pavement for it
            need = [min(tv[i], rule[i]) if known[i] else T[i + 1] for i in range(len(S))]
            F = lipschitz(X, [T[0]] + need + [T[-1]], 1.0 / max(10.0, rate), pin={**pn, 0: T[0], len(X) - 1: T[-1]}, low=True)
            if any(f_ > t_ + 0.02 for t_, f_ in zip(T, F)):
                pe = {**pn, 0: T[0], len(X) - 1: T[-1]}
                T = straight(X, [max(a_, b_) for a_, b_ in zip(T0, F)], KERB_TOL, pin=pe, cap=[max(c_, f_) for c_, f_ in zip(cap, F)], floor=F)
            if 1 in own: own.add(0)
            if len(X) - 2 in own: own.add(len(X) - 1)
            out.append((T, keep, own))
        return out
    for ci in raw_shift:
        if not raw_shift[ci][2]: PAVE[ci] = pave_long(ci)
    # a MITRED node: the through road's two pieces meet section to section, so their kerbs have one place there (the mean of the
    # two; the known one's neighbour's rule edge where only one side of the node is surveyed)
    for (ci, end), part in PART.items():
        if part[0] != "pair" or (ci, end) not in NEXT or ci not in PAVE: continue
        cj, ej = part[1], part[2]; same = ej != end
        for k_ in (0, 1):
            if PAVE[ci][k_] is None: continue
            vi = PAVE[ci][k_][0][-1 if end == 1 else 0]; kj = k_ if same else 1 - k_
            if cj in PAVE and PAVE[cj][kj] is not None: vj = PAVE[cj][kj][0][-1 if ej == 1 else 0]; edgePin[ci, end, k_] = 0.5 * (vi + vj)
            else:
                nb_ = rule_edges(NEXT[ci, end], node_of(ci, end), into=(end == 0))[k_]
                sg = 1.0 if k_ == 0 else -1.0; edgePin[ci, end, k_] = nb_ + sg * SHIFT[ci][-1 if end == 1 else 0]
    # (LANES-15, 12-23) THE KERB GOES STRAIGHT ON ACROSS A JUNCTION where the survey's does. A strip outside the lanes is cut to 1.4 m on a block
    # without an edge line and to 3.6 m on one with it, so the two sides of a crossing could stand 2 m apart on one and the same pavement.
    # Where the plan's step is larger than the survey's own, both arms end where the survey has them (3.6 m outside the lanes at the most).
    ownPin = set(); KERBSTEP = {}                                   # KERBSTEP: (edge, end, side of a -> b) -> the survey's own kerb there, metres outward, where it steps across the junction
    if EDGE_MEETS:
        for (ci, end), part in sorted(PART.items()):
            if part[0] != "pair" or ci not in Xs or part[1] not in Xs or (part[1], part[2]) < (ci, end): continue
            got = []
            for (c_, e_) in ((ci, end), (part[1], part[2])):
                S = CH[c_][0]; x_ = 0.0 if e_ == 0 else Xs[c_][-1]
                if not S: break
                got.append([sorted((abs(d["x"] - x_), d["L" if k_ == 0 else "R"]) for d in S if d["L" if k_ == 0 else "R"] is not None and CORNER_M <= abs(d["x"] - x_) <= 60.0)[:3] for k_ in (0, 1)])
            if len(got) != 2: continue
            for k_ in (0, 1):
                kj = k_ if part[2] != end else 1 - k_; qi, qj = got[0][k_], got[1][kj]
                if not qi or not qj: continue
                vi, vj = med([v for _, v in qi]), med([v for _, v in qj])
                if abs(vi - vj) <= 0.5: continue
                if HALVES_APART and any(edges[CH[c_][0][0 if e_ == 0 else -1]["ei"]]["oneway"] and v_ > half_edge(CH[c_][0][0 if e_ == 0 else -1]["ei"], CH[c_][0][0 if e_ == 0 else -1]["s"]) + 6.0 for c_, e_, v_ in ((ci, end, vi), (part[1], part[2], vj))): continue     # (a half's survey runs over the median to the far kerb)
                for (c_, e_, kk_, v_) in ((ci, end, k_, vi), (part[1], part[2], kj, vj)):
                    d = CH[c_][0][0 if e_ == 0 else -1]; KERBSTEP[d["ei"], 0 if edges[d["ei"]]["a"] == node_of(c_, e_) else 1, 0 if (kk_ == 0) == d["fwd"] else 1] = v_
        stats["kerbs the survey itself steps across a junction"] = len(KERBSTEP) // 2
        def near_sv(ci, end, k_):
            S = CH[ci][0]; x_ = 0.0 if end == 0 else Xs[ci][-1]; side = "L" if k_ == 0 else "R"
            q_ = sorted((abs(d["x"] - x_), i) for i, d in enumerate(S) if d[side] is not None and CORNER_M <= abs(d["x"] - x_) <= 60.0)[:3]
            if not q_: return None
            i = 0 if end == 0 else len(S) - 1; d = S[i]; sg = 1.0 if k_ == 0 else -1.0
            if d["br"] or ((k_ == 0) == d["fwd"] and (ci, i) in TWIN): return None                  # (a divided road's median side has its own rules)
            ru = baseK[ci][i][k_] + sg * SHIFT[ci][i + 1]; sh_ = LC.PROFILES[newProf[d["ei"]]][3 if (k_ == 0) == d["fwd"] else 4]
            return min(max(med([S[j][side] for _, j in q_]), ru - sh_ + min(sh_, 0.3)), ru - sh_ + 3.6)
        for (ci, end), part in sorted(PART.items()):
            if part[0] != "pair" or (ci, end) in NEXT or ci not in PAVE or part[1] not in PAVE or (part[1], part[2]) < (ci, end) or node_of(ci, end) in spltNodes: continue
            cj, ej = part[1], part[2]
            for k_ in (0, 1):
                kj = k_ if ej != end else 1 - k_
                if PAVE[ci][k_] is None or PAVE[cj][kj] is None: continue
                vi, vj = PAVE[ci][k_][0][-1 if end == 1 else 0], PAVE[cj][kj][0][-1 if ej == 1 else 0]
                if abs(vi - vj) <= 0.45: continue
                ti, tj = near_sv(ci, end, k_), near_sv(cj, ej, kj)
                if ti is None or tj is None: stats["kerbs that step across a junction: survey not known there"] += 1; continue
                if abs(ti - tj) >= abs(vi - vj) - 0.2: stats["kerbs that step across a junction as the survey's do"] += 1; continue
                if abs(ti - tj) <= 0.6: ti = tj = 0.5 * (ti + tj)
                else: ownPin.update(((ci, end, k_), (cj, ej, kj)))
                edgePin[ci, end, k_] = ti; edgePin[cj, ej, kj] = tj; stats["kerbs that stepped across a junction: set to the survey"] += 1
    kvar, kval, spans = {}, {}, []
    for (ci, end, k_), v in edgePin.items():
        if PART[ci, end][0] != "pair": kvar[ci, end, k_] = (ci, end, k_); kval[ci, end, k_] = v; continue
        cj, ej = PART[ci, end][1], PART[ci, end][2]; kj = k_ if ej != end else 1 - k_
        me = (ci, end, k_); ot = (cj, ej, kj); key = min(me, ot) if ot in edgePin and me not in ownPin else me
        kvar[me] = key; kval[key] = edgePin[key]
    for ci in {k[0] for k in edgePin}:
        X = Xs[ci]; x0 = X[-1]; mph = max(chain_mph(edges[ei]) for ei, _ in chains[ci]); rate = max(20.0, mph * mph / 60.0 if mph <= 40 else mph); kk = 1.0 / kerb_run(mph, rate)
        for k_ in (0, 1):
            if PAVE[ci][k_] is None: continue
            T, _, own = PAVE[ci][k_]; a_, b_ = kvar.get((ci, 0, k_)), kvar.get((ci, 1, k_))
            if a_ and b_: spans.append((a_, 1, 0.0, b_, 1, 0.0, kk * x0))
            for ix in own:
                if a_ and ix != 0: spans.append((a_, 1, 0.0, None, 0, T[ix], kk * X[ix]))
                if b_ and ix != len(X) - 1: spans.append((None, 0, T[ix], b_, 1, 0.0, kk * (x0 - X[ix])))
    stats["kerb places at junctions still too close (m)"] = relax(kval.get, kval.__setitem__, spans)
    for me, key in kvar.items(): edgePin[me] = kval[key]
    # the inner kerbs of a divided road's two carriageways
    cutk = 0
    for (ci, i), (dl, oi, so) in TWIN.items():
        if ci not in PAVE: continue
        d = CH[ci][0][i]; k_ = 0 if d["fwd"] else 1
        if PAVE[ci][k_] is None: continue
        me = PAVE[ci][k_][0][i + 1]; r_ = sampled(PAVE, oi, so, lambda t, f: t[0 if f else 1][0] if t[0 if f else 1] is not None else None)
        ot = left_lanes(oi) if r_ is None else r_[0]
        ex = me + ot - ROOM[ci, i]
        if ex > 0.01: twinCap[ci, i, k_] = me - (0.5 if r_ is not None else 1.0) * ex; cutk += 1
    if HALVES_APART:
        # (LANES-12) the ribbon ends where the lanes and their bay do when the survey's kerb is nearer: each half as it is drawn, and what
        # lies over the other goes off the strip outside the lanes, in proportion to it
        more = 0
        for (ci, i), (dl, oi, so) in TWIN.items():
            if ci not in PAVE or ci not in inn: continue
            d = CH[ci][0][i]; k_ = 0 if d["fwd"] else 1
            if PAVE[ci][k_] is None: continue
            f0 = half_edge(d["ei"], d["s"]) + inn[ci] * (SHA[ci][i + 1] - JE[d["ei"]]); r_ = sampled(SHA, oi, so, lambda t, f: t); f1 = half_edge(oi, so) + place_of(r_, oi)
            q_ = sampled(PAVE, oi, so, lambda t, f: t[0 if f else 1][0] if t[0 if f else 1] is not None else None)
            k0 = max(f0, min(PAVE[ci][k_][0][i + 1], twinCap.get((ci, i, k_), 1e9))); k1 = max(f1, q_[0] if q_ is not None else left_lanes(oi)); ex = k0 + k1 - (dl - HALVES_GAP_M)
            if ex > 0.01 and k0 - f0 > 0.01: twinCap[ci, i, k_] = min(twinCap.get((ci, i, k_), 1e9), max(f0, k0 - ex * ((k0 - f0) / (k0 - f0 + k1 - f1) if q_ is not None else 1.0))); more += 1
        stats["samples: inner kerbs kept off the other half's lanes or its bay"] = more
    stats["samples: inner kerbs kept off the other carriageway"] = cutk
    # (12-22) ... and where a kerb has one place for the two pieces that meet at a junction, that place too: a median's nose was
    # lost there, the kerb standing 0.2 m too far in over the last 30 m (N Sharon Amity at Shamrock)
    if KEEP_MEDIANS:
        low_ = {}
        for (ci, end, k_), key in kvar.items():
            if ci not in PAVE or PAVE[ci][k_] is None: continue
            i = 0 if end == 0 else len(CH[ci][0]) - 1; d = CH[ci][0][i]; c_ = twinCap.get((ci, i, k_))
            if c_ is None: continue
            sh_ = LC.PROFILES[newProf[d["ei"]]][3 if (k_ == 0) == d["fwd"] else 4]
            c_ = max(c_, baseK[ci][i][k_] + (1.0 if k_ == 0 else -1.0) * SHIFT[ci][i + 1] - sh_ + 0.15)
            if c_ < kval[key] - 0.01: low_[key] = min(low_.get(key, 1e9), c_)
        for key, c_ in low_.items(): kval[key] = c_
        for me, key in kvar.items(): edgePin[me] = kval[key]
        stats["kerb places at junctions held off a median"] = len(low_)
    for ci in {k[0] for k in edgePin} | {k[0] for k in twinCap}: PAVE[ci] = pave_long(ci)
    for ci in raw_shift:
        if ci in PAVE: continue
        # a SHORT piece between two junctions: its samples are the junctions' own pavement; it runs from one straight-on
        # neighbour's edges to the other's (the rule's where it has none)
        X = Xs[ci]; B = base[ci]; V = SHIFT[ci]; x0 = X[-1]; out = []
        for k_ in (0, 1):
            sg = 1.0 if k_ == 0 else -1.0; ev = []; kp = False
            for end in (0, 1):
                part = PART[ci, end]; v = None
                if part[0] == "pair" and part[1] in PAVE:
                    pj = PAVE[part[1]]; same = part[2] != end       # the neighbour's chain runs the same way through the node
                    q = pj[k_ if same else 1 - k_]
                    if q is not None: v = q[0][-1] if part[2] == 1 else q[0][0]; kp = kp or q[1].get(chains[part[1]][-1 if part[2] == 1 else 0][0], False)
                ev.append(v)
            if ev[0] is None and ev[1] is None: out.append(None); continue
            if ev[0] is None: ev[0] = ev[1]
            if ev[1] is None: ev[1] = ev[0]
            out.append(([ev[0] + (ev[1] - ev[0]) * (x / x0 if x0 > 0 else 0.0) for x in X], {ei: kp for ei, _ in chains[ci]}, set()))
        PAVE[ci] = out

    realE = {CH[ci][0][i]["ei"] for ci, i in TWIN}                     # (ROADSALL, flags & 16) one-way roads whose real edges the plan holds
    # (LANES-15, -20) LP_KERBMEET: what the straight-on check still finds, put right place by place (node, edge, r or l travelling into the node, metres
    # from the map line to the kerb): both kerbs on the survey's line where it has one, else the two on one line, never inside the lanes. Last of all, so
    # that no cap and no other pin moves it again: full as far as the junction's own pavement reaches, then back to the kerb's own line at a kerb's rate
    if os.environ.get('LP_KERBMEET'):
        KM = {}; want_ = defaultdict(dict)
        for ln_ in open(os.environ['LP_KERBMEET'], encoding='utf-8'):
            q = ln_.split('\t')
            if q[0].isdigit(): KM[int(q[0]), int(q[1]), q[2]] = float(q[3])
        for (ci, end), part in sorted(PART.items()):
            if ci not in PAVE or not CH[ci][0]: continue
            S = CH[ci][0]; i = 0 if end == 0 else len(S) - 1; d = S[i]; n = node_of(ci, end)
            for sd_, k_ in (("r", end), ("l", 1 - end)):
                v = KM.get((n, d["ei"], sd_))
                if v is None: continue
                if d["br"] or n in spltNodes or any(v_ is not None and a_ <= d["x"] <= b_ for a_, b_, v_ in HOLDZ.get(ci, [])): stats["kerb places asked for: not this one's to give"] += 1; continue
                want_[ci, k_][end] = v
        for (ci, k_), ask in want_.items():
            S = CH[ci][0]; X = Xs[ci]; x0 = X[-1]; sg = 1.0 if k_ == 0 else -1.0; B = baseK[ci]; V = SHIFT[ci]; sh_ = []; lane_ = []
            for q_ in range(len(X)):
                i = min(max(q_ - 1, 0), len(S) - 1); d = S[i]; sh_.append(LC.PROFILES[newProf[d["ei"]]][3 if (k_ == 0) == d["fwd"] else 4]); lane_.append(B[i][k_] + sg * V[q_] - sh_[-1])
            had = PAVE[ci][k_]
            if had is None: T, keep, own = [a_ + b_ for a_, b_ in zip(lane_, sh_)], {ei: False for ei, _ in chains[ci]}, set(range(len(X)))
            else: T, keep, own = list(had[0]), had[1], set(had[2])
            mph = max(chain_mph(edges[ei]) for ei, _ in chains[ci]); run_ = kerb_run(mph, max(20.0, mph * mph / 60.0 if mph <= 40 else mph)); H = min(NODE_HOLD_M - 2.0, 0.45 * x0); wt = []
            for end, v in sorted(ask.items()):
                ix = 0 if end == 0 else len(X) - 1; d = S[0 if end == 0 else -1]; me = (ci, 0 if end == 0 else len(S) - 1)
                median_ = (k_ == 0) == d["fwd"] and me in TWIN; out_ = 3.6 if keep.get(d["ei"]) or d["ei"] in realE else max(1.4, sh_[ix])
                v = min(max(v, lane_[ix] + min(sh_[ix], 0.3)), lane_[ix] + out_)
                if median_ and v > T[ix]: stats["kerb places asked for: a median is not cut back"] += 1; continue
                # (constant over the hold: the ribbon ends anywhere in it and what the map line and the survey do there must not show; beyond it what is left over)
                xh = X[ix] + (H if end == 0 else -H); j = min(range(len(X) - 1), key=lambda q: 0.0 if X[q] <= xh <= X[q + 1] else min(abs(xh - X[q]), abs(xh - X[q + 1]))); th = T[j] + (T[j + 1] - T[j]) * min(1.0, max(0.0, (xh - X[j]) / max(1e-6, X[j + 1] - X[j])))
                r_ = max(4.0, min(run_ * abs(v - th), x0 - H - (H if len(ask) == 2 else 0.0)))
                wt.append([(v - T[q_], 1.0) if abs(x - X[ix]) <= H else (v - th, max(0.0, 1.0 - (abs(x - X[ix]) - H) / r_)) for q_, x in enumerate(X)]); stats["kerb places asked for: set"] += 1
            if not wt: continue
            new_ = []
            for q_ in range(len(X)):
                su = max(1.0, sum(w[q_][1] for w in wt)); dl_ = sum(w[q_][0] * w[q_][1] / su for w in wt)
                new_.append(max(T[q_] + dl_, min(T[q_], lane_[q_] + min(sh_[q_], 0.3))))
                if abs(dl_) > 0.01: own.discard(q_)
            PAVE[ci][k_] = (new_, keep, own)

    if os.environ.get('LP_DBGAPART') and HALVES_APART:
        with open(os.environ['LP_DBGAPART'], 'w', encoding='utf-8') as f_:
            f_.write('edge\ts\tother\tso\tdl\thalf\thalf_o\tshift\tshift_o\tlanes_ex\tkerb\tkerb_o\tkerb_ex\tsplit\tfix\tdivided_o\tends\n')
            for (ci, i), (dl, oi, so) in sorted(TWIN.items()):
                d = CH[ci][0][i]; w_ = whereE.get(oi); r_ = sampled(SHA, oi, so, lambda t, f: t); ot = place_of(r_, oi); me = (1.0 if d['fwd'] else -1.0) * (SHA[ci][i + 1] - JE[d['ei']])
                k_ = 0 if d['fwd'] else 1; ka = PAVE[ci][k_][0][i + 1] if ci in PAVE and PAVE[ci][k_] is not None else None
                q_ = sampled(PAVE, oi, so, lambda t, f: t[0 if f else 1][0] if t[0 if f else 1] is not None else None); kb = None if q_ is None else q_[0]
                ha, hb = half_edge(d['ei'], d['s']), half_edge(oi, so); na = lambda v: '-' if v is None else '%.2f' % v
                f_.write('\t'.join(map(str, (d['ei'], '%.0f' % d['s'], oi, '%.0f' % so, '%.2f' % dl, '%.2f' % ha, '%.2f' % hb, '%.2f' % me, '%.2f' % ot, '%.2f' % (ha + hb + me + ot - dl), na(ka), na(kb), na(None if ka is None else ka + (kb if kb is not None else left_lanes(oi) + ot) - dl),
                                             int(near_split(d['ei'], d['s'])) + 2 * int(near_split(oi, so)), int(ci in fix and i + 1 in fix[ci]), int(w_ is not None and w_[0] in inn), PART[ci, 0][0] + '/' + PART[ci, 1][0]))) + '\n')

    # ---- back to the edges' own frames and grids
    for ci, ch in enumerate(chains):
        if ci not in PAVE: continue
        X = Xs[ci]; shFull = SHA[ci]; out = PAVE[ci]; S, ends, x0 = CH[ci]
        if out[0] is None and out[1] is None and max(abs(v) for v in shFull) == 0.0 and not any(SHIFT[ci]) and all(newProf[ei] == edges[ei]["prof"] for ei, _ in ch): continue
        order = [c[0] for c in ch]
        def at(arr, x):
            lo, hi = 0, len(X) - 1
            if x <= X[0]: return arr[0]
            if x >= X[-1]: return arr[-1]
            while hi - lo > 1:
                m = (lo + hi) // 2
                if X[m] <= x: lo = m
                else: hi = m
            t = (x - X[lo]) / max(1e-6, X[hi] - X[lo]); return arr[lo] + (arr[hi] - arr[lo]) * t
        def ruled(k_, x):
            ow_ = out[k_][2]
            if not ow_: return False
            j = min(range(len(X)), key=lambda q: abs(X[q] - x))
            if abs(X[j] - x) < 0.05: return j in ow_
            lo = max((q for q in range(len(X)) if X[q] <= x), default=0); hi = min((q for q in range(len(X)) if X[q] >= x), default=len(X) - 1)
            return lo in ow_ or hi in ow_
        for ei, fwd in ch:
            e = edges[ei]; ln = e["length"]; s0, st, smp = W[ei]
            xa, xb = ends[order.index(ei)]
            ks = [k for k in range(len(smp)) if 0 <= s0 + k * st <= ln]
            k0 = ks[0] if ks else 0
            pts = [0.0] + [s0 + k * st for k in ks] + [ln]
            off = offN[ei]
            knots = []
            for s in pts:
                x = (xa + s) if fwd else (xa - s)
                vL = at(out[0][0], x) if out[0] and not ruled(0, x) else None
                vR = at(out[1][0], x) if out[1] and not ruled(1, x) else None
                vS = at(shFull, x) - JE[ei]
                if not fwd: vL, vR, vS = vR, vL, -vS
                if ei in HANDS: vL, vR, vS = by_hand(HANDS[ei], s, vL, vR, vS + off); vS -= off
                q = lambda v: UNK if v is None else int(round(v * 100.0))
                knots.append((q(vL), q(vR), int(round((off + vS) * 100.0))))   # (v2) the lanes' centre off the map line
            keep = [bool(out[0] and out[0][1].get(ei)), bool(out[1] and out[1][1].get(ei))]
            if not fwd: keep.reverse()
            # (LANES-5) no edge line on a local street: the photographs show none on one of the seven seen (Ideal Way, Sarah Marks,
            # State, Ruby, Ambassador ...); its pavement stays as wide as surveyed. Where a photograph shows a kerbed street with
            # no edge line (side none), the same (West Craighead Road, Atando Avenue)
            if LOCAL_EDGE == 0 and e["cls"] == 0 and any(keep) and ei not in edgeSeen: keep = [False, False]; stats["local streets: edge line left out, km"] += ln / 1000.0
            for k in (0, 1):
                if not keep[k] and (ei, k) in edgeOn: keep[k] = True; stats["edge lines the photograph shows"] += 1
                if keep[k] and (ei, k) in edgeNone: keep[k] = False; stats["edge lines left out (none in the photograph)"] += 1
            frm, to = e["prof"], newProf[ei]
            plan[ei] = (frm, to if to != frm else 255, s0 + k0 * st, len(ks), None if e["bridge"] else knots, (2 if keep[0] else 0) | (4 if keep[1] else 0) | (16 if DIVIDED and ei in realE else 0) | (64 if (ei, 0) in heldRec else 0) | (128 if (ei, 1) in heldRec else 0))
            stats["edges planned"] += 1; stats["km planned"] += ln / 1000.0
            if to != frm: stats["edges with their lane count changed"] += 1
    stats["chain ends: met section to section (mitred)"] = len(NEXT)
    stats["chain ends: a straight-on pair"] = sum(1 for v in PART.values() if v[0] == "pair")
    stats["chain ends: met on the rule's line"] = sum(1 for v in PART.values() if v[0] == "rule")
    stats["chain ends: free (a side road's mouth, a dead end)"] = sum(1 for v in PART.values() if v[0] == "free")
    stats["short pieces between junctions"] = sum(1 for v in raw_shift.values() if v[2])

    buf = bytearray(struct.pack("<4sii", b"PLNP", 3, ne))
    for ei in range(ne):
        p = plan[ei]
        if p is None:
            buf += struct.pack("<BBB", edges[ei]["prof"], 255, 0); continue
        frm, to, s0, n, knots, kfl = p
        q_ = split.get(ei); set_ = b"" if q_ is None else struct.pack("<BBBBB", q_["nF"], q_["nB"], q_["centre"] | (16 if q_.get("painted") else 0), q_["tF"], q_["tB"])   # (LANES-12: 16 = its yellow lines are in the photograph)
        if q_ is not None: kfl |= 8
        if ei in offSet: kfl |= 32; set_ += struct.pack("<h", int(round(offN[ei] * 100.0)))      # (LANES-6) the rule's place of its lanes, cm (+ left)
        if knots is None:
            buf += struct.pack("<BBB", frm, to, kfl & 40) + set_; continue
        buf += struct.pack("<BBB", frm, to, 1 | kfl) + set_ + struct.pack("<Hf", n, s0)
        for kn in knots: buf += struct.pack("<hhh", *kn)
    # (LANES-6, 12-23) after the edges, where a photograph shows how far a turn lane's solid line runs: "TRNS", their number, and for each
    # int32 edge, uint8 traffic (0 a->b, 1 b->a), uint8 side (0 left, 1 right), uint8 kind, float s0, float s1:
    #   kind 0: a lane that turns at that traffic's own junction, solid for s1 metres back from its stop line (it may run back over further edges);
    #   kind 1: a bay that ends inside the piece of road (a drive the map has not got), solid and with its arrows from s0 to s1 metres from node a
    #   kind 2: (traffic = the end, 0 a / 1 b) the road has all its lanes s1 metres from that end: the lanes that open there open in that length
    #           (s0 = 1: s1 is an upper bound, the photograph begins there)
    #   kind 10 + n: (traffic = the end, side 0 left / 1 right of a -> b / 2 the centre lane) n of the road's lanes on that side are not there yet
    #           at that end, a junction: they open so that all are there s1 metres from it
    #   kind 4: (traffic = the end) over the last s1 metres before that end the two-way centre lane is the arriving traffic's own turn lane
    if POCKETS:
        runs = {}
        if OPENINGS:
            for (ei, end), m_ in lane_photos.openings(os.environ.get('LP_STRIPS', ''), edges, split).items():
                if plan[ei] is not None: runs[ei, end, 2, 2] = (1.0 if m_ < 0 else 0.0, abs(m_))
        for (ei, end), rec_ in NARROW.items():
            if plan[ei] is None: continue
            for sd, n_, m_ in rec_: runs[ei, end, sd, 10 + n_] = (0.0, m_)
        for ln_ in open(POCKETS, encoding="utf-8"):
            q = ln_.rstrip("\n").split("\t")
            if len(q) < 13 or not q[0].isdigit() or q[4] != "1" or q[7] not in ("seen", "part") or q[2] not in "FB" or q[3] not in "LR": continue
            ei, dir_, side = int(q[0]), "FB".index(q[2]), "LR".index(q[3]); cut = q[12] == "1"; full = float(q[5]) if q[5] != "?" else 0.0
            if ei >= ne or plan[ei] is None: continue
            if q[1] in "ab":
                if (q[1] == "b") != (dir_ == 0): continue                  # (a lane's own junction is where its traffic goes)
                k = (ei, dir_, side, 0); least = (60.0, 48.0)[side] if cut else 0.0       # a pocket cut by the photograph's edge: at least the common length
                runs[k] = (0.0, max(full, least, 9.0))
            elif q[9] != "?" and q[10] != "?":
                s0, s1 = float(q[9]), float(q[10]); k = (ei, dir_, side, 1)
                if cut:
                    # it runs out of the photograph: if this traffic's lane turns at its own junction it is that lane (seen this far back at least)
                    p_ = split.get(ei); bits = 0 if p_ is None else (p_["tF"], p_["tB"])[dir_]; n_ = 0 if p_ is None else (p_["nF"], p_["nB"])[dir_]
                    if n_ >= 2 and bits & (1 << (n_ - 1) if side else 1): runs[ei, dir_, side, 0] = (0.0, max((60.0, 48.0)[side], edges[ei]["length"] - s0 if dir_ == 0 else s1))
                    continue                                                # (else: how it ends is not known)
                runs[k] = (s0, s1)
        if CENTRE:
            set3 = turn_bays.read_lset(sys.argv[1], '<BBB')
            def set_now(i):
                if i in split: return split[i]["nF"], split[i]["nB"], split[i]["centre"]
                if set3 is None: p_ = LC.PROFILES[edges[i]["prof"]]; return turn_bays.split_of(edges[i]["prof"], LC.PROFILES) + ((0 if p_[1] else 2 if p_[2] % 2 else 1),)
                return set3[i]
            for (ei, end), m_ in lane_photos.centre_pockets(os.environ.get('LP_STRIPS', ''), edges, set_now).items():
                if ei not in left_out: runs[ei, end, 0, 4] = (0.0, m_)
            stats["two-way centre lanes that end in a pocket, as photographed"] = sum(1 for k in runs if k[3] == 4)
        buf += struct.pack("<4si", b"TRNS", len(runs))
        for (ei, dir_, side, kind), (s0, s1) in sorted(runs.items()): buf += struct.pack("<iBBBff", ei, dir_, side, kind, s0, s1)
        # (LANES-16) after them "KSTP", their number, and for each int32 4 x edge + 2 x end + side of a -> b, float metres: across the junction at that end the
        # surveyed kerb steps by itself, here it stands so far outward from the map line (for the line gate's STRAIGHT; an older reader stops before it)
        ks_ = [(4 * ei + 2 * end + sd, v) for (ei, end, sd), v in sorted(KERBSTEP.items()) if plan[ei] is not None]; buf += struct.pack("<4si", b"KSTP", len(ks_))
        for k, v in ks_: buf += struct.pack("<if", k, v)
        stats["road ends whose lanes open in the length photographed"] = sum(1 for k in runs if k[3] == 2)
        stats["turn lanes with their solid line as photographed"] = sum(1 for k in runs if k[3] == 0); stats["bays that end inside a piece of road, as photographed"] = sum(1 for k in runs if k[3] == 1)
    open(dst, "wb").write(buf)
    print(f"lane plan: {ne} edges, {len(buf)} bytes -> {dst}")
    if DIVIDED: print('  divided roads, samples (10 m): ' + '; '.join('%s %d' % q for q in sorted(divd.items())))
    for k in sorted(stats): print(f"  {k}: {stats[k]:.1f}")
    if rep:
        os.makedirs(rep, exist_ok=True)
        with open(os.path.join(rep, "laneplan_drops.tsv"), "w", encoding="utf8") as f:
            f.write("edges\tname\tcls\tfrom\tto\tsurvey_width_m\tkm\n")
            for eis, p, q, Wm, km in sorted(dropLog, key=lambda r: -r[4]):
                f.write(f"{','.join(map(str, eis))}\t{edges[eis[0]]['name']}\t{edges[eis[0]]['cls']}\t{LC.PROFILES[p][0]}\t{LC.PROFILES[q][0]}\t{Wm:.2f}\t{km:.2f}\n")


if __name__ == "__main__":
    main()

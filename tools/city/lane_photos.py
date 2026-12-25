# THE LANES SEEN IN A PHOTOGRAPH (12-22): reads lane_photos.tsv (the format is written at its top) and gives each edge the
# section the game can lay there. lane_plan.py takes these before the map's tags.
import os
from collections import defaultdict

FULL = 0.6          # a turn lane that runs along this much of a piece is a lane of the whole piece; a shorter one is the junction's own pocket
TW = {2: 0, 3: 1, 4: 2, 5: 3, 6: 4, 7: 20}          # lanes -> two-way profile
OW = {1: 5, 2: 6, 3: 7, 4: 8, 5: 21}                 # lanes -> one-way profile (LANES-9: five lanes, ow5)
COLS = ['edge', 'a', 'b', 's0', 's1', 'nF', 'nB', 'centre', 'pockets', 'bike', 'side', 'cross', 'stop', 'med', 'photo', 'note']


def seen(v):
    v = v.strip(); return v if v and v[-1] not in '~?' else ''


def read_rows(path):
    if not os.path.exists(path): return []
    rows = []
    for ln, l in enumerate(open(path, encoding='utf-8'), 1):
        l = l.rstrip('\r\n')
        if not l or l[0] == '#' or l.startswith('edge\t'): continue
        q = l.split('\t'); q += [''] * (len(COLS) - len(q)); rows.append(dict(zip(COLS, q), line=ln))
    return rows


def pockets(txt, length):
    """-> [(dir, side, lanes, metres, reaches the junction)]"""
    out = []
    for t in txt.split():
        if t[-1] in '~?': continue
        d, _, r = t.partition(':'); m = r.partition(':') if '@' not in r else (r.split('@')[0], '@', r.split('@')[1])
        side, n = m[0][0], int(m[0][1:] or 1); w = m[2]
        if m[1] == '@': a, b = (float(x) for x in w.split('-')); run = b - a
        else: run = length if w in ('*', '') else float(w)
        for d_ in d: out.append((d_, side, n, min(run, length), m[1] != '@'))
    return out


def section(r, e, stats):
    """-> dict(prof, nF, nB, centre (0 none, 1 double yellow, 2 two-way left-turn lane, 3 painted median), tF, tB) or None"""
    try: f, b = int(seen(r['nF'])), int(seen(r['nB']) or 0)
    except ValueError: stats['photo rows with lanes not to be seen'] += 1; return None
    kind = seen(r['centre']).split(':')[0]; ln = e['length']; full = defaultdict(int); left = defaultdict(float); mouth = set()
    for d, side, n, run, jn in pockets(r['pockets'], ln):
        if side == 'L': left[d] += run
        elif run >= FULL * ln: full[d] += n
        if side == 'L' and jn or side == 'R' and jn and run >= FULL * ln: mouth.add((d, side))
    F, B = f + full['F'], b + full['B']; tF = tB = 0
    if e['oneway']:
        nl_ = sum(n for d, side, n, run, jn in pockets(r['pockets'], ln) if d == 'F' and side == 'L' and run >= FULL * ln); F += nl_
        if F > 5 and nl_ > 1: nl_ -= F - 5; F = 5; stats['photo rows: six lanes one way, five drawn (no profile for six)'] += 1
        if F not in OW: stats['photo rows no profile fits'] += 1; return None
        tF = (1 << nl_) - 1 if F > nl_ and ('F', 'L') in mouth else 0
        if F > nl_ + full['F'] and ('F', 'R') in mouth: tF |= sum(1 << (F - 1 - k) for k in range(full['F']))
        return dict(prof=OW[F], nF=F, nB=0, centre=0, tF=tF, tB=0)
    c = 2 if kind == 'twltl' else 3 if kind == 'hatch' else 0
    w_ = seen(r['centre']).partition(':')[2]
    if c == 3 and w_ and float(w_) < 2.2: c = 0                        # a painted median narrower than that is no lane's width: the double yellow
    if kind in ('kerb', 'grass', 'wall'): stats['photo rows with a kerbed median on a road the map does not split'] += 1; return None
    if c == 0 and left['F'] + left['B'] >= FULL * ln:                 # the centre lane is left-turn lanes
        # (never a two-way centre lane out of pockets, not even of one for each direction one after the other: the coordinator, 12-23)
        if left['F'] >= left['B']: F += 1
        else: B += 1
    if c and F != B and F + B + 1 not in TW: F, B = f, b                # (unequal sides beside a centre lane: LinesFor lays any split; only the width must exist)
    n = F + B + (1 if c else 0)
    if n not in TW or F < 1 or B < 1: stats['photo rows no profile fits'] += 1; return None
    if c == 0:
        if F >= 2 and ('F', 'L') in mouth and left['F'] >= FULL * ln: tF |= 1
        if B >= 2 and ('B', 'L') in mouth and left['B'] >= FULL * ln: tB |= 1
        if F >= 2 and ('F', 'R') in mouth: tF |= 1 << (F - 1)
        if B >= 2 and ('B', 'R') in mouth: tB |= 1 << (B - 1)
    return dict(prof=TW[n], nF=F, nB=B, centre=c or 1, tF=tF, tB=tB)


WEAK = defaultdict(list)                                              # edge -> (s0, s1, lanes in all) of rows whose lane count is clear and whose centre line is not: they say only how far a count runs on
PARTS = {}                                                             # (filled by strip_sections, read by openings) edge -> (far end, metres from it where the lanes are complete)


def part_section(i, e, got, today, widths, stats):
    """(LANES-8) The photograph shows more lanes than the map only at one end of a long piece of road (a pocket at the lights, two lanes that
    leave them): the piece takes that count, and its lanes open that far from its other end. How far they run back: as seen; where they run
    out of the photograph, on to where the surveyed pavement is a good metre and a half narrower, at least the common length of a pocket."""
    if e['pname'][:2] not in ('tw', 'ow'): return None                 # (streets; a ramp's or a freeway's lanes are the merge zones')
    ln = e['length']; bF, bB, bn = today(i); found = []
    for end in (0, 1):
        q = sorted(((a if end == 0 else ln - b, b if end == 0 else ln - a, g) for g in got for a, b in [(g[1], g[2])]), key=lambda x: x[0])
        if not q: continue
        # (a lane that turns, on the arriving side, goes on to its junction where the photograph no longer shows the road)
        t0 = (q[0][2][7].get('turnF' if end == 1 else 'turnB') or '').split('|'); arr = len(t0) > 1 and (t0[0] == 'l' or t0[-1] == 'r')
        if q[0][0] > (60.0 if arr else 20.0): continue
        k = 0
        while k + 1 < len(q) and q[k][1] < 15.0 and q[k + 1][0] < 20.0: k += 1            # (the first metres are often the junction's own)
        R = q[k][2]; F, B, c, lane = R[3], R[4], R[5], R[6]; n = F + B + lane
        if n <= bn or c == 4 and not e['oneway'] or F < bF or B < bB: continue
        reach, exact = q[k][1], False
        for x in q[k + 1:]:
            nx = x[2][3] + x[2][4] + x[2][6]
            if x[0] > reach + 2.0:
                # (LANES-9) a stretch between that is not clearly seen (a rail crossing, a tree): on past it where the lanes are as many again
                # (Remount Road e16649 opened its centre lane across the light rail); where they are fewer the lane ends in it
                if x[0] > reach + 40.0: break
                if nx == n: reach = x[1]; continue
                if nx < n: reach = x[0] if x[0] - reach <= 15.0 else 0.5 * (reach + x[0]); exact = True
                break
            if nx == n: reach = x[1]
            else: exact = x[2][3] + x[2][4] + x[2][6] < n; break
        if not exact:
            for a, b, m in sorted(((a, b, m) if end == 0 else (ln - b, ln - a, m) for a, b, m in WEAK.get(i, ()))):
                if reach < a <= reach + 40.0 and m == n: reach = b
            sm = widths(i) if widths else []
            d = sorted((s if end == 0 else ln - s, w) for s, w in sm); ins = sorted(w for s, w in d if q[k][0] <= s <= reach)
            col = 'turnF' if end == 1 else 'turnB'; tq = (R[7].get(col) or '').split('|'); turns = tq[0] == 'l' or tq[-1] == 'r'
            wide = reach
            if ins:
                m = ins[len(ins) // 2]; run = 0
                for s, w in d:
                    if s <= reach: continue
                    if w < m - 1.5:
                        run += 1
                        if run >= 2: break
                    else: run = 0; wide = s
            reach = max(reach, min(wide, 90.0) if turns else wide, 60.0 if turns and not ins else 0.0)
        if ln - reach < 12.0: reach = ln
        found.append((n, end, reach, R))
    if len(found) == 2 and not e['oneway']:
        # a left-turn lane at each end, for each direction one, back to back (Ashley Road e6702): the centre is a painted median between the
        # two pockets, never a two-way lane (centre_pockets draws the pockets)
        (n0, _, r0, A0), (n1, _, r1, A1) = found; F, B = A0[3], A1[4]
        if n0 == n1 == F + B + 1 and n0 in TW and (A0[4], A1[3]) == (B + 1, F + 1) and A0[6] == A1[6] == 0 and min(F, B) >= 1 and (not widths or not widths(i) or sorted(w for _, w in widths(i))[len(widths(i)) // 5] >= 2.9 * n0):
            tB, tF = (A0[7].get('turnB') or '').split('|'), (A1[7].get('turnF') or '').split('|')
            if tB[0] == 'l' and tF[0] == 'l':
                stats['pieces of road with a pocket at each end, back to back'] += 1
                return dict(prof=TW[n0], nF=F, nB=B, centre=3, tF=1 << (F - 1) if F > 1 and tF[-1] == 'r' else 0, tB=1 << (B - 1) if B > 1 and tB[-1] == 'r' else 0, block=None)
    if len(found) == 2 and part_way(i) == 'long':
        found = [max(found, key=lambda x: x[2])]
    if len(found) != 1:
        if found: stats['pieces of road with more lanes at both ends (not used)'] += 1
        return None
    n, end, reach, R = found[0]; F, B, c, lane = R[3], R[4], R[5], R[6]
    def bits(col, k):
        q = (R[7].get(col) or '').split('|'); o = 0
        if len(q) != k or k < 2: return 0
        for j in range(k):
            if q[j] != 'l': break
            o |= 1 << j
        for j in range(k - 1, -1, -1):
            if q[j] != 'r': break
            o |= 1 << j
        return 0 if o == (1 << k) - 1 else o
    tF, tB = bits('turnF', F) if end == 1 else 0, bits('turnB', B) if end == 0 and not e['oneway'] else 0
    if e['oneway']:
        if n not in OW: return None
        s = dict(prof=OW[n], nF=n, nB=0, centre=0, tF=tF, tB=0)
    else:
        if n not in TW or F < 1 or B < 1: return None
        s = dict(prof=TW[n], nF=F, nB=B, centre=c if lane else 1, tF=tF, tB=tB)
    s['block'] = None; PARTS[i] = (1 - end, max(0.0, ln - reach), end); stats['pieces of road with more lanes at one end, as photographed'] += 1
    return s


AUX = {}                                                               # edge -> [(s, lanes a ramp or merge zone adds left, right of a -> b)] as the game draws them today (LP_AUX)


def aux_table(path):
    """(LANES-11) The game draws the lane a ramp brings (a merge zone's auxiliary lane) by itself, beside the road's own lanes: Eastway Drive
    e2306 has three lanes and one of those, four in the photograph; the plan gave it four and one of those. path: the readout
    CityRefSpots.RunLaneRows makes (edge, s, in, minus, plus, auxL, auxR, lines)."""
    AUX.clear()
    if not path or not os.path.exists(path): return
    for l in open(path, encoding='utf-8'):
        q = l.rstrip('\r\n').split('\t')
        if len(q) >= 7 and q[0].isdigit():
            L, R = float(q[5]), float(q[6])
            if L >= 2.5 or R >= 2.5: AUX.setdefault(int(q[0]), []).append((float(q[1]), int(L / 3.66 + 0.36), int(R / 3.66 + 0.36)))


def strip_rows(path, edges, today=None):
    """edge -> its rows of photolanes_xsec.tsv (dicts), the lanes a ramp adds taken off where the photograph counted them with the road's own"""
    if not path or not os.path.exists(path): return {}
    by = defaultdict(list); L = [l.rstrip('\r\n') for l in open(path, encoding='utf-8') if l.strip() and l[0] != '#']; head = L[0].split('\t')
    for l in L[1:]:
        r = dict(zip(head, l.split('\t'))); i = int(r['edge'].lstrip('e'))
        if i in AUX and today and i < len(edges) and r['nF'].isdigit() and r['nB'].isdigit():
            f, k, _ = today(i); at = [x for x in AUX[i] if float(r['s0']) - 6.0 <= x[0] <= float(r['s1']) + 6.0]
            if at:
                at.sort(key=lambda x: x[1] + x[2]); _, al, ar = at[len(at) // 2]
                def cut(col, tcol, own, nl, nr):
                    q = [x for x in (r.get(tcol) or '').split('|') if x]; n = int(r[col])
                    for _ in range(nr):
                        if n > max(1, own): n -= 1; q = q[:-1]
                    for _ in range(nl):
                        if n > max(1, own): n -= 1; q = q[1:]
                    r[col] = str(n); r[tcol] = '|'.join(q) or '-'
                if edges[i]['oneway']: cut('nF', 'turnF', f, al, ar)
                else: cut('nF', 'turnF', f, 0, ar); cut('nB', 'turnB', k, 0, al)
        by[i].append(r)
    return by


def narrow_starts(path, edges, sect, sides=None):
    """(LANES-11) {(edge, end 0 a / 1 b): [(side, lanes, metres)]}: from that end on so many of the lanes the plan gives the road are not
    there yet (they open at that many metres); side 0 left, 1 right of a -> b, 2 the centre lane. Only for the traffic that leaves that end:
    a lane that ends before a junction is another matter. sides(edge, end, metres) -> 0 / 1 / None: which kerb the survey has moving out there."""
    out = {}
    for i, rows in strip_rows(path, edges, TODAY[0] if TODAY else None).items():
        if i not in sect: continue
        s, ln, one = sect[i], edges[i]['length'], edges[i]['oneway']; got = []
        for r in rows:
            c = (r.get('conf') or '').split(',')
            if c[0] == 'seen' and r['nF'].isdigit() and r['nB'].isdigit(): got.append((max(0.0, float(r['s0'])), min(ln, float(r['s1'])), int(r['nF']), int(r['nB']), int(r['centre']) if r['centre'].isdigit() else 1, r))
        if not got: continue
        for end, away in ((0, 1), (0, 0), (1, 1), (1, 0)):
            # away 1: the traffic that leaves that end, its lanes open further on; 0 (LANES-12, 12-23): the traffic that comes to it, a lane of
            # which ends before it (NC Music Factory Boulevard e597: two lanes, one from 135 m before Maxwell Street on)
            if one and (end == 1) == (away == 1): continue
            P, col = (s['nF'], 2) if (end == 0) == (away == 1) else (s['nB'], 3); q = sorted(((g[0] if end == 0 else ln - g[1], g[1] if end == 0 else ln - g[0], g) for g in got), key=lambda x: x[0]); rec = []
            def reach(short):
                # the place up to which the road is that narrow: the best balance of metres that say so against metres that do not
                best, at, bal, far = 7.9, None, 0.0, 0.0
                for a, b_, g in q:
                    if a > far + 60.0 and at is None and not (far == 0.0 and gap_ok): break                # nothing seen from this end on
                    bal += (b_ - a) * (1.0 if short(g) else -1.0); far = b_
                    if short(g) and bal > best: best, at = bal, b_
                if at is None: return None
                nx = [a for a, b_, g in q if a >= at - 0.5 and not short(g)]    # (where the next row has the lane: there it is open)
                return max(at, min(nx)) if nx and min(nx) - at <= 40.0 else at if nx else None
            prev = None
            for n in range(1, P):
                gap_ok = away == 1 and bool(TODAY and TODAY[0]) and TODAY[0](i)[0 if end == 0 else 1] <= P - n      # (LANES-12) not seen there, but the road is that narrow today: a pocket further on does not begin before the photograph
                m = reach(lambda g: g[col] <= P - n)
                if m is None: break
                if prev is not None: m = min(m, prev)
                prev = m
                if m < (15.0 if away else 25.0) or m > ln - 8.0: continue
                if one:
                    fr = next((x[2][5] for x in q if x[1] > m + 1.0 and x[2][2] > P - n), None); t = ((fr or {}).get('turnF') or '').split('|'); k_l = k_r = 0
                    while k_l < len(t) and t[k_l] == 'l': k_l += 1
                    while k_r < len(t) - k_l and t[-1 - k_r] == 'r': k_r += 1
                    sd = None
                    if k_l + k_r > 0 and away: sd = 1 if k_l == 0 else 0 if k_r == 0 else None
                    if sd is None and sides: sd = sides(i, end, m)
                    if sd is None: sd = 1 if k_r > k_l or not away else 0
                else: sd = 1 if col == 2 else 0
                rec.append((sd, n, m))
            # one record a side and step: the count there is of that side's own lanes
            fin = []; cnt = {0: 0, 1: 0}
            for sd, n, m in rec: cnt[sd] += 1; fin.append((sd, cnt[sd], m))
            if s['centre'] in (2, 3) and not one and away:
                gap_ok = False; m = reach(lambda g: g[4] not in (2, 3) and g[2] <= s['nF'] and g[3] <= s['nB'])
                if m is not None and 15.0 <= m <= ln - 8.0: fin.append((2, 1, m))
            if fin: out[i, end] = out.get((i, end), []) + fin
    return out


TODAY = []


def strip_sections(path, edges, stats, same_width=None, today=None, widths=None):
    """photolanes_xsec.tsv (one row a stretch: edge, s0, s1, nF, nB with turn lanes, centre 0-4, turnF, turnB, conf ...) -> edge ->
    section. The game has one line set an edge: the lane count that covers most of the edge, and in it the centre that does."""
    by = strip_rows(path, edges, today); TODAY[:] = [today]; out = {}
    for i, rows in by.items():
        if i >= len(edges): stats['strip rows refused (another map)'] += 1; continue
        if edges[i]['pname'][:2] not in ('tw', 'ow'): stats['strip rows on freeways, expressways and ramps (their lanes are the merge zones; not used)'] += 1; continue
        e = edges[i]; ln = e['length']; tot = defaultdict(float); got = []
        for r in rows:
            c_ = (r.get('conf') or '').replace(',', ' ').replace('|', ' ').split()
            if not c_ or not c_[0].endswith('seen') or len(c_) > 1 and not c_[1].endswith('seen') and not e['oneway']:   # (a one-way road has no centre)
                if c_ and c_[0].endswith('seen') and r['nF'].isdigit() and r['nB'].isdigit(): WEAK[i].append((float(r['s0']), float(r['s1']), int(r['nF']) + int(r['nB']) + (r['centre'] in '23')))
                continue
            try: nF, nB, c = int(r['nF']), int(r['nB']), int(r['centre'])
            except ValueError: continue
            if e['oneway'] and nF == 6:                                   # no road type has six: the second left-turn lane goes, else one through lane
                q = r['turnF'].split('|')
                if len(q) == 6: q.pop(1 if q[1] == 'l' or q[1] == 't' else 2); r = dict(r, turnF='|'.join(q))
                nF = 5; stats['strip rows: six lanes one way, five drawn (no profile for six)'] += 1
            a, b = max(0.0, float(r['s0'])), min(ln, float(r['s1']))
            if b <= a: continue
            if c == 3 and 0.0 < float(r.get('centre_m') or 0) < 2.0: c = 1     # a painted median narrower than that is no lane's width: the double yellow
            if c == 0: c = 1
            lane = 1 if c in (2, 3) and not e['oneway'] else 0
            got.append((b - a, a, b, nF, nB, c, lane, r)); tot[nF + nB + lane] += b - a
        if not tot: stats['strip edges with nothing seen (not used)'] += 1; continue
        if sum(tot.values()) < 0.5 * ln:                                  # the rest of the edge counts as seen only on the same pavement
            if not (same_width and sum(tot.values()) >= 25.0 and same_width(i, min(g[1] for g in got), max(g[2] for g in got))):
                p = part_section(i, e, got, today, widths, stats) if today else None
                if p: out[i] = p; continue
                stats['strip edges seen on less than half their length, the rest wider or narrower (not used)'] += 1; continue
            stats['strip edges seen on less than half their length, the rest the same pavement'] += 1
        if part_way(i) == 'both' and not e['oneway']:
            p = both_section(i, e, got, stats)
            if p: out[i] = p; continue
        n = max(tot, key=lambda k: tot[k])
        if tot[n] < 0.5 * sum(tot.values()):
            # (LANES-9) a one-way road that gains one turn lane and then a second (University City Boulevard e13975: 2, 3 for 70 m, 4 at the
            # lights): of the counts above today's the one that is there longest, the further lane counts as not drawn
            p = None
            if today and e['oneway']:
                over = {k: v for k, v in tot.items() if k > today(i)[0] and k in OW}
                if over:
                    m_ = max(over, key=lambda k: over[k]); cut = []
                    for g in got:
                        q = (g[7].get('turnF') or '').split('|')
                        if g[3] > m_:
                            while len(q) > m_: q.pop(0 if q[0] == 'l' and q[1] == 'l' else len(q) - 1 if q[-1] == 'r' and q[-2] == 'r' else q.index('t') if 't' in q else 0)
                            g = g[:3] + (m_,) + g[4:7] + (dict(g[7], turnF='|'.join(q)),)
                        cut.append(g)
                    p = part_section(i, e, cut, today, widths, stats)
            if p is None and THRU and not e['oneway']: p = through_section(got, stats)
            if p: out[i] = p; continue
            stats['strip edges with no lane count on half of them (not used)'] += 1; continue
        same = [g for g in got if g[3] + g[4] + g[6] == n]
        if today and part_way(i) != 'most' and any(g[3] + g[4] + g[6] > n and g[0] >= 10.0 for g in got):
            # (LANES-8) more lanes at one end than on most of the edge: a pocket, the piece takes its count and opens there
            g_ = max(same, key=lambda g: g[0]); p = part_section(i, e, got, lambda j: (g_[3], g_[4], n), widths, stats)
            if p: out[i] = p; continue
        if e['oneway']:
            if n not in OW: stats['strip edges no profile fits'] += 1; continue
            tF = 0
            for g in sorted(same, key=lambda g: g[1]):
                q = (g[7].get('turnF') or '').split('|')
                if len(q) == n and n >= 2 and not any(h[1] >= g[2] and h[3] != n for h in got): tF = sum(1 << k for k, x in enumerate(q) if x in ('l', 'r', 'lr'))
            if tF == (1 << n) - 1: tF = 0
            out[i] = dict(prof=OW[n], nF=n, nB=0, centre=0, tF=tF, tB=0); out[i]['block'] = out[i] if not tF else None; stats['strip edges used'] += 1; continue
        k4 = sum(g[0] for g in same if g[5] == 4)
        if k4 > 0.5 * sum(g[0] for g in same): stats['strip edges with a kerbed median on a road the map does not split'] += 1; continue
        if k4: stats['strip edges: kerbed median on a part, drawn as the double yellow'] += 1; same = [g if g[5] != 4 else g[:5] + (1,) + g[6:] for g in same]   # (LANES-12: NC Music Factory Boulevard e595: 15 m of 178)
        kind = defaultdict(float)
        for g in same: kind[(g[3], g[4], g[5] if g[6] else 1)] += g[0]
        (F, B, c), m = max(kind.items(), key=lambda q: q[1])
        if c == 1:
            # (LANES-8) the same width with a centre lane or painted median further back: this is its pocket (Statesville Avenue e9535; centre_pockets)
            alt = [(m2, k2) for k2, m2 in kind.items() if k2[2] in (2, 3) and m2 >= 0.25 * sum(kind.values()) and (F, B) in ((k2[0] + 1, k2[1]), (k2[0], k2[1] + 1))]
            if alt: m, (F, B, c) = max(alt)
        if n not in TW or F < 1 or B < 1: stats['strip edges no profile fits'] += 1; continue
        tF = tB = 0
        if c in (1, 3):
            # a turn lane counts where the last thing seen on the way to the junction still has it (a pocket more may open beside it)
            def bits(n_, col, cnt, rows):
                last = rows[-1]; lq = (last[7].get(col) or '').split('|'); out_ = 0
                for g in rows:
                    q = (g[7].get(col) or '').split('|')
                    if (g[3], g[4], g[5] if g[6] else 1) != (F, B, c) or len(q) != n_ or n_ < 2: continue
                    out_ = 0; l_ = r_ = 0
                    while l_ < n_ and q[l_] == 'l': l_ += 1
                    while r_ < n_ and q[n_ - 1 - r_] == 'r': r_ += 1
                    if l_ and lq[0] == 'l': out_ |= (1 << l_) - 1
                    if r_ and lq[-1] == 'r': out_ |= sum(1 << (n_ - 1 - k) for k in range(r_))
                return out_
            tF = bits(F, 'turnF', 3, sorted(got, key=lambda g: g[1])); tB = bits(B, 'turnB', 4, sorted(got, key=lambda g: -g[1]))
            if tF == (1 << F) - 1: tF = 0
            if tB == (1 << B) - 1: tB = 0
        s = dict(prof=TW[n], nF=F, nB=B, centre=c, tF=tF, tB=tB, painted=sum(g[0] for g in got if g[7]['centre'] != '0') > 0.5 * sum(g[0] for g in got)); s['block'] = s if c in (2, 3) or not (tF or tB) else None
        out[i] = s; stats['strip edges used'] += 1
    return out


THRU = os.environ.get('LP_THRU') == '1'
# (LANES 144) which of the three ways a piece with more lanes at an end is drawn, chosen piece by piece from the lanes really drawn (LP_WAYS: a file "edge way"):
# 'end' the piece takes the count of its end and opens there (part_section); 'long' the same where both ends have more, the longer end counts; 'most' the count
# that covers most of it, the pockets by their own table; 'both' the fullest count of each direction, left out where it is not there. LP_PART: the way for all that are not in the file.
PART = os.environ.get('LP_PART') or 'end'
PARTWAY = {int(q[0]): q[1] for q in (l.split() for l in open(os.environ['LP_WAYS'], encoding='utf-8')) if len(q) > 1} if os.environ.get('LP_WAYS') else {}


def part_way(i):
    return PARTWAY.get(i, PART)


def through_section(got, stats):
    """(LANES 144) A two-way road whose turn pockets come and go, so that no lane count covers half of it (Billingsley Road e18214: a left pocket, a painted
    median and a pocket again, one lane each way all along). The lanes that go straight on, where they are the same on most of it; and the strip in the
    middle as a center lane, where pockets, painted median and two-way lane together cover half of it (centre_pockets draws the pockets in it)."""
    way, mid, two, all_ = defaultdict(float), 0.0, 0.0, 0.0
    for g in got:
        q = []
        for col, n in (('turnF', g[3]), ('turnB', g[4])):
            t = [x for x in (g[7].get(col) or '').split('|') if x not in ('', '-')]
            l = 0
            while l < len(t) and t[l] == 'l': l += 1
            r = 0
            while r < len(t) - l and t[-1 - r] == 'r': r += 1
            q.append((n if len(t) != n else max(1, n - l - r), l > 0 and n > 1))
        way[q[0][0], q[1][0]] += g[0]; all_ += g[0]
        if g[5] in (2, 3) or q[0][1] or q[1][1]: mid += g[0]
        if g[5] == 2: two += g[0]
        if g[5] == 4: return None
    (F, B), m = max(way.items(), key=lambda x: x[1]); c = 1 if mid < 0.5 * all_ else 2 if two >= 0.5 * mid else 3; n = F + B + (c > 1)
    if m < 0.5 * all_ or F < 1 or B < 1 or n not in TW: return None
    stats['strip edges by their straight-on lanes, the pockets come and go'] += 1
    return dict(prof=TW[n], nF=F, nB=B, centre=c, tF=0, tB=0, block=None, painted=True)


BOTH = set()


def both_section(i, e, got, stats):
    """(LANES 144) A two-way piece of road with its turn lanes at BOTH ends, or lanes that leave one end and a pocket at the other: it takes the lanes each
    direction has at its fullest, and narrow_starts leaves out at each end the lanes that are not there (yet). A center lane or a painted median between two
    left pockets stays the center lane; the pockets are drawn in it (centre_pockets)."""
    q = sorted(got, key=lambda g: g[1]); ln = e['length']; all_ = sum(g[0] for g in q)
    def at(end):
        r = q if end == 0 else q[::-1]; k = 0
        while k + 1 < len(r) and (r[k][2] if end == 0 else ln - r[k][1]) < 15.0 and (r[k + 1][1] if end == 0 else ln - r[k + 1][2]) < 20.0: k += 1    # (the first metres are often the junction's own)
        return r[k]
    A, Z = at(0), at(1)
    if any(g[5] == 4 for g in q) or (A[1] > 60.0 and ln - Z[2] > 60.0): return None
    two = sum(g[0] for g in q if g[6]); c = 1
    if two >= 0.25 * all_: c = 2 if sum(g[0] for g in q if g[5] == 2) >= 0.5 * two else 3
    def turns(g, col, n):
        t = (g[7].get(col) or '').split('|')
        if len(t) != n: return 0, 0
        l = r = 0
        while l < n and t[l] == 'l': l += 1
        while r < n - l and t[n - 1 - r] == 'r': r += 1
        return l, r
    def own(g, col, n):                                                # the lanes of a direction, its left pocket taken for the center lane's place
        l, _ = turns(g, col, n); return n - 1 if c > 1 and not g[6] and l and n > 1 else n
    use = [g for g in q if g[0] >= 10.0 or g is A or g is Z]
    F, B = max(own(g, 'turnF', g[3]) for g in use), max(own(g, 'turnB', g[4]) for g in use); n = F + B + (c > 1)
    if F < 1 or B < 1 or n not in TW: return None
    def bits(g, col, k, n_):
        l, r = turns(g, col, n_); l -= 1 if c > 1 and not g[6] and l and n_ > 1 else 0; o = ((1 << l) - 1) | sum(1 << (k - 1 - j) for j in range(r))
        return 0 if k < 2 or o == (1 << k) - 1 else o
    BOTH.add(i); stats['pieces of road with the lanes of both ends, each left out where it is not there'] += 1
    return dict(prof=TW[n], nF=F, nB=B, centre=c, tF=bits(Z, 'turnF', F, Z[3]), tB=bits(A, 'turnB', B, A[4]), block=None, painted=True)


def openings(path, edges, sect):
    """{(edge, end 0 a / 1 b): metres from that end where the road first has all the lanes the plan gives it}, where the photographs show
    the road from near its end on (the first 20 m are often the junction's own). Negative (LANES-8): the photograph begins there with every
    lane open, so they open in that length at most."""
    by = defaultdict(list)
    for i, r in ((i, r) for i, rs in strip_rows(path, edges, TODAY[0] if TODAY else None).items() for r in rs):
        c = (r.get('conf') or '').split(',')
        if i in sect and c[0] == 'seen' and r['nF'].isdigit() and r['nB'].isdigit(): by[i].append((float(r['s0']), float(r['s1']), int(r['nF']), int(r['nB']), int(r['centre']) in (2, 3)))
    out = {}
    for i, (far, m, near) in PARTS.items():
        if i in sect: out[i, far] = m; out[i, near] = 0.0
    for i, rows in by.items():
        if i in PARTS: continue
        s, ln = sect[i], edges[i]['length']; need = s['nF'] + s['nB'] + (1 if s['centre'] in (2, 3) else 0)
        for end in (0, 1):
            if i in BOTH:                                              # (the lanes that leave this end: the other direction's stand from here on)
                w_ = s['nF'] if end == 0 else s['nB']; q = sorted((a if end == 0 else ln - b, b if end == 0 else ln - a, f if end == 0 else k) for a, b, f, k, c in rows)
                full = next((x for x in q if x[2] >= w_), None)
                if full is not None and q[0][0] <= 20.0: out[i, end] = min(max(full[0], 0.0), ln - 4.0)
                continue
            q = sorted((a if end == 0 else ln - b, b if end == 0 else ln - a, (f + k + (1 if c else 0)) if f >= s['nF'] and k >= s['nB'] else 0) for a, b, f, k, c in rows)   # (LANES-9: each way its own)
            full = next((x for x in q if x[2] >= need), None)
            if full is None: continue
            if q[0][0] > 20.0 and full is q[0]:
                if full[0] < 0.75 * ln: out[i, end] = -full[0]
                continue
            if max(full[0], 0.0) < 0.75 * ln: out[i, end] = max(full[0], 0.0)
    return out


def centre_pockets(path, edges, now):
    """(LANES-8) {(edge, end 0 a / 1 b): metres before that end where a two-way centre lane is the arriving traffic's own turn lane}, as
    photographed: a row at the end with the road's own lanes and one more, on the arriving side, in the centre lane's place.
    now(i) -> (nF, nB, centre) of the road as the plan leaves it."""
    by = defaultdict(list); out = {}
    for i, r in ((i, r) for i, rs in strip_rows(path, edges, TODAY[0] if TODAY else None).items() for r in rs):
        c = (r.get('conf') or '').split(',')
        if i < len(edges) and c[0] == 'seen' and r['nF'].isdigit() and r['nB'].isdigit(): by[i].append((float(r['s0']), float(r['s1']), int(r['nF']), int(r['nB']), int(r['centre']), r))
    for i, rows in by.items():
        F, B, c = now(i); ln = edges[i]['length']
        if edges[i]['oneway'] or c not in (2, 3): continue             # (3: a painted median, whose last stretch is a pocket)
        for end in (0, 1):
            q = sorted((a if end == 0 else ln - b, b if end == 0 else ln - a, f == F + (end == 1) and k == B + (end == 0) and m not in (2, 3), (r.get('turnF' if end == 1 else 'turnB') or '')[:1] == 'l') for a, b, f, k, m, r in rows)
            if not q or q[0][0] > (60.0 if q[0][3] else 20.0): continue           # (a left-turn lane goes on to its junction past the photograph's edge)
            k = 0
            while k + 1 < len(q) and not q[k][2] and q[k][1] < 15.0: k += 1       # (the first metres are often the junction's own)
            if not q[k][2]: continue
            reach, over = q[k][1], False
            for x in q[k + 1:]:
                if x[0] > reach + (2.0 if x[2] else 12.0): break        # (LANES-12: a gap of a few metres before the stretch without the pocket still ends it)
                if x[2]: reach = x[1]
                else: over = True; break
            if not over: reach = max(reach, 45.0)                      # (it runs out of the photograph: at least the common length)
            out[i, end] = ln if ln - reach < 12.0 else reach
    return out


def edge_lines(edges, path=None):
    """What the photographs say of the white line beside the kerb: {edges with one}, {(edge, 0 left / 1 right of a -> b) without},
    {(edge, side) with}, and the width beside the lanes where it was measured (a hatched shoulder): {(edge, side): metres}.
    A bike lane has a line. A row for a part of an edge speaks for the whole: a street's kerb side is painted one way."""
    yes, no, on, wide = set(), set(), set(), {}
    for r in read_rows(path or os.path.join(os.path.dirname(os.path.abspath(__file__)), 'lane_photos.tsv')):
        i = int(r['edge'].lstrip('e'))
        if i >= len(edges) or r['a'] and int(r['a']) != edges[i]['a']: continue
        if seen(r['bike']) not in ('', 'none'):
            yes.add(i)
            for d_ in seen(r['bike']):
                if d_ in 'FB': on.add((i, 1 if d_ == 'F' else 0))
        for t in r['side'].split():
            d, _, w = t.partition(':')
            if not seen(w): continue
            for d_ in d:
                if w == 'none': no.add((i, 1 if d_ == 'F' else 0))
                elif w.partition(':')[0] in ('edge', 'hatch', 'park'):
                    yes.add(i); on.add((i, 1 if d_ == 'F' else 0))
                    try: wide[i, 1 if d_ == 'F' else 0] = float(w.partition(':')[2])
                    except ValueError: pass
    strips = os.environ.get('LP_STRIPS', '')                            # (the strips read road by road: bike lanes, edge strips, hatched shoulders)
    if strips and os.path.exists(strips):
        L = [l.rstrip('\r\n') for l in open(strips, encoding='utf-8') if l.strip() and l[0] != '#']; h = L[0].split('\t'); run = defaultdict(float); lay = defaultdict(list)
        for l in L[1:]:
            r = dict(zip(h, l.split('\t'))); i = int(r['edge'].lstrip('e')); c = (r.get('conf') or '').split(',')
            if i >= len(edges) or len(c) < 4 or c[3] != 'seen': continue
            m = max(0.0, float(r['s1']) - float(r['s0']))
            for k, bk, pk, sh in ((0, 'bikeL', 'parkL', 'shL'), (1, 'bikeR', 'parkR', 'shR')):
                has = r[bk] == '1' or r[pk] == '1' or r[sh] == 'e' or r[sh][:1] == 'h'
                run[i, k, has] += m
                if r[sh][:1] == 'h' and r[sh][1:].replace('.', '').isdigit(): lay[i, k].append((m, float(r[sh][1:])))
        for i, k in {q[:2] for q in run}:
            a, b = run[i, k, True], run[i, k, False]
            if a + b < 0.4 * edges[i]['length']: continue
            if a > b: yes.add(i); on.add((i, k)); no.discard((i, k))
            elif a == 0.0: no.add((i, k)); on.discard((i, k))
            q = lay.get((i, k))
            if q and sum(m for m, _ in q) > 0.5 * (a + b): wide[i, k] = sum(m * w for m, w in q) / sum(m for m, _ in q)
    return yes, no, on, wide


def sections(edges, stats, path=None, same_width=None, today=None, widths=None):
    """edge -> section, for every row whose nodes are the map's"""
    out = {}
    for r in read_rows(path or os.path.join(os.path.dirname(os.path.abspath(__file__)), 'lane_photos.tsv')):
        i = int(r['edge'].lstrip('e'))
        if i >= len(edges) or r['a'] and int(r['a']) != edges[i]['a'] or r['b'] and int(r['b']) != edges[i]['b']:
            stats['photo rows refused (another map)'] += 1; continue
        if r['s0'].strip() or r['s1'].strip():                         # a part of an edge: the row that speaks for most of it
            a, b = float(r['s0'] or 0), float(r['s1'] or edges[i]['length'])
            if b - a < 0.5 * edges[i]['length']: stats['photo rows for a short part of an edge (read, not used)'] += 1; continue
        s = section(r, edges[i], stats)
        if not s: continue
        # what the rest of the block has: the same without the bays, unless the centre lane is made of them
        s['block'] = s if s['centre'] in (2, 3) or not r['pockets'].strip() else section(dict(r, pockets=''), edges[i], defaultdict(int))
        out[i] = s; stats['photo rows used'] += 1
    aux_table(os.environ.get('LP_AUX', ''))
    strips = strip_sections(os.environ.get('LP_STRIPS', ''), edges, stats, same_width, today, widths)     # the strips read road by road speak for more of an edge
    for i, s in strips.items():
        if i in out and (out[i]['prof'], out[i]['nF'], out[i]['nB'], out[i]['centre']) != (s['prof'], s['nF'], s['nB'], s['centre']): stats['edges the two readings differ on (the strip is taken)'] += 1
    out.update(strips)
    return out


if __name__ == '__main__':
    import sys
    import lanes_census as LC
    st = defaultdict(int); nodes, edges, _, _ = LC.read_city(sys.argv[1])
    for i, s in sections(edges, st).items():
        e = edges[i]; print('e%d %s: %s -> %s %d+%d %s%s%s' % (i, e['name'], e['pname'], LC.PROFILES[s['prof']][0], s['nF'], s['nB'], ['none', 'double yellow', 'two-way left-turn lane', 'painted median'][s['centre']],
              ' turn-only F %d' % s['tF'] if s['tF'] else '', ' turn-only B %d' % s['tB'] if s['tB'] else ''))
    for k, v in st.items(): print(' ', k, v)

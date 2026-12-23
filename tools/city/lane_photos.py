# THE LANES SEEN IN A PHOTOGRAPH (12-22): reads lane_photos.tsv (the format is written at its top) and gives each edge the
# section the game can lay there. lane_plan.py takes these before the map's tags.
import os
from collections import defaultdict

FULL = 0.6          # a turn lane that runs along this much of a piece is a lane of the whole piece; a shorter one is the junction's own pocket
TW = {2: 0, 3: 1, 4: 2, 5: 3, 6: 4, 7: 20}          # lanes -> two-way profile
OW = {1: 5, 2: 6, 3: 7, 4: 8}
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
        F += 1 if left['F'] >= FULL * ln else 0
        if F not in OW: stats['photo rows no profile fits'] += 1; return None
        return dict(prof=OW[F], nF=F, nB=0, centre=0, tF=0, tB=0)
    c = 2 if kind == 'twltl' else 3 if kind == 'hatch' else 0
    w_ = seen(r['centre']).partition(':')[2]
    if c == 3 and w_ and float(w_) < 2.2: c = 0                        # a painted median narrower than that is no lane's width: the double yellow
    if kind in ('kerb', 'grass', 'wall'): stats['photo rows with a kerbed median on a road the map does not split'] += 1; return None
    if c == 0 and left['F'] + left['B'] >= FULL * ln:                 # the centre lane is left-turn lanes
        if min(left['F'], left['B']) > 0.25 * ln: c = 2                # one after the other, both ways: the lane that serves both
        elif left['F'] >= left['B']: F += 1
        else: B += 1
    if c and F != B:                                                   # no profile holds a centre lane beside unequal sides: the turn lane at the kerb goes first
        if f == b: F, B = f, b
        else:
            stats['photo rows: the centre lane given to the direction with fewer lanes'] += 1
            if F < B: F += 1
            else: B += 1
            c = 0
    n = F + B + (1 if c else 0)
    if n not in TW or F < 1 or B < 1: stats['photo rows no profile fits'] += 1; return None
    if c == 0:
        if F >= 2 and ('F', 'L') in mouth and left['F'] >= FULL * ln: tF |= 1
        if B >= 2 and ('B', 'L') in mouth and left['B'] >= FULL * ln: tB |= 1
        if F >= 2 and ('F', 'R') in mouth: tF |= 1 << (F - 1)
        if B >= 2 and ('B', 'R') in mouth: tB |= 1 << (B - 1)
    return dict(prof=TW[n], nF=F, nB=B, centre=c or 1, tF=tF, tB=tB)


def sections(edges, stats, path=None):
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
        if s: out[i] = s; stats['photo rows used'] += 1
    return out


if __name__ == '__main__':
    import sys
    import lanes_census as LC
    st = defaultdict(int); nodes, edges, _, _ = LC.read_city(sys.argv[1])
    for i, s in sections(edges, st).items():
        e = edges[i]; print('e%d %s: %s -> %s %d+%d %s%s%s' % (i, e['name'], e['pname'], LC.PROFILES[s['prof']][0], s['nF'], s['nB'], ['none', 'double yellow', 'two-way left-turn lane', 'painted median'][s['centre']],
              ' turn-only F %d' % s['tF'] if s['tF'] else '', ' turn-only B %d' % s['tB'] if s['tB'] else ''))
    for k, v in st.items(): print(' ', k, v)

#!/usr/bin/env python3
"""Two outputs of Editor/DeckSame.cs: is every drivable deck's lap the same, and what lies in one state's tile alone (by corners, millimetres)?
    py tools/deck_same.py <same_base.txt> <same_new.txt>
Triangles that are in one state only are listed by mesh with their widest side and how thick they stand: stall paint is a flat strip."""
import sys
from collections import Counter

def read(p):
    decks = {}; d = None
    for l in open(p):
        t = l.split()
        if t[0] == "DECK": d = decks[t[1]] = {"head": l.strip(), "lap": [], "tri": Counter()}
        elif t[0] == "L": d["lap"].append(l.strip())
        else: d["tri"][(t[1], t[2], t[3], t[4])] += 1
    return decks

def kinds(c):
    r = {}
    for (m, *p), n in c.items():
        q = [tuple(int(x) for x in s.split(",")) for s in p]; h = max(x[1] for x in q) - min(x[1] for x in q)
        e = sorted(((q[i][0]-q[j][0])**2 + (q[i][2]-q[j][2])**2) ** .5 for i, j in ((0, 1), (1, 2), (0, 2)))
        a = r.setdefault(m, [0, 0.0, 1e9, 0.0, 0]); a[0] += n; a[1] = max(a[1], e[2]); a[2] = min(a[2], e[0]); a[3] = max(a[3], e[0]); a[4] = max(a[4], h)
    return "; ".join(f"{m} {v[0]} (shortest side {v[2]/1000:.2f} to {v[3]/1000:.2f} m, longest {v[1]/1000:.2f} m, up to {v[4]/1000:.2f} m high)" for m, v in sorted(r.items())) or "none"

if __name__ == "__main__":
    A, B = read(sys.argv[1]), read(sys.argv[2])
    for w in sorted(set(A) | set(B)):
        if w not in A or w not in B: print(f"{w}: only in the {'new' if w in B else 'old'} state"); continue
        a, b = A[w], B[w]
        print(f"{w}: lap {len(b['lap'])} points {'THE SAME' if a['lap'] == b['lap'] else 'DIFFERENT'}; drawn {a['head'].split()[4]} / {b['head'].split()[4]}; triangles in common {sum((a['tri'] & b['tri']).values())}; old only: {kinds(a['tri'] - b['tri'])}; new only: {kinds(b['tri'] - a['tri'])}")

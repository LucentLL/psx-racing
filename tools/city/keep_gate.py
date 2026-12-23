# ROADSALL-17: THE GATE FOR WHAT IS GONE. The fault census and the line gate read what is drawn; neither sees an arrow, a
# median or a corner island that is no longer there. This compares two fault-census folders (CityRefSpots.RunFaultCensus),
# today's city and the new one, and fails when the new one has lost any of them.
#
#   py -3 tools\city\keep_gate.py <today's folder> <the new folder> [--list n] [--allow <file of ids>]
#
# Read: fc_arrows*.tsv or arrows.tsv (the whole city: painted symbol groups - arrows, ONLY, the few others - by road end) and fc*.tsv (the places of the census:
# isl_n, isl_m2, med_m2, arrows). A loss is
#   * a road end with fewer arrow groups than today (gains elsewhere do not pay for it);
#   * a place with fewer islands, or with 25 % and 3 m2 less island, or with 15 % and 3 m2 less median, or fewer arrows.
# --allow: road ends (e123a / e123b) and places (n123) somebody has looked at and accepted, one a line; they are printed.
# Exit 0 nothing lost, 1 something lost, 2 the two folders do not hold the same places or have no arrow list (NOT a pass).
import glob, os, sys

LOSS = [("isl_n", 0, 0.0, "corner / median islands"), ("isl_m2", 3.0, 0.25, "island area m2"), ("med_m2", 3.0, 0.15, "median area m2"), ("arrows", 0, 0.0, "arrow groups at the place")]


def rows(p):
    L = [l.rstrip("\r\n").split("\t") for l in open(p, encoding="utf-8-sig")]
    return L[0], [c for c in L[1:] if len(c) > 1]


def places(d):
    f = os.path.join(d, "fc.tsv"); fs = [f] if os.path.exists(f) else sorted(glob.glob(os.path.join(d, "fc_w*.tsv")))
    out = {}
    for p in fs:
        h, R = rows(p)
        if h[0] == "id" and "isl_n" in h:
            for c in R: out[c[0]] = dict(zip(h, c))
    return out


def arrows(d):
    f = os.path.join(d, "arrows.tsv"); fs = [f] if os.path.exists(f) else sorted(q for q in glob.glob(os.path.join(d, "fc_arrows*.tsv")) if not q.endswith(".why.tsv"))
    if not fs: return None
    h, R = rows(fs[0])   # every worker writes the whole city
    return {"e%s%s" % (c[0], c[1]): (int(c[3]), c[5] if len(c) > 5 else "") for c in R}


def num(r, k):
    try: return float(r.get(k) or 0)
    except ValueError: return 0.0


def main():
    a = sys.argv[1:]; n = 12; ok = set()
    if "--list" in a: i = a.index("--list"); n = int(a[i + 1]); del a[i:i + 2]
    if "--allow" in a: i = a.index("--allow"); ok = {l.split()[0] for l in open(a[i + 1]) if l.strip()}; del a[i:i + 2]
    old, new = a; x, y = arrows(old), arrows(new); p, q = places(old), places(new); both = [i for i in p if i in q]; bad = 0; seen = set()
    if not x or not y or not both or len(both) != len(p) or len(p) != len(q):
        print("NOT JUDGED: arrow lists %s / %s, places %d / %d, in both %d" % ("yes" if x else "no", "yes" if y else "no", len(p), len(q), len(both))); sys.exit(2)
    gone = sorted(((c - y.get(k, (0, ""))[0], k, nm) for k, (c, nm) in x.items() if y.get(k, (0, ""))[0] < c), reverse=True)
    print("painted symbol groups in the city (arrows, ONLY and the few others): today %d, new %d | road ends that lost some %d (%d groups), that gained some %d" % (
        sum(c for c, _ in x.values()), sum(c for c, _ in y.values()), len(gone), sum(g[0] for g in gone), sum(1 for k, (c, _) in y.items() if c > x.get(k, (0, ""))[0])))
    for g, k, nm in gone[:n]: print("   %-9s -%d  %s%s" % (k, g, nm, "  (accepted)" if k in ok else ""))
    seen |= {k for _, k, _ in gone} & ok; bad += sum(1 for _, k, _ in gone if k not in ok)
    for k, ab, sh, nm in LOSS:
        L = sorted(((num(p[i], k) - num(q[i], k), i) for i in both if num(p[i], k) - num(q[i], k) > max(ab, sh * num(p[i], k)) + 1e-6), reverse=True)
        print("%-28s today %.0f, new %.0f | places that lost %d" % (nm, sum(num(p[i], k) for i in both), sum(num(q[i], k) for i in both), len(L)))
        for d, i in L[:n]: print("   %-9s %.1f -> %.1f%s" % (i, num(p[i], k), num(q[i], k), "  (accepted)" if i in ok else ""))
        seen |= {i for _, i in L} & ok; bad += sum(1 for _, i in L if i not in ok)
    if ok - seen: print("accepted but not lost any more:", " ".join(sorted(ok - seen)))
    print("KEEP GATE: %s (%d places in both tables)" % ("FAIL, %d losses" % bad if bad else "PASS", len(both))); sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()

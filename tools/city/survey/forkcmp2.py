"""ROADS 11-30: the corrected fork check old | new (CityForkCheck outputs), places deduplicated across overlapping
spots, each class split by WHO (the road tap's two owners).

  py -I tools/city/survey/forkcmp2.py OLD.txt OLD.tsv NEW.txt NEW.tsv SPOTS.csv GRAPH.json OUT.txt
GRAPH.json: tools/city/survey/graph_dump.mjs's dump of the shipped graph (edge classes for the kinds).
"""
import sys, re, csv, json, collections

FAULT = ["FOREIGN", "COPLANAR", "LAYERED", "MATERIAL", "ACROSS"]
APART = ["hidden", "underlay", "ownpaint", "cutlane", "overpass"]
GORE, FAN = 1000000, 2000000

def spots(txt):
    o = {}
    for l in open(txt, encoding="utf-8", errors="replace"):
        m = re.match(r"SPOT (\S+) \[.*?\]: FOREIGN (\d+) .*?COPLANAR (\d+) LAYERED (\d+) MATERIAL (\d+) .*?DECKEND (\d+)(?: ACROSS (\d+))?", l)
        if m: o[m.group(1)] = [int(m.group(i) or 0) for i in range(2, 8)]
    return o

def places(tsv, keep=None):
    d = {}
    for r in csv.DictReader(open(tsv, encoding="utf-8"), delimiter="\t"):
        if keep is None or r["spot"] in keep: d[(r["class"], r["x"], r["z"])] = (int(r.get("a", -1) or -1), int(r.get("b", -1) or -1))
    return d

def decks(txt):
    return [l.strip() for l in open(txt, encoding="utf-8", errors="replace") if l.startswith("  deck ")]

def rel(E, ne, a, b):
    if a < 0 or b < 0:
        o = b if a < 0 else a
        return "an untapped piece x " + ("another" if o < 0 else "a fan" if o >= FAN else "a gore" if o >= GORE else "a ribbon")
    if a >= FAN or b >= FAN:
        o = b if a >= FAN else a
        return "a junction fan x " + ("a gore" if GORE <= o < FAN else "a fan" if o >= FAN else "a ribbon")
    if a >= GORE or b >= GORE:
        if a >= GORE and b >= GORE: return "two gores"
        g, r = (a, b) if a >= GORE else (b, a)
        return "a gore x its host's ribbon" if g - GORE == r else "a gore x another ribbon"
    if a == b: return "one ribbon on itself"
    ea, eb = E[a], E[b]
    share = {ea["a"], ea["b"]} & {eb["a"], eb["b"]}
    t = "two links" if ea["link"] and eb["link"] else "a road and a link" if ea["link"] or eb["link"] else "two roads"
    br = " (a deck)" if ea["br"] or eb["br"] else ""
    if share: return "%s at one node of %d arms%s" % (t, len(ne[next(iter(share))]), br)
    return "%s with no common node%s" % (t, br)

def main(ot, otsv, nt, ntsv, sp, graph, out):
    g = json.load(open(graph)); E = g["edges"]
    ne = collections.defaultdict(list)
    for e in E: ne[e["a"]].append(e["i"]); ne[e["b"]].append(e["i"])
    O, N = spots(ot), spots(nt)
    pairs = {k for k in O if k.startswith("p")}
    others = {k for k in O if not k.startswith("p") and k != "w3583"}
    T = ["FORK CHECK OLD | NEW, CORRECTED (EDITOR: CityForkCheck.Run, tiles built live, StandaloneWindows64, PSX_PROFILE=PC;",
         "OLD = PSX_CITY_SHALLOWFORK unset, NEW = 1). A place = a 4 m cell, counted once however many spots cover it.", ""]
    groups = [("the 649 shallow pairs", pairs), ("the other spots (stage 4's 17 nodes)", others), ("Wendover (w3583)", {"w3583"})]
    T.append("%-40s " % "FAULTS" + " ".join("%-15s" % c for c in FAULT))
    P = {}
    for gname, keep in groups:
        po, pn = places(otsv, keep), places(ntsv, keep); P[gname] = (po, pn)
        T.append("%-40s " % gname + " ".join("%-15s" % ("%d | %d" % (sum(1 for p in po if p[0] == c), sum(1 for p in pn if p[0] == c))) for c in FAULT))
    T.append("")
    T.append("%-40s " % "NOT FAULTS (reported apart)" + " ".join("%-15s" % c for c in APART))
    for gname, keep in groups:
        po, pn = P[gname]
        T.append("%-40s " % gname + " ".join("%-15s" % ("%d | %d" % (sum(1 for p in po if p[0] == c), sum(1 for p in pn if p[0] == c))) for c in APART))
    po, pn = P["the 649 shallow pairs"]
    def n(d, *cs): return sum(1 for p in d if p[0] in cs)
    T.append("")
    T.append("STAGE 4'S DEFINITIONS on the same runs (the 649 pairs): FOREIGN (= FOREIGN + ownpaint + cutlane + overpass) %d | %d;"
             % (n(po, "FOREIGN", "ownpaint", "cutlane", "overpass"), n(pn, "FOREIGN", "ownpaint", "cutlane", "overpass")))
    T.append("  LAYERED (= LAYERED + underlay) %d | %d; COPLANAR %d | %d; MATERIAL %d | %d" % (n(po, "LAYERED", "underlay"), n(pn, "LAYERED", "underlay"),
             n(po, "COPLANAR"), n(pn, "COPLANAR"), n(po, "MATERIAL"), n(pn, "MATERIAL")))
    do, dn = decks(ot), decks(nt)
    T.append("")
    T.append("(c) DECK END IN A ROAD, city-wide (line model): OLD %d | NEW %d" % (len(do), len(dn)))
    for l in open(nt, encoding="utf-8", errors="replace"):
        if l.startswith("(c)"): T.append("    NEW " + l.strip()[:700])
    T.append("")
    T.append("BY WHO, the 649 pairs (old | new):")
    for c in FAULT:
        ko = collections.Counter(rel(E, ne, *v) for p, v in po.items() if p[0] == c)
        kn = collections.Counter(rel(E, ne, *v) for p, v in pn.items() if p[0] == c)
        T.append("  %s: %d | %d" % (c, sum(ko.values()), sum(kn.values())))
        for k in sorted(set(ko) | set(kn), key=lambda k: -(ko[k] + kn[k])):
            ex = [p for p, v in pn.items() if p[0] == c and rel(E, ne, *v) == k][:2]
            T.append("     %5d | %-5d %-52s %s" % (ko[k], kn[k], k, " ".join("(%s,%s e%d/e%d)" % (p[1], p[2], pn[p][0], pn[p][1]) for p in ex)))
    T.append("")
    T.append("PER SPOT, the other spots and Wendover (FOREIGN COPLANAR LAYERED MATERIAL DECKEND ACROSS, old | new):")
    for k in sorted(others | {"w3583"}):
        o, nn = O.get(k), N.get(k)
        if o is None or nn is None: continue
        worse = [(FAULT[:4] + ["DECKEND", "ACROSS"])[i] for i in range(6) if nn[i] > o[i]]
        T.append("  %-8s %s | %s%s" % (k, " ".join(map(str, o)), " ".join(map(str, nn)), ("   WORSE: " + ", ".join(worse)) if worse else ""))
    ch = [(k, O[k], N[k]) for k in pairs if k in N and O[k] != N[k]]
    T.append("")
    T.append("THE 649 PAIRS: %d spots changed; worse on some class at %d: %s" % (len(ch), sum(1 for k, o, nn in ch if any(nn[i] > o[i] for i in range(6))),
             " ".join(sorted(k for k, o, nn in ch if any(nn[i] > o[i] for i in range(6)))[:40])))
    T.append("")
    T.append("COST (the check's own tile builds, the same tiles): " + " | ".join(l.strip() for l in (open(ot).read().split("\n") + open(nt).read().split("\n")) if l.startswith("cost")))
    open(out, "w", newline="\n").write("\n".join(T) + "\n"); print("\n".join(T))

if __name__ == "__main__":
    main(*sys.argv[1:8])

# ROADS-1220: the fault census's report (Editor/CityRefSpots.FaultCensus.cs writes fc_<TAG>[_pKofN].tsv, a row a place).
#
#   py tools\city\fault_census_report.py <dir> <TAG> [<TAG2>]      the table by class and junction kind, the 20 worst
#                                                                    places; with two tags OLD | NEW on the places both have
#   py tools\city\fault_census_report.py --sample <fc_places_all.tsv> <out.tsv> [seed]
#                                                                    the fixed sample of 24 places (seeded, by kind)
# A place HAS a class when its measure reaches the limit below (the measures themselves are in the tsv).
# Class i (ghost line) is in runs of the tool from 2026-12-20 17:00 on; an older run's rows count 0 there.
import sys, os, glob, random

CLASSES = [
    ("a gap",            lambda r: r["a_gap_m"] >= 0.10,                               lambda r: r["a_gap_m"], "m"),
    ("b overlap",        lambda r: r["b_over_m2"] >= 0.02,                             lambda r: r["b_over_m2"], "m2"),
    ("b step >1cm",      lambda r: r["b_step_m"] >= 0.25,                              lambda r: r["b_step_m"], "m"),
    ("c paint on paint", lambda r: r["c1_stack_m"] >= 0.2 or r["c2_wy"] >= 1 or r["c3_close"] >= 1,
                         lambda r: r["c2_wy"] + r["c3_close"] + (1 if r["c1_stack_m"] >= 0.2 else 0), "n"),
    ("d line end",       lambda r: r["d_ends"] >= 1,                                   lambda r: r["d_ends"], "n"),
    ("e dashes",         lambda r: r["e1_cycle"] + r["e2_cut"] + r["e3_double"] >= 1,  lambda r: r["e1_cycle"] + r["e2_cut"] + r["e3_double"], "n"),
    ("f1 surface",       lambda r: r["f1_surf_m"] >= 0.5,                              lambda r: r["f1_surf_m"], "m"),
    ("f2 grain",         lambda r: r["f2_grain_m"] >= 0.5,                             lambda r: r["f2_grain_m"], "m"),
    ("g raised in road", lambda r: r["g_raised_m2"] >= 0.02,                           lambda r: r["g_raised_m2"], "m2"),
    ("h seam",           lambda r: r["h_seam_m"] >= 0.25,                              lambda r: r["h_seam_m"], "m"),
    ("i ghost line",     lambda r: r.get("i_bleed_m", 0.0) >= 0.25,                    lambda r: r.get("i_bleed_m", 0.0), "m"),
]
KINDS = ["T", "crossing", "branch", "merge", "split", "ramp nose", "lane drop", "joint", "tile border"]
NUM = ["x", "z", "r", "score", "a_gap_m", "b_over_m2", "b_step_m", "c1_stack_m", "c2_wy", "c3_close", "d_ends", "e1_cycle", "e2_cut",
       "e3_double", "f1_surf_m", "f2_grain_m", "g_raised_m2", "h_seam_m", "tris", "pieces"]


def load(d, tag):
    rows = {}
    files = sorted(glob.glob(os.path.join(d, "fc_%s.tsv" % tag)) + glob.glob(os.path.join(d, "fc_%s_p*.tsv" % tag)))
    for f in files:
        with open(f, encoding="utf-8") as fh:
            head = fh.readline().rstrip("\n").split("\t")
            for ln in fh:
                q = ln.rstrip("\n").split("\t")
                if len(q) < len(head) - 1:
                    continue
                r = dict(zip(head, q + [""]))
                for k in NUM:
                    r[k] = float(r[k])
                if r.get("i_bleed_m", "") != "":
                    r["i_bleed_m"] = float(r["i_bleed_m"])
                else:
                    r.pop("i_bleed_m", None)
                rows[r["id"]] = r
    return rows, files


def table(rows, title, out):
    out.append(title)
    kinds = [k for k in KINDS if any(r["kind"] == k for r in rows.values())]
    out.append("%-18s" % "class" + "".join("%16s" % k for k in kinds) + "%18s" % "ALL")
    n_by = {k: sum(1 for r in rows.values() if r["kind"] == k) for k in kinds}
    out.append("%-18s" % "places" + "".join("%16d" % n_by[k] for k in kinds) + "%18d" % len(rows))
    for name, has, meas, unit in CLASSES:
        line = "%-18s" % name
        tot_n = 0
        tot_m = 0.0
        for k in kinds:
            rs = [r for r in rows.values() if r["kind"] == k]
            n = sum(1 for r in rs if has(r))
            m = sum(meas(r) for r in rs)
            tot_n += n
            tot_m += m
            line += "%16s" % ("%d (%.0f%%)" % (n, 100.0 * n / max(1, len(rs))))
        line += "%18s" % ("%d (%.0f%%)" % (tot_n, 100.0 * tot_n / max(1, len(rows))))
        line += "   sum %.1f %s" % (tot_m, unit)
        out.append(line)
    clean = sum(1 for r in rows.values() if not any(has(r) for name, has, _, _ in CLASSES if name != "f2 grain"))
    out.append("places with no class at all (f2 apart): %d of %d (%.1f%%)" % (clean, len(rows), 100.0 * clean / max(1, len(rows))))
    out.append("")


def worst(rows, out, n=20):
    out.append("THE %d WORST PLACES (score: every class's measure over its limit, capped, summed)" % n)
    for r in sorted(rows.values(), key=lambda r: -r["score"])[:n]:
        out.append("  %-10s %-11s (%.0f, %.0f) score %.1f | gap %.2f m, overlap %.2f m2, step %.2f m, stacked paint %.2f m, w/y %d, close %d, ends %d, dashes %d/%d/%d, surface %.1f m, raised %.2f m2, seam %.1f m | %s"
                   % (r["id"], r["kind"], r["x"], r["z"], r["score"], r["a_gap_m"], r["b_over_m2"], r["b_step_m"], r["c1_stack_m"], r["c2_wy"], r["c3_close"],
                      r["d_ends"], r["e1_cycle"], r["e2_cut"], r["e3_double"], r["f1_surf_m"], r["g_raised_m2"], r["h_seam_m"], r.get("where", "")))
    out.append("")


def main():
    if len(sys.argv) >= 4 and sys.argv[1] == "--sample":
        seed = int(sys.argv[4]) if len(sys.argv) > 4 else 1220
        want = {"T": 7, "crossing": 5, "branch": 3, "merge": 2, "split": 2, "ramp nose": 2, "lane drop": 1, "joint": 1, "tile border": 1}
        by = {}
        with open(sys.argv[2], encoding="utf-8") as fh:
            fh.readline()
            for ln in fh:
                q = ln.rstrip("\n").split("\t")
                by.setdefault(q[1], []).append(q)
        rnd = random.Random(seed)
        pick = []
        for k in KINDS:
            pool = sorted(by.get(k, []), key=lambda q: q[0])
            pick += rnd.sample(pool, min(want.get(k, 0), len(pool)))
        with open(sys.argv[3], "w", encoding="utf-8", newline="\n") as fh:
            fh.write("id\tkind\tnode\tx\tz\tr\tarms\n")
            for q in pick:
                fh.write("\t".join(q) + "\n")
        print("sample of %d places (seed %d) -> %s" % (len(pick), seed, sys.argv[3]))
        return
    d, tag = sys.argv[1], sys.argv[2]
    out = []
    rows, files = load(d, tag)
    out.append("FAULT CENSUS %s: %d places from %d file(s) in %s" % (tag, len(rows), len(files), d))
    out.append("cell = places of the kind that have the class (share of the kind's places); sum = the measure over all places")
    out.append("")
    if len(sys.argv) > 3:
        tag2 = sys.argv[3]
        rows2, files2 = load(d, tag2)
        common = set(rows) & set(rows2)
        a = {k: rows[k] for k in common}
        b = {k: rows2[k] for k in common}
        table(a, "%s on the %d places both runs have" % (tag, len(common)), out)
        table(b, "%s on the same places" % tag2, out)
        changed = [k for k in common if abs(a[k]["score"] - b[k]["score"]) > 0.05]
        better = sum(1 for k in changed if b[k]["score"] < a[k]["score"])
        out.append("places whose score moved: %d (%d better, %d worse in %s)" % (len(changed), better, len(changed) - better, tag2))
        ta = sum(a[k]["tris"] for k in common)
        tb = sum(b[k]["tris"] for k in common)
        out.append("driving-surface triangles inside the places' discs: %s %d, %s %d (%+.1f%%)" % (tag, ta, tag2, tb, 100.0 * (tb - ta) / max(1, ta)))
        for kd in KINDS:
            ka = sum(a[k]["tris"] for k in common if a[k]["kind"] == kd)
            kb = sum(b[k]["tris"] for k in common if a[k]["kind"] == kd)
            if ka > 0:
                out.append("  %-12s %9d -> %9d (%+.1f%%)" % (kd, ka, kb, 100.0 * (kb - ka) / ka))
        out.append("")
        out.append("the 15 that got worse most:")
        for k in sorted(changed, key=lambda k: a[k]["score"] - b[k]["score"])[:15]:
            if b[k]["score"] > a[k]["score"]:
                out.append("  %-10s %-11s (%.0f, %.0f) %.1f -> %.1f | %s" % (k, a[k]["kind"], a[k]["x"], a[k]["z"], a[k]["score"], b[k]["score"], b[k].get("where", "")))
        out.append("")
        worst(b, out)
    else:
        table(rows, "ALL PLACES", out)
        worst(rows, out)
    txt = "\n".join(out)
    name = "fc_report_%s.txt" % (tag if len(sys.argv) <= 3 else tag + "_vs_" + sys.argv[3])
    with open(os.path.join(d, name), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(txt + "\n")
    print(txt)


if __name__ == "__main__":
    main()

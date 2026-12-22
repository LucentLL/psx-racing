# PATCH-7: the county's surveyed pavement about every map junction again, in a WIDER disc (default 90 m), so a survey patch's rows can
# stand where the roads have really parted (a fork's gore, a divided road's median nose), past the 20 to 45 m of county_pavement.bytes.
#   py -3 tools\city\county_pavement_wide.py [--baked <dir>] [--gpkg <file>] [--map <charlotte_city.bytes>] [--radius 90] [--parts 4]
# Reads <baked>\county_pavement.tsv / .bytes (tools\city\county_pavement.py), writes <baked>\county_pavement_r90.bytes, the same "PCPV" v1
# format: node, kind, quality and reason stay the standard file's; only the pavement rings change - the one polygon that holds the node,
# with hair-thin wedges between two survey polygons (seams up to 0.6 m) closed and thin spurs cut. About a minute on a quiet machine.
# THE DATA STAYS OUT OF THE REPO (see county_pavement.py). Credit: Mecklenburg County GIS.
import argparse, csv, os, struct, subprocess, sys, time
import shapely
from shapely.geometry import Point
from shapely.ops import unary_union
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp


def part(a, k, out):
    nodes, _, _, _ = cp.read_map(a.map); q = {n: i for i, n in enumerate(cp.Q_NAMES)}
    todo = [r for r in csv.DictReader(open(os.path.join(a.baked, "county_pavement.tsv"), encoding="utf-8"), delimiter="\t") if r["quality"] in ("usable", "arms do not match")]
    todo.sort(key=lambda r: (int(float(r["x"]) // 1500), float(r["z"])))   # near junctions together: their polygons stay in the cache
    todo = todo[len(todo) * k // a.parts:len(todo) * (k + 1) // a.parts]; county = cp.County(a.gpkg); recs = []
    for r in todo:
        n = int(r["node"]); c = nodes[n]; R = max(a.radius, float(r["disc_m"])); pv = []
        for s, _, g in county.query(c[0] - R, c[1] - R, c[0] + R, c[1] + R):
            if s != "Edge-of-Pavement": continue
            h = shapely.clip_by_rect(g, c[0] - R, c[1] - R, c[0] + R, c[1] + R)
            if not h.is_empty: pv.append(h if h.is_valid else h.buffer(0))
        pave = None
        if pv:
            m = dict(join_style="mitre", mitre_limit=2.0); u = unary_union(pv).buffer(0.3, **m).buffer(-0.6, **m).buffer(0.3, **m).intersection(Point(c).buffer(R, 48)).simplify(0.05)
            pave = next((p for p in getattr(u, "geoms", [u]) if p.geom_type == "Polygon" and p.contains(Point(c))), None)
        recs.append(dict(node=n, x=float(c[0]), z=float(c[1]), kind=r["kind"], q=q[r["quality"]], R=R, radii=[], pave=pave, side=None))
        if len(county.cache) > 6000: county.cache.clear()
    cp.write_bytes(out, recs)


def walk(b, p):
    s = p; node = struct.unpack_from("<i", b, p)[0]; p += 18; p += 1 + 16 * b[p]
    for _ in range(2):
        np_ = struct.unpack_from("<H", b, p)[0]; p += 2
        for _ in range(np_):
            ng = struct.unpack_from("<H", b, p)[0]; p += 2
            for _ in range(ng): p += 2 + 8 * struct.unpack_from("<H", b, p)[0]
    return node, s, p


def main():
    here = os.path.dirname(os.path.abspath(__file__)); base = r"C:\Users\mcgee\PSXWork\county_pavement_2026-11-27"
    ap = argparse.ArgumentParser(); ap.add_argument("--baked", default=os.path.join(base, "baked")); ap.add_argument("--gpkg", default=os.path.join(base, "Impervious_RightOfWay.gpkg"))
    ap.add_argument("--map", default=os.path.join(here, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_city.bytes")); ap.add_argument("--radius", type=float, default=90.0)
    ap.add_argument("--parts", type=int, default=4); ap.add_argument("--part", type=int, default=-1); ap.add_argument("--out", default=""); a = ap.parse_args()
    if os.path.abspath(a.baked).lower().startswith(os.path.abspath(os.path.join(here, "..", "..")).lower()): raise SystemExit("refused: the county data may not be written inside the repo")
    if a.part >= 0: return part(a, a.part, a.out)
    t0 = time.time(); tmp = [os.path.join(a.baked, "_wide%d.part" % k) for k in range(a.parts)]
    ps = [subprocess.Popen([sys.executable, os.path.abspath(__file__), "--baked", a.baked, "--gpkg", a.gpkg, "--map", a.map, "--radius", str(a.radius), "--parts", str(a.parts), "--part", str(k), "--out", tmp[k]]) for k in range(a.parts)]
    if any(p.wait() != 0 for p in ps): raise SystemExit("a part failed")
    body, have = [], set()
    for f in tmp:
        b = open(f, "rb").read(); p = 12
        while p < len(b): node, s, p = walk(b, p); have.add(node); body.append(b[s:p])
        os.remove(f)
    b = open(os.path.join(a.baked, "county_pavement.bytes"), "rb").read(); p = 12
    while p < len(b):   # the junctions without a usable survey keep their record (their reason)
        node, s, p = walk(b, p)
        if node not in have: body.append(b[s:p])
    out = os.path.join(a.baked, "county_pavement_r%d.bytes" % round(a.radius)); open(out, "wb").write(b"PCPV" + struct.pack("<ii", 1, len(body)) + b"".join(body))
    print("%s: %d junctions (%d in the wide disc), %d bytes, %.0f s" % (out, len(body), len(have), os.path.getsize(out), time.time() - t0))


if __name__ == "__main__": main()

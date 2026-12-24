# THE GENERATED SHOP BOXES AGAINST THE SURVEY (SMALL BUILDINGS 12, agent BLDGCLT, 2026-12-23, PSX_CITY_SMALLBLDG3 letter s).
# The frontage loop (CityBuildings.Precompute) fills a wide road with made-up shop and office boxes wherever the map has no building. In front of
# a mapped store that is its car park: a white box stood at the kerb of South Boulevard. Mecklenburg County's commercial impervious survey says
# for each such place whether it is paved or built.
#
#   py -3.14 tools/city/box_survey.py --boxes <boxes.txt> --survey <Impervious_Commercial.gpkg> [--list <csv>]      (numpy, shapely)
#
# boxes.txt: one line a box, written by the game's own code (Editor/BldgSimDump.cs Boxes: x z width depth yaw height style kind gable class
# street). The survey is a LOCAL FILE, read only: it never enters the repository or a build, and the county's live services are never asked.
# Writes Assets/PSXRacing/Resources/charlotte_boxes.bytes: for each box with a verdict its place (x and z in 0.1 m, int32) and one byte -
# 1 most of its plan is paved in the survey (the game leaves it out), 2 most of it is a building (it stays). A box without a line has no survey
# under it: the game's own rule (a mapped store within 55 m behind it) decides. Nothing else of the survey is kept.
# Run it again when the roads change: the boxes stand along them (a box more than 5 m from its line's place has no verdict).
# Where the survey is silent box_photo.tsv has the verdict read off the State's overhead photo (NC OneMap, flown 2023-02-18; the photo stays out).
# Credit: Mecklenburg County GIS; NC OneMap.
import collections, math, os, sqlite3, struct, sys
from shapely import STRtree
from shapely.geometry import Polygon
from shapely.ops import unary_union

HERE = os.path.dirname(os.path.abspath(__file__)); RES = os.path.join(os.path.dirname(os.path.dirname(HERE)), "Assets", "PSXRacing", "Resources")
def arg(n, d=None): return sys.argv[sys.argv.index(n) + 1] if n in sys.argv else d
# EPSG:2264 (Lambert conic, two parallels, NAD83, US feet) to the game's metres
a = 6378137.0; fl = 1 / 298.257222101; e = math.sqrt(2 * fl - fl * fl); R = math.radians; FT = 1200 / 3937
def t(p): return math.tan(math.pi / 4 - p / 2) / ((1 - e * math.sin(p)) / (1 + e * math.sin(p))) ** (e / 2)
def m(p): return math.cos(p) / math.sqrt(1 - (e * math.sin(p)) ** 2)
p1, p2, p0, l0 = R(34 + 20 / 60), R(36 + 10 / 60), R(33.75), R(-79)
n = (math.log(m(p1)) - math.log(m(p2))) / (math.log(t(p1)) - math.log(t(p2))); Fk = m(p1) / (n * t(p1) ** n); r0 = a * Fk * t(p0) ** n; X0 = 2000000 * FT
K = 111320 * math.cos(R(35.18456)); LAT0, LON0 = 35.18456015184093, -80.81770185962013
def fwd(x, z):
    la, lo = z / 111132 + LAT0, x / K + LON0
    r = a * Fk * t(R(la)) ** n; th = n * (R(lo) - l0); return (X0 + r * math.sin(th)) / FT, (r0 - r * math.cos(th)) / FT
def inv(x, y):
    x = x * FT - X0; y = r0 - y * FT; r = math.copysign(math.hypot(x, y), n); th = math.atan2(x, y); T = (r / (a * Fk)) ** (1 / n); p = math.pi / 2 - 2 * math.atan(T)
    for _ in range(6): p = math.pi / 2 - 2 * math.atan(T * ((1 - e * math.sin(p)) / (1 + e * math.sin(p))) ** (e / 2))
    return (math.degrees(th / n + l0) - LON0) * K, (math.degrees(p) - LAT0) * 111132
def wkb(b, o):
    en = "<" if b[o] == 1 else ">"; ty = struct.unpack_from(en + "I", b, o + 1)[0]; o += 5; base = ty % 1000; dim = 2 + (ty // 1000 in (1, 2)) + 2 * (ty // 1000 == 3)
    if ty & 0x80000000: dim += 1; base = ty & 0xff
    if ty & 0x40000000: dim += 1; base = ty & 0xff
    k = struct.unpack_from(en + "I", b, o)[0]; o += 4; out = []
    if base == 3:
        for _ in range(k):
            c = struct.unpack_from(en + "I", b, o)[0]; o += 4; v = struct.unpack_from(en + "%dd" % (c * dim), b, o); o += 8 * c * dim; out.append([(v[i * dim], v[i * dim + 1]) for i in range(c)])
        return [out], o
    for _ in range(k): q, o = wkb(b, o); out += q
    return out, o

boxes = []
for ln in open(arg("--boxes"), encoding="utf-8"):
    w = ln.rstrip("\n").split("\t")
    if len(w) < 11 or w[7] in "1234" or w[8] != "0": continue          # (a pack house or trailer, or a gabled house: the survey of businesses says nothing of it)
    x, z, bw, bd, yaw = map(float, w[:5]); cy, sy = math.cos(yaw), math.sin(yaw); ux, uz, vx, vz = cy * bw / 2, -sy * bw / 2, sy * bd / 2, cy * bd / 2
    boxes.append((x, z, Polygon([(x + ux + vx, z + uz + vz), (x - ux + vx, z - uz + vz), (x - ux - vx, z - uz - vz), (x + ux - vx, z + uz - vz)]), w[10], int(w[9])))
tree = STRtree([b[2] for b in boxes])
con = sqlite3.connect("file:" + arg("--survey").replace("\\", "/") + "?mode=ro&immutable=1", uri=True)
gc = [r[1] for r in con.execute("pragma table_info(Impervious_Commercial)") if "POLYGON" in r[2].upper()][0]
cs = [fwd(*b[2].centroid.coords[0]) for b in boxes]; share = [[0.0, 0.0] for _ in boxes]
# (the shapes that touch a box: the survey's own index asked once a 500 ft cell of boxes)
cells = collections.defaultdict(list)
for i, c in enumerate(cs): cells[(int(c[0] // 500), int(c[1] // 500))].append(i)
hit = collections.defaultdict(lambda: ([], []))
for (cx, cz), ids in cells.items():
    xs = [cs[i][0] for i in ids]; ys = [cs[i][1] for i in ids]
    for kind, blob in con.execute(f"select t.subtheme, t.{gc} from Impervious_Commercial t join rtree_Impervious_Commercial_{gc} r on r.id=t.OBJECTID where r.minx<=? and r.maxx>=? and r.miny<=? and r.maxy>=?", (max(xs) + 60, min(xs) - 60, max(ys) + 60, min(ys) - 60)):
        o = 8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[(blob[3] >> 1) & 7]
        for poly in wkb(blob, o)[0]:
            g = Polygon([inv(*q) for q in poly[0]], [[inv(*q) for q in r] for r in poly[1:] if len(r) > 3]) if len(poly[0]) > 3 else None
            if g is None: continue
            if not g.is_valid: g = g.buffer(0)
            for i in ids:
                if boxes[i][2].intersects(g): hit[i][0 if kind == "Building" else 1].append(boxes[i][2].intersection(g))
verdict = {}
for i, (bl, pv) in hit.items():
    A = boxes[i][2].area; b = unary_union(bl).area / A if bl else 0.0; p = unary_union(pv).area / A if pv else 0.0
    share[i] = [p, b]
    if b >= 0.5 or (p + b >= 0.5 and b >= p): verdict[i] = 2
    elif p + b >= 0.5: verdict[i] = 1
# (what the State's overhead photo shows where the survey is silent, read by eye: box_photo.tsv, x z verdict street)
seen = 0
for ln in open(os.path.join(HERE, "box_photo.tsv"), encoding="utf-8") if os.path.exists(os.path.join(HERE, "box_photo.tsv")) else []:
    if ln.startswith("#"): continue
    w = ln.rstrip("\n").split("\t"); k = min(range(len(boxes)), key=lambda i: abs(boxes[i][0] - float(w[0])) + abs(boxes[i][1] - float(w[1])))
    if k not in verdict and abs(boxes[k][0] - float(w[0])) + abs(boxes[k][1] - float(w[1])) < 5: verdict[k] = int(w[2]); seen += 1
out = b"".join(struct.pack("<iiB", round(boxes[i][0] * 10), round(boxes[i][1] * 10), v) for i, v in sorted(verdict.items()))
path = os.path.join(RES, "charlotte_boxes.bytes")
if "--dry" not in sys.argv: open(path, "wb").write(out)
c = collections.Counter(verdict.values())
print(f"({seen} verdicts from the overhead photo) {len(boxes)} generated shop and office boxes: {c[1]} mostly on surveyed paving (out), {c[2]} mostly on a surveyed building (stay), {len(boxes) - len(verdict)} with no survey under most of them (the 55 m rule); {len(out)} bytes")
st = collections.Counter(boxes[i][3] for i, v in verdict.items() if v == 1); al = collections.Counter(b[3] for b in boxes)
print("streets that lose most:"); [print(f"  {k or '(no name)'}: {v} of {al[k]}") for k, v in st.most_common(12)]
if arg("--list"):
    with open(arg("--list"), "w", encoding="utf-8") as f:
        for i, b in enumerate(boxes): f.write(f"{b[0]:.1f},{b[1]:.1f},{verdict.get(i, 0)},{share[i][0]:.2f},{share[i][1]:.2f},{b[3]}\n")

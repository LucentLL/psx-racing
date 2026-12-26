# BOX REFS CHECK: do the scenes and tree kits in a test box find their far trees, materials and pictures?
# A box got the lab's scenes and materials, but not the pictures and meshes they name, or holds them under other IDs (the .meta's guid):
# the far trees then stand as WHITE BLOCKS or are not there at all, and every picture of a ridge from that box is wrong (sbE, 12-26).
# Called by box-scenes-check.ps1; alone:  python tools/box-refs-check.py [--box sbE,sbA] [--scene BlueRidge,Charlotte] [--fix sbE]
# Follows every reference of a scene and of the shared kits through materials and small assets, as far as PSXLab (where the game is
# built) knows the file. Only reads. --fix <box>: gives that box the lab's file and .meta for everything it lacks, in place, no copies
# beside it; only in a box that is yours, no editor open on it. Exit code 1 when anything is missing.
import argparse, collections, os, re, shutil, sys, time
ap = argparse.ArgumentParser(); ap.add_argument("--box", default=""); ap.add_argument("--scene", default=""); ap.add_argument("--fix", default="")
ap.add_argument("--boxes", default=r"D:\Claude Code\sandboxes"); ap.add_argument("--ref", default=os.path.join(os.path.expanduser("~"), "PSXLab")); A = ap.parse_args()
G, KITS = re.compile(rb"guid: ([0-9a-f]{32})"), ("CityTreeKit", "StageBeechLimbs", "WoodFloorSet", "CityLawnSet", "CityKit", "WinterTrees")
split = lambda s: [x for x in s.split(",") if x]
t0 = time.time()

def meta(p):
    try:
        with open(p + ".meta", "rb") as f: m = G.search(f.read(400))
        return m and m[1]
    except OSError: return None

# the lab's own index: what the game builds (PSXRacing) and what it makes out of the packs (every Gen folder)
lab = {}; root = os.path.join(A.ref, "Assets")
def index(d):
    for r, _, fs in os.walk(d):
        for f in fs:
            if f.endswith(".meta"):
                p = os.path.join(r, f[:-5]); g = meta(p)
                if g: lab[g] = os.path.relpath(p, root)
index(os.path.join(root, "PSXRacing"))
for r, ds, _ in os.walk(os.path.join(root, "StoreAssets")):
    if os.path.basename(r) == "Gen": index(r); ds[:] = []
    elif os.path.relpath(r, root).count(os.sep) >= 3: ds[:] = []
if not lab: print("no reference project at", A.ref); sys.exit(2)

def kind(q):
    f = os.path.basename(q)
    if q.endswith(".mat"): return "materials"
    if f.startswith(("TM_", "CT", "NM_")) and q.endswith(".asset"): return "tree meshes (far trees missing)"
    if "TreeMatch" in q or "beech" in f.lower(): return "far tree pictures (white blocks)"
    return "other pictures and assets"

bad = 0
for box in sorted(os.listdir(A.boxes)):
    b = os.path.join(A.boxes, box, "Assets"); sc = os.path.join(b, "PSXRacing", "Scenes")
    if (split(A.box) and box not in split(A.box)) or not os.path.isdir(sc): continue
    known, inner = {}, {}
    def there(g):
        if g not in known: known[g] = meta(os.path.join(b, lab[g])) == g
        return known[g]
    def refs(p):
        with open(p, "rb") as f: return {g for g in G.findall(f.read()) if g in lab}
    def follow(p):
        lack, seen, todo = set(), set(), [p]
        while todo:
            q = todo.pop()
            if q not in inner: inner[q] = refs(q) if q == p or os.path.getsize(q) < 4e6 else set()
            for g in inner[q] - seen:
                seen.add(g)
                if not there(g): lack.add(g)
                elif lab[g].endswith((".mat", ".asset")): todo.append(os.path.join(b, lab[g]))
        return lack
    jobs = [(k, os.path.join(b, "PSXRacing", "Resources", k + ".asset")) for k in KITS]
    jobs += [(f[:-6], os.path.join(sc, f)) for f in sorted(os.listdir(sc)) if f.endswith(".unity") and (not split(A.scene) or f[:-6] in split(A.scene))]
    print("==", box, flush=True); miss = set(); n = 0
    for name, p in jobs:
        if not os.path.exists(p): continue
        n += 1; l = follow(p); miss |= l
        if l: print(f"  LACKS {name}: " + ", ".join(f"{c} {k}" for k, c in collections.Counter(kind(lab[g]) for g in l).most_common()), flush=True)
    bad += len(miss); print(f"  {n} scenes and kits, {len(miss)} files lacking" + (" (examples: " + ", ".join(sorted(os.path.basename(lab[g]) for g in miss)[:3]) + ")" if miss else ""), flush=True)
    if box in split(A.fix):
        for _ in range(4):   # (what is put in names more)
            if not miss: break
            for g in miss:
                t = os.path.join(b, lab[g]); os.makedirs(os.path.dirname(t), exist_ok=True)
                for e in ("", ".meta"): shutil.copyfile(os.path.join(root, lab[g] + e), t + e)
            print(f"  put in from the lab: {len(miss)}"); known.clear(); inner.clear()
            miss = set().union(*(follow(p) for _, p in jobs if os.path.exists(p)))
        print(f"  still lacking: {len(miss)}")
print(f"{bad} files lacking, {time.time() - t0:.0f} s")
sys.exit(1 if bad else 0)

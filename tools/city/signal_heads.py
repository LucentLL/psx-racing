"""LIGHTS, 2026-12-21: the owner's two signal heads (Charlotte_Models/Street_Props/SM_SignalHead3_A, SM_SignalHeadPed_A) as the
files Scripts/SignalHeads.cs reads at run time, written straight into a Unity project: no import step, the next Unity start (or
the player build's own) takes them in as plain assets.
  Resources/CityProps/<key>_geo.bytes : 'SGH1', int32 levels; per level int32 vertices, int32 indices, vertices x (position 3f,
                                        normal 3f, uv 2f), indices x uint16. The housing only (material *_Finish); the lenses
                                        are the game's. X negated and the winding turned: glTF's frame into Unity's.
  Resources/CityProps/<key>_col.png   : the delivered colour map times its ambient occlusion (PSX/Lit reads no AO map of its own).
The source is what tools/street-props.ps1 staged from the delivery (<name>.obj, Textures/). The art is the owner's: the files are
gitignored (Resources/CityProps/) and are never committed.
usage: python signal_heads.py <stage folder> <project>      (Pillow)"""
import os, struct, sys
from PIL import Image, ImageChops

HEADS = (("signalhead3", "SM_SignalHead3_A"), ("signalheadped", "SM_SignalHeadPed_A"))


def read(path, name):
    v, vt, vn, group, mat, lods = [], [], [], "", "", {}
    for line in open(path):
        p = line.split()
        if not p:
            continue
        if p[0] == "v": v.append(tuple(map(float, p[1:4])))
        elif p[0] == "vt": vt.append(tuple(map(float, p[1:3])))
        elif p[0] == "vn": vn.append(tuple(map(float, p[1:4])))
        elif p[0] in "go": group = p[1]
        elif p[0] == "usemtl": mat = p[1]
        elif p[0] == "f" and mat == name + "_Finish":
            li = [i for i in range(3) if "_LOD%d" % i in group]
            if li:
                lods.setdefault(li[0], []).append([tuple(int(x) if x else 0 for x in s.split("/")) for s in p[1:]])
    out = []
    for li in sorted(lods):
        seen, verts, idx = {}, [], []
        for f in lods[li]:
            ids = []
            for a, b, c in f:
                key = (a, b, c)
                if key not in seen:
                    seen[key] = len(verts)
                    x, y, z = v[a - 1]; nx, ny, nz = vn[c - 1]; s, t = vt[b - 1]
                    verts.append((-x, y, z, -nx, ny, nz, s, t))
                ids.append(seen[key])
            for k in range(1, len(ids) - 1):
                idx += [ids[0], ids[k + 1], ids[k]]
        assert len(verts) < 65536
        out.append((verts, idx))
    return out


def insides(verts, idx):
    """THE VISORS' INSIDES. A visor is delivered as its outer skin alone: from the front or the far side one saw through it to
    a wire loop, its rim. Every open part that stands out over 5 cm (the visors; the lens bezels are 2 cm) gets the same faces
    turned round."""
    weld = {}; w = [weld.setdefault(tuple(int(round(c * 2000)) for c in q[:3]), len(weld)) for q in verts]
    tris = [idx[i:i + 3] for i in range(0, len(idx), 3)]
    edges = {}
    for k, t in enumerate(tris):
        for a, b in ((0, 1), (1, 2), (2, 0)):
            edges.setdefault(tuple(sorted((w[t[a]], w[t[b]]))), []).append(k)
    par = list(range(len(tris)))
    def find(x):
        while par[x] != x:
            par[x] = par[par[x]]; x = par[x]
        return x
    for ks in edges.values():
        for k in ks[1:]: par[find(k)] = find(ks[0])
    is_open = {find(ks[0]) for ks in edges.values() if len(ks) == 1}
    parts = {}
    for k in range(len(tris)): parts.setdefault(find(k), []).append(k)
    verts, idx, n = list(verts), list(idx), 0
    for r, ks in parts.items():
        z = [verts[i][2] for k in ks for i in tris[k]]
        if r not in is_open or max(z) - min(z) < 0.05: continue
        n += 1; back = {}
        for k in ks:
            t = []
            for i in tris[k]:
                if i not in back:
                    q = verts[i]; back[i] = len(verts)
                    verts.append((q[0], q[1], q[2], -q[3], -q[4], -q[5], q[6], q[7]))
                t.append(back[i])
            idx += [t[0], t[2], t[1]]
    return verts, idx, n


def main():
    stage, project = sys.argv[1], sys.argv[2]
    dst = os.path.join(project, "Assets", "PSXRacing", "Resources", "CityProps")
    if not os.path.isdir(os.path.join(project, "Assets", "PSXRacing", "Resources")):
        print("FAILED no project at " + project); return 1
    os.makedirs(dst, exist_ok=True)
    for key, name in HEADS:
        lods = read(os.path.join(stage, name + ".obj"), name)
        if len(lods) != 3:
            print("FAILED %s: %d levels" % (name, len(lods))); return 1
        lods = [insides(v, i) for v, i in lods]
        visors = [n for _, _, n in lods]; lods = [(v, i) for v, i, _ in lods]
        assert all(len(v) < 65536 for v, _ in lods)
        b = bytearray(b"SGH1" + struct.pack("<i", len(lods)))
        for verts, idx in lods:
            b += struct.pack("<ii", len(verts), len(idx))
            for q in verts: b += struct.pack("<8f", *q)
            b += struct.pack("<%dH" % len(idx), *idx)
        open(os.path.join(dst, key + "_geo.bytes"), "wb").write(b)
        tex = os.path.join(stage, "Textures", name + "_overhaul1_hd")
        col = Image.open(tex + ".png").convert("RGB"); ao = Image.open(tex + "_ao.png").convert("L").resize(col.size)
        ImageChops.multiply(col, Image.merge("RGB", (ao, ao, ao))).save(os.path.join(dst, key + "_col.png"), optimize=True)
        print("OK %s: triangles %s, visors given an inside %s, colour %dx%d, %d KB" % (key, " / ".join(str(len(i) // 3) for _, i in lods), visors, col.size[0], col.size[1], len(b) // 1024))
    return 0


sys.exit(main())

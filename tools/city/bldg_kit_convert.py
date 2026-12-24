"""BLDG KIT (2026-12-21): the owner's 27 Charlotte building pieces (Codex, Carolina_Fidelity_R2, Models/Charlotte/*.glb)
-> what the game's importer reads (Editor/BldgKitImport.cs). No Blender: the GLBs are plain (no node transforms).

The files are the owner's art and stay out of the public repo: run by tools/bldg-kit.ps1 into a staging folder.

Per model <name>.kit.json + <name>.kit.bin:
  three levels, each ONE vertex block (position, normal, uv, colour) and one index block a material. X is negated and the
  winding turned (glTF's right-handed frame -> Unity's), V is flipped. A material is ONE SOURCE PICTURE: the glTF factor
  (cream, sage, charcoal, tin ...) rides in the vertex colour (x2 in the shader: PSX/Lit _HouseTint 1), so the pieces
  share a few materials and a kind draws in one to four calls instead of a call a paint. Emissive slots (EMIT_*) keep
  their own material (lit by the kit after dark). The glass overlay (12 triangles, blend) is left out.
  boxes: the COL group's boxes (centre, size).
Per picture bk_<name>.png: the colour with its own ambient occlusion (ORM red) multiplied in, as PSX/Lit reads no AO map
  for a mesh of its own; bk_<name>_n.png the +Y tangent normal, bk_<name>_r.png the roughness (kept for the HD path).

  py tools/city/bldg_kit_convert.py <folder with the .glb files> <out folder> [name name ...]
"""
import hashlib, io, json, os, struct, sys
import numpy as np
from PIL import Image

src, out = sys.argv[1], sys.argv[2]
only = set(sys.argv[3:])
os.makedirs(out, exist_ok=True)
CT = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
NAMES = {}      # picture digest -> a readable name (the first material that used it, factors aside)
NICE = {"f8056c33": "enamel", "b5fff999": "cast", "f4b2c9e7": "paint", "2784abb5": "brick", "81560af3": "whitewash",
        "2bd41960": "wood", "0ac23d44": "coil", "a9057a5c": "fan", "2746673a": "louvre", "83ec2344": "railcard",
        "80001be6": "clapboard", "0f9dfb17": "shingle", "348ac774": "garage", "cb4674d9": "door", "9fc48691": "metalroof",
        "a1f2250b": "display1", "828ddfe0": "display2", "b4b622cd": "display3", "fd3d7cbf": "windows",
        "4259997f": "trim"}      # (Carolina_Residential_R4: the painted porch pieces)
ROOM, ROOM_UP = "display_a4a6", 1.8   # the restaurant's dining room
pictures = {}


def picture(gltf, binb, tex):
    if tex is None:
        return None
    im = gltf["images"][gltf["textures"][tex["index"]]["source"]]
    bv = gltf["bufferViews"][im["bufferView"]]
    o = bv.get("byteOffset", 0)
    return binb[o:o + bv["byteLength"]]


def digest(b):
    return hashlib.md5(b).hexdigest()[:8]


def smooth(v):
    return np.clip(v, 0, 255).astype(np.uint8)


total = 0
for f in sorted(os.listdir(src)):
    if not f.endswith(".glb"):
        continue
    name = f[:-4]
    if only and name not in only:
        continue
    raw = open(os.path.join(src, f), "rb").read()
    jl = struct.unpack("<I", raw[12:16])[0]
    g = json.loads(raw[20:20 + jl])
    binb = raw[20 + jl + 8:]

    def acc(i):
        a = g["accessors"][i]
        bv = g["bufferViews"][a["bufferView"]]
        n = NC[a["type"]]; dt = CT[a["componentType"]]
        o = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        st = bv.get("byteStride", 0)
        sz = np.dtype(dt).itemsize * n
        if st and st != sz:
            rows = [np.frombuffer(binb, dt, n, o + k * st) for k in range(a["count"])]
            return np.array(rows).reshape(a["count"], n)
        return np.frombuffer(binb, dt, a["count"] * n, o).reshape(a["count"], n)

    mats = []
    for m in g["materials"]:
        pb = m.get("pbrMetallicRoughness", {})
        fac = pb.get("baseColorFactor", [1, 1, 1, 1])
        col = picture(g, binb, pb.get("baseColorTexture"))
        orm = picture(g, binb, m.get("occlusionTexture") or pb.get("metallicRoughnessTexture"))
        nrm = picture(g, binb, m.get("normalTexture"))
        mn = m["name"]
        d = digest(col) if col is not None else "f8056c33"      # an untextured slot (seal, brass): the enamel sheet under its factor
        emit = mn.startswith("EMIT_")
        key = NICE.get(d) or NAMES.get(d)
        if key is None:
            key = mn.lower().replace("emit_", "") if col is not None else "enamel"
            if key in NAMES.values() or key in NICE.values():
                key = key + "_" + d[:4]
            NAMES[d] = key
        wrap = "repeat"
        if pb.get("baseColorTexture"):
            s = g["textures"][pb["baseColorTexture"]["index"]].get("sampler")
            if s is not None and g["samplers"][s].get("wrapS", 10497) == 33071:
                wrap = "clamp"
        if col is not None and key not in pictures:
            c = np.asarray(Image.open(io.BytesIO(col)).convert("RGB")).astype(np.float64)
            if orm is not None:
                o = np.asarray(Image.open(io.BytesIO(orm)).convert("RGB")).astype(np.float64)
                if o.shape == c.shape:
                    # (the AO on a linear light, taken to the stored sRGB)
                    ao = np.clip(o[..., 0:1] / 255.0, 0, 1) ** (1 / 2.2)
                    c = c * ao
                    Image.fromarray(smooth(o[..., 1])).save(os.path.join(out, f"bk_{key}_r.png"))
            if key == ROOM:
                # (round 9: the restaurant's dining room is lit after dark, PSX/Lit _NightFace: the picture as bright as a lit room,
                # the day's dimness in the vertex colour, which the glow does not read; the frames and the panels under them stay dark)
                c = np.clip(c * ROOM_UP, 0, 255); q = 512 / 700.0; nm = np.zeros((512, 512), np.uint8)
                for x0, x1 in ((11, 223), (245, 454), (476, 687)):
                    nm[int(151 * q):int(619 * q), int(x0 * q):int(x1 * q)] = 255; nm[int(12 * q):int(127 * q), int(x0 * q):int(x1 * q)] = 170
                z = np.zeros_like(nm)
                Image.fromarray(np.stack([nm, z + 60, z, z + 255], 2), "RGBA").save(os.path.join(out, f"bk_{key}_night.png"))
            if m.get("alphaMode") == "MASK":
                a = np.asarray(Image.open(io.BytesIO(col)).convert("RGBA"))[..., 3:4]
                Image.fromarray(np.concatenate([smooth(c), a], 2), "RGBA").save(os.path.join(out, f"bk_{key}.png"))
            else:
                Image.fromarray(smooth(c), "RGB").save(os.path.join(out, f"bk_{key}.png"))
            if nrm is not None:
                Image.open(io.BytesIO(nrm)).convert("RGB").save(os.path.join(out, f"bk_{key}_n.png"))
            pictures[key] = wrap
        mats.append(dict(name=mn, key=("EMIT_" if emit else "") + "bk_" + key, tex="bk_" + key, wrap=wrap, fac=fac, mask=m.get("alphaMode") == "MASK",
                         skip=m.get("alphaMode") == "BLEND" or mn == "COLLISION"))

    blob = bytearray(); lods = []; boxes = []
    for li in range(3):
        groups = {}
        P = []; N = []; U = []; C = []; base = 0
        for nd in g["nodes"]:
            nn = nd.get("name", "")
            if "mesh" not in nd or f"_LOD{li}" not in nn:
                continue
            assert not nd.get("translation") and not nd.get("rotation") and not nd.get("scale"), nn
            for p in g["meshes"][nd["mesh"]]["primitives"]:
                m = mats[p["material"]]
                if m["skip"]:
                    continue
                at = p["attributes"]
                pos = acc(at["POSITION"]).astype(np.float32).copy(); nr = acc(at["NORMAL"]).astype(np.float32).copy()
                uv = acc(at["TEXCOORD_0"]).astype(np.float32).copy() if "TEXCOORD_0" in at else np.zeros((len(pos), 2), np.float32)
                idx = acc(p["indices"]).astype(np.int64).reshape(-1, 3)
                pos[:, 0] *= -1; nr[:, 0] *= -1; uv[:, 1] = 1.0 - uv[:, 1]
                idx = idx[:, [0, 2, 1]] + base
                c = np.clip(np.round(np.array(m["fac"][:3]) * 127.5 / (ROOM_UP if m["tex"] == "bk_" + ROOM else 1.0)), 0, 255).astype(np.uint8)
                P.append(pos); N.append(nr); U.append(uv); C.append(np.tile(np.array([c[0], c[1], c[2], 0], np.uint8), (len(pos), 1)))
                groups.setdefault(m["key"], []).append(idx); base += len(pos)
        if not P:
            continue
        P = np.concatenate(P); N = np.concatenate(N); U = np.concatenate(U); C = np.concatenate(C)
        rec = dict(verts=len(P), at=len(blob), subs=[])
        blob += P.astype("<f4").tobytes() + N.astype("<f4").tobytes() + U.astype("<f4").tobytes() + C.tobytes()
        for k in sorted(groups):
            ix = np.concatenate(groups[k]).reshape(-1).astype("<i4")
            rec["subs"].append(dict(mat=k, at=len(blob), n=int(len(ix))))
            blob += ix.tobytes()
        lods.append(rec)
    for nd in g["nodes"]:
        if nd.get("name", "").endswith("_COL") and "mesh" in nd:
            for p in g["meshes"][nd["mesh"]]["primitives"]:
                pos = acc(p["attributes"]["POSITION"]); idx = acc(p["indices"]).reshape(-1)
                for b in range(0, len(idx), 36):       # twelve triangles a box
                    q = pos[idx[b:b + 36]]
                    lo, hi = q.min(0), q.max(0)
                    ce, sz = (lo + hi) / 2, hi - lo
                    boxes.append(dict(c=[float(-ce[0]), float(ce[1]), float(ce[2])], s=[float(x) for x in sz]))
    used = sorted({s["mat"] for l in lods for s in l["subs"]})
    ml = []
    for k in used:
        m = next(x for x in mats if x["key"] == k)
        ml.append(dict(key=k, tex=m["tex"], wrap=m["wrap"], mask=bool(m["mask"]), emit=k.startswith("EMIT_")))
    json.dump(dict(name=name, lods=lods, mats=ml, boxes=boxes), open(os.path.join(out, name + ".kit.json"), "w"))
    open(os.path.join(out, name + ".kit.bin"), "wb").write(bytes(blob))
    total += 1
    tri = [sum(s["n"] for s in l["subs"]) // 3 for l in lods]
    print(f"KIT {name}: tris {tri}, submeshes {[len(l['subs']) for l in lods]}, materials {used}, {len(boxes)} boxes")
json.dump([dict(key=k, wrap=w) for k, w in pictures.items()], open(os.path.join(out, "pictures.json"), "w"))
print(f"KIT DONE {total} models, {len(pictures)} pictures in {out}")
# ---- the sash sheet's glass, for the lit windows after dark (the kit's own pane sheet, cut as the model's crop is)
mj = os.path.join(src, "models.json")
pane = os.path.join(os.path.dirname(os.path.dirname(src.rstrip("/\\"))), "HD", "ModelOnly", "carolina_sash_overhaul1_hd_pane.png")
if os.path.exists(mj) and os.path.exists(pane) and os.path.exists(os.path.join(out, "bk_windows.png")):
    crop = None
    for e in json.load(open(mj)):
        r = e.get("materials", {}).get("EMIT_windows")
        if r and r[0] == "carolina_sash" and r[4]:
            crop = r[4]; break
    im = Image.open(pane).convert("L")
    if crop:
        im = im.crop(tuple(crop))
    w = Image.open(os.path.join(out, "bk_windows.png")).size
    a = np.asarray(im.resize((512, 512), Image.LANCZOS)).astype(np.uint8)
    # the six sashes each their own number, so they are not all lit at once
    ids = np.zeros((512, 512), np.uint8)
    for r_ in range(2):
        for c_ in range(3):
            ids[r_ * 256:(r_ + 1) * 256, c_ * 171:min(512, (c_ + 1) * 171)] = 31 + 37 * (r_ * 3 + c_)
    on = np.where(a > 96, 255, 0).astype(np.uint8)
    Image.fromarray(np.stack([on, ids, np.zeros_like(on), on], 2), "RGBA").save(os.path.join(out, "bk_windows_night.png"))
    print("KIT night mask for the sash sheet: crop", crop, "sheet", w, "glass share %.2f" % (on.mean() / 255))

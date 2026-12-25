"""CAR HD CHECK (12-24): does every HD car sheet in the staged folder belong to the body the game has now?

An HD sheet of an older delivery on a new body draws the old car's black door panels and lamps on the new paint (seen 12-24: a November
sheet on the December RX-7). Compared by CONTENT, not by date: the HD colour sheet scaled down to the small sheet of the same name in
Art/Car/Models/<body>/textures, only over the texels the body draws; the paint mask against Resources/CarMatMask. All three maps must exist.
Measured 12-24: right pairs differ by at most 0.60 of 255, the closest wrong pair (an R33 one delivery older) by 2.0, others by 14 to 45.

  py -I tools/carhd-check.py <repo> <staged folder> [<folder laid over it> ...] [--sets 67]     last line: CAR HD OK / CAR HD BAD, exit code 0 / 1
--sets: how many colour sheets there must be (a body whose set is missing draws its small sheet and is no other fault).
File names with or without _hd at the end are both understood (the stage has it, a project's HDSrc/CarHD does not).
"""
import glob, os, re, sys
import numpy as np
from PIL import Image

LIMIT, MASK_LIMIT = 1.2, 12.0        # mean difference 0..255; share of mask texels (%) that find no equal in the HD block over them


def small_and_shrunk(small, hd):
    a = Image.open(small).convert("RGB"); b = Image.open(hd).convert("RGB")
    return np.asarray(a).astype(float), np.asarray(b.resize(a.size, Image.BOX)).astype(float)


def drawn(folder, w, h):
    """the texels of a w x h sheet that the body's own meshes draw with"""
    m = np.zeros((h, w), bool)
    for o in glob.glob(folder + "/*.obj"):
        if "_wheels_" in o: continue                                       # wheels wear wheel.png
        t, f = [], []
        for l in open(o, errors="ignore"):
            if l.startswith("vt "): q = l.split(); t.append((float(q[1]), float(q[2])))
            elif l.startswith("f "):
                q = [x.split("/") for x in l.split()[1:4]]
                if all(len(x) > 1 and x[1] for x in q): f.append([int(x[1]) - 1 for x in q])
        if not f: continue
        c = np.array(t)[np.array(f)]
        for k in ((1/3, 1/3, 1/3), (.6, .2, .2), (.2, .6, .2), (.2, .2, .6), (.45, .45, .1), (.45, .1, .45), (.1, .45, .45)):
            p = (c * np.array(k)[None, :, None]).sum(1)
            m[np.clip(((1 - p[:, 1] % 1) * h).astype(int), 0, h - 1), np.clip((p[:, 0] % 1 * w).astype(int), 0, w - 1)] = True
    return m


def main():
    want = 0
    if "--sets" in sys.argv: i = sys.argv.index("--sets"); want = int(sys.argv[i + 1]); del sys.argv[i:i + 2]
    if len(sys.argv) < 3: print(__doc__); print("CAR HD BAD: no folder given"); return 1
    A = sys.argv[1].rstrip("/\\") + "/Assets/PSXRacing/"; src = {}; bad = []; n = masks = 0; worst = (0., "-"); cover = {}
    for d in sys.argv[2:]:
        got = glob.glob(d.rstrip("/\\") + "/*.png")
        if not got: bad.append(f"no pictures in {d}")
        for p in got: src[re.sub(r"_hd(?=(_normal|_orm)?\.png$)", "", os.path.basename(p))[:-4]] = p
    for k, p in sorted(src.items()):
        if re.search(r"_(normal|orm|lightmask)$", k): continue
        if k.endswith("_matmask"):
            q = A + "Resources/CarMatMask/" + k + ".png"
            if not os.path.exists(q): continue
            g = np.asarray(Image.open(q).convert("RGBA")).astype(float); h = np.asarray(Image.open(p).convert("RGBA")).astype(float)
            y, x = h.shape[0] // g.shape[0], h.shape[1] // g.shape[1]; masks += 1
            off = (np.abs(h.reshape(g.shape[0], y, g.shape[1], x, 4) - g[:, None, :, None, :]).max(4).min((1, 3)) > 24).mean() * 100
            if off > MASK_LIMIT: bad.append(f"{k}: {off:.0f} % of the paint mask is another drawing")
            continue
        body, _, sheet = k.partition("__"); small = f"{A}Art/Car/Models/{body}/textures/{sheet}.png"
        if not os.path.exists(small): bad.append(f"{k}: the game has no such sheet"); continue
        for e in ("_normal", "_orm"):
            if k + e not in src: bad.append(f"{k}: no {e[1:]} map")
        g, h = small_and_shrunk(small, p); n += 1
        key = (body, g.shape[:2]); cover.setdefault(key, None)
        if cover[key] is None: cover[key] = drawn(f"{A}Art/Car/Models/{body}", g.shape[1], g.shape[0])
        d = float(np.abs(g - h).mean(2)[cover[key]].mean()); worst = max(worst, (d, k))
        if d > LIMIT: bad.append(f"{k}: belongs to another delivery (difference {d:.1f}, at most {LIMIT} for its own)")
    if want and n != want: bad.append(f"{n} colour sheets, not {want}")
    for b in bad: print("BAD  " + b)
    print(f"CAR HD {'BAD' if bad else 'OK'}: {n} colour sheets and {masks} paint masks compared, {len(bad)} faults; largest difference {worst[0]:.2f} ({worst[1]})")
    return 1 if bad else 0


if __name__ == "__main__": sys.exit(main())

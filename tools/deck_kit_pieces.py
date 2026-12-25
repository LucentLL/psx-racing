"""DECK KIT, the pieces (decks2-1224): a tube fixture (lit and dead), a wheel stop, a drain riser, a steel door, a red EXIT sign and an
extinguisher cabinet for the parking decks, in the format Editor/DeckKitImport.cs reads (that of tools/city/bldg_kit_convert.py).

The shapes are this file's own, a few dozen triangles each; their surfaces are straight-on pictures of the owner's bought underground
garage (paid content: the stage stays outside this public repository). Left out of the pack: its green exit lights, the green push-bar
label (the door is seen from its handle side), its misspelt fire alarm. The EXIT sign is drawn here: red letters, 1999, American.

  py -3 tools/deck_kit_pieces.py <dump folder: v/t/g/f text files of the pack's models> <the pack's Textures folder> <stage folder>
"""
import glob, json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
DUMP, TEX, OUT = sys.argv[1:4]
os.makedirs(OUT, exist_ok=True)


def load(n):
    V, U, F = [], [], []
    for l in open(os.path.join(DUMP, n + ".txt")):
        p = l.split()
        if p[0] == "v": V.append([float(x) for x in p[1:4]])
        elif p[0] == "t": U.append([float(x) for x in p[1:3]])
        elif p[0] == "f": F.append([int(x.split("/")[0]) - 1 for x in p[1:4]])
    return np.array(V), np.array(U), F


def ortho(n, px, right, up, toward, box=None):
    """The model seen along -toward, `right` to the right: axes as signed numbers, 1 = x, 2 = y, 3 = z."""
    V, U, F = load(n)
    c = [f for f in sorted(glob.glob(os.path.join(TEX, n, "*.png"))) if "basecolor" in f.lower()][0]
    tx = np.asarray(Image.open(c).convert("RGB").resize((2048, 2048), Image.LANCZOS)).astype(float)
    ao = [f for f in glob.glob(os.path.join(TEX, n, "*_AO.png"))]
    if ao:
        tx *= (np.asarray(Image.open(ao[0]).convert("L").resize((2048, 2048), Image.LANCZOS)).astype(float) / 255)[..., None] ** 0.45
    ax = lambda k: np.sign(k) * V[:, abs(k) - 1]
    X, Y, Z = ax(right), ax(up), ax(toward)
    x0, x1, y0, y1 = box or (X.min(), X.max(), Y.min(), Y.max())
    s = px * 2; W, H = int(round((x1 - x0) * s)), int(round((y1 - y0) * s))
    im = np.zeros((H, W, 3)); zb = np.full((H, W), -1e9)
    for t in F:
        x = (X[t] - x0) * s; y = (y1 - Y[t]) * s; d = Z[t]
        a0, a1 = int(max(0, x.min())), int(min(W - 1, x.max())); b0, b1 = int(max(0, y.min())), int(min(H - 1, y.max()))
        if a1 < a0 or b1 < b0: continue
        A = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0])
        if abs(A) < 1e-9: continue
        gx, gy = np.meshgrid(np.arange(a0, a1 + 1) + .5, np.arange(b0, b1 + 1) + .5)
        w1 = ((gx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (gy - y[0])) / A; w2 = ((x[1] - x[0]) * (gy - y[0]) - (gx - x[0]) * (y[1] - y[0])) / A; w0 = 1 - w1 - w2
        m = (w0 >= -.002) & (w1 >= -.002) & (w2 >= -.002); dd = w0 * d[0] + w1 * d[1] + w2 * d[2]; zz = zb[b0:b1 + 1, a0:a1 + 1]; m &= dd > zz
        if not m.any(): continue
        uv = U[t]; u = w0 * uv[0, 0] + w1 * uv[1, 0] + w2 * uv[2, 0]; v = w0 * uv[0, 1] + w1 * uv[1, 1] + w2 * uv[2, 1]
        cc = tx[((1 - v % 1) * 2047).astype(int), ((u % 1) * 2047).astype(int)]
        im[b0:b1 + 1, a0:a1 + 1][m] = cc[m]; zz[m] = dd[m]
    hole = zb < -1e8
    if hole.any() and not hole.all(): im[hole] = im[~hole].mean(0)
    return Image.fromarray(im.clip(0, 255).astype(np.uint8)).resize((W // 2, H // 2), Image.LANCZOS)


N = 1024; PAD = 8
atlas = Image.new("RGB", (N, N), (90, 90, 90)); cell = {}


def put(name, im, x, y):
    a = np.asarray(im); a = np.pad(a, ((PAD, PAD), (PAD, PAD), (0, 0)), mode="edge")
    atlas.paste(Image.fromarray(a), (x, y)); cell[name] = (x + PAD, y + PAD, im.width, im.height)


# seen from the handle side (+z): the viewer's right is -x
put("door", ortho("Door_01", 238, -1, 2, 3), 0, 0)
put("cab", ortho("Extinguisher_Box", 300, 1, 2, -3, (-0.295, 0.355, 0.985, 1.844)), 300, 0)
put("lens", ortho("Ceiling_Light", 460, 1, 2, -3), 300, 292)
put("casing", ortho("Ceiling_Light", 460, 1, 2, 3), 300, 384)
put("stop", ortho("Wheel_Stooper_01", 520, 3, 1, 2), 0, 530)
put("pipe", ortho("Pipe_02_3m_01", 330, 1, 2, 3), 0, 650)
back = ortho("Extinguisher_Box", 300, -1, 2, 3, (-0.355, 0.295, 0.985, 1.844)); put("red", back.crop((8, 8, 72, 250)), 520, 0)
d = ortho("Door_01", 238, -1, 2, 3); put("steel", d.crop((6, 12, 12, 480)).resize((64, 64), Image.LANCZOS), 620, 180)
# the EXIT sign: a dark stencil face, its letters lit red from behind (PSX/PropEmit glows by the picture's brightness)
im = Image.new("RGB", (330, 200), (70, 70, 70)); g = ImageDraw.Draw(im); g.rectangle((8, 8, 321, 191), fill=(12, 12, 13))
f = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 122); b = g.textbbox((0, 0), "EXIT", font=f)
g.text((165 - (b[0] + b[2]) / 2, 100 - (b[1] + b[3]) / 2), "EXIT", font=f, fill=(255, 130, 110)); put("exit", im.resize((165, 100), Image.LANCZOS), 620, 0)
atlas.save(os.path.join(OUT, "bk_deck.png"))
print("cells", {k: v for k, v in cell.items()})


class Mesh:
    def __init__(self): self.P, self.N, self.U, self.G = [], [], [], {}

    def quad(self, mat, p, n, c, uv=(0, 0, 1, 1), order=(0, 1, 2, 3)):
        """p: four corners, bottom left, bottom right, top right, top left as SEEN; uv: the part of the cell (left, top, right, bottom)."""
        x, y, w, h = cell[c]; b = len(self.P); n = np.array(n, float); n /= np.linalg.norm(n)
        l, t, r, o = uv
        q = [(l, o), (r, o), (r, t), (l, t)]
        for k in range(4):
            self.P.append(p[k]); self.N.append(n); u = q[order[k]]
            self.U.append(((x + u[0] * w) / N, 1 - (y + u[1] * h) / N))
        P = np.array(p, float)
        # (Unity: a triangle's front is the side its normal, (b - a) x (c - a), points to)
        a = np.cross(P[1] - P[0], P[2] - P[0]).dot(n) > 0
        self.G.setdefault(mat, []).extend([b, b + 1, b + 2, b, b + 2, b + 3] if a else [b, b + 2, b + 1, b, b + 3, b + 2])

    def box(self, mat, x0, x1, y0, y1, z0, z1, c, faces="xXyYzZ", front=None, fuv=(0, 0, 1, 1), uv=(0, 0, 1, 1)):
        """Z = the front (+z), seen with +x to the LEFT."""
        F = {"Z": ([(x1, y0, z1), (x0, y0, z1), (x0, y1, z1), (x1, y1, z1)], (0, 0, 1)), "z": ([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1)),
             "X": ([(x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0)], (1, 0, 0)), "x": ([(x0, y0, z1), (x0, y0, z0), (x0, y1, z0), (x0, y1, z1)], (-1, 0, 0)),
             "Y": ([(x1, y1, z1), (x0, y1, z1), (x0, y1, z0), (x1, y1, z0)], (0, 1, 0)), "y": ([(x0, y0, z1), (x1, y0, z1), (x1, y0, z0), (x0, y0, z0)], (0, -1, 0))}
        for k in faces: self.quad(mat, F[k][0], F[k][1], front if k == "Z" and front else c, fuv if k == "Z" and front else uv)


def save(name, lods):
    blob = bytearray(); L = []
    for m in lods:
        P = np.array(m.P, "<f4"); rec = dict(verts=len(P), at=len(blob), subs=[])
        blob += P.tobytes() + np.array(m.N, "<f4").tobytes() + np.array(m.U, "<f4").tobytes() + np.tile(np.array([128, 128, 128, 0], np.uint8), (len(P), 1)).tobytes()
        for k in sorted(m.G):
            ix = np.array(m.G[k], "<i4"); rec["subs"].append(dict(mat=k, at=len(blob), n=len(ix))); blob += ix.tobytes()
        L.append(rec)
    keys = sorted({s["mat"] for l in L for s in l["subs"]})
    json.dump(dict(name=name, lods=L, mats=[dict(key=k, tex="bk_deck", wrap="clamp", mask=False, emit=k.startswith("EMIT_")) for k in keys], boxes=[]), open(os.path.join(OUT, name + ".kit.json"), "w"))
    open(os.path.join(OUT, name + ".kit.bin"), "wb").write(bytes(blob))
    print("KIT", name, [sum(s["n"] for s in l["subs"]) // 3 for l in L], keys)


M, E = "bk_deck", "EMIT_bk_deck"


def light(em, lod):
    """Hangs from y = 0, 1.21 m along x: a steel case and under it a milky cover with bevelled edges."""
    m = Mesh(); a, w = 0.603, 0.076; mat = E if em else M
    if lod < 2: m.box(M, -a, a, -0.045, 0.0, -w, w, "casing", "xXzZ")
    y0, y1 = -0.045 if lod < 2 else 0.0, -0.092
    b = 0.022 if lod == 0 else 0.0
    m.quad(mat, [(-a + b, y1, w - b), (a - b, y1, w - b), (a - b, y1, -w + b), (-a + b, y1, -w + b)], (0, -1, 0), "lens", (0.02, 0.15, 0.98, 0.85))
    for s in (1, -1):
        m.quad(mat, [(a * s, y0, w * s), (-a * s, y0, w * s), (-(a - b) * s, y1, (w - b) * s), ((a - b) * s, y1, (w - b) * s)], (0, -b, 0.047 * s), "lens", (0, 0.02, 1, 0.16))
        m.quad(mat, [(a * s, y0, -w * s), (a * s, y0, w * s), ((a - b) * s, y1, (w - b) * s), ((a - b) * s, y1, -(w - b) * s)], (0.047 * s, -b, 0), "lens", (0, 0.02, 0.12, 0.98))
    return m


def stop(lod):
    """1.80 m along x, 17 cm deep, 10 cm high, bevelled as the pack's."""
    m = Mesh(); a, w, h, k = 0.902, 0.086, 0.096, 0.040; t = 0.30
    m.quad(M, [(a - k, h, w - k), (-a + k, h, w - k), (-a + k, h, -w + k), (a - k, h, -w + k)], (0, 1, 0), "stop", (0.03, t, 0.97, 1 - t))
    for s in (1, -1):
        m.quad(M, [(a * s, 0.0, w * s), (-a * s, 0.0, w * s), (-(a - k) * s, h, (w - k) * s), ((a - k) * s, h, (w - k) * s)], (0, k, h * s), "stop", (0, 1 - t, 1, 1))
        if lod < 2: m.quad(M, [(a * s, 0.0, -w * s), (a * s, 0.0, w * s), ((a - k) * s, h, (w - k) * s), ((a - k) * s, h, -(w - k) * s)], (h * s, k, 0), "stop", (0, 0, 0.03, 1))
    return m


def riser(lod):
    """A cast pipe, 11 cm, floor to ceiling, on two straps."""
    m = Mesh(); r, H = 0.055, 2.72; n = (10, 6, 4)[lod]
    for i in range(n):
        a0, a1 = 2 * np.pi * i / n, 2 * np.pi * (i + 1) / n; q = 0.5 * (a0 + a1)
        c0, s0, c1, s1 = np.cos(a0) * r, np.sin(a0) * r, np.cos(a1) * r, np.sin(a1) * r
        v0, v1 = i / n, (i + 1) / n
        x, y, w, h = cell["pipe"]; b = len(m.P)
        for (px, py, pz), (u, v), nn in (((c0, 0, s0), (0, v0), a0), ((c1, 0, s1), (0, v1), a1), ((c1, H, s1), (1, v1), a1), ((c0, H, s0), (1, v0), a0)):
            m.P.append((px, py, pz)); m.N.append(np.array((np.cos(nn), 0, np.sin(nn)))); m.U.append(((x + u * w) / N, 1 - (y + v * h) / N))
        P = np.array(m.P[b:b + 4]); o = np.cross(P[1] - P[0], P[2] - P[0]).dot((np.cos(q), 0, np.sin(q))) > 0
        m.G.setdefault(M, []).extend([b, b + 1, b + 2, b, b + 2, b + 3] if o else [b, b + 2, b + 1, b, b + 3, b + 2])
    if lod == 0:
        for y in (0.55, 2.05): m.box(M, -0.085, 0.085, y, y + 0.05, -0.10, 0.062, "steel", "xXyYZ")
        m.box(M, -0.075, 0.075, 1.30, 1.42, -0.072, 0.072, "steel")   # (the joint's collar)
    return m


def door(lod):
    m = Mesh(); w, H = 0.568, 2.112; x0, y0, cw, ch = cell["door"]
    fr, z1, z0 = 0.066, 0.055, 0.022; u = fr / (2 * w); v = 0.062 / H
    if lod == 2: m.box(M, -w, w, 0, H, 0.0, z1, "steel", "xXYZ", front="door"); return m
    m.quad(M, [(w - fr, 0, z0), (-w + fr, 0, z0), (-w + fr, H - 0.062, z0), (w - fr, H - 0.062, z0)], (0, 0, 1), "door", (u, v, 1 - u, 1))
    m.box(M, w - fr, w, 0, H, 0, z1, "steel", "xXYZ", front="door", fuv=(0, 0, u, 1)); m.box(M, -w, -w + fr, 0, H, 0, z1, "steel", "xXYZ", front="door", fuv=(1 - u, 0, 1, 1))
    m.box(M, -w + fr, w - fr, H - 0.062, H, 0, z1, "steel", "yYZ", front="door", fuv=(u, 0, 1 - u, v))
    if lod == 0:
        # the handle: a bar off the leaf on two feet (the picture has it at 0.80 of the width from the hinges)
        hx = -0.37
        m.box(M, hx - 0.011, hx + 0.011, 0.98, 1.30, 0.075, 0.097, "steel")
        for y in (0.985, 1.275): m.box(M, hx - 0.011, hx + 0.011, y, y + 0.022, z0, 0.075, "steel", "xXyY")
    return m


def sign(lod):
    m = Mesh(); m.box(M, -0.17, 0.17, 0, 0.21, 0, 0.06, "steel", "xXyY" if lod < 2 else "xX")
    m.box(E, -0.17, 0.17, 0, 0.21, 0, 0.0601, "steel", "Z", front="exit"); return m


def cabinet(lod):
    m = Mesh(); m.box(M, -0.325, 0.325, 0, 0.859, 0, 0.17, "red", "xXyYZ" if lod < 2 else "xXYZ", front="cab"); return m


save("deck_light", [light(True, l) for l in range(3)])
save("deck_light_dead", [light(False, l) for l in range(3)])
save("deck_stop", [stop(l) for l in range(3)])
save("deck_riser", [riser(l) for l in range(3)])
save("deck_door", [door(l) for l in range(3)])
save("deck_exit", [sign(l) for l in range(3)])
save("deck_cabinet", [cabinet(l) for l in range(3)])

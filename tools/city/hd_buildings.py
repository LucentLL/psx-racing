"""HDBLDG (12-21): stage Codex's Carolina_Fidelity_R2 Charlotte building textures for the PC's HD tier.

The kit is a CANDIDATE set (the owner's art; never committed). This picks the sets that passed a look at each
one, corrects what an eye found wrong, and writes them under the names the importer binds by
(Editor/TextureHDTool.cs: <game texture's basename>_overhaul1_hd[_normal|_rough|_ao|_glass|_night].png).

  py tools/city/hd_buildings.py --kit <extracted kit> --out <stage folder> [--night <atlas night png>]

TAKEN, and what is changed on the way (every number is a mean in linear light, measured on the shipped files):
  city_facade_c03 c04 c08 c09 c10 c11 c12 c14 c15   the wall only (outside the window openings and their trim) is
        graded: Codex matched each WHOLE column to the old one, but its windows are darker than the old photographs',
        so its walls came out brighter - red brick at 0.19-0.23 beside the owner's own pack brick at 0.14 (house walls).
  city_house_detail    siding and trim graded to the sheet the house colours were tuned on; the three sashes and the
        half-glass door had a DIFFERENT picture in every pane (a lamp, a plant, a curtain, twelve rooms to a window):
        replaced by the kit's own whole sashes (carolina_sash) and doors (carolina_entry, its paint made neutral for
        the per-house door colour), and the night mask cut again from their panes. 2048 (640 px a metre).
  city_house_shingle, city_roof_tiles    graded to one tone (near and far roofs), 2048 / 1024.
  city_facade_house    the far houses: graded to the near siding.
  city_facade_parts    as delivered.
  concrete_pt_2_city   the two patches painted out (an 8 m repeat drew them as a grid over every flat roof).

NOT TAKEN: see tools/city/hd_buildings.md's table in the hand-back (c05 c06 c13, city_shops, city_storefront*,
city_house_garage, city_facade_brick, the 13 variants).
"""
import argparse, os, shutil, sys
import numpy as np
from PIL import Image, ImageFilter
Image.MAX_IMAGE_PIXELS = None
LUM = np.array([.2126, .7152, .0722], dtype=np.float32)
S = "_overhaul1_hd"


def lin(a):
    a = np.asarray(a, dtype=np.float32) / 255.0
    return np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)


def srgb(l):
    l = np.clip(l, 0, 1)
    return (np.where(l <= 0.0031308, l * 12.92, 1.055 * np.power(l, 1 / 2.4) - 0.055) * 255 + 0.5).astype(np.uint8)


def rgb(p):
    return Image.open(p).convert("RGB")


def grey(p):
    return Image.open(p).convert("L")


def soften(mask, grow, blur):
    """mask (bool) grown by `grow` px and feathered by `blur`: 0 far from it, 1 in it."""
    im = Image.fromarray((mask * 255).astype(np.uint8))
    # (MaxFilter by steps: a 41 px one on 2 MP takes seconds)
    left = grow
    while left > 0:
        s = min(left, 4); im = im.filter(ImageFilter.MaxFilter(2 * s + 1)); left -= s
    if blur: im = im.filter(ImageFilter.GaussianBlur(blur))
    return np.asarray(im, dtype=np.float32) / 255.0


def small_normal(im, size):
    n = np.asarray(im.resize(size, Image.BOX if size[0] < im.width else Image.BICUBIC), dtype=np.float32) / 127.5 - 1.0
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4)
    return ((n + 1.0) * 127.5 + 0.5).clip(0, 255).astype(np.uint8)


# ---- the wall of each facade column: its luminance, and how much of its colour to keep (1 = all) ----
WALL = {3: (0.30, 1.0), 4: (0.125, 1.0), 8: (0.155, 1.0), 9: (0.36, 0.85), 10: (0.19, 1.0), 11: (0.185, 1.0),
        12: (0.16, 1.0), 14: (0.265, 0.85), 15: (0.42, 1.0)}
TRIM = {15: 12}   # how far past an opening its sill and lintel reach (px); 44 but where the openings stand closer


def facade(kit, out, c):
    k = f"city_facade_c{c:02d}{S}"; d = f"{kit}/HD/Charlotte/"
    col = lin(rgb(d + k + ".png")); glass = np.asarray(grey(d + k + "_glass.png")) > 127
    open_ = soften(glass, 8, 2)            # the opening and its frame: kept
    trim = soften(glass, TRIM.get(c, 44), 3)   # sill, lintel: half graded
    far = trim < 0.02
    m = col[far].mean(0); L = float(m @ LUM)
    want, keep = WALL[c]
    g = want / L
    grey_ = (col @ LUM)[..., None]
    wall = (grey_ + (col - grey_) * keep) * g
    half = col * (0.5 + 0.5 * g) if g < 1 else col
    # brick between the trim's edge and the wall takes the wall's grade: only the pale trim is held back
    pale = np.clip((col.min(2) - 0.42) / 0.12, 0, 1)[..., None] * trim[..., None]
    o = wall * (1 - pale) + half * pale
    o = o * (1 - open_[..., None]) + col * open_[..., None]
    Image.fromarray(srgb(o)).save(out + "/" + k + ".png")
    for s in ("_normal", "_rough", "_ao", "_glass"): shutil.copyfile(d + k + s + ".png", out + "/" + k + s + ".png")
    n = o[far].mean(0)
    print(f"  c{c:02d}: wall L {L:.3f} -> {float(n @ LUM):.3f}  lin {np.round(n, 3)}", flush=True)


def plain(kit, out, src, key, want=None, size=None):
    """A whole set, resized and its mean luminance set."""
    a = rgb(f"{src}/{key}{S}.png"); n = rgb(f"{src}/{key}{S}_normal.png"); r = grey(f"{src}/{key}{S}_rough.png"); o = grey(f"{src}/{key}{S}_ao.png")
    if size and a.width > size[0]:
        l = np.stack([np.asarray(Image.fromarray(lin(a)[..., i]).resize(size, Image.BOX)) for i in range(3)], 2)
        n = Image.fromarray(small_normal(n, size)); r = r.resize(size, Image.BOX); o = o.resize(size, Image.BOX)
    else: l = lin(a)
    L = float((l @ LUM).mean())
    if want: l = l * (want / L)
    Image.fromarray(srgb(l)).save(f"{out}/{key}{S}.png"); n.save(f"{out}/{key}{S}_normal.png"); r.save(f"{out}/{key}{S}_rough.png"); o.save(f"{out}/{key}{S}_ao.png")
    print(f"  {key}: {a.size} -> {l.shape[1]}x{l.shape[0]}, L {L:.3f} -> {float((l @ LUM).mean()):.3f}", flush=True)


def flat_roof(kit, out):
    """The flat roof with its two membrane patches covered by the sheet beside them (all four maps, feathered)."""
    key = "concrete_pt_2_city"; d = f"{kit}/HD/Charlotte/{key}{S}"
    # x0 y0 x1 y1 of each patch in the 1024 sheet, and where the cover comes from (dx, dy)
    P = [((60, 300, 500, 430), (430, 330)), ((750, 740, 860, 850), (-420, -140))]
    for s in ("", "_normal", "_rough", "_ao"):
        a = np.asarray(Image.open(d + s + ".png").convert("L" if s in ("_rough", "_ao") else "RGB"), dtype=np.float32)
        h, w = a.shape[:2]; o = a.copy()
        for (x0, y0, x1, y1), (dx, dy) in P:
            m = np.zeros((h, w), dtype=np.uint8); m[y0:y1, x0:x1] = 255
            k = np.asarray(Image.fromarray(m).filter(ImageFilter.GaussianBlur(14)), dtype=np.float32) / 255.0
            k = np.clip(k * 1.6 - 0.1, 0, 1)
            if a.ndim == 3: k = k[..., None]
            o = o * (1 - k) + np.roll(a, (-dy, -dx), (0, 1)) * k
        Image.fromarray(o.clip(0, 255).astype(np.uint8)).save(f"{out}/{key}{S}{s}.png")
    print("  concrete_pt_2_city: patches covered", flush=True)


# ---- the house detail sheet (CityMeshes.SmallBldg2.cs: Sb2SidV0.., Sb2CellU0..) ----
N = 2048
# whole sashes in the kit's 1256 px sheet (x0 y0 x1 y1), and doors in its 1776 x 888 sheet
SASH = {0: (12, 12, 408, 616), 1: (432, 12, 828, 616), 2: (850, 641, 1247, 1246)}
DOOR = {3: (1343, 10, 1766, 882), 4: (900, 10, 1327, 882)}


def detail(kit, out):
    key = "city_house_detail"; d = f"{kit}/HD/SmallBldg2/{key}{S}"; mo = f"{kit}/HD/ModelOnly/"
    a = rgb(d + ".png")
    l = np.stack([np.asarray(Image.fromarray(lin(a)[..., i]).resize((N, N), Image.BOX)) for i in range(3)], 2).copy()
    n = small_normal(rgb(d + "_normal.png"), (N, N)).copy()
    r = np.asarray(grey(d + "_rough.png").resize((N, N), Image.BOX)).copy(); o = np.asarray(grey(d + "_ao.png").resize((N, N), Image.BOX)).copy()
    half = N // 2
    L0 = float((l[:half] @ LUM).mean()); l[:half] *= 0.577 / L0                       # siding: the house tints' sheet
    tr = slice(int(N * .5), int(N * .58)); L1 = float((l[tr] @ LUM).mean()); l[tr] *= 0.80 / L1
    night = np.zeros((N, N), dtype=np.uint8)
    sh = {s: Image.open(mo + "carolina_sash" + S + s + ".png").convert("L" if s in ("_rough", "_ao", "_pane") else "RGB") for s in ("", "_normal", "_rough", "_ao", "_pane")}
    en = {s: Image.open(mo + "carolina_entry" + S + s + ".png").convert("L" if s in ("_rough", "_ao", "_pane", "_metal") else "RGB") for s in ("", "_normal", "_rough", "_ao", "_pane", "_metal")}

    def cell(k):
        """The cell's UV rectangle in pixels: x0, y0, x1, y1 (Sb2CellU0/U1, Sb2CellV0/V1)."""
        return int((k * 204 + 6) / 1024 * N), int(round((1 - 425 / 1024) * N)), int(((k + 1) * 204 - 6) / 1024 * N), int(round((1 - 5 / 1024) * N))

    def put(dst, x0, y0, x1, y1, px, bleed=11):
        dst[y0:y1, x0:x1] = px
        for i in range(1, bleed):                                                    # mips: the edge runs on past the cell
            dst[y0:y1, x0 - i] = dst[y0:y1, x0]; dst[y0:y1, min(N - 1, x1 - 1 + i)] = dst[y0:y1, x1 - 1]
        for i in range(1, bleed):
            dst[y0 - i, x0 - bleed + 1:x1 + bleed - 1] = dst[y0, x0 - bleed + 1:x1 + bleed - 1]
            if y1 - 1 + i < N: dst[y1 - 1 + i, x0 - bleed + 1:x1 + bleed - 1] = dst[y1 - 1, x0 - bleed + 1:x1 + bleed - 1]

    for k in (0, 1, 2, 3, 4):
        x0, y0, x1, y1 = cell(k); size = (x1 - x0, y1 - y0)
        src, box = (sh, SASH[k]) if k < 3 else (en, DOOR[k])
        c = lin(src[""].crop(box).resize(size, Image.LANCZOS))
        pane = np.asarray(src["_pane"].crop(box).resize(size, Image.BILINEAR), dtype=np.float32) / 255.0
        paint = 1 - pane
        if k < 3:
            # the painted wood up to a white sash (the photographed paint reads grey beside the trim), the glass as it is
            wood = pane < 0.02; Lp = float((c[wood] @ LUM).mean()); g = 0.70 / Lp
            c = c * (1 + (g - 1) * paint[..., None]); c = np.minimum(c, 0.90)
        else:
            # the door's own colour comes from the house (vertex colour): its paint neutral here, relief and wear kept
            metal = np.asarray(src["_metal"].crop(box).resize(size, Image.BILINEAR), dtype=np.float32) / 255.0
            wood = (pane < 0.02) & (metal < 0.02); lum = c @ LUM; Lp = float(np.median(lum[wood]))
            if k == 3:                                     # (its mask also takes a strip of the cream paint: brass is darker, or far yellower)
                sat = 1 - c.min(2) / np.maximum(c.max(2), 1e-3)
                metal = metal * ((lum < 0.55 * Lp) | (sat > 0.62))
            rel = np.clip(lum / Lp, 0.25, 1.35) ** (0.8 if k == 3 else 0.6)
            neutral = rel[..., None] * np.array([0.72, 0.71, 0.68], dtype=np.float32)
            w = (paint * (1 - metal))[..., None]
            c = np.minimum(neutral, 0.92) * w + c * (1 - w)
        put(l, x0, y0, x1, y1, c)
        put(n, x0, y0, x1, y1, small_normal(src["_normal"].crop(box), size))
        put(r, x0, y0, x1, y1, np.asarray(src["_rough"].crop(box).resize(size, Image.BILINEAR)))
        put(o, x0, y0, x1, y1, np.asarray(src["_ao"].crop(box).resize(size, Image.BILINEAR)))
        night[y0:y1, x0:x1] = (pane > 0.5) * 255
    Image.fromarray(srgb(l)).save(f"{out}/{key}{S}.png"); Image.fromarray(n).save(f"{out}/{key}{S}_normal.png")
    Image.fromarray(r).save(f"{out}/{key}{S}_rough.png"); Image.fromarray(o).save(f"{out}/{key}{S}_ao.png")
    # the lit windows (R = A = glass, G = 134 as the Classic mask: the shader keys a window by its world cell), 1024
    m = np.asarray(Image.fromarray(night).resize((N // 2, N // 2), Image.NEAREST))
    q = np.zeros((N // 2, N // 2, 4), dtype=np.uint8); q[..., 0] = m; q[..., 3] = m; q[..., 1] = 134
    Image.fromarray(q, "RGBA").save(f"{out}/{key}{S}_night.png")
    print(f"  city_house_detail: siding L {L0:.3f} -> 0.577, trim {L1:.3f} -> 0.80, whole sashes and doors, night mask {(m > 0).mean():.3f} glass", flush=True)


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--kit", required=True); ap.add_argument("--out", required=True); ap.add_argument("--only", default="")
    a = ap.parse_args(); os.makedirs(a.out, exist_ok=True)
    only = set(x for x in a.only.split(",") if x)
    def want(k): return not only or k in only
    if want("detail"): detail(a.kit, a.out)
    if want("roofs"):
        plain(a.kit, a.out, a.kit + "/HD/SmallBldg2", "city_house_shingle", 0.150, (2048, 2048))
        plain(a.kit, a.out, a.kit + "/HD/Charlotte", "city_roof_tiles", 0.150)
        flat_roof(a.kit, a.out)
    if want("house"): plain(a.kit, a.out, a.kit + "/HD/Charlotte", "city_facade_house", None)
    if want("parts"): plain(a.kit, a.out, a.kit + "/HD/Charlotte", "city_facade_parts", None)
    if want("cols"):
        for c in WALL: facade(a.kit, a.out, c)
    print("staged to", a.out)


if __name__ == "__main__": main()

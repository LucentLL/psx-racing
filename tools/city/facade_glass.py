#!/usr/bin/env python3
"""GLASS ONLY (owner, 2026-12-31, slide 2: "Light from inside building tints the air conditioner").

The photographed facade columns (8 - 14) had one box per WINDOW in the night mask, so a lit room painted its frame,
sash and sill as well. This writes city_facade_atlas_night.png at twice the atlas (4096 x 512, one texel per texel of
the Enhanced picture):

  R  the window's opening (what the inset of PSX/Lit reads: as it was)
  G  the window's id, filled out past the opening so that no texel of a pane reads another's
  B  0 (a shopfront elsewhere)
  A  the GLASS alone: PSX/Lit's facades take a lit window's cover from here

The panes below were read off Core_cityatlas.png by eye, in its own texels: x0, y0, x1, y1 from the column's top left.
Columns 3 - 6 and 15 were laid out as glass from the start; 0 - 2 cut their panes in the shader; 7 is no facade.

  py tools/city/facade_glass.py [--sheet out.jpg]
"""
import os, sys
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PSXRacing")
NIGHT = os.path.join(ROOT, "Art", "City", "Facade", "city_facade_atlas_night.png")
PIC = os.path.join(ROOT, "EnhancedSrc", "TexEnhanced", "City", "Facade", "Core_cityatlas.png")
W, H = 256, 512                                             # a column


def hung(x0, x1, y0, y1, y2, y3, lx0=None, lx1=None):
    """A sash window: the upper pane y0 - y1, the lower y2 - y3."""
    return [(x0, y0, x1, y1), (x0 if lx0 is None else lx0, y2, x1 if lx1 is None else lx1, y3)]


def cross(xs, *ys):
    """Panes = every x range with every y range."""
    return [(a, c, b, d) for a, b in xs for y in ys for c, d in y]


def twice(panes):
    return panes + [(a, b + 256, c, d + 256) for a, b, c, d in panes]


P = {}
# 8: brick flats, white frames, a post and a meeting rail
P[8] = twice(
    cross([(24, 43), (46, 64)], [(21, 43)], [(45, 64)]) + cross([(110, 128), (131, 150)], [(21, 43)], [(45, 64)])
    + cross([(195, 213), (216, 235)], [(21, 43)], [(45, 64)])
    + [(25, 107, 43, 128), (46, 107, 64, 128), (25, 130, 43, 149), (46, 131, 64, 150)]
    + [(110, 107, 128, 129), (131, 107, 150, 129), (110, 131, 128, 150), (131, 131, 150, 139), (131, 141, 150, 150)]
    + cross([(198, 216), (219, 238)], [(107, 129)], [(131, 150)])
    + cross([(24, 43), (46, 64)], [(192, 215)], [(217, 236)]) + cross([(110, 128), (131, 150)], [(192, 215)], [(217, 236)])
    + cross([(195, 213), (216, 235)], [(192, 215)], [(217, 236)]))
# 9: pale tile, one tall pane over a vent
P[9] = twice(hung(23, 63, 35, 86, 93, 99) + hung(107, 147, 36, 86, 93, 99) + hung(191, 231, 37, 87, 94, 100)
             + hung(23, 63, 163, 213, 220, 227) + hung(107, 147, 163, 213, 220, 227) + hung(191, 231, 163, 213, 220, 227))
# 10: rough stone, sixteen different windows
P[10] = [
    (12, 19, 45, 37), (12, 40, 28, 90), (31, 40, 45, 90),
    (77, 21, 92, 77), (95, 21, 109, 76), (77, 79, 91, 88), (95, 78, 109, 88),
    (141, 19, 175, 35), (142, 40, 151, 90), (153, 38, 163, 90), (166, 40, 174, 90),
    (206, 19, 239, 35), (207, 40, 215, 90), (218, 38, 228, 90), (231, 40, 239, 89),
    (12, 152, 27, 208), (30, 152, 44, 208), (12, 210, 27, 221), (31, 210, 44, 221),
    (77, 152, 92, 208), (95, 152, 109, 208), (77, 210, 92, 221), (95, 210, 109, 221),
    (141, 149, 175, 166), (142, 170, 156, 219), (160, 168, 174, 219),
    (206, 149, 239, 166), (207, 170, 221, 219), (224, 168, 238, 219),
    (12, 284, 27, 339), (29, 284, 44, 339), (13, 341, 27, 353), (29, 340, 43, 353),
    (77, 283, 92, 339), (95, 283, 109, 339), (77, 341, 92, 353), (95, 340, 109, 353),
    (141, 281, 174, 297), (142, 301, 157, 350), (161, 300, 174, 351),
    (206, 281, 239, 297), (207, 300, 222, 350), (225, 300, 239, 352),
    (12, 414, 27, 428), (29, 414, 44, 428), (12, 431, 27, 485), (29, 430, 43, 485),
    (77, 414, 92, 428), (95, 414, 109, 428), (77, 432, 92, 485), (95, 431, 109, 485),
    (141, 414, 174, 435), (142, 441, 155, 482), (160, 438, 174, 483),
    (207, 413, 221, 469), (224, 413, 238, 469), (207, 471, 221, 483), (224, 471, 238, 483)]
# 11: grey block, six narrow windows a storey
P[11] = (
    hung(17, 33, 30, 63, 67, 97) + hung(60, 77, 30, 63, 67, 97) + hung(103, 120, 31, 63, 67, 99) + hung(143, 153, 30, 63, 67, 96)
    + [(179, 30, 196, 49), (179, 51, 196, 63), (179, 67, 196, 85), (179, 88, 196, 99)] + hung(224, 240, 32, 66, 70, 101)
    + hung(17, 33, 158, 191, 195, 226) + hung(60, 76, 158, 191, 195, 226) + hung(104, 121, 158, 191, 195, 226)
    + hung(143, 153, 158, 191, 195, 222) + hung(180, 196, 159, 191, 195, 226) + hung(224, 240, 157, 190, 194, 224)
    + hung(17, 33, 285, 318, 322, 352) + hung(60, 76, 288, 321, 326, 356) + hung(103, 120, 286, 319, 323, 354)
    + hung(143, 153, 286, 319, 322, 354) + hung(180, 196, 285, 319, 323, 355) + hung(224, 240, 288, 321, 325, 357)
    + hung(17, 33, 414, 447, 451, 482) + hung(60, 76, 414, 447, 451, 482) + hung(104, 120, 414, 447, 451, 482)
    + hung(143, 153, 414, 447, 451, 482) + hung(180, 196, 411, 444, 449, 481) + hung(224, 240, 414, 447, 451, 481))
# 12: red and dark brick, grey sashes
P[12] = twice(
    hung(21, 44, 17, 37, 41, 59) + hung(86, 110, 17, 38, 41, 57) + hung(149, 171, 18, 38, 41, 61) + hung(212, 235, 17, 38, 41, 58)
    + hung(21, 44, 102, 122, 125, 144) + hung(86, 110, 103, 123, 126, 145) + hung(149, 171, 102, 123, 126, 144) + hung(212, 235, 102, 123, 126, 144)
    + hung(21, 44, 188, 208, 211, 228) + hung(86, 110, 188, 208, 211, 230) + hung(149, 171, 188, 208, 211, 231) + hung(212, 235, 188, 208, 211, 230))
# 13: a trading house, four sashes between green columns
P[13] = twice(
    hung(25, 65, 37, 71, 74, 105) + hung(80, 120, 37, 71, 74, 105) + hung(136, 176, 37, 71, 74, 105) + hung(191, 231, 39, 71, 79, 105, 190, 233)
    + hung(25, 65, 164, 198, 201, 233) + hung(80, 120, 165, 198, 201, 232) + hung(136, 176, 165, 198, 201, 233) + hung(191, 231, 165, 199, 205, 233, 190, 232))
# 14: buff brick, double-hung
P[14] = twice(
    hung(17, 49, 35, 61, 65, 92, 16, 50) + hung(80, 112, 36, 62, 66, 92, 79, 113) + hung(143, 175, 36, 62, 66, 92, 142, 176) + hung(211, 243, 36, 62, 66, 91, 211, 243)
    + hung(17, 49, 164, 190, 193, 220, 16, 50) + hung(80, 112, 164, 190, 193, 220, 79, 113) + hung(143, 175, 164, 190, 193, 220, 142, 176) + hung(211, 243, 165, 190, 194, 220, 211, 243))


def fill_ids(g, box):
    """G of the nearest opening for every texel, column by column (a two-pass distance walk along u, then v)."""
    out = np.zeros_like(g)
    for c in range(16):
        s = slice(c * W, (c + 1) * W)
        b, k = box[:, s], g[:, s]
        if not b.any(): continue
        ys, xs = np.nonzero(b)
        # (a bounding edge is enough: only the openings' outlines can be nearest to an outside texel)
        e = np.pad(b, 1)[2:, 1:-1] & np.pad(b, 1)[:-2, 1:-1] & np.pad(b, 1)[1:-1, 2:] & np.pad(b, 1)[1:-1, :-2] & b
        ys, xs = np.nonzero(b & ~e)
        ids = k[ys, xs]
        o = k.copy()
        for y in range(H):
            near = np.abs(ys - y) < 80
            yy, xx, ii = ys[near], xs[near], ids[near]
            if len(yy) == 0: continue
            d = (xx[None, :] - np.arange(W)[:, None]) ** 2 + (yy - y)[None, :] ** 2
            row = ii[d.argmin(1)]
            o[y] = np.where(b[y], k[y], row)
        out[:, s] = o
    return out


def main():
    m = Image.open(NIGHT).convert("RGBA")
    if m.size == (2048, 256): m = m.resize((4096, 512), Image.NEAREST)
    m = np.asarray(m).copy()
    assert m.shape == (512, 4096, 4), "the night mask must be 2048 x 256 or 4096 x 512"
    box = m[..., 0] > 127
    glass = box & (m[..., 3] > 127)
    old = glass.copy()
    for c, panes in P.items():
        g = np.zeros((H, W), bool)
        for x0, y0, x1, y1 in panes: g[y0:y1, x0:x1] = True
        glass[:, c * W:(c + 1) * W] = g
        box[:, c * W:(c + 1) * W] |= g
    ids = fill_ids(m[..., 1], (m[..., 0] > 127))
    out = np.zeros_like(m)
    out[..., 0] = box * 255; out[..., 1] = ids; out[..., 3] = glass * 255
    Image.fromarray(out, "RGBA").save(NIGHT, optimize=True)
    for c in range(16):
        s = slice(c * W, (c + 1) * W)
        print(f"column {c:2d}: lit before {old[:, s].mean() * 100:5.1f} %  glass {glass[:, s].mean() * 100:5.1f} %")
    if "--sheet" in sys.argv:
        pic = np.asarray(Image.open(PIC).convert("RGB")); z = 4; rows = []
        for c in range(8, 15):
            a = pic[:, c * W:(c + 1) * W].repeat(z, 0).repeat(z, 1).copy(); g = glass[:, c * W:(c + 1) * W].repeat(z, 0).repeat(z, 1)
            e = g & ~(np.roll(g, 1, 0) & np.roll(g, -1, 0) & np.roll(g, 1, 1) & np.roll(g, -1, 1))
            a[e] = (255, 0, 255); rows.append(a)
        base = sys.argv[sys.argv.index("--sheet") + 1]
        for c, a in zip(range(8, 15), rows): Image.fromarray(a[:H * z // (2 if c not in (10, 11) else 1)]).save(base.replace(".jpg", f"_{c}.jpg"), quality=90)


if __name__ == "__main__": main()

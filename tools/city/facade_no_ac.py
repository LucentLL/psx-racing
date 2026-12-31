# NO WINDOW AIR CONDITIONERS ON THE CITY'S BIG WALLS (cityfix-1231).
#
#   py tools/city/facade_no_ac.py            (the atlas, its night mask and the Enhanced twin, in place)
#   py tools/city/facade_no_ac.py --sheet D  (also D/no_ac.png: before | after, every column touched)
#
# The owner, 12-31, slide 2: the light of a lit room colors the air conditioner that hangs OUTSIDE its window, and uptown office buildings
# have such windows at all. The units were in the photographs of columns 3, 8, 11, 12 and 14 of the facade atlas, and offices, lofts and
# apartment blocks share those columns. So no column shows one any more: each window with a unit takes the same window of another floor of
# the same photograph. The small old rentals keep theirs: those are modeled pieces (CityMeshes.SmallBldg4.cs, Sb4WinAcs).
#
# Boxes in the Enhanced twin's pixels (a column is 256 x 512; the Classic atlas is half of it), so both tiers and the mask stay one grid.
# Made for a fresh atlas: facade_atlas.py calls it after writing one. No tile is baked from the pictures.
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing"))
ATLAS = os.path.join(ROOT, "Art", "City", "Facade", "city_facade_atlas.png")
NIGHT = os.path.join(ROOT, "Art", "City", "Facade", "city_facade_atlas_night.png")
TWIN = os.path.join(ROOT, "EnhancedSrc", "TexEnhanced", "City", "Facade", "Core_cityatlas.png")

# column: (x0, y0, x1, y1 of what is replaced; dx, dy to where its picture is taken from; is it a window)
SWAPS = {
    3: [(3, 146, 82, 240, 0, 256, True), (88, 146, 167, 240, 0, 256, True), (4, 358, 27, 388, 27, 0, False), (89, 487, 111, 512, 24, 0, False)],
    8: [(102, 16, 158, 72, 0, 171, True), (188, 16, 244, 72, 0, 171, True), (188, 101, 244, 157, 0, 85, True),
        (102, 272, 158, 328, 0, 171, True), (188, 272, 244, 328, 0, 171, True), (188, 357, 244, 413, 0, 85, True)],
    11: [(216, 18, 248, 106, 0, 381, True), (216, 144, 248, 232, 0, 255, True), (216, 272, 248, 360, 0, 127, True),
         (96, 144, 128, 232, 0, 128, True), (52, 272, 84, 360, 0, -128, True), (172, 400, 204, 488, 0, -128, True)],
    12: [(142, 6, 178, 70, 0, 171, True), (142, 262, 178, 326, 0, 171, True)],
    14: [(8, 22, 58, 102, 0, 128, True), (8, 278, 58, 358, 0, 128, True), (200, 150, 252, 230, 0, -128, True), (200, 406, 252, 486, 0, -128, True)],
}


def fit(col, box, dx, dy):
    """The shift near (dx, dy) whose ring round the box looks most like the box's own: the photographs' floors are not whole pixels apart."""
    x0, y0, x1, y1 = box; H, W = col.shape[:2]; best = None
    ring = np.ones((y1 - y0, x1 - x0), bool); r = 4; ring[r:-r, r:-r] = False
    here = col[y0:y1, x0:x1].astype(np.float32)
    for sy in range(dy - 5, dy + 6) if dy else [0]:
        for sx in range(dx - 2, dx + 3):
            if y0 + sy < 0 or y1 + sy > H or x0 + sx < 0 or x1 + sx > W: continue
            d = np.abs(col[y0 + sy:y1 + sy, x0 + sx:x1 + sx].astype(np.float32) - here).mean(2)[ring].mean()
            if best is None or d < best[0]: best = (d, sx, sy)
    return best[1], best[2]


def feather(h, w, n):
    y = np.minimum(np.arange(h), np.arange(h)[::-1]); x = np.minimum(np.arange(w), np.arange(w)[::-1])
    return np.clip((np.minimum(y[:, None], x[None, :]) + 1.0) / n, 0, 1)[..., None]


def run(sheet=None):
    twin = np.asarray(Image.open(TWIN).convert("RGB")).copy(); atlas = np.asarray(Image.open(ATLAS).convert("RGB")).copy()
    night = np.asarray(Image.open(NIGHT).convert("RGBA")).copy(); was = twin.copy()
    assert night.shape[1] == 2048, "facade_atlas.py's own mask (2048 x 256); facade_glass.py runs after this"
    for c, swaps in SWAPS.items():
        T, A, N = twin[:, c * 256:c * 256 + 256], atlas[:, c * 128:c * 128 + 128], night[:, c * 128:c * 128 + 128]
        t0, a0, n0 = T.copy(), A.copy(), N.copy()
        for x0, y0, x1, y1, dx, dy, window in swaps:
            sx, sy = fit(t0, (x0, y0, x1, y1), dx, dy)
            f = feather(y1 - y0, x1 - x0, 3)
            T[y0:y1, x0:x1] = np.round(T[y0:y1, x0:x1] * (1 - f) + t0[y0 + sy:y1 + sy, x0 + sx:x1 + sx] * f)
            bx = (x0 // 2, y0 // 2, (x1 + 1) // 2, (y1 + 1) // 2)
            ax, ay = fit(a0, bx, dx // 2, dy // 2); f = feather(bx[3] - bx[1], bx[2] - bx[0], 2)
            src = np.s_[bx[1] + ay:bx[3] + ay, bx[0] + ax:bx[2] + ax]; dst = np.s_[bx[1]:bx[3], bx[0]:bx[2]]
            A[dst] = np.round(A[dst] * (1 - f) + a0[src] * f)
            if window and c == 3:   # (the one column whose mask follows the panes; the others' are whole windows on one grid)
                m = n0[src].copy(); own = n0[dst]; ids = own[..., 1][own[..., 0] > 127]
                if len(ids): m[..., 1] = np.where(m[..., 0] > 127, np.bincount(ids).argmax(), 0).astype(np.uint8)
                N[dst] = m
    Image.fromarray(twin).save(TWIN, optimize=True); Image.fromarray(atlas).save(ATLAS, optimize=True); Image.fromarray(night, "RGBA").save(NIGHT, optimize=True)
    if sheet:
        ks = list(SWAPS); S = np.zeros((512, len(ks) * 520, 3), np.uint8)
        for i, c in enumerate(ks): S[:, i * 520:i * 520 + 256] = was[:, c * 256:c * 256 + 256]; S[:, i * 520 + 258:i * 520 + 514] = twin[:, c * 256:c * 256 + 256]
        Image.fromarray(S).save(os.path.join(sheet, "no_ac.png"))


if __name__ == "__main__":
    run(sys.argv[sys.argv.index("--sheet") + 1] if "--sheet" in sys.argv else None)

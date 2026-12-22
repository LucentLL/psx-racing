"""SMALL BUILDINGS 2 (PSX_CITY_SMALLBLDG2, 2026-12-21): the house detail atlas.

Code-drawn original art (no pack, no photo): one 1024 x 1024 sheet for the
Charlotte houses' close detail, drawn by CityMeshes.SmallBldg2.cs.

  UV v 0.50 .. 1.00  LAP SIDING, the whole width: 16 laps of 0.10 m ("double 4"
                     vinyl / narrow clapboard) over 1.6 m, 3.2 m across.
                     Repeats in U (texture wrap) and in V (the game lays it in
                     pieces of 1.6 m at most from the house's floor, so a lap
                     never breaks). 320 texels a metre both ways.
  UV v 0.455..0.485  TRIM BOARD, the whole width: painted wood, repeats in U.
                     Casings, corner boards, fascia, sills, gutters (tinted).
  UV v 0.00 .. 0.42  FIVE CELLS, u k*0.2 .. (k+1)*0.2 (not repeating, UV islands):
                     0 double-hung 6-over-6 sash, 1 double-hung 1-over-1,
                     2 craftsman 3-over-1, 3 six-panel door, 4 half-glass door.

Night mask (Art/City/Night/city_house_detail_night.png): R = A = glass, G 134 (as city_facade_house_night) (the shader keys a window by its world cell), B = 0.

  py tools/city/house_detail_atlas.py            -> writes both PNGs
  py tools/city/house_detail_atlas.py --check    -> also the repeat sheets into
                                                    the folder given by --out
"""
import argparse
import os
import numpy as np
from PIL import Image

N = 1024
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ART = os.path.join(ROOT, "Assets", "PSXRacing", "Art", "City")

rng = np.random.default_rng(20261221)


def row_of(v):
    """Image row of UV v (Unity's v = 0 is the bottom row)."""
    return int(round((1.0 - v) * N))


def periodic_noise(h, w, cells_x, cells_y, seed):
    """Smooth value noise that wraps in x over w (and in y over h)."""
    r = np.random.default_rng(seed)
    g = r.random((cells_y, cells_x))
    ys = np.arange(h) / h * cells_y
    xs = np.arange(w) / w * cells_x
    y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
    fy = ys - y0; fx = xs - x0
    fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
    y1 = (y0 + 1) % cells_y; x1 = (x0 + 1) % cells_x
    a = g[y0][:, x0]; b = g[y0][:, x1]; c = g[y1][:, x0]; d = g[y1][:, x1]
    top = a + (b - a) * fx[None, :]
    bot = c + (d - c) * fx[None, :]
    return top + (bot - top) * fy[:, None]


def siding(h=512, w=N):
    laps = 16
    lp = h / laps
    y = np.arange(h)[:, None].astype(np.float64)
    t = (y % lp) / lp                      # 0 at a lap's top (under the lap above) .. 1 at its butt edge
    # "double 4" vinyl: each 0.2 m panel has two 0.1 m laps; the panel's own butt casts the deep shadow,
    # the groove between its two laps a light one (round 3: one deep line every 0.1 m made moire bands
    # on walls 20-40 m away, the sampler being the game's)
    panel = (np.floor(y / lp) % 2) == 0
    shade = 0.84 + 0.16 * t
    deep = np.where(t < 0.16, 0.50 + 2.1 * t, shade)
    light = np.where(t < 0.10, 0.80 + 0.4 * t, shade)
    shade = np.where(panel, deep, light)
    shade = np.where(t > 0.93, shade * 1.04, shade)              # the butt edge catches the light
    # fine embossed grain along U (wraps), a little per lap
    grain = periodic_noise(h, w, 256, laps * 4, 7) - 0.5
    grain2 = periodic_noise(h, w, 32, laps, 11) - 0.5
    val = shade * (1.0 + 0.045 * grain + 0.03 * grain2)
    base = np.array([224, 221, 212], dtype=np.float64)
    img = val[..., None] * base[None, None, :] * np.ones((h, w, 1))
    return np.clip(img, 0, 255)


def trim(h, w=N):
    y = np.arange(h)[:, None].astype(np.float64) / max(h - 1, 1)
    edge = 1.0 - 0.10 * (np.abs(y - 0.5) * 2) ** 6
    grain = periodic_noise(h, w, 128, 4, 23) - 0.5
    val = edge * (1.0 + 0.03 * grain)
    base = np.array([236, 235, 230], dtype=np.float64)
    return np.clip(val[..., None] * base[None, None, :] * np.ones((h, w, 1)), 0, 255)


def glass_px(hh, ww, seed, blind=None):
    """A pane: dark glass, the sky's reflection brighter at the top, a soft diagonal sheen,
    a drawn blind or curtain edge in some panes (the room behind). blind: None rolls for one
    (a door's one light); 0 none; else the share of the pane it covers from the top."""
    r = np.random.default_rng(seed)
    y = np.linspace(0, 1, hh)[:, None]; x = np.linspace(0, 1, ww)[None, :]
    top = np.array([118, 132, 146.0]); bot = np.array([46, 54, 62.0])
    g = top[None, None, :] * (1 - y[..., None]) ** 1.5 + bot[None, None, :] * (1 - (1 - y[..., None]) ** 1.5)
    sheen = np.exp(-((x - y * 0.8 - 0.15) ** 2) / 0.008) * 26
    g = g + sheen[..., None]
    drop = blind if blind is not None else (r.uniform(0.15, 0.45) if r.random() < 0.55 else 0)
    if drop > 0:                                # a blind drawn part way
        m = (y < drop)[..., None] * np.ones((1, ww, 1))
        slats = 0.92 + 0.08 * ((np.arange(hh)[:, None] % 4) < 2)
        g = np.where(m > 0, np.array([170, 165, 152.0])[None, None, :] * slats[..., None] * 0.75, g)
    return np.clip(g, 0, 255)


SASH_WHITE = np.array([238, 237, 232.0])
SASH_SHADOW = np.array([150, 150, 146.0])


def draw_sash(cell, mask, rows_top, cols_top, rows_bot, cols_bot, seed, blind=0):
    """A double-hung window filling the cell: a frame, a meeting rail, muntins. blind: the share of the UPPER
    sash a blind covers. One blind a window, hung from its head (review136: each sash rolled for its own, so
    the 1-over-1's hung from the meeting rail, a brown band across the middle of the window)."""
    H, W, _ = cell.shape
    cell[:] = SASH_WHITE
    fr = max(6, int(W * 0.07))               # side jambs / sash stiles
    head = max(8, int(H * 0.045)); sill = max(10, int(H * 0.06)); meet = max(6, int(H * 0.03))
    gx0, gx1 = fr, W - fr
    upper = (head, H // 2 - meet // 2)
    lower = (H // 2 + meet // 2, H - sill)
    mun = 3
    for (y0, y1), rws, cls, sd in ((upper, rows_top, cols_top, seed), (lower, rows_bot, cols_bot, seed + 1)):
        g = glass_px(y1 - y0, gx1 - gx0, sd, blind if y0 == head else 0)
        cell[y0:y1, gx0:gx1] = g
        mask[y0:y1, gx0:gx1] = 1
        for i in range(1, rws):
            yy = y0 + int((y1 - y0) * i / rws)
            cell[yy - mun // 2: yy + mun // 2 + 1, gx0:gx1] = SASH_WHITE
            mask[yy - mun // 2: yy + mun // 2 + 1, gx0:gx1] = 0
        for i in range(1, cls):
            xx = gx0 + int((gx1 - gx0) * i / cls)
            cell[y0:y1, xx - mun // 2: xx + mun // 2 + 1] = SASH_WHITE
            mask[y0:y1, xx - mun // 2: xx + mun // 2 + 1] = 0
        # the sash's inner shadow line on the glass's top edge
        cell[y0:y0 + 2, gx0:gx1] = cell[y0:y0 + 2, gx0:gx1] * 0.6
    # the lower sash sits in front of the upper: a thin shadow under the meeting rail
    cell[H // 2 + meet // 2 - 2: H // 2 + meet // 2, gx0:gx1] = SASH_SHADOW
    # the stool's shadow along the bottom
    cell[H - sill: H - sill + 3, :] = SASH_SHADOW


def draw_door(cell, mask, glass_top, seed):
    H, W, _ = cell.shape
    cell[:] = np.array([232, 230, 224.0])
    stile = int(W * 0.14); rail_t = int(H * 0.07); rail_b = int(H * 0.12); lock = int(H * 0.5)

    def panel(y0, y1, x0, x1):
        # a raised panel: a bevel darker at the top / left, lighter at the bottom / right
        cell[y0:y1, x0:x1] = np.array([222, 220, 214.0])
        b = 5
        cell[y0:y0 + b, x0:x1] *= 0.78; cell[y0:y1, x0:x0 + b] *= 0.82
        cell[y1 - b:y1, x0:x1] *= 1.04; cell[y0:y1, x1 - b:x1] *= 1.02

    xm = W // 2
    if glass_top:
        g0, g1 = rail_t, int(H * 0.42)
        cell[g0:g1, stile:W - stile] = glass_px(g1 - g0, W - 2 * stile, seed)
        mask[g0:g1, stile:W - stile] = 1
        for i in (1, 2):   # three lites
            yy = g0 + (g1 - g0) * i // 3
            cell[yy - 2:yy + 2, stile:W - stile] = np.array([232, 230, 224.0]); mask[yy - 2:yy + 2, stile:W - stile] = 0
        # a shelf (dentil) under the glass, then two tall panels
        cell[g1:g1 + 10, stile - 4:W - stile + 4] = np.array([210, 208, 202.0])
        panel(g1 + 22, H - rail_b, stile, xm - 6); panel(g1 + 22, H - rail_b, xm + 6, W - stile)
    else:
        # six panels: two small at the top, two tall in the middle, two at the bottom
        a0, a1 = rail_t, int(H * 0.24)
        b0, b1 = a1 + 14, lock - 8
        c0, c1 = lock + 16, H - rail_b
        for (y0, y1) in ((a0, a1), (b0, b1 + int(H * 0.0)), (c0, c1)):
            panel(y0, y1, stile, xm - 6); panel(y0, y1, xm + 6, W - stile)
    # the knob and its plate
    ky = int(H * 0.52); kx = W - stile // 2 - 2
    cell[ky - 14:ky + 14, kx - 4:kx + 4] = np.array([150, 128, 70.0])
    cell[ky - 4:ky + 4, kx - 8:kx + 1] = np.array([196, 168, 92.0])


def build():
    img = np.zeros((N, N, 3)); night = np.zeros((N, N, 4), dtype=np.uint8)
    # siding: rows 0..511
    img[0:512] = siding()
    # a 32-row guard between, trim at v 0.455..0.485
    r0, r1 = row_of(0.485), row_of(0.455)
    img[512:r0] = trim(1, N)[0][None] * 0.96
    img[r0:r1] = trim(r1 - r0)
    img[r1:row_of(0.42)] = trim(1, N)[0][None] * 0.96
    # the cells: v 0 .. 0.42 -> rows row_of(0.42) .. 1024
    c0 = row_of(0.42)
    cw = N // 5
    mask = np.zeros((N, N), dtype=np.uint8)
    kinds = [("sash", 3, 2, 3, 2, 0), ("sash", 1, 1, 1, 1, 0.45), ("sash", 1, 3, 1, 1, 0.33), ("door", False), ("door", True)]
    for k, kd in enumerate(kinds):
        x0 = k * cw + 4; x1 = (k + 1) * cw - 4
        cell = np.zeros((N - c0 - 8, x1 - x0, 3)); m = np.zeros(cell.shape[:2], dtype=np.uint8)
        if kd[0] == "sash": draw_sash(cell, m, kd[1], kd[2], kd[3], kd[4], 100 + k, kd[5])
        else: draw_door(cell, m, kd[1], 200 + k)
        img[c0 + 4:N - 4, x0:x1] = cell
        mask[c0 + 4:N - 4, x0:x1] = m
        # the guard round the cell: its own edge colour, so a mip blends into the same
        img[c0:c0 + 4, x0:x1] = cell[0]; img[N - 4:N, x0:x1] = cell[-1]
        img[c0:N, x0 - 4:x0] = img[c0:N, x0:x0 + 1]; img[c0:N, x1:x1 + 4] = img[c0:N, x1 - 1:x1]
    img[c0:N, 5 * cw:N] = img[c0:N, 5 * cw - 1:5 * cw]
    night[..., 0] = mask * 255; night[..., 3] = mask * 255; night[..., 1] = 134  # the house siding mask id: the same lit-window hash as before
    return np.clip(img, 0, 255).astype(np.uint8), night


def check(img, out):
    """The repeat sheets AGENTS.md asks for: 3x3, half-offset, 8x8 reduced, for the two
    repeating parts (siding both axes, trim along U)."""
    os.makedirs(out, exist_ok=True)
    sid = img[0:512]
    Image.fromarray(np.tile(sid, (3, 3, 1))).save(os.path.join(out, "siding_3x3.png"))
    off = np.roll(np.roll(np.tile(sid, (2, 2, 1)), 256, axis=0), 512, axis=1)
    Image.fromarray(off).save(os.path.join(out, "siding_halfoffset.png"))
    Image.fromarray(np.tile(sid, (8, 8, 1))).resize((1024, 512), Image.LANCZOS).save(os.path.join(out, "siding_8x8.png"))
    r0, r1 = row_of(0.485), row_of(0.455)
    tr = img[r0:r1]
    Image.fromarray(np.tile(tr, (6, 3, 1))).save(os.path.join(out, "trim_3x.png"))
    # boundary differences (a number only, not a pass by itself)
    print("siding wrap U max diff", int(np.abs(sid[:, 0].astype(int) - sid[:, -1].astype(int)).max()),
          "V", int(np.abs(sid[0].astype(int) - sid[-1].astype(int)).max()))


def shingle(n=N):
    """THREE-TAB ASPHALT SHINGLES over one roof repeat (RoofTileM = 3.5 m, the game's roof UVs):
    28 courses of 0.125 m exposure, tabs 0.35 m (10 a course), slots staggered half a tab course
    to course, granules, a shadow under each course's butt, faint streaks. Neutral mid-grey: the
    game's per-house roof tone (_HouseTint 2) makes the charcoal, brown and green blends.
    Repeats in U and V (whole courses and whole tabs in the repeat)."""
    courses, tabs = 28, 10
    y = np.arange(n)[:, None].astype(np.float64); x = np.arange(n)[None, :].astype(np.float64)
    cp = n / courses; tp = n / tabs
    k = np.floor(y / cp); t = (y % cp) / cp                      # 0 at a course's top (under the next) .. 1 at its butt
    xs = (x + (k % 2) * tp * 0.5) % n
    slot = np.abs(((xs % tp) / tp) - 0.0) < (5.0 / tp)          # a 5 px cutout at each tab joint
    slot = slot & (t > 0.35)
    gran = periodic_noise(n, n, 256, 256, 31)
    gran2 = periodic_noise(n, n, 512, 512, 37)
    # a tab's own shade (shingles from different bundles) - per tab, steady
    tabid = (np.floor(xs / tp) + k * 13) % 97
    tshade = 0.80 + 0.36 * ((tabid * 37 % 97) / 97.0)
    blot = periodic_noise(n, n, 8, 8, 43)                         # bundles / weathering, a metre or so across
    tshade = tshade * (0.84 + 0.32 * blot)
    val = (0.80 + 0.20 * t) * tshade * (0.82 + 0.25 * gran + 0.12 * gran2)
    val = np.where(t > 0.88, val * 0.45, val)                      # the butt's shadow on the course below
    val = np.where(slot, val * 0.45, val)                          # the slot shows the dark course under it
    streak = periodic_noise(n, n, 24, 3, 41)
    val *= 0.94 + 0.08 * streak
    base = np.array([139, 137, 133], dtype=np.float64)
    # (flipped: the game's roof v runs from the ridge DOWN to the eave, the image's v up)
    return np.flipud(np.clip(val[..., None] * base[None, None, :], 0, 255)).astype(np.uint8)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--out", default="")
    a = ap.parse_args()
    img, night = build()
    Image.fromarray(img, "RGB").save(os.path.join(ART, "city_house_detail.png"))
    Image.fromarray(night, "RGBA").save(os.path.join(ART, "Night", "city_house_detail_night.png"))
    sh = shingle()
    Image.fromarray(sh, "RGB").save(os.path.join(ART, "city_house_shingle.png"))
    print("wrote city_house_detail.png + Night/city_house_detail_night.png + city_house_shingle.png")
    if a.check:
        out = a.out or os.path.join(ROOT, "Screenshots", "house_detail_check")
        os.makedirs(out, exist_ok=True)
        Image.fromarray(np.tile(sh, (3, 3, 1))).save(os.path.join(out, "shingle_3x3.png"))
        Image.fromarray(np.roll(np.roll(np.tile(sh, (2, 2, 1)), 512, 0), 512, 1)).save(os.path.join(out, "shingle_halfoffset.png"))
        Image.fromarray(np.tile(sh, (8, 8, 1))).resize((1024, 1024), Image.LANCZOS).save(os.path.join(out, "shingle_8x8.png"))
    if a.check: check(img, a.out or os.path.join(ROOT, "Screenshots", "house_detail_check"))

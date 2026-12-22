"""SHOP VIEWS (2026-12-21): what is seen through the glass of a strip centre's shops, 12 views of 7.5 x 3.0 m (one a shop bay), as
pieces of the building kit (CityPropKit.Bldg.cs kinds StripShop0..): one flat pane each, on one 4096 x 4096 sheet of 2 x 6 cells.

Ten rooms are drawn here, by casting a ray a pixel from an eye 8 m out on the lot into a room built of boxes in metres (shelves,
washers, tables, desks under a dropped ceiling with fluorescent troffers), so nothing in them has a wrong size; two (a second-hand
shop, a furniture and pawn shop) use the owner's R3 interiors at their own scale (4.16 to 3.80 m a view, HD/ModelOnly/village_stock*).
No words but "FOR LEASE", no brand. View 9 is a shop to let (papered glass), 10 one that has shut for the night (blinds down).
After dark the pane glows in its own colours (PSX/Lit _NightFace), as bright as the mask says: open shops full, 9 not at all.

  py tools/city/shop_views.py <kit staging folder> [<unpacked delivery R3>] [--small]
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

args = [a for a in sys.argv[1:] if not a.startswith("--")]
out = args[0]; os.makedirs(out, exist_ok=True); art = args[1] if len(args) > 1 else ""
CW, CH = (512, 170) if "--small" in sys.argv else (2048, 682)
W_M, H_M = 7.5, 3.0
EYE = np.array([W_M / 2, 1.45, -8.0], np.float32)
N = 12


class Room:
    """Boxes in metres: x along the front (left to right from outside), y up from the floor, z into the shop."""
    def __init__(s, seed, depth=9.0, wall=(0.80, 0.79, 0.74), floor=(0.52, 0.51, 0.47), back=None):
        s.r = np.random.default_rng(seed); s.b = []; s.depth = depth; s.wall = wall; s.floor = floor; s.back = back or wall

    def box(s, x0, y0, z0, x1, y1, z1, c, pat=None, emit=0.0):
        s.b.append((x0, y0, z0, x1, y1, z1, tuple(c), pat, emit))

    def goods(s, x0, x1, y, zf, h, pal, w=(0.08, 0.26), deep=0.3, gap=0.08, side=0):
        """A row of cartons standing on a shelf at y: along x (side 0, front face at zf) or along z (side +-1: x0 the face)."""
        a = x0 if side == 0 else x1; end = x1 if side == 0 else zf
        while a < end - 0.05:
            ww = float(s.r.uniform(*w)); hh = h * float(s.r.uniform(0.55, 0.96)); n = int(s.r.integers(1, 4))
            c = np.array(pal[int(s.r.integers(len(pal)))]) * float(s.r.uniform(0.8, 1.1))
            for _ in range(n):
                if a + ww > end or s.r.random() < gap: a += ww; continue
                if side == 0: s.box(a + 0.004, y, zf, a + ww - 0.004, y + hh, zf + deep, c, "label")
                else: s.box(min(x0, x0 + side * deep), y, a + 0.004, max(x0, x0 + side * deep), y + hh, a + ww - 0.004, c, "label")
                a += ww


def render(rm):
    S = 1
    w, h = CW * S, CH * S
    px = ((np.arange(w) + 0.5) / w * W_M).astype(np.float32); py = ((h - np.arange(h) - 0.5) / h * H_M).astype(np.float32)
    dx = (px - EYE[0])[None, :].repeat(h, 0) / -EYE[2]; dy = (py - EYE[1])[:, None].repeat(w, 1) / -EYE[2]      # a step of 1 m in z
    P0 = np.stack([px[None, :].repeat(h, 0), py[:, None].repeat(w, 1)])
    # ---- the shell: side walls, floor, ceiling, back
    big = 1e6
    with np.errstate(divide="ignore", invalid="ignore"):
        tx = np.where(dx > 1e-6, (W_M - 0.06 - P0[0]) / dx, np.where(dx < -1e-6, (0.06 - P0[0]) / dx, big))
        ty = np.where(dy > 1e-6, (3.0 - P0[1]) / dy, np.where(dy < -1e-6, (0.0 - P0[1]) / dy, big))
    t = np.minimum(np.minimum(np.abs(tx), np.abs(ty)), rm.depth).astype(np.float32)
    X = P0[0] + dx * t; Y = P0[1] + dy * t; Z = t
    side = (np.abs(tx) <= t + 1e-4); vert = (np.abs(ty) <= t + 1e-4) & ~side; ceil = vert & (dy > 0); flo = vert & (dy < 0)
    col = np.empty((h, w, 3), np.float32); col[:] = rm.back
    col[side] = np.array(rm.wall) * 0.93
    nrm = np.zeros((h, w, 3), np.float32); nrm[..., 2] = -1; nrm[side] = 0; nrm[..., 0] = np.where(side, -np.sign(dx), 0); nrm[vert, 2] = 0; nrm[..., 1] = np.where(ceil, -1, np.where(flo, 1, 0))
    tile = ((np.floor(X / 0.305) + np.floor(Z / 0.305)) % 2)[..., None]                 # vinyl floor tile
    col = np.where(flo[..., None], np.array(rm.floor) * (0.93 + 0.09 * tile), col)
    grid = (np.minimum((X % 0.61), 0.61 - (X % 0.61)) < 0.014) | (np.minimum((Z % 1.22), 1.22 - (Z % 1.22)) < 0.02)
    col = np.where(ceil[..., None], np.where(grid[..., None], 0.62, 0.80), col).astype(np.float32)
    emit = np.zeros((h, w), np.float32)
    troff = ceil & (((X - 0.61) % 2.44) < 1.10) & (((X - 0.61) % 2.44) > 0.12) & ((Z % 2.44) > 1.28) & ((Z % 2.44) < 2.38)   # 2 x 4 ft troffers
    emit[troff] = 1.0
    # ---- the boxes, each in its own patch of the picture
    for (x0, y0, z0, x1, y1, z1, c, pat, em) in rm.b:
        cs = [((x - EYE[0]) * -EYE[2] / (z - EYE[2]) + EYE[0], (y - EYE[1]) * -EYE[2] / (z - EYE[2]) + EYE[1]) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
        i0 = max(0, int(min(a for a, _ in cs) / W_M * w) - 1); i1 = min(w, int(max(a for a, _ in cs) / W_M * w) + 2)
        j0 = max(0, int((1 - max(b for _, b in cs) / H_M) * h) - 1); j1 = min(h, int((1 - min(b for _, b in cs) / H_M) * h) + 2)
        if i1 <= i0 or j1 <= j0: continue
        q = (slice(j0, j1), slice(i0, i1)); ox, oy, ddx, ddy = P0[0][q], P0[1][q], dx[q], dy[q]
        ddx = np.where(np.abs(ddx) < 1e-7, 1e-7, ddx); ddy = np.where(np.abs(ddy) < 1e-7, 1e-7, ddy)
        ax, bx = (x0 - ox) / ddx, (x1 - ox) / ddx; ay, by = (y0 - oy) / ddy, (y1 - oy) / ddy
        nx, ny = np.minimum(ax, bx), np.minimum(ay, by); near = np.maximum(np.maximum(nx, ny), z0); far = np.minimum(np.minimum(np.maximum(ax, bx), np.maximum(ay, by)), z1)
        hit = (near <= far) & (near > 0.001) & (near < t[q])
        if not hit.any(): continue
        fz = z0 >= np.maximum(nx, ny); fx = ~fz & (nx >= ny); fy = ~fz & ~fx
        hx, hy, hz = ox + ddx * near, oy + ddy * near, near
        cc = np.empty(hit.shape + (3,), np.float32); cc[:] = c
        u = np.where(fx, (hz - z0) / max(z1 - z0, 1e-5), (hx - x0) / max(x1 - x0, 1e-5)); v = (hy - y0) / max(y1 - y0, 1e-5)
        if pat == "label":
            band = (v > 0.30) & (v < 0.62) & (u > 0.08) & (u < 0.92); cc[band] = np.minimum(1.0, cc[band] * 0.35 + 0.55)
        elif pat == "washer":
            r = np.hypot((u - 0.5) * (x1 - x0 if fz.any() else 0.7), (v - 0.46) * (y1 - y0)); cc[(r < 0.21) & ~fy] = (0.30, 0.31, 0.33); cc[(r < 0.165) & ~fy] = (0.06, 0.07, 0.09); cc[(v > 0.86) & ~fy] *= 0.62
        elif pat == "stripe": cc[(np.floor(u * 9) % 2 == 1) & ~fy] *= 0.72
        elif pat == "wood": cc *= (0.93 + 0.07 * np.sin(hx * 40 + np.sin(hy * 9) * 2))[..., None]
        elif pat == "menu":
            k = (np.floor(v * 7) % 2 == 1) & ((u * 4 % 1) > 0.12) & ((u * 4 % 1) < 0.80 - 0.12 * np.sin(np.floor(v * 7) * 5 + np.floor(u * 4))); cc[k] = (0.25, 0.10, 0.08); cc[((u * 4) % 1) < 0.03] = (0.3, 0.3, 0.3)
        elif pat == "cloth": cc *= (0.80 + 0.20 * np.sin(u * 60 * (x1 - x0 + z1 - z0)))[..., None]
        sel = lambda A: A[q]
        t[q][hit] = near[hit]; X[q][hit] = hx[hit]; Y[q][hit] = hy[hit]; Z[q][hit] = hz[hit]; col[q][hit] = cc[hit]; emit[q][hit] = em
        nn = np.zeros(hit.shape + (3,), np.float32); nn[..., 2] = np.where(fz, -1, 0); nn[..., 0] = np.where(fx, -np.sign(ddx), 0); nn[..., 1] = np.where(fy, -np.sign(ddy), 0)
        nrm[q][hit] = nn[hit]
    # ---- the light: every troffer as a lamp, blocked by the big pieces; the room's own bounce
    L = np.zeros((h, w), np.float32); occ = [b for b in rm.b if b[7] is None and (b[3] - b[0]) * (b[5] - b[2]) > 0.25]
    for lz in np.arange(1.83, rm.depth, 2.44):
        for lx in (1.22, 3.66, 6.10):
            vx, vy, vz = lx - X, 2.98 - Y, lz - Z; d2 = vx * vx + vy * vy + vz * vz + 0.15; inv = 1 / np.sqrt(d2)
            cos = np.clip((nrm[..., 0] * vx + nrm[..., 1] * vy + nrm[..., 2] * vz) * inv, 0, 1); down = np.clip(vy * inv, 0, 1)
            vis = np.ones((h, w), np.float32)
            for (x0, y0, z0, x1, y1, z1, *_r) in occ:
                with np.errstate(divide="ignore", invalid="ignore"):
                    a0, a1 = (x0 - X) / vx, (x1 - X) / vx; b0, b1 = (y0 - Y) / vy, (y1 - Y) / vy; c0, c1 = (z0 - Z) / vz, (z1 - Z) / vz
                lo = np.maximum(np.maximum(np.minimum(a0, a1), np.minimum(b0, b1)), np.minimum(c0, c1)); hi = np.minimum(np.minimum(np.maximum(a0, a1), np.maximum(b0, b1)), np.maximum(c0, c1))
                vis[(hi > np.maximum(lo, 0.015)) & (lo < 0.97)] = 0.0
            L += vis * (0.25 + 0.75 * cos) * cos * (0.3 + 0.7 * down) / d2 * 3.6
    amb = 0.30 + 0.05 * np.clip(Y, 0, 3) + 0.06 * (nrm[..., 1] < -0.5)
    c = col * (amb + L)[..., None] * np.array([0.97, 1.0, 0.95], np.float32)
    c = np.where(emit[..., None] > 0, np.maximum(c, emit[..., None] * np.where(col > 0, 1.15 * np.maximum(col, 0.5), 0)), c)
    c = 1 - np.exp(-1.55 * c)                                                             # the film's shoulder
    return np.clip(c, 0, 1) ** (1 / 1.75)


BRIGHT = [(0.80, 0.12, 0.10), (0.95, 0.75, 0.10), (0.10, 0.30, 0.65), (0.92, 0.92, 0.90), (0.15, 0.50, 0.22), (0.90, 0.45, 0.10), (0.55, 0.12, 0.42), (0.30, 0.62, 0.78)]
TOOL = [(0.80, 0.42, 0.06), (0.75, 0.10, 0.08), (0.15, 0.15, 0.16), (0.85, 0.70, 0.12), (0.45, 0.46, 0.48), (0.10, 0.25, 0.50), (0.70, 0.62, 0.48)]
SHELF = (0.72, 0.71, 0.68); STEEL = (0.45, 0.46, 0.48)


def gondola(rm, x, z0, z1, pal, h=1.5, w=0.9):
    rm.box(x - 0.03, 0, z0, x + 0.03, h, z1, SHELF)
    rm.box(x - w / 2, 0, z0, x + w / 2, 0.14, z1, SHELF)
    for y in np.arange(0.14, h - 0.15, 0.34):
        if y > 0.2: rm.box(x - w / 2, y - 0.025, z0, x + w / 2, y, z1, SHELF)
        rm.goods(x - w / 2 + 0.02, z0, y, z1, 0.29, pal, side=1); rm.goods(x + w / 2 - 0.02, z0, y, z1, 0.29, pal, side=-1)
    rm.box(x - w / 2, 0, z0 - 0.42, x + w / 2, 0.14, z0, SHELF)                          # the end cap, to the window
    for y in np.arange(0.14, h - 0.2, 0.40):
        if y > 0.2: rm.box(x - w / 2, y - 0.025, z0 - 0.42, x + w / 2, y, z0, SHELF)
        rm.goods(x - w / 2 + 0.02, x + w / 2 - 0.02, y, z0 - 0.38, 0.33, pal, w=(0.14, 0.3), gap=0.02)


def wallshelves(rm, side, z0, z1, pal, h=2.1):
    x = 0.06 if side > 0 else W_M - 0.06
    for y in np.arange(0.12, h, 0.36):
        a, b = sorted((x, x + side * 0.45)); rm.box(a, y - 0.03, z0, b, y, z1, SHELF); rm.goods(x + side * 0.42, z0, y, z1, 0.30, pal, side=-side)


def backshelves(rm, z, pal, x0=0.3, x1=7.2, h=2.2):
    for y in np.arange(0.12, h, 0.38):
        rm.box(x0, y - 0.03, z, x1, y, z + 0.4, SHELF); rm.goods(x0 + 0.05, x1 - 0.05, y, z + 0.03, 0.32, pal)


def counter(rm, x0, x1, z, c=(0.62, 0.58, 0.50)):
    rm.box(x0, 0, z, x1, 1.0, z + 0.6, c); rm.box(x0 - 0.04, 1.0, z - 0.04, x1 + 0.04, 1.04, z + 0.64, (0.30, 0.28, 0.26))
    rm.box((x0 + x1) / 2 - 0.2, 1.04, z + 0.15, (x0 + x1) / 2 + 0.2, 1.36, z + 0.45, (0.20, 0.20, 0.21), "x")   # the till


def table(rm, x, z, c=(0.46, 0.30, 0.17)):
    rm.box(x - 0.4, 0.72, z - 0.4, x + 0.4, 0.76, z + 0.4, c, "x"); rm.box(x - 0.04, 0, z - 0.04, x + 0.04, 0.72, z + 0.04, (0.1, 0.1, 0.1), "x")
    for s in (-1, 1):
        cx = x + s * 0.62; rm.box(cx - 0.2, 0.42, z - 0.2, cx + 0.2, 0.47, z + 0.2, (0.45, 0.10, 0.09), "x"); bx = cx + s * 0.18; rm.box(bx - 0.02, 0.47, z - 0.2, bx + 0.02, 0.9, z + 0.2, (0.45, 0.10, 0.09), "x")
        for lx in (-0.17, 0.17):
            for lz in (-0.17, 0.17): rm.box(cx + lx - 0.012, 0, z + lz - 0.012, cx + lx + 0.012, 0.42, z + lz + 0.012, STEEL, "x")
    rm.box(x - 0.05, 0.76, z - 0.05, x + 0.05, 0.90, z + 0.05, (0.8, 0.8, 0.8), "x")


def v_general(seed, pal, back):
    rm = Room(seed, 10.0, back=back)
    for x in (1.35, 3.55, 5.75): gondola(rm, x + 0.05, 2.2, 8.0, pal)
    wallshelves(rm, 1, 1.4, 9.5, pal); backshelves(rm, 9.5, pal); rm.box(0.06, 2.25, 9.3, 7.44, 2.65, 9.36, pal[0], "x")
    return render(rm)


def v_hardware():
    rm = Room(31, 9.0, wall=(0.72, 0.68, 0.58), floor=(0.40, 0.39, 0.37))
    wallshelves(rm, 1, 1.0, 8.5, TOOL, 2.4); wallshelves(rm, -1, 1.0, 8.5, TOOL, 2.4); backshelves(rm, 8.5, TOOL, h=2.4)
    for x in (2.2, 4.1): gondola(rm, x, 2.4, 7.4, TOOL, 1.7)
    counter(rm, 5.3, 6.5, 2.6, (0.35, 0.22, 0.12))
    for i in range(5): rm.box(0.7 + i * 0.32, 0, 0.45, 0.98 + i * 0.32, 0.36, 0.75, (0.12, 0.38, 0.20) if i % 2 else (0.75, 0.62, 0.40), "x")
    return render(rm)


def v_laundry():
    rm = Room(41, 8.0, wall=(0.84, 0.86, 0.86), floor=(0.62, 0.60, 0.54), back=(0.55, 0.70, 0.76))
    for i in range(9): rm.box(0.25 + i * 0.78, 0.0, 7.0, 0.97 + i * 0.78, 1.95, 7.8, (0.82, 0.82, 0.80), "washer")
    for i in range(7): rm.box(1.0 + i * 0.72, 0.10, 3.4, 1.68 + i * 0.72, 1.12, 4.1, (0.90, 0.90, 0.89), "washer")
    rm.box(0.95, 0, 3.4, 6.1, 0.10, 4.1, (0.4, 0.4, 0.4), "x"); rm.box(0.9, 0.80, 1.5, 3.4, 0.86, 2.2, (0.80, 0.66, 0.40), "x")
    for x in (1.0, 3.2): rm.box(x, 0, 1.6, x + 0.06, 0.8, 2.1, STEEL, "x")
    for i in range(5): rm.box(4.4 + i * 0.52, 0.42, 0.55, 4.88 + i * 0.52, 0.47, 1.0, (0.90, 0.42, 0.10), "x"); rm.box(4.4 + i * 0.52, 0.47, 0.50, 4.88 + i * 0.52, 0.86, 0.54, (0.90, 0.42, 0.10), "x")
    return render(rm)


def v_salon():
    rm = Room(51, 7.5, wall=(0.84, 0.74, 0.72), floor=(0.34, 0.31, 0.30), back=(0.70, 0.56, 0.58))
    for i in range(5):
        x = 0.45 + i * 1.42
        rm.box(x, 1.0, 6.6, x + 0.95, 2.15, 6.66, (0.78, 0.83, 0.86), "x", 0.55); rm.box(x - 0.08, 0.72, 6.2, x + 1.03, 0.80, 6.66, (0.20, 0.16, 0.14), "x")
        rm.goods(x, x + 0.95, 0.80, 6.45, 0.22, BRIGHT, w=(0.05, 0.09), deep=0.08)
        cx = x + 0.47; rm.box(cx - 0.05, 0, 4.9, cx + 0.05, 0.45, 5.0, STEEL, "x"); rm.box(cx - 0.29, 0.45, 4.65, cx + 0.29, 0.58, 5.2, (0.07, 0.07, 0.08), "x"); rm.box(cx - 0.27, 0.58, 4.62, cx + 0.27, 1.12, 4.74, (0.07, 0.07, 0.08), "x")
        for s in (-0.31, 0.25): rm.box(cx + s, 0.58, 4.7, cx + s + 0.06, 0.78, 5.2, STEEL, "x")
    counter(rm, 0.5, 2.0, 1.4, (0.55, 0.40, 0.42))
    for i in range(4): rm.box(4.0 + i * 0.66, 0.40, 0.8, 4.56 + i * 0.66, 0.50, 1.35, (0.10, 0.09, 0.10), "x"); rm.box(4.0 + i * 0.66, 0.5, 0.74, 4.56 + i * 0.66, 0.92, 0.82, (0.10, 0.09, 0.10), "x")
    return render(rm)


def v_eat(seed, trim, wall):
    rm = Room(seed, 7.5, wall=wall, floor=(0.46, 0.28, 0.20))
    rm.box(0.6, 0, 5.4, 6.9, 1.05, 6.0, trim); rm.box(0.55, 1.05, 5.35, 6.95, 1.10, 6.05, (0.75, 0.75, 0.72), "x"); rm.box(5.6, 1.10, 5.5, 5.95, 1.45, 5.85, (0.2, 0.2, 0.2), "x")
    rm.box(0.8, 2.05, 6.0, 6.7, 2.70, 6.1, (0.96, 0.92, 0.80), "menu", 0.9); rm.box(0.5, 1.1, 7.2, 7.0, 1.95, 7.45, (0.62, 0.63, 0.65), "x")
    for x, z in ((1.25, 1.6), (3.3, 1.5), (5.5, 1.7), (2.2, 3.5), (4.6, 3.4), (6.5, 3.6)): table(rm, x, z)
    rm.box(0.06, 0, 0.3, 0.14, 1.1, 5.2, trim, "x"); rm.box(W_M - 0.14, 0, 0.3, W_M - 0.06, 1.1, 5.2, trim, "x")
    return render(rm)


def v_beds():
    rm = Room(61, 9.0, wall=(0.82, 0.83, 0.85), floor=(0.30, 0.33, 0.40), back=(0.24, 0.34, 0.58))
    for z in (1.0, 3.6, 6.2):
        for i in range(3):
            x = 0.45 + i * 2.35 + (0.25 if z == 3.6 else 0)
            rm.box(x, 0.0, z, x + 1.55, 0.30, z + 2.0, [(0.30, 0.30, 0.33), (0.62, 0.58, 0.50), (0.25, 0.32, 0.45)][(i + int(z)) % 3], "x"); rm.box(x, 0.30, z, x + 1.55, 0.60, z + 2.0, (0.93, 0.93, 0.92), "stripe")
            for s in (0.1, 0.82): rm.box(x + s, 0.60, z + 1.5, x + s + 0.62, 0.73, z + 1.92, (0.95, 0.95, 0.95), "x")
            rm.box(x + 0.02, 0.60, z + 0.05, x + 1.53, 0.615, z + 0.6, [(0.55, 0.10, 0.12), (0.12, 0.30, 0.55), (0.80, 0.62, 0.15)][i], "x")
    counter(rm, 5.6, 7.0, 8.0)
    return render(rm)


def v_office():
    rm = Room(71, 6.5, wall=(0.78, 0.76, 0.68), floor=(0.33, 0.36, 0.34))
    for x, z in ((0.8, 2.2), (3.0, 3.2), (5.2, 2.2)):
        rm.box(x, 0.0, z, x + 1.5, 0.72, z + 0.7, (0.48, 0.32, 0.19)); rm.box(x - 0.03, 0.72, z - 0.03, x + 1.53, 0.76, z + 0.73, (0.38, 0.25, 0.15), "x")
        rm.box(x + 0.85, 0.80, z + 0.2, x + 1.25, 1.12, z + 0.55, (0.80, 0.77, 0.68), "x"); rm.box(x + 0.2, 0.76, z + 0.15, x + 0.5, 0.82, z + 0.5, (0.9, 0.9, 0.88), "x")
        rm.box(x + 0.5, 0.45, z + 0.95, x + 1.0, 1.15, z + 1.05, (0.16, 0.18, 0.24), "x")
    for i in range(6): rm.box(0.4 + i * 0.5, 0, 6.0, 0.86 + i * 0.5, 1.32, 6.45, (0.55, 0.54, 0.47), "x")
    rm.box(4.2, 1.2, 6.44, 5.6, 2.1, 6.49, (0.35, 0.50, 0.42), "x")
    for i in range(3): rm.box(3.7 + i * 0.62, 0.42, 0.7, 4.2 + i * 0.62, 0.50, 1.2, (0.25, 0.30, 0.45), "x")
    im = render(rm)
    # vertical blinds, half drawn
    u = np.linspace(0, W_M, CW)[None, :]; slat = (u % 0.10) / 0.10; on = ((u < 2.4) | (u > 5.9)); a = np.where(on, 0.82, 0.0) * (slat > 0.10); shade = 0.56 + 0.22 * slat
    return im * (1 - a[..., None]) + a[..., None] * (shade[..., None] * np.array([1.0, 0.97, 0.88]))


def v_blinds():
    rm = Room(81, 6.0); im = render(rm) * 0.10
    v = np.linspace(H_M, 0, CH)[:, None]; u = np.linspace(0, W_M, CW)[None, :]; s = (v % 0.05) / 0.05
    bays = (u % 1.5); a = ((bays > 0.05) & (v > 0.5) & (v < 2.95)) * np.where(s > 0.12, 0.93, 0.25); tilt = 0.40 + 0.16 * s + 0.03 * np.sin(np.floor(u / 1.5) * 9.1)
    return im * (1 - a[..., None]) + a[..., None] * tilt[..., None] * np.array([1.0, 0.98, 0.90])


def v_let():
    rng = np.random.default_rng(91); v = np.linspace(H_M, 0, CH)[:, None]; u = np.linspace(0, W_M, CW)[None, :]
    n = np.asarray(Image.fromarray((rng.random((24, 60)) * 255).astype(np.uint8)).resize((CW, CH), Image.BICUBIC)) / 255.0
    base = 0.46 + 0.07 * n + 0.03 * (np.floor(u / 0.91) % 2); seam = (np.abs((u % 0.91) - 0.01) < 0.012); base = np.where(seam, base * 0.80, base)
    im = np.clip(base[..., None] * np.array([1.0, 0.86, 0.66]), 0, 1); im = np.where((v > 2.55)[..., None], 0.07, im)
    p = Image.fromarray((im * 255).astype(np.uint8)); d = ImageDraw.Draw(p); k = CW / W_M; m = CH / H_M
    x0, y0, x1, y1 = 4.95 * k, (H_M - 2.0) * m, 6.1 * k, (H_M - 1.35) * m; d.rectangle([x0, y0, x1, y1], fill=(238, 236, 228), outline=(170, 20, 20), width=max(1, int(0.03 * k)))
    f = ImageFont.truetype(r"C:\Windows\Fonts\arialbd.ttf", int(0.24 * m))
    for i, w in enumerate(("FOR", "LEASE")):
        b = d.textbbox((0, 0), w, font=f); d.text(((x0 + x1 - b[2] + b[0]) / 2 - b[0], y0 + (0.06 + i * 0.29) * m - b[1] * 0.5), w, font=f, fill=(170, 20, 20))
    return np.asarray(p).astype(np.float64) / 255.0


def v_owner(cell, seed):
    """The owner's R3 views, left and right hand, side by side at their own size (3.94 / 3.80 m x half): from the bulkhead up."""
    im = render(Room(seed, 6.0, wall=(0.52, 0.42, 0.30), floor=(0.25, 0.18, 0.12))) * 0.75
    try: sh = [Image.open(os.path.join(art, "HD", "ModelOnly", f"village_stock{s}_overhaul1_hd.png")).convert("RGB") for s in ("", "_b")]
    except OSError: return None
    wm = 3.94 if cell == 0 else 3.80; k = CW / W_M; m = CH / H_M; p = Image.fromarray((np.clip(im, 0, 1) * 255).astype(np.uint8))
    for i, s in enumerate(sh):
        e = 6; c = s.crop((cell * 1256 + e, 628 + e, (cell + 1) * 1256 - e, 1256 - e)); w, h = int(3.70 * k), int(wm / 2 * m); c = c.resize((int(wm * k), h), Image.LANCZOS); c = c.crop(((c.width - w) // 2, 0, (c.width + w) // 2, h))
        p.paste(c, (int((0.02 + i * 3.76) * k), int((H_M - 0.46) * m) - h))
    a = np.asarray(p).astype(np.float64) / 255.0; a[:, int(3.72 * k):int(3.78 * k)] = 0.10
    return np.clip(a, 0, 1) ** 0.72                                                       # (their rooms are lamp-lit and dark: lifted to a lit shop's level)


views = [lambda: v_general(11, BRIGHT, (0.78, 0.78, 0.74)), v_hardware, v_laundry, v_salon, lambda: v_eat(55, (0.52, 0.10, 0.09), (0.86, 0.80, 0.66)), v_beds,
         lambda: v_owner(0, 65), lambda: v_owner(1, 66), v_office, v_let, v_blinds, lambda: v_eat(77, (0.12, 0.33, 0.28), (0.78, 0.70, 0.50))]
glow = [235, 220, 245, 225, 225, 235, 215, 205, 215, 0, 34, 220]
NEON = {0: 0.62, 2: 5.2, 3: 6.35, 4: 0.75, 8: 3.2, 11: 6.4}                             # where an OPEN sign hangs (its middle, m)


def neon(a, m1, at):
    k, m = CW / W_M, CH / H_M; im = Image.new("L", (CW, CH), 0); rd = Image.new("L", (CW, CH), 0); f = ImageFont.truetype(r"C:\Windows\Fonts\GILSANUB.TTF", max(6, int(0.17 * m)))
    d = ImageDraw.Draw(im); b = d.textbbox((0, 0), "OPEN", font=f); y = (H_M - 2.05) * m; d.text((at * k - (b[0] + b[2]) / 2, y - (b[1] + b[3]) / 2), "OPEN", font=f, fill=255)
    ImageDraw.Draw(rd).rounded_rectangle([(at - 0.36) * k, y - 0.17 * m, (at + 0.36) * k, y + 0.17 * m], radius=0.06 * m, outline=255, width=max(1, int(0.018 * m)))
    for t, c in ((im, (1.0, 0.22, 0.14)), (rd, (0.25, 0.45, 1.0))):
        g = np.asarray(t).astype(np.float64) / 255; h = np.asarray(t.filter(ImageFilter.GaussianBlur(0.05 * m))).astype(np.float64) / 255; q = np.clip(g + 0.45 * h, 0, 1)[..., None]
        a = a * (1 - q) + q * np.array(c); m1 = np.maximum(m1, 255 * (g > 0.4))
    return a, m1


W, H = CW * 2, (4096 if CW == 2048 else CH * 6)
sheet = np.zeros((H, W, 3), np.uint8); mask = np.zeros((H, W), np.float64)
rng = np.random.default_rng(5)
for i, f in enumerate(views):
    a = f()
    if a is None: a = v_general(200 + i, TOOL, (0.70, 0.62, 0.52))
    v = np.linspace(1, 0, CH)[:, None]; u = np.linspace(0, 1, CW)[None, :]
    # the pane itself: the lot and the sky in it, faint; dirt at the foot
    refl = 0.05 + 0.07 * np.clip((v - 0.45) / 0.55, 0, 1) + 0.03 * np.sin(u * 7 + i * 1.7) * np.clip((v - 0.35) / 0.3, 0, 1); a = a * 0.90 + refl[..., None] * np.array([0.80, 0.92, 1.0]); a *= (1 - 0.12 * np.clip((0.2 - v) / 0.2, 0, 1))[..., None]
    cx, cy = (i % 2) * CW, (i // 2) * CH; m1 = np.full((CH, CW), float(glow[i]))
    if i in NEON: a, m1 = neon(a, m1, NEON[i])
    sheet[cy:cy + CH, cx:cx + CW] = np.clip(a * 255, 0, 255).astype(np.uint8); mask[cy:cy + CH, cx:cx + CW] = m1
    print("KIT shop view", i, "mean", round(float(a.mean()), 3), flush=True)
Image.fromarray(sheet).save(os.path.join(out, "bk_shop_views.png"))
g = np.zeros((1024, 1024, 4), np.uint8); g[..., 0] = np.asarray(Image.fromarray(mask.astype(np.uint8)).resize((1024, 1024), Image.NEAREST)); g[..., 3] = 255; g[..., 1] = 60
Image.fromarray(g, "RGBA").save(os.path.join(out, "bk_shop_views_night.png"))
# ---- the pieces: a pane 7.5 x 3.0 m, its foot's middle the origin, front +Z (seen from it, +X is on the left in Unity: the picture starts at +X)
w = W_M / 2
for i in range(N):
    e = 2.0; u0, u1 = ((i % 2) * CW + e) / W, ((i % 2 + 1) * CW - e) / W; v1, v0 = 1 - ((i // 2) * CH + e) / H, 1 - ((i // 2 + 1) * CH - e) / H
    P = [(w, 0, 0), (-w, 0, 0), (-w, H_M, 0), (w, H_M, 0)]; U = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    q = np.cross(np.subtract(P[1], P[0]), np.subtract(P[2], P[0])); T = [0, 1, 2, 0, 2, 3] if q[2] > 0 else [0, 2, 1, 0, 3, 2]
    blob = np.array(P, "<f4").tobytes() + np.array([(0, 0, 1)] * 4, "<f4").tobytes() + np.array(U, "<f4").tobytes()
    blob += np.tile(np.array([92, 94, 96, 0], np.uint8), (4, 1)).tobytes()                # (by day a room is darker than the lot; the night's glow does not read this)
    at = len(blob); blob += np.array(T, "<i4").tobytes(); lod = dict(verts=4, at=0, subs=[dict(mat="bk_shop_views", at=at, n=6)])
    nm = f"shop_view_{i:02d}"
    json.dump(dict(name=nm, lods=[lod] * 3, mats=[dict(key="bk_shop_views", tex="bk_shop_views", wrap="clamp", mask=False, emit=False)], boxes=[]), open(os.path.join(out, nm + ".kit.json"), "w"))
    open(os.path.join(out, nm + ".kit.bin"), "wb").write(blob)
print(f"KIT shops: {N} views, 2 triangles each, sheet {W} x {H}")

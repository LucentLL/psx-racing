"""lure_town2_art.py - the Lake Lure town's NEW art (lure-town, 2026-12-06; PSX_STAGETOWN2=1).

    python tools/roads/lure_town2_art.py [--proof DIR]

Every surface is drawn procedurally at the HD size (4x) on a torus, so each tile repeats with no seam
by construction, then box-filtered by whole factors to Enhanced (2x) and Classic (1x) - a box filter of a
seamless tile is seamless. Writes:

  Assets/PSXRacing/Art/LakeLure/Tex2/            CLASSIC (what the scene binds): walls, roofs and trim
      t2_siding  t2_board  t2_logs  t2_shake  t2_brick  t2_stucco  t2_stone   256 px = 4 m (64 px/m)
      t2_metal (256 = 2.5 m, the roof's tile)  t2_shingle (256 = 3 m)
      t2_trim 64 px = 1 m   t2_polewood 128   t2_shutter 64 x 128   t2_lampglass (+ _night)
      t2_openings 1024 x 512: 4 windows, 4 doors (left half), 6 shopfronts (right half) + t2_openings_night
        (R = A = glass, G = a pane id, B = shop glass: PSX/Lit's lit windows)
  Assets/PSXRacing/EnhancedSrc/TexEnhanced/LakeLure/Tex2/   ENHANCED (2x) colour
  Assets/PSXRacing/HDSrc/TexHD/LakeLure/Tex2/               HD (4x): colour, _normal, _rough, _ao
  Assets/PSXRacing/Art/LakeLure/lure_signs2.png/.json       the sign faces on 1024 x 1024 (power of two)

--proof DIR writes the tile checks: per texture and tier a 3 x 3 repeat, the half-tile offset and an 8 x 8 at
reduced size, and the HD normal map lit across a 3 x 3 repeat. Generic only: no business's name, no brand.
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
ART = os.path.join(ROOT, 'Assets', 'PSXRacing', 'Art')
OUT1 = os.path.join(ART, 'LakeLure', 'Tex2')
OUT2 = os.path.join(ROOT, 'Assets', 'PSXRacing', 'EnhancedSrc', 'TexEnhanced', 'LakeLure', 'Tex2')
OUT4 = os.path.join(ROOT, 'Assets', 'PSXRacing', 'HDSrc', 'TexHD', 'LakeLure', 'Tex2')
for d in (OUT1, OUT2, OUT4): os.makedirs(d, exist_ok=True)
FONT = os.path.join(ROOT, 'tools', 'city', 'fonts', 'Overpass-Variable.ttf')
PROOF = sys.argv[sys.argv.index('--proof') + 1] if '--proof' in sys.argv else None
RNG = np.random.default_rng(20261206)

# ------------------------------------------------------------------ helpers (all on a torus)
def tnoise(h, w, ch, cw, seed, octaves=1):
    """Tileable smooth noise in [0,1]: a ch x cw random grid, bicubic over a 3x3 tiled copy, centre crop."""
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w)); amp = 1.0; tot = 0.0
    for o in range(octaves):
        gh, gw = max(1, ch << o), max(1, cw << o)
        g = r.random((gh, gw)).astype(np.float32)
        big = np.tile(g, (3, 3))
        im = Image.fromarray((big * 255).astype(np.uint8)).resize((w * 3, h * 3), Image.BICUBIC)
        a = np.asarray(im).astype(np.float32)[h:2 * h, w:2 * w] / 255.0
        acc += a * amp; tot += amp; amp *= 0.5
    return acc / tot

def blur_wrap(a, rad):
    """Three wrapped box passes (about a Gaussian), on the torus."""
    if rad <= 0: return a
    r = max(1, int(rad))
    out = a.astype(np.float32)
    for _ in range(3):
        for ax in (0, 1):
            acc = np.zeros_like(out)
            for k in range(-r, r + 1): acc += np.roll(out, k, axis=ax)
            out = acc / (2 * r + 1)
    return out

def box_down(a, k):
    h, w = a.shape[:2]
    if a.ndim == 3: return a.reshape(h // k, k, w // k, k, a.shape[2]).mean(axis=(1, 3))
    return a.reshape(h // k, k, w // k, k).mean(axis=(1, 3))

def to_img(a):
    a = np.clip(a, 0, 1)
    if a.ndim == 2: return Image.fromarray((a * 255 + 0.5).astype(np.uint8), 'L')
    return Image.fromarray((a * 255 + 0.5).astype(np.uint8), 'RGB')

def normal_from_height(hgt, strength):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    n = np.dstack([-gx, gy, np.ones_like(hgt)])   # tangent space, +y up the image (Unity: green up)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5

def ao_from_height(hgt, rad):
    loc = blur_wrap(hgt, rad)
    return np.clip(1.0 - np.maximum(loc - hgt, 0) * 4.0, 0.35, 1.0)

TIERS = {}   # name -> (classic, enhanced, hd) arrays
def save_tiers(name, col_hd, hgt_hd=None, rough_hd=None, nstrength=6.0, classic_div=4):
    """col_hd: HD colour (h, w, 3) in [0,1]; writes HD (+ normal / rough / ao), Enhanced (/2), Classic (/4)."""
    to_img(col_hd).save(os.path.join(OUT4, name + '.png'))
    if hgt_hd is not None:
        to_img(normal_from_height(hgt_hd, nstrength)).save(os.path.join(OUT4, name + '_normal.png'))
        to_img(ao_from_height(hgt_hd, 6)).save(os.path.join(OUT4, name + '_ao.png'))
    if rough_hd is not None: to_img(rough_hd).save(os.path.join(OUT4, name + '_rough.png'))
    enh = box_down(col_hd, classic_div // 2); cla = box_down(col_hd, classic_div)
    to_img(enh).save(os.path.join(OUT2, name + '.png'))
    to_img(cla).save(os.path.join(OUT1, name + '.png'))
    TIERS[name] = (cla, enh, col_hd, hgt_hd)

def grain(h, w, seed, along_x=True, k=1.0):
    """Wood grain streaks along x (or y), tileable."""
    if along_x: g = tnoise(h, w, 48, 3, seed, 2)
    else: g = tnoise(h, w, 3, 48, seed, 2)
    return (g - 0.5) * k

# ------------------------------------------------------------------ the walls (HD 1024 = 4 m, 256 px/m)
S = 1024; PM = S / 4.0

def lap_siding():
    y = np.arange(S)[:, None] * np.ones((1, S)); x = np.ones((S, 1)) * np.arange(S)[None, :]
    course = 0.1 * PM   # 25.6 px
    t = (y % course) / course                     # 0 at the top of a course, 1 at its lap
    hgt = 0.25 + 0.75 * t                         # thicker toward the lap
    shade = 0.80 + 0.20 * t                       # the board catches more light lower down
    lap = (t > 0.88)
    shade = np.where(lap, 0.52, shade)            # the shadow line under the lap
    hgt = np.where(lap, 0.0, hgt)
    # butt joints: one a course at a random x, a dark seam 3 px wide across the course
    ci = (y // course).astype(int)
    jx = RNG.integers(0, S, size=40)
    for c in range(40):
        m = (ci == c) & (np.abs(((x - jx[c] + S / 2) % S) - S / 2) < 1.6)
        shade = np.where(m, 0.55, shade)
    paint = 0.92 + grain(S, S, 11, True, 0.10) + (tnoise(S, S, 8, 8, 12) - 0.5) * 0.06
    v = np.clip(shade * paint, 0, 1)
    col = np.dstack([v, v * 0.995, v * 0.985])
    save_tiers('t2_siding', col, hgt, np.full((S, S), 0.7))

def board_batten():
    x = np.ones((S, 1)) * np.arange(S)[None, :]
    bay = 0.4 * PM; bw = 0.06 * PM
    u = x % bay
    batten = u < bw
    hgt = np.where(batten, 1.0, 0.35)
    # the batten's lit face and its cast shadow on the boards (sun from the left), wide enough to survive the
    # 4x box to Classic; the board joint behind, mid-bay
    shadow = (u >= bw) & (u < bw + 0.025 * PM)
    hilite = u < 0.012 * PM
    gapline = (np.abs(u - bay * 0.5 - bw * 0.5) < 2.5)
    g = grain(S, S, 21, False, 0.16) + (tnoise(S, S, 4, 10, 22) - 0.5) * 0.12
    v = 0.66 + g
    v = np.where(batten, v * 1.12 + 0.05, v)
    v = np.where(hilite, v * 1.10 + 0.04, v)
    v = np.where(shadow, v * 0.50, v)
    v = np.where(gapline, v * 0.45, v)
    col = np.dstack([v, v * 0.97, v * 0.93])
    save_tiers('t2_board', col, hgt, np.full((S, S), 0.8))

def logs():
    y = np.arange(S)[:, None] * np.ones((1, S))
    lh = 0.25 * PM; t = (y % lh) / lh
    chink = (t > 0.90)
    prof = np.sin(np.clip(t / 0.90, 0, 1) * np.pi)                 # the log's round
    hgt = np.where(chink, 0.1, prof)
    light = 0.55 + 0.45 * np.clip(1.0 - np.abs(t / 0.9 - 0.38) * 1.7, 0, 1)
    g = grain(S, S, 31, True, 0.35)
    checks = (tnoise(S, S, 64, 2, 32) > 0.82)                       # drying cracks along the log
    base = np.array([0.62, 0.45, 0.28])
    v = (light + g)[..., None] * base[None, None, :]
    v = np.where(checks[..., None], v * 0.55, v)
    ck = np.array([0.80, 0.77, 0.70]) * (0.85 + (tnoise(S, S, 16, 16, 33) - 0.5) * 0.2)[..., None]
    v = np.where(chink[..., None], ck, v)
    save_tiers('t2_logs', v, hgt, np.full((S, S), 0.85))

def shake():
    y = np.arange(S)[:, None] * np.ones((1, S)); x = np.ones((S, 1)) * np.arange(S)[None, :]
    row = 0.2 * PM; ri = (y // row).astype(int); t = (y % row) / row
    col = np.zeros((S, S, 3)); hgt = np.zeros((S, S))
    base = np.array([0.58, 0.46, 0.36])
    for r in range(20):
        rr = np.random.default_rng(100 + r)
        cuts = [0]
        while cuts[-1] < S:
            cuts.append(cuts[-1] + int(rr.integers(int(0.10 * PM), int(0.26 * PM))))
        cuts[-1] = S
        off = int(rr.integers(0, S))
        m = ri == r
        for a, b in zip(cuts[:-1], cuts[1:]):
            tone = 0.75 + rr.random() * 0.4
            xs = (np.arange(a, b) + off) % S
            col[np.ix_(np.where(m[:, 0])[0], xs)] = base * tone
        # gaps between shakes: dark vertical lines
        for c in cuts[:-1]:
            xs = (np.arange(c - 1, c + 2) + off) % S
            col[np.ix_(np.where(m[:, 0])[0], xs)] *= 0.35
    shade = 0.78 + 0.22 * t; shadow = t > 0.92
    col *= shade[..., None]; col = np.where(shadow[..., None], col * 0.5, col)
    col *= (1.0 + grain(S, S, 41, False, 0.25))[..., None]
    hgt = 0.2 + 0.8 * t
    save_tiers('t2_shake', col, hgt, np.full((S, S), 0.85))

def brick():
    y = np.arange(S)[:, None] * np.ones((1, S)); x = np.ones((S, 1)) * np.arange(S)[None, :]
    ch = S / 60.0; bl = S / 20.0; mort = 0.010 * PM
    ri = (y // ch).astype(int)
    xo = (x + (ri % 2) * bl * 0.5) % S
    bi = (xo // bl).astype(int)
    inm = ((y % ch) < mort) | ((xo % bl) < mort)
    rr = np.random.default_rng(51)
    tones = rr.random((60, 20))
    tone = tones[ri % 60, bi % 20]
    base = np.stack([0.56 + 0.16 * tone, 0.27 + 0.08 * tone, 0.20 + 0.05 * tone], axis=-1)
    base *= (1.0 + (tnoise(S, S, 64, 64, 52) - 0.5) * 0.25)[..., None]
    mortar = np.array([0.72, 0.70, 0.66]) * (0.9 + (tnoise(S, S, 32, 32, 53) - 0.5) * 0.2)[..., None]
    col = np.where(inm[..., None], mortar, base)
    hgt = np.where(inm, 0.0, 1.0)
    save_tiers('t2_brick', col, hgt, np.where(inm, 0.95, 0.8))

def stucco():
    n = tnoise(S, S, 64, 64, 61, 3); blot = tnoise(S, S, 6, 6, 62, 2)
    v = 0.86 + (n - 0.5) * 0.12 + (blot - 0.5) * 0.08
    col = np.dstack([v, v * 0.99, v * 0.97])
    save_tiers('t2_stucco', col, n, np.full((S, S), 0.9), nstrength=3.0)

def stone():
    # fieldstone: wrapped Voronoi cells with mortar between
    rr = np.random.default_rng(71)
    n = 90; pts = rr.random((n, 2)) * S
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    d1 = np.full((S, S), 1e9, np.float32); d2 = np.full((S, S), 1e9, np.float32); idx = np.zeros((S, S), int)
    for i, (px, py) in enumerate(pts):
        dx = np.abs(xx - px); dx = np.minimum(dx, S - dx)
        dy = np.abs(yy - py); dy = np.minimum(dy, S - dy)
        d = np.sqrt(dx * dx * 0.8 + dy * dy * 1.3)
        closer = d < d1
        d2 = np.where(closer, d1, np.minimum(d2, d))
        idx = np.where(closer, i, idx); d1 = np.where(closer, d, d1)
    edge = d2 - d1
    mort = edge < 5.0
    tones = rr.random(n)
    hue = rr.random(n)
    t = tones[idx]; hh = hue[idx]
    base = np.stack([0.46 + 0.22 * t + 0.05 * hh, 0.44 + 0.20 * t, 0.40 + 0.18 * t - 0.04 * hh], axis=-1)
    base *= (1.0 + (tnoise(S, S, 48, 48, 72, 2) - 0.5) * 0.35)[..., None]
    rim = np.clip(edge / 18.0, 0, 1)
    base *= (0.7 + 0.3 * rim)[..., None]
    mortar = np.array([0.55, 0.53, 0.50])
    col = np.where(mort[..., None], mortar * (0.9 + (tnoise(S, S, 32, 32, 73) - 0.5) * 0.2)[..., None], base)
    hgt = np.where(mort, 0.0, np.sqrt(rim))
    save_tiers('t2_stone', col, hgt, np.full((S, S), 0.9))

def metal():
    # the roof's tile is 2.5 m: 6 standing seams a tile (0.42 m)
    x = np.ones((S, 1)) * np.arange(S)[None, :]
    pan = S / 6.0; u = x % pan
    seam = u < 6.0
    hl = (u >= 6.0) & (u < 9.0); sh = (u > pan - 3.0)
    can = tnoise(S, S, 2, 6, 81, 2)   # oil-canning
    v = 0.74 + (can - 0.5) * 0.10
    v = np.where(seam, 0.90, v); v = np.where(hl, 0.98, v); v = np.where(sh, 0.55, v)
    v = v + (tnoise(S, S, 64, 8, 82) - 0.5) * 0.04
    col = np.dstack([v, v, v * 1.01])
    hgt = np.where(seam, 1.0, 0.2 + can * 0.1)
    save_tiers('t2_metal', col, hgt, np.where(seam, 0.3, 0.4))

def shingle():
    # architectural asphalt shingle, the roof's tile is 3 m: 20 courses (0.15 m). FIX 12-06 (review: "a conspicuous
    # diagonal chevron of dark tabs" in a 3x3 - every course was the one below shifted by 0.37 of a tab, so joints
    # and dark tabs marched up the roof in lines): each course now has its OWN run of tabs, 0.6-1.4 x 0.33 m wide,
    # at its own random offset, every joint at least a quarter tab from the joints of the course below (course 19
    # from course 0 too: the wrap); tones random per tab. On the torus: each course's joints wrap at S.
    y = np.arange(S)[:, None] * np.ones((1, S)); x = np.ones((S, 1)) * np.arange(S)[None, :]
    rows = 20
    row = S / float(rows); ri = (y // row).astype(int); t = (y % row) / row
    tab = S / 9.0
    rr = np.random.default_rng(93)
    def far_enough(js, other):
        d = np.abs(js[:, None] - other[None, :]); d = np.minimum(d, S - d)
        return d.min() > 0.25 * tab
    joints = []
    for r in range(rows):
        for _ in range(500):
            widths = rr.uniform(0.6, 1.4, 16) * tab
            k = int(np.searchsorted(np.cumsum(widths), S)) + 1
            ws = widths[:k] * (S / widths[:k].sum())
            js = np.sort((rr.uniform(0, S) + np.concatenate([[0.0], np.cumsum(ws)[:-1]])) % S)
            if r > 0 and not far_enough(js, joints[-1]): continue
            if r == rows - 1 and not far_enough(js, joints[0]): continue
            break
        joints.append(js)
    tone = np.zeros((S, S)); slot = np.zeros((S, S), dtype=bool)
    for r in range(rows):
        band = ri == r
        js = joints[r]
        xs = x[band]
        tid = (np.searchsorted(js, xs, side='right') - 1) % len(js)
        tone[band] = rr.random(len(js))[tid]
        slot[band] = ((xs[:, None] - js[None, :]) % S < 3.0).any(axis=1)
    base = np.stack([0.24 + 0.16 * tone, 0.22 + 0.14 * tone, 0.21 + 0.12 * tone], axis=-1)
    gran = (tnoise(S, S, 256, 256, 92) - 0.5) * 0.18
    base *= (1.0 + gran)[..., None]
    shadow = t > 0.86
    col = np.where(slot[..., None], base * 0.45, base)
    col = np.where(shadow[..., None], col * 0.55, col)
    col *= (0.85 + 0.15 * t)[..., None]
    hgt = np.where(shadow | slot, 0.0, 0.3 + 0.7 * t)
    save_tiers('t2_shingle', col, hgt, np.full((S, S), 0.95))

def trim():
    s = 256   # HD 256 = 1 m
    v = 0.93 + grain(s, s, 101, False, 0.08) + (tnoise(s, s, 6, 6, 102) - 0.5) * 0.04
    col = np.dstack([v, v, v * 0.99])
    save_tiers('t2_trim', col, None, np.full((s, s), 0.6))

def polewood():
    s = 512   # u along the pole (2 m a repeat), v round it
    g = grain(s, s, 111, True, 0.55)
    cracks = tnoise(s, s, 40, 3, 112) > 0.84
    v = 0.36 + g * 0.5
    col = np.dstack([v * 1.0, v * 0.80, v * 0.62])
    col = np.where(cracks[..., None], col * 0.5, col)
    save_tiers('t2_polewood', col, None, np.full((s, s), 0.9))

def shutter():
    w, h = 256, 512
    col = np.full((h, w, 3), 0.80)
    y = np.arange(h)[:, None] * np.ones((1, w)); x = np.ones((h, 1)) * np.arange(w)[None, :]
    frame = (x < 22) | (x > w - 23) | (y < 22) | (y > h - 23) | (np.abs(y - h * 0.5) < 9)
    lou = ((y % 22) / 22.0)
    louv = 0.55 + 0.45 * lou
    v = np.where(frame, 0.88, louv * 0.85)
    v = np.where(((y % 22) < 3) & ~frame, 0.35, v)
    v = v * (1.0 + grain(h, w, 121, False, 0.06))
    save_tiers('t2_shutter', np.dstack([v, v, v]))

def awnings():
    """Striped canvas awnings over shopfronts: HD 512 = 2 m (0.2 m stripes along u), three colourways."""
    s = 512
    x = np.ones((s, 1)) * np.arange(s)[None, :]
    stripe = ((x // (s / 10)) % 2 == 0)
    weave = 1.0 + (tnoise(s, s, 128, 128, 151) - 0.5) * 0.10 + grain(s, s, 152, True, 0.05)
    edge = (np.abs((x % (s / 10)) - 0.5) < 1.5)
    for name, c in (('green', (0.16, 0.42, 0.26)), ('red', (0.62, 0.14, 0.12)), ('blue', (0.14, 0.26, 0.52))):
        col = np.where(stripe[..., None], np.array(c)[None, None, :], np.array([0.93, 0.91, 0.85])[None, None, :])
        col = col * weave[..., None]
        col = np.where(edge[..., None], col * 0.8, col)
        save_tiers('t2_awning_' + name, col)

def lampglass():
    w = 256
    y = np.arange(w)[:, None] * np.ones((1, w)); x = np.ones((w, 1)) * np.arange(w)[None, :]
    r = np.sqrt((x - w / 2) ** 2 + ((y - w * 0.55) * 0.8) ** 2) / (w / 2)
    v = np.clip(1.0 - r * 0.35, 0, 1)
    col = np.dstack([0.98 * v + 0.02, 0.86 * v + 0.02, 0.58 * v + 0.02])
    seed = (tnoise(w, w, 16, 16, 131) - 0.5) * 0.06   # seeded (bubbled) glass
    col = np.clip(col + seed[..., None], 0, 1)
    save_tiers('t2_lampglass', col)
    to_img(np.ones((64, 64, 3))).save(os.path.join(OUT1, 't2_lampglass_night.png'))

# ------------------------------------------------------------------ the openings atlas (grid 2048 x 1024)
def openings():
    K = 2   # HD = 2x the grid: 4096 x 2048
    GW, GH = 2048 * K, 1024 * K
    im = Image.new('RGB', (GW, GH), (120, 112, 100)); d = ImageDraw.Draw(im)
    nm = Image.new('RGB', (GW, GH), (0, 0, 0)); dn = ImageDraw.Draw(nm)
    rr = np.random.default_rng(141)
    def R(x0, y0, x1, y1): return [int(x0 * K), int(y0 * K), int(x1 * K), int(y1 * K)]
    def glass(x0, y0, x1, y1, shop=False, curtain=None):
        # dark glass reflecting the sky: lighter at the top, a soft diagonal sheen
        for yy in range(int(y0 * K), int(y1 * K)):
            f = (yy - y0 * K) / max(1, (y1 - y0) * K)
            c = (int(70 + 60 * (1 - f)), int(84 + 62 * (1 - f)), int(96 + 66 * (1 - f)))
            d.line([(int(x0 * K), yy), (int(x1 * K) - 1, yy)], fill=c)
        w = (x1 - x0) * K
        d.polygon([(x0 * K + w * 0.22, y0 * K), (x0 * K + w * 0.40, y0 * K), (x0 * K + w * 0.12, y1 * K - 1), (x0 * K, y1 * K - 1)], fill=(150, 165, 175))
        if curtain:
            cx0, cx1, ccol = curtain
            d.rectangle(R(x0 + (x1 - x0) * cx0, y0, x0 + (x1 - x0) * cx1, y1), fill=ccol)
        # ONE id a cell (a window, a door, a shopfront), never a pane: PSX/Lit decides lit or dark by it, and a
        # window must never be half lit
        dn.rectangle(R(x0, y0, x1, y1), fill=(255, cell_id[0], 255 if shop else 0))
    # ---- windows: 4 cells 256 x 384 (grid) on the top-left
    WIN = [((246, 246, 240), 3, 2, 3, 2), ((52, 90, 64), 2, 1, 2, 1), ((196, 200, 204), 1, 1, 1, 1), ((104, 70, 44), 2, 2, 2, 2)]
    cell_id = [1]
    for k, (fc, ux, uy, lx, ly) in enumerate(WIN):
        cell_id[0] = 31 + 40 * k
        x0, y0, x1, y1 = k * 256, 0, k * 256 + 256, 384
        d.rectangle(R(x0, y0, x1, y1), fill=fc)
        st = 16; mid = 192
        casement = k == 3
        for (sy0, sy1, nx, ny) in ((y0 + st, mid - 6, ux, uy), (mid + 6, y1 - st, lx, ly)):
            gx0, gx1 = x0 + st, x1 - st
            if casement and sy0 > mid: gy = sy0
            pw = (gx1 - gx0) / nx; ph = (sy1 - sy0) / ny
            for i in range(nx):
                for j in range(ny):
                    mu = 5 if nx > 1 or ny > 1 else 0
                    a0, b0 = gx0 + i * pw + (mu if i > 0 else 0), sy0 + j * ph + (mu if j > 0 else 0)
                    a1, b1 = gx0 + (i + 1) * pw - (mu if i < nx - 1 else 0), sy0 + (j + 1) * ph - (mu if j < ny - 1 else 0)
                    cur = None
                    if k == 0 and rr.random() < 0.5: cur = (0.0, 0.28, (226, 214, 186))
                    if k == 2 and sy0 < mid: cur = (0.0, 1.0, (232, 224, 204)) if False else None
                    glass(a0, b0, a1, b1, curtain=cur)
            if k == 2 and sy0 < mid:   # a blind half down the top sash
                d.rectangle(R(gx0, sy0, gx1, sy0 + (sy1 - sy0) * 0.55), fill=(224, 216, 196))
                for yy in range(int(sy0), int(sy0 + (sy1 - sy0) * 0.55), 6): d.line([(gx0 * K, yy * K), (gx1 * K, yy * K)], fill=(196, 188, 170), width=K)
        d.rectangle(R(x0, mid - 7, x1, mid + 7), fill=tuple(int(c * 0.9) for c in fc))
        d.rectangle(R(x0, y0, x1, y1), outline=tuple(int(c * 0.6) for c in fc), width=3 * K)
    # ---- doors: 4 cells 256 x 384 (grid) under the windows
    DOOR = [(246, 246, 240), (46, 86, 58), (110, 74, 46), (150, 44, 40)]
    for k, dc in enumerate(DOOR):
        cell_id[0] = 47 + 40 * k
        x0, y0, x1, y1 = k * 256, 384, k * 256 + 256, 768
        d.rectangle(R(x0, y0, x1, y1), fill=dc)
        dk = tuple(int(c * 0.72) for c in dc); lt = tuple(min(255, int(c * 1.12)) for c in dc)
        if k == 0:   # six panels
            for i in range(2):
                for j, (ya, yb) in enumerate(((y0 + 22, y0 + 112), (y0 + 132, y0 + 262), (y0 + 282, y1 - 22))):
                    xa, xb = x0 + 26 + i * 108, x0 + 122 + i * 108
                    d.rectangle(R(xa, ya, xb, yb), fill=dk); d.rectangle(R(xa + 6, ya + 6, xb - 6, yb - 6), fill=lt)
        elif k == 1:  # half glass, nine lites
            for i in range(3):
                for j in range(3):
                    glass(x0 + 30 + i * 66, y0 + 26 + j * 56, x0 + 90 + i * 66, y0 + 76 + j * 56)
            d.rectangle(R(x0 + 28, y0 + 214, x1 - 28, y1 - 24), fill=dk); d.rectangle(R(x0 + 40, y0 + 226, x1 - 40, y1 - 36), fill=lt)
        elif k == 2:  # planks and strap hinges
            for i in range(6): d.line([(int((x0 + 8 + i * 41) * K), y0 * K), (int((x0 + 8 + i * 41) * K), y1 * K)], fill=dk, width=3 * K)
            for yy in (y0 + 60, y1 - 70): d.rectangle(R(x0 + 10, yy, x0 + 150, yy + 12), fill=(36, 34, 32))
        else:  # motel: flush, a peephole, a brass number plate (blank)
            d.rectangle(R(x0 + 14, y0 + 14, x1 - 14, y1 - 14), outline=dk, width=3 * K)
            d.rectangle(R(x0 + 104, y0 + 70, x0 + 152, y0 + 100), fill=(196, 160, 70))
            d.ellipse(R(x0 + 122, y0 + 116, x0 + 134, y0 + 128), fill=(40, 40, 40))
        d.ellipse(R(x1 - 52, y0 + 200, x1 - 34, y0 + 218), fill=(200, 170, 80))
        d.rectangle(R(x0, y0, x1, y1), outline=tuple(int(c * 0.55) for c in dc), width=4 * K)
    # ---- the left half's foot (y 768-1024): plain painted board, unused
    d.rectangle(R(0, 768, 1024, 1024), fill=(200, 196, 186))
    # ---- shopfronts: 6 cells 512 x 340 on the right half
    SHOP = [((40, 86, 56), 'c', 'wood'), ((140, 36, 32), 'l', 'brick'), ((30, 30, 32), 'r', 'low'),
            ((236, 234, 226), 'c', 'wood'), ((96, 64, 40), 'c', 'logs'), ((36, 66, 120), 'cc', 'wood')]
    GOODS = [(196, 60, 50), (230, 190, 70), (70, 120, 170), (90, 150, 90), (220, 220, 210), (150, 100, 60), (180, 120, 170)]
    for k, (fc, door, kick) in enumerate(SHOP):
        cell_id[0] = 23 + 37 * k
        col_, row_ = k % 2, k // 2
        x0, y0 = 1024 + col_ * 512, row_ * 340
        x1, y1 = x0 + 512, y0 + 340
        d.rectangle(R(x0, y0, x1, y1), fill=fc)
        dk = tuple(int(c * 0.7) for c in fc)
        # transom band
        tb = y0 + 46
        for i in range(8 if k == 3 else 4):
            n = 8 if k == 3 else 4
            glass(x0 + 14 + i * (484 / n) + 3, y0 + 12, x0 + 14 + (i + 1) * (484 / n) - 3, tb - 6, shop=True)
        # the door's place
        dw = 92
        if door == 'c': ds = [x0 + 256 - dw / 2]
        elif door == 'l': ds = [x0 + 40]
        elif door == 'r': ds = [x1 - 40 - dw]
        else: ds = [x0 + 256 - dw, x0 + 256]
        kickH = 70 if kick != 'low' else 34
        ky = y1 - 12 - kickH
        # display windows between the doors
        spans = []; cur = x0 + 14
        for dx in sorted(ds):
            if dx - cur > 30: spans.append((cur, dx - 8))
            cur = dx + dw + 8
        if x1 - 14 - cur > 30: spans.append((cur, x1 - 14))
        for (a, b) in spans:
            nmull = max(1, int(round((b - a) / 120)))
            pw = (b - a) / nmull
            for i in range(nmull):
                ga, gb = a + i * pw + (4 if i else 0), a + (i + 1) * pw - (4 if i < nmull - 1 else 0)
                glass(ga, tb, gb, ky - 6, shop=True)
                # what is in the window: shelves of goods, a table, a hanging something
                sy = ky - 40
                d.rectangle(R(ga + 4, sy, gb - 4, sy + 5), fill=(120, 100, 80))
                for gx in range(int(ga + 10), int(gb - 16), 16):
                    c = GOODS[int(rr.integers(0, len(GOODS)))]; gh = int(rr.integers(10, 26))
                    d.rectangle(R(gx, sy - gh, gx + 11, sy), fill=c)
                if rr.random() < 0.6:
                    hx = ga + (gb - ga) * rr.uniform(0.2, 0.7)
                    d.rectangle(R(hx, tb + 18, hx + 26, tb + 70), fill=GOODS[int(rr.integers(0, len(GOODS)))])
                    d.line([(int((hx + 13) * K), int(tb * K)), (int((hx + 13) * K), int((tb + 18) * K))], fill=(40, 40, 40), width=K)
        # kick plates
        kc = (150, 70, 50) if kick == 'brick' else (110, 80, 54) if kick in ('wood', 'logs') else dk
        d.rectangle(R(x0 + 14, ky, x1 - 14, y1 - 12), fill=kc)
        if kick == 'brick':
            for yy in range(int(ky), int(y1 - 12), 9): d.line([(int((x0 + 14) * K), yy * K), (int((x1 - 14) * K), yy * K)], fill=(196, 180, 160), width=K)
        elif kick in ('wood', 'logs'):
            for xx in range(int(x0 + 14), int(x1 - 14), 60): d.rectangle(R(xx + 6, ky + 8, xx + 54, y1 - 20), outline=tuple(int(c * 0.7) for c in kc), width=2 * K)
        # doors: a glass door with a push bar
        for dx in ds:
            d.rectangle(R(dx, tb, dx + dw, y1 - 10), fill=dk)
            glass(dx + 10, tb + 10, dx + dw - 10, y1 - 70, shop=True)
            d.rectangle(R(dx + 10, y1 - 62, dx + dw - 10, y1 - 20), fill=tuple(int(c * 0.85) for c in dk))
            d.rectangle(R(dx + 14, y0 + 200, dx + dw - 14, y0 + 206), fill=(200, 190, 150))
        d.rectangle(R(x0, y0, x1, y1), outline=dk, width=5 * K)
    hd = np.asarray(im).astype(np.float32) / 255.0
    to_img(hd).save(os.path.join(OUT4, 't2_openings.png'))
    to_img(box_down(hd, 2)).save(os.path.join(OUT2, 't2_openings.png'))
    to_img(box_down(hd, 4)).save(os.path.join(OUT1, 't2_openings.png'))
    nmask = nm.resize((GW // 4, GH // 4), Image.NEAREST)
    nmask.save(os.path.join(OUT1, 't2_openings_night.png'))
    TIERS['t2_openings'] = (box_down(hd, 4), box_down(hd, 2), hd, None)

# ------------------------------------------------------------------ signs on 1024 x 1024
def signs():
    W, H = 1024, 1024
    A = Image.new('RGBA', (W, H), (0, 0, 0, 0)); D = ImageDraw.Draw(A)
    rects = {}; cur = [4, 4, 0]
    def font(px, bold=True):
        f = ImageFont.truetype(FONT, px)
        try: f.set_variation_by_name('Bold' if bold else 'Regular')
        except Exception: pass
        return f
    def place(name, w, h, draw):
        if cur[0] + w > W - 4: cur[0] = 4; cur[1] += cur[2] + 4; cur[2] = 0
        x, y = cur[0], cur[1]; cur[0] += w + 4; cur[2] = max(cur[2], h)
        draw(x, y, w, h); rects[name] = [x / W, 1 - (y + h) / H, w / W, h / H]
    def centred(x, y, w, text, f, fill, yy):
        tw = D.textlength(text, font=f); D.text((x + (w - tw) / 2, y + yy), text, font=f, fill=fill)
    def board(x, y, w, h, bg, edge, rad=6):
        D.rounded_rectangle([x, y, x + w - 1, y + h - 1], radius=rad, fill=edge)
        D.rounded_rectangle([x + 4, y + 4, x + w - 5, y + h - 5], radius=max(1, rad - 3), fill=bg)
    WHITE, BLACK = (246, 246, 240, 255), (16, 16, 16, 255)
    for mph in (35, 25, 20):
        def dr(x, y, w, h, mph=mph):
            board(x, y, w, h, WHITE, BLACK, 8)
            centred(x, y, w, 'SPEED', font(26), BLACK, 10); centred(x, y, w, 'LIMIT', font(26), BLACK, 40)
            centred(x, y, w, str(mph), font(60), BLACK, 70)
        place('speed%d' % mph, 112, 140, dr)
    GREEN, BROWN, CREAM = (0, 104, 68, 255), (92, 58, 36, 255), (244, 236, 214, 255)
    def village(x, y, w, h):
        board(x, y, w, h, GREEN, WHITE, 10)
        centred(x, y, w, 'CHIMNEY ROCK', font(38), WHITE, 12); centred(x, y, w, 'VILLAGE LIMITS', font(38), WHITE, 56)
    place('village', 336, 112, village)
    def park(x, y, w, h):
        board(x, y, w, h, BROWN, CREAM, 10)
        centred(x, y, w, 'CHIMNEY ROCK', font(36), CREAM, 10); centred(x, y, w, 'STATE PARK', font(36), CREAM, 50)
        ax, ay = x + w / 2, y + 112; D.polygon([(ax - 60, ay), (ax - 26, ay - 18), (ax - 26, ay + 18)], fill=CREAM); D.rectangle([ax - 28, ay - 7, ax + 60, ay + 7], fill=CREAM)
    place('park', 336, 140, park)
    for route, way in (('US 64', 'WEST'), ('US 74A', 'WEST'), ('NC 9', 'NORTH'), ('US 64', 'EAST'), ('US 74A', 'EAST'), ('NC 9', 'SOUTH')):
        def dr(x, y, w, h, route=route, way=way):
            board(x, y, w, h, WHITE, BLACK, 6)
            centred(x, y, w, way, font(26), BLACK, 8); centred(x, y, w, route, font(40 if len(route) < 6 else 34), BLACK, 46)
        place('route_%s_%s' % (route.replace(' ', ''), way), 140, 98, dr)
    def byway(x, y, w, h):
        board(x, y, w, h, (26, 92, 120, 255), WHITE, 8)
        centred(x, y, w, 'NC SCENIC', font(26), WHITE, 10); centred(x, y, w, 'BYWAY', font(36), WHITE, 40)
    place('byway', 168, 98, byway)
    YEL = (250, 204, 21, 255)
    def ped(x, y, w, h):
        c = (x + w / 2, y + h / 2)
        D.polygon([(c[0], y + 2), (x + w - 2, c[1]), (c[0], y + h - 2), (x + 2, c[1])], fill=BLACK)
        D.polygon([(c[0], y + 9), (x + w - 9, c[1]), (c[0], y + h - 9), (x + 9, c[1])], fill=YEL)
        D.ellipse([c[0] - 8, c[1] - 45, c[0] + 8, c[1] - 29], fill=BLACK)
        D.line([(c[0], c[1] - 28), (c[0] - 4, c[1] + 5)], fill=BLACK, width=10)
        D.line([(c[0] - 4, c[1] + 4), (c[0] - 19, c[1] + 36)], fill=BLACK, width=9); D.line([(c[0] - 4, c[1] + 4), (c[0] + 16, c[1] + 36)], fill=BLACK, width=9)
        D.line([(c[0] - 2, c[1] - 19), (c[0] - 22, c[1] - 2)], fill=BLACK, width=7); D.line([(c[0] - 2, c[1] - 19), (c[0] + 19, c[1] - 5)], fill=BLACK, width=7)
    place('ped', 140, 140, ped)
    def inlane(x, y, w, h):
        board(x, y, w, h, WHITE, BLACK, 4)
        centred(x, y, w, 'STATE LAW', font(18), BLACK, 8); D.rectangle([x + 9, y + 31, x + w - 9, y + 61], fill=(200, 30, 30, 255))
        centred(x, y, w, 'YIELD', font(21), WHITE, 33); centred(x, y, w, 'TO', font(18), BLACK, 66); centred(x, y, w, 'PEDESTRIANS', font(15), BLACK, 89)
    place('inlane', 112, 120, inlane)
    for town in ('LAKE LURE', 'BAT CAVE'):
        def dr(x, y, w, h, town=town):
            board(x, y, w, h, GREEN, WHITE, 10); centred(x, y, w, town, font(46), WHITE, 18)
        place('town_' + town.replace(' ', ''), 280, 84, dr)
    def stripes(x, y, w, h):
        # drawn on its own sheet and pasted, so no stripe spills onto the face beside it
        T = Image.new('RGBA', (w, h), (250, 250, 244, 255)); TD = ImageDraw.Draw(T)
        for k in range(-h, w + h, 36):
            TD.polygon([(k, h), (k + 18, h), (k + 18 + h, 0), (k + h, 0)], fill=(244, 110, 20, 255))
        TD.rectangle([0, 0, w - 1, h - 1], outline=(30, 30, 30, 255), width=2)
        A.paste(T, (x, y))
    place('barricade', 448, 42, stripes)
    def closed(x, y, w, h):
        board(x, y, w, h, WHITE, BLACK, 6); centred(x, y, w, 'ROAD', font(36), BLACK, 4); centred(x, y, w, 'CLOSED', font(36), BLACK, 44)
    place('closed', 196, 92, closed)
    SHOPS = ['GEMS', 'CAFE', 'GIFTS', 'LODGE', 'ICE CREAM', 'FUDGE', 'OUTFITTERS', 'GALLERY', 'ANTIQUES', 'BBQ', 'GENERAL STORE',
             'CABINS', 'RIVER LODGE', 'TACOS', 'COFFEE', 'TAVERN', 'MOTEL', 'BAKERY', 'TUBING', 'CRAFTS', 'PIZZA', 'MARINA', 'BOAT RENTALS', 'INN']
    STYLES = [((70, 44, 26, 255), (240, 226, 190, 255)), ((240, 232, 210, 255), (40, 70, 52, 255)), ((32, 58, 44, 255), (236, 222, 180, 255)),
              ((128, 34, 30, 255), (246, 236, 214, 255)), ((236, 230, 214, 255), (120, 40, 30, 255))]
    for k, name in enumerate(SHOPS):
        def dr(x, y, w, h, name=name, k=k):
            bg, fg = STYLES[k % len(STYLES)]
            board(x, y, w, h, bg, (40, 28, 20, 255), 6)
            f = font(36)
            while D.textlength(name, font=f) > w - 22: f = font(f.size - 2)
            centred(x, y, w, name, f, fg, (h - f.size) / 2 - 5)
        place('shop%02d' % k, 252, 56, dr)
    used = cur[1] + cur[2]
    assert used <= H, 'the sign faces overflow 1024: %d' % used
    A.save(os.path.join(ART, 'LakeLure', 'lure_signs2.png'))
    names = list(rects.keys())
    json.dump({'note': 'uv rect (u, v, w, h; v from the bottom) of each named face in lure_signs2.png (1024 x 1024), four floats per name', 'shops': SHOPS,
               'names': names, 'uv': [round(v, 6) for n in names for v in rects[n]]},
              open(os.path.join(ART, 'LakeLure', 'lure_signs2.json'), 'w'))
    return used

# ------------------------------------------------------------------ tile checks
def proof(dirp):
    os.makedirs(dirp, exist_ok=True)
    TILE = ['t2_siding', 't2_board', 't2_logs', 't2_shake', 't2_brick', 't2_stucco', 't2_stone', 't2_metal', 't2_shingle', 't2_trim', 't2_polewood', 't2_awning_green', 't2_awning_red', 't2_awning_blue']
    for tier, ti in (('classic', 0), ('enhanced', 1), ('hd', 2)):
        cells = []
        for n in TILE:
            a = TIERS[n][ti]
            img = to_img(a)
            w, h = img.size
            rep = Image.new('RGB', (w * 3, h * 3))
            for i in range(3):
                for j in range(3): rep.paste(img, (i * w, j * h))
            half = to_img(np.roll(np.roll(a, h // 2, axis=0), w // 2, axis=1))
            big = Image.new('RGB', (w * 8, h * 8))
            for i in range(8):
                for j in range(8): big.paste(img, (i * w, j * h))
            big = big.resize((384, 384), Image.BOX)
            cells.append((n, rep.resize((384, 384), Image.NEAREST if tier == 'classic' else Image.BOX), half.resize((256, 256), Image.NEAREST if tier == 'classic' else Image.BOX), big))
        sheet = Image.new('RGB', (384 + 256 + 384 + 40, len(cells) * 404 + 40), (24, 24, 24)); dd = ImageDraw.Draw(sheet)
        dd.text((8, 8), f'LAKE LURE TOWN 2 tile check, {tier.upper()} tier: 3x3 repeat | half-tile offset | 8x8 at reduced size (unmarked)', fill=(255, 220, 0))
        for k, (n, rep, half, big) in enumerate(cells):
            y = 40 + k * 404
            dd.text((8, y), n, fill=(255, 255, 255))
            sheet.paste(rep, (8, y + 16)); sheet.paste(half, (400, y + 16)); sheet.paste(big, (664, y + 16))
        sheet.save(os.path.join(dirp, f'tilecheck_{tier}.jpg'), quality=88)
    # the HD normal maps lit (a low sun from the upper left) across a 3 x 3 repeat
    L = np.array([-0.5, 0.55, 0.67]); L /= np.linalg.norm(L)
    lit = []
    for n in TILE:
        hgt = TIERS[n][3]
        if hgt is None: continue
        nrm = normal_from_height(hgt, 6.0) * 2 - 1
        v = np.clip((nrm * L[None, None, :]).sum(axis=2), 0, 1)
        img = to_img(v)
        w, h = img.size
        rep = Image.new('L', (w * 3, h * 3))
        for i in range(3):
            for j in range(3): rep.paste(img, (i * w, j * h))
        lit.append((n, rep.resize((384, 384), Image.BOX)))
    sheet = Image.new('RGB', (4 * 392 + 8, ((len(lit) + 3) // 4) * 410 + 40), (24, 24, 24)); dd = ImageDraw.Draw(sheet)
    dd.text((8, 8), 'HD normal maps decoded and lit (sun upper left), 3x3 repeat', fill=(255, 220, 0))
    for k, (n, rep) in enumerate(lit):
        x, y = 8 + (k % 4) * 392, 40 + (k // 4) * 410
        dd.text((x, y), n, fill=(255, 255, 255)); sheet.paste(rep.convert('RGB'), (x, y + 16))
    sheet.save(os.path.join(dirp, 'tilecheck_hd_normals_lit.jpg'), quality=88)
    # the openings atlas, Classic, as the scene binds it, and its night mask
    to_img(TIERS['t2_openings'][0]).save(os.path.join(dirp, 'openings_classic.png'))

if __name__ == '__main__':
    lap_siding(); board_batten(); logs(); shake(); brick(); stucco(); stone(); metal(); shingle(); trim(); polewood(); shutter(); lampglass(); awnings()
    openings()
    used = signs()
    if PROOF: proof(PROOF)
    print('wrote', len(os.listdir(OUT1)), 'classic textures,', len(os.listdir(OUT2)), 'enhanced,', len(os.listdir(OUT4)), 'hd; sign sheet rows to y', used)

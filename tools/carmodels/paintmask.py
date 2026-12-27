#!/usr/bin/env python3
"""PAINT MIX (paint-1224): the finer paint mask a MIXED colour is drawn through, for the shells that need one.

    py tools/carmodels/paintmask.py --hd <folder of <shell>__<livery>_hd.png> --lamps <folder of <shell>_lightmask_hd.png>
                                    --exact <folder of <shell>_matmask_hd.png> [--only shell,shell] [--sheet <folder for pictures>]

The shipped material mask is 512x256 and its paint ends a texel or two short of every seam, window and lamp. Nobody sees
that while the sheet's own colour stands on both sides. In a mix the rest stays in the OLD colour: a yellow line round
the window of a black car. This grows the paint channel, on the HD sheet, over the texels that carry the sheet's own
paint colour: step by step from the paint that is there (so it never jumps a dark recess to a plate or a lamp), and for
a paint no lamp or trim has (blue, green, yellow) over whole patches the mask forgot. Lamps (the lamp control map,
and every compact patch that is not the paint's colour), glass and metal are never entered.

THE EDGE (carfix145, owner 12-26: "a white line of paint around the third brake light on the 180sx Type x after changing paint from white
to red"). The masks were 512 or 1024 wide and soft, the sheet is 2048 and sharp: beside a lamp, a marker or a vent the last three or four
texels of paint stood outside the mask by a part and kept that part of their OLD colour, on every car. Now EVERY shell that can wear a mix
has a mask as large as its sheet (exact()): first the paint goes up to where the sheet itself changes colour, then the texels the artist drew
half paint, half lamp get just that share. The paint shader splits such a texel into its two colours (PSXCarPaint.shader, PAINT MIX), and
the mask has mips and the sheet's own filter, so that the split holds at every distance.

It writes Resources/CarMatMask/<shell>_paintmask.png at the sheet's own size: glass, metal and trim as in the shipped mask, the paint
channel finer. Only a car in a MIXED colour loads it (PaintMix.cs): every other car reads what it read before.
Run it after paintref.py. --exact starts from the delivered 2048x1024 mask instead of the shipped 512x256 one (fastback_96, the
Type X: tools/carmodels/converted/fastback_96_v20, its HD files as they stand in PSXHDStage/carhd or the CARS folder).
"""
import argparse, glob, os, re, sys, uuid
import numpy as np
from PIL import Image
from scipy import ndimage as nd
from paintref import P, W, lin, surface, tap

# The cars whose shipped mask leaves painted places out (looked at one by one, 12-24): one() grows their paint before its edge is made exact.
# coupe_88 has no shipped mask at all. Every other shell's mask has all its paint and only its EDGES are made exact (plain()): grown freely, a
# finer mask took a turn signal or a side marker along (roadster_na_popup, longnose_71, rx7_fd_93, 12-24).
FINER = "midship_coupe flatsix_coupe flatsix_coupe_87 rotary_coupe_87 rally_coupe_98 coupe_99 pony_coupe_67 civic_eg coupe_88 hatch_83_popup hatch_76 sedan_98 fastback_96".split()
# Painted parts a delivered mask leaves out, as boxes of the 2048x1024 sheet (x0 y0 x1 y1). By name only: on a white sheet a
# plate or a lens has the paint's colour too. fastback_96 (Type X v20): the top of the rear bumper, a white line on a black car.
# rally_coupe_98: the two slats of the hood vents, which the shipped mask calls trim (they stayed blue on a white car).
PATCH = {'fastback_96': [(22, 967, 482, 1016)], 'rally_coupe_98': [(1784, 874, 1936, 956)]}
# Where a pane of glass is cut at the car's middle and a painted patch lies right beside the cut: nothing grows in here, or a
# dark line runs down the middle of the glass (coupe_88 has no glass class in a mask that would stop it: windshield, rear window).
CUT = {'coupe_88': [(150, 250, 274, 260), (538, 250, 710, 260)]}
# A coloured line as thin as a few texels lies against the paint (hatch_76: the red stripe round the grille): the mask is as large as the
# sheet and the line's own texels are held out of it.
STRIPE = ('hatch_76',)
# A black panel the shipped mask calls paint: it took a dark shade of every mixed colour (pony_fastback_69: the flat black hood was brown on a
# yellow car, 12-25). The sheet itself says what it is, alpha one half = flat: those texels are moved from paint to trim, nothing is grown.
BLACK = 'pony_fastback_69',
STEPS = 9, 40      # HD texels the paint may grow at an edge: a white, grey or black sheet; a strong colour (its border is clear)
REACH = 14         # exact(): so many texels beyond its base a mask may follow the paint's own colour up to a lamp, a marker, a vent


def fixed_trim(k, refs, hd, size):
    """The light texels no factory colour ever changes (a chrome strip): told by the car's own sheets, one per livery. The sheets
    are c = q * paint + rest, texel by texel; q * paint / c is the share of a texel's light that is paint. None for one livery."""
    if len(refs) < 2: return None
    c = np.stack([lin(np.asarray(Image.open(os.path.join(hd, f'{k}__{l}_hd.png')).convert('RGB').resize(size))) for l, *_ in refs]); p = np.stack([q[1] for q in refs])
    dp = p - p.mean(0); q = ((c - c.mean(0)) * dp[:, None, None]).sum((0, 3)) / (dp ** 2).sum()
    t = c[0] @ W; share = q * (p[0] @ W) / np.maximum(t, 1e-4)
    return (share < .35) & (t > .15 * (p[0] @ W))


def exact(inside, c, own, shut, lamp, base):
    """The paint channel, exact. inside: what is paint (bool); c: the sheet, linear; own: texels in the paint's colour; shut: never paint; lamp: the lamp map; base: the delivered mask. First the paint is followed, texel by
    texel, over what has its colour just there; then every texel at its border is split into the paint beside it and what lies on the
    other side: the share of paint in it is the mask."""
    core = nd.binary_erosion(inside, iterations=4) & own; core = core if core.any() else inside
    near = c[tuple(nd.distance_transform_edt(~core, return_distances=False, return_indices=True))]      # the paint's colour just there
    like = (np.abs(c - near).max(2) < .10 * near.max(2) + .004) & ~shut
    # beside a strong paint every grey thing can be told exactly: colour = share x paint + grey (chrome strips, handles, badges)
    g1 = near.max(2); strong = near.min(2) < .5 * g1; d = near - near.mean(2, keepdims=True)
    share = (c * d).sum(2) / np.maximum((d * d).sum(2), 1e-9); grey = (c - share[..., None] * near).mean(2)
    clean = strong & (np.abs(c - share[..., None] * near - grey[..., None]).max(2) < .10 * np.maximum(g1, c.max(2))) & (grey > .06 * g1) & (share > -.35) & (share < 1.1) & (c @ W > near @ W) & ~shut
    inside = inside & ~(clean & (share < .5)); like &= ~(clean & (share < .5))
    lab, n = nd.label(inside, np.ones((3, 3)))                                                          # dashes the base left in a strip of chrome: not in the paint's colour
    if n: size = nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)); inside = inside & ~np.isin(lab, 1 + np.flatnonzero((size < 80) & (nd.sum_labels(like, lab, np.arange(1, n + 1)) < .5 * size)))
    # In the lamp map only a solid piece of the paint's colour is paint: the ribs of a red lens on a red car have it too, texel by texel
    # (coupe_99, 12-26: the lens came out in black flecks), and a clear one's on a white car.
    solid = nd.binary_opening(inside | like, np.ones((7, 7))); like &= ~lamp | solid
    paint = nd.binary_dilation(inside, iterations=REACH, mask=inside | like)
    paint |= nd.binary_fill_holes(paint) & like & ~lamp
    # small islands the delivered mask does not know are no paint (the same red lens beyond the edge of its lamp map)
    lab, n = nd.label(paint, np.ones((3, 3)))
    if n: size = nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)); paint = paint & ~np.isin(lab, 1 + np.flatnonzero((size < 300) & (nd.sum_labels(base, lab, np.arange(1, n + 1)) < .3 * size)))
    a = paint.astype(float); h, w = paint.shape
    band = nd.binary_dilation(paint, iterations=2) & nd.binary_dilation(~paint, iterations=2)
    sure = ~nd.binary_dilation(paint, iterations=1)                                                         # what is on the other side, unmixed
    y, x = np.nonzero(band); P = near[y, x]; C = c[y, x]; was = a[y, x]; best = np.full(len(y), 1e9); q = was.copy()
    for other in (sure, ~paint):                                                                            # (a strip two texels wide has nothing unmixed)
        todo = best > .10
        for dy in range(-4, 5):
            for dx in range(-4, 5):
                yy, xx = np.clip(y + dy, 0, h - 1), np.clip(x + dx, 0, w - 1); L = c[yy, xx]; ax = P - L; n = (ax ** 2).sum(1)
                ok = todo & other[yy, xx] & (n > (.12 * P.max(1)) ** 2 + 1e-6)
                t = np.clip(((C - L) * ax).sum(1) / np.maximum(n, 1e-9), 0, 1); r = np.abs(C - L - t[:, None] * ax).max(1) / np.maximum(P.max(1), .02) + .002 * (abs(dy) + abs(dx))
                b = ok & (r < best); best[b] = r[b]; q[b] = t[b]
    # a strong paint in its own shadow (red beside an amber marker, a shade darker) is paint and no mixture
    k = (C * P).sum(1) / np.maximum((P * P).sum(1), 1e-9); q[(np.abs(C - k[:, None] * P).max(1) < .04 * P.max(1)) & (k > .4) & (k < 1.8) & (P.min(1) < .5 * P.max(1)) & ~shut[y, x] & ~lamp[y, x]] = 1
    a[y, x] = np.where((best < .10) | (q == 1), q, was); a[band & clean] = np.clip(share, 0, 1)[band & clean]
    # going away from the paint its share only falls: a bright strip behind a dark line (chrome beside a white car's seal) is no paint
    one = nd.binary_dilation(paint, np.ones((3, 3))) & ~paint; two = band & ~paint & ~one
    a[one] = np.minimum(a, nd.maximum_filter(np.where(paint, a, 0), 3))[one]; a[two] = np.minimum(a, nd.maximum_filter(np.where(paint | one, a, 0), 3))[two]
    return a


def one(k, ref, hd, lamps, rgb_from, more=()):
    liv, p, power = ref
    f = os.path.join(hd, f'{k}__{liv}_hd.png')
    im = Image.open(f).convert('RGB'); w, h = im.size
    c = lin(np.asarray(im)); t = c @ W; pl = p @ W
    # glass, metal, trim, paint: ONE CHANNEL AT A TIME - PIL resizes an RGBA picture multiplied by its alpha, which wiped glass and trim wherever the paint is 0
    m = np.dstack([np.asarray(x.resize((w, h), Image.BILINEAR)) for x in rgb_from.split()]).astype(float) / 255
    shade = t / pl; nb = p / pl
    off = np.abs(c / np.maximum(t[..., None], 1e-5) - nb).max(2) / max(1, nb.max() / 1.5)
    sat = 1 - p.min() / max(p.max(), 1e-6)                    # how strong the sheet's own colour is
    colour = (off < .45) & (shade > .10) & (shade < 2.5) if sat > .5 else (np.abs(c - p).max(2) < .45 * pl) & (off < .30)
    if sat <= .6 and pl < .05: colour[:] = False               # a black car's paint and its rubber are one colour: nothing to go by, the shipped edge stays
    if sat > .6: colour &= (1 - c.min(2) / np.maximum(c.max(2), 1e-6) > .6 * sat) | (shade < .30)   # a pale texel is a lens or chrome, not strong paint
    lp = os.path.join(lamps, k + '_lightmask_hd.png')
    lamp = np.zeros((h, w), bool)
    if os.path.exists(lp):
        l = np.asarray(Image.open(lp).convert('RGBA').resize((w, h), Image.BILINEAR))
        lamp = l[..., :3].max(2) > 24
    # the glass channel is as coarse as the paint's and can lie over it: a texel in the full colour of a strong paint is paint
    clear = (off < .30) & (shade > .20) & (1 - c.min(2) / np.maximum(c.max(2), 1e-6) > .75 * sat) & ~lamp if sat > .6 else np.zeros((h, w), bool)
    shut = lamp | ((m[..., 0] > .5) & ~clear) | (m[..., 1] > .5)
    light = sat <= .6 and pl >= .05                            # a white, silver or pale sheet: what the mask leaves of it is a light line in a dark mix
    trim = fixed_trim(k, (ref, *more), hd, (w, h)) if light else None
    if trim is not None: shut |= trim
    a = m[..., 3].copy()
    for x0, y0, x1, y1 in PATCH.get(k, ()):
        b = np.s_[y0 * h // 1024:y1 * h // 1024, x0 * w // 2048:x1 * w // 2048]; a[b] = np.where((off[b] < .30) & (shade[b] > .10), 1, a[b])
    for x0, y0, x1, y1 in CUT.get(k, ()): shut[y0 * h // 1024:y1 * h // 1024, x0 * w // 2048:x1 * w // 2048] = True
    on = a > .5
    grown = nd.binary_dilation(on, iterations=STEPS[int(sat > .6)], mask=on | (colour & ~shut))
    # whole patches of the paint outside the mask: only where the paint's colour is no lamp's and no trim's (not red, orange, grey)
    hue = np.argsort(-p)
    alone = sat > .6 and (hue[0] != 0 or p[1] > .35 * p[0])    # blue, green, yellow
    red = sat > .6 and not alone                               # a lamp or a reflector may be as red: only well away from every lamp, and long (a sill, a rib)
    far = np.zeros_like(on)
    if alone or red:
        lab, n = nd.label((clear if alone else clear & ~nd.binary_dilation(lamp, iterations=12)) & ~shut & ~grown)
        if n:
            size = nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)); ok = size > 6
            if red:
                box = nd.find_objects(lab); ok = np.array([z > 6 and max(b[0].stop - b[0].start, b[1].stop - b[1].start) > 60 for z, b in zip(size, box)])
            far = np.isin(lab, 1 + np.flatnonzero(ok))
    new = grown | far
    # the last texels of an edge are half paint, half seal: under a strong colour they are taken along (a dark one stays dark in any mix)
    if sat > .6: new |= nd.binary_dilation(new, iterations=3) & ~lamp & (m[..., 1] <= .5) & (((off < .30) & colour & (not red)) | (shade < .30))
    # The same on a light sheet. The shipped edge fades over 4 to 8 HD texels, and a texel at .8 keeps a fifth of its WHITE: the
    # light line round the windows of a black car. Full weight up to the seal and three texels into it (dark stays dark): a true
    # shade of the paint, or black. An amber turn signal is dark too, by brightness: it has a colour, and stays out. So does grey trim beside a tinted paint.
    if light:
        own = (off < (.08 if sat > .1 else .30)) & (shade < 1.1) & ~(shut & (m[..., 0] <= .5)); seal = (shade < .12) & (c.max(2) - c.min(2) < .03) & ~shut
        if sat > .1:                                         # a grey line up to 4 texels wide between paint and seal is their blend; wider, it is trim
            grey = (off < .30) & (shade >= .08) & (shade < .60) & ~own & ~shut
            seal |= grey & ~nd.binary_dilation(nd.binary_opening(grey, np.ones((5, 5), bool)), iterations=2)
        edge = nd.binary_dilation(new, iterations=3 if sat <= .1 else 4) & ~lamp & (m[..., 1] <= .5) & ((own & (~shut | (shade >= .30))) | seal)
        new |= edge; shut &= ~edge
    # A LAMP IS NEVER TAKEN ALONG. The lamp control map leaves out turn signals, side markers and reflectors, and those
    # can be near the paint's colour. What the old mask forgot is a thin line or a big panel; a lamp is a compact patch:
    # it goes out again unless it is the paint's colour exactly - and on a red car always, a reflector may be the same red.
    # A marker too small for that rule: amber on a strong paint, told by how much more green stands beside its red than in the paint itself.
    if sat > .6 and hue[0] == 0:
        amber = (c[..., 1] / np.maximum(c[..., 0], 1e-5) > p[1] / p[0] + .10) & (c[..., 2] < .5 * c[..., 1]) & (shade > .30) if red else (c[..., 1] / np.maximum(c[..., 0], 1e-5) < .6 * p[1] / p[0]) & (shade > .20)
        lab, n = nd.label(amber & ~on)
        if n: new &= ~nd.binary_dilation(np.isin(lab, 1 + np.flatnonzero(nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)) > 20)), iterations=2) | on
    add = new & ~on; disk = np.hypot(*np.mgrid[-5:6, -5:6]) <= 5.2
    lab, n = nd.label(nd.binary_opening(add, disk))
    if n:
        ids = np.arange(1, n + 1); size = nd.sum_labels(np.ones_like(lab), lab, ids); box = nd.find_objects(lab)
        o50, s50 = nd.median(off, lab, ids), nd.median(shade, lab, ids); drop = []
        for i in range(n):
            a1, a2 = sorted((box[i][0].stop - box[i][0].start, box[i][1].stop - box[i][1].start))
            same = o50[i] < .12 and .5 < s50[i] < 1.5
            panel = size[i] > 24000 or (a2 > 160 and a2 > 5 * a1)
            if not (same and (panel or not red)): drop.append(i + 1)
        if drop: new &= ~(nd.binary_dilation(np.isin(lab, drop), iterations=6) & add)
    # the edge itself: half a texel of the new paint is soft, as the old mask's edge was
    out = np.maximum(a, nd.uniform_filter(new.astype(float), 3)); out[new] = 1
    out[shut & ~on] = np.minimum(out, a)[shut & ~on]
    # The shipped mask can call a small amber marker paint (civic_eg's, 11 x 4 texels): on a red car it is cut out here.
    if red:
        lab, n = nd.label((c[..., 1] / np.maximum(c[..., 0], 1e-5) > p[1] / p[0] + .05) & (c[..., 2] < .5 * c[..., 1]) & (shade > .30) & ~lamp)
        if n:
            size = nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1))
            out[nd.binary_dilation(np.isin(lab, 1 + np.flatnonzero((size > 20) & (size < 3000))), iterations=2)] = 0
    if trim is not None: out[trim] = 0
    if k in STRIPE: out[(c.max(2) - c.min(2) > .05) & (off > .40) & (shade > .04)] = 0
    lens = lamp & (off > .10)                                 # (the lamp map is wider than its lamp: a texel in the paint's own colour is paint)
    out = exact(out > .5, c, (off < .30) & (shade > .35), lens | (m[..., 1] > .5) | ((m[..., 0] > .5) & ~clear) | (trim if trim is not None else False), lamp, m[..., 3] > .5)
    small = np.uint8(np.round(np.dstack([m[..., :3], out]) * 255))
    # what is left on the body itself: points of its surface in the sheet's own paint colour that a mix would not reach
    uv, ny = surface(k, 200000); near = colour & (off < .30) & ~shut; hit = tap(near, uv)
    left = [100 * (hit & (tap(x, uv) < .5)).mean() for x in (a, np.asarray(Image.fromarray(small[..., 3]).resize((w, h), Image.BILINEAR)) / 255.)]
    return small, on.mean(), (new & ~on).mean(), far.mean(), sat, c, a, out, p, power, left


def plain(k, refs, hd, lamps, src):
    """A shell whose delivered mask has every painted part: only its edges are made exact."""
    liv, p, power = refs[0]; im = Image.open(os.path.join(hd, f'{k}__{liv}_hd.png')); al = np.asarray(im.convert('RGBA').split()[3]); w, h = im.size
    c = lin(np.asarray(im.convert('RGB'))); t = c @ W; pl = p @ W; shade = t / pl; nb = p / pl
    off = np.abs(c / np.maximum(t[..., None], 1e-5) - nb).max(2) / max(1, nb.max() / 1.5)
    m = np.dstack([np.asarray(x.resize((w, h), Image.BILINEAR)) for x in src.split()]).astype(float) / 255
    lp = os.path.join(lamps, k + '_lightmask_hd.png'); lamp = np.zeros((h, w), bool)
    if os.path.exists(lp): lamp = np.asarray(Image.open(lp).convert('RGB').resize((w, h), Image.BILINEAR)).max(2) > 24
    trim = fixed_trim(k, refs, hd, (w, h)) if 1 - p.min() / max(p.max(), 1e-6) <= .6 and pl >= .05 else None
    on = m[..., 3] > .5; black = 0
    if k in BLACK:
        flat = (np.abs(al.astype(int) - 128) < 26) & on; lab, n = nd.label(flat)
        flat = np.isin(lab, 1 + np.flatnonzero(nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)) > 960)) if n else flat   # panels, not single texels
        m[flat] = 0, 0, 1, 0; on = on & ~flat & ~(nd.binary_dilation(flat, iterations=4) & (shade < .2)); black = flat.mean()
    out = exact(on, c, (off < .30) & (shade > .35), (lamp & (off > .10)) | (m[..., 0] > .5) | (m[..., 1] > .5) | (trim if trim is not None else False) | ((m[..., 2] > .5) & (black > 0)), lamp, on)
    small = np.uint8(np.round(np.dstack([m[..., :3], out]) * 255))
    uv, ny = surface(k, 200000); near = (off < .20) & (shade > .45) & (shade < 1.8) & nd.binary_dilation(on, iterations=8); hit = tap(near, uv)
    left = [100 * (hit & (tap(x, uv) < .9)).mean() for x in (m[..., 3], out)]
    return small, on.mean(), ((out > .5) & ~on).mean(), black, 1 - p.min() / max(p.max(), 1e-6), left


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('--hd', required=True); ap.add_argument('--lamps', required=True); ap.add_argument('--exact', required=True); ap.add_argument('--only'); ap.add_argument('--sheet')
    a = ap.parse_args(); d = os.path.join(P, 'Resources', 'CarMatMask')
    refs = {}
    for l in open(os.path.join(P, 'Resources', 'CarPaintRef.txt')):
        q = l.split()
        if len(q) == 6 and q[0] != '#': refs.setdefault(q[0], []).append((q[1], np.array([float(x) for x in q[2:5]]), float(q[5])))
    meta = open(os.path.join(d, 'coupe_88_paintmask.png.meta'), encoding='utf-8').read(); cells = []
    for k in refs:
        if a.only and k not in a.only.split(','): continue
        mp = os.path.join(d, k + '_matmask.png'); own = os.path.exists(mp)
        src = Image.open(mp if own else os.path.join(os.path.dirname(os.path.abspath(__file__)), k + '_paint_src.png')).convert('RGBA')   # (coupe_88: paintref.py --s13mask)
        if os.path.exists(x := os.path.join(a.exact, k + '_matmask_hd.png')):
            fine = Image.open(x).convert('RGBA'); ch = list(fine.split())
            if own:      # what was marked matte in the shipped mask afterwards (innermatte.py: the inside of an opening car)
                late = (np.asarray(src.split()[2]) > 192) & (np.asarray(ch[2].resize(src.size, Image.BOX)) < 64)
                ch[2] = Image.fromarray(np.maximum(np.asarray(ch[2]), np.asarray(Image.fromarray(np.uint8(late) * 255).resize(fine.size, Image.NEAREST)))); fine = Image.merge('RGBA', ch)
            src = fine
        if k in FINER: small, was, more, far, sat, *_, left = one(k, refs[k][0], a.hd, a.lamps, src, refs[k][1:])
        else: small, was, more, far, sat, left = plain(k, refs[k], a.hd, a.lamps, src)
        dst = os.path.join(d, k + '_paintmask.png')
        Image.fromarray(small, 'RGBA').save(dst, optimize=True)
        want = np.dstack([np.asarray(x.resize(small.shape[1::-1], Image.BILINEAR)) for x in src.split()[:3]]).astype(int)
        gone = [100 * ((want[..., i] > 128) & (small[..., i] < 96)).sum() / max(1, (want[..., i] > 128).sum()) for i in range(3)]
        assert max(gone) < 1, f'{k}: glass, metal or trim lost against the shipped mask: {gone}'
        # (a fixed id from the name: the file made again keeps it)
        g = re.search(r'guid: (\w+)', open(dst + '.meta', encoding='utf-8').read()).group(1) if os.path.exists(dst + '.meta') else uuid.uuid5(uuid.NAMESPACE_URL, 'psx-racing/paintmask/' + k).hex
        open(dst + '.meta', 'w', encoding='utf-8', newline='\n').write(re.sub(r'guid: \w+', 'guid: ' + g, meta, count=1))
        print(f'{k:18} {small.shape[1]}x{small.shape[0]} paint {100 * was:5.1f} % of the sheet, grown by {100 * more:4.2f} % (whole patches {100 * far:4.2f} %), strength of its colour {sat:.2f}; old paint left on the body {left[0]:.2f} > {left[1]:.2f} %, {os.path.getsize(dst) // 1024} KB', flush=True)
        if a.sheet: Image.fromarray(small[..., 3]).save(os.path.join(a.sheet, k + '_paint.png'))


if __name__ == '__main__': main()

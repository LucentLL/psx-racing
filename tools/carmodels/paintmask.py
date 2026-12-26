#!/usr/bin/env python3
"""PAINT MIX (paint-1224): the finer paint mask a MIXED colour is drawn through, for the shells that need one.

    py tools/carmodels/paintmask.py --hd <folder of <shell>__<livery>_hd.png> --lamps <folder of <shell>_lightmask_hd.png>
                                    [--exact <folder of <shell>_matmask_hd.png>] [--only shell,shell] [--sheet <png>]

The shipped material mask is 512x256 and its paint ends a texel or two short of every seam, window and lamp. Nobody sees
that while the sheet's own colour stands on both sides. In a mix the rest stays in the OLD colour: a yellow line round
the window of a black car. This grows the paint channel, on the HD sheet, over the texels that carry the sheet's own
paint colour: step by step from the paint that is there (so it never jumps a dark recess to a plate or a lamp), and for
a paint no lamp or trim has (blue, green, yellow) over whole patches the mask forgot. Lamps (the lamp control map,
and every compact patch that is not the paint's colour), glass and metal are never entered.

It writes Resources/CarMatMask/<shell>_paintmask.png, 1024x512 (the sheet's own size where a chrome strip runs along the paint): glass, metal and trim as in the shipped mask, the paint
channel finer. Only a car in a MIXED colour loads it (PaintMix.cs): every other car reads what it read before.
Run it after paintref.py. --exact starts from the delivered 2048x1024 mask instead of the shipped 512x256 one (fastback_96, the
Type X: tools/carmodels/converted/fastback_96_v20, its HD files as they stand in PSXHDStage/carhd or the CARS folder).
"""
import argparse, glob, os, re, sys, uuid
import numpy as np
from PIL import Image
from scipy import ndimage as nd
from paintref import P, W, lin, surface, tap

# The cars it is made for: those where the old colour showed at an edge, a rib or a sill (looked at one by one, 12-24), and
# coupe_88, which has no shipped mask, and the white cars whose windows, bumper strips or sills kept a light line in black and
# dark blue (hatch_83_popup, sedan_98; hatch_76 at its sill stripes and the vent before the windshield), and the Type X (fastback_96, white too: the body of pc140-build since 08f3fda5). Every other car mixes through its shipped mask: a finer one gained nothing to see there
# and could take a turn signal or a side marker along (roadster_na_popup, longnose_71, rx7_fd_93 did).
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
# yellow car, 12-25). The sheet itself says what it is, alpha one half = flat: there the mask is the shipped one with those texels moved from
# paint to trim, nothing grown. `--black` writes these and needs no HD sheets.
BLACK = 'pony_fastback_69',
STEPS = 9, 40      # HD texels the paint may grow at an edge: a white, grey or black sheet; a strong colour (its border is clear)
SIZE = (1024, 512)


def fixed_trim(k, refs, hd, size):
    """The light texels no factory colour ever changes (a chrome strip): told by the car's own sheets, one per livery. The sheets
    are c = q * paint + rest, texel by texel; q * paint / c is the share of a texel's light that is paint. None for one livery."""
    if len(refs) < 2: return None
    c = np.stack([lin(np.asarray(Image.open(os.path.join(hd, f'{k}__{l}_hd.png')).convert('RGB').resize(size))) for l, *_ in refs]); p = np.stack([q[1] for q in refs])
    dp = p - p.mean(0); q = ((c - c.mean(0)) * dp[:, None, None]).sum((0, 3)) / (dp ** 2).sum()
    t = c[0] @ W; share = q * (p[0] @ W) / np.maximum(t, 1e-4)
    return (share < .35) & (t > .15 * (p[0] @ W))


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
    rgba = np.dstack([m[..., :3], out]); size_out = SIZE if trim is None and k not in STRIPE else (w, h)      # a chrome strip is three HD texels wide: half the size frays it
    small = np.dstack([np.asarray(Image.fromarray(np.uint8(np.round(rgba[..., i] * 255))).resize(size_out, Image.BOX)) for i in range(4)])
    # what is left on the body itself: points of its surface in the sheet's own paint colour that a mix would not reach
    uv, ny = surface(k, 200000); near = colour & (off < .30) & ~shut; hit = tap(near, uv)
    left = [100 * (hit & (tap(x, uv) < .5)).mean() for x in (a, np.asarray(Image.fromarray(small[..., 3]).resize((w, h), Image.BILINEAR)) / 255.)]
    return small, on.mean(), (new & ~on).mean(), far.mean(), sat, c, a, out, p, power, left


def black_panel(k, d):
    liv = next(q[1] for q in (l.split() for l in open(os.path.join(P, 'Resources', 'CarPaintRef.txt'))) if len(q) == 6 and q[0] == k)
    sheet = Image.open(os.path.join(P, 'Art', 'Car', 'Models', k, 'textures', liv + '.png')).convert('RGBA'); m = np.asarray(Image.open(os.path.join(d, k + '_matmask.png')).convert('RGBA')).copy()
    assert sheet.size == m.shape[1::-1]
    flat = (np.abs(np.asarray(sheet.split()[3]).astype(int) - 128) < 26) & (m[..., 3] > 0); lab, n = nd.label(flat)
    flat = np.isin(lab, 1 + np.flatnonzero(nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)) > 60)) if n else flat   # panels, not single texels
    m[flat] = np.where(np.arange(4) == 2, 255, 0); m[..., 3][nd.binary_dilation(flat) & (np.asarray(sheet.convert('L')) < 60)] = 0
    dst = os.path.join(d, k + '_paintmask.png'); Image.fromarray(m, 'RGBA').save(dst, optimize=True)
    if not os.path.exists(dst + '.meta'):
        meta = open(os.path.join(d, 'coupe_88_paintmask.png.meta'), encoding='utf-8').read(); g = uuid.uuid5(uuid.NAMESPACE_URL, 'psx-racing/paintmask/' + k).hex
        open(dst + '.meta', 'w', encoding='utf-8', newline='\n').write(re.sub(r'guid: \w+', 'guid: ' + g, meta, count=1))
    print(f'{k}: {n} flat patches in the paint, {100 * flat.mean():.1f} % of the sheet moved to trim')


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('--black', action='store_true'); ap.add_argument('--hd', required='--black' not in sys.argv); ap.add_argument('--lamps', required='--black' not in sys.argv); ap.add_argument('--exact'); ap.add_argument('--only'); ap.add_argument('--sheet')
    a = ap.parse_args(); d = os.path.join(P, 'Resources', 'CarMatMask')
    if a.black:
        for k in BLACK: black_panel(k, d)
        return
    refs = {}
    for l in open(os.path.join(P, 'Resources', 'CarPaintRef.txt')):
        q = l.split()
        if len(q) == 6 and q[0] != '#': refs.setdefault(q[0], []).append((q[1], np.array([float(x) for x in q[2:5]]), float(q[5])))
    meta = open(os.path.join(d, 'coupe_88_paintmask.png.meta'), encoding='utf-8').read(); cells = []
    for k in FINER:
        if a.only and k not in a.only.split(','): continue
        mp = os.path.join(d, k + '_matmask.png'); own = os.path.exists(mp)
        src = Image.open(mp if own else os.path.join(os.path.dirname(os.path.abspath(__file__)), k + '_paint_src.png')).convert('RGBA')   # (coupe_88: paintref.py --s13mask)
        if a.exact and os.path.exists(x := os.path.join(a.exact, k + '_matmask_hd.png')): src = Image.open(x).convert('RGBA')
        small, was, more, far, sat, *_ = r = one(k, refs[k][0], a.hd, a.lamps, src, refs[k][1:])
        dst = os.path.join(d, k + '_paintmask.png')
        Image.fromarray(small, 'RGBA').save(dst, optimize=True)
        want = np.dstack([np.asarray(x.resize(small.shape[1::-1], Image.BILINEAR)) for x in src.split()[:3]]).astype(int)
        gone = [100 * ((want[..., i] > 128) & (small[..., i] < 96)).sum() / max(1, (want[..., i] > 128).sum()) for i in range(3)]
        assert max(gone) < 1, f'{k}: glass, metal or trim lost against the shipped mask: {gone}'
        if not os.path.exists(dst + '.meta'):   # a fixed id from the name: the file made again keeps it
            g = uuid.uuid5(uuid.NAMESPACE_URL, 'psx-racing/paintmask/' + k).hex
            open(dst + '.meta', 'w', encoding='utf-8', newline='\n').write(re.sub(r'guid: \w+', 'guid: ' + g, meta, count=1))
        print(f'{k:18} paint {100 * was:5.1f} % of the sheet, grown by {100 * more:4.2f} % (whole patches {100 * far:4.2f} %), strength of its colour {sat:.2f}; old paint left on the body {r[10][0]:.2f} > {r[10][1]:.2f} %, {os.path.getsize(dst) // 1024} KB')
        if a.sheet:
            c, m0, m1, p, power = r[5:10]
            black = np.array([.006, .0065, .0075]); lum = np.maximum(c @ W, 1e-5) / (p @ W)
            pic = lambda m: Image.fromarray(np.uint8(255 * np.clip(np.where((x := c * (1 - m[..., None]) + black * (lum ** power)[..., None] * m[..., None]) < .0031308, 12.92 * x, 1.055 * np.maximum(x, 1e-9) ** (1 / 2.4) - .055), 0, 1)))
            cells += [pic(m0).resize((1024, 512), Image.LANCZOS), pic(m1).resize((1024, 512), Image.LANCZOS)]
    if a.sheet and cells:
        s = Image.new('RGB', (2056, 516 * (len(cells) // 2)))
        for i, x in enumerate(cells): s.paste(x, ((i % 2) * 1030, (i // 2) * 516))
        s.save(a.sheet)


if __name__ == '__main__': main()

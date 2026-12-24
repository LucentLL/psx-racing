#!/usr/bin/env python3
"""PAINT MIX (paint-1224): the finer paint mask a MIXED colour is drawn through, one for each player shell.

    py tools/carmodels/paintmask.py --hd <folder of <shell>__<livery>_hd.png> --lamps <folder of <shell>_lightmask_hd.png>
                                    [--only shell,shell] [--sheet <png>]

The shipped material mask is 512x256 and its paint ends a texel or two short of every seam, window and lamp. Nobody sees
that while the sheet's own colour stands on both sides. In a mix the rest stays in the OLD colour: a yellow line round
the window of a black car. This grows the paint channel, on the HD sheet, over the texels that carry the sheet's own
paint colour: step by step from the paint that is there (so it never jumps a dark recess to a plate or a lamp), and for
a paint no lamp or trim has (blue, green, yellow) over whole patches the mask forgot. Lamps (the lamp control map),
glass and metal are never entered.

It writes Resources/CarMatMask/<shell>_paintmask.png, 1024x512: glass, metal and trim as in the shipped mask, the paint
channel finer. Only a car in a MIXED colour loads it (PaintMix.cs): every other car reads what it read before.
Run it after paintref.py. A shell delivered with a 2048x1024 mask that is exact at its edges does not need one.
"""
import argparse, glob, os, re, uuid
import numpy as np
from PIL import Image
from scipy import ndimage as nd
from paintref import P, SHELLS, W, lin, surface, tap

STEPS = 9, 40      # HD texels the paint may grow at an edge: a white, grey or black sheet; a strong colour (its border is clear)
SIZE = (1024, 512)


def one(k, ref, hd, lamps, rgb_from):
    liv, p, power = ref
    f = os.path.join(hd, f'{k}__{liv}_hd.png')
    im = Image.open(f).convert('RGB'); w, h = im.size
    c = lin(np.asarray(im)); t = c @ W; pl = p @ W
    m = np.asarray(rgb_from.resize((w, h), Image.BILINEAR)).astype(float) / 255   # glass, metal, trim, paint
    shade = t / pl; nb = p / pl
    off = np.abs(c / np.maximum(t[..., None], 1e-5) - nb).max(2) / max(1, nb.max() / 1.5)
    sat = 1 - p.min() / max(p.max(), 1e-6)                    # how strong the sheet's own colour is
    colour = (off < .45) & (shade > .10) & (shade < 2.5) if sat > .5 else (np.abs(c - p).max(2) < .45 * pl) & (off < .30)
    if sat <= .6 and pl < .05: colour[:] = False               # a black car's paint and its rubber are one colour: nothing to go by, the shipped edge stays
    lp = os.path.join(lamps, k + '_lightmask_hd.png')
    lamp = np.zeros((h, w), bool)
    if os.path.exists(lp):
        l = np.asarray(Image.open(lp).convert('RGBA').resize((w, h), Image.BILINEAR))
        lamp = l[..., :3].max(2) > 24
    shut = lamp | (m[..., 0] > .5) | (m[..., 1] > .5)
    a = m[..., 3].copy(); on = a > .5
    grown = nd.binary_dilation(on, iterations=STEPS[int(sat > .6)], mask=on | (colour & ~shut))
    # whole patches of the paint outside the mask: only where the paint's colour is no lamp's and no trim's (not red, orange, grey)
    hue = np.argsort(-p)
    alone = sat > .6 and (hue[0] != 0 or p[1] > .35 * p[0])    # blue, green, yellow
    far = np.zeros_like(on)
    if alone:
        lab, n = nd.label(colour & (off < .30) & ~shut & ~grown)
        if n:
            size = nd.sum_labels(np.ones_like(lab), lab, np.arange(1, n + 1)); far = np.isin(lab, 1 + np.flatnonzero(size > 60))
    new = grown | far
    # the edge itself: half a texel of the new paint is soft, as the old mask's edge was
    out = np.maximum(a, nd.uniform_filter(new.astype(float), 3)); out[new] = 1
    out[shut & ~on] = np.minimum(out, a)[shut & ~on]
    rgba = np.dstack([m[..., :3], out])
    small = np.dstack([np.asarray(Image.fromarray(np.uint8(np.round(rgba[..., i] * 255))).resize(SIZE, Image.BOX)) for i in range(4)])
    # what is left on the body itself: points of its surface in the sheet's own paint colour that a mix would not reach
    uv, ny = surface(k, 200000); near = colour & (off < .30) & ~shut; hit = tap(near, uv)
    left = [100 * (hit & (tap(x, uv) < .5)).mean() for x in (a, np.asarray(Image.fromarray(small[..., 3]).resize((w, h), Image.BILINEAR)) / 255.)]
    return small, on.mean(), (new & ~on).mean(), far.mean(), sat, c, a, out, p, power, left


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('--hd', required=True); ap.add_argument('--lamps', required=True); ap.add_argument('--only'); ap.add_argument('--sheet')
    a = ap.parse_args(); d = os.path.join(P, 'Resources', 'CarMatMask')
    refs = {}
    for l in open(os.path.join(P, 'Resources', 'CarPaintRef.txt')):
        q = l.split()
        if len(q) == 6 and q[0] != '#': refs.setdefault(q[0], (q[1], np.array([float(x) for x in q[2:5]]), float(q[5])))
    meta = open(os.path.join(d, 'coupe_88_paintmask.png.meta'), encoding='utf-8').read(); cells = []
    for k in SHELLS:
        if a.only and k not in a.only.split(','): continue
        mp = os.path.join(d, k + '_matmask.png'); own = os.path.exists(mp)
        src = Image.open(mp if own else os.path.join(os.path.dirname(os.path.abspath(__file__)), k + '_paint_src.png')).convert('RGBA')   # (coupe_88: paintref.py --s13mask)
        small, was, more, far, sat, *_ = r = one(k, refs[k], a.hd, a.lamps, src)
        dst = os.path.join(d, k + '_paintmask.png')
        Image.fromarray(small, 'RGBA').save(dst, optimize=True)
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

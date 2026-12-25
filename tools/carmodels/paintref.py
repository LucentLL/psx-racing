#!/usr/bin/env python3
"""PAINT MIX (paint-1224): each player shell's own paint colour, for the three sliders.

    py tools/carmodels/paintref.py                       write Resources/CarPaintRef.txt
    py tools/carmodels/paintref.py --hd <folder>         measure the HD sheets there (<shell>__<livery>_hd.png)
    py tools/carmodels/paintref.py --s13mask <png>       also take coupe_88's paint channel from a delivered mask (paintmask.py makes the game's file of it)

The paint shader makes any colour out of ONE sheet: mixed colour x (texel / the sheet's own paint colour), where the
material mask says paint (PSXCarPaint.shader, PaintMix.cs). So it has to know the sheet's own paint colour. This
reads it off the car: 400,000 points spread evenly over the body's real surface, the median of those that are paint.

One line a livery:  shell  livery  r g b (linear)  shade power
  * a shell's FIRST line is the livery its mixes start from, the lightest one with no stripes: a light sheet has the finest steps (a black one has 16 to divide
    by, and a light colour made out of it can show bands);
  * the shade power is 1 where the sheet is flat, less where light is painted into it, so that a white made out of it
    is white all over and not lit twice. A sheet with no light painted into it needs no correction.
A NEW CAR: add its key to SHELLS, run this, then paintmask.py (the finer edge a mixed colour is drawn through).
"""
import argparse, glob, os, sys
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
P = os.path.join(ROOT, 'Assets', 'PSXRacing')
SHELLS = ("civic_eg rx7_fd_93 rx7_fd_99 rx7_fd_nowing viper_gts flatsix_coupe flatsix_coupe_87 midship_coupe "
          "roadster_na_popup hatch_83_popup hatch_76 rally_coupe_98 rally_sedan_99 fastback_96 liftback_95 roadster_99 "
          "gtr_89 coupe_03 gtr_99 charger_70 gt_liftback_97 fixed_roof_99 pony_fastback_69 gt_hardtop_73 coupe_88 "
          "rotary_coupe_87 lux_coupe_97 gt_liftback_88 pony_coupe_67 pony_coupe_96 coupe_99 longnose_71 "
          "gt_coupe_92 gtr_97 coupe_97 sedan_98").split()
W = np.array([.30, .59, .11])


def lin(c):
    c = np.asarray(c, float) / 255
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def obj(path):
    v, t, tv, tt = [], [], [], []
    for ln in open(path):
        if ln.startswith('v '): v.append([float(x) for x in ln.split()[1:4]])
        elif ln.startswith('vt '): t.append([float(x) for x in ln.split()[1:3]])
        elif ln.startswith('f '):
            f = [x.split('/') for x in ln.split()[1:]]
            for i in range(1, len(f) - 1):
                q = (f[0], f[i], f[i + 1])
                tv.append([int(a[0]) - 1 for a in q]); tt.append([int(a[1]) - 1 for a in q])
    return np.array(v), np.array(t), np.array(tv), np.array(tt)


def surface(shell, n=400000):
    """n points spread evenly over the body: their UVs and which way the surface faces."""
    v, t, tv, tt = obj(os.path.join(P, 'Art', 'Car', 'Models', shell, shell + '.obj'))
    a, b, c = v[tv[:, 0]], v[tv[:, 1]], v[tv[:, 2]]
    cr = np.cross(b - a, c - a); ar = np.linalg.norm(cr, axis=1) / 2
    rng = np.random.default_rng(1)
    i = rng.choice(len(ar), n, p=ar / ar.sum()); r = np.sqrt(rng.random(n)); s = rng.random(n)
    w = np.stack([1 - r, r * (1 - s), r * s], 1)
    return (t[tt[i]] * w[..., None]).sum(1), cr[i, 1] / np.maximum(2 * ar[i], 1e-12)


def tap(im, uv):
    h, w = im.shape[:2]
    return im[((1 - np.mod(uv[:, 1], 1)) * h).astype(int) % h, (np.mod(uv[:, 0], 1) * w).astype(int) % w]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--hd'); ap.add_argument('--s13mask')
    a = ap.parse_args()
    masks = os.path.join(P, 'Resources', 'CarMatMask')
    if a.s13mask:
        m = np.asarray(Image.open(a.s13mask).convert('RGBA').split()[3].resize((512, 256), Image.BOX))
        o = np.zeros((256, 512, 4), np.uint8); o[..., 3] = m
        Image.fromarray(o, 'RGBA').save(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'coupe_88_paint_src.png'), optimize=True)
    out = ["# PAINT MIX: written by tools/carmodels/paintref.py - shell, livery (the first of a shell is the one a mix starts from), its paint (linear r g b), shade power"]
    for k in SHELLS:
        mp = os.path.join(masks, k + '_matmask.png')
        if not os.path.exists(mp): mp = os.path.join(os.path.dirname(os.path.abspath(__file__)), k + '_paint_src.png')
        if not os.path.exists(mp): print(k, 'NO MASK: left out'); continue
        mask = np.asarray(Image.open(mp).convert('RGBA'))
        uv, ny = surface(k)
        on = (tap(mask, uv)[:, 3] > 200) & (ny > -0.5)
        rows = []
        for f in sorted(glob.glob(os.path.join(P, 'Art', 'Car', 'Models', k, 'textures', '*.png'))):
            name = os.path.splitext(os.path.basename(f))[0]
            if name == 'wheel': continue
            hd = os.path.join(a.hd, f'{k}__{name}_hd.png') if a.hd else None
            im = np.asarray(Image.open(hd if hd and os.path.exists(hd) else f).convert('RGBA'))
            c = lin(tap(im, uv)[on][:, :3]); lum = c @ W
            med = np.median(c, 0); l0 = med @ W; sh = lum / max(l0, 1e-6)
            nb = med / l0; off = np.abs(c / np.maximum(lum[:, None], 1e-5) - nb).max(1) > .6 * max(1, nb.max() / 1.5)
            stripes = (off & (sh > .35)).mean()
            q25, q95 = np.percentile(sh, [25, 95])
            power = min(1., np.log(1.2) / np.log(max(q95, 1.0001)), np.log(.75) / np.log(min(q25, .9999)))
            rows.append(((stripes < .02, l0), name, med, max(.4, power), hd and os.path.exists(hd)))
        for _, name, med, power, was in sorted(rows, key=lambda r: r[0], reverse=True):
            out.append(f'{k} {name} {med[0]:.5f} {med[1]:.5f} {med[2]:.5f} {power:.2f}')
            print(out[-1], '(HD sheet)' if was else '(Classic sheet)')
    with open(os.path.join(P, 'Resources', 'CarPaintRef.txt'), 'w', newline='\n') as f: f.write('\n'.join(out) + '\n')


if __name__ == '__main__': main()

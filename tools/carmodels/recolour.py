# cars2-1222: more liveries from ONE delivered HD colour map, through the delivered material mask.
# Only the mask's paint texels (A) change. Each keeps its own shading: its linear brightness over the paint's median
# (panel lines, wheel arch falloff) times the new colour. Lamps, trim, glass and the alpha class stay as delivered.
# LIVERIES is read by stage_carhd.py (the HD sets) and by the conversion that makes the 512 sheets, so the tiers agree.
# Usage: py -I recolour.py <colour_hd.png> <matmask_hd.png> <out.png> <r,g,b sRGB>
#        py -I recolour.py --shell <key> <HD stage folder> <out folder for the new HD sets> <converted folder>
#          (a shell of OWN: colour + normal + ORM per colour at HD, and the 512 sheet beside the delivered one)
import os, shutil, sys
import numpy as np
from PIL import Image

# shell: (delivered sheet, material mask under Cars/, {game sheet: sRGB paint})
LIVERIES = {
    'gt_coupe_92': ('gt_coupe_92_red_512x256', 'GTO_HD_v11/GTO_matmask_hd.png', {
        'gt_coupe_92_black_512x256': (17, 18, 20),
        'gt_coupe_92_blue_512x256': (22, 52, 132),
        'gt_coupe_92_silver_512x256': (160, 163, 168),
        'gt_coupe_92_white_512x256': (226, 227, 223),
    }),
    # cars5-1223: his 1997 twin-turbo coupe on ten rows (eight R33, two NISMO cars), most of which would be the same silver car
    'gtr_97': ('gtr_97_silver_512x256', 'R33_HD_v10/R33_matmask_hd.png', {
        'gtr_97_black_512x256': (17, 18, 20),
        'gtr_97_blue_512x256': (24, 50, 124),
        'gtr_97_purple_512x256': (44, 30, 70),
        'gtr_97_red_512x256': (176, 16, 24),
        'gtr_97_white_512x256': (226, 227, 223),
        'gtr_97_yellow_512x256': (228, 176, 20),
    }),
    # cars5-1223, 12-24: his 1997 coupe of the later S14 series on the five rows of that body
    'coupe_97': ('coupe_97_red_512x256', 'S14_HD_v05/S14_matmask_hd.png', {
        'coupe_97_black_512x256': (17, 18, 20),
        'coupe_97_blue_512x256': (34, 66, 132),
        'coupe_97_green_512x256': (34, 92, 52),
        'coupe_97_silver_512x256': (166, 170, 176),
        'coupe_97_white_512x256': (226, 227, 223),
        'coupe_97_yellow_512x256': (228, 176, 20),
    }),
}

# (12-23) the owner's saloon is the body of twelve catalog cars, all of them cream: the colours those cars have in the catalog.
# {shell: (delivered sheet, {game sheet: sRGB paint})}. Its mask stops at the panels; the sheet's padding round them is the
# paint too (mips read it), so the paint spreads from the mask over texels of its own hue, SPREAD px at most.
OWN = {
    'sedan_98': ('sedan_98_512x256', {
        'sedan_98_white_512x256': (222, 223, 219),
        'sedan_98_silver_512x256': (158, 161, 166),
        'sedan_98_blue_512x256': (24, 44, 104),
        'sedan_98_dark_red_512x256': (104, 14, 26),
        'sedan_98_green_512x256': (20, 58, 40),
    }),
    # 12-24 (cars6-1224): his full-size saloon stands in for three bodies of the bought pack, seven or more on a road at once, all
    # of them the one silver blue. The five other paints his own delivery offers (Crown_Victoria_Traffic_v11/README.md).
    'crown_victoria': ('fullsize_01_512x256', {
        'fullsize_01_blue_512x256': (46, 65, 93),
        'fullsize_01_charcoal_512x256': (47, 51, 58),
        'fullsize_01_cream_512x256': (219, 213, 196),
        'fullsize_01_dark_red_512x256': (122, 49, 61),
        'fullsize_01_green_512x256': (39, 81, 76),
    }),
}
SPREAD, HUE = 52, .06

def _lin(v):
    v = np.asarray(v, np.float64) / 255
    return np.where(v <= .04045, v / 12.92, ((v + .055) / 1.055) ** 2.4)

def _srgb(v):
    v = np.clip(v, 0, 1)
    return np.round(255 * np.where(v <= .0031308, v * 12.92, 1.055 * v ** (1 / 2.4) - .055))

def paint(rgba, mask, rgb):
    m = np.asarray(mask)[..., 3].astype(np.float64) / 255
    if m.shape != rgba.shape[:2]: raise SystemExit('mask %s is not the size of the colour map %s' % (m.shape, rgba.shape[:2]))
    out = rgba.copy(); l = _lin(rgba[..., :3]); lum = l @ np.array([.2126, .7152, .0722])
    new = _lin(rgb)[None, None] * (lum / np.median(lum[m > .5]))[..., None]
    mix = l * (1 - m[..., None]) + new * m[..., None]
    out[..., :3] = np.where(m[..., None] > 0, _srgb(mix), rgba[..., :3]).astype(np.uint8)
    return out

def spread(rgba, mask):
    '''the mask with its paint grown over the padding of the same hue'''
    l = _lin(rgba[..., :3]); on = mask[..., 3] > 127; n = l / np.maximum(l.sum(-1, keepdims=True), 1e-6); hue = np.median(n[on], 0)
    ok = (np.abs(n - hue).max(-1) < HUE / 2) & (l.max(-1) > .03); a = on.copy()
    for _ in range(SPREAD):
        b = (a | np.roll(a, 1, 0) | np.roll(a, -1, 0) | np.roll(a, 1, 1) | np.roll(a, -1, 1)) & (ok | on)   # (the sheet wraps)
        if (b == a).all(): break
        a = b
    out = mask.copy(); out[..., 3] = np.where(a & ~on, 255, mask[..., 3]); return out

def shell(key, stage, out, conv):
    name, colours = OWN[key]; hd = f'{stage}/{key}__{name}_hd'; os.makedirs(out, exist_ok=True)
    c = np.asarray(Image.open(hd + '.png').convert('RGBA')); m = spread(c, np.asarray(Image.open(f'{stage}/{key}_matmask_hd.png').convert('RGBA')))
    low = np.asarray(Image.open(f'{conv}/{name}.png').convert('RGBA')); ml = np.zeros(low.shape, np.uint8); ml[..., 3] = np.asarray(Image.fromarray(m[..., 3]).resize(low.shape[1::-1], Image.BOX))
    for n, rgb in colours.items():
        Image.fromarray(paint(c, m, rgb), 'RGBA').save(f'{out}/{key}__{n}_hd.png', compress_level=6)
        for t in ('_normal', '_orm'): shutil.copyfile(f'{hd}{t}.png', f'{out}/{key}__{n}_hd{t}.png')
        Image.fromarray(paint(low, ml, rgb), 'RGBA').save(f'{conv}/{n}.png', compress_level=6); print('livery', n)

if __name__ == '__main__' and sys.argv[1] == '--shell': shell(*sys.argv[2:6])
elif __name__ == '__main__':
    src, mask, dst, rgb = sys.argv[1:5]
    c = np.asarray(Image.open(src).convert('RGBA')); m = np.asarray(Image.open(mask).convert('RGBA'))
    Image.fromarray(paint(c, m, [int(x) for x in rgb.split(',')]), 'RGBA').save(dst, compress_level=6)
    print('livery', dst)

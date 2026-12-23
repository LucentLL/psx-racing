# cars2-1222: more liveries from ONE delivered HD colour map, through the delivered material mask.
# Only the mask's paint texels (A) change. Each keeps its own shading: its linear brightness over the paint's median
# (panel lines, wheel arch falloff) times the new colour. Lamps, trim, glass and the alpha class stay as delivered.
# LIVERIES is read by stage_carhd.py (the HD sets) and by the conversion that makes the 512 sheets, so the tiers agree.
# Usage: py -I recolour.py <colour_hd.png> <matmask_hd.png> <out.png> <r,g,b sRGB>
import sys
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
}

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

if __name__ == '__main__':
    src, mask, dst, rgb = sys.argv[1:5]
    c = np.asarray(Image.open(src).convert('RGBA')); m = np.asarray(Image.open(mask).convert('RGBA'))
    Image.fromarray(paint(c, m, [int(x) for x in rgb.split(',')]), 'RGBA').save(dst, compress_level=6)
    print('livery', dst)

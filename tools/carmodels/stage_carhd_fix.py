# cars2-1221: the two corrections some deliveries' sheets need before the game can read them, used by BOTH the 512
# sheet (hd2sheet.py's input) and the HD stage (stage_carhd.py), so the two tiers never disagree.
#   SWATCH: a delivery whose windows wear an UNTEXTURED opaque material (Soarer v10: "exterior window tint", linear
#     0.0062 / 0.0105 / 0.014, metal 0.19, roughness 0.17). The game draws a body off ONE sheet, so the tint is
#     painted once into a block of the sheet no UV touches, and export_models.mjs pins the windows' UVs to its middle
#     (`uvPin.at`). x, y, n are pixels of the 2048 x 1024 sheet, row 0 at the top.
#   GLOSS: a delivery whose colour alpha is a finish weight (Accord sedan v11: 217 values) instead of the game's
#     class: 255 where it is glossy or the mask names glass / metal / paint, else 128 (matte).
import os
import numpy as np
from PIL import Image

SWATCH = {
    'lux_coupe_97': dict(x=840, y=8, n=48, rgb=(18, 26, 31), orm=(255, 43, 48, 224)),
}
GLOSS = {
    'sedan_98': 'Accord_Sedan_Traffic_v11/Maps/Accord_matmask_hd.png',
}

def _block(key, a, value):
    s = SWATCH.get(key)
    if s is None: return a
    a = a.copy()
    a[s['y']:s['y'] + s['n'], s['x']:s['x'] + s['n']] = np.array(value, a.dtype)
    return a

def colour(key, rgba, cars):
    if key in GLOSS:
        m = np.asarray(Image.open(os.path.join(cars, GLOSS[key])).convert('RGBA'))
        gloss = (rgba[..., 3] >= 128) | (m[..., 0] >= 128) | (m[..., 1] >= 128) | (m[..., 3] >= 128)
        rgba = rgba.copy(); rgba[..., 3] = np.where(gloss, 255, 128)
    return _block(key, rgba, SWATCH[key]['rgb'] + (255,)) if key in SWATCH else rgba

def normal(key, rgb): return _block(key, rgb, (128, 128, 255) + (255,) * (rgb.shape[-1] - 3))
def orm(key, rgba): return _block(key, rgba, SWATCH[key]['orm']) if key in SWATCH else rgba
def matmask(key, rgba): return _block(key, rgba, (255, 0, 0, 0))
def touched(key): return key in SWATCH or key in GLOSS

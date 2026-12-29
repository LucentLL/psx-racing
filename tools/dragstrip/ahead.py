# The two signs ahead of the turn (600 ft before it, on the driver's own side): green guide panels, the arrow to the right (upper face) and to the left
# (lower face). 1024 x 1024: each face 1024 x 448 for 3.66 x 1.60 m; the lowest eighth is bare metal (posts, backs), so that the shader's sheeting
# rule (PSXLit RETRO_GUIDE_V) lights the faces only. Font: tools/city/fonts/Overpass-Variable.ttf (open font license). An invented name, no brand.
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); FONT = os.path.join(HERE, '..', 'city', 'fonts', 'Overpass-Variable.ttf')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'PSXRacing', 'Resources', 'DragStrip', 'drag_ahead.png')
W, H, K = 1024, 448, 3; GREEN, WHITE, STEEL = (0, 98, 62), (236, 240, 236), (142, 146, 148)
def font(cap):
    f = ImageFont.truetype(FONT, 400); f.set_variation_by_axes([700]); c = -f.getbbox('H', anchor='ls')[1]; f = ImageFont.truetype(FONT, int(round(400 * cap / c))); f.set_variation_by_axes([700]); return f
def face(right):
    im = Image.new('RGB', (W * K, H * K), GREEN); d = ImageDraw.Draw(im)
    d.rectangle([0, 0, W * K, H * K], fill=GREEN); d.rounded_rectangle([12 * K, 12 * K, (W - 12) * K, (H - 12) * K], 44 * K, fill=WHITE); d.rounded_rectangle([22 * K, 22 * K, (W - 22) * K, (H - 22) * K], 35 * K, fill=GREEN)
    mid = 372 if right else W - 372
    for s, base, cap in (('Copperline', 142, 84), ('Dragway', 264, 84), ('600 FT', 388, 78)):
        f = font(cap * K); assert f.getlength(s) < 664 * K, (s, f.getlength(s) / K); d.text((mid * K, base * K), s, font=f, fill=WHITE, anchor='ms')
    # up the road, and round the corner
    x = lambda u: (u if right else W - u) * K; q = lambda *p: d.polygon([(x(a), b * K) for a, b in p], fill=WHITE)
    q((752, 372), (752, 200), (756, 176), (768, 158), (786, 146), (810, 142), (866, 142), (866, 92), (962, 170), (866, 248), (866, 198), (818, 198), (810, 202), (806, 210), (806, 372))
    return im.resize((W, H), Image.LANCZOS)
im = Image.new('RGB', (W, 1024), STEEL); im.paste(face(True), (0, 0)); im.paste(face(False), (0, H))
a = np.asarray(im).astype(np.float32); rng = np.random.default_rng(23); n = np.asarray(Image.fromarray((rng.random((40, 40)) * 255).astype(np.uint8)).resize((W, 1024), Image.BICUBIC)).astype(np.float32) / 255
a *= (1 - .05 * n)[..., None]                                                                         # (a little road dirt)
Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8)).save(OUT, optimize=True); print(OUT, os.path.getsize(OUT) // 1024, 'KB')

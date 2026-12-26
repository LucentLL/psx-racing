# The low sign at the mouth of the drive in: two faces in one picture, the arrow to the left (lower half) and to the right (upper half).
# 1024 x 1024 = twice 2.6 x 1.3 m. Font: tools/city/fonts/Overpass-Variable.ttf (open font license). No brand, no real venue.
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); FONT = os.path.join(HERE, '..', 'city', 'fonts', 'Overpass-Variable.ttf')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'PSXRacing', 'Resources', 'DragStrip', 'drag_turn.png')
W, H, K = 1024, 512, 3; CREAM, INK, COPPER = (238, 229, 205), (62, 27, 17), (176, 84, 38)
def text(im, s, x0, x1, base, high, fill):
    f = ImageFont.truetype(FONT, 400); f.set_variation_by_axes([900]); cap = -f.getbbox('H', anchor='ls')[1]; f = ImageFont.truetype(FONT, int(400 * high / cap)); f.set_variation_by_axes([900])
    lay = Image.new('L', (int(f.getlength(s)) + 40, int(high * 1.5)), 0); ImageDraw.Draw(lay).text((20, high * 1.2), s, font=f, fill=255, anchor='ls')
    k = min(1., (x1 - x0) / lay.width); lay = lay.resize((int(lay.width * k), lay.height), Image.LANCZOS); im.paste(Image.new('RGB', lay.size, fill), (int((x0 + x1 - lay.width) / 2), int(base - high * 1.2)), lay)
def face(right):
    im = Image.new('RGB', (W * K, H * K), INK); d = ImageDraw.Draw(im); r = lambda a, b, c, e, f: d.rectangle([a * K, b * K, c * K, e * K], fill=f)
    r(14, 14, W - 14, H - 14, CREAM); r(14, 286, W - 14, H - 14, COPPER); r(14, 278, W - 14, 286, INK)
    text(im, 'TRACK', 60 * K, (W - 60) * K, 132 * K, 96 * K, INK); text(im, 'ENTRANCE', 60 * K, (W - 60) * K, 256 * K, 96 * K, INK)
    x = lambda u: (u if right else W - u) * K                                                      # (a plain arrow: shaft and head)
    d.polygon([(x(150), 360 * K), (x(650), 360 * K), (x(650), 306 * K), (x(874), 392 * K), (x(650), 478 * K), (x(650), 424 * K), (x(150), 424 * K)], fill=CREAM)
    return im.resize((W, H), Image.LANCZOS)
im = Image.new('RGB', (W, 2 * H)); im.paste(face(True), (0, 0)); im.paste(face(False), (0, H))
a = np.asarray(im).astype(np.float32); rng = np.random.default_rng(11); n = np.asarray(Image.fromarray((rng.random((48, 48)) * 255).astype(np.uint8)).resize((W, 2 * H), Image.BICUBIC)).astype(np.float32) / 255
y = np.arange(2 * H)[:, None] % H; a *= (1 - .05 * n - .12 * np.clip((y - H * .72) / (H * .28), 0, 1) * n)[..., None]   # (weather and road dirt)
Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8)).save(OUT, optimize=True); print(OUT, os.path.getsize(OUT) // 1024, 'KB')

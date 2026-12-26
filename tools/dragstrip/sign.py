# The roadside sign of the drag strip: name panel and bulb message board in one picture (2048 x 1024 = 8 x 4 m, 256 px a meter).
# The name is DragRun.Place; another name: run  python sign.py "ROCKY RIVER" "DRAG STRIP"  and change that constant.
# Font: tools/city/fonts/Overpass-Variable.ttf (open font license). No brand, no real venue.
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); FONT = os.path.join(HERE, '..', 'city', 'fonts', 'Overpass-Variable.ttf')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'PSXRacing', 'Resources', 'DragStrip', 'drag_sign.png')
one, two = (sys.argv + ['COPPERLINE', 'DRAGWAY'])[1:3] if len(sys.argv) > 2 else ('COPPERLINE', 'DRAGWAY')
W, H, NAME = 2048, 1024, 640; K = 2                                                            # (drawn twice as large)
CREAM, INK, COPPER, GREEN = (238, 229, 205), (62, 27, 17), (176, 84, 38), (24, 62, 50)
im = Image.new('RGB', (W * K, H * K), (26, 27, 28)); d = ImageDraw.Draw(im)
def text(s, x0, x1, base, high, fill, gap=0.):
    """s set between x0 and x1, its capitals `high` px tall on the base line"""
    f = ImageFont.truetype(FONT, 400); f.set_variation_by_axes([900]); cap = -f.getbbox('H', anchor='ls')[1]; f = ImageFont.truetype(FONT, int(400 * high / cap)); f.set_variation_by_axes([900])
    wide = [f.getlength(c) for c in s]; tot = sum(wide) + gap * (len(s) - 1); lay = Image.new('L', (int(tot) + 40, int(high * 1.5)), 0); q = ImageDraw.Draw(lay); x = 20.
    for c, w in zip(s, wide): q.text((x, high * 1.2), c, font=f, fill=255, anchor='ls'); x += w + gap
    k = min(1., (x1 - x0) / lay.width); lay = lay.resize((int(lay.width * k), lay.height), Image.LANCZOS); im.paste(Image.new('RGB', lay.size, fill), (int((x0 + x1 - lay.width) / 2), int(base - high * 1.2)), lay)
def r(a, b, c, e, f): d.rectangle([a * K, b * K, c * K, e * K], fill=f)
# the name: a cream plastic face, a copper band, checkers at its ends
r(22, 22, W - 22, NAME - 12, CREAM); r(22, 428, W - 22, 584, COPPER); r(22, 412, W - 22, 422, INK); r(22, 590, W - 22, 600, INK)
for x in range(9):
    for y in range(3):
        c = CREAM if (x + y) % 2 else INK
        r(22 + x * 52, 428 + y * 52, 22 + (x + 1) * 52 - 1, 428 + (y + 1) * 52, c); r(W - 22 - (x + 1) * 52, 428 + y * 52, W - 22 - x * 52 - 1, 428 + (y + 1) * 52, c)
text(one, 90 * K, (W - 90) * K, 356 * K, 262 * K, INK, 6 * K); text(two, 540 * K, (W - 540) * K, 560 * K, 108 * K, CREAM, 26 * K)
im = im.resize((W, H), Image.LANCZOS); a = np.asarray(im).astype(np.float32) / 255
# lit from behind by tubes that lie across, a little darker at the edges and between them; road dirt creeping up from the frame
y = np.arange(NAME)[:, None]; x = np.arange(W)[None, :]
tube = .95 + .05 * np.cos((y - 22) / (NAME - 34) * 2 * np.pi * 5); edge = np.clip(np.minimum(np.minimum(x - 22, W - 22 - x), np.minimum(y - 22, NAME - 12 - y)) / 60., 0, 1)
rng = np.random.default_rng(7); n = np.asarray(Image.fromarray((rng.random((20, 64)) * 255).astype(np.uint8)).resize((W, NAME), Image.BICUBIC)).astype(np.float32) / 255
dirt = np.clip((y - (NAME - 12 - 90 - 120 * n)) / 200., 0, 1) * .16 + (1 - edge) * .10
face = (x >= 22) & (x < W - 22) & (y >= 22) & (y < NAME - 12); g = np.where(face, tube * (1 - dirt) * (.96 + .04 * n), 1.)[..., None]; a[:NAME] *= g
# the message: bulbs, 5 x 7 a letter
F = {'A': '01110100011000111111100011000110001', 'B': '11110100011000111110100011000111110', 'D': '11100100101000110001100011001011100', 'E': '11111100001000011110100001000011111', 'G': '01110100011000010111100011000101111', 'H': '10001100011000111111100011000110001',
     'I': '01110001000010000100001000010001110', 'N': '10001100011100110101100111000110001', 'O': '01110100011000110001100011000101110', 'R': '11110100011000111110101001001010001', 'S': '01111100001000001110000010000111110', 'T': '11111001000010000100001000010000100',
     'U': '10001100011000110001100011000101110', 'W': '10001100011000110101101011010101010', 'Y': '10001100010101000100001000010000100', ' ': '0' * 35}
DOT = 18; cols, rows = (W - 60) // DOT, 19; bx, by = (W - cols * DOT) // 2, NAME + 14; on = np.zeros((rows, cols), bool)
for line, s in enumerate(('TEST AND TUNE', 'RUN WHAT YOU BRUNG')):
    x0 = (cols - (len(s) * 6 - 1)) // 2
    for i, c in enumerate(s):
        for k, b in enumerate(F[c]):
            if b == '1': on[1 + line * 9 + k // 5 + (1 if line else 0), x0 + i * 6 + k % 5] = True
yy, xx = np.mgrid[NAME + 4:H - 6, 22:W - 22]; a[NAME + 4:H - 6, 22:W - 22] = np.array([15, 15, 16]) / 255.
cx, cy = (xx - bx) // DOT, (yy - by) // DOT; ok = (cx >= 0) & (cx < cols) & (cy >= 0) & (cy < rows); rr = np.hypot((xx - bx) % DOT - DOT / 2 + .5, (yy - by) % DOT - DOT / 2 + .5)
lit = ok & on[np.clip(cy, 0, rows - 1), np.clip(cx, 0, cols - 1)]; m = np.clip(7.6 - rr, 0, 1)[..., None] * ok[..., None]
hot = np.clip(1 - rr / 7.6, 0, 1)[..., None]; bulb = np.where(lit[..., None], np.array([255, 178, 70]) / 255. * (1 - hot) + np.array([255, 232, 176]) / 255. * hot, np.array([46, 42, 36]) / 255.)
z = a[NAME + 4:H - 6, 22:W - 22]; a[NAME + 4:H - 6, 22:W - 22] = z * (1 - m) + bulb * m
Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT, optimize=True); print(OUT, os.path.getsize(OUT) // 1024, 'KB')

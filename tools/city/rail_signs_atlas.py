"""CITY RAIL (2026-12-04): the level crossings' small atlas, Resources/city_rail_signs.png (512 x 256).

    python tools/city/rail_signs_atlas.py

Drawn here, nothing downloaded; generic MUTCD Part 8 hardware in its 1999 form (incandescent
flashers, no LEDs), no railroad name or logo anywhere. A SPRITE atlas: no region repeats over a
surface (the gate arm's stripes are mapped once along the whole arm), so the tile rules of the art
workspace's AGENTS.md do not apply; every region is padded so mip levels do not bleed.
Regions (pixels, origin top-left; CityRail.cs reads them in UV with v up):
  crossbuck RAILROAD   0,0   512x64   white retroreflective board, black border and legend
  crossbuck CROSSING   0,64  512x64
  flasher face         0,128 64x64    black backplate, an UNLIT dark-red roundel, darker hood ring
  flasher off-lamp     64,128 64x64   (the same)
  white paint          128,128 64x64  stop lines and the RXR marking
  black               192,128 64x64   backplates, the mechanism box, the crossarm
  galvanized          256,128 64x64   the mast
  gate arm            0,192 512x32    red and white 16 in stripes, one arm's length (diagonal)
  sign yellow         320,128 64x64   (spare: the advance warning sign's field)
"""
import os
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Assets', 'PSXRacing', 'Resources', 'city_rail_signs.png')

W, H = 512, 256
im = Image.new('RGB', (W, H), (40, 40, 40))
d = ImageDraw.Draw(im)


def font(sz):
    for name in ('arialbd.ttf', 'Arial Bold.ttf', 'DejaVuSans-Bold.ttf'):
        try:
            return ImageFont.truetype(name, sz)
        except OSError:
            pass
    return ImageFont.load_default()


def board(y, word):
    d.rectangle([0, y, 511, y + 63], fill=(236, 236, 230))
    d.rectangle([3, y + 3, 508, y + 60], outline=(20, 20, 20), width=4)
    f = font(44)
    bb = d.textbbox((0, 0), word, font=f)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    d.text(((W - tw) // 2 - bb[0], y + (64 - th) // 2 - bb[1]), word, fill=(18, 18, 18), font=f)


board(0, 'RAILROAD')
board(64, 'CROSSING')
# flasher faces
# (12-04 last pass) no trains: both faces are UNLIT red glass, a dark lens with no hot spot
for x, lens in ((0, (78, 16, 14)), (64, (78, 16, 14))):
    d.rectangle([x, 128, x + 63, 191], fill=(14, 14, 14))
    d.ellipse([x + 6, 134, x + 57, 185], fill=(30, 30, 30))
    d.ellipse([x + 12, 140, x + 51, 179], fill=lens)
    d.ellipse([x + 18, 144, x + 28, 154], fill=(96, 40, 38))   # a dull reflection, not a lamp
d.rectangle([128, 128, 191, 191], fill=(238, 238, 232))   # white paint
d.rectangle([192, 128, 255, 191], fill=(16, 16, 16))      # black
for yy in range(128, 192):                                 # galvanized: a faint vertical grain
    for xx in range(256, 320):
        v = 150 + ((xx * 7 + yy * 3) % 11) - 5
        im.putpixel((xx, yy), (v, v + 2, v + 4))
d.rectangle([320, 128, 383, 191], fill=(232, 190, 30))    # sign yellow (spare)
# gate arm: 12 red / white stripes, diagonal
for k in range(-4, 30):
    x0 = k * 42
    col = (205, 30, 25) if k % 2 == 0 else (240, 240, 236)
    d.polygon([(x0, 192), (x0 + 42, 192), (x0 + 42 - 32, 223), (x0 - 32, 223)], fill=col)
d.rectangle([0, 224, 511, 255], fill=(40, 40, 40))
im.save(OUT)
print('wrote', os.path.normpath(OUT), im.size)

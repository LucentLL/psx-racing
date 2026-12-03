# Scale / registration check: the game's road mask outlined on the disc aerial at the Square (300 m window),
# plus the disc analysis: green places inside the old 1 km disc that were concrete and are now grass.
import os, sys
import numpy as np
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from score import load_bin, aerial_on_grid, classify, dilate, colour, corr
from geo import game_to_ll

HERE = os.path.dirname(os.path.abspath(__file__))
run = sys.argv[1]
W, H, x0, z0, (old, new, bk, fr) = load_bin(os.path.join(run, 'disc.bin'))
rgb = aerial_on_grid(os.path.join(HERE, 'aerials', 'disc.jpg'), W, H, x0, z0)
veg, dark = classify(rgb)
cx, cz = W // 2, H // 2
# 1. registration: road edges (game) on the aerial, 300 m round the Square, 3 px a metre
r = 150
win = rgb[cz - r:cz + r, cx - r:cx + r, :3].clip(0, 255).astype(np.uint8).copy()
road = old[cz - r:cz + r, cx - r:cx + r] == 4
edge = road & ~(np.roll(road, 1, 0) & np.roll(road, -1, 0) & np.roll(road, 1, 1) & np.roll(road, -1, 1))
win[edge] = (255, 0, 255)
Image.fromarray(win[::-1]).resize((900, 900), Image.NEAREST).save(os.path.join(run, 'registration_square.png'))
# 2. the disc: shares inside 1000 m of the Square
zz, xx = np.mgrid[0:H, 0:W]
disc = (xx - cx) ** 2 + (zz - cz) ** 2 < 1000 ** 2
openm = disc & ~dilate(old == 4, 2) & ~dilate(bk != 0, 1) & ~dark
print('disc open ground m2', openm.sum())
print('paved share of open ground: OLD %.0f%%  NEW %.0f%%  AERIAL %.0f%%' % (
    np.isin(old, (1, 2))[openm].mean() * 100, np.isin(new, (1, 2))[openm].mean() * 100, corr(1 - veg[openm].mean()) * 100))
# 3. green now: aerial vegetation, old concrete, new grass, in blobs of 600 m2 or more (8 m blocks)
g = openm & veg & (old == 1) & (new == 0)
B = 8
gb = g[:H // B * B, :W // B * B].reshape(H // B, B, W // B, B).mean(axis=(1, 3)) > 0.5
lab = np.zeros(gb.shape, int); n = 0; comps = []
for z in range(gb.shape[0]):
    for x in range(gb.shape[1]):
        if gb[z, x] and lab[z, x] == 0:
            n += 1; st = [(z, x)]; lab[z, x] = n; cells = []
            while st:
                a, b = st.pop(); cells.append((a, b))
                for da, db in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    p, q = a + da, b + db
                    if 0 <= p < gb.shape[0] and 0 <= q < gb.shape[1] and gb[p, q] and lab[p, q] == 0:
                        lab[p, q] = n; st.append((p, q))
            if len(cells) * B * B >= 600:
                mz = np.mean([c[0] for c in cells]) * B + B / 2; mx = np.mean([c[1] for c in cells]) * B + B / 2
                comps.append((len(cells) * B * B, x0 + mx, z0 + mz))
comps.sort(reverse=True)
KNOWN = [('Romare Bearden Park', 35.2266, -80.8484), ('First Ward Park', 35.2277, -80.8366), ('Marshall Park', 35.2189, -80.8383),
         ('Settlers Cemetery', 35.2284, -80.8432), ('Fourth Ward Park', 35.2337, -80.8431), ('Elmwood / Pinewood Cemetery', 35.2370, -80.8460),
         ('Frazier Park', 35.2296, -80.8579), ('Latta Park', 35.2069, -80.8455), ('Independence Square plazas', 35.2271, -80.8431),
         ('Thomas Polk Park', 35.2275, -80.8420), ('Discovery Place lawn', 35.2297, -80.8399), ('BB&T Ballpark lawn', 35.2283, -80.8485),
         ('I-277 / I-77 interchange infields', 35.2210, -80.8530), ('Irwin Creek greenway', 35.2240, -80.8600), ('Little Sugar Creek greenway', 35.2160, -80.8320)]
print('GREEN NOW (old concrete, now grass, aerial green): %d places of 600 m2 or more, %.0f m2 in all' % (len(comps), sum(c[0] for c in comps)))
for a, x, z in comps[:25]:
    lat, lon = game_to_ll(x, z)
    near = min(KNOWN, key=lambda k: (k[1] - lat) ** 2 + ((k[2] - lon) * 0.82) ** 2)
    d = (((near[1] - lat) * 111132) ** 2 + ((near[2] - lon) * 91000) ** 2) ** 0.5
    print(f"  {a:6.0f} m2 at ({x:.0f}, {z:.0f}) {lat:.5f},{lon:.5f}" + (f"  ~ {near[0]} ({d:.0f} m)" if d < 250 else ""))
# 4. the disc sheet: OLD | NEW | AERIAL at 0.5 px a metre
s = 0.4
ims = [colour(old), colour(new), rgb[..., :3].clip(0, 255).astype(np.uint8)]
w2 = int(W * s)
sheet = Image.new('RGB', (3 * w2 + 40, w2 + 24), (255, 255, 255))
for k, arr in enumerate(ims):
    sheet.paste(Image.fromarray(arr[::-1]).resize((w2, w2), Image.BILINEAR), (k * (w2 + 20), 24))
ImageDraw.Draw(sheet).text((4, 4), 'UPTOWN, 2.4 km square on the Square: OLD | NEW | AERIAL (NC OneMap)', fill=(0, 0, 0))
sheet.save(os.path.join(run, 'sheet_uptown_disc.png'))

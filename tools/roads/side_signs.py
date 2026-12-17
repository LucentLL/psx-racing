# side_signs.py - the faces of the signs where a mountain stage's side roads meet it (ALIGN-1217).
#   py tools/roads/side_signs.py
# Reads every Art/<stage>/<pre>_side.json, draws one sheet: STOP and its grey back, the MUTCD W1-6 large arrow each way,
# and a green street-name blade per road name (NC / US routes by their number). Generic lettering, real road names only.
# Writes Art/StageSigns/side_signs.png + side_signs.json { names, uv (x, y from the bottom, w, h), aspect }.
import glob, json, math, os
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__)); art = os.path.join(here, '..', '..', 'Assets', 'PSXRacing', 'Art')
SHORT = {' Road': ' Rd', ' Street': ' St', ' Drive': ' Dr', ' Lane': ' Ln', ' Boulevard': ' Blvd', ' Highway': ' Hwy', ' Avenue': ' Ave', ' Circle': ' Cir', ' Court': ' Ct', ' Trail': ' Trl', ' Parkway': ' Pkwy'}
names = []
for f in sorted(glob.glob(os.path.join(art, '*', '*_side.json'))):
    for r in json.load(open(f, encoding='utf8'))['roads']:
        n = r['name'] or r['ref']
        if n and n not in names: names.append(n)
W, H, S = 1024, 2048, 3                                   # drawn at 3x, brought down
sheet = Image.new('RGBA', (W, H), (0, 0, 0, 0)); out = {'names': [], 'uv': [], 'aspect': []}
x = y = 2; row = 0
def put(name, im):
    global x, y, row
    if x + im.width + 2 > W: x = 2; y += row + 4; row = 0
    if y + im.height + 2 > H: raise SystemExit('sheet full at ' + name)
    sheet.paste(im, (x, y)); out['names'].append(name)
    out['uv'] += [round(v, 6) for v in (x / W, 1 - (y + im.height) / H, im.width / W, im.height / H)]
    out['aspect'].append(round(im.width / im.height, 5)); x += im.width + 4; row = max(row, im.height)
def down(im): return im.resize((im.width // S, im.height // S), Image.LANCZOS)
font = lambda px: ImageFont.truetype('arialbd.ttf', px * S)
def octagon(face, text):
    n = 150 * S; im = Image.new('RGBA', (n, n), (face[0], face[1], face[2], 0)); d = ImageDraw.Draw(im)
    def pts(r): return [(n / 2 + r * math.cos(math.pi / 8 + k * math.pi / 4), n / 2 + r * math.sin(math.pi / 8 + k * math.pi / 4)) for k in range(8)]
    R = n / 2 / math.cos(math.pi / 8)
    if text:
        d.polygon(pts(R), fill=(240, 240, 238, 255)); d.polygon(pts(R * 0.95), fill=face + (255,))
        f = font(54); b = d.textbbox((0, 0), text, font=f); d.text(((n - b[2] + b[0]) / 2 - b[0], (n - b[3] + b[1]) / 2 - b[1]), text, font=f, fill=(244, 244, 242, 255))
    else: d.polygon(pts(R), fill=face + (255,))
    return down(im)
put('#stop', octagon((170, 24, 32), 'STOP')); put('#stopback', octagon((138, 142, 146), ''))
for key, flip in (('#arrowR', False), ('#arrowL', True)):
    w, h = 240 * S, 120 * S; im = Image.new('RGBA', (w, h), (20, 20, 20, 255)); d = ImageDraw.Draw(im); e = 4 * S
    d.rectangle([e, e, w - e, h - e], fill=(244, 188, 24, 255)); m = h / 2; t = 15 * S
    d.rectangle([24 * S, m - t, 160 * S, m + t], fill=(16, 16, 16, 255)); d.polygon([(150 * S, m - 40 * S), (216 * S, m), (150 * S, m + 40 * S)], fill=(16, 16, 16, 255))
    put(key, down(im.transpose(Image.FLIP_LEFT_RIGHT) if flip else im))
x = 2; y += row + 6; row = 0
for n in names:
    t = n
    for a, b in SHORT.items():
        if t.endswith(a): t = t[:-len(a)] + b
    f = font(30); d0 = ImageDraw.Draw(Image.new('L', (4, 4))); b = d0.textbbox((0, 0), t, font=f); w, h = b[2] - b[0] + 32 * S, 46 * S
    im = Image.new('RGBA', (w // S * S, h), (236, 238, 234, 255)); d = ImageDraw.Draw(im); d.rectangle([2 * S, 2 * S, im.width - 2 * S, h - 2 * S], fill=(0, 92, 62, 255))
    d.text((16 * S - b[0], (h - b[3] + b[1]) / 2 - b[1]), t, font=f, fill=(246, 248, 246, 255)); put(n, down(im))
dst = os.path.join(art, 'StageSigns'); os.makedirs(dst, exist_ok=True); sheet.save(os.path.join(dst, 'side_signs.png')); json.dump(out, open(os.path.join(dst, 'side_signs.json'), 'w'))
print(len(names), 'names,', y + row, 'rows used of', H)

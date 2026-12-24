"""plan_pictures.py (LANES, 2026-12-22): the fault census's own raster (PSX_FC_PLAN=<folder>) as pictures, OLD beside NEW.

    py plan_pictures.py <folder> <OLDTAG> <NEWTAG> <out> [id ...]         one PNG a place: OLD | NEW | what changed
    py plan_pictures.py <folder> <OLDTAG> <NEWTAG> <out> --sheet 24       the places that changed most, 6 a sheet

Changed: red = pavement that was kerb, walk, median or ground; green = the reverse; yellow = a mark that came, blue = a mark that went.
"""
import os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

COL = np.array([(78, 104, 58), (92, 94, 98), (240, 240, 238), (238, 186, 40), (196, 194, 186), (176, 174, 164)], np.uint8)


def load(p):
    b = open(p, 'rb').read()
    assert b[:4] == b'FCP1'
    m, c, x, z = struct.unpack_from('<ifdd', b, 4)
    return np.frombuffer(b, np.uint8, m * m, 28).reshape(m, m)[::-1], c, x, z


def rgb(a):
    q = np.zeros(a.shape + (3,), np.uint8) + 24
    k = a < 6
    q[k] = COL[a[k]]
    return q


def change(a, b):
    out = a == 255
    pa, pb = (a >= 1) & (a <= 3), (b >= 1) & (b <= 3)
    q = (rgb(b).astype(np.int32) // 2 + 40).astype(np.uint8)
    red, grn = pb & ~pa & ~out, pa & ~pb & ~out
    ma, mb = (a == 2) | (a == 3), (b == 2) | (b == 3)
    q[red], q[grn] = (214, 60, 50), (60, 190, 90)
    q[ma & ~mb & pb], q[mb & ~ma & pa] = (70, 130, 240), (250, 220, 60)
    return q, int(red.sum()), int(grn.sum())


def main():
    d, o, n, out = sys.argv[1:5]
    rest = sys.argv[5:]
    os.makedirs(out, exist_ok=True)
    f = ImageFont.truetype(r'C:\Windows\Fonts\segoeui.ttf', 22)
    ids = [x for x in rest if not x.startswith('--') and not x.isdigit()] or sorted({q.split('_')[0] for q in os.listdir(d) if q.endswith('_' + o + '.fcp')})
    rows = []
    for i in ids:
        pa, pb = (os.path.join(d, f'{i}_{t}.fcp') for t in (o, n))
        if not (os.path.exists(pa) and os.path.exists(pb)):
            continue
        a, c, x, z = load(pa)
        b = load(pb)[0]
        ch, r, g = change(a, b)
        rows.append((r + g, i, a, b, ch, r * c * c, g * c * c, c))
    rows.sort(key=lambda q: -q[0])
    if '--sheet' in rest:
        k = int(rest[rest.index('--sheet') + 1])
        S = 620
        for s in range(0, min(k, len(rows)), 6):
            im = Image.new('RGB', (S * 3 * 2 + 30, (S + 34) * 3), (18, 18, 20))
            dr = ImageDraw.Draw(im)
            for j, q in enumerate(rows[s:s + 6]):
                ox, oy = (j % 2) * (S * 3 + 30), (j // 2) * (S + 34)
                dr.text((ox + 6, oy + 4), '%s   OLD | NEW | change: %.0f m2 more pavement (red), %.0f m2 less (green)' % (q[1], q[5], q[6]), font=f, fill=(255, 255, 255))
                for v, p in enumerate((rgb(q[2]), rgb(q[3]), q[4])):
                    im.paste(Image.fromarray(p).resize((S - 6, S - 6), Image.BOX if p.shape[0] >= S else Image.NEAREST), (ox + v * S, oy + 34))
            im.save(os.path.join(out, 'sheet_%02d.png' % (s // 6)))
        return
    for q in rows:
        S = 900
        im = Image.new('RGB', (S * 3 + 16, S + 34), (18, 18, 20))
        ImageDraw.Draw(im).text((6, 4), '%s   OLD | NEW | change: %.0f m2 more pavement (red), %.0f m2 less (green)' % (q[1], q[5], q[6]), font=f, fill=(255, 255, 255))
        for v, p in enumerate((rgb(q[2]), rgb(q[3]), q[4])):
            im.paste(Image.fromarray(p).resize((S, S), Image.LANCZOS), (v * (S + 8), 34))
        im.save(os.path.join(out, q[1] + '.png'))
        print(q[1], round(q[5]), round(q[6]))


main()

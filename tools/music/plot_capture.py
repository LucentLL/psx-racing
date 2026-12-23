"""The picture of a recorded run (tools/music/read_capture.py wrote envelopes.npz):
    python plot_capture.py <capture folder> <out.png> [title]
PIL only: there is no matplotlib on this machine.
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

SR, H = 48000, 2400
INK, SOFT, GRID, BAND, AMB, TOP = '#191919', '#666666', '#e3e3e3', '#f4f4f4', '#257de0', '#f47230'
NAMES = {'Menu': 'menu', 'Loading': 'loading screen', 'Grid': 'grid', 'Countdown': '3-2-1', 'Race': 'race', 'Paused': 'pause',
         'Results': 'results', 'OnFoot': 'on foot', 'FreeRoam': 'free roam', 'Title': 'title'}
S = 2                                       # drawn at twice the size, then halved
W, HT, L, R = 1760, 1010, 96, 40


def font(px, bold=False):
    return ImageFont.truetype('C:/Windows/Fonts/' + ('segoeuib.ttf' if bold else 'segoeui.ttf'), px * S)


def main():
    d, out = sys.argv[1], sys.argv[2]
    title = sys.argv[3] if len(sys.argv) > 3 else 'The soundtrack over one race'
    e = np.load(os.path.join(d, 'envelopes.npz'))
    t, m = e['t'], [str(x) for x in e['moments']]
    a, b = e['a'], e['b']
    ta = np.arange(len(a)) * H / SR
    x1 = max(t[-1], ta[-1])
    im = Image.new('RGB', (W * S, HT * S), 'white')
    g = ImageDraw.Draw(im)
    f12, f14, f22 = font(14), font(15), font(23, True)
    X = lambda s: (L + (W - L - R) * s / x1) * S

    def text(x, y, s, f, c=INK, anchor='la'):
        g.text((x * S, y * S), s, font=f, fill=c, anchor=anchor)

    panels = [(150, 560), (640, 770), (850, 950)]       # top, bottom
    edges = [0] + [i for i in range(1, len(m)) if m[i] != m[i - 1]] + [len(m)]
    spans = [(t[i], t[min(j, len(t) - 1)], m[i]) for i, j in zip(edges[:-1], edges[1:])]
    for p, q in panels:
        for n, (u, v, name) in enumerate(spans):
            if n % 2:
                g.rectangle([X(u), p * S, X(v), q * S], fill=BAND)

    def frame(k, lo, hi, ticks, label, fmt='%g'):
        p, q = panels[k]
        Y = lambda v: (q - (q - p) * (v - lo) / (hi - lo)) * S
        for v in ticks:
            g.line([X(0), Y(v), X(x1), Y(v)], fill=GRID, width=S)
            g.text(((L - 10) * S, Y(v)), fmt % v, font=f12, fill=SOFT, anchor='rm')
        text(L, p - 26, label, f14, SOFT)
        return Y

    # the moments, two rows where they stand close
    ends = [-1e9, -1e9]
    for u, v, name in spans:
        s = NAMES.get(name, name.lower())
        w = g.textlength(s, font=f14)
        c = min((X(u) + X(v)) / 2, X(x1) - w / 2)
        row = 0 if c - w / 2 > ends[0] + 12 * S else 1
        if row == 1 and c - w / 2 < ends[1] + 12 * S:
            continue
        ends[row] = c + w / 2
        g.text((c, (panels[0][0] - 48 - 20 * row) * S), s, font=f14, fill=INK, anchor='ma')

    k = 10
    db = lambda v: np.clip(20 * np.log10(np.maximum(np.sqrt(np.convolve(v ** 2, np.ones(k) / k, 'same')), 1e-6)), -80, 0)
    Y = frame(0, -80, 0, [-80, -60, -40, -20, 0], 'Level as heard, dB (half-second average)')
    for v, c in ((a, AMB), (b, TOP)):
        g.line([(X(s), Y(z)) for s, z in zip(ta, db(v))], fill=c, width=2 * S + 1, joint='curve')
    # the key, at the right above the plot
    x = W - R
    for s, c in (('drum & bass layer', TOP), ('ambient layer', AMB)):
        w = g.textlength(s, font=f14) / S
        text(x - w, panels[0][0] - 26, s, f14)
        g.line([((x - w - 34) * S, (panels[0][0] - 15) * S), ((x - w - 8) * S, (panels[0][0] - 15) * S)], fill=c, width=3 * S)
        x -= w + 60

    Y = frame(1, -48, 24, [-48, -24, 0, 24], 'Where each layer is against its own file, in samples (0 = exactly in place; 48 = 1 thousandth of a second; the pause menu\'s muffling delays both by about 20)')
    for q, c, r in ((e['da'], AMB, 3.2), (e['dd'], TOP, 1.6)):
        for i, o, mt in q:
            if abs(o) < 5000 and mt > 0.8:
                xx, yy = X(i / SR), Y(max(-48, min(24, o)))
                g.ellipse([xx - r * S, yy - r * S, xx + r * S, yy + r * S], fill=c)

    top = max(0.5, float(e['dt'].max()) / 1000)
    step = next(s for s in (0.1, 0.25, 0.5, 1, 2, 5, 10, 20, 50) if top / s <= 4)
    Y = frame(2, 0, top * 1.05, list(np.arange(0, top * 1.05, step)), 'Length of each frame of the game, seconds (a tall line = the game stood still, loading)')
    for s, v in zip(t, e['dt'] / 1000):
        if v > 0.02:
            g.line([X(s), Y(0), X(s), Y(v)], fill=INK, width=S)

    tick = next(s for s in (5, 10, 20, 30, 60, 120) if x1 / s <= 14)
    for s in np.arange(0, x1, tick):
        g.text((X(s), (panels[2][1] + 10) * S), '%d s' % s, font=f12, fill=SOFT, anchor='ma')
    text(L, 26, title, f22)
    im.resize((W, HT), Image.LANCZOS).save(out)


if __name__ == '__main__':
    main()

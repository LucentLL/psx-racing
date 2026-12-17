"""Repaint the shop signs on the pizzeria pack's photo facades (no real brands).

BRANDS-1217. The pack's facades (Art/LifeSim/Pizzeria*/Textures/building_*.png)
are street photographs of real New York shops: names, addresses, phone numbers
and one real money-transfer logo. The game must be sellable, so every fascia,
awning, blade, window poster and phone number is painted over here with plain
generic trade words (sign_patches.py) and the buildings stay as they are.

The pictures enter the build from the repo (build-and-publish.ps1 mirrors
Assets/), so this tool rewrites the tracked textures. It always starts from the
untouched pack pictures, read from git at PACK_COMMIT (or --src DIR), so it can
be run again after the words change without painting over paint.

    py tools/brands/repaint_signs.py            # rewrite both texture folders
    py tools/brands/repaint_signs.py --sheet OUT.jpg   # also an OLD | NEW sheet

How a sign is repainted: inside each rect the fascia colour is found (median),
the old lettering, logos and photos are masked by their distance from it and
filled from the surrounding fascia (normalized Gaussian fill, so awning shading
and dirt gradients carry through), photo grain is put back, then the new words
are drawn supersampled, softened to the photo's sharpness, shaded by the
fascia's own light and worn with a few speckles. Fonts: Windows system fonts.
"""
import argparse
import io
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, HERE)
from sign_patches import DECO, FACADES, PACK_COMMIT, PROPS, TINS  # noqa: E402

TEX_DIRS = ['Assets/PSXRacing/Art/LifeSim/Pizzeria/Textures',
            'Assets/PSXRacing/Art/LifeSim/PizzeriaScene/Textures']
FONT_DIR = os.path.join(os.environ.get('WINDIR', r'C:\Windows'), 'Fonts')
SS = 4  # text supersampling


def load_original(name, src, dirs=None):
    if src:
        return Image.open(os.path.join(src, name)).convert('RGBA')
    for d in (dirs or list(reversed(TEX_DIRS))):  # PizzeriaScene holds every facade
        try:
            blob = subprocess.check_output(
                ['git', '-c', 'safe.directory=*', '-C', REPO, 'show', f'{PACK_COMMIT}:{d}/{name}'],
                stderr=subprocess.DEVNULL)
            return Image.open(io.BytesIO(blob)).convert('RGBA')
        except subprocess.CalledProcessError:
            continue
    sys.exit('original not found in git: ' + name)


def gfill(img, known, sigma):
    """Normalized Gaussian fill: average of known pixels around each pixel."""
    w = known.astype(np.float32)
    num = np.stack([ndimage.gaussian_filter(img[..., c] * w, sigma) for c in range(3)], -1)
    den = ndimage.gaussian_filter(w, sigma)[..., None]
    return num / np.maximum(den, 1e-4), den[..., 0]


def fill_holes(img, known):
    out = img.copy()
    got = known.copy()
    for s in (3, 6, 12, 24, 48, 96):
        f, den = gfill(img * got[..., None], got, s)
        new = (~got) & (den > 0.02)
        out[new] = f[new]
        img = out
        got = got | new
        if got.all():
            break
    return out


def clear_sign(rgb, rect, p, rng):
    x0, y0, x1, y1 = rect
    if 'clone' in p:  # copy a clean neighbouring patch (frame + wall) over a scar
        dx, dy = p['clone']
        rgb[y0:y1, x0:x1] = rgb[y0 + dy:y1 + dy, x0 + dx:x1 + dx]
        return None
    reg = rgb[y0:y1, x0:x1].copy()
    if 'solid' in p:
        base = np.ones_like(reg) * np.array(p['solid'], np.float32)[None, None]
        lum = reg.mean(-1, keepdims=True)
        shade = ndimage.gaussian_filter(lum[..., 0], 12)[..., None]
        shade = np.clip(shade / max(np.median(shade), 1), 0.85, 1.12)
        bg = base * shade
        grain_sd = 3.0
    else:
        thr = p.get('thr', 38.0)
        med = np.median(reg.reshape(-1, 3), 0) if 'bg' not in p else np.array(p['bg'], np.float32)
        known = np.linalg.norm(reg - med, axis=-1) < thr * 1.4
        bg = fill_holes(reg, known)
        for _ in range(2):
            bgs = ndimage.gaussian_filter(bg, (4, 4, 0))
            known = np.linalg.norm(reg - bgs, axis=-1) < thr
            known = ndimage.binary_erosion(known, iterations=2)
            if known.mean() < 0.05:
                known = np.linalg.norm(reg - med, axis=-1) < thr
            bg = fill_holes(reg, known)
        bg = ndimage.gaussian_filter(bg, (2.5, 2.5, 0))
        resid = (reg - ndimage.gaussian_filter(reg, (1.5, 1.5, 0)))[known]
        grain_sd = float(np.clip(resid.std() if resid.size > 50 else 3.0, 1.5, 7.0))
    bg = bg + rng.normal(0, grain_sd, bg.shape[:2])[..., None]
    if p.get('ellipse') or 'disc' in p:
        h, w = y1 - y0, x1 - x0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        rr = np.sqrt(((xx + 0.5 - w / 2) / (w / 2)) ** 2 + ((yy + 0.5 - h / 2) / (h / 2)) ** 2)
    if p.get('ellipse'):  # only inside the oval (an arched sign top)
        m = np.clip((1 - rr) * min(w, h) / 2, 0, 1)[..., None]
        bg = reg * (1 - m) + bg * m
    if 'disc' in p:  # a new round sign on the cleared wall: face + rim
        r_px = rr * min(w, h) / 2
        R = min(w, h) / 2 - 1
        face = np.clip(R - 3 - r_px, 0, 1)[..., None]
        rim = np.clip(R - r_px, 0, 1)[..., None] * (1 - face)
        bg = bg * (1 - face - rim) + np.array(p['disc'], np.float32) * face + np.array(p.get('rim', (30, 30, 30)), np.float32) * rim
        bg = bg + rng.normal(0, 3, bg.shape[:2])[..., None] * face
    rgb[y0:y1, x0:x1] = bg
    return bg


def font(name, px):
    return ImageFont.truetype(os.path.join(FONT_DIR, name), px)


def draw_line(rgb, shade_src, ln, rng):
    x0, y0, x1, y1 = ln['box']
    W, H = (x1 - x0) * SS, (y1 - y0) * SS
    txt = ln['t']
    vertical = ln.get('vertical', False)
    pad = ln.get('pad', 0.06)
    # fit the font: as tall as the box allows, narrowed to the width
    px = int(H * (ln.get('h', 0.92) if not vertical else 1.0))
    while px > 6:
        f = font(ln['f'], px)
        if vertical:
            hs = [f.getbbox(ch) for ch in txt]
            tw = max(b[2] - b[0] for b in hs)
            th = sum(f.getbbox('H')[3] - f.getbbox('H')[1] for _ in txt) * 1.35
        else:
            b = f.getbbox(txt)
            tw, th = b[2] - b[0], b[3] - b[1]
        if tw <= W * (1 - 2 * pad) and th <= H * 0.98:
            break
        px = int(px * 0.95)
    mask = Image.new('L', (W, H), 0)
    d = ImageDraw.Draw(mask)
    sw = int(round(ln.get('stroke', 0) * px))
    if vertical:
        capH = f.getbbox('H')[3] - f.getbbox('H')[1]
        step = capH * 1.35
        y = (H - step * len(txt)) / 2 + capH * 0.175
        for ch in txt:
            b = f.getbbox(ch)
            d.text((W / 2 - (b[0] + b[2]) / 2, y - b[1]), ch, font=f, fill=255)
            y += step
    else:
        b = f.getbbox(txt)
        al = ln.get('align', 'c')
        if al == 'l':
            tx = W * pad - b[0]
        elif al == 'r':
            tx = W * (1 - pad) - b[2]
        else:
            tx = (W - (b[2] - b[0])) / 2 - b[0]
        ty = (H - (b[3] - b[1])) / 2 - b[1]
        if 'shadow' in ln:
            sh = Image.new('L', (W, H), 0)
            ImageDraw.Draw(sh).text((tx + px * 0.06, ty + px * 0.06), txt, font=f, fill=255,
                                    stroke_width=sw)
        d.text((tx, ty), txt, font=f, fill=255, stroke_width=sw)
    def to_alpha(m):
        m = m.resize((x1 - x0, y1 - y0), Image.LANCZOS).filter(ImageFilter.GaussianBlur(ln.get('soft', 0.55)))
        return np.asarray(m, np.float32) / 255.0
    a = to_alpha(mask)
    wear = ln.get('wear', 0.25)
    if wear > 0:
        spk = rng.random(a.shape) < 0.05
        spk = ndimage.binary_dilation(spk, iterations=1) & (rng.random(a.shape) < 0.6)
        a = a * (1 - wear * spk)
    reg = rgb[y0:y1, x0:x1]
    lum = shade_src[y0:y1, x0:x1].mean(-1)
    lum = ndimage.gaussian_filter(lum, 6)
    shade = np.clip(lum / max(float(np.median(lum)), 1.0), 0.82, 1.15)[..., None]
    if 'shadow' in ln:
        sa = to_alpha(sh) * 0.6
        reg[:] = reg * (1 - sa[..., None]) + np.array(ln['shadow'], np.float32) * shade * sa[..., None]
    col = np.array(ln['c'], np.float32)[None, None] * shade
    col = col + rng.normal(0, 2.5, a.shape)[..., None]
    reg[:] = reg * (1 - a[..., None]) + col * a[..., None]


def repaint(img, spec, seed):
    rng = np.random.default_rng(seed)
    rgba = np.asarray(img, np.float32)
    rgb = rgba[..., :3].copy()
    for sign in spec:
        clear_sign(rgb, sign['rect'], sign, rng)
    shade_src = rgb.copy()
    for sign in spec:
        for ln in sign.get('lines', []):
            draw_line(rgb, shade_src, ln, rng)
    out = rgba.copy()
    out[..., :3] = np.clip(rgb, 0, 255)
    return Image.fromarray(out.round().astype(np.uint8), 'RGBA')


def make_tins(img, seed):
    """Paint invented enamel tins into the given cells of the tin-sign sheet."""
    rng = np.random.default_rng(seed)
    rgba = np.asarray(img, np.float32).copy()
    rgb = rgba[..., :3]
    for (x0, y0, x1, y1), tin, ink, words, fonts in TINS:
        h, w = y1 - y0, x1 - x0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        base = np.array(tin, np.float32)[None, None] * (1.04 - 0.10 * yy[..., None] / h)
        # faded enamel: low-frequency blotches, rust at the edges, fine grain
        blot = ndimage.gaussian_filter(rng.normal(0, 1, (h, w)), 4)
        base *= (1 + 0.10 * blot / max(blot.std(), 1e-3))[..., None]
        edge = np.minimum.reduce([xx, yy, w - 1 - xx, h - 1 - yy])
        rust = np.clip(1 - edge / 4.0, 0, 1) * (0.5 + 0.5 * (ndimage.gaussian_filter(rng.random((h, w)), 1.5) > 0.5))
        spots = ndimage.gaussian_filter((rng.random((h, w)) < 0.004).astype(np.float32), 1.2) * 6
        r = np.clip(rust + spots, 0, 0.85)[..., None]
        base = base * (1 - r) + np.array([110, 62, 34], np.float32) * r
        rgb[y0:y1, x0:x1] = base + rng.normal(0, 4, (h, w))[..., None]
        rgba[y0:y1, x0:x1, 3] = 255
        # a thin painted border inside the rim
        m = 3 if min(w, h) > 50 else 2
        a = np.zeros((h, w), np.float32)
        a[m, m:w - m] = a[h - 1 - m, m:w - m] = a[m:h - m, m] = a[m:h - m, w - 1 - m] = 0.75
        reg = rgb[y0:y1, x0:x1]
        reg[:] = reg * (1 - a[..., None]) + np.array(ink, np.float32) * a[..., None]
        # the words, stacked, the first line the largest
        n = len(words)
        inner = (x0 + m + 3, y0 + m + 3, x1 - m - 3, y1 - m - 3)
        weights = [1.6] + [1.0] * (n - 1) if n > 1 else [1.0]
        tot = sum(weights)
        yy0 = inner[1]
        H = inner[3] - inner[1]
        for wd, f, wt in zip(words, fonts, weights):
            hh = H * wt / tot
            box = (inner[0], int(round(yy0 + hh * 0.12)), inner[2], int(round(yy0 + hh * 0.88)))
            yy0 += hh
            draw_line(rgb, rgb.copy(), dict(box=box, t=wd, f=f, c=ink, wear=0.35, soft=0.45, pad=0.02), rng)
    rgba[..., :3] = np.clip(rgb, 0, 255)
    return Image.fromarray(rgba.round().astype(np.uint8), 'RGBA')


def cola_cans(img):
    """Can_Soda.png: the red cans with a white wave imitate a real cola's dress.
    Red becomes root-beer brown and the wave (white with red above and below
    it) becomes a plain gold band, so no can reads as the real one."""
    a = np.asarray(img, np.float32).copy()
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    red = (r > 110) & (r > g * 2.6) & (r > b * 2.2)
    white = (np.minimum(np.minimum(r, g), b) > 175) & (np.max(a[..., :3], -1) - np.min(a[..., :3], -1) < 40)
    k = 7
    up = ndimage.maximum_filter(red, footprint=np.r_[np.ones(k), np.zeros(k + 1)][:, None].astype(bool))
    dn = ndimage.maximum_filter(red, footprint=np.r_[np.zeros(k + 1), np.ones(k)][:, None].astype(bool))
    wave = white & up & dn
    # the anti-aliased red rim round each red island goes brown too
    red = red | (ndimage.binary_dilation(red, iterations=2) & (r > 80) & (r > g * 1.4) & (r > b * 1.4))
    lum = (r * 0.5 + g * 0.3 + b * 0.2)[..., None] / 140.0
    brown = np.array([92, 48, 26], np.float32) * np.clip(lum, 0.55, 1.4)
    gold = np.array([214, 168, 64], np.float32) * np.clip(a[..., :3].mean(-1, keepdims=True) / 235.0, 0.6, 1.1)
    a[..., :3] = np.where(red[..., None], brown, a[..., :3])
    a[..., :3] = np.where(wave[..., None], gold, a[..., :3])
    return Image.fromarray(np.clip(a, 0, 255).round().astype(np.uint8), 'RGBA'), int(red.sum()), int(wave.sum())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', help='folder with the untouched pack pictures (default: git at PACK_COMMIT)')
    ap.add_argument('--sheet', help='write an OLD | NEW sheet of the sign bands here')
    ap.add_argument('--only', nargs='*', help='facade names to do')
    ap.add_argument('--dry', action='store_true', help='do not write the textures')
    a = ap.parse_args()
    pairs = []
    for i, (name, spec) in enumerate(sorted(FACADES.items())):
        if a.only and name not in a.only:
            continue
        old = load_original(name, a.src)
        new = repaint(old, spec, 1217 + i)
        if not a.dry:
            for d in TEX_DIRS:
                p = os.path.join(REPO, d, name)
                if os.path.exists(p):
                    new.save(p, optimize=True)
        pairs.append((name, old, new, spec))
        print('repainted', name, len(spec), 'signs')
    if not a.only or DECO in a.only:
        old = load_original(DECO, a.src)
        new = make_tins(old, 1217)
        if not a.dry:
            for d in TEX_DIRS:
                p = os.path.join(REPO, d, DECO)
                if os.path.exists(p):
                    new.save(p, optimize=True)
        print('repainted', DECO, len(TINS), 'tins')
        if a.sheet:
            sh = Image.new('RGB', (1024 * 2 + 30, 1024), (24, 24, 24))
            sh.paste(old.convert('RGB').resize((1024, 1024), Image.NEAREST), (0, 0))
            sh.paste(new.convert('RGB').resize((1024, 1024), Image.NEAREST), (1054, 0))
            sh.save(os.path.splitext(a.sheet)[0] + '_tins.jpg', quality=92)
    if not a.only or 'props' in a.only:
        prop_pairs = []
        for paths, spec in PROPS:
            name = os.path.basename(paths[0])
            old = load_original(name, a.src, [os.path.dirname(p) for p in paths])
            if spec == 'cola_cans':
                new, nr, nw = cola_cans(old)
                print('recoloured', name, nr, 'red px,', nw, 'wave px')
            else:
                new = repaint(old, spec, 1300 + len(prop_pairs))
                print('relabelled', name, len(spec), 'labels')
            if not a.dry:
                for p in paths:
                    new.save(os.path.join(REPO, p), optimize=True)
            prop_pairs.append((name, old, new))
        if a.sheet:
            T = 512
            sh = Image.new('RGB', (T * 2 + 20, (T + 20) * len(prop_pairs)), (24, 24, 24))
            for i, (name, old, new) in enumerate(prop_pairs):
                y = i * (T + 20)
                ImageDraw.Draw(sh).text((4, y + 4), name + '   OLD | NEW', fill=(255, 230, 0))
                sh.paste(old.convert('RGB').resize((T, T), Image.NEAREST), (0, y + 20))
                sh.paste(new.convert('RGB').resize((T, T), Image.NEAREST), (T + 20, y + 20))
            sh.save(os.path.splitext(a.sheet)[0] + '_props.jpg', quality=90)
    if a.sheet and pairs:
        rows = []
        for name, old, new, spec in pairs:
            ys = [s['rect'][1] for s in spec] + [s['rect'][3] for s in spec]
            y0, y1 = max(0, min(ys) - 20), min(old.height, max(ys) + 20)
            o, n = old.crop((0, y0, old.width, y1)).convert('RGB'), new.crop((0, y0, new.width, y1)).convert('RGB')
            row = Image.new('RGB', (o.width * 2 + 30, o.height + 22), (24, 24, 24))
            row.paste(o, (0, 22)); row.paste(n, (o.width + 30, 22))
            ImageDraw.Draw(row).text((4, 4), f'{name}   OLD (pack photo)  |  NEW (repainted)   y {y0}-{y1}',
                                     fill=(255, 230, 0))
            rows.append(row)
        Wd = max(r.width for r in rows)
        sheet = Image.new('RGB', (Wd, sum(r.height for r in rows)), (24, 24, 24))
        y = 0
        for r in rows:
            sheet.paste(r, (0, y)); y += r.height
        sheet.save(a.sheet, quality=90)
        print('sheet', a.sheet, sheet.size)


if __name__ == '__main__':
    main()

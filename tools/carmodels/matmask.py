"""MATERIAL MASKS MADE HERE (12-23), for player and traffic shells whose delivery brings none and whose automatic fallback
(CarMatMaskBaker) failed review: which texel is glass (R), bright metal (G), trim and tyres (B), paint (A); 0 = lamps.
Writes Resources/CarMatMask/<shell>_matmask.png; the baker leaves these alone (CarMatMaskBaker.MadeHere).

  py -I tools/carmodels/matmask.py [shell ...]     reads the HD stage (PSX_CAR_HD_SRC, default the live one), never writes there

rally_coupe_98  the packed ORM names every material by its own numbers
fastback_96     the ORM does not know glass: windows = colourless dark faces above the belt; the rest from the ORM
pony_coupe_96   (12-24) the fallback, repaired: it was made when the wheels still read the body's sheet, and a ring of the old tyre lay as
                matt trim over the right door, the quarter behind it and a spot of the bonnet. What has the paint's own colour is paint
bmw_e30         a 128x128 pack sheet, no HD set: dark in every livery = glass above the belt, else trim
NOT coupe_88: whole, the car looks better with a mask (a black pillar), but its rear window is drawn as one mirrored half with
another panel straight above it in the sheet, and a BROKEN pane would then show a column of false shards down the middle.
"""
import sys, os, glob
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); GAME = os.path.join(os.path.dirname(os.path.dirname(HERE)), 'Assets/PSXRacing')
MODELS = os.path.join(GAME, 'Art/Car/Models'); OUT = os.path.join(GAME, 'Resources/CarMatMask'); LAMPS = os.path.join(GAME, 'Resources/CarLights')
STAGE = os.environ.get('PSX_CAR_HD_SRC') or r'C:\Users\mcgee\PSXHDStage\carhd'
BELT = {'fastback_96': .8107, 'bmw_e30': .9367}    # the belt line in the OBJ's own frame (m)
lum = lambda c: c @ [.30, .59, .11]
linear = lambda c: np.where(c < .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def isglass(c): hi, lo = c.max(-1), c.min(-1); return np.clip((.22 - lum(c)) / .22, 0, 1) * (1 - np.clip((hi - lo) / np.maximum(hi, .08) * 2.5 - .75, 0, 1))   # PSX/CarPaint's sheet rule

def faces(key):
    v, t, F = [], [], []
    for l in open(os.path.join(MODELS, key, key + '.obj'), encoding='utf-8-sig'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('f '): q = [[int(y or 1) - 1 for y in x.split('/')[:2]] for x in l.split()[1:]]; F += [(q[0], q[i], q[i + 1]) for i in range(1, len(q) - 1)]
    F = np.array(F); T, U = np.array(v)[F[..., 0]], np.array(t)[F[..., 1]]; N = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); A = np.linalg.norm(N, axis=1)
    return T, U, N[:, 1] / np.maximum(A, 1e-12), A / 2

def tap(im, uv):
    h, w = im.shape[:2]; im = im.reshape(h, w, -1); x = np.clip(uv[..., 0] * w - .5, 0, w - 1.001); y = np.clip((1 - uv[..., 1]) * h - .5, 0, h - 1.001); i, j = x.astype(int), y.astype(int); p, q = (x - i)[..., None], (y - j)[..., None]
    k, l = np.minimum(i + 1, w - 1), np.minimum(j + 1, h - 1); return (im[j, i] * (1 - p) + im[j, k] * p) * (1 - q) + (im[l, i] * (1 - p) + im[l, k] * p) * q

def drawn(U, W, H, grow):
    """the texels these faces read, and a rim of `grow`"""
    im = Image.new('L', (W, H), 0); d = ImageDraw.Draw(im)
    for t in U: q = [(p[0] * W - .5, (1 - p[1]) * H - .5) for p in t]; d.polygon(q, fill=255, outline=255); d.line(q + [q[0]], fill=255, width=int(1 + 2 * grow))
    return np.asarray(im) > 0

def lamps(key, W, H):
    f = os.path.join(LAMPS, key + '_lightmask.png')
    return (np.asarray(Image.open(f).convert('RGBA').resize((W, H), Image.BOX)) > 25).any(2) if os.path.exists(f) else np.zeros((H, W), bool)

def make(key):
    T, U, up, A = faces(key); mid = T.mean(1)
    if key == 'pony_coupe_96':
        m = np.asarray(Image.open(os.path.join(OUT, key + '_matmask.png')).convert('RGBA')) / 255.; H, W = m.shape[:2]
        c = np.asarray(Image.open(glob.glob(os.path.join(MODELS, key, 'textures', key + '*.png'))[0]).convert('RGB').resize((W, H), Image.BOX)) / 255.
        near = np.abs(c - np.median(c[m[..., 3] > .8], 0)).max(-1) < .10; ring = np.asarray(Image.fromarray(((near & (m[..., 2] > .5)) * 255).astype('u1')).filter(ImageFilter.MaxFilter(3))) > 0
        m[ring & near] = [0, 0, 0, 1]; return m
    if key == 'bmw_e30':
        S = [np.asarray(Image.open(f).convert('RGB')) / 255. for f in sorted(glob.glob(os.path.join(MODELS, key, 'textures', '*.png'))) if not os.path.basename(f).startswith('wheel')]
        c = S[0]; H, W = c.shape[:2]; l = lum(linear(c)); dark = np.min([isglass(linear(s)) for s in S], 0); same = np.ptp(np.stack(S), axis=0).max(-1) < .02
        win = (mid[:, 1] > BELT[key] - .10) & (up < .93) & (tap(dark, U.mean(1))[:, 0] > .3); dark = dark > .30; glass = drawn(U[win], W, H, 2) & dark
        hi, lo = c.max(-1), c.min(-1); trim = (dark | (hi - lo < .15 * np.maximum(hi, .05)) & same & (l < .25)) & ~glass    # the grey side strip has the same grey in every livery
        yy, xx = np.mgrid[0:H, 0:W]; wheel = np.hypot(xx - 82.5, yy - 113) < 15.5; metal = wheel & (l > .08); trim = (trim | wheel) & ~metal
        return np.stack([glass, metal, trim, ~(glass | metal | trim)], -1).astype(float)
    f = glob.glob(os.path.join(STAGE, key + '__*_orm.png'))[0]; o = np.asarray(Image.open(f)).astype(int); c = np.asarray(Image.open(f.replace('_orm', ''))).astype(float)[..., :3] / 255
    rough, met, coat = o[..., 1], o[..., 2], o[..., 3]; H, W = o.shape[:2]; k = W // 512; l = lum(c)
    if key == 'rally_coupe_98':
        glass = (np.abs(rough - 49) < 7) & (met < 8) & (np.abs(coat - 146) < 10) & (l < .3); metal = (met > 140) & (rough < 150); paint = (met >= 30) & (met <= 100) & (coat >= 40) & (rough < 140)
    else:
        win = (mid[:, 1] > BELT[key] - .10) & (up < .93) & (lum(tap(c, U.mean(1))) < .40) & (A > 1e-7) & (mid[:, 2] < T[..., 2].max() - .25)
        glass = drawn(U[win], W, H, 3) & (l < .50) & (c.max(-1) - c.min(-1) < .10); metal = met > 140; paint = (rough < 100) & (met < 20) & (l > .35) & ~glass
    metal &= l > .10; lamp = np.repeat(np.repeat(lamps(key, 512, 256), k, 0), k, 1)
    glass &= ~(np.asarray(Image.fromarray((lamp * 255).astype('u1')).filter(ImageFilter.MaxFilter(4 * k + 1))) > 0)
    paint &= ~glass & ~lamp; metal &= ~glass & ~paint & ~lamp; m = np.stack([glass, metal, ~(glass | paint | metal | lamp), paint], -1).astype(float).reshape(H // k, k, W // k, k, 4).mean((1, 3))
    if key == 'rally_coupe_98':    # the tailpipe reads one dark swatch nothing else uses: bright metal
        t = U * [512, 256]; t = t[(np.abs(t.mean(1) - [168, 8]) < 8).all(1)].reshape(-1, 2); a, b = np.floor(t.min(0)).astype(int) - 1, np.ceil(t.max(0)).astype(int) + 1; m[256 - b[1]:256 - a[1], a[0]:b[0]] = [0, 1, 0, 0]
    return m

if __name__ == '__main__':
    for key in sys.argv[1:] or ('rally_coupe_98', 'fastback_96', 'bmw_e30', 'pony_coupe_96'):
        m = (make(key) * 255 + .5).astype('u1'); Image.fromarray(m).save(os.path.join(OUT, key + '_matmask.png')); print(f'{key}: {m.shape[1]}x{m.shape[0]}, share glass / metal / trim / paint', (m > 127).mean((0, 1)).round(3))

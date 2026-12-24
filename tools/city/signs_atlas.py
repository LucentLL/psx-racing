"""signs_atlas.py - compose Charlotte's sign-face atlas (plan WP-23).

    py tools/city/signs_atlas.py            write the two PNGs (only if their bytes change)
    py tools/city/signs_atlas.py --check    compose in memory, exit 1 if the shipped PNGs differ
    py tools/city/signs_atlas.py --sheet X  also write a 2x preview sheet to X

Writes Assets/PSXRacing/Art/City/Signs/CitySigns.png (a 512 x 512 layout drawn at
4x since 2026-12-23: 2048 on the PC, PSXTextureCaps reduces it elsewhere; opaque) and CitySigns_night.png (128 x 128, the night mask PSX/Lit's
_NightMask reads: R = A = how brightly the texel glows after dark).

EVERY FACE IS MADE OF THE OWNER'S PACK PICTURES (owner rule; plan Q6's default,
"pack faces only"), and every brand is FICTIONAL (the owner: no real brands or
trademarks). Nothing is lettered in code: the only words on the faces are the
ones the pack pictures carry.
  * food: BurgerPiz `menu_burger.png` (burgers, fries), the All pack's
    `Foods_04.jpg` (a pepperoni pizza) and `Foods.jpg` (bananas, a watermelon);
    the game's own STACK BURGER and SLICE HOUSE are its burger on red and its
    pizza on green;
  * the filling stations' own brand-free badge and price box (city fuel r1:
    tools/city/fuel_art.py remakes the Gas_station pack's `6twelve` parody
    logo and its price board as PUMPWREN / FOOD MART / REGULAR 87 .99, read
    here from Assets/PSXRacing/Art/GasStation/Textures), and the pack's
    striped `Sign.jpg`; the Pizzeria pack's `sign.png` (PIZZA);
  * tin signs from the Pizzeria pack's `Decorative_Sign.png`, chosen after
    LOOKING at every one of its 36: "Burgers - Best in Town", the two "Eat Good
    Food", the dancing couple, and the NORTH CAROLINA licence plate (a made-up
    number). NOT used: the two CAMEL signs (a tobacco trademark), the
    Harley-Davidson bar-and-shield signs, the ones with a contour cola bottle,
    HOLLYWOOD GASOLINE (it may name a real brand of the past) and the
    fries-and-burger sign that
    reads like a burger chain's name;
  * for the trades with no shop sign in the packs, a picture of what they sell:
    a palm beach (the All pack's `Paintings.jpg`) for a motel, a gold bar (the
    PSX Mega Pack's `gold_bar_mp_1.png`) for a bank, the NEUROZAM-9 pill
    bottle's prescription label (its own pack, a made-up drug) for a pharmacy,
    a car wheel (the boggle vehicles pack, `2_door_coupe`) for tyres and car
    lots and a car wash, the PSX Textures pack's `water_1.png` for a car wash, a
    shirt (the All pack's `Clothing.png`; the blue one with a red pocket tab
    left out) and an old television (`Electronics.jpg`; the flat sets with a
    maker's name left out) for a strip mall's tenants; the coast and the
    desert mountains of `Paintings.jpg` for a tourism board;
  * the grounds are pack metal (the lamp posts' LifeSim House `Metal.jpg`,
    WP-07) tinted to the sign's colour, as the guardrails tint theirs; the same
    metal, dark and weathered, for poles and billboard backs, lighter and
    galvanised for gantry trusses.
NOT used although the plan listed them: the Buildings pack's `Shops_01-31`,
which are photographs of real storefronts with real business names and phone
numbers.

Every picture is WHOLE and at its own proportions (2026-12-23). The old code-drawn
gantry panels are gone: four more tenant pylons stand in their place.

THE LAYOUT IS SHARED WITH Scripts/City/CitySigns.cs (the Atlas table there):
pixel rectangles from the TOP-LEFT, every edge a multiple of 4 so the 128 px
night mask is in register.
"""
import sys, io, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, '..', '..'))
ART = os.environ.get('PSX_ART_DIR', r'C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing')
ART_ROOT = os.path.dirname(ART)     # the owner's whole art folder (the packs beside PSX Racing)
OUT_DIR = os.path.join(REPO, 'Assets', 'PSXRacing', 'Art', 'City', 'Signs')
ATLAS = os.path.join(OUT_DIR, 'CitySigns.png')
MASK = os.path.join(OUT_DIR, 'CitySigns_night.png')
METAL = os.path.join(REPO, 'Assets', 'PSXRacing', 'Art', 'LifeSim', 'House', 'Textures', 'Metal.jpg')
FUEL = os.path.join(REPO, 'Assets', 'PSXRacing', 'Art', 'GasStation', 'Textures')   # fuel_art.py's output

N = 512
S = 4                         # (2026-12-23) the sheet is drawn at S times the layout: 2048 px on the PC (PSXTextureCaps keeps 512 elsewhere)
# ---- the layout (x, y, w, h), top-left origin; CitySigns.cs mirrors it ----
BULLETIN = [(256 * (i % 2), 76 * (i // 2), 256, 76) for i in range(6)]      # 14 x 48 ft faces
POSTER = [(128 * i, 228, 128, 64) for i in range(4)]                         # 12 x 24 ft faces
POLE = [(64 * (i % 8), 292 + 64 * (i // 8), 64, 64) for i in range(20)]      # business cabinets (16-19, more tenant pylons, stand where
#                                                                              the unused gantry panels were)
METAL_DARK = (256, 420, 128, 92)
METAL_LIGHT = (384, 420, 128, 92)
LENS = (0, 484, 16, 16)       # a floodlight's lens
BLACK = (16, 484, 16, 16)     # cabinet sides
WHITE = (32, 484, 16, 16)

# what each business cabinet shows (CitySigns.KindCells picks them by trade)
POLE_CELLS = ['station badge', 'station price box', 'STACK BURGER', 'BURGERS tin', 'SLICE HOUSE', 'PIZZA banner', 'EAT GOOD FOOD tin',
              'motel (palm beach)', 'bank (gold bar)', 'pharmacy (Rx label)', 'car wash (wheel, water)', 'car lot (NC plate, wheels)',
              'tyres', 'strip mall tenants', 'grocer (produce)', 'lounge (dancers tin)', 'tenants 2', 'tenants 3', 'tenants 4', 'tenants 5']


def pack(rel, root=None):
    p = os.path.join(root or ART, rel)
    if not os.path.exists(p):
        sys.exit('missing pack file (set PSX_ART_DIR): ' + p)
    return Image.open(p).convert('RGBA')


def paste_fit(dst, img, box, mode='contain'):
    """Scale img into box (contain, cover or stretch), centred; alpha composited."""
    x, y, w, h = [round(v * S) for v in box]
    sw, sh = img.size
    if mode == 'stretch':
        nw, nh = w, h
    else:
        s = min(w / sw, h / sh) if mode == 'contain' else max(w / sw, h / sh)
        nw, nh = max(1, round(sw * s)), max(1, round(sh * s))
    im = img.resize((nw, nh), Image.LANCZOS)
    if mode == 'cover':
        l, t = (nw - w) // 2, (nh - h) // 2
        im = im.crop((l, t, l + w, t + h)); nw, nh = w, h
    layer = Image.new('RGBA', dst.size, (0, 0, 0, 0))
    layer.paste(im, (x + (w - nw) // 2, y + (h - nh) // 2))
    dst.alpha_composite(layer)


def key_to_alpha(img, test):
    """Clear the pixels a pack picture's backdrop is made of (white, black, grey)."""
    px = img.load()
    for yy in range(img.size[1]):
        for xx in range(img.size[0]):
            r, g, b, a = px[xx, yy]
            if test(r, g, b):
                px[xx, yy] = (r, g, b, 0)
    return img


def white_to_alpha(img, thr=236):
    return key_to_alpha(img, lambda r, g, b: r > thr and g > thr and b > thr)


def black_to_alpha(img, thr=18):
    return key_to_alpha(img, lambda r, g, b: r < thr and g < thr and b < thr)


def grey_to_alpha(img, key=(150, 150, 150), tol=26):
    return key_to_alpha(img, lambda r, g, b: abs(r - key[0]) < tol and abs(g - key[1]) < tol and abs(b - key[2]) < tol)


_metal = None


def ground(dst, box, rgb):
    """A sign's ground: the pack metal, tinted to the sign's colour (its grain kept)."""
    global _metal
    if _metal is None:
        _metal = Image.open(METAL).convert('L')
    x, y, w, h = [round(v * S) for v in box]
    m = np.asarray(_metal.resize((max(w, 64 * S), max(h, 64 * S)), Image.LANCZOS).crop((0, 0, w, h))).astype(np.float64)
    k = 0.82 + 0.18 * m / max(1.0, m.mean())
    out = np.zeros((h, w, 4), np.uint8)
    out[..., :3] = np.clip(np.round(k[..., None] * np.array(rgb, np.float64)), 0, 255)
    out[..., 3] = 255
    dst.alpha_composite(Image.fromarray(out, 'RGBA'), (x, y))


def oval(img):
    """The picture's own oval, whole; nothing of its neighbours on the pack's sheet."""
    big = Image.new('L', (img.width * 4, img.height * 4), 0)
    ImageDraw.Draw(big).ellipse((3, 3, big.width - 4, big.height - 4), fill=255)
    img = img.convert('RGBA')
    img.putalpha(big.resize(img.size, Image.LANCZOS))
    return img


def largest(mask):
    """The mask's largest piece alone: the picture itself, not the scrap of its neighbour in the crop's corner."""
    left, best = mask.copy(), np.zeros(mask.shape, bool)
    while left.any():
        piece = np.zeros(mask.shape, bool)
        y, x = np.argwhere(left)[0]
        piece[y, x] = True
        while True:
            g = piece.copy()
            g[1:] |= piece[:-1]; g[:-1] |= piece[1:]; g[:, 1:] |= piece[:, :-1]; g[:, :-1] |= piece[:, 1:]
            g &= left
            if (g == piece).all():
                break
            piece = g
        if piece.sum() > best.sum():
            best = piece
        left &= ~piece
    return best


def cut_out(img, thr=238, whole=True):
    """A picture on white, without its white: only the white that reaches the edge goes (the buns' seeds and highlights stay), and the
    rim's half-white pixels take their inner neighbours' colour, so no white fringe is left on a coloured ground."""
    a = np.asarray(img.convert('RGB')).astype(np.float64)
    white = a.min(axis=2) > thr - 14
    out = np.zeros(white.shape, bool)
    out[0], out[-1], out[:, 0], out[:, -1] = white[0], white[-1], white[:, 0], white[:, -1]
    while True:
        g = out.copy()
        g[1:] |= out[:-1]; g[:-1] |= out[1:]; g[:, 1:] |= out[:, :-1]; g[:, :-1] |= out[:, 1:]
        g &= white
        if (g == out).all():
            break
        out = g
    keep = largest(~out) if whole else ~out
    near = lambda m: m | np.roll(m, 1, 0) | np.roll(m, -1, 0) | np.roll(m, 1, 1) | np.roll(m, -1, 1)
    core = ~near(near(out))                                    # two pixels in from the rim: the picture's own colours
    core &= keep
    col, have = a * core[..., None], core.astype(np.float64)
    for _ in range(6):                                         # and they run outwards over the rim and under the clear part
        s1, h1 = np.zeros_like(col), np.zeros_like(have)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                s1 += np.roll(col, (dy, dx), (0, 1)); h1 += np.roll(have, (dy, dx), (0, 1))
        new = (have == 0) & (h1 > 0)
        col[new] = s1[new] / h1[new][:, None]; have[new] = 1
    alpha = np.asarray(Image.fromarray((keep * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))).astype(np.float64)
    return Image.fromarray(np.dstack([col, np.clip((alpha - 96) * 1.9, 0, 255)]).astype(np.uint8), 'RGBA')


def frame(dst, box, rgb, bw=2):
    """A cabinet's rim: the pack metal, dark."""
    x, y, w, h = box
    for (fx, fy, fw, fh) in ((x, y, w, bw), (x, y + h - bw, w, bw), (x, y, bw, h), (x + w - bw, y, bw, h)):
        ground(dst, (fx, fy, fw, fh), rgb)


def compose():
    atlas = Image.new('RGBA', (N * S, N * S), (40, 40, 40, 255))

    # ---- pack pictures
    menu = pack(r'BurgerPiz\BurgerPiz\Textures\menu_burger.png')
    burger = cut_out(menu.crop((399, 13, 511, 102)))                    # (whole since 2026-12-23: both were cut at their edges)
    b2 = menu.crop((386, 130, 471, 205)).convert('RGB'); [b2.paste((255, 255, 255), q) for q in ((77, 0, 85, 33), (80, 0, 85, 53), (82, 53, 85, 75), (0, 39, 5, 57))]   # (its neighbours on the menu)
    burger2 = cut_out(b2)
    fries = cut_out(menu.crop((14, 148, 124, 199)))
    drinks = cut_out(menu.crop((262, 320, 388, 402)), whole=False)
    foods4 = pack(r'All\All\Textures\Foods_04.jpg')
    pizza = oval(foods4.crop((701, 521, 951, 771)))
    pizza2 = oval(foods4.crop((214, 509, 438, 732)))
    waffle = foods4.crop((11, 698, 131, 871))
    foods = pack(r'All\All\Textures\Foods.jpg')
    banana = black_to_alpha(foods.crop((835, 38, 925, 257)).copy())
    ba = np.asarray(banana).copy(); ba[..., 3] = np.where(largest(ba[..., 3] > 0), 255, 0)
    banana = Image.fromarray(ba, 'RGBA')
    melon = oval(foods.crop((257, 820, 382, 982)))
    cantaloupe = oval(foods.crop((411, 259, 508, 357)))
    papaya = oval(foods.crop((350, 31, 410, 98)))
    # the filling stations' badge and price box: the brand-free remake (fuel_art.py), not the pack's parody
    logo6 = Image.open(os.path.join(FUEL, '6twelve.jpg')).convert('RGBA').crop((30, 30, 226, 226))
    board6 = Image.open(os.path.join(FUEL, '6twelve_Sign.png')).convert('RGBA')
    prices = board6.crop((95, 168, 165, 238))       # REGULAR 87 over the flip numerals
    stripes = pack(r'Gas_station\Gas_station\Textures\Sign.jpg')
    pizza_banner = pack(r'Pizzeria\Pizzeria\Textures\sign.png').crop((0, 0, 360, 165))
    deco = pack(r'Pizzeria\Pizzeria\Textures\Decorative_Sign.png')
    tin_burgers = deco.crop((258, 113, 347, 174))      # "Burgers - Best in Town"
    tin_eat1 = deco.crop((343, 202, 427, 253))          # "Eat Good Food" (two burgers)
    tin_eat2 = deco.crop((106, 224, 193, 268))          # "EAT GOOD FOOD"
    tin_dance = deco.crop((193, 102, 252, 180))         # a couple dancing
    plate_nc = deco.crop((103, 62, 172, 96))            # NORTH CAROLINA, a made-up number
    paintings = pack(r'All\All\Textures\Paintings.jpg')
    palms = paintings.crop((258, 0, 514, 190))
    desert = paintings.crop((514, 268, 774, 460))
    shirt = black_to_alpha(pack(r'All\All\Textures\Clothing.png').crop((8, 165, 160, 370)).copy())
    radio = pack(r'All\All\Textures\Electronics.jpg').crop((130, 335, 274, 422))
    tv = pack(r'All\All\Textures\Electronics.jpg').crop((660, 0, 900, 155))
    gold = pack(r'PSX Mega Pack v3.2.1\PSX Mega Pack\Textures\gold_bar_mp_1.png', ART_ROOT).crop((0, 0, 64, 64))
    rx = pack(r'NEUROZAM-9_PSX_PillBottle\NEUROZAM-9_PSX_PillBottle\T_PillBottle_PSX.png', ART_ROOT).crop((2, 15, 97, 59))
    wheel = pack(r'psx_vehicles_by_boggle_V28062025\psx_vehicles_by_boggle\American\2_door_coupe\textures\Candy Apple Red.png', ART_ROOT).crop((0, 0, 33, 33))
    wheel = oval(wheel)
    water = pack(r'PSX Textures v3.1\PSX Textures\256\Color Maps\water_1.png', ART_ROOT)

    RED, YEL, WHT, GRN, CRM = (186, 32, 26), (240, 200, 40), (236, 234, 226), (22, 96, 48), (232, 214, 176)
    BLU, NAVY, DGRN, INK, PLUM, BRN = (30, 110, 190), (22, 50, 120), (18, 70, 50), (26, 26, 28), (60, 26, 80), (84, 70, 56)

    # ---- bulletins (256 x 76)
    b = BULLETIN
    ground(atlas, b[0], NAVY)                                            # STACK BURGER
    paste_fit(atlas, fries, (b[0][0] + 4, b[0][1] + 10, 80, 56))
    paste_fit(atlas, tin_burgers, (b[0][0] + 86, b[0][1] + 6, 84, 64))
    paste_fit(atlas, burger, (b[0][0] + 172, b[0][1] + 2, 82, 72))

    ground(atlas, b[1], GRN)                                             # SLICE HOUSE
    paste_fit(atlas, pizza, (b[1][0] + 4, b[1][1] + 4, 68, 68))
    ground(atlas, (b[1][0] + 78, b[1][1] + 8, 172, 60), WHT)
    paste_fit(atlas, pizza_banner, (b[1][0] + 80, b[1][1] + 10, 168, 56))

    ground(atlas, b[2], WHT)                                             # a filling station
    paste_fit(atlas, stripes, (b[2][0], b[2][1], 256, 12), mode='stretch')
    paste_fit(atlas, logo6, (b[2][0] + 8, b[2][1] + 14, 60, 60))
    paste_fit(atlas, prices, (b[2][0] + 78, b[2][1] + 14, 66, 60))
    paste_fit(atlas, logo6, (b[2][0] + 180, b[2][1] + 14, 60, 60))

    ground(atlas, b[3], CRM)                                             # Eat Good Food
    paste_fit(atlas, tin_eat1, (b[3][0] + 4, b[3][1] + 4, 120, 68))
    paste_fit(atlas, tin_eat2, (b[3][0] + 130, b[3][1] + 6, 122, 64))

    ground(atlas, b[4], BLU)                                             # Burgers, best in town
    paste_fit(atlas, tin_burgers, (b[4][0] + 4, b[4][1] + 4, 110, 68))
    paste_fit(atlas, fries, (b[4][0] + 116, b[4][1] + 8, 60, 60))
    paste_fit(atlas, burger2, (b[4][0] + 180, b[4][1] + 4, 72, 68))

    ground(atlas, b[5], WHT)                                             # a tourism board: the coast, the mountains
    paste_fit(atlas, palms, (b[5][0] + 4, b[5][1] + 4, 124, 68), mode='cover')
    paste_fit(atlas, desert, (b[5][0] + 132, b[5][1] + 4, 120, 68), mode='cover')

    # ---- posters (128 x 64)
    p = POSTER
    ground(atlas, p[0], CRM); paste_fit(atlas, tin_eat2, (p[0][0] + 2, p[0][1] + 2, 124, 60))
    ground(atlas, p[1], NAVY); paste_fit(atlas, tin_burgers, (p[1][0] + 2, p[1][1] + 2, 124, 60))
    ground(atlas, p[2], WHT)
    paste_fit(atlas, logo6, (p[2][0] + 2, p[2][1] + 4, 56, 56))
    paste_fit(atlas, prices, (p[2][0] + 62, p[2][1] + 2, 64, 60))
    ground(atlas, p[3], GRN)
    paste_fit(atlas, pizza, (p[3][0] + 2, p[3][1] + 2, 60, 60))
    ground(atlas, (p[3][0] + 64, p[3][1] + 10, 62, 44), WHT)
    paste_fit(atlas, pizza_banner, (p[3][0] + 65, p[3][1] + 12, 60, 40))

    # ---- business cabinets (64 x 64)
    f = POLE

    def band(i, top=True, h=12):
        x, y, w, hh = f[i]
        paste_fit(atlas, stripes, (x, y if top else y + hh - h, w, h), mode='stretch')

    ground(atlas, f[0], WHT); paste_fit(atlas, logo6, f[0])              # a filling station's badge
    ground(atlas, f[1], WHT); band(1, h=14)                               # its price board
    paste_fit(atlas, prices, (f[1][0] + 4, f[1][1] + 16, 56, 46))
    # (2026-12-23, coordinator: "every pole sign must show its whole picture at its own proportions": a wide picture keeps its shape and a
    # second whole one fills the square under it; nothing is cut at the board's edge. No red with yellow under a burger: that is a chain's.)
    def pic(i, img, bx, by, bw, bh, mode='contain'):
        paste_fit(atlas, img, (f[i][0] + bx, f[i][1] + by, bw, bh), mode=mode)

    ground(atlas, f[2], DGRN); pic(2, burger, 4, 6, 56, 52)                                       # STACK BURGER
    ground(atlas, f[3], CRM); pic(3, tin_burgers, 3, 2, 58, 40); pic(3, fries, 8, 43, 48, 19)      # BURGERS
    ground(atlas, f[4], GRN); pic(4, pizza, 4, 4, 56, 56)                                         # SLICE HOUSE
    ground(atlas, f[5], WHT); pic(5, pizza_banner, 3, 3, 58, 27); pic(5, pizza2, 16, 31, 32, 31)  # PIZZA
    ground(atlas, f[6], CRM); pic(6, tin_eat1, 3, 2, 58, 37); pic(6, burger2, 4, 41, 26, 21); pic(6, drinks, 33, 41, 28, 21)   # EAT GOOD FOOD
    ground(atlas, f[7], BLU); band(7); pic(7, palms, 3, 16, 58, 44)                               # motel: the palm beach
    ground(atlas, f[8], DGRN); pic(8, gold, 8, 8, 48, 48)                                         # bank: a gold bar
    ground(atlas, f[9], WHT); band(9); pic(9, rx, 3, 20, 58, 36)                                  # pharmacy: the Rx label
    ground(atlas, f[10], BLU); pic(10, water, 1, 42, 62, 21, 'cover'); pic(10, wheel, 13, 3, 38, 38)                                       # car wash
    ground(atlas, f[11], WHT); band(11); pic(11, plate_nc, 3, 13, 58, 29); pic(11, wheel, 9, 43, 19, 19); pic(11, wheel, 36, 43, 19, 19)   # car lot
    ground(atlas, f[12], (196, 202, 206)); pic(12, wheel, 4, 4, 27, 27); pic(12, wheel, 33, 4, 27, 27); pic(12, wheel, 18.5, 33, 27, 27)   # tyres
    ground(atlas, f[14], GRN); pic(14, banana, 5, 4, 20, 34); pic(14, melon, 27, 4, 32, 34); pic(14, cantaloupe, 7, 39, 22, 22); pic(14, papaya, 36, 39, 20, 22)   # grocer
    ground(atlas, f[15], PLUM); pic(15, tin_dance, 6, 2, 52, 60)                                  # lounge: the dancers
    for i, tenants in ((13, ((WHT, shirt), (INK, tv), (GRN, pizza), (CRM, burger2))), (16, ((CRM, waffle), (WHT, wheel), (NAVY, pizza2), (WHT, fries))),
                       (17, ((CRM, radio), (GRN, burger), (WHT, melon), (INK, tv))), (18, ((WHT, pizza2), (CRM, shirt), (BLU, drinks), (WHT, radio))),
                       (19, ((DGRN, cantaloupe), (WHT, tin_eat2), (CRM, wheel), (NAVY, shirt)))):  # a strip mall's tenant pylon
        ground(atlas, f[i], BRN if i != 17 else DGRN)
        paste_fit(atlas, stripes, (f[i][0], f[i][1], 64, 10), mode='stretch')
        for k, (bg, img) in enumerate(tenants):
            tx, ty = 4 + 29 * (k % 2), 13 + 25 * (k // 2)
            ground(atlas, (f[i][0] + tx, f[i][1] + ty, 27, 23), bg)
            pic(i, img, tx + 1.5, ty + 1.5, 24, 20)
    for i in range(len(f)):
        frame(atlas, f[i], (20, 20, 22), 1)

    # ---- metal (pack), lens, cabinet sides
    metal = Image.open(METAL).convert('RGB')
    for box, tint in ((METAL_DARK, (0.42, 0.43, 0.46)), (METAL_LIGHT, (0.80, 0.81, 0.82))):
        x, y, w, h = [v * S for v in box]
        m = metal.resize((w, h), Image.LANCZOS)
        r, g, bl = m.split()
        m = Image.merge('RGB', [c.point(lambda v, k=k: min(255, round(v * k))) for c, k in zip((r, g, bl), tint)])
        atlas.paste(m, (x, y))
    ground(atlas, LENS, (255, 244, 214))
    ground(atlas, BLACK, (24, 24, 26))
    ground(atlas, WHITE, (236, 236, 232))

    atlas = atlas.convert('RGB')

    # ---- the night mask: R = A = glow
    mask = Image.new('RGBA', (N // 4, N // 4), (0, 0, 0, 0))
    md = ImageDraw.Draw(mask)
    for box in BULLETIN + POSTER:     # floodlit from the lamps under the face: brightest at the foot
        x, y, w, h = [v // 4 for v in box]
        for k in range(h):
            v = round(255 * (0.62 + 0.38 * (k + 0.5) / h))
            md.line((x, y + k, x + w - 1, y + k), fill=(v, 0, 255, v))
    for box in POLE:                  # lit from inside
        x, y, w, h = [v // 4 for v in box]
        md.rectangle((x, y, x + w - 1, y + h - 1), fill=(140, 0, 255, 140))   # (140 of 255: at 235 a dark green board was lime at night)
    x, y, w, h = [v // 4 for v in LENS]
    md.rectangle((x, y, x + w - 1, y + h - 1), fill=(255, 0, 255, 255))
    return atlas, mask


def png_bytes(im):
    bio = io.BytesIO()
    im.save(bio, 'PNG', optimize=False)
    return bio.getvalue()


def main():
    check = '--check' in sys.argv
    atlas, mask = compose()
    out = [(ATLAS, png_bytes(atlas)), (MASK, png_bytes(mask))]
    if '--sheet' in sys.argv:
        sheet = sys.argv[sys.argv.index('--sheet') + 1]
        atlas.save(sheet)
    bad = 0
    for path, data in out:
        have = open(path, 'rb').read() if os.path.exists(path) else None
        if check:
            if have != data:
                print('DIFFERS', path); bad += 1
            continue
        if have == data:
            print('same', path); continue
        os.makedirs(os.path.dirname(path), exist_ok=True)
        open(path, 'wb').write(data)
        print('wrote', path, len(data), 'bytes')
    if check:
        print('SIGNS ATLAS ' + ('OK' if bad == 0 else 'DIFFERS'))
        sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()

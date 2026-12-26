"""The pictures of the desk around the home computer (LAB "pcroom", Scripts/Devices/PcRoom.cs): paneling, desk top, two posters,
and one sheet with the speaker's front, the tapes' spines and the directory's back. All drawn here; nothing taken from anywhere.
    python tools/pc-room-art.py            -> Assets/PSXRacing/Resources/Devices/PcRoom/*.png (their .meta files are kept)
The paneling and the desk top repeat: their noise is made from whole waves, so they run on over every edge."""
import os, sys, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "PSXRacing", "Resources", "Devices", "PcRoom")
rng = np.random.default_rng(1224)

def grain(h, w, along, across, seed):
    """Noise that wraps both ways, long in one direction (cycles per picture: along, across)."""
    r = np.random.default_rng(seed); f = np.fft.fft2(r.standard_normal((h, w)))
    y = np.abs(np.fft.fftfreq(h) * h)[:, None]; x = np.abs(np.fft.fftfreq(w) * w)[None, :]
    f *= np.exp(-(y / along) ** 2) * np.exp(-(x / across) ** 2); f[0, 0] = 0
    n = np.real(np.fft.ifft2(f)); return n / n.std()

def save(a, name):
    im = a if isinstance(a, Image.Image) else Image.fromarray(np.clip(a, 0, 255).astype("uint8"))
    im.save(os.path.join(out, name), optimize=True); print(name, im.size)

# ---- paneling: 1.2 m of wall, eight boards of three widths, a groove between two ----
N = 1024
wide = [150, 110, 140, 118, 156, 104, 132, 114]; assert sum(wide) == N
a = np.zeros((N, N, 3)); x0 = 0
for i, w in enumerate(wide):
    tone = np.array([112, 74, 44.0]) * (0.90 + 0.20 * rng.random())
    # (every board has its own piece of the grain: cut from a wrapping sheet, so each still wraps up and down)
    g = grain(N, N, 5, 90, 50 + i)[:, :w]; fine = grain(N, N, 14, 330, 90 + i)[:, :w]; cloud = grain(N, N, 3, 5, 130 + i)[:, :w]
    v = 1 + 0.085 * g + 0.055 * fine + 0.05 * cloud
    a[:, x0:x0 + w] = tone * v[..., None]
    x0 += w
col = np.arange(N); x0 = 0; shade = np.ones(N)
for w in wide:   # the groove stands on the board's left edge: 5 px dark, a bright lip beside it; the first one wraps
    for d in range(-9, 10):
        k = (x0 + d) % N
        shade[k] = min(shade[k], {0: .22, 1: .26, 2: .34, -1: .26, -2: .40}.get(d, 1 - 0.20 * np.exp(-(abs(d) - 2) / 2.6)))
    shade[(x0 + 6) % N] *= 1.16
    x0 += w
a *= shade[None, :, None]
save(a, "paneling.png")

# ---- the desk top: 1.0 x 0.5 m, half a millimeter to a pixel, grain left to right: five oak boards glued edge to edge.
# Year rings are thin lines that bend a little and close up; the pores are short dark strokes, most of them along the rings. ----
H, W = 1024, 2048
def line(n, sharp, seed):
    """A closed curve of n rough waves over the board's sheet: what a cut through the year rings shows."""
    r = np.random.default_rng(seed); f = np.fft.rfft(r.standard_normal(H)); k = np.arange(len(f))
    f *= np.exp(-((k - n) / (n * .55)) ** 2); f[0] = 0; q = np.fft.irfft(f, H); q /= q.std(); return np.tanh(q * sharp) if sharp else q
yy, xx = np.mgrid[0:H, 0:W].astype(float)
edges = [0, 212, 398, 624, 818, H]; v = np.zeros((H, W)); warm = np.zeros((H, W))
for i in range(5):
    y0, y1 = edges[i], edges[i + 1]; r = np.random.default_rng(700 + i)
    bend = grain(H, W, 3, 2, 710 + i) * 15 + grain(H, W, 10, 4, 720 + i) * 3.0 + grain(H, W, 40, 14, 730 + i) * .8
    at = np.mod(yy + bend, H); lo = at.astype(int) % H; k = at - np.floor(at)
    def cut(c): return c[lo] * (1 - k) + c[(lo + 1) % H] * k
    ring = cut(line(62, 1.3, 740 + i)); thin = cut(line(210, 0, 750 + i))
    pore = np.clip(grain(H, W, 420, 26, 760 + i) + .55 * ring - 1.35, 0, 1.3); ray = np.clip(grain(H, W, 300, 60, 770 + i) - 2.0, 0, 1)
    b = 1 + .030 * grain(H, W, 5, 3, 780 + i) - .070 * ring - .026 * thin - .30 * pore + .10 * ray + .018 * grain(H, W, 420, 120, 790 + i)
    v[y0:y1] = b[y0:y1] * (1 + .055 * (r.random() * 2 - 1)); warm[y0:y1] = .05 * (r.random() * 2 - 1)
for e in edges[:-1]:   # the glued joint: a hair line, a little dirt in it
    for d, m in ((-2, .97), (-1, .86), (0, .66), (1, .90), (2, .98)): v[(e + d) % H] *= m
save(np.stack([124 * v * (1 + .4 * warm), 82 * v, 49 * v ** 1.06 * (1 - warm)], -1), "desk.png")

# ---- the poster: a mountain road at night, own drawing. Twice: 640 wide for a window with wall enough, and 400 wide, all of
# it inside the strip a 16:9 window shows beside the monitor (PcRoom.Fit takes the one that hangs whole) ----
from PIL import ImageChops
def font(n, s):
    return ImageFont.truetype(os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", n), s)
def poster(name, W, sun, road_dx, car_at, grow):
    """W x 900 units, drawn `grow` times as large. sun: middle and radius; road_dx: the road's shift; car_at: (x, foot, size) of the car."""
    H = 900; S = 2 * grow; I = lambda v: int(round(v * S))
    im = Image.new("RGB", (I(W), I(H))); d = ImageDraw.Draw(im)
    for y in range(I(H)):
        k = min(1, y / I(H) / .62)
        d.line([(0, y), (I(W), y)], fill=tuple(int(p + (q - p) * k) for p, q in zip((18, 20, 58), (232, 104, 64))))
    cx, cy, r = I(sun[0]), I(395), I(sun[1])
    for y in range(cy - r, cy + r):   # the sun, cut by bands that widen downward
        t = (y - cy + r) / (2 * r); band = (t * 11) % 1
        if t > .45 and band < (t - .40) * .9: continue
        h = int((r * r - (y - cy) ** 2) ** .5); c0 = tuple(int(p + (q - p) * t) for p, q in zip((255, 226, 120), (246, 92, 92)))
        d.line([(cx - h, y), (cx + h, y)], fill=c0)
    def ridge(base, amp, seed, fill):
        r2 = np.random.default_rng(seed); xs = np.arange(0, W * 2 + 1, 4); y = np.zeros(len(xs))
        for n in range(1, 9): y += np.sin(xs / 1280 * np.pi * n * 1.7 + r2.random() * 7) / n
        d.polygon([(0, I(H))] + [(int(x * grow), I(base + amp * v)) for x, v in zip(xs, y)] + [(I(W), I(H))], fill=fill)
    ridge(470, 26, 3, (96, 58, 110)); ridge(520, 30, 5, (62, 42, 92)); ridge(585, 22, 9, (34, 28, 66))
    d.polygon([(0, I(H)), (0, I(690)), (I(200), I(640)), (I(W), I(660)), (I(W), I(H))], fill=(20, 18, 40))
    # the road comes at the reader in one long bend
    R = lambda pts: [(I(x + road_dx), I(y)) for x, y in pts]
    d.polygon(R([(330, 612), (352, 612), (470, 650), (560, 710), (600, 790), (590, 900), (120, 900), (250, 800), (330, 720), (352, 660)]), fill=(44, 42, 58))
    for q in ([(345, 622), (349, 622), (414, 662), (408, 662)], [(424, 672), (432, 670), (452, 706), (438, 708)], [(446, 726), (464, 722), (458, 772), (434, 772)], [(428, 792), (458, 792), (433, 834), (399, 834)]):
        d.polygon(R(q), fill=(236, 190, 90))
    # a low wedge of a car (no real one's), lamps on
    X = lambda x: I(car_at[0] + (x - 360) * car_at[2]); Y = lambda y: I(car_at[1] + (y - 826) * car_at[2])
    d.polygon([(X(x), Y(y)) for x, y in [(250, 786), (262, 752), (300, 738), (328, 712), (398, 712), (430, 740), (462, 756), (470, 786), (464, 806), (256, 806)]], fill=(196, 40, 48))
    d.polygon([(X(x), Y(y)) for x, y in [(308, 738), (334, 717), (393, 717), (418, 739)]], fill=(28, 30, 54))
    d.rectangle([X(252), Y(786), X(468), Y(796)], fill=(120, 20, 34))
    for x in (272, 428): d.rounded_rectangle([X(x), Y(762), X(x + 26), Y(776)], I(3), fill=(255, 244, 196))
    for x in (264, 432): d.rounded_rectangle([X(x), Y(800), X(x + 28), Y(826)], I(5), fill=(12, 12, 18))
    glow = Image.new("RGB", im.size); gd = ImageDraw.Draw(glow)
    for x in (285, 441): gd.ellipse([X(x - 42), Y(730), X(x + 42), Y(808)], fill=(120, 104, 60))
    im = ImageChops.screen(im, glow.filter(ImageFilter.GaussianBlur(16 * S)))
    d = ImageDraw.Draw(im)
    big, small = font("ariblk.ttf", I(74)), font("arialbd.ttf", I(28))
    for k, line in enumerate(("NIGHT", "ON THE", "RIDGE")):
        d.text((I(34), I(34 + 74 * k)), line, font=big, fill=(255, 214, 120) if k != 1 else (255, 240, 214))
    for k, line in enumerate(("TWO LANES.", "NO SHOULDER.")): d.text((I(36), I(813 + 31 * k)), line, font=small, fill=(247, 226, 170))
    w, h = int(W * grow), int(H * grow)
    im = im.resize((w, h), Image.LANCZOS)
    p = np.asarray(im).astype(float); p *= (1 + 0.02 * grain(h, w, 260, 260, 77))[..., None]   # paper
    e = Image.fromarray(np.clip(p, 0, 255).astype("uint8")); d = ImageDraw.Draw(e); d.rectangle([0, 0, w - 1, h - 1], outline=(236, 228, 208), width=int(12 * grow))
    save(e, name)
poster("poster.png", 640, (400, 150), 0, (360, 826, 1.0), 1)
poster("poster_tall.png", 400, (236, 122), -172, (184, 800, 0.90), 1.5)

# ---- the sheet: speaker front (left half), tape spines (top right), the directory's back (below them) ----
im = Image.new("RGB", (1024, 1024), (196, 188, 166)); d = ImageDraw.Draw(im)
d.rounded_rectangle([14, 14, 497, 1009], 34, outline=(166, 158, 138), width=6)
d.rounded_rectangle([46, 50, 465, 806], 26, fill=(52, 46, 42))
dots = np.asarray(im).astype(float)
yy, xx = np.mgrid[0:1024, 0:1024]
cloth = (xx > 52) & (xx < 460) & (yy > 56) & (yy < 800)
weave = 1 + 0.30 * (np.sin(xx * np.pi / 4) * np.sin(yy * np.pi / 4))
cone = np.hypot(xx - 256, yy - 540); tweeter = np.hypot(xx - 256, yy - 190)
v = np.where(cone < 176, 0.72 + 0.10 * (cone / 176), 1.0) * np.where(np.abs(cone - 176) < 6, 1.35, 1) * np.where(tweeter < 66, 0.66, 1.0) * np.where(np.abs(tweeter - 66) < 5, 1.3, 1)
dots[cloth] = (np.array([66, 58, 52.0]) * (weave * v)[..., None])[cloth]
im = Image.fromarray(np.clip(dots, 0, 255).astype("uint8")); d = ImageDraw.Draw(im)
d.ellipse([204, 850, 308, 954], fill=(150, 142, 122)); d.ellipse([214, 858, 298, 942], fill=(208, 200, 180)); d.line([(256, 862), (256, 892)], fill=(70, 64, 56), width=8)
d.ellipse([388, 886, 412, 910], fill=(70, 190, 90)); d.text((84, 884), "VOLUME", font=font("arialbd.ttf", 26), fill=(96, 90, 78))
def hand(n, s):
    for k in ("inkfree.ttf", "segoepr.ttf", "comic.ttf"):
        try: return font(k, s)
        except OSError: pass
    return font("arial.ttf", s)
spines = ["LAKE LURE  6/12", "UPTOWN LOOP, WET", "DON'T TAPE OVER!", "PARKWAY AT DAWN", "RACE 4 + CRASH", "MEET, FRIDAY"]
for k, w in enumerate(spines):   # 512 x 85 each
    y = 6 + k * 85
    d.rectangle([512, y - 6, 1023, y + 79], fill=(26, 26, 30)); d.line([(512, y - 5), (1023, y - 5)], fill=(62, 62, 70), width=3); d.line([(512, y + 77), (1023, y + 77)], fill=(8, 8, 10), width=4)
    d.rounded_rectangle([536, y + 8, 936, y + 66], 4, fill=[(238, 234, 220), (240, 226, 150), (238, 234, 220), (196, 222, 236), (238, 234, 220), (240, 200, 186)][k])
    d.rectangle([536, y + 8, 554, y + 66], fill=[(190, 50, 46), (60, 90, 160), (40, 40, 46), (190, 50, 46), (60, 130, 80), (60, 90, 160)][k])
    f = hand(None, 40)
    while d.textlength(w, font=f) > 366: f = hand(None, f.size - 2)
    d.text((566, y + 37), w, font=f, fill=(26, 34, 96), anchor="lm")
y = 520
d.rectangle([512, y, 1023, y + 180], fill=(238, 196, 46))
for k in range(26): d.line([(512, y + 4 + k * 7), (1023, y + 4 + k * 7)], fill=(232, 188, 40), width=1)
d.rectangle([512, y + 24, 1023, y + 34], fill=(40, 40, 44)); d.rectangle([512, y + 146, 1023, y + 156], fill=(40, 40, 44))
d.text((767, y + 90), "CITY DIRECTORY", font=font("ariblk.ttf", 48), fill=(34, 34, 38), anchor="mm")
d.rectangle([512, 710, 1023, 860], fill=(224, 218, 202))   # the edge of its pages
for k in range(50): d.line([(512, 711 + k * 3), (1023, 711 + k * 3)], fill=(206, 199, 182) if k % 2 else (232, 227, 213))
d.rectangle([512, 870, 1023, 1023], fill=(26, 26, 30))      # a tape's top
d.rounded_rectangle([560, 890, 975, 1004], 6, fill=(236, 232, 218)); d.line([(590, 934), (945, 934)], fill=(150, 160, 190), width=2); d.line([(590, 966), (945, 966)], fill=(150, 160, 190), width=2)
save(im, "things.png")

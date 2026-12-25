"""UPTOWN KIT, the walls tuned (uptown-1224): Codex's wall art given the depth it lost beside the city's old walls - by day the glass at
about a third of its light in punched windows and two thirds in curtain walls, every pane and floor its own value, blinds, a thin shade under
the head. Walls, bricks and stone frames stay as Codex drew them, except the charcoal brick (its gray) and the pale block (column 15). It
rewrites the colour slices INSIDE THE KIT (made by tools/uptown-kit.ps1 -Make; run this after every -Make), never the art package.

PSX/Lit mirrors the sky in a pane by 0.5 + 6 x the painted pane's luminance, held between 0.6 and 1.4 (0.017 and 0.15). As delivered the
silver wall's panes all lie over that, so they mirror alike; the other glass walls' panes lie inside it but were painted alike (5 to 6 %
between panes, 10 to 17 % here).

  python tools/uptown_kit_tune.py -art <art folder> -atlas <Core_cityatlas.png> [-kit <kit>] [-preview <folder>] [-only slice,..] [-write]

Needs numpy and Pillow. Without -write it only draws the previews. The arrays are BC7 (GraphicsFormat 108), a slice after the other, each
with its mips, the bottom row first; the slices are written as BC7 mode 6 and read back with Pillow's decoder as a check."""
import argparse, io, os, struct, sys
import numpy as np
from PIL import Image

# every slice's picture, under Environment_HD\\Candidates of the art folder (UptownFacades' order: the nine towers, the silver wall, columns 3-6 and 8-15)
SLICES = (
    "Uptown_1224/Default/HD_4x/city_facade_c05_overhaul1_hd.png",
    "Uptown_1224/Default/HD_4x/city_facade_c01_overhaul1_hd.png",
    "Uptown_1224/Variants/Truist_Piers/HD_4x/city_facade_c05_overhaul1_hd.png",
    "Uptown_1224/Variants/Legacy_Corners/HD_4x/city_facade_c01_overhaul1_hd.png",
    "Uptown_1224/Default/HD_4x/city_facade_c02_overhaul1_hd.png",
    "Uptown_1224/Variants/College_Rose/HD_4x/city_facade_c05_overhaul1_hd.png",
    "Uptown_1224/Variants/Vue_Balconies/HD_4x/city_facade_c02_overhaul1_hd.png",
    "Uptown_1224/Default/HD_4x/city_facade_c15_overhaul1_hd.png",
    "Uptown_1224/Default/HD_4x/city_facade_c06_overhaul1_hd.png",
    "Uptown_1224/Default/HD_4x/city_facade_c00_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c03_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c04_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c05_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c06_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c08_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c09_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c10_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c11_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c12_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c13_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c14_overhaul1_hd.png",
    "Buildings_1221/Charlotte/city_facade_c15_overhaul1_hd.png",
)
BRICK = {11: 17}          # the atlas column -> its slice: the walls whose brick is recolored (the red and tan ones keep Codex's hue)
DOOR = (4, 11)            # the column and slice whose one texel paints the dock doors
PALE = {15: 21}   # the pale block whose windows had lost their depth (column 3 keeps the city's own wall: UptownDistrict.cginc CLT_COL)
SRC = r"Environment_HD\Candidates\Buildings_1221\Charlotte\city_facade_c%02d_overhaul1_hd.png"
lin = lambda a: np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4)
srgb = lambda a: np.where(a <= .0031308, a * 12.92, 1.055 * np.clip(a, 0, None) ** (1 / 2.4) - .055)
LUM = np.array([.2126, .7152, .0722])

def box(a, r):            # a wrapping box blur: the tile stays a tile on both axes
    for ax in (0, 1):
        n = a.shape[ax]; c = np.concatenate([np.take(a, range(n - r, n), ax), a, np.take(a, range(r), ax)], ax).cumsum(ax)
        z = np.zeros_like(np.take(c, [0], ax)); c = np.concatenate([z, c], ax)
        a = (np.take(c, range(2 * r + 1, 2 * r + 1 + n), ax) - np.take(c, range(0, n), ax)) / (2 * r + 1)
    return a

def half(a):
    h, w = max(1, a.shape[0] // 2), max(1, a.shape[1] // 2)
    if a.shape[0] == 1: return a.reshape(1, w, 2, 3).mean(2)
    if a.shape[1] == 1: return a.reshape(h, 2, 1, 3).mean(1)
    return a.reshape(h, 2, w, 2, 3).mean((1, 3))

def wall(s, r):           # brick and its mortar: red over blue on the whole neighborhood, no glass, no pale frame, no curtain
    red = ((s[..., 0] - s[..., 2] > .13) & (s[..., 0] - s[..., 1] > .055)).astype(float)
    near = box(red[..., None], r)[..., 0]
    m = near > .62
    m = box(m[..., None].astype(float), r)[..., 0] > .98      # back from the frames' edge...
    m = box(m[..., None].astype(float), r)[..., 0] > .02      # ...and out to it again
    return m & ~((s.min(-1) > .55) & (s.max(-1) - s.min(-1) < .20))

GREY = {11}               # the charcoal brick: no red to find it by
def greywall(new, old, glass):   # the new wall: all that is no opening and no pale frame; the old one: the rows of brick between its windows
    g = box((glass > 100).astype(float)[..., None], 9)[..., 0] > .001; l = lin(new); y = l @ LUM; m = ~g & (y < np.quantile(y[~g], .5) * 2.6)
    m = box(m[..., None].astype(float), 5)[..., 0] > .98; m = box(m[..., None].astype(float), 5)[..., 0] > .02
    o = lin(old) @ LUM; rows = (np.convolve((o > .45).mean(1), np.ones(7) / 7, "same") < .002); mo = np.repeat(rows[:, None], old.shape[1], 1)
    return m & ~((new.min(-1) > .55) & (new.max(-1) - new.min(-1) < .20)), mo

def stats(l, m): q = l[m]; return q.mean(0), (q @ LUM).std()

def tune(col, art, atlas):
    new = np.asarray(Image.open(os.path.join(art, SRC % col)).convert("RGB")).astype(float) / 255
    A = Image.open(atlas).convert("RGB"); w = A.width // 16
    old = np.asarray(A.crop((col * w, 0, col * w + w, A.height))).astype(float) / 255
    ln, lo = lin(new), lin(old)
    if col in GREY: m, mo = greywall(new, old, np.asarray(Image.open(os.path.join(art, SRC % col).replace("_hd.png", "_hd_glass.png")).convert("L")))
    else: m, mo = wall(new, 5), wall(old, 1)
    q = half(half(ln)); mq = half(half(np.repeat(m[..., None], 3, -1).astype(float)))[..., 0] > .99
    mn, sn = stats(q, mq); mold, so = stats(lo, mo)
    if col in GREY: mold = np.median(lo[mo], 0)                            # (stains and window edges are in its rows)
    # each pixel's distance from the wall's mean, grown until bricks and mortar stand apart as far as the old wall's at the old wall's size
    k = float(np.clip(so / max(sn, 1e-5) * (mn @ LUM) / (mold @ LUM), 1.0, 1.7 if col in GREY else 3.2))
    mean = ln[m].mean(0); d = ln / mean; g = (ln @ LUM) / (mean @ LUM)
    hue = d / np.maximum(g[..., None], 1e-4)                              # a brick's own hue against the wall's
    out = mold * np.clip(hue, .5, 2) ** (.45 if col in GREY else 1.25) * np.clip(1 + k * (g[..., None] - 1), .16, 2.6)
    r = ln.copy(); r[m] = np.clip(out, .004, .9)[m]
    for _ in range(6):                                                     # (the clip's own shift taken out; mortar a warm grey, never green or blue)
        x = r[m] * (mold / r[m].mean(0))
        if col in GREY: r[m] = x; continue
        x[:, 1] = np.minimum(x[:, 1], .93 * x[:, 0]); x[:, 2] = np.minimum(x[:, 2], .84 * x[:, 0]); r[m] = x
    print(f"column {col}: wall {m.mean():.0%} of the tile (old {mo.mean():.0%}); mean sRGB new {np.round(srgb(mn)*255)} -> {np.round(srgb(r[m].mean(0))*255)} (old {np.round(srgb(mold)*255)}); "
          f"contrast at the old size: new {sn/(mn@LUM):.3f}, old {so/(mold@LUM):.3f}, tuned {stats(half(half(r)), mq)[1]/(mold@LUM):.3f} (gain {k:.2f})")
    return new, old, m, np.clip(r, 0, 1)

def deepen(col, art, atlas):   # dark frames, darker glass, the opening's own shadow at its head and its left side; the wall in the old wall's color
    p = os.path.join(art, SRC % col); new = np.asarray(Image.open(p).convert("RGB")).astype(float) / 255
    A = Image.open(atlas).convert("RGB"); w = A.width // 16; old = np.asarray(A.crop((col * w, 0, col * w + w, A.height))).astype(float) / 255
    g = np.asarray(Image.open(p.replace("_hd.png", "_hd_glass.png")).convert("L")) > 100; l = lin(new); lo = lin(old)
    f = lambda m, r, t: box(m[..., None].astype(float), r)[..., 0] > t
    win = f(f(g, 11, .001), 11, .999) | g; bars = win & ~g; ring = f(win, 4, .001) & ~win                  # the opening: glass, its bars, its frame
    wallm = ~f(win, 9, .001); y = lo @ LUM; ow = (y > np.quantile(y, .55)) if col == 15 else ((old[..., 0] - old[..., 2] > .14) & (y > .15))
    k = np.clip(lo[ow].mean(0) / l[wallm].mean(0), .5, 1.9); r = l * 1.0; r[~win] = np.clip(l[~win] * k, .004, .86)
    r[g] *= .42; r[bars] *= .20; r[ring] = l[ring] * .30
    sh = np.ones(win.shape)
    for i, (n, a) in enumerate(((16, .72), (9, .5))):                     # head, then the left side
        m = win.astype(float); run = np.zeros_like(m)
        for _ in range(n): run += m; m = m * np.roll(win, _ + 1, axis=i)
        sh *= np.where(win, 1 - a * (1 - run / n), 1)
    r *= sh[..., None]
    print(f"column {col}: openings {win.mean():.0%} of the tile; wall mean sRGB {np.round(srgb(l[wallm].mean(0))*255)} -> {np.round(srgb(r[wallm].mean(0))*255)} (old {np.round(srgb(lo[ow].mean(0))*255)}); "
          f"openings against the wall {(l[win] @ LUM).mean() / (l[wallm] @ LUM).mean():.2f} -> {(r[win] @ LUM).mean() / (r[wallm] @ LUM).mean():.2f}")
    return new, old, win, np.clip(r, 0, 1)

W4 = np.array([0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64])
def bc7(img8):            # HxWx3 uint8, multiples of 4 (small mips padded) -> BC7 mode 6
    H, W = img8.shape[:2]; ph, pw = max(4, H), max(4, W); img8 = np.pad(img8, ((0, ph - H), (0, pw - W), (0, 0)), "edge")
    b = img8.reshape(ph // 4, 4, pw // 4, 4, 3).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 3).astype(float); n = len(b)
    mu = b.mean(1, keepdims=True); c = b - mu; cov = np.einsum("nij,nik->njk", c, c); v = np.ones((n, 3)) / 3 ** .5
    for _ in range(12):
        v = np.einsum("njk,nk->nj", cov, v); v /= np.maximum(np.linalg.norm(v, axis=1, keepdims=True), 1e-9)
    t = np.einsum("nij,nj->ni", c, v); e0 = mu[:, 0] + v * t.min(1)[:, None]; e1 = mu[:, 0] + v * t.max(1)[:, None]
    def fit(e0, e1):
        q0, q1 = [np.clip(np.round((e - 1) / 2), 0, 127).astype(int) for e in (e0, e1)]; a, z = q0 * 2 + 1, q1 * 2 + 1
        pal = ((64 - W4)[None, :, None] * a[:, None] + W4[None, :, None] * z[:, None] + 32) >> 6
        er = ((b[:, :, None] - pal[:, None]) ** 2).sum(-1); ix = er.argmin(2); return q0, q1, ix, er.min(2).sum(1)
    q0, q1, ix, er = fit(e0, e1)
    for _ in range(2):                                                    # least squares on the indices found
        w = W4[ix] / 64.; a, bb, d = ((1 - w) ** 2).sum(1), (w * (1 - w)).sum(1), (w ** 2).sum(1); x, y = np.einsum("ni,nij->nj", 1 - w, b), np.einsum("ni,nij->nj", w, b); det = a * d - bb * bb
        ok = det > 1e-3; dd = np.where(ok, det, 1)[:, None]; f0 = np.where(ok[:, None], (d[:, None] * x - bb[:, None] * y) / dd, q0 * 2 + 1.); f1 = np.where(ok[:, None], (a[:, None] * y - bb[:, None] * x) / dd, q1 * 2 + 1.)
        r0, r1, ri, re = fit(np.clip(f0, 0, 255), np.clip(f1, 0, 255)); k = re < er; q0[k], q1[k], ix[k], er[k] = r0[k], r1[k], ri[k], re[k]
    sw = ix[:, 0] > 7; q0[sw], q1[sw] = q1[sw].copy(), q0[sw].copy(); ix[sw] = 15 - ix[sw]
    lo = np.full(n, 1 << 6, np.uint64); hi = np.zeros(n, np.uint64); p = 7
    def put(val, bits):
        nonlocal p, lo, hi; val = val.astype(np.uint64)
        if p < 64:
            lo |= val << np.uint64(p)
            if p + bits > 64: hi |= val >> np.uint64(64 - p)
        else: hi |= val << np.uint64(p - 64)
        p += bits
    for ch in range(3): put(q0[:, ch], 7); put(q1[:, ch], 7)
    one = np.full(n, 127); put(one, 7); put(one, 7); put(np.ones(n), 1); put(np.ones(n), 1); put(ix[:, 0], 3)
    for i in range(1, 16): put(ix[:, i], 4)
    assert p == 128; return np.stack([lo, hi], 1).astype("<u8").tobytes(), float(np.sqrt(er.sum() / (n * 48)))

def panes(g, q=4):        # every window of its own: connected glass, over the tile's edges too, found at a quarter of the size
    m = g[::q, ::q]; H, W = m.shape; lab = np.zeros((H, W), int); n = 0
    for y, x in zip(*np.nonzero(m)):
        if lab[y, x]: continue
        n += 1; lab[y, x] = n; st = [(y, x)]
        while st:
            a, b = st.pop()
            for c, d in ((a - 1, b), ((a + 1) % H, b), (a, b - 1), (a, (b + 1) % W)):
                if m[c, d] and not lab[c, d]: lab[c, d] = n; st.append((c, d))
    big = np.repeat(np.repeat(lab, q, 0), q, 1)
    for _ in range(q):    # (the rim a quarter-size picture misses)
        for ax, by in ((0, 1), (0, -1), (1, 1), (1, -1)):
            e = np.roll(big, by, ax); big = np.where((big == 0) & g, e, big)
    return np.where(g, big, 0), n

CURTAIN = (1, 3, 4, 6, 9)   # the slices that are all glass
BASE = {1: .68, 3: .66, 4: .74, 6: .66, 9: .70}   # (halfway back to the art as delivered: a third was too dark for a wall of glass)
def depth(k, l, g, curtain, base=.36):   # day depth: glass at about a third of its light, every pane its own value, blinds and curtains dimmer than the frames, a thin shade under the head
    lab, n = panes(g); y = l @ LUM; rnd = np.random.RandomState(1000 + k); r = l.copy()
    kind, val = rnd.rand(n + 1), rnd.rand(n + 1)
    f = np.where(kind < .62, .70 + .45 * val, np.where(kind < .84, 1.20 + .50 * val, np.where(kind < .92, 1.9 + .7 * val, .45 + .15 * val)))   # dark | half | the sky in it | nearly black
    if curtain:           # floor to floor: the rows of panes, found by each pane's middle; small steps and no loud pane, or eight floors on they come back as bands and dots
        f = np.where(kind < .62, .74 + .36 * val, np.where(kind < .92, 1.12 + .34 * val, .58 + .12 * val))
        yy = np.repeat(np.arange(g.shape[0])[:, None], g.shape[1], 1); top = np.array([np.median(yy[lab == i]) if i else 0 for i in range(n + 1)])
        f *= (.91 + .18 * np.random.RandomState(2000 + k).rand(64))[(top / g.shape[0] * 32).astype(int) % 64]
    f *= base / max((f[1:]).mean(), 1e-3)
    # blinds, curtains and bars are warm or neutral, Codex's glass is blue: told apart by color, never by brightness (his panes have a bright sky painted in them)
    warm = np.zeros(g.shape) if curtain else box((g & (l[..., 0] > .93 * l[..., 2]) & (y > .035)).astype(float)[..., None], 1)[..., 0] * g
    f1 = lambda m, r, t: box(m.astype(float)[..., None], r)[..., 0] > t
    wide = f1(f1(warm > .5, 6, .985), 7, .01); blind = np.where(wide, warm, 0); bar = np.where(wide, 0, warm)
    grey = y[..., None] * np.array([.93, 1.0, 1.10]); own = .92 if curtain and k != 9 else .75 if curtain else .60; glass = l * own + grey * (1 - own)       # (less of the poster blue; a curtain wall keeps its tint)
    gain = f[lab] * (1 - blind - bar); r[g] = (glass * gain[..., None] + l * (blind * (.50 + .28 * val)[lab] + bar * .85)[..., None])[g]
    sh = np.ones(g.shape)
    for ax, wide, a in (((0, 5, .35),) if curtain else ((0, 15, .55), (1, 6, .30))):
        m = g.astype(float); run = np.zeros_like(m)
        for i in range(wide): run += m; m = m * np.roll(g, i + 1, axis=ax)
        sh *= np.where(g, 1 - a * (1 - run / wide), 1)
    r *= sh[..., None]
    if k == 9:            # the silver wall: neutral frames, and the white floor slabs the building always had
        fr = ~g; r[fr] = (y[fr] * 1.0)[:, None] * np.array([1.0, 1.0, .985]); rows = g.mean(1) < .04
        rows = np.repeat(rows[:, None], g.shape[1], 1); mid = y[rows].mean(); r[rows] = (.52 * np.clip(1 + .5 * (y[rows] / mid - 1), .35, 1.25))[:, None] * np.array([1.0, 1.0, .97])
    print(f"  slice {k}: {n} panes, glass {g.mean():.0%}, its light {y[g].mean():.3f} -> {(r @ LUM)[g].mean():.3f}, blinds {blind.sum() / max(g.sum(), 1):.0%} and bars {bar.sum() / max(g.sum(), 1):.0%} of the glass, wall {y[~g].mean():.3f} -> {(r @ LUM)[~g].mean():.3f}")
    return np.clip(r, 0, 1)

def undo(data, w, h):     # BC7 -> RGB through Pillow's DDS reader
    hd = struct.pack("<4s7I44x", b"DDS ", 124, 0x81007, h, w, len(data), 0, 1) + struct.pack("<2I4s5I", 32, 4, b"DX10", 0, 0, 0, 0, 0) + struct.pack("<5I", 0x1000, 0, 0, 0, 0) + struct.pack("<5I", 98, 3, 0, 1, 0)
    return np.asarray(Image.open(io.BytesIO(hd + data)).convert("RGB"))

def door(r, old):         # the one texel a dock door and a bollard are painted with (CityMeshes.GroundFloors GfUv): the old wall's own, so the dark tints turn it grey
    H, W = r.shape[:2]; h, w = old.shape[:2]; u, v = .4824, .77245; x, y = int(u * W) // 4 * 4, int(v * H) // 4 * 4   # (y from the bottom, whole BC7 blocks)
    c = lin(old[h - 1 - int(v * h), int(u * w)]); r[H - y - 4:H - y, x:x + 4] = c; print(f"  the door's texel: block {x},{y} from the bottom = sRGB {np.round(srgb(c) * 255)}")

def slice_bytes(l, mips):
    out, worst = b"", 0; a = l
    for i in range(mips):
        d, e = bc7(np.round(srgb(a[::-1]) * 255).clip(0, 255).astype(np.uint8)); out += d; worst = max(worst, e) if i < 4 else worst
        if i < mips - 1: a = half(a)
    return out, worst

def head(path):
    with open(path, "rb") as f: b = f.read(6000)
    g = lambda k: int(b.split(k + b": ")[1].split(b"\n")[0]); i = b.index(b"_typelessdata: ") + 15
    assert g(b"m_Format") == 108; return g(b"m_Width"), g(b"m_Height"), g(b"m_Depth"), g(b"m_MipCount"), g(b"m_DataSize"), i

if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("-art", required=True); ap.add_argument("-atlas", required=True); ap.add_argument("-kit", default=r"D:\Claude Code\uptownkit"); ap.add_argument("-preview", default=""); ap.add_argument("-only", default=""); ap.add_argument("-write", action="store_true"); a = ap.parse_args()
    inv = {k: c for c, k in {**BRICK, **PALE}.items()}; only = [int(x) for x in a.only.split(",") if x]
    for k, f in enumerate(SLICES):
        if only and k not in only: continue
        p = os.path.join(a.art, "Environment_HD", "Candidates", f); new = np.asarray(Image.open(p).convert("RGB")).astype(float) / 255; g = np.asarray(Image.open(p.replace("_hd.png", "_hd_glass.png")).convert("L")) > 100
        base = lin(new) if k not in inv else (tune if inv[k] in BRICK else deepen)(inv[k], a.art, a.atlas)[3]
        r = depth(k, base, g, k in CURTAIN, .95 if inv.get(k) in PALE else BASE.get(k, .36))
        if k == DOOR[1]:
            A = Image.open(a.atlas).convert("RGB"); w = A.width // 16; door(r, np.asarray(A.crop((DOOR[0] * w, 0, DOOR[0] * w + w, A.height))).astype(float) / 255)
        if a.preview:
            os.makedirs(a.preview, exist_ok=True); Image.fromarray(np.uint8(srgb(r) * 255 + .5)).save(os.path.join(a.preview, f"s{k:02d}.png")); Image.fromarray(np.uint8(new * 255 + .5)).save(os.path.join(a.preview, f"s{k:02d}_codex.png"))
        if a.write:
            for name, src in (("Colour", r),):                             # (the Enhanced tier has artwork of its own, left alone)
                p = os.path.join(a.kit, name + ".asset"); W, H, D, M, size, at = head(p); assert src.shape[:2] == (H, W) and size % D == 0
                data, e = slice_bytes(src, M); assert len(data) == size // D, (len(data), size // D)
                with open(p, "r+b") as f:
                    f.seek(at + 2 * k * (size // D)); was = bytes.fromhex(f.read(2 * len(data)).decode()); f.seek(at + 2 * k * (size // D)); f.write(data.hex().encode())
                    f.seek(at + 2 * k * (size // D)); now = bytes.fromhex(f.read(2 * len(data)).decode())
                top = W * H; back = undo(now[:top], W, H)[::-1].astype(float); want = srgb(src) * 255
                print(f"  {name} slice {k}: written, {len(data)} bytes; read back {np.sqrt(((back - want) ** 2).mean()):.2f} of 255 off the picture; the slice that was there: {np.sqrt(((undo(was[:top], W, H)[::-1].astype(float) - new * 255) ** 2).mean()):.2f} off Codex's own")

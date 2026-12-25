"""STREET5 KIT (street5-1225): Codex's Charlotte_Street_R5 (Default set) made fit for the game's own color rules, into the kit folder.
The art package is only read; the kit is never committed (tools/street5-kit.ps1 stages it into a project).

  python tools/city/street5_kit.py -art <Charlotte_Street_R5 folder> [-kit "D:\\Claude Code\\street5kit"] [-look <folder for check sheets>]

WHY A GRADE. The city tints every wall and roof by its vertex color OVER the mean color of today's texture (CityMeshes.FacadeLooks,
facade_atlas.py: column 7 is a neutral grey of 0.5 linear, so a building's ground floor takes the building's own stone). R5's stone is
beige at 0.38, its metal 0.37, its brick redder and flatter than the brick the city was tuned on. So:
  c04, c08   the brick in today's hue, brightness and course contrast (the cure of tools/uptown_kit_tune.py), windows as Codex drew them
  c04 also   its window frames dark gray as today, and the one texel the city's dark metal is made of as dark as today
  c15        the render's wall graded until the whole tile has the mean the tints are made for
  c03        NOT in the kit: today's is tan brick with air conditioners and lamps, R5's grey concrete - another building. It is only
             read here, for the clean piece of plaster that c15 is drawn on
  parts      stone, metal and louvers each a neutral grey, linear mean 0.5, the stains out that repeated every 2 m; every second stone joint closed (0.5 m tiles -> 1 m panels,
             as on the stone bases of Sixth Street)
  houses     siding, trim and shingles at today's mean color; the shingles with slots you can see and a shade of its own for
             every tab, so that the roof is not flat stripes from the road; the sash bars as wide as today and the panes as light
Normal, roughness, AO and glass maps are Codex's own (the closed joints and the rims of the panes aside). The Enhanced files are the graded HD ones averaged down
(columns 1024 x 2048 -> 256 x 512 into a copy of Core_cityatlas, houses 4096 -> 2048), so both tiers have one color.
Needs numpy and Pillow."""
import argparse, os, shutil, warnings
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__)); GAME = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing"))
ATLAS = os.path.join(GAME, "EnhancedSrc", "TexEnhanced", "City", "Facade", "Core_cityatlas.png")
NIGHT = os.path.join(GAME, "Art", "City", "Night", "city_house_detail_night.png")      # its red = glass
S = "_overhaul1_hd"; LUM = np.array([.2126, .7152, .0722], np.float32)
lin = lambda a: np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4).astype(np.float32)
srgb = lambda a: np.where(a <= .0031308, a * 12.92, 1.055 * np.clip(a, 0, None) ** (1 / 2.4) - .055)
rd = lambda p: np.asarray(Image.open(p).convert("RGB")).astype(np.float32) / 255
grey = lambda p: np.asarray(Image.open(p).convert("L"))
def wr(p, l): Image.fromarray(np.uint8(np.clip(srgb(l), 0, 1) * 255 + .5)).save(p, optimize=False, compress_level=3)

def box(a, r):            # a wrapping box blur: the tile stays a tile on both axes
    a = a.astype(np.float64)
    for ax in (0, 1):
        n = a.shape[ax]; c = np.concatenate([np.take(a, range(n - r, n), ax), a, np.take(a, range(r), ax)], ax).cumsum(ax)
        c = np.concatenate([np.zeros_like(np.take(c, [0], ax)), c], ax)
        a = (np.take(c, range(2 * r + 1, 2 * r + 1 + n), ax) - np.take(c, range(0, n), ax)) / (2 * r + 1)
    return a
def down(a, fy, fx):
    h, w = a.shape[:2]; return a.reshape(h // fy, fy, w // fx, fx, -1).mean((1, 3))
def brickmask(s, r):      # brick and its mortar, no glass, no pale frame, no curtain (uptown_kit_tune.wall)
    red = ((s[..., 0] - s[..., 2] > .13) & (s[..., 0] - s[..., 1] > .055)).astype(float)
    m = box(red[..., None], r)[..., 0] > .62
    m = box(m[..., None].astype(float), r)[..., 0] > .98; m = box(m[..., None].astype(float), r)[..., 0] > .02
    return m & ~((s.min(-1) > .55) & (s.max(-1) - s.min(-1) < .20))
def old(c): a = rd(ATLAS); w = a.shape[1] // 16; return a[:, c * w:c * w + w]
say8 = lambda m: tuple(int(x) for x in np.round(srgb(m) * 255))

def brick(c, l, n):
    o = old(c); lo = lin(o); m = brickmask(n, 5); mo = brickmask(o, 1)
    q = down(l, 4, 4); mq = down(m[..., None].astype(np.float32), 4, 4)[..., 0] > .99
    con = lambda a, k: (a[k] @ LUM).std() / (a[k] @ LUM).mean()
    # (the old column is 256 px over the same metres: both contrasts at that size; never more than 1.3 times Codex's own: at the full
    # size a stronger one turned c04's dark bricks into black holes from 10 to 20 ft)
    k = float(np.clip(con(lo, mo) / max(con(q, mq), 1e-5), 1.0, 1.3)); want = lo[mo].mean(0); mean = l[m].mean(0)
    d = l[m] / mean; g = (l[m] @ LUM) / (mean @ LUM); hue = d / np.maximum(g[:, None], 1e-4)
    x = np.clip(want * np.clip(hue, .5, 2) ** 1.25 * np.clip(1 + k * (g[:, None] - 1), .30, 2.2), .004, .9)
    for _ in range(6):    # (mortar a warm grey, never green or blue)
        x = x * (want / x.mean(0)); x[:, 1] = np.minimum(x[:, 1], .93 * x[:, 0]); x[:, 2] = np.minimum(x[:, 2], .84 * x[:, 0])
    r = l.copy(); r[m] = x
    print(f"  c{c:02d}: brick {m.mean():.0%} of the tile; mean sRGB {say8(mean)} -> {say8(r[m].mean(0))} (today {say8(want)}); contrast at 256 px {con(q, mq):.2f} -> {con(down(r, 4, 4), mq):.2f} (today {con(lo, mo):.2f})")
    return r
def wall(c, l, glass):    # the wall graded until the whole tile has the mean the city's tints are made for (CityMeshes.FacadeLooks)
    want = lin(old(c)).reshape(-1, 3).mean(0)
    w = box((box((glass > 100)[..., None].astype(float), 9)[..., 0] < .002)[..., None].astype(float), 4).astype(np.float32); far = w[..., 0] > .99
    a0, a1 = (l * (1 - w)).reshape(-1, 3).mean(0), (l * w).reshape(-1, 3).mean(0); k = np.clip((want - a0) / a1, .6, 1.6)
    r = np.clip(l * (1 + (k - 1) * w), 0, .92)
    print(f"  c{c:02d}: wall mean sRGB {say8(l[far].mean(0))} -> {say8(r[far].mean(0))}; whole tile linear {np.round(l.reshape(-1, 3).mean(0), 3)} -> {np.round(r.reshape(-1, 3).mean(0), 3)} (the city's table {np.round(want, 3)})"); return r
PANELS = {3: ((337, 678, 1020), (505, 1017, 1529, 2041)), 15: ((253, 509, 765, 1021), tuple(range(253, 2048, 256)))}     # where the joints are, x and y
def flat_rims(n, glass):
    """The outermost pixel of every pane leaned 60 degrees with the edge of its frame (a normal map is made by differences between neighbors):
    in the game that one pixel mirrored another piece of the sky, a white line round the glass. A pane is flat to its edge."""
    g = glass > 127; inner = g.copy()
    for d in (1, 2):
        for ax in (0, 1): inner &= np.roll(g, d, ax) & np.roll(g, -d, ax)
    rim = g & ~inner; r = n.copy(); r[rim] = (127.5, 127.5, 255); return r
def panels(maps, glass, xs, ys, seed, scar, P=None):
    """R5 drew columns 3 and 15 over ONE 512 px piece of plaster: the same stains and the same half-moon scar on every floor. A precast panel ends at
    its joints, so each gets its own cut of that plaster and no seam can show. The plaster = the middle value of its eight copies."""
    l = maps[""]; H, W = l.shape[:2]; T = 512; y = l @ LUM; rng = np.random.default_rng(seed)
    ro = maps["_rough"][..., 0]; m1 = box(ro[..., None], 2)[..., 0]; sd = np.sqrt(np.maximum(box((ro * ro)[..., None], 2)[..., 0] - m1 ** 2, 0))
    plain = (glass < 5) & (sd > 1.5); med = np.median(y[plain]); joint = np.zeros((H, W), bool)
    for x in xs: joint[:, (np.arange(x - 4, x + 5)) % W] = True
    for v in ys: joint[(np.arange(v - 4, v + 5)) % H] = True
    wall = box((plain & ~joint & (y > .55 * med))[..., None].astype(float), 3)[..., 0] > .80; wall &= (glass < 5) & ~joint & (sd > 1.0)
    nan = np.where(wall, 1., np.nan)
    clear = np.where(box(wall[..., None].astype(float), 9)[..., 0] > .995, 1., np.nan)       # well away from sills, frames and joints: these count first
    def tile(a, div):                                                                     # one channel: the building's own shading off, then the copies' middle value
        a = a * nan
        if len(xs) == 4 and T % 256 == 0 and W // len(xs) == 256:                         # (panels of one size: their middle value, no step beside a window)
            s = np.nanmedian(a.reshape(H // 256, 256, W // 256, 256).transpose(0, 2, 1, 3).reshape(-1, 256, 256), 0); u = np.isfinite(s)[..., None].astype(float)
            v = box(np.nan_to_num(s)[..., None], 2) / np.maximum(box(u, 2), 1e-3); s = np.tile(np.where(np.isfinite(s), v[..., 0], np.nan), (H // 256, W // 256)); a = a / s if div else a - s
        else:
         for ax in (0, 1): s = np.nanmedian(a, ax, keepdims=True); s = np.where(np.isfinite(s), s, np.nanmedian(a)); a = a / s if div else a - s
        c = a.reshape(H // T, T, W // T, T).transpose(0, 2, 1, 3).reshape(-1, T, T); n = np.isfinite(c).sum(0); t = np.nanmedian(np.where(np.isfinite(c), c, np.nan), 0); t[n < 2] = np.nan
        e = np.nanmedian((a * clear).reshape(H // T, T, W // T, T).transpose(0, 2, 1, 3).reshape(-1, T, T), 0); t = np.where(np.isfinite(e), e, t)
        return t
    warnings.simplefilter("ignore")                                                       # (places no copy shows: NaN on purpose)
    t = {("", k): tile(l[..., k], True) for k in range(3)}; t.update({("_normal", k): tile(maps["_normal"][..., k], False) for k in (0, 1)}); t[("_rough", 0)] = tile(ro, False)
    G = {}; made = P is None
    for q, v in t.items():                                                                # single wild pixels go, single unknown ones take their neighbors
        mean = 1. if q[0] == "" else 0.; e = 5 * np.nanstd(v); v = mean + np.clip(v - mean, -e, e); u = np.isfinite(v)[..., None].astype(float)
        near = box(np.nan_to_num(v)[..., None], 2)[..., 0] / np.maximum(box(u, 2)[..., 0], 1e-3); t[q] = np.where(np.isfinite(v), v, np.where(box(u, 2)[..., 0] > .15, near, np.nan))
    known = np.all([np.isfinite(v) for v in t.values()], 0); y0, y1, x0, x1 = scar; hole = np.zeros((T, T), bool); hole[y0:y1, x0:x1] = True; good = known & ~hole
    print(f"  plaster known {known.mean():.0%} of its 512 px")
    if made:
        # the holes (under a window in every copy) and the scar: filled from the same plaster further on, soft edges
        dist = np.zeros((T, T)); w = good.astype(float); f = {k: np.where(good, v, 0) for k, v in t.items()}
        soft = np.clip((box(w[..., None], 6)[..., 0] - .5) * 2, 0, 1) * w; num = {k: v * soft for k, v in f.items()}; den = soft.copy(); sq = soft ** 2
        for dy, dx in [(int(a), int(b)) for a, b in rng.integers(40, T - 40, (60, 2))]:
            need = np.clip(1 - den, 0, 1); 
            if need.max() < .02: break
            s2 = np.roll(soft, (dy, dx), (0, 1)); u = need * s2 * (need > .0); 
            for k in f: num[k] += np.roll(f[k], (dy, dx), (0, 1)) * u
            den += u; sq += u * u
        print(f"  filled: least cover {den.min():.2f}")
        P = {}
        for k in f:
            mean = 1. if k[0] == "" else 0.; q = num[k] / np.maximum(den, 1e-3); P[k] = mean + (q - mean) * (np.maximum(den, 1e-3) / np.sqrt(np.maximum(sq, 1e-6)))     # (blends keep their contrast)
    for q, v in P.items():                                                                # as strong as this wall's own plaster is
        a, b, mean = t[q][good], v[good], 1. if q[0] == "" else 0.; G[q] = float(np.clip(a.std() / b.std(), .5, 1.5)); assert mean in (0., 1.)
    out = {k: v.copy() for k, v in maps.items()}; X, Y = np.meshgrid(np.arange(W), np.arange(H)); used = []
    ex = sorted(x % W for x in xs); ey = sorted(v % H for v in ys)
    for i, xa in enumerate(ex):
        for j, ya in enumerate(ey):
            pw = (ex[(i + 1) % len(ex)] - xa) % W or W; ph = (ey[(j + 1) % len(ey)] - ya) % H or H
            here = ((X - xa) % W < pw) & ((Y - ya) % H < ph) & wall
            for _ in range(200):                                                          # no two panels with nearly the same cut
                o = rng.integers(0, T, 2); far = lambda a: min((min(abs(a[0] - (b[0])) % T, T - abs(a[0] - b[0]) % T) ** 2 + min(abs(a[1] - b[1]) % T, T - abs(a[1] - b[1]) % T) ** 2) ** .5 for b in used) if used else 999
                c = ((ya + o[0]) % T, (xa + o[1]) % T)
                if far(c) > 420 / len(ex) ** .5 / len(ey) ** .5: break
            used.append(c); a, b = Y[here], X[here]; s = ((a + o[0]) % T, (b + o[1]) % T); d = (a % T, b % T)
            for (m, k), v in P.items():
                mean = 1. if m == "" else 0.; new = mean + (v[s] - mean) * G[(m, k)]; was = np.where(np.isfinite(t[(m, k)][d]), t[(m, k)][d], mean + (v[d] - mean) * G[(m, k)])
                if m == "": out[m][a, b, k] = l[a, b, k] * np.clip(new / was, .5, 1.8)
                else:
                    r = maps[m][a, b, k] - was + new
                    if m == "_rough": out[m][a, b] = np.clip(r, 0, 255)[:, None]
                    else: out[m][a, b, k] = r
    on = np.zeros(W, bool)                                                                # what is left of the scar on a joint: the joint 72 px further up
    for x in xs: on[np.arange(x - 10, x + 11) % W] = True
    b = np.nonzero(on & np.tile((np.arange(T) >= x0) & (np.arange(T) < x1), W // T))[0]
    for y in [y for v in range(0, H, T) for y in range(v + y0 - 6, v + y1)] if len(b) else []:
        for m in out: out[m][y, b] = out[m][(y - 72) % H, b]
    n = out["_normal"] / 127.5 - 1; n[..., 2] = np.sqrt(np.maximum(1 - (n[..., :2] ** 2).sum(-1), .05)); out["_normal"] = np.where(wall[..., None], (n + 1) * 127.5, maps["_normal"])
    print(f"  every panel its own plaster: {len(xs) * len(ys)} panels, {wall.mean():.0%} of the tile"); return out, P
def close_joints(maps):
    """Every second joint of the stone half filled from the stone beside it: rows on a 128 px pitch, two columns 128 px apart."""
    y = maps[""][:, :256] @ LUM; row = y.mean(1); c = y.mean(0)
    p0 = int(np.argmin([row[i::128].mean() for i in range(128)])); hits = list(range(p0, len(y), 128)); u0 = int(np.argmin([c[i::128].mean() for i in range(128)])); cols = [u0, u0 + 128]
    assert len(hits) == 16 and row[hits].max() < .75 * row.mean() and c[cols].max() < .75 * c.mean(), (row[hits] / row.mean(), c[cols] / c.mean())
    i = np.arange(-20, 21); t = np.clip((20 - np.abs(i)) / 10., 0, 1); t = t * t * (3 - 2 * t)      # (a soft edge; the middle all new)
    for k, a in maps.items():
        s = a[:, :256]
        for ax, at in [(0, y0) for y0 in hits[1::2]] + [(1, cols[1])]:
            n = s.shape[ax]; put = (at + i) % n; mid = np.take(s, (at + 64 + i) % n, ax)              # the middle of the next stone, 25 cm on
            edge = np.take(s, np.concatenate([np.arange(at - 34, at - 20), np.arange(at + 21, at + 35)]) % n, ax)
            if k == "": mid = mid * (edge.reshape(-1, 3).mean(0) / mid.reshape(-1, 3).mean(0))
            w = t[:, None, None] if ax == 0 else t[None, :, None]; was = np.take(s, put, ax); v = was * (1 - w) + mid * w
            if ax == 0: s[put] = v
            else: s[:, put] = v
    return f"rows {hits[0]} + 128 n, columns {cols}: every second one closed"

def even(q, e=.85):
    """Stains out of a strip that repeats every 1 or 2 m: anything wider than about 20 cm (the strips are 128 px a meter across, 256 up). The
    joints do not count and stay as dark as they are. Purple and tan patches keep 40 % of their color, for the same reason."""
    y = (q @ LUM)[..., None]; j = (y < .62 * np.median(y)).astype(np.float64); j = (box(j, 2) < .02).astype(np.float64)
    def wide(a): # 12 px across and 26 up: twice, so that no edge of the window shows
        for _ in range(2):
            b = np.repeat(a, 2, 1); b = box(b, 24 // 2 + 13); a = b.reshape(a.shape[0], a.shape[1], 2, -1).mean(2)
        return a
    big = wide(y * j) / np.maximum(wide(j), 1e-3); big = big / np.median(big)
    m = q.reshape(-1, 3).mean(0); hue = q / np.maximum(y, 1e-4) / (m / (m @ LUM)); q = q * np.clip(hue, .5, 2) ** -.6; return (q / np.clip(big, .5, 1.8) ** e).astype(np.float32), float(big.std())
def tabs(maps):
    """The roof's three-tab shingles, tab by tab. R5's slots are 2 to 3 px (2.6 mm) wide and 40 % of a course high: from the road the tabs
    vanish and the roof reads as flat stripes. A three-tab slot is about a centimeter wide and as high as the course that shows. Drawn here
    where Codex has them (28 courses, 10 tabs of 409.6 px, every other course half a tab on), 12 mm wide, three quarters of the course high
    (the full height read as a brick wall), in shade,
    with the step in the normal map and the AO; and each tab gets its own shade: no two neighbours alike and no light or dark patch of
    several tabs, Codex's own patches taken out too, because every roof of a street starts with the same tile and shows it three times."""
    l = maps[""]; H, W = l.shape[:2]; y = l @ LUM; row = y.mean(1); P = H / 28; T = W / 10; rng = np.random.default_rng(1225)
    p0 = int(np.argmin([np.mean([row[int(p + k * P) % H] for k in range(28)]) for p in range(int(P))]))
    butt = [int(w[row[w].argmin()]) for w in (np.arange(int(p0 + k * P) - 10, int(p0 + k * P) + 11) % H for k in range(28))]
    prof = lambda k: y[np.arange(butt[k] - 52, butt[k] - 14) % H].mean(0)
    def phase(ks): q = sum(prof(k) for k in ks); return int(np.argmin([np.mean([q[int(f + i * T) % W] for i in range(10)]) for f in range(int(T))]))
    at = (phase(range(0, 28, 2)), phase(range(1, 28, 2))); assert abs(abs(at[0] - at[1]) - T / 2) < 6, at
    big = box((down(l, 16, 16) @ LUM)[..., None], 12); big = (big / big.mean())[..., 0]                    # (patches of about 35 cm and more)
    l = l / np.asarray(Image.fromarray(np.tile(big, (3, 3)).astype(np.float32)).resize((3 * W, 3 * H), Image.BICUBIC))[H:2 * H, W:2 * W, None]
    z = rng.normal(0, 1, (28, 10))
    for _ in range(3):
        j = 1 - 2 * (np.arange(28) % 2) * (1 if at[1] > at[0] else -1)      # (the half tab: which two of the next course a tab touches)
        near = lambda q: np.stack([np.roll(q[k], -o if j[k] < 0 else o) for k, o in ((k, 1) for k in range(28))])
        up, dn = np.roll(z, 1, 0), np.roll(z, -1, 0); z = z - .7 * (np.roll(z, 1, 1) + np.roll(z, -1, 1) + up + near(up) + dn + near(dn)) / 6; z = (z - z.mean()) / z.std()
    x = np.arange(W); shade = np.ones((H, W), np.float32); slot = np.zeros((H, W), np.float32); slope = np.zeros((H, W), np.float32)
    for k in range(28):
        top = butt[k - 1] - (H if k == 0 else 0); rows = np.arange(butt[k] - int(.74 * P), butt[k] - 5) % H; body = np.arange(top + 7, butt[k] + 7) % H
        line = np.zeros(W, np.float32); tilt = np.zeros(W, np.float32); tone = np.ones(W, np.float32)
        for i in range(10):
            c = at[k % 2] + i * T; w = 7 + rng.uniform(-1, 1); d = (x - c + W / 2) % W - W / 2
            line = np.maximum(line, np.clip(w + 1 - np.abs(d), 0, 2) / 2)
            tilt += np.where(np.abs(d + w) < 2.5, .55, 0) - np.where(np.abs(d - w) < 2.5, .55, 0)          # (down into it on the left, up on the right)
            tone[((x - c) % W) < T] = np.clip(np.exp(.12 * z[k, i]), .80, 1.25)
        slot[rows] = line; slope[rows] = tilt; shade[body] = tone
    m = l.reshape(-1, 3).mean(0); dark = l * .25 + .10 * m; l = l * shade[..., None]; maps[""] = l * (1 - slot[..., None]) + dark * slot[..., None]
    n = maps["_normal"] / 127.5 - 1; n[..., 0] += slope; n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4); maps["_normal"] = (n + 1) * 127.5
    maps["_ao"] = maps["_ao"] * (1 - .55 * slot[..., None])
    return f"slots at {at[0]} / {at[1]} + 409.6 n in {len(butt)} courses, {slot.mean():.1%} of the roof"

PIER = {4: (.290, .390), 8: (.268, .412), 15: (.220, .288)}      # CityMeshes.LookPier: the strip of each column the city draws its plain wall with
def piers(c, l, glass, files):
    """(12-25) R5's sills and frames reach 2 to 6 px further than today's, into the strip between two windows that the city uses as plain wall:
    every bay of a blank wall had a tan tick. Those columns, in the rows of the windows, are drawn again from the wall next to them."""
    W = l.shape[1]; a, z = int(np.floor(PIER[c][0] * W - .5)), int(np.ceil(PIER[c][1] * W - .5)); N = 6; rows = np.zeros(len(l), bool); y = np.nonzero((glass > 127).any(1))[0]
    for r in np.split(y, np.nonzero(np.diff(y) > 40)[0] + 1): rows[max(0, r[0] - 40):r[-1] + 40] = True
    if rows.mean() > .95: rows[:] = True      # (then over the sheet's edge as well: it stays a tile)
    T = 0      # brick: from one brick further on, so that the bond goes on; plaster: mirrored
    if c != 15:
        q = l[rows] @ LUM; e = [float(np.abs(q[:, a + N:z - N - 30] - q[:, a + N + t:z - N - 30 + t]).mean()) for t in range(15, 31)]; T = 15 + int(np.argmin(e))      # (not half a brick)
    def do(q, flip=False):
        for i in range(N):
            for x, s in (((a + i, a + 2 * N - 1 - i), (z - i, z - 2 * N + 1 + i)) if T == 0 else ((a + i, a + i + T), (z - i, z - i - T))):
                v = q[rows, s].copy()
                if flip: v[:, 0] = 255 - v[:, 0]
                q[rows, x] = v
    do(l)
    for m, f in files.items():
        q = np.asarray(Image.open(f)).copy(); do(q, m == "_normal" and T == 0); Image.fromarray(q).save(f, compress_level=3)
    print(f"  c{c:02d}: the plain wall's strip, columns {a} to {z}: {N} on each side drawn from the wall{f" {T} px on" if T else ""}, in {rows.mean():.0%} of the rows")
def dark_frames(l, glass):
    """(12-25) c04's window frames dark gray as today, not R5's tan: from a car at 40 mph the dark frames are what makes the wall a
    building. Twelve windows, 3 x 4: everything between 7 px left and right of the panes, 5 px over them and their lower edge (there the
    stone sill begins) that is not a pane. Light and dark within the frame stay, so its lip still catches the light."""
    g = glass > 127; m = np.zeros(g.shape, bool)
    for x0, x1 in ((0, 345), (345, 690), (690, 1024)):
        for y0, y1 in ((0, 500), (500, 1000), (1000, 1490), (1490, 2048)):
            ys, xs = np.nonzero(g[y0:y1, x0:x1]); a, b, c, d = y0 + ys.min() - 5, y0 + ys.max() + 1, x0 + xs.min() - 7, x0 + xs.max() + 8; m[a:b, c:d] |= ~g[a:b, c:d]
    mean = l[m].mean(0); q = (l[m] @ LUM) / (mean @ LUM); want = lin(np.array([52, 55, 53]) / 255.); r = l.copy(); r[m] = want * np.clip(q, .3, 2.5)[:, None] ** .8
    print(f"  c04: frames, {m.mean():.1%} of the tile: {say8(mean)} -> {say8(r[m].mean(0))}"); return r
def dark_brick(l, u=.4824, v=.77245, L=(1024, 2048)):
    """(12-25) Uptown's dark metal (louvers, lamps, the strip under a shop's glass, doors) is not a texture of its own: it is ONE texel of
    this column under a dark tint (CityMeshes.GfUv). Today's is a dark brick, R5's a bright one: the metal came out brown and 1.6 times
    as light. The one brick there gets today's color."""
    o = lin(old(4)); want = o[int((1 - v) * o.shape[0]), int(u * o.shape[1])]; x, y = int(u * L[0]), int((1 - v) * L[1]); s = srgb(l[y - 20:y + 21, x - 24:x + 25])
    k = s.max(-1) - s.min(-1) > .43 * s.max(-1); g = np.zeros_like(k); g[20, 24] = k[20, 24]      # (grown from the texel to the mortar)
    for _ in range(60):
        n = g.copy(); n[1:] |= g[:-1]; n[:-1] |= g[1:]; n[:, 1:] |= g[:, :-1]; n[:, :-1] |= g[:, 1:]; g = n & k
    q = l[y - 20:y + 21, x - 24:x + 25].copy(); had = q[20, 24].copy(); lum = q[g] @ LUM; q[g] = want * (1 + .25 * (lum / lum.mean() - 1))[:, None]; r = l.copy(); r[y - 20:y + 21, x - 24:x + 25] = q
    print(f"  c04: the texel of the dark metal {say8(had)} -> {say8(r[y, x])} (today {say8(want)}), one brick of {int(g.sum())} px"); assert 60 < g.sum() < 500; return r
def sashes(maps, o, night):
    """(12-25) The houses' windows. BARS: R5 drew them 4 px wide, today's are 12: from 20 m the 3-over-1 of the old streets was a bare
    pane. They are drawn where the night mask has them (so the lit window has the same bars), with a light and a shaded edge and their
    shadow on the glass. PANES: R5's lower halves are half as light as today's by day (0.05 | 0.10), and the night light takes its
    share from the same texel: every half gets today's mean, as the sky's reflection over the dark room (more of it at the top)."""
    l = maps[""]; H = len(l); f = H // len(night); n = night > 127
    def grow(a, r):
        for _ in range(r): b = a.copy(); b[1:] |= a[:-1]; b[:-1] |= a[1:]; b[:, 1:] |= a[:, :-1]; b[:, :-1] |= a[:, 1:]; a = b
        return a
    full = ~grow(~grow(n, 5), 5) | n; say = []
    ys = np.nonzero(full.any(1))[0]; yy = np.split(ys, np.nonzero(np.diff(ys) > 1)[0] + 1); cells = []
    xs = np.nonzero(full.any(0))[0]; xx = np.split(xs, np.nonzero(np.diff(xs) > 1)[0] + 1)
    for c in xx:
        col = full[:, c[len(c) // 2]]; e = np.nonzero(col)[0]
        for r in np.split(e, np.nonzero(np.diff(e) > 1)[0] + 1): cells.append((r[0], r[-1] + 1, c[0], c[-1] + 1))
    for y0, y1, x0, x1 in cells: full[y0:y1, x0:x1] = True      # (the closing leaves the bars' ends open)
    bar = full & ~n; lo = down(l, f, f); mo = o if len(o) == len(night) else down(o, len(o) // len(night), len(o) // len(night))
    for y0, y1, x0, x1 in cells:
        q = n[y0:y1, x0:x1]; want = mo[y0:y1, x0:x1][q].mean(0); have = lo[y0:y1, x0:x1][q].mean(0); floor = want * .45; t = np.linspace(1.5, .5, (y1 - y0) * f, dtype=np.float32)[:, None, None]
        k = float(np.clip(((want - floor) @ LUM) / (have @ LUM), .25, 1.8)); p = l[y0 * f:y1 * f, x0 * f:x1 * f]; r = p * k + floor * t; r *= (want @ LUM) / (r.reshape(-1, 3).mean(0) @ LUM); l[y0 * f:y1 * f, x0 * f:x1 * f] = r
        say.append(f"{have @ LUM:.3f}>{r.reshape(-1, 3).mean(0) @ LUM:.3f}|{want @ LUM:.3f}")
    B = np.kron(bar, np.ones((f, f), bool)); F = np.kron(full, np.ones((f, f), bool)); rail = np.s_[int(.592 * H):int(.598 * H), int(.03 * H):int(.17 * H)]; paint = np.median(l[rail].reshape(-1, 3), 0)      # (the head rail over the first window's panes)
    sh = np.zeros(B.shape, np.float32)      # the bar's shadow on the glass right of it and below, 6 px
    for i in range(1, 7): sh = np.maximum(sh, np.maximum(np.roll(B, i, 0), np.roll(B, i, 1)) * (1 - i / 7.5))
    sh *= F & ~B; l *= 1 - .55 * sh[..., None]
    litL = B & ~(np.roll(B, 2, 0) & np.roll(B, 2, 1)); dimR = B & ~(np.roll(B, -2, 0) & np.roll(B, -2, 1)); tone = np.where(litL, 1.06, np.where(dimR, .72, .94)); l[B] = np.minimum(paint * tone[B][:, None], .93)
    nm = maps["_normal"]; nx = np.zeros(B.shape, np.float32); ny = nx.copy()
    nx[B & ~np.roll(B, 2, 1)] = -.5; nx[B & ~np.roll(B, -2, 1)] = .5; ny[B & ~np.roll(B, 2, 0)] = .5; ny[B & ~np.roll(B, -2, 0)] = -.5
    z = 1 / np.sqrt(1 + nx ** 2 + ny ** 2); nm[B] = np.stack([(nx * z + 1) * 127.5, (ny * z + 1) * 127.5, (z + 1) * 127.5], -1)[B]
    maps["_rough"][B] = np.median(maps["_rough"][rail]); maps["_ao"][B] = 250; maps["_ao"][F & ~B] *= (1 - .3 * sh)[F & ~B][:, None]
    print(f"  sashes: bars {bar.sum() / full.sum():.1%} of the panes, frame color {say8(paint)}; panes, linear, R5 > kit | today: {', '.join(say)}")

if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("-art", required=True); ap.add_argument("-kit", default=r"D:\Claude Code\street5kit"); a = ap.parse_args()
    src = os.path.join(a.art, "Default", "HD"); hd = os.path.join(a.kit, "hd"); en = os.path.join(a.kit, "enh"); os.makedirs(hd, exist_ok=True); os.makedirs(en, exist_ok=True)
    P = lambda k, m="": os.path.join(src, k + S + m + ".png"); O = lambda k, m="": os.path.join(hd, k + S + m + ".png")
    atlas = np.asarray(Image.open(ATLAS).convert("RGB")).copy(); cell = lambda c, l: np.uint8(np.clip(srgb(l), 0, 1) * 255 + .5)
    plaster = None
    for c in (3, 4, 8, 15):
        k = f"city_facade_c{c:02d}"; n = rd(P(k)); l = lin(n)
        if c == 3:                                                                         # (today's brick stays: read for the plaster alone)
            maps = {"": l}; maps.update({m: np.asarray(Image.open(P(k, m)).convert("RGB")).astype(np.float32) for m in ("_normal", "_rough")})
            plaster = panels(maps, grey(P(k, "_glass")), *PANELS[c], 5 * c, (405, 470, 225, 300))[1]; continue
        r = brick(c, l, n) if c in (4, 8) else wall(c, l, grey(P(k, "_glass")))
        if c == 4: r = dark_brick(dark_frames(r, grey(P(k, "_glass"))))
        for m in ("_normal", "_rough", "_ao", "_glass"): shutil.copyfile(P(k, m), O(k, m))
        if c in PANELS:
            maps = {"": r}; maps.update({m: np.asarray(Image.open(P(k, m)).convert("RGB")).astype(np.float32) for m in ("_normal", "_rough")})
            maps, plaster = panels(maps, grey(P(k, "_glass")), *PANELS[c], 5 * c, (405, 470, 225, 300), plaster); r = maps[""].astype(np.float32)
            Image.fromarray(np.uint8(np.clip(maps["_normal"] + .5, 0, 255))).save(O(k, "_normal"), compress_level=3); Image.fromarray(np.uint8(np.clip(maps["_rough"][..., 0] + .5, 0, 255))).save(O(k, "_rough"))
        q = np.asarray(Image.open(O(k, "_normal")).convert("RGB")).astype(np.float32); Image.fromarray(np.uint8(flat_rims(q, grey(P(k, "_glass"))) + .5)).save(O(k, "_normal"), compress_level=3)
        piers(c, r, grey(P(k, "_glass")), {m: O(k, m) for m in ("_normal", "_rough", "_ao")})
        wr(O(k), r); atlas[:, c * 256:c * 256 + 256] = cell(c, down(r, 4, 4))
    k = "city_facade_parts"; maps = {"": lin(rd(P(k)))}
    for m in ("_normal", "_rough", "_ao"): maps[m] = np.asarray(Image.open(P(k, m)).convert("RGB")).astype(np.float32)
    print("  parts: joints", close_joints(maps)); l = maps[""]
    for nm, x0, x1 in (("stone", 0, 256), ("metal", 256, 384), ("louver", 384, 512)):
        q = l[:, x0:x1]; stain = 0.
        if nm != "louver": q, stain = even(q); print(f"  parts {nm}: stains of 20 cm and more {stain:.3f} -> {even(q)[1]:.3f}")
        m0 = q.reshape(-1, 3).mean(0); f = q / m0
        for _ in range(8): f *= .5 / np.clip(f, 0, .97).reshape(-1, 3).mean(0)     # (neutral, 0.5; the clip's own shift taken out)
        l[:, x0:x1] = np.clip(f, 0, .97); print(f"  parts {nm}: mean linear {np.round(m0, 3)} -> {np.round(l[:, x0:x1].reshape(-1, 3).mean(0), 3)}, contrast {(q @ LUM).std() / (m0 @ LUM):.2f} -> {(l[:, x0:x1] @ LUM).std() / .5:.2f}")
    wr(O(k), l); atlas[:, 7 * 256:8 * 256] = cell(7, down(l, 4, 2))
    v = maps["_normal"] / 127.5 - 1; v /= np.maximum(np.linalg.norm(v, axis=2, keepdims=True), 1e-4); Image.fromarray(np.uint8(np.clip((v + 1) * 127.5 + .5, 0, 255))).save(O(k, "_normal"))
    for m in ("_rough", "_ao"): Image.fromarray(np.uint8(maps[m][..., 0] + .5)).save(O(k, m))
    Image.fromarray(atlas).save(os.path.join(en, "Core_cityatlas.png"))
    for k in ("city_house_detail", "city_house_shingle"):
        l = lin(rd(P(k))); o = lin(rd(os.path.join(GAME, "Art", "City", k + ".png"))); H, h = len(l), len(o)
        for nm, y0, y1, g0, g1 in ((("siding", 0, .5, 0, .5), ("trim", .523, .537, .5, .58)) if "detail" in k else (("shingles", 0, 1, 0, 1),)):
            w = o[int(y0 * h):int(y1 * h)].reshape(-1, 3).mean(0); m = l[int(y0 * H):int(y1 * H)].reshape(-1, 3).mean(0); l[int(g0 * H):int(g1 * H)] *= w / m
            print(f"  {k} {nm}: mean sRGB {say8(m)} -> {say8(w)}, today's")
        if "shingle" in k:    # R5's roof has half of today's contrast at 128 px a tile (0.18 | 0.35): flat from the road
            tone = lambda x: down(x, len(x) // 128, len(x) // 128) @ LUM; con = lambda x: tone(x).std() / tone(x).mean(); m = l.reshape(-1, 3).mean(0); c0 = con(l); rd_l0 = l.copy()
            maps = {"": l}
            for q in ("_normal", "_ao"): maps[q] = np.asarray(Image.open(P(k, q)).convert("RGB")).astype(np.float32)
            print("  roof:", tabs(maps)); l = maps[""]; l *= m / l.reshape(-1, 3).mean(0)
            low = box((l @ LUM)[..., None], 18); low = (low / low.mean()).astype(np.float32); r = l; e = 0
            while con(r) < .31 and e < .8: e += .1; r = l * low ** e; r *= m / r.reshape(-1, 3).mean(0)
            lump = lambda x: (lambda q: q.std() / q.mean())(box((down(x, len(x) // 64, len(x) // 64) @ LUM)[..., None], 6))
            print(f"  {k}: patches of 70 cm (what makes a repeat show): {lump(rd_l0):.4f} -> {lump(r):.4f} (today {lump(o):.4f})")
            print(f"  {k}: contrast at 128 px {c0:.3f} -> {con(r):.3f} (today {con(o):.3f}), shades spread by {e:.1f}"); l = r
        for m in ("_normal", "_rough", "_ao"): shutil.copyfile(P(k, m), O(k, m))
        if "detail" in k:
            maps = {"": l}; maps.update({m: np.asarray(Image.open(P(k, m)).convert("RGB")).astype(np.float32) for m in ("_normal", "_rough", "_ao")})
            sashes(maps, o, np.asarray(Image.open(NIGHT).convert("RGB"))[..., 0]); Image.fromarray(np.uint8(np.clip(maps["_normal"] + .5, 0, 255))).save(O(k, "_normal"), compress_level=3)
            for m in ("_rough", "_ao"): Image.fromarray(np.uint8(np.clip(maps[m][..., 0] + .5, 0, 255))).save(O(k, m))
        l = np.clip(l, 0, 1); wr(O(k), l); wr(os.path.join(en, k + ".png"), down(l, 2, 2))
        if "shingle" in k:
            Image.fromarray(np.uint8(np.clip(maps["_normal"] + .5, 0, 255))).save(O(k, "_normal"), compress_level=3); Image.fromarray(np.uint8(np.clip(maps["_ao"][..., 0] + .5, 0, 255))).save(O(k, "_ao"))
    print("STREET5 KIT OK", a.kit)

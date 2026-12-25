"""STREET5 KIT (street5-1225): Codex's Charlotte_Street_R5 (Default set) made fit for the game's own color rules, into the kit folder.
The art package is only read; the kit is never committed (tools/street5-kit.ps1 stages it into a project).

  python tools/city/street5_kit.py -art <Charlotte_Street_R5 folder> [-kit "D:\\Claude Code\\street5kit"] [-look <folder for check sheets>]

WHY A GRADE. The city tints every wall and roof by its vertex color OVER the mean color of today's texture (CityMeshes.FacadeLooks,
facade_atlas.py: column 7 is a neutral grey of 0.5 linear, so a building's ground floor takes the building's own stone). R5's stone is
beige at 0.38, its metal 0.37, its brick redder and flatter than the brick the city was tuned on. So:
  c04, c08   the brick in today's hue, brightness and course contrast (the cure of tools/uptown_kit_tune.py), windows as Codex drew them
  c15        the render's wall graded until the whole tile has the mean the tints are made for; c03 (precast) as Codex drew it
  parts      stone, metal and louvers each a neutral grey, linear mean 0.5; every second stone joint closed (0.5 m tiles -> 1 m panels,
             as on the stone bases of Sixth Street)
  houses     siding, trim and shingles at today's mean color; the shingles' tab-to-tab shades as far apart as today's from the road
Normal, roughness, AO and glass maps are Codex's own (the closed joints aside). The Enhanced files are the graded HD ones averaged down
(columns 1024 x 2048 -> 256 x 512 into a copy of Core_cityatlas, houses 4096 -> 2048), so both tiers have one color.
Needs numpy and Pillow."""
import argparse, os, shutil
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__)); GAME = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "PSXRacing"))
ATLAS = os.path.join(GAME, "EnhancedSrc", "TexEnhanced", "City", "Facade", "Core_cityatlas.png")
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

if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("-art", required=True); ap.add_argument("-kit", default=r"D:\Claude Code\street5kit"); a = ap.parse_args()
    src = os.path.join(a.art, "Default", "HD"); hd = os.path.join(a.kit, "hd"); en = os.path.join(a.kit, "enh"); os.makedirs(hd, exist_ok=True); os.makedirs(en, exist_ok=True)
    P = lambda k, m="": os.path.join(src, k + S + m + ".png"); O = lambda k, m="": os.path.join(hd, k + S + m + ".png")
    atlas = np.asarray(Image.open(ATLAS).convert("RGB")).copy(); cell = lambda c, l: np.uint8(np.clip(srgb(l), 0, 1) * 255 + .5)
    for c in (3, 4, 8, 15):
        k = f"city_facade_c{c:02d}"; n = rd(P(k)); l = lin(n)
        r = brick(c, l, n) if c in (4, 8) else wall(c, l, grey(P(k, "_glass"))) if c == 15 else l     # (c03: Codex's grey precast is 12 % off in red only; graded to the old tan brick it was pink plaster)
        wr(O(k), r); atlas[:, c * 256:c * 256 + 256] = cell(c, down(r, 4, 4))
        for m in ("_normal", "_rough", "_ao", "_glass"): shutil.copyfile(P(k, m), O(k, m))
    k = "city_facade_parts"; maps = {"": lin(rd(P(k)))}
    for m in ("_normal", "_rough", "_ao"): maps[m] = np.asarray(Image.open(P(k, m)).convert("RGB")).astype(np.float32)
    print("  parts: joints", close_joints(maps)); l = maps[""]
    for nm, x0, x1 in (("stone", 0, 256), ("metal", 256, 384), ("louver", 384, 512)):
        q = l[:, x0:x1]; m0 = q.reshape(-1, 3).mean(0); f = q / m0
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
        if "shingle" in k:    # R5's roof has half of today's contrast at 128 px a tile (0.18 | 0.35): flat from the road. Its own shades, wider apart
            tone = lambda x: down(x, len(x) // 128, len(x) // 128) @ LUM; con = lambda x: tone(x).std() / tone(x).mean(); m = l.reshape(-1, 3).mean(0); c0 = con(l)
            low = box((l @ LUM)[..., None], 18); low = (low / low.mean()).astype(np.float32); r = l
            for e in np.arange(.1, 1.6, .1):
                r = l * low ** e; r *= m / r.reshape(-1, 3).mean(0)
                if con(r) >= .28: break
            print(f"  {k}: contrast at 128 px {c0:.3f} -> {con(r):.3f} (today {con(o):.3f}), exponent {e:.1f}"); l = r
        l = np.clip(l, 0, 1); wr(O(k), l); wr(os.path.join(en, k + ".png"), down(l, 2, 2))
        for m in ("_normal", "_rough", "_ao"): shutil.copyfile(P(k, m), O(k, m))
    print("STREET5 KIT OK", a.kit)

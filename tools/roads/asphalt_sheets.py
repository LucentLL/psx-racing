# The asphalt round's two data sheets, drawn by this script (no photograph, no store art):
#   cracks  2048 x 1024: eight lane panels side by side, 3.6576 m across x 14.63 m along each (1.43 cm a texel)
#           R  1 - distance to the nearest TAR-SEALED crack / 12 cm (its band is where the distance is under ~3 cm)
#           G  1 - distance to the nearest OPEN crack / 6 cm
#           B  oil and rubber stain, 0.5 = none     A  255
#   noise   256 x 256, tileable: R 4 cells 3 octaves, G 8 cells 5 octaves, B 16 cells 4 octaves, A 2 cells 2 octaves
import sys, numpy as np
from PIL import Image
out = sys.argv[1]
rng = np.random.default_rng(1221)
PW, PH, N = 256, 1024, 8
M = 3.6576 / PW                       # metres a texel
seal = np.full((PH, PW * N), 9.0); crack = np.full((PH, PW * N), 9.0)

def smooth(n, k):                     # a smooth random series, about -1..1
    x = np.linspace(0, k, n); a = rng.normal(size=k + 3); i = np.floor(x).astype(int); f = x - i; f = f * f * (3 - 2 * f)
    return a[i] * (1 - f) + a[i + 1] * f

def walk(p0, p1, amp, step=0.03):     # a crack from p0 to p1 (metres): it wanders on three scales
    p0 = np.array(p0, float); p1 = np.array(p1, float); L = np.hypot(*(p1 - p0)); n = max(int(L / step), 4)
    t = np.linspace(0, 1, n); d = (p1 - p0) / L; q = np.array([-d[1], d[0]])
    off = amp * (0.62 * smooth(n, max(2, int(L / 1.6))) + 0.24 * smooth(n, max(3, int(L / 0.45))) + 0.07 * smooth(n, max(4, int(L / 0.16))))
    env = np.minimum(1, np.minimum(t, 1 - t) * 6)
    return p0 + np.outer(t * L, d) + np.outer(off * env, q)

def draw(buf, panel, pts, wid=None):  # distance to a polyline (metres), divided by its own local width factor
    x0 = panel * PW
    for k in range(len(pts) - 1):
        a, b = pts[k] / M, pts[k + 1] / M; w = 1.0 if wid is None else wid[k]
        R = 0.13 / M * max(w, 1)
        lx, hx = int(max(0, np.floor(min(a[0], b[0]) - R))), int(min(PW - 1, np.ceil(max(a[0], b[0]) + R)))
        ly, hy = int(max(0, np.floor(min(a[1], b[1]) - R))), int(min(PH - 1, np.ceil(max(a[1], b[1]) + R)))
        if lx > hx or ly > hy: continue
        X, Y = np.meshgrid(np.arange(lx, hx + 1) + 0.5, np.arange(ly, hy + 1) + 0.5)
        ab = b - a; L2 = max((ab ** 2).sum(), 1e-9); t = np.clip(((X - a[0]) * ab[0] + (Y - a[1]) * ab[1]) / L2, 0, 1)
        d = np.hypot(X - a[0] - t * ab[0], Y - a[1] - t * ab[1]) * M / w
        s = buf[ly:hy + 1, x0 + lx:x0 + hx + 1]; np.minimum(s, d, out=s)

def widths(n, lo=0.7, hi=1.35): return np.clip(1 + 0.28 * smooth(n, max(3, n // 14)), lo, hi)
def sealed(panel, a, b, amp):             # the band runs out to a point where it ends inside the lane, and goes on where it leaves it
    p = walk(a, b, amp); n = len(p); t = np.linspace(0, 1, n) * np.hypot(b[0] - a[0], b[1] - a[1]); w = widths(n)
    if 0 < a[0] < 3.6576: w = w * np.clip(t / 0.55, 0.5, 1)
    if 0 < b[0] < 3.6576: w = w * np.clip((t[-1] - t) / 0.55, 0.5, 1)
    draw(seal, panel, p, w); return p
def opened(panel, a, b, amp, k=1.0): p = walk(a, b, amp); w = widths(len(p), 0.4, 1.5) * k; draw(crack, panel, p, w); return p
W, H = 3.6576, 14.63
E = 0.02
# 0 one sealed crack right across; 1 two of them. Both ends stand at one height and the panel is its own half turn: the next
# lane takes it turned half round, so the crack goes on over the lane line with the same slope and width (PSXAsphalt.cginc)
sealed(0, (-E, H / 2), (W + E, H / 2), 0.42); opened(0, (0.9, 7.6), (1.2, 9.4), 0.12)
sealed(1, (-E, 3.9), (W + E, 3.9), 0.36); sealed(1, (-E, H - 3.9), (W + E, H - 3.9), 0.36)
# 2 along the right wheel path's edge with two branches
p = sealed(2, (2.72, 0.6), (2.55, 13.6), 0.13)
i = int(len(p) * 0.36); sealed(2, tuple(p[i]), (W + E, p[i][1] + 1.3), 0.10); i = int(len(p) * 0.70); sealed(2, tuple(p[i]), (1.1, p[i][1] + 1.9), 0.14)
# 3 the paving joint near the lane's edge, sealed in lengths, and an open one beyond it
sealed(3, (0.26, 0.5), (0.24, 6.1), 0.035); sealed(3, (0.27, 7.0), (0.25, 14.0), 0.045); opened(3, (3.30, 2.0), (3.36, 9.0), 0.05)
# 4 a tired wheel path: a net of open cracks
c = []
for y in np.arange(3.2, 10.6, 0.27):
    for x in np.arange(0.62, 1.62, 0.25):
        if rng.random() < 0.90: c.append((x + rng.normal() * 0.07, y + rng.normal() * 0.08))
c = np.array(c)
from itertools import combinations
for i, j in combinations(range(len(c)), 2):
    d = np.hypot(*(c[i] - c[j])); ym = 0.5 * (c[i][1] + c[j][1])
    if d < 0.36 and rng.random() < 0.55 * (1 - ((ym - 6.9) / 4.2) ** 2): opened(4, tuple(c[i]), tuple(c[j]), 0.035, 0.75)
opened(4, (1.12, 0.8), (1.05, 3.6), 0.09); opened(4, (1.1, 10.2), (1.2, 13.4), 0.10)
# 5 one long crack that crosses the lane at a slant, and hairlines
sealed(5, (0.55, 1.2), (3.05, 12.9), 0.17); opened(5, (2.9, 2.0), (3.3, 5.0), 0.12); opened(5, (0.5, 9.2), (1.3, 12.0), 0.14)
# 6 open hairlines across
for y in (1.7, 4.6, 6.9, 9.8, 12.7): opened(6, (0.15 + rng.random() * 0.5, y), (W - 0.2 - rng.random() * 0.9, y + rng.normal() * 0.3), 0.16)
# 7 the crack crew's web: overbanded tar in every direction
q1 = sealed(7, (1.0, 0.9), (1.25, 13.5), 0.17); q2 = sealed(7, (2.65, 1.5), (2.5, 12.8), 0.15)
for a, b in ((0.16, 0.20), (0.40, 0.38), (0.63, 0.66), (0.83, 0.80)): sealed(7, tuple(q1[int(a * len(q1))]), tuple(q2[int(b * len(q2))]), 0.12)
sealed(7, tuple(q1[int(0.30 * len(q1))]), (-E, 5.4), 0.12); sealed(7, tuple(q2[int(0.55 * len(q2))]), (W + E, 8.3), 0.12)

# the stains: drips and smears down the lane's middle
from scipy.ndimage import gaussian_filter
st = np.zeros((PH, PW * N))
for k in range(N):
    s = np.zeros((PH, PW))
    for _ in range(70):
        x = 0.5 * PW + rng.normal() * 0.20 / M; y = rng.random() * PH; r = abs(rng.normal()) * 0.05 / M + 1.2; l = r * (1 + rng.random() * 3.0)
        ys, xs = np.ogrid[:PH, :PW]; s += rng.random() ** 2 * np.exp(-(((xs - x) / r) ** 2 + ((ys - y) / l) ** 2))
    st[:, k * PW:(k + 1) * PW] = s
st = np.clip(gaussian_filter(st, 0.8), 0, 1)
im = np.stack([1 - np.clip(seal / 0.12, 0, 1), 1 - np.clip(crack / 0.06, 0, 1), 0.5 + 0.5 * st, np.ones_like(st)], -1)
Image.fromarray((np.clip(im, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(out + "/wear_cracks.png", optimize=True)

rng = np.random.default_rng(1222)      # its own seed: a change to a crack leaves the noise as it is
def pnoise(cells, octv, n=256):       # periodic value noise
    r = np.zeros((n, n)); a = 1.0; tot = 0
    for o in range(octv):
        c = cells * 2 ** o
        if c > n // 2: break
        g = rng.random((c, c)); x = np.arange(n) * c / n; i = np.floor(x).astype(int); f = x - i; f = f * f * f * (f * (f * 6 - 15) + 10)
        i0, i1 = i % c, (i + 1) % c
        r += a * ((g[np.ix_(i0, i0)] * (1 - f)[:, None] + g[np.ix_(i1, i0)] * f[:, None]) * (1 - f)[None, :] + (g[np.ix_(i0, i1)] * (1 - f)[:, None] + g[np.ix_(i1, i1)] * f[:, None]) * f[None, :])
        tot += a; a *= 0.55
    r = (r - r.mean()) / r.std(); return np.clip(0.5 + 0.17 * r, 0, 1)
no = np.stack([pnoise(4, 3), pnoise(8, 5), pnoise(16, 4), pnoise(2, 2)], -1)
Image.fromarray((no * 255 + 0.5).astype(np.uint8), "RGBA").save(out + "/wear_noise.png", optimize=True)
print("ok", (seal < 0.03).mean(), (crack < 0.006).mean(), no.mean((0, 1)), no.std((0, 1)))

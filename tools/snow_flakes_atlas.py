# (snowcar2-1222) THE FALLING FLAKES' ATLAS: Resources/CarSnow/SnowFlakes.png, 256 x 256, 4 x 4 cells of 64 px, R = how much of the
# light a flake takes there (0 at every cell's rim, so its mips never reach a neighbour). A snowflake in the air is hardly ever a star:
# it is a loose clump of broken arms, thin and see-through, no two alike. Drawn here from random arms and blobs; no picture is used.
# python make_flakes.py <out.png>
import sys, numpy as np
from PIL import Image
S, N, SS = 64, 4, 4            # cell, cells a side, supersampling
rng = np.random.default_rng(20261222)
g = np.arange(S * SS) + .5
X, Y = np.meshgrid(g / (S * SS) * 2 - 1, g / (S * SS) * 2 - 1)
def seg(ax, ay, bx, by, w):
    dx, dy = bx - ax, by - ay; L = dx * dx + dy * dy + 1e-9
    t = np.clip(((X - ax) * dx + (Y - ay) * dy) / L, 0, 1)
    d = np.hypot(X - ax - t * dx, Y - ay - t * dy)
    return np.clip(1.4 - d / w, 0, 1)
out = np.zeros((S * N, S * N))
for c in range(N * N):
    a = np.zeros_like(X); core = np.zeros_like(X)
    parts = rng.integers(3, 7)
    cx, cy = rng.normal(0, .26, parts), rng.normal(0, .26, parts)
    for k in range(parts):                       # each part: a broken crystal, its arms at 60 degrees, some missing, with side twigs
        th, R = rng.uniform(0, np.pi / 3), rng.uniform(.26, .58)
        for arm in range(6):
            if rng.random() < .30: continue
            an, r = th + arm * np.pi / 3 + rng.normal(0, .07), R * rng.uniform(.55, 1.1)
            ex, ey = cx[k] + np.cos(an) * r, cy[k] + np.sin(an) * r
            a = a + (1 - a) * (seg(cx[k], cy[k], ex, ey, rng.uniform(.04, .08)) * rng.uniform(.25, .60))
            for s in (.45, .7):
                for sg in (-1, 1):
                    if rng.random() < .45: continue
                    l = r * (1 - s) * rng.uniform(.5, .9); bx, by = cx[k] + np.cos(an) * r * s, cy[k] + np.sin(an) * r * s
                    a = a + (1 - a) * (seg(bx, by, bx + np.cos(an + sg * 1.05) * l, by + np.sin(an + sg * 1.05) * l, .045) * rng.uniform(.2, .5))
        core += .30 * np.exp(-((X - cx[k]) ** 2 + (Y - cy[k]) ** 2) / (R * .55) ** 2)      # the fluff that fills it
    a = 1 - (1 - np.clip(a, 0, 1) * .62) * np.exp(-core)       # see-through: arms over fluff, never a solid plate
    a = a.reshape(S, SS, S, SS).mean((1, 3))
    # softened a little: nothing falling past a lens is needle sharp
    k = np.array([1, 4, 6, 4, 1]) / 16
    a = np.apply_along_axis(lambda v: np.convolve(v, k, 'same'), 0, a); a = np.apply_along_axis(lambda v: np.convolve(v, k, 'same'), 1, a)
    q = (np.arange(S) + .5) / S * 2 - 1; r = np.hypot(*np.meshgrid(q, q))
    a *= np.clip((.94 - r) / .16, 0, 1)
    a = np.clip(a * min(1.35, .15 / max(a.mean(), 1e-3)), 0, .92)   # every cell takes about the same light
    out[(c // N) * S:(c // N + 1) * S, (c % N) * S:(c % N + 1) * S] = np.clip(a, 0, 1)
im = (out * 255 + .5).astype(np.uint8)
print('cell means', [round(float(out[(c // N) * S:(c // N + 1) * S, (c % N) * S:(c % N + 1) * S].mean()), 3) for c in range(16)])
rim = max(im[::S].max(), im[S - 1::S].max(), im[:, ::S].max(), im[:, S - 1::S].max()); print('rim', rim); assert rim == 0
Image.fromarray(im).convert('RGB').save(sys.argv[1], optimize=True)

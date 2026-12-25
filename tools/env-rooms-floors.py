"""The wear of the rooms' floors (envpacks-1224): saw joints, tyre tracks, oil, sweepings. One picture lies once over a whole room (PSX/Room _WearTex,
multiplied into the slab), so the slab's own tile does not show and no stain comes twice.

    py tools/env-rooms-floors.py <folder>      (tools/env-rooms.ps1 calls it with Assets/StoreAssets/FANNC/Own)

RGB: what the slab's colour is multiplied with (255 = clean). A: how much of its polish is left. x to the right, z up, metres as in EnvRoomPlans.cs.
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
N = 2048

def noise(rng, cells, seed_shift=0):
    a = rng.random((cells, cells)).astype(np.float32)
    im = Image.fromarray((a * 255).astype(np.uint8)).resize((N, N), Image.BICUBIC)
    b = np.asarray(im, np.float32) / 255
    return (b - b.mean()) / (b.std() + 1e-6)

class Floor:
    def __init__(self, name, x0, z0, w, d, seed):
        self.name, self.x0, self.z0, self.w, self.d = name, x0, z0, w, d
        self.rng = np.random.default_rng(seed); self.ppm = N / w
        r = self.rng
        dirt = 0.014 * noise(r, 5) + 0.012 * noise(r, 17) + 0.012 * noise(r, 43) + 0.014 * noise(r, 130) + 0.012 * noise(r, 420)
        self.c = np.clip(0.94 + dirt, 0.7, 1.0); self.polish = np.clip(0.92 + 0.10 * noise(r, 14), 0.55, 1.0); self.oil = np.zeros((N, N), np.float32); self.shade = np.zeros((N, N), np.float32)
        self.grain = noise(r, 700)
    def px(self, x, z): return (x - self.x0) / self.w * N, (1 - (z - self.z0) / self.d) * N
    def mask(self, draw, blur):
        im = Image.new("L", (N, N), 0); draw(ImageDraw.Draw(im))
        return np.asarray(im.filter(ImageFilter.GaussianBlur(blur * self.ppm)), np.float32) / 255
    def joints(self, xs, zs):
        """cut with a saw the day after the pour: a dark line as wide as a finger, dirt swept along it"""
        def lines(w):
            def f(d):
                for x in xs: d.line([self.px(x, self.z0), self.px(x, self.z0 + self.d)], fill=255, width=w)
                for z in zs: d.line([self.px(self.x0, z), self.px(self.x0 + self.w, z)], fill=255, width=w)
            return f
        self.c *= 1 - 0.55 * self.mask(lines(max(1, round(0.010 * self.ppm))), 0.003)
        self.c *= 1 - 0.16 * self.mask(lines(round(0.05 * self.ppm)), 0.03)
    def smooth(self, pts, n=160):
        """a wheel turns no corner: the path, resampled and rounded over a metre or so"""
        p = np.array(pts, float); s = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]; t = np.linspace(0, s[-1], n)
        q = np.stack([np.interp(t, s, p[:, i]) for i in (0, 1)], 1); k = max(3, int(n * 1.4 / s[-1]) | 1); w = np.hanning(k + 2)[1:-1]; w /= w.sum()
        return np.stack([np.convolve(np.pad(q[:, i], k // 2, mode="reflect", reflect_type="odd"), w, "valid") for i in (0, 1)], 1)
    def track(self, pts, passes=5, width=0.17, spread=0.09, dark=0.032):
        """each pass lies a little beside the last, comes on over a metre and is worn off again before it ends"""
        for _ in range(passes):
            off = self.rng.normal(0, spread, 2); a, b = self.rng.uniform(0.0, 0.25), self.rng.uniform(0.45, 1.0); n = len(pts)
            def f(d):
                q = [self.px(x + off[0], z + off[1]) for x, z in pts]
                for i in range(n - 1):
                    t = i / (n - 1); k = min(1.0, max(0.0, (b - t) / 0.4)) * (1 if a < 0.1 else min(1.0, t / a))
                    if k > 0: d.line([q[i], q[i + 1]], fill=int(255 * k), width=round(width * self.ppm))
            m = self.mask(f, 0.03)
            self.c *= 1 - dark * m * np.clip(0.85 + 0.25 * self.grain, 0, 1.4); self.polish *= 1 - 0.10 * m
    def car(self, pts, track=1.46, **k):
        """both wheels of a car driven along a path"""
        p = self.smooth(pts); t = np.gradient(p, axis=0); n = np.stack([-t[:, 1], t[:, 0]], 1); n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
        for s in (-0.5, 0.5): self.track([tuple(a) for a in p + n * s * track], **k)
    def spill(self, x, z, r, k=1.0):
        """an old puddle: a torn edge, darkest in the middle, a stain wider than it round it"""
        X, Y = self.px(x, z); g = np.arange(N, dtype=np.float32)
        d = np.sqrt((g[None, :] - X) ** 2 + (g[:, None] - Y) ** 2) / (r * self.ppm)
        d = d + 0.20 * self._torn + 0.09 * self._torn2
        core = np.clip((1.05 - d) / 0.55, 0, 1); halo = np.clip((1.9 - d) / 1.2, 0, 1) ** 2
        self.oil = np.maximum(self.oil, 0.62 * k * core); self.c *= 1 - 0.16 * k * halo
    def spills(self, l):
        self._torn, self._torn2 = noise(self.rng, 60), noise(self.rng, 210)
        for s in l: self.spill(*s)
    def drips(self, x, z, sx, sz, n):
        r = self.rng
        def f(d):
            for _ in range(n):
                X, Y = self.px(x + r.normal(0, sx), z + r.normal(0, sz)); q = max(1.0, abs(r.normal(0, 0.016)) * self.ppm)
                d.ellipse([X - q, Y - q * r.uniform(.7, 1), X + q, Y + q], fill=int(r.uniform(110, 235)))
        self.oil = np.maximum(self.oil, 0.55 * self.mask(f, 0.006))
    def contact(self, feet, k=0.86, near=0.010, far=0.045, grow=0.011):
        """the dark line where a thing stands: no lamp gets under a foot, and the baked light is too coarse to know it.
        feet: (x, z, width, depth, yaw as in Unity) of what touches the floor; a round one has depth 0 (width = across)"""
        def f(d):
            for x, z, w, dp, yaw in feet:
                w += 2 * grow; dp += 2 * grow if dp else 0
                if dp == 0: a, b = self.px(x - w / 2, z + w / 2), self.px(x + w / 2, z - w / 2); d.ellipse([*a, *b], fill=255); continue
                s, c = np.sin(np.radians(yaw)), np.cos(np.radians(yaw))
                d.polygon([self.px(x + i * w / 2 * c + j * dp / 2 * s, z - i * w / 2 * s + j * dp / 2 * c) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))], fill=255)
        m = 1 - (1 - k * np.clip(2.0 * self.mask(f, near), 0, 1)) * (1 - 0.55 * np.clip(1.6 * self.mask(f, far), 0, 1))
        self.shade = 1 - (1 - self.shade) * (1 - m)
    def edge(self, along, reach, k):
        """nobody sweeps along a wall"""
        g = np.arange(N, dtype=np.float32) + 0.5; x = self.x0 + g / N * self.w; z = self.z0 + (1 - g / N) * self.d
        for side, at in along:
            q = np.abs((x[None, :] if side == "x" else z[:, None]) - at)
            self.c *= 1 - k * np.clip(1 - q / reach, 0, 1) ** 1.6 * np.clip(1 + 0.4 * self.grain, 0.3, 1.6)
    def save(self):
        o = np.clip(self.oil, 0, 1)[..., None]
        rgb = np.clip(self.c, 0, 1)[..., None] * np.array([1.0, 0.985, 0.96], np.float32) ** (4 * (1 - np.clip(self.c, 0, 1)[..., None]))
        rgb = rgb * (1 - o * (1 - np.array([0.40, 0.37, 0.34], np.float32)))
        a = np.clip(self.polish, 0.35, 1)[..., None] * (1 - o) + o
        s = self.shade[..., None]; rgb = rgb * (1 - s); a = a * (1 - 0.7 * s)   # (nothing is mirrored under a foot either)
        Image.fromarray((np.concatenate([rgb, a], 2) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, self.name + ".png"))

# DELMAR AUTO: three bays in from the street at x -7, the middle one the car's; the lift stands in the bay at z 6
f = Floor("floor_service", -7, -9, 18, 18, 3)
f.joints([-2.5, 2.0, 6.5], [-4.5, 0.0, 4.5])
f.car([(-7.2, 0), (-3, 0.0), (0, 0.05), (2.6, 0.0)], passes=11)
f.car([(-7.2, -6), (-3, -5.9), (1, -6.0), (4.5, -5.6)], passes=8)
f.car([(-7.2, 6), (-4, 6.0), (-1.2, 6.0)], passes=7)
f.car([(-7.2, 0.2), (-3.5, 0.5), (0.5, 2.0), (4.5, 4.6)], passes=2)
f.spills([(-1.5, 0.25, 0.24, .8), (1.9, -0.5, 0.17, .9), (3.4, 0.9, 0.10, .8), (-3.7, 6.2, 0.34, .9), (-2.5, 5.6, 0.15, .8), (2.0, 7.5, 0.28, .8), (0.6, -5.8, 0.30, .8), (5.1, 7.5, 0.20, .8), (3.6, -3.4, 0.13, .7)])
f.drips(-1.4, 0.2, 0.45, 0.35, 60); f.drips(-3.4, 6.0, 0.8, 0.5, 90); f.drips(1.4, 7.4, 1.4, 0.4, 90); f.drips(5.6, 7.6, 0.9, 0.35, 50); f.drips(0.8, -5.8, 0.6, 0.5, 60)
f.edge([("z", 9.0), ("z", -9.0), ("x", 11.0)], 0.8, 0.20); f.save()

# under the city: bays along the back wall (z 13.5 to 18.7), lanes before them
f = Floor("floor_garage", -14, -11, 30, 30, 11)
f.joints([-6.5, 1.0, 8.5], [-3.5, 4.0, 11.5])
for z in (1.2, 9.2): f.car([(-14.5, z), (-5, z + .1), (5, z - .1), (16.5, z)], passes=14, spread=0.2)
for i, x in enumerate((-11.6, -8.7, -5.8, -2.9, 0.0, 2.9, 5.8, 8.7)):
    if i % 3 != 1: f.car([(x - 3.6, 9.4), (x - 1.2, 10.4), (x, 13.0), (x, 17.4)], passes=3)
f.spills([(x + 0.2, 16.6 + .3 * (i % 2), .16 + .05 * (i % 3), .85) for i, x in enumerate((-11.6, -8.7, -5.8, -2.9, 0.0, 2.9, 5.8, 8.7))] + [(0.4, -0.6, .14, .7), (4.6, 4.4, .3, .5)])
for x in (-11.6, -8.7, -5.8, -2.9, 0.0, 2.9, 5.8, 8.7): f.drips(x, 16.4, .3, .5, 26)
f.edge([("z", 19.0), ("z", -11.0), ("x", -14.0), ("x", 16.0)], 1.2, 0.22); f.save()

# his own garage at home
f = Floor("floor_home", -4.2, -4.4, 8.4, 8.5, 21)
f.joints([0.0], [-0.15])
f.car([(0, -5), (0, -2), (0, 1.6)], passes=8); f.car([(0.25, -5), (0.15, -2), (0.1, 1.4)], passes=3)
f.spills([(0.15, 1.1, 0.17, .85), (-0.3, 0.55, 0.08, .8), (1.0, 3.3, 0.12, .7)])
# (the old car stood a little further out: what it lost shows past the bumper of the one that stands there now)
f.spills([(1.55, -1.95, 0.21, .85), (1.98, -1.55, 0.07, .8), (-1.85, -1.75, 0.13, .75)]); f.drips(1.5, -1.6, 0.22, 0.4, 34); f.drips(-1.8, -1.2, 0.15, 0.5, 18)
f.drips(0.05, 1.0, 0.25, 0.25, 40); f.drips(0.0, 3.4, 0.7, 0.2, 40)
f.edge([("z", 4.1), ("x", -4.2), ("x", 4.2)], 0.5, 0.16)
# what stands on it (EnvRoomPlans.cs, Home): jack, axle stands, bench, freezer, heater, step
def stand(x, z, yaw):
    s, c = np.sin(np.radians(yaw)), np.cos(np.radians(yaw)); return [(x + a * 0.105 * c, z - a * 0.105 * s, 0.034, 0.216, yaw) for a in (-1, 1)]
JX, JZ = 1.36, 3.42
f.contact(stand(0.70, 3.60, 12) + stand(1.76, 3.52, -20) + [(JX + a * 0.147, JZ - 0.25, 0.05, 0.05, 0) for a in (-1, 1)] + [(JX + a * 0.105, JZ + 0.25, 0.035, 0.04, 0) for a in (-1, 1)])
f.contact([(JX, JZ, 0.27, 0.62, 0)], k=0.0, far=0.05)
f.contact([(JX + 0.10, JZ, 0.24, 0.56, 0), (0.70 + 0.09, 3.60, 0.24, 0.22, 12), (1.76 + 0.09, 3.52, 0.24, 0.22, -20)], k=0.0, far=0.055)   # their shade falls to the right
f.contact([(-0.65 + a * 1.08, 3.74 + b * 0.28, 0.056, 0.056, 0) for a in (-1, 1) for b in (-1, 1)] + [(-3.84, -0.35, 0.67, 1.23, 0), (2.55, 3.86, 1.21, 0.47, 0), (-3.76, 3.64, 0.51, 0, 0)])
f.contact([(-0.65, 3.76, 2.2, 0.6, 0)], k=0.0, far=0.16)
f.contact([(x, z, 0.05, 0.05, 0) for x in (3.53, 4.13) for z in (0.62, 3.06)] + [(x, z, 0.045, 0.045, 0) for x in (-4.11, -3.63) for z in (1.09, 3.05)])   # both racks' posts
f.contact([(3.85, 3.80, 0.46, 0.46, 0)], k=0.5, far=0.06)                                                                                              # the bin
f.save()
print("env-rooms-floors: ok, 3 floors in " + OUT)

"""Resources/CrashHard.bytes: what of each car's sheet is no sheet metal, for the bent body (Scripts/Crash/CrashHard.cs).

A crash bends steel. A lamp, a number plate, a badge are hard pieces: they crack, tilt, sink in or fall off, they never
stretch (owner, 2026-12-28, "Unrealistic damage stretching, especially of lights"). Most of our shells are one welded skin,
lamps and all, so the mesh cannot say which triangle is a lamp. The paint mask of the sheet can: it is the one the paint
shader mixes colours through (Resources/CarMatMask), already checked for every shell. Its textures cannot be read in a
player, so this writes the four kinds down, two hundred and fifty-six rows to a sheet, run-length coded.

  0 painted metal   1 a hard piece (lamp, plate, badge; also the floor pan, which the code tells by its place)
  2 chrome, rubber, black trim   3 window glass
  4 a hard piece that lights up (Resources/CarLights knows the bulbs): what cracks when it is struck

usage: python tools/carmodels/crashhard.py [--check]
"""
import os, struct, sys
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PSXRacing", "Resources")
W, H = 512, 256


def kinds(path, lights=None):
    im = Image.open(path).convert("RGBA")
    a = np.asarray(im)
    h, w = a.shape[:2]
    # the middle of each cell, not a mean of it: a lamp's rim is no half lamp
    ys = ((np.arange(H) + 0.5) * h / H).astype(int)
    xs = ((np.arange(W) + 0.5) * w / W).astype(int)
    a = a[ys][:, xs]
    k = np.ones((H, W), np.uint8)
    k[a[..., 2] > 90] = 2
    k[a[..., 1] > 90] = 2
    k[a[..., 0] > 90] = 3
    k[a[..., 3] > 90] = 0
    if lights and os.path.exists(lights):
        l = np.asarray(Image.open(lights).convert("RGBA")); lh, lw = l.shape[:2]
        l = l[((np.arange(H) + 0.5) * lh / H).astype(int)][:, ((np.arange(W) + 0.5) * lw / W).astype(int)]
        k[(k == 1) & (l.max(axis=2) > 90)] = 4
    return k[::-1]          # row 0 is v = 0


def rle(b):
    out = bytearray(); i = 0
    while i < len(b):
        j = i
        while j < len(b) and b[j] == b[i] and j - i < 8192: j += 1
        n = j - i - 1       # 3 bits kind, 13 bits length - 1
        out += struct.pack("<H", int(b[i]) << 13 | n); i = j
    return bytes(out)


def main():
    d = os.path.join(ROOT, "CarMatMask")
    names = sorted({f.split("_paintmask")[0].split("_matmask")[0] for f in os.listdir(d) if f.endswith(".png")})
    out = bytearray(b"HARD" + struct.pack("<HH", 2, len(names)))
    for n in names:
        p = os.path.join(d, n + "_paintmask.png")
        if not os.path.exists(p): p = os.path.join(d, n + "_matmask.png")
        r = rle(kinds(p, os.path.join(ROOT, "CarLights", n + "_lightmask.png")).reshape(-1).tolist())
        out += struct.pack("<B", len(n)) + n.encode("ascii") + struct.pack("<HHI", W, H, len(r)) + r
    path = os.path.join(ROOT, "CrashHard.bytes")
    if "--check" in sys.argv:
        same = os.path.exists(path) and open(path, "rb").read() == bytes(out)
        print("CrashHard.bytes", "is up to date" if same else "IS STALE"); sys.exit(0 if same else 1)
    open(path, "wb").write(out)
    print(len(names), "sheets,", len(out), "bytes")


if __name__ == "__main__":
    main()

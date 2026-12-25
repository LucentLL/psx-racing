#!/usr/bin/env python3
"""THE PARKING DECKS' SURFACES (decks2-1224): one sheet for PSX/DeckRoom out of the owner's bought underground garage.

    py tools/deck_kit_art.py <...\\FANNC\\Underground\\Textures> <out folder> [--check <folder for the repeat pictures>]

deck_room.png, 1024 x 1024, linear, four surfaces as brightness round their own mean (0.5): R the walls' concrete, G the ceiling's,
B the floor's, A the columns' with its chips. One repeat is 3 m on R, G and B (the pack's own scale, 5 m a sheet) and 2 m on A.
Every channel wraps on both axes: the patch is longer than the tile by a margin and the margin is folded over the other end, the
grain's contrast kept through the fold. The pack is paid content: the sheet goes to a gitignored folder (tools/deck-kit.ps1), never here.
"""
import os, sys
import numpy as np
from PIL import Image

N = 1024


def lin(path):
    a = np.asarray(Image.open(path).convert("RGB"), np.float64) / 255.0
    a = np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)
    return a @ np.array([0.2126, 0.7152, 0.0722])


def wrap(p, n):
    """An n x n tile of the patch p, folded over its margin on both axes."""
    for ax in (0, 1):
        p = np.moveaxis(p, ax, 0); m = p.shape[0] - n; mean = p.mean()
        t = 0.5 - 0.5 * np.cos(np.pi * (np.arange(m) + 0.5) / m); t = t.reshape((-1,) + (1,) * (p.ndim - 1))
        q = p[:n].copy(); a, b = p[:m] - mean, p[n:n + m] - mean
        q[:m] = mean + (a * t + b * (1 - t)) / np.sqrt(t * t + (1 - t) ** 2)
        p = np.moveaxis(q, 0, ax)
    return p


def blur(a, r):
    f = np.fft.rfft2(a); y = np.fft.fftfreq(a.shape[0])[:, None]; x = np.fft.rfftfreq(a.shape[1])[None]
    return np.fft.irfft2(f * np.exp(-2 * (np.pi * r) ** 2 * (x * x + y * y)), a.shape)


def surf(a, x, y, px, gain, broad):
    """The square of px pixels at x, y (one repeat) with a margin, its broad blotches kept to `broad`, round 0.5."""
    m = px // 5; t = wrap(a[y:y + px + m, x:x + px + m], px)
    e = 16   # (wrapped round before it is enlarged: the edge is enlarged like any other place)
    im = Image.fromarray(np.pad(t, e, mode="wrap").astype(np.float32))
    t = np.asarray(im.resize((N, N), Image.BICUBIC, box=(e, e, e + px, e + px)), np.float64)
    t = t / t.mean(); low = blur(t, 90.0); t = 1 + ((t - low) + (low - low.mean()) * broad) * gain
    return np.clip(0.5 * t, 0.02, 1.0)


def main():
    src, out = sys.argv[1], sys.argv[2]
    f = lambda k: lin(os.path.join(src, k, k + "_BaseColor.png"))
    wall, ceil, floor = f("Wall_01"), f("Ceiling"), f("Floor")
    r = surf(wall, 40, 60, 614, 1.15, 0.55); g = surf(ceil, 120, 90, 614, 0.85, 0.2); b = surf(floor, 60, 60, 614, 1.7, 0.6)
    c1, c2 = surf(wall, 300, 200, 410, 1.0, 0.4), surf(ceil, 420, 300, 410, 1.0, 0.7)
    a = np.clip(0.5 + (c1 - 0.5) * 0.8 + np.minimum(c2 - 0.5, 0) * 0.9, 0.02, 1.0); a = np.clip(a * 0.5 / a.mean(), 0, 1)
    s = np.dstack([r, g, b, a]); os.makedirs(out, exist_ok=True)
    Image.fromarray((s * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(out, "deck_room.png"))
    for n, c in zip("RGBA", (r, g, b, a)):
        e = [abs(c[0] - c[-1]).mean(), abs(c[:, 0] - c[:, -1]).mean()]; i = [abs(np.diff(c, axis=0)).mean(), abs(np.diff(c, axis=1)).mean()]
        print(f"{n}: mean {c.mean():.3f} spread {c.std():.3f}; step at the wrap / inside: {e[0]:.4f}/{i[0]:.4f} down, {e[1]:.4f}/{i[1]:.4f} across")
    if "--check" in sys.argv:
        d = sys.argv[sys.argv.index("--check") + 1]; os.makedirs(d, exist_ok=True)
        w = Image.new("L", (4 * 600, 1200))
        for k, c in enumerate((r, g, b, a)):
            im = Image.fromarray((np.clip(c, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))
            t3 = np.tile(np.asarray(im.resize((200, 200), Image.LANCZOS)), (3, 3)); t8 = np.tile(np.asarray(im.resize((75, 75), Image.LANCZOS)), (8, 8))
            w.paste(Image.fromarray(t3), (k * 600, 0)); w.paste(Image.fromarray(t8), (k * 600, 600))
        w.save(os.path.join(d, "deck_room_repeat.png"))


main()

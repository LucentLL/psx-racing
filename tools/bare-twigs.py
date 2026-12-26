"""
THE BEECHES' BARE TWIGS (winter145): the leaf sheet the stages' and the city's broadleaves wear in winter and in snow.

What stood there (Gen/T_beech_atlas_bare.png, 11-08) is the autumn sheet with every leaf's outline kept and half of its texels
thrown out: a few metres off, the mips make a dark brown leaf of each again, and a "bare" wood in February stood in leaf.
Here the leaves are gone. What is left are the winter sheet's own twigs, and in the room each leaf spray took, finer twigs
grown off them (space colonisation: a twig's tip goes to the free room nearest to it, forking as it goes), thinner toward the
tip. The same layout and size, so every tree and its far card fit as they are.

    python tools/bare-twigs.py <Unity project>        writes Assets/StoreAssets/NMForest/Gen/T_beech_atlas_twigs.png and its smaller
                                                      sizes side by side, T_beech_atlas_twigs_mips.png; the same for
                                                      the young red maples, sourwoods and dogwoods (T_RedMaple_twigs.png ..)
    python tools/bare-twigs.py <Unity project> x.png  writes only x.png, for a look

It reads the owner's store sheets, and what it writes is made from them: StoreAssets is not in the repo, nor may this file go
there. PSXRacingBuilder.EnsureWinterTrees takes it up (without it the winter row has the old twigs). Needs Pillow and numpy.
"""
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

S = 2048                      # the sheet's side
STEP, KILL, REACH = 5.0, 4.6, 70.0   # px: a twig grows by, a room is taken at, and is seen from
ROOM = 6                      # px between free rooms
TWIG = np.array([116.0, 109.0, 102.0])   # sRGB, a grey winter twig, hardly warm, in even light


def boxes(p, r):
    """points into square bins of r px"""
    d = {}
    for i, (x, y) in enumerate(p):
        d.setdefault((int(x // r), int(y // r)), []).append(i)
    return d


def label(mask, step=2):
    """connected pieces (8 ways) of a mask, on a grid 'step' times coarser"""
    m = mask[::step, ::step]
    h, w = m.shape
    lab = np.zeros((h, w), np.int32)
    n = 0
    for y0, x0 in zip(*np.nonzero(m)):
        if lab[y0, x0]:
            continue
        n += 1
        st = [(y0, x0)]
        lab[y0, x0] = n
        while st:
            y, x = st.pop()
            for yy in range(max(0, y - 1), min(h, y + 2)):
                for xx in range(max(0, x - 1), min(w, x + 2)):
                    if m[yy, xx] and not lab[yy, xx]:
                        lab[yy, xx] = n
                        st.append((yy, xx))
    return lab


def grow(mask, r):
    return np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(2 * r + 1))) > 127


def shrink(mask, r):
    return np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(2 * r + 1))) > 127


def blur(a, r):
    """a box blur of 2r+1 px, edges held"""
    for ax in (0, 1):
        c = np.cumsum(np.pad(a, [(r + 1, r) if k == ax else (0, 0) for k in (0, 1)], mode="edge"), ax, dtype=np.float64)
        n = c.shape[ax]
        a = (np.take(c, range(2 * r + 1, n), ax) - np.take(c, range(0, n - 2 * r - 1), ax)) / (2 * r + 1)
    return a.astype(np.float32)


def sizes(dst, out, out_a, twig, bark, alpha, nodes, parent, load, gone, first, rng, cap=3.8):
    # THE SMALLER SIZES (12-26). Unity's own keep the cover by lifting the averaged alpha: the knots pass the cut and the thin lines
    # between them do not, so a bare crown 60 ft off stood in black specks like small leaves, and a far one had no twigs at all. Here
    # every size is drawn from the twigs themselves: fewer, picked by lot (a size's twigs are all in the finer one too, so none springs
    # up between two), but each whole from its limb to its tip and a texel wide (1.6 was tried: the same flicker while driving, and thick short dashes in the crown), as many as give the full size's cover.
    n = len(nodes)
    kids = np.zeros(n, int)
    for i in range(first, n):
        if not gone[i]:
            kids[parent[i]] += 1
    tips = np.array([i for i in range(first, n) if not gone[i] and kids[i] == 0])
    tips = tips[rng.permutation(len(tips))]
    rank = np.full(n, len(tips))
    for q, i in enumerate(tips):               # (the first tip that needs a piece: it is drawn when so many tips are)
        while i >= first and rank[i] > q:
            rank[i] = q
            i = parent[i]
    want = (out_a[~bark] > 0.33).mean()
    chain, x0, report = Image.new("RGBA", (S, S // 2)), 0, []
    k = 1
    while S >> k >= 1:
        T, F = S >> k, 1 << k
        stand = twig.reshape(T, F, T, F).mean((1, 3))
        wood = bark.reshape(T, F, T, F).mean((1, 3)) > 0.5
        lift = 1.0
        if T >= 16:                            # the standing twigs: whole too, but never more than half of the cover
            for lift in np.geomspace(3.2, 1.0, 12):
                if ((stand * lift)[~wood] > 0.33).mean() <= want * 0.5:
                    break
        stand = np.minimum(stand * lift, 1.0)
        got = stand
        if T >= 32:
            Q = 4
            def draw(count):
                b = Image.new("L", (T * Q, T * Q), 0)
                d = ImageDraw.Draw(b)
                for i in np.nonzero(rank < count)[0]:
                    w = max(min(1.7 + 0.30 * np.sqrt(load[i]), cap) / F, 1.12)
                    p, q = nodes[parent[i]], nodes[i]
                    d.line([p[0] * Q / F, p[1] * Q / F, q[0] * Q / F, q[1] * Q / F], fill=255, width=max(1, int(round(w * Q))))
                return np.maximum(stand, np.asarray(b.resize((T, T), Image.BOX)).astype(np.float32) / 255.0)
            lo, hi = 0, len(tips)
            while hi - lo > max(1, len(tips) // 400):
                mid = (lo + hi) // 2
                if (draw(mid)[~wood] > 0.33).mean() < want:
                    lo = mid
                else:
                    hi = mid
            got = draw(hi)
            report.append(f"{T}: {hi} tips, cover {(got[~wood] > 0.33).mean():.3f}")
        elif T >= 2:                           # too small for a line: the cover alone
            f = np.sort(got[~wood])[::-1] if (~wood).any() else np.array([1.0])
            got = np.minimum(got * 0.33 / max(f[min(len(f) - 1, int(len(f) * want))], 1e-3), 1.0)
        ca = np.maximum(out_a, 0.004)[..., None]
        col = (out * ca).reshape(T, F, T, F, 3).sum((1, 3)) / ca.reshape(T, F, T, F, 1).sum((1, 3))
        got = np.where(wood, alpha.reshape(T, F, T, F).mean((1, 3)), got)
        chain.paste(Image.fromarray(np.dstack([col.clip(0, 255), got * 255.0]).round().astype(np.uint8), "RGBA"), (x0, 0))
        x0 += T
        k += 1
    chain.save(dst[:-4] + "_mips.png")
    print("smaller sizes: " + "; ".join(report))


def main(project):
    base = os.path.join(project, "Assets", "StoreAssets", "NMForest")
    rng = np.random.default_rng(145)
    win = Image.open(os.path.join(base, "Trees", "T_beech_atlas_winter_BC_M.png")).convert("RGBA")
    a = np.asarray(win).astype(np.float32)
    al = a[..., 3:4] / 255.0
    pre = np.concatenate([a[..., :3] * al, al * 255.0], -1)
    pre = pre.reshape(S, a.shape[0] // S, S, a.shape[1] // S, 4).mean((1, 3))
    alpha = pre[..., 3] / 255.0
    rgb = pre[..., :3] / np.maximum(alpha[..., None], 1e-3)
    # the held leaves: coloured, and wider than any twig
    mx, mn = rgb.max(-1), rgb.min(-1)
    sat = (mx - mn) / np.maximum(mx, 1)
    col = (alpha > 0.3) & (sat > 0.36) & (mx > 70)
    solid = shrink(alpha > 0.3, 4)            # (what is still there 4 px in is a leaf, or one of the few thick limbs: those are grey)
    solid &= blur(np.where(alpha > 0.3, sat, 0).astype(np.float32), 4) > 0.34
    solid[:, : S * 34 // 1000] = False        # (the strip of trunk bark down the left side)
    leaves = grow(solid, 9) & (alpha > 0.02)
    leaves |= grow(shrink(grow(col, 1), 3), 5) & (alpha > 0.02)
    leaves[:, : S * 34 // 1000] = False
    twig = np.where(leaves, 0.0, alpha)
    # (pale scraps of a leaf's edge that no twig holds: cream specks in the crown)
    bits = np.repeat(np.repeat(label(twig > 0.25), 2, 0), 2, 1)
    size = np.bincount(bits.ravel())
    light = np.bincount(bits.ravel(), rgb.mean(-1).ravel()) / np.maximum(size, 1)
    scrap = (size < 1400) & (light > 105)
    scrap[0] = False
    twig = np.where(grow(scrap[bits], 2), 0.0, twig)
    bark = np.zeros((S, S), bool)
    bark[:, : S * 34 // 1000] = True
    # the room the leaves took: the old bare sheet's outlines, closed
    old = np.asarray(Image.open(os.path.join(base, "Gen", "T_beech_atlas_bare.png")).convert("RGBA").resize((S, S)))[..., 3] > 60
    room = shrink(grow(old, 3), 3) & ~bark
    lab = label(grow(room | (twig > 0.3), 3) & ~bark)
    at = lambda p: lab[np.minimum(p[:, 1].astype(int) // 2, S // 2 - 1), np.minimum(p[:, 0].astype(int) // 2, S // 2 - 1)]
    # the twigs that stand, a point every few px, and the free rooms
    ys, xs = np.nonzero((twig > 0.45) & ~bark)
    keep = rng.permutation(len(xs))[: len(xs) // 6]
    node = np.stack([xs[keep], ys[keep]], 1).astype(np.float32)
    g = np.stack(np.meshgrid(np.arange(ROOM / 2, S, ROOM), np.arange(ROOM / 2, S, ROOM)), -1).reshape(-1, 2)
    g = (g + rng.uniform(-0.45, 0.45, g.shape) * ROOM).clip(0, S - 1).astype(np.float32)
    free = g[room[g[:, 1].astype(int), g[:, 0].astype(int)]]
    nl, fl = at(node), at(free)
    # (a spray with no twig of its own under it - a lone leaf on the sheet - starts from its lowest point)
    for l in np.unique(fl):
        if l and not (nl == l).any():
            q = free[fl == l]
            node = np.vstack([node, q[np.argmax(q[:, 1])][None]])
            nl = np.append(nl, l)
    parent = [-1] * len(node)
    nodes, labs = [tuple(p) for p in node], list(nl)
    first = len(nodes)
    alive = np.ones(len(free), bool)
    near_d, near_i = np.full(len(free), 1e9), np.full(len(free), -1)
    fresh = list(range(len(nodes)))
    fbin = boxes(free, REACH)
    for turn in range(90):
        for i in fresh:                      # only a new tip can be nearer than what a room knows
            x, y = nodes[i]
            bx, by = int(x // REACH), int(y // REACH)
            for cx in (bx - 1, bx, bx + 1):
                for cy in (by - 1, by, by + 1):
                    for f in fbin.get((cx, cy), ()):
                        if alive[f] and fl[f] == labs[i]:
                            d = (free[f][0] - x) ** 2 + (free[f][1] - y) ** 2
                            if d < near_d[f]:
                                near_d[f], near_i[f] = d, i
        alive &= near_d > KILL * KILL
        pull = {}
        for f in np.nonzero(alive & (near_d < REACH * REACH))[0]:
            i = near_i[f]
            v = free[f] - np.array(nodes[i])
            pull.setdefault(i, []).append(v / (np.linalg.norm(v) + 1e-6))
        if not pull:
            break
        fresh = []
        for i, v in pull.items():
            d = np.sum(v, 0) + rng.normal(0, 0.35, 2)
            d /= np.linalg.norm(d) + 1e-6
            if parent[i] >= 0:                # (a twig keeps some of its way)
                w = np.array(nodes[i]) - np.array(nodes[parent[i]])
                d = d + 0.8 * w / (np.linalg.norm(w) + 1e-6)
                d /= np.linalg.norm(d) + 1e-6
            q = np.array(nodes[i]) + d * STEP
            if not (0 <= q[0] < S and 0 <= q[1] < S):
                continue
            nodes.append((float(q[0]), float(q[1])))
            labs.append(labs[i])
            parent.append(i)
            fresh.append(len(nodes) - 1)
        if not fresh:
            break
    # NO COMB (12-26): twigs grown at an even spacing into the same room stand parallel. Every side twig (what leaves a standing twig,
    # and what leaves a grown one) has its own length and its own slow bend, one in twelve is not there
    n = len(nodes)
    pos = np.array(nodes, np.float32)
    kids = np.zeros(n, int)
    for i in range(first, n):
        kids[parent[i]] += 1
    gone, age, turn_, bend, end = np.zeros(n, bool), np.zeros(n), np.zeros(n), np.zeros(n), np.full(n, 1e9)
    out_at = pos.copy()
    seen = np.zeros(n, int)
    for i in range(first, n):
        k = parent[i]
        side = k < first or (kids[k] > 1 and seen[k] > 0)
        seen[k] += 1
        if gone[k] or age[k] >= end[k] or (side and rng.random() < 0.08):
            gone[i] = True
            continue
        if side:
            age[i], turn_[i], bend[i], end[i] = 1, rng.normal(0, 0.24), rng.normal(0, 0.022), rng.uniform(7, 40)
        else:
            age[i], turn_[i], bend[i], end[i] = age[k] + 1, turn_[k] + bend[k] + rng.normal(0, 0.06), bend[k], end[k]
        v = pos[i] - pos[k]
        c, q = np.cos(turn_[i]), np.sin(turn_[i])
        out_at[i] = out_at[k] + np.array([c * v[0] - q * v[1], q * v[0] + c * v[1]]) * (1.0 if not side else rng.uniform(0.8, 1.3))
    nodes = [tuple(p) for p in out_at]
    # how much hangs on each piece: its thickness
    load = np.ones(len(nodes))
    for i in range(len(nodes) - 1, first - 1, -1):
        if not gone[i]:
            load[parent[i]] += load[i]
    K = 3
    big = Image.new("L", (S * K, S * K), 0)
    dr = ImageDraw.Draw(big)
    for i in range(first, len(nodes)):
        if gone[i]:
            continue
        w = min(1.7 + 0.30 * np.sqrt(load[i]), 3.8)
        p, q = nodes[parent[i]], nodes[i]
        dr.line([p[0] * K, p[1] * K, q[0] * K, q[1] * K], fill=255, width=max(3, int(round(w * K))))
    fine = np.asarray(big.resize((S, S), Image.BOX)).astype(np.float32) / 255.0
    # the colours: the winter sheet's twigs lifted to a dry grey-brown, the new ones the same with a little of each
    tone = np.asarray(Image.fromarray(rng.integers(0, 255, (S // 16, S // 16), dtype=np.uint8)).resize((S, S), Image.BICUBIC)).astype(np.float32) / 255.0 - 0.5
    new = TWIG * (1.0 + 0.36 * tone[..., None])
    lum = rgb.mean(-1, keepdims=True)
    m = (twig > 0.4) & ~bark
    own = lum / max(lum[m].mean(), 1.0) * TWIG * 0.94
    own = 0.6 * own + 0.4 * rgb * (TWIG.mean() / max(lum[m].mean(), 1.0))
    own = np.minimum(own, 165.0)               # (no white bud: a mip makes a spark of it)
    out_a = np.maximum(twig, fine)
    out = np.where((twig >= fine)[..., None], own, new)
    out[bark], out_a[bark] = rgb[bark], alpha[bark]
    # colour under the clear texels too (what a mip mixes in)
    c, wgt = out * out_a[..., None], out_a.copy()
    for r in (2, 6, 18):
        bc, bw = np.stack([blur(c[..., k], r) for k in range(3)], -1), blur(wgt, r)
        hole = out_a < 0.02
        out = np.where((hole & (bw > 1e-3))[..., None], bc / np.maximum(bw, 1e-3)[..., None], out)
    out = np.where(out_a[..., None] < 0.02, np.where(out.sum(-1, keepdims=True) < 30, TWIG, out), out)
    im = Image.fromarray(np.dstack([out.clip(0, 255), out_a * 255.0]).round().astype(np.uint8), "RGBA")
    dst = os.path.join(base, "Gen", "T_beech_atlas_twigs.png")
    if len(sys.argv) > 2:                      # (a look first: python tools/bare-twigs.py <project> <other file>)
        dst = sys.argv[2]
    im.save(dst)
    sizes(dst, out, out_a, twig, bark, alpha, nodes, parent, load, gone, first, rng)
    sil = room & ~bark
    print(f"{dst}: {len(nodes) - first} twig pieces grown on {first} points; in the leaves' room {(out_a[sil] > 0.33).mean():.2f} is twig "
          f"(the old sheet {old[sil].mean():.2f}); the sheet's cover {(out_a > 0.33).mean():.3f}")


def saplings(project, look=None):
    """THE YOUNG MAPLES, SOURWOODS AND DOGWOODS: their winter sheet (Codex's) holds five or six brown leaves on every sprig, a brown haze
    under a whole mountain wood in February; those three stand bare in winter. The same sixteen sprigs drawn anew without a leaf: each
    from its own foot to its own tip, side twigs in pairs (sourwood: by turns), fine twigs on them."""
    for g, name in enumerate(("RedMaple", "Sourwood", "FloweringDogwood")):
        src = os.path.join(project, "Assets", "RoadsidePlants", "Textures", name + "_Leaves_Winter_overhaul1_hd.png")
        if not os.path.exists(src):
            print("no", src)
            continue
        rng = np.random.default_rng(1450 + g)
        im = np.asarray(Image.open(src).convert("RGBA").resize((S, S), Image.BOX)).astype(np.float32)
        nodes, parent, C = [], [], S // 4

        def line(start, way, length, curl, wob, at=-1):
            """a twig as nodes STEP px apart; curl turns it toward the sprig's own up (px-1), returns its nodes"""
            p, v, got = np.array(start, float), np.array(way, float), []
            for k in range(max(2, int(length / STEP))):
                v = v / np.linalg.norm(v)
                v = v + np.array([0.0, -1.0]) * curl + np.array([-v[1], v[0]]) * rng.normal(0, wob)
                p = p + v / np.linalg.norm(v) * STEP
                nodes.append((float(p[0]), float(p[1])))
                parent.append(at)
                at = len(nodes) - 1
                got.append(at)
            return got

        feet = []
        for cy in range(4):
            for cx in range(4):
                a = im[cy * C: (cy + 1) * C, cx * C: (cx + 1) * C, 3] > 110
                ys, xs = np.nonzero(a)
                foot = np.array([xs[ys > ys.max() - 6].mean() + cx * C, ys.max() + cy * C], float)
                mid = ys.min() + 0.25 * (ys.max() - ys.min())
                top = np.array([np.median(xs[np.abs(ys - mid) < 0.12 * C]) + cx * C, ys.min() + 8 + cy * C], float)
                feet.append((foot, top, cx, cy))
        for foot, top, cx, cy in feet:          # (the feet first: a node without a parent)
            nodes.append(tuple(foot))
            parent.append(-1)
        first = len(nodes)
        for q, (foot, top, cx, cy) in enumerate(feet):
            h = np.linalg.norm(top - foot)
            stem = line(foot, top - foot, h, 0.0, 0.02, q)
            turn = rng.integers(0, 2)
            for k, t in enumerate(np.linspace(0.13, 0.93, 9)):
                i = stem[min(len(stem) - 1, int(t * len(stem)))]
                for side in ((-1, 1) if name != "Sourwood" else ((-1, 1)[(k + turn) % 2],) * 2):
                    if rng.random() < 0.10:
                        continue
                    lng = h * 0.44 * (1.0 - 0.62 * t) * rng.uniform(0.62, 1.12)
                    ang = np.radians(rng.uniform(48, 70))
                    k2 = max(q + 0, i - (int(rng.integers(2, 7)) if name == "Sourwood" and side == 1 else 0))
                    limb = line(nodes[k2], (side * np.sin(ang), -np.cos(ang)), lng, rng.uniform(0.006, 0.020), 0.05, k2)
                    for u in np.arange(0.28, 0.95, rng.uniform(0.17, 0.26)):
                        w = limb[min(len(limb) - 1, int(u * len(limb)))]
                        b = np.array(nodes[w]) - np.array(nodes[parent[w]])
                        s2 = (-1, 1)[int(rng.integers(0, 2))]
                        an = s2 * np.radians(rng.uniform(32, 58))
                        d = (np.cos(an) * b[0] - np.sin(an) * b[1], np.sin(an) * b[0] + np.cos(an) * b[1])
                        line(nodes[w], d, lng * rng.uniform(0.16, 0.42) * (1.1 - 0.6 * u), 0.012, 0.06, w)
        nodes = [(min(max(x, 1.0), S - 2.0), min(max(y, 1.0), S - 2.0)) for x, y in nodes]
        load = np.ones(len(nodes))
        for i in range(len(nodes) - 1, first - 1, -1):
            load[parent[i]] += load[i]
        load *= 0.6
        K, big = 3, Image.new("L", (S * 3, S * 3), 0)
        dr = ImageDraw.Draw(big)
        for i in range(first, len(nodes)):
            w, p, q = min(1.7 + 0.30 * np.sqrt(load[i]), 8.0), nodes[parent[i]], nodes[i]
            dr.line([p[0] * K, p[1] * K, q[0] * K, q[1] * K], fill=255, width=max(3, int(round(w * K))))
        out_a = np.asarray(big.resize((S, S), Image.BOX)).astype(np.float32) / 255.0
        tone = np.asarray(Image.fromarray(rng.integers(0, 255, (S // 16, S // 16), dtype=np.uint8)).resize((S, S), Image.BICUBIC)).astype(np.float32) / 255.0 - 0.5
        out = TWIG * np.array([(1.04, 0.95, 0.92), (1.0, 0.97, 0.90), (0.98, 1.0, 0.98)][g]) * (1.0 + 0.36 * tone[..., None])
        none = np.zeros((S, S), np.float32)
        dst = os.path.join(project, "Assets", "StoreAssets", "NMForest", "Gen", "T_" + name + "_twigs.png")
        if look:
            dst = look[:-4] + "_" + name + ".png"
        Image.fromarray(np.dstack([out.clip(0, 255), out_a * 255.0]).round().astype(np.uint8), "RGBA").save(dst)
        sizes(dst, out, out_a, none, none > 1, none, nodes, parent, load, np.zeros(len(nodes), bool), first, rng, 8.0)
        print(f"{dst}: {len(nodes) - first} twig pieces, cover {(out_a > 0.33).mean():.3f} (Codex's winter sheet {(im[..., 3] > 84).mean():.3f})")


if __name__ == "__main__":
    saplings(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
    if "PSX_TWIGS_SAPLINGS" not in os.environ:
        main(sys.argv[1])

# Train the aerial paved/unpaved test (logistic regression on colour + texture) on pixels whose truth is
# known well enough: the game's road interiors and mapped lots (paved) against the open ground of highway
# verges and interchange infields (unpaved by the kind's definition). Places split in two: fit on one half,
# report hit / false-alarm rates on the other (used for the Rogan-Gladen correction in the scorecard).
import os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import score
from score import load_bin, aerial_on_grid, dilate, feats

run = sys.argv[1]
H = os.path.dirname(os.path.abspath(__file__))
if os.path.exists(score.WFILE): os.remove(score.WFILE)
sets = {0: ([], []), 1: ([], [])}
for k, line in enumerate(open(os.path.join(run, 'places.tsv')).read().splitlines()[1:]):
    pid, kind = line.split('\t')[:2]
    W, Hh, x0, z0, (old, new, bk, fr) = load_bin(os.path.join(run, 'places', pid + '.bin'))
    rgb = aerial_on_grid(os.path.join(H, 'aerials', pid + '.jpg'), W, Hh, x0, z0)
    lum = rgb[..., :3].mean(-1)
    road = old == 4
    core = road & ~dilate(~road, 3) & (lum >= 40)
    lot = (old == 2) & ~dilate(old != 2, 2) & (lum >= 40)
    P, N = sets[k % 2]
    P.append(rgb[core | lot])
    if kind in ('highway_verge', 'interchange'):
        openm = ~dilate(road, 5) & ~dilate(bk != 0, 2) & (old != 2) & (lum >= 40)
        N.append(rgb[openm])


def xy(s):
    P = np.concatenate(s[0]); N = np.concatenate(s[1])
    rng = np.random.default_rng(1)
    P = P[rng.choice(len(P), min(len(P), 60000), replace=False)]; N = N[rng.choice(len(N), min(len(N), 60000), replace=False)]
    X = feats(np.concatenate([P, N])); y = np.concatenate([np.ones(len(P)), np.zeros(len(N))])
    return X, y


X, y = xy(sets[0]); Xt, yt = xy(sets[1])
w = np.zeros(X.shape[1])
for it in range(3000):
    p = 1 / (1 + np.exp(-(X @ w)))
    w -= 0.5 * (X.T @ (p - y) / len(y) + 1e-4 * w)
pt = 1 / (1 + np.exp(-(Xt @ w))) >= 0.5
tp = pt[yt == 1].mean(); fp = pt[yt == 0].mean()
print('held-out places: paved called paved %.2f, unpaved called paved %.2f' % (tp, fp))
np.save(score.WFILE, w)
open(os.path.join(H, 'aerial_rates.txt'), 'w').write(f"{tp} {fp}\n")

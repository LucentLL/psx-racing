"""Reads what Editor/MusicPlayCheck recorded: the numbers, the WAV of the run and the picture.

    python tools/music/read_capture.py <capture folder> <folder with PLACEHOLDER_AMBIENT/_DNB/_FULL.wav>

The recording is what the mixer took from each source AFTER its volume, placed by the sound card's clock
(Editor/MusicTap.cs): the WAV written here is the sum of the two, as it would have been heard.
Checked against the master files: where each layer is in its file, sample for sample, ten times a second.
"""
import csv, glob, os, struct, sys
import numpy as np

SR = 48000


def wav24(path):
    b = open(path, 'rb').read()
    i = b.index(b'data') + 8
    raw = np.frombuffer(b[i:i + (len(b) - i) // 6 * 6], np.uint8).reshape(-1, 3)
    v = (raw[:, 0].astype(np.int32) | raw[:, 1].astype(np.int32) << 8 | raw[:, 2].astype(np.int8).astype(np.int32) << 16)
    return v.reshape(-1, 2) / 8388608.0


def place(x, ref, guess, reach):
    """where x is in ref (round the loop), within reach samples of guess: the offset with the best match, and the match"""
    n = len(ref)
    idx = (np.arange(-reach, len(x) + reach) + guess) % n
    r = ref[idx]
    size = 1 << int(np.ceil(np.log2(len(r) + len(x))))
    c = np.fft.irfft(np.fft.rfft(r, size) * np.conj(np.fft.rfft(x, size)), size)[: 2 * reach + 1]
    cum = np.concatenate([[0.0], np.cumsum(r ** 2)])
    c = c / np.sqrt((cum[len(x):len(x) + len(c)] - cum[:len(c)]) * (x ** 2).sum() + 1e-20)      # 1 = the same sound
    k = int(np.argmax(c))
    return k - reach, float(c[k])


def main():
    d, masters = sys.argv[1], sys.argv[2]
    rows = list(csv.DictReader(open(os.path.join(d, 'volumes.csv'))))
    t = np.array([float(r['t']) for r in rows])
    va = np.array([float(r['ambVol']) for r in rows])
    vt = np.array([float(r['topVol']) for r in rows])
    aa = np.array([int(r['ambAt']) for r in rows])
    moments = [r['moment'] for r in rows]
    dt = np.array([float(r['dtMs']) for r in rows])
    taps = sorted(glob.glob(os.path.join(d, 'tap*.f32')))
    x = [np.fromfile(p, np.float32).reshape(-1, 2).astype(np.float64) for p in taps[:2]]
    blocks = [np.loadtxt(p + '.blocks.csv', delimiter=',') for p in taps[:2]]
    n = min(len(x[0]), len(x[1]))
    x = [a[:n] for a in x]
    names = ['ambient', 'drums']
    say = []

    def out(s):
        say.append(s)
        print(s)

    first = int(np.argmax(np.abs(x[0]).max(1) > 1e-6))
    out('recorded %.1f s from the first sound; %d frames, longest frame %.0f ms at %.1f s (%s)' % (
        (n - first) / SR, len(rows), dt.max(), t[dt.argmax()], moments[dt.argmax()]))
    for k in range(2):
        b = blocks[k]
        step = np.diff(b[:, 0])
        late = np.diff(b[:, 1])
        out('%s: %d buffers of the mixer, its clock never stepped more than %.0f samples; longest wait between two buffers %.0f ms' % (
            names[k], len(b), step.max(), late.max() * 1000))
    # where each layer is in its master
    top_name = 'DNB' if os.path.exists(os.path.join(masters, 'PLACEHOLDER_DNB.wav')) else 'FULL'
    ref = [wav24(os.path.join(masters, 'PLACEHOLDER_AMBIENT.wav')).mean(1), wav24(os.path.join(masters, 'PLACEHOLDER_%s.wav' % top_name)).mean(1)]
    N = len(ref[0])
    w = 9600
    # the first window finds the place over the whole file, the rest stay within a tenth of a second of it
    base = first + SR // 2
    offs = [[], []]
    guess = None
    for k in range(2):
        X = x[k][base:base + w * 4].mean(1)
        if k == 0:
            o, m = place(X, ref[0], 0, N // 2)
            guess = (o - base) % N
    for i in range(first + 4800, n - w, SR // 10):
        for k in range(2):
            seg = x[k][i:i + w].mean(1)
            # (drums under -50 dB: too little is left of them to say where they are)
            if (seg ** 2).mean() < (1e-5 if k else 1e-16):
                offs[k].append((i, None, 0))
                continue
            o, m = place(seg, ref[k], (guess + i) % N, 2400)
            offs[k].append((i, o, m))
    good = [[(i, o, m) for i, o, m in q if o is not None and m > 0.8] for q in offs]
    # one look that says something else than the looks before and after it, which overlap it: a drum hit taken for
    # another one, not a layer that jumped and came back within a tenth of a second (said, not hidden)
    for k in range(2):
        g, keep = good[k], []
        for j, (i, o, m) in enumerate(g):
            near = [g[q][1] for q in (j - 1, j + 1) if 0 <= q < len(g) and abs(g[q][0] - i) <= SR // 5]
            if len(near) == 2 and min(abs(o - q) for q in near) > 200:
                out('%s: one look at %.2f s says %d samples, the looks before and after it %d and %d: not counted' % (names[k], i / SR, o, near[0], near[1]))
                offs[k] = [(a, b, c if a != i else 0) for a, b, c in offs[k]]
            else:
                keep.append((i, o, m))
        good[k] = keep
    for k in range(2):
        v = np.array([o for _, o, _ in good[k]])
        out('%s against its master file: %d places looked at, %d sure (median match %.3f); off by %d to %d samples' % (
            names[k], len(offs[k]), len(v), np.median([m for _, _, m in good[k]]), v.min(), v.max()))
    da = {i: o for i, o, _ in good[0]}
    dd = {i: o for i, o, _ in good[1]}
    both = [dd[i] - da[i] for i in dd if i in da]
    out('drums against ambient: %d places, %d to %d samples apart; the run went over the loop\'s turn %d time(s)' % (
        len(both), min(both), max(both), (n - first) // N))
    # holes: runs of digital silence in the ambient layer
    z = (np.abs(x[0][first:]).max(1) == 0).astype(np.int8)
    edges = np.flatnonzero(np.diff(np.concatenate([[0], z, [0]])))
    longest = int((edges[1::2] - edges[::2]).max()) if len(edges) else 0
    out('longest run of silence inside the ambient layer: %d samples' % longest)
    # clicks: the biggest single-sample step against the master's own
    s = np.abs(np.diff(x[0][first + 100:], axis=0)).max(1)
    at = first + 100 + int(s.argmax())
    out('biggest step from one sample to the next, ambient: %.4f in the recording (at %.2f s), %.4f x volume %.2f in the master' % (
        s.max(), at / SR, np.abs(np.diff(wav24(os.path.join(masters, 'PLACEHOLDER_AMBIENT.wav')), axis=0)).max(), va.max()))

    # the mix as heard
    a, b = x
    mix = a + b
    out('the music alone peaks at %.2f of full scale' % np.abs(mix).max())
    y = np.clip(np.round(mix * 32767), -32768, 32767).astype('<i2')
    p = os.path.join(d, 'music_run.wav')
    with open(p, 'wb') as f:
        raw = y.tobytes()
        f.write(b'RIFF' + struct.pack('<I', 36 + len(raw)) + b'WAVEfmt ' + struct.pack('<IHHIIHH', 16, 1, 2, SR, SR * 4, 4, 16) + b'data' + struct.pack('<I', len(raw)) + raw)
    out('wrote ' + p)
    np.savez_compressed(os.path.join(d, 'envelopes.npz'), **envelopes(a, b, t, va, vt, moments, dt, offs, guess))
    open(os.path.join(d, 'numbers.txt'), 'w').write('\n'.join(say) + '\n')


def envelopes(a, b, t, va, vt, moments, dt, offs, guess):
    h = 2400
    def rms(x):
        m = len(x) // h
        return np.sqrt((x[:m * h] ** 2).mean(1).reshape(m, h).mean(1))
    return dict(a=rms(a), b=rms(b), t=t, va=va, vt=vt, moments=np.array(moments), dt=dt,
                da=np.array([(i, o if o is not None else 99999, m) for i, o, m in offs[0]]), dd=np.array([(i, o if o is not None else 99999, m) for i, o, m in offs[1]]))


if __name__ == '__main__':
    main()

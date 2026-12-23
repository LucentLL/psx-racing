"""The PLACEHOLDER track of the soundtrack: made of arithmetic, no recording and no sample of anybody's in it.

    python tools/music/make_placeholder.py <out folder>        three 48 kHz 24-bit WAVs + the text file
    (then ffmpeg -i x.wav -c:a libvorbis -q:a 8 x.ogg for the three that live in Resources/Music)

32 bars at 170 BPM, F minor. PLACEHOLDER_AMBIENT: pads, a few bells, air. PLACEHOLDER_DNB: a programmed break,
its edits at the end of each eight bars, a bass. PLACEHOLDER_FULL = the two added, sample for sample, so the
three files are also the example of what the musician's files have to be: the same length, the same start, the
tails of the end running over into the start (everything here is rendered round a circle of N samples).

The game drops it from the list by itself once a real track is there (placeholder = yes in its text file).
"""
import os, struct, sys
import numpy as np

SR = 48000
BPM = 170.0
BARS = 32
BEAT = 60.0 / BPM
BAR = 4 * BEAT
N = int(round(BARS * BAR * SR))
rng = np.random.default_rng(199)


def midi(n):
    return 440.0 * 2.0 ** ((n - 69) / 12.0)


def put(buf, at_s, sig, l=1.0, r=1.0):
    """add a mono or stereo sound at a time, round the circle"""
    i = int(round(at_s * SR)) % N
    n = len(sig)
    st = sig if sig.ndim == 2 else np.stack([sig, sig], 1)
    st = st * np.array([l, r])
    while n > 0:
        k = min(n, N - i)
        buf[i:i + k] += st[:k]
        st = st[k:]
        n -= k
        i = 0


def spec(x, curve):
    """filter round the circle: curve(f) -> gain"""
    X = np.fft.rfft(x, axis=0)
    f = np.fft.rfftfreq(x.shape[0], 1.0 / SR)
    g = curve(f)
    return np.fft.irfft(X * (g[:, None] if x.ndim == 2 else g), x.shape[0], axis=0)


def lp(fc, order=2):
    return lambda f: 1.0 / np.sqrt(1.0 + (f / fc) ** (2 * order))


def hp(fc, order=2):
    return lambda f: 1.0 / np.sqrt(1.0 + (fc / np.maximum(f, 1e-3)) ** (2 * order))


def reverb(x, seconds, bright, seed):
    """a hall: decaying noise, round the circle, so the end's tail is in the start"""
    r = np.random.default_rng(seed)
    n = int(seconds * 1.6 * SR)
    t = np.arange(n) / SR
    ir = r.standard_normal((n, 2)) * np.exp(-6.9 * t / seconds)[:, None]
    ir[: int(0.012 * SR)] *= np.linspace(0, 1, int(0.012 * SR))[:, None]
    full = np.zeros((N, 2))
    full[:n] = ir
    full = spec(full, lambda f: lp(bright, 1)(f) * hp(180, 1)(f))
    full /= np.sqrt((full ** 2).sum(0))
    return np.fft.irfft(np.fft.rfft(x, axis=0) * np.fft.rfft(full, axis=0), N, axis=0)


def saw(freq, n, phase, top=5500):
    """band-limited; what is above `top` would be filtered away anyway"""
    t = np.arange(n) / SR
    out = np.zeros(n)
    for k in range(1, int(max(1, top // freq)) + 1):
        out += np.sin(2 * np.pi * (k * freq * t + k * phase)) / k
    return out


# ------------------------------------------------------------------ ambient
CHORDS = [  # four bars each
    (41, [56, 60, 63, 67]),   # Fm9
    (37, [56, 60, 61, 65]),   # Dbmaj7
    (34, [56, 61, 65, 68]),   # Bbm7
    (36, [55, 58, 65, 70]),   # C7sus
    (41, [56, 60, 67, 72]),   # Fm9, opened up
    (37, [56, 60, 65, 68]),   # Dbmaj7
    (44, [55, 60, 63, 67]),   # Abmaj7
    (39, [55, 58, 65, 70]),   # Eb add9
]


def ambient():
    dry = np.zeros((N, 2))
    pads = np.zeros((N, 2))
    seg = 4 * BAR
    for c, (root, notes) in enumerate(CHORDS):
        n = int((seg + 3.0) * SR)
        t = np.arange(n) / SR
        env = np.clip(t / 1.6, 0, 1) ** 1.5 * np.clip((seg + 3.0 - t) / 3.0, 0, 1) ** 1.5
        for note in notes:
            for d in (-7, -3, 2, 6):
                f = midi(note) * 2 ** (d / 1200.0)
                pan = 0.5 + 0.45 * np.sin(note * 1.7 + d)
                s = saw(f, n, rng.random()) * env * 0.045
                put(pads, c * seg, np.stack([s * np.cos(pan * np.pi / 2), s * np.sin(pan * np.pi / 2)], 1))
        low = np.sin(2 * np.pi * midi(root) * t) + 0.25 * np.sin(2 * np.pi * midi(root + 12) * t)
        put(pads, c * seg, low * env * 0.13)
    # the filter opens and closes once over the loop: two still filters, faded one into the other
    a, b = spec(pads, lp(520, 2)), spec(pads, lp(1900, 2))
    w = 0.5 - 0.5 * np.cos(2 * np.pi * (np.arange(N) / N * 2))
    pads = a * (1 - w)[:, None] + b * w[:, None]
    dry += pads

    # bells: a few notes, their echoes a dotted eighth apart from side to side
    bells = np.zeros((N, 2))
    tune = [(0, 79), (2.5, 75), (6, 72), (9.5, 77), (14, 75), (17, 80), (20.5, 79), (24, 72), (30, 75),
            (33, 84), (36.5, 79), (40, 75), (46, 77), (49, 79), (52.5, 75), (56, 82), (61, 79)]
    for beat, note in tune * 2:
        n = int(2.6 * SR)
        t = np.arange(n) / SR
        f = midi(note)
        s = np.sin(2 * np.pi * f * t + 1.6 * np.exp(-t * 5) * np.sin(2 * np.pi * f * 3.01 * t)) * np.exp(-t * 2.4)
        s[:48] *= np.linspace(0, 1, 48)
        s *= 0.075
        late = 64 if (beat, note) in bells_seen else 0
        bells_seen.add((beat, note))
        for e in range(5):
            side = e % 2
            put(bells, (beat + late + e * 0.75) * BEAT, s * 0.55 ** e, 0.85 if side == 0 else 0.35, 0.35 if side == 0 else 0.85)
    dry += bells

    air = spec(rng.standard_normal((N, 2)), lambda f: hp(2500, 1)(f) * lp(7000, 1)(f))
    slow = 0.6 + 0.4 * np.sin(2 * np.pi * np.arange(N) / N * 6)
    dry += air / np.abs(air).max() * 0.02 * slow[:, None]
    wet = reverb(spec(dry, hp(150, 1)), 4.2, 4200, 7)
    return dry * 0.8 + wet * 0.55


bells_seen = set()


# ------------------------------------------------------------------ drums
def env(n, decay):
    return np.exp(-np.arange(n) / SR / decay)


def kick():
    n = int(0.34 * SR)
    t = np.arange(n) / SR
    f = 47 + 150 * np.exp(-t * 42)
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(n, 0.105)
    s[: int(0.004 * SR)] += rng.standard_normal(int(0.004 * SR)) * 0.35
    return np.tanh(s * 1.8) * 0.9


def noise_band(n, lo, hi):
    x = rng.standard_normal(n)
    X = np.fft.rfft(x)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    return np.fft.irfft(X * hp(lo, 2)(f) * lp(hi, 2)(f), n)


def snare(pitch=1.0):
    n = int(0.26 * SR)
    t = np.arange(n) / SR
    body = np.sin(2 * np.pi * 205 * pitch * t * (1 + 0.25 * np.exp(-t * 60))) * env(n, 0.055)
    body += 0.6 * np.sin(2 * np.pi * 338 * pitch * t) * env(n, 0.035)
    hiss = noise_band(n, 1400 * pitch, 9500) * env(n, 0.075)
    crack = noise_band(n, 3500, 14000) * env(n, 0.012)
    return np.tanh((body * 0.75 + hiss * 1.0 + crack * 0.9) * 1.5) * 0.75


def hat(decay):
    n = int(max(0.05, decay * 5) * SR)
    t = np.arange(n) / SR
    metal = sum(np.sign(np.sin(2 * np.pi * f * t + p)) for f, p in ((3217, 0.1), (4183, 1.2), (5431, 2.0), (6871, 0.7), (8329, 2.9)))
    X = np.fft.rfft(metal * 0.12 + rng.standard_normal(n) * 0.5)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    return np.fft.irfft(X * hp(7000, 3)(f), n) * env(n, decay)


def drums():
    K, S, H, O = kick(), snare(), hat(0.018), hat(0.11)
    dry = np.zeros((N, 2))
    s16 = BEAT / 4
    # two bars, sixteenths: our own pattern; velocities 0..1
    kicks = [{0: 1.0, 5: 0.55, 10: 0.95}, {0: 0.95, 3: 0.5, 9: 0.6, 10: 0.9}, {0: 1.0, 6: 0.7, 10: 0.95}, {0: 0.9, 2: 0.7, 11: 0.9}]
    snares = [{4: 1.0, 7: 0.28, 9: 0.33, 12: 0.95, 15: 0.3}, {4: 0.95, 6: 0.22, 12: 1.0, 14: 0.4},
              {4: 1.0, 7: 0.33, 12: 0.95, 13: 0.25, 15: 0.42}, {4: 0.95, 9: 0.35, 12: 1.0, 14: 0.5, 15: 0.3}]
    last_kicks = []

    def hit(at, snd, vel, pan=0.0):
        put(dry, at, snd * vel, 1.0 - max(0.0, pan), 1.0 + min(0.0, pan))

    for bar in range(BARS):
        t0 = bar * BAR
        p = bar % 4
        edit = bar % 8 == 7                       # the last bar of eight is cut up
        for step in range(16):
            swing = 0.0065 if step % 2 else 0.0    # behind the beat, a few milliseconds
            hum = rng.normal(0, 0.0012)
            at = t0 + step * s16 + swing + hum
            if edit and step >= 8:
                continue
            v = kicks[p].get(step, 0)
            if v:
                hit(at, K, v)
                last_kicks.append(at)
            v = snares[p].get(step, 0)
            if v:
                hit(at, S, v, 0.06)
            if step % 2 == 0 or rng.random() < 0.35:
                hit(at, H, (0.24 if step % 4 == 2 else 0.15) * rng.uniform(0.8, 1.1), 0.25)
            if step in (6, 14) and p != 1:
                hit(at, O, 0.15, -0.3)
        if edit:
            # the cut: the break's own pieces, repeated faster and faster, the last ones climbing
            kind = (bar // 8) % 4
            if kind in (0, 2):
                k = 0
                for div, count in ((8, 2), (16, 2), (32, 8), (64, 8)):
                    for _ in range(count):
                        at = t0 + 2 * BEAT + k
                        pitch = 1.0 + 0.5 * (k / (2 * BEAT)) ** 2
                        hit(at, snare(pitch)[: int(4.2 * BAR / 4 / div * 4 * SR) or 1], 0.5 + 0.45 * k / (2 * BEAT), 0.3 * (-1) ** count)
                        k += BAR / div
                    if k >= 2 * BEAT:
                        break
            else:
                for i, (d, v, snd) in enumerate([(0, 1.0, K), (1, 0.6, S), (1.5, 0.6, S), (2, 0.95, S), (3, 0.9, K), (3.5, 0.5, K), (4, 1.0, S),
                                                 (5, 0.5, S), (5.33, 0.55, S), (5.66, 0.6, S), (6, 0.9, S), (6.5, 0.6, S), (7, 0.8, K), (7.5, 0.95, S)]):
                    hit(t0 + 2 * BEAT + d * s16, snd, v * 0.95, 0.2 * (-1) ** i)
                    if snd is K:
                        last_kicks.append(t0 + 2 * BEAT + d * s16)
    room = reverb(dry, 0.38, 6500, 11)
    out = np.tanh((dry + room * 0.2) * 1.15)
    return out, last_kicks


def bass(kicks_at):
    out = np.zeros((N, 2))
    roots = [29, 25, 22, 24, 29, 25, 32, 27]
    pattern = [(0, 2.5), (2.75, 1.0), (4.5, 1.25), (6.0, 1.75)]    # beats, over two bars
    for c, root in enumerate(roots):
        note = root if root >= 24 else root + 12
        for two in range(2):
            for b, length in pattern:
                n = int(length * BEAT * SR)
                t = np.arange(n) / SR
                f = midi(note + (12 if (b == 4.5 and two == 1) else 0))
                g = np.clip(t / 0.006, 0, 1) * np.clip((n / SR - t) / 0.03, 0, 1)
                sub = np.sin(2 * np.pi * f * t) * 0.55
                l = saw(f * 1.004, n, 0.0, 1800) + saw(f * 0.9945, n, 0.37, 1800)
                r = saw(f * 1.006, n, 0.11, 1800) + saw(f * 0.9965, n, 0.52, 1800)
                X = np.stack([l, r], 1)
                F = np.fft.rfft(X, axis=0)
                fr = np.fft.rfftfreq(n, 1.0 / SR)
                X = np.fft.irfft(F * (lp(420, 2)(fr) * hp(90, 1)(fr))[:, None], n, axis=0) * 0.2
                put(out, c * 4 * BAR + two * 2 * BAR + b * BEAT, (X + sub[:, None]) * g[:, None] * 0.42)
    # the bass gives way to the kick; the pads do not (they are the ambient file's and must stay as they are)
    gap = np.zeros((N, 2))
    n = int(0.13 * SR)
    for at in kicks_at:
        put(gap, at, 0.7 * np.linspace(1, 0, n) ** 1.5)
    return np.tanh(out * 1.3) * (1 - np.clip(gap, 0, 0.8))


def write(path, x):
    y = np.clip(np.round(x * 8388607.0), -8388608, 8388607).astype(np.int32)
    raw = y.reshape(-1).astype('<i4').view(np.uint8).reshape(-1, 4)[:, :3].tobytes()
    with open(path, 'wb') as f:
        f.write(b'RIFF' + struct.pack('<I', 36 + len(raw)) + b'WAVEfmt ' + struct.pack('<IHHIIHH', 16, 1, 2, SR, SR * 6, 6, 24))
        f.write(b'data' + struct.pack('<I', len(raw)) + raw)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    os.makedirs(out, exist_ok=True)
    a = ambient()
    d, ks = drums()
    d = d * 0.62 + bass(ks) * 0.9
    a *= 0.42 / np.abs(a).max()
    d *= 0.80 / np.abs(d).max()
    full = a + d
    g = 10 ** (-1.2 / 20) / np.abs(full).max()
    a, d = a * g, d * g
    # rounded once: FULL is the sum of the two files as they are written
    a = np.round(a * 8388607.0) / 8388607.0
    d = np.round(d * 8388607.0) / 8388607.0
    for name, x in (('AMBIENT', a), ('DNB', d), ('FULL', a + d)):
        write(os.path.join(out, 'PLACEHOLDER_' + name + '.wav'), x)
        print(name, len(x), 'samples, peak %.2f dB, rms %.1f dB' % (20 * np.log10(np.abs(x).max()), 20 * np.log10(np.sqrt((x ** 2).mean()))))
    with open(os.path.join(out, 'PLACEHOLDER.txt'), 'w', newline='\r\n') as f:
        f.write('title = Placeholder\nartist = made by the game\nbpm = 170\nbeats per bar = 4\nplay in = everywhere\n'
                'drums in = 2\ndrums out = 4\nplaceholder = yes\n')


if __name__ == '__main__':
    main()

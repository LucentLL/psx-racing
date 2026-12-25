"""SOUNDS-1224: the owner's bought sound packs -> the game's own clips.

The packs may be used in games but not handed on, and this repo is public: nothing of them is committed. This script
takes the chosen recordings straight out of the .unitypackage files in Unity's download cache (read only), cuts them to
the event, makes them equally loud, builds loops without a seam and writes them to <Dest>/Assets/PSXRacing/Resources/SfxPack
(gitignored). Without a pack it says so and leaves with 3; the game would then play the sounds it had before (Scripts/PackSounds.cs).

    python tools/sound-packs.py <Dest project> [--cache <Asset Store-5.x folder>] [--check]

--check measures what is already staged and writes nothing. The last line and the exit code, for a build to go by:
    0  SOUNDS OK: 122 clips ...         1  SOUNDS FAILED ... (a bad clip)
    3  SOUNDS NOT STAGED: reason        (no pack, or one missing, or clips missing)
Files of a pack are data here: they are read as RIFF sample data and nothing else.
"""
import argparse, os, struct, sys, tarfile
try: import numpy as np
except ImportError: print("SOUNDS NOT STAGED: this Python has no numpy"); sys.exit(3)

SR = 44100
CACHE = os.path.join(os.environ.get("APPDATA", ""), "Unity", "Asset Store-5.x")
PACKS = {  # short name: the package, by its file name (the store's folders have moved before)
    "car": "Car Essential Sounds.unitypackage",
    "wheel": "Wheel Debris Sounds.unitypackage",
    "ui": "UI SFX Free Pack.unitypackage",
}

# ---- what is taken ---------------------------------------------------------------------------------------------
# game's name: (pack, "folder/file" end of the path in the pack, group, from s, to s)
# The class folders of the pack are the game's six car classes (PackSounds.ClassOf).
CLASSES = {"city1": "City_Car_1", "city2": "City_Car_2", "city3": "City_Car_3", "city4": "City_Car_4", "classic": "Classic_Car", "luxury": "Luxury_Car"}
TAKE = {}


def take(name, pack, path, group, a=0.0, b=None):
    TAKE[name] = (pack, path, group, a, b)


def cls(c, part, files, group, a=0.0, b=None):
    for i, f in enumerate(files):
        f, folder = (f, CLASSES[c]) if isinstance(f, str) else (f[1], CLASSES[f[0]])
        take(f"{c}_{part}_{i + 1}", "car", f"{folder}/{f}", group, a, b)


# doors: three takes a class, the ones that are one clean action
cls("city1", "open", ["Door_open_7", "Door_open_12", "Door_open_4"], "open")
cls("city1", "shut", ["Door_close_2", "Door_close_10", "Door_close_3"], "shut")
cls("city2", "open", ["Door_open_1", "Door_open_5", "Door_open_4"], "open")
cls("city2", "shut", ["Door_close_2", "Door_close_3", "Door_close_6"], "shut")
cls("city3", "open", ["Door_open_1", "Door_open_3", "Door_open_6"], "open")
cls("city3", "shut", ["Door_close_1", "Door_close_3", "Door_close_5"], "shut")
cls("city4", "open", ["Door_open_1", "Door_open_6", "Door_open_2"], "open")
cls("city4", "shut", ["Door_close_1", "Door_close_2", "Door_close_5"], "shut")
cls("classic", "open", ["Door_open_1", "Door_open_3", "Door_open_4"], "open")
cls("classic", "shut", ["Door_close_1", "Door_close_4", "Door_close_7"], "shut")
cls("luxury", "open", ["Door_open_1", "Door_open_2", "Door_open_8"], "open")
cls("luxury", "shut", ["Door_close_1", "Door_close_3", "Door_close_9"], "shut")
# hood and trunk
cls("city1", "hoodopen", ["Hood_open"], "open"); cls("city1", "hoodshut", ["Hood_close_1", "Hood_close_2"], "shut")
cls("city2", "hoodopen", ["Hood_open"], "open"); cls("city2", "hoodshut", ["Hood_close"], "shut")
cls("city3", "hoodopen", ["Hood_open_2"], "open", 0, 1.2); cls("city3", "hoodshut", ["Hood_close_1", "Hood_close_2"], "shut")
cls("city4", "hoodopen", ["Hood_open_3"], "open"); cls("city4", "hoodshut", ["Hood_close_1", "Hood_close_4"], "shut")
cls("classic", "hoodopen", ["Hood_open"], "open"); cls("classic", "hoodshut", ["Hood_close"], "shut")
cls("city1", "trunkopen", ["Trunk_open_4"], "open", 0, 0.95); cls("city1", "trunkshut", ["Trunk_close_1", "Trunk_close_3"], "shut")
cls("city2", "trunkopen", ["Trunk_open_2"], "open", 0, 1.1); cls("city2", "trunkshut", ["Trunk_close_1", "Trunk_close_2"], "shut", 0.55)
cls("city3", "trunkopen", ["Trunk_open_1"], "open", 0, 0.95); cls("city3", "trunkshut", ["Trunk_close_1", "Trunk_close_2"], "shut")
cls("city4", "trunkopen", ["Trunk_open_2"], "open"); cls("city4", "trunkshut", ["Trunk_close_1", "Trunk_close_2"], "shut")
cls("classic", "trunkopen", ["Trunk_open_2"], "open"); cls("classic", "trunkshut", ["Trunk_close_2"], "shut")
cls("luxury", "trunkopen", ["Trunk_open_1", "Trunk_open_2"], "open"); cls("luxury", "trunkshut", ["Trunk_close_1", "Trunk_close_3"], "shut")
# handbrake: pull = the fast ratchet of a yank at speed, set = tooth by tooth when it is parked, free = let down
cls("city1", "pull", ["Handbrake_up_4", "Handbrake_up_5"], "lever"); cls("city1", "set", ["Handbrake_up_3"], "lever"); cls("city1", "free", ["Handbrake_down_4", "Handbrake_down_5"], "lever")
cls("city2", "pull", ["Handbrake_up_2", "Handbrake_up_3"], "lever"); cls("city2", "set", ["Handbrake_up_5"], "lever"); cls("city2", "free", ["Handbrake_down_2", "Handbrake_down_3"], "lever")
cls("city3", "pull", ["Handbrake_up_3", "Handbrake_up_2"], "lever"); cls("city3", "set", ["Handbrake_up_1"], "lever"); cls("city3", "free", ["Handbrake_down_2", "Handbrake_down_3"], "lever")
cls("city4", "pull", ["Handbrake_up_3", "Handbrake_up_4"], "lever"); cls("city4", "set", ["Handbrake_up_1"], "lever"); cls("city4", "free", ["Handbrake_down_2", "Handbrake_down_3"], "lever")
cls("luxury", "pull", ["Handbrake_up_2", "Handbrake_up_4"], "lever"); cls("luxury", "set", ["Handbrake_up_1"], "lever"); cls("luxury", "free", ["Handbrake_down_1", "Handbrake_down_4"], "lever")
# the filler flap at a pump
take("flap_open_1", "car", "City_Car_3/Fuel_door_open_1", "flap"); take("flap_open_2", "car", "City_Car_3/Fuel_door_open_2", "flap")
take("flap_shut_1", "car", "City_Car_3/Fuel_door_close_1", "flap"); take("flap_shut_2", "car", "City_Car_3/Fuel_door_close_2", "flap")
# a hot exhaust ticking as it cools: fades out over its nine seconds
take("cooling", "car", "Other/Hot_muffler_sfx", "cooling", 0, 9.0)
# one wiper stroke, up and back (the game's stroke is 1.3 s; the recordings' is 1.36 s)
take("wipe_1", "car", "City_Car_4/Wipers_1", "wipe", 0.02, 1.36); take("wipe_2", "car", "City_Car_4/Wipers_3", "wipe", 0.02, 1.34); take("wipe_3", "car", "City_Car_4/Wipers_2", "wipe", 0.04, 1.40)
# the suspension taking a kerb, a joint, a landing
for i, n in enumerate((2, 4, 5, 7, 9, 12)):
    take(f"thump_{i + 1}", "car", f"Suspension/Suspension_{n}", "thump")
# stones thrown by a spinning wheel off the road
for i in range(4):
    take(f"stones_{i + 1}", "wheel", f"Car_Launch_{i + 1:02d}", "stones", 0, 4.0)
# menus: short, dry, mechanical (a 90s home computer has a mouse button and a beeper, no chimes)
take("ui_move", "ui", "button_press_699", "tick"); take("ui_click", "ui", "button_press_399", "click"); take("ui_back", "ui", "cancel_200", "click")
take("ui_no", "ui", "warning_1", "click"); take("ui_money", "ui", "coins_1", "money")

# how loud the loudest 50 ms of a group is, LUFS (K-weighted; a mono clip as one channel). The game's own synthesised
# sounds measured the same way: door opened -13, shut -13, the exhaust's ticking -19.
HIT = {"open": -15, "shut": -12, "lever": -14, "flap": -16, "cooling": -19, "wipe": -20, "thump": -12, "stones": -14, "tick": -20, "click": -16, "money": -16}
MONO = {"open", "shut", "lever", "flap", "cooling", "thump", "stones"}  # they come from a place on the car

# loops: (seconds of each recording laid end to end over crossfades, loudness LUFS, cut above Hz by dB)
LOOPS = {
    # tyres on tarmac at a town's pace: a dull even roll with the grain of the surface in it
    "roll_low": (["Car_Rolling_Moderate_11", "Car_Rolling_Moderate_13", "Car_Rolling_Moderate_15"], -16, None),
    # ... and at a highway's: a full roar
    "roll_high": (["Car_Rolling_Fast_02", "Car_Rolling_Fast_01", "Car_Rolling_Fast_03"], -13, None),
    # off the road: earth and small stones, uneven on purpose
    "roll_dirt": (["Car_Rolling_Moderate_04", "Car_Rolling_Slow_04", "Car_Rolling_Moderate_06", "Car_Rolling_Slow_11"], -15, (5000, 5)),
}
# loops as recorded, only made equally loud: the tyres' screech (sound2-1225, Scripts/Screech.cs), one for each way a tyre slips
WHOLE = {
    "scr_scrub": ("Tyre_Screech_3", -10),   # nearing the limit in a corner: the steadiest and least of a tone
    "scr_slide": ("Tyre_Screech_2", -10),   # sideways: the long howl
    "scr_lock": ("Tyre_Screech_4", -10),    # standing still under the brake
    "scr_spin": ("Tyre_Screech_1", -10),    # turning faster than the road: the highest (the game's old loop is this one)
}

EACH = 6.0


# ---- sound ----------------------------------------------------------------------------------------------------
def riff(b):
    assert b[:4] == b"RIFF", "not a wav"
    i, fmt, d = 12, None, None
    while i + 8 <= len(b):
        k, n = b[i:i + 4], struct.unpack("<I", b[i + 4:i + 8])[0]
        if k == b"fmt ":
            fmt = struct.unpack("<HHIIHH", b[i + 8:i + 24])
            if fmt[0] == 0xFFFE: fmt = (struct.unpack("<H", b[i + 32:i + 34])[0],) + fmt[1:]
        if k == b"data": d = b[i + 8:i + 8 + n]
        i += 8 + n + (n & 1)
    t, ch, sr, _, _, bits = fmt
    if t == 3: x = np.frombuffer(d[:len(d) // 4 * 4], "<f4").astype(float)
    elif bits == 16: x = np.frombuffer(d[:len(d) // 2 * 2], "<i2") / 32768.0
    elif bits == 24:
        a = np.frombuffer(d[:len(d) // 3 * 3], np.uint8).reshape(-1, 3).astype(np.int32)
        x = ((a[:, 0] | a[:, 1] << 8 | a[:, 2] << 16) << 8 >> 8) / 8388608.0
    elif bits == 32: x = np.frombuffer(d[:len(d) // 4 * 4], "<i4") / 2147483648.0
    else: raise Exception(f"{bits} bit")
    x = x[:len(x) // ch * ch].reshape(-1, ch)
    if sr != SR:  # none of the chosen files today; linear is enough for a one-off
        t = np.arange(int(len(x) * SR / sr)) * sr / SR
        x = np.stack([np.interp(t, np.arange(len(x)), x[:, c]) for c in range(ch)], 1)
    return x


def write(p, x):
    x = np.clip(x, -1, 1).reshape(len(x), -1)
    d = (x * 32767).round().astype("<i2").tobytes()
    ch = x.shape[1]
    b = b"RIFF" + struct.pack("<I", 36 + len(d)) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, ch, SR, SR * ch * 2, ch * 2, 16) + b"data" + struct.pack("<I", len(d)) + d
    if os.path.exists(p) and open(p, "rb").read() == b: return 0  # untouched: Unity does not import it again
    with open(p, "wb") as f: f.write(b)
    return 1


def spectrum(x, curve):
    m = int(2 ** np.ceil(np.log2(len(x) + 4096)))
    return np.fft.irfft(np.fft.rfft(x, m, axis=0) * curve(np.fft.rfftfreq(m, 1 / SR))[:, None], m, axis=0)[:len(x)]


def kweight(f):  # BS.1770
    z = np.exp(-2j * np.pi * np.minimum(f, 23999) / 48000.0)
    a = (1.53512485958697 - 2.69169618940638 * z + 1.19839281085285 * z * z) / (1 - 1.69065929318241 * z + 0.73248077421585 * z * z)
    return abs(a * (1 - 2 * z + z * z) / (1 - 1.99004745483398 * z + 0.99007225036621 * z * z))


def blocks(x, w, hop):
    p = (spectrum(x, kweight) ** 2).sum(1)
    w, hop = int(w * SR), max(1, int(hop * SR))
    if len(p) < w: p = np.pad(p, (0, w - len(p)))
    c = np.cumsum(np.r_[0, p])
    return -0.691 + 10 * np.log10(np.maximum((c[w:] - c[:-w])[::hop] / w, 1e-12))


def hit(x): return blocks(x, 0.05, 0.002).max()


def loud(x):
    l = blocks(x, 0.4, 0.1); g = l[l > -70]
    if not len(g): return -99.0
    mean = lambda v: 10 * np.log10(np.mean(10 ** (v / 10)))
    return mean(g[g > mean(g) - 10])


def smooth(v, n):
    """A moving mean of n samples, three times over (close to a bell curve, and quick on long loops)."""
    n = max(1, n // 3) | 1
    for _ in range(3):
        c = np.cumsum(np.r_[0, np.pad(v, n // 2, mode="edge")]); v = (c[n:] - c[:-n]) / n
    return v


def ceiling(x, top=0.97):
    """Peaks above the top are rounded over a few ms, not cut."""
    a = abs(x).max(1); need = np.minimum(1, top / np.maximum(a, 1e-9)); n = int(0.004 * SR)
    if need.min() >= 1: return x
    low = np.pad(need, n, constant_values=1); d = 1; left = 2 * n   # the lowest within n samples to either side
    while left > 0:
        d = min(d, left); low[:-d] = np.minimum(low[:-d], low[d:].copy()); left -= d; d *= 2
    return x * smooth(low[:len(x)], n)[:, None]


def oneshot(x, group, a, b):
    x = x[int(a * SR):int(b * SR) if b else None]
    if group in MONO and x.shape[1] == 2: x = x.mean(1, keepdims=True)
    e = np.sqrt(np.convolve((x ** 2).mean(1), np.ones(220) / 220, "same")); on = np.where(e > e.max() * 10 ** (-45 / 20))[0]
    x = x[max(0, on[0] - int(0.004 * SR)):on[-1] + int(0.03 * SR)].copy()          # it starts when the thing happens
    fi, fo = int(0.002 * SR), min(len(x) // 3, int((0.012 if group in ("tick", "click") else 0.05) * SR))
    if group == "cooling": fo = int(len(x) * 0.85)
    if group == "stones": fi, fo = int(0.03 * SR), int(0.9 * SR)
    x[:fi] *= np.linspace(0, 1, fi)[:, None]; x[-fo:] *= (np.cos(np.linspace(0, np.pi, fo)) * 0.5 + 0.5)[:, None]
    x = x * 10 ** ((HIT[group] - hit(x)) / 20)
    # (the limiter takes a little loudness from a hard click; once more, and it is left at that)
    x = ceiling(x); d = HIT[group] - hit(x)
    return ceiling(x * 10 ** (min(d, 3) / 20)) if d > 0.3 else x


def even(x, sec):
    """Slow swells out (a loop must not pump), the grain left in."""
    m = np.sqrt(np.maximum(smooth((spectrum(x, kweight) ** 2).mean(1), int(sec * SR)), 1e-12))
    return x * np.clip(m.mean() / np.maximum(m, 1e-9), 0.4, 2.5)[:, None]


def loop(parts, lufs, cut):
    parts = [p[int(0.1 * SR):int((0.1 + EACH) * SR)] for p in parts]
    f = int(0.6 * SR); up = np.sin(np.linspace(0, np.pi / 2, f))[:, None]; down = up[::-1]   # equal power: two different noises
    parts = [p if p.shape[1] == 2 else np.repeat(p, 2, 1) for p in parts]
    parts = [even(p, 0.7) for p in parts]; parts = [p * 10 ** ((-20 - loud(p)) / 20) for p in parts]
    out = parts[0]
    for p in parts[1:]: out = np.r_[out[:-f], out[-f:] * down + p[:f] * up, p[f:]]
    # the end laid over the beginning: the last sample runs on into the first
    out = np.r_[out[-f:] * down + out[:f] * up, out[f:-f]]
    if cut: out = spectrum(np.r_[out, out, out], lambda q: 10 ** (-cut[1] / 20 * np.clip(np.log2(np.maximum(q, 1) / cut[0]) + 0.5, 0, 1)))[len(out):2 * len(out)]
    x = out * 10 ** ((lufs - loud(out)) / 20)
    x = np.r_[x, x, x]; x = ceiling(x)
    return x[len(out):2 * len(out)]


def seam(x):
    """The seam against the rest: the step over it and the loudness on both sides, and the largest of the same inside."""
    m = x.mean(1); step = abs(m[0] - m[-1]); inside = np.percentile(abs(np.diff(m)), 99.9)
    y = np.r_[x, x]; b = blocks(y, 0.05, 0.025); n = len(x) / SR / 0.025; at = abs(np.diff(b))
    s = at[int(n) - 3:int(n) + 3].max(); return step / max(inside, 1e-9), s, np.percentile(at, 99)


# ---- the packages ---------------------------------------------------------------------------------------------
def find(cache, name):
    for d, _, files in os.walk(cache):
        if name in files: return os.path.join(d, name)
    return None


def pull(package, want):
    """{path end: bytes} of the wanted recordings; one pass (the archive is a stream)."""
    names, got, held = {}, {}, {}
    with tarfile.open(package, "r:gz") as t:
        for m in t:
            if not m.isfile() or "/" not in m.name.strip("./"): continue
            guid, part = m.name.replace("\\", "/").strip("./").split("/")[-2:]
            if part == "pathname":
                p = t.extractfile(m).read().split(b"\n")[0].decode("utf-8", "replace").strip()
                hits = [w for w in want if p.endswith("/" + w + ".wav")]
                if hits:
                    names[guid] = hits[0]
                    if guid in held: got[hits[0]] = held.pop(guid)
                else: names[guid] = None; held.pop(guid, None)
            elif part == "asset" and m.size < 64 << 20:
                if guid in names:
                    if names[guid]: got[names[guid]] = t.extractfile(m).read()
                else: held[guid] = t.extractfile(m).read()
    return got


def main():
    a = argparse.ArgumentParser(); a.add_argument("dest"); a.add_argument("--cache", default=CACHE); a.add_argument("--check", action="store_true"); a = a.parse_args()
    if not os.path.isdir(os.path.join(a.dest, "Assets", "PSXRacing")): print(f"SOUNDS FAILED no Unity project at {a.dest}"); return 1
    out = os.path.join(a.dest, "Assets", "PSXRacing", "Resources", "SfxPack")
    lines, bad, missing, wrote = [], [], [], 0
    if not a.check:
        want = {k: set() for k in PACKS}
        for pack, path, *_ in TAKE.values(): want[pack].add(path)
        for parts, *_ in LOOPS.values(): want["wheel"].update(parts)
        for part, _ in WHOLE.values(): want["wheel"].add(part)
        raw = {}
        for k, name in PACKS.items():
            p = find(a.cache, name)
            if p is None: missing.append(name); continue
            got = pull(p, want[k]); raw.update({(k, w): riff(b) for w, b in got.items()})
            for w in sorted(want[k] - set(got)): bad.append(f"{name}: no {w}")
        if len(missing) == len(PACKS): print(f"SOUNDS NOT STAGED: none of the packs is in {a.cache}"); return 3
        for name in missing: lines.append(f"not on this machine: {name} (its sounds stay as they were)")
        os.makedirs(out, exist_ok=True); keep = set()
        for n, (pack, path, group, t0, t1) in TAKE.items():
            if (pack, path) in raw: keep.add(n + ".wav"); wrote += write(os.path.join(out, n + ".wav"), oneshot(raw[pack, path], group, t0, t1))
        for n, (parts, lufs, cut) in LOOPS.items():
            if all(("wheel", p) in raw for p in parts): keep.add(n + ".wav"); wrote += write(os.path.join(out, n + ".wav"), loop([raw["wheel", p] for p in parts], lufs, cut))
        for n, (part, lufs) in WHOLE.items():
            if ("wheel", part) in raw:
                x = raw["wheel", part]; keep.add(n + ".wav"); wrote += write(os.path.join(out, n + ".wav"), ceiling(x * 10 ** ((lufs - loud(x)) / 20)))
        for f in os.listdir(out):  # what an earlier choice left behind
            if f.endswith(".wav") and f not in keep and f[:-4] not in TAKE and f[:-4] not in LOOPS and f[:-4] not in WHOLE:
                for g in (f, f + ".meta"):
                    if os.path.exists(os.path.join(out, g)): os.remove(os.path.join(out, g))
    files = sorted(f for f in os.listdir(out) if f.endswith(".wav")) if os.path.isdir(out) else []
    size = 0
    for f in files:
        x = riff(open(os.path.join(out, f), "rb").read()); n = f[:-4]; size += x.size * 2
        s = f"{n:20s} {len(x) / SR:6.2f} s  {x.shape[1]} ch  peak {abs(x).max():.2f}  loud {loud(x):6.1f}  hit {hit(x):6.1f}"
        if n in LOOPS:
            step, jump, usual = seam(x); s += f"  seam: step {step:.2f} of an ordinary one, {jump:.1f} dB against {usual:.1f} dB inside"
            if step > 1.5 or jump > usual * 1.5 + 0.5: bad.append(f"{n}: the seam can be heard")
            if abs(loud(x) - LOOPS[n][1]) > 1: bad.append(f"{n}: {loud(x):.1f} LUFS, not {LOOPS[n][1]}")
        elif n in WHOLE and abs(loud(x) - WHOLE[n][1]) > 1: bad.append(f"{n}: {loud(x):.1f} LUFS, not {WHOLE[n][1]}")
        elif n in TAKE and abs(hit(x) - HIT[TAKE[n][2]]) > 2: bad.append(f"{n}: hit {hit(x):.1f}, not {HIT[TAKE[n][2]]}")
        lines.append(s)
    rep = os.path.join(a.dest, "Screenshots"); os.makedirs(rep, exist_ok=True)
    with open(os.path.join(rep, "sound_packs.txt"), "w") as f: f.write("\n".join(lines + ["", *(bad or ["nothing to complain about"])]) + "\n")
    for b in bad: print("  " + b)
    lack = sorted((set(TAKE) | set(LOOPS) | set(WHOLE)) - {f[:-4] for f in files})
    if lack and not bad:
        print(f"SOUNDS NOT STAGED: {len(lack)} of {len(TAKE) + len(LOOPS) + len(WHOLE)} clips are missing in {out}" + (", not on this machine: " + ", ".join(missing) if missing else " (" + ", ".join(lack[:3]) + " ...)")); return 3
    print(f"SOUNDS {'FAILED' if bad else 'OK'}: {len(files)} clips ({size / 1048576:.1f} MB before compression), {wrote} written; Screenshots/sound_packs.txt has the measurements")
    return 1 if bad else 0


if __name__ == "__main__": sys.exit(main())

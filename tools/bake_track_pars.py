#!/usr/bin/env python3
"""
SOLO RUNS + TRACK RECORDS (owner, 2026-12-23): how long each named rival needs, alone, on each track.

No guess and no hand-typed time: every number is a lap-time simulation of the rival's OWN car (rg2_cars.json, with
the shop stages listed below) over the track's OWN road (the stage's baked 4 m waypoints, the city route's points),
with the game's own physics constants:
  power       the car's torque curve through its gearbox (CarSpec.BuildGearRatios), the drag solved to its top speed
              (CarController.DeriveDrag), drivetrain 0.88, 0.18 s a shift
  cornering   AIGrip.CornerSpeed: road grip 1.25 x the weaker axle's tyre x the tyre stage, the measured lateral
              calibration, downforce, the yaw-rate ceiling (x1.8 on a free line: nobody comes the other way), the bank left out
  the line    the least-curved one inside the road's width (race_line), as a person drives an empty road
  braking     AIGrip.BrakeDecel with the brake and tyre stages, the friction circle, the grade
  crests      AIDriver's 0.6 g rule
A driver uses a share of those limits (SHARES). A parking deck's run is solved from the map: its course comes from
tools/deck_courses.json (DeckCourseDump.cs writes it, without Unity), and how tight a deck is driven from the laps
measured in the game (DECK_GAIN).

  python -I tools/bake_track_pars.py            writes Assets/PSXRacing/Scripts/LifeSim/TrackPars.cs
  python -I tools/bake_track_pars.py --table    prints the table only
  python -I tools/bake_track_pars.py --check    exit 1 if TrackPars.cs is not what this would write

Run it again when a road, a car's sheet or the physics constants change. LifeSimSelfTest.TrackRecords compares the
lengths baked here with the catalog's.
"""
import json, math, os, re, sys

os.environ.setdefault("OPENBLAS_NUM_THREADS", "1")     # small matrices: one thread is many times quicker on a busy machine
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "Assets", "PSXRacing")
RES = os.path.join(ROOT, "Resources")
OUT = os.path.join(ROOT, "Scripts", "LifeSim", "TrackPars.cs")
G = 9.81

# ---------------------------------------------------------------- the classes and the names
# pounds per horsepower AS BUILT (Upgrades.EffectiveKg / EffectiveHp): TrackRecords.ClassOf
STREET, SPORT, OPEN, SUPER = 0, 1, 2, 3      # the numbers are in the save (TrackRecords): a new class goes on the end
CLASS_NAMES = ("STREET", "SPORT", "OPEN", "SUPER")
LB_HP_SUPER, LB_HP_SPORT, LB_HP_STREET = 6.0, 9.0, 13.0      # under 6 = OPEN, 6 up to 9 = SUPER, 9 up to 13 = SPORT, 13 and over = STREET


def class_of(lbhp):
    return OPEN if lbhp < LB_HP_SUPER else SUPER if lbhp < LB_HP_SPORT else SPORT if lbhp < LB_HP_STREET else STREET


# alias, class, car id, stages (power, weight, brakes, suspension, tyres), the driver's skill (Blacklist's scale)
RIVALS = [
    ("JUICE",    STREET, "honda_civic_type_r__ek___98",               (0, 0, 2, 3, 3), 0.90),
    ("PENNY",    STREET, "mazda_mx_5_miata_1_8_rs__nb__j___98",       (1, 0, 2, 3, 3), 0.92),
    ("RHONDA",   STREET, "chevrolet_camaro_iroc_z_concept__88",       (0, 1, 3, 3, 3), 0.91),
    ("STEFAN",   STREET, "bmw_2002_turbo__73",                        (0, 2, 3, 3, 3), 0.93),
    ("DEACON",   SPORT,  "nissan_240sx__s14___96",                    (1, 0, 3, 3, 3), 0.94),
    ("KAZE",     SPORT,  "mazda_rx_7_infini_iii__fc__j___90",         (1, 0, 3, 3, 3), 0.96),
    ("WRENCH",   SPORT,  "subaru_impreza_premium_sport_coupe_22b_sti_version__gc___98", (0, 1, 2, 3, 3), 0.98),
    ("DUCHESS",  SPORT,  "honda_s2000__99",                           (1, 1, 3, 3, 3), 1.00),
    ("BIG SAL",  SUPER,  "plymouth_cuda_440_six_pack__71",            (3, 2, 4, 4, 4), 0.97),
    ("REMY",     SUPER,  "lotus_esprit_v8_gt__98",                    (1, 1, 3, 3, 3), 0.98),
    ("PREACHER", SUPER,  "toyota_supra_rz__97",                       (2, 1, 3, 3, 3), 1.01),
    ("GHOST",    SUPER,  "nismo_skyline_gt_r_r_tune__r34___99",       (0, 0, 3, 3, 3), 1.03),
    ("HOLLIS",   OPEN,   "shelby_cobra_427__67",                      (2, 2, 4, 4, 4), 1.00),
    ("TALLY",    OPEN,   "mazda_rx_7_type_rz__fd__j___95",            (4, 3, 4, 4, 4), 1.02),
    ("VESPER",   OPEN,   "nismo_400r__96",                            (4, 3, 4, 4, 4), 1.03),
    ("CALLAHAN", OPEN,   "ruf_ctr2__96",                              (2, 1, 3, 3, 3), 1.05),
]

# A skill of 0.90 .. 1.05 -> the share of the car's limit its driver uses, in the bends and on the brakes. The AI plans
# on 0.88-1.00 / 0.82-0.96 and the logs show it getting there; a posted time is a PERSON's good clean run, a step under
# that, so that a good player in an equal car has something left to find.
# (12-25: lat 0.76-0.84 / brake 0.68-0.80 on the middle of the road before. The owner's own first solo runs of 12-24, Mount
# Mitchell 182.6 s with a hit in it (by the odometer the stock '95 GT-R N1) and the uptown loop in 173.4 s (a Silvia built up
# on the way), were 5 to 10 % under what that called a good driver. On the racing line, with the whole downforce, lat 0.95 /
# brake 0.92 gives 185 and 170: he drives like that. Two runs are not many: the game logs every one now, "[SoloRun]".)
SHARES = dict(lat=(0.86, 0.94), brake=(0.82, 0.90), gas=0.98, react=0.25, launch=0.7)
SKILL_TOP_MPS = 68.0       # AIDriver.SkillTopSpeedMps: nobody holds more than this x skill on a public road
# What the logs say the model leaves out (the best clean car of the exe's field traces against this model, 120 s each):
# six mountain stages 0.97-0.99 of it, the Charlotte circuit C7 0.95 (crowns, crests, the kinks between two streets).
STAGE_FACTOR, CITY_FACTOR = 1.02, 1.05

# A deck's lane is 3 m between columns, walls and ramps nobody sees round. The game's own drivers take it as if every
# bend were 2.5 x as tight (DeckRun.CurvGain); with that number and a careful driver (lat 0.80, brake 0.74) this model gave
# the five laps they were timed on (deck-lap check, 2026-12-25: 232.2 s over 2430 m, 192.8 / 1718, 252.6 / 2076,
# 166.2 / 1561, 101.2 / 1092) within 0, 1, 2, 2 and 6 %. A person who knows the deck is quicker: with 2.25 and SHARES the
# rivals are 8 to 13 % over the speed of those laps. No person's time on a deck is known yet.
DECK_GAIN = 2.25

# ---------------------------------------------------------------- the car
POWER_FRAC = (0, 0.45, 0.70, 0.88, 1.0)
WEIGHT_FRAC = (0, 0.25, 0.50, 0.75, 1.0)
BRAKE_FRAC = (0, 0.40, 0.65, 0.85, 1.0)
GRIP_FRAC = (0, 0.40, 0.66, 0.86, 1.0)
SHAPES = {}


def load_cars():
    d = json.load(open(os.path.join(RES, "rg2_cars.json"), encoding="utf-8"))
    return {c["id"]: c for c in d["cars"]}


def load_shapes():
    src = open(os.path.join(ROOT, "Scripts", "CarCatalog.cs"), encoding="utf-8").read()
    for n in (4, 5, 6):
        m = re.search(r"Shape%d\s*=\s*\{([^}]*)\}" % n, src)
        SHAPES[n] = [float(x.strip().rstrip("f")) for x in m.group(1).split(",") if x.strip()]


class Car:
    """What the race scene makes of a spec and its stages, as numbers."""

    def __init__(self, spec, stages, driver_grip=1.0):
        p, w, b, s, t = stages
        built = "Race Car" in spec["name"] or "Rally" in spec["name"] or spec.get("raceSusp", 0) > 0
        if built:
            p = w = b = s = t = 0
        turbo = spec["asp"] in ("TURBO", "SuperCharger") or built
        ceil = spec["builtHp"] if turbo else round(spec["hp"] + (spec["builtHp"] - spec["hp"]) * 0.55)
        self.ps = round(spec["hp"] + (ceil - spec["hp"]) * POWER_FRAC[p])
        self.kg = round(spec["kg"] - (spec["kg"] - spec["minKg"]) * WEIGHT_FRAC[w])
        self.hp = round(self.ps * 735.49875 / 745.69987)
        self.lbhp = self.kg * 2.20462 / self.hp
        share = (ceil - spec["hp"]) / (spec["builtHp"] - spec["hp"]) if spec["builtHp"] > spec["hp"] else 1.0
        self.vmax = spec["topSpeedMps"] * (1 + 0.15 * share * POWER_FRAC[p])
        # the wheel-power curve, enveloped over the gears
        rpm = np.array([float(x) for x in spec["tcRPMs"].split(";")])
        tq = np.array([float(x) for x in spec["tcNorm"].split(";")]) * spec["peakTorqueNm"] * self.ps / spec["hp"]
        limit = max(spec["revLimit"], spec["redline"]) if spec["revLimit"] else spec["redline"] + 500
        grid = np.arange(1000, limit + 1, 50.0)
        T = np.interp(grid, rpm, tq)
        P = T * grid
        peak = grid[int(np.argmax(P))]
        anchor = min(peak, limit - 100)
        n = max(3, min(8, spec["gears"]))
        shape = SHAPES[4 if n <= 4 else 5 if n == 5 else 6]
        ratios = [np.interp(g / (n - 1) * (len(shape) - 1), range(len(shape)), shape) for g in range(n)]
        # speed per rpm in top gear puts the anchor at vmax; each gear is its ratio over top's
        self.v = np.arange(0.5, self.vmax * 1.05, 0.25)
        F = np.zeros_like(self.v)
        ups = []
        for g in range(n):
            r = ratios[g] / ratios[-1]
            rp = self.v / self.vmax * anchor * r
            f = np.where(rp <= limit - 50, np.interp(np.maximum(rp, 2500.0), grid, T), 0.0)   # the clutch holds the launch revs
            wheel = f * (anchor * r * 2 * math.pi / 60.0) / self.vmax * 0.88
            better = wheel > F
            if g > 0 and better.any():
                ups.append(self.v[int(np.argmax(better))])
            F = np.maximum(F, wheel)
        self.F, self.ups = F, ups
        roll = 165.0
        fv = float(np.interp(self.vmax, self.v, F))
        self.drag = max(fv - roll, 1.0) / self.vmax ** 2
        self.roll = roll
        # tyres: AIGrip.NominalMu, no AI bonus
        wf = spec["wdFront"] / 100.0 if spec["wdFront"] else 0.5
        lm = lambda share: min(1.08, max(0.84, 1 - 0.08 * (2 * share - 1)))
        gf = (spec["gripF"] or 96) / 96.0
        gr = (spec["gripR"] or 96) / 96.0 * 1.05
        grip = 1 + 0.20 * GRIP_FRAC[t]
        if built:
            grip = 1.20
        self.mu = 1.25 * min(gf * lm(wf), gr * lm(1 - wf)) * grip * driver_grip
        self.aero = AERO / self.vmax ** 2
        self.brakeG = min(0.9 * (1 + 0.45 * BRAKE_FRAC[b]), 1.05 * grip) if not built else 0.9 * 1.45
        self.drv = spec["drv"]
        self.driven = {"FF": wf, "4WD": 1.0}.get(spec["drv"], 1 - wf + 0.10)   # the squat puts load on driven rears
        if spec["drv"] == "FF":
            self.driven = wf - 0.05

    def accel(self, v):
        f = np.interp(v, self.v, self.F)
        f = min(f * THRUST, self.driven * self.mu * TRACTION * self.kg * G)
        return (f - self.drag * v * v - self.roll) / self.kg


THRUST, TRACTION = 0.92, 0.75      # fitted to the standing quarter miles tools/drag-play-check.ps1 measured (15.42 s @ 95, 14.12 s @ 106; this: 15.31 @ 94, 14.16 @ 106)
AERO_CAP = 45.0  # the downforce a driver counts on in a bend is that of 100 mph (the game's own drivers stop at 60: AIDriver.PlanAeroCap)
AERO = 0.70      # CarController.DefaultDownforceWeightFraction: 70 % of the weight at the top speed


def lat_cal(v):
    return 1.0 + 0.09 * min(1.0, max(0.0, (v - 12.0) / 15.0))


def corner_speed(car, k, kyaw, lat):
    """AIGrip.CornerSpeed with PlanAeroCap: the speed a bend of curvature k is taken at this share of the limit."""
    if k < 1e-4:
        return 200.0
    mu = car.mu * lat * G
    v = 20.0
    for _ in range(4):
        va = min(v, AERO_CAP)
        v = math.sqrt(mu * lat_cal(v) * (1 + car.aero * va * va) / k)
    if kyaw > 1e-5:
        v = min(v, 0.92 * lat * 1.8 / kyaw)
    return max(v, 4.5)


def launch_gain(car):
    """The grid is live before GO (LaunchGrid, 12-24): what leaving at the right revs is worth against the clutch's own
    start the model below was fitted to, seconds (tools/launch-play-check.ps1: Civic 0.03, Miata 0.08, RX-7 0.25,
    Charger 0.27, Impreza 0.42, Cizeta 0.13)."""
    if car.drv == "4WD":
        return 0.42
    if car.drv == "FF":
        return 0.04
    if car.drv != "FR":
        return 0.13
    return min(0.27, max(0.04, 0.08 + (car.hp / car.kg * 1000 - 119) * 0.0021))


def simulate(car, trk, skill, shares=None, cap=True):
    sh = shares or SHARES
    q = min(1.0, max(0.0, (skill - 0.90) / 0.15))
    lat = sh["lat"][0] + (sh["lat"][1] - sh["lat"][0]) * q
    brk = sh["brake"][0] + (sh["brake"][1] - sh["brake"][0]) * q
    ds, k, kyaw, slope, kv = trk.ds, trk.k, trk.kyaw, trk.slope, trk.kv
    n = len(k)
    vc = np.array([corner_speed(car, k[i], kyaw[i], lat) for i in range(n)])
    crest = np.where(kv > 1e-4, np.sqrt(0.6 * G / np.maximum(kv, 1e-6)), 200.0)
    vc = np.minimum(vc, np.maximum(crest, 13.5))
    vc = np.minimum(vc, min(car.vmax, SKILL_TOP_MPS * skill) if cap else car.vmax)

    def circle(v, i):
        used = v * v * k[i] / (car.mu * lat_cal(v) * (1 + car.aero * min(v, AERO_CAP) ** 2) * G)
        return math.sqrt(max(0.0, 1 - min(1.0, used) ** 2))

    v = vc.copy()
    for i in range(n - 2, -1, -1):          # the brakes, from the far end back
        dec = G * min(car.brakeG * 1.087, car.mu) + 4.8e-4 * v[i + 1] ** 2
        a = max(dec * brk * max(0.35, circle(v[i + 1], i + 1)) + G * slope[i], dec * 0.3)
        v[i] = min(v[i], math.sqrt(v[i + 1] ** 2 + 2 * a * ds))
    out = np.zeros(n)
    t = 0.0
    out[0] = 0.0
    vv = 0.5
    times = np.zeros(n)
    t = sh["react"] - sh.get("launch", 0.7) * launch_gain(car)
    times[0] = t
    gear = 0
    for i in range(n - 1):                  # the engine, from the line on
        a = car.accel(max(vv, 0.5)) * sh["gas"]
        if a > 0:
            a *= max(0.25, circle(vv, i))
        a -= G * slope[i]
        w = min(math.sqrt(max(vv * vv + 2 * a * ds, 0.25)), v[i + 1])
        if gear < len(car.ups) and w >= car.ups[gear]:      # a gear is 0.18 s at 15 % of the torque
            w = max(vv, w - 0.18 * 0.85 * max(a, 0))
            gear += 1
        while gear > 0 and w < car.ups[gear - 1] * 0.92:
            gear -= 1
        t += 2 * ds / (vv + w)
        vv = w
        times[i + 1] = t
    return times


# ---------------------------------------------------------------- the road
class Track:
    def __init__(self, tid, xyz, start, finish, laps=1, loop=False, reverse=False, has_y=True, sigma=6.0, ds=4.0, room=0.0):
        """room: metres either side of the middle a car's own middle may use (0: it stays on it)"""
        self.id, self.laps, self.city = tid, laps, not has_y
        p = np.asarray(xyz, float).reshape(-1, 3)
        if reverse:
            total = arc(p, loop)[-1]
            p = p[::-1]
            start, finish = (total - start, total - finish)
            if loop:
                start = start % total if start != total else 0.0
                finish = finish % total if finish != total else 0.0
        s = arc(p, loop)
        total = s[-1]
        if loop:
            p = np.vstack([p, p[:1]])
        if loop:
            run = (finish - start) % total
            if run < 1.0:
                run = total
            length = run + (laps - 1) * total
        else:
            length = finish - start
        self.length = length
        n = int(round(length / ds)) + 1
        self.ds = length / (n - 1)
        pad = 60
        at = start + (np.arange(-pad, n + pad)) * self.ds
        at = at % total if loop else np.clip(at, 0, total)
        q = np.stack([np.interp(at, s, p[:, c]) for c in range(3)], 1)
        q = smooth(q, sigma / self.ds)
        if room > 0:
            q = race_line(q, room, self.ds)
            self.ds *= arc(q[pad:-pad], False)[-1] / length      # (the length stays the road's: the catalog's)
        d1 = np.gradient(q, axis=0)
        head = np.unwrap(np.arctan2(d1[:, 0], d1[:, 2]))
        seg = np.hypot(d1[:, 0], d1[:, 2])
        k = np.abs(np.gradient(head)) / np.maximum(seg, 1e-3)
        k = smooth(k[:, None], 1.0)[:, 0]
        self.k = k[pad:-pad]
        self.kyaw = smooth(k[:, None], 1.5)[:, 0][pad:-pad]
        y = smooth(q[:, 1:2], 3.0)[:, 0] if has_y else np.zeros(len(q))
        sl = np.gradient(y) / self.ds
        self.slope = np.clip(sl, -0.2, 0.2)[pad:-pad]
        self.kv = np.maximum(0, -np.gradient(sl) / self.ds)[pad:-pad]
        self.turns = float(np.sum(self.k) * self.ds) * 180 / math.pi


def arc(p, loop):
    q = np.vstack([p, p[:1]]) if loop else p
    d = np.hypot(np.diff(q[:, 0]), np.diff(q[:, 2]))
    return np.concatenate([[0], np.cumsum(d)])


def race_line(q, room, step):
    """The least-curved line within room of the middle: least sum of (k + k2 e + e'')^2 with |e| <= room, e metres to the
    right (ADMM on every second point)."""
    full = q
    moving = np.hypot(np.diff(q[:, 0]), np.diff(q[:, 2])) > 0.3 * step       # a road with ends stands still in the padding
    a, b = int(np.argmax(moving)), len(moving) - int(np.argmax(moving[::-1]))
    q = full[a:b + 1]
    p, h = q[::2], step * 2
    d = np.gradient(p[:, [0, 2]], axis=0)
    k = np.gradient(np.unwrap(np.arctan2(d[:, 0], d[:, 1]))) / np.hypot(d[:, 0], d[:, 1])
    n = len(p)
    D, i = np.zeros((n - 2, n)), np.arange(n - 2)
    D[i, i] = D[i, i + 2] = 1 / h ** 2
    D[i, i + 1] = -2 / h ** 2 + k[1:-1] ** 2
    H, g = D.T @ D, D.T @ k[1:-1]
    rho = np.trace(H) / n * 0.02
    M = np.linalg.inv(H + (rho + 1e-9) * np.eye(n))
    z, u = np.zeros(n), np.zeros(n)
    for _ in range(400):
        x = 1.6 * (M @ (rho * (z - u) - g)) - 0.6 * z
        z = np.clip(x + u, -room, room)
        u += x - z
    e = smooth(np.interp(np.arange(len(q)), np.arange(n) * 2, z)[:, None], 1.0)[:, 0]
    d = np.gradient(q[:, [0, 2]], axis=0)
    d /= np.hypot(d[:, 0], d[:, 1])[:, None]
    r = q.copy()
    r[:, 0] += e * d[:, 1]
    r[:, 2] -= e * d[:, 0]
    out = full.copy()
    out[a:b + 1] = r
    out[:a], out[b + 1:] = r[0], r[-1]
    return out


def room_of(width, two_way_street=False):
    """What a road this wide leaves a car either side of the middle: half of it, less half a car and a foot. On a city
    street with two directions half of the street, for its medians and parked rows."""
    return min(4.5, max(0.0, width / (4 if two_way_street else 2) - 1.15))


def catalog_widths():
    """TrackCatalog's roadWidth of the stages, metres."""
    src = open(os.path.join(ROOT, "Scripts", "TrackCatalog.cs"), encoding="utf-8").read()
    out = {}
    for m in re.finditer(r'\bid = "(\w+)",(.*?)roadWidth = ([\d.]+)f', src, re.S):
        if not re.search(r'\bid = "', m.group(2)):
            out.setdefault(m.group(1), float(m.group(3)))
    return out


def smooth(a, sig):
    r = int(max(1, math.ceil(sig * 3)))
    w = np.exp(-0.5 * (np.arange(-r, r + 1) / sig) ** 2)
    w /= w.sum()
    pad = np.pad(a, ((r, r), (0, 0)), mode="edge")
    return np.stack([np.convolve(pad[:, c], w, "valid") for c in range(a.shape[1])], 1)


def tracks():
    """Every career race venue with a road to simulate, in the catalog's words (TrackCatalog.cs). (id, Track)."""
    out, wide = [], catalog_widths()

    def stage(name):
        d = json.load(open(os.path.join(RES, name + ".json"), encoding="utf-8"))
        return d["xyz"], d.get("startLineM", 0.0), d.get("finishM", 0.0), bool(d.get("loop"))

    for tid, f, rev in (("BlueRidge", "brp_stage", 1), ("EmeraldIsle", "bogue_emerald", 0), ("LangstonBridge", "bogue_langston", 0),
                        ("AtlanticBeachBridge", "bogue_atlantic", 0), ("MtMitchell", "mtm_stage", 1), ("BeechGap", "beech_stage", 1),
                        ("BlowingRock", "brock_stage", 1), ("LittleSwitzerland", "swiss_stage", 1), ("SwissNC226A", "swa_stage", 1),
                        ("GillespieGap", "gap_stage", 1), ("ChimneyRock", "chimney_stage", 1), ("LakeLure", "lure_stage", 1)):
        xyz, a, b, loop = stage(f)
        room = room_of(wide[tid])
        out.append(Track(tid, xyz, a, b, loop=loop, room=room))
        if rev:
            # the twin starts at the forward finish and ends at the forward start
            out.append(Track(tid + "Rev", xyz, b if not loop else a, a, loop=loop, reverse=True, room=room))
    for tid, f, a, b, loop in (("BlowingRockSprint", "brock_stage", 0.0, 6328.0, True), ("SwissNC226AUpper", "swa_stage", 33.0, 3688.0, False),
                               ("SwissNC226AMiddle", "swa_stage", 3688.0, 7832.0, False), ("SwissNC226ALower", "swa_stage", 7832.0, 11721.0, False),
                               ("LakeLureShore", "lure_stage", 54.0, 6200.0, False), ("LakeLureGorge", "lure_stage", 6200.0, 11670.0, False)):
        xyz = stage(f)[0]
        room = room_of(wide[[w for w in wide if tid.startswith(w)][0]])
        out.append(Track(tid, xyz, a, b, loop=loop, room=room))
        out.append(Track(tid + "Rev", xyz, b, a, loop=loop, reverse=True, room=room))

    def route(r, tid, laps=1, rev=False):
        p = np.asarray(r["pts"], float).reshape(-1, 2)
        xyz = np.stack([p[:, 0], np.zeros(len(p)), p[:, 1]], 1)
        loop = bool(r.get("loop"))
        a, b = r["startM"], r["finishM"]
        room = room_of(r["roadWidth"], not r.get("oneway"))
        # a route's points are 20 m apart: a street corner is a kink in them, the car's line round it is not
        if rev:
            return Track(tid, xyz, b, a, loop=loop, reverse=True, has_y=False, sigma=8.0, room=room)
        return Track(tid, xyz, a % r["lengthM"] if loop else a, a % r["lengthM"] if loop else b, laps=laps, loop=loop, has_y=False, sigma=8.0, room=room)

    rj = {r["id"]: r for r in json.load(open(os.path.join(RES, "charlotte_routes.json"), encoding="utf-8"))["routes"]}
    out.append(route(rj["uptown"], "UptownLoop"))
    out.append(route(rj["tryon"], "TryonSprint"))
    out.append(route(rj["tryon"], "TryonSprintRev", rev=True))
    out.append(route(rj["independence"], "IndependenceSprint"))
    for f in ("i485west", "d1", "c7", "d3", "x1", "c1", "c2", "h6", "h7"):
        d = json.load(open(os.path.join(RES, "CityTracks", f + ".json"), encoding="utf-8"))
        v = d["venue"]
        out.append(route(d["route"], v["id"], laps=max(1, v.get("laps", 1))))
        if v.get("reverse"):
            out.append(route(d["route"], v["id"] + "Rev", rev=True))
    return out


def decks(gain=DECK_GAIN):
    """The parking deck runs, line to flag (id, Track)."""
    src = open(os.path.join(ROOT, "Scripts", "TrackCatalog.cs"), encoding="utf-8").read()
    listed = {m.group(1): float(m.group(2)) for m in re.finditer(r'new DeckRunData \{ id = "(\w+)".*?runM = ([\d.]+)f', src, re.S)}
    out = []
    for r in json.load(open(os.path.join(HERE, "deck_courses.json"), encoding="utf-8"))["runs"]:
        p = np.asarray(r["xyz"], float).reshape(-1, 3)
        t = Track(r["id"], p, 0.0, float(arc(p, False)[-1]), sigma=2.5, ds=1.25)
        t.k, t.kyaw = t.k * gain, t.kyaw * gain
        out.append(t)
    have = {t.id: t.length for t in out}
    for tid, m in listed.items():
        if tid not in have or abs(have[tid] / m - 1) > 0.02:
            sys.exit("deck_courses.json: %s is %s m, the catalog says %.0f: run DeckCourseDump again" % (tid, "%.0f" % have[tid] if tid in have else "no", m))
    return [t for t in out if t.id in listed]


# ---------------------------------------------------------------- the table
def bake():
    """Rows (id, metres, turning degrees, [seconds per rival], [per class: 3 split shares])."""
    load_shapes()
    cars = load_cars()
    drivers = [(r, Car(cars[r[2]], r[3])) for r in RIVALS]
    for r, c in drivers:
        cls = class_of(c.lbhp)
        if cls != r[1]:
            sys.exit("%s: %.2f lb/hp is %s, not %s" % (r[0], c.lbhp, CLASS_NAMES[cls], CLASS_NAMES[r[1]]))
    rows = []
    for t in tracks() + decks():
        f = CITY_FACTOR if t.city else STAGE_FACTOR
        secs, marks = [], []
        for r, c in drivers:
            tm = simulate(c, t, r[4], cap=False)     # the road is closed and he is alone: no public-road cap on his top speed
            secs.append(float(tm[-1]) * f)
            marks.append([float(tm[int(round((len(tm) - 1) * q))] / tm[-1]) for q in (0.25, 0.5, 0.75)])
        splits = [marks[min((i for i in range(len(RIVALS)) if RIVALS[i][1] == k), key=lambda i: secs[i])] for k in range(len(CLASS_NAMES))]
        rows.append((t.id, t.length, t.turns, secs, splits))
    return rows, drivers


def clock(t):
    return "%d:%05.2f" % (int(t // 60), t % 60)


def table(rows, drivers):
    names = [r[0] for r in RIVALS]
    print("%-22s %7s" % ("track", "miles") + "".join(" | %-32s" % n for n in CLASS_NAMES))
    for tid, m, turn, secs, _ in rows:
        cells = []
        for k in range(len(CLASS_NAMES)):
            i = min((i for i in range(len(RIVALS)) if RIVALS[i][1] == k), key=lambda i: secs[i])
            best = secs[i] * 0.985
            cells.append("%9s %-9s %5.1f mph" % (clock(best), names[i], m / best * 2.23694))
        print("%-22s %7.2f" % (tid, m / 1609.344) + "".join(" | %-32s" % c for c in cells))
    for r, c in drivers:
        print("%-9s %-6s %4d hp %5d lb %5.2f lb/hp  %s" % (r[0], CLASS_NAMES[r[1]], c.hp, round(c.kg * 2.20462), c.lbhp, r[2]))


def source(rows):
    out = ["// GENERATED by tools/bake_track_pars.py - do not edit by hand; run the tool again.",
           "namespace PSXRacing.LifeSim",
           "{",
           "    /// <summary>What each named rival's own car needs, alone, on each track (tenths of a second), simulated from the",
           "    /// track's own road and the car's own sheet: see tools/bake_track_pars.py. A deck run's road is",
           "    /// tools/deck_courses.json, as the game solves it.</summary>",
           "    public static class TrackPars",
           "    {",
           "        public struct Row",
           "        {",
           "            public string id;",
           "            /// <summary>Line to flag, metres (all laps), and all the turning in it, degrees.</summary>",
           "            public int meters, turnDeg;",
           "            /// <summary>One per <see cref=\"TrackRecords.Rivals\"/>, tenths of a second.</summary>",
           "            public int[] tenths;",
           "            /// <summary>The share of the time gone at a quarter, half and three quarters of the distance, in",
           "            /// thousandths: STREET, SPORT, OPEN, SUPER.</summary>",
           "            public int[] splits;",
           "            public Row(string id, int meters, int turnDeg, int[] tenths, int[] splits)",
           "            { this.id = id; this.meters = meters; this.turnDeg = turnDeg; this.tenths = tenths; this.splits = splits; }",
           "        }",
           "",
           "        /// <summary>The rivals in the columns' order: alias, class, catalog car, stages (power, weight, brakes,",
           "        /// suspension, tires).</summary>",
           "        public static readonly (string alias, int cls, string car, int power, int weight, int brakes, int suspension, int tires)[] Drivers =",
           "        {"]
    for r in RIVALS:
        out.append('            ("%s", %d, "%s", %d, %d, %d, %d, %d),' % ((r[0], r[1], r[2]) + r[3]))
    out += ["        };", "", "        public static readonly Row[] All =", "        {"]
    for tid, m, turn, secs, sp in rows:
        out.append('            new Row("%s", %d, %d, new[] { %s }, new[] { %s }),' % (
            tid, round(m), round(turn), ", ".join(str(round(x * 10)) for x in secs),
            ", ".join(str(round(q * 1000)) for k in sp for q in k)))
    out += ["        };", "    }", "}", ""]
    return "\n".join(out)


if __name__ == "__main__":
    rows, drivers = bake()
    if "--table" in sys.argv:
        table(rows, drivers)
        sys.exit(0)
    src = source(rows)
    if "--check" in sys.argv:
        same = os.path.exists(OUT) and open(OUT, encoding="utf-8").read().replace("\r\n", "\n") == src
        print("TrackPars.cs is " + ("current" if same else "NOT what the tool writes now"))
        sys.exit(0 if same else 1)
    open(OUT, "w", encoding="utf-8", newline="\n").write(src)
    print("wrote", os.path.normpath(OUT), len(rows), "tracks")

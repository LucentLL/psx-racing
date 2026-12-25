// SOUND MIX 2 (sound2-1225): the mix in numbers, without a speaker. Every sound of the player's car is rendered from the game's own
// recordings, per camera and case, with PC141's rules and with SoundTable's; measured as loudness (BS.1770 K-weighting, LUFS) before
// the end stage, the total after it. The engine is audio_render_probe's port of EngineAudio; the table, the tyres (Screech) and the
// roll (RollAudio) are the game's own C#, compiled here (sound-mix-dump.cs) against the assembly of tools/typecheck.ps1.
//   node tools/sound-mix-report.mjs <typecheck out dir> <staged packs' Resources/SfxPack> <work dir> <out dir> [carId]
import fs from 'node:fs'; import path from 'node:path'; import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { car, fixedRig, writeWav, peakOf } from './audio_render_probe.mjs';
const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const [TC, PACK, WORK, OUT, CAR = 'nissan_skyline_gt_r__r34___99'] = process.argv.slice(2);
const SR = 44100, DT = 1 / 60, PER = Math.round(SR * DT), MPH = 0.44704;
const ED = 'C:/Program Files/Unity/Hub/Editor/6000.5.5f1/Editor/Data';
const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), lin = (d) => d <= -79 ? 0 : 10 ** (d / 20), db = (x) => 20 * Math.log10(Math.max(x, 1e-6));
const smooth = (c, t, tc) => c + (t - c) * (1 - Math.exp(-DT / tc)), step3 = (t) => { t = clamp(t, 0, 1); return t * t * (3 - 2 * t); };
fs.mkdirSync(WORK, { recursive: true }); fs.mkdirSync(OUT, { recursive: true });

// ---- the cases -------------------------------------------------------------------------------------------------------------------
const C = car(CAR), GS = C.gearSpeeds.split(';').map(Number);
const rpmAt = (v, g) => clamp(v / GS[g] * C.redline, C.idleRPM, C.revLimit);
const tyre = (use, along = 0, across = 0, load = 1, spins = 0, hard = 1, wet = 0) => ({ use, along, across, load, wet, hard, spins });
const roll = (u) => [tyre(u), tyre(u), tyre(u), tyre(u)];
function make(sec, f) { const o = []; for (let i = 0; i < Math.round(sec / DT); i++) o.push({ v: 0, thr: 0, rpm: C.idleRPM, turn: 0, w: roll(0.05), off: 0, ...f(i * DT, i * DT / sec) }); return o; }
const CASES = {
  // name: [seconds, measured from second, frames]
  'idle': [4, 1.5, make(4, () => ({ gear: 1 }))],
  '60 mph cruise': [4, 1.5, make(4, () => ({ v: 60 * MPH, rpm: rpmAt(60 * MPH, 5), thr: 0.25, gear: 5, w: roll(0.12) }))],
  'full throttle 50-85 mph': [4, 0.8, make(4, (t, k) => { const v = (50 + 35 * k) * MPH; return { v, rpm: rpmAt(v, 4), thr: 1, gear: 4, w: roll(0.35) }; })],
  'coast 60 mph': [4, 1.5, make(4, () => ({ v: 60 * MPH, rpm: rpmAt(60 * MPH, 4), thr: 0, gear: 4, w: roll(0.12) }))],
  // 0.8 s straight, turning in, 1.2 s near the limit, then sliding a little
  'hard corner 55 mph': [5, 2.6, make(5, (t) => {
    const k = step3((t - 0.6) / 0.8), s = step3((t - 2.0) / 0.6), v = (58 - 4 * k) * MPH, wob = 0.02 * Math.sin(t * 23) + 0.015 * Math.sin(t * 41);
    const u = 0.2 + 0.72 * k + 0.08 * s + wob * k;
    return { v, rpm: rpmAt(v, 3), thr: 0.35 + 0.35 * s, gear: 3, turn: k, w: [tyre(Math.min(1, u), 0, 1.4 * s, 1 + 0.55 * k), tyre(Math.min(1, u), 0, 1.6 * s, 1 - 0.55 * k), tyre(Math.min(1, u - 0.03), 0.4 * s, 1.1 * s, 1 + 0.55 * k, 1), tyre(Math.min(1, u - 0.03), 0.5 * s, 1.1 * s, 1 - 0.55 * k, 1)] };
  })],
  'corner 60 mph, at 80 % grip': [4, 1.5, make(4, (t) => { const k = step3(t / 1), u = 0.2 + 0.6 * k + 0.02 * Math.sin(t * 23); return { v: 60 * MPH, rpm: rpmAt(60 * MPH, 4), thr: 0.4, gear: 4, turn: k, w: [tyre(u, 0, 0, 1.4), tyre(u, 0, 0, 0.6), tyre(u - 0.05, 0, 0, 1.4, 1), tyre(u - 0.05, 0, 0, 0.6, 1)] }; })],
  'corner 60 mph, at the limit': [4, 1.5, make(4, (t) => { const k = step3(t / 1), u = 0.2 + 0.74 * k + 0.02 * Math.sin(t * 23); return { v: 60 * MPH, rpm: rpmAt(60 * MPH, 4), thr: 0.5, gear: 4, turn: k, w: [tyre(u, 0, 0, 1.5), tyre(u, 0, 0, 0.5), tyre(u - 0.03, 0, 0, 1.5, 1), tyre(u - 0.03, 0, 0, 0.5, 1)] }; })],
  'lock-up from 65 mph': [4, 1.0, make(4, (t) => {
    const b = step3((t - 0.5) / 0.15), v = Math.max(0.1, 65 * MPH - Math.max(0, t - 0.5) * 8.2), L = b * v * 0.97, on = v > 0.6 ? 1 : 0;
    return { v, rpm: rpmAt(v, 3), thr: t < 0.4 ? 0.3 : 0, gear: 3, w: [tyre(0.15 + 0.85 * b * on, L, 0, 1 + 0.4 * b), tyre(0.15 + 0.85 * b * on, L, 0, 1 + 0.4 * b), tyre(0.15 + 0.7 * b * on, 0, 0, 1 - 0.35 * b), tyre(0.15 + 0.7 * b * on, 0, 0, 1 - 0.35 * b)] };
  })],
  'handbrake 45 mph': [4, 1.2, make(4, (t) => {
    const h = t > 1 && t < 2.6 ? 1 : 0, s = h ? step3((t - 1) / 0.5) : 1 - step3((t - 2.6) / 0.5), v = Math.max(8, 45 * MPH - Math.max(0, t - 1) * 4), z = t > 1 ? s : 0;
    return { v, rpm: rpmAt(v, 2) * (h ? 0.8 : 1), thr: t < 1 ? 0.3 : t > 2.6 ? 0.8 : 0, gear: 2, turn: z, lever: h, w: [tyre(0.3 + 0.55 * z, 0, 0.6 * z, 1.1 + 0.2 * z), tyre(0.3 + 0.55 * z, 0, 0.6 * z, 1.1 - 0.2 * z), tyre(0.2 + 0.8 * z, 0.9 * v * z * h, 5 * z, 0.9 + 0.2 * z, t > 2.6 ? 1 : 0), tyre(0.2 + 0.8 * z, 0.9 * v * z * h, 5 * z, 0.9 - 0.2 * z, t > 2.6 ? 1 : 0)] };
  })],
  'burnout in 1st': [3, 1.0, make(3, (t) => { const s = step3((t - 0.3) / 0.3), v = 0.5 + 2.2 * t; return { v, rpm: C.idleRPM + (C.redline * 0.8 - C.idleRPM) * s, thr: s, gear: 1, w: [tyre(0.05), tyre(0.05), tyre(s, 9 * s, 0, 1.2, 1), tyre(s, 9 * s, 0, 1.2, 1)] }; })],
  'grass 45 mph': [4, 1.5, make(4, () => ({ v: 45 * MPH, rpm: rpmAt(45 * MPH, 3), thr: 0.6, gear: 3, off: 4, w: roll(0.9).map((x) => ({ ...x, hard: 0 })) }))],
  'grass 45 mph, lifted': [4, 1.5, make(4, () => ({ v: 45 * MPH, rpm: rpmAt(45 * MPH, 3), thr: 0, gear: 3, off: 4, w: roll(0.5).map((x) => ({ ...x, hard: 0 })) }))],
};
// LIKE=<levels.csv of the drive in the game (Dev/SoundsRun.cs)>: only its steady cases, at the speed and revs it drove them with, and
// the reckoned level beside the measured one for every sound
const LIKE = process.env.LIKE ? fs.readFileSync(process.env.LIKE, 'utf8').split('\n').map((l) => l.trim().split(',')).filter((x) => x.length > 10) : null;
if (LIKE) {
  for (const k of Object.keys(CASES)) delete CASES[k];
  for (const [n, thr, off] of [['full gas 110', 1, 0], ['cruise 97', 0.3, 0], ['dirt full gas 72', 1, 4], ['dirt light gas 72', 0.3, 4]]) {
    const r = LIKE.find((x) => x[0] === n && x[2] === '0' && x[3] === 'new'); if (r) CASES[n] = [4, 1.5, make(4, () => ({ v: +r[4] / 3.6, rpm: +r[5], thr, gear: 4, off, w: roll(0.2).map((x) => ({ ...x, hard: off ? 0 : 1 })) }))];
  }
}
const CAMS = process.env.CAMS?.split(',') ?? ['Cockpit', 'Hood', 'Bumper', 'Roof', 'Close', 'Chase', 'Top'];

// ---- the game's C# ---------------------------------------------------------------------------------------------------------------
const FAMS = fs.readdirSync(path.join(REPO, 'Assets/PSXRacing/EngineSrc')).filter((f) => fs.existsSync(path.join(REPO, 'Assets/PSXRacing/EngineSrc', f, 'med_on.ogg')));
{
  const l = []; for (const [n, [, , fr]] of Object.entries(CASES)) for (const f of fr) l.push([n.replace(/ /g, '_'), f.v.toFixed(3), f.turn.toFixed(3), ...f.w.flatMap((t) => [t.use, t.along, t.across, t.load, t.wet, t.hard, t.spins])].join(' '));
  fs.writeFileSync(path.join(WORK, 'frames.txt'), l.join('\n')); fs.writeFileSync(path.join(WORK, 'fams.txt'), FAMS.map((f) => 'F ' + f).join('\n'));
  const dot = ED + '/NetCoreRuntime/dotnet.exe', sdk = path.join(ED, 'DotNetSdk/sdk'), csc = path.join(sdk, fs.readdirSync(sdk).find((d) => fs.existsSync(path.join(sdk, d, 'Roslyn/bincore/csc.dll'))), 'Roslyn/bincore/csc.dll');
  const fx = path.join(ED, 'NetCoreRuntime/shared/Microsoft.NETCore.App'), rt = path.join(fx, fs.readdirSync(fx)[0]), un = path.join(ED, 'Managed/UnityEngine');
  const refs = fs.readdirSync(rt).filter((f) => /^(System|netstandard|mscorlib|Microsoft\.(CSharp|Win32))/.test(f) && f.endsWith('.dll') && !/Native/.test(f)).map((f) => '/r:' + path.join(rt, f));
  for (const f of fs.readdirSync(un)) if (f.endsWith('.dll')) fs.copyFileSync(path.join(un, f), path.join(WORK, f));
  fs.copyFileSync(path.join(TC, 'Assembly-CSharp.dll'), path.join(WORK, 'Assembly-CSharp.dll'));
  execFileSync(dot, [csc, '/nologo', '/noconfig', '/nostdlib+', '/nowarn:1701,1702,8632', '/out:' + path.join(WORK, 'dump.dll'), ...refs, '/r:' + path.join(WORK, 'Assembly-CSharp.dll'), '/r:' + path.join(WORK, 'UnityEngine.CoreModule.dll'), path.join(REPO, 'tools/sound-mix-dump.cs')], { stdio: 'inherit' });
  fs.writeFileSync(path.join(WORK, 'dump.runtimeconfig.json'), JSON.stringify({ runtimeOptions: { framework: { name: 'Microsoft.NETCore.App', version: fs.readdirSync(fx)[0] } } }));
  execFileSync(dot, [path.join(WORK, 'dump.dll'), path.join(WORK, 'frames.txt'), path.join(WORK, 'fams.txt'), path.join(WORK, 'dump.txt')], { stdio: 'inherit' });
}
const T = {}, CUT = {}, ISO = {}, R = [], U = [], DRONE = {}, SCR = {}, CORNER = {};
for (const l of fs.readFileSync(path.join(WORK, 'dump.txt'), 'utf8').split('\n')) {
  const x = l.split(' ');
  if (x[0] === 'T') { T[x[1] + x[2] + x[3]] = +x[4]; CUT[x[1] + x[2] + x[3]] = +x[5]; }
  else if (x[0] === 'C') CORNER[x[1]] = +x[2];
  else if (x[0] === 'I') ISO[x[1]] = [+x[2], +x[3]];
  else if (x[0] === 'R') R[+x[1]] = x.slice(2).map(Number);
  else if (x[0] === 'U') U.push([+x[2], +x[3]]);
  else if (x[0] === 'D') DRONE[x[1] + ' ' + x[2] + ' ' + (+x[3])] = +x[4];
  else if (x[0] === 'S') (SCR[x[1]] ??= []).push(x.slice(2).map(Number));
}
const at = (v, i) => { const a = Math.min(79, Math.floor(v)), f = v - a; return R[a][i] * (1 - f) + R[a + 1][i] * f; };
const under = (lv, eng, thr, w) => { const k = clamp(thr, 0, 1) * 20, a = Math.min(19, Math.floor(k)), b = w > 0 ? 1 : 0; return Math.min(lv, Math.max(eng, -26) + U[a][b] + (U[a + 1][b] - U[a][b]) * (k - a)); };

// ---- clips, voices, loudness ---------------------------------------------------------------------------------------------------------
const cache = new Map();
function clip(f) {
  if (cache.has(f)) return cache.get(f);
  const b = execFileSync('ffmpeg', ['-v', 'error', '-i', f, '-ac', '2', '-ar', String(SR), '-f', 'f32le', '-'], { maxBuffer: 1 << 28 });
  const x = new Float32Array(b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength)); cache.set(f, x); return x;
}
const pack = (n) => clip(path.join(PACK, n + '.wav')), A = (f) => clip(path.join(REPO, 'Assets/PSXRacing', f));
const res = (n) => { for (const e of ['.wav', '.ogg', '.mp3']) { const p = path.join(REPO, 'Assets/PSXRacing/Resources/Sfx', n + e); if (fs.existsSync(p)) return clip(p); } throw new Error('no ' + n); };
class V {
  constructor(b, phase = 0) { this.b = b; this.n = b.length / 2; this.p = phase * this.n; }
  add(out, from, g, r) {
    g = Math.min(1, g);
    if (g > 0.0005) for (let s = 0; s < PER; s++) { const i = Math.floor(this.p), f = this.p - i, j = (i + 1) % this.n; out[from + 2 * s] += g * (this.b[2 * i] * (1 - f) + this.b[2 * j] * f); out[from + 2 * s + 1] += g * (this.b[2 * i + 1] * (1 - f) + this.b[2 * j + 1] * f); this.p = (this.p + r) % this.n; }
    else this.p = (this.p + PER * r) % this.n;
  }
}
const bq = (b0, b1, b2, a0, a1, a2) => { b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0; let x1 = 0, x2 = 0, y1 = 0, y2 = 0; return (v) => { const y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = v; y2 = y1; y1 = y; return y; }; };
const low = (f, q) => { const w = 2 * Math.PI * Math.min(f, SR * 0.45) / SR, c = Math.cos(w), al = Math.sin(w) / (2 * q); return bq((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al); };
const high = (f, q) => { const w = 2 * Math.PI * f / SR, c = Math.cos(w), al = Math.sin(w) / (2 * q); return bq((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al); };
const each = (x, mk) => { const l = mk(), r = mk(); for (let i = 0; i < x.length; i += 2) { x[i] = l(x[i]); x[i + 1] = r(x[i + 1]); } return x; };
const kShelf = () => { const G = 3.999843853973347, Q = 0.7071752369554196, K = Math.tan(Math.PI * 1681.974450955533 / SR), Vh = 10 ** (G / 20), Vb = Vh ** 0.4996667741545416; return bq(Vh + Vb * K / Q + K * K, 2 * (K * K - Vh), Vh - Vb * K / Q + K * K, 1 + K / Q + K * K, 2 * (K * K - 1), 1 - K / Q + K * K); };
const kHigh = () => { const Q = 0.5003270373238773, K = Math.tan(Math.PI * 38.13547087602444 / SR), a0 = 1 + K / Q + K * K; return bq(1, -2, 1, 1, 2 * (K * K - 1) / a0, (1 - K / Q + K * K) / a0); };
function loud(x, sec = 0, to = 1e9) {
  const y = each(each(Float32Array.from(x), kShelf), kHigh); let s = 0; const a = Math.floor(sec * SR) * 2, b = Math.min(y.length, Math.floor(to * SR) * 2);
  for (let i = a; i < b; i++) s += y[i] * y[i]; return -0.691 + 10 * Math.log10(s / ((b - a) / 2) + 1e-12);
}
const endStage = (x) => { const y = each(each(Float32Array.from(x), () => high(40, 0.707)), () => low(11000, 0.707)); for (let i = 0; i < y.length; i++) y[i] = clamp(1.2 * y[i] / (1 + 0.426 * Math.abs(y[i])), -0.9, 0.9); return y; };

// ---- one mix ------------------------------------------------------------------------------------------------------------------------
const INTAKE_OLD = { Cockpit: 1, Hood: 1, Bumper: 0.985, Roof: 1, Close: 0.03, Chase: 0.02, Top: 0.55 };
const SRC = ['Engine', 'Exhaust', 'Intake', 'Screech', 'Roll', 'Dirt', 'Lever', 'Wind', 'Boom'];
function mix(name, cam, isNew, { w = 0, c = C, sources = null } = {}) {
  const [sec, from, frames] = CASES[name], N = frames.length * PER * 2, seat = cam === 'Cockpit', G = (s) => lin(T[w + cam + s]);
  const out = Object.fromEntries(SRC.map((s) => [s, new Float32Array(N)]));
  const rig = fixedRig(c.engineFamily, c, { set: seat ? 'int' : 'ext', intakeMix: 1, crackle: 0 });
  const lowV = new V(pack('roll_low')), highV = new V(pack('roll_high'), 0.3), dirtV = new V(pack('roll_dirt')), boomV = new V(pack('roll_low'), 0.6), wl = new V(res('wind_low')), wh = new V(res('wind_high'));
  const old = new V(A('Audio/skid_loop.wav')), names = ['scr_scrub', 'scr_slide', 'scr_lock', 'scr_spin'], scr = [0, 1].map((ax) => names.map((n, i) => new V(pack(n), 0.37 * ax + 0.11 * i)));
  const lever = { on: null, p: 0, b: null, g: 0 }; let was = 0, foot = 0, eng = -30, gl = 0, gh = 0, gd = 0, gb = 0, sg = 0, sp = 1, use = 0, engN = 0, engE = 0, hand = 0, cdb = 0;
  const under0 = ISO[c.engineFamily]?.[seat ? 1 : 0] ?? (seat ? -6.3 : -5.7);
  frames.forEach((f, i) => {
    const o = i * PER * 2, S = SCR[name.replace(/ /g, '_')][i];
    rig.step({ rpm: f.rpm, thr: f.thr, kmh: f.v * 3.6, gear: f.gear }); let p = 0;
    for (const v of rig.voices) {
      if (!v.b || !v.label) continue;
      const kind = v.label.startsWith('agg') ? 'Exhaust' : v.label.startsWith('intake') ? 'Intake' : 'Engine';
      const g0 = v.g; let g = g0 * (isNew ? G(kind) : kind === 'Intake' ? INTAKE_OLD[cam] : 1);
      if (kind === 'Intake') p += (g) ** 2; else p += g * g;
      v.g = Math.min(1, g);
      if (v.g <= 0.0005) { v.p = v.n ? (v.p + PER * v.r) % v.n : 0; v.g = g0; continue; }
      const buf = out[kind], acc = [0, 0];
      for (let s = 0; s < PER; s++) { acc[0] = acc[1] = 0; v.mix(acc); buf[o + 2 * s] += acc[0]; buf[o + 2 * s + 1] += acc[1]; }
      v.g = g0;
    }
    const now = 10 * Math.log10(Math.max(p, 1e-5)) + under0; eng = i === 0 ? now : smooth(eng, now, now > eng ? 0.12 : 0.5); if (i * DT >= from) { engN++; engE += 10 ** (now / 10); }
    foot = smooth(foot, f.thr, 0.35);
    // the roll
    const v = f.v, moving = v >= 0.4, fast = at(v, 4), off = f.off, road = 4 - off;
    let rd = isNew ? under(at(v, 2) + T[w + cam + 'Roll'], eng, foot, w) : at(v, 0), dd = isNew ? under(at(v, 3) + T[w + cam + 'Dirt'], eng, foot, w) : at(v, 1);
    const rT = moving && road ? lin(rd) * Math.sqrt(road / 4) : 0, dT = moving && off ? lin(dd) * Math.sqrt(off / 4) : 0;
    gl = i ? smooth(gl, rT * Math.cos(fast * Math.PI / 2) / lin(-16), 0.12) : rT * Math.cos(fast * Math.PI / 2) / lin(-16); gh = i ? smooth(gh, rT * Math.sin(fast * Math.PI / 2) / lin(-13), 0.12) : rT * Math.sin(fast * Math.PI / 2) / lin(-13); gd = i ? smooth(gd, dT / lin(-15), 0.12) : dT / lin(-15);
    const down = seat ? 0.88 : 1, pr = (0.78 + 0.5 * clamp(v / 60, 0, 1)) * down;
    lowV.add(out.Roll, o, gl, pr * 1.08); highV.add(out.Roll, o, gh, pr * 0.96); dirtV.add(out.Dirt, o, gd, (0.8 + 0.35 * clamp(v / 35, 0, 1)) * down);
    if (isNew && w > 0) { const bT = lin(DRONE[`${w} ${Math.round(f.rpm / 100) * 100} ${Math.round(foot * 4) / 4}`]); gb = smooth(gb, bT, 0.12); boomV.add(out.Boom, o, gb / lin(-16) * 4, clamp(0.45 + 0.2 * f.rpm / 2800, 0.45, 0.95)); }
    // the wind
    const wg = isNew ? G('Wind') : seat ? 0.5 : 1; wl.add(out.Wind, o, at(v, 5) * wg, 1); wh.add(out.Wind, o, at(v, 6) * wg, at(v, 7));
    // the tyres
    // (TireAudio.BySlip: a corner lifts all but the locked wheel, the handbrake takes that away)
    hand = clamp(hand + (f.lever ? DT / 0.08 : -DT / 0.8), 0, 1); cdb = smooth(cdb, CORNER[cam] * clamp(f.turn || 0, 0, 1) * (1 - hand), 0.08);
    if (isNew) for (let ax = 0; ax < 2; ax++) for (let k = 0; k < 4; k++) scr[ax][k].add(out.Screech, o, S[ax * 8 + k * 2] * G('Screech') * (k === 2 ? 1 : lin(cdb)) / lin(-10), S[ax * 8 + k * 2 + 1] * (ax ? [0.96, 0.97, 0.95, 1][k] : k === 3 ? 1 : 1.03));
    else {
      const u = Math.max(...f.w.map((t) => t.use)), hard = f.w.some((t) => t.hard), sl = Math.max(...f.w.map((t) => Math.hypot(t.along, t.across))), lg = Math.max(...f.w.map((t) => t.along)); let tg = 0, pt = 1;
      use = smooth(use, v > 3 ? u : 0, 0.06);
      if (v > 3 && hard) { let q = clamp((use - 0.85) / 0.15, 0, 1); q = q * q * (3 - 2 * q); tg = 0.3 * q; pt = 0.88 + 0.16 * q; if (sl > 1.1) { const k = clamp((sl - 1.1) / 3.9, 0, 1); tg = Math.max(tg, 0.3 + 0.2 * k); pt = Math.max(pt, 0.95 + 0.2 * k); } if (lg > 1.1 && f.thr > 0.3) { const k = clamp((lg - 1.1) / 3.9, 0, 1); tg = Math.max(tg, 0.3 + 0.2 * k); pt = Math.max(pt, 1.05 + 0.2 * k); } }
      sg = smooth(sg, tg, 0.015); sp = smooth(sp, pt, 0.05); old.add(out.Screech, o, sg, sp);
    }
    // the lever
    if ((f.lever || 0) !== was) { was = f.lever || 0; lever.b = pack(was ? 'city1_pull_1' : 'city1_free_1'); lever.p = 0; lever.g = isNew ? G('Lever') * (was ? 1 : 0.8) : (seat ? 0.75 : 0.4) * (was ? 1 : 0.7); }
    if (lever.b) for (let s = 0; s < PER && lever.p < lever.b.length - 1; s++, lever.p += 2) { out.Lever[o + 2 * s] += lever.b[lever.p] * lever.g; out.Lever[o + 2 * s + 1] += lever.b[lever.p + 1] * lever.g; }
  });
  if (isNew && seat) for (const [s, b] of [['Screech', 'Screech'], ['Roll', 'Roll'], ['Dirt', 'Dirt'], ['Wind', 'Wind']]) if (CUT[w + cam + s] < 19000) each(out[b], () => low(CUT[w + cam + s], 0.8));
  if (w > 0) each(out.Boom, () => low(260, 1.6));
  const sum = new Float32Array(N); for (const s of SRC) for (let i = 0; i < N; i++) sum[i] += out[s][i];
  const done = endStage(sum), r = { total: loud(done, from), raw: peakOf(sum), peak: peakOf(done), flat: 100 * sum.reduce((s, x) => s + (Math.abs(x) > 1.1 ? 1 : 0), 0) / N, wav: done, est: 10 * Math.log10(engE / engN) };
  const both = new Float32Array(N); for (let i = 0; i < N; i++) both[i] = out.Engine[i] + out.Exhaust[i] + out.Intake[i];
  r.lead = loud(both, from); for (const s of SRC) r[s] = s === 'Lever' ? hit(out.Lever) : loud(out[s], from);
  return r;
}
/** The loudest 100 ms (a lever, a knock). */
function hit(x) { const y = each(each(Float32Array.from(x), kShelf), kHigh), n = Math.floor(SR * 0.1) * 2; let b = 0; for (let a = 0; a + n <= y.length; a += n / 2) { let s = 0; for (let i = a; i < a + n; i++) s += y[i] * y[i]; b = Math.max(b, s / (n / 2)); } return -0.691 + 10 * Math.log10(b + 1e-12); }

if (LIKE) {
  const H = LIKE[0], col = (x, k) => +x[H.indexOf(k)], KEY = { Engine: 'Engine', Exhaust: 'Exhaust', Intake: 'Intake', Road: 'Roll', Ground: 'Dirt', Drone: 'Boom', Wind: 'Wind' }, off = {}, t = (x) => x < -60 ? '-' : x.toFixed(1);
  for (const x of LIKE.slice(1)) {
    if (!CASES[x[0]]) continue; const m = mix(x[0], x[1], x[3] === 'new', { w: +x[2] }); let l = `LIKE ${x[0].padEnd(18)}${x[1].padEnd(8)} ${x[2]} ${x[3]} rpm ${x[5]}/${CASES[x[0]][2][0].rpm} `;
    for (const k in KEY) { const g = col(x, k), w = m[KEY[k]]; if (g < -60 && w < -60) continue; l += ` ${k} ${t(w)}>${t(g)}`; if (g > -45 && w > -45) (off[k] ??= []).push(g - w); }
    console.log(l + `  | road or ground under engine+exhaust: ${(10 * Math.log10(10 ** (m.Engine / 10) + 10 ** (m.Exhaust / 10)) - Math.max(m.Roll, m.Dirt)).toFixed(1)}>${(col(x, 'engine+exhaust') - Math.max(col(x, 'Road'), col(x, 'Ground'))).toFixed(1)}`);
  }
  for (const k in off) { const a = off[k].slice().sort((p, q) => p - q); console.log(`OFF ${k.padEnd(8)} game minus plan, dB: middle ${a[a.length >> 1].toFixed(1)}, from ${a[0].toFixed(1)} to ${a[a.length - 1].toFixed(1)} (${a.length} rows)`); }
  process.exit(0);
}

// ---- the report ------------------------------------------------------------------------------------------------------------------------
const N1 = (x) => x < -65 ? '-' : x.toFixed(1), rows = [], bad = [], all = {};
const head = '<tr><th>Camera<th>Engine + exhaust + intake<th>engine<th>exhaust<th>intake<th>Tires screech<th>Road roll<th>Grass, dirt<th>Lever (hit)<th>Wind<th>TOTAL<th>peak';
for (const name of Object.keys(CASES)) {
  rows.push(`<h3>${name}</h3><table>${head}`);
  for (const cam of CAMS) {
    const a = mix(name, cam, false), b = mix(name, cam, true); all[name + cam] = { a, b };
    const c = (k) => `<td>${N1(a[k])} | <b>${N1(b[k])}</b>`;
    rows.push(`<tr><td>${cam}${c('lead')}${c('Engine')}${c('Exhaust')}${c('Intake')}${c('Screech')}${c('Roll')}${c('Dirt')}${c('Lever')}${c('Wind')}${c('total')}<td>${a.peak.toFixed(2)} | <b>${b.peak.toFixed(2)}</b>`);
    console.log(name.padEnd(24), cam.padEnd(8), ['lead', 'Engine', 'Exhaust', 'Intake', 'Screech', 'Roll', 'Dirt', 'Lever', 'Wind', 'total'].map((k) => `${k} ${N1(a[k])}|${N1(b[k])}`).join('  '), 'raw', a.raw.toFixed(2), b.raw.toFixed(2), 'flat%', a.flat.toFixed(2), b.flat.toFixed(2), 'est', b.est.toFixed(1));
    if (!['Hood', 'Close'].includes(cam)) delete a.wav; if (!['Cockpit', 'Hood', 'Close', 'Chase'].includes(cam)) delete b.wav;
  }
  rows.push('</table>');
}
const gut = [];
for (const name of ['idle', '60 mph cruise', 'full throttle 50-85 mph', 'hard corner 55 mph']) for (const w of [0, 1, 3, 4]) {
  const b = mix(name, 'Cockpit', true, { w }); gut.push([name, w, b]);
  console.log('GUT', name.padEnd(24), w, ['lead', 'Exhaust', 'Screech', 'Roll', 'Wind', 'Boom', 'total'].map((k) => `${k} ${N1(b[k])}`).join('  '), 'raw', b.raw.toFixed(2), 'flat%', b.flat.toFixed(2));
}
// every engine: does it lead the road, and is the estimate honest?
const eng = [];
for (const f of process.env.QUICK ? [] : FAMS) {
  const c = { ...C, engineFamily: f, voiceRateMul: 1, voiceLevelMul: 1 };
  for (const cam of ['Chase', 'Cockpit']) for (const name of ['60 mph cruise', 'full throttle 50-85 mph', 'grass 45 mph']) { const b = mix(name, cam, true, { c }); eng.push([f, cam, name, b.lead, name.startsWith('grass') ? b.Dirt : b.Roll, b.est]); }
}
if (process.env.QUICK) process.exit(0);
console.log('FAMILY RULE'); for (const n of ['60 mph cruise', 'full throttle 50-85 mph', 'grass 45 mph']) for (const cam of ['Chase', 'Cockpit']) { const l = eng.filter((x) => x[2] === n && x[1] === cam).sort((a, b) => a[3] - a[4] - b[3] + b[4]); console.log(n, cam, 'least', l.slice(0, 3).map((x) => `${x[0]} ${(x[3] - x[4]).toFixed(1)}`).join(', '), 'most', (l.at(-1)[3] - l.at(-1)[4]).toFixed(1), 'est-real', Math.min(...l.map((x) => x[5] - x[3])).toFixed(1), Math.max(...l.map((x) => x[5] - x[3])).toFixed(1)); }
const save = (n, parts) => { const L = parts.reduce((s, p) => s + p.length, 0), x = new Float32Array(L); let o = 0; for (const p of parts) { x.set(p, o); o += p.length; } writeWav(path.join(OUT, n + '.wav'), x); };
const gap = new Float32Array(SR);
for (const [cam, w] of [['Cockpit', 'cockpit'], ['Hood', 'hood'], ['Close', 'close_chase'], ['Chase', 'far_chase']]) save('new_mix_' + w, Object.keys(CASES).filter((n) => !/lifted|coast/.test(n)).flatMap((n) => [all[n + cam].b.wav, gap]));
const three = ['hard corner 55 mph', 'full throttle 50-85 mph', 'grass 45 mph'];
for (const [cam, w] of [['Close', 'close_chase'], ['Hood', 'hood']]) save('PC141_then_new_' + w, three.flatMap((n) => [all[n + cam].a.wav, gap, all[n + cam].b.wav, gap]));
const gutRows = (ks) => gut.filter((x) => x[1] !== 3).map(([n, w, b]) => `<tr><td>${n}<td>${['stock', 'stage 1, stripped', '', 'stage 3', 'stage 4, panels'][w]}` + ks.map((k) => `<td>${N1(b[k])}`).join('') + `<td>${b.peak.toFixed(2)}`).join('\n');
const ruleRows = eng.map(([f, cam, n, lead, road]) => `<tr><td>${f}<td>${cam}<td>${n}<td>${lead.toFixed(1)}<td>${road.toFixed(1)}<td>${(lead - road).toFixed(1)}`).join('\n');
fs.writeFileSync(path.join(OUT, 'levels.html'), `<!doctype html><meta charset="utf-8"><title>Sound mix 2: levels</title><style>body{font:14px Segoe UI,sans-serif;max-width:1250px;margin:24px auto;padding:0 16px;color:#222;background:#fff}table{border-collapse:collapse;margin:6px 0 20px;width:100%}td,th{border:1px solid #ccc;padding:4px 7px;text-align:right;white-space:nowrap}td:first-child{text-align:left}th{background:#f0f0f0;white-space:normal}</style>
<h1>Sound mix 2: how loud each sound is, by camera</h1><p>PC141 | <b>new</b>, in dB (loudness, LUFS; 6 dB less is about half as loud to the ear... 10 dB is). Car: ${C.name}, engine set ${C.engineFamily}. Each sound is measured alone, TOTAL as it leaves the game. Rendered from the game's recordings and rules without a speaker; not recorded from a running game. Without turbo, traffic and rain.</p>
${rows.join('\n')}<h2>Cockpit, stock and gutted (new mix)</h2><table><tr><th>Case<th>Weight reduction<th>Engine + exhaust + intake<th>exhaust<th>Tires screech<th>Road roll<th>Wind<th>Cabin boom<th>TOTAL<th>peak
${gutRows(['lead', 'Exhaust', 'Screech', 'Roll', 'Wind', 'Boom', 'total'])}</table>
<h2>Every engine set against the road (new mix)</h2><table><tr><th>Engine set<th>Camera<th>Case<th>Engine + exhaust<th>Road or grass<th>Difference\n${ruleRows}</table>`.replace('6 dB less is about half as loud to the ear... 10 dB is', '10 dB more sounds about twice as loud'));
const g = (w) => gut.filter((x) => x[1] === w && x[0] !== 'hard corner 55 mph').flatMap((x) => [x[2].wav, gap]);
save('cockpit_stock_then_gutted', [...g(0), gap, ...g(1), gap, ...g(4)]);
fs.writeFileSync(path.join(WORK, 'numbers.json'), JSON.stringify({ all, gut: gut.map(([n, w, b]) => [n, w, { ...b, wav: 0 }]), eng }, (k, v) => k === 'wav' ? undefined : v));

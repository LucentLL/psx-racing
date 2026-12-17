// align_report.mjs - the game's line against the mapped line and the lidar shelf, per stage (ALIGN-1217).
//
//   node tools/roads/align_report.mjs [all|<pre>,<pre>] [--old <dir of old stage.json>] [--solve] [--out <dir>] [--alpha a] ...
//
// Offline: the 3DEP cache (%PSX_ROADS_CACHE%) and the files in the repo. `map` is the line as fetched (srtm_bakes), `old`
// the line the game ships (or --old), `new` what align.mjs lays (--solve) or what Resources holds now.
import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { makeProjection } from './lib.mjs';
import { open3dep, dem1m, STAGES } from './lib3dep.mjs';
import { STAGE_MPH } from './plan_smooth.mjs';
import { minSelfClearance } from './lib.mjs';
import { HOLD_START_M, humps, alignLine, alignSetup, realLine, reversals, judge, curvature, offsetTo, shelf } from './align.mjs';

const HERE = dirname(fileURLToPath(import.meta.url)), ROOT = join(HERE, '..', '..');
const args = process.argv.slice(2), opt = (n, d) => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : d; };
const which = !args[0] || args[0].startsWith('--') || args[0] === 'all' ? Object.keys(STAGES) : args[0].split(',');
const RES = join(ROOT, 'Assets', 'PSXRacing', 'Resources'), OLD = opt('--old', RES), OUT = opt('--out', null);
const ptsOf = j => { const o = []; for (let i = 0; i < j.xyz.length; i += 3) o.push({ x: j.xyz[i], z: j.xyz[i + 2] }); return o; };
const med = (a, q = 0.5) => { const s = Array.from(a).filter(Number.isFinite).sort((p, r) => p - r); return s.length ? s[Math.min(s.length - 1, Math.floor(q * s.length))] : NaN; };
const store = open3dep({ offline: true }); store.saveLedger = () => {};
const lidar = dem1m(store, 0);
const SP = 4, rows = [];

/// Quick corners: places where the line turns sharply for a moment and is nearly straight (or bends far less) around it:
/// |curvature| over 12 m at least 1/120 and more than twice its mean over the 60 m around.
function quickCorners(wp, loop) {
  const k = curvature(wp, loop), n = k.length, at = i => Math.abs(k[loop ? ((i % n) + n) % n : Math.max(0, Math.min(n - 1, i))]); const out = [];
  let prev = -99;
  for (let i = 2; i < n - 2; i++) {
    const s = (at(i - 1) + at(i) + at(i + 1)) / 3; let m = 0, c = 0;
    for (let o = -7; o <= 7; o++) if (Math.abs(o) > 2) { m += at(i + o); c++; }
    m /= c;
    if (s > 1 / 120 && s > 2 * m && i - prev > 6) { out.push(i); prev = i; }
  }
  return out;
}

for (const pre of which) {
  const st = STAGES[pre], j0 = JSON.parse(readFileSync(join(HERE, 'srtm_bakes', pre + '_srtm', pre + '_stage.json'), 'utf8'));
  const jOld = JSON.parse(readFileSync(join(OLD, pre + '_stage.json'), 'utf8')), loop = !!j0.loop;
  const map = ptsOf(j0), old = ptsOf(jOld), n = old.length, proj = makeProjection(j0.lat0, j0.lon0);
  const sampleXZ = (x, z) => { const ll = proj.toLL(x, z); return lidar.sample(ll.lat, ll.lon); };
  const pts = []; for (const q of map) for (const dx of [-50, 0, 50]) for (const dz of [-50, 0, 50]) pts.push(proj.toLL(q.x + dx, q.z + dz));
  await lidar.prepare(pts);
  const { skip, hold } = alignSetup(j0, map, SP, HOLD_START_M[pre] || 0);
  const sol = args.includes('--solve') ? alignLine(map, { loop, spacing: SP, sampleXZ, paved: st.paved, skip, hold, mph: STAGE_MPH[pre] ?? 35,
    ...Object.fromEntries(['alpha', 'gamma', 'delta', 'wMid', 'wMap', 'wEdge', 'mapTube', 'wMapAlone'].filter(k => opt('--' + k, null)).map(k => [k, +opt('--' + k)])) }) : null;
  const neu = sol ? sol.wp : ptsOf(JSON.parse(readFileSync(join(RES, pre + '_stage.json'), 'utf8')));
  const len = w => { let s = 0; for (let i = 0; i + (loop ? 0 : 1) < w.length; i++) { const b = w[(i + 1) % w.length]; s += Math.hypot(b.x - w[i].x, b.z - w[i].z); } return s; };
  const one = (wp, tag) => {
    const real = realLine(wp, map, loop, sampleXZ, { skip, paved: st.paved });
    const r = judge(reversals(wp, loop), real.line, loop);
    const k = curvature(wp, loop); let tv = 0; for (let i = 1; i < k.length; i++) tv += Math.abs(k[i] - k[i - 1]);
    let kmax = 0; for (const v of k) kmax = Math.max(kmax, Math.abs(v));
    const off = wp.map((_, i) => Number.isFinite(real.sh.a[i]) && Number.isFinite(real.sh.z[i]) ? Math.abs((real.sh.a[i] + real.sh.z[i]) / 2) : NaN);
    const clear = off.map((v, i) => real.sh.z[i] - real.sh.a[i] <= st.paved + 4.5 ? v : NaN);
    // pavement hanging off the shelf
    let hang = 0; const P = st.paved / 2; for (let i = 0; i < wp.length; i++) { if (real.sh.a[i] > -P + 0.8 || real.sh.z[i] < P - 0.8) hang++; }
    const mo = offsetTo(wp, map, loop).map(Math.abs);
    const fr = r.filter(q => !q.real), conf = q => { let c = 0, t = 0; for (let i = q.a; i <= q.b; i++) { t++; if (real.conf[((i % wp.length) + wp.length) % wp.length]) c++; } return c / t; };
    const qc = quickCorners(wp, loop);
    return { tag, km: len(wp) / 1000, rev: r.length, falseRev: fr.length, falseOnShelf: fr.filter(q => conf(q) >= 0.5).length, quick: qc.length, tv: tv * 1000 / wp.length / 4 * 1000, minR: 1 / kmax,
      off95: med(clear, 0.95), offMax: med(clear, 1), over3: clear.filter(v => v > 3).length, hang, mapMax: Math.max(...mo), map95: med(mo, 0.95), fr, qc, real, r };
  };
  const A = one(map, 'map'), B = one(old, 'old'), C = one(neu, 'new');
  for (const q of [A, B, C]) console.log(`${pre.padEnd(8)} ${q.tag.padEnd(4)} ${q.km.toFixed(3)} km  reversals ${String(q.rev).padStart(3)}  FALSE ${String(q.falseRev).padStart(3)} (${q.falseOnShelf} where the shelf is clear)  quick corners ${String(q.quick).padStart(3)}  curv. change ${q.tv.toFixed(0).padStart(5)}/km  Rmin ${q.minR.toFixed(1).padStart(5)}  off shelf middle p95 ${q.off95.toFixed(2)} max ${q.offMax.toFixed(2)} over3 ${q.over3}  hanging ${String(q.hang).padStart(4)}  from map p95 ${q.map95.toFixed(2)} max ${q.mapMax.toFixed(2)}`);
  if (args.includes('--list')) for (const q of C.fr) console.log(`      false at ${q.i * SP} m (${q.a * SP}-${q.b * SP}) real turns ${q.realBeforeDeg.toFixed(1)}/${q.realAfterDeg.toFixed(1)} deg`);
  const hs = j => { const o = []; for (let i = 1; i < j.xyz.length; i += 3) o.push(j.xyz[i]); return o; }, jn = JSON.parse(readFileSync(join(RES, pre + '_stage.json'), 'utf8'));
  console.log(`${pre.padEnd(8)} quick humps (grade 1.5 % one way and back inside 60 m): old ${humps(hs(jOld), loop).length}, Resources ${humps(hs(jn), loop).length}`);
  rows.push({ pre, A, B, C });
  if (OUT) { mkdirSync(OUT, { recursive: true }); writeFileSync(join(OUT, pre + '_lines.json'), JSON.stringify({ pre, loop, map, old, neu, real: C.real.line, conf: Array.from(C.real.conf), kOld: Array.from(curvature(old, loop)), kNew: Array.from(curvature(neu, loop)), kMap: Array.from(curvature(map, loop)), kReal: Array.from(curvature(C.real.line, loop)),
    falseOld: B.fr.map(q => q.i), falseNew: C.fr.map(q => q.i), quickOld: B.qc, quickNew: C.qc, lat0: j0.lat0, lon0: j0.lon0 })); }
}

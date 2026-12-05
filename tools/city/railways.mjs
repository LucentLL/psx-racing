// CITY RAIL (2026-12-04): Charlotte's mapped railways, from the layer already
// fetched by fetch/fetch_layers.mjs (layers/railways.json, pinned to the road
// snapshot 2026-09-12T02:44:33Z), into Assets/PSXRacing/Resources/charlotte_rail.txt
// for CityRail.cs. Nothing is downloaded.
//
//   node tools/city/railways.mjs [path/to/layers/railways.json]
//
// Kept: every way inside the city's height grid (charlotte_dem.bytes' extent)
// tagged railway=rail | light_rail | tram (drawn) or disused | abandoned |
// construction (counted, never drawn), platforms (listed: where stations are
// mapped), and the level_crossing / crossing nodes. No name, operator or
// network tag is written (the game is sold: no railroad names).
//
// THE LINE IS CURVED HERE, the way the roads' lines are smoothed before the
// game sees them: each way is resampled at 1 m, Gaussian-smoothed along its
// length (sigma by kind: a main line 9 m, a light rail 6 m, a yard or siding
// 3.5 m, a street tram 2.5 m; the two ends pinned, so ways that meet still
// meet), resampled at 1 m and written with Douglas-Peucker (2 cm, pieces at most 12 m). Plain text in the city's plan metres
// (export_osm.mjs's toX / toZ):
//   R <way id> <kind> <service or -> <bridge 0|1> <tunnel 0|1> <layer> <embankment|cutting|-> <x,z> ...
//   L <node id> <level_crossing|crossing> <x,z>
//   P <way id> <light_rail|tram|rail> <x,z centre>          (a platform)
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const here = dirname(fileURLToPath(import.meta.url));
const src = process.argv[2] || join(here, 'cache', 'layers', 'railways.json');
const res = join(here, '..', '..', 'Assets', 'PSXRacing', 'Resources');
const out = join(res, 'charlotte_rail.txt');

const LAT0 = 35.18456015184093, LON0 = -80.81770185962013;   // export_osm.mjs
const M_LAT = 111132, M_LON = 111320 * Math.cos(LAT0 * Math.PI / 180);
const toX = lon => (lon - LON0) * M_LON;
const toZ = lat => (lat - LAT0) * M_LAT;

// the city's extent: the height grid's header (CityElevation.LoadDem: magic, version, nx, nz, x0, z0, cell)
const dem = readFileSync(join(res, 'charlotte_dem.bytes'));
const nx = dem.readInt32LE(8), nz = dem.readInt32LE(12);
const x0 = dem.readFloatLE(16), z0 = dem.readFloatLE(20), cell = dem.readFloatLE(24);
const box = { x0, z0, x1: x0 + (nx - 1) * cell, z1: z0 + (nz - 1) * cell };
const inBox = p => p[0] >= box.x0 && p[0] <= box.x1 && p[1] >= box.z0 && p[1] <= box.z1;

const raw = readFileSync(src);
const sha = createHash('sha256').update(raw).digest('hex');
const j = JSON.parse(raw.toString('utf8'));
const DRAWN = new Set(['rail', 'light_rail', 'tram']);
const COUNTED = new Set(['disused', 'abandoned', 'construction']);
const RESAMPLE = 1.0, DP_TOL = 0.02, MAX_SEG = 12;

// Douglas-Peucker on the curved line: no point leaves the curve by more than DP_TOL, no piece longer than MAX_SEG
function simplify(q) {
  const keep = new Uint8Array(q.length); keep[0] = keep[q.length - 1] = 1;
  const st = [[0, q.length - 1]];
  while (st.length) {
    const [a, b] = st.pop();
    if (b - a < 2) continue;
    const ax = q[a][0], az = q[a][1], dx = q[b][0] - ax, dz = q[b][1] - az, L = Math.hypot(dx, dz) || 1e-9;
    let worst = -1, wi = -1;
    for (let i = a + 1; i < b; i++) { const d = Math.abs((q[i][0] - ax) * dz - (q[i][1] - az) * dx) / L; if (d > worst) { worst = d; wi = i; } }
    if (worst > DP_TOL || L > MAX_SEG) { keep[wi] = 1; st.push([a, wi], [wi, b]); }
  }
  return q.filter((_, i) => keep[i]);
}

function sigmaFor(t) {
  if (t.railway === 'tram') return 2.5;
  if (t.service === 'yard' || t.service === 'siding' || t.service === 'crossover') return 3.5;
  if (t.railway === 'light_rail') return 6;
  return 9;
}

function resample(p, step) {
  const s = [0];
  for (let i = 1; i < p.length; i++) s.push(s[i - 1] + Math.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]));
  const L = s[s.length - 1];
  const n = Math.max(1, Math.round(L / step));
  const q = []; let k = 0;
  for (let i = 0; i <= n; i++) {
    const at = L * i / n;
    while (k + 2 < s.length && s[k + 1] < at) k++;
    const d = s[k + 1] - s[k], t = d > 1e-9 ? Math.min(1, Math.max(0, (at - s[k]) / d)) : 0;
    q.push([p[k][0] + (p[k + 1][0] - p[k][0]) * t, p[k][1] + (p[k + 1][1] - p[k][1]) * t]);
  }
  return { q, L };
}

function smooth(p, sigma) {
  const { q } = resample(p, 1.0);
  const n = q.length;
  if (n < 5) return p;
  const R = Math.ceil(sigma * 2.5);
  const w = []; for (let k = -R; k <= R; k++) w.push(Math.exp(-0.5 * (k / sigma) ** 2));
  const o = q.map(v => v.slice());
  for (let i = 1; i < n - 1; i++) {
    // the window shrinks symmetrically toward the pinned ends (an end never drifts)
    const r = Math.min(R, i, n - 1 - i);
    let sx = 0, sz = 0, sw = 0;
    for (let k = -r; k <= r; k++) { const ww = w[k + R]; sx += q[i + k][0] * ww; sz += q[i + k][1] * ww; sw += ww; }
    o[i] = [sx / sw, sz / sw];
  }
  return o;
}

const lines = [
  '# charlotte_rail: OSM railways (tools/city/railways.mjs), plan metres (x east, z north), curved (Gaussian along the line)',
  `# source layers/railways.json sha256 ${sha} osm_base ${j.osm3s && j.osm3s.timestamp_osm_base || '?'}`,
  `# extent ${box.x0.toFixed(0)},${box.z0.toFixed(0)} .. ${box.x1.toFixed(0)},${box.z1.toFixed(0)} (charlotte_dem.bytes)`,
  '# R <way id> <kind> <service|-> <bridge> <tunnel> <layer> <embankment|cutting|-> <x,z> ...',
  '# L <node id> <level_crossing|crossing> <x,z>',
  '# P <way id> <light_rail|tram|rail> <x,z centre>',
];
const km = {};
let nR = 0, nL = 0, nP = 0;
const ways = j.elements.filter(e => e.type === 'way' && e.geometry && e.geometry.length >= 2).sort((a, b) => a.id - b.id);
for (const w of ways) {
  const t = w.tags || {};
  const pts = w.geometry.map(g => [toX(g.lon), toZ(g.lat)]);
  if (!pts.some(inBox)) continue;
  if (t.railway === 'platform') {
    let cx = 0, cz = 0; for (const p of pts) { cx += p[0]; cz += p[1]; }
    const kind = t.light_rail === 'yes' ? 'light_rail' : t.tram === 'yes' ? 'tram' : 'rail';
    lines.push(`P ${w.id} ${kind} ${(cx / pts.length).toFixed(1)},${(cz / pts.length).toFixed(1)}`);
    nP++;
    continue;
  }
  if (!DRAWN.has(t.railway) && !COUNTED.has(t.railway)) continue;
  if (t.area === 'yes') continue;
  const sm = DRAWN.has(t.railway) ? smooth(pts, sigmaFor(t)) : pts;
  const { q, L } = resample(sm, RESAMPLE);
  const key = `${t.railway}/${t.service || 'main'}`;
  km[key] = (km[key] || 0) + L / 1000;
  const bridge = t.bridge && t.bridge !== 'no' ? 1 : 0;
  const tunnel = t.tunnel && t.tunnel !== 'no' ? 1 : 0;
  const layer = parseInt(t.layer || '0', 10) || 0;
  const earth = t.embankment === 'yes' ? 'embankment' : t.cutting === 'yes' ? 'cutting' : '-';
  lines.push(`R ${w.id} ${t.railway} ${t.service || '-'} ${bridge} ${tunnel} ${layer} ${earth} ` + simplify(q).map(p => p[0].toFixed(2) + ',' + p[1].toFixed(2)).join(' '));
  nR++;
}
for (const e of j.elements) {
  if (e.type !== 'node' || !e.tags) continue;
  const r = e.tags.railway;
  if (r !== 'level_crossing' && r !== 'crossing') continue;
  const p = [toX(e.lon), toZ(e.lat)];
  if (!inBox(p)) continue;
  lines.push(`L ${e.id} ${r} ${p[0].toFixed(2)},${p[1].toFixed(2)}`);
  nL++;
}
writeFileSync(out, lines.join('\n') + '\n');
console.log(`rail: ${nR} ways, ${nL} crossing nodes, ${nP} platforms in the city's extent -> ${out}`);
for (const k of Object.keys(km).sort()) console.log(`  ${k}: ${km[k].toFixed(2)} km`);

// bake_side.mjs - the real roads that meet a mountain stage (ALIGN-1217).
//
//   node tools/roads/bake_side.mjs <prefix>|all [--list]
//
// The owner, 2026-12-17: "Im also confused how they can be based on real roads, but they are loops with no roads
// connecting to them." The stages were baked as the race route alone. This reads the map file the stage came from (the
// cached Overpass answer: every highway in the box, nothing new is fetched), finds every road that meets the route, and
// writes one file the stage builder lays as real roads (Editor/PSXRacingBuilder.StageSideRoads.cs):
//
//   Art/<stage>/<pre>_side.json   { version, stage, baseM, roads: [ {
//       st        metres along the route where it meets it          side    +1 right, -1 left of the route's direction
//       cls, name, ref, w (paved width, m), gravel, centre (a centre line), edge (white edge lines), stop
//       xz, y     its own centre line outward from the route's, every 4 m, y above baseM
//       st2, side2  where it comes back to the route (a ramp pair, an overlook loop); -1 when it does not
//       end       why it ends where it does } ] }
//
// Found by shared map nodes (the same latitude and longitude), so a road that passes over or under is not one of them.
// Its line is laid like the stage's own (align.mjs, on the lidar shelf), its heights are the lidar's, eased onto the race
// road over the first 30 m. It runs on until a driver on the race road cannot see its end: round a bend behind the trees,
// over a crest, or 320 m.
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { makeProjection } from './lib.mjs';
import { open3dep, dem1m, dem13, STAGES, loadStage } from './lib3dep.mjs';
import { tangents, gaussSmooth } from './bench.mjs';
import { alignLine, fitProfile } from './align.mjs';

const HERE = dirname(fileURLToPath(import.meta.url)), ROOT = join(HERE, '..', '..');
const args = process.argv.slice(2), LIST = args.includes('--list');
const cache = process.env.PSX_ROADS_CACHE || join(HERE, 'cache');
const SP = 4, MAX_M = 320, MIN_M = 130, NODE_TOL = 8, EDGE_TOL = 4.5;
const store = open3dep({ offline: true }); store.saveLedger = () => {};
// (sidegrade-1223) a side road's grade beside the race road: over the first metres, then until so many metres along it
const MOUTH_M = 8, MOUTH_G = 0.06, NEAR_M = 40, NEAR_G = 0.146, DEEP_M = 6;
const lidar = dem1m(store, 0), dem10 = dem13(store, 0);

/// What a road of each class is: paved width (m), gravel when the map does not say, lines, rank.
const KIND = {
  trunk: { w: 7.3, centre: 1, edge: 1, rank: 8 }, primary: { w: 7.0, centre: 1, edge: 1, rank: 7 }, secondary: { w: 6.7, centre: 1, edge: 1, rank: 6 },
  tertiary: { w: 6.1, centre: 1, edge: 0, rank: 5 }, trunk_link: { w: 5.2, rank: 5 }, primary_link: { w: 5.2, rank: 5 }, secondary_link: { w: 5.0, rank: 4 }, tertiary_link: { w: 5.0, rank: 4 },
  unclassified: { w: 5.5, centre: 0, rank: 3 }, residential: { w: 5.2, rank: 3 }, living_street: { w: 5.0, rank: 2 }, service: { w: 4.2, rank: 1 }, track: { w: 3.2, gravel: 1, rank: 0 },
  construction: { w: 6.1, centre: 1, rank: 5 },       // the Parkway's Helene closures: the road is there (fetch_loop prices it as road)
};
const PARKWAY = /blue ridge parkway/i;
/// (sidegrade-1223) What the overhead photo shows where the map's line cannot be a road (NC OneMap Orthoimagery_Latest, looked at
/// 2026-12-23, reference only): st = the mouth's metres in this file, none = no street there in the photo nor on the lidar, xz = the
/// drive's own middle read off the photo, from the race road's middle outward.
const PHOTO = {
  swa: [{ st: 7887, gravel: 1, xz: [349, 224.5, 351, 231, 350, 237, 347.5, 243, 342.5, 248, 335, 251.5, 329, 254] }],      // onto the level yard in the mouth of the draw (the lidar ends it there too); nothing joins at 8,092 m
  lure: [{ st: 672, none: 1 }, { st: 3398, none: 1 },                                                                // Heming Way, Spruce Hill: woods and the roofs of houses
    { st: 4137, gravel: 1, xz: [1006, -86.5, 1000, -78.5, 990, -73, 978, -69, 966, -66, 952, -65.5, 938, -67, 927, -68] },    // along the foot of the hill to the house
    { st: 8694, xz: [-2761, 1068, -2759.5, 1076, -2757, 1085, -2754.5, 1095, -2752.5, 1105, -2750, 1113, -2747, 1121, -2742, 1129, -2738, 1138, -2734, 1148, -2730, 1158, -2726.5, 1169, -2722, 1180] }],      // Buena Vista
};

function nearest(line, loop, x, z, i0 = 0, i1 = line.length) {
  let best = { d: Infinity, s: 0, i: 0 };
  const n = line.length;
  for (let i = i0; i < i1; i++) {
    const k = i + 1 < n ? i + 1 : loop ? 0 : -1; if (k < 0) continue;
    const ax = line[i].x, az = line[i].z, ex = line[k].x - ax, ez = line[k].z - az, L2 = ex * ex + ez * ez || 1e-9;
    const t = Math.max(0, Math.min(1, ((x - ax) * ex + (z - az) * ez) / L2)), qx = ax + ex * t - x, qz = az + ez * t - z, d = Math.hypot(qx, qz);
    if (d < best.d) { const L = Math.sqrt(L2); best = { d, s: (i + t) * SP, i, t, x: ax + ex * t, z: az + ez * t, tx: ex / L, tz: ez / L }; }
  }
  return best;
}
const resample = (pts, step) => {
  const out = [{ ...pts[0] }]; let need = step, acc = 0;
  for (let i = 1; i < pts.length; i++) {
    let a = pts[i - 1]; const b = pts[i]; let L = Math.hypot(b.x - a.x, b.z - a.z);
    while (acc + L >= need) { const t = (need - acc) / L; a = { x: a.x + (b.x - a.x) * t, z: a.z + (b.z - a.z) * t }; out.push(a); L = Math.hypot(b.x - a.x, b.z - a.z); acc = need; need += step; }
    acc += L;
  }
  return out;
};
const lenOf = p => { let s = 0; for (let i = 1; i < p.length; i++) s += Math.hypot(p[i].x - p[i - 1].x, p[i].z - p[i - 1].z); return s; };
const smooth01 = t => { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); };

async function bake(pre) {
  const st = STAGES[pre], S = loadStage(ROOT, pre), { json, loop, wp, n } = S, proj = makeProjection(json.lat0, json.lon0);
  const mapJ = JSON.parse(readFileSync(join(HERE, 'srtm_bakes', pre + '_srtm', pre + '_stage.json'), 'utf8')), map = [];
  for (let i = 0; i < mapJ.xyz.length; i += 3) map.push({ x: mapJ.xyz[i], z: mapJ.xyz[i + 2] });
  const bank = JSON.parse(readFileSync(join(ROOT, 'Assets', 'PSXRacing', 'Art', st.art, pre + '_bank.json'), 'utf8'));
  const osm = JSON.parse(readFileSync(join(cache, st.osm), 'utf8')), near = S.grid('near');
  // Lake Lure's map file holds its public roads; its service roads are a file of their own (the same day, 2024-09-20)
  if (st.osmService) { const have = new Set(osm.elements.map(e => e.id)); for (const e of JSON.parse(readFileSync(join(cache, st.osmService), 'utf8')).elements) if (e.type === 'way' && !have.has(e.id)) osm.elements.push(e); }
  // the stage's world file lays the Chimney Rock Park road itself, over its own bridge
  const worldF = join(ROOT, 'Assets', 'PSXRacing', 'Art', st.art, pre + '_world.json'), world = existsSync(worldF) ? JSON.parse(readFileSync(worldF, 'utf8')) : null;
  const ground = (x, z) => { const fx = (x - near.originX) / near.cell, fz = (z - near.originZ) / near.cell, c = Math.max(0, Math.min(near.cols - 2, Math.floor(fx))), r = Math.max(0, Math.min(near.rows - 2, Math.floor(fz))), u = fx - c, w = fz - r, D = near.data, k = r * near.cols + c;
    return ((D[k] * (1 - u) + D[k + 1] * u) * (1 - w) + (D[k + near.cols] * (1 - u) + D[k + near.cols + 1] * u) * w) * 0.1; };
  // a grid over the map line, so "how far is this from the route" is cheap
  const cell = 24, hash = new Map(); map.forEach((p, i) => { const k = Math.floor(p.x / cell) + ',' + Math.floor(p.z / cell); (hash.get(k) || hash.set(k, []).get(k)).push(i); });
  const toMap = (x, z) => { let b = { d: Infinity }; const cx = Math.floor(x / cell), cz = Math.floor(z / cell);
    for (let a = -1; a <= 1; a++) for (let c = -1; c <= 1; c++) for (const i of hash.get((cx + a) + ',' + (cz + c)) || []) { const q = nearest(map, loop, x, z, i, i + 1); if (q.d < b.d) b = q; } return b; };

  // ---------------------------------------------------------------- the graph
  const nodes = new Map(), edges = [];
  const nid = g => { const k = g.lat.toFixed(7) + ',' + g.lon.toFixed(7); let q = nodes.get(k); if (!q) { const p = proj.toXZ(g.lat, g.lon); nodes.set(k, q = { k, x: p.x, z: p.z, e: [] }); } return q; };
  const box = { x0: near.originX, z0: near.originZ, x1: near.originX + near.cols * near.cell, z1: near.originZ + near.rows * near.cell };
  for (const w of osm.elements) {
    if (w.type !== 'way' || !w.geometry || !w.tags || !KIND[w.tags.highway]) continue;
    if (/^(private|no)$/.test(w.tags.access || '') && w.tags.highway === 'track') continue;
    for (let i = 0; i + 1 < w.geometry.length; i++) {
      const a = nid(w.geometry[i]), b = nid(w.geometry[i + 1]); if (a === b) continue;
      if (Math.max(a.x, b.x) < box.x0 || Math.min(a.x, b.x) > box.x1 || Math.max(a.z, b.z) < box.z0 || Math.min(a.z, b.z) > box.z1) continue;
      const e = { a, b, w, L: Math.hypot(b.x - a.x, b.z - a.z), route: false }; edges.push(e); a.e.push(e); b.e.push(e);
    }
  }
  const onRoute = new Map(), dR = q => { if (!onRoute.has(q.k)) onRoute.set(q.k, toMap(q.x, q.z)); return onRoute.get(q.k); };
  for (const e of edges) {
    const m = Math.max(2, Math.ceil(e.L / 4)); let near4 = 0, near8 = 0, par = 0;
    for (let k = 0; k <= m; k++) { const x = e.a.x + (e.b.x - e.a.x) * k / m, z = e.a.z + (e.b.z - e.a.z) * k / m, q = toMap(x, z); if (q.d < EDGE_TOL) near4++; if (q.d < NODE_TOL) near8++; if (q.d < NODE_TOL && Math.abs(((e.b.x - e.a.x) * q.tx + (e.b.z - e.a.z) * q.tz) / e.L) > 0.82) par++; }
    e.route = near4 / (m + 1) >= 0.8 && par / (m + 1) >= 0.7 || near8 === m + 1 && par === m + 1;
  }
  // ---------------------------------------------------------------- the arms
  const arms = [], usedFirst = new Set();
  for (const N of nodes.values()) {
    const q = dR(N); if (!(q.d < NODE_TOL) || !N.e.some(e => e.route)) continue;
    for (const e0 of N.e) {
      if (e0.route || usedFirst.has(e0)) continue;
      const path = [N], ways = []; let cur = N, e = e0, L = 0, joins = null; const seen = new Set([N]);
      while (true) {
        const M = e.a === cur ? e.b : e.a; ways.push(e.w); path.push(M); L += e.L; usedFirst.add(e0);
        if (seen.has(M)) break; seen.add(M);
        if (M.e.some(f => f.route) && dR(M).d < NODE_TOL) { joins = M; usedFirst.add(e); break; }
        if (L > 420) break;
        const dx = M.x - cur.x, dz = M.z - cur.z, D = Math.hypot(dx, dz) || 1; let best = null;
        for (const f of M.e) {
          if (f === e || f.route) continue; const O = f.a === M ? f.b : f.a, ux = O.x - M.x, uz = O.z - M.z, U = Math.hypot(ux, uz) || 1;
          const c = (dx * ux + dz * uz) / D / U; let score = c + (f.w.id === e.w.id ? 0.8 : 0) + (f.w.tags.name && f.w.tags.name === e.w.tags.name ? 0.4 : 0) + 0.05 * KIND[f.w.tags.highway].rank;
          if (c > (f.w.id === e.w.id ? -0.5 : 0.35) && (!best || score > best.score)) best = { f, score };
        }
        if (!best) break; cur = M; e = best.f;
      }
      arms.push({ N, q, path, ways, w: ways[0], L, joins, rank: KIND[ways[0].tags.highway].rank });
    }
  }
  // ---------------------------------------------------------------- which of them, and what they are
  const pickOut = []; const drop = {}; const dropFor = why => { drop[why] = (drop[why] || 0) + 1; };
  for (const a of arms) {
    const t = a.w.tags, cls = t.highway, k = KIND[cls];
    const drive = cls === 'service' && /driveway|parking_aisle|drive-through|alley/.test(t.service || '');
    if (a.L < 22) { dropFor('shorter than 22 m'); continue; }
    if (cls === 'service' && !t.name && !a.joins && a.L < (drive ? 70 : 45)) { dropFor('small driveway'); continue; }
    if (cls === 'track' && a.L < 60) { dropFor('short track'); continue; }
    if (world && world.parkRoad && cls === 'service' && Math.abs(a.q.s - world.parkRoad.mouthSt) < 12) { dropFor('the park road, laid by the world file'); continue; }
    const unpaved = /gravel|unpaved|dirt|ground|compacted|earth|grass|pebble|sand/.test(t.surface || ''), paved = /asphalt|paved|concrete|chipseal/.test(t.surface || '') && !unpaved;
    const pk = PARKWAY.test(t.name || '');
    let w = k.w; const wt = parseFloat(t.width); if (wt > 2.4 && wt < 14) w = wt; else if (pk && /secondary|trunk|primary|construction|tertiary/.test(cls)) w = 6.1; else if (t.oneway === 'yes' && !/link/.test(cls) && cls !== 'service') w = Math.min(w, 5.2); else if (drive) w = 3.4;
    const lanes = parseInt(t.lanes); if (lanes >= 3 && !(wt > 0)) w = lanes * 3.4;
    pickOut.push({ ...a, wayRef: a.w, cls, paveW: w, w, gravel: unpaved || (!paved && (k.gravel || drive && a.L > 120)) ? 1 : 0, centre: !(unpaved) && (pk && !/link|service/.test(cls) || k.centre) && t.oneway !== 'yes' ? 1 : 0, edge: !pk && k.edge ? 1 : 0, name: t.name || '', ref: t.ref || '', oneway: t.oneway || '', pk });
  }
  // two mouths within 14 m of each other on the same side: the bigger road keeps the place
  pickOut.sort((a, b) => b.rank - a.rank || b.L - a.L);
  const kept = [];
  for (const a of pickOut) {
    const m = a.path[Math.min(a.path.length - 1, 1)], sg = Math.sign((m.x - a.q.x) * a.q.tz - (m.z - a.q.z) * a.q.tx) || 1; a.side = sg;
    const lap = n * SP, gap = (p, q) => { const d = Math.abs(p - q); return loop ? Math.min(d, lap - d) : d; };
    if (!loop && (a.q.s < 30 || a.q.s > (n - 1) * SP - 30)) {
      // a route with ends: the road itself goes on past them - the arm straight ahead of the end, of a real road's class
      const atEnd = a.q.s >= 30, E = map[atEnd ? n - 1 : 0], I = map[atEnd ? n - 6 : 5], hx = E.x - I.x, hz = E.z - I.z, hL = Math.hypot(hx, hz) || 1, pk = resample(a.path, 4), far = pk[Math.min(pk.length - 1, 8)];
      const c = ((far.x - E.x) * hx + (far.z - E.z) * hz) / hL / (Math.hypot(far.x - E.x, far.z - E.z) || 1);
      if (c > 0.6 && a.L > 60 && !a.joins && !kept.some(b => b.cont === (atEnd ? 2 : 1))) { a.cont = atEnd ? 2 : 1; a.side = 1; kept.push(a); } else dropFor('at the route\'s own end');
      continue;
    }
    if (kept.some(b => b.side === sg && gap(b.q.s, a.q.s) < 8 + (b.w + a.w) / 2)) { dropFor('in a bigger mouth'); continue; }
    const inSpan = (json.bridges || []).concat(json.tunnels || []); let on = false; for (let k = 0; k + 1 < inSpan.length; k += 2) if (a.q.s > inSpan[k] - 20 && a.q.s < inSpan[k + 1] + 20) on = true;
    if (on) { dropFor('on a bridge or in a tunnel'); continue; }
    kept.push(a);
  }
  // ---------------------------------------------------------------- lines, heights, ends
  const pts = []; for (const a of kept) for (const p of a.path) for (const dx of [-45, 0, 45]) for (const dz of [-45, 0, 45]) pts.push(proj.toLL(p.x + dx, p.z + dz));
  for (const a of kept) for (const p of resample(a.path, 40)) for (const dx of [-45, 0, 45]) for (const dz of [-45, 0, 45]) pts.push(proj.toLL(p.x + dx, p.z + dz));
  // a lidar tile outside the cache reads as the 12 m grid; nothing is fetched
  let miss = 0; const ok = [];
  for (const p of pts) { try { await lidar.prepare([p]); ok.push(p); } catch { miss++; } }
  const sampleXZ = (x, z) => { const ll = proj.toLL(x, z); try { const h = lidar.sample(ll.lat, ll.lon); if (Number.isFinite(h)) return h; } catch { } return ground(x, z) + json.baseM; };
  const gone = [];                                          // the mouths of the streets that are not there (x, z): the village's own short mouths leave them out too
  for (const f of PHOTO[pre] || []) {
    const at = a => nearest(wp, loop, a.q.x, a.q.z).s, a = kept.filter(a => !a.cont && Math.abs(at(a) - f.st) < 6)[0]; if (!a) throw new Error(`${pre}: no side road at ${f.st} m for the photo's word on it`);
    if (f.none) { console.log(`   ${pre} ${f.st} m ${a.name || a.cls}: not laid, no street there in the overhead photo`); kept.splice(kept.indexOf(a), 1); gone.push(+a.q.x.toFixed(1), +a.q.z.toFixed(1)); dropFor('no street there in the overhead photo'); continue; }
    a.path = []; for (let k = 0; k + 1 < f.xz.length; k += 2) a.path.push({ x: f.xz[k], z: f.xz[k + 1], k: `photo ${f.st} ${k}` });
    a.q = { ...a.q, x: f.xz[0], z: f.xz[1] }; a.ways = [a.wayRef]; a.joins = null; a.photo = f; if (f.gravel) { a.gravel = 1; a.centre = 0; }
  }
  const roads = [];
  const taken = new Map();                                  // map nodes of the roads already laid (the bigger ones first)
  for (const a of kept) {
    // two side roads that meet each other: the smaller one ends on the bigger one's edge (a ramp that becomes the road it leads to)
    a.meet = null;
    for (let k = 1; k < a.path.length; k++) { const o = taken.get(a.path[k].k); if (o) { a.path = a.path.slice(0, k + 1); a.joins = null; a.meet = o; break; } }
    let line = resample(a.path.map(p => ({ x: p.x, z: p.z })), SP);
    if (a.joins && lenOf(line) % SP > 1) line.push({ x: a.joins.x, z: a.joins.z });
    if (line.length < 6) { dropFor('too short to lay'); continue; }
    // from the map's junction to the route's own line
    const j0 = nearest(wp, loop, a.q.x, a.q.z, ...(() => { const c = a.q.i; return loop ? [0, n] : [Math.max(0, c - 12), Math.min(n, c + 12)]; })());
    if (a.cont) {
      // from the route's own last point, on its own heading
      const E = wp[a.cont === 2 ? n - 1 : 0], I = wp[a.cont === 2 ? n - 3 : 2], hl = Math.hypot(E.x - I.x, E.z - I.z), hx = (E.x - I.x) / hl, hz = (E.z - I.z) / hl;
      let k = 0; while (k < line.length - 6 && (line[k].x - E.x) * hx + (line[k].z - E.z) * hz < 10) k++;
      line = resample([{ x: E.x, z: E.z }, { x: E.x + hx * 4, z: E.z + hz * 4 }, ...line.slice(k)], SP);
      Object.assign(j0, { x: E.x, z: E.z, i: a.cont === 2 ? n - 2 : 0, t: a.cont === 2 ? 1 : 0, s: a.cont === 2 ? (n - 1) * SP : 0, tx: hx, tz: hz });
      a.paveW = st.paved;
    }
    const end2 = a.joins ? (() => { const q2 = dR(a.joins); return nearest(wp, loop, q2.x, q2.z); })() : null;
    if (line.length < 6) { dropFor('too short to lay'); continue; }
    const d0 = { x: j0.x - line[0].x, z: j0.z - line[0].z }, onto = a.meet && a.meet.rec ? (() => { const o = a.meet.rec, l = o.y.map((_, i) => ({ x: o.xz[2 * i], z: o.xz[2 * i + 1] })); return nearest(l, false, line.at(-1).x, line.at(-1).z); })() : end2,
      dE = onto ? { x: onto.x - line.at(-1).x, z: onto.z - line.at(-1).z } : { x: 0, z: 0 }, Ltot = lenOf(line);
    line = line.map((p, i) => { const s = i * SP, u = 1 - smooth01(s / Math.min(36, onto ? Ltot * 0.6 : 36)), v = onto ? 1 - smooth01((Ltot - s) / Math.min(36, Ltot * 0.6)) : 0; return { x: p.x + d0.x * u + dE.x * v, z: p.z + d0.z * u + dE.z * v }; });
    // how far the race road's own pavement and shoulder reach: no shelf is read there
    const outOf = l => l.map((p, i) => a.cont ? Math.max(i * SP, 0) : nearest(wp, loop, p.x, p.z).d); let M = line.length, rd = outOf(line);
    if (M >= 12) {
      const al = alignLine(line, { loop: false, spacing: SP, sampleXZ, paved: a.w, mph: 22, mapTube: 2.2, skip: i => rd[i] < 16, hold: i => i < (a.cont ? 4 : 3) || (onto && i > M - 4) ? 6 : rd[i] < 14 ? 1.2 : 0 });
      const keep0 = line[0], keepE = line[M - 1]; line = al.wp; line[0] = keep0; if (onto) line[M - 1] = keepE;
    }
    // the road going on past the route's end leaves on the route's own heading and bends away from it as a curve, not a corner
    if (a.cont && M > 14) {
      const at2 = a.cont === 2, E = wp[at2 ? n - 1 : 0], I = wp[at2 ? n - 2 : 1], hl = Math.hypot(E.x - I.x, E.z - I.z), K = 10, Q = line[K], R2 = line[K + 2], P2 = line[K - 2], ql = Math.hypot(R2.x - P2.x, R2.z - P2.z), D = Math.hypot(Q.x - E.x, Q.z - E.z) * 0.36;
      const b1 = { x: E.x + (E.x - I.x) / hl * D, z: E.z + (E.z - I.z) / hl * D }, b2 = { x: Q.x - (R2.x - P2.x) / ql * D, z: Q.z - (R2.z - P2.z) / ql * D }, bez = [];
      for (let k = 0; k < 80; k++) { const t = k / 80, u = 1 - t; bez.push({ x: u * u * u * E.x + 3 * u * u * t * b1.x + 3 * u * t * t * b2.x + t * t * t * Q.x, z: u * u * u * E.z + 3 * u * u * t * b1.z + 3 * u * t * t * b2.z + t * t * t * Q.z }); }
      const r2 = resample([...bez, ...line.slice(K)], SP); line = line.map((p, i) => r2[Math.min(i, r2.length - 1)]).filter((p, i, l) => !i || p !== l[i - 1]); while (line.length < M) { const A = line.at(-1), B = line.at(-2); line.push({ x: 2 * A.x - B.x, z: 2 * A.z - B.z }); }
    }
    // a building of the stage's world file the map's line runs against: the road goes round it, half a metre clear
    if (world && world.buildings) {
      const push = line.map(() => [0, 0]);
      for (const b of world.buildings) for (let i = 4; i < M - 1; i++) {
        const P = line[i], m = b.xz.length / 2; if (Math.hypot(b.xz[0] - P.x, b.xz[1] - P.z) > 60) continue;
        let d = Infinity, qx = 0, qz = 0, inn = false;
        for (let k = 0, j = m - 1; k < m; j = k++) { const ax = b.xz[2 * j], az = b.xz[2 * j + 1], ex = b.xz[2 * k] - ax, ez = b.xz[2 * k + 1] - az, t = Math.max(0, Math.min(1, ((P.x - ax) * ex + (P.z - az) * ez) / (ex * ex + ez * ez || 1))), x = ax + ex * t, z = az + ez * t, D = Math.hypot(x - P.x, z - P.z); if (D < d) { d = D; qx = x; qz = z; }
          if ((az + ez > P.z) !== (az > P.z) && P.x < ex * (P.z - az) / (ez || 1e-9) + ax) inn = !inn; }
        const need = a.paveW / 2 + 0.5 - (inn ? -d : d); if (need <= 0 || d < 1e-3) continue;
        const sg = inn ? 1 : -1, ux = (qx - P.x) / d * sg, uz = (qz - P.z) / d * sg; if (Math.hypot(...push[i]) < need) push[i] = [ux * need, uz * need];
      }
      if (push.some(p => p[0] || p[1])) { let top = 0; line = line.map((p, i) => { let x = 0, z = 0; if (i > 2) for (let o = -8; o <= 8; o++) { const q = push[i + o]; if (!q) continue; const w = Math.exp(-o * o / 18); if (Math.hypot(q[0], q[1]) * w > Math.hypot(x, z)) { x = q[0] * w; z = q[1] * w; } } top = Math.max(top, Math.hypot(x, z)); return { x: p.x + x, z: p.z + z }; }); console.log(`   ${pre} ${j0.s.toFixed(0)} m ${a.name || a.cls}: ${top.toFixed(1)} m over, round a building`); }
    }
    // heights: the lidar on the bench, then as grades and curves, eased onto the race road at the mouth
    // the ground under the line itself (the middle of 2.5 m across): the line already lies on the shelf
    const lay = (line, rd) => {
    const { tx, tz } = tangents(line, false);
    const raw = line.map((p, i) => { const v = []; for (let o = -1.25; o <= 1.26; o += 0.5) v.push(sampleXZ(p.x - tz[i] * o, p.z + tx[i] * o)); v.sort((q, r) => q - r); return (v[2] + v[3]) / 2; });
    // its own bridges: from the map's bridge ways on this path, as metres along the laid line (a deck at least 13 m out from the
    // race road's middle): the road runs straight from bank to bank over what the bare earth shows there
    const bare = raw.slice(), spans = [];
    for (let k = 0; k < Math.min(a.ways.length, a.path.length - 1); k++) if (a.ways[k].tags.bridge && a.ways[k].tags.bridge !== 'no') {
      const A = nearest(line, false, a.path[k].x, a.path[k].z).s, B = nearest(line, false, a.path[k + 1].x, a.path[k + 1].z).s; if (spans.length && A - spans.at(-1)[1] < 6) spans.at(-1)[1] = Math.max(B, spans.at(-1)[1]); else spans.push([A, B]); }
    for (const v of spans) { v[0] = Math.max(13, v[0] - 1); v[1] += 1; const i0 = Math.max(0, Math.floor(v[0] / SP)), i1 = Math.min(M - 1, Math.ceil(v[1] / SP)), lo = raw[Math.max(0, i0 - 1)], hi = raw[Math.min(M - 1, i1 + 1)]; for (let i = i0; i <= i1; i++) raw[i] = lo + (hi - lo) * (i - i0 + 1) / (i1 - i0 + 2); }
    // a creek under a bridge the bare earth does not have: straight across (over 1.2 m under the middle of 60 m round it)
    for (let i = 2; i < M - 2; i++) { const v = []; for (let o = -8; o <= 8; o++) if (i + o >= 0 && i + o < M) v.push(raw[i + o]); v.sort((q, r) => q - r); if (raw[i] < v[v.length >> 1] - 2.5) { let k = i; while (k < M - 1 && raw[k] < raw[i - 1] - 0.6) k++; if (k - i <= 10) for (let m = i; m < k; m++) raw[m] = raw[i - 1] + (raw[k] - raw[i - 1]) * (m - i + 1) / (k - i + 1); } }
    let y = Array.from(gaussSmooth(fitProfile(raw, { spacing: SP, gamma: 8, delta: 5 }), 1.2), v => v - json.baseM);
    const yAt = q => { const i = q.i, k = (i + 1) % n; return (S.h[i] + (S.h[k] - S.h[i]) * q.t) - json.baseM; };
    const c0 = yAt(j0) - y[0];
    if (!a.cont) y = sideProfile(a, line, y, rd, end2); else { const e0 = yAt(j0) - y[0]; y = y.map((v, i) => v + e0 * (1 - smooth01((i * SP - 4) / 60))); }
    const offG = y.map((v, i) => v - (raw[i] - json.baseM));
    let deep = 0; for (let i = 3; i < Math.min(M, MAX_M / SP); i++) if (!spans.some(v => i * SP > v[0] - 6 && i * SP < v[1] + 6)) deep = Math.max(deep, Math.abs(offG[i]));
    return { y, raw, bare, spans, offG, c0, deep };
    };
    let laid = lay(line, rd);
    // (sidegrade-1223) a cut or a fill over 3.5 m: the map's line is not where the hill lets a road go. Look up to 10 m (18 m if that does not help) to either
    // side of it for the way whose own ground climbs as a road may, bending gently and never nearer to the race road
    if (!a.cont && !a.photo && laid.deep > 3.5 && M >= 12) {
      const l0 = line, rd0 = rd; for (const O of [10, 18]) { if (O > 10 && laid.deep <= DEEP_M) break; const l2 = easierLine(l0, rd0, onto, O), rd2 = l2 && outOf(l2), t = l2 && lay(l2, rd2);
      if (t && t.deep < laid.deep - 1) { console.log(`   ${pre} ${j0.s.toFixed(0)} m ${a.name || a.cls}: ${laid.deep.toFixed(1)} m of cut or fill on the map's line, ${t.deep.toFixed(1)} m on a line beside it`); line = l2; rd = rd2; laid = t; } }
    }
    // still over 6 m: the line is wrong or there is no such road. Look at the photo and write into PHOTO what it shows
    if (laid.deep > DEEP_M && a.photo) {      // a real street too steep to be graded: it turns along the slope past its mouth and is lost in the trees
      const l2 = bendLine(line, laid), rd2 = l2 && outOf(l2); if (l2) { M = l2.length; const t = lay(l2, rd2); console.log(`   ${pre} ${j0.s.toFixed(0)} m ${a.name || a.cls}: ${laid.deep.toFixed(1)} m of cut or fill on the photo's line, ${t.deep.toFixed(1)} m turning along the slope`); line = l2; rd = rd2; laid = t; }
    }
    if (laid.deep > DEEP_M) console.log(`   ${pre} ${j0.s.toFixed(0)} m ${a.name || a.cls}: LOOK AT THE PHOTO, ${laid.deep.toFixed(1)} m of cut or fill at 15 %`);
    const { y, raw, bare, spans, offG, c0 } = laid;
    // where it ends
    let end = end2 ? 'comes back to the route' : 'its real end', cut = M;
    if (a.meet) { end = 'meets ' + (a.meet.name || a.meet.cls); const o = a.meet.rec, l = o.y.map((_, i) => ({ x: o.xz[2 * i], z: o.xz[2 * i + 1] }));
      cut = M; while (cut > 6 && nearest(l, false, line[cut - 1].x, line[cut - 1].z).d < a.meet.w / 2 - 1.2 && nearest(l, false, line[cut - 2].x, line[cut - 2].z).d < a.meet.w / 2 - 0.4) cut--; }   // a metre or so over the other's edge
    else if (!end2) {
      // it must not run back into the route's own roadside, or under / over it
      for (let i = 8; i < M; i++) if (rd[i] < 13 && i * SP > 30 && rd[i] < rd[i - 1]) { let far = false; for (let k = 2; k < i; k++) if (rd[k] > 22) far = true; if (far) { cut = i - 3; end = 'before it comes back beside the route'; break; } }
      // out of sight from the race road: the trees stand outside 9 m of either road's middle
      const eyes = []; for (let o = -26; o <= 26; o += 2) { const i = j0.i + o; if (loop || (i >= 0 && i < n)) { const k = ((i % n) + n) % n; eyes.push({ x: wp[k].x, y: S.h[k] - json.baseM + 1.4, z: wp[k].z }); } }
      const sees = i => eyes.some(E => {
        const P = line[i], dx = P.x - E.x, dz = P.z - E.z, D = Math.hypot(dx, dz), m = Math.ceil(D / 4); let leaves = 0;
        for (let k = 1; k < m; k++) {
          const t = k / m, x = E.x + dx * t, z = E.z + dz * t, Y = E.y + (y[i] + 0.4 - E.y) * t;
          if (ground(x, z) > Y + 0.6) return false;
          let dm = Infinity; for (let o = -32; o <= 32; o += 1) { const q = j0.i + o; if (!loop && (q < 0 || q >= n)) continue; const w = wp[((q % n) + n) % n]; dm = Math.min(dm, Math.hypot(w.x - x, w.z - z)); }
          if (dm < 10) continue;
          let ds = Infinity; for (const w of line) ds = Math.min(ds, Math.hypot(w.x - x, w.z - z));
          if (ds > a.w / 2 + 6) { leaves += 4; if (leaves >= 14) return false; }
        }
        return true;
      });
      const cap = Math.min(cut, Math.floor(MAX_M / SP) + 1); let hid = -1;
      for (let i = Math.floor(MIN_M / SP), run = 0; i < cap; i++) { run = sees(i) ? 0 : run + 1; if (run >= 6) { hid = i; break; } }
      if (hid > 0) { cut = hid + 1; end = 'out of sight'; } else if (cut > cap) { cut = cap; end = '320 m on'; }
    }
    // one that crosses another with no junction in the map is a bridge over it: the smaller one stops short of it (no bridge is built)
    for (const o of roads) {
      if (cut < 6 || a.meet && o === a.meet.rec) continue; const m2 = o.y.length;
      for (let i = 3; i + 1 < cut; i++) { const A = line[i], B2 = line[i + 1]; let hit = false;
        for (let k = 0; k + 1 < m2 && !hit; k++) { const cx = o.xz[2 * k], cz = o.xz[2 * k + 1], ex = o.xz[2 * k + 2], ez = o.xz[2 * k + 3], D = (B2.x - A.x) * (ez - cz) - (B2.z - A.z) * (ex - cx); if (!D) continue;
          const u = ((cx - A.x) * (ez - cz) - (cz - A.z) * (ex - cx)) / D, v = ((cx - A.x) * (B2.z - A.z) - (cz - A.z) * (B2.x - A.x)) / D; if (u >= 0 && u <= 1 && v >= 0 && v <= 1) hit = true; }
        if (hit) { cut = Math.max(0, i - 4); end = 'short of its bridge at ' + (o.name || o.cls); a.meet = null; break; } }
    }
    if (cut < 6 || cut < 9 && /beside the route/.test(end)) { dropFor(cut < 6 ? 'too short to lay' : 'goes under or over another stretch of the route'); continue; }
    const L = line.slice(0, cut), Y = y.slice(0, cut), bridges = [];
    for (const v of spans) { const i0 = Math.ceil(v[0] / SP), i1 = Math.min(cut - 1, Math.floor(v[1] / SP)); let deep = 0; for (let i = i0; i <= i1; i++) deep = Math.max(deep, y[i] + json.baseM - bare[i]);
      if (deep >= 1.5 && v[1] - v[0] >= 8 && v[1] < (cut - 1) * SP - 4) bridges.push(+v[0].toFixed(1), +v[1].toFixed(1)); }
    if (bridges.length) console.log(`   ${pre} ${j0.s.toFixed(0)} m ${a.name || a.cls}: bridge ${bridges.join('-')} of ${(cut - 1) * SP} m`);
    let g = 0; for (let i = 1; i < cut; i++) g = Math.max(g, Math.abs(Y[i] - Y[i - 1]) / Math.max(1, Math.hypot(line[i].x - line[i - 1].x, line[i].z - line[i - 1].z)));
    const p1 = L[Math.min(5, cut - 1)], side = Math.sign((p1.x - j0.x) * j0.tz - (p1.z - j0.z) * j0.tx) || 1, ang = Math.acos(Math.max(-1, Math.min(1, Math.abs(((p1.x - j0.x) * j0.tx + (p1.z - j0.z) * j0.tz) / Math.hypot(p1.x - j0.x, p1.z - j0.z))))) * 180 / Math.PI;
    // does the road run straight on where the race turns off it? Then it is the through road: no STOP on it, and the race's own arrow
    const wrapN = i => loop ? ((i % n) + n) % n : Math.max(0, Math.min(n - 1, i)), dirOf = (a, b) => { const P = wp[wrapN(a)], Q = wp[wrapN(b)], l = Math.hypot(Q.x - P.x, Q.z - P.z) || 1; return { x: (Q.x - P.x) / l, z: (Q.z - P.z) / l }; };
    const inD = dirOf(j0.i - 11, j0.i - 4), outD = dirOf(j0.i + 4, j0.i + 11), k0 = Math.min(3, cut - 2), k1 = Math.min(10, cut - 1), aL = Math.hypot(L[k1].x - L[k0].x, L[k1].z - L[k0].z) || 1, aD = { x: (L[k1].x - L[k0].x) / aL, z: (L[k1].z - L[k0].z) / aL };
    const turnCos = inD.x * outD.x + inD.z * outD.z, through = turnCos < 0.87 && Math.max(aD.x * inD.x + aD.z * inD.z, -(aD.x * outD.x + aD.z * outD.z)) > 0.9 && a.rank >= 5 && !/_link$/.test(a.cls) ? 1 : 0;
    const merge = a.oneway === 'yes' || /_link$/.test(a.cls) && ang < 35;
    const pe = end2 ? L[cut - 6] : null, side2 = end2 ? Math.sign((pe.x - end2.x) * end2.tz - (pe.z - end2.z) * end2.tx) || 1 : 0;
    let dig = 0; for (let i = 3; i < cut; i++) if (Math.abs(offG[i]) > Math.abs(dig)) dig = offG[i];
    const rec = { st: +j0.s.toFixed(1), side, angle: Math.round(ang), cls: a.cls, name: a.name, ref: a.ref, w: +(+a.paveW).toFixed(1), gravel: a.gravel, centre: a.centre, edge: a.edge,
      stop: a.cont || through || merge || (a.rank >= 7 && ang < 45) ? 0 : 1, through: a.cont ? 0 : through, oneway: a.oneway === 'yes' ? (wayLeaves(a) ? 1 : -1) : 0, st2: end2 ? +end2.s.toFixed(1) : -1, side2, cont: a.cont || 0, lenM: +((cut - 1) * SP).toFixed(0), maxGrade: +(g * 100).toFixed(1), tie: +c0.toFixed(2), dig: +dig.toFixed(1), end,
      meet: a.meet ? 1 : 0, bridges, xz: L.flatMap(p => [+p.x.toFixed(2), +p.z.toFixed(2)]), y: Y.map(v => +v.toFixed(2)) };
    roads.push(rec);
    let sN = 0; a.path.forEach((p, k) => { if (k) sN += Math.hypot(p.x - a.path[k - 1].x, p.z - a.path[k - 1].z); if (k && sN <= (cut - 1) * SP && !taken.has(p.k)) taken.set(p.k, { name: a.name || a.ref, cls: a.cls, w: a.paveW, rec }); });
  }
  /// A profile a car can take: from the race road's own edge (its height there, its cross slope carried on), no steeper
  /// than the road really is or than its class (15 % a public road, 18 % a drive, 20 % a track), every change of grade over
  /// 15 m or so. Where the ground beside the race road is a bank or a ditch the road is cut or filled through it.
  /// (sidegrade-1223) Near the race road it stays flatter than that whatever the lidar shows: a car and a half at 6 % from the
  /// race road's edge, then up to 15 % until 40 m along it; only past that may it be as steep as the real one.
  function sideProfile(a, line, y, rd, end2) {
    const yAt = q => { const i = q.i, k = (i + 1) % n; return (S.h[i] + (S.h[k] - S.h[i]) * q.t) - json.baseM; };
    const M = line.length, seg = line.map((p, i) => i + 1 < M ? Math.hypot(line[i + 1].x - p.x, line[i + 1].z - p.z) / SP : 1), half = st.paved / 2, N2 = (M - 1) * SP + 1, at = (v, t) => { const i = Math.min(M - 2, Math.floor(t / SP)), f = t / SP - i; return v[i] + (v[i + 1] - v[i]) * f; };
    const T = new Float64Array(N2); for (let k = 0; k < N2; k++) T[k] = at(y, k);
    const gr = []; for (let k = 30; k + 12 < N2; k += 4) gr.push(Math.abs(T[k + 12] - T[k]) / 12); gr.sort((p, q) => p - q);
    const G = Math.min(0.22, Math.max(a.cls === 'track' ? 0.2 : a.cls === 'service' ? 0.18 : 0.15, (gr[Math.floor(gr.length * 0.85)] || 0) * 1.05));
    // beside the race road: its own edge carried on at its cross slope (at most 5 %), let go of between 1 m and 9 m out
    const lx = line.map(q => q.x), lz = line.map(q => q.z), dm = new Float64Array(N2).fill(99), near = new Float64Array(N2);
    for (let k = 0; k < N2; k++) {
      if (at(rd, k) > half + 12) continue;
      const px = at(lx, k), pz = at(lz, k), q = nearest(wp, loop, px, pz), i1 = (q.i + 1) % n, sd = ((px - q.x) * q.tz - (pz - q.z) * q.tx) >= 0 ? bank.right : bank.left, e = (sd[q.i] + (sd[i1] - sd[q.i]) * q.t) / 1000 * half;
      dm[k] = q.d - half; near[k] = yAt(q) + (dm[k] <= 0 ? e * q.d / half : e + Math.max(-0.05, Math.min(0.05, e / half)) * Math.min(dm[k], 4));
    }
    const pins = [], pin = (k, dir, flat) => { const b = Math.max(0, Math.min(N2 - 1, k - 3 * dir)); pins.push({ k, dir, y: T[k], g: flat ? 0 : Math.max(-G, Math.min(G, (T[k] - T[b]) / Math.max(1, Math.abs(k - b)))) }); };
    let k0 = 0; while (k0 < N2 - 1 && dm[k0] < 1) k0++;
    let k1 = N2 - 1; if (end2) while (k1 > k0 + 6 && dm[k1] < 1) k1--;
    for (let k = 0; k < N2; k++) if (dm[k] < 9) T[k] = near[k] + (T[k] - near[k]) * smooth01((dm[k] - 1) / 8);
    pin(k0, 1); if (end2) pin(k1, -1);
    else if (a.meet && a.meet.rec) { const o = a.meet.rec, E = line[M - 1]; let b = { d: Infinity }; for (let i = 0; i < o.y.length; i++) { const d = Math.hypot(o.xz[2 * i] - E.x, o.xz[2 * i + 1] - E.z); if (d < b.d) b = { d, y: o.y[i] }; } T[N2 - 1] = b.y; pin(N2 - 1, -1, true); pins.at(-1).meet = true; }
    const beyond = (p, k) => (k - p.k) * p.dir <= 0;
    // the grade allowed d metres past the race road's edge; the smoothing below adds a little, so the caps are tightened until the
    // finished profile keeps them
    const mouths = pins.filter(p => !p.meet), lim = d => d <= 0 ? G : d < MOUTH_M ? MOUTH_G : d < 2 * MOUTH_M ? MOUTH_G + (NEAR_G - MOUTH_G) * (d - MOUTH_M) / MOUTH_M : d <= NEAR_M + 6 ? NEAR_G : Math.min(G, NEAR_G + (d - NEAR_M - 6) * 0.005);
    // (the points stand 4 m apart along the map's line, but closer on the inside of a bend of the finished one: the grade is over the real metres)
    const real = k => seg[Math.max(0, Math.min(M - 2, Math.ceil(k / SP) - 1))], over = k => { let v = 0; for (let o = 1; o <= SP; o++) v += real(k + o); return v; };
    const allowed = Float64Array.from({ length: N2 }, (_, k) => real(k) * Math.min(G, ...mouths.map(p => lim((k - p.k) * p.dir))));
    const T0 = Float64Array.from(T); let F;
    for (let tM = 1, tN = 1, turn = 0; ; turn++) {
    const GA = allowed.map((g, k) => { let t = 1; for (const p of mouths) { const d = (k - p.k) * p.dir; if (d > 0 && d <= NEAR_M + 6) t = Math.min(t, d < 1.5 * MOUTH_M ? tM : tN); } return g * t; }); T.set(T0);
    for (const p of pins) {
      // it leaves the race road's edge on the edge's own fall and bends away from that no faster than a car can take (2.5 % a metre)
      const C = 0.025; let up = p.y, dn = p.y, gu = p.g, gd = p.g;
      for (let k = p.k + p.dir; k >= 0 && k < N2; k += p.dir) { const g = GA[k]; gu = gu > g ? Math.max(g, gu - C) : Math.min(g, gu + C); gd = gd < -g ? Math.min(-g, gd + C) : Math.max(-g, gd - C); up += gu; dn += gd; T[k] = Math.max(dn, Math.min(up, T[k])); }
    }
    const U = Float64Array.from(T), V = Float64Array.from(T);                     // the nearest profile no steeper than that, from both sides
    for (let k = 1; k < N2; k++) { U[k] = Math.max(U[k], U[k - 1] - GA[k]); V[k] = Math.min(V[k], V[k - 1] + GA[k]); }
    for (let k = N2 - 2; k >= 0; k--) { U[k] = Math.max(U[k], U[k + 1] - GA[k + 1]); V[k] = Math.min(V[k], V[k + 1] + GA[k + 1]); }
    F = T.map((_, k) => (U[k] + V[k]) / 2);
    const W = 15, sg = 5, w = []; for (let o = -W; o <= W; o++) w.push(Math.exp(-o * o / (2 * sg * sg)));
    const ext = k => { if (k >= 0 && k < N2) return F[k]; if (k < 0) return F[0] + (F[0] - F[Math.min(N2 - 1, 8)]) / 8 * -k; return F[N2 - 1] + (F[N2 - 1] - F[Math.max(0, N2 - 9)]) / 8 * (k - N2 + 1); };
    F = F.map((_, k) => { let v = 0, c = 0; for (let o = -W; o <= W; o++) { v += w[o + W] * ext(k + o); c += w[o + W]; } return v / c; });
    for (const p of pins) { const miss = p.y - F[p.k]; for (let k = 0; k < N2; k++) if (!beyond(p, k)) F[k] += miss * (1 - smooth01(Math.abs(k - p.k) / 24)); for (let k = 0; k < N2; k++) if (beyond(p, k)) F[k] = T[k]; }
    // (over 4 m, as the file holds it; the race road's own fall at the edge may be steeper than the mouth's limit)
    let oM = 0, oN = 0;
    for (let k = 0; k + SP < N2; k++) for (const p of mouths) { const d = Math.min((k - p.k) * p.dir, (k + SP - p.k) * p.dir); if (d < 0 || d > NEAR_M) continue; const o = Math.abs(F[k + SP] - F[k]) / over(k) - Math.max(lim(d + SP), Math.abs(p.g) - 0.025 * d); if (d < MOUTH_M) oM = Math.max(oM, o); else oN = Math.max(oN, o); }
    if (oM < 0.004 && oN < 0.001 || turn > 11) break; if (oM >= 0.004 && tM > 0.4) tM -= 0.1; if (oN >= 0.001) tN -= 0.03;
    }
    return Array.from({ length: M }, (_, i) => F[i * SP]);
  }
  /// From 16 m on another way up: 4 m steps, bends of 19 m radius or more, nowhere nearer to the race road than 16 m, on the ground that
  /// the road's own grade can follow with the least cut and fill, 128 m long (it ends where it is out of sight).
  function bendLine(line, laid) {
    const K0 = 4, N = 28, BINS = 30, st0 = { x: line[K0].x, z: line[K0].z, h: Math.atan2(line[K0].z - line[K0 - 2].z, line[K0].x - line[K0 - 2].x), y: laid.y[K0] + json.baseM, c: 0, k: 0, up: null };
    let beam = [st0]; const g = i => { const d = (K0 + i) * SP - 5; return d < MOUTH_M ? MOUTH_G : d < 2 * MOUTH_M ? MOUTH_G + (NEAR_G - MOUTH_G) * (d - MOUTH_M) / MOUTH_M : NEAR_G - 0.006; };
    for (let i = 1; i <= N; i++) {
      const next = new Map();
      for (const s of beam) for (let t = -2; t <= 2; t++) {
        const turn = t * 0.105; if (Math.abs(t - s.k) > 1) continue; const h = s.h + turn, x = s.x + Math.cos(h) * SP, z = s.z + Math.sin(h) * SP, G = sampleXZ(x, z), y = Math.max(s.y - g(i) * SP, Math.min(s.y + g(i) * SP, G)), off = Math.abs(y - G), dr = nearest(wp, loop, x, z).d;
        const c = s.c + off * off * 0.12 + 0.05 * t * t + (dr < 16 ? 40 : dr < 26 ? 0.4 : 0), key = Math.round(x / 2) + ',' + Math.round(z / 2) + ',' + Math.round(h / (2 * Math.PI) * BINS), o = next.get(key);
        if (!o || c < o.c) next.set(key, { x, z, h, y, c, k: t, up: s });
      }
      beam = [...next.values()].sort((p, q) => p.c - q.c).slice(0, 2500);
    }
    const l = []; for (let s = beam[0]; s && s.up; s = s.up) l.unshift({ x: s.x, z: s.z }); if (!l.length || beam[0].c > 200) return null;
    const all = [...line.slice(0, K0 + 1).map(p => ({ x: p.x, z: p.z })), ...l], sx = gaussSmooth(all.map(p => p.x), 1.2), sz = gaussSmooth(all.map(p => p.z), 1.2);
    return resample(all.map((p, i) => i < 3 ? p : { x: sx[i], z: sz[i] }), SP);
  }
  /// The way beside the map's line (O metres at most, a metre sideways in 4 at most) whose ground climbs least over what a road may.
  function easierLine(line, rd, onto, O) {
    const M = line.length, S = 2 * O + 1, { tx, tz } = tangents(line, false), at = (i, o) => ({ x: line[i].x - tz[i] * o, z: line[i].z + tx[i] * o });
    const h = [], near = []; for (let i = 0; i < M; i++) { h.push([]); near.push([]); for (let o = -O; o <= O; o++) { const p = at(i, o); h[i].push((sampleXZ(p.x, p.z) + sampleXZ(p.x - tz[i], p.z + tx[i]) + sampleXZ(p.x + tz[i], p.z - tx[i])) / 3); near[i].push(nearest(wp, loop, p.x, p.z).d); } }
    const K = S * 3, cost = [], from = [], fixed = i => i < 3 || onto && i > M - 4; cost.push(new Float64Array(K).fill(Infinity)); cost[0][O * 3 + 1] = 0; from.push(null);
    for (let i = 1; i < M; i++) {
      const c = new Float64Array(K).fill(Infinity), f = new Int32Array(K).fill(-1), d = Math.min(i, onto ? M - 1 - i : Infinity) * SP - 5, cap = d < MOUTH_M ? MOUTH_G : d < NEAR_M + 6 ? NEAR_G : 0.18;
      for (let q = 0; q < K; q++) { if (!(cost[i - 1][q] < Infinity)) continue; const o = Math.floor(q / 3), v = q % 3 - 1;
        for (let w = -1; w <= 1; w++) { const o2 = o + w; if (o2 < 0 || o2 >= S || Math.abs(w - v) > 1 || fixed(i) && o2 !== O) continue;
          const e = Math.max(0, Math.abs(h[i][o2] - h[i - 1][o]) / SP - cap), n = cost[i - 1][q] + 60 * e * e + 0.02 * (w - v) ** 2 + 0.0004 * (o2 - O) ** 2 + (near[i][o2] < Math.min(rd[i], 14) - 0.5 ? 5 : 0), k = o2 * 3 + w + 1;
          if (n < c[k]) { c[k] = n; f[k] = q; } } }
      cost.push(c); from.push(f);
    }
    let q = -1; for (let k = 0; k < K; k++) if (q < 0 || cost[M - 1][k] < cost[M - 1][q]) q = k; if (!(cost[M - 1][q] < Infinity)) return null;
    const off = new Float64Array(M); for (let i = M - 1; i >= 0; i--) { off[i] = Math.floor(q / 3) - O; if (i) q = from[i][q]; }
    const sm = gaussSmooth(off, 2), l = line.map((p, i) => at(i, fixed(i) ? 0 : sm[i]));
    return l;
  }
  function dirCos(line, t, q) { const i = Math.min(line.length - 2, Math.floor(t / SP)), dx = line[i + 1].x - line[i].x, dz = line[i + 1].z - line[i].z; return (dx * q.tx + dz * q.tz) / (Math.hypot(dx, dz) || 1); }
  function wayLeaves(a) { const g = a.wayRef.geometry, i0 = g.findIndex(p => p.lat.toFixed(7) + ',' + p.lon.toFixed(7) === a.N.k), k1 = a.path[1].k, i1 = g.findIndex(p => p.lat.toFixed(7) + ',' + p.lon.toFixed(7) === k1); return i1 > i0; }
  roads.sort((p, q) => p.st - q.st);
  const out = { version: 1, stage: pre, source: 'OpenStreetMap contributors (ODbL), the stage\'s own map file; heights U.S. Geological Survey 3DEP', baseM: json.baseM, ...(gone.length ? { gone } : {}), roads };
  const path = join(ROOT, 'Assets', 'PSXRacing', 'Art', st.art, pre + '_side.json'); writeFileSync(process.env.PSX_SIDE_OUT ? join(process.env.PSX_SIDE_OUT, pre + '_side.json') : path, JSON.stringify(out, (k, v) => k === 'probe' ? undefined : v));
  const pub = roads.filter(r => r.name || r.ref).length, km = roads.reduce((s, r) => s + r.lenM, 0) / 1000;
  console.log(`${pre}: ${arms.length} arms at the route in the map, ${roads.length} roads laid (${pub} with a name, ${roads.filter(r => r.st2 >= 0).length} come back to the route, ${roads.filter(r => r.gravel).length} gravel), ${km.toFixed(1)} km; left out ${JSON.stringify(drop)}; ${miss} probe points outside the lidar cache`);
  if (LIST) for (const r of roads) console.log(`   ${String(r.st).padStart(7)} ${r.side > 0 ? 'R' : 'L'} ${String(r.angle).padStart(3)} deg ${r.cls.padEnd(14)} w ${r.w} ${r.gravel ? 'gravel' : 'paved '} ${String(r.lenM).padStart(4)} m, grade ${String(r.maxGrade).padStart(4)} %, tie ${r.tie} dig ${r.dig}  ${r.name || r.ref || '-'}${r.st2 >= 0 ? ' -> ' + r.st2 : ''} (${r.end})`);
}
for (const pre of args[0] === 'all' ? Object.keys(STAGES).filter(p => p !== 'lure') : args[0].split(',')) await bake(pre);

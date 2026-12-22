// bake_rock.mjs - where a mountain stage's far land is really bare rock
//
//   node tools/roads/bake_rock.mjs [prefix ...] [--out <dir>]      (default: every mountain stage)
//
// THE FAR MOUNTAIN TEMPLATE (PSXRacingBuilder.FarMtn; the owner, 2026-11-17, of
// Bat Cave's hill: "I like the rockface and distant tree textures on distant
// mountains. This should be a template for distant mountains on other maps").
// Bat Cave's rock is the 2018 lidar's cliff cells (bake_world.mjs). This finds
// the same thing on every stage, over the whole 60 m far grid (about 20 x 22 km),
// from the finest bare-earth heights the road bakes left in the cache:
//
//   * the USGS 3DEP 1/3 arc-second ground (about 9 m) where a full-resolution
//     tile of it is on disk (all of the land within 2 km of every road, a
//     quarter to two thirds of the rest);
//   * the 1 arc-second ground (30 m) everywhere else.
//
// NOTHING IS DOWNLOADED: a tile that is not in the cache falls to the 30 m
// ground. The cache is only read.
//
// THE RULE, measured on Lake Lure against the 1 m lidar's own cliff cells
// (steeper than 52 degrees over 18 m of relief, 2,939 cells within 2.15 km of
// the road): the 9 m ground at 45 degrees and more finds 0.98 of them, 0.85 of
// what it finds is one; the lidar's share climbs from 0.18 at 45-48 degrees to
// 0.80 at 51-54. The 30 m ground: 0.92 and 0.90 at 44 degrees. So the share of
// bare rock is a smooth step over those degrees (CLIFF), by each source's own
// curve. Under it, from about 37 degrees, LEDGES: at most a third of the land,
// in clumps - the outcrops among the trees a steep Blue Ridge slope shows. On
// ground under 36 degrees there is never any.
//
// WRITTEN: Art/<stage>/<pre>_rock.bytes, a PNG (the .bytes name keeps Unity's
// texture importer off it), one texel a 12 m cell on the near grid's own lattice
// carried over the far grid (the size and origin follow from <pre>_dem_meta.json,
// and are in the file's tEXt chunk): r = how much of the cell is rock (0..255),
// g b = the rock's own normal, x and z (127.5 = 0), 127 127 where there is none.
// About 100 KB a stage. A stage with lidar cliffs (<pre>_world.json) takes those
// within 2.2 km of its road, and this rule past them.
//
// Elevation: U.S. Geological Survey, 3D Elevation Program (public domain).

import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync, deflateSync, crc32 } from 'node:zlib';
import { makeProjection } from './lib.mjs';
import { decodeTile } from '../city/lib/cog.mjs';

const HERE = dirname(fileURLToPath(import.meta.url)), ROOT = process.env.PSX_ROCK_ROOT || join(HERE, '..', '..');
const CACHE = process.env.PSX_ROADS_CACHE || join(HERE, 'cache');
const STAGES = { swa: 'Swiss226A', gap: 'Gillespie', mtm: 'MtMitchell', beech: 'BeechGap', chimney: 'ChimneyRock', brp: 'BRP', swiss: 'Switzerland', brock: 'BlowingRock', lure: 'LakeLure' };
const args = process.argv.slice(2), oi = args.indexOf('--out'), OUT = oi >= 0 ? args.splice(oi, 2)[1] : null;
const want = args.length ? args : Object.keys(STAGES);

const LIDAR_REACH = 2200, BAND = 174;   // m from the road: the lidar's cells' own reach; nothing nearer than the roadside forest (PSXRacingBuilder.FarRockBandM)
const CLUMP = 30;                       // m: the size the outcrops gather in
const step = (a, b, x) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

// ---- the cache, read only
const heads = new Map(), tiles = new Map(), hgts = new Map();
function tile13(folder, tx, ty) {
  const key = `${folder}/L0_${tx}_${ty}`;
  if (tiles.has(key)) return tiles.get(key);
  if (!heads.has(folder)) { const p = join(CACHE, '3dep', folder, 'header.json'); heads.set(folder, existsSync(p) ? JSON.parse(readFileSync(p, 'utf8')) : null); }
  const h = heads.get(folder), p = join(CACHE, '3dep', folder, `L0_${tx}_${ty}.lzw`);
  let t = null;
  if (h && existsSync(p)) { const d = h.ifds[0]; t = decodeTile(d, readFileSync(p)); if (d.nodata !== null) for (let i = 0; i < t.length; i++) if (t[i] <= d.nodata + 1) t[i] = NaN; }
  tiles.set(key, t);
  return t;
}
const px13 = (f, x, y) => { const t = tile13(f, x >> 9, y >> 9); return t ? t[(y & 511) * 512 + (x & 511)] : NaN; };
function h9(lat, lon) {
  const latN = Math.ceil(lat), lonW = Math.floor(lon), f = `13_n${String(latN).padStart(2, '0')}w${String(-lonW).padStart(3, '0')}`;
  const fx = (lon - lonW) * 10800 + 5.5, fy = (latN - lat) * 10800 + 5.5, x = Math.floor(fx), y = Math.floor(fy), tx = fx - x, ty = fy - y;
  return (px13(f, x, y) * (1 - tx) + px13(f, x + 1, y) * tx) * (1 - ty) + (px13(f, x, y + 1) * (1 - tx) + px13(f, x + 1, y + 1) * tx) * ty;
}
function h30(lat, lon) {
  const latS = Math.floor(lat), lonW = Math.floor(lon), k = `N${String(latS).padStart(2, '0')}W${String(-lonW).padStart(3, '0')}`;
  if (!hgts.has(k)) { const p = join(CACHE, k + '.hgt.gz'); hgts.set(k, existsSync(p) ? gunzipSync(readFileSync(p)) : null); }
  const b = hgts.get(k); if (!b) return NaN;
  const fy = (latS + 1 - lat) * 3600, fx = (lon - lonW) * 3600, y = Math.min(3599, Math.floor(fy)), x = Math.min(3599, Math.floor(fx)), ty = fy - y, tx = fx - x;
  const g = (r, c) => b.readInt16BE((r * 3601 + c) * 2);
  return (g(y, x) * (1 - tx) + g(y, x + 1) * tx) * (1 - ty) + (g(y + 1, x) * (1 - tx) + g(y + 1, x + 1) * tx) * ty;
}

// ---- the clumps: a value noise 0..1 spread back toward uniform (the builder's own FarRockClump)
function clump(x, z) {
  const fx = x / CLUMP, fz = z / CLUMP, ix = Math.floor(fx), iz = Math.floor(fz);
  let tx = fx - ix, tz = fz - iz; tx = tx * tx * (3 - 2 * tx); tz = tz * tz * (3 - 2 * tz);
  const H = (a, b) => { let h = (Math.imul(a, 73856093) ^ Math.imul(b, 19349663)) >>> 0; h ^= h >>> 13; h = Math.imul(h, 0x5bd1e995) >>> 0; h ^= h >>> 15; return (h & 0xffff) / 65535; };
  const v = (H(ix, iz) * (1 - tx) + H(ix + 1, iz) * tx) * (1 - tz) + (H(ix, iz + 1) * (1 - tx) + H(ix + 1, iz + 1) * tx) * tz;
  return Math.min(1, Math.max(0, 0.5 + (v - 0.5) * 1.6));
}

function png(w, h, rgb, text) {
  const chunk = (type, data) => { const b = Buffer.alloc(12 + data.length); b.writeUInt32BE(data.length, 0); b.write(type, 4, 'latin1'); data.copy(b, 8); b.writeUInt32BE(crc32(b.subarray(4, 8 + data.length)) >>> 0, 8 + data.length); return b; };
  const head = Buffer.alloc(13); head.writeUInt32BE(w, 0); head.writeUInt32BE(h, 4); head[8] = 8; head[9] = 2;
  const raw = Buffer.alloc((w * 3 + 1) * h);
  // row 0 of the grid is the south edge: a PNG's first row is its top, and Unity's LoadImage puts the top row last
  for (let r = 0; r < h; r++) rgb.copy(raw, (h - 1 - r) * (w * 3 + 1) + 1, r * w * 3, (r + 1) * w * 3);
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('tEXt', Buffer.from('rock\0' + text, 'latin1')), chunk('IDAT', deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}

for (const pre of want) {
  const art = STAGES[pre]; if (!art) { console.error('no stage ' + pre); process.exitCode = 1; continue; }
  const A = join(ROOT, 'Assets', 'PSXRacing', 'Art', art), stage = JSON.parse(readFileSync(join(ROOT, 'Assets', 'PSXRacing', 'Resources', pre + '_stage.json'), 'utf8'));
  const meta = JSON.parse(readFileSync(join(A, pre + '_dem_meta.json'), 'utf8')), nm = meta.near, fm = meta.far, c = nm.cell, proj = makeProjection(stage.lat0, stage.lon0);
  const kx = Math.ceil((nm.originX - fm.originX) / c), kz = Math.ceil((nm.originZ - fm.originZ) / c), ox = nm.originX - kx * c, oz = nm.originZ - kz * c;
  const W = Math.floor((fm.originX + (fm.cols - 1) * fm.cell - ox) / c) + 1, R = Math.floor((fm.originZ + (fm.rows - 1) * fm.cell - oz) / c) + 1;
  const H = new Float32Array(W * R), fine = new Uint8Array(W * R); let nFine = 0;
  for (let r = 0; r < R; r++) for (let q = 0; q < W; q++) {
    const ll = proj.toLL(ox + q * c, oz + r * c), i = r * W + q, v = h9(ll.lat, ll.lon);
    if (Number.isFinite(v)) { H[i] = v; fine[i] = 1; nFine++; } else H[i] = h30(ll.lat, ll.lon);
  }
  // the road's distance, on a 120 m grid of the waypoints (enough for a 174 m band and a 2.2 km reach)
  const pts = stage.xyz, G = 120, buck = new Map();
  for (let k = 0; k < pts.length; k += 3) { const kk = Math.floor(pts[k] / G) + ',' + Math.floor(pts[k + 2] / G); if (!buck.has(kk)) buck.set(kk, []); buck.get(kk).push(pts[k], pts[k + 2]); }
  const roadNear = (x, z, reach) => { const n = Math.ceil(reach / G), a = Math.floor(x / G), b = Math.floor(z / G); for (let j = -n; j <= n; j++) for (let i = -n; i <= n; i++) { const l = buck.get((a + i) + ',' + (b + j)); if (l) for (let k = 0; k < l.length; k += 2) if ((l[k] - x) ** 2 + (l[k + 1] - z) ** 2 < reach * reach) return true; } return false; };
  let lidar = null;
  const wp = join(A, pre + '_world.json');
  if (existsSync(wp)) { const C = JSON.parse(readFileSync(wp, 'utf8')).cliffs || []; if (C.length >= 6) { lidar = new Set(); for (let k = 0; k + 5 < C.length; k += 6) if (C[k + 5] > 0) lidar.add(Math.round((C[k + 1] - oz) / c) * W + Math.round((C[k] - ox) / c)); } }

  const val = new Float32Array(W * R), nx = new Float32Array(W * R), nz = new Float32Array(W * R);
  let cliff = 0, ledge = 0, fromLidar = 0, seam = 0;
  for (let r = 2; r < R - 2; r++) for (let q = 2; q < W - 2; q++) {
    const i = r * W + q, dx = (H[i + 1] - H[i - 1]) / (2 * c), dz = (H[i + W] - H[i - W]) / (2 * c), g = Math.hypot(dx, dz), L = Math.sqrt(1 + g * g);
    nx[i] = -dx / L; nz[i] = -dz / L;
    const x = ox + q * c, z = oz + r * c;
    if (lidar && lidar.has(i)) { val[i] = 1; fromLidar++; continue; }
    // the two sources meet with a step of their own (treetops, datum, a metre or two): no rule across that line
    if (fine[i - 1] !== fine[i + 1] || fine[i - W] !== fine[i + W]) { seam++; continue; }
    const deg = Math.atan(g) * 180 / Math.PI;
    if (deg < 35) continue;
    let lo = Infinity, hi = -Infinity;
    for (let b = -2; b <= 2; b++) for (let a = -2; a <= 2; a++) { const v = H[i + b * W + a]; if (v < lo) lo = v; if (v > hi) hi = v; }
    if (hi - lo < 14) continue;
    const cl = fine[i] ? step(43.5, 53, deg) : step(41, 55, deg), le = 0.35 * (fine[i] ? step(37, 47, deg) : step(35, 46, deg)), share = Math.max(cl, le);
    const v = step(-0.14, 0.14, share * 1.04 - clump(x, z));
    if (v < 0.02) continue;
    if (roadNear(x, z, BAND) || (lidar && roadNear(x, z, LIDAR_REACH))) continue;
    val[i] = v; if (cl > 0.5) cliff++; else ledge++;
  }
  // a lone cell is a dot, not an outcrop
  let dots = 0;
  for (let r = 2; r < R - 2; r++) for (let q = 2; q < W - 2; q++) { const i = r * W + q; if (val[i] <= 0 || (lidar && lidar.has(i))) continue; const n = (val[i - 1] >= 0.5) + (val[i + 1] >= 0.5) + (val[i - W] >= 0.5) + (val[i + W] >= 0.5); if (n === 0) { val[i] = 0; dots++; } }
  const rgb = Buffer.alloc(W * R * 3); let rock = 0, area = 0;
  for (let r = 0; r < R; r++) for (let q = 0; q < W; q++) {
    const i = r * W + q; rgb[i * 3] = Math.round(val[i] * 255); if (val[i] >= 0.5) rock++; area += val[i];
    // the normal two cells round the rock too: the texture's own filter reads across the rock's edge
    let near = val[i] > 0;
    for (let b = -2; b <= 2 && !near; b++) for (let a = -2; a <= 2 && !near; a++) { const rr = r + b, qq = q + a; if (rr >= 0 && qq >= 0 && rr < R && qq < W && val[rr * W + qq] > 0) near = true; }
    rgb[i * 3 + 1] = near ? Math.round(127.5 + 127.5 * nx[i]) : 127; rgb[i * 3 + 2] = near ? Math.round(127.5 + 127.5 * nz[i]) : 127;
  }
  const file = png(W, R, rgb, JSON.stringify({ pre, cell: c, originX: +ox.toFixed(3), originZ: +oz.toFixed(3), cols: W, rows: R, source: 'USGS 3DEP 1/3 arc-second and 1 arc-second bare earth' + (lidar ? ', 2018 lidar cliff cells near the road' : '') }));
  writeFileSync(join(OUT || A, pre + '_rock.bytes'), file);
  console.log(`${pre}: ${W} x ${R} cells of ${c} m, ${(100 * nFine / (W * R)).toFixed(0)} % on the 9 m ground; rock ${rock} cells (${(area * c * c / 1e6).toFixed(2)} km2): ${fromLidar} lidar, ${cliff} cliff, ${ledge} ledge; ${dots} lone cells dropped, ${seam} on the two sources' seam; ${(file.length / 1024).toFixed(0)} KB`);
  tiles.clear();
}

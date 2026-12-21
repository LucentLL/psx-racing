// THE LANES' OWN TURNS (charlotte_turnlanes.bytes), beside the graph (DOT-3, 2026-12-21).
//
// LSET (charlotte_city.bytes) carries only which lanes are turn-ONLY (lineset.mjs turnOnlyBits):
// not which way they turn, nor the shared lanes (left;through, through;right). MUTCD 3B.20 lane-use
// arrows need both. This reads OSM's turn:lanes per way from the same Overpass cache the export read
// (ways_all.json + streets_core.json; PSX_CITY_CACHE or the first argument names the folder) and
// writes them keyed by OSM way id, in the frame LSET uses: a one-way's lanes in travel order (a
// reversed one-way reads :backward first, as export_osm does); a two-way's :forward (a->b, the way's
// own node order) and :backward. The graph is not re-exported. Game reader: CityMeshes.TurnLanes.cs
// (PSX_CITY_TURNLANES=1).
//
//   node tools/city/turn_lanes.mjs [cacheDir]
//
// Layout (little-endian): "PTLN", i32 version 1, i32 count, then count x
//   (u32 way id, u8 nFwd, u8 nBwd, nFwd bytes, nBwd bytes); a lane byte: bit 0 left, 1 slight_left,
//   2 sharp_left, 3 through, 4 right, 5 slight_right, 6 sharp_right, 7 reverse (U-turn); 0 = none / unknown.
//   Lanes in OSM order, left to right in travel. Only ways with at least one turn value are written.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..');
const RES = path.join(ROOT, 'Assets', 'PSXRacing', 'Resources');
const CACHE = path.resolve(process.argv[2] || process.env.PSX_CITY_CACHE || path.join(HERE, 'cache'));

const BIT = { left: 1, slight_left: 2, sharp_left: 4, through: 8, right: 16, slight_right: 32, sharp_right: 64, reverse: 128 };
function lanesOf(v) {
  if (!v) return null;
  const out = v.split('|').map(l => l.split(';').map(x => x.trim()).reduce((b, x) => b | (BIT[x] || 0), 0));
  if (out.length > 8 || !out.some(b => b)) return null;
  return out;
}
function onewayOf(t) {
  if (t.oneway === '-1' || t.oneway === 'reverse') return -1;
  if (t.oneway === 'yes' || t.oneway === '1' || t.oneway === 'true') return 1;
  if (t.oneway === 'no') return 0;
  if (t.junction === 'roundabout' || t.junction === 'circular' || t.highway === 'motorway') return 1;
  return 0;
}

const rows = new Map();
const stats = { ways: 0, oneway: 0, twoway: 0, fwd: 0, bwd: 0, lanes: 0, left: 0, through: 0, right: 0, shared: 0, plainOnTwoWay: 0 };
for (const f of ['ways_all.json', 'streets_core.json']) {
  const p = path.join(CACHE, f);
  if (!fs.existsSync(p)) { console.log(`(no ${p})`); continue; }
  const els = JSON.parse(fs.readFileSync(p, 'utf8')).elements;
  for (const w of els) {
    if (w.type !== 'way' || !w.tags || rows.has(w.id) || w.id > 0xFFFFFFFF) continue;
    const t = w.tags, ow = onewayOf(t);
    let F = null, B = null;
    if (ow !== 0) F = lanesOf(ow === -1 ? (t['turn:lanes:backward'] || t['turn:lanes']) : t['turn:lanes']);
    else {
      F = lanesOf(t['turn:lanes:forward']); B = lanesOf(t['turn:lanes:backward']);
      if (!F && !B && t['turn:lanes']) stats.plainOnTwoWay++;
    }
    if (!F && !B) continue;
    rows.set(w.id, [F || [], B || []]);
    stats.ways++; if (ow !== 0) stats.oneway++; else stats.twoway++;
    if (F) stats.fwd++; if (B) stats.bwd++;
    for (const l of [...(F || []), ...(B || [])]) {
      stats.lanes++;
      const L = (l & 7) !== 0, T = (l & 8) !== 0, R = (l & 112) !== 0;
      if (L + T + R > 1) stats.shared++; else if (L) stats.left++; else if (T) stats.through++; else if (R) stats.right++;
    }
  }
}
const ids = [...rows.keys()].sort((a, b) => a - b);
let size = 12;
for (const id of ids) { const [F, B] = rows.get(id); size += 6 + F.length + B.length; }
const buf = Buffer.alloc(size);
buf.write('PTLN', 0, 'latin1'); buf.writeInt32LE(1, 4); buf.writeInt32LE(ids.length, 8);
let p = 12;
for (const id of ids) {
  const [F, B] = rows.get(id);
  buf.writeUInt32LE(id, p); buf.writeUInt8(F.length, p + 4); buf.writeUInt8(B.length, p + 5); p += 6;
  for (const l of F) buf.writeUInt8(l, p++);
  for (const l of B) buf.writeUInt8(l, p++);
}
fs.writeFileSync(path.join(RES, 'charlotte_turnlanes.bytes'), buf);
console.log(`charlotte_turnlanes.bytes: ${ids.length} ways with turn:lanes (${JSON.stringify(stats)}), ${buf.length} bytes`);

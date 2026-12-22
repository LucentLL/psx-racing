// fetch_streets.mjs - the side streets OUTSIDE the core box (2026-11-02, the
// owner chose "Whole streets, wider box"): residential / unclassified /
// living streets and service roads, the same filter as fetch_bld.mjs's
// streets_core.json, in rings round the core so the turn bays and median
// openings of the outer arterials (Beatties Ford Road north of 35.262 first)
// lead into the streets they serve in Charlotte.
//
//   node tools/city/fetch/fetch_streets.mjs [ring1|ring2 ...] [--force]
//
// Output: <PSX_CITY_CACHE or tools/city/cache>/streets_<ring>.json (gitignored
// like the rest of the Overpass cache). export_osm.mjs reads every ring it
// finds after streets_core.json (core first: a way the core already holds is
// kept from the core's file) unless PSX_CITY_SIDESTREETS=0, and records each
// file's sha256 with --manifest (cache_manifest.json).
//
// PINNED to the road snapshot, [date:"2026-09-12T02:44:33Z"] (ways_all.json's
// timestamp_osm_base), so node ids and way splits match the arterial graph;
// the same query over the core box returns streets_core.json's 5728 ways
// (checked 2026-11-02 with out count). Overpass answers a [date:] query from
// its attic; the answer's timestamp_osm_base is the server's CURRENT base.
//
// Overpass etiquette: tiles, one at a time, 10 s between them, 30 s after a
// refusal; one server (the kumi mirror's database ended before the pinned
// date when fetch_layers.mjs last asked it). Each element once, sorted by id.
// All data (c) OpenStreetMap contributors, ODbL 1.0.

import { writeFileSync, existsSync, statSync, mkdirSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = dirname(fileURLToPath(import.meta.url));
const OUT = process.env.PSX_CITY_CACHE || join(HERE, '..', 'cache');
const UA = 'psx-racing-city-bake/1.0 (game map data; https://github.com/LucentLL/psx-racing)';
const SERVER = 'https://overpass-api.de/api/interpreter';
const DATE = '2026-09-12T02:44:33Z';
const FILTER = 'way["highway"~"^(residential|unclassified|living_street|service)$"]["service"!~"^(parking_aisle|driveway|alley)$"]';

/// ring -> [south, west, north, east], tiles per side. Keep these boxes in
/// step with export_osm.mjs's STREET_RINGS (the frontier's "minor streets not
/// fetched here" test reads them).
//   ring1 (24,707 ways at the pinned date, 4.3x the core's 5,728): Beatties
//         Ford Road to 35.33 N (the owner's bend at 35.3086), Wilkinson
//         Boulevard to the airport, Central / Albemarle to Eastland, Park
//         Road / SouthPark to 35.14 S.
//   ring2 (62,360 ways): the whole beltway box of ways_all.json - staged, not
//         fetched by default (size and tile-build cost, see Docs/CHARLOTTE.md).
export const RINGS = {
  ring1: [[35.140, -80.940, 35.330, -80.720], 2],
  ring2: [[35.03, -81.03, 35.42, -80.62], 4],
};

const sleep = ms => new Promise(r => setTimeout(r, ms));
function tilesOf([s, w, n, e], k) {
  const out = [];
  for (let i = 0; i < k; i++) for (let j = 0; j < k; j++)
    out.push([s + (n - s) * i / k, w + (e - w) * j / k, s + (n - s) * (i + 1) / k, w + (e - w) * (j + 1) / k].map(v => v.toFixed(5)).join(','));
  return out;
}
async function ask(query, label) {
  for (let attempt = 0; attempt < 4; attempt++) {
    try {
      const t0 = Date.now();
      console.log(`[fetch] ${label}${attempt ? ' (retry ' + attempt + ')' : ''}`);
      const res = await fetch(SERVER, { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded', 'User-Agent': UA },
                                        body: 'data=' + encodeURIComponent(query) });
      if (!res.ok) { console.warn(`  HTTP ${res.status}`); await sleep(30000); continue; }
      const text = Buffer.from(await res.arrayBuffer()).toString('utf8');
      const p = JSON.parse(text);
      if (p.remark && /error|timed out|runtime/i.test(p.remark)) { console.warn('  remark: ' + p.remark); await sleep(30000); continue; }
      const snap = p.osm3s && p.osm3s.timestamp_osm_base;
      if (!snap || snap < DATE) { console.warn(`  refused: the server's data ends ${snap}, before ${DATE}`); await sleep(30000); continue; }
      console.log(`  ok ${(p.elements || []).length} ways  ${(text.length / 1e6).toFixed(1)} MB  ${((Date.now() - t0) / 1000).toFixed(0)} s`);
      return p;
    } catch (e) { console.warn('  failed: ' + e.message); await sleep(30000); }
  }
  return null;
}

const args = process.argv.slice(2);
const force = args.includes('--force');
const want = args.filter(a => a in RINGS);
if (!want.length) want.push('ring1');
mkdirSync(OUT, { recursive: true });
for (const ring of want) {
  const file = join(OUT, `streets_${ring}.json`);
  if (!force && existsSync(file) && statSync(file).size > 1000) { console.log('[cache]', file); continue; }
  const [box, k] = RINGS[ring];
  const boxes = tilesOf(box, k);
  const seen = new Set(), elements = [];
  let head = null;
  for (let t = 0; t < boxes.length; t++) {
    const p = await ask(`[out:json][timeout:300][date:"${DATE}"];${FILTER}(${boxes[t]});out geom;`, `${ring} tile ${t + 1}/${boxes.length} (${boxes[t]})`);
    if (!p) throw new Error(`${ring}: tile ${boxes[t]} failed - nothing written; re-run later`);
    if (!head) head = { version: p.version, generator: p.generator, osm3s: p.osm3s };
    for (const e of p.elements || []) if (!seen.has(e.id)) { seen.add(e.id); elements.push(e); }
    if (t + 1 < boxes.length) await sleep(10000);
  }
  elements.sort((a, b) => a.id - b.id);
  const buf = Buffer.from(JSON.stringify({ ...head, pinned_date: DATE, bbox: box.join(','), elements }));
  writeFileSync(file, buf);
  console.log(`${ring}: ${elements.length} ways  ${(buf.length / 1e6).toFixed(1)} MB  sha256 ${createHash('sha256').update(buf).digest('hex')}  (as of ${DATE})`);
}

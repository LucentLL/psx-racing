// NOISE WALLS (2026-12-01): Charlotte's mapped highway noise walls, from the
// barrier layer already fetched by fetch/fetch_layers.mjs (layers/barriers.json,
// pinned to the road snapshot 2026-09-12T02:44:33Z; see layers_manifest.json),
// into Assets/PSXRacing/Resources/charlotte_noisewalls.txt for CityNoiseWalls.cs.
//
//   node tools/city/noisewalls.mjs [path/to/layers/barriers.json]
//
// A noise wall is a way tagged barrier=wall + wall=noise_barrier, barrier=noise_barrier,
// or barrier=wall with description "Noise wall" (one mapper's I-77 walls). Nothing is
// downloaded. The output is plain text in the city's plan metres (export_osm.mjs's
// toX / toZ): a header, then one line a wall:
//   W <osm way id> <height m or 0> <material or -> <x,z> <x,z> ...
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const here = dirname(fileURLToPath(import.meta.url));
const src = process.argv[2] || join(here, 'cache', 'layers', 'barriers.json');
const out = join(here, '..', '..', 'Assets', 'PSXRacing', 'Resources', 'charlotte_noisewalls.txt');

const LAT0 = 35.18456015184093, LON0 = -80.81770185962013;   // export_osm.mjs
const M_LAT = 111132, M_LON = 111320 * Math.cos(LAT0 * Math.PI / 180);
const toX = lon => (lon - LON0) * M_LON;
const toZ = lat => (lat - LAT0) * M_LAT;

const raw = readFileSync(src);
const sha = createHash('sha256').update(raw).digest('hex');
const j = JSON.parse(raw.toString('utf8'));
const isNoise = t => !!t && (t.wall === 'noise_barrier' || t.barrier === 'noise_barrier' ||
  (t.barrier === 'wall' && /noise\s*wall|sound\s*wall/i.test(t.description || '')));
const walls = j.elements.filter(e => e.type === 'way' && e.geometry && e.geometry.length >= 2 && isNoise(e.tags))
  .sort((a, b) => a.id - b.id);
let total = 0;
const lines = [
  '# charlotte_noisewalls: OSM noise walls (tools/city/noisewalls.mjs), plan metres (x east, z north)',
  `# source layers/barriers.json sha256 ${sha} osm_base ${j.osm3s && j.osm3s.timestamp_osm_base || '?'}`,
  '# W <way id> <height m, 0 = untagged> <material or -> <x,z> ...',
];
for (const w of walls) {
  const p = w.geometry.map(g => [toX(g.lon), toZ(g.lat)]);
  for (let i = 1; i < p.length; i++) total += Math.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]);
  const h = parseFloat(w.tags.height) || 0;
  lines.push(`W ${w.id} ${h} ${w.tags.material || '-'} ` + p.map(q => q[0].toFixed(2) + ',' + q[1].toFixed(2)).join(' '));
}
writeFileSync(out, lines.join('\n') + '\n');
console.log(`noise walls: ${walls.length} ways, ${(total / 1000).toFixed(2)} km -> ${out}`);

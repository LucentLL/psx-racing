// align_raster.mjs - lidar ground windows (heights, 0.5 m) round places of a stage, for the plan pictures (align_plots.py).
//   node tools/roads/align_raster.mjs <pre> <out dir> <sizeM> <name:x:z> ...
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { makeProjection } from './lib.mjs';
import { open3dep, dem1m } from './lib3dep.mjs';
const HERE = dirname(fileURLToPath(import.meta.url));
const [pre, out, size, ...places] = process.argv.slice(2);
const j = JSON.parse(readFileSync(join(HERE, 'srtm_bakes', pre + '_srtm', pre + '_stage.json'), 'utf8'));
const proj = makeProjection(j.lat0, j.lon0), store = open3dep({ offline: true }); store.saveLedger = () => {};
const lidar = dem1m(store, 0), S = +size, step = S > 400 ? 1 : 0.5, N = Math.round(S / step);
mkdirSync(out, { recursive: true });
for (const p of places) {
  const [name, x0, z0] = p.split(':'); const a = new Float32Array(N * N).fill(NaN), pts = [];
  for (let r = 0; r <= N; r += 40) for (let c = 0; c <= N; c += 40) pts.push(proj.toLL(+x0 - S / 2 + c * step, +z0 + S / 2 - r * step));
  try { await lidar.prepare(pts); } catch (e) { console.log(name + ': ' + e.message); }
  for (let r = 0; r < N; r++) for (let c = 0; c < N; c++) { const ll = proj.toLL(+x0 - S / 2 + c * step, +z0 + S / 2 - r * step); try { a[r * N + c] = lidar.sample(ll.lat, ll.lon); } catch { } }
  writeFileSync(join(out, `${pre}_${name}.f32`), Buffer.from(a.buffer));
}
console.log(pre, places.length, 'windows', N, 'px');

// lidar.mjs <points.json [[lat,lon],...]> <out.json> : 1 m lidar heights (m NAVD88), from the cache of his checkout's tools, reading only
import { readFileSync, writeFileSync } from 'node:fs';
const { open3dep, dem1m } = await import('../lib3dep.mjs');
const s = open3dep({ offline: process.argv[4] !== 'net' }); const d = dem1m(s, 0);
const p = JSON.parse(readFileSync(process.argv[2])).map(([lat, lon]) => ({ lat, lon }));
console.log(d.plan(p)); await d.prepare(p);
writeFileSync(process.argv[3], JSON.stringify(p.map(q => +d.sample(q.lat, q.lon).toFixed(3))));

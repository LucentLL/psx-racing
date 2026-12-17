// align_spots.mjs - the eyes for Align1217Shots: the worst quick curves of the old line, and junctions with their side roads.
//   node tools/roads/align_spots.mjs <lines dir (align_report --out)> <out.json> [pre,pre]
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { STAGES } from './lib3dep.mjs';
const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const [lines, out, which] = process.argv.slice(2);
const venues = [];
for (const pre of (which ? which.split(',') : Object.keys(STAGES).filter(p => p !== 'lure'))) {
  const L = JSON.parse(readFileSync(join(lines, pre + '_lines.json'))), st = STAGES[pre], n = L.neu.length, eyes = [];
  const J = JSON.parse(readFileSync(join(ROOT, 'Assets/PSXRacing/Resources', pre + '_stage.json')));
  const side = JSON.parse(readFileSync(join(ROOT, 'Assets/PSXRacing/Art', st.art, pre + '_side.json')));
  const at = i => { i = L.loop ? ((i % n) + n) % n : Math.max(0, Math.min(n - 1, i)); return { x: J.xyz[3 * i], y: J.xyz[3 * i + 1], z: J.xyz[3 * i + 2] }; };
  // the worst: most steering taken away over 60 m, not in a junction turn (R under 20 m on the map)
  const s = new Float64Array(n);
  for (let i = 12; i < n - 12; i++) { let v = 0, j = 0; for (let o = -7; o <= 7; o++) { v += Math.abs(L.kOld[i + o + 1] - L.kOld[i + o]) - Math.abs(L.kNew[i + o + 1] - L.kNew[i + o]); if (L.loop && Math.abs(L.kMap[i + o]) > 1 / 20) j = 1; } s[i] = j ? 0 : v; }
  for (let q = 0; q < 3; q++) { let b = 0; for (let i = 0; i < n; i++) if (s[i] > s[b]) b = i; eyes.push({ name: `w${q + 1}_${b * 4}m`, mode: 'drive', wp: b, dir: 1, back: 42, ahead: 40, fov: 48 }); for (let i = Math.max(0, b - 70); i < Math.min(n, b + 70); i++) s[i] = 0; }
  // junctions: named public roads first, the widest angle between them along the lap
  const rk = { trunk: 8, primary: 7, secondary: 6, tertiary: 5, residential: 3, unclassified: 3 };
  const pick = side.roads.filter(r => rk[r.cls] && (r.name || r.ref) && r.lenM >= 100 && r.angle >= 35).sort((a, b) => (b.through - a.through) * 0.5 + rk[b.cls] - rk[a.cls]);
  const use = []; for (const r of pick) if (use.length < 5 && use.every(u => Math.abs(u.st - r.st) > 250)) use.push(r);
  for (const r of use) {
    const i = Math.round(r.st / 4), nm = (r.name || r.ref).replace(/[^A-Za-z0-9]/g, '').slice(0, 14), P = k => ({ x: r.xz[2 * k], y: r.y[k], z: r.xz[2 * k + 1] }), c = at(i), e = P(Math.min(5, r.y.length - 1)), far = P(Math.min(9, r.y.length - 1));
    // from the race road, 34 m before, turned a little toward the mouth
    const a = at(i - 8), b = at(i + 2); eyes.push({ name: `j_${nm}`, mode: 'world', fov: 58, eye: [a.x + 0.37, a.y + 1.5, a.z + 0.21], look: [(b.x + e.x) / 2, (b.y + e.y) / 2 + 0.9, (b.z + e.z) / 2] });
    // from above, over the race road's far side
    const dx = c.x - far.x, dz = c.z - far.z, D = Math.hypot(dx, dz) || 1; eyes.push({ name: `up_${nm}`, mode: 'world', fov: 58, eye: [c.x + dx / D * 20, c.y + 21, c.z + dz / D * 20], look: [e.x, e.y, e.z] });
    // from the side road, 26 m in, coming up to the race road
    const g = P(Math.min(7, r.y.length - 1)); eyes.push({ name: `in_${nm}`, mode: 'world', fov: 58, eye: [g.x + 0.37, g.y + 1.5, g.z + 0.21], look: [c.x, c.y + 1, c.z] });
  }
  venues.push({ id: st.id, eyes });
  console.log(st.id, eyes.map(e => e.name).join(' '));
}
writeFileSync(out, JSON.stringify({ venues }));

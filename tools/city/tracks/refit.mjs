// tracks/refit.mjs - the race files laid again on a street file whose lines were MOVED (same streets, same numbers): the
// menu's line, the length, the start and every checkpoint gate. The way through the city is not searched again: a race keeps
// its chain of streets, each gate its street and, as near as the new line allows, its spot.
//
//   node tools/city/tracks/refit.mjs <new charlotte_city.bytes> [--old <file>] [--write]
//        --old: the street file the race files were made on (default: the repository's own; once the new one is committed, the one before it)
//        without --write: says what would change. --write: Resources/CityTracks/*.json and Resources/CityCheckpoints/*.json
//
// The files keep "graph": the game takes a race by the numbers of its streets (CityMap.listHash), and those stay.
import { readFileSync, writeFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { WT, parseCity } from './lib.mjs';
const A = process.argv.slice(2), W = A.includes('--write'), oi = A.indexOf('--old'); const RES = join(WT, 'Assets/PSXRacing/Resources');
const file = A.find((a, i) => !a.startsWith('--') && i !== oi + 1 || (oi < 0 && i === 0 && !a.startsWith('--')));
if (!file) { console.error('which street file?'); process.exit(2); }
const O = parseCity(readFileSync(oi >= 0 ? A[oi + 1] : join(RES, 'charlotte_city.bytes'))), N = parseCity(readFileSync(file));
const len = p => { let l = 0; for (let i = 1; i < p.length; i++) l += Math.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]); return l; };
const at = (p, s) => { for (let i = 1; i < p.length; i++) { const dx = p[i][0] - p[i - 1][0], dz = p[i][1] - p[i - 1][1], l = Math.hypot(dx, dz); if (s <= l || i === p.length - 1) { const t = l > 0 ? Math.min(1, s / l) : 0; return { x: p[i - 1][0] + dx * t, z: p[i - 1][1] + dz * t, hx: dx / l, hz: dz / l }; } s -= l; } };
const nearest = (p, x, z) => { let best = [1e9, 0], acc = 0; for (let i = 1; i < p.length; i++) { const dx = p[i][0] - p[i - 1][0], dz = p[i][1] - p[i - 1][1], l = Math.hypot(dx, dz), t = l > 0 ? Math.max(0, Math.min(1, ((x - p[i - 1][0]) * dx + (z - p[i - 1][1]) * dz) / l / l)) : 0, d = Math.hypot(p[i - 1][0] + dx * t - x, p[i - 1][1] + dz * t - z); if (d < best[0]) best = [d, acc + l * t]; acc += l; } return { d: best[0], s: best[1] }; };
const moved = e => { const a = O.edges[e].pts, b = N.edges[e].pts; return a.length !== b.length || a.some((q, i) => Math.hypot(q[0] - b[i][0], q[1] - b[i][1]) > 0.005); };
// a street that runs between other junctions in the new file cannot be refitted; a race that uses one is routed again, the others do not care
const other = new Set(); for (let e = 0; e < O.edges.length; e++) if (O.edges[e].a !== N.edges[e].a || O.edges[e].b !== N.edges[e].b) other.add(e);
// a street that was CUT in two or more (a side street joins it now): its rest lies in new pieces, from its new end to the old one. Refitted as one street, written as its parts
const parts = new Map(); { const N0 = O.edges.length, from = new Map(); for (let e = N0; e < N.edges.length; e++) { const a = N.edges[e].a; if (!from.has(a)) from.set(a, []); from.get(a).push(e); }
  const way = (n, goal, seen) => { if (n === goal) return []; for (const e of from.get(n) || []) if (!seen.has(e)) { seen.add(e); const w = way(N.edges[e].b, goal, seen); if (w) return [e, ...w]; } return null; };
  for (const e of [...other]) { if (O.edges[e].a !== N.edges[e].a) continue; const w = way(N.edges[e].b, O.edges[e].b, new Set()); if (!w) continue;
    const P = [e, ...w].map(q => N.edges[q].pts), l = P.map(len); parts.set(e, [e, ...w].map((q, i) => ({ e: q, s0: l.slice(0, i).reduce((x, y) => x + y, 0) }))); N.edges[e] = { ...N.edges[e], b: O.edges[e].b, pts: P.flatMap((q, i) => i ? q.slice(1) : q) }; other.delete(e); } }
if (parts.size) console.log(`streets cut: ${[...parts].map(([e, w]) => e + ' -> ' + w.map(q => q.e).join('+')).join(', ')}`);
const split = (edges, dirs) => { const E = [], D = []; edges.forEach((e, i) => { const w = (parts.get(e) || [{ e }]).map(q => q.e); if (dirs[i] < 0) w.reverse(); for (const q of w) { E.push(q); D.push(dirs[i]); } }); return { edges: E, dirs: D }; };
const onPart = g => { const w = parts.get(g.e); if (!w) return; let k = 0; while (k + 1 < w.length && w[k + 1].s0 <= g.s) k++; g.s = +(g.s - w[k].s0).toFixed(2); g.e = w[k].e; };
if (other.size) console.log(`${other.size} streets run between other junctions in the new file: ${[...other].slice(0, 20).join(' ')}`);
const uses = (f, L) => { const h = [...new Set(L)].filter(e => other.has(e)); if (h.length) { console.error(`${f}: uses street ${h.join(', ')}, which runs between other junctions now: route this race again (emit_track.mjs, checkpoints.mjs)`); bad++; } return h.length > 0; };
const f1 = v => +v.toFixed(1), f2 = v => +v.toFixed(2), f4 = v => +v.toFixed(4); let bad = 0;
// a chain's arc: where each street begins, before and after
const arc = (edges) => { const o = [0], n = [0]; for (const e of edges) { o.push(o[o.length - 1] + len(O.edges[e].pts)); n.push(n[n.length - 1] + len(N.edges[e].pts)); } return { o, n }; };
// a spot of the chain, old arc -> new arc: the same street, the point of its new line nearest to the old spot
function carry(edges, dirs, a, m) {
  const L = a.o[edges.length]; m = Math.min(Math.max(m, 0), L - 1e-3); let i = 0; while (i + 1 < edges.length && a.o[i + 1] <= m) i++;
  const e = edges[i]; if (!moved(e)) return { i, e, m: a.n[i] + (m - a.o[i]) };
  const s0 = dirs[i] > 0 ? m - a.o[i] : a.o[i + 1] - m, p = at(O.edges[e].pts, s0), q = nearest(N.edges[e].pts, p.x, p.z);
  return { i, e, m: a.n[i] + (dirs[i] > 0 ? q.s : a.n[i + 1] - a.n[i] - q.s), off: q.d };
}
const chains = {};
for (const r of O.routes || []) chains[r.id] = { edges: [...r.edges], dirs: [...r.dirs] };
for (const f of readdirSync(join(RES, 'CityTracks')).filter(f => f.endsWith('.json')).sort()) {
  const path = join(RES, 'CityTracks', f), text = readFileSync(path, 'utf8'), j = JSON.parse(text), r = j.route; chains[r.id] = { edges: r.edges, dirs: r.dirs };
  if (uses(f, r.edges)) continue;
  const mv = r.edges.filter(moved); if (!mv.length) { console.log(`${f}: its road did not move`); continue; }
  const a = arc(r.edges), L = a.n[r.edges.length], poly = []; for (let i = 0; i < r.edges.length; i++) { const p = r.dirs[i] > 0 ? N.edges[r.edges[i]].pts : [...N.edges[r.edges[i]].pts].reverse(); for (let k = poly.length ? 1 : 0; k < p.length; k++) poly.push(p[k]); }
  for (let i = 0; i + 1 < r.edges.length; i++) { const e = N.edges[r.edges[i]], g = N.edges[r.edges[i + 1]], end = r.dirs[i] > 0 ? e.b : e.a, st = r.dirs[i + 1] > 0 ? g.a : g.b; if (end !== st) { console.error(`${f}: the road breaks between streets ${r.edges[i]} and ${r.edges[i + 1]}`); bad++; } }
  // the menu's coarse line as emit_track.mjs lays it: every 20 m from the chain's start
  const pts = [f1(poly[0][0]), f1(poly[0][1])]; let c = 0; for (let i = 1; i < poly.length; i++) { const [ax, az] = poly[i - 1], [bx, bz] = poly[i], seg = Math.hypot(bx - ax, bz - az); let t = 20 - c; while (t < seg) { pts.push(f1(ax + (bx - ax) * t / seg), f1(az + (bz - az) * t / seg)); t += 20; } c = (seg - (t - 20)) % 20; }
  const last = poly[poly.length - 1]; pts.push(f1(last[0]), f1(last[1]));
  const nr = { ...r, lengthM: f1(L), startM: f1(carry(r.edges, r.dirs, a, r.startM).m), finishM: r.finishM ? f1(carry(r.edges, r.dirs, a, r.finishM).m) : r.finishM, pts }; const cutNow = split(r.edges, r.dirs); if (cutNow.edges.length !== r.edges.length) { nr.edges = cutNow.edges; nr.dirs = cutNow.dirs; }
  console.log(`${f}: ${mv.length} streets moved, length ${r.lengthM} -> ${nr.lengthM} m, start ${r.startM} -> ${nr.startM}, finish ${r.finishM} -> ${nr.finishM}, line ${r.pts.length / 2} -> ${pts.length / 2} points`);
  const from = JSON.stringify(r); if (text.split(from).length !== 2) { console.error(`${f}: its route is not written the way emit_track.mjs writes it`); bad++; continue; }
  if (W) writeFileSync(path, text.replace(from, () => JSON.stringify(nr)));
}
for (const f of readdirSync(join(RES, 'CityCheckpoints')).filter(f => f.endsWith('.json')).sort()) {
  const path = join(RES, 'CityCheckpoints', f), text = readFileSync(path, 'utf8'), j = JSON.parse(text); let any = false, most = 0;
  for (const c of j.chains) {
    const own = c.edges ? { edges: c.edges, dirs: c.dirs } : chains[j.route]; if (!own) { console.error(`${f}: no chain of streets for route ${j.route}`); bad++; continue; }
    const back = c.dir === 'rev' && !c.edges, edges = back ? [...own.edges].reverse() : own.edges, dirs = back ? own.dirs.map(d => -d).reverse() : own.dirs;
    if (uses(f, [...edges, ...c.cps.map(g => g.e), ...c.cps.flatMap(g => (g.spans || []).map(s => s.e))])) continue;
    const touched = edges.some(moved) || c.cps.some(g => moved(g.e) || (g.spans || []).some(s => moved(s.e))); if (!touched) continue; any = true;
    const a = arc(edges), L = a.n[edges.length], L0 = a.o[edges.length], old = c.cps.map(g => g.routeM);
    c.cps.forEach((g, k) => {
      const q = carry(edges, dirs, a, g.routeM);
      if (q.e !== g.e) { const alt = edges.map((e, i) => [e, i]).filter(([e]) => e === g.e).sort((x, y) => Math.abs(a.o[x[1]] - g.routeM) - Math.abs(a.o[y[1]] - g.routeM))[0]; if (!alt) { console.error(`${f}: gate ${k} stands on street ${g.e}, which is not in the race's chain`); bad++; return; } q.i = alt[1]; q.e = g.e; }   // (a gate right at a street's end, rounded over it)
      const p = N.edges[g.e].pts, n = nearest(p, g.x, g.z), w = at(p, n.s), d = g.d; most = Math.max(most, Math.hypot(w.x - g.x, w.z - g.z));
      if (moved(g.e)) { g.s = f2(n.s); g.x = f2(w.x); g.z = f2(w.z); g.hx = f4(w.hx * d); g.hz = f4(w.hz * d); }
      g.routeM = f1(a.n[q.i] + (dirs[q.i] > 0 ? g.s : a.n[q.i + 1] - a.n[q.i] - g.s));
      for (const s of g.spans || []) if (moved(s.e)) { const b = at(O.edges[s.e].pts, s.s); s.s = f2(nearest(N.edges[s.e].pts, b.x, b.z).s); }
    });
    const K = c.cps.length; c.cps.forEach((g, k) => { if (!k && !c.loop) return; const p = (k + K - 1) % K, w = (x, l) => ((x % l) + l) % l, dl = w(g.routeM - c.cps[p].routeM, L) - w(old[k] - old[p], L0); if (Math.abs(dl) < 0.05) return; for (const m of ['legM', 'optM', 'metM']) g[m] = f1(g[m] + dl); const t = c === j.chains[0] && j.audit && j.audit.legs && j.audit.legs.find(t => t.to === k); if (t) for (const m of ['sugM', 'optM', 'metM']) t[m] = f1(t[m] + dl); });
    if (c.lengthM) c.lengthM = f1(L); if (c.startM) c.startM = f1(carry(edges, dirs, a, c.startM).m); if (c.finishM) c.finishM = f1(carry(edges, dirs, a, c.finishM).m);
    if (c === j.chains[0]) { j.lengthM = f1(L); j.startM = f1(carry(edges, dirs, a, j.startM).m); if (j.finishM) j.finishM = f1(carry(edges, dirs, a, j.finishM).m); }
  }
  if (any) for (const c of j.chains) { if (c.edges) Object.assign(c, split(c.edges, c.dirs)); for (const g of c.cps) { onPart(g); for (const q of g.spans || []) onPart(q); } }
  console.log(any ? `${f}: refitted, length ${j.lengthM} m, a gate moved ${most.toFixed(2)} m at most` : `${f}: nothing of it moved`);
  if (any && W) writeFileSync(path, JSON.stringify(j, null, 1) + (text.endsWith('\n') ? '\n' : ''));
}
process.exit(bad ? 1 : 0);

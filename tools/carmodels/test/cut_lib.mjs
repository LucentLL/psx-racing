// THE SAW both stand-ins use (cut_standin.mjs, cut_typex.mjs): an OBJ read, a polygon split at a plane with the same points
// and normals on both sides, an OBJ written.
import fs from 'fs';

export const X = (s, at) => [s, 0, 0, -s * at], Y = (s, at) => [0, s, 0, -s * at], Z = (s, at) => [0, 0, s, -s * at];
export const unit = v => { const l = Math.hypot(...v); return v.map(x => x / l); };
export function read(file) {
  const v = [], vt = [], vn = [], objs = [];
  let mtl = '';
  for (const l of fs.readFileSync(file, 'utf8').split(/\r?\n/)) {
    const p = l.trim().split(/\s+/);
    if (p[0] === 'v') v.push(p.slice(1, 4).map(Number));
    else if (p[0] === 'vt') vt.push(p.slice(1, 3).map(Number));
    else if (p[0] === 'vn') vn.push(p.slice(1, 4).map(Number));
    else if (p[0] === 'o') objs.push({ name: p[1], tris: [] });
    else if (p[0] === 'usemtl') mtl = p[1];
    else if (p[0] === 'f') {
      const c = p.slice(1).map(q => q.split('/').map(Number));
      for (let k = 1; k + 1 < c.length; k++) objs.at(-1).tris.push({ mtl, c: [c[0], c[k], c[k + 1]] });
    }
  }
  // (a face may name a normal that stands further down the file)
  for (const o of objs) for (const t of o.tris) t.c = t.c.map(i => ({ p: v[i[0] - 1], t: vt[i[1] - 1], n: vn[i[2] - 1] }));
  return objs;
}
export const mix = (a, b, k) => a.map((x, i) => x + (b[i] - x) * k);
/// The polygon either side of a plane.
export function split(poly, P) {
  const d = poly.map(q => { const e = P[0] * q.p[0] + P[1] * q.p[1] + P[2] * q.p[2] + P[3]; return Math.abs(e) < 1e-5 ? 0 : e; });
  const a = [], b = [];
  poly.forEach((q, i) => {
    const r = poly[(i + 1) % poly.length], x = d[i], y = d[(i + 1) % poly.length];
    if (x >= 0) a.push(q);
    if (x <= 0) b.push(q);
    if (x * y < 0) {
      // the same cut whichever way round the neighbour has this edge
      const swap = String(q.p) > String(r.p), [u, w, du, dw] = swap ? [r, q, y, x] : [q, r, x, y], k = du / (du - dw);
      const c = { p: mix(u.p, w.p, k), t: mix(u.t, w.t, k), n: unit(mix(u.n, w.n, k)) };
      a.push(c); b.push(c);
    }
  });
  return [d.some(x => x > 0) ? a : [], d.some(x => x < 0) ? b : []];
}
export const key = t => t.c.map(q => q.p.map(x => x.toFixed(4)).join(',')).sort().join('|');
export function write(file, list) {
  const pool = [new Map(), new Map(), new Map()], lines = [[], [], []], tag = ['v', 'vt', 'vn'], body = [];
  const id = (k, x) => { const s = x.map(q => q.toFixed(6)).join(' '); if (!pool[k].has(s)) { lines[k].push(`${tag[k]} ${s}`); pool[k].set(s, lines[k].length); } return pool[k].get(s); };
  for (const o of list) {
    body.push('o ' + o.name);
    let was = '';
    for (const q of o.polys) {
      if (q.mtl !== was) body.push('usemtl ' + (was = q.mtl));
      body.push('f ' + q.c.map(c => `${id(0, c.p)}/${id(1, c.t)}/${id(2, c.n)}`).join(' '));
    }
  }
  fs.writeFileSync(file, lines.flat().concat(body).join('\n') + '\n');
}
export const tris = polys => polys.reduce((a, q) => a + q.c.length - 2, 0);

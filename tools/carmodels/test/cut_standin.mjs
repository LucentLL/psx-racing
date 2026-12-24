// A STAND-IN WITH EVERY PANEL, CUT OUT OF A REAL POP-UP BODY (DAMAGE-1224): the fastback_96 as it is in the game
// (converted/fastback_96_v13, lamps down and lamps up) sawn along its own panel lines into Hood, Hatch, Door_L/R,
// Bumper_F/R and Fender_L/R, with plain dark boxes behind them. NOT ART and never in the catalog: it proves the
// converter, the baker and the game on a pop-up car before a real one with panels exists.
//
//   node tools/carmodels/test/cut_standin.mjs && node tools/carmodels/export_models.mjs test5a_popup
//
// Writes test/out/test5a_popup/: test5a_popup.obj, test5a_popup_up.obj, test5a_popup_parts.json (as glb2parts.py would),
// textures/. Not in the repository (.gitignore).
// Frame: the OBJ's (metres, Y up, nose -Z, the car's left at -X). A triangle over a line is cut there, so both panels
// carry the same points and the same normals along it, in both lamp states.
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const here = path.dirname(fileURLToPath(import.meta.url));
const from = path.join(here, '..', 'converted', 'fastback_96_v13');
const out = path.join(here, 'out', 'test5a_popup');
fs.mkdirSync(path.join(out, 'textures'), { recursive: true });
fs.copyFileSync(path.join(from, 'fastback_96_white_512x256.png'), path.join(out, 'textures', 'test5a_popup_512x256.png'));

// ---- the panels: each a list of convex rooms {planes: [a, b, c, d] keeps a x + b y + c z + d > 0, skin: which faces}
const X = (s, at) => [s, 0, 0, -s * at], Y = (s, at) => [0, s, 0, -s * at], Z = (s, at) => [0, 0, s, -s * at];
const outward = (n, x) => n[0] * Math.sign(x) > 0.15 || n[1] > 0.2;
const side = s => (n, c) => outward(n, c[0]) && c[0] * s > 0;
const any = () => true;
const both = f => [-1, 1].flatMap(f);
const panels = {
  Hood: both(s => [
    { planes: [X(s, 0), X(-s, s * 0.71), Z(1, -1.815), [s * 0.125, 0, -1, -0.845], Y(1, 0.5)], skin: n => n[1] > 0.2 },
    { planes: [X(s, 0), X(-s, s * 0.395), Z(1, -1.92), Z(-1, -1.815), Y(1, 0.5)], skin: n => n[1] > 0.2 }]),
  Hatch: [
    ...both(s => [{ planes: [X(s, 0), [-s, 0, 0.045, 0.518], Z(1, 0.822), Z(-1, 2.13), Y(1, 0.84)], skin: n => n[1] > 0.15 }]),
    { planes: [Z(1, 1.76), Y(1, 0.88)], skin: any }],
  Bumper_F: [
    { planes: [Z(-1, -1.85), Y(-1, 0.505)], skin: (n, c) => n[2] < -0.1 || outward(n, c[0]) },
    ...both(s => [{ planes: [X(s, s * 0.6), Z(1, -1.85), Z(-1, -1.587), Y(-1, 0.387)], skin: side(s) }])],
  Bumper_R: [
    { planes: [Z(1, 2.0), Y(-1, 0.597), Y(1, 0.245)], skin: (n, c) => n[2] > 0.1 || outward(n, c[0]) },
    ...both(s => [{ planes: [X(s, s * 0.66), Z(-1, 2.0), Z(1, 1.587), Y(-1, 0.387)], skin: side(s) }])],
};
for (const [nm, s] of [['L', -1], ['R', 1]]) {
  panels['Fender_' + nm] = [
    { planes: [X(s, s * 0.71), Z(1, -1.85), Z(-1, -1.587), Y(1, 0.387)], skin: side(s) },
    { planes: [X(s, s * 0.71), Z(1, -1.587), Z(-1, -0.655), Y(-1, 0.815)], skin: side(s) }];
  panels['Door_' + nm] = [
    { planes: [X(s, s * 0.68), Z(1, -0.655), Z(-1, 0.635), Y(1, 0.255), Y(-1, 0.815)], skin: side(s) },
    { planes: [X(s, s * 0.5), [0, -1, 0.515, 1.14], [0, 0.18, -1, 0.395], Y(1, 0.815), Y(-1, 1.165)], skin: (n, c) => n[0] * s > 0.3 && c[0] * s > 0 },
    { planes: [X(s, s * 0.745), Z(1, -0.5), Z(-1, -0.34), Y(1, 0.79), Y(-1, 0.92)], skin: any }];
}
const order = ['Door_L', 'Door_R', 'Hood', 'Hatch', 'Bumper_F', 'Bumper_R', 'Fender_L', 'Fender_R'];

// ---- hinges and mounts (the page's rules)
const hinge = {
  Hood: { origin: [0, 0.80, -0.80], axis: [1, 0, 0], open_deg: 50 },
  Hatch: { origin: [0, 1.19, 0.83], axis: [-1, 0, 0], open_deg: 55 },
  Door_L: { origin: [-0.82, 0.55, -0.64], axis: [0, -1, 0], open_deg: 62 },
  Door_R: { origin: [0.82, 0.55, -0.64], axis: [0, 1, 0], open_deg: 62 },
};
const mounts = {
  Bumper_F: [[-0.80, 0.37, -1.62], [0.80, 0.37, -1.62]], Bumper_R: [[-0.80, 0.37, 1.62], [0.80, 0.37, 1.62]],
  Fender_L: [[-0.74, 0.79, -0.72], [-0.74, 0.60, -1.82]], Fender_R: [[0.74, 0.79, -0.72], [0.74, 0.60, -1.82]],
};
const unit = v => { const l = Math.hypot(...v); return v.map(x => x / l); };

function read(file) {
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
const mix = (a, b, k) => a.map((x, i) => x + (b[i] - x) * k);
/// The polygon either side of a plane.
function split(poly, P) {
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
// a face that is not the same in both lamp states belongs to the lamps: it stays on Body
const key = t => t.c.map(q => q.p.map(x => x.toFixed(4)).join(',')).sort().join('|');
function cut(objs, other) {
  const twin = new Set(other.find(o => o.name === 'Body').tris.map(key));
  const got = Object.fromEntries(order.map(n => [n, []])), body = [];
  const all = objs.find(o => o.name === 'Body').tris;
  for (const t of all) {
    if (!twin.has(key(t))) { body.push({ mtl: t.mtl, c: t.c }); continue; }
    let rest = [t.c];
    const A = t.c.map(q => q.p), e1 = mix(A[0], A[1], 1).map((x, i) => x - A[0][i]), e2 = A[2].map((x, i) => x - A[0][i]);
    let fn = [e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]];
    if (Math.hypot(...fn) < 1e-12) { body.push({ mtl: t.mtl, c: t.c }); continue; }
    fn = unit(fn);
    const mid = [0, 1, 2].map(k => (A[0][k] + A[1][k] + A[2][k]) / 3);
    for (const name of order)
      for (const room of panels[name]) {
        if (!room.skin(fn, mid)) continue;
        const next = [];
        for (const poly of rest) {
          let inside = poly;
          const off = [];
          for (const P of room.planes) {
            const [a, b] = split(inside, P);
            if (b.length > 2) off.push(b);
            inside = a;
            if (inside.length < 3) break;
          }
          // (a face that only passes by keeps its one piece)
          if (inside.length > 2) { got[name].push({ mtl: t.mtl, c: inside }); next.push(...off); }
          else next.push(poly);
        }
        rest = next;
      }
    for (const poly of rest) body.push({ mtl: t.mtl, c: poly });
  }
  return { got, body };
}
// ---- what stands behind: plain boxes and the panels' own backs, off a dark and a grey place on the sheet
const DARK = [0.30, 0.55], GREY = [0.30, 0.55];
function box(lo, hi, uv, inside = false) {
  const F = [[[0, 0, 0], [0, 0, 1], [0, 1, 1], [0, 1, 0]], [[1, 0, 0], [1, 1, 0], [1, 1, 1], [1, 0, 1]], [[0, 0, 0], [1, 0, 0], [1, 0, 1], [0, 0, 1]],
             [[0, 1, 0], [0, 1, 1], [1, 1, 1], [1, 1, 0]], [[0, 0, 0], [0, 1, 0], [1, 1, 0], [1, 0, 0]], [[0, 0, 1], [1, 0, 1], [1, 1, 1], [0, 1, 1]]];
  const N = [[-1, 0, 0], [1, 0, 0], [0, -1, 0], [0, 1, 0], [0, 0, -1], [0, 0, 1]];
  return F.flatMap((f, i) => {
    if (inside && i === 3) return [];      // a tray: open on top
    let c = f.map(q => ({ p: q.map((x, k) => x ? hi[k] : lo[k]), t: uv, n: N[i].map(x => inside ? -x : x) }));
    if (inside) c = c.reverse();
    return [{ mtl: 'StandIn', c }];
  });
}
const back = polys => polys.map(q => ({ mtl: q.mtl, c: q.c.map(k => ({ p: k.p.map((x, i) => x - k.n[i] * 0.008), t: UVDARK, n: k.n.map(x => -x) })).reverse() }));
let UVDARK = DARK, UVGREY = GREY;

function behind(got) {
  const o = [];
  for (const n of order) o.push({ name: n + '_Inner', parent: n, polys: back(got[n]) });
  o.push({ name: 'Bay', parent: null, polys: box([-0.62, 0.22, -1.80], [0.62, 0.52, -0.86], UVDARK, true).concat(box([-0.30, 0.24, -1.55], [0.25, 0.60, -1.00], UVGREY)) });
  o.push({ name: 'TrunkWell', parent: null, polys: box([-0.62, 0.45, 0.95], [0.62, 0.70, 1.92], UVDARK, true) });
  for (const [nm, s] of [['L', -1], ['R', 1]]) {
    const w = (a, b) => [Math.min(s * a, s * b), Math.max(s * a, s * b)], j = w(0.70, 0.755), p = w(0.62, 0.74);
    o.push({ name: 'Jamb_' + nm, parent: null, polys: box([j[0], 0.17, -0.62], [j[1], 0.27, 0.62], UVDARK) });
    o.push({ name: 'Well_' + nm, parent: null, polys: box([p[0], 0.18, -0.74], [p[1], 0.74, -0.67], UVDARK) });
  }
  o.push({ name: 'Crash_F', parent: null, polys: box([-0.60, 0.36, -2.08], [0.60, 0.46, -2.02], UVGREY)
    .concat(box([-0.50, 0.33, -2.02], [-0.42, 0.45, -1.80], UVGREY), box([0.42, 0.33, -2.02], [0.50, 0.45, -1.80], UVGREY), box([-0.62, 0.18, -1.86], [0.62, 0.56, -1.80], UVDARK)) });
  o.push({ name: 'Crash_R', parent: null, polys: box([-0.62, 0.36, 2.10], [0.62, 0.46, 2.16], UVGREY).concat(box([-0.70, 0.24, 1.96], [0.70, 0.58, 2.00], UVDARK)) });
  return o;
}
function write(file, list) {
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
const tris = polys => polys.reduce((a, q) => a + q.c.length - 2, 0);

let doc = null;
const down = read(path.join(from, 'fastback_96_v13.obj')), up = read(path.join(from, 'fastback_96_v13_up.obj'));
for (const [objs, other, name] of [[down, up, 'test5a_popup.obj'], [up, down, 'test5a_popup_up.obj']]) {
  // a dark and a grey place: the tyre and the brake disc of this very car
  const wheel = objs.find(o => o.name === 'Wheel_FL').tris;
  const far = [...wheel].sort((a, b) => Math.hypot(b.c[0].p[1] - 0.3135, b.c[0].p[2] + 1.2375) - Math.hypot(a.c[0].p[1] - 0.3135, a.c[0].p[2] + 1.2375));
  UVDARK = far[0].c[0].t; UVGREY = far.at(-1).c[0].t;
  const { got, body } = cut(objs, other);
  const list = [{ name: 'Body', parent: null, polys: body }];
  for (const n of order) list.push({ name: n, parent: 'Body', polys: got[n] });
  for (const o of objs) if (o.name !== 'Body')
    list.push({ name: o.name, parent: o.name === 'MirrorGlass_L' ? 'Door_L' : o.name === 'MirrorGlass_R' ? 'Door_R' : o.name.startsWith('Lens') ? 'Body' : null, polys: o.tris });
  list.push(...behind(got));
  write(path.join(out, name), list);
  console.log(name + ': ' + list.map(o => `${o.name} ${tris(o.polys)}`).join(', '));
  if (doc) continue;
  const open = n => /_Inner$|^(Jamb_L|Jamb_R|Bay|TrunkWell|Crash_F|Crash_R|Well_L|Well_R)$/.test(n);
  doc = {
    vehicle: 'test5a_popup', space: 'GLB: metres, Y up, nose -Z', problems: [],
    panels: Object.keys(hinge).map(n => ({ name: n, parent: 'Body', ...hinge[n], set: 'closed', tris: tris(got[n]) })),
    loose: Object.keys(mounts).map(n => { const [a, b] = mounts[n]; return { name: n, parent: 'Body', origin: n.startsWith('Fender') ? a : mix(a, b, 0.5), axis: unit(b.map((x, i) => x - a[i])), mounts: [a, b], set: 'closed', tris: tris(got[n]) }; }),
    plates: [{ name: 'Plate_R', parent: 'Bumper_R', origin: [0, 0.385, 2.29], normal: [0, 0, 1] }],
    kits: [],
    objects: list.filter(o => !(o.name in hinge) && !(o.name in mounts)).map(o => ({ name: o.name, parent: o.parent, set: open(o.name) ? 'open' : 'closed', tris: tris(o.polys) })),
  };
}
fs.writeFileSync(path.join(out, 'test5a_popup_parts.json'), JSON.stringify(doc, null, 1));

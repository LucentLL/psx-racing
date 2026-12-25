// THE FRONT COVER OF THE TYPE X, CUT WHERE THE CAR DRAWS ITS GAPS (DAMAGE-1224, owner 12-25: "The area in front of the
// headlights is also part of the bumper, so this doesn't make much sense to me that it stayed attached"). Out of the game's
// own v20 (converted/fastback_96_v20, lamps down and up, its hood and its bay as delivered):
//   Bumper_F  the whole painted cover: up to the hood's front edge and the front edges of the lamp lids; at the side from
//             the lid's outer front corner along the drawn gap back to z -1.855, down it to the rub strip, along the strip
//             to the wheel opening; down to the lip. The fog lamps and the lip go with it.
//   Fender_L/R  behind that gap, between the hood, the door and the strip, with the side marker.
// The rear bumper has no such gap yet and stays on the car. Behind the cover: a crash bar on two frame horns, the radiator
// in its support, the lamps' housings. NOT ART and never in the catalog.
//
//   node tools/carmodels/test/cut_typex.mjs && node tools/carmodels/export_models.mjs test5b_nose
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';
import { X, Y, Z, unit, read, split, key, write, tris } from './cut_lib.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const from = path.join(here, '..', 'converted', 'fastback_96_v20'), out = path.join(here, 'out', 'test5b_nose');
fs.mkdirSync(path.join(out, 'textures'), { recursive: true });
fs.copyFileSync(path.join(from, 'fastback_96_white_512x256.png'), path.join(out, 'textures', 'test5b_nose_512x256.png'));
fs.copyFileSync(path.join(from, 'wheel.png'), path.join(out, 'textures', 'wheel.png'));

// ---- the gaps as v20 draws them (its side view)
const GAP = -1.855, STRIP = 0.390, ARCH = -1.587;
const GAPTOP = [0, -1, 0.1128, 0.7662], OVER = GAPTOP.map(x => -x);      // the line from the lid's corner (y 0.535 at z -2.05) to the gap's top (y 0.557 at z -1.855)
const LID = { x: [0.388, 0.694], z: [-2.10, -1.825] };
const rooms = {
  Bumper_F: [
    { planes: [Z(-1, GAP), GAPTOP] },
    { planes: [Z(-1, GAP), OVER, X(1, -0.694), X(-1, 0.694)] },
    { planes: [Z(1, GAP), Z(-1, ARCH), Y(-1, STRIP)] }],
};
for (const [nm, s] of [['L', -1], ['R', 1]]) rooms['Fender_' + nm] = [
  { planes: [X(s, s * 0.69), Z(-1, GAP), OVER], side: s },
  { planes: [X(s, s * 0.69), Z(1, GAP), Z(-1, ARCH), Y(1, STRIP)], side: s },
  { planes: [X(s, s * 0.69), Z(1, ARCH), Z(-1, -0.655), Y(1, 0.255), Y(-1, 0.815)], side: s }];
const order = ['Fender_L', 'Fender_R', 'Bumper_F'];
const mounts = {
  Bumper_F: [[-0.80, 0.37, -1.62], [0.80, 0.37, -1.62]],
  Fender_L: [[-0.74, 0.77, -0.72], [-0.74, 0.60, -1.82]], Fender_R: [[0.74, 0.77, -0.72], [0.74, 0.60, -1.82]],
};
// what goes with a panel though it is a part of its own
const rider = (name, mid) => /^(FogBezel_|BumperShoulders$)/.test(name) ? 'Bumper_F' : /^SideMarkers_/.test(name) && mid[2] < 0 ? 'Fender_' + name.at(-1) : null;

const sub = (a, b) => a.map((x, i) => x - b[i]), dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const midOf = c => [0, 1, 2].map(k => (c[0].p[k] + c[1].p[k] + c[2].p[k]) / 3);
const normalOf = c => { const n = cross(sub(c[1].p, c[0].p), sub(c[2].p, c[0].p)); return Math.hypot(...n) < 1e-12 ? null : unit(n); };
function hits(o, d, far, faces) {
  for (const t of faces) {
    const [a, b, c] = t.c.map(q => q.p), e1 = sub(b, a), e2 = sub(c, a), h = cross(d, e2), det = dot(e1, h);
    if (Math.abs(det) < 1e-12) continue;
    const s = sub(o, a), u = dot(s, h) / det, q = cross(s, e1), v = dot(d, q) / det, k = dot(e2, q) / det;
    if (u >= 0 && v >= 0 && u + v <= 1 && k > 1e-4 && k < far) return true;
  }
  return false;
}
/// How wide a cut piece is across its longest line (a needle of 2 cm by 1 mm stood up at each corner of the cover, 12-25).
function width(c) {
  let far = 0, area = 0;
  for (let i = 0; i < c.length; i++) for (let j = 0; j < i; j++) far = Math.max(far, Math.hypot(...sub(c[i].p, c[j].p)));
  for (let k = 1; k + 1 < c.length; k++) area += Math.hypot(...cross(sub(c[k].p, c[0].p), sub(c[k + 1].p, c[0].p))) / 2;
  return far > 0 ? 2 * area / far : 0;
}
/// The walls of the lamp wells: under a lid, and what they look at is another wall or the lid. They stay on the car.
function wells(objs) {
  const near = objs.filter(o => /^(Body|Hood|Popup_.|Lens_.)$/.test(o.name)).flatMap(o => o.tris).filter(t => t.c.some(q => q.p[2] < -1.70));
  const set = new Set();
  for (const t of objs.find(o => o.name === 'Body').tris) {
    const m = midOf(t.c), n = normalOf(t.c), x = Math.abs(m[0]);
    // (its two side walls stand a finger outside the lid: on the cover they were two flaps, 12-25)
    const w = n && Math.abs(n[0]) > 0.8 ? 0.022 : 0;
    if (!n || x < LID.x[0] - w || x > LID.x[1] + w || m[2] < LID.z[0] || m[2] > LID.z[1] || m[1] < 0.42) continue;
    if (hits(m.map((q, i) => q + n[i] * 0.0005), n, 0.35, near)) set.add(key(t));
  }
  return set;
}

// ---- behind the cover. Dull places of v20's own sheet: its bay wears them, and its material mask knows them
const DARK = [0.0256, 0.7104], STEEL = [0.5891, 0.0454], BAR = [0.1760, 0.0366];
const APRON = [0.4207, 0.0708];           // the painted sheet of v20's own bay
const PLASTIC = [0.5891, 0.0454];      // the cover's back: dull middle gray, so that its ribs can be read (nearly black before, 12-25)
const face = (f, uv) => { const n = unit(cross(sub(f[1], f[0]), sub(f[2], f[0]))); return { mtl: 'StandIn', c: f.map(p => ({ p, t: uv, n })) }; };
/// A box, or a slanted one: lo and hi in x and y at its front (z0) and at its back (z1).
function beam([x0, x1, y0, y1, z0], [u0, u1, v0, v1, z1], uv, skip = '') {
  const A = [x0, y0, z0], B = [x1, y0, z0], C = [x1, y1, z0], D = [x0, y1, z0], E = [u0, v0, z1], F = [u1, v0, z1], G = [u1, v1, z1], H = [u0, v1, z1];
  const f = { f: [A, D, C, B], b: [E, F, G, H], l: [A, E, H, D], r: [B, C, G, F], u: [D, H, G, C], d: [A, B, F, E] };
  return Object.keys(f).filter(k => !skip.includes(k)).map(k => face(f[k], uv));
}
/// The lamp unit from outside: one closed body round each well, open under the lid. (The wells' own walls turned over folded one
/// by one behind a crushed nose: black spikes under the lid, 12-25. In one piece it goes back as one.)
function housing(well, side) {
  const P = [], seen = new Set();
  for (const q of well) for (const k of q.c) if (k.p[0] * side > 0) { const s = k.p.map(x => Math.round(x * 500)).join(); if (!seen.has(s)) { seen.add(s); P.push(k.p); } }
  const mid = [0, 1, 2].map(i => P.reduce((a, p) => a + p[i], 0) / P.length), out = [], done = new Set();
  for (let i = 0; i < P.length; i++) for (let j = i + 1; j < P.length; j++) for (let k = j + 1; k < P.length; k++) {
    let n = cross(sub(P[j], P[i]), sub(P[k], P[i]));
    if (Math.hypot(...n) < 1e-6) continue;
    n = unit(n);
    if (dot(n, sub(P[i], mid)) < 0) n = n.map(x => -x);
    const w = dot(n, P[i]);
    if (P.some(p => dot(n, p) - w > 0.0015)) continue;
    const s = n.map(x => Math.round(x * 25)).join() + ',' + Math.round(w * 200);
    if (done.has(s)) continue;
    done.add(s);
    if (n[1] > 0.45) continue;      // (the lid's side)
    const on = P.filter(p => w - dot(n, p) < 0.003), c = [0, 1, 2].map(a => on.reduce((t, p) => t + p[a], 0) / on.length);
    const u = unit(sub(on.reduce((a, p) => Math.hypot(...sub(p, c)) > Math.hypot(...sub(a, c)) ? p : a), c)), v = cross(n, u);
    const ring = on.map(p => [Math.atan2(dot(sub(p, c), v), dot(sub(p, c), u)), p]).sort((a, b) => a[0] - b[0]).map(x => x[1].map((q, a) => q + (a === 1 ? Math.min(0, q - mid[1]) * 0.03 : (q - mid[a]) * 0.03)));
    if (ring.length > 2) out.push({ mtl: 'StandIn', c: ring.map(p => ({ p, t: DARK, n })) });
  }
  return out;
}
/// Upright ribs on the back of the cover, 18 mm deep, wherever its skin is there to carry them.
function ribs(cover) {
  const o = [], T = cover.flatMap(q => q.c.slice(1, -1).map((_, i) => [q.c[0].p, q.c[i + 1].p, q.c[i + 2].p])).filter(t => t.some(p => p[2] < -1.75));
  const skin = (x, y) => {      // the hindmost sheet that looks forward there
    let z = null;
    for (const [a, b, c] of T) {
      const d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1]);
      if (Math.abs(d) < 1e-9) continue;
      const u = ((x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y - a[1])) / d, v = ((b[0] - a[0]) * (y - a[1]) - (x - a[0]) * (b[1] - a[1])) / d;
      if (u < 0 || v < 0 || u + v > 1) continue;
      const q = a[2] + u * (b[2] - a[2]) + v * (c[2] - a[2]);
      if (z === null || q > z) z = q;
    }
    return z;
  };
  for (const x of [-0.62, -0.50, -0.38, -0.26, -0.13, 0, 0.13, 0.26, 0.38, 0.50, 0.62])
    for (let y = 0.16; y < 0.60; y += 0.04) {
      const a = skin(x, y), b = skin(x, y + 0.04);
      if (a === null || b === null || Math.abs(a - b) > 0.045) continue;
      const q = [[x, y, a + 0.003], [x, y + 0.04, b + 0.003], [x, y + 0.04, b + 0.021], [x, y, a + 0.021]];
      o.push(face(q, PLASTIC), face([...q].reverse(), PLASTIC));
      const e = [[x - 0.002, y, a + 0.021], [x + 0.002, y, a + 0.021], [x + 0.002, y + 0.04, b + 0.021], [x - 0.002, y + 0.04, b + 0.021]];
      o.push(face(e, BAR));
    }
  return o;
}
function crash(well) {
  const o = [...housing(well, -1), ...housing(well, 1)];
  // the bar: eight straight lengths along the nose's curve, a groove pressed into its face
  const at = x => -2.115 + 0.30 * x * x, n = 8, w = 1.28 / n;
  for (let i = 0; i < n; i++) {
    const a = -0.64 + i * w, b = a + w, q = (x, y, d) => [x, y, at(x) + d];
    for (const [y0, y1, fr, uv] of [[0.325, 0.355, 0, BAR], [0.355, 0.390, 0.018, STEEL], [0.390, 0.420, 0, BAR]]) {
      const A = q(a, y0, fr), B = q(b, y0, fr), C = q(b, y1, fr), D = q(a, y1, fr), E = q(a, y0, 0.055), F = q(b, y0, 0.055), G = q(b, y1, 0.055), H = q(a, y1, 0.055);
      for (const f of [[A, D, C, B], [E, F, G, H], [D, H, G, C], [A, B, F, E]]) o.push(face(f, uv));
      if (i === 0) o.push(face([A, E, H, D], uv));
      if (i === n - 1) o.push(face([B, C, G, F], uv));
    }
  }
  for (const s of [-1, 1]) {
    const x = (a, b) => [Math.min(s * a, s * b), Math.max(s * a, s * b)];
    o.push(...beam([...x(0.40, 0.475), 0.328, 0.415, -2.01], [...x(0.385, 0.50), 0.30, 0.425, -1.80], BAR));            // the frame horn, wider at its foot
    o.push(...beam([...x(0.38, 0.495), 0.312, 0.428, -2.012], [...x(0.38, 0.495), 0.312, 0.428, -2.000], STEEL));      // ...and its plate on the bar
    for (const [a, b] of [[0.335, 0.375], [0.655, 0.690]])                                                             // the support's uprights
      o.push(...beam([...x(a, b), 0.185, 0.560, -1.890], [...x(a, b), 0.185, 0.560, -1.855], STEEL));
    o.push(...beam([...x(0.375, 0.655), 0.205, 0.545, -1.830], [...x(0.375, 0.655), 0.205, 0.545, -1.820], DARK));     // the dark panel beside the radiator
    o.push(...beam([...x(0.60, 0.765), 0.16, 0.545, -1.700], [...x(0.60, 0.765), 0.16, 0.545, -1.690], DARK));             // the wheel tunnel's front wall
  }
  // behind a wing that came off: the door's hinge pillar, the side of the bulkhead up to it, the cowl's end over both (a hole
  // before, and through it the road and the far wheel, 12-25)
  for (const s of [-1, 1]) {
    // [x inside, x outside, z front, z back] at the foot, at the waist and under the windshield's corner
    const at = [[0.140, 0.70, 0.800, -0.800, -0.600], [0.600, 0.70, 0.795, -0.800, -0.600], [0.768, 0.64, 0.735, -0.800, -0.560]];
    const ring = ([y, a, b, f, k]) => [[s * a, y, f], [s * b, y, f], [s * b, y, k], [s * a, y, k]];
    for (let i = 0; i < 2; i++) {
      const A = ring(at[i]), B = ring(at[i + 1]);
      for (let k = 0; k < 4; k++) { const f = [A[k], A[(k + 1) % 4], B[(k + 1) % 4], B[k]]; o.push(face(s > 0 ? f : f.reverse(), APRON)); }
    }
    const T = ring(at[2]); o.push(face(s > 0 ? T.reverse() : T, APRON));
    const x = (a, b) => [Math.min(s * a, s * b), Math.max(s * a, s * b)];
    o.push(...beam([...x(0.42, 0.71), 0.140, 0.768, -0.792], [...x(0.42, 0.71), 0.140, 0.768, -0.780], APRON));
    for (const y of [0.300, 0.480, 0.660]) o.push(...beam([...x(0.735, 0.765), y, y + 0.030, -0.806], [...x(0.735, 0.765), y, y + 0.030, -0.800], STEEL));      // its bolts' plates
  }
  o.push(...beam([-0.02, 0.02, 0.205, 0.545, -1.880], [-0.02, 0.02, 0.205, 0.545, -1.855], STEEL));      // the hood lock's post
  o.push(...beam([-0.69, 0.69, 0.545, 0.585, -1.900], [-0.69, 0.69, 0.545, 0.585, -1.845], STEEL));      // the upper tie bar
  o.push(...beam([-0.69, 0.69, 0.165, 0.205, -1.900], [-0.69, 0.69, 0.165, 0.205, -1.845], STEEL));      // the lower one
  o.push(...beam([-0.335, 0.335, 0.205, 0.545, -1.840], [-0.335, 0.335, 0.205, 0.545, -1.820], DARK));   // the radiator's core and its fins
  for (let y = 0.235; y < 0.53; y += 0.036) o.push(...beam([-0.315, 0.315, y, y + 0.012, -1.847], [-0.315, 0.315, y, y + 0.012, -1.840], STEEL, 'blr'));
  o.push(...beam([-0.60, 0.60, 0.150, 0.158, -1.90], [-0.66, 0.66, 0.150, 0.158, -1.62], DARK));         // the tray under it
  return o;
}
const back = polys => polys.map(q => ({ mtl: q.mtl, c: q.c.map(k => ({ p: k.p.map((x, i) => x - k.n[i] * 0.004), t: PLASTIC, n: k.n.map(x => -x) })).reverse() }));

/// The polygons of one list by shared corners: each island and its area.
function islands(polys) {
  const at = new Map(), up = polys.map((_, i) => i), find = i => { while (up[i] !== i) i = up[i] = up[up[i]]; return i; };
  polys.forEach((q, i) => q.c.forEach(k => { const s = k.p.map(x => Math.round(x * 2000)).join(); if (at.has(s)) up[find(i)] = find(at.get(s)); else at.set(s, i); }));
  const got = new Map();
  polys.forEach((q, i) => {
    const r = find(i), e = got.get(r) || { polys: [], area: 0 };
    e.polys.push(q);
    for (let k = 1; k + 1 < q.c.length; k++) e.area += Math.hypot(...cross(sub(q.c[k].p, q.c[0].p), sub(q.c[k + 1].p, q.c[0].p))) / 2;
    got.set(r, e);
  });
  return [...got.values()];
}

const down = read(path.join(from, 'fastback_96_v20.obj')), up = read(path.join(from, 'fastback_96_v20_up.obj'));
const stays = wells(down);
console.log('lamp well faces that stay on the car:', stays.size);
let doc = null;
for (const [objs, other, file] of [[down, up, 'test5b_nose.obj'], [up, down, 'test5b_nose_up.obj']]) {
  const twin = new Set(other.find(o => o.name === 'Body').tris.map(key));
  const got = Object.fromEntries(order.map(n => [n, []])), body = [];
  for (const t of objs.find(o => o.name === 'Body').tris) {
    const n = normalOf(t.c), k = key(t);
    if (!n || !twin.has(k) || stays.has(k)) { body.push(t); continue; }
    let rest = [t.c];
    for (const name of order)
      for (const room of rooms[name]) {
        if (room.side && midOf(t.c)[0] * room.side < 0) continue;
        const next = [];
        for (const poly of rest) {
          let inside = poly;
          const off = [];
          for (const P of room.planes) { const [a, b] = split(inside, P); if (b.length > 2) off.push(b); inside = a; if (inside.length < 3) break; }
          if (inside.length > 2 && !(off.length && name === 'Bumper_F' && Math.abs(Math.abs(midOf(inside)[0]) - 0.686) < 0.006 && midOf(inside)[1] > 0.5 && width(inside) < 0.004)) { got[name].push({ mtl: t.mtl, c: inside }); next.push(...off); } else next.push(poly);
        }
        rest = next;
      }
    for (const poly of rest) body.push({ mtl: t.mtl, c: poly });
  }
  // a scrap of the nose under 13 square centimetres (2 square inches) that hangs on nothing goes with the cover
  let scraps = 0;
  const keep = [];
  for (const e of islands(body)) {
    const m = midOf(e.polys[0].c);
    if (e.area < 0.0013 && m[2] < -1.6 && !e.polys.some(q => q.c.length === 3 && stays.has(key(q)))) { got.Bumper_F.push(...e.polys); scraps++; } else keep.push(...e.polys);
  }
  const rest = [];
  for (const o of objs.filter(o => !/^(Body|Hood|Hood_Inner|Bay)$/.test(o.name))) {
    const mine = [];
    for (const t of o.tris) { const r = rider(o.name, midOf(t.c)); if (r) got[r].push(t); else mine.push(t); }
    if (mine.length) rest.push({ name: o.name, polys: mine });
  }
  // v20's box between the grille and the radiator: gone (on the cover it was a white shelf with a latch, 12-25); Crash_F fills the place
  const bay = objs.find(o => o.name === 'Bay').tris, guide = t => { const m = midOf(t.c); return m[2] < -1.82 && Math.abs(m[0]) < 0.40; };
  const well = objs.find(o => o.name === 'Body').tris.filter(t => stays.has(key(t)));
  const whole = n => ({ name: n, polys: objs.find(o => o.name === n).tris });
  const list = [{ name: 'Body', polys: keep }, ...order.map(n => ({ name: n, polys: got[n] })), whole('Hood'), ...rest, whole('Hood_Inner'), { name: 'Bay', polys: bay.filter(t => !guide(t)) },
    ...order.map(n => ({ name: n + '_Inner', polys: n === 'Bumper_F' ? [...back(got[n]), ...ribs(got[n])] : back(got[n]) })), { name: 'Crash_F', polys: crash(well) }];
  write(path.join(out, file), list);
  console.log(file + ': ' + order.map(n => `${n} ${tris(got[n])}`).join(', ') + `, Body ${tris(keep)}, scraps ${scraps}, Crash_F ${tris(crash(well))}`);
  if (doc) continue;
  const v20 = JSON.parse(fs.readFileSync(path.join(from, 'fastback_96_v20_parts.json'), 'utf8'));
  const parent = n => /_Inner$/.test(n) ? n.slice(0, -6) : n === 'Body' ? null : v20.objects.find(o => o.name === n)?.parent ?? null;
  const open = n => /_Inner$|^(Bay|Crash_F)$/.test(n);
  doc = {
    ...v20, vehicle: 'test5b_nose', problems: [], plates: v20.plates || [],
    loose: order.map(n => { const [a, b] = mounts[n]; return { name: n, parent: 'Body', origin: n.startsWith('Fender') ? a : a.map((x, i) => (x + b[i]) / 2), axis: unit(b.map((x, i) => x - a[i])), mounts: [a, b], set: 'closed', tris: tris(got[n]) }; }),
    objects: list.filter(o => o.name !== 'Hood' && !(o.name in mounts)).map(o => ({ name: o.name, parent: parent(o.name), set: open(o.name) ? 'open' : 'closed', tris: tris(o.polys) })),
  };
}
fs.writeFileSync(path.join(out, 'test5b_nose_parts.json'), JSON.stringify(doc, null, 1));

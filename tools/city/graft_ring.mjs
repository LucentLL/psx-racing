// graft_ring.mjs - SIDE STREETS (2026-12-21): the wider street map laid INTO today's map without
// renumbering it.
//
// The owner chose "Whole streets, wider box" on 11-02. That night's branch (city-sidestreets
// 5461ac17) re-exported the whole city with the ring of side streets in, and never merged: every
// edge and node got a new number (25,560 -> 41,058 edges), and since then the game has grown a dozen
// lists, plans and race files that speak in edge and node numbers of graph b2aa3453.
//
// This does it the other way round. The BASE is the map as it ships (today's export, byte for byte);
// the DONOR is an export with the ring in it (the branch's own file, or a new one: export_osm.mjs
// with PSX_CITY_SIDESTREETS=ring1). From the donor it takes ONLY the streets the base does not have:
//
//   * every base node keeps its number, its place and its height; every base edge keeps its number,
//     its line and its profile. A base road that a side street meets between two junctions is CUT
//     there: the first piece keeps the road's number, the further pieces are appended, and section
//     BASE says which road and which metre each piece came from.
//   * the ring's streets and nodes are appended after them. Where one meets the base its end is
//     drawn onto the base's own line and height (the donor's line work moved arterials up to 0.5 m).
//
// So every (edge, s) and every node number made for the base still finds its place through BASE
// (the game: CityMap.FromBase; here: remapOf), a street the ring does not touch is the same record,
// and a tile with no ring street near it is the same tile.
//
//   node tools/city/graft_ring.mjs --out Assets/PSXRacing/Resources       graft and write
//   node tools/city/graft_ring.mjs --check [--against <dir>]              graft in memory, compare with the shipped file
//        [--base  <charlotte_city.bytes, its folder, or git:<commit>>]    default git:d6cd57ea, the map as PC136 ships it
//        [--donor <the same kinds>]                                       default git:62069b23, the ring as fetched 11-02
//        [--report <file.json>]
//
// The base must be a plain export (no section BASE); both files are in the repository's history, so
// this runs from a checkout alone, without the Overpass cache.
//
// Section BASE (little-endian; CityMap.Base.cs reads it):
//   u32 base graph hash | u32 base nodes | u32 base edges | u32 n | n x { u32 edge; u32 base edge; f32 s0 }
//   one row per APPENDED piece of a base edge, in edge order: piece `edge` begins at arc s0 of base
//   edge `base edge`. (The first piece is the base edge's own number, from 0.) Edges from
//   base edges + n on are the ring's own streets; nodes from base nodes on are new.

import { readFileSync, writeFileSync, mkdirSync, existsSync, realpathSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseCity, graphHash, hashHex, CITY_SECTIONS } from './lib/citydata.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const UNITY = join(HERE, '..', '..');
const RES = join(UNITY, 'Assets', 'PSXRacing', 'Resources');
const CITY = 'Assets/PSXRacing/Resources/charlotte_city.bytes';
const BASE_DEFAULT = 'git:d6cd57ea', DONOR_DEFAULT = 'git:62069b23';
/// A map file: a path, a folder that holds charlotte_city.bytes, or git:<commit>.
function mapFile(v) {
  if (v.startsWith('git:')) {
    const r = spawnSync('git', ['-c', 'safe.directory=*', '-C', UNITY, 'show', `${v.slice(4)}:${CITY}`], { maxBuffer: 1 << 28 });
    if (r.status !== 0) throw new Error(`${v}: ${r.stderr}`);
    return r.stdout;
  }
  const p = resolve(UNITY, v);
  return readFileSync(p.endsWith('.bytes') ? p : join(p, 'charlotte_city.bytes'));
}
const ARGS = process.argv.slice(2);
const arg = (n, d = null) => { const i = ARGS.indexOf(n); return i < 0 ? d : ARGS[i + 1]; };
const f32 = Math.fround;
/// A donor junction this close to the end of the base road it sits on is that road's own node.
const AT_NODE_M = 1.0;
/// A connection farther than this from the base's road is not believed (none in ring1: worst 4.1 m).
const MEET_MAX_M = 6;
/// A ring street's end is drawn onto the base over this much of its length (or half of it).
const EASE_M = 25;
const RPRF_STEP = 10;

// ------------------------------------------------------------------ reading what parseCity leaves out
class Rd {
  constructor(b, p) { this.b = b; this.p = p; }
  u8() { return this.b.readUInt8(this.p++); }
  i8() { return this.b.readInt8(this.p++); }
  u16() { const v = this.b.readUInt16LE(this.p); this.p += 2; return v; }
  u32() { const v = this.b.readUInt32LE(this.p); this.p += 4; return v; }
  f32() { const v = this.b.readFloatLE(this.p); this.p += 4; return v; }
}
export function readFull(buf) {
  const M = parseCity(buf);
  const open = t => M.sections[t] ? new Rd(buf, M.sections[t][0]) : null;
  const rows = (t, f) => { const r = open(t); if (!r) return []; const n = r.u32(), o = new Array(n); for (let i = 0; i < n; i++) o[i] = f(r); return o; };
  M.raw = t => M.sections[t] ? buf.subarray(M.sections[t][0], M.sections[t][1]) : null;
  M.tagn = rows('TAGN', r => ({ lo: r.u32(), hi: r.u32(), way: r.u32(), kind: r.u8(), rawS: r.f32(), edge: r.u32(), s: r.f32() }));
  M.spltRows = rows('SPLT', r => ({ node: r.u32(), u: r.u32(), a: r.u32(), b: r.u32(), offA: r.f32(), offB: r.f32(), rate: r.f32() }));
  M.turnRows = rows('TURN', r => ({ node: r.u32(), kind: r.u8(), r: r.f32() }));
  M.lentRows = rows('LENT', r => ({ edge: r.u32(), s: r.f32(), side: r.i8(), half: r.f32() }));
  M.frntRows = rows('FRNT', r => ({ node: r.u32(), why: r.u8() }));
  M.offRows = [];
  { const r = open('TAPR'); if (r) { const n = r.u32(); r.p += n * 24; const m = r.u32(); for (let i = 0; i < m; i++) M.offRows.push({ edge: r.u32(), o0: r.f32(), o1: r.f32(), t0: r.f32(), t1: r.f32() }); } }
  M.para = { items: [], moved: [] };
  { const r = open('PARA'); if (r) {
    const n = r.u32(); for (let i = 0; i < n; i++) M.para.items.push({ e1: r.u32(), e2: r.u32(), x: r.f32(), z: r.f32(), deficit: r.f32(), metres: r.f32(), core: r.u8(), route: r.u8() });
    const m = r.u32(); for (let i = 0; i < m; i++) M.para.moved.push({ edge: r.u32(), u: r.f32() }); } }
  return M;
}

class Writer {
  constructor() { this.chunks = []; this.buf = Buffer.alloc(1 << 20); this.pos = 0; }
  ensure(n) { if (this.pos + n > this.buf.length) { this.chunks.push(this.buf.subarray(0, this.pos)); this.buf = Buffer.alloc(Math.max(1 << 20, n)); this.pos = 0; } }
  u8(v) { this.ensure(1); this.buf.writeUInt8(v & 255, this.pos); this.pos += 1; }
  i8(v) { this.ensure(1); this.buf.writeInt8(Math.max(-128, Math.min(127, v)), this.pos); this.pos += 1; }
  u16(v) { this.ensure(2); this.buf.writeUInt16LE(v & 65535, this.pos); this.pos += 2; }
  i16(v) { this.ensure(2); this.buf.writeInt16LE(v, this.pos); this.pos += 2; }
  u32(v) { this.ensure(4); this.buf.writeUInt32LE(v >>> 0, this.pos); this.pos += 4; }
  f32(v) { this.ensure(4); this.buf.writeFloatLE(v, this.pos); this.pos += 4; }
  str(s) { const b = Buffer.from(s || '', 'utf8'); let n = b.length; do { let y = n & 0x7f; n >>>= 7; if (n) y |= 0x80; this.u8(y); } while (n); this.ensure(b.length); b.copy(this.buf, this.pos); this.pos += b.length; }
  raw(b) { this.ensure(b.length); b.copy(this.buf, this.pos); this.pos += b.length; }
  bytes() { this.chunks.push(this.buf.subarray(0, this.pos)); return Buffer.concat(this.chunks); }
}

// ------------------------------------------------------------------ geometry
function nearOn(P, x, z) {
  let d = Infinity, s = 0, seg = 1, t0 = 0, acc = 0;
  for (let i = 1; i < P.length; i++) {
    const dx = P[i][0] - P[i - 1][0], dz = P[i][1] - P[i - 1][1], L2 = dx * dx + dz * dz, L = Math.sqrt(L2);
    const t = L2 > 0 ? Math.max(0, Math.min(1, ((x - P[i - 1][0]) * dx + (z - P[i - 1][1]) * dz) / L2)) : 0;
    const q = Math.hypot(x - P[i - 1][0] - dx * t, z - P[i - 1][1] - dz * t);
    if (q < d) { d = q; s = acc + L * t; seg = i; t0 = t; }
    acc += L;
  }
  return { d, s, seg, t: t0, L: acc };
}
const lenOf = P => { let L = 0; for (let i = 1; i < P.length; i++) L += Math.hypot(P[i][0] - P[i - 1][0], P[i][1] - P[i - 1][1]); return L; };
const smooth = t => { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); };
/// A profile's height at arc s, as CityMap.Edge.MeasuredYAt reads it.
function yAt(y, L, s) {
  const n = y.length, f = L > 1e-4 ? Math.max(0, Math.min(1, s / L)) * (n - 1) : 0, k = Math.min(n - 2, Math.floor(f));
  return k < 0 ? y[0] : y[k] + (y[k + 1] - y[k]) * (f - k);
}

export function graft(baseBuf, donorBuf, log = console.log) {
  const A = readFull(baseBuf), D = readFull(donorBuf);
  if (A.sections.BASE) throw new Error('the base already carries a ring (section BASE): graft onto the plain export');
  for (const t of Object.keys(A.sections)) if (t !== 'HEAD' && !CITY_SECTIONS.includes(t)) throw new Error('unknown section ' + t + ' in the base: teach graft_ring.mjs to carry it');
  if (!A.raw('META').equals(D.raw('META'))) throw new Error('base and donor disagree on META (credits or the uptown point)');
  const NA = A.nodes.length, EA = A.edges.length;
  const byWay = new Map();
  for (const e of A.edges) { let l = byWay.get(e.wayId); if (!l) byWay.set(e.wayId, l = []); l.push(e); }
  const ringIdx = [];
  for (const e of D.edges) if (!byWay.has(e.wayId)) ringIdx.push(e.index);
  const isRing = i => !byWay.has(D.edges[i].wayId);

  // ---- 1. the donor's nodes the ring uses: a base node, a cut on a base road, or new
  const nodeAt = new Int32Array(D.nodes.length).fill(-1);
  const nodes = A.nodes.map(n => ({ x: n.x, z: n.z, ctl: n.ctl }));
  const cuts = new Map();                         // base edge -> [{ s, seg, t, node }]
  const gained = new Set();                       // base nodes a ring street now meets
  const st = { ringEdges: ringIdx.length, atNode: 0, onRoad: 0, newNodes: 0, meetMax: 0, meet: [], ctlNew: 0 };
  const used = [];
  for (let n = 0; n < D.nodes.length; n++) if (D.nodeEdges[n].some(isRing)) used.push(n);
  const fresh = [];
  for (const n of used) {
    const base = D.nodeEdges[n].filter(i => !isRing(i));
    if (!base.length) { fresh.push(n); continue; }
    const { x, z } = D.nodes[n];
    let best = null;
    for (const w of new Set(base.map(i => D.edges[i].wayId))) for (const e of byWay.get(w)) {
      const q = nearOn(e.pts, x, z);
      if (!best || q.d < best.d - 1e-6) best = { ...q, e };
    }
    if (best.d > MEET_MAX_M) throw new Error(`donor node ${n} (${x.toFixed(1)}, ${z.toFixed(1)}) is ${best.d.toFixed(1)} m from the base road ${best.e.name || best.e.index}`);
    st.meet.push(best.d); st.meetMax = Math.max(st.meetMax, best.d);
    if (best.s < AT_NODE_M || best.s > best.L - AT_NODE_M || best.L < 3 * AT_NODE_M) {
      // the road's own node: the end nearer the donor's junction
      const m = best.s < best.L / 2 ? best.e.a : best.e.b;
      nodeAt[n] = m; gained.add(m); st.atNode++;
      // a control OSM tags at a node only a side street makes a junction
      if (!nodes[m].ctl && D.nodes[n].ctl) { nodes[m].ctl = D.nodes[n].ctl; st.ctlNew++; }
      continue;
    }
    let l = cuts.get(best.e.index); if (!l) cuts.set(best.e.index, l = []);
    const same = l.find(c => Math.abs(c.s - best.s) < AT_NODE_M);
    if (same) { nodeAt[n] = same.node; continue; }
    const P = best.e.pts, p = P[best.seg - 1], q = P[best.seg];
    const at = [f32(p[0] + (q[0] - p[0]) * best.t), f32(p[1] + (q[1] - p[1]) * best.t)];
    nodeAt[n] = nodes.length;
    nodes.push({ x: at[0], z: at[1], ctl: D.nodes[n].ctl });
    l.push({ s: best.s, seg: best.seg, t: best.t, node: nodeAt[n], at });
    st.onRoad++;
  }
  for (const n of fresh) { nodeAt[n] = nodes.length; nodes.push({ x: D.nodes[n].x, z: D.nodes[n].z, ctl: D.nodes[n].ctl }); st.newNodes++; }

  // ---- 2. the base's edges: cut where a side street meets them
  const names = A.names.slice(), nameAt = new Map(names.map((s, i) => [s, i]));
  const nameOf = s => { let i = nameAt.get(s); if (i === undefined) { i = names.length; names.push(s); nameAt.set(s, i); } return i; };
  const recOf = (src, a, b, pts, y) => ({ src, a, b, pts, y });
  const edges = A.edges.map(e => recOf(e, e.a, e.b, e.pts, e.rprf || null));
  const pieces = new Map();                       // base edge -> [{ edge, s0, len }] in order along it (cut edges only)
  const baseRows = [];
  for (const ei of [...cuts.keys()].sort((p, q) => p - q)) {
    const e = A.edges[ei], l = cuts.get(ei).sort((p, q) => p.s - q.s), P = e.pts, L = lenOf(P);
    const parts = [];
    let a = e.a, s0 = 0, from = 1, head = P[0];
    for (const c of [...l, null]) {
      const pts = [head];
      if (c) {
        for (let k = from; k < c.seg; k++) pts.push(P[k]);
        const last = pts[pts.length - 1];
        if (Math.hypot(c.at[0] - last[0], c.at[1] - last[1]) < 0.02 && pts.length > 1) pts.pop();
        pts.push(c.at); parts.push({ a, b: c.node, pts, s0, s1: c.s });
        a = c.node; s0 = c.s; head = c.at; from = c.seg;
        if (Math.hypot(P[from][0] - head[0], P[from][1] - head[1]) < 0.02 && from < P.length - 1) from++;
      } else { for (let k = from; k < P.length; k++) pts.push(P[k]); parts.push({ a, b: e.b, pts, s0, s1: L }); }
    }
    const row = [];
    parts.forEach((p, k) => {
      const len = lenOf(p.pts), n = Math.max(2, Math.ceil(len / RPRF_STEP) + 1);
      let y = null;
      if (e.rprf) {
        y = { y: new Float64Array(n), ground: new Uint8Array(n) };
        const m = e.rprf.y.length;
        for (let i = 0; i < n; i++) {
          const s = p.s0 + (p.s1 - p.s0) * i / (n - 1);
          y.y[i] = yAt(e.rprf.y, L, s);
          y.ground[i] = e.rprf.ground[Math.max(0, Math.min(m - 1, Math.round(s / L * (m - 1))))];
        }
      }
      const r = recOf(e, p.a, p.b, p.pts, y);
      let at = ei;
      if (k === 0) edges[ei] = r; else { at = edges.length; edges.push(r); baseRows.push({ edge: at, base: ei, s0: p.s0 }); }
      row.push({ edge: at, s0: p.s0, len });
    });
    pieces.set(ei, row);
  }
  const RING0 = edges.length;
  /// (base edge, s) -> (edge, s) on the grafted map
  const remap = (ei, s) => {
    const row = pieces.get(ei);
    if (!row) return { edge: ei, s };
    let k = row.length - 1; while (k > 0 && s < row[k].s0) k--;
    return { edge: row[k].edge, s: Math.max(0, Math.min(row[k].len, s - row[k].s0)) };
  };
  const pieceEnd = (ei, end) => { const row = pieces.get(ei); return !row ? ei : row[end === 0 ? 0 : row.length - 1].edge; };
  const allPieces = ei => { const row = pieces.get(ei); return row ? row.map(p => p.edge) : [ei]; };
  /// the base edge of a donor base-way edge near a point
  const baseNear = (di, x, z) => { let b = null; for (const e of byWay.get(D.edges[di].wayId)) { const q = nearOn(e.pts, x, z); if (!b || q.d < b.d) b = { ...q, e }; } return b; };

  // ---- 3. the ring's streets, drawn onto the base where they meet it
  const ringAt = new Map();
  const nodeY = new Float64Array(nodes.length).fill(NaN);
  for (let i = 0; i < RING0; i++) { const r = edges[i]; if (!r.y) continue; if (Number.isNaN(nodeY[r.a])) nodeY[r.a] = r.y.y[0]; if (Number.isNaN(nodeY[r.b])) nodeY[r.b] = r.y.y[r.y.y.length - 1]; }
  st.endMoveMax = 0; st.endLift = [];
  for (const di of ringIdx) {
    const e = D.edges[di], a = nodeAt[e.a], b = nodeAt[e.b];
    const na = nodes[a], nb = nodes[b], P = e.pts, m = P.length - 1;
    let L = lenOf(P);
    const da = [na.x - P[0][0], na.z - P[0][1]], db = [nb.x - P[m][0], nb.z - P[m][1]];
    st.endMoveMax = Math.max(st.endMoveMax, Math.hypot(...da), Math.hypot(...db));
    const ease = Math.min(EASE_M, L / 2);
    let acc = 0;
    let pts = P.map((p, i) => {
      if (i) acc += Math.hypot(P[i][0] - P[i - 1][0], P[i][1] - P[i - 1][1]);
      const wa = 1 - smooth(acc / ease), wb = 1 - smooth((L - acc) / ease);
      return [f32(p[0] + da[0] * wa + db[0] * wb), f32(p[1] + da[1] * wa + db[1] * wb)];
    });
    pts[0] = [na.x, na.z]; pts[m] = [nb.x, nb.z];
    let y = null;
    if (e.rprf) {
      // the heights meet the base's road; between ring streets the donor's own stand
      const Y = e.rprf.y, n = Y.length, ya = Number.isNaN(nodeY[a]) ? Y[0] : nodeY[a], yb = Number.isNaN(nodeY[b]) ? Y[n - 1] : nodeY[b];
      const la = ya - Y[0], lb = yb - Y[n - 1];
      if (a < NA || edges.length && !Number.isNaN(nodeY[a])) st.endLift.push(Math.abs(la)); if (!Number.isNaN(nodeY[b])) st.endLift.push(Math.abs(lb));
      const reach = Math.max(10, Math.min(L, 60, 12 + 25 * Math.max(Math.abs(la), Math.abs(lb))));
      const len = lenOf(pts), k = Math.max(2, Math.ceil(len / RPRF_STEP) + 1);
      y = { y: new Float64Array(k), ground: new Uint8Array(k) };
      for (let i = 0; i < k; i++) {
        const t = i / (k - 1), s = t * L, re = Math.min(reach, L);
        y.y[i] = yAt(Y, L, s) + la * (1 - smooth(s / re)) + lb * (1 - smooth((L - s) / re));
        y.ground[i] = e.rprf.ground[Math.max(0, Math.min(n - 1, Math.round(t * (n - 1))))];
      }
    }
    ringAt.set(di, edges.length);
    edges.push(recOf(e, a, b, pts, y));
  }
  // an edge of the donor, at a point near it -> the grafted map's
  const fromDonor = (di, x, z) => { if (ringAt.has(di)) return ringAt.get(di); const q = baseNear(di, x, z); return q ? remap(q.e.index, q.s).edge : -1; };

  // ---- 4. the waters: the base's, less the ponds a ring street now runs through or beside
  const wkey = w => `${w.kind}|${w.width}|${w.pts.length}|${w.pts[0]}|${w.pts[w.pts.length - 1]}`;
  const inD = new Set(D.waters.map(wkey));
  const wNew = new Int32Array(A.waters.length).fill(-1), wKeep = [];
  A.waters.forEach((w, i) => { if (inD.has(wkey(w))) { wNew[i] = wKeep.length; wKeep.push(i); } });
  st.pondsLeftOut = A.waters.length - wKeep.length;
  for (const i of A.waters.keys()) if (wNew[i] < 0 && !A.waters[i].lake) throw new Error('the donor lacks a creek the base has');
  const wByKey = new Map(wKeep.map((i, k) => [wkey(A.waters[i]), k]));

  // ---- 5. the sections
  const nIn = A.nodes.length;
  const sec = new Map();
  const put = (t, fill) => { const w = new Writer(); fill(w); sec.set(t, w.bytes()); };
  const ringRow = l => l.filter(r => ringAt.has(r.edge));
  const Lof = new Map();                          // LSET rows by edge record
  sec.set('META', A.raw('META'));
  put('NODE', w => { w.u32(nodes.length); for (const n of nodes) { w.f32(n.x); w.f32(n.z); w.u8(n.ctl); } });
  const nameIdx = edges.map(r => nameOf(r.src.name));
  const waterNames = wKeep.map(i => nameOf(A.waters[i].name));
  put('NAME', w => { w.u32(names.length); for (const s of names) w.str(s); });
  put('EDGE', w => {
    w.u32(edges.length);
    edges.forEach((r, i) => {
      const e = r.src;
      w.u32(r.a); w.u32(r.b); w.u32(nameIdx[i]); w.u8(e.rank); w.u8(e.flags); w.u8(e.lanes); w.i8(e.level);
      w.f32(e.exportWidth); w.f32(e.shlExport); w.f32(e.shrExport); w.u8(e.speed); w.u32(e.wayId);
      if (r.pts.length > 65535 || r.pts.length < 2) throw new Error(`edge ${i} has ${r.pts.length} points`);
      w.u16(r.pts.length);
    });
  });
  put('PNTS', w => { let n = 0; for (const r of edges) n += r.pts.length; w.u32(n); for (const r of edges) for (const p of r.pts) { w.f32(p[0]); w.f32(p[1]); } });
  put('WATR', w => {
    w.u32(wKeep.length);
    wKeep.forEach((i, k) => { const t = A.waters[i]; w.u32(waterNames[k]); w.f32(t.width); w.u8(t.kind); w.u32(t.pts.length); for (const p of t.pts) { w.f32(p[0]); w.f32(p[1]); } });
  });
  {
    // WBED row by row as stored (the first u16, then i16 steps)
    const raw = A.raw('WBED'), r = new Rd(raw, 0), n = r.u32(), rows = [];
    const hdr = raw.subarray(4, 12); r.p = 12;
    for (let i = 0; i < n; i++) { const p0 = r.p, m = r.u32(); r.p = p0 + 8 + 2 * m; rows.push(raw.subarray(p0, r.p)); }
    put('WBED', w => { w.u32(wKeep.length); w.raw(hdr); for (const i of wKeep) w.raw(rows[i]); });
  }
  put('XING', w => {
    const out = [];
    for (const c of A.crossings) { const at = ei => remap(ei, nearOn(A.edges[ei].pts, c.x, c.z).s).edge; out.push({ ...c, over: at(c.over), under: at(c.under) }); }
    for (const c of D.crossings) if (ringAt.has(c.over) || ringAt.has(c.under)) { const over = fromDonor(c.over, c.x, c.z), under = fromDonor(c.under, c.x, c.z); if (over >= 0 && under >= 0 && over !== under) out.push({ ...c, over, under }); }
    st.crossings = [A.crossings.length, out.length];
    w.u32(out.length); for (const c of out) { w.u32(c.over); w.u32(c.under); w.f32(c.x); w.f32(c.z); w.u8(c.forced ? 1 : 0); }
  });
  put('SPAN', w => {
    if (A.brst && A.brst.culvert.length) throw new Error('BRST names spans by index: teach graft_ring.mjs to carry them');
    const out = [];
    for (const s of A.wspans) {
      const row = pieces.get(s.edge);
      if (!row) { out.push(s); continue; }
      for (const p of row) { const a = Math.max(s.s0, p.s0), b = Math.min(s.s1, p.s0 + p.len); if (b - a > 0.5) out.push({ edge: p.edge, s0: a - p.s0, s1: b - p.s0 }); }
    }
    for (const s of ringRow(D.wspans)) out.push({ ...s, edge: ringAt.get(s.edge) });
    st.spans = [A.wspans.length, out.length];
    w.u32(out.length); for (const s of out) { w.u32(s.edge); w.f32(s.s0); w.f32(s.s1); }
  });
  put('ROUT', w => {
    w.u32(A.routes.length);
    for (const r of A.routes) {
      w.str(r.id); w.str(r.name); w.u8(r.loop ? 1 : 0); w.u8(r.oneway ? 1 : 0); w.f32(r.roadWidth); w.u8(r.speed); w.f32(r.lengthM); w.f32(r.startM); w.f32(r.finishM);
      const seq = r.edges.flatMap((ei, k) => { const l = allPieces(ei); return (r.dirs[k] < 0 ? [...l].reverse() : l).map(e => [e, r.dirs[k]]); });
      w.u32(seq.length); for (const [e, d] of seq) { w.u32(e); w.i8(d); }
    }
  });
  const ghash = graphHash(edges);
  put('GHSH', w => w.u32(ghash));
  sec.set('LANW', A.raw('LANW'));
  put('TAPR', w => {
    const out = A.tapr.map(t => ({ ...t, edge: pieceEnd(t.edge, t.end) })).concat(ringRow(D.tapr).map(t => ({ ...t, edge: ringAt.get(t.edge) })));
    w.u32(out.length); for (const t of out) { w.u32(t.edge); w.u8(t.end); w.u8(t.side); w.u8(t.src); w.u8(t.flags); w.f32(t.dw); w.f32(t.len); w.f32(t.room); w.f32(t.off); }
    const offs = A.offRows.flatMap(o => allPieces(o.edge).map(edge => ({ ...o, edge }))).concat(ringRow(D.offRows).map(o => ({ ...o, edge: ringAt.get(o.edge) }))).sort((p, q) => p.edge - q.edge);
    w.u32(offs.length); for (const o of offs) { w.u32(o.edge); w.f32(o.o0); w.f32(o.o1); w.f32(o.t0); w.f32(o.t1); }
  });
  put('PARA', w => {
    w.u32(A.para.items.length);
    for (const r of A.para.items) { const at = ei => remap(ei, nearOn(A.edges[ei].pts, r.x, r.z).s).edge; w.u32(at(r.e1)); w.u32(at(r.e2)); w.f32(r.x); w.f32(r.z); w.f32(r.deficit); w.f32(r.metres); w.u8(r.core); w.u8(r.route); }
    const mv = A.para.moved.flatMap(m => allPieces(m.edge).map(edge => ({ edge, u: m.u })));
    w.u32(mv.length); for (const m of mv) { w.u32(m.edge); w.f32(m.u); }
  });
  put('TAGN', w => {
    const out = A.tagn.map(t => ({ ...t, ...remap(t.edge, t.s) })).concat(ringRow(D.tagn).map(t => ({ ...t, edge: ringAt.get(t.edge) })));
    st.tagged = [A.tagn.length, out.length];
    w.u32(out.length); for (const t of out) { w.u32(t.lo); w.u32(t.hi); w.u32(t.way); w.u8(t.kind); w.f32(t.rawS); w.u32(t.edge); w.f32(t.s); }
  });
  put('SPLT', w => {
    const touch = (ei, node) => allPieces(ei).find(i => edges[i].a === node || edges[i].b === node);
    const out = [];
    for (const t of A.spltRows) { const u = touch(t.u, t.node), a = touch(t.a, t.node), b = touch(t.b, t.node); if (u === undefined || a === undefined || b === undefined) throw new Error('a split lost its road at node ' + t.node); out.push({ ...t, u, a, b }); }
    const n0 = out.length;
    for (const t of D.spltRows) if (ringAt.has(t.u) && ringAt.has(t.a) && ringAt.has(t.b)) out.push({ ...t, node: nodeAt[t.node], u: ringAt.get(t.u), a: ringAt.get(t.a), b: ringAt.get(t.b) });
    st.splits = [n0, out.length];
    w.u32(out.length); for (const t of out) { w.u32(t.node); w.u32(t.u); w.u32(t.a); w.u32(t.b); w.f32(t.offA); w.f32(t.offB); w.f32(t.rate); }
  });
  put('BRST', w => {
    const out = [];
    A.brst.structId.forEach((id, ei) => { if (id) for (const e of allPieces(ei)) out.push([e, id]); });
    D.brst.structId.forEach((id, di) => { if (id && ringAt.has(di)) out.push([ringAt.get(di), id]); });
    out.sort((p, q) => p[0] - q[0]);
    w.u32(out.length); for (const [e, id] of out) { w.u32(e); w.u32(id); }
    w.u32(0);
    w.u32(A.brst.overrides.length); for (const o of A.brst.overrides) { w.u32(o.wayA); w.u32(o.wayB); w.u8(o.force ? 1 : 0); }
  });
  put('CULV', w => {
    const out = [];
    for (const c of A.culv) { if (wNew[c.water] < 0) continue; out.push({ ...c, water: wNew[c.water], ...remap(c.edge, c.s) }); }
    for (const c of ringRow(D.culv)) { const k = wByKey.get(wkey(D.waters[c.water])); if (k === undefined) continue; out.push({ ...c, water: k, edge: ringAt.get(c.edge) }); }
    st.culverts = [A.culv.length, out.length];
    w.u32(out.length); for (const c of out) { w.u32(c.way); w.u32(c.water); w.f32(c.ws); w.u32(c.edge); w.f32(c.s); w.f32(c.half); w.f32(c.bed); }
  });
  put('LSET', w => { w.u32(edges.length); for (const r of edges) { const l = r.src.lset; w.u8(l.nF); w.u8(l.nB); w.u8(l.centre); w.u8(l.flags); w.u16(l.turnOnly); w.u8(l.sub); w.u8(l.bike); } });
  put('TURN', w => {
    const out = A.turnRows.filter(t => !gained.has(t.node)).concat(D.turnRows.filter(t => nodeAt[t.node] >= nIn && D.nodeEdges[t.node].every(isRing)).map(t => ({ ...t, node: nodeAt[t.node] })));
    st.turns = [A.turnRows.length, out.length];
    w.u32(out.length); for (const t of out) { w.u32(t.node); w.u8(t.kind); w.f32(t.r); }
  });
  sec.set('LOTS', A.raw('LOTS'));
  put('LENT', w => {
    const out = A.lentRows.map(t => ({ ...t, ...remap(t.edge, t.s) })).concat(ringRow(D.lentRows).map(t => ({ ...t, edge: ringAt.get(t.edge) })));
    st.lotEntrances = [A.lentRows.length, out.length];
    w.u32(out.length); for (const t of out) { w.u32(t.edge); w.f32(t.s); w.i8(t.side); w.f32(t.half); }
  });
  put('FRNT', w => {
    // the edge of the data: the ring moved it out. A base node keeps its mark unless a ring street
    // meets it now (then the donor's word for it); the ring's own nodes carry the donor's.
    const why = new Map();
    for (const f of A.frntRows) if (!gained.has(f.node)) why.set(f.node, f.why);
    for (const f of D.frntRows) if (nodeAt[f.node] >= 0) why.set(nodeAt[f.node], f.why);
    const out = [...why].sort((p, q) => p[0] - q[0]);
    st.frontier = [A.frntRows.length, out.length];
    w.u32(out.length); for (const [n, y] of out) { w.u32(n); w.u8(y); }
  });
  put('ADVS', w => { const out = []; edges.forEach((r, i) => { if (r.src.advisoryMph > 0) out.push([i, r.src.advisoryMph]); }); w.u32(out.length); for (const [e, m] of out) { w.u32(e); w.u8(m); } });
  if (A.sections.RPRF) put('RPRF', w => {
    const rows = []; edges.forEach((r, i) => { if (r.y) rows.push(i); });
    w.u32(rows.length);
    for (const i of rows) {
      const { y, ground } = edges[i].y, n = y.length;
      w.u32(i); w.u16(n);
      let prev = Math.round(y[0] * 100); w.i16(prev);
      for (let k = 1; k < n; k++) { const q = Math.round(y[k] * 100), d = q - prev; if (d >= -127 && d <= 127) w.i8(d); else { w.i8(-128); w.i16(d); } prev = q; }
      const runs = []; for (let k = 0; k < n; k++) { if (ground[k]) continue; let j = k; while (j + 1 < n && !ground[j + 1]) j++; runs.push([k, j]); k = j; }
      w.u8(runs.length); for (const [a, b] of runs) { w.u16(a); w.u16(b); }
    }
  });
  put('BASE', w => { w.u32(A.graphHash); w.u32(NA); w.u32(EA); w.u32(baseRows.length); for (const r of baseRows) { w.u32(r.edge); w.u32(r.base); w.f32(r.s0); } });

  // ---- 6. the file: the exporter's own layout
  const order = CITY_SECTIONS.filter(t => sec.has(t)).concat([...sec.keys()].filter(t => !CITY_SECTIONS.includes(t)));
  const headLen = 12 + 12 * order.length, head = Buffer.alloc(headLen), parts = [head];
  head.writeUInt32LE(0x43585350, 0); head.writeInt32LE(2, 4); head.writeUInt32LE(order.length, 8);
  let at = headLen;
  order.forEach((t, k) => {
    const body = sec.get(t), off = (at + 3) & ~3;
    if (off > at) parts.push(Buffer.alloc(off - at));
    head.write(t, 12 + 12 * k, 4, 'latin1'); head.writeUInt32LE(off, 16 + 12 * k); head.writeUInt32LE(body.length, 20 + 12 * k);
    parts.push(body); at = off + body.length;
  });
  const bytes = Buffer.concat(parts);
  const q = (l, p) => { const s = [...l].sort((a, b) => a - b); return s.length ? s[Math.min(s.length - 1, Math.floor(p * s.length))] : 0; };
  const km = (i0, i1) => { let L = 0; for (let i = i0; i < i1; i++) L += lenOf(edges[i].pts); return L / 1000; };
  log(`ring: ${st.ringEdges} streets' pieces (${km(RING0, edges.length).toFixed(0)} km) onto ${EA} edges / ${NA} nodes of graph ${hashHex(A.graphHash)}`);
  log(`  they meet the base at ${st.atNode} of its junctions and on ${st.onRoad} places between them (${cuts.size} roads cut, ${baseRows.length} pieces appended); ${st.newNodes} junctions and ends of their own`);
  log(`  meeting points moved onto the base's line: median ${q(st.meet, .5).toFixed(2)} m, 95 % under ${q(st.meet, .95).toFixed(2)} m, worst ${st.meetMax.toFixed(2)} m; heights: median ${q(st.endLift, .5).toFixed(2)} m, 95 % under ${q(st.endLift, .95).toFixed(2)} m, worst ${q(st.endLift, 1).toFixed(2)} m`);
  log(`  crossings ${st.crossings.join(' -> ')}, water spans ${st.spans.join(' -> ')}, creek pipes ${st.culverts.join(' -> ')}, control tags ${st.tagged.join(' -> ')} (${st.ctlNew} base junctions gain one), splits ${st.splits.join(' -> ')}, turning circles ${st.turns.join(' -> ')}, lot entrances ${st.lotEntrances.join(' -> ')}, data edge ${st.frontier.join(' -> ')}, ponds left out ${st.pondsLeftOut}`);
  log(`  graph ${edges.length} edges, ${nodes.length} nodes, hash ${hashHex(ghash)}; ${bytes.length} bytes (base ${baseBuf.length})`);
  return { bytes, A, D, edges, nodes, pieces, baseRows, ringAt, nodeAt, gained, RING0, remap, st, ghash };
}

// (a checkout reached through a folder link: node gives import.meta.url the real path)
if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) {
  const out = arg('--out'), check = ARGS.includes('--check');
  if (!out && !check) { console.error('graft_ring.mjs --out <dir> | --check [--against <dir>]   (--base, --donor: a file, a folder or git:<commit>)'); process.exit(2); }
  const G = graft(mapFile(arg('--base', BASE_DEFAULT)), mapFile(arg('--donor', DONOR_DEFAULT)));
  parseCity(G.bytes);   // it reads back, every section to its last byte
  const sha = createHash('sha256').update(G.bytes).digest('hex');
  if (out) {
    const dir = resolve(UNITY, out); mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, 'charlotte_city.bytes'), G.bytes);
    console.log(`wrote ${join(dir, 'charlotte_city.bytes')} sha256 ${sha.slice(0, 16)}`);
  }
  if (arg('--report')) writeFileSync(resolve(arg('--report')), JSON.stringify({ hash: hashHex(G.ghash), base: hashHex(G.A.graphHash), ring0: G.RING0, pieces: [...G.pieces], stats: { ...G.st, meet: undefined, endLift: undefined } }));
  if (check) {
    const f = join(resolve(UNITY, arg('--against', RES)), 'charlotte_city.bytes');
    const same = existsSync(f) && readFileSync(f).equals(G.bytes);
    console.log(same ? `GRAFT CHECK OK: ${f} is this graft, byte for byte` : `GRAFT CHECK FAILED: ${f} is not this graft`);
    if (!same) process.exitCode = 1;
  }
}

// align.mjs - a highway alignment for a mapped mountain road (ALIGN-1217).
//
// The owner, 2026-12-17: "mountain roads like Blowing Rock, Little Switzerland, etc, they have a lot of strange quick
// curves, presumably unrealistic and inaccurate." The stages were laid through every vertex of the OpenStreetMap line
// with a spline: a mapper's click a metre off the road, or one click where a bend needed six, becomes a quick corner
// (R 30-60 m for one or two stations) on a road that has none. Smoothing (plan_smooth.mjs) rounds such a corner; it
// does not take the bend away.
//
// A road engineer lays straights, circular arcs and transition curves. Curvature along such a line is made of straight
// pieces: zero on a tangent, constant on an arc, a ramp on a transition. So this solves for the line whose curvature
//   * changes as little as possible  (alpha x the sum of |change of curvature|: every wiggle costs, a true bend costs once)
//   * is made of straight pieces      (gamma x the sum of |change of slope of curvature|: ramps, not steps)
//   * never turns back for nothing    (delta x the sum of |curvature|: a bend's own total is fixed by its angle, so this
//                                      charges only the turn the other way, and leaves a true tangent between bends)
// while its pavement stays on the pavement the 1 m lidar ground shows (shelf() below: smooth across, whatever its bank)
// and the line stays close to its middle and, more loosely, to the map. Where none can be read (a junction, a town, a
// meadow, a bridge, a tunnel) the map line holds it, inside the map's own digitising noise.
//
// Every waypoint keeps its index: start, finish, bridges, crossings, sprint cuts stay on the same stretch of road.
//
//   import { alignLine, ALIGN_VERSION } from './align.mjs'
//   alignLine(mapWp, { loop, spacing, sampleXZ, paved, skip, opts }) -> { wp, report }
import { ribbon, tangents } from './bench.mjs';

export const ALIGN_VERSION = 1;
export const HOLD_START_M = { chimney: 180 };

const wrap = (i, n) => ((i % n) + n) % n;

/// Solve a symmetric positive definite banded system (half bandwidth B, rows stored as a[i*(B+1)+k] = A[i][i+k]).
function solveBanded(a, b, n, B) {
  const W = B + 1;
  for (let i = 0; i < n; i++) {
    const p = a[i * W];
    if (!(p > 0)) throw new Error('align: matrix not positive definite at ' + i);
    for (let k = 1; k <= B && i + k < n; k++) {
      const f = a[i * W + k] / p;
      if (f === 0) continue;
      for (let m = k; m <= B && i + m < n; m++) a[(i + k) * W + m - k] -= f * a[i * W + m];
      b[i + k] -= f * b[i];
    }
  }
  const x = new Float64Array(n);
  for (let i = n - 1; i >= 0; i--) {
    let s = b[i];
    for (let k = 1; k <= B && i + k < n; k++) s -= a[i * W + k] * x[i + k];
    x[i] = s / a[i * W];
  }
  return x;
}

/// Signed curvature at each waypoint (left +): turn angle over the mean of the two chords.
export function curvature(wp, loop) {
  const n = wp.length, k = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    if (!loop && (i === 0 || i === n - 1)) continue;
    const a = wp[wrap(i - 1, n)], p = wp[i], b = wp[wrap(i + 1, n)];
    const ux = p.x - a.x, uz = p.z - a.z, vx = b.x - p.x, vz = b.z - p.z;
    const L0 = Math.hypot(ux, uz), L1 = Math.hypot(vx, vz);
    k[i] = Math.atan2(ux * vz - uz * vx, ux * vx + uz * vz) / ((L0 + L1) / 2 || 1);
  }
  if (!loop && n > 2) { k[0] = k[1]; k[n - 1] = k[n - 2]; }
  return k;
}

/// Where the normal of waypoint i of `wp` meets polyline `line` (a line with the same indexing): signed offset, left +.
export function offsetTo(wp, line, loop, reach = 12) {
  const n = wp.length, { tx, tz } = tangents(wp, loop), out = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    let best = NaN, bd = 60;
    for (let o = -reach; o < reach; o++) {
      let j = i + o, k = j + 1;
      if (loop) { j = wrap(j, n); k = wrap(k, n); } else if (j < 0 || k >= n) continue;
      const ax = line[j].x - wp[i].x, az = line[j].z - wp[i].z, bx = line[k].x - wp[i].x, bz = line[k].z - wp[i].z;
      const sa = ax * tx[i] + az * tz[i], sb = bx * tx[i] + bz * tz[i];
      if ((sa > 0) === (sb > 0) && sa !== 0) continue;
      const t = Math.abs(sb - sa) < 1e-9 ? 0 : -sa / (sb - sa);
      const x = ax + (bx - ax) * t, z = az + (bz - az) * t, d = -x * tz[i] + z * tx[i];
      if (Math.abs(d) < bd) { bd = Math.abs(d); best = d; }
    }
    if (!Number.isFinite(best)) { const q = line[i]; best = -(q.x - wp[i].x) * tz[i] + (q.z - wp[i].z) * tx[i]; }
    out[i] = best;
  }
  return out;
}

/// The pavement beside every station of `wp`, as the offsets (left +) of its right and left edge; NaN where there is none.
/// NOT the level shelf (bench.mjs: ground flatter than 12 %): these roads bank 8-13 % in their bends, so there the shelf
/// rule drops the pavement and takes the level shoulder beside it, 2-5 m off (Blowing Rock 5,084 m). What a pavement is
/// in the 1 m ground is SMOOTH ACROSS: over its width the section is one plane, or two meeting at a crown, to a couple of
/// centimetres, whatever its bank. So a window of the paved width slides across the section, the crown model is fitted at
/// every quarter metre, and the offsets where it fits are the places the road's middle can be.
export function shelf(wp, loop, sampleXZ, { skip = () => false, paved = 6.4, reachM = 5 } = {}) {
  const rib = ribbon(wp, loop, sampleXZ, { halfM: 12, stepM: 0.25 }), { n, K, K0, stepM, H } = rib;
  const a = new Float64Array(n).fill(NaN), z = new Float64Array(n).fill(NaN), p = Math.max(2.2, paved / 2 - 0.25);
  const m = Math.floor(p / stepM), ts = []; for (let k = -m; k <= m; k += 2) ts.push(k);
  // an orthonormal basis of [1, right half, left half]: what is left of a section after it is how far from a road it is
  const cols = [ts.map(() => 1), ts.map(k => Math.min(0, k * stepM)), ts.map(k => Math.max(0, k * stepM))], Q = [];
  for (const c of cols) { const v = c.slice(); for (const q of Q) { let d = 0; for (let i = 0; i < v.length; i++) d += v[i] * q[i]; for (let i = 0; i < v.length; i++) v[i] -= d * q[i]; } const L = Math.hypot(...v); Q.push(v.map(x => x / L)); }
  const R = Math.round(reachM / stepM), W = 2 * R + 1, E = new Float64Array(n * W).fill(NaN);
  for (let i = 0; i < n; i++) {
    if (skip(i)) continue;
    for (let o = -R; o <= R; o++) {
      const c = i * K + K0 + o; let s2 = 0, q0 = 0, q1 = 0, q2 = 0, mean = 0;
      for (const k of ts) mean += H[c + k]; mean /= ts.length;
      for (let j = 0; j < ts.length; j++) { const h = H[c + ts[j]] - mean; s2 += h * h; q0 += h * Q[0][j]; q1 += h * Q[1][j]; q2 += h * Q[2][j]; }
      const sl = (H[c + m] - H[c]) / (m * stepM), sr = (H[c] - H[c - m]) / (m * stepM);
      if (!Number.isFinite(s2) || Math.abs(sl) > 0.18 || Math.abs(sr) > 0.18 || sl - sr > 0.09 || sr - sl > 0.13) continue;   // too steep, a gutter, a ridge
      E[i * W + o + R] = Math.sqrt(Math.max(0, s2 - q0 * q0 - q1 * q1 - q2 * q2) / Math.max(1, ts.length - 3));
    }
  }
  for (let i = 0; i < n; i++) {
    if (skip(i)) continue;
    // this section with its two neighbours: a car's width of one lidar speck is not a road
    const e = new Float64Array(W); let best = -1, bv = Infinity;
    for (let o = 0; o < W; o++) {
      let s = 0, c = 0; for (let d = -1; d <= 1; d++) { const j = loop ? wrap(i + d, n) : i + d; if (j < 0 || j >= n) continue; s += E[j * W + o]; c++; }
      e[o] = s / c; const v = e[o] + 0.0012 * Math.abs(o - R) * stepM; if (v < bv) { bv = v; best = o; }
    }
    if (best < 0 || !(e[best] < 0.03)) continue;
    const lim = Math.max(0.02, e[best] * 1.5 + 0.006); let lo = best, hi = best;
    while (lo > 0 && e[lo - 1] <= lim) lo--; while (hi < W - 1 && e[hi + 1] <= lim) hi++;
    if ((hi - lo) * stepM > 5 || lo === 0 || hi === W - 1) continue;                       // open level ground: a town, a meadow
    a[i] = (lo - R) * stepM - paved / 2; z[i] = (hi - R) * stepM + paved / 2;
  }
  // an edge that jumps away from its neighbours is a driveway, a pull-off or a ditch: dropped (median of +-4 stations)
  for (const e of [a, z]) {
    const keep = Float64Array.from(e);
    for (let i = 0; i < n; i++) {
      if (!Number.isFinite(keep[i])) continue;
      const v = [];
      for (let o = -4; o <= 4; o++) { const j = loop ? wrap(i + o, n) : i + o; if (j >= 0 && j < n && Number.isFinite(keep[j])) v.push(keep[j]); }
      v.sort((p, q) => p - q);
      if (v.length < 4 || Math.abs(keep[i] - v[v.length >> 1]) > 1.25) e[i] = NaN;
    }
  }
  return { a, z };
}

/// The line. opts: alpha, gamma (above), wMid / wMap (pull to the shelf's middle / the map, per m^2), wEdge (pavement off
/// the shelf), mapTube (how far from the map the line may go where there is no shelf, and beyond which the map pulls hard
/// everywhere), hold(i) -> extra pull to the map (a junction turn, the closing seam of two roads side by side).
export function alignLine(map, { loop = false, spacing = 4, sampleXZ, paved = 6.4, skip = () => false, hold = () => 0, mph = 35, alpha = 300, gamma = 1200, delta = 500,
  wMid = 2.5, wMap = 0.12, wMapAlone = 0.9, wEdge = 10, mapTube = 2.6, outer = 8, inner = 14, log = () => {} } = {}) {
  const n = map.length, sc = Math.max(0.4, Math.min(1.3, (mph / 35) ** 2));   // a 25 mph park road may turn quicker than a 45 mph highway
  alpha *= sc; gamma *= sc; delta *= sc;
  let wp = map.map(p => ({ x: p.x, z: p.z }));
  const M = loop ? Math.min(150, n) : 0, N = n + 2 * M, B = 4;
  let last = 0, sh = null;
  for (let it = 0; it < outer; it++) {
    const { tx, tz } = tangents(wp, loop);
    sh = shelf(wp, loop, sampleXZ, { skip, paved });
    const om = offsetTo(wp, map, loop), k0 = curvature(wp, loop);
    const h = new Float64Array(n);
    for (let i = 0; i < n; i++) {
      const p = wp[loop ? wrap(i - 1, n) : Math.max(0, i - 1)], q = wp[loop ? wrap(i + 1, n) : Math.min(n - 1, i + 1)];
      h[i] = Math.hypot(q.x - p.x, q.z - p.z) / (loop || (i > 0 && i < n - 1) ? 2 : 1);
    }
    let d = new Float64Array(N);
    const I = j => loop ? wrap(j - M, n) : j;
    for (let r = 0; r < inner; r++) {
      const A = new Float64Array(N * (B + 1)), b = new Float64Array(N);
      const add = (idx, c, c0, w) => {                    // w (sum c_j d_idx_j + c0)^2
        for (let p = 0; p < idx.length; p++) {
          if (c[p] === 0) continue;
          b[idx[p]] -= w * c[p] * c0;
          for (let q = 0; q < idx.length; q++) if (idx[q] >= idx[p]) A[idx[p] * (B + 1) + idx[q] - idx[p]] += w * c[p] * c[q];
        }
      };
      for (let j = 0; j < N; j++) {
        const i = I(j), di = d[j];
        A[j * (B + 1)] += 1e-4;
        const H = hold(i);
        const hasA = Number.isFinite(sh.a[i]), hasZ = Number.isFinite(sh.z[i]), both = hasA && hasZ;
        // the shelf's middle, trusted less the wider the shelf is than the pavement; a 1 m soft edge (Huber)
        if (both) {
          const slack = Math.max(0, (sh.z[i] - sh.a[i] - paved) / 2), t = (sh.a[i] + sh.z[i]) / 2, w = wMid / (1 + slack * slack * 0.5);
          add([j], [1], -t, w / Math.max(1, Math.abs(di - t)));
        }
        // the pavement on the shelf: each edge found pushes when the pavement would hang over it by more than 0.3 m
        if (!H) {
          if (hasA && di - paved / 2 < sh.a[i] - 0.3) add([j], [1], -(sh.a[i] - 0.3 + paved / 2), wEdge / (1 + Math.abs(di - paved / 2 - sh.a[i])));
          if (hasZ && di + paved / 2 > sh.z[i] + 0.3) add([j], [1], -(sh.z[i] + 0.3 - paved / 2), wEdge / (1 + Math.abs(di + paved / 2 - sh.z[i])));
        }
        // the map: a weak pull near it, a firm one past its own noise
        const e = Math.abs(di - om[i]), tube = both ? mapTube : mapTube * 0.6;
        add([j], [1], -om[i], (both ? wMap : wMapAlone) / Math.max(1, e) + H);
        if (e > tube) add([j], [1], -(om[i] + Math.sign(di - om[i]) * tube), 3);
      }
      // curvature with the offsets: k = k0 + d'' + k0^2 d. Rows: |k[j+1] - k[j]| and |k[j+1] - 2 k[j] + k[j-1]|.
      const row = j => { const i = I(j), hh = h[i] * h[i]; return [1 / hh, -2 / hh + k0[i] * k0[i], 1 / hh, k0[i]]; };
      const kAt = j => { const [p, q, s, c] = row(j); return p * d[j - 1] + q * d[j] + s * d[j + 1] + c; };
      const R = new Array(N), KV = new Float64Array(N);
      for (let j = 1; j < N - 1; j++) { R[j] = row(j); KV[j] = kAt(j); }
      for (let j = 1; j + 1 < N - 1; j++) {
        const P = R[j], Q = R[j + 1], v = KV[j + 1] - KV[j];
        add([j - 1, j, j + 1, j + 2], [-P[0], Q[0] - P[1], Q[1] - P[2], Q[2]], Q[3] - P[3], alpha * spacing / 4 / (Math.abs(v) + 2e-5));
      }
      for (let j = 1; j < N - 1; j++) add([j - 1, j, j + 1], [R[j][0], R[j][1], R[j][2]], R[j][3], delta / (Math.abs(KV[j]) + 2e-5));
      for (let j = 2; j + 2 < N; j++) {
        const P = R[j - 1], Q = R[j], S = R[j + 1], v = KV[j - 1] - 2 * KV[j] + KV[j + 1];
        add([j - 2, j - 1, j, j + 1, j + 2], [P[0], P[1] - 2 * Q[0], P[2] - 2 * Q[1] + S[0], S[1] - 2 * Q[2], S[2]], P[3] - 2 * Q[3] + S[3], gamma / (Math.abs(v) + 1e-5));
      }
      d = solveBanded(A, b, N, B);
    }
    last = 0;
    const step = it === 0 ? 0.8 : 1;
    wp = wp.map((p, i) => { const v = Math.max(-2.5, Math.min(2.5, d[i + M])) * step; last = Math.max(last, Math.abs(v)); return { x: p.x - tz[i] * v, z: p.z + tx[i] * v }; });
    log(`    pass ${it + 1}: largest move ${last.toFixed(2)} m`);
    if (last < 0.03) break;
  }
  // sideways moves only bunch or stretch the waypoints a little; lay them again at even steps between every 16th one so
  // each keeps its place along the road and the spacing stays even
  return { wp: evenOut(wp, loop), last };
}

/// Re-space inside windows, keeping the polyline: each waypoint moves ALONG the line to the mean place of its neighbours
/// (three passes), never across it (Catmull-Rom between the points it already has).
export function evenOut(wp, loop, passes = 12) {
  const n = wp.length;
  let s = new Float64Array(n + 1);
  for (let i = 0; i < n; i++) s[i + 1] = s[i] + Math.hypot(wp[(i + 1) % n].x - wp[i].x, wp[(i + 1) % n].z - wp[i].z);
  const total = loop ? s[n] : s[n - 1];
  let t = new Float64Array(n); for (let i = 0; i < n; i++) t[i] = s[i];
  for (let p = 0; p < passes; p++) {
    const u = Float64Array.from(t);
    for (let i = 0; i < n; i++) {
      if (!loop && (i === 0 || i === n - 1)) continue;
      const a = i > 0 ? u[i - 1] : u[n - 1] - total, b = i < n - 1 ? u[i + 1] : u[0] + total;
      t[i] = 0.5 * u[i] + 0.25 * (a + b);
    }
  }
  const at = v => {
    if (loop) v = ((v % total) + total) % total; else v = Math.max(0, Math.min(total, v));
    let lo = 0, hi = loop ? n : n - 1;
    while (hi - lo > 1) { const m = (lo + hi) >> 1; if (s[m] <= v) lo = m; else hi = m; }
    const f = (v - s[lo]) / Math.max(1e-9, s[lo + 1] - s[lo]);
    const P = k => wp[loop ? wrap(k, n) : Math.max(0, Math.min(n - 1, k))];
    const a = P(lo - 1), b = P(lo), c = P(lo + 1), e = P(lo + 2), f2 = f * f, f3 = f2 * f;
    const cr = (q0, q1, q2, q3) => 0.5 * (2 * q1 + (q2 - q0) * f + (2 * q0 - 5 * q1 + 4 * q2 - q3) * f2 + (3 * q1 - q0 - 3 * q2 + q3) * f3);
    return { x: cr(a.x, b.x, c.x, e.x), z: cr(a.z, b.z, c.z, e.z) };
  };
  return Array.from(t, at);
}

// ------------------------------------------------------------------ what the road really does
const gauss = (pts, sigma, loop) => {
  const n = pts.length, W = Math.ceil(sigma * 3), w = []; for (let o = -W; o <= W; o++) w.push(Math.exp(-o * o / (2 * sigma * sigma)));
  return pts.map((_, i) => {
    let sx = 0, sz = 0, sw = 0;
    const reach = loop ? W : Math.min(W, i, n - 1 - i);
    for (let o = -reach; o <= reach; o++) { const p = pts[loop ? wrap(i + o, n) : i + o]; const q = w[o + W] * (p.w ?? 1); sx += q * p.x; sz += q * p.z; sw += q; }
    return sw > 0 ? { x: sx / sw, z: sz / sw } : { x: pts[i].x, z: pts[i].z };
  });
};

/// The real road, independent of `wp`'s own shape: the shelf's middle as POINTS (an offset smoothed along the line would
/// keep the line's own wiggles), smoothed over 10 m; between shelf readings the map's points at a low weight.
export function realLine(wp, map, loop, sampleXZ, { skip = () => false, sigmaM = 10, spacing = 4, paved = 6.4 } = {}) {
  const n = wp.length, { tx, tz } = tangents(wp, loop), sh = shelf(wp, loop, sampleXZ, { skip, paved }), om = offsetTo(wp, map, loop);
  const conf = new Uint8Array(n);
  const pts = wp.map((p, i) => {
    const both = Number.isFinite(sh.a[i]) && Number.isFinite(sh.z[i]);
    conf[i] = both ? 1 : 0;
    const d = both ? (sh.a[i] + sh.z[i]) / 2 : om[i];
    return { x: p.x - tz[i] * d, z: p.z + tx[i] * d, w: both ? 1 : 0.12 };
  });
  return { line: gauss(pts, sigmaM / spacing, loop), conf, sh, om };
}

/// Heading along a line (unwrapped, radians, left +), at the chords' middles.
function headings(wp, loop) {
  const n = wp.length, m = loop ? n : n - 1, h = new Float64Array(m);
  let prev = 0;
  for (let i = 0; i < m; i++) {
    const a = wp[i], b = wp[(i + 1) % n]; let t = Math.atan2(b.z - a.z, b.x - a.x);
    if (i) { while (t - prev > Math.PI) t -= 2 * Math.PI; while (t - prev < -Math.PI) t += 2 * Math.PI; }
    h[i] = t; prev = t;
  }
  return h;
}

/// Reversals: places where the line turns one way by >= minDeg and then back by >= minDeg, the two swings together
/// inside `within` metres. [{ i (the turning place), a, b (where each swing has reached minDeg), dir }]
export function reversals(wp, loop, { minDeg = 1.5, within = 120, spacing = 4 } = {}) {
  const h = headings(wp, loop), m = h.length, lim = minDeg * Math.PI / 180, W = Math.round(within / spacing), out = [];
  const turn = loop ? (() => { let t = h[0] - h[m - 1]; while (t > Math.PI) t -= 2 * Math.PI; while (t < -Math.PI) t += 2 * Math.PI; return h[m - 1] + t - h[0]; })() : 0;
  const H = i => loop ? h[wrap(i, m)] + Math.floor(i / m) * turn : h[Math.max(0, Math.min(m - 1, i))];
  for (let i = loop ? 0 : 2; i < (loop ? m : m - 2); i++) {
    for (const dir of [1, -1]) {
      if (!(dir * H(i) > dir * H(i - 1)) || dir * H(i + 1) > dir * H(i)) continue;
      let a = null, b = null;
      for (let k = 1; k <= W; k++) { if (dir * H(i - k) > dir * H(i)) break; if (dir * (H(i) - H(i - k)) >= lim) { a = i - k; break; } }
      if (a === null) continue;
      for (let k = 1; k <= W; k++) { if (dir * H(i + k) > dir * H(i)) break; if (dir * (H(i) - H(i + k)) >= lim) { b = i + k; break; } }
      if (b === null || b - a > W) continue;
      out.push({ i, a, b, dir });
    }
  }
  return out;
}

/// A reversal is real when the real road turns the same way there and back by at least `share` of minDeg each way over
/// the same stretch (grown 24 m each way).
export function judge(revs, real, loop, { minDeg = 1.5, share = 0.5, spacing = 4, padM = 24 } = {}) {
  const h = headings(real, loop), m = h.length;
  const jump = loop ? (() => { let t = h[0] - h[m - 1]; while (t > Math.PI) t -= 2 * Math.PI; while (t < -Math.PI) t += 2 * Math.PI; return h[m - 1] + t - h[0]; })() : 0;
  const H = i => loop ? h[wrap(i, m)] + Math.floor(i / m) * jump : h[Math.max(0, Math.min(m - 1, i))];
  const pad = Math.round(padM / spacing), lim = share * minDeg * Math.PI / 180;
  return revs.map(r => {
    const a = r.a - pad, b = r.b + pad; let pk = -Infinity, at = r.i;
    for (let k = r.i - pad; k <= r.i + pad; k++) if (r.dir * H(k) > pk) { pk = r.dir * H(k); at = k; }
    let before = 0, after = 0;
    for (let k = a; k <= at; k++) before = Math.max(before, pk - r.dir * H(k));
    for (let k = at; k <= b; k++) after = Math.max(after, pk - r.dir * H(k));
    return { ...r, real: before >= lim && after >= lim, realBeforeDeg: before * 180 / Math.PI, realAfterDeg: after * 180 / Math.PI };
  });
}

/// Where the ground says nothing about the line, from the stage's own record: skip(i) on a bridge or in a tunnel;
/// hold(i) pulls to the map line at a junction turn (R under 20 m on a LOOP: fetch_loop's fillets, where the route leaves
/// one road for another) and wherever another stretch of the same route runs alongside at about the same height.
export function alignSetup(json, map, spacing = 4, holdStartM = 0) {
  const n = map.length, loop = !!json.loop, lap = n * spacing;
  const spans = [...(json.bridges || []), ...(json.tunnels || [])], sp = [];
  for (let k = 0; k + 1 < (json.bridges || []).length; k += 2) sp.push([json.bridges[k], json.bridges[k + 1]]);
  for (let k = 0; k + 1 < (json.tunnels || []).length; k += 2) sp.push([json.tunnels[k], json.tunnels[k + 1]]);
  const skip = i => sp.some(([a, b]) => { const s = i * spacing; return (s >= a - 12 && s <= b + 12) || (loop && s + lap >= a - 12 && s + lap <= b + 12); });
  const H = new Float64Array(n);
  if (loop) {
    const k = curvature(map, true);
    for (let i = 0; i < n; i++) if (Math.abs(k[i]) > 1 / 20) for (let o = -4; o <= 4; o++) H[wrap(i + o, n)] = Math.max(H[wrap(i + o, n)], 0.6);
  }
  // two stretches side by side (NC 226A beside the Parkway): the bake set their distance
  const cell = 30, grid = new Map(), key = (x, z) => Math.floor(x / cell) + ',' + Math.floor(z / cell);
  map.forEach((p, i) => { const q = key(p.x, p.z); if (!grid.has(q)) grid.set(q, []); grid.get(q).push(i); });
  const y = i => json.xyz[3 * i + 1];
  for (let i = 0; i < n; i++) {
    const cx = Math.floor(map[i].x / cell), cz = Math.floor(map[i].z / cell); let near = false;
    for (let a = -1; a <= 1 && !near; a++) for (let b = -1; b <= 1 && !near; b++) for (const j of grid.get((cx + a) + ',' + (cz + b)) || []) {
      const g = Math.abs(i - j); if (Math.min(g, loop ? n - g : g) < 30) continue;
      if (Math.hypot(map[i].x - map[j].x, map[i].z - map[j].z) < 24 && Math.abs(y(i) - y(j)) < 5) { near = true; break; }
    }
    if (near) H[i] = Math.max(H[i], 4);
  }
  // (Chimney Rock) the village, the river bridge and the gate stand by the map's line: the first stretch stays on it
  for (let i = 0; i * spacing < holdStartM + 60 && holdStartM > 0; i++) H[i] = Math.max(H[i], i * spacing < holdStartM ? 8 : 8 * (1 - (i * spacing - holdStartM) / 60));
  return { skip, hold: i => H[i] };
}

// ------------------------------------------------------------------ the profile
/// The same idea upright: the height along the road as grades and vertical curves (constant change of grade), close to the
/// lidar's own heights. A hump that is not in the ground by more than a few centimetres is not followed.
/// raw: heights every `spacing` m. w: 1 / m^2. Returns the fitted heights.
export function fitProfile(raw, { loop = false, spacing = 4, gamma = 15, delta = 9, weight = 1, iters = 30 } = {}) {
  const n = raw.length, M = loop ? Math.min(100, n) : 0, N = n + 2 * M, B = 3, I = j => loop ? wrap(j - M, n) : j, h2 = spacing * spacing;
  let d = new Float64Array(N); for (let j = 0; j < N; j++) d[j] = raw[I(j)];
  const base = d[0];
  for (let it = 0; it < iters; it++) {
    const A = new Float64Array(N * (B + 1)), b = new Float64Array(N);
    const add = (j0, c, w) => { for (let p = 0; p < c.length; p++) for (let q = p; q < c.length; q++) A[(j0 + p) * (B + 1) + q - p] += w * c[p] * c[q]; };
    for (let j = 0; j < N; j++) { const t = raw[I(j)] - base, w = weight / Math.max(1, Math.abs(d[j] - raw[I(j)]) / 0.15); A[j * (B + 1)] += w; b[j] += w * t; }
    for (let j = 1; j + 1 < N; j++) { const v = (d[j - 1] - 2 * d[j] + d[j + 1]) / h2; add(j - 1, [1 / h2, -2 / h2, 1 / h2], delta / (Math.abs(v) + 2e-5)); }
    for (let j = 1; j + 2 < N; j++) { const v = (-d[j - 1] + 3 * d[j] - 3 * d[j + 1] + d[j + 2]) / h2; add(j - 1, [-1 / h2, 3 / h2, -3 / h2, 1 / h2], gamma / (Math.abs(v) + 1e-5)); }
    const x = solveBanded(A, b, N, B); for (let j = 0; j < N; j++) d[j] = x[j] + base;
  }
  return Float64Array.from({ length: n }, (_, i) => d[i + M]);
}

/// Quick humps: the grade changes one way by `pct` and back by `pct` inside `within` metres.
export function humps(h, loop, { pct = 1.5, within = 60, spacing = 4 } = {}) {
  const n = h.length, m = loop ? n : n - 1, g = new Float64Array(m), W = Math.round(within / spacing), lim = pct / 100, out = [];
  for (let i = 0; i < m; i++) g[i] = (h[(i + 1) % n] - h[i]) / spacing;
  const G = i => g[loop ? wrap(i, m) : Math.max(0, Math.min(m - 1, i))];
  for (let i = 2; i < m - 2; i++) for (const dir of [1, -1]) {
    if (!(dir * G(i) > dir * G(i - 1)) || dir * G(i + 1) > dir * G(i)) continue;
    let a = null, b = null;
    for (let k = 1; k <= W; k++) { if (dir * G(i - k) > dir * G(i)) break; if (dir * (G(i) - G(i - k)) >= lim) { a = i - k; break; } }
    for (let k = 1; a !== null && k <= W; k++) { if (dir * G(i + k) > dir * G(i)) break; if (dir * (G(i) - G(i + k)) >= lim) { b = i + k; break; } }
    if (a !== null && b !== null && b - a <= W) out.push(i);
  }
  return out;
}

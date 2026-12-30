using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (GROUND 12-26, with PSX_CITY_LOTSTEP; PSX_CITY_LOTSTEP_SQUARES=1: as before) THE SLOPES IN FEW TRIANGLES. LotStep laid its slopes as squares of 0.2 m, two triangles each; where the streets
    /// run askew to the grid (all of Uptown) hardly any of them could be joined, and the cars' collision runs on the same faces (MEDIANS: 1,300 to 4,700 triangles a tile, 7 to 26 percent).
    /// Here the squares of one slope are one sheet, and a corner of it is taken away wherever what is left passes within 3/8 in of every corner taken before. The rim may only grow
    /// (it lies under the asphalt or the curb it meets), by 6 in at most, so nothing opens.
    /// </summary>
    public static partial class CityMeshes
    {
        static readonly bool LotStepSquares = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTSTEP_SQUARES") == "1"; public static readonly bool LotStepThinOn = !LotStepSquares;
        const float LtTolM = 0.010f, LtLawnTolM = 0.02f, LtRimM = 0.15f, LtFootM = 0.12f, LtLongM = 6f, LtThinM = 0.02f;
        public static int LotThinFrom, LotThinTo;

        /// <summary>One slope's sheet: corners (x, z plan, y height), triangles; hold: a corner that stays (it meets something else); foot: a corner of the lower rim, where the slope has run out and dips under its own asphalt (that rim may shrink too, by 5 in).</summary>
        sealed class LtSheet
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<bool> hold = new List<bool>(), foot = new List<bool>(); public readonly List<int> t = new List<int>(); public readonly Dictionary<int, int> at = new Dictionary<int, int>();
            public int Corner(int q, Vector3 p, bool keep, bool low) { if (at.TryGetValue(q, out int k)) { if (p.y > v[k].y) v[k] = new Vector3(v[k].x, p.y, v[k].z); if (keep) hold[k] = true; return k; } at[q] = k = v.Count; v.Add(p); hold.Add(keep); foot.Add(low); return k; }
            public void Tri(int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }
        }
        static float LtArea(Vector3 a, Vector3 b, Vector3 c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

        static void LtThin(LtSheet s, float tol)
        {
            int nv = s.v.Count, nt = s.t.Count / 3; var V = s.v; var T = s.t; LotThinFrom += nt; var of = new List<int>[nv]; for (int k = 0; k < nv; k++) of[k] = new List<int>(8); for (int k = 0; k < nt; k++) for (int c = 0; c < 3; c++) of[T[3 * k + c]].Add(k);
            var gone = new bool[nt]; var pts = new List<Vector3>[nt]; float sign = 0f; for (int k = 0; k < nt && sign == 0f; k++) sign = Mathf.Sign(LtArea(V[T[3 * k]], V[T[3 * k + 1]], V[T[3 * k + 2]]));
            var todo = new Queue<int>(); var inQ = new bool[nv]; for (int k = 0; k < nv; k++) if (!s.hold[k]) { todo.Enqueue(k); inQ[k] = true; }
            var past = new Dictionary<long, List<Vector2>>(); long E(int a, int b) => a < b ? (long)a * nv + b : (long)b * nv + a; var ran = new List<Vector2>();   // (the rim's corners taken away, by the edge that runs there now)
            var nb = new Dictionary<int, int>(); var bag = new List<Vector3>(); var nt3 = new List<(int a, int b, int c, int from)>(); var best3 = new List<(int a, int b, int c, int from)>();
            for (int guard = 40 * nv; todo.Count > 0 && guard > 0; guard--)
            {
                int k = todo.Dequeue(); inQ[k] = false; var L = of[k]; if (L.Count == 0) continue;
                nb.Clear(); foreach (int f in L) for (int c = 0; c < 3; c++) { int u = T[3 * f + c]; if (u != k) { nb.TryGetValue(u, out int m); nb[u] = m + 1; } }
                int p = -1, q = -1, rim = 0; bool odd = false; foreach (var kv in nb) { if (kv.Value > 2) odd = true; if (kv.Value == 1) { rim++; if (p < 0) p = kv.Key; else q = kv.Key; } } if (odd || rim != 0 && rim != 2) continue;
                if (rim == 2)
                {
                    // the rim may only grow: this corner lies on the sheet's side of the new edge, or on it, and near it
                    Vector2 P = new Vector2(V[p].x, V[p].z), Q = new Vector2(V[q].x, V[q].z), X = new Vector2(V[k].x, V[k].z); float l = (Q - P).magnitude; if (l < 1e-4f) continue; float off = Cross2(Q - P, X - P) / l; ran.Clear(); ran.Add(X); if (past.TryGetValue(E(p, k), out var r1)) ran.AddRange(r1); if (past.TryGetValue(E(k, q), out var r2)) ran.AddRange(r2);
                    bool far = false; foreach (var y in ran) { float al = Vector2.Dot(y - P, Q - P) / l; if (Mathf.Abs(Cross2(Q - P, y - P)) / l > (s.foot[k] ? LtFootM : LtRimM) || al < -0.02f || al > l + 0.02f) { far = true; break; } } if (far) continue;
                    if (!s.foot[k] && Mathf.Abs(off) > 0.002f) { float w = 0f; foreach (int f in L) w += Mathf.Abs(LtArea(V[T[3 * f]], V[T[3 * f + 1]], V[T[3 * f + 2]])); float fan = 0f; foreach (int f in L) { int a = T[3 * f], b = T[3 * f + 1], c = T[3 * f + 2]; if (a == k) { a = b; b = c; } else if (b == k) { b = a; a = c; } fan += LtArea(V[p], V[a], V[b]) * sign; } if (fan < w - 1e-5f) continue; }
                }
                bag.Clear(); bag.Add(V[k]); foreach (int f in L) if (pts[f] != null) bag.AddRange(pts[f]);
                float bestE = tol; int bestU = -1;
                foreach (var kv in nb)
                {
                    int u = kv.Key; if (rim == 2 && u != p && u != q) continue; nt3.Clear(); bool bad = false;
                    foreach (int f in L)
                    {
                        int a = T[3 * f], b = T[3 * f + 1], c = T[3 * f + 2]; if (a == u || b == u || c == u) continue; if (a == k) a = u; else if (b == k) b = u; else c = u;
                        float ar = LtArea(V[a], V[b], V[c]) * sign, lo = Mathf.Max((V[a] - V[b]).magnitude, Mathf.Max((V[b] - V[c]).magnitude, (V[c] - V[a]).magnitude)); if (lo > LtLongM || ar < LtThinM * lo) { bad = true; break; }
                        nt3.Add((a, b, c, f));
                    }
                    if (bad || nt3.Count == 0) continue; float most = 0f;
                    foreach (var x in bag) { float e = LtOff(V, nt3, x, rim == 2, s.foot[k], out _); if (e > most) most = e; if (most >= bestE) break; }
                    if (most >= bestE) continue; bestE = most; bestU = u; best3.Clear(); best3.AddRange(nt3);
                }
                if (bestU < 0) continue; if (rim == 2) { past.Remove(E(p, k)); past.Remove(E(k, q)); past[E(p, q)] = new List<Vector2>(ran); }
                foreach (int f in L) { gone[f] = true; for (int c = 0; c < 3; c++) { int u = T[3 * f + c]; if (u != k) of[u].Remove(f); } pts[f] = null; } L.Clear();
                foreach (var n in best3) { int f = n.from; gone[f] = false; T[3 * f] = n.a; T[3 * f + 1] = n.b; T[3 * f + 2] = n.c; of[n.a].Add(f); of[n.b].Add(f); of[n.c].Add(f); }
                foreach (var x in bag) { LtOff(V, best3, x, rim == 2, s.foot[k], out int f); if (f < 0) continue; if (pts[f] == null) pts[f] = new List<Vector3>(); pts[f].Add(x); }
                foreach (var kv in nb) if (!s.hold[kv.Key] && !inQ[kv.Key]) { inQ[kv.Key] = true; todo.Enqueue(kv.Key); }
            }
            int w2 = 0; for (int k = 0; k < nt; k++) if (!gone[k]) { T[w2++] = T[3 * k]; T[w2++] = T[3 * k + 1]; T[w2++] = T[3 * k + 2]; }
            T.RemoveRange(w2, T.Count - w2); LotThinTo += w2 / 3;
        }
        /// <summary>How far a point lies above or below the new triangles, and in which of them it is; on the rim one that lies in none counts by the nearest.</summary>
        static float LtOff(List<Vector3> V, List<(int a, int b, int c, int from)> L, Vector3 x, bool rim, bool foot, out int f)
        {
            f = -1; float least = float.MaxValue, y = 0f;
            foreach (var n in L)
            {
                Vector3 a = V[n.a], b = V[n.b], c = V[n.c]; float d = LtArea(a, b, c), w1 = ((x.x - a.x) * (c.z - a.z) - (x.z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (x.z - a.z) - (b.z - a.z) * (x.x - a.x)) / d, o = Mathf.Max(0f, Mathf.Max(-w1, Mathf.Max(-w2, w1 + w2 - 1f)));
                if (o < least) { least = o; f = n.from; y = a.y + w1 * (b.y - a.y) + w2 * (c.y - a.y); if (o <= 0f) break; }
            }
            if (foot && least > 0.002f) { f = -1; return 0f; }   // (past the foot's new rim)
            return least > (rim ? 0.02f : 0.002f) ? float.MaxValue : Mathf.Abs(x.y - y);
        }

        /// <summary>The steps of the grid along an edge that runs askew make a slope rough by up to 5/8 in: each corner onto the plane through those round it.</summary>
        static void LtSmooth(Dictionary<int, (float e, float top)> up, float[] H, short[] S, int N, short Grass)
        {
            var to = new List<(int q, float e)>();
            foreach (var kv in up)
            {
                int q = kv.Key; if (S[q] == Grass) continue; int n = 0; double sx = 0, sz = 0, sy = 0, xx = 0, zz = 0, xz = 0, xy = 0, zy = 0;
                for (int v = -2; v <= 2; v++) for (int u = -2; u <= 2; u++) { int a = q % N + u, b = q / N + v; if (a < 0 || b < 0 || a >= N || b >= N) continue; int p = b * N + a; if (S[p] != S[q] || !up.TryGetValue(p, out var x)) continue; double y = H[p] + x.e - (H[q] + kv.Value.e); n++; sx += u; sz += v; sy += y; xx += u * u; zz += v * v; xz += u * v; xy += u * y; zy += v * y; }
                if (n < 9) continue; double cx = sx / n, cz = sz / n, cy = sy / n, A = xx - n * cx * cx, B = zz - n * cz * cz, C = xz - n * cx * cz, D = xy - n * cx * cy, E = zy - n * cz * cy, det = A * B - C * C; if (det < 1.0) continue;
                double gx = (D * B - E * C) / det, gz = (A * E - C * D) / det; to.Add((q, Mathf.Max(0.003f, kv.Value.e + Mathf.Clamp((float)(cy - gx * cx - gz * cz), -0.012f, 0.012f))));
            }
            foreach (var x in to) up[x.q] = (x.e, up[x.q].top);
        }
    }
}

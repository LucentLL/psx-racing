using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (GROUND 12-26, PSX_CITY_THINSHEET=1; unset: nothing) THE FINISHED SHEETS IN FEWER TRIANGLES. Every pass before this one cuts the ground, the walks, the roads and the curbs at its own lines and leaves
    /// the corners behind, also in the middle of a flat piece. Here a corner goes away when what is left passes within 1/8 in of it and of every corner taken before, with the same texture (1/4 in),
    /// the same light (3 degrees) and the same material on every side. A corner two sheets share goes from both at once, along the line they share, so no crack opens between them. Corners on
    /// the tile's border, and those a wall, a bank or the water stands on, stay. Drawing and collision use the same thinned ground; the road's collision copy is thinned by itself.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool ThinSheetOn = System.Environment.GetEnvironmentVariable("PSX_CITY_THINSHEET") != "0";
        /// <summary>(12-28) The concrete solids thinned with the sheets; only with PSX_CITY_THINSTRUCT=1 beside PSX_CITY_THINSHEET=1; without it they stay, and every corner of the sheets on them.</summary>
        static readonly bool ThStructToo = System.Environment.GetEnvironmentVariable("PSX_CITY_THINSTRUCT") != "0";
        const float ThTolM = 0.003f, ThRimM = 0.0015f, ThUvM = 0.006f, ThLongM = 12f, ThLightDot = 0.9985f, ThTurnDot = 0.995f, ThSlim = 0.05f;
        public static int ThinFrom, ThinTo, ThinColFrom, ThinColTo;

        struct ThRec { public Vector3 p, n; public Vector2 u; }

        sealed class ThPool
        {
            public readonly List<Vector3> P = new List<Vector3>(); readonly Dictionary<(int, int, int), int> at = new Dictionary<(int, int, int), int>();
            public readonly List<int> wp = new List<int>(), wsrc = new List<int>(), wsheet = new List<int>(); readonly List<Vector3> wn = new List<Vector3>(); readonly List<Vector2> wu = new List<Vector2>(); readonly List<List<int>> ofP = new List<List<int>>();
            public readonly List<int> f = new List<int>(), fs = new List<int>(); public readonly List<bool> hold = new List<bool>(); public bool attr = true; public bool[] gone;

            static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x * 5000f), Mathf.RoundToInt(p.y * 5000f), Mathf.RoundToInt(p.z * 5000f));
            public int Pos(Vector3 p, bool add)
            {
                var k = Key(p); if (at.TryGetValue(k, out int i)) return i;
                for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) for (int c = -1; c <= 1; c++) if (at.TryGetValue((k.Item1 + a, k.Item2 + b, k.Item3 + c), out i) && (P[i] - p).sqrMagnitude < 4e-8f) return i;
                if (!add) return -1; at[k] = i = P.Count; P.Add(p); hold.Add(false); ofP.Add(new List<int>(4)); return i;
            }
            int Wedge(int sheet, Vector3 p, Vector3 n, Vector2 u, int src)
            {
                int i = Pos(p, true); foreach (int w in ofP[i]) if (wsheet[w] == sheet && (!attr || Vector3.Dot(wn[w], n) > ThLightDot && Mathf.Abs(wu[w].x - u.x) < 5e-4f && Mathf.Abs(wu[w].y - u.y) < 5e-4f)) return w;
                int k = wp.Count; wp.Add(i); wsrc.Add(src); wsheet.Add(sheet); wn.Add(n); wu.Add(u); ofP[i].Add(k); return k;
            }
            public void Add(int sheet, List<Vector3> v, List<Vector3> n, List<Vector2> u, List<int> t, bool keep)
            {
                for (int k = 0; k + 2 < t.Count; k += 3)
                {
                    int a = W(t[k]), b = W(t[k + 1]), c = W(t[k + 2]); if (keep) hold[wp[a]] = hold[wp[b]] = hold[wp[c]] = true;
                    if (wp[a] == wp[b] || wp[b] == wp[c] || wp[c] == wp[a]) continue; f.Add(a); f.Add(b); f.Add(c); fs.Add(sheet);
                }
                int W(int i) => Wedge(sheet, v[i], n != null ? n[i] : Vector3.up, u != null ? u[i] : Vector2.zero, i);
            }

            List<ThRec>[] rec; List<int>[] of; float[] rimErr;
            static Vector3 Cross(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a);
            static float Slim(Vector3 a, Vector3 b, Vector3 c, float area2) => area2 / Mathf.Max((b - a).sqrMagnitude, Mathf.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude));

            public void Thin(float tol)
            {
                int np = P.Count, nf = fs.Count; gone = new bool[nf]; rec = new List<ThRec>[nf]; of = new List<int>[np]; rimErr = new float[np]; for (int i = 0; i < np; i++) of[i] = new List<int>(8);
                for (int k = 0; k < nf; k++) for (int c = 0; c < 3; c++) of[wp[f[3 * k + c]]].Add(k);
                // what has to stay where it is besides the corners: a point in the middle of every triangle and every 5 ft along its edges (two flat pieces of the same corners can still lie apart between them)
                for (int k = 0; k < nf; k++)
                {
                    int A = f[3 * k], B = f[3 * k + 1], C = f[3 * k + 2]; var r = rec[k] = new List<ThRec>(4); Mix(r, A, B, C, 1f / 3f, 1f / 3f);
                    for (int c = 0; c < 3; c++) { int a = f[3 * k + c], b = f[3 * k + (c + 1) % 3]; int n = Mathf.Clamp(Mathf.CeilToInt((P[wp[a]] - P[wp[b]]).magnitude / 1.5f), 1, 8); for (int i = 1; i <= n; i++) if (n > 1 && i < n || n == 1) Mix(r, a, b, b, n == 1 ? 0.5f : i / (float)n, 0f); }
                }
                void Mix(List<ThRec> r, int a, int b, int c, float s, float t) => r.Add(new ThRec { p = P[wp[a]] * (1f - s - t) + P[wp[b]] * s + P[wp[c]] * t, n = (wn[a] * (1f - s - t) + wn[b] * s + wn[c] * t).normalized, u = wu[a] * (1f - s - t) + wu[b] * s + wu[c] * t });
                var todo = new Queue<int>(); var inQ = new bool[np]; for (int i = 0; i < np; i++) if (!hold[i] && of[i].Count > 1) { todo.Enqueue(i); inQ[i] = true; }
                var nb = new List<int>(); var cnt = new List<int>(); var ch = new List<int>(); var chf = new List<List<int>>(); var chr = new List<(int a, int b)>(); var chq = new List<int>(); var best = new List<int>(); var nn = new List<Vector3>(); var bag = new List<ThRec>(); var qn = new HashSet<int>();
                for (long guard = 30L * np; todo.Count > 0 && guard > 0; guard--)
                {
                    int p = todo.Dequeue(); inQ[p] = false; var L = of[p]; if (L.Count < 2) continue; Vector3 X = P[p];
                    // the pieces of the sheets that meet here, each with its own rim
                    ch.Clear(); chr.Clear(); foreach (int k in L) { int w = Own(k, p), i = ch.IndexOf(w); if (i < 0) { i = ch.Count; ch.Add(w); if (chf.Count <= i) chf.Add(new List<int>()); chf[i].Clear(); } chf[i].Add(k); }
                    bool ok = true; int ends = 0, e0 = -1, e1 = -1;
                    for (int i = 0; i < ch.Count && ok; i++)
                    {
                        nb.Clear(); cnt.Clear(); foreach (int k in chf[i]) for (int c = 0; c < 3; c++) { int u = wp[f[3 * k + c]]; if (u == p) continue; int j = nb.IndexOf(u); if (j < 0) { nb.Add(u); cnt.Add(1); } else cnt[j]++; }
                        int a = -1, b = -1, m = 0; for (int j = 0; j < nb.Count; j++) { if (cnt[j] > 2) ok = false; if (cnt[j] == 1) { m++; if (a < 0) a = nb[j]; else b = nb[j]; } } if (m != 0 && m != 2) ok = false; chr.Add((a, b));
                        if (m == 2) { if (ends == 0) { e0 = a; e1 = b; } else if (!(e0 == a && e1 == b || e0 == b && e1 == a)) ok = false; ends++; }   // (every rim here is one line, the same for all)
                    }
                    if (!ok) continue; float off = 0f;
                    if (ends > 0) { Vector3 d = P[e1] - P[e0]; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue; float s = Vector3.Dot(X - P[e0], d) / l2; off = (X - P[e0] - d * s).magnitude; if (s <= 0f || s >= 1f || off + rimErr[p] > ThRimM) continue; }
                    nb.Clear(); foreach (int k in L) for (int c = 0; c < 3; c++) { int u = wp[f[3 * k + c]]; if (u != p && !nb.Contains(u)) nb.Add(u); }
                    float oldSlim = 1f, oldLong = ThLongM; foreach (int k in L) { Vector3 a = V(k, 0), b = V(k, 1), c = V(k, 2); oldSlim = Mathf.Min(oldSlim, Slim(a, b, c, Cross(a, b, c).magnitude)); }
                    foreach (int u in nb) oldLong = Mathf.Max(oldLong, (P[u] - X).magnitude);
                    int bestQ = -1; float bestS = -1f;
                    foreach (int q in nb)
                    {
                        if (ends > 0 && q != e0 && q != e1) continue; if (!Fits(p, q, L, ch, chf, chq, nb, qn, tol, oldSlim, oldLong, out float sl) || sl <= bestS) continue; bestS = sl; bestQ = q; best.Clear(); best.AddRange(chq);
                    }
                    if (bestQ < 0) continue; int to = bestQ;
                    if (ends > 0) { float e = off + rimErr[p]; rimErr[e0] = Mathf.Max(rimErr[e0], e); rimErr[e1] = Mathf.Max(rimErr[e1], e); }
                    for (int i = 0; i < ch.Count; i++)
                    {
                        bag.Clear(); bag.Add(new ThRec { p = X, n = wn[ch[i]], u = wu[ch[i]] }); foreach (int k in chf[i]) if (rec[k] != null) { bag.AddRange(rec[k]); rec[k].Clear(); }
                        nn.Clear(); foreach (int k in chf[i]) { if (Has(k, to)) gone[k] = true; else { for (int c = 0; c < 3; c++) if (f[3 * k + c] == ch[i]) f[3 * k + c] = best[i]; of[to].Add(k); } }
                        foreach (var r in bag) { float d = float.MaxValue; int home = -1; foreach (int k in chf[i]) if (!gone[k]) { float o = Out(r.p, V(k, 0), V(k, 1), V(k, 2), out _, out _, out _); if (o < d) { d = o; home = k; } } if (home >= 0) (rec[home] ?? (rec[home] = new List<ThRec>())).Add(r); }
                    }
                    foreach (int k in L) if (gone[k]) for (int c = 0; c < 3; c++) { int u = wp[f[3 * k + c]]; if (u != p) of[u].Remove(k); }
                    L.Clear(); foreach (int u in nb) if (!hold[u] && !inQ[u]) { inQ[u] = true; todo.Enqueue(u); }
                }
            }
            Vector3 V(int k, int c) => P[wp[f[3 * k + c]]];
            int Own(int k, int p) => wp[f[3 * k]] == p ? f[3 * k] : wp[f[3 * k + 1]] == p ? f[3 * k + 1] : f[3 * k + 2];
            bool Has(int k, int p) => wp[f[3 * k]] == p || wp[f[3 * k + 1]] == p || wp[f[3 * k + 2]] == p;

            /// <summary>May the corner p go into its neighbor q? chq: for each piece of a sheet the corner it takes there.</summary>
            bool Fits(int p, int q, List<int> L, List<int> ch, List<List<int>> chf, List<int> chq, List<int> nb, HashSet<int> qn, float tol, float oldSlim, float oldLong, out float slim)
            {
                slim = 1f; chq.Clear(); int apex = 0;
                for (int i = 0; i < ch.Count; i++) { int w = -1; foreach (int k in chf[i]) if (Has(k, q)) { int x = Own(k, q); if (w >= 0 && w != x) return false; w = x; } if (w < 0) return false; chq.Add(w); }
                // no fold: what both meet are only the tips of the triangles they share
                qn.Clear(); foreach (int k in of[q]) for (int c = 0; c < 3; c++) qn.Add(wp[f[3 * k + c]]); int both = 0; foreach (int u in nb) if (u != q && qn.Contains(u)) { both++; foreach (int k in L) if (Has(k, q) && Has(k, u)) { apex++; break; } } if (both != apex) return false;
                Vector3 Q = P[q]; float lim = Mathf.Min(ThSlim, oldSlim);
                foreach (int k in L)
                {
                    if (Has(k, q)) continue; Vector3 a = V(k, 0), b = V(k, 1), c = V(k, 2), n0 = Cross(a, b, c); if (wp[f[3 * k]] == p) a = Q; else if (wp[f[3 * k + 1]] == p) b = Q; else c = Q; Vector3 n1 = Cross(a, b, c); float l0 = n0.magnitude, l1 = n1.magnitude;
                    if (l1 < 2e-5f || l0 > 2e-5f && Vector3.Dot(n0, n1) < ThTurnDot * l0 * l1) return false; float s = Slim(a, b, c, l1); if (s < lim) return false; slim = Mathf.Min(slim, s); if (Mathf.Max((a - b).magnitude, Mathf.Max((b - c).magnitude, (c - a).magnitude)) > oldLong) return false;
                }
                for (int i = 0; i < ch.Count; i++)
                {
                    if (!Covered(new ThRec { p = P[p], n = wn[ch[i]], u = wu[ch[i]] }, p, q, chq[i], chf[i], tol)) return false;
                    foreach (int k in chf[i]) if (rec[k] != null) foreach (var r in rec[k]) if (!Covered(r, p, q, chq[i], chf[i], tol)) return false;
                }
                return true;
            }
            bool Covered(ThRec r, int p, int q, int wq, List<int> F, float tol)
            {
                float d = float.MaxValue; int home = -1; float h1 = 0f, h2 = 0f, hy = 0f;
                foreach (int k in F) { if (Has(k, q)) continue; int A = f[3 * k], B = f[3 * k + 1], C = f[3 * k + 2]; if (wp[A] == p) A = wq; else if (wp[B] == p) B = wq; else C = wq; float o = Out(r.p, P[wp[A]], P[wp[B]], P[wp[C]], out float s, out float t, out float y); if (o < d) { d = o; home = k; h1 = s; h2 = t; hy = y; if (o <= 0f) break; } }
                if (home < 0 || d > 0.002f || Mathf.Abs(hy) > tol) return false; if (!attr) return true;
                {
                    int A = f[3 * home], B = f[3 * home + 1], C = f[3 * home + 2]; if (wp[A] == p) A = wq; else if (wp[B] == p) B = wq; else C = wq; Vector2 ua = wu[A], ub = wu[B] - ua, uc = wu[C] - ua, e = ua + ub * h1 + uc * h2 - r.u; Vector3 a = P[wp[A]], b = P[wp[B]] - a, c = P[wp[C]] - a;
                    float lb = Mathf.Max(b.magnitude, 1e-4f), lc = Mathf.Max(c.magnitude, 1e-4f), la = Mathf.Max((c - b).magnitude, 1e-4f), gx = Mathf.Max(Mathf.Abs(ub.x) / lb, Mathf.Max(Mathf.Abs(uc.x) / lc, Mathf.Abs(uc.x - ub.x) / la)), gy = Mathf.Max(Mathf.Abs(ub.y) / lb, Mathf.Max(Mathf.Abs(uc.y) / lc, Mathf.Abs(uc.y - ub.y) / la));
                    if (Mathf.Abs(e.x) > Mathf.Max(5e-4f, ThUvM * gx) || Mathf.Abs(e.y) > Mathf.Max(5e-4f, ThUvM * gy)) return false;
                    Vector3 n = wn[A] * (1f - h1 - h2) + wn[B] * h1 + wn[C] * h2; return Vector3.Dot(n, r.n) >= ThLightDot * n.magnitude;
                }
            }
            /// <summary>How far outside the triangle a point lies, in m along it (0: over it), its place in it, and its distance from the plane.</summary>
            static float Out(Vector3 x, Vector3 a, Vector3 b, Vector3 c, out float s, out float t, out float y)
            {
                Vector3 u = b - a, v = c - a, n = Vector3.Cross(u, v); float l2 = n.sqrMagnitude; if (l2 < 1e-14f) { s = t = y = 0f; return float.MaxValue; } Vector3 w = x - a; s = Vector3.Dot(Vector3.Cross(w, v), n) / l2; t = Vector3.Dot(Vector3.Cross(u, w), n) / l2; float l = Mathf.Sqrt(l2); y = Vector3.Dot(w, n) / l;
                float o = 0f; if (s < 0f) o = Mathf.Max(o, -s * l / v.magnitude); if (t < 0f) o = Mathf.Max(o, -t * l / u.magnitude); if (s + t > 1f) o = Mathf.Max(o, (s + t - 1f) * l / (c - b).magnitude); return o;
            }
        }

        /// <summary>The tile's ground, roads and curbs, finished with their light, thinned together; then the road's collision copy.</summary>
        static void ThinSheets(TileMeshes tm)
        {
            if (!ThinSheetOn || RecordTap) return; var ms = new List<Mesh>(); foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, ThStructToo ? tm.structure : null }) if (m != null) ms.Add(m);   // (the structure: aprons, island noses and their curbs hold the pavement's rim)
            if (ms.Count == 0) return;
            var pool = new ThPool(); var data = new List<(Mesh m, List<Vector3> v, List<Vector3> n, List<Vector2> u, int sheet0)>(); int sheet = 0;
            foreach (var m in ms)
            {
                var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); m.GetVertices(v); m.GetNormals(n); m.GetUVs(0, u); if (n.Count != v.Count) n = null; if (u.Count != v.Count) u = null; var col = m.colors32; data.Add((m, v, n, u, sheet));
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = new List<int>(); m.GetIndices(t, s); bool keep = false; if (col != null && col.Length == v.Count) foreach (int i in t) if (col[i].r != 255 || col[i].g != 255 || col[i].b != 255 || col[i].a != 255) { keep = true; break; }   // (a deck's floors carry their place in the colors)
                    pool.Add(sheet++, v, n, u, t, keep);
                }
            }
            ThHold(pool, tm, ThStructToo); int from = pool.fs.Count; pool.Thin(ThTolM); int to = 0;
            foreach (var d in data)
            {
                var v = d.v; var src = new List<int>(); var idx = new List<List<int>>(); int subs = d.m.subMeshCount; for (int s = 0; s < subs; s++) idx.Add(new List<int>()); var at = new Dictionary<int, int>();
                for (int k = 0; k < pool.fs.Count; k++) { int s = pool.fs[k] - d.sheet0; if (pool.gone[k] || s < 0 || s >= subs) continue; to++; for (int c = 0; c < 3; c++) { int w = pool.f[3 * k + c]; if (!at.TryGetValue(w, out int i)) { at[w] = i = src.Count; src.Add(pool.wsrc[w]); } idx[s].Add(i); } }
                ThWrite(d.m, src, idx);
            }
            ThinFrom += from; ThinTo += to; int cf = 0, ct = 0;
            if (tm.roadsCollider != null)
            {
                var m = tm.roadsCollider; var v = new List<Vector3>(); m.GetVertices(v); var one = new ThPool { attr = false }; var t = new List<int>(); for (int s = 0; s < m.subMeshCount; s++) { m.GetIndices(t, s); one.Add(0, v, null, null, t, false); }
                ThHold(one, tm); cf = one.fs.Count; one.Thin(ThTolM); var src = new List<int>(); var idx = new List<int>(); var at = new Dictionary<int, int>();
                for (int k = 0; k < one.fs.Count; k++) { if (one.gone[k]) continue; ct++; for (int c = 0; c < 3; c++) { int w = one.f[3 * k + c]; if (!at.TryGetValue(w, out int i)) { at[w] = i = src.Count; src.Add(one.wsrc[w]); } idx.Add(i); } }
                var nv = new List<Vector3>(); foreach (int i in src) nv.Add(v[i]); string name = m.name; var b = m.bounds; m.Clear(); m.name = name; m.indexFormat = nv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16; m.SetVertices(nv); m.SetTriangles(idx, 0, false); m.bounds = b; ThinColFrom += cf; ThinColTo += ct;
            }
            Debug.Log($"[ThinSheet] tile at ({tm.origin.x:0}, {tm.origin.z:0}): ground, roads and curbs {from} -> {to} triangles, the road's collision {cf} -> {ct}");
        }
        /// <summary>(12-28) The pavement of a painted tile, thinned BEFORE the paint is cut into it: every small triangle under a line made slivers on both sides of it (Sunset Road's rings: 19,468 triangles of pavement, 34,675 with
        /// the paint). The rims stay corner for corner: the ground, the curbs and the walks beside it are not touched yet.</summary>
        static void ThinRoadsFirst()
        {
            if (!ThinSheetOn || RecordTap) return; var pool = new ThPool(); int sheet = 0; var fixedS = new List<bool>();
            foreach (var sl in RoadAndStructureSlots)
            {
                var bk = buckets[(int)sl]; bool keep = sl == Slot.Concrete || sl == Slot.DeckFloor || bk.col != null; fixedS.Add(keep); if (bk.t.Count > 0) pool.Add(sheet, bk.v, null, bk.uv, bk.t, keep); sheet++;
            }
            int nf = pool.fs.Count; if (nf < 500) return; var use = new Dictionary<long, int>(3 * nf);
            for (int k = 0; k < nf; k++) for (int c = 0; c < 3; c++) { int i = pool.wp[pool.f[3 * k + c]], j = pool.wp[pool.f[3 * k + (c + 1) % 3]]; long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i; use[key] = use.TryGetValue(key, out int n) ? n + 1 : 1; }
            foreach (var kv in use) if (kv.Value != 2) { pool.hold[(int)(kv.Key >> 32)] = true; pool.hold[(int)(uint)kv.Key] = true; }
            for (int i = 0; i < pool.P.Count; i++) { var q = pool.P[i]; if (Mathf.Abs(q.x) < 0.002f || Mathf.Abs(q.x - TileSize) < 0.002f || Mathf.Abs(q.z) < 0.002f || Mathf.Abs(q.z - TileSize) < 0.002f) pool.hold[i] = true; }
            pool.Thin(ThTolM); int to = 0; for (int s = 0; s < fixedS.Count; s++) if (!fixedS[s]) buckets[(int)RoadAndStructureSlots[s]].t.Clear();
            for (int k = 0; k < nf; k++) { if (pool.gone[k]) continue; to++; int s = pool.fs[k]; if (fixedS[s]) continue; var t = buckets[(int)RoadAndStructureSlots[s]].t; for (int c = 0; c < 3; c++) t.Add(pool.wsrc[pool.f[3 * k + c]]); }
            Debug.Log($"[ThinSheet] before the paint: {nf} -> {to} triangles");
        }

        /// <summary>The corners that stay: on the tile's border, and where a wall, a bank, a rail or the water meets the sheets.</summary>
        static void ThHold(ThPool pool, TileMeshes tm, bool structIn = false)
        {
            for (int i = 0; i < pool.P.Count; i++) { var p = pool.P[i]; if (Mathf.Abs(p.x) < 0.002f || Mathf.Abs(p.x - TileSize) < 0.002f || Mathf.Abs(p.z) < 0.002f || Mathf.Abs(p.z - TileSize) < 0.002f) pool.hold[i] = true; }
            var v = new List<Vector3>(); foreach (var m in new[] { structIn ? null : tm.structure, tm.banks, tm.water, tm.barriers }) { if (m == null) continue; m.GetVertices(v); foreach (var p in v) { int i = pool.Pos(p, false); if (i >= 0) pool.hold[i] = true; } }
        }
        static void ThWrite(Mesh m, List<int> src, List<List<int>> idx)
        {
            int n = src.Count; var v = new List<Vector3>(); m.GetVertices(v); var nr = new List<Vector3>(); m.GetNormals(nr); var tg = new List<Vector4>(); m.GetTangents(tg); var c = m.colors32; var u0 = new List<Vector2>(); m.GetUVs(0, u0); var u1 = new List<Vector4>(); m.GetUVs(1, u1); int all = v.Count; string name = m.name; var b = m.bounds;
            List<T> Pick<T>(List<T> a) { var o = new List<T>(n); foreach (int i in src) o.Add(a[i]); return o; }
            m.Clear(); m.name = name; m.indexFormat = n > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16; m.SetVertices(Pick(v)); if (nr.Count == all) m.SetNormals(Pick(nr)); if (tg.Count == all) m.SetTangents(Pick(tg));
            if (c != null && c.Length == all) m.SetColors(Pick(new List<Color32>(c))); if (u0.Count == all) m.SetUVs(0, Pick(u0)); if (u1.Count == all) m.SetUVs(1, Pick(u1));
            m.subMeshCount = idx.Count; for (int s = 0; s < idx.Count; s++) m.SetTriangles(idx[s], s, false); m.bounds = b;
        }
    }
}

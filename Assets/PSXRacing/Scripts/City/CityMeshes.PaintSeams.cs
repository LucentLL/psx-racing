using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (GROUND 12-31, seen on Lawyers Road from the driver's seat: a row of dark dots across the lane) THE PAINT'S CUTS LEAVE NO SEAM.
    /// The plan's paint is cut out of the road triangle by triangle, and every cut line ran on to the triangle's border: there it ended ON the edge of a neighbor that knew nothing of it, and through such a joint single
    /// pixels of whatever lies behind shine through. Now (1) the pieces of one triangle that belong together and make up one convex shape are joined again, and (2) where a corner still lies on a neighbor's edge, the
    /// neighbor gets that corner too, so both share it. Corners closer than a millimeter become one.
    /// PSX_CITY_PAINTSEAM=1 (off: as before).
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool PaintSeamOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAINTSEAM") == "1";
        public static int PsJoined, PsAdded, PsGone; public static string PsRounds = "";
        static readonly HashSet<List<Vector3>> psUnder = new HashSet<List<Vector3>>();   // the plain copies a hand below a cut triangle: no part of the surface
        static readonly HashSet<long> psUnderTri = new HashSet<long>();   // slot << 40 | first index

        /// <summary>Pieces of one triangle (all in its plane) with the same picture on them, two at a time, wherever both together are convex again.</summary>
        static void PsJoin(List<(List<Vector3> p, float du)> l)
        {
            bool go = l.Count > 1;
            while (go)
            {
                go = false;
                for (int i = 0; i < l.Count && !go; i++) for (int j = i + 1; j < l.Count && !go; j++)
                {
                    if (l[i].du != l[j].du) continue; var a = l[i].p; var b = l[j].p; if (!PsTouch(a, b)) continue;
                    var h = PsHull(a, b); if (h == null) continue; float both = PpArea(a) + PpArea(b); if (PpArea(h) - both > 1e-5f + 1e-6f * both) { FreePoly(h); continue; }
                    FreePoly(a); FreePoly(b); l[i] = (h, l[i].du); l.RemoveAt(j); PsJoined++; go = true;
                }
            }
        }
        static bool PsTouch(List<Vector3> a, List<Vector3> b)
        {
            float ax0 = 1e9f, ax1 = -1e9f, az0 = 1e9f, az1 = -1e9f, bx0 = 1e9f, bx1 = -1e9f, bz0 = 1e9f, bz1 = -1e9f;
            foreach (var q in a) { ax0 = Mathf.Min(ax0, q.x); ax1 = Mathf.Max(ax1, q.x); az0 = Mathf.Min(az0, q.z); az1 = Mathf.Max(az1, q.z); }
            foreach (var q in b) { bx0 = Mathf.Min(bx0, q.x); bx1 = Mathf.Max(bx1, q.x); bz0 = Mathf.Min(bz0, q.z); bz1 = Mathf.Max(bz1, q.z); }
            return ax1 > bx0 - 0.001f && bx1 > ax0 - 0.001f && az1 > bz0 - 0.001f && bz1 > az0 - 0.001f;
        }
        /// <summary>The convex outline round two pieces, turning as they do; a corner less than 0.2 mm off the line of its neighbors is none.</summary>
        static List<Vector3> PsHull(List<Vector3> a, List<Vector3> b)
        {
            var q = NewPoly(); q.AddRange(a); q.AddRange(b); q.Sort((s, t) => s.x != t.x ? s.x.CompareTo(t.x) : s.z.CompareTo(t.z)); var h = NewPoly(); var o = q[0];
            double Off(Vector3 s, Vector3 t, Vector3 r) { double dx = r.x - s.x, dz = r.z - s.z, l = System.Math.Sqrt(dx * dx + dz * dz); return l < 1e-9 ? 0.0 : (((double)t.x - s.x) * dz - ((double)t.z - s.z) * dx) / l; }
            for (int pass = 0; pass < 2; pass++)
            {
                int k0 = h.Count;
                for (int i = 0; i < q.Count; i++) { var p = q[pass == 0 ? i : q.Count - 1 - i]; while (h.Count >= k0 + 2 && Off(h[h.Count - 2], h[h.Count - 1], p) < 0.0002) h.RemoveAt(h.Count - 1); h.Add(p); }
                h.RemoveAt(h.Count - 1);
            }
            FreePoly(q); if (h.Count < 3) { FreePoly(h); return null; }
            if (PpArea(h) < 0f) h.Reverse(); return h;
        }

        // Two surfaces that meet lie in two tiles as a rule, and a tile knows nothing of the other's cuts. So at the joint each runs on for 2 cm under the other (PsSkirts).
        static readonly List<(Vector2 a, Vector2 b)> psRows = new List<(Vector2, Vector2)>(); static int psRowN;   // the first so many are rows
        static Vector2 psO; static void PsRowsOf(Vector2 o, float x0, float x1, float z0, float z1)
        {
            psO = o; psRows.Clear(); psRowN = 0; if (olAll == null) return; bool Here(Vector2 a, Vector2 b) => Mathf.Max(a.x, b.x) > x0 - 12f && Mathf.Min(a.x, b.x) < x1 + 12f && Mathf.Max(a.y, b.y) > z0 - 12f && Mathf.Min(a.y, b.y) < z1 + 12f; var more = new List<(Vector2, Vector2)>();
            foreach (var x in olAll)
            {
                if (!OlTrc(x.b) || x.b.res.rowR == null) continue;
                for (int i = 0; i < x.b.res.rowR.Length; i++)
                {
                    Vector2 a = x.b.res.rowR[i] + x.b.origin, b = x.b.res.rowL[i] + x.b.origin; if (!Here(a, b)) continue; psRows.Add((a - o, b - o));
                    // the open pavement beside the row, between the two halves of the street, in the same line
                    var d = (b - a).normalized; float l = (b - a).magnitude; bool By(Vector2 p) { float t = Vector2.Dot(p - a, d); return t > -14f && t < l + 14f && Mathf.Abs((p.x - a.x) * d.y - (p.y - a.y) * d.x) < 1f; }
                    foreach (var m in x.mouths) if (By(m.a) && By(m.b)) more.Add((m.a - o, m.b - o));
                }
            }
            psRowN = psRows.Count; psRows.AddRange(more);
        }
        /// <summary>The road left between two surfaces, a few feet of it: every corner within 11 ft of both their ends.</summary>
        static bool PsBetween(Vector3 A, Vector3 B, Vector3 C)
        {
            int n = 0; for (int i = 0; i < psRowN; i++) { var r = psRows[i]; bool Near(Vector3 v) { var p = new Vector2(v.x, v.z); var d = r.b - r.a; float l = d.magnitude, t = Mathf.Clamp(Vector2.Dot(p - r.a, d) / Mathf.Max(l, 1e-3f), -12f, l + 12f); return (r.a + d / Mathf.Max(l, 1e-3f) * t - p).sqrMagnitude < 3.4f * 3.4f; } if (Near(A) && Near(B) && Near(C) && ++n >= 2) return true; }
            return false;
        }
        /// <summary>After the painted pieces lie in the buckets: no corner on a neighbor's edge that the neighbor does not have.</summary>
        static void PsShare() { PsRounds = ""; for (int round = 0; round < 8; round++) { int n = PsAdded, g = PsGone; PsShareOnce(round == 0); PsRounds += $" {PsAdded - n}/{PsGone - g}"; if (PsAdded == n) break; } PsSkirts(); PsDump(); }   // (a side that gets a corner makes new sides, and they can pass a corner as close by)
        /// <summary>A side on a joint that this tile leaves open runs on 2 cm beyond it, 4 mm lower: whatever corners the other tile has there, asphalt lies under the line.</summary>
        static void PsSkirts()
        {
            if (psRows.Count == 0) return; int made = 0; var ids = new Dictionary<Vector3, int>(); int Id(Vector3 v) { if (!ids.TryGetValue(v, out int i)) ids[v] = i = ids.Count; return i; } var sides = new HashSet<long>(); var todo = new List<(Bucket bk, int s, int t, int k)>();
            bool OnRow(Vector3 a, Vector3 b)
            {
                foreach (var r in psRows)
                {
                    var d = r.b - r.a; float l = d.magnitude; if (l < 0.1f) continue; d /= l; bool At(Vector3 v) { var w = new Vector2(v.x, v.z) - r.a; float t = Vector2.Dot(w, d); return t > -0.01f && t < l + 0.01f && Mathf.Abs(w.x * d.y - w.y * d.x) < 0.005f; }
                    if (At(a) && At(b)) return true;
                }
                return false;
            }
            foreach (var sl in RoadAndStructureSlots)
            {
                if (sl == Slot.Concrete || sl == Slot.DeckFloor || !RoadSlot((int)sl, out _, out _) || buckets[(int)sl].col != null) continue; var bk = buckets[(int)sl];
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    if (psUnderTri.Contains(((long)(int)sl << 40) | (long)t)) continue; Vector3 A = bk.v[bk.t[t]], B = bk.v[bk.t[t + 1]], D = bk.v[bk.t[t + 2]]; if (PsUp(A, B, D)) continue;
                    for (int k = 0; k < 3; k++) { Vector3 p = bk.v[bk.t[t + k]], q = bk.v[bk.t[t + (k + 1) % 3]]; sides.Add(((long)Id(p) << 32) | (uint)Id(q)); if ((p - q).sqrMagnitude > 1e-6f && OnRow(p, q)) todo.Add((bk, (int)sl, t, k)); }
                }
            }
            foreach (var (bk, s, t, k) in todo)
            {
                int ip = bk.t[t + k], iq = bk.t[t + (k + 1) % 3], ir = bk.t[t + (k + 2) % 3]; Vector3 p = bk.v[ip], q = bk.v[iq], far = bk.v[ir]; if (sides.Contains(((long)Id(q) << 32) | (uint)Id(p))) continue;
                float dx = q.x - p.x, dz = q.z - p.z, l = Mathf.Sqrt(dx * dx + dz * dz), h = (dx * (far.z - p.z) - dz * (far.x - p.x)) / l; if (Mathf.Abs(h) < 0.002f) continue; float g = 0.02f / Mathf.Abs(h), at = Mathf.Clamp01(((far.x - p.x) * dx + (far.z - p.z) * dz) / (l * l));
                Vector3 foot = p + (q - p) * at, o = (foot - far) * g; o.y -= 0.004f; Vector2 uo = (bk.uv[ip] + (bk.uv[iq] - bk.uv[ip]) * at - bk.uv[ir]) * g; if (!ppNew.TryGetValue(s, out var rec)) ppNew[s] = rec = (bk.v.Count, new List<PpNew>()); int bs = ppBase.TryGetValue(s, out int b0) ? b0 : 0; PpNew Src(int i) => i < rec.n0 ? new PpNew { a = bs + i, b = bs + i, c = bs + i, wa = 1f } : rec.add[i - rec.n0];
                int n = bk.v.Count; bk.v.Add(p + o); bk.uv.Add(bk.uv[ip] + uo); rec.add.Add(Src(ip)); bk.v.Add(q + o); bk.uv.Add(bk.uv[iq] + uo); rec.add.Add(Src(iq)); bk.t.Add(iq); bk.t.Add(ip); bk.t.Add(n); bk.t.Add(iq); bk.t.Add(n); bk.t.Add(n + 1); made++;
            }
            PsRounds += $"; {made} sides on a joint run on under the neighbor";
        }
        static void PsDump()
        {
            foreach (var t0 in (System.Environment.GetEnvironmentVariable("PSX_CITY_PSDUMP") ?? "").Split('/'))
            {
                var c = t0.Split(':'); if (c.Length < 2) continue; var q = new Vector2(float.Parse(c[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture)) - psO;
                foreach (var sl in RoadAndStructureSlots) { var bk = buckets[(int)sl]; for (int t = 0; t + 2 < bk.t.Count; t += 3) for (int k = 0; k < 3; k++)
                { Vector3 a = bk.v[bk.t[t + k]], b = bk.v[bk.t[t + (k + 1) % 3]], d = b - a; float l2 = d.x * d.x + d.z * d.z, f = l2 < 1e-9f ? 0f : Mathf.Clamp01(((q.x - a.x) * d.x + (q.y - a.z) * d.z) / l2); if (new Vector2(a.x + d.x * f - q.x, a.z + d.z * f - q.y).magnitude > 0.003f) continue;
                  string S(Vector3 v) => System.FormattableString.Invariant($"({(v.x - q.x) * 1000f:0.00} {v.y:0.0000} {(v.z - q.y) * 1000f:0.00})"); Debug.Log($"[PsDump] {t0} slot {(int)sl} t {t / 3} low {psUnderTri.Contains(((long)(int)sl << 40) | (long)t)} {S(bk.v[bk.t[t]])} {S(bk.v[bk.t[t + 1]])} {S(bk.v[bk.t[t + 2]])}"); break; } }
            }
        }
        // an upright side of a slab takes no part: its foot and head corners are nobody's seam, and each tile has its own (a corner it gave to the road's edge was missing in the neighbor tile's)
        static bool PsUp(Vector3 A, Vector3 B, Vector3 D) { var c = Vector3.Cross(B - A, D - A); float m = c.magnitude; return Mathf.Abs(c.y) < 0.3f * m && m > 0.0021f * Mathf.Max((B - A).magnitude, Mathf.Max((D - B).magnitude, (A - D).magnitude)); }
        static void PsShareOnce(bool drop)
        {
            const float Cell = 1.5f, Same = 0.002f, Side = 0.002f, High = 0.003f; var grid = new Dictionary<long, List<Vector3>>(); long Key(int x, int z) => ((long)x << 32) ^ (uint)z; int C(float v) => Mathf.FloorToInt(v / Cell);
            Vector3 Own(Vector3 p, bool add)
            {
                for (int x = C(p.x - Same); x <= C(p.x + Same); x++) for (int z = C(p.z - Same); z <= C(p.z + Same); z++)
                    if (grid.TryGetValue(Key(x, z), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < Same * Same) return q;
                if (add) { long k = Key(C(p.x), C(p.z)); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector3>(4); l.Add(p); } return p;
            }
            var slots = new List<int>(); foreach (var sl in RoadAndStructureSlots) if (sl != Slot.Concrete && sl != Slot.DeckFloor && RoadSlot((int)sl, out _, out _) && buckets[(int)sl].t.Count > 0 && buckets[(int)sl].col == null) slots.Add((int)sl);
            // a splinter under a millimeter wide goes: the corner in the middle of its long side comes into the neighbor's side instead (once: what the filling below makes fits its neighbors)
            if (drop) foreach (int s in slots)
            {
                var bk = buckets[s]; int w = 0; for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    int a = bk.t[t], b = bk.t[t + 1], c = bk.t[t + 2]; bool low = psUnderTri.Contains(((long)s << 40) | (long)t); if (low) psUnderTri.Remove(((long)s << 40) | (long)t);
                    if (!low)
                    {
                        Vector3 A = bk.v[a], B = bk.v[b], D = bk.v[c]; float l = Mathf.Max((B - A).magnitude, Mathf.Max((D - B).magnitude, (A - D).magnitude)); if (l < 0.002f || Vector3.Cross(B - A, D - A).magnitude < 0.0012f * l) { PsGone++; continue; }
                    }
                    if (low) psUnderTri.Add(((long)s << 40) | (long)w); bk.t[w] = a; bk.t[w + 1] = b; bk.t[w + 2] = c; w += 3;
                }
                bk.t.RemoveRange(w, bk.t.Count - w);
            }
            // the road's own corners first (two of them a hair apart become one), then the cuts' corners: they snap to them and to each other
            for (int pass = 0; pass < 3; pass++) foreach (int s in slots)
            {
                var bk = buckets[s]; int n0 = ppNew.TryGetValue(s, out var r) ? r.n0 : bk.v.Count; var done = new bool[bk.v.Count];
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    if (psUnderTri.Contains(((long)s << 40) | (long)t) || PsUp(bk.v[bk.t[t]], bk.v[bk.t[t + 1]], bk.v[bk.t[t + 2]]) != (pass == 2) || bk.t[t] == bk.t[t + 1] && bk.t[t] == bk.t[t + 2]) continue;   // (one that PsRowClean took out has no corner to give)
                    for (int k = 0; k < 3; k++) { int i = bk.t[t + k]; if (done[i] || pass < 2 && i < n0 != (pass == 0)) continue; done[i] = true; bk.v[i] = Own(bk.v[i], pass < 2); }
                }
            }
            // a side with a neighbor that has the very same side is closed: only an open one can pass a corner by
            var ids = new Dictionary<Vector3, int>(); int Id(Vector3 v) { if (!ids.TryGetValue(v, out int i)) ids[v] = i = ids.Count; return i; } var sides = new HashSet<long>();
            foreach (int s in slots) { var bk = buckets[s]; for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    if (psUnderTri.Contains(((long)s << 40) | (long)t)) continue; Vector3 A = bk.v[bk.t[t]], B = bk.v[bk.t[t + 1]], D = bk.v[bk.t[t + 2]];
                    if (PsUp(A, B, D)) continue;   // (an upright side of the slab closes nothing)
                    for (int k = 0; k < 3; k++) sides.Add(((long)Id(bk.v[bk.t[t + k]]) << 32) | (uint)Id(bk.v[bk.t[t + (k + 1) % 3]]));
                } }
            var on = new List<(float f, Vector3 p)>[3] { new List<(float, Vector3)>(), new List<(float, Vector3)>(), new List<(float, Vector3)>() }; var seen = new HashSet<long>(); var near = new Dictionary<Vector3, (int k, float side)>();
            foreach (int s in slots)
            {
                var bk = buckets[s]; if (!ppNew.TryGetValue(s, out var rec)) ppNew[s] = rec = (bk.v.Count, new List<PpNew>()); int bs = ppBase.TryGetValue(s, out int b0) ? b0 : 0; var nt = new List<int>(bk.t.Count + 64); int T = bk.t.Count; var low = new List<long>();
                for (int t = 0; t + 2 < T; t += 3)
                {
                    int a = bk.t[t], b = bk.t[t + 1], c = bk.t[t + 2]; if (psUnderTri.Remove(((long)s << 40) | (long)t)) { low.Add(((long)s << 40) | (long)nt.Count); nt.Add(a); nt.Add(b); nt.Add(c); continue; }
                    Vector3 A = bk.v[a], B = bk.v[b], D = bk.v[c]; if (A == B || B == D || A == D) { PsGone++; continue; } int n = 0;
                    float area = (B.x - A.x) * (D.z - A.z) - (D.x - A.x) * (B.z - A.z); if (Mathf.Abs(area) < 1e-7f || PsUp(A, B, D)) { nt.Add(a); nt.Add(b); nt.Add(c); continue; }   // (the slab's upright sides)
                    near.Clear(); for (int k = 0; k < 3; k++) on[k].Clear();
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 p = k == 0 ? A : k == 1 ? B : D, e = k == 0 ? B : k == 1 ? D : A, d = e - p; if (sides.Contains(((long)Id(e) << 32) | (uint)Id(p))) continue; float l = Mathf.Sqrt(d.x * d.x + d.z * d.z); if (l < 0.003f) continue; seen.Clear(); int m = Mathf.CeilToInt(l / Cell) + 1;
                        for (int q = 0; q <= m; q++)
                        {
                            Vector3 u = p + d * (q / (float)m); int cx = C(u.x), cz = C(u.z);
                            for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++)
                            {
                                if (!seen.Add(Key(x, z)) || !grid.TryGetValue(Key(x, z), out var g)) continue;
                                foreach (var w in g)
                                {
                                    if (w == A || w == B || w == D) continue; float f = ((w.x - p.x) * d.x + (w.z - p.z) * d.z) / (l * l); if (f * l < 0.0015f || (1f - f) * l < 0.0015f) continue;
                                    float side = Mathf.Abs((w.x - p.x) * d.z - (w.z - p.z) * d.x) / l; if (side > Side || Mathf.Abs(w.y - p.y - d.y * f) > High) continue;
                                    if (near.TryGetValue(w, out var h)) { if (h.side <= side) continue; on[h.k].RemoveAll(y => y.p.Equals(w)); }   // (in a narrow triangle a corner lies by two sides: the nearer one gets it)
                                    near[w] = (k, side); on[k].Add((f, w));
                                }
                            }
                        }
                        }
                    for (int k = 0; k < 3; k++) { if (on[k].Count > 1) on[k].Sort((x, y) => x.f.CompareTo(y.f)); n += on[k].Count; }
                    if (n == 0) { nt.Add(a); nt.Add(b); nt.Add(c); continue; }
                    PsAdded += n; PpNew Src(int i) => i < rec.n0 ? new PpNew { a = bs + i, b = bs + i, c = bs + i, wa = 1f } : rec.add[i - rec.n0]; bool own = a < rec.n0 && b < rec.n0 && c < rec.n0; PpNew ra = Src(a), rb = Src(b), rc = Src(c); Vector2 ua = bk.uv[a], ub = bk.uv[b], uc = bk.uv[c];
                    int New(Vector3 p)
                    {
                        PpBary(p, A, B, D, out float wa, out float wb, out float wc); bk.v.Add(p); bk.uv.Add(ua * wa + ub * wb + uc * wc);
                        rec.add.Add(own ? new PpNew { a = bs + a, b = bs + b, c = bs + c, wa = wa, wb = wb, wc = wc } : ra.a != rb.a || ra.b != rb.b || ra.c != rb.c || ra.a != rc.a || ra.b != rc.b || ra.c != rc.c ? (wa >= wb && wa >= wc ? ra : wb >= wc ? rb : rc) : new PpNew { a = ra.a, b = ra.b, c = ra.c, wa = ra.wa * wa + rb.wa * wb + rc.wa * wc, wb = ra.wb * wa + rb.wb * wb + rc.wb * wc, wc = ra.wc * wa + rb.wc * wb + rc.wc * wc });   // (corners out of different triangles: the shading of the nearest)
                        return bk.v.Count - 1;
                    }
                    var ring = new List<(int i, int side)>(n + 3); for (int k = 0; k < 3; k++) { ring.Add((k == 0 ? a : k == 1 ? b : c, -1)); foreach (var w in on[k]) ring.Add((New(w.p), k)); }
                    PsFill(bk, ring, nt, area > 0f);
                }
                bk.t.Clear(); bk.t.AddRange(nt); foreach (long k in low) psUnderTri.Add(k);
            }
        }
        /// <summary>A triangle with more corners along its sides, as triangles: always the ear that stays widest itself AND leaves the other corners farthest from its cut, so none ends up with three corners in a line.</summary>
        static void PsFill(Bucket bk, List<(int i, int side)> r, List<int> t, bool left)
        {
            float sg = left ? 1f : -1f;
            while (r.Count > 3)
            {
                int best = 0; float bw = float.MinValue; int m = r.Count;
                for (int k = 0; k < m; k++)
                {
                    int k0 = (k + m - 1) % m, k1 = (k + 1) % m; Vector3 p = bk.v[r[k0].i], q = bk.v[r[k].i], w = bk.v[r[k1].i]; float dx = w.x - p.x, dz = w.z - p.z, l = Mathf.Sqrt(dx * dx + dz * dz); if (l < 1e-5f) continue;
                    float lg = Mathf.Max(l, Mathf.Max((q - p).magnitude, (w - q).magnitude)), ar = sg * ((q.x - p.x) * dz - dx * (q.z - p.z)) * 1f, wide = ar / lg;   // (the ear's smallest height)
                    float far = float.MaxValue; for (int j = 0; j < m; j++) { if (j == k || j == k0 || j == k1) continue; Vector3 o = bk.v[r[j].i]; far = Mathf.Min(far, -sg * ((o.x - p.x) * dz - dx * (o.z - p.z)) / l); }
                    float v = Mathf.Min(wide, far); if (v > bw) { bw = v; best = k; }
                }
                t.Add(r[(best + m - 1) % m].i); t.Add(r[best].i); t.Add(r[(best + 1) % m].i); r.RemoveAt(best);
            }
            t.Add(r[0].i); t.Add(r[1].i); t.Add(r[2].i);
        }
    }
}

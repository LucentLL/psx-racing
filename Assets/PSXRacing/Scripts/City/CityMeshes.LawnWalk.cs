using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  NO LAWN OVER A SIDEWALK (GROUND-143, PSX_CITY_LAWNWALK = 1 / 0; the default: LawnWalkOn, below. It shapes baked tiles).
    //
    //  Two roads lay their roadsides by themselves. Where they meet at a small angle (a ramp's nose, a corner's return) the one's planting strip
    //  or verge lies a few centimetres to a hand's breadth over the other's sidewalk, and the walk breaks off in the grass. The walk is what one
    //  walks on: the lawn is taken off it, along the walk's own outline, and the cut gets its step of grass down to the walk. The same for a car
    //  park's curb, which the toe of the road's bank crossed (a curb in dashes): asked again when those curbs are laid.
    //  The land's own lattice is not touched (the finishing passes lower it under a walk).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool LawnWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LAWNWALK") is string lw0 && (lw0 == "1" || lw0 == "2");
        /// <summary>= 2: also the banks over car parks' curbs, laid later. Not good yet: it leaves notches in the bank and shows the curb's back (2075,3716; -5024,1045).</summary>
        public static bool LawnWalkCurbsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LAWNWALK") == "2";
        public static int lawnWalkCut; public static float lawnWalkM2; public static long lawnWalkTicks;
        const float LwCell = 4f, LwLowM = 0.002f, LwHighM = 0.40f; const int LwGrid = 80, LwPad = 8;
        static readonly List<(Vector3 a, Vector3 b, Vector3 c)> lwTri = new List<(Vector3, Vector3, Vector3)>(4096); static List<int>[] lwAt;
        static readonly List<List<Vector2>> lwPieces = new List<List<Vector2>>(16), lwNext = new List<List<Vector2>>(16);
        static readonly HashSet<int> lwSeen = new HashSet<int>();

        static float LwArea(List<Vector2> p) { float s = 0f; for (int i = 0, n = p.Count; i < n; i++) { var u = p[i]; var w = p[(i + 1) % n]; s += u.x * w.y - w.x * u.y; } return 0.5f * s; }
        static int LwC(float v) => Mathf.Clamp(Mathf.FloorToInt(v / LwCell) + LwPad, 0, LwGrid - 1);
        /// <summary>The part of a convex outline on one side of the line A to B (keep &gt; 0: left of it).</summary>
        static List<Vector2> LwHalf(List<Vector2> p, Vector2 A, Vector2 B, float keep)
        {
            var o = new List<Vector2>(p.Count + 2); Vector2 d = B - A; float L = d.magnitude; if (L < 1e-6f) return o; d /= L;
            for (int i = 0, n = p.Count; i < n; i++)
            {
                var u = p[i]; var w = p[(i + 1) % n]; float su = (d.x * (u.y - A.y) - d.y * (u.x - A.x)) * keep, sw = (d.x * (w.y - A.y) - d.y * (w.x - A.x)) * keep;
                if (su >= 0f) o.Add(u); if ((su > 1e-5f && sw < -1e-5f) || (su < -1e-5f && sw > 1e-5f)) o.Add(Vector2.Lerp(u, w, su / (su - sw)));
            }
            return o;
        }

        /// <summary>Does another piece of walk lie at this place, at this height?</summary>
        static bool LwOver(Vector2 p, int self, float y)
        {
            foreach (int id in lwAt[LwC(p.y) * LwGrid + LwC(p.x)])
            {
                if (id == self) continue; var W = lwTri[id]; float D = (W.b.x - W.a.x) * (W.c.z - W.a.z) - (W.c.x - W.a.x) * (W.b.z - W.a.z); if (Mathf.Abs(D) < 1e-7f) continue;
                float u = ((p.x - W.a.x) * (W.c.z - W.a.z) - (W.c.x - W.a.x) * (p.y - W.a.z)) / D, q = ((W.b.x - W.a.x) * (p.y - W.a.z) - (p.x - W.a.x) * (W.b.z - W.a.z)) / D;
                if (u >= 0f && q >= 0f && u + q <= 1f && Mathf.Abs(W.a.y + u * (W.b.y - W.a.y) + q * (W.c.y - W.a.y) - y) < 0.12f) return true;
            }
            return false;
        }

        static void LawnOffWalks()
        {
            var g = buckets[(int)Slot.Ground]; if (g == null) return; int t0 = groundBaseT[0] - groundBaseT[0] % 3; if (g.t.Count <= t0) return;
            lwTri.Clear(); if (lwAt == null) { lwAt = new List<int>[LwGrid * LwGrid]; for (int i = 0; i < lwAt.Length; i++) lwAt[i] = new List<int>(8); } foreach (var l in lwAt) l.Clear();
            foreach (var s in new[] { Slot.Sidewalk, Slot.WalkPaver })
            {
                var w = buckets[(int)s]; if (w == null) continue;
                for (int i = 0; i + 2 < w.t.Count; i += 3)
                {
                    Vector3 a = w.v[w.t[i]], b = w.v[w.t[i + 1]], c = w.v[w.t[i + 2]]; var n = Vector3.Cross(b - a, c - a); if (n.y < 0.0004f || n.y < 0.3f * n.magnitude) continue;   // a walk's or a curb's top and its rounded side, not its face
                    int id = lwTri.Count; lwTri.Add((a, b, c));
                    int x0 = LwC(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = LwC(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), z0 = LwC(Mathf.Min(a.z, Mathf.Min(b.z, c.z))), z1 = LwC(Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) lwAt[z * LwGrid + x].Add(id);
                }
            }
            if (lwTri.Count == 0) return; long c0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int tn = g.t.Count; var keep = new List<int>(tn); bool any = false;
            for (int i = t0; i + 2 < tn; i += 3)
            {
                int i0 = g.t[i], i1 = g.t[i + 1], i2 = g.t[i + 2]; Vector3 A = g.v[i0], B = g.v[i1], C = g.v[i2]; var N = Vector3.Cross(B - A, C - A); bool cut = false;
                if (N.y > 0.004f && N.y > 0.3f * N.magnitude)
                {
                    lwPieces.Clear(); lwPieces.Add(new List<Vector2> { new Vector2(A.x, A.z), new Vector2(B.x, B.z), new Vector2(C.x, C.z) }); float sg = LwArea(lwPieces[0]) > 0f ? 1f : -1f; lwSeen.Clear();
                    int x0 = LwC(Mathf.Min(A.x, Mathf.Min(B.x, C.x))), x1 = LwC(Mathf.Max(A.x, Mathf.Max(B.x, C.x))), z0 = LwC(Mathf.Min(A.z, Mathf.Min(B.z, C.z))), z1 = LwC(Mathf.Max(A.z, Mathf.Max(B.z, C.z)));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                        foreach (int id in lwAt[z * LwGrid + x])
                        {
                            if (!lwSeen.Add(id)) continue; var W = lwTri[id]; var nW = Vector3.Cross(W.b - W.a, W.c - W.a);
                            Vector2 wa = new Vector2(W.a.x, W.a.z), wb = new Vector2(W.b.x, W.b.z), wc = new Vector2(W.c.x, W.c.z); float sw = (wb.x - wa.x) * (wc.y - wa.y) - (wb.y - wa.y) * (wc.x - wa.x) > 0f ? 1f : -1f;
                            lwNext.Clear(); bool hit = false;
                            foreach (var P in lwPieces)
                            {
                                var q = P; List<Vector2> o0 = null, o1 = null, o2 = null;
                                o0 = LwHalf(q, wa, wb, -sw); q = LwHalf(q, wa, wb, sw); if (q.Count >= 3) { o1 = LwHalf(q, wb, wc, -sw); q = LwHalf(q, wb, wc, sw); } if (q.Count >= 3) { o2 = LwHalf(q, wc, wa, -sw); q = LwHalf(q, wc, wa, sw); }
                                float over = q.Count >= 3 ? Mathf.Abs(LwArea(q)) : 0f; bool take = false;
                                if (over > 0.0004f)
                                {
                                    var m = Vector2.zero; float up = -9f; foreach (var v in q) { m += v; up = Mathf.Max(up, LwUp(v)); } up = Mathf.Max(up, LwUp(m / q.Count)); take = up > LwLowM && up < LwHighM;
                                }
                                if (!take) { lwNext.Add(P); continue; }
                                hit = true; lawnWalkM2 += over; LwFace(P, sg, id, wa, wb, wc, -sw); LwFace(P, sg, id, wb, wc, wa, -sw); LwFace(P, sg, id, wc, wa, wb, -sw); if (o0 != null && Mathf.Abs(LwArea(o0)) > 0.0002f) lwNext.Add(o0); if (o1 != null && Mathf.Abs(LwArea(o1)) > 0.0002f) lwNext.Add(o1); if (o2 != null && Mathf.Abs(LwArea(o2)) > 0.0002f) lwNext.Add(o2);
                            }
                            if (hit) { cut = true; lwPieces.Clear(); lwPieces.AddRange(lwNext); }
                            // the step of grass from the cut down to the walk, along the part of the walk's side p to q that lies under the piece; none
                            // where the walk goes on past that side
                            void LwFace(List<Vector2> P, float turn, int self, Vector2 p, Vector2 q, Vector2 third, float outTurn)
                            {
                                float f0 = 0f, f1 = 1f; var d = q - p; float len = d.magnitude; if (len < 0.01f) return;
                                for (int i3 = 0, n3 = P.Count; i3 < n3; i3++)
                                {
                                    var u = P[i3]; var w2 = P[(i3 + 1) % n3]; var e2 = w2 - u; float l2 = e2.magnitude; if (l2 < 1e-5f) continue;
                                    float s0 = (e2.x * (p.y - u.y) - e2.y * (p.x - u.x)) / l2 * turn, s1 = (e2.x * (q.y - u.y) - e2.y * (q.x - u.x)) / l2 * turn;
                                    if (s0 < 0f && s1 < 0f) return; if (s0 < 0f) f0 = Mathf.Max(f0, s0 / (s0 - s1)); else if (s1 < 0f) f1 = Mathf.Min(f1, s0 / (s0 - s1));
                                }
                                if ((f1 - f0) * len < 0.01f) return; var o = new Vector2(d.y, -d.x) / len; if (Vector2.Dot(o, third - p) > 0f) o = -o; int k2 = Mathf.Max(1, Mathf.CeilToInt((f1 - f0) * len / 0.5f));
                                for (int k = 0; k < k2; k++)
                                {
                                    Vector2 a2 = p + d * Mathf.Lerp(f0, f1, (float)k / k2), b2 = p + d * Mathf.Lerp(f0, f1, (k + 1f) / k2), m2 = 0.5f * (a2 + b2) + o * 0.015f; float ha = LwUp(a2), hb = LwUp(b2); if (ha < 0.004f && hb < 0.004f) continue;
                                    if (LwOver(m2, self, W.a.y - (nW.x * (m2.x - W.a.x) + nW.z * (m2.y - W.a.z)) / nW.y)) continue;
                                    ha = Mathf.Max(0f, ha) + 0.01f; hb = Mathf.Max(0f, hb) + 0.01f; int v0 = g.v.Count; LwPut(a2, 0f, a2); LwPut(b2, 0f, b2); LwPut(b2, hb, b2 - o * hb); LwPut(a2, ha, a2 - o * ha);
                                    // seen from the walk's side
                                    bool flip = Vector3.Dot(Vector3.Cross(g.v[v0 + 1] - g.v[v0], g.v[v0 + 2] - g.v[v0]) + Vector3.Cross(g.v[v0 + 2] - g.v[v0], g.v[v0 + 3] - g.v[v0]), new Vector3(o.x, 0f, o.y)) > 0f;
                                    keep.Add(v0); keep.Add(v0 + (flip ? 2 : 1)); keep.Add(v0 + (flip ? 1 : 2)); keep.Add(v0); keep.Add(v0 + (flip ? 3 : 2)); keep.Add(v0 + (flip ? 2 : 3));
                                }
                            }
                            void LwPut(Vector2 v, float down, Vector2 at)
                            {
                                float D = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z), u = ((at.x - A.x) * (C.z - A.z) - (C.x - A.x) * (at.y - A.z)) / D, q = ((B.x - A.x) * (at.y - A.z) - (at.x - A.x) * (B.z - A.z)) / D, r = 1f - u - q;
                                g.v.Add(new Vector3(v.x, A.y - (N.x * (v.x - A.x) + N.z * (v.y - A.z)) / N.y - down, v.y)); g.uv.Add(r * g.uv[i0] + u * g.uv[i1] + q * g.uv[i2]);
                                if (g.col != null) g.col.Add(g.col[i0]); if (g.fac != null) g.fac.Add(g.fac[i0]);
                            }
                            // how far the lawn stands over the walk at a place
                            float LwUp(Vector2 v) => A.y - (N.x * (v.x - A.x) + N.z * (v.y - A.z)) / N.y - (W.a.y - (nW.x * (v.x - W.a.x) + nW.z * (v.y - W.a.z)) / nW.y);
                        }
                    if (cut)
                    {
                        lawnWalkCut++; any = true; float D = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z);
                        foreach (var P in lwPieces)
                        {
                            int v0 = g.v.Count;
                            foreach (var v in P)
                            {
                                float u = ((v.x - A.x) * (C.z - A.z) - (C.x - A.x) * (v.y - A.z)) / D, q = ((B.x - A.x) * (v.y - A.z) - (v.x - A.x) * (B.z - A.z)) / D, r = 1f - u - q;
                                g.v.Add(new Vector3(v.x, r * A.y + u * B.y + q * C.y, v.y)); g.uv.Add(r * g.uv[i0] + u * g.uv[i1] + q * g.uv[i2]);
                                if (g.col != null) g.col.Add(r >= u && r >= q ? g.col[i0] : u >= q ? g.col[i1] : g.col[i2]); if (g.fac != null) g.fac.Add(r * g.fac[i0] + u * g.fac[i1] + q * g.fac[i2]);
                            }
                            for (int k = 1; k + 1 < P.Count; k++) { keep.Add(v0); keep.Add(v0 + k); keep.Add(v0 + k + 1); }   // (the pieces run the way their triangle ran)
                        }
                    }
                }
                if (!cut) { keep.Add(i0); keep.Add(i1); keep.Add(i2); }
            }
            if (any) { g.t.RemoveRange(t0, tn - t0); g.t.AddRange(keep); }
            lwPieces.Clear(); lwNext.Clear(); lwSeen.Clear(); lwTri.Clear(); lawnWalkTicks += System.Diagnostics.Stopwatch.GetTimestamp() - c0;
        }
    }
}

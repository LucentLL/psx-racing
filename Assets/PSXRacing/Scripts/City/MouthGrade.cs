using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE MOUTH GRADE (DRIVES-1221 round 4, 2026-12-21): a driveway's or a
    //  parking lot's mouth as ONE surface, graded from the road's edge to the
    //  land.
    //
    //  What a car met at a mouth (every one, the game's own since 10-03 too):
    //  the verge starts an inch under the tarmac, the curb's lip stands 2 cm
    //  over it, the walk is 5 cm higher, its backing falls 1:4 to a lattice
    //  the road's corridor holds 10 cm under the tarmac - five surfaces, each
    //  laid by its own pass, lying over one another, with an edge between any
    //  two. A wheel is one ray: a 2.7 cm edge in one physics step is 0.4 g.
    //  Rounds 1-3 laid a ramp OVER them; its own first edge kicked harder.
    //
    //  Here nothing is laid over anything. At the end of a tile's build, in
    //  the rectangle of a mouth (from the road's DRAWN edge out to where the
    //  land is the land again, the mouth's width and a wing each side):
    //   1. every ground triangle is cut along the mouth's own grid;
    //   2. only what is on top is kept (the exact upper envelope: the hidden
    //      sheets under a walk or a verge go), each piece with its own
    //      material and texture, so concrete stays concrete and lawn lawn;
    //   3. every kept vertex moves onto the graded surface: a smooth curve
    //      from the road's edge height (level with the tarmac, no lip) to the
    //      land's own height and slope, fading in the wings and at the far
    //      end into what stands there.
    //  The pieces share their cut lines and the grade is linear in every grid
    //  triangle, so the sheet has no crack, no lip and no second surface.
    //
    //  Pure geometry on a triangle list in the tile's frame: no map, no
    //  buckets, no Unity objects - the same file runs in the offline harness
    //  on geometry dumped from real tiles (CityMeshes.MouthDump).
    // ======================================================================
    public sealed class MouthGrade
    {
        /// <summary>A triangle of the tile (tile frame). kind: 0 the lattice (ground, driveways, lots laid in it), 1 a strip
        /// laid over it (walk, curb, verge, backing), 2 render-only trim (a drawn curb), 3 the road (read, never changed).</summary>
        public struct Tri
        {
            public Vector3 a, b, c; public Vector2 ua, ub, uc; public int slot; public byte kind;
        }

        /// <summary>One mouth, in the tile's frame.</summary>
        public sealed class Mouth
        {
            /// <summary>The mouth's middle on the road's edge, the way out of the road, along the road (unit).</summary>
            public Vector2 F, n, t;
            /// <summary>Half the mouth's width; the walk's back beyond the road's edge (0: none).</summary>
            public float hw, walkBack;
            /// <summary>The road's edge by the line model: along / out / height, along increasing (what a tile that does not
            /// draw this piece of road reads).</summary>
            public float[] ea, ev, ey;
            /// <summary>The land (the lattice) at along / out.</summary>
            public Func<float, float, float> land;
            /// <summary>No deeper than this out of the road's edge (a building stands there).</summary>
            public float maxDepth = 16f;
            /// <summary>The mouth's rectangle crosses a tile's border (each tile grades its own triangles).</summary>
            public bool crossTile;
        }

        // ---- the numbers ----------------------------------------------------
        /// <summary>The flare: at the road's edge the mouth is graded whole this far past its own width each side, running
        /// back to the width over FlareRunM (a car turning in crosses the curb line 2 to 3 m before the mouth's middle);
        /// past it the grade fades out over FadeM into the curb, the walk and the lawn as they stand.</summary>
        public const float FlareM = 1.5f, FlareRunM = 3.0f, FadeM = 1.5f, WingM = FlareM + FadeM;
        /// <summary>The shortest grade, the longest, and the grade the fall to the land may add on the way.</summary>
        public const float MinDepthM = 3.5f, MaxDepthM = 14f, FallGrade = 0.07f;
        /// <summary>Past the walk's back the grade runs on this far (its bank to the land lies there).</summary>
        public const float PastWalkM = 2.2f;
        /// <summary>The last stretch, over which the grade fades into the land as it is.</summary>
        public const float EndFadeM = 0.9f;
        /// <summary>The first row lies this far under the road's own edge, a hair lower: no slot where the drawn edge bends.</summary>
        const double UnderM = 0.04, UnderDropM = 0.004;
        const double Eps = 0.0008, AreaMin = 2e-6;

        // ---- what it did (the harness and the suite read it) ------------------
        public int piecesIn, piecesOut, hidden, trimsDropped, gridJ, gridK; public float depth, halfW; public bool roadDrawn;
        public float maxCut, maxFill;   // the largest move of the top surface, down and up
        public string note = "";

        struct V { public double v, a, y, s, t; }
        sealed class Poly
        {
            public readonly List<V> p = new List<V>(8);
            public int slot; public byte kind; public bool flat;
            public double y0, gv, ga;   // the source triangle's plane: y = y0 + gv v + ga a
            public double v0, v1, a0, a1;
            public void Box()
            {
                v0 = a0 = double.MaxValue; v1 = a1 = double.MinValue;
                foreach (var q in p) { if (q.v < v0) v0 = q.v; if (q.v > v1) v1 = q.v; if (q.a < a0) a0 = q.a; if (q.a > a1) a1 = q.a; }
            }
            public Poly Like() => new Poly { slot = slot, kind = kind, flat = flat, y0 = y0, gv = gv, ga = ga };
        }

        double[] A, E, R; bool[] here;       // columns: along, the road's edge out there, its height, drawn by this tile
        double[] W;                          // rows: out from the road's edge
        double[,] H, K;                      // the graded height and its share at each grid point
        double Fx, Fz, nx, nz, tx, tz;

        V ToFrame(Vector3 w, Vector2 u) { double dx = w.x - Fx, dz = w.z - Fz; return new V { v = dx * nx + dz * nz, a = dx * tx + dz * tz, y = w.y, s = u.x, t = u.y }; }
        Vector3 ToTile(in V q) => new Vector3((float)(Fx + nx * q.v + tx * q.a), (float)q.y, (float)(Fz + nz * q.v + tz * q.a));

        static double Smooth(double x) { x = x < 0 ? 0 : x > 1 ? 1 : x; return x * x * (3 - 2 * x); }

        /// <summary>Grade one mouth: <paramref name="tris"/> in, <paramref name="into"/> out (what lies outside the mouth's
        /// rectangle unchanged). False (and nothing changed) where there is nothing to grade.</summary>
        public bool Grade(Mouth m, List<Tri> tris, List<Tri> into)
        {
            Fx = m.F.x; Fz = m.F.y; nx = m.n.x; nz = m.n.y; tx = m.t.x; tz = m.t.y;
            // the frame square: along is out turned a quarter, on the side the road's direction gave
            double cross = nx * tz - nz * tx; tx = cross >= 0 ? -nz : nz; tz = cross >= 0 ? nx : -nx;
            piecesIn = piecesOut = hidden = trimsDropped = 0; maxCut = maxFill = 0f; note = "";
            var flats = new List<Poly>(tris.Count);
            double wAll = m.hw + WingM;
            Columns(m, tris);
            if (A == null) { note = "no road edge"; return false; }
            Rows(m);
            GridHeights(m);
            gridJ = A.Length; gridK = W.Length; halfW = (float)wAll;

            // ---- cut every triangle: outside pieces go back as they are, inside pieces by grid triangle
            int J = A.Length - 1, KK = W.Length - 1;
            var cells = new List<Poly>[J * KK * 2];
            double aLo = A[0], aHi = A[J], vLo = double.MaxValue, vHi = double.MinValue;
            for (int j = 0; j <= J; j++) { vLo = Math.Min(vLo, E[j] + W[0]); vHi = Math.Max(vHi, E[j] + W[KK]); }
            var stack = new List<Poly>(16);
            foreach (var T in tris)
            {
                if (T.kind == 3) { into.Add(T); continue; }
                var P = new Poly { slot = T.slot, kind = T.kind };
                P.p.Add(ToFrame(T.a, T.ua)); P.p.Add(ToFrame(T.b, T.ub)); P.p.Add(ToFrame(T.c, T.uc)); P.Box();
                if (P.a1 <= aLo || P.a0 >= aHi || P.v1 <= vLo || P.v0 >= vHi) { into.Add(T); continue; }
                Plane(P);
                piecesIn++;
                bool any = false; stack.Clear();
                var outs = new List<Poly>(4);
                // the columns' outer lines
                var mid = P; Poly o1, i1;
                SplitA(mid, aLo, out o1, out i1); if (o1 != null) outs.Add(o1);
                if (i1 != null) { SplitA(i1, aHi, out i1, out o1); if (o1 != null) outs.Add(o1); }
                var rest = i1;
                for (int j = 0; j < J && rest != null; j++)
                {
                    SplitA(rest, A[j + 1], out var strip, out rest);
                    if (strip == null) continue;
                    SplitRow(strip, j, 0, out var before, out strip); if (before != null) outs.Add(before);
                    for (int k = 0; k < KK && strip != null; k++)
                    {
                        SplitRow(strip, j, k + 1, out var cell, out strip);
                        if (cell == null) continue;
                        // the diagonal (j, k) - (j + 1, k + 1)
                        SplitLine(cell, E[j] + W[k], A[j], E[j + 1] + W[k + 1], A[j + 1], out var lower, out var upper);
                        if (lower != null) { Put(cells, (j * KK + k) * 2, lower); any = true; }
                        if (upper != null) { Put(cells, (j * KK + k) * 2 + 1, upper); any = true; }
                    }
                    if (strip != null) outs.Add(strip);
                }
                if (!any) { into.Add(T); continue; }
                foreach (var q in outs) Emit(q, into);
            }

            // ---- each grid triangle: the upper envelope, moved onto the grade
            var top = new List<Poly>(16); var moved = new List<Poly>(32);
            for (int j = 0; j < J; j++)
                for (int k = 0; k < KK; k++)
                    for (int d = 0; d < 2; d++)
                    {
                        var list = cells[(j * KK + k) * 2 + d]; if (list == null) continue;
                        // the grid triangle's corners: (j,k) (j+1,k+1) and (j+1,k) [below the diagonal] or (j,k+1) [above]
                        int j2 = d == 0 ? j + 1 : j, k2 = d == 0 ? k : k + 1;
                        Lin(j, k, j + 1, k + 1, j2, k2, H, out double h0, out double hv, out double ha);
                        Lin(j, k, j + 1, k + 1, j2, k2, K, out double w0, out double wv, out double wa);
                        bool drawn = here[j] && here[j + 1];
                        moved.Clear();
                        for (int i = 0; i < list.Count; i++)
                        {
                            var P = list[i];
                            if (P.kind == 2 || !P.flat)
                            {
                                // a drawn curb, a steep face: faded into the grade; where the grade is whole there is none
                                Middle(P, out double cv, out double ca);
                                double w = Clamp01(w0 + wv * cv + wa * ca);
                                if (w > (P.kind == 2 ? 0.55 : 0.97)) { trimsDropped++; continue; }
                                Move(P, h0, hv, ha, w0, wv, wa, P.kind == 2 ? 0.02 : 0.0, false); Emit(P, into); continue;
                            }
                            Envelope(list, i, top);
                            if (top.Count == 0) { hidden++; continue; }
                            // a neighbour tile draws this piece of road and its walk: the land here lies under them, a hair down
                            double sink = P.kind == 0 && m.crossTile && !drawn ? 0.012 : 0.0;
                            foreach (var q in top) { Move(q, h0, hv, ha, w0, wv, wa, sink, true); moved.Add(q); }
                        }
                        if (!OneTriangle(moved, j, k, j2, k2, into)) foreach (var q in moved) Emit(q, into);
                    }
            return true;
        }

        /// <summary>The pieces that cover a grid triangle whole, lie in one plane and carry one texture without a jump (most of
        /// them do: the walk's spans, the lattice's triangles are cut by the same lines) as ONE triangle. False: as they are.</summary>
        bool OneTriangle(List<Poly> ps, int j, int k, int j2, int k2, List<Tri> into)
        {
            if (ps.Count == 0) return true;
            double v0 = E[j] + W[k], a0 = A[j], v1 = E[j + 1] + W[k + 1], a1 = A[j + 1], v2 = E[j2] + W[k2], a2 = A[j2];
            double d = (v1 - v0) * (a2 - a0) - (v2 - v0) * (a1 - a0); if (Math.Abs(d) < 1e-9) return false;
            double area = 0; Poly big = null; double bigA = 0;
            foreach (var p in ps) { double x = Math.Abs(Area(p.p)); area += x; if (x > bigA) { bigA = x; big = p; } if (p.slot != ps[0].slot || p.kind != ps[0].kind) return false; }
            if (Math.Abs(area - 0.5 * Math.Abs(d)) > 0.002 * Math.Abs(d) || big == null) return false;
            // height, u and v as linear functions of the biggest piece, tried on every corner of every piece
            Span<double> c = stackalloc double[9];
            if (!Fit(big, c)) return false;
            foreach (var p in ps)
                foreach (var q in p.p)
                {
                    if (Math.Abs(c[0] + c[1] * q.v + c[2] * q.a - q.y) > 0.002) return false;
                    if (Math.Abs(c[3] + c[4] * q.v + c[5] * q.a - q.s) > 0.01 || Math.Abs(c[6] + c[7] * q.v + c[8] * q.a - q.t) > 0.01) return false;
                }
            var P = big.Like(); bool turn = (d > 0) == (Area(big.p) > 0);   // the source's own winding
            void Add(double v, double a, Span<double> f) => P.p.Add(new V { v = v, a = a, y = f[0] + f[1] * v + f[2] * a, s = f[3] + f[4] * v + f[5] * a, t = f[6] + f[7] * v + f[8] * a });
            Add(v0, a0, c); if (turn) { Add(v1, a1, c); Add(v2, a2, c); } else { Add(v2, a2, c); Add(v1, a1, c); }
            Emit(P, into); return true;
        }

        /// <summary>y, s and t of a flat polygon as linear functions of (v, a), from its widest corner.</summary>
        static bool Fit(Poly P, Span<double> c)
        {
            var p = P.p; int n = p.Count, bi = 1; double best = 0;
            for (int i = 1; i + 1 < n; i++) { double x = Math.Abs((p[i].v - p[0].v) * (p[i + 1].a - p[0].a) - (p[i + 1].v - p[0].v) * (p[i].a - p[0].a)); if (x > best) { best = x; bi = i; } }
            if (best < 1e-6) return false;
            var a = p[0]; var b = p[bi]; var e = p[bi + 1]; double d = (b.v - a.v) * (e.a - a.a) - (e.v - a.v) * (b.a - a.a);
            void One(double f0, double f1, double f2, int o, Span<double> r) { r[o + 1] = ((f1 - f0) * (e.a - a.a) - (f2 - f0) * (b.a - a.a)) / d; r[o + 2] = ((b.v - a.v) * (f2 - f0) - (e.v - a.v) * (f1 - f0)) / d; r[o] = f0 - r[o + 1] * a.v - r[o + 2] * a.a; }
            One(a.y, b.y, e.y, 0, c); One(a.s, b.s, e.s, 3, c); One(a.t, b.t, e.t, 6, c); return true;
        }

        static void Put(List<Poly>[] cells, int i, Poly p) { (cells[i] ??= new List<Poly>(6)).Add(p); }
        static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        static void Middle(Poly P, out double v, out double a) { v = a = 0; foreach (var q in P.p) { v += q.v; a += q.a; } v /= P.p.Count; a /= P.p.Count; }

        void Move(Poly P, double h0, double hv, double ha, double w0, double wv, double wa, double sink, bool measure)
        {
            for (int i = 0; i < P.p.Count; i++)
            {
                var q = P.p[i];
                double w = Clamp01(w0 + wv * q.v + wa * q.a), h = h0 + hv * q.v + ha * q.a;
                double y = q.y + w * (h - sink - q.y);
                if (measure) { float dy = (float)(y - q.y); if (dy < maxCut) maxCut = dy; if (dy > maxFill) maxFill = dy; }
                q.y = y; P.p[i] = q;
            }
        }

        /// <summary>The linear function through three grid points.</summary>
        void Lin(int j0, int k0, int j1, int k1, int j2, int k2, double[,] F, out double c, out double cv, out double ca)
        {
            double v0 = E[j0] + W[k0], a0 = A[j0], v1 = E[j1] + W[k1], a1 = A[j1], v2 = E[j2] + W[k2], a2 = A[j2];
            double f0 = F[j0, k0], f1 = F[j1, k1], f2 = F[j2, k2];
            double d = (v1 - v0) * (a2 - a0) - (v2 - v0) * (a1 - a0);
            if (Math.Abs(d) < 1e-12) { c = f0; cv = ca = 0; return; }
            cv = ((f1 - f0) * (a2 - a0) - (f2 - f0) * (a1 - a0)) / d;
            ca = ((v1 - v0) * (f2 - f0) - (v2 - v0) * (f1 - f0)) / d;
            c = f0 - cv * v0 - ca * a0;
        }

        // ------------------------------------------------------------------
        //  The grid: columns along the road, each with the road's edge there
        // ------------------------------------------------------------------
        void Columns(Mouth m, List<Tri> tris)
        {
            A = null;
            double hw = m.hw, wAll = hw + WingM;
            var c = new List<double> { -wAll, -hw - FlareM - 0.5 * FadeM, -hw - FlareM, -hw - 0.5 * FlareM, -hw, hw, hw + 0.5 * FlareM, hw + FlareM, hw + FlareM + 0.5 * FadeM, wAll };
            // the mouth itself: a column every 3 m, every 1.2 m where the road's edge bends
            double bend = 0; for (int i = 1; m.ea != null && i + 1 < m.ea.Length; i++) { double x = m.ev[i - 1] + m.ev[i + 1] - 2 * m.ev[i]; bend = Math.Max(bend, Math.Abs(x)); }
            double pitch = bend > 0.0012 ? 1.2 : 3.0;
            int n = Math.Max(1, (int)Math.Ceiling(2 * hw / pitch - 1e-6));
            for (int i = 1; i < n; i++) c.Add(-hw + 2 * hw * i / n);
            c.Sort();
            int J = c.Count; A = c.ToArray(); E = new double[J]; R = new double[J]; here = new bool[J];
            roadDrawn = true;
            var seg = new List<(double v0, double v1, double y0, double y1)>(64);
            var road = new List<Poly>(64);
            foreach (var T in tris)
            {
                if (T.kind != 3) continue;
                var P = new Poly { slot = T.slot, kind = 3 };
                P.p.Add(ToFrame(T.a, T.ua)); P.p.Add(ToFrame(T.b, T.ub)); P.p.Add(ToFrame(T.c, T.uc)); P.Box();
                if (P.a1 < -wAll - 0.1 || P.a0 > wAll + 0.1 || P.v1 < -3.5 || P.v0 > 3.5) continue;
                Plane(P); if (P.flat) road.Add(P);
            }
            for (int j = 0; j < J; j++)
            {
                ModelEdge(m, A[j], out double mv, out double my);
                E[j] = mv; R[j] = my; here[j] = false;
                // the road this tile draws: along the column, from inside the road out while the pavement goes on
                double a = A[j]; seg.Clear();
                foreach (var P in road)
                {
                    if (P.a0 > a || P.a1 < a) continue;
                    double lo = double.MaxValue, hi = double.MinValue; int cnt = P.p.Count;
                    for (int i = 0; i < cnt; i++)
                    {
                        var p = P.p[i]; var q = P.p[(i + 1) % cnt];
                        if ((p.a - a) * (q.a - a) > 0) continue;
                        double da = q.a - p.a;
                        if (Math.Abs(da) < 1e-9) { lo = Math.Min(lo, Math.Min(p.v, q.v)); hi = Math.Max(hi, Math.Max(p.v, q.v)); continue; }
                        double v = p.v + (q.v - p.v) * (a - p.a) / da; lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                    }
                    if (hi < lo || Math.Abs(P.y0 + P.gv * hi + P.ga * a - my) > 0.35) continue;
                    seg.Add((lo, hi, P.y0 + P.gv * lo + P.ga * a, P.y0 + P.gv * hi + P.ga * a));
                }
                if (seg.Count == 0) { roadDrawn = false; continue; }
                seg.Sort((x, y) => x.v0.CompareTo(y.v0));
                double end = double.NaN, ye = my;
                foreach (var s in seg)
                {
                    if (double.IsNaN(end)) { if (s.v0 <= mv - 0.25 && s.v1 >= mv - 1.6) { end = s.v1; ye = s.y1; } continue; }
                    if (s.v0 > end + 0.03) break;
                    if (s.v1 > end && Math.Abs(s.y0 - ye) < 0.06) { end = s.v1; ye = s.y1; }
                }
                if (double.IsNaN(end) || end > mv + 2.5 || end < mv - 1.2) { roadDrawn = false; if (!double.IsNaN(end)) note += $"[drawn edge {end - mv:0.00} m off the model at {a:0.0}]"; continue; }
                E[j] = end; R[j] = ye; here[j] = true;
            }
        }

        static void ModelEdge(Mouth m, double a, out double v, out double y)
        {
            v = 0; y = 0; var ea = m.ea; if (ea == null || ea.Length == 0) return;
            int n = ea.Length;
            if (a <= ea[0]) { v = m.ev[0]; y = m.ey[0]; return; }
            for (int i = 1; i < n; i++)
                if (a <= ea[i])
                {
                    double f = ea[i] - ea[i - 1]; f = f > 1e-6 ? (a - ea[i - 1]) / f : 0;
                    v = m.ev[i - 1] + (m.ev[i] - m.ev[i - 1]) * f; y = m.ey[i - 1] + (m.ey[i] - m.ey[i - 1]) * f; return;
                }
            v = m.ev[n - 1]; y = m.ey[n - 1];
        }

        double LandAt(Mouth m, double a, double w)
        {
            ModelEdge(m, a, out double mv, out _);
            return m.land((float)a, (float)(mv + w));
        }

        // ------------------------------------------------------------------
        //  How far out the grade runs, and its height
        // ------------------------------------------------------------------
        void Rows(Mouth m)
        {
            // the same whatever tile asks: the line model's edge and the land alone
            double hi = Math.Min(MaxDepthM, Math.Max(MinDepthM, m.maxDepth));
            double d0 = Math.Min(hi, Math.Max(MinDepthM, m.walkBack > 0f ? m.walkBack + PastWalkM : 0f));
            double best = double.MaxValue, D = d0;
            for (double d = d0; d <= hi + 1e-6; d += 0.25)
            {
                double fall = 0, crease = 0;
                for (int q = -1; q <= 1; q++)
                {
                    double a = q * m.hw; ModelEdge(m, a, out _, out double y);
                    double l0 = LandAt(m, a, d), l1 = LandAt(m, a, d - 0.6), l2 = LandAt(m, a, d + 0.6), s = (l2 - l1) / 1.2;
                    // the fall left after the land's own slope at the end is allowed for (a curve from level to that slope)
                    fall = Math.Max(fall, Math.Abs(l0 - y - 0.5 * s * d));
                    crease = Math.Max(crease, Math.Abs(l1 + l2 - 2 * l0));
                }
                double steep = 1.5 * fall / d;                       // the grade the fall adds in the middle
                double cost = Math.Max(0, steep - FallGrade) * 20 + Math.Max(0, crease - 0.015) * 15 + 0.03 * (d - d0);
                if (cost < best - 1e-9) { best = cost; D = d; }
                if (steep <= FallGrade && crease <= 0.015) break;
            }
            depth = (float)D;
            var w = new List<double> { -UnderM, 0, 0.3, 0.75 };
            double step = D > 7 ? 0.75 : 0.55, x = 0.75;
            int n = Math.Max(1, (int)Math.Ceiling((D - EndFadeM - x) / step - 1e-6));
            for (int i = 1; i <= n; i++) w.Add(x + (D - EndFadeM - x) * i / n);
            w.Add(D - 0.5 * EndFadeM); w.Add(D);
            W = w.ToArray();
        }

        void GridHeights(Mouth m)
        {
            int J = A.Length, KK = W.Length; H = new double[J, KK]; K = new double[J, KK];
            double D = depth;
            for (int j = 0; j < J; j++)
            {
                double a = A[j];
                double yD = LandAt(m, a, D), s1 = (LandAt(m, a, D + 0.6) - LandAt(m, a, D - 0.6)) / 1.2;
                for (int k = 0; k < KK; k++)
                {
                    double x = Clamp01(W[k] / D), h;
                    // a cubic from the road's edge, level, to the land's height and slope
                    double dy = yD - R[j], c2 = 3 * dy - s1 * D, c3 = s1 * D - 2 * dy;
                    h = R[j] + (c2 + c3 * x) * x * x;
                    if (W[k] <= 0) h -= UnderDropM; else if (W[k] < 0.31) h -= 0.0005;
                    H[j, k] = h;
                    double end = W[k] >= D - 1e-9 ? 0 : W[k] > D - EndFadeM + 1e-9 ? 0.5 : 1;
                    double flare = FlareM * Math.Max(0, 1 - Math.Max(0, W[k]) / FlareRunM);
                    K[j, k] = Smooth((m.hw + flare + FadeM - Math.Abs(a)) / FadeM) * end;
                }
            }
        }

        // ------------------------------------------------------------------
        //  Cutting
        // ------------------------------------------------------------------
        static void Plane(Poly P)
        {
            var p = P.p[0]; var q = P.p[1]; var r = P.p[2];
            double d = (q.v - p.v) * (r.a - p.a) - (r.v - p.v) * (q.a - p.a);
            double ux = q.v - p.v, uy = q.y - p.y, uz = q.a - p.a, wx = r.v - p.v, wy = r.y - p.y, wz = r.a - p.a;
            double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx, mag = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            P.flat = mag > 1e-12 && Math.Abs(cy) > 0.17 * mag && Math.Abs(d) > 1e-9;   // up to 80 degrees: a curb's chamfer is a surface, a face is not
            if (!P.flat) return;
            P.gv = ((q.y - p.y) * (r.a - p.a) - (r.y - p.y) * (q.a - p.a)) / d;
            P.ga = ((q.v - p.v) * (r.y - p.y) - (r.v - p.v) * (q.y - p.y)) / d;
            P.y0 = p.y - P.gv * p.v - P.ga * p.a;
        }

        static void SplitBy(Poly P, double c0, double cv, double ca, out Poly neg, out Poly pos)
        {
            // side = c0 + cv v + ca a: neg < 0 <= pos
            var p = P.p; int n = p.Count; int np = 0, nn = 0;
            for (int i = 0; i < n; i++) { double s = c0 + cv * p[i].v + ca * p[i].a; if (s > 1e-9) np++; else if (s < -1e-9) nn++; }
            if (nn == 0) { neg = null; pos = P; return; }
            if (np == 0) { neg = P; pos = null; return; }
            neg = P.Like(); pos = P.Like();
            for (int i = 0; i < n; i++)
            {
                var a = p[i]; var b = p[i + 1 < n ? i + 1 : 0];
                double sa = c0 + cv * a.v + ca * a.a, sb = c0 + cv * b.v + ca * b.a;
                if (Math.Abs(sa) <= 1e-9) sa = 0; if (Math.Abs(sb) <= 1e-9) sb = 0;
                if (sa <= 0) neg.p.Add(a);
                if (sa >= 0) pos.p.Add(a);
                if ((sa < 0 && sb > 0) || (sa > 0 && sb < 0))
                {
                    double f = sa / (sa - sb);
                    var q = new V { v = a.v + (b.v - a.v) * f, a = a.a + (b.a - a.a) * f, y = a.y + (b.y - a.y) * f, s = a.s + (b.s - a.s) * f, t = a.t + (b.t - a.t) * f };
                    neg.p.Add(q); pos.p.Add(q);
                }
            }
            if (neg.p.Count < 3) neg = null; else neg.Box();
            if (pos.p.Count < 3) pos = null; else pos.Box();
        }

        static void SplitA(Poly P, double a, out Poly below, out Poly above)
        {
            if (P.a1 <= a) { below = P; above = null; return; }
            if (P.a0 >= a) { below = null; above = P; return; }
            SplitBy(P, -a, 0, 1, out below, out above);
        }

        /// <summary>Column strip j's row line k: nearer the road / further out.</summary>
        void SplitRow(Poly P, int j, int k, out Poly near, out Poly far)
        {
            double v0 = E[j] + W[k], v1 = E[j + 1] + W[k], lo = Math.Min(v0, v1), hi = Math.Max(v0, v1);
            if (P.v1 <= lo) { near = P; far = null; return; }
            if (P.v0 >= hi) { near = null; far = P; return; }
            double da = A[j + 1] - A[j], g = (v1 - v0) / da;
            SplitBy(P, -(v0 - g * A[j]), 1, -g, out near, out far);
        }

        /// <summary>A line through (v0, a0) and (v1, a1), a1 > a0: the part nearer the road (below) and further out (above).
        /// Below the diagonal (j,k)-(j+1,k+1) lies corner (j+1,k).</summary>
        static void SplitLine(Poly P, double v0, double a0, double v1, double a1, out Poly below, out Poly above)
        {
            double g = (v1 - v0) / (a1 - a0);
            SplitBy(P, -(v0 - g * a0), 1, -g, out below, out above);
        }

        static double Area(List<V> p)
        {
            double s = 0; int n = p.Count;
            for (int i = 0, j = n - 1; i < n; j = i++) s += p[j].v * p[i].a - p[i].v * p[j].a;
            return 0.5 * s;
        }

        /// <summary>The part of list[i] no other surface of the grid triangle lies over, into <paramref name="top"/>.</summary>
        static void Envelope(List<Poly> list, int i, List<Poly> top)
        {
            var A0 = list[i]; top.Clear(); top.Add(A0);
            for (int j = 0; j < list.Count && top.Count > 0; j++)
            {
                if (j == i) continue;
                var B = list[j]; if (!B.flat || B.kind == 2) continue;
                if (B.v0 >= A0.v1 || B.v1 <= A0.v0 || B.a0 >= A0.a1 || B.a1 <= A0.a0) continue;
                // B over A: where yB - yA > eps (the later of two level surfaces gives way to the strip, then the earlier)
                bool bWins = B.kind != A0.kind ? B.kind > A0.kind : j < i;
                double thr = bWins ? -Eps : Eps;
                double f0 = B.y0 - A0.y0 - thr, fv = B.gv - A0.gv, fa = B.ga - A0.ga;
                double ar = Area(B.p); if (Math.Abs(ar) < AreaMin) continue;
                double sg = ar > 0 ? 1 : -1;
                int n0 = top.Count;
                for (int q = 0; q < n0; q++)
                {
                    var P = top[q];
                    if (B.v0 >= P.v1 || B.v1 <= P.v0 || B.a0 >= P.a1 || B.a1 <= P.a0) { top.Add(P); continue; }
                    // is there any part of P under B?
                    Poly C = P; Poly drop;
                    for (int e = 0, n = B.p.Count; e < n && C != null; e++)
                    {
                        var u = B.p[e]; var w = B.p[e + 1 < n ? e + 1 : 0];
                        EdgeLine(u, w, sg, out double c0, out double cv, out double ca); if (cv == 0 && ca == 0) continue;
                        SplitBy(C, c0, cv, ca, out drop, out C);
                    }
                    if (C != null) SplitBy(C, f0, fv, fa, out drop, out C);
                    if (C == null || Math.Abs(Area(C.p)) < AreaMin) { top.Add(P); continue; }
                    // subtract it: P less (B and above)
                    var rest = P;
                    SplitBy(rest, f0, fv, fa, out var o, out rest); if (o != null && Math.Abs(Area(o.p)) > AreaMin) top.Add(o);
                    for (int e = 0, n = B.p.Count; e < n && rest != null; e++)
                    {
                        var u = B.p[e]; var w = B.p[e + 1 < n ? e + 1 : 0];
                        EdgeLine(u, w, sg, out double c0, out double cv, out double ca); if (cv == 0 && ca == 0) continue;
                        SplitBy(rest, c0, cv, ca, out o, out rest);
                        if (o != null && Math.Abs(Area(o.p)) > AreaMin) top.Add(o);
                    }
                }
                top.RemoveRange(0, n0);
            }
            // the caller moves what is left: its own copies
            for (int q = 0; q < top.Count; q++) if (ReferenceEquals(top[q], A0)) { var c = A0.Like(); c.p.AddRange(A0.p); c.Box(); top[q] = c; }
        }

        /// <summary>The half plane inside edge u - w of a polygon wound <paramref name="sg"/>: c0 + cv v + ca a >= 0.</summary>
        static void EdgeLine(in V u, in V w, double sg, out double c0, out double cv, out double ca)
        {
            double dv = w.v - u.v, da = w.a - u.a, l = Math.Sqrt(dv * dv + da * da);
            if (l < 1e-9) { c0 = cv = ca = 0; return; }
            // left of u -> w in (v, a): dv * (a - ua) - da * (v - uv)
            cv = -da / l * sg; ca = dv / l * sg; c0 = -(cv * u.v + ca * u.a);
        }

        void Emit(Poly P, List<Tri> into)
        {
            int n = P.p.Count; if (n < 3) return;
            for (int i = 1; i + 1 < n; i++)
            {
                var a = P.p[0]; var b = P.p[i]; var c = P.p[i + 1];
                var T = new Tri { a = ToTile(a), b = ToTile(b), c = ToTile(c), slot = P.slot, kind = P.kind,
                                  ua = new Vector2((float)a.s, (float)a.t), ub = new Vector2((float)b.s, (float)b.t), uc = new Vector2((float)c.s, (float)c.t) };
                // a sliver without area
                double ux = b.v - a.v, uy = b.y - a.y, uz = b.a - a.a, wx = c.v - a.v, wy = c.y - a.y, wz = c.a - a.a;
                double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
                if (cx * cx + cy * cy + cz * cz < 1e-13) continue;
                into.Add(T); piecesOut++;
            }
        }
    }
}

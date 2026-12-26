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
    //  The grade is linear in every grid triangle, so the sheet has no lip and
    //  no second surface; and its pieces share every corner along every edge
    //  (Weld): no cut ends in the middle of a neighbour's side, so no seam and
    //  no pixel between two pieces. A cell the grade does not reach is not cut.
    //  The ground's own uncut triangles stay behind the sheet, BackingM lower:
    //  where a sheet that is not graded whole ends over a lower one (the wings'
    //  outer half), the eye meets ground there and not the sky.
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
            /// <summary>The slot the backing behind a lot's asphalt takes (from firstRoadSlot up): the ground's, so nothing that
            /// reads the driving sheets finds a second one under the lot. -1: its own.</summary>
            public int lotBackSlot = -1, firstRoadSlot = int.MaxValue;
            /// <summary>The mouth's rectangle crosses a tile's border (each tile grades its own triangles).</summary>
            public bool crossTile;
            /// <summary>(GROUND-143) The slope that is laid behind the walk (a lot entrance's throat, a verge's bank) meets the land this far out:
            /// the grade runs on to there. A grade that ended on it left the rest standing as a wedge across the way in. 0: as before.</summary>
            public float toe;
            /// <summary>(GROUND-143) The longest grade allowed here, and whether a steep one may be a straight grade eased at both ends.</summary>
            public float limit = MaxDepthM; public bool steepOn;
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
        /// <summary>The rows of the grid lie this far apart at most.</summary>
        public static double RowM = 1.6;
        /// <summary>The last stretch, over which the grade fades into the land as it is.</summary>
        public const float EndFadeM = 0.9f;
        /// <summary>The first row lies this far under the road's own edge, a hair lower: no slot where the drawn edge bends.</summary>
        const double UnderM = 0.02, UnderDropM = 0.004;
        const double Eps = 0.0008, AreaMin = 2e-6;
        /// <summary>The backing behind the sheet: the ground's triangles as they were, this far under the lowest of the
        /// grade and the ground.</summary>
        const double BackingM = 0.04;
        readonly List<Tri> cutGround = new List<Tri>(64);
        readonly List<Poly> sheet = new List<Poly>(512);

        // ---- what it did (the harness and the suite read it) ------------------
        public int piecesIn, piecesOut, hidden, trimsDropped, gridJ, gridK; public float depth, halfW; public bool roadDrawn;
        public float maxCut, maxFill;   // the largest move of the top surface, down and up
        public string note = "";
        /// <summary>(tools) Say per mouth what the grade ran to: the land, the surface drawn there, the heights down the middle.</summary>
        public bool lap;   // (GROUND 145) the gutter's plate stays where it reaches under the lip
        public bool trace; public string traced = "";

        struct V { public double v, a, y, s, t; }
        sealed class Poly
        {
            public readonly List<V> p = new List<V>(8);
            public int slot; public byte kind; public bool flat, outside;   // outside: may have a corner that looks in (an outline, no longer convex)
            public double tol;   // how far its corners may lie off a plane it is joined on; 0: outside the rectangle, never joined
            public double y0, gv, ga;   // the source triangle's plane: y = y0 + gv v + ga a
            public double v0, v1, a0, a1, size;
            public void Box()
            {
                v0 = a0 = double.MaxValue; v1 = a1 = double.MinValue;
                foreach (var q in p) { if (q.v < v0) v0 = q.v; if (q.v > v1) v1 = q.v; if (q.a < a0) a0 = q.a; if (q.a > a1) a1 = q.a; }
            }
            public Poly Like() => new Poly { slot = slot, kind = kind, flat = flat, y0 = y0, gv = gv, ga = ga };
        }

        double[] A, E, R; bool[] here;       // columns: along, the road's edge out there, its height, drawn by this tile
        double[] W;                          // rows: out from the road's edge
        public double[] ColumnsForTools => A; public double[] RowsForTools => W;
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
            ends.Clear();
            if (!m.crossTile)
                foreach (var T in tris)
                {
                    if (T.kind > 1) continue;
                    var P = new Poly { slot = T.slot, kind = T.kind }; P.p.Add(ToFrame(T.a, T.ua)); P.p.Add(ToFrame(T.b, T.ub)); P.p.Add(ToFrame(T.c, T.uc)); P.Box();
                    if (P.a1 < A[0] || P.a0 > A[A.Length - 1] || P.v1 < depth - 2.5 || P.v0 > depth + 3.5) continue;
                    Plane(P); if (P.flat) ends.Add(P);
                }
            GridHeights(m);
            gridJ = A.Length; gridK = W.Length; halfW = (float)wAll;

            // ---- cut every triangle: outside pieces go back as they are, inside pieces by grid triangle
            int J = A.Length - 1, KK = W.Length - 1;
            // the last row each column strip needs: past it the grade's share is nothing, and nothing is cut there
            var last = new int[J];
            for (int j = 0; j < J; j++) { int k = KK; while (k > 0 && K[j, k] <= 0 && K[j + 1, k] <= 0 && K[j, k - 1] <= 0 && K[j + 1, k - 1] <= 0) k--; last[j] = k; }
            // runs of columns along which the road's edge is straight (and the last row the same)
            var runEnd = new int[J + 1];
            for (int j0 = 0; j0 < J;)
            {
                int j1 = j0 + 1;
                for (; j1 < J; j1++)
                {
                    bool straight = last[j1] == last[j0]; double g = (E[j1 + 1] - E[j0]) / (A[j1 + 1] - A[j0]);
                    for (int q = j0 + 1; q <= j1 && straight; q++) straight = Math.Abs(E[q] - (E[j0] + g * (A[q] - A[j0]))) < 1e-7;
                    if (!straight) break;
                }
                for (int q = j0; q < j1; q++) runEnd[q] = j1;
                j0 = j1;
            }
            var cells = new List<Poly>[J * KK * 2];
            double aLo = A[0], aHi = A[J], vLo = double.MaxValue, vHi = double.MinValue;
            for (int j = 0; j <= J; j++) { vLo = Math.Min(vLo, E[j] + W[0]); vHi = Math.Max(vHi, E[j] + W[KK]); }
            var stack = new List<Poly>(16); cutGround.Clear(); sheet.Clear();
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
                for (int j0 = 0; j0 < J && rest != null; j0 = runEnd[j0])
                {
                    int j1 = runEnd[j0];
                    SplitA(rest, A[j1], out var part, out rest);
                    if (part == null) continue;
                    int kEnd = last[j0]; if (kEnd == 0) { outs.Add(part); continue; }
                    SplitLine(part, E[j0] + W[0], A[j0], E[j1] + W[0], A[j1], out var before, out part); if (before != null) outs.Add(before);
                    if (part == null) continue;
                    SplitLine(part, E[j0] + W[kEnd], A[j0], E[j1] + W[kEnd], A[j1], out part, out var beyond); if (beyond != null) outs.Add(beyond);
                    for (int j = j0; j < j1 && part != null; j++)
                    {
                    SplitA(part, A[j + 1], out var strip, out part);
                    for (int k = 0; k < kEnd && strip != null; k++)
                    {
                        SplitRow(strip, j, k + 1, out var cell, out strip);
                        if (cell == null) continue;
                        // the diagonal (j, k) - (j + 1, k + 1)
                        SplitLine(cell, E[j] + W[k], A[j], E[j + 1] + W[k + 1], A[j + 1], out var lower, out var upper);
                        if (lower != null) { Put(cells, (j * KK + k) * 2, lower); any = true; }
                        if (upper != null) { Put(cells, (j * KK + k) * 2 + 1, upper); any = true; }
                    }
                    if (strip != null) outs.Add(strip);   // (a hair past the last row line)
                    }
                }
                if (!any) { into.Add(T); continue; }
                if (T.kind == 0) cutGround.Add(T);
                if (P.flat && P.kind != 2) { if (outs.Count > 1) Unite(outs); foreach (var q in outs) { q.outside = true; sheet.Add(q); } }
                else foreach (var q in outs) Emit(q, into);
            }

            // the road where it reaches into the rectangle past its own edge line (a junction's pavement, a bend between two
            // columns): it covers what lies there, or the ground raised level with it would lie in one plane with it
            over.Clear();
            foreach (var T in tris)
            {
                if (T.kind != 3) continue;
                var P = new Poly { slot = T.slot, kind = 3 }; P.p.Add(ToFrame(T.a, T.ua)); P.p.Add(ToFrame(T.b, T.ub)); P.p.Add(ToFrame(T.c, T.uc)); P.Box();
                if (P.a1 <= aLo || P.a0 >= aHi || P.v1 <= vLo - W[0] || P.v0 >= vHi) continue;
                Plane(P); if (P.flat && Math.Abs(P.gv) < 0.35) over.Add(P);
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
                                // (GROUND 145) the gutter's plate reaches a few inches under the lip and the curb's first feet: that much of it stays as it lies, or the asphalt shows between the two
                                if (lap && P.kind == 2 && P.flat && w > 0 && cv - (E[j] + (E[j + 1] - E[j]) * Clamp01((ca - A[j]) / Math.Max(1e-6, A[j + 1] - A[j]))) < 0.1 && Math.Abs(P.y0 + P.gv * cv + P.ga * ca - (h0 + hv * cv + ha * ca)) < 0.03) { Emit(P, into); continue; }
                                if (w > (P.kind == 2 ? 0.55 : 0.97)) { trimsDropped++; continue; }
                                Move(P, h0, hv, ha, w0, wv, wa, P.kind == 2 ? 0.02 : 0.0, false); Emit(P, into); continue;
                            }
                            Envelope(list, i, top); if (k > 0 && over.Count > 0 && top.Count > 0) Under(over, top, K[j, k] >= 1 && K[j + 1, k + 1] >= 1 && K[j2, k2] >= 1 ? -0.25 : -Eps);
                            if (top.Count == 0) { hidden++; continue; }
                            // a neighbour tile draws this piece of road and its walk: the land here lies under them, a hair down
                            double sink = P.kind == 0 && m.crossTile && !drawn ? 0.012 : 0.0;
                            foreach (var q in top) { Move(q, h0, hv, ha, w0, wv, wa, sink, true); moved.Add(q); }
                        }
                        // (in the wings' fade the old relief is left in part: pieces within 5 mm of one plane are one there)
                        double tolY = K[j, k] >= 1 && K[j + 1, k + 1] >= 1 && K[j2, k2] >= 1 ? 0.0015 : 0.005;
                        Join(moved, tolY); foreach (var q in moved) q.tol = tolY; Outline(moved); sheet.AddRange(moved);
                    }
            if (over.Count > 0) Rim(sheet);
            Weld(sheet); foreach (var q in sheet) EmitSheet(q, into);
            // ---- the backing: the ground triangles that were cut, whole, under everything the grade made of them
            double under = 0;
            for (int j = 0; j <= J; j++) for (int k = 0; k <= KK; k++) if (K[j, k] > 0.01) under = Math.Max(under, K[j, k] * (m.land((float)A[j], (float)(E[j] + W[k])) - H[j, k]));
            double dn = under + BackingM;
            // (one outline a lattice triangle, whatever lay in it: it is seen through nothing wider than a pixel or a curb's height)
            var back = moved; back.Clear();
            foreach (var T in cutGround)
            {
                var P = new Poly { slot = m.lotBackSlot >= 0 ? m.lotBackSlot : T.slot, kind = 1 }; P.p.Add(ToFrame(T.a, T.ua)); P.p.Add(ToFrame(T.b, T.ub)); P.p.Add(ToFrame(T.c, T.uc)); P.Box(); Plane(P); if (P.flat) back.Add(P);
            }
            Span<double> uv = stackalloc double[9];
            for (int i = 0; i < back.Count; i++)
            {
                var P = back[i]; if (P == null || !Fit(P, uv)) continue; double sg = Area(P.p); group.Clear(); group.Add(P);
                for (int j = i + 1; j < back.Count; j++)
                {
                    var Q = back[j]; if (Q == null || Q.slot != P.slot || Area(Q.p) * sg <= 0) continue; bool one = true;
                    foreach (var x in Q.p) if (Math.Abs(uv[0] + uv[1] * x.v + uv[2] * x.a - x.y) > 0.002) { one = false; break; }
                    if (one) { group.Add(Q); back[j] = null; }
                }
                foreach (var Q in group) for (int q = 0; q < Q.p.Count; q++) { var x = Q.p[q]; x.y -= dn; x.s = uv[3] + uv[4] * x.v + uv[5] * x.a; x.t = uv[6] + uv[7] * x.v + uv[8] * x.a; Q.p[q] = x; }
                if (group.Count > 1) Unite(group);
                foreach (var Q in group) { Q.outside = true; EmitSheet(Q, into); }
            }
            return true;
        }

        /// <summary>Pieces of a grid triangle that carry one material, one texture without a jump and one plane, joined
        /// while their union stays convex: the walk's half-metre spans and the lattice's triangles are cut by the same
        /// lines and come back as one polygon. Its corners are the pieces' own, so it meets its neighbours where they did.</summary>
        void Join(List<Poly> ps, double tolY)
        {
            Span<double> c = stackalloc double[9];
            for (bool again = true; again && ps.Count > 1;)
            {
                again = false;
                for (int i = 0; i < ps.Count; i++)
                {
                    if (!Fit(ps[i], c)) continue;
                    for (int j = i + 1; j < ps.Count; j++)
                    {
                        var p = ps[i]; var q = ps[j];
                        if (p.slot != q.slot || p.kind != q.kind || q.v0 > p.v1 + 1e-6 || q.v1 < p.v0 - 1e-6 || q.a0 > p.a1 + 1e-6 || q.a1 < p.a0 - 1e-6) continue;
                        double ap = Area(p.p), aq = Area(q.p); if (ap * aq <= 0) continue;
                        bool one = true;
                        foreach (var x in q.p)
                            if (Math.Abs(c[0] + c[1] * x.v + c[2] * x.a - x.y) > tolY || Math.Abs(c[3] + c[4] * x.v + c[5] * x.a - x.s) > 0.01 || Math.Abs(c[6] + c[7] * x.v + c[8] * x.a - x.t) > 0.01) { one = false; break; }
                        if (!one) continue;
                        hullIn.Clear(); hullIn.AddRange(p.p); hullIn.AddRange(q.p);
                        double ah = Hull(hullIn, hullOut); if (ah > Math.Abs(ap + aq) * 1.0008 + 1e-7 || hullOut.Count < 3) continue;
                        var u = p.Like(); if (ap > 0) u.p.AddRange(hullOut); else for (int k = hullOut.Count - 1; k >= 0; k--) u.p.Add(hullOut[k]);
                        u.Box(); ps[i] = u; ps.RemoveAt(j); again = true; j = i; if (!Fit(u, c)) break;
                    }
                }
            }
        }
        readonly List<V> hullIn = new List<V>(32), hullOut = new List<V>(32);

        /// <summary>The convex hull in (v, a), wound so <see cref="Area"/> is positive; its area. Points on a side are left out.</summary>
        static double Hull(List<V> p, List<V> h)
        {
            h.Clear(); p.Sort((x, y) => x.v != y.v ? x.v.CompareTo(y.v) : x.a.CompareTo(y.a));
            static double X(in V o, in V a, in V b) => (a.v - o.v) * (b.a - o.a) - (a.a - o.a) * (b.v - o.v);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int i = 0; i < p.Count; i++)
                {
                    var q = p[pass == 0 ? i : p.Count - 1 - i];
                    while (h.Count >= start + 2 && X(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1);   // exact: a tolerance here drops true corners where points of one side come in rounding's order
                    h.Add(q);
                }
                if (h.Count > start) h.RemoveAt(h.Count - 1);
            }
            // the points that lie on a side (a thousandth of a millimetre)
            for (int i = 0; i < h.Count && h.Count > 3;)
            {
                var o = h[(i + h.Count - 1) % h.Count]; var b = h[(i + 1) % h.Count]; double l = Math.Sqrt((b.v - o.v) * (b.v - o.v) + (b.a - o.a) * (b.a - o.a));
                if (l < 1e-9 || Math.Abs(X(o, h[i], b)) / l < 1e-6) h.RemoveAt(i); else i++;
            }
            return Math.Abs(Area(h));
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
            var c = new List<double> { -wAll, -hw - FlareM, -hw, hw, hw + FlareM, wAll };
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
                Plane(P); if (P.flat && Math.Abs(P.gv) < 0.10) road.Add(P);   // a road's crossfall; not the slab's tongue that dips under the verge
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
            // where the edge is straight within half a millimetre it IS straight: one cut line, not two a hair apart
            for (int j0 = 0; j0 + 1 < J;)
            {
                int j1 = j0 + 1;
                for (; j1 + 1 < J; j1++)
                {
                    double g = (E[j1 + 1] - E[j0]) / (A[j1 + 1] - A[j0]); bool straight = true;
                    for (int q = j0 + 1; q <= j1 && straight; q++) straight = Math.Abs(E[q] - (E[j0] + g * (A[q] - A[j0]))) < 0.0005;
                    if (!straight) break;
                }
                for (int q = j0 + 1; q < j1; q++) E[q] = E[j0] + (E[j1] - E[j0]) * (A[q] - A[j0]) / (A[j1] - A[j0]);
                j0 = j1;
            }
        }

        public static void ModelEdge(Mouth m, double a, out double v, out double y)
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

        readonly List<Poly> ends = new List<Poly>(64);
        /// <summary>The highest drawn ground at (v, a) within half a metre of <paramref name="near"/>.</summary>
        bool TopAt(double v, double a, double near, out double y)
        {
            y = double.MinValue;
            foreach (var P in ends)
            {
                if (v < P.v0 || v > P.v1 || a < P.a0 || a > P.a1) continue;
                double yy = P.y0 + P.gv * v + P.ga * a; if (yy <= y || Math.Abs(yy - near) > 0.5) continue;
                double sg = Area(P.p) > 0 ? 1 : -1; bool inside = true;
                for (int i = 0, n = P.p.Count; i < n && inside; i++) { var u = P.p[i]; var w = P.p[i + 1 < n ? i + 1 : 0]; EdgeLine(u, w, sg, out double c0, out double cv, out double ca); inside = c0 + cv * v + ca * a >= -1e-6; }
                if (inside) y = yy;
            }
            return y > double.MinValue;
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
            double hi = Math.Min(m.limit, Math.Max(MinDepthM, m.maxDepth));
            double d0 = Math.Min(hi, Math.Max(MinDepthM, m.walkBack > 0f ? m.walkBack + PastWalkM : 0f)); if (m.toe > 0f) d0 = Math.Min(hi, Math.Max(d0, m.toe));
            straight = false; if (m.steepOn) hi = Math.Max(d0, Math.Min(hi, MaxDepthM));   // (further only for a steep one, below)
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
            if (m.steepOn && Peak(m, D, false) > SteepM)
            {
                // (GROUND-143) A STEEP ONE: a straight grade with a short curve at each end instead of the S (whose middle is half as steep again
                // as the whole fall), and as long as it takes to stay under SteepM, up to the limit
                straight = true; hi = Math.Min(m.limit, Math.Max(MinDepthM, m.maxDepth)); best = double.MaxValue;
                for (double d = d0; d <= hi + 1e-6; d += 0.25) { double g = Peak(m, d, true), cost = Math.Max(0, g - 0.8 * SteepM) * 20 + 0.03 * (d - d0); if (cost < best - 1e-9) { best = cost; D = d; } }
            }
            depth = (float)D;
            var w = new List<double> { -UnderM, 0, 0.6 };
            double step = RowM, x = 0.6;
            int n = Math.Max(1, (int)Math.Ceiling((D - EndFadeM - x) / step - 1e-6));
            for (int i = 1; i <= n; i++) w.Add(x + (D - EndFadeM - x) * i / n);
            w.Add(D);
            W = w.ToArray();
        }

        /// <summary>(GROUND-143) A grade steeper than this is laid straight.</summary>
        const double SteepM = 0.13; bool straight;
        static double EaseM(double D) => Math.Min(2.0, 0.25 * D);
        /// <summary>The steepest stretch of a grade of length D over the mouth's middle and sides.</summary>
        double Peak(Mouth m, double D, bool line)
        {
            double p = 0;
            for (int q = -1; q <= 1; q++)
            {
                double a = q * m.hw; ModelEdge(m, a, out _, out double y); double dy = LandAt(m, a, D) - y, s1 = (LandAt(m, a, D + 0.6) - LandAt(m, a, D - 0.6)) / 1.2;
                if (line) { double e = EaseM(D); p = Math.Max(p, Math.Max(Math.Abs(s1), Math.Abs((dy - 0.5 * s1 * e) / (D - e)))); }   // (the land's slope it ends on counts too: not on into the next bank)
                else for (int k = 1; k < 8; k++) { double x = k / 8.0; p = Math.Max(p, Math.Abs(2 * (3 * dy - s1 * D) * x + 3 * (s1 * D - 2 * dy) * x * x) / D); }
            }
            return p;
        }
        /// <summary>The straight grade's height at w: level at the road, a curve of EaseM, straight, a curve into the land's slope s1.</summary>
        static double Straight(double w, double D, double dy, double s1)
        {
            double e = EaseM(D), g = (dy - 0.5 * s1 * e) / (D - e); if (w <= 0) return 0; if (w >= D) return dy;
            if (w < e) return 0.5 * g * w * w / e; if (w <= D - e) return g * (w - 0.5 * e);
            double u = w - (D - e); return g * (D - 1.5 * e) + g * u + 0.5 * (s1 - g) * u * u / e;
        }

        void GridHeights(Mouth m)
        {
            int J = A.Length, KK = W.Length; H = new double[J, KK]; K = new double[J, KK];
            double D = depth;
            for (int j = 0; j < J; j++)
            {
                double a = A[j];
                double yD = LandAt(m, a, D), s1 = (LandAt(m, a, D + 0.6) - LandAt(m, a, D - 0.6)) / 1.2;
                // (the walk's backing, a lot's own paving: the grade ends on the surface drawn there and takes its slope)
                double land0 = yD, land1 = s1;
                if (TopAt(E[j] + D, a, yD, out double t0) && TopAt(E[j] + D + 0.7, a, t0, out double t1)) { yD = t0; s1 = Math.Max(-0.35, Math.Min(0.35, (t1 - t0) / 0.7)); }
                for (int k = 0; k < KK; k++)
                {
                    double x = Clamp01(W[k] / D), h;
                    // a cubic from the road's edge, level, to the land's height and slope
                    double dy = yD - R[j], c2 = 3 * dy - s1 * D, c3 = s1 * D - 2 * dy;
                    h = R[j] + (straight ? Straight(Clamp01(W[k] / D) * D, D, dy, s1) : (c2 + c3 * x) * x * x);
                    if (W[k] < 0) h -= UnderDropM;   // under the road's own edge, out of its plane
                    H[j, k] = h;
                    double end = W[k] >= D - 1e-9 ? 0 : 1;
                    double flare = FlareM * Math.Max(0, 1 - Math.Max(0, W[k]) / FlareRunM);
                    K[j, k] = Smooth((m.hw + flare + FadeM - Math.Abs(a)) / FadeM) * end;
                }
                if (trace && (j == J / 2 || j == 1 || j == J - 2)) { traced += $" | a {a:0.0}: road {R[j]:0.00}, land at the end {land0:0.00} ({land1:0.00}), used {yD:0.00} ({s1:0.00}), heights"; for (int k = 1; k < KK; k++) traced += $" {W[k]:0.0}:{H[j, k] - R[j]:0.00}"; }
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

        readonly List<Poly> over = new List<Poly>(32);
        /// <summary>The pieces less what lies under a road triangle (one that stands higher than the piece plus thr).</summary>
        void Under(List<Poly> roads, List<Poly> top, double thr)
        {
            foreach (var B in roads)
            {
                double ar = Area(B.p); if (Math.Abs(ar) < AreaMin) continue; double sg = ar > 0 ? 1 : -1; int n0 = top.Count;
                for (int q = 0; q < n0; q++)
                {
                    var P = top[q];
                    if (B.v0 >= P.v1 || B.v1 <= P.v0 || B.a0 >= P.a1 || B.a1 <= P.a0) { top.Add(P); continue; }
                    double f0 = B.y0 - P.y0 - thr, fv = B.gv - P.gv, fa = B.ga - P.ga; Poly C = P, drop;
                    for (int e = 0; e < 3 && C != null; e++) { EdgeLine(B.p[e], B.p[(e + 1) % 3], sg, out double c0, out double cv, out double ca); if (cv == 0 && ca == 0) continue; SplitBy(C, c0, cv, ca, out drop, out C); }
                    if (C != null) SplitBy(C, f0, fv, fa, out drop, out C);
                    if (C == null || Math.Abs(Area(C.p)) < AreaMin) { top.Add(P); continue; }
                    var rest = P; SplitBy(rest, f0, fv, fa, out var o, out rest); if (o != null && Math.Abs(Area(o.p)) > AreaMin) top.Add(o);
                    for (int e = 0; e < 3 && rest != null; e++) { EdgeLine(B.p[e], B.p[(e + 1) % 3], sg, out double c0, out double cv, out double ca); if (cv == 0 && ca == 0) continue; SplitBy(rest, c0, cv, ca, out o, out rest); if (o != null && Math.Abs(Area(o.p)) > AreaMin) top.Add(o); }
                }
                top.RemoveRange(0, n0); if (top.Count == 0) return;
            }
        }

        /// <summary>A corner on the rim of the road's pavement, level with it but for a hair (OnSideY), takes the road's height: one
        /// edge for both, which the road weld closes.</summary>
        void Rim(List<Poly> ps)
        {
            foreach (var P in ps)
                foreach (var B in over)
                {
                    if (B.v0 > P.v1 + WeldM || B.v1 < P.v0 - WeldM || B.a0 > P.a1 + WeldM || B.a1 < P.a0 - WeldM) continue;
                    for (int e = 0; e < 3; e++)
                    {
                        var u = B.p[e]; var w = B.p[(e + 1) % 3]; double dv = w.v - u.v, da = w.a - u.a, l2 = dv * dv + da * da; if (l2 < 1e-8) continue; double l = Math.Sqrt(l2);
                        for (int q = 0; q < P.p.Count; q++)
                        {
                            var c = P.p[q]; if (c.v < 0.01) continue; /* the road's edge itself is met already */ double f = ((c.v - u.v) * dv + (c.a - u.a) * da) / l2; if (f < -WeldM / l || f > 1 + WeldM / l) continue;
                            if (Math.Abs((c.v - u.v) * da - (c.a - u.a) * dv) / l > WeldM) continue;
                            double y = u.y + (w.y - u.y) * f; if (Math.Abs(y - c.y) > OnSideY || y == c.y) continue; c.y = y; P.p[q] = c;
                        }
                    }
                }
        }

        /// <summary>The half plane inside edge u - w of a polygon wound <paramref name="sg"/>: c0 + cv v + ca a >= 0.</summary>
        static void EdgeLine(in V u, in V w, double sg, out double c0, out double cv, out double ca)
        {
            double dv = w.v - u.v, da = w.a - u.a, l = Math.Sqrt(dv * dv + da * da);
            if (l < 1e-9) { c0 = cv = ca = 0; return; }
            // left of u -> w in (v, a): dv * (a - ua) - da * (v - uv)
            cv = -da / l * sg; ca = dv / l * sg; c0 = -(cv * u.v + ca * u.a);
        }

        // ------------------------------------------------------------------
        //  One sheet: every piece has every corner its neighbours have along the side they share
        // ------------------------------------------------------------------
        const double WeldM = 0.0002, WeldY = 0.001, OnSideY = 0.012;
        readonly List<V> corner = new List<V>(1024); readonly Dictionary<long, int> cornerAt = new Dictionary<long, int>(1024); readonly List<int> cornerNext = new List<int>(1024);
        int[] byV = new int[0]; double[] keyV = new double[0]; readonly List<(double f, V q)> onSide = new List<(double f, V q)>(16);

        int Corner(in V q)
        {
            double fv = q.v / 0.001, fa = q.a / 0.001; int iv = (int)Math.Floor(fv - 0.5), ia = (int)Math.Floor(fa - 0.5);
            for (int x = 0; x <= 1; x++) for (int z = 0; z <= 1; z++)
                if (cornerAt.TryGetValue(((long)(iv + x) << 32) ^ (uint)(ia + z), out int id))
                    for (; id >= 0; id = cornerNext[id]) { var o = corner[id]; if (Math.Abs(o.v - q.v) <= WeldM && Math.Abs(o.a - q.a) <= WeldM && Math.Abs(o.y - q.y) <= WeldY) return id; }
            long k = ((long)(int)Math.Floor(fv) << 32) ^ (uint)(int)Math.Floor(fa);
            corner.Add(q); cornerNext.Add(cornerAt.TryGetValue(k, out int old) ? old : -1); cornerAt[k] = corner.Count - 1; return corner.Count - 1;
        }

        void Weld(List<Poly> ps)
        {
            corner.Clear(); cornerAt.Clear(); cornerNext.Clear();
            foreach (var P in ps)
            {
                for (int i = 0; i < P.p.Count; i++) { var q = P.p[i]; var c = corner[Corner(q)]; q.v = c.v; q.a = c.a; q.y = c.y; P.p[i] = q; }
                for (int i = 0; i < P.p.Count && P.p.Count > 1;) { var q = P.p[i]; var c = P.p[i + 1 < P.p.Count ? i + 1 : 0]; if (q.v == c.v && q.a == c.a) P.p.RemoveAt(i); else i++; }   // (corners that became one)
            }
            int n = corner.Count; if (byV.Length < n) { byV = new int[n * 2]; keyV = new double[n * 2]; }
            for (int i = 0; i < n; i++) { byV[i] = i; keyV[i] = corner[i].v; }
            Array.Sort(keyV, byV, 0, n);
            foreach (var P in ps)
                for (int i = 0; i < P.p.Count; i++)
                {
                    var u = P.p[i]; var w = P.p[i + 1 < P.p.Count ? i + 1 : 0];
                    double dv = w.v - u.v, da = w.a - u.a, l2 = dv * dv + da * da; if (l2 < 1e-7) continue;
                    double lo = Math.Min(u.v, w.v) - WeldM, hi = Math.Max(u.v, w.v) + WeldM, al = Math.Min(u.a, w.a) - WeldM, ah = Math.Max(u.a, w.a) + WeldM, l = Math.Sqrt(l2);
                    int at = Array.BinarySearch(keyV, 0, n, lo); if (at < 0) at = ~at;
                    onSide.Clear();
                    for (; at < n && keyV[at] <= hi; at++)
                    {
                        var c = corner[byV[at]]; if (c.a < al || c.a > ah) continue;
                        double f = ((c.v - u.v) * dv + (c.a - u.a) * da) / l2; if (f * l < 2 * WeldM || (1 - f) * l < 2 * WeldM) continue;
                        if (Math.Abs((c.v - u.v) * da - (c.a - u.a) * dv) / l > WeldM || Math.Abs(u.y + (w.y - u.y) * f - c.y) > OnSideY) continue;
                        onSide.Add((f, new V { v = c.v, a = c.a, y = c.y, s = u.s + (w.s - u.s) * f, t = u.t + (w.t - u.t) * f }));
                    }
                    if (onSide.Count == 0) continue;
                    if (onSide.Count > 1) onSide.Sort((x, y) => x.f.CompareTo(y.f));
                    double was = -1; int put = 0;
                    foreach (var o in onSide) { if ((o.f - was) * l < 2 * WeldM) continue; was = o.f; P.p.Insert(i + 1 + put++, o.q); }   // (two heights at one place: the first)
                    i += put;
                }
        }

        readonly List<Poly> group = new List<Poly>(16);
        /// <summary>What <see cref="Join"/> left because a union would not be convex: the pieces of a grid triangle that carry
        /// one material and one texture and lie in one plane, one outline. The widest piece first: its plane is the best known.
        /// (Tried over the whole mouth, across the grid's lines: a tenth fewer triangles, but 18 of 900 mouths rode worse.)</summary>
        void Outline(List<Poly> ps)
        {
            Span<double> c = stackalloc double[9]; order.Clear(); foreach (var P in ps) if (P.tol > 0 && P.flat && P.kind != 2) { P.size = Math.Abs(Area(P.p)); order.Add(P); }
            if (order.Count < 2) return;
            order.Sort((x, y) => y.size.CompareTo(x.size)); ps.RemoveAll(q => q.tol > 0 && q.flat && q.kind != 2);
            for (int i = 0; i < order.Count; i++)
            {
                var P = order[i]; if (P == null) continue;
                if (!Fit(P, c)) { ps.Add(P); continue; }
                double sg = Area(P.p); group.Clear(); group.Add(P); double v0 = P.v0, v1 = P.v1, a0 = P.a0, a1 = P.a1;
                for (bool more = true; more;)
                {
                    more = false;
                    for (int j = i + 1; j < order.Count; j++)
                    {
                        var Q = order[j]; if (Q == null || Q.slot != P.slot || Q.kind != P.kind || Q.v0 > v1 + 1e-6 || Q.v1 < v0 - 1e-6 || Q.a0 > a1 + 1e-6 || Q.a1 < a0 - 1e-6 || Area(Q.p) * sg <= 0) continue;
                        bool one = true; double tol = Math.Min(P.tol, Q.tol);
                        foreach (var x in Q.p) if (Math.Abs(c[0] + c[1] * x.v + c[2] * x.a - x.y) > tol || Math.Abs(c[3] + c[4] * x.v + c[5] * x.a - x.s) > 0.01 || Math.Abs(c[6] + c[7] * x.v + c[8] * x.a - x.t) > 0.01) { one = false; break; }
                        if (!one) continue;
                        group.Add(Q); order[j] = null; more = true; v0 = Math.Min(v0, Q.v0); v1 = Math.Max(v1, Q.v1); a0 = Math.Min(a0, Q.a0); a1 = Math.Max(a1, Q.a1);
                    }
                }
                Whole(group, ps, 0);
            }
        }
        /// <summary>One outline of the group; where it is not a simple one (a hole, a waist of one point) the group in halves.</summary>
        void Whole(List<Poly> g, List<Poly> into, int depth)
        {
            if (g.Count == 1) { into.Add(g[0]); return; }
            var first = g[0]; Unite(g);
            if (!ReferenceEquals(g[0], first)) { foreach (var q in g) { q.outside = true; into.Add(q); } return; }
            if (depth > 5) { into.AddRange(g); return; }
            double v0 = double.MaxValue, v1 = double.MinValue, a0 = double.MaxValue, a1 = double.MinValue; foreach (var q in g) { v0 = Math.Min(v0, q.v0); v1 = Math.Max(v1, q.v1); a0 = Math.Min(a0, q.a0); a1 = Math.Max(a1, q.a1); }
            bool byV = v1 - v0 > a1 - a0; g.Sort((x, y) => byV ? (x.v0 + x.v1).CompareTo(y.v0 + y.v1) : (x.a0 + x.a1).CompareTo(y.a0 + y.a1));
            int h = g.Count / 2; Whole(g.GetRange(0, h), into, depth + 1); Whole(g.GetRange(h, g.Count - h), into, depth + 1);
        }
        readonly List<Poly> order = new List<Poly>(512);

        readonly List<V> uPt = new List<V>(48); readonly List<(int a, int b)> uEdge = new List<(int a, int b)>(64); readonly List<Poly> uLoop = new List<Poly>(4);
        /// <summary>What is left of one triangle outside the rectangle, cut into convex pieces along the rectangle's lines run
        /// on: put together again, without the corners those lines made on the triangle's own sides (its neighbour out there
        /// is not cut). Left in pieces where that is not one simple outline.</summary>
        void Unite(List<Poly> ps)
        {
            const double Same = 2e-5; uPt.Clear(); uEdge.Clear(); uLoop.Clear();
            int Pt(in V q) { for (int i = 0; i < uPt.Count; i++) if (Math.Abs(uPt[i].v - q.v) < Same && Math.Abs(uPt[i].a - q.a) < Same) return i; uPt.Add(q); return uPt.Count - 1; }
            double sg = 0; foreach (var P in ps) { double ar = Area(P.p); if (Math.Abs(ar) < 1e-9) continue; if (sg == 0) sg = ar > 0 ? 1 : -1; foreach (var q in P.p) Pt(q); }
            if (sg == 0) return;
            foreach (var P in ps)
            {
                int n = P.p.Count; if (Math.Abs(Area(P.p)) < 1e-9) continue;
                for (int i = 0; i < n; i++)
                {
                    int u = Pt(P.p[i]), w = Pt(P.p[i + 1 < n ? i + 1 : 0]); if (u == w) continue;
                    // the side, by every point on it
                    onSide.Clear(); var a = uPt[u]; var b = uPt[w]; double dv = b.v - a.v, da = b.a - a.a, l2 = dv * dv + da * da, l = Math.Sqrt(l2);
                    for (int k = 0; k < uPt.Count; k++)
                    {
                        if (k == u || k == w) continue; var c = uPt[k]; double f = ((c.v - a.v) * dv + (c.a - a.a) * da) / l2; if (f <= 0 || f >= 1) continue;
                        if (Math.Abs((c.v - a.v) * da - (c.a - a.a) * dv) / l < Same) onSide.Add((f, new V { v = k }));
                    }
                    if (onSide.Count > 1) onSide.Sort((x, y) => x.f.CompareTo(y.f));
                    int at = u; foreach (var o in onSide) { Side(at, (int)o.q.v); at = (int)o.q.v; }
                    Side(at, w);
                }
            }
            void Side(int a, int b) { for (int i = 0; i < uEdge.Count; i++) if (uEdge[i].a == b && uEdge[i].b == a) { uEdge.RemoveAt(i); return; } uEdge.Add((a, b)); }
            while (uEdge.Count > 0)
            {
                var L = ps[0].Like(); int from = uEdge[0].a, at = uEdge[0].b; L.p.Add(uPt[from]); uEdge.RemoveAt(0);
                while (at != from)
                {
                    int e = -1; double best = double.MaxValue; var here = uPt[at]; var prev = L.p[L.p.Count - 1];
                    for (int i = 0; i < uEdge.Count; i++)
                    {
                        if (uEdge[i].a != at) continue; var nx = uPt[uEdge[i].b];
                        double ux = here.v - prev.v, uz = here.a - prev.a, wx = nx.v - here.v, wz = nx.a - here.a, turn = -sg * Math.Atan2(ux * wz - uz * wx, ux * wx + uz * wz);
                        if (turn < best) { best = turn; e = i; }   // (a waist of one point: the way that keeps to the same side of it)
                    }
                    if (e < 0) return;   // no way on: the pieces stay
                    L.p.Add(uPt[at]); at = uEdge[e].b; uEdge.RemoveAt(e);
                }
                for (int i = 0; i < L.p.Count && L.p.Count > 3;)
                {
                    int n = L.p.Count; var o = L.p[(i + n - 1) % n]; var q = L.p[i]; var b = L.p[(i + 1) % n]; double l = Math.Sqrt((b.v - o.v) * (b.v - o.v) + (b.a - o.a) * (b.a - o.a));
                    if (l > 1e-9 && Math.Abs((q.v - o.v) * (b.a - o.a) - (q.a - o.a) * (b.v - o.v)) / l < Same && (q.v - o.v) * (q.v - b.v) + (q.a - o.a) * (q.a - b.a) < 0) L.p.RemoveAt(i); else i++;
                }
                if (L.p.Count < 3 || Area(L.p) * sg <= 0) return;   // the rectangle lies inside the triangle: the pieces stay
                L.Box(); uLoop.Add(L);
            }
            if (uLoop.Count == 0) return;
            double was = 0, now = 0; foreach (var P in ps) was += Math.Abs(Area(P.p)); foreach (var P in uLoop) now += Math.Abs(Area(P.p));
            if (Math.Abs(was - now) > 1e-4 * was + 1e-6) return;
            ps.Clear(); ps.AddRange(uLoop);
        }

        readonly List<int> ring = new List<int>(32);
        /// <summary>A piece with corners along its sides, as triangles: ears, the best shaped first, never one that would leave
        /// corners in one line behind.</summary>
        void EmitSheet(Poly P, List<Tri> into)
        {
            var p = P.p; int n = p.Count; if (n < 3) return; if (n == 3) { Emit(P, into); return; }
            ring.Clear(); for (int i = 0; i < n; i++) ring.Add(i);
            double left = Math.Abs(Area(p)), sg = Area(p) >= 0 ? 1 : -1;
            while (ring.Count >= 3)
            {
                int m = ring.Count, bi = -1; double best = -10, bArea = 0;
                for (int i = 0; i < m; i++)
                {
                    var a = p[ring[(i + m - 1) % m]]; var b = p[ring[i]]; var c = p[ring[(i + 1) % m]];
                    double ar = 0.5 * sg * ((b.v - a.v) * (c.a - a.a) - (c.v - a.v) * (b.a - a.a)); if (ar < 1e-9) continue;
                    double e0 = (b.v - a.v) * (b.v - a.v) + (b.a - a.a) * (b.a - a.a), e1 = (c.v - b.v) * (c.v - b.v) + (c.a - b.a) * (c.a - b.a), e2 = (a.v - c.v) * (a.v - c.v) + (a.a - c.a) * (a.a - c.a);
                    double q = ar / Math.Max(e0, Math.Max(e1, e2)); if (m > 3 && left - ar < 1e-7) q -= 5;   // the last resort: it would leave only corners in one line
                    if (q > best && !(P.outside && EarHolds(p, a, b, c, i, m, sg))) { best = q; bi = i; bArea = ar; }
                }
                if (bi < 0) break;
                Put3(P, p[ring[(bi + m - 1) % m]], p[ring[bi]], p[ring[(bi + 1) % m]], into);
                left -= bArea; ring.RemoveAt(bi);
            }
        }

        /// <summary>Does the ear hold another corner of the ring (an outline that is not convex)?</summary>
        bool EarHolds(List<V> p, in V a, in V b, in V c, int i, int m, double sg)
        {
            static double X(in V o, in V u, in V q) => (u.v - o.v) * (q.a - o.a) - (u.a - o.a) * (q.v - o.v);
            for (int k = 2; k < m - 1; k++)
            {
                var q = p[ring[(i + k) % m]];
                if (sg * X(a, b, q) > 1e-9 && sg * X(b, c, q) > 1e-9 && sg * X(c, a, q) > -1e-9) return true;
            }
            return false;
        }

        void Emit(Poly P, List<Tri> into)
        {
            int n = P.p.Count; if (n < 3) return;
            for (int i = 1; i + 1 < n; i++)
            {
                Put3(P, P.p[0], P.p[i], P.p[i + 1], into);
            }
        }

        void Put3(Poly P, in V a, in V b, in V c, List<Tri> into)
        {
            // a sliver without area
            double ux = b.v - a.v, uy = b.y - a.y, uz = b.a - a.a, wx = c.v - a.v, wy = c.y - a.y, wz = c.a - a.a;
            double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
            if (cx * cx + cy * cy + cz * cz < 1e-13) return;
            into.Add(new Tri { a = ToTile(a), b = ToTile(b), c = ToTile(c), slot = P.slot, kind = P.kind,
                               ua = new Vector2((float)a.s, (float)a.t), ub = new Vector2((float)b.s, (float)b.t), uc = new Vector2((float)c.s, (float)c.t) }); piecesOut++;
        }
    }
}

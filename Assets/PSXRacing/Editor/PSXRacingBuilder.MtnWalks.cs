using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MOUNTAIN TOWN'S SIDEWALKS AND LAWN EDGES (bldgmtn, 2026-12-21 night). TOWN 3 only (PSX_STAGETOWN3=0: as before).
    ///
    /// THE FAULT: the sidewalk was laid panel by panel wherever the 3 m keep-out mask was free, and that mask holds 6 m round every building:
    /// so the walk stopped before each row of shops and went on in the empty stretch between two rows - short loose slabs leading nowhere.
    /// Now a sidewalk runs along the street from door to door or is not there: past every shop front (narrowed where a shop's own board
    /// walk comes to the kerb: that is the walk there), open only for side roads and lots, begun and ended at a shop; a stretch that does
    /// not join two fronts is not laid, unless it runs on for 100 m or more (the beach and the lake front). Between the walk and a shop's step the forecourt is paved, or, where it is
    /// deep, crossed by a path to the door.
    ///
    /// The mown grass: a patch under 0.05 ha is left to the ground, and a lawn's edge is an uneven line and not the 3 m cells' straight cuts.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        class T3Front { public Vector3 a, c, outN; public float deck, st; public int side; public Vector3[] ring; }
        static readonly List<T3Front> t3wFronts = new List<T3Front>();
        /// <summary>Everything a walk may not run into: footprints, and the board walks and porches before them.</summary>
        static readonly List<Vector3[]> t3wSolid = new List<Vector3[]>();
        /// <summary>Forecourts laid (no lawn over them).</summary>
        static readonly List<Vector3[]> t3wPaved = new List<Vector3[]>();

        static readonly System.Text.StringBuilder t3wDebug = new System.Text.StringBuilder();
        static void T3wReset() { t3wFronts.Clear(); t3wSolid.Clear(); t3wPaved.Clear(); }
        static void T3wSolid(List<Vector3> ring) => t3wSolid.Add(ring.ToArray());
        /// <summary>A shop's street front: its wall from a to c, and how far its board walk or porch comes out of it.</summary>
        static void T3wFront(List<Vector3> ring, Vector3 a, Vector3 c, Vector3 outN, float deck, float st, int side, bool shop)
        {
            if (deck > 0.05f) t3wSolid.Add(new[] { a, a + outN * deck, c + outN * deck, c });
            if (shop) t3wFronts.Add(new T3Front { a = a, c = c, outN = outN, deck = deck, st = st, side = side, ring = ring.ToArray() });
        }
        static bool T3wIn(List<Vector3[]> l, float x, float z) { foreach (var r in l) if (MsInRing(r, x, z)) return true; return false; }

        /// <summary>The sidewalks of the town's street fronts (metres from-to along the route), and the forecourts.</summary>
        static string Town3Walks(List<Vector3> pts, TownBuf buf, (float, float)[] zones)
        {
            float halfW = RoadWidth * 0.5f, e0 = halfW + 0.95f, e1 = halfW + 2.75f;
            const float Lift = 0.05f, Slab = 1.9f; const int Sub = 2;
            int runs = 0, panels = 0, dropped = 0, courts = 0; float metres = 0f;
            foreach (float side in new[] { -1f, 1f })
            {
                int n = pts.Count; var walkOut = new float[n];
                foreach (var (from, to) in zones)
                {
                    int a = StationAt(from), z = StationAt(to), m = z - a; if (m < 3) continue;
                    // each panel: 0 no walk here, 1 a walk (its outer edge), 2 a shop's own board walk is the walk, 3 a side road or a lot's mouth
                    var state = new int[m]; var wide = new float[m]; var door = new int[m];
                    Vector3 At(float s, float e) { int i = Mathf.Clamp(Mathf.FloorToInt(s), 0, n - 2); float t = Mathf.Clamp01(s - i); return Vector3.Lerp(pts[i] + RightAt(pts, i) * (side * e), pts[i + 1] + RightAt(pts, i + 1) * (side * e), t); }
                    for (int k = 0; k < m; k++)
                    {
                        int i = a + k; wide[k] = e1;
                        if (WalledNear(i, side, 1) || BridgeAt(i * Spacing) > 0f || BridgeAt((i + 1) * Spacing) > 0f) continue;
                        bool road = false, solid = false; float reach = e1;
                        for (int q = 0; q <= 4 && !road; q++)
                        {
                            Vector3 p = At(i + q * 0.25f, (e0 + e1) * 0.5f); if (OnWorldRoad(p.x, p.z, 0.4f) || (WorldKeepBits(p.x, p.z) & 1) != 0) road = true;
                            for (float e = e0; e <= e1 + 0.11f; e += 0.15f) { Vector3 r = At(i + q * 0.25f, e); if (T3wIn(t3wSolid, r.x, r.z)) { reach = Mathf.Min(reach, e - 0.12f); solid = true; break; } }
                        }
                        if (road) { state[k] = 3; continue; }
                        if (solid && reach - e0 < 0.85f) { state[k] = 2; continue; }
                        // the shoulder falls away: no walk
                        Vector3 h0 = At(i + 0.5f, e0), h1 = At(i + 0.5f, reach); if (Mathf.Abs(DrapeY(h0.x, h0.z) - DrapeY(h1.x, h1.z)) > 0.5f) continue;
                        state[k] = 1; wide[k] = reach;
                    }
                    for (int k = 0; k < m; k++) { if (k % 50 == 0) t3wDebug.Append($"\n{(side < 0 ? "L" : "R")} {(a + k) * Spacing:0} "); t3wDebug.Append(state[k]); }
                    // the doors: every shop front within 15 m of the road's edge on this side
                    int id = 0;
                    foreach (var f in t3wFronts)
                    {
                        id++; float lo = float.MaxValue, hi = float.MinValue; bool near = false;
                        for (int q = 0; q <= 4; q++)
                        {
                            Vector3 p = Vector3.Lerp(f.a, f.c, q / 4f) + f.outN * f.deck; if (!StageCorridor(p.x, p.z, halfW + 15f, out RoadFoot rf)) continue;
                            Vector3 r = At(rf.station, halfW + 1f), l = At(rf.station, -halfW - 1f); if ((r - p).sqrMagnitude > (l - p).sqrMagnitude) continue;   // the other side of the street
                            near = true; lo = Mathf.Min(lo, rf.station); hi = Mathf.Max(hi, rf.station);
                        }
                        if (!near) continue;
                        for (int k = Mathf.Max(0, Mathf.FloorToInt(lo) - a); k <= Mathf.Min(m - 1, Mathf.FloorToInt(hi) - a); k++) if (door[k] == 0) door[k] = id;
                    }
                    // stretches: walk or board walk, over side roads and lots (their corners with them) up to 28 m wide
                    int gapMax = Mathf.CeilToInt(28f / Spacing);
                    for (int k = 0; k < m;)
                    {
                        if (state[k] != 1 && state[k] != 2) { k++; continue; }
                        int k0 = k, last = k, gap = 0;
                        for (; k < m; k++) { if (state[k] == 1 || state[k] == 2) { last = k; gap = 0; } else if (state[k] == 3 && ++gap <= gapMax) { } else break; }
                        // from the first door to the last, and two fronts at least
                        int d0 = -1, d1 = -1; var seen = new HashSet<int>();
                        for (int q = k0; q <= last; q++) if (door[q] != 0) { if (d0 < 0) d0 = q; d1 = q; seen.Add(door[q]); }
                        // (the walk along the beach and the lake: no doors, but 100 m and more without a break - it runs its whole length)
                        if (seen.Count < 2) { if ((last - k0 + 1) * Spacing < 100f) { dropped++; continue; } d0 = k0; d1 = last; }
                        d0 = Mathf.Max(k0, d0 - 1); d1 = Mathf.Min(last, d1 + 1);
                        // a piece between two openings shorter than two panels, with no door on it, is one of the loose slabs again
                        for (int q = d0; q <= d1;)
                        {
                            if (state[q] != 1) { q++; continue; }
                            int s0 = q; while (q <= d1 && state[q] == 1) q++;
                            bool hasDoor = false; for (int r = s0; r < q; r++) hasDoor |= door[r] != 0;
                            if (q - s0 < 3 && !hasDoor) for (int r = s0; r < q; r++) state[r] = 3;
                        }
                        runs++;
                        void Stub(int i, float ta, float tb, float wd, float v, float PL, bool capA, bool capB)
                        {
                            Vector3 Pt(float t, float e) { Vector3 p = At(i + t, e); p.y = DrapeY(p.x, p.z) + Lift; return p; }
                            Vector3 A = Pt(ta, e0), B = Pt(tb, e0), C = Pt(tb, wd), D = Pt(ta, wd), outW = D - A, fw = B - A; outW.y = fw.y = 0f; outW.Normalize(); fw.Normalize(); float vA = v + PL * ta / Slab, vB = v + PL * tb / Slab, wu = (wd - e0) / Slab;
                            MkQuad(buf, "concrete", A, B, C, D, new Vector2(0, vA), new Vector2(0, vB), new Vector2(wu, vB), new Vector2(wu, vA), Vector3.up);
                            void Rim(Vector3 p, Vector3 r, Vector3 want) { Vector3 dn = Vector3.up * 0.22f; float l = Vector3.Distance(p, r) / Slab; MkQuad(buf, "concrete", p - dn, p, r, r - dn, new Vector2(0.52f, 0), new Vector2(0.4f, 0), new Vector2(0.4f, l), new Vector2(0.52f, l), want); }
                            Rim(A, B, -outW); Rim(D, C, outW); if (capA) Rim(A, D, -fw); if (capB) Rim(B, C, fw); metres += PL * (tb - ta);
                        }
                        float along = 0f;
                        for (int q = d0; q <= d1; q++)
                        {
                            int i = a + q; along += Vector3.Distance(pts[i], pts[i + 1]);
                            // a side road's mouth: the walk beside it runs on to 0.4 m from the road's own edge (the 4 m panels left gaps of up to 16 m)
                            if (state[q] == 3)
                            {
                                bool Free(float t) { for (float e = e0; e <= e1 + 0.05f; e += 0.45f) { Vector3 r = At(i + t, e); if (OnWorldRoad(r.x, r.z, 0.4f) || (WorldKeepBits(r.x, r.z) & 1) != 0 || T3wIn(t3wSolid, r.x, r.z)) return false; } return true; }
                                float PL = Vector3.Distance(pts[i], pts[i + 1]);
                                if (q > d0 && state[q - 1] == 1) { float t = 0f; while (t < 0.96f && Free(t + 0.125f)) t += 0.125f; if (t > 0.1f) Stub(i, 0f, t, wide[q - 1], (along - PL) / Slab, PL, false, true); }
                                if (q < d1 && state[q + 1] == 1) { float t = 1f; while (t > 0.04f && Free(t - 0.125f)) t -= 0.125f; if (t < 0.9f) Stub(i, t, 1f, wide[q + 1], (along - PL) / Slab, PL, true, false); }
                                continue;
                            }
                            if (state[q] != 1) continue;
                            // its outer edge at each end: no further out than either neighbour's, so a narrowing is a taper
                            float wA = q > d0 && state[q - 1] == 1 ? Mathf.Min(wide[q], wide[q - 1]) : wide[q], wB = q < d1 && state[q + 1] == 1 ? Mathf.Min(wide[q], wide[q + 1]) : wide[q];
                            walkOut[i] = Mathf.Min(wA, wB); float L = Vector3.Distance(pts[i], pts[i + 1]); metres += L; panels++;
                            for (int u = 0; u < Sub; u++)
                            {
                                float t0 = u / (float)Sub, t1 = (u + 1) / (float)Sub, x0 = Mathf.Lerp(wA, wB, t0), x1 = Mathf.Lerp(wA, wB, t1), v0 = (along - L + L * t0) / Slab, v1 = (along - L + L * t1) / Slab;
                                Vector3 Pt(float t, float e) { Vector3 p = At(i + t, e); p.y = DrapeY(p.x, p.z) + Lift; return p; }
                                Vector3 A = Pt(t0, e0), B = Pt(t1, e0), C = Pt(t1, x1), D = Pt(t0, x0); Vector3 outW = D - A; outW.y = 0f; outW.Normalize(); Vector3 fw = B - A; fw.y = 0f; fw.Normalize();
                                MkQuad(buf, "concrete", A, B, C, D, new Vector2(0, v0), new Vector2(0, v1), new Vector2((x1 - e0) / Slab, v1), new Vector2((x0 - e0) / Slab, v0), Vector3.up);
                                // it has a thickness: the kerb face, the back edge, the ends
                                Vector3 dn = Vector3.up * 0.22f; Vector2 k1 = new Vector2(0.4f, 0.4f);
                                void Edge(Vector3 p, Vector3 r, float l, Vector3 want, float w0 = 0f) => MkQuad(buf, "concrete", p - dn, p, r, r - dn, new Vector2(k1.x + 0.12f, w0), new Vector2(k1.x, w0), new Vector2(k1.x, w0 + l / Slab), new Vector2(k1.x + 0.12f, w0 + l / Slab), want);
                                Edge(A, B, L * 0.5f, -outW, v0); Edge(D, C, L * 0.5f, outW, v0);
                                if (u == 0 && (q == d0 || state[q - 1] != 1)) Edge(A, D, x0 - e0, -fw);
                                if (u == Sub - 1 && (q == d1 || state[q + 1] != 1)) Edge(B, C, x1 - e0, fw);
                            }
                        }
                    }
                }
                // the forecourts: from each shop's step to the walk, one shop's into the next one's; a deep one is a path to the door
                var row = new List<(float st, Vector3 p, Vector3 q, Vector3 o)>();   // the step's edge from p to q along the route, the way out o
                foreach (var f in t3wFronts)
                {
                    Vector3 mid = (f.a + f.c) * 0.5f + f.outN * f.deck; if (!StageCorridor(mid.x, mid.z, halfW + 14f, out RoadFoot mf)) continue;
                    int ms = Mathf.Clamp(Mathf.FloorToInt(mf.station), 0, n - 1); Vector3 rm = RightAt(pts, ms) * side; if (Vector3.Dot(mid - pts[ms], rm) < 0f || walkOut[ms] <= 0f) continue;
                    Vector3 fw = Vector3.Cross(rm, Vector3.up) * side, p = f.a + f.outN * (f.deck - 0.05f), q = f.c + f.outN * (f.deck - 0.05f); if (Vector3.Dot(q - p, fw) < 0f) { var t = p; p = q; q = t; }
                    row.Add((mf.station, p, q, f.outN));
                }
                row.Sort((x, y) => x.st.CompareTo(y.st));
                for (int k = 0; k < row.Count; k++)
                {
                    if (Court(row[k].p, row[k].q, row[k].o, false)) courts++;
                    if (k + 1 < row.Count) { float gap = Vector3.Distance(Flat(row[k].q), Flat(row[k + 1].p)); if (gap > 0.15f && gap < 6.5f) Court(row[k].q, row[k + 1].p, (row[k].o + row[k + 1].o).normalized, true); }
                }
                Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
                // the concrete from the line p-q out to the walk's back edge; true when something was laid
                bool Court(Vector3 p, Vector3 q, Vector3 o, bool filler)
                {
                    float len = Vector3.Distance(Flat(p), Flat(q)); if (!filler && len < 3f) return false; Vector3 dir = (Flat(q) - Flat(p)) / Mathf.Max(0.01f, len);
                    float Reach(Vector3 at) { for (float t = 0f; t <= 11f; t += 0.2f) { Vector3 x = at + o * t; if (StageCorridor(x.x, x.z, halfW + 16f, out RoadFoot w)) { float wo = walkOut[Mathf.Clamp(Mathf.FloorToInt(w.station), 0, n - 1)]; if (wo > 0f && w.d <= wo + 0.02f) return t; } } return -1f; }
                    float deep = Reach((p + q) * 0.5f); if (deep < 0.25f || deep > 9f) return false;
                    if (deep > 4.8f)
                    {
                        if (filler) return false; bool any = false;
                        int np = Mathf.Max(1, Mathf.RoundToInt(len / 8.5f)); for (int k = 0; k < np; k++) { Vector3 m = p + dir * (len * (k + 0.5f) / np); any |= Slab2(m - dir * 1.1f, m + dir * 1.1f, dir, o); }
                        return any;
                    }
                    return Slab2(p, q, dir, o);

                    bool Slab2(Vector3 s0, Vector3 s1, Vector3 dr, Vector3 od)
                    {
                        float L = Vector3.Distance(Flat(s0), Flat(s1)); int nc = Mathf.Max(1, Mathf.RoundToInt(L / Slab)), nr = Mathf.Max(1, Mathf.RoundToInt(deep / 1.6f)); var g = new Vector3[nc + 1, nr + 1];
                        for (int cc = 0; cc <= nc; cc++)
                        {
                            Vector3 p0 = Vector3.Lerp(s0, s1, cc / (float)nc); float reach = Reach(p0); if (reach < 0f) return false;
                            for (int rr = 0; rr <= nr; rr++)
                            {
                                Vector3 x = p0 + od * (reach * rr / nr); if (OnWorldRoad(x.x, x.z, 0.2f) || (WorldKeepBits(x.x, x.z) & 1) != 0) return false;
                                x.y = DrapeY(x.x, x.z) + 0.045f; g[cc, rr] = x; if (rr > 0 && Mathf.Abs(x.y - g[cc, rr - 1].y) > 0.5f * Mathf.Max(0.5f, reach / nr)) return false;
                            }
                        }
                        for (int cc = 0; cc < nc; cc++)
                            for (int rr = 0; rr < nr; rr++)
                            {
                                Vector2 U(int x, int y) => new Vector2(L * x / nc / Slab, deep * y / nr / Slab);
                                MkQuad(buf, "concrete", g[cc, rr], g[cc + 1, rr], g[cc + 1, rr + 1], g[cc, rr + 1], U(cc, rr), U(cc + 1, rr), U(cc + 1, rr + 1), U(cc, rr + 1), Vector3.up);
                            }
                        Vector3 dn2 = Vector3.up * 0.2f; float l1 = deep / nr / Slab;
                        foreach (int cc in new[] { 0, nc }) for (int rr = 0; rr < nr; rr++) MkQuad(buf, "concrete", g[cc, rr] - dn2, g[cc, rr], g[cc, rr + 1], g[cc, rr + 1] - dn2, new Vector2(0.52f, rr * l1), new Vector2(0.4f, rr * l1), new Vector2(0.4f, (rr + 1) * l1), new Vector2(0.52f, (rr + 1) * l1), cc == 0 ? -dr : dr);
                        t3wPaved.Add(new[] { g[0, 0], g[0, nr], g[nc, nr], g[nc, 0] }); return true;
                    }
                }
            }
            if (Environment.GetEnvironmentVariable("T3W_DEBUG") == "1") Log(t3wDebug.ToString());
            return $"{panels} sidewalk panels, {metres:0} m in {runs} stretches from door to door ({dropped} stretches without two shop fronts not laid), {courts} forecourts before {t3wFronts.Count} shop fronts";
        }

        // ------------------------------------------------------------ lawns
        /// <summary>Patches of mown grass smaller than <paramref name="minCells"/> 3 m cells taken out of the lawn mask, and cells under a forecourt.</summary>
        static int T3LawnPatches(byte[] lawn, int minCells)
        {
            int gone = 0, cols = worldKeepCols, rows = worldKeepRows;
            foreach (var p in t3wPaved)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; foreach (var q in p) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.z); z1 = Mathf.Max(z1, q.z); }
                for (int r = Mathf.Max(0, (int)((z0 - worldKeepZ0) / WorldKeepCell) - 1); r <= Mathf.Min(rows - 1, (int)((z1 - worldKeepZ0) / WorldKeepCell) + 1); r++)
                    for (int c = Mathf.Max(0, (int)((x0 - worldKeepX0) / WorldKeepCell) - 1); c <= Mathf.Min(cols - 1, (int)((x1 - worldKeepX0) / WorldKeepCell) + 1); c++)
                    {
                        if (lawn[r * cols + c] == 0) continue; bool hit = false;
                        for (int k = 0; k < 9 && !hit; k++) hit = MsInRing(p, worldKeepX0 + (c + (k % 3) * 0.5f) * WorldKeepCell, worldKeepZ0 + (r + (k / 3) * 0.5f) * WorldKeepCell);
                        if (hit) { lawn[r * cols + c] = 0; gone++; }
                    }
            }
            var seen = new bool[lawn.Length]; var q2 = new Queue<int>(); var part = new List<int>();
            for (int i = 0; i < lawn.Length; i++)
            {
                if (lawn[i] != 1 || seen[i]) continue;
                part.Clear(); q2.Enqueue(i); seen[i] = true;
                while (q2.Count > 0)
                {
                    int k = q2.Dequeue(), c = k % cols, r = k / cols; part.Add(k);
                    for (int d = 0; d < 4; d++)
                    {
                        int c2 = c + (d == 0 ? 1 : d == 1 ? -1 : 0), r2 = r + (d == 2 ? 1 : d == 3 ? -1 : 0); if (c2 < 0 || r2 < 0 || c2 >= cols || r2 >= rows) continue;
                        int j = r2 * cols + c2; if (lawn[j] != 1 || seen[j]) continue; seen[j] = true; q2.Enqueue(j);
                    }
                }
                if (part.Count < minCells) { foreach (int k in part) lawn[k] = 0; gone += part.Count; }
            }
            return gone;
        }

        /// <summary>
        /// The uneven edge of a lawn cell's open side p-q (outward <paramref name="o"/>): grass out to 0.1 - 0.95 m past the straight cut by a
        /// world noise, running to nothing where the side ends (<paramref name="endP"/>, <paramref name="endQ"/>).
        /// </summary>
        static bool T3LawnSteep(float x0, float z0)
        {
            var y = new float[16]; float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 16; i++) { y[i] = DrapeY(x0 + i % 4 * WorldKeepCell / 3f, z0 + i / 4 * WorldKeepCell / 3f); lo = Mathf.Min(lo, y[i]); hi = Mathf.Max(hi, y[i]); }
            if (hi - lo > 2.4f) return true;
            for (int i = 0; i < 16; i++) if (i % 4 < 3 && Mathf.Abs(y[i + 1] - y[i]) > 0.95f || i < 12 && Mathf.Abs(y[i + 4] - y[i]) > 0.95f) return true;
            return false;
        }

        /// <summary>At the foot of a cut bank beside the road: within <paramref name="reach"/> of it, and the ground 2 to 7 m further out stands
        /// 1.1 m or more higher.</summary>
        static bool T3LawnFoot(float x, float z, float reach)
        {
            if (!StageCorridor(x, z, reach, out RoadFoot f)) return false;
            Vector3 o = new Vector3(x, 0, z) - Vector3.Lerp(stageWp[f.s0], stageWp[f.s1], f.t); o.y = 0f; if (o.sqrMagnitude < 0.01f) return true; o.Normalize();
            float y = DrapeY(x, z); for (float t = 2f; t <= 7f; t += 1f) if (DrapeY(x + o.x * t, z + o.z * t) - y > 0.8f + 0.12f * t) return true;
            return false;
        }

        static void T3LawnEdge(TownBuf buf, string key, Vector3 p, Vector3 q, Vector3 o, bool endP, bool endQ)
        {
            const int N = 7; Vector3 pi = Vector3.zero, po = Vector3.zero;
            for (int k = 0; k <= N; k++)
            {
                float t = k / (float)N; Vector3 b = Vector3.Lerp(p, q, t);
                float nz = Mathf.PerlinNoise(b.x * 0.55f + 137.3f, b.z * 0.55f + 41.7f) * 0.65f + Mathf.PerlinNoise(b.x * 2.1f + 11.9f, b.z * 2.1f + 73.1f) * 0.45f;
                float w = Mathf.Lerp(0.08f, 1.0f, Mathf.Clamp01(nz)); if (endP) w *= Mathf.Clamp01(t * 2.4f); if (endQ) w *= Mathf.Clamp01((1f - t) * 2.4f);
                Vector3 i1 = b - o * 0.12f, o1 = b + o * Mathf.Max(0.01f, w); i1.y = DrapeY(i1.x, i1.z) + 0.05f; o1.y = DrapeY(o1.x, o1.z) + 0.025f;
                // up or down a bank it does not go: the edge ends at the cell there
                if (Mathf.Abs(o1.y - i1.y) > 0.6f * (w + 0.12f) + 0.08f) { o1 = b + o * 0.01f; o1.y = i1.y - 0.025f; }
                if (k > 0 && Mathf.Abs(o1.y - po.y) < 0.5f && Mathf.Abs(i1.y - pi.y) < 0.5f) MkQuad(buf, key, pi, po, o1, i1, new Vector2(pi.x / 4f, pi.z / 4f), new Vector2(po.x / 4f, po.z / 4f), new Vector2(o1.x / 4f, o1.z / 4f), new Vector2(i1.x / 4f, i1.z / 4f), Vector3.up);
                pi = i1; po = o1;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  RAISED THINGS KEEP ONE HEIGHT (RAISED, 2026-12-21; PSX_CITY_RAISED2=1, baked, OFF by default).
    //  The owner, 12-04 and in eight messages: "I see many medians and intersections where they rise up and then
    //  they drop down sharply at angles, and everything just looks broken."
    //
    //  THE CAUSE. Every barrier, wall and curbed median ended by going DOWN: a parapet stood on for 20 m past its
    //  bridge and then sloped from 0.95 m to a curb in 8 m; a median barrier, a gore's nose and a barrier the
    //  concrete gate cut did the same; a guardrail dived into the ground over 2.5 m; a curbed median ramped to
    //  nothing in 1.5 m at every stop, and faded out and in where its width wavered about 12 m. Each was a rule
    //  against a square end facing traffic, and together they are what he describes.
    //
    //  WHAT A REAL ROAD DOES (NCDOT Roadway Standard Drawings 862, 876, 852; AASHTO Roadside Design Guide 5 to 8):
    //  the height never changes; the END changes. A bridge's parapet stops at the bridge and a W-beam guardrail is
    //  bolted to its face; a guardrail keeps its 31 in to its end terminal, a head with a striped plate, flared off
    //  the road; a concrete barrier's end in the open stands behind a crash cushion as high as it is; a gore's two
    //  parapets run together at one height with a cushion before them; a median curb keeps 6 in all the way round a
    //  rounded nose.
    //
    //  Parts (PSX_CITY_RAISED2_OFF=<letters> leaves some out, for the A/B):
    //    W  a structure's approach is guardrail bolted to the parapet, not 20 m of wall and an 8 m slope
    //    L  a guardrail's end is level, with a terminal head
    //    J  a concrete barrier's end is level, with a crash cushion
    //    N  a gore's nose is level, with a crash cushion
    //    K  a curbed median is one kind and one height, with rounded noses (CityMeshes.CurbMedian.cs)
    //    C  a cut's retaining wall ends in a concrete return, not in an upright face of grass
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_RAISED2=1. Not readonly: the census and the shots build both in one run.</summary>
        public static bool Raised2On = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED2") == "1";
        static readonly string r2Off = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED2_OFF") ?? "";
        static bool R2(char part) => Raised2On && r2Off.IndexOf(part) < 0;

        /// <summary>For the census: what the parts did since the counters were cleared.</summary>
        public static int R2BeamSpans, R2Heads, R2Cushions, R2LevelWallEnds, R2NoseCushions; public static float R2BeamM;
        /// <summary>Null in a build. A census that sets it gets every new end: what, where (world), whose edge.</summary>
        public static List<(string what, Vector3 at, int edge)> R2Places;

        /// <summary>How far a guardrail runs on along the parapet it is bolted to; its terminal head; the end's flare.</summary>
        const float R2LapM = 1.6f, R2HeadL = 0.62f, R2HeadW = 0.36f, R2HeadH = 0.50f, R2EndOutM = 0.4f, R2EndOutLenM = 9f, R2WallReachM = 25f;
        /// <summary>The crash cushion: its length, half width at the barrier and at its nose, and its height
        /// (a QuadGuard's: 32 in, the barrier's own).</summary>
        const float R2CushionM = 4.8f, R2CushionHalf = 0.32f, R2CushionNoseHalf = 0.26f, R2CushionH = 0.80f, R2CushionMinM = 2.4f;

        // ---- W: which of a structure's approach is guardrail ---------------------------
        static CityMap.Edge r2Edge;
        static readonly List<bool> r2WallL = new List<bool>(64), r2WallR = new List<bool>(64);
        /// <summary>Per section: metres to a level end that a cushion stands before (NaN: none near).</summary>
        static readonly List<float> r2EndL = new List<float>(64), r2EndR = new List<float>(64);
        static List<float> R2End(int side) => side < 0 ? r2EndL : r2EndR;

        static void R2Reset(CityMap.Edge e, int n)
        {
            r2Edge = e;
            r2WallL.Clear(); r2WallR.Clear(); r2EndL.Clear(); r2EndR.Clear();
            for (int k = 0; k < n; k++) { r2WallL.Add(false); r2WallR.Add(false); r2EndL.Add(float.NaN); r2EndR.Add(float.NaN); }
        }

        /// <summary>
        /// The grounded rails that stay CONCRETE: a stretch that hands over to a concrete barrier, a retaining wall or
        /// a union's median at either end (the wall carries on into it at full height: a freeway's concrete median
        /// ties into the bridge's parapet), and the ground between two structures that share one wall (DeckJoinSpan).
        /// Decided from the span flags inside the flag window, as the runs are.
        /// </summary>
        static void R2MarkWalls()
        {
            int n = sections.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                var w = side < 0 ? r2WallL : r2WallR;
                for (int k = 0; k < w.Count; k++) w[k] = false;
                bool G(int k) => k >= 1 && k < n && spanFlags[k][side].rail && !spanFlags[k].elev;
                for (int i = 1; i < n;)
                {
                    if (!G(i)) { i++; continue; }
                    int j = i;
                    while (G(j)) j++;
                    bool all = side > 0 && r2Edge != null && Barriered(r2Edge) && ConcreteMedian(r2Edge);
                    for (int k = i; k < j; k++) w[k] = all || (deckJoin.Count > 0 && DeckJoinSpan(sections[k - 1].s, sections[k].s));
                    for (int q = 0; q < 2 && !all; q++)
                    {
                        int x = q == 0 ? i - 1 : j;
                        if (x < 1 || x >= n) continue;
                        var s = spanFlags[x][side];
                        if (!s.median && !s.cut && !s.union) continue;
                        // (no further than this from the hand-over: a tile knows FlagReachM round it, so every tile reads the same)
                        for (int k = q == 0 ? i : j - 1; k >= i && k < j; k += q == 0 ? 1 : -1)
                        {
                            if (Mathf.Abs((q == 0 ? sections[k - 1].s : sections[k].s) - (q == 0 ? sections[i - 1].s : sections[j - 1].s)) > R2WallReachM) break;
                            w[k] = true;
                        }
                    }
                    i = j;
                }
            }
        }

        /// <summary>A grounded rail span that is guardrail on posts: every one that is not on a retaining face, in a
        /// squeeze strip or part of a wall that carries on (R2MarkWalls).</summary>
        static bool R2BeamEligible(int i, int side)
        {
            int n = sections.Count;
            if (i < 1 || i >= n) return false;
            var f = spanFlags[i]; var sf = f[side];
            if (!sf.rail || f.elev || sf.retain || f.wedge || f.skip || sf.gap || sf.union || !f.decided) return false;
            if ((side < 0 ? wbConcL : wbConcR)[i]) return false;
            var A = sections[i - 1]; var B = sections[i];
            if (A.Strip(side) >= 0f || B.Strip(side) >= 0f || A.collapsed || B.collapsed) return false;
            return !(side < 0 ? r2WallL : r2WallR)[i];
        }

        /// <summary>Where a guardrail meets the wall it is bolted to, the wall is closed there at full height (nothing
        /// is sloped: the beam laps its face, EmitGuardRun).</summary>
        static void R2HandOvers(int w0, int w1)
        {
            int n = sections.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                var run = WbRun(side);
                for (int k = Mathf.Max(1, w0); k <= Mathf.Min(n - 2, w1); k++)
                {
                    var fl = spanFlags[k]; var fr = spanFlags[k + 1];
                    if (!fl.decided || !fr.decided || !fl[side].rail || !fr[side].rail || run[k] == run[k + 1]) continue;
                    int conc = run[k] ? k + 1 : k;
                    var fc = spanFlags[conc]; var sc = fc[side];
                    if (conc == k) sc.capEnd = true; else sc.capStart = true;
                    fc[side] = sc; spanFlags[conc] = fc;
                }
            }
        }

        // ---- L: the ends of a wall on the ground -------------------------------------
        /// <summary>
        /// A concrete rail's grounded run end (a W-beam run's is PlanWBeamRunEnd's). It keeps its height to its end:
        /// with room past it a guardrail is bolted to its face and runs on to its terminal; with none, and nothing
        /// but a retaining face to guard, it stops square at its end post; else a cushion stands before it, inside
        /// its own run. True: planned here.
        /// </summary>
        static bool R2PlanWallEnd(int side, int k, int dir, int how, float room, bool overDrop, TileMeshes count)
        {
            if (!R2('L') || how == EndConnect) return false;
            int n = sections.Count;
            bool beam = how == EndWBeam || (how == EndSloped && room >= 7f);
            if (beam)
            {
                // the lead-in's own lists: metres from the wall's end, shrunk to the room there is
                float shrink = Mathf.Max(1f, WBeamLenM / Mathf.Max(1f, room));
                var wb = WbList(side, dir);
                for (int q = k; q >= 0 && q < n; q += dir)
                {
                    float u = Mathf.Abs(sections[q].s - sections[k].s) * shrink;
                    wb[q] = u;
                    if (u >= WBeamLenM) break;
                }
                // ...and back along the wall it is bolted to
                for (int q = k - dir; q >= 0 && q < n; q -= dir)
                {
                    float u = -Mathf.Abs(sections[q].s - sections[k].s);
                    wb[q] = u;
                    if (u <= -R2LapM) break;
                }
                if (count != null) count.railEndsWBeam++;
                return true;
            }
            if (overDrop) { if (count != null) count.railEndsKept++; R2LevelWallEnds++; return true; }
            R2MarkEnd(side, k, dir, KindRail);
            if (count != null) count.railEndsInside++;
            return true;
        }

        static readonly HashSet<int> r2Segs = new HashSet<int>();
        /// <summary>
        /// Does traffic run AT this end? A cushion stands only there: an end the traffic leaves behind it (the wall's far
        /// end on a one-way carriageway, the wall between two decks where they merge) stands square on real roads. Asked
        /// of the map: a road beside the end, or past it, whose travel runs against <paramref name="outw"/> (off the end).
        /// </summary>
        static bool R2Facing(Vector2 tip, float y, Vector2 outw)
        {
            var map = CityMap.Get();
            if (map == null || outw.sqrMagnitude < 1e-6f) return true;
            outw.Normalize();
            const float AheadM = 6f, BesideM = 5f;
            var q = tip + outw * AheadM;
            float r = CityElevation.MaxCorridorHalf + BesideM;
            r2Segs.Clear();
            map.EdgeSegsInRect(q - Vector2.one * r, q + Vector2.one * r, r2Segs);
            foreach (int packed in r2Segs)
            {
                var e = map.edges[packed >> 12];
                if (e.tunnel) continue;
                int si = packed & 0xFFF;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float l2 = d.sqrMagnitude;
                if (l2 < 1e-6f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, d) / l2);
                if (Vector2.Distance(q, a + d * t) > e.HalfMax + BesideM) continue;
                float run = Vector2.Dot(d / Mathf.Sqrt(l2), outw);
                if (e.oneway ? run > -0.4f : Mathf.Abs(run) < 0.4f) continue;
                float s = e.s[si] + t * Mathf.Sqrt(l2);
                if (Mathf.Abs(e.YAt(s) - y) < 3f) return true;
            }
            return false;
        }

        /// <summary>Marks the metres to a barrier's level end over its last sections: the last R2CushionM of it is a
        /// crash cushion (R2EndCut). dir: from the barrier out over its end. A run too short for one keeps a plain end.</summary>
        static void R2MarkEnd(int side, int k, int dir, int kind)
        {
            int n = sections.Count;
            int KindAt(int i)
            {
                if (i < 1 || i >= n) return KindNone;
                var s = spanFlags[i][side];
                return s.rail ? KindRail : s.cut ? KindCut : s.median ? KindMedian : KindNone;
            }
            float run = 0f;
            for (int j = k; ; j -= dir)
            {
                run = Mathf.Abs(sections[j].s - sections[k].s);
                int sp = dir > 0 ? j : j + 1;
                if (sp < 1 || sp >= n || KindAt(sp) != kind) break;
                if (run >= 2f * R2CushionM + 1f) break;
            }
            {
                // (the end the traffic leaves behind it stands square)
                var ed = sections[k].Edge(side); var tn = r2Edge != null ? r2Edge.TangentAt(sections[k].s) : Vector2.zero;
                if (run < R2CushionM + 1.5f || !R2Facing(new Vector2(ed.x + tileOrigin.x, ed.z + tileOrigin.z), ed.y, tn * dir)) { R2LevelWallEnds++; return; }
            }
            var l = R2End(side);
            for (int j = k; j >= 0 && j < n; j -= dir)
            {
                float d = Mathf.Abs(sections[j].s - sections[k].s);
                l[j] = float.IsNaN(l[j]) ? d : Mathf.Min(l[j], d);
                if (d > R2CushionM) break;
                int sp = dir > 0 ? j : j + 1;
                if (sp < 1 || sp >= n || KindAt(sp) != kind) break;
            }
        }

        /// <summary>The share t0..t1 of span <paramref name="i"/> that is barrier where a cushion ends the run (false:
        /// none of it). cutA / cutB: it stops there against the cushion.</summary>
        static bool R2EndCut(int side, int i, out float t0, out float t1, out bool cutA, out bool cutB)
        {
            t0 = 0f; t1 = 1f; cutA = cutB = false;
            if (!Raised2On) return true;
            var l = R2End(side);
            if (i < 1 || i >= l.Count) return true;
            float a = l[i - 1], b = l[i];
            if (float.IsNaN(a) || float.IsNaN(b) || Mathf.Abs(a - b) < 1e-4f) return true;
            if (a >= R2CushionM - 1e-3f && b >= R2CushionM - 1e-3f) return true;
            if (a < R2CushionM && b < R2CushionM) return false;
            float t = (R2CushionM - a) / (b - a);
            if (a < b) { t0 = Mathf.Clamp01(t); cutA = true; } else { t1 = Mathf.Clamp01(t); cutB = true; }
            return t1 - t0 > 1e-3f;
        }

        /// <summary>The cushion of a run that ends at span <paramref name="i"/>'s start or end (drawn by the span that
        /// holds the end): from R2CushionM back along the run to its end. <paramref name="lat"/>: the barrier's centre
        /// line, metres outward from the drawn edge.</summary>
        static void R2SpanCushion(int side, int i, float lat)
        {
            var l = R2End(side);
            if (i < 1 || i >= l.Count) return;
            for (int end = 0; end < 2; end++)
            {
                int k = end == 0 ? i - 1 : i;
                if (float.IsNaN(l[k]) || l[k] > 1e-3f || float.IsNaN(l[end == 0 ? i : i - 1])) continue;
                Vector3 P(int j) => sections[j].Edge(side) + Flat(sections[j].Out(side)) * lat;
                int dir = end == 0 ? 1 : -1;   // back into the run
                Vector3 tip = P(k), back = tip;
                for (int j = k; ; j += dir)
                {
                    int q = j + dir;
                    if (q < 0 || q >= sections.Count || float.IsNaN(l[q])) break;
                    if (l[q] >= R2CushionM) { back = Vector3.Lerp(P(j), P(q), (R2CushionM - l[j]) / Mathf.Max(1e-3f, l[q] - l[j])); break; }
                    back = P(q);
                }
                R2Cushion(back, tip);
            }
        }

        // ---- the drawn pieces -------------------------------------------------------
        /// <summary>
        /// A CRASH CUSHION between <paramref name="back"/> (the barrier's end) and <paramref name="tip"/> (its nose,
        /// toward the traffic), tile-local, on the pavement: four telescoping bays of galvanized fender panels at the
        /// barrier's own height, and a rounded nose with the yellow and black plate. Closed; its collider is the drawn
        /// box, narrowing to the nose, so a car that meets it off centre slides past.
        /// </summary>
        static void R2Cushion(Vector3 back, Vector3 tip)
        {
            var d = new Vector3(tip.x - back.x, 0f, tip.z - back.z);
            float L = d.magnitude;
            if (L < 1f) return;
            d /= L;
            var r = new Vector3(d.z, 0f, -d.x);
            var bk = structBucket;
            Vector3 At(float t) => Vector3.Lerp(back, tip, t);
            float noseM = Mathf.Min(0.42f, 0.2f * L), tn = 1f - noseM / L;
            int bays = Mathf.Clamp(Mathf.RoundToInt(L * tn / 1.1f), 2, 5);
            float Half(float t) => Mathf.Lerp(R2CushionHalf, R2CushionNoseHalf, t);
            float gu0 = CellGalv0, gu1 = CellGalv1;
            for (int q = 0; q < bays; q++)
            {
                float t0 = tn * q / bays, t1 = tn * (q + 1) / bays;
                Vector3 p0 = At(t0), p1 = At(t1);
                float h0 = Half(t0) + 0.02f, h1 = Half(t0) - 0.01f;   // each bay laps over the one before it
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 a = p0 + r * (s * h0), b = p1 + r * (s * h1);
                    // two fender panels, one over the other, and the dark gap at the foot closed by the pad's face
                    float y1 = 0.42f;
                    for (int m = 0; m < 2; m++)
                    {
                        float lo = m == 0 ? 0.02f : y1, hi = m == 0 ? y1 : R2CushionH;
                        float v0 = Mathf.Lerp(BandMisc0, BandMisc1, m == 0 ? 0.05f : 0.5f), v1 = Mathf.Lerp(BandMisc0, BandMisc1, m == 0 ? 0.5f : 0.95f);
                        float outw = m == 0 ? 0f : 0.015f;
                        var o = r * (s * outw);
                        bk.Face(a + o + Vector3.up * lo, a + o + Vector3.up * hi, b + o + Vector3.up * hi, b + o + Vector3.up * lo, r * s,
                                new Vector2(gu0, v0), new Vector2(gu0, v1), new Vector2(gu1, v1), new Vector2(gu1, v0));
                    }
                }
                // its lid
                Vector3 up = Vector3.up * R2CushionH;
                bk.Up(p0 - r * h0 + up, p1 - r * h1 + up, p1 + r * h1 + up, p0 + r * h0 + up,
                      new Vector2(gu0, BandMisc0), new Vector2(gu0, BandMisc1), new Vector2(gu1, BandMisc1), new Vector2(gu1, BandMisc0));
                if (q == bays - 1 || q == 0)
                {
                    // the bay's own front edge and the back against the barrier
                    var pf = q == 0 ? p0 : p1; float hf = q == 0 ? h0 : h1; var n = q == 0 ? -d : d;
                    bk.Face(pf - r * hf, pf - r * hf + up, pf + r * hf + up, pf + r * hf, n, new Vector2(gu0, BandMisc0), new Vector2(gu0, BandMisc1), new Vector2(gu1, BandMisc1), new Vector2(gu1, BandMisc0));
                }
            }
            // the nose: a half round of striped sheeting
            var c = At(tn); float rn = Half(1f), depth = noseM;
            const int NoseSteps = 6;
            Vector3 N(int k) { float th = Mathf.PI * (k / (float)NoseSteps - 0.5f); return c + r * (Mathf.Sin(th) * rn) + d * (Mathf.Cos(th) * depth); }
            for (int k = 0; k < NoseSteps; k++)
            {
                Vector3 a = N(k), b = N(k + 1); var n = 0.5f * (a + b) - c;
                float u0 = Mathf.Lerp(CellOM0, CellOM1, k / (float)NoseSteps), u1 = Mathf.Lerp(CellOM0, CellOM1, (k + 1f) / NoseSteps);
                bk.Face(a, a + Vector3.up * R2CushionH, b + Vector3.up * R2CushionH, b, n, new Vector2(u0, BandMisc0), new Vector2(u0, BandMisc1), new Vector2(u1, BandMisc1), new Vector2(u1, BandMisc0));
                bk.Up(c + Vector3.up * R2CushionH, a + Vector3.up * R2CushionH, b + Vector3.up * R2CushionH, b + Vector3.up * R2CushionH,
                      new Vector2(gu0, BandMisc0), new Vector2(gu0, BandMisc1), new Vector2(gu1, BandMisc1), new Vector2(gu1, BandMisc0));
            }
            // solid as drawn, its nose half as wide
            {
                var g = guardBucket; Vector3 up = Vector3.up * R2CushionH, dn = Vector3.down * 0.05f;
                Vector3 a = back - r * R2CushionHalf, b = back + r * R2CushionHalf, e = tip + r * (0.5f * R2CushionNoseHalf), f = tip - r * (0.5f * R2CushionNoseHalf);
                void W(Vector3 p, Vector3 q, Vector3 n) => g.Face(p + dn, p + up, q + up, q + dn, n, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                W(a, f, -r); W(b, e, r); W(e, f, d); W(a, b, -d);
                g.Up(a + up, f + up, e + up, b + up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            }
            R2Cushions++;
            R2Places?.Add(("cushion " + conRule, tip + tileOrigin, conEdge));
            ConNote(ConKind.WBeam, "crash-cushion", back, tip, R2CushionHalf, R2CushionH, R2CushionH);
        }

        /// <summary>A guardrail's terminal head: a steel box over the beam's end, its impact plate striped yellow and
        /// black, at the beam's own height. <paramref name="front"/>: the beam's front line at its end (its y the
        /// road's), <paramref name="along"/>: off the end.</summary>
        static void R2Head(Vector3 front, Vector2 outw, Vector3 along, float top)
        {
            along.y = 0f;
            if (along.sqrMagnitude < 1e-6f) return;
            along.Normalize();
            var o = Flat(outw).normalized;
            float mid = top - 0.5f * WBeamDepthM, lo = mid - 0.5f * R2HeadH, hi = mid + 0.5f * R2HeadH;
            var c = new Vector3(front.x, 0f, front.z) + o * 0.05f + along * (0.5f * R2HeadL - 0.08f);
            Vector3 hx = along * (0.5f * R2HeadL), hz = o * (0.5f * R2HeadW);
            Vector3 P(int sx, int sz, float y) => c + hx * sx + hz * sz + Vector3.up * y;
            for (int pass = 0; pass < 2; pass++)
            {
                var bk = pass == 0 ? structBucket : guardBucket;
                float v0 = BandMisc0, v1 = Mathf.Lerp(BandMisc0, BandMisc1, 0.55f), u0 = CellGalv0, u1 = Mathf.Lerp(CellGalv0, CellGalv1, 0.4f);
                var q0 = new Vector2(u0, v0); var q1 = new Vector2(u0, v1); var q2 = new Vector2(u1, v1); var q3 = new Vector2(u1, v0);
                bk.Face(P(-1, -1, lo), P(-1, -1, hi), P(1, -1, hi), P(1, -1, lo), -o, q0, q1, q2, q3);
                bk.Face(P(-1, 1, lo), P(-1, 1, hi), P(1, 1, hi), P(1, 1, lo), o, q0, q1, q2, q3);
                bk.Face(P(-1, -1, lo), P(-1, -1, hi), P(-1, 1, hi), P(-1, 1, lo), -along, q0, q1, q2, q3);
                bk.Up(P(-1, -1, hi), P(1, -1, hi), P(1, 1, hi), P(-1, 1, hi), q0, q1, q2, q3);
                bk.Down(P(-1, -1, lo), P(1, -1, lo), P(1, 1, lo), P(-1, 1, lo), q0, q1, q2, q3);
                // the plate
                var m0 = new Vector2(CellOM0, BandMisc0); var m1 = new Vector2(CellOM0, v1); var m2 = new Vector2(CellOM1, v1); var m3 = new Vector2(CellOM1, BandMisc0);
                bk.Face(P(1, -1, lo), P(1, -1, hi), P(1, 1, hi), P(1, 1, lo), along, pass == 0 ? m0 : q0, pass == 0 ? m1 : q1, pass == 0 ? m2 : q2, pass == 0 ? m3 : q3);
            }
            R2Heads++;
            R2Places?.Add(("head", front + tileOrigin, conEdge));
        }

        static readonly List<(float t0, float t1, bool cut0, bool cut1)> r2Parts = new List<(float, float, bool, bool)>(8);

        /// <summary>Is the rail beyond section <paramref name="k"/> (toward <paramref name="dir"/>) a wall this guardrail
        /// is bolted to? On this edge: its next span's concrete rail; past the edge's end: the parapet of the road it
        /// carries on into, on structure at the node, on the same line.</summary>
        static bool R2WallBeyond(CityMap map, Trims trims, CityMap.Edge e, int k, int dir, int side, Vector3 origin)
        {
            int n = sections.Count, sp = dir > 0 ? k + 1 : k;
            if (sp >= 1 && sp < n) { var f = spanFlags[sp]; return f[side].rail && !f.skip && !WbRun(side)[sp]; }
            int node = dir > 0 ? e.b : e.a;
            if (trims.patch[node]) return false;
            var o = ThroughPartner(map, e, node);
            return o != null && o.ElevatedAt(o.a == node ? 0f : o.length) && EdgeLinesUp(map, trims, e, node, side, sections[k], origin);
        }

        /// <summary>
        /// One span of guardrail (part W / L): the beam level at 31 in from end to end on the line the wall's face would
        /// stand on, lapped R2LapM along the parapet it is bolted to (its first hand's breadth inside the concrete, so
        /// no edge stands proud for a car sliding along the wall), its free end flared R2EndOutM off the road with a
        /// terminal head. Nothing of it stands on another arm's pavement at a junction (the walls' own test).
        /// </summary>
        static void EmitGuardRun(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int i, int side, float outAm, float outBm)
        {
            var A = sections[i - 1]; var B = sections[i];
            int n = sections.Count;
            var run = WbRun(side); var dn = WbDown(side);
            Vector3 eA = A.Edge(side), eB = B.Edge(side);
            Vector2 oA = A.Out(side), oB = B.Out(side);
            float len = Vector2.Distance(new Vector2(eA.x, eA.z), new Vector2(eB.x, eB.z));
            if (len < 0.05f) return;
            int ap = Mathf.Clamp(Mathf.CeilToInt(len / ArmSampleM), OverhangSamples - 1, MaxArmPieces);
            var rA = eA + Flat(oA) * outAm; var rB = eB + Flat(oB) * outBm;
            bool over = RailOverArms(map, trims, tm, e, A, B, side, rA, rB, -oA, -oB, ap);
            if (MergeWallNear(map, e, side, A.s, B.s, rA, rB, tm.origin, ap, over)) over = true;
            r2Parts.Clear();
            if (!over) r2Parts.Add((0f, 1f, false, false));
            else
                for (int q = 0, from = -1; q <= ap; q++)
                {
                    bool free = q < ap && !railOverArm[q];
                    if (free) { if (from < 0) from = q; continue; }
                    if (from < 0) continue;
                    r2Parts.Add(((float)from / ap, (float)q / ap, from > 0, q < ap));
                    from = -1;
                }
            float dA = dn[i - 1], dB = dn[i];
            bool lapA = R2WallBeyond(map, trims, e, i - 1, -1, side, tm.origin), lapB = R2WallBeyond(map, trims, e, i, +1, side, tm.origin);
            float Off(float t, out float d)
            {
                if (!float.IsNaN(dA) && !float.IsNaN(dB)) d = Mathf.Lerp(dA, dB, t);
                else if (!float.IsNaN(dA)) d = dA + t * len;
                else if (!float.IsNaN(dB)) d = dB + (1f - t) * len;
                else d = float.MaxValue;
                float off = Mathf.Lerp(outAm, outBm, t) - (RailW + WBeamInsetM);
                if (d < R2EndOutLenM) off += Mathf.Lerp(R2EndOutM, 0f, Mathf.Clamp01(d / R2EndOutLenM));
                // over the wall: from inside its face to a hand's breadth before it
                float back = t < 0f ? -t * len : t > 1f ? (t - 1f) * len : 0f;
                if (back > R2LapM - 0.6f) off += 0.08f * Mathf.Clamp01((back - (R2LapM - 0.6f)) / 0.6f);
                return off;
            }
            void At(float t, out Vector3 front, out Vector2 outw, out float top)
            {
                outw = Vector2.Lerp(oA, oB, Mathf.Clamp01(t)).normalized;
                front = Vector3.LerpUnclamped(eA, eB, t) + Flat(outw) * Off(t, out _);
                top = front.y + WBeamTopM;
            }
            float mA = e.vOff + e.vDir * A.s, mB = e.vOff + e.vDir * B.s;
            foreach (var (p0, p1, cut0, cut1) in r2Parts)
            {
                // a stump no real rail would be
                bool toA = !cut0, toB = !cut1;
                if ((p1 - p0) * len < 1.9f && (cut0 && cut1)) continue;
                float t0 = toA && lapA ? -R2LapM / len : p0, t1 = toB && lapB ? 1f + R2LapM / len : p1;
                bool headA = cut0 || (toA && !lapA && dA == 0f), headB = cut1 || (toB && !lapB && dB == 0f);
                bool openA = toA && !lapA && (i == 1 || !run[i - 1]) && OpenEnd(side, i - 1), openB = toB && !lapB && (i == n - 1 || !run[i + 1]) && OpenEnd(side, i);
                r2Ts.Clear(); r2Ts.Add(t0);
                if (t0 < p0) { r2Ts.Add(-(R2LapM - 0.6f) / len); r2Ts.Add(0f); }
                int pieces = Mathf.Max(1, Mathf.CeilToInt((p1 - p0) * len / WBeamStepM));
                for (int q = 1; q < pieces; q++) r2Ts.Add(Mathf.Lerp(p0, p1, (float)q / pieces));
                if (t1 > p1) { r2Ts.Add(1f); r2Ts.Add(1f + (R2LapM - 0.6f) / len); }
                r2Ts.Add(t1);
                for (int q = 0; q + 1 < r2Ts.Count; q++)
                {
                    if ((r2Ts[q + 1] - r2Ts[q]) * len < 0.02f) continue;
                    bool first = q == 0, last = q + 2 == r2Ts.Count;
                    At(r2Ts[q], out var fa, out var na, out float ta);
                    At(r2Ts[q + 1], out var fb, out var nb, out float tb);
                    tm.wbeams.Add(new WBeamPiece
                    {
                        a = fa, b = fb, outA = na, outB = nb, botA = ta - WBeamDepthM, topA = ta, botB = tb - WBeamDepthM, topB = tb,
                        endA = first && (headA || openA), endB = last && (headB || openB),
                    });
                    WBeamColliderPiece(fa, fb, na, nb, ta, tb, first && (headA || openA), last && (headB || openB));
                    if (first && headA) R2Head(fa, na, fa - fb, ta);
                    if (last && headB) R2Head(fb, nb, fb - fa, tb);
                }
                // posts at the road's chain distance, so a run reads the same across spans and tiles
                float lo = Mathf.Min(mA, mB), hi = Mathf.Max(mA, mB);
                for (int m = Mathf.FloorToInt(lo / WBeamPostM) + 1; m * WBeamPostM <= hi + 1e-4f; m++)
                {
                    float t = Mathf.InverseLerp(mA, mB, m * WBeamPostM);
                    if (t < p0 - 1e-4f || t > p1 + 1e-4f) continue;
                    At(t, out var fp, out var np, out float tp);
                    tm.wbeamPosts.Add(new WBeamPost { at = fp, outward = np, top = tp - 0.03f });
                }
                R2BeamSpans++; R2BeamM += (p1 - p0) * len;
            }
        }
        static readonly List<float> r2Ts = new List<float>(16);

        // ---- K: a refuge island's nose -----------------------------------------------
        /// <summary>
        /// One span of a refuge island near an end that used to ramp up from the road (KerbEndRampM at a junction's cut,
        /// KerbFlushTipM at a flush tip): the curb keeps its 6 in and the island's own width closes on its axis as a half
        /// ellipse over R2IslandNoseM; between the pavement's edge and the nose, and before it, the median is flush concrete.
        /// </summary>
        static void R2IslandNose(CityMap map, CityMap.Edge e, LineModel.Refuge r, int side, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB,
                                 float sA, float sB, float fanA, float fanB, bool flushS, bool flushE)
        {
            var o = tileOrigin;
            float len = Vector2.Distance(new Vector2(eA.x, eA.z), new Vector2(eB.x, eB.z));
            int pieces = Mathf.Clamp(Mathf.CeilToInt(len / 0.15f), 1, 48);
            // the island's width there, and how much of it stands (0 before the nose, 1 past it)
            void At(float t, out Vector3 p, out Vector2 ow, out float w, out float f)
            {
                p = Vector3.Lerp(eA, eB, t); ow = Vector2.Lerp(outA, outB, t).normalized;
                float s = Mathf.Lerp(sA, sB, t), dn = float.MaxValue;
                r.Local(new Vector2(p.x + o.x, p.z + o.z), out float u, out float lat);
                w = u < r.x0s - 0.05f || u > r.axLen - r.x0e + 0.05f ? 0f : Mathf.Max(0f, lat);
                if (!float.IsNaN(fanA)) dn = Mathf.Min(dn, s - fanA);
                if (!float.IsNaN(fanB)) dn = Mathf.Min(dn, fanB - s);
                if (flushS) dn = Mathf.Min(dn, u - r.x0s - (KerbFlushTipM - R2IslandNoseM));
                if (flushE) dn = Mathf.Min(dn, r.axLen - r.x0e - u - (KerbFlushTipM - R2IslandNoseM));
                float x = Mathf.Clamp01(dn / R2IslandNoseM);
                f = Mathf.Sqrt(Mathf.Max(0f, 1f - (1f - x) * (1f - x)));
            }
            Vector3 drop = Vector3.down * RoadsideRules.EdgeDropM;
            At(0f, out var pa, out var oa, out float wa, out float fa);
            bool nosed = false;
            for (int q = 1; q <= pieces; q++)
            {
                float t0 = (q - 1f) / pieces, t1 = (float)q / pieces;
                At(t1, out var pb, out var ob, out float wb, out float fb);
                Vector3 ka = pa + Flat(oa) * (wa * (1f - fa)), kb = pb + Flat(ob) * (wb * (1f - fb));
                if (wa * (1f - fa) > 0.01f || wb * (1f - fb) > 0.01f)
                {
                    Vector3 a = pa + drop, b = ka + drop, c = kb + drop, d = pb + drop;
                    GroundBucket(true).Up(a, b, c, d, GroundUV(true, a.x + o.x, a.z + o.z), GroundUV(true, b.x + o.x, b.z + o.z), GroundUV(true, c.x + o.x, c.z + o.z), GroundUV(true, d.x + o.x, d.z + o.z));
                }
                if (wa * fa > 0.01f || wb * fb > 0.01f)
                {
                    IslandProfile(ka, oa, wa * fa, islProfA); IslandProfile(kb, ob, wb * fb, islProfB);
                    float uA = Mathf.Lerp(sA, sB, t0) / WalkTexM, uB = Mathf.Lerp(sA, sB, t1) / WalkTexM;
                    for (int k = 0; k < 2; k++)
                        if (k == 0 && CurbFaceDarkOn) CurbFaceQuad(WalkBucket, islProfA[0], islProfA[1], islProfB[1], islProfB[0], uA, uB);
                        else
                            WalkBucket.Up(islProfA[k], islProfA[k + 1], islProfB[k + 1], islProfB[k],
                                          new Vector2(uA, walkBandV[k]), new Vector2(uA, walkBandV[k + 1]), new Vector2(uB, walkBandV[k + 1]), new Vector2(uB, walkBandV[k]));
                    Vector3 a = islProfA[2], b = islProfA[3], c = islProfB[3], d = islProfB[2];
                    int top = MedianTopConcrete;
                    MedianTopBucket(top).Up(a, b, c, d, MedianTopUV(top, a.x + o.x, a.z + o.z), MedianTopUV(top, b.x + o.x, b.z + o.z), MedianTopUV(top, c.x + o.x, c.z + o.z), MedianTopUV(top, d.x + o.x, d.z + o.z));
                    if (!nosed && (fa < 1f || fb < 1f)) { nosed = true; R2IslandNoses++; R2Places?.Add(("island nose", ka + o, e.index)); }
                }
                pa = pb; oa = ob; wa = wb; fa = fb;
            }
        }
        const float R2IslandNoseM = 1.5f; public static int R2IslandNoses;

        // ---- N: a nose's legs --------------------------------------------------------
        /// <summary>A gore nose's leg where a lane cuts it: only the part that reaches the nose stands (from where it last
        /// leaves a lane), and none of it under 2 m. At one height, the loose parts were blocks standing in the deck
        /// (Freedom Drive over I-85). False: no leg.</summary>
        static bool R2NoseLeg(CityMap map, Trims trims, Vector3 origin, ref Vector3 apex, Vector3 end)
        {
            RailRunsOffLanes(map, trims, apex + origin, end + origin, -1);
            if (railRuns.Count == 0) return false;
            var (t0, t1) = railRuns[railRuns.Count - 1];
            if (t1 < 0.99f) return false;
            apex = Vector3.Lerp(apex, end, t0);
            return Vector2.Distance(new Vector2(apex.x, apex.z), new Vector2(end.x, end.z)) >= 2f;
        }

        // ---- C: a cut's retaining wall ends in a return ------------------------------
        static bool r2SealWall; public static int R2Returns;
        /// <summary>One stretch of the wall's return into the ground it holds (its own height, the land's line on top): the
        /// end of the held ground was a green upright face, a step in the grass.</summary>
        static void R2ReturnWall(Vector3 a, Vector3 b, float footA, float footB, Vector2 facing, ref float along)
        {
            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            if (len < 0.02f) return;
            const float T = 0.15f, LipM = 0.05f;   // its thickness; how far it stands over the ground it holds
            var f = Flat(facing).normalized;
            int conV = barrierBucket.v.Count;
            float u0 = along / RoadVTile, u1 = (along + len) / RoadVTile; along += len;
            Vector3 up = Vector3.up * LipM, oa = a + f * T, ob = b + f * T;
            barrierBucket.WallSloped(oa, ob, footA, a.y + LipM, footB, b.y + LipM, facing, u0, u1, 0f, 0.15f);
            barrierBucket.Up(a + up, oa + up, ob + up, b + up, new Vector2(u0, 0.10f), new Vector2(u0, 0.12f), new Vector2(u1, 0.12f), new Vector2(u1, 0.10f));
            ConCover(conV);
            if (along <= len + 1e-4f) R2Returns++;
        }

        // ---- J: a union's median on the ground ---------------------------------------
        /// <summary>One piece of a union's Jersey between two cross-lines (owner edge a, partner edge b at each) near the
        /// run's end: level, up to where the crash cushion begins, and closed there. <paramref name="u0"/> /
        /// <paramref name="u1"/>: how far the nearest end is, as a share of TaperLenM (1: at least that).</summary>
        static void R2UnionPiece(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float v0, float v1, float u0, float u1)
        {
            float d0 = u0 * TaperLenM, d1 = u1 * TaperLenM;
            bool in0 = d0 >= R2CushionM - 1e-3f, in1 = d1 >= R2CushionM - 1e-3f;
            if (!in0 && !in1) return;
            if (in0 && in1) { EmitUnionJersey(a0, b0, a1, b1, v0, v1); return; }
            float t = Mathf.Clamp01((R2CushionM - d0) / (d1 - d0)), vm = Mathf.Lerp(v0, v1, t);
            Vector3 am = Vector3.Lerp(a0, a1, t), bm = Vector3.Lerp(b0, b1, t);
            if (in0) EmitUnionJersey(a0, b0, am, bm, v0, vm); else EmitUnionJersey(am, bm, a1, b1, vm, v1);
            // its end face
            var d = new Vector3(bm.x - am.x, 0f, bm.z - am.z); float g = d.magnitude; d = g > 1e-4f ? d / g : Vector3.right;
            float h = Mathf.Min(BarrierW * 0.5f, Mathf.Max(0.1f, 0.5f * g - 0.1f));
            float fl = Mathf.Lerp(am.y, bm.y, 0.5f - h / Mathf.Max(g, 1e-3f)) - KerbFaceM, fr = Mathf.Lerp(am.y, bm.y, 0.5f + h / Mathf.Max(g, 1e-3f)) - KerbFaceM;
            JerseyTops(am.y, bm.y, fl, fr, BarrierH, out float topL, out float topR);
            Vector3 c = 0.5f * (am + bm), l = c - d * h, r = c + d * h, n = in0 ? a1 - a0 : a0 - a1; n.y = 0f;
            var uv = new Vector2(0.3f, vm);
            int conV = barrierBucket.v.Count;
            barrierBucket.Face(new Vector3(l.x, fl, l.z), new Vector3(l.x, topL, l.z), new Vector3(r.x, topR, r.z), new Vector3(r.x, fr, r.z), n, uv, uv, uv, uv);
            ConCover(conV);
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ONE PAVEMENT, ONE CHANGE LINE (JUNCTION-1219, the owner's slide 16 of 2026-12-19: "Something still isn't right
    /// here at this splitting of roads" - East Independence Expressway eastbound, node 3583, where the four lanes and
    /// the two lanes part 110 m before their two bridges).
    ///
    /// The cause: a road's surface is asphalt on the ground and concrete on structure, decided PER ROAD at its own
    /// stations. Two one-way roads that part (or join) lie side by side as one pavement for tens of metres; each
    /// reaches its own bridge at its own station, so the concrete began 22 m earlier on one than on the other, with
    /// the gore strip between them changing at a third place: a pale patch with a stepped edge across one pavement.
    ///
    /// The rule: where two one-way pavements run the same way as ONE SURFACE (they touch, lap, or have only the paved
    /// gore strip between them; the same height; within 20 degrees), the surface changes on ONE LINE ACROSS BOTH: the
    /// line of the road that reaches structure first (leaves it last). The other road wears concrete from that line
    /// to its own structure. Surface only: no height, rail, deck or line moves. The ribbon gets a section on the
    /// line, and the gore strip is cut on its host's line, so the change is straight across to the centimetre.
    /// Decided once per map from the solved stations, so every tile agrees. PSX_CITY_SURFJOIN=0 = as before (baked
    /// into the city tiles: an env switch, no LAB row).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SurfaceJoinOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURFJOIN") != "0";
        /// <summary>(round 2) The joined line runs straight across both roads (PSX_CITY_SURFJOIN_SKEW=0: each road cut square to itself, round 1).</summary>
        public static bool SurfJoinSkewOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURFJOIN_SKEW") != "0";
        /// <summary>Tools: solve again (after a switch of this rule was flipped in the process).</summary>
        public static void SurfJoinReset() { lock (sjLock) { sjMap = null; sjExtra = null; } }
        /// <summary>The furthest a road's concrete is carried back to its neighbour's line (m).</summary>
        public static float SurfJoinReachM = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_SURFJOIN_REACH"), NumberStyles.Float, CultureInfo.InvariantCulture, out float sjr) ? sjr : 60f;
        /// <summary>Lines closer than this are one line already (m).</summary>
        public const float SurfJoinMinM = 0.75f;
        /// <summary>The census looks this far for the neighbour's own structure (m).</summary>
        const float SjCensusReachM = 150f;
        const float SjCos = 0.94f, SjLevelM = 0.6f;

        /// <summary>One place where two pavements that are one surface changed on two lines.</summary>
        public struct SurfJoinPair
        {
            public int a, b; public float sA, sB, stepM, gapM; public Vector2 at; public bool joined; public int pass;
        }
        public static readonly List<SurfJoinPair> SurfJoinPairs = new List<SurfJoinPair>();
        public static int SjEdges; public static float SjMetres; public static double SjMs;

        static CityMap sjMap;
        static Dictionary<int, List<Vector2>> sjExtra;                 // edge -> extra concrete ranges (x = s0, y = s1), merged
        static readonly object sjLock = new object();
        /// <summary>(round 2) edge -> the sections that lie along a neighbour's line: s, and the section's left normal there.</summary>
        static Dictionary<int, List<(float s, Vector2 left)>> sjSkew = new Dictionary<int, List<(float, Vector2)>>();

        /// <summary>(round 2) The section of e at s is the join of two roads' change lines: its left normal is the leading
        /// road's, so the line runs straight across both (it bent by the angle between the roads and stepped up to 0.3 m).</summary>
        static bool SjSkewNormal(CityMap map, CityMap.Edge e, float s, out Vector2 left)
        {
            left = default;
            if (!SurfaceJoinOn || !SurfJoinSkewOn || map == null || map != CityMap.Loaded) return false;
            if (e.index < 0 || e.index >= map.edges.Length || map.edges[e.index] != e) return false;
            SjRanges(map);
            if (!sjSkew.TryGetValue(e.index, out var l)) return false;
            foreach (var (si, n) in l) if (Mathf.Abs(si - s) < 0.02f) { left = n; return true; }
            return false;
        }

        /// <summary>The edge's spans on structure, merged (x = s0, y = s1).</summary>
        static void SjStructure(CityMap.Edge e, List<Vector2> into)
        {
            into.Clear();
            if (e.stS == null || e.stS.Length < 2 || e.stElev == null) return;
            int n = e.stS.Length;
            for (int i = 0; i + 1 < n; i++)
            {
                if (!(e.stElev[i] || e.stElev[i + 1])) continue;
                float s0 = e.stS[i], s1 = e.stS[i + 1];
                if (into.Count > 0 && into[into.Count - 1].y >= s0 - 1e-3f) into[into.Count - 1] = new Vector2(into[into.Count - 1].x, s1);
                else into.Add(new Vector2(s0, s1));
            }
        }

        static void SjMerge(List<Vector2> l)
        {
            l.Sort((p, q) => p.x.CompareTo(q.x));
            for (int i = 0; i + 1 < l.Count;)
            {
                if (l[i + 1].x <= l[i].y + 0.05f) { l[i] = new Vector2(l[i].x, Mathf.Max(l[i].y, l[i + 1].y)); l.RemoveAt(i + 1); }
                else i++;
            }
        }

        static Dictionary<int, List<Vector2>> SjRanges(CityMap map)
        {
            if (sjMap == map && sjExtra != null) return sjExtra;
            lock (sjLock)
            {
                if (sjMap == map && sjExtra != null) return sjExtra;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var extra = SjSolve(map);
                SjMs = sw.Elapsed.TotalMilliseconds;
                sjExtra = extra; sjMap = map;
                return extra;
            }
        }

        static Dictionary<int, List<Vector2>> SjSolve(CityMap map)
        {
            var extra = new Dictionary<int, List<Vector2>>();
            SurfJoinPairs.Clear(); SjEdges = 0; SjMetres = 0f;
            int ne = map.edges.Length;
            var conc = new List<Vector2>[ne];                           // structure + what this rule adds, merged
            var scratch = new List<Vector2>(8);
            var dirty = new HashSet<int>();
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i];
                if (e == null || e.a == e.b || e.tunnel || !e.oneway) continue;
                SjStructure(e, scratch);
                if (scratch.Count == 0) continue;
                conc[i] = new List<Vector2>(scratch);
                dirty.Add(i);
            }
            bool Conc(CityMap.Edge e, float s)
            {
                var l = conc[e.index]; if (l == null) return false;
                foreach (var r in l) if (s >= r.x - 0.02f && s <= r.y + 0.02f) return true;
                return false;
            }
            bool ConcAtNode(CityMap.Edge e, int node) => Conc(e, e.a == node ? 0f : e.length);
            var segs = new HashSet<int>(); var seen = new HashSet<int>();
            var path = new List<(int edge, float s0, float s1)>(4);
            var pairKey = new HashSet<long>();
            var skew = new Dictionary<int, List<(float s, Vector2 left)>>();
            bool SkewAt(int edge, float s, out Vector2 n)
            {
                n = default;
                if (!skew.TryGetValue(edge, out var l)) return false;
                foreach (var (si, ni) in l) if (Mathf.Abs(si - s) < 0.02f) { n = ni; return true; }
                return false;
            }

            for (int pass = 1; pass <= 4 && dirty.Count > 0; pass++)
            {
                var todo = new List<int>(dirty); todo.Sort(); dirty.Clear();
                var add = new List<(int edge, float s0, float s1)>();
                var addSkew = new List<(int edge, float s, Vector2 left)>();
                foreach (int ai in todo)
                {
                    var A = map.edges[ai];
                    var la = conc[ai]; if (la == null) continue;
                    for (int r = 0; r < la.Count; r++)
                        for (int end = 0; end < 2; end++)
                        {
                            float sA = end == 0 ? la[r].x : la[r].y; int dirA = end == 0 ? 1 : -1;   // concrete lies ahead (+1) or behind (-1)
                            bool atNode = end == 0 ? sA < 0.05f : sA > A.length - 0.05f;
                            if (atNode)
                            {
                                int node = end == 0 ? A.a : A.b;
                                var P = ThroughPartner(map, A, node);
                                if (P == null || (P.oneway && conc[P.index] != null && ConcAtNode(P, node))) continue;   // the structure runs on through the node
                                if (P != null && !P.oneway && P.ElevatedAt(P.a == node ? 0f : P.length)) continue;
                            }
                            var pA = A.PointAt(sA); var tA = A.TangentAt(sA); var rA = new Vector2(-tA.y, tA.x);
                            LineModel.Extents(A, sA, out float aMinus, out float aPlus);
                            float yA = A.YAt(sA);
                            float R = Mathf.Max(aMinus, aPlus) + 34f;
                            segs.Clear(); seen.Clear();
                            map.EdgeSegsInRect(new Vector2(pA.x - R, pA.y - R), new Vector2(pA.x + R, pA.y + R), segs);
                            foreach (int packed in segs) seen.Add(packed >> 12);
                            foreach (int bi in seen)
                            {
                                if (bi == ai) continue;
                                var B = map.edges[bi];
                                if (B == null || B.a == B.b || B.tunnel || !B.oneway || B.stS == null || B.stS.Length < 2) continue;
                                CityElevation.ProjectOn(B, pA, out float sB0);
                                var pB0 = B.PointAt(sB0); var v = pB0 - pA; float d = v.magnitude;
                                if (Mathf.Abs(Vector2.Dot(v, tA)) > 0.35f * d + 1f) continue;          // not beside: ahead of or behind the line
                                var tB = B.TangentAt(sB0);
                                if (Vector2.Dot(tA, tB) < SjCos) continue;                                 // the same way, within 20 degrees
                                if (Mathf.Abs(B.YAt(sB0) - yA) > SjLevelM) continue;                       // another level
                                LineModel.Extents(B, sB0, out float bMinus, out float bPlus);
                                var rB = new Vector2(-tB.y, tB.x);
                                float extA = d < 1e-3f ? 0f : (Vector2.Dot(v, rA) >= 0f ? aPlus : aMinus);
                                float extB = d < 1e-3f ? 0f : (Vector2.Dot(-v, rB) >= 0f ? bPlus : bMinus);
                                float gap = d - extA - extB;
                                if (gap > GoreMaxGap) continue;                                             // grass between them: two pavements
                                // the line crosses to B where the two pavements meet
                                float m = d < 1e-3f ? 0f : Mathf.Clamp(0.5f * (extA + (d - extB)), 0f, d);
                                var J = d < 1e-3f ? pA : pA + v * (m / d);
                                CityElevation.ProjectOn(B, J, out float sB);
                                // (round 2) ...ON A's line: where B's centre line crosses the line through pA along A's section
                                var nAeff = SkewAt(ai, sA, out var nSk) ? nSk : rA; var tAeff = new Vector2(nAeff.y, -nAeff.x);
                                for (int it = 0; it < 5 && SurfJoinSkewOn; it++)
                                {
                                    float fq = Vector2.Dot(B.PointAt(sB) - pA, tAeff), dq = Vector2.Dot(B.TangentAt(sB), tAeff);
                                    if (Mathf.Abs(dq) < 0.5f) break;
                                    sB = Mathf.Clamp(sB - fq / dq, 0f, B.length);
                                }
                                if (Conc(B, sB + dirA * 0.06f) || Conc(B, sB)) continue;                   // B wears concrete there already
                                // B's own structure, on along the concrete's side
                                path.Clear();
                                var X = B; float pos = sB; int dir = dirA; float gone = 0f; bool found = false;
                                for (int hop = 0; hop < 4 && !found; hop++)
                                {
                                    float best = float.MaxValue;
                                    var lx = conc[X.index];
                                    if (lx != null)
                                        foreach (var q in lx)
                                        {
                                            float at = dir > 0 ? q.x : q.y;
                                            float dd = dir > 0 ? at - pos : pos - at;
                                            if (dd >= -0.02f && dd < best) best = Mathf.Max(0f, dd);
                                        }
                                    if (best < float.MaxValue)
                                    {
                                        path.Add((X.index, Mathf.Min(pos, pos + dir * best), Mathf.Max(pos, pos + dir * best)));
                                        gone += best; found = true; break;
                                    }
                                    float toEnd = dir > 0 ? X.length - pos : pos;
                                    path.Add((X.index, dir > 0 ? pos : 0f, dir > 0 ? X.length : pos));
                                    gone += toEnd;
                                    if (gone > SjCensusReachM) break;
                                    int node = dir > 0 ? X.b : X.a;
                                    var N = ThroughPartner(map, X, node);
                                    if (N == null || !N.oneway || N.tunnel || N.stS == null || N.stS.Length < 2) break;
                                    if (N.index == ai) break;                                                 // B runs into A itself before the line: one road by then
                                    dir = N.a == node ? 1 : -1; pos = N.a == node ? 0f : N.length; X = N;
                                }
                                if (!found || gone < SurfJoinMinM) continue;
                                bool join = gone <= SurfJoinReachM;
                                long key = ((long)Mathf.Min(ai, bi) << 34) ^ ((long)Mathf.Max(ai, bi) << 8) ^ (dirA > 0 ? 1L : 2L);
                                if (pairKey.Add(key))
                                    SurfJoinPairs.Add(new SurfJoinPair { a = ai, b = bi, sA = sA, sB = sB, stepM = gone, gapM = gap, at = J, joined = join, pass = pass });
                                if (join)
                                {
                                    add.AddRange(path);
                                    var tBs = B.TangentAt(sB); var lB = new Vector2(-tBs.y, tBs.x);
                                    if (SurfJoinSkewOn && sB > 0.3f && sB < B.length - 0.3f) addSkew.Add((bi, sB, Vector2.Dot(nAeff, lB) >= 0f ? nAeff : -nAeff));
                                }
                            }
                        }
                }
                foreach (var (edge, s, left) in addSkew)
                {
                    if (!skew.TryGetValue(edge, out var ls)) skew[edge] = ls = new List<(float, Vector2)>(2);
                    bool have = false; foreach (var q in ls) if (Mathf.Abs(q.s - s) < 0.02f) { have = true; break; }
                    if (!have) ls.Add((s, left));
                }
                foreach (var (edge, s0, s1) in add)
                {
                    if (s1 - s0 < 0.02f) continue;
                    if (!extra.TryGetValue(edge, out var le)) extra[edge] = le = new List<Vector2>(2);
                    le.Add(new Vector2(s0, s1)); SjMerge(le);
                    if (conc[edge] == null) conc[edge] = new List<Vector2>(2);
                    float was = 0f; foreach (var q in conc[edge]) was += q.y - q.x;
                    conc[edge].Add(new Vector2(s0, s1)); SjMerge(conc[edge]);
                    float now = 0f; foreach (var q in conc[edge]) now += q.y - q.x;
                    if (now > was + 0.05f) dirty.Add(edge);
                }
            }
            sjSkew = skew;
            SjEdges = extra.Count;
            foreach (var kv in extra)
            {
                // metres of pavement this rule turns to concrete: its ranges less the structure's own
                var e = map.edges[kv.Key]; SjStructure(e, scratch);
                foreach (var r in kv.Value)
                {
                    float len = r.y - r.x;
                    foreach (var q in scratch) len -= Mathf.Max(0f, Mathf.Min(r.y, q.y) - Mathf.Max(r.x, q.x));
                    SjMetres += Mathf.Max(0f, len);
                }
            }
            return extra;
        }

        /// <summary>The rule's census (runs the solve if this map has not been solved yet).</summary>
        public static List<SurfJoinPair> SurfJoinCensus(CityMap map) { SjRanges(map); return SurfJoinPairs; }

        /// <summary>Does this road wear concrete at s: on structure, or carried to a neighbour's line by this rule.</summary>
        public static bool SurfaceConcreteAt(CityMap map, CityMap.Edge e, float s)
        {
            if (e.ElevatedAt(s)) return true;
            return SjExtraAt(map, e, s);
        }

        /// <summary>Concrete at s by THIS rule alone.</summary>
        /// <summary>Only on the loaded map: while a map is still loading (its line model reads sections then) the
        /// rule is not solved and nothing is carried.</summary>
        static bool SjExtraAt(CityMap map, CityMap.Edge e, float s)
        {
            if (!SurfaceJoinOn || map == null || map != CityMap.Loaded) return false;
            if (e.index < 0 || e.index >= map.edges.Length || map.edges[e.index] != e) return false;
            var x = SjRanges(map);
            if (!x.TryGetValue(e.index, out var l)) return false;
            foreach (var r in l) if (s > r.x && s < r.y) return true;
            return false;
        }

        /// <summary>The ribbon is cut on the rule's lines.</summary>
        static void SjSamples(CityMap map, CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (!SurfaceJoinOn || map == null || map != CityMap.Loaded) return;
            if (e.index < 0 || e.index >= map.edges.Length || map.edges[e.index] != e) return;
            if (!SjRanges(map).TryGetValue(e.index, out var l)) return;
            foreach (var r in l)
            {
                if (r.x > sMin + 0.6f && r.x < sMax - 0.6f) into.Add(r.x);
                if (r.y > sMin + 0.6f && r.y < sMax - 0.6f) into.Add(r.y);
            }
        }

        /// <summary>Where the surface of e changes between s0 and s1 (structure's end or this rule's line); NaN if it
        /// does not change exactly once.</summary>
        static float SjChangeBetween(CityMap map, CityMap.Edge e, float s0, float s1)
        {
            float lo = Mathf.Min(s0, s1), hi = Mathf.Max(s0, s1);
            if (hi - lo < 0.2f) return float.NaN;
            bool c0 = SurfaceConcreteAt(map, e, lo + 0.01f), c1 = SurfaceConcreteAt(map, e, hi - 0.01f);
            if (c0 == c1) return float.NaN;
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (SurfaceConcreteAt(map, e, mid) == c0) lo = mid; else hi = mid;
            }
            return 0.5f * (lo + hi);
        }
    }
}

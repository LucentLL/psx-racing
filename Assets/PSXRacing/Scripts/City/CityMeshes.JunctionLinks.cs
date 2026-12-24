using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        /// <summary>
        /// A SHORT LINK INSIDE A JUNCTION COMPLEX CARRIES NO LINES (Five Points
        /// round 4, 2026-11-03).
        ///
        /// Where a two-way road crosses a divided road, OSM draws its crossing
        /// of the median as a short two-way piece between the two carriageways'
        /// nodes. That piece lies INSIDE the intersection: MUTCD carries no
        /// centre line or edge line through an intersection (3B.01/3B.06; a
        /// divided road's crossing with a median under 30 ft is one
        /// intersection), so the crossing road's lines stop at the first
        /// carriageway and start again past the second. Five Points: W 5th /
        /// Rozzelles' link e9645 + e9644 (10.3 m, n10969 -> n10968 -> n10966)
        /// across the Beatties Ford / West Trade median drew its double yellow
        /// and its edge lines over the median opening, and the fan of n10966
        /// carried them on across the northbound carriageway's through lanes
        /// (the straightest pair of arms wins the fan's through lines, and W 5th
        /// is straighter than BF NB -> Trade NB): the owner's row-2 view.
        ///
        /// A JUNCTION-COMPLEX LINK: a two-way, non-link edge whose run through
        /// 2-arm nodes reaches a junction node (3+ arms) at both ends within
        /// <see cref="JclMaxM"/>, where both junctions take a one-way
        /// carriageway of the SAME named road (the divided road it crosses).
        /// Its ribbon is plain pavement; it is never one of a fan's through
        /// pair (the divided road's carriageway keeps its lines across); and
        /// it opens no dotted mouth on the carriageways (their lines stop).
        /// PSX_CITY_JCL=0: drawn as before.
        /// </summary>
        public static bool JclOn = System.Environment.GetEnvironmentVariable("PSX_CITY_JCL") != "0";
        /// <summary>The longest median crossing treated as part of its junction.</summary>
        public const float JclMaxM = 25f;
        static bool[] jcl;
        static CityMap jclMap;
        /// <summary>For the audit: links found, their metres, and where.</summary>
        public static int JclCount; public static float JclMetres;
        public static readonly List<string> JclAt = new List<string>();

        /// <summary>Is <paramref name="ei"/> a short link inside a junction complex?</summary>
        public static bool IsJcl(CityMap map, int ei)
        {
            if (!JclOn || map == null || ei < 0) return false;
            if (jclMap != map || jcl == null || jcl.Length != map.edges.Length) BuildJcl(map);
            return ei < jcl.Length && jcl[ei];
        }

        /// <summary>The same, for the map the marks were last built for
        /// (<see cref="EnsureJcl"/> runs with them, before any ribbon). Round J
        /// (J3): a split signalised junction's inner road counts too
        /// (<see cref="IsSplitStrip"/>): drawn as plain pavement, never a fan's
        /// through pair.</summary>
        public static bool IsJcl(CityMap.Edge e) => e != null && ((JclOn && jcl != null && e.index >= 0 && e.index < jcl.Length && jcl[e.index]) || IsSplitStrip(e.index));

        // ------------------------------------------------------------------
        //  ROUND J, J3 (12-07, PSX_CITY_JFIX_STRIPS): A SPLIT JUNCTION IS ONE
        //  BOX. CitySignals runs signal nodes joined by a road under 40 m as
        //  ONE junction (one controller, stop lines and heads on its outer
        //  approaches only), but the road between two of its nodes was drawn
        //  as an ordinary ribbon: its double yellow, lane lines, edge lines and
        //  turn arrows lay inside what reads as one junction box (Central Ave
        //  at Pecan Ave: two T nodes 12.6 m apart; 557 such roads city-wide by
        //  the investigation's census). MUTCD 3B.01 / 3B.04: no centre or lane
        //  line is carried through an intersection. Such a road - both ends
        //  junction nodes (3+ arms) of one signalised junction, not already
        //  inside a paved cluster - is drawn like a median crossing (plain
        //  pavement) and carries no mark.
        // ------------------------------------------------------------------
        static bool[] strip;
        static CityMap stripMap; static Trims stripTrims; static int stripOn;
        /// <summary>For the audit: the inner roads found, their ribbon metres, the marks taken off them.</summary>
        public static int StripCount, StripMarksDropped; public static float StripMetres;

        /// <summary>Round J (J3): is edge <paramref name="ei"/> the road between two nodes of one split
        /// signalised junction (as the last marks build found them)?</summary>
        public static bool IsSplitStrip(int ei) => strip != null && ei >= 0 && ei < strip.Length && strip[ei];

        /// <summary>The split junctions' inner roads of these (control) trims; none with the switch off.</summary>
        public static void EnsureStrips(CityMap map, Trims t)
        {
            if (map == null || t == null) { strip = null; return; }
            int on = (JunctionFix.StripsOn ? 1 : 0) | (JunctionFix.ChainsOn ? 2 : 0);
            if (stripMap == map && stripTrims == t && stripOn == on) return;
            stripMap = map; stripTrims = t; stripOn = on;
            strip = null; StripCount = 0; StripChains = 0; StripMetres = 0f; StripMarksDropped = 0;
            if (on == 0) return;
            var s = new bool[map.edges.Length];
            var inJ = new HashSet<int>();
            foreach (var j in CitySignals.All(map, t))
            {
                if (!j.signal || j.nodes == null || j.nodes.Length < 2) continue;
                inJ.Clear();
                foreach (int n in j.nodes) inJ.Add(n);
                foreach (int n in j.nodes)
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var e = map.edges[ei];
                        if (e.a == e.b || e.a != n || !inJ.Contains(e.b) || s[ei]) continue;   // each road once, from its a end
                        if (e.length > JunctionFix.StripMaxM || t.Internal(ei)) continue;
                        if (StripDegree(map, e.a) < 3 || StripDegree(map, e.b) < 3) continue;        // a stub to a joint is an approach
                        // a junction BOX at both ends: where the road runs on mitred through a node (a through pair
                        // with clipped branches: no box) its lines are the next road's, and must carry on
                        if (!StripBox(t, e.a) || !StripBox(t, e.b)) continue;
                        s[ei] = true; StripCount++;
                        StripMetres += Mathf.Max(0f, e.length - t.atA[ei] - t.atB[ei]);
                    }
                // fix round (review D4, PSX_CITY_JFIX_CHAINS): the same road drawn as SEVERAL edges through 2-arm
                // joints (a bend point or a way split between the two junction nodes) - walked joint to joint
                if (JunctionFix.ChainsOn)
                    foreach (int n in j.nodes)
                    {
                        if (StripDegree(map, n) < 3 || !StripBox(t, n)) continue;
                        foreach (int ei in map.nodeEdges[n])
                        {
                            if (!InnerChain(map, n, ei, inJ, JunctionFix.StripMaxM, stripChain, out int end, out _)) continue;
                            if (stripChain.Count < 2 || end < n || !StripBox(t, end)) continue;   // one edge: the rule above; each chain once
                            bool skip = false;
                            foreach (int ci in stripChain) if (s[ci] || t.Internal(ci)) { skip = true; break; }
                            if (skip) continue;
                            foreach (int ci in stripChain) { s[ci] = true; StripMetres += Mathf.Max(0f, map.edges[ci].length - t.atA[ci] - t.atB[ci]); }
                            StripCount++; StripChains++;
                        }
                    }
            }
            strip = s;
        }

        static readonly List<int> stripChain = new List<int>(8);
        /// <summary>Fix round (D4): of <see cref="StripCount"/>, the roads made of several edges through 2-arm joints.</summary>
        public static int StripChains;

        /// <summary>Round J fix round (D4): walk from junction node <paramref name="n"/> along edge
        /// <paramref name="ei"/> through 2-arm joints to the next node that is not a joint. True when that is
        /// another node of <paramref name="inJ"/> with 3+ arms within <paramref name="maxM"/> of road (the edges
        /// walked in <paramref name="chain"/>, the road's length in <paramref name="len"/>). Shared with the
        /// sanity check (J3), so the fix and the check see the same inner roads.</summary>
        public static bool InnerChain(CityMap map, int n, int ei, HashSet<int> inJ, float maxM, List<int> chain, out int end, out float len)
        {
            chain.Clear(); end = -1; len = 0f;
            int cur = n, e = ei;
            for (int step = 0; step < 12; step++)
            {
                var ed = map.edges[e];
                if (ed.a == ed.b) return false;
                int other = ed.a == cur ? ed.b : ed.a;
                len += ed.length; chain.Add(e);
                if (len > maxM) return false;
                int deg = StripDegree(map, other);
                if (deg == 2)
                {
                    int nx = -1;
                    foreach (int q in map.nodeEdges[other]) { var eq = map.edges[q]; if (q != e && eq.a != eq.b) { nx = q; break; } }
                    if (nx < 0 || chain.Contains(nx)) return false;
                    cur = other; e = nx; continue;
                }
                end = other;
                return deg >= 3 && other != n && inJ.Contains(other);
            }
            return false;
        }

        /// <summary>Round J (J3): node n draws a junction box (a fan, not a mitred continuation).</summary>
        public static bool StripBox(Trims t, int n) => t != null && t.patch != null && n >= 0 && n < t.patch.Length && t.patch[n] && (t.mitre == null || !t.mitre[n]);

        static int StripDegree(CityMap map, int n)
        {
            int k = 0;
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b) k++; }
            return k;
        }

        public static void EnsureJcl(CityMap map)
        {
            if (map != null && (jclMap != map || jcl == null || jcl.Length != map.edges.Length)) BuildJcl(map);
        }

        static void BuildJcl(CityMap map)
        {
            jclMap = map;
            jcl = new bool[map.edges.Length];
            JclCount = 0; JclMetres = 0f; JclAt.Clear();
            var run = new List<int>(8);
            var seen = new bool[map.edges.Length];
            for (int i = 0; i < map.edges.Length; i++)
            {
                var e = map.edges[i];
                if (seen[i] || !Candidate(e)) continue;
                // the run through 2-arm nodes, both ways
                run.Clear(); run.Add(i); seen[i] = true;
                float len = e.length;
                int endA = Walk(map, e, e.a, run, seen, ref len), endB = Walk(map, e, e.b, run, seen, ref len);
                if (endA < 0 || endB < 0 || endA == endB || len > JclMaxM) continue;
                if (!SharesDividedRoad(map, endA, endB, e.name, out string road)) continue;
                foreach (int r in run) jcl[r] = true;
                JclCount++; JclMetres += len;
                if (JclAt.Count < 400)
                    JclAt.Add($"n{endA}-n{endB} ({map.nodes[endA].x:0},{map.nodes[endA].y:0}) {len:0.0} m '{e.name}' across '{road}': e{string.Join(" e", run)}");
            }
        }

        static bool Candidate(CityMap.Edge e) => e.a != e.b && !e.oneway && !e.link && !e.roundabout && !e.tunnel;

        /// <summary>From edge <paramref name="e"/> out through <paramref name="node"/>
        /// along 2-arm nodes: the junction node reached (3+ arms), or -1 (a dead
        /// end, a link that is not a candidate, or too long).</summary>
        static int Walk(CityMap map, CityMap.Edge e, int node, List<int> run, bool[] seen, ref float len)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                var list = map.nodeEdges[node];
                if (list.Count >= 3) return node;
                if (list.Count < 2) return -1;
                int oi = list[0] == e.index ? list[1] : list[0];
                var o = map.edges[oi];
                if (o == e || !Candidate(o)) return -1;
                len += o.length;
                if (len > JclMaxM) return -1;
                run.Add(oi); seen[oi] = true;
                node = o.a == node ? o.b : o.a;
                e = o;
            }
            return -1;
        }

        /// <summary>Both junctions take a one-way, non-link carriageway of one
        /// named road: the crossing is of that divided road's median.</summary>
        static bool SharesDividedRoad(CityMap map, int nA, int nB, string linkName, out string road)
        {
            road = null;
            foreach (int ai in map.nodeEdges[nA])
            {
                var a = map.edges[ai];
                if (!a.oneway || a.link || string.IsNullOrEmpty(a.name)) continue;
                // round 5: a two-way stretch carrying the divided road's own name is
                // that road (its carriageways closing up), not a link across it
                // (8 cases: Beatties Ford e8617 / e20697, Wilkinson e25096, ...)
                if (a.name == linkName) continue;
                foreach (int bi in map.nodeEdges[nB])
                {
                    var b = map.edges[bi];
                    if (b == a || !b.oneway || b.link || b.name != a.name) continue;
                    road = a.name;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// THE KERBS A TURN PASSES (Five Points round 4, 2026-11-03): the plan
        /// stretches of a fan's perimeter (<see cref="FanCorners"/>) that are
        /// not an arm's mouth - its curb returns, chords and carried edge
        /// lines, where the junction's pavement ends - and each arm's two
        /// edges carried straight back from its mouth <see cref="KerbArmM"/>
        /// (a triangle island's sides past the fan: R1b ran onto Trade NB's
        /// island 1.5 m short of the fan's chord), as segment pairs (a0, b0,
        /// a1, b1, ...). CityMode.FilletTurns keeps a turn's path off them.
        /// None without the build's trims.
        /// </summary>
        public const float KerbArmM = 15f;
        public static void FanKerbs(CityMap map, Trims trims, int node, List<Vector2> segs)
        {
            segs.Clear();
            if (map == null || trims == null || trims.atA == null || node < 0 || node >= map.nodeEdges.Length) return;
            var ring = new List<FanCorner>();
            try { FanCorners(map, trims, node, Vector3.zero, ring); }
            catch (System.Exception) { return; }
            if (ring.Count < 3) return;
            var mid = Vector2.zero;
            foreach (var c in ring) mid += new Vector2(c.pos.x, c.pos.z);
            mid /= ring.Count;
            for (int i = 0; i < ring.Count; i++)
            {
                var a3 = ring[i].pos; var b3 = ring[(i + 1) % ring.Count].pos;
                Vector2 a = new Vector2(a3.x, a3.z), b = new Vector2(b3.x, b3.z);
                if (!ring[i].mouthNext) { segs.Add(a); segs.Add(b); continue; }
                // a mouth: its arm's edges, back from the corners
                var m = b - a;
                if (m.sqrMagnitude < 1e-4f) continue;
                var nOut = new Vector2(m.y, -m.x).normalized;
                if (Vector2.Dot(nOut, 0.5f * (a + b) - mid) < 0f) nOut = -nOut;
                segs.Add(a); segs.Add(a + nOut * KerbArmM);
                segs.Add(b); segs.Add(b + nOut * KerbArmM);
            }
            SpNodeKerbs(map, node, segs);
        }
    }
}

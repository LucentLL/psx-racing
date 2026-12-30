using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND A (12-08): MERGES AND SPLITS RUN AS ONE ROAD (the owner on PC108's Uptown Loop, I-277 where US 74 joins
    /// it: "wavy lines on merging highways"). Switch PSX_CITY_MERGEFIX (<see cref="MergeFix"/>).
    ///
    /// THE FAULT. The map draws the two roadways of a merge (or a split) as lines that HOOK into one node: the legs'
    /// last 40-120 m bend toward the trunk's line and meet it at an angle (I-277 at US 74, n2302: I-277's two lanes
    /// run parallel to the four-lane road 3.5 m to its left, bend 4 deg right over the last 50 m, and the four-lane
    /// road leaves the node 8 deg to the left of that; US 74 comes straight in at 7 deg). Every cross-section hangs on
    /// its road's line, so the outer pavement edges, the edge lines beside them, the barrier that follows the edge
    /// and the lanes all take the hook: a bend, a second bend, an angle point at the node - the wavy yellow line.
    /// The joining roadway (a ramp, the other carriageway) meets its host at the same angle at the nose, so its outer
    /// edge and edge line turn there too and the gore's lines cross instead of closing.
    ///
    /// THE THROUGH ROAD BY ITS LANES (<see cref="MergeThroughLeg"/>, read by ComputeTrims). The builder took as the
    /// through road the leg whose last map segment lines up best with the trunk's first - at two roads of one kind a
    /// matter of a tenth of a degree of the mapper's hook. At n2302 that was US 74: I-277's own two lanes were drawn as
    /// a branch joining US 74 from the left (two aux lanes on US 74's left that ran out on the bridge, the four-lane
    /// road's right lanes fading in from nothing), while the lane data says the opposite (the four-lane road's record
    /// adds two lanes on the RIGHT at the node: US 74's). Where the two legs' lanes tile the trunk's and the trunk's
    /// own lane record says which side's lanes are added or dropped at the node, the OTHER leg is the through road
    /// (two legs of one kind only: a ramp is still never the through road while a road is). City-wide 3 nodes change
    /// (n2302, n266, n2958); at the 499 others with such a record the builder already agreed.
    ///
    /// FREEWAYS, EXPRESSWAY CARRIAGEWAYS AND RAMPS ONLY by default (the trunk and the through leg both: class 5, a
    /// one-way class 4 road, or a ramp). A surface street's curbs, walks, slip-lane islands and frontages hang on its
    /// line too: PSX_CITY_MERGEFIX_STREETS=1 lays them by the same rules (not measured or pictured in round A).
    ///
    /// THE FIX is in the ALIGNMENT, once, at load, before anything reads it (the line model, the elevation solve, the
    /// ribbons and paint, shoulders and rumble strips, barriers and rails, traffic lanes, the AI and race lines, ramp
    /// seats, signs and lamps all hang on the road's line, so all of them follow and nothing is moved in the road's
    /// own frame: no lane shifts sideways on its road). At every node where one-way roads join or part (three arms,
    /// all one-way, two in and one out or one in and two out) that the builder draws as a through road with a clipped
    /// branch:
    ///   TRUNK    the trunk's first metres (<see cref="MaTrunkM"/>) are laid on one curve that leaves the node along
    ///            the trunk's own chord (the map's smoothing leaves a 1-3 deg wiggle at a node).
    ///   THROUGH  the leg the trunk continues (the builder's through pair) arrives TANGENT to the trunk: its last
    ///            metres (25 m for each degree of the angle point, 40 m to <see cref="MaReachM"/>, through plain 2-arm joints, never on along a deck or tunnel,
    ///            never past the middle of a road between two junctions) are laid on one cubic from where the map still has it to the node. Its lanes
    ///            keep the place the lane data gives them at the node (the through lanes keep their position).
    ///   BRANCH   (opt-in, PSX_CITY_MERGEFIX_ALIGN=all) the other leg arrives BESIDE the through leg and parallel to it.
    ///            The map's line meets the through leg's lane edge at an angle (the natural nose X). The turn is laid as
    ///            ONE curve tangent to both lines (a fillet: it leaves the map's line T beyond X and meets the lane edge
    ///            T short of X, 2 T = the turn at the branch's minimum radius), then the branch runs beside the host
    ///            for <see cref="MaNoseRunM"/> toward the node (closing <see cref="MaNoseOpenM"/>, so the nose is
    ///            still a point), and only its hidden run in to the node (never drawn where a merge zone stands: the
    ///            host carries its lanes there) comes off the map's line. Its outer edge then runs into the host's
    ///            widened edge with no turn, and the gore's two lines close to a point. (The first draft laid the
    ///            branch through X itself: a reverse curve by construction; see the code.)
    /// The trunk and the through leg are laid again only where the map has an ANGLE POINT at the node (the line gate's
    /// own measure, |2 turn(6 m) - turn(12 m)| of <see cref="MaKinkDeg"/> or more: a curve running smoothly through
    /// the node is left as the map has it). A move under 5 cm is not made;
    /// a move over <see cref="MaCapM"/> is not made either (counted: the map's own geometry is too far off to
    /// reshape blind), nor one over <see cref="MaStructCapM"/> on a deck or in a tunnel, nor any on a road whose edges are measured, nor one that would bring the pavement within
    /// <see cref="MaFrontM"/> of a building (the walk moves with the curb, the wall does not). The node itself never moves; a plain 2-arm joint inside a reshaped stretch moves with it.
    /// </summary>
    public static partial class CityMeshes
    {
        public const float MaReachM = 150f, MaTrunkM = 40f, MaMinM = 12f, MaCapM = 4f, MaMinMoveM = 0.05f, MaBranchMaxDeg = 25f, MaKinkDeg = 0.75f, MaBranchMinDeg = 1.5f, MaStructCapM = 0.3f, MaFrontM = 6f, MaNoseInM = 30f, MaNoseRunM = 12f, MaNoseOpenM = 0.12f, MaNoseSegM = 3f, MaJunctionKeepM = 25f, MaLaySegM = 5f, MaNoseKeepM = 10f;
        /// <summary>PSX_CITY_MERGEFIX_ALIGN: "lanes" (the default since the first city runs, 12-08: the trunk and the
        /// through leg are laid again only at the nodes where the lane data names another through road than the map's
        /// angles do - 3 in the city, the owner's US 74 / I-277 merge among them), "lanesb" (those nodes' branches too),
        /// "thru" (opt-in: every freeway-like merge and split with an angle point at the node - at the Uptown Loop's 37
        /// sweep nodes it fixed some and broke others, n618 through a neighbour's merge zone),
        /// "all" (the branches too: opt-in - on the Uptown Loop's 66 tiles the line gate rose with it, SJOG 52 -> 61 and
        /// STEP 170 -> 179 places: a ramp laid beside its host turns back within the room it has, a reverse curve
        /// tighter than the gate's minimum radius; the gore's closing V reads as a shifting edge line),
        /// "0" (no alignment: the through-road rule alone).</summary>
        public static string MergeAlignMode = MaModeOf(System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_ALIGN"));
        static string MaModeOf(string v) { v = (v ?? "").Trim().ToLowerInvariant(); return v == "0" || v == "off" ? "0" : v == "all" ? "all" : v == "thru" ? "thru" : v == "lanes0" ? "lanes0" : "set"; }
        public static int MaRoundabouts, MaSmooth, MaThroughByLanes, MaFront, MaPointsAdded, MaStreets;
        /// <summary>PSX_CITY_MERGEFIX_STREETS=1: surface streets' merges and splits are laid too (default: freeways,
        /// expressway carriageways and ramps only).</summary>
        public static bool MergeAlignStreets = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_STREETS") == "1";
        public static readonly List<string> MergeAlignLog = new List<string>();
        /// <summary>The edges whose points the last <see cref="MergeAlign"/> moved.</summary>
        public static readonly List<int> MergeAlignEdges = new List<int>();
        public static int MaNodes, MaMouths, MaTrunks, MaThrough, MaBranches, MaOverCap, MaShort, MaNoNose, MaEdgesMoved, MaPointsMoved, MaJointsMoved, MaBranchFlat;
        public static float MaMaxMove, MaMaxHidden, MaMs;
        /// <summary>PSX_CITY_MERGEFIX_SEAT=1: the elevation's seat pass takes the lane data's through road too (12-08's
        /// behaviour). Default off (12-09): THE HEIGHTS ARE SEATED AS THE MAP'S ANGLES SAY, AS BEFORE. At n2302 US 74
        /// comes off a bridge 12 m before its pavement meets I-277's, 0.4 m above I-277's own grade there. Seated as
        /// the lanes say, US 74 (now the branch) had those 12 m to drop: grade breaks of 2.8 and 3.7 % (the line gate's
        /// STEP). Seated as before, I-277 comes up to the bridge's height over its own free run and both roads keep the
        /// profiles they had. The plan (ribbons, lanes, the zone) follows the lanes either way.</summary>
        public static readonly bool MergeSeatByLanes = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_SEAT") == "1";
        public static int MaNotLanes;
        /// <summary>The branches laid (node, edge), for the check's report: has each a merge zone to carry its lanes?</summary>
        public static readonly List<(int node, int edge)> MergeAlignBranches = new List<(int node, int edge)>();

        sealed class MaChain
        {
            public readonly List<Vector2> p = new List<Vector2>(64); public readonly List<float> cum = new List<float>(64);
            // each point's owner (edge, index in its pts) and, at a 2-arm joint, the second owner and the node
            public readonly List<int> e0 = new List<int>(64), i0 = new List<int>(64), e1 = new List<int>(64), i1 = new List<int>(64), node = new List<int>(64);
            public float length; public bool endsAtJunction; public int endNode;
            public Vector2 At(float d, out Vector2 dir)
            {
                int n = p.Count;
                if (d <= 0f) { dir = (p[1] - p[0]).normalized; return p[0]; }
                for (int k = 1; k < n; k++)
                {
                    if (d > cum[k] && k < n - 1) continue;
                    var a = p[k - 1]; var b = p[k]; float seg = cum[k] - cum[k - 1];
                    dir = seg > 1e-5f ? (b - a) / seg : (p[Mathf.Min(n - 1, k + 1)] - a).normalized;
                    return Vector2.LerpUnclamped(a, b, seg > 1e-5f ? Mathf.Clamp01((d - cum[k - 1]) / seg) : 0f);
                }
                dir = (p[n - 1] - p[n - 2]).normalized; return p[n - 1];
            }
            /// <summary>The nearest point of the chain to q: its distance along and q's offset to the left of the
            /// chain's direction (+).</summary>
            public float Project(Vector2 q, out float along)
            {
                float best = float.MaxValue, lat = 0f; along = 0f;
                for (int k = 1; k < p.Count; k++)
                {
                    var a = p[k - 1]; var ab = p[k] - a; float l2 = ab.sqrMagnitude;
                    if (l2 < 1e-8f) continue;
                    float u = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                    var c = a + ab * u; float d2 = (q - c).sqrMagnitude;
                    if (d2 >= best) continue;
                    best = d2; along = cum[k - 1] + (cum[k] - cum[k - 1]) * u;
                    lat = (ab.x * (q.y - a.y) - ab.y * (q.x - a.x)) / Mathf.Sqrt(l2);   // + = left of a -> b
                }
                return lat;
            }
        }

        /// <summary>An arm walked away from a node through plain one-way 2-arm joints.</summary>
        static MaChain MaWalk(CityMap map, CityMap.Edge first, int node, float reach, bool readOnly = false)
        {
            var ch = new MaChain();
            var cur = first; int at = node;
            for (int g = 0; g < 32; g++)
            {
                bool fromA = cur.a == at; int n = cur.pts.Length;
                for (int k = 0; k < n; k++)
                {
                    int pi = fromA ? k : n - 1 - k;
                    if (k == 0 && ch.p.Count > 0) { ch.e1[ch.p.Count - 1] = cur.index; ch.i1[ch.p.Count - 1] = pi; ch.node[ch.p.Count - 1] = at; continue; }
                    var q = cur.pts[pi];
                    ch.cum.Add(ch.p.Count == 0 ? 0f : ch.cum[ch.cum.Count - 1] + Vector2.Distance(ch.p[ch.p.Count - 1], q));
                    ch.p.Add(q); ch.e0.Add(cur.index); ch.i0.Add(pi); ch.e1.Add(-1); ch.i1.Add(-1); ch.node.Add(-1);
                }
                ch.length = ch.cum[ch.cum.Count - 1];
                int far = fromA ? cur.b : cur.a;
                ch.endNode = far;
                var arms = map.nodeEdges[far];
                if (arms.Count != 2) { ch.endsAtJunction = arms.Count >= 3; break; }
                if (ch.length >= reach) break;
                var nx = map.edges[arms[0] == cur.index ? arms[1] : arms[0]];
                if (nx == cur || nx.a == nx.b || !nx.oneway || (nx.a == far) != fromA) { ch.endsAtJunction = true; break; }
                if (!readOnly && (nx.bridge || nx.tunnel || MaMeasured(nx))) break;   // never laid on along a structure or a measured road
                cur = nx; at = far;
            }
            return ch;
        }

        /// <summary>How much of a chain may be laid again from its node: all but 3 m; all but <see cref="MaJunctionKeepM"/>
        /// of a road that runs on to a junction (its mouth there keeps its line); less than half of a road that runs
        /// on to another merge or split (its far end is that one's).</summary>
        static float MaRoom(MaChain ch) => !ch.endsAtJunction ? ch.length - 3f
            : maMergeNodes.Contains(ch.endNode) ? 0.45f * ch.length : Mathf.Max(0.45f * ch.length, ch.length - MaJunctionKeepM);
        static readonly HashSet<int> maMergeNodes = new HashSet<int>();
        /// <summary>The largest move allowed on a road's first piece: a deck or a tunnel is held within
        /// <see cref="MaStructCapM"/> (its structure, its twin and what it spans stand where they are).</summary>
        static float MaCapOf(CityMap.Edge first, float cap) => MaMeasured(first) ? 0f : first.bridge || first.tunnel ? Mathf.Min(cap, MaStructCapM) : cap;
        /// <summary>A road whose pavement edges are MEASURED (JunctionMeasures: offsets off its own line) keeps its line.</summary>
        static bool MaMeasured(CityMap.Edge e) { var m = JunctionMeasures.Current; return m != null && m.edges.ContainsKey(e.index); }

        /// <summary>A cubic from p0 (leaving along d0) to p1 (running on along d1), sampled evenly by length.</summary>
        /// <summary>False where the curve is no road line: it doubles back or bulges (an end direction over 60 deg
        /// off the chord, or the curve over 1.2 times the chord's length).</summary>
        static bool MaCubic(Vector2 p0, Vector2 d0, Vector2 p1, Vector2 d1, List<Vector2> pts, List<float> len)
        {
            pts.Clear(); len.Clear();
            float k = Vector2.Distance(p0, p1);
            if (k < 0.5f) return false;
            var chord = (p1 - p0) / k;
            bool sane = Vector2.Dot(chord, d0) > 0.5f && Vector2.Dot(chord, d1) > 0.5f;
            var t0 = d0 * k; var t1 = d1 * k;
            int m = Mathf.Clamp(Mathf.CeilToInt(k / 0.75f), 24, 400);
            for (int i = 0; i <= m; i++)
            {
                float u = i / (float)m, u2 = u * u, u3 = u2 * u;
                var q = (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * t0 + (-2f * u3 + 3f * u2) * p1 + (u3 - u2) * t1;
                len.Add(i == 0 ? 0f : len[i - 1] + Vector2.Distance(pts[i - 1], q));
                pts.Add(q);
            }
            return sane && len[len.Count - 1] <= 1.2f * k;
        }
        static Vector2 MaCubicAt(List<Vector2> pts, List<float> len, float frac)
        {
            float target = Mathf.Clamp01(frac) * len[len.Count - 1];
            int lo = 0, hi = len.Count - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (len[mid] <= target) lo = mid; else hi = mid; }
            float seg = len[hi] - len[lo];
            return Vector2.LerpUnclamped(pts[lo], pts[hi], seg > 1e-6f ? (target - len[lo]) / seg : 0f);
        }

        // ---- buildings: a road is not laid toward a frontage (the walk moves with the curb, the wall does not) ----
        static Dictionary<long, List<int>> maFoot; static CityMap maFootMap;
        const float MaFootCell = 64f;
        static void MaFootGrid(CityMap map)
        {
            maFootMap = map; maFoot = null;
            if (map.footprints == null || map.footprints.Length == 0) return;
            maFoot = new Dictionary<long, List<int>>(1 << 14);
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f == null || f.pts == null || f.pts.Length < 3) continue;
                float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                foreach (var q in f.pts) { if (q.x < x0) x0 = q.x; if (q.x > x1) x1 = q.x; if (q.y < z0) z0 = q.y; if (q.y > z1) z1 = q.y; }
                int cx0 = Mathf.FloorToInt(x0 / MaFootCell), cx1 = Mathf.FloorToInt(x1 / MaFootCell), cz0 = Mathf.FloorToInt(z0 / MaFootCell), cz1 = Mathf.FloorToInt(z1 / MaFootCell);
                if (cx1 - cx0 > 12 || cz1 - cz0 > 12) continue;
                for (int cx = cx0; cx <= cx1; cx++)
                    for (int cz = cz0; cz <= cz1; cz++)
                    {
                        long k = ((long)cx << 32) ^ (uint)cz;
                        if (!maFoot.TryGetValue(k, out var l)) maFoot[k] = l = new List<int>(4);
                        l.Add(i);
                    }
            }
        }
        /// <summary>A building's wall within r of p, or p inside one.</summary>
        static bool MaFrontage(Vector2 p, float r)
        {
            if (maFoot == null) return false;
            int cx0 = Mathf.FloorToInt((p.x - r) / MaFootCell), cx1 = Mathf.FloorToInt((p.x + r) / MaFootCell), cz0 = Mathf.FloorToInt((p.y - r) / MaFootCell), cz1 = Mathf.FloorToInt((p.y + r) / MaFootCell);
            float r2 = r * r;
            for (int cx = cx0; cx <= cx1; cx++)
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    if (!maFoot.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l)) continue;
                    foreach (int fi in l)
                    {
                        var pts = maFootMap.footprints[fi].pts; bool inside = false;
                        for (int a = pts.Length - 1, b = 0; b < pts.Length; a = b++)
                        {
                            Vector2 dd = pts[b] - pts[a]; float l2 = dd.sqrMagnitude;
                            float tt = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - pts[a], dd) / l2) : 0f;
                            if ((pts[a] + dd * tt - p).sqrMagnitude < r2) return true;
                            if ((pts[b].y > p.y) != (pts[a].y > p.y) && p.x < (pts[a].x - pts[b].x) * (p.y - pts[b].y) / (pts[a].y - pts[b].y) + pts[b].x) inside = !inside;
                        }
                        if (inside) return true;
                    }
                }
            return false;
        }

        static readonly List<(int k, Vector2 q)> maMoves = new List<(int, Vector2)>(128);
        static readonly List<(int edge, float key, Vector2 q)> maIns = new List<(int, float, Vector2)>(64);

        /// <summary>One cubic of a laid stretch: the chain's points between d0 and d1 (chain distances, as the chain
        /// stands before the lay) go onto the curve from (p0, dir0) to (p1, dir1).</summary>
        sealed class MaPiece
        {
            public float d0, d1; public Vector2 p0, dir0, p1, dir1; public bool sane;
            public readonly List<Vector2> pts = new List<Vector2>(128); public readonly List<float> len = new List<float>(128);
            public MaPiece(float d0, float d1, Vector2 p0, Vector2 dir0, Vector2 p1, Vector2 dir1)
            { this.d0 = d0; this.d1 = d1; this.p0 = p0; this.dir0 = dir0; this.p1 = p1; this.dir1 = dir1; sane = d1 - d0 > 0.5f && MaCubic(p0, dir0, p1, dir1, pts, len); }
        }
        static readonly List<MaPiece> maOne = new List<MaPiece>(1);

        /// <summary>The laid position of chain distance c (false: outside every piece - the line stays).</summary>
        static bool MaPieceAt(List<MaPiece> pieces, float c, out Vector2 q)
        {
            foreach (var pc in pieces)
            {
                if (c < pc.d0 - 1e-3f || c > pc.d1 + 1e-3f) continue;
                q = c <= pc.d0 + 1e-3f ? pc.p0 : c >= pc.d1 - 1e-3f ? pc.p1 : MaCubicAt(pc.pts, pc.len, (c - pc.d0) / (pc.d1 - pc.d0));
                return true;
            }
            q = default; return false;
        }

        /// <summary>Lay the chain's points between d0 and d1 (chain distances) on the cubic from (p0, dir0) to
        /// (p1, dir1). Returns the largest move (0: none made, under the least move; over the cap or no curve: -1;
        /// toward a building's frontage: -2).</summary>
        static float MaLay(CityMap map, MaChain ch, float d0, float d1, Vector2 p0, Vector2 dir0, Vector2 p1, Vector2 dir1, float cap, HashSet<int> touched, bool commit = true)
        {
            maOne.Clear(); maOne.Add(new MaPiece(d0, d1, p0, dir0, p1, dir1));
            // tried first; made with a vertex every MaLaySegM at most (the map's own stand up to 25 m apart on a straight:
            // a curve laid on three of them is two angle points the line gate reads as kinks)
            float mv = MaLay(map, ch, maOne, cap, touched, false, 0f);
            if (mv > 0f && commit) MaLay(map, ch, maOne, cap, touched, true, MaLaySegM);
            return mv;
        }

        /// <summary>Lay the chain on several cubics at once (each over its own stretch of chain distances, the
        /// stretches end to end; every distance is the chain's as it stands, so no piece is read off another's
        /// moves). maxSeg > 0 (a branch at its nose): the laid stretch also gets a vertex every maxSeg metres at
        /// most (the map's own are 4-9 m apart: too few to hold a curve that runs beside another road to a few
        /// centimetres) and is laid whatever its largest move; the chain's own arrays are then STALE.</summary>
        /// <param name="hiddenTo">The chain distance up to which the MAP's line lies under the host's lanes (a branch from
        /// its node to the natural nose): there the laid line is judged against the host's lane edge it now runs beside,
        /// not against the map's line - its points may move twice the cap (never on a structure) and its vertices are not
        /// held to the no-new-corner rule (the curve is a cubic with a vertex every 3 m).</param>
        static float MaLay(CityMap map, MaChain ch, List<MaPiece> pieces, float cap, HashSet<int> touched, bool commit, float maxSeg, float hiddenTo = -1f)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var pc in pieces) { if (!pc.sane) return -1f; lo = Mathf.Min(lo, pc.d0); hi = Mathf.Max(hi, pc.d1); }
            maMoves.Clear();
            float worst = 0f, worstHid = 0f;
            for (int k = 1; k < ch.p.Count; k++)
            {
                if (ch.cum[k] <= lo + 1e-3f) continue;
                if (ch.cum[k] >= hi - 1e-3f) break;
                if (!MaPieceAt(pieces, ch.cum[k], out var q)) continue;
                float mvd = Vector2.Distance(q, ch.p[k]);
                if (ch.cum[k] < hiddenTo - 1e-3f) worstHid = Mathf.Max(worstHid, mvd); else worst = Mathf.Max(worst, mvd);
                maMoves.Add((k, q));
            }
            if (worst > cap || worstHid > (cap <= MaStructCapM + 1e-3f ? cap : 2f * MaCapM)) return -1f;
            if (Mathf.Max(worst, worstHid) < MaMinMoveM && !(commit && maxSeg > 0f)) return 0f;
            // no new corner: a vertex of the laid line may not turn 15 deg or more unless the map's own line turned
            // within 8 deg of that there (a branch whose own curve past the nose is too tight to lay in the room it has)
            if (maMoves.Count > 0)
            {
                int kA = Mathf.Max(1, maMoves[0].k - 1), kB = Mathf.Min(ch.p.Count - 2, maMoves[maMoves.Count - 1].k + 1);
                Vector2 New(int k) { foreach (var mv in maMoves) if (mv.k == k) return mv.q; return ch.p[k]; }
                for (int k = kA; k <= kB; k++)
                {
                    if (ch.cum[k] < hiddenTo - 1e-3f) continue;
                    Vector2 a = New(k - 1), b = New(k), c = New(k + 1);
                    if ((b - a).sqrMagnitude < 0.01f || (c - b).sqrMagnitude < 0.01f) continue;
                    float tn = Vector2.Angle(b - a, c - b);
                    if (tn >= 15f && tn > Vector2.Angle(ch.p[k] - ch.p[k - 1], ch.p[k + 1] - ch.p[k]) + 8f) return -1f;
                }
            }
            // toward a frontage: a point moved 0.3 m or more whose pavement would stand within MaFrontM of a wall
            foreach (var (k, q) in maMoves)
                if ((q - ch.p[k]).sqrMagnitude >= 0.09f && MaFrontage(q, map.edges[ch.e0[k]].HalfMax + MaFrontM)) return -2f;
            if (!commit) return Mathf.Max(worst, worstHid);
            // the new vertices between the map's own, from the lines as they stand (before the moves below)
            maIns.Clear();
            if (maxSeg > 0f)
                for (int k = 1; k < ch.p.Count; k++)
                {
                    float c0 = ch.cum[k - 1], c1 = ch.cum[k];
                    if (c1 <= lo + 1e-3f || c0 >= hi - 1e-3f) continue;
                    float len = c1 - c0; int m = Mathf.CeilToInt(len / maxSeg) - 1;
                    if (m <= 0) continue;
                    int E = ch.e0[k], ik = ch.i0[k], ikm = ch.e0[k - 1] == E ? ch.i0[k - 1] : ch.i1[k - 1];
                    if (ikm < 0 || Mathf.Abs(ik - ikm) != 1) continue;
                    for (int j = 1; j <= m; j++)
                    {
                        float f = j / (float)(m + 1), c = c0 + len * f;
                        if (!MaPieceAt(pieces, c, out var q)) q = Vector2.Lerp(ch.p[k - 1], ch.p[k], f);
                        maIns.Add((E, Mathf.Lerp(ikm, ik, f), q));
                    }
                }
            foreach (var (k, q) in maMoves)
            {
                ch.p[k] = q;
                map.edges[ch.e0[k]].pts[ch.i0[k]] = q; touched.Add(ch.e0[k]);
                if (ch.e1[k] >= 0) { map.edges[ch.e1[k]].pts[ch.i1[k]] = q; touched.Add(ch.e1[k]); map.nodes[ch.node[k]] = q; MaJointsMoved++; }
                MaPointsMoved++;
            }
            if (maIns.Count > 0)
            {
                maIns.Sort((x, y) => x.edge != y.edge ? x.edge.CompareTo(y.edge) : x.key.CompareTo(y.key));
                for (int a = 0; a < maIns.Count;)
                {
                    int b = a; while (b < maIns.Count && maIns[b].edge == maIns[a].edge) b++;
                    var e = map.edges[maIns[a].edge];
                    var np = new Vector2[e.pts.Length + (b - a)];
                    int w = 0, q = a;
                    for (int i = 0; i < e.pts.Length; i++)
                    {
                        np[w++] = e.pts[i];
                        while (q < b && maIns[q].key < i + 1) np[w++] = maIns[q++].q;
                    }
                    e.pts = np; e.s = new float[np.Length];
                    touched.Add(e.index); MaPointsAdded += b - a;
                    a = b;
                }
            }
            else
            {
                for (int k = 1; k < ch.p.Count; k++) ch.cum[k] = ch.cum[k - 1] + Vector2.Distance(ch.p[k - 1], ch.p[k]);
                ch.length = ch.cum[ch.cum.Count - 1];
            }
            MaMaxMove = Mathf.Max(MaMaxMove, worst); MaMaxHidden = Mathf.Max(MaMaxHidden, worstHid);
            return Mathf.Max(worst, worstHid);
        }

        /// <summary>AASHTO Green Book Table 3-7 (e max 4 %; 6 % from 65 mph), as the line gate has it (LineGateRules.MinRadiusM).</summary>
        static float MaMinRadiusM(float mph)
        {
            float[] v = { 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70 };
            float[] ft = { 42, 86, 154, 250, 371, 533, 711, 926, 1190, 1500, 1660, 2040 };
            if (mph <= v[0]) return ft[0] * 0.3048f;
            for (int i = 1; i < v.Length; i++) if (mph <= v[i]) return Mathf.Lerp(ft[i - 1], ft[i], (mph - v[i - 1]) / (v[i] - v[i - 1])) * 0.3048f;
            return ft[ft.Length - 1] * 0.3048f;
        }

        static Vector2 MaRot(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>A leg's lanes' edge off its line on the side toward a point beside it (its extent there less
        /// the shoulder), from the lane data alone (no ease is built yet).</summary>
        static float MaLaneEdge(CityMap.Edge e, bool left)
        {
            if (e.lmPlus == 0f && e.lmMinus == 0f) return Mathf.Max(0f, e.width * 0.5f - (left ? e.shl : e.shr));
            return Mathf.Max(0f, left ? e.lmPlus - e.shl : e.lmMinus - e.shr);
        }

        /// <summary>A node where one-way roads join or part: three arms, all one-way, two in and one out (a merge)
        /// or one in and two out (a split), none a roundabout's. legL / legR: the two legs by the side of travel.</summary>
        public static bool MergeNode(CityMap map, int n, out CityMap.Edge trunk, out CityMap.Edge legL, out CityMap.Edge legR, out bool merge)
        {
            trunk = legL = legR = null; merge = false;
            var arms = map.nodeEdges[n];
            if (arms == null || arms.Count != 3) return false;
            CityMap.Edge i0 = null, i1 = null, o0 = null, o1 = null; int nin = 0, nout = 0;
            foreach (int ei in arms)
            {
                var e = map.edges[ei];
                if (e.a == e.b || !e.oneway || e.roundabout || e.pts.Length < 2 || e.length < 0.5f) return false;
                if (e.b == n) { if (nin == 0) i0 = e; else i1 = e; nin++; } else { if (nout == 0) o0 = e; else o1 = e; nout++; }
            }
            if (!((nin == 2 && nout == 1) || (nin == 1 && nout == 2))) return false;
            merge = nin == 2;
            trunk = merge ? o0 : i0; var la = merge ? i0 : o0; var lb = merge ? i1 : o1;
            var td = merge ? trunk.TangentAt(0f) : trunk.TangentAt(trunk.length);
            var nl = new Vector2(-td.y, td.x);
            Vector2 Away(CityMap.Edge e) => e.PointAt(e.a == n ? Mathf.Min(15f, e.length) : Mathf.Max(0f, e.length - 15f));
            float xa = Vector2.Dot(Away(la) - map.nodes[n], nl), xb = Vector2.Dot(Away(lb) - map.nodes[n], nl);
            legL = xa >= xb ? la : lb; legR = xa >= xb ? lb : la;
            return true;
        }

        static int MaLanes(CityMap.Edge e) => e.lanes > 0 ? e.lanes : RoadProfiles.All[e.profile].lanes;

        /// <summary>THE THROUGH ROAD BY ITS LANES: at a merge or split whose two legs are of one kind (both roads or
        /// both ramps) and whose lanes tile the trunk's, the trunk's own lane record at the node (TAPR) says which
        /// side's lanes are added or dropped there; they are that side's leg's, so the other leg is the through road.
        /// Null: the lane data does not say (the builder's angle rule decides, as before).</summary>
        /// <summary>Nodes the lane-data rule is HELD BACK at, on the export it was measured on (PSX_CITY_MERGEFIX_ALL=1: none
        /// held), 12-09. n266 (a split of two ramps at I-77 / Brookshire): with the rule its outer edge read the same
        /// (5.59 -> 5.63 m, 34 deg) and the line gate rose there (SJOG +2, SHIFT +1, STEP +1, SURFACE +1). n2958 (two
        /// ramps merging at I-77 / I-277 west): its numbers were better (outer edge 2.42 -> 1.26 m, 14.6 -> 9.6 deg; the
        /// line gate 5 rows gone, 2 new) but the plan picture showed a piece of barrier about 17 m long standing in the
        /// merged pavement between the lanes and square patches round it, and a new 2 m SURFACE patch at n639, the split
        /// the merged ramp feeds 280 m on. Both stay as the map's angles have them until worked on in their own right.</summary>
        static readonly HashSet<int> MergeHeldNodes = new HashSet<int> { 266, 2958 };
        /// <summary>THE SET (12-13): the merge / split nodes the alignment acts at with PSX_CITY_MERGEFIX_ALIGN unset ("set"):
        /// each was measured on its own tiles (the Merges check better, the line gate with no class up, rounds B and C's
        /// checks no worse, its picture looked at) on the export <see cref="MergeHeldGraph"/>. At a node of the set: the
        /// through road is the lane data's where it says, the trunk and the through leg are laid tangent (together or
        /// not at all), the other leg turns in on one curve, the nose's cut and the rail-end rule apply.
        /// PSX_CITY_MERGEFIX_NODES="a,b,c" replaces the set (a measuring run).</summary>
        public static readonly HashSet<int> MergeSetNodes = MaSetOf(System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_NODES"));
        static HashSet<int> MaSetOf(string v)
        {
            var set = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(v)) { foreach (int n in MergeSetDefault) set.Add(n); return set; }
            foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
            return set;
        }
        // 2302: I-277 where US 74 joins it (PC110, 12-09). 12-13, of the 30 freeway-like merges and splits on the Uptown Loop tried:
        // 2296 (the on-ramp e1415 onto I-277: met the freeway at 13 deg, now one 55 m curve to a nose 78 m out; its edge line's
        // 34.8 deg point is gone). The other 28 are OUT, each with its measured reason (HANDOFF, round A 12-13): the turn has
        // no room at the ramp's speed, a deck, a neighbour's zone dropped (2958), the check or the line gate worse, or the
        // numbers better but the road still not smooth to the eye (3651: its ramp still pinches to a point).
        // a property, not a field: MergeSetNodes above is filled in the type initializer, where a field declared after it is
        // still null (12-13: the first run without PSX_CITY_MERGEFIX_NODES threw there)
        // (12-13 late) + 267 and 4134, two style G noses on I-77 where the corner was the ramp's own angle: the ramp now
        // arrives on one curve (5.6 and 10.8 deg > 1.7 deg at the nose; the corrected check's corner 4.6 > 0 and 10.5 > 0 deg,
        // no step at either). The line gate gains a SHIFT row at n267 (the gore's lines closing) and two 0.8 deg rows 250 m on.
        static int[] MergeSetDefault => new[] { 2302, 2296, 267, 4134 };
        const uint MergeHeldGraph = 0xb2aa3453u;
        static readonly bool MergeHeldOff = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_ALL") == "1";

        public static CityMap.Edge MergeThroughLeg(CityMap map, int n)
        {
            if (!MergeFix.On || !MergeNode(map, n, out var trunk, out var legL, out var legR, out _)) return null;
            if (!MergeHeldOff && map.listHash == MergeHeldGraph && MergeHeldNodes.Contains(n) && !MergeSetNodes.Contains(n)) return null;
            if (legL.link != legR.link) return null;
            if (MaLanes(legL) + MaLanes(legR) != MaLanes(trunk)) return null;
            int end = trunk.a == n ? 0 : 1;
            bool hasL = LineModel.TaprAtEnd(trunk.index, end, 0, out var tL), hasR = LineModel.TaprAtEnd(trunk.index, end, 1, out var tR);
            CityMap.Edge want = null;
            if (hasR && !hasL && Mathf.Abs(tR.dw - MaLanes(legR) * RoadProfiles.LaneM) <= 1.2f) want = legL;
            else if (hasL && !hasR && Mathf.Abs(tL.dw - MaLanes(legL) * RoadProfiles.LaneM) <= 1.2f) want = legR;
            if (want == null || Vector2.Dot(OutDir(want, n), OutDir(trunk, n)) >= ThroughCos) return null;
            return want;
        }

        /// <summary>The nodes whose through pair the lane data changed in the last trims solves.</summary>
        public static readonly HashSet<int> MergeThroughNodes = new HashSet<int>();

        /// <summary>ComputeTrims' through pair at a 3-arm node, from the lane data where it says (arms: the node's
        /// arms as ComputeTrims lists them).</summary>
        /// <summary>PSX_CITY_MERGEFIX_CUT (12-09): the cut at a merge zone's nose. The joining ribbon's last section lies
        /// on its host's cross-line at the nose N, its columns' corners between the host's own (the host has other
        /// columns there: it has just widened by the joining lanes) - T-junctions all along that line, a hairline of
        /// whatever is behind showing. With the cut (a) the host's 2 cm step span at N is plain pavement (it was drawn in
        /// the host's columns, the shoulder's rumble strip dragged 7.3 m sideways across the joining lanes: the specks the
        /// owner's join showed, CityMeshes.EmitRibbon) and (b) the joining ribbon's last section laps
        /// <see cref="MergeCutLapM"/> past N over the host's widened ribbon, at the host's height. (No paint is drawn
        /// across the step: the line gate's KINK / SURFACE at such a nose is its own chaining of the gore's closing line,
        /// which ends at N, into the outer edge line, which starts there.) "0" off;
        /// "all" every zone in the city (NOT proven city-wide: opt-in); unset: the zones at <see cref="MergeCutNodes"/>
        /// on the export it was measured on (n2302, the owner's US 74 / I-277 join).</summary>
        public static readonly string MergeCutMode = MaCutOf(System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_CUT"));
        static string MaCutOf(string v) { v = (v ?? "").Trim().ToLowerInvariant(); return v == "0" || v == "off" ? "0" : v == "all" ? "all" : "nodes"; }
        /// <summary>(12-13 night) the nodes whose nose is cut: the alignment's set and, beside it, the nodes where the cut
        /// alone was measured (the edge line no longer steps a lane sideways across the nose's 2 cm span).
        /// PSX_CITY_MERGEFIX_CUTNODES="a,b" replaces those extra nodes (a measuring run). Made on first use, never in
        /// the type initializer.</summary>
        static HashSet<int> mergeCutNodes;
        static HashSet<int> MergeCutNodes
        {
            get
            {
                if (mergeCutNodes != null) return mergeCutNodes;
                var set = new HashSet<int>(MergeSetNodes);
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_CUTNODES");
                // 12-13 night: NO extra node by default. Tried at 12 loop nodes with the nose rule: the line gate's rows on the
                // loop fall 1423 > 1415 with no class up (a square ribbon end over the host gone at n618, n412, n2065, n10167;
                // the edge line's 3.4 m in 4 m at n794; the other nose on n2861's host), round B's and C's checks the same,
                // BUT the frames from the driver's seat are the same to the pixel at 7 of them: a lower count, not a fix
                // he can see. Measured candidates: 794, 2861, 618, 412, 2065, 10167, 4134.
                if (string.IsNullOrWhiteSpace(v)) { foreach (int n in new int[] { }) set.Add(n); }
                else foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeCutNodes = set;
            }
        }

        // ----------------------------------------------------------------
        //  THE NOSE (round A, 12-13 night). The owner: "wavy lines on merging highways". At a style T zone the ramp's
        //  outer edge and edge line arrived at N at the ramp's own angle, turned parallel to the host AT N (a corner
        //  of that angle), eased to a full lane, ran, and left on a second S-curve. Now, at the nodes of
        //  MergeNoseNodes, they run from the ramp's own outer edge at N to nothing on ONE cubic over the zone's whole
        //  length, with the ramp's direction at N and the host's at the end (LineModel.Ease.auxOne). The host's own
        //  lanes and lines do not move; the zone's end and the host pieces that carry it are the same.
        //  PSX_CITY_MERGEFIX_NOSE: "0" off; "all" every style T zone on the export (not proven: opt-in); unset: the
        //  nodes of the set. PSX_CITY_MERGEFIX_NOSENODES="a,b" replaces the set (a measuring run).
        // ----------------------------------------------------------------
        static string mergeNoseMode; static HashSet<int> mergeNoseNodes;
        public static readonly List<int> MergeNoseZones = new List<int>();
        public static readonly List<string> MergeNoseLeft = new List<string>();
        public static string MergeNoseMode { get { if (mergeNoseMode == null) { string v = (System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_NOSE") ?? "").Trim().ToLowerInvariant(); mergeNoseMode = v == "0" || v == "off" ? "0" : v == "all" ? "all" : "nodes"; } return mergeNoseMode; } }
        /// <summary>The nodes whose style T zones take the one-taper nose (lazily made: nothing here is read in the type initializer).</summary>
        public static HashSet<int> MergeNoseNodes
        {
            get
            {
                if (mergeNoseNodes != null) return mergeNoseNodes;
                var set = new HashSet<int>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_NOSENODES");
                // 12-13 night: n3651 and n266 (the two loop zones that are a taper from the nose with the angle in range): the
                // outer line's corner at the nose 4.7 > under 2 deg and 4.3 > 0.9 deg, the line gate with no class up, rounds
                // B and C the same. TURNED ON BY THE COORDINATOR (12-13 21:50) from the noon sheets, AGAINST the Y check as it
                // then stood: it read worse at n3651 because its outer edge hopped onto I-77's pavement edge (HANDOFF).
                if (string.IsNullOrWhiteSpace(v)) { foreach (int n in new int[] { 3651, 266 }) set.Add(n); }
                else foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeNoseNodes = set;
            }
        }
        // ONE PAVEMENT THROUGH A MERGE (12-13 night). A ramp and its host can be of two ages (two tones of asphalt); the
        // ramp's ribbon ends on the nose's cross-line, so its darker (or lighter) lane ended in a point at the nose.
        // At the nodes of MergeAgeNodes the ramp's pieces up to and holding the nose take the host's age: the tone
        // changes at the ramp's far node instead, square across it, like a pavement joint.
        // PSX_CITY_MERGEFIX_AGENODES="a,b" replaces the set (a measuring run); "0" none.
        static HashSet<int> mergeAgeNodes;
        static readonly Dictionary<int, CityMap.Edge> mergeAgeHost = new Dictionary<int, CityMap.Edge>();
        public static readonly List<string> MergeAgeLog = new List<string>();
        public static HashSet<int> MergeAgeNodes
        {
            get
            {
                if (mergeAgeNodes != null) return mergeAgeNodes;
                var set = new HashSet<int>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_AGENODES");
                // 12-13 late: n3651 (the loop's ramp e5237 was a darker lane that ended in a point at the nose; it now has
                // its host's tone to the merge, and the change of tone is at its far node n318)
                if (string.IsNullOrWhiteSpace(v)) { foreach (int n in new int[] { 3651 }) set.Add(n); }
                else foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeAgeNodes = set;
            }
        }
        /// <summary>After every zones build: the ramps that take their host's age.</summary>
        static void MergeAgesNow(CityMap map)
        {
            PlainBridges(map); BridgeWalks(map); mergeAgeHost.Clear(); MergeAgeLog.Clear(); if (LineModel.LinkAgeOn) LinkAges(map); if (ThruToneOn) StubAges(map); PlaceAges(map);
            if (!MergeFix.On || map.listHash != MergeHeldGraph || MergeAgeNodes.Count == 0) return;
            foreach (var z in Zones)
            {
                if (!MergeAgeNodes.Contains(z.node)) continue;
                var H = map.edges[z.endHost];
                foreach (var c in z.cuts) if (c.edge != H.index) mergeAgeHost[c.edge] = H;
                MergeAgeLog.Add($"n{z.node}: the ramp e{z.cutEdge} takes the age of its host e{H.index}");
            }
        }

        // THE TURN MEETS FURTHER OUT (12-13/14, NOT PROVEN: opt-in with PSX_CITY_MERGEFIX_MEETOUT=1; it laid nothing at the three
        // nodes tried - n932, n2938, n406 have 9, -1 and 1.5 m before their meeting point, and a curve that leaves the
        // host's line that close to the map's corner is an S). Unset: the turn is left where it has no room, as before.
        public static readonly bool MergeMeetOutOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_MEETOUT") == "1";
        public static int MaMeetOut;
        public static readonly float MergeMeetOutRatio = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_MEETRATIO"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mr) ? mr : 0.33f;

        // THE TRUNK'S OWN WOBBLE (12-13/14): node -> reach (m). PSX_CITY_MERGEFIX_SMOOTH="318:130,..." replaces the set; "0" none.
        static Dictionary<int, float> mergeSmoothNodes;
        public static readonly List<string> MergeSmoothLog = new List<string>();
        public static Dictionary<int, float> MergeSmoothNodes
        {
            get
            {
                if (mergeSmoothNodes != null) return mergeSmoothNodes;
                var set = new Dictionary<int, float>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_SMOOTH");
                if (string.IsNullOrWhiteSpace(v)) set[318] = 130f;   // (12-14) n318 (u05950): the dashes and the right edge line before the split
                else
                    foreach (var q in v.Split(',', ' ', ';', '+'))
                    {
                        var kv = q.Split(':');
                        if (kv.Length == 2 && int.TryParse(kv[0].Trim(), out int n) && float.TryParse(kv[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)) set[n] = r;
                    }
                return mergeSmoothNodes = set;
            }
        }

        // THE MIRROR TAPER (12-13 night): PSX_CITY_MERGEFIX_MIRROR "0" off; "all" every style T zone whose taper runs past
        // its node (not proven: opt-in); unset: the nodes of the set. PSX_CITY_MERGEFIX_MIRRORNODES="a,b" replaces the set.
        static string mergeMirrorMode; static HashSet<int> mergeMirrorNodes;
        public static readonly List<string> MergeMirrorLog = new List<string>();
        static readonly HashSet<int> mergeMirrorZones = new HashSet<int>();
        /// <summary>A zone whose trunk's own ease was mirrored (this zones build): its aux marks run through the taper.</summary>
        static bool MergeMirrorZone(MergeZone z) => z != null && mergeMirrorZones.Contains(z.id);
        public static string MergeMirrorMode { get { if (mergeMirrorMode == null) { string v = (System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_MIRROR") ?? "").Trim().ToLowerInvariant(); mergeMirrorMode = v == "0" || v == "off" ? "0" : v == "all" ? "all" : "nodes"; } return mergeMirrorMode; } }
        public static HashSet<int> MergeMirrorNodes
        {
            get
            {
                if (mergeMirrorNodes != null) return mergeMirrorNodes;
                var set = new HashSet<int>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_MIRRORNODES");
                if (string.IsNullOrWhiteSpace(v)) { foreach (int n in new int[] { 932 }) set.Add(n); }   // (12-14) n932: taken on the look, with its lanes' lines
                else foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeMirrorNodes = set;
            }
        }
        static bool MergeMirrorAt(CityMap map, MergeZone z)
        {
            if (!MergeFix.On || z == null || z.style != 'T' || z.bay || z.backToBack || z.lt <= 1f || z.xf > 0.5f || map.listHash != MergeHeldGraph) return false;
            return MergeMirrorMode == "all" || (MergeMirrorMode == "nodes" && MergeMirrorNodes.Contains(z.node));
        }
        // A ZONE ON A TWIN DECK (12-13/14): the zones pass rejects a merge whose host is one carriageway of a twin-deck union
        // ("on a twin deck"), and the entering lane then has no aux lane: the host's solid edge line and rumble strip run
        // between it and the through lanes and it ends against the deck's parapet (n2865, n2947 on the Uptown Loop). The
        // nodes of the set keep their zone. DEFAULT NO NODE (12-14). Tried at n2865, n2947 and n2938: from the road each is
        // the better merge by far (a dotted line and a taper where the lane was walled off) and the Y check falls to 0 at
        // all three, but round C's bridge check reads the see-through openings under the two decks' approaches LARGER
        // with the zone on (n2947: 2.5 -> 5.0 m and 1 -> 8 m; n2865: 4.5 -> 6.0 m), n2938 opens a 2 cm gap in the median
        // Jersey, and the line gate reads the host's edge line across each nose as a 47 deg corner (clean in plan).
        // PSX_CITY_MERGEFIX_DECKZONES="2865,2947" turns them on.
        static HashSet<int> mergeDeckZoneNodes;
        public static HashSet<int> MergeDeckZoneNodes
        {
            get
            {
                if (mergeDeckZoneNodes != null) return mergeDeckZoneNodes;
                var set = new HashSet<int>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_DECKZONES");
                if (!string.IsNullOrWhiteSpace(v)) foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeDeckZoneNodes = set;
            }
        }
        // (LANES-12, 12-23) with a lane plan on, the elevation solve puts two I-277 pieces beside these noses (e2325, e2155) on a twin deck they are
        // not on without one, though no road there is planned, and the ramps e273 and e372 lost their merge lanes. They keep them by name.
        static readonly int[] PlanDeckZoneNodes = { 493, 677 };
        static bool MergeDeckZoneAt(CityMap map, int n) => map.listHash == MergeHeldGraph && (MergeFix.On && MergeDeckZoneNodes.Contains(n) || SurveyLanesOn && System.Array.IndexOf(PlanDeckZoneNodes, n) >= 0);

        // THE SECOND LANE OPENS ON A TAPER (12-13/14): a split whose ramp brings more lanes than OSM drops at the node (n2861:
        // one lane dropped, a two-lane ramp). The pavement already widens to the ramp's width between the node and the nose;
        // the edge line stayed one lane out (the forks rule follows the pavement only on 12 : 1 or flatter; n2861 is 11.9 : 1)
        // and the second lane began at a point at the nose, 4.3 m outside the line. At a node of the set the edge line
        // follows on 10 : 1 or flatter and the lane line between the ramp's lanes starts where the outer lane has 0.6 of
        // its width. PSX_CITY_MERGEFIX_OPENNODES="a,b" sets the nodes. DEFAULT NO NODE (12-14, tried at n2861 and left out: the
        // edge line then meets the ramp's at the nose, 9.00 against 9.17 m where it stood 4.3 m inside, but a 14 m piece
        // of rumble strip is left in the exit lane, the check reads 12 m of wide lane with no line, and the line gate a
        // 3.65 m shift in 44 m that wants 54 m and a 3 m patch at the nose).
        static HashSet<int> mergeOpenNodes;
        public static readonly List<string> MergeOpenLog = new List<string>();
        static readonly Dictionary<int, int> mergeOpenZones = new Dictionary<int, int>();
        /// <summary>The lanes an OPEN zone's aux marks carry (the ramp's), else the zone's own k.</summary>
        static int MergeOpenLanes(MergeZone z) => z != null && mergeOpenZones.TryGetValue(z.id, out int n) ? n : z.k;
        public static HashSet<int> MergeOpenNodes
        {
            get
            {
                if (mergeOpenNodes != null) return mergeOpenNodes;
                var set = new HashSet<int>();
                string v = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_OPENNODES");
                if (string.IsNullOrWhiteSpace(v)) { foreach (int n in new int[] { }) set.Add(n); }
                else foreach (var q in v.Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int n)) set.Add(n);
                return mergeOpenNodes = set;
            }
        }
        static bool MergeOpenAt(CityMap map, MergeZone z)
        {
            if (!MergeFix.On || z == null || z.merge || z.bay || z.backToBack || map.listHash != MergeHeldGraph || !MergeOpenNodes.Contains(z.node)) return false;
            float dw = z.brLaneW - z.target;
            if (dw < 0.3f || z.ls < LineModel.AuxOpenRatio * dw) { MergeOpenLog.Add($"n{z.node}: the ramp's lanes are {dw:0.00} m wider than the aux lane over {z.ls:0.0} m (10 : 1 or flatter wanted; left)"); return false; }
            int lanes = Mathf.Max(z.k, Mathf.RoundToInt(z.brLaneW / RoadProfiles.LaneM));
            mergeOpenZones[z.id] = lanes;
            MergeOpenLog.Add($"n{z.node}: the edge line follows the pavement out {dw:0.00} m over {z.ls:0.0} m ({z.ls / dw:0.0} : 1) to the ramp's {lanes} lanes at its nose");
            return true;
        }
        static bool MergeNoseAt(CityMap map, MergeZone z)
        {
            if (!MergeFix.On || z == null || z.style != 'T' || z.k != 1 || z.bay || z.backToBack || z.lt <= 1f || map.listHash != MergeHeldGraph) return false;
            if (MergeNoseMode == "0" || (MergeNoseMode == "nodes" && !MergeNoseNodes.Contains(z.node))) return false;
            // only a zone that is a taper from its nose already (a full-width run, the owner's DOT length, stays as it is;
            // a two-lane ramp's lanes do not taper away together), and only where the ramp's angle lets ONE curve of the
            // standard length be tangent to it (tan x length / width between 1 and 3: flatter, the old S-curve is as
            // good; steeper, the taper would be spent in its first metres: measured at n618, 29 deg)
            if (z.xf < z.D - 0.5f) { if (MergeNoseMode == "nodes") MergeNoseLeft.Add($"n{z.node}: a full-width run of {z.D - z.xf:0} m from its nose (left)"); return false; }
            float ratio = Mathf.Tan(z.theta * Mathf.Deg2Rad) * z.lt / Mathf.Max(0.1f, z.wN);
            if (ratio < 1f || ratio > 3f) { if (MergeNoseMode == "nodes") MergeNoseLeft.Add($"n{z.node}: {z.theta:0.0} deg over {z.lt:0} m for {z.wN:0.00} m is {ratio:0.0} (1 to 3 wanted; left)"); return false; }
            MergeNoseZones.Add(z.node);
            return true;
        }
        static readonly HashSet<int> mergeCutHosts = new HashSet<int>();
        /// <summary>The host edges that hold the nose of a zone at one of <see cref="MergeCutNodes"/> (after every zones build).</summary>
        static void MergeCutHostsNow(CityMap map)
        {
            mergeCutHosts.Clear(); mergeWallOther.Clear(); MergeWallPiecesCut = 0;
            if (!MergeFix.On || map.listHash != MergeHeldGraph) return;
            foreach (var z in Zones) if (MergeCutNodes.Contains(z.node)) mergeCutHosts.Add(z.endHost);
            foreach (int n in MergeCutNodes)
                if (n < map.nodes.Length && MergeNode(map, n, out _, out var lL, out var lR, out _)) { mergeWallOther[lL.index] = lR.index; mergeWallOther[lR.index] = lL.index; }
        }
        /// <summary>PSX_CITY_MERGEFIX_WALL=0 off (12-09): at the joins of <see cref="MergeCutNodes"/> a side rail's piece
        /// whose face would stand within <see cref="MergeWallOffM"/> of the other feeding road's edge line is left out;
        /// the run ends there (the concrete rules turn the new end down). At n2302 I-277's right-side rail ran on along
        /// its own edge across the gore's start to 10 cm from US 74's left edge line.</summary>
        public static readonly bool MergeWallOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_WALL") != "0";
        public const float MergeWallOffM = 0.6f;
        static readonly Dictionary<int, int> mergeWallOther = new Dictionary<int, int>();
        public static int MergeWallPiecesCut;

        static bool MergeWallNear(CityMap map, CityMap.Edge e, int side, float sA, float sB, Vector3 rA, Vector3 rB, Vector3 origin, int pieces, bool keep)
        {
            if (!MergeFix.On || !MergeWallOn || !mergeWallOther.TryGetValue(e.index, out int oi)) return false;
            var o = map.edges[oi];
            float lineL = MaLaneEdge(o, true), lineR = -MaLaneEdge(o, false);
            if (!keep) for (int q = 0; q < pieces; q++) railOverArm[q] = false;
            bool any = false;
            // (a) THE JOINING ROAD'S OWN RAIL ON THE GORE'S SIDE. From the gore's painted start P (the two pavements 4.5 m
            // apart) to the nose its edge line on that side is the gore's white line at its lane edge and what lies
            // beyond it is the gore, not a shoulder: the rail ends MergeWallOffM before P. (At n2302 US 74's left rail,
            // the bridge parapet run on along the ground, ended 2.7 m past P: the line gate's BARRIER row.)
            foreach (int n in MergeCutNodes)
            {
                var z = ZoneAt(e.index, n);
                if (z == null || z.innerSide * side <= 0 || !MarkStats.gore.TryGetValue(z.id, out var g)) continue;
                bool atB = e.b == n;
                float sP = atB ? e.length - g.tP : g.tP;       // P on this edge (beyond its far end: every piece is past P)
                for (int q = 0; q < pieces; q++)
                {
                    if (railOverArm[q]) continue;
                    float s = Mathf.Lerp(sA, sB, (q + 0.5f) / pieces);
                    if (atB ? s >= sP - MergeWallOffM : s <= sP + MergeWallOffM) { railOverArm[q] = true; any = true; MergeWallPiecesCut++; }
                }
            }
            for (int q = 0; q < pieces; q++)
            {
                if (railOverArm[q]) continue;
                var p3 = Vector3.Lerp(rA, rB, (q + 0.5f) / pieces) + origin;
                var p = new Vector2(p3.x, p3.z);
                // the nearest point of the other road's line, and the side p lies on
                float best = float.MaxValue, lat = 0f; bool inside = false;
                for (int k = 1; k < o.pts.Length; k++)
                {
                    var a = o.pts[k - 1]; var d = o.pts[k] - a; float len2 = d.sqrMagnitude;
                    if (len2 < 1e-6f) continue;
                    float t = Vector2.Dot(p - a, d) / len2;
                    var c = a + d * Mathf.Clamp01(t);
                    float dist = (p - c).sqrMagnitude;
                    if (dist < best) { best = dist; lat = (d.x * (p.y - a.y) - d.y * (p.x - a.x)) / Mathf.Sqrt(len2); inside = t >= -0.02f && t <= 1.02f; }
                }
                if (!inside) continue;
                // the rail's face is half its width from its line
                float off = Mathf.Min(Mathf.Abs(lat - lineL), Mathf.Abs(lat - lineR)) - 0.5f * RailW;
                if (off < MergeWallOffM) { railOverArm[q] = true; any = true; MergeWallPiecesCut++; }
            }
            return any;
        }

        public const float MergeCutLapM = 0.04f;
        /// <summary>Is e the host that holds the nose of a zone the cut applies to? (EmitRibbon: the step span)</summary>
        static bool MergeCutAt(CityMap.Edge e) => MergeFix.On && (MergeCutMode == "all" || (MergeCutMode == "nodes" && mergeCutHosts.Contains(e.index)));
        static bool MergeCutZone(MergeZone z) => MergeFix.On && z != null && (MergeCutMode == "all" || (MergeCutMode == "nodes" && mergeCutHosts.Contains(z.endHost) && MergeCutNodes.Contains(z.node)));
        /// <summary>Is (edge, s) within reach of a merge zone's nose on its host? (the line gate's excuse, CityAudit.LineGate)</summary>
        public static bool NearZoneNose(int edge, float s, float reach)
        {
            foreach (var z in Zones) if (z.endHost == edge && Mathf.Abs(z.endHostS - s) <= reach) return true;
            return false;
        }

        /// <summary>The leg the MAP's angles took as the through road at each node the lane data overrules (MergeAlign's
        /// scan, before anything is laid): the elevation's seat pass keeps it (see <see cref="MergeSeatByLanes"/>). Once
        /// the lanes' leg is laid tangent the angles alone would pick it too, so the pass is told.</summary>
        static readonly Dictionary<int, int> MergeSeatLeg = new Dictionary<int, int>();

        /// <summary>The map's own through leg at a join the lane data overrules (for the guide signs' other approach).</summary>
        internal static bool MergeMapLeg(int node, out int edge) { edge = -1; return MergeFix.On && MergeSeatLeg.TryGetValue(node, out edge); }
        /// <summary>PSX_CITY_MERGEFIX_SIGN=0: the exit's advance sign stands on the laid through road only (PC110).</summary>
        public static readonly bool MergeSignOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MERGEFIX_SIGN") != "0";

        static void MergeSeatPair(CityMap map, int n, List<(CityMap.Edge e, Vector2 dir, float hw)> arms, ref int tA, ref int tB, ref float best)
        {
            if (!MergeSeatLeg.TryGetValue(n, out int leg) || !MergeNode(map, n, out var trunk, out _, out _, out _)) return;
            int iw = -1, it = -1;
            for (int i = 0; i < arms.Count; i++) { if (arms[i].e.index == leg) iw = i; else if (arms[i].e == trunk) it = i; }
            if (iw < 0 || it < 0) return;
            tA = Mathf.Min(iw, it); tB = Mathf.Max(iw, it); best = Mathf.Min(Vector2.Dot(arms[iw].dir, arms[it].dir), ThroughCos - 0.01f);
        }

        static void MergeThroughPair(CityMap map, int n, List<(CityMap.Edge e, Vector2 dir, float hw)> arms, ref int tA, ref int tB, ref float best)
        {
            var want = MergeThroughLeg(map, n);
            if (want == null || !MergeNode(map, n, out var trunk, out _, out _, out _)) return;
            int iw = -1, it = -1;
            for (int i = 0; i < arms.Count; i++) { if (arms[i].e == want) iw = i; else if (arms[i].e == trunk) it = i; }
            if (iw < 0 || it < 0) return;
            float d = Vector2.Dot(arms[iw].dir, arms[it].dir);
            if (d >= ThroughCos) return;
            if ((tA == iw && tB == it) || (tA == it && tB == iw)) return;
            tA = Mathf.Min(iw, it); tB = Mathf.Max(iw, it); best = d;
            MergeThroughNodes.Add(n);
        }

        /// <summary>The angle point at the chains' shared node (both run away from it): |2 turn(b) - turn(2b)|, deg -
        /// 0 on a curve running smoothly through, the whole angle at an angle point (the line gate's KINK measure).</summary>
        static float MaKink(MaChain a, MaChain b, float baseM)
        {
            float Turn(float d)
            {
                var u = a.p[0] - a.At(Mathf.Min(d, a.length), out _); var v = b.At(Mathf.Min(d, b.length), out _) - b.p[0];
                return Vector2.SignedAngle(u, v);
            }
            if (a.length < 2f * baseM || b.length < 2f * baseM) return Mathf.Abs(Turn(Mathf.Min(baseM, Mathf.Min(a.length, b.length))));
            return Mathf.Abs(2f * Turn(baseM) - Turn(2f * baseM));
        }

        /// <summary>Called by CityMap.Parse once the graph is read and checked, before any index, the twin decks and
        /// the elevation solve. Returns the edges whose points moved.</summary>
        public static int MergeAlign(CityMap map)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            MergeAlignLog.Clear();
            MaMeetOut = 0;
            MaNodes = MaMouths = MaTrunks = MaThrough = MaBranches = MaOverCap = MaShort = MaNoNose = MaEdgesMoved = MaPointsMoved = MaJointsMoved = MaBranchFlat = MaRoundabouts = MaSmooth = MaThroughByLanes = MaFront = MaPointsAdded = MaStreets = MaNotLanes = 0; MaMaxMove = MaMaxHidden = 0f; MergeAlignBranches.Clear(); MergeSeatLeg.Clear();
            var touched = new HashSet<int>();
            MaFootGrid(map);
            var todo = new List<(int n, CityMap.Edge trunk, CityMap.Edge thru, CityMap.Edge branch, Vector2 tau)>(2048);
            var smoothTodo = new List<(int n, CityMap.Edge trunk, float reach)>(4);
            maMergeNodes.Clear();
            for (int n = 0; n < map.nodes.Length; n++) if (map.nodeEdges[n] != null && map.nodeEdges[n].Count == 3 && MergeNode(map, n, out _, out _, out _, out _)) maMergeNodes.Add(n);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var arms = map.nodeEdges[n];
                if (arms == null || arms.Count != 3) continue;
                if (!MergeNode(map, n, out var trunk, out var la, out var lb, out _))
                {
                    bool ring = false; foreach (int ei in arms) ring |= map.edges[ei].roundabout;
                    if (ring) MaRoundabouts++;
                    continue;
                }
                // the builder's through pair (ComputeTrims): the lane data's where it says (MergeThroughLeg), else the
                // two arms that most nearly continue each other, a ramp never the through road while two roads do
                Vector2 dT = OutDir(trunk, n), dA = OutDir(la, n), dB = OutDir(lb, n);
                float dotA = Vector2.Dot(dT, dA), dotB = Vector2.Dot(dT, dB), dotL = Vector2.Dot(dA, dB);
                CityMap.Edge thru = MergeThroughLeg(map, n);
                bool byLanes = false;
                if (thru != null) { if ((dotA <= dotB ? la : lb) != thru) { MaThroughByLanes++; byLanes = true; MergeSeatLeg[n] = (dotA <= dotB ? la : lb).index; } }
                else
                    for (int pass = 0; pass < 2 && thru == null; pass++)
                    {
                        float best = 1f; int pick = -1;
                        if (!(pass == 0 && (trunk.link || la.link)) && dotA < best) { best = dotA; pick = 0; }
                        if (!(pass == 0 && (trunk.link || lb.link)) && dotB < best) { best = dotB; pick = 1; }
                        if (!(pass == 0 && (la.link || lb.link)) && dotL < best) { best = dotL; pick = 2; }
                        if (pick == 2) break;                       // the two legs go through each other: not a merge
                        if (pick >= 0) thru = pick == 0 ? la : lb;
                        if (thru != null && best >= ThroughCos) thru = null;
                        if (pick >= 0) break;
                    }
                MaNodes++;
                var branch = thru == la ? lb : la;
                // a mitred node: the other leg clips onto the through pair (within 60 deg of one of them)
                if (thru == null || Mathf.Max(Vector2.Dot(OutDir(branch, n), OutDir(thru, n)), Vector2.Dot(OutDir(branch, n), dT)) < BranchCos) { MaMouths++; continue; }
                // freeways, expressway carriageways and ramps only, unless PSX_CITY_MERGEFIX_STREETS=1: a street's curbs,
                // walks, slip-lane islands and frontages hang on its line too (laid by the same rules, not yet pictured)
                if (!MergeAlignStreets && !(FreewayLike(trunk) && FreewayLike(thru))) { MaStreets++; continue; }
                // (12-13/14) THE TRUNK'S OWN WOBBLE: a node of MergeSmoothNodes has its trunk laid on one cubic over a reach
                if (map.listHash == MergeHeldGraph && MergeSmoothNodes.TryGetValue(n, out float smReach)) smoothTodo.Add((n, trunk, smReach));
                if (MergeAlignMode == "lanes0" && !byLanes) { MaNotLanes++; continue; }
                if (MergeAlignMode == "set" && !(map.listHash == MergeHeldGraph && MergeSetNodes.Contains(n))) { MaNotLanes++; continue; }
                var tch = MaWalk(map, trunk, n, MaTrunkM + 10f, readOnly: true);
                var tau = (tch.At(Mathf.Min(30f, tch.length), out _) - map.nodes[n]).normalized;
                todo.Add((n, trunk, thru, branch, tau));
            }
            if (MergeAlignMode == "0") { todo.Clear(); smoothTodo.Clear(); }
            // ---- the trunks whose own line wobbles (n318: the map's line swings 3 deg one way, 2 the other and 3 back
            //      in the 110 m before the split; the dashes and both edge lines follow it): ONE cubic from the node's
            //      own direction to the line's own direction at the reach ----
            MergeSmoothLog.Clear();
            foreach (var (n, trunk, reach) in smoothTodo)
            {
                var ch = MaWalk(map, trunk, n, reach + 10f);
                float d = Mathf.Min(reach, MaRoom(ch));
                if (d < 40f) { MergeSmoothLog.Add($"n{n}: trunk e{trunk.index} has {d:0} m to lay (left)"); continue; }
                var dir0 = (ch.At(Mathf.Min(8f, d * 0.1f), out _) - map.nodes[n]).normalized;
                var p1 = ch.At(d, out var dir1);
                float mv = MaLay(map, ch, 0f, d, map.nodes[n], dir0, p1, dir1, MaCapOf(trunk, 1.5f), touched);
                MergeSmoothLog.Add(mv > 0f ? $"n{n}: trunk e{trunk.index} laid on one curve over {d:0} m, largest move {mv:0.00} m" : $"n{n}: trunk e{trunk.index} not laid over {d:0} m ({(mv == -2f ? "a frontage" : mv < 0f ? "over the cap" : "no move")}; left)");
            }
            // ---- the trunks and the through legs ----
            foreach (var (n, trunk, thru, branch, tau) in todo)
            {
                var node = map.nodes[n];
                // only where the map has an angle point at the node (a curve running smoothly through it is left)
                float kink = MaKink(MaWalk(map, thru, n, 30f, readOnly: true), MaWalk(map, trunk, n, 30f, readOnly: true), 6f);
                if (kink < MaKinkDeg) { MaSmooth++; continue; }
                // the reach grows with the angle to take out: 25 m a degree, 40 m at least (a 1 deg point is not worth 150 m of road)
                float reach = Mathf.Clamp(kink * 25f, 40f, MaReachM);
                // (12-13) THE TRUNK AND ITS THROUGH LEG ARE LAID TOGETHER OR NOT AT ALL: a trunk turned onto its chord with
                // the leg left where it was changes the node's angles, and the builder may then take the other leg through
                var chT = MaWalk(map, trunk, n, MaTrunkM + 10f);
                float dTk = Mathf.Min(MaTrunkM, MaRoom(chT));
                var chL = MaWalk(map, thru, n, MaReachM + 10f);
                float dLg = Mathf.Min(reach, MaRoom(chL));
                float mvT = 0f, mvL = 0f; Vector2 pT1 = default, dT1 = default, pL1 = default, dL1 = default;
                if (dTk >= MaMinM) { pT1 = chT.At(dTk, out dT1); mvT = MaLay(map, chT, 0f, dTk, node, tau, pT1, dT1, MaCapOf(trunk, 1.5f), touched, false); }
                if (dLg >= MaMinM) { pL1 = chL.At(dLg, out dL1); mvL = MaLay(map, chL, 0f, dLg, node, -tau, pL1, dL1, MaCapOf(thru, MaCapM), touched, false); }
                bool trunkOff = dTk < MaMinM ? Vector2.Angle(tau, OutDir(trunk, n)) > 0.5f : mvT < 0f;
                bool legOff = dLg < MaMinM ? Vector2.Angle(-tau, OutDir(thru, n)) > 0.5f : mvL < 0f;
                if (trunkOff || legOff)
                {
                    if (mvT == -2f || mvL == -2f) MaFront++; else if (dTk < MaMinM || dLg < MaMinM) MaShort++; else MaOverCap++;
                    if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: trunk e{trunk.index} ({dTk:0} m, {(trunkOff ? "cannot" : "can")}) and through leg e{thru.index} ({dLg:0} m, {(legOff ? "cannot" : "can")}) are laid together or not at all (left)");
                    continue;
                }
                if (mvT > 0f) { MaLay(map, chT, 0f, dTk, node, tau, pT1, dT1, MaCapOf(trunk, 1.5f), touched); MaTrunks++; }
                if (mvL > 0f)
                {
                    MaLay(map, chL, 0f, dLg, node, -tau, pL1, dL1, MaCapOf(thru, MaCapM), touched); MaThrough++;
                    if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: through leg e{thru.index} laid tangent over {dLg:0} m, largest move {mvL:0.00} m (trunk {mvT:0.00} m)");
                }
            }
            // ---- the branches, beside the through legs as they now run ----
            if (MergeAlignMode == "thru" || MergeAlignMode == "lanes0") todo.Clear();
            foreach (var (n, trunk, thru, branch, tau) in todo)
            {
                var node = map.nodes[n];
                var H = MaWalk(map, thru, n, 320f, readOnly: true);
                var B = MaWalk(map, branch, n, 520f);
                if (B.p.Count < 3 || H.p.Count < 2) continue;
                // which side of the host the branch runs on (the chains run away from the node)
                float lat15 = H.Project(B.At(Mathf.Min(15f, B.length), out _), out _);
                bool left = lat15 > 0f;                                  // left of the host's away direction
                // each road's own frame: the chain runs away from the node; a -> b is travel
                bool hAway = thru.a == n, bAway = branch.a == n;       // the chain runs with a -> b
                float sep = MaLaneEdge(thru, left == hAway) + MaLaneEdge(branch, left != bAway) - 0.05f;
                if (sep < 1.5f) { MaNoNose++; continue; }
                float room = MaRoom(B) - MaMinM;
                float dN = -1f, xN = 0f, prevLat = 0f, prevD = 0f;
                for (float d = 1f; d <= Mathf.Min(room, 320f); d += 1f)
                {
                    float lt = H.Project(B.At(d, out _), out float along) * (left ? 1f : -1f);
                    if (along >= H.length - 0.5f) break;
                    if (lt >= sep) { float f = lt - prevLat > 1e-4f ? (sep - prevLat) / (lt - prevLat) : 1f; dN = Mathf.Lerp(prevD, d, Mathf.Clamp01(f)); break; }
                    prevLat = lt; prevD = d;
                }
                if (dN < 2f) { MaNoNose++; if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: branch e{branch.index} is never beside e{thru.index} within reach ({sep:0.0} m apart needed; left)"); continue; }
                var pB = B.At(dN, out var dirB);
                H.Project(pB, out xN);
                var pH = H.At(xN, out var dirH);
                float theta = Vector2.Angle(dirB, dirH);
                if (theta > MaBranchMaxDeg) { MaMouths++; continue; }
                if (theta < MaBranchMinDeg) { MaBranchFlat++; continue; }
                // the cubic's length: the turn made on the branch's own design radius, 30 m at least
                float mph = branch.link ? 35f : branch.cls >= 5 ? 65f : branch.cls >= 4 ? 55f : branch.cls >= 3 ? 45f : 35f;
                if (branch.speedKmh > 0) mph = branch.speedKmh / 1.609344f;
                // (the line gate judges a ramp at 35 mph and a road at its posted or class speed: the turn back onto the
                //  host's line must hold AASHTO's minimum radius for that speed, 1.6 times the arc for the cubic's own
                //  peak, or the two curves read - and drive - as an S)
                float gateMph = branch.speedKmh > 0 ? branch.speedKmh / 1.609344f : branch.link ? 35f : branch.cls >= 5 ? 65f : branch.cls >= 4 ? 55f : branch.cls >= 3 ? 45f : branch.cls >= 2 ? 40f : 35f;
                // (12-09) a branch that ends in a slower road turns at THAT road's speed: US 74 (65 mph) joins I-277
                // (50 mph) at n2302 - at 65 the turn asked 149 m and had 111
                float trunkMph = trunk.speedKmh > 0 ? trunk.speedKmh / 1.609344f : trunk.link ? 35f : trunk.cls >= 5 ? 65f : trunk.cls >= 4 ? 55f : trunk.cls >= 3 ? 45f : trunk.cls >= 2 ? 40f : 35f;
                gateMph = Mathf.Min(gateMph, trunkMph); mph = Mathf.Min(mph, trunkMph);
                float needB = 1.6f * MaMinRadiusM(gateMph) * theta * Mathf.Deg2Rad;
                // THE FILLET (12-08, after the first run in Unity). The map's line and the host's lane edge meet at the
                // natural nose X, dN out. The first draft laid the branch through X parallel to the host and brought it
                // back to the map's line with one cubic: but the map's line leaves X at theta, so that cubic had to
                // swing out to about 2 theta and come back - a reverse curve the line gate read as an S-jog at 9 of the
                // Uptown Loop's merges. The turn is now ONE curve tangent to both lines: it leaves the map's line T
                // beyond X, passes outside X (by T theta / 4, under 0.6 m on a ramp) and meets the host's lane edge T
                // short of X; from there it runs BESIDE the host toward the node for `run` (closing MaNoseOpenM, so
                // the nose is a point found at a flat angle), and only its hidden run in to the node (the merge zone
                // carries its lanes there) comes off the map's line. 2 T = the turn's length: the gate's minimum
                // radius for the branch's speed at the cubic's own peak (needB), the design radius where there is room.
                float run = Mathf.Clamp(MaNoseRunM * 8f / theta, 4f, MaNoseRunM);
                float T = 0.5f * Mathf.Clamp(Mathf.Max(needB, 2.5f * LineModel.DesignRadiusM(mph) * theta * Mathf.Deg2Rad), 20f, MaReachM);
                T = Mathf.Min(T, MaRoom(B) - dN);                              // room on the branch beyond X
                // (12-13 late) ... and far enough for the outer shoulder to widen from the branch's to the host's after the nose
                // at 20:1 (n4134: its 1.2 m had 20 m, and the outer edge read as a second curve, 0.65 m)
                float shH = (left == hAway) ? thru.shl : thru.shr, shB = (left == bAway) ? branch.shl : branch.shr;
                float dIn = Mathf.Max(Mathf.Max(MaNoseKeepM, 2f * sep), 20f * Mathf.Max(0f, shH - shB) + 1f);   // the nose stays this far from the node
                if (dN - T - run < dIn) run = 4f;
                float Tb = T, T0 = T;                                          // the turn's length beyond X, on the branch's own line
                if (dN - T - run < dIn) { T = dN - run - dIn; Tb = T; }
                // (12-13/14) THE TURN MEETS FURTHER OUT: where the nose's room leaves the turn too short, the curve keeps its
                // length by leaving the map's line later (beyond X by what it lacks before X: one curve still, tangent
                // to both lines, its middle further out). Only where the short side keeps MergeMeetOutRatio of the long one.
                if ((2f * T < 0.94f * needB || T < 4f) && MergeMeetOutOn)
                {
                    float b = Mathf.Min(Mathf.Max(2f * T0, needB) - T, MaRoom(B) - dN);
                    if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: branch e{branch.index}: meets {dN:0.0} m out, nose room {dIn:0.0} m (sep {sep:0.00}), run {run:0.0}, {T:0.0} m before the meeting point, {b:0.0} m beyond it, {needB:0.0} m needed, wanted {2f * T0:0.0}");
                    if (T >= 4f && T + b >= 0.94f * needB && T >= MergeMeetOutRatio * b) { Tb = b; MaMeetOut++; if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: branch e{branch.index} meets e{thru.index} {dN:0} m out at {theta:0.0} deg: the turn has {T:0.0} m before the meeting point and takes {Tb:0.0} m beyond it ({needB:0} m needed)"); }
                }
                if (T + Tb < 0.94f * needB || T < 4f) { MaShort++; if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: branch e{branch.index} meets e{thru.index} {dN:0} m out at {theta:0.0} deg: no room for the turn ({needB:0} m at its speed's minimum radius; left)"); continue; }
                float dNose = dN - T - run, x0 = xN - T - run, x1 = xN - T, dB = T + Tb;
                if (x0 < 2f || x1 > H.length - 1f) { MaShort++; continue; }
                float sgn = left ? 1f : -1f, open = Mathf.Atan2(MaNoseOpenM, run) * Mathf.Rad2Deg;
                var pH0n = H.At(x0, out var dirH0);
                var pN = pH0n + new Vector2(-dirH0.y, dirH0.x) * (sgn * sep);
                var tN = MaRot(dirH0, sgn * open);               // opening away from the host
                var pHM = H.At(x1, out var dirHM);
                var pM = pHM + new Vector2(-dirHM.y, dirHM.x) * (sgn * (sep + MaNoseOpenM));
                var tM = MaRot(dirHM, sgn * open);
                var p1 = B.At(dN + Tb, out var dir1);
                // the hidden run in to the nose: its last metres come off the map's line (the first MaNoseKeepM / 2 of
                // the branch are never touched: the node's own angles stay the map's)
                float dH = Mathf.Max(0.5f * MaNoseKeepM, dNose - MaNoseInM);
                var pH0 = B.At(dH, out var dir0);
                // the three pieces are laid as one (each read off the chain as it stands)
                float capB = MaCapOf(branch, MaCapM);
                var pieces = new List<MaPiece>(3)
                {
                    new MaPiece(dH, dNose, pH0, dir0, pN, tN),
                    new MaPiece(dNose, dNose + run, pN, tN, pM, tM),
                    new MaPiece(dNose + run, dN + Tb, pM, tM, p1, dir1),
                };
                float mvB = MaLay(map, B, pieces, capB, touched, false, 0f, dN);
                if (mvB == -2f) { MaFront++; continue; }
                if (mvB < 0f) { MaOverCap++; if (MergeAlignLog.Count < 400) MergeAlignLog.Add($"n{n}: branch e{branch.index} would move over {capB:0.0} m at its nose {dN:0} m out ({theta:0.0} deg; left)"); continue; }
                if (mvB <= 0f) { MaBranchFlat++; continue; }
                MaLay(map, B, pieces, capB, touched, true, MaNoseSegM, dN);
                MaBranches++; MergeAlignBranches.Add((n, branch.index));
                if (MergeAlignLog.Count < 400 && mvB > 1.5f) MergeAlignLog.Add($"n{n}: branch e{branch.index} turned beside e{thru.index}: the lines meet {dN:0} m out at {theta:0.0} deg, one curve of {dB:0} m, the nose {dNose:0} m out ({open:0.0} deg), largest move {mvB:0.00} m");
            }
            foreach (int ei in touched)
            {
                var e = map.edges[ei];
                float acc = 0f;
                if (e.s == null || e.s.Length != e.pts.Length) e.s = new float[e.pts.Length];
                e.s[0] = 0f;
                for (int p = 1; p < e.pts.Length; p++) { acc += Vector2.Distance(e.pts[p - 1], e.pts[p]); e.s[p] = acc; }
                e.length = acc;
            }
            MaEdgesMoved = touched.Count;
            MergeAlignEdges.Clear(); MergeAlignEdges.AddRange(touched); MergeAlignEdges.Sort();
            maFoot = null; maFootMap = null;
            MaMs = (float)clock.Elapsed.TotalMilliseconds;
            LineModel.SetMergeReport($"align '{MergeAlignMode}': {MaNodes} merges and splits of one-way roads ({MaRoundabouts} more at roundabouts, not touched); the through road taken from the lane data at {MaThroughByLanes}; {MaTrunks} trunks, {MaThrough} through legs and {MaBranches} branches laid again ({MaEdgesMoved} edges, {MaPointsMoved} points moved, {MaPointsAdded} added, {MaJointsMoved} joints; largest move {MaMaxMove:0.00} m, {MaMaxHidden:0.00} m on a branch's hidden run in to its nose); left: {MaNotLanes} where the lane data and the map's angles name the same through road (align lanes / lanes0 only), {MaStreets} on surface streets (PSX_CITY_MERGEFIX_STREETS {(MergeAlignStreets ? 1 : 0)}), {MaSmooth} with no angle point at the node, {MaMouths} junction mouths, {MaBranchFlat} branches within {MaBranchMinDeg:0.0} deg of their host at the nose, {MaNoNose} never beside it, {MaShort} with no room, {MaOverCap} over {MaCapM:0} m (0.3 m on a deck, none on a measured road), {MaFront} toward a building within {MaFrontM:0} m of the pavement; {MaMs:0} ms");
            return MaEdgesMoved;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE WALL BETWEEN TWO ROADS ON ONE BRIDGE (owner 2026-12-24, slide 9: "Why do some bridge
    /// medians not extend fully across bridge?"; I-77 South over I-85 by exit 13A).
    ///
    /// Why: a shared deck's strip carries a wall only between roads that run AGAINST each other
    /// (MedianOfUnion, hotfix 2026-10-03: a ramp and its mainline merge over a painted gore, and a
    /// wall there stood in the lanes). Two roads the SAME way that never meet on the bridge - I-77's
    /// through lanes and the lanes beside them - fell under that rule too: the strip was laid flat,
    /// both roads gave up their own parapet to it, and the walls of both approaches stopped dead at
    /// the bridge's first joint.
    ///
    /// Now, looked up on NC OneMap's photo of each of the city's eleven such bridges:
    ///   APART     the two roads stay at least BridgeApartM apart over the whole bridge and the
    ///             table asks for a barrier: one Jersey on the strip, end to end, closed as an
    ///             opposed pair's is (the V whose legs run into each road's own wall).
    ///   TWO DECKS the strip opens past BridgeOneDeckM and the roads never touch on the run: two
    ///             bridges side by side (ramps that join beyond): no strip, each keeps its parapet.
    ///   else      they merge or part on the bridge: the painted strip stays (seven of the eleven
    ///             are one deck with paint only in the photo).
    /// On; PSX_CITY_BRIDGEWALL=0: as before. It changes two tiles of the city, -10,38 and -8,77.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool BridgeWallOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRIDGEWALL") != "0";
        // A RAISED MEDIAN ON A BRIDGE IS SEEN. The strip between the two roads rises ten centimetres over the deck as it should, but it
        // wore the deck's own surface: from the car the kerbed island of the approach seemed to stop at the bridge's joint (Blair Road,
        // Johnston Road, Fred D. Alexander Boulevard...). Its top and kerbs are bare concrete now. PSX_CITY_DECKMEDIAN=0: as before.
        public static bool DeckMedianOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKMEDIAN") != "0";
        // The county's overhead photos of all 122 say otherwise on ten: (x, z, metres round it)
        /// <summary>One bare deck, nothing raised on it: West 5th Street; the plate of Tyvola Road's single-point interchange.</summary>
        static readonly Vector3[] deckBare = { new Vector3(-3335f, 5913f, 20f), new Vector3(-6572f, -2388f, 45f) };
        /// <summary>Two decks, each with its own parapet and the gap open between them: Poplar Tent Road, Matthews Township Parkway,
        /// East Mallard Creek Church Road, Mallard Creek Road.</summary>
        static readonly Vector3[] deckTwo = { new Vector3(10857f, 24164f, 45f), new Vector3(10229f, -6532f, 20f), new Vector3(7820f, 15047f, 20f), new Vector3(6226f, 19707f, 20f) };
        static bool DeckListed(CityMap.Edge e, UnionRun r, Vector3[] list)
        {
            if (!DeckMedianOn || r.median != DeckPairs.Median.Raised) return false;
            var p = e.PointAt(0.5f * (r.s0 + r.s1));
            foreach (var c in list) if ((p - new Vector2(c.x, c.y)).sqrMagnitude < c.z * c.z) return true;
            if (DeckJointOn && r.approach && ReferenceEquals(list, deckBare)) foreach (var c in list) if ((p - new Vector2(c.x, c.y)).sqrMagnitude < 50f * 50f) return true;   // (the last metre or two of the same bridge, on the street's next piece: a loose block of concrete stood there, West 5th Street)
            return false;
        }
        /// <summary>The deck itself lies on under the island, a flush strip as a median of paint has: whatever a later pass cuts from
        /// the island (LaneClip takes concrete out of a lane) never leaves a hole in the bridge.</summary>
        static void DeckUnderIsle(Bucket bk, Vector3[] p0, Vector3[] p1, float uA, float uB, float v0, float v1, Vector3 low) =>
            bk.Up(p0[1] + low, p1[1] + low, p1[4] + low, p0[4] + low, new Vector2(uA, v0), new Vector2(uA, v1), new Vector2(uB, v1), new Vector2(uB, v0));
        static void DeckIsleQuad(Bucket con, Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0, Vector3 org)
        {
            Vector2 U(Vector3 p) => new Vector2((p.x + org.x) * 0.25f, (p.z + org.z) * 0.25f);
            con.Up(a0, a1, b1, b0, U(a0), U(a1), U(b1), U(b0));
        }
        const float BridgeApartM = 2.0f, BridgeOneDeckM = 6.0f, BridgeTouchM = 0.6f;
        /// <summary>The pairs that are TWO DECKS, and either road's next piece with the other: each keeps its parapet to the joint,
        /// also over the last metres where the two close up (SameWayDeckBeside; the map cuts e1548 2.5 m before its bridge's end,
        /// and the piece after it, e1549, stood bare: a blunt end beside a gap half a metre wide).</summary>
        static readonly HashSet<long> bridgeOwnPairs = new HashSet<long>();
        static readonly Dictionary<int, List<int>> bridgeOwnOf = new Dictionary<int, List<int>>();
        static int bridgeWalls, bridgeOwn; static float bridgeWallM, bridgeOwnM;
        /// <summary>What the rule did, for the union report.</summary>
        static readonly System.Text.StringBuilder bridgeWallLog = new System.Text.StringBuilder();

        /// <summary>The runs over the decks are cut and none is carried on over the ground yet: which same-way strips get a wall.</summary>
        static void BridgeWallRuns(CityMap map, Trims t)
        {
            bridgeWalls = bridgeOwn = 0; bridgeWallM = bridgeOwnM = 0f; bridgeWallLog.Clear(); bridgeOwnPairs.Clear(); bridgeOwnOf.Clear();
            if (!BridgeWallOn) return;
            var drop = new HashSet<UnionRun>();
            for (int ei = 0; ei < t.unions.Length; ei++)
            {
                var list = t.unions[ei];
                if (list == null) continue;
                foreach (var r in list)
                {
                    if (r.owner && !r.approach && DeckListed(map.edges[r.edge], r, deckTwo) && map.edges[r.edge].ElevatedAt(0.5f * (r.s0 + r.s1)))
                    { drop.Add(r); BridgeOwnPair(map, r.edge, r.nb); BridgeOwnPair(map, r.nb, r.edge); bridgeOwn++; bridgeOwnM += r.s1 - r.s0; bridgeWallLog.Append($" e{r.edge}/e{r.nb} two decks by photo {r.s1 - r.s0:0} m;"); continue; }
                    if (!r.owner || r.approach || r.pair < 0 || r.median != DeckPairs.Median.Flush) continue;
                    var pr = map.deckPairs[r.pair];
                    if (pr.kind == DeckPairs.Kind.Dual || pr.kind == DeckPairs.Kind.OpposedOther || pr.median != DeckPairs.Median.Barrier) continue;
                    float len = r.s1 - r.s0, lo = float.MaxValue, hi = float.MinValue;
                    for (float s = r.s0; ; s += UnionStepM)
                    {
                        bool last = s >= r.s1 - 1e-3f;
                        if (UnionStripAt(map, t, r, last ? r.s1 : s, out _, out _, out float w)) { lo = Mathf.Min(lo, w); hi = Mathf.Max(hi, w); }
                        if (last) break;
                    }
                    if (len < MinMedianRunM || lo < BridgeTouchM) continue;
                    if (hi > BridgeOneDeckM) { drop.Add(r); BridgeOwnPair(map, r.edge, r.nb); BridgeOwnPair(map, r.nb, r.edge); bridgeOwn++; bridgeOwnM += len; bridgeWallLog.Append($" e{r.edge}/e{r.nb} own walls {len:0} m ({lo:0.0}..{hi:0.0} m apart);"); continue; }
                    if (lo < BridgeApartM) continue;
                    r.median = DeckPairs.Median.Barrier; bridgeWalls++; bridgeWallM += len;
                    bridgeWallLog.Append($" e{r.edge}/e{r.nb} a wall over {len:0} m ({lo:0.0}..{hi:0.0} m apart);");
                }
            }
            // the partners follow their owner
            for (int ei = 0; ei < t.unions.Length; ei++)
            {
                var list = t.unions[ei];
                if (list == null) continue;
                foreach (var o in list)
                {
                    if (o.owner || o.mirror == null) continue;
                    if (drop.Contains(o.mirror)) drop.Add(o);
                    else if (o.pair == o.mirror.pair && o.mirror.median == DeckPairs.Median.Barrier && o.median == DeckPairs.Median.Flush) o.median = DeckPairs.Median.Barrier;
                }
            }
            if (drop.Count > 0) for (int ei = 0; ei < t.unions.Length; ei++) t.unions[ei]?.RemoveAll(drop.Contains);
        }

        /// <summary>Edge <paramref name="a"/>, and the pieces of road before and after it, beside edge <paramref name="b"/>.</summary>
        static void BridgeOwnPair(CityMap map, int a, int b)
        {
            void Own(int o) { bridgeOwnPairs.Add(PairKey(o, b)); if (!bridgeOwnOf.TryGetValue(o, out var l)) bridgeOwnOf[o] = l = new List<int>(2); if (!l.Contains(b)) l.Add(b); }
            Own(a);
            var e = map.edges[a];
            foreach (int n in new[] { e.a, e.b })
                foreach (int o in map.nodeEdges[n]) if (o != a && o != b) Own(o);
        }

        /// <summary>Does one of those neighbours lie on this side of the road at arc <paramref name="s"/>?</summary>
        static bool BridgeOwnBeside(CityMap map, CityMap.Edge e, float s, int side)
        {
            if (!bridgeOwnOf.TryGetValue(e.index, out var l)) return false;
            var p = e.PointAt(s); var t = e.TangentAt(s);
            foreach (int o in l)
            {
                var n = map.edges[o]; CityElevation.ProjectOn(n, p, out float at); var d = n.PointAt(at) - p;
                if (d.sqrMagnitude < 30f * 30f && Vector2.Dot(d, new Vector2(-t.y, t.x)) * side > 0.5f) return true;
            }
            return false;
        }

        static string BridgeWallReport() => BridgeWallOn ? $"; same-way bridges: {bridgeWalls} with a wall ({bridgeWallM:0} m), {bridgeOwn} left as two decks ({bridgeOwnM:0} m):{bridgeWallLog}" : "";

        /// <summary>The strip a union run lays at arc <paramref name="s"/> of its owner: its two drawn edges
        /// (world space) and its width, negative where the road across is drawn into this one.</summary>
        public static bool UnionStripAt(CityMap map, Trims t, UnionRun r, float s, out Vector3 a, out Vector3 b, out float w)
        {
            a = b = default; w = 0f;
            var X = map.edges[r.edge]; s = Mathf.Clamp(s, 0f, X.length);
            var p = X.PointAt(s);
            if (r.across == null || r.across.Length == 0) return false;
            FootAny(map, r.across, p, out var Y, out float y);
            if (Y == null) return false;
            a = DrawnEdgeAt(map, t, X, s, r.side); b = FacingEdgeAt(map, t, Y, y, p);
            var tan = X.TangentAt(s); var rt = new Vector2(-tan.y, tan.x) * r.side;
            var d = new Vector2(b.x - a.x, b.z - a.z);
            w = Vector2.Dot(d, rt) >= 0f ? d.magnitude : -d.magnitude;
            return true;
        }
    }
}

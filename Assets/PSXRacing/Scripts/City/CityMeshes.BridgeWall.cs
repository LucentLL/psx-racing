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
        const float BridgeApartM = 2.0f, BridgeOneDeckM = 6.0f, BridgeTouchM = 0.6f;
        static int bridgeWalls, bridgeOwn; static float bridgeWallM, bridgeOwnM;
        /// <summary>What the rule did, for the union report.</summary>
        static readonly System.Text.StringBuilder bridgeWallLog = new System.Text.StringBuilder();

        /// <summary>The runs over the decks are cut and none is carried on over the ground yet: which same-way strips get a wall.</summary>
        static void BridgeWallRuns(CityMap map, Trims t)
        {
            bridgeWalls = bridgeOwn = 0; bridgeWallM = bridgeOwnM = 0f; bridgeWallLog.Clear();
            if (!BridgeWallOn) return;
            var drop = new HashSet<UnionRun>();
            for (int ei = 0; ei < t.unions.Length; ei++)
            {
                var list = t.unions[ei];
                if (list == null) continue;
                foreach (var r in list)
                {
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
                    if (hi > BridgeOneDeckM) { drop.Add(r); bridgeOwn++; bridgeOwnM += len; bridgeWallLog.Append($" e{r.edge}/e{r.nb} own walls {len:0} m ({lo:0.0}..{hi:0.0} m apart);"); continue; }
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

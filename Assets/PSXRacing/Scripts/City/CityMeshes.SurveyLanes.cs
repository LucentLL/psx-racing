using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  SURVEY LANES (LANES-1, 2026-12-21; the owner judges a road against the real road: at his fork n1403 West Sugar
    //  Creek was drawn 11.6 m wide with a third lane where the county's survey and the aerial have 6.8 m and two lanes;
    //  class 2-3 streets elsewhere are drawn metres narrower than surveyed). PSX_CITY_SURVEYLANES=1 (baked into tiles:
    //  an env switch only; default OFF).
    //
    //  Reads ONLY the game's LANE PLAN, Resources/charlotte_laneplan.bytes ("PLNP" v1, tools/city/lane_plan.py, staged by
    //  tools/county-pavement.ps1 -LanePlan; gitignored, never committed; no county geometry: the plan holds the game's own
    //  decisions per map edge and 10 m). Plan missing = today's roads. Bake and run time read the same plan, so the
    //  ribbon, the lanes, the paint, traffic, the AI line and the signals' stop lines all agree.
    //    1. LANES (at parse, before the line model starts): an edge the plan drops a lane on takes the smaller profile
    //       (never more lanes than the surveyed width holds at a real lane; the centre turn lane goes first; a lane is
    //       added only where an untagged-width street's survey holds a standard cross-section, LANES-2), its line set the profile's own split, its offset 0; its TAPR records go (they were written
    //       for the old count). The line model's joins then taper the lane drop where it meets a wider arm.
    //    2. CENTRE (after the measures' feed): a lateral SHIFT ease (the whole lane band and its paint) puts the lanes on
    //       the surveyed pavement's centre; 0 at every junction node, no faster than 1 in 20.
    //    3. PAVEMENT EDGE (then): a pavement-only MEASURE ease per side takes the kerb line to the planned edge (narrower
    //       or wider), never inside the lane band; the plan eases it no faster than 1 in 15 along the chain.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SurveyLanesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYLANES") == "1";
        public static int SlTwoSided, SlDropped, SlGained, SlSkipped, SlShifted, SlSides, SlFloored; public static double SlMs;

        static byte[] slFrom, slTo; static float[] slS0; static int[] slN, slOff;
        static short[] slL, slR, slSh;
        static int slEdges = -1; static bool slTried;
        const float SlShortM = 60f, SlHoldMaxM = 20f, SlRampM = 7f, SlJunctionHoldM = 3f, SlJunctionSlope = 1f / 15f, SlMinShoulder = 0.15f, SlStep = 10f, SlMaxWiden = 6f, SlDs = 2f;   // the profiles' step: 2 m (the plan's eases are 1 in 15 and flatter)
        const short SlUnknown = short.MinValue;

        /// <summary>(ROADSALL) the tag of the plan's own eases on an edge (LineModel.PlanPart reads them back).</summary>
        public static long SurveyLaneTag(int edge) => -(9000000L + edge);

        static byte[] slKeepEdge;
        const float SlParkingM = 1.0f;
        /// <summary>(LANES-2) bit 1 / 2: the plan widens the left / right side into a parking or bike lane: keep its edge line.</summary>
        public static int SurveyKeepEdge(CityMap.Edge e) => SurveyLanesOn && slKeepEdge != null && e.index < slKeepEdge.Length ? slKeepEdge[e.index] : 0;

        static bool LanePlanLoaded(CityMap map)
        {
            if (slFrom != null) return slEdges == map.edges.Length;
            if (slTried) return false;
            slTried = true;
            var ta = Resources.Load<TextAsset>("charlotte_laneplan");
            if (ta == null) { Debug.LogWarning("[SurveyLanes] Resources/charlotte_laneplan.bytes missing (tools/county-pavement.ps1 -LanePlan): today's roads"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PLNP" || r.ReadInt32() != 1) throw new System.Exception("not PLNP v1");
                    int ne = r.ReadInt32();
                    slFrom = new byte[ne]; slTo = new byte[ne]; slS0 = new float[ne]; slN = new int[ne]; slOff = new int[ne];
                    var L = new List<short>(1 << 18); var R = new List<short>(1 << 18); var S = new List<short>(1 << 18);
                    for (int e = 0; e < ne; e++)
                    {
                        slFrom[e] = r.ReadByte(); slTo[e] = r.ReadByte(); byte fl = r.ReadByte();
                        slN[e] = -1; slOff[e] = L.Count;
                        if ((fl & 1) == 0) continue;
                        slN[e] = r.ReadUInt16(); slS0[e] = r.ReadSingle();
                        for (int k = 0; k < slN[e] + 2; k++) { L.Add(r.ReadInt16()); R.Add(r.ReadInt16()); S.Add(r.ReadInt16()); }
                    }
                    slL = L.ToArray(); slR = R.ToArray(); slSh = S.ToArray();
                    slEdges = ne;
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyLanes] charlotte_laneplan.bytes unreadable: " + ex.Message); slFrom = null; slEdges = -1; return false; }
            if (slEdges != map.edges.Length) { Debug.LogWarning($"[SurveyLanes] charlotte_laneplan.bytes has {slEdges} edges, the map {map.edges.Length}: today's roads"); return false; }
            Debug.Log($"[SurveyLanes] lane plan loaded: {slEdges} edges, {slL.Length} knots (PSX_CITY_SURVEYLANES on)");
            return true;
        }

        /// <summary>(1) CityMap's loader calls this after the lane fits and before LineModel.Init: the plan's lane drops.</summary>
        public static void SurveyLanesParse(CityMap map, float[] taprOff)
        {
            SlDropped = SlGained = SlSkipped = SlTwoSided = 0;
            if (!SurveyLanesOn || map == null || map.edges == null || !LanePlanLoaded(map)) return;
            RaPreload();   // (ROADSALL) which junctions a survey patch owns is asked before the trims are done
            HashSet<int> changed = null;
            foreach (var e in map.edges)
            {
                int to = slTo[e.index];
                if (to == 255 || to >= RoadProfiles.Count) continue;
                // the plan was made from the exported profile; a lane fit that moved it since keeps its own
                if (e.profile != slFrom[e.index]) { SlSkipped++; continue; }
                var pr = RoadProfiles.All[to];
                if (pr.oneway != e.oneway || pr.lanes == RoadProfiles.All[e.profile].lanes) { SlSkipped++; continue; }
                if (pr.lanes > RoadProfiles.All[e.profile].lanes) SlGained++;
                e.profile = to; e.width = pr.Width; e.shl = pr.shl; e.shr = pr.shr; e.lanes = pr.lanes; e.turnLane = pr.turnLane;
                RoadProfiles.DefaultSplit(pr, out int nF, out int nB, out int c);
                e.hasLset = true; e.lsNF = (byte)nF; e.lsNB = (byte)nB; e.lsCentre = (byte)c; e.lsTurnOnly = 0;
                e.lsFlags = (byte)(e.lsFlags & ~(2 | 4));
                if (taprOff != null && e.index < taprOff.Length) taprOff[e.index] = 0f;
                (changed ??= new HashSet<int>()).Add(e.index);
                SlDropped++;
            }
            if (changed != null && map.tapr != null)
            {
                var keep = new List<LineModel.Tapr>(map.tapr.Length);
                foreach (var t in map.tapr) if (!changed.Contains(t.edge)) keep.Add(t);
                map.tapr = keep.ToArray();
            }
            // (LANES-2) a two-way street that gains or drops a lane EACH WAY meets its neighbour at a plain joint: the lane
            // opens or ends on each direction's own outside (two TAPR records, one a side: LineModel.TwoSided), not both on
            // one side of the road
            if (changed != null)
            {
                var extra = new List<LineModel.Tapr>(); var keys = new HashSet<long>();
                foreach (int ei in changed)
                {
                    var e = map.edges[ei]; if (e.oneway) continue;
                    foreach (int node in new[] { e.a, e.b })
                    {
                        if (node < 0 || node >= map.nodeEdges.Length || map.nodeEdges[node].Count != 2) continue;
                        int oi = map.nodeEdges[node][0] == ei ? map.nodeEdges[node][1] : map.nodeEdges[node][0];
                        var o = map.edges[oi]; if (o == e || o.oneway) continue;
                        int d = RoadProfiles.All[e.profile].lanes - RoadProfiles.All[o.profile].lanes;
                        if (d == 0 || d % 2 != 0) continue;
                        var w = d > 0 ? e : o; byte end = (byte)(w.a == node ? 0 : 1);
                        if (!keys.Add(((long)w.index << 1) | end)) continue;
                        float dw = Mathf.Abs(d) * 0.5f * RoadProfiles.LaneM;
                        extra.Add(new LineModel.Tapr { edge = w.index, end = end, side = 0, dw = dw });
                        extra.Add(new LineModel.Tapr { edge = w.index, end = end, side = 1, dw = dw });
                    }
                }
                if (extra.Count > 0)
                {
                    var keep = new List<LineModel.Tapr>((map.tapr?.Length ?? 0) + extra.Count);
                    if (map.tapr != null) foreach (var t in map.tapr) if (!keys.Contains(((long)t.edge << 1) | t.end)) keep.Add(t);
                    keep.AddRange(extra); map.tapr = keep.ToArray();
                    SlTwoSided = extra.Count / 2;
                }
            }
            Debug.Log($"[SurveyLanes] lanes: {SlDropped} edges take the plan's lane count ({SlGained} of them gain lanes the survey holds, the rest drop lanes it does not; {SlSkipped} left: their profile moved since the plan; {SlTwoSided} joints open or end a lane on each side)");
        }

        /// <summary>The plan's value at arc s: knot 0 at s = 0, knots 1..n at s0 + (k - 1) * 10, knot n + 1 at the length.</summary>
        static float SlAt(short[] v, int ei, float s, float len)
        {
            int n = slN[ei], o = slOff[ei];
            float s0 = slS0[ei];
            float Pos(int k) => k == 0 ? 0f : k == n + 1 ? len : s0 + (k - 1) * SlStep;
            if (v[o] == SlUnknown) return float.NaN;
            if (s <= 0f) return v[o] * 0.01f;
            // the knot at or after s, found directly (knots 1..n are 10 m apart)
            int k = s < s0 ? 1 : Mathf.Min(n + 1, Mathf.FloorToInt((s - s0) / SlStep) + 2);
            if (k <= n && Pos(k) < s) k++;
            if (k < n + 2)
            {
                float p0 = Pos(k - 1), p1 = Pos(k), t = p1 - p0 > 1e-4f ? Mathf.Clamp01((s - p0) / (p1 - p0)) : 1f;
                return Mathf.Lerp(v[o + k - 1], v[o + k], t) * 0.01f;
            }
            return v[o + n + 1] * 0.01f;
        }

        /// <summary>(2) + (3) After the measures' feed (the extents the plan's edges are measured from are final).</summary>
        static readonly int SlDebugEdge = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_LN_DEBUGEDGE"), out int dbe) ? dbe : -1;
        static float NodeHold(CityMap map, Trims trims, int node)
        {
            if (map.nodeEdges[node].Count < 3) return 0f;
            float h = 0f;
            if (trims != null && trims.atA != null)
                foreach (int oi in map.nodeEdges[node])
                {
                    var o = map.edges[oi];
                    if (o.a == node && oi < trims.atA.Length) h = Mathf.Max(h, trims.atA[oi]);
                    if (o.b == node && oi < trims.atB.Length) h = Mathf.Max(h, trims.atB[oi]);
                }
            return Mathf.Min(SlHoldMaxM, h + SlJunctionHoldM);
        }

        static void SurveyLanesFeed(CityMap map, Trims trims)
        {
            SlShifted = SlSides = SlFloored = 0; slKeepEdge = null;
            if (!SurveyLanesOn || slEdges != map.edges.Length) return;
            RaPatchNodes(map, trims);   // (ROADSALL) no hold where the junction is the surveyed pavement
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var e in map.edges)
            {
                int ei = e.index;
                if (slN[ei] < 0 || e.a == e.b || e.length < 1f) continue;
                int m = Mathf.CeilToInt(e.length / SlDs) + 1;
                long tag = SurveyLaneTag(ei);
                var add = new List<LineModel.Ease>(3);
                // (2) the centre: the lane band's shift
                var sh = new float[m]; bool anySh = false;
                bool jA0 = map.nodeEdges[e.a].Count >= 3, jB0 = map.nodeEdges[e.b].Count >= 3, jctA = jA0, jctB = jB0;
                if (RaPatched(e.a)) jA0 = false; if (RaPatched(e.b)) jB0 = false;   // (ROADSALL)
                // (LANES-2) held to the rule's edges over the junction's own trim (its slab and outline) and SlJunctionHoldM more
                // (LANES-3) the hold covers the junction's own trim (at most SlHoldMaxM), then the plan comes in linearly by SlRampEndM
                // (never past a third of a short edge): never a whole edge
                // (LANES-3, the fault census) the hold covers the whole junction: the largest trim of ANY arm at that node (its
                // corner returns meet this arm's edge out there) and SlJunctionHoldM more, at most SlHoldMaxM; then the plan comes
                // in linearly over SlRampM (at most to the middle of a short edge)
                float HoldA = NodeHold(map, trims, e.a), HoldB = NodeHold(map, trims, e.b);
                float RampA = Mathf.Max(HoldA + 0.5f, Mathf.Min(HoldA + SlRampM, e.length * 0.5f)), RampB = Mathf.Max(HoldB + 0.5f, Mathf.Min(HoldB + SlRampM, e.length * 0.5f));
                if (ei == SlDebugEdge) Debug.Log($"[SurveyLanes] e{ei}: hold A {HoldA:0.0} ramp {RampA:0.0}, hold B {HoldB:0.0} ramp {RampB:0.0}, length {e.length:0.0}");
                // (LANES-3, the line gate) out of the hold the plan comes in no faster than the MUTCD taper of the road's speed; a SHORT
                // link between two junctions (under SlShortM) takes the plan end to end: its junctions are laid from it (n1403's e7716)
                bool shortLink = jctA && jctB && e.length < SlShortM; float rate = Mathf.Max(15f, LineModel.ShiftRateOf(e));
                float Cap(float s) => shortLink ? float.MaxValue : Mathf.Min(jA0 ? Mathf.Max(0f, s - HoldA) / rate : float.MaxValue, jB0 ? Mathf.Max(0f, e.length - s - HoldB) / rate : float.MaxValue);
                for (int i = 0; i < m; i++)
                {
                    float s = Mathf.Min(i * SlDs, e.length); sh[i] = SlAt(slSh, ei, s, e.length);
                    // (LANES-2, the fault census) none inside a junction's trim zone: held 0 for SlJunctionHoldM, then 1 in 20
                    { float c = Cap(s); sh[i] = Mathf.Clamp(sh[i], -c, c); }
                    anySh |= Mathf.Abs(sh[i]) > 0.005f;
                }
                if (anySh)
                {
                    add.Add(new LineModel.Ease { shift = true, side = 1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = sh, profD0 = 0f, profDs = SlDs, tag = tag });
                    var ez0 = e.lmEase; var all0 = new List<LineModel.Ease>((ez0?.Length ?? 0) + 1);
                    if (ez0 != null) all0.AddRange(ez0);
                    all0.AddRange(add); e.lmEase = all0.ToArray(); add.Clear();
                    SlShifted++;
                }
                // (3) the pavement edge per side, pavement only, never inside the lane band (the extents read once per sample)
                bool knL = slL[slOff[ei]] != SlUnknown, knR = slR[slOff[ei]] != SlUnknown;
                if (!knL && !knR) goto done;
                var cMa = new float[m]; var cPa = new float[m]; var lMa = new float[m]; var lPa = new float[m];
                for (int i = 0; i < m; i++)
                {
                    float s = Mathf.Min(i * SlDs, e.length);
                    LineModel.Extents(e, s, out cMa[i], out cPa[i]);
                    LineModel.ExtentsBefore(e, s, out lMa[i], out lPa[i]);   // the lanes' frame: lanes + shoulders
                }
                bool jA = map.nodeEdges[e.a].Count >= 3, jB = map.nodeEdges[e.b].Count >= 3;
                for (int side = 0; side < 2; side++)
                {
                    var tv = side == 0 ? slL : slR;
                    if (tv[slOff[ei]] == SlUnknown) continue;
                    var prof = new float[m]; bool any = false;
                    for (int i = 0; i < m; i++)
                    {
                        float s = Mathf.Min(i * SlDs, e.length);
                        float target = SlAt(tv, ei, s, e.length);
                        if (float.IsNaN(target)) { prof[i] = 0f; continue; }
                        float cM = cMa[i], cP = cPa[i], lM = lMa[i], lP = lPa[i];
                        float cur = side == 0 ? cP : cM, band = side == 0 ? lP - e.shl : lM - e.shr;
                        float w = target - cur, floor = band + SlMinShoulder - cur;   // the edge line (0 - 0.12 m inside the lane) keeps pavement beside it
                        // (LANES-2, the fault census) at a junction node (3+ arms) the kerb line eases back to the rule's edge,
                        // no faster than 1 in 15: the junction's slab, outline and paint were laid from those edges (the trims)
                        {
                            // (LANES-3, the line gate) the EDGE's whole move off the rule's edge (shift and widen together) is held to the
                            // taper, not each part: the two summed made a 1 in 10 edge out of two 1 in 20 eases
                            float shHere = anySh ? sh[i] : 0f, ruleE = side == 0 ? cur - shHere : cur + shHere;
                            float c = Cap(s), D = Mathf.Clamp(target - ruleE, -c, c);
                            w = ruleE + D - cur;
                        }
                        if (w < floor) { w = floor; SlFloored++; }
                        prof[i] = Mathf.Min(w, SlMaxWiden);
                        any |= Mathf.Abs(prof[i]) > 0.005f;
                    }
                    if (!any) continue;
                    // (LANES-2) a side the plan widens 1 m or more past the profile's own shoulder over most of the edge is a
                    // parking / bike lane: its edge line stays (CurbNoEdgeLines), at the lane, even beside a curb
                    { var srt = (float[])prof.Clone(); System.Array.Sort(srt); if (srt[srt.Length / 2] >= SlParkingM) (slKeepEdge ??= new byte[map.edges.Length])[ei] |= (byte)(side == 0 ? 1 : 2); }
                    add.Add(new LineModel.Ease { widen = true, measure = true, side = (sbyte)(side == 0 ? 1 : -1), fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = prof, profD0 = 0f, profDs = SlDs, tag = tag });
                    SlSides++;
                }
            done:
                if (add.Count == 0) continue;
                var ez = e.lmEase; var all = new List<LineModel.Ease>((ez?.Length ?? 0) + add.Count);
                if (ez != null) all.AddRange(ez);
                all.AddRange(add);
                e.lmEase = all.ToArray();
            }
            SlMs = clock.Elapsed.TotalMilliseconds;
            Debug.Log($"[SurveyLanes] PSX_CITY_SURVEYLANES: {SlDropped} edges with a lane dropped, {SlShifted} edges' lanes centred on the survey, {SlSides} sides' kerb line to the survey ({SlFloored * SlDs:0} metres held at the lane band) in {SlMs:0} ms");
        }
    }
}

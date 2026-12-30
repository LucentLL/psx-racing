using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  SURVEY LANES (LANES-1..4, 2026-12-21; the owner judges a road against the real road: at his fork n1403 West Sugar
    //  Creek was drawn 11.6 m wide with a third lane where the county's survey and the aerial have 6.8 m and two lanes;
    //  class 2-3 streets elsewhere are drawn metres narrower than surveyed). PSX_CITY_SURVEYLANES=1 (baked into tiles:
    //  an env switch only; default OFF).
    //
    //  Reads ONLY the game's LANE PLAN, Resources/charlotte_laneplan.bytes ("PLNP" v3, tools/city/lane_plan.py, staged by
    //  tools/county-pavement.ps1 -LanePlan; gitignored, never committed; no county geometry: the plan holds the game's own
    //  decisions per map edge and 10 m). Plan missing = today's roads. Bake and run time read the same plan, so the
    //  ribbon, the lanes, the paint, traffic, the AI line and the signals' stop lines all agree.
    //    1. LANES (at parse, before the line model starts): an edge the plan drops a lane on takes the smaller profile
    //       (never more lanes than the surveyed width holds at a real lane; the centre turn lane goes first; a lane is
    //       added only where an untagged-width street's survey holds a standard cross-section, LANES-2), its line set the
    //       profile's own split, its offset 0; its TAPR records go (they were written for the old count).
    //       (LANES-5) Where somebody read the lanes off a photograph from above the plan carries the LINE SET itself: lanes each
    //       way, the centre (double yellow, two-way left-turn lane, painted median) and the turn-only lanes.
    //    2. THE PLANNED PAVEMENT (LANES-4, right after LineModel.Init): every planned edge gets its EdgePlan - where its two
    //       pavement edges and its lanes lie, along its length - BEFORE anything reads a width. It is the one place the road's
    //       edge comes from: CityMap.Edge.HalfMax / PaveHalf (clearances) and ArmExt / ArmReach (the junction trims, the curb
    //       returns, the clusters) answer from it, and
    //    3. the line model's eases (in LineModel.BuildEases, before the gores, the through alignment, the merge zones, the
    //       aprons and the pockets) carry the same edges, so LineModel.Extents - the ribbon, the fan's corners, the curb, the
    //       walk, the gutter, the lots - returns them too. LANES-1..3 fed the plan LAST and held it to the rule's edges near
    //       every junction, because the trims had been laid from the rule: the kerbs then necked in and out at each junction,
    //       and at a short edge's joint one piece ended on the rule's edge and the next began on the plan's (a kerb up to
    //       2.6 m inside the lanes). With the junctions laid from the plan nothing is held.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool SurveyLanesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SURVEYLANES") != "0";
        public static int SlTwoSided, SlDropped, SlGained, SlSkipped, SlShifted, SlSides, SlFloored, SlPlanned, SlSeen, SlHatched, SlPainted; public static double SlMs;

        /// <summary>Were this road's lanes read from a photograph (and not only its width from the survey)?</summary>
        internal static bool SurveySeenLanes(CityMap.Edge e) => slHasSet != null && e.index < slHasSet.Length && slHasSet[e.index];
        /// <summary>Has the lane plan given this street lanes read from a photograph (its width, its offset or its line set may be another than the export's)?</summary>
        internal static bool SlOtherLanes(int e) => LineModel.ReadLanesOn && slHasSet != null && e >= 0 && e < slHasSet.Length && slHasSet[e];
        static byte[] slFrom, slTo, slSet; static bool[] slHasSet; static float[] slS0; static int[] slN, slOff;
        static short[] slL, slR, slSh;
        static int slEdges = -1; static bool slTried;
        const float SlMinShoulder = 0.15f, SlStep = 10f, SlMaxWiden = 6f, SlDs = 2f;   // the profiles' step: 2 m (the plan's eases are 1 in 15 and flatter)
        const short SlUnknown = short.MinValue;
        /// <summary>The planned edges' eases carry this tag less their edge's index (LineModel.ProfSamples sections them by their bends).</summary>
        public const long SlTag = -9000000L;

        /// <summary>(ROADSALL) the tag of the plan's own eases on an edge (LineModel.PlanPart reads them back).</summary>
        public static long SurveyLaneTag(int edge) => -(9000000L + edge);

        static byte[] slKeep;
        /// <summary>(LANES-2) bit 1 / 2: the plan widens the left / right side into a parking or bike lane: keep its edge line.
        /// (LANES-4) decided per road between junctions in the plan, so a line never starts or stops at a plain joint.</summary>
        public static int SurveyKeepEdge(CityMap.Edge e) => SurveyLanesOn && slKeep != null && e.index < slKeep.Length ? slKeep[e.index] : 0;

        static readonly Dictionary<int, float> slTurnM = new Dictionary<int, float>(256);
        static readonly Dictionary<int, float> slOpenM = new Dictionary<int, float>(256);
        /// <summary>(LANES-11, 12-23) A road that starts at a junction with fewer lanes than it has further on, as photographed: at that end so many
        /// lanes of a side (0 left, 1 right of a -> b, 2 the centre lane) are not there yet, all are m metres from it. LineModel.NarrowStarts.</summary>
        /// <summary>(LANES-16) where the surveyed kerb itself steps across a junction: 4 x edge + 2 x end (0 a, 1 b) + side of a -> b (0 left, 1 right)
        /// -> the survey's kerb there, metres outward from the map line. Read by the line gate only (CityAudit.StraightOn).</summary>
        public static readonly Dictionary<int, float> SlKerbSteps = new Dictionary<int, float>(4096);
        /// <summary>(LANES 145) pieces whose two edges and lanes were all read from the photograph: their lanes share that width even on a one-way half or a bridge, the exit lane too (LineModel.TightLanes.cs).</summary>
        public static readonly HashSet<int> SlTight = new HashSet<int>();
        /// <summary>(LANES 145) the ramp piece at a road: how long its exit (or entrance) lane runs at full width and how long it opens, as photographed, instead of the design length (CityMeshes.Merge.cs).</summary>
        public static readonly Dictionary<int, (float full, float taper)> SlExitLane = new Dictionary<int, (float, float)>();
        /// <summary>(LANES 145) a turn bay beside lanes that stand off the map's rule in the photograph: metres the bay is laid closer to them, so it stays their lane to its turn (LineModel.BayShift).</summary>
        public static readonly Dictionary<int, float> SlBayMore = new Dictionary<int, float>();
        public static float SurveyBayMore(int branch) => SurveyLanesOn && SlBayMore.TryGetValue(branch, out float m) ? m : 0f;
        /// <summary>(LANES 145) how long a lane that opens after this end of the road (2 x edge + end) takes to open in the photograph, metres: its real taper counts before the rule's (LineModel.OpenTaperM).</summary>
        /// <summary>(LANES 145, the coordinator 12-26) THE SURVEY RULES: on these roads both curbs stand where the county surveyed them and the lanes where the plan puts them; the line model's own sideways moves (splits, lane
        /// count changes, straight-through pairs) are left out, because the plan already goes on over every joint. TRNS kind 16.</summary>
        public static readonly HashSet<int> SlRule = new HashSet<int>();
        public static readonly Dictionary<int, float> SlOpenTaper = new Dictionary<int, float>();
        public static bool SurveyTaperM(int edge, bool atA, out float m) { m = 0f; return SurveyLanesOn && SlOpenTaper.TryGetValue(edge * 2 + (atA ? 0 : 1), out m); }
        /// <summary>(LANES 145) a one-way piece that has more lanes than the next: the side whose lanes go on in the photograph, in the direction of travel (+1 left, -1 right), LineModel.SurveyLaneSide.</summary>
        public static readonly Dictionary<int, int> SlStands = new Dictionary<int, int>();
        /// <summary>(LANES 145) a piece of the junctions measured by hand whose measure ends on it: the plan carries it on (East W T Harris Boulevard after University City Boulevard).</summary>
        public static readonly HashSet<int> SlOverHand = new HashSet<int>();
        public static readonly List<(int edge, bool atA, int side, int lanes, float m)> SlNarrow = new List<(int, bool, int, int, float)>(256);
        /// <summary>(LANES 145) road ends (2 x edge + end) that are narrow as photographed although the road goes straight on into a piece with more lanes: the lanes the next piece has more begin at the side street (North Tryon at 13th). The plan says so with a 1 in the record.</summary>
        public static readonly HashSet<int> SlNarrowOwn = new HashSet<int>();
        /// <summary>(LANES 145, 12-29) A LANE WITH A START AND AN END ALONG THE PIECE. Kind 28 of the plan's trailer, one row a closed stretch: that many lanes of a side (0 left, 1 right of a -> b; 4 and 5: the same, and it is the outer lane that is not there, not the one beside the middle) are not there from a0 to a1,
        /// metres from end a; outside its rows a lane is open at full width. 0 lanes: every lane of the road is there right up to the end the row lies at (a ramp brings the lane or takes it along). As many rows as the photograph has bays: a long block has several turn lanes on one side, and kinds 11 to 15 know one an end. LineModel.ShutStretches.</summary>
        public static readonly List<(int edge, int side, int lanes, float a0, float a1)> SlShut = new List<(int, int, int, float, float)>(256);
        static readonly HashSet<int> slShutEdges = new HashSet<int>();
        /// <summary>(LANES-6) Metres from this end of the road where a photograph shows all the lanes the plan gives it (kind 2 of the plan's trailer).</summary>
        public static bool SurveyOpenM(int edge, bool atA, out float m) { m = 0f; if (!SurveyLanesOn || !slOpenM.TryGetValue(edge * 2 + (atA ? 0 : 1), out m)) return false; m = Mathf.Abs(m); return true; }
        /// <summary>(LANES-8) That length is an upper bound: the photograph begins there, with every lane already open.</summary>
        public static bool SurveyOpenAtMost(int edge, bool atA) => SurveyLanesOn && slOpenM.TryGetValue(edge * 2 + (atA ? 0 : 1), out float m) && m < 0f;
        // ---- (LANES-8, 12-23) A TWO-WAY CENTRE LANE ENDS IN A POCKET ----
        // At the lights the two-way left-turn lane is one direction's own turn lane (East Morehead Street, Matthews-Mint Hill Road: two yellow
        // lines beside the oncoming traffic, a white one beside the through lanes, left arrows; MUTCD 3B.03). The game ran the two-way lane and its
        // opposing arrows up to the crosswalk. Kind 4 of the plan's trailer: the last s1 metres before that end (traffic field: 0 a, 1 b).
        static readonly Dictionary<int, float> slCentre = new Dictionary<int, float>(64);
        /// <summary>Metres before this end of e over which its two-way centre lane is the arriving traffic's own turn lane (0: none).</summary>
        public static float CentrePocketM(CityMap.Edge e, bool atA)
        {
            if (!SurveyLanesOn || slCentre.Count == 0 || e.oneway || !e.hasLset || e.lsCentre != 2 || !slCentre.TryGetValue(e.index * 2 + (atA ? 0 : 1), out float m)) return 0f;
            return Mathf.Min(m, slCentre.ContainsKey(e.index * 2 + (atA ? 1 : 0)) ? 0.5f * e.length : e.length);
        }
        /// <summary>(LANES 145) an express lane at the left of a one-way road, behind two solid white lines from s0 to s1 (metres from the piece's start), as photographed: East Independence Expressway. TRNS kind 17.</summary>
        public static readonly List<(int edge, float s0, float s1)> SlExpress = new List<(int, float, float)>(32);
        const string ExpressLine = "express lane"; const float ExpressHalf = 0.45f; public static int ExpressDrawn;
        static void ExpressMarks(CityMap map, Trims t)
        {
            ExpressDrawn = 0; if (!SurveyLanesOn) return;
            foreach (var x in SlExpress)
            {
                var e = map.edges[x.edge]; if (!e.oneway) continue; var lay = LineModel.LayoutOf(e); int k0 = -1;
                for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KWhiteDash && (k0 < 0 || lay.m[k] < lay.m[k0])) k0 = k;   // the line next to the left edge
                if (k0 < 0) continue; AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = Mathf.Max(0f, x.s0), s1 = Mathf.Min(e.length, x.s1 >= e.length - 1f ? e.length : x.s1), k = k0, what = ExpressLine }); ExpressDrawn++;
            }
        }
        static bool SpanExpress(int k) { foreach (var m in spanMarks) if (m.k == k && m.style == MkLS && m.what == ExpressLine) return true; return false; }
        public static int CentrePocketsDrawn;
        /// <summary>Its paint: the oncoming side's broken yellow solid, on the through lanes' side one solid white line in the pair's place, a left
        /// arrow at the bar and one where the pocket begins.</summary>
        static void CentrePocketMarks(CityMap map, Trims t)
        {
            CentrePocketsDrawn = 0; if (!SurveyLanesOn) return;
            foreach (var kv in slCentre)
            {
                var e = map.edges[kv.Key >> 1]; bool atA = (kv.Key & 1) == 0; float len = CentrePocketM(e, atA); if (len < 3f || (e.lsFlags & 1) == 0) continue;
                var lay = LineModel.LayoutOf(e); var ys = new List<int>(4);
                for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) ys.Add(k);
                if (ys.Count != 4 && ys.Count != 2) continue;
                ys.Sort((p, q) => lay.m[p].CompareTo(lay.m[q]));   // from the plus edge: solid, broken, the centre lane, broken, solid; a painted median: solid, solid
                bool two = ys.Count == 4;
                float s0 = atA ? 0f : e.length - len, s1 = atA ? len : e.length;
                bool goesOn = len < e.length - 1f; const float clear = 0.4f; int kw = atA ? ys[0] : ys[ys.Count - 1];   // (LANES-13) the white line begins clear of the yellow one it takes over from
                AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = goesOn && !atA ? s0 + clear : s0, s1 = goesOn && atA ? s1 - clear : s1, k = kw, what = "centre pocket" });
                if (goesOn) AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = atA ? s1 - clear : s0, s1 = atA ? s1 : s0 + clear, k = kw, what = "centre pocket" });
                if (two) AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = s0, s1 = s1, k = atA ? ys[1] : ys[2], what = "centre pocket" });
                if (two) AddMark(new PaintMark { style = MkYS, edge = e.index, s0 = s0, s1 = s1, k = atA ? ys[2] : ys[1], what = "centre pocket" });
                CentrePocketsDrawn++;
                int nd = atA ? e.a : e.b; bool turnsHere = false;     // (the pocket runs on over a plain joint: its arrow is at the junction)
                if (map.nodeEdges[nd].Count >= 3) foreach (int oi in map.nodeEdges[nd]) if (map.edges[oi].name != e.name) turnsHere = true;
                float lat = PlusOf(e) - (RoadProfiles.All[e.profile].shl + (e.lsNB + 0.5f) * RoadProfiles.LaneM), dirS = atA ? 1f : -1f;
                float cwBack = CitySignals.CrosswalkStopBack(map, t, e, nd), sEnd = atA ? t.TrimAt(e, e.a) : e.length - t.TrimAt(e, e.b), head = sEnd + dirS * (cwBack > 0f ? cwBack + 1.75f : 3f);
                float room = len - Mathf.Abs(head - (atA ? 0f : e.length));
                if (MiddleArrowsRead(e, !atA)) continue;   // (the photograph's stand there)
                if (turnsHere && room > ArrowH) Group(map, t, e, head, !atA, lat, -1, 1f, "centre pocket", false);
                if (room >= 24f) Group(map, t, e, head + dirS * (room - ArrowH - 3f), !atA, lat, -1, 1f, "centre pocket", false);
            }
        }
        static readonly Dictionary<int, List<(bool forward, bool left, float s0, float s1)>> slBays = new Dictionary<int, List<(bool, bool, float, float)>>(16);
        static int TurnKey(int e, bool forward, bool left) => (e << 2) | (forward ? 1 : 0) | (left ? 2 : 0);
        /// <summary>(LANES-6) How far back from its stop line the turn lane that ends at this end of e runs solid in the photograph (0: not known).</summary>
        static float SurveyTurnSolid(CityMap.Edge e, bool forward, bool left) => slTurnM.TryGetValue(TurnKey(e.index, forward, left), out float m) ? m : 0f;
        /// <summary>(LANES-6) The turn bays that end inside e (a drive the map has not got), as photographed; null: none.</summary>
        static List<(bool forward, bool left, float s0, float s1)> SurveyBays(CityMap.Edge e) => SurveyLanesOn && slBays.TryGetValue(e.index, out var l) ? l : null;
        static byte[] slHold;
        /// <summary>(LANES 145, off unless PSX_CITY_TURNSREAD=1) The turn lanes as read on the photograph: on a road whose number of lanes the map had right
        /// already as well, and a turn-only lane that stands at a signal turns there (TurnsAtSignal).</summary>
        static readonly bool TurnsReadOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TURNSREAD") != "0"; static int SlTurns; static readonly HashSet<int> SlTurnsSeen = new HashSet<int>();
        /// <summary>The edge carries lanes read on a photograph (and the switch is on): its turn-only lanes are the photograph's, the map's own arrows give way to them.</summary>
        static bool TurnsReadHere(CityMap.Edge e) => TurnsReadOn && SlTurnsSeen.Contains(e.index) && CityParts.Street(e.index);
        static readonly System.Text.StringBuilder SlTurnsList = System.Environment.GetEnvironmentVariable("PSX_TURNSLIST") != null ? new System.Text.StringBuilder() : null;
        /// <summary>(LANES-6) The plan itself holds the lanes where a run is re-anchored at this end (0 a, 1 b): no second shift.</summary>
        public static bool SurveyHoldsRun(CityMap.Edge e, int end) => SurveyLanesOn && slHold != null && e.plan != null && e.index < slHold.Length && (slHold[e.index] & (end == 0 ? 1 : 2)) != 0;
        /// <summary>(LANES-6) Every shift the line model starts at a joint, for the lane plan's builder (PSX_SL_JOINS=file): edge, end, metres.</summary>
        internal static List<(int e, int end, float shift)> JoinShiftList;
        /// <summary>A shift about to start at this end of e: listed when asked for; true where the plan holds the lanes there.</summary>
        public static bool SurveyJoinShift(CityMap.Edge e, int fromNode, float shift)
        {
            int end = e.a == fromNode ? 0 : 1;
            JoinShiftList?.Add((e.index, end, shift));
            return SurveyHoldsRun(e, end);
        }
        static byte[] slReal; static float[] slOffs;   // (LANES-6) slOffs: the place of a run's lanes off the map line (NaN: the rule's)
        /// <summary>(ROADSALL) the plan holds this one-way road's REAL edges (LP_DIVIDED): the kerb is not cut to "the lane and 1.4 m".</summary>
        static bool SurveyRealEdges(CityMap.Edge e) => slReal != null && e.index < slReal.Length && slReal[e.index] != 0;

        static bool LanePlanLoaded(CityMap map)
        {
            if (slFrom != null) return slEdges == map.edges.Length;
            if (slTried) return false;
            slTried = true;
            var ta = LineModel.ReadLanesOn ? Resources.Load<TextAsset>("charlotte_laneplan_read") : null;
            if (LineModel.ReadLanesOn) Debug.Log(ta != null ? "[SurveyLanes] READLANES: the plan with the roads read from photographs since" : "[SurveyLanes] READLANES: no charlotte_laneplan_read.bytes, today's plan");
            if (ta == null) ta = Resources.Load<TextAsset>("charlotte_laneplan");
            if (ta == null) { Debug.LogWarning("[SurveyLanes] Resources/charlotte_laneplan.bytes missing (tools/county-pavement.ps1 -LanePlan): today's roads"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PLNP") throw new System.Exception("not PLNP");
                    int ver = r.ReadInt32(); if (ver != 2 && ver != 3) throw new System.Exception("not PLNP v2 / v3");
                    int ne = r.ReadInt32(); slSet = new byte[5 * ne]; slHasSet = new bool[ne];
                    slFrom = new byte[ne]; slTo = new byte[ne]; slKeep = new byte[ne]; slReal = new byte[ne]; slHold = new byte[ne]; slOffs = new float[ne]; slS0 = new float[ne]; slN = new int[ne]; slOff = new int[ne];
                    var L = new List<short>(1 << 18); var R = new List<short>(1 << 18); var S = new List<short>(1 << 18);
                    for (int e = 0; e < ne; e++)
                    {
                        slFrom[e] = r.ReadByte(); slTo[e] = r.ReadByte(); byte fl = r.ReadByte();
                        slN[e] = -1; slOff[e] = L.Count; slKeep[e] = (byte)((fl >> 1) & 3); slReal[e] = (byte)(fl & 16); slHold[e] = (byte)(fl >> 6);
                        if (ver >= 3 && (fl & 8) != 0) { slHasSet[e] = true; for (int k = 0; k < 5; k++) slSet[5 * e + k] = r.ReadByte(); }
                        slOffs[e] = (fl & 32) != 0 ? r.ReadInt16() * 0.01f : float.NaN;
                        if ((fl & 1) == 0) continue;
                        slN[e] = r.ReadUInt16(); slS0[e] = r.ReadSingle();
                        for (int k = 0; k < slN[e] + 2; k++) { L.Add(r.ReadInt16()); R.Add(r.ReadInt16()); S.Add(r.ReadInt16()); }
                    }
                    // (LANES-6) after the edges: how far a turn lane's line runs solid, and bays that end inside a piece of road, both as photographed
                    slTurnM.Clear(); slBays.Clear(); slOpenM.Clear(); slCentre.Clear(); slStrip.Clear(); SlNarrow.Clear(); SlNarrowOwn.Clear(); SlShut.Clear(); slShutEdges.Clear(); SlTight.Clear(); SlRule.Clear(); SlExpress.Clear(); SlExitLane.Clear(); SlBayMore.Clear(); SlOpenTaper.Clear(); SlStands.Clear(); SlOverHand.Clear(); SlKerbSteps.Clear(); ReadPaintClear(); LineModel.LaneRoomClear(); LineModel.ProfileLanesClear(); slBarsAt.Clear(); flAt.Clear();
                    if (r.BaseStream.Position + 8 <= r.BaseStream.Length && new string(r.ReadChars(4)) == "TRNS")
                        for (int k = r.ReadInt32(); k > 0; k--)
                        {
                            int e = r.ReadInt32(); byte traffic = r.ReadByte(), side = r.ReadByte(), kind = r.ReadByte(); float a0 = r.ReadSingle(), a1 = r.ReadSingle();
                            if (kind == 0) slTurnM[TurnKey(e, traffic == 0, side == 0)] = a1;
                            else if (kind == 2) slOpenM[e * 2 + traffic] = a0 > 0.5f ? -Mathf.Max(0.01f, a1) : a1;   // (s0 1: at most that far)
                            else if (kind == 4) slCentre[e * 2 + traffic] = a1;
                            else if (kind == 5) SlTight.Add(e);
                            else if (kind == 16) SlRule.Add(e);
                            else if (kind == 17) SlExpress.Add((e, a0, a1));
                            else if (kind == 6) SlExitLane[e] = (a0, Mathf.Max(5f, a1));
                            else if (kind == 7) SlStands[e] = side == 0 ? 1 : -1;
                            else if (kind == 8) SlOverHand.Add(e);
                            else if (kind == 9) SlBayMore[e] = a1;
                            else if (kind == 10) SlOpenTaper[e * 2 + traffic] = Mathf.Max(6f, a1);
                            else if (kind > 10 && kind < 16) { SlNarrow.Add((e, traffic == 0, side, kind - 10, a1)); if (a0 > 0.5f) SlNarrowOwn.Add(e * 2 + traffic); }
                            else if (kind == 28) { if ((side < 2 || side == 4 || side == 5) && (traffic == 0 || a1 > a0)) { SlShut.Add((e, side, traffic, a0, a1)); slShutEdges.Add(e); } }
                            else if (kind == 31) LineModel.LaneRoomAdd(e, a0, a1);   // (MEDIANS 145) LineModel.LaneRoom.cs: how wide the plan draws a lane here
                            else if (kind == 32) LineModel.LaneGapAdd(e, a0, a1);   // (MEDIANS 145) ... and how far apart its two directions stand (a median on an undivided piece, the wedge of paint before one)
                            else if (kind == 29 || kind == 30 || kind == 36 || kind == 37) ReadPaintAdd(e, traffic, side, kind, a0, a1);   // (LANES 145) CityMeshes.ReadPaint.cs
                            else if (kind == 38) LineModel.ProfileLaneAdd(e, traffic, side, a0, a1);   // (LANES 145) LineModel.ProfileLanes.cs: the sides of the lanes of a street with a profile
                            else if (kind == 39) LineModel.ProfileStripAdd(e, traffic, side, a0, a1);   // (LANES 145) ... and a strip that belongs to no lane (guide island, hatched strip)
                            else if (kind == 33) slBarsAt.Add((e, a0, a1, traffic == 0 ? MedianBarStepM : traffic * 0.1f));   // (LANES 145) slanted yellow bars between the two yellow lines, as read on the photograph
                            else if (kind == 34) LineModel.LaneYellowAdd(e, side, a0, a1);   // (MEDIANS 145) the yellow line's own place, as read on the photograph
                            else if (kind == 35) flAt.Add((e, traffic, side, a0, a1));   // (MEDIANS 145) CityMeshes.FreeLines.cs: a white line that belongs to no lane of the piece
                            else if (kind >= 20 && kind <= 27) StripAdd(e, kind, a0, a1);   // (LANES-144) CityMeshes.MidStrip.cs
                            else { if (!slBays.TryGetValue(e, out var bl)) slBays[e] = bl = new List<(bool, bool, float, float)>(2); bl.Add((traffic == 0, side == 0, a0, a1)); }
                        }
                    if (r.BaseStream.Position + 8 <= r.BaseStream.Length && new string(r.ReadChars(4)) == "KSTP")
                        for (int k = r.ReadInt32(); k > 0; k--) { int key = r.ReadInt32(); SlKerbSteps[key] = r.ReadSingle(); }
                    LineModel.KcCurbs.Clear();   // (LANES 144) the surveyed curb past the splits of KEEPCURB, smoothed: centimetres off each piece's line, a station a metre
                    if (r.BaseStream.Position + 8 <= r.BaseStream.Length && new string(r.ReadChars(4)) == "KCRB")
                        for (int k = r.ReadInt32(); k > 0; k--)
                        {
                            int node = r.ReadInt32(), first = r.ReadInt32(); var c = new LineModel.KcCurb { atNode = r.ReadSingle() };
                            for (int q = r.ReadInt32(); q > 0; q--) { int e = r.ReadInt32(); var v = new float[r.ReadUInt16()]; for (int i = 0; i < v.Length; i++) { short cm = r.ReadInt16(); v[i] = cm == 32767 ? float.NaN : cm * 0.01f; } c.of[e] = v; }
                            LineModel.KcCurbs[((long)node << 32) | (uint)first] = c;
                        }
                    slL = L.ToArray(); slR = R.ToArray(); slSh = S.ToArray();
                    slEdges = ne;
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyLanes] charlotte_laneplan.bytes unreadable: " + ex.Message); slFrom = null; slEdges = -1; return false; }
            if (slEdges != map.edges.Length) { Debug.LogWarning($"[SurveyLanes] charlotte_laneplan.bytes has {slEdges} edges, the map {map.edges.Length}: today's roads"); return false; }
            // (ROADSALL, 12-23) the 16 road pieces of the two junctions measured by hand in November (University City Boulevard at W.T. Harris and the
            // crossover beside it) have their lanes from that measure, on the same photographs: the plan moved them a second time and drew a lane line
            // through the median's concrete (n4441). PSX_CITY_SP_HANDLANES=0: both on them.
            if (poPieces.Count > 0) { ProfileOverMeasures(JunctionMeasures.Current); ProfileOverCorners(map, JunctionMeasures.Current); ProfileOverPaint(map); }   // (LANES 145) CityMeshes.ProfileFirst.cs
            var hand = RoadSurfaceOn && SurveyPatchOn && System.Environment.GetEnvironmentVariable("PSX_CITY_SP_HANDLANES") != "0" ? JunctionMeasures.Current : null; int kept = 0;
            if (hand != null) foreach (int e in hand.edges.Keys)
                if (e >= 0 && e < slEdges && !SlOverHand.Contains(e)) { slTo[e] = 255; slHasSet[e] = false; slN[e] = -1; slKeep[e] = 0; slReal[e] = 0; slHold[e] = 0; slOffs[e] = float.NaN; kept++; for (int q = 0; q < 4; q++) slTurnM.Remove((e << 2) | q); slBays.Remove(e); slStrip.Remove(e); if (slShutEdges.Remove(e)) SlShut.RemoveAll(z => z.edge == e); for (int q = 0; q < 2; q++) { slOpenM.Remove(2 * e + q); slCentre.Remove(2 * e + q); } }
            if (kept > 0) Debug.Log($"[SurveyLanes] {kept} road pieces measured by hand keep their measure");
            Debug.Log($"[SurveyLanes] lane plan loaded: {slEdges} edges, {slL.Length} knots (PSX_CITY_SURVEYLANES on)");
            return true;
        }

        /// <summary>(1) CityMap's loader calls this after the lane fits and before LineModel.Init: the plan's lane drops.</summary>
        public static void SurveyLanesParse(CityMap map, float[] taprOff)
        {
            SlDropped = SlGained = SlSkipped = SlTwoSided = SlSeen = SlHatched = SlPainted = SlTurns = 0; SlTurnsSeen.Clear(); SlTurnsList?.Clear();
            if (!SurveyLanesOn || map == null || map.edges == null || !LanePlanLoaded(map)) return;
            HashSet<int> changed = null;
            foreach (var e in map.edges)
            {
                int to = slTo[e.index]; bool seen = slHasSet[e.index];
                if (to == 255 && seen) to = slFrom[e.index];
                if (to == 255 || to >= RoadProfiles.Count) continue;
                // the plan was made from the exported profile; a lane fit that moved it since keeps its own
                if (e.profile != slFrom[e.index]) { SlSkipped++; continue; }
                var pr = RoadProfiles.All[to];
                if (pr.oneway != e.oneway || !seen && pr.lanes == RoadProfiles.All[e.profile].lanes) { SlSkipped++; continue; }
                if (seen)
                {
                    // (LANES-5) the lanes as photographed: the plan's own line set
                    int q = 5 * e.index, cen = slSet[q + 2] & 15, tF = slSet[q + 3], tB = slSet[q + 4]; bool hatch = cen == 3, painted = (slSet[q + 2] & 16) != 0;   // (LANES-12) 16: the photograph shows the yellow lines
                    if (slSet[q] + slSet[q + 1] + (cen >= 2 ? 1 : 0) != pr.lanes) { SlSkipped++; continue; }
                    SlSeen++; if (hatch) SlHatched++; SlTurnsSeen.Add(e.index);
                    if (SlTurnsList != null)
                    {
                        string Tag(byte[] l) => l == null ? "-" : string.Join(",", System.Array.ConvertAll(l, q => q.ToString())); if (TurnLanesOn) EnsureTurnLanes(); (byte[] f, byte[] b) w = (null, null); if (turnLanes != null) turnLanes.TryGetValue(e.wayId, out w);
                        bool same = to == e.profile && e.hasLset && e.lsNF == slSet[q] && e.lsNB == slSet[q + 1] && e.lsCentre == (hatch ? 2 : cen) && !hatch;
                        SlTurnsList.Append($"{e.index}\t{e.name}\t{e.length:0}\t{(same ? "same number" : "other number")}\t{e.lsNF}|{e.lsNB}\t{e.lsTurnOnly & 255}|{e.lsTurnOnly >> 8}\t{slSet[q]}|{slSet[q + 1]}\t{tF}|{tB}\t{Tag(w.f)}\t{Tag(w.b)}\n");
                    }
                    if (to == e.profile && e.hasLset && e.lsNF == slSet[q] && e.lsNB == slSet[q + 1] && e.lsCentre == (hatch ? 2 : cen) && !hatch)
                    {
                        if (painted && (e.lsFlags & 1) == 0) { e.lsFlags |= 1; SlPainted++; }
                        // (LANES 145) the number was the map's already, the turn lanes are not: they were left as the map has them (Eastway 7989: the right turn lane was missing)
                        if (TurnsReadOn && CityParts.Street(e.index) && e.lsTurnOnly != (ushort)(tF | (tB << 8)))
                        { e.lsTurnOnly = (ushort)(tF | (tB << 8)); e.lsFlags = (byte)((e.lsFlags & ~(2 | 4)) | 1 | ((tF & 1) != 0 ? 2 : 0) | ((tB & 1) != 0 ? 4 : 0)); SlTurns++; }
                        continue;
                    }
                    e.hasLset = true; e.lsNF = slSet[q]; e.lsNB = slSet[q + 1]; e.lsCentre = (byte)(hatch ? 2 : cen); e.lsHatch = hatch;
                    e.lsTurnOnly = (ushort)(tF | (tB << 8));
                    e.lsFlags = (byte)((e.lsFlags & ~(2 | 4)) | 1 | ((tF & 1) != 0 ? 2 : 0) | ((tB & 1) != 0 ? 4 : 0));
                    if (to == e.profile) continue;                       // the same width: its own taper records stay
                }
                if (pr.lanes > RoadProfiles.All[e.profile].lanes) SlGained++;
                e.profile = to; e.width = pr.Width; e.shl = pr.shl; e.shr = pr.shr; e.lanes = pr.lanes; e.turnLane = pr.turnLane;
                if (!seen)
                {
                    RoadProfiles.DefaultSplit(pr, out int nF, out int nB, out int c);
                    e.hasLset = true; e.lsNF = (byte)nF; e.lsNB = (byte)nB; e.lsCentre = (byte)c; e.lsTurnOnly = 0;
                    e.lsFlags = (byte)(e.lsFlags & ~(2 | 4));
                }
                if (taprOff != null && e.index < taprOff.Length) taprOff[e.index] = 0f;
                (changed ??= new HashSet<int>()).Add(e.index);
                SlDropped++;
            }
            // (LANES-6) pieces of one lane count that meet at plain joints share one offset: no line jumps half a lane there
            if (taprOff != null)
                foreach (var e in map.edges)
                    if (e.index < taprOff.Length && !float.IsNaN(slOffs[e.index]) && (slTo[e.index] == 255 ? e.profile == slFrom[e.index] : e.profile == slTo[e.index]) && Mathf.Abs(taprOff[e.index] - slOffs[e.index]) > 0.01f)
                    { taprOff[e.index] = slOffs[e.index]; (changed ??= new HashSet<int>()).Add(e.index); }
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
            if (SlTurnsList != null) System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_TURNSLIST"), SlTurnsList.ToString());
            if (TurnsReadOn) Debug.Log($"[SurveyLanes] TURNSREAD: the turn lanes as read on {SlTurns} roads whose number of lanes the map had already");
            Debug.Log($"[SurveyLanes] lanes: {SlDropped} edges take the plan's lane count ({SlGained} of them gain lanes the survey holds, the rest drop lanes it does not; {SlSkipped} left: their profile moved since the plan; {SlTwoSided} joints open or end a lane on each side); {SlSeen} edges carry the lanes of a photograph, {SlHatched} of them a painted median, {SlPainted} get the yellow line it shows");
        }

        // ================================================================
        //  A PAINTED MEDIAN (LANES-5, 2026-12-22)
        // ================================================================
        // Read from the State's photographs of 32 roads: 14 of them are one lane each way beside a flush median - one solid
        // yellow line a side, single yellow bars across it every 9 to 14 m, each bar's end at the lane on the right of a
        // driver further on than its other end (Steele Creek Road, Ridge Road, Mallard Creek Road, Rocky River Road). The bars
        // stop short of a junction: there the median is the left-turn lane.
        /// <summary>Kind 33 of the lane plan: slanted bars between the two yellow lines, the first at s0 (metres from the piece's end a, on the line left of a to b), one every step up to s1. No row: nothing here runs.</summary>
        static readonly List<(int edge, float s0, float s1, float step)> slBarsAt = new List<(int, float, float, float)>(8);
        const float MedianBarStepM = 12f, MedianBarW = 0.35f, MedianBarOpenM = 25f;
        static void PaintedMedians(CityMap map, Trims t)
        {
            if (!SurveyLanesOn) return;
            var ls = new List<LineModel.LineAt>(16);
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.oneway || e.link || (e.lsFlags & 1) == 0 || CityTier.Of(e) > 2) continue; var strip = StripsOf(e); if (!e.lsHatch && strip == null) continue;
                float Open(int n) => n < map.nodeEdges.Length && map.nodeEdges[n].Count > 2 ? MedianBarOpenM : 0f;
                float s0 = t.TrimAt(e, e.a) + Open(e.a), s1 = e.length - t.TrimAt(e, e.b) - Open(e.b);
                float pkA = CentrePocketM(e, true), pkB = CentrePocketM(e, false);   // (LANES-8) no hatching where it is a turn lane
                if (pkA > 0f) s0 = Mathf.Max(s0, pkA + 2f); if (pkB > 0f) s1 = Mathf.Min(s1, e.length - pkB - 2f);
                if (strip != null) { foreach (var p in strip) if (p.kind == 23) Bars(e, Mathf.Max(p.s0, Mathf.Max(t.TrimAt(e, e.a) + 1f, pkA)), Mathf.Min(p.s1, e.length - Mathf.Max(t.TrimAt(e, e.b) + 1f, pkB))); continue; }
                Bars(e, s0, s1);
            }
            foreach (var r in slBarsAt) { var e = map.edges[r.edge]; if (e.a != e.b && !e.oneway) Bars(e, Mathf.Max(0f, t.TrimAt(e, e.a) + 1f), Mathf.Min(r.s1, e.length - t.TrimAt(e, e.b) - 1f), r.s0, r.step, 0.6f); }
            FreeLines(map, t);
            void Bars(CityMap.Edge e, float s0, float s1, float first = 0f, float step = MedianBarStepM, float least = 1.2f)
            {
                if (s1 - s0 < 8f) return;
                // the two lines of the median, where they are drawn at s (NaN: the median is not there yet)
                bool At(float s, out float lo, out float hi)
                {
                    lo = float.MinValue; hi = float.MaxValue; int nY = 0;
                    var lay = LineModel.LayoutOf(e); LineModel.LinesAt(e, Mathf.Clamp(s, 0f, e.length), ls);
                    foreach (var l in ls)
                        if (lay.kind[l.k] == LineModel.KYellow) { if (nY++ == 0) lo = l.lat; else hi = l.lat; }
                    if (nY != 2) return false;
                    if (lo > hi) { float q = lo; lo = hi; hi = q; }
                    return hi - lo >= least && hi - lo <= 5.5f;
                }
                var pieces = new List<Vector2[]>(16); var bps = new List<float>(64); float h = MedianBarW * 1.41421356f;
                for (float y = first + Mathf.Ceil((Mathf.Max(first, s0) - first) / step) * step; y < s1; y += step)
                {
                    if (!At(y, out _, out float hi0)) continue;
                    if (!At(y, out float lo0, out _)) continue;
                    float rise = hi0 - lo0 - 0.3f;
                    if (y + rise + h > s1) continue;
                    if (!At(y + h, out _, out float hi1) || !At(y + rise, out float lo1, out _) || !At(y + rise + h, out float lo2, out _)) continue;
                    var pc = new[] { new Vector2(hi0 - 0.15f, y), new Vector2(hi1 - 0.15f, y + h), new Vector2(lo2 + 0.15f, y + rise + h), new Vector2(lo1 + 0.15f, y + rise) };
                    pieces.Add(pc);
                    foreach (var v in pc) bps.Add(v.y);
                }
                if (pieces.Count == 0) return;
                bps.Sort();
                var uq = new List<float>(bps.Count);
                foreach (float v in bps) if (uq.Count == 0 || v - uq[uq.Count - 1] > 1e-3f) uq.Add(v);
                var tg = e.TangentAt(0.5f * (s0 + s1));
                AddMark(new PaintMark { style = MkGlyph, edge = e.index, s0 = s0, s1 = s1, pieces = pieces, bps = uq.ToArray(), side = 0, yellow = true, what = "painted median",
                                        hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) });
                SlMedianBars += pieces.Count;
            }
        }
        public static int SlMedianBars;

        /// <summary>The plan's value at arc s: knot 0 at s = 0, knots 1..n at s0 + (k - 1) * 10, knot n + 1 at the length.</summary>
        static float SlAt(short[] v, int ei, float s, float len)
        {
            int n = slN[ei], o = slOff[ei]; if (n < 0) return float.NaN;   // (GROUND 145: only its curbs are traced, CtHas)
            float s0 = slS0[ei], step = SlRule.Contains(ei) ? 5f : SlStep;   // (LANES 145: where the survey rules a knot stands every 5 m; the map line may swing 10 m aside within 25 at a split)
            float Pos(int k) => k == 0 ? 0f : k == n + 1 ? len : s0 + (k - 1) * step;
            // (a knot may be the game's own edge - at a bridge, a split's taper, a road the plan does not cover: NaN up to the next known knot)
            if (s <= 0f) return v[o] == SlUnknown ? float.NaN : v[o] * 0.01f;
            // the knot at or after s, found directly (knots 1..n are 10 m apart)
            int k = s < s0 ? 1 : Mathf.Min(n + 1, Mathf.FloorToInt((s - s0) / step) + 2);
            if (k <= n && Pos(k) < s) k++;
            if (k < n + 2)
            {
                float p0 = Pos(k - 1), p1 = Pos(k), t = p1 - p0 > 1e-4f ? Mathf.Clamp01((s - p0) / (p1 - p0)) : 1f;
                if (v[o + k - 1] == SlUnknown) return t > 0.999f && v[o + k] != SlUnknown ? v[o + k] * 0.01f : float.NaN;
                if (v[o + k] == SlUnknown) return t < 0.001f ? v[o + k - 1] * 0.01f : float.NaN;
                return Mathf.Lerp(v[o + k - 1], v[o + k], t) * 0.01f;
            }
            return v[o + n + 1] == SlUnknown ? float.NaN : v[o + n + 1] * 0.01f;
        }

        /// <summary>(LANES-4) THE PLANNED PAVEMENT of one edge, sampled every SlDs metres from its A end (the last sample
        /// extrapolated so that the value AT the far end is exact: the next piece of the road starts there).</summary>
        public sealed class EdgePlan
        {
            /// <summary>The pavement's edges off the OSM line (p: plus, left of a->b; m: minus, right) and the lanes' shift
            /// (+ left) off the line model's own place. Never inside the lanes.</summary>
            public float[] p, m, sh;
            /// <summary>The survey's own edges (NaN: that side is not surveyed; the rule's edge rides the shift).</summary>
            public float[] tp, tm;
            public float len, max;
            public static float At(float[] v, float s, float len)
            {
                float x = Mathf.Clamp(s, 0f, len) / SlDs; int i = Mathf.Min((int)x, v.Length - 1);
                return i >= v.Length - 1 ? v[v.Length - 1] : v[i] + (v[i + 1] - v[i]) * (x - i);
            }
            public float P(float s) => At(p, s, len);
            public float M(float s) => At(m, s, len);
            /// <summary>The planned edge on a side (+1 plus / left of a->b, -1 minus / right) at an end of the edge.</summary>
            public float AtEnd(bool endA, bool plus) => plus ? (endA ? p[0] : P(len)) : (endA ? m[0] : M(len));
        }

        /// <summary>THE PLANNED EDGE at (edge, side, arc): metres off the OSM line on side +1 (left of a->b) or -1 (right);
        /// the rule's own where the plan has none. What a builder that runs before the line model's eases asks.</summary>
        public static float PlannedEdge(CityMap.Edge e, int side, float s) =>
            e.plan != null ? (side > 0 ? e.plan.P(s) : e.plan.M(s))
            : e.lmPlus == 0f && e.lmMinus == 0f ? e.width * 0.5f : side > 0 ? e.lmPlus : e.lmMinus;

        /// <summary>How far an arm's pavement reaches off its OSM line at a node, on whichever side is further.</summary>
        static float ArmReach(CityMap.Edge e, int node) =>
            e.plan != null ? Mathf.Max(e.plan.AtEnd(e.a == node, true), e.plan.AtEnd(e.a == node, false)) : e.HalfMax;

        static void SlEnd(float[] v, float len)
        {
            // the last sample stands past the edge's end: carry the last piece's slope on, so the value at the end is exact
            int k = v.Length - 1; if (k < 1) return;
            float back = len - (k - 1) * SlDs;
            if (back > 0.05f) v[k] = v[k - 1] + (v[k] - v[k - 1]) * (SlDs / back);
        }

        /// <summary>Where the plan leaves an edge to the game (NaN) and takes it up again: the move away from the game's own
        /// edge fades in over the ten metres before the first planned knot, no step. d = plan less rule, u = the plan's place there.</summary>
        static void SlFade(CityMap.Edge e, float[] d, float[] u, bool lastKnown)
        {
            int n = d.Length, m = Mathf.RoundToInt(SlStep / SlDs); bool Kn(int i) => i == n - 1 ? lastKnown : !float.IsNaN(u[i]);
            // 10 m into the unknown stretch, and back along the known one as far as the kerb's own taper needs and the road's end leaves
            float mph = LineModel.SpeedMph(e), run = SlKerbRate * Mathf.Max(15f, mph <= 40f ? mph * mph / 60f : mph);
            slFadeTmp.Clear();
            for (int i = 0; i < n; i++)
            {
                if (Kn(i))
                {
                    float f = 1f;
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        int k = i; while (k >= 0 && k < n && Kn(k)) k += dir;
                        if (k < 0 || k >= n) continue;                 // no unknown stretch on this side
                        int edge = k - dir, back = edge; while (back - dir >= 0 && back - dir < n && Kn(back - dir)) back -= dir;   // the known run: edge .. back
                        float have = Mathf.Abs(edge - back) * SlDs, want = Mathf.Abs(d[edge]) * run, F = Mathf.Min(have, Mathf.Max(0f, want - SlStep));
                        f = Mathf.Min(f, Mathf.Clamp01((Mathf.Abs(i - edge) * SlDs + SlStep) / (F + SlStep)));
                    }
                    if (f < 0.999f) slFadeTmp.Add((i, d[i] * f));
                    continue;
                }
                float v = 0f; int best = m;
                for (int r = 1; r < m; r++)
                {
                    int a = i - r, b = i + r; bool ka = a >= 0 && Kn(a), kb = b < n && Kn(b);
                    if (!ka && !kb) continue;
                    int ed = ka ? a : b, dir = ka ? -1 : 1, back = ed; while (back + dir >= 0 && back + dir < n && Kn(back + dir)) back += dir;
                    float F = Mathf.Min(Mathf.Abs(back - ed) * SlDs, Mathf.Max(0f, Mathf.Abs(d[ed]) * run - SlStep));
                    best = r; v = d[ed] * SlStep / (F + SlStep); break;
                }
                if (best < m) slFadeTmp.Add((i, v * (1f - best / (float)m)));
            }
            foreach (var (i, v) in slFadeTmp) d[i] = v;
        }
        const float SlKerbRate = 1.8f;   // a kerb moves no faster than one in this x the MUTCD rate (the plan's own)
        static readonly List<(int, float)> slFadeTmp = new List<(int, float)>(16);

        /// <summary>(2) Called once by the map's loader, after LineModel.Init and before anything reads a width;
        /// in parts of a seventh of a second, for the loading screen (skyline 12-24).</summary>
        public static System.Collections.IEnumerator SurveyPlanEdges(CityMap map)
        {
            SlPlanned = 0;
            foreach (var e in map.edges) e.plan = null;
            LineModel.RelayList = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_SL_RELAYS")) ? null : new Dictionary<(int e, bool atA), float>();
            JoinShiftList = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_SL_JOINS")) ? null : new List<(int e, int end, float shift)>();
            if (!SurveyLanesOn || !LanePlanLoaded(map)) yield break;
            var slice = System.Diagnostics.Stopwatch.StartNew();
            foreach (var e in map.edges)
            {
                if (slice.ElapsedMilliseconds > 150) { yield return null; slice.Restart(); }
                int ei = e.index;
                bool rw = RwHas(ei); if (slN[ei] < 0 && !CtHas(ei) && !OlRowHas(map, ei) && !rw || e.a == e.b || e.length < 1f || (e.lmPlus == 0f && e.lmMinus == 0f)) continue;
                int n = Mathf.CeilToInt(e.length / SlDs) + 1;
                var pl = new EdgePlan { len = e.length, p = new float[n], m = new float[n], sh = new float[n], tp = new float[n], tm = new float[n] };
                float lanesP = e.lmPlus - e.shl, lanesM = e.lmMinus - e.shr;   // the lanes' outer edges, unshifted
                for (int i = 0; i < n; i++)
                {
                    float s = Mathf.Min(i * SlDs, e.length);
                    float mid = e.lmOff; if (rw && slN[ei] < 0) RwAt(ei, s, 2, ref mid); float sh = slN[ei] < 0 ? mid - e.lmOff : SlAt(slSh, ei, s, e.length) - e.lmOff;   // the plan holds the lanes' centre off the OSM line
                    if (Mathf.Abs(sh) < 0.02f) sh = 0f;
                    float tP = SlAt(slL, ei, s, e.length), tM = SlAt(slR, ei, s, e.length); if (rw) { RwAt(ei, s, 0, ref tP); RwAt(ei, s, 1, ref tM); } bool ctP = CtCurbAt(ei, s, true, ref tP), ctM = CtCurbAt(ei, s, false, ref tM); OlCurbAt(map, ei, s, true, ref tP, out float wP); OlCurbAt(map, ei, s, false, ref tM, out float wM);
                    pl.sh[i] = sh; pl.tp[i] = tP; pl.tm[i] = tM;
                    pl.p[i] = float.IsNaN(tP) ? e.lmPlus + sh : Mathf.Clamp(tP, ctP ? 0.5f : Mathf.Lerp(lanesP + sh + SlMinShoulder, 0.5f, wP), e.lmPlus + sh + (ctP || wP > 0.99f || rw || SlRule.Contains(ei) ? 25f : SlMaxWiden));
                    pl.m[i] = float.IsNaN(tM) ? e.lmMinus - sh : Mathf.Clamp(tM, ctM ? 0.5f : Mathf.Lerp(lanesM - sh + SlMinShoulder, 0.5f, wM), e.lmMinus - sh + (ctM || wM > 0.99f || rw || SlRule.Contains(ei) ? 25f : SlMaxWiden));
                    pl.max = Mathf.Max(pl.max, Mathf.Max(pl.p[i], pl.m[i]));
                }
                {
                    bool gP = false, gM = false; for (int i = 0; i < n; i++) { gP |= float.IsNaN(pl.tp[i]); gM |= float.IsNaN(pl.tm[i]); }
                    if (gP) { for (int i = 0; i < n; i++) pl.p[i] -= e.lmPlus + pl.sh[i]; SlFade(e, pl.p, pl.tp, !float.IsNaN(pl.tp[n - 1])); for (int i = 0; i < n; i++) pl.p[i] += e.lmPlus + pl.sh[i]; }
                    if (gM) { for (int i = 0; i < n; i++) pl.m[i] -= e.lmMinus - pl.sh[i]; SlFade(e, pl.m, pl.tm, !float.IsNaN(pl.tm[n - 1])); for (int i = 0; i < n; i++) pl.m[i] += e.lmMinus - pl.sh[i]; }
                }
                SlEnd(pl.p, e.length); SlEnd(pl.m, e.length); SlEnd(pl.sh, e.length); SlEnd(pl.tp, e.length); SlEnd(pl.tm, e.length);
                e.plan = pl; SlPlanned++;
            }
            PcBuild(map);
            Debug.Log($"[SurveyLanes] planned pavement: {SlPlanned} edges (their trims, corners, kerbs and clearances read the plan)");
        }

        /// <summary>The pavement outside an edge line on a planned road, from (cA, cB) to (nA, nB) across: the texture's widest
        /// paint-free band at its own scale, laid there and back (mirrored) as often as the width needs. The rule's shoulder is
        /// 0.3 m of texels: drawn over a 3 m parking lane they were streaks along the road.</summary>
        static readonly bool SlTrueOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SL_TRUE") != "0";   // (ROADSALL, 12-23) plain pavement far wider than its band of texels, tiled (n7842: smeared across the lanes)
        static float SlBandM(LineModel.Layout tex) { float hi = (tex.bandHi + 0.75f) / tex.texW, lo = (tex.bandLo + 0.25f) / tex.texW; LfBand(tex.bandLo, tex.bandHi, tex.texW, ref hi, ref lo); return (hi - lo) * tex.W; }
        static int SlShoulder(Bucket bk, LineModel.Layout tex, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                              float cA, float cB, float nA, float nB, float v0, float v1)
        {
            float tw = tex.texW, uHi = (tex.bandHi + 0.75f) / tw, uLo = (tex.bandLo + 0.25f) / tw;
            LfBand(tex.bandLo, tex.bandHi, tw, ref uHi, ref uLo);
            float W = Mathf.Max(0.1f, tex.W), band = (uHi - uLo) * W, wide = Mathf.Max(nA - cA, nB - cB);
            int n = Mathf.Max(1, Mathf.CeilToInt(wide / Mathf.Max(0.3f, band) - 1e-3f));
            float dA = (nA - cA) / n, dB = (nB - cB) / n;
            for (int i = 0; i < n; i++)
            {
                float uA = Mathf.Max(uLo, uHi - dA / W), uB = Mathf.Max(uLo, uHi - dB / W); bool back = (i & 1) == 1;
                Strip4(bk, A, B, lLA, lRA, lLB, lRB, cA + dA * i, cB + dB * i, cA + dA * (i + 1), cB + dB * (i + 1),
                       back ? uA : uHi, back ? uHi : uA, back ? uB : uHi, back ? uHi : uB, v0, v1);
            }
            return n;
        }

        static void SlAdd(CityMap.Edge e, in LineModel.Ease z)
        {
            var ez = e.lmEase; int n = ez?.Length ?? 0; var all = new LineModel.Ease[n + 1];
            if (n > 0) System.Array.Copy(ez, all, n);
            all[n] = z; e.lmEase = all;
        }

        /// <summary>(3) Called by LineModel.BuildEases once its own tapers are on the edges and before the gores, the through
        /// alignment, the merge zones, the aprons and the pockets: the plan's edges and lanes as profile eases, so that
        /// LineModel.Extents returns the plan. Where the line model itself moves the lanes sideways (a carriageway leaving
        /// its undivided road at a split, a re-anchored run) the plan's steady edges do not apply: the rule's stay there.</summary>
        public static void SurveyLanesFeed(CityMap map)
        {
            SlShifted = SlSides = SlFloored = 0;
            if (!SurveyLanesOn || slEdges != map.edges.Length) return;
            // for tools/city/lane_plan.py (LP_RELAYS): where the line model runs the lanes across itself, the plan holds them still
            if (LineModel.RelayList != null)
            {
                var sb = new System.Text.StringBuilder(); var keys = new List<(int e, bool atA)>(LineModel.RelayList.Keys); keys.Sort();
                foreach (var q in keys) sb.Append(q.e).Append('\t').Append(q.atA ? 0 : 1).Append('\t').Append(LineModel.RelayList[q].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_SL_RELAYS"), sb.ToString());
            }
            if (JoinShiftList != null)
            {
                var sj = new System.Text.StringBuilder(); JoinShiftList.Sort();
                foreach (var q in JoinShiftList) sj.Append(q.e).Append('\t').Append(q.end).Append('\t').Append(q.shift.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_SL_JOINS"), sj.ToString());
                JoinShiftList.Clear();   // the line model is built more than once a run: the file holds the last build's, each shift once
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string fadeTo = System.Environment.GetEnvironmentVariable("PSX_SL_FADE"); var fade = string.IsNullOrEmpty(fadeTo) ? null : new System.Text.StringBuilder("edge\tlen\ts0\ts1\town\tplan\tlost\ttag\tname\n");
            foreach (var e in map.edges)
            {
                var pl = e.plan; if (pl == null) continue;
                int n = pl.p.Length; long tag = SurveyLaneTag(e.index);
                bool rule = SlRule.Contains(e.index); if (rule && e.lmEase != null) { e.lmEase = System.Array.FindAll(e.lmEase, z => !z.shift); if (e.lmEase.Length == 0) e.lmEase = null; }
                bool ruled = e.lmEase != null;   // the line model has tapers of its own here
                // how much of the plan applies at each sample: none where the line model's own shift is at its fullest, all of it where
                // that shift is none, in between by its share (LANES-7: it used to give way within the first 10 to 50 cm of that shift,
                // a swing of up to 1.7 m in 15 m at the splits; now the lanes pass from the one to the other over the whole taper)
                float[] w = null;
                if (ruled)
                {
                    float RsAt(int i) => Mathf.Abs(LineModel.ShiftAt(e, Mathf.Min(i * SlDs, e.length)));
                    for (int i = 0; i < n; i++)
                    {
                        if (RsAt(i) <= 0.01f) continue;
                        int j = i; float most = 0f;
                        while (j < n && RsAt(j) > 0.01f) { most = Mathf.Max(most, RsAt(j)); j++; }
                        if (most > 0.1f)
                        {
                            if (w == null) { w = new float[n]; for (int k = 0; k < n; k++) w[k] = 1f; }
                            for (int k = i; k < j; k++) w[k] = Mathf.Clamp01(1f - RsAt(k) / most);
                        }
                        i = j;
                    }
                }
                if (fade != null && w != null)
                {
                    // where the line model's own shift takes the plan's place: how much of the plan is lost, and to which rule
                    float own = 0f, plan = 0f, lost = 0f, s0 = -1f, s1 = 0f; long tg = 0; float bigT = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        if (w[i] >= 0.999f) continue;
                        float s = Mathf.Min(i * SlDs, e.length); if (s0 < 0f) s0 = s; s1 = s;
                        own = Mathf.Max(own, Mathf.Abs(LineModel.ShiftAt(e, s))); plan = Mathf.Max(plan, Mathf.Abs(pl.sh[i])); lost = Mathf.Max(lost, Mathf.Abs(pl.sh[i]) * (1f - w[i]));
                        foreach (var z in e.lmEase) if (z.shift) { float r = Mathf.Abs(LineModel.EaseAt(e, z, s)); if (r > bigT) { bigT = r; tg = z.tag; } }
                    }
                    if (s0 >= 0f) fade.Append(System.FormattableString.Invariant($"{e.index}\t{e.length:0}\t{s0:0}\t{s1:0}\t{own:0.00}\t{plan:0.00}\t{lost:0.00}\t{tg}\t{e.name}\n"));
                }
                var sh = pl.sh; bool anySh = false;
                if (w != null) { sh = new float[n]; for (int i = 0; i < n; i++) sh[i] = pl.sh[i] * w[i]; }
                for (int i = 0; i < n && !anySh; i++) anySh = Mathf.Abs(sh[i]) > 0.005f;
                if (anySh)
                {
                    SlAdd(e, new LineModel.Ease { shift = true, side = 1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = sh, profD0 = 0f, profDs = SlDs, tag = tag });
                    SlShifted++;
                }
                // the pavement edge per side, pavement only, never inside the lanes (the extents read once per sample)
                bool rwE = RwHas(e.index), cutKerb = ruled && !rule && !rwE && !SurveyRealEdges(e);
                int kpe = SurveyKeepEdge(e); bool keepP = (kpe & 1) != 0, keepM = (kpe & 2) != 0;
                float[] wp = new float[n], wm = new float[n]; bool anyP = false, anyM = false, gapP = false, gapM = false, lastP = false, lastM = false;
                for (int i = 0; i < n; i++)
                {
                    float s = Mathf.Min(i * SlDs, e.length), cM, cP, lM, lP;
                    LineModel.Extents(e, s, out cM, out cP);
                    if (ruled) LineModel.ExtentsBefore(e, s, out lM, out lP);   // the lanes' frame: lanes + shoulders, their tapers in
                    else { lM = cM; lP = cP; }
                    float tP = i == n - 1 ? SlAt(slL, e.index, s, e.length) : pl.tp[i], tM = i == n - 1 ? SlAt(slR, e.index, s, e.length) : pl.tm[i]; if (rwE && i == n - 1) { RwAt(e.index, s, 0, ref tP); RwAt(e.index, s, 1, ref tM); } float qP = tP, qM = tM; bool ctP = CtCurbAt(e.index, s, true, ref qP), ctM = CtCurbAt(e.index, s, false, ref qM); if (i == n - 1) { tP = qP; tM = qM; } float oP = tP, oM = tM; bool olP = OlCurbAt(map, e.index, s, true, ref oP, out float wP), olM = OlCurbAt(map, e.index, s, false, ref oM, out float wM); if (i == n - 1) { tP = oP; tM = oM; }
                    gapP |= float.IsNaN(tP); gapM |= float.IsNaN(tM); if (i == n - 1) { lastP = !float.IsNaN(tP); lastM = !float.IsNaN(tM); }
                    if (!float.IsNaN(tP))
                    {
                        float floor = ctP ? 0.5f : Mathf.Lerp(lP - e.shl + SlMinShoulder, 0.5f, wP), want = Mathf.Min(tP, cP + (ctP || rule || rwE ? 25f : SlMaxWiden));
                        if (cutKerb && !olP && !ctP) want = Mathf.Min(want, lP - e.shl + Mathf.Max(keepP ? 3.6f : 1.4f, e.shl) + SlJointRoom(e, true, keepP, s));   // (a lane still opening on its taper, no edge line: the kerb opens with it)
                        if (want < floor) { want = floor; SlFloored++; }
                        wp[i] = want - cP; anyP |= Mathf.Abs(wp[i]) > 0.005f;
                    }
                    if (!float.IsNaN(tM))
                    {
                        float floor = ctM ? 0.5f : Mathf.Lerp(lM - e.shr + SlMinShoulder, 0.5f, wM), want = Mathf.Min(tM, cM + (ctM || rule || rwE ? 25f : SlMaxWiden));
                        if (cutKerb && !olM && !ctM) want = Mathf.Min(want, lM - e.shr + Mathf.Max(keepM ? 3.6f : 1.4f, e.shr) + SlJointRoom(e, false, keepM, s));
                        if (want < floor) { want = floor; SlFloored++; }
                        wm[i] = want - cM; anyM |= Mathf.Abs(wm[i]) > 0.005f;
                    }
                }
                if (anyP && gapP) SlFade(e, wp, pl.tp, lastP);
                if (anyM && gapM) SlFade(e, wm, pl.tm, lastM);
                if (anyP) { SlEnd(wp, e.length); SlAdd(e, new LineModel.Ease { widen = true, measure = true, side = 1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = wp, profD0 = 0f, profDs = SlDs, tag = tag }); SlSides++; }
                if (anyM) { SlEnd(wm, e.length); SlAdd(e, new LineModel.Ease { widen = true, measure = true, side = -1, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = wm, profD0 = 0f, profDs = SlDs, tag = tag }); SlSides++; }
            }
            if (fade != null) System.IO.File.WriteAllText(fadeTo, fade.ToString());
            SlMs = clock.Elapsed.TotalMilliseconds;
            Debug.Log($"[SurveyLanes] PSX_CITY_SURVEYLANES: {SlDropped} edges with their lane count changed, {SlShifted} edges' lanes centred on the survey, {SlSides} sides' kerb line to the survey ({SlFloored * SlDs:0} metres held at the lane band), {LineModel.PocketsHeld} turn lanes kept full to their junction, in {SlMs:0} ms");
        }

        /// <summary>How much more than "the lane and 1.4 m" the kerb may have at s because the plan has more at the road's end: what
        /// the plan has there is what the next road has too (one value per joint), and it runs out at one in SlKerbRun.</summary>
        static float SlJointRoom(CityMap.Edge e, bool plus, bool keep, float s)
        {
            float sh = plus ? e.shl : e.shr, room = 0f;
            for (int k = 0; k < 2; k++)
            {
                float at = k == 0 ? 0f : e.length, v = SlAt(plus ? slL : slR, e.index, at, e.length), lM, lP;
                if (float.IsNaN(v)) continue;
                LineModel.ExtentsBefore(e, at, out lM, out lP);
                room = Mathf.Max(room, v - ((plus ? lP : lM) - sh + Mathf.Max(keep ? 3.6f : 1.4f, sh)) - Mathf.Abs(s - at) / SlKerbRun);
            }
            return room;
        }
        const float SlKerbRun = 36f;

        /// <summary>(LANES-4, reading only) One line of a junction's state: fan or not, its cluster, its arms' trims, its through lines.</summary>
        public static string SlNodeState(CityMap map, Trims t, int n)
        {
            var sb = new System.Text.StringBuilder(); var inv = System.Globalization.CultureInfo.InvariantCulture;
            var c = t.ClusterOfNode(n); int before = ThroughStats.junctions;
            int cl = ThroughStats.skipCluster, nl = ThroughStats.skipNoLines, an = ThroughStats.skipAngle;
            string thru = "-";
            if (t.patch[n]) { ThroughLines(map, t, n, Vector3.zero, true); thru = ThroughStats.junctions > before ? "lines" : ThroughStats.skipCluster > cl ? "cluster" : ThroughStats.skipNoLines > nl ? "nolines" : ThroughStats.skipAngle > an ? "angle" : "other"; ReleaseStrips(); }
            sb.Append(n).Append('\t').Append(t.patch[n] ? "fan" : t.mitre != null && t.mitre[n] ? "mitre" : "none").Append('\t').Append(c != null ? "C" + c.owner + "/" + c.nodes.Length : "-").Append('\t').Append(thru);
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; sb.Append(string.Format(inv, "\te{0}:{1:0.00}:{2}:{3:0.0}", ei, t.TrimAt(e, n), t.BranchAt(e, n), e.length)); }
            return sb.ToString();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE MIDDLE STRIP CHANGES ALONG THE ROAD (LANES-144, 2026-12-25). A road with a lane's width between its two directions uses it for one thing after another: a left-turn lane to this drive, a hatched stretch, a left-turn
    /// lane for the other direction, a two-way turn lane (Ballantyne Commons Parkway, Weddington Road, Marsh Road, Moss Road). The plan could say one thing for a whole piece of road, so 14 of the 189 miles read from the
    /// photographs had the strip painted wrong with its pavement right. Now a piece with such a strip carries its stretches as photographed (kinds 20 to 23 of the plan's trailer, metres along the piece): 20 two-way turn
    /// lane, 21 the left-turn lane of the traffic a -> b, 22 of the traffic b -> a, 23 hatched, 24 / 25 one yellow line in the photograph beside the turn lane 21 / 22 (where the strip lies open: dots for its white line, no arrows), 26 / 27 the same farther off (no white line). Paint only; the lanes and the pavement stay. The last metres before a stop line stay with the pocket of kind 4.
    /// PSX_CITY_MIDSTRIP=0 leaves the strip two-way over the whole piece.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool MidStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MIDSTRIP") != "0";
        static readonly Dictionary<int, List<(byte kind, float s0, float s1)>> slStrip = new Dictionary<int, List<(byte, float, float)>>(1024);
        static void StripAdd(int e, byte kind, float a0, float a1) { if (!slStrip.TryGetValue(e, out var l)) slStrip[e] = l = new List<(byte, float, float)>(4); l.Add((kind, a0, a1)); }
        static List<(byte kind, float s0, float s1)> StripsOf(CityMap.Edge e) => SurveyLanesOn && MidStripOn && e.lsCentre == 2 && !e.lsHatch && !e.oneway && slStrip.TryGetValue(e.index, out var l) ? l : null;
        /// <summary>What the strip is at s: 20 two-way (also where the plan says nothing), 21 / 22 a left-turn lane, 23 hatched.</summary>
        public static int StripKindAt(CityMap.Edge e, float s) { var l = StripsOf(e); if (l != null) foreach (var p in l) if (s >= p.s0 && s <= p.s1) return p.kind; return 20; }
        public static int StripBays, StripHatched, StripTapers; public static float StripTaperM;

        /// <summary>(LANES 12-25) Where the strip of a left-turn lane opens out of the double yellow line, the new lane opens on the white side: the yellow line beside the oncoming traffic runs through, dots stand beside the
        /// traffic that turns (South Boulevard, North Tryon Street, NC OneMap). It was a yellow wedge between two yellow lines. PSX_CITY_STRIPTAPER=0: as before.</summary>
        public static readonly bool StripTaperOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STRIPTAPER") != "0";
        static readonly List<LineModel.LineAt> stAt = new List<LineModel.LineAt>(12);
        /// <summary>How far apart the strip's two outer lines are drawn at s; -1: one of them is not there.</summary>
        static float StripWide(CityMap.Edge e, List<int> ys, float s) { LineModel.LinesAt(e, s, stAt); float a = float.NaN, b = float.NaN; foreach (var l in stAt) { if (l.k == ys[0]) a = l.lat; if (l.k == ys[ys.Count - 1]) b = l.lat; } return float.IsNaN(a) || float.IsNaN(b) ? -1f : Mathf.Abs(a - b); }
        public const string StripOpens = "middle turn lane opens";
        static void StripTaperMarks(CityMap map)
        {
            StripTapers = 0; StripTaperM = 0f; if (!SurveyLanesOn || !MidStripOn || !StripTaperOn) return; const string what = StripOpens; const float step = 0.5f, clear = 0.5f;
            var es = new HashSet<int>(slStrip.Keys); foreach (int k in slCentre.Keys) es.Add(k >> 1); var order = new List<int>(es); order.Sort();
            foreach (int ei in order)
            {
                if (ei >= map.edges.Length) continue; var e = map.edges[ei]; if (e.lmEase == null || (e.lsFlags & 1) == 0 || e.a == e.b || e.link || e.oneway || e.lsCentre != 2 || e.lsHatch) continue;
                var lay = LineModel.LayoutOf(e); var ys = new List<int>(4); for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) ys.Add(k);
                if (ys.Count != 4) continue; ys.Sort((p, q) => lay.m[p].CompareTo(lay.m[q])); float full = Mathf.Abs(lay.m[ys[3]] - lay.m[ys[0]]); if (full < 1f) continue;
                float Wide(float s) => StripWide(e, ys, s);
                int KindAt(float s) => s < CentrePocketM(e, true) ? 22 : s > e.length - CentrePocketM(e, false) ? 21 : StripKindAt(e, s);
                float from = -1f; bool openA = false;
                for (float s = 0.25f; ; s += step)
                {
                    bool end = s >= e.length; float w = end ? -1f : Wide(s); bool part = w > 0.35f && w < full - 0.1f; if (part && from < 0f) { from = Mathf.Max(0f, s - 0.5f * step); openA = from > 1f && Wide(from - 0.5f) >= full - 0.1f; }
                    if (!part && from >= 0f)
                    {
                        float to = end ? e.length : s - 0.5f * step; bool openB = !end && w >= full - 0.1f;
                        if (to - from > 4f && openA != openB)
                        {
                            int kd = 20; for (float q = 1f; q <= 12f && kd == 20; q += 0.5f) { float sq = openA ? from - q : to + q; if (sq < 0f || sq > e.length) break; kd = KindAt(sq); } if (KindAt(0.5f * (from + to)) >= 24) kd = 0;   // (the plan names the opening itself: StripMarks)
                            if (kd == 21 || kd == 22)
                            {
                                int white = kd == 21 ? ys[3] : ys[0]; float a = openA ? from : from + clear, b = openA ? to - clear : to;
                                AddMark(new PaintMark { style = MkDW, edge = ei, s0 = a, s1 = b, k = white, what = what }); if (openA) AddMark(new PaintMark { style = MkOff, edge = ei, s0 = b, s1 = to, k = white, what = what }); else AddMark(new PaintMark { style = MkOff, edge = ei, s0 = from, s1 = a, k = white, what = what });
                                StripTapers++; StripTaperM += to - from;
                            }
                        }
                        from = -1f;
                    }
                    if (end) break;
                }
            }
        }

        /// <summary>The paint of the left-turn lanes and the hatched stretches: the strip's own four lines, drawn as each stretch has them.</summary>
        static void StripMarks(CityMap map, Trims t)
        {
            StripBays = StripHatched = 0; if (!SurveyLanesOn || !MidStripOn) return; const float clear = 0.4f; const string what = "middle strip";
            foreach (var kv in slStrip)
            {
                var e = map.edges[kv.Key]; if ((e.lsFlags & 1) == 0 || e.a == e.b || e.link) continue; var parts = StripsOf(e); if (parts == null) continue;
                var lay = LineModel.LayoutOf(e); var ys = new List<int>(4); for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) ys.Add(k);
                if (ys.Count != 4) continue; ys.Sort((p, q) => lay.m[p].CompareTo(lay.m[q]));   // from the plus edge: solid, broken, the strip, broken, solid
                float lo = CentrePocketM(e, true), hi = e.length - CentrePocketM(e, false), lat = PlusOf(e) - (RoadProfiles.All[e.profile].shl + (e.lsNB + 0.5f) * RoadProfiles.LaneM), tA = t.TrimAt(e, e.a), tB = e.length - t.TrimAt(e, e.b);
                foreach (var p in parts)
                {
                    float s0 = Mathf.Max(p.s0, lo), s1 = Mathf.Min(p.s1, hi); if (p.kind == 20 || s1 - s0 < 1f) continue;
                    void Put(byte style, int k, float a, float b) { if (b - a > 0.05f) AddMark(new PaintMark { style = style, edge = e.index, s0 = a, s1 = b, k = k, what = what }); }
                    if (p.kind == 23) { Put(MkOff, ys[1], s0, s1); Put(MkOff, ys[2], s0, s1); StripHatched++; continue; }
                    bool ab = p.kind == 21 || p.kind == 24 || p.kind == 26; int white = ab ? ys[3] : ys[0], gone = ab ? ys[2] : ys[1], solid = ab ? ys[1] : ys[2];
                    // along the stretch by how far the strip is open there: not at all (nothing), opening (white dots), whole (the white line; dots beside one yellow line of the photograph, nothing far from the turn lane). The line beside the oncoming traffic runs through
                    float full = Mathf.Abs(lay.m[ys[3]] - lay.m[ys[0]]) - 0.1f, from = s0, best0 = s0, best1 = s0; int was = -1;
                    if (!StripTaperOn) { if (p.kind >= 24) { Put(MkOff, ys[1], s0, s1); Put(MkOff, ys[2], s0, s1); continue; } }
                    for (float s = s0 + 0.25f; ; s += 0.5f)
                    {
                        bool end = s >= s1; float w = end ? 0f : StripTaperOn ? StripWide(e, ys, s) : 99f; int now = end ? -2 : w < 0.35f ? 0 : w < full ? 1 : 2; if (was == -1) { was = now; continue; } if (now == was) continue;
                        float to = end ? s1 : s - 0.25f;
                        if (was > 0 && to - from > 0.6f)
                        {
                            float w0 = from > 0.5f ? from + clear : from, w1 = to < e.length - 0.5f ? to - clear : to;   // (the white line stands clear of the yellow it takes over from, at an end inside the road)
                            if (p.kind >= 26 || w1 - w0 < 0.1f) Put(MkOff, white, from, to);
                            else { AddMark(new PaintMark { style = was == 1 || p.kind >= 24 ? MkDW : MkLS, edge = e.index, s0 = w0, s1 = w1, k = white, what = was == 1 || p.kind >= 24 ? StripOpens : what }); Put(MkOff, white, from, w0); Put(MkOff, white, w1, to); }
                            Put(MkOff, gone, from, to); Put(MkYS, solid, from, to); if (was == 1 || p.kind >= 24) { StripTapers++; StripTaperM += to - from; } if (was == 2 && to - from > best1 - best0) { best0 = from; best1 = to; }
                        }
                        from = to; was = now; if (end) break;
                    }
                    if (p.kind >= 24) continue; s0 = best0; s1 = best1; if (s1 - s0 < 1f) continue; StripBays++;
                    // its arrows: one where the traffic waits, one where the lane begins
                    float a0 = Mathf.Max(s0, tA + 1f), a1 = Mathf.Min(s1, tB - 1f), room = a1 - a0, dir = ab ? -1f : 1f, head = ab ? a1 - 3f : a0 + 3f; if (room < ArrowH + 4f) continue;
                    Group(map, t, e, head, ab, lat, -1, 1f, what, false); if (room >= 28f) Group(map, t, e, head + dir * (room - ArrowH - 6f), ab, lat, -1, 1f, what, false);
                }
            }
        }
    }
}

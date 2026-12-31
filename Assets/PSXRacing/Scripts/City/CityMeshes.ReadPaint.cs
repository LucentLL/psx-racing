using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  LANE LINES AND ARROWS AS READ ON THE PHOTOGRAPH (LANES 145, 12-29)
    //  The game paints a turn lane's line solid for a set length, every lane line solid over the last 12 m before a stop bar, and one arrow (with ONLY) at
    //  the bar. On the photographs the solid part begins where that street's painters began it, the lines between through lanes stay broken to the bar, and
    //  many approaches have two or three sets of arrows and no word. Rows of the lane plan's trailer (TRNS) say so, place by place; where nobody has read
    //  a line or an approach the rules stay.
    //    kind 29, a line:   traffic byte 0 the lanes a to b, 1 b to a; side = line * 8 + style (line 0 between the first and second lane from the left in
    //                       the direction of travel; style 0 broken, 1 solid, 2 dots, 3 none); from a0 to a1, metres from the piece's end a.
    //    kind 30, an arrow: traffic byte as above; side = lane (0 the leftmost) + 16 with the word ONLY; a0 its middle, metres from end a; a1 = 1 left +
    //                       2 straight + 4 right. a1 = 0: looked at, no arrow there. With one such row the approach has these arrows and no others.
    //                       Lane 15 = the lane in the middle of the road (between the two directions), where it is this direction's turn lane.
    // ======================================================================
    public static partial class CityMeshes
    {
        const string ReadArrow = "read arrow", ReadLine = "read line";
        static readonly Dictionary<int, List<(int line, int style, float s0, float s1)>> rpLines = new Dictionary<int, List<(int, int, float, float)>>(64);
        static readonly Dictionary<int, List<(int lane, bool word, int glyph, float s)>> rpArrows = new Dictionary<int, List<(int, bool, int, float)>>(64);
        /// <summary>A photograph's arrow whose place lies on the junction's own paving: laid where the lane has room, and how far it still has to go.</summary>
        static readonly Dictionary<PaintMark, float> rpAhead = new Dictionary<PaintMark, float>();
        public static int RpLines, RpArrows, RpArrowsLost;
        static bool rpLaying;

        static void ReadPaintClear() { rpLines.Clear(); rpArrows.Clear(); PwClear(); }
        static void ReadPaintAdd(int edge, byte traffic, byte side, byte kind, float a0, float a1)
        {
            if (kind >= 36) { PwAdd(edge, traffic, side, kind, a0, a1); return; }   // CityMeshes.ProfileLines.cs
            int key = edge * 2 + (traffic & 1);
            if (kind == 29) { if (!rpLines.TryGetValue(key, out var l)) rpLines[key] = l = new List<(int, int, float, float)>(4); l.Add((side >> 3, side & 7, a0, a1)); }
            else { if (!rpArrows.TryGetValue(key, out var l)) rpArrows[key] = l = new List<(int, bool, int, float)>(4); l.Add((side & 15, (side & 16) != 0, Mathf.RoundToInt(a1) & 7, a0)); }
        }
        /// <summary>The arrows of this direction's lanes are the photograph's: no rule lays another one.</summary>
        static bool ArrowsRead(CityMap.Edge e, bool forward) => !rpLaying && rpArrows.Count > 0 && rpArrows.ContainsKey(e.index * 2 + (forward ? 0 : 1));

        /// <summary>The photograph has been read for the turn arrows of the lane in the middle of the road: the pocket's own ones stay away.</summary>
        const int MiddleLane = 15;
        static bool MiddleArrowsRead(CityMap.Edge e, bool forward)
        {
            if (rpArrows.Count == 0 || !rpArrows.TryGetValue(e.index * 2 + (forward ? 0 : 1), out var l)) return false;
            foreach (var r in l) if (r.lane == MiddleLane) return true;
            return false;
        }

        /// <summary>The white lines of one direction, the leftmost first in its direction of travel.</summary>
        static List<int> RpWhite(CityMap.Edge e, LineModel.Layout lay, bool forward)
        {
            var w = new List<int>(6); float lo = float.MaxValue, hi = float.MinValue;
            if (!e.oneway) for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
            float mid = 0.5f * (lo + hi);
            for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KWhiteDash && (e.oneway || lo <= hi && (lay.m[k] > mid) == forward)) w.Add(k);
            w.Sort((a, b) => forward ? lay.m[a].CompareTo(lay.m[b]) : lay.m[b].CompareTo(lay.m[a])); return w;
        }

        static readonly List<LineModel.LineAt> rpAt = new List<LineModel.LineAt>(16);
        /// <summary>The lane about a drawn place across the road: wide enough for an arrow there. What the other lanes do (a bay not open yet on the far side, a shoulder) is no matter.</summary>
        static bool ReadLaneThere(CityMap.Edge e, float s, float lat, out float wide)
        {
            LineModel.Extents(e, s, out float eM, out float eP); float lo = -eM, hi = eP; rpAt.Clear(); LineModel.LinesAt(e, s, rpAt);
            foreach (var l in rpAt) if (l.lat <= lat) lo = Mathf.Max(lo, l.lat); else hi = Mathf.Min(hi, l.lat);
            wide = hi - lo; return wide >= 2.4f && lat - lo >= 0.9f && hi - lat >= 0.9f;
        }

        static void ReadPaintMarks(CityMap map, Trims t)
        {
            RpLines = RpArrows = RpArrowsLost = 0; rpAhead.Clear(); if (!SurveyLanesOn || rpLines.Count + rpArrows.Count == 0) return;
            var at = new List<LineModel.LineAt>(16);
            foreach (var kv in rpLines)
            {
                var e = map.edges[kv.Key >> 1]; bool fwd = (kv.Key & 1) == 0; var lay = LineModel.LayoutOf(e); if (lay == null) continue; var w = RpWhite(e, lay, fwd);
                foreach (var r in kv.Value)
                {
                    if (r.line >= w.Count) { Note($"read line {r.line} of e{e.index}: the road has {w.Count}"); continue; }
                    int k = w[r.line]; float s0 = Mathf.Max(0f, r.s0), s1 = Mathf.Min(e.length, r.s1); if (s1 - s0 < 0.5f) continue;
                    // the rules' own paint on this line goes, over this stretch only
                    if (Marks.TryGetValue(e.index, out var ms))
                        for (int i = ms.Count - 1; i >= 0; i--)
                        {
                            var m = ms[i]; if (m.k != k || m.style != MkLS && m.style != MkDW && m.style != MkOff || m.what != "turn-only" && m.what != "turn lane opens" && m.what != "to the bar" && m.what != "bay" || m.s1 <= s0 || m.s0 >= s1) continue;
                            // (a line that comes out of the yellow one keeps the half metre that sets it clear of it)
                            if (m.style == MkOff) continue;
                            ms.RemoveAt(i);
                            if (m.s0 < s0 - 0.05f) ms.Add(new PaintMark { style = m.style, edge = m.edge, s0 = m.s0, s1 = s0, k = k, what = m.what });
                            if (m.s1 > s1 + 0.05f) ms.Add(new PaintMark { style = m.style, edge = m.edge, s0 = s1, s1 = m.s1, k = k, what = m.what });
                        }
                    if (r.style == 0) { RpLines++; continue; }
                    // not where the lane beside the line has no width yet: there the line lies on its neighbour
                    float from = -1f;
                    for (float s = s0; ; s += 0.5f)
                    {
                        bool end = s >= s1, free = false;
                        if (!end)
                        {
                            at.Clear(); LineModel.LinesAt(e, s, at); float me = float.NaN; foreach (var l in at) if (l.k == k) me = l.lat; free = !float.IsNaN(me);
                            if (free) foreach (var l in at) if (l.k != k && Mathf.Abs(l.lat - me) < 0.45f) free = false;
                        }
                        if (free && from < 0f) from = s;
                        if (!free && from >= 0f) { float to = Mathf.Min(s, s1); if (to - from > 0.8f) AddMark(new PaintMark { style = r.style == 1 ? MkLS : r.style == 2 ? MkDW : MkOff, edge = e.index, s0 = from, s1 = to, k = k, what = ReadLine }); from = -1f; }
                        if (end) break;
                    }
                    RpLines++;
                }
            }
            rpLaying = true;
            try
            {
                foreach (var kv in rpArrows)
                {
                    var e = map.edges[kv.Key >> 1]; bool fwd = (kv.Key & 1) == 0; int n = fwd ? (e.hasLset ? e.lsNF : RoadProfiles.All[e.profile].lanes) : e.lsNB;
                    foreach (var r in kv.Value)
                    {
                        if (r.glyph == 0 && !r.word) continue; bool middle = r.lane == MiddleLane && !e.oneway && e.hasLset && e.lsCentre == 2; if (!middle && r.lane >= n) { RpArrowsLost++; Note($"read arrow of e{e.index}: lane {r.lane} of {n}"); continue; }
                        int turn = (r.glyph & 1) != 0 && (r.glyph & 4) == 0 ? -1 : (r.glyph & 4) != 0 && (r.glyph & 1) == 0 ? 1 : 0; float half = 0.5f * (r.glyph == 0 ? WordH : ArrowH), lat = LaneLatOf(e, fwd, middle ? -1 : r.lane);   // (-1: one lane to the left of the innermost, the middle of the middle lane)
                        float head = fwd ? r.s + half : r.s - half, room = PwStreet(e.index) ? (fwd ? e.length : 0f) : fwd ? e.length - t.TrimAt(e, e.b) - 1f : t.TrimAt(e, e.a) + 1f, over = fwd ? Mathf.Max(0f, head - room + 0.01f) : Mathf.Min(0f, head - room - 0.01f); bool laid = false;
                        for (int q = 0; q < 9 && !laid; q++)
                        {
                            float off = (q + 1) / 2 * ((q & 1) != 0 ? 1f : -1f); if (over != 0f && (fwd ? off > 0f : off < 0f)) continue;
                            laid = Group(map, t, e, head - over + off, fwd, lat, turn, 1f, ReadArrow, r.word, r.glyph);
                            if (laid && Mathf.Abs(over) > 0.05f && Marks.TryGetValue(e.index, out var ms)) rpAhead[ms[ms.Count - 1]] = over - off;
                        }
                        if (laid) RpArrows++; else { RpArrowsLost++; Note($"read arrow of e{e.index} at {r.s:0} m: no full lane there"); }
                    }
                }
            }
            finally { rpLaying = false; }
            Debug.Log($"[ReadPaint] {RpLines} stretches of lane lines and {RpArrows} arrows as read on the photographs, {RpArrowsLost} arrows without a full lane; {rpAhead.Count} go on onto a junction's paving");
        }

        /// <summary>How the photograph draws line k of this road at s: 0 broken, 1 solid, 2 dots, 3 none; -1 nobody has read it.</summary>
        static int ReadStyleAt(CityMap.Edge e, int k, float s)
        {
            if (!SurveyLanesOn || rpLines.Count == 0) return -1; var lay = LineModel.LayoutOf(e); if (lay == null) return -1;
            for (int tr = 0; tr < 2; tr++)
            {
                if (!rpLines.TryGetValue(e.index * 2 + tr, out var l)) continue; var w = RpWhite(e, lay, tr == 0);
                foreach (var r in l) if (r.line < w.Count && w[r.line] == k && s >= r.s0 - 0.5f && s <= r.s1 + 0.5f) return r.style;
            }
            return -1;
        }
        /// <summary>A broken or dotted lane line on over the junction's paving, in step with the dashes of the road itself: into <see cref="throughStrips"/>.</summary>
        static int ReadLineOn(CityMap.Edge e, int k, float lat, float s0, float s1, bool dots, Vector3 origin, int slot, float uR, float uL, float half)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(s1 - s0) / 0.25f)), laid = 0; rsPts.Clear(); rsNrm.Clear(); bool was = false;
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Lerp(s0, s1, i / (float)n); LineModel.LinesAt(e, s, mlAt); foreach (var l2 in mlAt) if (l2.k == k && Mathf.Abs(l2.lat - lat) < 0.5f) { lat = l2.lat; break; }
                bool on = i < n && (dots ? Mathf.Repeat(s, 3.6576f) < 0.9144f : Mathf.Repeat((e.vOff + e.vDir * s) / RoadVTile, 1f) < 0.25f);
                if (on || was) { var t = e.TangentAt(s); var nl = new Vector2(-t.y, t.x); rsPts.Add(e.PointAt(s) + nl * lat); rsNrm.Add(nl); }
                if (was && !on) { if (rsPts.Count > 1) { RsStrip(origin, slot, uR, uL, half, rsPts, rsNrm, false); laid++; } rsPts.Clear(); rsNrm.Clear(); }
                was = on;
            }
            return laid;
        }

        /// <summary>The photograph's arrows that stand past the end of their road's ribbon: on, along the lane, onto the junction's own paving.</summary>
        static void ReadArrowsAhead(CityMap map, Trims t)
        {
            ProfileLines(map, t);   // CityMeshes.ProfileLines.cs: the last word on the white lines of a street that has a profile
            if (rpAhead.Count == 0 || !FanArrowsOn) return; var tmp = new List<LineModel.LineAt>(16);
            foreach (var kv in rpAhead)
            {
                var q = kv.Key; float d = kv.Value; var e = map.edges[q.edge]; bool toB = d > 0f; int node = toB ? e.b : e.a; if (!Marks.TryGetValue(q.edge, out var ms) || !ms.Contains(q)) continue;
                float c = 0f; int n = 0; foreach (var pc in q.pieces) foreach (var v in pc) { c += v.x; n++; } c /= n; float s0 = q.s0 + d, s1 = q.s1 + d;
                bool lane = FaLane(e, 0.5f * (q.s0 + q.s1), c, tmp, out float was); if (!lane || !FaLane(e, s0, c, tmp, out float at0) || !FaLane(e, s1, c, tmp, out float at1) || Mathf.Abs(at0 - was) > 1.2f || Mathf.Abs(at1 - was) > 1.2f) was = at0 = at1 = 0f;
                var pcs = new List<Vector2[]>(q.pieces.Count); var bps = new float[q.bps.Length]; for (int i = 0; i < bps.Length; i++) bps[i] = q.bps[i] + d;
                foreach (var pc in q.pieces) { var o = new Vector2[pc.Length]; for (int i = 0; i < pc.Length; i++) { float s = pc[i].y + d; o[i] = new Vector2(pc[i].x + Mathf.Lerp(at0, at1, Mathf.InverseLerp(s0, s1, s)) - was, s); } pcs.Add(o); }
                var nw = new PaintMark { style = MkGlyph, edge = q.edge, s0 = s0, s1 = s1, pieces = pcs, bps = bps, side = q.side, what = q.what, hdg = q.hdg, zone = q.zone, k = q.k };
                ms.Remove(q); if (CpPatched(map, node) || PwStreet(q.edge) || (toB ? e.length - s1 : s0) >= t.TrimAt(e, node) + 0.05f) ms.Add(nw); else { if (!FanArrows.TryGetValue(node, out var l)) FanArrows[node] = l = new List<PaintMark>(4); l.Add(nw); }
            }
        }
    }
}

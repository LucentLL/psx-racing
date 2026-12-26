using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE TURN ARROWS FOLLOW THE STOP LINE ONTO THE JUNCTION'S OWN PAVING (LANES-144, 12-25; PSX_CITY_FANARROWS=0: as PC143)
    //  An arrow is paint of its road's ribbon, and the ribbon ends at the far end of the corner's curve. With the crosswalk at the corner (ONEMOUTH) the
    //  stop line of 152 approaches stands 4 to 10 m in on the junction's paving, and the first arrow stayed that much farther behind it. The first arrow of
    //  every lane moves in by what the line moved, along its lane; where it then lies on the junction's paving CitySignals.FanArrowPaint lays it there.
    //  PSX_CITY_FANARROWS=1.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool FanArrowsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FANARROWS") != "0";
        /// <summary>By the arm's node: the arrows that lie on the junction's own paving, wholly or in part.</summary>
        internal static readonly Dictionary<int, List<PaintMark>> FanArrows = new Dictionary<int, List<PaintMark>>(64);
        public static int FaMoved, FaOnFan, FaStay;
        const float FaLeastM = 1.5f, FaLaneM = 2.7f;

        internal static bool FaArrow(PaintMark m) => m.style == MkGlyph && m.pieces != null && m.pieces.Count > 0 && !m.yellow && m.what != null && m.what != "bay stop line" && (m.what.Contains("turn") || m.what == "bay" || m.what == "centre pocket" || m.what.Contains("lane-use"));

        /// <summary>The lane round a lateral at s: its middle; false where no line, or less than a lane, lies on a side of it.</summary>
        static bool FaLane(CityMap.Edge e, float s, float lat, List<LineModel.LineAt> tmp, out float mid)
        {
            LineModel.LinesAt(e, Mathf.Clamp(s, 0f, e.length), tmp); float lo = float.MinValue, hi = float.MaxValue; mid = lat;
            foreach (var l in tmp) { if (l.lat <= lat) lo = Mathf.Max(lo, l.lat); else hi = Mathf.Min(hi, l.lat); }
            LineModel.Extents(e, Mathf.Clamp(s, 0f, e.length), out float em, out float ep); lo = Mathf.Max(lo, -em); hi = Mathf.Min(hi, ep);
            if (hi - lo < FaLaneM || hi - lo > 6f) return false; mid = 0.5f * (lo + hi); return true;
        }

        /// <summary>After all marks are laid: the first arrow (and its word) of every lane of an approach whose stop line stands on the junction's paving.</summary>
        static void FanArrowMarks(CityMap map, Trims t)
        {
            FanArrows.Clear(); FaMoved = FaOnFan = FaStay = 0; if (!FanArrowsOn || !CrossPlanOn) return; var tmp = new List<LineModel.LineAt>(16);
            foreach (var j in CitySignals.All(map, t))
            {
                if (j.approaches == null) continue;
                foreach (var a in j.approaches)
                {
                    var e = map.edges[a.edge]; if (e.a == e.b || t.Internal(a.edge) || !Marks.TryGetValue(a.edge, out var ms)) continue; bool toB = e.b == a.node;
                    float m = t.TrimAt(e, a.node), bar = toB ? e.length - a.sStop : a.sStop, by = m + 0.6f - bar; if (by < FaLeastM) continue;   // (CrosswalkStopBack never answers less than 0.6 m from the mouth)
                    float D(PaintMark q) => toB ? e.length - q.s1 : q.s0;
                    var mine = new List<PaintMark>(6);
                    foreach (var q in ms)
                    {
                        if (!FaArrow(q) || D(q) > m + 20f || D(q) < bar) continue; float sm = 0.5f * (q.s0 + q.s1); var tg = e.TangentAt(sm); if (!toB) tg = -tg;
                        if (q.hdg >= 0f && Mathf.Abs(Mathf.DeltaAngle(Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f), q.hdg)) > 60f) continue; mine.Add(q);
                    }
                    mine.Sort((p, q) => D(p).CompareTo(D(q))); var lanes = new List<float>(4);
                    foreach (var q in mine)
                    {
                        float c = 0f; int n = 0; foreach (var pc in q.pieces) foreach (var v in pc) { c += v.x; n++; } c /= n; bool later = false; foreach (float x in lanes) if (Mathf.Abs(x - c) < 1.6f) later = true; if (later) continue; lanes.Add(c);
                        float d = toB ? by : -by, s0 = q.s0 + d, s1 = q.s1 + d;
                        // the lane at the old place and at both ends of the new one: the same lane, at full width, the glyph as far from its middle as before
                        if (!FaLane(e, 0.5f * (q.s0 + q.s1), c, tmp, out float was) || !FaLane(e, s0, c, tmp, out float at0) || !FaLane(e, s1, c, tmp, out float at1) || Mathf.Abs(at0 - was) > 1.2f || Mathf.Abs(at1 - was) > 1.2f || Mathf.Abs(at1 - at0) > 0.6f) { FaStay++; continue; }
                        var pcs = new List<Vector2[]>(q.pieces.Count); var bps = new float[q.bps.Length]; for (int i = 0; i < bps.Length; i++) bps[i] = q.bps[i] + d;
                        foreach (var pc in q.pieces) { var o = new Vector2[pc.Length]; for (int i = 0; i < pc.Length; i++) { float s = pc[i].y + d; o[i] = new Vector2(pc[i].x + Mathf.Lerp(at0, at1, Mathf.InverseLerp(s0, s1, s)) - was, s); } pcs.Add(o); }
                        var nw = new PaintMark { style = MkGlyph, edge = q.edge, s0 = s0, s1 = s1, pieces = pcs, bps = bps, side = q.side, what = q.what, hdg = q.hdg, zone = q.zone, k = q.k };
                        ms.Remove(q); FaMoved++;
                        if (CpPatched(map, a.node) || D(nw) >= m + 0.05f) ms.Add(nw);   // (a surveyed junction paints its arms' marks on its own surface)
                        else { if (!FanArrows.TryGetValue(a.node, out var l)) FanArrows[a.node] = l = new List<PaintMark>(4); l.Add(nw); FaOnFan++; }
                    }
                }
            }
            Debug.Log($"[FanArrows] {FaMoved} arrows moved in with their stop line, {FaOnFan} of them onto the junction's own paving; {FaStay} stay (no full lane there)");
        }
    }

    public static partial class CitySignals
    {
        static readonly List<Vector2> faP = new List<Vector2>(16), faQ = new List<Vector2>(16);
        /// <summary>The part of a convex piece between two places along the road.</summary>
        static void FaBand(List<Vector2> p, float s0, float s1, List<Vector2> into)
        {
            var b = new List<Vector2>(p.Count + 4); into.Clear();
            for (int i = 0; i < p.Count; i++) { var u = p[i]; var v = p[(i + 1) % p.Count]; bool a = u.y >= s0, c = v.y >= s0; if (a) b.Add(u); if (a != c) b.Add(Vector2.Lerp(u, v, (s0 - u.y) / (v.y - u.y))); }
            for (int i = 0; i < b.Count; i++) { var u = b[i]; var v = b[(i + 1) % b.Count]; bool a = u.y <= s1, c = v.y <= s1; if (a) into.Add(u); if (a != c) into.Add(Vector2.Lerp(u, v, (s1 - u.y) / (v.y - u.y))); }
        }
        /// <summary>The arrows and words of CityMeshes.FanArrows, on the drawn pavement, a meter of road at a time.</summary>
        static void FanArrowPaint(CityMap map, CityMeshes.Trims trims, Junction j)
        {
            if (!CityMeshes.FanArrowsOn || j.nodes == null) return;
            foreach (int n in j.nodes)
            {
                if (!CityMeshes.FanArrows.TryGetValue(n, out var L)) continue;
                foreach (var m in L)
                {
                    var e = map.edges[m.edge]; bool atA = e.a == n; float mouth = trims.TrimAt(e, n);
                    Vector3 V(Vector2 q)
                    {
                        float s = Mathf.Clamp(q.y, 0f, e.length); var t = e.TangentAt(s); var p = e.PointAt(s) + new Vector2(-t.y, t.x) * q.x; float d = atA ? s : e.length - s, y;
                        if (d >= mouth) { y = CityMeshes.OutlineHeight(map, trims, e.index, p.x, p.y); if (float.IsNaN(y)) y = e.YAt(s); }
                        else if (!CityMeshes.MpFanY(map, trims, n, p, out y) && !CityMeshes.CpPavedAt(map, trims, j.nodes, e.index, p, out y)) y = e.YAt(s);
                        return new Vector3(p.x, y + 0.03f, p.y);
                    }
                    foreach (var pc in m.pieces)
                    {
                        faP.Clear(); faP.AddRange(pc); float lo = float.MaxValue, hi = float.MinValue; foreach (var v in pc) { lo = Mathf.Min(lo, v.y); hi = Mathf.Max(hi, v.y); } int k = Mathf.Max(1, Mathf.CeilToInt(hi - lo));
                        for (int i = 0; i < k; i++)
                        {
                            FaBand(faP, Mathf.Lerp(lo, hi, (float)i / k), Mathf.Lerp(lo, hi, (i + 1f) / k), faQ); if (faQ.Count < 3) continue; int i0 = vs.Count;
                            foreach (var q in faQ) { vs.Add(V(q)); ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero); uvs.Add(q); }
                            float turn = 0f; for (int q = 1; q + 1 < faQ.Count; q++) turn += Vector3.Cross(vs[i0 + q] - vs[i0], vs[i0 + q + 1] - vs[i0]).y; bool up = turn > 0f;
                            for (int q = 1; q + 1 < faQ.Count; q++) { tris.Add(i0); tris.Add(i0 + (up ? q : q + 1)); tris.Add(i0 + (up ? q + 1 : q)); }
                        }
                    }
                }
            }
        }
    }
}

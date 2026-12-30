using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE LINES RUN SMOOTH, ISLAND AND CURB MAY WOBBLE (MEDIANS 145, 12-29). TIGHTLANES shares the width between the two edges station by station: every step of an island's edge and every bow of a curb
    /// showed in the lane lines (Albemarle Road: 156 swerves of more than 14 in within 200 ft against 7 before). Where the lane plan says how wide a lane is (rows of kind 31: a place along the piece, and
    /// the lane's width there), the lanes stand about the plan's own middle with that width, and what is left beside them is shoulder. The pavement ends at the surveyed edges, never inside the lanes.
    /// THE TWO DIRECTIONS STAND APART (rows of kind 32: a place along the piece, metres between the two yellow lines there). An undivided piece had its double yellow line in one place: at every median's start the lanes
    /// of both directions ran together to one point and out again, and a narrow median on an undivided piece lay on the lanes (Eastway Drive: 15 median starts, three medians). The yellow lines and the lanes
    /// outside them move apart by half of it each.
    /// THE YELLOW LINE STANDS WHERE THE PHOTOGRAPH HAS IT (rows of kind 34: a place along the piece, and there the line's place in metres left of the piece's own line; side 0 the double line or the one of a divided
    /// piece, 1 the left, 2 the right line of an undivided one; 99: where the lanes put it). The lines went along at the lanes' edges: wherever a turn lane opened or a median ended the yellow swung 5 to 9 ft aside and back
    /// (Eastway Drive: eight places), the real one runs straight on and the room beside it is empty pavement.
    /// No such rows in the plan: nothing here runs.
    /// </summary>
    public static partial class LineModel
    {
        static readonly Dictionary<int, List<Vector2>> lrRows = new Dictionary<int, List<Vector2>>();   // edge: (place, metres a lane)
        static readonly Dictionary<int, List<Vector2>> lrGaps = new Dictionary<int, List<Vector2>>();   // edge: (place, metres between the directions)
        public static int LrCount, LrGapCount;
        static readonly Dictionary<int, List<Vector2>> lrYellow = new Dictionary<int, List<Vector2>>();   // edge * 3 + side: (place, metres left of the piece's line)
        internal static void LaneYellowAdd(int e, int side, float s, float lat) { int key = e * 3 + Mathf.Clamp(side, 0, 2); if (!lrYellow.TryGetValue(key, out var l)) lrYellow[key] = l = new List<Vector2>(16); l.Add(new Vector2(s, lat)); }
        internal static void LaneRoomClear() { lrRows.Clear(); lrGaps.Clear(); lrYellow.Clear(); LrCount = LrGapCount = LrYellowCount = 0; }
        public static int LrYellowCount;
        /// <summary>(MEDIANS 145) The pieces whose yellow line has places of its own, in order, and those places of one line, in order of s (null: none).</summary>
        internal static List<int> LaneYellowEdges() { var l = new List<int>(); foreach (int k in lrYellow.Keys) if (!l.Contains(k / 3)) l.Add(k / 3); l.Sort(); return l; }
        internal static List<Vector2> LaneYellowRows(int e, int side) { if (!lrYellow.TryGetValue(e * 3 + side, out var l) || !l.Exists(v => v.y < 98.5f)) return null; l.Sort((a, b) => a.x.CompareTo(b.x)); return l; }
        internal static void LaneGapAdd(int e, float s, float gap) { if (!lrGaps.TryGetValue(e, out var l)) lrGaps[e] = l = new List<Vector2>(8); l.Add(new Vector2(s, Mathf.Clamp(gap, 0f, 12f))); }
        /// <summary>The value of a row list at s, straight between the rows.</summary>
        static float LrRow(List<Vector2> r, float s) { int n = r.Count; if (n == 1 || s <= r[0].x) return r[0].y; for (int k = 1; k < n; k++) if (s <= r[k].x) return Mathf.Lerp(r[k - 1].y, r[k].y, Mathf.InverseLerp(r[k - 1].x, r[k].x, s)); return r[n - 1].y; }
        internal static void LaneRoomAdd(int e, float s, float width) { if (!lrRows.TryGetValue(e, out var l)) lrRows[e] = l = new List<Vector2>(8); l.Add(new Vector2(s, Mathf.Clamp(width, 2.7f, RoadProfiles.LaneM))); }

        static bool LrBuild(CityMap.Edge e, Dictionary<int, TlSqz> into)
        {
            if (!lrRows.TryGetValue(e.index, out var rows) || rows.Count == 0) return false; rows.Sort((a, b) => a.x.CompareTo(b.x));
            int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); var z = new TlSqz { p = new float[m + 1], m = new float[m + 1], g = new float[m + 1], at = new float[m + 1] }; int k = 0; float last = 0f;
            for (int i = 0; i <= m; i++)
            {
                float s = e.length * i / m; while (k < rows.Count - 1 && rows[k + 1].x < s) k++;
                float w = rows.Count == 1 || s <= rows[0].x ? rows[0].y : k >= rows.Count - 1 ? rows[rows.Count - 1].y : Mathf.Lerp(rows[k].y, rows[k + 1].y, Mathf.InverseLerp(rows[k].x, rows[k + 1].x, s));
                float mid = CityMeshes.PlanMiddle(e.index, s, e.length); if (float.IsNaN(mid)) mid = last; last = mid; z.g[i] = w / RoadProfiles.LaneM; z.at[i] = mid;
                Ext0(e, s, true, out float eM, out float eP, true, true); float give = 1f - z.g[i]; z.p[i] = Mathf.Max(0f, (eP - mid) * give); z.m[i] = Mathf.Max(0f, (eM + mid) * give);
            }
            if (!e.oneway && lrGaps.TryGetValue(e.index, out var gaps) && gaps.Count > 0)
            {
                gaps.Sort((a, b) => a.x.CompareTo(b.x)); int nF = e.lsNF, nB = e.lsNB; if (!e.hasLset) RoadProfiles.DefaultSplit(RoadProfiles.All[Mathf.Clamp(e.profile, 0, RoadProfiles.Count - 1)], out nF, out nB, out _);
                z.yc = 0.5f * (nF - nB) * RoadProfiles.LaneM; z.gap = new float[m + 1]; for (int i = 0; i <= m; i++) { z.gap[i] = LrRow(gaps, e.length * i / m); z.p[i] -= 0.5f * z.gap[i]; z.m[i] -= 0.5f * z.gap[i]; } LrGapCount++;
            }
            for (int side = 0; side < 3; side++)
            {
                if (!lrYellow.TryGetValue(e.index * 3 + side, out var ys) || ys.Count == 0) continue; ys.Sort((a, b) => a.x.CompareTo(b.x)); var known = ys.FindAll(v => v.y < 90f); if (known.Count == 0) continue;
                if (z.yl == null) { z.yl = new float[3][]; z.yw = new float[3][]; } var at = z.yl[side] = new float[m + 1]; var w = z.yw[side] = new float[m + 1]; var on = ys.ConvertAll(v => new Vector2(v.x, v.y < 90f ? 1f : 0f));
                for (int i = 0; i <= m; i++) { float s = e.length * i / m; at[i] = LrRow(known, s); w[i] = LrRow(on, s); } LrYellowCount++;
            }
            into[e.index] = z; LrCount++; return true;
        }
        /// <summary>The plan gives this road's lanes a width of their own: that width at s.</summary>
        internal static bool LrWidth(CityMap.Edge e, float s, out float w) { w = RoadProfiles.LaneM; if (tlSq == null || !tlSq.TryGetValue(e.index, out var q) || q.g == null) return false; w *= StLerp(e, q.g, s); return true; }
        // ---- A LANE THAT GOES ON STAYS WHERE THE PLAN HAS IT (MEDIANS 145, 12-29 evening) ----
        // Where the number of lanes changes at a joint the wide piece is eased to the narrow one: from the two sets alone, so with a middle or left-turn lane that ends there every lane beside it went over by a whole lane within
        // the last 100 ft (Eastway Drive: six joints), although the plan has the lanes on both sides at one place, the median or the hatching beginning where the turn lane was. Both pieces have rows of kind 31: the plan decides.
        public static int LrHeld, LrCoins; static readonly System.Text.StringBuilder lrTell = new System.Text.StringBuilder();
        internal static bool LrHas(CityMap.Edge e) => lrRows.Count > 0 && lrRows.ContainsKey(e.index);
        const float LrYellowStepM = 1.2f; static readonly List<LineAt> lrTmp = new List<LineAt>(16);
        /// <summary>(MEDIANS, 12-29) Where a road parts at a crossing, the left-turn lane before the crossing faces the one behind it, and the yellow line steps aside by a lane's width. The curve that joins the yellow
        /// lines (CityMeshes.YcNode) ran from the one place to the other through 40 m of the turn lane (Eastway Drive, n of e7540: the arrow stood on the double yellow). With all lanes from the photograph every line
        /// stands where its lanes end; over a step like that nothing is joined.</summary>
        internal static bool LrYellowSteps(CityMap map, int n, CityMap.Edge T, CityMap.Edge L, CityMap.Edge H)
        {
            if (!LrHas(T) || !LrHas(L) || !LrHas(H)) return false; var ys = new List<Vector2>(4);
            void At(CityMap.Edge e, float d, List<Vector2> to) { float s = e.a == n ? d : e.length - d; LinesAt(e, s, lrTmp); var k = LayoutOf(e).kind; var u = e.TangentAt(s); foreach (var l in lrTmp) if (l.k < k.Length && (e.oneway ? k[l.k] == KEdgeP : k[l.k] == KYellow)) to.Add(e.PointAt(s) + new Vector2(-u.y, u.x) * l.lat); }
            At(T, 0.1f, ys); if (ys.Count == 0) return false;
            foreach (var h in new[] { L, H }) { var q = new List<Vector2>(2); At(h, 0.25f, q); foreach (var p in q) { float near = float.MaxValue; foreach (var y in ys) near = Mathf.Min(near, (y - p).magnitude); if (near > LrYellowStepM) return true; } }
            return false;
        }
        /// <summary>The two sides of e's whole set of lanes at a node, as the plan's rows place them, in e's own frame.</summary>
        static bool LrSet(CityMap.Edge e, int node, out float lo, out float hi)
        {
            lo = hi = 0f; if (!lrRows.TryGetValue(e.index, out var r) || r.Count == 0) return false; float s = e.a == node ? 0f : e.length, mid = CityMeshes.PlanMiddle(e.index, s, e.length); if (float.IsNaN(mid)) return false;
            var pr = RoadProfiles.All[Mathf.Clamp(e.profile, 0, RoadProfiles.Count - 1)]; int n;
            if (e.oneway) n = pr.lanes; else { int nF, nB, c; if (e.hasLset) { nF = e.lsNF; nB = e.lsNB; c = e.lsCentre; } else RoadProfiles.DefaultSplit(pr, out nF, out nB, out c); n = nF + nB + (c >= 2 || e.lsHatch ? 1 : 0); }
            r.Sort((x, y) => x.x.CompareTo(y.x)); float half = 0.5f * n * LrRow(r, s); if (!e.oneway && lrGaps.TryGetValue(e.index, out var g) && g.Count > 0) { g.Sort((x, y) => x.x.CompareTo(y.x)); half += 0.5f * LrRow(g, s); }
            lo = mid - half; hi = mid + half; return true;
        }
        /// <summary>True: no ease here, the outer lanes on its moving side run straight on. coin: the lines that go on stay, only the one of the lane that opens or ends moves.</summary>
        static bool LrJoint(CityMap.Edge w, int node, int side, float dw, CityMap.Edge nar, ref bool coin)
        {
            if (lrRows.Count == 0 || w.oneway || nar == null || nar == w || !LrSet(w, node, out float lo, out float hi) || !LrSet(nar, node, out float nlo, out float nhi)) return false;
            if ((w.a == node) == (nar.a == node)) { float x = nlo; nlo = -nhi; nhi = -x; }      // the two run toward each other: its frame turned round
            float move = side > 0 ? hi - nhi : nlo - lo, still = side > 0 ? nlo - lo : hi - nhi; bool held = Mathf.Abs(move) < 1.2f && dw > 1.5f, stay = !held && !coin && Mathf.Abs(still) < 1.2f;
            if (held) LrHeld++; else if (stay) { LrCoins++; coin = true; }
            lrTell.Append(" n").Append(node).Append(':').Append(w.index).Append('>').Append(nar.index).Append(side > 0 ? " left " : " right ").Append(dw.ToString("0.0")).Append(" plan ").Append(move.ToString("0.0")).Append('/').Append(still.ToString("0.0")).Append(held ? " stays" : stay ? " lines stay" : " eased").Append(';');
            return held;
        }
        internal static void LrJointLog() { if (lrTell.Length == 0) return; Debug.Log($"[LineModel] own lane widths at joints: {LrHeld} run straight on, {LrCoins} lines stay;" + lrTell); lrTell.Clear(); LrHeld = LrCoins = 0; }
        static float LrLat(CityMap.Edge e, TlSqz q, float s, float lat) 
        {
            float c = StLerp(e, q.at, s), g = StLerp(e, q.g, s), r = c + (lat - c) * g; if (q.gap == null) return r;
            float half = 0.5f * StLerp(e, q.gap, s), d = r - (c + q.yc * g); return half < 0.01f || Mathf.Abs(d) < 0.01f ? r : d > 0f ? r + half : r - half;
        }
        static void LrLines(CityMap.Edge e, TlSqz q, float s, List<LineAt> l)
        {
            if (l == null) return; if (q.yl == null) { for (int i = 0; i < l.Count; i++) { var x = l[i]; x.lat = LrLat(e, q, s, x.lat); l[i] = x; } return; }
            var kind = LayoutOf(e).kind; float c = StLerp(e, q.at, s), g = StLerp(e, q.g, s), mid = c + q.yc * g, below = float.MinValue, above = float.MaxValue;
            for (int i = 0; i < l.Count; i++)
            {
                var x = l[i]; float apart = c + (x.lat - c) * g - mid; x.lat = LrLat(e, q, s, x.lat); bool yel = LrYellowLine(e, kind, x.k); if (!yel) { if (e.oneway || apart < 0f) below = Mathf.Max(below, x.lat); else above = Mathf.Min(above, x.lat); }
                if (yel) { int side = e.oneway || q.yl[apart > 0f ? 1 : 2] == null || StLerp(e, q.yw[apart > 0f ? 1 : 2], s) <= 0f ? 0 : apart > 0f ? 1 : 2; if (q.yl[side] != null) x.lat = Mathf.Lerp(x.lat, StLerp(e, q.yl[side], s) + (side == 0 && !e.oneway ? apart : 0f), StLerp(e, q.yw[side], s)); }
                l[i] = x;
            }
            for (int i = 0; i < l.Count; i++) if (LrYellowLine(e, kind, l[i].k)) { var x = l[i]; if (x.lat < below + 0.25f) x.lat = below + 0.25f; if (x.lat > above - 0.25f) x.lat = above - 0.25f; l[i] = x; }   // never past the next white line
        }
        static bool LrYellowTurns(TlSqz q, float s, System.Func<float[], float, bool> turns) { if (q.yl != null) for (int k = 0; k < 3; k++) if (q.yl[k] != null && (turns(q.yl[k], s) || turns(q.yw[k], s))) return true; return false; }
        static bool LrYellowLine(CityMap.Edge e, byte[] kind, int k) => k >= 0 && k < kind.Length && (e.oneway ? kind[k] == KEdgeP : kind[k] == KYellow || kind[k] == KYellowDash);
        /// <summary>The pavement gives what the lanes give, but never past the surveyed edge.</summary>
        static void LrExt(CityMap.Edge e, TlSqz q, float s, ref float eMinus, ref float ePlus)
        {
            float tp = e.plan == null ? float.NaN : EdgeAt(e.plan.tp, s, e.length), tm = e.plan == null ? float.NaN : EdgeAt(e.plan.tm, s, e.length), p = ePlus - StLerp(e, q.p, s), m = eMinus - StLerp(e, q.m, s);
            ePlus = float.IsNaN(tp) ? p : Mathf.Max(p, Mathf.Min(ePlus, tp)); eMinus = float.IsNaN(tm) ? m : Mathf.Max(m, Mathf.Min(eMinus, tm));
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE CARS KEEP TO THE PAINTED LANES (LANES, 12-25)
    //
    //  A car's lane was an even share of the road's full width, cut off at the
    //  edge that moves in. The paint does more: where a road narrows or opens
    //  along the way its yellow line and its lane lines go over to the next
    //  piece's. With the lanes read from the photographs 346 pieces of road
    //  have other lanes, some of them changing along the way (Quail Hollow
    //  Road, Idlewild Road, Rocky River Road), and there cars drove astride a
    //  line.
    //
    //  Here a lane lies between two lines of the painted layout, wherever they
    //  are at that point. A line that is not painted there (its lane is opening
    //  or has ended) keeps its own place and is held between its neighbours, so
    //  the lane it bounds narrows to nothing and the others hold. Only pieces
    //  where the even lanes come nearer than 1.2 m to a painted line; all other
    //  roads are driven as before.
    // ======================================================================
    public partial class CityTraffic
    {
        const float ClStep = 3f, ClNear = 1.2f;
        float[][] clTab; byte[] clState;   // 0 not asked yet, 1 even lanes, 2 between the lines, 3 on the photo's lanes
        static readonly List<LineModel.LineAt> clVis = new List<LineModel.LineAt>(12), clHid = new List<LineModel.LineAt>(8);
        static readonly List<int> clF = new List<int>(8), clB = new List<int>(8);

        /// <summary>The two lines a lane lies between. False: this piece keeps the even lanes.</summary>
        bool LineLane(CityMap.Edge e, int dir, int lane, float s, out float bl, out float br)
        {
            bl = br = 0f; int i = e.index; bool eased = (e.lmEase != null && e.lmEase.Length > 0) || LineModel.LrWidth(e, 0f, out _) || LineModel.PlHas(e); if (!eased && !CityMeshes.PaintPlanOn) return false;
            if (clState == null || clState.Length != map.edges.Length) { clState = new byte[map.edges.Length]; clTab = new float[map.edges.Length][]; }
            if (clState[i] == 0) { clTab[i] = eased ? LineTable(e) : null; var photo = CityMeshes.PaintPlanOn && CityMeshes.PpRoad(e) ? PhotoTable(e, clTab[i]) : null; if (photo != null) clTab[i] = photo; clState[i] = (byte)(photo != null ? 3 : clTab[i] == null ? 1 : 2); }
            if (clState[i] == 1) return false;
            int nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i], n = dir > 0 ? nF : nB; if (n < 1) return false; lane = Mathf.Clamp(lane, 0, n - 1);
            if (clState[i] == 3)
            {
                var R = clTab[i]; int w = 2 * (nF + nB), k = R.Length / w, o = (dir > 0 ? 0 : 2 * nF) + 2 * lane; float y = Mathf.Clamp(s / e.length, 0f, 1f) * (k - 1); int g = Mathf.Min((int)y, k - 2); y -= g;
                bl = Mathf.Lerp(R[g * w + o], R[(g + 1) * w + o], y); br = Mathf.Lerp(R[g * w + o + 1], R[(g + 1) * w + o + 1], y); return true;
            }
            LineAcross(clTab[i], nF, nB, dir, lane, s / e.length, out bl, out br);
            return true;
        }

        /// <summary>(PAINTPLAN) Does the car's middle run on a lane traced on the photo at this place?</summary>
        bool PhotoHere(CityMap.Edge e, float s, float lat) => clState != null && e.index < clState.Length && clState[e.index] == 3 && CityMeshes.PpZoneAt(PlanPoint(e, s, lat, out _));

        /// <summary>The car keeps to the pavement of its road; on a traced lane it runs where the photo's lane runs: a link's own pavement ends
        /// where it lies on the wider road's, and the car was pressed off its lane there.</summary>
        float Held(CityMap.Edge e, float s, float lat, float halfW)
        {
            LineModel.Extents(e, s, out float pM, out float pP); float lo = -pM + halfW + 0.05f, hi = pP - halfW - 0.05f;
            return hi <= lo || (lat >= lo && lat <= hi) || PhotoHere(e, s, lat) ? lat : Mathf.Clamp(lat, lo, hi);
        }

        /// <summary>The way a car on this lane heads: the road's, and on a traced lane the lane's own (it leaves the map line at an angle).</summary>
        Vector2 LaneTan(CityMap.Edge e, int dir, int lane, float s)
        {
            Vector2 t = TravelTan(e, dir, s); if (!PhotoHere(e, Mathf.Clamp(s, 0f, e.length), LaneLat(e, dir, lane, s))) return t;
            Vector2 d = LanePos(e, dir, lane, Mathf.Min(e.length, s + 1f)) - LanePos(e, dir, lane, Mathf.Max(0f, s - 1f)); d *= dir;
            return d.sqrMagnitude > 0.04f && Vector2.Dot(d.normalized, t) > 0.5f ? d.normalized : t;
        }

        /// <summary>A way that turns the car round in a place whose lanes are the photo's: straight back, onto the other half of
        /// the same street, or out of a left-turn lane onto the other side of its own road. There is no room for it between the nose of a median and the far curb, and no car takes it while another way goes on.</summary>
        static bool TurnsRound(CityMap.Edge e, int dir, CityMap.Edge o, Vector2 tIn, Vector2 tOut, Vector2 node)
        {
            if (!CityMeshes.PaintPlanOn || !CityMeshes.PpZoneAt(node)) return false; float a = Vector2.Angle(tIn, tOut);
            return a > 150f || (a > 110f && !string.IsNullOrEmpty(e.name) && e.name == o.name) || (e.link && a > 90f && Vector2.Angle(TravelTan(e, dir, dir > 0 ? 0f : e.length), tOut) > 150f);
        }

        static HashSet<(int, int, int)> noTurn;
        /// <summary>A turn the photo has no room for: the way from the one street into the other runs over a raised island (tools/city/noturn.py finds them on the traced places: node, from, to).</summary>
        static bool NoTurn(int node, int from, int to)
        {
            if (!CityMeshes.PaintPlanOn) return false;
            if (noTurn == null)
            {
                noTurn = new HashSet<(int, int, int)>(); var ta = Resources.Load<TextAsset>("charlotte_noturn");
                if (ta != null && ta.bytes.Length >= 12) { var b = ta.bytes; int n = System.BitConverter.ToInt32(b, 8); for (int i = 0; i < n && 24 + 12 * i <= b.Length; i++) noTurn.Add((System.BitConverter.ToInt32(b, 12 + 12 * i), System.BitConverter.ToInt32(b, 16 + 12 * i), System.BitConverter.ToInt32(b, 20 + 12 * i))); }
            }
            return noTurn.Contains((node, from, to));
        }

        /// <summary>A wide right turn (over 12 m radius) in a place whose lanes are the photo's holds out toward the corner of its two lanes: the plain
        /// arc begins and ends where the lanes leave the junction and ran 0.35 m from the curb out of Medical Plaza Drive.</summary>
        void WideRight(ref Leg T, Vector2 t0, Vector2 t3)
        {
            float g = Vector2.SignedAngle(t0, t3); if (T.kind == 2 || g > -35f || !CityMeshes.PpZoneAt(map.nodes[T.node])) return;
            if (Vector2.Distance(T.p0, T.p3) < 24f * Mathf.Sin(-g * 0.5f * Mathf.Deg2Rad)) return;
            T.p1 = T.p0 + (T.p1 - T.p0) * 1.3f; T.p2 = T.p3 + (T.p2 - T.p3) * 1.3f; T.len = BezLen(T);
        }

        /// <summary>A turn beside a curb read off the photo (a corner or an island): where the plain arc brings the car's middle nearer than 1.5 m to
        /// it, the car holds its lane longer at both ends and turns tighter, as far as that helps (Tryon and Trade, 12-28: 7 m along the corner).</summary>
        void OffCurb(ref Leg T, Vector2 t0, Vector2 t3)
        {
            if (T.kind == 2 || Vector2.Angle(t0, t3) < 35f || !CityMeshes.PpZoneAt(map.nodes[T.node])) return;
            var key = (T.node, T.edge * 16 + T.laneIn, T.edge2 * 16 + T.laneOut); Vector2 a = T.p1 - T.p0, b = T.p2 - T.p3;
            if (!ocF.TryGetValue(key, out float f))
            {
                f = 1f;
                if (CityMeshes.PpCurbsNear(map.nodes[T.node], 45f, ocSegs))
                {
                    // up to where the two lanes' own lines meet
                    float x = t0.x * t3.y - t0.y * t3.x, top = 1.9f; if (Mathf.Abs(x) > 0.1f) { Vector2 d = T.p3 - T.p0; float u = (d.x * t3.y - d.y * t3.x) / x, v = (d.x * t0.y - d.y * t0.x) / x; if (u > 0f && v < 0f) top = Mathf.Min(top, Mathf.Min(u / Mathf.Max(0.1f, a.magnitude), -v / Mathf.Max(0.1f, b.magnitude))); }
                    float best = -1f; for (float g = 1f; g <= Mathf.Max(1f, top) + 0.001f; g += 0.1f)
                    {
                        T.p1 = T.p0 + a * g; T.p2 = T.p3 + b * g; float m = float.MaxValue;
                        for (int k = 1; k < 24; k++) { Vector2 p = Bez(T, k / 24f, out _); for (int c = 0; c < ocSegs.Count; c += 2) m = Mathf.Min(m, OcGap(p, ocSegs[c], ocSegs[c + 1])); }
                        if (m > best + 0.03f) { best = m; f = g; } if (m >= 1.5f) break;
                    }
                }
                ocF[key] = f;
            }
            T.p1 = T.p0 + a * f; T.p2 = T.p3 + b * f; T.len = BezLen(T);
        }
        readonly Dictionary<(int, int, int), float> ocF = new Dictionary<(int, int, int), float>(); static readonly List<Vector2> ocSegs = new List<Vector2>(128);
        static float OcGap(Vector2 p, Vector2 a, Vector2 b) { Vector2 d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude)); return (p - a - t * d).magnitude; }

        /// <summary>(PAINTPLAN) Per station the two sides of every lane, those of a->b first, both from the curb in, on the traced lanes of the
        /// photo (CityMeshes.PaintPlan.cs). base: this road's table of lines, null for the even lanes. Null: no traced lane on this road.</summary>
        float[] PhotoTable(CityMap.Edge e, float[] T)
        {
            int i = e.index, nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i]; if (e.length < 1f || nF + nB < 1) return null;
            int m = Mathf.Max(2, Mathf.CeilToInt(e.length / ClStep) + 1), row = 2 * (nF + nB); var R = new float[m * row]; bool any = false;
            for (int dir = 1; dir >= -1; dir -= 2)
            {
                int n = dir > 0 ? nF : nB, o = dir > 0 ? 0 : 2 * nF; if (n < 1) continue; var mid = new float[m * n]; var half = new float[m * n];
                for (int q = 0; q < m; q++) for (int j = 0; j < n; j++)
                    {
                        float s = e.length * q / (m - 1), l, r; if (T == null) LaneBoundsEven(e, dir, j, s, out l, out r); else LineAcross(T, nF, nB, dir, j, s / e.length, out l, out r);
                        R[q * row + o + 2 * j] = l; R[q * row + o + 2 * j + 1] = r; mid[q * n + j] = 0.5f * (l + r);
                    }
                if (!CityMeshes.PpLaneMiddles(e, mid, half, m, n, dir)) continue; any = true;
                for (int q = 0; q < m; q++) for (int j = 0; j < n; j++) { float c = 0.5f * (R[q * row + o + 2 * j] + R[q * row + o + 2 * j + 1]); if (Mathf.Abs(mid[q * n + j] - c) < 0.01f && !CityMeshes.PpZoneAt(e.PointAt(e.length * q / (m - 1)))) continue; R[q * row + o + 2 * j] = mid[q * n + j] + half[q * n + j]; R[q * row + o + 2 * j + 1] = mid[q * n + j] - half[q * n + j]; }
            }
            return any ? R : null;
        }

        /// <summary>The two lines beside a lane out of a table of lines (LineTable), x 0..1 along the road.</summary>
        static void LineAcross(float[] T, int nF, int nB, int dir, int lane, float x, out float bl, out float br)
        {
            int row = nF + 1 + (nB > 0 ? nB + 1 : 0), m = T.Length / row; x = Mathf.Clamp01(x) * (m - 1); int q = Mathf.Min((int)x, m - 2); float f = x - q; int c = dir > 0 ? lane : nF + 1 + lane;
            float a = Mathf.Lerp(T[q * row + c], T[(q + 1) * row + c], f), b = Mathf.Lerp(T[q * row + c + 1], T[(q + 1) * row + c + 1], f);
            if (dir > 0) { br = a; bl = b; } else { bl = a; br = b; }
        }

        /// <summary>Per station the lines that bound the lanes: those of a-&gt;b from the right-hand edge in, then those of b-&gt;a from the left-hand edge in.</summary>
        float[] LineTable(CityMap.Edge e)
        {
            int i = e.index, nF = lanesF[i], nB = e.oneway ? 0 : lanesB[i]; if (e.length < 1f) return null; var lay = LineModel.LayoutOf(e); int n = lay.m.Length; clF.Clear(); clB.Clear();
            bool Yellow(int k) => lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash;
            for (int k = n - 1; k >= 0; k--) { byte d = lay.kind[k]; if (clF.Count == 0 ? d == LineModel.KEdgeM : d == LineModel.KWhiteDash) clF.Add(k); else if (clF.Count > 0 && (Yellow(k) || d == LineModel.KEdgeP)) { clF.Add(k); break; } }
            if (nB > 0) for (int k = 0; k < n; k++) { byte d = lay.kind[k]; if (clB.Count == 0 ? d == LineModel.KEdgeP : d == LineModel.KWhiteDash) clB.Add(k); else if (clB.Count > 0 && (Yellow(k) || d == LineModel.KEdgeM)) { clB.Add(k); break; } }
            if (clF.Count != nF + 1 || (nB > 0 && clB.Count != nB + 1)) return null;
            int row = nF + 1 + (nB > 0 ? nB + 1 : 0), m = Mathf.Max(2, Mathf.CeilToInt(e.length / ClStep) + 1); var T = new float[m * row]; bool own = LineModel.LrWidth(e, 0f, out _) || LineModel.PlHas(e), need = own, pl = LineModel.PlHas(e);
            for (int q = 0; q < m; q++)
            {
                float s = e.length * q / (m - 1); LineModel.LinesAt(e, s, clVis, clHid); LineModel.ExtentsBefore(e, s, out float eM, out float eP);
                float At(int k) { foreach (var l in clVis) if (l.k == k) return l.lat; foreach (var l in clHid) if (l.k == k) return l.lat; return float.NaN; }
                bool Side(List<int> L, int o, float sg, float edge)
                {   // sg +1: laterals rise from the first line to the last
                    int c = L.Count - 1; float p0 = At(L[0]), pn = At(L[c]); if (float.IsNaN(p0)) p0 = edge; if (float.IsNaN(pn)) return false; float lw = 99f; if (own && LineModel.LrWidth(e, s, out lw)) { float p1 = c > 1 ? At(L[1]) : pn; if (!float.IsNaN(p1)) p0 = sg > 0f ? Mathf.Max(p0, p1 - lw) : Mathf.Min(p0, p1 + lw); } if (pl) lw = 99f;   /* (LANES 145) a street with a profile: the lines as they are. Counted lane by lane from the curb, a wide right lane or a strip beside it (bicycle lane, island) pushed every lane further in up to 5 ft to the right of its own */   /* (MEDIANS 145) the plan's own lane width: the outer lane is as wide as the others, what lies beyond is shoulder */ if ((pn - p0) * sg < 0f) pn = p0; float was = p0; T[q * row + o] = p0; T[q * row + o + c] = pn;
                    for (int j = 1; j < c; j++) { float p = At(L[j]); if (float.IsNaN(p)) return false; p = sg > 0f ? Mathf.Clamp(p, was, Mathf.Min(pn, was + lw)) : Mathf.Clamp(p, Mathf.Max(pn, was - lw), was); T[q * row + o + j] = was = p; }
                    if (own) T[q * row + o + c] = sg > 0f ? Mathf.Min(pn, was + lw) : Mathf.Max(pn, was - lw);   // (a lane beside a bay that is not open yet does not lean into the bay's room)
                    return true;
                }
                if (!Side(clF, 0, 1f, -(eM - e.shr)) || (nB > 0 && !Side(clB, nF + 1, -1f, eP - e.shl))) return null;
                for (int d = 1; d >= -1 && !need; d -= 2) for (int j = 0, c = d > 0 ? nF : nB; j < c && !need; j++)
                    { float at = LaneBoundsEven(e, d, j, s, out float l9, out float r9); if (l9 - r9 < 2.4f) continue; foreach (var l in clVis) if (Mathf.Abs(l.lat - at) < ClNear) { need = true; break; } }
            }
            return need ? T : null;
        }
    }
}

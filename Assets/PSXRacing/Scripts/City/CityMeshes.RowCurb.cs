using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  NO SIDEWALK TURNS INTO THE ROAD BEHIND A CROSSING'S ROW (the owner, 12-31, Tryon Street Sprint, North Tryon at West 26th Street:
    //  "Sidewalk takes a random detour into the road").
    //  THE CAUSE. A stored crossing (charlotte_patchplan.bytes) follows the county's curb between its rows and is moved with its rows onto the
    //  street's own edges (RaRefit). Where a row stood in the mouth of a driveway the surveyed curb lay 15 ft farther out than the curb just
    //  behind it: the row's corner was moved in by those 15 ft and the curb behind it with it, 12 ft into the road.
    //  THE RULE. Behind a row a crossing's curb never lies more than 1 ft inside the street's own edge, for as long as the street runs on the
    //  row's bearing; past that it may come in by 1 ft in 15 ft. A place where the survey itself has the curb come in (a curb extension: the
    //  street stands on its survey within 2 ft at that row) stays as it is.
    //  PSX_CITY_ROWCURB=1 (anything else: OFF, nothing here runs).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool RowCurbOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ROWCURB") == "1";
        public static int RcCrossings, RcSides, RcPoints, RcLeft; static bool rcOff; public static float RcMost; static readonly System.Text.StringBuilder rcList = new System.Text.StringBuilder();
        const float RcTolM = 0.3f, RcLeastM = 1.2f, RcTaper = 1f / 15f, RcRealM = 0.61f; static readonly float RcCos = Mathf.Cos(8f * Mathf.Deg2Rad);
        static void RcReset() { RcCrossings = RcSides = RcPoints = RcLeft = 0; RcMost = 0f; rcList.Clear(); }
        public static string RcReport() => $"[RowCurb] PSX_CITY_ROWCURB: {RcSides} curbs behind a row put back on their street's edge at {RcCrossings} stored crossings ({RcPoints} points, by up to {RcMost:0.0} m), {RcLeft} crossings left as they were:{rcList}";

        /// <summary>One side of one arm: the street's line from the row to the crossing, every metre, with its own edge on that side.</summary>
        sealed class RcSide { public Vector2[] p, o; public float[] own, slack; public float row; public bool real; }
        static RcSide RcOf(CityMap map, JunctionSurfaces.Built b, int i, bool left, Vector2 newCorner)
        {
            var a = b.res.arms[i]; var e = map.edges[a.id]; float row = Mathf.Min(b.rowOf[a.id], e.length); int n = Mathf.Max(2, Mathf.CeilToInt(row) + 1);
            var S = new RcSide { p = new Vector2[n], o = new Vector2[n], own = new float[n], slack = new float[n], row = row }; Vector2 t0 = default; float past = 0f, step = row / (n - 1);
            for (int k = 0; k < n; k++)   // k = 0 at the row, the last one at the crossing's node
            {
                float u = row - k * step, s = a.fromA ? u : e.length - u; var t = e.TangentAt(s).normalized; if (!a.fromA) t = -t; if (k == 0) t0 = t;
                LineModel.Extents(e, s, out float eM, out float eP); bool plus = left == a.fromA;
                S.p[k] = e.PointAt(s) - b.origin; S.o[k] = left ? new Vector2(-t.y, t.x) : new Vector2(t.y, -t.x); S.own[k] = plus ? eP : eM;
                if (past > 0f || Vector2.Dot(t, t0) < RcCos) past += step; S.slack[k] = RcTolM + past * RcTaper;
            }
            // is it the survey that has the curb come in here? the plan notes the survey's curb against the street's edge at the row as it was; the row's corner has moved since
            var old = left ? b.res.rowL[i] : b.res.rowR[i]; float moved = Vector2.Dot(newCorner - old, S.o[0]);
            if (spPlanInfo.TryGetValue(b.ownerNode, out var inf) && inf != null)
            {
                int q = inf.IndexOf("e" + a.id + " row ", System.StringComparison.Ordinal), z = q < 0 ? -1 : inf.IndexOf("(survey - ribbon at the row: L ", q, System.StringComparison.Ordinal), y = z < 0 ? -1 : inf.IndexOf(')', z);
                if (y > 0 && inf.IndexOf(';', q) is int c && (c < 0 || c > z))
                {
                    var w = inf.Substring(z + 31, y - z - 31).Split(new[] { " R " }, System.StringSplitOptions.None);
                    if (w.Length == 2 && float.TryParse(left ? w[0] : w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float off)) S.real = Mathf.Abs(off - moved) <= RcRealM;
                }
            }
            return S;
        }
        /// <summary>How far q lies inside the street's own edge on that side (over the slack: positive), and where that edge is.</summary>
        static float RcIn(RcSide S, Vector2 q, out Vector2 at)
        {
            at = q; if (S.real) return 0f; int bk = -1; float bd = float.MaxValue; for (int k = 0; k < S.p.Length; k++) { float d = (S.p[k] - q).sqrMagnitude; if (d < bd) { bd = d; bk = k; } }
            var fwd = new Vector2(S.o[bk].y, -S.o[bk].x); var w = q - S.p[bk]; float along = Mathf.Abs(Vector2.Dot(w, fwd)), off = Vector2.Dot(w, S.o[bk]);
            if (along > 0.75f || off < -1f) return 0f;   // past the node or before the row; or on the street's other side
            float inside = S.own[bk] - off; if (inside <= S.slack[bk]) return 0f; at = q + S.o[bk] * (inside - (S.slack[bk] - RcTolM)); return inside;
        }
        /// <summary>The free edge from arm i's left corner round to arm j's right corner: does it come into either street, and (put) back on their edges.</summary>
        static bool RcRun(CityMap map, JunctionSurfaces.Built b, int i, int j, Vector2 cL, Vector2 cR, List<Vector2> run, int from, bool put)
        {
            var A = RcOf(map, b, i, true, cL); var B = RcOf(map, b, j, false, cR); if (A.real && B.real) return false; float most = 0f; int n = 0;
            for (int k = from; k < run.Count; k++) { most = Mathf.Max(most, RcIn(A, run[k], out _)); most = Mathf.Max(most, RcIn(B, run[k], out _)); }
            if (most < RcLeastM) return false; if (!put) return true;
            for (int k = from; k < run.Count; k++) { var q = run[k]; if (RcIn(A, q, out var u) > 0f) q = u; if (RcIn(B, q, out var v) > 0f) q = v; if (q != run[k]) { run[k] = q; n++; } }
            RcSides++; RcPoints += n; RcMost = Mathf.Max(RcMost, most); var c = map.nodes[b.ownerNode]; if (rcList.Length < 24000) rcList.Append($" n{b.ownerNode} ({c.x:0},{c.y:0}) {most * 3.281f:0.0} ft;"); return true;
        }
        static bool RcShared(JunctionSurfaces.Built b, long[] open, int i, int j) => open != null && System.Array.IndexOf(open, ((long)b.res.arms[i].id << 32) | (uint)b.res.arms[j].id) >= 0;
        /// <summary>Does this stored crossing need it, with its rows where they are in the plan?</summary>
        static bool RcNeeds(CityMap map, JunctionSurfaces.Built b, long[] open)
        {
            var r = b.res; int na = r.arms.Count, mo = r.outline.Count; if (na < 2) return false;
            int At(Vector2 q) { int bi = -1; float bd = 0.02f; for (int k = 0; k < mo; k++) { float d = (r.outline[k] - q).magnitude; if (d < bd) { bd = d; bi = k; } } return bi; }
            for (int i = 0; i < na; i++)
            {
                int j = (i + 1) % na; if (RcShared(b, open, i, j)) continue; int p = At(r.rowL[i]), z = At(r.rowR[j]); if (p < 0 || z < 0) return false; int cnt = (z - p + mo) % mo; if (cnt <= 1) continue;
                var run = new List<Vector2>(cnt); for (int q = 1; q < cnt; q++) run.Add(r.outline[(p + q) % mo]); if (RcRun(map, b, i, j, r.rowL[i], r.rowR[j], run, 0, false)) return true;
            }
            return false;
        }
    }
}

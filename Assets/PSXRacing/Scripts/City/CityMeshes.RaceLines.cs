using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE RIVALS' LINE ON THE PAINTED LANES (LANES, 2026-12-26). In a place whose paint is traced from the photo (PSX_CITY_PAINTPLAN) the traffic
    //  has long driven on the traced lanes, but a race line still ran down the middle of the lane model's lanes: at Mallard Creek one ran 1.6 ft over
    //  the tip of the new median. Here the line takes the same traced lanes, and the pavement a rival may use ends at the traced curbs and islands.
    //    one-way street:  the line is the middle of the lanes that lead on beyond the crossing (a turn: of the lanes that turn);
    //    two-way street:  the line stays; its own side's middle (RoutedPath's ownLaneOff) is the middle of those lanes. A circuit, whose cars keep
    //                     one distance from the line the whole way round (aim), has its line moved so that they drive there.
    //  Beyond the place the move fades out over 25 m. All of it from Resources/charlotte_paintplan.bytes (lanes, stop bars, curbs), so the player has
    //  it too. Without PSX_CITY_PAINTPLAN=1 nothing here is reached.
    // ======================================================================
    public static partial class CityMeshes
    {
        sealed class RlPlace { public float x0, x1, z0, z1; public readonly List<int> lanes = new List<int>(); public readonly List<Vector2> curbs = new List<Vector2>(); }
        static List<RlPlace> rlPlaces; static Vector2[] rlEnd; static bool[] rlOn;   // rlOn: this traced lane leads on straight ahead (into another lane, or out of the place)
        static readonly List<(float lat, int id)> rlRow = new List<(float, int)>(16), rlKeep = new List<(float, int)>(16);
        /// <summary>The last line laid (for the logs): points moved over 10 cm, and the furthest.</summary>
        public static int RlMoved, RlSteps; public static float RlMost;
        const float RlFadeM = 25f, RlSideM = 14f, RlGapM = 5.4f;   // (a painted buffer between two lanes is still open road)

        static bool RlReady()
        {
            if (!PaintPlanOn || !PpLoad()) return false; if (rlPlaces != null) return rlPlaces.Count > 0; rlPlaces = new List<RlPlace>();
            foreach (var z in ppZones)
            {
                RlPlace into = null;
                for (int i = rlPlaces.Count - 1; i >= 0; i--)
                {
                    var p = rlPlaces[i]; if (z.x0 > p.x1 + 20f || z.x1 < p.x0 - 20f || z.z0 > p.z1 + 20f || z.z1 < p.z0 - 20f) continue;
                    if (into == null) { into = p; p.x0 = Mathf.Min(p.x0, z.x0); p.x1 = Mathf.Max(p.x1, z.x1); p.z0 = Mathf.Min(p.z0, z.z0); p.z1 = Mathf.Max(p.z1, z.z1); }
                    else { into.x0 = Mathf.Min(p.x0, into.x0); into.x1 = Mathf.Max(p.x1, into.x1); into.z0 = Mathf.Min(p.z0, into.z0); into.z1 = Mathf.Max(p.z1, into.z1); rlPlaces.RemoveAt(i); }
                }
                if (into == null) rlPlaces.Add(new RlPlace { x0 = z.x0, x1 = z.x1, z0 = z.z0, z1 = z.z1 });
            }
            bool In(RlPlace p, Vector2 q, float m) => q.x > p.x0 - m && q.x < p.x1 + m && q.y > p.z0 - m && q.y < p.z1 + m;
            for (int i = 0; i < ppLanes.Count; i++) foreach (var p in rlPlaces) if (In(p, ppLanes[i][ppLanes[i].Length / 2], 30f)) { p.lanes.Add(i); break; }
            foreach (var c in ppCurbs) for (int k = 0; k + 1 < c.Length; k++) foreach (var p in rlPlaces) if (In(p, c[k], 30f) || In(p, c[k + 1], 30f)) { p.curbs.Add(c[k]); p.curbs.Add(c[k + 1]); break; }
            var strips = new List<(Vector2 a, Vector2 b)>(); CurbParkEdges(strips); foreach (var (a, b) in strips) foreach (var p in rlPlaces) if (In(p, a, 30f)) { p.curbs.Add(a); p.curbs.Add(b); break; }   // a row of parked cars ends the road like a curb
            rlOn = new bool[ppLanes.Count]; rlEnd = new Vector2[ppLanes.Count];
            foreach (var p in rlPlaces)
                foreach (int i in p.lanes)
                {
                    var l = ppLanes[i]; Vector2 e = l[l.Length - 1], d = e - l[Mathf.Max(0, l.Length - 3)]; if (l.Length < 2 || d.sqrMagnitude < 1e-6f) continue; d.Normalize(); rlEnd[i] = d;
                    if (!PpZoneAt(e + d * 8f)) { rlOn[i] = true; continue; }
                    foreach (int j in p.lanes)
                    {
                        if (j == i) continue; var o = ppLanes[j];
                        for (int k = 0; k + 1 < o.Length && !rlOn[i]; k++)
                        {
                            Vector2 t = (o[k + 1] - o[k]).normalized, g = o[k] - e; float on = Vector2.Dot(g, d), side = Mathf.Abs(d.x * g.y - d.y * g.x);
                            rlOn[i] = Vector2.Dot(t, d) > 0.93f && on > -2f && on < 75f && side < 1.5f + 0.02f * Mathf.Max(0f, on);
                        }
                        if (rlOn[i]) break;
                    }
                }
            Debug.Log($"[City] race lines: {rlPlaces.Count} painted places, {ppLanes.Count} lanes, {ppCurbs.Count} curb lines");
            return rlPlaces.Count > 0;
        }
        static RlPlace RlAt(Vector2 p)
        {
            foreach (var q in rlPlaces) if (p.x > q.x0 && p.x < q.x1 && p.y > q.z0 && p.y < q.z1 && PpZoneAt(p)) return q; return null;
        }

        /// <summary>A place whose edge is at most 25 m away: its islands run on past its paint.</summary>
        static RlPlace RlNear(Vector2 p) { foreach (var q in rlPlaces) if (p.x > q.x0 - 25f && p.x < q.x1 + 25f && p.y > q.z0 - 25f && p.y < q.z1 + 25f) return q; return null; }

        /// <summary>The traced curbs and islands within reach of a junction in a painted place, as pairs of points; false: not such a place (or its curbs are not in the file).</summary>
        public static bool PpCurbsNear(Vector2 c, float reach, List<Vector2> segs)
        {
            if (!RlReady()) return false; var P = RlAt(c); if (P == null || P.curbs.Count == 0) return false; segs.Clear();
            for (int k = 0; k < P.curbs.Count; k += 2) { Vector2 a = P.curbs[k], b = P.curbs[k + 1]; if (Mathf.Min(a.x, b.x) < c.x + reach && Mathf.Max(a.x, b.x) > c.x - reach && Mathf.Min(a.y, b.y) < c.y + reach && Mathf.Max(a.y, b.y) > c.y - reach) { segs.Add(a); segs.Add(b); } }
            return true;
        }

        /// <summary>The nearest curb to the right (positive) and to the left (negative) straight across a line, up to 14 m.</summary>
        static void RlCurb(RlPlace P, Vector2 p, Vector2 t, out float right, out float left)
        {
            right = RlSideM; left = -RlSideM;
            for (int k = 0; k < P.curbs.Count; k += 2)
            {
                Vector2 u = P.curbs[k] - p, w = P.curbs[k + 1] - p; float a = Vector2.Dot(u, t), b = Vector2.Dot(w, t); if ((a <= 0f) == (b <= 0f)) continue;
                float lat = Mathf.Lerp(u.x * t.y - u.y * t.x, w.x * t.y - w.y * t.x, a / (a - b)); if (lat >= 0f) right = Mathf.Min(right, lat); else left = Mathf.Max(left, lat);
            }
        }

        /// <summary>A lane a rival leaves alone: cars are parked in it here, or within 16 m before or behind (it moves over before it comes to them).</summary>
        static bool RlParked(Vector2 q, Vector2 t)
        {
            if (!CurbParkOn) return false; var r = new Vector2(t.y, -t.x) * 0.7f;
            for (float a = -16f; a <= 16f; a += 8f) if (CurbParkAt(q + t * a - r) || CurbParkAt(q + t * a + r)) return true; return false;
        }

        /// <summary>The traced lanes a rival drives in at a place of its line, as the way from the line to their middle; turn: -1 left, 1 right, 0 straight on.</summary>
        static bool RlLanes(RlPlace P, Vector2 p, Vector2 t, float aim, int turn, out float mid, out float lo, out float hi)
        {
            mid = lo = hi = 0f; rlRow.Clear();
            foreach (int i in P.lanes)
            {
                var l = ppLanes[i];
                for (int k = 0; k + 1 < l.Length; k++)
                {
                    Vector2 u = l[k] - p, w = l[k + 1] - p; float a = Vector2.Dot(u, t), b = Vector2.Dot(w, t); if ((a <= 0f) == (b <= 0f) || b - a < 0.92f * (w - u).magnitude) continue;
                    float lat = Mathf.Lerp(u.x * t.y - u.y * t.x, w.x * t.y - w.y * t.x, a / (a - b)); if (Mathf.Abs(lat - aim) < RlSideM && !RlParked(p + new Vector2(t.y, -t.x) * lat, t)) { rlRow.Add((lat, i)); break; }
                }
            }
            if (rlRow.Count == 0) return false; rlRow.Sort((x, y) => x.lat.CompareTo(y.lat));
            int s = 0; for (int i = 1; i < rlRow.Count; i++) if (Mathf.Abs(rlRow[i].lat - aim) < Mathf.Abs(rlRow[s].lat - aim)) s = i; if (Mathf.Abs(rlRow[s].lat - aim) > 6f) return false;
            // the lanes beside that one with no curb and no island between
            bool Open(float a, float b)
            {
                for (int k = 0; k < P.curbs.Count; k += 2)
                {
                    Vector2 u = P.curbs[k] - p, w = P.curbs[k + 1] - p; float x = Vector2.Dot(u, t), y = Vector2.Dot(w, t); if ((x <= 0f) == (y <= 0f)) continue;
                    float lat = Mathf.Lerp(u.x * t.y - u.y * t.x, w.x * t.y - w.y * t.x, x / (x - y)); if (lat > a && lat < b) return false;
                }
                return true;
            }
            int f = s, g = s; while (f > 0 && rlRow[f].lat - rlRow[f - 1].lat < RlGapM && Open(rlRow[f - 1].lat, rlRow[f].lat)) f--; while (g + 1 < rlRow.Count && rlRow[g + 1].lat - rlRow[g].lat < RlGapM && Open(rlRow[g].lat, rlRow[g + 1].lat)) g++;
            // a lane that itself bends off is a turn lane, whatever it leads into
            int Bend(int i) { float w = Vector2.SignedAngle(t, rlEnd[rlRow[i].id]); return w > 30f ? -1 : w < -30f ? 1 : 0; }
            int on0 = -1, on1 = -1, b0 = -1, b1 = -1; for (int i = f; i <= g; i++) { int w = Bend(i); if (w == 0 && rlOn[rlRow[i].id]) { if (on0 < 0) on0 = i; on1 = i; } if (w != 0 && w == turn) { if (b0 < 0) b0 = i; b1 = i; } }
            if (b0 >= 0) { f = b0; g = b1; }
            else if (turn < 0) { if (on0 > f) g = on0 - 1; else g = f; }
            else if (turn > 0) { if (on1 >= 0 && on1 < g) f = on1 + 1; else f = g; }
            else if (on0 >= 0) { f = on0; g = on1; }
            lo = rlRow[f].lat; hi = rlRow[g].lat; mid = 0.5f * (lo + hi); return true;
        }

        /// <summary>Moves a race line onto the traced lanes. pts: its points in driving order (10 m apart or less); oneWay: per point; aim: how far right of the line its
        /// cars keep on a two-way street (null: the line stays there and own tells where the cars' side lies). own: per point, right of the line, NaN = nothing traced.</summary>
        public static bool PpRaceLine(List<Vector2> pts, List<bool> oneWay, float? aim, List<float> own)
        {
            RlMoved = RlSteps = 0; RlMost = 0f; own?.Clear(); int n = pts.Count; if (n < 3 || !RlReady()) return false;
            var at = new RlPlace[n]; bool any = false; for (int i = 0; i < n; i++) any |= (at[i] = RlAt(pts[i])) != null; if (!any) return false;
            var arc = new float[n]; for (int i = 1; i < n; i++) arc[i] = arc[i - 1] + (pts[i] - pts[i - 1]).magnitude;
            Vector2 Pt(float a, int near) { a = Mathf.Clamp(a, 0f, arc[n - 1]); int k = Mathf.Clamp(near, 0, n - 2); while (k > 0 && arc[k] > a) k--; while (k < n - 2 && arc[k + 1] < a) k++; float L = arc[k + 1] - arc[k]; return L > 1e-5f ? Vector2.Lerp(pts[k], pts[k + 1], (a - arc[k]) / L) : pts[k]; }
            float Bow(int i, float m0, float m1) { Vector2 a = Pt(arc[i] - m0, i) - Pt(arc[i] - m1, i), b = Pt(arc[i] + m1, i) - Pt(arc[i] + m0, i); return a.sqrMagnitude > 1f && b.sqrMagnitude > 1f ? Vector2.SignedAngle(a, b) : 0f; }
            // the map line bends at some nodes where the road does not: a traced lane runs on past it from before to after
            bool Through(int i)
            {
                RlPlace P = at[i] ?? RlNear(pts[i]); if (P == null) return false; Vector2 a = Pt(arc[i] - 16f, i), b = Pt(arc[i] + 16f, i);
                foreach (int id in P.lanes)
                {
                    var l = ppLanes[id]; int ka = -1, kb = -1; float da = 64f, db = 64f; Vector2 ta = default, tb = default;
                    for (int k = 0; k + 1 < l.Length; k++)
                    {
                        Vector2 d = l[k + 1] - l[k]; float L2 = d.sqrMagnitude; if (L2 < 1e-6f) continue;
                        float ea = (l[k] + d * Mathf.Clamp01(Vector2.Dot(a - l[k], d) / L2) - a).sqrMagnitude, eb = (l[k] + d * Mathf.Clamp01(Vector2.Dot(b - l[k], d) / L2) - b).sqrMagnitude;
                        if (ea < da) { da = ea; ka = k; ta = d; } if (eb < db) { db = eb; kb = k; tb = d; }
                    }
                    if (ka >= 0 && kb >= ka && Vector2.Angle(ta, tb) < 25f && Vector2.Dot(b - a, ta) > 0f && Vector2.Angle(b - a, ta) < 30f) return true;
                }
                return false;
            }
            // the map line steps sideways at a node although the traced lane runs straight on (North Tryon at 13th: 18 ft within 13 ft): there the line runs smoothly from 20 m before to 20 m behind it
            for (int i = 1; i + 1 < n; i++)
            {
                if (at[i] == null && RlNear(pts[i]) == null) continue; Vector2 d = pts[i + 1] - pts[i], w = Pt(arc[i] + 16f, i) - Pt(arc[i] - 16f, i);
                if (d.sqrMagnitude < 0.01f || Vector2.Angle(d, w) < 25f || Mathf.Abs(Bow(i, 6f, 18f)) >= 25f || !Through(i)) continue;
                int p0 = i, p1 = i + 1; while (p0 > 0 && arc[i] - arc[p0] < 20f) p0--; while (p1 < n - 1 && arc[p1] - arc[i] < 20f) p1++; if (p0 < 1 || p1 > n - 2) continue;
                Vector2 A = pts[p0], B = pts[p1], ta = (A - pts[p0 - 1]).normalized, tb = (pts[p1 + 1] - B).normalized; float L = (B - A).magnitude, a0 = arc[p0], a1 = arc[p1];
                for (int k = p0 + 1; k < p1; k++) { float u = (arc[k] - a0) / (a1 - a0), u2 = u * u, u3 = u2 * u; pts[k] = (2f * u3 - 3f * u2 + 1f) * A + (u3 - 2f * u2 + u) * L * ta + (3f * u2 - 2f * u3) * B + (u3 - u2) * L * tb; }
                for (int k = p0 + 1; k < n; k++) arc[k] = arc[k - 1] + (pts[k] - pts[k - 1]).magnitude; for (int k = p0; k <= p1; k++) at[k] = RlAt(pts[k]); RlSteps++; i = p1;
            }
            // where it turns off: 30 degrees or more between the ways 4 to 16 m before and after
            var turn = new float[n]; var corner = new int[n];
            for (int i = 1; i + 1 < n; i++)
            {
                bool near = at[i] != null; for (int k = i; !near && k > 0 && arc[i] - arc[k] < 90f; k--) near = at[k] != null; if (!near) continue;
                turn[i] = Bow(i, 4f, 16f); if (Mathf.Abs(turn[i]) >= 30f && Mathf.Abs(turn[i]) < 75f && Through(i)) turn[i] = 0f;
            }
            for (int i = 1; i + 1 < n; i++)
            {
                if (Mathf.Abs(turn[i]) < 30f) continue; bool top = true;
                for (int k = i - 1; k > 0 && arc[i] - arc[k] < 16f && top; k--) top = Mathf.Abs(turn[k]) < Mathf.Abs(turn[i]);
                for (int k = i + 1; k < n && arc[k] - arc[i] < 16f && top; k++) top = Mathf.Abs(turn[k]) <= Mathf.Abs(turn[i]);
                if (top) corner[i] = turn[i] > 0f ? -1 : 1;
            }
            // a circuit's cars keep right of the line on a one-way street too: where that is beyond its right lane (a turn lane alone), the line lies that much further left
            float OneOff(float l, float h) => aim.HasValue ? Mathf.Max(0f, aim.Value - 0.5f * (h - l)) : 0f;
            var v = new float[n]; var o = new float[n]; var has = new bool[n]; var lo = new float[n]; var hi = new float[n]; var tan = new Vector2[n];
            int c0 = 0, c1 = 0;   // the corner before, the corner ahead (or the ends)
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || corner[i - 1] != 0) c0 = Mathf.Max(0, i - 1); if (i == 0 || c1 < i) { c1 = i; while (c1 < n - 1 && (c1 == 0 || corner[c1] == 0)) c1++; }
                float a0 = Mathf.Max(arc[i] - 6f, arc[c0]), a1 = Mathf.Min(arc[i] + 6f, arc[c1]); if (corner[i] != 0) a1 = arc[i]; tan[i] = a1 - a0 > 0.5f ? (Pt(a1, i) - Pt(a0, i)).normalized : Vector2.zero;
                if (at[i] == null || tan[i] == Vector2.zero || corner[i] != 0) continue;
                float ahead = arc[c1] - arc[i]; bool one = oneWay[i]; float want = one ? 0f : aim ?? 1.8f;
                if (!RlLanes(at[i], pts[i], tan[i], want, ahead < 70f ? corner[c1] : 0, out float mid, out float l, out float h)) continue;
                has[i] = true; o[i] = mid; lo[i] = l; hi[i] = h; v[i] = one ? mid - OneOff(l, h) : aim.HasValue ? mid - aim.Value : 0f; if (Mathf.Abs(v[i]) > 6f) { has[i] = false; v[i] = 0f; }
            }
            // between two traced stretches straight across; before a corner and after one as at the last place seen; beyond the place it fades out
            for (int i0 = 0; i0 < n;)
            {
                int i1 = i0; while (i1 < n - 1 && (corner[i1] == 0 || i1 == i0 && i0 == 0)) i1++; int p = -1;
                for (int i = i0; i <= i1; i++)
                {
                    if (has[i]) { p = i; continue; } int q = i; while (q <= i1 && !has[q]) q++; bool b = p >= 0, f = q <= i1; if (!b && !f) { o[i] = float.NaN; continue; }
                    if (b && f && arc[q] - arc[p] < 90f)
                    {
                        float u = (arc[i] - arc[p]) / Mathf.Max(0.1f, arc[q] - arc[p]); v[i] = Mathf.Lerp(v[p], v[q], u);
                        // (straight from the one to the other, whatever the map line does between them)
                        if (arc[q] - arc[p] < 45f && (oneWay[i] || aim.HasValue) && tan[p] != Vector2.zero && tan[q] != Vector2.zero && tan[i] != Vector2.zero)
                        {
                            Vector2 A = pts[p] + new Vector2(tan[p].y, -tan[p].x) * v[p], B = pts[q] + new Vector2(tan[q].y, -tan[q].x) * v[q], g = Vector2.Lerp(A, B, u) - pts[i]; v[i] = Mathf.Clamp(g.x * tan[i].y - g.y * tan[i].x, -6f, 6f);
                        }
                        o[i] = Mathf.Lerp(o[p], o[q], u); continue; }
                    float dp = b ? arc[i] - arc[p] : 1e9f, dq = f ? arc[q] - arc[i] : 1e9f; int w = dp <= dq ? p : q; bool hold = w == p ? corner[i1] != 0 && arc[i1] - arc[p] < 60f : i0 > 0 && arc[q] - arc[i0] < 60f; float far = Mathf.Min(dp, dq);
                    v[i] = v[w] * (hold ? 1f : Mathf.Clamp01(1f - far / RlFadeM)); o[i] = hold || far < 6f ? o[w] : float.NaN;
                }
                // smooth, and never outside its lanes
                int m = i1 - i0 + 1;
                for (int pass = 0; pass < 7 && m > 2; pass++)
                {
                    var x = new float[m];
                    for (int k = 0; k < m; k++)
                    {
                        float a = arc[i0 + k], sum = 0f, wt = 0f;
                        for (int s = -2; s <= 2; s++) { float b = Mathf.Clamp(a + 5f * s, arc[i0], arc[i1]); int j = i0 + k; while (j > i0 && arc[j] > b) j--; while (j < i1 - 1 && arc[j + 1] < b) j++; int j1 = Mathf.Min(j + 1, i1); float L = arc[j1] - arc[j]; float val = L > 1e-4f ? Mathf.Lerp(v[j], v[j1], (b - arc[j]) / L) : v[j]; float g = 3f - Mathf.Abs(s); sum += g * val; wt += g; }
                        x[k] = sum / wt;
                    }
                    for (int k = 0; k < m; k++) { int i = i0 + k; v[i] = x[k]; if (pass < 6 && has[i] && (oneWay[i] || aim.HasValue)) { float mv = oneWay[i] ? OneOff(lo[i], hi[i]) : aim.Value, r = 0.9f; v[i] = Mathf.Clamp(v[i], lo[i] - r - mv, hi[i] + r - mv); } }
                }
                i0 = i1 + 1;
            }
            for (int i = 0; i < n; i++)
            {
                if (v[i] == 0f) continue; Vector2 t = tan[i]; if (t == Vector2.zero) t = (pts[Mathf.Min(i + 1, n - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                tan[i] = new Vector2(t.y, -t.x) * v[i]; float d = Mathf.Abs(v[i]); if (d > 0.1f) RlMoved++; RlMost = Mathf.Max(RlMost, d); if (!float.IsNaN(o[i])) o[i] -= v[i];
            }
            for (int i = 0; i < n; i++) if (v[i] != 0f) pts[i] += tan[i];
            // at a corner the lanes meet where the last lane before it and the first one after it cross, wherever the map has its node
            for (int c = 1; c + 1 < n; c++)
            {
                if (corner[c] == 0) continue; int p = c - 1, q = c + 1;
                while (p > 0 && !has[p] && corner[p] == 0 && arc[c] - arc[p] < 45f) p--; while (q < n - 1 && !has[q] && corner[q] == 0 && arc[q] - arc[c] < 45f) q++;
                bool hp = has[p], hq = has[q]; if (!hp && !hq) continue;
                if (!hp) { p = c - 1; while (p > 0 && arc[c] - arc[p] < 14f && corner[p - 1] == 0) p--; } if (!hq) { q = c + 1; while (q < n - 1 && arc[q] - arc[c] < 14f && corner[q + 1] == 0) q++; }
                if (p < 1 || q > n - 2) continue; Vector2 a = pts[p], b = pts[q], ta = (a - pts[p - 1]).normalized, tb = (pts[q + 1] - b).normalized; float x = ta.x * tb.y - ta.y * tb.x; if (Mathf.Abs(x) < 0.4f) continue;
                float sa = ((b.x - a.x) * tb.y - (b.y - a.y) * tb.x) / x, sb = ((b.x - a.x) * ta.y - (b.y - a.y) * ta.x) / x; if (sa < 0f || sb > 0f || sa > 60f || sb < -60f) continue;
                Vector2 X = a + ta * sa; for (int k = p + 1; k < c; k++) pts[k] = Vector2.Lerp(a, X, (arc[k] - arc[p]) / (arc[c] - arc[p])); pts[c] = X; for (int k = c + 1; k < q; k++) pts[k] = Vector2.Lerp(X, b, (arc[k] - arc[c]) / (arc[q] - arc[c]));
            }
            for (int c = 1; c + 1 < n; c++) if (corner[c] != 0) RlSlip(pts, o, corner, c, aim ?? 0f);
            own?.AddRange(o); return true;
        }

        /// <summary>A corner whose line runs over an island because the turn has a lane of its own behind it (Caldwell Street into 4th, 12-29): the line takes that lane (off: how far right of the line the cars drive). pts keeps its number of points.</summary>
        static void RlSlip(List<Vector2> pts, float[] o, int[] corner, int c, float off)
        {
            RlPlace P = RlAt(pts[c]) ?? RlNear(pts[c]); int n = pts.Count; if (P == null || c < 3 || c > n - 4) return; Vector2 X = pts[c];
            float Side(Vector2 a, Vector2 t, Vector2 p) => (p.x - a.x) * t.y - (p.y - a.y) * t.x;   // right of a line: positive
            float Clear(Vector2 a, Vector2 b)   // from the cars on a piece of the way to the nearest curb
            {
                float m = 9f; int S = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude)); Vector2 side = (b - a).normalized; side = new Vector2(side.y, -side.x) * off; for (int s = 0; s <= S; s++) { Vector2 p = Vector2.Lerp(a, b, s / (float)S) + side;
                    for (int k = 0; k < P.curbs.Count; k += 2) { Vector2 u = P.curbs[k], d = P.curbs[k + 1] - u; float L2 = d.sqrMagnitude; m = Mathf.Min(m, (u + d * (L2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - u, d) / L2) : 0f) - p).magnitude); } } return m;
            }
            int p0 = c, q0 = c; while (p0 > 1 && (pts[p0] - X).magnitude < 12f) p0--; while (q0 < n - 2 && (pts[q0] - X).magnitude < 12f) q0++; Vector2 ta = (pts[p0] - pts[p0 - 1]).normalized, tb = (pts[q0 + 1] - pts[q0]).normalized; float all = Vector2.SignedAngle(ta, tb), best = 40f; Vector2[] slip = null;
            foreach (int id in P.lanes)
            {
                var l = ppLanes[id]; Vector2 a = l[0], b = l[l.Length - 1], d = b - a, m = 0.5f * (a + b); if (d.magnitude < 8f || d.magnitude > 45f || (m - X).magnitude > best) continue; float w = Vector2.SignedAngle(ta, d);
                if (Mathf.Sign(w) != Mathf.Sign(all) || Mathf.Abs(w) < 8f || Mathf.Abs(w) > Mathf.Abs(all) - 8f || Side(X, ta, m) * corner[c] < 1f || Side(X, tb, m) * corner[c] < 1f) continue;
                bool island = false; for (int k = 0; k < P.curbs.Count && !island; k += 2) { Vector2 u = P.curbs[k], v = P.curbs[k + 1], e = m - X; island = Side(X, e, u) * Side(X, e, v) < 0f && Side(u, v - u, X) * Side(u, v - u, m) < 0f; }
                if (island) { best = (m - X).magnitude; slip = l; }
            }
            if (slip == null) return; if (off != 0f) { var w = new Vector2[slip.Length]; for (int k = 0; k < w.Length; k++) { Vector2 t = (slip[Mathf.Min(k + 1, w.Length - 1)] - slip[Mathf.Max(k - 1, 0)]).normalized; w[k] = slip[k] - new Vector2(t.y, -t.x) * off; } slip = w; }
            Vector2 A = slip[0], B = slip[slip.Length - 1], sa = (slip[1] - A).normalized, sb = (B - slip[slip.Length - 2]).normalized;
            int p1 = c, q1 = c; while (p1 > 0 && Vector2.Dot(A - pts[p1], ta) < 25f && (p1 == c || corner[p1] == 0)) p1--; while (q1 < n - 1 && Vector2.Dot(pts[q1] - B, tb) < 16f && (q1 == c || corner[q1] == 0)) q1++; if (p1 < 1 || q1 > n - 2 || q1 - p1 < 4) return;
            float was = 9f; for (int k = p1; k < q1; k++) was = Mathf.Min(was, Clear(pts[k], pts[k + 1])); if (was > 0.95f) return;   // the wheels stand 0.85 m beside the line
            var way = new List<Vector2>();
            void Bow(Vector2 a, Vector2 da, Vector2 b, Vector2 db) { float L = (b - a).magnitude; int S = Mathf.Max(2, Mathf.CeilToInt(L)); for (int s = 0; s < S; s++) { float u = s / (float)S, u2 = u * u, u3 = u2 * u; way.Add((2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * L * da + (3f * u2 - 2f * u3) * b + (u3 - u2) * L * db); } }
            Bow(pts[p1], (pts[p1] - pts[p1 - 1]).normalized, A, sa); for (int k = 0; k + 1 < slip.Length; k++) way.Add(slip[k]); Bow(B, sb, pts[q1], (pts[q1 + 1] - pts[q1]).normalized); way.Add(pts[q1]);
            float now = 9f, len = 0f; for (int k = 0; k + 1 < way.Count; k++) { now = Mathf.Min(now, Clear(way[k], way[k + 1])); len += (way[k + 1] - way[k]).magnitude; } if (now < was) return;
            int j = 0; float run = 0f; for (int k = p1 + 1; k < q1; k++)
            {
                float to = len * (k - p1) / (q1 - p1); while (j + 2 < way.Count && run + (way[j + 1] - way[j]).magnitude < to) { run += (way[j + 1] - way[j]).magnitude; j++; }
                float L = (way[j + 1] - way[j]).magnitude; pts[k] = L > 1e-5f ? Vector2.Lerp(way[j], way[j + 1], (to - run) / L) : way[j]; if (!float.IsNaN(o[k])) o[k] *= Mathf.Clamp01(Mathf.Max(1f - (k - p1) / 3f, 1f - (q1 - k) / 3f));
            }
            Debug.Log($"[City] race line: corner at {X.x:0.0},{X.y:0.0} takes its turn lane, {was:0.00} m to a curb before, {now:0.00} m now");
        }

        /// <summary>The room beside a race line in the painted places: up to the traced curb or island, the nearest over the 8 m behind and the 32 m ahead.</summary>
        public static void PpRaceRoom(Vector3[] wps, float[] halfL, float[] halfR)
        {
            if (!RlReady()) return; int n = wps.Length; var r = new float[n]; var l = new float[n]; bool any = false;
            for (int i = 0; i < n; i++)
            {
                r[i] = l[i] = RlSideM; var p = new Vector2(wps[i].x, wps[i].z); var P = RlAt(p) ?? RlNear(p); if (P == null) continue; Vector3 d = wps[Mathf.Min(i + 1, n - 1)] - wps[Mathf.Max(i - 1, 0)]; var t = new Vector2(d.x, d.z); if (t.sqrMagnitude < 1e-6f) continue;
                RlCurb(P, p, t.normalized, out r[i], out l[i]); l[i] = -l[i]; any = true;
            }
            if (!any) return;
            for (int i = 0; i < n; i++)
            {
                float a = halfR[i], b = halfL[i]; Vector3 h = wps[Mathf.Min(i + 1, n - 1)] - wps[Mathf.Max(i - 1, 0)];
                for (int k = Mathf.Max(0, i - 2); k <= Mathf.Min(n - 1, i + 8); k++) { Vector3 g = wps[Mathf.Min(k + 1, n - 1)] - wps[Mathf.Max(k - 1, 0)]; if (k != i && Vector3.Angle(h, g) > 20f) continue; a = Mathf.Min(a, r[k]); b = Mathf.Min(b, l[k]); }
                halfR[i] = Mathf.Max(1.5f, a); halfL[i] = Mathf.Max(1.5f, b);
            }
        }
    }
}

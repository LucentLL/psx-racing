using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PINCH (LANES-23, 12-23), a class of the line gate: THE TWO YELLOW LINES OF A ROAD NEVER RUN TOGETHER IN ONE POINT AND PART AGAIN.
    /// South Boulevard by n15094: a turn lane's two yellows closed at the split node and opened again round the island 20 m on, so from the
    /// seat they made an X on the road. Between two places where they stand apart they may come no closer than they stand at the narrower of
    /// the two; where a turn lane really ends they close once and stay closed for 30 m or up to the next junction.
    ///
    /// Read whole city from the line model, every metre of every drawn road: the distance between the outermost yellows of a two-way road,
    /// and on a divided piece between the left edge lines of its two carriageways (across the island). From every place where they are closer than
    /// PinchMax the road is followed straight on both ways, through joints and split nodes, never over a junction's open pavement: a failure is
    /// a place where they stand more than PinchOpen apart within PinchReach on BOTH sides.
    ///
    ///   -executeMethod PSXRacing.EditorTools.CityAudit.RunYellowPinch    this class alone: city_pinch.txt / .tsv
    ///   PSX_LG_STRAIGHT_OUT=folder   where the files go; PSX_YP_DUMP=edges   the lines of those roads, a row a metre: city_pinch_dump.tsv
    /// </summary>
    public static partial class CityAudit
    {
        public const float PinchMax = 0.5f, PinchOpen = 1.5f, PinchReach = 30f;
        const float PinchTwinMax = 14f;

        public static void RunYellowPinch()
        {
            outLog = new StringBuilder(); failures = 0; var map = CityMap.Get(); if (map == null) { Fail("charlotte_city.bytes missing"); FinishTo("city_pinch.txt"); return; }
            string root = Environment.GetEnvironmentVariable("PSX_LG_STRAIGHT_OUT"); if (string.IsNullOrWhiteSpace(root)) root = Directory.GetParent(Application.dataPath).FullName;
            int code = 0;
            try { var t = CityMeshes.ComputeTrims(map); LgPinch(map, CityMeshes.SurveyPatchOn ? CityMeshes.SurfaceTrims(map, t) : t, root); }
            catch (Exception ex) { Line("FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(root, "city_pinch.txt"), outLog.ToString()); Debug.Log("[Pinch] " + outLog); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>The yellow lines of a road at s, laterals off its map line (+ left of a to b): the outermost two of a two-way road; of a one-way carriageway
        /// its left edge line, twice. False: no yellow there.</summary>
        static bool YpRead(CityMap.Edge e, float s, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue; LineModel.LinesAt(e, s, soAt); var lay = LineModel.LayoutOf(e);
            foreach (var a in soAt)
            {
                byte k = lay.kind[a.k]; if (e.oneway ? k != LineModel.KEdgeP : k != LineModel.KYellow && k != LineModel.KYellowDash) continue;
                lo = Mathf.Min(lo, a.lat); hi = Mathf.Max(hi, a.lat);
            }
            return hi >= lo;
        }

        static Vector2 YpAt(CityMap.Edge e, float s, float lat) { var c = e.PointAt(s); if (!LineModel.SectionNormal(e, s, out var l)) { var d = e.TangentAt(s); l = new Vector2(-d.y, d.x); } return c + l * lat; }

        static void LgPinch(CityMap map, CityMeshes.Trims t, string root)
        {
            var race = RouteEdges(map); int ne = map.edges.Length; var gap = new float[ne][]; var from = new float[ne]; var pt = new Vector2[ne][]; var over = new float[ne][];
            bool Run(CityMap.Edge e) => e.a != e.b && !e.roundabout && e.length > 0.8f && (!e.hasLset || (e.lsFlags & 1) != 0);
            float TrimA(CityMap.Edge e) => Mathf.Min(t.atA[e.index], 0.5f * e.length); float TrimB(CityMap.Edge e) => Mathf.Min(t.atB[e.index], 0.5f * e.length);
            var grid = new Dictionary<long, List<(int e, int i)>>(); long Key(int x, int z) => ((long)x << 32) ^ (uint)z; const float C = 16f;
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i]; if (!Run(e)) continue; float s0 = TrimA(e), s1 = e.length - TrimB(e); int n = Mathf.Max(2, Mathf.CeilToInt(s1 - s0) + 1); gap[i] = new float[n]; pt[i] = new Vector2[n]; from[i] = s0; bool any = false;
                for (int j = 0; j < n; j++)
                {
                    float s = Mathf.Min(s0 + j, s1); gap[i][j] = float.NaN; if (!YpRead(e, s, out float lo, out float hi)) continue;
                    any = true; if (!e.oneway) gap[i][j] = hi - lo; pt[i][j] = YpAt(e, s, e.oneway ? hi : 0.5f * (lo + hi));
                    if (e.oneway) { long k = Key(Mathf.FloorToInt(pt[i][j].x / C), Mathf.FloorToInt(pt[i][j].y / C)); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<(int, int)>(8); l.Add((i, j)); }
                }
                if (!any) gap[i] = null;
            }
            // a carriageway: across the island to the left edge line of the one that comes the other way
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i]; if (gap[i] == null || !e.oneway) continue;
                for (int j = 0; j < gap[i].Length; j++)
                {
                    var p = pt[i][j]; if (p == default) continue; var d = e.TangentAt(Mathf.Min(from[i] + j, e.length)); float best = PinchTwinMax, side = 0f; int cx = Mathf.FloorToInt(p.x / C), cz = Mathf.FloorToInt(p.y / C);
                    for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++)
                    {
                        if (!grid.TryGetValue(Key(x, z), out var l)) continue;
                        foreach (var (ei, k) in l)
                        {
                            if (ei == i) continue; var o = map.edges[ei]; if (o.name != e.name && !(o.a == e.b || o.b == e.a)) continue; if ((pt[ei][k] - p).sqrMagnitude > (best + 2f) * (best + 2f)) continue;
                            var od = o.TangentAt(Mathf.Min(from[ei] + k, o.length)); if (Vector2.Dot(od, d) > -0.8f) continue;
                            for (int q = Mathf.Max(0, k - 1); q <= Mathf.Min(gap[ei].Length - 2, k); q++)
                            {
                                Vector2 u = pt[ei][q], v = pt[ei][q + 1]; if (u == default || v == default) continue; float L = (v - u).sqrMagnitude, f = L < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - u, v - u) / L);
                                var w = u + f * (v - u) - p; if (w.magnitude < best) { best = w.magnitude; side = -d.y * w.x + d.x * w.y; }
                            }
                        }
                    }
                    gap[i][j] = best < PinchTwinMax ? best : float.NaN; if (best < 6f) { over[i] ??= new float[gap[i].Length]; over[i][j] = side < 0f ? best : 0f; }
                }
            }
            // the same two lines laid over each other (the other carriageway's left edge line on this one's right), and a left edge line that kinks or jumps
            var odd = new StringBuilder("what\tedge\ts\tvalue\tstreet\tx\tz\tnode_a\tnode_b\trace\n"); int crossed = 0, kinks = 0, crossedRace = 0, kinksRace = 0; float crossedM = 0f; var had2 = new List<(Vector2 p, bool k)>();
            void Odd(bool kink, int i, int j, float v)
            {
                var p = pt[i][j]; foreach (var h in had2) if (h.k == kink && (h.p - p).sqrMagnitude < 225f) return; had2.Add((p, kink)); var e = map.edges[i]; bool rc = race.ContainsKey(i); if (kink) { kinks++; if (rc) kinksRace++; } else { crossed++; if (rc) crossedRace++; }
                odd.Append(kink ? "kink" : "cross").Append('\t').Append(i).Append('\t').Append((from[i] + j).ToString("0", LgInv)).Append('\t').Append(v.ToString("0.00", LgInv)).Append('\t').Append(LgRoad(e)).Append('\t').Append(p.x.ToString("0.0", LgInv)).Append('\t').Append(p.y.ToString("0.0", LgInv)).Append('\t').Append(e.a).Append('\t').Append(e.b).Append('\t').Append(rc ? "1" : "0").Append('\n');
            }
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i]; if (gap[i] == null || !e.oneway) continue; int n = pt[i].Length;
                if (over[i] != null) for (int j = 0; j < n; j++) if (over[i][j] > 0.3f) { crossedM += 1f; int q = j; while (q + 1 < n && over[i][q + 1] > over[i][q]) q++; Odd(false, i, q, over[i][q]); }
                for (int j = 2; j + 2 < n; j++)
                {
                    if (pt[i][j - 2] == default || pt[i][j] == default || pt[i][j + 2] == default) continue; Vector2 u = pt[i][j] - pt[i][j - 2], v = pt[i][j + 2] - pt[i][j]; if (u.sqrMagnitude < 0.5f || v.sqrMagnitude < 0.5f) continue;
                    float turn = Vector2.SignedAngle(u, v) - Vector2.SignedAngle(e.TangentAt(Mathf.Min(from[i] + j - 1, e.length)), e.TangentAt(Mathf.Min(from[i] + j + 1, e.length))); if (Mathf.Abs(turn) > 20f) Odd(true, i, j, turn);
                }
            }
            File.WriteAllText(Path.Combine(root, "city_yellowodd.tsv"), odd.ToString());
            Line($"  PINCH beside it: the two left edge lines of a divided road laid over each other {crossed} places, {crossedM:0} m, race routes {crossedRace}; a left edge line that kinks by over 20 degrees {kinks} places, race routes {kinksRace}");
            string dump = Environment.GetEnvironmentVariable("PSX_YP_DUMP");
            if (!string.IsNullOrEmpty(dump))
            {
                var b = new StringBuilder("edge\ts\tgap\tlo\thi\tx\tz\tminus\tplus\tlines\n");
                foreach (var w in dump.Split(',', ' '))
                {
                    if (!int.TryParse(w, out int i) || gap[i] == null) continue; var e = map.edges[i];
                    for (int j = 0; j < gap[i].Length; j++)
                    {
                        float s = Mathf.Min(from[i] + j, e.length); YpRead(e, s, out float lo, out float hi); LineModel.Extents(e, s, out float eM, out float eP); var all = string.Join(" ", soAt.Select(a => a.lat.ToString("0.00", LgInv) + ":" + LineModel.LayoutOf(e).kind[a.k]));
                        b.Append(i).Append('\t').Append(s.ToString("0.0", LgInv)).Append('\t').Append(gap[i][j].ToString("0.00", LgInv)).Append('\t').Append(lo.ToString("0.00", LgInv)).Append('\t').Append(hi.ToString("0.00", LgInv)).Append('\t').Append(pt[i][j].x.ToString("0.00", LgInv)).Append('\t').Append(pt[i][j].y.ToString("0.00", LgInv))
                         .Append('\t').Append(eM.ToString("0.00", LgInv)).Append('\t').Append(eP.ToString("0.00", LgInv)).Append('\t').Append(all).Append('\n');
                    }
                    b.Append("# e").Append(i).Append(' ').Append(LgRoad(e)).Append(" n").Append(e.a).Append(">n").Append(e.b).Append(" profile ").Append(RoadProfiles.All[e.profile].key).Append(" eases: ").Append(e.lmEase == null ? "-" : string.Join("; ", e.lmEase.Select(z => YpEase(z)))).Append('\n');
                }
                File.WriteAllText(Path.Combine(root, "city_pinch_dump.tsv"), b.ToString());
            }
            // on from the end of a road piece: the piece that goes straight on, over a joint or a split node, not over a junction's pavement
            (int e, bool fwd) On(int ei, bool fwd)
            {
                var e = map.edges[ei]; int n = fwd ? e.b : e.a; if ((fwd ? TrimB(e) : TrimA(e)) > 3f) return (-1, false); var d = e.TangentAt(fwd ? Mathf.Max(0f, e.length - 3f) : Mathf.Min(3f, e.length)) * (fwd ? 1f : -1f); int b = -1; bool bf = false; float bd = 0.85f;
                foreach (int o in map.nodeEdges[n])
                {
                    if (o == ei || gap[o] == null) continue; var q = map.edges[o]; bool f = q.a == n; if (!f && q.b != n || q.name != e.name && map.nodeEdges[n].Count > 2) continue; if ((f ? TrimA(q) : TrimB(q)) > 3f) continue;
                    if (e.oneway && q.oneway && f != fwd) continue; float v = Vector2.Dot(d, q.TangentAt(f ? Mathf.Min(3f, q.length) : Mathf.Max(0f, q.length - 3f)) * (f ? 1f : -1f)); if (v > bd) { bd = v; b = o; bf = f; }
                }
                return (b, bf);
            }
            float Open(int ei, int j, bool fwd, out float most)
            {
                float went = 0f; int guard = 0; most = 0f;
                while (true)
                {
                    j += fwd ? 1 : -1; went += 1f; if (went > PinchReach) return -1f;
                    if (j < 0 || j >= gap[ei].Length) { var o = On(ei, fwd); if (o.e < 0 || ++guard > 12) return -1f; ei = o.e; fwd = o.fwd; j = fwd ? 0 : gap[ei].Length - 1; went -= 1f; }
                    float g = gap[ei][j]; if (float.IsNaN(g)) return -1f; most = Mathf.Max(most, g); if (g > PinchOpen) return went;
                }
            }
            // how far they stay together that way, and how far apart they stand at most in the 30 m after
            float Shut(int ei, int j, bool fwd, out float wide)
            {
                float went = 0f, shut = -1f; int guard = 0; wide = 0f;
                while (went < 2f * PinchReach)
                {
                    j += fwd ? 1 : -1; went += 1f; if (j < 0 || j >= gap[ei].Length) { var o = On(ei, fwd); if (o.e < 0 || ++guard > 12) break; ei = o.e; fwd = o.fwd; j = fwd ? 0 : gap[ei].Length - 1; went -= 1f; }
                    float g = gap[ei][j]; if (float.IsNaN(g)) break; if (shut < 0f && g > PinchMax) shut = went; if (g < wide - 0.3f) break; wide = Mathf.Max(wide, g);
                }
                return shut < 0f ? went : shut;
            }
            var rows = new StringBuilder("edge\ts0\ts1\tstreet\tx\tz\tclass\trace\tleast\tback_m\ton_m\tnode_a\tnode_b\tkind\tclosed\twide_back\twide_on\n"); int places = 0, onRace = 0; float metres = 0f; var seen = new List<(Vector2 p, string name)>(); var hit = new List<string>(); var names = new SortedDictionary<string, int>();
            for (int i = 0; i < ne; i++)
            {
                if (gap[i] == null) continue; var e = map.edges[i];
                for (int j = 0; j < gap[i].Length; j++)
                {
                    if (float.IsNaN(gap[i][j]) || gap[i][j] >= PinchMax) continue; int k = -1, at = j; float least = 9f, back = 0f, on = 0f, closed = 0f, wide0 = 0f, wide1 = 0f;
                    for (int q = j; q < gap[i].Length && gap[i][q] < PinchMax; q++) { k = q; float m0 = Open(i, q, false, out _), m1 = Open(i, q, true, out _); if (m0 < 0f || m1 < 0f) continue; metres += 1f; if (gap[i][q] < least) { least = gap[i][q]; at = q; back = m0; on = m1; closed = Shut(i, q, false, out wide0) + Shut(i, q, true, out wide1); } }
                    int first = j; j = Mathf.Max(j, k); if (least > 5f) continue; var p = pt[i][at]; bool had = false; foreach (var o in seen) if (o.name == e.name && (o.p - p).sqrMagnitude < 100f) { had = true; break; } if (had) continue;
                    seen.Add((p, e.name)); places++; bool r = race.TryGetValue(i, out string rid); if (r) { onRace++; hit.Add($"{rid} e{i} {LgRoad(e)} ({p.x:0}, {p.y:0})"); } string nm = LgRoad(e); names.TryGetValue(nm, out int c); names[nm] = c + 1;
                    rows.Append(i).Append('\t').Append((from[i] + first).ToString("0", LgInv)).Append('\t').Append((from[i] + k).ToString("0", LgInv)).Append('\t').Append(nm).Append('\t').Append(p.x.ToString("0.0", LgInv)).Append('\t').Append(p.y.ToString("0.0", LgInv)).Append('\t').Append(e.cls).Append('\t').Append(r ? rid : "0")
                        .Append('\t').Append(least.ToString("0.00", LgInv)).Append('\t').Append(back.ToString("0", LgInv)).Append('\t').Append(on.ToString("0", LgInv)).Append('\t').Append(e.a).Append('\t').Append(e.b).Append('\t').Append(e.oneway ? "beside an island" : "two-way").Append('\t').Append(closed.ToString("0", LgInv)).Append('\t').Append(wide0.ToString("0.0", LgInv)).Append('\t').Append(wide1.ToString("0.0", LgInv)).Append('\n');
                    if (lgFails != null) lgFails.Add(new LgFail { cls = "PINCH", sub = "two yellow lines meet and part again", edge = i, node = from[i] + at < 0.5f * e.length ? e.a : e.b, s = from[i] + at, s1 = from[i] + k, x = p.x, z = p.y, measure = least, limit = PinchMax, unit = "m",
                                                                  what = $"the two yellow lines of {nm} stand {least:0.00} m apart at s {from[i] + at:0} of e{i} and more than {PinchOpen:0.0} m apart {back:0} m before and {on:0} m past it" });
                }
            }
            File.WriteAllText(Path.Combine(root, "city_pinch.tsv"), rows.ToString());
            { var b = new StringBuilder("edge\tnode_a\tnode_b\tstreet\trace\n"); foreach (int i in LineModel.YellowApartRoads.OrderBy(q => q)) { var e = map.edges[i]; b.Append(i).Append('\t').Append(e.a).Append('\t').Append(e.b).Append('\t').Append(LgRoad(e)).Append('\t').Append(race.TryGetValue(i, out string rr) ? rr : "0").Append('\n'); } File.WriteAllText(Path.Combine(root, "city_yellowapart.tsv"), b.ToString()); }
            Line($"PINCH (the whole city, whatever the run's scope): the two yellow lines of a road closer than {PinchMax:0.0} m and more than {PinchOpen:0.0} m apart within {PinchReach:0} m on both sides: {places} places, {metres:0} m, race routes {onRace}");
            foreach (var h in hit) Line("  PINCH race route " + h);
            Line("  PINCH by street: " + string.Join(", ", names.OrderByDescending(q => q.Value).Take(16).Select(q => q.Key + " " + q.Value)));
        }

        static string YpEase(LineModel.Ease z) => $"side {z.side} {(z.fromA ? "A" : "B")} dw {z.dw:0.00} len {z.len:0.0} d0 {z.d0:0.0} span {z.span:0.0} hold {z.hold:0.0} narrow {z.narrow}{(z.shift ? " shift" : "")}{(z.relay ? " relay" : "")}{(z.aux ? " aux" : "")}{(z.centreOnly ? " centre" : "")}{(z.widen ? " widen" : "")}{(z.measure ? " measure" : "")}{(z.prof != null ? " prof" + z.prof.Length : "")} tag {z.tag}";
    }
}

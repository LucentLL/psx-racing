using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>(LANES-10) What is DRAWN, for two questions no profile name answers.
        /// PSX_LR_ROWS (edge, s per line; a photographed stretch's stations) -> PSX_LR_OUT: the lines of the edge there, its pavement's
        /// edges and the lanes a ramp or a bay adds beside its own, so a road's lanes are counted as the driver sees them.
        /// PSX_LR_HALVES: every place where the two halves of one road lie over each other by more than PSX_LR_OVER metres (0.3) of
        /// pavement, a row per pair of pieces, with the metres in the open road and those inside a junction's or a split's own area.</summary>
        public static void RunLaneRows()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string rows = Environment.GetEnvironmentVariable("PSX_LR_ROWS"), outf = Environment.GetEnvironmentVariable("PSX_LR_OUT"), halves = Environment.GetEnvironmentVariable("PSX_LR_HALVES");
            float over = float.TryParse(Environment.GetEnvironmentVariable("PSX_LR_OVER"), NumberStyles.Float, inv, out float ov) ? ov : 0.3f;
            var go = new GameObject("~cityLR");
            try
            {
                string easesOf = Environment.GetEnvironmentVariable("PSX_LR_EASES") ?? "";
                if (easesOf.Length > 0) CityMeshes.ZoneTraceEdges = new HashSet<int>(easesOf.Split(',').Select(w => int.TryParse(w, out int v) ? v : -1));
                bool painted = Environment.GetEnvironmentVariable("PSX_LR_PAINTED") == "1"; if (painted) { CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); }
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var t = world.NodeTrims; if (painted) CityMeshes.EnsureMarks(map, t);
                string Kind(CityMap.Edge e, float s, int k, int kind) { var ms = painted ? CityMeshes.MarksOf(e.index) : null; if (ms != null) foreach (var m in ms) if (m.k == k && s >= m.s0 && s <= m.s1) { if (m.style == CityMeshes.MkOff) return "x"; if (m.style == CityMeshes.MkLS) return "5"; if (m.style == CityMeshes.MkDW && m.what == CityMeshes.StripOpens) return "4"; if (m.style == CityMeshes.MkYS) return "2"; } return kind.ToString(); }   // x not painted, 5 solid white
                CityMeshes.SurfaceTrims(map, t);
                if (!string.IsNullOrEmpty(rows) && !string.IsNullOrEmpty(outf))
                {
                    var sb = new StringBuilder("edge\ts\tin\tminus\tplus\tauxL\tauxR\tlines\tpocket\tnx\tnz\n"); var at = new List<LineModel.LineAt>(16); int n = 0;
                    foreach (var l in File.ReadLines(rows))
                    {
                        var q = l.Split('\t'); if (q.Length < 2 || !int.TryParse(q[0], out int ei) || ei < 0 || ei >= map.edges.Length || !float.TryParse(q[1], NumberStyles.Float, inv, out float s)) continue;
                        var e = map.edges[ei]; var lay = LineModel.LayoutOf(e); LineModel.LinesAt(e, s, at); LineModel.Extents(e, s, out float mM, out float mP); var nL = CityMeshes.SectionForTools(map, t, e, s < 0.15f ? 0f : s > e.length - 0.15f ? e.length : s);
                        bool inside = s < t.atA[ei] || s > e.length - t.atB[ei];
                        sb.Append(string.Format(inv, "{0}\t{1:0.0}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7}\t{8}\t{9:0.00000}\t{10:0.00000}\n", ei, s, inside ? 1 : 0, mM, mP, LineModel.AuxWidth(e, s, 1), LineModel.AuxWidth(e, s, -1),
                                                (e.lsFlags & 1) == 0 ? "-" : string.Join(" ", at.Select(a => string.Format(inv, "{0:0.00}:{1}", a.lat, Kind(e, s, a.k, lay.kind[a.k])))),
                                                s < CityMeshes.CentrePocketM(e, true) ? "a" : s > e.length - CityMeshes.CentrePocketM(e, false) ? "b" : "-", nL.x, nL.y)); n++;
                    }
                    File.WriteAllText(outf, sb.ToString()); log.AppendLine($"[LR] {n} stations read"); log.AppendLine($"[LR] roads that start with fewer lanes: {LineModel.NarrowLaid} laid, {LineModel.NarrowJoint} at a joint (not laid), {LineModel.NarrowNoRoom} with no row or no room, {LineModel.NarrowOwn} own start at a joint of the same width");
                }
                // every taper on the pieces asked for (PSX_LR_EASES: edge,edge ...): what narrows or moves their lanes
                if (easesOf.Length > 0) log.AppendLine("[LR] merge zones:\n" + CityMeshes.ZoneTrace);
                foreach (var w in easesOf.Split(','))
                {
                    if (!int.TryParse(w, out int xi) || xi < 0 || xi >= map.edges.Length) continue; var x = map.edges[xi];
                    log.AppendLine(string.Format(inv, "[LR] e{0} '{1}' {2} {3:0} m plus {4:0.00} minus {5:0.00}", xi, x.name, RoadProfiles.All[x.profile].key, x.length, x.lmPlus, x.lmMinus));
                    if (x.lmEase != null) foreach (var z in x.lmEase)
                        log.AppendLine(string.Format(inv, "[LR]    {0} side {1} dw {2:0.00} len {3:0} hold {4:0} from {5} d0 {6:0} to {7}{8}{9}{10}{11}{12}{13}", z.shift ? "shift" : z.relay ? "relay" : z.aux ? "aux" : "ease", z.side, z.dw, z.len, z.hold, z.fromA ? "a" : "b", z.d0, z.narrow >= 0 && z.narrow < RoadProfiles.Count ? RoadProfiles.All[z.narrow].key : "-", z.widen ? " widen" : "", z.measure ? " measure" : "", z.centreOnly ? " centre" : "", z.prof != null ? " prof" : "", z.aux ? string.Format(inv, " aux w {0:0.00} zone {1}", z.auxW, z.auxZone) : "", z.tag != 0 ? " tag" : ""));
                }
                // the bays the game lays inside a carriageway, for the plan's builder: edge, s, metres
                string bays = Environment.GetEnvironmentVariable("PSX_LR_BAYIN");
                if (!string.IsNullOrEmpty(bays))
                {
                    var sb = new StringBuilder("edge\ts\tbay_in\tbay_out\n"); int nb = 0;
                    foreach (var e in map.edges)
                    {
                        if (!e.oneway || e.link || e.roundabout || e.a == e.b || string.IsNullOrEmpty(e.name)) continue; bool any = false;
                        for (float s = 0f; s <= e.length; s += 4f) { float w = LineModel.AuxWidth(e, s, 1), wo = LineModel.AuxWidth(e, s, -1); if (w > 0.05f || wo > 0.05f) { sb.Append(string.Format(inv, "{0}\t{1:0}\t{2:0.00}\t{3:0.00}\n", e.index, s, w, wo)); any = true; } }
                        if (any) nb++;
                    }
                    File.WriteAllText(bays, sb.ToString()); log.AppendLine($"[LR] one-way pieces with a lane of the game beside their own: {nb}");
                }
                if (!string.IsNullOrEmpty(halves)) log.AppendLine(LrHalves(map, t, over, halves));
                string strips = Environment.GetEnvironmentVariable("PSX_LR_STRIPS"); if (!string.IsNullOrEmpty(strips)) File.WriteAllText(strips, CityMeshes.SpStripList(map, t));   // (LANES 12-25) the lines on every surveyed patch
                string parts = Environment.GetEnvironmentVariable("PSX_LR_PARTS"); if (!string.IsNullOrEmpty(parts)) File.WriteAllText(parts, CityMeshes.SfList(map, t));   // (LANES 12-25) every place where a road parts
                string cars = Environment.GetEnvironmentVariable("PSX_LR_TRAFFIC");   // (LANES 12-25) list;out: the traffic's lanes beside the painted ones, for the pieces of the list
                if (!string.IsNullOrEmpty(cars)) { var q9 = cars.Split('|'); var es = new HashSet<int>(); foreach (var l9 in File.ReadLines(q9[0])) if (int.TryParse(l9.Split('\t', ' ')[0], out int e9)) es.Add(e9); var tr9 = CityTraffic.ForAudit(map, t); File.WriteAllLines(q9[1], tr9.LanesForAudit(es)); UnityEngine.Object.DestroyImmediate(tr9.gameObject); }
                string ways = Environment.GetEnvironmentVariable("PSX_LR_WAYS");   // (LANES 145) list|out: for the pieces of the list every lane the traffic drives, its ways through the junctions at their ends and where it stops, as lines of places
                if (!string.IsNullOrEmpty(ways))
                {
                    var q9 = ways.Split('|'); var es = new HashSet<int>(); foreach (var l9 in File.ReadLines(q9[0])) if (int.TryParse(l9.Split('\t', ' ')[0], out int e9)) es.Add(e9); var tr9 = CityTraffic.ForAudit(map, t); var wl = new List<string>(); var ns = new HashSet<int>();
                    string Pts(List<Vector2> p) { var b9 = new System.Text.StringBuilder(); foreach (var v in p) b9.Append(' ').Append(v.x.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(v.y.ToString("0.00", CultureInfo.InvariantCulture)); return b9.ToString(); }
                    foreach (int ei in es) { ns.Add(map.edges[ei].a); ns.Add(map.edges[ei].b); tr9.LanesForAudit(map.edges[ei], 1f, (d, i, p) => wl.Add($"L {ei} {d} {i}" + Pts(p))); }
                    foreach (int n in ns) tr9.WaysForAudit(n, (e1, d1, e2, d2, l1, l2, p) => { if (es.Contains(e1) || es.Contains(e2)) wl.Add($"W {n} {e1} {e2} {l1} {l2}" + Pts(p)); });
                    foreach (var s9 in tr9.StopsForAudit()) { var f9 = s9.Split(' '); int k9 = int.Parse(f9[1]); if (!es.Contains(k9 >> 1)) continue; var e9 = map.edges[k9 >> 1]; float at = float.Parse(f9[2], CultureInfo.InvariantCulture); wl.Add($"S {k9 >> 1} {((k9 & 1) == 1 ? 1 : -1)} {f9[3]}" + Pts(new List<Vector2> { e9.PointAt(at), e9.PointAt(at) + e9.TangentAt(at) })); }
                    File.WriteAllLines(q9[1], wl); UnityEngine.Object.DestroyImmediate(tr9.gameObject);
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Debug.Log(log.ToString()); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static string LrHalves(CityMap map, CityMeshes.Trims t, float over, string file)
        {
            var inv = CultureInfo.InvariantCulture; const float Step = 2f, Cell = 40f; var cells = new Dictionary<long, List<(int e, float s, Vector2 p, Vector2 u)>>();
            long Key(float x, float z) => ((long)Mathf.FloorToInt(x / Cell) << 32) ^ (uint)Mathf.FloorToInt(z / Cell);
            bool Half(CityMap.Edge e) => e.oneway && !e.link && !e.roundabout && e.a != e.b && !string.IsNullOrEmpty(e.name);
            foreach (var e in map.edges)
            {
                if (!Half(e)) continue;
                for (float s = 0f; s <= e.length; s += Step) { var p = e.PointAt(s); long k = Key(p.x, p.y); if (!cells.TryGetValue(k, out var L)) cells[k] = L = new List<(int, float, Vector2, Vector2)>(); L.Add((e.index, s, p, e.TangentAt(s))); }
            }
            // a node where the two halves leave the undivided road (or meet again) without a junction's own pavement
            var laps = new StringBuilder("edge\ts\tother\tover_m\n");
            var pairs = new SortedDictionary<long, (float open, float inJ, float most, float mostOpen, float at)>(); var cut = new Dictionary<long, float>(); var runs = new Dictionary<long, List<float>>(); var where = new Dictionary<long, string>(); int looked = 0; float lookedM = 0f;
            // does the overlap of branch x with host h run without a break from x's end (a or b) to s, and stop before x's other end?
            bool Run(CityMap.Edge x, CityMap.Edge h, float s, bool fromA)
            {
                float Lap(float q)
                {
                    var p = x.PointAt(q); var u = x.TangentAt(q); var nl = new Vector2(-u.y, u.x); LineModel.ExtentsAlongOsm(x, q, out _, out float eP); var c = p + nl * eP; float bd = float.MaxValue, hs = 0f;
                    for (float w = 0f; w <= h.length; w += 1f) { float dd = (h.PointAt(w) - c).sqrMagnitude; if (dd < bd) { bd = dd; hs = w; } }
                    var hu = h.TangentAt(hs); LineModel.ExtentsAlongOsm(h, hs, out _, out float hP); var hp = h.PointAt(hs); if (Mathf.Abs(Vector2.Dot(c - hp, hu)) > 4f) return -1f; return hP - Vector2.Dot(c - hp, new Vector2(-hu.y, hu.x));
                }
                float far = -1f;                                                         // how far from its end the two lie over each other
                long rk = ((long)x.index << 32) | (uint)(h.index * 2 + (fromA ? 1 : 0));
                if (!runs.TryGetValue(rk, out var got)) { far = 0f; for (float q = 0f; q <= x.length; q += Step) { if (Lap(fromA ? q : x.length - q) <= over) break; far = q; } runs[rk] = got = new List<float> { far }; }
                far = got[0]; float d = fromA ? s : x.length - s;
                return d <= far + Step && far < 0.8f * x.length;
            }
            foreach (var e in map.edges)
            {
                if (!Half(e)) continue; bool any = false;
                for (float s = 0.5f * Step; s < e.length; s += Step)
                {
                    LineModel.ExtentsAlongOsm(e, s, out _, out float eP); var p = e.PointAt(s); var u = e.TangentAt(s); var nl = new Vector2(-u.y, u.x); var c = p + nl * eP;
                    float best = float.MaxValue; int bo = -1; float bs = 0f; Vector2 bp = default, bu = default;
                    for (int gx = -1; gx <= 1; gx++) for (int gz = -1; gz <= 1; gz++)
                    {
                        if (!cells.TryGetValue(Key(p.x + gx * Cell, p.y + gz * Cell), out var L)) continue;
                        foreach (var q in L)
                        {
                            if (q.e == e.index) continue; var d = q.p - p; float dd = d.sqrMagnitude; if (dd >= best || dd > 900f) continue;
                            if (Vector2.Dot(q.u, u) > -0.7f || Vector2.Dot(d, nl) < -0.5f || map.edges[q.e].name != e.name) continue;
                            best = dd; bo = q.e; bs = q.s; bp = q.p; bu = q.u;
                        }
                    }
                    if (bo < 0) continue; any = true; lookedM += Step;
                    var o = map.edges[bo]; var ol = new Vector2(-bu.y, bu.x); float along = Vector2.Dot(c - bp, bu); if (Mathf.Abs(along) > 4f) continue;
                    LineModel.ExtentsAlongOsm(o, bs, out _, out float oP); float lap = oP - Vector2.Dot(c - bp, ol);      // how far this half's inner edge reaches over the other's
                    if (lap <= over) continue;
                    bool inJ = s < t.atA[e.index] || s > e.length - t.atB[e.index] || bs < t.atA[bo] || bs > o.length - t.atB[bo];
                    long k = ((long)Mathf.Min(e.index, bo) << 32) | (uint)Mathf.Max(e.index, bo);
                    // at a fork one ribbon is cut along the other from the node on (Trims.branchA / branchB: the host): no double pavement
                    // as far as the cut goes, and it goes as far as the two lie over each other without a break
                    if (!inJ && ((t.branchA[e.index] == bo && Run(e, o, s, true)) || (t.branchB[e.index] == bo && Run(e, o, s, false)) || (t.branchA[bo] == e.index && Run(o, e, bs, true)) || (t.branchB[bo] == e.index && Run(o, e, bs, false)))) { cut.TryGetValue(k, out float cv); cut[k] = cv + 0.5f * Step; continue; }
                    pairs.TryGetValue(k, out var v);
                    if (!inJ) laps.Append(string.Format(inv, "{0}\t{1:0.0}\t{2}\t{3:0.00}\n", e.index, s, bo, lap));
                    if (inJ) v.inJ += 0.5f * Step; else { v.open += 0.5f * Step; if (lap > v.mostOpen)
                    {
                        v.mostOpen = lap; v.at = s;
                        // each half where they lie deepest: its inner edge off its own map line, and what a ramp or a bay adds inside and outside
                        string Half2(CityMap.Edge q, float w) { LineModel.ExtentsAlongOsm(q, w, out float qM, out float qP); LineModel.Extents(q, w, out float rM, out float rP); return string.Format(inv, "e{0} s {1:0} inner {2:0.00} outer {3:0.00} (ribbon {4:0.00} {5:0.00}) bay in {6:0.00} out {7:0.00}", q.index, w, qP, qM, rP, rM, LineModel.AuxWidth(q, w, 1), LineModel.AuxWidth(q, w, -1)); }
                        where[k] = string.Format(inv, "{0} | {1} | lines {2:0.00} apart", Half2(e, s), Half2(o, bs), Mathf.Abs(Vector2.Dot(bp - p, nl)));
                    } }
                    v.most = Mathf.Max(v.most, lap); pairs[k] = v;
                }
                if (any) looked++;
            }
            var sb = new StringBuilder("edge\tother\tname\tx\tz\topen_m\tmost_open_m\tin_junction_m\tmost_m\tprofile\tprofile_other\tends\tcut_m\tlen\tlen_other\tbranch\twhere\n"); int nOpen = 0; float mOpen = 0f;
            foreach (var kv in pairs.OrderByDescending(k => k.Value.open * k.Value.mostOpen))
            {
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff); var A = map.edges[a]; var B = map.edges[b]; var v = kv.Value; var m = A.PointAt(0.5f * A.length); if (v.open > 0f) { nOpen++; mOpen += v.open; }
                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0}\t{6:0.00}\t{7:0}\t{8:0.00}\t{9}\t{10}\t{11}\t{12:0}\t{13:0}\t{14:0}\t{15}\t{16}\n", a, b, A.name, m.x, m.y, v.open, v.mostOpen, v.inJ, v.most, RoadProfiles.All[A.profile].key, RoadProfiles.All[B.profile].key,
                                        (A.a == B.b ? 1 : 0) + (A.b == B.a ? 1 : 0), cut.TryGetValue(kv.Key, out float cm) ? cm : 0f, A.length, B.length, string.Join(",", new[] { t.branchA[a], t.branchB[a], t.branchA[b], t.branchB[b] }), where.TryGetValue(kv.Key, out var wh) ? wh : "-"));
            }
            File.WriteAllText(file, sb.ToString());
            string lapf = Environment.GetEnvironmentVariable("PSX_LR_LAPS"); if (!string.IsNullOrEmpty(lapf)) File.WriteAllText(lapf, laps.ToString());   // the same, place by place
            return string.Format(inv, "[LR] halves of one road: {0} pieces with the other half beside them, {1:0.0} km; over each other by more than {2:0.0} m of pavement outside a junction: {3} pairs, {4:0} m; pairs with any overlap {5}; forks where one ribbon is cut along the other {6}, {7:0} m", looked, lookedM / 1000f, over, nOpen, mOpen, pairs.Count, cut.Count, cut.Values.Sum());
        }
    }
}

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
    /// <summary>
    /// RAMP FORKS, ROUND 2 (12-06): THE PROOF DRIVER of PSX_CITY_FORKS2 (the arrows at ramp splits, the nose fillet).
    ///   -executeMethod PSXRacing.EditorTools.CityForks2Proof.RunPlaces   (-nographics is fine)
    ///       ONE editor, the switch off then on (trims, zones and marks built afresh each time): writes
    ///       forks2_places.tsv (the places by rule: the owner's fork from 60 m and 38 m and from above; every 30th
    ///       ramp / aux zone in stored order; every (count / 10)th signalised approach that keeps a turn arrow),
    ///       forks2_zones.tsv (every zone: the outer edge's turn at N, the fillet or why not), forks2_counts.txt
    ///       (arrows taken out / kept, fillets laid / left, the lane + pavement hash off and on, and every station
    ///       whose numbers moved, each checked against the fillets).
    ///   -executeMethod PSXRacing.EditorTools.CityForks2Proof.RunCost   (-nographics is fine)
    ///       tile build ms and road triangles, OFF | ON, on 12 tiles of filleted zones (every Nth in stored order).
    /// The frames: CityForkLinesProof.RunShots with PSX_FL_PLACES = forks2_places.tsv, PSX_CITY_FORKS2 = 0 / 1.
    /// </summary>
    public static class CityForks2Proof
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Root => Directory.GetParent(Application.dataPath).FullName;

        static string RowAt(string id, CityMap.Edge e, float s, int dir, string kind, float half, float back = 0f, float aim = float.NaN)
        {
            s = Mathf.Clamp(s, 0f, e.length);
            var p = e.PointAt(s); var tg = e.TangentAt(s) * dir;
            string tail = back > 0f ? string.Format(Inv, "\t{0:0}", back) + (float.IsNaN(aim) ? "" : string.Format(Inv, "\t{0:0.00}", aim)) : "";
            return string.Format(Inv, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.0}\t{5}\t{6:0}\t\t{7}\t{8:0.0000}\t{9:0.0000}{10}\n", id, p.x, p.y, e.index, s, dir, half, kind, tg.x, tg.y, tail);
        }

        /// <summary>A zone's row at its nose N, the eye coming along the host toward it (a merge: along the host too,
        /// so the outer edge's curve is in view from the zone arm's side).</summary>
        static string ZoneRow(CityMap map, string id, CityMeshes.MergeZone z, string kind, float half = 36f, float back = 0f, float aim = float.NaN)
        {
            string what = $"{kind} zone {(z.merge ? "merge" : "split")} {z.style}{z.k} n{z.node} host e{z.host} branch e{z.branch} turn {z.filTheta:0.0} R {z.filR:0} T {z.filT:0.0} off {z.filD:0.00}{(z.filSkip != null ? " LEFT: " + z.filSkip : "")}";
            if (!z.HostAt(map, z.D, out var H, out float s, out _) || !z.HostAt(map, Mathf.Max(0f, z.D - 1f), out var H0, out float s0, out _)) return "";
            int dir = H0 == H ? (s >= s0 ? 1 : -1) : (H.a == z.node ? 1 : -1);
            if (z.merge) dir = -dir;           // a merge: the host's traffic comes from the zone arm toward the node
            if (H.oneway) dir = 1;             // a one-way: its points run in its travel
            return RowAt(id, H, s, dir, what, half, back, aim);
        }

        struct Stn { public float c, lx, ly, xm, xp; }

        static List<Stn> Stations(CityMap map)
        {
            var l = new List<Stn>(240000);
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.length < 0.5f) continue;
                for (int q = 0; q <= 8; q++)
                {
                    float s = e.length * q / 8f;
                    var lp = LineModel.LanePoint(e, s);
                    LineModel.Extents(e, s, out float xm, out float xp);
                    l.Add(new Stn { c = LineModel.LaneCentre(e, s), lx = lp.x, ly = lp.y, xm = xm, xp = xp });
                }
            }
            return l;
        }

        static string Hash(List<Stn> st, bool lanesOnly)
        {
            ulong h = 1469598103934665603UL;
            void Mix(float v) { unchecked { h ^= (ulong)(long)Mathf.RoundToInt(v * 10000f); h *= 1099511628211UL; } }
            foreach (var x in st) { Mix(x.c); Mix(x.lx); Mix(x.ly); if (!lanesOnly) { Mix(x.xm); Mix(x.xp); } }
            return h.ToString("X16");
        }

        public static void RunPlaces()
        {
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                // ---- OFF
                LineModel.Forks2On = false; LineModel.NoseFilletOn = false;
                var t0 = CityMeshes.ComputeTrims(map);
                CityMeshes.EnsureMarks(map, t0);
                var m0 = CityMeshes.MarkStats;
                int groupsOff = m0.groups, exitOffKept = m0.f2ExitKept.Count, turnOffKept = m0.f2TurnKept.Count, nodesOffKept = m0.f2NodesKept.Count;
                var keptOff = new HashSet<long>(m0.f2TurnKept); keptOff.UnionWith(m0.f2ExitKept);
                var stOff = Stations(map);
                string hOff = Hash(stOff, false), hOffLanes = Hash(stOff, true);
                // ---- ON
                LineModel.Forks2On = true; LineModel.NoseFilletOn = true;
                var t1 = CityMeshes.ComputeTrims(map);
                CityMeshes.EnsureMarks(map, t1);
                var m1 = CityMeshes.MarkStats;
                var stOn = Stations(map);
                string hOn = Hash(stOn, false), hOnLanes = Hash(stOn, true);
                // the stations that moved, each against the fillets
                var filEdges = new HashSet<int>();
                foreach (var e in map.edges)
                    if (e.lmEase != null)
                        foreach (var q in e.lmEase)
                            if ((q.aux && q.auxFilT > 0f) || (q.widen && q.tag == LineModel.NoseFilletTag)) filEdges.Add(e.index);
                int movedLane = 0, movedPave = 0, movedPaveFil = 0, idx = 0; float worstPave = 0f;
                var unexplained = new List<string>();
                foreach (var e in map.edges)
                {
                    if (e.a == e.b || e.length < 0.5f) continue;
                    for (int q = 0; q <= 8; q++, idx++)
                    {
                        var a = stOff[idx]; var b = stOn[idx];
                        bool lane = Mathf.Abs(a.c - b.c) > 1e-4f || Mathf.Abs(a.lx - b.lx) > 1e-4f || Mathf.Abs(a.ly - b.ly) > 1e-4f;
                        bool pave = Mathf.Abs(a.xm - b.xm) > 1e-4f || Mathf.Abs(a.xp - b.xp) > 1e-4f;
                        if (lane) { movedLane++; if (unexplained.Count < 20) unexplained.Add($"LANE e{e.index} q{q} centre {a.c:0.000} -> {b.c:0.000}, point ({a.lx:0.00},{a.ly:0.00}) -> ({b.lx:0.00},{b.ly:0.00}); zone cut {CityMeshes.ZoneCutsOf(e.index) != null}, measured {JunctionMeasures.Fed.Contains(e.index)}, fillet edge {filEdges.Contains(e.index)}"); }
                        if (pave)
                        {
                            movedPave++;
                            float d = Mathf.Max(b.xm - a.xm, b.xp - a.xp, a.xm - b.xm, a.xp - b.xp);
                            worstPave = Mathf.Max(worstPave, d);
                            bool grew = b.xm >= a.xm - 1e-4f && b.xp >= a.xp - 1e-4f;
                            if (filEdges.Contains(e.index) && grew) movedPaveFil++;
                            else if (unexplained.Count < 20) unexplained.Add($"PAVE e{e.index} q{q} {a.xm:0.000}/{a.xp:0.000} -> {b.xm:0.000}/{b.xp:0.000}");
                        }
                    }
                }
                // ---- the zones
                var zs = CityMeshes.Zones.Where(z => !z.bay).ToList();
                var zt = new StringBuilder("idx\tid\tnode\tkind\tstyle\tk\thost\tbranch\tx\tz\ttheta_centre\tturn_outer\tR\tT\toff_at_N\tleft\n");
                for (int i = 0; i < zs.Count; i++)
                {
                    var z = zs[i];
                    zt.Append(string.Format(Inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12:0}\t{13:0.0}\t{14:0.00}\t{15}\n",
                        i, z.id, z.node, z.merge ? "merge" : "split", z.style, z.k, z.host, z.branch, z.endOuter.x, z.endOuter.y, z.theta, z.filTheta, z.filR, z.filT, z.filD, z.filSkip ?? ""));
                }
                File.WriteAllText(Path.Combine(Root, "forks2_zones.tsv"), zt.ToString());
                int kinkCentre = zs.Count(z => z.theta > 2f), kinkOuter = zs.Count(z => z.filTheta > 2f), made = zs.Count(z => z.filT > 0f);
                int kinkLeft = zs.Count(z => z.filTheta > 2f && z.filT <= 0f);
                // ---- the places
                var sb = new StringBuilder("id\tx\tz\tedge\ts\tdir\thalf\tviews\tkind\tupx\tupz\tback\taim\n");
                var own = CityMeshes.Zones.FirstOrDefault(z => z.node == 236 && !z.bay);
                if (own != null)
                {
                    sb.Append(ZoneRow(map, "own_n236_60", own, "owner 12-05 ramp fork, 60 m before", 36f, 60f));
                    sb.Append(ZoneRow(map, "own_n236_38", own, "owner 12-05 ramp fork, 38 m before", 36f, 38f));
                }
                int nz = 0;
                for (int i = 0; i < zs.Count; i += 30) { sb.Append(ZoneRow(map, "z" + i, zs[i], "every 30th")); nz++; }
                // ten signalised approaches whose turn-only lanes keep their arrow + ONLY (every (count / 10)th, edge order)
                var sig = new List<long>();
                foreach (long key in m1.f2TurnKept.OrderBy(k => k))
                {
                    var e = map.edges[(int)(key >> 1)]; bool fwd = (key & 1) != 0; int nd = fwd ? e.b : e.a;
                    if (CitySignals.ControlAt(map, t1, nd, -1, -1, out _) == 4) sig.Add(key);
                }
                int stepS = Mathf.Max(1, sig.Count / 10), ns = 0;
                var sigIds = new List<string>();
                for (int i = 0; i < sig.Count && ns < 10; i += stepS, ns++)
                {
                    var e = map.edges[(int)(sig[i] >> 1)]; bool fwd = (sig[i] & 1) != 0; int nd = fwd ? e.b : e.a;
                    float s = fwd ? Mathf.Max(0f, e.length - 12f) : Mathf.Min(e.length, 12f);
                    string id = "sig_e" + e.index;
                    sb.Append(RowAt(id, e, s, fwd ? 1 : -1, $"signalised approach e{e.index} '{e.name}' into n{nd}, turn arrows must stay", 24f));
                    sigIds.Add(id);
                }
                File.WriteAllText(Path.Combine(Root, "forks2_places.tsv"), sb.ToString());
                // ---- the owner's fork, as the model has it
                var ownTxt = new StringBuilder();
                if (own != null)
                {
                    ownTxt.Append($"owner's fork n236: zone {own.id} {(own.merge ? "merge" : "split")} {own.style}{own.k} host e{own.host} branch e{own.branch} D {own.D:0.0}; outer edge turn {own.filTheta:0.0} deg, R {own.filR:0} m, T {own.filT:0.0} m, offset at N {own.filD:0.00} m{(own.filSkip != null ? ", LEFT: " + own.filSkip : "")}\n");
                    foreach (int ei in map.nodeEdges[236])
                    {
                        var l = CityMeshes.MarksOf(ei);
                        int g = l == null ? 0 : l.Count(m => m.style == 6);
                        ownTxt.Append($"  e{ei}: glyph groups {g}{(l == null ? "" : " " + string.Join(", ", l.Where(m => m.style == 6).Select(m => $"'{m.what}' s {m.s0:0}-{m.s1:0}")))}\n");
                    }
                }
                // ---- the counts
                var keptOn = new HashSet<long>(m1.f2TurnKept); keptOn.UnionWith(m1.f2ExitKept);
                int lost = keptOff.Count(k => !keptOn.Contains(k));
                log.Append("RAMP FORKS ROUND 2 (PSX_CITY_FORKS2), one editor, the switch off then on\n");
                log.Append($"ARROWS: groups laid OFF {groupsOff} | ON {m1.groups}; arrow + ONLY groups the rule took out {m1.f2GroupsDropped} ({m1.f2TurnDropped.Count} turn-only approaches + {m1.f2ExitDropped.Count} exit-only lanes) at {m1.f2NodesDropped.Count} nodes;\n");
                log.Append($"        approaches that keep them: turn-only {m1.f2TurnKept.Count} (OFF {turnOffKept}), exit-only {m1.f2ExitKept.Count} (OFF {exitOffKept}), at {m1.f2NodesKept.Count} nodes (OFF {nodesOffKept}); approaches with arrows OFF that lost them ON {lost}; signalised approaches keeping turn arrows {sig.Count}\n");
                log.Append($"NOSE: {zs.Count} ramp / aux zones (no turn bays); the outer edge turns over 2 deg at N: {kinkOuter} (round 1's centre-line measure: {kinkCentre}); fillets laid {made} (= {CityMeshes.FilMade}); turns over 2 deg left as before {kinkLeft}; worst offset at N {CityMeshes.FilMaxD:0.00} m, longest curve {CityMeshes.FilMaxT:0.0} m; {CityMeshes.FilMs:0} ms\n");
                foreach (var kv in CityMeshes.FilLeft) log.Append($"   left: {kv.Value,4}  {kv.Key}  (e.g. {(CityMeshes.FilLeftAt.TryGetValue(kv.Key, out var at) ? at : "")})\n");
                log.Append($"HASH lanes + pavement (9 stations / edge, {stOn.Count} stations): OFF {hOff} | ON {hOn}; lanes only (centre + lane point): OFF {hOffLanes} | ON {hOnLanes}\n");
                log.Append($"   stations moved ON vs OFF: lane {movedLane}; pavement extents {movedPave}, of them on a filleted edge and only outward {movedPaveFil}; worst move {worstPave:0.000} m\n");
                foreach (var u in unexplained) log.Append("   NOT A FILLET: " + u + "\n");
                log.Append($"PLACES: owner's fork x2 + {nz} of {zs.Count} zones (every 30th) + {ns} of {sig.Count} signalised turn-arrow approaches (every {stepS}th, edge order)\n");
                log.Append(ownTxt);
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Root, "forks2_counts.txt"), log.ToString());
            Debug.Log("[Forks2] " + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static void RunCost()
        {
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                LineModel.Forks2On = true; LineModel.NoseFilletOn = true;
                CityMeshes.ComputeTrims(map);
                var zs = CityMeshes.Zones.Where(z => !z.bay && z.filT > 0f).ToList();
                var tiles = new List<(int x, int z)>();
                int step = Mathf.Max(1, zs.Count / 12);
                for (int i = 0; i < zs.Count && tiles.Count < 12; i += step)
                {
                    var p = zs[i].endOuter;
                    var tk = (Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize));
                    if (!tiles.Contains(tk)) tiles.Add(tk);
                }
                var none = new Dictionary<long, List<CityBuildings.B>>();
                var ms = new Dictionary<bool, float[]>(); var tris = new Dictionary<bool, int[]>();
                float trimsOff = float.MaxValue, trimsOn = float.MaxValue;
                foreach (bool on in new[] { false, true, false, true })
                {
                    LineModel.Forks2On = on; LineModel.NoseFilletOn = on;
                    var sw0 = System.Diagnostics.Stopwatch.StartNew();
                    var t = CityMeshes.ComputeTrims(map);
                    float tm0 = (float)sw0.Elapsed.TotalMilliseconds;
                    if (on) trimsOn = Mathf.Min(trimsOn, tm0); else trimsOff = Mathf.Min(trimsOff, tm0);
                    if (!ms.ContainsKey(on)) { ms[on] = Enumerable.Repeat(float.MaxValue, tiles.Count).ToArray(); tris[on] = new int[tiles.Count]; }
                    for (int pass = 0; pass < 3; pass++)
                        for (int i = 0; i < tiles.Count; i++)
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var tm = CityMeshes.Build(map, t, none, tiles[i].x, tiles[i].z);
                            float e = (float)sw.Elapsed.TotalMilliseconds;
                            if (e < ms[on][i]) ms[on][i] = e;
                            tris[on][i] = tm?.roads != null ? tm.roads.triangles.Length / 3 : 0;
                            if (tm != null)
                                foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.buildings }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                        }
                }
                log.Append($"COST (forks2), {tiles.Count} tiles of filleted zones (every {step}th of {zs.Count}), no buildings, the fastest of 3 passes x 2 rounds a tile:\n");
                log.Append(string.Format(Inv, "  tile build ms   OFF mean {0:0.0} worst {1:0.0} | ON mean {2:0.0} worst {3:0.0}\n", ms[false].Average(), ms[false].Max(), ms[true].Average(), ms[true].Max()));
                log.Append(string.Format(Inv, "  road triangles  OFF mean {0:0} worst {1} | ON mean {2:0} worst {3}\n", tris[false].Average(), tris[false].Max(), tris[true].Average(), tris[true].Max()));
                log.Append(string.Format(Inv, "  trims (whole city, at load) OFF {0:0} ms | ON {1:0} ms (fillets {2:0} ms)\n", trimsOff, trimsOn, CityMeshes.FilMs));
                for (int i = 0; i < tiles.Count; i++)
                    log.Append(string.Format(Inv, "  tile {0},{1}: ms {2:0.0} | {3:0.0}; triangles {4} | {5}\n", tiles[i].x, tiles[i].z, ms[false][i], ms[true][i], tris[false][i], tris[true][i]));
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Root, "forks2_cost.txt"), log.ToString());
            Debug.Log("[Forks2] " + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

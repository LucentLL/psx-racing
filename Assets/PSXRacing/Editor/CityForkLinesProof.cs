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
    /// ROAD FORKS 12-05: THE PROOF DRIVER of the lines where roads merge and split (PSX_CITY_FORKLINES).
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunProbe
    ///       PSX_FL_NODES = "n,n,..." (a fork: the eye on the stem; a merge: on the branch): writes the places list
    ///       forklines_probe.tsv, the line model at each node (forklines_probe.txt: zone, arms, layout, eases, marks,
    ///       the lines at stations away from the node) and the line gate's plan + driver's-seat frames
    ///       (Screenshots\City\linegate, tagged PSX_FL_TAG).
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunPlaces   (-nographics is fine)
    ///       the proof's places by rule (forklines_places.tsv): the owner's fork, the three places of 12-04, every
    ///       30th merge zone in its stored order, ten surface-street forks / lane drops picked the same way.
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunShots
    ///       plan + driver's-seat frames of PSX_FL_PLACES (default forklines_places.tsv) with the switch as the
    ///       environment has it; files &lt;id&gt;_{plan,drive}_&lt;PSX_FL_TAG&gt;.png in Screenshots\City\forklines.
    /// Every tile is built live from this code (no tile cache is read).
    /// </summary>
    public static class CityForkLinesProof
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Tag => Environment.GetEnvironmentVariable("PSX_FL_TAG") ?? (LineModel.ForkLinesOn ? "on" : "off");

        /// <summary>One place row for the shots: the eye rides <paramref name="eyeEdge"/> into the node.</summary>
        static string Row(CityMap map, string id, int node, int eyeEdge, string kind, float half = 36f)
        {
            var e = map.edges[eyeEdge]; var p = map.nodes[node];
            float s = e.b == node ? e.length : 0f; int dir = e.b == node ? 1 : -1;
            return string.Format(Inv, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.0}\t{5}\t{6:0}\t\t{7}\n", id, p.x, p.y, eyeEdge, s, dir, half, kind);
        }

        /// <summary>The edge a driver comes along into a node's fork or merge: the one-way arm that ARRIVES (a
        /// merge: the arriving link / the narrower one); -1 when the node has no arriving one-way arm.</summary>
        static int EyeEdge(CityMap map, int node)
        {
            int best = -1; float bestKey = float.MaxValue;
            foreach (int ei in map.nodeEdges[node])
            {
                var e = map.edges[ei];
                bool arrives = e.oneway ? e.b == node : true;
                if (!arrives || e.a == e.b) continue;
                float key = (e.oneway ? 0f : 1000f) + (e.link ? 0f : 100f) + e.width;
                // a fork has one arriving arm; a merge two: the link, then the narrower
                if (key < bestKey) { bestKey = key; best = ei; }
            }
            return best;
        }

        /// <summary>A place row at a point of an edge (the eye walks back along the travel direction dir).</summary>
        static string RowAt(CityMap map, string id, CityMap.Edge e, float s, int dir, string kind, float half = 36f)
        {
            s = Mathf.Clamp(s, 0f, e.length);
            var p = e.PointAt(s); var tg = e.TangentAt(s) * dir;
            return string.Format(Inv, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.0}\t{5}\t{6:0}\t\t{7}\t{8:0.0000}\t{9:0.0000}\n", id, p.x, p.y, e.index, s, dir, half, kind, tg.x, tg.y);
        }

        /// <summary>A merge zone's row: at its nose N. A split: on the host at N, the eye coming through the node;
        /// a merge: on the ramp where its ribbon ends at N, the eye coming down the ramp.</summary>
        static string ZoneRow(CityMap map, string id, CityMeshes.MergeZone z, string kind)
        {
            string what = $"{kind} zone {(z.merge ? "merge" : "split")} {z.style}{z.k}{(z.bay ? " bay" : "")} n{z.node} host e{z.host} branch e{z.branch}";
            if (z.merge && z.cutEdge >= 0)
            {
                var c = map.edges[z.cutEdge];
                return RowAt(map, id, c, z.sCut, 1, what);
            }
            if (z.HostAt(map, z.D, out var H, out float s, out _) && z.HostAt(map, Mathf.Max(0f, z.D - 1f), out var H0, out float s0, out _))
                return RowAt(map, id, H, s, H0 == H ? (s >= s0 ? 1 : -1) : (H.a == z.node || !H.oneway ? 1 : 1), what);
            int eye = EyeEdge(map, z.node);
            return eye >= 0 ? RowAt(map, id, map.edges[eye], map.edges[eye].b == z.node ? map.edges[eye].length : 0f, map.edges[eye].b == z.node ? 1 : -1, what) : "";
        }

        /// <summary>A node's row: its zone's when it has one, else the node itself, the eye on the arriving arm.</summary>
        static string NodeRow(CityMap map, string id, int n, string kind)
        {
            foreach (var z in CityMeshes.Zones) if (z.node == n && !z.bay) return ZoneRow(map, id, z, kind);
            int eye = EyeEdge(map, n);
            if (eye < 0) return "";
            var e = map.edges[eye];
            return RowAt(map, id, e, e.b == n ? e.length : 0f, e.b == n ? 1 : -1, kind + " n" + n);
        }

        /// <summary>THE PLACES, by rule (no place is picked by eye): the owner's fork (n2913) and the three places of
        /// 12-04 (n561, n4818, n3583); every 30th merge zone that is not a turn bay, in the zone list's stored order
        /// (index 0, 30, 60 ...); five one-way surface-street forks / merges with no zone (3 arms, all one-way, no
        /// arm above primary), every (count / 5)th in node order; five lane drops away from a zone (TAPR records
        /// flagged a drop, not a turn bay, no arm above primary), every (count / 5)th in stored order.</summary>
        public static void RunPlaces()
        {
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map); var st = CityMeshes.MarkStats;   // ONE pass, as the game computes them
                var sb = new StringBuilder("id\tx\tz\tedge\ts\tdir\thalf\tviews\tkind\tupx\tupz\n");
                // the owner's fork: n236, the two-lane ramp from I-485 that splits to I-77 north (left) and south (right)
                sb.Append(NodeRow(map, "own_n236", 236, "owner 12-05 ramp fork"));
                // the same place from where he took his picture (about 22 m before the gore point)
                sb.Append(NodeRow(map, "own_n236_near", 236, "owner 12-05 ramp fork, 22 m before").TrimEnd('\n') + "\t22\n");
                sb.Append(NodeRow(map, "x_n2913", 2913, "ramp fork at a terminal (the first candidate)"));
                sb.Append(NodeRow(map, "y_n561", 561, "12-04 fwy"));
                sb.Append(NodeRow(map, "y_n4818", 4818, "12-04 Independence"));
                sb.Append(NodeRow(map, "y_n3583", 3583, "12-04 Wendover"));
                var zs = CityMeshes.Zones.Where(z => !z.bay).ToList();
                int nz = 0;
                for (int i = 0; i < zs.Count; i += 30) { sb.Append(ZoneRow(map, "z" + i, zs[i], "every 30th")); nz++; }
                var zoneNodes = new HashSet<int>(CityMeshes.Zones.Select(z => z.node));
                var forks = new List<int>();
                for (int n = 0; n < map.nodes.Length; n++)
                {
                    var arms = map.nodeEdges[n];
                    if (arms.Count != 3 || zoneNodes.Contains(n)) continue;
                    int ins = 0, outs = 0; bool ok = true;
                    foreach (int ei in arms)
                    {
                        var e = map.edges[ei];
                        if (!e.oneway || e.a == e.b || e.cls > 3 || e.tunnel) { ok = false; break; }
                        if (e.b == n) ins++; else outs++;
                    }
                    if (ok && ins >= 1 && outs >= 1) forks.Add(n);
                }
                int stepF = Mathf.Max(1, forks.Count / 5), nf = 0;
                for (int i = 0; i < forks.Count && nf < 5; i += stepF, nf++) sb.Append(NodeRow(map, "sf" + forks[i], forks[i], "surface fork / merge, no zone"));
                var drops = new List<LineModel.Tapr>();
                if (map.tapr != null)
                    foreach (var t in map.tapr)
                    {
                        if ((t.flags & 4) == 0 || (t.flags & (1 | 16)) != 0 || t.len < 1f) continue;
                        var e = map.edges[t.edge];
                        if (e.cls > 3 || e.tunnel || e.a == e.b) continue;
                        int node = t.end == 0 ? e.a : e.b;
                        if (zoneNodes.Contains(node) || map.nodeEdges[node].Count != 2) continue;
                        drops.Add(t);
                    }
                int stepD = Mathf.Max(1, drops.Count / 5), nd = 0;
                for (int i = 0; i < drops.Count && nd < 5; i += stepD, nd++)
                {
                    var t = drops[i]; var e = map.edges[t.edge];
                    sb.Append(RowAt(map, "ld" + t.edge, e, t.end == 0 ? 0f : e.length, t.end == 0 ? -1 : 1, $"lane drop e{t.edge} end {t.end} side {t.side} dw {t.dw.ToString("0.0", Inv)} len {t.len.ToString("0", Inv)}"));
                }
                File.WriteAllText(Path.Combine(Root, "forklines_places.tsv"), sb.ToString());
                // the line model at the named nodes, and (PSX_FL_SHOOT=1) the frames in the same editor
                var dump = new StringBuilder(); var la = new List<LineModel.LineAt>();
                foreach (int n in new[] { 236, 2913, 561, 4818, 3583 }) Dump(map, trims, n, dump, la);
                foreach (var tok in (Environment.GetEnvironmentVariable("PSX_FL_NODES") ?? "").Split(','))
                    if (int.TryParse(tok.Trim(), out int nx) && nx >= 0 && nx < map.nodes.Length) Dump(map, trims, nx, dump, la);
                File.WriteAllText(Path.Combine(Root, "forklines_dump_" + Tag + ".txt"), dump.ToString());
                if (Environment.GetEnvironmentVariable("PSX_FL_SHOOT") == "1") Shoot(Path.Combine(Root, "forklines_places.tsv"));
                // THE LANE DATA traffic, the rivals and the race line read, and the pavement edges: one number over every
                // edge (9 stations: the lanes' centre, the lane point (zone lanes included), both pavement extents, to
                // 0.1 mm) - the same with the switch off and on means the switch moves no lane and no pavement edge
                {
                    ulong h = 1469598103934665603UL; long samples = 0;
                    void Mix(float v) { unchecked { h ^= (ulong)(long)Mathf.RoundToInt(v * 10000f); h *= 1099511628211UL; } }
                    foreach (var e in map.edges)
                    {
                        if (e.a == e.b || e.length < 0.5f) continue;
                        for (int q = 0; q <= 8; q++)
                        {
                            float s = e.length * q / 8f;
                            Mix(LineModel.LaneCentre(e, s));
                            var lp = LineModel.LanePoint(e, s); Mix(lp.x); Mix(lp.y);
                            LineModel.Extents(e, s, out float xm, out float xp); Mix(xm); Mix(xp);
                            samples++;
                        }
                    }
                    log.Append($"lane + pavement data: hash {h:X16} over {samples} stations of {map.edges.Length} edges; forklines {LineModel.ForkLinesOn}\n");
                }
                // THE CAUSES, counted over the whole city's zones (the marks' tally is the last NodeTrims')
                
                int widerAll = zs.Count(z => z.brLaneW > z.target + 0.3f), wider = zs.Count(z => z.brLaneW > z.target + 0.3f && z.ls >= LineModel.AuxLineRatio * (z.brLaneW - z.target)), multi = CityMeshes.Zones.Count(z => z.k >= 2);
                log.Append($"causes: gore V zones {st.goreZones} of {zs.Count} ramp / aux zones (no gore {st.noGore}); ramp wider than its aux lane {widerAll}, of which the edge line now follows the pavement {wider} (the rest: no room for a 12:1 ease); aux runs of 2+ lanes {multi} (bays {CityMeshes.Zones.Count(z => z.k >= 2 && z.bay)}); " +
                           $"gores whose ramp lanes stand over 0.5 m off the host's at the nose (open V) {st.goreBlunt}; " +
                           $"shallow mouths with a solid line across (outside the Five Points scope) {st.mouthsDottedOut}, dotted now {st.mouthsDotted}; forklines {LineModel.ForkLinesOn}\n");
                // WHAT IS LEFT (pavement / lane geometry this round did not move), counted the same way
                {
                    var tr = trims;
                    int kink = zs.Count(z => z.theta > 2f), bayLeft = CityMeshes.Zones.Count(z => z.bay && z.side > 0 && map.edges[z.host].oneway), wrongThrough = 0;
                    for (int n = 0; n < map.nodes.Length; n++)
                    {
                        var arms = map.nodeEdges[n];
                        if (arms.Count != 3 || !tr.mitre[n]) continue;
                        int ta = tr.throughA[n], tb = tr.throughB[n];
                        if (ta < 0 || tb < 0) continue;
                        int br = -1; foreach (int ei in arms) if (ei != ta && ei != tb) br = ei;
                        if (br < 0) continue;
                        var B = map.edges[br]; var A0 = map.edges[ta]; var B0 = map.edges[tb];
                        if (!B.oneway || !A0.oneway || !B0.oneway) continue;
                        // the through arm on the branch's side of the node (both leave it, or both arrive)
                        bool brLeaves = B.a == n;
                        var same = (A0.a == n) == brLeaves ? A0 : (B0.a == n) == brLeaves ? B0 : null;
                        if (same != null && B.lanes > same.lanes) wrongThrough++;
                    }
                    log.Append($"left: outer edge turns at the nose (ramp leaves at over 2 deg) {kink} zones; one-way forks / merges whose through arm has fewer lanes than the arm that parts {wrongThrough} nodes; " +
                               $"turn bays on the median side of a one-way {bayLeft}; mouths skipped (no edge line / too short) {st.mouthsSkipped}\n");
                }
                log.Append($"places: 5 named + {nz} of {zs.Count} ramp / aux zones (every 30th; {CityMeshes.Zones.Count} zones with bays) + {nf} of {forks.Count} surface forks / merges with no zone + {nd} of {drops.Count} lane drops\n");
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Root, "forklines_places.txt"), log.ToString());
            Debug.Log("[ForkLines] " + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static void RunProbe()
        {
            int code = 0;
            var sb = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var tsv = new StringBuilder("id\tx\tz\tedge\ts\tdir\thalf\tviews\tkind\n");
                var la = new List<LineModel.LineAt>();
                foreach (var tok in (Environment.GetEnvironmentVariable("PSX_FL_NODES") ?? "").Split(','))
                {
                    if (!int.TryParse(tok.Trim(), out int n) || n < 0 || n >= map.nodes.Length) continue;
                    tsv.Append(NodeRow(map, "n" + n, n, "probe"));
                    // the node itself too (the zone's row is at its nose)
                    int eye = EyeEdge(map, n);
                    if (eye >= 0) tsv.Append(Row(map, "n" + n + "node", n, eye, "probe node"));
                    Dump(map, trims, n, sb, la);
                }
                string list = Path.Combine(Root, "forklines_probe.tsv");
                File.WriteAllText(list, tsv.ToString());
                File.WriteAllText(Path.Combine(Root, "forklines_probe.txt"), sb.ToString());
                Shoot(list);
            }
            catch (Exception ex) { sb.Append("FAILED: " + ex + "\n"); code = 1; Debug.LogError("[ForkLines] " + ex); }
            File.WriteAllText(Path.Combine(Root, "forklines_probe.txt"), sb.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static string KindName(byte k) => k == LineModel.KEdgeP ? "EDGE+" : k == LineModel.KEdgeM ? "EDGE-" : k == LineModel.KYellow ? "YEL" : k == LineModel.KYellowDash ? "YELdash" : k == LineModel.KWhiteDash ? "WHTdash" : "k" + k;

        /// <summary>What the model paints round one node: zone, arms, each arm's layout, eases, marks and its lines
        /// every 6 m for 96 m away from the node (lateral + = left of a->b).</summary>
        static void Dump(CityMap map, CityMeshes.Trims trims, int n, StringBuilder sb, List<LineModel.LineAt> la)
        {
            var np = map.nodes[n];
            sb.AppendLine($"=== node {n} ({np.x:0.0}, {np.y:0.0}) deg {map.nodeEdges[n].Count} patch {trims.patch[n]} mitre {trims.mitre[n]} through e{trims.throughA[n]}/e{trims.throughB[n]} forklines {LineModel.ForkLinesOn}");
            foreach (var z in CityMeshes.Zones)
                if (z.node == n)
                    sb.AppendLine($"  ZONE {(z.merge ? "merge" : "diverge")} style {z.style} k {z.k} branch e{z.branch} host e{z.host} other e{z.other} side {z.side}/{z.sideOther} D(nose) {z.D:0.0} wN {z.wN:0.00} target {z.target:0.0} lReq {z.lReq:0.0} lt {z.lt:0.0} xf {z.xf:0.0} avail {z.avail:0.0} bay {z.bay} loop {z.loop} clamp {z.clamp} cut e{z.cutEdge}@{z.sCut:0.0}");
            foreach (int ei in map.nodeEdges[n])
            {
                var e = map.edges[ei];
                bool fromA = e.a == n;
                var lay = LineModel.LayoutOf(e);
                sb.Append($"  e{ei} '{e.name}' {RoadProfiles.All[e.profile].key} {(e.oneway ? (fromA ? "LEAVES" : "ARRIVES") : "two-way")} link {e.link} lanes {e.lanes} len {e.length:0.0} trim {trims.TrimAt(e, n):0.0} off {e.lmOff:+0.00;-0.00} plus {e.lmPlus:0.00} minus {e.lmMinus:0.00} layout:");
                for (int k = 0; k < lay.m.Length; k++) sb.Append($" [{k}]{KindName(lay.kind[k])}@{e.lmPlus - lay.m[k]:+0.00;-0.00}");
                sb.AppendLine();
                if (e.lmEase != null)
                    foreach (var z in e.lmEase)
                        sb.AppendLine($"    ease side {z.side} from {(z.fromA ? "a" : "b")} dw {z.dw:0.00} len {z.len:0.0} d0 {z.d0:0.0}{(z.shift ? " SHIFT" : "")}{(z.relay ? " RELAY" : "")}{(z.aux ? $" AUX arm {z.auxArm} D {z.auxD:0.0} wN {z.auxWN:0.00} w {z.auxW:0.00} ls {z.auxLs:0.0} xf {z.auxXF:0.0} lt {z.auxLt:0.0} zone {z.auxZone}" : "")}{(z.centreOnly ? " CENTREONLY" : "")}{(z.widen ? " WIDEN" : "")}{(z.coin ? " COIN" : "")}{(z.twoRole != 0 ? " TWO" + z.twoRole : "")} partner {(z.partner == null ? "-" : string.Join(",", z.partner.Select(v => float.IsNaN(v) ? "x" : v.ToString("+0.00;-0.00", Inv))))}");
                var marks = CityMeshes.MarksOf(ei);
                if (marks != null)
                    foreach (var m in marks)
                        sb.AppendLine($"    mark {CityMeshes.MarkNames[Mathf.Min(m.style, CityMeshes.MarkNames.Length - 1)]}({m.style}) s {m.s0:0.0}-{m.s1:0.0} k {m.k} side {m.side} sideH {m.sideH} zone {m.zone} '{m.what}'");
                for (float d = 0f; d <= Mathf.Min(96f, e.length) + 0.01f; d += 6f)
                {
                    float s = fromA ? Mathf.Min(d, e.length) : Mathf.Max(0f, e.length - d);
                    LineModel.Extents(e, s, out float eM, out float eP);
                    LineModel.LinesAt(e, s, la);
                    sb.Append($"    d {d,4:0} s {s,6:0.0} ext -{eM:0.00}/+{eP:0.00} |");
                    foreach (var l in la) sb.Append($" [{l.k}]{KindName(lay.kind[l.k])}@{l.lat:+0.00;-0.00}");
                    sb.AppendLine();
                }
            }
        }

        static void Shoot(string list)
        {
            string lgDir = Path.Combine(Root, "Screenshots", "City", "linegate");
            string outDir = Path.Combine(Root, "Screenshots", "City", "forklines");
            Directory.CreateDirectory(outDir);
            if (Directory.Exists(lgDir)) foreach (var f in Directory.GetFiles(lgDir, "*.png")) File.Delete(f);
            Environment.SetEnvironmentVariable("PSX_LG_SHOTS", list);
            Environment.SetEnvironmentVariable("PSX_LG_NOBLD", "1");
            Environment.SetEnvironmentVariable("PSX_LG_DRIVE1080", "1");
            Environment.SetEnvironmentVariable("PSX_LG_BACK", "60");
            CityAudit.RunLineGateShots();
            int n = 0;
            foreach (var f in Directory.GetFiles(lgDir, "*.png"))
            {
                string to = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + "_" + Tag + ".png");
                if (File.Exists(to)) File.Delete(to);
                File.Move(f, to); n++;
            }
            Debug.Log($"[ForkLines] {n} frames ({Tag}) in {outDir}; forklines {LineModel.ForkLinesOn}");
        }

        /// <summary>COST: the tiles of the first 12 places of the every-30th zone list, built with the switch off
        /// and on in one editor (trims recomputed for each arm; each arm built three times, the fastest pass kept):
        /// tile build ms and road triangles, mean and worst. Writes forklines_cost.txt.
        ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunCost   (-nographics is fine)</summary>
        public static void RunCost()
        {
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                CityMeshes.NodeTrims(map);
                var zs = CityMeshes.Zones.Where(z => !z.bay).ToList();
                var tiles = new List<(int x, int z)>();
                for (int i = 0; i < zs.Count && tiles.Count < 12; i += 30)
                {
                    var p = map.nodes[zs[i].node];
                    var tk = (Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize));
                    if (!tiles.Contains(tk)) tiles.Add(tk);
                }
                var none = new Dictionary<long, List<CityBuildings.B>>();
                var ms = new Dictionary<bool, float[]>(); var tris = new Dictionary<bool, int[]>();
                foreach (bool on in new[] { false, true, false, true })
                {
                    LineModel.ForkLinesOn = on;
                    var t = CityMeshes.ComputeTrims(map);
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
                log.Append($"COST, {tiles.Count} zone tiles (the tiles of every 30th ramp / aux zone, the first 12), no buildings, the fastest of 3 passes x 2 rounds a tile:\n");
                log.Append(string.Format(Inv, "  tile build ms   OFF mean {0:0.0} worst {1:0.0} | ON mean {2:0.0} worst {3:0.0}\n", ms[false].Average(), ms[false].Max(), ms[true].Average(), ms[true].Max()));
                log.Append(string.Format(Inv, "  road triangles  OFF mean {0:0} worst {1} | ON mean {2:0} worst {3}\n", tris[false].Average(), tris[false].Max(), tris[true].Average(), tris[true].Max()));
                for (int i = 0; i < tiles.Count; i++)
                    log.Append(string.Format(Inv, "  tile {0},{1}: ms {2:0.0} | {3:0.0}; triangles {4} | {5}\n", tiles[i].x, tiles[i].z, ms[false][i], ms[true][i], tris[false][i], tris[true][i]));
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Root, "forklines_cost.txt"), log.ToString());
            Debug.Log("[ForkLines] " + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static void RunShots()
        {
            int code = 0;
            try
            {
                string places = Environment.GetEnvironmentVariable("PSX_FL_PLACES") ?? Path.Combine(Root, "forklines_places.tsv");
                Shoot(places);
            }
            catch (Exception ex) { code = 1; Debug.LogError("[ForkLines] " + ex); }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

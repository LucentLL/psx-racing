using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE RAISED CENSUS (road kerbs 12-04): every raised piece the driver sees, classes A-F of
    /// CityMeshes.Raised.cs, BEFORE (as the emitters left the tile) and AFTER (the final rule) from one build
    /// of each tile. Tiles: every tile with a junction node (3+ roads), every tile a divided road (one-way,
    /// not a link, class 2+) crosses, and every PSX_RAISED_STRIDE-th (default 4) other tile with a road; or
    /// PSX_RAISED_TILES "tx,tz;...". PSX_RAISED_MINUTES caps the run. PSX_RAISED_COST=n: n junction tiles built
    /// with the rule off / on (census off, quickest of two): triangles and ms.
    ///   -executeMethod PSXRacing.EditorTools.CityAudit.RunRaised
    /// Out: PSX_RAISED_OUT (default raised_audit beside Assets): raised.txt, raised_recs.tsv.
    /// </summary>
    public static partial class CityAudit
    {
        public static void RunRaised()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Environment.GetEnvironmentVariable("PSX_RAISED_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(root, "raised_audit");
            Directory.CreateDirectory(dir);
            int code = 0;
            var log = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
                CnDestroy(CityMeshes.Build(map, trims, buildings, utx, utz));
                log.AppendLine($"[Raised] RaisedOn {CityMeshes.RaisedOn}; IslandSolidsOn {CityMeshes.IslandSolidsOn}; MedianRunsOn {CityMeshes.MedianRunsOn}; LaneClipOn {CityMeshes.LaneClipOn}; Ground2On {CityMeshes.Ground2On}");

                var deg = new int[map.nodes.Length];
                foreach (var e in map.edges) { if (e.a == e.b) continue; deg[e.a]++; deg[e.b]++; }
                float T = CityMeshes.TileSize;
                long K(int x, int z) => ((long)x << 32) ^ (uint)z;
                var tiles = new List<(int x, int z)>(); var seen = new HashSet<long>();
                int nJ = 0, nD = 0, nO = 0;
                string only = Environment.GetEnvironmentVariable("PSX_RAISED_TILES");
                if (!string.IsNullOrEmpty(only))
                {
                    foreach (var it in only.Split(';')) { var v = it.Split(','); if (v.Length == 2 && seen.Add(K(int.Parse(v[0]), int.Parse(v[1])))) tiles.Add((int.Parse(v[0]), int.Parse(v[1]))); }
                }
                else
                {
                    for (int i = 0; i < map.nodes.Length; i++)
                    {
                        if (deg[i] < 3) continue;
                        int x = Mathf.FloorToInt(map.nodes[i].x / T), z = Mathf.FloorToInt(map.nodes[i].y / T);
                        if (seen.Add(K(x, z))) { tiles.Add((x, z)); nJ++; }
                    }
                    var other = new List<(int, int)>();
                    foreach (var e in map.edges)
                    {
                        bool div = e.oneway && !e.link && e.cls >= 2;
                        for (float s = 0f; s <= e.length + 15.99f; s += 16f)
                        {
                            var p = e.PointAt(Mathf.Min(s, e.length));
                            int x = Mathf.FloorToInt(p.x / T), z = Mathf.FloorToInt(p.y / T);
                            if (seen.Contains(K(x, z))) continue;
                            if (div) { seen.Add(K(x, z)); tiles.Add((x, z)); nD++; }
                            else other.Add((x, z));
                        }
                    }
                    int stride = int.TryParse(Environment.GetEnvironmentVariable("PSX_RAISED_STRIDE"), out int st) ? Mathf.Max(1, st) : 4;
                    foreach (var (x, z) in other)
                    {
                        if (seen.Contains(K(x, z))) continue;
                        if (((x * 7 + z * 13) % stride + stride) % stride != 0) continue;
                        seen.Add(K(x, z)); tiles.Add((x, z)); nO++;
                    }
                }
                log.AppendLine($"[Raised] tiles {tiles.Count}: junction {nJ}, divided {nD}, others {nO}");
                float minutes = float.TryParse(Environment.GetEnvironmentVariable("PSX_RAISED_MINUTES"), out float mm) ? mm : 9999f;
                int maxTiles = int.TryParse(Environment.GetEnvironmentVariable("PSX_RAISED_MAXTILES"), out int mt) ? mt : int.MaxValue;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                CityMeshes.RaisedCensusOn = true;
                CityMeshes.RaisedRecs.Clear();
                int built = 0;
                int sample = int.TryParse(Environment.GetEnvironmentVariable("PSX_RAISED_SAMPLE"), out int sm) ? Mathf.Max(1, sm) : 1;
                bool keepOn = CityMeshes.RaisedOn;
                bool both = Environment.GetEnvironmentVariable("PSX_RAISED_BOTH") != "0";
                log.AppendLine($"[Raised] sample every {sample} of the list; both ways {both}");
                try
                {
                    for (int ti = 0; ti < tiles.Count; ti += sample)
                    {
                        var (x, z) = tiles[ti];
                        if (clock.Elapsed.TotalMinutes > minutes || built >= maxTiles) break;
                        if (both)
                        {
                            CityMeshes.RaisedOn = false; CnDestroy(CityMeshes.Build(map, trims, buildings, x, z));
                            CityMeshes.RaisedOn = true; CnDestroy(CityMeshes.Build(map, trims, buildings, x, z));
                            CityMeshes.RaisedOn = keepOn;
                        }
                        else CnDestroy(CityMeshes.Build(map, trims, buildings, x, z));
                        built++;
                        if (built % 200 == 0) Debug.Log($"[Raised] {built}/{tiles.Count} tiles, {clock.Elapsed.TotalMinutes:0.0} min");
                    }
                }
                finally { CityMeshes.RaisedCensusOn = false; CityMeshes.RaisedOn = keepOn; }
                log.AppendLine($"[Raised] median runs dropped (under {CityMeshes.RaisedMinRunM} m) {CityMeshes.RaisedDroppedRuns}; sections given their run's curb kind {CityMeshes.RaisedRunKinds}; all runs dropped {CityMeshes.MedianRunsDropped}, sections filled {CityMeshes.MedianRunsFilled}");
                log.AppendLine($"[Raised] built {built} of {tiles.Count} tiles in {clock.Elapsed.TotalMinutes:0.0} min; census {CityMeshes.RaisedCensusMs / Math.Max(1, built):0} ms a tile");
                log.AppendLine($"[Raised] raised cells before {CityMeshes.RaisedCells[0]} after {CityMeshes.RaisedCells[1]}; edge cells {CityMeshes.RaisedEdgeCells[0]} / {CityMeshes.RaisedEdgeCells[1]}; pieces {CityMeshes.RaisedPieces[0]} / {CityMeshes.RaisedPieces[1]}");

                {
                    var dsb = new StringBuilder("x\tz\tlen\troad\tlatlon\n"); var dseen = new HashSet<long>();
                    foreach (var d in CityMeshes.RaisedDroppedAt)
                    {
                        if (!dseen.Add(K(Mathf.RoundToInt(d.x / 3f), Mathf.RoundToInt(d.z / 3f)))) continue;
                        string road = map.NearestRoadPoint(new Vector2(d.x, d.z), 30f, false, out int dei, out _, out _) ? $"e{dei} '{map.edges[dei].name}'" : "";
                        dsb.AppendLine($"{d.x:0.0}\t{d.z:0.0}\t{d.y:0.0}\t{road}\t{LatLon(d.x, d.z)}");
                    }
                    File.WriteAllText(Path.Combine(dir, "raised_dropped.tsv"), dsb.ToString());
                    log.AppendLine($"[Raised] median runs 3-6 m dropped (distinct places): {dseen.Count}");
                }
                // kind of place
                var nodeCells = new Dictionary<long, List<int>>();
                for (int i = 0; i < map.nodes.Length; i++)
                {
                    if (deg[i] < 3) continue;
                    long k = K(Mathf.FloorToInt(map.nodes[i].x / 32f), Mathf.FloorToInt(map.nodes[i].y / 32f));
                    if (!nodeCells.TryGetValue(k, out var l)) nodeCells[k] = l = new List<int>();
                    l.Add(i);
                }
                string KindOf(float x, float z, out string road)
                {
                    road = "";
                    var p = new Vector2(x, z);
                    int cx = Mathf.FloorToInt(x / 32f), cz = Mathf.FloorToInt(z / 32f);
                    bool junc = false;
                    for (int dx = -1; dx <= 1 && !junc; dx++) for (int dz = -1; dz <= 1 && !junc; dz++)
                            if (nodeCells.TryGetValue(K(cx + dx, cz + dz), out var l)) foreach (int i in l) if ((map.nodes[i] - p).sqrMagnitude < 900f) { junc = true; break; }
                    string kind = junc ? "junction" : "street";
                    if (map.NearestRoadPoint(p, 40f, false, out int ei, out _, out _))
                    {
                        var e = map.edges[ei]; road = $"e{ei} '{e.name}'";
                        if (!junc && e.oneway && !e.link && e.cls >= 2) kind = "divided";
                        else if (!junc && e.link) kind = "ramp";
                    }
                    return kind;
                }
                var sb = new StringBuilder();
                sb.AppendLine("cls\twhen\tx\tz\ty\tmeasure\th\ttx\ttz\tsrc\tkind\troad\tlatlon");
                var counts = new Dictionary<string, int[]>();
                foreach (var r in CityMeshes.RaisedRecs)
                {
                    string kind = KindOf(r.x, r.z, out string road);
                    sb.AppendLine($"{r.cls}\t{(r.after ? "after" : "before")}\t{r.x:0.0}\t{r.z:0.0}\t{r.y:0.00}\t{r.m:0.000}\t{r.h:0.000}\t{r.tx}\t{r.tz}\t{r.src}\t{kind}\t{road}\t{LatLon(r.x, r.z)}");
                    foreach (string key in new[] { r.cls + "\tall", r.cls + "\t" + kind, r.cls + "\tsrc:" + r.src })
                    {
                        if (!counts.TryGetValue(key, out var c)) counts[key] = c = new int[2];
                        c[r.after ? 1 : 0]++;
                    }
                }
                File.WriteAllText(Path.Combine(dir, "raised_recs.tsv"), sb.ToString());
                var keys = new List<string>(counts.Keys); keys.Sort(StringComparer.Ordinal);
                log.AppendLine("class\tgroup\tbefore\tafter (places, 4 m cells)");
                foreach (var k in keys) log.AppendLine($"{k}\t{counts[k][0]}\t{counts[k][1]}");

                // cost
                int nCost = int.TryParse(Environment.GetEnvironmentVariable("PSX_RAISED_COST"), out int nc) ? nc : 0;
                if (nCost > 0)
                {
                    bool keep = CityMeshes.RaisedOn;
                    var jt = new List<(int, int)>();
                    for (int i = 0; i < map.nodes.Length && jt.Count < nCost; i += 97)
                        if (deg[i] >= 4) { var t = (Mathf.FloorToInt(map.nodes[i].x / T), Mathf.FloorToInt(map.nodes[i].y / T)); if (!jt.Contains(t)) jt.Add(t); }
                    double[] sum = new double[2], worst = new double[2]; long[] tris = new long[2];
                    foreach (var (x, z) in jt)
                        for (int on = 0; on < 2; on++)
                        {
                            CityMeshes.RaisedOn = on == 1;
                            double best = double.MaxValue; long tr = 0;
                            for (int rep = 0; rep < 2; rep++)
                            {
                                var sw = System.Diagnostics.Stopwatch.StartNew();
                                var tm = CityMeshes.Build(map, trims, buildings, x, z);
                                double ms = sw.Elapsed.TotalMilliseconds;
                                if (ms < best) best = ms;
                                tr = 0; foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, tm.barriers }) if (m != null) tr += m.triangles.Length / 3;
                                CnDestroy(tm);
                            }
                            sum[on] += best; worst[on] = Math.Max(worst[on], best); tris[on] += tr;
                        }
                    CityMeshes.RaisedOn = keep;
                    log.AppendLine($"[Raised] cost on {jt.Count} junction tiles: build ms mean {sum[0] / jt.Count:0.0} -> {sum[1] / jt.Count:0.0}, worst {worst[0]:0.0} -> {worst[1]:0.0}; triangles (ground+roads+kerbs+barriers) {tris[0]} -> {tris[1]}");
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED: " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "raised.txt"), log.ToString());
            Debug.Log("[RaisedAudit]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

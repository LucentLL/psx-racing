using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROAD LINES 12-04: THE LINE UNION'S PROOF (CityMeshes.LineUnion.cs). Two jobs, each running BOTH arms in one
    /// editor (CityMeshes.LineUnionOn false, then true; every tile built live from this code, no tile cache):
    ///   -executeMethod PSXRacing.EditorTools.CityLineUnionProof.RunCensus   (-nographics is fine)
    ///       the fork check (CityForkCheck: FOREIGN, ACROSS, SEAM ...) over the place kinds the brief names:
    ///       PSX_LU_PAIRS (the 649 shallow fork pairs' spot csv), every merge zone that is not a bay (ramp / aux),
    ///       every turn bay, and every 4th tile each way of the city; writes city_forkcheck_lu_&lt;kind&gt;_off/_on.*
    ///       and the spot lists lu_spots_*.csv; then the 24 picture places, lu_places.tsv.
    ///   -executeMethod PSXRacing.EditorTools.CityLineUnionProof.RunShots   (graphics)
    ///       the line gate's plan (0.1 m a pixel) and driver's-eye frames of lu_places.tsv, both arms, into
    ///       Screenshots\City\lineunion\&lt;id&gt;_{plan,drive}_{off,on}.png.
    /// </summary>
    public static class CityLineUnionProof
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Root => Directory.GetParent(Application.dataPath).FullName;

        public static void RunCensus()
        {
            int code = 0;
            var log = new StringBuilder($"LINE UNION CENSUS {DateTime.Now:yyyy-MM-dd HH:mm}\n");
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                // the place kinds
                string pairs = Environment.GetEnvironmentVariable("PSX_LU_PAIRS");
                var zones = new StringBuilder("id,x,z,heading,edges,nodes,kind,owner_date,owner_words,radius,must\n");
                int nz = 0, nb = 0;
                foreach (var z in CityMeshes.Zones)
                {
                    if (z.bay) continue;
                    var p = map.nodes[z.node];
                    zones.Append(string.Format(Inv, "z{0},{1:0.00},{2:0.00},0,e{3} e{4},n{5},\"zone {6}\",,,60,\n", nz++, p.x, p.y, z.host, z.branch, z.node, z.merge ? "merge" : "diverge"));
                }
                var bays = new StringBuilder("id,x,z,heading,edges,nodes,kind,owner_date,owner_words,radius,must\n");
                foreach (var b in LineModel.Bays)
                {
                    var p = map.nodes[b.node];
                    bays.Append(string.Format(Inv, "b{0},{1:0.00},{2:0.00},0,e{3} e{4},n{5},\"bay\",,,45,\n", nb++, p.x, p.y, b.host, b.branch, b.node));
                }
                // every 4th tile each way that holds a road
                var tiles = new StringBuilder("id,x,z,heading,edges,nodes,kind,owner_date,owner_words,radius,must\n");
                var seen = new HashSet<long>(); int nt = 0;
                foreach (var e in map.edges)
                {
                    if (e.a == e.b || e.pts == null) continue;
                    foreach (var q in e.pts)
                    {
                        int tx = Mathf.FloorToInt(q.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(q.y / CityMeshes.TileSize);
                        if ((tx & 3) != 0 || (tz & 3) != 0) continue;
                        long k = ((long)tx << 32) ^ (uint)tz;
                        if (!seen.Add(k)) continue;
                        float cx = (tx + 0.5f) * CityMeshes.TileSize, cz = (tz + 0.5f) * CityMeshes.TileSize;
                        tiles.Append(string.Format(Inv, "t{0},{1:0.0},{2:0.0},0,,,\"tile {3} {4}\",,,{5:0.0},\n", nt++, cx, cz, tx, tz, CityMeshes.TileSize * 0.5f - 0.5f));
                    }
                }
                string fz = Path.Combine(Root, "lu_spots_zones.csv"), fb = Path.Combine(Root, "lu_spots_bays.csv"), ft = Path.Combine(Root, "lu_spots_tiles4.csv");
                File.WriteAllText(fz, zones.ToString()); File.WriteAllText(fb, bays.ToString()); File.WriteAllText(ft, tiles.ToString());
                log.Append($"place lists: {nz} ramp / aux zones, {nb} turn bays, {nt} tiles (every 4th each way, holding a road); pairs {pairs}\n");
                // the 24 picture places (written before the long census so the shots job can start from them)
                Places(map, pairs, log);
                string only = Environment.GetEnvironmentVariable("PSX_LU_KINDS") ?? "pairs,zones,bays,tiles4";
                foreach (var (kind, file) in new[] { ("pairs", pairs), ("zones", fz), ("bays", fb), ("tiles4", ft) })
                {
                    if (!only.Split(',').Contains(kind) || string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                    Environment.SetEnvironmentVariable("PSX_FC_SPOTS", file);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    CityMeshes.LineUnionOn = false; code |= CityForkCheck.RunOnce("lu_" + kind + "_off");
                    ResetLu();
                    CityMeshes.LineUnionOn = true; code |= CityForkCheck.RunOnce("lu_" + kind + "_on");
                    ResetLu();
                    log.Append($"{kind}: both arms in {sw.Elapsed.TotalMinutes:0.0} min\n");
                    File.WriteAllText(Path.Combine(Root, "lu_census.txt"), log.ToString());
                }
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Root, "lu_census.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static void ResetLu()
        {
            CityMeshes.LuTested = CityMeshes.LuCut = CityMeshes.LuForeign = CityMeshes.LuSeamLesser = CityMeshes.LuAcross = CityMeshes.LuDotMarks = CityMeshes.LuDotGaps = CityMeshes.LuTrisAdded = 0;
            CityMeshes.LuMs = 0;
        }

        /// <summary>THE FIXED RULE for the 24 places: from the pairs' list, by node number, evenly spaced: 4 freeway merges
        /// + 4 freeway diverges (motorway+link), 6 arterial slip lanes / shallow joins (trunk, primary, secondary,
        /// tertiary +link), 4 lane drops or adds (a merge or split of two non-link roads); 3 turn bays (LineModel.Bays
        /// by node, evenly spaced); and the owner's three: Wendover n3583, North Tryon Street 2.2 km before the burger
        /// sign (CityAudit.RunSpotFind), Five Points (the circle round (-3725, 6342)).</summary>
        static void Places(CityMap map, string pairs, StringBuilder log)
        {
            var rows = new List<(string id, float x, float z, int edge, int node, string kind)>();
            if (!string.IsNullOrEmpty(pairs) && File.Exists(pairs))
                foreach (var line in File.ReadAllLines(pairs).Skip(1))
                {
                    var m = Regex.Match(line, "^([^,]+),([-0-9.]+),([-0-9.]+),[^,]*,e(\\d+)[^,]*,n(\\d+)[^,]*,\"?([^,\"]+)\"?");
                    if (!m.Success) continue;
                    rows.Add((m.Groups[1].Value, float.Parse(m.Groups[2].Value, Inv), float.Parse(m.Groups[3].Value, Inv), int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), m.Groups[6].Value));
                }
            List<T> Even<T>(List<T> l, int n) { var o = new List<T>(); if (l.Count == 0) return o; for (int i = 0; i < n; i++) o.Add(l[(int)Math.Round(i * (l.Count - 1) / (double)Math.Max(1, n - 1))]); return o.Distinct().ToList(); }
            var pick = new List<(string id, float x, float z, int edge, string kind)>();
            void Add(string tag, IEnumerable<(string id, float x, float z, int edge, int node, string kind)> l) { foreach (var r in l) pick.Add((tag + "_n" + r.node, r.x, r.z, r.edge, r.kind)); }
            var byNode = rows.OrderBy(r => r.node).ToList();
            Add("fwy", Even(byNode.Where(r => r.kind.StartsWith("motorway+link merge")).ToList(), 4));
            Add("fwy", Even(byNode.Where(r => r.kind.StartsWith("motorway+link split")).ToList(), 4));
            Add("art", Even(byNode.Where(r => Regex.IsMatch(r.kind, "^(trunk|primary|secondary|tertiary)\\+link (merge|split)")).ToList(), 6));
            Add("drop", Even(byNode.Where(r => Regex.IsMatch(r.kind, "^(motorway|trunk|primary|secondary|tertiary|local) (merge|split) n")).ToList(), 4));
            var bays = LineModel.Bays.OrderBy(b => b.node).ToList();
            foreach (var b in Even(bays, 3)) { var p = map.nodes[b.node]; pick.Add(("bay_n" + b.node, p.x, p.y, b.branch, "turn bay")); }
            var w = map.nodes[3583];
            pick.Add(("own_wendover_n3583", w.x, w.y, -1, "owner: Wendover race fork"));
            // North Tryon Street, 2.2 km before the burger sign
            try
            {
                CityAudit.RunSpotFind();
                string sf = Path.Combine(Root, "city_spotfind.txt");
                if (File.Exists(sf))
                {
                    var m = Regex.Match(File.ReadAllText(sf), "e(\\d+) [^\\n]*?at \\(([-0-9.]+),([-0-9.]+)\\)");
                    if (m.Success) pick.Add(("own_ntryon", float.Parse(m.Groups[2].Value, Inv), float.Parse(m.Groups[3].Value, Inv), int.Parse(m.Groups[1].Value), "owner: North Tryon Street 2.2 km before the burger sign"));
                    else log.Append("North Tryon: the spot find gave no place\n");
                }
            }
            catch (Exception ex) { log.Append("North Tryon spot find failed: " + ex.Message + "\n"); }
            pick.Add(("own_fivepoints", -3725f, 6342f, -1, "owner: Five Points"));
            // the shots list: edge and s by projection (the given edge, else the nearest drawn road)
            var sb = new StringBuilder("id\tx\tz\tedge\ts\tdir\thalf\tviews\tkind\tupx\tupz\n");
            var segs = new HashSet<int>();
            foreach (var p in pick)
            {
                int best = -1; float bs = 0f, bd = float.MaxValue;
                segs.Clear(); map.EdgeSegsInRect(new Vector2(p.x, p.z) - Vector2.one * 30f, new Vector2(p.x, p.z) + Vector2.one * 30f, segs);
                var cand = p.edge >= 0 ? new HashSet<int> { p.edge } : new HashSet<int>(segs.Select(k => k >> 12));
                foreach (int ei in cand)
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.tunnel) continue;
                    for (int k = 0; k + 1 < e.pts.Length; k++)
                    {
                        var a = e.pts[k]; var ab = e.pts[k + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue;
                        float t = Mathf.Clamp01(Vector2.Dot(new Vector2(p.x, p.z) - a, ab) / l2);
                        float d = (a + ab * t - new Vector2(p.x, p.z)).sqrMagnitude;
                        float s = e.s[k] + t * Mathf.Sqrt(l2);
                        // a node's own point: step 25 m into the edge so the plan's up runs along it
                        if (d < bd) { bd = d; best = ei; bs = s; }
                    }
                }
                if (best < 0) { log.Append($"place {p.id}: no road\n"); continue; }
                var eb = map.edges[best];
                float sc = Mathf.Clamp(bs, Mathf.Min(2f, eb.length * 0.5f), Mathf.Max(eb.length - 2f, eb.length * 0.5f));
                var tg = eb.TangentAt(sc);
                sb.Append(string.Format(Inv, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.0}\t{5}\t36\t\t{6}\t{7:0.0000}\t{8:0.0000}\n", p.id, p.x, p.z, best, sc, eb.oneway ? 1 : 0, p.kind, tg.x, tg.y));
            }
            File.WriteAllText(Path.Combine(Root, "lu_places.tsv"), sb.ToString());
            log.Append($"picture places: {pick.Count} (lu_places.tsv)\n");
        }

        public static void RunShots()
        {
            int code = 0;
            var log = new StringBuilder($"LINE UNION SHOTS {DateTime.Now:yyyy-MM-dd HH:mm}\n");
            try
            {
                string places = Environment.GetEnvironmentVariable("PSX_LU_PLACES") ?? Path.Combine(Root, "lu_places.tsv");
                string lgDir = Path.Combine(Root, "Screenshots", "City", "linegate");
                string outDir = Path.Combine(Root, "Screenshots", "City", "lineunion");
                Directory.CreateDirectory(outDir);
                Environment.SetEnvironmentVariable("PSX_LG_SHOTS", places);
                Environment.SetEnvironmentVariable("PSX_LG_NOBLD", "1");
                Environment.SetEnvironmentVariable("PSX_LG_DRIVE1080", "1");
                string dbg = Environment.GetEnvironmentVariable("PSX_LU_DEBUG");   // "x,z,r": dump the pieces judged there
                if (!string.IsNullOrEmpty(dbg))
                {
                    var p = dbg.Split(',');
                    CityMeshes.LuDebug = new StringBuilder("x\tz\tedge\tslot\tcol\tact\twhy\tF\tm\n");
                    CityMeshes.LuDebugAt = new Vector2(float.Parse(p[0], Inv), float.Parse(p[1], Inv)); CityMeshes.LuDebugR = float.Parse(p[2], Inv);
                }
                foreach (var arm in new[] { "off", "on" })
                {
                    CityMeshes.LineUnionOn = arm == "on";
                    if (Directory.Exists(lgDir)) foreach (var f in Directory.GetFiles(lgDir, "*.png")) File.Delete(f);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    CityAudit.RunLineGateShots();
                    int n = 0;
                    if (Directory.Exists(lgDir))
                        foreach (var f in Directory.GetFiles(lgDir, "*.png"))
                        {
                            string to = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + "_" + arm + ".png");
                            if (File.Exists(to)) File.Delete(to);
                            File.Move(f, to); n++;
                        }
                    string said = Path.Combine(lgDir, "linegate_shots.txt");
                    if (File.Exists(said)) File.Copy(said, Path.Combine(outDir, "shots_" + arm + ".txt"), true);
                    log.Append($"arm {arm}: {n} frames in {sw.Elapsed.TotalMinutes:0.0} min; line union {CityMeshes.LuCut} triangles cut, {CityMeshes.LuMs:0} ms\n");
                    ResetLu();
                }
            }
            catch (Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            if (CityMeshes.LuDebug != null) File.WriteAllText(Path.Combine(Root, "lu_debug.tsv"), CityMeshes.LuDebug.ToString());
            File.WriteAllText(Path.Combine(Root, "lu_shots.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

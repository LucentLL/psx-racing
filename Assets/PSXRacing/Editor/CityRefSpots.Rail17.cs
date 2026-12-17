using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (RAIL-1217) -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRailDump: the roads within 60 m of the mapped track and
        /// every track station's ground, road and deck, as text (PSX_RAIL_DIR), to study the track away from Unity.
        /// </summary>
        public static void RunRailDump()
        {
            int code = 0;
            var inv = CultureInfo.InvariantCulture;
            string dir = System.Environment.GetEnvironmentVariable("PSX_RAIL_DIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "rail");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityRailDump");
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>();
                world.EnsureRing(new Vector3(0f, 0f, 0f), 0);
                world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                CityRail.SolveAll(map, trims, bld);
                var head = $"solve all {clock.Elapsed.TotalSeconds:0.0} s; Round3 {CityRail.Round3}\n";
                var near = new HashSet<int>(); var edges = new HashSet<int>();
                using (var sw = new StreamWriter(Path.Combine(dir, "stations.txt")))
                {
                    sw.Write("# " + head);
                    foreach (var w in CityRail.Ways)
                    {
                        if (w.p == null) continue;
                        sw.Write(string.Format(inv, "W {0} {1} {2} {3} {4} {5}\n", w.id, CityRail.KindName(w.kind), w.service, w.bridge ? 1 : 0, w.tunnel ? 1 : 0, w.n));
                        for (int i = 0; i <= w.n; i++)
                        {
                            near.Clear(); map.EdgeSegsInRect(w.p[i] - Vector2.one * 60f, w.p[i] + Vector2.one * 60f, near);
                            foreach (int pk in near) edges.Add(pk >> 12);
                            sw.Write(string.Format(inv, "{0:0.00} {1:0.00} {2} {3:0.00} {4:0.00} {5:0.00} {6:0.00}\n", w.p[i].x, w.p[i].y, w.st[i], w.g[i], w.tor[i], w.past != null && w.past[i] < 1e6f ? w.past[i] : 999f, float.IsNaN(w.roadY[i]) ? -999f : w.roadY[i]));
                        }
                    }
                }
                using (var sw = new StreamWriter(Path.Combine(dir, "edges.txt")))
                    foreach (int ei in edges)
                    {
                        var e = map.edges[ei];
                        sw.Write(string.Format(inv, "E|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8:0.00}|{9:0.0}|{10:0.0}|{11}|{12}|{13}|{14:0.0}|{15:0.0}", ei, string.IsNullOrEmpty(e.name) ? "-" : e.name, e.cls, e.link ? 1 : 0, e.oneway ? 1 : 0, e.bridge ? 1 : 0, e.tunnel ? 1 : 0, e.lanes, e.width, e.shl, e.shr, e.layer, e.a, e.b, trims.atA[ei], trims.atB[ei]));
                        for (int k = 0; k < e.pts.Length; k++) sw.Write(string.Format(inv, "|{0:0.00},{1:0.00},{2:0.00},{3},{4:0.00}", e.pts[k].x, e.pts[k].y, e.YAt(e.s[k]), e.ElevatedAt(e.s[k]) ? 1 : 0, LineModel.LaneCentre(e, e.s[k])));
                        sw.Write("\n");
                    }
                File.WriteAllText(Path.Combine(dir, "dump_head.txt"), head);
            }
            catch (System.Exception ex) { Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// (RAIL-1217) -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRail17: the owner's faults counted over the whole city, OLD
        /// (PSX_CITY_RAILGRADE=0, PC128) | NEW: pieces of track left out, ends of track with nothing after them (and how many of those
        /// stand in the open beside a road), ends that stand in the air, two ends in line across a gap, and the streetcar's metres
        /// whose rails do not lie in a lane as the tiles draw it (every streetcar tile is built). PSX_RAIL_DIR/rail17.txt.
        /// </summary>
        public static void RunRail17()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_RAIL_DIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "rail");
            string phases = System.Environment.GetEnvironmentVariable("PSX_RAIL17_PHASES") ?? "tram,frames", only = System.Environment.GetEnvironmentVariable("PSX_RAIL17_LOOK");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityRail17"); bool keep = CityRail.Round2Look;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                for (int look = 0; look < 2; look++)
                {
                    if (only == "new" && look == 0) continue;
                    CityRail.Round2Look = look == 0; CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
                    string tag = look == 0 ? "OLD" : "NEW"; var list = new StringBuilder();
                    int left = 0, ends = 0, openRoad = 0, air = 0, posts = 0; float leftM = 0f, drawnM = 0f, deckM = 0f; int lanes = 0, steep = 0;
                    foreach (var w in CityRail.Ways)
                    {
                        if (!w.Drawn || w.p == null || w.st == null) continue;
                        if (w.tunnel) { left++; leftM += w.length; list.Append(string.Format(inv, "  left out: w{0} a tunnel way {1:0} m ({2:0}, {3:0})\n", w.id, w.length, w.p[0].x, w.p[0].y)); continue; }
                        float step = w.length / w.n; bool inGap = false;
                        for (int i = 0; i < w.n; i++)
                        {
                            bool none = w.st[i] == CityRail.StNone || w.st[i + 1] == CityRail.StNone; var at = w.p[i];
                            if (!CityRail.InCity(map, at)) continue;
                            if (none) { leftM += step; if (!inGap) { left++; } inGap = true; }
                            else { inGap = false; drawnM += step; if (w.isBridge || (w.st[i] == CityRail.StBridge && w.st[i + 1] == CityRail.StBridge)) deckM += step; if (w.kind != CityRail.KTram && Mathf.Abs(w.tor[i + 1] - w.tor[i]) / step > 0.08f) steep++; }
                        }
                        if (w.kind == CityRail.KTram) { lanes++; }
                        for (int i = 0; i <= w.n; i++)
                        {
                            if (w.st[i] == CityRail.StNone || !CityRail.InCity(map, w.p[i])) continue;
                            for (int d = -1; d <= 1; d += 2)
                            {
                                int j = i + d; bool wayEnd = j < 0 || j > w.n;
                                if (wayEnd ? !CityRail.OpenEndT(w, i == 0 ? 0 : 1) : w.st[j] != CityRail.StNone) continue;
                                if (wayEnd && w.n == 0) continue;
                                ends++; bool post = look == 1 && wayEnd && w.kind != CityRail.KTram; if (post) posts++;
                                float h = w.kind == CityRail.KTram ? 0f : w.tor[i] - (w.g[i] + CityRail.BedRise + CityRail.TorOverBed);
                                bool road = map.NearestRoadPoint(w.p[i], 40f, false, out int re, out _, out float rd);
                                if (!post && w.kind != CityRail.KTram && road) { openRoad++; list.Append(string.Format(inv, "  cut end beside a road: w{0} i{1}/{2} ({3:0}, {4:0}) '{5}' {6:0} m away\n", w.id, i, w.n, w.p[i].x, w.p[i].y, map.edges[re].name, rd)); }
                                if (h > 1.0f) { air++; list.Append(string.Format(inv, "  END IN THE AIR: w{0} i{1}/{2} ({3:0}, {4:0}) {5:0.0} m over the ground{6}\n", w.id, i, w.n, w.p[i].x, w.p[i].y, h, post ? " (on its bank, with a post)" : "")); }
                            }
                        }
                    }
                    // the owner's eyes, one look after the other (PSX_RAIL17_EYES = "id,eyeX,eyeZ,lookX,lookZ,up[,lookUp];...")
                    if (phases.Contains("frames"))
                    {
                        Noon();
                        foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL17_EYES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                        {
                            var f = item.Split(','); var ep = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)); var lp = new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv));
                            float up = float.Parse(f[5], inv), lu = f.Length > 6 ? float.Parse(f[6], inv) : 0.3f;
                            float Gy(Vector2 q) => map.NearestRoadPoint(q, 12f, false, out int ei, out float s, out float dd) && dd < map.edges[ei].width * 0.5f + 0.5f ? map.edges[ei].YAt(s) : CityMeshes.SharedGroundAt(map, trims, bld, q.x, q.y);
                            var eye = new Vector3(ep.x, Gy(ep) + up, ep.y); var lk = new Vector3(lp.x, Gy(lp) + lu, lp.y);
                            world.EnsureRing(eye, 1);
                            ShootW(dir, f[0] + "_" + tag, eye, Quaternion.LookRotation(lk - eye), 0f, 1920, 1080);
                            if (f[0].StartsWith("t_")) ShootW(dir, f[0] + "_top_" + tag, new Vector3(lp.x, lk.y + 150f, lp.y), Quaternion.Euler(90f, 0f, 0f), 45f, 1024, 1024);
                            world.DropAll();
                        }
                    }
                    if (!phases.Contains("tram")) { log.Append($"{tag}: {drawnM / 1000f:0.0} km, left out {left} ({leftM:0} m), cut ends by a road {openRoad}, in the air {air}, steep {steep}\n"); File.WriteAllText(Path.Combine(dir, "rail17_" + tag + ".txt"), list.ToString()); log.Append("NETWORK:\n  " + string.Join("\n  ", CityRail.NetLog) + "\n"); continue; }
                    // the streetcar as the tiles draw it
                    CityRail.TramLaneM = CityRail.TramOutM = CityRail.TramBedM = 0f; CityRail.TramOut.Clear();
                    var tiles = new HashSet<(int, int)>();
                    foreach (var w in CityRail.Ways) if (w.Drawn && w.kind == CityRail.KTram) foreach (var p in w.p) tiles.Add((Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize)));
                    CityRail.TramProbe = true;
                    foreach (var (tx, tz) in tiles) CityMeshes.Build(map, trims, bld, tx, tz);
                    CityRail.TramProbe = false;
                    int over = 0, at0 = 0, under = 0; foreach (var c in CityRail.Crossings) { if (!CityRail.InCity(map, c.at)) continue; if (c.kind == "AT-GRADE") at0++; else if (c.kind == "RAIL-OVER") over++; else if (c.kind == "ROAD-OVER") under++; }
                    log.Append(string.Format(inv, "{0}: {1:0.0} km drawn ({2:0.0} km of it on rail bridges) | pieces left out {3} ({4:0} m) | ends with nothing after them {5}, {6} of them with a bumping post; cut ends within 40 m of a road {7} | ends in the air {8} | pieces steeper than 8 % {9} | crossings at grade {10}, over a road {11}, under a road {12}\n", tag, drawnM / 1000f, deckM / 1000f, left, leftM, ends, posts, openRoad, air, steep, at0, over, under));
                    if (look == 1)
                    {
                        int low = 0; float lowest = 99f; foreach (var c in CityRail.Crossings) if (c.kind == "ROAD-OVER" && CityRail.InCity(map, c.at)) { float cl = c.roadY - c.way.tor[(c.i0 + c.i1) / 2]; if (cl < lowest) lowest = cl; if (cl < 4f) { low++; list.Append(string.Format(inv, "  low deck: {0:0.0} m over the rail ({1:0}, {2:0}) '{3}'\n", cl, c.at.x, c.at.y, c.road)); } }
                        log.Append(string.Format(inv, "{0}: bridge decks of roads less than 4 m over the rail {1}, the lowest {2:0.0} m\n", tag, low, lowest));
                    }
                    log.Append(string.Format(inv, "{0} STREETCAR: rails in a lane {1:0} m, NOT in a lane (on an island, a walk, a kerb, grass, or sunk) {2:0} m, on a bed of its own {3:0} m\n", tag, CityRail.TramLaneM, CityRail.TramOutM, CityRail.TramBedM));
                    foreach (var q in CityRail.TramOut) list.Append(string.Format(inv, "  tram out of lane w{0} ({1:0.0}, {2:0.0}) {3}\n", q.w.id, q.p.x, q.p.y, q.why));
                    File.WriteAllText(Path.Combine(dir, "rail17_" + tag + ".txt"), list.ToString());
                }
                log.Append("NETWORK:\n  " + string.Join("\n  ", CityRail.NetLog) + "\n");
            }
            catch (System.Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityRail.Round2Look = keep; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "rail17.txt"), log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

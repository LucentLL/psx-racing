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
    }
}

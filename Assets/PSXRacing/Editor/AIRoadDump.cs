using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY CITY RACE'S ROAD, written out as the rivals drive it (airace2, 2026-12-25): the race line of each route
    /// (<see cref="CityMode.BuildPath"/>) and, for a checkpoint race, each leg's own road (<see cref="RoutedPath"/>, with its
    /// racing turns), one CSV each: x, y, z, the curvature the planner reads, the pavement to the right and to the left. For
    /// the offline check of the speed plan against the grip; a stage's road is in its scene. Runs without Unity:
    ///   $env:PSX_PATH_DUMP = "folder"; tools\citysim.ps1 -Method PSXRacing.EditorTools.AIRoadDump.Run
    /// </summary>
    public static class AIRoadDump
    {
        static string dir;
        static int written;
        /// <summary>PSX_PATH_DUMP_OWN=1: three more columns, the own side's distance right of the line, one-way or not, junction zone.</summary>
        static readonly bool Own = System.Environment.GetEnvironmentVariable("PSX_PATH_DUMP_OWN") == "1";

        public static void Run()
        {
            dir = System.Environment.GetEnvironmentVariable("PSX_PATH_DUMP");
            if (string.IsNullOrEmpty(dir)) { Debug.LogError("[AIRoadDump] set PSX_PATH_DUMP to a folder"); return; }
            Directory.CreateDirectory(dir);
            written = 0;
            var map = CityMap.Get();
            if (map == null) { Debug.LogError("[AIRoadDump] no city map"); return; }
            CityTracks.Register(map);
            foreach (var r in map.routes)
            {
                var go = new GameObject("AIRoadDump_path");
                try
                {
                    var tp = go.AddComponent<TrackPath>();
                    CityMode.BuildPath(map, r, tp);
                    Write("line_" + r.id, tp);
                }
                catch (System.Exception e) { Debug.LogWarning("[AIRoadDump] " + r.id + ": " + e.Message); }
                finally { Object.DestroyImmediate(go); }
            }
            var R = CityRouter.For(map);
            var sb = new StringBuilder(); int fails = 0;
            foreach (var ta in Resources.LoadAll<TextAsset>(CheckpointFile.Folder)) CheckpointSelfTest.TestFile(map, R, ta.name, sb, ref fails);
            Debug.Log($"[AIRoadDump] {written} roads in {dir}");
            dir = null;
        }

        /// <summary>One leg of a checkpoint race (CheckpointSelfTest.TestChain calls it for each); nothing unless Run is on.</summary>
        internal static void Leg(string race, string chain, int leg, TrackPath tp) { if (dir != null) Write($"leg_{race}_{chain}_{leg}", tp); }

        static void Write(string name, TrackPath tp)
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("# spacing ").Append(tp.spacing.ToString("R", ci)).Append(" width ").Append(tp.roadWidth.ToString("R", ci)).Append(" ends ").Append(tp.HasEnds ? 1 : 0).Append('\n');
            for (int i = 0; i < tp.Count; i++)
            {
                var w = tp.waypoints[i];
                float r = tp.halfR != null && i < tp.halfR.Length ? tp.halfR[i] : tp.roadWidth * 0.5f, l = tp.halfL != null && i < tp.halfL.Length ? tp.halfL[i] : tp.roadWidth * 0.5f;
                sb.Append(w.x.ToString("R", ci)).Append(',').Append(w.y.ToString("R", ci)).Append(',').Append(w.z.ToString("R", ci)).Append(',')
                  .Append(tp.curvatures[i].ToString("R", ci)).Append(',').Append(r.ToString("0.00", ci)).Append(',').Append(l.ToString("0.00", ci));
                if (Own) sb.Append(',').Append(tp.Routed ? tp.ownLaneOff[i].ToString("0.00", ci) : "").Append(',').Append(tp.Routed ? (tp.oneWayAt[i] ? "1" : "0") : "").Append(',').Append(tp.Routed && tp.junction[i] ? "1" : "0");
                sb.Append('\n');
            }
            File.WriteAllText(Path.Combine(dir, name + ".csv"), sb.ToString());
            written++;
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// STAGE-1217 check: the roadside census of every stage, OLD (PSX_RAILRUNS / PSX_FENCE2 / PSX_GRASSBANK2 /
    /// PSX_STAGEROADMIPS off) and NEW, from the plan alone; then PSX_1217_SHOTS (a venue id, default LakeLure) built
    /// OLD and NEW with frames from the road at the places the plan names (grass cut at Bat Cave, a closed rail gap,
    /// a fence the new rule moves, the tightest bend). Writes PSXRacing_census1217.txt and
    /// Screenshots\psx_s1217_(tag)_(OLD|NEW).png. Needs PSX_PC_CONTENT=1.
    /// PSX_1217_IDS=a,b limits the census; PSX_1217_BUILD=shoot builds nothing and shoots the scene already there as NEW.
    ///   -executeMethod PSXRacing.EditorTools.Stage1217Shots.Run
    /// </summary>
    public static class Stage1217Shots
    {
        static void Flags(bool on)
        {
            PSXRacingBuilder.RailRuns1217 = on;
            PSXRacingBuilder.Fence2 = on;
            PSXRacingBuilder.GrassBank2 = on;
            System.Environment.SetEnvironmentVariable("PSX_STAGEROADMIPS", on ? "1" : "0");
        }

        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            var sb = new StringBuilder();
            var spots = new Dictionary<string, (Vector3 eye, Vector3 look, int st)>();
            string shotId = System.Environment.GetEnvironmentVariable("PSX_1217_SHOTS");
            if (string.IsNullOrEmpty(shotId)) shotId = "LakeLure";
            try
            {
                if (System.Environment.GetEnvironmentVariable("PSX_1217_CENSUS") != "0")
                    foreach (var def in TrackCatalog.Scened)
                    {
                        if (!def.stage) continue;
                        string only = System.Environment.GetEnvironmentVariable("PSX_1217_IDS");
                        if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(new[] { (char)44 }), def.id) < 0) continue;
                        foreach (bool on in new[] { false, true })
                        {
                            Flags(on);
                            PSXRacingBuilder.spots1217.Clear();
                            PSXRacingBuilder.PlanRoadsideForLab(def);
                            string lf = Path.Combine(root, "PSXRacing_lab_plan_log_" + def.id + ".txt");
                            string line = "(no census line)";
                            if (File.Exists(lf))
                                foreach (var l in File.ReadAllLines(lf)) if (l.Contains("CENSUS1217")) line = l.Trim();
                            sb.AppendLine((on ? "NEW " : "OLD ") + line);
                            if (def.id == shotId)
                                foreach (var kv in PSXRacingBuilder.spots1217)
                                    if (!spots.ContainsKey(kv.Key)) { spots[kv.Key] = kv.Value; sb.AppendLine($"  spot {kv.Key} ({(on ? "NEW" : "OLD")} plan) wp {kv.Value.st} eye {kv.Value.eye}"); }
                            File.WriteAllText(Path.Combine(root, "PSXRacing_census1217.txt"), sb.ToString());
                        }
                    }
                if (System.Environment.GetEnvironmentVariable("PSX_1217_BUILD") != "0")
                {
                    TrackCatalog.TrackDef sd = null;
                    foreach (var d in TrackCatalog.Scened) if (d.id == shotId) sd = d;
                    string bmode = System.Environment.GetEnvironmentVariable("PSX_1217_BUILD") ?? "";
                    bool shootOnly = bmode == "shoot";
                    // shoot-only: PSX_1217_LABEL=OLD shoots the scene there as OLD (road import old), then, with
                    // PSX_1217_ROADAB=1, the bend again with the stage road texture re-imported NEW
                    bool shootOld = shootOnly && System.Environment.GetEnvironmentVariable("PSX_1217_LABEL") == "OLD";
                    var passes = shootOnly ? new[] { !shootOld } : new[] { false, true };
                    if (shootOld && System.Environment.GetEnvironmentVariable("PSX_1217_ROADAB") == "1") passes = new[] { false, true };
                    foreach (bool on in passes)
                    {
                        Flags(on);
                        if (shootOld && on) { foreach (var k in new List<string>(spots.Keys)) if (k != "bend") spots.Remove(k); }
                        string mode = on ? "NEW" : "OLD";
                        typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                        PSXRacingBuilder.spots1217.Clear();
                        if (!shootOnly) PSXRacingBuilder.BuildOneForLab(sd);
                        // the eyes this build's own plan names, for the kinds the census did not find
                        foreach (var kv in PSXRacingBuilder.spots1217) if (!spots.ContainsKey(kv.Key)) spots[kv.Key] = kv.Value;
                        if (!PSXScreenshotTool.Open(sd, out var cam, out _)) { sb.AppendLine("no scene " + shotId); break; }
                        var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                        int noon = 0;
                        for (int h = 0; h < TimeOfDay.Count; h++) if (TimeOfDay.At(h).name.ToLower() == "noon") noon = h;
                        if (sun != null) TimeOfDay.Apply(noon, sun);
                        var mf = Object.FindFirstObjectByType<MeshForest>();
                        foreach (var kv in spots)
                        {
                            var rot = Quaternion.LookRotation(kv.Value.look - kv.Value.eye);
                            cam.transform.SetPositionAndRotation(kv.Value.eye, rot);
                            if (mf != null) mf.DrawNow(cam);
                            PSXScreenshotTool.Shot(cam, "s1217_" + kv.Key + "_" + mode, kv.Value.eye, rot);
                        }
                        sb.AppendLine($"{mode} build of {shotId}: {spots.Count} frames");
                        File.WriteAllText(Path.Combine(root, "PSXRacing_census1217.txt"), sb.ToString());
                    }
                }
            }
            catch (System.Exception e) { sb.AppendLine("THREW " + e); }
            Flags(true);
            File.WriteAllText(Path.Combine(root, "PSXRacing_census1217.txt"), sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}

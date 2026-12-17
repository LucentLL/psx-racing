using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// VERGE-1217 item 4, the eye: the stages' understory from the lane, OLD (PSX_STAGE_PLANTS=0: the pack's seedlings and
    /// maple / cherry bushes) | NEW (Codex's saplings, rosebay, laurel, ferns). Builds each stage of PSX_V1217_STAGES
    /// (id:metres, comma-separated; PSX_LAB_NOBUILD=1 = the scene as it stands), then shoots it, noon summer and fall:
    /// the lane ahead and both verges at 24 deg. The tag of the files is PSX_V1217_TAG (old / new).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunStages1217
    /// Output: Screenshots/verge1217/stage_*.jpg, stages_log_TAG.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunStages1217()
        {
            string tag = System.Environment.GetEnvironmentVariable("PSX_V1217_TAG") ?? "new";
            var log = new StringBuilder($"VERGE-1217 stages {tag} {System.DateTime.Now:yyyy-MM-dd HH:mm}, PSX_STAGE_PLANTS={System.Environment.GetEnvironmentVariable("PSX_STAGE_PLANTS") ?? "(default)"}\n");
            string root = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(root, "Screenshots", "verge1217"));
            int code = 0;
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                bool noBuild = System.Environment.GetEnvironmentVariable("PSX_LAB_NOBUILD") == "1";
                foreach (var spec in (System.Environment.GetEnvironmentVariable("PSX_V1217_STAGES") ?? "BlowingRock:8000,LakeLure:5660").Split(','))
                {
                    var parts = spec.Split(':'); string id = parts[0].Trim(); float at = parts.Length > 1 ? float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 1000f;
                    TrackCatalog.TrackDef def = null;
                    foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                    if (def == null) { log.Append("no venue " + id + "\n"); code = 1; continue; }
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    if (!noBuild)
                    {
                        string path = PSXRacingBuilder.BuildOneForLab(def);
                        log.Append($"{id}: built {path} in {clock.Elapsed.TotalMinutes:0.0} min\n");
                        string blog = Path.Combine(root, "PSXRacing_lab_build_log.txt");
                        if (File.Exists(blog))
                        {
                            File.Copy(blog, Path.Combine(root, $"PSXRacing_lab_build_log_{id}_{tag}.txt"), true);
                            foreach (var line in File.ReadAllLines(blog))
                                if (line.Contains("understory plants") || line.Contains("Stage plants:") || line.Contains("ground cover")) log.Append("  " + line.Trim() + "\n");
                        }
                    }
                    if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { log.Append(id + ": did not open\n"); code = 1; continue; }
                    var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                    TexturePrefs.Enhanced = true;
                    var sun = NightLookShots.FindSun();
                    var dressing = Object.FindAnyObjectByType<SeasonDress>();
                    var path2 = Object.FindAnyObjectByType<TrackPath>();
                    var forests = Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude);
                    int wp = Mathf.RoundToInt(at / path2.spacing);
                    var o = path2.GetPoint(wp);
                    var f = Vector3.ProjectOnPlane(path2.GetPoint(wp + 2) - path2.GetPoint(wp - 2), Vector3.up).normalized;
                    var right = Vector3.Cross(Vector3.up, f);
                    var eye = o + Vector3.up * 1.2f + right * 1.8f;
                    if (player != null) player.transform.position = eye - f * 30f + Vector3.down * 300f;
                    log.Append($"{id} at {at:0} m (wp {wp}): eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}); {forests.Length} mesh forests\n");
                    // (round 2) every plant over 0.5 m within 25 m ahead and 6 m of the paved edge: what it is, how tall, how far off the edge
                    float halfW = def.roadWidth * 0.5f;
                    foreach (var mf in forests)
                    {
                        if (mf.inst == null || mf.instScaleVar == null) continue;
                        var tr = mf.transform;
                        for (int i = 0; i < mf.inst.Length; i++)
                        {
                            var w = tr.TransformPoint(new Vector3(mf.inst[i].x, mf.inst[i].y, mf.inst[i].z));
                            var rel = w - o; float along = Vector3.Dot(rel, f);
                            if (along < -2f || along > 25f) continue;
                            float lat = Mathf.Abs(Vector3.Dot(rel, right)) - halfW;
                            if (lat > 6f) continue;
                            int vi = (int)mf.instScaleVar[i].y; float sc = mf.instScaleVar[i].x;
                            if (vi < 0 || vi >= mf.variants.Length) continue;
                            var v = mf.variants[vi]; float hgt = v.height * sc;
                            if (hgt < 0.5f) continue;
                            string nm = v.lods != null && v.lods[0] != null ? v.lods[0].name : "?";
                            log.Append($"  near the lane: {nm} {hgt:0.00} m (scale {sc:0.00}) {lat:0.0} m off the paved edge, {along:0} m ahead\n");
                        }
                    }
                    foreach (bool fall in new[] { false, true })
                        foreach (var (nm, yawDeg, fov) in new[] { ("lane", 0f, 0f), ("right", 24f, 30f), ("left", -24f, 30f) })
                        {
                            RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                            var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                            NightGlow.PreviewAll(false);
                            if (dressing != null) dressing.Apply(fall ? (int)Season.Fall : (int)Season.Summer);
                            var rot = Quaternion.LookRotation(Quaternion.AngleAxis(yawDeg, Vector3.up) * f + Vector3.down * 0.03f);
                            float fov0 = cam.fieldOfView; if (fov > 0f) cam.fieldOfView = fov;
                            cam.transform.SetPositionAndRotation(eye, rot);
                            SunShadows.RenderFor(cam);
                            MeshForest.MeshTreesOn = true;
                            foreach (var mf in forests) mf.DrawNow(cam);
                            string fn = $"verge1217/stage_{id}_{nm}_{(fall ? "fall" : "summer")}_{tag}";
                            PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                            cam.fieldOfView = fov0;
                            ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                        }
                }
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(root, "Screenshots", "verge1217", $"stages_log_{tag}.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

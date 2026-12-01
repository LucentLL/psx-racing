using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Small sandbox helpers from the Lake Lure round (2026-11-16).
    ///
    /// WriteSceneList: the build settings' scene list exactly as a full build
    /// writes it at its end (PSXRacingBuilder.SceneOrder, the ALL edition),
    /// WITHOUT building anything. For a sandbox whose scenes are all built
    /// when the catalog grows a venue: the new venue's scene is built by the
    /// stage lab, but every play check finds a venue's scene through
    /// TrackCatalog.SceneIndex into this list, and an appended venue moves the
    /// garage and the rest along by one.
    ///
    ///   Unity -batchmode -quit -executeMethod PSXRacing.EditorTools.LakeLureTools.WriteSceneList
    ///   -> PSXRacing_scene_list.txt (every scene, and any that is missing)
    /// </summary>
    public static class LakeLureTools
    {
        public static void WriteSceneList()
        {
            var sb = new StringBuilder();
            var list = new List<EditorBuildSettingsScene>();
            int missing = 0;
            foreach (var p in PSXRacingBuilder.SceneOrder())
            {
                bool there = File.Exists(p);
                if (!there) missing++;
                list.Add(new EditorBuildSettingsScene(p, true));
                sb.AppendLine((there ? "  ok      " : "  MISSING ") + p);
            }
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            sb.Insert(0, $"scene list: {list.Count} scenes written to the build settings, {missing} missing\n");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_scene_list.txt"), sb.ToString());
            Debug.Log("[LakeLure] " + sb.ToString().Split('\n')[0]);
        }

        /// <summary>
        /// Frames from fixed eye points in a built venue's scene, for showing the
        /// same place in two venues (the Park Road's start in LakeLure and in
        /// ChimneyRock):
        ///   PSX_LOOK_VENUE = a scened or held-back venue id
        ///   PSX_LOOK = "name:ex,ey,ez:tx,ty,tz;..." (world metres, the venue's own frame)
        ///   PSX_SHOT_NOON=1 lights it at the game's noon.
        /// Writes Screenshots/psx_look_(venue)_(name).png.
        /// </summary>
        public static void LookShots()
        {
            string id = System.Environment.GetEnvironmentVariable("PSX_LOOK_VENUE") ?? "LakeLure";
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
            foreach (var d in TrackCatalog.HeldBack) if (d.id == id) def = d;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[LakeLure] no scene for " + id); return; }
            // PSX_LOOK_TOD = a TimeOfDay index (round 3: 3, the afternoon of the owner's late-October video)
            string tod = System.Environment.GetEnvironmentVariable("PSX_LOOK_TOD");
            if (System.Environment.GetEnvironmentVariable("PSX_SHOT_NOON") == "1" || !string.IsNullOrEmpty(tod))
            {
                Light sun = null;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
                if (sun != null) TimeOfDay.Apply(string.IsNullOrEmpty(tod) ? TimeOfDay.Noon : int.Parse(tod), sun);
                var g = Object.FindFirstObjectByType<PSXGlobals>();
                if (g != null) g.Apply();
            }
            // the car stays out of the frame: parked well under the land
            player.transform.position += Vector3.down * 500f;
            Physics.SyncTransforms();
            // no HUD over a pose matched to the owner's video (round 3)
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.enabled = false;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            cam.fieldOfView = 50f;
            foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_LOOK") ?? "").Split(';'))
            {
                var kv = part.Split(':');
                if (kv.Length < 3) continue;
                var e = kv[1].Split(','); var t = kv[2].Split(',');
                var eye = new Vector3(float.Parse(e[0], ci), float.Parse(e[1], ci), float.Parse(e[2], ci));
                var tgt = new Vector3(float.Parse(t[0], ci), float.Parse(t[1], ci), float.Parse(t[2], ci));
                // an optional fourth field: the vertical field of view (round 3: the dash camera's 68 degrees across)
                cam.fieldOfView = kv.Length >= 4 ? float.Parse(kv[3], ci) : 50f;
                PSXScreenshotTool.Shot(cam, "look_" + def.id + "_" + kv[0].Trim(), eye, Quaternion.LookRotation(tgt - eye, Vector3.up));
            }
            Debug.Log("[LakeLure] look shots of " + def.id + " written");
        }

        /// <summary>
        /// ROUND 3 (12-01): one job, several builds of the stage, each with its own switches, its stage lab, its
        /// look shots at the poses locked to the owner's video and its triangle count. The switches are read when
        /// the builder runs, so a pass sets them in this process.
        ///   LL_OUT    = the folder the passes write to (one sub-folder per pass)
        ///   LL_PASSES = "name|VAR=v,VAR=v;name|..." (an empty value unsets the variable)
        ///   LL_VENUE  = the venue (LakeLure), PSX_LOOK / PSX_LOOK_TOD as LookShots, LL_HEIGHT the frame height
        /// </summary>
        public static void Round3Job()
        {
            string outDir = System.Environment.GetEnvironmentVariable("LL_OUT");
            string venue = System.Environment.GetEnvironmentVariable("LL_VENUE") ?? "LakeLure";
            string root = Path.GetDirectoryName(Application.dataPath);
            var report = new StringBuilder();
            int.TryParse(System.Environment.GetEnvironmentVariable("LL_HEIGHT") ?? "0", out int h);
            foreach (var pass in (System.Environment.GetEnvironmentVariable("LL_PASSES") ?? "now|").Split(';'))
            {
                if (pass.Trim().Length == 0) continue;
                var parts = pass.Split('|');
                string name = parts[0].Trim();
                string dir = Path.Combine(outDir, name);
                Directory.CreateDirectory(dir);
                if (parts.Length > 1)
                    foreach (var kv in parts[1].Split(','))
                    {
                        int eq = kv.IndexOf('=');
                        if (eq <= 0) continue;
                        string v = kv.Substring(eq + 1).Trim();
                        System.Environment.SetEnvironmentVariable(kv.Substring(0, eq).Trim(), v.Length == 0 ? null : v);
                    }
                var t0 = System.DateTime.Now;
                try
                {
                    System.Environment.SetEnvironmentVariable("PSX_LAB_IDS", venue);
                    System.Environment.SetEnvironmentVariable("PSX_LAB_NOBUILD", System.Environment.GetEnvironmentVariable("LL_NOBUILD"));
                    StageLab.Run();
                    foreach (var f in new[] { "PSXRacing_stage_lab.txt", "PSXRacing_lab_build_log_" + venue + ".txt" })
                        if (File.Exists(Path.Combine(root, f))) File.Copy(Path.Combine(root, f), Path.Combine(dir, f), true);
                    if (System.Environment.GetEnvironmentVariable("PSX_LOOK") != null)
                    {
                        PSXScreenshotTool.HeightOverride = h;
                        System.Environment.SetEnvironmentVariable("PSX_LOOK_VENUE", venue);
                        LookShots();
                        PSXScreenshotTool.HeightOverride = 0;
                        foreach (var f in Directory.GetFiles(Path.Combine(root, "Screenshots"), "psx_look_" + venue + "_*.png"))
                        {
                            string to = Path.Combine(dir, Path.GetFileName(f));
                            if (File.Exists(to)) File.Delete(to);
                            File.Move(f, to);
                        }
                    }
                    else EditorSceneManagerOpen(venue);
                    // the scene's cost: every mesh drawn, its vertices and triangles, by the top object under the stage
                    long tris = 0, verts = 0; var byRoot = new SortedDictionary<string, long>();
                    foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        var m = mf.sharedMesh; if (m == null) continue;
                        long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3;
                        tris += t; verts += m.vertexCount;
                        var top = mf.transform; while (top.parent != null && top.parent.parent != null) top = top.parent;
                        string key = top.name.Split('_')[0];
                        byRoot[key] = (byRoot.TryGetValue(key, out long n) ? n : 0) + t;
                    }
                    var cs = new StringBuilder($"{venue} pass {name}: {verts} vertices, {tris} triangles in the scene's meshes\n");
                    foreach (var kv in byRoot) cs.AppendLine($"  {kv.Key}: {kv.Value}");
                    File.WriteAllText(Path.Combine(dir, "count.txt"), cs.ToString());
                    report.AppendLine($"pass {name}: built + lab + shots in {(System.DateTime.Now - t0).TotalMinutes:0.0} min; {verts} vertices, {tris} triangles");
                }
                catch (System.Exception e) { report.AppendLine($"pass {name} THREW {e}"); }
                File.WriteAllText(Path.Combine(outDir, "round3_job.txt"), report.ToString());
            }
            Debug.Log("[LakeLure] round 3 job: " + report);
        }

        static void EditorSceneManagerOpen(string venue) =>
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + venue + ".unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
    }
}

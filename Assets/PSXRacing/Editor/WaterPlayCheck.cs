using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE WATER, DRIVEN (water3-1221). The shared water physics (WaterBodies, LAB waterphys) in play mode with the
    /// real player car on its own pedals, the stage's rivals under their own drivers and traffic on the road, silent:
    ///   LAKE LURE     into the lake from beside the road; through a ford of the Rocky Broad on the throttle; parked in
    ///                 its current with the brake on; a rival into the lake (is it back in the race, does it block,
    ///                 does it blow up); a traffic car knocked into the lake
    ///   EMERALD ISLE  off the beach into the sea; along the wash with two wheels wet
    /// Every spot comes from the registered water surfaces and the ground's colliders, never from a typed coordinate.
    /// THE CHECK THAT WAS MISSING (water-1221's run said ALL HOLD with a dry car): every drive must first prove that
    /// the car was in the water - how deep, for how long - and a spot that is not found is a failure.
    /// Each drive prints a line every half second: what the car did, not only a verdict.
    /// With graphics on, frames from the game's own chase camera at the moments that matter: Screenshots\waterplay\.
    ///
    /// Env: PSX_WATERPHYS=1 (the row held on), PSX_WATERPLAY=lure,beach (none: no play mode), PSX_WATERPLAY_STEPS (scenes
    /// built and edit-mode frames taken first, in order; see Run). Writes PSXRacing_water_play_check.txt.
    /// -executeMethod PSXRacing.EditorTools.WaterPlayCheck.Run (no -quit: it exits itself).
    /// </summary>
    public static class WaterPlayCheck
    {
        static StringBuilder log => WaterDrive.Log;
        static int failures => WaterDrive.Failures;
        static void Check(bool ok, string what) => WaterDrive.Check(ok, what);
        static void Note(string s) => WaterDrive.Note(s);

        internal static string Env(string n, string d) { var s = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(s) ? d : s; }

        static void Save()
        {
            // every line at once: a run that dies still says how far it came
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_water_play_check.txt"), log.ToString()); } catch (IOException) { }
        }

        public static void Run()
        {
            log.Clear(); WaterDrive.Failures = 0; WaterDrive.Changed = Save;
            log.AppendLine("WATER PLAY CHECK " + System.DateTime.Now.ToString("MM-dd HH:mm") + ", graphics " + SystemInfo.graphicsDeviceType + ", PSX_WATERPHYS=" + Env("PSX_WATERPHYS", "unset"));
            ShaderUtil.allowAsyncCompilation = false;   // (no picture with a stand-in shader in it)
            // PSX_WATERPLAY_GO=file: the editor is open, and draws nothing until that file is there (one card, taken in turns)
            string go = Env("PSX_WATERPLAY_GO", "");
            if (go != "") { AssetDatabase.Refresh(); Debug.Log("[WaterPlay] open, waiting for " + go); while (!File.Exists(go)) System.Threading.Thread.Sleep(250); }
            // the steps before play, in order: "build:EmeraldIsle:PSX_BEACH_SHORE=0;shots:w3beach:PSX_W3_TAG=old;build:EmeraldIsle:..."
            foreach (var step in Env("PSX_WATERPLAY_STEPS", "").Split(';'))
            {
                var part = step.Trim().Split(':');
                if (part.Length < 2) continue;
                if (part.Length > 2)
                    foreach (var kv in part[2].Split(',')) { int eq = kv.IndexOf('='); if (eq > 0) System.Environment.SetEnvironmentVariable(kv.Substring(0, eq), kv.Substring(eq + 1)); }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (part[0] == "build")
                    {
                        TrackCatalog.TrackDef def = null;
                        foreach (var d in TrackCatalog.Scened) if (d.id == part[1]) def = d;
                        string p = def != null ? PSXRacingBuilder.BuildOneForLab(def) : null;
                        if (p != null) File.Copy(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt"),
                                                 Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log_" + part[1] + ".txt"), true);
                        Note($"scene built: {p ?? "NONE for " + part[1]} ({(part.Length > 2 ? part[2] : "as it ships")}) in {clock.Elapsed.TotalSeconds:0} s");
                    }
                    else if (part[0] == "shots")
                    {
                        System.Environment.SetEnvironmentVariable("PSX_WATERSHOT_SETS", part[1]);
                        System.Environment.SetEnvironmentVariable("PSX_WATERSHOT_KEEP", "1");
                        WaterShots.Run();
                        Note($"frames: {part[1]} ({(part.Length > 2 ? part[2] : "")}) in {clock.Elapsed.TotalSeconds:0} s");
                    }
                }
                catch (System.Exception e) { Check(false, step + " THREW " + e.Message); Debug.LogException(e); }
                if (part[0] == "shore") Check(PSXRacingBuilder.TreatSeas(part[1]), "the seas have their shore: " + part[1]);
                if (part[0] == "pace")
                {
                    System.Environment.SetEnvironmentVariable("PSX_PACE_SCENES", part[1]);
                    int bad = WaterPaceCheck.Go(); string root = Path.GetDirectoryName(Application.dataPath);
                    File.AppendAllText(Path.Combine(root, "PSXRacing_water_pace_steps.txt"), "== " + step.Trim() + "\n" + File.ReadAllText(Path.Combine(root, "PSXRacing_water_pace.txt")) + "\n");
                    Note($"pace: {part[1]} ({(part.Length > 2 ? part[2] : "as it is")}): {bad} failures, in {clock.Elapsed.TotalSeconds:0} s");
                }
            }
            string parts = Env("PSX_WATERPLAY", "lure,beach");
            if (parts == "none") { Finish(); EditorApplication.Exit(failures == 0 ? 0 : 1); return; }
            string first = parts.StartsWith("beach") ? "EmeraldIsle" : parts.StartsWith("city") ? "Charlotte" : "LakeLure";
            string scenePath = "Assets/PSXRacing/Scenes/" + first + ".unity";
            if (!File.Exists(scenePath)) { Check(false, scenePath + " is built"); Finish(); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(scenePath);
            // a scene built before WaterSurface has none on its lake and river: built now, as the builder does - or, with
            // PSX_WATERPLAY_DATA=1, left to StageWater's data in play, which is what a player with an old scene gets
            bool data = Env("PSX_WATERPLAY_DATA", "0") == "1";
            int n = 0, had = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != WaterLook.ShaderName) continue;
                if (r.GetComponent<WaterSurface>() != null) { if (data && r.name != "Sea") Object.DestroyImmediate(r.GetComponent<WaterSurface>()); else had++; continue; }
                if (data) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || r.name == "Sea") continue;
                r.gameObject.AddComponent<WaterSurface>().Build(mf.sharedMesh, r.transform.localToWorldMatrix, m.name.Contains("River") ? 3f : 4f);
                n++;
            }
            Note($"{first}: {had} water surfaces in the scene, {n} built before play{(data ? "; its lake and river from the data file in play (StageWater)" : "")}");
            Handoff(first);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        internal static void Handoff(string id)
        {
            RaceHandoff.ClearAll();
            RaceHandoff.TrackIndex = TrackCatalog.IndexOf(id);
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = false;
            RaceHandoff.FreeRoam = id == "Charlotte";
            RaceHandoff.TrafficLevel = TrafficLevels.Medium;
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("WaterPlayCheckRunner").AddComponent<WaterPlayCheckRunner>();
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "WATER PLAY CHECK: ALL HOLD." : failures + " FAILURE(S).");
            Save();
            Debug.Log("[WaterPlay]\n" + log);
        }
    }

    public class WaterPlayCheckRunner : MonoBehaviour
    {
        static string OutDir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "waterplay");

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            AudioListener.volume = 0f;
            WaterDrive.Picture = (name, png) => { Directory.CreateDirectory(OutDir); File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), png); };
            foreach (var part in WaterPlayCheck.Env("PSX_WATERPLAY", "lure,beach").Split(','))
            {
                string id = part.Trim() == "beach" ? "EmeraldIsle" : part.Trim() == "lure" ? "LakeLure" : part.Trim() == "city" ? "Charlotte" : null;
                if (id == null) continue;
                if (SceneManager.GetActiveScene().name != id)
                {
                    string scene = "Assets/PSXRacing/Scenes/" + id + ".unity";
                    if (!File.Exists(scene)) { WaterDrive.Check(false, scene + " is built"); continue; }
                    WaterPlayCheck.Handoff(id);
                    var op = EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
                    while (op != null && !op.isDone) yield return null;
                    yield return null;
                }
                // (seaspeed-1223) PSX_WATERROW="beach:owner|-1700/-111/59|12|chase,cockpit,high;lure:broad|river|12|chase": frames in a row at
                // these places instead of the drives; PSX_WATERROW_OLD="PSX/WaterOld,PSX/WaterFirst": again with these shaders
                string rows = WaterPlayCheck.Env("PSX_WATERROW", "");
                if (rows != "")
                {
                    foreach (var one in rows.Split(';'))
                    {
                        int c = one.IndexOf(':'); var f = one.Substring(c + 1).Split('|');
                        if (c < 0 || one.Substring(0, c).Trim() != part.Trim() || f.Length < 4) continue;
                        var row = WaterDrive.Row(f[0], f[1], int.Parse(f[2]), f[3].Split(','), WaterPlayCheck.Env("PSX_WATERROW_OLD", "").Split(','));
                        while (true)
                        {
                            bool more; try { more = row.MoveNext(); } catch (System.Exception e) { WaterDrive.Check(false, one + " THREW " + e.Message); Debug.LogException(e); break; }
                            if (!more) break;
                            yield return row.Current;
                        }
                    }
                    continue;
                }
                var drive = WaterDrive.Stage(id);
                while (drive.MoveNext()) yield return drive.Current;
            }
            WaterPlayCheck.Finish();
            EditorApplication.Exit(WaterDrive.Failures == 0 ? 0 : 1);
        }
    }
}

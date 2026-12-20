using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BLACK-1220 in PLAY MODE: the stage scene opened and played, so Unity static-batches it as the player does, then
    /// the chase frames of Black1220Shots taken from inside play (PSX_B20_SHOTS = "m;m;..."), and every static batch
    /// that holds the stage's wires listed. Silent (-psx-mute); run WITHOUT -quit (it exits itself).
    ///   -executeMethod PSXRacing.EditorTools.Black1220Play.Run
    /// </summary>
    [InitializeOnLoad]
    public static class Black1220Play
    {
        const string Key = "black1220.play";
        static int frames;
        static StringBuilder sb;
        static string Rep => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_black1220.txt");
        static void Say(string s)
        {
            if (sb == null) sb = new StringBuilder(File.Exists(Rep) ? File.ReadAllText(Rep) : "");
            sb.AppendLine(s); Debug.Log("[Black1220Play] " + s); File.WriteAllText(Rep, sb.ToString());
        }

        static Black1220Play()
        {
            if (!SessionState.GetBool(Key, false)) return;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            string id = Environment.GetEnvironmentVariable("PSX_B20_ID") ?? "LakeLure"; if (id == "") id = "LakeLure";
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
            if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say("no scene " + id); EditorApplication.Exit(1); return; }
            Say($"play: {id} opened {DateTime.Now:HH:mm:ss}");
            SessionState.SetBool(Key, true);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { if (frames > 0 && !EditorApplication.isPlayingOrWillChangePlaymode) Finish(); return; }
            frames++;
            if (frames < 90) return;
            EditorApplication.update -= Tick;
            try { Shots(); } catch (Exception e) { Say("THREW " + e); }
            Finish();
        }

        static void Finish()
        {
            SessionState.SetBool(Key, false);
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
            EditorApplication.Exit(0);
        }

        static void Shots()
        {
            Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            int inBatch = 0, wiresBatched = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.isPartOfStaticBatch) continue;
                inBatch++;
                if (r.name == "Town2Wires")
                {
                    wiresBatched++;
                    var mf = r.GetComponent<MeshFilter>();
                    var m = mf != null ? mf.sharedMesh : null;
                    Say($"Town2Wires IN A STATIC BATCH: mesh {(m != null ? m.name + " " + m.vertexCount + " v, index " + m.indexFormat + ", " + m.subMeshCount + " submeshes" : "none")}");
                }
            }
            Say($"play frame {frames}: {inBatch} renderers in static batches, the wires batched {wiresBatched}");
            // the census: every combined static batch, its size and index width, and the renderers drawn from it
            var byMesh = new System.Collections.Generic.Dictionary<Mesh, System.Collections.Generic.List<string>>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.isPartOfStaticBatch) continue;
                var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null) continue;
                if (!byMesh.TryGetValue(m, out var l)) byMesh[m] = l = new System.Collections.Generic.List<string>();
                l.Add(r.name);
            }
            int over = 0;
            foreach (var kv in byMesh)
            {
                bool big = kv.Key.vertexCount > 65535;
                if (big) over++;
                Say($"  batch {kv.Key.name}: {kv.Key.vertexCount} v, {kv.Key.indexFormat}, {kv.Value.Count} renderers{(big ? " OVER 65535" : "")}" +
                    (kv.Value.Contains("Furniture") || kv.Value.Contains("Furniture2") || big ? " [" + string.Join(",", kv.Value.GetRange(0, Mathf.Min(8, kv.Value.Count))) + "]" : ""));
            }
            Say($"  {byMesh.Count} combined batches, {over} over 65535 vertices");
            var cam = Camera.main;
            var s = new FarForestShots.Scene
            {
                id = "play", cam = cam, path = UnityEngine.Object.FindAnyObjectByType<TrackPath>(), sun = GameObject.Find("Sun")?.GetComponent<Light>(),
                globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(), dressing = UnityEngine.Object.FindAnyObjectByType<SeasonDress>(),
                forest = UnityEngine.Object.FindAnyObjectByType<MeshForest>(), sc = cam != null ? cam.GetComponent<StageCulling>() : null,
            };
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            s.player = car != null ? car.gameObject : null;
            if (cam == null || s.path == null || s.player == null) { Say($"play: parts missing cam {cam != null} path {s.path != null} car {s.player != null}"); return; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            FarForestShots.Pose(s, 800f, out var e0, out _, out _, out _);
            if (s.globals != null && s.sun != null) FarForestShots.Condition(s, "fall", "noon", e0);
            FarForestShots.H = 720;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            string tag = Environment.GetEnvironmentVariable("PSX_B20_TAG") ?? "PLAY";
            foreach (var p in (Environment.GetEnvironmentVariable("PSX_B20_SHOTS") ?? "").Split(';'))
            {
                if (!float.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float m)) continue;
                FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
                var tex = FarForestShots.Render(s, eye, rot, fov, shift);
                if (tex == null) { Say("render failed at " + m); continue; }
                File.WriteAllBytes(Path.Combine(dir, $"psx_b20_LakeLure_play{m:00000}_{tag}.jpg"), tex.EncodeToJPG(90));
                UnityEngine.Object.DestroyImmediate(tex);
                Say($"play frame at {m:0} m: eye {eye:F1}");
            }
            string iso = Environment.GetEnvironmentVariable("PSX_B20_ISO") ?? "";
            if (iso != "") { Black1220Shots.Isolate(s, iso, "LakeLure", tag); Say("isolate written to PSXRacing_black1220_iso.txt"); }
        }
    }
}

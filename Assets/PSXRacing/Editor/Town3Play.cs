using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BLDGMTN round 2 (12-21): ONE Unity run for the mountain towns' proof. First LakeLureTown2Proof.Run (the both-towns
    /// build, frames, counts, the edit tour, the culling drive), then the same scene in PLAY MODE (static batching as the
    /// player does it) and the town's frame cost there: the chase view every T3P_STEP metres through Lake Lure's town and
    /// village (4,900-7,950 m) and Bat Cave (10,900-11,900 m), each pose rendered at the owner's size and timed (submit +
    /// a one-pixel read back, the median of five), OLD and NEW by turns over the same poses, by day and by night, place by place (TownOLD / TownNEW
    /// shown one at a time). Silent (-psx-mute); run WITHOUT -quit (it exits itself).
    ///   -executeMethod PSXRacing.EditorTools.Town3Play.RunAll
    /// Report: T2_OUT/play_cost.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class Town3Play
    {
        const string Key = "town3.play";
        static int frames;
        static string Out => Environment.GetEnvironmentVariable("T2_OUT") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath), "T2Proof");
        static void Say(string s)
        {
            Directory.CreateDirectory(Out);
            File.AppendAllText(Path.Combine(Out, "play_cost.txt"), s + "\n");
            Debug.Log("[Town3Play] " + s);
        }

        static Town3Play()
        {
            if (!SessionState.GetBool(Key, false)) return;
            EditorApplication.update += Tick;
        }

        public static void RunAll()
        {
            try { LakeLureTown2Proof.Run(); }
            catch (Exception e) { Say("edit-mode proof THREW " + e); }
            Begin();
        }

        public static void Begin()
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "LakeLure") def = d;
            if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say("no LakeLure scene"); EditorApplication.Exit(1); return; }
            Say($"play: LakeLure opened {DateTime.Now:HH:mm:ss}");
            SessionState.SetBool(Key, true);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { if (frames > 0 && !EditorApplication.isPlayingOrWillChangePlaymode) Finish(); return; }
            frames++;
            if (frames < 120) return;
            EditorApplication.update -= Tick;
            try { Measure(); } catch (Exception e) { Say("THREW " + e); }
            Finish();
        }

        static void Finish()
        {
            SessionState.SetBool(Key, false);
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
            EditorApplication.Exit(0);
        }

        static void Measure()
        {
            var tOld = GameObject.Find("TownOLD"); var tNew = GameObject.Find("TownNEW");
            if (tOld == null || tNew == null) { Say("no TownOLD / TownNEW in the played scene"); return; }
            int inBatch = 0; foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.isPartOfStaticBatch) inBatch++;
            var cam = Camera.main;
            var s = new FarForestShots.Scene
            {
                id = "play", cam = cam, path = UnityEngine.Object.FindAnyObjectByType<TrackPath>(), sun = GameObject.Find("Sun")?.GetComponent<Light>(),
                globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(), dressing = UnityEngine.Object.FindAnyObjectByType<SeasonDress>(),
                forest = UnityEngine.Object.FindAnyObjectByType<MeshForest>(), sc = cam != null ? cam.GetComponent<StageCulling>() : null,
            };
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            s.player = car != null ? car.gameObject : null;
            if (cam == null || s.path == null || s.player == null) { Say($"parts missing cam {cam != null} path {s.path != null} car {s.player != null}"); return; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            FarForestShots.Pose(s, 5000f, out var e0, out _, out _, out _);
            if (s.sc != null) s.sc.Configure(cam);
            int W = int.Parse(Environment.GetEnvironmentVariable("T3P_W") ?? Environment.GetEnvironmentVariable("T2_W") ?? "3840"), H = int.Parse(Environment.GetEnvironmentVariable("T2_H") ?? "2054");
            float step = float.Parse(Environment.GetEnvironmentVariable("T3P_STEP") ?? "25", System.Globalization.CultureInfo.InvariantCulture);
            // the places by name: the village street is the one that decides
            var places = new[] { ("downtown + lake", 4900f, 6400f), ("inlet + lodge", 6400f, 6880f), ("VILLAGE STREET", 6880f, 7950f), ("Bat Cave", 10900f, 11900f) };
            var poses = new List<(int, Vector3, Quaternion, float)>();
            for (int k = 0; k < places.Length; k++)
                for (float m = places[k].Item2; m <= places[k].Item3; m += step) { FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out _); poses.Add((k, eye, rot, fov)); }
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            var rescan = typeof(SunShadows).GetField("scanned", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var rs = new Dictionary<string, MeshRenderer[]> { ["old"] = tOld.GetComponentsInChildren<MeshRenderer>(true), ["new"] = tNew.GetComponentsInChildren<MeshRenderer>(true) };
            void Show(string t) { tOld.SetActive(t == "old"); tNew.SetActive(t == "new"); rescan?.SetValue(null, false); }   // (the sun's list of what throws a shadow is made anew)
            double Time1(Vector3 eye, Quaternion rot, float fov)
            {
                cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = fov;
                StreetLights.Push(eye, rot * Vector3.forward);
                var best = new double[5];
                for (int k = 0; k < best.Length; k++)
                {
                    sw.Restart();
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                    var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    best[k] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(best); return best[2];
            }
            double Mid(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            double Mean(List<double> l) { double v = 0; foreach (var x in l) v += x; return v / Math.Max(1, l.Count); }
            Say($"PLAY MODE on {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}: {inBatch} renderers in static batches; {poses.Count} chase poses every {step:0} m at {W} x {H}; each pose the median of 5 (submit, sun shadows and all, and one pixel read back)");
            // what the town asks of a frame: its renderers in the view, their submeshes and triangles
            foreach (var t in new[] { "old", "new" })
            {
                Show(t); var sum = new double[places.Length, 4]; var most = new long[places.Length, 2];
                foreach (var p in poses)
                {
                    cam.transform.SetPositionAndRotation(p.Item2, p.Item3); cam.fieldOfView = p.Item4; var pl = GeometryUtility.CalculateFrustumPlanes(cam); long dr = 0, tr = 0; int rn = 0;
                    foreach (var r in rs[t]) { if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(pl, r.bounds)) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; int sub = r.sharedMaterials.Length; dr += sub; rn++; for (int i = 0; i < sub && r.subMeshStartIndex + i < mf.sharedMesh.subMeshCount; i++) tr += mf.sharedMesh.GetIndexCount(r.subMeshStartIndex + i) / 3; }
                    sum[p.Item1, 0] += dr; sum[p.Item1, 1] += tr; sum[p.Item1, 2] += rn; sum[p.Item1, 3]++; most[p.Item1, 0] = Math.Max(most[p.Item1, 0], dr); most[p.Item1, 1] = Math.Max(most[p.Item1, 1], tr);
                }
                for (int k = 0; k < places.Length; k++) Say($"  IN VIEW {t.ToUpper()} {places[k].Item1}: mean {sum[k, 0] / sum[k, 3]:0} draws, {sum[k, 1] / sum[k, 3]:0} triangles of the town ({sum[k, 2] / sum[k, 3]:0} renderers); most {most[k, 0]} draws, {most[k, 1]} triangles");
            }
            foreach (var hour in new[] { "noon", "night" })
            {
                if (s.globals != null && s.sun != null) FarForestShots.Condition(s, "fall", hour, e0); PSXScreenshotTool.SetNightGlow(hour == "night");
                var all = new Dictionary<string, List<double>[]>(); foreach (var t in new[] { "old", "new" }) { all[t] = new List<double>[places.Length]; for (int k = 0; k < places.Length; k++) all[t][k] = new List<double>(); }
                // warm both (shader and texture uploads), then by turns
                foreach (var t in new[] { "old", "new" }) { Show(t); foreach (var p in poses) Time1(p.Item2, p.Item3, p.Item4); }
                var turns = hour == "noon" ? new[] { "old", "new", "new", "old", "old", "new", "new", "old" } : new[] { "old", "new", "new", "old" };
                foreach (var t in turns)
                {
                    Show(t); Time1(poses[0].Item2, poses[0].Item3, poses[0].Item4); var here = new List<double>();
                    foreach (var p in poses) { double v = Time1(p.Item2, p.Item3, p.Item4); all[t][p.Item1].Add(v); if (p.Item1 == 2) here.Add(v); }
                    Say($"  {hour} turn {t}: village street mean {Mean(here):0.00} ms, p50 {Mid(here):0.00}, worst {here[here.Count - 1]:0.00}");
                }
                for (int k = 0; k < places.Length; k++)
                {
                    double o = Mean(all["old"][k]), n = Mean(all["new"][k]);
                    Say($"  {hour.ToUpper()} {places[k].Item1}: OLD mean {o:0.00} ms (p50 {Mid(all["old"][k]):0.00}), NEW mean {n:0.00} ms (p50 {Mid(all["new"][k]):0.00}), NEW - OLD {n - o:+0.00;-0.00} ms");
                }
            }
            UnityEngine.Object.Destroy(rt);
        }
    }
}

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
    /// village (4,900-8,100 m) and Bat Cave (10,700-11,900 m), each pose rendered at the owner's size and timed (submit +
    /// a one-pixel read back, the median of three), OLD then NEW then OLD then NEW over the same poses (TownOLD / TownNEW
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
            if (s.globals != null && s.sun != null) FarForestShots.Condition(s, "fall", "noon", e0);
            if (s.sc != null) s.sc.Configure(cam);
            int W = int.Parse(Environment.GetEnvironmentVariable("T2_W") ?? "3832"), H = int.Parse(Environment.GetEnvironmentVariable("T2_H") ?? "2054");
            float step = float.Parse(Environment.GetEnvironmentVariable("T3P_STEP") ?? "25", System.Globalization.CultureInfo.InvariantCulture);
            var poses = new List<(Vector3, Quaternion, float)>();
            foreach (var (a, b) in new[] { (4900f, 8100f), (10700f, 11900f) })
                for (float m = a; m <= b; m += step) { FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out _); poses.Add((eye, rot, fov)); }
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            double Time1(Vector3 eye, Quaternion rot, float fov)
            {
                cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = fov;
                StreetLights.Push(eye, rot * Vector3.forward);
                var best = new double[3];
                for (int k = 0; k < 3; k++)
                {
                    sw.Restart();
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                    var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    best[k] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(best); return best[1];
            }
            Say($"PLAY MODE: {inBatch} renderers in static batches; {poses.Count} chase poses every {step:0} m over 4,900-8,100 and 10,700-11,900 m at {W} x {H}, fall noon; OLD, NEW, OLD, NEW");
            var sums = new Dictionary<string, List<double>> { ["old"] = new List<double>(), ["new"] = new List<double>() };
            // warm both (shader and texture uploads), then four timed passes
            foreach (var t in new[] { "old", "new" }) { tOld.SetActive(t == "old"); tNew.SetActive(t == "new"); foreach (var p in poses) Time1(p.Item1, p.Item2, p.Item3); }
            foreach (var t in new[] { "old", "new", "old", "new" })
            {
                tOld.SetActive(t == "old"); tNew.SetActive(t == "new");
                var l = new List<double>();
                foreach (var p in poses) l.Add(Time1(p.Item1, p.Item2, p.Item3));
                sums[t].AddRange(l);
                l.Sort();
                double mean = 0; foreach (var v in l) mean += v; mean /= l.Count;
                Say($"  pass {t}: mean {mean:0.00} ms, p50 {l[l.Count / 2]:0.00}, p90 {l[(int)(l.Count * 0.9)]:0.00}, max {l[l.Count - 1]:0.00}");
            }
            foreach (var kv in sums)
            {
                var l = kv.Value; l.Sort(); double mean = 0; foreach (var v in l) mean += v; mean /= l.Count;
                Say($"  {kv.Key.ToUpper()} both passes: mean {mean:0.00} ms, p50 {l[l.Count / 2]:0.00}, p90 {l[(int)(l.Count * 0.9)]:0.00}");
            }
            UnityEngine.Object.Destroy(rt);
        }
    }
}

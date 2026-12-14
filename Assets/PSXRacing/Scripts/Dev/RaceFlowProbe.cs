using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// race-flow round 2 (2026-12-13): THE MEASURE of a race start, in the built game or the editor, for the
    /// three things the owner reported on PC113 (cars parked in the replay, cars heard behind the loading
    /// screen, trees changing as the race started). A measuring run only: PSX_RACEFLOW_PROBE=&lt;folder&gt;
    /// (with PSX_RACEFLOW=1 in a batch run; PSX_RACEFLOW2=0 for the start as PC113 had it).
    ///
    /// While it runs RaceFlow keeps the overview's lens still and holds the countdown a few seconds on the
    /// racing camera (RaceFlow.Probing), so two frames a moment apart differ only by what CHANGED in the
    /// scene. From each of the two views it saves the frame at +0, +0.5, +1, +2 and +4 s (the game camera
    /// rendered to a texture, no HUD) and compares each with the one before: the mean difference and the
    /// share of pixels that moved more than 32 levels, over the roadside band (the middle of the frame,
    /// where trees and buildings stand) and over the whole frame, every car's rectangle left out.
    /// raceflow_probe.txt carries those, what was heard behind the screen, how many tiles' trees were
    /// still cards at the lift and when the last handed over, and how much of the wait the replay kept.
    /// </summary>
    [DefaultExecutionOrder(10001)]   // its LateUpdate after RaceFlow's (10000): the frame is taken from the lens RaceFlow placed.
                                     // The first editor run took it before - the chase rig's pose in the "overview" frames too.
    public sealed class RaceFlowProbe : MonoBehaviour
    {
        static readonly float[] Marks = { 0f, 0.5f, 1f, 2f, 4f };
        const int W = 960;
        const byte Level = 32;

        readonly StringBuilder log = new StringBuilder();
        string dir, tag;
        float born;
        int overviewAt, racingAt;
        Color32[] prev;
        bool[] mask;
        int h;
        float treesZeroAt = -1f, lastLevel = -1f, levelAfterLift = -1f;
        int headSamples = -1, treesSeenAfterLift;
        bool wrote;

        void Awake()
        {
            dir = RaceFlow.ProbeDir;
            tag = RaceFlow.Round2 ? "new" : "old";
            born = Time.realtimeSinceStartup;
            try { Directory.CreateDirectory(dir); } catch { }
            var venue = TrackCatalog.At(RaceHandoff.TrackIndex);
            log.AppendLine("race-flow probe (" + (RaceFlow.Round2 ? "NEW: round 2 on" : "OLD: PSX_RACEFLOW2=0, the start as PC113 had it") + "), " +
                           (venue != null ? venue.id : "?") + ", " + (Application.isEditor ? "editor" : "built game " + Application.version) + ", " +
                           System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", sound " + (MasterOut.Muted ? "muted for the test (levels are what the game asked for)" : "ON"));
        }

        float T => Time.realtimeSinceStartup - born;

        void LateUpdate()
        {
            if (wrote) return;
            var rm = RaceManager.Instance;
            // the trees still handing over after the lift, and when the last one did
            if (RaceFlow.LiftAt >= 0f)
            {
                int trees = RaceFlow.WorldLoad.MeshTrees;
                if (trees > treesSeenAfterLift) treesSeenAfterLift = trees;
                if (trees == 0 && treesZeroAt < 0f) treesZeroAt = T;
                if (levelAfterLift < 0f && T - RaceFlow.LiftAt > 0.3f) levelAfterLift = MasterOut.Level;
            }
            lastLevel = MasterOut.Level;
            // how much of the wait is at the head of the recording when the countdown starts to run
            if (headSamples < 0 && RaceFlow.Active == null && RaceReplay.Instance != null)
                headSamples = RaceReplay.Instance.FrameCount;

            if (RaceFlow.LiftAt >= 0f && overviewAt < Marks.Length && T - RaceFlow.LiftAt >= Marks[overviewAt])
            {
                if (overviewAt == 0) { prev = null; }
                Shot(rm, "overview", overviewAt, T - RaceFlow.LiftAt);
                overviewAt++;
            }
            if (RaceFlow.RacingCameraAt >= 0f && overviewAt >= Marks.Length && racingAt < Marks.Length && T - RaceFlow.RacingCameraAt >= Marks[racingAt] + 0.05f)
            {
                if (racingAt == 0) { prev = null; }
                Shot(rm, "racing", racingAt, T - RaceFlow.RacingCameraAt);
                racingAt++;
            }
            bool done = racingAt >= Marks.Length || (RaceFlow.LiftAt >= 0f && T - RaceFlow.LiftAt > 30f) || T > 420f;
            if (done && (headSamples >= 0 || T > 420f)) Write();
        }

        void Shot(RaceManager rm, string view, int k, float at)
        {
            var cam = Camera.main;
            if (cam == null) { log.AppendLine("  no camera for " + view + " +" + Marks[k]); return; }
            int sw = Mathf.Max(320, Screen.width), sh = Mathf.Max(180, Screen.height);
            h = Mathf.Clamp(Mathf.RoundToInt(W * (float)sh / sw), 270, 1080);
            var rt = new RenderTexture(W, h, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest();
            if (!UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) { log.AppendLine("  no render request on this camera"); rt.Release(); Destroy(rt); return; }
            req.destination = rt;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, h), 0, 0);
            tex.Apply();
            RenderTexture.active = was;
            string name = "probe_" + tag + "_" + view + "_" + k + ".jpg";
            try { File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToJPG(90)); } catch { }
            var px = tex.GetPixels32();
            if (prev == null || prev.Length != px.Length)
            {
                // the first frame of a view: where the cars are (they stand still while the view does)
                mask = CarMask(rm, cam, W, h);
                log.AppendLine($"  {view} +{Marks[k]:0.0} s (at {at:0.00} s): {name}");
            }
            else
            {
                Diff(prev, px, mask, W, h, out float bandMean, out float bandPct, out float allMean, out float allPct);
                log.AppendLine($"  {view} +{Marks[k - 1]:0.0} -> +{Marks[k]:0.0} s (at {at:0.00} s): roadside band mean {bandMean:0.00} of 255, {bandPct:0.00} % of its pixels changed; whole frame mean {allMean:0.00}, {allPct:0.00} %   [{name}]");
            }
            prev = px;
            Destroy(tex);
            rt.Release();
            Destroy(rt);
        }

        /// <summary>Every car's rectangle on the frame, a sixth wider each way (true = left out).</summary>
        static bool[] CarMask(RaceManager rm, Camera cam, int w, int h)
        {
            var m = new bool[w * h];
            if (rm == null) return m;
            var cars = new List<CarController>(rm.allCars);

            foreach (var car in cars)
            {
                if (car == null || !car.gameObject.activeInHierarchy) continue;
                var b = new Bounds(car.transform.position + Vector3.up * 0.7f, new Vector3(5.2f, 2.2f, 5.2f));
                float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f;
                bool any = false;
                for (int i = 0; i < 8; i++)
                {
                    var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var v = cam.WorldToViewportPoint(c);
                    if (v.z <= 0.05f) continue;
                    any = true;
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
                if (!any) continue;
                float gx = (x1 - x0) / 6f, gy = (y1 - y0) / 6f;
                int ax = Mathf.Clamp(Mathf.FloorToInt((x0 - gx) * w), 0, w - 1), bx = Mathf.Clamp(Mathf.CeilToInt((x1 + gx) * w), 0, w - 1);
                int ay = Mathf.Clamp(Mathf.FloorToInt((y0 - gy) * h), 0, h - 1), by = Mathf.Clamp(Mathf.CeilToInt((y1 + gy) * h), 0, h - 1);
                for (int y = ay; y <= by; y++) for (int x = ax; x <= bx; x++) m[y * w + x] = true;
            }
            return m;
        }

        /// <summary>Two frames of one standing view: the mean difference (0-255, the three channels' mean)
        /// and the share of pixels with a channel more than <see cref="Level"/> apart, over the roadside
        /// band (rows 30-72 % up from the foot... the middle of the frame) and over the whole frame; masked
        /// pixels left out (pure).</summary>
        public static void Diff(Color32[] a, Color32[] b, bool[] mask, int w, int h, out float bandMean, out float bandPct, out float allMean, out float allPct)
        {
            long sumAll = 0, sumBand = 0;
            int nAll = 0, nBand = 0, cAll = 0, cBand = 0;
            int y0 = Mathf.RoundToInt(h * 0.30f), y1 = Mathf.RoundToInt(h * 0.72f);
            for (int y = 0; y < h; y++)
            {
                bool band = y >= y0 && y < y1;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (mask != null && mask[i]) continue;
                    int dr = Mathf.Abs(a[i].r - b[i].r), dg = Mathf.Abs(a[i].g - b[i].g), db = Mathf.Abs(a[i].b - b[i].b);
                    int d = dr + dg + db;
                    bool big = dr > Level || dg > Level || db > Level;
                    sumAll += d; nAll++; if (big) cAll++;
                    if (band) { sumBand += d; nBand++; if (big) cBand++; }
                }
            }
            allMean = nAll > 0 ? sumAll / (3f * nAll) : 0f; allPct = nAll > 0 ? 100f * cAll / nAll : 0f;
            bandMean = nBand > 0 ? sumBand / (3f * nBand) : 0f; bandPct = nBand > 0 ? 100f * cBand / nBand : 0f;
        }

        void Write()
        {
            wrote = true;
            log.AppendLine($"SOUND: master level behind the loading screen at most {RaceFlow.SoundMaxWhileUp:0.000} (0 = nothing of the scene heard), {RaceFlow.SourcesBehind} sources playing behind it; 0.3 s after the lift the level is {levelAfterLift:0.000}");
            log.AppendLine($"TREES: {RaceFlow.TreesAtLift} tiles' trees still cards when the screen lifted (at {RaceFlow.LiftAt:0.0} s); most seen after it {treesSeenAfterLift}; " +
                           (treesZeroAt >= 0f ? "the last handed over " + Mathf.Max(0f, treesZeroAt - RaceFlow.LiftAt).ToString("0.0") + " s after the lift" : "still handing over when the probe ended"));
            log.AppendLine($"REPLAY: {Mathf.Max(0, headSamples)} samples ({Mathf.Max(0, headSamples) / RaceReplay.SampleHz:0.0} s) of parked cars at the head of the recording when the countdown started to run; {RaceReplay.WaitSamplesSkipped} samples of the wait not kept");
            log.AppendLine("PROBE DONE");
            try { File.WriteAllText(Path.Combine(dir, "raceflow_probe_" + tag + ".txt"), log.ToString()); } catch { }
            Debug.Log("[RaceFlowProbe]\n" + log);
            Destroy(this);
        }
    }
}

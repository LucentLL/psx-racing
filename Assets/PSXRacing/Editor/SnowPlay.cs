using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (snow 12-21, round 4) ONE Unity run: the edit-mode pictures (SnowHDShots.Capture), then THE SNOW'S FRAME COST IN
    /// PLAY MODE (static batching and the game's own camera stack, as the player draws), stage by stage: the climate's
    /// day after snow at noon, chase views along the road (stages) or round the car (the city), each rendered at
    /// 1920 x 1080 and timed (submit + a one-pixel read back, the median of three), for OLD (the turf), NEW, and NEW
    /// with one part off at a time: the bank, the near crust, sparkle, the second normal read, the drifts, the deep
    /// patches, the road grain. Two interleaved passes. Silent (batch mode, -psx-mute); run WITHOUT -quit.
    ///   -executeMethod PSXRacing.EditorTools.SnowPlay.RunAll      PSX_SNOWPLAY = "LakeLure,ChimneyRock,Charlotte"
    /// Report: PSXRacing_snowplay.txt beside Assets.
    /// </summary>
    [InitializeOnLoad]
    public static class SnowPlay
    {
        const string KeyOn = "snowplay.on", KeyK = "snowplay.k";
        static int frames;
        static string OutFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_snowplay.txt");
        static void Say(string s) { File.AppendAllText(OutFile, s + "\n"); Debug.Log("[SnowPlay] " + s); }
        static string[] Ids => (Environment.GetEnvironmentVariable("PSX_SNOWPLAY") ?? "LakeLure,ChimneyRock,Charlotte").Split(',');

        static SnowPlay()
        {
            if (!SessionState.GetBool(KeyOn, false)) return;
            EditorApplication.update += Tick;
        }

        public static void RunAll()
        {
            if (File.Exists(OutFile)) File.Delete(OutFile);
            if (Environment.GetEnvironmentVariable("PSX_SNOWPLAY_NOPICS") != "1")
                try { SnowHDShots.Capture(); } catch (Exception e) { Say("pictures THREW " + e); }
            SessionState.SetInt(KeyK, 0);
            Begin();
        }

        static void Begin()
        {
            int k = SessionState.GetInt(KeyK, 0);
            var ids = Ids;
            if (k >= ids.Length) { SessionState.SetBool(KeyOn, false); Say("DONE " + DateTime.Now.ToString("HH:mm:ss")); EditorApplication.Exit(0); return; }
            var def = Array.Find(TrackCatalog.All, d => d.id == ids[k].Trim());
            if (def == null || !PSXScreenshotTool.Open(def, out _, out _)) { Say("no " + ids[k] + " scene"); SessionState.SetInt(KeyK, k + 1); Begin(); return; }
            Say(ids[k] + ": opened " + DateTime.Now.ToString("HH:mm:ss"));
            SessionState.SetBool(KeyOn, true);
            frames = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                // back in edit mode after a stage: the next one
                if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool("snowplay.measured", false))
                {
                    SessionState.SetBool("snowplay.measured", false);
                    SessionState.SetInt(KeyK, SessionState.GetInt(KeyK, 0) + 1);
                    EditorApplication.update -= Tick;
                    Begin();
                }
                return;
            }
            frames++;
            if (frames < 150) return;
            if (SessionState.GetBool("snowplay.measured", false)) return;
            try { Measure(Ids[SessionState.GetInt(KeyK, 0)].Trim()); } catch (Exception e) { Say("THREW " + e); }
            SessionState.SetBool("snowplay.measured", true);
            EditorApplication.ExitPlaymode();
        }

        static void Measure(string venue)
        {
            var cam = Camera.main;
            var path = UnityEngine.Object.FindAnyObjectByType<TrackPath>();
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>();
            if (cam == null || car == null) { Say("parts missing: camera " + (cam != null) + ", car " + (car != null)); return; }
            foreach (var cm in cam.GetComponents<MonoBehaviour>()) if (cm is ChaseCamera) cm.enabled = false;
            bool city = UnityEngine.Object.FindAnyObjectByType<City.CityWorld>() != null;
            // the climate's day after snow (as SnowHDShots)
            string cv = city ? "Charlotte" : venue;
            int day = LifeRules.DayNumber(new DateTime(2001, 1, 22));
            int d0 = LifeRules.DayNumber(new DateTime(1999, 12, 1)), d1 = LifeRules.DayNumber(new DateTime(2008, 3, 1));
            for (int d = d0; d < d1; d++) { var c = Seasons.At(d, TimeOfDay.Noon, cv); if (c.snowDepthCm >= 3f && c.precip == PrecipKind.None && !c.fog) { day = d; break; } }
            RaceHandoff.CalendarDay = day; Seasons.VenueOverride = cv; Seasons.Forced = null; Seasons.Invalidate();
            Seasons.Forced = Seasons.At(day, TimeOfDay.Noon, cv);
            // the dress the forced weather calls for (Redress alone re-applies the one the scene woke in: fall)
            var sdr = UnityEngine.Object.FindAnyObjectByType<SeasonDress>();
            if (sdr != null) sdr.Apply(Seasons.CurrentDress);
            if (sun != null) TimeOfDay.Apply(TimeOfDay.Noon, sun);
            if (globals != null) globals.Apply();
            Say(venue + ": dress " + SeasonDress.AppliedDress + " (" + LifeRules.DateLabel(day) + "), HD twins " + SnowHD.Count);

            var poses = new List<(Vector3, Quaternion)>();
            if (!city && path != null && path.Count > 60)
            {
                for (int i = 20; i < path.Count - 12 && poses.Count < 30; i += Mathf.Max(10, (path.Count - 32) / 30))
                {
                    Vector3 p0 = path.GetPoint(i), p1 = path.GetPoint(i + 4);
                    Vector3 f = p1 - p0; f.y = 0f; f.Normalize();
                    Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
                    Vector3 pos = p0 + r * 1.8f + Vector3.up * 0.35f;
                    Vector3 eye = pos - f * 6.2f + Vector3.up * 2.1f;
                    poses.Add((eye, Quaternion.LookRotation(pos + Vector3.up * 0.9f + f * 22f - eye)));
                }
            }
            else
            {
                Vector3 pos = car.transform.position;
                for (int a = 0; a < 12; a++)
                {
                    Vector3 f = Quaternion.Euler(0f, a * 30f, 0f) * car.transform.forward; f.y = 0f; f.Normalize();
                    Vector3 eye = pos - f * 6.2f + Vector3.up * 2.1f;
                    poses.Add((eye, Quaternion.LookRotation(pos + Vector3.up * 0.9f + f * 22f - eye)));
                }
            }
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            double Time1(Vector3 eye, Quaternion rot)
            {
                cam.transform.SetPositionAndRotation(eye, rot);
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
            var configs = new (string name, Action set)[]
            {
                ("OLD", () => Set(false, true, Vector4.zero, true, false)),
                ("NEW", () => Set(true, true, Vector4.zero, true, false)),
                ("NEW-bank", () => Set(true, false, Vector4.zero, true, false)),
                ("NEW-near+sparkle", () => Set(true, true, new Vector4(1, 1, 0, 0), true, false)),
                ("NEW-normal2", () => Set(true, true, new Vector4(0, 0, 1, 0), true, false)),
                ("NEW-drifts+deep+grain", () => Set(true, true, new Vector4(0, 0, 0, 1), false, true)),
                ("NEW-all parts", () => Set(true, false, new Vector4(1, 1, 1, 1), false, true)),
            };
            var sums = new Dictionary<string, List<double>>();
            foreach (var c in configs) { sums[c.name] = new List<double>(); c.set(); foreach (var p in poses) Time1(p.Item1, p.Item2); }   // warm
            for (int pass = 0; pass < 4; pass++)
                foreach (var c in configs)
                {
                    c.set();
                    foreach (var p in poses) sums[c.name].Add(Time1(p.Item1, p.Item2));
                }
            Set(true, true, Vector4.zero, true, false);
            double Mean(List<double> l) { double m = 0; foreach (var v in l) m += v; return m / Math.Max(1, l.Count); }
            double old = Mean(sums["OLD"]), nw = Mean(sums["NEW"]);
            Say($"{venue}: {poses.Count} poses x 4 passes, 1920 x 1080, noon, play mode. OLD {old:0.00} ms, NEW {nw:0.00} ms (NEW - OLD {nw - old:+0.00;-0.00})");
            foreach (var c in configs)
            {
                var l = sums[c.name]; l.Sort();
                Say($"  {c.name,-14} mean {Mean(l):0.00}  p50 {l[l.Count / 2]:0.00}  p90 {l[(int)(l.Count * 0.9)]:0.00}   vs NEW {Mean(l) - nw:+0.00;-0.00}");
            }
            UnityEngine.Object.Destroy(rt);
        }

        static void Set(bool live, bool bank, Vector4 off, bool deep, bool grainOff)
        {
            SnowHD.PartsOff = off; SnowHD.GrainOff = grainOff;
            SnowWindrow.Shown = bank;
            SnowHD.Live = live;
            SnowHD.DeepBlend = deep;
            SnowHD.PushGlobals();
            SeasonDress.Redress();
        }
    }
}

using System;
using System.Collections;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (clouds-1224) THE CLOUDS OVER A WHILE, in the game: the same place, day and hour under the old clouds and under CLOUDS
    /// THAT STAND (VolumetricClouds.Calm), the owner's CLOUDS: REAL EDGES on, as he plays.
    ///   standing: the game's own chase camera, 0, 2, 10 and 60 s, and a pause (two pictures half a second apart, compared)
    ///   the car's paint: a close look at the bonnet, 0 and 6 s
    ///   driving: the camera along the road at PSX_WLCLOUD_SPEED m/s (45), 0, 0.5, 1 and 2 s
    /// PSX_WLSHOTS_STATES=clouds PSX_WLSHOTS_CITY=i77 PSX_WLSHOTS_HOUR=4 PSX_CLOUD_DAY=168 PSX_WLCLOUD_LOOKS=old,new
    /// (i77b: slide 8's stretch of 12-24, four kilometres on from i77, his slide 9: the minute, driving and the other hours and
    /// weathers there, one picture up the road each, with the night's moon and a wet road; the pause, the paint and "drift" at i77)
    /// </summary>
    public partial class WeatherLayerShotsRunner
    {
        IEnumerator Clouds(string place)
        {
            WeatherLayers.Separate = true;
            RaceHandoff.Picks = new WeatherPicks(2, 1, 0, 0, 0);   // summer, partly cloudy, dry
            bool calm0 = VolumetricClouds.Calm, soft0 = VolumetricClouds.Soft, fine0 = VolumetricClouds.FineEdges;
            Vector3 f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f), stood = car.transform.position;
            float speed = float.Parse(WeatherLayerShots.Env("PSX_WLCLOUD_SPEED", "45"), I);
            if (place.EndsWith("i77b"))   // the pictures that matter most, before anything else
            {
                foreach (bool on in new[] { true, false })
                {
                    VolumetricClouds.Calm = VolumetricClouds.Soft = on; VolumetricClouds.FineEdges = true; rig.on = false; SameSky();
                    RaceHandoffApplier.RefreshWorld();
                    for (int k = 0; k < 60; k++) yield return null;
                    bool good = CloudState("first " + (on ? "new" : "old"));
                    yield return At(default, default, 0f, false, () => Shot(place + "_clouds_first_" + (on ? "new" : "old")), 0);
                    if (!good) { Say("  STOPPED: the sky does not read the clouds' own map"); yield break; }
                }
            }
            foreach (var raw in WeatherLayerShots.Env("PSX_WLCLOUD_LOOKS", "old,new").Split(','))
            {
                string look = raw.Trim(); bool slide8 = place.EndsWith("i77b");
                if (slide8 && look == "drift") continue;
                bool drives = !slide8 || look.EndsWith("drive");
                if (look == "tour") { if (slide8) yield return CloudTour(place, f, "sunset,overcast_noon,night"); RaceHandoff.Picks = new WeatherPicks(2, 1, 0, 0, 0); continue; }
                VolumetricClouds.Calm = !look.StartsWith("old"); VolumetricClouds.Soft = look.StartsWith("new"); VolumetricClouds.FineEdges = !look.EndsWith("plain");   // "drift": slow, under the old light
                rig.on = false; SameSky();
                RaceHandoffApplier.RefreshWorld();
                for (int k = 0; k < (slide8 ? 40 : 150); k++) yield return null;
                VolumetricClouds.CloudsFor(Seasons.Now, out var cov, out var slab, out var wind);
                Say($"  clouds {look}: calm {VolumetricClouds.Calm}, soft {VolumetricClouds.Soft}, edges {VolumetricClouds.FineEdges}, running {VolumetricClouds.Active}; cover {cov.x:0.00}, kind {cov.y:0.00}, base {slab.x:0} m, tallest {slab.y:0} m, wind {wind.magnitude:0.0} m/s; sky {Seasons.Now.sky}");
                string tag = place + "_clouds_" + look.Replace("drive", "");
                float driven = 0f, t0 = Time.time, cpu0 = (float)VolumetricClouds.TickMsTotal; int n0 = VolumetricClouds.TickCount;
                foreach (int s in slide8 ? drives ? new int[0] : new[] { 0, 2, 10, 60 } : new[] { 0, 10 })
                {
                    // (the clouds' own steps at 60 a second, without drawing the frames between: a minute was 1800 pictures of a city)
                    if (slide8) { float to = s - (Time.time - t0) - driven; int n = Mathf.RoundToInt(to * 60f); if (n > 0) { VolumetricClouds.Drive(Camera.main.transform.position, Vector3.zero, n, 1f / 60f); driven += n / 60f; } }
                    else while (Time.time - t0 < s - 0.01f) yield return null;
                    yield return At(default, default, 0f, false, () => Shot(tag + "_stand_" + s.ToString("00")), 0);
                }
                Say($"     the map's processor cost {(VolumetricClouds.TickMsTotal - cpu0) / Mathf.Max(1, VolumetricClouds.TickCount - n0):0.000} ms a frame");
                if (look == "drift") continue;
                if (!slide8) {
                // a pause
                Time.timeScale = 0f;
                for (int k = 0; k < 160; k++) yield return null;
                Color32[] a = null, b = null;
                yield return At(default, default, 0f, false, () => a = Pixels(), 0);
                for (int k = 0; k < 15; k++) yield return null;
                yield return At(default, default, 0f, false, () => b = Pixels(), 0);
                Say("     paused, half a second apart, the upper half of the picture: " + Differ(a, b, b.Length / 2, b.Length));
                Time.timeScale = 1f;
                // the paint
                Vector3 bonnet = car.transform.position + f * 1.2f + Vector3.up * 0.7f, eye = bonnet + f * 1.6f + r * 1.3f + Vector3.up * 0.9f;
                foreach (int s in new[] { 0, 6 })
                {
                    yield return At(eye, Quaternion.LookRotation(bonnet - eye), 45f, true, () => Shot(tag + "_paint_" + s), 10);
                    for (int k = 0; k < 170; k++) yield return null;
                }
                }
                if (!drives) continue;
                // on the road: the camera alone goes (the sky is what is looked at)
                float d0 = Time.time; Vector3 from = stood + Vector3.up * 1.6f; Quaternion up = Quaternion.LookRotation(f + Vector3.up * 0.22f);
                rig.rot = up; rig.fov = 62f; rig.on = true; int shot = 0; float[] when = { 3f, 3.5f, 4f, 5f };
                while (shot < when.Length)
                {
                    float t = Time.time - d0;
                    rig.pos = from + f * (speed * (t - 3f)) + Vector3.up * Mathf.Max(0f, t - 3f) * 2f;
                    if (t >= when[shot] - 0.01f) { int s = Mathf.RoundToInt((when[shot] - 3f) * 10f); late = () => Shot(tag + "_drive_" + s.ToString("00")); lateWait = 0; shot++; }
                    yield return null;
                }
                rig.on = false;
            }
            if (place.EndsWith("i77b")) yield return CloudTour(place, f, "wet_sunset,storm_noon,dawn,noon,overcast_sunset");
            VolumetricClouds.Calm = calm0; VolumetricClouds.Soft = soft0; VolumetricClouds.FineEdges = fine0;
        }

        /// <summary>Other hours and weathers, old beside new: up the road, and for the wet road from low over it.</summary>
        IEnumerator CloudTour(string place, Vector3 f, string ids)
        {
            int hour0 = RaceHandoff.TimeOfDayIndex;
            VolumetricClouds.FineEdges = true;
            foreach (var (id, hour, sky, road) in new[] { ("noon", TimeOfDay.Noon, 1, 0), ("overcast_noon", TimeOfDay.Noon, 2, 0), ("storm_noon", TimeOfDay.Noon, 3, 0), ("night", TimeOfDay.Night, 1, 0),
                         ("sunset", TimeOfDay.Sunset, 1, 0), ("wet_sunset", TimeOfDay.Sunset, 1, 2), ("dawn", TimeOfDay.Dawn, 1, 0), ("afternoon", TimeOfDay.Afternoon, 1, 0), ("overcast_sunset", TimeOfDay.Sunset, 2, 0) })
            {
                if (Array.IndexOf(ids.Split(','), id) < 0) continue;
                RaceHandoff.TimeOfDayIndex = hour;
                RaceHandoff.Picks = new WeatherPicks(2, sky, 0, road, road > 0 ? 1 : 0);
                foreach (bool on in new[] { false, true })
                {
                    VolumetricClouds.Calm = VolumetricClouds.Soft = on;
                    rig.on = false; RaceHandoffApplier.RefreshWorld();
                    for (int k = 0; k < 130; k++) yield return null;
                    PSXTexDecode.StampAll();
                    Vector3 eye = car.transform.position + f * 6f + Vector3.up * (road > 0 ? 0.9f : 1.6f);
                    Quaternion q = Quaternion.LookRotation(f + Vector3.up * (road > 0 ? -0.02f : 0.25f));

                    if (id == "night") { Vector3 m = Shader.GetGlobalVector("_PSXMoonDir"); Say($"     the moon {m}"); if (m.y > 0.05f) q = Quaternion.LookRotation(m + Vector3.down * 0.15f); }
                    yield return At(eye, q, 62f, true, () => Shot(place + "_clouds_tour_" + id + (on ? "_new" : "_old")), 20);
                }
                Say($"     tour {id}: {Seasons.FiveLine(Seasons.Now, Seasons.Current)}, sky {Seasons.Now.sky}, clouds running {VolumetricClouds.Active}");
            }
            RaceHandoff.TimeOfDayIndex = hour0; rig.on = false;
        }

        /// <summary>Old and new under the same field of clouds: the wind's way so far is put to one place.</summary>
        static void SameSky()
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            typeof(VolumetricClouds).GetField("wind", F)?.SetValue(null, new Vector2(4000f, 2500f));
            typeof(VolumetricClouds).GetField("rise", F)?.SetValue(null, 0f);
        }

        /// <summary>What the sky really reads: the finished map by name, each target's least and most, the clock, the values.
        /// False: it is not the clouds' own map, and no picture is worth taking.</summary>
        bool CloudState(string when)
        {
            var bind = typeof(VolumetricClouds).GetMethod("Bind", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (bind != null)
            {
                var go = (Action)Delegate.CreateDelegate(typeof(Action), bind); go();
                var sw = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 10000; k++) go();
                Say($"  the inputs said again: {sw.Elapsed.TotalMilliseconds / 10.0:0.00} microseconds a step");
            }
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            object Get(string n) => typeof(VolumetricClouds).GetField(n, F)?.GetValue(null);
            var g = Shader.GetGlobalTexture("_PSXVolMap"); var a = Get("mapA") as RenderTexture; var b = Get("mapB") as RenderTexture;
            bool ours = g != null && (g == a || g == b);
            Say($"  CLOUD STATE {when}: the sky reads {(g == null ? "NOTHING" : g.name + " " + g.width + "x" + g.height)}{(ours ? "" : " (NOT THE CLOUDS' OWN MAP)")}, on {Shader.GetGlobalFloat("_PSXVolOn")}, active {VolumetricClouds.Active}, paused {VolumetricClouds.Paused}, " +
                $"standing {PictureClock.Standing}, ticks {VolumetricClouds.TickCount}, since reset {Get("sinceReset")}, frame {Time.frameCount}, async {UnityEditor.ShaderUtil.allowAsyncCompilation}, compiling {UnityEditor.ShaderUtil.anythingCompiling}");
            float widest = 0f;
            foreach (var n in new[] { "mapA", "mapB", "compact", "range" })
            {
                var m = Get(n) as RenderTexture; if (m == null) { Say("     " + n + ": none"); continue; }
                var t = new Texture2D(m.width, m.height, TextureFormat.RGBAFloat, false, true); var old = RenderTexture.active; RenderTexture.active = m;
                t.ReadPixels(new Rect(0, 0, m.width, m.height), 0, 0); RenderTexture.active = old;
                Vector4 lo = Vector4.one * 1e9f, hi = -lo; foreach (var v in t.GetPixelData<Vector4>(0)) { lo = Vector4.Min(lo, v); hi = Vector4.Max(hi, v); }
                DestroyImmediate(t); if (n == "mapA" || n == "mapB") widest = Mathf.Max(widest, hi.w - lo.w);
                Say($"     {n}: made {m.IsCreated()}, {lo.ToString("0.###")} to {hi.ToString("0.###")}");
            }
            var s = new System.Text.StringBuilder("    ");
            foreach (var n in new[] { "_PSXVolCov", "_PSXVolSlab", "_PSXVolLightDir", "_PSXVolEye", "_PSXVolCalm", "_PSXVolLook", "_PSXVolForm", "_PSXVolThin", "_PSXVolSoft", "_PSXVolHere", "_PSXVolFine", "_PSXVolDrift", "_PSXVolCells" })
                s.Append(' ').Append(n.Substring(7)).Append(Shader.GetGlobalVector(n).ToString("0.####"));
            Say(s.ToString());
            return ours && widest > 0.05f;
        }

        static Color32[] Pixels()
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 960; CarDotsShots.H = 540;
            CarDotsShots.BeforeRender = LightLookShots.QueueForest;
            var tex = CarDotsShots.Render(Camera.main, FindAnyObjectByType<PSXCameraOutput>(), true);
            CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            var px = tex.GetPixels32(); Destroy(tex); return px;
        }

        static string Differ(Color32[] a, Color32[] b, int from, int to)
        {
            long s = 0; int over = 0, most = 0;
            for (int i = from; i < to; i++) { int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)); s += d; if (d > 2) over++; if (d > most) most = d; }
            return $"mean {(double)s / (to - from):0.000} levels, over 2 levels {100.0 * over / (to - from):0.00} %, most {most}";
        }
    }
}

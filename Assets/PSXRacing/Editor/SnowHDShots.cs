using System.Text;
using UnityEngine;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (snow 12-21) THE SNOW HD BENCH: OLD | NEW of the LAB row "snowhd" (SnowHD.Live) with snow lying after a
    /// snowfall (overcast, nothing falling, so the ground is what the frame shows), at mountain stages and Charlotte
    /// route starts, from the chase camera and the driver's eye, at noon and at dusk. Edit mode, as WeatherLookShots.
    ///   PSX_SNOW_STAGES "BlueRidge:0.42,ChimneyRock:0.5" (stage id : share of the path), PSX_SNOW_ROUTES "tryon,independence"
    /// Frames: Screenshots\snowhd_{place}_{cam}_{hour}_{OLD|NEW}.png; notes and the frame cost in PSXRacing_snowhd.txt.
    /// (fleet 5.6) EDIT MODE DRAWS THE OLD CROSSED CARDS for every tree and no static batches: judge trees and cost with
    /// SnowPlay (play mode), not here.
    /// </summary>
    public static class SnowHDShots
    {
        static StringBuilder notes;
        static GameObject playerGO;

        public static void Capture()
        {
            notes = new StringBuilder();
            string stages = System.Environment.GetEnvironmentVariable("PSX_SNOW_STAGES");
            if (string.IsNullOrEmpty(stages)) stages = "LakeLure:0.4,ChimneyRock:0.5,LakeLure:0.58";   // (round 4) 0.52: Lake Lure's town, its roofs
            string routes = System.Environment.GetEnvironmentVariable("PSX_SNOW_ROUTES");
            if (string.IsNullOrEmpty(routes)) routes = "tryon,independence";
            bool was = SnowHD.Live;
            PSXScreenshotTool.HeightOverride = 1080;   // (round 3) his resolution, not the game's tool default
            try { CompileCheck(); } catch (System.Exception e) { Note("COMPILE CHECK FAILED: " + e.Message); }
            try
            {
                foreach (var s in stages.Split(','))
                {
                    var kv = s.Split(':');
                    float f = kv.Length > 1 && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ff) ? ff : 0.42f;
                    try { Mountain(kv[0].Trim(), f); } catch (System.Exception e) { Note("STAGE " + kv[0] + " FAILED: " + e.Message); }
                }
                try { City(routes.Split(',')); } catch (System.Exception e) { Note("CITY FAILED: " + e.Message); }
            }
            finally { SnowHD.Live = was; PSXScreenshotTool.HeightOverride = 0; }
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_snowhd.txt"), notes.ToString());
            Debug.Log("[SnowHD] done");
        }

        static void Mountain(string id, float share)
        {
            var def = System.Array.Find(TrackCatalog.All, d => d.id == id);
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Note("no " + id + " scene"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) cv.enabled = false;
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count < 50) { Note("no " + id + " path"); return; }
            int i = Mathf.Clamp(Mathf.RoundToInt(share * path.Count), 2, path.Count - 12);
            Vector3 p0 = path.GetPoint(i), p1 = path.GetPoint(i + 4);
            Vector3 fwd = p1 - p0; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 pos = p0 + right * 1.8f + Vector3.up * 0.35f;
            Place(player, pos, Quaternion.LookRotation(fwd, Vector3.up));
            Note(id + " at path " + i + "/" + path.Count + " (" + pos.x.ToString("0") + ", " + pos.z.ToString("0") + ")");
            playerGO = player; Shoot(cam, id, id + Mathf.RoundToInt(share * 100f), pos, fwd, right);
        }

        static void City(string[] routes)
        {
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "Charlotte");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Note("no Charlotte scene"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) cv.enabled = false;
            var map = CityMap.Get();
            if (map == null) { Note("no city map"); return; }
            PSXRacingBuilder.EnsureCityTextures();
            // THE CITY TREES' SNOW LOAD: does the mesh-tree kit's every material carry PSX/Lit's _LeafSnow?
            var kit = CityTreeKit.Get();
            if (kit == null || kit.variants == null) Note("city tree kit: none in this sandbox (cards only)");
            else
            {
                var seen = new System.Collections.Generic.HashSet<Material>(); int with = 0;
                foreach (var v in kit.variants)
                {
                    if (v == null) continue;
                    foreach (var f in v.GetType().GetFields())
                    {
                        var val = f.GetValue(v);
                        if (val is Material mm && seen.Add(mm) && mm.HasProperty("_LeafSnow") && mm.GetVector("_LeafSnow").x != 0f) with++;
                        if (val is Material[] ma) foreach (var x in ma) if (x != null && seen.Add(x) && x.HasProperty("_LeafSnow") && x.GetVector("_LeafSnow").x != 0f) with++;
                    }
                }
                Note("city tree kit: " + seen.Count + " materials, " + with + " carry a snow load (_LeafSnow)");
            }
            var world = Object.FindAnyObjectByType<CityWorld>();
            GameObject made = null;
            if (world == null) { made = new GameObject("~snowWorld"); world = made.AddComponent<CityWorld>(); }
            try
            {
                foreach (var rid in routes)
                {
                    var r = map.RouteById(rid.Trim());
                    if (r == null || r.edges == null || r.edges.Length == 0) { Note("no route " + rid); continue; }
                    // the route's start, right-hand lane
                    float acc = 0f; bool ok = false; Vector3 pos = default, fwd = default;
                    for (int k = 0; k < r.edges.Length && k < r.dirs.Length; k++)
                    {
                        var e = map.edges[r.edges[k]];
                        if (acc + e.length < r.startM) { acc += e.length; continue; }
                        float into = Mathf.Clamp(r.startM - acc, 0f, e.length);
                        bool fd = r.dirs[k] > 0;
                        float s = fd ? into : e.length - into;
                        Vector2 p = e.PointAt(s), t2 = e.TangentAt(s) * (fd ? 1f : -1f);
                        fwd = new Vector3(t2.x, 0f, t2.y).normalized;
                        Vector3 rt = new Vector3(t2.y, 0f, -t2.x).normalized;
                        pos = new Vector3(p.x, e.YAt(s) + 0.35f, p.y) + rt * (e.oneway ? 0f : e.width * 0.25f);
                        Note("route " + rid + ": edge '" + e.name + "' at (" + pos.x.ToString("0") + ", " + pos.z.ToString("0") + ")");
                        ok = true; break;
                    }
                    if (!ok) { Note("route " + rid + ": no start"); continue; }
                    Place(player, pos, Quaternion.LookRotation(fwd, Vector3.up));
                    world.EnsureRing(pos, 2);
                    playerGO = player; Shoot(cam, "Charlotte", "city_" + rid.Trim(), pos, fwd, Vector3.Cross(Vector3.up, fwd).normalized);
                }
            }
            finally { if (made != null) { world.DropAll(); Object.DestroyImmediate(made); } }
        }

        static void Place(GameObject player, Vector3 pos, Quaternion rot)
        {
            var car = player.GetComponent<CarController>();
            if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
        }

        static void Shoot(Camera cam, string venue, string place, Vector3 pos, Vector3 fwd, Vector3 right)
        {
            int oldDay = RaceHandoff.CalendarDay, oldOverride = RaceHandoff.WeatherOverride;
            bool oldDyn = SkyModePrefs.Dynamic;
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            // chase: behind and over the car; driver: the left seat's eye, looking down the road and a little to the verge
            Vector3 chaseEye = pos - fwd * 6.2f + Vector3.up * 2.1f;
            Quaternion chaseLook = Quaternion.LookRotation(pos + Vector3.up * 0.9f + fwd * 22f - chaseEye);
            Vector3 drvEye = pos + Vector3.up * 0.85f - right * 0.37f + fwd * 0.3f;
            Quaternion drvLook = Quaternion.LookRotation(fwd * 20f + right * 4f - Vector3.up * 1.3f);
            int day = LifeRules.DayNumber(new System.DateTime(2001, 1, 22));
            try
            {
                RaceHandoff.WeatherOverride = -1;
                Seasons.VenueOverride = venue;
                SkyModePrefs.Dynamic = false;
                // (round 3) THE GAME'S OWN DAY AFTER SNOW: the first noon in the climate, Dec-Feb 1999-2008, with snow
                // lying (>= 3 cm), nothing falling and no fog - the road as the climate leaves it (ploughed, brined,
                // wet in patches), not the bench's forced slush
                bool found = false;
                int d0 = LifeRules.DayNumber(new System.DateTime(1999, 12, 1)), d1 = LifeRules.DayNumber(new System.DateTime(2008, 3, 1));
                for (int d = d0; d < d1 && !found; d++)
                {
                    var c = Seasons.At(d, TimeOfDay.Noon, venue);
                    if (c.snowDepthCm >= 3f && c.precip == PrecipKind.None && !c.fog) { day = d; found = true; }
                }
                RaceHandoff.CalendarDay = day;
                Seasons.Forced = null; Seasons.Invalidate();
                var w = Seasons.At(day, TimeOfDay.Noon, venue);
                if (!found)
                {
                    w = Seasons.BenchWeather(Weather.Snow, w);
                    w.precip = PrecipKind.None; w.precipRate = 0f;   // the snowfall over: the ground is the subject
                }
                Seasons.Forced = w;
                Note(place + ": " + (found ? "the climate's " : "NO climate day; the bench's ") + LifeRules.DateLabel(day) + ", snow " + w.snowDepthCm.ToString("0") + " cm, road water "
                     + w.road.water.ToString("0.00") + " slush " + w.road.slush.ToString("0.00") + " snow " + w.road.snow.ToString("0.00") + ", treated " + w.treated + ", sky " + w.sky);
                var sd = Object.FindAnyObjectByType<SeasonDress>();
                var reg = typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (sd != null) reg?.Invoke(sd, null);
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                foreach (int hour in new[] { TimeOfDay.Noon, TimeOfDay.Dusk })
                {
                    string hn = hour == TimeOfDay.Noon ? "noon" : "dusk";
                    foreach (bool nw in new[] { false, true })
                    {
                        SnowHD.Live = nw;
                        if (sd != null) sd.Apply(Seasons.CurrentDress);
                        TimeOfDay.Apply(hour, sun);
                        if (globals != null) globals.Apply();
                        WeatherFx.PreviewClear();
                        string tag = nw ? "NEW" : "OLD";
                        PSXScreenshotTool.ShotAs(cam, "snowhd_" + place + "_chase_" + hn + "_" + tag, chaseEye, chaseLook);
                        // the driver's eye without the edit-mode car's shell in the way (no cockpit outside play mode)
                        var carR = playerGO != null ? playerGO.GetComponentsInChildren<Renderer>() : new Renderer[0];
                        foreach (var r in carR) r.enabled = false;
                        PSXScreenshotTool.ShotAs(cam, "snowhd_" + place + "_driver_" + hn + "_" + tag, drvEye, drvLook);
                        foreach (var r in carR) r.enabled = true;
                        if (hour == TimeOfDay.Noon)   // (round 4) the driver's eye turned to the roadside: trees, roofs, the bank
                        {
                            foreach (var r in carR) r.enabled = false;
                            PSXScreenshotTool.ShotAs(cam, "snowhd_" + place + "_side_" + hn + "_" + tag, drvEye, Quaternion.LookRotation(fwd * 0.45f + right * 1f + Vector3.up * 0.06f));
                            PSXScreenshotTool.ShotAs(cam, "snowhd_" + place + "_sideL_" + hn + "_" + tag, drvEye, Quaternion.LookRotation(fwd * 0.45f - right * 1f + Vector3.up * 0.06f));
                            foreach (var r in carR) r.enabled = true;
                        }
                        if (hour == TimeOfDay.Noon)   // roofs and the far ground: from 30 m over the road
                            PSXScreenshotTool.ShotAs(cam, "snowhd_" + place + "_above_" + hn + "_" + tag, pos - fwd * 20f + Vector3.up * 30f,
                                                     Quaternion.LookRotation(fwd * 60f - Vector3.up * 30f));
                        if (hour == TimeOfDay.Noon) Note(place + " " + tag + ": dress " + SeasonDress.AppliedDress + ", HD twins " + SnowHD.Count + ", built " + (SnowHD.Built ?? "STAGED"));
                    }
                }
                // THE FRAME COST (editor, GPU-synced): the chase view, OLD and NEW alternating, median of 6 blocks x 16
                cam.transform.SetPositionAndRotation(chaseEye, chaseLook);
                TimeOfDay.Apply(TimeOfDay.Noon, sun);
                var rt = new RenderTexture(1920, 1080, 24); var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var prev = cam.targetTexture; cam.targetTexture = rt;
                var ms = new System.Collections.Generic.List<float>[] { new System.Collections.Generic.List<float>(), new System.Collections.Generic.List<float>() };
                for (int b = 0; b < 12; b++)
                {
                    int k = b % 2; SnowHD.Live = k == 1; if (sd != null) sd.Apply(Seasons.CurrentDress);
                    cam.Render(); Sync(rt, tex);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int f = 0; f < 16; f++) cam.Render();
                    Sync(rt, tex);
                    ms[k].Add((float)sw.Elapsed.TotalMilliseconds / 16f);
                }
                cam.targetTexture = prev; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
                ms[0].Sort(); ms[1].Sort();
                Note(place + " FRAME (editor, 1920x1080, chase, noon, median of 6 x 16): OLD " + ms[0][3].ToString("0.00") + " ms, NEW " + ms[1][3].ToString("0.00") + " ms");
            }
            finally
            {
                Seasons.Forced = null;
                RaceHandoff.CalendarDay = oldDay; RaceHandoff.WeatherOverride = oldOverride;
                Seasons.VenueOverride = null; Seasons.Invalidate();
                SkyModePrefs.Dynamic = oldDyn;
            }
        }

        /// <summary>PSX/Lit's snow variants compiled for the PC player (D3D11, PSX_HD + PSX_GROUNDBLEND) and the
        /// Android tier (Vulkan and GLES3, PSX_GROUNDBLEND; no PSX_HD there), fragment and vertex.</summary>
        internal static void CompileOnly(System.Action<string> say) { notes = new StringBuilder(); CompileCheck(); say(notes.ToString().TrimEnd()); }
        static void CompileCheck()
        {
            var sh = Shader.Find("PSX/Lit");
            if (sh == null) { Note("COMPILE: PSX/Lit not found"); return; }
            int errs = 0;
            foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(sh))
                if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) { Note("COMPILE editor ERROR: " + m.message + " line " + m.line); errs++; }
            var data = UnityEditor.ShaderUtil.GetShaderData(sh);
            var targets = new (UnityEditor.Rendering.ShaderCompilerPlatform pl, UnityEditor.BuildTarget bt, string[] kw)[]
            {
                (UnityEditor.Rendering.ShaderCompilerPlatform.D3D, UnityEditor.BuildTarget.StandaloneWindows64, new[] { "PSX_HD", "PSX_GROUNDBLEND" }),
                (UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.BuildTarget.Android, new[] { "PSX_GROUNDBLEND" }),
                (UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.BuildTarget.Android, new[] { "PSX_GROUNDBLEND" }),
            };
            for (int s = 0; s < data.SubshaderCount; s++)
            {
                var sub = data.GetSubshader(s);
                for (int p = 0; p < sub.PassCount; p++)
                {
                    var pass = sub.GetPass(p);
                    foreach (var t in targets)
                        foreach (var st in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                        {
                            var info = pass.CompileVariant(st, t.kw, t.pl, t.bt);
                            int e = 0;
                            foreach (var m in info.Messages)
                                if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) { e++; if (e <= 3) Note("COMPILE " + t.pl + " pass " + p + " " + st + " ERROR: " + m.message + " line " + m.line); }
                            errs += e;
                            Note("COMPILE " + t.pl + " pass " + p + " " + st + " [" + string.Join(" ", t.kw) + "]: " + (info.Success ? "ok" : "FAILED") + ", " + (info.ShaderData != null ? info.ShaderData.Length : 0) + " bytes");
                        }
                }
            }
            Note("COMPILE errors: " + errs);
        }

        static void Sync(RenderTexture rt, Texture2D tex)
        {
            var a = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 4, 4), 0, 0, false);
            RenderTexture.active = a;
        }

        static void Note(string s) { notes.AppendLine(s); Debug.Log("[SnowHD] " + s); }
    }
}

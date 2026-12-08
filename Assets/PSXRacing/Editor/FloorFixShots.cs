using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BUILDING FLOORS, OLD | NEW (city faults round B, 2026-12-07; "Stores
    /// entrances are halfway underground"). Through the game's camera in the
    /// Charlotte scene - its sky, hour, grade, lamps, the tile ring round the
    /// eye built live (PSX_TILECACHE=0) - at the owner's 3832 x 2054 (HD lines,
    /// point-scaled to his screen): each spot with PSX_CITY_FLOORFIX off and
    /// on, by day and by night, from the street at chase height (2.2 m) about
    /// 12 m out of the building's entrance wall and 5 m along it, aimed at the
    /// wall's foot (the frame's middle: where the sheets crop).
    ///   PSX_B1_SHOTS="name,x,z,nx,nz;..." a point 1 m out of the entrance
    ///   wall and the wall's outward normal (city_sanity_b1_worst.tsv), or
    ///   "name,f&lt;index&gt;" a footprint (its wall facing its nearest street).
    ///   PSX_B1_HOURS (default noon,night). PNGs: Screenshots\b1_&lt;name&gt;_&lt;hour&gt;_&lt;old|new&gt;.png
    /// Headless: -executeMethod PSXRacing.EditorTools.FloorFixShots.Run
    /// </summary>
    public static class FloorFixShots
    {
        const int DispW = 3832, DispH = 2054;

        /// <summary>One editor start: the B1 check (its env), then the shots.
        /// Headless: -executeMethod PSXRacing.EditorTools.FloorFixShots.RunCheckAndShots</summary>
        public static void RunCheckAndShots()
        {
            try { CitySanity.RunBuildings(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            try { Run(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }

        /// <summary>The shots first, then the B1 check (a shared sandbox's hold: the pictures are in hand
        /// even if the whole-city pass meets its PSX_SANITY_B1_MAXMIN).
        /// Headless: -executeMethod PSXRacing.EditorTools.FloorFixShots.RunShotsThenCheck</summary>
        public static void RunShotsThenCheck()
        {
            try { Run(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            try { CitySanity.RunBuildings(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }

        public static void Run()
        {
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "Charlotte");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[FloorShots] Charlotte.unity did not open"); return; }
            var map = CityMap.Get();
            if (map == null) { Debug.LogError("[FloorShots] no city data"); return; }
            PSXRacingBuilder.EnsureCityTextures();
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include)) cv.enabled = false;
            if (player != null) player.SetActive(false);
            var inv = CultureInfo.InvariantCulture;
            var hours = new List<int>();
            foreach (var hn in (System.Environment.GetEnvironmentVariable("PSX_B1_HOURS") ?? "noon,night").Split(','))
            {
                int hi = System.Array.FindIndex(TimeOfDay.All, t => t.name.Equals(hn.Trim(), System.StringComparison.OrdinalIgnoreCase));
                if (hi >= 0) hours.Add(hi);
            }
            // the spots
            var spots = new List<(string name, Vector2 p, Vector2 n)>();
            foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_B1_SHOTS") ?? "").Split(';'))
            {
                var f = part.Split(',');
                if (f.Length == 2 && f[1].Trim().StartsWith("f") && int.TryParse(f[1].Trim().Substring(1), out int fi) && fi >= 0 && fi < map.footprints.Length)
                {
                    if (FrontOf(map, fi, out var p, out var n)) spots.Add((f[0].Trim(), p, n));
                    else Debug.LogError($"[FloorShots] {f[0]}: footprint {fi} faces no street");
                    continue;
                }
                if (f.Length < 5) continue;
                spots.Add((f[0].Trim(), new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)), new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv)).normalized));
            }
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            int oldWeather = RaceHandoff.WeatherOverride;
            RaceHandoff.WeatherOverride = 0;
            var keepPixels = PSXQuality.Current;
            bool keepFix = CityMeshes.FloorFixOn;
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~floorShotsWorld");
            var world = go.AddComponent<CityWorld>();
            var log = new System.Text.StringBuilder();
            try
            {
                PSXQuality.Current = PSXPixels.HD;
                int lines = PSXQuality.HDLines(DispH);
                int w = CityFarShots.Even(Mathf.RoundToInt(lines * DispW / (float)DispH));
                foreach (var sp in spots)
                {
                    var t = new Vector2(-sp.n.y, sp.n.x);
                    var e2 = sp.p + sp.n * 12f + t * 5f;
                    float gE = CityMeshes.LatticeAt(map, e2.x, e2.y);
                    if (map.NearestRoadPoint(e2, 6f, false, out int ei, out float es, out _)) gE = Mathf.Max(gE, map.edges[ei].YAt(es));
                    float gW = CityElevation.GroundY(map, sp.p.x, sp.p.y);
                    var eye = new Vector3(e2.x, gE + 2.2f, e2.y);
                    var aim = new Vector3(sp.p.x - sp.n.x * 1f, gW + 1.4f, sp.p.y - sp.n.y * 1f);
                    var rot = Quaternion.LookRotation(aim - eye);
                    foreach (bool fix in new[] { false, true })
                    {
                        CityMeshes.FloorFixOn = fix;
                        world.DropAll();
                        world.EnsureRing(eye, world.ring);
                        foreach (int hour in hours)
                        {
                            TimeOfDay.Apply(hour, sun);
                            NightGlow.PreviewAll(hour >= TimeOfDay.Dusk);
                            if (globals != null) globals.Apply();
                            cam.transform.SetPositionAndRotation(eye, rot);
                            world.RefreshSkyline(cam);
                            var rt = new RenderTexture(w, lines, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
                            rt.Create();
                            StreetLights.Push(cam.transform.position, cam.transform.forward);
                            PSXTexDecode.StampAll();
                            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                            var shown = PSXScreenshotTool.Dithered(rt);
                            var tex = CityFarShots.Read(shown);
                            var big = CityFarShots.PointTo(tex, DispW, DispH);
                            string file = $"b1_{sp.name}_{TimeOfDay.All[hour].name.ToLowerInvariant()}_{(fix ? "new" : "old")}.png";
                            File.WriteAllBytes(Path.Combine(dir, file), big.EncodeToPNG());
                            if (big != tex) Object.DestroyImmediate(big);
                            Object.DestroyImmediate(tex);
                            if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
                            rt.Release(); Object.DestroyImmediate(rt);
                        }
                    }
                    log.Append(string.Format(inv, "{0}: wall point ({1:0.0},{2:0.0}) n ({3:0.00},{4:0.00}) eye ({5:0.0},{6:0.00},{7:0.0}) {8} {9}x{10} -> {11}x{12}\n",
                        sp.name, sp.p.x, sp.p.y, sp.n.x, sp.n.y, eye.x, eye.y, eye.z, CityAudit.LatLon(sp.p.x, sp.p.y), w, lines, DispW, DispH));
                    world.DropAll();
                }
            }
            finally
            {
                CityMeshes.FloorFixOn = keepFix;
                PSXQuality.Current = keepPixels;
                RaceHandoff.WeatherOverride = oldWeather;
                if (world != null) world.DropAll();
                Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(dir, "b1_shots.txt"), log.ToString());
            Debug.Log("[FloorShots] DONE | " + log.ToString().Replace("\n", " | "));
        }

        /// <summary>A footprint's entrance: 1 m out of the middle of its wall facing its nearest street, and that wall's normal.</summary>
        static bool FrontOf(CityMap map, int fi, out Vector2 p, out Vector2 n)
        {
            p = default; n = default;
            var f = map.footprints[fi];
            // the game's rule (EmitFootprint's shopfront, the audit's street wall): the wall facing the nearest street best
            if (f.pts == null || f.pts.Length < 3 || !map.NearestRoadPoint(f.centre, 70f, true, out int ei, out float s, out _)) return false;
            var to = (map.edges[ei].PointAt(s) - f.centre).normalized;
            float best = 0.5f; int bi = -1;
            for (int i = 0; i < f.pts.Length; i++)
            {
                var d = f.pts[(i + 1) % f.pts.Length] - f.pts[i];
                if (d.sqrMagnitude < 4f) continue;
                var nn = new Vector2(d.y, -d.x).normalized;
                float dt = Vector2.Dot(nn, to);
                if (dt > best) { best = dt; bi = i; }
            }
            if (bi < 0) return false;
            var a = f.pts[bi]; var c = f.pts[(bi + 1) % f.pts.Length];
            var dd = c - a;
            n = new Vector2(dd.y, -dd.x).normalized;
            p = (a + c) * 0.5f + n * 1f;
            return true;
        }
    }
}

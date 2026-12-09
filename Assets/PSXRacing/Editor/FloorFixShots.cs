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
    /// on, by day and by night, from a chase position (2.0 m over the street
    /// or lot, 8 m out of the entrance wall and 15 m back along it) looking
    /// along the front at its middle's foot (the frame's middle: where the
    /// sheets crop).
    ///   PSX_B1_SHOTS="name,x,z,nx,nz;..." a point 1 m out of the entrance
    ///   wall and the wall's outward normal (city_sanity_b1_worst.tsv), or
    ///   "name,f&lt;index&gt;" a footprint (its wall facing its nearest street).
    ///   PSX_B1_HOURS (default noon,night). PSX_B1_VARIANTS (default old,new; round B2: old,pc108,new - old the
    ///   floors off, pc108 PSX_CITY_FLOORFIX_DRAWN=0, new the switches as set - round B2's floors need
    ///   PSX_CITY_FLOORFIX_DRAWN=1 since the fix round set its default OFF).
    ///   PNGs: Screenshots\b1_&lt;name&gt;_&lt;hour&gt;_&lt;variant&gt;.png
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
            bool keepFix = CityMeshes.FloorFixOn, keepDrawn = CityMeshes.FloorDrawnOn;
            // (round B2) the variants: old = PSX_CITY_FLOORFIX=0, pc108 = the frontage model (PSX_CITY_FLOORFIX_DRAWN=0),
            // new = the switches as set; PSX_B1_VARIANTS (default "old,new")
            var variants = new List<string>();
            foreach (var vn in (System.Environment.GetEnvironmentVariable("PSX_B1_VARIANTS") ?? "old,new").Split(','))
                if (vn.Trim().Length > 0) variants.Add(vn.Trim().ToLowerInvariant());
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
                    // a CHASE position (fix round, the review's D5): a car's chase camera driving past - 8 m out of the
                    // wall in the street or lot, 15 m back along it, 2.0 m over the ground there - looking ahead along the
                    // front at its foot, so the stepped runs and the band line run across the frame
                    float gW = CityElevation.GroundY(map, sp.p.x, sp.p.y);
                    var aim = new Vector3(sp.p.x - sp.n.x * 1f, gW + 1.8f, sp.p.y - sp.n.y * 1f);
                    var eye = ChaseEye(map, sp.p, sp.n, 1f, 15f, 8f);
                    // (round B2 fix, the review's D1) the first chase position - this one, the other way along the wall,
                    // nearer, further out - with nothing overhead (a deck, a canopy, the inside of a building) and a clear
                    // line to the wall point, tested on the NEW build's colliders; none clear: the first, said in the log
                    string pick = "";
                    if (System.Environment.GetEnvironmentVariable("PSX_B1_EYECHECK") != "0")
                    {
                        CityMeshes.FloorFixOn = keepFix; CityMeshes.FloorDrawnOn = keepDrawn;
                        world.DropAll();
                        world.EnsureRing(eye, world.ring);
                        Physics.SyncTransforms();
                        bool keepBack = Physics.queriesHitBackfaces;
                        Physics.queriesHitBackfaces = true;
                        try
                        {
                            float[,] cand = { { 1, 15, 8 }, { -1, 15, 8 }, { 1, 10, 6 }, { -1, 10, 6 }, { 1, 9, 11 }, { -1, 9, 11 }, { 1, 20, 12 }, { -1, 20, 12 }, { 1, 6, 5 }, { -1, 6, 5 }, { 1, 25, 16 }, { -1, 25, 16 } };
                            bool found = false;
                            for (int ci = 0; ci < cand.GetLength(0); ci++)
                            {
                                var e = ChaseEye(map, sp.p, sp.n, cand[ci, 0], cand[ci, 1], cand[ci, 2]);
                                // the eye at 2 m over the drawn surface under it (the lot, the walk), where a collider gives one near the model's
                                if (Physics.Raycast(new Vector3(e.x, e.y + 1f, e.z), Vector3.down, out var gh, 6f)) e.y = gh.point.y + 2.0f;
                                string why = EyeBlocked(e, aim);
                                if (why == null) { eye = e; found = true; pick += $"chase #{ci + 1} (side {cand[ci, 0]:0}, {cand[ci, 1]:0} m back, {cand[ci, 2]:0} m out)"; break; }
                                pick += $"#{ci + 1} {why}; ";
                            }
                            if (!found) pick += "NONE CLEAR: the first";
                        }
                        finally { Physics.queriesHitBackfaces = keepBack; }
                    }
                    var rot = Quaternion.LookRotation(aim - eye);
                    foreach (string variant in variants)
                    {
                        CityMeshes.FloorFixOn = variant != "old";
                        CityMeshes.FloorDrawnOn = variant != "pc108" && keepDrawn;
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
                            string file = $"b1_{sp.name}_{TimeOfDay.All[hour].name.ToLowerInvariant()}_{variant}.png";
                            File.WriteAllBytes(Path.Combine(dir, file), big.EncodeToPNG());
                            if (big != tex) Object.DestroyImmediate(big);
                            Object.DestroyImmediate(tex);
                            if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
                            rt.Release(); Object.DestroyImmediate(rt);
                        }
                    }
                    log.Append(string.Format(inv, "{0}: wall point ({1:0.0},{2:0.0}) n ({3:0.00},{4:0.00}) eye ({5:0.0},{6:0.00},{7:0.0}) {8} {9}x{10} -> {11}x{12} {13}\n",
                        sp.name, sp.p.x, sp.p.y, sp.n.x, sp.n.y, eye.x, eye.y, eye.z, CityAudit.LatLon(sp.p.x, sp.p.y), w, lines, DispW, DispH, pick));
                    world.DropAll();
                }
            }
            finally
            {
                CityMeshes.FloorFixOn = keepFix;
                CityMeshes.FloorDrawnOn = keepDrawn;
                PSXQuality.Current = keepPixels;
                RaceHandoff.WeatherOverride = oldWeather;
                if (world != null) world.DropAll();
                Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(dir, "b1_shots.txt"), log.ToString());
            Debug.Log("[FloorShots] DONE | " + log.ToString().Replace("\n", " | "));
        }

        /// <summary>A chase eye: <paramref name="outM"/> out of the wall point, <paramref name="back"/> m back along the wall
        /// (<paramref name="side"/> +1 or -1: which way), 2.0 m over the lattice or the street there.</summary>
        static Vector3 ChaseEye(CityMap map, Vector2 p, Vector2 n, float side, float back, float outM)
        {
            var t = new Vector2(-n.y, n.x) * side;
            var e2 = p + n * outM - t * back;
            float gE = CityMeshes.LatticeAt(map, e2.x, e2.y);
            if (map.NearestRoadPoint(e2, 6f, false, out int ei, out float es, out _)) gE = Mathf.Max(gE, map.edges[ei].YAt(es));
            return new Vector3(e2.x, gE + 2.0f, e2.y);
        }

        /// <summary>Why an eye cannot see the wall point (null: it can): something over it within 30 m (a deck, a canopy, a
        /// roof seen from inside), or a collider across the line to the point more than 2.5 m short of it.</summary>
        static string EyeBlocked(Vector3 eye, Vector3 aim)
        {
            if (Physics.Raycast(eye, Vector3.up, out var up, 30f)) return $"overhead {up.collider.name} {up.distance:0.0} m";
            var d = aim - eye;
            float dist = d.magnitude;
            if (Physics.Raycast(eye, d / dist, out var h, dist) && h.distance < dist - 2.5f) return $"blocked by {h.collider.name} at {h.distance:0.0} of {dist:0.0} m";
            return null;
        }

        /// <summary>A footprint's entrance: 1 m out of the middle of the wall the frontage rule reads (a strip
        /// centre's facing its lot, any other its nearest street: CityMeshes.EntranceWall), and that wall's normal.</summary>
        static bool FrontOf(CityMap map, int fi, out Vector2 p, out Vector2 n)
        {
            p = default; n = default;
            if (!CityMeshes.EntranceWall(map, fi, out var a, out var c)) return false;
            var dd = c - a;
            n = new Vector2(dd.y, -dd.x).normalized;
            p = (a + c) * 0.5f + n * 1f;
            return true;
        }
    }
}

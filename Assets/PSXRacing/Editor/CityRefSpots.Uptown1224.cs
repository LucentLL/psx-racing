using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>UPTOWN'S PICTURES, TILES AND PRICE (uptown-1224). Edit mode, the PC picture (PSX_HD=1), tiles built live but for one check.
    ///   PSX_UP_DO = pics,cost,tiles   PSX_UP_HOURS = noon,night,nightrain   PSX_UP_SPOTS = ids (all when empty)   PSX_UP_TAG
    ///   PSX_UP_EXTRA = "id ex ez eh tx tz th fov;..." in game metres   PSX_UP_TILES = a folder for the tile check (never a build's)
    /// Pictures: Screenshots/bldg/up_ID_HOUR_STATE_TAG.jpg, state old (tiles and look of before), off (the LAB row off on new tiles), new.
    /// Log: Screenshots/uptown/log_TAG.txt, last line UPTOWN OK / FAILED.</summary>
    public static partial class CityRefSpots
    {
        struct UpSpot { public string id; public Vector3 eye; public Quaternion rot; public float fov; }

        static void UpState(CityWorld world, string state, ref bool baked)
        {
            bool b = state != "old";
            if (b != baked) { baked = b; UptownFacades.Baked = b; world.DropAll(); }
            UptownFacades.Look = state == "new"; UptownFacades.Sync();
        }

        /// <summary>The wall numbers, ribs and lamps through a tile FILE and back, without a scene or a graphics card (CITYSIM or -nographics):
        /// PSX_UP_TILES = a folder, PSX_UP_TILELIST = "x,z;..", PSX_UP_SIM=1 in CITYSIM. Prints a line a tile.</summary>
        public static void RunUptownTiles()
        {
            var I = CultureInfo.InvariantCulture; string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string at = Env("TILES", ""); if (at.Length == 0) throw new System.Exception("PSX_UP_TILES is not set"); Directory.CreateDirectory(at);
            if (Env("SIM", "0") == "1") typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map); int bad = 0, n = 0;
            foreach (var p in Env("TILELIST", "-10,18;-9,18;-9,19;-13,15").Split(';').Select(t => t.Split(',')))
            {
                int x = int.Parse(p[0], I), z = int.Parse(p[1], I); CityMeshes.UptownBases = CityMeshes.UptownBaseLamps = 0;
                var tm = CityMeshes.Build(map, trims, proc, x, z); var f = new List<Vector4>(); tm.buildings.GetUVs(1, f); string live = CityTileCache.DataHash(tm);
                CityTileCache.Write(CityTileCache.PathOf(at, x, z), x, z, CityTileCache.Encode(tm), null, null);
                var d = CityTileCache.Read(at, x, z, false); string why = d == null ? "no file" : d.error; var back = why == null ? CityTileCache.Apply(d) : null; var g = new List<Vector4>(); if (back != null) back.buildings.GetUVs(1, g);
                int off = f.Count == g.Count ? 0 : -1; for (int i = 0; off >= 0 && i < f.Count; i++) if (f[i].x != g[i].x || f[i].y != g[i].y || f[i].z != g[i].z || f[i].w != g[i].w) off++;
                bool same = back != null && off == 0 && live == CityTileCache.DataHash(back); if (!same) bad++; n++;
                System.Console.WriteLine($"[UptownTiles] {x},{z}: {(same ? "SAME" : "DIFFERENT")} {why}; {f.Count} wall corners, {off} read back otherwise; of a row {f.Count(v => v.w >= 4096f)}, ribs {f.Count(v => v.z < -8000f)}, " +
                                         $"room panes {f.Count(v => v.z < -3900f && v.z > -4100f)}; new bases {CityMeshes.UptownBases}, wall lamps {CityMeshes.UptownBaseLamps}; lamps {tm.lamps.Count} -> {(back == null ? -1 : back.lamps.Count)}");
            }
            System.Console.WriteLine($"[UptownTiles] {(bad == 0 && n > 0 ? "OK" : "FAILED")}: {n} tiles, {bad} differ");
            if (bad > 0 || n == 0) throw new System.Exception("UptownTiles: " + bad + " tiles differ");
        }

        public static void RunUptown1224()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown");
            Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            string tag = Env("TAG", "a"); string[] doing = Env("DO", "pics").Split(','), only = Env("SPOTS", "").Split(',').Where(s => s.Length > 0).ToArray();
            void Save() => File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                // the night as play has it: the world active, every lamp's view found in the push (as Night4ProdShots)
                typeof(CityWorld).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(world, null);
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
                UptownFacades.Look = true; UptownFacades.Sync();
                log.Append($"tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; HD wanted {TextureHD.Want}\n"); Save();
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                // ---- the tiles: baked, read back, against the same tiles built live ----
                if (doing.Contains("tiles"))
                {
                    string at = Env("TILES", ""); if (at.Length == 0) throw new System.Exception("PSX_UP_TILES is not set");
                    var list = Env("TILELIST", "-10,18;-9,18;-9,19;-13,15").Split(';').Select(t => t.Split(',')).Select(p => new Vector2Int(int.Parse(p[0], I), int.Parse(p[1], I))).ToList();
                    if (!CityTileBake.Bake(at, list, out string rep)) throw new System.Exception("bake: " + rep);
                    foreach (var t in list)
                    {
                        CityMeshes.UptownBases = CityMeshes.UptownBaseLamps = 0;
                        var tm = CityMeshes.Build(map, CityWorld.SharedTrims, CityWorld.SharedBuildings, t.x, t.y);
                        var d = CityTileCache.Read(at, t.x, t.y, false); string live = CityTileCache.DataHash(tm), read = d == null || d.error != null ? "not read" : CityTileCache.DataHash(CityTileCache.Apply(d));
                        var f = new List<Vector4>(); tm.buildings.GetUVs(1, f); int rows = f.Count(v => v.w >= 4096f), trim = f.Count(v => v.z < -8000f), glass = f.Count(v => v.z < -3900f && v.z > -4100f);
                        UptownFacades.Baked = false; var old = CityMeshes.Build(map, CityWorld.SharedTrims, CityWorld.SharedBuildings, t.x, t.y); UptownFacades.Baked = true;
                        log.Append($"TILE {t.x},{t.y}: live {live}, read back {read} {(live == read ? "SAME" : "DIFFERENT")}; building vertices {tm.buildings.vertexCount} (before {old.buildings.vertexCount}), of a row {rows}, trim {trim}, lobby glass {glass}; " +
                                   $"new bases {CityMeshes.UptownBases}, wall lamps {CityMeshes.UptownBaseLamps}; file {new FileInfo(CityTileCache.PathOf(at, t.x, t.y)).Length / 1024} KB\n");
                        if (live != read) code = 1;
                    }
                    Save();
                }

                // ---- the places ----
                Vector3 Lane(Vector2 q, string road, out Vector3 fwd, bool east)
                {
                    if (!Snap(map, q, road, out var e, out float s, out bool named) || !named) throw new System.Exception("no " + road);
                    var p = e.PointAt(s); var t = e.TangentAt(s).normalized; bool f = t.x >= 0f == east; if (!f) t = -t;
                    LineModel.ExtentsAlongOsm(e, s, out var minus, out var plus);
                    float curb = f ? minus - e.shr : plus - e.shl, off = Mathf.Clamp(curb - 1.8f, 0f, 5.3f);
                    fwd = new Vector3(t.x, 0f, t.y);
                    return new Vector3(p.x, e.YAt(s), p.y) + new Vector3(t.y, 0f, -t.x) * off;
                }
                var spots = new List<UpSpot>();
                var from = LL(35.22235, -80.85016); var to = LL(35.22862, -80.84100);
                for (int i = 0; i < 9; i++)
                {
                    var at = Lane(Vector2.Lerp(from, to, 0.015f + 0.97f * i / 8f), "Tryon", out var fwd, true) + Vector3.up * 1.15f;
                    spots.Add(new UpSpot { id = "drive" + i, eye = at, rot = Quaternion.LookRotation(fwd + Vector3.up * 0.09f), fov = 62f });
                    if (i % 2 == 1) for (int k = 0; k < 2; k++)
                        spots.Add(new UpSpot { id = "block" + i + (k == 0 ? "l" : "r"), eye = at, rot = Quaternion.LookRotation(Quaternion.AngleAxis(k == 0 ? -54f : 54f, Vector3.up) * fwd + Vector3.up * 0.16f), fov = 62f });
                }
                void Far(string id, double lat, double lon, string road, float lift, float fov)
                {
                    try
                    {
                        var at = Lane(LL(lat, lon), road, out _, true) + Vector3.up * lift; var c = LL(35.2262, -80.8440);
                        spots.Add(new UpSpot { id = id, eye = at, rot = Quaternion.LookRotation(new Vector3(c.x - at.x, 45f, c.y - at.z)), fov = fov });
                    }
                    catch (System.Exception ex) { log.Append($"{id}: {ex.Message}\n"); }
                }
                Far("sky277", 35.23363, -80.83582, "277", 1.4f, 60f);      // the inner loop, north side
                Far("sky77", 35.22700, -80.86208, "77", 1.4f, 60f);        // the freeway west of the center
                Far("skyfifth", 35.23801, -80.85467, "West 5th", 1.4f, 40f);
                Far("skynorth", 35.2391, -80.8273, "Tryon", 1.4f, 45f);
                // The places of the reference photos (their GPS, their driving direction; the lens and the camera's height are not known):
                // ph.. by day on Brooklyn Village Avenue toward Tryon and past it. n1 and n3 have no GPS: the place is an ESTIMATE from the towers in them.
                void Photo(string id, double lat, double lon, string road, float up)
                {
                    try { var at = Lane(LL(lat, lon), road, out var fwd, false) + Vector3.up * 1.4f; spots.Add(new UpSpot { id = id, eye = at, rot = Quaternion.LookRotation(fwd + Vector3.up * up), fov = 50f }); }
                    catch (System.Exception ex) { log.Append($"{id}: {ex.Message}\n"); }
                }
                Photo("ph03", 35.217904, -80.842297, "Brooklyn Village", 0f); Photo("ph06", 35.219688, -80.844254, "Brooklyn Village", 0f);
                Photo("ph10", 35.221104, -80.845834, "Brooklyn Village", 0f); Photo("ph12", 35.221797, -80.846609, "Brooklyn Village", 0f);
                Photo("ph17", 35.223352, -80.848370, "Brooklyn Village", 0f);
                Photo("phn1", 35.2252, -80.8466, "Tryon", 0.18f); Photo("phn3", 35.2274, -80.8427, "Tryon", 0.10f);
                foreach (var x in Env("EXTRA", "").Split(';'))
                {
                    var q = x.Split(' '); if (q.Length < 8) continue; float F(int k) => float.Parse(q[k], I);
                    Vector3 P(float px, float h, float pz) => new Vector3(px, CityElevation.GroundY(map, px, pz) + h, pz);
                    var a = P(F(1), F(3), F(2)); spots.Add(new UpSpot { id = q[0], eye = a, rot = Quaternion.LookRotation(P(F(4), F(6), F(5)) - a), fov = F(7) });
                }
                if (only.Length > 0) spots.RemoveAll(s => !only.Contains(s.id));
                bool baked = true;
                void At(string h)
                {
                    bool rain = h.EndsWith("rain"); int hour = HourOf(rain ? h.Substring(0, h.Length - 4) : h);
                    RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = rain ? (int)Weather.Rain : (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    var t = TimeOfDay.At(hour); NightGlow.PreviewAll(t.lightsOn);
                    foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(t.lightsOn);
                    PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); UptownFacades.Sync();
                }
                void Stand(UpSpot s)
                {
                    world.EnsureRing(s.eye, 3); Physics.SyncTransforms();
                    var fl = Vector3.ProjectOnPlane(s.rot * Vector3.forward, Vector3.up).normalized;
                    if (car != null) car.TeleportTo(s.eye - Vector3.up * 0.8f - fl * 2.2f, Quaternion.LookRotation(fl));
                    cam.fieldOfView = s.fov; cam.transform.SetPositionAndRotation(s.eye, s.rot);
                    if (TimeOfDay.At(TimeOfDay.Current).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(s.eye, s.rot * Vector3.forward); CarLights.PushGlobals();
                }
                string[] hours = Env("HOURS", "noon,night,nightrain").Split(',');
                if (doing.Contains("pics"))   // (a state at a time: its tiles stay for the next spot)
                    foreach (var state in Env("STATES", "old,new").Split(','))
                    {
                        UpState(world, state, ref baked);
                        foreach (var s in spots)
                        {
                            bool ph = s.id.StartsWith("ph"); if (ph && state != "new") continue;   // beside a photo: the new look only, by the photo's own light
                            Stand(s);
                            foreach (var h in hours)
                            {
                                if (ph && (h == "noon") == s.id.StartsWith("phn")) continue;
                                At(h); Stand(s);
                                if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                                HmPcShot(cam, $"up_{s.id}_{h}_{state}_{tag}", s.eye, s.rot, log); Save();
                                // (PSX_UP_COSTAT = ids: the price on this state's tiles, the city built once for both)
                                if (Env("COSTAT", "").Split(',').Contains(s.id)) { log.Append(UpCost(cam, int.Parse(Env("ROUNDS", "60"), I), $"{s.id} {h} on {state} tiles")); UptownFacades.Look = state == "new"; UptownFacades.Sync(); Save(); }
                            }
                            log.Append(string.Format(I, "{0} {1}: eye ({2:0.0}, {3:0.0}, {4:0.0}) after {5:0} s\n", s.id, state, s.eye.x, s.eye.y, s.eye.z, clock.Elapsed.TotalSeconds)); Save();
                        }
                    }
                if (doing.Contains("cost"))
                {
                    int rounds = int.Parse(Env("ROUNDS", "60"), I);
                    foreach (var s in spots)
                        foreach (var h in hours)
                        {
                            foreach (var tiles in new[] { "old", "new" })
                            {
                                UpState(world, tiles, ref baked); Stand(s); At(h); Stand(s);
                                HmPcShot(cam, $"up_cost_{s.id}_{h}_{tiles}_{tag}", s.eye, s.rot, log);
                                log.Append(UpCost(cam, rounds, $"{s.id} {h} on {tiles} tiles"));
                                Save();
                            }
                        }
                }
                log.Append((code == 0 ? "UPTOWN OK " : "UPTOWN FAILED ") + clock.Elapsed.TotalSeconds.ToString("0", I) + " s\n");
            }
            catch (System.Exception ex) { log.Append("UPTOWN FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; Save(); Debug.Log("[Uptown]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>One view at the owner's window, the look off, off again and on in turn, a pixel read back each time (as the decks' price).</summary>
        static string UpCost(Camera cam, int rounds, string what)
        {
            var I = CultureInfo.InvariantCulture; var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
            var rt = new RenderTexture(2572, 1447, 32, RenderTextureFormat.ARGB32); rt.Create();
            var ms = new[] { new List<double>(), new List<double>(), new List<double>() };
            for (int i = -9; i < rounds * 3; i++)
            {
                int round = (i + 9) / 3, k = ((i + 9) % 3 + round) % 3;
                UptownFacades.Look = k == 2; UptownFacades.Sync(); StreetLights.Push(cam.transform.position, cam.transform.forward);
                w.Restart();
                var q = new RenderPipeline.StandardRequest { destination = rt }; RenderPipeline.SubmitRenderRequest(cam, q);
                var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                if (i >= 0) ms[k].Add(w.Elapsed.TotalMilliseconds);
            }
            foreach (var l in ms) l.Sort();
            double M(List<double> l) => l[l.Count / 2]; double off = 0.5 * (M(ms[0]) + M(ms[1]));
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            return string.Format(I, "COST {0}: off {1:0.00} ms, off again {2:0.00}, on {3:0.00} = {4:+0.00;-0.00} (noise {5:+0.00;-0.00}); quarters off {6:0.00}-{7:0.00}, on {8:0.00}-{9:0.00}, {10} rounds\n", what,
                M(ms[0]), M(ms[1]), M(ms[2]), M(ms[2]) - off, M(ms[1]) - M(ms[0]), ms[0][rounds / 4], ms[0][rounds * 3 / 4], ms[2][rounds / 4], ms[2][rounds * 3 / 4], rounds);
        }
    }
}

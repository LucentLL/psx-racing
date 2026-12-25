using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>UPTOWN IN THE WHOLE CITY (uptown-1224, for PC144): the map with its heights, the far copies (CitySkyline, CityProxies) and a
        /// bake's own tiles four out each way, as the PC game stands. Edit mode on the card, silent, no trees.
        ///   PSX_UP_TILES = the bake (only read)   PSX_UP_TAG   PSX_UP_JOBS = jobs one after the other, "kind@..;kind@..":
        ///   cost@spots@hours@ways@sizes      what UpCost measures, at drive5 (Tryon), shops (Independence Boulevard) or fwy (I-77 beside Uptown)
        ///   arrive@views@hours               the drive toward Uptown where a tile takes a tower over from its far copy, night and day:
        ///     up_arrN_HOUR_STATE_WHAT_TAG    one place, one tower, drawn by its tile (WHAT = tile) and by its far copy (far). The difference is
        ///                                    what jumps in the drive. STATE on = the look, plainfar = the look on the tile alone, off = without it
        ///     up_arrN_HOUR_STATEfK_TAG       ten frames a tenth of a second apart at 60 mph over that line; "late" = the tile stands up in frame 3
        ///                                    and fades in over half a second (night only)
        /// The log says where in the picture the tower stands (BOX). arrive.py reads both.</summary>
        public static void RunUptownWhole()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_UP_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown"), tag = Env("TAG", "w"), bake = Env("TILES", "");
            Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            void Save() => File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());
            void Say(string t) { log.Append($"{clock.Elapsed.TotalSeconds:0} s: {t}\n"); Save(); }
            void Free() { if (Env("HOLD", "") != "" && File.Exists(Env("HOLD", ""))) throw new System.OperationCanceledException("his game runs: this editor ends, the run goes on later"); }
            float wasFar = 0f;
            try
            {
                Free(); if (!File.Exists(Path.Combine(bake, "manifest.txt"))) throw new System.Exception("no bake at " + bake);
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
                var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var player = GameObject.Find("RX-7 Player");
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var c in player.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) cv.PreviewShow(false);
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true; hmTreesHidden = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); if (map == null) throw new System.Exception("no map");
                Say($"map with its heights, {map.footprints.Length} footprints");
                typeof(CityWorld).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(world, null);
                typeof(CityWorld).GetMethod("EnsureInit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(world, null);   // (it waits for the first tile it builds itself)
                if (world.Skyline == null || world.Proxies == null || world.Far == null) throw new System.Exception("the far copies are not there");
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true; wasFar = cam.farClipPlane;
                const int Ring = 4; cam.farClipPlane = Ring * CityMeshes.TileSize - 12f;   // (CityWorld.RingFarM with a bake)
                cam.aspect = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_W") ?? "1916", I) / float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_H") ?? "1027", I);   // (as the picture: BOX asks it)
                CityPropKit.Prime(); UptownFacades.Look = true; UpLook();
                Say($"city up; tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                var up = new HashSet<Vector2Int>();
                void Stand(Vector3 eye)
                {
                    int cx = Mathf.FloorToInt(eye.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(eye.z / CityMeshes.TileSize); var want = new HashSet<Vector2Int>();
                    for (int z = cz - Ring; z <= cz + Ring; z++) for (int x = cx - Ring; x <= cx + Ring; x++) want.Add(new Vector2Int(x, z));
                    if (want.SetEquals(up)) return;
                    foreach (var t in up) CityTileFade.TileDown(t.x, t.y); world.DropFiles(); up.Clear(); int n = 0;
                    foreach (var t in want)
                    {
                        Free(); if (!File.Exists(CityTileCache.PathOf(bake, t.x, t.y))) continue;
                        var d = CityTileCache.Read(bake, t.x, t.y, false); if (d == null || d.error != null) throw new System.Exception($"tile {t.x},{t.y}: {(d == null ? "not there" : d.error)}");
                        world.StandFile(t.x, t.y, CityTileCache.Apply(d)); var go = world.transform.Find($"Tile_{t.x}_{t.y}").gameObject;
                        CityTileFade.MarkTile(go, CityTileFade.ModeObject, "Buildings"); CityTileFade.TileUp(t.x, t.y, false); n++;
                    }
                    up = want; Physics.SyncTransforms(); UpLook(); world.Skyline.LiveVersion++; Say($"{n} tiles stand round {cx},{cz}");
                }
                bool Ground(Vector2 q, out float y)
                {
                    y = 0f; var hits = Physics.RaycastAll(new Vector3(q.x, 700f, q.y), Vector3.down, 900f); if (hits.Length == 0) return false;
                    float low = hits.Min(h => h.point.y); y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y); return true;
                }
                void At(int hour)
                {
                    Free(); RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); UpLook();
                }
                void Eye(Vector3 eye, Quaternion rot, int hour, bool lamps)
                {
                    cam.fieldOfView = 62f; cam.transform.SetPositionAndRotation(eye, rot);
                    if (lamps && TimeOfDay.At(hour).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals(); world.RefreshSkyline(cam);
                }
                bool partsSeen = false;
                void Parts()   // (every far copy has the HD arrays as the tiles have: a picture where they have not shows a jump the game does not)
                {
                    if (partsSeen) return; partsSeen = true;
                    foreach (var m in Resources.FindObjectsOfTypeAll<Material>().Where(m => m.HasProperty("_FacadePartsOn") && m.name.StartsWith("CityFacadeGlass")))
                        Say($"PARTS {m.name}: HD arrays {m.GetFloat("_FacadeHDArr"):0}, keywords {string.Join(" ", m.shaderKeywords)}");
                }
                void Shot(string name, Vector3 eye, Quaternion rot) { HmPcShot(cam, $"up_{name}_{tag}", eye, rot, log); Save(); Parts(); }

                var from = LL(35.22235, -80.85016); var to = LL(35.22862, -80.84100);
                var spots = new Dictionary<string, (Vector2 at, string road, float hdg, float up)>
                {
                    ["drive5"] = (Vector2.Lerp(from, to, 0.015f + 0.97f * 5f / 8f), "Tryon", 50f, 0.09f),
                    ["shops"] = (LL(35.16804, -80.74309), "Independence", 334f, 0.02f),
                    ["fwy"] = (LL(35.22700, -80.86208), "I-77", 46f, 0.05f),
                };
                foreach (var job in Env("JOBS", "").Split(';').Where(j => j.Length > 0).Select(j => j.Split('@')))
                {
                    Say("JOB " + string.Join("@", job)); var hours = job[2].Split(',');
                    if (job[0] == "cost")
                    {
                        System.Environment.SetEnvironmentVariable("PSX_UP_COSTWAYS", job[3]); System.Environment.SetEnvironmentVariable("PSX_UP_COSTSIZE", job[4]);
                        foreach (var id in job[1].Split(','))
                        {
                            var s = spots[id]; if (!Snap(map, s.at, s.road, out var e, out float arc, out bool named) || !named) { Say($"{id}: no {s.road}"); continue; }
                            var t = e.TangentAt(arc).normalized; if (t.x * Mathf.Sin(s.hdg * Mathf.Deg2Rad) + t.y * Mathf.Cos(s.hdg * Mathf.Deg2Rad) < 0f) t = -t; var q = e.PointAt(arc) + new Vector2(t.y, -t.x) * 4f;
                            Stand(new Vector3(q.x, 0f, q.y)); if (!Ground(q, out float y)) { Say(id + ": no ground under it"); continue; }
                            var eye = new Vector3(q.x, y + 1.25f, q.y); var rot = Quaternion.LookRotation(new Vector3(t.x, s.up, t.y));
                            foreach (var h in hours)
                            {
                                UptownFacades.Look = true; At(HourOf(h)); Eye(eye, rot, HourOf(h), true); Shot($"{id}_{h}_whole", eye, rot);
                                string cost = UpCost(cam, $"{id} {h}, the whole city, no trees", Path.Combine(dir, $"cost_{id}_{h}_{tag}_")); System.Threading.Thread.Sleep(7000); Free();
                                log.Append(cost); Save();
                            }
                        }
                        UptownFacades.Look = true; UpLook();
                    }
                    else if (job[0] == "arrive")
                    {
                        // the line where a tile's walls give way to the far copy, as PSX/Lit has it
                        At(TimeOfDay.Night); cam.transform.position = new Vector3(from.x, 250f, from.y); world.RefreshSkyline(cam); float line = Mathf.Min(Shader.GetGlobalFloat("_PSXFogNear"), cam.farClipPlane * 0.997f - 30f);
                        Say($"a tile hands its walls over {line:0} m from the eye");
                        string[] roads = { "Tryon", "I-277", "Independence", "I-77", "Trade", "Morehead", "Graham", "Mint", "College", "Davidson", "7th", "Central", "South Boulevard", "Wilkinson", "Freedom" };
                        bool There(Vector2 p) => File.Exists(CityTileCache.PathOf(bake, Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize)));
                        var tried = new List<(float cos, CityMap.Footprint f, int tower, Vector2 p, Vector2 t, string road)>();
                        foreach (var f in map.footprints)
                        {
                            int n = f.part && f.outline >= 0 ? 0 : UptownFacades.Tower(f); if (n == 0) continue;
                            foreach (var e in map.edges)
                            {
                                if (e.name == null || e.link || !roads.Any(r => e.name.IndexOf(r, System.StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                                for (float a = 5f; a < e.length; a += 8f)
                                {
                                    var p = e.PointAt(a); float d = (f.centre - p).magnitude; if (d < line + 10f || d > line + 20f) continue;
                                    var t = e.TangentAt(a).normalized; var dirTo = (f.centre - p) / d; if (Vector2.Dot(t, dirTo) < 0f) t = -t; float cos = Vector2.Dot(t, dirTo); if (cos > 0.80f && There(p) && There(f.centre)) tried.Add((cos, f, n, p, t, e.name));
                                }
                            }
                        }
                        Say($"{tried.Count} places on a road with a tower {line + 10f:0} to {line + 20f:0} m ahead"); int views = int.Parse(job[1], I), v = 0, looked = 0; var had = new HashSet<string>(); var hadTower = new HashSet<int>(); var asked = new HashSet<string>();
                        foreach (var x in tried.OrderByDescending(x => x.cos + (x.road.Contains("Tryon") ? 0.05f : 0f)))
                        {
                            if (v >= views || looked >= 12) break; if (had.Contains(x.road) || hadTower.Contains(x.tower) || !asked.Add(x.road + x.tower)) continue; looked++;
                            var q = x.p + new Vector2(x.t.y, -x.t.x) * 3f; Stand(new Vector3(q.x, 0f, q.y)); if (!Ground(q, out float y) || !Ground(x.f.centre + (x.p - x.f.centre).normalized * 60f, out float foot)) continue;
                            var eye = new Vector3(q.x, y + 1.6f, q.y); var top = new Vector3(x.f.centre.x, foot + x.f.h * 0.7f, x.f.centre.y);
                            if (Physics.Raycast(eye, top - eye, out var hit, 1500f) && (new Vector2(hit.point.x, hit.point.z) - x.f.centre).magnitude > 80f) { Say($"tower {x.tower} from {x.road}: something stands before it"); continue; }
                            var near = eye + new Vector3(x.t.x, 0f, x.t.y) * 85f; if (Ground(new Vector2(near.x, near.z), out float yn) && Mathf.Abs(yn - y) < 12f) near.y = yn + 1.6f;
                            if (Physics.Linecast(eye, near) || Physics.Raycast(near, Vector3.up, 60f)) { Say($"tower {x.tower} from {x.road}: the road bends away or runs under something"); continue; }
                            had.Add(x.road); hadTower.Add(x.tower); v++; var go3 = new Vector3(x.t.x, 0f, x.t.y); var rot = Quaternion.LookRotation(new Vector3(x.t.x, 0.10f, x.t.y));
                            var tile = new Vector2Int(Mathf.FloorToInt(x.f.centre.x / CityMeshes.TileSize), Mathf.FloorToInt(x.f.centre.y / CityMeshes.TileSize)); var walls = world.transform.Find($"Tile_{tile.x}_{tile.y}/Buildings").GetComponent<Renderer>();
                            Say($"VIEW arr{v}: tower {x.tower} (tile {tile.x},{tile.y}) from {x.road}, {(x.f.centre - q).magnitude:0} m ahead at the first of the ten frames");
                            void Share(float s, bool own) { CityTileFade.Set(tile.x, tile.y, CityTileFade.R, s); CityTileFade.Set(tile.x, tile.y, CityTileFade.G, own ? s : 1f); CityTileFade.Tick(); world.Skyline.LiveVersion++; }
                            foreach (var h in hours)
                            {
                                int hour = HourOf(h); bool night = TimeOfDay.At(hour).lightsOn;
                                foreach (var state in new[] { "on", "plainfar", "off" })
                                {
                                    void Dress() { UptownFacades.Look = state != "off"; At(hour); if (state == "plainfar") UptownWear.DressFar(world, false, null); }
                                    // one place, 70 m past the line: all of the tower is the tile's; then its tile's walls away, and the far copy stands there
                                    Dress(); Eye(near, rot, hour, true); Shot($"arr{v}_{h}_{state}_tile", near, rot);
                                    float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; foreach (var c in x.f.pts) foreach (float hy in new[] { foot + 45f, foot + x.f.h }) { var s = cam.WorldToViewportPoint(new Vector3(c.x, hy, c.y)); x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x); y0 = Mathf.Min(y0, s.y); y1 = Mathf.Max(y1, s.y); }
                                    if (state == "on") Say(string.Format(I, "BOX arr{0}_{1} {2:0.0000} {3:0.0000} {4:0.0000} {5:0.0000}", v, h, x0, 1f - y1, x1, 1f - y0));
                                    walls.enabled = false; Share(0f, false); world.RefreshSkyline(cam); Shot($"arr{v}_{h}_{state}_far", near, rot); walls.enabled = true; Share(1f, true); world.RefreshSkyline(cam);
                                    if (!night || state == "plainfar") continue;
                                    for (int n = 0; n < 10; n++) { var at = eye + go3 * (2.6822f * n); Eye(at, rot, hour, n == 0); Shot($"arr{v}_{h}_{state}f{n}", at, rot); }
                                    if (state != "on") continue;
                                    // ...and a tile that comes late: the far copy alone, the tile up in frame 3, whole half a second later
                                    for (int n = 0; n < 10; n++) { var at = near + go3 * (2.6822f * n); Share(Mathf.Clamp01((n - 3) * 0.2f), true); Eye(at, rot, hour, n == 0); Shot($"arr{v}_{h}_latef{n}", at, rot); }
                                    Share(1f, true);
                                }
                            }
                        }
                        if (v < views) Say($"only {v} of {views} views have a free sight");
                        UptownFacades.Look = true; UpLook();
                    }
                    else throw new System.Exception("no such job: " + job[0]);
                }
                Say("UPTOWN OK");
            }
            catch (System.OperationCanceledException ex) { log.Append(ex.Message + "\n"); code = 7; }
            catch (System.Exception ex) { log.Append("UPTOWN FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; hmTreesHidden = false; Save(); Debug.Log("[Uptown]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

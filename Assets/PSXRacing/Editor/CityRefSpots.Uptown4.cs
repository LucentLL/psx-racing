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
        /// <summary>THE UPTOWN LOOK WITH R4 IN THE WHOLE CITY (uptown4 12-29): the baked city as the PC game stands it up, trees, signs and
        /// far copies with it, the same place OFF beside ON. Edit mode on the card, silent.
        ///   PSX_TILECACHE=1, PSX_TILECACHE_DIR = a bake of this city (only read)   PSX_U4_TAG
        ///   PSX_U4_SPOTS = a file, a line a place: id lat lon road(_ for a blank, - for any) heading up(slope) fov side(m, right of the line) eye(m) [hours] [states]
        ///   PSX_U4_HOURS noon,dusk,night,nightrain   PSX_U4_STATES (both for the places whose line has none of its own)
        ///     off      the row off                    on       the row on
        ///     noair    on, without the night air      noprof   on, without the towers' profiles
        ///     nocols   on, today's art on the four columns of R4
        ///     plain    on, the profiles in the plain wall material (as Codex's package stands them up)
        ///   PSX_U4_WARM=1 = no pictures kept: every place, hour and state drawn small until each shader it needs is compiled, several at once
        ///                  (a facade's HD variant takes two minutes; run it on the software renderer, the card is not needed)
        ///   PSX_U4_COST = ids whose price is taken as well (UpCost; PSX_UP_COSTWAYS, _COSTSIZE, _ROUNDS, _COSTRUNS)
        ///   PSX_U4_DRIVE = road;lat;lon;heading;metres;step: a drive along that road, the tiles coming and going round it, and at every
        ///                  step whether a tower's profiles stand twice or not at all (numbers, no pictures)</summary>
        public static void RunUptown4()
        {
            var I = CultureInfo.InvariantCulture; int code = 0; var log = new StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable("PSX_U4_" + k); return string.IsNullOrEmpty(v) ? d : v; }
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots"), dir = Path.Combine(root, "uptown"), tag = Env("TAG", "a"); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(root, "bldg"));
            void Save() => File.WriteAllText(Path.Combine(dir, $"log4_{tag}.txt"), log.ToString());
            void Say(string t) { log.Append($"{clock.Elapsed.TotalSeconds:0} s: {t}\n"); Save(); }
            void Free() { string h = Env("HOLD", ""); if (h != "" && File.Exists(h)) throw new System.OperationCanceledException("held: this editor ends"); }
            try
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Charlotte.unity");
                var cam = GameObject.Find("PSXCamera").GetComponent<Camera>(); var player = GameObject.Find("RX-7 Player");
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var c in player.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) cv.PreviewShow(false);
                var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true; hmTreesHidden = false;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); if (map == null) throw new System.Exception("no map");
                const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(CityWorld).GetMethod("OnEnable", NP).Invoke(world, null); typeof(CityWorld).GetMethod("EnsureInit", NP).Invoke(world, null);
                if (world.Skyline == null || world.Proxies == null || world.Far == null) throw new System.Exception("the far copies are not there");
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; StreetLights.N4ToolEdit = true;
                const int Ring = 4; cam.farClipPlane = Ring * CityMeshes.TileSize - 12f;   // (CityWorld.RingFarM with a bake)
                float W0 = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_W") ?? "1916", I), H0 = float.Parse(System.Environment.GetEnvironmentVariable("PSX_HM_H") ?? "1027", I); cam.aspect = W0 / H0;
                CityPropKit.Prime(); State("on");
                Say($"city up; tier {UptownFacades.Tier} on {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}; bake {CityTileCache.DefaultDir()}");
                if (UptownFacades.Tier != 2) throw new System.Exception("the HD wall arrays are not on (kit staged? PSX_HD=1?)");

                void State(string s)
                {
                    bool on = s != "off" && s != "off2"; CharlotteAir.Wanted = s != "noair"; UptownProfiles.Wanted = s != "noprof"; UptownFacades.Look = on; UpLook();
                    if (s == "nocols") Shader.SetGlobalFloat("_UptownR4", 0f);
                    if (s != "plain") return;
                    var plain = CityKit.Get().slots.First(m => m != null && m.name.StartsWith("CityFacadeGlass"));
                    foreach (var p in Object.FindObjectsByType<UptownProfiles>(FindObjectsInactive.Exclude)) p.GetComponent<MeshRenderer>().sharedMaterial = plain;
                }
                void Ring4(Vector3 eye)
                {
                    Free(); int cx = Mathf.FloorToInt(eye.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(eye.z / CityMeshes.TileSize); if (stood == new Vector2Int(cx, cz)) return; stood = new Vector2Int(cx, cz);
                    PCLook.HookTrees(world, eye, 0); world.DropAll(); world.EnsureRing(eye, Ring); Physics.SyncTransforms(); world.Skyline.LiveVersion++; UpLook();
                    Say($"the ring round {cx},{cz} stands");
                }
                void At(string h)
                {
                    Free(); bool rain = h.EndsWith("rain"); int hour = HourOf(rain ? h.Substring(0, h.Length - 4) : h);
                    RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = rain ? (int)Weather.Rain : (int)Weather.Clear; TimeOfDay.Apply(hour, sun);
                    var g = Object.FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply();
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push(); if (!rain) WeatherFx.PreviewClear();
                }
                void Eye(Vector3 eye, Quaternion rot, float fov, string state)
                {
                    cam.fieldOfView = fov; cam.transform.SetPositionAndRotation(eye, rot); State(state);
                    if (TimeOfDay.At(TimeOfDay.Current).lightsOn) StreetLights.N4PrepareNow(true, false);
                    StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals(); world.RefreshSkyline(cam); if (state != "plain" && state != "nocols") UpLook();   // (the far profiles go by the skyline's own hours)
                }
                bool Ground(Vector2 q, out float y)
                {
                    y = 0f; var hits = Physics.RaycastAll(new Vector3(q.x, 700f, q.y), Vector3.down, 900f).Where(h => h.collider.gameObject.name == "Roads" || h.collider.gameObject.name == "Ground").ToArray(); if (hits.Length == 0) return false;
                    float low = hits.Min(h => h.point.y); y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y); return true;
                }
                bool OnRoad(string road, double lat, double lon, float hdg, out Vector2 q, out Vector2 t)
                {
                    q = t = Vector2.zero; if (!Snap(map, LL(lat, lon), road == "-" ? "" : road.Replace('_', ' '), out var e, out float arc, out bool named) || !named && road != "-") return false;
                    t = e.TangentAt(arc).normalized; if (t.x * Mathf.Sin(hdg * Mathf.Deg2Rad) + t.y * Mathf.Cos(hdg * Mathf.Deg2Rad) < 0f) t = -t; q = e.PointAt(arc); return true;
                }

                bool warm = Env("WARM", "") == "1"; if (warm) ShaderUtil.allowAsyncCompilation = true;
                void Compiled()
                {
                    var w = System.Diagnostics.Stopwatch.StartNew(); while (ShaderUtil.anythingCompiling && w.Elapsed.TotalMinutes < 40) { Free(); System.Threading.Thread.Sleep(500); }
                    Say($"  shaders compiled after {w.Elapsed.TotalSeconds:0} s{(ShaderUtil.anythingCompiling ? " - NOT ALL" : "")}");
                }

                var hours = Env("HOURS", "noon,dusk,night,nightrain").Split(','); var states = Env("STATES", "off,on").Split(','); var cost = Env("COST", "").Split(',');
                if (Env("SPOTS", "") != "") foreach (var line in File.ReadAllLines(Env("SPOTS", "")))
                {
                    var s = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries); if (s.Length < 9 || s[0].StartsWith("#")) continue; float F(int k) => float.Parse(s[k], I);
                    if (!OnRoad(s[3], double.Parse(s[1], I), double.Parse(s[2], I), F(4), out var q, out var t)) { Say($"{s[0]}: no {s[3]} there"); continue; }
                    q += new Vector2(t.y, -t.x) * F(7); At("noon"); Ring4(new Vector3(q.x, 0f, q.y)); if (!Ground(q, out float y)) { Say(s[0] + ": no ground under it"); continue; }
                    var eye = new Vector3(q.x, y + F(8), q.y); var rot = Quaternion.LookRotation(new Vector3(t.x, F(5), t.y));
                    Say(string.Format(I, "{0}: eye ({1:0.0}, {2:0.0}, {3:0.0}), {4:0} m from Uptown's middle", s[0], eye.x, eye.y, eye.z, (q - new Vector2(-2400f, 4650f)).magnitude));
                    for (int turn = 0; warm && turn < 3; turn++)   // (a compiled one brings the next draw's: three turns)
                    {
                        foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                        {
                            At(h); foreach (var state in s.Length > 10 ? s[10].Split(',') : states) { Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f); HmPcShot(cam, "u4_warm", eye, rot, log); Save(); }
                        }
                        Compiled();
                    }
                    if (warm) continue;
                    foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                    {
                        At(h);
                        foreach (var state in s.Length > 10 ? s[10].Split(',') : states)
                        {
                            Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                            HmPcShot(cam, $"u4_{s[0]}_{h}_{state}_{tag}", eye, rot, log);
                            log.Append(string.Format(I, "    air {0} {1:0.00}, near profiles {2} ({3} triangles, dearest tile {4:0.0} ms)\n", CharlotteAir.On ? "on" : "off", CharlotteAir.Weight, Object.FindObjectsByType<UptownProfiles>(FindObjectsInactive.Exclude).Length, UptownProfiles.Triangles, UptownProfiles.WorstMs)); Save();
                        }
                        if (cost.Contains(s[0])) { Eye(eye, rot, F(6), "on"); log.Append(UpCost(cam, $"{s[0]} {h}, trees in", Path.Combine(dir, $"cost4_{s[0]}_{h}_{tag}_"))); Save(); }
                    }
                    CharlotteAir.Wanted = UptownProfiles.Wanted = true;
                }

                if (Env("DRIVE", "") != "")
                {
                    var d = Env("DRIVE", "").Split(';'); float metres = float.Parse(d[4], I), step = float.Parse(d[5], I);
                    if (!OnRoad(d[0], double.Parse(d[1], I), double.Parse(d[2], I), float.Parse(d[3], I), out var q, out var t)) throw new System.Exception("no " + d[0]);
                    At("noon"); int bad = 0, steps = 0, swaps = 0; var was = new Dictionary<int, int>(); world.DropAll(); stood = new Vector2Int(int.MinValue, 0);
                    // out and back on a straight line: the tiles within the ring stand, one that leaves it goes, as streaming does
                    foreach (int way in new[] { 1, -1 })
                        for (float m = 0f; m <= metres; m += step)
                        {
                            var p = q + t * (way > 0 ? m : metres - m); var at = new Vector3(p.x, 230f, p.y); int cx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                            for (int z = cz - Ring; z <= cz + Ring; z++) for (int x = cx - Ring; x <= cx + Ring; x++) if (world.EnsureTile(x, z)) world.Skyline.LiveVersion++;
                            Free(); cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(t.x * way, 0f, t.y * way))); world.RefreshSkyline(cam); UpLook(); steps++;
                            foreach (var c in UptownFarProfiles.Census(cam))
                            {
                                int now = (c.near ? 1 : 0) + (c.far ? 2 : 0); if (was.TryGetValue(c.tower, out int w) && w != now) swaps++; was[c.tower] = now;
                                // inside the line the tile's own walls are drawn, outside it the far copy; both parts may stand at once where the shader cuts them against each other
                                if (now == 0 || c.inside && !c.near || c.inside && c.far && c.near) { bad++; if (bad <= 40) Say(string.Format(I, "  way {0} at {1:0} m: tower {2}, {3:0} m off, inside {4}, near {5}, far {6}", way, m, c.tower, c.metres, c.inside, c.near, c.far)); }
                            }
                        }
                    Say($"DRIVE {steps} steps of {step} m, {was.Count} towers and parts, {swaps} changes of hands, {bad} times twice or not at all");
                }
                Say("UPTOWN4 OK");
            }
            catch (System.OperationCanceledException ex) { log.Append(ex.Message + "\n"); code = 7; }
            catch (System.Exception ex) { log.Append("UPTOWN4 FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { RaceHandoff.WeatherOverride = -1; CharlotteAir.Wanted = UptownProfiles.Wanted = true; stood = new Vector2Int(int.MinValue, 0); Save(); Debug.Log("[Uptown4]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
        static Vector2Int stood = new Vector2Int(int.MinValue, 0);
    }
}

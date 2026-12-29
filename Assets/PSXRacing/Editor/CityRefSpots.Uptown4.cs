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
        /// <summary>WHY A STREET HAS NO LAMP: the nine tiles round a place built as the bake builds them, every lamp station's fate and every
        /// light within reach. PSX_U4_LAMPS = lat;lon;metres. No scene, no card (-nographics). Log: Screenshots/uptown/lamps_(tag).txt</summary>
        public static void RunUptown4Lamps()
        {
            var I = CultureInfo.InvariantCulture; var log = new StringBuilder(); int code = 0;
            try
            {
                var a = System.Environment.GetEnvironmentVariable("PSX_U4_LAMPS").Split(';'); float reach = float.Parse(a[2], I);
                var map = CityMap.Get(); var trims = CityMeshes.NodeTrims(map); var buildings = CityBuildings.Precompute(map); PSXRacingBuilder.EnsureCityTextures();
                var at = LL(double.Parse(a[0], I), double.Parse(a[1], I)); int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize);
                CityMeshes.LampTrace = (ei, s, w) =>
                {
                    var e = map.edges[ei]; var q = e.PointAt(Mathf.Max(s, 0f)); float d = (q - at).magnitude; if (d > reach) return;
                    log.Append(string.Format(I, "station {0:0} m off, edge {1} class {2} {3:0} m long at {4:0}: {5}\n", d, ei, e.cls, e.length, s, w < 0 ? (s < -1f ? "no sections" : "none") : CityMeshes.LampRejectNames[w]));
                };
                var near = new HashSet<int>();
                for (int k = 0; k < map.edges.Length; k++) { var e = map.edges[k]; for (float s = 0f; s <= e.length; s += 5f) if ((e.PointAt(s) - at).magnitude < reach) { near.Add(k); break; } }
                foreach (int k in near)
                {
                    var e = map.edges[k]; bool plan = CityMeshes.FarLampPlan(map, e, out float gap, out float height, out _);
                    log.Append(string.Format(I, "edge {0} class {1} {2:0} m, link {3}, tunnel {4}, bridge {5}, pole line {6}, acorns {7}: {8}\n", k, e.cls, e.length, e.link, e.tunnel, e.bridge,
                        CityPoles.Enabled && CityPoles.IsPoleEdge(map, e), CityPoles.IsAcornEdge(map, e), plan ? $"a lamp every {gap:0} m, {height:0.0} m high" : "no lamps of its own"));
                }
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    var tm = CityMeshes.Build(map, trims, buildings, cx + dx, cz + dz);
                    foreach (var l in tm.lamps) { var h = tm.origin + l.head; float d = (new Vector2(h.x, h.z) - at).magnitude; if (d < reach) log.Append(string.Format(I, "light {0:0} m off, kind {1}, {2:0.0} m high, at ({3:0}, {4:0})\n", d, l.kind, l.height, h.x, h.z)); }
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                }
            }
            catch (System.Exception e) { log.Append(e); code = 1; }
            finally { CityMeshes.LampTrace = null; }
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "uptown"); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "lamps_" + (System.Environment.GetEnvironmentVariable("PSX_U4_TAG") ?? "a") + ".txt"), log.ToString()); EditorApplication.Exit(code);
        }

        /// <summary>THE UPTOWN LOOK WITH R4 IN THE WHOLE CITY (uptown4 12-29): the baked city as the PC game stands it up, trees, signs and
        /// far copies with it, the same place OFF beside ON. Edit mode on the card, silent.
        ///   PSX_TILECACHE=1, PSX_TILECACHE_DIR = a bake of this city (only read)   PSX_U4_TAG
        ///   PSX_U4_SPOTS = a file, a line a place: id lat lon road(_ for a blank, - for any) heading up(slope) fov side(m, right of the line) eye(m) [hours] [states]
        ///   PSX_U4_HOURS noon,dusk,night,nightrain   PSX_U4_STATES (both for the places whose line has none of its own)
        ///     off      both rows off                  on       UPTOWN LOOK on (off2 = off once more: how much two equal pictures differ)
        ///     air      UPTOWN NIGHT AIR on as well    noprof   on, without the towers' profiles
        ///     fill35   on, and 35 % of the light on the walls that no lamp gives (_UptownFillK)
        ///     nocols   on, today's art on the four columns of R4
        ///     plain    on, the profiles in the plain wall material (as Codex's package stands them up)
        ///   PSX_U4_WARM=1 = no pictures kept: every place, hour and state drawn small until each shader it needs is compiled, several at once
        ///                  (a facade's HD variant takes two minutes; run it on the software renderer, the card is not needed)
        ///   PSX_U4_PRICE = passes: no pictures, the price of every place and hour, "off", "on", "noprof" and "off" again in turns (a quiet machine)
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
                    bool on = s != "off" && s != "off2"; CharlotteAir.Wanted = s == "air"; Shader.SetGlobalFloat("_UptownFillK", s.StartsWith("fill") ? float.Parse(s.Substring(4), I) / 100f : 0f); UptownProfiles.Wanted = s != "noprof"; UptownFacades.Look = on; UpLook();
                    if (s == "nocols") Shader.SetGlobalFloat("_UptownR4", 0f);
                    if (s != "plain") return;
                    var plain = CityKit.Get().slots.First(m => m != null && m.name.StartsWith("CityFacadeGlass"));
                    foreach (var p in world.GetComponentsInChildren<UptownProfiles>()) p.GetComponent<MeshRenderer>().sharedMaterial = plain;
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
                bool Ground(Vector2 q, bool deck, out float y)   // (deck: the highest road over the place, a bridge's own; else the lowest)
                {
                    y = 0f; var hits = Physics.RaycastAll(new Vector3(q.x, 700f, q.y), Vector3.down, 900f).Where(h => h.collider.gameObject.name == "Roads" || h.collider.gameObject.name == "Ground").ToArray(); if (hits.Length == 0) return false;
                    if (deck) { var up = hits.Where(h => h.collider.gameObject.name == "Roads").ToArray(); if (up.Length == 0) return false; y = up.Max(h => h.point.y); return true; }
                    float low = hits.Min(h => h.point.y); y = hits.Where(h => h.point.y < low + 0.8f).Max(h => h.point.y); return true;
                }
                bool OnRoad(string road, double lat, double lon, float hdg, out Vector2 q, out Vector2 t)
                {
                    q = t = Vector2.zero; CityMap.Edge e = null; float arc = 0f; bool found = false;
                    foreach (var name in road.Split('/')) if (Snap(map, LL(lat, lon), name == "-" ? "" : name.Replace('_', ' '), out e, out arc, out bool named) && (named || name == "-")) { found = true; break; }
                    if (!found) return false;
                    t = e.TangentAt(arc).normalized; if (t.x * Mathf.Sin(hdg * Mathf.Deg2Rad) + t.y * Mathf.Cos(hdg * Mathf.Deg2Rad) < 0f) t = -t; q = e.PointAt(arc); return true;
                }

                bool warm = Env("WARM", "") == "1"; ShaderUtil.allowAsyncCompilation = false;   // (never a stand-in in a picture)

                // THE PRICE: every state in turns, there and back, the same eye; a pass's difference against its own "off". 2572 x 1447 = a 4K
                // screen at 67 %. In the editor the frame is asked for and waited out, so "sent" is the main and render threads' part, "card" the wait.
                void Price(string id, string h, Vector3 eye, Quaternion rot, float fov, int passes)
                {
                    const int Frames = 20, Settle = 4; var ways = Env("PRICEWAYS", "off,on,noprof,off2").Split(','); var size = Env("PRICESIZE", "2572x1447").Split('x');
                    var rt = new RenderTexture(int.Parse(size[0], I), int.Parse(size[1], I), 32, RenderTextureFormat.ARGB32); rt.Create(); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
                    var card = ways.Select(_ => new List<double>()).ToArray(); var sent = ways.Select(_ => new List<double>()).ToArray(); double Mid(List<double> l) { var s = l.OrderBy(v => v).ToList(); return s[s.Count / 2]; }
                    try
                    {
                        for (int pass = 0; pass < passes; pass++) for (int o = 0; o < ways.Length; o++)
                        {
                            int k = pass % 2 == 0 ? o : ways.Length - 1 - o; Eye(eye, rot, fov, ways[k]); var a = new List<double>(); var b = new List<double>();
                            for (int i = -Settle; i < Frames; i++)
                            {
                                w.Restart(); var q = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt }; UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, q); double s = w.Elapsed.TotalMilliseconds;
                                var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                                if (i >= 0) { b.Add(s); a.Add(w.Elapsed.TotalMilliseconds - s); }
                            }
                            card[k].Add(Mid(a)); sent[k].Add(Mid(b));
                        }
                        for (int k = 0; k < ways.Length; k++)
                        {
                            string Diff(List<double>[] m) { var d = m[k].Select((v, n) => v - m[0][n]).OrderBy(v => v).ToList(); return string.Format(I, "{0:+0.00;-0.00} ({1:+0.00;-0.00} to {2:+0.00;-0.00})", d[d.Count / 2], d[0], d[d.Count - 1]); }
                            log.Append(string.Format(I, "PRICE {0} {1} {2}: card {3:0.00} ms, sent {4:0.00} ms{5}\n", id, h, ways[k], Mid(card[k]), Mid(sent[k]), k == 0 ? $"   [{passes} passes of {Frames} frames]" : $"   against off: card {Diff(card)}, sent {Diff(sent)}"));
                        }
                        Eye(eye, rot, fov, "on"); var arrays = new[] { "_UptownColour", "_UptownNormal", "_UptownSurface", "_UptownMass" }.Select(Shader.GetGlobalTexture).Where(x => x != null).ToArray();
                        var meshes = world.GetComponentsInChildren<UptownProfiles>().Select(x => x.GetComponent<MeshFilter>().sharedMesh).Where(m => m != null).ToArray();
                        log.Append(string.Format(I, "MEMORY {0} {1}: the wall arrays {2:0.0} MB, near profiles {3:0.0} MB in {4} tiles, dearest tile {5:0.0} ms\n", id, h, arrays.Sum(x => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x)) / 1048576.0,
                            meshes.Sum(x => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x)) / 1048576.0, meshes.Length, UptownProfiles.WorstMs)); Save();
                    }
                    finally { rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px); }
                }
                int price = int.Parse(Env("PRICE", "0"), I);

                GameObject rig = null;
                var hours = Env("HOURS", "noon,dusk,night,nightrain").Split(','); var states = Env("STATES", "off,on").Split(','); var cost = Env("COST", "").Split(',');
                if (Env("SPOTS", "") != "") foreach (var line in File.ReadAllLines(Env("SPOTS", "")))
                {
                    var s = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries); if (s.Length < 9 || s[0].StartsWith("#")) continue; float F(int k) => float.Parse(s[k], I);
                    if (!OnRoad(s[3], double.Parse(s[1], I), double.Parse(s[2], I), F(4), out var q, out var t)) { Say($"{s[0]}: no {s[3]} there"); continue; }
                    q += new Vector2(t.y, -t.x) * F(7); At("noon"); Ring4(new Vector3(q.x, 0f, q.y)); if (!Ground(q, s[0].Contains("deck"), out float y)) { Say(s[0] + ": no ground under it"); continue; }
                    var eye = new Vector3(q.x, y + F(8), q.y); var g = s.Length > 11 ? new Vector2(Mathf.Sin(F(11) * Mathf.Deg2Rad), Mathf.Cos(F(11) * Mathf.Deg2Rad)) : t;
                    var rot = Quaternion.LookRotation(new Vector3(g.x, F(5), g.y));   // (column 12: a bearing to look along, not the road's)
                    Say(string.Format(I, "{0}: eye ({1:0.0}, {2:0.0}, {3:0.0}), {4:0} m from Uptown's middle", s[0], eye.x, eye.y, eye.z, (q - new Vector2(-2400f, 4650f)).magnitude));
                    Say("  street lamps within 30, 60, 120, 240 m: " + string.Join(", ", new[] { 30f, 60f, 120f, 240f }.Select(r => StreetLights.CountWithin(eye, r, StreetLights.Kind.Street))));
                    foreach (int side in new[] { -1, 1 }) if (Physics.Raycast(eye, rot * Vector3.right * side, out var wall, 6f)) Say(string.Format(I, "  {0} of the eye: {1} {2:0.0} m off, at ({3:0.0}, {4:0.0}, {5:0.0})", side < 0 ? "left" : "right", wall.collider.name, wall.distance, wall.point.x, wall.point.y, wall.point.z));
                    if (rig != null) Object.DestroyImmediate(rig); rig = null;
                    if (s[0].EndsWith("car"))   // (the driver's own headlights: a car round the eye, its shell not drawn)
                    {
                        var def = CarModelLibrary.Load(CarModelLibrary.Models[0].key); rig = new GameObject("u4 car") { hideFlags = HideFlags.DontSave };
                        rig.transform.SetPositionAndRotation(new Vector3(q.x, y, q.y) + Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)) * new Vector3(0.35f, 0f, 0.25f), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                        OnFoot.CarShell.Spawn(rig.transform, def, 0, out _, solid: false); var lights = rig.AddComponent<CarLights>(); lights.shellDef = def; lights.shellZ = -def.colliderCenter.z;
                        lights.PreviewBuild(lit: true, brake: false); foreach (var r in rig.GetComponentsInChildren<Renderer>()) r.enabled = false;
                    }
                    for (int turn = 0; warm && turn < 2; turn++)   // (first all asked for, compiled several at once behind stand-ins; then drawn again, waiting for each)
                    {
                        ShaderUtil.allowAsyncCompilation = turn == 0;
                        foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                        {
                            At(h); foreach (var state in s.Length > 10 ? s[10].Split(',') : states) { Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f); HmPcShot(cam, "u4_warm", eye, rot, log); Save(); }
                        }
                        Say($"  warm round {turn} done");
                    }
                    if (warm) continue;
                    if (price > 0) { foreach (var h in s.Length > 9 ? s[9].Split(',') : hours) { At(h); foreach (var state in new[] { "off", "on" }) { Eye(eye, rot, F(6), state); HmPcShot(cam, $"u4_{s[0]}_{h}_{state}_{tag}", eye, rot, log); } Price(s[0], h, eye, rot, F(6), price); } continue; }
                    foreach (var h in s.Length > 9 ? s[9].Split(',') : hours)
                    {
                        At(h);
                        foreach (var state in s.Length > 10 ? s[10].Split(',') : states)
                        {
                            Eye(eye, rot, F(6), state); if (h.EndsWith("rain")) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                            HmPcShot(cam, $"u4_{s[0]}_{h}_{state}_{tag}", eye, rot, log);
                            var near = world.GetComponentsInChildren<UptownProfiles>().Select(x => x.GetComponent<MeshFilter>()).ToList();   // (FindObjectsByType leaves DontSave out)
                            log.Append(string.Format(I, "    air {0} {1:0.00}, near profiles {2} ({3} triangles, dearest tile {4:0.0} ms)\n", CharlotteAir.On ? "on" : "off", CharlotteAir.Weight, near.Count, near.Sum(f => f.sharedMesh != null ? (int)f.sharedMesh.GetIndexCount(0) / 3 : 0), UptownProfiles.WorstMs)); Save();
                        }
                        if (cost.Contains(s[0])) { Eye(eye, rot, F(6), "on"); log.Append(UpCost(cam, $"{s[0]} {h}, trees in", Path.Combine(dir, $"cost4_{s[0]}_{h}_{tag}_"))); Save(); }
                    }
                    CharlotteAir.Wanted = false; UptownProfiles.Wanted = true;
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
            finally { RaceHandoff.WeatherOverride = -1; CharlotteAir.Wanted = false; UptownProfiles.Wanted = true; Shader.SetGlobalFloat("_UptownFillK", 0f); stood = new Vector2Int(int.MinValue, 0); Save(); Debug.Log("[Uptown4]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
        static Vector2Int stood = new Vector2Int(int.MinValue, 0);
    }
}

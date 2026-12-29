using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>THE PARKING DECKS' PICTURES (decks2-1224): eyes given in game metres, so OLD (PSX_CITY_DECKKIT=0) and NEW stand in the same place.
    ///   PSX_DK_SPOTS = "id ex ez eh tx tz th fov;..." (e: the eye, t: what it looks at, h: metres over the ground there); PSX_DK_HOURS = noon,dusk,night; PSX_DK_TAG
    /// Output: Screenshots/decks/ID_HOUR_TAG.png.</summary>
    public static partial class CityRefSpots
    {
        /// <summary>The rooms' price at one view, at the owner's window (2572 x 1447) and at the PC picture's size: frames off, off again and on in turn, each with a pixel read back.
        /// "call" is the main thread's part (the request itself), "frame" is until the pixel is back; off against off again is the measurement's own noise.</summary>
        static string DeckCost(Camera cam, Vector3 at, Quaternion rot, int rounds, string what)
        {
            var I = CultureInfo.InvariantCulture; var sb = new StringBuilder(); bool was = CityDeckLook.Rooms, cars = DeckCars.On, ofCars = System.Environment.GetEnvironmentVariable("PSX_DK_COSTOF") == "cars";   // (cars: the parked cars' pictures against empty stalls)
            var p0 = cam.transform.position; var r0 = cam.transform.rotation; cam.transform.SetPositionAndRotation(at, rot);
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
            foreach (var size in new[] { new Vector2Int(2572, 1447), new Vector2Int(1916, 1027) })
            {
                var rt = new RenderTexture(size.x, size.y, 32, RenderTextureFormat.ARGB32); rt.Create();
                var call = new[] { new List<double>(), new List<double>(), new List<double>() }; var frame = new[] { new List<double>(), new List<double>(), new List<double>() };
                for (int i = -6; i < rounds * 3; i++)
                {
                    // (the order turns with every round: no state always follows the same one)
                    int round = (i + 6) / 3, k = ((i + 6) % 3 + round) % 3; if (ofCars) { DeckCars.On = k == 2; DeckCars.Push(); } else { CityDeckLook.Rooms = k == 2; CityDeckLook.Push(); }
                    var q = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                    w.Restart(); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, q); double a = w.Elapsed.TotalMilliseconds;
                    var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop();
                    if (i >= 0) { call[k].Add(a); frame[k].Add(w.Elapsed.TotalMilliseconds); }
                }
                foreach (var l in call) l.Sort(); foreach (var l in frame) l.Sort();
                double M(List<double> l) => l[l.Count / 2];
                sb.Append(string.Format(I, "COST {0} {1}x{2}: frame off {3:0.00} ms, off again {4:0.00}, on {5:0.00} = {6:+0.00;-0.00} (noise {7:+0.00;-0.00}); quarters off {8:0.00}-{9:0.00}, on {10:0.00}-{11:0.00}; call off {12:0.00}, on {13:0.00}; {14} rounds, {15}\n",
                    what, rt.width, rt.height, M(frame[0]), M(frame[1]), M(frame[2]), M(frame[2]) - 0.5 * (M(frame[0]) + M(frame[1])), M(frame[1]) - M(frame[0]),
                    frame[0][rounds / 4], frame[0][rounds * 3 / 4], frame[2][rounds / 4], frame[2][rounds * 3 / 4], 0.5 * (M(call[0]) + M(call[1])), M(call[2]), rounds, SystemInfo.graphicsDeviceName));
                rt.Release(); Object.DestroyImmediate(rt);
            }
            CityDeckLook.Rooms = was; CityDeckLook.Push(); DeckCars.On = cars; DeckCars.Push(); cam.transform.SetPositionAndRotation(p0, r0); Object.DestroyImmediate(px);
            return sb.ToString();
        }

        public static void RunDeckPictures()
        {
            var I = CultureInfo.InvariantCulture; int code = 0, shots = 0; var log = new StringBuilder();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "decks"); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dir), "bldg"));
            string tag = System.Environment.GetEnvironmentVariable("PSX_DK_TAG") ?? "new"; bool pc = System.Environment.GetEnvironmentVariable("PSX_DK_PC") != "0";   // (as the PC player's window: HmPcShot, Screenshots/bldg/deck_*.jpg)
            void Sheet()
            {
                DeckCars.Make(); log.Append("DECK CARS " + DeckCars.Said + "\n"); var s = DeckCars.Sheet; if (s == null) return;   // (in the game the scene's load makes it)
                var t = new Texture2D(s.width, s.height, TextureFormat.RGBA32, false); var act = RenderTexture.active; RenderTexture.active = s; t.ReadPixels(new Rect(0, 0, s.width, s.height), 0, 0); t.Apply(); RenderTexture.active = act;
                File.WriteAllBytes(Path.Combine(dir, $"sheet_{tag}.png"), t.EncodeToPNG()); Object.DestroyImmediate(t);
            }
            // (PSX_DK_SPOTS=sheet: the sheet alone, no city)
            if (System.Environment.GetEnvironmentVariable("PSX_DK_SPOTS") == "sheet") { TexturePrefs.Enhanced = true; Sheet(); File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString()); EditorApplication.Exit(DeckCars.Sheet != null ? 0 : 1); return; }
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                CityDeckLook.Rooms = System.Environment.GetEnvironmentVariable("PSX_DECKROOMS") != "0";   // (the pictures show the rooms, whatever the build's default)
                CityDeckLook.Push();   // (in the game CityWorld.OnEnable does; an edit-mode city is never enabled)
                Sheet();
                // (no car in these pictures: the paint shader's many forms need not be made for them)
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                string spots = System.Environment.GetEnvironmentVariable("PSX_DK_SPOTS") ?? ""; if (spots == "street") { spots = DeckStreet(map, log); File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString()); }
                // (PSX_DK_NEXT = a file: when the list is done the job waits, half an hour at most, for more views to be written there, "end" ends it; a load of the city is dear)
                IEnumerable<string> Views()
                {
                    foreach (var s in spots.Split(';')) yield return s;
                    string next = System.Environment.GetEnvironmentVariable("PSX_DK_NEXT"); if (string.IsNullOrEmpty(next)) yield break;
                    for (var t0 = System.DateTime.Now; (System.DateTime.Now - t0).TotalMinutes < 30.0; System.Threading.Thread.Sleep(1000))
                    {
                        if (!File.Exists(next)) continue; string more = File.ReadAllText(next).Trim(); File.Delete(next); if (more == "end") yield break;
                        foreach (var s in more.Split(';')) yield return s; t0 = System.DateTime.Now;
                    }
                }
                foreach (var spot in Views())
                {
                    var q = spot.Split(' '); if (q.Length < 7) continue;
                    float F(int k) => float.Parse(q[k], I);
                    var at = new Vector3(F(1), 0f, F(2)); var to = new Vector3(F(4), 0f, F(5));
                    at.y = CityElevation.GroundY(map, at.x, at.z); world.EnsureRing(at, 2); Physics.SyncTransforms();
                    float Ground(Vector3 p, float up) { float g = CityElevation.GroundY(map, p.x, p.z); return Physics.Raycast(new Vector3(p.x, g + up, p.z), Vector3.down, out var h, up + 20f, 1 << 8) ? h.point.y : g; }
                    at.y = Ground(at, 2.5f) + F(3); to.y = Ground(to, 2.5f) + F(6);
                    // (the car itself out of the picture, behind the eye)
                    var back = at - Vector3.ProjectOnPlane(to - at, Vector3.up).normalized * 9f; if (car != null) car.TeleportTo(back, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - at, Vector3.up)));
                    foreach (var h in q.Length > 8 ? q[8].Split(',') : Pick("PSX_DK_HOURS", "noon"))
                    {
                        bool rain = h == "nightrain"; int hour = HourOf(rain ? "night" : h); RaceHandoff.CalendarDay = 0; RaceHandoff.WeatherOverride = rain ? (int)Weather.Rain : -1; TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        var hd = TimeOfDay.At(hour); NightGlow.PreviewAll(hd.lightsOn);
                        foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hd.lightsOn && System.Environment.GetEnvironmentVariable("PSX_DK_HEAD") != "0");
                        if (!pc) TextureHD.OffAll(); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push();
                        float was = cam.fieldOfView; if (q.Length > 7) cam.fieldOfView = F(7);
                        cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to - at)); CityPropKit.DrawBldg(cam);   // (edit mode runs no LateUpdate)
                        void Shoot(string suffix) { if (pc) HmPcShot(cam, $"deck_{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at), log); else PSXScreenshotTool.ShotAs(cam, $"decks/{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at)); shots++; }
                        if (rain) WeatherFx.Preview(Weather.Rain, cam, 2.5f);
                        Shoot("");
                        // (PSX_DK_OLD=1 and the shader of PC147 beside the new one in a test box: the same view as it was)
                        var before = System.Environment.GetEnvironmentVariable("PSX_DK_OLD") == "1" && !q[0].Contains("pass") && !q[0].Contains("look") ? Shader.Find("PSX/DeckRoomOld") : null; var now = Shader.Find("PSX/DeckRoom");
                        if (before != null) { var swap = new List<Material>(); foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m.shader == now) { m.shader = before; swap.Add(m); } CityDeckLook.Push(); Shoot("_old"); foreach (var m in swap) m.shader = now; }
                        if (rain) WeatherFx.PreviewClear();
                        if (System.Environment.GetEnvironmentVariable("PSX_DK_FLAT") == "1")
                        {
                            // (the LAB row's other side, by the row itself)
                            var row = LabSwitches.Find("deckrooms"); log.Append($"LAB deckrooms before {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            LabSwitches.Set(row, false, false); log.Append($", off {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            CityPropKit.DrawBldg(cam);
                            Shoot("_flat");
                            LabSwitches.Set(row, true, false); log.Append($", on {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}\n");
                        }
                        if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_COST"), out int pairs) && pairs > 0) log.Append(DeckCost(cam, at, Quaternion.LookRotation(to - at), pairs, q[0] + " " + h));
                        cam.fieldOfView = was;
                        File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString());   // (a run that has to stop keeps what it measured)
                        log.Append(string.Format(I, "{0} {1} {2}: eye ({3:0.0}, {4:0.00}, {5:0.0})\n", q[0], h, tag, at.x, at.y, at.z));
                    }
                    world.DropAll();
                }
                log.Append($"{shots} frames; kit {(CityKit.Get() != null && CityKit.Get().slots != null ? CityKit.Get().slots.Length : 0)} slots; {CityMeshes.DeckFrontReport}\nDECK PICTURES OK\n");
            }
            catch (System.Exception ex) { log.Append("DECK PICTURES FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally { File.WriteAllText(Path.Combine(dir, $"log_{tag}.txt"), log.ToString()); Debug.Log("[DeckPics]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

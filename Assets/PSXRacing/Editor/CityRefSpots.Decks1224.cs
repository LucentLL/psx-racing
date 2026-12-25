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
            var I = CultureInfo.InvariantCulture; var sb = new StringBuilder(); bool was = CityDeckLook.Rooms;
            var p0 = cam.transform.position; var r0 = cam.transform.rotation; cam.transform.SetPositionAndRotation(at, rot);
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false); var w = new System.Diagnostics.Stopwatch();
            foreach (var size in new[] { new Vector2Int(2572, 1447), new Vector2Int(1916, 1027) })
            {
                var rt = new RenderTexture(size.x, size.y, 32, RenderTextureFormat.ARGB32); rt.Create();
                var call = new[] { new List<double>(), new List<double>(), new List<double>() }; var frame = new[] { new List<double>(), new List<double>(), new List<double>() };
                for (int i = -6; i < rounds * 3; i++)
                {
                    // (the order turns with every round: no state always follows the same one)
                    int round = (i + 6) / 3, k = ((i + 6) % 3 + round) % 3; CityDeckLook.Rooms = k == 2; CityDeckLook.Push();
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
            CityDeckLook.Rooms = was; CityDeckLook.Push(); cam.transform.SetPositionAndRotation(p0, r0); Object.DestroyImmediate(px);
            return sb.ToString();
        }

        /// <summary>What the graphics card pays for the openings of one view at the owner's window size: everything in the view drawn once for the depth, then the surfaces
        /// of PSX/DeckRoom alone, once and N times more, until a pixel is back; the difference by N is one frame's worth of them. Rooms off and on in turn.</summary>
        static string DeckGpu(Camera cam, Vector3 at, Quaternion rot, int rounds, int times, string what, string dir)
        {
            var I = CultureInfo.InvariantCulture; bool was = CityDeckLook.Rooms; var p0 = cam.transform.position; var r0 = cam.transform.rotation; float asp = cam.aspect;
            const int W = 2572, H = 1447; cam.transform.SetPositionAndRotation(at, rot); cam.aspect = W / (float)H;
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create(); var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt });   // (leaves the frame's lights and numbers set)
            var planes = GeometryUtility.CalculateFrustumPlanes(cam); var rest = new List<(Renderer r, Material m, int sub)>(); var deck = new List<(Renderer r, Material m, int sub)>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length && i < mf.sharedMesh.subMeshCount; i++) if (ms[i] != null) { if (ms[i].shader.name == "PSX/DeckRoom") deck.Add((r, ms[i], i)); else if (ms[i].renderQueue < 2500) rest.Add((r, ms[i], i)); }
            }
            UnityEngine.Rendering.CommandBuffer Make(int n)
            {
                var c = new UnityEngine.Rendering.CommandBuffer { name = "decks x" + n }; c.SetRenderTarget(rt); c.ClearRenderTarget(true, true, Color.black); c.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
                c.SetGlobalVector("_WorldSpaceCameraPos", at); c.SetGlobalVector("_ScreenParams", new Vector4(W, H, 1f + 1f / W, 1f + 1f / H)); c.SetGlobalVector("_ProjectionParams", new Vector4(-1f, cam.nearClipPlane, cam.farClipPlane, 1f / cam.farClipPlane)); foreach (var d in rest) c.DrawRenderer(d.r, d.m, d.sub, 0); for (int k = 0; k < n; k++) foreach (var d in deck) c.DrawRenderer(d.r, d.m, d.sub, 0); return c;
            }
            var one = Make(1); var many = Make(1 + times); var w = new System.Diagnostics.Stopwatch(); var t = new[] { new List<double>(), new List<double>() };
            double Run(UnityEngine.Rendering.CommandBuffer c)
            {
                w.Restart(); Graphics.ExecuteCommandBuffer(c); var act = RenderTexture.active; RenderTexture.active = rt; px.ReadPixels(new Rect(W / 2, H / 2, 1, 1), 0, 0); RenderTexture.active = act; w.Stop(); return w.Elapsed.TotalMilliseconds;
            }
            for (int i = -4; i < rounds * 2; i++)
            {
                int k = (i & 1) ^ ((i >> 1) & 1); CityDeckLook.Rooms = k == 1; CityDeckLook.Push(); double a = Run(one), b = Run(many), a2 = Run(one); if (i >= 0) t[k].Add((b - 0.5 * (a + a2)) / times);
            }
            foreach (var l in t) l.Sort(); double M(List<double> l, float f = 0.5f) => l[Mathf.Clamp((int)(l.Count * f), 0, l.Count - 1)];
            // (the picture the number stands for, and how much of it the openings are: the rooms' surfaces drawn over a black screen behind the rest's depth)
            CityDeckLook.Rooms = true; CityDeckLook.Push(); Run(one); var full = new Texture2D(W, H, TextureFormat.RGB24, false); var ac = RenderTexture.active; RenderTexture.active = rt; full.ReadPixels(new Rect(0, 0, W, H), 0, 0); full.Apply();
            var before = full.GetPixels32(); File.WriteAllBytes(Path.Combine(dir, "gpu_" + what.Replace(' ', '_') + ".jpg"), full.EncodeToJPG(85));
            var bare = Make(0); Graphics.ExecuteCommandBuffer(bare); RenderTexture.active = rt; full.ReadPixels(new Rect(0, 0, W, H), 0, 0); full.Apply(); var after = full.GetPixels32(); RenderTexture.active = ac; long diff = 0;
            for (int i = 0; i < before.Length; i++) if (before[i].r != after[i].r || before[i].g != after[i].g || before[i].b != after[i].b) diff++;
            string res = string.Format(I, "GPU {0} {1}x{2}: the openings cost {3:0.000} ms flat, {4:0.000} ms with rooms = {5:+0.000;-0.000} ms (quarters flat {6:0.000}-{7:0.000}, rooms {8:0.000}-{9:0.000}); {10} deck surfaces, {11} others, {12:0.0} % of the picture, x{13}, {14} rounds\n",
                what, W, H, M(t[0]), M(t[1]), M(t[1]) - M(t[0]), M(t[0], 0.25f), M(t[0], 0.75f), M(t[1], 0.25f), M(t[1], 0.75f), deck.Count, rest.Count, 100.0 * diff / before.Length, times, rounds);
            one.Release(); many.Release(); bare.Release(); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px); Object.DestroyImmediate(full);
            CityDeckLook.Rooms = was; CityDeckLook.Push(); cam.aspect = asp; cam.transform.SetPositionAndRotation(p0, r0); return res;
        }

        /// <summary>PSX_DK_GO = a file: the measurements wait for it (the card free of other editors), until PSX_DK_UNTIL (HH:mm).</summary>
        static string DeckWait()
        {
            string go = System.Environment.GetEnvironmentVariable("PSX_DK_GO"); if (string.IsNullOrEmpty(go) || File.Exists(go)) return "";
            var end = System.DateTime.ParseExact(System.Environment.GetEnvironmentVariable("PSX_DK_UNTIL") ?? "23:24", "HH:mm", CultureInfo.InvariantCulture); var t0 = System.DateTime.Now;
            while (!File.Exists(go) && System.DateTime.Now < end) System.Threading.Thread.Sleep(500);
            return string.Format(CultureInfo.InvariantCulture, "waited {0:0} s for the card: {1}\n", (System.DateTime.Now - t0).TotalSeconds, File.Exists(go) ? "clean" : "NOT CLEAN, time over");
        }

        public static void RunDeckPictures()
        {
            var I = CultureInfo.InvariantCulture; int code = 0, shots = 0; var log = new StringBuilder();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "decks"); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dir), "bldg"));
            string tag = System.Environment.GetEnvironmentVariable("PSX_DK_TAG") ?? "new"; bool pc = System.Environment.GetEnvironmentVariable("PSX_DK_PC") != "0";   // (as the PC player's window: HmPcShot, Screenshots/bldg/deck_*.jpg)
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun(); var car = player.GetComponent<CarController>();
                CityDeckLook.Rooms = System.Environment.GetEnvironmentVariable("PSX_DECKROOMS") != "0";   // (the pictures show the rooms, whatever the build's default)
                CityDeckLook.Push();   // (in the game CityWorld.OnEnable does; an edit-mode city is never enabled)
                // (no car in these pictures: the paint shader's many forms need not be made for them)
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var spot in (System.Environment.GetEnvironmentVariable("PSX_DK_SPOTS") ?? "").Split(';'))
                {
                    var q = spot.Split(' '); if (q.Length < 7) continue;
                    float F(int k) => float.Parse(q[k], I);
                    var at = new Vector3(F(1), 0f, F(2)); var to = new Vector3(F(4), 0f, F(5));
                    at.y = CityElevation.GroundY(map, at.x, at.z); world.EnsureRing(at, int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_RING"), out int ring) ? ring : 2); Physics.SyncTransforms();
                    float Ground(Vector3 p, float up) { float g = CityElevation.GroundY(map, p.x, p.z); return Physics.Raycast(new Vector3(p.x, g + up, p.z), Vector3.down, out var h, up + 20f, 1 << 8) ? h.point.y : g; }
                    at.y = Ground(at, 2.5f) + F(3); to.y = Ground(to, 2.5f) + F(6);
                    // (the car itself out of the picture, behind the eye)
                    var back = at - Vector3.ProjectOnPlane(to - at, Vector3.up).normalized * 9f; if (car != null) car.TeleportTo(back, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - at, Vector3.up)));
                    foreach (var h in Pick("PSX_DK_HOURS", "noon"))
                    {
                        int hour = HourOf(h); RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        var hd = TimeOfDay.At(hour); NightGlow.PreviewAll(hd.lightsOn);
                        foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(hd.lightsOn && System.Environment.GetEnvironmentVariable("PSX_DK_HEAD") != "0");
                        if (!pc) TextureHD.OffAll(); PSXTexDecode.StampAll(); CarLights.PushGlobals(); CityDeckLook.Push();
                        float was = cam.fieldOfView; if (q.Length > 7) cam.fieldOfView = F(7);
                        cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to - at)); CityPropKit.DrawBldg(cam);   // (edit mode runs no LateUpdate)
                        void Shoot(string suffix) { if (pc) HmPcShot(cam, $"deck_{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at), log); else PSXScreenshotTool.ShotAs(cam, $"decks/{q[0]}_{h}_{tag}{suffix}", at, Quaternion.LookRotation(to - at)); shots++; }
                        Shoot("");
                        if (System.Environment.GetEnvironmentVariable("PSX_DK_FLAT") == "1")
                        {
                            // (the LAB row's other side, by the row itself)
                            var row = LabSwitches.Find("deckrooms"); log.Append($"LAB deckrooms before {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            LabSwitches.Set(row, false, false); log.Append($", off {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}");
                            CityPropKit.DrawBldg(cam);
                            Shoot("_flat");
                            LabSwitches.Set(row, true, false); log.Append($", on {CityDeckLook.Rooms}/{Shader.GetGlobalFloat("_PSXDeckRoom")}\n");
                        }
                        if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_GPU"), out int times) && times > 0) { log.Append(DeckWait()); log.Append(DeckGpu(cam, at, Quaternion.LookRotation(to - at), 20, times, q[0] + " " + h, dir)); }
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

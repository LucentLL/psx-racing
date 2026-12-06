using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// UNDER A BRIDGE (bridgeshade 12-06): the EDIT-MODE harness. Charlotte opened as the PC build has it (run
    /// with PSX_PROFILE=PC: the 360 m sun map at 4096, the sky map at 1024), the hour applied through TimeOfDay
    /// and PSXGlobals (which turns SunShadows on), the player's car stood where the in-game picture tool stands
    /// it (nearest road, heading toward a second point, right of the centre line), the game's chase pose from
    /// ChaseCamera.SteadyPose; SunShadows draws both maps for the camera from its own beginCameraRendering hook
    /// exactly as in play (edit mode redraws the sky map every frame), and the frame goes through
    /// PSXScreenshotTool.ShotAs (PSX/Blit, the film grade). No play mode, no sound.
    ///
    ///   -executeMethod PSXRacing.EditorTools.BridgeShadeShots.Run
    ///   PSX_BS_PLACES = id~lat~lon~towardLat~towardLon;...   (or id~X~x~z~towardX~towardZ in game metres)
    ///   PSX_BS_HOURS = noon,afternoon   PSX_BS_MODES = old,new   PSX_BS_DAY = 320   PSX_BS_H = 720
    ///   PSX_BS_DIAG = 1: also the light terms raw (PSX/Lit _PSXIdMask 3: r the sun as shadowed, g the sky as
    ///   kept, x 0.25 of a unit of light), no grade, per mode.
    /// Output: Screenshots/bridgeshade/&lt;id&gt;_&lt;pose&gt;_&lt;hour&gt;_&lt;mode&gt;.png and bridgeshade_log.txt.
    /// </summary>
    public static class BridgeShadeShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "bridgeshade");
            Directory.CreateDirectory(dir);
            var log = new StringBuilder("BRIDGESHADE " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            int code = 0;
            bool wasOn = BridgeShade.On;
            try
            {
                log.Append($"profile PC {PlatformProfile.PC} PCShadows {PlatformProfile.PCShadows}\n");
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                int h = int.Parse(System.Environment.GetEnvironmentVariable("PSX_BS_H") ?? "720", Ci);
                PSXScreenshotTool.HeightOverride = h;
                TexturePrefs.Enhanced = true;
                // no HUD: the built game's picture tool shoots the world only
                foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
                string[] hours = (System.Environment.GetEnvironmentVariable("PSX_BS_HOURS") ?? "noon,afternoon").Split(',');
                string[] modes = (System.Environment.GetEnvironmentVariable("PSX_BS_MODES") ?? "old,new").Split(',');
                bool diag = System.Environment.GetEnvironmentVariable("PSX_BS_DIAG") == "1";
                int day = int.Parse(System.Environment.GetEnvironmentVariable("PSX_BS_DAY") ?? "320", Ci);
                string places = System.Environment.GetEnvironmentVariable("PSX_BS_PLACES") ??
                    "own2deck~35.125670~-80.917690~35.125709~-80.917420";

                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 5) continue;
                    Vector2 at, toward;
                    if (f[1] == "X") { at = new Vector2(F(f[2]), F(f[3])); toward = new Vector2(F(f[4]), F(f[5])); }
                    else { at = CityRefSpots.LL(double.Parse(f[1], Ci), double.Parse(f[2], Ci)); toward = CityRefSpots.LL(double.Parse(f[3], Ci), double.Parse(f[4], Ci)); }
                    if (!map.NearestRoadPoint(at, 300f, false, out int ei, out float s0, out _)) { log.Append(f[0] + ": no road\n"); continue; }
                    var e = map.edges[ei];
                    var q = e.PointAt(s0); var tt = e.TangentAt(s0);
                    if (Vector2.Dot(tt, toward - q) < 0f) tt = -tt;
                    var t3 = new Vector3(tt.x, 0f, tt.y).normalized;
                    var right = Vector3.Cross(Vector3.up, t3).normalized;
                    var pos = new Vector3(q.x, e.YAt(s0), q.y) + right * Mathf.Clamp(e.width * 0.25f, 1.6f, 5.5f);
                    world.EnsureRing(pos, 1);
                    if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out var hit, 8f)) pos = hit.point;
                    pos += Vector3.up * 0.45f;
                    var rot = Quaternion.LookRotation(t3);
                    if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);

                    var poses = new List<(string name, Vector3 eye, Quaternion r, float fov)>();
                    float baseFov = cam.fieldOfView;
                    try
                    {
                        System.Enum.TryParse("Chase", true, out ChaseCamera.View view);
                        ChaseCamera.SteadyPose(view, 16f / 9f, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                               ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out Vector3 cp, out Quaternion cr, out float vf, out _);
                        poses.Add(("chase", cp, cr, vf));
                    }
                    catch (System.Exception ex)
                    {
                        log.Append("chase pose fallback: " + ex.Message + "\n");
                        Vector3 eye0 = pos - t3 * 6.5f + Vector3.up * 2.3f;
                        poses.Add(("chase", eye0, Quaternion.LookRotation(pos + Vector3.up * 0.8f + t3 * 12f - eye0), baseFov));
                    }
                    // the driver's eye, just in front of the car (no bonnet in the frame), looking down the lane
                    Vector3 de = pos + t3 * 2.6f + Vector3.up * 0.75f;
                    poses.Add(("eye", de, Quaternion.LookRotation(t3 * 40f + Vector3.down * 1.6f), baseFov));
                    // the same eye looking down the road at ~11 degrees: the near deck fills the frame (the numbers' boxes)
                    poses.Add(("down", de, Quaternion.LookRotation(t3 * 20f + Vector3.down * 4f), baseFov));
                    log.Append(string.Format(Ci, "{0}\tedge e{1} '{2}' s {3:0.0}\tcar ({4:0.0}, {5:0.00}, {6:0.0}) fwd ({7:0.00}, {8:0.00})\n", f[0], ei, e.name, s0, pos.x, pos.y, pos.z, t3.x, t3.z));

                    ShootAll(cam, sun, dir, f[0], poses, hours, modes, day, diag, h, log);
                    world.DropAll();
                }

                // THE TEST YARD (PSX_BS_SYNTH=1; no tunnel stage is built in this sandbox): one warm concrete slab
                // 70 m up in the open air over the I-77 / I-485 interchange (nothing over it but sky), PSX/Lit
                // throughout, with on it a 40 m TUNNEL (two walls 6 m high and a roof, 9 m apart), an open BRIDGE
                // (a 12 m deck 6.5 m up, crossing it, no walls under it) and a 3 m WALL beside the road for an
                // ordinary cast shadow. Frames inside the tunnel, at its mouth, and toward the bridge.
                if (System.Environment.GetEnvironmentVariable("PSX_BS_SYNTH") == "1")
                {
                    var yard = new GameObject("~bridgeshadeYard");
                    var mat = new Material(Shader.Find("PSX/Lit")) { color = new Color(0.72f, 0.64f, 0.54f) };
                    Vector3 o = new Vector3(-9097f, 160f, -6546f);
                    void Box(string n, Vector3 c, Vector3 s)
                    {
                        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        b.name = n; b.transform.SetParent(yard.transform); b.transform.position = o + c; b.transform.localScale = s;
                        b.GetComponent<Renderer>().sharedMaterial = mat;
                        if (n == "tunnelRoof" || n == "hill") b.layer = 30;
                    }
                    Box("slab", new Vector3(-50f, -0.15f, 0f), new Vector3(200f, 0.3f, 50f));
                    Box("tunnelL", new Vector3(-70f, 3f, -4.8f), new Vector3(100f, 6f, 0.6f));
                    Box("tunnelR", new Vector3(-70f, 3f, 4.8f), new Vector3(100f, 6f, 0.6f));
                    Box("tunnelRoof", new Vector3(-70f, 6.5f, 0f), new Vector3(100f, 1f, 10.2f));
                    // the hill the bore goes through (a bored tunnel has ground over it on every side; a thin-walled
                    // box with open land beside it does not, and is NOT told from a bridge by this rule)
                    if (System.Environment.GetEnvironmentVariable("PSX_BS_HILL") != "0")
                        Box("hill", new Vector3(-70f, 10f, 0f), new Vector3(100f, 6f, 130f));   // a mountain: 65 m of hill either side of the bore
                    Box("bridge", new Vector3(30f, 7.1f, 0f), new Vector3(12f, 1.2f, 50f));
                    Box("wall", new Vector3(30f, 1.5f, -9f), new Vector3(40f, 3f, 0.5f));
                    var poses = new List<(string name, Vector3 eye, Quaternion r, float fov)>
                    {
                        ("tunnelmid", o + new Vector3(-70f, 1.4f, 0f), Quaternion.LookRotation(new Vector3(-1f, -0.12f, 0.25f)), 60f),
                        ("tunnellast", o + new Vector3(-42f, 1.4f, 0f), Quaternion.LookRotation(new Vector3(1f, -0.12f, 0f)), 60f),
                        ("aboveMouth", o + new Vector3(-22f, 45f, 0f), Quaternion.LookRotation(Vector3.down, Vector3.right), 60f),
                        ("tunnelmouth", o + new Vector3(-2f, 1.4f, 0f), Quaternion.LookRotation(new Vector3(-1f, -0.1f, 0f)), 60f),
                        ("bridge", o + new Vector3(8f, 1.4f, -3f), Quaternion.LookRotation(new Vector3(1f, -0.16f, 0f)), 60f),
                    };
                    if (car != null) car.TeleportTo(o + new Vector3(-48f, 0.45f, 18f), Quaternion.identity);
                    world.EnsureRing(new Vector3(o.x, 0f, o.z), 1);
                    {
                        // the floor profile: world points along the bore's centre line, 30 m in to 20 m out of its +x mouth,
                        // five across the lane, as pixels of the aboveMouth frame (16:9, the frame's fov, straight down)
                        var ap = poses.Find(q => q.name == "aboveMouth");
                        int pw = Mathf.RoundToInt(h * 16f / 9f) & ~1;
                        var V = Matrix4x4.TRS(ap.eye, ap.r, Vector3.one).inverse; V.SetRow(2, -V.GetRow(2));
                        var P = Matrix4x4.Perspective(ap.fov, (float)pw / h, 0.3f, 1000f);
                        var sbp = new StringBuilder("metre_from_mouth\tz\tpx\tpy\n");
                        for (int mm = -30; mm <= 20; mm++)
                            foreach (float zz in new[] { -1.5f, -0.75f, 0f, 0.75f, 1.5f })
                            {
                                var c4 = P * V * new Vector4(o.x - 20f + mm, o.y, o.z + zz, 1f);
                                float px = (c4.x / c4.w * 0.5f + 0.5f) * pw, py = (1f - (c4.y / c4.w * 0.5f + 0.5f)) * h;
                                sbp.AppendLine(string.Format(Ci, "{0}\t{1}\t{2:0.0}\t{3:0.0}", mm, zz, px, py));
                            }
                        File.WriteAllText(Path.Combine(dir, "profile_points.txt"), sbp.ToString());
                    }
                    ShootAll(cam, sun, dir, "yard", poses, hours, modes, day, diag, h, log);
                    Object.DestroyImmediate(yard);
                    world.DropAll();
                }

                // A TUNNEL (PSX_BS_TUNNEL = a stage scene id, e.g. BlueRidge): the bores the builder lit (TunnelLampRow),
                // from the middle of each looking along it, and from 30 m outside its first mouth looking in
                string stage = System.Environment.GetEnvironmentVariable("PSX_BS_TUNNEL");
                if (!string.IsNullOrEmpty(stage))
                {
                    int ti = TrackCatalog.IndexOf(stage);
                    var sdef = TrackCatalog.At(ti);
                    if (!PSXScreenshotTool.Open(sdef, out var scam, out var splayer)) log.Append("tunnel scene " + stage + " did not open (" + sdef.id + ")\n");
                    else
                    {
                        foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
                        var ssun = NightLookShots.FindSun();
                        int bi = 0;
                        foreach (var row in Object.FindObjectsByType<TunnelLampRow>(FindObjectsInactive.Include))
                        {
                            if (row.heads == null || row.heads.Length < 2 || bi >= 2) continue;
                            var hm = row.heads[row.heads.Length / 2];
                            var dA = row.heads[Mathf.Min(row.heads.Length / 2 + 1, row.heads.Length - 1)] - row.heads[Mathf.Max(row.heads.Length / 2 - 1, 0)];
                            dA.y = 0f; dA.Normalize();
                            var side = Vector3.Cross(Vector3.up, dA);
                            Vector3 floor = Vector3.zero; bool ok = false;
                            foreach (float sg in new[] { 1f, -1f })
                            {
                                var probe = hm + side * (3.5f * sg);
                                if (Physics.Raycast(probe, Vector3.down, out var fh, 12f) && Physics.Raycast(fh.point + Vector3.up * 0.5f, Vector3.up, 15f))
                                { floor = fh.point; ok = true; break; }
                            }
                            if (!ok) { log.Append($"bore {bi}: no floor under a roof beside the lamp row\n"); bi++; continue; }
                            var poses = new List<(string name, Vector3 eye, Quaternion r, float fov)>
                            {
                                ("mid", floor + Vector3.up * 1.2f, Quaternion.LookRotation(dA * 30f + Vector3.down * 1.0f), scam.fieldOfView),
                            };
                            var h0 = row.heads[0];
                            var dIn = row.heads[1] - h0; dIn.y = 0f; dIn.Normalize();
                            Vector3 outside = floor + (h0 - hm); outside.y = floor.y;
                            outside -= dIn * 30f;
                            if (Physics.Raycast(outside + Vector3.up * 20f, Vector3.down, out var oh, 40f)) outside = oh.point;
                            poses.Add(("mouth", outside + Vector3.up * 1.2f, Quaternion.LookRotation(dIn * 40f + Vector3.down * 1.0f), scam.fieldOfView));
                            log.Append(string.Format(Ci, "tunnel_{0}{1}\tfloor ({2:0.0}, {3:0.0}, {4:0.0}) along ({5:0.00}, {6:0.00}) heads {7}\n", stage, bi, floor.x, floor.y, floor.z, dA.x, dA.z, row.heads.Length));
                            ShootAll(scam, ssun, dir, $"tunnel{bi}", poses, hours, modes, day, diag, h, log);
                            bi++;
                        }
                        if (bi == 0) log.Append("no TunnelLampRow in " + stage + "\n");
                    }
                }
                log.Append("BRIDGESHADE OK\n");
            }
            catch (System.Exception ex) { log.Append("BRIDGESHADE FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                BridgeShade.On = wasOn;
                PSXScreenshotTool.HeightOverride = 0;
                Shader.SetGlobalFloat("_PSXIdMask", 0f);
                File.WriteAllText(Path.Combine(dir, "bridgeshade_log.txt"), log.ToString());
                Debug.Log("[BridgeShade]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static float F(string s) => float.Parse(s, Ci);

        static void ShootAll(Camera cam, Light sun, string dir, string id, List<(string name, Vector3 eye, Quaternion r, float fov)> poses,
                             string[] hours, string[] modes, int day, bool diag, int h, StringBuilder log)
        {
            float baseFov = cam.fieldOfView;
            foreach (var hn in hours)
            {
                bool fog = hn.StartsWith("fog");
                string hb = fog ? hn.Substring(3) : hn;
                int hour = hb == "noon" ? TimeOfDay.Noon : hb == "morning" ? TimeOfDay.Morning : hb == "dusk" ? TimeOfDay.Dusk : hb == "night" ? TimeOfDay.Night : TimeOfDay.Afternoon;
                RaceHandoff.CalendarDay = day;
                RaceHandoff.WeatherOverride = (int)(fog ? Weather.Fog : Weather.Clear);   // the built frames' weather=Clear; "fog<hour>" = Fog
                TimeOfDay.Apply(hour, sun);
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                if (globals != null) globals.Apply();
                NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                log.Append(string.Format(Ci, "  {0}: sun map {1:0.00} sky map {2:0.00} to-sun {3} sunmap {4} skymap {5}\n", hn, SunShadows.Strength, SunShadows.SkyStrength,
                    (Vector3)Shader.GetGlobalVector("_PSXLightDir"), SunShadows.Map != null ? SunShadows.Map.width : 0, SunShadows.SkyMap != null ? SunShadows.SkyMap.width : 0));
                foreach (var m in modes)
                {
                    BridgeShade.On = m != "old";
                    // "newNN": NEW with _PSXShadeHue at NN/100 (the tuning sweep); "new": the default
                    BridgeShade.Version = m == "new1" ? 1f : m.StartsWith("new2") ? 2f : 3f;
                    BridgeShade.Init();
                    // "new+_Global=value+...": NEW with those globals (a tuning sweep; the file name keeps the mode string)
                    foreach (var kv in m.Split('+'))
                    {
                        int eq = kv.IndexOf('=');
                        if (eq > 0) Shader.SetGlobalFloat(kv.Substring(0, eq), float.Parse(kv.Substring(eq + 1), Ci));
                    }
                    if (m.Length > 4 && m.StartsWith("new") && !m.Contains("+") && !m.StartsWith("new2")) Shader.SetGlobalFloat("_PSXShadeHue", int.Parse(m.Substring(3), Ci) / 100f);
                    foreach (var p in poses)
                    {
                        cam.fieldOfView = p.fov;
                        int maskWas = cam.cullingMask;
                        if (p.name.StartsWith("above")) cam.cullingMask &= ~(1 << 30);   // a cutaway: roof and hill unseen, still casting
                        CarLights.PushGlobals();
                        PSXScreenshotTool.ShotAs(cam, $"bridgeshade/{id}_{p.name}_{hn}_{m}", p.eye, p.r);
                        cam.cullingMask = maskWas;
                        if (diag)
                        {
                            foreach (var dm in (System.Environment.GetEnvironmentVariable("PSX_BS_DIAGMODES") ?? "3").Split(','))
                            {
                                Shader.SetGlobalFloat("_PSXIdMask", float.Parse(dm, Ci));
                                RawShot(cam, Path.Combine(dir, $"{id}_{p.name}_{hn}_{m}_diag{dm}.png"), p.eye, p.r, h);
                            }
                            Shader.SetGlobalFloat("_PSXIdMask", 0f);
                        }
                    }
                    cam.fieldOfView = baseFov;
                }
            }
        }

        /// <summary>The camera's own frame, no blit, no grade: the id pass's numbers x 2.5 (0.25 a unit of light).</summary>
        static void RawShot(Camera cam, string path, Vector3 pos, Quaternion rot, int h)
        {
            int w = Mathf.RoundToInt(h * 16f / 9f) & ~1;
            var oldPos = cam.transform.position; var oldRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(pos, rot);
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            rt.Create();
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req))
            {
                RenderPipeline.SubmitRenderRequest(cam, req);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true);
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
                RenderTexture.active = prev;
                var px = t.GetPixels();
                var o = new Texture2D(w, h, TextureFormat.RGB24, false, true);
                for (int i = 0; i < px.Length; i++) px[i] = new Color(Mathf.Clamp01(px[i].r * 2.5f), Mathf.Clamp01(px[i].g * 2.5f), Mathf.Clamp01(px[i].b * 2.5f), 1f);
                o.SetPixels(px); o.Apply();
                File.WriteAllBytes(path, o.EncodeToPNG());
                Object.DestroyImmediate(t); Object.DestroyImmediate(o);
            }
            rt.Release(); Object.DestroyImmediate(rt);
            cam.transform.SetPositionAndRotation(oldPos, oldRot);
        }
    }
}

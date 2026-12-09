using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND C's PICTURES (12-08, bridges seen through): the sweep's places and the check's worst cases, OLD
    /// (CityMeshes.BridgeFixOn off) | NEW (on), by day and by night, from the CHASE view behind the player's car
    /// ON THE LOWER ROAD, in EDIT mode (Charlotte opened as the PC build has it: PSX_PROFILE=PC, PSX_HD=1,
    /// PSX_TILECACHE=0 so every tile is built by this code). The switch is flipped in-process and the ring
    /// rebuilt. Every frame through PSXScreenshotTool.ShotAs (the film grade), W x H (default 3832 x 2054).
    ///   -executeMethod PSXRacing.EditorTools.BridgeFixShots.Run   (with graphics: no -nographics)
    ///   PSX_BSHOTS_PLACES = id~x~z~lookx~lookz[~fx~fy~fz[~ring]];...   the car at world (x, z) on the road whose line
    ///                       runs most along the look direction there, facing (lookx, lookz); f: a world point
    ///                       whose pixel is logged (the crop's centre: the opening the check found)
    ///   PSX_BSHOTS_HOURS = noon,night      PSX_BSHOTS_MODES = old,new
    /// Output: Screenshots/bridgefix/&lt;id&gt;_&lt;old|new&gt;_&lt;hour&gt;.png and bridgefix_log.txt (PIX lines: file, the
    /// focus point's pixel x y from the top-left).
    /// </summary>
    public static class BridgeFixShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static string logPath;
        static int W = 3832, H = 2054;
        static Camera cam; static Light sun; static GameObject player; static CarController car;
        static CityWorld world; static CityMap map; static ChaseCamera chase;

        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) ?? d;
        static void Flush() { try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { } }

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "bridgefix");
            Directory.CreateDirectory(dir);
            log = new StringBuilder("BRIDGEFIX SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "bridgefix_log.txt");
            int code = 0;
            bool on0 = CityMeshes.BridgeFixOn;
            try
            {
                H = int.Parse(Env("PSX_BSHOTS_H", "2054"), Ci); W = int.Parse(Env("PSX_BSHOTS_W", "3832"), Ci);
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                var hours = Env("PSX_BSHOTS_HOURS", "noon,night").Split(',');
                var modes = Env("PSX_BSHOTS_MODES", "old,new").Split(',');
                string places = Env("PSX_BSHOTS_PLACES", "");
                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 5) continue;
                    try { Place(f, hours, modes); }
                    catch (System.Exception ex) { code = 1; log.Append("PLACE " + f[0] + " FAILED " + ex + "\n"); Debug.LogException(ex); }
                    Flush();
                }
                log.Append(code == 0 ? "BRIDGEFIX SHOTS OK\n" : "BRIDGEFIX SHOTS: some places failed\n");
            }
            catch (System.Exception ex) { log.Append("BRIDGEFIX SHOTS FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.BridgeFixOn = on0;
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[BridgeFixShots]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Setup()
        {
            PSXScreenshotTool.HeightOverride = H;
            PSXScreenshotTool.AspectOverride = W / (float)H;
            TexturePrefs.Enhanced = true;
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            world = Object.FindAnyObjectByType<CityWorld>();
            map = CityMap.Get();
            if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
            typeof(CityWorld).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(world, null);
            sun = NightLookShots.FindSun();
            car = player.GetComponent<CarController>();
            var cl = player.GetComponentInChildren<CarLights>(true);
            if (cl != null && cl.car == null) cl.car = car;
            chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
            CarLights.OccAsync = false; CarLights.ToolOccSnap = true;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
            log.Append($"profile PC {PlatformProfile.PC} tile cache {CityTileCache.On} ({CityTileCache.Why}); {W} x {H}\n");
        }

        /// <summary>The switch, and the ring dropped and rebuilt (what the fix shapes is laid per tile build;
        /// the girder plans are decided once per map and are made afresh).</summary>
        static void SetMode(bool on)
        {
            CityMeshes.BridgeFixOn = on;
            CityMeshes.Bridge2Changed();
            world.DropAll();
        }

        static readonly HashSet<int> segs = new HashSet<int>();

        static void Place(string[] f, string[] hours, string[] modes)
        {
            string id = f[0];
            var at = new Vector2(float.Parse(f[1], Ci), float.Parse(f[2], Ci));
            var look = new Vector2(float.Parse(f[3], Ci), float.Parse(f[4], Ci));
            bool hasFocus = f.Length >= 8;
            int ring = f.Length >= 9 ? int.Parse(f[8], Ci) : 1;   // tiles round the car's (2: the game's own ring, for a bridge far ahead)
            Vector3 fp = hasFocus ? new Vector3(float.Parse(f[5], Ci), float.Parse(f[6], Ci), float.Parse(f[7], Ci)) : default;
            var u = (look - at).normalized;
            // the road under the car: the edge whose line passes nearest, most along the look direction
            segs.Clear();
            map.EdgeSegsInRect(at - Vector2.one * 30f, at + Vector2.one * 30f, segs);
            float bestScore = float.MaxValue; CityMap.Edge be = null; float bs = 0f;
            foreach (int packed in segs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float L2 = d.sqrMagnitude; if (L2 < 1e-6f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(at - a, d) / L2);
                float dist = Vector2.Distance(at, a + d * t);
                float along = Mathf.Abs(Vector2.Dot(d.normalized, u));
                if (dist > e.HalfMax + 2f || along < 0.6f) continue;
                float score = dist + (1f - along) * 20f;
                if (score < bestScore) { bestScore = score; be = e; bs = e.s[si] + Mathf.Sqrt(L2) * t; }
            }
            float y0 = be != null ? be.YAt(bs) : 0f;
            // the car drives ALONG its road (the way of the look), as the game's would
            if (be != null) { var tn = be.TangentAt(bs); if (Vector2.Dot(tn, u) < 0f) tn = -tn; u = tn; }
            var pos0 = new Vector3(at.x, y0, at.y);
            var fwd0 = new Vector3(u.x, 0f, u.y);
            var rot0 = Quaternion.LookRotation(fwd0);
            bool posed = false; (Vector3 eye, Quaternion r, float fov) pose0 = default;
            foreach (string mode in modes)
            {
                bool on = mode.Trim() == "new";
                SetMode(on);
                world.EnsureRing(pos0, ring);
                if (!posed)
                {
                    if (Physics.Raycast(pos0 + Vector3.up * 3f, Vector3.down, out var hit, 10f)) pos0 = hit.point;
                    pos0 += Vector3.up * 0.45f;
                    if (car != null) car.TeleportTo(pos0, rot0); else player.transform.SetPositionAndRotation(pos0, rot0);
                    pose0 = ChasePose(pos0, rot0, fwd0);
                    posed = true;
                }
                else if (car != null) car.TeleportTo(pos0, rot0); else player.transform.SetPositionAndRotation(pos0, rot0);
                log.Append(string.Format(Ci, "{0} {1}: on e{2} '{3}' s {4:0}; car ({5:0.0} {6:0.0} {7:0.0}); eye ({8:0.0} {9:0.0} {10:0.0}) fov {11:0.0}; BridgeFixOn {12}\n",
                    id, on ? "new" : "old", be != null ? be.index : -1, be != null ? be.name : "?", bs, pos0.x, pos0.y, pos0.z, pose0.eye.x, pose0.eye.y, pose0.eye.z, pose0.fov, CityMeshes.BridgeFixOn));
                foreach (var hName in hours)
                {
                    int hour = hName == "night" ? TimeOfDay.Night : hName == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                    SetHour(hour);
                    string file = id + "_" + (on ? "new" : "old") + "_" + hName;
                    Shot(file, pose0.eye, pose0.r, pose0.fov);
                    var px = hasFocus ? Pixel(pose0.eye, pose0.r, pose0.fov, fp) : new Vector2(-1f, -1f);
                    log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
                }
                Flush();
            }
        }

        static (Vector3 eye, Quaternion r, float fov) ChasePose(Vector3 pos, Quaternion rot, Vector3 t3)
        {
            try
            {
                System.Enum.TryParse("Chase", true, out ChaseCamera.View view);
                ChaseCamera.SteadyPose(view, W / (float)H, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                       ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out Vector3 cp, out Quaternion cr, out float vf, out _);
                return (cp, cr, vf);
            }
            catch (System.Exception ex)
            {
                log.Append("chase pose fallback: " + ex.Message + "\n");
                Vector3 eye0 = pos - t3 * 6.5f + Vector3.up * 2.3f;
                return (eye0, Quaternion.LookRotation(pos + Vector3.up * 0.8f + t3 * 12f - eye0), cam.fieldOfView);
            }
        }

        static void SetHour(int hour)
        {
            RaceHandoff.CalendarDay = 320;
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            TimeOfDay.Apply(hour, sun);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(TimeOfDay.At(hour).lightsOn);
        }

        static void Shot(string name, Vector3 eye, Quaternion r, float fov)
        {
            float f0 = cam.fieldOfView;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, r);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            StreetLights.Push(eye, r * Vector3.forward); CarLights.PushGlobals();
            StreetLights.Push(eye, r * Vector3.forward); CarLights.PushGlobals();
            PSXScreenshotTool.ShotAs(cam, "bridgefix/" + name, eye, r);
            cam.fieldOfView = f0;
        }

        static Vector2 Pixel(Vector3 eye, Quaternion r, float fov, Vector3 p)
        {
            float f0 = cam.fieldOfView;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, r);
            cam.aspect = W / (float)H;
            var sp = cam.WorldToViewportPoint(p);
            cam.fieldOfView = f0;
            cam.ResetAspect();
            int h = PSXScreenshotTool.HeightOverride, w = Mathf.RoundToInt(h * (W / (float)H)) & ~1;
            if (sp.z <= 0f || sp.x < 0.01f || sp.x > 0.99f || sp.y < 0.01f || sp.y > 0.99f) return new Vector2(-1f, -1f);
            return new Vector2(sp.x * w, (1f - sp.y) * h);
        }
    }
}

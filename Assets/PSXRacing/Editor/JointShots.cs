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
    /// ROUND D's PICTURES (12-08): joints along a carriageway and overlapping road pieces, OLD (PSX_CITY_JOINTFIX=0) |
    /// NEW (=1), by day and by night, from the CHASE view behind the player's car where the route sweep stood (the
    /// sweep's own x / z and heading: the same place the owner drove), plus a plan view straight down on the road
    /// ahead, in EDIT mode (Charlotte opened as the PC build has it: PSX_PROFILE=PC, PSX_HD=1, PSX_TILECACHE=0 so
    /// every tile is built by this code). The switch shapes the map at load, so ONE MODE PER EDITOR RUN. Both runs
    /// put the car and the camera at the same world point: the frames differ by the change, not by the camera.
    ///   -executeMethod PSXRacing.EditorTools.JointShots.Run   (with graphics: no -nographics)
    ///   PSX_JSHOTS_PLACES = id~x~z~toX~toZ[~planAhead];...   the car at x, z looking toward toX, toZ
    ///   PSX_JSHOTS_HOURS = noon,night       PSX_JSHOTS_MODE = old | new (the file name's tag)
    /// Output: Screenshots/jointshots/&lt;id&gt;_&lt;mode&gt;_&lt;noon|night|plan&gt;.png and jointshots_&lt;mode&gt;_log.txt.
    /// </summary>
    public static class JointShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static string logPath;
        static int W = 3832, H = 2054;
        static Camera cam; static Light sun; static GameObject player; static CarController car;
        static CityWorld world; static CityMap map; static ChaseCamera chase;

        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Flush() { try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { } }

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "jointshots");
            Directory.CreateDirectory(dir);
            string mode = Env("PSX_JSHOTS_MODE", LineModel.JointFixOn ? "new" : "old");
            log = new StringBuilder("JOINT SHOTS " + mode + " " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "jointshots_" + mode + "_log.txt");
            int code = 0;
            try
            {
                H = int.Parse(Env("PSX_JSHOTS_H", "2054"), Ci); W = int.Parse(Env("PSX_JSHOTS_W", "3832"), Ci);
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                log.Append("JOINTS: PSX_CITY_JOINTFIX " + (LineModel.JointFixOn ? "on" : "off") + "; " + LineModel.JointFixReport() + "\n");
                var hours = Env("PSX_JSHOTS_HOURS", "noon,night").Split(',');
                string places = Env("PSX_JSHOTS_PLACES", "u01750~-985.4~4500.6~-1003~4457");
                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 5) continue;
                    try { Place(f, hours, mode); }
                    catch (System.Exception ex) { code = 1; log.Append("PLACE " + f[0] + " FAILED " + ex + "\n"); Debug.LogException(ex); }
                    Flush();
                }
                log.Append(code == 0 ? "JOINT SHOTS OK\n" : "JOINT SHOTS: some places failed\n");
            }
            catch (System.Exception ex) { log.Append("JOINT SHOTS FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[JointShots]\n" + log);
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

        static void Place(string[] f, string[] hours, string mode)
        {
            string id = f[0];
            float x = float.Parse(f[1], Ci), z = float.Parse(f[2], Ci), tx = float.Parse(f[3], Ci), tz = float.Parse(f[4], Ci);
            float planAhead = f.Length > 5 ? float.Parse(f[5], Ci) : 60f;
            var uu = new Vector2(tx - x, tz - z);
            if (uu.sqrMagnitude < 1e-4f) uu = Vector2.up;
            uu.Normalize();
            // the road's height here: the nearest edge's own, then the drawn surface under it
            float y0 = 0f; float bestD = float.MaxValue;
            var here = new Vector2(x, z);
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.pts == null) continue;
                var a = e.pts[0]; var b = e.pts[e.pts.Length - 1];
                if (Mathf.Min(a.x, b.x) - e.length > x || Mathf.Max(a.x, b.x) + e.length < x || Mathf.Min(a.y, b.y) - e.length > z || Mathf.Max(a.y, b.y) + e.length < z) continue;
                for (float s = 0f; ; s += 2f)
                {
                    float ss = Mathf.Min(s, e.length);
                    float d = (e.PointAt(ss) - here).sqrMagnitude;
                    if (d < bestD) { bestD = d; y0 = e.YAt(ss); }
                    if (s >= e.length) break;
                }
            }
            var p = new Vector3(x, y0, z);
            world.EnsureRing(p, 1);
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 12f)) p = hit.point;
            p += Vector3.up * 0.45f;
            var fwd0 = new Vector3(uu.x, 0f, uu.y).normalized;
            var rot0 = Quaternion.LookRotation(fwd0);
            if (car != null) car.TeleportTo(p, rot0); else player.transform.SetPositionAndRotation(p, rot0);
            var pose = ChasePose(p, rot0, fwd0);
            log.Append(string.Format(Ci, "{0} {1}: car at ({2:0.0},{3:0.0},{4:0.0}) heading ({5:0.00},{6:0.00})\n", id, mode, p.x, p.y, p.z, uu.x, uu.y));
            foreach (var hName in hours)
            {
                int hour = hName == "night" ? TimeOfDay.Night : hName == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                SetHour(hour);
                Shot(id + "_" + mode + "_" + hName, pose.eye, pose.r, pose.fov);
            }
            // the plan: straight down from 90 m over the road ahead, travel running up the frame (noon)
            {
                SetHour(TimeOfDay.Noon);
                var c = new Vector3(x + uu.x * planAhead, y0, z + uu.y * planAhead);
                world.EnsureRing(c, 1);
                Shot(id + "_" + mode + "_plan", c + Vector3.up * 90f, Quaternion.LookRotation(Vector3.down, fwd0), 60f);
            }
            Flush();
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
            PSXScreenshotTool.ShotAs(cam, "jointshots/" + name, eye, r);
            cam.fieldOfView = f0;
        }
    }
}

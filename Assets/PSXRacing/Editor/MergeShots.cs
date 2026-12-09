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
    /// ROUND A's PICTURES (12-08): merges and splits of one-way roads, OLD (PSX_CITY_MERGEFIX=0) | NEW (=1), by day and
    /// by night, from the CHASE view behind the player's car, plus a plan view straight down on the node, in EDIT mode
    /// (Charlotte opened as the PC build has it: run with PSX_PROFILE=PC, PSX_HD=1, PSX_TILECACHE=0 so every tile is
    /// built by this code). The switch shapes the line model, which only a trims solve builds, so ONE MODE PER EDITOR
    /// RUN: run it twice. The car and the camera stand at the SAME world point and heading in both modes (given in the
    /// place, taken from the route sweep's own places or from a road's line before the merge), so the frames differ by
    /// the change alone.
    ///   -executeMethod PSXRacing.EditorTools.MergeShots.Run   (with graphics: no -nographics)
    ///   PSX_MSHOTS_PLACES = id~x~z~yawDeg~focusX~focusZ[~planHeight];...   the car at world x, z heading yaw (0 = +z,
    ///                       90 = +x); the focus is the point the crops are cut round (the node) and the plan's centre
    ///   PSX_MSHOTS_HOURS = noon,night
    /// Output: Screenshots/mergeshots/&lt;id&gt;_&lt;old|new&gt;_&lt;noon|night|plan&gt;.png and mergeshots_&lt;mode&gt;_log.txt
    /// (PIX lines: file, the focus pixel x y from the top-left, for the crops).
    /// </summary>
    public static class MergeShots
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
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "mergeshots");
            Directory.CreateDirectory(dir);
            string mode = MergeFix.On ? "new" : "old";
            { string mo = System.Environment.GetEnvironmentVariable("PSX_MSHOTS_MODE"); if (mo == "old" || mo == "new") mode = mo; }   // (12-09) an A/B of two settings with the switch on
            log = new StringBuilder("MERGE SHOTS " + mode + " " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "mergeshots_" + mode + "_log.txt");
            int code = 0;
            try
            {
                H = int.Parse(Env("PSX_MSHOTS_H", "2054"), Ci); W = int.Parse(Env("PSX_MSHOTS_W", "3832"), Ci);
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                log.Append("MERGES: " + LineModel.MergeReport() + "\n");
                var hours = Env("PSX_MSHOTS_HOURS", "noon,night").Split(',');
                foreach (var spec in Env("PSX_MSHOTS_PLACES", "").Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 6) continue;
                    try { Place(f, hours, mode); }
                    catch (System.Exception ex) { code = 1; log.Append("PLACE " + f[0] + " FAILED " + ex + "\n"); Debug.LogException(ex); }
                    Flush();
                }
                log.Append(code == 0 ? "MERGE SHOTS OK\n" : "MERGE SHOTS: some places failed\n");
            }
            catch (System.Exception ex) { log.Append("MERGE SHOTS FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[MergeShots]\n" + log);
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
            log.Append($"profile PC {PlatformProfile.PC} tile cache {CityTileCache.On} ({CityTileCache.Why}); {W} x {H}; PSX_CITY_MERGEFIX {(MergeFix.On ? 1 : 0)}; PSX_CITY_JTHRU {(JunctionFix.ThruOn ? 1 : 0)}\n");
        }

        static Vector3 Ground(float x, float z, float yGuess)
        {
            var p = new Vector3(x, yGuess, z);
            world.EnsureRing(p, 1);
            // from 3 m over the road's own height there (never from over a deck that crosses above)
            if (Physics.Raycast(new Vector3(x, yGuess + 3f, z), Vector3.down, out var hit, 12f)) p = hit.point;
            return p;
        }

        static void Place(string[] f, string[] hours, string mode)
        {
            string id = f[0];
            float x = float.Parse(f[1], Ci), z = float.Parse(f[2], Ci), yaw = float.Parse(f[3], Ci), fx = float.Parse(f[4], Ci), fz = float.Parse(f[5], Ci);
            float planH = f.Length > 6 ? float.Parse(f[6], Ci) : 90f;
            // the road's height at the car: the nearest edge's own
            float yG = 0f; { float bd = float.MaxValue; foreach (var e in map.edges) { if ((e.pts[0] - new Vector2(x, z)).sqrMagnitude > 400f * 400f) continue; for (float s = 0f; s <= e.length; s += 4f) { float d = (e.PointAt(s) - new Vector2(x, z)).sqrMagnitude; if (d < bd) { bd = d; yG = e.YAt(s); } } } }
            var rot0 = Quaternion.Euler(0f, yaw, 0f);
            var fwd0 = rot0 * Vector3.forward;
            var pos = Ground(x, z, yG) + Vector3.up * 0.45f;
            if (car != null) car.TeleportTo(pos, rot0); else player.transform.SetPositionAndRotation(pos, rot0);
            var pose = ChasePose(pos, rot0, fwd0);
            float yF = yG; { float bd = float.MaxValue; foreach (var e in map.edges) { if ((e.pts[0] - new Vector2(fx, fz)).sqrMagnitude > 400f * 400f) continue; for (float s = 0f; s <= e.length; s += 4f) { float d = (e.PointAt(s) - new Vector2(fx, fz)).sqrMagnitude; if (d < bd) { bd = d; yF = e.YAt(s); } } } }
            var fp = Ground(fx, fz, yF);
            world.EnsureRing(pos, 1);
            log.Append(string.Format(Ci, "{0} {1}: car at ({2:0.0},{3:0.0},{4:0.0}) yaw {5:0.0}; focus ({6:0.0},{7:0.0},{8:0.0}), {9:0} m ahead\n", id, mode, pos.x, pos.y, pos.z, yaw, fp.x, fp.y, fp.z, Vector3.Distance(pos, fp)));
            foreach (var hName in hours)
            {
                int hour = hName == "night" ? TimeOfDay.Night : hName == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                SetHour(hour);
                string file = id + "_" + mode + "_" + hName;
                Shot(file, pose.eye, pose.r, pose.fov);
                var px = Pixel(pose.eye, pose.r, pose.fov, fp);
                log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
            }
            // the plan: straight down over the focus, the car's heading up the frame (noon)
            if (planH > 1f)
            {
                SetHour(TimeOfDay.Noon);
                var eyeP = new Vector3(fp.x, fp.y + planH, fp.z);
                var rP = Quaternion.LookRotation(Vector3.down, fwd0);
                string file = id + "_" + mode + "_plan";
                Shot(file, eyeP, rP, 60f);
                var px = Pixel(eyeP, rP, 60f, fp);
                log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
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
            PSXScreenshotTool.ShotAs(cam, "mergeshots/" + name, eye, r);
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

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
    /// ROUND J2's PICTURES (12-07): the lines across the junction box, OLD (PSX_CITY_JTHRU=0) | NEW (=1), by day and
    /// by night, from the CHASE view behind the player's car on the approach, plus a plan view straight down on the
    /// junction, in EDIT mode (Charlotte opened as the PC build has it: run with PSX_PROFILE=PC, PSX_HD=1,
    /// PSX_TILECACHE=0 so every tile is built by this code). The switch shapes the line model's eases, which only a
    /// trims solve builds, so ONE MODE PER EDITOR RUN (the mode is the process's switch): run it twice. Both runs put
    /// the camera where the OLD lanes put it (the NEW run takes the through shift off the car's lateral for the
    /// camera) and the car in its lane as that mode draws it: the frames differ by the change, not by the camera.
    ///   -executeMethod PSXRacing.EditorTools.ThroughShots.Run   (with graphics: no -nographics)
    ///   PSX_TSHOTS_PLACES = id~node~edge[~back];...   the car on edge's approach INTO node, back metres (default 30)
    ///                       before the mouth, in the lane beside the centre line
    ///   PSX_TSHOTS_HOURS = noon,night
    /// Output: Screenshots/throughshots/&lt;id&gt;_&lt;old|new&gt;_&lt;noon|night|plan&gt;.png and throughshots_&lt;mode&gt;_log.txt
    /// (PIX lines: file, the far mouth's centre line pixel x y from the top-left, for the crops).
    /// </summary>
    public static class ThroughShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static string logPath;
        static int W = 3832, H = 2054;
        static Camera cam; static Light sun; static GameObject player; static CarController car;
        static CityWorld world; static CityMap map; static ChaseCamera chase; static CityMeshes.Trims trims;

        static string Env(string k, string d) => System.Environment.GetEnvironmentVariable(k) ?? d;
        static void Flush() { try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { } }

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "throughshots");
            Directory.CreateDirectory(dir);
            string mode = JunctionFix.ThruOn ? "new" : "old";
            log = new StringBuilder("THROUGH SHOTS " + mode + " " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "throughshots_" + mode + "_log.txt");
            int code = 0;
            try
            {
                H = int.Parse(Env("PSX_TSHOTS_H", "2054"), Ci); W = int.Parse(Env("PSX_TSHOTS_W", "3832"), Ci);
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                log.Append("THROUGH: " + LineModel.ThruReport() + "\n");
                var hours = Env("PSX_TSHOTS_HOURS", "noon,night").Split(',');
                string places = Env("PSX_TSHOTS_PLACES", "e7brevard~1529~892");
                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 3) continue;
                    try { Place(f, hours, mode); }
                    catch (System.Exception ex) { code = 1; log.Append("PLACE " + f[0] + " FAILED " + ex + "\n"); Debug.LogException(ex); }
                    Flush();
                }
                log.Append(code == 0 ? "THROUGH SHOTS OK\n" : "THROUGH SHOTS: some places failed\n");
            }
            catch (System.Exception ex) { log.Append("THROUGH SHOTS FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[ThroughShots]\n" + log);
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
            trims = world.NodeTrims ?? CityWorld.TrimsFor(map);
            log.Append($"profile PC {PlatformProfile.PC} tile cache {CityTileCache.On} ({CityTileCache.Why}); {W} x {H}; PSX_CITY_JTHRU {(JunctionFix.ThruOn ? 1 : 0)}\n");
        }

        /// <summary>The centre yellow's middle at s, travel-right metres (atB: travelled a -> b), NaN: none.</summary>
        static float YellowAt(CityMap.Edge e, float s, bool atB, List<LineModel.LineAt> tmp)
        {
            LineModel.LinesAt(e, s, tmp);
            var lay = LineModel.LayoutOf(e);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var l in tmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                byte kd = lay.kind[l.k];
                if (kd != LineModel.KYellow && kd != LineModel.KYellowDash) continue;
                float x = atB ? -l.lat : l.lat;
                lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
            }
            return lo <= hi ? 0.5f * (lo + hi) : float.NaN;
        }

        static void Place(string[] f, string[] hours, string mode)
        {
            string id = f[0];
            int node = int.Parse(f[1], Ci), edge = int.Parse(f[2], Ci);
            float back = f.Length > 3 ? float.Parse(f[3], Ci) : 30f;
            var e = map.edges[edge];
            bool atB = e.b == node;
            if (!atB && e.a != node) { log.Append(id + ": e" + edge + " does not end at n" + node + "\n"); return; }
            var tmp = new List<LineModel.LineAt>(16);
            float trim = trims.TrimAt(e, node);
            float sMouth = atB ? e.length - trim : trim;
            float s = Mathf.Clamp(atB ? sMouth - back : sMouth + back, 0.5f, e.length - 0.5f);
            var tan = e.TangentAt(s); var uu = atB ? tan : -tan;
            var right = new Vector2(uu.y, -uu.x);
            // the lane beside the centre line, as this mode draws it; the camera from the OLD lane (less the shift)
            float y = YellowAt(e, s, atB, tmp);
            float latNew = float.IsNaN(y) ? (e.oneway ? 0f : 2.5f) : y + 0.5f * RoadProfiles.LaneM;
            float shT = (atB ? -1f : 1f) * LineModel.ThruShiftAt(e, s);          // the through shift, travel-right
            float latOld = latNew - shT;
            Vector3 PosAt(float lat)
            {
                var p2 = e.PointAt(s) + right * lat;
                var p = new Vector3(p2.x, e.YAt(s), p2.y);
                world.EnsureRing(p, 1);
                if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 10f)) p = hit.point;
                return p + Vector3.up * 0.45f;
            }
            var fwd0 = new Vector3(uu.x, 0f, uu.y).normalized;
            var rot0 = Quaternion.LookRotation(fwd0);
            var posOld = PosAt(latOld);
            if (car != null) car.TeleportTo(posOld, rot0); else player.transform.SetPositionAndRotation(posOld, rot0);
            var pose = ChasePose(posOld, rot0, fwd0);
            var pos = PosAt(latNew);
            if (car != null) car.TeleportTo(pos, rot0); else player.transform.SetPositionAndRotation(pos, rot0);
            // the focus: the far arm's mouth centre line (the arm most straight on), else the node
            Vector3 fp = new Vector3(map.nodes[node].x, map.nodeY[node], map.nodes[node].y);
            CityMap.Edge far = null; float best = -0.94f; float sFar = 0f;
            foreach (int ei in map.nodeEdges[node])
            {
                var o = map.edges[ei];
                if (o == e || o.a == o.b) continue;
                bool oa = o.a == node;
                float so = oa ? trims.TrimAt(o, node) : o.length - trims.TrimAt(o, node);
                var to = o.TangentAt(so); var od = oa ? to : -to;      // out of the node
                float d = Vector2.Dot(-uu, od);
                if (d < best) { best = d; far = o; sFar = so; }
            }
            string farNote = "";
            if (far != null)
            {
                bool fAtB = far.a == node;     // travelled a -> b away from the node
                float yf = YellowAt(far, sFar, fAtB, tmp);
                var tf = far.TangentAt(sFar); var uf = fAtB ? tf : -tf;
                var rf = new Vector2(uf.y, -uf.x);
                var q = far.PointAt(sFar) + rf * (float.IsNaN(yf) ? 0f : yf);
                fp = new Vector3(q.x, far.YAt(sFar), q.y);
                float yn = YellowAt(e, sMouth, atB, tmp);
                farNote = string.Format(Ci, "; near yellow at its mouth {0:0.00} m, far e{1} yellow at its mouth {2:0.00} m (travel-right)", yn, far.index, yf);
            }
            log.Append(string.Format(Ci, "{0} {1}: e{2} '{3}' -> n{4}, car lane {5:0.00} m (OLD lane {6:0.00}), through shift at the car {7:+0.00;-0.00} m{8}\n",
                id, mode, edge, e.name, node, latNew, latOld, shT, farNote));
            foreach (var hName in hours)
            {
                int hour = hName == "night" ? TimeOfDay.Night : hName == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                SetHour(hour);
                string file = id + "_" + mode + "_" + hName;
                Shot(file, pose.eye, pose.r, pose.fov);
                var px = Pixel(pose.eye, pose.r, pose.fov, fp);
                log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
            }
            // the plan: straight down from 70 m over the node, the approach running up the frame (noon)
            {
                SetHour(TimeOfDay.Noon);
                var nd = map.nodes[node];
                var eyeP = new Vector3(nd.x, map.nodeY[node] + 70f, nd.y);
                var rP = Quaternion.LookRotation(Vector3.down, fwd0);
                world.EnsureRing(new Vector3(nd.x, map.nodeY[node], nd.y), 1);
                string file = id + "_" + mode + "_plan";
                Shot(file, eyeP, rP, 60f);
                var px = Pixel(eyeP, rP, 60f, fp);
                log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
                NodeRenderers(id, node);
            }
            Flush();
        }

        /// <summary>(review D14) what is drawn over the node: every mesh renderer whose bounds cover the node in plan
        /// within 3 m below to 6 m above it, with its materials' shaders - the black polygon of the plan views.</summary>
        static void NodeRenderers(string id, int node)
        {
            var p = new Vector3(map.nodes[node].x, map.nodeY[node], map.nodes[node].y);
            int k = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z || b.max.y < p.y - 3f || b.min.y > p.y + 6f) continue;
                if (k++ >= 40) break;
                var sb = new StringBuilder();
                foreach (var m in r.sharedMaterials) sb.Append(m == null ? "null" : m.name + "/" + (m.shader != null ? m.shader.name : "?")).Append(' ');
                log.Append(string.Format(Ci, "D14 {0} n{1}: {2} '{3}' y {4:0.00}..{5:0.00} layer {6} queue? mats {7}\n", id, node, r.GetType().Name, r.gameObject.name, b.min.y, b.max.y, r.gameObject.layer, sb));
            }
            if (Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 80f))
                log.Append(string.Format(Ci, "D14 {0} n{1}: raycast down hits '{2}' at y {3:0.00} (node y {4:0.00})\n", id, node, hit.collider.gameObject.name, hit.point.y, p.y));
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
            PSXScreenshotTool.ShotAs(cam, "throughshots/" + name, eye, r);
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

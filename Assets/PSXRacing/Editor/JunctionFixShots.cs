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
    /// ROUND J's PICTURES (12-07): the owner's probable spots and the check's worst cases, OLD (PSX_CITY_JFIX off)
    /// | NEW (on), by day and by night, from the CHASE view behind the player's car on the approach, in EDIT mode
    /// (Charlotte opened as the PC build has it: run with PSX_PROFILE=PC, PSX_HD=1, PSX_TILECACHE=0 so every tile
    /// is built by this code). The switch is flipped in-process: <see cref="JunctionFix.On"/>, the trims solved
    /// afresh (the signals' approaches and the marks are keyed by them), the ring rebuilt, the halo material's cut
    /// set. Every frame through PSXScreenshotTool.ShotAs (the film grade), W x H (default 3832 x 2054).
    ///   -executeMethod PSXRacing.EditorTools.JunctionFixShots.Run   (with graphics: no -nographics)
    ///   PSX_JSHOTS_PLACES = id~node~edge~focus[~back];...   the car on edge's approach INTO node, back metres
    ///                       (default 26) before its stop line; focus: bar (the bar's left end), centre (the
    ///                       junction's centre), e&lt;index&gt; (that edge's middle: a split junction's inner road)
    ///   PSX_JSHOTS_HOURS = noon,night
    /// Output: Screenshots/junctionfix/&lt;id&gt;_&lt;old|new&gt;_&lt;hour&gt;.png and junctionfix_log.txt (PIX lines: file, the
    /// focus point's pixel x y from the top-left, for the crops).
    /// </summary>
    public static class JunctionFixShots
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
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "junctionfix");
            Directory.CreateDirectory(dir);
            log = new StringBuilder("JUNCTIONFIX SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "junctionfix_log.txt");
            int code = 0;
            bool on0 = JunctionFix.On;
            try
            {
                H = int.Parse(Env("PSX_JSHOTS_H", "2054"), Ci); W = int.Parse(Env("PSX_JSHOTS_W", "3832"), Ci);
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out cam, out player)) throw new System.Exception("Charlotte did not open");
                Setup();
                var hours = Env("PSX_JSHOTS_HOURS", "noon,night").Split(',');
                string places = Env("PSX_JSHOTS_PLACES", "e7brevard~1529~892~bar");
                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 4) continue;
                    try { Place(f, hours); }
                    catch (System.Exception ex) { code = 1; log.Append("PLACE " + f[0] + " FAILED " + ex + "\n"); Debug.LogException(ex); }
                    Flush();
                }
                log.Append(code == 0 ? "JUNCTIONFIX SHOTS OK\n" : "JUNCTIONFIX SHOTS: some places failed\n");
            }
            catch (System.Exception ex) { log.Append("JUNCTIONFIX SHOTS FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                JunctionFix.On = on0;
                PSXScreenshotTool.HeightOverride = 0; PSXScreenshotTool.AspectOverride = 0f;
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[JunctionFixShots]\n" + log);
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

        /// <summary>The switch, and what it shapes made afresh ON THE SAME TRIMS (the world's: a second
        /// ComputeTrims in one editor is not the first - the marks of call 2 and call 3 differ - so the A/B would
        /// compare two trims, not the switch): the signals' junctions (BARS: their approaches), the marks (STRIPS:
        /// their arrows; EnsureStrips follows the switch itself), the halos' cut, the ring dropped and rebuilt.</summary>
        static void SetMode(bool on)
        {
            JunctionFix.On = on;
            if (trims == null) trims = world.NodeTrims ?? CityWorld.TrimsFor(map);
            typeof(CitySignals).GetField("junctions", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
            typeof(CityMeshes).GetField("marksMap", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
            CitySignals.HaloMaterial(); CitySignals.ApplyHaloCut();
            world.DropAll();
        }

        static void Place(string[] f, string[] hours)
        {
            string id = f[0];
            int node = int.Parse(f[1], Ci), edge = int.Parse(f[2], Ci);
            string focus = f[3];
            float back = f.Length > 4 ? float.Parse(f[4], Ci) : 26f;
            // the car and the camera stand where the OLD mode puts them, in both modes (NEW moves a bar's end, and
            // the lanes' middle with it: a car placed by each mode's own approach drew two different frames)
            bool posed = false; Vector3 pos0 = default; Quaternion rot0 = Quaternion.identity; (Vector3 eye, Quaternion r, float fov) pose0 = default;
            int stripEdge = -1;
            foreach (bool on in new[] { false, true })
            {
                SetMode(on);
                if (focus == "strip" || (node < 0 && edge >= 0))
                {
                    // a split junction's inner road (edge): viewed from its junction's approach most along it
                    var se = map.edges[edge];
                    var sd = (map.nodes[se.b] - map.nodes[se.a]).normalized; float vb = 0.3f; int vn = -1, ve = -1;
                    foreach (var j in CitySignals.All(map, trims))
                        foreach (var q in j.approaches)
                        {
                            if (q.node != se.a && q.node != se.b) continue;
                            float al = Vector2.Dot(q.u, q.node == se.a ? sd : -sd);
                            if (al > vb) { vb = al; vn = q.node; ve = q.edge; }
                        }
                    if (vn < 0) { log.Append(id + ": no approach along e" + edge + "\n"); return; }
                    stripEdge = edge; focus = "e" + edge; node = vn; edge = ve;
                }
                string mode = on ? "new" : "old";
                // the approach as this mode solves it
                CitySignals.Approach a = default; bool found = false; Vector2 centre = map.nodes[node];
                foreach (var j in CitySignals.All(map, trims))
                    foreach (var q in j.approaches)
                        if (q.edge == edge && q.node == node) { a = q; found = true; centre = j.centre; }
                var e = map.edges[edge];
                bool atB = e.b == node;
                float sStop, mid;
                Vector2 u;
                if (found) { sStop = a.sStop; mid = 0.5f * (a.inL + a.inR); u = a.u; }
                else
                {
                    float trim = trims.TrimAt(e, node);
                    sStop = atB ? e.length - trim - 1.2f : trim + 1.2f;
                    var tn = e.TangentAt(sStop); u = atB ? tn : -tn;
                    mid = e.oneway ? 0f : 2.5f;
                }
                if (!posed)
                {
                    float s = Mathf.Clamp(atB ? sStop - back : sStop + back, 0.5f, e.length - 0.5f);
                    var tan = e.TangentAt(s); var uu = atB ? tan : -tan;
                    var right = new Vector2(uu.y, -uu.x);
                    var p2 = e.PointAt(s) + right * Mathf.Clamp(mid, -6f, 8f);
                    pos0 = new Vector3(p2.x, e.YAt(s), p2.y);
                    world.EnsureRing(pos0, 1);
                    if (Physics.Raycast(pos0 + Vector3.up * 3f, Vector3.down, out var hit, 10f)) pos0 = hit.point;
                    pos0 += Vector3.up * 0.45f;
                    var fwd0 = new Vector3(uu.x, 0f, uu.y).normalized;
                    rot0 = Quaternion.LookRotation(fwd0);
                    if (car != null) car.TeleportTo(pos0, rot0); else player.transform.SetPositionAndRotation(pos0, rot0);
                    pose0 = ChasePose(pos0, rot0, fwd0);
                    posed = true;
                }
                else
                {
                    world.EnsureRing(pos0, 1);
                    if (car != null) car.TeleportTo(pos0, rot0); else player.transform.SetPositionAndRotation(pos0, rot0);
                }
                var pos = pos0; var pose = pose0;
                // the focus point
                Vector3 fp;
                if (focus == "bar" && found) { var b = a.at + a.Right * a.inL; fp = new Vector3(b.x, a.roadY, b.y); }
                else if (focus.StartsWith("e") && int.TryParse(focus.Substring(1), NumberStyles.Integer, Ci, out int fe) && fe >= 0 && fe < map.edges.Length)
                { var fm = map.edges[fe]; var q = fm.PointAt(fm.length * 0.5f); fp = new Vector3(q.x, fm.YAt(fm.length * 0.5f), q.y); }
                else fp = new Vector3(centre.x, map.nodeY[node], centre.y);
                log.Append(string.Format(Ci, "{0} {1}: e{2} '{3}' -> n{4}, approach {5}, bar {6:0.00}..{7:0.00} m, car ({8:0.0} {9:0.0}), focus {10} ({11:0.0} {12:0.0}){13}\n",
                    id, mode, edge, e.name, node, found ? "found" : "NOT a signal/stop approach", found ? a.inL : 0f, found ? a.inR : 0f, pos.x, pos.z, focus, fp.x, fp.z,
                    stripEdge >= 0 ? $"; strip e{stripEdge}: split strip {CityMeshes.IsSplitStrip(stripEdge)}, drawn as a junction link {CityMeshes.IsJcl(map.edges[stripEdge])}, strips {CityMeshes.StripCount}" : ""));
                foreach (var hName in hours)
                {
                    int hour = hName == "night" ? TimeOfDay.Night : hName == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                    SetHour(hour);
                    string file = id + "_" + mode + "_" + hName;
                    Shot(file, pose.eye, pose.r, pose.fov);
                    var px = Pixel(pose.eye, pose.r, pose.fov, fp);
                    log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, px.x, px.y));
                }
                // a split junction's inner road: also straight down from 55 m, the road running up the frame (noon)
                if (stripEdge >= 0)
                {
                    SetHour(TimeOfDay.Noon);
                    var se = map.edges[stripEdge];
                    var sm = se.PointAt(se.length * 0.5f); var st = se.TangentAt(se.length * 0.5f);
                    var eyeP = new Vector3(sm.x, se.YAt(se.length * 0.5f) + 55f, sm.y);
                    var rP = Quaternion.LookRotation(Vector3.down, new Vector3(st.x, 0f, st.y));
                    string file = id + "_" + mode + "_plan";
                    Shot(file, eyeP, rP, 60f);
                    log.Append(string.Format(Ci, "PIX\t{0}.png\t{1:0}\t{2:0}\n", file, W * 0.5f, H * 0.5f));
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
            PSXScreenshotTool.ShotAs(cam, "junctionfix/" + name, eye, r);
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

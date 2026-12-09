using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND L2's PICTURES (city faults 12-07): per lot, ONE FRAME FROM THE STREET LANE LOOKING AT ITS DRIVEWAY and
    /// ONE FROM INSIDE THE LOT HEADING OUT, noon and night, the game's chase view at 3832 x 2054 (round L's renderer,
    /// LsRender). The poses come from the lot's way in as the NEW side has it (the entrance whose way first meets
    /// the lot), else from the street nearest it; the car stands on the lot's or the street's own surface (the
    /// highest hit within 1 m of the lowest: never on a roof, round L's "lotin" frames stood the car on one).
    /// NEW runs first and writes its poses (PSX_LSHOT_POSES_OUT); OLD reads them (PSX_LSHOT_SPOTS_FILE) so both
    /// sides stand in the same place.
    ///   PSX_LSHOT_SPOTS: "label;lot2;li" (both frames: label_st, label_in) or round L's "label;at;x,z,yaw".
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.RunLotsShots2
    /// </summary>
    public static partial class CitySanity
    {
        public static void RunLotsShots2()
        {
            var I = CultureInfo.InvariantCulture;
            string tag = System.Environment.GetEnvironmentVariable("PSX_LSHOT_TAG") ?? "shot";
            string dir = System.Environment.GetEnvironmentVariable("PSX_LSHOT_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "citylots2");
            Directory.CreateDirectory(dir);
            string hoursEnv = System.Environment.GetEnvironmentVariable("PSX_LSHOT_HOURS");
            var hours = (string.IsNullOrEmpty(hoursEnv) ? "noon,night" : hoursEnv).Split(',');
            var log = new StringBuilder($"ROUND L2 SHOTS {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; LotFixOn {CityMeshes.LotFixOn}, GroundFixOn {CityMeshes.GroundFixOn}; tile cache {(CityTileCache.On ? "ON" : "off")}\n");
            var poses = new StringBuilder();
            int code = 0, shots = 0;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                log.Append(CityMeshes.LotEntStats.Line()).Append('\n');
                var sun = NightLookShots.FindSun();
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                var car = player.GetComponent<CarController>();
                string spots = System.Environment.GetEnvironmentVariable("PSX_LSHOT_SPOTS");
                string spotsFile = System.Environment.GetEnvironmentVariable("PSX_LSHOT_SPOTS_FILE");
                if (!string.IsNullOrEmpty(spotsFile) && File.Exists(spotsFile)) spots = File.ReadAllText(spotsFile).Trim();
                if (string.IsNullOrEmpty(spots)) throw new System.Exception("PSX_LSHOT_SPOTS not set");
                var specs = new List<(string label, Vector2 at, Vector2 fwd, Vector2 target)>();
                foreach (var spec in spots.Split('|'))
                {
                    var f = spec.Split(';');
                    if (f.Length < 3) continue;
                    if (f[1] == "lot2")
                    {
                        int li = int.Parse(f[2], I);
                        if (!Ls2Poses(map, li, out var st, out var sf, out var stt, out var inn, out var inf, out var intt, out string how)) { log.Append($"{f[0]}: lot {li} - no pose ({how})\n"); continue; }
                        log.Append($"{f[0]}: lot {li} - {how}\n");
                        specs.Add((f[0] + "_st", st, sf, stt));
                        specs.Add((f[0] + "_in", inn, inf, intt));
                    }
                    else if (f[1] == "at")
                    {
                        var c = f[2].Split(',');
                        var at = new Vector2(float.Parse(c[0], I), float.Parse(c[1], I));
                        float yaw = float.Parse(c[2], I) * Mathf.Deg2Rad;
                        var fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
                        var target = c.Length > 4 ? new Vector2(float.Parse(c[3], I), float.Parse(c[4], I)) : at + fwd * 12f;
                        specs.Add((f[0], at, fwd, target));
                    }
                }
                foreach (var sp in specs)
                {
                    float yawDeg = Mathf.Atan2(sp.fwd.x, sp.fwd.y) * Mathf.Rad2Deg;
                    poses.Append(poses.Length > 0 ? "|" : "").Append(string.Format(I, "{0};at;{1:0.00},{2:0.00},{3:0.00},{4:0.00},{5:0.00}", sp.label, sp.at.x, sp.at.y, yawDeg, sp.target.x, sp.target.y));
                    world.DropAll();
                    world.EnsureRing(new Vector3(sp.at.x, 0f, sp.at.y), 1);
                    Physics.SyncTransforms();
                    float y = Ls2GroundY(sp.at, 0f);
                    float ty = Ls2GroundY(sp.target, y);
                    var pos = new Vector3(sp.at.x, y + 0.45f, sp.at.y);
                    var crot = Quaternion.LookRotation(new Vector3(sp.fwd.x, 0f, sp.fwd.y));
                    if (car != null) car.TeleportTo(pos, crot); else player.transform.SetPositionAndRotation(pos, crot);
                    Physics.SyncTransforms();
                    Vector3 eye; Quaternion rot; float vfov, shift;
                    try
                    {
                        var chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
                        ChaseCamera.SteadyPose(ChaseCamera.View.Chase, LsAspect, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                               ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out eye, out rot, out vfov, out shift);
                    }
                    catch (System.Exception ex)
                    {
                        log.Append("  chase pose fallback: " + ex.Message + "\n");
                        var f3 = new Vector3(sp.fwd.x, 0f, sp.fwd.y);
                        eye = pos - f3 * 6.5f + Vector3.up * 2.3f; rot = Quaternion.LookRotation(pos + Vector3.up * 0.8f + f3 * 12f - eye); vfov = 58f; shift = 0f;
                    }
                    foreach (var h in hours)
                    {
                        int hour = h == "night" ? TimeOfDay.Night : h == "dusk" ? TimeOfDay.Dusk : TimeOfDay.Noon;
                        RaceHandoff.CalendarDay = 290;
                        RaceHandoff.WeatherOverride = -1;
                        Seasons.Forced = null; Seasons.Invalidate();
                        var w = Seasons.Now;
                        w.fog = false; w.precip = PrecipKind.None; w.precipRate = 0f; w.sky = SkyKind.Clear;
                        Seasons.Forced = w;
                        TimeOfDay.Apply(hour, sun);
                        if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                        PSXTexDecode.StampAll();
                        CarLights.PushGlobals();
                        DynamicSky.PrimeClouds(eye);
                        var vp = LsRender(cam, Path.Combine(dir, $"{sp.label}_{h}_{tag}.png"), eye, rot, vfov, shift, new Vector3(sp.target.x, ty + 0.1f, sp.target.y));
                        log.Append(string.Format(I, "{0}\t{1}\t{2}\tcar ({3:0.0}, {4:0.0}, y {5:0.00}) heading ({6:0.00}, {7:0.00}); target ({8:0.0}, {9:0.0}) at viewport ({10:0.000}, {11:0.000})\n",
                            sp.label, h, tag, sp.at.x, sp.at.y, y, sp.fwd.x, sp.fwd.y, sp.target.x, sp.target.y, vp.x, vp.y));
                        shots++;
                    }
                }
                log.Append($"{shots} frames to {dir}\nROUND L2 SHOTS OK\n");
            }
            catch (System.Exception ex) { log.Append("ROUND L2 SHOTS FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                RaceHandoff.WeatherOverride = -1; Seasons.Forced = null;
                File.WriteAllText(Path.Combine(dir, "lshots2_" + tag + ".txt"), log.ToString());
                string po = System.Environment.GetEnvironmentVariable("PSX_LSHOT_POSES_OUT");
                if (!string.IsNullOrEmpty(po)) File.WriteAllText(po, poses.ToString());
                Debug.Log("[LotsShots2]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The two poses of a lot: from the street's near lane 16 m before its driveway's mouth, turned
        /// toward it; and 11 m inside the lot on its axis, heading out. The driveway: the entrance whose way meets
        /// the lot first (nearest the lot); else the street point nearest the lot's ring (round L's pose).</summary>
        static bool Ls2Poses(CityMap map, int li, out Vector2 st, out Vector2 sf, out Vector2 stt, out Vector2 inn, out Vector2 inf, out Vector2 intt, out string how)
        {
            st = sf = stt = inn = inf = intt = default; how = "";
            if (li < 0 || li >= map.lots.Length) { how = "no such lot"; return false; }
            Vector2 mouth = default, n = default, t = default; float gap = -1f; int bestE = -1;
            int ne = map.lotEntrances != null ? map.lotEntrances.Length : 0;
            var b = map.lots[li].box;
            for (int ei = 0; ei < ne; ei++)
            {
                if (CityMeshes.LotEntranceHiddenForTools(map, ei)) continue;
                CityMeshes.LotEntranceFrame(map, ei, out var m, out var nn, out var tt);
                if (m.x < b.x - 70f || m.x > b.z + 70f || m.y < b.y - 70f || m.y > b.w + 70f) continue;
                float d = LdLotAt(map, m, nn, li);
                if (d < 0f || d > 60f) continue;
                if (gap < 0f || d < gap) { gap = d; mouth = m; n = nn; t = tt; bestE = ei; }
            }
            if (bestE < 0)
            {
                if (!LsLotPose(map, li, out var at0, out var fwd0, out var target0)) { how = "no street within 400 m"; return false; }
                // the ring point nearest the street, looked at from 8 m out toward that street
                mouth = target0 - fwd0 * 8f; n = fwd0; t = new Vector2(n.y, -n.x);
                gap = 8f;
                how = $"no way in found: the street point nearest the ring ({mouth.x:0.0}, {mouth.y:0.0})";
            }
            else how = $"entrance {bestE} at ({mouth.x:0.0}, {mouth.y:0.0}), the lot {gap:0.0} m in, half {map.lotEntrances[bestE].half:0.00}";
            // the street lane: the car drives with the lot on its right (right-hand traffic): heading h with right(h) = n
            var h = new Vector2(-n.y, n.x);
            st = mouth - n * 2.2f - h * 16f;
            stt = mouth + n * Mathf.Min(gap + 4f, 12f);
            sf = (stt - st).normalized;
            // inside: on the lot's asphalt along the axis, 11 m in (less where the lot is shallower), 1.5 m aside, heading out
            float din = gap + 11f;
            for (; din > gap + 3f; din -= 1f) if (CityMeshes.LotPavedForTools(map, mouth + n * din + t * 1.5f) == li) break;
            inn = mouth + n * din + t * 1.5f;
            intt = mouth - n * 4f;
            inf = (intt - inn).normalized;
            return true;
        }

        /// <summary>The car's ground: the highest hit within 1 m of the lowest one (the lot or the street, not a roof
        /// or a deck over it).</summary>
        static float Ls2GroundY(Vector2 p, float fallback)
        {
            float lo = float.NaN; var ys = new List<float>();
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 600f, p.y), Vector3.down, 1200f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.gameObject.layer == CityTrees.FoliageLayer) continue;
                ys.Add(hit.point.y);
                if (float.IsNaN(lo) || hit.point.y < lo) lo = hit.point.y;
            }
            if (float.IsNaN(lo)) return fallback;
            float top = lo;
            foreach (float y in ys) if (y <= lo + 1.0f && y > top) top = y;
            return top;
        }
    }
}

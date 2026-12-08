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
    /// ROUND L's PICTURES (city faults 12-07): the game's chase view (ChaseCamera.SteadyPose) behind the car,
    /// at the owner's 3832 x 2054, noon and night, in the editor (Charlotte's scene, tiles built live:
    /// PSX_TILECACHE=0). One process per side - PSX_CITY_LOTFIX / PSX_CITY_GROUNDFIX 0 for OLD, on for NEW -
    /// the same poses (they come from the street and the lot, which neither side moves).
    /// PSX_LSHOT_SPOTS, '|' separated:
    ///   "label;lot;li"         the car on the street nearest lot li, turned toward the ring point nearest it
    ///                          (22 m short of it when the street is further: on the ground, facing the lot)
    ///   "label;at;x,z,yaw"     the car at (x, z), heading yaw degrees (0 = +z)
    /// PSX_LSHOT_TAG names the side (old / new), PSX_LSHOT_OUT the folder, PSX_LSHOT_HOURS (noon,night).
    /// Writes label_hour_tag.png and lshots_tag.txt (each frame's target in viewport units, for the crops).
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.RunLotsShots
    /// </summary>
    public static partial class CitySanity
    {
        const int LsH = 2054;
        const float LsAspect = 3832f / 2054f;

        public static void RunLotsShots()
        {
            var I = CultureInfo.InvariantCulture;
            string tag = System.Environment.GetEnvironmentVariable("PSX_LSHOT_TAG") ?? "shot";
            string dir = System.Environment.GetEnvironmentVariable("PSX_LSHOT_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "citylots");
            Directory.CreateDirectory(dir);
            string hoursEnv = System.Environment.GetEnvironmentVariable("PSX_LSHOT_HOURS");
            var hours = (string.IsNullOrEmpty(hoursEnv) ? "noon,night" : hoursEnv).Split(',');
            var log = new StringBuilder($"ROUND L SHOTS {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; LotFixOn {CityMeshes.LotFixOn}, GroundFixOn {CityMeshes.GroundFixOn}; tile cache {(CityTileCache.On ? "ON" : "off")}\n");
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
                if (string.IsNullOrEmpty(spots)) throw new System.Exception("PSX_LSHOT_SPOTS not set");
                foreach (var spec in spots.Split('|'))
                {
                    var f = spec.Split(';');
                    if (f.Length < 3) continue;
                    string label = f[0];
                    Vector2 at, fwd, target;
                    if (f[1] == "lot" || f[1] == "lotin")
                    {
                        int li = int.Parse(f[2], I);
                        if (!LsLotPose(map, li, out at, out fwd, out target)) { log.Append($"{label}: lot {li} - no street within 400 m\n"); continue; }
                        if (f[1] == "lotin")
                        {
                            // the owner's picture: in the lot, heading out to the street over its edge (14 m in, 2.5 m
                            // aside so the car does not hide the edge)
                            var side = new Vector2(-fwd.y, fwd.x);
                            at = target + fwd * 14f + side * 2.5f;
                            fwd = (target - at).normalized;
                        }
                    }
                    else if (f[1] == "road")
                    {
                        // on the road nearest a point ("uptown": the Square), 25 m short of it, heading along the road
                        Vector2 p0 = map.uptown;
                        if (f[2] != "uptown") { var c = f[2].Split(','); p0 = new Vector2(float.Parse(c[0], I), float.Parse(c[1], I)); }
                        if (!map.NearestRoadPoint(p0, 120f, true, out int ei, out float s0, out _)) { log.Append($"{label}: no road near\n"); continue; }
                        var e = map.edges[ei];
                        float sa = Mathf.Clamp(s0 - 25f, 0f, e.length);
                        at = e.PointAt(sa); target = e.PointAt(s0);
                        fwd = (target - at).sqrMagnitude > 1f ? (target - at).normalized : e.TangentAt(sa);
                        // the right-hand lane
                        at += new Vector2(fwd.y, -fwd.x) * 1.8f;
                    }
                    else if (f[1] == "square")
                    {
                        // the Square (Trade x Tryon), 24 m short of its middle, heading yaw degrees
                        float yaw = float.Parse(f[2], I) * Mathf.Deg2Rad;
                        fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
                        at = map.uptown - fwd * 24f;
                        target = map.uptown;
                    }
                    else
                    {
                        var c = f[2].Split(',');
                        at = new Vector2(float.Parse(c[0], I), float.Parse(c[1], I));
                        float yaw = float.Parse(c[2], I) * Mathf.Deg2Rad;
                        fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
                        target = at + fwd * 25f;
                    }
                    world.DropAll();
                    world.EnsureRing(new Vector3(at.x, 0f, at.y), 1);
                    Physics.SyncTransforms();
                    float y = LsGroundY(at, 0f);
                    float ty = LsGroundY(target, y);
                    var pos = new Vector3(at.x, y + 0.45f, at.y);
                    var crot = Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.y));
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
                        var f3 = new Vector3(fwd.x, 0f, fwd.y);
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
                        var vp = LsRender(cam, Path.Combine(dir, $"{label}_{h}_{tag}.png"), eye, rot, vfov, shift, new Vector3(target.x, ty + 0.2f, target.y));
                        log.Append(string.Format(I, "{0}\t{1}\t{2}\tcar ({3:0.0}, {4:0.0}) heading ({5:0.00}, {6:0.00}); target ({7:0.0}, {8:0.0}) at viewport ({9:0.000}, {10:0.000})\n",
                            label, h, tag, at.x, at.y, fwd.x, fwd.y, target.x, target.y, vp.x, vp.y));
                        shots++;
                    }
                }
                log.Append($"{shots} frames to {dir}\nROUND L SHOTS OK\n");
            }
            catch (System.Exception ex) { log.Append("ROUND L SHOTS FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                RaceHandoff.WeatherOverride = -1; Seasons.Forced = null;
                File.WriteAllText(Path.Combine(dir, "lshots_" + tag + ".txt"), log.ToString());
                Debug.Log("[LotsShots]\n" + log);
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The car on the street nearest the lot, heading for the ring point nearest that street.</summary>
        static bool LsLotPose(CityMap map, int li, out Vector2 at, out Vector2 fwd, out Vector2 target)
        {
            at = fwd = target = default;
            if (li < 0 || li >= map.lots.Length) return false;
            var L = map.lots[li]; var b = L.box; var r = L.ring;
            float best = float.MaxValue; Vector2 rp = default, sp = default; float half = 0f;
            ltSegs.Clear();
            map.EdgeSegsInRect(new Vector2(b.x - 400f, b.y - 400f), new Vector2(b.z + 400f, b.w + 400f), ltSegs);
            foreach (int packed in ltSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || e.link || e.tunnel || e.bridge || e.cls >= 5) continue;
                Vector2 a = e.pts[si], ab = e.pts[si + 1] - a;
                float l2 = ab.sqrMagnitude;
                for (int k = 0; k < r.Length; k++)
                    for (int h = 0; h < 2; h++)
                    {
                        var p = h == 0 ? r[k] : 0.5f * (r[k] + r[(k + 1) % r.Length]);
                        float u = l2 > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                        var q = a + ab * u;
                        float d = (p - q).magnitude - e.HalfMax;
                        if (d < best) { best = d; rp = p; sp = q; half = e.HalfMax; }
                    }
            }
            if (best == float.MaxValue) return false;
            fwd = (rp - sp).normalized;
            target = rp;
            // on the street (its far half) when it is near; else 22 m short of the lot, on the ground
            at = best < 30f ? sp - fwd * Mathf.Min(2.5f, half * 0.5f) : rp - fwd * 22f;
            return true;
        }

        static float LsGroundY(Vector2 p, float fallback)
        {
            float top = float.NaN;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 600f, p.y), Vector3.down, 1200f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.gameObject.layer == CityTrees.FoliageLayer) continue;
                if (float.IsNaN(top) || h.point.y > top) top = h.point.y;
            }
            return float.IsNaN(top) ? fallback : top;
        }

        /// <summary>Render the pose at 3832 x 2054 (the game's lens shift), write the PNG; the target's viewport point.</summary>
        static Vector3 LsRender(Camera cam, string path, Vector3 eye, Quaternion rot, float vfov, float shift, Vector3 target)
        {
            cam.transform.SetPositionAndRotation(eye, rot);
            cam.fieldOfView = vfov;
            int w = Mathf.RoundToInt(LsH * LsAspect) & ~1;
            cam.projectionMatrix = ChaseCamera.ShiftedProjection(vfov, (float)w / LsH, cam.nearClipPlane, cam.farClipPlane, shift);
            var vp = cam.WorldToViewportPoint(target);
            SunShadows.RenderFor(cam);
            var rt = new RenderTexture(w, LsH, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            PSXTexDecode.StampAll();
            StreetLights.Push(eye, rot * Vector3.forward);
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req))
            {
                RenderPipeline.SubmitRenderRequest(cam, req);
                var shown = PSXScreenshotTool.Dithered(rt);
                var prev = RenderTexture.active;
                RenderTexture.active = shown;
                var tex = new Texture2D(w, LsH, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, LsH), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }
            }
            rt.Release(); Object.DestroyImmediate(rt);
            cam.ResetProjectionMatrix();
            return vp;
        }
    }
}

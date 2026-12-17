using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TREES-1217: the owner's "Why am I still seeing 2D tree cards in game on PC?" from his own seat - the Uptown
    /// Loop's start - and one freeway edge, OLD | NEW (CityMeshTrees.ModelsForCards) in one run, with the frame's cost
    /// OLD, NEW, OLD and the forest's buffers.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunTrees1217   PSX_T1217_ONLY=uptown|i485
    /// Output: Screenshots/trees1217/*.png, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunTrees1217()
        {
            var log = new StringBuilder("TREES-1217 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "trees1217");
            Directory.CreateDirectory(dir);
            int code = 0;
            string only = System.Environment.GetEnvironmentVariable("PSX_T1217_ONLY") ?? "";
            string tag = System.Environment.GetEnvironmentVariable("PSX_T1217_TAG") ?? "";   // (pines-1217) a file prefix per run: one kit per run
            int season = (int)Season.Summer; int hour = TimeOfDay.Noon;   // (codextrees-1217: the near row at noon and low sun)
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                if (System.Environment.GetEnvironmentVariable("PSX_T1217_KIT") != "0")
                {
                    var k = PSXRacingBuilder.EnsureCityTreeKit(true);
                    if (k == null) throw new System.Exception("no city tree kit (store files?)");
                }
                foreach (var place in new[] { "uptown", "i485" })
                {
                    if (only.Length > 0 && !only.Contains(place)) continue;
                    var def = TrackCatalog.At(TrackCatalog.IndexOf(place == "uptown" ? "UptownLoop" : "Charlotte"));
                    if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { log.Append(place + ": scene did not open\n"); code = 1; continue; }
                    var output = Object.FindFirstObjectByType<PSXCameraOutput>();
                    if (output != null) output.height = TexShotHeight;
                    TexturePrefs.Enhanced = true;
                    var world = Object.FindAnyObjectByType<CityWorld>();
                    var map = CityMap.Get();
                    if (world == null || map == null) throw new System.Exception(place + ": no CityWorld / city data");
                    var sun = NightLookShots.FindSun();
                    var dressing = Object.FindAnyObjectByType<SeasonDress>();
                    CityMeshTrees.ModelsForCards = false;
                    CityMeshTrees.ResetCounts();
                    var mt = CityMeshTrees.EnsureFor(world);
                    if (mt == null) throw new System.Exception("CityMeshTrees did not start (kit / GPU)");
                    Vector3 eye, fwd; Quaternion rot;
                    if (place == "uptown")
                    {
                        // (his picture's map reads 9.13 km left of the loop's 9.19: he had rolled 61 m past the line, in the left lane)
                        CityMap.Route route = null;
                        foreach (var r in map.routes) if (r.id != null && r.id.IndexOf("Uptown", System.StringComparison.OrdinalIgnoreCase) >= 0) route = r;
                        if (route == null) throw new System.Exception("no Uptown route");
                        float total = 0f; foreach (int ei in route.edges) total += map.edges[ei].length;
                        float at = Mathf.Repeat(route.startM * (route.lengthM > 1f ? total / route.lengthM : 1f) + 61f, total);
                        Vector3 pos = Vector3.zero; fwd = Vector3.forward; float hw = 5f;
                        for (int k = 0; k < route.edges.Length; k++)
                        {
                            var re = map.edges[route.edges[k]];
                            if (at > re.length) { at -= re.length; continue; }
                            bool fw = route.dirs[k] >= 0; float es = fw ? at : re.length - at;
                            var q = re.PointAt(es); var tg = re.TangentAt(es) * (fw ? 1f : -1f);
                            pos = new Vector3(q.x, re.YAt(es), q.y); fwd = new Vector3(tg.x, 0f, tg.y).normalized; hw = re.width * 0.5f;
                            log.Append($"uptown route '{route.id}' start {route.startM:0} m of {route.lengthM:0}: '{re.name}' cls {re.cls} w {re.width:0.0}\n");
                            break;
                        }
                        pos -= Vector3.Cross(Vector3.up, fwd) * Mathf.Max(0f, hw - 3.4f);
                        if (player != null) player.transform.SetPositionAndRotation(pos + Vector3.up * 0.45f, Quaternion.LookRotation(fwd));
                        eye = pos - fwd * 5.4f + Vector3.up * 2.1f;
                        rot = Quaternion.LookRotation(fwd + Vector3.down * 0.02f);
                    }
                    else
                    {
                        if (!WdSnapFreeway(map, LL(35.1650, -80.9720), out var e, out float s, out _)) throw new System.Exception("no freeway");
                        var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
                        fwd = new Vector3(t2.x, 0f, t2.y).normalized;
                        eye = new Vector3(p0.x, e.YAt(s), p0.y) + Vector3.up * 1.15f + Vector3.Cross(Vector3.up, fwd) * Mathf.Max(0f, e.width * 0.5f - 4.5f);
                        rot = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * fwd + Vector3.up * 0.05f);
                        var car = player.GetComponent<CarController>();
                        if (car != null) car.TeleportTo(eye - fwd * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(fwd));
                    }
                    log.Append($"\n{place}: {CityAudit.LatLon(eye.x, eye.z)} eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}) fwd ({fwd.x:0.00}, {fwd.z:0.00})\n");
                    world.EnsureRing(eye, 3); mt.Flush();
                    world.EnsureRing(eye + fwd * 900f, 1); mt.Flush();
                    void Look()
                    {
                        RaceHandoff.CalendarDay = 0;
                        TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>();
                        if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(false);
                        SetDress(dressing, world, season);
                        mt.Flush();
                        cam.transform.SetPositionAndRotation(eye, rot);
                        SunShadows.RenderFor(cam);
                        MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                    }
                    foreach (string mode in new[] { "old", "new", "old2" })
                    {
                        bool now = mode == "new";
                        if (CityMeshTrees.ModelsForCards != now) { CityMeshTrees.ModelsForCards = now; mt.Flush(); }
                        Look();
                        int[] by = new int[3]; double tall = 0;
                        foreach (long key in mt.FittedKeys)
                        {
                            var pl = mt.PlantsOf(key); if (pl == null) continue;
                            foreach (var p in pl) { string n = mt.Kit.names[p.variant]; by[n.EndsWith("_row") ? 1 : n.EndsWith("_brush") ? 2 : 0]++; tall = System.Math.Max(tall, p.scale * mt.Kit.variants[p.variant].height); }
                        }
                        log.Append($"  {mode}: {mt.LiveTiles} tiles, {mt.LivePlants()} plants ({by[1]} row trees, {by[2]} brush), {mt.BackdropTrees} trees and {(now ? 0 : mt.BrushBushes)} bushes as cards; pool {mt.Forest.PoolUsed} of {mt.Forest.PoolSlots} slots of {mt.Forest.PoolPerSlot}, buffers {mt.Forest.GpuBytes / 1048576f:0} MB; fit {CityMeshTrees.FitMs / Mathf.Max(1, CityMeshTrees.Fitted):0.0} ms a tile so far\n");
                        Cost(cam, mt, place + " " + mode, eye, rot, log);
                        if (mode == "old2") continue;
                        Look();
                        PSXScreenshotTool.ShotAs(cam, $"trees1217/{tag}{place}_{mode}", eye, rot);
                        float fov = cam.fieldOfView;
                        for (int side = 0; side < 2; side++)
                        {
                            var r2 = Quaternion.LookRotation(Quaternion.AngleAxis(side == 0 ? -27f : 24f, Vector3.up) * fwd + Vector3.up * 0.06f);
                            cam.fieldOfView = 24f;
                            cam.transform.SetPositionAndRotation(eye, r2);
                            SunShadows.RenderFor(cam); mt.Forest.DrawNow(cam);
                            PSXScreenshotTool.ShotAs(cam, $"trees1217/{tag}{place}_{mode}_{(side == 0 ? "left" : "right")}", eye, r2);
                            cam.fieldOfView = fov;
                        }
                        // (pines-1217) the same view in fall
                        season = (int)Season.Fall; Look();
                        PSXScreenshotTool.ShotAs(cam, $"trees1217/{tag}{place}_{mode}_fall", eye, rot);
                        season = (int)Season.Summer;
                        if (!now) continue;
                        // (pines-1217) THE NEAR ROW: the nearest of each evergreen form to the eye, from 15 / 40 / 100 m, noon summer and fall
                        foreach (var form in new[] { "EasternRedCedar_Mature", "LoblollyPine_Young", "SouthernMagnolia_Mature", "SouthernMagnolia_Young_brush", "EasternRedCedar_Young_brush", "LoblollyPine_Mature", "grey_willow_02" })
                        {
                            int vi = System.Array.IndexOf(mt.Kit.names, form); if (vi < 0) { log.Append($"  near: no {form} in the kit\n"); continue; }
                            bool found = false; MeshForest.PoolPlant best = default; float bd = 1e9f;
                            foreach (long key in mt.FittedKeys)
                            {
                                var pl = mt.PlantsOf(key); if (pl == null) continue;
                                foreach (var p in pl) if (p.variant == vi) { float d = (p.pos - eye).sqrMagnitude; if (d < bd) { bd = d; best = p; found = true; } }
                            }
                            if (!found) { log.Append($"  near: no {form} planted here\n"); continue; }
                            float h = best.scale * mt.Kit.variants[vi].height;
                            var away = eye - best.pos; away.y = 0f; away = away.sqrMagnitude > 1f ? away.normalized : -fwd;
                            foreach (float dist in form.EndsWith("_brush") ? new[] { 8f, 15f } : new[] { 15f, 40f, 100f })
                            {
                                var e2 = best.pos + away * dist; e2.y = best.pos.y + 1.6f;
                                if (Physics.Raycast(e2 + Vector3.up * 300f, Vector3.down, out var gh, 600f)) e2.y = Mathf.Max(e2.y, gh.point.y + 1.6f);   // (never under the ground)
                                var tgt = best.pos + Vector3.up * Mathf.Min(h * 0.45f, dist * 0.6f);
                                var r3 = Quaternion.LookRotation(tgt - e2);
                                foreach (int sn in new[] { TimeOfDay.Noon, TimeOfDay.Sunset })
                                {
                                    hour = sn; Look();
                                    cam.fieldOfView = 55f; cam.transform.SetPositionAndRotation(e2, r3);
                                    SunShadows.RenderFor(cam); mt.Forest.DrawNow(cam);
                                    PSXScreenshotTool.ShotAs(cam, $"trees1217/{tag}{place}_near_{form}_{dist:0}m_{(sn == TimeOfDay.Sunset ? "low" : "noon")}", e2, r3);
                                    cam.fieldOfView = fov;
                                }
                                hour = TimeOfDay.Noon;
                            }
                            log.Append($"  near {form}: {h:0.0} m at {Mathf.Sqrt(bd):0} m from the eye\n");
                        }
                    }
                }
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

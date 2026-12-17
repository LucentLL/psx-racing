using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// VERGE-1217 round 3, the eyes. (1) The city's single shrubs, OLD (PSX_CITY_SHRUBS=0: the brush's thicket / bramble, PC131)
    /// | NEW (Codex's boxwood, azalea, wax myrtle): a clipped median bed and a lawn shrub near Uptown, spring, summer and fall,
    /// from the road. (2) Lake Lure's hillside at 5.6 km left (PSX_V1217_LURE_TAG names the frame): the lawn sheet against the
    /// ground under it, every 1 m over the open ground there - which surfaces stand above the lawn and by how much.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRound3_1217   (PSX_V1217_KIT=0: the kit as it is; PSX_V1217_PART=city|lure|both)
    /// Output: Screenshots/verge1217/r3_*.jpg, r3_log_*.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunRound3_1217()
        {
            string part = System.Environment.GetEnvironmentVariable("PSX_V1217_PART") ?? "both";
            string tag = System.Environment.GetEnvironmentVariable("PSX_V1217_LURE_TAG") ?? "now";
            var log = new StringBuilder($"VERGE-1217 round 3 {System.DateTime.Now:yyyy-MM-dd HH:mm} part {part} tag {tag}\n");
            string root = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(root, "Screenshots", "verge1217"));
            int code = 0;
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                if (part != "lure")
                {
                    if (System.Environment.GetEnvironmentVariable("PSX_V1217_KIT") != "0" && PSXRacingBuilder.EnsureCityTreeKit(true) == null) throw new System.Exception("no city tree kit");
                    Shrubs1217(log, root);
                }
                if (part != "city") Lure1217(log, root, tag);
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(root, "Screenshots", "verge1217", $"r3_log_{part}_{tag}.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Shrubs1217(StringBuilder log, string root)
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
            var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
            TexturePrefs.Enhanced = true;
            var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
            var sun = NightLookShots.FindSun();
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            CityMeshTrees.ModelsForCards = true; CityMeshTrees.EvergreenShrubs = true;
            var mt = CityMeshTrees.EnsureFor(world);
            if (mt == null) throw new System.Exception("CityMeshTrees did not start");
            var c = new Vector3(map.uptown.x, 0f, map.uptown.y);
            if (player != null) player.transform.position = c + Vector3.down * 400f;
            world.EnsureRing(c, 4); mt.Flush();
            // the nearest clipped boxwood (a median bed) and the nearest lawn azalea / boxwood to Uptown, each beside a road
            var found = new List<(string what, Vector3 at)>();
            foreach (var want in new[] { "RP_Boxwood_Clipped", "RP_Azalea_A", "RP_WaxMyrtle_A" })
            {
                int vi = System.Array.IndexOf(mt.Kit.names, want);
                if (vi < 0) { log.Append($"shrubs: no {want} in the kit\n"); continue; }
                float bd = 1e12f; Vector3 best = default; int n = 0;
                foreach (long key in mt.FittedKeys)
                {
                    var pl = mt.PlantsOf(key); if (pl == null) continue;
                    foreach (var p in pl)
                    {
                        if (p.variant != vi) continue; n++;
                        if (!map.NearestRoadPoint(new Vector2(p.pos.x, p.pos.z), 12f, true, out _, out _, out _)) continue;
                        float d = (p.pos - c).sqrMagnitude; if (d < bd) { bd = d; best = p.pos; }
                    }
                }
                log.Append($"shrubs: {n} {want} in the ring\n");
                if (bd < 1e11f) found.Add((want, best));
            }
            int nShots = 0;
            foreach (var (what, at) in found)
            {
                if (!map.NearestRoadPoint(new Vector2(at.x, at.z), 12f, true, out int ei, out float s, out _)) continue;
                var e = map.edges[ei]; var rp = e.PointAt(s); var tg = e.TangentAt(s);
                var f = new Vector3(tg.x, 0f, tg.y).normalized;
                var eye = new Vector3(rp.x, e.YAt(s), rp.y) - f * 14f; eye.y = e.YAt(Mathf.Max(0f, s - 14f)) + 1.3f;
                var rot = Quaternion.LookRotation(at + Vector3.up * 0.6f - eye);
                world.EnsureRing(eye, 1); mt.Flush();
                foreach (var (sn, season) in new[] { ("spring", (int)Season.Spring), ("summer", (int)Season.Summer), ("fall", (int)Season.Fall) })
                    foreach (bool now in new[] { false, true })
                    {
                        if (CityMeshTrees.EvergreenShrubs != now) { CityMeshTrees.EvergreenShrubs = now; mt.Flush(); }
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(false);
                        SetDress(dressing, world, season); mt.Flush();
                        float fov0 = cam.fieldOfView; cam.fieldOfView = 45f;
                        cam.transform.SetPositionAndRotation(eye, rot);
                        SunShadows.RenderFor(cam);
                        MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                        string fn = $"verge1217/r3_shrub_{what}_{sn}_{(now ? "new" : "old")}";
                        PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                        cam.fieldOfView = fov0;
                        ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                        nShots++;
                    }
                log.Append($"shrubs: {what} at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}), eye 14 m back on '{e.name}'\n");
            }
            CityMeshTrees.EvergreenShrubs = true;
            log.Append($"shrubs: {nShots} frames\n");
            world.DropAll();
        }

        static void Lure1217(StringBuilder log, string root, string tag)
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "LakeLure") def = d;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Lake Lure did not open");
            var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
            TexturePrefs.Enhanced = true;
            var sun = NightLookShots.FindSun();
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            var forests = Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude);
            // the lawn sheets: a temporary collider each, so the probe can read the lawn apart from the ground
            var lawns = new List<GameObject>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                if (mf.gameObject.name.StartsWith("Lawn_") && mf.sharedMesh != null) lawns.Add(mf.gameObject);
            var tmp = new List<MeshCollider>();
            foreach (var g in lawns) { var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = g.GetComponent<MeshFilter>().sharedMesh; tmp.Add(mc); }
            log.Append($"lure: {lawns.Count} lawn sheets\n");
            foreach (float at in new[] { 5600f, 5300f, 6300f, 7300f })
            {
                int wp = Mathf.RoundToInt(at / path.spacing);
                var o = path.GetPoint(wp);
                var f = Vector3.ProjectOnPlane(path.GetPoint(wp + 2) - path.GetPoint(wp - 2), Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, f);
                // the probe: 80 m along x 40 m out on each side, every metre
                var above = new Dictionary<string, int>(); int lawnPts = 0, crossed = 0; float worst = 0f;
                for (float a = -40f; a <= 40f; a += 1f)
                    for (int side = -1; side <= 1; side += 2)
                        for (float l = 3f; l <= 40f; l += 1f)
                        {
                            var p = o + f * a + right * (side * l);
                            var hits = Physics.RaycastAll(p + Vector3.up * 400f, Vector3.down, 800f, ~0, QueryTriggerInteraction.Ignore);
                            float lawnY = float.NegativeInfinity, groundY = float.NegativeInfinity; string groundName = null;
                            foreach (var h in hits)
                            {
                                if (h.collider is MeshCollider mc && tmp.Contains(mc)) { lawnY = Mathf.Max(lawnY, h.point.y); continue; }
                                if (h.collider.attachedRigidbody != null || h.collider is CapsuleCollider) continue;
                                if (h.point.y > groundY) { groundY = h.point.y; groundName = h.collider.gameObject.name; }
                            }
                            if (float.IsNegativeInfinity(lawnY)) continue;
                            lawnPts++;
                            if (groundY > lawnY + 0.02f)
                            {
                                crossed++; worst = Mathf.Max(worst, groundY - lawnY);
                                string k = groundName ?? "?";
                                int u = k.IndexOf('_'); if (u > 0 && u < k.Length - 1 && char.IsDigit(k[u + 1])) k = k.Substring(0, u);
                                above[k] = above.TryGetValue(k, out int cnt) ? cnt + 1 : 1;
                            }
                        }
                var sb = new StringBuilder();
                foreach (var kv in above) sb.Append(kv.Key).Append(' ').Append(kv.Value).Append(", ");
                log.Append($"lure {at:0} m: {lawnPts} lawn points within 40 m, {crossed} with a surface above the lawn (worst {worst:0.00} m): {sb}\n");
                // the owner's frame: from the lane looking up the left bank
                if (at > 5599f && at < 5601f)
                    foreach (var (nm, yawDeg) in new[] { ("left", -55f), ("ahead", -20f) })
                    {
                        var eye = o + Vector3.up * 1.2f + right * 1.8f;
                        var rot = Quaternion.LookRotation(Quaternion.AngleAxis(yawDeg, Vector3.up) * f + Vector3.up * 0.08f);
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(false);
                        if (dressing != null) dressing.Apply((int)Season.Summer);
                        cam.transform.SetPositionAndRotation(eye, rot);
                        SunShadows.RenderFor(cam);
                        MeshForest.MeshTreesOn = true; foreach (var mf in forests) mf.DrawNow(cam);
                        string fn = $"verge1217/r3_lure_{nm}_{tag}";
                        PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                        ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                    }
            }
            foreach (var mc in tmp) Object.DestroyImmediate(mc);
        }
    }
}

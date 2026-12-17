using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PLANTS-1217: Codex's roadside plants in the game's light, NOW | CODEX at the same eyes: an I-485 roadside (the city,
    /// TREES-1217's eye) and the Lake Lure bank at 5,660 m. The plants are stood in the open scene as plain objects (their own
    /// LOD groups), laid as his Handoff.md says: the pavement fringe at the edge leaning over it, the tall verge on 2.4 m
    /// centres, fescue and broomsedge behind, bramble in front of an offset row of thicket, saplings, crape myrtles (city),
    /// ferns, rosebay and laurel (the bank). NOW is the same frame with them hidden.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunPlants1217    Output: Screenshots/plants1217/*.jpg, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        struct PlantShot { public string name; public Vector3 eye; public Quaternion rot; public float fov; }

        public static void RunPlants1217()
        {
            var log = new StringBuilder("PLANTS-1217 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(root, "Screenshots", "plants1217");
            Directory.CreateDirectory(dir);
            int code = 0;
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                if (PSXRacingBuilder.HasPsxLit()) PSXRacingBuilder.RepairPackNeedles();
                var places = (System.Environment.GetEnvironmentVariable("PSX_PLANTS_ONLY") ?? "i485,lakelure").Split(',');
                foreach (var place in places)
                {
                    bool city = place == "i485";
                    var def = city ? TrackCatalog.At(TrackCatalog.IndexOf("Charlotte")) : null;
                    if (!city) foreach (var d in TrackCatalog.Scened) if (d.id == "LakeLure") def = d;
                    if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { log.Append(place + ": did not open\n"); code = 1; continue; }
                    var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                    TexturePrefs.Enhanced = true;
                    var sun = NightLookShots.FindSun();
                    var dressing = Object.FindAnyObjectByType<SeasonDress>();
                    CityWorld world = null; CityMeshTrees mt = null; MeshForest forest = null; TrackPath path = null; int wp0 = 0;
                    Vector3 o, f, eye; float edgeLat;   // the road point, forward, the driver's eye, the pavement edge's lateral (right of o)
                    if (city)
                    {
                        world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                        if (!WdSnapFreeway(map, LL(35.1650, -80.9720), out var e, out float s, out _)) throw new System.Exception("no freeway");
                        var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
                        f = new Vector3(t2.x, 0f, t2.y).normalized; o = new Vector3(p0.x, e.YAt(s), p0.y); edgeLat = e.width * 0.5f;
                        eye = o + Vector3.up * 1.15f + Vector3.Cross(Vector3.up, f) * Mathf.Max(0f, edgeLat - 4.5f);
                        CityMeshTrees.ModelsForCards = true;
                        mt = CityMeshTrees.EnsureFor(world);
                        world.EnsureRing(eye, 3); if (mt != null) mt.Flush();
                        var car = player != null ? player.GetComponent<CarController>() : null;
                        if (car != null) car.TeleportTo(eye - f * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(f));
                    }
                    else
                    {
                        path = Object.FindAnyObjectByType<TrackPath>(); forest = Object.FindAnyObjectByType<MeshForest>();
                        int wp = wp0 = Mathf.RoundToInt(5660f / path.spacing);
                        o = path.GetPoint(wp); f = Vector3.ProjectOnPlane(path.GetPoint(wp + 2) - path.GetPoint(wp - 2), Vector3.up).normalized;
                        edgeLat = 3.6f;
                        eye = o + Vector3.up * 1.2f + Vector3.Cross(Vector3.up, f) * 1.8f;
                        if (player != null) player.transform.position = eye - f * 30f + Vector3.down * 300f;
                    }
                    var right = Vector3.Cross(Vector3.up, f);
                    float Ground(Vector3 p)
                    {
                        float best = float.NegativeInfinity;
                        foreach (var h in Physics.RaycastAll(p + Vector3.up * 60f, Vector3.down, 140f))
                            if (h.collider != null && !(h.collider is CapsuleCollider) && h.collider.attachedRigidbody == null) best = Mathf.Max(best, h.point.y);
                        return float.IsNegativeInfinity(best) ? p.y : best;
                    }
                    // ---- the planting ----
                    var rootGo = new GameObject("PLANTS1217");
                    var leafSlots = new List<(Renderer r, int slot, string group)>();
                    var rnd = new System.Random(1217);
                    float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
                    int planted = 0;
                    void Put(string form, float along, float lat, int side, float yawJitter = 0f, float scale = 1f)
                    {
                        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PSXRacingBuilder.PlantDir + "/Models/" + form + ".fbx");
                        if (asset == null) { log.Append("  no model " + form + "\n"); return; }
                        string group = form.Substring(0, form.IndexOf('_'));
                        // (on a stage: along the road's own curve; nothing where the ground falls away - the lake, a drop)
                        Vector3 bo = o, br = right;
                        if (path != null) { float wf = wp0 + along / path.spacing; int wi = Mathf.FloorToInt(wf); bo = Vector3.Lerp(path.GetPoint(wi), path.GetPoint(wi + 1), wf - wi); br = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(path.GetPoint(wi + 1) - path.GetPoint(wi), Vector3.up).normalized); }
                        var p = bo + br * side * (edgeLat + lat); p.y = Ground(p);
                        if (path != null && Mathf.Abs(p.y - bo.y) > 2.5f + 0.6f * lat) return;
                        var out1 = br * side;
                        var go = (GameObject)Object.Instantiate(asset, p, Quaternion.AngleAxis(yawJitter, Vector3.up) * Quaternion.LookRotation(out1), rootGo.transform);
                        go.transform.localScale = Vector3.one * scale;
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        {
                            var mats = r.sharedMaterials;
                            if (mats.Length >= 2) { mats[0] = PSXRacingBuilder.PlantWoodMat(group); leafSlots.Add((r, 1, group)); }
                            else leafSlots.Add((r, 0, group));
                            r.sharedMaterials = mats;
                            r.shadowCastingMode = mats.Length >= 2 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                        }
                        planted++;
                    }
                    string[] fr = { "PavementFringe_A", "PavementFringe_B", "PavementFringe_C", "PavementFringe_D" };
                    string[] tv = { "TallVerge_A", "TallVerge_B", "TallVerge_C", "TallVerge_D" };
                    foreach (int side in city ? new[] { 1 } : new[] { -1 })   // (Lake Lure: the bank only; the right is the guard rail and the lake, where the ground rays found the rail)
                    {
                        int k = 0;
                        for (float a = -12f; a < 120f; a += 1.2f, k++) Put(fr[k % 4], a, 0.05f, side);
                        Put("TallVerge_EndLeft", -14.4f, 1.3f, side);
                        k = 0; for (float a = -12f; a < 120f; a += 2.4f, k++) Put(tv[k % 4], a, 1.3f, side);
                        Put("TallVerge_EndRight", 120f, 1.3f, side);
                        for (float a = -10f; a < 118f; a += 1.6f) Put("Fescue_" + "ABC"[rnd.Next(3)], a + R(-0.5f, 0.5f), R(2.6f, 4.6f), side, R(0f, 360f));
                        for (float a = -10f; a < 118f; a += 2.6f) Put("Broomsedge_" + "ABC"[rnd.Next(3)], a + R(-0.8f, 0.8f), R(4.5f, city ? 7.5f : 5.5f), side, R(0f, 360f));
                        float shrubLat = city ? 10f : 7.5f;
                        for (float a = -8f; a < 118f; a += 2.2f) Put("Blackberry_" + "ABC"[rnd.Next(3)], a, shrubLat + R(-0.3f, 0.3f), side, R(-20f, 20f));
                        for (float a = -6.5f; a < 118f; a += 3f) Put("Thicket_" + "ABCD"[rnd.Next(4)], a, shrubLat + 2.2f, side, R(-20f, 20f));
                        string[] sap = { "RedMaple_A", "Sourwood_A", "FloweringDogwood_A", "RedMaple_B", "Sourwood_B", "FloweringDogwood_B" };
                        for (int i = 0; i < 6; i++) Put(sap[i], 34f + i * 3.6f, shrubLat - 1.4f + R(-0.5f, 0.5f), side, R(0f, 360f));
                        if (city) for (int i = 0; i < 3; i++) Put("CrapeMyrtle_" + "ABC"[i], 70f + i * 6f, 6.5f, side, R(0f, 360f));
                        else
                        {
                            for (float a = 0f; a < 30f; a += 1.4f) Put((rnd.Next(2) == 0 ? "ChristmasFern_" : "HayScentedFern_") + "ABC"[rnd.Next(3)], a, R(2.8f, 5f), side, R(0f, 360f));
                            for (int i = 0; i < 6; i++) Put(i % 2 == 0 ? "Rosebay_" + "ABCD"[i / 2] : "MountainLaurel_" + "ABC"[i / 2], 62f + i * 3.4f, 5.8f + R(-0.4f, 0.4f), side, R(0f, 360f));
                        }
                    }
                    log.Append($"\n{place}: {CityAudit.LatLon(eye.x, eye.z)} eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}); {planted} plants\n");
                    // ---- the eyes ----
                    var shots = new List<PlantShot>();
                    shots.Add(new PlantShot { name = "lane", eye = eye, rot = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * f + Vector3.up * 0.02f), fov = 0f });
                    if (!city) shots.Add(new PlantShot { name = "lane_left", eye = eye, rot = Quaternion.LookRotation(Quaternion.AngleAxis(-14f, Vector3.up) * f + Vector3.up * 0.02f), fov = 0f });
                    void Block(string name, float along, float lat, float h, params float[] dists)
                    {
                        int bs = city ? 1 : -1;   // (the bank: the left side; the right is the lake)
                        void Road(float a, out Vector3 bo, out Vector3 br)
                        {
                            bo = o + f * a; br = right;
                            if (path != null) { float wf = wp0 + a / path.spacing; int wi = Mathf.FloorToInt(wf); bo = Vector3.Lerp(path.GetPoint(wi), path.GetPoint(wi + 1), wf - wi); br = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(path.GetPoint(wi + 1) - path.GetPoint(wi), Vector3.up).normalized); }
                        }
                        Road(along, out var co, out var cr);
                        var c = co + cr * bs * (edgeLat + lat); c.y = Ground(c) + h;
                        float eyeLat = Vector3.Dot(eye - o, right);
                        foreach (float d in dists)
                        {
                            // the eye in the lane, d metres from the block (or above the verge for 3 m)
                            Vector3 e2;
                            if (d <= 4f) { Road(along - d, out var ro, out var rr); e2 = ro + rr * bs * (edgeLat - 0.6f); e2.y = Ground(e2) + 1.2f; }
                            else { float latDiff = Mathf.Abs(bs * (edgeLat + lat) - eyeLat); float back = Mathf.Sqrt(Mathf.Max(1f, d * d - latDiff * latDiff)); Road(along - back, out var ro, out var rr); e2 = ro + rr * eyeLat; e2.y = Ground(e2) + 1.15f; }
                            shots.Add(new PlantShot { name = $"{name}_{d:0}m", eye = e2, rot = Quaternion.LookRotation(c - e2), fov = 55f });
                        }
                    }
                    Block("verge", 20f, 2.5f, 0.3f, 3f, 10f, 30f);
                    Block("shrubs", 15f, city ? 11f : 8.5f, 1f, 10f, 30f);
                    Block("saplings", 43f, city ? 8.6f : 6.1f, 1.4f, 10f, 30f);
                    if (city) Block("myrtle", 76f, 6.5f, 2.2f, 10f, 30f);
                    else { Block("ferns", 15f, 3.9f, 0.3f, 3f, 10f); Block("rosebay_laurel", 70f, 5.8f, 1.3f, 10f, 30f); }
                    // ---- the light and the frames ----
                    foreach (var (hour, season) in new[] { (TimeOfDay.Noon, (int)Season.Summer), (TimeOfDay.Sunset, (int)Season.Summer), (TimeOfDay.Noon, (int)Season.Fall) })
                    {
                        string sname = season == (int)Season.Fall ? "Fall" : "Summer";
                        foreach (var (r, slot, group) in leafSlots) { var m = r.sharedMaterials; var lm = PSXRacingBuilder.PlantLeafMat(group, sname); if (lm != null) { m[slot] = lm; r.sharedMaterials = m; } }
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(hour, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(false);
                        if (city) SetDress(dressing, world, season); else if (dressing != null) dressing.Apply(season);
                        if (mt != null) mt.Flush();
                        string tag = (hour == TimeOfDay.Sunset ? "low" : "noon") + "_" + sname.ToLowerInvariant();
                        foreach (var sh in shots)
                        {
                            if (tag == "low_summer" && sh.name.EndsWith("_30m")) continue;   // (low sun: the lane frames and 10 m)
                            foreach (bool on in new[] { false, true })
                            {
                                rootGo.SetActive(on);
                                float fov0 = cam.fieldOfView; if (sh.fov > 0f) cam.fieldOfView = sh.fov;
                                cam.transform.SetPositionAndRotation(sh.eye, sh.rot);
                                SunShadows.RenderFor(cam);
                                MeshForest.MeshTreesOn = true;
                                if (mt != null) mt.Forest.DrawNow(cam); else if (forest != null) forest.DrawNow(cam);
                                string fn = $"plants1217/{place}_{sh.name}_{tag}_{(on ? "codex" : "now")}";
                                PSXScreenshotTool.ShotAs(cam, fn, sh.eye, sh.rot);
                                cam.fieldOfView = fov0;
                                ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                            }
                        }
                    }
                    rootGo.SetActive(true);
                    // the plants' own triangles in the lane frame (LOD0 sums are an upper bound)
                    long tris = 0; foreach (var mf in rootGo.GetComponentsInChildren<MeshFilter>()) if (mf.GetComponent<Renderer>().enabled && mf.name.EndsWith("LOD0")) for (int s2 = 0; s2 < mf.sharedMesh.subMeshCount; s2++) tris += mf.sharedMesh.GetIndexCount(s2) / 3;
                    log.Append($"  LOD0 triangles of all {planted} plants: {tris / 1e6:0.00} M (an upper bound; the LOD groups draw less)\n");
                }
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The PNG a shot wrote, as a JPG (disk: C: is tight today).</summary>
        static void ToJpg(string png)
        {
            if (!File.Exists(png)) return;
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (t.LoadImage(File.ReadAllBytes(png))) File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), t.EncodeToJPG(88));
            Object.DestroyImmediate(t);
            File.Delete(png);
        }
    }
}

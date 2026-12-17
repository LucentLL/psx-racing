using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PLANTS-1217: Codex's roadside plants and ground tiles in the game's light, at the same eyes: an I-485 roadside (the
    /// city, TREES-1217's eye) and the Lake Lure bank at 5,660 m. Plants are stood in the open scene as plain objects (their
    /// own LOD groups) as a real NC roadside stands (round 2, the coordinator): the pavement fringe at the edge, a mown lawn,
    /// then the tall verge with fescue and broomsedge at the BACK against the thicket or the wood, its top line broken
    /// (height 0.75-1.2, yaw flips, gaps, clumps in front); bramble in patches of 3-8 m for a third of the length; crape
    /// myrtles in bloom. The city's lawn wears Codex's Piedmont tile (a material copy, 2 m square) in "new".
    /// Modes: city now | new; the bank now | r1 (Codex's own leaf setting) | matched (summer: the foliage look's luminance
    /// and hue, as every leaf on the stages; fall: his maps, the value brought down) | bank (matched + his bank tile).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunPlants1217   PSX_PLANTS_ONLY=i485|lakelure
    /// Output: Screenshots/plants1217/*.jpg, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        struct PlantShot { public string name; public Vector3 eye; public Quaternion rot; public float fov; public bool low, fall; }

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
                    Vector3 o, f, eye; float edgeLat;   // the road point, forward, the driver's eye, the pavement edge's lateral
                    if (city)
                    {
                        world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                        if (!WdSnapFreeway(map, LL(35.1650, -80.9720), out var e, out float s, out _)) throw new System.Exception("no freeway");
                        var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
                        f = new Vector3(t2.x, 0f, t2.y).normalized; o = new Vector3(p0.x, e.YAt(s), p0.y); edgeLat = e.width * 0.5f;
                        eye = o + Vector3.up * 1.15f + Vector3.Cross(Vector3.up, f) * Mathf.Max(0f, edgeLat - 4.5f);
                        CityMeshTrees.ModelsForCards = true;
                        mt = CityMeshTrees.EnsureFor(world);
                        world.EnsureRing(eye, 3); world.EnsureRing(eye + f * 200f, 1); if (mt != null) mt.Flush();
                        var car = player != null ? player.GetComponent<CarController>() : null;
                        if (car != null) car.TeleportTo(eye - f * 3f - Vector3.up * 0.8f, Quaternion.LookRotation(f));
                    }
                    else
                    {
                        path = Object.FindAnyObjectByType<TrackPath>(); forest = Object.FindAnyObjectByType<MeshForest>();
                        int wp = wp0 = Mathf.RoundToInt(5660f / path.spacing);
                        o = path.GetPoint(wp); f = Vector3.ProjectOnPlane(path.GetPoint(wp + 2) - path.GetPoint(wp - 2), Vector3.up).normalized;
                        edgeLat = 4.6f;   // (past the concrete gutter at the bank's foot: nothing grows on concrete)
                        eye = o + Vector3.up * 1.2f + Vector3.Cross(Vector3.up, f) * 1.8f;
                        if (player != null) player.transform.position = eye - f * 30f + Vector3.down * 300f;
                    }
                    var right = Vector3.Cross(Vector3.up, f);
                    int bs = city ? 1 : -1;   // the side planted (the bank: the left; the right is the rail and the lake)
                    float Ground(Vector3 p, out RaycastHit hit)
                    {
                        float best = float.NegativeInfinity; hit = default;
                        foreach (var h in Physics.RaycastAll(p + Vector3.up * 60f, Vector3.down, 140f))
                            if (h.collider != null && !(h.collider is CapsuleCollider) && h.collider.attachedRigidbody == null && h.point.y > best) { best = h.point.y; hit = h; }
                        return float.IsNegativeInfinity(best) ? p.y : best;
                    }
                    float G(Vector3 p) => Ground(p, out _);
                    void Road(float a, out Vector3 bo, out Vector3 br)
                    {
                        bo = o + f * a; br = right;
                        if (path != null) { float wf = wp0 + a / path.spacing; int wi = Mathf.FloorToInt(wf); bo = Vector3.Lerp(path.GetPoint(wi), path.GetPoint(wi + 1), wf - wi); br = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(path.GetPoint(wi + 1) - path.GetPoint(wi), Vector3.up).normalized); }
                    }
                    // ---- the planting ----
                    var rootGo = new GameObject("PLANTS1217");
                    var leafSlots = new List<(Renderer r, int slot, string group)>();
                    var rnd = new System.Random(1217);
                    float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
                    int planted = 0;
                    void Put(string form, float along, float lat, float yaw = 0f, float sy = 1f)
                    {
                        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PSXRacingBuilder.PlantDir + "/Models/" + form + ".fbx");
                        if (asset == null) { log.Append("  no model " + form + "\n"); return; }
                        string group = form.Substring(0, form.IndexOf('_'));
                        Road(along, out var bo, out var br);
                        var p = bo + br * bs * (edgeLat + lat); p.y = G(p);
                        if (path != null && Mathf.Abs(p.y - bo.y) > 2.5f + 0.6f * lat) return;   // (nothing where the ground falls away)
                        var go = (GameObject)Object.Instantiate(asset, p, Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.LookRotation(br * bs), rootGo.transform);
                        go.transform.localScale = new Vector3(1f, sy, 1f);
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
                    float back = city ? 8.6f : 1.6f;            // the tall verge's line: against the thicket (city) or the wood's foot (the bank)
                    float shrubLat = city ? 10f : 3.4f;
                    // the fringe at the pavement's edge, leaning over it
                    { int k = 0; for (float a = -12f; a < 200f; a += 1.2f, k++) Put(fr[k % 4], a, 0.05f); }
                    // the mown lawn: nothing. The tall verge at the back, its top line broken, fescue and broomsedge in it and in clumps in front
                    {
                        int k = 0;
                        for (float a = -12f; a < 200f; a += 2.4f, k++)
                        {
                            if (rnd.NextDouble() < 0.12) continue;   // small gaps
                            Put(k == 0 ? "TallVerge_EndLeft" : tv[rnd.Next(4)], a + R(-0.2f, 0.2f), back + R(-0.3f, 0.3f), rnd.Next(2) == 0 ? 0f : 180f, R(0.75f, 1.2f));
                        }
                        for (float a = -10f; a < 200f; a += 2.2f) Put("Fescue_" + "ABC"[rnd.Next(3)], a + R(-0.8f, 0.8f), back + R(-1.4f, 0.4f), R(0f, 360f), R(0.8f, 1.15f));
                        for (float a = -10f; a < 200f; a += 3.1f) Put("Broomsedge_" + "ABC"[rnd.Next(3)], a + R(-1f, 1f), back + R(-0.6f, 0.6f), R(0f, 360f), R(0.8f, 1.15f));
                        for (float a = -6f; a < 200f; a += R(9f, 16f)) for (int c = 0, n = rnd.Next(2, 5); c < n; c++) Put("Fescue_" + "ABC"[rnd.Next(3)], a + R(-0.7f, 0.7f), back - R(1.6f, 2.6f), R(0f, 360f), R(0.7f, 1.0f));
                    }
                    // bramble in patches (3-8 m, about a third of the length), in front of an offset row of thicket
                    for (float a = -8f; a < 200f;)
                    {
                        float len = R(3f, 8f);
                        for (float b = 0f; b < len; b += 2.0f) Put("Blackberry_" + "ABC"[rnd.Next(3)], a + b, shrubLat + R(-0.3f, 0.3f), R(-30f, 30f), R(0.85f, 1.1f));
                        a += len * R(2.2f, 3.8f);
                    }
                    for (float a = -6.5f; a < 200f; a += R(2.6f, 3.4f)) Put("Thicket_" + "ABCD"[rnd.Next(4)], a, shrubLat + 2.2f + R(-0.4f, 0.4f), R(-25f, 25f), R(0.85f, 1.15f));
                    string[] sap = { "RedMaple_A", "Sourwood_A", "FloweringDogwood_A", "RedMaple_B", "Sourwood_B", "FloweringDogwood_B" };
                    for (int i = 0; i < 6; i++) Put(sap[i], 34f + i * 3.6f, shrubLat + 1.0f + R(-0.5f, 0.5f), R(0f, 360f));
                    if (city) for (int i = 0; i < 3; i++) Put("CrapeMyrtle_" + "ABC"[i], 70f + i * 6f, 5.5f, R(0f, 360f));
                    else
                    {
                        for (float a = 0f; a < 30f; a += 1.4f) Put((rnd.Next(2) == 0 ? "ChristmasFern_" : "HayScentedFern_") + "ABC"[rnd.Next(3)], a, R(0.6f, 2.6f), R(0f, 360f));
                        for (int i = 0; i < 6; i++) Put(i % 2 == 0 ? "Rosebay_" + "ABCD"[i / 2] : "MountainLaurel_" + "ABC"[i / 2], 62f + i * 3.4f, shrubLat + R(-0.4f, 0.4f), R(0f, 360f));
                    }
                    log.Append($"\n{place}: eye ({eye.x:0.0}, {eye.y:0.0}, {eye.z:0.0}); {planted} plants\n");

                    // ---- the ground tiles ----
                    // city: every renderer slot wearing a CityGround material, and a Piedmont copy of it (UV: 24 m a repeat -> 2 m)
                    var groundSlots = new List<(Renderer r, int i, Material old)>();
                    if (city)
                        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                        {
                            var ms = r.sharedMaterials;
                            for (int i = 0; i < ms.Length; i++) if (ms[i] != null && ms[i].name.StartsWith("CityGround")) groundSlots.Add((r, i, ms[i]));
                        }
                    // the bank: the submesh under the planted line, and the metres a UV unit spans there
                    Renderer bankR = null; int bankSub = -1; Material bankOld = null; float bankUvPerM = 0f;
                    if (!city)
                    {
                        Road(20f, out var b0, out var r0); Road(21f, out var b1, out var r1);
                        Ground(b0 + r0 * bs * (edgeLat + 4f), out var h0); Ground(b1 + r1 * bs * (edgeLat + 4f), out var h1);
                        if (h0.collider is MeshCollider mc && mc.sharedMesh != null && h0.triangleIndex >= 0)
                        {
                            bankR = mc.GetComponent<Renderer>();
                            var mesh = mc.sharedMesh; int ti = h0.triangleIndex * 3;
                            for (int s2 = 0; s2 < mesh.subMeshCount; s2++) { var sd = mesh.GetSubMesh(s2); if (ti >= sd.indexStart && ti < sd.indexStart + sd.indexCount) bankSub = s2; }
                            if (bankR != null && bankSub >= 0 && bankSub < bankR.sharedMaterials.Length) bankOld = bankR.sharedMaterials[bankSub];
                            bankUvPerM = (h1.textureCoord - h0.textureCoord).magnitude / Mathf.Max(0.1f, Vector3.Distance(h0.point, h1.point));
                        }
                        log.Append($"  bank ground: {(bankR != null ? bankR.name : "none")} submesh {bankSub} '{(bankOld != null ? bankOld.name : "?")}', {bankUvPerM:0.000} UV a metre\n");
                    }
                    var tileCopies = new Dictionary<string, Material>();
                    Material TileCopy(Material src, string tile, float uvPerTile)
                    {
                        string key = src.name + "|" + tile;
                        if (tileCopies.TryGetValue(key, out var m)) return m;
                        string tp = PSXRacingBuilder.PlantDir + "/Textures/" + tile + "_overhaul1_hd";
                        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp + ".png");
                        m = new Material(src) { name = src.name + "_" + tile };
                        if (tex != null) { m.mainTexture = tex; m.mainTextureScale = new Vector2(uvPerTile, uvPerTile); m.color = Color.white; }
                        var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(tp + "_normal.png");
                        if (nt != null && m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", nt);
                        if (tex == null) log.Append("  no tile " + tile + "\n");
                        return tileCopies[key] = m;
                    }
                    void Grounds(bool on, bool fall)
                    {
                        foreach (var (r, i, old) in groundSlots)
                        {
                            var ms = r.sharedMaterials;
                            ms[i] = on ? TileCopy(old, fall ? "PiedmontDormant" : "PiedmontSummer", 12f) : old;   // (fall: the dry verge)
                            r.sharedMaterials = ms;
                        }
                        if (bankR != null && bankOld != null)
                        {
                            var ms = bankR.sharedMaterials;
                            ms[bankSub] = on ? TileCopy(bankOld, fall ? "BankFall" : "BankSummer", bankUvPerM > 0f ? 1f / (2f * bankUvPerM) : 1f) : bankOld;
                            bankR.sharedMaterials = ms;
                        }
                    }

                    // ---- the eyes ----
                    var shots = new List<PlantShot>();
                    var laneRot = Quaternion.LookRotation(Quaternion.AngleAxis(14f * bs, Vector3.up) * f + Vector3.up * 0.02f);
                    foreach (var (low, fall) in new[] { (false, false), (true, false), (false, true) })
                        shots.Add(new PlantShot { name = "lane", eye = eye, rot = laneRot, low = low, fall = fall });
                    void Block(string name, float along, float lat, float h, bool both, params float[] dists)
                    {
                        Road(along, out var co, out var cr);
                        var c = co + cr * bs * (edgeLat + lat); c.y = G(c) + h;
                        float eyeLat = Vector3.Dot(eye - o, right);
                        foreach (float d in dists)
                        {
                            Vector3 e2;
                            if (d <= 4f) { Road(along - d, out var ro, out var rr); e2 = ro + rr * bs * (edgeLat - 0.6f); e2.y = G(e2) + 1.2f; }
                            else { float latDiff = Mathf.Abs(bs * (edgeLat + lat) - eyeLat); float bk = Mathf.Sqrt(Mathf.Max(1f, d * d - latDiff * latDiff)); Road(along - bk, out var ro, out var rr); e2 = ro + rr * eyeLat; e2.y = G(e2) + 1.15f; }
                            var rot = Quaternion.LookRotation(c - e2);
                            shots.Add(new PlantShot { name = $"{name}_{d:0}m", eye = e2, rot = rot, fov = 55f });
                            if (both) shots.Add(new PlantShot { name = $"{name}_{d:0}m", eye = e2, rot = rot, fov = 55f, fall = true });
                        }
                    }
                    Block("verge", 20f, back - 1f, 0.3f, true, 3f, 10f);
                    if (city)
                    {
                        Block("lawn", 60f, 3.5f, 0f, false, 3f, 30f);
                        // the lawn's repeats along 200 m: a raised eye down the verge
                        Road(0f, out var ro0, out var rr0); var hi = ro0 + rr0 * (edgeLat + 1f) + Vector3.up * 3.5f; hi.y = G(hi) + 3.5f;
                        Road(200f, out var ro1, out var rr1); var far = ro1 + rr1 * (edgeLat + 4f); far.y = G(far);
                        shots.Add(new PlantShot { name = "lawn_200m", eye = hi, rot = Quaternion.LookRotation(far - hi), fov = 55f });
                        Block("shrubs", 15f, shrubLat + 1f, 1f, true, 10f, 30f);
                        Block("myrtle", 76f, 5.5f, 2.2f, true, 10f);
                    }
                    else
                    {
                        Block("ferns", 15f, 1.6f, 0.3f, true, 3f, 10f);
                        Block("rosebay_laurel", 70f, shrubLat, 1.3f, true, 10f);
                        Block("saplings", 43f, shrubLat + 1f, 1.4f, true, 10f);
                        Block("shrubs", 15f, shrubLat + 1f, 1f, true, 10f);
                    }

                    // ---- the light, the modes and the frames ----
                    string[] modes = city ? new[] { "now", "new" } : new[] { "now", "r1", "matched", "bank" };
                    foreach (var sh in shots)
                    {
                        int season = sh.fall ? (int)Season.Fall : (int)Season.Summer;
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(sh.low ? TimeOfDay.Sunset : TimeOfDay.Noon, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(false);
                        if (city) SetDress(dressing, world, season); else if (dressing != null) dressing.Apply(season);
                        if (mt != null) mt.Flush();
                        string tag = (sh.low ? "low" : "noon") + "_" + (sh.fall ? "fall" : "summer");
                        foreach (var mode in modes)
                        {
                            bool on = mode != "now";
                            rootGo.SetActive(on);
                            Grounds(mode == "new" || mode == "bank", sh.fall);
                            if (on)
                                foreach (var (r, slot, group) in leafSlots)
                                {
                                    var m = r.sharedMaterials;
                                    var lm = PSXRacingBuilder.PlantLeafMatFor(group, sh.fall ? "Fall" : "Summer", mode == "matched" || mode == "bank");
                                    if (lm != null) { m[slot] = lm; r.sharedMaterials = m; }
                                }
                            float fov0 = cam.fieldOfView; if (sh.fov > 0f) cam.fieldOfView = sh.fov;
                            cam.transform.SetPositionAndRotation(sh.eye, sh.rot);
                            SunShadows.RenderFor(cam);
                            MeshForest.MeshTreesOn = true;
                            if (mt != null) mt.Forest.DrawNow(cam); else if (forest != null) forest.DrawNow(cam);
                            string fn = $"plants1217/r2_{place}_{sh.name}_{tag}_{mode}";
                            PSXScreenshotTool.ShotAs(cam, fn, sh.eye, sh.rot);
                            cam.fieldOfView = fov0;
                            ToJpg(Path.Combine(root, "Screenshots", fn + ".png"));
                        }
                    }
                    Grounds(false, false);
                    rootGo.SetActive(true);
                    long tris = 0; foreach (var mf in rootGo.GetComponentsInChildren<MeshFilter>()) if (mf.name.EndsWith("LOD0")) for (int s2 = 0; s2 < mf.sharedMesh.subMeshCount; s2++) tris += mf.sharedMesh.GetIndexCount(s2) / 3;
                    log.Append($"  LOD0 triangles of all {planted} plants: {tris / 1e6:0.00} M (an upper bound; the LOD groups draw less); {groundSlots.Count} ground slots\n");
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

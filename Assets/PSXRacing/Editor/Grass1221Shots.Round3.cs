using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GRASS-1221 round 3, one job: the city on the PC quality level - the lawn near the car OLD | NEW (as round 2) | SHARP
    /// (the sheet anisotropic 16, trilinear) from the driver's eye and 0.5 m up; medians with grass cards found by data, OLD
    /// (cards) | NEW (his models); open grass over 100 m; the cost and the sheet's memory. Then a stage (PSX_G1221_STAGEID,
    /// default GillespieGap) built OLD and NEW by this same code, summer and spring.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGrass1221b
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunGrass1221b()
        {
            g21log = new System.Text.StringBuilder("GRASS-1221 round 3 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            g21root = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(g21root, "Screenshots", "grass1221"));
            int code = 0;
            System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
            int pc = System.Array.IndexOf(QualitySettings.names, "PC");
            if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            g21log.Append($"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, aniso {QualitySettings.anisotropicFiltering}\n");
            if (System.Environment.GetEnvironmentVariable("PSX_G1221_CITY") != "0")
            {
                try { Grass1221City3(); }
                catch (System.Exception ex) { g21log.Append("CITY EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
                G21Save();
            }
            if (System.Environment.GetEnvironmentVariable("PSX_G1221_STAGE") != "0")
            {
                try { Grass1221Stage3(); }
                catch (System.Exception ex) { g21log.Append("STAGE EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            }
            G21Save();
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Grass1221City3()
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
            var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
            TexturePrefs.Enhanced = true;
            var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
            var sun = NightLookShots.FindSun();
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            CityMeshTrees.ModelsForCards = true; CityMeshTrees.RealVerge = true; CityMeshTrees.VergeMedians = false;
            var mt = CityMeshTrees.EnsureFor(world);
            var big = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/StoreAssets/OE/Grass/Grass01_BigUV.png");
            if (big == null) throw new System.Exception("no Grass01_BigUV");
            int aniso0 = big.anisoLevel; var filt0 = big.filterMode;
            g21log.Append($"sheet: {big.width} px, {big.format}, filter {filt0}, aniso {aniso0}, mips {big.mipmapCount}; runtime memory {UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(big) / 1048576.0:0.0} MB\n");
            var copies = new Dictionary<string, Material>();
            string cur = "old";
            Material Mode(Material src, string mode)
            {
                if (mode == "old") return src;
                bool wuv = cur == "world";
                string k = src.name + "|lawn" + (wuv ? "w" : "");
                if (!copies.TryGetValue(k, out var m)) copies[k] = m = PSXRacingBuilder.LawnCopy(src, 3.25f, 6.7f, wuv);
                return m ?? src;
            }
            void Sheet(string mode)
            {
                bool sharp = mode == "sharp" || mode == "world";
                big.anisoLevel = sharp ? 16 : aniso0; big.filterMode = sharp ? FilterMode.Trilinear : filt0;
            }
            void Shot(string tag, Vector3 eye, Quaternion rot, float fov, string mode, bool medNew = false)
            {
                Sheet(mode); cur = mode;
                G21CityShot(cam, world, mt, dressing, globals, sun, eye, rot, fov, tag, mode == "old" ? "old" : "new", Mode, medNew);
                // (G21CityShot names by its mode: "new" here; rename the sharp file)
                if (mode != "old" && mode != "new")
                {
                    string a = Path.Combine(g21root, "Screenshots", "grass1221", "city_" + tag + "_new.jpg"), b = Path.Combine(g21root, "Screenshots", "grass1221", "city_" + tag + "_" + mode + ".jpg");
                    if (File.Exists(b)) File.Delete(b);
                    if (File.Exists(a)) File.Move(a, b);
                }
            }
            (Vector3 c, Vector3 fwd, Vector3 right, float half) At(CityMap.Edge e, float s)
            {
                var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
                var fwd = new Vector3(t2.x, 0f, t2.y).normalized;
                return (new Vector3(p0.x, e.YAt(s), p0.y), fwd, Vector3.Cross(Vector3.up, fwd), e.width * 0.5f);
            }

            // 1) NEAR THE CAR: Lombardy Circle's right-hand lawn and I-485's verge, driver's eye and 0.5 m up, marker 3 m off
            var near = new List<(string, CityMap.Edge, float)>();
            if (Snap(map, LL(35.1966, -80.8400), "Queens", out var e1, out var s1, out _)) near.Add(("near_lawn", e1, s1));
            if (WdSnapFreeway(map, LL(35.1650, -80.9720), out var e2, out var s2, out _)) near.Add(("near_verge", e2, s2));
            foreach (var (tag, e, s) in near)
            {
                var (c, fwd, right, half) = At(e, s);
                world.EnsureRing(c, 2); if (mt != null) mt.Flush();
                var eye = c + right * Mathf.Max(0f, half - 1.8f); eye.y = G21Ground(eye) + 1.15f;
                var foot = c + fwd * 5f + right * (half + 1.6f); foot.y = G21Ground(foot);
                G21Marker(foot, fwd);
                var look = foot + Vector3.up * 0.3f;
                var low = c + right * (half + 0.4f) + fwd * 1.5f; low.y = G21Ground(low) + 0.5f;
                foreach (string mode in new[] { "old", "sharp", "world" })
                {
                    Shot(tag + "_eye", eye, Quaternion.LookRotation(look - eye), 55f, mode);
                    Shot(tag + "_low50cm", low, Quaternion.LookRotation(foot + Vector3.up * 0.1f - low), 60f, mode);
                }
            }

            // 2) MEDIANS WITH GRASS CARDS, found by data: the first places along these roads whose MedianPlants hold fescue /
            // switchgrass cards (atlas cells 0, 1)
            int found = 0;
            // candidates: divided roads by name, a few edges spread along each (the map's own edges, not guessed coordinates)
            var cands = new List<(string road, CityMap.Edge e, float s)>();
            foreach (var road in new[] { "Harris", "Independence", "Johnston", "Providence", "Tryon", "Albemarle", "Brookshire", "Fairview", "Rea Road", "Sardis" })
            {
                var es = new List<CityMap.Edge>();
                foreach (var ed in map.edges) if (ed.name != null && ed.cls >= 2 && ed.length > 60f && ed.name.IndexOf(road, System.StringComparison.OrdinalIgnoreCase) >= 0 && CityMeshes.IslandMedianSide(map, ed)) es.Add(ed);
                g21log.Append($"  median candidates {road}: {es.Count} edges with an island median\n");
                for (int q = 0; q < es.Count && q < 40; q += Mathf.Max(1, es.Count / 4)) cands.Add((road, es[q], es[q].length * 0.5f));
            }
            foreach (var (road, em, sm) in cands)
            {
                if (found >= 2) break;
                var (c, fwd, right, half) = At(em, sm);
                world.EnsureRing(c, 2); if (mt != null) { CityMeshTrees.VergeMedians = false; mt.Flush(); }
                Vector3 best = Vector3.zero; float bd = 1e9f;
                foreach (Transform tile in world.transform)
                {
                    var mp = tile.Find("MedianPlants"); var mf = mp != null ? mp.GetComponent<MeshFilter>() : null;
                    var mesh = mf != null ? mf.sharedMesh : null;
                    if (mesh == null || !mesh.isReadable) continue;
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); mesh.GetVertices(v); mesh.GetUVs(0, uv);
                    var tri = mesh.triangles;
                    for (int q = 0; q + 3 < v.Count && uv.Count == v.Count; q += 4)
                    {
                        var u = (uv[q] + uv[q + 2]) * 0.5f;
                        if (!(u.y > 0.5f && u.x < 0.5f)) continue;
                        var w = mp.TransformPoint((v[q] + v[q + 3]) * 0.5f);
                        float d = (w - c).sqrMagnitude;
                        if (d < bd) { bd = d; best = w; }
                    }
                }
                if (bd > 400f * 400f) { g21log.Append($"  median {road} ({em.name}): no grass cards within 400 m\n"); continue; }
                // the eye on the nearest carriageway to the card, looking at it from 9 m back along the road
                if (!map.NearestRoadPoint(new Vector2(best.x, best.z), 60f, false, out int ei, out float es, out _)) continue;
                var (rc, rf, rr, rh) = At(map.edges[ei], es);
                world.EnsureRing(rc, 2); if (mt != null) mt.Flush();
                var eye = rc - rf * 9f; eye.y = G21Ground(eye) + 1.15f;
                var foot = best + rf * 1.2f; foot.y = G21Ground(foot);
                G21Marker(foot, rf);
                var rot = Quaternion.LookRotation(best + Vector3.up * 0.4f - eye);
                string tag = "median_" + road.ToLower();
                g21log.Append($"  {tag}: {em.name}, grass card at {best} ({Mathf.Sqrt(bd):0} m from the snap), eye on {map.edges[ei].name}\n");
                foreach (string mode in new[] { "old", "world" })
                {
                    Shot(tag, eye, rot, 55f, mode, mode != "old");
                    g21log.Append($"    {mode}: his grass plants {(mt != null ? mt.VergePlants : 0)}\n");
                }
                CityMeshTrees.VergeMedians = false;
                found++;
            }
            if (g21marker != null) Object.DestroyImmediate(g21marker);

            // 3) OPEN GRASS OVER 100 m: parks and fields beside these roads, from the lane, 35 deg to the side and 15 deg (far)
            foreach (var (tag, road, lat, lon) in new[] { ("open_billygraham", "Billy Graham", 35.2010, -80.9300), ("open_birmingham", "Birmingham", 35.2200, -80.9400),
                                                        ("open_parkroadpark", "Park Road", 35.1450, -80.8470), ("open_kings", "Kings", 35.2050, -80.8370) })
            {
                if (!Snap(map, LL(lat, lon), road, out var eo, out var so, out bool named)) continue;
                var (c, fwd, right, half) = At(eo, so);
                g21log.Append($"  {tag}: {eo.name} (named {named})\n");
                world.EnsureRing(c, 3); if (mt != null) mt.Flush();
                foreach (int side in new[] { 1, -1 })
                {
                    var eye = c + right * side * Mathf.Max(0f, half - 1.8f); eye.y = G21Ground(eye) + 1.15f;
                    var d35 = Quaternion.AngleAxis(side * 35f, Vector3.up) * fwd; var d15 = Quaternion.AngleAxis(side * 15f, Vector3.up) * fwd;
                    foreach (string mode in new[] { "old", "world" })
                    {
                        Shot(tag + (side > 0 ? "_R35" : "_L35"), eye, Quaternion.LookRotation(d35 + Vector3.down * 0.06f), 55f, mode);
                        Shot(tag + (side > 0 ? "_R15far" : "_L15far"), eye, Quaternion.LookRotation(d15 + Vector3.down * 0.02f), 40f, mode);
                    }
                }
            }

            // 4) COST at I-485's lane: old / sharp interleaved three times, 30 frames each
            if (near.Count > 1)
            {
                var (c, fwd, right, half) = At(near[1].Item2, near[1].Item3);
                world.EnsureRing(c, 3); if (mt != null) mt.Flush();
                var eye = c + right * Mathf.Max(0f, half - 1.8f); eye.y = G21Ground(eye) + 1.15f;
                var rot = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * fwd + Vector3.up * 0.03f);
                var res = new List<string>();
                foreach (string mode in new[] { "old", "world", "old", "world", "old", "world" })
                {
                    Sheet(mode); cur = mode; g21orig.Clear(); G21Swap(world, mode == "old" ? "old" : "new", Mode);
                    cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = 55f;
                    res.Add($"{mode} {G21Time(cam, () => { if (mt != null) mt.Forest.DrawNow(cam); }, 30):0.00}");
                    G21Swap(world, "old", Mode);
                }
                g21log.Append("COST city I-485 lane, PC quality (1920x1080 render + read-back, editor, ms/frame): " + string.Join(", ", res) + "\n");
            }
            Sheet("old");
            world.DropAll();
        }

        static void Grass1221Stage3()
        {
            string id = System.Environment.GetEnvironmentVariable("PSX_G1221_STAGEID");
            if (string.IsNullOrEmpty(id)) id = "GillespieGap";
            TrackCatalog.TrackDef sd = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == id) sd = d;
            if (sd == null) { g21log.Append("no stage " + id + "\n"); return; }
            foreach (string mode in new[] { "old", "new" })
            {
                System.Environment.SetEnvironmentVariable("PSX_STAGE_GRASSREAL", mode == "new" ? "1" : "0");
                var t0 = System.DateTime.Now;
                typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                PSXRacingBuilder.BuildOneForLab(sd);
                g21log.Append($"stage {id} {mode} built in {(System.DateTime.Now - t0).TotalMinutes:0.0} min\n");
                string bl = Path.Combine(g21root, "PSXRacing_lab_build_log.txt");
                if (File.Exists(bl)) foreach (var l in File.ReadAllLines(bl)) if (l.Contains("Stage grass at real size") || l.Contains("verge")) g21log.Append("  build: " + l.Trim() + "\n");
                G21Save();
                if (!PSXScreenshotTool.Open(sd, out var cam, out _)) { g21log.Append("no scene " + id + "\n"); return; }
                var output = Object.FindFirstObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                int noon = 0;
                for (int h = 0; h < TimeOfDay.Count; h++) if (TimeOfDay.At(h).name.ToLower() == "noon") noon = h;
                var dressing = Object.FindAnyObjectByType<SeasonDress>();
                var mf = Object.FindFirstObjectByType<MeshForest>();
                var path = Object.FindFirstObjectByType<TrackPath>();
                if (path == null || path.Count < 10) { g21log.Append("no path\n"); return; }
                foreach (var (dress, dn) in new[] { ((int)Season.Summer, "summer"), ((int)Season.Spring, "spring") })
                {
                    if (dressing != null) dressing.Apply(dress);
                    if (sun != null) TimeOfDay.Apply(noon, sun);
                    int k = 0;
                    foreach (float frac in new[] { 0.15f, 0.38f, 0.62f, 0.85f })
                    {
                        int i = Mathf.Clamp(Mathf.RoundToInt(frac * path.Count), 1, path.Count - 2);
                        Vector3 at = path.GetPoint(i), fwd = path.GetPoint(i + 1) - path.GetPoint(i - 1); fwd.y = 0f; fwd.Normalize();
                        var right = Vector3.Cross(Vector3.up, fwd).normalized;
                        float half = path.roadWidth * 0.5f;
                        foreach (int side in new[] { 1, -1 })
                        {
                            var eye = at + right * side * (half * 0.5f); eye.y = G21Ground(eye) + 1.15f;
                            var foot = at + fwd * 7f + right * side * (half + 1.5f); foot.y = G21Ground(foot);
                            var look = at + fwd * 12f + right * side * (half + 3f); look.y = G21Ground(look) + 0.3f;
                            var rot = Quaternion.LookRotation(look - eye);
                            G21Marker(foot, fwd);
                            cam.fieldOfView = 55f;
                            cam.transform.SetPositionAndRotation(eye, rot);
                            if (mf != null) mf.DrawNow(cam);
                            string fn = $"grass1221/stage_{id}_{dn}_{k}{(side > 0 ? "R" : "L")}_{mode}";
                            PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                            ToJpg(Path.Combine(g21root, "Screenshots", fn + ".png"));
                            if (k == 1 && side > 0 && dn == "summer")
                            {
                                if (g21marker != null) g21marker.SetActive(false);
                                var laneRot = Quaternion.LookRotation(fwd + Vector3.down * 0.03f);
                                cam.transform.SetPositionAndRotation(eye, laneRot);
                                double a = G21Time(cam, () => { if (mf != null) mf.DrawNow(cam); }, 30), b = G21Time(cam, () => { if (mf != null) mf.DrawNow(cam); }, 30);
                                g21log.Append($"COST stage {id} {mode} wp {i} lane (1920x1080, editor, ms/frame): {a:0.00} / {b:0.00}\n");
                            }
                        }
                        k++;
                    }
                }
                if (g21marker != null) Object.DestroyImmediate(g21marker);
                g21log.Append($"stage {id} {mode}: shot\n");
                G21Save();
            }
            System.Environment.SetEnvironmentVariable("PSX_STAGE_GRASSREAL", null);
        }
    }
}

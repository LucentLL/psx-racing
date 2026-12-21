using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GRASS-1221's one job: Charlotte OLD | NEW (4 m) | NEW (3.25 m) lawn at five places, both sides of the road, with a 1 m
    /// marker; the medians' grass cards OLD | his models; a long look down the I-485 verge for the repeat grid; the frame cost
    /// OLD v NEW interleaved. Then Lake Lure: the scene as it is (OLD), built again with PSX_STAGE_GRASSREAL=1 (NEW), the
    /// shoulder at three stations with the marker, and the cost at one.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGrass1221     (PSX_G1221_STAGE=0: the city only)
    /// Output: Screenshots/grass1221/*.jpg, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        static StringBuilder g21log;
        static string g21root;
        static GameObject g21marker;

        public static void RunGrass1221()
        {
            g21log = new StringBuilder("GRASS-1221 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            g21root = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(g21root, "Screenshots", "grass1221"));
            int code = 0;
            System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
            try { Grass1221City(); }
            catch (System.Exception ex) { g21log.Append("CITY EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            G21Save();
            if (System.Environment.GetEnvironmentVariable("PSX_G1221_STAGE") != "0")
            {
                try { Grass1221Stage(); }
                catch (System.Exception ex) { g21log.Append("STAGE EXCEPTION " + ex + "\n"); Debug.LogException(ex); code = 1; }
            }
            G21Save();
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void G21Save() => File.WriteAllText(Path.Combine(g21root, "Screenshots", "grass1221", "log.txt"), g21log.ToString());

        static float G21Ground(Vector3 p)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 60f, Vector3.down, 140f))
                if (h.collider != null && !(h.collider is CapsuleCollider) && h.collider.attachedRigidbody == null && h.point.y > best) best = h.point.y;
            return float.IsNegativeInfinity(best) ? p.y : best;
        }

        /// <summary>A 1 m post (red and white 10 cm bands) and a 1 m white bar on the ground beside it, at <paramref name="foot"/>.</summary>
        static void G21Marker(Vector3 foot, Vector3 along)
        {
            if (g21marker != null) Object.DestroyImmediate(g21marker);
            g21marker = new GameObject("Grass1221_Marker");
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var red = new Material(sh); red.SetColor("_BaseColor", new Color(0.85f, 0.05f, 0.05f));
            var white = new Material(sh); white.SetColor("_BaseColor", Color.white);
            for (int i = 0; i < 10; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(c.GetComponent<Collider>());
                c.transform.SetParent(g21marker.transform);
                c.transform.position = foot + Vector3.up * (0.05f + 0.1f * i);
                c.transform.localScale = new Vector3(0.05f, 0.1f, 0.05f);
                c.GetComponent<Renderer>().sharedMaterial = (i & 1) == 0 ? red : white;
            }
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(bar.GetComponent<Collider>());
            bar.transform.SetParent(g21marker.transform);
            along.y = 0f; along.Normalize();
            bar.transform.position = foot + along * 0.55f + Vector3.up * 0.02f;
            bar.transform.rotation = Quaternion.LookRotation(along);
            bar.transform.localScale = new Vector3(0.04f, 0.04f, 1f);
            bar.GetComponent<Renderer>().sharedMaterial = white;
        }

        static double G21Time(Camera cam, System.Action before, int frames)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var old = cam.targetTexture; cam.targetTexture = rt;
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var sw = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < frames + 2; i++)
            {
                if (i == 2) sw.Start();
                before?.Invoke();
                cam.Render();
                RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); px.Apply(); RenderTexture.active = null;
            }
            sw.Stop();
            cam.targetTexture = old; Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            return sw.Elapsed.TotalMilliseconds / frames;
        }

        static void Grass1221City()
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
            g21log.Append($"city: kit holds his grass {CityMeshTrees.RealVergeBuilt}; BigUV {(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/StoreAssets/OE/Grass/Grass01_BigUV.png") != null)}\n");
            var copies = new Dictionary<string, Material>();
            Material Mode(Material src, string mode)
            {
                if (mode == "old") return src;
                string k = src.name + "|" + mode;
                if (!copies.TryGetValue(k, out var m)) copies[k] = m = PSXRacingBuilder.LawnCopy(src, mode == "new4" ? 4f : 3.25f, 6.7f);
                return m ?? src;
            }
            var places = new List<(string name, Vector3 eye, Vector3 fwd, Vector3 right, float halfW)>();
            void Add(string name, double lat, double lon, string road, bool freeway)
            {
                CityMap.Edge e; float s;
                bool ok = freeway ? WdSnapFreeway(map, LL(lat, lon), out e, out s, out _) : Snap(map, LL(lat, lon), road, out e, out s, out _);
                if (!ok || e == null) { g21log.Append($"  {name}: no road\n"); return; }
                var p0 = e.PointAt(s); var t2 = e.TangentAt(s);
                var fwd = new Vector3(t2.x, 0f, t2.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var c = new Vector3(p0.x, e.YAt(s), p0.y);
                places.Add((name, c, fwd, right, e.width * 0.5f));
                g21log.Append($"  {name}: {e.name} (cls {e.cls}, {e.width:0.0} m) at {c}\n");
            }
            Add("verge_i485", 35.1650, -80.9720, null, true);
            Add("lawn_queens", 35.1966, -80.8400, "Queens", false);
            Add("park_freedom", 35.1880, -80.8435, "East Boulevard", false);
            Add("field_wilkinson", 35.2215, -80.9300, "Wilkinson", false);
            Add("lawn_sharon", 35.1690, -80.8270, "Sharon", false);
            foreach (var pl in places)
            {
                world.EnsureRing(pl.eye, 2); world.EnsureRing(pl.eye + pl.fwd * 60f, 1); if (mt != null) mt.Flush();
                foreach (int side in new[] { 1, -1 })
                {
                    // the lane's eye, 1.8 m in from the edge on that side; the marker 2.5 m off the edge, 9 m ahead
                    var eye = pl.eye + pl.right * side * Mathf.Max(0f, pl.halfW - 1.8f); eye.y = G21Ground(eye) + 1.15f;
                    var foot = pl.eye + pl.fwd * 9f + pl.right * side * (pl.halfW + 2.5f); foot.y = G21Ground(foot);
                    var look = pl.eye + pl.fwd * 14f + pl.right * side * (pl.halfW + 4f); look.y = G21Ground(look) + 0.2f;
                    var rot = Quaternion.LookRotation(look - eye);
                    bool median = pl.name.StartsWith("verge") && side < 0;
                    string tag = pl.name + (median ? "_median" : side > 0 ? "_right" : "_left");
                    G21Marker(foot, pl.fwd);
                    foreach (string mode in new[] { "old", "new4", "new3" })
                        G21CityShot(cam, world, mt, dressing, globals, sun, eye, rot, 55f, tag, mode, Mode, median);
                }
            }
            if (g21marker != null) Object.DestroyImmediate(g21marker);
            // the grid: down the I-485 verge, low and from 4 m up
            if (places.Count > 0 && places[0].name == "verge_i485")
            {
                var pl = places[0];
                var eye = pl.eye + pl.right * (pl.halfW + 1.0f); eye.y = G21Ground(eye) + 1.15f;
                var low = Quaternion.LookRotation(pl.fwd * 40f + pl.right * 5f + Vector3.down * 1.0f);
                var eye4 = eye + Vector3.up * 3f;
                var high = Quaternion.LookRotation(pl.fwd * 32f + pl.right * 6f + Vector3.down * 4.0f);
                foreach (string mode in new[] { "old", "new4", "new3" })
                {
                    G21CityShot(cam, world, mt, dressing, globals, sun, eye, low, 45f, "grid_low", mode, Mode, false);
                    G21CityShot(cam, world, mt, dressing, globals, sun, eye4, high, 45f, "grid_4m", mode, Mode, false);
                }
                // the cost: the lane at I-485, OLD / NEW4 interleaved twice
                var laneEye = pl.eye + pl.right * Mathf.Max(0f, pl.halfW - 1.8f); laneEye.y = G21Ground(laneEye) + 1.15f;
                var laneRot = Quaternion.LookRotation(Quaternion.AngleAxis(14f, Vector3.up) * pl.fwd + Vector3.up * 0.03f);
                var res = new List<string>();
                foreach (string mode in new[] { "old", "new4", "old", "new4" })
                {
                    G21Swap(world, mode, Mode);
                    cam.transform.SetPositionAndRotation(laneEye, laneRot); cam.fieldOfView = 55f;
                    double ms = G21Time(cam, () => { if (mt != null) mt.Forest.DrawNow(cam); }, 20);
                    res.Add($"{mode} {ms:0.00}");
                }
                G21Swap(world, "old", Mode);
                g21log.Append("COST city I-485 lane (1920x1080 render + read-back, editor, ms/frame): " + string.Join(", ", res) + "\n");
            }
            CityMeshTrees.VergeMedians = false;
            world.DropAll();
        }

        static readonly Dictionary<Renderer, Material[]> g21orig = new Dictionary<Renderer, Material[]>();
        static void G21Swap(CityWorld world, string mode, System.Func<Material, string, Material> to)
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!g21orig.TryGetValue(r, out var orig))
                {
                    var ms0 = r.sharedMaterials; bool has = false;
                    foreach (var m in ms0) if (m != null && m.name.StartsWith("CityGround") && !m.name.Contains("Snow") && !m.name.Contains("_lawn")) has = true;
                    if (!has) continue;
                    g21orig[r] = orig = ms0;
                }
                var ms = (Material[])orig.Clone();
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && ms[i].name.StartsWith("CityGround") && !ms[i].name.Contains("Snow")) ms[i] = to(ms[i], mode);
                r.sharedMaterials = ms;
            }
        }

        static void G21CityShot(Camera cam, CityWorld world, CityMeshTrees mt, SeasonDress dressing, PSXGlobals globals, Light sun,
                                Vector3 eye, Quaternion rot, float fov, string tag, string mode, System.Func<Material, string, Material> to, bool median)
        {
            RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
            if (globals != null) globals.Apply();
            NightGlow.PreviewAll(false);
            g21orig.Clear();
            SetDress(dressing, world, (int)Season.Summer);
            bool medNew = median && mode != "old";
            if (CityMeshTrees.VergeMedians != medNew) CityMeshTrees.VergeMedians = medNew;
            if (mt != null) mt.Flush();
            G21Swap(world, mode, to);
            float fov0 = cam.fieldOfView; cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, rot);
            SunShadows.RenderFor(cam);
            if (mt != null) { MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam); }
            string fn = $"grass1221/city_{tag}_{mode}";
            PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
            ToJpg(Path.Combine(g21root, "Screenshots", fn + ".png"));
            cam.fieldOfView = fov0;
            G21Swap(world, "old", to);
        }

        // ---- the stage ----
        static void Grass1221Stage()
        {
            string id = System.Environment.GetEnvironmentVariable("PSX_G1221_STAGEID");
            if (string.IsNullOrEmpty(id)) id = "LakeLure";
            TrackCatalog.TrackDef sd = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == id) sd = d;
            if (sd == null) { g21log.Append("no stage " + id + "\n"); return; }
            foreach (string mode in new[] { "old", "new" })
            {
                if (mode == "new")
                {
                    System.Environment.SetEnvironmentVariable("PSX_STAGE_GRASSREAL", "1");
                    var t0 = System.DateTime.Now;
                    typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                    PSXRacingBuilder.BuildOneForLab(sd);
                    g21log.Append($"stage NEW built in {(System.DateTime.Now - t0).TotalMinutes:0.0} min\n");
                    string bl = Path.Combine(g21root, "PSXRacing_lab_build_log.txt");
                    if (File.Exists(bl)) foreach (var l in File.ReadAllLines(bl)) if (l.Contains("Stage grass at real size") || l.Contains("forest floor")) g21log.Append("  build: " + l.Trim() + "\n");
                    G21Save();
                }
                if (!PSXScreenshotTool.Open(sd, out var cam, out _)) { g21log.Append("no scene " + id + "\n"); return; }
                var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                int noon = 0;
                for (int h = 0; h < TimeOfDay.Count; h++) if (TimeOfDay.At(h).name.ToLower() == "noon") noon = h;
                if (sun != null) TimeOfDay.Apply(noon, sun);
                var mf = Object.FindFirstObjectByType<MeshForest>();
                var path = Object.FindFirstObjectByType<TrackPath>();
                if (path == null || path.Count < 10) { g21log.Append("no path\n"); return; }
                int k = 0;
                foreach (float frac in new[] { 0.18f, 0.42f, 0.66f, 0.85f })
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
                        string fn = $"grass1221/stage_{id}_{k}{(side > 0 ? "R" : "L")}_{mode}";
                        PSXScreenshotTool.ShotAs(cam, fn, eye, rot);
                        ToJpg(Path.Combine(g21root, "Screenshots", fn + ".png"));
                        if (k == 1 && side > 0)
                        {
                            if (g21marker != null) g21marker.SetActive(false);
                            var laneRot = Quaternion.LookRotation(fwd + Vector3.down * 0.03f);
                            cam.transform.SetPositionAndRotation(eye, laneRot);
                            double a = G21Time(cam, () => { if (mf != null) mf.DrawNow(cam); }, 20), b = G21Time(cam, () => { if (mf != null) mf.DrawNow(cam); }, 20);
                            g21log.Append($"COST stage {id} {mode} wp {i} lane (1920x1080, editor, ms/frame): {a:0.00} / {b:0.00}\n");
                        }
                    }
                    k++;
                }
                if (g21marker != null) Object.DestroyImmediate(g21marker);
                g21log.Append($"stage {mode}: shot\n");
                G21Save();
            }
            System.Environment.SetEnvironmentVariable("PSX_STAGE_GRASSREAL", null);
        }
    }
}

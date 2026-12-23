using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MOUNTAIN TOWNS IN THE PC'S PICTURE (bldgmtn, 2026-12-21 evening). One batch job: each pass sets its switches, builds the
    /// stage (PSX_LAB_BUNDLE=1) and takes its frames as the PC shows them (SP/fleet56/PC_LOOK.md): the HD tier over ENHANCED,
    /// the mesh forest drawn (no crossed cards), the PC's occlusion and sun shadows, the display pass at 8 bits with its
    /// anti-aliasing. No car stands in the frame. From where the player's camera can be: the chase camera at each T2_STATIONS metre,
    /// and the driver's eye (1.15 m over the lane) turned T2_SIDE "m:yaw" degrees to the roadside.
    ///   Env: T2_OUT, T2_PASSES "old|A=0;new|A=1" (comma between switches), TS_STAGES (LakeLure), T2_HOURS "name:hour:dress,.."
    ///   (TimeOfDay's numbers; dress 0 winter .. 3 fall), T2_ST_(name) / T2_SD_(name) a set's own spots ("-" none), T2_W, T2_H,
    ///   T2_HDIMPORT=1 (TextureHDTool.Import first), T2_NOBUILD=1, TS_CARS=1 (leave the cars in), TS_LIGHTS=0 (without the player's own
    ///   headlights at dusk and night, as before 12-22). A pass may have its own T2_HOURS, T2_ST_.. in T2_PASSES (+ between the parts of a list).
    ///   Unity -batchmode -quit -buildTarget StandaloneWindows64 -executeMethod PSXRacing.EditorTools.TownShots.Run
    ///   RunAndPlay: the same, then both towns in one scene (PSX_STAGETOWN3=both) in play mode for the frame cost (Town3Play; without -quit).
    /// Report: T2_OUT/townshots.txt (its TIER line proves the tier).
    /// </summary>
    public static class TownShots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static readonly StringBuilder rep = new StringBuilder();
        static string outDir;
        static string Env(string k, string d = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static float F(string s) => float.Parse(s.Trim(), Ci);
        static void Say(string s)
        {
            rep.AppendLine(DateTime.Now.ToString("HH:mm:ss ") + s); Debug.Log("[TownShots] " + s);
            try { File.WriteAllText(Path.Combine(outDir, "townshots.txt"), rep.ToString()); } catch { }
        }

        static TrackCatalog.TrackDef Def(string id)
        {
            foreach (var d in TrackCatalog.Scened) if (d.id == id) return d;
            foreach (var d in TrackCatalog.HeldBack) if (d.id == id) return d;
            return null;
        }

        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            outDir = Env("T2_OUT", Path.Combine(root, "TownShots")); Directory.CreateDirectory(outDir); rep.Length = 0;
            try
            {
                if (Env("T2_CONFIG") == "1") Say($"Lake Lure art importers set as a full build sets them: {PSXRacingBuilder.Town2ConfigureLureImporters()} changed");
                if (Env("T2_HDIMPORT") == "1") Import();
                foreach (var pass in Env("T2_PASSES", "now|").Split(';'))
                {
                    if (pass.Trim().Length == 0) continue;
                    var parts = pass.Split('|'); string name = parts[0].Trim();
                    if (parts.Length > 1)
                        foreach (var kv in parts[1].Split(','))
                        {
                            int eq = kv.IndexOf('='); if (eq <= 0) continue;
                            string v = kv.Substring(eq + 1).Trim().Replace('+', ',');   // (a list of a pass's own: + between its parts)
                            Environment.SetEnvironmentVariable(kv.Substring(0, eq).Trim(), v.Length == 0 ? null : v);
                        }
                    string dir = Path.Combine(outDir, name); Directory.CreateDirectory(dir);
                    string over = Path.Combine(dir, "pass_done.txt"); if (Env("T2_KEY") != null && File.Exists(over) && File.ReadAllText(over) == Env("T2_KEY")) { Say($"pass {name}: done before"); continue; }
                    SkipHd(Env("TS_SKIP"));
                    // (a run that was ended goes on where it was: T2_KEY = the commit. A stage scene built whole from it with the same
                    // switches is not built again, a picture that is there is not taken again)
                    string key = Env("T2_KEY"); var sw = new List<string>();
                    if (parts.Length > 1) foreach (var kv in parts[1].Split(',')) if (kv.StartsWith("PSX_")) sw.Add(kv.Trim());
                    foreach (var id in Env("TS_STAGES", "LakeLure").Split(','))
                    {
                        var def = Def(id.Trim()); if (def == null) { Say("no venue " + id); continue; }
                        try
                        {
                            string mark = Path.Combine(root, "TOWNSHOTS_BUILT_" + def.id + ".txt"), want = key + "|" + string.Join(",", sw);
                            bool have = key != null && File.Exists(mark) && File.ReadAllText(mark) == want;
                            if (have) Say($"pass {name}: {def.id} stands as built before ({want})");
                            if (Env("T2_NOBUILD") != "1" && !have)
                            {
                                if (File.Exists(mark)) File.Delete(mark);
                                var t0 = DateTime.Now;
                                PSXRacingBuilder.LabBundleReset();
                                PSXRacingBuilder.BuildOneForLab(def);
                                foreach (var f in new[] { "PSXRacing_lab_build_log.txt", "PSXRacing_bakedlight_" + def.id + ".txt" })
                                    if (File.Exists(Path.Combine(root, f))) File.Copy(Path.Combine(root, f), Path.Combine(dir, def.id + "_" + f), true);
                                Say($"pass {name}: {def.id} built in {(DateTime.Now - t0).TotalMinutes:0.0} min");
                                if (key != null) File.WriteAllText(mark, want);
                            }
                            // the kit's textures are made by the build: their HD sets come in after it
                            if (Env("T2_HDIMPORT") == "2") Import();
                            Shoot(def, name, dir);
                        }
                        catch (Exception e) { Say($"pass {name} {def.id} THREW {e}"); over = null; }
                    }
                    if (over != null && Env("T2_KEY") != null) File.WriteAllText(over, Env("T2_KEY"));
                }
            }
            catch (Exception e) { Say("THREW " + e); }
            Say("DONE");
        }

        /// <summary>TS_SKIP=t2_: the HD sets whose names start so are left out of this pass (the game as it was before they came);
        /// "-" or nothing = none left out. The tier is taken off every material first, so no pass keeps another's maps.</summary>
        static void SkipHd(string prefix)
        {
            TextureHD.OffAll();
            var l = new List<string>(); var map = Resources.Load<TextureHDMap>(TextureHDMap.ResourcePath);
            if (map != null && map.pairs != null && !string.IsNullOrEmpty(prefix) && prefix != "-") foreach (var p in map.pairs) if (p.key != null && p.key.StartsWith(prefix)) l.Add(p.key);
            Environment.SetEnvironmentVariable("PSX_HD_SKIP", l.Count > 0 ? string.Join(",", l) : null);
            typeof(TextureHD).GetField("skip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, null);
            TextureHD.ResetMap();
            if (l.Count > 0) Say($"this pass leaves out {l.Count} HD sets ({prefix}*)");
        }

        public static void RunAndPlay()
        {
            Run();
            try
            {
                var def = Def("LakeLure"); var t0 = DateTime.Now;
                SkipHd("-"); string mark = Path.Combine(Path.GetDirectoryName(Application.dataPath), "TOWNSHOTS_BUILT_" + def.id + ".txt"); if (File.Exists(mark)) File.Delete(mark);
                Environment.SetEnvironmentVariable("PSX_STAGETOWN3", "both"); Environment.SetEnvironmentVariable("PSX_TOWNKIT", null);
                PSXRacingBuilder.LabBundleReset(); PSXRacingBuilder.BuildOneForLab(def);
                Say($"both towns in one scene built in {(DateTime.Now - t0).TotalMinutes:0.0} min; play mode next");
            }
            catch (Exception e) { Say("both-towns build THREW " + e); EditorApplication.Exit(1); return; }
            Town3Play.Begin();
        }

        static void Import()
        {
            var t0 = DateTime.Now;
            string err = TextureHDTool.Import(out int n);
            TextureHD.ResetMap();
            Say($"HD sets imported ({Env("PSX_HD_SRC", "the default release folder")}): {n} {err} in {(DateTime.Now - t0).TotalMinutes:0.0} min");
        }

        /// <summary>No car stands in the frame, nor anything a car makes later: the player's number plate comes on with its lamps, after the
        /// cars were hidden, and hung in the air in every picture of 12-22.</summary>
        static void HideCars()
        {
            if (Env("TS_CARS") == "1") return;
            foreach (var car in Object.FindObjectsByType<CarController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var r in car.GetComponentsInChildren<Renderer>(true)) if (r.enabled) r.enabled = false;
        }

        /// <summary>One frame as the PC shows it.</summary>
        static Texture2D Render(FarForestShots.Scene s, PSXCameraOutput output, MeshForest[] forests, Vector3 eye, Quaternion rot, float vfov, int W, int H)
        {
            var cam = s.cam;
            cam.transform.SetPositionAndRotation(eye, rot);
            if (s.sc != null) s.sc.Configure(cam);
            cam.fieldOfView = vfov; cam.aspect = W / (float)H;
            SunShadows.RenderFor(cam);
            foreach (var f in forests) if (f != null) f.DrawNow(cam);
            PSXTexDecode.StampAll();
            StreetLights.Push(eye, rot * Vector3.forward); CarLights.PushGlobals();
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; rt.Create();
            var req = new RenderPipeline.StandardRequest { destination = rt };
            for (int k = 0; k < 2; k++) { foreach (var f in forests) if (f != null) f.DrawNow(cam); HideCars(); RenderPipeline.SubmitRenderRequest(cam, req); }
            RenderTexture src = rt, dst = null;
            var mat = output != null && output.display != null ? output.display.material : null;
            if (mat != null)
            {
                var tmp = new Material(mat) { hideFlags = HideFlags.HideAndDontSave };
                if (tmp.HasProperty("_ColorDepth")) tmp.SetFloat("_ColorDepth", 8f);
                if (tmp.HasProperty("_DitherStrength")) tmp.SetFloat("_DitherStrength", 1f);
                if (tmp.HasProperty("_Fxaa")) tmp.SetFloat("_Fxaa", 1f);
                if (tmp.HasProperty("_Grade")) tmp.SetFloat("_Grade", 1f);
                dst = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point }; dst.Create();
                var glow = Halation.Wanted(tmp) ? Halation.BuildNow(src) : null;
                Halation.Apply(tmp, glow);
                Graphics.Blit(src, dst, tmp);
                Halation.Release(ref glow);
                Object.DestroyImmediate(tmp);
                src = dst;
            }
            var prev = RenderTexture.active; RenderTexture.active = src;
            var t = new Texture2D(W, H, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply();
            RenderTexture.active = prev;
            rt.Release(); Object.DestroyImmediate(rt);
            if (dst != null) { dst.Release(); Object.DestroyImmediate(dst); }
            return t;
        }

        static void Shoot(TrackCatalog.TrackDef def, string pass, string dir)
        {
            var s = FarForestShots.Open(def.id);
            if (s == null) { Say("no scene " + def.id + ": " + FarForestShots.log); return; }
            TextureHD.ResetMap(); MeshForest.MeshTreesOn = true; PSXTexDecode.StampAll();
            var forests = Object.FindObjectsByType<MeshForest>(FindObjectsSortMode.None);
            var output = Object.FindAnyObjectByType<PSXCameraOutput>();
            if (Env("TS_CARS") != "1")
                foreach (var car in Object.FindObjectsByType<CarController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            // the player's headlights light his picture after dark, though his car is not drawn
            var own = Env("TS_LIGHTS") != "0" && s.player != null ? s.player.GetComponentsInChildren<CarLights>(true) : new CarLights[0];
            CarLights.OccAsync = false; CarLights.ToolOccSnap = true;
            void Beams(bool on)
            {
                foreach (var cl in own)
                {
                    if (cl.car == null) cl.car = cl.GetComponentInParent<CarController>();
                    cl.PreviewBuild(on); if (Env("TS_CARS") != "1") foreach (var r in s.player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                }
            }
            string ao = CarDotsShots.PlayerAO.Set(true); if (Env("TS_CARS") != "1") PlateLamps.On = false;
            int W = int.Parse(Env("T2_W", "3832")), H = int.Parse(Env("T2_H", "2054"));
            Say($"TIER ({pass}, {def.id}): PC profile {PlatformProfile.PC}, HD {TextureHD.Want} with {TextureHD.SetCount} sets + {TextureHD.RoadCount} road textures, on {TextureHD.Applied} materials now; " +
                $"ENHANCED {TextureTier.WantEnhanced}; mesh forests {forests.Length}; display pass {(output != null && output.display != null)}; occlusion {ao}; {W}x{H}");
            int n = 0; var t0 = DateTime.Now;
            foreach (var hs in Env("T2_HOURS", "day:3:3").Split(','))
            {
                var q = hs.Split(':'); if (q.Length != 3) continue;
                string hname = q[0].Trim(); int hour = int.Parse(q[1]), dress = int.Parse(q[2]);
                string dn = dress == 0 ? "winter" : dress == 1 ? "spring" : dress == 2 ? "summer" : "fall";
                // (another stage's own spots: T2_STATIONS_<id>, T2_SIDE_<id>, for every set of light)
                string st = Env("T2_STATIONS_" + def.id, Env("T2_ST_" + hname, Env("T2_STATIONS", ""))), sd = Env("T2_SIDE_" + def.id, Env("T2_SD_" + hname, Env("T2_SIDE", "")));
                bool set = false;
                void Shot(string file, Vector3 eye, Quaternion rot, float vfov)
                {
                    if (Env("T2_KEY") != null && File.Exists(Path.Combine(dir, file + ".jpg"))) return;
                    if (!set) { FarForestShots.Condition(s, dn, TimeOfDay.At(hour).name, eye); PSXScreenshotTool.SetNightGlow(TimeOfDay.At(hour).lightsOn); set = true; }
                    if (TimeOfDay.At(hour).lightsOn) Beams(true);
                    var t = Render(s, output, forests, eye, rot, vfov, W, H);
                    File.WriteAllBytes(Path.Combine(dir, file + ".jpg"), t.EncodeToJPG(94)); Object.DestroyImmediate(t); n++;
                }
                foreach (var ms in st.Split(','))
                {
                    if (ms.Trim().Length == 0 || ms.Trim() == "-") continue;
                    float m = F(ms);
                    FarForestShots.Pose(s, m, out var eye, out var rot, out var vfov, out _);
                    Shot($"town_{def.id}_{hname}_{m:0}", eye, rot, vfov);
                }
                foreach (var ss in sd.Split(','))
                {
                    var p = ss.Split(':'); if (p.Length < 2) continue;
                    float m = F(p[0]), yaw = F(p[1]), fov = p.Length > 2 ? F(p[2]) : 48f;
                    FarForestShots.Pose(s, m, out _, out _, out _, out _);
                    var car = s.player.transform;
                    Vector3 at = car.position; if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f)) at = hit.point;
                    Vector3 fwd = car.forward; fwd.y = 0f; fwd.Normalize();
                    // (the car's own collider may be the hit: the lane's ground is the lower of the two)
                    at.y = Mathf.Min(at.y, car.position.y);
                    var rot = Quaternion.LookRotation(Quaternion.AngleAxis(yaw, Vector3.up) * fwd, Vector3.up) * Quaternion.Euler(-3f, 0f, 0f);
                    Shot($"town_{def.id}_{hname}_side_{m:0}_{(yaw < 0 ? "L" : "R")}{Mathf.Abs(yaw):0}", at + Vector3.up * 1.15f, rot, fov);
                    if (p.Length > 3) Names(s.cam, $"{m:0} {(yaw < 0 ? "L" : "R")}{Mathf.Abs(yaw):0}", at + Vector3.up * 1.15f, rot, fov, W / (float)H, p[3]);
                }
            }
            PSXScreenshotTool.SetNightGlow(false); Beams(false);
            CarDotsShots.PlayerAO.Restore();
            Say($"pass {pass} {def.id}: {n} frames in {(DateTime.Now - t0).TotalSeconds:0} s; HD now on {TextureHD.Applied} materials");
            Count(pass);
        }

        /// <summary>What is seen at a point of the picture (12-23: a fault handed to somebody else goes with its mesh and place). The fourth
        /// part of a T2_SD entry: x/y+x/y, in parts of the picture's width and height from its top left corner.</summary>
        static void Names(Camera cam, string what, Vector3 eye, Quaternion rot, float vfov, float aspect, string points)
        {
            cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = vfov; cam.aspect = aspect;
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var pt in points.Split('+'))
            {
                var xy = pt.Split('/'); if (xy.Length != 2) continue;
                var ray = cam.ViewportPointToRay(new Vector3(F(xy[0]), 1f - F(xy[1]), 0f));
                var hits = new List<(float d, string t)>();
                foreach (var r in all)
                {
                    if (!r.enabled || !r.bounds.IntersectRay(ray, out float near) || near > 400f) continue;
                    var mesh = r.GetComponent<MeshFilter>()?.sharedMesh; if (mesh == null) continue;
                    var to = r.transform.worldToLocalMatrix; Vector3 o = to.MultiplyPoint3x4(ray.origin), v = to.MultiplyVector(ray.direction);
                    var vs = mesh.vertices; var mats = r.sharedMaterials;
                    for (int k = 0; k < mesh.subMeshCount; k++)
                    {
                        if (mesh.GetTopology(k) != MeshTopology.Triangles) continue;
                        var ix = mesh.GetIndices(k);
                        for (int i = 0; i + 2 < ix.Length; i += 3)
                        {
                            Vector3 a = vs[ix[i]], e1 = vs[ix[i + 1]] - a, e2 = vs[ix[i + 2]] - a, h = Vector3.Cross(v, e2); float det = Vector3.Dot(e1, h);
                            if (Mathf.Abs(det) < 1e-9f) continue;
                            Vector3 q = o - a; float u = Vector3.Dot(q, h) / det; if (u < 0f || u > 1f) continue;
                            Vector3 c = Vector3.Cross(q, e1); float w = Vector3.Dot(v, c) / det; if (w < 0f || u + w > 1f) continue;
                            float t = Vector3.Dot(e2, c) / det; if (t < 0.05f) continue;
                            Vector3 at = ray.GetPoint(t), nn = r.transform.TransformDirection(Vector3.Cross(e1, e2).normalized);
                            hits.Add((t, $"{r.name} / mesh {mesh.name} / material {(k < mats.Length && mats[k] != null ? mats[k].name : "none")} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}), {t:0.0} m away, normal ({nn.x:0.00}, {nn.y:0.00}, {nn.z:0.00}), {(Vector3.Dot(nn, ray.direction) < 0f ? "front" : "BACK")} side"));
                        }
                    }
                }
                hits.Sort((x, y) => x.d.CompareTo(y.d));
                Say($"  AT {what}, picture point {pt}: {(hits.Count == 0 ? "no mesh within 400 m" : "")}");
                for (int i = 0; i < Mathf.Min(4, hits.Count); i++) Say("     " + hits[i].t);
            }
        }

        /// <summary>The town's triangles, submeshes and materials, by kind.</summary>
        static void Count(string pass)
        {
            var by = new SortedDictionary<string, long[]>(); var mats = new HashSet<Material>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh; var r = mf.GetComponent<MeshRenderer>(); if (m == null || r == null || !r.enabled) continue;
                int at = m.name.IndexOf("_Lure"); if (at < 0) continue;
                string k = m.name.Substring(at + 5); if (!k.StartsWith("Town2B") && !k.StartsWith("Buildings") && !k.StartsWith("Furniture")) continue;
                k = k.StartsWith("Town2B_K") ? "kit" : k.StartsWith("Town2B") ? "generated" : "other";
                if (!by.TryGetValue(k, out var a)) by[k] = a = new long[4];
                for (int i = 0; i < m.subMeshCount; i++) a[0] += m.GetIndexCount(i) / 3;
                a[1] += m.subMeshCount; a[2]++; a[3] += m.vertexCount;
                foreach (var mm in r.sharedMaterials) if (mm != null) mats.Add(mm);
            }
            foreach (var kv in by) Say($"  {pass} {kv.Key}: {kv.Value[0]} triangles, {kv.Value[3]} vertices, {kv.Value[1]} draws, {kv.Value[2]} renderers");
            Say($"  {pass}: {mats.Count} town materials");
        }
    }
}

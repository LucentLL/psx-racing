using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using Debug = UnityEngine.Debug;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BEACH PROOF STRETCH's proof (edit mode, batch, no play mode; tools/beach-proof.ps1): Emerald Isle built
    /// (both sets in the scene), then from the driver's seat at three points of the stretch OLD | NEW at noon, NEW at
    /// overcast, dusk and night, each NEW also without its cover (the plant mask); the light measures (the stretch's
    /// edge against the venue ground beside it; the plants against the ground behind them, near / middle / far); the
    /// plants within 20 / 60 / 100 m and their levels; the cost OLD | NEW standing and driving, twice each way.
    /// Out: BP_OUT. BP_SKIPBUILD=1 shoots the scene as it is.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static string BPEnv(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }
        static string BPOut => BPEnv("BP_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "beachproof"));

        public static void BeachProofRun()
        {
            Directory.CreateDirectory(BPOut);
            var rep = new StringBuilder();
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == "EmeraldIsle") def = d;
            try
            {
                if (BPEnv("BP_SKIPBUILD", "0") != "1")
                {
                    var t0 = System.DateTime.Now;
                    BuildOneForLab(def);
                    string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
                    if (File.Exists(blog)) File.Copy(blog, Path.Combine(BPOut, "buildlog.txt"), true);
                    rep.AppendLine($"built in {(System.DateTime.Now - t0).TotalSeconds:0} s: {BeachProofBuilt}");
                }
                if (BPEnv("BP_SHOOT", "1") == "1") BPShoot(def, rep);
            }
            catch (System.Exception e) { rep.AppendLine("EXCEPTION " + e); }
            File.WriteAllText(Path.Combine(BPOut, "report.txt"), rep.ToString());
            Debug.Log("[BeachProof] " + rep);
        }

        struct BPView { public string name; public Vector3 eye; public Quaternion rot; }

        static void BPShoot(TrackCatalog.TrackDef def, StringBuilder rep)
        {
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { rep.AppendLine("open failed"); return; }
            var stretch = Object.FindFirstObjectByType<BeachProofStretch>(FindObjectsInactive.Include);
            if (stretch == null) { rep.AppendLine("no stretch in the scene"); return; }
            float from = stretch.fromM, to = stretch.toM;
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            // colliders on the far ring for the class rays (never saved)
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (mr.GetComponent<Collider>() != null) continue;
                var mfl = mr.GetComponent<MeshFilter>();
                if (mfl == null || mfl.sharedMesh == null) continue;
                if (mr.name.StartsWith("GroundF_")) mr.gameObject.AddComponent<MeshCollider>().sharedMesh = mfl.sharedMesh;
            }
            bool wasOn = BeachProof.On;
            BeachProof.On = true;
            var plantsGO = stretch.newSet.transform.Find("BeachProofPlants")?.gameObject;
            var forest = plantsGO != null ? plantsGO.GetComponent<MeshForest>() : null;

            // THE VIEWS: the driver's seat (right lane, 1.15 m), at 60, 150 and 240 m into the stretch, looking along it
            var views = new List<BPView>();
            foreach (float into in new[] { 0f, 60f, 150f, 240f })
            {
                int i = Mathf.Clamp(Mathf.RoundToInt((from + into - 40f) / Spacing), 1, stageWp.Count - 2);
                var p = stageWp[i]; var t = stageWp[i + 1] - stageWp[i - 1]; t.y = 0f; t.Normalize();
                var right = Vector3.Cross(Vector3.up, t);
                var eye = p + right * 1.8f + Vector3.up * 1.15f;
                if (Physics.Raycast(eye + Vector3.up * 3f, Vector3.down, out var h, 10f)) eye.y = h.point.y + 1.15f;
                views.Add(new BPView { name = $"p{into:000}", eye = eye, rot = Quaternion.LookRotation(t) * Quaternion.Euler(2f, 0f, 0f) });
            }
            // ON FOOT where a person could stand (the coordinator 12-04: "at beach level"): 150 m in, 30 m off the road
            // on the dunes looking along them, and 16 m off by the fence looking out across them; eye 1.7 m
            {
                int i = Mathf.Clamp(Mathf.RoundToInt((from + 150f) / Spacing), 1, stageWp.Count - 2);
                var p = stageWp[i]; var t = stageWp[i + 1] - stageWp[i - 1]; t.y = 0f; t.Normalize();
                var right = Vector3.Cross(Vector3.up, t);
                foreach (var (nm, off, yaw, pitch) in new[] { ("foot150", 30f, 25f, 6f), ("foot150out", 16f, 70f, 4f) })
                {
                    var e = p + right * off;
                    if (Physics.Raycast(e + Vector3.up * 50f, Vector3.down, out var hh, 100f)) e.y = hh.point.y;
                    e += Vector3.up * 1.7f;
                    views.Add(new BPView { name = nm, eye = e, rot = Quaternion.LookRotation(t) * Quaternion.Euler(pitch, yaw, 0f) });
                }
            }
            rep.AppendLine($"stretch {from:0}-{to:0} m; views: " + string.Join(", ", views.ConvertAll(v => $"{v.name} at {v.eye}")));

            RainLook.LeafLight = BPEnv("PSX_LEAFLIGHT", "0") == "1";
            int oldW = RaceHandoff.WeatherOverride; RaceHandoff.WeatherOverride = -1;
            PSXScreenshotTool.HeightOverride = 1080;
            var shotsDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            var measures = new StringBuilder();
            try
            {
                // class maps (geometry), OLD and NEW
                var cls = new Dictionary<string, byte[]>();
                foreach (bool nu in new[] { false, true })
                {
                    BeachProof.On = nu; Physics.SyncTransforms();
                    foreach (var v in views) cls[v.name + (nu ? "_new" : "_old")] = BPClassMap(cam, v, from, to);
                }
                var hours = new List<(int hour, SkyKind sky, string tag)> { (TimeOfDay.Noon, SkyKind.Clear, "noon"), (TimeOfDay.Noon, SkyKind.Overcast, "overcast"), (TimeOfDay.Dusk, SkyKind.Clear, "dusk") };
                measures.AppendLine("view\thour\tband\tedge in/out (NEW)\tn\tplants/ground behind (NEW)\tn\tNEW ground/OLD ground same px\tn\tNEW normal map/flat same px\tn");
                foreach (var (hour, sky, tag) in hours)
                {
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now; w.fog = false; w.sky = sky; w.precip = PrecipKind.None; w.precipRate = 0f;
                    Seasons.Forced = w;
                    TimeOfDay.Apply(hour, sun);
                    var globals = Object.FindFirstObjectByType<PSXGlobals>();
                    if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                    foreach (var v in views)
                    {
                        string bn = $"bp_{v.name}_{tag}";
                        BeachProof.On = false; BPFrame(cam, v, bn + "_old", null);
                        BeachProof.On = true; BPFrame(cam, v, bn + "_new", forest);
                        if (plantsGO != null) { plantsGO.SetActive(false); BPFrame(cam, v, bn + "_newbare", null); plantsGO.SetActive(true); }
                        // THE NORMAL MAP'S SHARE (the 12-03 round: "PSX_HD halved the near ground's light against the
                        // far's"): the same bare frame with Sand_01's normal map swapped for a flat one
                        var gmat = stretch.newSet.transform.Find("GroundN_BPnew")?.GetComponent<MeshRenderer>()?.sharedMaterial;
                        Color32[] fFlat = null;
                        if (gmat != null && gmat.IsKeywordEnabled("PSX_HD") && plantsGO != null)
                        {
                            var nt = gmat.GetTexture("_HDNormal");
                            gmat.SetTexture("_HDNormal", Texture2D.normalTexture);
                            plantsGO.SetActive(false); BPFrame(cam, v, bn + "_newflat", null); plantsGO.SetActive(true);
                            gmat.SetTexture("_HDNormal", nt);
                            fFlat = BPLoad(Path.Combine(shotsDir, bn + "_newflat.png"));
                        }
                        // THE SPLAT DRAWS: the same bare frame with PSX_SANDSPLAT off (noon, the middle and the foot views)
                        if (gmat != null && tag == "noon" && (v.name == "p150" || v.name == "foot150") && plantsGO != null)
                        {
                            rep.AppendLine($"{v.name}: ground material keywords at the shot: {string.Join(" ", gmat.shaderKeywords)}");
                            gmat.DisableKeyword("PSX_SANDSPLAT");
                            plantsGO.SetActive(false); BPFrame(cam, v, bn + "_nosplat", null); plantsGO.SetActive(true);
                            gmat.EnableKeyword("PSX_SANDSPLAT");
                        }
                        // the measures
                        var fOld = BPLoad(Path.Combine(shotsDir, bn + "_old.png")); var fNew = BPLoad(Path.Combine(shotsDir, bn + "_new.png"));
                        var fBare = plantsGO != null ? BPLoad(Path.Combine(shotsDir, bn + "_newbare.png")) : null;
                        var cn = cls[v.name + "_new"]; var co = cls[v.name + "_old"];
                        for (int band = 0; band < 3; band++)
                        {
                            BPEdge(fNew != null && fBare != null ? fBare : fNew, cn, band, out double ein, out double eout, out int nin, out int nout);
                            BPPlants(fNew, fBare, cn, band, out double pr, out int pn);
                            BPSame(fOld, fBare ?? fNew, co, cn, band, out double sr, out int sn);
                            // the normal map's share: NEW bare with the map / NEW bare with a flat one, same pixels
                            BPSame(fFlat, fBare, cn, cn, band, out double nr, out int nn, true);
                            string[] bnm = { "near<40", "mid40-120", "far120-400" };
                            measures.AppendLine($"{v.name}\t{tag}\t{bnm[band]}\t{(nin > 30 && nout > 30 ? (ein / eout).ToString("0.00") : "-")}\t{nin}/{nout}\t{(pn > 30 ? pr.ToString("0.00") : "-")}\t{pn}\t{(sn > 30 ? sr.ToString("0.00") : "-")}\t{sn}\t{(nn > 30 ? nr.ToString("0.00") : "-")}\t{nn}");
                        }
                    }
                }
                // THE PLANTS' LIGHT WITHOUT THE SUN'S SHADOW MAP (a diagnosis, noon): is the mid / far shortfall the
                // plants shadowed (by themselves or the dunes) where the bare ground behind is not?
                if (plantsGO != null)
                {
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now; w.fog = false; w.sky = SkyKind.Clear; w.precip = PrecipKind.None; w.precipRate = 0f;
                    Seasons.Forced = w;
                    TimeOfDay.Apply(TimeOfDay.Noon, sun);
                    var globals = Object.FindFirstObjectByType<PSXGlobals>();
                    if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                    foreach (var diag in new[] { "_PSXShadowParams", "_PSXSkyParams" })
                    {
                    var sp = Shader.GetGlobalVector(diag);
                    Shader.SetGlobalVector(diag, new Vector4(0f, sp.y, sp.z, sp.w));
                    foreach (var v in views)
                    {
                        if (v.name != "p150" && v.name != "foot150out" && v.name != "p060") continue;
                        string bn = $"bp_{v.name}_noon{diag.Substring(4, 3).ToLower()}off";
                        BeachProof.On = true; BPFrame(cam, v, bn + "_new", forest);
                        plantsGO.SetActive(false); BPFrame(cam, v, bn + "_newbare", null); plantsGO.SetActive(true);
                        var fNew = BPLoad(Path.Combine(shotsDir, bn + "_new.png")); var fBare = BPLoad(Path.Combine(shotsDir, bn + "_newbare.png"));
                        for (int band = 0; band < 3; band++)
                        {
                            BPPlants(fNew, fBare, cls[v.name + "_new"], band, out double pr, out int pn);
                            measures.AppendLine($"{v.name}\tnoon {diag}.x=0\t{band}\t-\t-\t{(pn > 30 ? pr.ToString("0.00") : "-")}\t{pn}\t-\t-\t-\t-");
                        }
                    }
                    Shader.SetGlobalVector(diag, sp);
                    rep.AppendLine($"diagnosis: {diag} was {sp}");
                    }
                }
                File.WriteAllText(Path.Combine(BPOut, "lightmatch.tsv"), measures.ToString());
                rep.AppendLine("light match: lightmatch.tsv");

                // THE PLANTS BY DISTANCE from each view (what is drawn at 20 / 60 / 100 m, at which level)
                if (forest != null)
                    foreach (var v in views) rep.AppendLine($"{v.name}: {BPPopCount(forest, v.eye)}");

                // THE COST: noon clear, OLD | NEW, standing (the middle view) and driving the stretch (a frame a metre), twice each way
                {
                    Seasons.Forced = null; Seasons.Invalidate();
                    var w = Seasons.Now; w.sky = SkyKind.Clear; Seasons.Forced = w;
                    TimeOfDay.Apply(TimeOfDay.Noon, sun);
                    var fence = stretch.newSet.transform.Find("BeachProofFence")?.gameObject;
                    for (int rep2 = 0; rep2 < 2; rep2++)
                        foreach (var mode in new[] { "OLD", "NEW", "NEW-noplants", "NEW-groundonly" })
                        {
                            bool nu = mode != "OLD";
                            BeachProof.On = nu;
                            if (plantsGO != null) plantsGO.SetActive(mode == "NEW");
                            if (fence != null) fence.SetActive(mode != "NEW-groundonly");
                            var useForest = mode == "NEW" ? forest : null;
                            float stand = BPCost(cam, new List<BPView> { views[2] }, useForest, 90);
                            var drive = new List<BPView>();
                            for (float m = from - 60f; m <= to + 20f; m += 1f)
                            {
                                int i = Mathf.Clamp(Mathf.RoundToInt(m / Spacing), 1, stageWp.Count - 2);
                                var p = stageWp[i]; var t = stageWp[i + 1] - stageWp[i - 1]; t.y = 0f; t.Normalize();
                                drive.Add(new BPView { eye = p + Vector3.Cross(Vector3.up, t) * 1.8f + Vector3.up * 1.15f, rot = Quaternion.LookRotation(t) });
                            }
                            float drv = BPCost(cam, drive, useForest, 0);
                            if (plantsGO != null) plantsGO.SetActive(true);
                            if (fence != null) fence.SetActive(true);
                            rep.AppendLine($"COST run {rep2 + 1} {mode}: standing (p150) {stand:0.00} ms a frame, driving {drive.Count} frames through the stretch {drv:0.00} ms a frame (edit mode, 1920x1080, wall time incl. sync; {SystemInfo.graphicsDeviceName})");
                        }
                    rep.AppendLine("TRIANGLES (geometry in the stretch): " + BPTris(stretch, forest, views[2]));
                }
            }
            finally
            {
                Seasons.Forced = null; Seasons.Invalidate();
                RaceHandoff.WeatherOverride = oldW;
                PSXScreenshotTool.HeightOverride = 0;
                BeachProof.On = wasOn;
            }
            foreach (var f in Directory.GetFiles(shotsDir, "bp_*"))
            {
                string dst = Path.Combine(BPOut, Path.GetFileName(f));
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(f, dst);
            }
        }

        static void BPPlace(Camera cam, BPView v) { cam.transform.SetPositionAndRotation(v.eye, v.rot); cam.orthographic = false; }

        static void BPFrame(Camera cam, BPView v, string name, MeshForest forest)
        {
            BPPlace(cam, v);
            if (forest != null && forest.isActiveAndEnabled) { MeshForest.MeshTreesOn = true; forest.DrawNow(cam); }
            PSXScreenshotTool.ShotAs(cam, name, v.eye, v.rot);
        }

        /// <summary>192 x 108 rays: per cell [class, band]. Class 0 sky/other, 1 NEW ground, 2 OLD patch, 3 venue
        /// ground, 4 road; +10 = at the stretch's edge (NEW within 6 m inside the cut line, venue within 6 m outside it).
        /// Band 0 near &lt; 40 m, 1 middle &lt; 120, 2 far &lt; 400, 3 beyond.</summary>
        static byte[] BPClassMap(Camera cam, BPView v, float from, float to)
        {
            BPPlace(cam, v);
            const int W = 192, H = 108;
            var o = new byte[W * H * 2];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var ray = cam.ViewportPointToRay(new Vector3((x + 0.5f) / W, (y + 0.5f) / H, 0f));
                    byte c = 0, band = 3;
                    if (Physics.Raycast(ray, out var hit, 4000f))
                    {
                        string n = hit.collider.name;
                        c = n == "GroundN_BPnew" ? (byte)1 : n == "GroundN_BPold" ? (byte)2 : (n.StartsWith("GroundN_") || n.StartsWith("GroundF_")) ? (byte)3 : n.StartsWith("Road") ? (byte)4 : (byte)0;
                        float d = hit.distance;
                        band = (byte)(d < 40f ? 0 : d < 120f ? 1 : d < 400f ? 2 : 3);
                        if (c == 1 || c == 3)
                        {
                            var s = BPAt(hit.point.x, hit.point.z);
                            if (s.ok)
                            {
                                bool inEdge = c == 1 && (s.d > BPHalfW - 14f || s.s < from + 14f || s.s > to - 14f);
                                bool outEdge = c == 3 && s.d <= BPHalfW + 14f && s.s >= from - 14f && s.s <= to + 14f;
                                if (inEdge || outEdge) c += 10;
                            }
                        }
                    }
                    o[(y * W + x) * 2] = c; o[(y * W + x) * 2 + 1] = band;
                }
            return o;
        }

        static Color32[] BPLoad(string path)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(path));
            if (t.width != 1920 || t.height != 1080) { Object.DestroyImmediate(t); return null; }
            var px = t.GetPixels32(); Object.DestroyImmediate(t);
            return px;
        }

        static float BPLum(Color32 c)
        {
            float Lin(byte b) { float s = b / 255f; return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f); }
            return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
        }

        /// <summary>The class map cell of a 1920 x 1080 pixel (both bottom-up).</summary>
        static int BPCellIx(int px, int py) => (Mathf.Min(107, py / 10) * 192 + Mathf.Min(191, px / 10)) * 2;

        static void BPEdge(Color32[] f, byte[] cm, int band, out double inside, out double outside, out int nIn, out int nOut)
        {
            inside = outside = 0; nIn = nOut = 0;
            if (f == null) return;
            for (int py = 5; py < 1080; py += 10)
                for (int px = 5; px < 1920; px += 10)
                {
                    int k = BPCellIx(px, py);
                    if (cm[k + 1] != band) continue;
                    float l = BPLum(f[py * 1920 + px]);
                    if (cm[k] == 11) { inside += l; nIn++; } else if (cm[k] == 13) { outside += l; nOut++; }
                }
            if (nIn > 0) inside /= nIn; if (nOut > 0) outside /= nOut;
        }

        static void BPPlants(Color32[] withP, Color32[] bare, byte[] cm, int band, out double ratio, out int n)
        {
            ratio = 0; n = 0;
            if (withP == null || bare == null) return;
            double a = 0, b = 0;
            for (int py = 0; py < 1080; py++)
                for (int px = 0; px < 1920; px++)
                {
                    int i = py * 1920 + px;
                    var p = withP[i]; var q = bare[i];
                    if (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b) < 24) continue;
                    int k = BPCellIx(px, py);
                    if (cm[k + 1] != band || (cm[k] % 10) != 1) continue;
                    a += BPLum(p); b += BPLum(q); n++;
                }
            ratio = b > 0 ? a / b : 0;
        }

        static void BPSame(Color32[] fOld, Color32[] fNew, byte[] co, byte[] cn, int band, out double ratio, out int n, bool bothNew = false)
        {
            ratio = 0; n = 0;
            if (fOld == null || fNew == null) return;
            double a = 0, b = 0;
            for (int py = 5; py < 1080; py += 10)
                for (int px = 5; px < 1920; px += 10)
                {
                    int k = BPCellIx(px, py);
                    if (cn[k + 1] != band || (cn[k] % 10) != 1 || (co[k] % 10) != (bothNew ? 1 : 2)) continue;
                    a += BPLum(fNew[py * 1920 + px]); b += BPLum(fOld[py * 1920 + px]); n++;
                }
            ratio = b > 0 ? a / b : 0;
        }

        static string BPPopCount(MeshForest f, Vector3 eye)
        {
            float q = ForestDetailPrefs.Scale;
            float l0 = f.lod0To * q, l1 = f.lod1To * q, l2 = f.meshRange * q;
            int[] ring = new int[3]; int[] drawn = new int[3]; var lodAt = new int[3, 3];
            float[] rings = { 20f, 60f, 100f };
            int beyond = 0;
            for (int i = 0; i < f.inst.Length; i++)
            {
                var p = f.inst[i];
                float d = Vector3.Distance(eye, new Vector3(p.x, p.y, p.z));
                var v = f.variants[(int)f.instScaleVar[i].y];
                float lim = v.maxDist > 0f ? Mathf.Min(v.maxDist * q, l2) : l2;
                if (d > lim) beyond++;
                for (int r = 0; r < 3; r++)
                    if (d <= rings[r])
                    {
                        ring[r]++;
                        if (d <= lim) { drawn[r]++; lodAt[r, d < l0 ? 0 : d < l1 ? 1 : 2]++; }
                    }
            }
            return $"plants within 20 / 60 / 100 m: {ring[0]} / {ring[1]} / {ring[2]}, drawn {drawn[0]} / {drawn[1]} / {drawn[2]} " +
                   $"(LOD0/1/2 within 100 m: {lodAt[2, 0]}/{lodAt[2, 1]}/{lodAt[2, 2]}); levels hand over (dithered) at {l0:0} and {l1:0} m, the mesh range {l2:0} m (FOREST DETAIL x{q:0.00}); " +
                   $"of all {f.inst.Length} plants {beyond} lie past the range from here";
        }

        static float BPCost(Camera cam, List<BPView> path, MeshForest forest, int repeat)
        {
            var rt = new RenderTexture(1920, 1080, 32, RenderTextureFormat.ARGB32); rt.Create();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Sync() { var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev; }
            int frames = repeat > 0 ? repeat : path.Count;
            for (int i = 0; i < 5; i++) { BPPlace(cam, path[0]); if (forest != null) forest.DrawNow(cam); UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); }
            Sync();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                BPPlace(cam, path[repeat > 0 ? 0 : i]);
                if (forest != null) forest.DrawNow(cam);
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
            }
            Sync();
            sw.Stop();
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(one);
            return (float)sw.Elapsed.TotalMilliseconds / frames;
        }

        static string BPTris(BeachProofStretch s, MeshForest f, BPView v)
        {
            long Tris(GameObject g) { long t = 0; foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) t += mf.sharedMesh.GetIndexCount(k) / 3; return t; }
            string plants = "";
            if (f != null)
            {
                float q = ForestDetailPrefs.Scale;
                float l0 = f.lod0To * q, l1 = f.lod1To * q, l2 = f.meshRange * q;
                long all = 0, cone = 0; var fwd = v.rot * Vector3.forward;
                for (int i = 0; i < f.inst.Length; i++)
                {
                    var p = new Vector3(f.inst[i].x, f.inst[i].y, f.inst[i].z);
                    float d = Vector3.Distance(v.eye, p);
                    if (d > l2) continue;
                    var va = f.variants[(int)f.instScaleVar[i].y];
                    var m = va.lods[Mathf.Min(d < l0 ? 0 : d < l1 ? 1 : 2, va.lods.Length - 1)] ?? va.lods[0];
                    long t = 0; for (int k = 0; k < m.subMeshCount; k++) t += m.GetIndexCount(k) / 3;
                    all += t;
                    var to = (p - v.eye).normalized;
                    if (Vector3.Angle(fwd, to) < 52f) cone += t;
                }
                plants = $"; plants in range {all / 1000}k tris, in the p150 view's cone {cone / 1000}k; {f.variants.Length} species x up to 3 levels = at most {f.variants.Length * 3} instanced draws";
            }
            return $"OLD set {Tris(s.oldSet)} tris (1 draw a material), NEW ground + fence {Tris(s.newSet) - 0} tris (static meshes; 2 draws){plants}";
        }
    }
}

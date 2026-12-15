using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PAINT REFLECTS ON EVERY COLOUR (paintrefl 12-05): EDIT MODE frames (no play mode, no sound) of the LAB row
    /// "paintrefl", BEFORE (OLD) | AFTER (NEW), per shell x paint colour x lighting:
    ///   road:   Neighborhood.unity at noon under the game's own sky, the car's own world panorama captured
    ///           (CarReflections.CaptureNow), a three-quarter front view (door, bonnet and a window in frame);
    ///   studio: the car viewers' dark showroom stage (CarViewer.AttachStudio), three-quarter front.
    /// The colours are TEST repaints: the shell's paint texels (its material mask's A) recoloured in a copy of the
    /// sheet the material is drawing (the HD sheet on an HD shell), shading kept; nothing is written to the project.
    /// Per frame also an OFF render (_PSXPaintProbe: every reflection and glint off) for the "never darker"
    /// measure, and per shell and place the mask's classes (debug 19: R glass G metal B trim; 20: paint).
    /// Env: PR_SHELLS key:skin,...  PR_COLOURS black,white,...  PR_PLACES road,studio  PR_WET key (rain, road)
    ///      PR_YAW studio yaw (215)  PR_W / PR_H road frame size.
    /// Writes Screenshots/paintrefl/*.png + paintrefl.txt.
    /// </summary>
    public static class PaintReflShots
    {
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static readonly int ProbeId = Shader.PropertyToID("_PSXPaintProbe");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        internal static readonly Dictionary<string, Color> Colours = new Dictionary<string, Color>
        {
            { "black", new Color(0.035f, 0.035f, 0.04f) },
            { "white", new Color(0.93f, 0.93f, 0.92f) },
            { "red", new Color(0.78f, 0.06f, 0.05f) },
            { "yellow", new Color(0.96f, 0.80f, 0.06f) },
            { "blue", new Color(0.13f, 0.32f, 0.72f) },
            { "silver", new Color(0.66f, 0.67f, 0.69f) },
            // (12-06) "own": no repaint, the shell in its own livery (alpha 0 marks it) - for showing a model as it is
            { "own", new Color(0f, 0f, 0f, 0f) },
        };

        /// <summary>Batch: the HD sets from the stage (PSX_CAR_HD_SRC), the material masks, then the frames.</summary>
        public static void All()
        {
            if (Env("PR_HDIMPORT", "1") == "1") CarHDTool.ImportBatch();
            if (Env("PR_BAKE", "1") == "1") CarMatMaskBaker.BakeBatch();
            Run();
        }

        public static void Run()
        {
            log.Clear();
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "paintrefl");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir)) File.Delete(f);
            System.Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            bool was = PaintRefl.On;
            var t0 = System.DateTime.Now;
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            CarDotsShots.W = int.Parse(Env("PR_W", "1280")); CarDotsShots.H = int.Parse(Env("PR_H", "720"));
            try
            {
                Rain2.PushGlass2();
                TireSpray.PushCarDrops2();
                RainLook.Push();
                log.AppendLine($"HD tier wanted {CarHD.Want}; shader {Shader.Find("PSX/CarPaint") != null}");
                foreach (var p in Env("PR_PLACES", "road,studio").Split(','))
                {
                    try
                    {
                        if (p.Trim() == "road") Road();
                        else if (p.Trim() == "studio") Studio();
                    }
                    catch (System.Exception e) { log.AppendLine("EXCEPTION " + p + " " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                PaintRefl.On = was;
                CarDotsShots.W = keepW; CarDotsShots.H = keepH;
                Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                Shader.SetGlobalFloat(ProbeId, 0f);
                Shader.SetGlobalVector(PaintGloss.CarDropsId, Vector4.zero);
                Shader.SetGlobalFloat(PaintGloss.CarWetId, 0f);
                WeatherFx.PreviewClear();
                log.AppendLine($"PAINTREFL DONE in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                File.WriteAllText(Path.Combine(outDir, "paintrefl.txt"), log.ToString());
            }
        }

        static IEnumerable<(string key, int skin)> Shells => CarDotsShots.ParseCars(Env("PR_SHELLS", "coupe_03:0,viper_gts:1,rally_sedan_99:0,gtr_99:0,civic_eg:0"));
        static IEnumerable<string> ColourNames => Env("PR_COLOURS", "black,white,red,yellow,blue,silver").Split(',').Select(s => s.Trim()).Where(Colours.ContainsKey);

        // ---- the test repaint ------------------------------------------------------------------------------
        static readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
        static readonly List<Object> made = new List<Object>();

        internal static void Remember(IEnumerable<Renderer> rends)
        {
            originals.Clear();
            foreach (var r in rends)
                if (r != null && r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name == "PSX/CarPaint"))
                    originals[r] = r.sharedMaterials;
        }

        internal static void Restore()
        {
            foreach (var kv in originals) if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        static Color32[] MaskPx(string key, out int mw, out int mh)
        {
            mw = mh = 0;
            string p = CarMatMaskBaker.OutDir + key + CarMatMask.Suffix + ".png";
            // (an untrusted shell's mask is not shipped: the test repaint still needs to know its paint texels)
            if (!File.Exists(p)) p = CarMatMaskBaker.ReviewDir + key + CarMatMask.Suffix + ".png";
            if (!File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(p), false);
            mw = t.width; mh = t.height;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        static Texture2D ReadBack(Texture src, out bool raw)
        {
            raw = src is Texture2D t2 && !t2.isDataSRGB;
            int w = src.width, h = src.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, raw ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, src.mipmapCount > 1, raw);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        /// <summary>Repaint every PSX/CarPaint material on the remembered renderers (from their originals).</summary>
        internal static void Repaint(string key, Color target)
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            if (target.a <= 0f)   // "own": put the original materials back and paint nothing
            {
                foreach (var kv in originals) if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
                return;
            }
            var mask = MaskPx(key, out int mw, out int mh);
            var byMat = new Dictionary<Material, Material>();
            foreach (var kv in originals)
            {
                var mats = (Material[])kv.Value.Clone();
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null || m.shader.name != "PSX/CarPaint" || mask == null) continue;
                    if (!byMat.TryGetValue(m, out var mc))
                    {
                        var main = m.GetTexture(MainTexId);
                        if (main == null) continue;
                        // (cars-1215) a wheel material on a sheet of its own (textures/wheel.png) has UVs in THAT sheet:
                        // the body's mask means nothing there (CarMatMask.Apply binds none to it), so it is not
                        // repainted - the white rims of the '95 liftback came out red in the proof frames.
                        if (main.name == "wheel") continue;
                        var t = ReadBack(main, out bool raw);
                        var px = t.GetPixels32();
                        int w = t.width, h = t.height;
                        var aOf = new float[px.Length];
                        var lums = new List<float>();
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                var mk = mask[Mathf.Min(mh - 1, y * mh / h) * mw + Mathf.Min(mw - 1, x * mw / w)];
                                float a = mk.a / 255f;
                                aOf[y * w + x] = a;
                                if (a > 0.9f && ((x * 7 + y * 13) & 7) == 0) { var c = px[y * w + x]; lums.Add(0.3f * c.r + 0.59f * c.g + 0.11f * c.b); }
                            }
                        lums.Sort();
                        float refL = lums.Count > 0 ? Mathf.Max(8f, lums[lums.Count / 2]) : 128f;
                        for (int k = 0; k < px.Length; k++)
                        {
                            float a = aOf[k];
                            if (a <= 0.001f) continue;
                            var c = px[k];
                            float l = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
                            float s = Mathf.Clamp(l / refL, 0.55f, 1.45f);
                            px[k] = new Color32((byte)Mathf.RoundToInt(Mathf.Lerp(c.r, Mathf.Clamp01(target.r * s) * 255f, a)),
                                                (byte)Mathf.RoundToInt(Mathf.Lerp(c.g, Mathf.Clamp01(target.g * s) * 255f, a)),
                                                (byte)Mathf.RoundToInt(Mathf.Lerp(c.b, Mathf.Clamp01(target.b * s) * 255f, a)), c.a);
                        }
                        t.SetPixels32(px);
                        t.filterMode = main.filterMode;
                        t.wrapMode = main.wrapMode;
                        t.anisoLevel = main.anisoLevel;
                        t.Apply(t.mipmapCount > 1, false);
                        made.Add(t);
                        mc = new Material(m) { hideFlags = HideFlags.HideAndDontSave };
                        mc.SetTexture(MainTexId, t);
                        mc.SetFloat(PSXTexDecode.MainTexRawId, raw ? 1f : 0f);
                        made.Add(mc);
                        byMat[m] = mc;
                    }
                    mats[i] = mc;
                }
                kv.Key.sharedMaterials = mats;
            }
        }

        // ---- frames -----------------------------------------------------------------------------------------
        static void Variants(string name, System.Func<Texture2D> shoot)
        {
            Shader.SetGlobalFloat(ProbeId, 1f);
            PaintRefl.On = true;
            Save(shoot(), name + "_OFF");
            Shader.SetGlobalFloat(ProbeId, 0f);
            foreach (bool nu in new[] { false, true })
            {
                PaintRefl.On = nu;
                Save(shoot(), name + (nu ? "_NEW" : "_OLD"));
            }
        }

        static void Classes(string name, System.Func<Texture2D> shoot)
        {
            PaintRefl.On = true;
            foreach (int d in new[] { 19, 20 })
            {
                Shader.SetGlobalFloat("_PSXPaintDebug", d);
                Save(shoot(), $"dbg{d}_{name}");
            }
            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
            // the old rule's glass, for the same pixels
            PaintRefl.On = false;
            Shader.SetGlobalFloat("_PSXPaintDebug", 12f);
            Save(shoot(), $"dbg12old_{name}");
            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
        }

        static void SetWater(bool wet, Camera cam)
        {
            Shader.SetGlobalFloat(PaintGloss.CarWetId, wet ? 1f : 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(wet ? 1f : 0f, 0f, wet && Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
            if (cam == null) return;
            if (wet) WeatherFx.Preview(Weather.Rain, cam, 2.5f); else WeatherFx.PreviewClear();
            Shader.SetGlobalFloat(PaintGloss.CarWetId, wet ? 1f : 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(wet ? 1f : 0f, 0f, wet && Rain2.On && Rain2.CarGlass ? 1f : 0f, 0f));
        }

        static void Parked(Transform root)
        {
            var block = new MaterialPropertyBlock();
            var rends = new List<Renderer>();
            PaintGloss.Collect(root, rends);
            foreach (var r in rends)
            {
                Vector3 a = r.transform.InverseTransformDirection(-root.forward);
                r.GetPropertyBlock(block);
                block.SetVector(PaintGloss.CarWindId, new Vector4(a.x, a.y, a.z, 0f));
                block.SetVector(PaintGloss.CarRunId, new Vector4(0f, 0f, CarLights.BlowRateLo, 0f));
                r.SetPropertyBlock(block);
            }
        }

        static void Road()
        {
            string scenePath = "Assets/PSXRacing/Scenes/" + Env("PR_SCENE", "BlueRidge") + ".unity";
            if (!File.Exists(scenePath)) { log.AppendLine("no scene " + scenePath); return; }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var cam = output != null ? output.GetComponent<Camera>() : Camera.main;
            if (cam == null) cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.targetTexture == null);
            if (cam == null) { log.AppendLine("road: no camera"); return; }
            Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            var player = Object.FindFirstObjectByType<CarController>();
            var sp = new GameObject("PR_Spot").transform;
            var start = GameObject.Find("StartLine") ?? GameObject.Find("Start") ?? GameObject.Find("SpawnPoint");
            Transform from = player != null ? player.transform : start != null ? start.transform : cam.transform;
            sp.SetPositionAndRotation(from.position, Quaternion.Euler(0f, from.eulerAngles.y, 0f));
            sp.position += sp.forward * float.Parse(Env("PR_AHEAD", "0"), System.Globalization.CultureInfo.InvariantCulture);
            if (Physics.Raycast(sp.position + Vector3.up * 5f, Vector3.down, out var hit, 50f)) sp.position = hit.point;
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                foreach (var r in cc.GetComponentsInChildren<Renderer>()) r.enabled = false;
            log.AppendLine($"road: scene {scenePath} camera {cam.name} spot {sp.position} yaw {sp.eulerAngles.y:0} hd {CarHD.Want}");
            cam.fieldOfView = 40f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
            var g = Object.FindFirstObjectByType<PSXGlobals>();
            string wetKey = Env("PR_WET", "rally_sedan_99");
            foreach (var (key, skin) in Shells)
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || skin >= def.SkinCount) { log.AppendLine($"  {key}:{skin} missing"); continue; }
                var shell = CarShell.Spawn(sp, def, skin, out _, solid: false);
                if (shell == null) { log.AppendLine($"  {key} spawn failed"); continue; }
                PSXTexDecode.StampTree(shell.gameObject);
                CarMatMask.Apply(def);
                var body = shell.Find("Body")?.GetComponent<Renderer>();
                var bm = body != null ? body.sharedMaterial : null;
                log.AppendLine($"  {key}:{skin} mask {(bm != null && bm.GetTexture(CarMatMask.MaskId) != null)} on {(bm != null ? bm.GetFloat(CarMatMask.OnId) : -1)} HD {(bm != null ? CarHD.Diag(bm) : "no body")}");
                Parked(shell);
                Remember(shell.GetComponentsInChildren<Renderer>(true));
                Vector3 c = sp.position, f = sp.forward, rt = sp.right;
                var eye = c + f * 4.6f - rt * 3.6f + Vector3.up * 1.55f;
                var rot = Quaternion.LookRotation(c + f * 0.3f + Vector3.up * 0.55f - eye);
                int hi = TimeOfDay.Noon;
                foreach (bool wet in key == wetKey ? new[] { false, true } : new[] { false })
                {
                    RaceHandoff.WeatherOverride = (int)(wet ? Weather.Rain : Weather.Clear);
                    Seasons.Invalidate();
                    if (sun != null) { TimeOfDay.Apply(hi, sun); Seasons.Invalidate(); TimeOfDay.Apply(hi, sun); }
                    if (g != null) g.Apply();
                    SetWater(wet, cam);
                    PaintGloss.WriteAll(shell, 1f);
                    cam.transform.SetPositionAndRotation(eye, rot);
                    StreetLights.Push(eye, cam.transform.forward);
                    CarReflections.CaptureNow(shell, cam);
                    System.Func<Texture2D> shoot = () => CarDotsShots.Render(cam, output, true);
                    System.Func<Texture2D> raw = () => CarDotsShots.Render(cam, output, false);
                    if (!wet)
                    {
                        Restore(); Remember(shell.GetComponentsInChildren<Renderer>(true));
                        Classes($"road_{key}", raw);
                        foreach (var cn in ColourNames)
                        {
                            Repaint(key, Colours[cn]);
                            Variants($"road_{key}_{cn}", shoot);
                        }
                    }
                    else
                        foreach (var cn in new[] { "white", "black" })
                        {
                            Repaint(key, Colours[cn]);
                            foreach (bool nu in new[] { false, true })
                            {
                                PaintRefl.On = nu;
                                Save(shoot(), $"wet_{key}_{cn}_{(nu ? "NEW" : "OLD")}");
                            }
                        }
                }
                SetWater(false, cam);
                Restore();
                CarReflections.Off();
                Object.DestroyImmediate(shell.gameObject);
            }
        }

        static void Studio()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvasGo = new GameObject("PR_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var panelGo = new GameObject("PR_Panel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panel = (RectTransform)panelGo.transform;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(1280f, 720f);
            var host = new GameObject("PR_Viewer");
            var viewer = host.AddComponent<CarViewer>();
            float yaw = float.Parse(Env("PR_YAW", "215"), System.Globalization.CultureInfo.InvariantCulture);
            SetWater(false, null);
            foreach (var (key, skin) in Shells)
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || skin >= def.SkinCount) { log.AppendLine($"  studio {key}:{skin} missing"); continue; }
                viewer.Show(def, skin);
                viewer.AttachStudio(panel);
                viewer.ResetStudioAngle();
                viewer.TurnBy(yaw - viewer.Yaw);
                viewer.Tick(0f, 0f);
                var rig = GameObject.Find("CarViewerRig");
                if (rig == null) { log.AppendLine("  studio: no rig"); continue; }
                PaintGloss.WriteAll(rig.transform, 1f);
                Parked(rig.transform);
                Remember(rig.GetComponentsInChildren<Renderer>(true));
                System.Func<Texture2D> shoot = () => { viewer.RenderNow(); return CarDotsShots.Read(viewer.StudioTexture); };
                Classes($"studio_{key}", shoot);
                foreach (var cn in ColourNames)
                {
                    Repaint(key, Colours[cn]);
                    Variants($"studio_{key}_{cn}", shoot);
                }
                Restore();
            }
            Object.DestroyImmediate(host);
            log.AppendLine("studio: done");
        }

        static void Save(Texture2D t, string name)
        {
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }
    }
}

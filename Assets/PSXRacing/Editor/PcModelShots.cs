using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.Props;
using Debug = UnityEngine.Debug;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND PCMODEL-1215: the computer on the modelled PC, outside play mode
    /// (batch, no sound, nothing played).
    ///   PcModelShots.Capture : OLD | NEW pictures of the computer at four window shapes
    ///                          (Screenshots/pcmodel: menu_old_*.png = the computer filling the window,
    ///                          stage_*.png = the stage), and the SIZE table: per shape the picture's
    ///                          size on the window, a canvas unit in pixels, the bezel's ring, the
    ///                          corner button against the picture.
    ///   PcModelShots.Cost    : the drawing time of the computer page at 1920 x 1080, OLD | NEW
    ///                          (each frame drawn and waited for; blocks alternated).
    ///   PcModelShots.Shaders : the delivery's two shaders compiled for Windows (D3D11, Vulkan) and
    ///                          Android (GLES3, Vulkan), every pass, vertex and fragment.
    /// Report: PSXRacing_pcmodel_shots.txt beside the project's Assets.
    /// </summary>
    public static partial class PcModelShots
    {
        static readonly (string name, int w, int h)[] Shapes =
        {
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1920, 1080),
            ("tablet_4x3", 1024, 768),
            ("owner_2000x1077", 2000, 1077),
        };
        /// <summary>Measured, not pictured.</summary>
        static readonly (string name, int w, int h)[] MoreShapes =
        {
            ("landscape_16x9_small", 1280, 720),
            ("desktop_4x3", 1440, 1080),
            ("desktop_5x4", 1280, 1024),
            ("ultrawide_21x9", 2560, 1080),
            ("portrait_3x4", 768, 1024),
        };

        static StringBuilder report;
        static string ReportPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_pcmodel_shots.txt");
        static void Line(string s) { report.AppendLine(s); Debug.Log("[PcModelShots] " + s); File.WriteAllText(ReportPath, report.ToString()); }

        const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static void Set(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, Inst);
            if (f == null) Debug.LogError("[PcModelShots] no field " + name); else f.SetValue(o, value);
        }
        static T Get<T>(object o, string name) where T : class
        {
            var f = o.GetType().GetField(name, Inst);
            return f != null ? f.GetValue(o) as T : null;
        }
        static void Call(object o, string name)
        {
            if (o == null) return;
            var m = o.GetType().GetMethod(name, Inst);
            if (m != null) m.Invoke(o, null);
        }

        static (string, object)[] F(params (string, object)[] f) => f;

        // ------------------------------------------------------------------
        //  building the two sides outside play mode
        // ------------------------------------------------------------------

        /// <summary>NEW: the house menu on the COMPUTER tab with the stage up, for a window of this size.</summary>
        static DeviceStage BuildNew((string name, int w, int h) size, (string, object)[] fields, out LifeHomeScreen screen, out RenderTexture rt)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);   // the window, as the previews say it
            PcModel.On = true;
            PcModel.EditStage = true;
            PcModel.LayoutOnly = false;
            var host = new GameObject("LifeHome");
            screen = host.AddComponent<LifeHomeScreen>();
            Set(screen, "tab", "computer");
            if (fields != null) foreach (var f in fields) Set(screen, f.Item1, f.Item2);
            typeof(LifeHomeScreen).GetMethod("Start", Inst).Invoke(screen, null);
            var stage = Get<DeviceStage>(screen, "deviceStage");
            rt = null;
            if (stage == null) return null;
            rt = new RenderTexture(size.w, size.h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            stage.Camera.targetTexture = rt;
            // The corner button is an overlay canvas, which no texture receives: on the stage's camera for the picture.
            var chrome = stage.Chrome;
            if (chrome != null)
            {
                foreach (var t in chrome.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DeviceStage.Layer;
                chrome.renderMode = RenderMode.ScreenSpaceCamera;
                chrome.worldCamera = stage.Camera;
                chrome.planeDistance = 0.05f;
                var cs = chrome.GetComponent<CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = size.h / MenuKit.DesignHeight; }
            }
            // The lamps are lit from LateUpdate, which nothing calls outside play mode.
            var ctl = stage.Device.Root.GetComponent<RetroPcControls>();
            Call(ctl, "Awake");
            Call(ctl, "LateUpdate");
            Canvas.ForceUpdateCanvases();
            foreach (var v in Object.FindObjectsByType<CarViewer>()) if (v != null && v.Studio) v.RenderNow();
            return stage;
        }

        /// <summary>OLD: the same page filling a window of this size, drawn by a camera (the previews' way).</summary>
        static Camera BuildOld((string name, int w, int h) size, (string, object)[] fields, out RenderTexture rt)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
            PcModel.On = false;
            PcModel.EditStage = false;
            PcModel.LayoutOnly = false;
            var cam = new GameObject("PreviewCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.04f, 0.09f);
            cam.orthographic = true;
            rt = new RenderTexture(size.w, size.h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            var host = new GameObject("LifeHome");
            var screen = host.AddComponent<LifeHomeScreen>();
            Set(screen, "tab", "computer");
            if (fields != null) foreach (var f in fields) Set(screen, f.Item1, f.Item2);
            typeof(LifeHomeScreen).GetMethod("Start", Inst).Invoke(screen, null);
            foreach (var c in Object.FindObjectsByType<Canvas>())
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = size.h / MenuKit.DesignHeight; }
            }
            Canvas.ForceUpdateCanvases();
            foreach (var v in Object.FindObjectsByType<CarViewer>()) if (v != null && v.Studio) v.RenderNow();
            return cam;
        }

        static void SavePng(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void Release(Camera cam, RenderTexture rt)
        {
            if (cam != null) cam.targetTexture = null;
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        // ------------------------------------------------------------------
        //  the size table
        // ------------------------------------------------------------------
        static void Measure(DeviceStage stage, (string name, int w, int h) size, string page)
        {
            stage.Frame();
            Physics.SyncTransforms();
            if (!stage.PictureOnWindow(out float pw, out float ph, out Rect box))
            {
                Line("SIZE " + size.name + " " + size.w + "x" + size.h + " page " + page + ": THE PICTURE IS NOT IN VIEW");
                return;
            }
            // The engine's own ray against the stage's (the game's pointer uses the engine's): the angle between them at the picture's top.
            if (page == "desktop" && stage.UvToScreen(new Vector2(0.5f, 1f), out var topPx))
            {
                var mine = stage.PixelRay(topPx);
                var engine = stage.Camera.ScreenPointToRay(topPx);
                bool hitE = stage.Device.ScreenUV(engine, out var uvE);
                Line("RAYCHECK " + size.name + " " + size.w + "x" + size.h + " at " + topPx.x.ToString("0") + "," + topPx.y.ToString("0") + ": the engine's ray is " +
                     Vector3.Angle(mine.direction, engine.direction).ToString("0.0000") + " degrees off the camera's own; through the engine's ray the picture point reads " +
                     (hitE ? uvE.x.ToString("0.0000") + "," + uvE.y.ToString("0.0000") : "NOTHING (it misses the glass)") + " (wanted 0.5000,1.0000); camera pixel " +
                     stage.Camera.pixelWidth + "x" + stage.Camera.pixelHeight + ", Screen " + Screen.width + "x" + Screen.height);
            }
            var feed = stage.Device.FeedPixels;
            float unitsHigh = 720f, unitsWide = unitsHigh * feed.x / feed.y;
            var homeCanvas = GameObject.Find("HomeCanvas");
            var cv = homeCanvas != null ? homeCanvas.GetComponent<Canvas>() : null;
            if (cv != null && cv.scaleFactor > 0.01f) { unitsHigh = feed.y / cv.scaleFactor; unitsWide = feed.x / cv.scaleFactor; }
            float unit = Mathf.Min(pw / unitsWide, ph / unitsHigh);
            // the face (the glass) on the window: what is left round it is the bezel's ring
            var pts = new List<Vector3>();
            stage.Device.FacePoints(pts);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var p in pts)
            {
                Vector2 sp = stage.WorldToPixel(p);
                x0 = Mathf.Min(x0, sp.x); x1 = Mathf.Max(x1, sp.x); y0 = Mathf.Min(y0, sp.y); y1 = Mathf.Max(y1, sp.y);
            }
            var back = stage.BackButtonOnWindow();
            bool clear = !back.Overlaps(box);
            // this page's own smallest type and target
            float minText = float.MaxValue, minTarget = float.MaxValue;
            string minTargetOf = "";
            if (homeCanvas != null)
            {
                foreach (var t in homeCanvas.GetComponentsInChildren<Text>(false))
                    if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && t.color.a > 0.05f) minText = Mathf.Min(minText, t.fontSize);
                var targets = new List<RectTransform>();
                foreach (var s in homeCanvas.GetComponentsInChildren<Selectable>(false)) if (s.isActiveAndEnabled && s.IsInteractable()) targets.Add((RectTransform)s.transform);
                foreach (var c in homeCanvas.GetComponentsInChildren<PcClick>(false)) if (c.isActiveAndEnabled) targets.Add((RectTransform)c.transform);
                foreach (var rtf in targets)
                {
                    Vector2 sz = rtf.rect.size;
                    var img = rtf.GetComponent<Image>();
                    if (img != null) { var pad = img.raycastPadding; sz.x -= pad.x + pad.z; sz.y -= pad.y + pad.w; }
                    float least = Mathf.Min(sz.x, sz.y);
                    if (least < minTarget) { minTarget = least; minTargetOf = rtf.gameObject.name + " " + sz.x.ToString("0") + "x" + sz.y.ToString("0") + " units"; }
                }
            }
            Line("SIZE " + size.name + " window " + size.w + "x" + size.h + " page " + page +
                 " | fov " + stage.UseFov.ToString("0.00") + " | picture " + pw.ToString("0") + " x " + ph.ToString("0") + " px (" +
                 (100f * pw * ph / (size.w * (float)size.h)).ToString("0") + "% of the window; box " + box.xMin.ToString("0") + "," + box.yMin.ToString("0") + " to " +
                 box.xMax.ToString("0") + "," + box.yMax.ToString("0") + ")" +
                 " | 1 unit = " + unit.ToString("0.000") + " px (canvas " + unitsWide.ToString("0") + " x " + unitsHigh.ToString("0") + " units)" +
                 " | this page: smallest type " + minText.ToString("0") + " units = " + (minText * unit).ToString("0.0") + " px, smallest target " + minTargetOf +
                 " = " + (minTarget * unit).ToString("0.0") + " px" +
                 " | bezel ring px left " + x0.ToString("0") + " right " + (size.w - x1).ToString("0") + " top " + (size.h - y1).ToString("0") + " bottom " + y0.ToString("0") +
                 " | corner button " + back.width.ToString("0") + " x " + back.height.ToString("0") + " px at " + back.xMin.ToString("0") + "," + back.yMin.ToString("0") +
                 (clear ? ", clear of the picture" : ", OVER THE PICTURE"));
        }

        static readonly (string label, (string, object)[] fields)[] Pages =
        {
            ("desktop", new (string, object)[] { ("pcView", "desktop") }),
            ("map", new (string, object)[] { ("pcView", "map") }),
            ("dealer_lineup", new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer") }),
            ("dealer_car", new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0) }),
            ("events_board", new (string, object)[] { ("pcView", "site"), ("pcPlace", "events") }),
            ("site_mechanic", new (string, object)[] { ("pcView", "site"), ("pcPlace", "mechanic") }),
        };

        public static void Capture()
        {
            report = new StringBuilder();
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "pcmodel");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight, picsWas = DealerPics.On;
            bool modelWas = PcModel.On, stageWas = PcModel.EditStage, layoutWas = PcModel.LayoutOnly;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = false;
                DealerPics.On = true;
                HomePcPreview.PcModelCareer();
                var pages = new List<(string label, (string, object)[] fields)>(Pages);
                for (int i = 0; i < pages.Count; i++)
                    if (pages[i].label == "events_board") pages[i] = ("events_board", new (string, object)[] { ("pcView", "site"), ("pcPlace", Places.BoardId) });
                Line("PCMODEL SHOTS " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " (EDITOR, outside play mode)");
                // (one build thrown away: a career's first open says its one-time notices on a toast, which would be on the first picture only)
                try { var prime = BuildOld(Shapes[1], pages[0].fields, out var primeRt); Release(prime, primeRt); } catch (System.Exception) { }
                foreach (var pg in pages)
                {
                    foreach (var size in Shapes)
                    {
                        // ---- OLD: the computer filling the window ----
                        try
                        {
                            var cam = BuildOld(size, pg.fields, out var ortOld);
                            cam.Render();
                            SavePng(ortOld, Path.Combine(outDir, "menu_old_" + pg.label + "_" + size.name + ".png"));
                            Release(cam, ortOld);
                        }
                        catch (System.Exception e) { Line("OLD " + pg.label + " " + size.name + " THREW " + (e.InnerException ?? e)); }
                        // ---- NEW: on the model ----
                        try
                        {
                            var stage = BuildNew(size, pg.fields, out var screen, out var rt);
                            if (stage == null) { Line("NEW " + pg.label + " " + size.name + ": NO STAGE (the prefab did not load)"); MenuKit.ScreenSizeOverride = Vector2.zero; continue; }
                            stage.RenderNow();
                            SavePng(rt, Path.Combine(outDir, "stage_" + pg.label + "_" + size.name + ".png"));
                            Measure(stage, size, pg.label);
                            if (pg.label == "desktop" && stage.Device.FeedCamera != null && stage.Device.FeedCamera.targetTexture != null && size.name == "landscape_16x9")
                                SavePng(stage.Device.FeedCamera.targetTexture, Path.Combine(outDir, "feed_desktop_1280x960.png"));
                            Release(stage.Camera, rt);
                        }
                        catch (System.Exception e) { Line("NEW " + pg.label + " " + size.name + " THREW " + (e.InnerException ?? e)); }
                    }
                }
                // ---- more shapes, measured on the desktop page (no picture) ----
                foreach (var size in MoreShapes)
                {
                    try
                    {
                        var stage = BuildNew(size, pages[0].fields, out var screen, out var rt);
                        if (stage == null) continue;
                        Measure(stage, size, pages[0].label);
                        Release(stage.Camera, rt);
                    }
                    catch (System.Exception e) { Line("NEW " + size.name + " THREW " + (e.InnerException ?? e)); }
                }
                // ---- the rest pose, one picture: what the move in starts from ----
                try
                {
                    var size = Shapes[1];
                    var stage = BuildNew(size, pages[0].fields, out var screen, out var rt);
                    if (stage != null)
                    {
                        stage.Frame();
                        float aspect = size.w / (float)size.h;
                        stage.Device.RestPose(aspect, out var rp, out var rr, out float rf);
                        Physics.SyncTransforms();
                        Canvas.ForceUpdateCanvases();
                        if (stage.Device.FeedCamera != null) stage.Device.FeedCamera.Render();
                        stage.Camera.transform.SetPositionAndRotation(rp, rr);
                        stage.Camera.fieldOfView = rf;
                        stage.Camera.Render();
                        SavePng(rt, Path.Combine(outDir, "stage_restpose_" + size.name + ".png"));
                        Release(stage.Camera, rt);
                    }
                }
                catch (System.Exception e) { Line("REST POSE THREW " + (e.InnerException ?? e)); }
                Line("PCMODEL SHOTS DONE");
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                DealerPics.On = picsWas;
                PcModel.On = modelWas;
                PcModel.EditStage = stageWas;
                PcModel.LayoutOnly = layoutWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            if (Application.isBatchMode && !noExit) EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------
        //  the drawing time, OLD | NEW, 1920 x 1080
        // ------------------------------------------------------------------
        static double Median(List<double> v)
        {
            if (v.Count == 0) return 0;
            v.Sort();
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) * 0.5;
        }

        static void Sync(RenderTexture rt, Texture2D one)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            RenderTexture.active = prev;
        }

        public static void Cost()
        {
            report = new StringBuilder();
            if (File.Exists(ReportPath)) report.Append(File.ReadAllText(ReportPath));
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, picsWas = DealerPics.On;
            bool modelWas = PcModel.On, stageWas = PcModel.EditStage, layoutWas = PcModel.LayoutOnly;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                DealerPics.On = true;
                HomePcPreview.PcModelCareer();
                var size = ("cost_1920x1080", 1920, 1080);
                var one = new Texture2D(1, 1, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };   // (a new scene unloads what nothing holds)
                foreach (var pg in new[] { Pages[0], Pages[1], Pages[2] })
                {
                    var olds = new List<double>();
                    var news = new List<double>();
                    var feeds = new List<double>();
                    const int Warm = 8, N = 40;
                    for (int block = 0; block < 3; block++)
                    {
                        var cam = BuildOld(size, pg.fields, out var ortOld);
                        for (int i = 0; i < Warm + N; i++)
                        {
                            var sw = Stopwatch.StartNew();
                            cam.Render();
                            Sync(ortOld, one);
                            sw.Stop();
                            if (i >= Warm) olds.Add(sw.Elapsed.TotalMilliseconds);
                        }
                        Release(cam, ortOld);
                        var stage = BuildNew(size, pg.fields, out var screen, out var rt);
                        if (stage == null) { Line("COST: NO STAGE"); return; }
                        stage.RenderNow();
                        var feed = stage.Device.FeedCamera;
                        for (int i = 0; i < Warm + N; i++)
                        {
                            var sw = Stopwatch.StartNew();
                            if (feed != null) { feed.Render(); Sync(feed.targetTexture, one); }
                            double feedMs = sw.Elapsed.TotalMilliseconds;
                            stage.Camera.Render();
                            Sync(rt, one);
                            sw.Stop();
                            if (i >= Warm) { news.Add(sw.Elapsed.TotalMilliseconds); feeds.Add(feedMs); }
                        }
                        Release(stage.Camera, rt);
                    }
                    double mo = Median(olds), mn = Median(news), mf = Median(feeds);
                    Line("COST " + pg.label + " 1920x1080 EDITOR, drawn and waited for, " + olds.Count + " frames a side in 3 alternated blocks: OLD " +
                         mo.ToString("0.00") + " ms | NEW " + mn.ToString("0.00") + " ms (of it the CRT's 1280x960 feed " + mf.ToString("0.00") +
                         " ms) | NEW - OLD " + (mn - mo).ToString("+0.00;-0.00") + " ms");
                }
                Object.DestroyImmediate(one);
                Line("PCMODEL COST DONE");
            }
            catch (System.Exception e) { Line("COST THREW " + (e.InnerException ?? e)); }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                DealerPics.On = picsWas;
                PcModel.On = modelWas;
                PcModel.EditStage = stageWas;
                PcModel.LayoutOnly = layoutWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
            }
            if (Application.isBatchMode && !noExit) EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------
        //  the delivery's two shaders, for both targets
        // ------------------------------------------------------------------
        public static void Shaders()
        {
            report = new StringBuilder();
            if (File.Exists(ReportPath)) report.Append(File.ReadAllText(ReportPath));
            int fails = 0, runs = 0;
            try
            {
                var plats = new (string name, ShaderCompilerPlatform plat, BuildTarget bt)[]
                {
                    ("Windows D3D11", ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64),
                    ("Windows Vulkan", ShaderCompilerPlatform.Vulkan, BuildTarget.StandaloneWindows64),
                    ("Android GLES3", ShaderCompilerPlatform.GLES3x, BuildTarget.Android),
                    ("Android Vulkan", ShaderCompilerPlatform.Vulkan, BuildTarget.Android),
                };
                foreach (string name in new[] { "PSXRacing/Props/Retro PC Display", "PSXRacing/Props/Indicator" })
                {
                    var sh = Shader.Find(name);
                    if (sh == null) { Line("SHADER " + name + ": NOT IN THE PROJECT"); fails++; continue; }
                    var data = ShaderUtil.GetShaderData(sh);
                    for (int si = 0; si < data.SubshaderCount; si++)
                    {
                        var sub = data.GetSubshader(si);
                        for (int pi = 0; pi < sub.PassCount; pi++)
                        {
                            var pass = sub.GetPass(pi);
                            foreach (var pl in plats)
                            {
                                var line = new StringBuilder("SHADER " + name + " subshader " + si + " pass " + pi + " " + pl.name + ": ");
                                foreach (var st in new[] { ShaderType.Vertex, ShaderType.Fragment })
                                {
                                    var info = pass.CompileVariant(st, new string[0], pl.plat, pl.bt, true);
                                    runs++;
                                    int errs = 0;
                                    if (info.Messages != null)
                                        foreach (var m in info.Messages)
                                            if (m.severity == ShaderCompilerMessageSeverity.Error) { errs++; if (errs <= 2) line.Append("[" + m.message + " " + Path.GetFileName(m.file) + ":" + m.line + "] "); }
                                    if (!info.Success || errs > 0) { fails++; line.Append(st + " FAIL (" + errs + " errors) "); }
                                    else line.Append(st + " ok (" + (info.ShaderData != null ? info.ShaderData.Length : 0) + " bytes) ");
                                }
                                Line(line.ToString());
                            }
                        }
                    }
                    int msgs = ShaderUtil.GetShaderMessageCount(sh);
                    Line("SHADER " + name + ": " + msgs + " message(s) from its import" + (ShaderUtil.ShaderHasError(sh) ? ", HAS AN ERROR" : ""));
                    if (ShaderUtil.ShaderHasError(sh)) fails++;
                }
            }
            catch (System.Exception e) { Line("SHADERS THREW " + e); fails++; }
            Line(fails == 0 ? "PCMODEL SHADERS OK (" + runs + " compiles)" : "PCMODEL SHADERS FAIL " + fails + " of " + runs);
            if (Application.isBatchMode && !noExit) EditorApplication.Exit(0);
        }

        /// <summary>
        /// One Unity job for the edit-mode work. PSX_PCMODEL_JOBS = a comma list, in this order
        /// (default all): crtold, crtnew (HomePcPreview.CaptureCrt1215, the layout check on the CRT's
        /// canvas, OLD then NEW), shots, cost, shaders.
        /// </summary>
        public static void Jobs()
        {
            string want = System.Environment.GetEnvironmentVariable("PSX_PCMODEL_JOBS");
            if (string.IsNullOrEmpty(want)) want = "crtold,crtnew,shots,cost,shaders";
            var set = new HashSet<string>(want.Split(','));
            if (File.Exists(ReportPath)) File.Delete(ReportPath);
            noExit = true;
            try
            {
                foreach (string mode in new[] { "old", "new" })
                {
                    if (!set.Contains("crt" + mode)) continue;
                    System.Environment.SetEnvironmentVariable("PSX_CRT_MODE", mode);
                    try { HomePcPreview.CaptureCrt1215(); } catch (System.Exception e) { Debug.LogError("[PcModelShots] crt " + mode + ": " + e); }
                }
                System.Environment.SetEnvironmentVariable("PSX_CRT_MODE", null);
                if (set.Contains("shots")) { try { Capture(); } catch (System.Exception e) { Debug.LogError("[PcModelShots] shots: " + e); } }
                if (set.Contains("cost")) { try { Cost(); } catch (System.Exception e) { Debug.LogError("[PcModelShots] cost: " + e); } }
                if (set.Contains("shaders")) { try { Shaders(); } catch (System.Exception e) { Debug.LogError("[PcModelShots] shaders: " + e); } }
            }
            finally
            {
                noExit = false;
                Debug.Log("[PcModelShots] JOBS DONE " + want);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
        }

        static bool noExit;

        /// <summary>(round MENUS-1217 r2) The computer on the 3D stage at 2000 x 1077, dark and light theme:
        /// stage_&lt;label&gt;.png in <paramref name="outDir"/>. The caller has the career and the switches set.</summary>
        public static void Stage1217(string outDir, string label, (string, object)[] fields)
        {
            var size = ("win_2000x1077", 2000, 1077);
            bool modelWas = PcModel.On, layoutWas = PcModel.LayoutOnly, stageWas = PcModel.EditStage;
            try
            {
                var stage = BuildNew(size, fields, out var screen, out var rt);
                if (stage == null) { Debug.Log("[M1217] NO STAGE " + label); return; }
                stage.RenderNow();
                SavePng(rt, System.IO.Path.Combine(outDir, "stage_" + label + ".png"));
                Release(stage.Camera, rt);
            }
            catch (System.Exception e) { Debug.LogError("[M1217] STAGE THREW " + label + ": " + (e.InnerException ?? e)); }
            finally { PcModel.On = modelWas; PcModel.LayoutOnly = layoutWas; PcModel.EditStage = stageWas; MenuKit.ScreenSizeOverride = Vector2.zero; }
        }
    }
}

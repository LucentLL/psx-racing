using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WET SSR v2 (12-07, afterdark round 2; WetSSR2.cs): the EDIT-MODE proof of the row "wetssr2". Charlotte opened as
    /// the PC build has it (run with PSX_PROFILE=PC, PSX_HD=1), rain at night and at dusk (RAIN 2's ground preview and
    /// the world in the water on), the player's car stood on the road at a logged pose, the game's chase pose, every
    /// frame through PSXScreenshotTool.ShotAs (PSX/Blit, the film grade) at the owner's 3832 x 2054. No play mode, no
    /// sound, no rain particles. NightR1Shots' harness, cut down to this row.
    ///
    ///   -executeMethod PSXRacing.EditorTools.WetSSR2Shots.Run
    ///   PSX_W2_PLACES = id~E~edge~s~fx~fz;...   (NightR1Shots' logged poses)
    ///   PSX_W2_MODES = old,new,near,nonm,new@film@stretch@boost@halflength (near / nonm: the row with / without its
    ///                  near passes; @: a tuning sweep)   PSX_W2_WEATHERS = nightrain,duskrain
    ///   PSX_W2_PASS = ids: a slow pass there (PSX_W2_PASSN frames, PSX_W2_PASSSTEP m apart: 0.139 = 30 km/h at 60 fps),
    ///                 OLD and NEW, night rain
    ///   PSX_W2_TIME = ids: the cost there, night rain (frames OLD | NEW; the wet renderers cloned x8; the mips alone)
    ///   PSX_W2_COMPILE = 1: PSX/Lit's passes for D3D11 and GLES3 (errors, DXBC instructions, samplers), and against
    ///                    "PSX/LitW2Base" (mountain-nm's, when the job copied it in) byte for byte
    /// Output: Screenshots/wetssr2/... and wetssr2_log.txt.
    /// </summary>
    public static class WetSSR2Shots
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        static StringBuilder log;
        static string logPath;
        static readonly float Film0 = WetSSR2.FilmCone, Pool0 = WetSSR2.PoolCone, Stretch0 = WetSSR2.Stretch, Boost0 = WetSSR2.EmitterBoost, Half0 = WetSSR2.MaxHalfLength;
        static readonly bool Near0 = WetSSR2.NearPass;

        static string Env(string k, string def) => System.Environment.GetEnvironmentVariable(k) ?? def;
        static float F(string s) => float.Parse(s, Ci);

        static void SetMode(string m)
        {
            // old | new | nonm / near (the row without / with its near passes) | new@film@stretch[@boost[@halflength]]
            // (a tuning sweep)
            WetSSR2.On = m != "old";
            WetSSR2.NearPass = m == "near" || (m != "nonm" && Near0);
            WetSSR2.FilmCone = Film0; WetSSR2.PoolCone = Pool0; WetSSR2.Stretch = Stretch0; WetSSR2.EmitterBoost = Boost0; WetSSR2.MaxHalfLength = Half0;
            var p = m.Split('@');
            if (p.Length >= 3) { WetSSR2.FilmCone = F(p[1]); WetSSR2.Stretch = F(p[2]); }
            if (p.Length >= 4) WetSSR2.EmitterBoost = F(p[3]);
            if (p.Length >= 5) WetSSR2.MaxHalfLength = F(p[4]);
        }

        static void Flush()
        {
            try { if (logPath != null) File.WriteAllText(logPath, log.ToString()); } catch (System.Exception) { }
        }

        public static void Run()
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "wetssr2");
            Directory.CreateDirectory(dir);
            log = new StringBuilder("WETSSR2 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            logPath = Path.Combine(dir, "wetssr2_log.txt");
            int code = 0;
            bool on0 = WetSSR2.On, near0 = WetSSR2.NearPass;
            try
            {
                {
                    var st = Texture.anisotropicFiltering;
                    log.Append($"profile PC {PlatformProfile.PC} HD want {TextureHD.Want} REFLECTIONS pref {ReflectionPrefs.On} row default {WetSSR2.Default} " +
                               $"film {Film0} pool {Pool0} stretch {Stretch0} anisotropic {st} quality {QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
                               $"device {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}\n");
                }
                if (Env("PSX_W2_COMPILE", "0") == "1") CompileCheck();
                if (Env("PSX_W2_MIPFMT", "0") == "1") { MipFormats(int.Parse(Env("PSX_W2_W", "3832"), Ci), int.Parse(Env("PSX_W2_H", "2054"), Ci)); log.Append("WETSSR2 OK (mip formats only)\n"); return; }
                Flush();
                if (Env("PSX_W2_COMPILEONLY", "0") == "1") { log.Append("WETSSR2 OK (compile only)\n"); return; }
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                int h = int.Parse(Env("PSX_W2_H", "2054"), Ci);
                int wpx = int.Parse(Env("PSX_W2_W", "3832"), Ci);
                PSXScreenshotTool.HeightOverride = h;
                PSXScreenshotTool.AspectOverride = wpx / (float)h;
                TexturePrefs.Enhanced = true;
                foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var chase = cam.GetComponent<ChaseCamera>() ?? Object.FindAnyObjectByType<ChaseCamera>();
                string[] modes = Env("PSX_W2_MODES", "old,new").Split(',');
                string[] weathers = Env("PSX_W2_WEATHERS", "nightrain,duskrain").Split(',');
                string[] passIds = Env("PSX_W2_PASS", "").Split(',');
                string[] timeIds = Env("PSX_W2_TIME", "").Split(',');
                string places = Env("PSX_W2_PLACES", "wtradeB~E~6691~20.0~0.97~-0.25");

                foreach (var spec in places.Split(';'))
                {
                    var f = spec.Trim().Split('~');
                    if (f.Length < 6 || f[1] != "E") continue;
                    string id = f[0];
                    int ei = int.Parse(f[2], Ci);
                    if (ei < 0 || ei >= map.edges.Length) { log.Append(id + ": no edge " + f[2] + "\n"); continue; }
                    var ed = map.edges[ei];
                    float s0 = F(f[3]);
                    var q = ed.PointAt(s0); var tt = ed.TangentAt(s0);
                    if (Vector2.Dot(tt, new Vector2(F(f[4]), F(f[5]))) < 0f) tt = -tt;
                    var t3 = new Vector3(tt.x, 0f, tt.y).normalized;
                    var right = Vector3.Cross(Vector3.up, t3).normalized;
                    var pos = new Vector3(q.x, ed.YAt(s0), q.y) + right * Mathf.Clamp(ed.width * 0.25f, 1.6f, 5.5f);
                    world.EnsureRing(pos, 1);
                    if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out var hit, 8f)) pos = hit.point;
                    pos += Vector3.up * 0.45f;
                    var rot = Quaternion.LookRotation(t3);
                    if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
                    Vector3 cp; Quaternion cr; float vf;
                    try
                    {
                        System.Enum.TryParse("Chase", true, out ChaseCamera.View view);
                        ChaseCamera.SteadyPose(view, wpx / (float)h, 0f, chase != null ? chase.speedFullMps : 50f, player.transform,
                                               ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out cp, out cr, out vf, out _);
                    }
                    catch (System.Exception ex)
                    {
                        log.Append("chase pose fallback: " + ex.Message + "\n");
                        cp = pos - t3 * 6.5f + Vector3.up * 2.3f;
                        cr = Quaternion.LookRotation(pos + Vector3.up * 0.8f + t3 * 12f - cp);
                        vf = cam.fieldOfView;
                    }
                    log.Append(string.Format(Ci, "{0}\tedge e{1} '{2}' s {3:0.0}\tcar ({4:0.0}, {5:0.00}, {6:0.0}) fwd ({7:0.00}, {8:0.00})\n",
                                             id, ei, ed.name, s0, pos.x, pos.y, pos.z, t3.x, t3.z));
                    float baseFov = cam.fieldOfView;
                    cam.fieldOfView = vf;
                    try
                    {
                        foreach (var wn in weathers)
                        {
                            Weather(cam, sun, wn);
                            cam.transform.SetPositionAndRotation(cp, cr);
                            Rain2Driver.Preview(cam, 1f, 1f);
                            foreach (var m in modes)
                            {
                                SetMode(m);
                                Push(cam, cp, cr);
                                PSXScreenshotTool.ShotAs(cam, $"wetssr2/{id}_{wn}_{m}", cp, cr);
                                log.Append($"    {id}_{wn}_{m}\n");
                            }
                            Flush();
                        }
                        if (System.Array.IndexOf(passIds, id) >= 0) SlowPass(cam, sun, id, cp, cr, t3, car, player, pos, rot);
                        if (System.Array.IndexOf(timeIds, id) >= 0)
                        {
                            Weather(cam, sun, "nightrain");
                            Rain2Driver.Preview(cam, 1f, 1f);
                            cam.transform.SetPositionAndRotation(cp, cr);
                            Cost(cam, wpx, h);
                        }
                    }
                    finally { cam.fieldOfView = baseFov; }
                    Flush();
                    world.DropAll();
                }
                log.Append("WETSSR2 OK\n");
            }
            catch (System.Exception ex) { log.Append("WETSSR2 FAILED " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                WetSSR2.On = on0; WetSSR2.NearPass = near0;
                WetSSR2.FilmCone = Film0; WetSSR2.PoolCone = Pool0; WetSSR2.Stretch = Stretch0; WetSSR2.EmitterBoost = Boost0; WetSSR2.MaxHalfLength = Half0;
                SunShadows.HoldSky = false;
                PSXScreenshotTool.HeightOverride = 0;
                PSXScreenshotTool.AspectOverride = 0f;
                WetReflections.PreviewSet(null, -1);
                Rain2Driver.PreviewClear();
                File.WriteAllText(logPath, log.ToString());
                Debug.Log("[WetSSR2]\n" + log);
                // here, not after the block: the compile-only and mip-format runs return from inside the try, and a
                // batch editor that is not told to exit idles on (12-07, a7)
                if (Application.isBatchMode) EditorApplication.Exit(code);
            }
        }

        /// <summary>nightrain / duskrain: the hour, rain, the lamps, the world in the water on for this camera.</summary>
        static void Weather(Camera cam, Light sun, string wn)
        {
            int hour = wn.StartsWith("dusk") ? TimeOfDay.Dusk : TimeOfDay.Night;
            RaceHandoff.CalendarDay = 320;
            RaceHandoff.WeatherOverride = (int)PSXRacing.Weather.Rain;
            TimeOfDay.Apply(hour, sun);
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) lights.PreviewBuild(true);
            WetReflections.PreviewSet(cam, 1);
            log.Append(string.Format(Ci, "  {0}: hour {1} wet {2:0.00} night {3:0.00}\n", wn, hour, Shader.GetGlobalFloat("_PSXWetness"), Shader.GetGlobalFloat("_PSXNight")));
        }

        static void Push(Camera cam, Vector3 eye, Quaternion r)
        {
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            CarLights.PushGlobals();
            StreetLights.Push(eye, r * Vector3.forward);
        }

        // ------------------------------------------------------------------
        //  THE SLOW PASS: the car and the chase camera moved along the road
        //  PSX_W2_PASSSTEP m a frame (0.139: 30 km/h at 60 fps), OLD and NEW,
        //  night rain - what shimmers is what changes frame to frame (scored
        //  by the sheet script on the wet road's pixels).
        // ------------------------------------------------------------------
        static void SlowPass(Camera cam, Light sun, string id, Vector3 cp, Quaternion cr, Vector3 t3, CarController car, GameObject player, Vector3 carPos, Quaternion carRot)
        {
            int n = int.Parse(Env("PSX_W2_PASSN", "8"), Ci);
            float step = F(Env("PSX_W2_PASSSTEP", "0.139"));
            string wn = Env("PSX_W2_PASSWX", "nightrain");
            Weather(cam, sun, wn);
            try
            {
                foreach (var m in new[] { "old", "new" })
                {
                    SetMode(m);
                    for (int i = 0; i < n; i++)
                    {
                        float d = step * i;
                        if (car != null) car.TeleportTo(carPos + t3 * d, carRot); else player.transform.SetPositionAndRotation(carPos + t3 * d, carRot);
                        var e = cp + t3 * d;
                        cam.transform.SetPositionAndRotation(e, cr);
                        Rain2Driver.Preview(cam, 1f, 1f);
                        Push(cam, e, cr);
                        PSXScreenshotTool.ShotAs(cam, $"wetssr2/pass_{id}_{wn}_{m}_{i:00}", e, cr);
                    }
                    log.Append(string.Format(Ci, "    PASS {0} {1} {2}: {3} frames {4:0.000} m apart\n", id, wn, m, n, step));
                    Flush();
                }
            }
            finally
            {
                if (car != null) car.TeleportTo(carPos, carRot); else player.transform.SetPositionAndRotation(carPos, carRot);
                cam.transform.SetPositionAndRotation(cp, cr);
                SetMode("old");
            }
        }

        // ------------------------------------------------------------------
        //  THE COST (night rain, the chase pose, the owner's size). Renders
        //  of the camera into a target, 6 a block, drained by a 1-pixel read;
        //  OLD and the row interleaved (OLD, row, OLD) so drift cancels.
        //  (1) FRAME: the frame as it is (the copy's mips once, the pass
        //      once) - the direct answer, at the frame's own noise.
        //  (2) AMPLIFIED: every WET renderer in view cloned 7 times in place
        //      (NightR1Shots v3's method): the WetSSR pass shades its pixels
        //      8 times a frame (no depth test in that pass: every clone's
        //      fragments run), the copy and its mips stay once; the row's
        //      per-frame pass cost = diff / 8.
        //  (3) MIPS: GenerateMips on a 3832 x 2054 sRGB copy with a mip
        //      chain, 20 a block, against an empty block: per call.
        // ------------------------------------------------------------------
        static void Cost(Camera cam, int w, int h)
        {
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Drain(RenderTexture t)
            {
                var prev = RenderTexture.active;
                RenderTexture.active = t;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                one.Apply();
                RenderTexture.active = prev;
            }
            double Frame(string m)
            {
                SetMode(m);
                Push(cam, cam.transform.position, cam.transform.rotation);
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                Drain(rt);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 6; i++)
                {
                    CarLights.PushGlobals();
                    StreetLights.Push(cam.transform.position, cam.transform.forward);
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                }
                Drain(rt);
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds / 6;
            }
            void Stats(string what, string row, int K, int amp)
            {
                var dOld = new List<double>(); var dNew = new List<double>(); var diffs = new List<double>();
                Frame("old"); Frame(row);
                for (int k = 0; k < K; k++)
                {
                    double a = Frame("old"), b = Frame(row), c = Frame("old");
                    dOld.Add(0.5 * (a + c)); dNew.Add(b); diffs.Add(b - 0.5 * (a + c));
                }
                dOld.Sort(); dNew.Sort(); diffs.Sort();
                double mean = 0, sd = 0; foreach (var d in diffs) mean += d; mean /= diffs.Count;
                foreach (var d in diffs) sd += (d - mean) * (d - mean); sd = System.Math.Sqrt(sd / (diffs.Count - 1));
                double se = sd / System.Math.Sqrt(K);
                log.Append(string.Format(Ci, "    COST {0} {1}: OLD median {2:0.000} ms, {1} median {3:0.000} ms, diff median {4:+0.000;-0.000} ms (mean {5:+0.000;-0.000}, se {6:0.000}, {7} triples); PER FRAME (/ {8}): median {9:+0.0000;-0.0000} ms, mean {10:+0.0000;-0.0000}, se {11:0.0000}\n",
                                         what, row, dOld[K / 2], dNew[K / 2], diffs[K / 2], mean, se, K, amp, diffs[K / 2] / amp, mean / amp, se / amp));
                Flush();
            }
            var clones = new List<GameObject>();
            SunShadows.HoldSky = true;
            bool async0 = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                // warm both variants (no placeholder in a timed frame)
                Frame("old"); Frame("new"); Frame("near");
                Stats("FRAME", "new", 12, 1);
                // (2) the wet renderers in view, cloned
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                const int M = 8;
                int nr = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy || r.gameObject.name == "WetSSR2CostClone") continue;
                    if ((r.renderingLayerMask & WetReflections.WetRenderingLayer) == 0 || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    nr++;
                    MaterialPropertyBlock pb = null;
                    if (r.HasPropertyBlock()) { pb = new MaterialPropertyBlock(); r.GetPropertyBlock(pb); }
                    for (int k = 1; k < M; k++)
                    {
                        var go = new GameObject("WetSSR2CostClone") { hideFlags = HideFlags.DontSave };
                        go.layer = r.gameObject.layer;
                        go.transform.SetParent(r.transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                        var r2 = go.AddComponent<MeshRenderer>();
                        r2.sharedMaterials = r.sharedMaterials;
                        r2.renderingLayerMask = r.renderingLayerMask;
                        RendererBits.Copy(r, r2);
                        r2.shadowCastingMode = ShadowCastingMode.Off;
                        r2.receiveShadows = r.receiveShadows;
                        if (pb != null) r2.SetPropertyBlock(pb);
                        clones.Add(go);
                    }
                }
                double plain = 0; for (int i = 0; i < 3; i++) plain += Frame("old"); plain /= 3;
                log.Append(string.Format(Ci, "    COST AMPLIFIED: {0} wet renderers in view, {1} clones (x{2}); OLD frame {3:0.000} ms\n", nr, clones.Count, M, plain));
                Flush();
                Frame("new"); Frame("near");
                Stats("AMPLIFIED", "new", 16, M);
                Stats("AMPLIFIED", "near", 16, M);
                foreach (var go in clones) if (go != null) Object.DestroyImmediate(go);
                clones.Clear();
                // (3) the mips alone
                // the game's: the frame's sRGB format at HALF size, the whole chain, after the half-size blit (a
                // 6-level chain cost the same as 12, r2\a8; the full-size chain 0.29 ms, r2\a5)
                var mip = new RenderTexture(new RenderTextureDescriptor(Mathf.Max(w / 2, 1), Mathf.Max(h / 2, 1), RenderTextureFormat.ARGB32, 0)
                {
                    sRGB = true, useMipMap = true, autoGenerateMips = false, msaaSamples = 1,
                });
                mip.Create();
                var cbM = new CommandBuffer { name = "WetSSR2 mips" };
                for (int i = 0; i < 20; i++) { cbM.Blit(rt, mip); cbM.GenerateMips(mip); }
                var cb0 = new CommandBuffer { name = "WetSSR2 empty" };
                cb0.SetRenderTarget(mip);
                double Block(CommandBuffer cb)
                {
                    Drain(rt);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Graphics.ExecuteCommandBuffer(cb);
                    Drain(mip);
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds;
                }
                Block(cbM); Block(cb0);
                var per = new List<double>();
                for (int k = 0; k < 12; k++) { double a = Block(cb0), b = Block(cbM), c = Block(cb0); per.Add((b - 0.5 * (a + c)) / 20.0); }
                per.Sort();
                double pm = 0; foreach (var v in per) pm += v; pm /= per.Count;
                log.Append(string.Format(Ci, "    COST MIPS {0}x{1} sRGB, {2} levels: the half-size blit + GenerateMips median {3:0.0000} ms a frame (mean {4:0.0000}, min {5:0.0000}, max {6:0.0000}; 12 blocks of 20)\n",
                                         mip.width, mip.height, mip.mipmapCount, per[per.Count / 2], pm, per[0], per[per.Count - 1]));
                cbM.Release(); cb0.Release();
                mip.Release(); Object.DestroyImmediate(mip);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async0;
                foreach (var go in clones) if (go != null) Object.DestroyImmediate(go);
                SunShadows.HoldSky = false;
                Object.DestroyImmediate(one);
                rt.Release(); Object.DestroyImmediate(rt);
                SetMode("old");
                if (globals != null) globals.Apply();
                Flush();
            }
        }

        // ------------------------------------------------------------------
        //  THE MIP CHAIN'S PRICE BY FORMAT (PSX_W2_MIPFMT=1): a frame-sized
        //  copy (a blit from an sRGB frame) and GenerateMips on it, 20 a
        //  block, drained, against an empty block - per call.
        // ------------------------------------------------------------------
        static void MipFormats(int w, int h)
        {
            var src = new RenderTexture(new RenderTextureDescriptor(w, h, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, 0));
            src.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            void Drain(RenderTexture t)
            {
                var prev = RenderTexture.active; RenderTexture.active = t;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply();
                RenderTexture.active = prev;
            }
            var fmts = new[] {
                UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB,
                UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,
                UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                UnityEngine.Experimental.Rendering.GraphicsFormat.A2B10G10R10_UNormPack32 };
            var cases = new List<(UnityEngine.Experimental.Rendering.GraphicsFormat f, bool uav, int mips)>();
            foreach (var f in fmts) cases.Add((f, false, 0));
            // a UAV-capable copy (D3D12 may build mips in place only then); and a 6-level chain
            cases.Add((UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, true, 0));
            cases.Add((UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, true, 0));
            cases.Add((UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, true, 6));
            cases.Add((UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, false, 6));
            foreach (var (f, uav, mips) in cases)
            {
                var rd = new RenderTextureDescriptor(w, h, f, 0) { useMipMap = true, autoGenerateMips = false, msaaSamples = 1, enableRandomWrite = uav };
                if (mips > 0) rd.mipCount = mips;
                var t = new RenderTexture(rd);
                t.Create();
                var cbM = new CommandBuffer { name = "mips" };
                for (int i = 0; i < 20; i++) cbM.GenerateMips(t);
                var cbB = new CommandBuffer { name = "blit" };
                for (int i = 0; i < 20; i++) cbB.Blit(src, t);
                var cb0 = new CommandBuffer { name = "empty" };
                cb0.SetRenderTarget(t);
                double Block(CommandBuffer cb)
                {
                    Drain(src);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Graphics.ExecuteCommandBuffer(cb);
                    Drain(t);
                    sw.Stop();
                    return sw.Elapsed.TotalMilliseconds;
                }
                Block(cbM); Block(cbB); Block(cb0);
                var pm = new List<double>(); var pb = new List<double>();
                for (int k = 0; k < 10; k++)
                {
                    double a = Block(cb0), m = Block(cbM), b = Block(cbB), c = Block(cb0);
                    pm.Add((m - 0.5 * (a + c)) / 20.0); pb.Add((b - 0.5 * (a + c)) / 20.0);
                }
                pm.Sort(); pb.Sort();
                log.Append(string.Format(Ci, "MIPFMT {0}{6} {1}x{2} {3} levels: GenerateMips median {4:0.0000} ms, copy blit median {5:0.0000} ms a call (10 blocks of 20)\n",
                                         f, w, h, t.mipmapCount, pm[pm.Count / 2], pb[pb.Count / 2], uav ? " UAV" : ""));
                Flush();
                cbM.Release(); cbB.Release(); cb0.Release();
                t.Release(); Object.DestroyImmediate(t);
            }
            Object.DestroyImmediate(one);
            src.Release(); Object.DestroyImmediate(src);
        }

        // ------------------------------------------------------------------
        //  THE COMPILE CHECK: PSX/Lit's two passes for D3D11 and GLES3 (errors,
        //  DXBC instructions, samplers); the row's variant beside the OFF one;
        //  and the OFF programs against mountain-nm's ("PSX/LitW2Base", copied
        //  in by the job) byte for byte
        // ------------------------------------------------------------------
        static void CompileCheck()
        {
            var lit = Shader.Find("PSX/Lit");
            var basis = Shader.Find("PSX/LitW2Base");
            if (lit == null) { log.Append("COMPILE PSX/Lit: not found\n"); return; }
            log.Append($"COMPILE base PSX/LitW2Base {(basis != null ? "present" : "NOT in the project")}\n");
            var sets0 = new[] { new string[0], new[] { "PSX_HD" }, new[] { "PSX_FACADE", "PSX_HD" }, new[] { "PSX_SKYVIS" }, new[] { "PSX_HD", "PSX_GROUNDBLEND" } };
            var sets1 = new[] { new string[0], new[] { "PSX_SKYVIS" }, new[] { "PSX_WETSSR2" }, new[] { "PSX_WETSSR2", "PSX_SKYVIS" } };
            int errsAll = 0, same = 0, differ = 0;
            for (int pi = 0; pi < 2; pi++)
            {
                var pass = ShaderUtil.GetShaderData(lit).GetSubshader(0).GetPass(pi);
                ShaderData.Pass bpass = null;
                if (basis != null) bpass = ShaderUtil.GetShaderData(basis).GetSubshader(0).GetPass(pi);
                foreach (var kw in pi == 0 ? sets0 : sets1)
                {
                    foreach (var plat in new[] { ShaderCompilerPlatform.D3D, ShaderCompilerPlatform.GLES3x })
                    {
                        if (plat == ShaderCompilerPlatform.GLES3x && System.Array.IndexOf(kw, "PSX_HD") >= 0) continue;   // a phone never asks for PSX_HD
                        var bt = plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android;
                        var sb = new StringBuilder();
                        foreach (var st in new[] { ShaderType.Vertex, ShaderType.Fragment })
                        {
                            var info = pass.CompileVariant(st, kw, plat, bt, true);
                            int errs = 0;
                            if (info.Messages != null) foreach (var msg in info.Messages) if (msg.severity == ShaderCompilerMessageSeverity.Error) { errs++; if (errs <= 3) sb.Append($" [{msg.message} {Path.GetFileName(msg.file)}:{msg.line}]"); }
                            errsAll += errs + (info.Success ? 0 : 1);
                            sb.Append($" {st} {(info.Success ? "ok" : "FAIL")} errors {errs}");
                            if (plat == ShaderCompilerPlatform.D3D && info.ShaderData != null)
                            {
                                sb.Append(" " + DxbcStats(info.ShaderData));
                                if (st == ShaderType.Fragment) { var sm = Samplers(info.ShaderData, out int mx); sb.Append($" samplers {sm.Count} (max s{mx})"); }
                                // the OFF programs against mountain-nm's, byte for byte
                                if (bpass != null && System.Array.IndexOf(kw, "PSX_WETSSR2") < 0)
                                {
                                    var bi = bpass.CompileVariant(st, kw, plat, bt, true);
                                    bool eq = bi.ShaderData != null && Same(bi.ShaderData, info.ShaderData);
                                    if (eq) same++; else differ++;
                                    sb.Append(eq ? " = BASE (identical bytes)" : $" DIFFERS FROM BASE (base {(bi.ShaderData != null ? DxbcStats(bi.ShaderData) : "none")})");
                                }
                            }
                        }
                        log.Append($"COMPILE PSX/Lit pass {pi} ({pass.Name}) [{string.Join("+", kw)}] {plat}:{sb}\n");
                        Flush();
                    }
                }
            }
            log.Append($"COMPILE SUMMARY: errors {errsAll}; OFF programs identical to the base {same}, different {differ}\n");
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>The DXBC STAT chunk, or the program's own instruction tokens (NightR1Shots').</summary>
        static string DxbcStats(byte[] b)
        {
            for (int i = 0; i + 32 < b.Length; i++)
            {
                if (b[i] != 'D' || b[i + 1] != 'X' || b[i + 2] != 'B' || b[i + 3] != 'C') continue;
                int n = System.BitConverter.ToInt32(b, i + 28);
                for (int c = 0; c < n && i + 32 + 4 * c + 4 <= b.Length; c++)
                {
                    int off = i + System.BitConverter.ToInt32(b, i + 32 + 4 * c);
                    if (off + 8 > b.Length) break;
                    string cc = Encoding.ASCII.GetString(b, off, 4);
                    int d = off + 8;
                    if (cc == "STAT")
                        return $"instr {System.BitConverter.ToInt32(b, d)} temps {System.BitConverter.ToInt32(b, d + 4)}";
                    if (cc != "SHEX" && cc != "SHDR") continue;
                    int len = System.BitConverter.ToInt32(b, d + 4), pos = 2, ins = 0;
                    while (pos < len && d + pos * 4 + 4 <= b.Length)
                    {
                        uint tok = System.BitConverter.ToUInt32(b, d + pos * 4);
                        int op = (int)(tok & 0x7FF);
                        int l = op == 53 ? (int)System.BitConverter.ToUInt32(b, d + pos * 4 + 4) : (int)((tok >> 24) & 0x7F);
                        if (l <= 0) break;
                        if (op != 53 && (op < 88 || op > 106)) ins++;
                        pos += l;
                    }
                    return $"instr {ins}";
                }
            }
            return "no DXBC";
        }

        /// <summary>The samplers a DXBC program declares (dcl_sampler, opcode 90; the coordinator's SamplerBudgetCheck's way).</summary>
        static List<string> Samplers(byte[] b, out int maxSlot)
        {
            var list = new List<string>();
            maxSlot = -1;
            for (int i = 0; i + 32 < b.Length; i++)
            {
                if (b[i] != 'D' || b[i + 1] != 'X' || b[i + 2] != 'B' || b[i + 3] != 'C') continue;
                int n = System.BitConverter.ToInt32(b, i + 28);
                for (int c = 0; c < n && i + 32 + 4 * c + 4 <= b.Length; c++)
                {
                    int off = i + System.BitConverter.ToInt32(b, i + 32 + 4 * c);
                    if (off < 0 || off + 16 > b.Length) break;
                    string cc = Encoding.ASCII.GetString(b, off, 4);
                    if (cc != "SHEX" && cc != "SHDR") continue;
                    int d = off + 8;
                    int end = System.Math.Min(b.Length, d + System.BitConverter.ToInt32(b, off + 4));
                    end = System.Math.Min(end, d + 4 * System.BitConverter.ToInt32(b, d + 4));
                    int p = d + 8;
                    while (p + 4 <= end)
                    {
                        uint t = System.BitConverter.ToUInt32(b, p);
                        int op = (int)(t & 0x7FF);
                        int len = op == 53 ? System.BitConverter.ToInt32(b, p + 4) : (int)((t >> 24) & 0x7F);
                        if (len <= 0) break;
                        if (op == 90 && p + 12 <= end)
                        {
                            uint operand = System.BitConverter.ToUInt32(b, p + 4);
                            int q = p + 8 + ((operand & 0x80000000u) != 0 ? 4 : 0);
                            int slot = System.BitConverter.ToInt32(b, q);
                            list.Add("s" + slot);
                            if (slot > maxSlot) maxSlot = slot;
                        }
                        p += len * 4;
                    }
                    return list;
                }
            }
            return list;
        }
    }

    /// <summary>The rough mirror's variant (PSX_WETSSR2, PSX/Lit's WetSSR pass) ships in the Windows player only: a phone
    /// or the web never draws that pass (WetReflections.WantedFor), so their builds drop it.</summary>
    class WetSSR2VariantStripper : IPreprocessShaders
    {
        public int callbackOrder => 0;
        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader == null || shader.name != "PSX/Lit") return;
            var t = EditorUserBuildSettings.activeBuildTarget;
            if (t == BuildTarget.StandaloneWindows64 || t == BuildTarget.StandaloneWindows) return;
            var kw = new ShaderKeyword(WetSSR2.KeywordName);
            for (int i = data.Count - 1; i >= 0; i--)
                if (data[i].shaderKeywordSet.IsEnabled(kw)) data.RemoveAt(i);
        }
    }
}

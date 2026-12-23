using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Q. DO ROLLING RIMS BLUR (RimBlur; the owner 12-22: the wheels "don't seem
    /// to rotate at the accurate speeds"). Painted and open rims at 20, 40 and
    /// 70 mph, the row off and on: eight pictures in a row, each 1/60 s after
    /// the last, of the front wheel (PSX_Q_SNAP = folder), and one whole
    /// picture of the car. Then the rules: a parked, slow or locked wheel is
    /// sharp, 40 mph is a disc, and nothing is left on when the row goes off.
    /// PSX_HANDLING_ONLY=Q, PSX_Q_CARS=a|b.
    /// </summary>
    public partial class HandlingPlayCheckRunner
    {
        const int QCrop = 480, QFrames = 8;

        Camera qCam;
        GameObject qRoad;
        /// <summary>The test road is a bare collider: asphalt to look at under the car, moved along in whole tiles.</summary>
        void QRoad()
        {
            const float tile = 7f; const int nx = 12, nz = 60;
            if (qRoad == null)
            {
                qRoad = new GameObject("Q road");
                var m = new Mesh { name = "Q road" };
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var tri = new List<int>();
                for (int z = 0; z <= nz; z++)
                    for (int x = 0; x <= nx; x++) { v.Add(new Vector3((x - nx / 2) * tile, 0f, (z - nz / 2) * tile)); n.Add(Vector3.up); uv.Add(new Vector2(x, z)); c.Add(Color.white); }
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++) { int a = z * (nx + 1) + x, b = a + nx + 1; tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 }); }
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateTangents();
                qRoad.AddComponent<MeshFilter>().sharedMesh = m;
                qRoad.AddComponent<MeshRenderer>().sharedMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/BeechGap_RoadPlain.mat") ??
                                                                    UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/BlowingRock_RoadPlain.mat");
            }
            qRoad.transform.position = new Vector3(xLane, surfaceY + 0.005f, Mathf.Round(car.transform.position.z / tile) * tile);
        }
        /// <summary>A camera beside the car, following it: both wheels of one side, the front one crossing the middle.</summary>
        void QAim(float side, float ahead, float up, float fov)
        {
            if (qCam == null)
            {
                qCam = new GameObject("Q side cam").AddComponent<Camera>();
                qCam.nearClipPlane = 0.1f; qCam.farClipPlane = 3000f; qCam.enabled = false;
            }
            qCam.fieldOfView = fov;
            QRoad();
            var t = car.transform;
            Vector3 hub = car.wheelHubs[side < 0f ? 0 : 1].position;
            qCam.transform.position = hub + t.right * side + t.forward * ahead + Vector3.up * up;
            qCam.transform.LookAt(hub - t.forward * 0.35f, Vector3.up);
        }

        static Color32[] QCut(Texture2D tex, Camera c, Vector3 at, out int w)
        {
            c.aspect = tex.width / (float)tex.height;
            Vector3 vp = c.WorldToViewportPoint(at);
            w = QCrop;
            int x = Mathf.Clamp(Mathf.RoundToInt(vp.x * tex.width) - w / 2, 0, tex.width - w), y = Mathf.Clamp(Mathf.RoundToInt(vp.y * tex.height) - w / 2, 0, tex.height - w);
            var all = tex.GetPixels32();
            var o = new Color32[w * w];
            for (int r = 0; r < w; r++) System.Array.Copy(all, (y + r) * tex.width + x, o, r * w, w);
            return o;
        }

        IEnumerator TestQ(System.Func<string, CarSpec> pick, RaceHandoffApplier applier)
        {
            float capWas = Time.captureDeltaTime; bool onWas = RimBlur.On;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // no stand-in shader in a picture
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Time.captureDeltaTime = 1f / 60f;
            HandlingPlayCheck.Check(RimBlur.FadeAt(0f, 5, 1f / 60f) == 0f, "Q: a parked wheel is sharp");
            // five spokes, 0.31 m, 60 pictures a second: half way to the next spoke is where the eye sees it run backwards
            float back = 0.5f * 360f / 5f * 60f;
            HandlingPlayCheck.Check(RimBlur.FadeAt(back * 0.85f, 5, 1f / 60f) >= 0.999f, "Q: five spokes are all blur before they can seem to run backwards",
                                    (back * Mathf.Deg2Rad * 0.31f * 2.237f).ToString("0") + " mph at 60 a second");
            HandlingPlayCheck.Check(RimBlur.FadeAt(back, 5, 1f / 200f) >= 0.999f, "Q: more pictures a second do not bring the spokes back");
            string dir = System.Environment.GetEnvironmentVariable("PSX_Q_SNAP");
            string env = System.Environment.GetEnvironmentVariable("PSX_Q_CARS");
            RDraw(false);
            float lane = -1300f;   // (the test road reaches 1500 m to either side)
            foreach (var name in !string.IsNullOrEmpty(env) ? env.Split('|') : new[] { "ACCORD Coupe", "SKYLINE GT-R (R34)", "SUPRA 3.0GT Turbo A", "CHARGER 440", "MX-5 Miata (NA)" })
            {
                var spec = pick(name);
                HandlingPlayCheck.Check(spec != null, "Q: " + name + " is in the catalog with a model");
                if (spec == null) continue;
                lane += 200f; xLane = lane;
                yield return RSwap(spec, new RollRun { tag = "Q", rates = true, damper = 1f }, applier);
                string file = RSlugQ(spec.id);
                RimBlur rims = null;
                if (lane < -1000f) { yield return Place(-14000f, 0f, 0f); drive = false; QAim(5f, 0.9f, 0.3f, 34f); yield return QCost(dir, pick); }   // (the cost first)
                string only = System.Environment.GetEnvironmentVariable("PSX_Q_MPH");   // (one speed and no ramp: a short run)
                foreach (int mph in int.TryParse(only, out int one) ? new[] { one } : new[] { 20, 40, 70 })
                {
                    float v = mph * 0.44704f;
                    foreach (bool on in new[] { false, true })
                    {
                        RimBlur.On = on;
                        yield return Place(-14000f, 0f, v);
                        drive = true; steer = 0f;
                        for (float t = 0f; t < 1.4f; t += step) { throttle = HoldThrottle(v); yield return new WaitForFixedUpdate(); }
                        rims = car.GetComponent<RimBlur>();
                        HandlingPlayCheck.Check(Mathf.Abs(car.transform.position.y - surfaceY) < 2f && Mathf.Abs(VFwd() - v) < 2.5f, "Q: on the road at " + mph + " mph", (VFwd() * 2.237f).ToString("0.0"));
                        float shown = rims != null ? rims.Shown(1) : -1f;
                        HandlingPlayCheck.Note("Q: " + spec.name + " at " + mph + " mph, blur " + (on ? "ON" : "off") + ": " + (shown * 100f).ToString("0") + " % (" +
                                               (rims != null && rims.SpokesOf(1) > 0 ? rims.SpokesOf(1) + " spokes, " + (rims.OpenRim(1) ? "open rim" : "closed face") : "rim not looked at") + ")");
                        if (!on) HandlingPlayCheck.Check(shown <= 0f, "Q: " + spec.name + ", row off: sharp at " + mph + " mph");
                        else if (mph >= 40) HandlingPlayCheck.Check(shown >= 0.999f, "Q: " + spec.name + ": all blur at " + mph + " mph", shown.ToString("0.00"));
                        if (string.IsNullOrEmpty(dir)) continue;
                        Directory.CreateDirectory(dir);
                        var strip = new Color32[QCrop * QFrames * QCrop];
                        for (int f = 0; f < QFrames; f++)
                        {
                            throttle = HoldThrottle(v);
                            yield return null;
                            QAim(5f, 0.9f, 0.3f, 34f);
                            var tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                            var cut = QCut(tex, qCam, car.wheelHubs[1].position, out int w);
                            for (int r = 0; r < w; r++) System.Array.Copy(cut, r * w, strip, r * w * QFrames + f * w, w);
                            if (f == 0)
                            {
                                QAim(5.4f, 2.6f, 0.75f, 40f);
                                Object.Destroy(tex);
                                tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                                File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_car.png"), tex.EncodeToPNG());
                            }
                            Object.Destroy(tex);
                        }
                        if (cam != null)
                        {
                            // the player's own view, the frame after
                            throttle = HoldThrottle(v);
                            yield return null; yield return null;
                            var tex = CarDotsShots.Render(cam.GetComponent<Camera>(), Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                            File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_chase.png"), tex.EncodeToPNG());
                            Object.Destroy(tex);
                            // the same lens, height and distance, swung round to the car's side
                            QAim(1f, 0f, 0f, cam.GetComponent<Camera>().fieldOfView);
                            Vector3 off = cam.transform.position - car.transform.position;
                            qCam.transform.position = car.transform.position + Quaternion.AngleAxis(-48f, Vector3.up) * off;
                            qCam.transform.LookAt(car.transform.position + Vector3.up * 0.45f, Vector3.up);
                            tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                            File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_three.png"), tex.EncodeToPNG());
                            Object.Destroy(tex);
                        }
                        var s = new Texture2D(QCrop * QFrames, QCrop, TextureFormat.RGB24, false);
                        s.SetPixels32(strip); s.Apply();
                        File.WriteAllBytes(Path.Combine(dir, file + "_" + mph + (on ? "_NEW" : "_OLD") + "_wheel.png"), s.EncodeToPNG());
                        Object.Destroy(s);
                    }
                }
                if (lane < -1000f && string.IsNullOrEmpty(only)) yield return QRamp(dir, file, rims);   // (the first car only)
                yield return Place(-14000f, 0f, 70f * 0.44704f);
                drive = true;
                for (float t = 0f; t < 0.5f; t += step) { throttle = HoldThrottle(70f * 0.44704f); yield return new WaitForFixedUpdate(); }
                // locked at 70 mph: sharp again, at once
                throttle = 0f; brake = 1f;
                float locked = 0f, left = 1f;
                for (float t = 0f; t < 3f && VFwd() > 3f && locked < 0.3f; t += step)
                {
                    yield return new WaitForFixedUpdate();
                    locked = car.WheelLocked(1) ? locked + step : 0f;
                    if (locked > 0.2f) left = Mathf.Min(left, rims.Shown(1));
                }
                brake = 0f;
                if (locked > 0.2f) HandlingPlayCheck.Check(left <= 0f, "Q: " + spec.name + ": a locked wheel is sharp", left.ToString("0.00"));
                yield return Place(-14000f, 0f, 30f);
                for (float t = 0f; t < 0.6f; t += step) yield return new WaitForFixedUpdate();
                RimBlur.On = false;
                yield return null; yield return null;
                HandlingPlayCheck.Check(rims.Shown(1) <= 0f, "Q: " + spec.name + ": the row off mid-drive, sharp at once");
                drive = false;
            }
            QModels(dir);
            yield return QSky(dir, pick);
            HandlingPlayCheck.Note("Q: " + RimBlur.Baked + " rim pictures made");
            RimBlur.On = onWas;
            if (qCam != null) Object.Destroy(qCam.gameObject);
            if (qRoad != null) Object.Destroy(qRoad);
            RSet(false, true); RDraw(true);
            Time.captureDeltaTime = capWas;
        }

        /// <summary>
        /// FROM SHARP TO BLURRED AND BACK, moving: full throttle from standing to 40 mph and braking down again. How
        /// blurred the front wheel is, picture by picture (no jump, never back and forth), twelve pictures in a row in
        /// the middle of the change each way, and twelve spread over all of it.
        /// </summary>
        IEnumerator QRamp(string dir, string file, RimBlur rims)
        {
            RimBlur.On = true;
            const int N = 12;
            var log = new System.Text.StringBuilder("way\tmph\tblur\n");
            foreach (bool up in new[] { true, false })
                foreach (bool row in new[] { true, false })
                {
                    yield return Place(-14000f, 0f, up ? 0f : 19f);
                    drive = true; steer = 0f;
                    for (float t = 0f; t < 0.5f; t += step) { throttle = up ? 0f : HoldThrottle(19f); yield return new WaitForFixedUpdate(); }
                    throttle = up ? 1f : 0f;
                    var strip = new Color32[QCrop * N * QCrop];
                    int got = 0; float was = up ? 0f : 1f, jump = 0f, wrong = 0f, next = up ? 9f : 27f;
                    bool begun = up;
                    for (int f = 0; f < 900 && got < N + 1; f++)
                    {
                        if (!up) brake = 0.3f;
                        yield return null;
                        float mph = VFwd() * 2.237f, b = rims.Shown(1);
                        if (!begun) { was = b; begun = true; }
                        jump = Mathf.Max(jump, Mathf.Abs(b - was)); wrong = Mathf.Max(wrong, up ? was - b : b - was);
                        if (row) log.Append(up ? "up" : "down").Append('\t').Append(mph.ToString("0.0")).Append('\t').Append(b.ToString("0.000")).Append('\n');
                        was = b;
                        bool take = got < N && (row ? got > 0 || (up ? b >= 0.4f : b <= 0.6f) : up ? mph >= next : mph <= next);
                        if (take && !string.IsNullOrEmpty(dir))
                        {
                            QAim(5f, 0.9f, 0.3f, 34f);
                            var tex = CarDotsShots.Render(qCam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                            var cut = QCut(tex, qCam, car.wheelHubs[1].position, out int w);
                            for (int r = 0; r < w; r++) System.Array.Copy(cut, r * w, strip, r * w * N + got * w, w);
                            Object.Destroy(tex);
                        }
                        if (take) { got++; next += up ? 1.6f : -1.6f; }
                        if (up ? mph > 40f : mph < 3f) break;
                    }
                    brake = 0f; throttle = 0f;
                    HandlingPlayCheck.Note("Q: " + file + (up ? ", 0 to 40 mph" : ", braking from 40 mph") + (row ? ", twelve in a row" : ", twelve spread") + ": most change of the blur from one picture to the next " + (jump * 100f).ToString("0.0") + " %, against the way " + (wrong * 100f).ToString("0.0") + " %, " + got + " pictures");
                    HandlingPlayCheck.Check(jump < 0.15f, "Q: the blur " + (up ? "comes" : "goes") + " without a jump", (jump * 100f).ToString("0.0") + " % in one picture");
                    if (string.IsNullOrEmpty(dir) || got == 0) continue;
                    var s = new Texture2D(QCrop * N, QCrop, TextureFormat.RGB24, false);
                    s.SetPixels32(strip); s.Apply();
                    File.WriteAllBytes(Path.Combine(dir, file + "_ramp_" + (up ? "up" : "down") + (row ? "_row" : "_spread") + ".png"), s.EncodeToPNG());
                    Object.Destroy(s);
                    File.WriteAllText(Path.Combine(dir, file + "_ramp.tsv"), log.ToString());
                }
            drive = false;
        }

        /// <summary>Every model's rim: what it is taken for and what looking at it takes, once.</summary>
        static void QModels(string dir)
        {
            var keys = new List<string>();
            foreach (var g in Resources.LoadAll<GameObject>("CarModels")) { var d = g.GetComponent<CarModelDef>(); if (d != null) keys.Add(d.key); }
            for (int i = 0; i < TrafficModels.CityMixLength; i++) { string k = TrafficModels.CityKey(i); if (!keys.Contains(k)) keys.Add(k); }
            int open = 0, shut = 0; float most = 0f, all = 0f; string bad = "";
            var o = new System.Text.StringBuilder("model\topen\tspokes\topenings end\ttriangles\tms\n");
            foreach (var k in keys)
            {
                var d = TrafficModels.IsKitKey(k) ? TrafficModels.Load(k) : CarModelLibrary.Load(k);
                if (d == null || d.wheelMesh == null) continue;
                var w = System.Diagnostics.Stopwatch.StartNew();
                bool ok = RimBlur.Look(d.wheelMesh, out bool op, out int n, out float end);
                float ms = (float)w.Elapsed.TotalMilliseconds;
                if (!ok) bad += " " + k; else if (op) open++; else shut++;
                most = Mathf.Max(most, ms); all += ms;
                o.Append(k).Append('\t').Append(ok ? op ? "open" : "closed" : "NOT READ").Append('\t').Append(n).Append('\t').Append(end.ToString("0.00")).Append('\t')
                 .Append(d.wheelMesh.GetIndexCount(0) / 3).Append('\t').Append(ms.ToString("0.00")).Append('\n');
            }
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "rims.tsv"), o.ToString());
            HandlingPlayCheck.Note("Q: " + (open + shut) + " rims looked at: " + shut + " closed faces (no extra draw), " + open + " open (one disc each); " +
                                   (all / Mathf.Max(1, open + shut)).ToString("0.0") + " ms each, once, most " + most.ToString("0.0"));
            HandlingPlayCheck.Check(bad == "", "Q: every model's rim can be read", bad);
        }

        /// <summary>A wheel with real gaps on its own against the sky: what is behind must show between the spokes.</summary>
        IEnumerator QSky(string dir, System.Func<string, CarSpec> pick)
        {
            if (string.IsNullOrEmpty(dir)) yield break;
            var spec = pick("SKYLINE GT-R (R34)");
            var def = spec != null ? CarModelLibrary.LoadFor(spec) : null;
            if (def == null) yield break;
            var root = new GameObject("Q sky wheel");
            var w = new GameObject("Wheel1"); w.transform.SetParent(root.transform, false);
            root.transform.position = car.transform.position + new Vector3(0f, 30f, 0f);
            w.AddComponent<MeshFilter>().sharedMesh = def.wheelMesh;
            var r = w.AddComponent<MeshRenderer>(); r.sharedMaterial = CarModelLibrary.WheelMaterial(def);
            CarPaint.DullWheels(r);
            var rims = RimBlur.Attach(root, new[] { w.transform });
            var c = new GameObject("Q sky cam").AddComponent<Camera>();
            c.enabled = false; c.fieldOfView = 24f; c.nearClipPlane = 0.05f; c.farClipPlane = 3000f;
            c.transform.position = root.transform.position + new Vector3(1.9f, -0.75f, 0.35f);
            c.transform.LookAt(root.transform.position, Vector3.up);
            float rate = 40f * 0.44704f / 0.327f * Mathf.Rad2Deg;
            foreach (bool on in new[] { false, true })
            {
                RimBlur.On = on;
                for (int f = 0; f < 12; f++)
                {
                    rims.Rate(rate); w.transform.localRotation = Quaternion.Euler(f * rate / 60f, 0f, 0f);
                    yield return null;
                }
                var tex = CarDotsShots.Render(c, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                File.WriteAllBytes(Path.Combine(dir, "sky_wheel_40" + (on ? "_NEW" : "_OLD") + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
            }
            Object.Destroy(root); Object.Destroy(c.gameObject);
        }

        /// <summary>Eight cars side on, all wheels turning at 40 mph: the row off and on by turns, what one picture costs.</summary>
        IEnumerator QCost(string dir, System.Func<string, CarSpec> pick)
        {
            var root = new GameObject("Q eight cars");
            root.transform.position = new Vector3(car.transform.position.x + 120f, surfaceY, car.transform.position.z);
            if (qRoad != null) qRoad.transform.position = new Vector3(root.transform.position.x, surfaceY + 0.005f, root.transform.position.z);
            var rims = new List<RimBlur>(); int at = 0, discs = 0;
            foreach (var name in new[] { "SKYLINE GT-R (R34)", "SUPRA 3.0GT Turbo A", "Honda NSX", "MX-5 Miata (NA)", "Evolution VI GSR", "CIVIC SiR-II (EG)", "RX-7 Type RS", "VIPER GTS" })
            {
                var spec = pick(name);
                var def = spec != null ? CarModelLibrary.LoadFor(spec) : null;
                if (def == null) continue;
                var go = new GameObject("Q " + name);
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3((at / 4) * 3.4f, 0f, (at % 4 - 1.5f) * 5.2f); at++;
                var shell = OnFoot.CarShell.Spawn(go.transform, def, 0, out _, solid: false, spec: spec);
                var ws = new List<Transform>();
                for (int i = 0; i < 4; i++) { var t = shell.Find("Wheel" + i); if (t != null) { ws.Add(t); CarPaint.DullWheels(t.GetComponent<Renderer>()); } }
                var rb = RimBlur.Attach(go, ws);
                rb.Rate(40f * 0.44704f / 0.31f * Mathf.Rad2Deg);
                rims.Add(rb);
            }
            var c = new GameObject("Q eight cam").AddComponent<Camera>();
            c.enabled = false; c.fieldOfView = 46f; c.farClipPlane = 3000f; c.nearClipPlane = 0.1f;
            c.transform.position = root.transform.position + new Vector3(-15f, 2.2f, 0f);
            c.transform.LookAt(root.transform.position + new Vector3(0f, 0.5f, 0f), Vector3.up);
            // The limit (12-23): 0.15 ms for eight cars at 3840 x 2054, the processor and the graphics card each by itself.
            // Five states by turns, each round's difference against the same round's: a busy machine drifts, the
            // difference does not. A field with NOTHING see-through in it has no see-through pass at all, and the first
            // thing in it pays for the whole pass (on this test road that was read as the discs' cost); a street always has
            // glass, smoke, marks and lamp glows. So: nothing | eight shop windows behind the cars | the windows and the
            // blur (THE NUMBER) | the same without the discs (what the wheels themselves cost) | the blur alone.
            var pane = new GameObject("Q windows"); pane.transform.SetParent(root.transform, false);
            var paneMat = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.8f, 0.9f, 1f, 0.2f) };
            for (int i = 0; i < 8; i++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(pane.transform, false); p.transform.localPosition = new Vector3(9f, 1.6f, (i - 3.5f) * 3f); p.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); p.transform.localScale = new Vector3(2.4f, 2f, 1f);
                var pr = p.GetComponent<Renderer>(); pr.sharedMaterial = paneMat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            string[] states = { "nothing see-through", "eight windows", "windows + blur", "windows + blur, discs hidden", "blur alone" };
            var cpu = new List<double>[5]; var both = new List<double>[5]; var dCpu = new List<double>[5]; var dBoth = new List<double>[5];
            for (int i = 0; i < 5; i++) { cpu[i] = new List<double>(); both[i] = new List<double>(); dCpu[i] = new List<double>(); dBoth[i] = new List<double>(); }
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var rt = new RenderTexture(3840, 2054, 32); rt.Create();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            double Md(List<double> l) { if (l.Count == 0) return -1; var s = new List<double>(l); s.Sort(); return s[s.Count / 2]; }
            foreach (var rb in rims) for (int i = 0; i < 4; i++) if (rb.OpenRim(i)) discs++;
            var disc = new List<Renderer>();
            for (int round = 0; round < 40; round++)
            {
                var mC = new double[5]; var mB = new double[5];
                for (int q = 0; q < 5; q++)
                {
                    int st = (q + round) % 5;
                    RimBlur.On = st >= 2; pane.SetActive(st >= 1 && st <= 3);
                    foreach (var d in disc) if (d != null) d.forceRenderingOff = st == 3;
                    yield return null; yield return null;
                    if (st >= 2 && disc.Count == 0) foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "RollingRim") disc.Add(r);
                    var rC = new List<double>(); var rB = new List<double>();
                    for (int k = 0; k < 9; k++)
                    {
                        var w = System.Diagnostics.Stopwatch.StartNew();
                        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(c, req);
                        double t = w.Elapsed.TotalMilliseconds;
                        var was = RenderTexture.active; RenderTexture.active = rt;
                        px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = was;   // (waits for the card)
                        if (k > 1) { rC.Add(t); rB.Add(w.Elapsed.TotalMilliseconds); }
                    }
                    mC[st] = Md(rC); mB[st] = Md(rB);
                }
                for (int i = 0; i < 5; i++) { cpu[i].Add(mC[i]); both[i].Add(mB[i]); int to = i == 1 || i == 4 ? 0 : 1; dCpu[i].Add(mC[i] - mC[to]); dBoth[i].Add(mB[i] - mB[to]); }
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 500; k++) foreach (var rb in rims) rb.SendMessage("LateUpdate");
            double script = sw.Elapsed.TotalMilliseconds / 500;
            for (int i = 0; i < 5; i++)
                HandlingPlayCheck.Note("Q: " + rims.Count + " cars at 40 mph, " + discs + " discs, " + disc.Count + " objects, 3840 x 2054, 40 rounds: " + states[i] + ": processor " + Md(cpu[i]).ToString("0.000") + " ms, with the card waited for " + Md(both[i]).ToString("0.000") +
                                       (i == 0 ? "" : "; more than \"" + states[i == 1 || i == 4 ? 0 : 1] + "\": processor " + Md(dCpu[i]).ToString("+0.000;-0.000") + ", processor and card " + Md(dBoth[i]).ToString("+0.000;-0.000")));
            HandlingPlayCheck.Note("Q: the script, all cars, one frame: " + script.ToString("0.0000") + " ms");
            HandlingPlayCheck.Check(Md(dCpu[2]) <= 0.15 && Md(dBoth[2]) - Md(dCpu[2]) <= 0.15, "Q: eight cars' rims cost no more than 0.15 ms, processor and card each",
                                    Md(dCpu[2]).ToString("0.000") + " and " + (Md(dBoth[2]) - Md(dCpu[2])).ToString("0.000"));
            foreach (var d in disc) if (d != null) d.forceRenderingOff = false;
            Object.Destroy(pane); Object.Destroy(paneMat);
            if (!string.IsNullOrEmpty(dir)) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "cost.txt"), HandlingPlayCheck.log.ToString()); }
            if (!string.IsNullOrEmpty(dir))
                foreach (bool on in new[] { false, true })
                {
                    RimBlur.On = on;
                    yield return null; yield return null; yield return null;
                    var tex = CarDotsShots.Render(c, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
                    File.WriteAllBytes(Path.Combine(dir, "eight_cars_40" + (on ? "_NEW" : "_OLD") + ".png"), tex.EncodeToPNG());
                    Object.Destroy(tex);
                }
            Object.Destroy(px); rt.Release(); Object.Destroy(rt); Object.Destroy(root); Object.Destroy(c.gameObject);
        }

        static string RSlugQ(string id)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in id) b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
            return b.ToString();
        }
    }
}

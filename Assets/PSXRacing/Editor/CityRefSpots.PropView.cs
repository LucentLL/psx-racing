using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PSXRacing.City;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PARKED CARS AND BUILDING PIECES, EACH VIEW ITS OWN (perfbox-1224): the same frame by the old draws (CityPropKit.DrawBldg)
    /// and by the lists of each view (CityPropKit.View), pixel by pixel - the chase view, a paint reflection's six faces drawn one
    /// after the other by ONE camera, a mirror looking back. Before them the frame with neither, so that the count says how much of
    /// the picture they are; and the old one twice, so that the count says what the renderer does by itself.
    ///   PSX_PV_PLACES "name|x|z|look x|look z;..."   PSX_PV_HOURS noon,night (one a place, in turn)   PSX_PV_OUT folder
    ///   PSX_PV_PART=time: only the queueing's time and the switch, no picture (goes without a graphics card); pics: only the pictures.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunPropView
    /// </summary>
    public static partial class CityRefSpots
    {
        const string PvPlaces = "southblvd|-5294|-1272|-5283|-1062;cleveland|-3865|2604|-3859|2649;monroe|2436|1343|2405|1366;slide20in|655|7462|675|7490;farmpond|7217|2408|7248|2606;trade|-3513|5717|-3319|5667";
        static readonly BindingFlags PvF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
        static void PvSet(string f, object v) => typeof(CityPropKit).GetField(f, PvF).SetValue(null, v);
        static void PvHook(bool on) { PvSet("viewHooked", on); PvSet("viewFrame", -1); PvSet("bldgDirty", true); }

        static Camera PvCamera(Camera like, string name)
        {
            var go = new GameObject("~pv " + name) { hideFlags = HideFlags.DontSave };
            var c = go.AddComponent<Camera>();
            EditorUtility.CopySerialized(like, c);
            var a = like.GetComponent<UniversalAdditionalCameraData>();
            if (a != null) EditorUtility.CopySerialized(a, c.GetUniversalAdditionalCameraData());
            c.enabled = false; c.targetTexture = null; go.tag = "Untagged";
            c.transform.SetPositionAndRotation(like.transform.position, like.transform.rotation);
            return c;
        }

        static Color32[] PvShot(Camera c, int w, int h)
        {
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            c.aspect = w / (float)h;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(c, req);
            var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            RenderTexture.active = was;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t); rt.Release(); Object.DestroyImmediate(rt);
            return px;
        }

        /// <summary>Pixels that differ at all, by more than 8 of 255, and the widest difference.</summary>
        static (int any, int much, int max) PvDiff(Color32[] a, Color32[] b)
        {
            int any = 0, much = 0, max = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d > 0) any++; if (d > 8) much++; if (d > max) max = d;
            }
            return (any, much, max);
        }

        static void PvSave(string file, int w, int h, params Color32[][] cells)
        {
            var t = new Texture2D(w, h * cells.Length, TextureFormat.RGB24, false);
            for (int k = 0; k < cells.Length; k++) t.SetPixels32(0, h * (cells.Length - 1 - k), w, h, cells[k]);
            t.Apply(); File.WriteAllBytes(file, t.EncodeToPNG()); Object.DestroyImmediate(t);
        }

        public static void RunPropView()
        {
            var I = CultureInfo.InvariantCulture;
            var log = new StringBuilder("PROP VIEW CHECK " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string dir = System.Environment.GetEnvironmentVariable("PSX_PV_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "propview");
            Directory.CreateDirectory(dir);
            string doing = System.Environment.GetEnvironmentVariable("PSX_PV_PART") ?? "", txt = doing == "time" ? "propview_time.txt" : "propview.txt";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool price = System.Environment.GetEnvironmentVariable("PSX_NP_AFTER") == "1"; Camera openCam = null; GameObject openCar = null; var hidden = new List<Renderer>();
            int bad = 0, code = 0; const int W = 1916, H = 1027, F = 256;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun();
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) if (r.enabled) { r.enabled = false; hidden.Add(r); }
                openCam = cam; openCar = player;
                if (Camera.main != cam) { log.Append($"(Camera.main was {(Camera.main != null ? Camera.main.name : "none")})\n"); if (Camera.main != null) Camera.main.tag = "Untagged"; cam.tag = "MainCamera"; }
                string spec = System.Environment.GetEnvironmentVariable("PSX_PV_PLACES"); if (string.IsNullOrEmpty(spec)) spec = PvPlaces;
                CityPropKit.PerView = true;
                typeof(CityPropKit).GetMethod("ViewStart", PvF).Invoke(null, null);   // (the game's own start: the hook and the tiles' driver standing down)
                PvHook(false);
                CityPropKit.BldgBoundsM = 300f;                                       // (what one place queued is not drawn at the next)
                var kept = new List<GameObject>(); bool looked = false; int place = 0;
                foreach (var item in spec.Split(';'))
                {
                    var p = item.Split('|');
                    if (p.Length < 5) continue;
                    Vector2 at = new Vector2(float.Parse(p[1], I), float.Parse(p[2], I)), to = new Vector2(float.Parse(p[3], I), float.Parse(p[4], I));
                    float y = map.NearestRoadPoint(at, 200f, true, out int ei, out float s, out _) ? map.edges[ei].YAt(s) : CityElevation.GroundY(map, at.x, at.y);
                    Vector3 eye = new Vector3(at.x, y + 2.3f, at.y), fw = new Vector3(to.x - at.x, 0f, to.y - at.y).normalized;
                    world.EnsureRing(eye, 2);
                    if (!looked) { looked = true; PCLook.On(log); }
                    if (price && !cardWaited) foreach (var q in NpPlaces.Split(';')) { var v = q.Split('|'); world.EnsureRing(new Vector3(float.Parse(v[1], I), 0f, float.Parse(v[2], I)), 2); }   // (the price's places too, before the card is asked for)
                    PSXTexDecode.StampAll(); CardWait(log);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(fw * 40f - Vector3.up * 1.5f));
                    log.Append($"{p[0]}: {CityPropKit.BldgLoaded} kinds loaded, its tiles stand after {clock.Elapsed.TotalSeconds:0} s\n");
                    // (one hour a place, in turn: an editor without a running game keeps the old draws queued, a second hour would show them in all)
                    var hours = Pick("PSX_PV_HOURS", "noon,night"); string hour = hours[place++ % hours.Length];
                    if (doing != "time")
                    {
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(HourOf(hour), sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        NightGlow.PreviewAll(TimeOfDay.At(HourOf(hour)).lightsOn); CarLights.PushGlobals();
                        SunShadows.RenderFor(cam); CarDotsShots.PlayerAO.Set(true);
                        Camera C(string n) { var c = PvCamera(cam, n); kept.Add(c.gameObject); return c; }
                        Camera Probe(string n) { var c = C(n); c.fieldOfView = 90f; c.farClipPlane = 220f; c.cullingMask &= ~(1 << 5); c.GetUniversalAdditionalCameraData().renderPostProcessing = false; return c; }
                        Camera Back(string n) { var c = C(n); c.fieldOfView = 24f; c.farClipPlane = 600f; c.transform.rotation = Quaternion.LookRotation(-fw * 40f - Vector3.up); return c; }
                        // (nothing of ours queued: the first two are thrown away, a picture's first frame wears the last one's globals)
                        PvHook(false);
                        var mainN = C("none"); PvShot(mainN, W, H); PvShot(mainN, W, H);
                        var none = PvShot(mainN, W, H); var none2 = PvShot(mainN, W, H);
                        var faceN = new Color32[6][]; { var pr = Probe("face none"); for (int f = 0; f < 6; f++) { pr.transform.rotation = PvFace[f]; faceN[f] = PvShot(pr, F, F); } }
                        var backN = PvShot(Back("back none"), 960, 240);
                        // each view its own (a camera of its own again: what is queued for one may outlive its render here; the tag makes
                        // it the main view, so the counters know it)
                        PvHook(true);
                        var mainV = C("new"); cam.tag = "Untagged"; mainV.tag = "MainCamera"; mainV.enabled = true;
                        var neu = PvShot(mainV, W, H);
                        int d1 = CityPropKit.BldgDraws + CityPropKit.ParkedDraws, t1 = CityPropKit.BldgTris + CityPropKit.ParkedTris;
                        var faceV = new Color32[6][]; int od = CityPropKit.OtherViewDraws, ot = CityPropKit.OtherViewTris;
                        { var pr = Probe("face new"); for (int f = 0; f < 6; f++) { pr.transform.rotation = PvFace[f]; faceV[f] = PvShot(pr, F, F); } }
                        int fd = CityPropKit.OtherViewDraws - od, ft = CityPropKit.OtherViewTris - ot;
                        var backV = PvShot(Back("back new"), 960, 240);
                        int bd = CityPropKit.OtherViewDraws - od - fd, bt = CityPropKit.OtherViewTris - ot - ft;
                        PvHook(false); mainV.enabled = false; mainV.tag = "Untagged"; cam.tag = "MainCamera";
                        var after = PvShot(mainV, W, H);                                 // (does what is queued live on past a render?)
                        // the old draws, for every camera; again before each render, as every picture tool does
                        Color32[] Old(Camera c, int w, int h) { CityPropKit.DrawBldg(cam); return PvShot(c, w, h); }
                        var mainO = C("old"); var old = Old(mainO, W, H);
                        int d0 = CityPropKit.BldgDraws + CityPropKit.ParkedDraws, t0 = CityPropKit.BldgTris + CityPropKit.ParkedTris;
                        var old2 = Old(mainO, W, H);
                        var faceO = new Color32[6][]; { var pr = Probe("face old"); for (int f = 0; f < 6; f++) { pr.transform.rotation = PvFace[f]; faceO[f] = Old(pr, F, F); } }
                        var backO = Old(Back("back old"), 960, 240);
                        CarDotsShots.PlayerAO.Restore();

                        var own = PvDiff(none, none2); var self = PvDiff(old, old2); var part = PvDiff(none, old); var d = PvDiff(old, neu); var live = PvDiff(none, after);
                        int fp = 0, fa = 0, fm = 0; for (int f = 0; f < 6; f++) { var q = PvDiff(faceO[f], faceV[f]); fa += q.any; fm = Mathf.Max(fm, q.max); fp += PvDiff(faceN[f], faceO[f]).any; }
                        var bp = PvDiff(backN, backO); var b = PvDiff(backO, backV);
                        // (at night the picture itself moves a little between two equal renders - stars, lamps: what counts is what differs by MORE)
                        int still = Mathf.Max(own.max, self.max); int Over(Color32[] x, Color32[] y) { int c = 0; for (int k = 0; k < x.Length; k++) if (Mathf.Max(Mathf.Abs(x[k].r - y[k].r), Mathf.Max(Mathf.Abs(x[k].g - y[k].g), Mathf.Abs(x[k].b - y[k].b))) > still) c++; return c; }
                        int dOver = Over(old, neu), pOver = Over(none, old), fOver = 0, bOver = Over(backO, backV); for (int f = 0; f < 6; f++) fOver += Over(faceO[f], faceV[f]);
                        bool ok = dOver == 0 && fOver == 0 && bOver == 0 && pOver > 0;
                        if (!ok) bad++;
                        log.Append(string.Format(I, "{0} {1} {2}: {3} pieces, {4} cars\n   main view   old {5} draws {6} tris, new {7} draws {8} tris; the pieces are {9} pixels; old against new {10} differ (widest {11}); old against old {12}, none against none {13}; past a render {14}\n" +
                                                    "   six faces   new {15} draws {16} tris (old: {5} draws {6} tris A FACE); the pieces are {17} pixels; {18} differ (widest {19})\n   mirror      new {20} draws {21} tris; the pieces are {22} pixels; {23} differ (widest {24})\n",
                            ok ? "SAME" : "DIFFERS", p[0], hour, CityPropKit.BldgInstances, CityPropKit.ParkedCars, d0, t0, d1, t1, part.any, d.any, d.max, self.any, own.any, live.any, fd, ft, fp, fa, fm, bd, bt, bp.any, b.any, b.max));
                        log.Append($"   by more than two equal renders differ ({still}): the pieces {pOver} pixels, old against new {dOver}, faces {fOver}, mirror {bOver}\n");
                        PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}.png"), W, H, old, neu);
                        if (!ok || p[0] == "southblvd") { PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}_faces.png"), F, F, faceO[0], faceV[0], faceO[1], faceV[1], faceO[4], faceV[4], faceO[5], faceV[5]); PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}_mirror.png"), 960, 240, backO, backV); }
                        File.WriteAllText(Path.Combine(dir, txt), log.ToString());
                    }
                    string timeAt = System.Environment.GetEnvironmentVariable("PSX_PV_TIMEAT");   // (one place's name: the times there alone)
                    if (doing != "pics" && (string.IsNullOrEmpty(timeAt) || timeAt == p[0])) { PvTime(cam, kept, log); PvDrive(cam, fw, kept, log); }
                    File.WriteAllText(Path.Combine(dir, txt), log.ToString());
                    if (!price) world.DropAll();
                }
                foreach (var g in kept) Object.DestroyImmediate(g);
                if (log.ToString().Contains(": WRONG")) bad++;
                log.Append(bad == 0 ? "PROP VIEW CHECK OK\n" : $"PROP VIEW CHECK: {bad} DIFFER\n");
                code = bad == 0 ? 0 : 1;
            }
            catch (System.Exception ex) { log.Append("PROP VIEW CHECK FAILED: " + ex + "\n"); code = 2; }
            finally { File.WriteAllText(Path.Combine(dir, txt), log.ToString()); Debug.Log("[PropView]\n" + log); }
            if (price && openCam != null) { CityPropKit.PerView = false; foreach (var r in hidden) if (r != null) r.enabled = true; NightPrice(openCam, openCar); }   // (the price of the night, in the city that stands open already)
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // right, left, up, down, ahead, back (CarReflections' own six)
        static readonly Quaternion[] PvFace =
        {
            Quaternion.LookRotation(Vector3.right), Quaternion.LookRotation(Vector3.left), Quaternion.LookRotation(Vector3.up, Vector3.back),
            Quaternion.LookRotation(Vector3.down, Vector3.forward), Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back),
        };

        /// <summary>100 mph at 60 frames a second along the view, two seconds of it: every frame's queueing on the main thread (gather, main
        /// view, one paint face), old against new - the average and the WORST frame, which is what a hitch is. This editor's compiler again.</summary>
        static void PvDrive(Camera cam, Vector3 fw, List<GameObject> kept, StringBuilder log)
        {
            const int N = 120; const float Step = 44.7f / 60f;
            var from = cam.transform.position; var m = PvCamera(cam, "drive main"); m.aspect = 1916f / 1027f; var f = PvCamera(cam, "drive face"); var b = PvCamera(cam, "drive mirror"); kept.Add(m.gameObject); kept.Add(f.gameObject); kept.Add(b.gameObject);
            f.fieldOfView = 90f; f.aspect = 1f; f.farClipPlane = 220f; f.transform.rotation = PvFace[0];
            b.fieldOfView = 24f; b.aspect = 4f; b.farClipPlane = 600f; b.transform.rotation = Quaternion.LookRotation(-fw);
            var w = new System.Diagnostics.Stopwatch(); int bare = 0;
            string Line(double[] t) { var s = (double[])t.Clone(); System.Array.Sort(s); double sum = 0; foreach (var x in s) sum += x; return string.Format(CultureInfo.InvariantCulture, "{0:0.000} on average, middle {3:0.000}, 1 frame in 20 over {1:0.000}, worst {2:0.000}", sum / N, s[N - 1 - N / 20], s[N - 1], s[N / 2]); }
            const int Turns = 4, Part = N / Turns;
            void Run(int views, double[] t, int turn)          // (0: the old way; 1 the main view, 2 with a face, 3 with a mirror too)
            {
                if (views == 0) { PvHook(false); m.enabled = false; m.tag = "Untagged"; cam.tag = "MainCamera"; } else { PvHook(true); m.tag = "MainCamera"; m.enabled = true; cam.tag = "Untagged"; }
                for (int i = turn * Part - 8; i < (turn + 1) * Part; i++)
                {
                    var at = from + fw * (Step * i); if (views == 0) cam.transform.position = at; else m.transform.position = f.transform.position = b.transform.position = at;
                    PvSet("viewFrame", -1); w.Restart();
                    if (views == 0) CityPropKit.DrawBldg(cam); else { CityPropKit.EmitView(m, 0); if (views > 1) CityPropKit.EmitView(f, 0); if (views > 2) CityPropKit.EmitView(b, 0); }
                    if (i >= turn * Part) t[i] = w.Elapsed.TotalMilliseconds;
                    if (CityPropKit.BldgInstances == 0 || CityPropKit.BldgDraws == 0) bare++;
                }
                cam.transform.position = from;
            }
            var all = new double[4][]; for (int k = 0; k < 4; k++) all[k] = new double[N];
            for (int turn = 0; turn < Turns; turn++) for (int k = 0; k < 4; k++) Run(k, all[k], turn);       // (old, new, new, new, old ...)
            double[] old = all[0], one = all[1], two = all[2], three = all[3];
            // nothing a view can see may be left out: 288 views from up to 8 m off the gather's eye, all round, up and down, wide and narrow
            int missed = 0, asked = 0, given = 0, views_ = 0; var eye = m.transform.position;
            for (int h = 0; h < 24; h++)
                for (int k = 0; k < 12; k++)
                {
                    f.transform.position = eye + Quaternion.Euler(0f, h * 77f, 0f) * new Vector3(0f, (k % 3) * 1.5f, k * 8f / 11f);
                    f.transform.rotation = Quaternion.Euler(k == 10 ? 90f : k == 11 ? -90f : (k % 5 - 2) * 14f, h * 15f + k * 4f, 0f);
                    f.fieldOfView = k % 4 == 0 ? 90f : k % 4 == 1 ? 24f : k % 4 == 2 ? 60f : 38f; f.aspect = k % 4 == 0 ? 1f : k % 4 == 1 ? 4f : 1.87f; f.farClipPlane = k % 4 == 0 ? 220f : k % 4 == 1 ? 600f : 4000f;
                    missed += CityPropKit.ViewMissed(f, out int aa, out int gg); asked += aa; given += gg; views_++;
                }
            log.Append($"   {views_} views asked instance by instance: {asked} seen, {given} handed on, {missed} left out: {(missed == 0 && asked > 0 ? "OK" : "WRONG")}\n");
            PvHook(false); m.enabled = false; m.tag = "Untagged"; cam.tag = "MainCamera";
            log.Append($"   100 mph at 60 fps, the main thread's ms a frame in this editor:\n      old                        {Line(old)}\n      new, main view             {Line(one)}\n      new, with a face           {Line(two)}\n      new, with a face + mirror  {Line(three)}\n      frames without pieces {bare}\n");
        }

        /// <summary>The main thread's time to queue one frame in THIS EDITOR (its own compiler, not the player's): the old draws once,
        /// the main view and one paint face by the new; and a gather of each. Nothing is rendered from these.</summary>
        static void PvTime(Camera cam, List<GameObject> kept, StringBuilder log)
        {
            const int N = 40;
            var emit = typeof(CityPropKit).GetMethod("ViewEmit", PvF); var gather = typeof(CityPropKit).GetMethod("ViewGather", PvF);
            var draw = (System.Action<Camera, int>)System.Delegate.CreateDelegate(typeof(System.Action<Camera, int>), emit);
            var make = (System.Action<Vector3>)System.Delegate.CreateDelegate(typeof(System.Action<Vector3>), gather);
            var eye = cam.transform.position; var m = PvCamera(cam, "time main"); m.aspect = 1916f / 1027f; var f = PvCamera(cam, "time face"); kept.Add(m.gameObject); kept.Add(f.gameObject);   // (never rendered)
            f.fieldOfView = 90f; f.aspect = 1f; f.farClipPlane = 220f; f.transform.rotation = PvFace[0];
            PvSet("bldgDirty", true); CityPropKit.DrawBldg(cam); make(eye); draw(m, 0); draw(f, 0);
            PvSet("bldgDirty", true); CityPropKit.DrawBldg(cam);
            // (in turn, one of each, so that whatever else runs on the PC hits all alike; the middle one of the N counts)
            var w = new System.Diagnostics.Stopwatch(); var ms = new double[5][]; for (int k = 0; k < 5; k++) ms[k] = new double[N];
            void One(int k, int i, System.Action a) { w.Restart(); a(); ms[k][i] = w.Elapsed.TotalMilliseconds; }
            for (int i = 0; i < N; i++)
            {
                PvSet("bldgDirty", true); One(4, i, () => CityPropKit.DrawBldg(cam)); One(0, i, () => CityPropKit.DrawBldg(cam));
                One(3, i, () => make(eye)); One(1, i, () => draw(m, 0)); One(2, i, () => draw(f, 0));
            }
            foreach (var x in ms) System.Array.Sort(x);
            double old = ms[0][N / 2], main = ms[1][N / 2], face = ms[2][N / 2], g = ms[3][N / 2], g0 = ms[4][N / 2] - old;
            log.Append(string.Format(CultureInfo.InvariantCulture, "   queueing in this editor, ms: old {0:0.000} (once for all views); new main view {1:0.000} + one face {2:0.000}; each 1.5 m driven a gather: old {4:0.000}, new {3:0.000}\n", old, main, face, g, g0));
            // the LAB row, both ways while standing still: the frame it is switched, and the first frame of the other driver
            bool Took() => (bool)typeof(CityPropKit).GetField("viewTook", PvF).GetValue(null);
            int Sum() => CityPropKit.BldgDraws + CityPropKit.ParkedDraws;
            PvHook(true); m.tag = "MainCamera"; m.enabled = true; cam.tag = "Untagged";
            CityPropKit.EmitView(m, 0); int on = Sum();
            CityPropKit.PerView = false; PvSet("viewFrame", -1); CityPropKit.EmitView(m, 0); int last = Sum(); bool down = !Took();
            CityPropKit.DrawBldg(cam); int off = Sum(), cars = CityPropKit.ParkedCars, pieces = CityPropKit.BldgInstances;
            CityPropKit.PerView = true; PvSet("viewFrame", -1); CityPropKit.EmitView(m, 0); bool up = Took();
            PvSet("viewFrame", -1); CityPropKit.EmitView(m, 0); int again = Sum();
            PvHook(false); m.enabled = false; m.tag = "Untagged"; cam.tag = "MainCamera";
            log.Append($"   switched while standing: {on} draws, the frame of the switch {last}, then the old way {off} ({pieces} pieces, {cars} cars), back on {again}: {(down && up && on == last && on == again && off >= on ? "OK" : "WRONG")}\n");
        }
    }
}

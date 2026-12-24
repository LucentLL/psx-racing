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
            int bad = 0, code = 0; const int W = 1916, H = 1027, F = 256;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); var sun = NightLookShots.FindSun();
                foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                if (Camera.main != cam) { log.Append($"(Camera.main was {(Camera.main != null ? Camera.main.name : "none")})\n"); if (Camera.main != null) Camera.main.tag = "Untagged"; cam.tag = "MainCamera"; }
                string spec = System.Environment.GetEnvironmentVariable("PSX_PV_PLACES"); if (string.IsNullOrEmpty(spec)) spec = PvPlaces;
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
                    PSXTexDecode.StampAll();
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
                        bool ok = d.any <= self.any + own.any && fa == 0 && b.any == 0 && part.any > 0;
                        if (!ok) bad++;
                        log.Append(string.Format(I, "{0} {1} {2}: {3} pieces, {4} cars\n   main view   old {5} draws {6} tris, new {7} draws {8} tris; the pieces are {9} pixels; old against new {10} differ (widest {11}); old against old {12}, none against none {13}; past a render {14}\n" +
                                                    "   six faces   new {15} draws {16} tris (old: {5} draws {6} tris A FACE); the pieces are {17} pixels; {18} differ (widest {19})\n   mirror      new {20} draws {21} tris; the pieces are {22} pixels; {23} differ (widest {24})\n",
                            ok ? "SAME" : "DIFFERS", p[0], hour, CityPropKit.BldgInstances, CityPropKit.ParkedCars, d0, t0, d1, t1, part.any, d.any, d.max, self.any, own.any, live.any, fd, ft, fp, fa, fm, bd, bt, bp.any, b.any, b.max));
                        PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}.png"), W, H, old, neu);
                        if (!ok || p[0] == "southblvd") { PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}_faces.png"), F, F, faceO[0], faceV[0], faceO[1], faceV[1], faceO[4], faceV[4], faceO[5], faceV[5]); PvSave(Path.Combine(dir, $"pv_{p[0]}_{hour}_mirror.png"), 960, 240, backO, backV); }
                        File.WriteAllText(Path.Combine(dir, txt), log.ToString());
                    }
                    if (doing != "pics") PvTime(cam, kept, log);
                    File.WriteAllText(Path.Combine(dir, txt), log.ToString());
                    world.DropAll();
                }
                foreach (var g in kept) Object.DestroyImmediate(g);
                if (log.ToString().Contains(": WRONG")) bad++;
                log.Append(bad == 0 ? "PROP VIEW CHECK OK\n" : $"PROP VIEW CHECK: {bad} DIFFER\n");
                code = bad == 0 ? 0 : 1;
            }
            catch (System.Exception ex) { log.Append("PROP VIEW CHECK FAILED: " + ex + "\n"); code = 2; }
            finally { File.WriteAllText(Path.Combine(dir, txt), log.ToString()); Debug.Log("[PropView]\n" + log); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // right, left, up, down, ahead, back (CarReflections' own six)
        static readonly Quaternion[] PvFace =
        {
            Quaternion.LookRotation(Vector3.right), Quaternion.LookRotation(Vector3.left), Quaternion.LookRotation(Vector3.up, Vector3.back),
            Quaternion.LookRotation(Vector3.down, Vector3.forward), Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back),
        };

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
            var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < N; i++) CityPropKit.DrawBldg(cam); double old = w.Elapsed.TotalMilliseconds / N;
            w.Restart(); for (int i = 0; i < N; i++) draw(m, 0); double main = w.Elapsed.TotalMilliseconds / N;
            w.Restart(); for (int i = 0; i < N; i++) draw(f, 0); double face = w.Elapsed.TotalMilliseconds / N;
            w.Restart(); for (int i = 0; i < N; i++) make(eye); double g = w.Elapsed.TotalMilliseconds / N;
            w.Restart(); for (int i = 0; i < N; i++) { PvSet("bldgDirty", true); CityPropKit.DrawBldg(cam); } double g0 = w.Elapsed.TotalMilliseconds / N - old;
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

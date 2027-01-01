using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// INSPECT's picture field (pc149), looked at and measured. PSX_PROFILE=PC, PSX_HD=1.
    ///   Arches  every shell whose wheelhouse was thought to carry painted brakes, its wheels off, both sides: as the body is, and
    ///           with the modelled set. What he sees in the arch decides CarViewer.PaintedBrakes, not an old list.
    ///   Still   the inspection page itself at three screens, one shot a kind of picture.
    ///   Play    the page in the running game: every system and part pressed, the longest frame after each press, the pieces lit.
    /// Writes Screenshots/inspectpicture/ and PSXRacing_inspectpicture.txt. On a scratch save.
    /// </summary>
    public static class InspectPictureShots
    {
        internal const string R34 = "nissan_skyline_gt_r_v_spec__r34___99", Z = "nissan_240sx__96", Civic = "honda_civic_sir_ii__eg___95",
                              Teg = "honda_integra_type_r__dc2___98", S14 = "nissan_silvia_k_s_aero__s14___93", SC = "lexus_sc300__97";
        internal static readonly StringBuilder log = new StringBuilder();
        internal static int failures;
        internal static string Dir { get { string d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "inspectpicture"); Directory.CreateDirectory(d); return d; } }
        internal static void Say(string s)
        {
            log.AppendLine(s); Debug.Log("[INSPECTPIC] " + s);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_inspectpicture.txt"), log.ToString());
        }
        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Say("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        // ------------------------------------------------------------------

        static readonly string[] Painted =
        {
            "charger_70", "civic_eg", "coupe_03", "fastback_96", "fixed_roof_99", "gt_hardtop_73", "gtr_89", "gtr_99", "hatch_76",
            "hatch_83_popup", "liftback_95", "pony_fastback_69", "rally_coupe_98", "roadster_99", "roadster_na_popup", "viper_gts",
            "coupe_88", "pony_coupe_67", "rotary_coupe_87", "pony_coupe_96", "crown_victoria", "fullsize_police", "fullsize_taxi", "fullsize_trooper",
        };

        public static void Arches()
        {
            log.Clear(); failures = 0;
            string only = System.Environment.GetEnvironmentVariable("PSX_ARCHES");
            var keys = string.IsNullOrEmpty(only) ? Painted : only.Split(',');
            foreach (var key in keys)
            {
                var spec = CarCatalog.All.FirstOrDefault(s => { var d = Paint.DefFor(s); return d != null && d.key == key; });
                if (spec == null) { Say(key + ": no catalogue car wears it (the page never shows it)"); continue; }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var v = new GameObject("Viewer").AddComponent<CarViewer>();
                v.width = 1500; v.height = 560;
                foreach (int how in new[] { 2, 1 })
                    foreach (bool left in new[] { false, true })
                    {
                        CarViewer.BrakesFor = how;
                        try
                        {
                            v.ShowInspect(null, spec, CarViewer.InspectView.Wheels, null, true, 1500f / 560f);
                            v.SetVisible(true);
                            v.InspectTurn(left ? 180f : 0f, 0f);
                            v.RenderNow(); v.RenderNow();
                            Save(v.Picture, key + (left ? "_left" : "_right") + (how == 2 ? "_bare" : "_set"));
                            v.InspectTurn(left ? -180f : 0f, 0f);
                        }
                        finally { CarViewer.BrakesFor = 0; }
                    }
                Say(key + ": " + spec.name);
            }
            Say("ARCHES DONE");
        }

        internal static void Save(RenderTexture rt, string name)
        {
            var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(false);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        /// <summary>How much of the picture the lit pieces take, in thousandths: drawn with them and without.</summary>
        internal static float Seen(CarViewer v)
        {
            Color32[] Read()
            {
                v.RenderNow();
                var rt = v.Target2; var was = RenderTexture.active; RenderTexture.active = rt;
                var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); RenderTexture.active = was;
                var p = t.GetPixels32(); Object.DestroyImmediate(t); return p;
            }
            v.LitShown(false); var b = Read(); v.LitShown(true); var a = Read();      // (with them last: the picture that is saved)
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 40) n++;
            return n * 1000f / a.Length;
        }

        /// <summary>What can be seen of every lit part of the finished engines, over the bay and on its own, and from where it would be
        /// seen best (PSX_SEEN_ALLROUND=1: 36 places round it, slow).</summary>
        public static void Parts()
        {
            log.Clear(); failures = 0;
            foreach (var id in new[] { Z, Civic, Teg, S14, SC })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var spec = CarCatalog.Get(id); var def = Paint.DefFor(spec);
                var v = new GameObject("Viewer").AddComponent<CarViewer>(); v.width = 390; v.height = 150;
                foreach (var c in new[] { Inspection.Comp.Engine, Inspection.Comp.Transmission, Inspection.Comp.Cooling })
                    foreach (var part in Inspection.SubsOf(c).Select(s => s.key))
                    {
                        var pieces = BenchPicture.Pieces(c, part, BenchPicture.EngineOf(spec, def));
                        if (pieces == null || pieces.All(p => p.StartsWith("+"))) { Say($"{id} {part}: nothing to light"); continue; }
                        string s = $"{id} {part}:";
                        if (CarViewer.HasBay(def))
                        {
                            v.ShowInspect(null, spec, CarViewer.InspectView.Bay, pieces, false, 2.6f); v.SetVisible(true);
                            v.RenderNow(); v.RenderNow();
                            s += $"  bay {Seen(v):0.0} ({v.LitCount} lit)"; Save(v.Target2, "seen_" + def.key + "_" + part + "_bay");
                        }
                        v.ShowInspect(null, spec, CarViewer.InspectView.Engine, pieces, false, 2.6f); v.SetVisible(true);
                        v.RenderNow(); v.RenderNow();
                        float now = Seen(v); Vector2 at = v.InspectFrom; int lit = v.LitCount;
                        Save(v.Target2, "seen_" + def.key + "_" + part + "_engine");
                        float best = 0f; Vector2 from = at; var row = new StringBuilder();
                        if (lit > 0 && System.Environment.GetEnvironmentVariable("PSX_SEEN_ALLROUND") == "1")
                            foreach (float up in new[] { -25f, 10f, 40f })
                                for (float az = -150f; az <= 180f; az += 30f)
                                {
                                    var e = v.InspectFrom; v.InspectTurn(az - e.x, up - e.y); float q = Seen(v);
                                    row.Append($" {q:0}"); if (az > 150f) row.Append(" /");
                                    if (q > best) { best = q; from = new Vector2(az, up); }
                                }
                        Say(s + $"  engine {now:0.0} from {at.x:0}/{at.y:0} ({lit} lit), best {best:0.0} from {from.x:0}/{from.y:0} |{row}");
                    }
            }
            Say("PARTS DONE");
        }

        /// <summary>One editor start for both; the parts' numbers go to PSXRacing_inspectparts.txt.</summary>
        public static void PartsStill()
        {
            Parts();
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_inspectparts.txt"), log.ToString());
            Still();
        }

        // ------------------------------------------------------------------

        static readonly (string name, int w, int h)[] Sizes = { ("fhd", 1920, 1080), ("phone", 2400, 1080), ("t4x3", 1440, 1080) };

        internal static OwnedCar Own(string specId, string id)
        {
            var st = LifeSimManager.State;
            var spec = CarCatalog.Get(specId);
            var car = new OwnedCar { id = id, specId = spec.id, displayName = spec.name, catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 88000f };
            st.cars.Add(car);
            if (!st.tools.Contains(Toolbox.Jack)) st.tools.Add(Toolbox.Jack);
            Toolbox.SetRaise(st, car, Toolbox.Raise.Stands);
            Inspection.Enter(st, car);
            return car;
        }

        public static void Still()
        {
            log.Clear(); failures = 0;
            LifeSimManager.UseScratchSave("inspectpicture");
            bool stand = EngineReal.ShowLayout, draw = BenchPicture.Drawing;
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                LifeSimManager.State.money = 8400;
                var cars = new Dictionary<string, OwnedCar>();
                foreach (var id in new[] { R34, Z, Civic, Teg, S14, SC }) cars[id] = Own(id, "pic_" + cars.Count);
                LifeSimManager.State.tools.Add(Toolbox.Impact);      // (or the page would not take a wheel off)
                void Page(string label, string id, Inspection.Comp c, string part = "", bool off = false, bool drawing = false, bool standIn = false, bool big = false)
                {
                    BenchPicture.Drawing = drawing; EngineReal.ShowLayout = standIn;
                    LifeSimManager.State.activeCar = cars[id].id;
                    LifeHomePreview.Shoot(Dir, label, "inspect", sizes: Sizes, fields: new (string, object)[]
                    { ("inspectCarId", cars[id].id), ("benchCarId", cars[id].id), ("inspectComp", c), ("benchSubKey", part), ("inspectWheelsOff", off), ("benchPicBig", big) });
                }
                Page("r34_a_drawing", R34, Inspection.Comp.Engine);
                Page("r34_b_standin", R34, Inspection.Comp.Engine, standIn: true);
                Page("r34_c_standin_valvecover", R34, Inspection.Comp.Engine, "valvecover", standIn: true);
                Page("r34_d_wheels_on", R34, Inspection.Comp.Wheels);
                Page("r34_e_wheels_off", R34, Inspection.Comp.Wheels, "", true);
                Page("r34_f_rotors", R34, Inspection.Comp.Wheels, "rotors", true);
                Page("r34_g_pads_wheels_on", R34, Inspection.Comp.Wheels, "pads");
                Page("r34_h_suspension", R34, Inspection.Comp.Suspension, "struts");
                Page("r34_i_body", R34, Inspection.Comp.Body, "panels");
                Page("z_a_bay", Z, Inspection.Comp.Engine);
                Page("z_b_plugs", Z, Inspection.Comp.Engine, "plugs");
                Page("z_c_intake", Z, Inspection.Comp.Engine, "intake");
                Page("z_d_radiator", Z, Inspection.Comp.Cooling, "radcore");
                Page("z_e_battery", Z, Inspection.Comp.Engine, "battery");
                Page("z_f_drawing", Z, Inspection.Comp.Engine, "plugs", drawing: true);
                Page("z_g_large_plugs", Z, Inspection.Comp.Engine, "plugs", big: true);
                Page("civic_g_large_engine", Civic, Inspection.Comp.Engine, big: true);
                Page("s14_g_large_waterpump", S14, Inspection.Comp.Cooling, "waterpump", big: true);
                Page("r34_g_large_rotors", R34, Inspection.Comp.Wheels, "rotors", true, big: true);
                Page("eg_h_rotors", Civic, Inspection.Comp.Wheels, "rotors", true);
                Page("civic_a_bay", Civic, Inspection.Comp.Engine);
                Page("civic_b_valvecover", Civic, Inspection.Comp.Engine, "valvecover");
                Page("civic_c_mounts", Civic, Inspection.Comp.Transmission, "mounts");
                Page("teg_a_engine", Teg, Inspection.Comp.Engine);
                Page("teg_b_oilpan", Teg, Inspection.Comp.Engine, "oilpan");
                Page("teg_c_cooling", Teg, Inspection.Comp.Cooling);
                Page("s14_a_throttle", S14, Inspection.Comp.Engine, "throttle");
                Page("s14_b_waterpump", S14, Inspection.Comp.Cooling, "waterpump");
                Page("s14_c_gearbox", S14, Inspection.Comp.Transmission, "transpan");
                Page("sc_a_engine", SC, Inspection.Comp.Engine);
                Page("sc_b_overflow", SC, Inspection.Comp.Cooling, "overflow");
            }
            finally
            {
                EngineReal.ShowLayout = stand; BenchPicture.Drawing = draw;
                LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave();
            }
            Say("STILL DONE");
        }

        // ------------------------------------------------------------------

        public static void Play()
        {
            log.Clear(); failures = 0;
            LifeSimManager.UseScratchSave("inspectpicture");
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            LifeSimManager.State.money = 8400;
            LifeSimManager.State.tools.Add(Toolbox.Impact);      // (or the page would not take a wheel off)
            Own(Z, "pic_z"); Own(Civic, "pic_civic"); Own(S14, "pic_s14"); Own(R34, "pic_r34");
            LifeSimManager.State.activeCar = "pic_z";
            LifeSimManager.Save();
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/LifeHome.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("InspectPictureRunner").AddComponent<InspectPictureRunner>();
        }

        internal static void Finish()
        {
            Say(failures == 0 ? "INSPECT PICTURE OK" : "INSPECT PICTURE FAILED (" + failures + ")");
            LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave();
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class InspectPictureRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        LifeHomeScreen page;
        float end;

        void Awake() { DontDestroyOnLoad(gameObject); end = Time.realtimeSinceStartup + 1200f; }
        void Update() { if (Time.realtimeSinceStartup > end) { InspectPictureShots.Check(false, "hard stop"); InspectPictureShots.Finish(); enabled = false; } }

        IEnumerator Start()
        {
            var it = Body();
            while (true)
            {
                bool more;
                try { more = it.MoveNext(); } catch (System.Exception e) { InspectPictureShots.Check(false, "threw", e); break; }
                if (!more) break;
                yield return it.Current;
            }
            InspectPictureShots.Finish();
        }

        void Set(string f, object v) => typeof(LifeHomeScreen).GetField(f, Any).SetValue(page, v);
        void Press(string car, Inspection.Comp c, string part, bool off, bool big = false)
        {
            Set("benchPicBig", big);
            Set("tab", "inspect"); Set("inspectCarId", car); Set("benchCarId", car); Set("inspectComp", c); Set("benchSubKey", part);
            Set("benchFaultId", ""); Set("benchRoll", null); Set("inspectWheelsOff", off);
            typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(page, null);
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 30; i++) yield return null;
            page = FindAnyObjectByType<LifeHomeScreen>(); CarViewer.InspectEase = System.Environment.GetEnvironmentVariable("PSX_PICTURE_QUICK") != "1";
            InspectPictureShots.Check(page != null, "the home screen is up, " + SystemInfo.graphicsDeviceName);
            if (page == null) yield break;
            string dir = InspectPictureShots.Dir;
            var viewerF = typeof(LifeHomeScreen).GetField("viewer", Any);
            var worst = new Dictionary<string, float>();
            // the drawing first (what a press costs without any of this), then the pictures, then the pictures again
            // (PSX_PICTURE_QUICK=1: one round, two cars, few frames: what it looks like, on the processor, no times)
            bool quick = System.Environment.GetEnvironmentVariable("PSX_PICTURE_QUICK") == "1";
            int settle = quick ? 8 : 45;
            foreach (int round in quick ? new[] { 1 } : new[] { 0, 1, 2 })
            {
                BenchPicture.Drawing = round == 0;
                string onlyCars = System.Environment.GetEnvironmentVariable("PSX_PICTURE_CARS");
                foreach (var car in !string.IsNullOrEmpty(onlyCars) ? onlyCars.Split(',') : quick ? new[] { "pic_z", "pic_r34" } : new[] { "pic_z", "pic_civic", "pic_s14", "pic_r34" })
                    foreach (var c in Inspection.Order)
                    {
                        if (System.Environment.GetEnvironmentVariable("PSX_PICTURE_COMPS") is string cs && cs != "" && !cs.Split(',').Contains(c.ToString())) continue;
                        var parts = new List<string> { "" };
                        if (round > 0) parts.AddRange(Inspection.SubsOf(c).Select(s => s.key));
                        foreach (var part in parts)
                        {
                            bool off = c == Inspection.Comp.Wheels && part != "tires" && part != "rims";
                            float before = 0f; for (int i = 0; i < 4; i++) { yield return null; before = Mathf.Max(before, Time.unscaledDeltaTime); }
                            Press(car, c, part, off);
                            float top = 0f, t0 = Time.realtimeSinceStartup; int at = 0, n = 0; CarViewer v = null; int firsts = 0;
                            while (n < settle || v != null && !v.LitSettled && Time.realtimeSinceStartup - t0 < 6f)
                            {
                                yield return null; n++;
                                v = (CarViewer)viewerF.GetValue(page);
                                if (Time.unscaledDeltaTime > top) { top = Time.unscaledDeltaTime; at = n; }
                                // what the first frames of a car's engine look like (this very press is not measured)
                                if (round == 1 && c == Inspection.Comp.Engine && part == "" && v != null && v.EngineUp && firsts < 2)
                                { InspectPictureShots.Save(v.Target2, "first_" + car.Substring(4) + "_" + firsts++); top = 0f; }
                            }
                            string what = car.Substring(4) + " " + c + (part.Length > 0 ? " / " + part : "") + (round == 0 ? ", drawing" : ", " + (v != null ? v.Inspecting.ToString() : "none"));
                            var asked = BenchPicture.Pieces(c, part);
                            bool named = asked != null && asked.Any(a => !a.StartsWith("+"));
                            bool shows = round > 0 && v != null && v.Inspecting != CarViewer.InspectView.None;
                            InspectPictureShots.Say($"    round {round}: {what}: longest frame {top * 1000f:0.0} ms (frame {at} after the press; {before * 1000f:0.0} before)" +
                                (shows && named ? $"; {v.LitCount} pieces lit" + (v.LitSettled ? "" : ", NOT SETTLED") + (round == 1 ? $", {InspectPictureShots.Seen(v):0.0} thousandths of the picture" : "") : ""));
                            string k = round + (shows ? " picture" : " drawing");
                            worst[k] = Mathf.Max(worst.TryGetValue(k, out var w) ? w : 0f, top);
                            if (round == 1 && shows) InspectPictureShots.Save(v.Target2, "play_" + car.Substring(4) + "_" + c + (part.Length > 0 ? "_" + part : ""));
                            if (quick && shows && v.Inspecting == CarViewer.InspectView.Under && asked != null && (asked.Contains("+corner") || part == "mounts" || part == "endlinks"))
                            {
                                var row = new StringBuilder(); float best = 0f; Vector2 from = v.InspectFrom;
                                foreach (float up in new[] { -10f, -30f, -55f })
                                {
                                    for (float az = -150f; az <= 180f; az += 30f)
                                    {
                                        var e = v.InspectFrom; v.InspectTurn(Mathf.DeltaAngle(e.x, az), up - e.y); float q = InspectPictureShots.Seen(v);
                                        row.Append($" {q:0.0}"); if (q > best) { best = q; from = new Vector2(az, up); }
                                    }
                                    row.Append(" /");
                                }
                                { var e = v.InspectFrom; v.InspectTurn(Mathf.DeltaAngle(e.x, from.x), from.y - e.y); v.RenderNow(); InspectPictureShots.Save(v.Target2, "best_" + car.Substring(4) + "_" + part); }
                                InspectPictureShots.Say($"      best {best:0.0} from {from.x:0}/{from.y:0} |{row}");
                            }
                            if (round == 1 && shows && named && c != Inspection.Comp.Body)
                            {
                                // Two cases have nothing to light, and only these two: discs on the shell's own walls, and the Civic's engine, which came without mounts.
                                bool none = c == Inspection.Comp.Wheels && CarViewer.OwnBrakes(v.Shown) || car == "pic_civic" && part == "mounts";
                                InspectPictureShots.Check(v.LitSettled && v.LitCount > 0 == !none, what + (none ? ": known to have nothing to light" : ": its piece is found and lit"), v.LitCount);
                            }
                        }
                    }
            }
            foreach (var k in worst) InspectPictureShots.Say($"  longest frame, round {k.Key}: {k.Value * 1000f:0.0} ms");
            if (!quick) InspectPictureShots.Check(worst.Where(k => k.Key.EndsWith("picture")).All(k => k.Value < 0.050f), "no frame of 50 ms when the picture changes");
            // the picture alone on the page: from the small one to the large one, as a press does it
            string cars = System.Environment.GetEnvironmentVariable("PSX_PICTURE_CARS");
            foreach (var (car, c, part, off) in new[] { ("pic_z", Inspection.Comp.Engine, "", false), ("pic_z", Inspection.Comp.Transmission, "", false), ("pic_z", Inspection.Comp.Suspension, "springs", false),
                                                        ("pic_z", Inspection.Comp.Suspension, "springs", true), ("pic_z", Inspection.Comp.Suspension, "struts", true), ("pic_civic", Inspection.Comp.Engine, "valvecover", false),
                                                        ("pic_s14", Inspection.Comp.Engine, "throttle", false), ("pic_r34", Inspection.Comp.Wheels, "rotors", true) })
            {
                if (!string.IsNullOrEmpty(cars) && !cars.Split(',').Contains(car)) continue;
                BenchPicture.Drawing = false;
                Press(car, c, part, off);
                for (int i = 0; i < settle * 2; i++) yield return null;
                var vs = (CarViewer)viewerF.GetValue(page);
                string name = car.Substring(4) + "_" + c + (part != "" ? "_" + part : "") + (off ? "_off" : "");
                if (off) InspectPictureShots.Save(vs.Target2, "play_" + name);
                Press(car, c, part, off, true);
                float top = 0f; int at = 0;
                for (int i = 0; i < settle; i++) { yield return null; if (Time.unscaledDeltaTime > top) { top = Time.unscaledDeltaTime; at = i + 1; } }
                InspectPictureShots.Save(vs.Target2, "big_" + name);
                InspectPictureShots.Say($"    large: {name}: {vs.Target2.width} x {vs.Target2.height}, longest frame {top * 1000f:0.0} ms (frame {at}); {vs.LitCount} lit, {InspectPictureShots.Seen(vs):0.0} thousandths");
                if (!quick) InspectPictureShots.Check(top < 0.050f, "the large picture comes without a frame of 50 ms", top * 1000f);
                Set("tab", "inspect");
                typeof(LifeHomeScreen).GetMethod("GoBack", Any).Invoke(page, null);
                InspectPictureShots.Check((string)typeof(LifeHomeScreen).GetField("tab", Any).GetValue(page) == "inspect" && !(bool)typeof(LifeHomeScreen).GetField("benchPicBig", Any).GetValue(page), "BACK is the page again");
                for (int i = 0; i < settle; i++) yield return null;
            }
            // turned, tilted, zoomed
            Press("pic_z", Inspection.Comp.Engine, "", false);
            for (int i = 0; i < 60; i++) yield return null;
            var vw = (CarViewer)viewerF.GetValue(page);
            vw.InspectTurn(50f, -18f); vw.InspectZoom(0.55f);
            for (int i = 0; i < 60; i++) yield return null;
            InspectPictureShots.Save(vw.Target2, "play_z_turned_zoomed");
            // memory, then away from the page: everything it held is let go
            long Mem() { System.GC.Collect(); return UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576; }
            // (the driver's own number may stay up after files are gone: the files are counted too)
            string Files()
            {
                long t = 0, m = 0; int gear = 0, engine = 0;
                foreach (var x in Resources.FindObjectsOfTypeAll<Texture>()) t += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x);
                foreach (var x in Resources.FindObjectsOfTypeAll<Mesh>())
                {
                    m += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x);
                    if (x.name.StartsWith("RG_")) gear++; else if (x.name.StartsWith("Eng_")) engine++;
                }
                return $"textures {t / 1048576} MB, meshes {m / 1048576} MB, of them {gear} of the running gear and {engine} of an engine";
            }
            Press("pic_z", Inspection.Comp.Suspension, "", false);
            for (int i = 0; i < 90; i++) yield return null;
            InspectPictureShots.Say("  files up: " + Files());
            InspectPictureShots.Say($"  the picture is {vw.Target2.width} x {vw.Target2.height}; graphics memory with the running gear up {Mem()} MB");
            Set("tab", "main"); typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(page, null);
            float left = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - left < 4.5f) yield return null;
            var kits = FindObjectsByType<InspectionKit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            InspectPictureShots.Check(kits.Length == 0, "away from the page, the running gear is gone", kits.Length);
            InspectPictureShots.Check(GameObject.Find("InspectEngine") == null, "...and the engine on its own");
            yield return Resources.UnloadUnusedAssets();
            InspectPictureShots.Say($"  graphics memory after {Mem()} MB");
            InspectPictureShots.Say("  files after: " + Files());
        }
    }
}

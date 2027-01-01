using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PACK AT NIGHT (light-1231, the owner's slide 16 of 12-31: Linn Cove, night, 22 s after the start, eight cars close together, the road an
    /// even tan and the cars flat). A real night race is started, the field is let run until traffic is about, then everybody is stood where
    /// LP_SCENES says and one picture is taken a scene and a variant, as the player gets it (halation and the display's blit included).
    ///   LP_VENUE BlueRidge, LP_CAR / LP_SHELL / LP_SKIN the own car, LP_RIVALS "spec;spec", LP_LEFT metres to the finish at the own car
    ///   LP_SCENES  a file: name|P:ds,lat,turn R0:ds,lat,turn T0:ds,lat,turn|chase, seat or x,y,z,yaw,pitch,fov in the own car's frame|lights (all, own)|own car's open panels (CarParts bits, 1 = hood)|hour|switches (as in LP_VARS)|shells (as in LP_SHELLS)|slide: pictures,metres (the camera to its right, a picture a step: pan/)
    ///              (ds metres ahead of the spot, lat metres right of the path; a car that is not named is put far away)
    ///   LP_VARS    name:Type.Member=value,...;name:...   every variant of every scene (static members, set back afterwards)
    ///   LP_TOD     the hour (TimeOfDay's number), else night
    ///   LP_SHELLS  "shell,shell": every picture of every scene with the own car dressed as each of them (name_shell_variant)
    ///   LP_FIRST   a static method (Type.Method) run before the scene is opened
    ///   LP_THEN    a static method (Type.Method) run in the same editor after the pictures, out of play mode
    ///   LP_ROWS    his LAB rows by id, all set to NEW / ON before the scene loads
    ///   LP_MOVE    a scene's name: it is driven at LP_KMH for LP_SECS, 30 pictures a second, and the brightness of the road and the car ahead is
    ///              written down for every frame (flicker)
    /// </summary>
    public static class LightPackShots
    {
        internal static string dir, tag; internal static readonly StringBuilder log = new StringBuilder();
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static float EnvF(string k, float d) => float.TryParse(Env(k, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : d;
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[LightPack] " + s); File.WriteAllText(Path.Combine(dir, "lightpack_" + tag + ".txt"), log.ToString()); }

        /// <summary>The shaders the light goes through, compiled for the player's Direct3D (no card asked for).</summary>
        public static void Compile()
        {
            dir = Env("LP_OUT", "."); tag = Env("LP_TAG", "compile"); Directory.CreateDirectory(dir); int bad = 0;
            foreach (var one in Env("LP_KINDS", "PSX/Lit:|PSX/Lit:PSX_HD|PSX/Lit:PSX_FACADE|PSX/Lit:PSX_FACADE PSX_HD|PSX/CarPaint:|PSX/CarPaint:PSX_HD|PSX/LitTransparent:|PSX/BehindGlass:|PSX/Cabin:|PSX/CarLens:|PSX/Decal:|PSX/Rain:|PSX/Water:").Split('|'))
            {
                var f = one.Split(':'); var sh = Shader.Find(f[0]); if (sh == null) { Line(f[0] + ": no such shader"); continue; }
                var sub = ShaderUtil.GetShaderData(sh).GetSubshader(0);
                for (int p = 0; p < sub.PassCount; p++)
                {
                    var r = sub.GetPass(p).CompileVariant(UnityEditor.Rendering.ShaderType.Fragment, f[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                    string err = ""; foreach (var m in r.Messages) if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) err += $" [{m.message} line {m.line}]";
                    if (!r.Success || err != "") { bad++; Line($"{f[0]} [{f[1]}] pass {p}: FAILS{err}"); } else Line($"{f[0]} [{f[1]}] pass {p}: compiles");
                }
            }
            Line(bad == 0 ? "ALL COMPILE" : bad + " FAIL"); EditorApplication.Exit(bad == 0 ? 0 : 1);
        }

        /// <summary>The city off the shipped tiles (PSX_TILECACHE_DIR), whatever number this checkout would give them.</summary>
        internal static bool Tiles()
        {
            string folder = Env("PSX_TILECACHE_DIR", ""); if (folder == "") return false;
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            var m = City.CityTileCache.Manifest.Load(folder); if (m == null) { Line("NO TILES in " + folder); return false; }
            City.CityTileCache.EditorFingerprint = () => m.fingerprint; City.CityTileCache.Reset(); City.CityShaderWarm.Enabled = false;
            Line((City.CityTileCache.On ? "tiles: " : "NO TILES: ") + City.CityTileCache.Why); return City.CityTileCache.On;
        }

        public static void Run()
        {
            foreach (LogType t in Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            dir = Env("LP_OUT", "."); tag = Env("LP_TAG", "x"); Directory.CreateDirectory(dir); log.Clear();
            if (Env("LP_FIRST", "") != "") { string first = Env("LP_FIRST", ""); int dot = first.LastIndexOf('.'); typeof(LightPackShots).Assembly.GetType("PSXRacing.EditorTools." + first.Substring(0, dot)).GetMethod(first.Substring(dot + 1)).Invoke(null, null); Line("first " + first); }
            ShaderUtil.allowAsyncCompilation = true; TitleScreen.Skip = true; EditionParking.RecoverIfNeeded();
            int pc = Array.IndexOf(QualitySettings.names, "PC"); if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            TexturePrefs.Enhanced = true;
            Tiles(); City.CityMeshes.PlayerViewForTools = true; string venue = Env("LP_VENUE", "BlueRidge"); int v = TrackCatalog.IndexOf(venue);
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(v)].path);
            RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = v; RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.TimeOfDayIndex = (int)EnvF("LP_TOD", TimeOfDay.Night); RaceHandoff.WeatherOverride = (int)Weather.Clear; RaceHandoff.CalendarDay = (int)EnvF("LP_DAY", 140f);
            RaceHandoff.TrafficLevel = TrafficLevels.Heavy; RaceHandoff.CarSpecId = Env("LP_CAR", "nissan_silvia_k_s__s13___91");
            var rivals = Env("LP_RIVALS", "mazda_rx_7_type_rz__fd__j___96;honda_civic_sir_ii__eg___95;toyota_supra_rz__97;dodge_viper_gts__99;nissan_silvia_k_s_aero__s14___96;subaru_impreza_sedan_wrx_sti_version_vi__gc___99;mitsubishi_lancer_evolution_vi_gsr__99").Split(';');
            RaceHandoff.OpponentSpecIds = string.Join(";", rivals); RaceHandoff.OpponentSkills = string.Join(";", rivals.Select((_, i) => (1f - 0.01f * i).ToString("0.00", CultureInfo.InvariantCulture)));
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        /// <summary>His rows, before the scene is loaded.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Rows()
        {
            string rows = Env("LP_ROWS", ""); if (rows == "" || dir == null) return;
            var write = typeof(LabSwitches).GetMethod("WriteRow", BindingFlags.NonPublic | BindingFlags.Static); int n = 0; string none = "";
            foreach (var id in rows.Split(','))
            {
                var r = LabSwitches.Find(id); if (r == null || !r.Present) { none += " " + id; continue; }
                LabSwitches.Set(r, true, false); if (r.when == LabWhen.NextLoad) write.Invoke(null, new object[] { r, true }); n++;
            }
            Line(n + " of his rows on" + (none != "" ? "; not here:" + none : ""));
        }

        internal static void Then(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= Then; string what = Env("LP_THEN", ""); int d = what.LastIndexOf('.'); Line("then " + what);
            EditorApplication.delayCall += () =>
            {
                try { typeof(LightPackShots).Assembly.GetType("PSXRacing.EditorTools." + what.Substring(0, d)).GetMethod(what.Substring(d + 1)).Invoke(null, null); }
                catch (Exception e) { Line("THEN FAILED " + e); EditorApplication.Exit(1); }
            };
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var g = new GameObject("LightPackRunner"); UnityEngine.Object.DontDestroyOnLoad(g); g.AddComponent<LightPackRunner>();
        }
    }

    [DefaultExecutionOrder(32000)]
    public class LightPackRunner : MonoBehaviour
    {
        const int Ground = ~((1 << 2) | (1 << 9) | (1 << 10) | (1 << 11));
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        float born; RaceManager rm; TrackPath path; float s0;
        static void Line(string s) => LightPackShots.Line(s);
        static string Env(string k, string d) => LightPackShots.Env(k, d);
        static float EnvF(string k, float d) => LightPackShots.EnvF(k, d);
        void Update() { AudioListener.pause = true; if (Time.realtimeSinceStartup - born > 2400f) { Line("HUNG"); EditorApplication.Exit(1); } }

        class Car { public string id; public Transform t; public Rigidbody rb; public CarController cc; public CarLights l; public float up; public float ds, lat, turn; public bool here; }
        readonly List<Car> cars = new List<Car>();

        Vector3 PathAt(float s, out Vector3 tan)
        {
            float k = s / path.spacing; int i = Mathf.FloorToInt(k);
            tan = path.GetTangent(i); return Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), k - i);
        }

        bool Spot(float ds, float lat, float turn, out Vector3 pos, out Quaternion rot, out Vector3 up)
        {
            var c = PathAt(s0 + ds, out var tan); var right = Vector3.Cross(Vector3.up, tan).normalized; var p = c + right * lat;
            pos = p; rot = Quaternion.LookRotation(tan); up = Vector3.up;
            float best = float.MaxValue; bool ok = false;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 4f, Vector3.down, 12f, Ground, QueryTriggerInteraction.Ignore))
            {
                if (h.rigidbody != null || h.collider.GetComponentInParent<CarLights>() != null || h.normal.y < 0.5f || h.distance > best) continue;
                best = h.distance; pos = h.point; up = h.normal; ok = true;
            }
            var f = Quaternion.AngleAxis(turn, up) * Vector3.ProjectOnPlane(tan, up).normalized; rot = Quaternion.LookRotation(f, up);
            return ok;
        }

        void Put(Car c, float along)
        {
            if (!c.here) { Set(c, new Vector3(0f, -900f - 20f * cars.IndexOf(c), 0f), Quaternion.identity); return; }
            Spot(c.ds + along, c.lat, c.turn, out var p, out var r, out var up); Set(c, p + up * c.up, r);
        }
        static void Set(Car c, Vector3 p, Quaternion r)
        {
            if (c.cc != null) c.cc.TeleportTo(p, r); else { c.t.SetPositionAndRotation(p, r); if (c.rb != null) { c.rb.position = p; c.rb.rotation = r; } }
        }

        IEnumerator Start()
        {
            born = Time.realtimeSinceStartup; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            while (RaceManager.Instance == null && Time.realtimeSinceStartup - born < 400f) yield return null;
            rm = RaceManager.Instance; if (rm == null) { Line("no race"); EditorApplication.Exit(1); yield break; }
            path = rm.path; var me = rm.playerCar;
            foreach (var mb in me.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput) mb.enabled = false;
            string shell = Env("LP_SHELL", "fastback_96");
            if (shell != "") { var def = CarModelLibrary.Load(shell); var b = me.GetComponent<CarBody>(); if (!PaintMix.TryParse(Env("LP_SKIN", "white"), out int k)) k = Mathf.Max(0, Array.FindIndex(def.skinNames, x => x.IndexOf(Env("LP_SKIN", "white"), StringComparison.OrdinalIgnoreCase) >= 0)); b.Apply(def, k); Line("own shell " + def.name + ", paints " + string.Join(" ", def.skinNames) + ", wears " + (k < def.skinNames.Length ? def.skinNames[k] : PaintMix.SaveName(k))); }
            Time.captureFramerate = 30;
            while (rm.State == RaceManager.RaceState.Countdown) yield return null;
            for (int i = 0; i < 30 * EnvF("LP_RUN", 14f); i++) yield return null;
            var ts = TrafficSystem.Instance; if (ts != null) ts.enabled = false;
            foreach (var x in FindObjectsByType<StuckRecovery>(FindObjectsInactive.Include)) x.enabled = false;
            foreach (var x in FindObjectsByType<AIDriver>(FindObjectsInactive.Include)) x.enabled = false;
            cars.Add(new Car { id = "P", t = me.transform, cc = me, rb = me.GetComponent<Rigidbody>(), l = me.GetComponent<CarLights>() }); int n = 0;
            foreach (var c in rm.allCars) if (c != null && c != me) cars.Add(new Car { id = "R" + n++, t = c.transform, cc = c, rb = c.GetComponent<Rigidbody>(), l = c.GetComponent<CarLights>() });
            n = 0; foreach (var l in FindObjectsByType<CarLights>(FindObjectsSortMode.InstanceID)) if (l.isActiveAndEnabled && l.GetComponentInParent<CarController>() == null && n < 8) cars.Add(new Car { id = "T" + n++, t = l.transform, rb = l.GetComponent<Rigidbody>(), l = l });
            float len = path.TotalLength, fin = rm.sprintFinishIndex > 0 ? rm.sprintFinishIndex * path.spacing : len, at = path.NearestIndex(me.transform.position) * path.spacing;
            s0 = Env("LP_LEFT", "") != "" ? Mathf.Repeat(fin - EnvF("LP_LEFT", 6760f), len) : at + EnvF("LP_AHEAD", 0f);
            Line($"race {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}: path {len:0} m, spacing {path.spacing:0.00}, finish at {fin:0}, own car at {at:0} after the run, the spot s {s0:0}; cars {string.Join(" ", cars.Select(c => c.id + "=" + (c.cc != null && c.cc.GetComponent<CarBody>() != null && c.cc.GetComponent<CarBody>().Def != null ? c.cc.GetComponent<CarBody>().Def.name : c.t.name)))}");
            { var h = new StringBuilder("the road's turn from the spot on, degrees a 10 m:"); PathAt(s0, out var t0); for (float d = 10f; d <= 200f; d += 10f) { PathAt(s0 + d, out var t1); h.Append(' ').Append(Vector3.SignedAngle(t0, t1, Vector3.up).ToString("0", Inv)); t0 = t1; } Line(h.ToString()); }
            var rig = Camera.main.GetComponent<ChaseCamera>();
            foreach (var l in File.ReadAllLines(Env("LP_SCENES", "")))
            {
                var f = l.Split('|'); if (f.Length < 3 || l[0] == '#') continue;
                if (RunningGearCut.EndSoon) { Line("TOLD TO END before " + f[0]); EditorApplication.Exit(7); yield break; }
                foreach (var c in cars) c.here = false;
                foreach (var w in f[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var k = w.Split(':'); var c = cars.FirstOrDefault(x => x.id == k[0]); if (c == null) { Line(f[0] + ": there is no car " + k[0]); continue; }
                    var a = k[1].Split(',').Select(x => float.Parse(x, Inv)).ToArray(); c.ds = a[0]; c.lat = a[1]; c.turn = a.Length > 2 ? a[2] : 0f; c.here = true;
                }
                // everybody on his wheels (0.45 m up, brakes on, let down), then held; a traffic car keeps the height it drove at
                foreach (var c in cars)
                {
                    if (c.up == 0f) c.up = c.cc != null ? 0.45f : Mathf.Clamp(HeightNow(c), 0f, 1.2f);
                    if (c.rb != null) { c.rb.interpolation = RigidbodyInterpolation.None; c.rb.isKinematic = true; }
                    Put(c, 0f); if (c.cc != null && c.here && c.up == 0.45f) { c.rb.isKinematic = false; c.cc.handbrakeInput = true; }
                }
                if (cars.Any(c => c.cc != null && c.here && !c.rb.isKinematic)) for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                foreach (var c in cars) if (c.cc != null && c.here && !c.rb.isKinematic) { c.up = Mathf.Max(0.02f, HeightNow(c)); c.rb.isKinematic = true; Put(c, 0f); }
                bool own = f.Length > 3 && f[3] == "own"; foreach (var c in cars) if (c.l != null) c.l.enabled = c.here && (!own || c.id == "P");
                { var b = me.GetComponent<CarBody>(); int open = f.Length > 4 ? int.Parse(f[4], Inv) : 0; CarParts.Set(b.bodyFilter, b.Def, open, true); }
                int hour = f.Length > 5 && f[5] != "" ? int.Parse(f[5], Inv) : -1; var gl = FindFirstObjectByType<PSXGlobals>();
                if (hour >= 0 && hour != TimeOfDay.Current && gl != null && gl.sun != null) { TimeOfDay.Apply(hour, gl.sun); gl.Apply(); CarLights.SetAll(TimeOfDay.At(hour).lightsOn); }
                var mine = f.Length > 6 ? Turn(f[6]) : new List<Action>();
                var cam = Camera.main; bool seat = f[2] == "seat", chase = seat || f[2] == "chase"; rig.enabled = chase; ChaseCamera.PreviewView(seat ? ChaseCamera.View.Cockpit : ChaseCamera.View.Chase);
                if (!chase) { var v = f[2].Split(',').Select(x => float.Parse(x, Inv)).ToArray(); var o = me.transform; cam.transform.SetPositionAndRotation(o.TransformPoint(new Vector3(v[0], v[1], v[2])), o.rotation * Quaternion.Euler(v[4], v[3], 0f)); if (v.Length > 5) cam.fieldOfView = v[5]; }
                for (int i = 0; i < EnvF("LP_SETTLE", 60f); i++) yield return null;
                if (Env("LP_MOVE", "") == f[0]) { foreach (var x in Vars()) { var back = Turn(x.sets); yield return Move(cam, f[0] + "_" + x.name); foreach (var b in back) b(); } }
                else foreach (var who in (f.Length > 7 && f[7] != "" ? f[7] : Env("LP_SHELLS", "-")).Split(','))
                {
                    if (who != "-")
                    {
                        var def = CarModelLibrary.Load(who); var b = me.GetComponent<CarBody>(); if (def == null || def.key != who) { Line("no shell " + who); continue; }
                        b.Apply(def, Mathf.Max(0, Array.FindIndex(def.skinNames, n2 => n2.IndexOf(Env("LP_SKIN", "white"), StringComparison.OrdinalIgnoreCase) >= 0)));
                        CarParts.Set(b.bodyFilter, b.Def, f.Length > 4 ? int.Parse(f[4], Inv) : 0, true); for (int i = 0; i < EnvF("LP_SETTLE", 60f); i++) yield return null;
                    }
                    foreach (var x in Vars())
                {
                    var back = Turn(x.sets); for (int i = 0; i < 6; i++) yield return null;
                    yield return Grab(cam, f[0] + (who != "-" ? "_" + who : "") + "_" + x.name);
                    if (f.Length > 8 && f[8] != "" && !chase)
                    {
                        var sl = f[8].Split(','); int steps = int.Parse(sl[0], Inv); float by = float.Parse(sl[1], Inv); var home = cam.transform.position; string folder = Path.Combine(LightPackShots.dir, "pan"); Directory.CreateDirectory(folder);
                        for (int i = 0; i < steps; i++)
                        {
                            bool done = false; late = () => { Take(cam); done = true; }; while (!done) yield return null;
                            File.WriteAllBytes(Path.Combine(folder, $"{f[0]}_{who}_{i:00}.jpg"), read.EncodeToJPG(95)); cam.transform.position += cam.transform.right * by;
                        }
                        cam.transform.position = home;
                    }
                    foreach (var b in back) b();
                }
                }
                foreach (var b in mine) b();
                Line($"{f[0]}: own car at {me.transform.position:0.0}, {Vector3.Dot(me.transform.up, Vector3.up):0.00}; {CarLights.PushedCount} lamps in the table; light on the road ahead (3, 8, 15, 30 m): " +
                     string.Join(" ", new[] { 3f, 8f, 15f, 30f }.Select(d => { Spot(d, 1.6f, 0f, out var p, out _, out var up); var b = CarLights.BeamLightAt(p, up); return b.x.ToString("0.00", Inv); })));
            }
            Line("DONE"); if (Env("LP_THEN", "") == "") EditorApplication.Exit(0); else { EditorApplication.playModeStateChanged += LightPackShots.Then; EditorApplication.ExitPlaymode(); }
        }

        float HeightNow(Car c)
        {
            float best = 0.45f, d = float.MaxValue;
            foreach (var h in Physics.RaycastAll(c.t.position + Vector3.up * 1.5f, Vector3.down, 6f, Ground, QueryTriggerInteraction.Ignore))
                if (h.rigidbody == null && h.collider.GetComponentInParent<CarLights>() == null && h.distance < d) { d = h.distance; best = d - 1.5f; }
            return best;
        }

        static List<(string name, string sets)> Vars()
        {
            var r = new List<(string, string)>();
            foreach (var v in Env("LP_VARS", "now:").Split(';')) { int i = v.IndexOf(':'); if (i > 0) r.Add((v.Substring(0, i), v.Substring(i + 1))); }
            return r;
        }
        internal static List<Action> Turn(string sets)
        {
            var back = new List<Action>(); const BindingFlags B = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var s in sets.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (s[0] == '_') { int g = s.IndexOf('='); string gn = s.Substring(0, g); Shader.SetGlobalFloat(gn, float.Parse(s.Substring(g + 1), Inv)); back.Add(() => Shader.SetGlobalFloat(gn, 0f)); continue; }
                int e = s.IndexOf('='), d = s.LastIndexOf('.', e); var ty = typeof(CarLights).Assembly.GetType("PSXRacing." + s.Substring(0, d)); string m = s.Substring(d + 1, e - d - 1), val = s.Substring(e + 1);
                var fi = ty?.GetField(m, B); var pi = ty?.GetProperty(m, B); if (fi == null && pi == null) { Debug.LogWarning("no " + s); continue; }
                var t = fi != null ? fi.FieldType : pi.PropertyType; object v = t == typeof(bool) ? (object)(val == "1" || val == "true") : t == typeof(int) ? int.Parse(val, Inv) : (object)float.Parse(val, Inv);
                object old = fi != null ? fi.GetValue(null) : pi.GetValue(null); void To(object o) { if (fi != null) fi.SetValue(null, o); else pi.SetValue(null, o); }
                To(v); back.Add(() => To(old));
            }
            return back;
        }

        // ---- the picture: last of all in its frame (the forest is queued anew every frame, up to LateUpdate) ----
        Action late; void LateUpdate() { var w = late; late = null; w?.Invoke(); }
        // (shaders compile many at a time beside the game; no picture is kept while one is missing: its place would be cyan)
        IEnumerator Grab(Camera cam, string name)
        {
            for (int calm = 0, tries = 0; calm < 3 && tries < 4000; tries++)
            {
                bool done = false; late = () => { Take(cam); done = true; }; while (!done) yield return null;
                if (ShaderUtil.anythingCompiling) { calm = 0; System.Threading.Thread.Sleep(200); } else calm++;
            }
            File.WriteAllBytes(Path.Combine(LightPackShots.dir, name + "_" + LightPackShots.tag + ".jpg"), read.EncodeToJPG(93));
        }

        RenderTexture rt, shown; Material shownMat; Texture2D read;
        void Take(Camera cam)
        {
            int W = (int)EnvF("LP_W", 1920f), H = (int)EnvF("LP_H", 1080f);
            if (rt == null)
            {
                rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32); rt.Create(); shown = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32); shown.Create(); read = new Texture2D(W, H, TextureFormat.RGB24, false);
                var o = FindFirstObjectByType<PSXCameraOutput>(); var m = o != null && o.display != null ? o.display.material : null;
                if (m != null && m.HasProperty("_ColorDepth")) { shownMat = new Material(m); shownMat.SetFloat("_ColorDepth", 8f); shownMat.SetFloat("_DitherStrength", 0f); }
            }
            var target = cam.targetTexture; cam.targetTexture = rt;   // (the frame's shape is the picture's)
            var req = new RenderPipeline.StandardRequest { destination = rt }; if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            cam.targetTexture = target; var src = rt;
            if (shownMat != null) { var glow = Halation.Wanted(shownMat) ? Halation.BuildNow(rt) : null; Halation.Apply(shownMat, glow); Graphics.Blit(rt, shown, shownMat); Halation.Release(ref glow); src = shown; }
            var prev = RenderTexture.active; RenderTexture.active = src; read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false); RenderTexture.active = prev; read.Apply(false);
        }

        /// <summary>Everybody drives on together, 30 pictures a second; the mean brightness of the car ahead's back and of the road before it, frame by frame.</summary>
        IEnumerator Move(Camera cam, string name)
        {
            float v = EnvF("LP_KMH", 60f) / 3.6f, along = 0f; int frames = (int)(30f * EnvF("LP_SECS", 10f)); var csv = new StringBuilder("frame,road,tail,own\n");
            var lead = cars.Where(c => c.here && c.ds > 5f && c.cc != null).OrderBy(c => c.ds).FirstOrDefault(); float[] was = null; var step = new float[3]; var at = new int[3];
            for (int i = 0; i < frames; i++)
            {
                along += v / 30f; foreach (var c in cars) if (c.here) Put(c, along);
                bool done = false; int k = i;
                late = () =>
                {
                    Take(cam); var px = read.GetPixels32(); var now = new float[3];
                    Spot(along + 9f, 1.6f, 0f, out var road, out _, out _);
                    now[0] = Mean(px, cam, road, 0.6f); now[1] = lead != null ? Mean(px, cam, lead.t.position - lead.t.forward * 2.2f + lead.t.up * 0.4f, 0.5f) : 0f; now[2] = Mean(px, cam, cars[0].t.position - cars[0].t.forward * 2.0f + cars[0].t.up * 0.5f, 0.4f);
                    csv.Append(k).Append(',').Append(string.Join(",", now.Select(x => x.ToString("0.0", Inv)))).Append('\n');
                    if (was != null && k > 5) for (int j = 0; j < 3; j++) if (Mathf.Abs(now[j] - was[j]) > step[j]) { step[j] = Mathf.Abs(now[j] - was[j]); at[j] = k; }
                    was = now; if (k % 60 == 0) File.WriteAllBytes(Path.Combine(LightPackShots.dir, name + "_" + k.ToString("000") + "_" + LightPackShots.tag + ".jpg"), read.EncodeToJPG(88)); done = true;
                };
                while (!done) yield return null;
            }
            foreach (var c in cars) if (c.here) Put(c, 0f);
            File.WriteAllText(Path.Combine(LightPackShots.dir, name + "_" + LightPackShots.tag + ".csv"), csv.ToString());
            Line($"{name}: {frames} frames at {v * 3.6f:0} km/h; the largest step from one frame to the next (of 255): road {step[0]:0.0} (frame {at[0]}), the car ahead {step[1]:0.0} ({at[1]}), own car {step[2]:0.0} ({at[2]})");
        }
        float Mean(Color32[] px, Camera cam, Vector3 w, float m)
        {
            int W = read.width, H = read.height; var p = cam.WorldToViewportPoint(w); if (p.z < 0.5f) return -1f;
            float half = m / p.z / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * H; int cx = (int)(p.x * W), cy = (int)(p.y * H), h = Mathf.Max(2, (int)(half * 0.5f)), n = 0; double s = 0;
            for (int y = Mathf.Max(0, cy - h); y <= Mathf.Min(H - 1, cy + h); y++) for (int x = Mathf.Max(0, cx - h); x <= Mathf.Min(W - 1, cx + h); x++) { var c = px[y * W + x]; s += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b; n++; }
            return n > 0 ? (float)(s / n) : -1f;
        }
    }
}

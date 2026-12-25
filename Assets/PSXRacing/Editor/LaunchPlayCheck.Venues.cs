using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SAME START ON EVERY KIND OF ROAD HE DRIVES (owner 12-25, on PC142: "I'm unable to rev, burnout, or pre-launch car at starts of
    /// races"). One editor, one race after another, each started the way the game starts it: the career's own page (LifeHomeScreen.StartRace,
    /// a career on a scratch save) and the arcade's (the START RACE button of the course's card), its loading screen, its overview, its field.
    /// Then the gas, a burnout and full gas at GO on a virtual keyboard through the game's own input.
    ///   PSX_LAUNCH_VENUES=id,id,...   PSX_LAUNCH_WAYS=career,quick (both, if not given)
    ///   for a city venue as RaceStartCheck: PSX_PROFILE=PC PSX_TILECACHE=1 PSX_TILECACHE_DIR=a bake's folder  PSX_RACESTART_HEIGHTS=its heights
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.LaunchPlayCheck.Run   (no -quit)
    /// -> PSXRacing_launch_play_check.txt, one line a race: ok or FAIL. Where the grid has no room for a jump (most deck runs:
    /// LaunchGrid.Even) the career's race is run once more with the row OFF, the same field: he must leave as he does there.
    /// Whether the pedals live is left to the game: the LAB row's default and LaunchGrid.LiveStart. Only the one thing a tool's run cannot
    /// be, a run that is no batch run, is taken out (<see cref="LaunchVenueRunner.AsInTheGame"/>). Do not set PSX_LAUNCHREVS.
    /// </summary>
    public static partial class LaunchPlayCheck
    {
        internal static string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
        internal static readonly List<string> venues = new List<string>(), ways = new List<string>();
        static EditorBuildSettingsScene[] scenesWere;
        internal static string ReportFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_launch_play_check.txt");
        const string Save = "launchvenues", MyCar = "mazda_rx_7_type_r__fd__j___91";   // a rear drive

        static void Split(string s, List<string> into) { into.Clear(); foreach (var v in s.Split(',', ';')) if (v.Trim().Length > 0) into.Add(v.Trim()); }

        static void RunVenues()
        {
            Split(Env("PSX_LAUNCH_WAYS"), ways); if (ways.Count == 0) { ways.Add("career"); ways.Add("quick"); }
            LaunchGrid.ForTools = null; RaceFlow.ForTools = null;
            Line("A RACE OF EACH KIND, started as the game starts it: " + string.Join(", ", venues) + " (" + string.Join(" and ", ways) + ")");
            bool noCard = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

            // the scenes these races stand in, on the list for the time of this run
            scenesWere = EditorBuildSettings.scenes;
            var all = new List<EditorBuildSettingsScene>(scenesWere); bool city = false;
            foreach (var id in venues)
            {
                if (!TrackCatalog.TryIndexOf(id, out int v)) continue;
                city |= TrackCatalog.At(v).city;
                string path = "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(v) + ".unity";
                if (File.Exists(path) && !all.Exists(s => s.path == path && s.enabled)) { all.RemoveAll(s => s.path == path); all.Add(new EditorBuildSettingsScene(path, true)); }
            }
            EditorBuildSettings.scenes = all.ToArray();
            if (city) CityTiles();
            if (noCard)
            {   // (RaceStartCheck's lessons: no forest without a card, and no stack trace for every complaint about it)
                CityMeshTrees.Enabled = false;
                foreach (LogType t in Enum.GetValues(typeof(LogType))) if (t != LogType.Exception) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            }

            LifeSimManager.UseScratchSave(Save);
            LifeSimManager.StartNewGame("Launch Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State; var spec = CarCatalog.Get(MyCar);
            LifeRules.SeedFallbackCar(S);
            if (S.ActiveCar != null && spec != null) { S.ActiveCar.specId = spec.id; S.ActiveCar.displayName = spec.name; S.ActiveCar.catalogPrice = spec.price; }
            LifeSimManager.Save();
            RaceHandoff.ClearAll();

            EditorSceneManager.OpenScene(all[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnVenues;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>The bake is another build's: taken as this one's for the time it takes to open it, the heights file the same way.</summary>
        static void CityTiles()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = true;
            string dir = Env("PSX_TILECACHE_DIR"), own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            var m = dir.Length > 0 ? CityTileCache.Manifest.Load(dir) : null;
            if (m != null)
            {
                CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset();
                bool on = CityTileCache.On; Line((on ? "  tiles: " : "  NO TILES: ") + CityTileCache.Why);
            }
            else Line("  no baked tiles (PSX_TILECACHE_DIR): the city is built here, slowly");
            string heights = Env("PSX_RACESTART_HEIGHTS"); if (heights.Length == 0) heights = own;
            CityTileCache.EditorFingerprint = () => heights;
        }

        static void OnVenues(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnVenues;
            var go = new GameObject("LaunchVenueRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<LaunchVenueRunner>();
        }

        /// <summary>After every race: what is known so far, should the next one take the editor with it.</summary>
        internal static void SoFar(int races) => File.WriteAllText(ReportFile, "NOT FINISHED, " + races + " races so far\n" + log);

        internal static void FinishVenues()
        {
            LaunchGrid.ForTools = null; RaceFlow.ForTools = null;
            ArcadeMode.Simulate(false);
            RaceHandoff.ClearAll();
            EditorBuildSettings.scenes = scenesWere;
            Line(fails == 0 ? "ALL HOLD" : fails + " FAIL");
            File.WriteAllText(ReportFile, log.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }

    [DefaultExecutionOrder(-32000)]
    public class LaunchVenueRunner : MonoBehaviour
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        /// <summary>The most a race may take from the button to the grid (a city course without a card: minutes), and the usual start: the
        /// first 10 cm and 60 ft at full gas. On The Gap the RX-7 needs 0.1-0.3 s and about 3 s.</summary>
        const float LoadLimit = 480f, AwayLimit = 1f, SixtyLimit = 5f, CreepLimit = 0.05f;

        Keyboard kb;
        bool noCard;
        readonly List<string> said = new List<string>();   // this race's own lines of the log
        bool rowOff;                                       // this race is the old start's, to compare
        int seed;
        CarController me; float touchedAt = -1f, touchedHard, goAt = -1f; string touchedWhat = "";
        /// <summary>How far the player was after GO, tick by tick, and the air to the car ahead.</summary>
        sealed class Curve { public readonly List<float> d = new List<float>(); public float air0 = -1f, airLeast = 99f, touch = -1f, hard; public string what = ""; }
        int thrown; readonly List<string> thrownList = new List<string>();
        Action govern;

        void Keys(params Key[] k) { if (kb != null) InputSystem.QueueStateEvent(kb, new KeyboardState(k)); }

        /// <summary>Both gates ask "On, and not a tool's batch run". On is what the row (its default, or whatever a load writes) says, and
        /// that alone is passed on.</summary>
        void AsInTheGame() { LaunchGrid.ForTools = LaunchGrid.On && !rowOff; RaceFlow.ForTools = RaceFlow.On; }

        void Update() => AsInTheGame();

        void OnEnable()
        {
            noCard = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            Application.logMessageReceived += Heard;
            CollisionResponder.HitReported += Hit;
            if (noCard) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
            var g = typeof(SunShadows).GetMethod("Govern", BindingFlags.NonPublic | BindingFlags.Static);
            if (g != null) govern = (Action)Delegate.CreateDelegate(typeof(Action), g, false);
        }
        void Hit(CollisionResponder who, float speed, bool hard, string what)
        {
            if (goAt < 0f || me == null || touchedAt >= 0f || speed < 0.3f || who.GetComponentInParent<CarController>() != me) return;
            touchedAt = Time.time - goAt; touchedHard = speed; touchedWhat = $"{what}, {speed:0.0} m/s";
        }
        void OnDisable() { CollisionResponder.HitReported -= Hit; Application.logMessageReceived -= Heard; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }

        void Heard(string what, string stack, LogType type)
        {
            if (what.StartsWith("[LaunchGrid]") || what.StartsWith("[LaunchRows]") || what.StartsWith("[RaceFlow]") && (what.Contains("TIMEOUT") || what.Contains(" in ")) ||
                what.StartsWith("[SceneGate]") || what.StartsWith("[TrackCatalog]")) said.Add(what);
            if (type == LogType.Exception && thrown++ < 5) thrownList.Add(what + " " + (stack ?? "").Split('\n')[0]);
        }

        /// <summary>Without a card nobody calls the shadows' governor (no camera draws), and the engine itself falls over on particles: the
        /// sprays are off and every system is kept empty. The tires' smoke is a mesh of the game's own and may stay.</summary>
        void LateUpdate()
        {
            if (!noCard) return;
            govern?.Invoke();
            if (Time.frameCount % 10 != 0) return;
            foreach (var s in FindObjectsByType<TireSpray>()) if (s != null) s.enabled = false;
            foreach (var p in FindObjectsByType<ParticleSystem>())
            {
                if (p == null) continue;
                p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (p.TryGetComponent<ParticleSystemRenderer>(out var r)) r.enabled = false;
            }
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            for (int i = 0; i < 20; i++) yield return null;
            kb = InputSystem.AddDevice<Keyboard>("LaunchKeys");
            var row = LabSwitches.Find("launchrevs");
            bool held = LaunchPlayCheck.Env("PSX_LAUNCHREVS").Length > 0;
            LaunchPlayCheck.Check(row != null && !held && row.Default && LaunchGrid.On && LabSwitches.Live(row), "the LAB row stands at its own default, and that is ON",
                row == null ? "no row" : $"default {row.Default}, live {LaunchGrid.On}, held by a variable {held}");
            LaunchPlayCheck.Check(RaceFlow.On, "the race's opening is the game's: loading screen, overview, then the grid");
            if (noCard) LaunchPlayCheck.Line("  no graphics card: nothing is drawn, no trees in the city, no spray; the hint is read from the HUD's own text");
            int races = 0;
            foreach (var id in LaunchPlayCheck.venues)
                foreach (var way in LaunchPlayCheck.ways)
                {
                    seed = 4 + races; oldWay = null;
                    if (way == "career" && TrackCatalog.TryIndexOf(id, out int v) && LaunchRows.OldRows(TrackCatalog.At(v)))
                    { rowOff = true; yield return One(id, way); rowOff = false; }
                    yield return One(id, way);
                    LaunchPlayCheck.SoFar(++races);
                }
            foreach (var t in thrownList) LaunchPlayCheck.Line("  thrown: " + t);
            if (thrown > thrownList.Count) LaunchPlayCheck.Line("  thrown: " + thrown + " in all");
            if (kb != null) InputSystem.RemoveDevice(kb);
            LaunchPlayCheck.FinishVenues();
        }

        static void Say(string kind, string what, string numbers) => LaunchPlayCheck.Line("  " + kind.PadRight(9) + " " + what + ": " + numbers);
        void Bad(string what, string why)
        {
            LaunchPlayCheck.fails++;
            Say("FAIL", what, why);
            foreach (var s in said) LaunchPlayCheck.Line("              " + s);
        }

        Curve oldWay;   // the same race with the row OFF, if it was run

        /// <summary>One race from its page to 60 ft.</summary>
        IEnumerator One(string id, string way)
        {
            string what = id + ", " + way + " race" + (rowOff ? ", row OFF" : "");
            said.Clear();
            if (!TrackCatalog.TryIndexOf(id, out int venue)) { Bad(what, "there is no such venue"); yield break; }
            var def = TrackCatalog.At(venue);
            if (!TrackCatalog.Offered(venue)) { Bad(what, "this build does not offer it"); yield break; }
            if (!TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(venue))) { Bad(what, "its scene is not here: Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(venue) + ".unity"); yield break; }
            if (noCard && def.city) { var nd = GetComponent<LaunchPlayCheckRunner.NoDraw>(); if (nd != null) Destroy(nd); }
            else if (noCard && GetComponent<LaunchPlayCheckRunner.NoDraw>() == null) gameObject.AddComponent<LaunchPlayCheckRunner.NoDraw>();

            // ---- the page it is started from ----
            Keys();
            RaceHandoff.ClearAll();
            bool quick = way == "quick";
            if (quick) { ArcadeFrontEnd.PendingPage = "course:" + id + ":race"; ArcadeMode.Enter(); }
            else { ArcadeMode.Simulate(false); SceneManager.LoadScene(0); }
            for (int i = 0; i < 40; i++) yield return null;
            AsInTheGame();
            UnityEngine.Random.InitState(seed);   // (the same field for the race with the row OFF)
            string no = quick ? Arcade(venue) : Career(venue);
            if (no != null) { Bad(what, no); yield break; }

            // ---- its loading screen and overview, until the grid is his ----
            float asked = Time.realtimeSinceStartup; RaceManager rm = null; bool covered = false;
            while (true)
            {
                yield return null;
                if (Time.realtimeSinceStartup - asked > LoadLimit) { Bad(what, $"no grid after {LoadLimit:0} s (race there: {(rm != null ? "yes" : "no")})"); yield return Leave(); yield break; }
                rm = RaceManager.Instance;
                if (rm == null || rm.playerCar == null) continue;
                covered |= RaceFlow.Covering;
                if (LaunchGrid.Staging || rm.State != RaceManager.RaceState.Countdown) break;
                if (rowOff && !RaceFlow.Covering && RaceFlow.Active != null && RaceFlow.Active.Now == RaceFlow.Phase.Done) break;
            }
            float waited = Time.realtimeSinceStartup - asked;
            var car = rm.playerCar; var hud = FindAnyObjectByType<RaceHUD>();
            var field = new List<CarController>(); foreach (var c in rm.allCars) if (c != null && c.isActiveAndEnabled) field.Add(c);
            var why = new List<string>();
            if (!LaunchGrid.Staging && !rowOff)
            {
                bool live = LaunchGrid.LiveStart(TrackCatalog.At(RaceHandoff.TrackIndex), rm.RollingStart);
                Bad(what, $"THE PEDALS ARE DEAD UNTIL GO ({field.Count} cars, grid after {waited:0} s; the row {(LaunchGrid.On ? "ON" : "OFF")}, this kind of start {(live ? "is live, so somebody stands too close" : "is not live")}, rolling {rm.RollingStart})");
                yield return Leave(); yield break;
            }
            if (!covered) why.Add("no loading screen: not the game's opening");

            // ---- before GO: idle, gas alone, off, gas and brake (a front drive: gas and handbrake), then full gas until he is away ----
            var from = new Dictionary<CarController, Vector3>(); var face = new Dictionary<CarController, Vector3>();
            var grid = new List<(Vector3, Vector3)>();
            foreach (var c in field) { from[c] = c.transform.position; face[c] = c.transform.forward; grid.Add((c.transform.position, c.transform.forward)); }
            LaunchRows.Room(grid, out float room);
            bool even = LaunchGrid.Even;
            if (!rowOff && even != LaunchRows.OldRows(def)) why.Add(even ? "HIS REVS WIN NOTHING HERE: somebody stands too close" : "a jump on a grid without the room");
            if (even && LaunchGrid.Mark(out _, out _)) why.Add("a green mark that wins nothing");
            var ahead = Ahead(car, field);
            bool front = car.frontDriveShare > 0.999f, burns = car.frontDriveShare < 0.001f || front;
            float t0 = Time.time, rev0 = 0f, revMax = 0f, revOff = 1e9f, slip = 0f, heat = 0f, moved = 0f; int hint = 0; bool reverse = false; string mover = "-", hintText = "";
            while (rm != null && rm.State == RaceManager.RaceState.Countdown && Time.time - t0 < 30f)
            {
                float t = Time.time - t0;
                if (rowOff) Keys(Key.W);   // (dead until GO: he may lean on the gas)
                else if (t < 0.5f) { Keys(); rev0 = car.currentRPM; }
                else if (t < 1.7f) { Keys(Key.W); revMax = Mathf.Max(revMax, car.currentRPM); }
                else if (t < 2.4f) { Keys(); revOff = car.currentRPM; }
                else if (t < 4.6f && burns) { if (front) Keys(Key.W, Key.Space); else Keys(Key.W, Key.S); slip = Mathf.Max(slip, car.GridSlip); heat = Mathf.Max(heat, car.TireHeat); }
                else Keys(Key.W);
                if (LaunchGrid.Staging && Shown(hud, LaunchGrid.Banner)) { hint++; hintText = hud.centerText.text; }
                foreach (var c in field)
                {
                    float d = Mathf.Abs(Vector3.Dot(c.transform.position - from[c], face[c]));   // along the road: the springs may work
                    if (d > moved) { moved = d; mover = c == car ? "the player" : c.name; }
                }
                reverse |= car.currentGear < 1;
                yield return null;
            }
            float go = Time.time, rpmGo = car.currentRPM, away = -1f, sixty = -1f; bool went = rm != null && rm.State == RaceManager.RaceState.Racing;
            int left = 0; var curve = new Curve { air0 = Air(car, ahead) };
            me = car; goAt = go; touchedAt = -1f; touchedWhat = "";
            while (went && Time.time - go < (even || rowOff ? 4f : 7f))
            {
                Keys(Key.W);
                yield return new WaitForFixedUpdate();
                float d = Vector3.Distance(from[car], car.transform.position), t = Time.time - go;
                if (away < 0f && d > 0.1f) away = t;
                if (sixty < 0f && d > LaunchModel.SixtyFeet) sixty = t;
                left = 0; foreach (var c in field) if (Vector3.Distance(from[c], c.transform.position) > 1f) left++;
                curve.d.Add(d);
                if (touchedAt < 0f) curve.airLeast = Mathf.Min(curve.airLeast, Air(car, ahead));
                if (sixty >= 0f && left == field.Count && !even && !rowOff) break;
            }
            curve.touch = touchedAt; curve.hard = touchedHard; curve.what = touchedWhat; goAt = -1f;
            Keys();
            if (rowOff)
            {
                oldWay = curve;
                LaunchPlayCheck.Line($"            {what}, to compare: 10 cm after {away:0.00} s, {Told(curve)}  [{(car.activeSpec != null ? car.activeSpec.name : car.name)} behind {(ahead != null && ahead.activeSpec != null ? ahead.activeSpec.name : "nobody")}]");
                if (!went) { LaunchPlayCheck.fails++; LaunchPlayCheck.Line("  FAIL      the race with the row OFF never went live"); }
                yield return Leave(); yield break;
            }

            // ---- one line ----
            if (hint < 30) why.Add("THE HINT IS NOT ON THE SCREEN");
            if (!(revMax > 0.5f * car.redlineRPM && revMax > rev0 + 1000f)) why.Add("THE GAS DOES NOT REV THE ENGINE");
            else if (revOff > revMax - 500f) why.Add("the revs do not fall when the gas is lifted");
            if (moved >= CreepLimit) why.Add("SOMEBODY LEFT HIS MARK");
            if (reverse) why.Add("the brake found reverse");
            if (burns && !(slip > 5f && heat > 0.2f)) why.Add("THE WHEELS DO NOT SPIN");
            if (!went) why.Add("THE RACE NEVER WENT LIVE");
            else
            {
                if (away < 0f || away > AwayLimit || !even && (sixty < 0f || sixty > SixtyLimit)) why.Add($"HE DOES NOT GET AWAY (10 cm within {AwayLimit:0.0} s, 60 ft within {SixtyLimit:0.0} s)");
                if (left < field.Count) why.Add((field.Count - left) + " cars still stand on their marks");
                if (car.Grid != CarController.GridPhase.Off && (even || Time.time - go > 5f)) why.Add("the start never hands the car back");
                if (even && (hintText.Contains("BEST") || hintText.Contains("GREEN"))) why.Add("THE HINT PROMISES A BETTER START");
            }
            string likeOld = "";
            if (even)
            {
                likeOld = "; everybody leaves alike: " + Told(curve);
                if (oldWay != null)
                {   // until somebody is touched, or 60 ft: from there on the warm tires count
                    float apart = 0f; int n = Mathf.Min(curve.d.Count, oldWay.d.Count), until = 0;
                    for (; until < n; until++)
                    {
                        float at = until * Time.fixedDeltaTime;
                        if (curve.touch >= 0f && at > curve.touch || oldWay.touch >= 0f && at > oldWay.touch || oldWay.d[until] > LaunchModel.SixtyFeet) break;
                        apart = Mathf.Max(apart, curve.d[until] - oldWay.d[until]);
                    }
                    likeOld += $"; ahead of the row OFF by {apart:0.00} m at most in {until * Time.fixedDeltaTime:0.0} s";
                    if (apart > 0.35f) why.Add("HE GAINS IN THE JUMP");
                    if (curve.touch >= 0f && (oldWay.touch < 0f || curve.touch < oldWay.touch - 0.15f)) why.Add("HE TOUCHES THE CAR AHEAD SOONER THAN WITH THE ROW OFF");
                    if (curve.touch >= 0f && oldWay.touch >= 0f && curve.hard > oldWay.hard + 0.3f) why.Add("HE TOUCHES THE CAR AHEAD HARDER THAN WITH THE ROW OFF");
                }
            }
            string numbers = $"hint {hint} frames (\"{hintText.Split('\n')[0]}\" and {Mathf.Max(0, hintText.Split('\n').Length - 1)} lines); gas {rev0:0} -> {revMax:0} rpm, lifted {revOff:0}; " +
                             (burns ? $"gas + {(front ? "handbrake" : "brake")}: wheels {slip:0.0} m/s on the spot, heat {heat:0.00}; " : "all wheel drive: no burnout; ") +
                             $"most anybody crept {moved * 100f:0.0} cm ({mover}); GO at {rpmGo:0} rpm: 10 cm after {away:0.00} s, 60 ft after {sixty:0.00} s; {left} of {field.Count} away{likeOld}" +
                             $"  [{(car.activeSpec != null ? car.activeSpec.name : car.name)}; next car in a lane {room:0.0} m; grid {waited:0} s after the button]";
            if (why.Count == 0) Say("ok", what, numbers); else Bad(what, string.Join(", ", why) + "  <-  " + numbers);
            yield return Leave();
        }

        static string Told(Curve c) => $"{At(c, 1f):0.0} m after 1 s, {At(c, 2f):0.0} after 2, {At(c, 3f):0.0} after 3; air to the car ahead {(c.air0 > 90f ? "none ahead" : $"{c.air0:0.0} m before GO, {c.airLeast:0.0} at the least")}, {(c.touch < 0f ? "touched nothing" : $"touched after {c.touch:0.0} s ({c.what})")}";
        static float At(Curve c, float t) { int i = Mathf.RoundToInt(t / Time.fixedDeltaTime) - 1; return i >= 0 && i < c.d.Count ? c.d[i] : -1f; }

        /// <summary>The next car in his own lane, or nobody.</summary>
        static CarController Ahead(CarController car, List<CarController> field)
        {
            CarController best = null; float near = 99f; Vector3 f = car.transform.forward;
            foreach (var c in field)
            {
                if (c == car) continue;
                Vector3 o = c.transform.position - car.transform.position; float ahead = Vector3.Dot(o, f);
                if (ahead > 1f && ahead < near && Mathf.Abs(Vector3.Dot(o, Vector3.Cross(Vector3.up, f))) < 1.6f) { near = ahead; best = c; }
            }
            return best;
        }
        /// <summary>From his nose to the tail of the car ahead, by their boxes; 99 with nobody there.</summary>
        static float Air(CarController car, CarController ahead)
        {
            if (ahead == null) return 99f;
            Vector3 f = car.transform.forward;
            float End(CarController c, float way) { var b = c.GetComponent<BoxCollider>(); return Vector3.Dot(c.transform.TransformPoint(b != null ? b.center + new Vector3(0f, 0f, way * 0.5f * b.size.z) : new Vector3(0f, 0f, way * 2.3f)), f); }
            return End(ahead, -1f) - End(car, 1f);
        }

        static bool Shown(RaceHUD hud, string words)
        {
            var t = hud != null ? hud.centerText : null;
            return t != null && words != null && t.text == words && t.isActiveAndEnabled && t.color.a > 0.5f && t.canvas != null && t.canvas.isActiveAndEnabled && t.canvas.rootCanvas.isActiveAndEnabled;
        }

        IEnumerator Leave()
        {
            Keys();
            ArcadeMode.Simulate(false);
            RaceHandoff.ClearAll();
            SceneManager.LoadScene(0);
            for (int i = 0; i < 30; i++) yield return null;
        }

        /// <summary>The career's page: GO on the race page is StartRace with the hour and the traffic the page shows (-1: the block's own).</summary>
        static string Career(int venue)
        {
            var home = FindAnyObjectByType<LifeHomeScreen>(); var start = typeof(LifeHomeScreen).GetMethod("StartRace", Hidden);
            if (home == null || start == null) return "the career's page is not there";
            var S = LifeSimManager.State;
            S.trackIndex = venue;
            start.Invoke(home, new object[] { false, null, -1, -1 });
            return RaceHandoff.FromLifeSim && RaceHandoff.TrackIndex == venue ? null : "the career's page did not start it: " + (LifeRules.DriveRefusal(S, S.ActiveCar) ?? "no reason given");
        }

        /// <summary>The arcade's card of the course, and its own START RACE button.</summary>
        static string Arcade(int venue)
        {
            var page = FindAnyObjectByType<ArcadeFrontEnd>();
            if (page == null) return "the arcade's page is not there";
            foreach (var b in page.GetComponentsInChildren<Button>())
                if (b.name == "Btn_start" && b.interactable)
                {
                    b.onClick.Invoke();
                    return RaceHandoff.TrackIndex == venue ? null : "the arcade started " + TrackCatalog.At(RaceHandoff.TrackIndex).id + " instead";
                }
            return "the course's card has no START RACE button";
        }
    }
}

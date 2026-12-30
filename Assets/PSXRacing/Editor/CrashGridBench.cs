using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;
using Debug = UnityEngine.Debug;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FROM THE BLOW TO THE BENT CAR ON THE SCREEN (coordinator, 12-29: under 0.2 s, 0.3 at most), in the running game with a full grid.
    /// A race as the menu starts it, loading screen and all: how long the screen waits for the cars' shells (CrashWarm.Hold, one line in the
    /// log), then the player's car takes four blows, the old shape and the new one in turns, at 60 frames a second, first as the machine is, then
    /// with a busy thread on every processor. The time is the one the picture shows: asked by the hit, put on the car.
    /// PSX_CG_KEY the player's shell (fixed_roof_99), PSX_CG_RIVALS the rivals' shells, PSX_CB_OUT the report's folder.
    ///   -executeMethod PSXRacing.EditorTools.CrashGrid.Run
    /// </summary>
    public static class CrashGrid
    {
        internal static string Env(string n, string d) { var s = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(s) ? d : s; }
        internal static double pressed;
        public static void Run()
        {
            if (!TrackCatalog.TryIndexOf(Env("PSX_CG_VENUE", "EmeraldIsle"), out int v)) v = TrackCatalog.CheckVenue;
            LifeSimManager.UseScratchSave("crashgrid");
            var built = EditorBuildSettings.scenes; int si = TrackCatalog.SceneIndex(v);
            EditorSceneManager.OpenScene(si >= 0 && si < built.Length ? built[si].path : TrackCatalog.ScenePathOf(TrackCatalog.At(v).id));      // (a stage a box has baked but does not list)
            RaceHandoff.ClearAll(); RaceHandoff.ClearResult(); RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = v; RaceHandoff.CalendarDay = 0; RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            // (a full grid is eight cars: seven rivals on four shells)
            var ids = new List<string>();
            foreach (var k in Env("PSX_CG_RIVALS", "sedan_98,gtr_97,sedan_98,coupe_88,gtr_97,sedan_98,hatch_76").Split(','))
            {
                var r = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == k);
                if (r != null) ids.Add(r.id);
            }
            RaceHandoff.OpponentSpecIds = string.Join(";", ids);
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == Env("PSX_CG_KEY", "fixed_roof_99"));
            if (spec != null) RaceHandoff.CarSpecId = spec.id;
            CrashShape.On = true;
            RaceFlow.ForTools = true;      // (the loading screen, as in the game: a batch run would go without)
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            pressed = EditorApplication.timeSinceStartup;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CrashGridRunner").AddComponent<CrashGridRunner>();
        }
    }

    public class CrashGridRunner : MonoBehaviour
    {
        readonly StringBuilder rep = new StringBuilder(); string dir; int fails; readonly List<string> heard = new List<string>();
        void Say(string s) { rep.AppendLine(s); Debug.Log("[CrashGrid] " + s); File.WriteAllText(Path.Combine(dir, "PSXRacing_crashbench_grid.txt"), rep.ToString()); }
        void Check(bool ok, string s) { if (!ok) fails++; Say((ok ? "  ok   " : "  FAIL ") + s); }

        void Awake() => Application.logMessageReceived += Hear;
        void OnDestroy() => Application.logMessageReceived -= Hear;
        void Hear(string s, string stack, LogType t) { if (s.StartsWith("[CrashWarm]") || s.StartsWith("[CrashFast]") || s.StartsWith("[CrashWorker]") || t == LogType.Exception) heard.Add(s); }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            dir = CrashGrid.Env("PSX_CB_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "crashgrid")); Directory.CreateDirectory(dir);
            yield return CrashBench.Flat(Body(), e => { fails++; Say("THREW: " + e); });
            Say(fails == 0 ? "CRASH ON THE GRID: ALL HOLD." : fails + " FAILURE(S).");
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        IEnumerator Body()
        {
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            var sw = Stopwatch.StartNew(); double longest = 0, at = 0;
            RaceManager.HoldCountdown = () => true;
            // ---- the loading screen, as it is
            var flow = FindFirstObjectByType<RaceFlow>();
            Say($"loading screen there: {flow != null}; compiled loops: {CrashFast.Compiled}");
            string Line() => heard.FirstOrDefault(s => s.Contains("the grid:"));
            while (Line() == null && sw.Elapsed.TotalSeconds < 240) { yield return null; double d = Time.unscaledDeltaTime; if (d > longest) { longest = d; at = sw.Elapsed.TotalSeconds; } }
            Say($"the screen could lift {sw.Elapsed.TotalSeconds:0.0} s after the scene was up (longest frame before it {longest * 1000:0} ms at {at:0.0} s)");
            foreach (var h in heard) Say("  log: " + h);
            var cars = FindObjectsByType<CarBody>(FindObjectsSortMode.None);
            Say($"cars on the road: {cars.Length}, shells: {string.Join(", ", cars.Where(c => c.Def != null).Select(c => c.Def.key).GroupBy(k => k).Select(g => g.Count() > 1 ? g.Key + " x" + g.Count() : g.Key))}");
            Check(Line() != null, "the grid's line is in the log");
            if (CrashGrid.Env("PSX_CG_BLOWS", "1") == "0") yield break;      // (only the start)
            for (int i = 0; i < 180; i++) yield return null;
            var rm = RaceManager.Instance; if (rm == null || rm.playerCar == null) { fails++; Say("FAIL no player car"); yield break; }
            var body = rm.playerCar.GetComponent<CarBody>(); var def = body.Def; var mf = body.bodyFilter; var box = rm.playerCar.GetComponent<BoxCollider>();
            // (the software renderer takes 100 ms a frame here, the game's card 10: without a picture the frames come 60 a second, as they do there)
            // ...and the other cars, the physics and the race stand still: what is measured is the way of a shape from the blow to the car, at the frames given
            foreach (var c in Camera.allCameras) c.enabled = false;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            float went = Time.timeScale; Time.timeScale = 0f;
            foreach (var c in cars) if (c != null && c != body) c.gameObject.SetActive(false);
            foreach (var b in rm.GetComponentsInChildren<MonoBehaviour>()) if (b != null) b.enabled = false;
            foreach (var b in FindObjectsByType<PauseMenu>(FindObjectsSortMode.None)) b.enabled = false;
            for (int i = 0; i < 30; i++) yield return null;
            { float t0 = Time.realtimeSinceStartup; for (int i = 0; i < 60; i++) yield return null; Say($"without a picture: {60f / (Time.realtimeSinceStartup - t0):0} frames a second"); }
            // ---- the blows
            CrashCost.Cpu = OwnTime.Start();
            Vector3 h2 = box.size * 0.5f; float low = -0.15f * h2.y;
            Dent D(Vector3 p, Vector3 d, float a, float b, float depth) => new Dent { p = p, d = d.normalized, a = a, b = b, depth = depth, seed = 1.7f };
            float R(float mph) => DentRules.Depth(DamageModel.ZRear, mph * 0.44704f, false, false); float N(float mph) => DentRules.Depth(DamageModel.ZFront, mph * 0.44704f, false, false);
            var blows = new (string, Dent)[]
            {
                ("a car into the tail's right corner, 20 mph", D(new Vector3(0.6f * h2.x, low, -h2.z), new Vector3(-0.05f, 0f, 1f), 0.5f, 0.45f, R(20))),
                ("a car into the tail's right corner, 45 mph", D(new Vector3(0.6f * h2.x, low, -h2.z), new Vector3(-0.05f, 0f, 1f), 0.5f, 0.45f, R(45))),
                ("the nose into a wall, 35 mph", D(new Vector3(0f, low, h2.z), Vector3.back, 0.95f, 0.46f, N(35))),
                ("the nose's left corner, 45 mph", D(new Vector3(-0.7f * h2.x, low, h2.z), new Vector3(0.05f, 0f, -1f), 0.36f, 0.5f, N(45))),
            };
            Matrix4x4 M() => CrashShape.ToBox(rm.playerCar.transform, box.center, body.bodyRenderer.transform.localToWorldMatrix);
            var all = new Dictionary<string, List<double>>();
            bool taut = CrashWork.TautOn, tear = CrashShape.Tear;
            List<double> of(string k) { if (!all.TryGetValue(k, out var l)) all[k] = l = new List<double>(); return l; }
            for (int load = CrashGrid.Env("PSX_CG_FREE", "1") == "0" ? 1 : 0; load < 2; load++)
            {
                bool stop = false, on = false; var busy = new List<Thread>();
                if (load == 1) for (int i = 0; i < System.Environment.ProcessorCount; i++) { var t = new Thread(() => { double x = 1; while (!Volatile.Read(ref stop)) { if (Volatile.Read(ref on)) x = System.Math.Sqrt(x + 1.0); else Thread.Sleep(2); } }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Normal }; t.Start(); busy.Add(t); }
                for (int round = 0; round < (load == 0 ? 7 : 4); round++)
                    for (int which = 0; which < 2; which++)
                    {
                        // (in turns, and who begins changes: old, new, new, old)
                        bool fresh = (which == 1) ^ (round % 2 == 1);
                        CrashWork.TautOn = CrashShape.Tear = fresh; CrashBody.Recut(); CrashBody.Apply(mf, M(), null, true, false, def);
                        float till = Time.realtimeSinceStartup + 90f; CrashBody.Warm(def);
                        // (a scratch first: then the shell of this look is certainly there)
                        CrashBody.Apply(mf, M(), new List<Dent> { D(new Vector3(h2.x, 0f, 0f), Vector3.left, 0.1f, 0.1f, 0.02f) }, true, false, def); yield return null;
                        while (!CrashBody.Ready(mf) && Time.realtimeSinceStartup < till) yield return null;
                        if (!CrashBody.Ready(mf)) Say("    (the other cut was not ready in 90 s: the next blow counts its making)");
                        CrashBody.Apply(mf, M(), null, true, false, def);
                        for (int i = 0; i < 12; i++) yield return null;
                        // (the other look's shell is made while the processors are free, as in the game behind the loading screen: only the blows meet the load)
                        Volatile.Write(ref on, true); for (int i = 0; i < 20; i++) yield return null;
                        foreach (var (word, dent) in load == 0 ? blows : blows.Concat(blows))
                        {
                            CrashCost.Reset(); long tick = System.Diagnostics.Stopwatch.GetTimestamp(); double t0 = Time.realtimeSinceStartupAsDouble; int f0 = Time.frameCount;
                            CrashBody.Apply(mf, M(), new List<Dent> { dent }, true, false, def);
                            while (CrashCost.Shown.Count == 0 && Time.realtimeSinceStartupAsDouble - t0 < 12.0) yield return null;
                            double ms = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0; int frames = Time.frameCount - f0; string k = $"{load}{(fresh ? 1 : 0)}{word}";
                            if (round > 0) { of(k).Add(ms); of(k + "w").Add(CrashBody.LastJobMs); of(k + "f").Add(Time.frameCount - f0); }      // (the first round only warms up)
                            for (int i = 0; i < 6; i++) yield return null;
                            if (round > 0) { of(k + "m").Add(CrashCost.Total); of(k + "o").Add(CrashCost.WorstCpu); }
                            CrashBody.Apply(mf, M(), null, true, false, def);
                            for (int i = 0; i < 8; i++) yield return null;
                            if (load == 1) Say($"      round {round} {(fresh ? "new" : "old")} {word}: {ms:0} ms: taken up after {(CrashCost.Began - tick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0}, bent after {(CrashCost.Bent - tick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0}, {frames} frames");
                        }
                        Volatile.Write(ref on, false);
                    }
                stop = true; foreach (var t in busy) t.Join();
                string Mid(string k) { var l = of(k); l.Sort(); return l.Count == 0 ? "-" : $"{l[l.Count / 2]:0}"; }
                string Mid2(string k) { var l = of(k); l.Sort(); return l.Count == 0 ? "-" : $"{l[l.Count / 2]:0.00}"; }
                double Least(string k) { var l = of(k); return l.Count == 0 ? 9999 : l.Min(); }
                double Most(string k) { var l = of(k); return l.Count == 0 ? 9999 : l.Max(); }
                Say(load == 0 ? "THE MACHINE AS IT IS (medians of 6, in turns):" : $"A BUSY THREAD ON EVERY PROCESSOR ({System.Environment.ProcessorCount}; medians of 6, in turns):");
                foreach (var (word, _) in blows)
                {
                    string o = load + "0" + word, n = load + "1" + word;
                    Say($"    {word}: from the blow to the shape on the car, old {Mid(o)} ms (least {Least(o):0}, most {Most(o):0}, {Mid(o + "f")} frames, the work {Mid(o + "w")}, least {Least(o + "w"):0}), new {Mid(n)} ms (least {Least(n):0}, most {Most(n):0}, {Mid(n + "f")} frames, the work {Mid(n + "w")}, least {Least(n + "w"):0}); " +
                        $"main thread per hit old {Mid2(o + "m")}, new {Mid2(n + "m")} ms, own time in its worst frame old {Mid2(o + "o")}, new {Mid2(n + "o")}");
                    var nl = of(n); Check(nl.Count > 0 && nl[nl.Count / 2] < (load == 0 ? 300 : 1000), $"{word}: {(load == 0 ? "under 0.3 s" : "on a full machine under a second")}, median {Mid(n)} ms");
                }
            }
            for (int which = 0; which < 2; which++)
            {
                var l = new List<double>(); foreach (var (word, _) in blows) l.AddRange(of("1" + which + word)); l.Sort();
                Say($"FULL MACHINE, {(which == 0 ? "old" : "new")} look, all {l.Count} hits: the longest {l[l.Count - 1]:0} ms, then {string.Join(", ", l.AsEnumerable().Reverse().Skip(1).Take(4).Select(x => x.ToString("0")))}; over 1 s: {l.Count(x => x > 1000)}");
                if (which == 1) Check(l[l.Count - 1] < 2000, "on a full machine no hit of the new look takes 2 s");
            }
            CrashWork.TautOn = taut; CrashShape.Tear = tear; CrashBody.Recut(); Time.timeScale = went;
            foreach (var h in heard.Where(x => !x.Contains("the grid:")).Distinct().Take(8)) Say("  log: " + h);
        }
    }
}

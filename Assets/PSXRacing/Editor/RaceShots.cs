using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.People;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A RACE AND ITS REPLAY WITH THE PEOPLE IN IT (owner, 2026-12-31, slides 21 to 23), played by itself in the editor: the starter's signal from the
    /// chase view and from the side, the finish, somebody with a camcorder, then the replay: every shot with how long it lasts, from how far to how far, and
    /// how loud the car is at its cuts. PSX_RS_PLAN = "Venue:Hour[:closed|:lay|:cost|:start|:flag|:smoke]" list (lay: only who stands at the finish; start, flag: only the start, flag on a closed road; cost: 8 cars and what their drivers take, no more), PSX_RS_OUT folder, PSX_RS_MAXRACE seconds, PSX_RS_WATCH replay seconds.
    /// </summary>
    public static class RaceShots
    {
        internal static StringBuilder log = new StringBuilder(); internal static int fails; internal static string dir; internal static List<(int venue, int hour, string name, bool closed, string only)> plan;
        internal static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static void L(string s) { log.AppendLine(s); Debug.Log("[peoplerace] " + s); File.WriteAllText(Path.Combine(dir, "race_shots.txt"), log.ToString()); }
        internal static void Say(bool ok, string what, object got = null) { if (!ok) fails++; L((ok ? "ok    " : "FAIL  ") + what + (got != null ? "  [" + got + "]" : "")); }

        public static void Run()
        {
            dir = Env("PSX_RS_OUT", Env("PSX_PEOPLE_OUT", "RaceShots")); Directory.CreateDirectory(dir); log.Clear(); fails = 0; TitleScreen.Skip = true; plan = new List<(int, int, string, bool, string)>();
            string asked = Env("PSX_RS_PLAN", "GillespieGap:noon"); if (asked == "cups") asked = string.Join(",", LifeSim.Events.All.Where(e => !e.street && !e.drag).SelectMany(e => e.races).SelectMany(r => r.tracks).Distinct().Select(s => s + ":noon:flag"));   // (every road of the sanctioned cups; the drag strip has its own starter and no flagger)
            foreach (var item in asked.Split(','))
            {
                var p = item.Split(':'); if (!TrackCatalog.TryIndexOf(p[0].Trim(), out int v)) { fails++; L("FAIL no venue " + p[0]); continue; } if (!File.Exists(PathOf(v))) { fails++; L("FAIL no scene " + p[0]); continue; }
                int hour = (p.Length > 1 ? p[1].ToLowerInvariant() : "noon") switch { "morning" => TimeOfDay.Morning, "afternoon" => TimeOfDay.Afternoon, "sunset" => TimeOfDay.Sunset, "dusk" => TimeOfDay.Dusk, "night" => TimeOfDay.Night, _ => TimeOfDay.Noon };
                bool closed = p.Length > 2 && (p[2] == "closed" || p[2] == "flag"); plan.Add((v, hour, p[0] + "_" + (p.Length > 1 ? p[1] : "noon") + (closed ? "_closed" : ""), closed, p.Length > 2 ? p[2] : ""));
            }
            if (plan.Count == 0) { EditorApplication.Exit(1); return; }
            Tapes.DirOverride = Path.Combine(dir, "tapes"); EditorSceneManager.OpenScene(PathOf(plan[0].venue)); Prime(0);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload; EditorApplication.playModeStateChanged += Entered; EditorApplication.EnterPlaymode();
        }

        internal static string PathOf(int v) => "Assets/PSXRacing/Scenes/" + TrackCatalog.At(v).id + ".unity";
        static void Entered(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode) return; EditorApplication.playModeStateChanged -= Entered; new GameObject("RaceShotsRunner").AddComponent<RaceShotsRunner>(); }

        internal static void Prime(int k)
        {
            LaunchGrid.ForTools = true;   // (the grid as in the game: five seconds of staging, then 3-2-1)
            RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = plan[k].venue; RaceHandoff.TimeOfDayIndex = plan[k].hour; RaceHandoff.CalendarDay = 320; RaceHandoff.WeatherOverride = (int)Weather.Clear; RaceHandoff.StartFuelPct = 100f; RaceHandoff.TrafficLevel = 1;
            var cars = CarCatalog.All; var me = cars.FirstOrDefault(c => c.id == Env("PSX_RS_ME", DriverShots.HisRx7)) ?? cars.FirstOrDefault(c => CarModelLibrary.KeyFor(c) == Env("PSX_RS_ME", "")) ?? cars[0]; People.Drivers.On = Env("PSX_RS_DRIVERS", "0") != "0"; RaceHandoff.CarSpecId = me.id; RaceHandoff.OpponentSpecIds = Env("PSX_RS_OPP", "") != "" ? string.Join(";", Env("PSX_RS_OPP", "").Split(',').Select(s => (cars.FirstOrDefault(c => c.id == s) ?? cars.FirstOrDefault(c => CarModelLibrary.KeyFor(c) == s) ?? cars[1]).id)) : string.Join(";", Enumerable.Range(1, plan[k].only == "cost" ? 7 : 3).Select(i => cars[i].id)); RaceHandoff.OpponentSkills = "1.0;0.98;0.96" + (plan[k].only == "cost" || Env("PSX_RS_OPP", "") != "" ? ";0.95;0.94;0.93;0.92" : "");
            if (plan[k].closed) { var ev = LifeSim.Events.All.FirstOrDefault(e => !e.street); if (ev != null) RaceHandoff.EventKey = ev.id + "#1"; }
        }
    }

    public partial class RaceShotsRunner : MonoBehaviour
    {
        float began;
        void Update() { AudioListener.volume = 0f; if (Time.realtimeSinceStartup - began > 1500f) { RaceShots.Say(false, "the run ended in time"); End(); } }
        void End() { RaceShots.L(RaceShots.fails == 0 ? "RACE PEOPLE: ALL GOOD" : "RACE PEOPLE: " + RaceShots.fails + " FAILED"); EditorApplication.Exit(RaceShots.fails == 0 ? 0 : 1); enabled = false; }

        IEnumerator Start()
        {
            began = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); yield return null;
            for (int k = 0; k < RaceShots.plan.Count; k++) { PeopleLife.Smooth = RaceShots.plan[k].only != "goold"; RaceShots.L(RaceShots.plan[k].name + ":"); if (k > 0) { RaceShots.Prime(k); EditorSceneManager.LoadSceneInPlayMode(RaceShots.PathOf(RaceShots.plan[k].venue), new LoadSceneParameters(LoadSceneMode.Single)); yield return null; yield return null; } yield return Item(k); Time.timeScale = 1f; }
            End();
        }

        // ---- pictures: 1080 lines from the game's camera, where it stands or from another place ------------------------------------------------------
        /// <summary>The woods for this eye now: they are laid out once a frame, after this tool has had its turn (without this a picture had the far cards of trees close by, or none).</summary>
        static void Woods() { foreach (var f in FindObjectsByType<MeshForest>(FindObjectsSortMode.None)) if (f.isActiveAndEnabled) f.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver); }

        static void Shoot(string name, Vector3? eye = null, Vector3? at = null, float fov = 0f)
        {
            var cam = Camera.main; if (cam == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; Vector3 p = cam.transform.position; var q = cam.transform.rotation; float f = cam.fieldOfView; var hidden = new List<Renderer>();
            if (eye.HasValue) { cam.transform.SetPositionAndRotation(eye.Value, Quaternion.LookRotation(at.Value - eye.Value)); cam.fieldOfView = fov; }
            Woods(); var rt = RenderTexture.GetTemporary(1920, 1080, 32, RenderTextureFormat.ARGB32); RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt }); var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); File.WriteAllBytes(Path.Combine(RaceShots.dir, name + ".png"), t.EncodeToPNG()); Destroy(t);
            cam.transform.SetPositionAndRotation(p, q); cam.fieldOfView = f;
        }

        /// <summary>What the drivers take of a frame on a full grid seen from behind, the game all but standing still: the same instant five times in one frame (thrown
        /// away, without, with, with, without), the picture alone, drawn and waited for. "With" by turns: all of it, the glass passes alone, he alone.</summary>
        static IEnumerator Cost(RaceManager rm)
        {
            var cam = Camera.main; if (cam == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break; float was = Time.timeScale; Time.timeScale = 0.02f; var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var dot = new Texture2D(1, 1, TextureFormat.RGB24, false);
            string[] names = { "all of it", "the glass passes alone", "the driver alone" }; var off = new List<double>[4]; var on = new List<double>[4]; var by = new List<double>[4]; var cpu = new List<double>[4]; for (int i = 0; i < 4; i++) { off[i] = new List<double>(); on[i] = new List<double>(); by[i] = new List<double>(); cpu[i] = new List<double>(); }
            int most = 0; var one = new double[4]; var sub = new double[4]; for (int i = 0; i < 60; i++) yield return null;
            for (int k = 0; k < 720; k++)
            {
                yield return null; int w = k % 3; Drivers.Part = w; Drivers.Step(0f); most = Mathf.Max(most, Drivers.Seats.Count); Woods(); var to = cam.targetTexture; cam.targetTexture = rt; var act = RenderTexture.active;
                for (int i = 0; i < 5; i++)
                {
                    Drivers.Unseen = i != 2 && i != 3; var sw = System.Diagnostics.Stopwatch.StartNew(); cam.Render(); double sent = sw.Elapsed.TotalMilliseconds; RenderTexture.active = rt; dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = act; double took = sw.Elapsed.TotalMilliseconds; if (i > 0) { one[i - 1] = took; sub[i - 1] = sent; }
                }
                off[w].Add(one[0]); off[w].Add(one[3]); on[w].Add(one[1]); on[w].Add(one[2]); by[w].Add((one[1] + one[2] - one[0] - one[3]) * 0.5); cpu[w].Add((sub[1] + sub[2] - sub[0] - sub[3]) * 0.5); cam.targetTexture = to; Drivers.Unseen = false;
            }
            Drivers.Part = 0; Drivers.Step(0f);
            var st = System.Diagnostics.Stopwatch.StartNew(); int drawn = 0; Drivers.ForCamera(cam); foreach (var d in Drivers.Seats) if (d.Drawn) drawn++; for (int k = 0; k < 400; k++) { Drivers.ForCamera(cam); Drivers.Step(0.016f); } double pose = st.Elapsed.TotalMilliseconds / 400.0;
            Time.timeScale = was; rt.Release(); Destroy(rt); Destroy(dot); double At(List<double> l, double q) { l.Sort(); return l[(int)((l.Count - 1) * q)]; }
            RaceShots.L($"  COST {rm.allCars.Count} cars on the grid, {most} drivers, {drawn} of them near enough to be drawn; hands, head and wheel of all {pose:0.000} ms");
            for (int w = 0; w < 3; w++) RaceShots.L($"  COST {names[w]}: fast tenth {At(off[w], .1):0.00} without, {At(on[w], .1):0.00} with ({At(on[w], .1) - At(off[w], .1):+0.00;-0.00}); middle {At(off[w], .5):0.00} / {At(on[w], .5):0.00} ({At(on[w], .5) - At(off[w], .5):+0.00;-0.00}); side by side in one frame: middle {At(by[w], .5):+0.00;-0.00} ms, of it handing it over {At(cpu[w], .5):+0.00;-0.00} ms");
        }

        static Vector3 Flat2(Vector3 v) { v.y = 0f; return v; }
        static float Nearest(RaceManager rm, Vector3 at) { float d = float.MaxValue; foreach (var c in rm.allCars) if (c != null) d = Mathf.Min(d, Vector3.Distance(c.transform.position, at)); return d; }

        IEnumerator Item(int k)
        {
            string n = RaceShots.plan[k].name; string want = TrackCatalog.At(RaceShots.plan[k].venue).id; float t0 = Time.realtimeSinceStartup;
            while ((SceneManager.GetActiveScene().name != want || RaceManager.Instance == null || RaceReplay.Instance == null) && Time.realtimeSinceStartup - t0 < 180f) yield return null;
            var rm = RaceManager.Instance; var rp = RaceReplay.Instance; if (rm == null || rp == null) { RaceShots.Say(false, "the race is up"); yield break; } LaunchGrid.ForTools = true;
            var car = rm.playerCar; var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; } var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = 0.97f; car.allowReverse = false; if (rm.path != null && !rm.path.HasEnds && !rm.Sprint) rm.totalLaps = 1;

            // ---- only the finish: who stands there and where, no race driven ----
            if (RaceShots.plan[k].only == "look") { yield return Look153(rm, rp, n); yield break; }
            if (RaceShots.plan[k].only == "cabin") { yield return Cabin153(rm, n); yield break; }
            if (RaceShots.plan[k].only == "goold" || RaceShots.plan[k].only == "gonew") { yield return Go153(rm, n, RaceShots.plan[k].only == "gonew"); yield break; }
            if (RaceShots.plan[k].only == "film") { yield return Film153(rm, rp, n); yield break; }
            if (RaceShots.plan[k].only == "lay")
            {
                Vector3? line = null; for (float l0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - l0 < 60f;) { line = PeopleLife.FinishNow(rm); if (PeopleLife.TheCrowd != null || line == null && Time.realtimeSinceStartup - l0 > 12f) break; yield return null; }
                var here = PeopleLife.TheCrowd; if (here == null || line == null) { RaceShots.Say(false, "a crowd at the finish", line == null ? "no finish" : "none"); yield break; }
                {
                    // (the lie of the land across the finish: height over the road every meter from its edge, left and right, at the line and 12 m before it; what stands there)
                    var pl = RacePlan.For(rm, rp); var fp = pl.course.points[pl.course.IndexOf(RacePoint.Kind.Finish)]; var rt = Vector3.Cross(Vector3.up, fp.heading); RaceShots.L($"    refused: ground {PeopleLife.FinishNo[0]}, height {PeopleLife.FinishNo[1]}, sign {PeopleLife.FinishNo[2]}, sight {PeopleLife.FinishNo[3]}, camera {PeopleLife.FinishNo[4]}, neighbor {PeopleLife.FinishNo[5]}; road {fp.halfWidth * 2f:0.0} m wide; found in {PeopleLife.FinishMs:0.0} ms, {PeopleLife.FinishSteps} frames, the longest {PeopleLife.FinishOne:0.0} ms");
                    foreach (float al in new[] { 0f, -12f, 12f }) foreach (int sd in new[] { -1, 1 }) { string s = ""; for (int m = 1; m <= 9; m++) { Vector3 o = fp.pos + fp.heading * al + rt * (sd * (fp.halfWidth + m)); s += Physics.Raycast(o + Vector3.up * 12f, Vector3.down, out var hit, 40f, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore) ? $" {hit.point.y - fp.pos.y:+0.0;-0.0}{(RacePlan.Stand(o, fp.pos.y, rt * sd, false, out _) ? "ok" : "")}({hit.collider.name.Substring(0, Mathf.Min(9, hit.collider.name.Length))})" : " none"; } RaceShots.L($"    {al:+0;-0;0} m {(sd < 0 ? "left " : "right")}:{s}"); }
                }
                RaceShots.Say(here.Count >= 6, "a crowd at the finish", here.Count); foreach (var g in here) RaceShots.L($"    {g.p.name}: {Vector3.Distance(Flat2(g.home), Flat2(line.Value)):0.0} m from the line's middle, {g.home.y - line.Value.y:+0.00;-0.00} m, doing {g.p.Doing}");
                if (here.Count > 0) { Vector3 m = Vector3.zero; foreach (var g in here) m += g.home; m /= here.Count; var plan0 = RacePlan.For(rm, rp); var f0 = plan0.course.points[plan0.course.IndexOf(RacePoint.Kind.Finish)]; foreach (var g in here) g.p.Act(g.joy); for (int i = 0; i < 25; i++) yield return null; Shoot($"{n}_lay_drive", f0.pos - f0.heading * 17f + Vector3.up * 2.1f, f0.pos + f0.heading * 4f + Vector3.up * 0.8f, 62f); Shoot($"{n}_lay_people", f0.pos + (f0.pos - m).normalized * 3f + Vector3.up * 1.7f, m + Vector3.up * 0.9f, 60f); }
                yield break;
            }

            // ---- a burnout beside the next car's window, with its driver and without ----
            if (RaceShots.plan[k].only == "smoke")
            {
                for (float s0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - s0 < 60f && !(LaunchGrid.Staging || rm.CountdownRemaining < 3.95f);) yield return null;
                for (int i = 0; i < 20; i++) yield return null; var by = rm.allCars.Where(c => c != null && c != car).OrderBy(c => (c.transform.position - car.transform.position).sqrMagnitude).First();
                for (float s0 = Time.time; Time.time - s0 < 2.6f;) { foreach (var c in new[] { car, by }) { var smoke = c.GetComponent<TireSmoke>(); if (smoke == null) continue; for (int w = 2; w < 4; w++) smoke.Stand(c.wheelContacts[w].point, c.transform.forward, Vector3.up, Time.deltaTime * 2f); } yield return null; }
                Vector3 W(float x, float y, float z) => by.transform.TransformPoint(new Vector3(x, y, z)); float hand = DriveSide.IsRHD(by) ? 1f : -1f; RaceShots.L($"  smoke beside {by.name}: {by.GetComponent<TireSmoke>()?.Emitted} puffs of the slide, drivers {Drivers.Seats.Count}");
                foreach (bool bare in new[] { false, true }) { Drivers.Unseen = bare; string s = bare ? "_without" : ""; Shoot($"{n}_smoke_side{s}", W(hand * 3.2f, 1.2f, -2.4f), W(0f, 0.85f, 0f), 46f); Shoot($"{n}_smoke_rear{s}", W(hand * 0.9f, 1.5f, -5.6f), W(0f, 0.8f, 0f), 40f); Shoot($"{n}_smoke_game{s}"); }
                Drivers.Unseen = false; yield break;
            }

            // ---- the start ----
            t0 = Time.realtimeSinceStartup; Vector3? lane = null; int took = 0; float[] marks = { 3.9f, 3.0f, 2.35f, 1.5f, 1.05f }; string[] names = { "1arms", "2up", "3run", "4side", "5ready" };
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup - t0 < 480f)
            {
                var g = PeopleLife.TheStarter ?? PeopleLife.TheFlagger;
                if (g != null && took < marks.Length && (took == 0 ? LaunchGrid.Staging || rm.CountdownRemaining < 3.95f : rm.CountdownRemaining <= marks[took]))
                {
                    yield return null; if (took == 0) for (int i = 0; i < 20; i++) yield return null; if (rm.State != RaceManager.RaceState.Countdown) break; lane ??= g.p.transform.position; Vector3 b = car.transform.position; var h = car.transform.forward;
                    if (took == 0 && PeopleLife.TheStarter != null) foreach (var (from, side) in new[] { (1.2f, "0one"), (2.4f, "0other") })
                    {
                        while (LaunchGrid.Staging && (PeopleLife.Pointing < from || PeopleLife.Pointing > from + 0.4f)) yield return null; if (!LaunchGrid.Staging) break;
                        Shoot($"{n}_start_{side}"); Shoot($"{n}_side_{side}", lane.Value + h * 6.5f + car.transform.right * 1.5f + Vector3.up * 1.5f, lane.Value + Vector3.up * 1f - h * 3f, 55f);
                    }
                    Shoot($"{n}_start_{names[took]}"); Shoot($"{n}_side_{names[took]}", lane.Value + h * 6.5f + car.transform.right * 1.5f + Vector3.up * 1.5f, lane.Value + Vector3.up * 1f - h * 3f, 55f); took++;
                }
                yield return null;
            }
            var st = PeopleLife.TheStarter; RaceShots.Say(PeopleLife.TheStarter != null || PeopleLife.TheFlagger != null, "somebody gives the start", st != null ? "starter" : PeopleLife.TheFlagger != null ? "flagger" : "nobody"); RaceShots.Say(took >= marks.Length - 1, "the signal was seen step by step", took);
            if (st != null) { Vector3 at = st.p.transform.position; RaceShots.Say(!RacePlan.RoadUnder(at + Vector3.up * 0.2f), "at GO the starter is off the road", $"{Nearest(rm, at):0.0} m from the next car"); }
            for (float g0 = Time.time; Time.time - g0 < 0.7f;) yield return null; if (lane.HasValue) Shoot($"{n}_side_6go", lane.Value + car.transform.forward * 9f + car.transform.right * 1.5f + Vector3.up * 1.6f, lane.Value + Vector3.up - car.transform.forward * 3f, 60f); Shoot($"{n}_start_6go");

            // ---- who drives: his car from its right side with the glass broken there, as in his picture; then from the front, and the next car ----
            if (Drivers.On)
            {
                Vector3 C(CarController c, float x, float y, float z) => c.transform.TransformPoint(new Vector3(x, y, z)); void Side(CarController c, string w, float d) => Shoot($"{n}_drv_{w}", C(c, d, 1.25f, -1.2f), C(c, 0f, 0.8f, 0f), 42f);
                Side(car, "whole", 3.6f); DriverShots.Smash(car, CarCatalog.All.First(c => c.id == DriverShots.HisRx7), 1, "drv_race", 94100); for (int i = 0; i < 40; i++) yield return null; Side(car, "broken", 3.6f); Shoot($"{n}_drv_front", C(car, 1.4f, 1.3f, 4.6f), C(car, 0f, 0.8f, 0f), 36f);
                var next = rm.allCars.Where(c => c != null && c != car).OrderBy(c => (c.transform.position - car.transform.position).sqrMagnitude).FirstOrDefault(); if (next != null) { Side(next, "rival", -3.6f); Shoot($"{n}_drv_rival_front", C(next, -1.4f, 1.3f, 4.6f), C(next, 0f, 0.8f, 0f), 36f); }
                RaceShots.L($"  drivers seen: {Drivers.Seats.Count}"); yield return null; Shoot($"{n}_field"); if (RaceShots.plan[k].only == "cost") { yield return Cost(rm); yield break; }
                if (RaceShots.plan[k].only == "start" && RaceShots.Env("PSX_RS_NIGHTTOO", "0") == "1")
                {
                    TimeOfDay.Apply(TimeOfDay.Night, GameObject.Find("Sun")?.GetComponent<Light>()); var g = FindFirstObjectByType<PSXGlobals>(); if (g != null) g.Apply(); for (int i = 0; i < 30; i++) yield return null;
                    Side(car, "night_mine", 3.6f); if (next != null) { Side(next, "night_rival", -3.6f); Shoot($"{n}_drv_night_front", C(next, -1.4f, 1.3f, 4.6f), C(next, 0f, 0.8f, 0f), 36f); } Shoot($"{n}_night_field");
                }
            }
            if (RaceShots.plan[k].only == "flag" && PeopleLife.TheFlagger == null) RaceShots.L($"  FLAGGER {RaceShots.plan[k].name}: FAIL nobody stands there");
            if (RaceShots.plan[k].only == "flag" && PeopleLife.TheFlagger != null)
            {
                var g = PeopleLife.TheFlagger; Vector3 o = g.home; var turn = g.p.transform; string Under(Vector3 a) => Physics.Raycast(a + Vector3.up * 1.2f, Vector3.down, out var h, 4f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore) ? $"{h.collider.name} ({LayerMask.LayerToName(h.collider.gameObject.layer)}, {(h.point.y - a.y) * 100f:+0;-0;0} cm)" : "nothing";
                bool paved = RacePlan.PavedWithin(o, 6f, out float how, out string what); RaceShots.L($"  FLAGGER {RaceShots.plan[k].name}: left foot on {Under(o - turn.right * 0.12f)}, right foot on {Under(o + turn.right * 0.12f)}; pavement {(paved ? $"{how:0.0} m away ({what})" : "none within 6 m")}; {Vector3.Distance(o, car.transform.position):0} m from his car");
                float high = 0f; bool on = false, any = true;
                foreach (int e in new[] { -1, 1 }) { Vector3 foot = o + turn.right * (0.12f * e); if (!Physics.Raycast(foot + Vector3.up * 1.2f, Vector3.down, out var h2, 4f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) { any = false; continue; } on |= h2.collider.gameObject.layer == TreeTrunks.SolidLayer; high = Mathf.Max(high, Mathf.Abs(h2.point.y - foot.y)); }
                RaceShots.Say(any && !on, "his feet are on ground, not on a rail or a wall", !any ? "nothing under a foot" : on ? "WALL" : "ground"); RaceShots.Say(any && high <= 0.10f, "both feet within 10 cm (4 in) of the ground", (high * 100f).ToString("0") + " cm"); RaceShots.Say(!paved || how >= 0.61f, "the flagger is off the pavement", paved ? how.ToString("0.0") + " m" : "over 6 m");
            }
            if (RaceShots.plan[k].only is "start" or "flag") yield break;

            // ---- the race ----
            float max = float.Parse(RaceShots.Env("PSX_RS_MAXRACE", "300"), System.Globalization.CultureInfo.InvariantCulture); Time.timeScale = float.Parse(RaceShots.Env("PSX_RS_FAST", "3"), System.Globalization.CultureInfo.InvariantCulture); float r0 = Time.time; t0 = Time.realtimeSinceStartup; int filmed = 0, joy = 0; float closest = 99f; string who = ""; var near = new HashSet<Person>(); var seen = new HashSet<Person>();
            while (Time.time - r0 < max && Time.realtimeSinceStartup - t0 < 700f && !(rm.State == RaceManager.RaceState.Finished && rp.RecordingDone))
            {
                foreach (var p in Person.All)
                {
                    if (p == null) continue; seen.Add(p); float d = Nearest(rm, p.transform.position); if (d < closest) { closest = d; who = p.name + " at " + p.transform.position.ToString("0") + " " + (Time.time - r0).ToString("0") + " s"; }
                    if (p.role == "camera" && filmed < 2 && !near.Contains(p)) { float e = Vector3.Distance(p.transform.position, car.transform.position); if (e < 24f && Vector3.Dot(p.transform.position - car.transform.position, car.transform.forward) > 8f) { near.Add(p); float ts = Time.timeScale; Time.timeScale = 1f; yield return null; Shoot($"{n}_film_{filmed}_drive"); Vector3 f = p.transform.forward; Shoot($"{n}_film_{filmed}_him", p.transform.position + Quaternion.Euler(0f, 38f, 0f) * f * 2.6f + Vector3.up * 1.6f, p.transform.position + Vector3.up * 1.35f, 38f); Time.timeScale = ts; filmed++; break; } }
                }
                var crowd = PeopleLife.TheCrowd; if (crowd != null && crowd.Count > 0 && joy < 3)
                {
                    Vector3 c = crowd[0].home; float d = Vector3.Distance(c, car.transform.position); bool ahead = Vector3.Dot(c - car.transform.position, car.transform.forward) > 0f;
                    if (Time.time - r0 > 15f && (joy == 0 && d < 45f && ahead || joy == 1 && d < 16f || joy == 2 && rm.State == RaceManager.RaceState.Finished)) { Time.timeScale = 1f; yield return null; Shoot($"{n}_finish_{joy}"); Vector3 m = Vector3.zero; foreach (var g in crowd) m += g.home; m /= crowd.Count; Vector3 road = rm.path != null ? rm.path.GetPoint(rm.path.NearestIndex(m)) : car.transform.position; Shoot($"{n}_finish_{joy}_people", road + (road - m).normalized * 2f + Vector3.up * 1.6f, m + Vector3.up * 1.1f, 62f); joy++; }
                }
                yield return null;
            }
            Time.timeScale = 1f; bool over = rm.State == RaceManager.RaceState.Finished; if (!over) typeof(RaceReplay).GetField("recording", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(rp, false);
            RaceShots.L($"  the race: {Time.time - r0:0} s, {(over ? "to the flag" : "cut by the check")}, {seen.Count} people met, nearest a car came to one {closest:0.0} m ({who}); at the finish {(PeopleLife.TheCrowd != null ? PeopleLife.TheCrowd.Count : 0)}");
            RaceShots.Say(closest > 1.25f, "no car touched anybody", closest.ToString("0.00") + " m from the car's middle"); if (rp.FrameCount < 60) yield break;

            // ---- where they stand ----
            var plan = RacePlan.For(rm, rp); var all = FilmSpots.For(plan); int judged = 0, none = 0, road2 = 0, wall = 0;
            foreach (var s in all.spots) { if (!s.judged) continue; judged++; if (s.lens.Count == 0) { none++; continue; } var l = s.lens[0].pos; if (RacePlan.RoadUnder(l)) road2++; if (Physics.CheckSphere(l, 0.3f, ~((1 << 2) | (1 << LayerMask.NameToLayer("Foliage"))), QueryTriggerInteraction.Ignore)) wall++; }
            RaceShots.L($"  places to film from: {all.spots.Count} ({all.spots.Count(s => s.point >= 0)} of the race's points), judged {judged}, nobody can stand at {none}"); RaceShots.Say(road2 == 0 && wall == 0, "nobody films from the road or in a wall", $"road {road2}, wall {wall}");

            // ---- the replay, both outside views ----
            rp.Begin(); RaceShots.Say(RaceReplay.Playing, "the replay plays"); float watch = float.Parse(RaceShots.Env("PSX_RS_WATCH", "45"), System.Globalization.CultureInfo.InvariantCulture);
            foreach (var mode in new[] { RaceReplay.CamMode.Trackside, RaceReplay.CamMode.Camcorder })
            {
                rp.ToolLens(mode); rp.Seek(0f, true); yield return null; yield return null; var cam = Camera.main; Vector3 stand = cam.transform.position; float s0 = rp.ReplayTime, first = 0f, min = 999f, last = 0f, minAt = 0f; int shot = 0, bare = 0; bool half = false, startShot = false; var lines = new List<string>(); int cuts = 0; float tWas = s0; float w0 = Time.realtimeSinceStartup; var shorter = 0;
                float jump = -1f, endD = 0f; if (mode == RaceReplay.CamMode.Camcorder) watch *= 3f;
                while (rp.ReplayTime - 0f < watch && RaceReplay.Playing && Time.realtimeSinceStartup - w0 < watch * 4f + 60f)
                {
                    yield return null; if (rp.Focus == null) break; Vector3 now = cam.transform.position; float d = Vector3.Distance(now, rp.Focus.transform.position), t = rp.ReplayTime;
                    if (!startShot && t > 1.2f && mode == RaceReplay.CamMode.Trackside && PeopleLife.TheStarter != null) { startShot = true; Shoot($"{n}_replay_start"); }
                    // (between two recordings the tape jumps first and the camera follows: the shot ended where the tape jumped)
                    if (Mathf.Abs(t - tWas) > 0.6f && jump < 0f) jump = tWas; if (jump < 0f) endD = d; tWas = t;
                    if ((now - stand).sqrMagnitude > 1f)
                    {
                        float end = jump >= 0f ? jump : t; if (jump < 0f) endD = last; jump = -1f;
                        lines.Add($"{shot}: {end - s0:0.0} s, from {first:0} m, nearest {min:0} m, cut at {endD:0} m ({(minAt > 0f ? end - minAt : 0f):0.0} s after the pass)"); if (shot > 0 && end - minAt < 2.6f && min < 60f) shorter++; cuts++; stand = now; s0 = t; first = d; min = 999f; half = false; shot++;
                        bool his = false; foreach (var f in FilmSpots.For(RacePlan.For(rm, rp)).spots) if (f.Stands && (f.lens[0].pos - now).sqrMagnitude < 0.5f) his = true; if (!his) bare++;
                    }
                    if (jump >= 0f) continue; last = d; if (d < min) { min = d; minAt = t; }
                    if (!half && shot < 4 && d < 45f && shot > 0) { half = true; Shoot($"{n}_{mode}_{shot}"); }
                }
                RaceShots.L($"  {mode}: {cuts} cuts in {rp.ReplayTime:0} s"); foreach (var s in lines) RaceShots.L("    " + s); RaceShots.Say(bare == 0, mode + ": somebody stands where every shot is taken", bare + " without"); RaceShots.Say(shorter == 0, mode + ": every shot holds the car past the pass", shorter + " cut short");
            }
            rp.End(); yield return null; yield return null;
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// 147b: A CAR'S PANELS WEAR ITS BODY'S FINISH (CarParts.Look.cs). For every shell with panels of its own: each panel that is
    /// drawn has the body's shine, and every other number the body's renderer carries, at paint 100, 50 and 3, opened before the
    /// shine is written and after it, as the garage page writes it (DamageView) and as the walk in garage does (PaintGloss.WriteAll),
    /// after a crash and after a repair: <see cref="Test"/>, in the carparts suite. In a running career drive, with the lamps on,
    /// a real wall and the torn off panels: <see cref="Drive"/>, which writes PSXRacing_panellook_drive.txt.
    /// </summary>
    public static class PanelLook
    {
        static readonly string[] Floats = { "_PSXGloss", "_RunningLights", "_Brake", "_HeadLights", "_LensLayer", "_PSXDmgOn", "_PSXCabinOwn" };
        static readonly string[] Vectors = { "_PSXDmgA", "_PSXDmgB", "_PSXDmgF", "_PSXDmgR", "_PSXDmgU", "_PSXDmgC", "_PSXLampOut", "_PSXDentRub", "_PSXCarRun", "_PSXCarSnowS", "_PSXCarSnowG",
            "_PSXOwnLampA", "_PSXOwnLampB", "_PSXOwnLampCol", "_PSXArchHub", "_PSXArchFlare", "_PSXArchX" };
        static readonly MaterialPropertyBlock a = new MaterialPropertyBlock(), b = new MaterialPropertyBlock();

        public static float Gloss(Renderer r)
        {
            r.GetPropertyBlock(a);
            return a.HasFloat("_PSXGloss") ? a.GetFloat("_PSXGloss") : r.sharedMaterial.GetFloat("_PSXGloss");
        }

        /// <summary>What a panel says otherwise than its body ("": nothing).</summary>
        static string Differs(Renderer body, Renderer panel)
        {
            var s = new StringBuilder(); float g = Gloss(body), h = Gloss(panel);
            if (g != h) s.Append($" shine {h:0.000} beside {g:0.000}");
            body.GetPropertyBlock(a); panel.GetPropertyBlock(b);
            foreach (var n in Floats.Skip(1)) if (a.GetFloat(n) != b.GetFloat(n)) s.Append($" {n} {b.GetFloat(n):0.00} beside {a.GetFloat(n):0.00}");
            foreach (var n in Vectors) if (a.GetVector(n) != b.GetVector(n)) s.Append($" {n} {b.GetVector(n)} beside {a.GetVector(n)}");
            if (a.GetTexture("_LightMask") != b.GetTexture("_LightMask")) s.Append(" another lamp map");
            var c = panel.GetComponent<CrashBody>(); bool bent = c != null && c.Showing;
            if (b.GetFloat("_PSXDentOn") > 0.5f != bent) s.Append($" its mesh is {(bent ? "" : "not ")}bent and it says {b.GetFloat("_PSXDentOn"):0}");
            // the air comes from where it comes from, whichever way the panel is turned
            Vector4 v = a.GetVector("_PSXCarWind"), w = b.GetVector("_PSXCarWind");
            if ((body.transform.TransformDirection(v) - panel.transform.TransformDirection(w)).magnitude > 1e-3f || v.w != w.w) s.Append($" the air {w} beside {v}");
            if (panel.renderingLayerMask != body.renderingLayerMask) s.Append(" other render layers");
            return s.ToString();
        }

        /// <summary>Every panel drawn on this car against its body; how many there were.</summary>
        static int Look(MeshFilter mf, string when, List<string> bad)
        {
            var body = mf.GetComponent<Renderer>(); var cp = CarParts.Find(mf); int n = 0;
            if (cp == null) return 0;
            foreach (var r in cp.Renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.sharedMaterial != body.sharedMaterial) continue;
                n++; string d = Differs(body, r);
                if (d != "") bad.Add($"{when}, {r.name}:{d}");
            }
            return n;
        }

        public static void Test(Transform anchor, System.Action<bool, string, string> check, System.Action<string> line)
        {
            bool parts = CarParts.On, crash = CrashShape.On, look = CarParts.BodysLook, dmg = DamageView.On;
            try
            {
                CarParts.On = CrashShape.On = DamageView.On = true;
                var shells = CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys).Distinct().Select(k => CarModelLibrary.Load(k)).Where(d => d != null && (d.HasParts || d.HasLoose)).ToList();
                check(shells.Count > 0, "shells with panels of their own: " + string.Join(", ", shells.Select(d => d.key)), "");
                foreach (var def in shells)
                {
                    CarParts.BodysLook = true;
                    var bad = new List<string>(); int seen = 0; var shines = new List<string>();
                    foreach (bool page in new[] { true, false })
                        foreach (float paint in new[] { 100f, 50f, 3f })
                            foreach (bool first in new[] { true, false })
                                seen += One(anchor, def, page, paint, first, bad, shines);
                    check(bad.Count == 0 && seen > 0, $"{def.key}: {seen} panels looked at in the garage page and in the garage, at paint 100, 50 and 3, opened before the shine was written and after, bent, and repaired: each as its body", string.Join("; ", bad.Take(6)) + (bad.Count > 6 ? $" and {bad.Count - 6} more" : ""));
                    line($"      {def.key}: the body's shine, paint 100, 50, 3: {string.Join(", ", shines.Distinct())}");
                    CarParts.BodysLook = false; bad.Clear();
                    One(anchor, def, true, 3f, false, bad, shines);
                    check(bad.Any(x => x.Contains("shine")), $"{def.key}: without the cure the same look finds them", bad.Count + (bad.Count > 0 ? ": " + bad[0] : ""));
                }
            }
            finally { CarParts.On = parts; CrashShape.On = crash; CarParts.BodysLook = look; DamageView.On = dmg; }
        }

        static int One(Transform anchor, CarModelDef def, bool page, float paint, bool first, List<string> bad, List<string> shines)
        {
            var spec = CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == def.key);
            var geo = spec != null ? CarModelLibrary.SpecGeometry.Of(spec) : CarModelLibrary.SpecGeometry.WidthOnly(0);
            var fit = CarModelLibrary.Fit(def, geo); var slide = new Vector3(0f, 0f, -fit.P(def.colliderCenter).z);
            var car = new OwnedCar { id = "panels#1", specId = spec != null ? spec.id : "", paint = paint };
            var shell = CarShell.Spawn(anchor, def, 0, out _, solid: false, spec: spec); var mf = shell.Find("Body").GetComponent<MeshFilter>(); var body = mf.GetComponent<Renderer>();
            void Write() { if (page) DamageView.Dress(shell, body, def, fit, slide, car); else PaintGloss.WriteAll(shell, PaintGloss.Of(car)); }
            string who = $"{(page ? "garage page" : "garage")}, paint {car.paint:0}, opened {(first ? "before" : "after")}"; int n = 0;
            try
            {
                if (first) { CarParts.Set(mf, def, CarParts.All, instant: true); Write(); CarParts.Find(mf)?.Step(0.016f); }
                else { Write(); CarParts.Set(mf, def, CarParts.All, instant: true); }
                n += Look(mf, who, bad); shines.Add($"{Gloss(body):0.000}");
                if (Gloss(body) != PaintGloss.Of(car)) bad.Add($"{who}: the body itself shines {Gloss(body):0.000}, the car {PaintGloss.Of(car):0.000}");
                // into a wall: panels hang or go, all of them bent and scuffed with its colour; the paint goes on wearing; the air blows from ahead
                var hit = EngineCrush.At(def, fit, "corner left", 35f).dent; hit.tint = 0x9A9488;
                CrashBody.Apply(mf, EngineCrush.ToBox(shell, mf, def, fit), new List<Dent> { hit }, true, true, def);
                if (paint > 10f) { car.paint = paint - 10f; if (!page) Write(); }
                body.GetPropertyBlock(a); a.SetVector("_PSXCarWind", new Vector4(0.6f, 0f, -0.8f, 0.7f)); a.SetVector("_PSXCarRun", new Vector4(3f, 2f, 1f, 0f)); body.SetPropertyBlock(a);
                for (int i = 0; i < 5; i++) CarParts.Find(mf)?.Step(0.016f);      // (a number that drifts a little each time it is handed over)
                if (CarParts.Find(mf) == null) bad.Add(who + ": no panels after the crash");
                body.GetPropertyBlock(a); if (a.GetVector("_PSXDentRub").x < 0.05f) bad.Add(who + ": the test's scuff has no colour");
                n += Look(mf, who + ", crashed", bad);
                // and mended, painted, everything opened again
                CrashBody.Apply(mf, EngineCrush.ToBox(shell, mf, def, fit), null, true, true, def);
                car.paint = 100f; Write(); CarParts.Set(mf, def, CarParts.All, instant: true); CarParts.Find(mf)?.Step(0.016f);
                n += Look(mf, who + ", repaired", bad);
            }
            finally { CarParts.TearDown(mf); CarEngineBay.Release(mf); Object.DestroyImmediate(shell.gameObject); }
            return n;
        }

        // ================= in the drive =================
        static bool keepOpt; static EnterPlayModeOptions keepOpts;
        /// <summary>Batch, no -quit. PSX_PANEL_SHELL: which shell (civic_eg).</summary>
        public static void Drive()
        {
            CrashPlayCheck.log = new StringBuilder(); CrashPlayCheck.failures = 0;
            var scenes = EditorBuildSettings.scenes; int s = TrackCatalog.SceneIndex(TrackCatalog.CheckVenue);
            string key = System.Environment.GetEnvironmentVariable("PSX_PANEL_SHELL"); if (string.IsNullOrEmpty(key)) key = "civic_eg";
            var spec = CarCatalog.All.FirstOrDefault(c => CarModelLibrary.KeyFor(c) == key);
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path) || spec == null) { CrashPlayCheck.Check(false, "the venue and a car of " + key); Finish(); return; }
            LifeSimManager.UseScratchSave("panellook");      // (never the owner's career)
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = TrackCatalog.CheckVenue; RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Night; RaceHandoff.Solo = true; RaceHandoff.CarSpecId = spec.id;
            keepOpt = EditorSettings.enterPlayModeOptionsEnabled; keepOpts = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += On;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
            EditorApplication.EnterPlaymode();
        }

        static void Blind(UnityEngine.Rendering.ScriptableRenderContext ctx, List<Camera> cams) { foreach (var c in cams) if (c != null) c.cullingMask = 0; }

        static void On(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= On;
            new GameObject("PanelLookDrive").AddComponent<Runner>();
        }

        static void Finish()
        {
            CrashPlayCheck.Seen();
            LifeSimManager.UseScratchSave("panellook");      // (empties the scratch key again)
            UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind;
            CrashPlayCheck.log.AppendLine(CrashPlayCheck.failures == 0 ? "PANELS IN THE DRIVE OK" : "PANELS IN THE DRIVE FAILED " + CrashPlayCheck.failures);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_panellook_drive.txt"), CrashPlayCheck.log.ToString());
            EditorSettings.enterPlayModeOptionsEnabled = keepOpt; EditorSettings.enterPlayModeOptions = keepOpts;
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        sealed class Runner : MonoBehaviour
        {
            CarController car; float hold; bool still = true; float longest;
            static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
            void Update() { CrashPlayCheck.Unseen(); longest = Mathf.Max(longest, Time.unscaledDeltaTime); Follow(); }

            // after a hit: when a panel gave way, when the panels came into view and whether they left it again
            MeshFilter followed; double from; int frames; string last; readonly List<string> story = new List<string>(); double gaveAt, drawnAt; int left;
            void StartFollow(MeshFilter mf) { followed = mf; from = Time.realtimeSinceStartupAsDouble; frames = 0; last = ""; story.Clear(); gaveAt = drawnAt = -1.0; left = 0; }
            void Follow()
            {
                if (followed == null) return;
                frames++; var cp = CarParts.Find(followed); bool drawn = cp != null && cp.Renderers.Any(r => r.enabled); double t = Time.realtimeSinceStartupAsDouble - from;
                string now = cp == null ? "no panel loose" : drawn ? "panels in view" : "a panel gave way, not in view yet";
                if (now == last) return;
                if (cp != null && gaveAt < 0.0) gaveAt = t;
                if (drawn && drawnAt < 0.0) drawnAt = t;
                if (last == "panels in view") left++;
                story.Add($"{t:0.00} s, frame {frames}: {now}" + (drawn ? "" : $" [{CrashBody.Tell(followed)}]")); last = now;
            }
            void FixedUpdate()
            {
                if (car == null) return;
                float v = Vector3.Dot(car.Body.linearVelocity, car.transform.forward);
                car.throttleInput = hold > 0f ? Mathf.Clamp01(0.35f + (hold - v) * 0.6f) : 0f;
                car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = hold <= 0f;
                if (still) { var u = car.Body.linearVelocity; car.Body.linearVelocity = new Vector3(0f, u.y, 0f); }      // (a car that rolls shuts its doors)
            }
            IEnumerator Start()
            {
                DontDestroyOnLoad(gameObject);
                yield return Guarded(Body());
                RaceHandoff.ClearAll(); Finish();
            }
            IEnumerator Guarded(IEnumerator body)
            {
                while (true)
                {
                    object cur = null; bool more;
                    try { more = body.MoveNext(); if (more) cur = body.Current; }
                    catch (System.Exception e) { more = false; Check(false, "THREW: " + e.GetType().Name + " - " + e.Message); Debug.LogException(e); }
                    if (!more) yield break;
                    if (cur is IEnumerator nested) yield return Guarded(nested); else yield return cur;
                }
            }
            /// <summary>Seconds of the race (every frame is a thirtieth of one).</summary>
            static IEnumerator For(float s) { for (float t = 0f; t < s; t += Time.deltaTime) yield return null; }

            IEnumerator Body()
            {
                for (int i = 0; i < 25; i++) yield return null;
                var rm = RaceManager.Instance; car = rm != null ? rm.playerCar : null;
                Check(car != null, "there is a player car"); if (car == null) yield break;
                var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
                float w = 0f; while (rm.State != RaceManager.RaceState.Racing && w < 20f) { w += Time.deltaTime; yield return null; }
                var s = LifeSimManager.State; var spec = CarCatalog.Get(RaceHandoff.CarSpecId);
                var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
                owned.id = "panels#play"; owned.faults.Clear(); if (s.FindCar(owned.id) == null) s.cars.Add(owned);
                s.activeCar = owned.id; RaceHandoff.CarId = owned.id; owned = s.FindCar(owned.id); owned.dirt = 0f;
                LifeSimManager.Save();      // (the scratch career's own key: the shine is read off a car that is saved)
                var cb = car.GetComponent<CarBody>(); var mf = cb.bodyFilter; var def = cb.Def; var body = mf.GetComponent<Renderer>(); var lights = car.GetComponent<CarLights>();
                Check(rm.State == RaceManager.RaceState.Racing && def.HasParts, "a career drive under way in a car with panels", $"{def.key}, lamps {(lights != null && lights.LitNow ? "lit" : "out")}");
                IEnumerator See(string when, int least)
                {
                    yield return null;      // (the end of the frame never comes without a graphics device)
                    var bad = new List<string>(); int n = Look(mf, "", bad); float g = Gloss(body), want = PaintGloss.Of(owned);
                    if (n == 0 && CarParts.Find(mf) != null) bad.Add($"of {CarParts.Find(mf).Renderers.Count()} renderers {CarParts.Find(mf).Renderers.Count(r => r.enabled)} drawn, {CarParts.Find(mf).Renderers.Count(r => r.sharedMaterial == body.sharedMaterial)} in the body's material; {CrashBody.Tell(mf)}, wears {mf.sharedMesh.name}");
                    body.GetPropertyBlock(a);
                    Check(bad.Count == 0 && n >= least && Mathf.Abs(g - want) < 0.006f, $"{when}: {n} panels, each as its body", $"body's shine {g:0.000}, the car's {want:0.000}, lamps {a.GetFloat("_RunningLights"):0.0}, brake {a.GetFloat("_Brake"):0.0}, {car.speedKmh:0.0} km/h, {(CarParts.Find(mf) == null ? "no part open" : "asked open " + CarParts.MaskOf(mf))}{(bad.Count > 0 ? ";" + string.Join("; ", bad.Take(4)) : "")}");
                }
                bool doors = def.openingParts.Any(o => o.name.StartsWith("Door"));      // (the cabin behind them, CarParts.Cabin.cs)
                if (doors)
                {
                    // (with, with, without: the short run. PSX_ENG_TURNS=11: a drive's first seconds have long frames of their own, so
                    // once without to warm up, then in turns)
                    // (what stands behind a door is made while it is shut: a place where it can open asks for it)
                    CarParts.DashMainMs = CarParts.LiningMainMs = CarParts.SeatMs = 0; CarEngineBay.Preload(mf, def); int frames = 0;
                    for (float t = 0f; t < 20f && mf.TryGetComponent(out CabinWarm warm) && warm.enabled; t += Time.unscaledDeltaTime, frames++) yield return null;
                    Check(CarParts.CabinReady(mf, def), $"the cabin was made before a door moved, in {frames} frames", $"longest step of the game's own thread: lining {CarParts.LiningMainMs:0.0} ms, seat {CarParts.SeatMs:0.0} ms, dash {CarParts.DashMainMs:0.0} ms (its work beside the game {CarParts.DashMs:0} ms, {CarParts.DashTris} triangles)");
                    int turns = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_ENG_TURNS"), out var asked) ? asked : 3;
                    var with = new List<float>(); var bare = new List<float>(); string first = "";
                    for (int turn = 0; turn < turns; turn++)
                    {
                        bool on = turns > 3 ? turn % 2 == 1 : turn < 2; int firstOn = turns > 3 ? 1 : 0;
                        CarParts.Lining = CarParts.Seats = CarParts.Dash = on; yield return For(0.5f); longest = 0f;
                        CarParts.Set(mf, def, CarParts.DoorL); yield return For(1.2f);
                        if (turn > 0 || turns <= 3) (on ? with : bare).Add(longest * 1000f);
                        if (turn == firstOn) first = $"{longest * 1000f:0.0} ms, of it the lining {CarParts.LiningMainMs:0.0} ms in the game ({CarParts.LiningMs:0.0} ms beside it) and the seat's mesh {CarParts.SeatMs:0.0} ms, once";
                        if (turn == firstOn)
                        {
                            for (float t = 0f; t < 5f && !CabinCheck.Right(mf, true); t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
                            Check(CabinCheck.Right(mf, true), "the left door open: the cabin lined, its seats in", CabinCheck.State(mf));
                        }
                        CarParts.Set(mf, def, 0); yield return For(1.2f);
                        if (turn < 2) Check(CarParts.Find(mf) == null, "shut: lining and seats gone", CabinCheck.State(mf));
                    }
                    string all(List<float> l) => string.Join(", ", l.Select(x => $"{x:0}")); float middle(List<float> l) => l.Count == 0 ? 0f : l.OrderBy(x => x).ElementAt(l.Count / 2);
                    CrashPlayCheck.Note($"a door opened, longest frame (editor, no picture), in turns: with lining, seats and dash {all(with)} ms (middle {middle(with):0}), without {all(bare)} ms (middle {middle(bare):0}); the first with them: {first}");
                }
                CarParts.Lining = CarParts.Seats = CarParts.Dash = true;
                foreach (float paint in new[] { 100f, 50f, 3f })
                {
                    owned.paint = paint; yield return For(1.5f);
                    CarParts.Set(mf, def, CarParts.All); yield return For(1.2f);
                    if (doors) Check(CabinCheck.Right(mf, true), "everything open: the cabin lined, its seats in", CabinCheck.State(mf));
                    yield return See($"paint {paint:0}, opened after the shine was written", 3);
                    owned.paint = 75f; yield return For(1.5f); owned.paint = paint; yield return For(1.5f);
                    yield return See($"paint {paint:0}, opened before the shine was written", 3);
                    CarParts.Set(mf, def, 0); yield return For(1.2f);
                    Check(CarParts.Find(mf) == null, "shut: no panels, the car as always");
                }
                // a real wall at 65 km/h, to look at only (the drive goes on)
                bool hurt = CrashFates.InjuryOn; CrashFates.InjuryOn = false; s.damageVisualOnly = true;
                var stuck = car.GetComponentInChildren<StuckRecovery>(true); if (stuck != null) stuck.enabled = false;
                var resp = car.GetComponent<CollisionResponder>(); resp.Damage = null; resp.Ledger = null; resp.ResetDamage(); CrashStopGap.Arm(car);
                owned.paint = 50f; yield return For(1.5f);
                var strip = new GameObject("Strip") { layer = car.roadLayer }; strip.transform.position = new Vector3(0f, 4000f, 0f); strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
                for (int go = 0, times = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_ENG_CRASHES"), out var many) ? many : 1; go < times; go++)
                {
                owned.paint = 50f; yield return For(1.5f);
                var at = new Vector3(-600f, 4001.6f, 0f); var wall = new GameObject("Wall"); wall.transform.position = at + new Vector3(0f, 0.6f, 24f); wall.AddComponent<BoxCollider>().size = new Vector3(6f, 2.4f, 1f);
                car.TeleportTo(at, Quaternion.identity); yield return For(0.3f);
                still = false; car.SetRolling(18f); hold = 18f;
                for (float t = 0f; t < 4f && resp.Damage.incidents.Count == 0; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                StartFollow(mf);
                hold = 0f; yield return For(2.5f); still = true;
                for (float t = 0f; t < 20f && CarParts.Find(mf) == null; t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
                // (the bent open body is worked out beside the game: until it is there the car keeps its bent, shut shape in view)
                for (double w0 = Time.realtimeSinceStartupAsDouble; drawnAt < 0.0 && Time.realtimeSinceStartupAsDouble - w0 < 20.0;) yield return null;
                yield return For(0.5f);
                var cp = CarParts.Find(mf);
                yield return See($"65 km/h into a wall (hanging {(cp != null ? cp.Hanging : 0)}, gone {(cp != null ? cp.Gone : 0)})", 1);
                foreach (var d in FindObjectsByType<CrashDebris>(FindObjectsSortMode.None))
                {
                    var r = d.GetComponent<Renderer>(); float g = Gloss(r); r.GetPropertyBlock(b);
                    Check(Mathf.Abs(g - Gloss(body)) < 0.006f && b.GetFloat("_RunningLights") == 0f && b.GetFloat("_PSXCabinOwn") == 0f, $"{d.name} on the road: the car's shine, its lamps dead", $"{g:0.000}, lamps {b.GetFloat("_RunningLights"):0.0}");
                }
                Check(drawnAt >= 0.0 && drawnAt - gaveAt < 2.0 && left == 0, "the panels come into view soon after one gave way, and stay", string.Join(" | ", story)); followed = null;
                if (doors)
                {
                    CarParts.Set(mf, def, CarParts.DoorL | CarParts.DoorR); yield return For(1.5f);
                    var lr = CarParts.Find(mf)?.Renderers.FirstOrDefault(r => r.name == "CabinLining");
                    Check(CabinCheck.Right(mf, true, dashMayGo: true) && lr.GetComponent<MeshFilter>().sharedMesh.name.EndsWith("_bent"), "the crashed car's doors open: lined from the bent body, its seats in", $"{CabinCheck.State(mf)}, {CarParts.LiningMs:0.0} ms beside the game, {CarParts.LiningMainMs:0.0} ms in it (editor)");
                    CarParts.Set(mf, def, 0); yield return For(1.2f);
                }
                // mended
                Destroy(wall); resp.Damage = null; resp.Ledger = null; resp.ResetDamage(); CrashStopGap.Arm(car); owned.paint = 100f;
                yield return For(2.5f);
                Check(CarParts.Find(mf) == null && CrashBody.VersionOf(mf) == 0, "repaired: the straight, shut body again", CrashBody.Tell(mf));
                }
                CarParts.Set(mf, def, CarParts.All); yield return For(1.2f);
                yield return See("repaired, everything opened", 3);
                if (doors) Check(CabinCheck.Right(mf, true), "repaired: the cabin lined, its seats in", CabinCheck.State(mf));
                // the driver's own view: his cockpit alone, nothing of the cabin that stands behind the doors
                var ci = car.GetComponentInChildren<CockpitInterior>(true); Check(ci != null, "there is a cockpit to look from");
                if (doors && ci != null)
                {
                    bool up = ci.gameObject.activeSelf; ci.Refit(); ci.Show(true, true); ci.HideShell(true);
                    var cabin = mf.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "CabinLining" || r.name.StartsWith("Seat_") || r.name == "Dash").ToList();
                    Check(cabin.Count == 4 && cabin.All(r => r.enabled && r.forceRenderingOff), "from the driver's seat, everything open: lining, seats and dash are not drawn", string.Join(", ", cabin.Select(r => $"{r.name} {(r.forceRenderingOff ? "hidden" : "DRAWN")}")));
                    ci.HideShell(false); ci.Show(up, up);
                    Check(cabin.All(r => !r.forceRenderingOff), "from outside again: all four drawn", CabinCheck.State(mf));
                }
                var open = CarParts.Find(mf); var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 1000; i++) CarParts.LookOf(body); sw.Stop();
                CrashPlayCheck.Note($"what it costs a frame, a car with everything open: {sw.Elapsed.TotalMilliseconds:0.0} us a time (editor), twice a frame");
                CrashFates.InjuryOn = hurt;
            }
        }
    }
}

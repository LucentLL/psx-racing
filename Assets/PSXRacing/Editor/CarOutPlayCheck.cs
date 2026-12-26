using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// 12-25, after the owner's first race of PC143 (run through CrashPlayCheck.Run):
    ///   PSX_CAR_OUT_CHECK=1    THE CAR IS OUT (CarOut): a wrecked car is not set back by the key nor by the timer; the notice
    ///                          and the pause menu say so and lead to the tow; the log's [Hit] line; what a step of the book costs.
    ///   PSX_CAR_OUT_CHECK=stop ONLY SPEED REALLY LOST ENDS A RACE (DamageRules.RealStopOn): square into a wall, a tree, a
    ///                          loose car, another car head-on; at an angle along a smooth rail, a rail with posts and rock.
    ///                          One line per hit: ends the race before | after. (coordinator, 12-25 15:4x)
    ///   PSX_CAR_OUT_CHECK=fly  Is he thrown up by a car that stands still? (Fly)
    /// With a graphics device it also takes pictures of the screen as he sees it (Screenshots/carout).
    /// </summary>
    public class CarOutPlayCheckRunner : MonoBehaviour
    {
        const float Mph = 0.44704f;
        CarController car; CollisionResponder resp; Rigidbody rb; StuckRecovery stuck;
        float surfaceY, zNext = -14000f, brake;
        Vector3 half = new Vector3(0.88f, 0.65f, 2.15f);
        readonly List<GameObject> props = new List<GameObject>();
        readonly List<string> told = new List<string>();
        string shots;

        static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
        static void Note(string what) => CrashPlayCheck.Note(what);
        /// <summary>The FAILs that hang on a die (the subframe, the knuckle) stay out: only the line itself is judged.</summary>
        static float[] High() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.95f; return d; }

        void Update() => CrashPlayCheck.Unseen();

        void FixedUpdate()
        {
            if (car == null || rb == null) return;
            car.throttleInput = 0f; car.brakeInput = brake; car.steerInput = 0f; car.handbrakeInput = false;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            shots = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "carout");
            Directory.CreateDirectory(shots);
            bool stopWas = DamageRules.RealStopOn, outWas = CarOut.On, hurtWas = CrashFates.InjuryOn;
            CrashFates.InjuryOn = false;   // (the car is judged here, not the driver: out cold he presses nothing)
            CarHits.Told += told.Add;
            Application.logMessageReceived += Heard;
            yield return Guarded(Body());
            CarHits.Told -= told.Add;
            Application.logMessageReceived -= Heard;
            DamageRules.RealStopOn = stopWas; CarOut.On = outWas; CrashFates.InjuryOn = hurtWas;
            foreach (var p in props) if (p != null) Destroy(p);
            Time.timeScale = 1f;
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        readonly List<string> backs = new List<string>();
        void Heard(string s, string stack, LogType t) { if (s.Contains("put back on the road")) backs.Add(s); }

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

        IEnumerator Fixed(float seconds)
        {
            int n = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (int i = 0; i < n; i++) yield return new WaitForFixedUpdate();
        }

        float spaceZ = 400f;
        Vector3 NextStart() { if (zNext > 13500f) zNext = -14000f; var at = new Vector3(-600f, surfaceY + 0.6f, zNext); zNext += spaceZ; return at; }      // (the strip is 30 km long)

        GameObject Prop(string name, Vector3 at, Quaternion rot) { var go = new GameObject(name); go.transform.SetPositionAndRotation(at, rot); props.Add(go); return go; }

        DamageLedger Fresh()
        {
            if (resp.Damage != null) resp.Damage.Flush();
            resp.Damage = null; resp.Ledger = null;
            resp.ResetDamage();
            car.faultAccelMult = 1f;
            RaceManager.Instance.ReinstatePlayer();
            CrashStopGap.Arm(car);
            var L = resp.Damage;
            if (L != null) L.DrawOverride = High;
            return L;
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 25; i++) yield return null;
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            Check(car != null, "there is a player car");
            if (car == null) yield break;
            resp = car.GetComponent<CollisionResponder>(); rb = car.GetComponent<Rigidbody>(); stuck = car.GetComponentInChildren<StuckRecovery>(true);
            var box = car.GetComponent<BoxCollider>(); if (box != null) half = box.size * 0.5f;
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            car.manualMode = false;
            var strip = Prop("Strip", new Vector3(0f, 4000f, 0f), Quaternion.identity);
            strip.layer = car.roadLayer; strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            surfaceY = 4001f;
            var s = LifeSimManager.State;
            var spec = CarCatalog.Get(RaceHandoff.CarSpecId) ?? CarCatalog.All[0];
            var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "carout#play"; owned.faults.Clear(); owned.carHP = owned.paint = owned.radiator = 80f;
            s.activeCar = owned.id; RaceHandoff.CarId = owned.id;
            foreach (var p in DamageBank.Files()) File.Delete(p);
            float w = 0f; while (rm.State != RaceManager.RaceState.Racing && w < 15f) { w += Time.deltaTime; yield return null; }
            Note("car " + spec.name + ", " + rb.mass.ToString("0") + " kg, " + (half.x * 2f).ToString("0.00") + " x " + (half.z * 2f).ToString("0.00") + " m; race " + rm.State + "; step " + Time.fixedDeltaTime.ToString("0.0000") + " s");
            Check(resp.Hits != null, "the car keeps its book of hits");
            if (System.Environment.GetEnvironmentVariable("PSX_CAR_OUT_CHECK") == "stop") { yield return Sit(); yield return StopTable(); yield break; }
            if (System.Environment.GetEnvironmentVariable("PSX_CAR_OUT_CHECK") == "fly") { yield return Sit(); yield return Fly(); yield break; }
            yield return Out();
        }

        // ================= the car is out =================
        IEnumerator Into(string name, float mps, float ahead)
        {
            var at = NextStart();
            var wall = Prop(name, at + new Vector3(0f, 0.6f, ahead), Quaternion.identity);
            wall.transform.SetParent(Prop("Set_" + name, at, Quaternion.identity).transform, true);
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 2.4f, 1f);
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.3f);
            car.SetRolling(mps);
            yield return Fixed((ahead - half.z) / mps + 1.2f);
        }

        static string Center() { var h = Object.FindAnyObjectByType<RaceHUD>(); return h != null && h.centerText != null ? h.centerText.text : null; }

        IEnumerator Out()
        {
            var s = LifeSimManager.State; s.debugMode = true;
            var rm = RaceManager.Instance;
            var pm = Object.FindAnyObjectByType<PauseMenu>();
            Check(pm != null, "the race has its pause menu");
            Rows(pm, out var built, out _, true);
            Check(built.Any(r => r.text.Contains("RESET CAR")), "a sound car's menu has the RESET CAR row", string.Join(" | ", built.Select(r => r.text)));
            DamageRules.RealStopOn = true;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = true;
            Fresh();
            Check(!CarOut.Is(car) && CarOut.Notice(car) == null && !CarOut.Ask(car) && !PauseMenu.IsOpen, "a sound car is not out: the reset is an ordinary one");

            told.Clear();
            yield return Into("WallOut", 50f * Mph + 12f, 40f);
            var L = resp.Damage;
            Check(L != null && L.Failed == DamageRules.FailHit && CarOut.Is(car) && rm.PlayerOut, "square into a wall: the car is out, the race goes on without it",
                  L != null ? DamageRules.FailName(L.Failed) + ", lost at most " + resp.Hits.LostMost.ToString("0.0") + " m/s" : "no ledger");
            for (int i = 0; i < 5; i++) yield return null;
            Check(told.Count == 0, "nothing written in the moment of the hit", told.Count);
            string say = Center();
            Check(say != null && say.StartsWith("RACE OVER, THE CAR IS WRECKED") && say.Contains("TOWED HOME") && !say.Contains("STUCK") && !say.Contains("ESC"), "the notice says it, and what to press", say?.Replace('\n', '/'));
            Shoot("notice");

            // the timer: a dead car against the wall, foot on the brake, for longer than any of the watchdog's limits
            int tp = car.TeleportCount;
            Vector3 stood = car.transform.position;
            brake = 0.5f; yield return Fixed(14f); brake = 0f;
            Check(car.TeleportCount == tp && (car.transform.position - stood).magnitude < 3f && (stuck == null || stuck.Prompt == null),
                  "14 s against the wall: the timer leaves it there and says nothing", "teleports " + (car.TeleportCount - tp) + ", prompt " + (stuck != null ? stuck.Prompt : "-"));
            for (float w = 0f; told.Count == 0 && w < 10f; w += 0.5f) { brake = 0.5f; yield return Fixed(0.5f); } brake = 0f;   // (still leaning on the wall: 20 s at the latest)
            Check(told.Any(l => l.StartsWith("[Hit] player") && l.Contains("'WallOut' of 'Set_WallOut'") && l.Contains("race over: yes")), "the log names the wall and its parent, and that it ended the race",
                  told.Count > 0 ? string.Join(" || ", told) : "nothing written");

            // the key
            Check(CarOut.Ask(car) && PauseMenu.IsOpen && car.TeleportCount == tp, "the reset key brings up the menu and moves nothing");
            for (int i = 0; i < 4; i++) yield return null;
            Rows(pm, out var on, out string title);
            var sel = EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>() : null;
            Check(title == "RACE OVER, THE CAR IS WRECKED", "its title says it", title);
            Check(!on.Any(r => r.text.Contains("RESET CAR")) && on.Any(r => r.text == "TOW CAR HOME"), "it offers the tow and no reset", string.Join(" | ", on.Select(r => r.text)));
            Check(sel != null && sel.text == "TOW CAR HOME", "the cursor stands on the tow", sel != null ? sel.text : "nothing selected");
            Walk(on);
            Even(on, "with the reset row away the rows stand evenly");
            Shoot("menu");
            pm.ToolOpen(false);
            yield return null;

            // the bench puts the car right: everything as before
            Fresh();
            pm.ToolOpen(true);
            for (int i = 0; i < 4; i++) yield return null;
            Rows(pm, out on, out title);
            Check(!CarOut.Is(car) && title == "PAUSED" && on.Any(r => r.text.Contains("RESET CAR")), "put right again: PAUSED, and the reset is back", title + ": " + string.Join(" | ", on.Select(r => r.text)));
            Even(on, "and the rows stand where they stood");
            Walk(on);
            pm.ToolOpen(false);
            yield return null;

            // a career that is no debug one: the truck; and a seized engine
            s.debugMode = false;
            yield return Into("WallStrict", 25f, 40f);
            string strict = CarOut.Notice(car);
            Check(CarOut.Is(car) && strict != null && strict.Contains("TO CALL A TOW TRUCK") && CareerDrive.NeedsTow(car), "a career: the notice sends for the truck", strict?.Replace('\n', '/'));
            s.debugMode = true;
            Fresh();
            var temp = car.GetComponent<EngineTemp>();
            if (temp != null)
            {
                temp.Seize("the check");
                string eng = CarOut.Notice(car);
                Check(CarOut.Is(car) && eng != null && eng.StartsWith("THE ENGINE HAS LET GO"), "a seized engine is out too, and the race is not called over: it may roll home", eng?.Replace('\n', '/'));
                temp.StartCold(20f);
            }

            // PSX_CAR_OUT=0: today's
            CarOut.On = false;
            Fresh();
            yield return Into("WallOld", 25f, 40f);
            tp = car.TeleportCount; backs.Clear();
            brake = 0.5f; yield return Fixed(14f); brake = 0f;
            Check(car.TeleportCount > tp && backs.Any(b => b.Contains("the timer")), "switched off: the timer sets the dead car back, and the log says it was the timer", backs.Count > 0 ? backs[0] : "not set back");
            CarOut.On = true;

            // the flight
            Fresh(); told.Clear();
            car.TeleportTo(NextStart() + Vector3.up * 3f, Quaternion.identity);
            yield return Fixed(3f);
            CarHits.WriteAll();
            Check(told.Any(l => l.StartsWith("[CarAir]")), "a 3 m fall is a flight in the log", told.Count > 0 ? string.Join(" || ", told) : "nothing written");

            // what it costs: a step of a car on its wheels, nothing booked
            car.TeleportTo(NextStart(), Quaternion.identity); yield return Fixed(1f);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 100000; i++) resp.Hits.Step();
            double ns = sw.Elapsed.TotalMilliseconds * 10.0;
            sw.Restart(); for (int i = 0; i < 100000; i++) CarHits.Late(); double late = sw.Elapsed.TotalMilliseconds * 10.0;
            sw.Restart(); for (int i = 0; i < 100000; i++) CarOut.Notice(car); double notice = sw.Elapsed.TotalMilliseconds * 10.0;
            Note("cost in the editor: a step " + ns.ToString("0") + " ns a car, a frame " + late.ToString("0") + " ns, the notice's question " + notice.ToString("0") + " ns");
            Check(ns < 5000 && late < 1000 && notice < 5000, "no cost in normal driving (under 5 microseconds)");
        }

        static void Rows(PauseMenu pm, out List<Text> on, out string title, bool hidden = false)
        {
            on = new List<Text>(); title = null;
            foreach (var t in pm.GetComponentsInChildren<Text>(hidden)) if (t.name == "Title") title = t.text;
            foreach (var b in pm.GetComponentsInChildren<Button>(hidden)) if (b.transform.parent.name == "Panel") { var t = b.GetComponentInChildren<Text>(hidden); if (t != null) on.Add(t); }
        }

        /// <summary>DOWN from every row reaches every row and nothing else (a pad's way round).</summary>
        static void Walk(List<Text> on)
        {
            var all = on.Select(t => t.GetComponentInParent<Selectable>()).ToList();
            var cur = all[0]; var seen = new HashSet<Selectable>();
            for (int i = 0; i < 20 && cur != null && seen.Add(cur); i++) cur = cur.navigation.mode == Navigation.Mode.Explicit ? cur.navigation.selectOnDown : cur.FindSelectableOnDown();
            Check(all.All(seen.Contains) && seen.All(b => b.gameObject.activeInHierarchy), "a pad walks every row and no hidden one", seen.Count + " of " + all.Count);
        }

        static void Even(List<Text> on, string what)
        {
            var y = on.Select(t => ((RectTransform)t.GetComponentInParent<Button>().transform).anchoredPosition.y).OrderByDescending(v => v).ToList();
            var gaps = Enumerable.Range(1, y.Count - 1).Select(i => y[i - 1] - y[i]).ToList();
            Check(gaps.All(g => Mathf.Abs(g - 52f) < 0.5f), what, string.Join(" ", y.Select(v => v.ToString("0"))));
        }

        /// <summary>The whole screen as he sees it, every canvas in it.</summary>
        void Shoot(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cam = Camera.main; if (cam == null) return;
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24); var was = cam.targetTexture;
            var moved = new List<(Canvas c, RenderMode m, Camera w, float d)>();
            cam.targetTexture = rt;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay))
            { moved.Add((c, c.renderMode, c.worldCamera, c.planeDistance)); c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = was;
            foreach (var (c, m, w, d) in moved) { c.renderMode = m; c.worldCamera = w; c.planeDistance = d; }
            string path = Path.Combine(shots, "carout_" + name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Note("picture " + path);
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        // ================= the real stop =================
        struct Row { public string what, before, after; public float mph, deg, lost, dv, closing, v1, sub0, sub1, knu0, knu1, air; }

        // 12-25, 22:20: every run before this one put the car down 0.6 m over the road and it met the thing still falling: at 115 mph half
        // a metre up, over a parked car's bonnet and near the top of a rail. It is stood on its springs once, and starts from there.
        float ride;
        IEnumerator Sit()
        {
            Fresh();
            car.TeleportTo(NextStart(), Quaternion.identity);
            brake = 1f; yield return Fixed(3f); brake = 0f;
            ride = car.transform.position.y;
            Check(car.wheelContacts.All(w => w.grounded) && Mathf.Abs(rb.linearVelocity.y) < 0.05f, "the car stands on its springs before the first hit", "origin " + (ride - surfaceY).ToString("0.00") + " m over the road");
        }

        /// <summary>On its springs and rolling, a quarter of a second short of `at`.</summary>
        IEnumerator Roll(Vector3 at, float deg, float v)
        {
            var rot = Quaternion.Euler(0f, deg, 0f);
            var from = at - rot * Vector3.forward * (v * RunUp); from.y = ride;
            car.TeleportTo(from, rot);
            yield return Fixed(0.1f);
            from.y = car.transform.position.y;
            car.TeleportTo(from, rot);
            car.SetRolling(v);
        }
        const float RunUp = 0.25f;

        IEnumerator One(string what, float mph, float deg, System.Action<Vector3> build, List<Row> table, bool rowOn = false, float shift = 0f)
        {
            float v = mph * Mph;
            var at = NextStart();
            int n0 = props.Count;
            build(at);
            Physics.SyncTransforms();
            DamageRules.RealStopOn = rowOn;
            var L = Fresh();
            var ahead = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
            yield return Roll(at - ahead * (shift * v * Time.fixedDeltaTime), deg, v);
            float most0 = 0f; bool met = false; var r = new Row { what = what, mph = mph, deg = deg };
            for (float t = 0f; t < 1.6f + RunUp; t += Time.fixedDeltaTime)
            {
                if (!met) { r.air = car.transform.position.y - ride; rb.linearVelocity = ahead * v + Vector3.up * rb.linearVelocity.y; }      // (how high it hung when it met the thing; its full speed until then: rolling free 40 mph had become 38)
                yield return new WaitForFixedUpdate(); most0 = Mathf.Max(most0, resp.Hits.LostNow); met |= most0 > 0.2f;
            }
            r.lost = most0; r.v1 = rb.linearVelocity.magnitude;
            var hits = L != null ? L.incidents.Where(i => i.kind == DamageModel.KHit).ToList() : new List<Incident>();
            foreach (var i in hits) { r.dv = Mathf.Max(r.dv, i.dv); r.closing = Mathf.Max(r.closing, i.closing); }
            DamageRules.RealStopOn = false; r.before = hits.Any(i => DamageRules.FailOf(i) == DamageRules.FailHit) ? "ENDS" : "goes on"; Odds(hits, out r.sub0, out r.knu0);
            DamageRules.RealStopOn = true; r.after = hits.Any(i => DamageRules.FailOf(i) == DamageRules.FailHit) ? "ENDS" : "goes on"; Odds(hits, out r.sub1, out r.knu1);
            table.Add(r);
            Debug.Log("[StopTable] " + Line(r));      // (at once: a run that is cut short still leaves its rows)
            for (int i = n0; i < props.Count; i++) if (props[i] != null) Destroy(props[i]);
            yield return null;
        }

        /// <summary>Of 100 such hits, how many end it by the subframe and by the knuckle (each hit in the ledger rolls its own die).</summary>
        static void Odds(List<Incident> hits, out float sub, out float knu)
        {
            float s = 1f, k = 1f;
            foreach (var i in hits)
            {
                var was = i.draws; var d = High(); d[DamageRules.FailDie] = 0f; i.draws = d;
                int f = DamageRules.FailOf(i); i.draws = was;
                if (f == DamageRules.FailSubframe) s *= 1f - DamageRules.SubframeP; else if (f == DamageRules.FailKnuckle) k *= 1f - DamageRules.KnuckleP;
            }
            sub = 100f * (1f - s); knu = 100f * (1f - k);
        }

        /// <summary>The coordinator, 12-25 22:06: a car thrown 40 ft up by going into another car - only the test's car, or the game's too, when that car
        /// stands still? As the game builds them: traffic at a light (TrafficSystem / CityTraffic: the box 22 cm off the road, no weight, swept), the
        /// same car once it is a wreck (box to the road, weight), a car parked for good (a solid without a body). Each at four speeds, straight, off to
        /// one side and by the corner, at four places within one step. "by the old test" is the control: the box and the hanging start of 22:04.</summary>
        IEnumerator Fly()
        {
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>(); if (temp != null) temp.enabled = false;
            spaceZ = 170f;
            var bad = new List<string>(); var badAir = new List<string>();
            string[] kinds = { "standing at a light", "a wreck", "parked for good" };
            foreach (string kind in kinds)
                foreach (float mph in new[] { 60f, 90f, 115f, 150f })
                    foreach (float side in new[] { 0f, 0.6f, 1.3f }) yield return FlyRow(kind, mph, side, 0f, bad);
            Check(bad.Count == 0, "no car that stands as the game's do throws him up (6 m/s, about 6 ft): 36 rows of four hits", string.Join("; ", bad));
            // and when he comes through the air, over a curb or a crest (the control above did: 24 ft)
            foreach (string kind in kinds)
                foreach (float air in new[] { 0.2f, 0.4f, 0.6f, 0.8f })
                    foreach (float mph in new[] { 40f, 60f, 115f }) yield return FlyRow(kind, mph, 0f, air, badAir);
            Check(badAir.Count == 0, "nor when he comes through the air, 0.2 to 0.8 m up: 36 rows of four hits", string.Join("; ", badAir));
            var ctl = new List<string>(); yield return FlyRow("by the old test", 115f, 0f, 0.6f, ctl);
            Check(ctl.Count > 0, "the control: hanging and the other car not swept, the old test's flight comes back", string.Join("; ", ctl));
        }

        /// <summary>Four hits a quarter of a step apart; more than 6 m/s upwards goes into `bad`. air: how far over its ride height it meets the car.</summary>
        IEnumerator FlyRow(string kind, float mph, float side, float air, List<string> bad)
        {
            float v = mph * Mph, up = 0f, high = 0f, spin = 0f, low = kind == "standing at a light" ? 0.22f : 0.05f, top = 1.38f; int n = 0, thrown = 0;
            for (int k = 0; k < 4; k++)
            {
                var at = NextStart(); int n0 = props.Count;
                var go = Prop("StandingCar", new Vector3(at.x + side, surfaceY, at.z + half.z + 5.2f + v * Time.fixedDeltaTime * k * 0.25f), Quaternion.identity); go.layer = 2;
                var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, (low + top) * 0.5f, 0f); b.size = new Vector3(1.75f, top - low, 4.4f);
                if (kind != "parked for good")
                {
                    var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.useGravity = kind != "standing at a light"; r.interpolation = RigidbodyInterpolation.Interpolate;
                    if (kind != "by the old test") r.collisionDetectionMode = CarController.TrafficSweep;
                }
                Physics.SyncTransforms();
                Fresh();
                yield return Roll(at, 0f, v);
                if (air > 0f) { car.TeleportTo(new Vector3(at.x, ride + air, at.z), Quaternion.identity); car.SetRolling(v); }
                float most = 0f, h = 0f; bool met = false;
                for (float t = 0f; t < 1.1f; t += Time.fixedDeltaTime)
                {
                    if (!met) rb.linearVelocity = new Vector3(0f, air > 0f ? 0f : rb.linearVelocity.y, v);
                    yield return new WaitForFixedUpdate();
                    met |= resp.Hits.LostNow > 0.2f;
                    if (!met) continue;
                    most = Mathf.Max(most, rb.linearVelocity.y); h = Mathf.Max(h, car.transform.position.y - ride - air); spin = Mathf.Max(spin, rb.angularVelocity.magnitude * Mathf.Rad2Deg);
                }
                n++; up = Mathf.Max(up, most); high = Mathf.Max(high, Mathf.Max(h, most * most / 19.62f));
                if (most > 6f) thrown++;
                for (int i = n0; i < props.Count; i++) if (props[i] != null) Destroy(props[i]);
                yield return null;
            }
            string line = $"{kind,-19} | {mph,3:0} mph | {side:0.0} m to the side | he comes {air:0.0} m up | thrown {thrown} of {n} | fastest up {up,4:0.0} m/s | highest about {high * 3.28f,3:0} ft | spin {spin,4:0} deg/s";
            Note(line); Debug.Log("[FlyTable] " + line);
            if (thrown > 0) bad.Add(kind + " " + mph + " mph, " + side + " m to the side, " + air + " m up: " + thrown + " of " + n + ", " + (high * 3.28f).ToString("0") + " ft");
        }

        /// <summary>A wall along the road (its face at x = 0 of the object, towards -x): smooth, or rough like the rock faces.</summary>
        static Mesh Face(float length, float rough)
        {
            var rng = new System.Random(7); float N() => (float)rng.NextDouble() * 2f - 1f;
            int cols = Mathf.CeilToInt(length / 1.25f) + 1; float[] ys = { -0.5f, 0.3f, 0.8f, 1.4f, 2.4f };
            if (rough <= 0f) ys = new[] { -0.2f, 0.35f, 0.75f, 1.1f };
            var v = new List<Vector3>(); var tr = new List<int>();
            for (int i = 0; i < cols; i++) for (int k = 0; k < ys.Length; k++) v.Add(new Vector3(rough * N(), ys[k], i * 1.25f));
            for (int i = 0; i + 1 < cols; i++) for (int k = 0; k + 1 < ys.Length; k++)
            {
                int a = i * ys.Length + k, b = a + 1, c = a + ys.Length, d = c + 1;
                tr.AddRange(new[] { a, c, b, b, c, d });
            }
            var m = new Mesh { vertices = v.ToArray(), triangles = tr.ToArray() };
            m.RecalculateNormals();
            if (m.normals[0].x > 0f) { tr.Reverse(); m.triangles = tr.ToArray(); m.RecalculateNormals(); }
            return m;
        }

        static string Line(Row r) => $"{r.what,-41} | {r.mph,3:0} | {r.deg,3:0} | {r.lost,4:0.0} ({r.lost / Mph,3:0}) | {r.dv,7:0.0} | {r.closing,7:0.0} | {r.v1 / Mph,11:0} | {r.before,-12} | {r.after,-7} | {r.sub0,24:0} | {r.sub1,5:0} | {r.knu0,23:0} | {r.knu1,5:0}";

        IEnumerator StopTable()
        {
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>(); if (temp != null) temp.enabled = false;
            var slick = new PhysicsMaterial("WallPhys") { dynamicFriction = 0.05f, staticFriction = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum };   // (the builder's, for walls and rails)
            var T = new List<Row>();
            float[] sp = { 30f, 40f, 60f, 115f };
            var free = new PhysicsMaterial("Free") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            void Loose(Vector3 at, float ahead, float mps, float kg, float aside = 0f, float yaw = 0f)
            {
                var go = Prop("LooseCar", at + new Vector3(aside, 0.1f, ahead), Quaternion.Euler(0f, yaw, 0f));
                var b = go.AddComponent<BoxCollider>(); b.size = new Vector3(1.75f, 1.3f, 4.4f); if (mps > 0f) b.sharedMaterial = free;      // (a bare box rubbed off half its speed before they met)
                var r = go.AddComponent<Rigidbody>(); r.mass = kg; r.collisionDetectionMode = CarController.TrafficSweep; r.interpolation = RigidbodyInterpolation.None; r.linearVelocity = new Vector3(0f, 0f, -mps);      // (looked for as the game's traffic is: without it 115 mph went into it unseen and the car flew 40 ft)
            }
            foreach (float m in sp) yield return One("square, wall", m, 0f, at => Prop("Wall", at + new Vector3(0f, 0.6f, half.z + 3f), Quaternion.identity).AddComponent<BoxCollider>().size = new Vector3(8f, 2.4f, 1f), T);
            foreach (float m in sp) yield return One("square, tree", m, 0f, at => { var c = Prop("Trunks", at + new Vector3(0f, 2f, half.z + 3f), Quaternion.identity).AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 6f; }, T);
            foreach (float m in sp) yield return One("tree at the corner of the nose", m, 0f, at => { var c = Prop("Trunks", at + new Vector3(half.x * 0.85f, 2f, half.z + 3f), Quaternion.identity).AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 6f; }, T);
            foreach (float m in sp) yield return One("square, parked car (1400 kg, loose)", m, 0f, at => Loose(at, half.z + 5.2f, 0f, 1400f), T);
            foreach (float m in new[] { 20f, 30f, 40f, 60f }) yield return One("head-on, another car, both at this speed", m, 0f, at => Loose(at, half.z + 8f + m * Mph * (0.5f + RunUp), m * Mph, rb.mass), T);
            // clipped, not met square: a car that stands there, by the corner of the nose or at an angle (12-26: where the two rules part in the game)
            foreach (float m in new[] { 45f, 60f, 80f })
            {
                foreach (float off in new[] { 0.9f, 1.3f, 1.6f })
                    yield return One("clipping a parked car, " + off.ToString("0.0") + " m aside", m, 0f, at => Loose(at, half.z + 5.2f, 0f, 1400f, off, 0f), T);
                foreach (float yaw in new[] { 30f, 45f })
                    yield return One("a parked car standing at " + yaw.ToString("0") + " deg, 1.0 m aside", m, 0f, at => Loose(at, half.z + 5.2f, 0f, 1400f, 1f, yaw), T);
            }
            foreach (float m in new[] { 60f, 115f })
                foreach (string kind in new[] { "smooth rail", "rail with posts", "rock" })
                    foreach (float deg in new[] { 10f, 16f, 20f, 30f })
                      for (int k5 = 0; k5 < 5; k5++)
                        yield return One(kind, m, deg, at =>
                        {
                            float a = deg * Mathf.Deg2Rad, reach = half.x * Mathf.Cos(a) + half.z * Mathf.Sin(a) + 1.2f;      // (its near front corner 1.2 m off the face)
                            var go = Prop(kind == "rock" ? "Rock" : "Rail", new Vector3(at.x + reach, surfaceY, at.z - 10f - k5 * 0.9f), Quaternion.identity);
                            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = Face(140f, kind == "rock" ? 0.22f : 0f); mc.sharedMaterial = slick;
                            if (kind == "rail with posts")
                                for (int k = 0; k < 36; k++)
                                {
                                    var post = Prop("RailPost", new Vector3(at.x + reach + 0.02f, surfaceY + 0.4f, at.z - 10f - k5 * 0.9f + k * 3.81f), Quaternion.identity).AddComponent<BoxCollider>();
                                    post.size = new Vector3(0.16f, 0.8f, 0.15f); post.sharedMaterial = slick;      // (6 cm proud of the rail)
                                }
                        }, T, false, k5 * 0.2f);      // (another place within the step, and another stone or post)
            Note("hit                                       | mph | deg | lost (mph) | delta-V | closing | after (mph) | stop: before | after   | subframe per 100: before | after | knuckle per 100: before | after");
            foreach (var r in T.Where(r => r.deg == 0f)) Note(Line(r));
            Note("glancing, five starts each                | mph | deg | lost (mph): least | most | after (mph): least | most | ends the race: before | after | only after | only before");
            foreach (var g in T.Where(r => r.deg > 0f).GroupBy(r => (r.what, r.mph, r.deg)))
                Note($"{g.Key.what,-41} | {g.Key.mph,3:0} | {g.Key.deg,3:0} | {g.Min(r => r.lost) / Mph,17:0} | {g.Max(r => r.lost) / Mph,4:0} | {g.Min(r => r.v1) / Mph,18:0} | {g.Max(r => r.v1) / Mph,4:0} | " +
                     $"{g.Count(r => r.before == "ENDS"),15} of {g.Count()} | {g.Count(r => r.after == "ENDS")} of {g.Count()} | {g.Count(r => r.after == "ENDS" && r.before != "ENDS"),10} | {g.Count(r => r.after != "ENDS" && r.before == "ENDS"),11}" +
                     $" | subframe {g.Average(r => r.sub0):0} | {g.Average(r => r.sub1):0} | knuckle {g.Average(r => r.knu0):0} | {g.Average(r => r.knu1):0}");
            foreach (var r in T.Where(r => r.after == "ENDS" && r.before != "ENDS")) Note("ends only by the new rule: " + Line(r));
            Check(T.All(r => Mathf.Abs(r.air) < 0.1f), "every hit is met on the ground", "at most " + T.Max(r => Mathf.Abs(r.air)).ToString("0.00") + " m off it");
            // (a tree at the corner of the nose at 40 mph is on the line itself: the car loses 35 to 39 mph and spins, the race ends at 38)
            Check(T.Where(r => (r.what == "square, wall" || r.what == "square, tree" || (r.what.Contains("tree") && r.mph > 40f)) && r.mph >= 40f).All(r => r.after == "ENDS"), "no square hit into a wall or a tree at 40 mph or more slips through");
            Check(T.Where(r => r.what.StartsWith("head-on") && r.mph >= 40f).All(r => r.after == "ENDS"), "nor another car coming at us, both at 40 mph or more");
            Check(T.All(r => r.after == "goes on" || r.before == "ENDS"), "the new rule ends no race that the old one did not", T.Count(r => r.after == "ENDS" && r.before != "ENDS") + " of " + T.Count + " do");
            float End(string line, float sub, float knu) => line == "ENDS" ? 100f : 100f - (100f - sub) * (100f - knu) / 100f;
            var worse = T.Where(r => End(r.after, r.sub1, r.knu1) > End(r.before, r.sub0, r.knu0) + 0.1f).ToList();
            foreach (var r in worse) Note("likelier over than before: " + Line(r));
            Check(worse.Count == 0, "with the subframe and the knuckle counted in, no hit is likelier to end the race than before", worse.Count + " of " + T.Count + " are; let off by the new rule: " + T.Count(r => r.before == "ENDS" && r.after != "ENDS"));

            // the dents: the same hit with the row OFF and ON
            var D = new List<Row>(); var show = new List<string>();
            foreach (bool on in new[] { false, true })
            {
                yield return One("dents", 60f, 0f, at => Prop("Wall", at + new Vector3(0f, 0.6f, half.z + 3f), Quaternion.identity).AddComponent<BoxCollider>().size = new Vector3(8f, 2.4f, 1f), D, on);
                show.Add(string.Join(" | ", resp.Damage.incidents.Select(i => DamageModel.ZoneName(i.zone) + " b" + i.band + " " + i.outcome + " " + (i.dents != null ? string.Join(",", i.dents.Select(d => d.depth.ToString("0.000"))) : "no dents"))));
            }
            Check(show[0] == show[1], "the same hit with the row OFF and ON: the same dents and the same parts", show[0] + (show[0] == show[1] ? "" : "   <>   " + show[1]));
        }
    }

    // Named as the file, so the file's MonoScript binds this class and the runner above has none (as VisualOnlyPlayCheck: without it
    // Unity takes the runner for an editor script and never adds it; the first three runs of 12-25 raced on without a single hit).
    public static class CarOutPlayCheck { }
}

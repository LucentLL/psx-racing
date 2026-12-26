using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DAMAGE: VISUAL ONLY in a running career race (VisualOnly; run through CrashPlayCheck.Run with PSX_VISUAL_ONLY_CHECK=1).
    /// In FULL and in VISUAL ONLY: the car is laid on its roof on the track (FULL: it stays there and the truck is due; VISUAL
    /// ONLY: it is set back on its wheels), and driven square into a wall at 65 km/h (FULL: a wreck; VISUAL ONLY: it drives on).
    /// </summary>
    public class VisualOnlyPlayCheckRunner : MonoBehaviour
    {
        CarController car;
        CollisionResponder resp;
        Rigidbody rb;
        StuckRecovery stuck;
        float zNext = -14000f;
        bool hold;
        float holdMps;

        static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
        static float[] Low() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; }

        void Update() => CrashPlayCheck.Unseen();

        void FixedUpdate()
        {
            if (car == null || rb == null) return;
            float vf = Vector3.Dot(rb.linearVelocity, car.transform.forward);
            car.throttleInput = hold ? Mathf.Clamp01(0.35f + (holdMps - vf) * 0.6f) : 0f;
            car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
            if (pushRight != 0f) rb.AddForce(car.transform.right * pushRight, ForceMode.Acceleration);
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return Guarded(Body());
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        /// <summary>Also what a part of the check throws ends it with a word (left to Unity it would stand still until the time was up).</summary>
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

        void Arm(bool visual)
        {
            LifeSimManager.State.damageVisualOnly = visual;
            resp.Damage = null; resp.Ledger = null; resp.ResetDamage();
            car.faultAccelMult = 1f; car.hitSteerPull = 0f;
            CrashStopGap.Arm(car);
            if (resp.Damage != null) resp.Damage.DrawOverride = Low;
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 25; i++) yield return null;
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            Check(car != null, "there is a player car");
            if (car == null) yield break;
            resp = car.GetComponent<CollisionResponder>(); rb = car.GetComponent<Rigidbody>(); stuck = car.GetComponentInChildren<StuckRecovery>(true);
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) input.enabled = false;
            var temp = car.GetComponent<EngineTemp>();
            if (temp != null) temp.enabled = false;
            car.manualMode = false;
            float w = 0f;
            while (rm.State != RaceManager.RaceState.Racing && w < 15f) { w += Time.deltaTime; yield return null; }
            var s = LifeSimManager.State;
            var spec = CarCatalog.Get(RaceHandoff.CarSpecId) ?? CarCatalog.All[0];
            var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "vo#play"; owned.faults.Clear();
            if (string.IsNullOrEmpty(s.playerName)) s.playerName = "VISUAL";      // (the menu's row belongs to a career that has begun)
            s.activeCar = owned.id; RaceHandoff.CarId = owned.id;
            Check(rm.State == RaceManager.RaceState.Racing && CareerDrive.Strict && stuck != null && stuck.enabled, "a career race under way, its watchdog on");
            Vector3 at = car.transform.position; Quaternion rot = car.transform.rotation;

            // ---- on its roof, on the track ----
            foreach (bool visual in new[] { false, true })
            {
                string say = visual ? "VISUAL ONLY: " : "FULL: ";
                Arm(visual);
                Check(resp.Damage != null && resp.Damage.Banks && resp.Damage.LookOnly == visual, say + "armed");
                car.TeleportTo(at + Vector3.up * 1.3f, rot * Quaternion.Euler(0f, 0f, 180f));
                yield return Fixed(0.2f);
                float t = 0f; bool saw = false; string prompt = ""; bool upright = false;
                while (t < 20f)
                {
                    t += Time.deltaTime;
                    if (!string.IsNullOrEmpty(stuck.Prompt)) { prompt = stuck.Prompt.Replace("\n", " / "); saw |= prompt.Contains("BACK ON ITS WHEELS"); }
                    if (visual && t > 1f && car.transform.up.y > 0.9f) { upright = true; break; }
                    if (!visual && t > 10f) break;
                    yield return null;
                }
                if (visual) Check(saw && upright && !stuck.Stranded && !CareerDrive.NeedsTow(car), say + "the car on its roof is set back on its wheels, no truck", $"{t:0.0} s, up {car.transform.up.y:0.00}, last prompt: {prompt}");
                else Check(!saw && car.transform.up.y < 0.25f && stuck.Stranded && CareerDrive.NeedsTow(car), say + "the car on its roof stays there and the truck is due, as before", $"up {car.transform.up.y:0.00}, prompt: {prompt}");
                car.TeleportTo(at, rot);
                yield return Fixed(1f);
            }

            // ---- a wall at 65 km/h, on the strip ----
            stuck.enabled = false;
            // (the car is judged by these two, not the driver: hurt he is taken home after 5 s and the car under test goes with the scene)
            bool hurtWas = CrashFates.InjuryOn;
            CrashFates.InjuryOn = false;
            var strip = new GameObject("DamageStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            {
                const string say = "VISUAL ONLY: ";      // (FULL's wall is the last thing SwitchInDrive does: a car that is out stops the clock with its menu)
                Arm(true);
                var L = resp.Damage;
                var p = new Vector3(-600f, 4001.6f, zNext); zNext += 400f;
                var wall = new GameObject("Wall"); wall.transform.position = p + new Vector3(0f, 0.6f, 24f);
                wall.AddComponent<BoxCollider>().size = new Vector3(6f, 2.4f, 1f);
                car.TeleportTo(p, Quaternion.identity);
                yield return Fixed(0.2f);
                car.SetRolling(18f); hold = true; holdMps = 18f;
                float t = 0f;
                while (t < 4f && L.incidents.Count == 0) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
                hold = false;
                yield return Fixed(1f);
                for (int i = 0; i < 20; i++) yield return null;
                var look = car.GetComponent<DamageLook>();
                string has = $"front {(look != null ? look.Now.zones.x : 0f):0.00}, lamps out {(look != null ? look.Now.lampOut : 0)}, glass {(look != null ? look.Now.lampGlass : 0)}, fail {L.Failed}, power {car.faultAccelMult:0.00}, pull {car.hitSteerPull:0.00}, rows " + string.Join(" ", L.incidents.SelectMany(i => i.outcome.rows).Select(r => r.id).Distinct());
                Object.Destroy(wall);
                car.TeleportTo(new Vector3(-600f, 4001.6f, zNext), Quaternion.identity); zNext += 400f;
                yield return Fixed(0.3f);
                hold = true; holdMps = 40f;
                yield return Fixed(3f);
                float v = rb.linearVelocity.magnitude; hold = false;
                Check(L.Failed == DamageRules.FailNone && !rm.PlayerOut && look != null && look.Now.zones.x > 0.3f && look.Now.lampOut == 0 && look.Now.lampGlass != 0 && car.hitSteerPull == 0f && car.faultAccelMult == 1f && v > 3f,
                                  say + "65 km/h into a wall: dented, the lamps' glass broken and lit, no pull; it drives on", has + $", then {v:0.0} m/s");
            }
            yield return SwitchInScrape();
            CrashFates.InjuryOn = hurtWas;
            yield return SwitchInDrive(rm);
            yield return BentAgain();
        }

        float pushRight;

        /// <summary>
        /// THE SWITCH IN THE MIDDLE OF A SCRAPE: along a barrier of 4 m pieces at 50 mph for 2.5 s, the menu's row turned half way.
        /// Two hits in the book, one real and one to look at, and the car's faults come from the first alone.
        /// </summary>
        IEnumerator SwitchInScrape()
        {
            Arm(false);
            var L = resp.Damage;
            var at = new Vector3(-600f, 4001.6f, zNext); zNext += 600f;
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f, v = 50f * 0.44704f;
            var rail = new System.Collections.Generic.List<GameObject>();
            for (float z = 4f; z < 130f; z += 4f)
            {
                var piece = new GameObject("Rail" + rail.Count);
                piece.transform.position = at + new Vector3(half + 0.25f, 0.4f, z + 2f);
                piece.AddComponent<BoxCollider>().size = new Vector3(0.4f, 1.2f, 3.98f);
                rail.Add(piece);
            }
            var row = SettingsCatalog.Items(new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { } }).First(o => o.name == "DAMAGE");
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v); hold = true; holdMps = v;
            yield return Fixed(0.3f);
            rb.linearVelocity += car.transform.right * 2.5f; pushRight = 4f;
            yield return Fixed(1.1f);
            string Rows(bool look) => string.Join(" ", L.incidents.Where(i => i.look == look && i.kind == DamageModel.KHit).SelectMany(i => i.outcome.rows).Select(r => r.id + " s" + r.stage.ToString("0.#")));
            int before = L.incidents.Count(i => i.kind == DamageModel.KHit); string was = Rows(false); float pull = car.hitSteerPull, power = car.faultAccelMult;
            row.apply();
            yield return Fixed(1.4f);
            pushRight = 0f; hold = false;
            yield return Fixed(1f);
            var hits = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            Check(before == 1 && hits.Count == 2 && !hits[0].look && hits[1].look, "a scrape along a barrier, the row turned to VISUAL ONLY half way: two hits, the first real, the second to look at",
                  before + " before, then " + string.Join(" | ", hits.Select(i => (i.look ? "look " : "real ") + DamageModel.ZoneName(i.zone) + " band " + i.band + " dv " + i.dv.ToString("0.0"))));
            Check(Rows(false) == was && car.hitSteerPull == pull && car.faultAccelMult == power && hits.Where(i => i.look).All(i => i.outcome.rows.All(r => VisualOnly.Is(r.id) || WheelScuff.Is(r.id))),
                  "the car's faults come from the first alone", "real: " + was + "; to look at: " + Rows(true));
            foreach (var g in rail) Destroy(g);
            row.apply();
        }

        /// <summary>
        /// THE SWITCH IN THE MIDDLE OF THE DRIVE (owner, 2026-12-26). One drive, armed once: a real bump at 25 km/h; the pause
        /// menu's row turned to VISUAL ONLY; a barrier at 160 km/h, a roll, the water; the car is what the bump made of it and
        /// drives on, the race goes on; back to FULL, and a wall at 65 km/h ends it.
        /// </summary>
        IEnumerator SwitchInDrive(RaceManager rm)
        {
            Arm(false);
            var L = resp.Damage;
            IEnumerator Into(float mps, float ahead, float size)
            {
                var p = new Vector3(-600f, 4001.6f, zNext); zNext += 400f;
                var wall = new GameObject("Wall"); wall.transform.position = p + new Vector3(0f, 0.6f, ahead);
                wall.AddComponent<BoxCollider>().size = new Vector3(size, 2.4f, 1f);
                car.TeleportTo(p, Quaternion.identity);
                yield return Fixed(0.2f);
                int had = L.incidents.Count;
                car.SetRolling(mps); hold = true; holdMps = mps;
                float t = 0f;
                while (t < 4f && L.incidents.Count == had) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
                hold = false;
                yield return Fixed(1.5f);
                Object.Destroy(wall);
                Check(L.incidents.Count > had, "(it met the wall)", L.incidents.Count + " hits");
            }
            string Now() { var look = car.GetComponent<DamageLook>(); return $"fail {L.Failed}, power {car.faultAccelMult:0.00}, pull {car.hitSteerPull:0.00}, hits {L.incidents.Count}, to look at {L.incidents.Count(i => i.look)}, front {(look != null ? look.Now.zones.x : 0f):0.00}, scrapes {resp.DamageScore:0} / {resp.LookScore:0}"; }
            yield return Into(7f, 14f, 6f);
            float power = car.faultAccelMult, pull = car.hitSteerPull;
            int real = L.incidents.Count(i => !i.look);
            Check(real > 0 && L.Failed == DamageRules.FailNone, "FULL: a bump", Now());
            var row = SettingsCatalog.Items(new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { } }).First(o => o.name == "DAMAGE");
            row.apply();
            Check(row.value() == "VISUAL ONLY" && resp.Damage == L && VisualOnly.Drives(resp), "the pause menu's row turned: VISUAL ONLY, the same drive", row.value());
            yield return Into(44.7f, 60f, 12f);
            for (int i = 0; i < 20; i++) yield return null;
            Check(L.Failed == DamageRules.FailNone && !rm.PlayerOut && rm.State == RaceManager.RaceState.Racing && car.faultAccelMult == power && car.hitSteerPull == pull && L.incidents.Count(i => !i.look) == real &&
                  L.incidents.All(i => i.injury == CrashFates.None) && InjuryFx.Active == null && !CarOut.Is(car), "a barrier at 160 km/h (100 mph): it shows and that is all; the race goes on", Now());
            // over twice, through the air
            car.TeleportTo(new Vector3(-600f, 4004f, zNext), Quaternion.identity); zNext += 400f;
            rb.linearVelocity = new Vector3(0f, 1f, 15f); rb.angularVelocity = new Vector3(0f, 0f, 7f);
            yield return Fixed(6f);
            Check(L.Failed == DamageRules.FailNone && !rm.PlayerOut && car.hitSteerPull == pull && car.faultAccelMult == power && InjuryFx.Active == null, "a roll", Now() + $", up {car.transform.up.y:0.00}");
            L.BankWater(true, Time.time);
            var temp = car.GetComponent<EngineTemp>();
            Check(temp == null || !temp.Seized, "water: the engine runs");
            car.TeleportTo(new Vector3(-600f, 4001.6f, zNext), Quaternion.identity); zNext += 400f;
            yield return Fixed(0.3f);
            hold = true; holdMps = 40f; yield return Fixed(3f);
            float v = rb.linearVelocity.magnitude; hold = false;
            Check(v > 3f && !CareerDrive.NeedsTow(car), "and it drives on, no truck", $"{v:0.0} m/s after 3 s");
            row.apply();
            bool hurtWas = CrashFates.InjuryOn;
            CrashFates.InjuryOn = false;      // (as above)
            yield return Into(18f, 24f, 6f);
            hold = true; holdMps = 40f; yield return Fixed(1.5f);
            v = rb.linearVelocity.magnitude; hold = false;
            CrashFates.InjuryOn = hurtWas;
            Check(row.value() == "FULL" && L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f && v < 1f, "FULL again: 65 km/h into a wall ends the drive", Now() + $", then {v:0.0} m/s");
        }

        /// <summary>
        /// THE NEXT DRIVES OF A BENT CAR (REVIEW 12-25: on the second drive its number plate was gone). The scene is saved with
        /// another car in it, whose body may be drawn the other way round; the lamps are placed for that one first. Once whole and
        /// three times with a pushed-in nose, each time a new scene: plate and tail lamps stay where this body has them.
        /// </summary>
        IEnumerator BentAgain()
        {
            string path = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            var spec = CarCatalog.Get("dodge_viper_gts__99");
            var def = spec != null ? CarModelLibrary.LoadFor(spec) : null;
            Check(def != null && Mathf.Abs(def.bodyYaw) > 90f, "a car whose body is drawn turned round", def != null ? def.key + ", yaw " + def.bodyYaw : "none");
            if (def == null) yield break;
            var s = LifeSimManager.State;
            var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "vo#again"; s.activeCar = owned.id;
            if (s.FindCar(owned.id) == null) s.cars.Add(owned);
            owned = s.FindCar(owned.id);
            var names = new[] { "PlateFace", "Taillight0", "Taillight1", "Headlight0", "Headlight1" };
            var rest = new Vector3[names.Length];
            for (int go = 0; go < 4; go++)
            {
                owned.faults.Clear(); owned.history.Clear();
                if (go > 0) owned.faults.Add(new CarFault { id = DamageModel.PanelId, zone1 = DamageModel.ZFront, stage = 3f, hitId = 77 });
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = TrackCatalog.CheckVenue; RaceHandoff.CalendarDay = 0;
                RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon; RaceHandoff.Solo = true;
                RaceHandoff.CarSpecId = spec.id; RaceHandoff.CarId = owned.id;
                car = null; resp = null; rb = null;
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                float until = Time.realtimeSinceStartup + 60f;
                CarBody body = null;
                for (int still = 0; still < 60 && Time.realtimeSinceStartup < until;)
                {
                    yield return null;
                    var pc = RaceManager.Instance != null ? RaceManager.Instance.playerCar : null;
                    body = pc != null ? pc.GetComponent<CarBody>() : null;
                    var f0 = body != null ? body.bodyFilter : null;
                    bool there = f0 != null && body.Def != null && body.Def.key == def.key && CrashBody.Ready(f0) && (go == 0 || CrashBody.Rest(f0.sharedMesh) != f0.sharedMesh);
                    still = there ? still + 1 : 0;
                }
                string who = go == 0 ? "whole: " : "drive " + go + " with a bent nose: ";
                var f = body != null ? body.bodyFilter : null;
                bool bent = f != null && CrashBody.Rest(f.sharedMesh) != f.sharedMesh;
                var dl = body != null ? body.GetComponentInParent<DamageLook>() ?? body.GetComponentInChildren<DamageLook>() : null;
                var resp2 = body != null ? body.GetComponentInParent<CollisionResponder>() : null;
                var kept = LifeSimManager.State != null ? LifeSimManager.State.FindCar(RaceHandoff.CarId) : null;
                var asked = new System.Collections.Generic.List<Dent>();
                CrashShape.DentsOf(kept, null, 99999f, new Vector3(0.9f, 0.65f, 2.2f), asked);
                Check(f != null && bent == go > 0, who + "the body is there" + (go > 0 ? ", bent" : ""), (f != null ? CrashBody.Tell(f) + ", body " + body.Def.key + ", readable " + f.sharedMesh.isReadable : "no car") +
                      $"; front {(dl != null ? dl.Now.zones.x.ToString("0.00") : "no look")}, car {RaceHandoff.CarId} {(kept == null ? "NOT in the career" : kept.faults.Count + " fault(s)" + (kept == owned ? "" : ", another object than the check's"))}, crash shapes {(CrashShape.On ? "on" : "off")}, bodies {(DamageLook.BodyOn ? "on" : "off")}, " +
                      $"ledger of {(resp2 == null || resp2.Damage == null ? "nobody" : resp2.Damage.CarId)}, dents asked for {asked.Count}, fits {(body != null && CrashSource.Fits(body.Def.key))}, mesh {(f != null && f.sharedMesh != null ? f.sharedMesh.name : "none")}, career {LifeSimManager.SaveKey}");
                if (f == null) yield break;
                bool ok = true; string got = "";
                for (int i = 0; i < names.Length; i++)
                {
                    Transform t = null;
                    foreach (var c in body.GetComponentsInChildren<Transform>(true)) if (c.name == names[i]) { t = c; break; }
                    if (t == null) { ok = false; got += names[i] + " missing; "; continue; }
                    Vector3 at = f.transform.InverseTransformPoint(t.position), way = f.transform.InverseTransformDirection(t.forward);
                    if (go == 0) rest[i] = at;
                    // (the nose is pushed in 20 cm: its lamps go back with it; nothing at the tail moves)
                    float off = (at - rest[i]).magnitude, may = i < 3 ? 0.02f : 0.35f;
                    if (off > may) ok = false;
                    got += $"{names[i]} at {at.x:0.00} {at.y:0.00} {at.z:0.00} facing z {way.z:0.0}, off by {off:0.000}; ";
                }
                Check(ok, who + "plate and lamps stand where this body has them", got);
            }
        }
    }

    // Named as the file, so the file's MonoScript binds this class and the runner above has none (as DamagePlayCheck).
    public static class VisualOnlyPlayCheck { }
}

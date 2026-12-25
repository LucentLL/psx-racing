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

        void FixedUpdate()
        {
            if (car == null || rb == null) return;
            float vf = Vector3.Dot(rb.linearVelocity, car.transform.forward);
            car.throttleInput = hold ? Mathf.Clamp01(0.35f + (holdMps - vf) * 0.6f) : 0f;
            car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            IEnumerator body = Body();
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; Check(false, "THREW: " + e.Message); Debug.LogException(e); }
                if (!more) break;
                yield return cur;
            }
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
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
            var strip = new GameObject("DamageStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            foreach (bool visual in new[] { true, false })
            {
                string say = visual ? "VISUAL ONLY: " : "FULL: ";
                Arm(visual);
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
                if (visual) Check(L.Failed == DamageRules.FailNone && !rm.PlayerOut && look != null && look.Now.zones.x > 0.3f && look.Now.lampOut == 0 && look.Now.lampGlass != 0 && car.hitSteerPull == 0f && car.faultAccelMult == 1f && v > 3f,
                                  say + "65 km/h into a wall: dented, the lamps' glass broken and lit, no pull; it drives on", has + $", then {v:0.0} m/s");
                else Check(L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f && v < 1f, say + "the same wall ends the drive, as before", has + $", then {v:0.0} m/s");
            }
        }
    }

    // Named as the file, so the file's MonoScript binds this class and the runner above has none (as DamagePlayCheck).
    public static class VisualOnlyPlayCheck { }
}

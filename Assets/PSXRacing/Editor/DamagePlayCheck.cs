using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// R1a part 1 in the RUNNING game (tools\crash-play-check.ps1 runs this
    /// when the located model is on; PSX_FAULT_LOCATED=0 runs R0a's check).
    /// Real PhysX contacts on the flat strip, a career car armed the real way
    /// (CrashStopGap.Arm -> DamageLedger), every die forced low so each row
    /// that can come up does:
    ///   W  walls square on at 15 / 30 / 50 km/h: ONE FRONT incident each,
    ///      delta-V over the pulse ~ the closing speed, the band it reads;
    ///   S  a side swipe along a barrier built of 4 m sections: the sections
    ///      merge into few incidents, on the struck side;
    ///   R  a 60 km/h roll: one ROLL incident banked when it comes to rest
    ///      (no respawn), its roof pulses inside it, not beside it;
    ///   D  a 5 m drop: one DROP incident at ~9.9 m/s (the belly pulse inside
    ///      it), the bump stops striking on their own;
    ///   F  the drive's damage files folded into the career: every incident
    ///      once, a second fold banks nothing, the files gone after the save.
    /// The clean lap and the race sample are RacePlayCheck with the census
    /// (DamageCensus, PSX_DAMAGE_CENSUS).
    /// </summary>
    public class DamagePlayCheckRunner : MonoBehaviour
    {
        CarController car;
        CollisionResponder resp;
        Rigidbody rb;
        float surfaceY;
        float zNext = -14000f;
        const float XLane = -600f;
        bool hold;
        float holdMps;
        readonly List<GameObject> props = new List<GameObject>();
        readonly List<Incident> all = new List<Incident>();
        OwnedCar owned;
        // R1a part 2: a lean into a barrier, a traffic van driven by its path
        float pushRight;
        Rigidbody van;
        float vanV;

        static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
        static void Note(string what) => CrashPlayCheck.Note(what);
        static float[] Low() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; }

        void Update() => CrashPlayCheck.Unseen();      // (it was left out here: seven cameras drawn on no device wrote 700 MB of errors, 12-26)

        void FixedUpdate()
        {
            if (car == null || rb == null) return;
            float vf = Vector3.Dot(rb.linearVelocity, car.transform.forward);
            car.throttleInput = hold ? Mathf.Clamp01(0.35f + (holdMps - vf) * 0.6f) : 0f;
            car.brakeInput = 0f;
            car.steerInput = along != null ? AlongRoad() : steer;
            car.handbrakeInput = false;
            if (pushRight != 0f) rb.AddForce(car.transform.right * pushRight, ForceMode.Acceleration);
            if (van != null) van.MovePosition(van.position + Vector3.forward * (vanV * Time.fixedDeltaTime));
            var tank = car.GetComponent<FuelTank>();
            if (tank != null) tank.percent = 100f;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            // The car is judged here, not the driver: hurt at 40 mph he is taken home after 5 s, and the car under test goes with the
            // scene - every check after the 65 km/h wall threw (12-26). The driver has a check of his own (InjuryPlayCheck).
            bool hurtWas = CrashFates.InjuryOn;
            CrashFates.InjuryOn = false;
            yield return Guarded(Body());
            CrashFates.InjuryOn = hurtWas;
            foreach (var p in props) if (p != null) Destroy(p);
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator Guarded(IEnumerator body)
        {
            while (true)
            {
                object cur = null;
                bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e)
                {
                    more = false;
                    Check(false, "a run THREW: " + e.GetType().Name + " - " + e.Message);
                    Debug.LogException(e);
                }
                if (!more) yield break;
                if (cur is IEnumerator nested) yield return Guarded(nested);
                else yield return cur;
            }
        }

        DamageLedger Fresh()
        {
            if (resp.Damage != null) { resp.Damage.Flush(); all.AddRange(resp.Damage.incidents); }
            resp.Damage = null;
            resp.Ledger = null;
            resp.ResetDamage();
            car.faultAccelMult = 1f;   // a FAIL run leaves no power behind it
            pushRight = 0f;
            CrashStopGap.Arm(car);
            var L = resp.Damage;
            if (L != null) L.DrawOverride = Low;
            return L;
        }

        IEnumerator Fixed(float seconds)
        {
            int n = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (int i = 0; i < n; i++) yield return new WaitForFixedUpdate();
        }

        Vector3 NextStart()
        {
            var at = new Vector3(XLane, surfaceY + 0.6f, zNext);
            zNext += 400f;
            return at;
        }

        GameObject Box(string name, Vector3 centre, Vector3 size, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(centre, rot);
            go.AddComponent<BoxCollider>().size = size;
            props.Add(go);
            return go;
        }

        static string Show(Incident i) =>
            DamageModel.KindName(i.kind) + " " + DamageModel.ZoneName(i.zone) +
            (i.corner >= 0 ? " " + DamageModel.CornerNames[i.corner] : i.side < 0 ? " L" : i.side > 0 ? " R" : "") +
            " dv " + i.dv.ToString("0.0") + " b" + i.band + (i.glancing ? " glancing" : "") + ": " + i.outcome;

        IEnumerator Body()
        {
            for (int i = 0; i < 25; i++) yield return null;
            if (!Bind()) yield break;
            Check(DamageModel.Live, "PSX_FAULT_LOCATED and PSX_FAULT_CRASH are on (the located model is live)");

            // the career car this drive banks onto (a scratch career)
            var s = LifeSimManager.State;
            var spec = CarCatalog.Get(RaceHandoff.CarSpecId) ?? CarCatalog.All[0];
            owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "r1a#play";
            owned.faults.Clear();
            owned.carHP = owned.paint = owned.radiator = 80f;
            s.activeCar = owned.id;
            RaceHandoff.CarId = owned.id;
            foreach (var p in DamageBank.Files()) File.Delete(p);
            Note("car " + spec.name + ", " + rb.mass.ToString("0") + " kg; every die forced to 0.1");

            // PSX_CRASH_ONLY=roll: that run alone (REVIEW 12-25), a minute instead of half an hour; several with commas:
            // walls, fail, swipe, roll, drop, rear, radiator (the long one), bank (the banking and RESTART)
            string only = System.Environment.GetEnvironmentVariable("PSX_CRASH_ONLY") ?? "";
            if (only == "roll") { yield return RollRun(); yield return RollRun(); yield break; }
            var want = only.Split(',');
            bool On(string part) => only == "" || want.Contains(part);
            if (only != "") Note("only: " + only);
            if (On("walls")) foreach (float kmh in new[] { 15f, 30f, 50f }) yield return WallRun(kmh);
            if (On("fail")) yield return FailRun();
            if (On("swipe")) { yield return SwipeRun(80f); yield return SwipeRun(160f); }
            if (want.Contains("scrape")) yield return ScrapeRuns();      // (asked for by name only: it empties the career car's list)
            if (want.Contains("kick")) yield return KickRun();           // (a part of "scrape"; alone: under a minute)
            if (want.Contains("fast")) yield return FastRuns();          // (by name only: a table, the row off and on in one run)
            if (On("roll")) yield return RollRun();
            if (On("drop")) yield return DropRun();
            if (On("rear")) yield return RearEndRun();
            if (On("radiator")) yield return RadiatorRun();
            if (On("bank")) yield return BankRun(s);
            if (want.Contains("once")) yield return OnceRuns();      // (by name only: a table, not a rule)
            if (On("leave")) yield return LeaveRuns();
        }

        IEnumerator BankRun(LifeState s)
        {
            // F: the files, folded once
            var last = resp.Damage;
            if (last != null) all.AddRange(last.incidents);
            int events = all.Count(i => i.outcome.Any);
            int folded = CrashStopGap.FoldDamage(car);
            int again = DamageBank.FoldFiles(s);
            Check(folded == events && owned.history.Count == events && again == 0,
                  "every damage incident of the drive banked onto the career car exactly once (a second fold: nothing)",
                  "incidents " + events + ", folded " + folded + ", history " + owned.history.Count + ", again " + again);
            LifeSimManager.Save();
            Check(DamageBank.Files().Length == 0, "and the damage files are gone once the save holds them");
            Note("career car after the drive: body " + owned.carHP.ToString("0") + ", paint " + owned.paint.ToString("0") +
                 ", radiator " + owned.radiator.ToString("0") + ", rows " + string.Join(",", owned.faults.Select(f => f.id + (f.hidden ? "(hidden)" : ""))));
            Check(owned.faults.All(f => f.hidden), "every row it wrote is hidden (no part named before a person finds it)");
            yield return RestartRun();
        }

        /// <summary>The scene's player car, its helpers off, and the flat strip high over the stage.</summary>
        bool Bind()
        {
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            Check(car != null, "there is a player car");
            if (car == null) return false;
            resp = car.GetComponent<CollisionResponder>();
            rb = car.GetComponent<Rigidbody>();
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>();
            if (temp != null) temp.enabled = false;
            car.manualMode = false;

            var strip = new GameObject("DamageStrip");
            strip.layer = car.roadLayer;
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            surfaceY = 4001f;
            props.Add(strip);
            return true;
        }

        IEnumerator WallRun(float kmh)
        {
            var L = Fresh();
            float v = kmh / 3.6f;
            var at = NextStart();
            Box("Wall" + kmh, at + new Vector3(0f, 0.6f, 14f), new Vector3(6f, 2.4f, 1f), Quaternion.identity);
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            float t = 0f;
            while (t < 8f && (L == null || L.incidents.Count == 0)) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hold = false;
            yield return Fixed(1.5f);
            if (L == null) { Check(false, kmh + " km/h wall: no ledger armed"); yield break; }
            var hits = L.incidents.Where(i => i.kind == DamageModel.KHit && i.outcome.Any).ToList();
            var front = hits.Where(i => i.zone == DamageModel.ZFront).OrderByDescending(i => i.dv).FirstOrDefault();
            int want = kmh < 20f ? 2 : kmh < 40f ? 4 : 5;
            Check(front != null && hits.Count(i => i.zone == DamageModel.ZFront) == 1,
                  kmh + " km/h square into a wall: ONE FRONT incident", string.Join(" | ", L.incidents.Select(Show)));
            if (front == null) yield break;
            Check(front.dv >= 0.7f * v && front.dv <= 1.25f * v,
                  "  delta-V over the pulse ~ the closing speed (" + v.ToString("0.0") + " m/s), capped x1.2", front.dv.ToString("0.00"));
            Check(front.band == want, "  it reads band " + want + " of the FRONT table", Show(front));
        }

        // ---- 12-26: one scrape is one hit, whatever the rail is made of; a second real hit still counts ----
        float steer;
        const float MphMs = 0.44704f;

        /// <summary>A rail of pieces of <paramref name="piece"/> m on the right, a joint 40 m on, up to <paramref name="to"/>; the car at its start.</summary>
        List<RailTouch> Rail(Vector3 at, float piece, float to)
        {
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f;
            var rails = new List<RailTouch>();
            for (float z = 40f - Mathf.Ceil(38f / piece) * piece; z < to; z += piece)
                rails.Add(Box("Rail" + rails.Count, at + new Vector3(half + 0.05f + 0.2f, 0.4f, z + piece * 0.5f), new Vector3(0.4f, 1.2f, piece - 0.02f),
                              Quaternion.identity).AddComponent<RailTouch>());
            return rails;
        }

        IEnumerator Lean(Vector3 at, float v, float lean, float seconds)
        {
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            yield return Fixed(0.3f);
            rb.linearVelocity += car.transform.right * 2.5f;
            pushRight = 4f; steer = lean;
            yield return Fixed(seconds);
        }

        void LetGo() { pushRight = 0f; steer = 0f; hold = false; }

        /// <summary>What the drive cost the career car, from as new: the shop's price of every row, and what the car is worth less.</summary>
        string Bill()
        {
            var s = LifeSimManager.State;
            CrashStopGap.FoldDamage(car);
            int shop = CrashFates.RepairEstimate(s, owned);
            return "repair $" + shop + ", worth $" + asNew + " before and $" + CarMarket.CarValue(owned) + " after, paint " + owned.paint.ToString("0.0") + ", body " + owned.carHP.ToString("0.0") +
                   ", " + owned.faults.Count + " row(s) " + string.Join(",", owned.faults.Select(f => f.id + " s" + f.stage.ToString("0.#")));
        }
        int asNew;
        void AsNew() { owned.faults.Clear(); owned.history.Clear(); owned.carHP = owned.paint = owned.radiator = 100f; asNew = CarMarket.CarValue(owned); }

        IEnumerator ScrapeRuns()
        {
            // what the rails of this stage are made of
            foreach (var g in FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.name.StartsWith("WallColl") || c.name.StartsWith("BankRock"))
                                                                                   .GroupBy(c => c.name.StartsWith("WallColl") ? "WallColl (guard rail)" : "BankRock (rock face)"))
            {
                var len = g.Select(c => Mathf.Max(c.bounds.size.x, c.bounds.size.z)).OrderBy(x => x).ToList();
                Note(g.Key + ": " + len.Count + " colliders, longer side " + len[0].ToString("0.0") + " / " + len[len.Count / 2].ToString("0.0") + " / " + len[len.Count - 1].ToString("0.0") + " m (least, middle, most)");
            }
            foreach (float lean in new[] { 0f, 0.12f })
            {
                foreach (float mph in new[] { 30f, 50f, 80f }) yield return ScrapeRun(mph, 4f, lean);
                foreach (float piece in new[] { 2f, 8f, 11.7f, 256f }) yield return ScrapeRun(50f, piece, lean);
            }
            yield return SecondHit("its end: a wall straight across", 30f, (at, r) => Box("Across", at + new Vector3(0f, 0.6f, 60f), new Vector3(8f, 2.4f, 1f), Quaternion.identity), 5f);
            yield return SecondHit("a corner: a second wall at 45 degrees", 30f, (at, r) => Box("Slant", at + new Vector3(0f, 0.6f, 60f), new Vector3(12f, 2.4f, 1f), Quaternion.Euler(0f, -45f, 0f)), 5f);
            yield return SecondHit("a slower car ahead", 40f, (at, r) =>
            {
                var go = Box("CarAhead", at + new Vector3(0f, 0.7f, 45f), new Vector3(1.8f, 1.2f, 4.5f), Quaternion.identity);
                van = go.AddComponent<Rigidbody>(); van.mass = DamageModel.TrafficKg; van.isKinematic = true; vanV = 6f;
            }, 5f);
            foreach (bool heard in new[] { false, true }) yield return OneRailRun(heard);
            yield return KickRun();
            yield return PushedRun();
            yield return AgainRun();
            foreach (float mph in new[] { 30f, 40f, 50f }) yield return RockRun(mph);
        }

        TrackPath along;
        int alongAt;
        /// <summary>The steering that keeps the car's nose along the road (it is pushed sideways into the rock by pushRight).</summary>
        float AlongRoad()
        {
            alongAt = along.NearestIndex(rb.position, alongAt);
            Vector3 d = along.GetPoint(alongAt + 2) - along.GetPoint(alongAt); d.y = 0f;
            Vector3 f = car.transform.forward; f.y = 0f;
            return Mathf.Clamp(Vector3.SignedAngle(f, d, Vector3.up) / 20f, -1f, 1f);
        }

        /// <summary>The straightest <paramref name="need"/> m of the stage beside a real rock face (nothing between the road and the rock), away from the other cars.</summary>
        bool RockFace(TrackPath path, float need, out int from, out int side, out float dist)
        {
            from = side = 0; dist = 0f; float best = float.MaxValue;
            var others = FindObjectsByType<CarController>(FindObjectsSortMode.None).Where(c => c != car).Select(c => c.transform.position).ToList();
            var gap = new float[2][];
            for (int k = 0; k < 2; k++)
            {
                gap[k] = new float[path.Count];
                for (int i = 0; i + 1 < path.Count; i++)
                {
                    Vector3 p = path.GetPoint(i), d = path.GetPoint(i + 1) - p; d.y = 0f;
                    Vector3 right = Vector3.Cross(Vector3.up, d.normalized) * (k == 0 ? -1f : 1f);
                    // (the stones stand at any height and with chinks between them: one ray a point found no face long enough, 12-26)
                    float rock = 99f, other = 99f;
                    for (int r = 0; r < 9; r++)
                        if (Physics.Raycast(p + d * (r % 3 / 3f) + Vector3.up * (0.4f + 0.4f * (r / 3)), right, out var h, 12f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (h.collider.name.StartsWith("BankRock")) rock = Mathf.Min(rock, h.distance);
                            else if (h.normal.y < 0.6f) other = Mathf.Min(other, h.distance);
                        }
                    gap[k][i] = rock < 99f && rock < other + 0.5f ? rock : -1f;
                }
            }
            float longest = 0f; int seen = gap.Sum(g => g.Count(x => x > 0f));
            for (int k = 0; k < 2; k++)
                for (int i = 0; i + 1 < path.Count; i++)
                {
                    float m = 0f, turn = 0f, wide = 0f; int j = i;
                    while (m < need && j + 2 < path.Count && gap[k][j] > 0f)
                    {
                        Vector3 a = path.GetPoint(j + 1) - path.GetPoint(j), b = path.GetPoint(j + 2) - path.GetPoint(j + 1); a.y = b.y = 0f;
                        turn += Vector3.Angle(a, b); wide = Mathf.Max(wide, Mathf.Abs(gap[k][j] - gap[k][i])); m += a.magnitude; j++;
                    }
                    longest = Mathf.Max(longest, m);
                    if (m < need || turn + wide * 5f >= best || others.Any(o => (o - path.GetPoint(i)).magnitude < need + 60f)) continue;
                    best = turn + wide * 5f; from = i; side = k == 0 ? -1 : 1; dist = gap[k][i];
                }
            if (side == 0) Note("rock beside " + seen + " of " + 2 * path.Count + " points of the road (both sides), the longest face without a gap " + longest.ToString("0") + " m, wanted " + need.ToString("0"));
            return side != 0;
        }

        /// <summary>A scrape along a real rock face of the stage, made of many small stones: hits come only after a pause or from a real blow.</summary>
        const float RockM = 16f;      // (the longest face without a gap beside this road is 20 m)
        IEnumerator RockRun(float mph)
        {
            var path = RaceManager.Instance != null ? RaceManager.Instance.path : null;
            float v = mph * MphMs;
            int from = 0, side = 0; float dist = 0f, long_ = RockM;   // (where the stage has been built with fewer rocks a shorter face will do, and says so)
            if (path != null && !RockFace(path, long_, out from, out side, out dist)) { long_ = 11f; if (RockFace(path, long_, out from, out side, out dist)) Note("rock: a face of 11 m only"); }
            if (path == null || side == 0) { Check(false, "a rock face long enough for " + mph + " mph"); yield break; }
            AsNew();
            var L = Fresh();
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f;
            Vector3 p = path.GetPoint(from), d = path.GetPoint(from + 1) - p; d.y = 0f; d.Normalize();
            Vector3 at = p + Vector3.Cross(Vector3.up, d) * (side * Mathf.Max(0f, dist - half - 0.3f));
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var g, 8f, ~0, QueryTriggerInteraction.Ignore)) at = g.point;
            var put = new List<RailTouch>();
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                if ((c.name.StartsWith("BankRock") || c.name == "BankColl") && (c.bounds.center - p).magnitude < v * 5f + 60f) put.Add(c.gameObject.AddComponent<RailTouch>());
            RailTouch.Pause = 0f; RailTouch.Last = -1f; RailTouch.Steps = RailTouch.Again = 0;
            float t0 = Time.time;
            car.TeleportTo(at + Vector3.up * 0.6f, Quaternion.LookRotation(d, Vector3.up));
            yield return Fixed(0.3f);
            along = path; alongAt = from;
            car.SetRolling(v);
            hold = true; holdMps = v;
            rb.linearVelocity += car.transform.right * (side * 2.5f);
            pushRight = side * 4f;
            yield return Fixed(long_ / v + 0.5f);
            float end = rb.linearVelocity.magnitude / MphMs;
            LetGo(); along = null;
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "rock: no ledger armed"); yield break; }
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit && i.zone != DamageModel.ZUnder).OrderBy(i => i.t0).ToList();
            // a scuff that opened while the same flank was still rubbing, or had let go for less than MergeSeconds
            var needless = inc.Skip(1).Where(i => i.band <= 1 && i.side * side > 0 && inc.Any(o => o != i && o.t0 < i.t0 && o.side * side > 0 && o.band <= 1 && i.t0 - o.tLast < DamageModel.MergeSeconds)).ToList();
            int touched = put.Count(r => r != null && r.touched);
            // (a run shows the fault only where the car lets go and touches again while the hit is still open. "More than 10 steps" stood here:
            // at 50 mph the face is over in 0.7 s and 10 steps, and in those 10 the older rule had shown its extra hit, 12-26)
            if (RailTouch.Again == 0) Note("rock at " + mph + " mph: never let go of and touched again within " + DamageModel.MergeSeconds + " s, this run proves nothing about the second touch");
            Check(RailTouch.Steps > 0 && needless.Count == 0 && inc.Count > 0, "along a real rock face at " + mph + " mph (point " + from + ", " + (side > 0 ? "right" : "left") + "): " + touched +
                  " stones or banks touched in " + RailTouch.Steps + " steps, let go and touched again " + RailTouch.Again + " time(s), longest pause " + RailTouch.Pause.ToString("0.00") + " s, " + inc.Count + " hit(s), " + needless.Count + " of them inside a running scrape; let go at " + end.ToString("0") + " mph",
                  string.Join(" | ", inc.Take(8).Select(i => Show(i) + " @" + (i.t0 - t0).ToString("0.0") + " to " + (i.tLast - t0).ToString("0.0") + " s " + i.what)));
            Note("  the bill: " + Bill());
            foreach (var r in put) if (r != null) Destroy(r);
        }

        IEnumerator ScrapeRun(float mph, float piece, float lean)
        {
            AsNew();
            var L = Fresh();
            float v = mph * MphMs;
            var at = NextStart();
            var rails = Rail(at, piece, v * 3f + 30f);
            RailTouch.Pause = 0f; RailTouch.Last = -1f;
            float t0 = Time.time;
            yield return Lean(at, v, lean, 2.5f);
            float pause = RailTouch.Pause, mphEnd = rb.linearVelocity.magnitude / MphMs, turned = Vector3.Angle(Vector3.forward, car.transform.forward);
            LetGo();
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "scrape: no ledger armed"); yield break; }
            int touched = rails.Count(r => r != null && r.touched);
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            string bill = Bill();
            Check(inc.Count == 1 && (touched > 1 || piece > 30f),
                  "ONE scrape, one hit: " + mph + " mph, pieces of " + piece + " m, " + (lean > 0f ? "steered into the rail" : "along it") + ": " + touched + " pieces, longest pause " +
                  pause.ToString("0.00") + " s, " + inc.Count + " hit(s)", string.Join(" | ", inc.Take(4).Select(i => Show(i) + " @" + (i.t0 - t0).ToString("0.0") + " s " + i.what)) + (inc.Count > 4 ? " | ..." : "") +
                  "; let go at " + mphEnd.ToString("0") + " mph, turned " + turned.ToString("0") + " degrees");
            Note("  the bill: " + bill);
            foreach (var r in rails) if (r != null) Destroy(r.gameObject);
        }

        /// <summary>Along the rail and, still touching it, into something else: both are booked.</summary>
        IEnumerator SecondHit(string what, float mph, System.Action<Vector3, List<RailTouch>> put, float seconds)
        {
            AsNew();
            var L = Fresh();
            float v = mph * MphMs;
            var at = NextStart();
            var rails = Rail(at, 4f, 58f);
            int had = props.Count;
            put(at, rails);
            float t0 = Time.time;
            yield return Lean(at, v, 0f, seconds);
            LetGo();
            yield return Fixed(1f);
            van = null; vanV = 0f;
            if (L == null) { Check(false, "second hit: no ledger armed"); yield break; }
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            var first = inc.FirstOrDefault(i => i.what.StartsWith("Rail"));
            var second = inc.Where(i => !i.what.StartsWith("Rail")).OrderByDescending(i => i.dv).FirstOrDefault();
            Check(first != null && second != null && second.t0 > first.t0 && second.dv > 3f,
                  "a scrape, then " + what + " at " + mph + " mph: the second hit is booked on its own", string.Join(" | ", inc.Select(i => Show(i) + " @" + (i.t0 - t0).ToString("0.0") + " s " + i.what)));
            Note("  the bill: " + Bill());
            for (int i = had - rails.Count; i < props.Count; i++) if (props[i] != null) Destroy(props[i]);
        }

        /// <summary>Along a rail and into its corner, both ONE collider, as a guard rail's mesh is: the touch began long before the blow
        /// (DamageLedger.Late). <paramref name="heard"/> false: as it was until 12-26.</summary>
        IEnumerator OneRailRun(bool heard)
        {
            bool was = DamageLedger.LateOn;
            DamageLedger.LateOn = heard;
            AsNew();
            var L = Fresh();
            float v = 30f * MphMs;
            var at = NextStart();
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var one = new Mesh { name = "OneRail" };
            var m = cube.GetComponent<MeshFilter>().sharedMesh;
            one.CombineMeshes(new[]
            {
                new CombineInstance { mesh = m, transform = Matrix4x4.TRS(new Vector3(half + 0.25f, 0.4f, 32f), Quaternion.identity, new Vector3(0.4f, 1.2f, 60f)) },
                new CombineInstance { mesh = m, transform = Matrix4x4.TRS(new Vector3(0f, 0.4f, 60f), Quaternion.identity, new Vector3(8f, 1.2f, 0.4f)) },
            });
            Destroy(cube);
            var rail = new GameObject("OneRail") { layer = TreeTrunks.SolidLayer };
            rail.transform.position = at; rail.AddComponent<MeshCollider>().sharedMesh = one; props.Add(rail);
            yield return Lean(at, v, 0f, 5f);
            LetGo();
            yield return Fixed(1f);
            DamageLedger.LateOn = was;
            if (L == null) { Check(false, "one rail: no ledger armed"); yield break; }
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            bool front = inc.Any(i => (i.zone == DamageModel.ZFront || i.zone == DamageModel.ZCorner) && i.dv > 5f);
            string got = string.Join(" | ", inc.Select(Show)) + "; stands " + (rb.position.z - at.z).ToString("0.0") + " m on";
            if (heard) Check(front && inc.Count <= 3, "along a rail at 30 mph and into its corner, one mesh: the blow is in the book", got);
            else Note("as it was: along a rail at 30 mph and into its corner, one mesh: " + got);
            Destroy(rail);
        }

        /// <summary>The floor lies on an edge, and in one step a push goes through it that nobody drove into (on some curbs the physics makes
        /// one): the car's own speed toward the thing is nothing, so nothing may come into the book. (Lifting the edge into the car gives no
        /// such push: the engine moves the car out without speed.)</summary>
        IEnumerator KickRun()
        {
            AsNew();
            var at = NextStart();
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            if (bodyBox == null) { Check(false, "kick: the car has no box"); yield break; }
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.7f);
            float belly = bodyBox.transform.TransformPoint(bodyBox.center - Vector3.up * bodyBox.size.y * 0.5f).y;
            var edge = Box("Edge", new Vector3(rb.position.x, belly - 0.245f, rb.position.z), new Vector3(1.2f, 0.5f, 0.5f), Quaternion.identity);
            edge.layer = TreeTrunks.SolidLayer;
            var felt = edge.AddComponent<PushFelt>();
            yield return Fixed(0.6f);
            var L = Fresh();
            yield return Fixed(0.1f);
            felt.most = 0f;
            float v = Mathf.Abs(rb.linearVelocity.y);
            rb.AddForce(Vector3.down * (rb.mass * 9f), ForceMode.Impulse);     // (goes in after the car's speed of this step was read, as the physics' own pushes do)
            yield return Fixed(1.0f);
            var inc = L != null ? L.incidents.Where(i => i.kind == DamageModel.KHit).ToList() : null;
            Check(L != null && inc.Count == 0 && felt.most > 6f && v < 0.5f, "the floor on an edge and a push nobody drove into: nothing in the book",
                  "a push of " + felt.most.ToString("0.0") + " m/s on a car that moved " + v.ToString("0.0") + "; " + (L == null ? "no ledger" : string.Join(" | ", L.incidents.Select(Show))));
            Destroy(edge);
        }

        /// <summary>Along the rail, and a rival comes in from the left.</summary>
        IEnumerator PushedRun()
        {
            AsNew();
            var L = Fresh();
            float v = 50f * MphMs, t0 = Time.time;
            var at = NextStart();
            var rails = Rail(at, 4f, 130f);
            yield return Lean(at, v, 0f, 1.2f);
            var go = Box("Rival", rb.position + car.transform.right * -2.6f + Vector3.up * 0.35f, new Vector3(1.8f, 1.0f, 4.4f), car.transform.rotation);
            var orb = go.AddComponent<Rigidbody>(); orb.mass = DamageModel.TrafficKg; orb.useGravity = false; orb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            orb.linearVelocity = rb.linearVelocity + car.transform.right * 6f;
            yield return Fixed(1.3f);
            LetGo();
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "pushed: no ledger armed"); yield break; }
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            Check(inc.Any(i => i.side > 0 && i.what.StartsWith("Rail")) && inc.Any(i => i.side < 0 && i.what == "Rival"),
                  "a scrape on the right, and a rival pushes in from the left at 13 mph: the rival's hit is booked too", string.Join(" | ", inc.Select(i => Show(i) + " @" + (i.t0 - t0).ToString("0.0") + " s " + i.what)));
            Destroy(go);
            foreach (var r in rails) if (r != null) Destroy(r.gameObject);
        }

        /// <summary>Along the rail, a second away from it, and into it again: two hits, on the same side.</summary>
        IEnumerator AgainRun()
        {
            AsNew();
            var L = Fresh();
            float v = 50f * MphMs, t0 = Time.time;
            var at = NextStart();
            var rails = Rail(at, 4f, 180f);
            yield return Lean(at, v, 0f, 1.2f);
            pushRight = 0f;
            rb.linearVelocity -= car.transform.right * (Vector3.Dot(rb.linearVelocity, car.transform.right) + 1.5f);
            yield return Fixed(1.2f);
            float away = Time.time - RailTouch.Last;
            rb.linearVelocity += car.transform.right * 4f;
            pushRight = 4f;
            yield return Fixed(1.2f);
            LetGo();
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "again: no ledger armed"); yield break; }
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit && i.side > 0).ToList();
            // (which end of the flank meets the rail first is the drive's business)
            Check(away > 0.7f && inc.Count == 2 && Mathf.Abs(inc[1].t0 - inc[0].t0) > 1f, "a scrape, " + away.ToString("0.00") + " s off the rail, and into it again on the same side: two hits",
                  string.Join(" | ", inc.Select(i => Show(i) + " @" + (i.t0 - t0).ToString("0.0") + " s " + i.what)));
            foreach (var r in rails) if (r != null) Destroy(r.gameObject);
        }

        IEnumerator SwipeRun(float kmh)
        {
            var L = Fresh();
            float v = kmh / 3.6f;
            var at = NextStart();
            // R1a part 2: a barrier of 4 m sections on the right, the car parallel
            // to it 0.3 m off, drifting in at 2.2 m/s and then leaned on it (a
            // driver holding it against the wall) - part 1's 6-degree run touched
            // one section and bounced off
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f;
            var rails = new List<RailTouch>();
            for (int k = 0; k < 40; k++)
                rails.Add(Box("Rail" + k, at + new Vector3(half + 0.05f + 0.2f, 0.4f, 2f + k * 4f), new Vector3(0.4f, 1.2f, 3.98f),
                              Quaternion.identity).AddComponent<RailTouch>());
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            yield return Fixed(0.3f);
            rb.linearVelocity += car.transform.right * 2.5f;   // 0.3 m off at 2.2 the tyres scrubbed it to nothing
            pushRight = 4f;
            yield return Fixed(2.5f);
            pushRight = 0f;
            hold = false;
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "side swipe: no ledger armed"); yield break; }
            int touched = rails.Count(r => r != null && r.touched);
            var inc = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            bool onePerZone = inc.GroupBy(i => i.zone * 10 + i.corner + 1).All(g => g.Count() == 1);
            Check(touched >= 3 && inc.Count >= 1 && inc.Count <= 3 && onePerZone && inc.All(i => i.side > 0),
                  "a side swipe at " + kmh + " km/h held along a barrier of 4 m sections: " + touched + " sections touched, " + inc.Count +
                  " incident(s), ONE per zone (the sections merged), all on the struck (right) side",
                  string.Join(" | ", inc.Select(Show)));
            Check(inc.All(i => !i.outcome.HasRow(DamageModel.RadiatorId)), "  a swipe cracks no radiator");
        }

        IEnumerator RollRun()
        {
            var L = Fresh();
            float v = 60f / 3.6f;
            var at = NextStart();
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            yield return Fixed(0.5f);
            hold = false;
            // R1a part 2: the trip. At 60 km/h the car is tipped 75 degrees onto
            // its right side a metre up and spun on about its long axis, as a kerb
            // trip throws it. Part 1's launch (a hop and a spin from the wheels)
            // never rolled it: the springs and the bars set it back down.
            Vector3 fwd = car.transform.forward;
            // (75 degrees fell back onto its wheels in play: past the tipping point)
            Quaternion q = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, -150f);
            car.TeleportTo(rb.position + Vector3.up * 1.5f, q);
            for (int k = 0; k < 5; k++)
            {
                yield return new WaitForFixedUpdate();
                rb.linearVelocity = fwd * v + Vector3.up * 1f;
                rb.angularVelocity = fwd * -4f;
            }
            float t = 0f, told = 0f;      // (24 s: a car on its side slides at 0.06 of its weight since 09-08, CarSlideFriction: 14 s from 60 km/h; 12 s were too short)
            var way = new List<string>();      // how it went, for a roll that is never banked
            while (t < 24f && (L == null || !L.incidents.Any(i => i.kind == DamageModel.KRoll)))
            {
                if (t >= told) { told += 0.5f; way.Add($"{t:0.0} s: up {car.transform.up.y:0.00}, {rb.position.y - surfaceY:0.00} m high, {rb.linearVelocity.magnitude:0.00} m/s, {rb.angularVelocity.magnitude:0.00} rad/s"); }
                t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate();
            }
            yield return Fixed(0.5f);
            if (L == null) { Check(false, "roll: no ledger armed"); yield break; }
            if (t >= 24f || System.Environment.GetEnvironmentVariable("PSX_CRASH_ONLY") == "roll") foreach (var w in way) Note("  " + w);
            var roll = L.incidents.FirstOrDefault(i => i.kind == DamageModel.KRoll);
            Check(roll != null && roll.quarters >= 2 && roll.zone == DamageModel.ZRoof && roll.outcome.Any,
                  "a 60 km/h roll: ONE ROLL incident, banked when it came to rest (no respawn), two or more quarter-turns, it costs",
                  roll != null ? Show(roll) + ", " + roll.quarters + " quarter-turns, " + t.ToString("0.0") + " s, fail " + DamageRules.FailName(roll.fail)
                               : "none in " + t.ToString("0.0") + " s");
            Check(L.incidents.Count(i => i.kind == DamageModel.KRoll) == 1 && !L.incidents.Any(i => i.kind == DamageModel.KHit && i.zone == DamageModel.ZRoof),
                  "  one roll; the roof pulses are the roll's, not separate hits", string.Join(" | ", L.incidents.Select(Show)));
            car.TeleportTo(NextStart(), Quaternion.identity);
            yield return Fixed(0.5f);
        }

        /// <summary>R1a part 2: the structural FAIL in play - a 65 km/h wall
        /// (the AI's 17 m/s retire line) ends the drive.</summary>
        IEnumerator FailRun()
        {
            var s = LifeSimManager.State;
            if (s != null) s.debugMode = false;
            var L = Fresh();
            float v = 65f / 3.6f;
            var at = NextStart();
            Box("WallFail", at + new Vector3(0f, 0.6f, 24f), new Vector3(6f, 2.4f, 1f), Quaternion.identity);
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            float t = 0f;
            while (t < 8f && (L == null || L.incidents.Count == 0)) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hold = false;
            yield return Fixed(1.0f);
            if (L == null) { Check(false, "FAIL wall: no ledger armed"); yield break; }
            var front = L.incidents.Where(i => i.kind == DamageModel.KHit && i.zone == DamageModel.ZFront).OrderByDescending(i => i.dv).FirstOrDefault();
            Check(L.Failed == DamageRules.FailHit && DamageRules.Wrecked(car) && front != null && front.fail == DamageRules.FailHit,
                  "65 km/h square into a wall (the AI's 17 m/s retire line): the structural FAIL, the car cannot go on",
                  front != null ? Show(front) + ", closing " + front.closing.ToString("0.0") + ", FAIL " + DamageRules.FailName(L.Failed) : "no front incident");
            Check(CareerDrive.Strict && CareerDrive.NeedsTow(car), "  a career drive (not debug): the leave row is CALL TOW TRUCK");
            var rm = RaceManager.Instance;
            var pr = rm != null ? rm.GetProgress(car) : null;
            Note("  race " + (rm != null ? rm.State.ToString() : "none") + ": player DNF (retired) " + (pr != null && pr.retired));
            // on open road, full throttle for 3 s: nothing drives it
            car.TeleportTo(NextStart(), Quaternion.identity);
            yield return Fixed(0.3f);
            hold = true; holdMps = 40f;
            yield return Fixed(3f);
            float speed = rb.linearVelocity.magnitude;
            hold = false;
            Check(speed < 1f, "  at full throttle on open road afterwards it does not drive away (no power)", speed.ToString("0.00") + " m/s");
        }

        /// <summary>R1a part 2: a traffic rear-end. A 1,400 kg box truck driven
        /// by its path at 20 km/h (as CityTraffic drives them: nothing pushes
        /// it), its bed 0.8 m up - above the car's beltline.</summary>
        IEnumerator RearEndRun()
        {
            var L = Fresh();
            float v = 50f / 3.6f, vv = 20f / 3.6f;
            var at = NextStart();
            var go = Box("TrafficVan", at + new Vector3(0f, 1.2f, 30f), new Vector3(2.0f, 2.0f, 5f), Quaternion.identity);
            van = go.AddComponent<Rigidbody>();
            van.mass = DamageModel.TrafficKg;
            van.isKinematic = true;
            vanV = vv;
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            float t = 0f;
            while (t < 10f && (L == null || L.incidents.Count == 0)) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hold = false;
            yield return Fixed(1.5f);
            van = null; vanV = 0f;
            if (L == null) { Check(false, "rear-end: no ledger armed"); yield break; }
            float closing = v - vv;
            float cap = closing * DamageModel.TrafficKg / (rb.mass + DamageModel.TrafficKg) * DamageModel.CapFactor;
            var hits = L.incidents.Where(i => i.kind == DamageModel.KHit).ToList();
            var front = hits.Where(i => i.zone == DamageModel.ZFront).OrderByDescending(i => i.dv).FirstOrDefault();
            bool roof = hits.Any(i => i.zone == DamageModel.ZRoof);
            Check(front != null && front.dv <= cap * 1.02f + 0.05f && front.dv >= 0.3f * cap,
                  "a traffic rear-end at 50 into 20 km/h: a FRONT incident, delta-V capped at closing x 1400/(m+1400) x 1.2 = " + cap.ToString("0.00") + " m/s",
                  string.Join(" | ", hits.Select(Show)));
            Check(!roof || front != null, "  the tail above the beltline took the glass AND the nose (" + (roof ? "ROOF + FRONT" : "FRONT only") + ")");
        }

        /// <summary>R1a part 2: the design's timing gate - a holed core (2 %/min)
        /// at 80 km/h reaches 112 C in 6-12 minutes. Run at 4x time.</summary>
        IEnumerator RadiatorRun()
        {
            var L = Fresh();
            var temp = car.GetComponent<EngineTemp>();
            if (L == null || temp == null) { Check(false, "radiator timing: no ledger or no EngineTemp"); yield break; }
            car.TeleportTo(NextStart(), Quaternion.identity);
            yield return Fixed(0.2f);
            temp.radiatorCond = 100f; temp.fanCond = 100f; temp.hoseCond = 100f; temp.coolantPct = 100f;
            temp.radiatorWeep = 0f; temp.radiatorHit = 0f;
            temp.StartCold(CoolingModel.CurrentAmbientC);
            temp.enabled = true;
            float vk = 80f / 3.6f;
            car.SetRolling(vk);
            hold = true; holdMps = vk;
            Time.timeScale = 4f;
            float t0 = Time.time;
            while (Time.time - t0 < 480f && temp.celsius < 88f) yield return null;
            float warmC = temp.celsius, warmMin = (Time.time - t0) / 60f;
            var hit = L.PlantHit(DamageModel.ZFront, 0, -1, 6f, Time.time);
            bool holed = hit.outcome.HasRow(DamageModel.RadiatorId) && Mathf.Approximately(hit.outcome.leakPctMin, 2f);
            float t1 = Time.time, reached = -1f;
            while (Time.time - t1 < 900f)
            {
                if (temp.celsius >= 112f) { reached = Time.time - t1; break; }
                if (temp.Seized) break;
                yield return null;
            }
            float endC = temp.celsius, coolant = temp.coolantPct, kmh = rb.linearVelocity.magnitude * 3.6f;
            Time.timeScale = 1f;
            hold = false;
            temp.enabled = false;
            Check(holed && reached >= 360f && reached <= 720f,
                  "a holed core (2 %/min) at 80 km/h reaches 112 C in 6-12 min",
                  "warm " + warmC.ToString("0") + " C after " + warmMin.ToString("0.0") + " min; 112 C " +
                  (reached < 0f ? "not reached in 15 min (" + endC.ToString("0") + " C)" : "after " + (reached / 60f).ToString("0.0") + " min") +
                  ", coolant " + coolant.ToString("0") + "%, " + kmh.ToString("0") + " km/h, holed " + holed);
        }

        /// <summary>R1a part 2: RESTART in a DEBUG career, driven once in play -
        /// the crash is banked once and the reloaded car is the damaged one.
        /// Last: it reloads the scene.</summary>
        IEnumerator RestartRun()
        {
            var s = LifeSimManager.State;
            s.debugMode = true;
            Check(CareerDrive.RestartOffered, "a DEBUG career offers RESTART");
            var L = Fresh();
            float v = 30f / 3.6f;
            var at = NextStart();
            Box("WallRestart", at + new Vector3(0f, 0.6f, 14f), new Vector3(6f, 2.4f, 1f), Quaternion.identity);
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            car.SetRolling(v);
            hold = true; holdMps = v;
            float t = 0f;
            while (t < 8f && (L == null || L.incidents.Count == 0)) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hold = false;
            yield return Fixed(1.5f);
            int events = L != null ? L.incidents.Count(i => i.outcome.Any) : 0;
            int hist0 = owned.history.Count;
            var pm = Object.FindFirstObjectByType<PauseMenu>();
            var m = typeof(PauseMenu).GetMethod("RestartRace", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Check(pm != null && m != null && events > 0, "a crash, and the race's pause menu has RESTART", "events " + events);
            if (pm == null || m == null) yield break;
            var oldCar = car;
            m.Invoke(pm, null);
            for (int i = 0; i < 120; i++) yield return null;
            var rm = RaceManager.Instance;
            car = rm != null ? rm.playerCar : null;
            Check(car != null && car != oldCar, "RESTART reloaded the race with a new player car");
            if (car == null) yield break;
            resp = car.GetComponent<CollisionResponder>();
            rb = car.GetComponent<Rigidbody>();
            var L2 = resp != null ? resp.Damage : null;
            var temp2 = car.GetComponent<EngineTemp>();
            bool leak = owned.faults.Any(f => f.id == DamageModel.RadiatorId);
            Check(owned.history.Count == hist0 + events && DamageBank.Files().Length == 0,
                  "RESTART banked the crash once and the damage file is gone", "history " + hist0 + " -> " + owned.history.Count + ", events " + events);
            Check(L2 != null && L2.Banks && (!leak || (L2.baseWeep > 0f && temp2 != null && temp2.radiatorWeep > 0f)) &&
                  temp2 != null && Mathf.Abs(temp2.radiatorCond - owned.radiator) < 1f,
                  "the reloaded car is the damaged one: armed again, the holed core still weeps, the core's condition is the banked one",
                  "weep " + (temp2 != null ? temp2.radiatorWeep.ToString("0.000") : "-") + ", core " + (temp2 != null ? temp2.radiatorCond.ToString("0") : "-") +
                  " vs " + owned.radiator.ToString("0"));
        }

        // ---- 12-26: he quit a race after two big hits (delta-V 9.7 and 13.7 m/s) and the car's history knew neither ----

        /// <summary>The race again from its loading, on the career car as it is now.</summary>
        IEnumerator Enter()
        {
            var s = LifeSimManager.State;
            owned = s.FindCar("r1a#play");
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = TrackCatalog.CheckVenue;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = true;
            LifeHomeScreen.FillCarRequestFor(s, owned);
            RaceHandoff.CarId = owned.id;
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(TrackCatalog.SceneIndex(TrackCatalog.CheckVenue));
            for (int i = 0; i < 60; i++) yield return null;
            if (!Bind()) yield break;
            if (resp.Damage != null) resp.Damage.DrawOverride = Low;
            // (12-26: the drives of the part "once" leave their files; the next front end booked them onto this car)
            foreach (var p in DamageBank.Files()) File.Delete(p);
            AsNew();
            LifeSimManager.Save();
        }

        IEnumerator IntoWall(float kmh, float after)
        {
            var L = resp.Damage;
            float v = kmh / 3.6f;
            var at = NextStart();
            Box("WallLeave" + kmh, at + new Vector3(0f, 0.6f, 14f), new Vector3(6f, 2.4f, 1f), Quaternion.identity);
            car.TeleportTo(at, Quaternion.identity);
            yield return Fixed(0.2f);
            int was = L.incidents.Count;
            car.SetRolling(v);
            hold = true; holdMps = v;
            float t = 0f;
            while (t < 8f && L.incidents.Count == was) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hold = false;
            if (after > 0f) yield return Fixed(after);
        }

        /// <summary>The pause menu opened, its leave row pressed, and the front end reached.</summary>
        IEnumerator LeaveByMenu()
        {
            var pm = Object.FindFirstObjectByType<PauseMenu>();
            var row = typeof(PauseMenu).GetMethod("LeaveOrTow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Check(pm != null && row != null, "  the race has its pause menu and the leave row");
            if (pm == null || row == null) yield break;
            pm.ToolOpen(true);
            for (int i = 0; i < 5; i++) yield return null;
            row.Invoke(pm, null);
            for (int i = 0; i < 600 && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex != 0; i++) yield return null;
            Time.timeScale = 1f;
            for (int i = 0; i < 30; i++) yield return null;
            Check(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex == 0, "  and the front end is up");
        }

        /// <summary>The career car as the disk has it (a fresh start of the game), and which of these hits it knows.</summary>
        string OnDisk(List<int> ids, out int known, out int rows)
        {
            LifeSimManager.Reload();
            owned = LifeSimManager.State.FindCar("r1a#play");
            known = owned == null ? -1 : ids.Count(id => owned.history.Count(e => e.hitId == id) == 1);
            rows = owned == null ? -1 : owned.faults.Count(f => ids.Contains(f.hitId));
            return owned == null ? "the car is gone" : "of " + ids.Count + " hits " + known + " in the history, " + rows + " row(s) of them, body " + owned.carHP.ToString("0.0") + ", paint " +
                                                       owned.paint.ToString("0.0") + ", " + DamageBank.Files().Length + " file(s) left";
        }

        static List<int> Ids(DamageLedger L) => L.incidents.Where(i => i.outcome.Any).Select(i => i.hitId).ToList();

        IEnumerator LeaveRuns()
        {
            LifeSimManager.State.debugMode = true;
            // 1: hit twice, quit from the pause menu
            yield return Enter();
            yield return IntoWall(35f, 1.5f); yield return IntoWall(50f, 1.5f);
            var L = resp.Damage; var ids = Ids(L);
            float score = resp.DamageScore, bodyRows = L.incidents.Sum(i => i.outcome.bodyLoss);
            L.Carried(out float carriedB, out _);
            Note("hit twice: " + string.Join(" | ", L.incidents.Select(Show)) + "; damage score " + score.ToString("0.0"));
            yield return LeaveByMenu();
            string got = OnDisk(ids, out int known, out int rows);
            Check(ids.Count >= 2 && known == ids.Count && rows > 0 && DamageBank.Files().Length == 0, "hit twice, QUIT from the pause menu: the car on the disk knows every hit once", got);
            float rest = Mathf.Max(0f, score - carriedB) * LifeRules.BodyDamagePerHit;
            Check(Mathf.Abs(100f - owned.carHP - bodyRows - rest) < 0.5f && carriedB > 0f, "  a hit counts once: the body lost what the hits' own losses ask and what of the drive's score no hit carries",
                  "lost " + (100f - owned.carHP).ToString("0.0") + ", the hits ask " + bodyRows.ToString("0.0") + ", the whole score " + (score * LifeRules.BodyDamagePerHit).ToString("0.0") + ", the rest of it " + rest.ToString("0.0"));
            // 2: the same, CLEAR ALL FAULTS on the bench before he quits - as it was until today, and as it is
            foreach (bool now in new[] { false, true })
            {
                DamageLedger.ForgetsScore = now;
                yield return Enter();
                yield return IntoWall(35f, 1.5f); yield return IntoWall(50f, 1.5f);
                L = resp.Damage; ids = Ids(L);
                DebugCarOps.ClearFaults(owned);
                DebugCarOps.Commit(LifeSimManager.State, owned);
                yield return Fixed(0.5f);
                yield return LeaveByMenu();
                got = OnDisk(ids, out known, out rows);
                if (now) Check(known == 0 && rows == 0 && owned.carHP > 98f && owned.paint > 95f, "hit twice, CLEAR ALL FAULTS, QUIT: no hit, no row, and the body and the paint as before the hits", got);
                else Check(known == 0 && rows == 0, "the same until 12-26 (the score stayed): no hit and no row either", got);
            }
            // 3: the game is killed 2.5 s after the hit (nothing gets a last word), and every shared thread of the program is busy elsewhere
            yield return Enter();
            bool free = false;
            for (int i = 0; i < 400; i++) System.Threading.ThreadPool.QueueUserWorkItem(_ => { while (!System.Threading.Volatile.Read(ref free)) System.Threading.Thread.Sleep(20); });
            yield return IntoWall(50f, 2.5f);
            ids = Ids(resp.Damage);
            string onDisk = "";
            foreach (var p in LifeSimManager.DamageFiles()) onDisk += File.ReadAllText(p);     // (as the disk stands, nobody waited for)
            Check(ids.Count > 0 && ids.All(id => onDisk.Contains(id.ToString())), "hit, the shared threads all busy: 2.5 s later it is on the disk", DamageBank.Files().Length + " file(s)");
            got = OnDisk(ids, out known, out rows);
            System.Threading.Volatile.Write(ref free, true);
            Check(ids.Count > 0 && known == ids.Count && rows > 0, "  and the game KILLED then: the next start books it", got);
            // 4: the window closed in the moment of the hit (nothing left over from the case before: its row on the same panel would stand for this one's)
            foreach (var p in DamageBank.Files()) File.Delete(p);
            yield return Enter();
            yield return IntoWall(50f, 0.1f);
            ids = Ids(resp.Damage);
            Destroy(resp);
            yield return null; yield return null;
            got = OnDisk(ids, out known, out rows);
            Check(ids.Count > 0 && known == ids.Count && rows > 0, "hit, the window CLOSED a tenth of a second later: the next start books it", got);
        }

        // ---- 12-26: PHYSICS' row CRASHES: NO CATAPULT, the same crash with it off and on: what the book makes of it ----
        /// <summary>Square into a wreck and a barrier at 80, 100 and 120 mph; down on a barrier at 40 mph with the nose up; into a
        /// wreck 80 cm up. Four starts a row, a quarter of a physics step apart, each with the row off and on.</summary>
        IEnumerator FastRuns()
        {
            var sw = typeof(CarController).GetField("NoCatapultOn", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (sw == null) { Note("fast: this source has no row CRASHES: NO CATAPULT"); yield break; }
            bool was = (bool)sw.GetValue(null);
            var rows = new List<(string what, float mph, float up, float nose)>();
            foreach (string what in new[] { "wreck", "barrier" }) foreach (float mph in new[] { 80f, 100f, 120f }) rows.Add((what, mph, 0f, 0f));
            rows.Add(("barrier", 40f, 0.4f, 10f)); rows.Add(("wreck", 60f, 0.8f, 0f)); rows.Add(("wreck", 80f, 0.8f, 0f));
            if (System.Environment.GetEnvironmentVariable("PSX_FAST_UP") == "1") rows.RemoveAll(r => r.up <= 0f);
            // one case, step by step, for whoever works on the rule: "wreck80" and the folder its files go to
            string one = System.Environment.GetEnvironmentVariable("PSX_FAST_ONE"); traceDir = System.Environment.GetEnvironmentVariable("PSX_FAST_TRACE");
            if (!string.IsNullOrEmpty(one)) rows.RemoveAll(r => r.what + r.mph.ToString("0") + (r.up > 0f ? "up" : "") != one);
            if (!string.IsNullOrEmpty(traceDir)) { System.IO.Directory.CreateDirectory(traceDir); System.IO.File.WriteAllLines(System.IO.Path.Combine(traceDir, "car.txt"), CarCard.Of(car.gameObject)); }
            foreach (var r in rows)
                foreach (bool on in new[] { false, true }) { sw.SetValue(null, on); yield return FastRow(r.what, r.mph, r.up, r.nose, on); }
            sw.SetValue(null, was);
        }

        string traceDir;
        static float Lean(Transform t) => Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        IEnumerator FastRow(string what, float mph, float up, float noseUp, bool on)
        {
            // (PSX_FAST_STARTS: more of them, spread over one step of the way all the same)
            int Starts = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_FAST_STARTS"), out int asked) ? Mathf.Clamp(asked, 1, 64) : 4;
            // (PSX_FAST_SPAN 0.0625: only the first sixteenth of that step, where one start of sixteen goes up)
            float span = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_FAST_SPAN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float part) ? part : 1f;
            string name = what + " " + mph.ToString("0") + " mph" + (up > 0f ? ", " + (up * 100f).ToString("0") + " cm up" : "") + (noseUp > 0f ? ", nose " + noseUp.ToString("0") + " deg up" : "") + (on ? " | ON " : " | OFF");
            var box = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float reach = box != null ? (box.center.z + box.size.z * 0.5f) * box.transform.lossyScale.z : 2.1f, v = mph * MphMs;
            int none = 0, over = 0, roofs = 0, through = 0, fails = 0; float dv = 0f, bill = 0f, score = 0f, body = 0f, fly = 0f, n = 0f, back = 0f, high = 0f, deep = 0f;
            var parts = new Dictionary<string, int>();
            for (int k = 0; k < Starts; k++)
            {
                var L = Fresh();
                if (L == null) { Check(false, "fast: no ledger armed"); yield break; }
                var at = NextStart();
                car.TeleportTo(at, Quaternion.identity);
                yield return Fixed(0.5f);
                float rest = rb.position.y, z = rb.position.z + reach + v * (up > 0f ? 0.05f : 0.15f) + k * span * v * Time.fixedDeltaTime / Starts;
                GameObject thing; Rigidbody it = null;
                if (what == "wreck")
                {
                    thing = Box("Wreck", new Vector3(XLane, surfaceY + 0.61f, z + 2.2f), new Vector3(1.8f, 1.2f, 4.4f), Quaternion.identity);
                    thing.layer = 2; it = thing.AddComponent<Rigidbody>(); it.mass = DamageModel.TrafficKg; it.collisionDetectionMode = rb.collisionDetectionMode;
                }
                else thing = Barrier(new Vector3(XLane, surfaceY, z + 0.3f));
                if (up > 0f) car.TeleportTo(new Vector3(XLane, rest + up, rb.position.z), Quaternion.Euler(-noseUp, 0f, 0f));
                car.SetRolling(v); rb.linearVelocity = Vector3.forward * v; rb.angularVelocity = Vector3.zero;
                float top = 0f; bool wreckOver = false;
                var steps = string.IsNullOrEmpty(traceDir) ? null : new List<string>();
                if (steps != null)
                {
                    var c = thing.GetComponentInChildren<Collider>();
                    steps.Add("car " + rb.mass.ToString("0") + " kg, box centre " + (box != null ? box.center.ToString("F3") + " size " + box.size.ToString("F3") : "-") + ", centre of mass " + rb.centerOfMass.ToString("F3") + ", inertia " + rb.inertiaTensor.ToString("F0") + ", gravity " + rb.useGravity +
                              " | road at " + surfaceY.ToString("F3") + " | " + what + ": bounds " + c.bounds.min.ToString("F3") + " to " + c.bounds.max.ToString("F3") + (it != null ? ", " + it.mass.ToString("0") + " kg, gravity " + it.useGravity + ", " + it.collisionDetectionMode : ", fixed"));
                    steps.Add("step;car y;up m/s;ahead m/s;nose deg (up +);spin about x rad/s;roof (1 = upright);lowest corner over the road;throttle;brake;thing y;thing up m/s;thing ahead m/s;thing nose deg;thing lowest corner over the road");
                }
                // (every contact point of the first steps: where the push of the step sat that threw the car up)
                TouchLog touch = null;
                if (steps != null) { touch = rb.gameObject.AddComponent<TouchLog>(); touch.step = () => steps.Count - 2; }
                float Low(Transform b, Vector3 mid, Vector3 size)
                {
                    float lo = float.MaxValue;
                    for (int c = 0; c < 8; c++) lo = Mathf.Min(lo, b.TransformPoint(mid + Vector3.Scale(size * 0.5f, new Vector3((c & 1) == 0 ? 1f : -1f, (c & 2) == 0 ? 1f : -1f, (c & 4) == 0 ? 1f : -1f))).y);
                    return lo - surfaceY;
                }
                for (float t = 0f; t < 3.5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (steps != null && steps.Count < 170)
                        steps.Add(string.Join(";", new[] { (steps.Count - 2).ToString(), rb.position.y.ToString("F3"), rb.linearVelocity.y.ToString("F2"), rb.linearVelocity.z.ToString("F2"), Lean(rb.transform).ToString("F1"), (rb.transform.InverseTransformDirection(rb.angularVelocity).x).ToString("F2"),
                            rb.transform.up.y.ToString("F2"), box != null ? Low(box.transform, box.center, box.size).ToString("F3") : "-", car.throttleInput.ToString("F2"), car.brakeInput.ToString("F2"),
                            it != null ? it.position.y.ToString("F3") : "-", it != null ? it.linearVelocity.y.ToString("F2") : "-", it != null ? it.linearVelocity.z.ToString("F2") : "-", it != null ? Lean(it.transform).ToString("F1") : "-", it != null ? Low(it.transform, Vector3.zero, Vector3.one).ToString("F3") : "-" }));
                    top = Mathf.Max(top, rb.position.y - rest - up);
                    if (it != null && it.transform.up.y < 0.3f) wreckOver = true;
                }
                if (steps != null)
                {
                    string file = System.IO.Path.Combine(traceDir, new string(name.Where(char.IsLetterOrDigit).ToArray()) + "_start" + k);
                    System.IO.File.WriteAllLines(file + ".csv", steps); System.IO.File.WriteAllLines(file + "_contacts.csv", touch.lines); Destroy(touch);
                }
                if (rb.transform.up.y < 0.3f) roofs++;
                if (wreckOver) over++;
                if (what == "barrier" && rb.position.z > z + 1.5f) through++;
                var hits = L.incidents.Where(i => i.outcome.Any).ToList();
                foreach (var i in L.incidents) if (!i.outcome.Any) Note("    (nothing came of: " + Show(i) + ")");
                if (up > 0f) foreach (var i in hits) foreach (var d in DamageBank.Record(i).dents) Note("    a dent " + (d.depth * 100f).ToString("0") + " cm deep at " + d.p.ToString("F2") + ", push " + d.d.ToString("F2") + " (nose " + reach.ToString("0.00") + ") " + DamageModel.ZoneName(i.zone));
                var main = hits.OrderByDescending(i => i.dv).FirstOrDefault();
                if (main == null) none++;
                else
                {
                    dv += main.dv; if (main.fail != DamageRules.FailNone) fails++;
                    foreach (var i in hits) foreach (var row in i.outcome.rows) { string key = row.id + " s" + row.stage; parts.TryGetValue(key, out int c); parts[key] = c + 1; }
                    foreach (var i in hits) foreach (var d in DamageBank.Record(i).dents) { n++; back += reach - d.p.z; high += d.p.y; deep = Mathf.Max(deep, d.depth); }
                    bill += Bill(L, out float b); body += b;
                }
                score += resp.DamageScore; fly = Mathf.Max(fly, top);
                Note("  " + name + " start " + k + ": rose " + top.ToString("0.0") + " m | " + (hits.Count == 0 ? "NO HIT" : string.Join(" | ", hits.Select(i => Show(i) + (i.fail != DamageRules.FailNone ? " FAIL " + DamageRules.FailName(i.fail) : "")))));
                props.Remove(thing); Destroy(thing);
            }
            float s = Starts, m = Mathf.Max(1f, n);
            Note("FAST|" + name + "|hit " + (dv / s).ToString("0.0") + " m/s|body -" + (body / s).ToString("0.0") + "|score " + (score / s).ToString("0.0") + "|bill " + (bill / s).ToString("0") + "|race over " + fails + " of " + Starts +
                 "|dents " + (n / s).ToString("0.0") + ", " + (back / m * 100f).ToString("0") + " cm behind the nose, " + (high / m * 100f).ToString("0") + " cm high, deepest " + (deep * 100f).ToString("0") + " cm" +
                 "|rose " + fly.ToString("0.0") + " m|on its roof " + roofs + "|the wreck turned over " + over + "|past it " + through + "|" + string.Join(", ", parts.OrderBy(p => p.Key).Select(p => p.Key + " x" + p.Value)));
            Check(none == 0, "fast: " + name + ": every crash is in the book", none + " without a hit");
        }

        /// <summary>A concrete barrier straight across, 0.81 m high, as one mesh.</summary>
        GameObject Barrier(Vector3 at)
        {
            var side = new[] { new Vector2(-0.30f, 0f), new Vector2(-0.30f, 0.08f), new Vector2(-0.15f, 0.33f), new Vector2(-0.08f, 0.81f), new Vector2(0.08f, 0.81f), new Vector2(0.15f, 0.33f), new Vector2(0.30f, 0.08f), new Vector2(0.30f, 0f) };
            var vs = new List<Vector3>(); var ts = new List<int>();
            for (int i = 0; i < side.Length; i++)
            {
                Vector2 a = side[i], b = side[(i + 1) % side.Length]; int o = vs.Count;
                vs.Add(new Vector3(-20f, a.y, a.x)); vs.Add(new Vector3(20f, a.y, a.x)); vs.Add(new Vector3(20f, b.y, b.x)); vs.Add(new Vector3(-20f, b.y, b.x));
                ts.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
            }
            var mesh = new Mesh { name = "BarrierAcross" }; mesh.SetVertices(vs); mesh.SetTriangles(ts, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (Vector3.Dot(mesh.normals[4], Vector3.back) < 0f) { ts.Reverse(); mesh.SetTriangles(ts, 0); mesh.RecalculateNormals(); }      // (its faces look out)
            var go = new GameObject("BarrierAcross") { layer = TreeTrunks.SolidLayer };
            go.transform.position = at; go.AddComponent<MeshCollider>().sharedMesh = mesh; props.Add(go);
            return go;
        }

        /// <summary>What a sound career car of this kind pays at the mechanic's for that drive's rows.</summary>
        int Bill(DamageLedger L, out float body)
        {
            var s = LifeSimManager.State;
            var c = CarMarket.MakeOwnedCar(s, CarCatalog.Get(owned.specId), 90, 60000f, 3000);
            c.id = "fast#"; c.faults.Clear(); c.carHP = c.paint = c.radiator = c.engine = c.tires = 90f;
            foreach (var i in L.incidents) if (i.outcome.Any) DamageBank.ApplyIncident(s, c, DamageBank.Record(i));
            int sum = 0;
            foreach (var f in c.faults)
            {
                var q = FaultCatalog.GetQuote(s, c, f, FaultCatalog.Venue.Mechanic);
                if (!q.available) q = FaultCatalog.GetQuote(s, c, f, FaultCatalog.Venue.Dealer);
                sum += q.price;
            }
            body = 90f - c.carHP;
            return sum;
        }

        // ---- 12-26: a hit counts once: five drives, before and after ----

        IEnumerator OnceRuns()
        {
            yield return Enter();
            var L = Fresh(); yield return IntoWall(48.3f, 1.5f); Price("one hit at 30 mph", L); float body30 = tookBody, paint30 = tookPaint;
            L = Fresh(); yield return IntoWall(35f, 1.5f); yield return IntoWall(50f, 1.5f); Price("two hits as in his race", L);
            L = Fresh(); yield return IntoWall(96.6f, 2f); Price("one hit at 60 mph", L);
            Check(tookBody > body30 * 1.2f && tookPaint > paint30 * 1.2f, "a hit at 60 mph takes clearly more than one at 30: body and paint", "body " + body30.ToString("0.0") + " and " + tookBody.ToString("0.0") + ", paint " + paint30.ToString("0.0") + " and " + tookPaint.ToString("0.0"));
            yield return RollRun(); L = resp.Damage; Price("a roll at 37 mph", L);
            L = Fresh();
            var bodyBox = car.GetComponent<CarBody>() != null ? car.GetComponent<CarBody>().box : null;
            float half = bodyBox != null ? bodyBox.size.x * 0.5f * bodyBox.transform.lossyScale.x : 0.86f;
            for (int n = 0; n < 20; n++)
            {
                var at = NextStart();
                Box("Scrape" + n, at + new Vector3(half + 0.05f + 0.2f, 0.4f, 60f), new Vector3(0.4f, 1.2f, 120f), Quaternion.identity);
                car.TeleportTo(at, Quaternion.identity);
                yield return Fixed(0.1f);
                float v = 50f / 3.6f;
                car.SetRolling(v); hold = true; holdMps = v;
                yield return Fixed(0.2f);
                rb.linearVelocity += car.transform.right * 1.5f;
                pushRight = 2f;
                yield return Fixed(0.8f);
                pushRight = 0f; hold = false;
                car.TeleportTo(at + new Vector3(-6f, 0f, 0f), Quaternion.identity);
                yield return Fixed(1.2f);
            }
            Price("twenty small scrapes", L);
        }

        float tookBody, tookPaint;
        /// <summary>What that drive takes off a sound car, and what it costs to put right, with the score on top of the hits (before) and
        /// without counting them twice (after); for a cheap car, his Skyline and a dear one.</summary>
        void Price(string what, DamageLedger L)
        {
            if (L == null) { Check(false, what + ": no ledger"); return; }
            float score = resp.DamageScore; L.Carried(out float cb, out float cp);
            Note("DRIVE " + what + ": " + L.incidents.Count + " hit(s), score " + score.ToString("0.0") + ", carried by hits: body " + cb.ToString("0.0") + ", paint " + cp.ToString("0.0") +
                 " | " + string.Join(" | ", L.incidents.Take(4).Select(Show)));
            var s = LifeSimManager.State;
            foreach (string id in new[] { "honda_civic_1500_3door_cx__79", "nissan_skyline_gts25_type_s__r32___91", "dodge_viper_gts__99" })
            {
                var spec = CarCatalog.Get(id);
                if (spec == null) { Note("  no car " + id); continue; }
                foreach (bool once in new[] { false, true })
                {
                    var c = CarMarket.MakeOwnedCar(s, spec, 90, 60000f, Mathf.RoundToInt(spec.price * 0.6f));
                    c.id = "once#" + what.GetHashCode() + once; c.faults.Clear(); c.carHP = c.paint = c.radiator = c.engine = c.tires = 90f;
                    int worth = CarMarket.CarValue(c);
                    foreach (var i in L.incidents)
                    {
                        if (!i.outcome.Any) continue;
                        var rec = DamageBank.Record(i);
                        if (!once && i.kind == DamageModel.KHit) rec.body /= DamageModel.OverTop(i.zone, i.band, i.dv);      // (before: the table ended at its top band)
                        DamageBank.ApplyIncident(s, c, rec);
                    }
                    LifeRules.ChargeScore(c, score, 0f, once ? cb : 0f, once ? cp : 0f);
                    float body = 90f - c.carHP, paint = 90f - c.paint;
                    if (once) { tookBody = body; tookPaint = paint; }
                    int lost = worth - CarMarket.CarValue(c), rows = 0; float b = body, p = paint;
                    foreach (var f in c.faults)
                    {
                        var q = FaultCatalog.GetQuote(s, c, f, FaultCatalog.Venue.Mechanic);
                        if (!q.available) q = FaultCatalog.GetQuote(s, c, f, FaultCatalog.Venue.Dealer);
                        rows += q.price; if (f.stat == "hp") b -= f.add; else if (f.stat == "paint") p -= f.add;
                    }
                    int work = Mathf.CeilToInt(Mathf.Max(0f, b - 0.5f) / 20f) * LifeRules.ServiceCost(c, 80) + Mathf.CeilToInt(Mathf.Max(0f, p - 0.5f) / 30f) * LifeRules.ServiceCost(c, 60);
                    Note("TABLE|" + what + "|" + spec.name + "|" + (once ? "after" : "before") + "|body -" + body.ToString("0.0") + "|paint -" + paint.ToString("0.0") + "|worth " + worth + " to " + (worth - lost) +
                         "|loses " + lost + "|repair " + (rows + work) + " (" + c.faults.Count + " rows " + rows + ", body and paint work " + work + ")" + (lost < rows + work ? "|LOSES LESS THAN ITS REPAIR" : ""));
                }
            }
        }

        IEnumerator DropRun()
        {
            var L = Fresh();
            var at = NextStart();
            car.TeleportTo(at + Vector3.up * 5f, Quaternion.identity);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            float t = 0f;
            while (t < 6f && (L == null || !L.incidents.Any(i => i.kind == DamageModel.KDrop))) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            yield return Fixed(1.5f);
            if (L == null) { Check(false, "drop: no ledger armed"); yield break; }
            var drop = L.incidents.FirstOrDefault(i => i.kind == DamageModel.KDrop);
            Check(drop != null && drop.dv >= 8.5f && drop.dv <= 11.5f && drop.band == 4,
                  "a 5 m drop: ONE DROP incident at ~9.9 m/s, the frame band",
                  drop != null ? Show(drop) : "none: " + string.Join(" | ", L.incidents.Select(Show)));
            Check(!L.incidents.Any(i => i.kind == DamageModel.KHit && i.zone == DamageModel.ZUnder),
                  "  the belly pulse is the drop's, not a separate hit; the stops strike on their own (" +
                  L.incidents.Count(i => i.kind == DamageModel.KBottom) + " corner strike(s))",
                  string.Join(" | ", L.incidents.Select(Show)));
        }
    }

    /// <summary>The car's contacts, point by point, for the step file (PSX_FAST_TRACE), 40 steps from the start.</summary>
    public class TouchLog : MonoBehaviour
    {
        public System.Func<int> step;
        public readonly List<string> lines = new List<string> { "step;kind;with;push of the whole contact N s (x y z);point x;point y;point z;point over the centre of mass m;point ahead of it m;normal (x y z);gap m;push here N s (x y z)" };
        Rigidbody rb;
        void Awake() { rb = GetComponent<Rigidbody>(); }
        void Log(Collision c, string kind)
        {
            int n = step(); if (n > 40) return;
            var com = rb.worldCenterOfMass;
            for (int i = 0; i < c.contactCount; i++)
            {
                var p = c.GetContact(i);
                lines.Add(string.Join(";", new[] { n.ToString(), kind, c.collider.name, c.impulse.ToString("F0"), p.point.x.ToString("F3"), p.point.y.ToString("F3"), p.point.z.ToString("F3"), (p.point.y - com.y).ToString("F3"), (p.point.z - com.z).ToString("F3"),
                    p.normal.ToString("F3"), p.separation.ToString("F4"), p.impulse.ToString("F0") }));
            }
        }
        void OnCollisionEnter(Collision c) => Log(c, "enter");
        void OnCollisionStay(Collision c) => Log(c, "stay");
    }

    /// <summary>The hardest push the car got from this thing in one step, m/s.</summary>
    public class PushFelt : MonoBehaviour
    {
        public float most;
        void Felt(Collision c) { if (c.rigidbody != null) most = Mathf.Max(most, c.impulse.magnitude / Mathf.Max(1f, c.rigidbody.mass)); }
        void OnCollisionEnter(Collision c) => Felt(c);
        void OnCollisionStay(Collision c) => Felt(c);
    }

    /// <summary>R1a part 2: a barrier section that knows the car touched it.</summary>
    public class RailTouch : MonoBehaviour
    {
        public bool touched;
        /// <summary>When any piece was touched last, and the longest time none was in between.</summary>
        public static float Last = -1f, Pause;
        /// <summary>...how many steps it was touched in, and how often it was let go of and touched again within the time one hit stays open.</summary>
        public static int Steps, Again;
        void Touch() { touched = true; if (Time.time > Last) Steps++; if (Last >= 0f && Time.time - Last > 0.1f && Time.time - Last < DamageModel.MergeSeconds) Again++; if (Last >= 0f) Pause = Mathf.Max(Pause, Time.time - Last); Last = Time.time; }
        void OnCollisionEnter(Collision c) => Touch();
        void OnCollisionStay(Collision c) => Touch();
    }

    /// <summary>
    /// The race census (PSX_DAMAGE_CENSUS = a CSV path, set by the runner):
    /// in play mode every responder runs the located model as a census (it
    /// banks nothing) and each finished incident is a line - car, player or
    /// not, kind, zone, delta-V, band, outcome, the rows' repair price.
    /// </summary>
    [InitializeOnLoad]
    public static class DamagePlayCheck   // named as the file: the runner above then has no editor MonoScript
    {
        static readonly string path = System.Environment.GetEnvironmentVariable("PSX_DAMAGE_CENSUS");

        static DamagePlayCheck()
        {
            if (string.IsNullOrEmpty(path)) return;
            EditorApplication.playModeStateChanged += st =>
            {
                if (st != PlayModeStateChange.EnteredPlayMode) return;
                DamageModel.CensusAll = true;
                DamageModel.IncidentReported -= Log;
                DamageModel.IncidentReported += Log;
            };
            if (!File.Exists(path))
                File.WriteAllText(path, "venue,time,car,player,kind,zone,side,corner,dv,band,glancing,narrow,what,any,scuffonly,cost,outcome,fail,struck\n");
        }

        static void Log(CollisionResponder r, Incident i)
        {
            var c = r != null ? r.GetComponent<CarController>() : null;
            bool player = c != null && RaceManager.Instance != null && RaceManager.Instance.playerCar == c;
            int cost = 0;
            foreach (var row in i.outcome.rows) { var f = FaultCatalog.MakeById(row.id, "jpn"); if (f != null) cost += row.id == DamageModel.GlassId ? DamageHomes.GlassCost(f.cost, 0f, row.stage) :
                                                                                         row.id == DamageModel.PanelId ? DamageHomes.PanelCost(f.cost, 0f, row.stage) : f.cost; }
            if (i.outcome.alignSeverity > 0) cost += 60;
            string Clean(string x) => (x ?? "").Replace(",", " ").Replace("\n", " ");
            var t = TrackCatalog.At(RaceHandoff.TrackIndex);
            File.AppendAllText(path, string.Join(",", new[]
            {
                Clean(t != null ? t.id : "?"), Time.time.ToString("0.0"), Clean(c != null ? c.name : "?"), player ? "1" : "0",
                DamageModel.KindName(i.kind), DamageModel.ZoneName(i.zone), i.side.ToString(), i.corner.ToString(),
                i.dv.ToString("0.00"), i.band.ToString(), i.glancing ? "1" : "0", i.narrow ? "1" : "0", Clean(i.what),
                i.outcome.Any ? "1" : "0", i.outcome.ScuffOnly ? "1" : "0", cost.ToString(), Clean(i.outcome.ToString()),
                DamageRules.FailName(i.fail), i.struck ? "1" : "0",
            }) + "\n");
        }
    }
}

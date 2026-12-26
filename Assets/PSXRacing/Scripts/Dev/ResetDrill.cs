using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// HIS RESET IN FRONT OF THE FIELD, AGAIN AND AGAIN (2026-12-26). A measuring run only: the word <c>reset:N:LEAD</c> of
    /// PerfTour.Still in the finished game, and PSX_RACE_RESETS=N of the race check in the editor.
    ///
    /// Each time: the player's car is stood on the race's line LEAD seconds in front of a rival at speed (the one with the most
    /// others close behind it), brakes on, and the reset is asked for as his key does. Down again it stands another
    /// <see cref="HandS"/> s, a driver's hand, then the autopilot drives. Logged: how long it waited, who came how close, every contact of
    /// the next <see cref="LookS"/> s (and those during the wait), who passed through it, places after <see cref="PlaceS"/> s.
    /// </summary>
    public class ResetDrill : MonoBehaviour
    {
        const float LookS = 5f, PlaceS = 10f, HandS = 0.7f;
        /// <summary>From behind is a hit at the car's last metre, and slower than this (m/s) it is a nudge.</summary>
        const float HitMps = 2f;
        static readonly float[] Leads = { 0.6f, 1.2f, 2.0f, 0.9f, 2.8f, 1.5f, 0.7f, 2.4f, 1.0f, 3.4f };
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static readonly Collider[] near = new Collider[128];

        struct Knock { public float t; public string who; public float mps; public string where; public bool car; }
        readonly List<Knock> knocks = new List<Knock>();
        float half = 2f;

        void OnCollisionEnter(Collision c)
        {
            if (c.contactCount == 0) return;
            var p = c.GetContact(0);
            Vector3 l = transform.InverseTransformPoint(p.point);
            bool isCar = c.rigidbody != null;
            float v = Mathf.Abs(Vector3.Dot(c.relativeVelocity, p.normal));
            if (!isCar && Mathf.Abs(p.normal.y) > 0.7f && v < 4f) return;   // it settles on its wheels
            knocks.Add(new Knock { t = Time.time, who = isCar ? c.rigidbody.name : c.collider.name, mps = v, car = isCar,
                                   where = l.z < 1f - half ? "rear" : l.z > half - 1f ? "front" : "side" });
        }

        static string N(float v, string f = "0.0") => v.ToString(f, CI);

        /// <param name="say">Where the lines go.</param>
        /// <param name="lead">Seconds to the rival behind; 0: a table of ten, 0.6 to 3.4 s.</param>
        /// <param name="shot">A picture asked for (the first three times: while it waits, down again with the blink, and just after it).</param>
        public static IEnumerator Run(int times, float lead, System.Action<string> say, System.Action<string> shot = null)
        {
            var rm = RaceManager.Instance; var me = rm != null ? rm.playerCar : null; var path = rm != null ? rm.path : null;
            if (me == null || path == null || path.Count == 0) { say("RESETS: no race here"); yield break; }
            var ear = me.gameObject.AddComponent<ResetDrill>();
            var box = me.GetComponent<BoxCollider>(); if (box != null) ear.half = box.size.z * 0.5f;
            var ai = me.GetComponent<AIDriver>();
            var step = new WaitForFixedUpdate();
            var used = new Dictionary<CarController, int>();
            string rule = !AIDriver.PlayerRejoinOn ? "OFF" : RaceManager.PlayerRejoinHoldS > 0f ? "WAIT" : "ON";
            int done = 0, rear = 0, touched = 0, inWait = 0, lostAll = 0, waits = 0, passes = 0, still0 = ResetPass.StillIn, out0 = ResetPass.RanOut;
            float worst = 0f, longest = 0f, waitSum = 0f, passMost = 0f, upMost = 0f;
            say($"RESETS: {times} asked for, OTHER CARS PASS THROUGH YOU {rule}");
            while (rm.State == RaceManager.RaceState.Countdown) yield return null;
            for (float t0 = Time.time; Time.time - t0 < 12f && rm.State == RaceManager.RaceState.Racing;) yield return step;
            for (int k = 0; k < times; k++)
            {
                // ---- the rival, and the place in front of it
                float want = lead > 0f ? lead : Leads[k % Leads.Length];
                CarController who = null; int at = 0, from = 0;
                for (float t0 = Time.time; who == null;)
                {
                    if (rm.State != RaceManager.RaceState.Racing || me == null || CarOut.Is(me)) break;
                    who = Pick(rm, me, path, want, used, out at, out from);
                    if (who == null) { if (Time.time - t0 > 60f) break; yield return new WaitForSeconds(0.25f); }
                }
                if (who == null) { say($"RESETS: over after {done} (race {rm.State}, nobody at speed on the line any more)"); break; }
                used[who] = used.TryGetValue(who, out int u) ? u + 1 : 1;

                // ---- stood there, brakes on, nobody at the wheel
                if (ai != null) ai.enabled = false;
                if (!DriveSession.TryPlace(me, path.GetPoint(at), path.GetRotation(at)))
                    me.TeleportTo(path.GetPoint(at) + Vector3.up * CarController.ResetLift, path.GetRotation(at));
                var prog = rm.GetProgress(me); if (prog != null) prog.nearestIdx = at;
                if (!CareerDrive.ResetAllowed) { say("RESETS: this drive has no reset (a career)"); break; }   // (his key would not put him back either)
                Still(me);
                yield return step;
                float sp = Mathf.Max(path.spacing, 0.5f), gap = Mathf.Max(0f, (at - from) * sp), v0 = who.Body.linearVelocity.magnitude;
                var ahead = new List<CarController>(); var behind = new List<CarController>();
                int mine = path.NearestIndex(me.transform.position, at);
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == me || o.Body == null || Gone(rm, o)) continue;
                    if (path.NearestIndex(o.transform.position) > mine) ahead.Add(o); else behind.Add(o);
                }

                // ---- his key
                ear.knocks.Clear();
                int tele = me.TeleportCount, pass0 = ResetPass.Count; float key = Time.time, down = -1f, look = float.MaxValue, lookAt = 0f, lookV = 0f, up = 0f;
                string lookWho = "-"; var through = new List<string>(); bool shotWait = false, shotDown = false, shotDark = false, hand = false;
                DriveSession.Respawn(me, "the reset drill");
                if (me.TeleportCount != tele) down = Time.time;
                while (Time.time - (down >= 0f ? down : key) < (down >= 0f ? PlaceS : 6f))
                {
                    if (down < 0f || Time.time - down < HandS) Still(me);
                    else if (!hand) { hand = true; if (ai != null) { ai.enabled = true; ai.ReseedPath(); } }
                    yield return step;
                    if (me == null) yield break;
                    if (down < 0f && me.TeleportCount != tele) down = Time.time;
                    if (shot != null && k < 3 && !shotWait && down < 0f && Time.time - key > 0.4f) { shotWait = true; yield return null; shot("reset" + k + "_wait"); }
                    if (shot != null && k < 3 && !shotDown && down >= 0f && Time.time - down > 0.15f && !(me.TryGetComponent(out ResetPass lit) && lit.Dark)) { shotDown = true; shot("reset" + k + "_down"); }
                    if (shot != null && k < 3 && !shotDark && down >= 0f && Time.time - down > 0.3f && me.TryGetComponent(out ResetPass pass) && pass.Dark) { shotDark = true; shot("reset" + k + "_blink"); }
                    if (down < 0f || Time.time - down > LookS) continue;
                    up = Mathf.Max(up, me.Body.linearVelocity.y);
                    int n = Physics.OverlapSphereNonAlloc(me.Body.position, 60f, near, 1 << 2, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var rb = near[i].attachedRigidbody; if (rb == null || rb == me.Body) continue;
                        Vector3 d = rb.position - me.Body.position; d.y = 0f; float m = d.magnitude;
                        if (m < look) { look = m; lookWho = rb.name; lookAt = Time.time - down; lookV = rb.linearVelocity.magnitude; }
                        if (box != null && near[i] is BoxCollider && Physics.ComputePenetration(box, me.Body.position, me.Body.rotation, near[i], rb.position, rb.rotation, out _, out float deep) && deep > 0.15f && !through.Contains(rb.name)) through.Add(rb.name);
                    }
                }
                if (ai != null && !ai.enabled) { ai.enabled = true; ai.ReseedPath(); }
                if (down < 0f) { say($"RESET {k + 1}: wp {at}: NOT put back in 6 s"); continue; }

                // ---- what came of it
                done++;
                float waited = down - key; if (waited > 0.05f) { waits++; waitSum += waited; longest = Mathf.Max(longest, waited); }
                bool passed = ResetPass.Count > pass0; if (passed) { passes++; passMost = Mathf.Max(passMost, ResetPass.LastS); }
                int now = path.NearestIndex(me.transform.position), lost = 0;
                foreach (var o in behind) if (o != null && !Gone(rm, o) && path.NearestIndex(o.transform.position) > now) lost++;
                foreach (var o in ahead) if (o != null && !Gone(rm, o) && path.NearestIndex(o.transform.position) < now) lost--;
                lostAll += lost; upMost = Mathf.Max(upMost, up);
                var s = new StringBuilder(); bool rearHit = false, any = false, early = false;
                foreach (var h in ear.knocks)
                {
                    float t = h.t - down; if (t > LookS) continue;
                    s.Append($"{(s.Length > 0 ? "; " : "")}{h.who} {(h.car ? h.where + " " : "")}{(t < 0f ? "while waiting" : "after " + N(t) + " s")} at {N(h.mps * 2.237f, "0")} mph");
                    if (!h.car) continue;
                    if (t < 0f) { early = true; continue; }
                    any = true; if (h.where == "rear" && h.mps >= HitMps) { rearHit = true; worst = Mathf.Max(worst, h.mps); }
                }
                if (rearHit) rear++; if (any) touched++; if (early) inWait++;
                say($"RESET {k + 1} [{rule}] wp {at} at {me.transform.position.ToString("0", CI)}: {who.name} {N(gap, "0")} m behind at {N(v0 * 2.237f, "0")} mph | waited {N(waited)} s | closest {lookWho} {N(look)} m (middle to middle) after {N(lookAt)} s at {N(lookV * 2.237f, "0")} mph | " +
                    $"{(passed ? "passed through for " + N(ResetPass.LastS) + " s" : "no pass")}, in it: {(through.Count > 0 ? string.Join(", ", through) : "nobody")} | contacts in {N(LookS, "0")} s: {(s.Length > 0 ? s.ToString() : "none")} | places lost {lost} | up at most {N(up)} m/s");
            }
            say($"RESETS SUM rule={rule} resets={done} hitFromBehind={rear} worstMph={N(worst * 2.237f, "0")} anyCarContact={touched} hitWhileWaiting={inWait} waited={waits} longestWaitS={N(longest, "0.00")} meanWaitS={N(waits > 0 ? waitSum / waits : 0f, "0.00")} " +
                $"placesLost={lostAll} passes={passes} longestPassS={N(passMost, "0.00")} timeUpWithACarComing={ResetPass.RanOut - out0} stillInHimThen={ResetPass.StillIn - still0} upMostMps={N(upMost)}");
            if (ear != null) Destroy(ear);
        }

        static void Still(CarController c) { c.steerInput = 0f; c.throttleInput = 0f; c.brakeInput = 1f; c.handbrakeInput = false; }

        static bool Gone(RaceManager rm, CarController c) { var p = rm.GetProgress(c); return p == null || p.retired || p.finished; }

        /// <summary>A rival at speed along the line with the most others within 120 m behind it (each used once more counts less), and
        /// room for a car where it will be in <paramref name="want"/> seconds.</summary>
        static CarController Pick(RaceManager rm, CarController me, TrackPath path, float want, Dictionary<CarController, int> used, out int at, out int from)
        {
            at = from = 0; CarController best = null; float most = float.MinValue;
            float sp = Mathf.Max(path.spacing, 0.5f); int n = path.Count, end = path.HasEnds ? (path.finishIndex > 0 ? path.finishIndex : n) - Mathf.CeilToInt(150f / sp) : n;
            foreach (var o in rm.allCars)
            {
                if (o == null || o == me || o.Body == null || Gone(rm, o)) continue;
                float v = o.Body.linearVelocity.magnitude; if (v < 11f) continue;
                int i = path.NearestIndex(o.transform.position);
                Vector3 off = path.GetPoint(i) - o.transform.position; off.y = 0f;
                if (off.sqrMagnitude > 64f || Vector3.Dot(o.Body.linearVelocity, path.GetTangent(i)) < 0.85f * v) continue;
                int j = i + Mathf.RoundToInt(Mathf.Max(want * v, 9f) / sp);
                if (j >= end) continue;
                Vector3 p = path.GetPoint(j) + Vector3.up;
                bool room = true;
                int hits = Physics.OverlapBoxNonAlloc(p, new Vector3(1.6f, 1f, 5f), near, path.GetRotation(j), 1 << 2, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits; h++) if (near[h].attachedRigidbody != null && near[h].attachedRigidbody != me.Body) { room = false; break; }
                if (!room) continue;
                int tail = 0;
                foreach (var q in rm.allCars)
                {
                    if (q == null || q == me || q == o || Gone(rm, q)) continue;
                    float d = (i - path.NearestIndex(q.transform.position)) * sp;
                    if (d > 0f && d < 120f) tail++;
                }
                float score = tail - (used.TryGetValue(o, out int u) ? u * 0.7f : 0f);
                if (score > most) { most = score; best = o; at = j; from = i; }
            }
            return best;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SET DOWN, AND NOBODY RUNS INTO HIM (2026-12-26). His Beech Gap race of today: his reset twice (wp 645 and 770), hit from
    /// behind half a second later at 44 and 36 mph by a rival 13 m away that was already braking. A wait for a gap
    /// (<see cref="RaceManager.PlayerRejoinHoldS"/>) does not cure that alone, and it cost him places: it is 0 now.
    ///
    /// So for a moment after the player's reset the other cars and he pass through each other, both ways: until none overlaps him
    /// and none comes at him that is closer than <see cref="GapS"/>, <see cref="MostS"/> at most. His car is drawn as always, with a short
    /// blink. Road, walls, trees and signs stay solid: only pairs of his colliders with another CAR's are taken out, one by one.
    /// Where a wait is set it holds from his key on: he may be standing on the road, right where they come.
    ///
    /// A car that still stands in him when the time is up stays out until the two are <see cref="ApartM"/> apart: contact given back
    /// inside an overlap throws both cars.
    ///
    /// Only in a race, only the player's reset, and only with the row AFTER A RESET: OTHER CARS PASS THROUGH YOU on.
    /// </summary>
    public class ResetPass : MonoBehaviour
    {
        public const float MostS = 5f, GapS = 2f, ApartM = 0.3f;
        /// <summary>How far round him it looks: two seconds at 150 mph and a car's length.</summary>
        const float ReachM = 140f;
        const float BlinkEveryS = 0.7f, BlinkS = 0.09f;
        const int CarLayer = 1 << 2;

        CarController car;
        BoxCollider box;
        float since = -1f;
        bool waiting;
        readonly List<Collider> mine = new List<Collider>(4), others = new List<Collider>(16);
        readonly List<Renderer> looks = new List<Renderer>(32), dark = new List<Renderer>(32);
        static readonly Collider[] near = new Collider[192], touching = new Collider[32];
        int touchN;

        /// <summary>The cars pass through him now.</summary>
        public bool On => since >= 0f;
        /// <summary>His car is out of the picture in this frame: the blink.</summary>
        public bool Dark => dark.Count > 0;

        /// <summary>For the harness: how often, how long the last and the longest took (s), how often the time ran out with a car
        /// still coming, and how often a car still stood in him then.</summary>
        public static int Count { get; private set; }
        public static float LastS { get; private set; }
        public static float LongestS { get; private set; }
        public static int RanOut { get; private set; }
        public static int StillIn { get; private set; }
        static int lines;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { Count = RanOut = StillIn = lines = 0; LastS = LongestS = 0f; }

        /// <summary>DriveSession.RespawnNow: the car stands on the road again.</summary>
        internal static void After(CarController c)
        {
            var rm = RaceManager.Instance;
            if (!AIDriver.PlayerRejoinOn || c == null || c.Body == null || rm == null || c != rm.playerCar || rm.State != RaceManager.RaceState.Racing) return;
            Of(c).Begin(c, false);
        }

        /// <summary>RaceManager.HoldsReset: he asked, and waits for a gap where he is.</summary>
        internal static void Waiting(CarController c) { if (c != null && c.Body != null) Of(c).Begin(c, true); }

        static ResetPass Of(CarController c) => c.TryGetComponent(out ResetPass p) ? p : c.gameObject.AddComponent<ResetPass>();

        void Begin(CarController c, bool waits)
        {
            waiting = waits;
            car = c; box = c.GetComponent<BoxCollider>();
            Light();
            mine.Clear();
            foreach (var k in c.GetComponentsInChildren<Collider>()) if (!k.isTrigger && k.attachedRigidbody == c.Body) mine.Add(k);
            looks.Clear(); c.GetComponentsInChildren(false, looks);
            since = Time.time; passed = others.Count;
            enabled = true;
            Step();   // before the next physics step, not after it
            if (since >= 0f && !waiting) Count++;
        }

        int passed;

        void FixedUpdate() { if (car == null || car.Body == null) enabled = false; else Step(); }

        void Step()
        {
            Vector3 half = box != null ? box.size * 0.5f : new Vector3(0.86f, 0.5f, 2.05f), mid = box != null ? box.center : new Vector3(0f, 0.72f, 0.05f);
            Vector3 at = car.Body.position + car.Body.rotation * mid;
            touchN = Physics.OverlapBoxNonAlloc(at, half + Vector3.one * ApartM, touching, car.Body.rotation, CarLayer, QueryTriggerInteraction.Ignore);

            if (since >= 0f)
            {
                if (waiting && (RaceManager.Instance == null || !RaceManager.Instance.ResetWaits)) { waiting = false; since = Time.time; }   // (the race ended meanwhile)
                bool busy = waiting;
                for (int i = 0; i < touchN && !busy; i++) busy = IsCar(touching[i]);
                int n = Physics.OverlapSphereNonAlloc(at, ReachM, near, CarLayer, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n && !busy; i++) busy = IsCar(near[i]) && Comes(near[i].attachedRigidbody, at);
                float t = Time.time - since;
                if (busy && (waiting || t < MostS))
                {
                    for (int i = 0; i < n; i++) if (IsCar(near[i])) Through(near[i]);
                }
                else Over(t, busy);
            }
            if (since >= 0f) return;
            for (int i = others.Count - 1; i >= 0; i--)
            {
                var o = others[i];
                if (o != null)
                {
                    if (Touches(o)) continue;   // it stands in him: not yet
                    bool there = o.enabled && o.gameObject.activeInHierarchy, off = false;   // (a traffic car put away: the engine has forgotten the pair)
                    foreach (var m in mine)
                    {
                        if (m == null) continue;
                        if (there) Physics.IgnoreCollision(m, o, false); else off |= Physics.GetIgnoreCollision(m, o);
                    }
                    if (off) continue;
                }
                others.RemoveAt(i);
            }
            if (others.Count == 0) enabled = false;
        }

        /// <summary>A CAR, nothing else that moves (a knocked-over sign, a box): a racer, or a traffic car, which has its lamps on the
        /// same object. Road, rails, walls and bridges have no body at all, so they are never even looked at.</summary>
        bool IsCar(Collider c)
        {
            var b = c != null ? c.attachedRigidbody : null;
            return b != null && b != car.Body && (b.TryGetComponent(out CarController _) || b.TryGetComponent(out CarLights _));
        }

        bool Touches(Collider c) { for (int i = 0; i < touchN; i++) if (touching[i] == c) return true; return false; }

        /// <summary>Taken out again each step: a traffic car that is put away and brought back has forgotten it.</summary>
        void Through(Collider o)
        {
            foreach (var m in mine)
                if (m != null && !Physics.GetIgnoreCollision(m, o)) Physics.IgnoreCollision(m, o, true);
            if (!others.Contains(o)) { others.Add(o); passed++; }
        }

        /// <summary>It is under way towards him and here within <see cref="GapS"/>. Its OWN way counts: whoever he drives into
        /// does not "come at him". The further off, the more room beside its line: the road between them may bend.</summary>
        bool Comes(Rigidbody o, Vector3 at)
        {
            Vector3 r = o.position - at;
            if (Mathf.Abs(r.y) > 6f && Mathf.Abs(r.y) > 0.25f * r.magnitude) return false;   // a road above or below
            r.y = 0f; float dist = r.magnitude;
            if (dist < 0.5f) return true;
            Vector3 to = r / -dist, v = o.linearVelocity, w = v - car.Body.linearVelocity; v.y = w.y = 0f;
            if (Vector3.Dot(v, to) < 2f) return false;
            float closing = Vector3.Dot(w, to);
            if (closing < 0.5f || (dist - 4.6f) / closing > GapS) return false;
            float beside = Vector3.Cross(w.normalized, r).magnitude;
            return beside < 2.4f + 0.3f * Mathf.Max(0f, dist - 10f);
        }

        void Over(float t, bool busy)
        {
            since = -1f; Light();
            LastS = t; if (t > LongestS) LongestS = t;
            if (passed == 0) return;
            int still = 0;
            foreach (var o in others) if (o != null && Touches(o)) still++;
            if (busy) RanOut++;
            if (still > 0) StillIn++;
            if ((t > 0.05f || still > 0) && ++lines <= 60) Debug.Log($"[Race] {car.name}: the others passed through for {t:0.0} s after the reset ({passed} near){(busy ? ", time up" : "")}{(still > 0 ? $", {still} still in him: no contact until apart" : "")}");
        }

        // ------------------------------------------------------------------ the blink

        void Update()
        {
            bool want = since >= 0f && Time.timeScale > 0f && (Time.time - since) % BlinkEveryS < BlinkS && ChaseCamera.Current != ChaseCamera.View.Cockpit &&
                        ChaseCamera.Current != ChaseCamera.View.Hood && ChaseCamera.Current != ChaseCamera.View.Bumper && !RaceReplay.Playing;
            if (want == dark.Count > 0) return;
            if (!want) { Light(); return; }
            foreach (var r in looks)
                if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; dark.Add(r); }
        }

        void Light() { foreach (var r in dark) if (r != null) r.forceRenderingOff = false; dark.Clear(); }

        void OnDisable() => Light();
    }
}

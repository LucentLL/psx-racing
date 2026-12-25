using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT PUT A RIVAL OUT (airace2, 2026-12-25; the owner's coordinator: "for each one that goes out write down where, at what
    /// speed and what it hit"). Every hit of 10 m/s and more in the race play check gets one cause: PUT BACK (either car was set
    /// down on the road under four seconds before), THROWN (the road or a curb took speed off a car that stood on its wheels),
    /// LANDING (it came down after a flight), SPEED into a wall, a rival or a traffic car on a car that was being driven.
    /// </summary>
    internal class CrashCauses
    {
        const float PutBackS = 4f, FlightS = 0.25f;
        readonly Dictionary<CarController, float> putBack = new Dictionary<CarController, float>(), airSince = new Dictionary<CarController, float>(), landed = new Dictionary<CarController, float>(), flew = new Dictionary<CarController, float>();
        readonly Dictionary<CarController, Queue<float>> speeds = new Dictionary<CarController, Queue<float>>();
        readonly Dictionary<CarController, (float speed, string cause)> worst = new Dictionary<CarController, (float, string)>();
        readonly Dictionary<string, int> hits = new Dictionary<string, int>(), outs = new Dictionary<string, int>();
        readonly Dictionary<CarController, (Vector3 at, float v0, float vy)> offAt = new Dictionary<CarController, (Vector3, float, float)>();
        readonly List<string> flights = new List<string>();
        public string Flights() => $"FLIGHTS over 0.4 s ({flights.Count}), where each left the ground: {string.Join(" | ", flights)}";
        struct Later { public CarController c; public float at, v0; public string head; }
        readonly List<Later> later = new List<Later>();

        /// <summary>Heard AFTER the car was moved: a flight the put-back ended is noted from its last place in the air.</summary>
        public void PutBack(CarController c)
        {
            if (airSince.TryGetValue(c, out float t)) Flight(c, Time.time - t, lastAt.TryGetValue(c, out var p) ? p : c.transform.position, " UNTIL IT WAS PUT BACK");
            putBack[c] = Time.time; airSince.Remove(c);
            if (speeds.TryGetValue(c, out var q)) q.Clear();   // the jump is not a speed
        }

        void Flight(CarController c, float s, Vector3 to, string how)
        {
            if (s > 0.4f && offAt.TryGetValue(c, out var o))
                flights.Add($"{c.name} x {o.at.x:0} z {o.at.z:0} {o.v0 * 3.6f:0} km/h, up {o.vy:0.0} m/s, {s:0.0} s, {(to - o.at).magnitude:0} m{how}");
        }
        readonly Dictionary<CarController, Vector3> lastAt = new Dictionary<CarController, Vector3>();

        /// <summary>Every physics step.</summary>
        public void Step(IEnumerable<CarController> cars)
        {

            foreach (var c in cars)
            {
                if (c == null || c.Body == null) continue;
                if (!speeds.TryGetValue(c, out var q)) speeds[c] = q = new Queue<float>();
                q.Enqueue(c.Body.linearVelocity.magnitude); while (q.Count > 6) q.Dequeue();
                if (!c.anyWheelGrounded) { if (!airSince.ContainsKey(c)) { airSince[c] = Time.time; offAt[c] = (c.transform.position, q.Peek(), c.Body.linearVelocity.y); } }
                else if (airSince.TryGetValue(c, out float t)) {
                    flew[c] = Time.time - t; landed[c] = Time.time; airSince.Remove(c);
                    Flight(c, flew[c], c.transform.position, "");
                }
                lastAt[c] = c.transform.position;
            }
            for (int i = later.Count - 1; i >= 0; i--)
            {
                var l = later[i]; if (Time.time < l.at) continue;
                RacePlayCheck.Note($"    {l.head}, 0.3 s later {(l.c != null && l.c.Body != null ? l.c.Body.linearVelocity.magnitude * 3.6f : 0f):0} km/h, up {(l.c != null ? l.c.transform.up.y : 0f):0.0}");
                later.RemoveAt(i);
            }
        }

        bool JustPutBack(CarController c) => c != null && putBack.TryGetValue(c, out float t) && Time.time - t < PutBackS;

        public void Hit(CarController c, float speed, string kind, string what, CarController other)
        {
            if (c == null) return;
            float air = airSince.TryGetValue(c, out float a) ? Time.time - a : landed.TryGetValue(c, out float l) && Time.time - l < 0.1f ? flew[c] : 0f;
            float v0 = speeds.TryGetValue(c, out var q) && q.Count > 0 ? q.Peek() : 0f;
            bool ground = what.StartsWith("Road") || what.StartsWith("Terrain") || what.StartsWith("Ground") || what.Contains("Curb") || what.Contains("Kerb") || what.Contains("Walk") || what.Contains("Median") || what.Contains("Land");
            string cause = kind == "car" || kind == "traffic"
                ? (JustPutBack(c) || JustPutBack(other) ? "PUT BACK in front of a " + (kind == "car" ? "rival" : "traffic car") : air > FlightS ? "THROWN into a " + (kind == "car" ? "rival" : "traffic car") : kind == "car" ? "RIVAL" : "TRAFFIC")
                : air > FlightS ? "LANDING after a flight" : ground ? "THROWN: the road itself took it, on its wheels" : "WALL or post";
            hits[cause] = hits.TryGetValue(cause, out int n) ? n + 1 : 1;
            if (!worst.TryGetValue(c, out var w) || speed > w.speed) worst[c] = (speed, $"{cause} ({what}, {v0 * 3.6f:0} km/h{(air > FlightS ? $", {air:0.0} s in the air" : "")})");
            later.Add(new Later { c = c, at = Time.time + 0.3f, v0 = v0, head = $"cause {c.name}: {cause}; {v0 * 3.6f:0} km/h before, {air:0.0} s in the air" });
        }

        public string Out(CarController c)
        {
            string s = worst.TryGetValue(c, out var w) ? w.cause : "no hit of 10 m/s seen";
            string k = s.Contains(" (") ? s.Substring(0, s.IndexOf(" (")) : s;
            outs[k] = outs.TryGetValue(k, out int n) ? n + 1 : 1;
            return s;
        }

        static string List(Dictionary<string, int> d)
        {
            var sb = new StringBuilder();
            foreach (var kv in d) sb.Append(sb.Length > 0 ? "; " : "").Append(kv.Value).Append(" x ").Append(kv.Key);
            return sb.Length > 0 ? sb.ToString() : "none";
        }
        public string Summary() => $"CAUSES hits of 10 m/s and more: {List(hits)} | rivals out: {List(outs)}";
    }
}

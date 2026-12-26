using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE FLIGHT LOG FOR ANY RACE (physics-1225). PSX_FLIGHTLOG=file: in play mode every car gets an ear that only listens and
    /// reads. A line for each car that rises more than 3 ft over the ground, leans past 90 degrees, or changes its speed by more
    /// than 5 m/s in one step: when, where (the city's own metres where the world is shifted), how fast, how high, and the last
    /// contacts before it with their collider, normal, push and depth under the road. It needs nothing of the physics branch and
    /// changes nothing in the game: a race with it is the race without it.
    /// </summary>
    [InitializeOnLoad]
    public static class FlightLog
    {
        static readonly string file = System.Environment.GetEnvironmentVariable("PSX_FLIGHTLOG");
        static FlightLog() { if (!string.IsNullOrEmpty(file)) EditorApplication.update += Watch; }
        static float next;
        static void Watch()
        {
            if (!EditorApplication.isPlaying) { next = 0f; return; }
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 1f;
            foreach (var c in Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude))
                if (c.GetComponent<FlightEar>() == null) { var e = c.gameObject.AddComponent<FlightEar>(); e.car = c; e.rb = c.GetComponent<Rigidbody>(); Say($"listening to {c.name} ({(c.GetComponent<AIDriver>() != null ? "rival" : "player")}), controllers on it: {c.GetComponents<CarController>().Length}"); }
        }
        public static void Say(string s) { File.AppendAllText(file, s + "\n"); Debug.Log("[FLIGHT] " + s); }
    }

    public class FlightEar : MonoBehaviour
    {
        public CarController car; public Rigidbody rb;
        struct Touch { public float t, push, deep; public string by; public Vector3 n, at; public int layer; }
        readonly Queue<Touch> last = new Queue<Touch>(); Vector3 was, wasPos; bool has, up; float t0, peak, tilt, v0, rise0; Vector3 at0, dir0; string before = ""; float quiet; int teleports;
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static string F(float f, string s = "0.0") => f.ToString(s, CultureInfo.InvariantCulture);
        static string P(Vector3 p) => $"({F(p.x)}, {F(p.y)}, {F(p.z)})";
        void OnCollisionEnter(Collision c) => Hear(c);
        void OnCollisionStay(Collision c) => Hear(c);
        void Hear(Collision c)
        {
            float m = c.impulse.magnitude / Mathf.Max(1f, rb.mass); if (m < 0.3f || c.contactCount == 0) return; var k = c.GetContact(0);
            float deep = c.gameObject.layer != 8 && Physics.Raycast(k.point + Vector3.up * 1.5f, Vector3.down, out var h, 4f, 1 << 8, QueryTriggerInteraction.Ignore) ? h.point.y - k.point.y : 0f;
            last.Enqueue(new Touch { t = Time.time, push = m, by = c.collider.name + (c.rigidbody != null ? " (" + c.rigidbody.name + ")" : ""), n = k.normal, at = k.point, layer = c.gameObject.layer, deep = deep });
            while (last.Count > 6) last.Dequeue();
        }
        string Contacts()
        {
            string s = ""; foreach (var k in last) if (Time.time - k.t < 1.5f) s += $"\n      {F((Time.time - k.t) * 1000f, "0")} ms before: {k.by} layer {k.layer} n({F(k.n.x, "0.00")},{F(k.n.y, "0.00")},{F(k.n.z, "0.00")}) push {F(k.push)} m/s at {P(k.at)}{(k.deep > 0.02f ? $", {F(k.deep, "0.00")} m UNDER the road" : "")}";
            return s == "" ? "\n      no contact of the body in the 1.5 s before" : s;
        }
        float Height()
        {
            int n = Physics.RaycastNonAlloc(rb.position + Vector3.up * 0.5f, Vector3.down, hits, 300f, ~((1 << 2) | (1 << 9)), QueryTriggerInteraction.Ignore); float best = 1e9f;
            for (int i = 0; i < n; i++) best = Mathf.Min(best, hits[i].distance - 0.5f); return n == 0 ? float.NaN : best;
        }
        void FixedUpdate()
        {
            Vector3 v = rb.linearVelocity; float step = Time.fixedDeltaTime;
            bool put = has && (rb.position - wasPos).magnitude > was.magnitude * step * 3f + 2f;   // set down somewhere else: no flight, no hit
            if (put) { teleports++; up = false; last.Clear(); FlightLog.Say($"{F(Time.time)} s {name}: put from {P(wasPos)} to {P(rb.position)}"); }
            else if (has && (v - was).magnitude > 5f && Time.time > quiet) { quiet = Time.time + 0.3f; FlightLog.Say($"{F(Time.time)} s {name}: speed changed by {F((v - was).magnitude)} m/s in one step, from {P(was)} to {P(v)} at {P(rb.position)}{Contacts()}"); }
            was = v; wasPos = rb.position; has = true;
            float h = Height(), a = Vector3.Angle(transform.up, Vector3.up);
            if (float.IsNaN(h)) { if (Time.time > quiet) { quiet = Time.time + 2f; FlightLog.Say($"{F(Time.time)} s {name}: NO GROUND under it at {P(rb.position)} v {P(v)}"); } return; }
            bool off = h > 0.35f || a > 60f;
            if (off && !up) { up = true; t0 = Time.time; at0 = rb.position; v0 = v.magnitude; dir0 = v; peak = h; tilt = a; before = Contacts(); }
            else if (up)
            {
                peak = Mathf.Max(peak, h); tilt = Mathf.Max(tilt, a);
                if (!off || Time.time - t0 > 12f)
                {
                    up = false; if (peak * 3.28084f > 3f || tilt > 90f)
                        FlightLog.Say($"{F(Time.time)} s {name}: FLIGHT {F(peak * 3.28084f)} ft high, leaned {F(tilt, "0")} deg, {F(Time.time - t0, "0.00")} s, from {P(at0)} at {F(v0 / 0.44704f, "0")} mph (climb {F(dir0.y)} m/s){before}");
                }
            }
        }
    }
}

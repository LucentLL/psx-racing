using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// NOBODY GOES THROUGH ANYTHING (airace2, 12-25; the coordinator: "hits on concrete, rails and cars with the depth"). On every
    /// car in the race play check; it listens and reads only. The deepest contact with a wall or rail, with a car, with traffic
    /// and with the road or ground; the pushes that came across a gap (nothing was touched: the rivals' look-ahead collision
    /// mode); and whether the car's centre ever passed through a wall's face between two steps.
    /// </summary>
    public static class RaceEar
    {
        /// <summary>Whether Unity lets the ear be attached at all: asked before the course is stood up, not at the green.</summary>
        public static bool Works()
        {
            var g = new GameObject("RaceEarTest"); bool ok = g.AddComponent<RaceEarOnCar>() != null; Object.Destroy(g); return ok;
        }
    }

    /// <summary>(Behind the class named after the file: Unity will not attach a class it takes for the file's own editor script.)</summary>
    public class RaceEarOnCar : MonoBehaviour
    {
        CarController car; Rigidbody rb; Vector3 was; bool has; int skip;
        static readonly string[] Kinds = { "wall or rail", "car", "traffic", "road or ground" };
        readonly float[] deep = new float[4], secs = new float[4], push = new float[4]; readonly string[] deepAt = new string[4];
        int ghosts, ghostHard; float ghostWorst, ghostGap; string ghostAt = "";
        readonly List<string> through = new List<string>();

        public static void On(IEnumerable<CarController> cars)
        {
            foreach (var c in cars) if (c != null && c.GetComponent<RaceEarOnCar>() == null) { var e = c.gameObject.AddComponent<RaceEarOnCar>(); if (e == null) { RacePlayCheck.Note("  EARS: Unity would not attach them"); return; } e.car = c; e.rb = c.Body; }
        }
        static bool Ground(string s) => s.StartsWith("Road") || s.StartsWith("Ground") || s.StartsWith("Terrain") || s.Contains("Curb") || s.Contains("Walk") || s.Contains("Shoulder") || s.Contains("Verge");
        void OnCollisionEnter(Collision c)
        {
            // every meeting with a wall, rail, post or tree: how fast, and how square (0 = along it, 90 = straight in)
            if (rb != null && c.collider != null && c.contactCount > 0 && c.rigidbody == null && !Ground(c.collider.name))
            {
                walls++; Vector3 n = c.GetContact(0).normal, v = -c.relativeVelocity, p = c.GetContact(0).point; if (c.relativeVelocity.sqrMagnitude < 0.01f) v = rb.linearVelocity;
                float sp = v.magnitude, ang = sp > 0.1f ? Mathf.Asin(Mathf.Clamp01(Mathf.Abs(Vector3.Dot(v, n)) / sp)) * Mathf.Rad2Deg : 0f;
                if (wallLines.Count < 25) wallLines.Add($"{Time.time:0.0} s {c.collider.name} at x {p.x:0.0} y {p.y:0.0} z {p.z:0.0}: {sp * 3.6f:0} km/h, {ang:0} deg, push {c.impulse.magnitude / Mathf.Max(1f, rb.mass):0.0} m/s");
            }
            Hear(c);
        }
        int walls; readonly List<string> wallLines = new List<string>();
        void OnCollisionStay(Collision c) => Hear(c);
        void Hear(Collision c)
        {
            if (rb == null || c.collider == null || c.contactCount == 0) return;
            int k = c.rigidbody != null ? (c.rigidbody.GetComponent<CarController>() != null ? 1 : 2) : Ground(c.collider.name) ? 3 : 0;
            float d = float.MaxValue; Vector3 at = Vector3.zero, n = Vector3.up;
            for (int i = 0; i < c.contactCount; i++) { var ct = c.GetContact(i); if (ct.separation < d) { d = ct.separation; at = ct.point; n = ct.normal; } }
            float m = c.impulse.magnitude / Mathf.Max(1f, rb.mass);
            if (d <= 0.02f) secs[k] += Time.fixedDeltaTime;
            if (d <= 0.02f && (k == 1 || k == 2) && rb.linearVelocity.magnitude > 5.5f && Vector3.Dot(n, transform.forward) < -0.6f) Shoving(c.rigidbody);
            if (-d > deep[k]) { deep[k] = -d; deepAt[k] = $"{c.collider.name} at x {at.x:0.0} y {at.y:0.0} z {at.z:0.0}, {rb.linearVelocity.magnitude * 3.6f:0} km/h, n ({n.x:0.00}, {n.y:0.00}, {n.z:0.00})"; }
            push[k] = Mathf.Max(push[k], m);
            if (d > 0.02f && m > 0.5f)
            {
                ghosts++; if (m > 3f) ghostHard++;
                if (m > ghostWorst) { ghostWorst = m; ghostGap = d; ghostAt = $"{c.collider.name} at x {at.x:0.0} y {at.y:0.0} z {at.z:0.0}"; }
            }
        }
        // PUSHING ANOTHER CAR ALONG (12-25: 204 s behind a police car): its nose on the other's tail, over 20 km/h, over 2 s at a stretch, touches up to 0.4 s apart counted as one
        Rigidbody shoved; float shoveFrom, shoveLast = -9f; readonly List<(string who, bool him, float secs, float at)> shoves = new List<(string, bool, float, float)>();
        void Shoving(Rigidbody o)
        {
            if (o != shoved || Time.time - shoveLast > 0.4f) { EndShove(); shoved = o; shoveFrom = Time.time; }
            shoveLast = Time.time;
        }
        void EndShove()
        {
            if (shoved != null && shoveLast - shoveFrom > 2f) shoves.Add((shoved.name, RaceManager.Instance != null && RaceManager.Instance.playerCar != null && shoved == RaceManager.Instance.playerCar.Body, shoveLast - shoveFrom, shoveFrom));
            shoved = null;
        }
        void FixedUpdate()
        {
            if (rb == null) return;
            Vector3 p = rb.worldCenterOfMass + Vector3.up * 0.25f; float step = (p - was).magnitude;
            if (has && skip-- <= 0 && step > 0.02f && step < Mathf.Max(3f, rb.linearVelocity.magnitude * Time.fixedDeltaTime * 2f))
                if (Physics.Linecast(was, p, out var h, (1 << 9) | 1, QueryTriggerInteraction.Ignore) && h.rigidbody == null && Mathf.Abs(h.normal.y) < 0.5f && !Ground(h.collider.name) && through.Count < 20)
                { through.Add($"{Time.time:0.0} s {h.collider.name} at x {h.point.x:0.0} y {h.point.y:0.0} z {h.point.z:0.0}, {rb.linearVelocity.magnitude * 3.6f:0} km/h"); skip = 10; }
            was = p; has = true;
        }

        public static void Report(IEnumerable<CarController> cars)
        {
            foreach (var c in cars) { var e = c != null ? c.GetComponent<RaceEarOnCar>() : null; if (e != null && e.walls > 0) RacePlayCheck.Note($"  WALL TOUCHES {c.name}: {e.walls} | " + string.Join(" | ", e.wallLines)); }
            int g = 0, gh = 0, t = 0; var deep = new float[4]; var where = new string[4]; var secs = new float[4]; float worst = 0f, gap = 0f; string at = ""; var thr = new StringBuilder();
            foreach (var c in cars)
            {
                var e = c != null ? c.GetComponent<RaceEarOnCar>() : null; if (e == null) continue;
                bool him = RaceManager.Instance != null && c == RaceManager.Instance.playerCar;
                if (!him) { g += e.ghosts; gh += e.ghostHard; if (e.ghostWorst > worst) { worst = e.ghostWorst; gap = e.ghostGap; at = c.name + " by " + e.ghostAt; } }
                for (int k = 0; k < 4; k++) { secs[k] += e.secs[k]; if (e.deep[k] > deep[k]) { deep[k] = e.deep[k]; where[k] = c.name + " in " + e.deepAt[k]; } }
                t += e.through.Count; foreach (var s in e.through) thr.Append(" | ").Append(c.name).Append(' ').Append(s);
                RacePlayCheck.Note($"  EAR {c.name}{(him ? " (player)" : "")}: pushes across a gap {e.ghosts} (over 3 m/s {e.ghostHard}, worst {e.ghostWorst:0.0} m/s with {e.ghostGap * 100f:0} cm of air, {e.ghostAt}); deepest in a wall {e.deep[0] * 100f:0} cm, a car {e.deep[1] * 100f:0} cm, traffic {e.deep[2] * 100f:0} cm, the road {e.deep[3] * 100f:0} cm; went through {e.through.Count}");
            }
            RacePlayCheck.Note($"EARS pushes across a gap, all rivals: {g} (over 3 m/s: {gh}; worst {worst:0.0} m/s, {gap * 100f:0} cm of air, {at}) | WENT THROUGH a wall: {t}{thr}");
            int sn = 0, sh = 0, sb = 0; float ss = 0f, sm = 0f, hs = 0f; var sl = new StringBuilder();
            foreach (var c in cars)
            {
                var e = c != null ? c.GetComponent<RaceEarOnCar>() : null; if (e == null) continue;
                e.EndShove(); bool him = RaceManager.Instance != null && c == RaceManager.Instance.playerCar;
                foreach (var v in e.shoves) { sn++; ss += v.secs; sm = Mathf.Max(sm, v.secs); if (v.him) { sh++; hs += v.secs; } if (him) sb++; sl.Append($" | {c.name} pushes {v.who} {v.secs:0.0} s from {v.at:0} s"); }
            }
            RacePlayCheck.Note($"EARS PUSHING pushN={sn} pushS={ss:0.0} pushMaxS={sm:0.0} pushHimN={sh} pushHimS={hs:0.0} byHimN={sb}{sl}");
            for (int k = 0; k < 4; k++) RacePlayCheck.Note($"EARS {Kinds[k]}: touched {secs[k]:0.0} s, deepest {deep[k] * 100f:0.0} cm{(where[k] != null ? ", " + where[k] : "")}");
        }
    }
}

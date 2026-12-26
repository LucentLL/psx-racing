using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DOES A TRAFFIC CAR DRIVE AND STAND AS BEFORE when its weight sits lower (LAB row CRASHES: HIT CARS STAY UPRIGHT)? Four of them (saloon, tall
    /// wagon, truck, bus), carried the way both traffic systems carry them: each step the velocity to the lane point and MoveRotation to the lane's
    /// attitude. Bends, a hill road, standing on a slope, a push at 5 mph, and a wreck that drops onto the road. OFF | ON. Group "carry".
    /// </summary>
    public partial class SweepSafeRunner
    {
        IEnumerator Carry()
        {
            var bodies = new (string name, float w, float top, float l)[] { ("saloon", 1.75f, 1.38f, 4.4f), ("tall wagon", 1.9f, 1.8f, 4.8f), ("truck", 2.4f, 3.2f, 8.5f), ("bus", 2.55f, 3.1f, 12f) };
            Say("TRAFFIC WITH ITS WEIGHT LOW: OFF | ON. off = most distance from the lane point, tilt = most angle to the lane's attitude, floor = lowest underside over the road (all after the step)");
            foreach (string what in new[] { "bend 20 m at 25 mph", "bend 60 m at 45 mph", "hills, 60 mph", "stands on an 8 % slope", "a push at 5 mph", "a push at 5 mph, at the corner", "wreck drops onto the road" })
            {
                var res = new string[bodies.Length][]; for (int i = 0; i < bodies.Length; i++) res[i] = new string[2];
                foreach (bool on in new[] { false, true })
                {
                    Rows(true, true); Switch("NoLaunchOn", true); Switch("LowBody", on); Flat();
                    var cars = new List<(Rigidbody rb, BoxCollider b, Ear racer)>(); float slope = what.StartsWith("stands") ? 0.08f : 0f;
                    for (int i = 0; i < bodies.Length; i++)
                    {
                        var go = new GameObject("Traffic") { layer = 2 }; go.transform.position = new Vector3(i * 200f, 0f, 0f); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, (bodies[i].top + 0.22f) * 0.5f, 0f); b.size = new Vector3(bodies[i].w, bodies[i].top - 0.22f, bodies[i].l);
                        var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; r.useGravity = false; Weigh(go); made.Add(go);
                        Ear a = null; if (what.StartsWith("a push")) { a = Car(new Vector3(i * 200f + (what.EndsWith("corner") ? bodies[i].w * 0.5f : 0f), 0.02f, -bodies[i].l * 0.5f - 3.5f), Quaternion.identity, Vector3.forward * 5f * Mph, false, i); a.throttle = 0f; }
                        if (what.StartsWith("wreck")) { Wreck(r, b); r.linearVelocity = Vector3.forward * 10f; } cars.Add((r, b, a));
                    }
                    var off = new float[4]; var tilt = new float[4]; var floor = Enumerable.Repeat(99f, 4).ToArray(); var spun = new bool[4]; var com = cars.Select(c => c.rb.centerOfMass.y).ToArray(); Physics.SyncTransforms();
                    (Vector3 p, Quaternion q) Lane(int i, float t)
                    {
                        Vector3 o = new Vector3(i * 200f, 0f, 0f); if (what.StartsWith("bend")) { float R0 = float.Parse(what.Split(' ')[1]), v = float.Parse(what.Split(' ')[4]) * Mph, a = v * t / R0; return (o + new Vector3(R0 - R0 * Mathf.Cos(a), 0.05f, R0 * Mathf.Sin(a)), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f)); }
                        if (what.StartsWith("hills")) { float z = 60f * Mph * t, k = 2f * Mathf.PI / 120f; return (o + new Vector3(0f, 30f + 2f * Mathf.Sin(k * z), z), Quaternion.LookRotation(new Vector3(0f, 2f * k * Mathf.Cos(k * z), 1f))); }
                        if (slope > 0f) return (o + Vector3.up * 30f, Quaternion.LookRotation(new Vector3(0f, slope, 1f))); return (o, Quaternion.identity);
                    }
                    for (int s = 0; s < 600; s++)
                    {
                        float dt = Time.fixedDeltaTime; for (int i = 0; i < 4; i++) { var (r, b, a) = cars[i]; if (what.StartsWith("wreck") || spun[i]) continue; if (a != null && r.linearVelocity.magnitude > 1.5f) { spun[i] = true; Wreck(r, b); continue; } if (a != null) continue; var (p, q) = Lane(i, s * dt); if (s == 0) { r.position = p; r.rotation = q; r.transform.SetPositionAndRotation(p, q); continue; } r.linearVelocity = (p - r.position) / dt; if (what.StartsWith("stands")) r.angularVelocity = Vector3.zero; r.MoveRotation(q); }
                        yield return new WaitForFixedUpdate();
                        for (int i = 0; i < 4; i++) { var (r, b, a) = cars[i]; if (s < 5) continue; if (a == null && !what.StartsWith("wreck")) { var (p, q) = Lane(i, s * dt); off[i] = Mathf.Max(off[i], (r.position - p).magnitude); tilt[i] = Mathf.Max(tilt[i], Quaternion.Angle(r.rotation, q)); } else tilt[i] = Mathf.Max(tilt[i], Vector3.Angle(r.rotation * Vector3.up, Vector3.up)); if (what.StartsWith("wreck") || a != null) { float y = 99f; for (int k = 0; k < 4; k++) y = Mathf.Min(y, (r.position + r.rotation * (b.center + Vector3.Scale(b.size * 0.5f, new Vector3(k < 2 ? 1f : -1f, -1f, k % 2 == 0 ? 1f : -1f)))).y); floor[i] = Mathf.Min(floor[i], y); } }
                    }
                    for (int i = 0; i < 4; i++) { var (r, b, a) = cars[i]; res[i][on ? 1 : 0] = $"weight at {F(com[i], "0.00")} m, " + (a != null || what.StartsWith("wreck") ? $"went {F(r.position.z * Ft)} ft{(spun[i] ? " (a wreck)" : "")}, tilt {F(tilt[i])} deg, rests at {F(r.position.y * 100f)} cm, floor {F(floor[i] * 100f)} cm" : $"off {F(off[i] * 100f, "0.00")} cm, tilt {F(tilt[i], "0.000")} deg"); }
                    yield return Clear();
                }
                for (int i = 0; i < 4; i++) Say($"  {what,-30} {bodies[i].name,-10} {res[i][0]}  |  {res[i][1]}");
            }
            Switch("LowBody", false);
        }
    }
}

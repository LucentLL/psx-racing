using System.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A CAR INTO THE ROAD'S OWN RAIL, IN THE FINISHED GAME (PHYSICS 12-26, for the row CRASHES: NO CATAPULT). A word of still= (PerfTour.Still.cs):
    ///
    ///   -perftour "stage=BlueRidge&amp;offscreen=1920x1080&amp;still=stand:400:0:0;rail:80:30:1;rail:80:30:-1"
    ///
    /// rail:MPH:DEG:SIDE:NAME   from where the car stands on along the road to the next place where something solid (its collider's name holds NAME, any without)
    ///           stands beside the road on SIDE (1 right, -1 left), 12 m before it, turned DEG degrees toward it, at MPH; feet off for 2.5 s.
    ///           One line: how high, how far over, through or not, on its roof or not, what speed is left.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator StillRail(float mph, float deg, float side, string name)
        {
            const float Run = 12f, Reach = 14f; const int Solid = 1 << 9;
            var path = FindFirstObjectByType<TrackPath>(); if (path == null) { StillSay("RAIL: no path"); yield break; }
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            var body = car.GetComponent<Rigidbody>(); float near = float.MaxValue, m0 = 0f, long_ = path.Count * path.spacing; side = side < 0f ? -1f : 1f;
            for (float m = 0f; m < long_; m += 5f) { float d = (PathAt(path, m) - car.transform.position).sqrMagnitude; if (d < near) { near = d; m0 = m; } }
            RaycastHit wall = default; Vector3 from = default, dir = default, f = default; bool found = false; float at = 0f;
            for (float m = m0 + 20f; m < m0 + 4000f && !found; m += 10f)
            {
                Vector3 p = PathAt(path, m), t = PathAt(path, m + 2f) - p; t.y = 0f; t.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, t) * side;
                if (!Physics.Raycast(p + Vector3.up * 0.6f, r, out wall, Reach, Solid, QueryTriggerInteraction.Ignore) || name.Length > 0 && !wall.collider.name.Contains(name)) continue;
                f = wall.normal; f.y = 0f; f.Normalize(); if (Vector3.Dot(f, r) > -0.8f) continue;                     // (a face toward the road, not an end)
                Vector3 along = Vector3.Cross(Vector3.up, f); if (Vector3.Dot(along, t) < 0f) along = -along;
                dir = Quaternion.AngleAxis(Vector3.SignedAngle(along, -f, Vector3.up) > 0f ? deg : -deg, Vector3.up) * along; from = wall.point - dir * Run;
                if (!Physics.Raycast(from + Vector3.up * 3f, Vector3.down, out var road, 8f, ~((1 << 2) | (1 << 9) | (1 << 10)), QueryTriggerInteraction.Ignore)) continue;
                from = road.point; if (Physics.SphereCast(from + Vector3.up * 1.2f, 0.6f, dir, out _, Run - 4f, Solid, QueryTriggerInteraction.Ignore)) continue;
                found = true; at = m;
            }
            if (!found) { StillSay("RAIL: nothing solid" + (name.Length > 0 ? " called " + name : "") + " beside the road for 4 km"); yield break; }
            car.TeleportTo(from + Vector3.up * 0.1f, Quaternion.LookRotation(dir, Vector3.up)); var step = new WaitForFixedUpdate();
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; }
            float v = mph * 0.44704f, met = -1f, high = 0f, tilt = 0f, over = float.MinValue, y0 = car.transform.position.y; int own = GhostContactFilter.OwnSideCount, floor = GhostContactFilter.FloorCount;
            for (int s = 0; s < 210; s++)
            {
                car.brakeInput = 0f; car.throttleInput = 0f; car.handbrakeInput = false; float toward = -Vector3.Dot(body.linearVelocity, f), want = v * Mathf.Sin(deg * Mathf.Deg2Rad);
                if (met < 0f) { if (s > 2 && toward < want * 0.8f) met = body.linearVelocity.magnitude; else body.linearVelocity = dir * v + Vector3.up * Mathf.Min(0f, body.linearVelocity.y); }
                yield return step;
                Vector3 p = car.transform.position; if (Physics.Raycast(p + Vector3.up, Vector3.down, out var under, 60f, ~((1 << 2) | (1 << 9) | (1 << 10)), QueryTriggerInteraction.Ignore)) high = Mathf.Max(high, p.y - under.point.y);
                tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up)); if (s < 45) over = Mathf.Max(over, -Vector3.Dot(p - wall.point, f));
            }
            StillSay("RAIL " + mph.ToString("0", SCI) + " mph, " + deg.ToString("0", SCI) + " deg, at " + at.ToString("0", SCI) + " m into " + wall.collider.name + " (row " + (CarController.NoCatapultOn ? "ON" : "OFF") + "): "
                + (met < 0f ? "NEVER MET" : "met") + ", " + (over > 0.6f ? "THROUGH OR OVER" : "held") + ", highest " + (high * 3.281f).ToString("0.0", SCI) + " ft over the ground, " + (tilt > 90f ? "ON ITS ROOF" : "tilted " + tilt.ToString("0", SCI) + " deg")
                + ", " + (body.linearVelocity.magnitude / 0.44704f).ToString("0", SCI) + " mph after, fell " + ((y0 - car.transform.position.y) * 3.281f).ToString("0", SCI) + " ft; the rule acted " + (GhostContactFilter.OwnSideCount - own) + " and " + (GhostContactFilter.FloorCount - floor) + " times");
        }
    }
}

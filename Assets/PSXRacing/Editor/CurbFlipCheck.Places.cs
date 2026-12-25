using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS IN THE REAL PLACES (physics-1225). PSX_CURBFLIP_SCENE=BlowingRock opens that scene (never saved),
    /// takes its route, leaves only what a car can touch - the colliders and the tree trunks - and runs, with
    /// PSX_CURBFLIP_ONLY=pl:
    ///   pl census    where a car would find no ground at all: a hole in the world within 80 m of the road
    ///   pl off road  cars let go off the road to both sides along the whole route, OLD and NEW rules
    ///   pl ram       a car hit from behind with 49 m/s more, in its lane and along the edge (the owner, 12-24, Blowing Rock)
    /// </summary>
    public partial class CurbFlipRunner
    {
        static Vector3[] way; static float wayHalf; static string place; static bool wayEnds;

        internal static bool OpenPlace()
        {
            way = null; place = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_SCENE");
            if (string.IsNullOrEmpty(place)) return false;
            EditorSceneManager.OpenScene($"Assets/PSXRacing/Scenes/{place}.unity");
            var path = Object.FindAnyObjectByType<TrackPath>(FindObjectsInactive.Include);
            way = (Vector3[])path.waypoints.Clone(); wayHalf = path.roadWidth * 0.5f; wayEnds = path.HasEnds;
            foreach (var c in Object.FindObjectsByType<CarController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (c != null) DestroyImmediate(c.transform.root.gameObject);
            // everything that thinks, draws a menu or makes a sound goes; what needs another part goes in a later round
            for (int round = 0; round < 6; round++)
                foreach (var m in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (m != null && !(m is TreeTrunks)) DestroyImmediate(m);
            foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)) DestroyImmediate(a);
            foreach (var a in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None)) DestroyImmediate(a);
            foreach (var a in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) a.enabled = false;
            return true;
        }

        const int GroundMask = ~((1 << 2) | (1 << 9));
        static bool Down(Vector3 from, float reach, out RaycastHit h) => Physics.Raycast(from, Vector3.down, out h, reach, GroundMask, QueryTriggerInteraction.Ignore);
        /// <summary>The ground a car at p stands over; under the ground, the ground over it.</summary>
        static float GroundAt(Vector3 p)
        {
            if (Down(p + Vector3.up * 2f, 400f, out var h)) return h.point.y;
            return Down(p + Vector3.up * 120f, 122f, out h) ? h.point.y : p.y;
        }
        static Vector3 Tan(int i) { int n = way.Length; int a = wayEnds ? Mathf.Max(0, i - 1) : (i - 1 + n) % n, b = wayEnds ? Mathf.Min(n - 1, i + 1) : (i + 1) % n; Vector3 t = way[b] - way[a]; t.y = 0f; return t.normalized; }

        IEnumerator PlCensus()
        {
            if (way == null) yield break;
            yield return new WaitForFixedUpdate();
            int holes = 0, casts = 0; var runs = new Dictionary<int, (int a, int b)>(); var lines = new List<string>();
            for (int i = 0; i < way.Length; i++)
            {
                Vector3 r = Vector3.Cross(Vector3.up, Tan(i));
                for (int lat = -80; lat <= 80; lat++)
                {
                    casts++;
                    bool none = !Down(way[i] + r * lat + Vector3.up * 90f, 400f, out _);
                    if (none) { holes++; runs[lat] = runs.TryGetValue(lat, out var q) && q.b == i - 1 ? (q.a, i) : (i, i); }
                    if ((!none || i == way.Length - 1) && runs.TryGetValue(lat, out var w)) { lines.Add($"    {lat,4} m {(lat < 0 ? "left " : "right")} of the road's middle: no ground from wp {w.a} to {w.b}"); runs.Remove(lat); }
                }
            }
            L.AppendLine($"  {place}: {way.Length} waypoints, {casts} looks down within 80 m of the road, {holes} find no ground");
            foreach (var l in lines.OrderBy(l => Mathf.Abs(int.Parse(l.Substring(4, 4)))).Take(60)) L.AppendLine(l);
        }

        class Tally { public int n, r3, r6, r15, roof, thru; public float worst; public readonly List<(float rise, string say, CurbFlipProbe p)> top = new List<(float, string, CurbFlipProbe)>(); }
        void Count(Tally t, string say, CurbFlipProbe p)
        {
            t.n++; float ft = p.rise * Ft; if (ft > 3f) t.r3++; if (ft > 6f) t.r6++; if (ft > 15f) t.r15++; if (p.tilt > 90f) t.roof++; if (p.thru) t.thru++; t.worst = Mathf.Max(t.worst, ft);
            t.top.Add((p.thru ? 1000f + ft : ft, $"{say}: {F(ft)} ft over where it last stood, climb {F(p.vyMax * Ft)} ft/s, tilt {F(p.tilt, "0")}, hardest shove up {F(p.shove * Ft)} ft/s by {p.shoveBy} n({F(p.shoveN.x, "0.00")},{F(p.shoveN.y, "0.00")},{F(p.shoveN.z, "0.00")}){(p.thru ? $"  THROUGH THE GROUND at ({F(p.thruAt.x)}, {F(p.thruAt.y)}, {F(p.thruAt.z)})" : "")}", p));
        }
        void Report(string what, Tally o, Tally n)
        {
            foreach (var (tag, t) in new[] { ("OLD", o), ("NEW", n) })
            {
                L.AppendLine($"  {place}, {what}, {tag}: {t.n} cars; over 3 ft {t.r3}, over 6 ft {t.r6}, over 15 ft {t.r15}, worst {F(t.worst)} ft; past 90 degrees {t.roof}; through the ground {t.thru}");
                int k = 0; foreach (var w in t.top.OrderByDescending(x => x.rise).Take(6)) { L.AppendLine("      " + w.say); if (tag == "NEW" && k++ < 2) L.Append(w.p.Climb()); }
            }
            if (n.thru > 0 || n.r15 > o.r15) CurbFlipCheck.failures++;
        }

        IEnumerator PlOffRoad()
        {
            if (way == null) yield break;
            Physics.IgnoreLayerCollision(2, 2, true);
            foreach (var (mph, deg) in new[] { (100f, 8f), (70f, 20f) })
            {
                var t = new[] { new Tally(), new Tally() };
                foreach (bool neu in new[] { false, true })
                    for (int batch = 0; batch < 4; batch++)
                    {
                        Rules(neu); var names = new List<string>();
                        for (int i = 6 + batch * 3; i < way.Length - 40; i += 12)
                            foreach (int side in new[] { -1, 1 })
                            {
                                Vector3 f = Tan(i), r = Vector3.Cross(Vector3.up, f); Vector3 at = way[i] + r * side * wayHalf * 0.45f;
                                if (!Down(at + Vector3.up * 2f, 6f, out var h)) continue;
                                bool rival = ((i / 3) & 1) == 0; float yaw = Quaternion.LookRotation(f).eulerAngles.y + side * deg;
                                var p = Car("off", h.point, yaw, mph * Mph, rival, (i & 1) == 0 ? 0.22f : 0.14f, GroundAt);
                                p.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, h.normal), h.normal); p.rb.rotation = p.transform.rotation; p.car.SetRolling(mph * Mph);
                                jobs.Add(new Job { what = $"wp {i} {(side < 0 ? "left " : "right")} {(rival ? "rival " : "player")}", p = p, mph = mph, ang = deg, rival = rival, hold = 0.1f });
                            }
                        yield return Drive(3.5f);
                        foreach (var j in jobs) Count(t[neu ? 1 : 0], j.what, j.p);
                        Clear(); yield return null; yield return null;
                    }
                Report($"off the road at {mph:0} mph, {deg:0} degrees", t[0], t[1]);
            }
            Physics.IgnoreLayerCollision(2, 2, false); Rules(true);
        }

        IEnumerator PlRam()
        {
            if (way == null) yield break;
            var t = new[] { new Tally(), new Tally() };
            foreach (bool neu in new[] { false, true })
                for (int batch = 0; batch < 10; batch++)
                {
                    Rules(neu);
                    for (int i = 20 + batch * 6; i < way.Length - 60; i += 60)
                    {
                        Vector3 f = Tan(i), r = Vector3.Cross(Vector3.up, f); int side = (batch & 1) == 0 ? 1 : -1; float lat = side * (batch % 4 < 2 ? wayHalf - 0.95f : wayHalf * 0.5f);
                        if (!Down(way[i] + r * lat + Vector3.up * 2f, 6f, out var h)) continue;
                        Vector3 fwd = Vector3.ProjectOnPlane(Quaternion.Euler(0f, side * 6f, 0f) * f, h.normal);
                        var p = Car("player", h.point, 0f, 25f, false, 0.22f, GroundAt);
                        p.transform.rotation = p.rb.rotation = Quaternion.LookRotation(fwd, h.normal); p.car.SetRolling(25f);
                        Vector3 back = h.point - fwd.normalized * (9f + batch * 0.13f) - r * (side * 0.3f * (batch % 3));
                        if (!Down(back + Vector3.up * 2f, 6f, out var hb)) { continue; }
                        var q = Car("rival", hb.point, 0f, 74f, true, 0.18f, GroundAt); q.transform.rotation = q.rb.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(f, hb.normal), hb.normal); q.car.SetRolling(74f);
                        jobs.Add(new Job { what = $"wp {i} {(side < 0 ? "left " : "right")} the car hit", p = p, mph = 56f, rival = false, hold = 0.05f });
                        jobs.Add(new Job { what = $"wp {i} {(side < 0 ? "left " : "right")} the car that hit it", p = q, mph = 0f, rival = true, hold = 0.05f });
                    }
                    yield return Drive(3f);
                    foreach (var j in jobs) Count(t[neu ? 1 : 0], j.what, j.p);
                    Clear(); yield return null; yield return null;
                }
            Report("hit from behind with 49 m/s more (110 mph)", t[0], t[1]); Rules(true);
        }
    }
}

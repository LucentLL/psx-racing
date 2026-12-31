using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.People;
using UnityEngine;

namespace PSXRacing
{
    // The strip's tour, part "crowd": the people who stand there (People/PeopleStrip.cs). Where each one stands and on what, pictures as the player drives past
    // them and from close by, at noon and at night, and what they take of a frame at the start (on, off, off, on, twice). PSX_CROWD_COST=0: pictures only.
    public partial class PerfTour
    {
        IEnumerator DragCrowd(CityWorld world, OffscreenView off, PopRig rig)
        {
            bool blind = off == null || rig == null; var lens = blind ? Camera.main : rig.cam;   // (without a graphics card: where they stand and on what)
            if (!DragStrip.Open || !PeopleKit.Ready || !PeopleLife.On) { DragSay($"CROWD left out: strip open {DragStrip.Open}, kit {PeopleKit.Ready}, row {PeopleLife.On}"); yield break; }
            var was = ChaseCamera.Current; var chase = lens.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); float fov = lens.fieldOfView;
            IEnumerator Wait(float secs) { for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < secs;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; } }
            // (one is fetched after the other: until nobody new has come for two seconds, at most twenty)
            IEnumerator Here() { int n = -1; float t0 = Time.realtimeSinceStartup, last = t0; while (Time.realtimeSinceStartup - t0 < 20f && Time.realtimeSinceStartup - last < 2f) { int now = PeopleLife.Strip.stand; if (now != n) { n = now; last = Time.realtimeSinceStartup; } yield return null; } }
            Vector3 P(float s, float t, float up) => dragSite.World(s, t, DragTree.Foot(dragSite, s, t) + up);
            IEnumerator Eye(string name, Vector3 p, Vector3 look, float f)
            {
                if (blind) yield break; bool on = chase != null && chase.enabled; if (on) chase.enabled = false; rig.on = true; rig.pos = p; rig.rot = Quaternion.LookRotation(look - p, Vector3.up); rig.cam.fieldOfView = f; yield return Wait(2f); DragShot(off, name); rig.on = false; rig.cam.fieldOfView = fov; if (on) chase.enabled = true;
            }
            var told = new HashSet<string>();
            void Tell()
            {
                foreach (var p in Person.All.Where(x => x != null).OrderBy(x => x.role))
                {
                    var at = p.transform.position; var q = dragSite.Strip(at.x, at.z); string key = p.role + p.fig.id; if (!told.Add(key)) continue;
                    // (what is under him: from his own knee down, everything but people)
                    float gap = Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var hit, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? 0.4f - hit.distance : float.NaN; float near = float.MaxValue; foreach (var o in Person.All) if (o != null && o != p) near = Mathf.Min(near, (o.transform.position - at).magnitude);
                    DragSay($"CROWD {p.role} {p.fig.id:000}: s {DN(q.x, "0.0")}, t {DN(q.y, "0.0")}, on {(hit.collider != null ? hit.collider.name : "nothing")}, floor {DN(gap * 100f, "+0.0;-0.0")} cm from his soles, the nearest other {DN(near, "0.0")} m, {(p.Skin.sharedMaterial.IsKeywordEnabled("PSX_HD") ? "new look" : "as painted")}");
                }
            }
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); yield return Wait(4f); ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                // as he comes past them
                foreach (var (name, s, t, yaw) in new[] { ("gate", -162f, -126.9f, 3f), ("way_in", -41f, -36f, -60f), ("start", 0f, -4.68f, 0f), ("slip", 823f, -24f, -90f), ("pits", 118f, -147f, 0f) })
                {
                    yield return DragStand(world, s, t, yaw, 3f); yield return Here(); if (!blind) DragShot(off, $"crowd_{hn}_{name}"); Tell();
                    if (name == "gate") yield return Eye($"crowd_{hn}_gate_near", P(-146f, -124f, 1.6f), P(-140.8f, -119.2f, 1.0f), 45f);
                    if (name == "start")
                    {
                        yield return Eye($"crowd_{hn}_lanes_near", P(-19f, -15.5f, 1.6f), P(-13.4f, -20.1f, 1.1f), 40f);
                        yield return Eye($"crowd_{hn}_starter_near", P(4f, -14f, 1.6f), P(7.5f, -20.1f, 1.1f), 40f);
                        yield return Eye($"crowd_{hn}_crew_near", P(21f, -14.5f, 1.6f), P(24.6f, -20.2f, 1.1f), 40f);
                        yield return Eye($"crowd_{hn}_chief_near", P(4f, 15f, 1.6f), P(9f, 20.2f, 1.1f), 40f);
                        yield return Eye($"crowd_{hn}_fans_west", P(-2f, -29f, 1.7f), P(-7.4f, -36.6f, 2.2f), 45f);
                        yield return Eye($"crowd_{hn}_fans_west_two", P(15f, -29f, 1.7f), P(22.5f, -39.4f, 2.2f), 45f);
                        yield return Eye($"crowd_{hn}_fans_east", P(3f, 29f, 1.7f), P(6f, 37.8f, 2.2f), 45f);
                    }
                    if (name == "slip") yield return Eye($"crowd_{hn}_slip_near", P(824f, -38.5f, 1.6f), P(820.9f, -43.4f, 1.1f), 40f);
                    if (name == "pits")
                    {
                        int n = 0;
                        foreach (var p in Person.All.Where(x => x != null && x.role == "pits").ToList())
                        {
                            // from the aisle, a little to one side: he, the car beside him and what lies there
                            var at = p.transform.position; var q = dragSite.Strip(at.x, at.z); yield return Eye($"crowd_{hn}_pits_{++n}_{p.fig.id:000}", P(q.x - 1.8f, q.y > -147f ? q.y - 3.6f : q.y + 3.6f, 1.6f), at + Vector3.up * 0.95f, 45f);
                        }
                    }
                }
                var (posts, stand, lost) = PeopleLife.Strip; DragSay($"CROWD {hn}: {posts} posts, {stand} stand, {lost} found no room");
                if (blind || System.Environment.GetEnvironmentVariable("PSX_CROWD_COST") == "0") continue;
                // what they take: at the start, where most of them are before him
                yield return DragStand(world, -2.5f, -4.68f, 0f, 4f); yield return Here(); var takes = new CostTake[8];
                for (int k = 0; k < 8; k++)
                {
                    PeopleLife.On = k % 4 == 0 || k % 4 == 3; yield return Wait(0.3f); if (PeopleLife.On) yield return Here(); for (int i = 0; i < 12; i++) yield return null;
                    takes[k] = new CostTake(); int seen = Person.All.Count(x => x != null && x.Skin.isVisible); yield return CostFor(3f, takes[k]); DragSay($"COST {hn} the start, people {(PeopleLife.On ? "THERE, " + seen + " in view" : "away")}: {takes[k]}");
                }
                PeopleLife.On = true; DragSay($"COST {hn} the start: THERE {CostTake.Of(takes, 0, 3, 4, 7)} | away {CostTake.Of(takes, 1, 2, 5, 6)} | difference {CostTake.Diff(takes)}");
            }
            DebugWorldOps.SetHour(2); ChaseCamera.PreviewView(was);
        }
    }
}

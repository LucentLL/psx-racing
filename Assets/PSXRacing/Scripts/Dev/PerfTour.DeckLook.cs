using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE PARKING DECKS FROM THE STREET (deckcars148; the owner's slide 1 of 2026-12-28). Part <c>decks</c> of drag=: at night in the rain his car
    /// stands on the walk before a deck of Uptown as in his picture, its nose turned toward the wall.
    /// PSX_DK_PICK = "all" (one picture a deck: to find his), or the rows to look at closely ("154,79"): then from the seat too, by day, past it at 30 mph
    /// (a picture every 1.8 m of the way), and what the cars in the stalls cost against empty stalls. Not for a player's build: nothing calls it but the tour.
    /// </summary>
    public partial class PerfTour
    {
        public struct DeckSpot { public int row; public Vector2 at, way, n; public float len; public string street; }

        public static List<DeckSpot> DeckSpots(CityMap map)
        {
            var l = new List<DeckSpot>();
            foreach (var d in CityMeshes.DeckRows(map))
            {
                if (d.bld < 0 || !d.loop || !d.front || d.drivable) continue;
                var f = map.footprints[d.bld]; DeckSpot best = default; float top = 0f;
                for (int i = 0; i < f.pts.Length; i++)
                {
                    Vector2 a = f.pts[i], w = f.pts[(i + 1) % f.pts.Length] - a; float len = w.magnitude; if (len < 35f) continue;
                    w /= len; var n = new Vector2(w.y, -w.x);
                    // on the walk: the deck to the right of the way along the wall; the near corner some 18 m ahead of him to the right
                    var way = new Vector2(-n.y, n.x); if (Vector2.Dot(new Vector2(way.y, -way.x), -n) < 0f) way = -way;
                    var mid = a + w * (len * 0.5f); if (!map.NearestRoadPoint(mid + n * 8f, 30f, true, out int e, out _, out float dist)) continue;
                    if (dist > 22f || len <= top) continue;
                    top = len; best = new DeckSpot { row = d.row, at = mid - way * (len * 0.5f - Mathf.Min(24f, len * 0.4f)) + n * 4f, way = way, n = n, len = len, street = map.edges[e].name };
                }
                if (top > 0f) l.Add(best);
            }
            return l;
        }

        IEnumerator DeckStand(CityWorld world, Vector2 p, Vector2 face, float settle)
        {
            var map = CityMap.Get(); float y = CityElevation.GroundY(map, p.x, p.y); var at = new Vector3(p.x, y, p.y); world.EnsureRing(at, 2); yield return null;
            void Put()
            {
                var hits = Physics.RaycastAll(new Vector3(p.x, y + 2.4f, p.y), Vector3.down, 12f, (1 << CityWorld.RoadLayer) | 1, QueryTriggerInteraction.Ignore); System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits) if (h.rigidbody == null) { at = h.point; break; }
                car.TeleportTo(at + Vector3.up * 0.12f, Quaternion.LookRotation(new Vector3(face.x, 0f, face.y)));
            }
            Put(); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f && !(CityUp(world, at) && Time.realtimeSinceStartup - t0 > 1.5f);) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
            Put(); for (float t0 = Time.time; Time.time - t0 < settle;) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
        }
        public static Vector2 DeckTurn(Vector2 v, float right) { float r = -right * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c); }

        IEnumerator DeckLook(CityWorld world, OffscreenView off, PopRig rig)
        {
            var map = CityMap.Get(); var spots = DeckSpots(map); string pick = System.Environment.GetEnvironmentVariable("PSX_DK_PICK") ?? "all"; string tell = System.Environment.GetEnvironmentVariable("PSX_DK_NAME") ?? "new";
            DragSay($"DECKS {spots.Count} decks of Uptown with a long wall on a street; the cars in the stalls: {DeckCars.Said}"); DebugWorldOps.SetHour(6); DebugWorldOps.SetWeather((int)Weather.Rain); var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
            foreach (var d in spots)
            {
                bool close = pick != "all"; if (close && !pick.Split(',').Contains(d.row.ToString())) continue;
                yield return DeckStand(world, d.at, DeckTurn(d.way, 34f), 1.2f); yield return DragCalm(close ? 1f : 0.2f); DragShot(off, $"deck_{d.row}_{tell}_night");
                DragSay($"DECK {d.row} on {d.street}: wall {DN(d.len, "0")} m, the car at {DN(d.at.x)} {DN(d.at.y)}"); if (!close) continue;
                // the price of the cars in the stalls, here
                foreach (bool full in new[] { true })
                {
                    var with = new List<float>(); var without = new List<float>(); bool on = DeckCars.On; var ms = new List<float>();
                    for (int k = 0; k < 8 && off != null; k++)
                    {
                        DeckCars.On = k % 2 == 0; DeckCars.Push(); for (int i = 0; i < 12; i++) yield return null; ms.Clear(); float t1 = Time.realtimeSinceStartup;
                        for (float t0 = t1; t1 - t0 < 2f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; float n = Time.realtimeSinceStartup; ms.Add((n - t1) * 1000f); t1 = n; }
                        ms.Sort(); (k % 2 == 0 ? with : without).Add(ms[ms.Count / 2]);
                    }
                    DeckCars.On = on; DeckCars.Push(); with.Sort(); without.Sort();
                    if (with.Count > 3) DragSay($"DECK {d.row} COST: cars {DN((with[1] + with[2]) * 0.5f, "0.00")} ms, empty stalls {DN((without[1] + without[2]) * 0.5f, "0.00")} ms, difference {DN((with[1] + with[2] - without[1] - without[2]) * 0.5f, "0.00")}; scatter {DN(with[3] - with[0], "0.00")} and {DN(without[3] - without[0], "0.00")}");
                }
                ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return DragCalm(1f); DragShot(off, $"deck_{d.row}_{tell}_night_seat"); ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                // past it at 30 mph, seen from the driver's seat, a little to the right: a picture every 1.8 m
                var eye = new Vector3(car.transform.position.x, car.transform.position.y + 1.25f, car.transform.position.z); var w3 = new Vector3(d.way.x, 0f, d.way.y); var out3 = new Vector3(d.n.x, 0f, d.n.y) * 6f;
                var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); if (chase != null) chase.enabled = false; float fov = rig.cam.fieldOfView; rig.cam.fieldOfView = 55f; rig.on = true;
                for (int i = 0; i < 12; i++)
                {
                    rig.pos = eye + out3 + w3 * (i * 1.8f); rig.rot = Quaternion.LookRotation(new Vector3(DeckTurn(d.way, 48f).x, -0.02f, DeckTurn(d.way, 48f).y)); for (int k = 0; k < 4; k++) yield return null; DragShot(off, $"deck_{d.row}_{tell}_pass_{i:00}");
                }
                rig.on = false; rig.cam.fieldOfView = fov; if (chase != null) chase.enabled = true; yield return null;
                // and rolling himself, on the street beside the walk
                if (map.NearestRoadPoint(d.at + d.n * 5f, 30f, true, out int ei, out float arc, out _))
                {
                    var on3 = d.at + d.n * 7.5f - d.way * 8f; yield return DeckStand(world, on3, d.way, 0.6f); car.handbrakeInput = false; Time.captureDeltaTime = 1f / 60f;
                    for (int i = 0; i < 90; i++)
                    {
                        if (i < 3) car.Body.linearVelocity = car.transform.forward * 13.41f; car.brakeInput = 0f; car.throttleInput = car.forwardSpeed < 13.41f ? 0.35f : 0f; car.steerInput = 0f; yield return null; if (i >= 30 && i % 20 == 10) DragShot(off, $"deck_{d.row}_{tell}_roll_{i:00}");
                    }
                    DragSay($"DECK {d.row} rolled by at {DN(car.forwardSpeed * 2.23694f)} mph"); Time.captureDeltaTime = 0f;
                }
                DebugWorldOps.SetWeather((int)Weather.Clear); DebugWorldOps.SetHour(2); yield return DeckStand(world, d.at, DeckTurn(d.way, 34f), 1.2f); yield return DragCalm(2f); DragShot(off, $"deck_{d.row}_{tell}_noon");
                DebugWorldOps.SetHour(6); DebugWorldOps.SetWeather((int)Weather.Rain); yield return DragCalm(2f);
            }
            DebugWorldOps.SetWeather(-1); DebugWorldOps.SetHour(2); ChaseCamera.PreviewView(was);
        }
    }
}

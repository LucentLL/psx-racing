using PSXRacing.OnFoot;
using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// ONE WHO CAME BY CAR (owner, 2026-12-31, PC152 slide 14: "I still like the idea of occasionally they can record from a car parked on the side of the road"): at a
    /// place in three the person with the camcorder has pulled off the road and stands by his car, and only where there is real room for one: even ground as long and
    /// as wide as the car, nothing on it, and the car as far off the pavement as he is himself. Where there is none he came on foot.
    /// </summary>
    public sealed partial class PeopleLife
    {
        const float CarLongM = 4.7f, CarWideM = 1.85f, CarOffM = 1.1f; const int CarsMost = 2;
        /// <summary>TOOLS: at every place with room.</summary>
        public static bool CarsForTools;
        int filmCars; public static int TheFilmCars => me != null ? me.filmCars : 0;

        void ParkBy(Filming f, FilmSpots.Spot s, RacePlan plan, int i)
        {
            if (!Smooth || filmCars >= CarsMost || (i * 7 + raceSeed) % 3 != 0 && !CarsForTools || plan == null) return; Vector3 foot = f.eye - Vector3.up * RacePlan.EyeM; if (!RoomFor(foot, plan, out var at, out var turn)) return;
            var def = TrafficModels.Load(TrafficModels.CityKey(i + raceSeed)); if (def == null) return; var go = new GameObject("Film car"); go.transform.SetParent(transform, false); go.transform.SetPositionAndRotation(at, turn); CarShell.Spawn(go.transform, def, (i + raceSeed) % 4, out _); f.car = go; filmCars++;
        }

        /// <summary>Room beside the person for a car along the road: behind him, then ahead or back of him.</summary>
        public static bool RoomFor(Vector3 foot, RacePlan plan, out Vector3 at, out Quaternion turn)
        {
            at = default; turn = Quaternion.identity; var path = plan.Path; if (path == null || path.Count < 4) return false; int k = path.NearestIndex(foot); Vector3 h = Flat(path.GetTangent(k)), c = path.GetPoint(k); if (h.sqrMagnitude < 0.5f) return false; h.Normalize(); var r = new Vector3(h.z, 0f, -h.x); float sd = Vector3.Dot(foot - c, r) >= 0f ? 1f : -1f;
            // (he pulled over on his side of the road: the car points the way that side goes)
            var ahead = sd > 0f ? h : -h; int solid = RacePlan.SolidMask | (1 << LayerMask.NameToLayer("Foliage"));
            foreach (var (outM, alongM) in new[] { (1.75f, 0.3f), (1.75f, -1.9f), (1.75f, 2.3f), (0.2f, -3.3f), (0.2f, 3.3f) })
            {
                Vector3 mid = foot + r * (sd * outM) + ahead * alongM; float lo = float.MaxValue, hi = float.MinValue; bool ok = true; var y = new float[9];
                for (int n = 0; n < 9 && ok; n++)
                {
                    Vector3 q = mid + ahead * ((n / 3 - 1) * CarLongM * 0.5f) + r * ((n % 3 - 1) * CarWideM * 0.5f); ok = Physics.Raycast(q + Vector3.up * 2.4f, Vector3.down, out var hit, 4f, RacePlan.GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.95f; if (!ok) break; y[n] = hit.point.y; lo = Mathf.Min(lo, y[n]); hi = Mathf.Max(hi, y[n]);
                }
                if (!ok || hi - lo > 0.55f || Mathf.Abs(y[4] - foot.y) > 0.5f) continue;
                // one plane through the four corners, and the ground nowhere far from it
                float nose = (y[6] + y[8]) * 0.5f - (y[0] + y[2]) * 0.5f, side = (y[2] + y[5] + y[8] - y[0] - y[3] - y[6]) / 3f, mean = (y[0] + y[2] + y[6] + y[8]) * 0.25f; for (int n = 0; n < 9; n++) ok &= Mathf.Abs(mean + nose * (n / 3 - 1) * 0.5f + side * (n % 3 - 1) * 0.5f - y[n]) < 0.10f; if (!ok) continue;
                var f = (ahead * CarLongM + Vector3.up * nose).normalized; var up = Vector3.Cross(f, (r * CarWideM + Vector3.up * side).normalized); if (up.y < 0f) up = -up; var rot = Quaternion.LookRotation(f, up); mid.y = mean;
                if (Physics.CheckBox(mid + up * 0.95f, new Vector3(CarWideM * 0.5f, 0.55f, CarLongM * 0.5f), rot, solid, QueryTriggerInteraction.Ignore)) continue; bool far = true;
                for (int n = -1; n <= 1 && far; n++) far = !RacePlan.PavedWithin(mid + ahead * (n * CarLongM * 0.45f), CarWideM * 0.5f + CarOffM, out _, out _); if (!far) continue;
                at = mid; turn = rot; return true;
            }
            return false;
        }
    }
}

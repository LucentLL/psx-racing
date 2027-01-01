using PSXRacing.OnFoot;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.People
{
    /// <summary>
    /// ONE WHO CAME BY CAR (owner, 2026-12-31, PC152 slide 14: "I still like the idea of occasionally they can record from a car parked on the side of the road"): at
    /// two places at most the person with the camcorder has pulled over and stands by his car, and only where there is real room for one (RoomFor). Everywhere else he came on foot.
    /// </summary>
    public sealed partial class PeopleLife
    {
        const float CarLongM = 4.7f, CarWideM = 1.85f; const int CarsMost = 2;
        /// <summary>TOOLS: at every place with room.</summary>
        public static bool CarsForTools;
        /// <summary>How much one side of the car may stand lower than the other, and how far from him it may stand (m).</summary>
        public static float LeanM = 0.25f, FarM = 12f;
        /// <summary>TOOLS: why there was no room: no road beside, not along the edge, onto his feet, no ground or steep, higher or lower than the road, leaning, uneven, something solid, a rail, something growing.</summary>
        public static readonly int[] NoRoom = new int[10];
        int filmCars; public static int TheFilmCars => me != null ? me.filmCars : 0;

        /// <summary>He has just been put there: look for room for his car, one distance along the road per frame (all of them at once were up to 40 ms).</summary>
        void ParkBy(Filming f, FilmSpots.Spot s, RacePlan plan, int i)
        {
            if (!Smooth || filmCars >= CarsMost || ((i * 7 + raceSeed) & 1) != 0 && !CarsForTools || plan == null || plan.Path == null || plan.Path.Count < 4) return; f.look = 0; f.lean = float.MaxValue;
        }
        /// <summary>What they come in: private cars that fit the room that is looked for (no police, no cab, no truck, no bus; 12-31: the city's pool had dealt a police car).</summary>
        public static readonly string[] Private = { "sedan_98", "volvo_estate", "euro_hatch", "uaa_sedan_small" };
        void LookOn(Filming f, RacePlan plan, int i)
        {
            if (f.look >= Along.Length) return; if (filmCars >= CarsMost || plan == null || plan.Path == null) { f.look = Along.Length; return; }
            if (RoomAt(f.eye - Vector3.up * RacePlan.EyeM, plan, Along[f.look], ref f.lean, ref f.carAt, ref f.carTurn)) f.look++; else f.look = Along.Length; if (f.look < Along.Length || f.lean >= 1f) return; Vector3 at = f.carAt; var turn = f.carTurn;
            var def = TrafficModels.Load(Private[((i + raceSeed) % Private.Length + Private.Length) % Private.Length]); if (def == null) return; var go = new GameObject("Film car"); go.transform.SetParent(transform, false); go.transform.SetPositionAndRotation(at, turn); CarShell.Spawn(go.transform, def, (i + raceSeed) % 4, out _); f.car = go; filmCars++; Grown(at, Flat(turn * Vector3.forward).normalized, true);
        }

        /// <summary>Room for his car, pulled over as one does: parallel to the road, its near side 5 to 8 feet off the pavement, on ground as level as the road, bumper
        /// to him, and nothing in its own footprint: no rock, trunk, bush or fern, no rail or wall between it and the road.</summary>
        public static bool RoomFor(Vector3 foot, RacePlan plan, out Vector3 at, out Quaternion turn)
        {
            at = default; turn = Quaternion.identity; float best = float.MaxValue; if (plan.Path == null || plan.Path.Count < 4) return false; foreach (float along in Along) if (!RoomAt(foot, plan, along, ref best, ref at, ref turn)) break; return best < 1f;
        }
        static readonly float[] Along = { 3.2f, -3.2f, 4.2f, -4.2f, 5.4f, -5.4f, 7f, -7f, 9f, -9f, 11f, -11f }, Gaps = { 1.9f, 1.6f, 2.35f };
        /// <summary>That far along the road from him. False: no need to look farther.</summary>
        static bool RoomAt(Vector3 foot, RacePlan plan, float along, ref float best, ref Vector3 at, ref Quaternion turn)
        {
            var path = plan.Path; int solid = RacePlan.SolidMask | (1 << LayerMask.NameToLayer("Foliage"));
            {
                if (Mathf.Abs(along) > FarM) return false; if (Mathf.Abs(along) > 6f && best < 1f) return false;
                int k = path.NearestIndex(foot + Flat(path.GetTangent(path.NearestIndex(foot))).normalized * along); Vector3 h = Flat(path.GetTangent(k)), c = path.GetPoint(k); if (h.sqrMagnitude < 0.5f) return true; h.Normalize(); var r = new Vector3(h.z, 0f, -h.x); float sd = Vector3.Dot(foot - c, r) >= 0f ? 1f : -1f;
                // (his own side of the road: the car points the way that side goes)
                var ahead = sd > 0f ? h : -h; var outward = r * sd; Vector3 beside = foot + h * along; float off = Off(beside, outward); if (off > 9f) { NoRoom[0]++; return true; }
                foreach (float gap in Gaps)
                {
                    Vector3 mid = beside + outward * (gap + CarWideM * 0.5f - off); float nose = Off(mid + ahead * (CarLongM * 0.46f), outward) - CarWideM * 0.5f, tail = Off(mid - ahead * (CarLongM * 0.46f), outward) - CarWideM * 0.5f; if (Mathf.Min(nose, tail) < 1.45f || Mathf.Max(nose, tail) > 2.75f) { NoRoom[1]++; continue; }
                    if (Flat2(mid, foot) < CarLongM * 0.5f + 0.45f) { NoRoom[2]++; continue; } bool ok = true; var y = new float[9];
                    for (int n = 0; n < 9 && ok; n++) { Vector3 q = mid + ahead * ((n / 3 - 1) * CarLongM * 0.5f) + r * ((n % 3 - 1) * CarWideM * 0.5f); ok = Physics.Raycast(q + Vector3.up * 2.4f, Vector3.down, out var hit, 4f, RacePlan.GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.94f; y[n] = hit.point.y; }
                    if (!ok || Mathf.Abs(y[4] - c.y) > 0.45f) { NoRoom[ok ? 4 : 3]++; continue; }
                    // one plane through the four corners, the ground nowhere far from it, hardly leaning to the side
                    float rise = (y[6] + y[8]) * 0.5f - (y[0] + y[2]) * 0.5f, side = (y[2] + y[5] + y[8] - y[0] - y[3] - y[6]) / 3f, mean = (y[0] + y[2] + y[6] + y[8]) * 0.25f; if (Mathf.Abs(side) > LeanM || Mathf.Abs(rise) > 0.50f) { NoRoom[5]++; continue; } if (Mathf.Abs(side) >= best) continue;
                    for (int n = 0; n < 9; n++) ok &= Mathf.Abs(mean + rise * (n / 3 - 1) * 0.5f + side * (n % 3 - 1) * 0.5f - y[n]) < 0.09f; if (!ok) { NoRoom[6]++; continue; }
                    var f = (ahead * CarLongM + Vector3.up * rise).normalized; var up = Vector3.Cross(f, (r * CarWideM + Vector3.up * side).normalized); if (up.y < 0f) up = -up; var rot = Quaternion.LookRotation(f, up); mid.y = mean;
                    if (Physics.CheckBox(mid + up * 0.90f, new Vector3(CarWideM * 0.5f + 0.05f, 0.65f, CarLongM * 0.5f + 0.05f), rot, solid, QueryTriggerInteraction.Ignore)) { NoRoom[7]++; continue; }
                    if (Physics.CheckBox(mid - outward * (CarWideM * 0.5f + gap * 0.5f) + up * 0.70f, new Vector3(gap * 0.5f, 0.30f, CarLongM * 0.5f), rot, solid, QueryTriggerInteraction.Ignore)) { NoRoom[8]++; continue; }
                    if (Grown(mid, ahead, false)) { NoRoom[9]++; continue; } best = Mathf.Abs(side); at = mid; turn = rot;
                }
            }
            return true;
        }

        /// <summary>How far the pavement's edge is from there, straight across the road.</summary>
        static float Off(Vector3 q, Vector3 outward) { for (float d = 0f; d < 8f; d += 0.3f) if (RacePlan.RoadUnder(q - outward * d)) { for (int k = 0; k < 2 && d > 0.05f && RacePlan.RoadUnder(q - outward * (d - 0.1f)); k++) d -= 0.1f; return d; } return 99f; }

        static MeshForest[] woods; static SceneHandle woodsOf;
        /// <summary>What of the woods would be in the car (it has no body of its own there: rocks, logs, bushes, young trees, ferns, grass; leaves and twigs may stay).
        /// Grass and ferns are driven flat, <paramref name="press"/>: done now; anything else means no room.</summary>
        static bool Grown(Vector3 mid, Vector3 ahead, bool press)
        {
            var scene = SceneManager.GetActiveScene().handle; if (woods == null || woodsOf != scene) { woods = FindObjectsByType<MeshForest>(FindObjectsSortMode.None); woodsOf = scene; }
            var r = new Vector3(ahead.z, 0f, -ahead.x);
            foreach (var w in woods)
            {
                if (w == null || w.inst == null || w.variants == null || w.instScaleVar == null) continue; var home = w.transform; var here = home.InverseTransformPoint(mid);
                bool Stands(int i)
                {
                    if (i >= w.inst.Length || i >= w.instScaleVar.Length) return false; var p = w.inst[i]; float dx = p.x - here.x, dz = p.z - here.z; if (dx * dx + dz * dz > 36f || Mathf.Abs(p.y - here.y) > 6f) return false; var sv = w.instScaleVar[i]; int v = (int)sv.y; if (sv.x <= 0f || v < 0 || v >= w.variants.Length || w.variants[v] == null) return false;
                    Mesh m = null; foreach (var l in w.variants[v].lods) if (l != null) { m = l; break; } if (m == null) return false; var b = m.bounds; var pre = w.variants[v].pre; Vector3 half = pre.MultiplyVector(b.extents), top = pre.MultiplyPoint3x4(b.center); float high = (top.y + Mathf.Abs(half.y)) * sv.x, wide = Mathf.Max(Mathf.Abs(half.x), Mathf.Abs(half.z)) * sv.x;
                    if (high < 0.14f) return false; wide = high > 3f ? 0.45f : Mathf.Min(wide * 0.9f, 1.6f); var d = home.TransformPoint(p) - mid; float x = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, r)) - CarWideM * 0.5f), z = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, ahead)) - CarLongM * 0.5f); if (x * x + z * z >= wide * wide) return false;
                    if (high < 0.85f && !w.pooled && !Hard(m.name)) { if (press) w.Press(i); return false; } return true;
                }
                if (w.chunks != null && w.chunks.Length > 0) { foreach (var c in w.chunks) { if (c == null) continue; float dx = c.centre.x - here.x, dz = c.centre.z - here.z, far = c.radius + 8f; if (dx * dx + dz * dz > far * far) continue; for (int i = c.start; i < c.start + c.count; i++) if (Stands(i)) return true; } }
                else for (int i = 0; i < w.inst.Length; i++) if (Stands(i)) return true;
            }
            return false;
        }
        static bool Hard(string mesh) { mesh = mesh.ToLowerInvariant(); foreach (var s in new[] { "stone", "rock", "boulder", "cliff", "log", "branch", "stump", "trunk", "fence" }) if (mesh.Contains(s)) return true; return false; }
    }
}

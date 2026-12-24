using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// DO THE TRAFFIC'S WHEELS STAND ON THE ROAD (2026-12-23, TrafficStance; the owner on PC138B: "traffic cars driving on
    /// two wheels, then the drop on four wheels as I approach"). Measures only, off the DRAWN car once a frame: for every
    /// driving traffic car up to <see cref="FarM"/> from the camera the lowest point of each tyre (its hub, its axle's
    /// slant and its radius as drawn; the one-mesh far level's own wheels where that is shown) over the road straight
    /// under it, the car's tilt against the road's own plane, and the spin left in its body. A wheel whose height over the
    /// road changes by more than <see cref="JumpM"/> from one frame to the next is a JUMP.
    /// Run by Editor/TrafficWheelCheck and by a built game (-perftour "stage=X&amp;field=1&amp;trafwheels=1"; the free city's own traffic is measured on the tour's way through it).
    /// </summary>
    public sealed class TrafficWheelProbe
    {
        public const float FarM = 400f, JumpM = 0.02f;
        /// <summary>The bands of distance the summary is given in (m, their far ends).</summary>
        public static readonly float[] Bands = { 25f, 50f, 100f, 200f, 400f };
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        sealed class Track
        {
            public Transform root, shell; public Transform[] w = new Transform[4]; public float[] r = new float[4]; public Vector3[] rest = new Vector3[4];
            public LODGroup lod; public float[] gap = new float[4]; public bool have, wasFar; public float lastT, nextRow; public Rigidbody rb; public string name;
        }
        readonly Dictionary<int, Track> tracks = new Dictionary<int, Track>();
        readonly List<Transform> cityCars = new List<Transform>(); readonly Dictionary<Transform, int> cityId = new Dictionary<Transform, int>();
        readonly StringBuilder rows = new StringBuilder(1 << 20), jumps = new StringBuilder(1 << 16);
        /// <summary>Per band: each wheel's height over the road (m, + in the air), the tilt against the road (deg), jumps, frames.</summary>
        public readonly List<float>[] Gap = new List<float>[5], Tilt = new List<float>[5];
        public readonly int[] Jumps = new int[5], TwoUp = new int[5]; public readonly float[] WorstGap = new float[5];
        public int Cars, Frames, LodSwaps; public float MaxSpin, WorstJump; public string WorstAt = "";
        readonly HashSet<int> seen = new HashSet<int>();
        /// <summary>A pool car as last measured: when, metres from the camera, tilt to the road (deg), spin (rad/s), its highest wheel (m).</summary>
        public struct Reading { public float t, dist, tilt, spin, high; }
        public readonly Dictionary<int, Reading> Now = new Dictionary<int, Reading>();

        public TrafficWheelProbe()
        {
            for (int i = 0; i < 5; i++) { Gap[i] = new List<float>(4096); Tilt[i] = new List<float>(4096); }
            rows.Append("t,car,dist_m,kmh,far_level,tilt_to_road_deg,roll_deg,pitch_deg,road_bank_deg,road_climb_deg,spin_rad_s,FL_cm,FR_cm,RL_cm,RR_cm\n");
            jumps.Append("t,car,dist_m,kmh,far_level,level_changed,tilt_to_road_deg,spin_rad_s,wheel,from_cm,to_cm\n");
        }

        static bool Road(Vector3 p, out RaycastHit h)
            => Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out h, 4f, 1 << 8, QueryTriggerInteraction.Ignore) ||
               Physics.Raycast(p + Vector3.up * 1.0f, Vector3.down, out h, 3f, 1, QueryTriggerInteraction.Ignore);

        /// <summary>Once a frame, from LateUpdate (the bodies are drawn where they are then).</summary>
        public void Frame()
        {
            var ts = TrafficSystem.Instance; var ct = City.CityTraffic.Instance; var cam = Camera.main;
            if ((ts == null && ct == null) || cam == null) return;
            cityCars.Clear(); if (ct != null) ct.DrivenCars(cityCars);
            Frames++;
            Vector3 eye = cam.transform.position;
            int pool = ts != null ? ts.PoolCount : 0;
            for (int q = 0; q < pool + cityCars.Count; q++)
            {
                // a race's traffic by its place in the pool, the free city's by the order they are first seen in
                int j = q; Transform car;
                if (q < pool)
                {
                    if (!ts.PoolDriven(j)) { if (tracks.TryGetValue(j, out var gone)) gone.have = false; continue; }
                    car = ts.PoolCar(j);
                }
                else { car = cityCars[q - pool]; if (!cityId.TryGetValue(car, out j)) cityId[car] = j = 10000 + cityId.Count; }
                if (!tracks.TryGetValue(j, out var k))
                {
                    k = new Track { root = car, name = car.name.Replace("Traffic_", "") + "#" + j };
                    k.rb = k.root.GetComponent<Rigidbody>(); k.shell = k.root.Find("Shell");
                    if (k.shell == null) continue;
                    k.lod = k.shell.GetComponent<LODGroup>();
                    bool four = true;
                    for (int i = 0; i < 4; i++)
                    {
                        k.w[i] = k.shell.Find("Wheel" + i); var mf = k.w[i] != null ? k.w[i].GetComponent<MeshFilter>() : null;
                        if (mf == null || mf.sharedMesh == null) { four = false; break; }
                        var b = mf.sharedMesh.bounds; var s = k.w[i].localScale;
                        k.r[i] = Mathf.Max(b.extents.y * s.y, b.extents.z * s.z); k.rest[i] = new Vector3(k.w[i].localPosition.x, k.r[i], k.w[i].localPosition.z);
                    }
                    if (!four) continue;
                    tracks[j] = k;
                }
                float dist = Vector3.Distance(eye, k.root.position);
                if (dist > FarM) { k.have = false; continue; }
                seen.Add(j);
                bool far = false;
                if (k.lod != null)
                {
                    float h = k.lod.size * Mathf.Abs(k.shell.lossyScale.y) / Mathf.Max(0.1f, 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
                    far = h < k.lod.GetLODs()[0].screenRelativeTransitionHeight;
                }
                var foot = new Vector3[4]; var road = new Vector3[4]; var gap = new float[4]; bool all = true;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 hub = far ? k.shell.TransformPoint(k.rest[i]) : k.w[i].position, axle = far ? k.shell.right : k.w[i].right;
                    Vector3 d = Vector3.down - axle * Vector3.Dot(Vector3.down, axle);
                    foot[i] = hub + d.normalized * k.r[i];
                    if (!Road(foot[i], out var hit)) { all = false; break; }
                    road[i] = hit.point; gap[i] = foot[i].y - hit.point.y;
                }
                if (!all) { k.have = false; continue; }
                Vector3 n = Vector3.Cross(road[0] + road[1] - road[2] - road[3], road[1] + road[3] - road[0] - road[2]).normalized;
                float tilt = Vector3.Angle(k.shell.up, n), spin = k.rb != null ? k.rb.angularVelocity.magnitude : 0f, kmh = k.rb != null ? k.rb.linearVelocity.magnitude * 3.6f : 0f;
                Now[j] = new Reading { t = Time.time, dist = dist, tilt = tilt, spin = spin, high = Mathf.Max(Mathf.Max(gap[0], gap[1]), Mathf.Max(gap[2], gap[3])) };
                int band = 0; while (band < 4 && dist > Bands[band]) band++;
                Tilt[band].Add(tilt); if (spin > MaxSpin) MaxSpin = spin;
                float lo = Mathf.Min(Mathf.Min(gap[0], gap[1]), Mathf.Min(gap[2], gap[3]));
                int up = 0;
                for (int i = 0; i < 4; i++)
                {
                    Gap[band].Add(gap[i]); if (gap[i] > 0.03f) up++;
                    if (Mathf.Abs(gap[i]) > WorstGap[band]) { WorstGap[band] = Mathf.Abs(gap[i]); if (band >= 0 && Mathf.Abs(gap[i]) >= Mathf.Max(WorstGap)) WorstAt = $"{k.name} at {dist:0} m, ({k.root.position.x:0.0},{k.root.position.z:0.0}), t {Time.time:0.0}"; }
                }
                if (up > 0) TwoUp[band]++;
                // a jump: from one drawn frame to the next, the same car
                if (k.have && Time.time - k.lastT < 0.12f)
                {
                    if (far != k.wasFar) LodSwaps++;
                    int worst = -1; float by = JumpM;
                    for (int i = 0; i < 4; i++) { float dj = Mathf.Abs(gap[i] - k.gap[i]); if (dj > by) { by = dj; worst = i; } }
                    if (worst >= 0)
                    {
                        Jumps[band]++; if (by > WorstJump) WorstJump = by;
                        if (jumps.Length < 2000000)
                            jumps.Append(F(Time.time, "0.00")).Append(',').Append(k.name).Append(',').Append(F(dist, "0.0")).Append(',').Append(F(kmh, "0")).Append(',').Append(far ? 1 : 0).Append(',').Append(far != k.wasFar ? 1 : 0).Append(',')
                                 .Append(F(tilt, "0.0")).Append(',').Append(F(spin, "0.00")).Append(',').Append("FL FR RL RR".Split(' ')[worst]).Append(',').Append(F(k.gap[worst] * 100f, "0.0")).Append(',').Append(F(gap[worst] * 100f, "0.0")).Append('\n');
                    }
                }
                for (int i = 0; i < 4; i++) k.gap[i] = gap[i];
                k.have = true; k.wasFar = far; k.lastT = Time.time;
                if (Time.time >= k.nextRow && rows.Length < 12000000)
                {
                    k.nextRow = Time.time + 0.1f;
                    var fwd = k.shell.forward; var rt = k.shell.right;
                    rows.Append(F(Time.time, "0.00")).Append(',').Append(k.name).Append(',').Append(F(dist, "0.0")).Append(',').Append(F(kmh, "0")).Append(',').Append(far ? 1 : 0).Append(',').Append(F(tilt, "0.00")).Append(',')
                        .Append(F(Mathf.Asin(Mathf.Clamp(rt.y, -1f, 1f)) * Mathf.Rad2Deg, "0.00")).Append(',').Append(F(Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg, "0.00")).Append(',')
                        .Append(F(Slope(road[1] + road[3] - road[0] - road[2]), "0.00")).Append(',').Append(F(Slope(road[0] + road[1] - road[2] - road[3]), "0.00")).Append(',').Append(F(spin, "0.000"));
                    for (int i = 0; i < 4; i++) rows.Append(',').Append(F(gap[i] * 100f, "0.0"));
                    rows.Append('\n');
                }
            }
            Cars = seen.Count;
        }

        static float Slope(Vector3 v) => Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg;
        static string F(float v, string f) => v.ToString(f, CI);
        static float At(List<float> sorted, float q) => sorted.Count == 0 ? 0f : sorted[Mathf.Clamp(Mathf.RoundToInt(q * (sorted.Count - 1)), 0, sorted.Count - 1)];

        public string Rows => rows.ToString();
        public string JumpRows => jumps.ToString();
        public int Samples { get { int n = 0; foreach (var g in Gap) n += g.Count / 4; return n; } }
        /// <summary>The height off the road (m, either way) that this share of all wheels stays under, at any distance.</summary>
        public float GapAt(float share) { var a = new List<float>(); foreach (var g in Gap) foreach (float v in g) a.Add(Mathf.Abs(v)); a.Sort(); return At(a, share); }
        public float TiltAt(float share) { var a = new List<float>(); foreach (var g in Tilt) a.AddRange(g); a.Sort(); return At(a, share); }
        public int AllJumps { get { int n = 0; foreach (int j in Jumps) n += j; return n; } }

        public string Summary()
        {
            var s = new StringBuilder();
            s.Append($"{Cars} cars, {Frames} frames, {Samples} car-frames within {FarM:0} m, stance {(TrafficStance.On ? "ON" : "OFF (as PC138B)")}; greatest spin left in a body {MaxSpin.ToString("0.00", CI)} rad/s; level of detail changed in view {LodSwaps} times\n");
            s.Append("distance m | car-frames | wheel off the road cm: half / 95 % / 99 % / worst | a wheel over 3 cm in the air | tilt to the road deg: half / 95 % / worst | jumps over 2 cm in one frame\n");
            for (int b = 0; b < 5; b++)
            {
                var g = new List<float>(Gap[b].Count); foreach (float v in Gap[b]) g.Add(Mathf.Abs(v) * 100f); g.Sort();
                var t = new List<float>(Tilt[b]); t.Sort();
                int n = Tilt[b].Count;
                s.Append($"{(b == 0 ? 0f : Bands[b - 1]):0}-{Bands[b]:0} | {n} | {F(At(g, 0.5f), "0.0")} / {F(At(g, 0.95f), "0.0")} / {F(At(g, 0.99f), "0.0")} / {F(WorstGap[b] * 100f, "0.0")} | {(n > 0 ? F(100f * TwoUp[b] / n, "0") : "-")} % | " +
                         $"{F(At(t, 0.5f), "0.0")} / {F(At(t, 0.95f), "0.0")} / {F(At(t, 1f), "0.0")} | {Jumps[b]}\n");
            }
            if (WorstAt.Length > 0) s.Append("worst wheel: " + WorstAt + "\n");
            return s.ToString();
        }
    }
}

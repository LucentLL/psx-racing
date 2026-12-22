using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// ONE WATER FOR EVERY CAR, EVERYWHERE (water-1221; the owner, 2026-12-21: "New water assets/physics not used in
    /// Charlotte or beach maps"). Every body of water the game draws - Lake Lure, the Rocky Broad, the Bogue sea and
    /// sound, Charlotte's lakes, rivers, creeks and ponds - is registered here as a <see cref="WaterSurface"/>: where it
    /// is (a grid of cells), how high its surface stands there and which way it runs. A car asks it every physics step
    /// (<see cref="Apply"/>, from CarController.FixedUpdate) and gets the same physics in all of them:
    ///   * the tyres wade: each wheel in the water is dragged by the water against its motion relative to the water
    ///     (a 0.2 m wide tyre, its wetted height, Cd 1.0) - a puddle-deep ford slows you, a hub-deep one hauls you up;
    ///   * the body wades: once the water is over the sills the body's own submerged frontal and side area is dragged;
    ///   * it lifts: the displaced volume of the floor pan pushes up (capped well under the car's weight, so it never
    ///     floats away), taking load off the tyres - they lose grip as they would;
    ///   * running water pushes: all of the drag is against the car's speed RELATIVE TO THE FLOW, so a car stopped in
    ///     the Rocky Broad's rapids is carried downstream;
    ///   * the existing incident rules read it too: StuckRecovery's "IN THE WATER" and DamageModel's water incident
    ///     (hydrolock) now ask <see cref="SurfaceAt"/> instead of only the coast's "Sea" plane.
    /// LAB "waterphys" (PSX_WATERPHYS=0: the old rules, nothing but the Bogue sea plane).
    /// </summary>
    public static class WaterBodies
    {
        /// <summary>LAB "waterphys": the shared water physics on (default) or the old rules.</summary>
        public static bool PhysicsOn   // default OLD until a play-mode drive passes
        {
            get => physicsOn;
            set { if (physicsOn == value) return; physicsOn = value; if (value) WaterSurface.BuildWaiting(); }   // (review136) the city tiles' grids are made only now
        }
        static bool physicsOn = System.Environment.GetEnvironmentVariable("PSX_WATERPHYS") == "1";

        const float Rho = 1000f;          // kg/m3
        const float TyreWidthM = 0.21f;
        const float TyreCd = 1.0f;
        const float BodyCd = 1.05f;       // a blunt box pushed through water
        const float FloorClearM = 0.16f;  // the sills' height over the contact patch
        const float BodyLengthM = 4.3f, BodyWidthM = 1.75f;
        const float FloatShare = 0.55f;   // a car's shell is not watertight: share of the floor pan's volume that floats
        const float RollDamp = 3.5f;      // N m s per kg: water round a sunken shell stops its pitching and rolling within half a second
        const float MaxLift = 0.8f;       // never more than this share of the car's weight (it settles, it does not sail)
        const float HashCell = 256f;

        static readonly List<WaterSurface> all = new List<WaterSurface>();
        static readonly Dictionary<long, List<WaterSurface>> hash = new Dictionary<long, List<WaterSurface>>();

        public static int Count => all.Count;
        public static IReadOnlyList<WaterSurface> All => all;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Play begins with nothing registered. The editor without a domain reload kept the edit-mode copies,
        /// and a scene object keeps its id into play: Add took the play-mode one for "already in", the hash held only
        /// destroyed objects, and no car ever found water (water-1221's play check read "ALL HOLD" with a dry car).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); hash.Clear(); big.Clear(); last.Clear(); }

        public static void Add(WaterSurface s)
        {
            if (s == null || s.cols <= 0 || s.rows <= 0) return;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(all[i], s)) return;
                if (all[i] == null) Drop(i);   // destroyed without its OnDisable (edit mode)
            }
            all.Add(s);
            s.hashed.Clear();
            int x0 = Mathf.FloorToInt(s.ox / HashCell), x1 = Mathf.FloorToInt((s.ox + s.cols * s.cell) / HashCell);
            int z0 = Mathf.FloorToInt(s.oz / HashCell), z1 = Mathf.FloorToInt((s.oz + s.rows * s.cell) / HashCell);
            // a sea plane can be tens of km across: such a surface goes on the big list instead of every hash cell
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 4096) { big.Add(s); return; }
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    long k = Key(x, z);
                    if (!hash.TryGetValue(k, out var l)) hash[k] = l = new List<WaterSurface>(2);
                    l.Add(s); s.hashed.Add(k);
                }
        }

        static readonly List<WaterSurface> big = new List<WaterSurface>();

        public static void Remove(WaterSurface s)
        {
            if (s is null) return;
            for (int i = all.Count - 1; i >= 0; i--) if (ReferenceEquals(all[i], s)) Drop(i);
        }

        // by reference, never by Unity's id equality (see ResetStatics)
        static void Drop(int at)
        {
            var s = all[at];
            all.RemoveAt(at);
            if (s is null) return;
            for (int i = big.Count - 1; i >= 0; i--) if (ReferenceEquals(big[i], s)) big.RemoveAt(i);
            foreach (long k in s.hashed)
                if (hash.TryGetValue(k, out var l))
                {
                    for (int i = l.Count - 1; i >= 0; i--) if (ReferenceEquals(l[i], s)) l.RemoveAt(i);
                    if (l.Count == 0) hash.Remove(k);
                }
            s.hashed.Clear();
        }

        /// <summary>The water's surface over (x, z), if any water is drawn there: its height and its flow (world x, z
        /// m/s). Where two bodies overlap (a river's mouth in its lake) the higher surface answers.</summary>
        public static bool SurfaceAt(Vector3 p, out float y, out Vector2 flow)
        {
            y = float.NegativeInfinity; flow = Vector2.zero;
            bool any = false;
            if (hash.TryGetValue(Key(Mathf.FloorToInt(p.x / HashCell), Mathf.FloorToInt(p.z / HashCell)), out var l))
                for (int i = 0; i < l.Count; i++)
                    if (l[i] != null && l[i].Sample(p.x, p.z, out float sy, out Vector2 sf) && sy > y) { y = sy; flow = sf; any = true; }
            for (int i = 0; i < big.Count; i++)
                if (big[i] != null && big[i].Sample(p.x, p.z, out float sy, out Vector2 sf) && sy > y) { y = sy; flow = sf; any = true; }
            return any;
        }

        public static bool SurfaceAt(Vector3 p, out float y) => SurfaceAt(p, out y, out _);

        /// <summary>How far under the water <paramref name="p"/> is (m), 0 when dry or where no water is drawn.</summary>
        public static float DepthAt(Vector3 p) => SurfaceAt(p, out float y) ? Mathf.Max(0f, y - p.y) : 0f;

        // ---------------------------------------------------------------- the car
        /// <summary>The last step's numbers per car (tools, the self-test, the HUD's tow prompt).</summary>
        public struct Reading { public float wheelDepth, bodyDepth, dragN, liftN, at; public Vector2 flow; }
        static readonly Dictionary<Object, Reading> last = new Dictionary<Object, Reading>();
        public static Reading LastFor(Object car) => car != null && last.TryGetValue(car, out var r) ? r : default;

        /// <summary>Every physics step, from CarController.FixedUpdate after the aero: the water's forces on this car.
        /// Nothing (one dictionary probe) where no water is drawn near it.</summary>
        public static void Apply(CarController car, Rigidbody body, float dt)
        {
            if (!PhysicsOn || body == null) return;
            if (all.Count == 0 && !StageWater.Ensure()) return;   // (a stage scene built before its water had surfaces: from its data, once)
            var t = car.transform;
            Vector3 c = t.position;
            if (!SurfaceAt(c, out float surf, out Vector2 flow)) { Forget(car); return; }
            // well clear above it (a deck over the sound, the road beside the lake): nothing to do
            if (c.y - surf > 2.5f) { Forget(car); return; }

            Vector3 vel = body.linearVelocity;
            Vector3 flow3 = new Vector3(flow.x, 0f, flow.y);
            float dragTotal = 0f, liftTotal = 0f, maxWheel = 0f;
            float weight = body.mass * Physics.gravity.magnitude;
            // HORIZONTAL DRAG, gathered first and applied once, under ONE ceiling (water-1221 round 2; the coordinator:
            // "26 g on entering the lake is a crash, not water"): the water alone never decelerates the car by more than
            // MaxDragG, and that ceiling itself ramps in with how deep the car sits - no step at the surface, a puddle
            // can only ever take a fraction of a g.
            Vector3 dragF = Vector3.zero; float dragMag = 0f;
            int nPts = 0;
            // THE TYRES: each wheel's wetted height. Applied on the car's own centre line at that axle (not at the
            // wheel), so one wheel in a ford slows the car without yanking it round (no spin, no snatch at the wheel).
            for (int i = 0; i < 4; i++)
            {
                var hub = car.wheelHubs != null && i < car.wheelHubs.Length ? car.wheelHubs[i] : null;
                if (hub == null) continue;
                float r = car.WheelRadiusOf(i);
                Vector3 hp = hub.position;
                Vector3 bottom = hp - t.up * r;
                if (!SurfaceAt(bottom, out float wy, out Vector2 wf)) continue;
                float wet = Mathf.Clamp(wy - bottom.y, 0f, 2f * r);
                if (wet <= 0.005f) continue;
                maxWheel = Mathf.Max(maxWheel, wet);
                Vector3 rel = body.GetPointVelocity(hp) - new Vector3(wf.x, 0f, wf.y);
                rel.y = 0f;
                float sp = rel.magnitude;
                if (sp > 0.01f)
                {
                    float f = 0.5f * Rho * TyreCd * TyreWidthM * wet * sp * sp;
                    Vector3 onAxis = c + Vector3.Project(bottom + t.up * (wet * 0.5f) - c, t.forward) - t.up * 0.2f;
                    ptF[nPts] = -rel / sp * f; ptAt[nPts] = onAxis; nPts++;
                    dragF += -rel / sp * f; dragMag += f;
                }
            }
            // THE BODY: over the sills
            Vector3 floor = c - t.up * Mathf.Max(0.05f, BodyFloorDrop(car) - FloorClearM);
            float bodyWet = Mathf.Max(0f, surf - floor.y);
            if (bodyWet > 0.005f)
            {
                float h = Mathf.Min(bodyWet, 1.3f);
                Vector3 rel = vel - flow3; rel.y = 0f;
                float sp = rel.magnitude;
                if (sp > 0.01f)
                {
                    // the area the motion meets: the front's width or the side's length, by the heading
                    Vector3 dir = rel / sp;
                    float along = Mathf.Abs(Vector3.Dot(dir, Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized));
                    float width = Mathf.Lerp(BodyLengthM, BodyWidthM, along);
                    float f = 0.5f * Rho * BodyCd * width * h * sp * sp;
                    ptF[nPts] = -dir * f; ptAt[nPts] = c - t.up * 0.2f; nPts++;   // through the centre: no pitch-over, no spin
                    dragF += -dir * f; dragMag += f;
                }
            }
            if (nPts > 0)
            {
                // the ceiling: MaxDragG at full depth (the body half under), ramping from FordDragG with a wheel just wet;
                // and never more than brings the car to the water's own speed in this step (no reversal)
                float sub = Mathf.Clamp01(Mathf.Max(bodyWet / 0.6f, maxWheel / 0.62f * 0.5f));
                float ceilN = body.mass * Physics.gravity.magnitude * Mathf.Lerp(FordDragG, MaxDragG, sub);
                Vector3 relC = vel - flow3; relC.y = 0f;
                ceilN = Mathf.Min(ceilN, body.mass * relC.magnitude / Mathf.Max(dt, 1e-3f) * 0.5f);
                float k = dragMag > ceilN ? ceilN / dragMag : 1f;
                for (int p = 0; p < nPts; p++) body.AddForceAtPosition(ptF[p] * k, ptAt[p]);
                dragTotal = dragMag * k;
            }
            if (bodyWet > 0.005f)
            {
                float h = Mathf.Min(bodyWet, 1.3f);
                // vertical: the water damps the bob, and the floor pan's volume lifts
                float lift = Mathf.Min(Rho * Physics.gravity.magnitude * BodyLengthM * BodyWidthM * h * FloatShare, weight * MaxLift);
                float vy = vel.y;
                float damp = -Mathf.Sign(vy) * Mathf.Min(Mathf.Min(0.5f * Rho * 1.2f * BodyLengthM * BodyWidthM * vy * vy, body.mass * Mathf.Abs(vy) / Mathf.Max(dt, 1e-3f) * 0.5f), weight * MaxDragG);   // a splash-down is a jolt, not a crash
                // lift at the four corners by their own depth: a nose-in car is lifted at the nose (it rights itself)
                float sum = 0f; var share = cornerShare; var at = cornerAt;
                for (int k = 0; k < 4; k++)
                {
                    float sx = (k & 1) == 0 ? -0.5f : 0.5f, sz = k < 2 ? 0.5f : -0.5f;
                    // (water3-1222) at the middle of the wetted height, where a hull's lift acts, not at the floor under the
                    // weight: from there it pushed a sunken car over on its roof (110 km/h off the beach: tilt -1.0 and it stayed)
                    at[k] = floor + t.up * (h * 0.5f) + t.right * (sx * BodyWidthM * 0.8f) + t.forward * (sz * BodyLengthM * 0.8f);
                    share[k] = Mathf.Max(0f, surf - at[k].y);
                    sum += share[k];
                }
                if (sum > 1e-4f)
                    for (int k = 0; k < 4; k++) body.AddForceAtPosition(Vector3.up * ((lift + damp) * share[k] / sum), at[k]);
                liftTotal = lift;
                body.AddTorque(-body.angularVelocity * (body.mass * RollDamp * Mathf.Clamp01(bodyWet / 0.6f)));
            }
            last[car] = new Reading { wheelDepth = maxWheel, bodyDepth = bodyWet, dragN = dragTotal, liftN = liftTotal, flow = flow, at = Time.fixedTime };
            if (maxWheel > 0.02f) WaterSplash.EnsureOn(car);
        }

        /// <summary>A loose body with no wheels of its own to wade on (a wrecked traffic car, its origin at the road
        /// under its tyres): the same drag, ceiling and lift as a car's body. Call it every physics step.</summary>
        public static void ApplyLoose(Rigidbody body, float halfW, float halfL, float dt)
        {
            if (!PhysicsOn || body == null || body.isKinematic || all.Count == 0) return;
            Vector3 c = body.position;
            if (!SurfaceAt(c, out float surf, out Vector2 flow)) return;
            float h = Mathf.Min(surf - c.y - FloorClearM, 1.3f);
            if (h <= 0.005f) return;
            float g = Physics.gravity.magnitude, weight = body.mass * g;
            Vector3 vel = body.linearVelocity;
            Vector3 rel = vel - new Vector3(flow.x, 0f, flow.y); rel.y = 0f;
            float sp = rel.magnitude;
            if (sp > 0.01f)
            {
                Vector3 dir = rel / sp;
                float along = Mathf.Abs(Vector3.Dot(dir, Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized));
                float f = 0.5f * Rho * BodyCd * 2f * Mathf.Lerp(halfL, halfW, along) * h * sp * sp;
                float ceilN = Mathf.Min(weight * Mathf.Lerp(FordDragG, MaxDragG, Mathf.Clamp01(h / 0.6f)), body.mass * sp / Mathf.Max(dt, 1e-3f) * 0.5f);
                body.AddForce(-dir * Mathf.Min(f, ceilN));
            }
            float lift = Mathf.Min(Rho * g * 4f * halfW * halfL * h * FloatShare, weight * MaxLift);
            float vy = vel.y;
            float damp = -Mathf.Sign(vy) * Mathf.Min(Mathf.Min(0.5f * Rho * 1.2f * 4f * halfW * halfL * vy * vy, body.mass * Mathf.Abs(vy) / Mathf.Max(dt, 1e-3f) * 0.5f), weight * MaxDragG);
            body.AddForce(Vector3.up * (lift + damp));
            body.AddTorque(-body.angularVelocity * (body.mass * 1.5f * Mathf.Clamp01(h / 0.6f)));   // the water stops it spinning
        }

        // ---------------------------------------------------------------- Charlotte's water, running
        /// <summary>LAB "cityflow" (water-1221): Charlotte's creeks and rivers given the water contract at tile load
        /// (depth across the channel, the flow down it), so the HD water runs down them as it does down the Rocky
        /// Broad - and the physics carries a car with them. OLD: every city water a still, turbid pond.</summary>
        public static bool CityFlow = System.Environment.GetEnvironmentVariable("PSX_WATER_CITYFLOW") == "1";   // default OLD: no creek seen running in a picture yet

        /// <summary>
        /// The city tile's water mesh carries no colour and no uv2 (CityMeshes.BuildWater). What it does carry says
        /// what each piece is: a lake's uv is the world over 26 m; a creek's v is metres along its line over 40 and its
        /// u 0..1 across; a mapped river's v is its segment index over 3 and its u 0..1 across. OpenStreetMap draws
        /// a waterway in the way it flows, so v grows downstream. Per triangle the uv's gradient on the ground gives
        /// that heading; the contract written: colour r depth (deepest mid-channel; a lake 3 m), b white water 0,
        /// uv2 the flow (creek 0.5, river 0.35 m/s - Charlotte's are slow, the Catawba dammed). Returns the
        /// running triangles' share.
        /// </summary>
        public static float CityWaterContract(Mesh m)
        {
            var v = m.vertices; var uv = m.uv; var tri = m.triangles;
            if (v.Length == 0 || uv.Length != v.Length) return 0f;
            var col = new Color32[v.Length];
            var flow = new Vector2[v.Length];
            bool rapids = WaterLook.Rapids;   // (water3-1221) the creeks' own metres and their riffles, for HDRapids
            // (water3-1222) written beside the mesh's own uv, never into it: a quad's two triangles share two corners, and the
            // second read the first one's metres as its shares - no creek, a river's slow flow in a wrong heading, no riffle
            var metres = rapids ? (Vector2[])uv.Clone() : null;
            for (int i = 0; i < col.Length; i++) col[i] = new Color32(Depth(1.0f), 0, 0, 255);
            int running = 0, tris = 0;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int a = tri[k], b = tri[k + 1], c = tri[k + 2];
                Vector2 e1 = new Vector2(v[b].x - v[a].x, v[b].z - v[a].z), e2 = new Vector2(v[c].x - v[a].x, v[c].z - v[a].z);
                float det = e1.x * e2.y - e1.y * e2.x;
                tris++;
                if (Mathf.Abs(det) < 1e-6f) continue;
                Vector2 du = new Vector2(uv[b].x - uv[a].x, uv[c].x - uv[a].x), dv = new Vector2(uv[b].y - uv[a].y, uv[c].y - uv[a].y);
                // gradient g with g.e1 = d1, g.e2 = d2
                Vector2 gu = new Vector2((du.x * e2.y - du.y * e1.y) / det, (du.y * e1.x - du.x * e2.x) / det);
                Vector2 gv = new Vector2((dv.x * e2.y - dv.y * e1.y) / det, (dv.y * e1.x - dv.x * e2.x) / det);
                const float lake = 1f / 26f;
                bool isLake = Mathf.Abs(gu.x - lake) < lake * 0.02f && Mathf.Abs(gu.y) < lake * 0.02f && Mathf.Abs(gv.y - lake) < lake * 0.02f && Mathf.Abs(gv.x) < lake * 0.02f;
                if (isLake) { col[a] = col[b] = col[c] = new Color32(Depth(3f), 0, 0, 255); continue; }
                float gl = gv.magnitude;
                if (gl < 1e-5f) continue;
                bool creek = Mathf.Abs(gl - 1f / 40f) < 0.004f;
                float speed = creek ? (rapids ? 0.9f : 0.5f) : 0.35f, deep = creek ? 0.7f : 2.5f;
                Vector2 f = gv / gl * speed;
                float wide = gu.magnitude > 1e-4f ? 1f / gu.magnitude : 6f;   // metres to one u: the sheet's width
                foreach (int i in new[] { a, b, c })
                {
                    float x = Mathf.Clamp01(uv[i].x) * 2f - 1f;
                    byte white = 0;
                    if (creek && rapids)
                    {
                        // riffles and pools: a creek runs white over its gravel bars and lies still between them
                        float along = uv[i].y * 40f;
                        float riffle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.72f, Mathf.PerlinNoise(along / 31f, 0.37f)));
                        white = (byte)Mathf.RoundToInt(255f * (0.08f + 0.42f * riffle) * (1f - 0.35f * Mathf.Abs(x)));
                        metres[i] = new Vector2(x * 0.5f * wide / RapidUvM, along / RapidUvM);
                    }
                    col[i] = new Color32(Depth(Mathf.Lerp(-0.3f, deep, 1f - x * x)), 0, white, 255);
                    flow[i] = f;
                }
                running++;
            }
            m.colors32 = col;
            m.SetUVs(1, flow);
            if (rapids) m.uv = metres;
            return tris > 0 ? running / (float)tris : 0f;
        }

        /// <summary>Metres to one unit of a running water's uv (StageRiver's own; WaterPresets' absorb.w tells the shader).</summary>
        public const float RapidUvM = 8f;

        // the stage builder's DepthRed: 0.5 at the waterline, +/-12 m across the byte
        public static byte Depth(float d) => (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + d / 24f) * 255f);

        static readonly float[] cornerShare = new float[4];
        static readonly Vector3[] ptF = new Vector3[5], ptAt = new Vector3[5];
        /// <summary>The water's drag ceiling: a just-wet wheel (a ford) and a car half under (round 2: 2-3 g at most).</summary>
        const float FordDragG = 0.35f, MaxDragG = 2.5f;
        static readonly Vector3[] cornerAt = new Vector3[4];

        static void Forget(Object car) { if (last.Count > 0) last.Remove(car); }

        /// <summary>How far the floor pan stands under the car's origin: from the wheels' hubs and radius (the origin
        /// sits about at hub height on the game's cars).</summary>
        static float BodyFloorDrop(CarController car)
        {
            var t = car.transform;
            float drop = 0.3f; int n = 0; float sum = 0f;
            if (car.wheelHubs != null)
                for (int i = 0; i < car.wheelHubs.Length && i < 4; i++)
                {
                    if (car.wheelHubs[i] == null) continue;
                    // the contact patch's height under the origin, along the car's up
                    sum += Vector3.Dot(t.position - (car.wheelHubs[i].position - t.up * car.WheelRadiusOf(i)), t.up);
                    n++;
                }
            if (n > 0) drop = Mathf.Max(0.1f, sum / n);
            return drop;
        }

        // ---------------------------------------------------------------- scenes without baked surfaces
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => AdoptSea();
            AdoptSea();
        }

        /// <summary>A coast stage built before water-1221 has its sea plane ("Sea", flat, no collider) and no
        /// WaterSurface: it is the water everywhere inside its bounds (the land stands up through it).</summary>
        static void AdoptSea()
        {
            var sea = GameObject.Find("Sea");
            if (sea == null || sea.GetComponent<WaterSurface>() != null) return;
            var r = sea.GetComponent<Renderer>();
            if (r == null) return;
            var s = sea.AddComponent<WaterSurface>();
            s.SetFlat(r.bounds, 8f);
        }
    }
}

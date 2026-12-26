using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The cloud a scrubbing tyre throws off: white rubber smoke on tarmac,
    /// pale dust everywhere else.
    ///
    /// Hand-rolled rather than a ParticleSystem, for the same reason the rest
    /// of this game's presentation is hand-rolled: the puffs have to take the
    /// scene's manual fog (PSX/Decal reads the same _PSXFog globals every
    /// surface does), snap to the low-resolution grid with everything else, and
    /// be emitted from a contact patch the physics already computed. Wiring a
    /// ParticleSystem to all three is more code than the forty lines of
    /// integration below, and none of it would be readable.
    ///
    /// A fixed pool with no allocation after Awake, one mesh, one draw call.
    /// Dead particles collapse to a degenerate quad rather than being compacted
    /// out — the index buffer is built once and never touched again.
    ///
    /// The billboards face the MAIN camera, which is also the camera the
    /// mirror does not use. A puff seen in the rear-view is therefore edge-on
    /// to the wrong eye; at 128 pixels wide, behind a car, that is not a
    /// difference anyone can see, and it saves rebuilding the mesh twice.
    /// </summary>
    public class TireSmoke : MonoBehaviour
    {
        public CarController car;
        public Material material;

        /// <summary>Live puffs at once. The player's car earns a bigger pool
        /// than the opponents': its smoke is the smoke being looked at.</summary>
        public int capacity = 48;
        /// <summary>Scales emission and size together, so an opponent four car
        /// lengths away is not throwing up the same wall of smoke as the car
        /// the camera is on.</summary>
        public float density = 1f;

        /// <summary>Scrub speed where a tyre starts smoking, in m/s. Higher
        /// than the marks': rubber is laid down well before it starts to
        /// vaporise, which is why a car can leave a line without a cloud.</summary>
        const float SlideStart = 2.6f;
        const float SlideFull = 9f;

        /// <summary>LAB row "tyresmoke" (live, FEEL-1220): sideways smoke only
        /// from a slide HELD past <see cref="HoldStart"/>; a locked or spinning
        /// wheel smokes at once. Off = every slide over SlideStart smokes.</summary>
        public static bool Held = System.Environment.GetEnvironmentVariable("PSX_TYRESMOKE") != "0";
        public const float HoldStart = 0.30f, HoldRamp = 0.30f;
        readonly float[] held = new float[4];
        /// <summary>Puffs emitted since Awake (for checks).</summary>
        public int Emitted;

        /// <summary>Puffs per second per wheel at full scrub. High enough that
        /// consecutive ones OVERLAP at racing speed — a rate that leaves gaps
        /// reads as a row of circles being dropped on the road rather than as
        /// a cloud coming off a tyre.</summary>
        const float RateAtFull = 42f;

        const float LifeMin = 0.55f, LifeMax = 1.15f;
        const float SizeStart = 0.55f, SizeEnd = 2.9f;
        /// <summary>Peak opacity of one puff. Deliberately low — the cloud is
        /// made of a dozen of these stacked, and each one being solid is how
        /// smoke ends up looking like cotton wool.</summary>
        const float Alpha = 0.28f;
        /// <summary>Fraction of a puff's life spent fading IN. The rest fades
        /// out; a particle that appears at full opacity pops.</summary>
        const float FadeIn = 0.18f;

        /// <summary>Upward drift and how quickly the cloud gives up the car's
        /// velocity it was born with.</summary>
        const float Rise = 1.15f;
        const float Drag = 1.9f;
        /// <summary>How much of the car's own velocity a puff inherits. Smoke
        /// is left behind, not carried — at 1 the cloud would travel with the
        /// car and never appear to come off the tyres at all.</summary>
        const float Inherit = 0.30f;

        // ---- A BURNOUT ON THE SPOT (LaunchGrid). Nothing drives away from this cloud, so it is made otherwise than a slide's: the
        // tread throws it back along the road, flat; it slows, swells, and rises behind the car.
        /// <summary>Live puffs of a player's burnout. A slide keeps to its own <see cref="capacity"/>.</summary>
        const int StandPool = 130;
        const float StandLifeMin = 1.5f, StandLifeMax = 2.5f;
        const float StandStart = 0.6f, StandEnd = 3f, StandAlpha = 0.45f;
        /// <summary>A puff's height over its width, new and old.</summary>
        const float StandFlat = 0.5f, StandTall = 0.85f;
        /// <summary>The chase lens stands in its way: a puff is clear this near (m) and whole that much farther on.</summary>
        const float StandNear = 1.8f, StandNearFade = 2.6f;

        static readonly Color32 RoadSmoke = new Color32(0xE8, 0xE8, 0xEE, 0xFF);
        static readonly Color32 DirtSmoke = new Color32(0xC6, 0xAE, 0x84, 0xFF);

        struct Puff
        {
            public Vector3 pos, vel;
            public float age, life, spin;
            /// <summary>Per-puff size multiplier. Without it every puff is the
            /// same circle at the same moment of its life, and a dozen
            /// identical circles in a row reads as a row of circles — which is
            /// the one thing smoke never looks like.</summary>
            public float scale;
            public Color32 tint;
            /// <summary>Of a burnout on the spot: the road's own up and its height along it. Such a puff never sinks into the
            /// road as it grows (driving leaves the cut edge behind; a car that stands shows it as a straight line).</summary>
            public bool stand; public Vector3 up; public float floor;
        }

        Puff[] pool;
        int cursor;
        /// <summary>The slots a slide uses: the pool as the scene has it.</summary>
        int slideSlots;

        Mesh mesh;
        GameObject holder;
        Vector3[] verts;
        Vector2[] uvs;
        Color32[] colors;
        readonly float[] budget = new float[4];

        Camera view;
        float staticLoad = 3000f;
        /// <summary>Whether last frame had anything alive, so the frame the
        /// cloud empties still gets uploaded and the one after it does not.
        /// </summary>
        bool hadAny;

        void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            if (car != null) staticLoad = Mathf.Max(500f, car.massKg * 9.81f * 0.25f);

            capacity = Mathf.Clamp(capacity, 4, 512);
            slideSlots = capacity;
            if (LaunchGrid.On && capacity >= 60 && !Application.isMobilePlatform) capacity = Mathf.Max(capacity, StandPool);   // (the player's; a phone blends what it has)
            pool = new Puff[capacity];
            verts = new Vector3[capacity * 4];
            uvs = new Vector2[capacity * 4];
            colors = new Color32[capacity * 4];

            var tris = new int[capacity * 6];
            for (int q = 0; q < capacity; q++)
            {
                int v = q * 4, t = q * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                // Two triangles of a quad, with the puff texture mapped across
                // it. Written once: only positions and colours move.
                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(0f, 1f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(1f, 0f);
            }

            mesh = new Mesh { name = "TireSmoke" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors32 = colors;
            mesh.triangles = tris;

            holder = new GameObject(name + " Smoke") { layer = CarReflections.NoReflectLayer };
            holder.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = holder.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        void OnDestroy()
        {
            if (holder != null) Destroy(holder);
            if (mesh != null) Destroy(mesh);
        }

        void LateUpdate() => Tick(Time.deltaTime);

        BoxCollider body;
        MeshRenderer smokeRenderer;
        /// <summary>The car's body box onto the cloud's renderer: no puff is
        /// drawn inside its own car (OwnCarClip).</summary>
        void ClipToCar()
        {
            if (smokeRenderer == null && holder != null) smokeRenderer = holder.GetComponent<MeshRenderer>();
            if (body == null && car != null) body = car.GetComponent<BoxCollider>();
            if (smokeRenderer != null && car != null) OwnCarClip.Write(smokeRenderer, car.transform, body);
        }

        /// <summary>
        /// Advance the cloud by one step. Split out from LateUpdate so the
        /// preview tool can drive it on a clock of its own: Time.deltaTime is
        /// zero outside play mode, and a smoke system stepped by zero spawns
        /// nothing, moves nothing and photographs as an empty road.
        /// </summary>
        public void Tick(float dt)
        {
            ClipToCar();
            if (car == null || material == null) return;
            if (dt <= 0f) return;

            Emit(dt);
            Integrate(dt);
            BuildMesh();
        }

        void Emit(float dt)
        {
            Vector3 carVel = car.Body != null ? car.Body.linearVelocity : Vector3.zero;

            for (int i = 0; i < 4; i++)
            {
                var c = car.wheelContacts[i];
                if (!c.grounded)
                {
                    // Do not carry a budget across a jump: landing would dump
                    // every puff the wheel banked while it was in the air.
                    budget[i] = 0f;
                    held[i] = 0f;
                    continue;
                }

                float t;
                if (Held)
                {
                    // FEEL-1220: a locked or spinning wheel smokes at once; a
                    // SIDEWAYS slide only once it has been held for a moment
                    // (a slide that is caught inside HoldStart throws no cloud).
                    float lat = Mathf.Sqrt(Mathf.Max(0f, c.slide * c.slide - c.longSlide * c.longSlide));
                    held[i] = lat > SlideStart ? held[i] + dt : Mathf.Max(0f, held[i] - 2f * dt);
                    float tLat = Mathf.Clamp01((lat - SlideStart) / (SlideFull - SlideStart)) *
                                 Mathf.Clamp01((held[i] - HoldStart) / HoldRamp);
                    float tLong = Mathf.Clamp01((c.longSlide - SlideStart) / (SlideFull - SlideStart));
                    t = Mathf.Max(tLat, tLong) * Mathf.Clamp01(c.load / staticLoad);
                }
                else
                    t = Mathf.Clamp01((c.slide - SlideStart) / (SlideFull - SlideStart)) *
                        Mathf.Clamp01(c.load / staticLoad);
                // A tyre sliding on wet tarmac barely smokes: this tyre's own
                // spot (WheelContact.wetT, RoadSurface).
                if (c.onRoad) t *= Mathf.Lerp(1f, Seasons.WetSmokeKeep, c.wetT);
                if (t <= 0.01f) { budget[i] = 0f; continue; }

                float rate = t * RateAtFull * density;
                if (car.GridBurning) rate = Mathf.Min(rate, 0.95f * capacity / (StandLifeMin + StandLifeMax));   // two wheels: no puff is taken back while it shows
                budget[i] += rate * dt;
                // Bounded per frame. A long stall — a scene load, a breakpoint —
                // would otherwise hand one frame a hundred puffs and flush the
                // whole pool in an instant.
                int n = Mathf.Min(Mathf.FloorToInt(budget[i]), 4);
                budget[i] -= n;

                for (int k = 0; k < n; k++) Spawn(c, carVel, t);
                Emitted += n;
            }
        }

        void Spawn(CarController.WheelContact c, Vector3 carVel, float t)
        {
            // Sideways from the contact patch, so the cloud comes off the SIDE
            // of the tyre the way it does on a car and not out of the middle
            // of the wheel.
            Vector3 side = Vector3.Cross(c.normal, c.forward);
            if (side.sqrMagnitude > 1e-6f) side.Normalize(); else side = Vector3.right;

            var p = new Puff
            {
                pos = c.point + c.normal * 0.16f
                      + side * Random.Range(-0.22f, 0.22f)
                      + c.forward * Random.Range(-0.2f, 0.1f),
                vel = carVel * Inherit
                      + c.normal * (Rise * Random.Range(0.6f, 1.4f))
                      + side * Random.Range(-1.1f, 1.1f),
                age = 0f,
                life = Random.Range(LifeMin, LifeMax) * Mathf.Lerp(0.7f, 1f, t),
                spin = Random.Range(0f, 360f),
                scale = Random.Range(0.68f, 1.35f),
                tint = c.onRoad ? RoadSmoke : DirtSmoke,
            };
            if (car.GridBurning)
            {
                p.stand = true; p.up = c.normal; p.floor = Vector3.Dot(c.normal, c.point);
                p.pos = c.point + c.normal * 0.08f + side * Random.Range(-0.12f, 0.12f) - c.forward * Random.Range(0.1f, 0.3f);
                p.vel = c.normal * Random.Range(0.05f, 0.5f) + side * Random.Range(-2.3f, 2.3f) - c.forward * Random.Range(0.3f, 3.2f);
                p.life = Random.Range(StandLifeMin, StandLifeMax);
                FinePuffs(true);
            }

            int slots = p.stand ? capacity : slideSlots;
            if (cursor >= slots) cursor = 0;
            pool[cursor] = p;
            cursor = (cursor + 1) % slots;
        }

        /// <summary>A shown car's burnout (the drag strip's line): one wheel turning on the spot, in this pool while its own car stands.</summary>
        public void Stand(Vector3 point, Vector3 forward, Vector3 normal, float dt)
        {
            if (pool == null || material == null) return; standBudget += 0.42f * capacity / (StandLifeMin + StandLifeMax) * 2f * dt; if (standBudget < 1f) return; standBudget = Mathf.Min(standBudget - 1f, 1f);
            Vector3 side = Vector3.Cross(normal, forward); FinePuffs(true); if (cursor >= capacity) cursor = 0;
            pool[cursor] = new Puff
            {
                stand = true, up = normal, floor = Vector3.Dot(normal, point), pos = point + normal * 0.08f + side * Random.Range(-0.12f, 0.12f) - forward * Random.Range(0.1f, 0.3f),
                vel = normal * Random.Range(0.05f, 0.5f) + side * Random.Range(-2.3f, 2.3f) - forward * Random.Range(0.3f, 3.2f), life = Random.Range(StandLifeMin, StandLifeMax), spin = Random.Range(0f, 360f), scale = Random.Range(0.68f, 1.35f), tint = RoadSmoke,
            };
            cursor = (cursor + 1) % capacity;
        }
        float standBudget;

        // THE PUFF'S PICTURE FOR A STANDING BURNOUT. The slide's is 32 texels: carried off at speed nobody counts them, but a
        // cloud that stands three meters wide in front of the lens shows every one as a ring. This one is 128, runs out softly
        // and is torn by noise, so a hundred of them are wisps and not a ball. On the renderer's own block, for this car, until
        // its cloud is gone.
        static Texture2D fine;
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static MaterialPropertyBlock puffBlock;
        bool fineOn;

        void FinePuffs(bool on)
        {
            if (on == fineOn || smokeRenderer == null || material == null) return;
            if (on && fine == null) fine = MakeFine();
            var tex = on ? fine : material.mainTexture;
            if (tex == null) return;
            fineOn = on;
            if (puffBlock == null) puffBlock = new MaterialPropertyBlock();
            smokeRenderer.GetPropertyBlock(puffBlock);
            puffBlock.SetTexture(MainTexId, tex);
            smokeRenderer.SetPropertyBlock(puffBlock);
        }

        // (Half floats, not bytes: under bright lamps one step of a byte's alpha is five steps of a night sky, and every puff's
        // outermost one drew its outline up there - 2026-12-26, a burnout under the drag strip's floodlights.)
        static Texture2D MakeFine()
        {
            const int S = 128;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float d = 2f * Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                    float n = 0.5f * Mathf.PerlinNoise(u * 4f + 3.1f, v * 4f + 7.7f) + 0.3f * Mathf.PerlinNoise(u * 9f + 41.3f, v * 9f + 12.9f) +
                              0.2f * Mathf.PerlinNoise(u * 19f + 5.5f, v * 19f + 67.1f);
                    float r = Mathf.Clamp01((1f - d - 0.36f * (n - 0.5f)) / 0.95f);
                    float a = r * r * (3f - 2f * r) * Mathf.Clamp01(0.4f + 1.25f * (n - 0.2f)) * Mathf.Clamp01((0.98f - d) / 0.12f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            var t = new Texture2D(S, S, TextureFormat.RGBAHalf, true) { name = "BurnoutSmoke", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels(px);
            t.Apply(true, true);
            return t;
        }

        void Integrate(float dt)
        {
            float k = 1f - Mathf.Exp(-Drag * dt);
            for (int i = 0; i < capacity; i++)
            {
                if (pool[i].life <= 0f) continue;
                pool[i].age += dt;
                if (pool[i].age >= pool[i].life) { pool[i].life = 0f; continue; }
                // Bleed off the inherited velocity, but never the rise: a cloud
                // that stops climbing sits on the road like a puddle.
                pool[i].vel -= pool[i].vel * k;
                if (pool[i].stand) pool[i].vel += pool[i].up * ((0.2f + 1.9f * pool[i].age / pool[i].life) * dt);   // hot, slowed by the air: it lifts late
                else pool[i].vel.y += Rise * 0.35f * dt;
                pool[i].pos += pool[i].vel * dt;
            }
        }

        void BuildMesh()
        {
            var cam = View;
            Vector3 right = cam != null ? cam.transform.right : Vector3.right;
            Vector3 up = cam != null ? cam.transform.up : Vector3.up;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero, ahead = cam != null ? cam.transform.forward : Vector3.forward;

            bool any = false;
            Vector3 lo = Vector3.zero, hi = Vector3.zero;

            for (int i = 0; i < capacity; i++)
            {
                int v = i * 4;
                if (pool[i].life <= 0f)
                {
                    // Collapsed to a point AND cleared to zero alpha. Either
                    // alone leaves a dead particle drawing something: a
                    // zero-size quad still rasterises a pixel or two on a
                    // 240-line buffer.
                    verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;
                    colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = default;
                    continue;
                }

                float u = pool[i].age / pool[i].life;
                float size = Mathf.Lerp(SizeStart, SizeEnd, u) * pool[i].scale * Mathf.Sqrt(density);
                // In fast, out slow: a puff is at its densest the moment it
                // leaves the tyre and thins as it expands.
                float a = u < FadeIn ? u / FadeIn : 1f - (u - FadeIn) / (1f - FadeIn);
                a = Mathf.Clamp01(a) * Alpha;

                // Spin, so a dozen copies of one texture do not read as a dozen
                // copies of one texture.
                float rad = pool[i].spin * Mathf.Deg2Rad + u * 0.7f;
                float cs = Mathf.Cos(rad) * size * 0.5f, sn = Mathf.Sin(rad) * size * 0.5f;
                Vector3 rx = right * cs + up * sn;
                Vector3 ry = up * cs - right * sn;

                Vector3 c0 = pool[i].pos;
                var col = pool[i].tint;
                if (pool[i].stand)
                {
                    float wide = Mathf.Lerp(StandStart, StandEnd, Mathf.Pow(u, 0.8f)) * pool[i].scale * Mathf.Sqrt(density), tall = Mathf.Lerp(StandFlat, StandTall, u);
                    rx *= wide / size; ry *= wide / size;
                    rx -= up * (Vector3.Dot(rx, up) * (1f - tall)); ry -= up * (Vector3.Dot(ry, up) * (1f - tall));
                    float over = Vector3.Dot(c0, pool[i].up) - pool[i].floor, least = 0.49f * wide * tall;
                    if (over < least) { c0 += pool[i].up * (least - over); over = least; }
                    a *= StandAlpha / Alpha;
                    if (cam != null) a *= Mathf.Clamp01((Vector3.Dot(c0 - eye, ahead) - StandNear) / StandNearFade);
                    float shade = Mathf.Lerp(0.82f, 1f, over / 1.2f);   // darker down by the road
                    col.r = (byte)(col.r * shade); col.g = (byte)(col.g * shade); col.b = (byte)(col.b * shade);
                }
                verts[v] = c0 - rx - ry;
                verts[v + 1] = c0 - rx + ry;
                verts[v + 2] = c0 + rx + ry;
                verts[v + 3] = c0 + rx - ry;

                col.a = (byte)(a * 255f);
                colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = col;

                if (!any) { any = true; lo = hi = c0; }
                lo = Vector3.Min(lo, c0); hi = Vector3.Max(hi, c0);
            }

            // An idle car uploads NOTHING. Most of a race is spent not sliding,
            // and pushing a vertex buffer full of collapsed quads every frame
            // for every car on the grid is a few megabytes a second of bus
            // traffic to draw nothing at all. The frame the last puff dies
            // still uploads, which is what clears it.
            if (!any && !hadAny) return;
            hadAny = any;
            if (!any) FinePuffs(false);

            mesh.vertices = verts;
            mesh.colors32 = colors;
            // Bounds over the LIVE puffs only. The pool's dead slots sit at the
            // world origin, so a recalculated box would stretch from there to
            // the car — eight kilometres of it on Charlotte.
            mesh.bounds = any
                ? new Bounds((lo + hi) * 0.5f, hi - lo + Vector3.one * (fineOn ? 1.5f * StandEnd : SizeEnd))
                : new Bounds(transform.position, Vector3.one);
        }

        /// <summary>
        /// The camera the billboards face. Resolved lazily and re-resolved when
        /// it goes null: a race restart destroys the camera this component was
        /// holding, and a cached dead reference is a whole race of smoke facing
        /// a direction nobody is looking from.
        /// </summary>
        Camera View
        {
            get
            {
                if (view == null) view = Camera.main;
                return view;
            }
        }
    }
}

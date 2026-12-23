using System;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE WATER A CAR THROWS (water3-1222). WaterBodies gave every lake, river, creek and sea its drag and its lift; what a
    /// driver saw was a car that stopped without a drop in the air. Now, while a car is in water:
    ///   * each wheel in it throws a sheet to both sides, by its speed through the water and how deep it stands;
    ///   * once the water is over the sills the nose pushes a bow wave;
    ///   * the moment the body goes in, a burst along the nose and both flanks, by the speed it hits with.
    /// WHITE WATER (water4-1223): thick water full of air, lit by the sun and the sky like a cloud (PSX/Rain, _Over 2), made
    /// of clumps of droplets, dense at the wheels, thrown OUTWARD and falling back within half a second. It was the tyre
    /// mist's material (0.45 of the light: grey) on a 16-texel square (visible squares) in puffs up to 2.5 m that climbed
    /// over the roof as fog, each cut off dead straight where its card met the water.
    /// Every droplet and every clump lives until it would fall back on the surface.
    ///
    /// Put on a car by <see cref="WaterBodies.Apply"/> the first time it is wet, so a dry race has none of it. Part of LAB
    /// "waterphys"; PSX_WATER_SPLASH=0 leaves the forces without the water in the air.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaterSplash : MonoBehaviour
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_WATER_SPLASH") != "0";

        const int DropCap = 700, PuffCap = 560;
        const float FromMps = 1.6f, FullMps = 20f;   // the speed through the water where it starts to throw, and where it throws all it can
        const float ReachM = 160f;                   // farther from the camera than this nobody sees it
        const float WheelDrops = 95f, WheelPuffs = 185f, BowDrops = 220f, BowPuffs = 290f;   // cards a second, at full (a card of drops holds sixty)
        const float SoftM = 0.24f;                   // the cards fade in over this height above the water
        static readonly Color DropColour = new Color(1f, 1f, 1f, 0.80f);
        static readonly Color PuffColour = new Color(1f, 1f, 1f, 1f);

        CarController car; Rigidbody body; BoxCollider box;
        ParticleSystem drops, puffs;
        ParticleSystemRenderer dropR, puffR;
        float owedD, owedP, driven; bool wasIn, ready, failed;
        /// <summary>For the checks: bursts thrown, droplets thrown.</summary>
        public int Bursts { get; private set; }
        public int Thrown { get; private set; }

        /// <summary>This car is in water: make sure it has its splash.</summary>
        internal static void EnsureOn(CarController c)
        {
            if (!On || !Application.isPlaying || c.TryGetComponent<WaterSplash>(out _)) return;
            Prepare();
            var s = c.gameObject.AddComponent<WaterSplash>();
            s.car = c;
        }

        void OnDestroy()
        {
            if (drops != null) Destroy(drops.gameObject);
            if (puffs != null) Destroy(puffs.gameObject);
        }

        void LateUpdate() => Step(Time.deltaTime);

        /// <summary>One frame of it. (Apart from Unity's own call, so the art bench can step it without a race.)</summary>
        internal void Step(float dt)
        {
            if (car == null || !On || !WaterBodies.PhysicsOn) return;
            if (body == null) { body = car.Body; box = car.GetComponent<BoxCollider>(); if (body == null) return; }
            var r = WaterBodies.LastFor(car);
            // (a replay or a parked game leaves the last reading standing: only a fresh one counts)
            bool wet = r.wheelDepth > 0.02f && Time.fixedTime - r.at < 0.12f;
            if (!wet || dt <= 0f) { if (!wet) wasIn = false; return; }
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - car.transform.position).sqrMagnitude > ReachM * ReachM) return;
            Vector3 v = body.linearVelocity, rel = v - new Vector3(r.flow.x, 0f, r.flow.y);
            float vy = rel.y; rel.y = 0f;
            float sp = rel.magnitude;
            Vector3 dir = sp > 0.3f ? rel / sp : car.transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float hard = Mathf.InverseLerp(FromMps, FullMps, sp);
            bool roofOut = r.bodyDepth < 1.45f;
            bool isIn = r.bodyDepth > 0.10f;
            if (isIn && !wasIn && roofOut)
            {
                float hit = Mathf.Clamp01((sp + 1.5f * Mathf.Max(0f, -vy) - 3f) / 22f);
                if (hit > 0f) Burst(dir, side, r, v, hit);
            }
            wasIn = isIn;
            if (hard <= 0f || !roofOut || !Build()) return;
            driven += sp * dt;
            Clip(WaterBodies.SurfaceAt(car.transform.position, out float at0) ? at0 : car.transform.position.y);
            // the tyres: a sheet to the outside of each, low and flat, a little of it to the inside
            for (int i = 0; i < 4; i++)
            {
                var hub = car.wheelHubs != null && i < car.wheelHubs.Length ? car.wheelHubs[i] : null;
                if (hub == null) continue;
                Vector3 at = hub.position;
                if (!WaterBodies.SurfaceAt(at, out float wy)) continue;
                float rad = car.WheelRadiusOf(i), wetM = wy - (at.y - rad);
                if (wetM < 0.02f || wetM > 3f * rad) continue;
                float amount = hard * Mathf.Clamp01(wetM / 0.22f) * (i < 2 ? 1f : 0.55f);
                float n = WheelDrops * amount * dt + owedD; int k = (int)n; owedD = n - k;
                float outward = Vector3.Dot(at - car.transform.position, side) < 0f ? -1f : 1f;
                Vector3 foot = new Vector3(at.x, wy, at.z);
                // the sheet comes in gusts a metre or two long, not as an even fan of single puffs
                float gust = 0.55f + 0.6f * Mathf.PerlinNoise(driven * 0.8f, i * 7.3f + 0.4f);
                for (; k > 0; k--)
                {
                    float s = UnityEngine.Random.value < 0.18f ? -outward : outward, throwT = UnityEngine.Random.value;
                    Drop(foot + Trail(v, dt) + dir * UnityEngine.Random.Range(-0.05f, 0.3f) + side * (s * UnityEngine.Random.Range(0.10f, 0.22f)),
                         v * UnityEngine.Random.Range(0.2f, 0.4f) + side * (s * gust * Mathf.Lerp(1.4f, 2.6f + 4.6f * hard, throwT)) + Vector3.up * (gust * Mathf.Lerp(1f, 1.8f + 3.0f * hard, UnityEngine.Random.value)), 1f);
                }
                n = WheelPuffs * amount * dt + owedP; k = (int)n; owedP = n - k;
                for (; k > 0; k--)
                {
                    float s = UnityEngine.Random.value < 0.10f ? -outward : outward, throwT = UnityEngine.Random.value;
                    // (from just outside the tyre: started under the arch it was hidden until the car had gone by)
                    Puff(foot + Trail(v, dt) + side * (s * UnityEngine.Random.Range(0.24f, 0.38f)) + dir * UnityEngine.Random.Range(-0.15f, 0.25f),
                         v * UnityEngine.Random.Range(0.25f, 0.6f) + side * (s * gust * Mathf.Lerp(0.6f, 2.0f + 3.6f * hard, throwT)) + Vector3.up * (gust * Mathf.Lerp(0.6f, 1.4f + 2.3f * hard, UnityEngine.Random.value * (0.45f + 0.55f * throwT))), 0.75f + 0.35f * hard);
                }
            }
            // the bow wave
            if (r.bodyDepth > 0.08f && WaterBodies.SurfaceAt(car.transform.position, out float wb))
            {
                float amount = hard * Mathf.Clamp01(r.bodyDepth / 0.35f);
                float ahead = Reach(dir, true), wide = Reach(side, false);
                float n = BowDrops * amount * dt + owedD; int k = (int)n; owedD = n - k;
                for (; k > 0; k--)
                {
                    float x = UnityEngine.Random.Range(-1f, 1f);
                    x = Mathf.Sign(x) * Mathf.Sqrt(Mathf.Abs(x));   // (most of it off the corners)
                    Drop(new Vector3(car.transform.position.x, wb, car.transform.position.z) + dir * (ahead + UnityEngine.Random.Range(0f, 0.2f)) + side * (x * wide),
                         v * UnityEngine.Random.Range(0.7f, 1f) + dir * UnityEngine.Random.Range(0f, 1.5f) + side * (x * UnityEngine.Random.Range(1.2f, 5f)) + Vector3.up * UnityEngine.Random.Range(0.8f, 1.5f + 2.6f * hard), 1.15f);
                }
                n = BowPuffs * amount * dt + owedP; k = (int)n; owedP = n - k;
                for (; k > 0; k--)
                {
                    float x = UnityEngine.Random.Range(-1f, 1f);
                    x = Mathf.Sign(x) * Mathf.Sqrt(Mathf.Abs(x));
                    Puff(new Vector3(car.transform.position.x, wb, car.transform.position.z) + dir * (ahead + 0.12f) + side * (x * wide),
                         v * UnityEngine.Random.Range(0.75f, 1f) + side * (x * UnityEngine.Random.Range(1.2f, 3.6f)) + Vector3.up * UnityEngine.Random.Range(0.3f, 0.9f + 1.1f * hard), 1.05f);
                }
            }
        }

        /// <summary>How far the shell reaches from its middle along a level heading (m).</summary>
        float Reach(Vector3 along, bool nose)
        {
            Vector3 e = box != null ? box.size * 0.5f : new Vector3(0.87f, 0.6f, 2.1f);
            var t = car.transform;
            float x = Mathf.Abs(Vector3.Dot(along, t.right)) * e.x, z = Mathf.Abs(Vector3.Dot(along, t.forward)) * e.z;
            return Mathf.Max(x, z) * (nose ? 0.98f : 1f);
        }

        void Burst(Vector3 dir, Vector3 side, WaterBodies.Reading r, Vector3 v, float hit)
        {
            if (!Build() || !WaterBodies.SurfaceAt(car.transform.position, out float wy)) return;
            Clip(wy);
            Bursts++;
            float ahead = Reach(dir, true), wide = Reach(side, false);
            Vector3 c = new Vector3(car.transform.position.x, wy, car.transform.position.z);
            int n = 40 + (int)(170f * hit);   // (the first picture, 60 km/h into Lake Lure: a few faint streaks where a wall of water belongs)
            for (int k = 0; k < n; k++)
            {
                // two in three off the nose, the rest off the flanks
                bool nose = k % 3 != 0;
                float s = UnityEngine.Random.value < 0.5f ? -1f : 1f, x = UnityEngine.Random.Range(-1f, 1f);
                Vector3 at = nose ? c + dir * (ahead + 0.1f) + side * (x * wide) : c + side * (s * (wide + 0.05f)) + dir * (UnityEngine.Random.Range(-0.7f, 1f) * ahead);
                Vector3 vel = v * (nose ? UnityEngine.Random.Range(0.6f, 1f) : UnityEngine.Random.Range(0.25f, 0.6f))
                              + (nose ? dir * UnityEngine.Random.Range(0f, 3f) + side * (x * 4f) : side * (s * UnityEngine.Random.Range(1.5f, 3f + 4f * hit)))
                              + Vector3.up * UnityEngine.Random.Range(1.2f, 2.6f + 5.2f * hit);
                vel.y = Mathf.Max(vel.y, 1f);
                Drop(at, vel, 1.35f);
            }
            n = 70 + (int)(260f * hit);
            for (int k = 0; k < n; k++)
            {
                float x = UnityEngine.Random.Range(-1f, 1f);
                bool nose = k % 3 != 0;
                Vector3 at = nose ? c + dir * ahead + side * (x * wide) : c + side * (Mathf.Sign(x) * wide) + dir * (UnityEngine.Random.Range(-0.7f, 1f) * ahead);
                // off the nose it goes ahead of the car and to its sides, never back over the bonnet; off the flanks, outward
                Vector3 vel = v * (nose ? UnityEngine.Random.Range(0.8f, 1.05f) : 0.35f); vel.y = UnityEngine.Random.Range(0.6f, 1.5f + 3.4f * hit);
                Puff(at + side * (nose ? 0f : Mathf.Sign(x) * 0.15f), vel + side * ((nose ? x : Mathf.Sign(x) * UnityEngine.Random.Range(0.5f, 1f)) * (2.5f + 3.5f * hit)), 1.1f + 0.4f * hit);
            }
        }

        /// <summary>Somewhere along what the car drove since the last frame, so a slow frame leaves no gaps.</summary>
        static Vector3 Trail(Vector3 v, float dt) => new Vector3(v.x, 0f, v.z) * (-Mathf.Min(dt, 0.05f) * UnityEngine.Random.value);

        void Drop(Vector3 at, Vector3 vel, float size)
        {
            var e = new ParticleSystem.EmitParams
            {
                position = at, velocity = vel,
                startLifetime = Mathf.Clamp(2f * Mathf.Max(0.5f, vel.y) / 9.81f * UnityEngine.Random.Range(0.8f, 1.05f), 0.15f, 1.5f),
                startSize = UnityEngine.Random.Range(0.35f, 0.75f) * size, rotation = UnityEngine.Random.Range(0f, 360f),
                startColor = DropColour,
            };
            drops.Emit(e, 1); Thrown++;
        }

        void Puff(Vector3 at, Vector3 vel, float size)
        {
            var e = new ParticleSystem.EmitParams
            {
                position = at, velocity = vel,
                startLifetime = Mathf.Clamp(2f * Mathf.Max(0.4f, vel.y) / (9.81f * PuffGravity) * UnityEngine.Random.Range(1.05f, 1.45f), 0.28f, 1.1f),
                startSize = UnityEngine.Random.Range(0.60f, 1.15f) * size, startColor = PuffColour, rotation = UnityEngine.Random.Range(0f, 360f),
            };
            puffs.Emit(e, 1);
        }

        /// <summary>None of it is drawn inside the car that throws it, and all of it melts into the water it came from.</summary>
        void Clip(float surface)
        {
            OwnCarClip.Write(dropR, car.transform, box);
            OwnCarClip.Write(puffR, car.transform, box);
            if (block == null) block = new MaterialPropertyBlock();
            dropR.GetPropertyBlock(block); block.SetVector(SplashYId, new Vector4(surface, 0.05f, 1f, 0f)); dropR.SetPropertyBlock(block);
            puffR.GetPropertyBlock(block); block.SetVector(SplashYId, new Vector4(surface, SoftM, 1f, 0f)); puffR.SetPropertyBlock(block);
        }
        static MaterialPropertyBlock block;
        static readonly int SplashYId = Shader.PropertyToID("_SplashY");

        bool Build()
        {
            if (ready) return drops != null && puffs != null;
            if (failed) return false;
            if (!Materials()) { failed = true; return false; }
            drops = Make("Water drops", DropCap, 1f, dropMat, out dropR);
            puffs = Make("Water spray", PuffCap, PuffGravity, clumpMat, out puffR);
            Sheet4(drops);
            var size = puffs.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f, 1.5f, 1.5f), new Keyframe(1f, 1f, 0.2f, 0.2f)));
            // four different clumps on the one picture, each puff its own, turning a little as it flies
            Sheet4(puffs);
            var spin = puffs.rotationOverLifetime; spin.enabled = true; spin.z = new ParticleSystem.MinMaxCurve(-1.1f, 1.1f);
            var slow = puffs.limitVelocityOverLifetime; slow.enabled = true; slow.limit = 200f; slow.drag = 0.9f; slow.multiplyDragByParticleSize = false; slow.multiplyDragByParticleVelocity = false;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.84f, 0.5f), new GradientAlphaKey(0f, 1f) });
            var col = puffs.colorOverLifetime; col.enabled = true; col.color = new ParticleSystem.MinMaxGradient(g);
            drops.Play(); puffs.Play();
            return ready = true;
        }

        // ---- the pictures: made, not loaded (their making starts on a worker thread when the first water is there)
        const float PuffGravity = 1.05f;
        const int Tile = 256, Sheet = Tile * 2, DropTile = 128;

        /// <summary>Four pictures on one: each particle takes one of them and keeps it.</summary>
        static void Sheet4(ParticleSystem p)
        {
            var sheet = p.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f); sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        }
        static Material clumpMat, dropMat;
        static System.Threading.Tasks.Task<Color32[][][]> making;

        /// <summary>Water is near: have the picture ready before the first wheel is in it.</summary>
        public static void Prepare()
        {
            if (!On || making != null || clumpMat != null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            making = System.Threading.Tasks.Task.FromResult(new[] { Mips(Clumps(), Sheet), Mips(Droplets(), DropTile * 2) });
#else
            making = System.Threading.Tasks.Task.Run(() => new[] { Mips(Clumps(), Sheet), Mips(Droplets(), DropTile * 2) });
#endif
        }

        static bool Materials()
        {
            if (clumpMat != null && dropMat != null) return true;
            var shader = Shader.Find("PSX/Rain"); if (shader == null) return false;
            Prepare();
            var made = making.Result; making = null;
            clumpMat = White(shader, made[0], Sheet, "Water clumps"); dropMat = White(shader, made[1], DropTile * 2, "Water drops");
            dropMat.SetFloat("_NearM", 1.6f); dropMat.SetFloat("_NearRamp", 3f);   // (a droplet close to the lens is a blur, not a pearl)
            return true;
        }

        /// <summary>The smaller copies too, off the main thread: the first splash then only hands them to the card. Weighed by
        /// cover, so a droplet keeps its light as it shrinks.</summary>
        static Color32[][] Mips(Color32[] top, int size)
        {
            var all = new System.Collections.Generic.List<Color32[]> { top };
            for (int n = size / 2; n >= 1; n /= 2)
            {
                var big = all[all.Count - 1]; var o = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int k = 0; k < 4; k++) { var c = big[(y * 2 + k / 2) * n * 2 + x * 2 + k % 2]; int w = c.a + 1; r += c.r * w; g += c.g * w; b += c.b * w; a += w; }
                    o[y * n + x] = new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)((a - 4) / 4));
                }
                all.Add(o);
            }
            return all.ToArray();
        }

        static Material White(Shader shader, Color32[][] mips, int size, string what)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, mips.Length, true) { name = what + " (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            for (int k = 0; k < mips.Length; k++) t.SetPixels32(mips[k], k);
            t.Apply(false, true);
            var m = new Material(shader) { name = what + " (runtime)", hideFlags = HideFlags.HideAndDontSave, mainTexture = t };
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_Over", 2f);
            return m;
        }

        static float Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f; } }
        static float Value(float x, float y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float f = x - i, g = y - j; f = f * f * (3f - 2f * f); g = g * g * (3f - 2f * g);
            float a = Hash(i, j), b = Hash(i + 1, j), c = Hash(i, j + 1), d = Hash(i + 1, j + 1);
            return a + (b - a) * f + (c - a) * g + (a - b - c + d) * f * g;
        }
        static float Fbm(float x, float y) => Value(x, y) * 0.5f + Value(x * 2.1f + 5.2f, y * 2.1f + 1.3f) * 0.27f + Value(x * 4.3f + 9.1f, y * 4.3f + 7.7f) * 0.15f + Value(x * 8.9f + 2.4f, y * 8.9f + 3.8f) * 0.08f + (Value(x * 18f + 6.6f, y * 18f + 1.9f) - 0.5f) * 0.05f;

        /// <summary>Four handfuls of single droplets, 128 texels each: many small, a few larger, each lit as a ball.</summary>
        static Color32[] Droplets()
        {
            const int N = DropTile * 2; var o = new Color32[N * N]; for (int k = 0; k < o.Length; k++) o[k] = new Color32(127, 127, 40, 0);
            var rnd = new System.Random(77);
            for (int t = 0; t < 4; t++) for (int k = 0; k < 64; k++)
            {
                double turn = rnd.NextDouble() * Math.PI * 2.0; float r = 0.92f * (float)Math.Pow(rnd.NextDouble(), 0.8), size = 0.6f + 1.2f * (float)Math.Pow(rnd.NextDouble(), 4.0);   // texels
                float cx = ((float)Math.Cos(turn) * r + 1f) * 0.5f * DropTile, cy = ((float)Math.Sin(turn) * r + 1f) * 0.5f * DropTile;
                for (int y = Math.Max(1, (int)(cy - size - 1f)); y <= Math.Min(DropTile - 2, (int)(cy + size + 1f)); y++) for (int x = Math.Max(1, (int)(cx - size - 1f)); x <= Math.Min(DropTile - 2, (int)(cx + size + 1f)); x++)
                {
                    float u = (x + 0.5f - cx) / size, w = (y + 0.5f - cy) / size, a = Clamp01((1f - (float)Math.Sqrt(u * u + w * w)) * size + 0.5f);
                    int at = (t / 2 * DropTile + y) * N + t % 2 * DropTile + x; if ((byte)(255f * a) <= o[at].a) continue;
                    o[at] = new Color32((byte)(127.5f + 100f * Math.Max(-1f, Math.Min(1f, u))), (byte)(127.5f + 100f * Math.Max(-1f, Math.Min(1f, w))), 40, (byte)(255f * a));
                }
            }
            return o;
        }

        /// <summary>Four clumps of white water, 256 texels each: a torn heap in the middle, single droplets round it. Red, green:
        /// which way its surface leans; blue: how thick; alpha: cover.</summary>
        static Color32[] Clumps()
        {
            var outp = new Color32[Sheet * Sheet]; var h = new float[Tile * Tile]; var a = new float[Tile * Tile];
            var rnd = new System.Random(1223);
            for (int t = 0; t < 4; t++)
            {
                float ox = 17f * t + 3f, oy = 41f * t + 8f;
                for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++)
                {
                    float u = (x + 0.5f) / Tile * 2f - 1f, w = (y + 0.5f) / Tile * 2f - 1f, r = (float)Math.Sqrt(u * u + w * w);
                    r *= 0.74f + 0.62f * Value(u * 2.3f + ox + 9f, w * 2.3f + oy + 3f);   // (torn before it reaches the card's own circle)
                    float bend = Value(u * 1.7f + ox, w * 1.7f + oy) - 0.5f, n = Fbm(u * 2.6f + ox + bend, w * 2.6f + oy - bend);
                    float thick = Clamp01((1f - r * r * 1.55f) * 0.72f + (n - 0.5f) * 2.1f), rim = 1f - Clamp01(((float)Math.Sqrt(u * u + w * w) - 0.70f) / 0.26f);
                    h[y * Tile + x] = thick * rim; a[y * Tile + x] = Clamp01((thick - 0.08f) / 0.52f) * rim * rim * (3f - 2f * rim);
                }
                for (int k = 0; k < 260; k++)
                {   // droplets that have left the heap
                    double turn = rnd.NextDouble() * Math.PI * 2.0; float r = 0.35f + 0.55f * (float)Math.Sqrt(rnd.NextDouble()), size = 0.006f + 0.020f * (float)Math.Pow(rnd.NextDouble(), 3.0);
                    float cx = (float)Math.Cos(turn) * r, cy = (float)Math.Sin(turn) * r; int R = (int)Math.Ceiling(size * Tile * 0.5f) + 1, px = (int)((cx + 1f) * 0.5f * Tile), py = (int)((cy + 1f) * 0.5f * Tile);
                    for (int y = Math.Max(1, py - R); y <= Math.Min(Tile - 2, py + R); y++) for (int x = Math.Max(1, px - R); x <= Math.Min(Tile - 2, px + R); x++)
                    {
                        float u = (x + 0.5f) / Tile * 2f - 1f - cx, w = (y + 0.5f) / Tile * 2f - 1f - cy, d = Clamp01((size - (float)Math.Sqrt(u * u + w * w)) * Tile * 0.5f + 0.5f);
                        a[y * Tile + x] = Math.Max(a[y * Tile + x], d * 0.9f); h[y * Tile + x] = Math.Max(h[y * Tile + x], d * 0.35f);
                    }
                }
                int bx = t % 2 * Tile, by = t / 2 * Tile;
                for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++)
                {
                    float H(int i, int j) => h[Math.Min(Tile - 1, Math.Max(0, j)) * Tile + Math.Min(Tile - 1, Math.Max(0, i))];
                    float u = (x + 0.5f) / Tile * 2f - 1f, w = (y + 0.5f) / Tile * 2f - 1f;
                    float nx = -(H(x + 2, y) - H(x - 2, y)) * 4f + u * 0.75f, ny = -(H(x, y + 2) - H(x, y - 2)) * 4f + w * 0.75f, len = (float)Math.Sqrt(nx * nx + ny * ny + 0.55f);
                    outp[(by + y) * Sheet + bx + x] = new Color32((byte)(127.5f + 127f * nx / len), (byte)(127.5f + 127f * ny / len), (byte)(255f * h[y * Tile + x]), (byte)(255f * a[y * Tile + x]));
                }
            }
            return outp;
        }
        static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        ParticleSystem Make(string what, int cap, float gravity, Material mat, out ParticleSystemRenderer r)
        {
            var go = new GameObject(car.name + " " + what) { layer = CarReflections.NoReflectLayer };
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.scalingMode = ParticleSystemScalingMode.Local;
            main.loop = true; main.playOnAwake = false; main.maxParticles = cap; main.startSpeed = 0f; main.gravityModifier = gravity;
            var em = p.emission; em.enabled = false;
            var sh = p.shape; sh.enabled = false;
            r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.Distance;
            return p;
        }
    }
}

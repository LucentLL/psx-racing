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
    /// Drawn with the tyre spray's own material (PSX/Rain drawn over the scene), so it takes the light round it: white at
    /// noon, grey in the evening, red behind a tail lamp. Every droplet lives until it would fall back on the surface.
    ///
    /// Put on a car by <see cref="WaterBodies.Apply"/> the first time it is wet, so a dry race has none of it. Part of LAB
    /// "waterphys"; PSX_WATER_SPLASH=0 leaves the forces without the water in the air.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaterSplash : MonoBehaviour
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_WATER_SPLASH") != "0";

        const int DropCap = 1200, PuffCap = 220;
        const float FromMps = 1.6f, FullMps = 20f;   // the speed through the water where it starts to throw, and where it throws all it can
        const float ReachM = 160f;                   // farther from the camera than this nobody sees it
        const float WheelDrops = 190f, WheelPuffs = 16f, BowDrops = 560f, BowPuffs = 60f;   // a second, at full
        static readonly Color DropColour = new Color(0.92f, 0.95f, 0.97f, 0.95f);
        static readonly Color PuffColour = new Color(0.88f, 0.92f, 0.95f, 0.60f);

        CarController car; Rigidbody body; BoxCollider box;
        ParticleSystem drops, puffs;
        ParticleSystemRenderer dropR, puffR;
        float owedD, owedP; bool wasIn, ready, failed;
        /// <summary>For the checks: bursts thrown, droplets thrown.</summary>
        public int Bursts { get; private set; }
        public int Thrown { get; private set; }

        /// <summary>This car is in water: make sure it has its splash.</summary>
        internal static void EnsureOn(CarController c)
        {
            if (!On || !Application.isPlaying || c.TryGetComponent<WaterSplash>(out _)) return;
            var s = c.gameObject.AddComponent<WaterSplash>();
            s.car = c;
        }

        void OnDestroy()
        {
            if (drops != null) Destroy(drops.gameObject);
            if (puffs != null) Destroy(puffs.gameObject);
        }

        void LateUpdate()
        {
            if (car == null || !On || !WaterBodies.PhysicsOn) return;
            if (body == null) { body = car.Body; box = car.GetComponent<BoxCollider>(); if (body == null) return; }
            float dt = Time.deltaTime;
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
            Clip();
            // the tyres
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
                for (; k > 0; k--)
                {
                    float s = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                    Drop(new Vector3(at.x, wy, at.z) + dir * UnityEngine.Random.Range(-0.05f, 0.3f) + side * (s * UnityEngine.Random.Range(0.08f, 0.2f)),
                         v * 0.35f + side * (s * UnityEngine.Random.Range(1f, 2.2f + 3.2f * hard)) + Vector3.up * UnityEngine.Random.Range(0.8f, 1.8f + 2.8f * hard), 1f);
                }
                n = WheelPuffs * amount * dt + owedP; k = (int)n; owedP = n - k;
                for (; k > 0; k--)
                    Puff(new Vector3(at.x, wy + 0.06f, at.z) - dir * 0.15f, v * 0.25f + Vector3.up * UnityEngine.Random.Range(0.3f, 0.9f + hard) + side * UnityEngine.Random.Range(-0.9f, 0.9f), 0.8f);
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
                    Drop(new Vector3(car.transform.position.x, wb, car.transform.position.z) + dir * (ahead + UnityEngine.Random.Range(-0.15f, 0.15f)) + side * (x * wide),
                         v * 0.55f + dir * UnityEngine.Random.Range(0f, 1.5f) + side * (x * UnityEngine.Random.Range(1f, 4.5f)) + Vector3.up * UnityEngine.Random.Range(0.8f, 1.6f + 3.6f * hard), 1.15f);
                }
                n = BowPuffs * amount * dt + owedP; k = (int)n; owedP = n - k;
                for (; k > 0; k--)
                {
                    float x = UnityEngine.Random.Range(-1f, 1f);
                    Puff(new Vector3(car.transform.position.x, wb + 0.08f, car.transform.position.z) + dir * ahead + side * (x * wide),
                         v * 0.45f + side * (x * 2f) + Vector3.up * UnityEngine.Random.Range(0.4f, 1.2f + 1.5f * hard), 1.1f);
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
            Clip();
            Bursts++;
            float ahead = Reach(dir, true), wide = Reach(side, false);
            Vector3 c = new Vector3(car.transform.position.x, wy, car.transform.position.z);
            int n = 90 + (int)(420f * hit);   // (the first picture, 60 km/h into Lake Lure: a few faint streaks where a wall of water belongs)
            for (int k = 0; k < n; k++)
            {
                // two in three off the nose, the rest off the flanks
                bool nose = k % 3 != 0;
                float s = UnityEngine.Random.value < 0.5f ? -1f : 1f, x = UnityEngine.Random.Range(-1f, 1f);
                Vector3 at = nose ? c + dir * (ahead + 0.1f) + side * (x * wide) : c + side * (s * (wide + 0.05f)) + dir * (UnityEngine.Random.Range(-0.7f, 1f) * ahead);
                Vector3 vel = v * UnityEngine.Random.Range(0.25f, 0.6f)
                              + (nose ? dir * UnityEngine.Random.Range(0f, 3f) + side * (x * 4f) : side * (s * UnityEngine.Random.Range(1.5f, 3f + 4f * hit)))
                              + Vector3.up * UnityEngine.Random.Range(1.2f, 2.6f + 5.2f * hit);
                vel.y = Mathf.Max(vel.y, 1f);
                Drop(at, vel, 1.35f);
            }
            n = 24 + (int)(90f * hit);
            for (int k = 0; k < n; k++)
            {
                float x = UnityEngine.Random.Range(-1f, 1f);
                bool nose = k % 3 != 0;
                Vector3 at = nose ? c + dir * ahead + side * (x * wide) : c + side * (Mathf.Sign(x) * wide) + dir * (UnityEngine.Random.Range(-0.7f, 1f) * ahead);
                Vector3 vel = v * 0.3f; vel.y = UnityEngine.Random.Range(0.8f, 1.6f + 3f * hit);
                Puff(at + Vector3.up * 0.1f, vel + side * (x * (2.5f + 3f * hit)) + Vector3.up * (1.6f * hit), 1.7f);
            }
        }

        void Drop(Vector3 at, Vector3 vel, float size)
        {
            var e = new ParticleSystem.EmitParams
            {
                position = at, velocity = vel,
                startLifetime = Mathf.Clamp(2f * Mathf.Max(0.5f, vel.y) / 9.81f * UnityEngine.Random.Range(0.8f, 1.05f), 0.15f, 1.5f),
                startSize = UnityEngine.Random.Range(0.04f, 0.12f) * size,
                startColor = DropColour,
            };
            drops.Emit(e, 1); Thrown++;
        }

        void Puff(Vector3 at, Vector3 vel, float size)
        {
            var e = new ParticleSystem.EmitParams
            {
                position = at, velocity = vel, startLifetime = UnityEngine.Random.Range(0.55f, 1.05f),
                startSize = UnityEngine.Random.Range(0.9f, 1.5f) * size, startColor = PuffColour, rotation = UnityEngine.Random.Range(0f, 360f),
            };
            puffs.Emit(e, 1);
        }

        /// <summary>None of it is drawn inside the car that throws it.</summary>
        void Clip()
        {
            OwnCarClip.Write(dropR, car.transform, box);
            OwnCarClip.Write(puffR, car.transform, box);
        }

        bool Build()
        {
            if (ready) return drops != null && puffs != null;
            if (failed) return false;
            var mat = TireSpray.SprayMaterial2();
            if (mat == null) { failed = true; return false; }
            drops = Make("Water drops", DropCap, 1f, mat, out dropR);
            puffs = Make("Water spray", PuffCap, 0.55f, mat, out puffR);
            dropR.renderMode = ParticleSystemRenderMode.Stretch; dropR.velocityScale = 0.022f; dropR.lengthScale = 1.0f;
            var size = puffs.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f, 2.4f, 2.4f), new Keyframe(1f, 1f, 0.2f, 0.2f)));
            TireSpray.Spray2Look(puffs);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.10f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
            var col = puffs.colorOverLifetime; col.enabled = true; col.color = new ParticleSystem.MinMaxGradient(g);
            drops.Play(); puffs.Play();
            return ready = true;
        }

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

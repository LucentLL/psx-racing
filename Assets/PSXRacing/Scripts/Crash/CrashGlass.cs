using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// DAMAGE-1224 (LAB "crashbody"): the moment a side or rear window goes. Tempered glass falls apart into small cubes all
    /// at once, so the pane is there and then it is a burst of cubes and a sound; DamageGlass draws the hole it leaves.
    /// The sound is made here (a sharp crack, then some ninety small pieces ringing as they land), once, off the main thread.
    /// </summary>
    public static class CrashGlass
    {
        const int Rate = 44100, Cubes = 70;
        static float[] wave;
        static AudioClip clip;
        static Texture2D white;
        static bool asked;

        /// <summary>Behind the loading screen.</summary>
        /// <summary><paramref name="player"/>: the cubes are drawn with its tyre smoke's material (soft, lit by the hour).</summary>
        public static void Warm(CarController player)
        {
            var smoke = player != null ? player.GetComponent<TireSmoke>() : null;
            if (smoke != null && smoke.material != null) drawn = smoke.material;
            if (!CrashShape.On || asked) return;
            asked = true;
            // (one burst out of sight, taken away at once: the first window of a drive is no slower than the second)
            var def = player != null && player.GetComponent<CarBody>() != null ? player.GetComponent<CarBody>().Def : null;
            if (drawn != null && def != null && Application.isPlaying)
            {
                var far = new GameObject("CrashWarm glass");
                far.transform.position = Vector3.down * 4000f;
                Burst(far.transform, def, 2, true);
                Object.DestroyImmediate(far);
            }
            CrashWorker.Do(() => wave = Make(), CrashWorker.Grid);
        }

        static float[] Make()
        {
            var w = new float[(int)(Rate * 1.3f)];
            var rng = new System.Random(1224);
            float R() => (float)rng.NextDouble();
            float lp = 0f;
            for (int i = 0; i < Rate / 6; i++)
            {
                float t = i / (float)Rate, x = R() * 2f - 1f;
                lp += (x - lp) * 0.35f;
                w[i] += (x - lp) * 0.85f * Mathf.Exp(-t * 38f) * Mathf.Clamp01(t * 3000f);
            }
            for (int k = 0; k < 90; k++)
            {
                float at = 0.01f + 1.0f * Mathf.Pow(R(), 1.7f), f = Mathf.Lerp(2600f, 9800f, R()), loud = 0.16f * Mathf.Lerp(0.25f, 1f, R()) * (1.1f - at), fall = Mathf.Lerp(45f, 130f, R());
                int from = (int)(at * Rate), n = Mathf.Min(w.Length - from, (int)(Rate * 5f / fall));
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    w[from + i] += loud * Mathf.Exp(-t * fall) * (Mathf.Sin(6.2831853f * f * t) + 0.5f * Mathf.Sin(6.2831853f * f * 2.31f * t));
                }
            }
            float top = 0.01f;
            foreach (float v in w) top = Mathf.Max(top, Mathf.Abs(v));
            for (int i = 0; i < w.Length; i++) w[i] *= 0.9f / top;
            return w;
        }

        /// <summary>The panes that were whole in <paramref name="had"/> and are gone in <paramref name="now"/> (y rear, z left, w right).</summary>
        /// <paramref name="car"/>: the car's root, any car's (<paramref name="def"/> its shell).
        public static void Gone(Transform car, CarModelDef def, Vector4 had, Vector4 now)
        {
            if (car == null || def == null || !Application.isPlaying) return;
            int n = 0;
            for (int i = 1; i < 4; i++)
                if (had[i] < 0.75f && now[i] >= 0.75f) { Burst(car, def, i); n++; }
            if (n == 0) return;
            if (clip == null)
            {
                if (wave == null) return;      // (not made yet: a window that goes within the first moments of a drive is silent)
                clip = AudioClip.Create("CrashGlass", wave.Length, 1, Rate, false);
                clip.SetData(wave, 0);
            }
            var go = new GameObject("CrashGlass");
            go.transform.SetParent(car, false);
            go.transform.localPosition = Vector3.up * 0.4f;
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 4f; src.maxDistance = 60f;
            SoundMix.Route(src);
            src.PlayOneShot(clip, (n > 1 ? 0.8f : 0.6f) * AudioPrefs.Effects);
            Object.Destroy(go, clip.length + 0.3f);
        }

        static Material drawn;

        static void Burst(Transform car, CarModelDef def, int pane, bool rehearsal = false)
        {
            if (drawn == null) return;
            Vector3 half = def.colliderSize * 0.5f;
            Vector4 cab = DamageGlass.Cabin(def, 1f, half);      // x the belt, y the front seats' backs, z the roof, from the box's middle
            float up = Mathf.Lerp(cab.x, cab.z, 0.45f), side = pane == 2 ? -1f : 1f;
            Vector3 mid = def.colliderCenter + (pane == 1 ? new Vector3(0f, up, cab.y - 1.15f) : new Vector3(side * half.x * 0.82f, up, cab.y + 0.45f));
            Vector3 ext = pane == 1 ? new Vector3(half.x * 0.6f, 0.12f, 0.2f) : new Vector3(0.03f, (cab.z - cab.x) * 0.35f, 0.40f);
            Vector3 outward = pane == 1 ? Vector3.back : Vector3.right * side;
            var go = new GameObject("CrashGlassCubes");
            go.transform.SetPositionAndRotation(car.position, car.rotation);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f; main.maxParticles = Cubes; main.duration = 2f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            if (white == null)
            {
                white = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "CrashGlassCube", hideFlags = HideFlags.HideAndDontSave };
                white.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(190, 215, 208, 255), new Color32(205, 226, 220, 255), new Color32(255, 255, 255, 255) });
                white.Apply(false);
            }
            var mat = new Material(drawn) { name = "CrashGlassCubes", mainTexture = white, hideFlags = HideFlags.HideAndDontSave };
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var rb = car.GetComponent<Rigidbody>();
            Vector3 v0 = rb != null ? rb.linearVelocity * 0.9f : Vector3.zero;
            var rng = new System.Random(pane * 7919 + Time.frameCount);
            float U() => (float)rng.NextDouble() * 2f - 1f;
            var e = new ParticleSystem.EmitParams();
            ps.Play();
            for (int i = 0; i < Cubes; i++)
            {
                e.position = car.TransformPoint(mid + new Vector3(ext.x * U(), ext.y * U(), ext.z * U()));
                e.velocity = v0 + car.TransformDirection(outward * (0.5f + 0.9f * U()) + new Vector3(0.6f * U(), 0.7f + 0.8f * U(), 0.8f * U()));
                e.startSize = 0.011f + 0.005f * U();
                e.startLifetime = 0.75f + 0.25f * U();
                e.rotation = 180f * U(); e.angularVelocity = 500f * U();
                e.startColor = new Color(0.86f, 0.94f, 0.91f, 0.85f);
                ps.Emit(e, 1);
            }
            if (rehearsal) { Object.DestroyImmediate(go); Object.DestroyImmediate(mat); return; }
            Object.Destroy(go, 2.2f); Object.Destroy(mat, 2.3f);
        }
    }
}

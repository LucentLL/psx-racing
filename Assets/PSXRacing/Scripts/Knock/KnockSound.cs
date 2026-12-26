using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE SOUND OF A SIGN (knock-1226): made once, like CollisionAudio's own (no recording of one is in the project): a steel post
    /// and its sheet, a wooden post and its tin box, a hollow drum; a short clatter for each time it lands; a scrape while it slides.
    /// A handful of voices for all of them, in the world where the thing is, through the game's mixer (SoundMix.Route).
    /// </summary>
    public sealed class KnockSound
    {
        const int Rate = 44100;
        static AudioClip[] hit, land;
        static AudioClip scrape;
        readonly AudioSource[] one = new AudioSource[5];
        readonly AudioSource[] slide = new AudioSource[2];
        int next, tried; float dumb = 1f;
        float lastLand;

        /// <summary>Asked for when the row wakes, long before the first hit: the samples are reckoned on a worker (some 200,000 sines),
        /// a clip a frame is made of them.</summary>
        public KnockSound(Transform root)
        {
            for (int i = 0; i < one.Length; i++) one[i] = Voice(root, "KnockVoice", false);
            for (int i = 0; i < slide.Length; i++) { slide[i] = Voice(root, "KnockSlide", true); slide[i].volume = 0f; }
            if (hit == null) { hit = new AudioClip[3]; land = new AudioClip[3]; }
            if (scrape == null && work == null) work = System.Threading.Tasks.Task.Run(Make);
        }

        static System.Threading.Tasks.Task<(string name, float[] b)[]> work;
        static int made;
        /// <summary>Once a frame until all seven are there.</summary>
        public void Ready()
        {
            if (work != null && work.IsCompleted)
            {
                if (work.IsFaulted) { Debug.LogWarning("[Knock] no sounds: " + work.Exception.InnerException?.Message); work = null; return; }
                var (name, b) = work.Result[made];
                var c = AudioClip.Create(name, b.Length, 1, Rate, false); c.SetData(b, 0);
                if (made < 3) hit[made] = c; else if (made < 6) land[made - 3] = c; else scrape = c;
                if (++made == work.Result.Length) { work = null; made = 0; }
            }
            if (scrape == null) return;
            for (int i = 0; i < slide.Length; i++) if (slide[i].clip == null) slide[i].clip = scrape;
            // each once at no loudness: the first one played is the dear one
            if (tried < hit.Length) { dumb = 0f; Hit(tried, 10f, one[0].transform.position, true); lastLand = -1f; Land(tried, 3f, one[0].transform.position); dumb = 1f; tried++; }
        }

        static AudioSource Voice(Transform root, string name, bool loop)
        {
            var g = new GameObject(name); g.transform.SetParent(root, false);
            var s = g.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0.85f; s.dopplerLevel = 0.3f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 6f; s.maxDistance = 90f;
            SoundMix.Route(s);
            return s;
        }

        /// <summary>The hit itself; <paramref name="mps"/> the car's speed.</summary>
        public void Hit(int voice, float mps, Vector3 at, bool player)
        {
            float g = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(3f, 28f, mps));
            if (SoundTable.On) g *= Mathf.Min(1.2f, SoundTable.Gain(player ? SoundTable.Src.Crash : SoundTable.Src.Others));
            Play(hit[Mathf.Clamp(voice, 0, hit.Length - 1)], at, g, Random.Range(0.93f, 1.07f));
        }

        public void Land(int voice, float mps, Vector3 at)
        {
            if (Time.time - lastLand < 0.07f || mps < 1.2f) return;
            lastLand = Time.time;
            Play(land[Mathf.Clamp(voice, 0, land.Length - 1)], at, Mathf.Lerp(0.15f, 0.6f, Mathf.InverseLerp(1.2f, 8f, mps)), Random.Range(0.88f, 1.14f));
        }

        /// <summary>A rehearsal is not heard.</summary>
        public void Dumb(bool on) { dumb = on ? 0f : 1f; if (!on) lastLand = -1f; }

        void Play(AudioClip c, Vector3 at, float vol, float pitch)
        {
            if (c == null) return;
            var s = one[next]; next = (next + 1) % one.Length;
            s.transform.position = at; s.pitch = pitch;
            s.PlayOneShot(c, vol * dumb * AudioPrefs.Effects);
        }

        /// <summary>The two that slide the fastest near the ear scrape; the others are silent.</summary>
        public void Slide(int k, float mps, Vector3 at, float dt)
        {
            var s = slide[k];
            if (s.clip == null) return;
            float want = mps > 0.8f ? Mathf.Lerp(0.05f, 0.5f, Mathf.InverseLerp(0.8f, 16f, mps)) * AudioPrefs.Effects : 0f;
            s.volume = Mathf.MoveTowards(s.volume, want, (want > s.volume ? 10f : 4f) * dt);
            if (want > 0f) { s.transform.position = at; s.pitch = Mathf.Lerp(0.8f, 1.35f, Mathf.InverseLerp(0.8f, 20f, mps)); if (!s.isPlaying) s.Play(); }
            else if (s.volume <= 0f && s.isPlaying) s.Stop();
        }
        public int Slides => slide.Length;

        // ---------------------------------------------------------------- the clips
        static (string, float[])[] Make()
        {
            return new[]
            {
                Clip("knock_steel", 0.75f, 11, 2100f, 46f, 0.55f, new[] { 402f, 977f, 1466f, 2390f, 3610f }, 9f, 0.55f, 88f, 0.40f),
                Clip("knock_tin", 0.50f, 23, 1300f, 38f, 0.85f, new[] { 288f, 611f, 1240f, 1915f }, 21f, 0.30f, 128f, 0.45f),
                Clip("knock_drum", 0.70f, 37, 800f, 30f, 0.60f, new[] { 118f, 236f, 402f, 655f, 1130f }, 12f, 0.55f, 74f, 0.50f),
                Clip("land_steel", 0.42f, 51, 2900f, 70f, 0.40f, new[] { 612f, 1490f, 2333f, 3890f }, 15f, 0.55f, 0f, 0f),
                Clip("land_tin", 0.30f, 67, 1700f, 60f, 0.70f, new[] { 440f, 930f, 1777f }, 28f, 0.35f, 0f, 0f),
                Clip("land_drum", 0.45f, 83, 900f, 44f, 0.55f, new[] { 152f, 310f, 545f, 980f }, 15f, 0.55f, 90f, 0.2f),
                Loop(),
            };
        }

        /// <summary>A crunch (band-passed noise), a ring (partials that are no harmonics, the high ones dying first), a thump.</summary>
        static (string, float[]) Clip(string name, float sec, int seed, float noiseHz, float noiseDecay, float noise, float[] partials, float ringDecay, float ring, float thumpHz, float thump)
        {
            int n = Mathf.RoundToInt(Rate * sec); var b = new float[n]; var rnd = new System.Random(seed);
            float f = 2f * Mathf.Sin(Mathf.PI * noiseHz / Rate), low = 0f, band = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, white = (float)(rnd.NextDouble() * 2.0 - 1.0), high = white - low - 0.7f * band;
                band += f * high; low += f * band;
                b[i] = band * Mathf.Exp(-noiseDecay * t) * Mathf.Clamp01(t / 0.0015f) * noise;
            }
            for (int p = 0; p < partials.Length; p++)
            {
                float hz = partials[p] * (float)(0.98 + rnd.NextDouble() * 0.04), ph = (float)(rnd.NextDouble() * 6.283), d = ringDecay * (1f + 0.5f * p), g = ring / (1f + 0.7f * p) * 0.45f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate; b[i] += g * Mathf.Exp(-d * t) * Mathf.Sin(6.2831853f * hz * t + ph) * Mathf.Clamp01(t / 0.001f); }
            }
            if (thump > 0f) for (int i = 0; i < n; i++) { float t = i / (float)Rate; b[i] += thump * Mathf.Exp(-18f * t) * Mathf.Sin(6.2831853f * thumpHz * t); }
            Level(b, 0.85f, Rate / 60);
            return (name, b);
        }

        /// <summary>Sheet steel over asphalt: rough noise with two ringing bands, its end laid over its beginning.</summary>
        static (string, float[]) Loop()
        {
            int n = Rate, over = Rate / 14; var raw = new float[n + over]; var rnd = new System.Random(4711);
            float f = 2f * Mathf.Sin(Mathf.PI * 2400f / Rate), f1 = 2f * Mathf.Sin(Mathf.PI * 1480f / Rate), f2 = 2f * Mathf.Sin(Mathf.PI * 3900f / Rate);
            float low = 0f, band = 0f, l1 = 0f, b1 = 0f, l2 = 0f, b2 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0), h = w - low - 0.8f * band; band += f * h; low += f * band;
                float h1 = band - l1 - 0.10f * b1; b1 += f1 * h1; l1 += f1 * b1;
                float h2 = band - l2 - 0.14f * b2; b2 += f2 * h2; l2 += f2 * b2;
                float t = i / (float)Rate;
                raw[i] = (band * 0.5f + b1 * 0.4f + b2 * 0.35f) * (0.7f + 0.3f * Mathf.Sin(6.2831853f * 11f * t) * Mathf.Sin(6.2831853f * 5f * t));
            }
            var b = new float[n]; System.Array.Copy(raw, b, n);
            for (int i = 0; i < over; i++) b[i] = Mathf.Lerp(raw[n + i], raw[i], i / (float)over);
            Level(b, 0.5f, 0);
            return ("knock_scrape", b);
        }

        static void Level(float[] b, float peak, int fade)
        {
            float m = 1e-4f; foreach (float x in b) m = Mathf.Max(m, Mathf.Abs(x));
            for (int i = 0; i < b.Length; i++) b[i] *= peak / m;
            for (int i = 0; i < fade && i < b.Length; i++) b[b.Length - 1 - i] *= i / (float)fade;
        }
    }
}

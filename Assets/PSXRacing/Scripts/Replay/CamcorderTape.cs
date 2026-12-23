using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The camcorder's sound under NEW (AudioToneChain.Native), without a filter in C#: the cars' sound goes through the
    /// mixer's TAPE row (SoundMix, SoundMixMaker) and is no longer heard directly. In STEREO, as the camcorders of 1999
    /// recorded it. The row has what <see cref="CamcorderMic"/> has, with the engine's own effects:
    ///   the microphone's band (150 Hz to 6.5 kHz), the room's two reflections, the level control that brings the quiet
    ///   up and holds the loud down, the soft bend.
    /// The wind and the hiss are two loops made here once: the wind goes into the level control, as in OLD, the hiss
    /// past it. Gone against OLD: the single middle channel.
    /// </summary>
    public sealed class CamcorderTape : MonoBehaviour
    {
        static CamcorderTape on;
        static AudioClip windClip, hissClip;
        AudioSource wind, hiss;

        public static bool Running => on != null;

        public static void Run(GameObject listener)
        {
            if (on != null) return;
            on = new GameObject("Tape sound").AddComponent<CamcorderTape>();
            on.transform.SetParent(listener.transform, false);
        }

        public static void Stop()
        {
            if (on == null) return;
            Destroy(on.gameObject);
            on.Leave();
        }

        void Leave() { if (on != this) return; on = null; SoundMix.Set("ToTape", -80f); SoundMix.Set("Direct", 0f); }
        void OnDestroy() => Leave();

        void Awake()
        {
            on = this;
            if (windClip == null) windClip = MakeWind();
            if (hissClip == null) hissClip = MakeHiss();
            wind = Loop(windClip); hiss = Loop(hissClip);
            SoundMix.RouteTape(wind); SoundMix.RouteStraight(hiss);
            Levels();
            wind.Play(); hiss.Play();
            SoundMix.Set("ToTape", 0f);
            SoundMix.Set("Direct", -80f);
        }

        void Update() => Levels();

        void Levels()
        {
            // the deck mutes most of a scan
            float deck = CamcorderMic.Scan != 0f ? 0.35f : 1f;
            wind.volume = Mathf.Clamp01(CamcorderMic.Wind) * AudioPrefs.Master;
            hiss.volume = deck * AudioPrefs.Master;
            SoundMix.Set("Tape", 20f * Mathf.Log10(deck));
        }

        AudioSource Loop(AudioClip c)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.clip = c; s.loop = true; s.spatialBlend = 0f; s.dopplerLevel = 0f; s.priority = 1;
            return s;
        }

        // ---- the two loops, with CamcorderMic's numbers

        const int Rate = 24000, Seconds = 12;

        struct Rng
        {
            uint s;
            public Rng(uint seed) { s = seed; }
            public float White() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 8388608f - 1f; }
        }

        /// <summary>Brown noise under 260 Hz in gusts, another one in each ear.</summary>
        static AudioClip MakeWind()
        {
            int n = Rate * Seconds, lap = Rate / 2;       // the end fades into the beginning
            var d = new float[2 * n]; var rng = new Rng(2463534242u);
            // (OLD draws at the card's 48 kHz: the same walk in half as many steps)
            float step = 0.02f * Mathf.Sqrt(48000f / Rate), keep = Mathf.Pow(0.998f, 48000f / Rate), low = 1f - Mathf.Exp(-2f * Mathf.PI * 260f / Rate), follow = 0.00008f * 48000f / Rate;
            float gust = 0.5f, goal = 0.5f; var brown = new float[2]; var lp = new float[2];
            for (int i = -Rate; i < n + lap; i++)
            {
                if ((i + Rate) % (Rate / 6) == 0) goal = Mathf.Clamp01(0.5f + rng.White() * 0.5f);
                gust += (goal - gust) * follow;
                for (int c = 0; c < 2; c++)
                {
                    brown[c] = Mathf.Clamp(brown[c] + rng.White() * step, -1f, 1f) * keep;
                    lp[c] += low * (brown[c] - lp[c]);
                    float v = lp[c] * (0.35f + gust) * 0.5f;
                    if (i < 0) continue;
                    if (i < n) d[2 * i + c] = v;
                    else { float k = (i - n) / (float)lap; int j = 2 * (i - n) + c; d[j] = d[j] * Mathf.Sin(k * Mathf.PI * 0.5f) + v * Mathf.Cos(k * Mathf.PI * 0.5f); }
                }
            }
            return Clip("tape_wind", d, Rate);
        }

        static AudioClip MakeHiss()
        {
            var d = new float[2 * 48000 * 3]; var rng = new Rng(88675123u);
            for (int i = 0; i < d.Length; i++) d[i] = rng.White() * 0.0035f;
            return Clip("tape_hiss", d, 48000);
        }

        static AudioClip Clip(string name, float[] d, int rate)
        {
            var c = AudioClip.Create(name, d.Length / 2, 2, rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}

using System;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE HOME COMPUTER MAKES THE SOUNDS OF ITS TIME (LAB "pcsounds", default OFF until the owner has heard it;
    /// desktop2-1224): the monitor switched on and off, the fan, the disk when a window opens, the modem dialing, a notice,
    /// the printer. All of it is worked out here, from sine waves and noise: nothing recorded, nothing of any real
    /// computer's. The first time in a session the machine starts up: two knocks, a latch and a warm chord (it is called
    /// Windoors).
    ///
    /// The house's menu says where the player is (<see cref="AtDesk"/>, every frame) and what happened (<see cref="Play"/>);
    /// a page that goes without a word ends it by itself. Costs nothing while the row is off: no clip is made before the
    /// first time it is needed.
    /// </summary>
    public sealed class PcSounds : MonoBehaviour
    {
        /// <summary>LAB row "pcsounds" (live).</summary>
        public static bool On = Environment.GetEnvironmentVariable("PSX_PCSOUNDS") == "1";

        public enum Cue { Boot, PowerOn, PowerOff, Disk, Modem, Online, Notice, Print, Fan }
        /// <summary>For the checks: how often each was played.</summary>
        public static readonly int[] Played = new int[9];
        static readonly float[] Level = { 0.62f, 0.55f, 0.50f, 0.34f, 0.26f, 0.45f, 0.50f, 0.34f, 0.30f };

        const int Rate = 22050;
        static PcSounds me;
        static bool booted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { me = null; booted = false; Array.Clear(Played, 0, Played.Length); }

        readonly AudioClip[] clips = new AudioClip[9];
        AudioSource once, line, fan;
        bool here;
        int seen;
        float fanLevel, modemEnds, lastAt;
        Cue last;

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            s.ignoreListenerPause = true; s.bypassListenerEffects = true; s.bypassReverbZones = true;
            SoundMix.Route(s);
            return s;
        }

        AudioClip Clip(Cue c)
        {
            int i = (int)c;
            if (clips[i] != null) return clips[i];
            var d = Make(c);
            clips[i] = AudioClip.Create("psx_pc_" + c, d.Length, 1, Rate, false);
            clips[i].SetData(d, 0);
            return clips[i];
        }

        /// <summary>Every frame, from the house's menu: the player sits at the computer, or not.</summary>
        public static void AtDesk(bool there)
        {
            if (!Application.isPlaying) return;
            if (me == null)
            {
                if (!there || !On) return;
                var go = new GameObject("PcSounds");
                DontDestroyOnLoad(go);
                me = go.AddComponent<PcSounds>();
                me.once = me.Source(false); me.line = me.Source(false); me.fan = me.Source(true);
            }
            me.seen = Time.frameCount;
            me.Sit(there && On);
        }

        void Sit(bool there)
        {
            if (there == here) return;
            here = there;
            if (there) { Sound(booted ? Cue.PowerOn : Cue.Boot); booted = true; return; }
            line.Stop();
            if (On) Sound(Cue.PowerOff);
        }

        /// <summary>The computer is switched on again (the first time each day): its start-up, not the monitor's click.</summary>
        public static void Restart()
        {
            booted = false;
            if (me == null || !me.here || !On) return;
            me.Sound(Cue.Boot);
            booted = true;
        }

        public static void Play(Cue c)
        {
            if (me != null && me.here && On) me.Sound(c);
        }

        /// <summary>The line is through, or the player would not wait: the modem falls silent.</summary>
        public static void HangUp() { if (me != null && me.line != null) me.line.Stop(); }

        void Sound(Cue c)
        {
            if (c == last && Time.unscaledTime - lastAt < 0.25f) return;   // (an event's five maps are one print)
            last = c; lastAt = Time.unscaledTime;
            Played[(int)c]++;
            float v = Level[(int)c] * AudioPrefs.Effects;
            if (c == Cue.Modem) { line.Stop(); line.clip = Clip(c); line.volume = v; line.Play(); }
            else once.PlayOneShot(Clip(c), v);
        }

        void Update()
        {
            if (Time.frameCount > seen + 2) Sit(false);   // (the house was left with the computer on)
            fanLevel = Mathf.MoveTowards(fanLevel, here ? 1f : 0f, Time.unscaledDeltaTime * (here ? 0.8f : 2.5f));
            if (fanLevel <= 0f) { if (fan.isPlaying) fan.Stop(); return; }
            fan.volume = fanLevel * Level[(int)Cue.Fan] * AudioPrefs.Effects;
            if (!fan.isPlaying) { fan.clip = Clip(Cue.Fan); fan.Play(); }
        }

        void OnDestroy()
        {
            foreach (var c in clips) if (c != null) Destroy(c);
            if (me == this) me = null;
        }

        // =================== how each is made ===================

        static uint dice;
        static float Noise() { dice = dice * 1664525u + 1013904223u; return (int)dice / 2147483648f; }
        static float Dice() => Noise() * 0.5f + 0.5f;
        const float Tau = 2f * Mathf.PI;

        /// <summary>One cue's samples, peak 0.9 at most (the editor's check writes them out as files).</summary>
        public static float[] Make(Cue c)
        {
            dice = 1999u + (uint)c * 7919u;
            float[] d;
            switch (c)
            {
                case Cue.Boot:
                    d = New(4.6f);
                    Relay(d, 0f, 0.5f); Hum(d, 0.01f, 0.42f);
                    Spin(d, 0.15f, 1.5f, 0.10f);
                    Beep(d, 0.55f, 0.09f, 1000f, 0.16f);
                    Seeks(d, 0.75f, 0.62f, 0.34f);
                    Knock(d, 1.62f, 0.85f); Knock(d, 1.84f, 0.80f);
                    Latch(d, 2.16f, 0.45f);
                    Chord(d, 2.26f, 0.50f);
                    break;
                case Cue.PowerOn:
                    d = New(0.9f);
                    Relay(d, 0f, 0.6f); Hum(d, 0.01f, 0.5f); Seeks(d, 0.35f, 0.16f, 0.22f);
                    break;
                case Cue.PowerOff:
                    d = New(0.55f);
                    Relay(d, 0f, 0.6f);
                    for (int i = 0; i < d.Length; i++)
                    {   // the picture falls in: a tone that drops, gone in a third of a second
                        float t = i / (float)Rate;
                        d[i] += 0.30f * Mathf.Exp(-t * 11f) * Mathf.Sin(Tau * (70f * t + 26f * (1f - Mathf.Exp(-t * 14f))));
                    }
                    break;
                case Cue.Disk: d = New(0.44f); Seeks(d, 0f, 0.36f, 0.6f); break;
                case Cue.Modem: d = Modem(); break;
                case Cue.Online: d = New(0.8f); Latch(d, 0f, 0.5f); Bell(d, 0.10f, 880f, 0.32f, 7f); Bell(d, 0.22f, 1318.5f, 0.30f, 6f); break;
                case Cue.Notice: d = New(0.75f); Bell(d, 0f, 1174.7f, 0.5f, 7f); Bell(d, 0.13f, 1568f, 0.42f, 6f); break;
                case Cue.Print: d = Printer(); break;
                default: d = FanLoop(); break;
            }
            float top = 0.0001f;
            foreach (float x in d) top = Mathf.Max(top, Mathf.Abs(x));
            float gain = 0.9f / top;
            if (c != Cue.Fan) { int f = Mathf.Min(d.Length, 400); for (int i = 0; i < f; i++) d[d.Length - 1 - i] *= i / (float)f; }   // no step at the end
            for (int i = 0; i < d.Length; i++) d[i] *= gain;
            return d;
        }

        static float[] New(float seconds) => new float[(int)(seconds * Rate)];

        /// <summary>A switch's contact: a crack of noise and the case ringing after it.</summary>
        static void Relay(float[] d, float at, float a)
        {
            float low = 0f;
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < Rate / 12; i++, k++)
            {
                float t = k / (float)Rate;
                low += (Noise() - low) * 0.55f;
                d[i] += a * (low * Mathf.Exp(-t * 420f) + 0.55f * Mathf.Exp(-t * 95f) * Mathf.Sin(Tau * 640f * t) + 0.35f * Mathf.Exp(-t * 60f) * Mathf.Sin(Tau * 185f * t));
            }
        }

        /// <summary>The tube warms up: the mains, loud for a moment, then settling (60 cycles, America).</summary>
        static void Hum(float[] d, float at, float a)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length; i++, k++)
            {
                float t = k / (float)Rate, e = Mathf.Clamp01(t * 60f) * Mathf.Exp(-t * 6.5f);
                if (t > 1f) return;
                d[i] += a * e * (Mathf.Sin(Tau * 60f * t) + 0.55f * Mathf.Sin(Tau * 120f * t) + 0.22f * Mathf.Sin(Tau * 180f * t) + 0.10f * Mathf.Sin(Tau * 300f * t));
            }
        }

        /// <summary>The disk and the fan run up.</summary>
        static void Spin(float[] d, float at, float len, float a)
        {
            float ph = 0f, low = 0f, low2 = 0f;
            for (int i = (int)(at * Rate), k = 0; i < d.Length; i++, k++)
            {
                float t = k / (float)Rate;
                if (t > len + 2.2f) return;
                float up = 1f - Mathf.Exp(-t * 2.4f), e = Mathf.Clamp01(t * 4f) * Mathf.Clamp01((len + 2.2f - t) / 1.6f);
                ph += (38f + 82f * up) / Rate;
                low += (Noise() - low) * 0.10f; low2 += (low - low2) * 0.10f;
                d[i] += a * e * (0.6f * Mathf.Sin(Tau * ph) + 0.25f * Mathf.Sin(Tau * 3f * ph) + 5f * low2 * up);
            }
        }

        static void Beep(float[] d, float at, float len, float hz, float a)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < len * Rate; i++, k++)
            {
                float t = k / (float)Rate, w = Mathf.Sin(Tau * hz * t) + Mathf.Sin(Tau * 3f * hz * t) / 3f + Mathf.Sin(Tau * 5f * hz * t) / 5f;
                d[i] += a * w * Mathf.Clamp01(t * 500f) * Mathf.Clamp01((len - t) * 500f);
            }
        }

        /// <summary>The disk's arm: short knocks in uneven runs.</summary>
        static void Seeks(float[] d, float at, float len, float a)
        {
            float t0 = 0f;
            while (t0 < len)
            {
                float hz = 1450f + 900f * Dice(), low = 330f + 160f * Dice(), v = a * (0.35f + 0.65f * Dice());
                for (int i = (int)((at + t0) * Rate), k = 0; i < d.Length && k < Rate / 40; i++, k++)
                {
                    float t = k / (float)Rate;
                    d[i] += v * (Mathf.Exp(-t * 330f) * Mathf.Sin(Tau * hz * t) + 0.8f * Mathf.Exp(-t * 190f) * Mathf.Sin(Tau * low * t) + 0.25f * Noise() * Mathf.Exp(-t * 700f));
                }
                t0 += Dice() < 0.12f ? 0.035f + 0.045f * Dice() : 0.006f + 0.012f * Dice();
            }
        }

        /// <summary>Knuckles on a door.</summary>
        static void Knock(float[] d, float at, float a)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < Rate / 4; i++, k++)
            {
                float t = k / (float)Rate;
                d[i] += a * (0.70f * Mathf.Exp(-t * 34f) * Mathf.Sin(Tau * 142f * t) + 0.45f * Mathf.Exp(-t * 46f) * Mathf.Sin(Tau * 268f * t) +
                             0.28f * Mathf.Exp(-t * 80f) * Mathf.Sin(Tau * 515f * t) + 0.30f * Noise() * Mathf.Exp(-t * 520f));
            }
        }

        /// <summary>A door's latch: two small metal clicks.</summary>
        static void Latch(float[] d, float at, float a)
        {
            for (int n = 0; n < 2; n++)
                for (int i = (int)((at + n * 0.055f) * Rate), k = 0; i < d.Length && k < Rate / 14; i++, k++)
                {
                    float t = k / (float)Rate;
                    d[i] += a * (n == 0 ? 0.7f : 1f) * (Mathf.Exp(-t * 150f) * Mathf.Sin(Tau * (n == 0 ? 2350f : 1720f) * t) + 0.6f * Mathf.Exp(-t * 90f) * Mathf.Sin(Tau * 610f * t) + 0.3f * Noise() * Mathf.Exp(-t * 600f));
                }
        }

        /// <summary>The door opens: a warm D chord that spreads upward.</summary>
        static void Chord(float[] d, float at, float a)
        {
            float[] hz = { 73.42f, 146.83f, 220f, 293.66f, 369.99f, 440f, 659.26f };
            for (int n = 0; n < hz.Length; n++)
            {
                float start = at + 0.075f * n, v = a * (n < 2 ? 0.30f : 0.20f);
                for (int i = (int)(start * Rate), k = 0; i < d.Length; i++, k++)
                {
                    float t = k / (float)Rate, e = Mathf.Clamp01(t * 7f) * Mathf.Exp(-t * 1.5f);
                    d[i] += v * e * (Mathf.Sin(Tau * hz[n] * t) + 0.7f * Mathf.Sin(Tau * hz[n] * 1.0035f * t) + 0.28f * Mathf.Sin(Tau * 2f * hz[n] * t) * Mathf.Exp(-t * 2.5f));
                }
            }
        }

        static void Bell(float[] d, float at, float hz, float a, float fade)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length; i++, k++)
            {
                float t = k / (float)Rate;
                d[i] += a * Mathf.Clamp01(t * 900f) * Mathf.Exp(-t * fade) * (Mathf.Sin(Tau * hz * t) + 0.35f * Mathf.Sin(Tau * 2.76f * hz * t) * Mathf.Exp(-t * 16f));
            }
        }

        /// <summary>The dial-up, as long as its window (3 steps of 1.3 s): the line's tone, the number the window names
        /// (555-0100), the far end's answer, the two talking, the rush of the carrier.</summary>
        static float[] Modem()
        {
            var d = New(3.95f);
            void Tones(float at, float len, float f1, float f2, float a)
            {
                for (int i = (int)(at * Rate), k = 0; i < d.Length && k < len * Rate; i++, k++)
                {
                    float t = k / (float)Rate, e = Mathf.Clamp01(t * 400f) * Mathf.Clamp01((len - t) * 400f);
                    d[i] += a * e * (Mathf.Sin(Tau * f1 * t) + Mathf.Sin(Tau * f2 * t));
                }
            }
            Tones(0f, 0.24f, 350f, 440f, 0.22f);
            float[] col = { 1336f, 1209f, 1336f, 1477f }, row = { 941f, 697f, 697f, 697f };
            float at0 = 0.30f;
            foreach (char ch in "5550100")
            {
                if (ch == '5') Tones(at0, 0.080f, 770f, 1336f, 0.30f); else Tones(at0, 0.080f, row[ch - '0'], col[ch - '0'], 0.30f);
                at0 += 0.132f;
            }
            Tones(1.38f, 0.36f, 2100f, 2100f, 0.17f);   // the answer
            // the two ends talk: tones that jump between two notes, 300 times a second
            float p1 = 0f, p2 = 0f; bool b1 = false, b2 = false;
            for (int i = (int)(1.76f * Rate), k = 0; i < (int)(2.30f * Rate); i++, k++)
            {
                if (k % (Rate / 300) == 0) { b1 = Dice() < 0.5f; b2 = Dice() < 0.5f; }
                float t = k / (float)Rate;
                p1 += (b1 ? 1180f : 980f) / Rate; p2 += (b2 ? 1850f : 1650f) / Rate;
                d[i] += (t < 0.26f ? 0.26f : 0.10f) * Mathf.Sin(Tau * p1) + (t > 0.20f ? 0.24f : 0f) * Mathf.Sin(Tau * p2);
            }
            // two deep notes that slide, then the rush in three steps
            for (int n = 0; n < 2; n++)
                for (int i = (int)((2.34f + n * 0.17f) * Rate), k = 0; i < d.Length && k < 0.15f * Rate; i++, k++)
                {
                    float t = k / (float)Rate;
                    d[i] += 0.5f * Mathf.Exp(-t * 15f) * Mathf.Sin(Tau * ((n == 0 ? 640f : 520f) * t + 900f * t * t));
                }
            float lo = 0f, lo2 = 0f, lo3 = 0f, hi = 0f;
            for (int i = (int)(2.70f * Rate), k = 0; i < d.Length; i++, k++)
            {
                float t = k / (float)Rate, x = Noise();
                lo += (x - lo) * 0.5f; lo2 += (lo - lo2) * 0.5f; lo3 += (lo2 - lo3) * 0.5f; hi += (lo3 - hi) * 0.14f;   // the telephone's band
                float e = t < 0.30f ? 0.34f : t < 0.42f ? 0.05f : t < 0.80f ? 0.50f : 0.40f;
                d[i] += e * 2.6f * (lo3 - hi) + (t < 0.30f ? 0.12f * Mathf.Sin(Tau * 1800f * t) : t < 0.42f ? 0.22f * Mathf.Sin(Tau * 1200f * t) : 0f);
            }
            return d;
        }

        /// <summary>Needles on paper: four lines there and back, the paper pushed on between them.</summary>
        static float[] Printer()
        {
            var d = New(1.95f);
            float ring = 0f, ring2 = 0f;
            for (int n = 0; n < 4; n++)
            {
                float at = 0.02f + n * 0.46f, len = 0.30f + 0.07f * Dice();
                bool ink = true; int hold = 0;
                for (int i = (int)(at * Rate), k = 0; i < d.Length && k < len * Rate; i++, k++)
                {
                    if (--hold <= 0) { ink = Dice() < 0.78f; hold = (int)(Rate * (0.006f + 0.022f * Dice())); }   // letters and gaps
                    float t = k / (float)Rate, hit = ink && k % 24 == 0 ? 1f : 0f;                              // 24 needles, some 900 strokes a second
                    ring = ring * 0.86f + hit * (0.7f + 0.6f * Dice()); ring2 += (ring - ring2) * 0.5f;
                    float e = Mathf.Clamp01(t * 90f) * Mathf.Clamp01((len - t) * 90f);
                    d[i] += e * (0.55f * (ring - ring2) + 0.16f * ring2 * Noise() + 0.05f * Mathf.Sin(Tau * (n % 2 == 0 ? 210f : 236f) * t));
                }
                for (int s = 0; s < 6; s++)
                    for (int i = (int)((at + len + 0.015f + s * 0.010f) * Rate), k = 0; i < d.Length && k < Rate / 90; i++, k++)
                    {
                        float t = k / (float)Rate;
                        d[i] += 0.26f * Mathf.Exp(-t * 420f) * Mathf.Sin(Tau * 1150f * t);
                    }
            }
            return d;
        }

        /// <summary>Two seconds of fan that end where they begin (the last quarter second is laid over the first).</summary>
        static float[] FanLoop()
        {
            int n = 2 * Rate, x = Rate / 4;
            var raw = new float[n + x];
            float lo = 0f, lo2 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                lo += (Noise() - lo) * 0.09f; lo2 += (lo - lo2) * 0.09f;
                raw[i] = lo2;
            }
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = raw[i];
                if (i < x) { float k = i / (float)x; v = raw[i] * Mathf.Sqrt(k) + raw[n + i] * Mathf.Sqrt(1f - k); }
                float t = i / (float)Rate;   // (whole turns in two seconds)
                d[i] = v * 4f + 0.10f * Mathf.Sin(Tau * 118f * t) * (1f + 0.25f * Mathf.Sin(Tau * 1.5f * t)) + 0.05f * Mathf.Sin(Tau * 236f * t);
            }
            return d;
        }
    }
}

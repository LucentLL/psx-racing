using System;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT THE PHONE SOUNDS LIKE (phone144-1225): the keys' two tones each, the ring at the other end, the line opening and
    /// going dead, its own ring, the handset taken from its base and put back. All worked out here from sine waves and noise,
    /// nothing recorded; the ring is our own, no phone maker's tune. Only while a call is on: no clip is made before it is needed.
    /// </summary>
    public sealed class PhoneSounds : MonoBehaviour
    {
        /// <summary>For the checks: what was played, in order ("5", "Far", "Hang").</summary>
        public static readonly System.Collections.Generic.List<string> Played = new System.Collections.Generic.List<string>();

        public enum Cue { Lift, Tone, Far, Open, Hang, Down, Bell }
        static readonly float[] Level = { 0.45f, 0.10f, 0.17f, 0.22f, 0.24f, 0.45f, 0.42f };

        const int Rate = 22050;
        static PhoneSounds me;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { me = null; Played.Clear(); }

        readonly AudioClip[] clips = new AudioClip[7], keyClips = new AudioClip[12];
        AudioSource once, line;

        static bool Ready()
        {
            if (!Application.isPlaying) return false;
            if (me != null) return true;
            var go = new GameObject("PhoneSounds");
            DontDestroyOnLoad(go);
            me = go.AddComponent<PhoneSounds>();
            me.once = me.Source(false); me.line = me.Source(true);
            return true;
        }

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            s.ignoreListenerPause = true; s.bypassListenerEffects = true; s.bypassReverbZones = true;
            SoundMix.Route(s);
            return s;
        }

        static AudioClip Clip(string name, float[] d)
        {
            var c = AudioClip.Create("psx_phone_" + name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static void Note(string what) { Played.Add(what); if (Played.Count > 200) Played.RemoveAt(0); }

        /// <summary>A key's own two tones; other keys only click.</summary>
        public static void Key(char c)
        {
            Note(c.ToString());
            if (!Ready()) return;
            int k = "123456789*0#".IndexOf(c);
            if (k < 0) { me.once.PlayOneShot(me.Get(Cue.Lift), 0.14f * AudioPrefs.Effects); return; }
            if (me.keyClips[k] == null) me.keyClips[k] = Clip("key" + k, KeyTone(k));
            me.once.PlayOneShot(me.keyClips[k], 0.20f * AudioPrefs.Effects);
        }

        public static void Play(Cue c)
        {
            Note(c.ToString());
            if (!Ready()) return;
            me.once.PlayOneShot(me.Get(c), Level[(int)c] * AudioPrefs.Effects);
        }

        /// <summary>A sound that goes on until it is stopped: the bell, the ring at the other end, the open line.</summary>
        public static void Loop(Cue c)
        {
            Note(c + " on");
            if (!Ready()) return;
            me.line.Stop();
            me.line.clip = me.Get(c);
            me.line.volume = Level[(int)c] * AudioPrefs.Effects;
            me.line.Play();
        }

        public static void Quiet() { if (me != null && me.line != null) me.line.Stop(); }

        /// <summary>How long one ring of the far end, or of the bell, takes with its pause.</summary>
        public const float FarSeconds = 2.4f, BellSeconds = 2.6f;

        AudioClip Get(Cue c)
        {
            int i = (int)c;
            if (clips[i] == null) clips[i] = Clip(c.ToString(), Make(c));
            return clips[i];
        }

        void OnDestroy()
        {
            foreach (var c in clips) if (c != null) Destroy(c);
            foreach (var c in keyClips) if (c != null) Destroy(c);
            if (me == this) me = null;
        }

        // =================== how each is made ===================

        static uint dice;
        static float Noise() { dice = dice * 1664525u + 1013904223u; return (int)dice / 2147483648f; }
        const float Tau = 2f * Mathf.PI;

        static void Tones(float[] d, float at, float len, float f1, float f2, float a, float edge = 200f)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < len * Rate; i++, k++)
            {
                float t = k / (float)Rate, e = Mathf.Clamp01(t * edge) * Mathf.Clamp01((len - t) * edge);
                d[i] += a * e * (Mathf.Sin(Tau * f1 * t) + Mathf.Sin(Tau * f2 * t));
            }
        }

        /// <summary>The two tones of a key, as every push-button phone has them: one for its row, one for its column.</summary>
        public static float[] KeyTone(int k)
        {
            float[] row = { 697f, 770f, 852f, 941f }, col = { 1209f, 1336f, 1477f };
            var d = new float[(int)(0.115f * Rate)];
            Tones(d, 0f, 0.105f, row[k / 3], col[k % 3], 0.42f, 300f);
            return d;
        }

        /// <summary>One cue's samples, peak 0.9 (the editor's check writes them out as files).</summary>
        public static float[] Make(Cue c)
        {
            dice = 1998u + (uint)c * 7919u;
            float[] d;
            switch (c)
            {
                case Cue.Lift:   // plastic leaves plastic: two small clacks and the scrape between them
                    d = new float[(int)(0.26f * Rate)];
                    Clack(d, 0f, 0.7f, 1650f, 520f); Scrape(d, 0.02f, 0.10f, 0.16f); Clack(d, 0.105f, 0.4f, 2100f, 760f);
                    break;
                case Cue.Down:   // back in its base: the slide, the seat
                    d = new float[(int)(0.36f * Rate)];
                    Scrape(d, 0f, 0.09f, 0.20f); Clack(d, 0.085f, 0.9f, 1250f, 330f); Clack(d, 0.125f, 0.35f, 1900f, 610f);
                    break;
                case Cue.Tone:   // the line, waiting for a number (America: 350 and 440)
                    d = new float[Rate];
                    for (int i = 0; i < d.Length; i++) d[i] = 0.42f * (Mathf.Sin(Tau * 350f * i / Rate) + Mathf.Sin(Tau * 440f * i / Rate));
                    break;
                case Cue.Far:    // it rings at the other end (America: 440 and 480, here a second and a half of it)
                    d = new float[(int)(FarSeconds * Rate)];
                    Tones(d, 0.05f, 1.35f, 440f, 480f, 0.42f, 60f);
                    break;
                case Cue.Open:   // somebody has it in his hand: a click and the room behind him
                {
                    d = new float[(int)(0.42f * Rate)];
                    Clack(d, 0f, 0.8f, 1300f, 480f);
                    float lo = 0f, hi = 0f;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lo += (Noise() - lo) * 0.35f; hi += (lo - hi) * 0.08f;
                        d[i] += 0.22f * (lo - hi) * Mathf.Clamp01(t * 14f) * Mathf.Clamp01((0.42f - t) * 7f);
                    }
                    break;
                }
                case Cue.Hang:   // the end key: a short falling pair
                    d = new float[(int)(0.24f * Rate)];
                    Tones(d, 0f, 0.075f, 620f, 1240f, 0.30f); Tones(d, 0.095f, 0.11f, 440f, 880f, 0.32f);
                    break;
                default: d = Ring(); break;
            }
            float top = 0.0001f;
            foreach (float x in d) top = Mathf.Max(top, Mathf.Abs(x));
            for (int i = 0; i < d.Length; i++) d[i] *= 0.9f / top;
            return d;
        }

        static void Clack(float[] d, float at, float a, float hz, float low)
        {
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < Rate / 10; i++, k++)
            {
                float t = k / (float)Rate;
                d[i] += a * (0.5f * Mathf.Exp(-t * 260f) * Mathf.Sin(Tau * hz * t) + 0.8f * Mathf.Exp(-t * 110f) * Mathf.Sin(Tau * low * t) + 0.35f * Noise() * Mathf.Exp(-t * 700f));
            }
        }

        static void Scrape(float[] d, float at, float len, float a)
        {
            float lo = 0f, hi = 0f;
            for (int i = (int)(at * Rate), k = 0; i < d.Length && k < len * Rate; i++, k++)
            {
                float t = k / (float)Rate;
                lo += (Noise() - lo) * 0.45f; hi += (lo - hi) * 0.12f;
                d[i] += a * (lo - hi) * Mathf.Sin(Mathf.PI * t / len);
            }
        }

        /// <summary>The phone's own ring: a small buzzer that rolls between two notes, twice, then waits.</summary>
        static float[] Ring()
        {
            var d = new float[(int)(BellSeconds * Rate)];
            float ph = 0f, smooth = 0f;
            for (int burst = 0; burst < 2; burst++)
                for (int i = (int)((0.03f + burst * 0.62f) * Rate), k = 0; k < 0.46f * Rate; i++, k++)
                {
                    float t = k / (float)Rate;
                    float hz = (int)(t * 22f) % 2 == 0 ? 1318.5f : 1046.5f;
                    ph += hz / Rate;
                    float sq = Mathf.Sin(Tau * ph) + Mathf.Sin(Tau * 3f * ph) * 0.30f + Mathf.Sin(Tau * 5f * ph) * 0.12f;
                    smooth += (sq - smooth) * 0.7f;
                    d[i] += 0.5f * smooth * Mathf.Clamp01(t * 120f) * Mathf.Clamp01((0.46f - t) * 60f);
                }
            return d;
        }
    }
}

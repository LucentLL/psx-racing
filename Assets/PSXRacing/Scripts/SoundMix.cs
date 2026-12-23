using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace PSXRacing
{
    /// <summary>
    /// THE GAME'S MIXER (2026-12-23), the way of the sound under NEW (<see cref="AudioToneChain.Native"/>): every effect
    /// between a sound and the sound card is one of the engine's own, none is written in C#. The asset is
    /// Resources/SoundMix.mixer; the numbers are in the editor's SoundMixMaker.
    ///
    ///   CARS   what the tone chain shapes: engines, tyres, turbos, crashes, doors; then the space (AcousticSpace)
    ///   AIR    at the listener: wind, rain, a menu's sounds (their sources say bypassListenerEffects)
    ///   MUSIC  its own volume; no fade and no loading screen touches it
    ///   TAPE   the camcorder (CamcorderMic) takes the cars' sound through its own row
    /// and one limiter over all of it.
    ///
    /// EVERY NEW AudioSource HAS TO BE ROUTED: <see cref="Route"/> after its flags are set. One that is not is heard
    /// past the mixer: at full volume whatever MASTER says, and through the loading screens (Lost names them).
    ///
    /// In a mixer the listener's switches work otherwise: bypassListenerEffects and ignoreListenerVolume do nothing,
    /// and AudioListener.volume stands behind the limiter. So the fader and MASTER are the volume of CARS and AIR here,
    /// before the bend as in OLD, and the listener only says "a test run: nothing".
    /// </summary>
    public static class SoundMix
    {
        static AudioMixer mixer;
        static AudioMixerGroup cars, air, music, tape;
        static readonly Dictionary<string, float> sent = new Dictionary<string, float>();
        static float carsAt, airAt;
        static int fresh;

        /// <summary>The mixer is the way of the sound.</summary>
        public static bool On => AudioToneChain.Native && Ready();

        static bool Ready()
        {
            if (mixer != null) return true;
            mixer = Resources.Load<AudioMixer>("SoundMix");
            if (mixer == null) return false;
            AudioMixerGroup G(string n) { foreach (var g in mixer.FindMatchingGroups(n)) if (g.name == n) return g; return null; }
            cars = G("Cars"); air = G("Air"); music = G("Music"); tape = G("Level");
            mixer.GetFloat("Cars", out carsAt); mixer.GetFloat("Air", out airAt);
            sent.Clear(); fresh = Time.frameCount + 30;
            return true;
        }

        /// <summary>Sends a source its way. After its flags are set; again when they change.</summary>
        public static void Route(AudioSource s) { if (s != null && On) s.outputAudioMixerGroup = Way(s); }

        /// <summary>Past the fader: the music, and the hiss of a tape.</summary>
        public static void RouteStraight(AudioSource s) { if (s != null && On) s.outputAudioMixerGroup = music; }

        /// <summary>The camcorder's own noises: into its level control.</summary>
        public static void RouteTape(AudioSource s) { if (s != null && On) s.outputAudioMixerGroup = tape; }

        static AudioMixerGroup Way(AudioSource s) =>
            // (a scene without a tone chain on its listener - on foot, at home - has none under OLD either)
            s.bypassListenerEffects || !AudioToneChain.Present ? air : cars;

        /// <summary>Every source there is, after a change of the row or when a tone chain comes or goes.</summary>
        public static void RouteAll()
        {
            bool on = On;
            foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var g = s.outputAudioMixerGroup;
                if (!on) { if (g != null && g.audioMixer == mixer) s.outputAudioMixerGroup = null; }
                else if (g == null || g == cars || g == air) s.outputAudioMixerGroup = MusicPlayer.Owns(s) ? music : Way(s);
            }
        }

        /// <summary>The sources that play past the mixer under NEW (for the checks); SoundClock's own does so on purpose.</summary>
        public static string Lost()
        {
            if (!On) return "";
            var b = new System.Text.StringBuilder();
            foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.outputAudioMixerGroup == null && !s.ignoreListenerPause) b.Append(b.Length > 0 ? ", " : "").Append(s.name).Append(s.clip != null ? " (" + s.clip.name + ")" : "");
            return b.ToString();
        }

        /// <summary>The fader and MASTER, 0..1 (MasterOut's).</summary>
        public static void Fader(float v) { if (!On) return; Set("Cars", Db(v) + carsAt); Set("Air", Db(v) + airAt); }

        /// <summary>One of the mixer's open values. A value that has not moved is not sent again.</summary>
        public static void Set(string name, float v)
        {
            // (what is set in a scene's first frames can be lost to the mixer's own start: it is sent again for a while)
            if (mixer == null || sent.TryGetValue(name, out float was) && was == v && Time.frameCount > fresh) return;
            sent[name] = v;
            mixer.SetFloat(name, v);
        }

        /// <summary>For the checks: what a value of the mixer is now.</summary>
        public static float Value(string name) => mixer != null && mixer.GetFloat(name, out float v) ? v : float.NaN;

        static float Db(float v) => v < 1e-4f ? -80f : 20f * Mathf.Log10(v);
    }
}

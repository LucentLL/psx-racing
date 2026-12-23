using System.IO;
using UnityEngine;
using UnityEngine.Audio;

namespace PSXRacing.EditorTools
{
    /// <summary>The mixer (SoundMix): it is there with every place and value the game asks for, and no sound source is
    /// made that forgets its way into it (it would play past the fader and the limiter).</summary>
    public static partial class LifeSimSelfTest
    {
        static void TestSoundMix()
        {
            var mixer = Resources.Load<AudioMixer>("SoundMix");
            Check(mixer != null, "Resources/SoundMix.mixer is there");
            if (mixer == null) return;
            foreach (var n in new[] { "World", "Cars", "Air", "Music", "Tape", "Level", "Mic" })
                Check(System.Array.Exists(mixer.FindMatchingGroups(""), g => g.name == n), "the mixer has " + n);
            foreach (var v in new[] { "Cars", "Air", "Tape", "Direct", "ToTape", "Rev.Room", "Rev.RoomHF", "Rev.Decay", "Rev.DecayHF", "Rev.Refl", "Rev.ReflDelay",
                                      "Rev.Level", "Rev.Delay", "Rev.Diffusion", "Rev.Density", "Echo.Delay", "Echo.Wet", "Echo.Decay" })
                Check(mixer.GetFloat(v, out _), "the mixer lets the game set " + v);
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing/Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                if (f.Replace('\\', '/').Contains("/Dev/")) continue;
                string s = File.ReadAllText(f);
                int made = Count(s, "AddComponent<AudioSource>("), sent = Count(s, "SoundMix.Route");
                if (made > 0) Check(sent >= made, Path.GetFileName(f) + ": every AudioSource it makes is routed (SoundMix.Route)", made + " made, " + sent + " routed");
            }
        }

        static int Count(string s, string what)
        {
            int n = 0;
            for (int i = s.IndexOf(what, System.StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + 1, System.StringComparison.Ordinal)) n++;
            return n;
        }
    }
}

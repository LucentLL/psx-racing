using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: recordings from the owner's sound packs, where the game had none or a synthesised one: doors, hood
    /// and trunk, the handbrake lever, the filler flap, the wipers, a cooling exhaust, stones, the suspension over a
    /// kerb (all here and in <see cref="RollAudio"/>, the tyres on the road) and the menus (<see cref="UiSounds"/>).
    ///
    /// The packs may be used in games but not handed on and this repo is public, so the clips are not in it:
    /// tools/sound-packs.py takes them from the owner's downloads, cuts them, makes them equally loud and puts them in
    /// Resources/SfxPack (gitignored). A project without them has nothing there: every caller gets a null and plays
    /// what it played before, or nothing.
    /// </summary>
    public static class PackSounds
    {
        public const string Root = "SfxPack/";
        /// <summary>LAB row "packsounds" (live).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PACKSOUNDS") != "0";
        /// <summary>On, and the clips are in this build.</summary>
        public static bool Live => On && Here;

        static bool looked, here;
        /// <summary>Whether this build has the clips at all.</summary>
        public static bool Here { get { if (!looked) { looked = true; here = One("roll_low") != null; } return here; } }

        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, AudioClip[]> sets = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, int> last = new Dictionary<string, int>();
        static uint dice = 1224u;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { looked = false; clips.Clear(); sets.Clear(); last.Clear(); }

        public static AudioClip One(string name)
        {
            if (clips.TryGetValue(name, out var c) && (c != null || ReferenceEquals(c, null))) return c;
            c = Resources.Load<AudioClip>(Root + name);
            return clips[name] = c != null ? c : null;   // (a plain null, so callers may write ?? their old sound)
        }

        /// <summary>All takes of an event: name_1, name_2, ... Empty when there is none.</summary>
        public static AudioClip[] Set(string name)
        {
            if (sets.TryGetValue(name, out var s) && (s.Length == 0 || s[0] != null)) return s;
            var l = new List<AudioClip>();
            for (int i = 1; ; i++) { var c = One(name + "_" + i); if (c == null) break; l.Add(c); }
            return sets[name] = l.ToArray();
        }

        /// <summary>A take of an event, never the same one twice running when there are several; null without the packs.</summary>
        public static AudioClip Pick(string name)
        {
            var s = Set(name);
            if (s.Length == 0) return null;
            if (s.Length == 1) return s[0];
            last.TryGetValue(name, out int was);
            dice = dice * 1664525u + 1013904223u;   // its own: the game's Random is not asked for a sound
            int i = (was + (int)((dice >> 16) % (uint)(s.Length - 1))) % s.Length;   // was = the last one + 1: skips it
            last[name] = i + 1;
            return s[i];
        }

        // ---- a car's own sounds ------------------------------------------------------------------------------

        public static readonly string[] Classes = { "city1", "city2", "city3", "city4", "classic", "luxury" };

        /// <summary>
        /// Which of the six recorded cars a car sounds like: its doors by age and weight. Before 1978 the old one (thin
        /// steel, a long ring); heavy and not cheap the solid one; the light and the early ones the car with the winding
        /// windows; the rest by weight. The same car always has the same doors.
        /// </summary>
        public static string ClassOf(CarSpec s)
        {
            if (s == null) return "city1";
            if (s.modelYear > 0 && s.modelYear < 1978) return "classic";
            if (s.kg >= 1480 && s.price >= 24000) return "luxury";
            if (s.kg < 1000 || s.modelYear < 1985) return "city4";
            return s.kg < 1180 ? "city3" : s.kg < 1330 ? "city1" : "city2";
        }

        public static string ClassOf(CarController c) => ClassOf(c != null ? c.activeSpec : null);

        /// <summary>A part of a car by its class: "open", "shut", "hoodopen", "hoodshut", "trunkopen", "trunkshut", "pull",
        /// "set", "free". The pack has no lever for the old car and no hood for the solid one: the nearest stands in.</summary>
        public static AudioClip Of(string cls, string part)
        {
            var c = Pick(cls + "_" + part);
            if (c == null && cls == "classic") c = Pick("city4_" + part);
            if (c == null && cls == "luxury") c = Pick("city2_" + part);
            return c;
        }

        /// <summary>A door (or a lid) of this car, or null: the old sound then.</summary>
        public static AudioClip Door(CarController c, bool opens) => Live ? Of(ClassOf(c), opens ? "open" : "shut") : null;

        /// <summary>The clips a drive needs, decoded before they are wanted.</summary>
        public static void Warm(string cls)
        {
            foreach (var p in new[] { "open", "shut", "pull", "set", "free" }) Of(cls, p);
            foreach (var p in new[] { "thump", "stones", "wipe" }) Set(p);
        }
    }
}

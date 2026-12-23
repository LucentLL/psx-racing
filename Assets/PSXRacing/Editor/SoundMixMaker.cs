using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Writes Resources/SoundMix.mixer, the game's mixer (see <see cref="SoundMix"/>). The numbers of the sound are in
    /// <see cref="Make"/>; the asset is only their result, so change them here and run it again:
    /// PSX Racing > Sound > Write the mixer, or -executeMethod PSXRacing.EditorTools.SoundMixMaker.Make.
    ///
    ///   Master   [limiter] [volume 0.9]                         one row for everything that is heard
    ///     World  [reverb] [echo] [to the tape] [volume: Direct]  the space the car is in (AcousticSpace)
    ///       Cars [volume: Cars] [band] [bend] [ceiling]          everything the tone chain shapes; Cars is the fader too
    ///     Air    [volume: Air]                                   at the listener: wind, rain, menus. No tone, no space
    ///     Music                                                  its own volume, no fader
    ///     Tape   [straight path] [bend] [volume: Tape]           the camcorder's sound
    ///       Level [to the straight path] [level control]
    ///         Mic [from World] [the microphone's band] [room]
    ///
    /// Inside, 1.0 is what comes out as 0.9: the engine's limiter and its ceiling both stand at 1.
    /// </summary>
    public static class SoundMixMaker
    {
        public const string Path = "Assets/PSXRacing/Resources/SoundMix.mixer";
        const float Top = 0.9f;

        [MenuItem("PSX Racing/Sound/Write the mixer")]
        public static void Make() => Make(Path);

        public static AudioMixer Make(string path)
        {
            var m = new Writer(path);
            // ---- the last stage. The largest value heard so far sets the gain, and is forgotten at the rate of one
            // full level in the fade-in time: nothing passes 1, and the gain comes back slowly. (A race start with music
            // stands 2.5 dB down all the time; at 5 s it moves by 0.2 dB with the drums, at 0.3 s by 0.4.)
            m.First(m.Master, "Normalize", "Fade in time=5000", "Lowest volume=0", "Maximum amp=1");
            m.Volume(m.Master, Db(Top) - 0.05f);          // (measured: a hair over what it says)

            // ---- the cars
            var world = m.Group("World", m.Master);
            var cars = m.Group("Cars", world);
            // OLD's drive is 0.9 tanh(1.3 x). Here: a x / (1 + b |x|), then a flat ceiling at 0.9.
            const float slope = 1.20f / Top, bend = 0.4258f;
            float k = bend / (slope - bend);
            m.Volume(cars, Db(slope - bend), "Cars");
            // 40 Hz: a resonant high pass (Q 1) and a plain one at the same place are one without a bump
            m.Effect(cars, "Highpass", "Cutoff freq=40", "Resonance=1");
            m.Effect(cars, "Highpass Simple", "Cutoff freq=40");
            m.Effect(cars, "Lowpass", "Cutoff freq=11500", "Resonance=1");
            m.Effect(cars, "Distortion", "Level=" + S(k / (2f + k)));
            m.Effect(cars, "Normalize", "Fade in time=0", "Lowest volume=0", "Maximum amp=1");

            // ---- the space: AcousticSpace sets every one of these
            m.First(world, "SFX Reverb", "Dry Level=0", "Room=-10000>Rev.Room", "Room HF=-2600>Rev.RoomHF", "Decay Time=0.9>Rev.Decay",
                "Decay HF Ratio=0.5>Rev.DecayHF", "Reflections=-3200>Rev.Refl", "Reflect Delay=0.02>Rev.ReflDelay", "Reverb=-3600>Rev.Level",
                "Reverb Delay=0.03>Rev.Delay", "Diffusion=50>Rev.Diffusion", "Density=50>Rev.Density", "HF Reference=5000", "Room LF=0", "LF Reference=250");
            m.First(world, "Echo", "Delay=120>Echo.Delay", "Decay=0.3>Echo.Decay", "Max channels=0", "Drymix=1", "Wetmix=0>Echo.Wet");

            var air = m.Group("Air", m.Master); m.Volume(air, Db(1f / Top), "Air");
            var music = m.Group("Music", m.Master); m.Volume(music, Db(1f / Top));

            // ---- the camcorder (CamcorderMic's note)
            var tape = m.Group("Tape", m.Master);
            var level = m.Group("Level", tape);
            var mic = m.Group("Mic", level);
            var ear = m.Effect(mic, "Receive");
            m.Effect(mic, "Highpass Simple", "Cutoff freq=150");
            m.Effect(mic, "Lowpass Simple", "Cutoff freq=6500");      // (one of these is CamcorderMic's two)
            m.Effect(mic, "Echo", "Delay=23", "Decay=0", "Max channels=0", "Drymix=1", "Wetmix=0.16");
            m.Effect(mic, "Echo", "Delay=41", "Decay=0", "Max channels=0", "Drymix=1", "Wetmix=0.09");
            // the level control: ten decibels up while it is quiet, and what is louder held down. OLD's gain never goes
            // under 0.6 (a whole race stands there); the engine's effect has no such floor: a straight path beside it
            const float knee = 0.6f * Top; float tk = knee / (1f - knee);
            var straight = m.First(tape, "Receive");
            m.Send(level, straight, Db(0.28f * (1f - knee)), null, first: true);
            m.First(level, "Duck Volume", "Threshold=-24.6", "Ratio=10", "Attack Time=0.04", "Release Time=0.9", "Knee=3", "Sidechain Mix=0",
                "Make-up Gain=" + S(9.5f + Db(1f - knee)));
            m.First(tape, "Distortion", "Level=" + S(tk / (2f + tk)));
            m.Volume(tape, 0f, "Tape");

            m.Send(world, ear, -80f, "ToTape", first: true);
            m.Volume(world, 0f, "Direct");
            var asset = m.Save();
            Debug.Log("[SoundMix] " + path + " written: " + string.Join(", ", asset.FindMatchingGroups("").Select(g => g.name)));
            return asset;
        }

        static float Db(float x) => 20f * Mathf.Log10(x);
        static string S(float x) => x.ToString("0.#####", CultureInfo.InvariantCulture);

        /// <summary>An AudioMixer asset from code. Unity has no public way to make one: the editor's own classes, by name.</summary>
        public sealed class Writer
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            static Type T(string n) => typeof(EditorWindow).Assembly.GetType("UnityEditor.Audio." + n, true);
            static object Call(object on, string name, params object[] a)
            {
                foreach (var m in (on as Type ?? on.GetType()).GetMethods(All))
                {
                    var p = m.GetParameters();
                    if (m.Name == name && p.Length == a.Length && p.Zip(a, (x, v) => v == null || x.ParameterType.IsInstanceOfType(v)).All(ok => ok)) return m.Invoke(on is Type ? null : on, a);
                }
                throw new MissingMethodException(on.ToString(), name);
            }
            static object Get(object on, string p) => on.GetType().GetProperty(p, All).GetValue(on);

            readonly string path;
            readonly object mixer, snapshot;
            readonly List<(object guid, string name)> open = new List<(object, string)>();
            public readonly object Master;

            public Writer(string path)
            {
                this.path = path;
                AssetDatabase.DeleteAsset(path);
                mixer = Call(T("AudioMixerController"), "CreateMixerControllerAtPath", path);
                Master = Get(mixer, "masterGroup"); snapshot = Get(mixer, "TargetSnapshot");
            }

            public object Group(string name, object parent)
            {
                var g = Call(mixer, "CreateNewGroup", name, false);
                Call(mixer, "AddChildToParent", g, parent);
                return g;
            }

            /// <summary>The group's volume in dB. With a name the game can set it.</summary>
            public void Volume(object group, float db, string name = null)
            {
                Call(group, "SetValueForVolume", mixer, snapshot, db);
                if (name != null) Open(Activator.CreateInstance(T("AudioGroupParameterPath"), group, Call(group, "GetGUIDForVolume")), Call(group, "GetGUIDForVolume"), name);
            }

            /// <summary>An effect after everything the group has. Values as "Name=1"; "Name=1>Handle" lets the game set it.</summary>
            public object Effect(object group, string name, params string[] values) => Put(group, name, false, values);
            /// <summary>An effect right before the group's own volume.</summary>
            public object First(object group, string name, params string[] values) => Put(group, name, true, values);

            object Put(object group, string name, bool first, string[] values)
            {
                var e = Activator.CreateInstance(T("AudioMixerEffectController"), name);
                Call(e, "PreallocateGUIDs");
                AssetDatabase.AddObjectToAsset((Object)e, path);
                ((Object)e).hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
                var row = (Array)Get(group, "effects"); int at = row.Length;
                if (first) for (int i = 0; i < row.Length; i++) if ((string)Get(row.GetValue(i), "effectName") == "Attenuation") at = i;
                Call(group, "InsertEffect", e, at);
                foreach (var v in values)
                {
                    var a = v.Split('=', '>');
                    if (!(bool)HasValue(name, a[0])) throw new ArgumentException(name + " has no " + a[0]);
                    Call(e, "SetValueForParameter", mixer, snapshot, a[0], float.Parse(a[1], CultureInfo.InvariantCulture));
                    if (a.Length > 2) { var id = Call(e, "GetGUIDForParameter", a[0]); Open(Activator.CreateInstance(T("AudioEffectParameterPath"), group, e, id), id, a[2]); }
                }
                return e;
            }

            public void Send(object group, object receive, float db, string name, bool first)
            {
                var e = Put(group, "Send", first, new string[0]);
                e.GetType().GetProperty("sendTarget", All).SetValue(e, receive);
                Call(e, "SetValueForMixLevel", mixer, snapshot, db);
                if (name == null) return;
                var id = Call(e, "GetGUIDForMixLevel"); Open(Activator.CreateInstance(T("AudioEffectParameterPath"), group, e, id), id, name);
            }

            static object HasValue(string effect, string value)
            {
                foreach (var p in (Array)Call(T("MixerEffectDefinitions"), "GetEffectParameters", effect)) if ((string)p.GetType().GetField("name", All).GetValue(p) == value) return true;
                return false;
            }

            void Open(object p, object guid, string name) { Call(mixer, "AddExposedParameter", p); open.Add((guid, name)); }

            public AudioMixer Save()
            {
                var prop = mixer.GetType().GetProperty("exposedParameters", All); var ps = (Array)prop.GetValue(mixer);
                for (int i = 0; i < ps.Length; i++)
                {
                    var p = ps.GetValue(i); var g = p.GetType().GetField("guid", All).GetValue(p);
                    foreach (var o in open) if (o.guid.Equals(g)) { p.GetType().GetField("name", All).SetValue(p, o.name); ps.SetValue(p, i); }
                }
                prop.SetValue(mixer, ps);
                // it must not go to sleep in a quiet moment: a tunnel's tail would be cut off
                var so = new SerializedObject((Object)mixer); so.FindProperty("m_EnableSuspend").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty((Object)mixer); AssetDatabase.SaveAssets(); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                return AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            }
        }
    }
}

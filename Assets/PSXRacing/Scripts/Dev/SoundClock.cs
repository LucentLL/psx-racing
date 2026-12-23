using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// HOW LONG THE SOUND STOOD STILL, in any silent run and without a filter of its own (a C# filter would cause
    /// what is measured, see <see cref="AudioToneChain"/>): PSXRacing.exe -batchmode ... -psx-sound-clock FILE.
    ///
    /// A silent source loops for ever; its place moves with the sound card's mixer. In every frame its place is held
    /// against the wall clock. Late and then caught up again = the mixer waited inside the card's reserve (85 ms):
    /// nothing was heard. Late for good = the card ran out: a hole of that length in everything the game plays.
    /// The place moves in steps of a buffer (21 ms), so the least lateness of every half second is compared: that is
    /// good to about 10 ms at 20 frames a second. Several holes inside one frame are one line here: their sum.
    /// INERT without the argument, and in any run that is not muted (MasterOut).
    /// </summary>
    public sealed class SoundClock : MonoBehaviour
    {
        const float Loop = 20f, Window = 0.5f;
        const double Hole = 0.015;
        const int Looks = 20;

        public static SoundClock Instance { get; private set; }
        /// <summary>Holes so far: how many, their sum and the longest, seconds.</summary>
        public int Holes { get; private set; }
        public double Lost { get; private set; }
        public double Longest { get; private set; }

        sealed class Tally { public double time, lost, longest, held; public int holes, frames, cleanups; public float frame; }
        readonly SortedDictionary<string, Tally> tallies = new SortedDictionary<string, Tally>(StringComparer.Ordinal);
        readonly StringBuilder holes = new StringBuilder();
        string path;
        AudioSource src;
        double t0, seenAt, went, least, floor, windowEnd, writeAt, worstHeld;
        int seenPos, seenGc, gcInWindow, seen;
        Stop stop, stopBefore;
        /// <summary>The frame of a window in which the mixer fell back furthest.</summary>
        struct Stop { public double at, frame, back; public int cleanups; }
        bool begun, floored;

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string to = Arg("-psx-sound-clock");
            if (!string.IsNullOrEmpty(to) && MasterOut.Muted) Begin(to);
        }

        public static SoundClock Begin(string to)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("~SoundClock");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SoundClock>();
            Instance.path = to;
            return Instance;
        }

        void Start()
        {
            int rate = AudioSettings.outputSampleRate;
            var clip = AudioClip.Create("silence", (int)(Loop * rate), 1, rate, false);
            clip.SetData(new float[clip.samples], 0);
            src = gameObject.AddComponent<AudioSource>();
            src.clip = clip; src.loop = true; src.priority = 0; src.spatialBlend = 0f;
            src.ignoreListenerPause = true; src.bypassEffects = src.bypassListenerEffects = src.bypassReverbZones = true;
            src.Play();
        }

        static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

        void LateUpdate()
        {
            if (src == null) return;
            int pos = src.timeSamples; double at = Now;
            if (!begun)
            {
                if (pos <= 0) return;
                begun = true; t0 = seenAt = at; seenPos = pos; seenGc = GC.CollectionCount(0);
                windowEnd = at + Window; least = double.MaxValue; writeAt = at + 5.0;
                return;
            }
            double real = at - seenAt, step = (pos - seenPos) / (double)src.clip.frequency;
            step += Math.Round((real - step) / Loop) * Loop;                 // (a long frame may hold whole loops)
            went += step; seenPos = pos; seenAt = at;
            double late = at - t0 - went;
            least = Math.Min(least, late);
            if (floored) worstHeld = Math.Max(worstHeld, late - floor);
            int gc = GC.CollectionCount(0), more = gc - seenGc; gcInWindow += more; seenGc = gc;
            if (real - step > stop.back) stop = new Stop { at = at - t0, frame = real, back = real - step, cleanups = more };

            string where = (MusicPlayer.Instance != null ? MusicPlayer.Moment.ToString() : "-") + ", " + SceneManager.GetActiveScene().name;
            if (!tallies.TryGetValue(where, out var t)) tallies[where] = t = new Tally();
            t.time += real; t.frames++; t.frame = Mathf.Max(t.frame, (float)real);
            seen++;
            if (at < windowEnd || seen < Looks) return;     // (few looks in it: a place could be a whole buffer old)
            seen = 0;

            t.cleanups += gcInWindow;
            if (floored)
            {
                double lost = least - floor;
                t.held = Math.Max(t.held, worstHeld);
                if (lost > Hole)
                {
                    Holes++; Lost += lost; Longest = Math.Max(Longest, lost);
                    t.holes++; t.lost += lost; t.longest = Math.Max(t.longest, lost);
                    // (a loss at the end of a window shows in the next one)
                    var by = stopBefore.back > stop.back ? stopBefore : stop;
                    string line = $"{by.at,8:0.0} s  {N(lost)} ms lost, {where}, in a frame of {N(by.frame)} ms with {by.cleanups} memory clean-ups ended in it";
                    holes.AppendLine(line);
                    Debug.Log("[SoundClock] " + line.Trim());
                }
            }
            // (the card's clock and the wall clock differ by up to a tenth of a thousandth: the floor follows)
            floor = least; floored = true;
            least = double.MaxValue; worstHeld = 0.0; gcInWindow = 0; stopBefore = stop; stop = default; windowEnd = at + Window;
            if (at >= writeAt) { writeAt = at + 5.0; Write(); }
        }

        static string N(double s) => (s * 1000.0).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>The table: every moment in every scene, then the holes one by one.</summary>
        public string Table()
        {
            var b = new StringBuilder();
            b.AppendLine($"tone chain {(AudioToneChain.Native ? "NEW, no C# filter" : "OLD, C# filter")}; buffer {Buffers()}; {at():0.0} s watched; {Holes} holes, {N(Lost)} ms in all, the longest {N(Longest)} ms; memory clean-ups {GC.CollectionCount(0)}");
            if (SoundMix.On) { var lost = SoundMix.Lost(); b.AppendLine(lost.Length == 0 ? "every source is in the mixer" : "PAST THE MIXER: " + lost); }
            b.AppendLine("moment, scene | seconds | frames | longest frame ms | memory clean-ups | longest wait of the mixer ms | holes | their sum ms | the longest ms");
            foreach (var k in tallies)
                b.AppendLine($"{k.Key} | {k.Value.time:0.0} | {k.Value.frames} | {N(k.Value.frame)} | {k.Value.cleanups} | {N(k.Value.held)} | {k.Value.holes} | {N(k.Value.lost)} | {N(k.Value.longest)}");
            return b.Append(holes).ToString();
            double at() => seenAt - t0;
        }

        static string Buffers() { AudioSettings.GetDSPBufferSize(out int len, out int num); return len + " x " + num + " at " + AudioSettings.outputSampleRate; }

        void Write() { try { if (!string.IsNullOrEmpty(path)) File.WriteAllText(path, Table()); } catch (Exception e) { Debug.LogWarning("[SoundClock] " + e.Message); path = null; } }

        void OnApplicationQuit() => Write();
    }
}

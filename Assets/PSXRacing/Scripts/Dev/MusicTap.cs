using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// What a person would hear of one source of the music, recorded without a speaker. A filter gets the sound
    /// AFTER the source's volume, so the recording is the mix itself. The run is silent because the buffer is emptied
    /// before it goes on (measured at the end of the chain and at the sound card: 0.0000), and the player's volumes
    /// are turned down 30 dB while it records in case that ever failed. (Not further down: the mixer takes a volume
    /// under about 0.0003 for 0.) Everything else of the game is held at zero by MasterOut.
    /// The place in the recording is the sound card's clock; that clock stands still while the listener is paused
    /// though the music plays on, so there the buffers are counted.
    /// </summary>
    public sealed class MusicTap : MonoBehaviour
    {
        public static readonly List<MusicTap> All = new List<MusicTap>();
        const float Quiet = 0.03f;
        /// <summary>How much a source made from now on can hold.</summary>
        public static int Seconds = 900;
        const int Rate = 48000, Blocks = 900 * Rate / 1024 + 16;
        static double t0;
        static long shift, latest;                              // samples the clock stood still
        public float[] line;                                    // stereo; whole numbers would lose a layer at the player's floor
        public readonly long[] at = new long[Blocks];           // place of each buffer, samples
        public readonly long[] wall = new long[Blocks];
        public int blocks, last;
        long prev = long.MinValue;
        volatile bool on = true;
        AudioSource src;

        /// <summary>Record every source the player makes from now on.</summary>
        public static void Begin()
        {
            // only ever in a run whose sound is held at zero anyway
            if (!MasterOut.Muted) { UnityEngine.Debug.LogError("[MusicTap] not a silent run: nothing is recorded"); return; }
            All.Clear();
            shift = latest = 0;
            t0 = AudioSettings.dspTime;
            MusicPlayer.TestScale = Quiet;
            MusicPlayer.Made = Hang;
        }

        public static void End()
        {
            foreach (var t in All) if (t != null) { t.on = false; t.Hush(); }
            MusicPlayer.Made = null;
            // (the volumes stay down: a source made from now on obeys the listener, which is at zero)
        }

        /// <summary>Now, seconds into the recording.</summary>
        public static double Now => latest / (double)Rate;

        public static void Hang(AudioSource s)
        {
            var t = s.gameObject.AddComponent<MusicTap>();
            t.line = new float[Seconds * Rate * 2];
            t.src = s;
            All.Add(t);
        }

        /// <summary>The recorder goes: its source is silenced first.</summary>
        void Hush() { if (src != null) { src.ignoreListenerVolume = false; src.mute = true; } }
        void OnDisable() { Hush(); }

        void OnAudioFilterRead(float[] d, int ch)
        {
            try { if (on && line != null && ch == 2) Keep(d); }
            finally { Array.Clear(d, 0, d.Length); }
        }

        void Keep(float[] d)
        {
            int n = d.Length / 2;
            long clock = (long)Math.Round((AudioSettings.dspTime - t0) * Rate), i = clock + shift;
            if (i <= prev) { i = prev + n; shift = i - clock; }
            prev = i;
            latest = i + n;
            if (blocks < at.Length) { at[blocks] = i; wall[blocks] = Stopwatch.GetTimestamp(); }
            blocks++;
            if (i < 0 || (i + n) * 2 > line.Length) return;
            for (int j = 0; j < n * 2; j++) line[i * 2 + j] = d[j] / Quiet;
            last = (int)(i + n);
        }

        /// <summary>The longest step from one buffer to the next: of its place (a hole in the sound), and of the
        /// wall clock (the mixer standing still: a hole when it is longer than the card's reserve).</summary>
        public void Worst(out double place, out double wait)
        {
            place = wait = 0.0;
            for (int i = 1; i < Math.Min(blocks, at.Length); i++)
            {
                place = Math.Max(place, (at[i] - at[i - 1]) / (double)Rate);
                wait = Math.Max(wait, (wall[i] - wall[i - 1]) / (double)Stopwatch.Frequency);
            }
        }

        public void Save(string path)
        {
            on = false;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                var b = new byte[last * 8];
                Buffer.BlockCopy(line, 0, b, 0, b.Length);
                w.Write(b);
            }
            using (var w = new StreamWriter(path + ".blocks.csv"))
                for (int i = 0; i < Math.Min(blocks, at.Length); i++)
                    w.Write(at[i] + "," + ((wall[i] - wall[0]) / (double)Stopwatch.Frequency).ToString("0.00000") + "\n");
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace PSXRacing
{
#if !UNITY_WEBGL || UNITY_EDITOR
    /// <summary>
    /// WHERE THE SOUND OF A FILE ENDS (12-30: a song with 1.75 s of silence behind it had a hole every time it repeated).
    /// A WAV is read from its end backwards on a worker thread. An MP3 is kept compressed, and such a clip does not hand out its
    /// samples: its last seconds are cut off as a small MP3 of their own and only those are decoded. An OGG is not looked at.
    /// (An MP3's place is counted from its START, by its frames: the length Unity gives one can be seconds too long, and that was a hole too.)
    /// </summary>
    public static class MusicTail
    {
        /// <summary>Seconds of an MP3's end that are looked at. Longer silence is left out up to there.</summary>
        const int Seconds = 12;
        /// <summary>Samples of an MP3 kept after the last one that can be heard: a decoder may be a frame off.</summary>
        const int Keep = 1152;

        static readonly Dictionary<string, int> known = new Dictionary<string, int>();   // file, length, date -> where its sound ends, samples; -1 = not known

        /// <summary>The first sample of <paramref name="clip"/>, read from <paramref name="path"/>, after which nothing is heard; 0 = not known.</summary>
        public static IEnumerator SoundEnd(string path, AudioClip clip, Action<int> got)
        {
            var info = new FileInfo(path);
            string key = path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            if (!known.TryGetValue(key, out int end))
            {
                end = -1;
                if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    var job = Task.Run(() => Wav(path));
                    while (!job.IsCompleted) yield return null;
                    end = job.IsFaulted ? -1 : job.Result;
                }
                else if (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) yield return Mp3(path, x => end = x);
                known[key] = end;
            }
            got(Mathf.Clamp(end, 0, clip.samples));
        }

        /// <summary>Where the sound of a WAV ends; -1 = it could not be read.</summary>
        static int Wav(string path)
        {
            const int Block = 1 << 15;
            using (var w = MusicWav.Open(path))
            {
                if (w.error != null) return -1;
                var b = new float[Block * 2];
                for (int end = w.samples; end > 0; end -= Block)
                {
                    int at = Math.Max(0, end - Block), n = w.Read(at, b, end - at);
                    int last = Last(b, n, 2);
                    if (last >= 0) return at + last + 1;
                }
                return 0;
            }
        }

        static int Last(float[] b, int samples, int channels)
        {
            for (int i = samples * channels - 1; i >= 0; i--)
                if (Math.Abs(b[i]) > MusicCheck.Silence) return i / channels;
            return -1;
        }

        static IEnumerator Mp3(string path, Action<int> got)
        {
            string part = Path.Combine(Application.temporaryCachePath, "music_end_" + Guid.NewGuid().ToString("N") + ".mp3");
            int before = 0, held = 0, end = -1; string why = null;
            // (two forms: with the file's own first frame, its numbers put right; and without it, should the game not read the first)
            for (int form = 0; form < 2 && end < 0; form++)
            {
                bool whole = form == 0;
                var job = Task.Run(() => CutMp3(path, part, whole, out before, out held));
                while (!job.IsCompleted) yield return null;
                why = job.IsFaulted ? job.Exception.GetBaseException().Message : job.Result ? null : "not an MP3 that can be cut";
                if (why != null) break;
                AudioClip c = null;
                yield return MusicLibrary.FromFile(part, (x, err) => { c = x; why = err; }, false);
                if (c != null)
                {
                    var b = new float[c.samples * c.channels];
                    int last = c.GetData(b, 0) ? Last(b, c.samples, c.channels) : -2;
                    // (sound up to the last sample of a clip that came out too short: the end was not seen)
                    if (last == -2 || c.samples < held - 3 * 1152 && last > c.samples - 3 * 1152) why = "its end does not decode (" + c.samples + " of " + held + " samples)";
                    else end = last < 0 ? 0 : before + last + 1 + Keep;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(c); else UnityEngine.Object.DestroyImmediate(c);
                }
            }
            try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (why != null) Debug.Log("[Music] where the sound of " + Path.GetFileName(path) + " ends is not known: " + why);
            got(end);
        }

        static readonly int[] Rates1 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
        static readonly int[] Rates2 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };

        /// <summary>One frame of an MP3 at <paramref name="i"/>: its length in bytes, 0 = there is none.</summary>
        static int Frame(byte[] d, int i, out int samples, out int rate)
        {
            samples = rate = 0;
            if (i < 0 || i + 4 > d.Length || d[i] != 0xFF || (d[i + 1] & 0xE0) != 0xE0) return 0;
            int ver = d[i + 1] >> 3 & 3, layer = d[i + 1] >> 1 & 3, br = d[i + 2] >> 4, sr = d[i + 2] >> 2 & 3;
            if (ver == 1 || layer != 1 || br == 0 || br == 15 || sr == 3) return 0;
            rate = new[] { 44100, 48000, 32000 }[sr] >> (ver == 3 ? 0 : ver == 2 ? 1 : 2);
            samples = ver == 3 ? 1152 : 576;
            return samples / 8 * (ver == 3 ? Rates1 : Rates2)[br] * 1000 / rate + (d[i + 2] >> 1 & 1);
        }

        /// <summary>The last seconds of an MP3 as a file of their own, with a first frame that says how many there are.
        /// <paramref name="before"/>: the samples of sound before them, <paramref name="held"/>: those in it.</summary>
        static bool CutMp3(string path, string to, bool whole, out int before, out int held)
        {
            before = held = 0;
            byte[] d = File.ReadAllBytes(path);
            int i = 0;
            if (d.Length > 10 && d[0] == 'I' && d[1] == 'D' && d[2] == '3') i = 10 + ((d[6] & 127) << 21 | (d[7] & 127) << 14 | (d[8] & 127) << 7 | d[9] & 127);
            while (i < d.Length - 4 && i < (1 << 20) && Frame(d, i, out _, out _) == 0) i++;
            var at = new List<int>();
            int per = 0, rate = 0, head = i;
            for (; ; )
            {
                int n = Frame(d, i, out int s, out int r);
                if (n <= 0 || i + n > d.Length) break;
                if (at.Count == 0) { per = s; rate = r; }
                at.Add(i);
                i += n;
            }
            if (at.Count < 50) return false;
            int keep = Math.Min(at.Count - 2, Seconds * rate / per), from = at[at.Count - keep], end = i;
            int first = at[1] - at[0], info = Find(d, head, first, "Xing"), len = end - from;
            if (info < 0) info = Find(d, head, first, "Info");
            using (var f = File.Create(to))
            {
                if (whole && info >= 0 && info + 16 <= first)
                {
                    // everything before the sound as it is, with the number of frames and bytes that follow now
                    var x = new byte[at[1]];
                    Buffer.BlockCopy(d, 0, x, 0, x.Length);
                    int p = head + info + 8;
                    void Put(int v) { x[p] = (byte)(v >> 24); x[p + 1] = (byte)(v >> 16); x[p + 2] = (byte)(v >> 8); x[p + 3] = (byte)v; p += 4; }
                    int has = d[head + info + 7];
                    if ((has & 1) != 0) Put(keep + 1);
                    if ((has & 2) != 0) Put(len + first + at[at.Count - keep + 1] - from);
                    f.Write(x, 0, x.Length);
                }
                // One silent frame before the sound (a frame's head and nothing in it): a frame may lean on the bytes of the one before,
                // and the game refuses a file whose first frame does. That is what an MP3 of changing bit rate came to.
                var still = new byte[at[at.Count - keep + 1] - from];
                Buffer.BlockCopy(d, from, still, 0, 4);
                still[1] |= 1;
                f.Write(still, 0, still.Length);
                f.Write(d, from, len);
            }
            held = (keep + 1) * per; before = (at.Count - keep - (info >= 0 ? 1 : 0) - 1) * per;
            return true;
        }

        static int Find(byte[] d, int at, int len, string s)
        {
            for (int i = 4; i + 4 <= len && at + i + 4 <= d.Length; i++)
                if (d[at + i] == s[0] && d[at + i + 1] == s[1] && d[at + i + 2] == s[2] && d[at + i + 3] == s[3]) return i;
            return -1;
        }
    }
#endif
}

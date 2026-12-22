using System;
using System.IO;

namespace PSXRacing
{
    /// <summary>
    /// A WAV file read in pieces: 16, 24 and 32 bit whole numbers and 32 bit float, one or more channels
    /// (a third channel and up is left out). No Unity in it: the game's own folder (MusicLibrary) reads it on a
    /// worker thread, the editor's importer and the check (MusicCheck) use the same code.
    /// </summary>
    public sealed class MusicWav : IDisposable
    {
        public string path;
        public int rate, channels, bits;
        public bool isFloat;
        /// <summary>Samples per channel.</summary>
        public int samples;
        /// <summary>Why the file cannot be read; null when it can.</summary>
        public string error;

        FileStream fs;
        long dataAt;
        int frame;
        byte[] buf = new byte[0];

        public static MusicWav Open(string path)
        {
            var w = new MusicWav { path = path };
            try { w.Head(); }
            catch (Exception e) { w.error = e.GetType().Name + ": " + e.Message; }
            if (w.error != null) w.Dispose();
            return w;
        }

        void Head()
        {
            fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            var h = new byte[12];
            if (!Fill(h, 12) || !Tag(h, 0, "RIFF") || !Tag(h, 8, "WAVE"))
            {
                error = Tag(h, 0, "RF64") ? "an RF64 file (longer than 4 GB): export a normal WAV" : "not a WAV file inside, whatever its name says";
                return;
            }
            bool fmt = false;
            var c = new byte[8];
            while (fs.Position + 8 <= fs.Length && Fill(c, 8))
            {
                long size = BitConverter.ToUInt32(c, 4);
                long next = fs.Position + size + (size & 1);
                if (Tag(c, 0, "fmt "))
                {
                    var f = new byte[Math.Min(size, 40)];
                    if (f.Length < 16 || !Fill(f, f.Length)) { error = "the file's format part is damaged"; return; }
                    int kind = BitConverter.ToUInt16(f, 0);
                    if (kind == 0xFFFE && f.Length >= 26) kind = BitConverter.ToUInt16(f, 24);
                    channels = BitConverter.ToUInt16(f, 2);
                    rate = BitConverter.ToInt32(f, 4);
                    bits = BitConverter.ToUInt16(f, 14);
                    isFloat = kind == 3;
                    bool ok = kind == 1 && (bits == 16 || bits == 24 || bits == 32) || kind == 3 && bits == 32;
                    if (!ok) { error = "a WAV of a kind the game does not read (" + (kind == 3 ? "float " : kind == 1 ? "" : "code " + kind + ", ") + bits + " bit): export 24-bit"; return; }
                    if (channels < 1 || rate < 8000) { error = "the file's format part is damaged"; return; }
                    frame = channels * bits / 8;
                    fmt = true;
                }
                else if (Tag(c, 0, "data"))
                {
                    if (!fmt) { error = "the file's format part is missing"; return; }
                    dataAt = fs.Position;
                    long bytes = Math.Min(size, fs.Length - dataAt);   // a DAW that crashed leaves a wrong size
                    samples = (int)(bytes / frame);
                    if (samples <= 0) error = "the file is empty";
                    return;
                }
                if (next > fs.Length) break;
                fs.Position = next;
            }
            error = "no sound in the file";
        }

        static bool Tag(byte[] b, int at, string s)
        {
            for (int i = 0; i < 4; i++) if (b[at + i] != (byte)s[i]) return false;
            return true;
        }

        bool Fill(byte[] b, int n)
        {
            int got = 0;
            while (got < n)
            {
                int r = fs.Read(b, got, n - got);
                if (r <= 0) return false;
                got += r;
            }
            return true;
        }

        /// <summary>Stereo pairs from sample <paramref name="at"/> into <paramref name="to"/> (a mono file goes to
        /// both sides). Returns how many samples were read; the rest is zero.</summary>
        public int Read(int at, float[] to, int count)
        {
            int n = Math.Max(0, Math.Min(count, samples - at));
            if (n > 0)
            {
                int need = n * frame;
                if (buf.Length < need) buf = new byte[need];
                fs.Position = dataAt + (long)at * frame;
                if (!Fill(buf, need)) n = 0;
            }
            int step = bits / 8;
            for (int i = 0; i < n; i++)
            {
                int o = i * frame;
                float l = One(o);
                to[i * 2] = l;
                to[i * 2 + 1] = channels > 1 ? One(o + step) : l;
            }
            for (int i = n * 2; i < count * 2; i++) to[i] = 0f;
            return n;
        }

        float One(int o)
        {
            if (isFloat) return BitConverter.ToSingle(buf, o);
            if (bits == 16) return (short)(buf[o] | buf[o + 1] << 8) / 32768f;
            if (bits == 24) return ((buf[o] << 8 | buf[o + 1] << 16 | buf[o + 2] << 24) >> 8) / 8388608f;
            return BitConverter.ToInt32(buf, o) / 2147483648f;
        }

        public void Dispose() { fs?.Dispose(); fs = null; }
    }
}

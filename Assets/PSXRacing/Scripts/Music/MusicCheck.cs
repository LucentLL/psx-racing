using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PSXRacing
{
    /// <summary>
    /// IS THIS TRACK RIGHT FOR THE GAME? The files of one track measured against what the two-level idea needs:
    /// the same length to the sample, the same rate, the ambient part of FULL lying exactly on AMBIENT, a clean
    /// loop, no clipping, a whole number of bars. One answer per track in words the musician can act on.
    /// Pure (no Unity): the same code runs in the game for the Music folder beside the exe (on a worker thread,
    /// result in Music\CHECK.txt) and in the editor's importer (Editor/MusicImport).
    /// </summary>
    public static class MusicCheck
    {
        public enum Verdict { Ok, Warnings, NotUsable }

        public sealed class File
        {
            public MusicLayer layer;
            public string name;
            public int samples, rate, bits, channels;
            public float peak;          // 0..1 and over
            public int clipped;         // samples in runs of three and more at full scale
            public double lufs = double.NaN;
            public double silentHead, silentTail;   // seconds
            public double fadeHead, fadeTail;       // dB the first and the last 0.3 s lie under the file's middle level
            public double seam;         // the loop's jump against the file's own steps
            public string error;
        }

        public sealed class Report
        {
            public string id, title;
            public Verdict verdict;
            public readonly List<File> files = new List<File>();
            public readonly List<string> fixes = new List<string>();     // the game cannot play it as it is
            public readonly List<string> warnings = new List<string>();   // it plays; something will be heard
            public readonly List<string> good = new List<string>();
            /// <summary>Worth knowing, nothing wrong.</summary>
            public readonly List<string> notes = new List<string>();
            /// <summary>Samples the FULL file's ambient part lies after AMBIENT (int.MinValue: not measured).</summary>
            public int lag = int.MinValue;
            /// <summary>The loudest layer's loudness: what the game levels tracks by.</summary>
            public double loudest = double.NaN;

            public string Word => verdict == Verdict.Ok ? "OK" : verdict == Verdict.Warnings ? "PLAYS, BUT LOOK AT THIS" : "NOT USABLE";

            /// <summary>The game tried, and it did not work (MP3 and OGG files are not opened by this check).</summary>
            public void CouldNotPlay(string why)
            {
                fixes.Insert(0, "the game could not play it on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ": " + why + ".");
                verdict = Verdict.NotUsable;
            }

            public string Text()
            {
                var sb = new StringBuilder();
                sb.Append(id).Append("   ").Append(Word).Append("\r\n");
                foreach (var f in fixes) sb.Append("   FIX:  ").Append(f).Append("\r\n");
                foreach (var w in warnings) sb.Append("   LOOK: ").Append(w).Append("\r\n");
                foreach (var g in good) sb.Append("   ok    ").Append(g).Append("\r\n");
                foreach (var n in notes) sb.Append("   note: ").Append(n).Append("\r\n");
                foreach (var f in files)
                    sb.Append("         ").Append(f.name).Append(": ").Append(f.error ?? string.Format(CultureInfo.InvariantCulture,
                        "{0} at {1} samples, {2:0.0##} kHz, {3}, peak {4}, loudness {5}",
                        Time(f.samples / (double)Math.Max(1, f.rate)), f.samples, f.rate / 1000.0,
                        f.bits > 0 ? f.bits + " bit " + (f.channels == 1 ? "mono" : "stereo") : "compressed",
                        Db(f.peak), double.IsNaN(f.lufs) ? "-" : f.lufs.ToString("0.0", CultureInfo.InvariantCulture) + " LUFS")).Append("\r\n");
                return sb.ToString();
            }
        }

        static string Time(double s) => ((int)s / 60) + ":" + (s % 60.0).ToString("00.0", CultureInfo.InvariantCulture);
        static string Db(float peak) => peak <= 1e-6f ? "silent" : (20.0 * Math.Log10(peak)).ToString("0.0", CultureInfo.InvariantCulture) + " dB";
        static string N(double v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);

        /// <summary>Quieter than this is silence at the ends (-66 dB).</summary>
        public const float Silence = 0.0005f;

        /// <summary>Whole-file check of a track's WAV files. <paramref name="paths"/>: layer -> file.</summary>
        public static Report Run(MusicTrack t, Dictionary<MusicLayer, string> paths)
        {
            var r = new Report { id = t.id, title = t.ShownTitle };
            var wavs = new Dictionary<MusicLayer, MusicWav>();
            try
            {
                foreach (var kv in paths)
                {
                    var f = new File { layer = kv.Key, name = System.IO.Path.GetFileName(kv.Value) };
                    r.files.Add(f);
                    if (!kv.Value.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) { f.error = "not measured (only WAV files are)"; continue; }
                    var w = MusicWav.Open(kv.Value);
                    if (w.error != null) { f.error = w.error; r.fixes.Add(f.name + ": " + w.error + "."); continue; }
                    wavs[kv.Key] = w;
                    f.samples = w.samples; f.rate = w.rate; f.bits = w.bits; f.channels = w.channels;
                    Measure(w, f, t);
                }
                Judge(t, r, paths);
                Line(t, r, wavs);
            }
            catch (Exception e) { r.warnings.Add("the check itself stopped: " + e.Message); }
            finally { foreach (var w in wavs.Values) w.Dispose(); }
            r.verdict = r.fixes.Count > 0 ? Verdict.NotUsable : r.warnings.Count > 0 ? Verdict.Warnings : Verdict.Ok;
            return r;
        }

        static File Of(Report r, MusicLayer l)
        {
            foreach (var f in r.files) if (f.layer == l && f.samples > 0) return f;
            return null;
        }

        static void Judge(MusicTrack t, Report r, Dictionary<MusicLayer, string> paths)
        {
            bool hasA = paths.ContainsKey(MusicLayer.Ambient), hasF = paths.ContainsKey(MusicLayer.Full), hasD = paths.ContainsKey(MusicLayer.Dnb);
            bool one = !hasA || !hasF && !hasD;
            if (!hasA && !hasF) r.fixes.Add("only the drums are here: there is no " + t.id + "_AMBIENT file to lay them over.");
            else if (one)
                r.good.Add("a track of one level: it plays the same in menus and in races. (For drums that come in with the race: two files, equally long, Name_AMBIENT and Name_FULL.)");
            else if (hasF && hasD)
                r.notes.Add(t.use == MusicLayer.Full ? "the game plays AMBIENT and FULL, as " + t.id + ".txt asks; DNB is not needed."
                                                     : "the game plays AMBIENT and DNB; FULL is only compared with them.");
            Mp3(t, r, paths, one);
            var a = Of(r, MusicLayer.Ambient) ?? (one ? Of(r, MusicLayer.Full) : null);
            bool same = true, any = false;
            foreach (var f in r.files)
            {
                if (f.samples <= 0) continue;
                if (f != a && a != null)
                {
                    any = true;
                    if (f.rate != a.rate) { same = false; r.fixes.Add(f.name + " is " + N(f.rate / 1000.0, "0.0##") + " kHz and " + a.name + " " + N(a.rate / 1000.0, "0.0##") + " kHz: export both at 48 kHz."); }
                    else if (f.samples != a.samples)
                    {
                        same = false;
                        int d = f.samples - a.samples;
                        string say = f.name + " is " + Math.Abs(d) + " samples (" + N(Math.Abs(d) * 1000.0 / f.rate) + " ms) " + (d > 0 ? "longer" : "shorter") + " than " + a.name;
                        if (Math.Abs(d) > a.rate / 2) r.fixes.Add(say + ": the two are not the same piece of time. Export both from the same start to the same end.");
                        else r.warnings.Add(say + ". The game cuts both at the shorter one, so the loop may click: export again with the same length.");
                    }
                }
                if (f.rate != 48000 && f.rate != 44100) r.warnings.Add(f.name + " is " + N(f.rate / 1000.0, "0.0##") + " kHz; 48 kHz was asked for.");
                if (f.clipped > 0) r.warnings.Add(f.name + " is clipped in " + f.clipped + " places (flat tops at full scale): turn the master down, peaks at -1 dB.");
                else if (f.peak > 0.945f) r.warnings.Add(f.name + " peaks at " + Db(f.peak) + "; -1 dB or lower was asked for.");
                if (f.peak < 0.01f) r.fixes.Add(f.name + " is silent.");
                bool stem = f.layer == MusicLayer.Dnb;   // drums alone may well start or end on a rest
                if (!stem && f.silentHead > 0.01) r.warnings.Add(f.name + " starts with " + N(f.silentHead * 1000.0, "0") + " ms of silence: a hole every time it repeats" + (f.silentHead < 0.08 ? " (typical of a file that was once an MP3)." : "."));
                if (!stem && f.silentTail > 0.01) r.warnings.Add(f.name + " ends with " + N(f.silentTail * 1000.0, "0") + " ms of silence: the game leaves it out when the track repeats. Better still, the tails of the end run over into the start.");
                if (!stem && f.fadeHead > 15.0 && f.silentHead <= 0.01) r.warnings.Add(f.name + " seems to fade in at its start: it sinks away every time it repeats. No fades, the end runs straight into the start.");
                if (!stem && f.fadeTail > 15.0 && f.silentTail < 0.05) r.warnings.Add(f.name + " seems to fade out at its end: it sinks away every time it repeats. No fades, the end runs straight into the start.");
                if (f.seam > 12.0) r.warnings.Add(f.name + ": the end does not run into the start (a step " + N(f.seam, "0") + " times the sound's own): a click may be heard where it repeats.");
            }
            if (any && same) r.good.Add("same length to the sample, same rate");

            // loudness
            var full = Of(r, MusicLayer.Full);
            var dnb = Of(r, MusicLayer.Dnb);
            foreach (var f in r.files) if (!double.IsNaN(f.lufs) && (double.IsNaN(r.loudest) || f.lufs > r.loudest)) r.loudest = f.lufs;
            if (a != null && full != null && full != a && !double.IsNaN(a.lufs) && !double.IsNaN(full.lufs))
            {
                double d = full.lufs - a.lufs;
                if (d < 0.5) r.warnings.Add("FULL is not louder than AMBIENT (" + N(d, "+0.0;-0.0") + " dB): the drums will hardly lift the race.");
                else if (d > 16.0) r.warnings.Add("FULL is " + N(d) + " dB louder than AMBIENT: menus will sound very quiet beside races.");
                else r.good.Add("FULL is " + N(d) + " dB louder than AMBIENT");
            }
            if (a != null && dnb != null && full == null && !double.IsNaN(a.lufs) && !double.IsNaN(dnb.lufs))
                r.good.Add("the drums are " + N(dnb.lufs - a.lufs, "+0.0;-0.0") + " dB against AMBIENT");

            // bars
            if (!one && t.bpm <= 0f) r.warnings.Add("no BPM in " + t.id + ".txt: the drums come in at once instead of on a bar line.");
            if (a != null && t.bpm > 0f)
            {
                t.LoopSamples(a.samples, a.rate, out int from, out int to);
                double bars = (to - from) / (double)a.rate / t.BarSeconds;
                double off = Math.Abs(bars - Math.Round(bars)) * t.BarSeconds;
                if (off > 0.012) r.warnings.Add("the loop is " + N(bars, "0.00") + " bars at " + N(t.bpm, "0.##") + " BPM, not a whole number: the BPM in " + t.id + ".txt or the cut of the files is wrong.");
                else r.good.Add(N(Math.Round(bars), "0") + " bars at " + N(t.bpm, "0.##") + " BPM");
            }
            foreach (var n in t.notes) r.warnings.Add(t.id + ".txt: " + n);
        }

        /// <summary>What an MP3 is not good for, and what this check does not know of a file that is no WAV.</summary>
        static void Mp3(MusicTrack t, Report r, Dictionary<MusicLayer, string> paths, bool one)
        {
            string mp3 = null;
            bool unknown = false;
            foreach (var f in paths.Values)
            {
                if (f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) mp3 = System.IO.Path.GetFileName(f);
                unknown |= !f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
            }
            if (mp3 != null && !one) r.warnings.Add(mp3 + " is an MP3: " + Mp3Gap);
            else if (mp3 != null) r.notes.Add("an MP3 has a short gap at its start: it may be heard where the track repeats. A WAV has none.");
            if (unknown) r.notes.Add("how loud it is was not measured (only WAV files are). Too loud or too quiet beside the others: write  volume = -3  or  volume = +3  in " + t.id + ".txt.");
        }

        public const string Mp3Gap = "MP3 adds a short gap at the start, so the two levels may not lie on each other. WAV is better.";

        // ================= measuring =================

        static void Measure(MusicWav w, File f, MusicTrack t)
        {
            const int Block = 1 << 15;
            var b = new float[Block * 2];
            var k = new KWeight(w.rate);
            var gate = new List<double>();
            int hop = w.rate / 10, inHop = 0;       // 100 ms steps, 400 ms windows (BS.1770)
            double acc = 0.0;
            var hops = new List<double>();
            int runL = 0, runR = 0, firstLoud = -1, lastLoud = -1;
            double stepSum = 0.0; long stepN = 0;
            float pl = 0f, pr = 0f;
            t.LoopSamples(w.samples, w.rate, out int from, out int to);
            float sL = 0f, sR = 0f, eL = 0f, eR = 0f;
            for (int at = 0; at < w.samples; at += Block)
            {
                int n = w.Read(at, b, Block);
                if (n <= 0) break;
                for (int i = 0; i < n; i++)
                {
                    float l = b[i * 2], r = b[i * 2 + 1];
                    float al = Math.Abs(l), ar = Math.Abs(r), m = al > ar ? al : ar;
                    if (m > f.peak) f.peak = m;
                    if (al >= 0.9999f) { if (++runL == 3) f.clipped++; } else runL = 0;
                    if (ar >= 0.9999f) { if (++runR == 3) f.clipped++; } else runR = 0;
                    int s = at + i;
                    if (m > Silence) { if (firstLoud < 0) firstLoud = s; lastLoud = s; }
                    if (s > 0) { stepSum += (l - pl) * (l - pl) + (r - pr) * (r - pr); stepN++; }
                    pl = l; pr = r;
                    if (s == from) { sL = l; sR = r; }
                    if (s == to - 1) { eL = l; eR = r; }
                    acc += k.Next(l, r);
                    if (++inHop == hop) { hops.Add(acc); acc = 0.0; inHop = 0; }
                }
            }
            f.silentHead = (firstLoud < 0 ? w.samples : firstLoud) / (double)w.rate;
            f.silentTail = (firstLoud < 0 ? w.samples : w.samples - 1 - lastLoud) / (double)w.rate;
            double rms = Math.Sqrt(stepSum / Math.Max(1, stepN));
            double jump = Math.Sqrt((sL - eL) * (double)(sL - eL) + (sR - eR) * (double)(sR - eR));
            f.seam = rms > 1e-7 && jump > 0.004 ? jump / rms : 0.0;
            for (int i = 3; i < hops.Count; i++) gate.Add((hops[i] + hops[i - 1] + hops[i - 2] + hops[i - 3]) / (4.0 * hop));
            f.lufs = Gated(gate);
            if (hops.Count > 40)
            {
                var mid = new List<double>(hops);
                mid.Sort();
                double m = mid[mid.Count / 2] + 1e-12;
                int z = hops.Count - 1;
                f.fadeHead = 10.0 * Math.Log10(m / ((hops[0] + hops[1] + hops[2]) / 3.0 + 1e-12));
                f.fadeTail = 10.0 * Math.Log10(m / ((hops[z] + hops[z - 1] + hops[z - 2]) / 3.0 + 1e-12));
            }
        }

        static double Lufs(double z) => z <= 0.0 ? double.NegativeInfinity : -0.691 + 10.0 * Math.Log10(z);

        static double Gated(List<double> z)
        {
            double sum = 0.0; int n = 0;
            foreach (var v in z) if (Lufs(v) > -70.0) { sum += v; n++; }
            if (n == 0) return double.NaN;
            double rel = Lufs(sum / n) - 10.0;
            sum = 0.0; n = 0;
            foreach (var v in z) if (Lufs(v) > rel) { sum += v; n++; }
            return n == 0 ? double.NaN : Lufs(sum / n);
        }

        /// <summary>The ear's weighting of BS.1770 (a high shelf, then a high pass), for any rate.</summary>
        sealed class KWeight
        {
            readonly double b0, b1, b2, a1, a2, c1, c2;
            readonly double[] s = new double[8];
            public KWeight(double rate)
            {
                double f0 = 1681.974450955533, g = 3.999843853973347, q = 0.7071752369554196;
                double k = Math.Tan(Math.PI * f0 / rate), vh = Math.Pow(10.0, g / 20.0), vb = Math.Pow(vh, 0.4996667741545416);
                double a0 = 1.0 + k / q + k * k;
                b0 = (vh + vb * k / q + k * k) / a0; b1 = 2.0 * (k * k - vh) / a0; b2 = (vh - vb * k / q + k * k) / a0;
                a1 = 2.0 * (k * k - 1.0) / a0; a2 = (1.0 - k / q + k * k) / a0;
                f0 = 38.13547087602444; q = 0.5003270373238773; k = Math.Tan(Math.PI * f0 / rate);
                double d0 = 1.0 + k / q + k * k;
                c1 = 2.0 * (k * k - 1.0) / d0; c2 = (1.0 - k / q + k * k) / d0;
            }
            public double Next(double l, double r) => One(l, 0) + One(r, 4);
            double One(double x, int o)
            {
                // direct form 2 transposed, both stages
                double y = b0 * x + s[o]; s[o] = b1 * x - a1 * y + s[o + 1]; s[o + 1] = b2 * x - a2 * y;
                double z = y + s[o + 2]; s[o + 2] = -2.0 * y - c1 * z + s[o + 3]; s[o + 3] = y - c2 * z;
                return z * z;
            }
        }

        // ================= do the layers lie on each other? =================

        /// <summary>
        /// The ambient part is in AMBIENT and in FULL. Correlating the two over a few long windows finds where it
        /// lies: anything but 0 samples means FULL was exported from another start, and the ambience would jump at
        /// every fade. With a DNB file, AMBIENT + DNB is compared with FULL as well.
        /// </summary>
        static void Line(MusicTrack t, Report r, Dictionary<MusicLayer, MusicWav> wavs)
        {
            if (!wavs.TryGetValue(MusicLayer.Ambient, out var a) || !wavs.TryGetValue(MusicLayer.Full, out var f) || a.rate != f.rate) return;
            const int Log = 17, Len = 1 << Log, Span = Len / 2;
            int n = Math.Min(a.samples, f.samples);
            if (n < Len) return;
            var ab = new float[Len * 2]; var fb = new float[Len * 2];
            var re = new double[Len]; var im = new double[Len]; var sum = new double[Len];
            int windows = 6, used = 0;
            for (int w = 0; w < windows; w++)
            {
                int at = (int)((n - Len) * (long)w / Math.Max(1, windows - 1));
                a.Read(at, ab, Len); f.Read(at, fb, Len);
                double e = 0.0;
                for (int i = 0; i < Len; i++)
                {
                    // half the window of FULL against a whole one of AMBIENT: no wrap inside the span looked at
                    double av = ab[i * 2] + ab[i * 2 + 1], fv = i >= Len / 4 && i < Len / 4 + Span ? fb[i * 2] + fb[i * 2 + 1] : 0.0;
                    re[i] = av; im[i] = fv; e += av * av;
                }
                if (e < 1e-3) continue;
                used++;
                // two real signals in one transform; the cross spectrum whitened a little so that a drone does not win
                Fft(re, im, Log, false);
                var cr = new double[Len]; var ci = new double[Len];
                for (int i = 0; i < Len; i++)
                {
                    int j = (Len - i) & (Len - 1);
                    double ar = 0.5 * (re[i] + re[j]), ai = 0.5 * (im[i] - im[j]);
                    double br = 0.5 * (im[i] + im[j]), bi = 0.5 * (re[j] - re[i]);
                    double xr = ar * br + ai * bi, xi = ar * bi - ai * br;      // conj(A) * B
                    double mag = Math.Pow(xr * xr + xi * xi, 0.35) + 1e-9;
                    cr[i] = xr / mag; ci[i] = xi / mag;
                }
                Fft(cr, ci, Log, true);
                for (int i = 0; i < Len; i++) sum[i] += cr[i];
            }
            if (used == 0) return;
            int best = 0; double top = double.MinValue, rms = 0.0;
            for (int i = 0; i < Len; i++)
            {
                int lag = i < Len / 2 ? i : i - Len;
                if (lag < -Len / 4 || lag > Len / 4) continue;
                rms += sum[i] * sum[i];
                if (sum[i] > top) { top = sum[i]; best = lag; }
            }
            rms = Math.Sqrt(rms / (Len / 2));
            if (top < rms * 8.0) { r.warnings.Add("the ambient part could not be found again in FULL: are these the same piece?"); return; }
            r.lag = best;
            if (best == 0) r.good.Add("the ambient part of FULL lies exactly on AMBIENT");
            else if (Math.Abs(best) <= 2) r.good.Add("the ambient part of FULL lies on AMBIENT (" + best + " samples off: not heard)");
            else r.warnings.Add("the ambient part of FULL comes " + Math.Abs(best) + " samples (" + N(Math.Abs(best) * 1000.0 / a.rate) + " ms) " + (best > 0 ? "after" : "before") +
                                " AMBIENT: the ambience jumps when the drums come in. Export both from the same start.");
            if (Math.Abs(best) <= 2)
            {
                double g = 20.0 * Math.Log10(Math.Max(1e-3, Inside(a, f, n)));
                if (Math.Abs(g) > 1.5)
                    r.warnings.Add("the ambient part inside FULL is about " + N(Math.Abs(g)) + " dB " + (g < 0 ? "quieter" : "louder") + " than AMBIENT: the ambience " + (g < 0 ? "sinks" : "swells") +
                                   " when the drums come in. Same level in both files, or send the DNB file.");
            }
            if (wavs.TryGetValue(MusicLayer.Dnb, out var d) && d.rate == a.rate && best == 0)
            {
                var db = new float[Len * 2];
                double diff = 0.0, all = 0.0;
                for (int w = 0; w < windows; w++)
                {
                    int at = (int)((Math.Min(n, d.samples) - Len) * (long)w / Math.Max(1, windows - 1));
                    if (at < 0) return;
                    a.Read(at, ab, Len); f.Read(at, fb, Len); d.Read(at, db, Len);
                    for (int i = 0; i < Len * 2; i++) { double x = fb[i] - ab[i] - db[i]; diff += x * x; all += (double)fb[i] * fb[i]; }
                }
                double dbs = 10.0 * Math.Log10(Math.Max(1e-12, diff) / Math.Max(1e-12, all));
                if (dbs < -20.0) r.good.Add("AMBIENT + DNB is FULL (what is left over is " + N(dbs, "0") + " dB)");
                else r.warnings.Add("AMBIENT + DNB does not add up to FULL (what is left over is " + N(dbs, "0") + " dB): the game plays AMBIENT + DNB; put  use = full  in " + t.id + ".txt to hear FULL as it was mastered.");
            }
        }

        /// <summary>How loud AMBIENT is inside FULL (1 = as in its own file): one compared with the other, frequency by
        /// frequency, and the frequencies the drums fill count for little.</summary>
        static double Inside(MusicWav a, MusicWav f, int n)
        {
            const int Log = 14, Len = 1 << Log, Reach = 12;
            var ab = new float[Len * 2]; var fb = new float[Len * 2];
            var re = new double[Len]; var im = new double[Len];
            double num = 0.0, den = 0.0;
            for (int w = 0; w < 48; w++)
            {
                int at = (int)((n - Len) * (long)w / 47);
                a.Read(at, ab, Len); f.Read(at, fb, Len);
                for (int i = 0; i < Len; i++)
                {
                    double h = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / Len);
                    re[i] = h * (ab[i * 2] + ab[i * 2 + 1]); im[i] = h * (fb[i * 2] + fb[i * 2 + 1]);
                }
                Fft(re, im, Log, false);
                int top = Len / 2 - Reach - 1, from = 100 * Len / a.rate + Reach + 1;
                var cross = new double[Len / 2]; var aa = new double[Len / 2]; var bb = new double[Len / 2];
                for (int i = 1; i < Len / 2; i++)
                {
                    int j = Len - i;
                    double ar = 0.5 * (re[i] + re[j]), ai = 0.5 * (im[i] - im[j]);
                    double br = 0.5 * (im[i] + im[j]), bi = 0.5 * (re[j] - re[i]);
                    cross[i] = ar * br + ai * bi; aa[i] = ar * ar + ai * ai; bb[i] = br * br + bi * bi;
                }
                for (int i = from; i < top; i++)
                {
                    double near = 1e-9;
                    for (int j = i - Reach; j <= i + Reach; j++) near += bb[j];
                    num += cross[i] / near; den += aa[i] / near;
                }
            }
            return den > 0.0 ? num / den : 1.0;
        }

        /// <summary>In place, radix 2.</summary>
        static void Fft(double[] re, double[] im, int log, bool inverse)
        {
            int n = 1 << log;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double x = re[i]; re[i] = re[j]; re[j] = x; x = im[i]; im[i] = im[j]; im[j] = x; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = 2.0 * Math.PI / len * (inverse ? 1.0 : -1.0);
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                int half = len / 2;
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1.0, ci = 0.0;
                    for (int k = 0; k < half; k++)
                    {
                        int p = i + k, q = p + half;
                        double tr = re[q] * cr - im[q] * ci, ti = re[q] * ci + im[q] * cr;
                        re[q] = re[p] - tr; im[q] = im[p] - ti; re[p] += tr; im[p] += ti;
                        double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }
    }
}

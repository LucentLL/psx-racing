using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PSXRacing
{
    /// <summary>The layers one track is delivered in (the file's ending says which).</summary>
    public enum MusicLayer { None, Ambient, Full, Dnb }

    /// <summary>
    /// ONE TRACK of the soundtrack (owner, 2026-12-22: "tracks with two levels; ambient and full dnb ... it just
    /// adds the DnB over it (it will be two tracks, so it just smooth switches back and forth, for this reason
    /// both tracks need to be same duration)").
    ///
    /// ONE LEVEL: one file, any name, that is the title (or Name_AMBIENT or Name_FULL alone). It plays the same in
    /// menus and races.
    /// TWO LEVELS: two or three files with the same first name:
    ///   Name_AMBIENT.wav   the calm level
    ///   Name_FULL.wav      the same with the drum and bass over it
    ///   Name_DNB.wav       the drums and bass alone
    /// AMBIENT and one of the other two. With DNB the ambient file is left alone and the drums are
    /// laid over it; with FULL the two are cross-faded (MusicPlayer). DNB alone is no track.
    /// Either way with a small text file, Name.txt: what the files cannot say (<see cref="Template"/>); every line
    /// may be left out.
    ///
    /// This class holds the text and nothing of Unity's: the game, the editor's importer and the check share it.
    /// </summary>
    public sealed class MusicTrack
    {
        /// <summary>The files' first name: NightShift for NightShift_AMBIENT.wav.</summary>
        public string id = "";
        public string title = "", artist = "";
        /// <summary>0 = not given: fades start at once and are timed in seconds.</summary>
        public float bpm;
        public int beatsPerBar = 4;
        /// <summary>Where the first beat of the first bar lies, seconds from the file's start.</summary>
        public double firstBeat;
        /// <summary>The part that repeats, seconds; an end of 0 = the end of the sound.</summary>
        public double loopStart, loopEnd;
        /// <summary>The track louder or quieter than the game would play it by its loudness, dB.</summary>
        public float volumeDb;
        /// <summary>Bars the drums take to come in, and to go.</summary>
        public float barsIn = 2f, barsOut = 4f;
        public bool inMenus = true, inRaces = true;
        /// <summary>A stand-in: it leaves the list as soon as a real track is there.</summary>
        public bool placeholder;
        /// <summary>Which second file to play: Full or Dnb; None = DNB when it is there, else FULL.</summary>
        public MusicLayer use = MusicLayer.None;
        /// <summary>Lines of the text file that were not understood.</summary>
        public readonly List<string> notes = new List<string>();

        public double BarSeconds => bpm > 1f ? Math.Max(1, beatsPerBar) * 60.0 / bpm : 0.0;
        public string ShownTitle => string.IsNullOrEmpty(title) ? Pretty(id) : title;

        /// <summary>The loop region in samples of a file <paramref name="samples"/> long at <paramref name="rate"/>. Without a loop
        /// end of its own a track repeats where its sound ends (<paramref name="soundEnd"/>, 0 = not known), not where the file does:
        /// a second and more of silence at the end was a hole in every repeat.</summary>
        public void LoopSamples(int samples, int rate, out int from, out int to, int soundEnd = 0)
        {
            to = loopEnd > 0.0 ? (int)Math.Round(loopEnd * rate) : samples - soundEnd > rate / 50 && soundEnd > rate / 2 ? soundEnd : samples;
            if (to > samples || to <= 0) to = samples;
            from = (int)Math.Round(Math.Max(0.0, loopStart) * rate);
            if (from >= to - rate / 2) from = 0;   // a region under half a second is a mistake, not a loop
        }

        /// <summary>Seconds from <paramref name="at"/> (a place in the file) to the next bar line; 0 without a BPM.</summary>
        public double ToNextBar(double at)
        {
            double bar = BarSeconds;
            if (bar <= 0.0) return 0.0;
            double k = (at - firstBeat) / bar;
            double left = (Math.Ceiling(k - 1e-6) - k) * bar;
            return left < 0.0 ? 0.0 : left;
        }

        // ---- names ----------------------------------------------------------

        /// <summary>"NightShift_AMBIENT" is the ambient layer of "NightShift". Any mix of capitals, and - or a
        /// space in place of the _ . A name without a level is None: a track of its own, of one level.</summary>
        public static MusicLayer Split(string fileName, out string id)
        {
            id = fileName ?? "";
            int cut = Math.Max(id.LastIndexOf('_'), Math.Max(id.LastIndexOf('-'), id.LastIndexOf(' ')));
            if (cut <= 0 || cut >= id.Length - 1) return MusicLayer.None;
            string tail = id.Substring(cut + 1).Trim().ToUpperInvariant();
            MusicLayer l = tail == "AMBIENT" || tail == "AMB" ? MusicLayer.Ambient
                         : tail == "FULL" ? MusicLayer.Full
                         : tail == "DNB" || tail == "DRUMS" || tail == "STEM" ? MusicLayer.Dnb : MusicLayer.None;
            if (l == MusicLayer.Dnb && SaysMore(id, cut, tail)) return MusicLayer.None;
            if (l != MusicLayer.None) id = id.Substring(0, cut).TrimEnd('_', '-', ' ');
            return l;
        }

        /// <summary>"Song no drums" is the song without them and "Song with drums" the whole of it: neither is the drums
        /// alone of a "Song no". (_DNB, the game's own ending, is taken at its word.)</summary>
        static bool SaysMore(string name, int cut, string tail)
        {
            if (name[cut] == '_' && tail == "DNB") return false;
            string head = name.Substring(0, cut).TrimEnd('_', '-', ' ');
            int at = head.LastIndexOfAny(new[] { '_', '-', ' ' });
            if (at >= 0 && head[at] != name[cut]) return false;      // "Say No_DRUMS": the drums of "Say No"
            string word = head.Substring(at + 1).ToUpperInvariant();
            return word == "NO" || word == "WITHOUT" || word == "MINUS" || word == "LESS" || word == "WITH" || word == "PLUS" || word == "AND";
        }

        /// <summary>NightShift -> Night Shift; night_shift -> night shift.</summary>
        public static string Pretty(string id)
        {
            var sb = new StringBuilder();
            string s = id ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_' || c == '-') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1])) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // ---- the text file --------------------------------------------------

        /// <summary>The text file the game writes for a track without one. One level: its title is the file's name, and
        /// nothing is asked about drums that are not there.</summary>
        public static string Template(string id, bool oneLevel = false) =>
            "title = " + (oneLevel ? id : Pretty(id)) + "\r\n" +
            "artist = \r\n" +
            "bpm = \r\n" +
            "beats per bar = 4\r\n" +
            "first beat = 0        (seconds into the file)\r\n" +
            "loop start = 0        (seconds; 0 = the start of the file)\r\n" +
            "loop end = 0          (seconds; 0 = where the sound ends)\r\n" +
            "volume = 0            (dB, + louder, - quieter; the game already makes all tracks equally loud)\r\n" +
            "play in = everywhere  (everywhere, menus or races)\r\n" +
            (oneLevel ? "" :
            "drums in = 2          (bars the drums take to come in)\r\n" +
            "drums out = 4         (bars they take to leave)\r\n");

        /// <summary>Read the text file. Unknown lines are noted, never fatal; a missing file is a track with the
        /// defaults and its file name for a title.</summary>
        public static MusicTrack Parse(string id, string text)
        {
            var t = new MusicTrack { id = id };
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq < 0) eq = line.IndexOf(':');
                if (eq <= 0) { t.notes.Add("line not understood: " + line); continue; }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
                string val = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "title": t.title = val; break;
                    case "artist": t.artist = val; break;
                    case "bpm": case "tempo": t.bpm = Num(t, line, val, 0f, 0f, 400f); break;
                    case "beatsperbar": case "timesignature": t.beatsPerBar = (int)Num(t, line, val, 4f, 1f, 16f); break;
                    case "firstbeat": t.firstBeat = Num(t, line, val, 0f, 0f, 600f); break;
                    case "loopstart": t.loopStart = NumD(t, line, val); break;
                    case "loopend": t.loopEnd = NumD(t, line, val); break;
                    case "volume": t.volumeDb = Num(t, line, val, 0f, -24f, 12f); break;
                    case "drumsin": case "fadein": t.barsIn = Num(t, line, val, 2f, 0f, 32f); break;
                    case "drumsout": case "fadeout": t.barsOut = Num(t, line, val, 4f, 0f, 32f); break;
                    case "placeholder": t.placeholder = Yes(val); break;
                    case "use":
                    {
                        string u = val.ToLowerInvariant();
                        t.use = u.StartsWith("full") ? MusicLayer.Full : u.StartsWith("dnb") || u.StartsWith("drum") ? MusicLayer.Dnb : MusicLayer.None;
                        break;
                    }
                    case "playin":
                    {
                        string w = val.ToLowerInvariant();
                        bool menus = w.Contains("menu"), races = w.Contains("race"), all = w.Contains("every") || w.Contains("both") || w.Contains("all");
                        if (!menus && !races && !all) { if (val.Length > 0) t.notes.Add("line not understood: " + line); break; }
                        t.inMenus = all || menus;
                        t.inRaces = all || races;
                        break;
                    }
                    default: t.notes.Add("line not understood: " + line); break;
                }
            }
            return t;
        }

        static bool Yes(string v)
        {
            v = v.ToLowerInvariant();
            return v.StartsWith("y") || v.StartsWith("t") || v.StartsWith("1") || v.StartsWith("on");
        }

        /// <summary>The number a value starts with ("170 bpm", "4/4", "-3 dB", "0 (seconds)", "1,5").</summary>
        static bool Lead(string v, out double n)
        {
            int i = 0;
            var sb = new StringBuilder();
            while (i < v.Length && (char.IsDigit(v[i]) || v[i] == '.' || v[i] == ',' || ((v[i] == '-' || v[i] == '+') && sb.Length == 0)))
            { sb.Append(v[i] == ',' ? '.' : v[i]); i++; }
            return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
        }

        static float Num(MusicTrack t, string line, string v, float def, float lo, float hi)
        {
            if (v.Length == 0 || v[0] == '(') return def;
            if (!Lead(v, out double n) || n < lo || n > hi) { t.notes.Add("line not understood: " + line); return def; }
            return (float)n;
        }

        static double NumD(MusicTrack t, string line, string v)
        {
            if (v.Length == 0 || v[0] == '(') return 0.0;
            if (!Lead(v, out double n) || n < 0.0) { t.notes.Add("line not understood: " + line); return 0.0; }
            return n;
        }
    }
}

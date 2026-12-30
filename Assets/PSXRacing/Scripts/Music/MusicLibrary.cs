using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using UnityEngine.Networking;
#endif

namespace PSXRacing
{
    /// <summary>
    /// THE LIST OF TRACKS and the sound of the one that plays.
    ///
    /// Two places, looked at once at the start of the game:
    ///  1. BUILT IN: Assets/PSXRacing/Resources/Music (Editor/MusicImport sets the files up and measures them).
    ///     Vorbis kept compressed in memory, about 1.2 MB a minute and layer: nothing is read from the disk while
    ///     it plays, so a scene load that keeps the disk busy cannot starve it.
    ///  2. FOLDERS on the machine, for trying a track without a build: Music\ beside the exe, Music\ in the
    ///     game's own data folder (Android/data/.../files/Music on a phone, made by hand there). WAV (decoded on a
    ///     worker thread, whole in memory), OGG or MP3 (kept compressed in memory; Unity reads both on Windows and
    ///     on Android). A track there wins over a built-in one of the same name; the game writes what it thinks of
    ///     the files into CHECK.txt beside them, and names every sound file it does not play, with the reason
    ///     (12-30: the owner's two MP3s were passed over without a word).
    ///
    /// A TRACK HAS ONE LEVEL OR TWO (MusicTrack): Entry.Base always plays, Entry.Top is laid over it or is None.
    /// </summary>
    public static class MusicLibrary
    {
        public sealed class Entry
        {
            public MusicTrack track;
            public bool folder;
            /// <summary>The folder it was found in (the one with CHECK.txt).</summary>
            public string dir;
            /// <summary>Built in: the clips themselves (their sound is loaded and dropped on demand).</summary>
            public readonly Dictionary<MusicLayer, AudioClip> clips = new Dictionary<MusicLayer, AudioClip>();
            /// <summary>In a folder: the files. (A file without a level name stands under Ambient.)</summary>
            public readonly Dictionary<MusicLayer, string> files = new Dictionary<MusicLayer, string>();
            /// <summary>Loudness of the loudest layer, LUFS; NaN until somebody measured it.</summary>
            public double loudest = double.NaN;
            /// <summary>It could not be played: left out from then on.</summary>
            public string bad;

            public bool Has(MusicLayer l) => folder ? files.ContainsKey(l) : clips.ContainsKey(l);
            /// <summary>The level that is always there: AMBIENT, or a FULL that came without one.</summary>
            public MusicLayer Base => Has(MusicLayer.Ambient) ? MusicLayer.Ambient : Has(MusicLayer.Full) ? MusicLayer.Full : MusicLayer.None;
            /// <summary>The second level this track plays with: what its text asks for, else the drums alone, else FULL.
            /// None: a track of one level.</summary>
            public MusicLayer Top =>
                !Has(MusicLayer.Ambient) ? MusicLayer.None :
                track.use != MusicLayer.None && Has(track.use) ? track.use : Has(MusicLayer.Dnb) ? MusicLayer.Dnb : Has(MusicLayer.Full) ? MusicLayer.Full : MusicLayer.None;
            public bool OneLevel => Top == MusicLayer.None;
            public bool Usable => bad == null && Base != MusicLayer.None;
        }

        /// <summary>A sound file of a folder that is not played, and why, in words for the one who put it there.</summary>
        public sealed class Unused
        {
            public string file, why;
            /// <summary>Another file plays in its place: no track is missing.</summary>
            public bool spare;
        }

        public static readonly List<Entry> All = new List<Entry>();
        /// <summary>The folders' files that are not played: the TRACK row says how many, CHECK.txt which and why.</summary>
        public static readonly List<Unused> NotUsed = new List<Unused>();
        /// <summary>The stand-ins that stepped aside: back when no real track can be played after all.</summary>
        static readonly List<Entry> standIns = new List<Entry>();
        /// <summary>The folder beside the exe (null where there is none: a phone).</summary>
        public static string ExeFolder { get; private set; }
        public static string DataFolder { get; private set; }

        /// <summary>FULL is brought to this loudness before the MUSIC volume.</summary>
        public const float TargetLufs = -14f;

        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);

        /// <summary>What a track is turned by so that all are equally loud, 0..1.4 (its text's volume on top).</summary>
        public static float Trim(Entry e)
        {
            double db = double.IsNaN(e.loudest) ? 0.0 : Math.Max(-14.0, Math.Min(8.0, TargetLufs - e.loudest));
            return Mathf.Pow(10f, ((float)db + e.track.volumeDb) / 20f);
        }

        /// <summary>Is there a track the drums can come in on (the DRUM &amp; BASS row)?</summary>
        public static bool AnyTwoLevels
        {
            get { foreach (var e in All) if (!e.OneLevel) return true; return false; }
        }

        // ================= the list =================

        public static void Scan()
        {
            All.Clear(); NotUsed.Clear(); standIns.Clear(); failed.Clear();
            BuiltIn();
#if !UNITY_WEBGL || UNITY_EDITOR
            string dir = Env("PSX_MUSIC_DIR");
            bool tool = !string.IsNullOrEmpty(dir);
            DataFolder = tool ? null : Path.Combine(Application.persistentDataPath, "Music");
            ExeFolder = tool ? dir : Application.isMobilePlatform || Application.isEditor ? null
                      : Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Music");
            if (DataFolder != null) Folder(DataFolder);
            if (ExeFolder != null) Folder(ExeFolder);
#endif
            // a stand-in goes as soon as a real track is there
            All.RemoveAll(e => !e.Usable);
            bool real = false;
            foreach (var e in All) if (!e.track.placeholder) real = true;
            if (real)
            {
                foreach (var e in All) if (e.track.placeholder) standIns.Add(e);
                All.RemoveAll(e => e.track.placeholder);
            }
            All.Sort((a, b) => string.CompareOrdinal(a.track.id, b.track.id));
            var sb = new StringBuilder("[Music] ").Append(All.Count).Append(" track(s)");
            foreach (var e in All)
                sb.Append("; ").Append(e.track.ShownTitle).Append(e.track.placeholder ? " (placeholder)" : "").Append(e.folder ? " (folder)" : "")
                  .Append(e.OneLevel ? ", one level" : e.Top == MusicLayer.Dnb ? ", ambient + dnb" : ", ambient + full");
            Debug.Log(sb.ToString());
            foreach (var u in NotUsed) Debug.Log("[Music] not used: " + Path.GetFileName(u.file) + ": " + u.why);
        }

        static void BuiltIn()
        {
            var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ta in Resources.LoadAll<TextAsset>("Music")) texts[ta.name] = ta.text;
            var by = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var plain = new List<AudioClip>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Music"))
            {
                var layer = MusicTrack.Split(clip.name, out string id);
                if (layer == MusicLayer.None) { plain.Add(clip); continue; }
                Of(id).clips[layer] = clip;
            }
            // (a name of its own is a track of one level)
            foreach (var clip in plain)
            {
                if (by.ContainsKey(clip.name)) { Debug.LogWarning("[Music] built in: " + clip.name + " is left out, there is a track of levels by this name"); continue; }
                Of(clip.name).clips[MusicLayer.Ambient] = clip;
            }
            foreach (var e in All) TitleOf(e);
            if (texts.TryGetValue("_measured", out string m))
                foreach (var line in m.Split('\n'))
                {
                    var p = line.Trim().Split('|');
                    if (p.Length >= 2 && by.TryGetValue(p[0], out var e) && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double l)) e.loudest = l;
                }

            Entry Of(string id)
            {
                if (by.TryGetValue(id, out var e)) return e;
                texts.TryGetValue(id, out string text);
                by[id] = e = new Entry { track = MusicTrack.Parse(id, text) };
                All.Add(e);
                return e;
            }
        }

        /// <summary>A track of one level is called what its file is called, letter for letter.</summary>
        static void TitleOf(Entry e)
        {
            if (e.OneLevel && string.IsNullOrEmpty(e.track.title)) e.track.title = e.track.id;
        }

        // ================= the files of a folder =================

        /// <summary>What the game plays, best first: of two files for one place the better kind is taken.</summary>
        static readonly string[] Plays = { ".wav", ".ogg", ".mp3" };
        static readonly string[] Foreign = { ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff", ".opus", ".mp2", ".mp4", ".mid", ".midi" };
        static readonly string[] Packed = { ".zip", ".rar", ".7z" };

        static int Kind(string[] of, string file) => Array.IndexOf(of, Path.GetExtension(file).ToLowerInvariant());

        /// <summary>Sound, or a pack that may well hold some: a file somebody put there to be heard. (Not the hidden
        /// "._Name.wav" a Mac leaves in an unpacked ZIP: there is no sound in it.)</summary>
        static bool Sound(string file) =>
            !Path.GetFileName(file).StartsWith("._", StringComparison.Ordinal) && (Kind(Plays, file) >= 0 || Kind(Foreign, file) >= 0 || Kind(Packed, file) >= 0);

        /// <summary>The file's name as it is seen from the folder: "Beat.mp3", "Night\Beat.mp3".</summary>
        static string Short(string dir, string file) =>
            file.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ? file.Substring(dir.Length).TrimStart('\\', '/') : Path.GetFileName(file);

        /// <summary>A track's text file. (Not the game's own ones: a song may well be called "When".)</summary>
        static string TextFile(string beside, string id)
        {
            foreach (var own in new[] { "CHECK", "WHEN", "WHEN (example)", "READ ME" })
                if (string.Equals(id, own, StringComparison.OrdinalIgnoreCase)) { id += " (track)"; break; }
            return Path.Combine(Path.GetDirectoryName(beside) ?? ".", id + ".txt");
        }

        /// <summary>The tracks of a folder on the machine, by the files' names; every sound file that is in none of them
        /// goes to <paramref name="unused"/> with the reason. No Unity in it (CheckFolder runs it on a worker). Public
        /// for the editor's check.</summary>
        public static List<Entry> InFolder(string dir, List<Unused> unused = null)
        {
            var list = new List<Entry>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            var files = new List<string>(Directory.GetFiles(dir));
            foreach (var sub in Directory.GetDirectories(dir))
            {
                files.AddRange(Directory.GetFiles(sub));   // one folder per track is fine too
                if (unused == null) continue;
                foreach (var deep in Directory.GetDirectories(sub))
                    foreach (var f in Directory.GetFiles(deep, "*", SearchOption.AllDirectories))
                        if (Sound(f)) No(f, "it lies too deep. Put it in the Music folder itself, or in a folder directly in it.");
            }
            files.Sort(StringComparer.OrdinalIgnoreCase);

            var levels = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var plain = new List<string>();
            foreach (var f in files)
            {
                if (!Sound(f)) continue;
                if (Kind(Packed, f) >= 0) { No(f, "it is packed. Unpack it and put the sound files here."); continue; }
                if (Kind(Foreign, f) >= 0) { No(f, "the game does not read " + Path.GetExtension(f).Substring(1).ToUpperInvariant() + " files. Export it as WAV (or OGG, or MP3)."); continue; }
                if (new FileInfo(f).Length == 0) { No(f, "there is nothing in the file (0 bytes)."); continue; }
                var layer = MusicTrack.Split(Path.GetFileNameWithoutExtension(f), out string id);
                if (layer == MusicLayer.None) { plain.Add(f); continue; }
                if (!levels.TryGetValue(id, out var e)) levels[id] = e = Make(id, f);
                Take(e, layer, f);
            }
            foreach (var e in levels.Values)
            {
                string id = e.track.id;
                if (!e.Has(MusicLayer.Ambient) && e.files.TryGetValue(MusicLayer.Dnb, out string drums))
                {
                    No(drums, e.Has(MusicLayer.Full) ? "there is no " + id + "_AMBIENT to lay the drums over, so " + id + "_FULL plays alone."
                        : "by the end of its name it is the drums alone, and there is no " + id + "_AMBIENT to lay them over. " +
                          "If it is a whole track, give it a name that does not end in DNB, DRUMS or STEM.");
                    e.files.Remove(MusicLayer.Dnb);
                }
                if (e.Usable) list.Add(e);
            }
            // a name without a level: a track of its own, of one level
            var alone = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in plain)
            {
                string id = Path.GetFileNameWithoutExtension(f);
                if (levels.TryGetValue(id, out var two) && two.Usable)
                {
                    No(f, "there is a track of this name already, " + id + (two.Has(MusicLayer.Ambient) ? "_AMBIENT" : "_FULL") + ". If this is another one, give it another name.");
                    continue;
                }
                if (!alone.TryGetValue(id, out var e)) { alone[id] = e = Make(id, f); list.Add(e); }
                Take(e, MusicLayer.Ambient, f);
            }
            foreach (var e in list) TitleOf(e);
            list.Sort((a, b) => string.Compare(a.track.id, b.track.id, StringComparison.OrdinalIgnoreCase));
            return list;

            void No(string f, string why, bool spare = false) => unused?.Add(new Unused { file = f, why = why, spare = spare });

            Entry Make(string id, string f)
            {
                string txt = TextFile(f, id), text = null;
                try { if (File.Exists(txt)) text = File.ReadAllText(txt); } catch (Exception ex) { Debug.LogWarning("[Music] " + txt + ": " + ex.Message); }
                return new Entry { track = MusicTrack.Parse(id, text), folder = true, dir = dir };
            }

            void Take(Entry e, MusicLayer layer, string f)
            {
                if (e.files.TryGetValue(layer, out string was))
                {
                    bool better = Kind(Plays, f) < Kind(Plays, was);
                    No(better ? was : f, "the game plays " + Short(dir, better ? f : was) + " in its place: the same track and level, once is enough.", true);
                    if (!better) return;
                }
                e.files[layer] = f;
            }
        }

        static void Folder(string dir)
        {
            try
            {
                string when = Path.Combine(dir, "WHEN.txt");
                if (File.Exists(when))
                    foreach (var b in MusicWhen.ReadText(File.ReadAllText(when))) Debug.LogWarning("[Music] WHEN.txt, not understood: " + b);
                foreach (var e in InFolder(dir, NotUsed))
                {
                    All.RemoveAll(o => string.Equals(o.track.id, e.track.id, StringComparison.OrdinalIgnoreCase));
                    All.Add(e);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[Music] the folder " + dir + " could not be read: " + ex.Message); }
        }

        /// <summary>What could not be played since the start of the game: the track's id, the reason.</summary>
        static readonly Dictionary<string, string> failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The player could not play this one. It leaves the list, the TRACK row counts its files and CHECK.txt
        /// says why; when it was the only real track the stand-in is back.</summary>
        public static void LeaveOut(Entry e, string why)
        {
            e.bad = why;
            lock (All)      // (a check on its worker may be setting loudnesses)
            {
                All.Remove(e);
                if (All.Count == 0) foreach (var s in standIns) if (s != e && s.Usable) All.Add(s);
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            if (!e.folder) return;
            foreach (var f in e.files.Values) NotUsed.Add(new Unused { file = f, why = why });
            failed[e.track.id] = why;
            string dir = e.dir;
            var now = new Dictionary<string, string>(failed, StringComparer.OrdinalIgnoreCase);
            Task.Run(() => CheckFolder(dir, now));
#endif
        }

        /// <summary>PC: the folder beside the exe exists, with a note in it. Never in a test run.</summary>
        public static void OfferFolder()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (MasterOut.Muted || string.IsNullOrEmpty(ExeFolder)) return;
            Offer(ExeFolder);
#endif
        }

        /// <summary>The note, and with it the table of WHEN.txt to look at. A note of an older game is written anew and
        /// nothing else in the folder is touched; a READ ME that is not the game's own stays as it is.</summary>
        public static void Offer(string dir)
        {
            try
            {
                string read = Path.Combine(dir, "READ ME.txt"), when = Path.Combine(dir, "WHEN (example).txt");
                bool first = !File.Exists(read);
                if (!first)
                {
                    string had = File.ReadAllText(read);
                    if (had == ReadMe || !had.StartsWith(ReadMeHead, StringComparison.Ordinal)) return;
                }
                Directory.CreateDirectory(dir);
                File.WriteAllText(read, ReadMe);
                if (first && !File.Exists(when)) File.WriteAllText(when, MusicWhen.Text());
            }
            catch (Exception ex) { Debug.LogWarning("[Music] no Music folder beside the game: " + ex.Message); }
        }

        /// <summary>The first line of every note the game ever wrote: how it knows its own.</summary>
        const string ReadMeHead = "TRY A TRACK HERE, WITHOUT A NEW BUILD";

        public const string ReadMe =
            ReadMeHead + "\r\n\r\n" +
            "Put the sound files in this folder (or in a folder in it) and start the game. It reads WAV, MP3 and OGG.\r\n\r\n" +
            "ONE FILE, ANY NAME\r\n" +
            "  My song.mp3         A track of one level: it plays the same in menus and in races.\r\n" +
            "                      Its title is the name of the file.\r\n\r\n" +
            "TWO FILES: CALM IN THE MENUS, THE DRUMS COME IN FOR THE RACE\r\n" +
            "  Name_AMBIENT.wav    the calm level\r\n" +
            "  Name_FULL.wav       the same with the drum and bass over it\r\n" +
            "  Name_DNB.wav        or, in place of FULL, the drums and bass alone\r\n" +
            "  Both must begin at the same moment and be equally long. Use WAV for these: an MP3 has a short gap\r\n" +
            "  at its start, so the two levels may not lie on each other.\r\n" +
            "  A DNB file without its AMBIENT is not played.\r\n\r\n" +
            "The game writes, when it starts:\r\n" +
            "  CHECK.txt           what is right and wrong with each track, and every file it does not use, with the reason\r\n" +
            "  Name.txt            one for each track, for you to fill in: title, artist, bpm, volume\r\n\r\n" +
            "The game's own placeholder music is gone as soon as one track here can be played.\r\n" +
            "To change when the drums play, rename \"WHEN (example).txt\" to WHEN.txt and edit it.\r\n";

        // ================= the check of a folder's files, on a worker =================

        /// <summary>Measure the folder's tracks (only those that changed since CHECK.txt was written), write
        /// CHECK.txt and a text file for a track that has none, and level the tracks by what was measured.</summary>
        public static void CheckFolders()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            foreach (var d in new[] { ExeFolder, DataFolder })
            {
                if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                string dir = d;
                Task.Run(() => CheckFolder(dir));
            }
#endif
        }

        /// <summary>The game's own lines at the end of CHECK.txt: a track's files and its loudness; the files not used.</summary>
        const string Mark = "measured|", MarkUnused = "not used|";
        static readonly object writing = new object();

        /// <summary>CHECK.txt of one folder. It is there whenever a sound file is, played or not.</summary>
        /// <param name="unplayable">Tracks that could not be played this time, id and reason: written down, whatever else is new.</param>
        public static void CheckFolder(string dir, Dictionary<string, string> unplayable = null)
        {
            lock (writing)
            try
            {
                var unused = new List<Unused>();
                var list = InFolder(dir, unused);
                string path = Path.Combine(dir, "CHECK.txt");
                var had = new Dictionary<string, string>();
                string hadUnused = "", old = File.Exists(path) ? File.ReadAllText(path) : "";
                foreach (var l in old.Split('\n'))
                    if (l.StartsWith(Mark, StringComparison.Ordinal)) { var p = l.Trim().Split('|'); if (p.Length == 4) had[p[1]] = p[2] + "|" + p[3]; }
                    else if (l.StartsWith(MarkUnused, StringComparison.Ordinal)) hadUnused = l.Trim().Substring(MarkUnused.Length);
                string head = "What the game found in this folder, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n\r\n";
                if (list.Count == 0 && unused.Count == 0)
                {
                    // the files are gone: what was said about them goes too
                    if (had.Count > 0 || hadUnused.Length > 0) File.WriteAllText(path, head + "There is no sound file here.\r\n");
                    return;
                }
                string stampUnused = unused.Count == 0 ? "" : Stamp(unused);
                bool fresh = unplayable == null && had.Count == list.Count && hadUnused == stampUnused;
                foreach (var e in list)
                {
                    string s = Stamp(e);
                    if (had.TryGetValue(e.track.id, out string h) && h.StartsWith(s + "|"))
                    {
                        if (double.TryParse(h.Substring(s.Length + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double l)) Level(e.track.id, l);
                    }
                    else fresh = false;
                }
                if (fresh) return;
                var text = new StringBuilder(head);
                if (list.Count == 0) text.Append("NOTHING HERE CAN BE PLAYED. This is why:\r\n\r\n");
                if (unused.Count > 0)
                {
                    text.Append("NOT USED: ").Append(unused.Count).Append(unused.Count == 1 ? " file\r\n" : " files\r\n");
                    foreach (var u in unused) text.Append("   ").Append(Short(dir, u.file)).Append(": ").Append(u.why).Append("\r\n");
                    text.Append("\r\n");
                }
                var stamps = new StringBuilder();
                foreach (var e in list)
                {
                    string txt = TextFile(First(e), e.track.id);
                    if (!File.Exists(txt)) File.WriteAllText(txt, MusicTrack.Template(e.track.id, e.OneLevel));
                    var r = MusicCheck.Run(e.track, e.files);
                    if (unplayable != null && unplayable.TryGetValue(e.track.id, out string why)) r.CouldNotPlay(why);
                    text.Append(r.Text()).Append("\r\n");
                    if (!double.IsNaN(r.loudest)) Level(e.track.id, r.loudest);
                    stamps.Append(Mark).Append(e.track.id).Append('|').Append(Stamp(e)).Append('|')
                          .Append(r.loudest.ToString("0.00", CultureInfo.InvariantCulture)).Append("\r\n");
                    Debug.Log("[Music] check of " + dir + ": " + r.Text());
                }
                if (stampUnused.Length > 0) stamps.Append(MarkUnused).Append(stampUnused).Append("\r\n");
                File.WriteAllText(path, text + "(the lines below are the game's own: a track is measured again when its files change)\r\n" + stamps);
            }
            catch (Exception ex) { Debug.LogWarning("[Music] the check of " + dir + " stopped: " + ex.Message); }
        }

        static string First(Entry e) { foreach (var f in e.files.Values) return f; return null; }

        static string Stamp(Entry e)
        {
            long h = 17;
            foreach (var f in e.files.Values) { var i = new FileInfo(f); h = h * 31 + i.Length; h = h * 31 + i.LastWriteTimeUtc.Ticks; }
            string txt = First(e) != null ? TextFile(First(e), e.track.id) : null;
            if (txt != null && File.Exists(txt)) h = h * 31 + new FileInfo(txt).LastWriteTimeUtc.Ticks;
            return h.ToString("x");
        }

        /// <summary>The files not used and why: another file or another reason makes CHECK.txt anew.</summary>
        static string Stamp(List<Unused> unused)
        {
            long h = 17;
            foreach (var u in unused) foreach (char c in u.file + u.why) h = h * 31 + c;
            return h.ToString("x");
        }

        static void Level(string id, double lufs)
        {
            lock (All)
                foreach (var e in All) if (e.folder && string.Equals(e.track.id, id, StringComparison.OrdinalIgnoreCase)) e.loudest = lufs;
        }

        // ================= the sound of one track =================

        /// <summary>The two clips a deck plays, ready. A track of one level has no second one: <see cref="one"/>.</summary>
        public sealed class Pair
        {
            public Entry entry;
            public AudioClip amb, top;
            public bool stem;
            /// <summary>One level: <see cref="top"/> is null, and nothing of it is played, faded or compared.</summary>
            public bool one;
            public string error;
            public bool done;
            public float seconds;
            /// <summary>Where the sound of the two ends, samples: after it the files are silent. 0 = not known (built in, OGG).</summary>
            public int soundEnd;
        }

        /// <summary>Load a track's levels without holding a frame up. <paramref name="p"/>.done when it is over.</summary>
        public static IEnumerator Load(Entry e, Pair p)
        {
            float t0 = Time.realtimeSinceStartup;
            p.entry = e;
            var top = e.Top;
            p.stem = top == MusicLayer.Dnb;
            p.one = top == MusicLayer.None;
            if (!e.folder)
            {
                p.amb = e.clips[e.Base];
                p.top = p.one ? null : e.clips[top];
                foreach (var c in new[] { p.amb, p.top })
                {
                    if (c == null) continue;
                    if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData();
                    while (c.loadState == AudioDataLoadState.Loading) yield return null;
                    if (c.loadState != AudioDataLoadState.Loaded) p.error = c.name + ": the sound did not load";
                }
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            else
            {
                AudioClip a = null, b = null;
                string err = null;
                yield return FromFile(e.files[e.Base], (c, x) => { a = c; err = err ?? x; });
                if (err == null && !p.one) yield return FromFile(e.files[top], (c, x) => { b = c; err = err ?? x; });
                p.amb = a; p.top = b; p.error = err;
                if (err == null && e.track.loopEnd <= 0.0)
                {
                    // the later of the two: drums may stop a bar before the rest
                    int ends = 0;
                    yield return MusicTail.SoundEnd(e.files[e.Base], a, x => ends = x);
                    if (ends > 0 && b != null) yield return MusicTail.SoundEnd(e.files[top], b, x => ends = x > 0 ? Math.Max(ends, x) : 0);
                    p.soundEnd = ends;
                }
            }
#endif
            if (p.error == null && !p.one && p.amb.frequency != p.top.frequency) p.error = "the two files have different sample rates";
            if (p.error == null && !p.one && Mathf.Abs(p.amb.samples - p.top.samples) > p.amb.frequency / 2) p.error = "the two files are not equally long";
            p.seconds = Time.realtimeSinceStartup - t0;
            p.done = true;
        }

        public static void Drop(Pair p)
        {
            if (p == null || p.entry == null) return;
            foreach (var c in new[] { p.amb, p.top })
            {
                if (c == null) continue;
                if (p.entry.folder) UnityEngine.Object.Destroy(c); else c.UnloadAudioData();
            }
            p.amb = p.top = null;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        public static IEnumerator FromFile(string path, Action<AudioClip, string> got, bool compressed = true)
        {
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) { yield return FromWav(path, got); yield break; }
            // OGG and MP3 are Unity's to decode, on Windows and on Android alike; kept compressed, so a long song costs a
            // few megabytes and no hitch
            bool mp3 = path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, mp3 ? AudioType.MPEG : AudioType.OGGVORBIS))
            {
                var h = (DownloadHandlerAudioClip)req.downloadHandler;
                h.compressed = compressed;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { got(null, Path.GetFileName(path) + ": " + req.error); yield break; }
                var c = h.audioClip;
                if (c == null || c.samples <= 0)
                {
                    got(null, Path.GetFileName(path) + ": not an " + (mp3 ? "MP3" : "OGG") + " the game can read, whatever its name says. Export it again, best as WAV");
                    yield break;
                }
                c.name = Path.GetFileNameWithoutExtension(path);
                got(c, null);
            }
        }

        const int Chunk = 1 << 16;   // 1.4 s of sound a step: half a megabyte, well under a millisecond to hand over

        static IEnumerator FromWav(string path, Action<AudioClip, string> got)
        {
            string name = Path.GetFileName(path);
            var w = MusicWav.Open(path);
            if (w.error != null) { got(null, name + ": " + w.error); yield break; }
            var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), w.samples, 2, w.rate, false);
            // the worker fills one buffer while the game hands the other to the clip
            var bufs = new[] { new float[Chunk * 2], new float[Chunk * 2] };
            int at = 0, turn = 0, steps = 0;
            Task<int> job = Task.Run(() => w.Read(0, bufs[0], Chunk));
            bool ok = true;
            while (at < w.samples)
            {
                while (!job.IsCompleted) { steps = 0; yield return null; }
                if (job.IsFaulted) { ok = false; break; }
                int here = at, n = Math.Min(Chunk, w.samples - at), mine = turn;
                at += n; turn ^= 1;
                if (at < w.samples) { int next = at, b = turn; job = Task.Run(() => w.Read(next, bufs[b], Chunk)); }
                clip.SetData(new ReadOnlySpan<float>(bufs[mine], 0, n * 2), here);
                if (++steps % 3 == 0) yield return null;
            }
            w.Dispose();
            if (!ok) { UnityEngine.Object.Destroy(clip); got(null, name + ": reading stopped (" + job.Exception?.GetBaseException().Message + ")"); yield break; }
            got(clip, null);
        }
#endif
    }
}

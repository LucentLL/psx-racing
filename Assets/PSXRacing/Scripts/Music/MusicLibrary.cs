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
    ///     game's own data folder (Android/data/.../files/Music on a phone). WAV (decoded on a worker thread,
    ///     whole in memory) or OGG. A track there wins over a built-in one of the same name; the game writes what
    ///     it thinks of the files into CHECK.txt beside them.
    /// </summary>
    public static class MusicLibrary
    {
        public sealed class Entry
        {
            public MusicTrack track;
            public bool folder;
            /// <summary>Built in: the clips themselves (their sound is loaded and dropped on demand).</summary>
            public readonly Dictionary<MusicLayer, AudioClip> clips = new Dictionary<MusicLayer, AudioClip>();
            /// <summary>In a folder: the files.</summary>
            public readonly Dictionary<MusicLayer, string> files = new Dictionary<MusicLayer, string>();
            /// <summary>Loudness of the loudest layer, LUFS; NaN until somebody measured it.</summary>
            public double loudest = double.NaN;
            /// <summary>It could not be played: left out from then on.</summary>
            public string bad;

            public bool Has(MusicLayer l) => folder ? files.ContainsKey(l) : clips.ContainsKey(l);
            /// <summary>The second layer this track plays with: what its text asks for, else the drums alone, else FULL.</summary>
            public MusicLayer Top =>
                track.use != MusicLayer.None && Has(track.use) ? track.use : Has(MusicLayer.Dnb) ? MusicLayer.Dnb : Has(MusicLayer.Full) ? MusicLayer.Full : MusicLayer.None;
            public bool Usable => bad == null && Has(MusicLayer.Ambient) && Top != MusicLayer.None;
        }

        public static readonly List<Entry> All = new List<Entry>();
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

        // ================= the list =================

        public static void Scan()
        {
            All.Clear();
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
            bool real = false;
            foreach (var e in All) if (e.Usable && !e.track.placeholder) real = true;
            if (real) All.RemoveAll(e => e.track.placeholder);
            All.RemoveAll(e => !e.Usable);
            All.Sort((a, b) => string.CompareOrdinal(a.track.id, b.track.id));
            var sb = new StringBuilder("[Music] ").Append(All.Count).Append(" track(s)");
            foreach (var e in All)
                sb.Append("; ").Append(e.track.ShownTitle).Append(e.track.placeholder ? " (placeholder)" : "").Append(e.folder ? " (folder)" : "")
                  .Append(", ambient + ").Append(e.Top == MusicLayer.Dnb ? "dnb" : "full");
            Debug.Log(sb.ToString());
        }

        static void BuiltIn()
        {
            var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ta in Resources.LoadAll<TextAsset>("Music")) texts[ta.name] = ta.text;
            var by = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var clip in Resources.LoadAll<AudioClip>("Music"))
            {
                var layer = MusicTrack.Split(clip.name, out string id);
                if (layer == MusicLayer.None) continue;
                if (!by.TryGetValue(id, out var e))
                {
                    texts.TryGetValue(id, out string text);
                    by[id] = e = new Entry { track = MusicTrack.Parse(id, text) };
                    All.Add(e);
                }
                e.clips[layer] = clip;
            }
            if (texts.TryGetValue("_measured", out string m))
                foreach (var line in m.Split('\n'))
                {
                    var p = line.Trim().Split('|');
                    if (p.Length >= 2 && by.TryGetValue(p[0], out var e) && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double l)) e.loudest = l;
                }
        }

        /// <summary>The tracks of a folder on the machine, by the files' names. Public for the editor's check.</summary>
        public static List<Entry> InFolder(string dir)
        {
            var list = new List<Entry>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            var by = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var files = new List<string>(Directory.GetFiles(dir));
            foreach (var sub in Directory.GetDirectories(dir)) files.AddRange(Directory.GetFiles(sub));   // one folder per track is fine too
            files.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".wav" && ext != ".ogg") continue;
                var layer = MusicTrack.Split(Path.GetFileNameWithoutExtension(f), out string id);
                if (layer == MusicLayer.None) continue;
                if (!by.TryGetValue(id, out var e))
                {
                    string txt = Path.Combine(Path.GetDirectoryName(f), id + ".txt");
                    string text = null;
                    try { if (File.Exists(txt)) text = File.ReadAllText(txt); } catch (Exception ex) { Debug.LogWarning("[Music] " + txt + ": " + ex.Message); }
                    by[id] = e = new Entry { track = MusicTrack.Parse(id, text), folder = true };
                    list.Add(e);
                }
                if (!e.files.ContainsKey(layer) || ext == ".wav") e.files[layer] = f;
            }
            return list;
        }

        static void Folder(string dir)
        {
            try
            {
                string when = Path.Combine(dir, "WHEN.txt");
                if (File.Exists(when))
                    foreach (var b in MusicWhen.ReadText(File.ReadAllText(when))) Debug.LogWarning("[Music] WHEN.txt, not understood: " + b);
                foreach (var e in InFolder(dir))
                {
                    All.RemoveAll(o => string.Equals(o.track.id, e.track.id, StringComparison.OrdinalIgnoreCase));
                    All.Add(e);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[Music] the folder " + dir + " could not be read: " + ex.Message); }
        }

        /// <summary>PC: the folder beside the exe exists, with a note in it. Never in a test run.</summary>
        public static void OfferFolder()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (MasterOut.Muted || string.IsNullOrEmpty(ExeFolder)) return;
            try
            {
                string read = Path.Combine(ExeFolder, "READ ME.txt");
                if (File.Exists(read)) return;
                Directory.CreateDirectory(ExeFolder);
                File.WriteAllText(read, ReadMe);
                File.WriteAllText(Path.Combine(ExeFolder, "WHEN (example).txt"), MusicWhen.Text());
            }
            catch (Exception ex) { Debug.LogWarning("[Music] no Music folder beside the game: " + ex.Message); }
#endif
        }

        public const string ReadMe =
            "TRY A TRACK HERE, WITHOUT A NEW BUILD\r\n\r\n" +
            "Put the files of a track in this folder and start the game:\r\n" +
            "  Name_AMBIENT.wav    the calm level (needed)\r\n" +
            "  Name_FULL.wav       the same with the drum and bass over it\r\n" +
            "  Name_DNB.wav        the drums and bass alone (then FULL is not needed)\r\n" +
            "  Name.txt            title, artist, bpm (the game writes one for you to fill in)\r\n\r\n" +
            "The game writes CHECK.txt here: what is right and wrong with each track.\r\n" +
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
                var list = InFolder(dir);
                if (list.Count == 0) continue;
                Task.Run(() => CheckFolder(dir, list));
            }
#endif
        }

        const string Mark = "measured|";

        public static void CheckFolder(string dir, List<Entry> list)
        {
            try
            {
                string path = Path.Combine(dir, "CHECK.txt");
                var had = new Dictionary<string, string>();
                string old = File.Exists(path) ? File.ReadAllText(path) : "";
                foreach (var l in old.Split('\n')) if (l.StartsWith(Mark)) { var p = l.Trim().Split('|'); if (p.Length == 4) had[p[1]] = p[2] + "|" + p[3]; }
                var stamps = new StringBuilder();
                bool fresh = true;
                foreach (var e in list)
                {
                    string s = Stamp(e);
                    if (had.TryGetValue(e.track.id, out string h) && h.StartsWith(s + "|"))
                    {
                        if (double.TryParse(h.Substring(s.Length + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double l)) Level(e.track.id, l);
                    }
                    else fresh = false;
                }
                if (fresh && had.Count == list.Count) return;
                var text = new StringBuilder("What the game found in this folder, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n\r\n");
                foreach (var e in list)
                {
                    string txt = Path.Combine(Path.GetDirectoryName(First(e)), e.track.id + ".txt");
                    if (!File.Exists(txt)) File.WriteAllText(txt, MusicTrack.Template(e.track.id));
                    var r = MusicCheck.Run(e.track, e.files);
                    text.Append(r.Text()).Append("\r\n");
                    if (!double.IsNaN(r.loudest)) Level(e.track.id, r.loudest);
                    stamps.Append(Mark).Append(e.track.id).Append('|').Append(Stamp(e)).Append('|')
                          .Append(r.loudest.ToString("0.00", CultureInfo.InvariantCulture)).Append("\r\n");
                    Debug.Log("[Music] check of " + dir + ": " + r.Text());
                }
                File.WriteAllText(path, text + "(the lines below are the game's own: a track is measured again when its files change)\r\n" + stamps);
            }
            catch (Exception ex) { Debug.LogWarning("[Music] the check of " + dir + " stopped: " + ex.Message); }
        }

        static string First(Entry e) { foreach (var f in e.files.Values) return f; return null; }

        static string Stamp(Entry e)
        {
            long h = 17;
            foreach (var f in e.files.Values) { var i = new FileInfo(f); h = h * 31 + i.Length; h = h * 31 + i.LastWriteTimeUtc.Ticks; }
            string txt = First(e) != null ? Path.Combine(Path.GetDirectoryName(First(e)), e.track.id + ".txt") : null;
            if (txt != null && File.Exists(txt)) h = h * 31 + new FileInfo(txt).LastWriteTimeUtc.Ticks;
            return h.ToString("x");
        }

        static void Level(string id, double lufs)
        {
            foreach (var e in All) if (e.folder && string.Equals(e.track.id, id, StringComparison.OrdinalIgnoreCase)) e.loudest = lufs;
        }

        // ================= the sound of one track =================

        /// <summary>The two clips a deck plays, ready.</summary>
        public sealed class Pair
        {
            public Entry entry;
            public AudioClip amb, top;
            public bool stem;
            public string error;
            public bool done;
            public float seconds;
        }

        /// <summary>Load a track's two layers without holding a frame up. <paramref name="p"/>.done when it is over.</summary>
        public static IEnumerator Load(Entry e, Pair p)
        {
            float t0 = Time.realtimeSinceStartup;
            p.entry = e;
            var top = e.Top;
            p.stem = top == MusicLayer.Dnb;
            if (!e.folder)
            {
                p.amb = e.clips[MusicLayer.Ambient];
                p.top = e.clips[top];
                foreach (var c in new[] { p.amb, p.top })
                {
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
                yield return FromFile(e.files[MusicLayer.Ambient], (c, x) => { a = c; err = err ?? x; });
                if (err == null) yield return FromFile(e.files[top], (c, x) => { b = c; err = err ?? x; });
                p.amb = a; p.top = b; p.error = err;
            }
#endif
            if (p.error == null && p.amb.frequency != p.top.frequency) p.error = "the two files have different sample rates";
            if (p.error == null && Mathf.Abs(p.amb.samples - p.top.samples) > p.amb.frequency / 2) p.error = "the two files are not equally long";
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
        static IEnumerator FromFile(string path, Action<AudioClip, string> got)
        {
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) { yield return FromWav(path, got); yield break; }
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.OGGVORBIS))
            {
                var h = (DownloadHandlerAudioClip)req.downloadHandler;
                h.compressed = true;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { got(null, Path.GetFileName(path) + ": " + req.error); yield break; }
                var c = h.audioClip;
                if (c == null || c.samples <= 0) { got(null, Path.GetFileName(path) + ": not an OGG the game can read"); yield break; }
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

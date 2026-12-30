using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MUSIC FOLDER DROPS NOTHING WITHOUT A WORD (12-30, the owner: "I added two tracks from the musician, but can't
    /// get them to play. Placeholder is the only option"). Folders of small files made here, in the temporary folder:
    /// an MP3 alone, a WAV without a level name, two levels as WAV, names that cannot work, an empty folder. What the
    /// game plays of each, what CHECK.txt says, and what the TRACK row says of it. Nothing is played.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only this, for a shared sandbox: seconds, no scene build. Writes PSXRacing_selftest_music.txt.</summary>
        public static void RunMusicFolder()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            Guard(nameof(TestMusicFolder), TestMusicFolder);
            Line(failures == 0 ? "MUSIC FOLDER SELF-TEST OK" : "MUSIC FOLDER SELF-TEST FAILED (" + failures + ")");
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_music.txt"), log.ToString());
        }

        static void TestMusicFolder()
        {
            Line("MUSIC FOLDER: what is played, what is said of the rest");
            string root = Path.Combine(Application.temporaryCachePath, "MusicFolderTest");
            string envWas = System.Environment.GetEnvironmentVariable("PSX_MUSIC_DIR");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            try
            {
                MusicNames();
                string empty = MusicRoom(root, "empty");
                bool standIn = MusicEmpty(root, empty);
                MusicMp3Alone(MusicRoom(root, "mp3"));
                MusicNoLevelName(MusicRoom(root, "one"));
                MusicTwoLevels(MusicRoom(root, "two"));
                MusicWrongNames(MusicRoom(root, "wrong"), standIn);
                MusicCannotPlay(MusicRoom(root, "broken"), standIn);
                MusicNote(MusicRoom(root, "note"));
                MusicRows();
                MusicSilentEnd(MusicRoom(root, "end"));
                MusicRealFiles(System.Environment.GetEnvironmentVariable("PSX_MUSIC_ENDS"));
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("PSX_MUSIC_DIR", envWas);
                MusicLibrary.All.Clear(); MusicLibrary.NotUsed.Clear();
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        // ---- the cases ----

        static void MusicNames()
        {
            string bad = "";
            foreach (var (name, level, id) in new[]
            {
                ("Night_AMBIENT", MusicLayer.Ambient, "Night"), ("Night Shift - full", MusicLayer.Full, "Night Shift"), ("night-dnb", MusicLayer.Dnb, "night"),
                ("Say No_DNB", MusicLayer.Dnb, "Say No"), ("Say No_DRUMS", MusicLayer.Dnb, "Say No"),
                ("Rain over the old bridge no drums", MusicLayer.None, "Rain over the old bridge no drums"),
                ("Rain over the old bridge with drums", MusicLayer.None, "Rain over the old bridge with drums"),
                ("Silence_no_drums", MusicLayer.None, "Silence_no_drums"), ("Silence", MusicLayer.None, "Silence"), ("Silence (no drums)", MusicLayer.None, "Silence (no drums)"),
            })
            {
                var l = MusicTrack.Split(name, out string got);
                if (l != level || got != id) bad += " \"" + name + "\" is " + l + " of \"" + got + "\";";
            }
            Check(bad.Length == 0, "the level at the end of a name is found, and \"no drums\" is not the drums", bad);
        }

        /// <summary>True: this project has no real track built in, so the stand-in is what plays without a folder.</summary>
        static bool MusicEmpty(string root, string dir)
        {
            MusicScan(dir);
            bool standIn = MusicLibrary.All.Count > 0 && MusicLibrary.All.All(e => e.track.placeholder);
            Check(MusicLibrary.All.All(e => !e.folder) && MusicLibrary.NotUsed.Count == 0, "an empty folder: nothing from it, nothing to say", MusicLibrary.All.Count + " tracks");
            MusicLibrary.CheckFolder(dir);
            Check(Directory.GetFiles(dir).Length == 0, "an empty folder stays empty", string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
            string gone = Path.Combine(root, "not there");
            MusicScan(gone);
            MusicLibrary.CheckFolder(gone);
            Check(!Directory.Exists(gone) && MusicLibrary.NotUsed.Count == 0, "no folder at all is no trouble");
            if (standIn) Check(MusicPlayer.TrackHelp().StartsWith("What plays now."), "the TRACK row speaks of no files", MusicPlayer.TrackHelp());
            return standIn;
        }

        static void MusicMp3Alone(string dir)
        {
            const string Name = "Rain over the old bridge no drums";
            SilentMp3(Path.Combine(dir, Name + ".mp3"), 300);
            var e = MusicOnly(dir, Name);
            string said = MusicCheckText(dir);
            Check(said.Contains(Name + "   OK") && said.Contains("one level") && said.Contains("short gap") && !said.Contains("NOT USED"),
                  "CHECK.txt: an MP3 of one level is right as it is", said);
            Check(File.Exists(Path.Combine(dir, Name + ".txt")) && File.ReadAllText(Path.Combine(dir, Name + ".txt")).StartsWith("title = " + Name + "\r\n"),
                  "its text file is there to fill in, with the file's name for a title");
            string check = Path.Combine(dir, "CHECK.txt");
            var at = File.GetLastWriteTimeUtc(check);
            System.Threading.Thread.Sleep(30);
            MusicLibrary.CheckFolder(dir);
            Check(File.GetLastWriteTimeUtc(check) == at, "nothing changed, nothing is written again");
            if (e == null) return;
            var p = MusicLoad(e);
            Check(p.done && p.error == null && p.one && p.top == null && p.amb != null && p.amb.samples > 300 * 1152 / 2,
                  "Unity reads the MP3, and there is no second level to it", p.error ?? (p.amb != null ? p.amb.samples + " samples" : "nothing, done " + p.done));
            if (p.amb != null) Object.DestroyImmediate(p.amb);
        }

        static void MusicNoLevelName(string dir)
        {
            Wav(Path.Combine(dir, "Night_drive-2.wav"), 3f, 220f, 0.2f);
            var e = MusicOnly(dir, "Night_drive-2");
            string said = MusicCheckText(dir);
            Check(said.Contains("one level") && !said.Contains("there is no Night_drive-2_") && !said.Contains("BPM") && !said.Contains("NOT USABLE"),
                  "CHECK.txt asks a track of one level for no second file and no BPM", said);
            if (e != null)
            {
                var p = MusicLoad(e);
                Check(p.done && p.error == null && p.one && p.top == null && p.amb != null && p.amb.samples == 144000, "it loads alone", p.error ?? (p.amb != null ? p.amb.samples + " samples" : "nothing"));
                if (p.amb != null) Object.DestroyImmediate(p.amb);
            }
            // one file with a level's name counts the same way
            foreach (var n in new[] { "Dawn_AMBIENT.wav", "Dusk_FULL.wav" }) Wav(Path.Combine(dir, n), 3f, 330f, 0.2f);
            MusicScan(dir);
            var mine = MusicLibrary.All.Where(x => x.folder).ToList();
            Check(mine.Count == 3 && mine.All(x => x.OneLevel && x.Usable) && MusicLibrary.NotUsed.Count == 0 && mine.Any(x => x.track.id == "Dawn") && mine.Any(x => x.track.id == "Dusk"),
                  "an AMBIENT alone and a FULL alone are tracks of one level", string.Join(", ", mine.Select(x => x.track.id + " " + x.Base + "/" + x.Top)));
            Check(!MusicLibrary.AnyTwoLevels && MusicPlayer.DrumsHelp().Contains("one level"), "the DRUM & BASS row says that it has nothing to do", MusicPlayer.DrumsHelp());
        }

        static void MusicTwoLevels(string dir)
        {
            Wav(Path.Combine(dir, "Beat_AMBIENT.wav"), 4f, 220f, 0.1f);
            Wav(Path.Combine(dir, "Beat_FULL.wav"), 4f, 220f, 0.1f, 0.3f);
            MusicScan(dir);
            var e = MusicLibrary.All.FirstOrDefault(x => x.folder);
            Check(e != null && !e.OneLevel && e.Base == MusicLayer.Ambient && e.Top == MusicLayer.Full && MusicLibrary.AnyTwoLevels && MusicLibrary.NotUsed.Count == 0,
                  "two levels as WAV are one track of two levels", e != null ? e.Base + "/" + e.Top : "none");
            Check(MusicPlayer.DrumsHelp().StartsWith("IN RACES"), "the DRUM & BASS row says what it does");
            string said = MusicCheckText(dir);
            Check(said.Contains("same length to the sample") && said.Contains("no BPM") && !said.Contains("one level") && !said.Contains("MP3"), "CHECK.txt measures the two against each other", said);
            if (e != null)
            {
                var p = MusicLoad(e);
                Check(p.done && p.error == null && !p.one && !p.stem && p.amb != null && p.top != null && p.amb.samples == p.top.samples, "both levels load", p.error);
                if (p.amb != null) Object.DestroyImmediate(p.amb);
                if (p.top != null) Object.DestroyImmediate(p.top);
            }
            foreach (var n in new[] { "Beat_AMBIENT", "Beat_FULL" })
            {
                File.Delete(Path.Combine(dir, n + ".wav"));
                SilentMp3(Path.Combine(dir, n + ".mp3"), 300);
            }
            said = MusicCheckText(dir);
            Check(said.Contains("LOOK: ") && said.Contains("WAV is better"), "two levels as MP3: CHECK.txt warns of the gap", said);
        }

        static void MusicWrongNames(string dir, bool standIn)
        {
            Wav(Path.Combine(dir, "Beat_DNB.wav"), 1f, 220f, 0.2f);
            File.WriteAllText(Path.Combine(dir, "Beat.m4a"), "not read by the game");
            MusicScan(dir);
            Check(MusicLibrary.All.All(e => !e.folder) && MusicLibrary.NotUsed.Count == 2, "drums alone and an M4A are not played", MusicLibrary.NotUsed.Count + " not used");
            if (standIn) Check(MusicLibrary.All.All(e => e.track.placeholder) && MusicLibrary.All.Count > 0, "with no real track the stand-in stays");
            Check(MusicPlayer.TrackHelp().StartsWith("2 files in the Music folder are not used: see CHECK.txt there."), "the TRACK row says so", MusicPlayer.TrackHelp());
            string said = MusicCheckText(dir);
            Check(said.Contains("NOTHING HERE CAN BE PLAYED") && said.Contains("NOT USED: 2 files") && said.Contains("Beat_DNB.wav: ") && said.Contains("no Beat_AMBIENT") &&
                  said.Contains("Beat.m4a: ") && said.Contains("M4A"), "CHECK.txt is there without a track and names both, each with its reason", said);

            // beside a track that plays: one file too deep, one sent twice
            Wav(Path.Combine(dir, "Dawn.wav"), 1f, 220f, 0.2f);
            SilentMp3(Path.Combine(dir, "Dawn.mp3"), 50);
            Directory.CreateDirectory(Path.Combine(dir, "a", "b"));
            Wav(Path.Combine(dir, "a", "b", "Far.wav"), 1f, 220f, 0.2f);
            MusicScan(dir);
            var mine = MusicLibrary.All.Where(x => x.folder).ToList();
            Check(mine.Count == 1 && mine[0].track.id == "Dawn" && mine[0].files[MusicLayer.Ambient].EndsWith("Dawn.wav") && MusicLibrary.NotUsed.Count == 4,
                  "of the same track as WAV and MP3 the WAV plays", mine.Count + " played, " + MusicLibrary.NotUsed.Count + " not");
            Check(!MusicLibrary.All.Any(e => e.track.placeholder), "with one real track the stand-in is gone");
            said = MusicCheckText(dir);
            Check(said.Contains("NOT USED: 4 files") && said.Contains("Dawn.mp3: the game plays Dawn.wav") && said.Contains("Far.wav: it lies too deep") && said.Contains("Dawn   "),
                  "CHECK.txt names all four and the track", said);

            // and when they are taken away, CHECK.txt does not go on about them
            foreach (var f in Directory.GetFiles(dir)) if (!f.EndsWith("CHECK.txt")) File.Delete(f);
            Directory.Delete(Path.Combine(dir, "a"), true);
            said = MusicCheckText(dir);
            Check(said.Contains("There is no sound file here.") && !said.Contains("Beat"), "the files gone, CHECK.txt says that nothing is there", said);
        }

        static void MusicCannotPlay(string dir, bool standIn)
        {
            SilentMp3(Path.Combine(dir, "Only one.mp3"), 50);
            MusicScan(dir);
            var e = MusicLibrary.All.FirstOrDefault(x => x.folder);
            Check(e != null, "the one track of the folder is in the list");
            if (e == null) return;
            MusicLibrary.LeaveOut(e, "Only one.mp3: not an MP3 the game can read");     // what the player does when it does not load
            Check(!MusicLibrary.All.Contains(e) && MusicLibrary.NotUsed.Count == 1 && MusicPlayer.TrackHelp().StartsWith("1 file in the Music folder is not used: see CHECK.txt there."),
                  "a track that does not load leaves the list, and the TRACK row says so", MusicPlayer.TrackHelp());
            if (standIn) Check(MusicLibrary.All.Count > 0 && MusicLibrary.All.All(x => x.track.placeholder), "and the stand-in is back: the game does not fall silent");
            string check = Path.Combine(dir, "CHECK.txt"), said = "";
            for (int i = 0; i < 100 && !said.Contains("could not play it"); i++)     // written on a worker
            {
                System.Threading.Thread.Sleep(50);
                try { if (File.Exists(check)) said = File.ReadAllText(check); } catch (IOException) { }
            }
            Check(said.Contains("NOT USABLE") && said.Contains("could not play it") && said.Contains("not an MP3 the game can read"), "CHECK.txt has the reason", said);
        }

        static void MusicNote(string dir)
        {
            string read = Path.Combine(dir, "READ ME.txt"), when = Path.Combine(dir, "WHEN (example).txt"), check = Path.Combine(dir, "CHECK.txt");
            MusicLibrary.Offer(dir);
            Check(File.ReadAllText(read) == MusicLibrary.ReadMe && File.Exists(when), "a new folder gets the note and the table");
            File.WriteAllText(read, "TRY A TRACK HERE, WITHOUT A NEW BUILD\r\n\r\nan older game's words\r\n");
            File.WriteAllText(when, "his own"); File.WriteAllText(check, "as it was");
            MusicLibrary.Offer(dir);
            Check(File.ReadAllText(read) == MusicLibrary.ReadMe && File.ReadAllText(when) == "his own" && File.ReadAllText(check) == "as it was" && Directory.GetFiles(dir).Length == 3,
                  "an older note is written anew and nothing else is touched");
            File.WriteAllText(read, "a note of his own");
            MusicLibrary.Offer(dir);
            Check(File.ReadAllText(read) == "a note of his own", "a READ ME that is not the game's stays");
            Check(MusicLibrary.ReadMe.Contains("MP3") && MusicLibrary.ReadMe.Contains("CHECK.txt") && MusicLibrary.ReadMe.Contains("ONE FILE") && !MusicLibrary.ReadMe.Split('\n').Any(l => l.TrimEnd().Length > 116),
                  "the note speaks of MP3, one file and CHECK.txt, in lines that fit a window", MusicLibrary.ReadMe.Split('\n').Max(l => l.TrimEnd().Length));
        }

        /// <summary>The TRACK row on the real page, with many files not used: its first sentence whole, nothing cut, nothing scrolls.</summary>
        static void MusicRows()
        {
            var screenWas = MenuKit.ScreenSizeOverride;
            bool onWas = SettingsPaging.On, hadEvents = Object.FindAnyObjectByType<EventSystem>() != null;
            GameObject go = null;
            try
            {
                SettingsPaging.On = true;
                MusicLibrary.NotUsed.Clear();
                for (int i = 0; i < 12; i++) MusicLibrary.NotUsed.Add(new MusicLibrary.Unused { file = "x" + i + ".m4a", why = "test" });
                foreach (var size in SettingsScreens.Concat(new[] { (name: "tablet 1024x768", w: 1024, h: 768) }))
                {
                    MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                    SettingsPages.Main.Forget();
                    if (go != null) Object.DestroyImmediate(go);
                    go = new GameObject("MusicRowsTest");
                    var panel = go.AddComponent<SettingsPanel>();
                    panel.host = new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { }, openBench = () => { } };
                    panel.OpenPage((int)SettingsTab.Audio);
                    var row = Rows(panel).FirstOrDefault(r => r.name == "Btn_TRACK");
                    string shown = "no such row";
                    if (row != null)
                    {
                        panel.ShowRowHelp(row.GetComponent<SettingsHelpTag>().text);
                        shown = panel.GetComponentsInChildren<Text>(false).First(x => x.name == "Help").text;
                    }
                    Check(shown.StartsWith("12 files in the Music folder are not used: see CHECK.txt there.") && !shown.Contains("\u2026") && panel.HelpSpill <= 0f &&
                          panel.GetComponentsInChildren<ScrollRect>(true).Length == 0, size.name + ": the TRACK row's help says it whole", shown);
                    panel.Close();
                }
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (!hadEvents) { var es = Object.FindAnyObjectByType<EventSystem>(); if (es != null) Object.DestroyImmediate(es.gameObject); }
                SettingsPages.Main.Forget();
                SettingsPaging.On = onWas;
                MenuKit.ScreenSizeOverride = screenWas;
                MusicLibrary.NotUsed.Clear();
            }
        }

        // ---- the tools ----

        /// <summary>12-30: the silence at a track's end is left out when it repeats.</summary>
        static void MusicSilentEnd(string dir)
        {
            const int Rate = 48000;
            Wav(Path.Combine(dir, "Late_AMBIENT.wav"), 3f, 220f, 0.3f, 0f, 1.75f);
            Wav(Path.Combine(dir, "Late_FULL.wav"), 3.5f, 220f, 0.3f, 0.2f, 1.25f);
            Wav(Path.Combine(dir, "Own.wav"), 3f, 220f, 0.3f, 0f, 2f);
            File.WriteAllText(Path.Combine(dir, "Own.txt"), "title = Own\r\nloop end = 4\r\n");
            Wav(Path.Combine(dir, "Whole.wav"), 3f, 220f, 0.3f);
            SilentMp3(Path.Combine(dir, "Nothing.mp3"), 300);
            MusicScan(dir);
            (int from, int to, int len) Turn(string id)
            {
                var e = MusicLibrary.All.FirstOrDefault(x => x.track.id == id);
                if (e == null) { Check(false, "(the track " + id + " is in the list)"); return (0, 0, 0); }
                var p = MusicLoad(e);
                Check(p.error == null && p.amb != null, "(" + id + " loads)", p.error);
                if (p.amb == null) return (0, 0, 0);
                e.track.LoopSamples(p.amb.samples, p.amb.frequency, out int a, out int b, p.soundEnd);
                int n = p.amb.samples;
                foreach (var c in new[] { p.amb, p.top }) if (c != null) Object.DestroyImmediate(c);
                return (a, b, n);
            }
            var t = Turn("Late");
            Check(t.from == 0 && t.len == Mathf.RoundToInt(4.75f * Rate) && Mathf.Abs(t.to - 3.5f * Rate) < 200, "two layers, one silent for 1.75 s and one for 1.25 s at the end: it repeats where the later one ends", t.to / (float)Rate);
            t = Turn("Own");
            Check(t.to == 4 * Rate, "a loop end written in the text file is kept, silence or not", t.to / (float)Rate);
            t = Turn("Whole");
            Check(t.to == t.len, "a file with sound up to its end repeats whole", t.len - t.to);
            t = Turn("Nothing");
            Check(t.to == t.len && t.len > 0, "a file of nothing but silence is left alone", t.to);
        }

        /// <summary>PSX_MUSIC_ENDS = a folder of real tracks: where each file's sound ends as the game finds it, against the whole file decoded.</summary>
        static void MusicRealFiles(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            foreach (var f in Directory.GetFiles(dir).Where(x => x.EndsWith(".wav") || x.EndsWith(".mp3")))
            {
                AudioClip packed = null, open = null; int end = -1;
                MusicSteps(MusicLibrary.FromFile(f, (c, x) => packed = c));
                MusicSteps(MusicLibrary.FromFile(f, (c, x) => open = c, false));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                MusicSteps(MusicTail.SoundEnd(f, packed, x => end = x));
                double took = clock.Elapsed.TotalSeconds;
                var b = new float[open.samples * open.channels]; open.GetData(b, 0);
                int last = b.Length - 1; while (last >= 0 && Mathf.Abs(b[last]) <= MusicCheck.Silence) last--;
                float s = open.frequency; int heard = last / open.channels + 1;
                Check(end >= heard - 10 && end - heard < 0.08f * s, "real file " + Path.GetFileName(f) + ": the end is found (" + took.ToString("0.00") + " s)",
                      "found " + (end / s).ToString("0.000") + ", heard to " + (heard / s).ToString("0.000") + ", file " + (packed.samples / s).ToString("0.000") + " / " + (open.samples / s).ToString("0.000"));
                Object.DestroyImmediate(packed); Object.DestroyImmediate(open);
            }
        }

        static void MusicSteps(IEnumerator start)
        {
            var open = new Stack<IEnumerator>();
            open.Push(start);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (open.Count > 0 && clock.Elapsed.TotalSeconds < 60)
            {
                var top = open.Peek();
                if (top.Current is AsyncOperation busy && !busy.isDone) { System.Threading.Thread.Sleep(2); continue; }
                if (!top.MoveNext()) { open.Pop(); continue; }
                if (top.Current is IEnumerator inner) open.Push(inner);
                else if (top.Current == null) System.Threading.Thread.Sleep(1);
            }
        }

        static string MusicRoom(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

        /// <summary>The list as the game makes it at its start, with this folder in the place of the one beside the exe.</summary>
        static void MusicScan(string dir)
        {
            System.Environment.SetEnvironmentVariable("PSX_MUSIC_DIR", dir);
            MusicLibrary.Scan();
        }

        /// <summary>The folder holds one track of one level, called as its file is, and the stand-in is gone.</summary>
        static MusicLibrary.Entry MusicOnly(string dir, string name)
        {
            MusicScan(dir);
            var mine = MusicLibrary.All.Where(x => x.folder).ToList();
            Check(mine.Count == 1 && mine[0].OneLevel && mine[0].Usable && mine[0].track.ShownTitle == name && MusicLibrary.NotUsed.Count == 0,
                  "\"" + name + "\" is a track of one level under its own name", mine.Count + " tracks" + (mine.Count > 0 ? ", " + mine[0].track.ShownTitle : ""));
            Check(!MusicLibrary.All.Any(x => x.track.placeholder), "the stand-in is gone");
            return mine.FirstOrDefault();
        }

        static string MusicCheckText(string dir)
        {
            MusicLibrary.CheckFolder(dir);
            string f = Path.Combine(dir, "CHECK.txt");
            return File.Exists(f) ? File.ReadAllText(f) : "no CHECK.txt";
        }

        /// <summary>MusicLibrary.Load without a running game: its steps one after the other, half a minute at the most.</summary>
        static MusicLibrary.Pair MusicLoad(MusicLibrary.Entry e)
        {
            var p = new MusicLibrary.Pair();
            var open = new Stack<IEnumerator>();
            open.Push(MusicLibrary.Load(e, p));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (open.Count > 0 && clock.Elapsed.TotalSeconds < 30)
            {
                var top = open.Peek();
                if (top.Current is AsyncOperation busy && !busy.isDone) { System.Threading.Thread.Sleep(5); continue; }
                if (!top.MoveNext()) { open.Pop(); continue; }
                if (top.Current is IEnumerator inner) open.Push(inner);
                else if (top.Current == null) System.Threading.Thread.Sleep(1);
            }
            return p;
        }

        /// <summary>A tone, 48 kHz, 16 bit, stereo; <paramref name="drums"/>: a beat of noise over it.</summary>
        static void Wav(string path, float seconds, float hz, float level, float drums = 0f, float silence = 0f)
        {
            const int Rate = 48000;
            int sound = Mathf.RoundToInt(seconds * Rate), n = sound + Mathf.RoundToInt(silence * Rate);
            var rnd = new System.Random(7);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 4); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(n * 4);
                for (int i = 0; i < n; i++)
                {
                    float beat = Mathf.Exp(-(i % (Rate / 4)) / 2000f);
                    float v = level * Mathf.Sin(2f * Mathf.PI * hz * i / Rate) + drums * beat * ((float)rnd.NextDouble() * 2f - 1f);
                    short s = i < sound ? (short)(Mathf.Clamp(v, -1f, 1f) * 32767f) : (short)0;
                    w.Write(s); w.Write(s);
                }
            }
        }

        /// <summary>A true MP3 of silence, made by hand (no encoder here): frames of 128 kbit/s, 44.1 kHz, stereo, 1152
        /// samples each, with nothing in them.</summary>
        static void SilentMp3(string path, int frames)
        {
            const int FrameBytes = 144 * 128000 / 44100;
            var all = new byte[frames * FrameBytes];
            for (int i = 0; i < frames; i++)
            {
                int o = i * FrameBytes;
                all[o] = 0xFF; all[o + 1] = 0xFB; all[o + 2] = 0x90; all[o + 3] = 0x00;
            }
            File.WriteAllBytes(path, all);
        }
    }
}

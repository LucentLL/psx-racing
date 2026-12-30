using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ADDING A TRACK NEEDS NO CODE: drop its files in Assets/PSXRacing/Resources/Music and this does the rest.
    ///  - how the game keeps the sound: Vorbis, compressed in memory, own sample rate, loaded when it is needed;
    ///  - the text file with title, artist and BPM, when the track came without one;
    ///  - the check: same length to the sample, sample rate, loudness, silence at the ends, clipping, the loop,
    ///    the bars. The verdict is one line in the console per track (red when the game cannot use it) and the
    ///    whole of it is in Screenshots/music_check.txt of the project;
    ///  - the loudness, so that all tracks play equally loud (_measured.txt).
    /// Menu: PSX Racing / Music / Check the tracks. Command line: -executeMethod PSXRacing.EditorTools.MusicImport.CheckFromCommandLine
    /// (exit 1 when a track cannot be used).
    /// (Not an OnPreprocessAudio: that would import every sound of the game again.)
    /// </summary>
    public sealed class MusicImport : AssetPostprocessor, IPreprocessBuildWithReport
    {
        public const string Root = "Assets/PSXRacing/Resources/Music";
        const string Measured = Root + "/_measured.txt";
        const string ReportFile = "Screenshots/music_check.txt";

        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report)
        {
            // a track that cannot be read must not cost a build
            try { if (Directory.Exists(Root)) Check(); }
            catch (Exception e) { Debug.LogError("[Music] the check before the build stopped: " + e); }
        }

        static bool busy;

        static bool Mine(string p) => p.StartsWith(Root + "/", StringComparison.OrdinalIgnoreCase) && p != Measured &&
                                      (p.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (busy) return;
            bool any = false;
            foreach (var p in imported) any |= Mine(p);
            foreach (var p in deleted) any |= Mine(p);
            foreach (var p in moved) any |= Mine(p);
            if (any) Check();
        }

        [MenuItem("PSX Racing/Music/Check the tracks")]
        public static void CheckMenu()
        {
            if (File.Exists(Measured)) File.Delete(Measured);       // all of them again
            Check();
        }

        public static void CheckFromCommandLine()
        {
            bool ok = Check();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The import settings of one clip; true when something had to change.</summary>
        static bool Settings(string path)
        {
            var ai = AssetImporter.GetAtPath(path) as AudioImporter;
            if (ai == null) return false;
            var s = ai.defaultSampleSettings;
            bool right = s.loadType == AudioClipLoadType.CompressedInMemory && s.compressionFormat == AudioCompressionFormat.Vorbis &&
                         Mathf.Abs(s.quality - Quality) < 0.005f && s.sampleRateSetting == AudioSampleRateSetting.PreserveSampleRate &&
                         !s.preloadAudioData && ai.loadInBackground && !ai.forceToMono && !ai.ContainsSampleSettingsOverride("Android");
            if (right) return false;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = Quality;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            s.preloadAudioData = false;
            ai.defaultSampleSettings = s;
            ai.ClearSampleSettingOverride("Android");       // the phone plays the same
            ai.loadInBackground = true;
            ai.forceToMono = false;
            ai.SaveAndReimport();
            return true;
        }

        const float Quality = 0.75f;

        /// <summary>Set up, measure and judge every track of the folder. False when one of them cannot be used.</summary>
        public static bool Check()
        {
            if (busy || !Directory.Exists(Root)) return true;
            busy = true;
            bool ok = true;
            try
            {
                var had = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);       // id > id|lufs|stamp
                if (File.Exists(Measured))
                    foreach (var l in File.ReadAllLines(Measured)) { var p = l.Trim().Split('|'); if (p.Length >= 2) had[p[0]] = p; }
                var unused = new List<MusicLibrary.Unused>();
                var list = MusicLibrary.InFolder(Root, unused);
                var report = new StringBuilder("The tracks in " + Root + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n\r\n");
                var measured = new StringBuilder();
                foreach (var u in unused)
                {
                    string say = Path.GetFileName(u.file) + " is not used: " + u.why;
                    report.Append(say).Append("\r\n\r\n");
                    if (u.spare) Debug.LogWarning("[Music] " + say); else { Debug.LogError("[Music] " + say); ok = false; }
                }
                foreach (var e in list)
                {
                    string id = e.track.id;
                    foreach (var f in e.files.Values) Settings(Asset(f));
                    string txt = Root + "/" + id + ".txt";
                    if (!File.Exists(txt))
                    {
                        File.WriteAllText(txt, MusicTrack.Template(id, e.OneLevel));
                        AssetDatabase.ImportAsset(txt);
                        Debug.Log("[Music] " + txt + " was written: fill in the title, the artist and the BPM.");
                    }
                    string stamp = Stamp(e);
                    // the game's own stand-in (OGG) carries its number in the list
                    bool wav = true, mp3 = false;
                    foreach (var f in e.files.Values)
                    {
                        wav &= f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
                        mp3 |= f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
                    }
                    if (!wav)
                    {
                        string say = id + ": only WAV files are measured; send WAV for the check." + (mp3 && !e.OneLevel ? " " + MusicCheck.Mp3Gap : "");
                        if (had.TryGetValue(id, out var k)) measured.Append(id).Append('|').Append(k[1]).Append('\n');
                        if (!e.track.placeholder) Debug.LogWarning("[Music] " + say);
                        report.Append(say).Append("\r\n\r\n");
                        continue;
                    }
                    if (had.TryGetValue(id, out var h) && h.Length >= 4 && h[2] == stamp && h[3] == "ok")
                    {
                        measured.Append(string.Join("|", h)).Append('\n');
                        report.Append(id).Append(": checked before, not changed since.\r\n\r\n");
                        continue;
                    }
                    var r = MusicCheck.Run(e.track, e.files);
                    report.Append(r.Text()).Append("\r\n");
                    bool usable = r.verdict != MusicCheck.Verdict.NotUsable;
                    ok &= usable;
                    if (!double.IsNaN(r.loudest))
                        measured.Append(id).Append('|').Append(r.loudest.ToString("0.00", CultureInfo.InvariantCulture)).Append('|').Append(stamp)
                                .Append('|').Append(r.verdict == MusicCheck.Verdict.Ok ? "ok" : "look").Append('\n');
                    string line = "[Music] " + id + ": " + r.Word + "\n" + r.Text();
                    if (!usable) Debug.LogError(line);
                    else if (r.verdict == MusicCheck.Verdict.Warnings) Debug.LogWarning(line);
                    else Debug.Log(line);
                }
                string now = measured.ToString();
                if (list.Count > 0 && (!File.Exists(Measured) || File.ReadAllText(Measured).Replace("\r\n", "\n") != now))
                {
                    File.WriteAllText(Measured, now);
                    AssetDatabase.ImportAsset(Measured);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
                File.WriteAllText(ReportFile, report.ToString());
            }
            catch (Exception ex) { Debug.LogError("[Music] the check stopped: " + ex); ok = false; }
            finally { busy = false; }
            return ok;
        }

        static string Asset(string file)
        {
            string f = file.Replace('\\', '/');
            int i = f.IndexOf("Assets/", StringComparison.Ordinal);
            return i > 0 ? f.Substring(i) : f;
        }

        static string Stamp(MusicLibrary.Entry e)
        {
            long h = 17;
            var names = new List<string>(e.files.Values);
            names.Add(Root + "/" + e.track.id + ".txt");
            foreach (var f in names) if (File.Exists(f)) { var i = new FileInfo(f); h = h * 31 + i.Length; h = h * 31 + i.LastWriteTimeUtc.Ticks; }
            return h.ToString("x");
        }
    }
}

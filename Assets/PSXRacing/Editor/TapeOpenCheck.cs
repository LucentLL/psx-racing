using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT A BUILD MAKES OF A TAPE (12-30): the same script on two builds says in the same words what each reads, so that the two
    /// texts can be laid side by side (a tape from before in the new one, a new tape in the one before). PSX_TAPE_OPEN = a folder of
    /// COPIES. Each is loaded, its samples added up, sold (the footage block written anew) in a copy and read again; those whose road
    /// this project has are played on the deck from end to end. Report: PSXRacing_crash_tapeopen.txt.
    /// It asks only for what PC149 has too.
    /// </summary>
    public static class TapeOpenCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static readonly List<Tapes.Header> play = new List<Tapes.Header>();
        static string Work => Path.Combine(Path.GetDirectoryName(Application.dataPath), "TapeCheck", "Open");

        public static void Run()
        {
            log = new StringBuilder(); failures = 0; play.Clear();
            TitleScreen.Skip = true;
            string from = System.Environment.GetEnvironmentVariable("PSX_TAPE_OPEN");
            if (Directory.Exists(Work)) Directory.Delete(Work, true);
            Directory.CreateDirectory(Work);
            Tapes.DirOverride = Work;
            int first = -1;
            foreach (var file in Directory.GetFiles(from, "*.tape").OrderBy(f => f, System.StringComparer.Ordinal))
            {
                string name = Path.GetFileName(file), copy = Path.Combine(Work, name);
                File.Copy(file, copy);
                var h = Tapes.Load(copy, out var t, out var f, out string why);
                Say(name + ": " + (h == null ? "REFUSED (" + why + ")" : About(h, t, f)));
                if (h == null) { failures++; continue; }
                h.path = copy; h.way = Tapes.Way.Disc; h.usedDay = 9; h.usedBy = "THE SHOP";
                bool did = Tapes.Stamp(h);
                var again = Tapes.Load(copy, out t, out f, out why);
                Say("  sold: " + did + ", read again: " + (again == null ? "REFUSED (" + why + ")" : again.way + " to " + again.usedBy + " on day " + again.usedDay + ", " + About(again, t, f)));
                if (again == null || again.way != Tapes.Way.Disc) failures++;
                if (TapePlayback.Prime(again ?? h, out int scene, out why)) { play.Add(again ?? h); if (first < 0) first = scene; }
                else Say("  not played here: " + why);
                RaceHandoff.ClearAll(); TapePlayback.PendingPath = null;
            }
            if (play.Count == 0) { Finish(); EditorApplication.Exit(failures == 0 ? 0 : 1); return; }
            LifeSimManager.UseScratchSave("tapeopen");
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[first].path);
            TapePlayback.Prime(play[0], out _, out _);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("TapeOpenCheckRunner").AddComponent<TapeOpenCheckRunner>();
        }

        static string About(Tapes.Header h, List<float> t, List<List<RaceReplay.Frame>> f)
        {
            double sum = 0; foreach (var l in f) foreach (var k in l) sum += k.pos.x + 3.0 * k.pos.y + 7.0 * k.pos.z + k.rot.y + k.speedKmh + k.rpm * 0.01 + k.gear;
            return $"{h.venueId}, {h.cars.Count} cars, {t.Count} samples, {h.duration:0.00} s, day {h.day}, {h.result}, ${Tapes.Price(h)}, sum {sum:R}";
        }

        internal static void Say(string s) { log.AppendLine(s); Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[TapeOpen] " + s); }

        internal static void Finish()
        {
            CrashPlayCheck.Seen();
            log.AppendLine(failures == 0 ? "THEY ALL OPEN." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_crash_tapeopen.txt"), log.ToString());
            Tapes.DirOverride = null;
        }
    }

    public class TapeOpenCheckRunner : MonoBehaviour
    {
        int threw; string said = "";

        void Heard(string text, string stack, LogType type)
        {
            if (type == LogType.Exception) { threw++; if (said.Length < 600) said += " | " + text; }
            else if (type == LogType.Warning && (text.StartsWith("[Tape") || text.StartsWith("[Replay"))) { threw++; said += " | " + text; }
        }

        void Update() => CrashPlayCheck.Unseen();

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            Application.logMessageReceived += Heard;
            for (int i = 0; i < TapeOpenCheck.play.Count; i++)
            {
                var h = TapeOpenCheck.play[i];
                if (i > 0) TapePlayback.Play(h, out _);
                threw = 0; said = "";
                float until = Time.realtimeSinceStartup + 600f;
                yield return null;
                while (!(TapePlayback.Active && RaceReplay.Playing && TapePlayback.Current.path == h.path) && Time.realtimeSinceStartup < until) yield return null;
                var rp = RaceReplay.Instance;
                bool on = TapePlayback.Active && RaceReplay.Playing;
                string line = Path.GetFileName(h.path) + " on the deck: " + (on ? rp.TrackCount + " cars, " + rp.Duration.ToString("0.00") + " s" : "DOES NOT PLAY");
                if (on)
                {
                    var rate = typeof(RaceReplay).GetProperty("Rate");
                    // (from end to end, at the deck's scanning speed, and back)
                    rate.SetValue(rp, RaceReplay.ScanRate);
                    for (int k = 0; k < 6000 && rp.ReplayTime < rp.Duration - 0.3f && !rp.Paused; k++) yield return null;
                    rate.SetValue(rp, -RaceReplay.ScanRate);
                    for (int k = 0; k < 6000 && rp.ReplayTime > 0.3f; k++) yield return null;
                    rate.SetValue(rp, 1f);
                    rp.Hold = true;
                    foreach (float u in new[] { 0f, 0.5f, 1f })
                    {
                        rp.Seek(rp.Duration * u, hard: true);
                        for (int k = 0; k < 30; k++) yield return null;
                        Vector3 sum = Vector3.zero; int bent = 0;
                        for (int c = 0; c < rp.TrackCount; c++)
                        {
                            sum += rp.TrackCar(c).transform.position;
                            var b = rp.TrackCar(c).GetComponent<CarBody>();
                            if (b != null && b.bodyFilter != null && CrashBody.Rest(b.bodyFilter.sharedMesh) != b.bodyFilter.sharedMesh) bent++;
                        }
                        line += $"; at {u * 100f:0} %: {sum.x:0.0} {sum.y:0.0} {sum.z:0.0}, {bent} dented";
                    }
                }
                TapeOpenCheck.Say(line + "; " + threw + " faults" + said);
                if (!on || threw > 0) TapeOpenCheck.failures++;
            }
            Application.logMessageReceived -= Heard;
            RaceHandoff.ClearAll();
            TapeOpenCheck.Finish();
            EditorApplication.Exit(TapeOpenCheck.failures == 0 ? 0 : 1);
        }
    }
}

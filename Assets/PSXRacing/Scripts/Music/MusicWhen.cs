using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>What the game is doing, as far as the music cares.</summary>
    public enum MusicMoment
    {
        Title, Intro, Menu, OnFoot, Loading, Grid, Countdown, Race, Chase, FreeRoam, JobDrive, TestDrive, Results, Replay, Tape, Paused
    }

    /// <summary>How much of the track is heard: nothing, the ambient level, or the drum and bass over it.</summary>
    public enum MusicLevel { Off, Ambient, Full }

    /// <summary>
    /// WHEN WHICH LEVEL PLAYS. One table (<see cref="Rows"/>), one place (owner, 2026-12-22: "music during
    /// downtime, loading screens, etc can smoothly transition to races"). To change the game's own answer, change
    /// a line here; to try another without a build, put the same words in WHEN.txt in the Music folder beside the
    /// exe ("free roam = full 80") - <see cref="ReadText"/>.
    /// </summary>
    public static class MusicWhen
    {
        public struct Row
        {
            public MusicLevel level;
            /// <summary>Against the player's MUSIC volume.</summary>
            public float volume;
            /// <summary>Heard through the wall: the pause screen.</summary>
            public bool muffled;
            /// <summary>The fade starts at once and is short, not on a bar line.</summary>
            public bool quick;
        }

        static readonly Dictionary<MusicMoment, Row> Rows = new Dictionary<MusicMoment, Row>();
        static readonly Dictionary<string, MusicMoment> Words = new Dictionary<string, MusicMoment>();

        static MusicWhen() { Defaults(); }

        static void Set(MusicMoment m, string words, MusicLevel level, float volume, bool muffled = false, bool quick = false)
        {
            Rows[m] = new Row { level = level, volume = volume, muffled = muffled, quick = quick };
            Words[Key(words)] = m;
        }

        /// <summary>THE TABLE.</summary>
        public static void Defaults()
        {
            Rows.Clear(); Words.Clear();
            Set(MusicMoment.Title,     "title",      MusicLevel.Ambient, 1.00f);
            Set(MusicMoment.Intro,     "intro",      MusicLevel.Ambient, 0.80f);
            Set(MusicMoment.Menu,      "menus",      MusicLevel.Ambient, 1.00f);
            Set(MusicMoment.OnFoot,    "on foot",    MusicLevel.Ambient, 0.80f);
            Set(MusicMoment.Loading,   "loading",    MusicLevel.Ambient, 1.00f);
            Set(MusicMoment.Grid,      "grid",       MusicLevel.Ambient, 1.00f);
            Set(MusicMoment.Countdown, "countdown",  MusicLevel.Full,    1.00f);
            Set(MusicMoment.Race,      "race",       MusicLevel.Full,    1.00f);
            Set(MusicMoment.Chase,     "chase",      MusicLevel.Full,    1.00f);
            Set(MusicMoment.FreeRoam,  "free roam",  MusicLevel.Ambient, 0.80f);
            Set(MusicMoment.JobDrive,  "job drive",  MusicLevel.Ambient, 0.80f);
            // a test drive is for listening to the car: 21 of the 36 faults of a used car show at speed only
            Set(MusicMoment.TestDrive, "test drive", MusicLevel.Ambient, 0.45f);
            Set(MusicMoment.Results,   "results",    MusicLevel.Ambient, 1.00f);
            Set(MusicMoment.Replay,    "replay",     MusicLevel.Full,    1.00f);
            // a tape has the camcorder's own sound on it
            Set(MusicMoment.Tape,      "tape",       MusicLevel.Off,     0.00f, quick: true);
            Set(MusicMoment.Paused,    "pause",      MusicLevel.Ambient, 0.70f, muffled: true, quick: true);
        }

        public static Row Of(MusicMoment m) => Rows.TryGetValue(m, out var r) ? r : new Row { level = MusicLevel.Ambient, volume = 1f };

        /// <summary>The moments that belong to a race, for a track that plays in races only or menus only.</summary>
        public static bool IsRace(MusicMoment m) =>
            m == MusicMoment.Grid || m == MusicMoment.Countdown || m == MusicMoment.Race || m == MusicMoment.Chase || m == MusicMoment.Replay;

        /// <summary>A track is never changed under these unless the player asks for it.</summary>
        public static bool Busy(MusicMoment m) => IsRace(m) || m == MusicMoment.Paused;

        /// <summary>A rival chase or a street race met on the road: the mode that owns it sets this while it lasts.</summary>
        public static bool ChaseOn;

        // ================= reading the game =================

        static MusicMoment heldUnderPause = MusicMoment.Menu;

        /// <summary>What the game is doing this frame. Statics only: it runs every frame.</summary>
        public static MusicMoment Now()
        {
            if (PauseMenu.IsOpen || FocusGuard.Frozen) return MusicMoment.Paused;
            return heldUnderPause = Under();
        }

        /// <summary>The moment the pause screen lies over.</summary>
        public static MusicMoment BeforePause => heldUnderPause;

        static MusicMoment Under()
        {
            if (RaceHandoff.TitleScreen) return MusicMoment.Title;
            if (NewGameIntro.Instance != null) return MusicMoment.Intro;
            if (TapePlayback.Active) return RaceFlow.Covering ? MusicMoment.Loading : MusicMoment.Tape;
            if (RaceFlow.Covering || SceneGate.Waiting) return MusicMoment.Loading;
            var rm = RaceManager.Instance;
            if (rm != null)
            {
                if (RaceReplay.Playing) return MusicMoment.Replay;
                if (rm.State == RaceManager.RaceState.Finished || rm.PlayerOut) return MusicMoment.Results;
                if (RaceHandoff.Delivery) return MusicMoment.JobDrive;
                if (RaceHandoff.TestDrive) return MusicMoment.TestDrive;
                if (rm.State == RaceManager.RaceState.Racing) return MusicMoment.Race;
                // the grid's overview, and an old-style start still building the course
                bool held = RaceManager.HoldCountdown != null && RaceManager.HoldCountdown();
                return held ? MusicMoment.Grid : MusicMoment.Countdown;
            }
            if (City.CityMode.Instance != null)
            {
                if (ChaseOn) return MusicMoment.Chase;
                if (RaceHandoff.TestDrive) return MusicMoment.TestDrive;
                return RaceHandoff.CommuteLeg || RaceHandoff.Delivery ? MusicMoment.JobDrive : MusicMoment.FreeRoam;
            }
            return SceneManager.GetActiveScene().buildIndex <= 0 ? MusicMoment.Menu : MusicMoment.OnFoot;
        }

        // ================= the owner's own table =================

        static string Key(string s) => (s ?? "").Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");

        /// <summary>"race = full", "free roam = ambient 80", "tape = off". Returns the lines not understood.</summary>
        public static List<string> ReadText(string text)
        {
            var bad = new List<string>();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                int note = line.IndexOf('#');
                if (note >= 0) line = line.Substring(0, note).Trim();
                if (line.Length == 0) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0 || !Words.TryGetValue(Key(line.Substring(0, eq)), out var m)) { bad.Add(line); continue; }
                string v = line.Substring(eq + 1).Trim().ToLowerInvariant();
                var row = Rows[m];
                if (v.StartsWith("off") || v.StartsWith("no")) row.level = MusicLevel.Off;
                else if (v.StartsWith("amb")) row.level = MusicLevel.Ambient;
                else if (v.StartsWith("full") || v.StartsWith("dnb") || v.StartsWith("drum")) row.level = MusicLevel.Full;
                else { bad.Add(line); continue; }
                if (row.volume <= 0f && row.level != MusicLevel.Off) row.volume = 1f;
                var num = new StringBuilder();
                foreach (char c in v) if (char.IsDigit(c)) num.Append(c); else if (num.Length > 0) break;
                if (num.Length > 0 && int.TryParse(num.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pc))
                    row.volume = Mathf.Clamp(pc, 0, 150) / 100f;
                Rows[m] = row;
            }
            return bad;
        }

        /// <summary>The table as WHEN.txt has it (the file the game puts in the Music folder).</summary>
        public static string Text()
        {
            var sb = new StringBuilder("# Which level of the music plays when: off, ambient or full, and how loud in percent.\r\n" +
                                       "# Change a line, start the game again. Delete this file to go back to the game's own table.\r\n");
            foreach (var kv in Words)
            {
                var r = Rows[kv.Value];
                string name = kv.Value == MusicMoment.OnFoot ? "on foot" : kv.Value == MusicMoment.FreeRoam ? "free roam"
                            : kv.Value == MusicMoment.JobDrive ? "job drive" : kv.Value == MusicMoment.TestDrive ? "test drive" : kv.Key;
                sb.Append(name.PadRight(11)).Append("= ").Append(r.level == MusicLevel.Off ? "off" : r.level == MusicLevel.Full ? "full" : "ambient");
                if (r.level != MusicLevel.Off) sb.Append(' ').Append(Mathf.RoundToInt(r.volume * 100f));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }
    }
}

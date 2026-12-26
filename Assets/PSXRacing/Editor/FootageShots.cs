using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// RACE FOOTAGE's pages for the desk's picture tool (<see cref="DeskShots"/>, footage144-1225): the folder, the choice in
    /// its three forms, a used file, another career's, the discs, a magazine's page with and without a story. The recordings
    /// are made here, in a folder of the tool's own (Tapes.DirOverride): the player's are neither read nor written.
    ///   PSX_FOOTAGE=1 PSX_DESKSET=1 PSX_DESKSHOTS_ONLY=foot_
    /// </summary>
    internal static class FootageShots
    {
        static string dir;

        static Tapes.Header Head(LifeState s, string id, string venue, string name, int pos, int field, float margin, int daysAgo, Tapes.RaceKind kind, params (ushort tags, int value)[] clips)
        {
            var h = new Tapes.Header
            {
                id = id, venueId = venue, venueName = name, day = Mathf.Max(1, s.day - daysAgo), clock = 21f, hour = TimeOfDay.Night, result = "P" + pos + " OF " + field,
                finishPos = pos, fieldSize = field, margin = margin, won = pos == 1 && field > 1, topKmh = 190f, playerIndex = 0,
                ownerId = RaceFootage.MarkOf(s), ownerName = s.playerName, kind = kind,
            };
            var car = s.ActiveCar;
            for (int i = 0; i < field; i++) h.cars.Add(new Tapes.Car { specId = "x" + i, name = i == 0 && car != null ? car.displayName : "RIVAL " + i, player = i == 0 });
            if (clips.Length == 0) return h;
            h.course = new RaceCourse { laps = 1 };
            h.course.points.Add(new RacePoint { halfWidth = 5f, heading = Vector3.forward });
            h.clips.Add(new TapeClip { kind = TapeClip.Kind.Start });
            foreach (var c in clips) h.clips.Add(new TapeClip { kind = TapeClip.Kind.Checkpoint, tags = c.tags, value = c.value, kmh = 145f });
            h.clips.Add(new TapeClip { kind = TapeClip.Kind.Finish, kmh = 150f, value = 11 });
            return h;
        }

        static void Write(Tapes.Header h, float seconds, int order)
        {
            var times = new List<float>();
            var frames = new List<List<RaceReplay.Frame>>();
            for (int c = 0; c < h.cars.Count; c++) frames.Add(new List<RaceReplay.Frame>());
            for (int k = 0; k <= seconds; k++)
            {
                times.Add(k);
                for (int c = 0; c < h.cars.Count; c++) frames[c].Add(new RaceReplay.Frame { rot = Quaternion.identity, lean = Quaternion.identity });
            }
            string path = Path.Combine(dir, h.id + ".tape");
            using (var fs = File.Create(path)) Tapes.Write(fs, h, times, frames);
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc).AddMinutes(-order));
        }

        /// <summary>Fourteen recordings: more than a page of them, long names among them.</summary>
        static void Files(LifeState s)
        {
            dir = Path.Combine(Path.GetTempPath(), "psx_footage_shots");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            Tapes.DirOverride = dir;
            const ushort Pass = TapeClip.Pass, Door = TapeClip.Door, Slide = TapeClip.Slide, Led = TapeClip.Led, Crash = TapeClip.Crash, Spin = TapeClip.Spin;
            Write(Head(s, "good", "GillespieGap", "Gillespie Gap", 2, 4, 0.4f, 1, Tapes.RaceKind.Street, (Door, 22), ((ushort)(Pass | Slide), 51), (0, 11), (Door, 24)), 214, 0);
            Write(Head(s, "clean", "ChimneyRock", "Chimney Rock", 1, 4, 3f, 2, Tapes.RaceKind.Street, (Led, 20), (Led, 21), (Led, 22)), 188, 1);
            Write(Head(s, "mess", "BlueRidge", "Blue Ridge Parkway", 3, 4, 9f, 3, Tapes.RaceKind.Street, (Crash, -26), (Slide, 24), (Spin, -12)), 251, 2);
            Write(Head(s, "legal", "LakeLure", "Lake Lure US 64/74A", 1, 8, 0.31f, 4, Tapes.RaceKind.Sanctioned, (Pass, 40), (Led, 21)), 301, 3);
            Write(Head(s, "used", "LittleSwitzerland", "Little Switzerland", 1, 4, 0.8f, 5, Tapes.RaceKind.Street, (Pass, 40), (Led, 21)), 176, 4);
            Write(Head(s, "ran", "UptownLoop", "UPTOWN LOOP \u2014 I-277", 2, 4, 0.2f, 6, Tapes.RaceKind.Street, (Pass, 40), (Door, 21)), 167, 5);
            var dana = Head(s, "dana", "GillespieGap", "Gillespie Gap", 1, 2, 1.2f, 40, Tapes.RaceKind.Street, (Led, 21));
            dana.ownerId = "somebody"; dana.ownerName = "Dana"; dana.kind = Tapes.RaceKind.Street;
            Write(dana, 199, 6);
            for (int i = 0; i < 7; i++)
                Write(Head(s, "more" + i, "Sprint", i % 2 == 0 ? "INDEPENDENCE SPRINT \u2014 US 74" : "Parkway Overlook Hill Climb, Reverse", 1 + i % 4, 1 + i, 5f, 10 + i, i == 0 ? Tapes.RaceKind.Solo : Tapes.RaceKind.Street), 95 + 40 * i, 7 + i);
        }

        internal static void Use(LifeState s)
        {
            var saving = RaceFootage.Saving;
            RaceFootage.Saving = () => { };
            try
            {
                s.careerId = RaceFootage.MarkOfOld(s.playerName);
                int today = s.day = LifeRules.NewGameDay + 75;   // (the preview's career stands on its first day: no month before it)
                Files(s);
                var shelf = Tapes.Shelf();
                RaceFootage.Burn(s, shelf.Find(x => x.id == "used"), out _);
                s.day = today - 32;   // last month's cover: this month's is open
                RaceFootage.Publish(s, shelf.Find(x => x.id == "ran"), out _, out _);
                s.day = today;
            }
            finally { RaceFootage.Saving = saving; }
        }

        internal static IEnumerable<(string label, Action<LifeHomeScreen> set, bool night, Action<LifeState> before)> Pages()
        {
            const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            void Set(object o, string n, object v) => o.GetType().GetField(n, Inst).SetValue(o, v);
            Action<LifeHomeScreen> Folder(string id, bool choose = false, int page = 0) => s =>
            {
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "footage"); Set(s, "tapeSel", id); Set(s, "footChoose", choose); Set(s, "footPage", page);
            };
            Action<LifeHomeScreen> Mag(string id) => s => { Set(s, "pcView", "site"); Set(s, "pcPlace", id); };
            yield return ("foot_folder", Folder("good"), false, Use);
            yield return ("foot_choice", Folder("good", true), false, Use);
            yield return ("foot_choice_no", Folder("mess", true), false, Use);
            yield return ("foot_choice_legal", Folder("legal", true), false, Use);
            yield return ("foot_choice_clean_dark", Folder("clean", true), true, Use);
            yield return ("foot_used", Folder("used"), false, Use);
            yield return ("foot_other", Folder("dana"), false, Use);
            yield return ("foot_page2_dark", Folder("more5", false, 1), true, Use);
            yield return ("foot_empty", Folder(""), false, s => { Use(s); foreach (var f in Directory.GetFiles(dir, "*.tape")) File.Delete(f); });
            yield return ("foot_cds", s => { Set(s, "pcView", "win"); Set(s, "pcWinKey", "cds"); }, false, s =>
            {
                Use(s);
                for (int i = 0; i < 24; i++) s.discs.Add(new FootageDisc { id = "d" + i, title = i % 2 == 0 ? "Gillespie Gap, 2nd of 4" : "Parkway Overlook Hill Climb, Reverse, 4th of 8", price = 48 + 31 * i, day = s.day - i });
            });
            yield return ("foot_cds_none", s => { Set(s, "pcView", "win"); Set(s, "pcWinKey", "cds"); }, false, s => { Use(s); s.discs.Clear(); });
            yield return ("foot_mag", Mag(RaceFootage.StreetMagId), false, s =>
            {
                Use(s);
                var saving = RaceFootage.Saving;
                RaceFootage.Saving = () => { };
                try { RaceFootage.Publish(s, Tapes.Shelf().Find(x => x.id == "good"), out _, out _); }
                finally { RaceFootage.Saving = saving; }
            });
            yield return ("foot_mag_legal", Mag(RaceFootage.LegalMagId), false, Use);
            // the counter is a page of the house, not of the computer: the flat sizes alone
            yield return ("footstore", s => Set(s, "tab", "videostore"), false, s =>
            {
                Use(s);
                for (int i = 0; i < 24; i++) s.discs.Add(new FootageDisc { id = "d" + i, title = i % 2 == 0 ? "Gillespie Gap, 2nd of 4" : "Parkway Overlook Hill Climb, Reverse, 4th of 8", price = 48 + 31 * i, day = s.day - i });
            });
        }

        /// <summary>The same files and nine discs, for the desk's play check (DeskPlayCheck.OnTheGlass); Done() after it.</summary>
        internal static void ForPlay(LifeState s)
        {
            Use(s);
            for (int i = 0; i < 24; i++) s.discs.Add(new FootageDisc { id = "d" + i, title = "Gillespie Gap, 2nd of 4", price = 48 + i, day = s.day - 1 - i });
        }

        internal static void Done()
        {
            Tapes.DirOverride = null;
            try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>THE RESULTS after a race (RaceResults), one page for every sort of race, on a copy of his career.</summary>
    public static partial class DebugBenchPreview
    {
        internal static int resultsFaults;

        static List<RaceResults.Came> Field(int cars, int you, bool strip = false, bool dnf = false, List<string> who = null)
        {
            var list = new List<RaceResults.Came>();
            var names = who ?? new List<string> { "KENJI", "TASHA", "BIG RON", "SPIDER", "NADIA", "SMOKEY", "ODELL", "MAMA LIZ" };
            string one = RaceHandoff.ClubRace ? RaceHandoff.ClubOpponent : RaceHandoff.RivalAlias; int next = 0;
            var all = CarCatalog.All.Where(c => c != null && !string.IsNullOrEmpty(c.name)).OrderByDescending(c => c.name.Length).Take(3).Concat(CarCatalog.All.Where(c => c != null && c.name != null).Skip(20)).ToList();
            var mine = LifeSimManager.State.ActiveCar;
            float t = strip ? 13.412f : 193.204f;
            for (int i = 1; i <= cars; i++)
            {
                bool me = i == you, last = dnf && i == cars, far = !strip && i == (dnf ? cars - 1 : cars) && cars > 4;
                float gap = (i - 1) * (strip ? 0.31f : 2.417f) + (i > 1 ? 0.112f : 0f);
                list.Add(new RaceResults.Came
                {
                    you = me, outOf = last, place = last ? "-" : i.ToString(), driver = me ? "YOU" : !string.IsNullOrEmpty(one) ? one : names[next++],
                    car = me && mine != null ? mine.displayName.ToUpperInvariant() : all[i].name.ToUpperInvariant(),
                    time = last ? "DNF" : far ? "ON THE ROAD" : strip ? (t + gap).ToString("0.000") : "3:" + (t - 180f + gap).ToString("00.000"),
                    gap = last || far ? "" : strip ? (98 - i * 3) + " MPH" : i > 1 ? "+" + gap.ToString("0.000") : "",
                });
            }
            return list;
        }

        static int shot;

        /// <summary>What the race left on the screen: PSX_RESULTS_BACK = pictures, one after the other ("day.jpg|snow.png|night.png").</summary>
        static GameObject Behind(Transform on, int n)
        {
            var files = (Environment.GetEnvironmentVariable("PSX_RESULTS_BACK") ?? "").Split('|').Where(File.Exists).ToArray();
            if (files.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            tex.LoadImage(File.ReadAllBytes(files[n / 3 % files.Length]));
            var c = MenuKit.Canvas(on, "BehindCanvas", 100);
            var rt = MenuKit.Stretch(c.transform, "Behind", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, Color.white);
            UnityEngine.Object.DestroyImmediate(rt.GetComponent<Image>());
            rt.gameObject.AddComponent<RawImage>().texture = tex;
            return c.gameObject;
        }

        internal static void ShootResults(string dir, string his, string older, string only)
        {
            resultsFaults = 0; shot = 0;
            Directory.CreateDirectory(dir);
            var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            void Page(string label, string file, Func<LifeState, (List<RaceResults.Came>, bool)> set, bool career = true)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(file));
                typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, s);
                LifeSimManager.Save();
                RaceHandoff.ClearAll();
                RaceHandoff.FromLifeSim = career; RaceHandoff.ResultReady = true; RaceHandoff.CarId = s.activeCar; RaceHandoff.CalendarDay = s.day; RaceHandoff.MetersDriven = 5000f;
                try
                {
                    var (order, laps) = set(s);
                    RaceHandoff.FieldSize = Mathf.Max(1, order.Count);
                    string was = JsonUtility.ToJson(s);
                    var sheet = career ? RaceSheet.Of(s) : null;
                    RaceResults.Clubs(order, sheet);
                    if (JsonUtility.ToJson(s) != was) { resultsFaults++; Debug.LogError("[Results] " + label + ": the career was written to"); }
                    foreach (var size in sizes)
                    {
                        var cam = NewStage(size.Item2, size.Item3, out var rt);
                        MenuKit.ScreenSizeOverride = new Vector2(size.Item2, size.Item3);
                        var page = RaceResults.Staged(order, sheet, laps);
                        var behind = Behind(page.transform, shot++);
                        Repoint(cam, size.Item2, size.Item3);
                        Canvas.ForceUpdateCanvases();
                        string where = label + "/" + size.Item1;
                        var off = new List<string>();
                        foreach (var x in page.GetComponentsInChildren<RectTransform>(false)) if (x.GetComponent<Graphic>() != null && x.name != "Behind" && !Inside(x)) off.Add(x.name);
                        if (off.Count > 0) { resultsFaults++; Debug.LogError("[Results] " + where + " OFF THE CANVAS - " + string.Join(", ", off)); }
                        int before = LifeHomePreview.clipCount;
                        LifeHomePreview.ReportClippedText(cam, where, size.Item2, size.Item3);
                        resultsFaults += LifeHomePreview.clipCount - before;
                        Snap(cam, rt, size.Item2, size.Item3, Path.Combine(dir, "results_" + label + "_" + size.Item1 + ".png"));
                        UnityEngine.Object.DestroyImmediate(page.gameObject);
                    }
                    // what the page says is what the way home writes
                    if (career)
                    {
                        LifeRules.ApplyRaceResult(s);
                        int cost = s.money - sheet.after;
                        Debug.Log("[Results] " + label + ": the page says " + sheet.before + " to " + sheet.after + ", at home it is " + s.money + "; " + string.Join(" | ", sheet.pay.Select(p => p.what + " " + p.value)) + "; " + sheet.title + " / " + sheet.note + " / " + sheet.rows.Count + " rows");
                        if (cost != 0) { resultsFaults++; Debug.LogError("[Results] " + label + ": the balance differs by " + cost); }
                    }
                }
                catch (Exception e) { resultsFaults++; Debug.LogError("[Results] " + label + ": " + e); }
                finally { RaceHandoff.ClearAll(); MenuKit.ScreenSizeOverride = Vector2.zero; }
            }
            int At(string id) => TrackCatalog.TryIndexOf(id, out int i) ? i : TrackCatalog.FirstOffered();
            Page("6_cup", his, s =>
            {
                var e = s.evEntries[0]; var ev = Events.ById(e.id);
                s.day = Events.RaceDay(ev, e.edition, 1); s.slotIndex = Events.RaceSlot(ev, 1);
                RaceHandoff.EventKey = e.Key; RaceHandoff.EventRace = 1; RaceHandoff.FinishPos = 1; RaceHandoff.TrackIndex = Events.VenueOf(ev, 1); RaceHandoff.FieldSize = 8;
                return (Field(8, 1), true);
            });
            Page("6_street", his, s =>
            {
                RaceHandoff.PurseWin = 1200; RaceHandoff.FinishPos = 3; RaceHandoff.TrackIndex = At("BlowingRock"); RaceHandoff.DamageScore = 30f; RaceHandoff.FieldSize = 8;
                return (Field(8, 3, dnf: true), false);
            });
            foreach (bool squad in new[] { false, true })
                Page(squad ? "6_club4" : "6_club", older, s =>
                {
                    var am = Clubs.ById("american");
                    Clubs.MatchOf(s, am, s.day);
                    int guard = 0;
                    var m = s.clubMatches.Find(x => x.club == am.id && !x.done && x.form != Clubs.FormPairs);
                    while (m == null && guard++ < 40) { s.day++; Clubs.Tick(s); m = s.clubMatches.Find(x => x.club == am.id && !x.done && x.form != Clubs.FormPairs); }
                    var at = s.clubRoads.Find(h => (Clubs.FormOn(Clubs.TrackOf(h.road)) == Clubs.FormTeam) == squad);
                    at.club = m.other; m.road = at.road; m.holder = at.club; m.form = Clubs.FormOn(Clubs.TrackOf(at.road)); m.rows.Clear();
                    s.day = m.day; s.slotIndex = am.raceSlot;
                    Clubs.Lineup(s, m); Clubs.TakeStart(s, m);
                    RaceHandoff.ClubRace = true; RaceHandoff.ClubRaceClub = am.id; RaceHandoff.ClubRaceDay = m.day; RaceHandoff.TrackIndex = Clubs.TrackOf(m.road); RaceHandoff.PurseWin = Clubs.PurseFor(am, m.day); RaceHandoff.FinishPos = 1;
                    if (!squad) { RaceHandoff.ClubOpponent = m.rows.First(r => r.a == Blacklist.PlayerKey).b; return (Field(2, 1), false); }
                    int side = Clubs.SideOf(m), us = 2, them = side + 1;
                    RaceHandoff.ClubPlaces = m.rows.Where(r => r.a != Blacklist.PlayerKey).Select(r => r.ours ? us++ : them++).ToList();
                    RaceHandoff.FieldSize = 2 * side;
                    return (Field(2 * side, 1, who: m.rows.Where(r => r.a != Blacklist.PlayerKey).OrderBy(r => r.ours ? 0 : 1).Select(r => r.a).ToList()), false);
                });
            foreach (bool won in new[] { true, false })
                Page(won ? "6_list" : "6_bet", his, s =>
                {
                    s.streetRep = 60f;
                    var board = Blacklist.Board(s); var her = board[board.Count - 3];
                    s.blChallenge = new RankChallenge { alias = her.alias, openedDay = s.day, deadlineDay = s.day + 3, trackIndex = At("BlowingRock"), youLegs = 1, themLegs = 1, bet = won ? 0 : 5000 };
                    RaceHandoff.RivalAlias = her.alias; RaceHandoff.PurseWin = 2500; RaceHandoff.FinishPos = won ? 1 : 2; RaceHandoff.FieldSize = 2; RaceHandoff.TrackIndex = At("BlowingRock");
                    return (Field(2, won ? 1 : 2), false);
                });
            Page("6_solo", his, s =>
            {
                RaceHandoff.RecordRun = true; RaceHandoff.RunClean = true; RaceHandoff.RunClass = 0; RaceHandoff.TrackIndex = At("LittleSwitzerland"); RaceHandoff.RaceTimeSeconds = 262.345f; RaceHandoff.FinishPos = 1;
                return (Field(1, 1), true);
            });
            Page("6_drag", his, s => { RaceHandoff.PurseWin = 600; RaceHandoff.FinishPos = 2; RaceHandoff.FieldSize = 2; RaceHandoff.TrackIndex = At("EmeraldIsle"); return (Field(2, 2, strip: true), false); });
            Page("6_arcade", his, s => { RaceHandoff.FinishPos = 2; RaceHandoff.TrackIndex = At("UptownLoop"); return (Field(6, 2), true); }, false);
            Debug.Log("[Results] pages -> " + dir + ", faults " + resultsFaults);
        }
    }
}

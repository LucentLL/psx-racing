using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One car he drove: how far and how often. It stays when the car is sold.</summary>
    [Serializable]
    public class DriverCar { public string id = "", spec = "", name = ""; public float miles; public int races, wins; }

    /// <summary>An event he raced, kept when the calendar has long forgotten it (Events.KeepDays): his places race by race, 0 = not run.</summary>
    [Serializable]
    public class DriverCup { public string key = "", name = ""; public int day; public bool street; public List<int> places = new List<int>(); }

    /// <summary>Something done for the first time: what, and the date as the calendar writes it.</summary>
    [Serializable]
    public class DriverFirst { public string id = "", when = ""; }

    /// <summary>
    /// THE DRIVER'S OWN FILE (owner, 2026-12-31, slides 7-9: a player profile with "stats like car clubs registered to, rankings for each, accolades, event
    /// trophies, miles driven, cars bought, cars sold, cars totaled ... What is the driver's reputation (clean, dirty, reckless)"). Save version 42.
    ///
    /// Two sources. What was driven (miles, hits, tracks, top speed) is counted from the race itself, from <see cref="since"/> on: a career from before
    /// has no such numbers, and the page says since when it counts. What happened (cars bought, sold and written off, places, firsts) stands in the calendar's
    /// log since day one; it is read once, line by line (<see cref="CatchUp"/>), so an older career loses nothing.
    /// </summary>
    [Serializable]
    public class DriverFile
    {
        /// <summary>The first day the counting on the road covers; 0 = not begun.</summary>
        public int since;
        /// <summary>The career was older than the counting when it began.</summary>
        public bool late;
        // ---- counted on the road ----
        public int races, clean, caused, taken, walls;
        public float miles, topMph;
        public string topCar = "";
        public List<string> tracks = new List<string>();
        public List<DriverCar> cars = new List<DriverCar>();
        public int won, lost;
        // ---- read out of the calendar ----
        public int readTo, bought, sold, junked, totaled, kept, placed, podiums, quits, features;
        public List<DriverFirst> firsts = new List<DriverFirst>();
        public List<DriverCup> cups = new List<DriverCup>();

        /// <summary>The file, with everything the calendar has seen up to now.</summary>
        public static DriverFile Of(LifeState s)
        {
            if (s.file == null) s.file = new DriverFile();
            if (s.file.since <= 0) Begin(s, s.day > LifeRules.NewGameDay || s.streetRacesTotal > 0);
            CatchUp(s, false);
            return s.file;
        }

        /// <summary>The counting begins: with the career, or on the day an older one is loaded for the first time.</summary>
        public static void Begin(LifeState s, bool old)
        {
            if (s.file == null) s.file = new DriverFile();
            if (s.file.since > 0) return;
            s.file.since = Mathf.Max(1, s.day);
            s.file.late = old;
            CatchUp(s, old);
        }

        // =================== the race ===================

        /// <summary>A drive is banked (LifeRules.ApplyRaceResult): its miles always, the rest when it was a race against others.</summary>
        public static void AfterDrive(LifeState s, OwnedCar car, float meters, bool race, bool ran, List<(string what, int money)> money)
        {
            var f = Of(s);
            float mi = Mathf.Max(0f, meters) / LifeRules.MetersPerMile;
            f.miles += mi;
            DriverCar mine = null;
            if (car != null)
            {
                mine = f.cars.Find(c => c.id == car.id);
                if (mine == null) f.cars.Add(mine = new DriverCar { id = car.id });
                mine.spec = car.specId; mine.name = car.displayName;
                mine.miles += mi;
            }
            if (race || ran)
            {
                var t = TrackCatalog.At(RaceHandoff.TrackIndex);
                if (t != null && !f.tracks.Contains(t.id)) f.tracks.Add(t.id);
                float mph = DriveTally.TopKmh * 0.621371f;
                if (mph > f.topMph) { f.topMph = mph; f.topCar = car != null ? car.displayName : ""; }
            }
            if (race)
            {
                f.races++;
                f.caused += DriveTally.Caused; f.taken += DriveTally.Taken; f.walls += DriveTally.Walls;
                if (DriveTally.Caused == 0 && DriveTally.Walls == 0) f.clean++;
                if (mine != null) { mine.races++; if (RaceHandoff.FinishPos == 1) mine.wins++; }
            }
            if (money != null) foreach (var (_, m) in money) { if (m > 0) f.won += m; else f.lost -= m; }
            DriveTally.Begin();
        }

        // =================== the calendar ===================

        static readonly Regex Bought = new Regex(@"^bought .+ \$[\d,]+ down"), Placed = new Regex(@"\bP(\d+)/(\d+)\b"), Won = new Regex(@"(?:won |/\d+ - )\$([\d,]+)");

        /// <summary>The lines of the log that were not read yet. <paramref name="money"/>: with the prizes of the races before the counting began.</summary>
        static void CatchUp(LifeState s, bool money)
        {
            var f = s.file; var log = s.calendarLog;
            if (f.readTo > log.Count) f.readTo = log.Count;
            for (; f.readTo < log.Count; f.readTo++)
            {
                string line = log[f.readTo] ?? "";
                int cut = line.IndexOf(": ", StringComparison.Ordinal);
                if (cut < 0) continue;
                f.Read(line.Substring(0, cut), line.Substring(cut + 2), money);
            }
            foreach (var e in s.evEntries) f.Cup(s, e);
            foreach (var b in s.recBoards) if (b != null && b.all != null && b.all.ms > 0) f.Track(TrackRecords.TrackOf(b.key));
        }

        void Track(string id) { if (!string.IsNullOrEmpty(id) && TrackCatalog.TryIndexOf(id, out _) && !tracks.Contains(id)) tracks.Add(id); }
        void First(string id, string when) { if (!firsts.Exists(x => x.id == id)) firsts.Add(new DriverFirst { id = id, when = when }); }
        public string When(string id) { var x = firsts.Find(y => y.id == id); return x != null ? x.when : ""; }

        void Read(string when, string t, bool money)
        {
            if (Bought.IsMatch(t)) { bought++; First("car", when); return; }
            if (t.StartsWith("part-exchanged the ")) { bought++; sold++; First("car", when); return; }
            if (t.StartsWith("sold ") && !t.StartsWith("sold a ")) { sold++; return; }
            if (t.StartsWith("junked the ") || t.Contains(" went for salvage")) { junked++; return; }
            if (t.Contains(" is a write-off")) { totaled++; return; }
            if (t.Contains(" on a salvage title")) { kept++; return; }
            if (t.StartsWith("quit ") || t.StartsWith("out of ") && t.Contains("(DNF)")) { quits++; return; }
            if (t.Contains(" ran your race")) { features++; First("magazine", when); return; }
            if (t.Contains("track record", StringComparison.OrdinalIgnoreCase) && !t.Contains("track times")) First("record", when);
            if (t.StartsWith("welcome to the ", StringComparison.OrdinalIgnoreCase) && t.Contains("club", StringComparison.OrdinalIgnoreCase)) First("club", when);
            if (t.Contains("YOU TAKE #")) First("list", when);
            if (t.StartsWith("race ") || t.StartsWith("YOU TAKE #"))
            {
                if (t.StartsWith("race on the road") || t.StartsWith("race free roam")) return;
                var p = Placed.Match(t);
                bool duel = t.StartsWith("race BEAT ") || t.StartsWith("race LOST TO ");
                if (p.Success || duel)
                {
                    int place = p.Success ? int.Parse(p.Groups[1].Value) : t.StartsWith("race BEAT ") ? 1 : 2, field = p.Success ? int.Parse(p.Groups[2].Value) : 2;
                    First("race", when);
                    placed++;
                    if (place == 1) First("win", when);
                    if (place == 1 || field > 3 && place <= 3) { podiums++;   // (a race of two won is one too: more wins than podiums would read as a mistake)
                        First("podium", when); }
                }
                if (money) { var m = Won.Match(t); if (m.Success) won += int.Parse(m.Groups[1].Value.Replace(",", "")); }
            }
        }

        /// <summary>An event's places, as long as the calendar has them.</summary>
        void Cup(LifeState s, EventEntry e)
        {
            var ev = e != null ? Events.ById(e.id) : null;
            if (ev == null || !e.place.Exists(p => p > 0)) return;
            string key = e.id + "#" + e.edition;
            var c = cups.Find(x => x.key == key);
            if (c == null) cups.Add(c = new DriverCup { key = key });
            c.name = ev.name; c.street = ev.street;
            c.places.Clear();
            for (int i = 0; i < ev.races.Length; i++)
            {
                int p = i < e.place.Count ? e.place[i] : 0;
                c.places.Add(p > 0 ? p : 0);
                if (p <= 0) continue;
                c.day = Events.RaceDay(ev, e.edition, i);
                int at = Events.VenueOf(ev, i);
                if (at >= 0) Track(TrackCatalog.At(at).id);
            }
            if (Swept(c)) First("cup", LifeRules.LogDate(c.day));
        }

        /// <summary>Every race of the event won.</summary>
        public static bool Swept(DriverCup c) => c.places.Count > 0 && c.places.TrueForAll(p => p == 1);
        public static int Best(DriverCup c) { int b = 0; foreach (int p in c.places) if (p > 0 && (b == 0 || p < b)) b = p; return b; }

        // =================== what they say about him ===================

        /// <summary>How many counted races it takes before anybody has an opinion.</summary>
        public const int Known = 3;

        /// <summary>The kind of driver he is, and the one fact that says so.</summary>
        public static (string word, string why) Kind(LifeState s)
        {
            var f = s.file ?? new DriverFile();
            if (f.races < Known)
            {
                int left = Known - f.races;
                return ("NOT KNOWN YET", (left == 1 ? "ONE MORE RACE" : left + " MORE RACES") + " AND PEOPLE HAVE AN OPINION");
            }
            float hits = f.caused / (float)f.races, walls = f.walls / (float)f.races, clean = f.clean / (float)f.races;
            string quick = s.streetRacesTotal > 0 && s.streetRacesWon * 2 >= s.streetRacesTotal ? " AND QUICK" : "";
            if (hits >= 4f) return ("RECKLESS", One(hits) + " HITS CAUSED A RACE");
            if (walls >= 3f) return ("WILD", One(walls) + " TIMES A RACE INTO THE WALL");
            if (hits >= 2f) return ("DIRTY" + quick, One(hits) + " HITS CAUSED A RACE");
            if (clean >= 0.7f) return ("CLEAN" + quick, f.clean + " OF " + f.races + " RACES WITHOUT A SCRATCH ON ANYBODY");
            return ("HARD BUT FAIR", One(hits) + (One(hits) == "1.0" ? " HIT" : " HITS") + " CAUSED A RACE, " + f.clean + " OF " + f.races + " CLEAN");
        }

        public static string One(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The car driven the farthest since the counting began; null before the first drive.</summary>
        public DriverCar Favorite() { DriverCar b = null; foreach (var c in cars) if (b == null || c.miles > b.miles) b = c; return b != null && b.miles >= 0.05f ? b : null; }

        /// <summary>What he likes, in the clubs' own words: where most of his cars come from, and VINTAGE or FUTURE when most of them are.</summary>
        public static string Likes(LifeState s)
        {
            var specs = new List<CarSpec>(); var seen = new HashSet<string>();
            foreach (var c in s.cars) if (c != null && seen.Add(c.id)) specs.Add(CarCatalog.Get(c.specId));
            if (s.file != null) foreach (var c in s.file.cars) if (seen.Add(c.id)) specs.Add(CarCatalog.Get(c.spec));
            specs.RemoveAll(x => x == null);
            if (specs.Count == 0) return "";
            string from = "", age = "";
            int most = 0;
            foreach (string id in new[] { "american", "japanese", "euro" }) { int n = Count(id); if (n > most) { most = n; from = Clubs.ById(id).shortName; } }
            foreach (string id in new[] { "vintage", "future" }) if (Count(id) * 2 > specs.Count) age = Clubs.ById(id).shortName;
            int Count(string id) { var d = Clubs.ById(id); return d == null ? 0 : specs.FindAll(x => d.Fits(x)).Count; }
            if (most * 2 <= specs.Count) from = specs.Count > 1 ? "A BIT OF EVERYTHING" : from;
            return from + (age.Length > 0 ? (from.Length > 0 ? ", " : "") + age : "");
        }
    }
}

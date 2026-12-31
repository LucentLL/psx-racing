using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A CLUB MATCH DRIVEN TO THE END (clubs152), inside the race check: PSX_RACE_CLUBMATCH=1 hands the race over as the club's line does (four against
    /// four, he sixth of his club), PSX_RACE_OUT=B (or A) retires the leading car of that club after PSX_RACE_OUTAT seconds (60). It says who stands where
    /// on the grid, how long each car he came up to stood in his way (his own club's, the other's), who touched him, what the sheet at the finish says, and whether the
    /// career books the same: eight places, the score, the road.
    /// </summary>
    static class ClubMatchRace
    {
        public static bool On => System.Environment.GetEnvironmentVariable("PSX_RACE_CLUBMATCH") == "1";
        static void Say(string t) => RacePlayCheck.Note("MATCH " + t);
        static ClubDef club; static ClubMatch match; static int rankWas, moneyWas;

        public static void Hand(int track)
        {
            club = Clubs.ById("american"); LifeSimManager.UseScratchSave("clubmatchrace"); var s = LifeSimManager.State;
            CarSpec spec = null; foreach (var x in CarCatalog.All) if (spec == null && x != null && club.Fits(x) && !x.IsRaceCar && x.modelYear < 1999 && CarSpec.ToHp(x.hp) > 280) spec = x;
            s.cars.Clear(); var car = CarMarket.MakeOwnedCar(s, spec, 95, 1000f, spec.price); car.fuel = 95f; s.activeCar = car.id; s.money = 5000; s.playerJob = ""; s.clubs.Clear();
            s.clubs.Add(new ClubStanding { id = club.id, member = true }); var bo = Clubs.Board(s, club); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(5, me);
            s.day = 12; s.dutyFrom = Duty.Ord(12, 0); s.clubRoads.Clear(); s.clubMatches.Clear(); Clubs.EnsureRoads(s);
            match = Clubs.MatchOf(s, club, 17); var hold = Clubs.HoldOf(s, Clubs.RoadOf(TrackCatalog.At(track))); if (match == null || hold == null) { RacePlayCheck.Check(false, "a match on this road"); return; }
            if (hold.club == club.id) hold.club = match.other; match.road = hold.road; match.holder = hold.club; match.form = Clubs.FormOn(track); match.rows.Clear();
            s.day = 17; s.slotIndex = club.raceSlot; s.dutyFrom = Duty.Ord(17, club.raceSlot);
            RaceHandoff.CarId = car.id; RaceHandoff.CarSpecId = spec.id; RaceHandoff.PurseWin = Clubs.PurseFor(club, 17); var opp = Clubs.RaceOpponent(s, club, 17); RaceHandoff.OpponentSpecIds = opp.spec.id; RaceHandoff.OpponentSkills = "0.95";
            RaceHandoff.ClubRace = true; RaceHandoff.ClubOpponent = opp.alias; RaceHandoff.ClubRaceDay = 17; RaceHandoff.ClubRaceClub = club.id;
            Clubs.TakeStart(s, match); Clubs.FillMatch(match); Clubs.BeginRace(s, club); rankWas = Clubs.PlayerRank(s, club); moneyWas = s.money;
            Say(club.shortName + " against " + Clubs.ById(match.other).shortName + " for " + match.road + ", " + Clubs.FormWords(match) + "; he drives " + spec.name + "; " + string.Join(", ", match.rows.Select(r => (r.ours ? "ours " : "theirs ") + r.a)));
        }

        sealed class Pass { public float near = -1f, asked, faster; public bool done; }
        static readonly Dictionary<CarController, Pass> passes = new Dictionary<CarController, Pass>(); static readonly Dictionary<string, int> touches = new Dictionary<string, int>(); static readonly List<string> over = new List<string>();
        static string Who(RaceManager rm, CarController c) => c == rm.playerCar ? "YOU" : TeamRace.Tag(c).Replace(" - ", "");

        public static IEnumerator Watch(RaceManager rm, CarController you)
        {
            passes.Clear(); touches.Clear(); over.Clear();
            void Hit(CollisionResponder who, float speed, bool hard, string what)
            {
                var c = who.GetComponentInParent<CarController>(); if (c == null || speed < 0.5f || what != you.name && c != you) return;
                var o = c == you ? rm.allCars.Find(x => x != null && x.name == what) : c; if (o == null || o == you) return;
                string k = (TeamRace.Mate(o) ? "ours " : "theirs ") + Who(rm, o); touches[k] = touches.TryGetValue(k, out int n) ? n + 1 : 1;
            }
            CollisionResponder.HitReported += Hit;
            // ---- the grid ----
            var grid = new List<(float along, float side, string who)>(); var fwd = you.transform.forward; var right = you.transform.right;
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) { var d = c.transform.position - you.transform.position; grid.Add((Vector3.Dot(d, fwd), Vector3.Dot(d, right), (c == you ? "OURS " : TeamRace.Mate(c) ? "ours " : "THEIRS ") + Who(rm, c))); }
            grid.Sort((a, b) => b.along.CompareTo(a.along)); Say("GRID, front to back (meters before him, to his right): " + string.Join("; ", grid.Select(g => $"{g.who} {g.along:0}/{g.side:+0;-0;0}")));
            RacePlayCheck.Check(grid.Count == 8 && grid[7].who.StartsWith("OURS YOU") && grid.Take(7).Count(g => g.who.StartsWith("ours")) == 3, "eight cars on the grid, three of his club among them, he at the back", grid.Count);
            // ---- the drive ----
            string outOf = System.Environment.GetEnvironmentVariable("PSX_RACE_OUT") ?? ""; float at = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_OUTAT") ?? "", out float v) ? v : 60f, t0 = Time.time; float said = 0f;
            while (rm.State == RaceManager.RaceState.Racing)
            {
                yield return new WaitForFixedUpdate(); float dt = Time.fixedDeltaTime;
                foreach (var c in rm.allCars)
                {
                    if (c == null || c == you || rm.IsRetired(c)) continue; if (!passes.TryGetValue(c, out var p)) passes[c] = p = new Pass(); if (p.done) continue;
                    var l = c.transform.InverseTransformPoint(you.transform.position);
                    if (l.z < 0f && l.z > -16f && Mathf.Abs(l.x) < 7f && you.forwardSpeed > c.forwardSpeed - 0.5f) { if (p.near < 0f) p.near = Time.time; p.asked += dt; p.faster = Mathf.Max(p.faster, you.forwardSpeed - c.forwardSpeed); }
                    if (p.near >= 0f && l.z > 5f && l.z < 40f && Mathf.Abs(l.x) < 12f) { p.done = true; over.Add($"{(TeamRace.Mate(c) ? "ours" : "theirs")} {Who(rm, c)} at {Time.time - t0:0} s, {p.asked:0.0} s close behind"); }
                }
                if (outOf.Length > 0 && Time.time - t0 > at)
                {
                    var o = rm.allCars.Where(c => c != null && c != you && !rm.IsRetired(c) && TeamRace.Mate(c) == (outOf == "A")).OrderBy(c => rm.GetPosition(c)).FirstOrDefault(); outOf = "";
                    if (o != null) { Say($"taken out at {Time.time - t0:0} s by the test: {Who(rm, o)}, place {rm.GetPosition(o)}"); rm.RetireCar(o); }
                }
                if (Time.time - t0 > said) { said += 20f; var sc = TeamRace.Score(rm); Say($"{Time.time - t0:0} s: {sc.us} - {sc.them}, he is {rm.GetPosition(you)}; " + Order(rm)); }
            }
            Say("at his finish: " + Order(rm)); yield return new WaitForSecondsRealtime(0.5f);
            foreach (var t in Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None)) if (t.text.Contains("FINISH!")) Say("SHEET: " + t.text.Replace("\n", " / "));
            CollisionResponder.HitReported -= Hit;
        }
        static string Order(RaceManager rm) => string.Join(" ", rm.allCars.Where(c => c != null).OrderBy(c => rm.IsRetired(c) ? 99 : rm.GetPosition(c)).Select(c => (rm.IsRetired(c) ? "OUT" : rm.GetPosition(c).ToString()) + ":" + (c == rm.playerCar ? "[A]YOU" : (TeamRace.Mate(c) ? "[A]" : "[B]") + Who(rm, c).Split(' ').Last())));

        public static void End(RaceManager rm, CarController you)
        {
            Say("he went past: " + (over.Count == 0 ? "nobody" : string.Join("; ", over))); Say("still before him or never reached: " + string.Join("; ", passes.Where(p => !p.Value.done).Select(p => (TeamRace.Mate(p.Key) ? "ours " : "theirs ") + Who(rm, p.Key) + (p.Value.near >= 0f ? $" ({p.Value.asked:0.0} s close behind)" : ""))));
            Say("touches with him: " + (touches.Count == 0 ? "none" : string.Join(", ", touches.Select(t => t.Key + " " + t.Value))));
            var s = LifeSimManager.State; if (!RaceHandoff.ResultReady) { RacePlayCheck.Check(false, "his race has a result"); return; }
            var pl = RaceHandoff.ClubPlaces; int his = RaceHandoff.FinishPos; Say("places: he " + his + ", the others in the order of the rows " + (pl == null ? "none" : string.Join(" ", pl)));
            var all = new List<int> { his }; if (pl != null) all.AddRange(pl); var home = all.Where(p => p > 0).OrderBy(p => p).ToList();
            RacePlayCheck.Check(pl != null && pl.Count == 7 && home.Distinct().Count() == home.Count && home[home.Count - 1] == home.Count && all.Count(p => p == 0) == rm.allCars.Count(c => rm.IsRetired(c)), "eight places, each once, and 0 for a car that is out", string.Join(" ", all));
            string sheet = Clubs.FinishSheet(s, his, pl, RaceHandoff.PurseWin); int worth = home.Sum(p => Clubs.MatchPoints[p - 1]); string line = LifeRules.ApplyRaceResult(s) ?? ""; var m = Clubs.MatchOf(s, club, 17);
            RacePlayCheck.Check(m.done && m.us + m.them == worth && sheet.StartsWith(club.shortName + " " + m.us + " - " + m.them) && line.StartsWith(club.shortName + " " + m.us + " - " + m.them), "the points of the cars at home add up, the same at the finish and in the career", m.us + " + " + m.them + " of " + worth + "; " + sheet.Replace("\n", " / "));
            var hold = Clubs.HoldOf(s, m.road); RacePlayCheck.Check(hold.club == (m.us > m.them ? club.id : m.other), "the winner has the road", hold.road + " " + hold.club); Say("booked: " + line + "; #" + m.from + " to #" + m.to + ", money " + (s.money - moneyWas) + "; " + s.clubNews.LastOrDefault());
        }
    }
}

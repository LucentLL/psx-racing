using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A CLUB'S DRAG NIGHT AT THE STRIP (dragnight-1230): the same line, tree and slip as in an event; whom he runs comes from the club's board. In an ordinary
    /// week he picks, three runs at most; in a match week it is his one pair of the five. The rules and the book are <see cref="Clubs"/>' (Clubs.Strip.cs).
    /// </summary>
    public sealed class DragNight : DragMeet
    {
        public readonly ClubDef club; public readonly ClubNight night;
        /// <summary>The five pairs of a match; null in an ordinary week.</summary>
        public List<DragLadder.Pair> pairs { get; private set; }
        /// <summary>The words of his last run, for the head of the sheet; null before the first.</summary>
        public string said { get; private set; }
        DragLadder.Racer next; readonly List<CarSpec> cars = new List<CarSpec>();

        DragNight(LifeState s, ClubDef c, ClubNight n) : base(s)
        {
            club = c; night = n; Draw();
            if (n.match) foreach (var p in pairs) { if (!p.a.you) cars.Add(p.a.spec); cars.Add(p.b.spec); }
            else foreach (var e in Clubs.Board(s, c)) if (!e.IsPlayer) cars.Add(Clubs.CrewRacer(c, e.alias).spec);
            Debug.Log($"[DragNight] {c.name}, day {n.day}, {(n.match ? "match against " + Clubs.FixtureOpponent(c, n.day).name : "own crew")}: he is #{Clubs.PlayerRank(s, c)}, {n.who.Count} runs so far, next {(Next != null ? Next.name + " (" + Next.spec.id + ", " + Next.dial.ToString("0.00") + " s)" : "nobody")}");
        }
        static bool Career => RaceHandoff.FromLifeSim && RaceHandoff.FreeRoam && !RaceHandoff.Delivery && !ArcadeMode.Active && Edition.HasCareer;
        /// <summary>The night this drive goes to (RaceHandoff.DragClub), or null.</summary>
        internal static DragNight Take()
        {
            if (!Career) return null; var s = LifeSimManager.State; var c = Clubs.ById(RaceHandoff.DragClub); var n = Clubs.BeginNight(s, c); if (n == null) return null; Keep(); return new DragNight(s, c, n);
        }
        /// <summary>He has driven there himself in the block of his club's drag night, in a car the club takes: he is in it.</summary>
        internal static DragNight ComeBy(LifeState s)
        {
            if (!Career) return null; var car = s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar; var c = Clubs.RacesDueNow(s).Find(x => Clubs.AtStrip(x, s.day) && Clubs.Fits(x, car)); if (c == null) return null;
            RaceHandoff.DragClub = c.id; var m = Take(); if (m != null) m.swap = true; else RaceHandoff.DragClub = ""; return m;
        }
        void Draw() { pairs = night.match ? Clubs.StripMatch(s, club, night.day) : null; next = Clubs.NightLive(night) ? Clubs.NightRacer(s, club, night) : null; }

        public override bool Live => Clubs.NightLive(night);
        public override int Round => night.who.Count;
        public override string RoundName => night.match ? "YOUR PAIR" : "RUN " + Mathf.Min(Clubs.NightRuns, night.who.Count + 1) + " OF " + Clubs.NightRuns;
        public override string Name => club.name + (night.match ? " MATCH" : " NIGHT");
        public override string SheetWord => "BOARD";
        public override string SheetLine => night.match ? "THE MATCH" : "THE CLUB'S BOARD";
        public override string RainWord => "NOTHING IS LOST";
        public override IEnumerable<CarSpec> Cars => cars;
        public override DragLadder.Racer Next => Live ? next : null;
        /// <summary>He wants to run this one: the other car is his from here on.</summary>
        public void Pick(string alias) { if (alias == night.pick || !Clubs.CanPick(s, club, night, alias)) return; night.pick = alias; Draw(); swap = true; Keep(); }

        public override void Runs() { if (!Live || night.on) return; night.on = true; Keep(); }
        public override string Over(DragClock c, int mine, bool alone)
        {
            if (!Live) return null; bool won = Won(c, mine, alone, out bool again, out float my, out float his); string who = Next != null ? Next.name : "?";
            if (again) { night.on = false; Keep(); return "NO WINNER: IT IS RUN AGAIN"; }
            int was = Clubs.PlayerRank(s, club); said = Clubs.NightRun(s, club, night, won, my, his); Draw(); swap = Live; Keep(); int now = Clubs.PlayerRank(s, club);
            Debug.Log($"[DragNight] against {who}: {(won ? "won" : "lost")}{(alone ? ", alone" : "")}; {said}; next {(Next != null ? Next.name : "nobody")}");
            if (night.match) { var m = Clubs.MatchStands(pairs); return (won ? "YOUR PAIR IS WON" : "YOUR PAIR IS LOST") + ": " + (m.us > m.them ? "THE MATCH IS YOURS, " : "THE MATCH IS THEIRS, ") + m.us + " - " + m.them; }
            return won ? now < was ? "YOU TAKE #" + now + " OFF " + who : "YOU BEAT " + who : now > was ? who + " TAKES #" + was + " OFF YOU" : who + " WINS";
        }
        public override string LeaveCost()
        {
            if (!night.match) return null; var m = Clubs.MatchStands(pairs); return "Your pair is lost if you do not run it, and the match ends " + m.us + " - " + (m.them + 1) + ".";
        }
    }
}

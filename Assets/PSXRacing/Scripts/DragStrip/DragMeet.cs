using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DRAG EVENT HE IS AT (dragevent-1230). The strip, the line, the tree and the slip are the ones of any other visit; this says whom he meets, counts
    /// his rounds and writes each of them into the career the moment it is over, so that whatever happens to the game he goes on where he was.
    /// The rules are <see cref="Events"/>' (Events.Drag.cs), the pairs <see cref="DragLadder"/>'s.
    /// </summary>
    public sealed class DragMeet
    {
        public readonly LifeState s; public readonly EventDef ev; public readonly EventEntry entry;
        /// <summary>The eight, and who has beaten whom so far.</summary>
        public DragLadder ladder { get; private set; }
        /// <summary>What the event came to for him; null while he is in it.</summary>
        public string result { get; private set; }
        /// <summary>He still has a round to run.</summary>
        public bool Live => Events.PlaceOf(entry, 0) == Events.Pending;
        public int Round => entry.dragWon;
        public string RoundName => DragLadder.RoundWord(entry.dragWon);
        /// <summary>"RUNNER-UP".</summary>
        public string PlaceName => Live ? null : DragLadder.PlaceWord(Events.PlaceOf(entry, 0));
        public int Prize => entry.prize != null && entry.prize.Count > 0 ? entry.prize[0] : 0;
        /// <summary>The other car on the grounds is still the one he has beaten: the next one has to be put there, behind a black screen.</summary>
        public bool swap;
        readonly CarSpec spec; readonly float dial;

        DragMeet(LifeState s, EventDef ev, EventEntry e)
        {
            this.s = s; this.ev = ev; entry = e; var car = s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar; spec = CarCatalog.Get(car); dial = Promise(car, spec); Draw();
            if (e.dragSeed <= 0 && ladder.You != null) { e.dragSeed = ladder.You.seed; Keep(); }
            Debug.Log($"[DragMeet] {ev.name}, running {e.edition + 1}, {(Live ? DragLadder.RoundWord(e.dragWon) : "over")}: he is number {e.dragSeed} of {ladder.racers.Count} ({dial:0.00} s promised), " +
                      string.Join(", ", ladder.racers.ConvertAll(r => r.seed + " " + r.name + " " + (r.spec != null ? r.spec.id : "?") + " " + r.dial.ToString("0.00"))));
        }
        /// <summary>What his car promises as it is built: seven parts of tuning do not change a ladder that stands (EventEntry.dragSeed).</summary>
        public static float Promise(OwnedCar car, CarSpec spec) => spec == null ? 15f : DragLadder.Quarter(car != null ? Upgrades.EffectiveHp(car, spec) : spec.hp, spec.kg, spec.drv);

        /// <summary>The event this drive goes to, once his career and his car are there; null: an ordinary visit.</summary>
        public static DragMeet Begin()
        {
            if (string.IsNullOrEmpty(RaceHandoff.DragEvent) || !RaceHandoff.FromLifeSim || ArcadeMode.Active || !Edition.HasCareer) return null;
            var s = LifeSimManager.State; var e = Events.DragEntry(s, out var ev); return e == null ? null : new DragMeet(s, ev, e);
        }
        /// <summary>He has driven there himself, in the block of an event he has signed up for, in a car it takes: he is in it.</summary>
        public static DragMeet Arrive()
        {
            if (!string.IsNullOrEmpty(RaceHandoff.DragEvent) || !RaceHandoff.FromLifeSim || !RaceHandoff.FreeRoam || RaceHandoff.Delivery || ArcadeMode.Active || !Edition.HasCareer) return null;
            var s = LifeSimManager.State; var d = Events.DueNow(s); if (!d.Valid || !d.ev.drag || Events.CarRefusal(d.ev, s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar, d.entry) != null) return null;
            RaceHandoff.DragEvent = d.entry.Key; Events.Begin(s, d); var m = Begin(); if (m != null) { m.swap = true; Keep(); } return m;
        }
        static void Keep() => LifeSimManager.Save();
        void Draw() => ladder = DragLadder.Of(ev, entry.edition, entry, spec, dial);

        /// <summary>Whom he meets now; null when it is over for him.</summary>
        public DragLadder.Racer Next => Live ? ladder.Next : null;

        /// <summary>The tree runs. From here on a run that never comes back is a round lost.</summary>
        public void Runs() { if (!Live || entry.dragOn) return; Events.DragUnderWay(entry); Keep(); }

        /// <summary>His run is over. alone: nobody stood in the other lane, and whoever gets away has the round. Returns the words for it.</summary>
        public string Over(DragClock c, int mine, bool alone)
        {
            if (!Live) return null; var me = c.lane[mine]; var him = c.lane[1 - mine]; int w = c.Winner; string round = RoundName; var other = Next;
            bool again = alone ? !me.Gone : w < 0; if (again) { Events.DragAgain(entry); Keep(); Debug.Log($"[DragMeet] {round}: no winner, it is run again"); return "NO WINNER: " + round + " IS RUN AGAIN"; }
            bool won = alone || w == mine; float T(DragClock.Lane l) => l.Finished ? (float)l.Et(DragClock.B1320) : 0f;
            result = Events.DragRound(s, ev, entry, won, T(me), T(him), s.FindCar(RaceHandoff.CarId) ?? s.ActiveCar); Draw(); swap = Live; Keep();
            Debug.Log($"[DragMeet] {round} against {(other != null ? other.name : "?")}: {(won ? "won" : "lost")}{(alone ? ", alone" : "")}{(result != null ? "; " + result : ", next " + (Next != null ? Next.name + " (" + Next.spec.id + ")" : "?"))}");
            return !won ? "YOU ARE OUT IN " + (Round == 0 ? round : "THE " + round) : result != null ? "YOU HAVE WON THE " + ev.name : "YOU WIN " + (Round == 1 ? round : "THE " + round);
        }

        /// <summary>What leaving now would cost, for the question before it.</summary>
        public string LeaveCost()
        {
            int place = DragLadder.PlaceAfter(entry.dragWon), prize = place <= ev.prizes.Length ? ev.prizes[place - 1] : 0;
            return entry.dragWon == 0 ? "You have not won a round yet: no prize, and the " + MenuKit.Money(entry.fee) + " entry is gone." : "Your place is then " + (place == 2 ? "2nd" : "3rd") + ", for " + MenuKit.Money(prize) + ".";
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// TWO CLUBS IN ONE RACE (clubs152): four against four on the eight-car grid. Which car is whose comes with the handoff
    /// (<see cref="RaceHandoff.ClubSides"/>); what a place is worth is the clubs' (Clubs.MatchPoints). The HUD, the map, the result sheet and the drivers
    /// ask here. Off, it costs a null check.
    /// </summary>
    public static class TeamRace
    {
        public static bool On => !string.IsNullOrEmpty(RaceHandoff.ClubSides) && !RaceHandoff.FreeRoam;

        /// <summary>The other club.</summary>
        public static LifeSim.ClubDef Against { get { var s = LifeSim.LifeSimManager.State; var m = LifeSim.Clubs.MatchOf(s, LifeSim.Clubs.ById(RaceHandoff.ClubRaceClub), RaceHandoff.ClubRaceDay); return LifeSim.Clubs.ById(m?.other); } }

        sealed class Seat { public CarController car; public int row; public bool ours; public string name; }
        static readonly List<Seat> seats = new List<Seat>();

        /// <summary>The field is dressed (RaceHandoffApplier.ApplyField): opponent <paramref name="i"/> is this car.</summary>
        public static void Seated(CarController car, int i)
        {
            if (i == 0) seats.Clear();
            if (!On || car == null) return;
            var rows = RaceHandoff.ClubSides.Split(';'); var names = (RaceHandoff.ClubNames ?? "").Split(';');
            if (i >= rows.Length || rows[i].Length < 2 || !int.TryParse(rows[i].Substring(1), out int row)) return;
            seats.Add(new Seat { car = car, row = row, ours = rows[i][0] == 'A', name = i < names.Length ? names[i] : "" });
        }

        static Seat Of(CarController c)
        {
            if (!On || c == null) return null;
            for (int i = 0; i < seats.Count; i++) if (seats[i].car == c) return seats[i];
            return null;
        }
        /// <summary>He drives for the player's club.</summary>
        public static bool Mate(CarController c) { var s = Of(c); return s != null && s.ours; }
        /// <summary>"[E] STEFAN - ": his club's letter and his name before the car, on the grid's list; "" in any other race.</summary>
        public static string Tag(CarController c)
        {
            var s = Of(c); if (s == null) return "";
            return "[" + LifeSim.Clubs.Letter(s.ours ? LifeSim.Clubs.ById(RaceHandoff.ClubRaceClub) : Against) + "] " + s.name + " - ";
        }

        /// <summary>Every place once: side by side (the grid) two cars have the same position, and the frame a car goes out the places have a hole; he is
        /// first among equals, as his own place says it. seat -1 = his.</summary>
        static int Place(RaceManager rm, int seat)
        {
            int P(int i) => i < 0 ? (rm.PlayerOut ? 0 : rm.GetPosition(rm.playerCar)) : seats[i].car == null || rm.IsRetired(seats[i].car) ? 0 : rm.GetPosition(seats[i].car);
            int mine = P(seat), place = 1; if (mine < 1) return 0;
            for (int i = -1; i < seats.Count; i++) { int p = i == seat ? 0 : P(i); if (p >= 1 && (p < mine || p == mine && i < seat)) place++; }
            return place;
        }

        /// <summary>The places as they stand, in the order of the match's rows without the player's (0 = out of the race).</summary>
        public static List<int> Places(RaceManager rm)
        {
            var by = new List<(int row, int place)>();
            for (int i = 0; i < seats.Count; i++) by.Add((seats[i].row, Place(rm, i)));
            by.Sort((a, b) => a.row.CompareTo(b.row));
            return by.ConvertAll(b => b.place);
        }

        /// <summary>The score as it stands: his club's, the other's.</summary>
        public static (int us, int them) Score(RaceManager rm)
        {
            int Worth(int place) => place >= 1 && place <= LifeSim.Clubs.MatchPoints.Length ? LifeSim.Clubs.MatchPoints[place - 1] : 0;
            int us = Worth(Place(rm, -1)), them = 0;
            for (int i = 0; i < seats.Count; i++) { int w = Worth(Place(rm, i)); if (seats[i].ours) us += w; else them += w; }
            return (us, them);
        }
    }
}

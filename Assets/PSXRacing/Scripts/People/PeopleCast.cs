using System.Collections.Generic;

namespace PSXRacing.People
{
    /// <summary>
    /// WHO IS WHO, by the figure's number in the owner's pack. Lists only: to strike a figure, take its number out (the owner has the two cast
    /// sheets and may do that at any time). Nothing else in the game knows a number.
    /// </summary>
    public static class PeopleCast
    {
        // Tony's Pizza
        public const int Cook = 28, OvenHand = 46, Waitress = 26, Clerk = 23, Rider = 44;
        public static readonly int[] Guests = { 13, 4, 21 };

        /// <summary>The meet's crowd: the young ones, the rockers, two bikers' jackets, a mechanic, an old regular.</summary>
        public static readonly int[] Meet = { 1, 8, 14, 25, 47, 12, 5, 3, 16, 48, 20, 2, 19 };

        // Concord: who works there, who races, who watches
        public const int Starter = 75, LaneOfficial = 71, Gate = 17, Deputy = 67, Medic = 52, CrewChief = 36, Cleanup = 60, Slips = 87;
        public static readonly int[] Crew = { 68, 11, 48 }, Racers = { 10, 31 }, Watching = { 15, 65, 6, 47, 14, 3, 16, 1 };

        // a race's people: who starts a street race, who holds the flag at a sanctioned one, who films (RacePeople.cs)
        public static readonly int[] Starters = { 5, 20, 3, 2 }, Filming = { 15, 65, 6, 31, 10, 80 };
        public const int Flagger = 71;

        /// <summary>Everyday clothes only: the new-game page (part 2) and who sits in the cars.</summary>
        public static readonly int[] Select =
        {
            1, 2, 3, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 19, 20, 22, 23, 25, 29, 31, 33, 34, 36, 40, 45, 47, 48, 65, 68, 76, 79, 80, 81, 87,
        };

        /// <summary>Who drives a rival's car: the same, without the two highest hats (in most cars they would stand in the roof).</summary>
        public static readonly int[] AtTheWheel = System.Array.FindAll(Select, i => i != 79 && i != 19);

        /// <summary>Who does a job today: its own figure, or somebody else when the player looks like that one (PersonLook.Mine).</summary>
        public static int Job(int id) => id != PersonLook.Mine ? id : id == Clerk ? Waitress : Relief;
        const int Relief = 81;

        /// <summary>The figures of a list in this visit's order: the same for one day, another the next. The player's own is never among them.</summary>
        public static List<int> Shuffled(int[] from, int seed)
        {
            var l = new List<int>(from); l.Remove(PersonLook.Mine); var r = new System.Random(seed);
            for (int i = l.Count - 1; i > 0; i--) { int j = r.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); }
            return l;
        }
    }
}

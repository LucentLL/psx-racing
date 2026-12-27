using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.Town
{
    /// <summary>
    /// WHERE A CAR FROM THE PAPER STANDS IN CHARLOTTE (owner, 2026-12-26: "I would like to work towards 'go and see' car for
    /// inspection at houses or parking lots in Charlotte"). Six houses with a drive of their own and two car parks, each for a
    /// kind of seller. The streets are the map's; the house numbers and the people are invented.
    ///
    /// A spot is a PLACE, not a pose: the car's point on the drive as the county's plan has it, which way its nose looks, and
    /// where the drive meets the street. Where the car really stands is found on the ground that is there when it is set down
    /// (<see cref="CityVisit"/>), because the streets are still being rebuilt.
    ///
    /// Plan metres, x to the east, y to the north; the nose's heading in degrees from north, clockwise.
    /// </summary>
    public sealed class CitySpot
    {
        public string street;
        /// <summary>The house number; 0 on a car park.</summary>
        public int number;
        /// <summary>A car park: what it is called on the line for the map ("THE STORE LOT").</summary>
        public string lot;
        public Vector2 car;
        public float yaw;
        /// <summary>Where the drive meets the street, or a car park's way in: the map leads here.</summary>
        public Vector2 mouth;
        public string[] people;

        public bool IsLot => number == 0;
        /// <summary>For the paper, the map and the page: "9014 GREENWAY AVENUE", "THE STORE LOT, SOUTH BOULEVARD".</summary>
        public string Address => IsLot ? lot + ", " + street : number + " " + street;
    }

    public static class CitySpots
    {
        /// <summary>1-based in the save (<see cref="CarListing.citySpot"/>): never reordered, only added to.</summary>
        public static readonly CitySpot[] All =
        {
            // the dear ones: a big house, a long drive
            new CitySpot { street = "GREENWAY AVENUE", number = 9014, car = new Vector2(167.1f, 2781.8f), yaw = 215f, mouth = new Vector2(159.0f, 2770.3f),
                           people = new[] { "MR. HOLLOWAY", "MRS. PRENTISS", "DR. AMES" } },
            new CitySpot { street = "DILWORTH ROAD", number = 9120, car = new Vector2(-2411.4f, 2798.4f), yaw = 270f, mouth = new Vector2(-2422.8f, 2799.0f),
                           people = new[] { "MR. WHITLOCK", "MRS. CARVER", "MR. SUTTER" } },
            // looked after
            new CitySpot { street = "LEIGH AVENUE", number = 9036, car = new Vector2(1073.8f, 6161.6f), yaw = 10f, mouth = new Vector2(1075.4f, 6170.4f),
                           people = new[] { "MR. DOBBINS", "MS. FARROW", "MR. KESSLER" } },
            // ordinary
            new CitySpot { street = "MOHIGAN STREET", number = 9208, car = new Vector2(2239.8f, 1810.6f), yaw = 130f, mouth = new Vector2(2247.6f, 1804.2f),
                           people = new[] { "MRS. PRUITT", "MR. LANDRY", "MS. OAKES" } },
            // it has a problem, or a great many miles
            new CitySpot { street = "ELLENWOOD PLACE", number = 9051, car = new Vector2(-5480.6f, 784.5f), yaw = 295f, mouth = new Vector2(-5488.2f, 788.6f),
                           people = new[] { "MR. TILLMAN", "MR. RUSK", "MRS. GANTT" } },
            // cheap, on a busy road
            new CitySpot { street = "ROZZELLES FERRY ROAD", number = 112, car = new Vector2(-4465.2f, 6825.7f), yaw = 215f, mouth = new Vector2(-4472.7f, 6814.3f),
                           people = new[] { "MR. STARNES", "MS. BEATTY", "MR. COBB" } },
            // meet me on the lot
            new CitySpot { street = "SOUTH BOULEVARD", lot = "THE STORE LOT", car = new Vector2(-5393f, -907f), yaw = 180f, mouth = new Vector2(-5393f, -907f),
                           people = new[] { "DWAYNE", "TRISH", "MR. HOYLE" } },
            new CitySpot { street = "CENTRAL AVENUE", lot = "THE APARTMENTS", car = new Vector2(2419f, 3633f), yaw = 192f, mouth = new Vector2(2419f, 3633f),
                           people = new[] { "RICKY", "MS. DELANEY", "CURTIS" } },
        };

        /// <summary>Where he comes in from home: South Mint Street at West Kingston Avenue, the nose to the south-west.</summary>
        public static readonly Vector2 Entry = new Vector2(-4224f, 3573f);
        public const float EntryYaw = 210f;

        public static CitySpot At(int no) => no >= 1 && no <= All.Length ? All[no - 1] : null;

        // which spots a kind of car is likely at, the likeliest first; every kind ends with all of them, so five adverts always find room
        static readonly int[] Dear = { 1, 2, 3, 4, 8, 7, 5, 6 }, Ordinary = { 3, 4, 7, 8, 5, 6, 2, 1 }, Trouble = { 5, 6, 8, 7, 4, 3, 2, 1 }, Cheap = { 6, 8, 7, 5, 4, 3, 2, 1 };

        static int[] For(CarListing l) =>
            !string.IsNullOrEmpty(l.problem) || l.odoMiles >= 180000f ? Trouble : l.price >= 22000 ? Dear : l.price < 4500 ? Cheap : Ordinary;

        /// <summary>
        /// The spot an advert is for. Chosen once, when somebody first reads it, and kept with the advert: the kind of car says
        /// what kind of place, and no two cars in today's paper stand at the same one.
        /// </summary>
        public static CitySpot Of(LifeState s, CarListing l)
        {
            if (l == null) return null;
            var kept = At(l.citySpot);
            if (kept != null) return kept;
            var taken = new HashSet<int>();
            if (s != null && s.newspaper != null) foreach (var o in s.newspaper) if (o != l && o.citySpot > 0) taken.Add(o.citySpot);
            var order = For(l);
            if (Viewings.NeedsTow(l)) order = System.Array.FindAll(order, no => !All[no - 1].IsLot);   // (nobody drove it to a car park)
            // of the first two that are free, the advert itself says which: not every dear car at the same house
            int first = 0, second = 0;
            foreach (int no in order)
            {
                if (taken.Contains(no)) continue;
                if (first == 0) first = no; else { second = no; break; }
            }
            if (first == 0) first = order[0];
            l.citySpot = second != 0 && (Hash(Viewings.KeyOf(l)) & 1) == 1 ? second : first;
            return At(l.citySpot);
        }

        /// <summary>Who sells it: one of the people of that place, the same one every time this advert is read.</summary>
        public static string Seller(CarListing l)
        {
            var spot = l != null ? At(l.citySpot) : null;
            return spot == null ? "THE SELLER" : spot.people[(Hash(Viewings.KeyOf(l)) >> 3) % spot.people.Length];
        }

        /// <summary>Not string.GetHashCode: that one may differ from one run of the game to the next.</summary>
        public static int Hash(string t)
        {
            uint h = 2166136261;
            foreach (char c in t) h = (h ^ c) * 16777619;
            return (int)(h & 0x7fffffff);
        }
    }
}

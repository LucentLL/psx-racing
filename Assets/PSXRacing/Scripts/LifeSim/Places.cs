using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE HOUSE MENU (owner, 2026-12-13): MY CARS, INVENTORY, COMPUTER, PHONE
    /// beside MAIN. The computer is a 1990s desktop with the city map on it;
    /// a place on the map opens its web page; a web page shows stock and a
    /// phone number and sells nothing; the phone does the booking.
    ///
    /// One switch, a LAB row (LabSwitches "homemenu"): ON = the new tabs,
    /// OFF = MAIN | MY CARS | STORED WHEELS | NEWS as before. The pages behind
    /// both are the same pages; only the strip and the way BACK differ.
    /// PSX_HOMEMENU=0 holds it off for a tool.
    /// </summary>
    public static class HomeMenu
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_HOMEMENU") != "0";
    }

    /// <summary>What a place IS decides its web page and its phone options.</summary>
    public enum PlaceKind { Paper, Dealer, Junkyard, Mechanic, Paint, Club, Event, Hidden }

    /// <summary>
    /// One place on the computer's city map: a marker, a web page and a phone
    /// number. The fixed ones (the paper, the dealer, the yard, the mechanic,
    /// the paint shop) are public; a club and a street event are known the way
    /// the game already passes them on; anything else starts unknown and is
    /// learned (<see cref="Places.Learn"/>).
    /// </summary>
    public sealed class Place
    {
        public string id, name, site, phone, blurb;
        public PlaceKind kind;
        /// <summary>Where on the city square, 0..1 from its south-west corner.
        /// A schematic spot: the shops are town venues, not Charlotte addresses.</summary>
        public Vector2 at;
        /// <summary>Known from day one (dealers, the yard, ordinary shops, sanctioned events).</summary>
        public bool isPublic;
        public ClubDef club;
        public EventDef ev;
    }

    /// <summary>One thing the player was told about: what, when and by whom.</summary>
    [Serializable]
    public class KnownPlace
    {
        public string id = "";
        public int day;
        public string reason = "";
    }

    /// <summary>
    /// The places, and the one saved set of the ones the player has LEARNED
    /// (LifeState.knownPlaces, save v31). Later rounds add high-end or
    /// underground mechanics and paint shops as places that start unknown:
    /// a row in <see cref="All"/> with isPublic false, and a call to
    /// <see cref="Learn"/> from whatever tells the player.
    /// </summary>
    public static class Places
    {
        /// <summary>The one hidden place of this round: nothing is sold there. A
        /// Debug row on the PHONE page reveals it, so the unlock can be watched.</summary>
        public const string TestPlaceId = "backroom";

        /// <summary>"YOU HEARD ABOUT X", read once by the home screen's toast.</summary>
        public static string lastHeard;

        static Place[] all;

        // Spots for the clubs and the events, hand-set so no two markers touch
        // on the narrowest map (a 4:3 desktop) and none leaves the band of the
        // city a wide phone shows (0.34 to 0.66 north-south).
        static readonly Vector2[] ClubSpots =
        {
            new Vector2(0.80f, 0.62f), new Vector2(0.24f, 0.42f), new Vector2(0.58f, 0.36f),
            new Vector2(0.33f, 0.60f), new Vector2(0.51f, 0.36f), new Vector2(0.74f, 0.52f),
        };
        static readonly Vector2[] EventSpots =
        {
            new Vector2(0.08f, 0.44f), new Vector2(0.09f, 0.60f), new Vector2(0.16f, 0.52f), new Vector2(0.17f, 0.36f),
            new Vector2(0.24f, 0.62f), new Vector2(0.32f, 0.44f), new Vector2(0.39f, 0.36f), new Vector2(0.40f, 0.52f),
            new Vector2(0.50f, 0.64f), new Vector2(0.67f, 0.34f), new Vector2(0.67f, 0.64f), new Vector2(0.76f, 0.38f),
            new Vector2(0.84f, 0.46f), new Vector2(0.89f, 0.60f), new Vector2(0.92f, 0.38f), new Vector2(0.25f, 0.34f),
        };

        public static Place[] All
        {
            get
            {
                if (all != null) return all;
                var list = new List<Place>
                {
                    new Place { id = "herald", kind = PlaceKind.Paper, name = "THE CHARLOTTE HERALD", site = "herald",
                        blurb = "The paper, on line: classifieds, motoring, sport and the weather.",
                        at = new Vector2(0.50f, 0.52f), isPublic = true },
                    new Place { id = "dealer", kind = PlaceKind.Dealer, name = CarWhere.DealerName, site = "crestline-motors",
                        blurb = "New and used. Test drives with the salesman riding along.",
                        at = new Vector2(0.68f, 0.42f), isPublic = true },
                    new Place { id = "junkyard", kind = PlaceKind.Junkyard, name = Junkyard.YardName, site = "piedmont-salvage",
                        blurb = "U-pull-it. Cash only. No returns.",
                        at = new Vector2(0.41f, 0.63f), isPublic = true },
                    new Place { id = "mechanic", kind = PlaceKind.Mechanic, name = CarWhere.MechanicName, site = "delmar-auto",
                        blurb = "Service, repairs and inspections.",
                        at = new Vector2(0.455f, 0.44f), isPublic = true },
                    new Place { id = "paint", kind = PlaceKind.Paint, name = CarWhere.PaintName, site = "colourworks",
                        blurb = "Resprays, in the booth.",
                        at = new Vector2(0.59f, 0.58f), isPublic = true },
                };
                for (int i = 0; i < Clubs.All.Length; i++)
                {
                    var c = Clubs.All[i];
                    list.Add(new Place { id = "club:" + c.id, kind = PlaceKind.Club, name = c.name, site = c.id + "-club",
                        blurb = c.rule + ". Meets " + c.MeetWhen + ", races " + c.RaceWhen + ".",
                        at = ClubSpots[i % ClubSpots.Length], club = c });
                }
                for (int i = 0; i < Events.All.Length; i++)
                {
                    var e = Events.All[i];
                    list.Add(new Place { id = "event:" + e.id, kind = PlaceKind.Event, name = e.name, site = e.id,
                        blurb = e.blurb, at = EventSpots[i % EventSpots.Length], ev = e, isPublic = !e.street });
                }
                list.Add(new Place { id = TestPlaceId, kind = PlaceKind.Hidden, name = "THE BACK ROOM", site = "the-back-room",
                    blurb = "A test place: nothing is sold here yet.", at = new Vector2(0.58f, 0.47f) });
                // 555-01xx: the block of numbers kept for fiction.
                for (int i = 0; i < list.Count; i++) list[i].phone = "555-01" + (12 + i * 3).ToString("00");
                all = list.ToArray();
                return all;
            }
        }

        public static Place ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var p in All) if (p.id == id) return p;
            return null;
        }

        public static Place Of(ClubDef c) => c == null ? null : ById("club:" + c.id);
        public static Place Of(EventDef e) => e == null ? null : ById("event:" + e.id);

        /// <summary>Is it in the saved set (told to the player, whatever it is)?</summary>
        public static bool Learned(LifeState s, string id)
        {
            if (s == null || s.knownPlaces == null || string.IsNullOrEmpty(id)) return false;
            foreach (var k in s.knownPlaces) if (k != null && k.id == id) return true;
            return false;
        }

        /// <summary>
        /// Does the player know this place: is it on the map, has it a number?
        /// Public places always. A CLUB once the player has any standing with
        /// it (a member, asked in, or once out) or was told. An EVENT by the
        /// events' own rule (<see cref="Events.Visible"/>: sanctioned always,
        /// listed street ones from the street rep, the rest by word of mouth)
        /// or told. Anything else only when told.
        /// </summary>
        public static bool IsKnown(LifeState s, Place p)
        {
            if (s == null || p == null) return false;
            if (p.isPublic) return p.kind != PlaceKind.Event || Events.On;
            if (Learned(s, p.id)) return true;
            if (p.kind == PlaceKind.Club) return Clubs.StandingOf(s, p.club) != null;
            if (p.kind == PlaceKind.Event) return Events.Visible(s, p.ev);
            return false;
        }

        public static bool IsKnown(LifeState s, string id) => IsKnown(s, ById(id));

        /// <summary>Every place the player knows, in the catalog's order.</summary>
        public static List<Place> Known(LifeState s)
        {
            var list = new List<Place>();
            foreach (var p in All) if (IsKnown(s, p)) list.Add(p);
            return list;
        }

        /// <summary>
        /// The player is told about a place. Saved with the day and who said
        /// it; a line in the diary and "YOU HEARD ABOUT X" on the next toast.
        /// False when it was known already (nothing is written twice).
        /// </summary>
        public static bool Learn(LifeState s, string id, string reason, bool quiet = false)
        {
            var p = ById(id);
            if (s == null || p == null || IsKnown(s, p)) return false;
            if (s.knownPlaces == null) s.knownPlaces = new List<KnownPlace>();
            s.knownPlaces.Add(new KnownPlace { id = p.id, day = Mathf.Max(1, s.day), reason = reason ?? "" });
            if (quiet) return true;
            if (s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": heard about " + p.name.ToLowerInvariant() +
                                  (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")"));
            string line = "YOU HEARD ABOUT " + p.name;
            lastHeard = string.IsNullOrEmpty(lastHeard) ? line : lastHeard + "  ·  " + line;
            return true;
        }

        public static bool Learn(LifeState s, ClubDef c, string reason, bool quiet = false) =>
            c != null && Learn(s, "club:" + c.id, reason, quiet);

        /// <summary>At the lot: the clubs meeting there right now are seen, so
        /// they are known. Called where the lot signs the player in.</summary>
        public static void SeenAtLot(LifeState s)
        {
            if (s == null) return;
            foreach (var c in Clubs.MeetingAt(s.day, s.slotIndex))
                if (!c.elite) Learn(s, c, "their meet at the lot");
            // The open car meet: somebody names one more club, once a night.
            if (!CarMeets.OnNow(s)) return;
            if (s.knownPlaces != null)
                foreach (var k in s.knownPlaces)
                    if (k != null && k.day == s.day && k.reason == MeetTalk) return;
            foreach (var c in Clubs.All)
                if (!c.elite && !IsKnown(s, Of(c))) { Learn(s, c, MeetTalk); return; }
        }

        const string MeetTalk = "talk at the car meet";

        /// <summary>
        /// v31: the paper printed every ordinary club before the house menu, so
        /// a career from before it has read about them all. The elite club stays
        /// with its own rule (an invitation). Quiet: nothing is toasted.
        /// </summary>
        public static void MigrateOldCareer(LifeState s)
        {
            if (s == null) return;
            if (s.knownPlaces == null) s.knownPlaces = new List<KnownPlace>();
            foreach (var c in Clubs.All)
                if (!c.elite) Learn(s, c, "the paper", quiet: true);
        }
    }
}

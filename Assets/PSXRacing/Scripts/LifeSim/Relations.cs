using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>The player's standing with one place (save v33).</summary>
    [Serializable]
    public class PlaceStanding
    {
        public string id = "";
        /// <summary>-MaxPoints..+MaxPoints; 0 is neutral.</summary>
        public int points;
        /// <summary>Deliveries to this place: on time and intact, and not.</summary>
        public int good, bad;
        public int lastDay;
    }

    /// <summary>Everything round RELATIONS saves, in one field of LifeState (v33).</summary>
    [Serializable]
    public class RelationsState
    {
        public List<PlaceStanding> standing = new List<PlaceStanding>();
        /// <summary>The delivery record, every address: how many, how many good,
        /// and how many good ones in a row up to now.</summary>
        public int drops, goodDrops, goodRun;
        public int specialsMade, specialsFailed;
        /// <summary>DEBUG: the next order at the counter is a special delivery /
        /// is for this place.</summary>
        public bool forceSpecial;
        public string forceBusiness = "";
    }

    /// <summary>
    /// DELIVERIES BUILD A RELATIONSHIP WITH THE TOWN'S BUSINESSES (owner,
    /// 2026-12-13): "Getting a delivery to a dealership or junkyard, for
    /// example, can establish a relationship with them. A late or damaged
    /// delivery can result in a poor relationship, while fast and good
    /// delivery can unlock better deals. When viewing the city map, the color
    /// of the location can indicate their relationship with you/your company."
    /// and "Unlocking a secret relationship can happen exclusively through
    /// getting a "special delivery" request."
    ///
    /// So: some of a shift's orders are for the businesses the player knows
    /// (the job's own delivery, clock and cargo; TownWorld); each one moves a
    /// saved standing with that place, by the job's own measure of a good drop
    /// (<see cref="Clubs.DroveWell"/>: inside the par, nothing damaged); the
    /// standing is a price factor where the player pays that place
    /// (<see cref="Factor"/>, <see cref="Price"/>, <see cref="DealText"/>) and
    /// the colour of its marker on the computer's map; and a SPECIAL DELIVERY,
    /// to an address that is not on the map, is the only way the two hidden
    /// shops are ever heard of.
    ///
    /// One switch, a LAB row ("relations"): OFF = no business orders, no
    /// special deliveries, every factor 1, the map's old marker colours, and
    /// the hidden shops stay hidden. PSX_RELATIONS=0 holds it off for a tool.
    ///
    /// EVERY NUMBER IS HERE, to be changed here.
    /// </summary>
    public static class Relations
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_RELATIONS") != "0";

        // ---------------- the numbers ----------------
        /// <summary>The standing runs from -MaxPoints to +MaxPoints.</summary>
        public const int MaxPoints = 10;
        /// <summary>What one delivery to a place moves its standing by: on time
        /// and intact; late; damaged; both (or refused at the door).</summary>
        public const int GoodDelta = 2, LateDelta = -2, DamagedDelta = -2, BothDelta = -3;
        /// <summary>The five levels, worst first, and the points each starts at
        /// (the two below neutral are reached going down).</summary>
        public static readonly string[] LevelNames = { "BAD", "POOR", "NEUTRAL", "GOOD", "TRUSTED" };
        /// <summary>The cue that is not a colour: on the map's list, its legend and its markers.</summary>
        public static readonly string[] LevelMarks = { "--", "-", "=", "+", "++" };
        public const int BadAt = -6, PoorAt = -2, GoodAt = 2, TrustedAt = 6;
        /// <summary>What a place charges the player at each level (1 = its list price).</summary>
        public static readonly float[] LevelFactor = { 1.10f, 1.05f, 1.00f, 0.95f, 0.90f };
        public static readonly string[] LevelReason =
        {
            "you let them down", "they remember a bad delivery", "", "they know you", "they trust you",
        };
        /// <summary>The chance that an order taken at the counter is for a business the player knows.</summary>
        public const float BusinessOrderChance = 0.35f;
        /// <summary>A SPECIAL DELIVERY comes in when the last this-many deliveries
        /// (to any address) were all on time and intact, and then by this chance,
        /// rolled once at the first order of a shift.</summary>
        public const int SpecialMinGoodRun = 3;
        public const float SpecialChancePerShift = 0.25f;
        /// <summary>Where the standing with a hidden shop starts once its special
        /// delivery is made: above neutral.</summary>
        public const int SpecialStartPoints = GoodAt;

        // ---------------- the two hidden shops ----------------
        /// <summary>An after-hours workshop: the mechanic's work, under the day shop's price.</summary>
        public const string NightShiftId = "nightshift";
        public const string NightShiftName = "THE NIGHT SHIFT";
        /// <summary>An unmarked spray booth: the paint shop's work, under its price.</summary>
        public const string SprayId = "unit9";
        public const string SprayName = "UNIT 9 SPRAY";
        /// <summary>What each charges against the ordinary shop's price for the same work, before the standing.</summary>
        public const float NightShiftBase = 0.80f, SprayBase = 0.85f;
        public static readonly string[] HiddenIds = { NightShiftId, SprayId };

        public static bool IsHiddenShop(string id) => id == NightShiftId || id == SprayId;

        /// <summary>What a hidden shop sells, for a counter to read: the work of
        /// the ordinary mechanic (PlaceKind.Mechanic) or paint shop (PlaceKind.Paint).
        /// The same as the place's own kind; Hidden for any other id.</summary>
        public static PlaceKind ShopKind(string id) =>
            id == NightShiftId ? PlaceKind.Mechanic : id == SprayId ? PlaceKind.Paint : PlaceKind.Hidden;

        /// <summary>A place's own price against the ordinary shop's, before the standing (1 for a public place).</summary>
        public static float BaseFactor(string id) => id == NightShiftId ? NightShiftBase : id == SprayId ? SprayBase : 1f;

        // ---------------- who has a standing ----------------
        /// <summary>A business that takes deliveries and has a standing: the
        /// dealer, the yard, the mechanic, the paint shop, the tow and cab
        /// companies, and the hidden shops. The paper, the events board, clubs
        /// and events have none (a club has its own garage-night order).</summary>
        public static bool HasStanding(Place p) =>
            p != null && (p.kind == PlaceKind.Dealer || p.kind == PlaceKind.Junkyard || p.kind == PlaceKind.Mechanic ||
                          p.kind == PlaceKind.Paint || p.kind == PlaceKind.Tow || p.kind == PlaceKind.Taxi || PlaceShops.Is(p.id));

        /// <summary>The businesses an ordinary order can be for: the ones the player knows.</summary>
        public static List<Place> Businesses(LifeState s)
        {
            var list = new List<Place>();
            if (s == null) return list;
            foreach (var p in Places.All) if (HasStanding(p) && Places.IsKnown(s, p)) list.Add(p);
            return list;
        }

        static RelationsState Rel(LifeState s)
        {
            if (s.relations == null) s.relations = new RelationsState();
            if (s.relations.standing == null) s.relations.standing = new List<PlaceStanding>();
            return s.relations;
        }

        public static PlaceStanding Find(LifeState s, string id)
        {
            if (s == null || s.relations == null || s.relations.standing == null || string.IsNullOrEmpty(id)) return null;
            foreach (var st in s.relations.standing) if (st != null && st.id == id) return st;
            return null;
        }

        static PlaceStanding Ensure(LifeState s, string id)
        {
            var st = Find(s, id);
            if (st != null) return st;
            st = new PlaceStanding { id = id };
            Rel(s).standing.Add(st);
            return st;
        }

        /// <summary>
        /// A standing moved by something that is not a delivery (round
        /// MENU-OPEN: a hold at the yard nobody came for). Clamped like any
        /// other; nothing with the LAB row off or for a place with no standing.
        /// </summary>
        public static void Knock(LifeState s, string placeId, int points)
        {
            if (!On || s == null || points == 0 || !HasStanding(Places.ById(placeId))) return;
            var st = Ensure(s, placeId);
            st.points = Mathf.Clamp(st.points + points, -MaxPoints, MaxPoints);
            st.lastDay = s.day;
        }

        public static int Points(LifeState s, string id) => Find(s, id)?.points ?? 0;

        /// <summary>0..4, worst first; 2 is neutral.</summary>
        public static int LevelOfPoints(int points) =>
            points <= BadAt ? 0 : points <= PoorAt ? 1 : points < GoodAt ? 2 : points < TrustedAt ? 3 : 4;

        public static int Level(LifeState s, string id) => LevelOfPoints(Points(s, id));
        public static string LevelName(LifeState s, string id) => LevelNames[Level(s, id)];
        public static string LevelMark(LifeState s, string id) => LevelMarks[Level(s, id)];

        // ---------------- what the standing does ----------------
        /// <summary>
        /// THE ONE FUNCTION: what this place charges the player against its
        /// list price. A hidden shop's own factor times the standing's; 1 with
        /// the LAB row off, for a place with no standing, and for a null.
        /// </summary>
        public static float Factor(LifeState s, string placeId)
        {
            if (!On || s == null || !HasStanding(Places.ById(placeId))) return 1f;
            return PlaceShops.Family(s, placeId) ? PlaceShops.FamilyFactor : BaseFactor(placeId) * LevelFactor[Level(s, placeId)];
        }

        /// <summary>A list price as this place charges it to the player, to the dollar.</summary>
        public static int Price(LifeState s, string placeId, int listPrice)
        {
            if (listPrice <= 0) return listPrice;
            float f = Factor(s, placeId);
            return Mathf.Approximately(f, 1f) ? listPrice : Mathf.Max(1, Mathf.RoundToInt(listPrice * f));
        }

        /// <summary>The same for the career being played (a price rule with no career handed to it).</summary>
        public static int PriceNow(string placeId, int listPrice) => Price(Now, placeId, listPrice);

        /// <summary>The career <see cref="PriceNow"/> reads: the one in memory
        /// (it never loads one; with none, the list price). A test hands its own.</summary>
        public static LifeState NowOverride;
        static LifeState Now => NowOverride ?? LifeSimManager.Loaded;

        /// <summary>"5% off: they know you" / "5% more: they remember a bad
        /// delivery" / "list price"; empty with the LAB row off or for a place
        /// with no standing.</summary>
        public static string DealText(LifeState s, string placeId)
        {
            if (!On || s == null || !HasStanding(Places.ById(placeId))) return "";
            int pct = Mathf.RoundToInt((1f - Factor(s, placeId)) * 100f);
            string why = LevelReason[Level(s, placeId)];
            string deal = pct > 0 ? pct + "% off" : pct < 0 ? (-pct) + "% more" : "list price";
            if (IsHiddenShop(placeId) && pct > 0) deal = pct + "% under the day shop's price";
            return string.IsNullOrEmpty(why) ? deal : deal + ": " + why;
        }

        /// <summary>The standing in words, for a place's web page.</summary>
        public static string StandingLine(LifeState s, Place p)
        {
            if (!On || s == null || !HasStanding(p)) return "";
            var st = Find(s, p.id);
            int n = st != null ? st.good + st.bad : 0;
            string record = n == 0 ? "No delivery of yours has come here yet."
                : "Your deliveries here: " + st.good + " on time and intact, " + st.bad + " late or damaged.";
            return "YOUR STANDING HERE: " + LevelName(s, p.id) + " (" + LevelMark(s, p.id) + ")  -  " + DealText(s, p.id) + ".  " + record;
        }

        /// <summary>The marker's colour for a level, worst first; and for a place with no standing.</summary>
        public static readonly Color[] LevelColors =
        {
            new Color(1.00f, 0.36f, 0.30f, 1f), new Color(1.00f, 0.70f, 0.32f, 1f), new Color(0.94f, 0.94f, 0.90f, 1f),
            new Color(0.74f, 0.93f, 0.42f, 1f), new Color(0.25f, 0.85f, 0.45f, 1f),
        };
        public static readonly Color NoStandingColor = new Color(0.62f, 0.64f, 0.70f, 1f);

        // ---------------- the orders ----------------
        /// <summary>The hidden shop a special delivery would be from: the first the player does not know.</summary>
        public static string NextHidden(LifeState s)
        {
            if (s == null) return null;
            foreach (var id in HiddenIds)
            {
                var p = Places.ById(id);
                if (p != null && !Places.Learned(s, id)) return id;
            }
            return null;
        }

        /// <summary>Is the record good enough for a special delivery to come in?</summary>
        public static bool RecordGood(LifeState s) => s != null && s.relations != null && s.relations.goodRun >= SpecialMinGoodRun;

        /// <summary>Why no special delivery can come in now, or null: for the debug row and the tests.</summary>
        public static string SpecialRefusal(LifeState s)
        {
            if (!On) return "the LAB row is off";
            if (s == null) return "no career";
            if (NextHidden(s) == null) return "both hidden shops are known";
            return null;
        }

        /// <summary>
        /// THE ORDER AT THE COUNTER, in two steps, each called once per order
        /// where the ticket is rolled (TownWorld.CollectOrder), for an order
        /// that goes to a door on the town's map.
        ///
        /// FIRST, ahead of the car clubs' garage-night rota: a special
        /// delivery (rolled at the first order of a shift on a good record, or
        /// armed by the debug row) or a business the debug row named. Returns
        /// the place's id (a hidden shop's, with <paramref name="special"/>
        /// true) or null - and then the club rota is asked, as it always was.
        /// </summary>
        public static string RollFirst(LifeState s, bool firstOfShift, out bool special) =>
            RollFirst(s, firstOfShift, UnityEngine.Random.value, out special);

        public static string RollFirst(LifeState s, bool firstOfShift, float rollSpecial, out bool special)
        {
            special = false;
            if (!On || s == null) return null;
            var r = Rel(s);
            string hidden = NextHidden(s);
            bool want = r.forceSpecial || (firstOfShift && RecordGood(s) && rollSpecial < SpecialChancePerShift);
            if (want && hidden != null)
            {
                r.forceSpecial = false;
                special = true;
                return hidden;
            }
            if (!string.IsNullOrEmpty(r.forceBusiness))
            {
                string id = r.forceBusiness;
                r.forceBusiness = "";
                var fp = Places.ById(id);
                if (HasStanding(fp) && Places.IsKnown(s, fp)) return id;
            }
            return null;
        }

        /// <summary>SECOND, for an order that is neither of those nor a club's
        /// garage night: by <see cref="BusinessOrderChance"/> it is for one of
        /// the businesses the player knows; else null, a neighbour's house.</summary>
        public static string RollBusiness(LifeState s) =>
            RollBusiness(s, UnityEngine.Random.value, UnityEngine.Random.Range(0, 1000));

        public static string RollBusiness(LifeState s, float rollBusiness, int pick)
        {
            if (!On || s == null || rollBusiness >= BusinessOrderChance) return null;
            var pool = Businesses(s);
            return pool.Count == 0 ? null : pool[Mathf.Abs(pick) % pool.Count].id;
        }

        /// <summary>Both steps for an order that is not a club's (the self-test's dice).</summary>
        public static string RollOrder(LifeState s, bool firstOfShift, out bool special) =>
            RollFirst(s, firstOfShift, out special) ?? RollBusiness(s);

        public static string RollOrder(LifeState s, bool firstOfShift, float rollSpecial, float rollBusiness, int pick,
                                       out bool special) =>
            RollFirst(s, firstOfShift, rollSpecial, out special) ?? RollBusiness(s, rollBusiness, pick);

        /// <summary>A place with no spot of its own on the town's map is served
        /// at an address the job already reaches: which of the neighbours'
        /// doors, by its share of the way up the street (0 = the first house,
        /// 1 = the last).</summary>
        public static float AddressShare(string placeId) =>
            placeId == "tow" ? 0.25f : placeId == "taxi" ? 0.60f : placeId == SprayId ? 0.85f : placeId == PlaceShops.ClothesId ? 0.42f : placeId == PlaceShops.WheelsId ? 0.08f : 1f;

        // =================== DRIVING TO THE HIDDEN SHOPS (round MENU-OPEN, 2026-12-13) ===================
        //
        // Once known, a hidden shop is driven to: a row on the departure screen,
        // and a door in the town at the address its deliveries already use (a
        // run-time prompt on that neighbour's door; no scene change). The car
        // stands there like on a forecourt and the door opens its counter.
        // Needs the house menu (the counter is the house menu's).

        /// <summary>The hidden shop picked on the departure screen ("" = none):
        /// the town marks its door. Not saved.</summary>
        public static string DriveDest = "";

        /// <summary>Can the player drive to this place's door now?</summary>
        public static bool Drivable(LifeState s, Place p) =>
            HomeMenu.On && p != null && (On && IsHiddenShop(p.id) || PlaceShops.Is(p.id)) && Places.IsKnown(s, p);   // (the clothing shop and the wheel shop stand at such a door too, until the owner gives them a street)

        /// <summary>The known hidden shops, in the table's order.</summary>
        public static List<Place> DrivableShops(LifeState s)
        {
            var list = new List<Place>();
            if (!HomeMenu.On || s == null) return list;
            foreach (var p in Places.All) if (Drivable(s, p)) list.Add(p);
            return list;
        }

        /// <summary>Which of the town's <paramref name="doors"/> neighbours'
        /// doors is this place's address (the delivery job's own rule).</summary>
        public static int DoorIndex(string placeId, int doors) =>
            doors <= 0 ? -1 : Mathf.Clamp(Mathf.RoundToInt(AddressShare(placeId) * (doors - 1)), 0, doors - 1);

        /// <summary>The counter page a hidden shop's door opens.</summary>
        public static string DoorPage(Place p) => CarWhere.PageOf(p);

        /// <summary>The order's words at the counter: what kind it is, said
        /// FIRST (a special delivery names nobody: the address is all the player
        /// is told), and what rides on it, said after the quote.</summary>
        public static string OrderLead(string placeId, bool special) =>
            string.IsNullOrEmpty(placeId) ? "" : special ? "SPECIAL DELIVERY, AN ADDRESS NOT ON YOUR MAP: " : "A BUSINESS ORDER: ";

        public static string OrderTail(string placeId, bool special) =>
            string.IsNullOrEmpty(placeId) ? "" : special ? " ON TIME AND INTACT, OR NO WORD COMES BACK." : " IT COUNTS WITH THEM.";

        // ---------------- the judgement ----------------
        /// <summary>
        /// THE DROP IS MADE. The record (every address) and, for a business,
        /// its standing; for a special delivery made on time and intact, the
        /// hidden shop is heard of (Places.Learn) and the standing with it
        /// starts above neutral; failed, nothing is revealed and it can come
        /// round again once the record is good again. "On time and intact" is
        /// the job's own measure (Clubs.DroveWell). Returns the line for the
        /// delivery-done panel, or null for an ordinary house.
        /// </summary>
        public static string JudgeDelivery(LifeState s, string placeId, bool special, LifeRules.DeliveryOutcome o,
                                           float consumable)
        {
            if (!On || s == null) return null;
            var r = Rel(s);
            bool good = Clubs.DroveWell(o.seconds, o.parSeconds, o.condition, consumable, o.refused);
            bool damaged = o.refused || o.condition < Clubs.MeetOrderMinCondition || (consumable >= 0f && consumable < 0.999f);
            bool late = !(o.parSeconds > 0f && o.seconds > 0f && o.seconds <= o.parSeconds * Clubs.MeetOrderParShare);
            r.drops++;
            if (good) { r.goodDrops++; r.goodRun++; } else r.goodRun = 0;

            var p = Places.ById(placeId);
            if (p == null || !HasStanding(p)) return null;
            string verdict = good ? "ON TIME AND INTACT" : o.refused ? "REFUSED" : late && damaged ? "LATE AND DAMAGED"
                           : late ? "LATE" : "DAMAGED";

            if (special)
            {
                if (!good)
                {
                    r.specialsFailed++;
                    s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": a special delivery went wrong (" +
                                      verdict.ToLowerInvariant() + ") - no word came back");
                    return "SPECIAL DELIVERY FAILED - " + verdict;
                }
                r.specialsMade++;
                bool heard = Places.Learn(s, placeId, "a special delivery");
                var hs = Ensure(s, placeId);
                if (heard) hs.points = Mathf.Max(hs.points, SpecialStartPoints);
                hs.good++;
                hs.lastDay = s.day;
                return "MADE IT - YOU HEARD ABOUT " + p.name;
            }

            var st = Ensure(s, placeId);
            int was = LevelOfPoints(st.points);
            int delta = good ? GoodDelta : o.refused || (late && damaged) ? BothDelta : late ? LateDelta : DamagedDelta;
            st.points = Mathf.Clamp(st.points + delta, -MaxPoints, MaxPoints);
            if (good) st.good++; else st.bad++;
            st.lastDay = s.day;
            int now = LevelOfPoints(st.points);
            s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": delivery to " + PhoneTalk.Sentence(p.name) + " " +
                              verdict.ToLowerInvariant() + " - standing " + LevelNames[now].ToLowerInvariant());
            // The place is named on the panel's own line above; the note has 600 units.
            return verdict + " - STANDING " + (now != was ? "NOW " : "STILL ") + LevelNames[now];
        }

        // ---------------- debug ----------------
        /// <summary>DEBUG: the next order at the counter is a special delivery. Returns the toast.</summary>
        public static string DebugForceSpecial(LifeState s)
        {
            string no = SpecialRefusal(s);
            if (no != null) return "DEBUG: NO SPECIAL DELIVERY - " + no.ToUpperInvariant();
            Rel(s).forceSpecial = true;
            return "DEBUG: THE NEXT ORDER AT TONY'S IS A SPECIAL DELIVERY";
        }

        /// <summary>DEBUG: the next order at the counter is for a business, each press the next one in turn.</summary>
        public static string DebugForceBusiness(LifeState s)
        {
            if (!On || s == null) return "DEBUG: THE LAB ROW IS OFF";
            var pool = Businesses(s);
            if (pool.Count == 0) return "DEBUG: NO BUSINESS KNOWN";
            var r = Rel(s);
            int at = pool.FindIndex(p => p.id == r.forceBusiness);
            var next = pool[(at + 1) % pool.Count];
            r.forceBusiness = next.id;
            return "DEBUG: THE NEXT ORDER AT TONY'S IS FOR " + next.name;
        }
    }
}

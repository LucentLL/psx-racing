using System;
using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One thing in the player's closet: the garment in the colors he bought it in ("" = as it was sewn).</summary>
    [Serializable]
    public class ClosetPiece
    {
        public string id = "", first = "", second = "";
        /// <summary>The day he got it; 0: it was his from the start.</summary>
        public int day;
    }

    /// <summary>The curb rash of one stored set (WheelSets.Rims).</summary>
    [Serializable] public class RackRash { public string key = ""; public List<CarFault> rows = new List<CarFault>(); }

    /// <summary>
    /// TWO SHOPS OF THE PLAYER'S OWN KIND OF MONEY (owner, 2026-12-31, slide 15: "Along with a Wheel Shop, I'd like to add a Clothing Shop as well. Just one
    /// of each for now"): SECOND GEAR sells what one wears, ROLLING STOCK wheels. Places like the others: on the map, in the phone book, a page on the web
    /// that says what they have; what is bought is bought in person. They have a door in town at an address the deliveries already use (until the owner
    /// puts them somewhere), one drives there or takes a cab.
    ///
    /// DELIVERIES ("Delivering pizzas to these shops (and doing it well and fast) can give the player better deals or even unlock rare wheels/clothes"):
    /// the standing is Relations'; on top of it three good ones are 10 percent, six are 15 and the rare shelf. Every number is here.
    /// </summary>
    public static class PlaceShops
    {
        public const string ClothesId = "secondgear", ClothesName = "SECOND GEAR", ClothesPage = "clothes";
        public const string WheelsId = "rollingstock", WheelsName = "ROLLING STOCK", WheelsPage = "wheelshop";

        /// <summary>LAB "clothesshop" and "wheelshop".</summary>
        public static bool ClothesOn = Environment.GetEnvironmentVariable("PSX_CLOTHESSHOP") != "0";
        public const bool WheelsDefault = true;
        public static bool WheelsOn = Environment.GetEnvironmentVariable("PSX_WHEELSHOP") is string w ? w == "1" : WheelsDefault;

        public static bool Is(string id) => id == ClothesId || id == WheelsId;
        /// <summary>Open for business: its row is on, and for the clothes there is a wardrobe in this build.</summary>
        public static bool Up(string id) => HomeMenu.On && (id == ClothesId ? ClothesOn && (Wear.Ready || TestWardrobe) : id == WheelsId && WheelsOn);
        /// <summary>The self-test has no wardrobe files.</summary>
        public static bool TestWardrobe;
        public static string PageOf(string id) => id == ClothesId ? ClothesPage : id == WheelsId ? WheelsPage : "";
        public static bool IsPage(string tab) => tab == ClothesPage || tab == WheelsPage;

        /// <summary>He stands in it: walked in from the street or set down by the cab.</summary>
        public static bool Here(LifeState s, string id)
        {
            var p = Places.ById(id);
            return p != null && (Town.TownReturn.Pending ? Town.TownReturn.VenueName == p.name : HomeCalls.ByTaxi(s) && HomeCalls.TaxiPlaceId == id);
        }

        // ---- what good deliveries are worth here -------------------------------------------------------------------------------------------
        public const int FriendAt = 3, FamilyAt = 6;
        public const float FamilyFactor = 0.85f;
        /// <summary>Good deliveries here, less the bad ones.</summary>
        public static int Net(LifeState s, string id) { var st = Relations.On ? Relations.Find(s, id) : null; return st == null ? 0 : st.good - st.bad; }
        /// <summary>The rare shelf is shown to him.</summary>
        public static bool Family(LifeState s, string id) => Is(id) && Net(s, id) >= FamilyAt && Relations.Level(s, id) == 4;

        /// <summary>What the person at the counter says when he comes in.</summary>
        public static string Says(LifeState s, string id)
        {
            int level = Relations.On ? Relations.Level(s, id) : 2; bool clothes = id == ClothesId;
            if (Family(s, id)) return clothes ? "\"There you are. I kept two things back for you, over on the end. Fifteen percent off, like always.\""
                                              : "\"There you are. I kept a set back for you. Fifteen percent off, like always.\"";
            if (level >= 4) return "\"You are the one who gets here while it is hot. Ten percent off, anything you like.\"";
            if (level <= 1) return "\"You are the one who drops the pizzas. Prices are what they are.\"";
            if (level == 3) return "\"Thanks for the other night. Five percent off for you.\"";
            return clothes ? "\"Anything you like, try it on. The mirror is right there.\"" : "\"Look around. Nothing goes on your car before you have seen it on your car.\"";
        }

        // ---- the clothes -------------------------------------------------------------------------------------------------------------------
        /// <summary>1999 money, by piece. What is not in the table is not sold (the staff pass: nobody buys one).</summary>
        static readonly Dictionary<string, int> tags = new Dictionary<string, int>
        {
            { "top_025", 12 }, { "top_008", 18 }, { "top_011", 24 }, { "top_068", 28 }, { "top_015", 30 }, { "top_036", 32 }, { "top_045", 38 }, { "top_023", 42 },
            { "top_001", 45 }, { "top_029", 48 }, { "top_076", 60 }, { "top_079", 75 }, { "top_052", 85 }, { "top_014", 110 }, { "top_005", 130 }, { "top_019", 140 },
            { "bottom_066", 22 }, { "bottom_008", 24 }, { "bottom_012", 28 }, { "bottom_036", 30 }, { "bottom_014", 32 }, { "bottom_076", 34 }, { "bottom_001", 35 }, { "bottom_025", 36 },
            { "bottom_080", 38 }, { "bottom_068", 40 }, { "bottom_052", 40 }, { "bottom_005", 42 },
            { "shoes_014", 45 }, { "shoes_019", 50 }, { "shoes_047", 60 }, { "shoes_036", 65 }, { "shoes_001", 75 }, { "shoes_052", 80 }, { "shoes_015", 85 }, { "shoes_020", 90 },
            { "hat_beanie", 12 }, { "hat_017", 18 }, { "glasses_014", 25 }, { "glasses_013", 25 }, { "glasses_087", 30 }, { "extra_006", 20 },
            { "top_fitted", 16 }, { "top_sprint", 26 }, { "top_apex", 24 }, { "top_pit08", 30 }, { "top_pit01", 42 }, { "top_pit15", 55 }, { "top_pit13", 48 }, { "top_pit04", 90 },
            { "bottom_circuit", 28 }, { "bottom_pit12", 24 }, { "bottom_pit07", 30 }, { "bottom_pit01", 34 }, { "bottom_pit04", 34 }, { "bottom_pit13", 36 }, { "bottom_pit09", 40 }, { "bottom_pit08", 42 },
            { "shoes_008", 48 }, { "shoes_pit12", 50 }, { "shoes_pit08", 65 }, { "shoes_pit11", 75 }, { "shoes_pit13", 80 }, { "shoes_pit04", 85 }, { "shoes_pit09", 95 },
            { "hat_skater", 12 }, { "hat_pit15", 14 }, { "hat_pit16", 16 }, { "hat_pit16back", 16 }, { "hat_pit18", 16 }, { "extra_pit06", 15 }, { "extra_pit09", 18 },
        };
        /// <summary>Kept back for the one who never let them down.</summary>
        public static readonly string[] RareClothes = { "top_019", "top_079" };
        /// <summary>Everybody has these at home.</summary>
        public static readonly string[] Basics = { "top_008", "bottom_001", "shoes_014" };

        public static bool Sold(string id) => id != null && tags.ContainsKey(id);
        public static bool Rare(string id) => Array.IndexOf(RareClothes, id) >= 0;
        public static int Tag(string id) => id != null && tags.TryGetValue(id, out int p) ? p : 0;
        public static int Price(LifeState s, string id) => Relations.Price(s, ClothesId, Tag(id));
        public static IEnumerable<string> Stock => tags.Keys;
        static readonly string[] words = { "", "", "jackets and shirts", "jeans, work pants, shorts", "shoes and boots", "a cap, a beanie", "glasses", "a belt bag" };
        /// <summary>What they have for this part of him, in a few words.</summary>
        public static string Words(int slot) => words[Mathf.Clamp(slot, 0, 7)];

        /// <summary>The colors a garment hangs there in: as it was sewn, and five dyes of the creator's, always the same ones for a garment.</summary>
        public static List<(string hex, string name)> Colors(string id)
        {
            var l = new List<(string, string)> { ("", "AS IT WAS SEWN") }; int n = Wear.Dyes.Length - 1, h = 7; foreach (char c in id ?? "") h = (h * 31 + c) % 9973;
            for (int i = 0; i < 5; i++) { var d = Wear.Dyes[1 + (h + i * 7) % n]; l.Add((d.hex, d.name)); }
            return l;
        }
        /// <summary>On the wall for him today.</summary>
        public static bool Shown(LifeState s, string id) => Sold(id) && (Rare(id) ? Family(s, ClothesId) || Closet.Has(s, id) : OnRail(s, id));

        /// <summary>The rails hold so many pieces of a kind; every Monday some go back and others come (owner, 2027-01-02: new clothes), always the same ones in a given week.</summary>
        static readonly int[] holds = { 0, 0, 14, 12, 8, 2, 3, 1 };
        static bool OnRail(LifeState s, string id)
        {
            if (TestWardrobe) return true; int slot = Closet.SlotOf(id), n = 0, at = -1; if (slot < 0) return false; foreach (var q in tags.Keys) if (Closet.SlotOf(q) == slot && !Rare(q)) { if (q == id) at = n; n++; } int hold = holds[slot]; if (n <= hold) return true;
            int week = s != null ? Mathf.Max(0, s.day) / 7 : 0, step = Mathf.Max(1, hold / 2); return ((at - (week + 1) * step) % n + n) % n < hold;
        }

        /// <summary>Why this is not his for the money now, in capitals; null: it is.</summary>
        public static string No(LifeState s, string id, string first, string second)
        {
            if (s == null || !Sold(id) || !Shown(s, id)) return "NOT FOR SALE";
            if (s.person == null || !s.person.Made) return "MAKE YOUR OWN PERSON FIRST";
            if (!Here(s, ClothesId)) return "PAID AT THE COUNTER";
            if (Closet.Find(s, id, first, second) != null) return "YOU HAVE THIS ONE";
            int p = Price(s, id); return s.money < p ? MenuKit.Money(p - s.money) + " SHORT" : null;
        }

        /// <summary>Paid, and into the closet. The reason it was not, or null.</summary>
        public static string Buy(LifeState s, string id, string first, string second, string name)
        {
            string no = No(s, id, first, second); if (no != null) return no;
            int p = Price(s, id); s.money -= p; Closet.Add(s, id, first, second, Mathf.Max(1, s.day));
            if (s.calendarLog != null) s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": bought " + (name ?? "clothes").ToLowerInvariant() + " at Second Gear - " + MenuKit.Money(p));
            return null;
        }
    }

    /// <summary>
    /// WHAT HE OWNS TO WEAR. Face, hair and body stay free to change; what is worn comes out of here. It is filled the first time he makes a person of his own
    /// (what he chose then, and the basics): so a new career and an older one with a ready person choose freely once. A ready person keeps his clothes, they
    /// are sewn to him; the page says so.
    /// </summary>
    public static class Closet
    {
        public static List<ClosetPiece> Of(LifeState s) => s.closet ?? (s.closet = new List<ClosetPiece>());
        /// <summary>He has one: the creator offers only what is in it.</summary>
        public static bool Kept(LifeState s) => s != null && PlaceShops.Up(PlaceShops.ClothesId) && s.closet != null && s.closet.Count > 0;

        public static ClosetPiece Find(LifeState s, string id, string first, string second)
        {
            if (s == null || s.closet == null) return null;
            foreach (var c in s.closet) if (c != null && c.id == id && (c.first ?? "") == (first ?? "") && (c.second ?? "") == (second ?? "")) return c;
            return null;
        }
        public static bool Has(LifeState s, string id) { if (s != null && s.closet != null) foreach (var c in s.closet) if (c != null && c.id == id) return true; return false; }
        public static void Add(LifeState s, string id, string first, string second, int day)
        {
            if (string.IsNullOrEmpty(id) || Find(s, id, first, second) != null) return;
            Of(s).Add(new ClosetPiece { id = id, first = first ?? "", second = second ?? "", day = day });
        }

        /// <summary>The slots of a look that are clothes (face and hair are himself).</summary>
        public static bool IsClothes(int slot) => slot >= Wear.Top && slot <= Wear.Extra;
        static readonly string[] Starts = { "face_", "hair_", "top_", "bottom_", "shoes_", "hat_", "glasses_", "extra_" };
        public static int SlotOf(string id) { for (int i = 0; i < Starts.Length; i++) if (id != null && id.StartsWith(Starts[i], StringComparison.Ordinal)) return i; return -1; }

        /// <summary>The closet begins: what he wears now, and the basics.</summary>
        public static void Begin(LifeState s, Wear.Look worn)
        {
            if (s == null) return;
            if (worn != null) for (int i = Wear.Top; i <= Wear.Extra; i++) Add(s, Wear.Instead(worn.Piece(i)), worn.Color(i, false), worn.Color(i, true), 0);
            foreach (var id in PlaceShops.Basics) if (!Has(s, id)) Add(s, id, "", "", 0);
        }

        /// <summary>He has just been made (or changed): the closet begins, if there is none yet.</summary>
        public static void Fill(LifeState s) { if (s != null && PlaceShops.Up(PlaceShops.ClothesId) && s.person != null && s.person.Made && Of(s).Count == 0) Begin(s, Wear.Read(s.person.wear)); }

        /// <summary>Everything of this slot, in the order he got it.</summary>
        public static List<ClosetPiece> Rail(LifeState s, int slot)
        {
            var l = new List<ClosetPiece>(); if (s != null && s.closet != null) foreach (var c in s.closet) if (c != null && SlotOf(c.id) == slot) l.Add(c);
            return l;
        }

        /// <summary>A look with nothing on it that is not his: a piece he does not own (a ready look, SHUFFLE, a file) gives way to what <paramref name="was"/> wears.</summary>
        public static Wear.Look Only(LifeState s, Wear.Look l, Wear.Look was)
        {
            if (!Kept(s) || l == null) return l;
            for (int i = Wear.Top; i <= Wear.Extra; i++)
            {
                string id = l.Piece(i); if (id == "" ? i >= Wear.Hat : Find(s, id, l.Color(i, false), l.Color(i, true)) != null) continue;
                string w = was != null ? was.Piece(i) : ""; bool his = w != "" && Find(s, w, was.Color(i, false), was.Color(i, true)) != null;
                if (his) { l.Piece(i, w); l.Color(i, false, was.Color(i, false)); l.Color(i, true, was.Color(i, true)); continue; }
                var rail = Rail(s, i); if (i >= Wear.Hat || rail.Count == 0) { if (i >= Wear.Hat) l.Piece(i, ""); continue; }
                l.Piece(i, rail[0].id); l.Color(i, false, rail[0].first); l.Color(i, true, rail[0].second);
            }
            return l;
        }
        /// <summary>SHUFFLE out of the closet: something else of his in every slot.</summary>
        public static void Any(LifeState s, Wear.Look l, Func<float> roll)
        {
            if (!Kept(s)) return;
            for (int i = Wear.Top; i <= Wear.Extra; i++)
            {
                var rail = Rail(s, i); int none = i >= Wear.Hat ? 1 : 0, n = rail.Count + none; if (n == 0) continue;
                int k = Mathf.Min(n - 1, (int)(roll() * n)); if (k < none) { l.Piece(i, ""); l.Color(i, false, ""); l.Color(i, true, ""); continue; }
                var c = rail[k - none]; l.Piece(i, c.id); l.Color(i, false, c.first); l.Color(i, true, c.second);
            }
        }
    }
}

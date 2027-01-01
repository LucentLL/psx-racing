using System.Collections.Generic;

namespace PSXRacing
{
    /// <summary>
    /// KEEP OR CUT, the LAB's first tab (owner, 2026-12-30: "Features already in progress should be in the build. Then I work
    /// on refinements and removing superfluous or unfun features"): the big features side by side, ON or OFF, each with what it
    /// is and what the game does without it. NO SWITCH OF ITS OWN: every row here is a row of another tab (or the settings'
    /// DAMAGE) under a plain name, and flips that one. A row whose branch is not in the build is left out.
    /// </summary>
    public static class LabKeep
    {
        /// <summary>Not a LAB row: GAMEPLAY > DAMAGE, the same item.</summary>
        const string Damage = "=damage";

        /// <summary>Page, row, its name here and its line here (null: the row's own).</summary>
        static readonly (string page, string id, string name, string line)[] Table =
        {
            ("RACES, PLACES", "dragstrip", "DRAG STRIP", "Concord, northeast of Charlotte: the quarter mile with its pits, stands and tree, in the track lists and on the map."),
            ("RACES, PLACES", "dragstage", "STAGE THE CAR YOURSELF", "At the strip's tree nobody stops the car for you: roll in, watch the two top lamps, brake in the beam. OFF: the car creeps in by itself."),
            ("RACES, PLACES", "streetracers", "STREET RACERS", null),
            ("RACES, PLACES", "eventgap", "EVENT TIMELINE", "Between two races of a cup: the hours to the next start, what you know is wrong with the car, and what you can still do. OFF: straight home."),
            ("RACES, PLACES", "camcorder", "CAMCORDER REPLAYS", "Replays filmed by bystanders, from the next one on. OFF: trackside cameras."),

            ("THE CAR", Damage, "CAR DAMAGE: WHAT IT DOES", null),
            ("THE CAR", "crashbody", "BODY BENDS WHERE HIT", "The metal gives way where you hit it; ten of the cars you can own still have the older dents. OFF: the older dents on all."),
            ("THE CAR", "frontpush", null, null),
            ("THE CAR", "carparts", "OPEN HOOD, TRUNK, DOORS", "Parked: O, D-pad down or OPEN. Not every car has parts that open yet. A hard crash can tear them open too."),
            ("THE CAR", "realengines", "MODELED ENGINES", "Under the open hood: an engine with its radiator, battery and hoses, where a car has one. OFF: plain blocks."),
            ("THE CAR", "undercar", "REAL PARTS UNDER THE CAR", "The '94 240SX on the lift, on stands or on its roof: springs, arms, brakes, shafts, exhaust, and they move. OFF: the painted floor."),
            ("THE CAR", "inspectbench", "SKILL CHECKS ON THE CAR", "INSPECT: each job shows your skill, the chance, the time and the risk, with the car beside it. OFF: the two older pages."),
            ("THE CAR", "inspectpicture", null, null),
            ("THE CAR", "standinengine", null, null),

            ("LIFE, PC, PHONE", "dyno", "DYNO SHOP", null),
            ("LIFE, PC, PHONE", "clothesshop", "CLOTHING SHOP", "SECOND GEAR in town: try it on at the mirror, pay at the counter. A person you made dresses from his closet. OFF: every piece is free."),
            ("LIFE, PC, PHONE", "wheelshop", "WHEEL SHOP", "ROLLING STOCK in town: wheels seen on your own car before you pay. OFF: no shop."),
            ("LIFE, PC, PHONE", "wheeldesign", "WHEELS ON TRIAL", "ROLLING STOCK also shows new wheels whose shape and name are not decided yet. OFF: only what is sold."),
            ("LIFE, PC, PHONE", "cityvisit", "GO AND SEE A CAR", "An advert names an address in Charlotte: drive there, look at the car, drive it, buy it. OFF: the seller's own lot."),
            ("LIFE, PC, PHONE", "relations", "STANDING WITH BUSINESSES", "Orders for businesses, what they think of you, special deliveries, two hidden shops. OFF: none of it."),
            ("LIFE, PC, PHONE", "homemenu", "HOUSE MENU: PC AND PHONE", "At home: GARAGE, COMPUTER, PHONE. OFF: the older tabs."),
            ("LIFE, PC, PHONE", "garageroom", "GARAGE IN ONE ROOM", "The GARAGE tab is your garage: press the car, tire rack, parts, tool chest, jack or gas can. OFF: the older page and the INVENTORY tab."),
            ("LIFE, PC, PHONE", "pcmodel", "COMPUTER ON THE DESK", "The screen is live on a modeled PC. OFF: the computer fills the window."),
            ("LIFE, PC, PHONE", "phonetalk", "PHONE CONVERSATIONS", "Shops know your car, look at it, call back and take orders. OFF: a list of options."),
            ("LIFE, PC, PHONE", "phoneover", "PHONE OVER THE SCREEN", "Calls stand over the page you are on; P or the pad's VIEW takes the phone out. OFF: a PHONE page."),
            ("LIFE, PC, PHONE", "footage", "RACE FOOTAGE ON THE COMPUTER", "Saved races are files at home: once each to CD for the video store, or to a magazine. OFF: the tape shelf and the video counter."),
            ("LIFE, PC, PHONE", "shoppc", "TONY'S COMPUTER", "At work: today's orders, a map with the way, PRINT. OFF: the counter hands the order over."),
        };

        public static IEnumerable<string> Ids { get { foreach (var t in Table) if (t.id != Damage) yield return t.id; } }

        static LabRow Row(string id)
        {
            var r = LabSwitches.Find(id);
            return r != null && r.Present && (!r.pcOnly || PlatformProfile.PC) ? r : null;
        }

        /// <summary>The LAB rows this tab shows.</summary>
        public static List<LabRow> Rows()
        {
            var list = new List<LabRow>();
            foreach (var id in Ids) { var r = Row(id); if (r != null) list.Add(r); }
            return list;
        }

        /// <summary>The tab's rows. Here every one says ON or OFF, and none jumps to a page CHANGED.</summary>
        public static void Add(List<SettingItem> list)
        {
            foreach (var t in Table)
            {
                if (t.id == Damage)
                {
                    var d = SettingsCatalog.DamageItem();
                    if (d == null) continue;   // (no career and no arcade race: the settings have no such row either)
                    d.name = t.name; d.page = t.page;
                    list.Add(d);
                    continue;
                }
                var r = Row(t.id);
                if (r == null) continue;
                bool stuck = r.when == LabWhen.BuiltIn || r.EnvHeld;
                list.Add(new SettingItem
                {
                    tab = SettingsTab.System, name = t.name ?? r.name, page = t.page,
                    value = () => LabCatalog.State(r, r.Chosen ? "ON" : "OFF"),
                    blurb = (r.EnvHeld ? "SET BY THE LAUNCH FILE. " : LabCatalog.When(r.when) + ". ") + (t.line ?? r.look),
                    apply = stuck ? (System.Action)null : () => LabSwitches.Flip(r), dim = stuck,
                });
            }
        }
    }
}

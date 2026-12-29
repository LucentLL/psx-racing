using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND MENU-OPEN (2026-12-13): the house menu's four open items, as the
    /// owner asked for them - a hold on a junkyard part (the phone's greyed
    /// row), collecting a car by arriving in another one, and the buttons that
    /// send a car to a hidden shop by road. (The insurer on the road is the
    /// pause menu's; the doors themselves are TownWorld's.) The rules are in
    /// Junkyard (the hold), HomeCalls (the swap, the cover) and Relations (the
    /// drive); this file draws.
    /// </summary>
    public partial class LifeHomeScreen
    {
        // ---------------- the yard's hold, on the phone ----------------
        const int HoldNotPicking = -1, HoldPickShelf = -2;
        /// <summary>The phone's hold picker: not up, choosing a rack, or a rack's parts (0..2).</summary>
        int phoneHoldShelf = HoldNotPicking;
        bool YardHoldPicking => phoneHoldShelf != HoldNotPicking && Junkyard.Held(S) == null;

        /// <summary>What the yard asks for a part from this player today (their
        /// active car's quote, or the spare's price), as the counter charges it.</summary>
        string YardPriceWords(YardPart part)
        {
            var car = S.ActiveCar;
            var q = Junkyard.GetQuote(S, car, car != null ? CarCatalog.Get(car.specId) : null, part);
            return q.available ? MenuKit.Money(q.price) : MenuKit.Money(Junkyard.RackKeepPrice(part)) + " as a spare";
        }

        /// <summary>"Radiator (fair), $120, until the end of 14 DEC."</summary>
        string YardHoldLine(YardPart part) =>
            Shown.Of(part.label) + " (" + Junkyard.GradeWord(part.grade).ToLowerInvariant() + "), " + YardPriceWords(part) +
            ", until the end of " + LifeRules.LogDate(part.heldUntil) + ".";

        /// <summary>The yard's own rows on its number: the hold.</summary>
        void YardHoldOptions(List<PhoneOption> o)
        {
            var held = Junkyard.Held(S);
            if (held != null)
            {
                o.Add(new PhoneOption("WHAT ARE YOU HOLDING FOR ME?", () =>
                    PhoneSay("\"" + YardHoldLine(held) + " Cash at the counter when you come.\"")));
                o.Add(new PhoneOption("LET THE HOLD GO", () =>
                {
                    Junkyard.DropHold(S);
                    LifeSimManager.Save();
                    PhoneSay("\"Back on the rack. No harm done.\"");
                }));
                return;
            }
            bool any = S.junkyard != null && S.junkyard.Count > 0;
            o.Add(new PhoneOption(any ? "HOLD A PART FOR ME" : "HOLD A PART FOR ME - NOTHING IS RACKED",
                any ? (UnityEngine.Events.UnityAction)(() =>
                {
                    phoneHoldShelf = HoldPickShelf; phoneOptPage = 0;
                    PhoneSay("\"One part, until we close tomorrow. You pay when you come for it. Which rack?\"");
                }) : null));
        }

        /// <summary>The picker: the racks, then one rack's parts.</summary>
        List<PhoneOption> YardHoldPickOptions()
        {
            var o = new List<PhoneOption>();
            if (phoneHoldShelf < 0 || phoneHoldShelf >= Junkyard.ShelfNames.Length)
            {
                for (int sh = 0; sh < Junkyard.ShelfNames.Length; sh++)
                {
                    int n = Junkyard.OnShelf(S, (Junkyard.Shelf)sh).Count;
                    int shc = sh;
                    o.Add(new PhoneOption(Junkyard.ShelfNames[sh] + " - " + n + (n == 1 ? " PART" : " PARTS"),
                        n > 0 ? (UnityEngine.Events.UnityAction)(() => { phoneHoldShelf = shc; phoneOptPage = 0; PhoneSay("\"Which one?\""); }) : null));
                }
            }
            else
            {
                var parts = Junkyard.OnShelf(S, (Junkyard.Shelf)phoneHoldShelf);
                for (int i = 0; i < parts.Count && i < 5; i++)
                {
                    var part = parts[i];
                    o.Add(new PhoneOption("HOLD: " + Shown.Of(part.label).ToUpperInvariant(), () =>
                    {
                        string err = Junkyard.Hold(S, part);
                        LifeSimManager.Save();
                        phoneHoldShelf = HoldNotPicking; phoneOptPage = 0;
                        PhoneSay(err != null ? "\"No - " + err + ".\""
                            : "\"It has your name on it until we close on " + LifeRules.LogDate(part.heldUntil) + ". " +
                              YardPriceWords(part) + " at the counter, cash.\"");
                    }, Junkyard.GradeWord(part.grade).ToUpperInvariant() + "  ·  " + YardPriceWords(part).ToUpperInvariant()));
                }
                o.Add(new PhoneOption("ANOTHER RACK", () => { phoneHoldShelf = HoldPickShelf; phoneOptPage = 0; PhoneSay("\"Which rack?\""); }));
            }
            o.Add(new PhoneOption("NEVER MIND", () => { phoneHoldShelf = HoldNotPicking; phoneOptPage = 0; PhoneSay(""); }));
            return o;
        }

        // ---------------- the swap, at a counter ----------------

        /// <summary>
        /// DRIVE [A] HOME, LEAVE [B] HERE: the player drove <paramref name="driven"/>
        /// to the place where <paramref name="waiting"/> stands ready. Two lines
        /// in one button (two car names do not fit one).
        /// </summary>
        void SwapButton(ref float y, float bx, float bw, OwnedCar waiting, OwnedCar driven, Place here)
        {
            string no = HomeCalls.SwapRefusal(S, waiting, driven, here);
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 62f),
                no == null ? Timed("THE DRIVE HOME", "GO HOME ANYWAY", () =>
                {
                    string err = HomeCalls.SwapAndDriveHome(S, waiting, driven, here);
                    LifeSimManager.Save();
                    if (err == null) { garageCarId = waiting.id; tab = "garage"; }
                    Rebuild();
                    Toast(err != null ? err.ToUpperInvariant()
                        : ShortCarName(waiting).ToUpperInvariant() + " DRIVEN HOME - " + ShortCarName(driven).ToUpperInvariant() + " LEFT AT " + here.name);
                }) : null, 16, no == null ? GoBg : MenuKit.BtnBgDisabled);
            b.gameObject.name = "Btn_counter_swap_" + waiting.id;
            MenuKit.FitOneLine(MenuKit.Label(b.transform, "DRIVE " + ShortCarName(waiting).ToUpperInvariant() + " HOME", 20,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 13f), TextAnchor.MiddleCenter, Color.white, bw - 24f, 26f, bold: true), bw - 24f);
            MenuKit.FitOneLine(MenuKit.Label(b.transform,
                no == null ? (ShopTalk.BillOf(S, waiting) > 0 ? "PAY " + MenuKit.Money(ShopTalk.BillOf(S, waiting)) + ", LEAVE " : "LEAVE ") + ShortCarName(driven).ToUpperInvariant() + " HERE" : no.ToUpperInvariant(), MenuKit.Tiny,
                new Vector2(0.5f, 0.5f), new Vector2(0f, -14f), TextAnchor.MiddleCenter, MenuKit.Accent, bw - 24f, 24f), bw - 24f);
            y -= 70f;
        }

        /// <summary>The car the player drove to this counter, or null (by cab, or at home).</summary>
        OwnedCar DrivenHere() => Town.TownReturn.Pending ? S.FindCar(Town.TownReturn.CarId) : null;

        /// <summary>At a counter with the car the player drove in on the page:
        /// a swap button for every other car of theirs that waits here.</summary>
        void SwapRowsFor(ref float y, float bx, float bw, OwnedCar driven, Place here)
        {
            if (driven == null || here == null || S.cars == null) return;
            foreach (var c in S.cars)
                if (c != null && c != driven && CarWhere.WaitingAt(S, c) && CarWhere.CarAt(S, c, here))
                    SwapButton(ref y, bx, bw, c, driven, here);
        }

        // ---------------- by road to a hidden shop ----------------

        /// <summary>DRIVE IT TO [hidden shop], under a shop page's DRIVE IT THERE:
        /// one row for every known hidden shop that does this work.</summary>
        void HiddenDriveRows(ref float y, float bx, float bw, OwnedCar car, int venue)
        {
            foreach (var hp in Relations.DrivableShops(S))
            {
                if (CarWhere.VenueOfKind(hp.kind) != venue) continue;
                string no = DriveThereRefusal(car);
                var hpc = hp;
                var b = MenuKit.Button(body, no == null ? "DRIVE IT TO " + hp.name : "DRIVE IT TO " + hp.name + " - " + no.ToUpperInvariant(),
                    new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                    no == null ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.activeCar = car.id;
                        Relations.DriveDest = hpc.id;
                        LifeSimManager.Save();
                        tab = "drive";
                        Rebuild();
                        Toast("PICK " + hpc.name + " AT THE END OF THE STREET - ITS DOOR IS MARKED");
                    }) : null, 16, no == null ? GoBg : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_counter_drive_" + hp.id;
                MenuKit.FitOneLine(b.GetComponentInChildren<Text>(), bw - 20f);
                y -= 54f;
            }
        }
    }
}

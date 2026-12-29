using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>BODY WORK AT THE PAINT SHOP'S COUNTER, pressed (life148-1228): the owner's wreck, with a pad, a mouse, a finger and the keys, to
    /// the order and the car picked up straight; the way there from the mechanic's page. PSX_DESKSHOTS_PLAYONLY=body, started by LifePc148.PlayBody.</summary>
    public partial class DeskPlayRunner
    {
        /// <summary>The wreck stands at this place and he is at its counter (a cab brought him).</summary>
        static OwnedCar WreckAt(string place)
        {
            S.playerJob = ""; S.clubs.Clear(); S.evEntries.Clear(); S.bookings.Clear(); S.dutyLog.Clear(); S.pendingParts.Clear();
            if (S.phone != null) S.phone.cases.Clear();
            ShopTalk.Ringing = null;
            S.day = Mathf.Max(4, S.day); S.slotIndex = LifeRules.MorningSlot; S.money = 20000;
            var car = LifeSimSelfTest.BsWreckIn(S, false);
            string no = HomeCalls.Tow(S, car, place);
            Ok(no == null, "(the wreck is towed to " + place + ")", no);
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(S); HomeCalls.TaxiPlaceId = place;
            Duty.lastNotice = null; LifeSimManager.Save();
            return car;
        }
        void Page(string tab, OwnedCar car) { Set("garageCarId", car.id); Set("tab", tab); Call("Rebuild"); }
        string PaintView => Get<string>("paintView");
        static GameObject Job(string id) => Find("Btn_BODY_f_" + id);

        IEnumerator BodyWork()
        {
            DontDestroyOnLoad(gameObject);
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();

            DeskShots.Say("-- the paint shop, a pad");
            var car = WreckAt("paint");
            Page("paint", car); yield return Frames(8);
            navFrom = Sel();
            yield return PadPress("Btn_SPRAY");
            Ok(PaintView == "body" && S.pendingParts.Count == 0 && TextUp(t => t == "PAINT DOES NOT HIDE A DENT") && Find("Btn_JUST_PAINT") != null, "SPRAY IT on a dented car: nothing sprayed, the body work and JUST PAINT IT first", PaintView);
            EveryButton("the body work");
            yield return Press(GamepadButton.East); yield return Frames(3);
            Ok(PaintView == "" && Get<string>("tab") == "paint", "B: back to the colors, still in the shop", Get<string>("tab"));
            yield return PadPress("Btn_BODY_WORK");
            Ok(PaintView == "body" && Find("Btn_JUST_PAINT") == null, "BODY WORK: the list", PaintView);
            EveryButton("the body work, asked for");
            string tile = "Btn_BODY_f_" + DamageModel.GlassId;
            yield return PadPress(tile);
            Ok(ShopTalk.CaseOf(S, car).leftOut.Contains("f:" + DamageModel.GlassId) && Sel() == tile, "A on a job leaves it out, and the cursor stays on it", Sel());
            yield return Press(GamepadButton.South); yield return Frames(3);
            Ok(ShopTalk.CaseOf(S, car).leftOut.Count == 0, "A again: it is in");

            DeskShots.Say("-- a mouse, a finger, the keys");
            yield return Click(Job(DamageModel.GlassId)); yield return Frames(3);
            Ok(ShopTalk.CaseOf(S, car).leftOut.Count == 1, "a click leaves a job out");
            yield return TapOn(tile); yield return Frames(3);
            Ok(ShopTalk.CaseOf(S, car).leftOut.Count == 0, "a tap takes it back in");
            yield return Type(Key.Escape); yield return Frames(3);
            Ok(PaintView == "" && Get<string>("tab") == "paint", "ESC: back to the colors", Get<string>("tab"));
            yield return Click(Find("Btn_BODY_WORK")); yield return Frames(3);
            Ok(PaintView == "body", "a click on BODY WORK");
            int cash = S.money, total = ShopTalk.Total(S, ShopTalk.CaseOf(S, car), ShopTalk.Listed(ShopTalk.CaseOf(S, car)));
            yield return TapOn("Btn_ORDER_BODY"); yield return Frames(8);
            if (Asks) { SkipPrompt.Up.Answer(true); yield return Frames(6); }
            Ok(S.pendingParts.Count(p => p.carId == car.id) >= 6 && S.pendingParts.Any(p => p.carId == car.id && p.IsRespray) && S.money == cash && ShopTalk.BillOf(S, car) == total, "a tap on the order: body and paint are booked, the bill waits", MenuKit.Money(ShopTalk.BillOf(S, car)) + " of " + MenuKit.Money(total));
            for (int i = 0; i < 40 && CarWhere.AwayJob(S, car) != null; i++) LifeRules.SpendActivitySlot(S, LifeRules.ActSleep);
            cash = S.money;
            Ok(HomeCalls.Tow(S, car, "") == null && cash - S.money >= total && !car.faults.Any(f => BodyShop.Sends(f.id)) && car.paint >= 99f, "picked up: paid, straight and painted", MenuKit.Money(cash - S.money) + ", paint " + car.paint);

            DeskShots.Say("-- just the paint");
            car = WreckAt("paint");
            Page("paint", car); yield return Frames(6);
            yield return Click(Find("Btn_SPRAY")); yield return Frames(4);
            yield return Click(Find("Btn_JUST_PAINT")); yield return Frames(8);
            if (Asks) { SkipPrompt.Up.Answer(true); yield return Frames(6); }
            Ok(S.pendingParts.Count(p => p.carId == car.id) == 1 && S.pendingParts.Any(p => p.carId == car.id && p.IsRespray) && car.faults.Any(f => f.id == DamageModel.PanelId), "JUST PAINT IT: the paint alone, the dents stay", string.Join(", ", S.pendingParts.Select(p => p.label)));

            DeskShots.Say("-- the mechanic's page");
            car = WreckAt("mechanic");
            Page("service", car); yield return Frames(8);
            Ok(!FindObjectsByType<UnityEngine.UI.Text>().Any(t => t.isActiveAndEnabled && (t.text == BodyShop.Full || t.text == BodyShop.Patch || t.text == BodyShop.TouchUp)), "no body job on his list");
            navFrom = Sel();
            yield return PadPress("Btn_JOB_BODY"); yield return Frames(6);
            if (Asks) { SkipPrompt.Up.Answer(true); yield return Frames(6); }
            var at = CarWhere.StandPlace(S, car);
            Ok(at != null && at.id == "paint", "BODY + PAINT: the truck takes it to the paint shop", at != null ? at.id : "nowhere");
            screen = FindFirstObjectByType<LifeHomeScreen>();
        }
    }
}

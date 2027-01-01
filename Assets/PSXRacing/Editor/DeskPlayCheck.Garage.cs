using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>THE GARAGE ON ONE SCREEN, pressed (garage153): with a pad, the keys, a mouse and a finger to every thing in the room and back, what
    /// each does, the next car, no car, and the LAB row flipped under the page. PSX_DESKSHOTS_PLAYONLY=garage, started by Garage153Shots.PlayGarage.</summary>
    public partial class DeskPlayRunner
    {
        /// <summary>Everything a new career has in there, and the jack with its stands once they are bought.</summary>
        static readonly (string id, string page)[] InRoom = { ("rack", "wheels"), ("box", "toolbox"), ("parts", "parts"), ("jack", "garagejack"), ("stands", "garagejack"), ("gas", "garagegas") };
        int NamesUp() { int n = 0; foreach (var t in FindObjectsByType<RectTransform>()) if (t.name.StartsWith("GarageName_") && t.gameObject.activeInHierarchy) n++; return n; }
        IEnumerator Seconds(float s) { float t = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < t) yield return null; }
        CarViewer Eye => FindObjectsByType<CarViewer>().FirstOrDefault(v => v.Room != null);
        IEnumerator Settle() { for (int i = 0; i < 200 && (Eye == null || Eye.GarageMoving); i++) yield return null; yield return Frames(6); }

        IEnumerator GaragePlay()
        {
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();
            string clean = JsonUtility.ToJson(S);
            Garage153Shots.RoomSave(false);
            Set("garageShowId", ""); Set("garageCarId", ""); Go("garage"); yield return Settle();
            var tabs = Get<string[]>("tabIds");
            Ok(GarageRoom.Ready && System.Array.IndexOf(tabs, "inventory") < 0, "the room is in this project; no INVENTORY tab", string.Join(",", tabs));
            Ok(Find("GarageRoom") != null && Find("Btn_FUEL TRUCK") == null && Find("Btn_TOOLBOX") == null, "MY CARS is the room, without the row of buttons");
            Ok(Find("Btn_garage_impact") == null && Find("Btn_garage_lamp") == null && Find("Btn_garage_lift") == null && Find("Btn_garage_jack") == null && Find("Btn_garage_stands") == null, "nothing bought: no jack, stands, impact wrench, lamp or lift there");
            Ok(Sel() == "Btn_garage_car", "the cursor stands on the car", Sel());
            int first3 = NamesUp(); yield return Seconds(4.5f);
            Ok(first3 == 5 && NamesUp() == 1, "the names are up when the page opens, then only the one under the cursor", first3 + ", then " + NamesUp());
            navFrom = Sel(); yield return PadTo("Btn_garage_rack", v => { }); yield return Frames(3);
            Ok(NamesUp() == 1 && Find("GarageName_rack") != null, "the cursor on the rack: its name alone", NamesUp());

            DeskShots.Say("-- no jack yet: under the car");
            var mine = S.ActiveCar; mine.faults.Clear(); var rust = FaultCatalog.MakeById("frame_rust", "jpn"); rust.hidden = true; mine.faults.Add(rust);
            Inspection.Enter(S, mine);
            Set("inspectCarId", mine.id); Set("benchCarId", mine.id); Set("inspectComp", Inspection.Comp.Body); Set("benchSubKey", "framerails"); Go("inspect"); yield return Frames(6);
            string before = JsonUtility.ToJson(S);
            navFrom = Sel(); yield return PadPress("Btn_INSPECT"); yield return Frames(4);
            Ok(FindObjectsByType<UnityEngine.UI.Text>().Count(t => t.text.Contains(Inspection.NoLook)) >= 2, "INSPECT answers: " + Inspection.NoLook);
            Ok(JsonUtility.ToJson(S) == before, "and that cost nothing, found nothing and ruled nothing out");
            foreach (var way in new[] { "Btn_TOOLS_DRIVE", "Btn_TOOLS_CAB" }) { int n = -2; navFrom = Sel(); yield return PadTo(way, v => n = v); Ok(n >= 0, "the pad reaches " + way, n); }
            EveryButton("the bench without a jack");
            foreach (var t in Toolbox.All) if (t.id == Toolbox.Jack) { string no = Toolbox.Buy(S, t.id); Ok(no == null && Toolbox.Owned(S, t.id), "the jack and its stands, bought", no); }
            Set("benchSubKey", ""); Go("main"); yield return Frames(4); Go("garage"); yield return Settle();
            Ok(Find("Btn_garage_jack") != null && Find("Btn_garage_stands") != null && NamesUp() == 7, "now they stand in the room", NamesUp());

            foreach (string hand in new[] { "a pad", "the keys", "a mouse", "a finger" })
            {
                DeskShots.Say("-- the things in the room, " + hand);
                byKeys = hand == "the keys"; bool walks = byKeys || hand == "a pad", finger = hand == "a finger";
                foreach (var (id, page) in InRoom)
                {
                    string b = "Btn_garage_" + id;
                    if (Find(b) == null) { Ok(false, b + " is in the picture"); continue; }
                    if (walks)
                    {
                        navFrom = Sel(); int n = -2; yield return PadTo(b, v => n = v); yield return Frames(3);
                        Ok(n >= 0, hand + " reaches " + id, n >= 0 ? n + " presses" : "on " + Sel() + " from " + navFrom);
                        Ok(FindIn("GarageName_" + id, "Text") != null || Find("GarageName_" + id) != null, "its name is up");
                        yield return Press(GamepadButton.South);
                    }
                    else yield return Point(finger, At(Find(b)));
                    yield return Settle();
                    Ok(Get<string>("tab") == page, hand + " on " + id + ": its page", Get<string>("tab"));
                    EveryButton(page);
                    if (walks) yield return Press(GamepadButton.East); else yield return Point(finger, At(Find("Btn_<  BACK") ?? Find("Btn_< BACK") ?? Get<UnityEngine.UI.Button>("tabBack").gameObject));
                    yield return Settle();
                    Ok(Get<string>("tab") == "garage" && (!walks || Sel() == b), "back in the room" + (walks ? ", the cursor where he was" : ""), Get<string>("tab") + ", " + Sel());
                }
                if (walks) { navFrom = Sel(); yield return PadPress("Btn_garage_car"); } else yield return Point(finger, At(Find("Btn_garage_car")));
                yield return Settle();
                Ok(Get<string>("tab") == "carmenu", hand + " on the car: its page", Get<string>("tab"));
                if (walks) yield return Press(GamepadButton.East); else yield return Point(finger, At(Get<UnityEngine.UI.Button>("tabBack").gameObject));
                yield return Settle();
                if (finger) { yield return Seconds(4.5f); Ok(NamesUp() >= 7, "under a finger the names stay", NamesUp()); }
            }
            byKeys = false;

            DeskShots.Say("-- the row under the room");
            Go("garage"); yield return Settle();
            string first = S.activeCar, second = S.cars[1].id;
            navFrom = Sel(); yield return PadPress("Btn_>"); yield return Settle();
            Ok(Get<string>("garageShowId") == second && Sel() == "Btn_>", "the arrow: the next car, the cursor stays on it", Sel());
            yield return PadPress("Btn_GET IN");
            Ok(S.activeCar == second, "GET IN");
            yield return Click(Find("Btn_<")); yield return Settle();
            Ok(Get<string>("garageShowId") == first, "the other arrow, clicked");
            yield return Tap(At(Find("Btn_GET IN"))); yield return Settle();
            Ok(S.activeCar == first, "GET IN by a finger");
            yield return PadPress("Btn_ALL MY CARS"); yield return Settle();
            Ok(Get<bool>("garageList") && Find("GarageRoom") == null, "ALL MY CARS: the list");
            yield return Press(GamepadButton.East); yield return Settle();
            Ok(!Get<bool>("garageList") && Find("GarageRoom") != null, "B: the room again", Sel());
            EveryButton("the room");

            DeskShots.Say("-- what the things do");
            var car = S.ActiveCar; car.fuel = 30f; int cash = S.money, truck = LifeRules.CallOutRefuelCost(car);
            yield return Click(Find("Btn_garage_gas")); yield return Settle();
            yield return PadPress("Btn_FILL THE TANK");
            Ok(car.fuel > 99f && S.money == cash - truck, "the gas can: the tank is filled", "$" + (cash - S.money));
            yield return Press(GamepadButton.East); yield return Settle();
            yield return Click(Find("Btn_garage_jack")); yield return Settle();
            navFrom = Sel(); yield return PadPress("Btn_RAISE");
            Ok(Toolbox.RaiseOf(S, car) == Toolbox.Raise.Stands, "the jack: the car goes on stands", Toolbox.RaiseOf(S, car));
            yield return PadPress("Btn_RAISE");
            Ok(Toolbox.RaiseOf(S, car) == Toolbox.Raise.Ground, "and down again");
            yield return PadPress("Btn_GARAGE_INSPECT"); yield return Frames(8);
            if (SkipPrompt.Up != null && Find("Btn_skip_yes") != null) yield return Click(Find("Btn_skip_yes"));
            Ok(Get<string>("tab") == "inspect", "INSPECT IT: the inspection", Get<string>("tab"));

            DeskShots.Say("-- everything bought, a full rack");
            Garage153Shots.RoomSave(true); Set("garageShowId", ""); Go("main"); yield return Frames(4); Go("garage"); yield return Settle();
            foreach (var (id, page) in new[] { ("impact", "toolbox"), ("lamp", "toolbox"), ("lift", "garagejack") })
            {
                navFrom = Sel(); yield return PadPress("Btn_garage_" + id); yield return Settle();
                Ok(Get<string>("tab") == page, id + " stands there and opens its page", Get<string>("tab"));
                EveryButton(page + ", everything owned");
                yield return Press(GamepadButton.East); yield return Settle();
            }
            int hung = S.wheelRack.Count;
            yield return Click(Find("Btn_garage_rack")); yield return Settle();
            Ok(hung > 0 && Find("Btn_FIT_0") != null && Toolbox.RaiseOf(S, S.ActiveCar) == Toolbox.Raise.Ground, "the rack: the sets hang there", hung);
            if (Find("Btn_FIT_0") != null) { yield return PadPress("Btn_FIT_0"); Ok(S.ActiveCar != null && !S.ActiveCar.noWheels && Get<string>("tab") == "wheels", "a set goes on a car on its wheels, with the small jack it carries", S.wheelRack.Count + " on the rack"); }
            yield return Press(GamepadButton.East); yield return Settle();
            foreach (var (id, page, fx) in new[] { ("impact", "toolbox", 0.5f), ("lamp", "toolbox", 0.5f) })
            {
                yield return Click(Find("Btn_garage_" + id), fx); yield return Settle(); Ok(Get<string>("tab") == page, id + ", clicked: its page", Get<string>("tab"));
                yield return Press(GamepadButton.East); yield return Settle();
            }
            yield return Click(Find("Btn_garage_lift"), 0.05f, 0.8f); yield return Settle(); yield return PadPress("Btn_RAISE");   // (on its left post: the car stands before its middle)
            Ok(Toolbox.RaiseOf(S, S.ActiveCar) == Toolbox.Raise.Lift, "the lift: the car goes up", Toolbox.RaiseOf(S, S.ActiveCar));
            yield return Press(GamepadButton.East); yield return Settle();
            yield return Click(Find("Btn_garage_parts")); yield return Settle();
            Ok(Find("NoSpares") == null, "the pile: the parts he keeps"); EveryButton("the stored parts");

            DeskShots.Say("-- no car");
            Garage153Shots.RoomSave(true, 0); Set("garageShowId", ""); Go("main"); yield return Frames(4); Go("garage"); yield return Settle();
            Ok(Find("Btn_garage_car") == null && Find("Btn_garage_box") != null, "no car: the room and its things all the same", Sel());
            EveryButton("the room without a car");
            foreach (var (id, page) in InRoom) { yield return Click(Find("Btn_garage_" + id)); yield return Settle(); Ok(Get<string>("tab") == page, id + " without a car", Get<string>("tab")); yield return Press(GamepadButton.East); yield return Settle(); }

            DeskShots.Say("-- the LAB row");
            Garage153Shots.RoomSave(true); Go("parts"); yield return Settle();
            GarageRoom.On = false; yield return Frames(8);
            tabs = Get<string[]>("tabIds");
            Ok(Get<string>("tab") == "garage" && Find("GarageRoom") == null && System.Array.IndexOf(tabs, "inventory") >= 0, "OFF: the older page and the INVENTORY tab", string.Join(",", tabs));
            GarageRoom.On = true; yield return Frames(8); yield return Settle();
            Ok(Find("GarageRoom") != null, "ON: the room again");
            JsonUtility.FromJsonOverwrite(clean, S);
        }
    }
}

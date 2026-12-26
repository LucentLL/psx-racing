using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>RACE FOOTAGE played (footage144-1225): the folder, the choice, the discs and the counter with a pad, a finger
    /// and the keys, on recordings of the tool's own. PSX_DESKSHOTS_PLAY=1 PSX_DESKSHOTS_PLAYONLY=footage</summary>
    public partial class DeskPlayRunner
    {
        Keyboard keys;

        IEnumerator Type(Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(5);
        }

        IEnumerator TapOn(string name)
        {
            var go = Find(name);
            Ok(go != null, "there is " + name + " to tap");
            if (go != null) yield return Tap(At(go));
        }

        IEnumerator Footage()
        {
            DeskShots.Say("-- race footage, a pad");
            FootageShots.Use(S);
            int discs = S.discs.Count, uses = S.footage.Count, money = S.money;
            Go("computer");
            yield return Frames(6);
            navFrom = Sel();
            yield return PadPress("Btn_icon_footage");
            Ok(Up() == "footage", "the folder opens from the desktop", Up());
            EveryButton("the folder");
            yield return PadPress("Btn_foot_older");
            Ok(Find("Btn_foot_more5") != null, "the second page of it");
            yield return PadPress("Btn_foot_newer");
            yield return PadPress("Btn_foot_good");
            yield return PadPress("Btn_foot_way");
            Ok(Find("Btn_foot_burn") != null && Find("Btn_foot_send") != null, "both ways side by side");
            Ok(Sel() == "Btn_foot_back", "the cursor stands on the way out: a second A chooses nothing", Sel());
            EveryButton("the choice");
            yield return Press(GamepadButton.East);
            Ok(Up() == "footage" && Find("Btn_foot_way") != null && S.discs.Count == discs && S.footage.Count == uses, "B: back in the folder, nothing chosen", Up() + ", on " + Sel());
            yield return PadPress("Btn_foot_way");
            yield return PadPress("Btn_foot_burn");
            Ok(S.discs.Count == discs + 1 && S.footage.Count == uses + 1 && S.money == money, "A on BURN TO CD: a disc on the desk, no money yet");
            Ok(Find("Btn_foot_way") == null && Find("Btn_foot_watch") != null, "the file is there to watch, its other way closed", Sel());

            DeskShots.Say("-- race footage, a finger");
            yield return TapOn("Btn_foot_legal");
            Ok(Get<string>("tapeSel") == "legal", "a tap on a file picks it", Get<string>("tapeSel"));
            yield return TapOn("Btn_foot_way");
            yield return TapOn("Btn_foot_back");
            Ok(Find("Btn_foot_way") != null && S.footage.Count == uses + 1, "a tap on BACK: nothing chosen");
            yield return TapOn("Btn_foot_way");
            float rep = S.racingRep = 20f;   // (the preview's career has all of it)
            yield return TapOn("Btn_foot_send");
            Ok(S.racingRep > rep && S.money == money && S.footage.Count == uses + 2, "a tap on SEND IT: racing rep, no money", rep.ToString("0.0") + " -> " + S.racingRep.ToString("0.0"));
            Ok(Up().EndsWith("site:" + RaceFootage.LegalMagId), "the magazine's page is up", Up());
            EveryButton("the magazine's page");

            DeskShots.Say("-- race footage, the keys");
            keys = InputSystem.AddDevice<Keyboard>();
            yield return Frames(3);
            Call("PcOpenOwn", "footage");
            yield return Frames(6);
            string at = Sel();
            yield return Type(Key.DownArrow);
            Ok(Sel() != at, "an arrow moves the cursor", at + " -> " + Sel());
            string row = Sel();
            yield return Type(Key.Enter);
            Ok(row.StartsWith("Btn_foot_") && "Btn_foot_" + Get<string>("tapeSel") == row, "ENTER picks the file", Get<string>("tapeSel"));
            yield return Type(Key.Escape);
            Ok(!Up().Contains("footage"), "ESC closes the folder", Up());
            InputSystem.RemoveDevice(keys);
            yield return Frames(3);

            DeskShots.Say("-- the discs and the counter, a pad");
            Call("PcOpenOwn", "cds");
            yield return Frames(6);
            Ok(Up().EndsWith("cds"), "the discs are a window", Up());
            EveryButton("the discs");
            navFrom = Sel();
            yield return PadPress("Btn_cds_store");
            Ok(Get<string>("tab") == "videostore", "at the video store", Get<string>("tab"));
            int price = S.discs.Count > 0 ? S.discs[0].price : 0, had = S.discs.Count;
            navFrom = Sel();
            yield return PadPress("Btn_disc_0");
            Ok(S.discs.Count == had - 1 && S.money > money, "one disc sold", "$" + (S.money - money) + ", the first was $" + price);
            yield return Press(GamepadButton.East);
            Ok(Get<string>("tab") != "videostore", "B leaves the store", Get<string>("tab"));

            DeskShots.Say("-- race footage on the modelled monitor, a finger and the mouse through the glass");
            Call("PcShutDown");
            yield return Frames(4);
            Go("computer");
            yield return Frames(4);
            PcModel.On = true;
            for (int i = 0; i < 240 && !Get<bool>("deviceUp"); i++) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            var stage = Get<Devices.DeviceStage>("deviceStage");
            Ok(Get<bool>("deviceUp") && stage != null, "the computer is on the modelled PC");
            if (stage != null)
            {
                for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
                discs = S.discs.Count; uses = S.footage.Count;
                yield return Tap(OnGlass(null, "Btn_icon_footage", 0.5f));
                Ok(Up() == "footage", "a tap on the desktop's folder opens it", Up());
                yield return Tap(OnGlass("footage", "Btn_foot_clean", 0.5f));
                Ok(Get<string>("tapeSel") == "clean", "a tap on a file picks it", Get<string>("tapeSel"));
                yield return Tap(OnGlass("footage", "Btn_foot_way", 0.5f));
                Ok(Find("Btn_foot_burn") != null && Find("Btn_foot_send") != null, "a tap opens the choice");
                Picture(stage, "play_foot_choice");
                yield return Tap(OnGlass("footage", "Btn_foot_back", 0.5f));
                Ok(Find("Btn_foot_way") != null && S.footage.Count == uses, "a tap on BACK: nothing chosen");
                Vector2 p = OnGlass("footage", "Btn_foot_way", 0.5f);
                yield return PointerDrag(false, p, p);
                yield return Frames(4);
                Ok(Find("Btn_foot_burn") != null, "a click opens the choice");
                p = OnGlass("footage", "Btn_foot_burn", 0.5f);
                yield return PointerDrag(false, p, p);
                yield return Frames(4);
                Ok(S.discs.Count == discs + 1 && S.footage.Count == uses + 1 && Find("Btn_foot_way") == null, "a click on BURN TO CD: a disc, the other way closed", S.discs.Count - discs);
                Picture(stage, "play_foot_burned");
                yield return Press(GamepadButton.East);
                Ok(Up() == "", "B closes the folder", Up());
            }
            FootageShots.Done();
        }
    }
}

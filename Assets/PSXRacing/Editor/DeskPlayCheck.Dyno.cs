using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>THE DYNO'S FOLDER played (dyno-1226): with a pad, a finger, the keys and the mouse: pick, print, burn, read a disc,
    /// throw one away, delete, and the printed page. PSX_DYNO=1 PSX_DESKSHOTS_PLAY=1 PSX_DESKSHOTS_PLAYONLY=dyno</summary>
    public partial class DeskPlayRunner
    {
        string Picked() => string.Join(" ", Get<List<string>>("dynoPick").ConvertAll(id => (S.dynoRuns.FindIndex(r => r.id == id) + 1).ToString()).ToArray());
        string Run(int i) => "Btn_dyno_" + S.dynoRuns[i].id;

        IEnumerator DynoFolder()
        {
            DeskShots.Say("-- the dyno's folder, a pad");
            DynoShots.Many(S);
            int runs = S.dynoRuns.Count, prints = S.prints.Count, films = S.discs.Count, money = S.money;
            string first = S.dynoRuns[0].carId, last = S.dynoRuns[runs - 1].carId;
            Go("computer");
            yield return Frames(6);
            navFrom = Sel();
            yield return PadPress("Btn_icon_dyno");
            Ok(Up() == "dyno" && Get<string>("dynoCar") == last && Picked() == (runs - 1) + " " + runs, "the folder opens from the desktop, the last two runs over each other", Up() + ", runs " + Picked());
            EveryButton("the folder");
            yield return PadPress(Run(runs - 3));
            Ok(Picked() == runs + " " + (runs - 2), "a third one takes the place of the one picked first", Picked());
            yield return PadPress(Run(runs - 3));
            Ok(Picked() == runs.ToString(), "pressed again it is put back", Picked());
            yield return PadPress("Btn_foot_older");
            Ok(Get<int>("dynoPage") == 1, "the older runs");
            yield return PadPress("Btn_foot_newer");
            yield return PadPress("Btn_dyno_car");
            Ok(Get<string>("dynoCar") == first && Picked() == "2 3", "the next car, its last two runs", Picked());
            yield return PadPress(Run(0));
            Ok(Picked() == "3 1", "its first run against its last", Picked());
            yield return PadPress("Btn_dyno_print");
            Ok(S.prints.Count == Mathf.Min(prints + 1, 12) && S.prints[S.prints.Count - 1].kind == "dyno" && Up().Contains("sheet:"), "A on PRINT: a sheet with the printed pages, open in its window", Up());
            var on = Dyno.OnPaper(S.prints[S.prints.Count - 1]);
            Ok(on.Count == 2 && on[0].id == S.dynoRuns[0].id && on[1].id == S.dynoRuns[2].id, "both runs on it, the older one first");
            EveryButton("the sheet");
            yield return Press(GamepadButton.East);
            Ok(Up() == "dyno", "B: back in the folder", Up());
            yield return PadPress("Btn_dyno_burn");
            Ok(S.dynoDiscs.Count == 1 && S.dynoDiscs[0].runs.Count == 2 && S.discs.Count == films && S.money == money, "A on BURN TO CD: a dyno disc, none for the video store", S.dynoDiscs.Count);

            DeskShots.Say("-- the dyno's folder, a finger");
            yield return TapOn("Btn_dyno_delete");
            Ok(S.dynoRuns.Count == runs, "a tap on DELETE asks first");
            yield return TapOn(Run(1));
            yield return TapOn("Btn_dyno_delete");
            Ok(S.dynoRuns.Count == runs, "another run picked: it asks again");
            string gone = S.dynoRuns[1].id;
            yield return TapOn("Btn_dyno_delete");
            Ok(S.dynoRuns.Count == runs - 2 && !S.dynoRuns.Exists(r => r.id == gone), "the second tap deletes the two picked", S.dynoRuns.Count);

            DeskShots.Say("-- the dyno's disc, the keys");
            yield return TapOn("Btn_dyno_cds");
            Ok(Up().EndsWith("cds"), "a tap on CDS: the CDs' window", Up());
            string disc = "Btn_dynocd_" + S.dynoDiscs[0].id;
            Ok(Find(disc) != null, "it lies with the CDs");
            EveryButton("the CDs");
            keys = InputSystem.AddDevice<Keyboard>();
            yield return Frames(3);
            for (int i = 0; i < 12 && Sel() != disc; i++) yield return Type(Key.DownArrow);
            Ok(Sel() == disc, "the arrows reach it", Sel());
            yield return Type(Key.Enter);
            Ok(Up().EndsWith("dyno") && Get<string>("dynoDisc") == S.dynoDiscs[0].id && Get<List<string>>("dynoPick").Count == 2, "ENTER reads it: the runs deleted from the computer are on it", Up());
            EveryButton("the disc's runs");
            yield return Type(Key.Escape);
            Ok(Get<string>("dynoDisc") == "" && Up().EndsWith("dyno"), "ESC ejects it", Up());
            InputSystem.RemoveDevice(keys);
            yield return Frames(3);
            Call("DynoOpenDisc", S.dynoDiscs[0]);
            yield return Frames(6);
            yield return TapOn("Btn_dyno_throw");
            Ok(S.dynoDiscs.Count == 1, "a tap on THROW AWAY asks first");
            yield return TapOn("Btn_dyno_throw");
            Ok(S.dynoDiscs.Count == 0 && Get<string>("dynoDisc") == "", "the second one throws it away");
            string save = JsonUtility.ToJson(S);
            Ok(JsonUtility.ToJson(JsonUtility.FromJson<LifeState>(save)) == save, "the career saves and loads the same");

            DeskShots.Say("-- the printed page in the house, a pad");
            Call("PcShutDown");
            yield return Frames(4);
            Set("printOpen", -1);
            Go("prints");
            yield return Frames(6);
            navFrom = Sel();
            yield return PadPress("Btn_print_" + (S.prints.Count - 1));
            Ok(Get<string>("tab") == "print" && Find("DynoChart") != null, "the sheet with its chart");
            yield return Press(GamepadButton.East);
            Ok(Get<string>("tab") != "print", "B leaves the sheet, as it does every printed page", Get<string>("tab"));

            DeskShots.Say("-- the dyno's folder on the modelled monitor, a finger and the mouse through the glass");
            Go("computer");
            yield return Frames(4);
            PcModel.On = true;
            for (int i = 0; i < 240 && !Get<bool>("deviceUp"); i++) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            var stage = Get<Devices.DeviceStage>("deviceStage");
            Ok(Get<bool>("deviceUp") && stage != null, "the computer is on the modelled PC");
            if (stage == null) yield break;
            for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
            runs = S.dynoRuns.Count;
            foreach (bool finger in new[] { true, false })
            {
                string by = finger ? "a tap" : "a click";
                int discs = S.dynoDiscs.Count;
                yield return Point(finger, OnRim(null, "Btn_icon_dyno"));
                Ok(Up() == "dyno", by + " on Dyno Runs opens the folder", Up());
                yield return Point(finger, OnRim("dyno", Run(runs - 4)));
                Ok(Picked().EndsWith(" " + (runs - 3)), by + " picks a run", Picked());
                Picture(stage, finger ? "play_dyno_finger" : "play_dyno_mouse");
                yield return Point(finger, OnRim("dyno", "Btn_dyno_burn"));
                Ok(S.dynoDiscs.Count == discs + 1, by + " on BURN TO CD");
                yield return Point(finger, OnRim("dyno", "Btn_dyno_cds"));
                Ok(Up() == "dyno cds", by + " on CDS", Up());
                yield return Press(GamepadButton.East);
                yield return Point(finger, OnRim("dyno", "Btn_dyno_print"));
                Ok(Up().Contains("sheet:"), by + " on PRINT: the sheet", Up());
                yield return Press(GamepadButton.East);
                yield return Press(GamepadButton.East);
                Ok(Up() == "", "B closes the sheet, B closes the folder", Up());
            }
            // the pile on the desk: the dyno's discs open it, films or none
            S.discs.Clear();
            Call("DeskFresh");
            yield return Press(GamepadButton.East);
            yield return null; for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
            yield return Frames(4);
            Picture(stage, "play_dyno_pile");
            yield return Point(true, At(Find("Btn_desk_cds")));
            yield return null; for (int i = 0; i < 400 && stage.Moving; i++) yield return null;
            yield return Frames(4);
            Ok(!stage.Leaned && Up() == "cds", "a tap on the pile of discs on the desk: the CDs' window", Up());
            films = 0;
            Ok(S.dynoRuns.Count == runs && S.discs.Count == films && S.money == money, "no run lost, nothing sold");
        }
    }
}

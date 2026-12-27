using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>THE DYNO SHOP played from the first call to the printout (dyno-1226): the empty folder's button, the call, the
    /// booking on the calendar, there, pulls by keys, finger, pad and the operator, the game put down and loaded between two
    /// pulls, the counter, the sheet, the file. PSX_DYNO=1 PSX_DESKSHOTS_PLAY=1 PSX_DESKSHOTS_PLAYONLY=dynoshop</summary>
    public partial class DeskPlayRunner
    {
        IEnumerator Until(Func<bool> yes, float seconds) { float t = Time.realtimeSinceStartup; while (!yes() && Time.realtimeSinceStartup - t < seconds) yield return null; yield return Frames(4); }
        static string AnswerFor(string words)
        {
            foreach (var b in FindObjectsByType<Button>())
                if (b.isActiveAndEnabled && b.name.StartsWith("Btn_talk_") && b.GetComponentsInChildren<Text>().Any(t => t.text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0)) return b.name;
            return "";
        }
        int Pulled => DynoShop.Of(S).pulls.Count;
        string Said => Get<string>("dynoSaid");
        int Phase => Get<int>("dynoPhase");
        string Shows() => "pull " + Pulled + ", phase " + Phase + ", \"" + Said + "\"";

        IEnumerator Voice(string how)
        {
            // while it pulls: the car's own voice is on, the wheels turn, the held button is the same one
            yield return Until(() => Phase == 2, 4f);
            var hold = Find("Btn_dyno_hold");
            float worst = 0f, t0 = Time.realtimeSinceStartup; int frames = 0;
            while (Phase == 2 && Time.realtimeSinceStartup - t0 < 5f) { worst = Mathf.Max(worst, Time.unscaledDeltaTime); frames++; yield return null; }
            var car = Get<DynoCar>("dynoCar3");
            if (car == null) { Ok(false, how + ": an engine is on the rollers"); yield break; }
            var viewer = Get<CarViewer>("viewer");
            var loud = car.GetComponentsInChildren<AudioSource>().Where(a => a.isPlaying && a.volume > 0.02f).ToList();
            Ok(Phase == 2 && car.car.currentRPM > 2500f && car.car.throttleInput > 0.9f, how + ": it pulls", Mathf.RoundToInt(car.car.currentRPM) + " rpm after 5 s, " + (frames / 5f).ToString("0") + " pictures a second here");
            Ok(loud.Count > 0 && loud.All(a => a.outputAudioMixerGroup != null), "its own engine is heard, through the mixer", string.Join(", ", loud.Select(a => (a.clip != null ? a.clip.name : "stream") + " " + a.volume.ToString("0.00")).ToArray()));
            Ok(viewer.Rolling && viewer.RollSpeed > 5f && viewer.RollPush > 0f, "the driven wheels turn on the rollers, the body leans", (viewer.RollSpeed * 2.237f).ToString("0") + " mph");
            Ok(hold != null && hold == Find("Btn_dyno_hold"), "the button held is still the same button");
        }

        IEnumerator DynoShopPlay()
        {
            DontDestroyOnLoad(gameObject);   // (the scene is loaded anew in the middle)
            if (DeskShots.Blind) foreach (LogType t in Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(t, StackTraceLogType.None);   // (no card: every picture of the stage is an error with its whole way there)
            DeskShots.Say("-- the dyno shop: the empty folder, the mouse");
            S.dynoRuns.Clear(); S.dynoDiscs.Clear(); S.dynoSheets = 0; S.money = 900;
            DynoShop.Forget(S);
            S.slotIndex = 1;   // (the morning: they are open)
            var car = S.cars.Find(c => DynoShop.No(S, c) == null);
            Ok(car != null, "a car that can go", car != null ? car.displayName : "none");
            if (car == null) yield break;
            S.activeCar = car.id;
            Go("computer"); yield return Frames(6);
            yield return Click(Find("Btn_icon_dyno"));
            Ok(Find("Btn_dyno_callthem") != null && TextUp(t => t.Contains(Dyno.ShopName) && t.Contains("555-")), "the empty folder names the shop, its number and a button");
            yield return Click(Find("Btn_dyno_callthem"));
            yield return Until(() => AnswerFor("at the wheels") != "", 20f);
            Ok(AnswerFor("at the wheels") != "", "they pick up", AnswerFor("at the wheels"));

            DeskShots.Say("-- the call, a pad");
            navFrom = Sel();
            yield return PadPress(AnswerFor("what does it cost"));
            yield return Until(() => TextUp(t => t.Contains("$75, cash")), 8f);
            Ok(TextUp(t => t.Contains("$75, cash")), "what it is and what it costs");
            yield return Until(() => AnswerFor("at the wheels") != "", 8f);
            navFrom = Sel();
            yield return PadPress(AnswerFor("at the wheels"));
            yield return Until(() => AnswerFor("READY TO GO") != "" || AnswerFor("ONE BLOCK") != "", 8f);
            if (AnswerFor("READY TO GO") != "") { navFrom = Sel(); yield return PadPress(AnswerFor("READY TO GO")); }
            yield return Until(() => AnswerFor("ONE BLOCK") != "", 8f);
            string now = AnswerFor("right now"), later = FindObjectsByType<Button>().Where(b => b.isActiveAndEnabled && b.name.StartsWith("Btn_talk_") && b.name != now && b.GetComponentsInChildren<Text>().Any(t => t.text.Contains("ONE BLOCK"))).Select(b => b.name).OrderBy(n => n).FirstOrDefault() ?? "";
            Ok(later != "", "it offers times", "now: " + (now != "" ? now : "not offered") + ", later: " + later);
            navFrom = Sel();
            yield return PadPress(later);
            Ok(DynoShop.Booked(S) && S.money == 900, "booked, nothing paid", PhoneTalk.WhenSay(S, Duty.Ord(DynoShop.Of(S).day, DynoShop.Of(S).slot)));
            car = DynoShop.CarOf(S);
            yield return Until(() => AnswerFor("Thanks") != "", 8f);
            navFrom = Sel();
            yield return PadPress(AnswerFor("Thanks"));
            yield return Until(() => !Get<string>("tab").StartsWith("phone") && AnswerFor("") == "", 6f);

            DeskShots.Say("-- the day comes, a finger");
            S.day = DynoShop.Of(S).day; S.slotIndex = DynoShop.Of(S).slot;
            Call("PcShutDown"); yield return Frames(4);
            Call("LookAt", S.day, S.slotIndex);
            Go("main"); yield return Frames(8);
            var due = FindObjectsByType<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.GetComponentsInChildren<Text>().Any(t => t.text == "YOU ARE DUE AT THE DYNO"));
            Ok(due != null, "the house's first button says so");
            if (due != null) yield return Tap(At(due.gameObject));
            Ok(Get<string>("tab") == "dyno" && Find("Btn_dyno_go") != null, "a tap on it opens the appointment", Get<string>("tab"));
            EveryButton("the appointment");
            yield return TapOn("Btn_dyno_go");
            yield return Frames(10);
            Ok(DynoShop.There(S) && Find("Btn_dyno_hold") != null && Find("DynoChart") != null, "DRIVE IT THERE: the car is on the rollers", Shows());
            if (!DynoShop.There(S)) yield break;
            Ok(Sel() == "Btn_dyno_hold", "the cursor stands on HOLD THE THROTTLE", Sel());
            EveryButton("the run screen");
            float coolant = car.coolant;

            DeskShots.Say("-- the first pull, the keys: W held");
            keys = InputSystem.AddDevice<Keyboard>();
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
            yield return Voice("W");
            yield return Until(() => Pulled == 1, 12f);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(6);
            Ok(Pulled == 1, "one pull made", Shows());
            if (Pulled == 0) yield break;
            var first = DynoShop.Of(S).pulls[0];
            var plain = Dyno.Measure(S, car);
            Ok(Mathf.Abs(first.hp10 - plain.hp10) <= 1 && Mathf.Abs(first.tq10 - plain.tq10) <= 1, "the numbers are the engine's own", first.hp10 * 0.1f + " hp and " + first.tq10 * 0.1f + " lb-ft, measured at once " + plain.hp10 * 0.1f + " and " + plain.tq10 * 0.1f);
            yield return Until(() => Phase == 0, 6f);
            yield return Type(Key.Escape);
            Ok(DynoShop.There(S) && Get<string>("tab") == "dyno", "ESC does not get past the counter");

            DeskShots.Say("-- the game is put down and loaded");
            string was = JsonUtility.ToJson(DynoShop.Of(S));
            typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null);
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            yield return Frames(10);
            yield return Until(() => (screen = FindFirstObjectByType<LifeHomeScreen>()) != null && Find("Btn_dyno_hold") != null, 20f);
            Ok(screen != null && Get<string>("tab") == "dyno" && Find("Btn_dyno_hold") != null, "loaded: the car is still on the rollers", Get<string>("tab"));
            Ok(Pulled == 1 && JsonUtility.ToJson(DynoShop.Of(S)) == was, "its pull is still there", Shows());
            car = DynoShop.CarOf(S);

            DeskShots.Say("-- a finger: let go in the middle, then the whole pull");
            var at = At(Find("Btn_dyno_hold"));
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 11, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at });
            yield return new WaitForSecondsRealtime(3f);
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 11, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at });
            yield return Frames(8);
            Ok(Pulled == 1 && Said.StartsWith("You lifted"), "let go: it does not count", Shows());
            yield return Until(() => Phase == 0, 6f);
            at = At(Find("Btn_dyno_hold"));
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 12, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at });
            yield return Voice("a finger on the button");
            yield return Until(() => Pulled == 2, 12f);
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 12, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at });
            yield return Frames(6);
            Ok(Pulled == 2 && Said.StartsWith("Same as the last one"), "the second pull lies on the first", Shows());
            yield return Until(() => Phase == 0, 6f);

            DeskShots.Say("-- a pad: RT, A on the button, the operator, skip");
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
            yield return new WaitForSecondsRealtime(1.6f);
            Ok(Phase == 2, "RT held: it pulls", Shows());
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(6);
            Ok(Phase == 3 && Pulled == 2, "RT let go: it does not count", Shows());
            yield return Until(() => Phase == 0, 6f);
            navFrom = Sel();
            int steps = -1;
            yield return PadTo("Btn_dyno_hold", v => steps = v);
            InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.South));
            yield return new WaitForSecondsRealtime(1.6f);
            Ok(Phase == 2, "A held on the button: it pulls", Shows());
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(6);
            yield return Until(() => Phase == 0, 6f);
            yield return Press(GamepadButton.North);
            yield return new WaitForSecondsRealtime(1.6f);
            Ok(Phase == 2, "Y: the operator does it, nothing held", Shows());
            navFrom = Sel();
            yield return PadPress("Btn_dyno_third");
            Ok(Pulled == 3, "SKIP TO THE END: the third pull is written down", Shows());
            Ok(!Find("Btn_dyno_hold").GetComponent<Button>().interactable && !Find("Btn_dyno_auto").GetComponent<Button>().interactable && Sel() == "Btn_dyno_third", "three made: only the counter is left", Sel());

            DeskShots.Say("-- the counter, the mouse");
            int sheets = S.prints.Count, slot = S.slotIndex, day = S.day, log = S.calendarLog.Count;
            yield return Click(Find("Btn_dyno_third"));
            yield return Frames(6);
            Ok(S.money == 900 - DynoShop.Price && !DynoShop.There(S) && (S.slotIndex != slot || S.day != day), "$75 paid, the block is gone", "$" + S.money);
            Ok(S.prints.Count == sheets + 1 && S.prints[S.prints.Count - 1].kind == "dyno" && Get<string>("tab") == "print" && Find("DynoChart") != null, "the sheet is in his hand", Get<string>("tab"));
            Ok(S.dynoRuns.Count == 1 && S.dynoRuns[0].hp10 == first.hp10, "one file: the three pulls were the same", S.dynoRuns.Count);
            Ok(S.calendarLog.Count > log && S.calendarLog[S.calendarLog.Count - 1].Contains("on the dyno"), "the diary has it", S.calendarLog.Count > 0 ? S.calendarLog[S.calendarLog.Count - 1] : "");
            Ok(FindFirstObjectByType<DynoCar>() == null && !Get<CarViewer>("viewer").Rolling, "the engine is off, the car is off the rollers");
            Ok(Mathf.Abs(car.coolant - coolant) < 0.5f, "a sound car lost nothing", coolant.ToString("0.0") + " to " + car.coolant.ToString("0.0") + " percent coolant");
            Go("computer"); yield return Frames(6);
            yield return Click(Find("Btn_icon_dyno"));
            Ok(Find("Btn_dyno_" + S.dynoRuns[0].id) != null && Find("DynoChart") != null, "the run is in the folder on the computer");

            DeskShots.Say("-- a second visit, straight from the phone, and away again without a pull");
            S.day++; S.slotIndex = 1;
            Call("PcCall", Places.ById(Dyno.PlaceId));
            yield return Until(() => AnswerFor("at the wheels") != "", 20f);
            navFrom = Sel();
            yield return PadPress(AnswerFor("at the wheels"));
            yield return Until(() => AnswerFor("READY TO GO") != "" || AnswerFor("ONE BLOCK") != "", 8f);
            if (AnswerFor("READY TO GO") != "") { navFrom = Sel(); yield return PadPress(AnswerFor("READY TO GO")); }
            yield return Until(() => AnswerFor("right now") != "", 8f);
            navFrom = Sel();
            yield return PadPress(AnswerFor("right now"));
            yield return Until(() => Find("Btn_dyno_hold") != null, 8f);
            Ok(DynoShop.There(S) && Find("Btn_dyno_hold") != null && !Get<bool>("overDrawing") && AnswerFor("") == "", "I can bring it right now: the call is over, the car is on the rollers", Shows());
            yield return Type(Key.Escape);
            Ok(DynoShop.There(S), "ESC asks first");
            yield return Type(Key.Escape);
            Ok(!DynoShop.There(S) && S.money == 900 - DynoShop.Price && Get<string>("tab") == "main" && FindFirstObjectByType<DynoCar>() == null, "ESC again: home, nothing paid", Get<string>("tab") + ", $" + S.money);
            InputSystem.RemoveDevice(keys);
            string save = JsonUtility.ToJson(S);
            Ok(JsonUtility.ToJson(JsonUtility.FromJson<LifeState>(save)) == save, "the career saves and loads the same");
        }
    }
}

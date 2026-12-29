using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>THE QUESTION BEFORE SOMETHING BOOKED IS SKIPPED, pressed (life148-1228): the owner's own Saturday morning with a pad, a mouse,
    /// a finger and the keys; the bed in the garage, where the world has to stand still; the pause menu's way home.
    /// PSX_DESKSHOTS_PLAY=1 PSX_DESKSHOTS_PLAYONLY=skip, started by LifePc148.PlaySkip.</summary>
    public partial class DeskPlayRunner
    {
        /// <summary>SAT MORNING, the ROOKIE CUP's first race on, no job in the way.</summary>
        static EventEntry Saturday()
        {
            S.playerJob = ""; S.clubs.Clear(); S.evEntries.Clear(); S.bookings.Clear(); S.dutyLog.Clear(); S.day = Mathf.Max(3, S.day);
            var ev = Events.ById("rookie");
            var spec = CarCatalog.All.First(c => c != null && !c.IsRaceCar && !c.IsRallyCar && Events.RuleRefusal(ev, c, CarSpec.ToHp(c.hp)) == null && CarShell.DefFor(c) != null);
            if (!S.cars.Any(c => c.specId == spec.id)) { var own = CarMarket.MakeOwnedCar(S, spec, 92, 3000f, spec.price); own.fuel = 95f; if (!S.cars.Contains(own)) S.cars.Add(own); S.activeCar = own.id; }
            S.money = Mathf.Max(S.money, 5000);
            Ok(Events.SignUp(S, ev, out string said, 0, true), "(signed up for the ROOKIE CUP)", said);
            var e = S.evEntries[S.evEntries.Count - 1];
            S.day = Events.RaceDay(ev, e.edition, 0); S.slotIndex = LifeRules.MorningSlot;
            SkipAsk.ForgetYes(); Duty.lastNotice = null;
            LifeSimManager.Save();
            return e;
        }
        static string Clock => LifeRules.DateLabel(S.day) + " " + LifeRules.SlotNames[S.slotIndex];
        static bool Asks => SkipPrompt.Up != null && Find("SkipBox") != null;

        IEnumerator Skip()
        {
            DontDestroyOnLoad(gameObject);
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();
            DeskShots.Say("-- SLEEP on a race morning, a pad");
            var e = Saturday(); string at = Clock;
            Call("LookAt", S.day, S.slotIndex); Go("main"); yield return Frames(8);
            Ok(TextUp(t => t.Contains("EVENT NOW: ROOKIE - RACE 1 OF 2")) && !TextUp(t => t.Contains("NOTHING BOOKED")), "the DRIVE button names the race, not NOTHING BOOKED");
            Ok(TextUp(t => t.StartsWith("SLEEPING NOW MISSES ") && (t.Contains("ROOKIE") || t.Contains("YOUR RACE"))), "and so does the line under SLEEP", FindObjectsByType<UnityEngine.UI.Text>().Where(t => t.isActiveAndEnabled && t.text.Contains("MISSES")).Select(t => t.text).FirstOrDefault());
            navFrom = Sel();
            yield return PadPress("Btn_SLEEP");
            Ok(Asks && TextUp(t => t == "SLEEP THROUGH ROOKIE - RACE 1 OF 2?"), "asked, in his words");
            Ok(Sel() == "Btn_skip_no", "the cursor stands on the safe answer", Sel());
            Ok(Clock == at, "nothing has happened yet", Clock);
            EveryButton("the question");
            yield return Press(GamepadButton.South);
            Ok(!Asks && Clock == at, "A: STAY UP, the clock where it was", Clock);
            Ok(Sel() == "Btn_SLEEP", "the cursor is back on SLEEP", Sel());
            yield return Press(GamepadButton.South);
            Ok(Asks, "asked again");
            yield return Press(GamepadButton.East);
            Ok(!Asks && Clock == at && Get<string>("tab") == "main", "B: the same as no, and still on the page", Clock);
            foreach (var by in new[] { GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft })
            {
                if (!Asks) yield return Press(GamepadButton.South);
                yield return Press(by);
                Ok(Sel() == "Btn_skip_no", by + ": the cursor cannot leave the window", Sel());
            }

            DeskShots.Say("-- a mouse, a finger, the keys");
            yield return Click(Find("Btn_skip_no")); yield return Frames(3);
            Ok(!Asks && Clock == at, "a click on STAY UP", Clock);
            yield return Click(Find("Btn_SLEEP")); yield return Frames(3);
            Ok(Asks, "a click on SLEEP: asked");
            var under = Find("Btn_EAT") ?? Find("Btn_BILLS");
            if (under != null)
            {
                var top = Hit(At(under), out var ev);
                var gets = top != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(top) : null;
                if (gets != null) ExecuteEvents.Execute(gets, ev, ExecuteEvents.pointerClickHandler);
                yield return Frames(3);
                Ok((gets == null || gets != under) && Asks && Get<string>("tab") == "main", "a click where a button of the page behind it lies does nothing", (top != null ? top.name : "nothing") + ", " + Get<string>("tab"));
            }
            yield return Type(Key.Escape);
            Ok(!Asks && Clock == at && Get<string>("tab") == "main", "ESC: no, and it closes nothing else", Clock + ", " + Get<string>("tab"));
            yield return TapOn("Btn_SLEEP");
            Ok(Asks, "a tap on SLEEP: asked");
            yield return TapOn("Btn_skip_yes");
            yield return Frames(6);
            Ok(!Asks && Clock != at, "a tap on SLEEP ANYWAY: he sleeps", Clock);
            Call("LookAtNow"); Go("main"); yield return Frames(6);
            Ok(!TextUp(t => t.Contains("EVENT NOW: ROOKIE")), "and the race has gone by");
            at = Clock;
            yield return Click(Find("Btn_SLEEP")); yield return Frames(4);
            Ok(!Asks && Clock != at, "nothing booked: SLEEP sleeps, without a word", at + " -> " + Clock);

            DeskShots.Say("-- the pages that cost a block");
            foreach (var (tab, button) in new[] { ("repairs", "Btn_INSPECT") })
            {
                Saturday(); at = Clock; Call("LookAtNow"); Set("garageCarId", S.activeCar); Set("tab", tab); Call("Rebuild"); yield return Frames(6);
                var b = FindObjectsByType<UnityEngine.UI.Button>().FirstOrDefault(x => x.isActiveAndEnabled && x.interactable && x.name.StartsWith(button));
                if (b == null) { DeskShots.Say("        " + tab + ": no " + button + " there now: " + string.Join(" ", FindObjectsByType<UnityEngine.UI.Button>().Where(x => x.isActiveAndEnabled).Select(x => x.name).Take(20))); continue; }
                b.onClick.Invoke(); yield return Frames(3);
                Ok(Asks && Clock == at, b.name + ": asked first", Clock);
                if (Asks) SkipPrompt.Up.Answer(false);
                yield return Frames(3);
                Ok(Clock == at, "and no is no", Clock);
            }

            // ---- on foot: the bed ----
            DeskShots.Say("-- the garage: the bed, on foot");
            Saturday(); at = Clock;
            HomeWalk.Enter();
            GarageWorld room = null;
            yield return Until(() => (room = FindFirstObjectByType<GarageWorld>()) != null && FirstPersonWalk.Current != null && Time.timeSinceLevelLoad > 1.5f, 90f);
            Ok(room != null && FirstPersonWalk.Current != null, "in the garage, on foot", SceneManager.GetActiveScene().name);
            if (room != null && FirstPersonWalk.Current != null)
            {
                yield return Frames(20);
                var walk = FirstPersonWalk.Current;
                void Bed() => typeof(GarageWorld).GetMethod("SleepInBed", Inst).Invoke(room, null);
                Bed(); yield return Frames(4);
                Ok(Asks && Clock == at, "the bed asks as well", Clock);
                Ok(Time.timeScale == 0f && !walk.enabled && AudioListener.pause, "the world stands still behind it", "time " + Time.timeScale + ", walker " + walk.enabled);
                Ok(Sel() == "Btn_skip_no" && Cursor.visible, "the cursor is there, on the safe answer", Sel());
                var stood = walk.transform.position;
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(0f, 1f) });
                yield return Frames(15);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return Frames(4);
                Ok((walk.transform.position - stood).magnitude < 0.01f, "the stick moves nobody");
                yield return Type(Key.Escape);
                yield return Frames(4);
                Ok(!Asks && Clock == at && Time.timeScale == 1f && walk.enabled && !AudioListener.pause, "ESC: he stays up and walks on", Clock + ", time " + Time.timeScale + ", walker " + walk.enabled);
                Ok(!PauseMenu.IsOpen, "and the pause menu did not open on that press");
                Bed(); yield return Frames(4);
                yield return Press(GamepadButton.DpadRight);
                Ok(Sel() == "Btn_skip_yes", "right: SLEEP ANYWAY", Sel());
                yield return Press(GamepadButton.South);
                yield return Frames(4);
                Ok(!Asks && Clock != at && Time.timeScale == 1f && walk.enabled, "A: he sleeps, and stands beside the bed", Clock + ", time " + Time.timeScale);
            }

            // ---- in the car: the pause menu's way home ----
            DeskShots.Say("-- the street: the pause menu's way home");
            Saturday(); at = Clock;
            foreach (string leave in new[] { "no", "yes" })
            {
                if (leave == "no")
                {
                    RaceHandoff.ClearAll();
                    screen = null; SceneManager.LoadScene(0);
                    yield return Until(() => (screen = FindFirstObjectByType<LifeHomeScreen>()) != null, 60f);
                    yield return Frames(10);
                    Call("StartTown");
                    yield return Until(() => SceneManager.GetActiveScene().buildIndex != 0 && RaceManager.Instance != null && RaceManager.Instance.playerCar != null, 120f);
                    yield return new WaitForSecondsRealtime(3f);
                }
                var menu = FindAnyObjectByType<PauseMenu>();
                Ok(menu != null && RaceHandoff.FreeRoam, "in his own street, in the car", SceneManager.GetActiveScene().name);
                if (menu == null) break;
                if (!PauseMenu.IsOpen) typeof(PauseMenu).GetMethod("SetOpen", Inst).Invoke(menu, new object[] { true });
                yield return Frames(6);
                typeof(PauseMenu).GetMethod("LeaveOrTow", Inst).Invoke(menu, null);
                yield return Frames(4);
                Ok(Asks && Clock == at, "the way home asks first", Clock);
                if (!Asks) break;
                Ok(Sel() == "Btn_skip_no", "on the safe answer", Sel());
                if (leave == "no")
                {
                    yield return Press(GamepadButton.East);
                    yield return Frames(3);
                    Ok(!Asks && PauseMenu.IsOpen && Time.timeScale == 0f && SceneManager.GetActiveScene().buildIndex != 0, "B: back in the pause menu, still paused", "open " + PauseMenu.IsOpen + ", time " + Time.timeScale);
                    continue;
                }
                yield return TapOn("Btn_skip_yes");
                yield return Until(() => SceneManager.GetActiveScene().buildIndex == 0 && FindFirstObjectByType<LifeHomeScreen>() != null, 60f);
                yield return Frames(20);
                Ok(SceneManager.GetActiveScene().buildIndex == 0 && Clock != at && Time.timeScale == 1f, "yes: at home, the block is gone", Clock);
            }
            screen = FindFirstObjectByType<LifeHomeScreen>();
        }
    }
}

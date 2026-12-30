using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace PSXRacing
{
    /// <summary>
    /// ARE THE PEDALS ALIVE BEFORE GO, IN THE FINISHED PROGRAM (REVIEW 12-25; the owner: "I'm unable to rev, burnout, or pre-launch car
    /// at starts of races"). <c>-perftour "stage=BlueRidge,DeckRunSeven&amp;field=1&amp;pedals=1"</c> with PSX_RACEFLOW=1 and PSX_LAUNCHREVS=1
    /// (both are off in a hidden run): the keyboard's own W and S are pressed on the grid as he would, gas alone, off, gas with the brake,
    /// gas to GO, and one PEDALS line a race says what the engine and the wheels did. The race then goes on as any tour's.
    /// </summary>
    public partial class PerfTour
    {
#if ENABLE_INPUT_SYSTEM
        float pedalT0 = -1f, pedalIdle, pedalGas, pedalOff, pedalSlip, pedalHeat, pedalCrept; Vector3 pedalAt; bool pedalSaid;
        InputSettings.BackgroundBehavior pedalWas;

        static void PedalKeys(params Key[] keys)
        {
            var kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(kb, new KeyboardState(keys));
        }

        void PedalsBegin()
        {
            pedalT0 = -1f; pedalIdle = pedalGas = pedalSlip = pedalHeat = pedalCrept = 0f; pedalOff = 1e9f; pedalSaid = false;
            pedalWas = InputSystem.settings.backgroundBehavior; InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;   // (12-30: a hidden editor hears no keys without it, and the test called live pedals dead)
#endif
        }

        /// <summary>Every frame from the load to the green.</summary>
        void PedalsStep(string id, RaceManager rm)
        {
            var c = rm != null ? rm.playerCar : null;
            if (c == null || pedalSaid) return;
            if (rm.State == RaceManager.RaceState.Racing)
            {
                pedalSaid = true; PedalKeys(); InputSystem.settings.backgroundBehavior = pedalWas;
                Say("PEDALS " + id + (pedalT0 < 0f ? ": DEAD until GO (no staging; the row " + (LaunchGrid.On ? "ON" : "OFF") + ", enabled " + LaunchGrid.Enabled + ")"
                    : ": alive before GO: idle " + pedalIdle.ToString("0") + ", gas " + pedalGas.ToString("0") + ", let go " + pedalOff.ToString("0") + " rpm, gas and brake: wheels " +
                      pedalSlip.ToString("0.0") + " m/s on the spot, heat " + pedalHeat.ToString("0.00") + ", crept " + (pedalCrept * 100f).ToString("0.0") + " cm, at GO " + c.currentRPM.ToString("0") + " rpm"));
                return;
            }
            if (pedalT0 < 0f) { if (!LaunchGrid.Staging) return; pedalT0 = Time.time; pedalAt = c.transform.position; }
            float t = Time.time - pedalT0; Vector3 d = c.transform.position - pedalAt;
            pedalCrept = Mathf.Max(pedalCrept, Mathf.Abs(Vector3.Dot(d, c.transform.forward)));
            if (t < 0.5f) { PedalKeys(); pedalIdle = c.currentRPM; }
            else if (t < 1.7f) { PedalKeys(Key.W); pedalGas = Mathf.Max(pedalGas, c.currentRPM); }
            else if (t < 2.4f) { PedalKeys(); pedalOff = c.currentRPM; }
            else if (t < 4.6f) { PedalKeys(Key.W, Key.S); pedalSlip = Mathf.Max(pedalSlip, c.GridSlip); pedalHeat = Mathf.Max(pedalHeat, c.TireHeat); }
            else PedalKeys(Key.W);
        }
#else
        void PedalsBegin() { }
        void PedalsStep(string id, RaceManager rm) { }
#endif
    }
}

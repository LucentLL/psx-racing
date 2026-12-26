using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// THE PLAYER'S CAR IS OUT: it cannot drive on (DamageRules.Wrecked, a seized engine), and putting it back on the road
    /// changes nothing about that. In the owner's first race of PC143 (12-25) a dead car was set back on the road three times
    /// in front of the rivals: nothing asked, and the notice said STUCK, PRESS R TO RESET over the one that named the way home.
    ///
    /// While it is out: one notice, above every other, says so and names the control he has; that control (R, pad X or Select,
    /// the wheel's reset) opens the pause menu on its tow row instead (<see cref="Ask"/>); the RESET CAR row is not offered;
    /// and the stuck timer leaves the car alone (StuckRecovery). A car that fell out of the world is still caught. The
    /// arcade's FULL damage ends the race by itself (ArcadeDamage), as before. PSX_CAR_OUT=0: all of it as in PC143.
    /// </summary>
    public static class CarOut
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CAR_OUT") != "0";

        /// <summary>The preview tool: the pause menu as an out car's driver reads it (there is no car in a preview).</summary>
        public static bool Preview;

        public static bool Is(CarController car)
        {
            if (Preview) return true;
            if (!On || car == null) return false;
            return DamageRules.Wrecked(car) || Seized(car);
        }

        static bool Seized(CarController car)
        {
            var t = car != null ? car.GetComponent<EngineTemp>() : null;
            return t != null && t.Seized;
        }

        /// <summary>The race goes on without him (RaceManager.PlayerOut): a DNF. A seized engine is not one until he leaves -
        /// the car may still roll over the line.</summary>
        static bool RaceOver => Preview || (RaceManager.Instance != null && RaceManager.Instance.PlayerOut &&
                                            !RaceHandoff.Delivery && !RaceHandoff.CommuteLeg && !RaceHandoff.FreeRoam && !RaceHandoff.TestDrive);   // (a delivery on the same road is no race)

        /// <summary>What happened, in plain words: the pause menu's title, and the notice's first line.</summary>
        public static string Words(CarController car)
        {
            string what = !Preview && Seized(car) ? "THE ENGINE HAS LET GO" : "THE CAR IS WRECKED";
            return RaceOver ? (RaceHandoff.RecordRun ? "RUN OVER, " : "RACE OVER, ") + what : what;
        }

        /// <summary>The notice on the road: one sentence, and only the control in his hands.</summary>
        public static string Notice(CarController car)
        {
            if (!Is(car)) return null;
            string how = TouchControls.Instance != null && TouchControls.Instance.Visible ? "TAP MENU"
                       : Gamepad.current != null ? "PRESS X / SQUARE" : "PRESS R";
            return Words(car) + ":\n" + how + (CareerDrive.Strict ? " TO CALL A TOW TRUCK" : " TO HAVE IT TOWED HOME");
        }

        /// <summary>The reset control on a car that is out: the choice comes up, the car stays where it is. False: it is not
        /// out, the reset is an ordinary one.</summary>
        public static bool Ask(CarController car)
        {
            if (!On || !Is(car)) return false;
            var pm = Object.FindAnyObjectByType<PauseMenu>();
            if (pm != null && InjuryFx.Active == null) pm.OpenForOut();   // (the driver is out cold: the tow comes by itself)
            return true;
        }
    }
}

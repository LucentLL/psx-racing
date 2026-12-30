using UnityEngine;

namespace PSXRacing
{
    // THE AUTOMATIC'S CONVERTER (12-30). In an automatic the engine is never cut off from the wheels: oil carries it, and at idle in a forward gear the car
    // moves off by itself at a walk. Here a car had only what the pedal gave, so with a tenth of it on a hill of 6 % it rolled BACKWARD, for as long as he held it.
    //   - at a walk, both feet off: about 4 mph on the flat; a hill of 6 % about holds it; downhill the engine still holds it back;
    //   - a light foot pushes more than its share of the torque (a converter doubles it from a stand): a tenth of the pedal climbs 10 %.
    // STANDING IS STANDING, as it was: a car stopped by the brake or the lever, or parked, stays when the feet come up, until he touches the gas. (There is no
    // P in this game, and a held brake is the reverse gear: a car that crept off by itself could not be stopped anywhere.) Reverse, the manual box, the grid,
    // the last metres of the strip, a car nobody drives, and every other driver's car: as they were.
    public partial class CarController
    {
        /// <summary>The LAB row AUTOMATIC CREEPS; PSX_CREEP=0: as before.</summary>
        public static bool ConverterOn = System.Environment.GetEnvironmentVariable("PSX_CREEP") != "0";
        /// <summary>The player sits in it and its engine runs (PlayerCarInput says so each frame; the strip's help takes it back).</summary>
        [System.NonSerialized] public bool Converter;
        bool converterMoves;

        /// <summary>Push at a stand as a share of the car's weight, foot off; what each part of the pedal adds; where the light foot ends; the walk it ends at, m/s.</summary>
        public const float CreepPush = 0.065f, CreepGas = 0.5f, CreepLight = 0.35f, CreepWalk = 2.2f;

        /// <summary>What the converter pushes at the wheels, N; far below nothing when there is none.</summary>
        float ConverterPush(float gas, float brake, float ratio)
        {
            if (gas > 0.02f || Mathf.Abs(forwardSpeed) > 0.6f) converterMoves = true;
            else if (Parked || Body.linearVelocity.magnitude <= ParkHoldSpeed && (brake > 0.05f || handbrakeInput)) converterMoves = false;
            if (!ConverterOn || !Converter || !converterMoves || manualMode || currentGear < 1 || handbrakeInput || Unattended || Grid != GridPhase.Off) return float.MinValue;
            float light = Mathf.Min(gas, CreepLight), v = Mathf.Max(0f, forwardSpeed);
            float slip = 1f - v / (CreepWalk + 10f * light); if (brake >= 0.1f || slip < -1f) return float.MinValue;
            var e = Engine; float rpm = Mathf.Max(currentRPM, idleRPM);   // (never more than this engine has)
            float most = 0.9f * EngineCurve.Push(e.Crank(rpm, 1f, 1f), ratio, finalDrive, drivetrainEfficiency, wheelRadius, e.Faults(rpm, faultAccelMult), heatAccelMult);
            float push = Mathf.Min(most, massKg * 9.81f * (CreepPush + CreepGas * light)) * slip;
            return push > 0f ? push * (1f - brake / 0.1f) : push;
        }
    }
}

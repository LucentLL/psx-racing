using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE RACE'S DRIVER ERROR, AS AN ERROR LOOKS (airace2, 2026-12-25). The planned mistake (RaceManager.PlanIncident, the owner's
    /// wish of 2026-09-27) drives with a tenth of its steering, no brake and the throttle on the floor for 3.5 to 7 seconds, and
    /// retires the car for being three metres off the road with nothing hit: from the player's seat a rival that "drives off the
    /// road" for no reason. Behind PSX_AI_ERRLOOK, OFF until the owner has said which he wants; how OFTEN it happens is the same
    /// for both (RaceManager.IncidentChance).
    ///
    /// Here the same rival at the same point of the race BRAKES TOO LATE: foot in past its braking point, then everything on
    /// the brakes (the lamps show it), into the bend a little too fast (7 to 18 %), wide out of the bend on the tyres it has left, over the
    /// kerb perhaps; it gathers the car up, loses 2 to 5 seconds, and drives on. Out only when it hits something hard.
    /// Never into a car beside it, never over the centre line with an oncoming car up the road, never at a city junction.
    /// </summary>
    public partial class AIDriver
    {
        public static bool ErrorLookOn = AIRoadGrip.Switch("PSX_AI_ERRLOOK", true);

        enum ErrPhase { None, Late, Slide, Gather }
        ErrPhase errPhase;
        /// <summary>The bend it misses the brakes for: its waypoint, the speed it is good for, the speed it gets there with.</summary>
        int errBend; float errGood, errArrive;
        /// <summary>Seconds it is going to lose, and has lost; since when; damage and hard hits before it.</summary>
        float errOwe, errLost, errT0, errPhaseT0, errDamage0, errWide, errFrom, errClearAt; int errHits0;
        /// <summary>For the harness: the last error in one line, and how many were made.</summary>
        public string DebugError { get; private set; }
        public int Errors { get; private set; }

        // (12-25: up to 1.32 put a Charger 5.6 m over the edge of Little Switzerland and into the trees at 62 km/h: a road with
        // nothing beside it to run out on wants a small error)
        const float ErrArriveMin = 1.07f, ErrArriveMax = 1.18f, ErrOweMin = 2f, ErrOweMax = 4.5f;
        /// <summary>The longest a slide and a gathering may last (s), and how fast it goes meanwhile, a share of what the road allows.</summary>
        const float ErrSlideMaxS = 4.5f, ErrGatherMaxS = 6f, ErrGatherShare = 0.42f, ErrAccel = 3.5f;
        /// <summary>Nobody this near beside it (m along, across) nor this close behind (it is about to be slow in front of them), and no oncoming car this far up the road (m) when it would
        /// slide over the centre line.</summary>
        const float ErrSideZ = 11f, ErrBehindZ = 25f, ErrSideX = 5f, ErrOncomingM = 260f;

        /// <summary>The error's own dice, by the bend and the driver (12-25: Unity's one stream is drawn on by the smoke and the sounds
        /// too). It is asked every tick until the error fits: a new number each time, as before.</summary>
        System.Random errDice;
        float ErrDie(float lo, float hi)
        {
            errDice ??= new System.Random(unchecked((int)(mistakeAt * 1e6f) * 31 + Mathf.RoundToInt(skill * 1000f)));
            return lo + (hi - lo) * (float)errDice.NextDouble();
        }
        /// <summary>One tick of the error: true while it is being made (the pedals and the wheel are its own then).</summary>
        bool DriverError(float dt, float speed, float freeSpeed, float bendSpeed, float bendAtM, float trafficBrake, float throttleLift,
                         ref float steer, ref float throttle, ref float brake)
        {
            var rm = RaceManager.Instance;
            if (rm == null || responder == null || path == null) return false;
            if (errPhase == ErrPhase.None)
            {
                // a hard hit just after it still belongs to it
                if (errClearAt > Time.time && ErrorEndedIt()) { rm.RetireCar(car); return false; }
                if (mistakeAt < 0f || rm.RaceFraction(car) < mistakeAt) return false;
                if (speed < 18f || float.IsInfinity(bendSpeed) || speed - bendSpeed < MistakeMinShedMps) return false;
                if (InJunctionZone || trafficBrake > 0f || throttleLift > 0.3f || Retired) return false;
                int bend = path.Wrap(nearestIdx + Mathf.RoundToInt(bendAtM / Mathf.Max(path.spacing, 0.1f)));
                if (path.Routed && path.junction[bend]) return false;
                // only from just before its braking point: a car already slowing for the bend has missed nothing, and one far
                // from it would take the lesser bends on the way flat out too
                float arrive = bendSpeed * ErrDie(ErrArriveMin, ErrArriveMax);
                float room = bendAtM - ErrNeed(speed, arrive);
                if (arrive > speed - 2f || room < 0.3f * speed || room > 1.6f * speed) return false;
                if (!ErrorIsFair(rm, bend)) return false;
                errPhase = ErrPhase.Late; errPhaseT0 = errT0 = Time.time;
                errBend = bend; errGood = bendSpeed; errFrom = speed;
                errArrive = arrive;
                errOwe = ErrDie(ErrOweMin, ErrOweMax); errLost = 0f; errWide = 0f;
                errDamage0 = responder.DamageScore; errHits0 = responder.HardHits;
                mistakeAt = -1f; Errors++;
            }
            mistakeUntil = Time.time + 2f * dt;              // (MakingMistake, MistakeRecent)
            if (ErrorEndedIt()) { ErrorDone("out: a hard hit"); rm.RetireCar(car); return false; }
            float dBend = MetresTo(errBend);
            errWide = Mathf.Max(errWide, Mathf.Abs(DebugRoadLat) + MyHalfW - RoadHalfHere(DebugRoadLat > 0f ? 1 : -1));
            switch (errPhase)
            {
                case ErrPhase.Late:
                {
                    // on the gas past the point where it should have braked, to where all of the brakes still make the bend's
                    // speed and a share more
                    if (dBend > ErrNeed(speed, errArrive) && speed > errArrive && Time.time - errPhaseT0 < 6f)
                    {
                        // (no faster than it was going)
                        throttle = speed < errFrom * 1.05f ? 1f : 0.2f; brake = 0f;
                        return true;
                    }
                    errPhase = ErrPhase.Slide; errPhaseT0 = Time.time;
                    break;
                }
                case ErrPhase.Slide:
                    // the speed is off, or the bend is behind it
                    // (wheels over the edge: enough, straight to gathering it up)
                    if (speed < errGood * 0.98f || errWide > 0.9f || dBend < -45f || Time.time - errPhaseT0 > ErrSlideMaxS) { errPhase = ErrPhase.Gather; errPhaseT0 = Time.time; }
                    break;
                case ErrPhase.Gather:
                {
                    errLost += dt * Mathf.Clamp01(1f - speed / Mathf.Max(freeSpeed, 5f));
                    // it goes flat out again as soon as the time still to come, picking up speed, makes up the rest: a moment's
                    // fright, not a slow driver (what is left costs (free - speed)^2 / (2 a free) seconds)
                    float off = Mathf.Max(freeSpeed - speed, 0f), still = off * off / (2f * ErrAccel * Mathf.Max(freeSpeed, 5f));
                    if (errLost + still >= errOwe || Time.time - errPhaseT0 > ErrGatherMaxS) { ErrorDone(errWide > 0f ? "ran wide, drove on" : "stayed on, drove on"); return false; }
                    break;
                }
            }
            if (errPhase == ErrPhase.Slide)
            {
                // everything on the brakes up to the bend, a part of them in it: the fronts have little left to turn with
                throttle = 0f;
                brake = dBend > 0f ? 1f : Mathf.Max(brake, 0.45f);
            }
            else
            {
                // back on the road first, then up to speed: the driver has frightened himself
                float want = Mathf.Max(freeSpeed * ErrGatherShare, 8f);
                float over = DebugRoadLatOver();
                throttle = Mathf.Min(throttle, speed > want ? 0f : errWide > 0f && over > 0f ? 0.3f : 0.6f);
                if (speed > want + 3f) brake = Mathf.Max(brake, over > 0.5f ? 0.7f : 0.35f);
            }
            return true;
        }

        /// <summary>Metres all of the brakes need from one speed to the other here, up or down the hill.</summary>
        float ErrNeed(float from, float to)
        {
            float full = Mathf.Max(AIGrip.BrakeDecel(car, from) + 9.81f * Mathf.Clamp(transform.forward.y, -0.2f, 0.2f), 3f);
            return Mathf.Max(from * from - to * to, 0f) / (2f * full);
        }

        void ErrorDone(string how)
        {
            DebugError = $"braked late from {errFrom * 3.6f:0} for a {errGood * 3.6f:0} km/h bend at wp {errBend}, there at about {errArrive * 3.6f:0}: {how}; " +
                         $"{(errWide > 0f ? $"{errWide:0.0} m over the edge" : "never over the edge")}, about {errLost:0.0} s lost before it went flat out again, {Time.time - errT0:0.0} s long, damage +{responder.DamageScore - errDamage0:0}";
            errPhase = ErrPhase.None;
            errClearAt = Time.time + 1.5f;
        }

        /// <summary>Out of the race: a hard hit in the error or just after it, that did real damage (MistakeRetireDamage). Not for
        /// being off the road.</summary>
        bool ErrorEndedIt() => !Retired && responder.HardHits > errHits0 && responder.DamageScore - errDamage0 >= MistakeRetireDamage;

        /// <summary>Metres from the car to waypoint <paramref name="i"/> up the road, minus when it is behind.</summary>
        float MetresTo(int i)
        {
            float d = (i - nearestIdx) * path.spacing - Vector3.Dot(transform.position - path.GetPoint(nearestIdx), path.GetTangent(nearestIdx));
            if (!path.HasEnds) { float t = path.TotalLength; if (d > t * 0.5f) d -= t; else if (d < -t * 0.5f) d += t; }
            return d;
        }

        /// <summary>Metres of the car over the edge of the road now (minus: on it).</summary>
        float DebugRoadLatOver() => Mathf.Abs(DebugRoadLat) + MyHalfW - RoadHalfHere(DebugRoadLat > 0f ? 1 : -1);

        /// <summary>
        /// ONLY ITS OWN RACE: nobody beside it or close behind on either side, and on a road with oncoming traffic a bend that
        /// throws it to its own shoulder - or, thrown to the other side, no oncoming car anywhere near.
        /// </summary>
        bool ErrorIsFair(RaceManager rm, int bend)
        {
            foreach (var c in rm.allCars)
            {
                if (c == null || c == car || !c.gameObject.activeInHierarchy) continue;
                Vector3 lo = transform.InverseTransformPoint(c.transform.position);
                if (lo.z < ErrSideZ && lo.z > -ErrBehindZ && Mathf.Abs(lo.x) < ErrSideX && Mathf.Abs(lo.y) < 4f) return false;
            }
            var ts = TrafficSystem.Instance;
            if (ts == null || !TwoWayHere(ts)) return true;
            float turn = Vector3.SignedAngle(path.GetTangent(bend - 2), path.GetTangent(bend + 3), Vector3.up);
            return turn < 0f || !OncomingAhead(ts, ErrOncomingM);
        }
    }
}

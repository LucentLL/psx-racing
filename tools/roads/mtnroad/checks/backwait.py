# backwait.py <AIDriver.cs> : a rival behind a stopped car waits 6 s, backs at a walk, 15 ft at most, tail never over the centre line
import sys; f=sys.argv[1]; b=open(f,'rb').read().decode('utf-8'); bom=b.startswith('\ufeff'); crlf='\r\n' in b; s=b.lstrip('\ufeff').replace('\r\n','\n')
def rep(a,n):
    global s
    assert s.count(a)==1,(s.count(a),a[:90]); s=s.replace(a,n)
rep("""        enum BackPhase { Off, Reverse, Settle }
""","""        /// <summary>
        /// BEHIND A STOPPED CAR IT WAITS FIRST (2026-12-29). Gillespie Gap, race of eight: a traffic car that had pulled onto the
        /// verge came back in and stood for a second and a half; two rivals stood behind it, and the Charger behind them was in
        /// reverse 1.2 s after it had stopped, on full lock, at 24 km/h, across the oncoming lane to its far edge. Now it stands
        /// <see cref="BackWaitS"/> before it backs up, backs at a walk, <see cref="BackWalkM"/> (15 ft) at most, and never with its
        /// tail over the centre line: near it the lock comes off, over it the back-up ends. Its stuck clock stands still meanwhile, or
        /// it would be put back on the road before the six seconds are over. A car pinned against something that is not a stopped car
        /// backs off as before. PSX_AI_BACK_WAIT=0: the old way.
        /// </summary>
        public static bool BackWaitOn = System.Environment.GetEnvironmentVariable("PSX_AI_BACK_WAIT") != "0";
        const float BackWaitS = 6f, BackWalkMps = 1.4f, BackWalkM = 4.5f, BackWalkMaxS = 6f, BackCentreM = 0.1f;
        bool BackWaiting => BackWaitOn && !OldRules && backPhase == BackPhase.Off && backStand > 0f && backStand < BackWaitS;

        /// <summary>How far right of the centre line (m) the outer corner of its tail is, and how much of its way back goes left.
        /// Infinite on a one-way road.</summary>
        float TailRoom(out float leftward)
        {
            leftward = 0f;
            if (!BackWaitOn || OldRules || !TwoWayHere(TrafficSystem.Instance)) return float.PositiveInfinity;
            Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(nearestIdx)).normalized, tail = transform.position - transform.forward * CarHalfLenM;
            leftward = Vector3.Dot(transform.forward, r);
            return Vector3.Dot(tail - path.GetPoint(nearestIdx), r) - MyHalfW * Mathf.Abs(Vector3.Dot(transform.right, r)) - BackCentreM;
        }
        enum BackPhase { Off, Reverse, Settle }
""")
rep("""                    if (moved > (backNose ? NoseBackM : backShort ? RoundBackMaxM : BackUpMaxM) || backT > BackUpMaxS || roomy ||""","""                    bool walk = BackWaitOn && !OldRules; float tailRoom = TailRoom(out float leftward);
                    if (moved > (backNose ? NoseBackM : backShort ? RoundBackMaxM : walk ? BackWalkM : BackUpMaxM) || backT > (walk ? BackWalkMaxS : BackUpMaxS) || roomy ||
                        (tailRoom < 0f && leftward > 0.05f) ||""")
rep("""                    steer = backNose ? NoseBackSteer() : -backSide * BackUpSteer;
                    throttle = 0f;
                    brake = BackUpPedal;          // in reverse gear the brake pedal drives
""","""                    steer = backNose ? NoseBackSteer() : -backSide * BackUpSteer;
                    if (!backNose && steer < 0f) steer *= Mathf.Clamp01(tailRoom / 0.8f);   // (its tail swings left on that lock)
                    throttle = 0f;
                    brake = BackUpPedal;          // in reverse gear the brake pedal drives
                    if (walk)
                    {
                        brake *= Mathf.Clamp01((BackWalkMps + 0.3f + car.forwardSpeed) / 0.6f);
                        if (car.forwardSpeed < -BackWalkMps - 0.4f) throttle = 0.25f;   // ...and the gas brakes: downhill
                    }
""")
rep("""            backStand = standing && near && standBlockZ < BackUpRoomNeed() ? backStand + dt : 0f;
""","""            bool behindOne = standing && near && standBlockZ < BackUpRoomNeed(), waits = BackWaitOn && !OldRules;
            // (over six seconds the stopped car flickers off for a tick now and then)
            backStand = behindOne ? backStand + dt : waits && standing ? Mathf.Max(0f, backStand - 2f * dt) : 0f;
""")
rep("""            if ((!headOn && (backStand > BackUpAfterS || backPinned > BackUpPinnedS) && backTries""","""            bool longEnough = waits ? backStand > BackWaitS || (backPinned > BackUpPinnedS && !near) : backStand > BackUpAfterS || backPinned > BackUpPinnedS;
            if (waits && longEnough && TailRoom(out float toLeft) < 0.2f && toLeft > 0.05f) longEnough = false;   // its tail would go over the centre line at once
            if ((!headOn && longEnough && backTries""")
rep("""            else stuckTimer = 0f;
            // Backing up is getting itself out: the clocks wait for it.
""","""            else stuckTimer = 0f;
            if (BackWaiting) stuckTimer = Mathf.Min(stuckTimer, (flipped || pinned ? PinnedSeconds : StuckSeconds) * 0.5f);
            // Backing up is getting itself out: the clocks wait for it.
""")
o=s.replace('\n','\r\n') if crlf else s
open(f,'wb').write((('\ufeff' if bom else '')+o).encode('utf-8')); print('ok',crlf,bom)

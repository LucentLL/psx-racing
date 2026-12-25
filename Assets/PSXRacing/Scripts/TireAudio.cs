using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Tire voice, ported from Racing Game 2's tireGrain.ts + sim/tireLoad.ts.
    ///
    /// The important part is <see cref="GripUse"/>: a smoothed 0..1.6 measure of
    /// how much of the available grip the car is actually using, taken as the
    /// larger of lateral-acceleration utilisation and slip-angle utilisation.
    /// The tires start complaining at 0.72 of the envelope — audibly BEFORE the
    /// slide — which is what makes a slow hairpin and a fast sweeper sound
    /// different. Binding the sound to slip angle alone leaves both silent right
    /// up until the car lets go.
    ///
    /// Branch priority: drift screech > pre-limit scrub > brake lockup > launch chirp.
    /// </summary>
    public class TireAudio : MonoBehaviour
    {
        public CarController car;
        public AudioClip skidClip;
        [Range(0f, 1f)] public float masterVolume = 1f;
        public bool spatial;

        [Header("Grip envelope")]
        /// <summary>Lateral acceleration treated as "at the limit" (m/s^2).
        /// The source used 16.5 against a chassis that pulled 22.5 — i.e. ~73%.
        /// This chassis peaks near mu*g = 1.25*9.81 = 12.3, so 73% is 9.0.
        /// Setting it too high is what makes tires stay silent mid-corner.</summary>
        public float latLimit = 9.0f;
        public float slipRef = 0.14f;          // rad, ~8 deg
        public float smoothTau = 0.09f;
        public float minSpeed = 4.14f;         // m/s, parking manoeuvres stay silent

        // ---- constants from tireGrain.ts ----
        const float ScrubStart = 0.72f;
        const float ScrubMaxVol = 0.30f;
        const float DriftSlipGate = 0.15f;     // rad
        const float DriftMaxVol = 0.50f;
        const float GripUseCap = 1.6f;
        const float GainTau = 0.015f;          // fast, so the screech tracks a flick
        const float EbrakeLockSpeed = 2.4f;    // m/s
        const float WheelspinGate = 0.15f;
        const float BurnoutGasThresh = 0.7f;
        const float SlideScreechStart = 1.1f;  // m/s, = SkidMarks' mark threshold
        const float SlideScreechFull = 5.0f;

        public float GripUse { get; private set; }

        // ---- FEEL-1220 (owner 12-20: "Tire screech sound and tire smoke are too common") ----
        // OLD squealed off GripUse, which counted v x yawRate against 9 m/s^2 and the
        // FRONT slip angle against 8 deg: a 0.66 g bend (about half of what the tyres
        // hold) and the first 100 ms of every turn-in (front slip in the steered frame
        // IS the wheel angle) were already "at the limit". NEW listens to the tyres
        // themselves: each wheel's force over its own friction circle
        // (WheelContact.use). Silent below the onset, building to the scrub voice at
        // the circle; past the tyre's peak (a real slide) the slide branch takes it as
        // before. Street tyres start at 85% of their grip, slicks (a race car's own
        // suspension class, or the track-compound upgrade) at 92%.
        /// <summary>LAB row "tyresqueal" (live): the squeal from each tyre's own
        /// friction circle. Off = the old GripUse squeal.</summary>
        public static bool AtLimit = System.Environment.GetEnvironmentVariable("PSX_TYRESQUEAL") != "0";
        public const float OnsetStreet = 0.85f, OnsetSlick = 0.92f;
        /// <summary>The voice this frame before the player's volume (for checks).</summary>
        public float Level { get; private set; }
        /// <summary>The smoothed tyre use the squeal reads (NEW).</summary>
        public float TyreUse { get; private set; }

        /// <summary>Where this car's tyres start to squeal, as a share of their grip.</summary>
        public static float OnsetFor(CarController c)
        {
            if (c == null) return OnsetStreet;
            float slick = c.activeSpec != null && c.activeSpec.raceSusp > 0 ? 1f : 0f;
            float stock = Mathf.Max(0.5f, c.StockGripBonus);
            slick = Mathf.Max(slick, Mathf.Clamp01((c.gripBonus / stock - 1f) / (CarTune.BuiltGripMult - 1f)));
            return Mathf.Lerp(OnsetStreet, OnsetSlick, slick);
        }

        AudioSource src;
        Rigidbody body;
        float gain;
        float pitch = 1f;

        void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            // Take the Rigidbody straight off the GameObject: CarController.Body is
            // assigned in its own Awake, and component Awake order is not defined.
            body = GetComponent<Rigidbody>();
            if (!spatial && car != null) RollAudio.Ensure(car);   // (sounds-1224) the player's tyres rolling, stones, kerbs, the lever

            if (skidClip != null)
            {
                var go = new GameObject("snd_skid");
                go.transform.SetParent(transform, false);
                src = go.AddComponent<AudioSource>();
                src.clip = skidClip;
                src.loop = true;
                src.volume = 0f;
                src.playOnAwake = false;
                if (spatial)
                {
                    src.spatialBlend = 1f;
                    src.rolloffMode = AudioRolloffMode.Linear;
                    src.maxDistance = MaxDistance;
                    src.minDistance = MinDistance;
                }
                else
                {
                    blendNow = EngineAudio.ChaseBlend;
                    EngineAudio.ApplyPlayerSpatial(src, blendNow, ear, MinDistance, MaxDistance, 1f);
                }
                SoundMix.Route(src);
                AudioLoopStarter.PlayLoop(src);
            }
        }

        const float MinDistance = 5f, MaxDistance = 70f;
        EngineAudio.Ear ear = EngineAudio.Ear.Chase;
        float blendNow = -1f;

        /// <summary>The player's tyres follow the engine's rule (EngineAudio.Ear):
        /// 3D with the opponents' rolloff and doppler when the listener is out
        /// in the world (a trackside replay lens), mostly 2D from the car's own
        /// chase rig, 2D in the seat.</summary>
        void UpdateSpatial(float dt)
        {
            if (spatial || src == null) return;
            var e = EngineAudio.EarFor(car);
            float target = EngineAudio.BlendFor(e);
            if (blendNow < 0f) blendNow = target;
            float nb = Mathf.MoveTowards(blendNow, target, dt / EngineAudio.BlendSeconds);
            if (e == ear && Mathf.Abs(nb - blendNow) < 1e-4f) return;
            ear = e;
            blendNow = nb;
            // Doppler 1: what the opponents' tyre sources carry (Unity's default).
            EngineAudio.ApplyPlayerSpatial(src, blendNow, ear, MinDistance, MaxDistance, 1f);
            if (voices != null) foreach (var v in voices) EngineAudio.ApplyPlayerSpatial(v.src, blendNow, ear, MinDistance, MaxDistance, 1f);
        }

        // ---- SOUND MIX 2 (12-25): each axle by itself, by how it slips (Screech), four recordings -------------------
        /// <summary>One loop on one axle.</summary>
        sealed class Voice { public AudioSource src; public AudioLowPassFilter wall; public float clipIs; public int axle; }
        Voice[] voices;             // front scrub, slide, lock; rear the same; spin on the driven axle. A rival has one.
        bool voicesPack;
        Screech front, rear;
        int spinAxle;
        float onset = -1f;
        float cornerDb, hand;   // what a corner adds from this camera (SoundTable.CornerUp), and the handbrake, both eased
        /// <summary>For the checks: the two axles as they are now (levels from close behind).</summary>
        public Screech Front => front;
        public Screech Rear => rear;
        /// <summary>The recordings' own loudness, LUFS (tools/sound-packs.py makes them so; the old loop measures -7.8).</summary>
        public const float ScrIs = -10f, OldIs = -7.8f;

        void BuildVoices()
        {
            if (voices != null) foreach (var v in voices) if (v.src != null) Destroy(v.src.gameObject);
            voicesPack = PackSounds.Live;
            spinAxle = car.frontDriveShare > 0.5f ? 0 : 1;
            if (spatial) { voices = new[] { Loop("scr_slide", 1) }; return; }
            voices = new[] { Loop("scr_scrub", 0), Loop("scr_slide", 0), Loop("scr_lock", 0), Loop("scr_scrub", 1), Loop("scr_slide", 1), Loop("scr_lock", 1), Loop("scr_spin", spinAxle) };
        }

        Voice Loop(string name, int axle)
        {
            var clip = PackSounds.Live ? PackSounds.One(name) : null;
            var v = new Voice { axle = axle, clipIs = clip != null ? ScrIs : OldIs };
            var go = new GameObject("snd_" + name + (axle == 0 ? "_front" : "_rear"));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Place(axle, 0f);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip != null ? clip : skidClip;
            s.loop = true; s.volume = 0f; s.playOnAwake = false;
            if (spatial) { s.priority = 200; s.spatialBlend = 1f;   // (when voices are short a rival's tyres go first)
                s.rolloffMode = AudioRolloffMode.Linear; s.maxDistance = MaxDistance; s.minDistance = MinDistance; }
            else EngineAudio.ApplyPlayerSpatial(s, blendNow >= 0f ? blendNow : EngineAudio.ChaseBlend, ear, MinDistance, MaxDistance, 1f);
            SoundMix.Route(s);
            if (s.clip != null) AudioLoopStarter.PlayLoop(s);
            v.src = s;
            return v;
        }

        Vector3 Place(int axle, float side) => new Vector3(0.7f * side, -0.2f, (axle == 0 ? 0.5f : -0.5f) * car.wheelbase);

        /// <summary>The slip voice's onset for a car whose old one was this: street 0.70, a slick 0.80, between them by the tyre.</summary>
        public static float OnsetBySlip(float old) => Mathf.Lerp(Screech.OnsetStreet, Screech.OnsetSlick, Mathf.InverseLerp(OnsetStreet, OnsetSlick, old));
        /// <summary>Rivals: a field sliding through the same corner stays under the player's own engine and tyres.</summary>
        const float RivalCut = 0.67f;

        void BySlip(float dt, float speed)
        {
            if (voices == null || voicesPack != PackSounds.Live) BuildVoices();
            if (onset < 0f || Time.frameCount % 64 == 0) onset = OnsetBySlip(OnsetFor(car));
            bool quiet = !spatial && RollAudio.Held && !RaceReplay.Playing;
            int hard = spatial ? 15 : PavedGround.Wheels(car);
            float turn = Mathf.Clamp01(speed * Mathf.Abs(body.angularVelocity.y) / 4f);
            if (RaceReplay.Playing) { speed = Mathf.Abs(car.speedKmh) / 3.6f; turn = Mathf.Clamp01(Mathf.Max(Mathf.Abs(car.frontSlipAngle), Mathf.Abs(car.rearSlipAngle)) / 0.08f); }
            Screech f = default, r = default;
            if (!quiet && car.anyWheelGrounded)
            {
                f = Screech.Axle(Of(0, hard), Of(1, hard), speed, turn, onset);
                r = Screech.Axle(Of(2, hard), Of(3, hard), speed, turn, onset);
            }
            front.Ease(f, dt); rear.Ease(r, dt);
            Level = Mathf.Max(front.Sum, rear.Sum);
            float all = masterVolume * AudioPrefs.Effects;
            if (spatial)
            {
                float sum = Mathf.Sqrt(front.Sum * front.Sum + rear.Sum * rear.Sum);
                ref Screech a = ref front.Sum > rear.Sum ? ref front : ref rear;
                Put(voices[0], sum * all * RivalCut * SoundTable.Gain(SoundTable.Src.Others), a.spin + a.lockUp > a.slide + a.scrub ? (a.spin > a.lockUp ? a.spinP : a.lockP) : a.slideP);
                return;
            }
            all *= SoundTable.Gain(SoundTable.Src.Screech);
            // (the handbrake takes the corner's part away at once and gives it back slowly: its slide is loud enough)
            hand = Mathf.MoveTowards(hand, car.handbrakeInput ? 1f : 0f, dt / (car.handbrakeInput ? 0.08f : 0.8f));
            cornerDb += (SoundTable.CornerUp(SoundTable.Now, turn, hand) - cornerDb) * (1f - Mathf.Exp(-dt / 0.08f));
            float turning = all * SoundTable.Lin(cornerDb);
            Put(voices[0], front.scrub * turning, front.scrubP * 1.03f); Put(voices[1], front.slide * turning, front.slideP * 1.03f); Put(voices[2], front.lockUp * all, front.lockP * 1.03f);
            Put(voices[3], rear.scrub * turning, rear.scrubP * 0.96f); Put(voices[4], rear.slide * turning, rear.slideP * 0.97f); Put(voices[5], rear.lockUp * all, rear.lockP * 0.95f);
            Put(voices[6], (spinAxle == 0 ? front.spin : rear.spin) * turning, spinAxle == 0 ? front.spinP : rear.spinP);
        }

        /// <summary>A wheel as <see cref="Screech"/> wants it.</summary>
        Screech.Tyre Of(int i, int hard)
        {
            var c = car.wheelContacts[i];
            var t = new Screech.Tyre();
            if (!c.grounded) return t;
            bool ahead = i < 2;
            // (snow and slush have no rubber on stone to squeal)
            t.hard = (spatial ? c.onRoad : (hard & 1 << i) != 0) && c.surface != SurfaceKind.Snow && c.surface != SurfaceKind.Slush;
            t.use = c.use; t.along = c.longSlide; t.wet = c.wetT;
            t.across = Mathf.Sqrt(Mathf.Max(0f, c.slide * c.slide - c.longSlide * c.longSlide));
            if (RaceReplay.Playing)
            {
                // (a replay has each axle's slide and slip angle on record, not its use nor how the slide was split)
                float slip = Mathf.Abs(ahead ? car.frontSlipAngle : car.rearSlipAngle);
                t.across = Mathf.Min(c.slide, car.speedKmh / 3.6f * Mathf.Abs(Mathf.Sin(slip)));
                t.along = Mathf.Sqrt(Mathf.Max(0f, c.slide * c.slide - t.across * t.across));
                t.use = c.slide > 0.3f ? 1f : Mathf.Clamp01(slip / 0.15f);
            }
            t.load = c.load / Mathf.Max(200f, car.massKg * 4.905f * (ahead ? car.weightDistFront : 1f - car.weightDistFront));
            // (a burnout before GO is gas AND brake, or the lever: LaunchGrid)
            t.spins = car.throttleInput > 0.2f && (car.GridBurning || car.brakeInput < 0.3f && !car.WheelLocked(i) && !(car.handbrakeInput && !ahead))
                      && (ahead ? car.frontDriveShare > 0.01f : car.frontDriveShare < 0.99f);
            return t;
        }

        void Put(Voice v, float level, float pitch)
        {
            var s = v.src;
            if (s == null) return;
            float g = Mathf.Min(1f, level / SoundTable.Lin(v.clipIs));
            if (g < 0.0015f) { if (s.volume != 0f) s.volume = 0f; return; }
            if (!spatial)
            {
                s.transform.localPosition = Place(v.axle, v.axle == 0 ? front.side : rear.side);
                SoundTable.Muffle(s, ref v.wall, SoundTable.Src.Screech);
            }
            s.volume = g; s.pitch = pitch;
        }

        void Hush() { if (voices != null) foreach (var v in voices) if (v.src != null && v.src.volume != 0f) v.src.volume = 0f; front = rear = default; }

        void Update()
        {
            if (car == null || body == null || src == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            UpdateSpatial(dt);
            if (SoundTable.On)
            {
                gain = 0f; if (src.volume != 0f) src.volume = 0f;
                BySlip(dt, body.linearVelocity.magnitude);
                return;
            }
            if (voices != null && Level >= 0f) Hush();

            float speed = body.linearVelocity.magnitude;
            UpdateGripUse(dt, speed);
            // wheels spinning on the spot, or away from the line, are heard at any road speed (CarController.Launch)
            if (car.GridSlip > SlideScreechStart) speed = Mathf.Max(speed, minSpeed + 0.1f);

            float target = 0f;
            float pitchTarget = 1f;
            float slip = Mathf.Max(Mathf.Abs(car.rearSlipAngle), Mathf.Abs(car.frontSlipAngle));
            bool grounded = car.anyWheelGrounded;

            if (AtLimit)
            {
                TargetAtLimit(dt, speed, grounded, out target, out pitchTarget);
            }
            else if (!grounded)
            {
                target = 0f;
            }
            else if (slip > DriftSlipGate && speed > minSpeed)
            {
                // Full slide: scales past the scrub ceiling so a real drift is a
                // step up in urgency, not just more of the same. The speed gate
                // matches the scrub branch — at walking pace a big steering angle
                // produces a big slip angle, and the tires must not shriek for it.
                float d = Mathf.Clamp01((slip - DriftSlipGate) / 0.45f);
                target = Mathf.Lerp(ScrubMaxVol, DriftMaxVol, d);
                pitchTarget = 0.92f + 0.28f * d;
            }
            else if (GripUse > ScrubStart && speed > minSpeed)
            {
                // Leaning on it, but still stuck: the pre-limit complaint.
                float u = Mathf.Clamp01((GripUse - ScrubStart) / (1f - ScrubStart));
                target = ScrubMaxVol * u;
                pitchTarget = 0.88f + 0.16f * u;
            }
            // (No foot-brake "lock" branch: it screeched whenever the PEDAL was
            // past 0.8, lock or no lock, and the ABS never locks a wheel. A tyre
            // braking at its limit is heard through GripUse above.)
            else if (car.handbrakeInput && speed > EbrakeLockSpeed)
            {
                target = ScrubMaxVol * 1.3f;
                pitchTarget = 1.05f;
            }

            // RUBBER SLIDING ON THE ROAD, read straight off the contact patches
            // (CarController.wheelContacts[].slide, m/s): a LOCKED wheel under
            // a full pedal, or one spun against a backwards slide. Neither has
            // a slip ANGLE, so the branches above never heard them - the
            // owner's "no tire screech during full braking". Same 1.1 m/s the
            // skid marks start at, full voice by 5.
            if (!AtLimit && grounded && speed > minSpeed)
            {
                float scrub = 0f;
                var wc = car.wheelContacts;
                for (int w = 0; w < wc.Length; w++) scrub = Mathf.Max(scrub, wc[w].slide);
                if (scrub > SlideScreechStart)
                {
                    float u = Mathf.Clamp01((scrub - SlideScreechStart) / (SlideScreechFull - SlideScreechStart));
                    target = Mathf.Max(target, Mathf.Lerp(ScrubMaxVol, DriftMaxVol, u));
                    pitchTarget = Mathf.Max(pitchTarget, 0.95f + 0.2f * u);
                }
            }

            // Wheelspin rides on top of whatever branch won: a lit-up rear axle
            // is audible even in a straight line.
            if (!AtLimit && grounded && car.wheelSpin > WheelspinGate && car.throttleInput > BurnoutGasThresh)
            {
                float w = Mathf.Clamp01((car.wheelSpin - WheelspinGate) / (1f - WheelspinGate));
                target = Mathf.Max(target, ScrubMaxVol + 0.2f * w);
                pitchTarget = Mathf.Max(pitchTarget, 1.05f + 0.2f * w);
            }

            // A wet road hisses rather than screams: the road under THIS car's
            // tyres (CarController.wetT, per wheel from RoadSurface).
            target *= Mathf.Lerp(1f, Seasons.WetScreechKeep, car.wetT);
            // (sounds-1224) earth and grass do not squeal: a sliding wheel out there is RollAudio's
            if (PackSounds.Live && !spatial) target *= RollAudio.RoadShare(car);
            Level = target;
            gain = Smooth(gain, target * masterVolume * AudioPrefs.Effects, GainTau, dt);
            pitch = Smooth(pitch, pitchTarget, 0.05f, dt);
            src.volume = gain;
            src.pitch = pitch;
        }

        /// <summary>FEEL-1220: the voice from the tyres' own friction circles.
        /// Squeal = the worst tyre's use from its onset to the circle; a slide
        /// (rubber moving over the road, past the tyre's peak) or a spinning
        /// wheel steps up from there exactly as before.</summary>
        void TargetAtLimit(float dt, float speed, bool grounded, out float target, out float pitchTarget)
        {
            target = 0f; pitchTarget = 1f;
            var wc = car.wheelContacts;
            float use = 0f, scrub = 0f, spin = 0f;
            if (grounded)
                for (int w = 0; w < wc.Length; w++)
                {
                    if (!wc[w].grounded) continue;
                    use = Mathf.Max(use, wc[w].use);
                    scrub = Mathf.Max(scrub, wc[w].slide);
                    spin = Mathf.Max(spin, wc[w].longSlide);
                }
            float k = Mathf.Min(1f, dt / Mathf.Max(smoothTau, 1e-4f));
            TyreUse += ((speed > minSpeed ? use : 0f) - TyreUse) * k;
            if (!grounded || speed <= minSpeed) return;

            float onset = OnsetFor(car);
            float q = Mathf.Clamp01((TyreUse - onset) / (1f - onset));
            q = q * q * (3f - 2f * q);
            target = ScrubMaxVol * q;
            pitchTarget = 0.88f + 0.16f * q;

            // A drift: the REAR axle past its peak (the front's slip angle is
            // the wheel angle for a moment after every turn-in).
            float rearSlip = Mathf.Abs(car.rearSlipAngle);
            float rearSlide = Mathf.Max(wc.Length > 2 ? wc[2].slide : 0f, wc.Length > 3 ? wc[3].slide : 0f);
            if (rearSlip > DriftSlipGate && rearSlide > 0f)
            {
                float d = Mathf.Clamp01((rearSlip - DriftSlipGate) / 0.45f);
                target = Mathf.Max(target, Mathf.Lerp(ScrubMaxVol, DriftMaxVol, d));
                pitchTarget = Mathf.Max(pitchTarget, 0.92f + 0.28f * d);
            }
            if (scrub > SlideScreechStart)
            {
                float u = Mathf.Clamp01((scrub - SlideScreechStart) / (SlideScreechFull - SlideScreechStart));
                target = Mathf.Max(target, Mathf.Lerp(ScrubMaxVol, DriftMaxVol, u));
                pitchTarget = Mathf.Max(pitchTarget, 0.95f + 0.2f * u);
            }
            // Wheelspin: a driven tyre really turning faster than the road.
            if (spin > SlideScreechStart && car.throttleInput > 0.3f)
            {
                float w = Mathf.Clamp01((spin - SlideScreechStart) / (SlideScreechFull - SlideScreechStart));
                target = Mathf.Max(target, ScrubMaxVol + 0.2f * w);
                pitchTarget = Mathf.Max(pitchTarget, 1.05f + 0.2f * w);
            }
        }

        /// <summary>
        /// Grip utilisation: the larger of lateral-accel use and slip-angle use,
        /// EMA-smoothed. In a steady turn lateral accel is speed * yaw rate, so
        /// the same steering angle at twice the speed reads as four times the
        /// load — which is exactly the distinction that was missing.
        /// </summary>
        void UpdateGripUse(float dt, float speed)
        {
            float k = Mathf.Min(1f, dt / Mathf.Max(smoothTau, 1e-4f));
            if (speed < minSpeed)
            {
                GripUse += (0f - GripUse) * k;   // decay, do not snap
                return;
            }

            float yawRate = Mathf.Abs(body.angularVelocity.y);
            float aLat = speed * yawRate;
            float ceiling = Mathf.Max(1f, latLimit * Mathf.Max(0.2f, car.gripBonus));
            float latUse = aLat / ceiling;
            float slipUse = Mathf.Max(Mathf.Abs(car.rearSlipAngle), Mathf.Abs(car.frontSlipAngle)) / slipRef;

            float raw = Mathf.Min(GripUseCap, Mathf.Max(latUse, slipUse));
            GripUse += (raw - GripUse) * k;
        }

        static float Smooth(float current, float target, float tc, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / Mathf.Max(tc, 1e-4f)));
    }
}

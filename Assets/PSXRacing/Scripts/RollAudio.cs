using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: the tyres of the player's car on what they run over. The game had the squeal (<see cref="TireAudio"/>)
    /// and the wind and nothing between: a car rolling at 80 off the throttle was silent, and so was one on the grass.
    ///
    ///  - rolling: two loops of tarmac, a town's pace and a highway's, crossed over by speed; the level follows the
    ///    speed's logarithm as measured road noise does. In the seat it carries more than from behind. Dull in snow.
    ///  - off the road (a city's lots and sidewalks are road to the ear): earth and small stones, by how many wheels are out there; louder and higher when they slide;
    ///    a spinning wheel throws a handful.
    ///  - a knock where the suspension runs out: a stop struck (a kerb, a hole; CarController.Bottomed) or a hard landing.
    ///    Never in the air, never twice within a third of a second.
    ///  - the handbrake lever: torn up at speed, tooth by tooth when it is parked, let down again.
    ///  - the wipers, in the seat, with the stroke the glass shows.
    ///
    /// Only the player's car, so a full grid gets no more voices (traffic has three of its own: <see cref="TrafficRoll"/>). Clips: <see cref="PackSounds"/>; without them this does
    /// nothing. No filter component (dead on some platforms): the crossing of the loops is the filter.
    /// </summary>
    public sealed class RollAudio : MonoBehaviour
    {
        public CarController car;
        AudioSource low, high, dirt, shot, blades, boom;
        AudioLowPassFilter wLow, wHigh, wDirt, wShot, wBoom;
        float foot, gBoom, shakeAt, shook;
        readonly float[] loadWas = new float[4];
        float gLow, gHigh, gDirt, pRoll = 1f, pDirt = 1f;
        string cls;
        bool built, wasBrake, primed;
        float leverAt = -9f, stonesAt = -9f, spinning;
        int strokes = -1;
        float hit, thumpAt = -9f, air, fall;
        float thumps;

        /// <summary>For the checks: what has played since the scene loaded, and the levels now (before the player's volume).</summary>
        public static int Thumps, Stones, Levers, Wipes;
        /// <summary>How hard the last knock was struck (m/s).</summary>
        public static float LastKnock;
        public float RoadGain => gLow + gHigh;
        public float DirtGain => gDirt;

        public static void Ensure(CarController c)
        {
            if (c == null || c.GetComponent<RollAudio>() != null) return;
            c.gameObject.AddComponent<RollAudio>();
        }

        // ---- how loud, by speed (LUFS: what comes out, engine at a cruise is about -17 from behind and -23 in the seat)
        /// <summary>The loops' own loudness (tools/sound-packs.py makes them so).</summary>
        public const float LowIs = -16f, HighIs = -13f, DirtIs = -15f;
        public static float RoadLevel(float mps) => Mathf.Min(-27f + 22f * Mathf.Log10(Mathf.Max(mps, 0.3f) / 27.8f), -16f);
        public static float DirtLevel(float mps) => Mathf.Min(-20f + 16f * Mathf.Log10(Mathf.Max(mps, 0.3f) / 13.9f), -15f);
        // SOUND MIX 2 (12-25: "regular tire road noise and offroad sounds drowned out the engine and exhaust"): lower, and held
        // under the engine as it is now (SoundTable.Under)
        public static float RoadLevel2(float mps) => Mathf.Min(-28f + 20f * Mathf.Log10(Mathf.Max(mps, 0.3f) / 27.8f), -19f);
        public static float DirtLevel2(float mps) => Mathf.Min(-23.5f + 14f * Mathf.Log10(Mathf.Max(mps, 0.3f) / 13.9f), -17f);
        /// <summary>0 = the slow loop, 1 = the fast one: crossed between 45 and 120 km/h.</summary>
        public static float Fast(float mps) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.5f, 33f, mps));
        static float Lin(float db) => Mathf.Pow(10f, db * 0.05f);

        /// <summary>The share of the wheels on the ground that stand on something hard, the road or the city's paving
        /// (<see cref="PavedGround"/>; 1 in the air): the squeal is the road's.</summary>
        public static float RoadShare(CarController car)
        {
            int on = 0, all = 0, hard = PavedGround.Wheels(car); var wc = car.wheelContacts;
            for (int i = 0; i < wc.Length; i++) if (wc[i].grounded) { all++; if ((hard & 1 << i) != 0) on++; }
            return all == 0 ? 1f : on / (float)all;
        }

        // ---- the voices ----------------------------------------------------------------------------------------
        void Build()
        {
            built = true;
            low = Voice("roll_low", true); high = Voice("roll_high", true); dirt = Voice("roll_dirt", true); shot = Voice(null, false); blades = Voice(null, false);
            blend = -1f;
            cls = PackSounds.ClassOf(car);
            PackSounds.Warm(cls);
            TrafficRoll.Ensure(car);
        }

        AudioSource Voice(string clip, bool loop)
        {
            var go = new GameObject("snd_" + (clip ?? "roll_shots"));
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.volume = loop ? 0f : 1f;
            s.clip = clip != null ? PackSounds.One(clip) : null;
            EngineAudio.ApplyPlayerSpatial(s, EngineAudio.ChaseBlend, EngineAudio.Ear.Chase, Near, Far, 1f);
            SoundMix.Route(s);
            if (loop) AudioLoopStarter.PlayLoop(s);
            return s;
        }

        const float Near = 4f, Far = 60f;
        float blend = -1f;
        EngineAudio.Ear ear;

        void Spatial(float dt)
        {
            var e = EngineAudio.EarFor(car);
            float to = EngineAudio.BlendFor(e), now = blend < 0f ? to : Mathf.MoveTowards(blend, to, dt / EngineAudio.BlendSeconds);
            if (e == ear && Mathf.Abs(now - blend) < 1e-4f) return;
            ear = e; blend = now;
            EngineAudio.ApplyPlayerSpatial(low, now, e, Near, Far, 1f); EngineAudio.ApplyPlayerSpatial(high, now, e, Near, Far, 1f);
            EngineAudio.ApplyPlayerSpatial(dirt, now, e, Near, Far, 1f); EngineAudio.ApplyPlayerSpatial(shot, now, e, Near, Far, 0f);
            EngineAudio.ApplyPlayerSpatial(blades, now, e, Near, Far, 0f); if (boom != null) EngineAudio.ApplyPlayerSpatial(boom, 0f, e, Near, Far, 0f);
        }

        // ---- each tick: hits the suspension could not take ---------------------------------------------------------
        /// <summary>m/s: a stop struck at this is a knock (the car's own rule for a bottoming hit), and the hardest; and how
        /// fast the car must fall onto its wheels again after a hop.</summary>
        public const float KnockFrom = CarController.BottomHitMps, KnockFull = 4.5f, LandFrom = 1.2f, HopS = 0.15f;
        /// <summary>Between two knocks: a rough field must not rattle.</summary>
        public const float KnockPause = 0.35f;

        // ---- SOUND MIX 2: the cabin's walls, and a gutted cabin's own noises -------------------------------------------
        void Walls()
        {
            SoundTable.Muffle(low, ref wLow, SoundTable.Src.Roll); SoundTable.Muffle(high, ref wHigh, SoundTable.Src.Roll);
            SoundTable.Muffle(dirt, ref wDirt, SoundTable.Src.Dirt); SoundTable.Muffle(shot, ref wShot, SoundTable.Src.Stones);
        }

        /// <summary>LUFS-like level of the bare shell's drone: with the engine's revs through 2,800 and the load on it.</summary>
        public static float Drone(float rpm, float throttle, int weight) => weight < 1 ? -80f :
            -27f + (weight >= 4 ? 2f : 0f) - 9f * Mathf.Clamp01(Mathf.Abs(rpm - 2800f) / 1700f) - 5f * (1f - Mathf.Clamp01(throttle));

        /// <summary>Carpets and deadening out: the floor pan booms with the engine, and what is loose in there ticks over the bumps.</summary>
        void Bare(int weight, float mul, float dt)
        {
            float to = SoundTable.On && weight > 0 ? SoundTable.Lin(Drone(car.currentRPM, foot, weight)) * mul : 0f;
            gBoom = Glide(gBoom, to, dt);
            if (boom == null)
            {
                if (gBoom < 0.001f) return;
                boom = Voice("roll_low", true); boom.spatialBlend = EngineAudio.CockpitBlend;
                wBoom = boom.gameObject.AddComponent<AudioLowPassFilter>(); wBoom.cutoffFrequency = 260f; wBoom.lowpassResonanceQ = 1.6f;
            }
            Put(boom, Mathf.Min(1f, gBoom / Lin(LowIs) * 4f), Mathf.Clamp(0.45f + 0.2f * car.currentRPM / 2800f, 0.45f, 0.95f));
            var wc = car.wheelContacts; float jolt = 0f, rest = Mathf.Max(200f, car.massKg * 2.45f);
            for (int i = 0; i < 4; i++) { if (wc[i].grounded && loadWas[i] > 0f) jolt = Mathf.Max(jolt, Mathf.Abs(wc[i].load - loadWas[i]) / rest); loadWas[i] = wc[i].load; }
            if (weight < 1 || !SoundTable.On || Time.time < shakeAt) return;
            shook = Mathf.Max(shook, jolt);
            if (shook > 0.22f && car.speedKmh > 10f)
            {
                var c = PackSounds.Pick("flap_shut");
                shakeAt = Time.time + 0.07f + 0.25f * ((Time.frameCount * 7 % 11) / 10f);
                if (c != null) Play(c, Mathf.Clamp(0.10f + 0.35f * shook, 0f, 0.4f) * mul);
            }
            shook = 0f;
        }

        void OnEnable() { if (car == null) car = GetComponent<CarController>(); if (car != null) car.Bottomed += Hit; }
        void OnDisable() { if (car != null) car.Bottomed -= Hit; }
        void Hit(float mps, int wheel) { hit = Mathf.Max(hit, mps); }

        void FixedUpdate()
        {
            if (!built || car == null || Held) return;   // (a replay moves the car without its springs)
            var wc = car.wheelContacts;
            if (!wc[0].grounded && !wc[1].grounded && !wc[2].grounded && !wc[3].grounded) air += Time.fixedDeltaTime;
            else { if (air > HopS && fall > LandFrom) hit = Mathf.Max(hit, fall); air = 0f; }
            fall = car.Body != null ? -Vector3.Dot(car.Body.linearVelocity, transform.up) : 0f;
        }

        /// <summary>A replay or the pause menu (its settings too) stands over the race: none of this is heard, nor
        /// <see cref="TrafficRoll"/>. (The pause also stops every one of the game's sources itself: AudioListener.pause.)
        /// Not the results: the flag does not take the wheel, the car is still driven and still heard.</summary>
        public static bool Held => RaceReplay.Playing || PauseMenu.IsOpen;

        void Update()
        {
            float dt = Time.deltaTime;
            if (car == null || dt <= 0f) return;
            bool brake = car.handbrakeInput;
            if (Held)
            {
                wasBrake = brake; strokes = CockpitInterior.WiperStrokes; hit = 0f;
                if (!built) return;
                Spatial(dt);
                gLow = Glide(gLow, 0f, dt); gHigh = Glide(gHigh, 0f, dt); gDirt = Glide(gDirt, 0f, dt);
                Put(low, gLow, low.pitch); Put(high, gHigh, high.pitch); Put(dirt, gDirt, dirt.pitch);
                if (boom != null) { gBoom = Glide(gBoom, 0f, dt); Put(boom, gBoom, boom.pitch); }
                return;
            }
            if (!PackSounds.Live)
            {
                wasBrake = brake; strokes = CockpitInterior.WiperStrokes; hit = 0f;
                if (built) { gLow = gHigh = gDirt = gBoom = 0f; low.volume = high.volume = dirt.volume = 0f; if (boom != null) boom.volume = 0f; }
                return;
            }
            if (!built) { Build(); wasBrake = brake; strokes = CockpitInterior.WiperStrokes; }
            Spatial(dt);
            float mul = AudioPrefs.Effects;
            bool seat = ear == EngineAudio.Ear.Cockpit, table = SoundTable.On;
            foot = Mathf.Lerp(foot, Mathf.Clamp01(car.throttleInput), 1f - Mathf.Exp(-dt / 0.35f));
            Walls();

            // what the wheels stand on
            float v = Mathf.Abs(car.speedKmh) / 3.6f, slide = 0f, spin = 0f, wet = 0f, snow = 0f;
            int road = 0, off = 0, hard = PavedGround.Wheels(car);
            var wc = car.wheelContacts;
            for (int i = 0; i < wc.Length; i++)
            {
                if (!wc[i].grounded) continue;
                bool white = wc[i].surface >= SurfaceKind.Slush && wc[i].surface != SurfaceKind.Ice;
                if (white) snow += 0.25f;
                if ((hard & 1 << i) != 0) { road++; wet += 0.25f * wc[i].wetT; }
                else { off++; slide = Mathf.Max(slide, wc[i].slide); spin = Mathf.Max(spin, wc[i].longSlide); }
            }
            snow = Mathf.Clamp01(snow); wet = Mathf.Clamp01(wet);
            if (v < 0.4f && slide < 1f) road = off = 0;

            float soft = Mathf.Lerp(1f, 0.45f, snow);
            float roadDb = RoadLevel(v), dirtDb = DirtLevel(Mathf.Max(v, slide * 0.8f)) + 3f * Mathf.Clamp01(slide / 6f);
            if (table)
            {
                float e = SoundTable.EngineNow;
                roadDb = SoundTable.Under(RoadLevel2(v) + SoundTable.ToDb(SoundTable.Gain(SoundTable.Src.Roll)), e, foot, SoundTable.Weight);
                dirtDb = SoundTable.Under(DirtLevel2(Mathf.Max(v, slide * 0.8f)) + 3f * Mathf.Clamp01(slide / 6f) + SoundTable.ToDb(SoundTable.Gain(SoundTable.Src.Dirt)), e, foot, SoundTable.Weight);
            }
            float roadT = road == 0 ? 0f : Lin(roadDb) * Mathf.Sqrt(road * 0.25f) * soft * Mathf.Lerp(1f, 0.75f, wet) * mul;
            float dirtT = off == 0 ? 0f : Lin(dirtDb) * Mathf.Sqrt(off * 0.25f) * soft * mul;
            float f = Fast(v);
            gLow = Glide(gLow, Mathf.Min(1f, roadT * Mathf.Cos(f * Mathf.PI * 0.5f) / Lin(LowIs)), dt);
            gHigh = Glide(gHigh, Mathf.Min(1f, roadT * Mathf.Sin(f * Mathf.PI * 0.5f) / Lin(HighIs)), dt);
            gDirt = Glide(gDirt, Mathf.Min(1f, dirtT / Lin(DirtIs)), dt);
            // in the seat the body carries it: lower
            float at = seat ? 0.88f : 1f;
            pRoll = Glide(pRoll, (0.78f + 0.5f * Mathf.Clamp01(v / 60f)) * at * Mathf.Lerp(1f, 0.88f, snow), dt);
            pDirt = Glide(pDirt, (0.80f + 0.35f * Mathf.Clamp01(v / 35f) + 0.12f * Mathf.Clamp01(slide / 8f)) * at, dt);
            Put(low, gLow, pRoll * 1.08f); Put(high, gHigh, pRoll * 0.96f); Put(dirt, gDirt, pDirt);

            Knocks(table ? SoundTable.Gain(SoundTable.Src.Knock) : seat ? 1f : 0.75f, mul, dt);
            Bare(table && seat ? SoundTable.Weight : 0, mul, dt);

            // a wheel spinning off the road: held for a moment, not a single skip
            spinning = spin > 2.5f && car.throttleInput > 0.3f ? spinning + dt : 0f;
            if (spinning > 0.08f && Time.time - stonesAt > 1.3f)
            {
                stonesAt = Time.time; Stones++;
                Play(PackSounds.Pick("stones"), Mathf.Lerp(0.35f, 0.9f, Mathf.InverseLerp(2.5f, 10f, spin)) * soft * mul * (table ? Mathf.Min(1.1f, SoundTable.Gain(SoundTable.Src.Stones)) : 1f));
            }

            // the lever: the hand's own noise, all but lost outside a running car
            if (brake != wasBrake && primed && Time.time - leverAt > 0.12f)
            {
                leverAt = Time.time; Levers++;
                Play(PackSounds.Of(cls, brake ? (v > 2f ? "pull" : "set") : "free"), (table ? SoundTable.Gain(SoundTable.Src.Lever) : seat ? 0.75f : 0.4f) * (brake ? 1f : table ? 0.8f : 0.7f) * mul);
            }
            wasBrake = brake; primed = true;

            // the wipers knock where they turn
            int n = CockpitInterior.WiperStrokes;
            if (n != strokes)
            {
                if ((seat || table && SoundTable.Gain(SoundTable.Src.Wipers) > 0.05f) && n == strokes + 1)
                {
                    var c = PackSounds.Pick("wipe");
                    if (c != null) { Wipes++; blades.pitch = Mathf.Clamp(c.length / Mathf.Max(0.3f, CockpitInterior.WiperStrokeS), 0.7f, 1.8f); AudioLoopStarter.PlayOneShot(blades, c, 0.6f * (table ? Mathf.Min(1.5f, SoundTable.Gain(SoundTable.Src.Wipers)) : 1f) * mul); }
                }
                strokes = n;
            }
        }

        /// <summary>One knock for the whole car, by the hardest hit since the last frame. A rough stretch wears the ear out,
        /// so each knock of a run is quieter than the one before.</summary>
        void Knocks(float view, float mul, float dt)
        {
            thumps = Mathf.Max(0f, thumps - 0.8f * dt);
            float r = hit; hit = 0f;
            if (r < KnockFrom || air > 0f || Time.time - thumpAt < KnockPause) return;
            thumpAt = Time.time; thumps += 1f; Thumps++; LastKnock = r;
            Play(PackSounds.Pick("thump"), Mathf.Lerp(0.2f, 0.85f, Mathf.InverseLerp(KnockFrom, KnockFull, r)) * view / (1f + 0.4f * Mathf.Max(0f, thumps - 2f)) * mul);
        }

        void Play(AudioClip c, float volume) { if (c != null && volume > 0.001f) AudioLoopStarter.PlayOneShot(shot, c, volume); }

        static float Glide(float now, float to, float dt) => Mathf.Lerp(now, to, 1f - Mathf.Exp(-dt / (to > now ? 0.06f : 0.12f)));

        static void Put(AudioSource s, float volume, float pitch)
        {
            // (as the wind: at nothing the loop runs on, silent, and is not touched)
            if (volume < 0.0005f) { if (s.volume != 0f) s.volume = 0f; return; }
            s.volume = volume; s.pitch = pitch;
        }
    }
}

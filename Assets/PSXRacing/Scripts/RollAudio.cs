using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: the tyres of the player's car on what they run over. The game had the squeal (<see cref="TireAudio"/>)
    /// and the wind and nothing between: a car rolling at 80 off the throttle was silent, and so was one on the grass.
    ///
    ///  - rolling: two loops of tarmac, a town's pace and a highway's, crossed over by speed; the level follows the
    ///    speed's logarithm as measured road noise does. In the seat it carries more than from behind. Dull in snow.
    ///  - off the road: earth and small stones, by how many wheels are out there; louder and higher when they slide;
    ///    a spinning wheel throws a handful.
    ///  - a kerb, a joint, a landing: the suspension takes it (the rise of the ground under a wheel, CarController).
    ///  - the handbrake lever: torn up at speed, tooth by tooth when it is parked, let down again.
    ///  - the wipers, in the seat, with the stroke the glass shows.
    ///
    /// Only the player's car, so a full grid gets no more voices (traffic has three of its own: <see cref="TrafficRoll"/>). Clips: <see cref="PackSounds"/>; without them this does
    /// nothing. No filter component (dead on some platforms): the crossing of the loops is the filter.
    /// </summary>
    public sealed class RollAudio : MonoBehaviour
    {
        public CarController car;
        AudioSource low, high, dirt, shot, blades;
        float gLow, gHigh, gDirt, pRoll = 1f, pDirt = 1f;
        string cls;
        bool built, wasBrake, primed;
        float leverAt = -9f, stonesAt = -9f, spinning;
        int strokes = -1;
        readonly float[] rise = new float[2];
        readonly float[] thumpAt = { -9f, -9f };
        readonly float[] air = new float[2];
        float fall;
        float thumps;

        /// <summary>For the checks: what has played since the scene loaded, and the levels now (before the player's volume).</summary>
        public static int Thumps, RoadThumps, Stones, Levers, Wipes;
        /// <summary>The hardest rise that knocked last (m/s).</summary>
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
        /// <summary>0 = the slow loop, 1 = the fast one: crossed between 45 and 120 km/h.</summary>
        public static float Fast(float mps) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.5f, 33f, mps));
        static float Lin(float db) => Mathf.Pow(10f, db * 0.05f);

        /// <summary>The share of the wheels on the ground that stand on the road (1 in the air): the squeal is the road's.</summary>
        public static float RoadShare(CarController.WheelContact[] wc)
        {
            int on = 0, all = 0;
            for (int i = 0; i < wc.Length; i++) if (wc[i].grounded) { all++; if (wc[i].onRoad) on++; }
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
            TrafficRoll.Ensure();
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
            EngineAudio.ApplyPlayerSpatial(blades, now, e, Near, Far, 0f);
        }

        // ---- each tick: the ground under the wheels -------------------------------------------------------------
        /// <summary>m/s: how fast the ground must come up under a wheel to be a knock (a 3 cm step), and the hardest.</summary>
        public const float KnockFrom = 1.5f, KnockFull = 6f;

        void OnEnable() { if (car == null) car = GetComponent<CarController>(); if (car != null) car.Bottomed += Landed; }
        void OnDisable() { if (car != null) car.Bottomed -= Landed; }
        void Landed(float mps, int wheel) { if (mps > 0.8f) rise[wheel < 2 ? 0 : 1] = Mathf.Max(rise[wheel < 2 ? 0 : 1], KnockFrom + mps * 1.5f); }

        void FixedUpdate()
        {
            if (!built || car == null || RaceReplay.Playing) return;   // (a replay moves the car without its springs)
            for (int i = 0; i < 4; i++) { float r = car.GroundRise(i); if (r > rise[i >> 1]) rise[i >> 1] = r; }
            // an axle that comes down again after a hop: by how fast it fell (one that hits its stops tells it itself: Landed)
            var wc = car.wheelContacts;
            for (int a = 0; a < 2; a++)
            {
                if (!wc[a * 2].grounded && !wc[a * 2 + 1].grounded) { air[a] += Time.fixedDeltaTime; continue; }
                if (air[a] > 0.15f && fall > 0.8f) rise[a] = Mathf.Max(rise[a], KnockFrom + fall);
                air[a] = 0f;
            }
            fall = car.Body != null ? -Vector3.Dot(car.Body.linearVelocity, transform.up) : 0f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (car == null || dt <= 0f) return;
            bool brake = car.handbrakeInput;
            if (!PackSounds.Live)
            {
                wasBrake = brake; strokes = CockpitInterior.WiperStrokes; rise[0] = rise[1] = 0f;
                if (built) { gLow = gHigh = gDirt = 0f; low.volume = high.volume = dirt.volume = 0f; }
                return;
            }
            if (!built) { Build(); wasBrake = brake; strokes = CockpitInterior.WiperStrokes; }
            Spatial(dt);
            float mul = AudioPrefs.Effects;
            bool seat = ear == EngineAudio.Ear.Cockpit;

            // what the wheels stand on
            float v = Mathf.Abs(car.speedKmh) / 3.6f, slide = 0f, spin = 0f, wet = 0f, snow = 0f;
            int road = 0, off = 0;
            var wc = car.wheelContacts;
            for (int i = 0; i < wc.Length; i++)
            {
                if (!wc[i].grounded) continue;
                bool white = wc[i].surface >= SurfaceKind.Slush && wc[i].surface != SurfaceKind.Ice;
                if (white) snow += 0.25f;
                if (wc[i].onRoad) { road++; wet += 0.25f * wc[i].wetT; }
                else { off++; slide = Mathf.Max(slide, wc[i].slide); spin = Mathf.Max(spin, wc[i].longSlide); }
            }
            snow = Mathf.Clamp01(snow); wet = Mathf.Clamp01(wet);
            if (v < 0.4f && slide < 1f) road = off = 0;

            float soft = Mathf.Lerp(1f, 0.45f, snow);
            float roadT = road == 0 ? 0f : Lin(RoadLevel(v)) * Mathf.Sqrt(road * 0.25f) * soft * Mathf.Lerp(1f, 0.75f, wet) * mul;
            float dirtT = off == 0 ? 0f : Lin(DirtLevel(Mathf.Max(v, slide * 0.8f)) + 3f * Mathf.Clamp01(slide / 6f)) * Mathf.Sqrt(off * 0.25f) * soft * mul;
            float f = Fast(v);
            gLow = Glide(gLow, Mathf.Min(1f, roadT * Mathf.Cos(f * Mathf.PI * 0.5f) / Lin(LowIs)), dt);
            gHigh = Glide(gHigh, Mathf.Min(1f, roadT * Mathf.Sin(f * Mathf.PI * 0.5f) / Lin(HighIs)), dt);
            gDirt = Glide(gDirt, Mathf.Min(1f, dirtT / Lin(DirtIs)), dt);
            // in the seat the body carries it: lower
            float at = seat ? 0.88f : 1f;
            pRoll = Glide(pRoll, (0.78f + 0.5f * Mathf.Clamp01(v / 60f)) * at * Mathf.Lerp(1f, 0.88f, snow), dt);
            pDirt = Glide(pDirt, (0.80f + 0.35f * Mathf.Clamp01(v / 35f) + 0.12f * Mathf.Clamp01(slide / 8f)) * at, dt);
            Put(low, gLow, pRoll * 1.08f); Put(high, gHigh, pRoll * 0.96f); Put(dirt, gDirt, pDirt);

            Knocks(v, off > road, seat, mul, dt);

            // a wheel spinning off the road: held for a moment, not a single skip
            spinning = spin > 2.5f && car.throttleInput > 0.3f ? spinning + dt : 0f;
            if (spinning > 0.08f && Time.time - stonesAt > 1.3f)
            {
                stonesAt = Time.time; Stones++;
                Play(PackSounds.Pick("stones"), Mathf.Lerp(0.35f, 0.9f, Mathf.InverseLerp(2.5f, 10f, spin)) * soft * mul);
            }

            // the lever: the hand's own noise, all but lost outside a running car
            if (brake != wasBrake && primed && Time.time - leverAt > 0.12f)
            {
                leverAt = Time.time; Levers++;
                Play(PackSounds.Of(cls, brake ? (v > 2f ? "pull" : "set") : "free"), (seat ? 0.75f : 0.4f) * (brake ? 1f : 0.7f) * mul);
            }
            wasBrake = brake; primed = true;

            // the wipers knock where they turn
            int n = CockpitInterior.WiperStrokes;
            if (n != strokes)
            {
                if (seat && n == strokes + 1)
                {
                    var c = PackSounds.Pick("wipe");
                    if (c != null) { Wipes++; blades.pitch = Mathf.Clamp(c.length / Mathf.Max(0.3f, CockpitInterior.WiperStrokeS), 0.7f, 1.8f); AudioLoopStarter.PlayOneShot(blades, c, 0.6f * mul); }
                }
                strokes = n;
            }
        }

        /// <summary>One knock an axle, by the hardest rise since the last frame. A rough stretch wears the ear out, so
        /// each knock of a run is quieter than the one before; off the road, where every metre is a bump, the car knocks
        /// as a whole and at most three times a second (the first check: 42 knocks in four seconds of a field).</summary>
        void Knocks(float v, bool field, bool seat, float mul, float dt)
        {
            thumps = Mathf.Max(0f, thumps - 1.2f * dt);
            for (int a = 0; a < 2; a++)
            {
                float r = rise[a]; rise[a] = 0f;
                if (r < KnockFrom || v < 1.5f || Time.time - (field ? Mathf.Max(thumpAt[0], thumpAt[1]) : thumpAt[a]) < (field ? 0.33f : 0.11f)) continue;
                thumpAt[a] = Time.time; thumps += 1f; Thumps++; LastKnock = r; if (!field) RoadThumps++;
                float k = Mathf.InverseLerp(KnockFrom, KnockFull, r);
                Play(PackSounds.Pick("thump"), Mathf.Lerp(0.14f, 0.85f, k) * (seat ? 1f : 0.75f) / (1f + 0.4f * Mathf.Max(0f, thumps - 3f)) * mul);
            }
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

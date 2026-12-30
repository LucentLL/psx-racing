using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUND MIX 2 (12-25): HOW LOUD EACH SOUND IS FROM EACH CAMERA, in one place. The owner on PC141: the tyres' roll and the
    /// grass drowned the engine, and the exhaust was louder from the hood than from right behind the car.
    ///
    /// Both came from one ear for every camera outside the seat: chase, close, roof, hood, bumper and top down heard the
    /// same exhaust, and the hood the full intake on top. Here every camera has its own column, every sound its row, in
    /// decibels against what the sound's own code gives (that is the close chase camera's level, 0 in most rows):
    ///   the exhaust is at the tailpipe: loudest right behind the car, behind the listener's back from the hood
    ///   the intake and the engine are at the front: they lead from the hood and the bumper
    ///   the tyres are loudest from the bumper and right behind the car
    ///   in the seat all that is outside is lower and dull (<see cref="CabinCut"/>), the levers are close
    ///   a replay's lens and the other cars go by the real distance: no more than small corrections here.
    /// A gutted car has a column of its own for the seat (<see cref="Gut"/>).
    ///
    /// And one rule over it: with the foot down the road and the ground stay <see cref="UnderThrottle"/> dB below the
    /// engine and exhaust, whatever engine the car has; off the throttle they may come forward.
    /// </summary>
    public static class SoundTable
    {
        /// <summary>LAB row "soundmix2" (live). Off = PC141's mix.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SOUNDMIX2") != "0";

        public enum Src { Engine, Exhaust, Intake, Turbo, Screech, Roll, Dirt, Stones, Knock, Lever, Wind, Wipers, Rain, Crash, Others, COUNT }
        public enum Place { Cockpit, Hood, Bumper, Roof, Close, Chase, Top, World, COUNT }

        const float No = -80f;
        /// <summary>THE TABLE, dB.</summary>
        static readonly float[] Db =
        {
            //               COCKPIT  HOOD  BUMPER  ROOF   CLOSE  CHASE   TOP   WORLD (a replay's lens, on foot: by distance)
            /* Engine  */      1.0f,  -3.0f, -3.0f, -2.5f, -0.5f, -1.0f, -1.5f,  0.0f,
            /* Exhaust */      0.0f, -12.0f,-12.0f, -3.0f,  4.0f,  2.5f,  0.0f,  2.0f,
            /* Intake  */      0.0f,   5.0f,  3.0f, -8.0f,-14.0f,-17.0f,-14.0f,  0.0f,
            /* Turbo   */     -2.0f,   1.0f,  0.0f, -2.0f, -1.0f, -3.0f, -3.0f,  0.0f,
            /* Screech */     -3.0f,  -3.0f,  1.0f, -3.0f,  0.0f, -2.0f, -3.0f,  0.0f,
            /* Roll    */     -1.0f,  -2.0f,  2.0f, -2.0f,  0.0f, -3.0f, -4.0f,  0.0f,
            /* Dirt    */     -1.0f,  -2.0f,  2.0f, -2.0f,  0.0f, -3.0f, -4.0f,  0.0f,
            /* Stones  */     -3.0f,  -3.0f,  1.0f, -3.0f,  0.0f, -2.0f, -4.0f,  0.0f,
            /* Knock   */      0.0f,  -2.0f,  0.0f, -3.0f, -2.5f, -4.0f, -6.0f, -2.5f,
            /* Lever   */      0.0f, -14.0f,-18.0f,-14.0f,-13.0f,-17.0f,-20.0f,-16.0f,
            /* Wind    */     -1.0f,   2.0f,  0.0f,  2.0f, -2.0f, -4.0f, -6.0f,  0.0f,
            /* Wipers  */      0.0f, -12.0f,    No, -14.0f,    No,    No,    No,    No,
            /* Rain    */      0.0f,   0.0f,  0.0f,  0.0f,  0.0f,  0.0f,  0.0f,  0.0f,
            /* Crash   */     -1.0f,   0.0f,  0.0f,  0.0f,  0.0f, -1.0f, -2.0f,  0.0f,
            /* Others  */     -5.0f,   0.0f,  0.0f,  0.0f,  0.0f, -1.0f, -2.0f,  0.0f,
        };

        /// <summary>
        /// THE TIRES IN A CORNER, dB on top of their row (measured in the running game, 12-25: a hard corner on the gas was no
        /// louder than PC141 from the hood and quieter in the seat, and his first remark was that the screech is under used).
        /// For a tyre that scrubs, slides or spins in a corner. Not for a locked wheel, not straight ahead, not while the
        /// handbrake is pulled: those were loud enough (<see cref="CornerUp"/>). A replay's lens goes by its distance.
        /// </summary>
        static readonly float[] Corner =
        {
            // COCKPIT  HOOD  BUMPER  ROOF   CLOSE  CHASE   TOP   WORLD
                 3.6f,  3.0f,  1.0f,  3.0f,  2.2f,  3.0f,  3.0f,  0.0f,
        };
        /// <summary>Off = the tires as in PC142 (only the play check asks for it, to hear both in the same corner).</summary>
        public static bool CornerOn = true;
        /// <summary>dB on top: turn 0..1 how much of a corner this is, hand 0..1 the handbrake.</summary>
        public static float CornerUp(Place p, float turn, float hand) => CornerOn ? Corner[(int)p] * Mathf.Clamp01(turn) * (1f - Mathf.Clamp01(hand)) : 0f;

        /// <summary>In the seat: above this many hertz the steel, the glass and the carpet keep it out (0 = nothing to do: it is
        /// inside, or, like the engine and the rain, recorded in there). The sounds that use it: <see cref="Muffle"/>.</summary>
        static readonly float[] CabinCut = { 0f, 0f, 0f, 0f, 1900f, 1100f, 1500f, 2400f, 0f, 0f, 2600f, 0f, 0f, 0f, 2200f };

        /// <summary>
        /// THE GUTTED INTERIOR (the owner, 12-25), dB on top in the seat, by what the weight reduction took out
        /// (LifeSim/Upgrades: car.upWeight): 1 the carpets and the sound deadening, 2 light wheels (nothing in here),
        /// 3 thin glass, 4 carbon panels. Each on top of the others (life151: any choice of them, CarTune.WeightMask).
        /// </summary>
        static readonly float[] Gut =
        {
            //              1 STRIPPED  3 GLASS  4 PANELS
            /* Engine  */      -1.0f,     0.0f,    0.0f,
            /* Exhaust */       5.0f,     0.0f,    1.0f,
            /* Intake  */       1.0f,     0.0f,    0.5f,
            /* Turbo   */       4.0f,     0.0f,    2.0f,
            /* Screech */       3.0f,     0.5f,    1.0f,
            /* Roll    */       5.0f,     0.0f,    2.0f,
            /* Dirt    */       5.0f,     0.0f,    2.0f,
            /* Stones  */       6.0f,     0.0f,    2.0f,
            /* Knock   */       3.0f,     0.0f,    1.5f,
            /* Lever   */       0.0f,     0.0f,    0.0f,
            /* Wind    */       5.0f,     2.0f,    2.0f,
            /* Wipers  */       2.0f,     1.0f,    0.0f,
            /* Rain    */       5.0f,     2.0f,    2.0f,
            /* Crash   */       2.0f,     0.0f,    1.0f,
            /* Others  */       4.0f,     2.0f,    2.0f,
        };
        /// <summary>...and how much brighter: the cut-off times this.</summary>
        static readonly float[] GutCut = { 2.2f, 1.25f, 1.25f };

        /// <summary>Is this weight job done (0 the interior, 1 wheels, 2 glass, 3 panels)?</summary>
        static bool Out(int weight, int job) => (CarTune.WeightMask(weight) & 1 << job) != 0;

        /// <summary>The level of a sound from a place, dB, in a car with this weight number (OwnedCar.upWeight).</summary>
        public static float Level(Src s, Place p, int weight)
        {
            float db = Db[(int)s * (int)Place.COUNT + (int)p];
            if (p == Place.Cockpit && weight > 0)
                db += (Out(weight, 0) ? Gut[(int)s * 3] : 0f) + (Out(weight, 2) ? Gut[(int)s * 3 + 1] : 0f) + (Out(weight, 3) ? Gut[(int)s * 3 + 2] : 0f);
            return db;
        }

        /// <summary>Nothing above this is let through, Hz (<see cref="Open"/> = all of it).</summary>
        public static float CutOff(Src s, Place p, int weight)
        {
            float hz = p == Place.Cockpit ? CabinCut[(int)s] : 0f;
            if (hz <= 0f) return Open;
            if (Out(weight, 0)) hz *= GutCut[0];
            if (Out(weight, 2)) hz *= GutCut[1];
            if (Out(weight, 3)) hz *= GutCut[2];
            return Mathf.Min(hz, Open);
        }
        public const float Open = 20000f;

        // ---- the rule of the road and the engine ----------------------------------------------------------------
        /// <summary>dB the road and the ground stay below engine and exhaust: with the foot down, and off the throttle.</summary>
        public const float UnderThrottle = 11f, UnderCoast = 3f, UnderBare = 8f, Quietest = -26f;
        /// <summary>A level (LUFS, table included) held under the engine's (a gutted cabin lets it come closer). A dead or
        /// barely turning engine does not silence the road: it counts as <see cref="Quietest"/> at least.</summary>
        public static float Under(float level, float engine, float throttle, int weight) =>
            Mathf.Min(level, Mathf.Max(engine, Quietest) - Mathf.Lerp(UnderCoast, Out(weight, 0) ? UnderBare : UnderThrottle, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.35f, throttle))));

        /// <summary>How loud a family's recordings are, LUFS: outside and in the seat (measured from the files, the mean of
        /// the takes with the foot down). With the volumes the engine plays them at this tells how loud it is now.</summary>
        public static float TakesAre(string family, bool inside)
        {
            for (int i = 0; i < Families.Length; i++) if (Families[i] == family) return inside ? TakesIn[i] : TakesOut[i];
            return inside ? -6.3f : -5.7f;
        }
        static readonly string[] Families = { "boxer_german", "boxer_japanese_1", "boxer_japanese_2", "i4_german_1", "i4_german_2", "i4_german_3", "i4_japanese_1", "i4_japanese_2", "i4_serbian", "i6_german", "i6_german_free", "i6_german_sport_1", "i6_japanese_1", "i6_japanese_2", "rotary_4_rotor", "rotary_x8_1", "v10_german", "v12_british", "v12_italian", "v6_japanese_1", "v6_japanese_2", "v8_american_classic_1", "v8_american_classic_2", "v8_american_modern_1", "v8_american_modern_2", "v8_formula", "v8_german_sport_2" };
        static readonly float[] TakesOut = { -2.2f, -5.6f, -7.3f, -6.4f, -4.5f, -7.6f, -6.9f, -8.1f, -8.5f, -7.2f, -4.6f, -7.6f, -4.6f, -5.4f, -4.1f, -5.4f, -2.6f, -1.3f, -1.7f, -6.5f, -7.7f, -10.3f, -10.9f, -6.6f, -8.2f, -2.3f, -6.6f };
        static readonly float[] TakesIn = { -5.7f, -6.6f, -6.3f, -5.1f, -6.5f, -5.9f, -7.9f, -6.4f, -6.7f, -5.6f, -6.2f, -7.2f, -7.5f, -5.4f, -7.3f, -5.5f, -7.0f, -6.1f, -8.0f, -6.1f, -5.7f, -6.9f, -7.4f, -6.7f, -7.5f, -5.3f, -5.6f };

        // ---- now ------------------------------------------------------------------------------------------------
        static readonly float[] gain = new float[(int)Src.COUNT], cut = new float[(int)Src.COUNT];
        static int at = -1;
        static CarController mine;
        static Place place = Place.World;
        static int weight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { at = -1; mine = null; EngineNow = -30f; }

        /// <summary>The player's own car (its sounds say so).</summary>
        public static void Mine(CarController c) { if (c != mine) { mine = c; at = -1; } }

        /// <summary>The engine and exhaust of the player's car as they are heard now, LUFS, before his ENGINE volume
        /// (<see cref="EngineAudio"/> says it every frame).</summary>
        public static float EngineNow = -30f;

        public static Place Now { get { Tick(); return place; } }
        /// <summary>The weight number the seat hears (0 outside the seat, and for a car without one).</summary>
        public static int Weight { get { Tick(); return weight; } }
        /// <summary>How bare the cabin is: 0 carpets in, 1 stripped, 4 stripped and carbon panels.</summary>
        public static int Bare { get { Tick(); return !Out(weight, 0) ? 0 : Out(weight, 3) ? 4 : 1; } }
        /// <summary>A sound's gain from where the listener is (a camera change is eased over).</summary>
        public static float Gain(Src s) { Tick(); return gain[(int)s]; }

        public static Place PlaceOf(CarController car)
        {
            var e = car != null ? EngineAudio.EarFor(car) : EngineAudio.Ear.Outside;
            if (e == EngineAudio.Ear.Outside) return Place.World;
            switch (ChaseCamera.Current)
            {
                case ChaseCamera.View.Cockpit: return Place.Cockpit;
                case ChaseCamera.View.Hood: return Place.Hood;
                case ChaseCamera.View.Bumper: return Place.Bumper;
                case ChaseCamera.View.Roof: return Place.Roof;
                case ChaseCamera.View.Close: return Place.Close;
                case ChaseCamera.View.TopDown: return Place.Top;
                default: return Place.Chase;
            }
        }

        static void Tick()
        {
            int f = Time.frameCount;
            if (f == at) return;
            bool first = at < 0;
            at = f;
            place = PlaceOf(mine);
            // (what this car was built with, from CarController.ApplySpec: a borrowed, a test or a quick race's car has its own)
            weight = place == Place.Cockpit ? Mathf.Max(0, mine.activeTune.weight) : 0;
            float k = first ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.07f);
            for (int i = 0; i < gain.Length; i++)
            {
                gain[i] += (Lin(Level((Src)i, place, weight)) - gain[i]) * k;
                float to = CutOff((Src)i, place, weight);
                cut[i] = first ? to : cut[i] * Mathf.Pow(to / cut[i], k);
            }
        }

        /// <summary>The cabin's walls between a source outside and the seat: the engine's own low pass on the source, made when it is
        /// first needed and off outside the seat.</summary>
        public static void Muffle(AudioSource s, ref AudioLowPassFilter f, Src k)
        {
            if (s == null) return;
            float hz = Open;
            if (On) { Tick(); hz = cut[(int)k]; }
            if (hz > Open * 0.97f) { if (f != null && f.enabled) f.enabled = false; return; }
            if (f == null) { f = s.gameObject.AddComponent<AudioLowPassFilter>(); f.lowpassResonanceQ = 0.8f; }
            if (!f.enabled) f.enabled = true;
            if (Mathf.Abs(f.cutoffFrequency - hz) > 2f) f.cutoffFrequency = hz;
        }

        public static float Lin(float db) => db <= -79f ? 0f : Mathf.Pow(10f, db * 0.05f);
        public static float ToDb(float lin) => 20f * Mathf.Log10(Mathf.Max(lin, 1e-4f));
    }
}

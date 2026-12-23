using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE SNOW ON THE CARS (snowcar-1222; the owner, PC136, slide 2, a Charger on the Parkway in the snow: "Snow on
    /// car and snow sliding over car both look very bad. Need to be updated like rain was to smaller, more
    /// realistic"). LAB row "carsnow" (Cars), live; PSX_CARSNOW=0: the old look. PSXCarSnow.cginc draws it (paint and
    /// glass from outside), PSX/CabinGlass the same snow from the seat.
    ///
    /// THE CAUSE. The rain went to real drops on 11-23; the snow stayed as first drawn: flat white discs of 1.2 to
    /// 2.9 cm, the same on every panel, that never melted, and straight white runners 7 cm wide and 2 m long. And
    /// there was one number for all cars, 0 to 1 in the 40 s after the scene loads, whatever the car did.
    ///
    /// NOW each car carries its own snow (<see cref="State"/>, ticked by CarLights beside its wind):
    ///   it SETTLES while it snows, a standing car in about five minutes from bare to covered;
    ///   the WIND takes it, more the faster the car goes: about a fifth of a cover left at 50 km/h, a trace at 130;
    ///   over freezing it MELTS, and the engine's HEAT clears the bonnet from its middle (the player's car by its own
    ///   coolant, the others by the time their engine runs; a car nobody sits in cools).
    /// A racer starts lightly dusted, traffic somewhere between a swept car and one that stood outside, a car in a
    /// room starts bare. Road spray and salt can join as one more term of the same state (dirt is not drawn yet).
    /// </summary>
    public static class CarSnow
    {
        static readonly int Id = Shader.PropertyToID("_PSXCarSnow"), TexId = Shader.PropertyToID("_PSXCarSnowTex");
        public static readonly int StateId = Shader.PropertyToID("_PSXCarSnowS"), GlassId = Shader.PropertyToID("_PSXCarSnowG");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_CARSNOW") != "0";

        /// <summary>The row's default: NEW.</summary>
        public static bool Default => true;
        public static bool On { get => on; set { on = value; Push(fallNow); } }

        /// <summary>Per second: what lands on a standing car (bare to covered in 300 s), and what the wind takes.</summary>
        public const float BuildPerS = 1f / 300f;
        /// <summary>The settled share a car keeps at 50 and at 130 km/h in steady snow (Blow).</summary>
        public const float Keep50 = 0.22f, Keep130 = 0.06f;
        /// <summary>Melt per second and degree over freezing.</summary>
        public const float MeltPerDeg = 1f / 1500f;
        /// <summary>The settled level of a car nobody ticks (a parked shell with no CarLights).</summary>
        public const float ParkedLevel = 0.85f;
        /// <summary>Seconds the falling snow takes to start and stop landing (into a tunnel, out of it).</summary>
        const float FallEase = 4f;

        static Texture2D tex;
        static float fallNow;
        static int fallFrame = -1;

        /// <summary>How hard it is landing now, 0..1 (0 under a roof): the last <see cref="Tick"/>'s.</summary>
        public static float Fall => fallNow;
        /// <summary>Is there snow to draw on cars at all (it is snowing here)?</summary>
        public static bool Active => on && WeatherFx.Snowing;

        /// <summary>Share of the settled snow the wind takes a second at this speed: nothing at rest, what holds
        /// <see cref="Keep50"/> and <see cref="Keep130"/> in balance with the snowfall at those speeds.</summary>
        public static float Blow(float mps)
        {
            float a = BuildPerS / Keep50, b = BuildPerS / Keep130;
            float k = mps <= 13.9f ? a * Mathf.Pow(Mathf.Max(0f, mps) / 13.9f, 1.5f) : Mathf.LerpUnclamped(a, b, (mps - 13.9f) / 22.2f);
            return Mathf.Min(k, b * 1.8f);
        }

        /// <summary>(snowcar2-1222) LAB "carsnowlamp": at night the car's snow takes the colour of the street lamps, as the
        /// street does. Read with the globals, so live.</summary>
        public static bool LampTint = EnvOr("PSX_CARSNOW_LAMP", LampTintDefault);
        public const bool LampTintDefault = false;   // (ON once the game's own pictures of a PC138 candidate show it)
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>One car's snow and heat.</summary>
        public struct State
        {
            /// <summary>What has settled, 0 bare .. 1 covered; the engine's heat under the bonnet, 0..1.</summary>
            public float level, heat;
            public bool started;

            public void Start(float level0, float heat0) { level = Mathf.Clamp01(level0); heat = Mathf.Clamp01(heat0); started = true; }

            /// <summary><paramref name="fall"/> 0..1 landing on this car now, <paramref name="heatNow"/> where its engine's
            /// heat is going (below 0: the engine is off, it cools).</summary>
            public void Tick(float dt, float fall, float mps, float airC, float heatNow)
            {
                dt = Mathf.Clamp(dt, 0f, 1f);
                float take = Blow(mps) + Mathf.Max(0f, airC) * MeltPerDeg;
                level = Mathf.Clamp01(level + dt * (BuildPerS * fall * (1f - 0.4f * level) - take * level));
                heat = heatNow >= 0f ? Mathf.MoveTowards(heat, Mathf.Clamp01(heatNow), dt / 90f)
                                     : Mathf.MoveTowards(heat, 0f, dt / 600f);
            }
        }

        /// <summary>Once a frame (CarLights): the snowfall over this scene, eased, and the globals.</summary>
        public static void Tick()
        {
            if (fallFrame == Time.frameCount) return;
            fallFrame = Time.frameCount;
            float want = Active && !WeatherFx.Covered ? FallOf(Seasons.Now.precipRate) : 0f;
            fallNow = Mathf.MoveTowards(fallNow, want, Time.deltaTime / FallEase);
            Push(fallNow);
        }

        /// <summary>The weather's precipRate as the shader's landing rate: light snow is still snow.</summary>
        public static float FallOf(float precipRate) => Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(precipRate));

        /// <summary>The globals for a snowfall of <paramref name="fall"/> (the tools call it themselves).</summary>
        public static void Push(float fall)
        {
            fallNow = fall;
            if (on && (fall > 0f || WeatherFx.Snowing) && tex == null)
            {
                tex = Resources.Load<Texture2D>("CarSnow/CarSnowField");
                if (tex != null) Shader.SetGlobalTexture(TexId, tex);
            }
            bool have = on && tex != null;
            Shader.SetGlobalVector(Id, new Vector4(have ? LampTint ? 2f : 1f : 0f, fall, WeatherFx.InRoom ? 0f : ParkedLevel, PlatformProfile.PC ? 1f : 0f));
        }

        /// <summary>Tools: the texture bound again after a domain or scene change.</summary>
        public static void Rebind() { tex = null; Push(fallNow); }

        /// <summary>
        /// Where a shell's bonnet and windscreen are in its MESH's frame (metres, as PSX/CarPaint's bpos): xyz the
        /// windscreen (its width, + when the mesh's nose is +z; its foot's height; its foot along), w the middle of
        /// the panel over the engine, along. Off the baker's cowl; a shell with none gets a guess off its wheelbase.
        /// </summary>
        public static Vector4 ShellOf(CarModelDef def, Vector3 scale, string enginePos)
        {
            if (def == null) return new Vector4(0f, 0.9f, 0.5f, 1.2f);
            var inv = Quaternion.Inverse(Quaternion.Euler(0f, def.bodyYaw, 0f));
            var off = new Vector3(0f, def.bodyYOffset, def.bodyZOffset);
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float cowlZ = Mathf.Abs(def.cowlZ) > 0.01f ? def.cowlZ : def.wheelbase * 0.22f;
            Vector3 foot = Vector3.Scale(inv * (new Vector3(0f, def.cowlY, cowlZ) - off), scale);
            float z = enginePos == "M" ? -def.wheelbase * 0.5f + 0.35f
                    : enginePos == "R" ? -def.wheelbase * 0.5f - 0.45f
                    : Mathf.Lerp(cowlZ, Mathf.Max(def.noseZ, cowlZ + 0.8f), 0.50f);
            Vector3 mid = Vector3.Scale(inv * (new Vector3(0f, def.cowlY, z) - off), scale);
            float width = (def.lowerBodyWidth > 1f ? def.lowerBodyWidth : def.trackWidth + 0.18f) * 0.80f * scale.x;
            float sgn = (inv * Vector3.forward).z >= 0f ? 1f : -1f;
            return new Vector4(width * sgn, foot.y, foot.z, mid.z);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { tex = null; fallNow = 0f; fallFrame = -1; Shader.SetGlobalVector(Id, Vector4.zero); }
    }
}

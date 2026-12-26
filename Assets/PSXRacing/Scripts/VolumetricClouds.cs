using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE VOLUMETRIC CLOUDS' runtime half (2026-10-25; the owner, of the
    /// dynamic sky: "Those clouds need to be overhauled because they look
    /// strange and too repetitive" - he chose real volumetric clouds). The
    /// picture is Shaders/PSXVolClouds.cginc; this keeps its DOME MAP full:
    ///
    ///   * ONCE: the noise (Resources/Clouds/*.bytes, made by
    ///     tools/sky/gen_cloud_noise.py) into a 128^3 and a 64^3 Texture3D and
    ///     a 256^2 weather map; two 2048 x 512 half-float maps and a compact
    ///     512 x 128 target.
    ///   * ON THE HOUR / THE WEATHER (<see cref="Configure"/>, from
    ///     DynamicSky.Apply): the day's clouds out of Seasons.Now's SKY layer -
    ///     clear = a few small fair-weather cumulus or none, and some days
    ///     cirrus; partly cloudy = broken cumulus, towering on some days;
    ///     overcast = a full grey deck; storm = a thick dark deck with towers
    ///     in it - varied day to day by a hash of the date, and the wind.
    ///   * EVERY FRAME (<see cref="Tick"/>, DynamicSky's driver): one Blit
    ///     marches one map texel in every 4 x 4 block, one Blit reprojects
    ///     the rest by the eye's move and the wind. No camera, no readback, no
    ///     allocation: a handful of SetVector calls on the CPU.
    ///
    /// Phones (and a GPU without 3D textures or half-float targets) keep the
    /// old puffs: <see cref="Wanted"/>.
    /// </summary>
    public static class VolumetricClouds
    {
        public const int MapW = 2048, MapH = 512;
        /// <summary>The share of a fresh march a texel keeps (after the first
        /// turn): PSXVolClouds.shader's resolve.</summary>
        const float HistoryBlend = 0.2f;
        public const string ShaderName = "Hidden/PSX/VolClouds";
        /// <summary>View steps a march takes (the shader's VOL_MAX_STEPS caps it).</summary>
        public const int Steps = 48;
        /// <summary>The 4 x 4 Bayer order: the texel of each block marched on
        /// frame k. Successive frames land far apart in the block.</summary>
        static readonly Vector2Int[] Order =
        {
            new Vector2Int(0, 0), new Vector2Int(2, 2), new Vector2Int(2, 0), new Vector2Int(0, 2),
            new Vector2Int(1, 1), new Vector2Int(3, 3), new Vector2Int(3, 1), new Vector2Int(1, 3),
            new Vector2Int(1, 0), new Vector2Int(3, 2), new Vector2Int(3, 0), new Vector2Int(1, 2),
            new Vector2Int(0, 1), new Vector2Int(2, 3), new Vector2Int(2, 1), new Vector2Int(0, 3),
        };
        /// <summary>How fast the cloud shapes climb through their noise (m/s):
        /// the slow boil of a growing cumulus.</summary>
        const float RiseSpeed = 0.7f;

        /// <summary>Tools and the perf probe's A/B: force on (true) or off
        /// (false, the old puffs). Null = <see cref="Wanted"/>'s own answer.</summary>
        public static bool? Override;

        /// <summary>Desktop, unless PSX_VOLCLOUDS=0 says otherwise.</summary>
        public static bool Wanted
        {
            get
            {
                if (Override.HasValue) return Override.Value;
                string e = System.Environment.GetEnvironmentVariable("PSX_VOLCLOUDS");
                if (e == "0") return false;
                if (e == "1") return true;
                return !Application.isMobilePlatform;
            }
        }

        /// <summary>The volumetric clouds are what the dynamic sky draws now.</summary>
        public static bool Active { get; private set; }

        /// <summary>The perf probe's A/B: true freezes the map (no march, no
        /// reproject) so the two Blits' GPU cost can be told apart.</summary>
        public static bool Paused;

        /// <summary>The perf probe's: the CPU this costs, accumulated.</summary>
        public static double TickMsTotal;
        public static int TickCount;

        /// <summary>
        /// (eyes 12-21, LAB "cloudedge") A CUMULUS WITH A REAL EDGE: the erosion the map is too coarse for, done per screen pixel
        /// where the sky is drawn (PSXVolClouds.cginc VolFine). Eight 3D fetches on the sky's cloudy pixels, nothing on the clear
        /// ones, no pass, no memory (the noise is the march's own). OLD until seen in the game. PSX_CLOUDEDGE=1 / 0.
        /// </summary>
        public static bool FineEdges { get => fineEdges; set { fineEdges = value; PushFine(); } }
        static bool fineEdges = System.Environment.GetEnvironmentVariable("PSX_CLOUDEDGE") == "1";
        static readonly int idFine = Shader.PropertyToID("_PSXVolFine"), idFineTex = Shader.PropertyToID("_PSXVolFineTex"), idDrift = Shader.PropertyToID("_PSXVolDrift");
        /// <summary>Does a heap have the fine edge now? By its row, or because the white heaps bring theirs (the row "cloudedge" is OFF
        /// for a new player). Everything the edge needs asks this: in PC143 its anchor asked the row alone, and stood.</summary>
        static bool Edged => fineEdges || calm && white;
        static void PushFine()
        {
            bool go = Edged && detail != null;
            if (go) Shader.SetGlobalTexture(idFineTex, detail);
            // 26 tiles a unit: billows of 0.55, 0.28 and 0.14 degrees; 0.243 and 0.765 are the noise's own 4th and 96th percentiles
            // (twice as large on a rim that thins out: small ones drew a lace of dots on it)
            Shader.SetGlobalVector(idFine, go ? new Vector4(1f, calm && white ? 11.7f : 26f, 0.243f, 0.765f) : Vector4.zero);
        }

        /// <summary>
        /// (clouds-1224, LAB "cloudcalm") CLOUDS THAT STAND. The owner, 12-24: "Clouds are too...detailed? I see individual shadows
        /// and clouds actively bubbling. It is rare to see on real clouds, and much slower/subtler." A heap drifts as one
        /// piece and changes over a quarter of an hour (PSXVolClouds.cginc VOL_CALM says what boiled). PSX_CLOUDCALM=0 / 1.
        /// </summary>
        public const bool CalmDefault = true;   // seen in the game 12-25
        public static bool Calm { get => calm; set { if (calm == value) return; calm = value; PushCalm(); PushFine(); reset = true; } }
        static bool calm = System.Environment.GetEnvironmentVariable("PSX_CLOUDCALM") is string c && c.Length > 0 ? c == "1" : CalmDefault;
        /// <summary>How fast a calm cloud climbs through its noise (m/s).</summary>
        static float CalmRise = 0.035f;
        /// <summary>How far a cloud's body, and the billows cut out of it, have slid over its field (x, z) and climbed (y), m. Today's
        /// look: the body goes 1.06 and the billows 1.12 times the wind and climb at 0.7 and 1.1 m/s. A calm cloud: CalmSlide of that.</summary>
        static Vector3 body, bits;
        static float CalmSlide = 0.05f;
        /// <summary>THE CLOUDS PASS SLOWLY. The base is 1.3 km up: at 100 mph, and in a fresh wind, even a cloud that never changed rolled
        /// past, its lumps covering and uncovering each other - 3.4 of the 4.1 levels a patch of sky changed in ten seconds (12-25, with
        /// evolution, edge and filter each measured alone). The field goes along with most of the car's way: CalmPass is the share of
        /// it that is seen, CalmWind the share of the wind. Under a shower's cloud all of it is, faded in over ten seconds: its rain
        /// stands on the ground.</summary>
        static float CalmPass = 0.25f, CalmWind = 0.25f;
        /// <summary>CalmWarp: how far (m) the billows push the place where the body is read: its finest layer is regular in places and
        /// stood there as ribs once the grain was gone. CalmMelt: how much of that finest layer is melted together (mips): 0.7 with a
        /// push of 200 m breaks the ribs and keeps today's lumps and outline; 1.5 and a fade of the lone puffs made balloons
        /// (seen in the game, 12-25). Moving the light's samples from turn to turn changed nothing.</summary>
        static float CalmWarp = 200f, CalmMelt = 0.7f;
        /// <summary>0: every lump of a heap throws its own shade, as today (his "individual shadows"); 1: a heap has one.</summary>
        static float CalmShade = 0.5f;
        static readonly int idShade = Shader.PropertyToID("_PSXVolShade");
        static Vector2 carry, anchor, hung; static float pass = -1f;   // -1: not hung on the car yet
        static readonly int idCells = Shader.PropertyToID("_PSXVolCells");
        /// <summary>The wind's way and what the field goes along with the car, for an eye there (m). No state but the anchor: a replay's
        /// jump back finds the same sky.</summary>
        static Vector2 Field(Vector3 eye, float dt)
        {
            var at = new Vector2(eye.x, eye.z);
            bool cells = Shader.GetGlobalVector(idCells).x > 0.5f;
            float p = pass < 0f ? (cells ? 1f : CalmPass) : Mathf.MoveTowards(pass, cells ? 1f : CalmPass, Mathf.Abs(dt) * 0.1f);
            if (p != pass) { anchor = carry + (1f - p) * (pass < 0f ? at : hung); pass = p; }   // (from where the car was a frame ago: no cloud jumps)
            hung = at;
            carry = anchor - (1f - pass) * at;
            return wind + carry;
        }
        static void Slide(Vector2 dw, float up, float share)
        {
            body += new Vector3(dw.x * 0.06f, 0f, dw.y * 0.06f) * share + Vector3.up * up;
            bits += new Vector3(dw.x * 0.12f, 0f, dw.y * 0.12f) * share + Vector3.up * (up * 1.6f);
        }
        /// <summary>The share of a fresh march a texel takes once it has had its first turns (before: an even mean of them).</summary>
        static float CalmBlend = 0.10f;
        /// <summary>
        /// (clouds-1224, LAB "cloudwhite"; works with Calm only) THE SECOND STRENGTH: WHITE HEAPS WITH THIN EDGES. Fair weather heaps in
        /// the owner's photographs are white nearly all over, gray at the base only, and fray out into the blue
        /// (PSXVolClouds.cginc _PSXVolWhite has the numbers). PSX_CLOUDWHITE=0 / 1.
        /// </summary>
        public const bool WhiteDefault = true;   // seen in the game 12-25
        public static bool White { get => white; set { if (white == value) return; white = value; PushCalm(); PushFine(); reset = true; } }
        static bool white = System.Environment.GetEnvironmentVariable("PSX_CLOUDWHITE") is string v && v.Length > 0 ? v == "1" : WhiteDefault;
        static readonly int idWhite = Shader.PropertyToID("_PSXVolWhite");
        /// <summary>
        /// (clouds-1224, LAB "cloudsoft"; works with Calm only) ONE SOFT LIGHT TO A CLOUD: "too detailed", "individual shadows".
        /// A heap has one lit side, one far side and a darker base; its lumps show in its outline only. PSX_CLOUDSOFT=0 / 1.
        /// </summary>
        public const bool SoftDefault = false;
        public static bool Soft { get => soft; set { if (soft == value) return; soft = value; PushCalm(); reset = true; } }
        static bool soft = System.Environment.GetEnvironmentVariable("PSX_CLOUDSOFT") is string s && s.Length > 0 ? s == "1" : SoftDefault;
        /// <summary>_PSXVolLook, _PSXVolForm, _PSXVolThin, _PSXVolSoft: what each number does is written there.</summary>
        static float LookWide = 1.0f, LookBlur = 4.6f, LookAir = 17000f, LookNarrow = 0.4f;
        static float FormFill = 0.66f, FormBase = 100f, FormLean = 1f, FormScraps = 1f, FormBite = 0.42f, FormLumps = 0.5f, FormBend = 1f;
        static float ThinRim = 1f, ThinHeart = 0.4f, SoftLump = 0.1f, ThinShade = 0.8f;
        static float SoftLight = 0.5f, SoftFar = 1.0f, SoftAbove = 0.35f, SoftEdge = 1.0f;
        static readonly int idCalm = Shader.PropertyToID("_PSXVolCalm"), idHere = Shader.PropertyToID("_PSXVolHere"), idRange = Shader.PropertyToID("_PSXVolRange"),
            idLook = Shader.PropertyToID("_PSXVolLook"), idForm = Shader.PropertyToID("_PSXVolForm"), idThin = Shader.PropertyToID("_PSXVolThin"), idSoft = Shader.PropertyToID("_PSXVolSoft");
        static void PushCalm()
        {
            bool look = calm && soft;
            Shader.SetGlobalVector(idCalm, new Vector4(calm ? 1f : 0f, FormBite, FormLumps, FormBend));
            Shader.SetGlobalVector(idTurn, new Vector4(Mathf.Cos(TurnDeg * Mathf.Deg2Rad), Mathf.Sin(TurnDeg * Mathf.Deg2Rad), TurnX, TurnZ));
            Shader.SetGlobalVector(idLook, look ? new Vector4(LookWide, LookBlur, LookAir, LookNarrow) : new Vector4(0f, 0f, 30000f, 0f));   // 30000: VOL_AERIAL
            Shader.SetGlobalVector(idForm, new Vector4(FormFill, FormBase, FormLean, FormScraps));
            Shader.SetGlobalVector(idThin, new Vector4(ThinRim, ThinHeart, SoftLump, ThinShade));
            Shader.SetGlobalVector(idSoft, look ? new Vector4(SoftLight, SoftFar, SoftAbove, SoftEdge) : Vector4.zero);
            Shader.SetGlobalFloat(idWhite, calm && white ? 1f : 0f);
            Shader.SetGlobalVector(idHere, Vector4.zero);
        }
        /// <summary>The weather map turned with a calm sky (degrees), and the way after it (m). 0, 0, 0 = the map as it lies: 23.5 degrees about
        /// (900, 2650) were drawn on 12-25 and put a pillar of cloud over the north of I-485 West's start, so it stays unturned.</summary>
        static float TurnDeg = 0f, TurnX = 0f, TurnZ = 0f;
        static readonly int idTurn = Shader.PropertyToID("_PSXVolTurn");
        const int RangeW = 256, RangeH = 64;
        static RenderTexture range;
        static UnityEngine.Rendering.CommandBuffer cbRange;
        /// <summary>Where the calm map stands: the eye and the wind's way when its turn of sixteen frames began.</summary>
        static Vector3 placeEye;
        static Vector2 placeWind;
        static int turns;

        static Material mat;
        static bool bound;
        static Texture3D shape, detail;
        static Texture2D weather;
        static RenderTexture mapA, mapB, compact;
        /// <summary>The frame's two Blits and the map's global, recorded once
        /// per ping-pong side: a frame executes one (less CPU than two
        /// Graphics.Blit calls).</summary>
        static UnityEngine.Rendering.CommandBuffer cbIntoB, cbIntoA;
        static bool aCurrent, failed;
        static Vector2 windVel, wind;
        static float rise;
        static int frame, sinceReset;
        static bool reset = true, haveEye;
        static Vector3 lastEye;

        static readonly int idOn = Shader.PropertyToID("_PSXVolOn");
        static readonly int idCov = Shader.PropertyToID("_PSXVolCov");
        static readonly int idSlab = Shader.PropertyToID("_PSXVolSlab");
        static readonly int idLight = Shader.PropertyToID("_PSXVolLightDir");
        static readonly int idEye = Shader.PropertyToID("_PSXVolEye");
        static readonly int idMap = Shader.PropertyToID("_PSXVolMap");
        static readonly int idWind = Shader.PropertyToID("_PSXVolWind");
        static readonly int idSteps = Shader.PropertyToID("_PSXVolSteps");
        static readonly int idPhase = Shader.PropertyToID("_PSXVolPhase");
        static readonly int idSize = Shader.PropertyToID("_PSXVolSize");
        static readonly int idMove = Shader.PropertyToID("_PSXVolMove");
        static readonly int idBody = Shader.PropertyToID("_PSXVolBody"), idBits = Shader.PropertyToID("_PSXVolBits");
        static readonly int idShape = Shader.PropertyToID("_PSXVolShape");
        static readonly int idDetail = Shader.PropertyToID("_PSXVolDetail");
        static readonly int idWeather = Shader.PropertyToID("_PSXVolWeather");
        static readonly int idFresh = Shader.PropertyToID("_PSXVolFresh");

        /// <summary>Can this machine run them at all.</summary>
        public static bool Supported
        {
            get
            {
                if (failed) return false;
                if (!SystemInfo.supports3DTextures) return false;
                if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) return false;
                if (!SystemInfo.SupportsTextureFormat(TextureFormat.R8)) return false;
                var sh = Shader.Find(ShaderName);
                return sh != null && sh.isSupported;
            }
        }

        static bool Ensure()
        {
            if (failed) return false;
            if (mat == null)
            {
                var sh = Shader.Find(ShaderName);
                if (sh == null || !sh.isSupported) { failed = true; Debug.LogWarning("VolumetricClouds: " + ShaderName + " missing or unsupported - the old clouds"); return false; }
                mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                bound = false;
            }
            if (shape == null || detail == null || weather == null)
            {
                bound = false;
                shape = Load3D("Clouds/CloudShape", 128, "VolCloudShape");
                detail = Load3D("Clouds/CloudDetail", 64, "VolCloudDetail");
                var ta = Resources.Load<TextAsset>("Clouds/CloudWeather");
                if (shape == null || detail == null || ta == null) { failed = true; Debug.LogWarning("VolumetricClouds: noise missing - the old clouds"); return false; }
                weather = new Texture2D(256, 256, TextureFormat.RGBA32, true, true)   // (its blurred levels: the soft look's light)
                {
                    wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
                    hideFlags = HideFlags.HideAndDontSave, name = "VolCloudWeather",
                };
                weather.SetPixelData(ta.GetData<byte>(), 0);
                weather.Apply(true, true);
                Resources.UnloadAsset(ta);
            }
            if (!bound)   // (a new material has none of them, whoever took the old one: an empty sky)
            {
                Release();   // the buffers were recorded with the old one
                bound = true;
            }
            if (mapA == null || !mapA.IsCreated() || mapB == null || !mapB.IsCreated() || compact == null || !compact.IsCreated())
            {
                Release();
                mapA = MakeRT(MapW, MapH, "VolCloudMapA");
                mapB = MakeRT(MapW, MapH, "VolCloudMapB");
                compact = MakeRT(MapW / 4, MapH / 4, "VolCloudFresh");
                range = MakeRT(RangeW, RangeH, "VolCloudRange", RenderTextureFormat.RGHalf, true);
                Shader.SetGlobalTexture(idRange, range);
                cbRange = new UnityEngine.Rendering.CommandBuffer { name = "VolClouds range" };
                cbRange.Blit((Texture)null, range, mat, 2); cbRange.GenerateMips(range);   // (the mips: VolHeapRange)
                Bind();
                cbIntoB = Record(mapA, mapB, "VolClouds A->B");
                cbIntoA = Record(mapB, mapA, "VolClouds B->A");
                reset = true;
            }
            return true;
        }

        /// <summary>
        /// What the passes read, said again with every step. The shader does not list these among its properties, and a material
        /// forgets such values when the editor imports anything while playing: no weather, no fresh texels, and the last pass
        /// wrote Unity's grey stand-in over the whole map (the picture runs of 12-24). A player never imports.
        /// </summary>
        static void Bind()
        {
            mat.SetTexture(idShape, shape);
            mat.SetTexture(idDetail, detail);
            mat.SetTexture(idWeather, weather);
            mat.SetTexture(idFresh, compact);
            mat.SetVector(idSize, new Vector4(MapW, MapH, 1f / MapW, 1f / MapH));
            mat.SetVector(idSteps, new Vector4(Steps, 30f, 18000f, 1f));
        }

        static Texture3D Load3D(string path, int n, string name)
        {
            var ta = Resources.Load<TextAsset>(path);
            if (ta == null) return null;
            // (with its mips: CLOUDS THAT STAND read the noise softened; the old march asks for the first level only)
            var t = new Texture3D(n, n, n, TextureFormat.R8, true)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave, name = name,
            };
            t.SetPixelData(ta.GetData<byte>(), 0);
            t.Apply(true, true);
            Resources.UnloadAsset(ta);
            return t;
        }

        static UnityEngine.Rendering.CommandBuffer Record(RenderTexture src, RenderTexture dst, string name)
        {
            var cb = new UnityEngine.Rendering.CommandBuffer { name = name };
            cb.Blit((Texture)null, compact, mat, 0);
            cb.Blit(src, dst, mat, 1);
            cb.SetGlobalTexture(idMap, dst);
            return cb;
        }

        static RenderTexture MakeRT(int w, int h, string name, RenderTextureFormat format = RenderTextureFormat.ARGBHalf, bool mips = false)
        {
            var rt = new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear)
            {
                useMipMap = mips, autoGenerateMips = false, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear,
                wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave, name = name,
            };
            rt.Create();
            return rt;
        }

        static void Release()
        {
            if (mapA != null) { mapA.Release(); Object.DestroyImmediate(mapA); mapA = null; }
            if (mapB != null) { mapB.Release(); Object.DestroyImmediate(mapB); mapB = null; }
            if (compact != null) { compact.Release(); Object.DestroyImmediate(compact); compact = null; }
            if (range != null) { range.Release(); Object.DestroyImmediate(range); range = null; }
            cbIntoA?.Release(); cbIntoB?.Release(); cbRange?.Release();
            cbIntoA = cbIntoB = cbRange = null;
        }

        // ---- the day's clouds ---------------------------------------------

        static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x;
        }

        /// <summary>0..1, the same for a day and a salt every time.</summary>
        static float H(int day, int salt) => (Hash((uint)(day * 7919 + salt * 104729 + 17)) & 0xFFFFFF) / 16777216f;

        /// <summary>The clouds for a sky, as the shader's four globals: Cov
        /// (coverage, kind bias, overcast deck, storm), Slab (base m, tallest
        /// cumulus m, deck thickness m, cirrus), and the wind (m/s).</summary>
        public static void CloudsFor(in WeatherNow w, out Vector4 cov, out Vector4 slab, out Vector2 windMs)
        {
            int day = w.day;
            string seed = System.Environment.GetEnvironmentVariable("PSX_CLOUD_DAY");
            if (!string.IsNullOrEmpty(seed) && int.TryParse(seed, out int sd)) day = sd;
            float h1 = H(day, 1), h2 = H(day, 2), h3 = H(day, 3), h4 = H(day, 4), h5 = H(day, 5);
            float c, kind, overcast = 0f, storm = 0f, baseM, tallM, deckM = 0f, cirrus = 0f;
            switch (w.sky)
            {
                case SkyKind.Clear:
                    // A few small fair-weather cumulus - or none - and on
                    // some days a sheet of cirrus streaks.
                    c = h1 < 0.35f ? 0f : 0.02f + 0.1f * h1;
                    kind = 0.05f + 0.2f * h2;
                    baseM = 1500f + 400f * h3;
                    tallM = 700f + 600f * h2;
                    cirrus = h4 > 0.35f ? 0.35f + 0.65f * h5 : 0f;
                    break;
                case SkyKind.PartlyCloudy:
                    // Broken cumulus; on some days they tower.
                    c = 0.30f + 0.22f * h1;
                    kind = 0.3f + 0.6f * h2;
                    baseM = 1250f + 400f * h3;
                    tallM = 1800f + 2700f * h2;
                    cirrus = h4 > 0.6f ? 0.5f * h5 : 0f;
                    break;
                case SkyKind.Overcast:
                    // A full grey deck, lumpy underneath.
                    c = 0.55f + 0.2f * h1;
                    kind = 0.15f + 0.2f * h2;
                    baseM = 800f + 500f * h3;
                    tallM = 1200f;
                    deckM = 450f + 550f * h1;
                    overcast = 1f;
                    break;
                default:
                    // Storm: a thick dark deck, towers standing in it.
                    c = 0.8f;
                    kind = 0.85f + 0.15f * h2;
                    baseM = 650f + 250f * h3;
                    tallM = 5000f;
                    deckM = 1400f + 1000f * h1;
                    overcast = 1f;
                    storm = 1f;
                    break;
            }
            // Rain falling darkens a deck; fog brings it down onto the hills.
            if (w.precip != PrecipKind.None) storm = Mathf.Max(storm, 0.35f * Mathf.Clamp01(w.precipRate));
            if (w.fog)
            {
                baseM = Mathf.Min(baseM, 600f);
                overcast = Mathf.Max(overcast, 0.8f);
                deckM = Mathf.Max(deckM, 500f);
            }
            cov = new Vector4(c, kind, overcast, storm);
            slab = new Vector4(baseM, tallM, deckM, cirrus);
            float ang = H(day, 6) * Mathf.PI * 2f;
            float speed = 5f + 9f * H(day, 7) + 8f * storm;
            windMs = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed;
        }

        /// <summary>
        /// Set up for this hour's light and this day's sky, and fill the map
        /// (from the compact march: soft for the sixteen frames it takes the
        /// march to sharpen it). False = not running (the old puffs draw).
        /// </summary>
        public static bool Configure(in WeatherNow w, Vector3 lightDir)
        {
            if (!Wanted || !Ensure())
            {
                Off();
                return false;
            }
            CloudsFor(w, out var cov, out var slab, out windVel);
            Shader.SetGlobalVector(idCov, cov);
            Shader.SetGlobalVector(idSlab, slab);
            Shader.SetGlobalVector(idLight, lightDir.normalized);
            Shader.SetGlobalFloat(idOn, 1f);
            if (Application.isMobilePlatform) calm = false;   // a phone's shader holds no line of it
            PushFine(); PushCalm();
            Active = true;
            reset = true;
            Step(EyeNow(), 0f, true);
            return true;
        }

        /// <summary>The old puffs again (the dynamic sky's fallback), and the
        /// maps' memory back.</summary>
        public static void Off()
        {
            Active = false;
            Shader.SetGlobalFloat(idOn, 0f);
        }

        /// <summary>The photograph is up: nothing reads the maps.</summary>
        public static void Stop()
        {
            Off();
            Release();
        }

        /// <summary>
        /// The finished map for everyone who draws the sky, said outside the recorded buffers too: in a picture run of 12-24 the
        /// sky read Unity's grey stand-in in its place, an even layer of small mottles from edge to edge and a flat overcast.
        /// </summary>
        static void Show()
        {
            var now = aCurrent ? mapA : mapB;
            if (now != null) Shader.SetGlobalTexture(idMap, now);
            if (range != null) Shader.SetGlobalTexture(idRange, range);
            if (Edged && detail != null) Shader.SetGlobalTexture(idFineTex, detail);
        }

        static double lastScene; static bool haveScene;

        static Vector3 EyeNow()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform.position : (haveEye ? lastEye : Vector3.zero);
        }

        /// <summary>One frame of the map: DynamicSky's driver, every frame.</summary>
        public static void Tick()
        {
            if (!Active || Paused) return;
            // a pause: the wind stands, and marching on would only turn the jitter over (its grain crawled)
            if (PictureClock.Standing && PictureClock.HoldClouds && !reset && sinceReset >= (calm ? 96 : 32)) { Show(); return; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!Ensure()) { Off(); return; }
            // the wind by the race's clock: a replay goes back to the sky the moment had (a jump marches it afresh)
            double scene = RaceReplay.SceneTime;
            float dt = haveScene && PictureClock.On ? (float)(scene - lastScene) : Time.deltaTime;
            lastScene = scene; haveScene = true;
            if (Mathf.Abs(dt) > 1f) reset = true;
            Step(EyeNow(), dt, true);
            TickMsTotal += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            TickCount++;
        }

        /// <summary>
        /// A still frame for a tool (edit mode has no frames): the map from
        /// <paramref name="eye"/>, marched as the game would converge it -
        /// two full turns of the 4 x 4 order with the clock stopped.
        /// </summary>
        public static void Prime(Vector3 eye)
        {
            if (!Active || !Ensure()) return;
            reset = true;
            for (int i = 0; i < (calm ? 192 : 48); i++) Step(eye, 0f, true);
        }

        /// <summary>A tool's drive (edit mode): <paramref name="frames"/>
        /// frames of the game's own update, the eye moving at
        /// <paramref name="velocity"/> and the wind blowing - reprojection and
        /// all - ending at the eye it returns.</summary>
        public static Vector3 Drive(Vector3 eye, Vector3 velocity, int frames, float dt)
        {
            if (!Active || !Ensure()) return eye;
            for (int i = 0; i < frames; i++) { eye += velocity * dt; Step(eye, dt, true); }
            return eye;
        }

        /// <summary>
        /// A tool's timing (edit mode): n frames of the map back to back, the
        /// GPU drained before and after by a one-pixel readback - wall ms a
        /// frame (an upper bound on the GPU's share), and the submit's CPU.
        /// </summary>
        public static Vector2 Benchmark(Vector3 eye, int n)
        {
            if (!Active || !Ensure()) return new Vector2(-1f, -1f);
            var probe = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
            Step(eye, 0.016f, true);
            Drain(probe);
            double cpu = 0;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++)
            {
                long c0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Step(eye + Vector3.forward * (i * 0.5f), 0.016f, true);
                cpu += System.Diagnostics.Stopwatch.GetTimestamp() - c0;
            }
            Drain(probe);
            double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            float wall = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * f / n);
            Object.DestroyImmediate(probe);
            return new Vector2(wall, (float)(cpu * f / n));
        }

        static void Drain(Texture2D probe)
        {
            var was = RenderTexture.active;
            RenderTexture.active = aCurrent ? mapA : mapB;
            probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
            probe.Apply(false);
            probe.GetPixel(0, 0);
            RenderTexture.active = was;
        }

        /// <summary>
        /// One frame of CLOUDS THAT STAND. The map belongs to one place for a turn of sixteen frames: all its texels are
        /// marched from there, the fetch leans to where the eye has come since (_PSXVolHere). The next turn begins at the
        /// eye's new place; there, once, the history is carried over by the cloud's own range.
        /// </summary>
        static void StepCalm(Vector3 eye, float dt)
        {
            if (!haveEye) { lastEye = eye; haveEye = true; reset = true; }
            if ((eye - lastEye).sqrMagnitude > 250f * 250f) reset = true;
            // (under a shower's cloud the field goes at the wind's own pace too, as the cells do)
            wind += windVel * (Mathf.Lerp(CalmWind, 1f, Mathf.InverseLerp(CalmPass, 1f, pass)) * dt);
            rise += CalmRise * dt;
            Slide(windVel * dt, CalmRise * dt, CalmSlide);
            Vector2 field = Field(eye, dt);
            Vector3 move = Vector3.zero;
            frame = reset ? 0 : frame + 1;
            if (reset || (frame & 15) == 0)
            {
                turns = reset ? 0 : turns + 1;
                if (!reset) move = new Vector3(eye.x - placeEye.x + field.x - placeWind.x, 0f, eye.z - placeEye.z + field.y - placeWind.y);
                placeEye = eye; placeWind = field;
                mat.SetVector(idWind, new Vector4(field.x, field.y, rise, turns));
                mat.SetVector(idBody, new Vector4(body.x, body.z, body.y, CalmWarp));
                mat.SetVector(idBits, new Vector4(bits.x, bits.z, bits.y, CalmMelt)); mat.SetFloat(idShade, CalmShade);
                Shader.SetGlobalVector(idEye, new Vector4(eye.x, eye.y, eye.z, 0f));
                Graphics.ExecuteCommandBuffer(cbRange);
            }
            var ph = Order[frame & 15];
            // the first turns count alike, so that a fresh sky stands after a few of them; then each new march is a tenth
            mat.SetVector(idPhase, new Vector4(ph.x, ph.y, 0f, Mathf.Max(CalmBlend, 1f / (turns + 1f))));
            mat.SetVector(idMove, new Vector4(move.x, 0f, move.z, reset ? 1f : 0f));
            Shader.SetGlobalVector(idHere, new Vector4(eye.x - placeEye.x + field.x - placeWind.x, 0f, eye.z - placeEye.z + field.y - placeWind.y, 1f));
            if (Edged) Shader.SetGlobalVector(idDrift, new Vector4(placeEye.x + placeWind.x, rise, placeEye.z + placeWind.y, 0f));
            Graphics.ExecuteCommandBuffer(aCurrent ? cbIntoB : cbIntoA);
            aCurrent = !aCurrent;
            Show();
            sinceReset = reset ? 0 : sinceReset + 1;
            reset = false;
            lastEye = eye;
        }

        static void Step(Vector3 eye, float dt, bool jitter)
        {
            Bind();
            if (calm) { StepCalm(eye, dt); return; }
            if (!haveEye) { lastEye = eye; haveEye = true; reset = true; }
            if (pass >= 0f) { wind += carry; carry = anchor = Vector2.zero; pass = -1f; }   // (the calm row off: the same clouds go on)
            Vector3 move = eye - lastEye;
            if (move.sqrMagnitude > 250f * 250f) { reset = true; move = Vector3.zero; }
            Vector2 dw = windVel * dt;
            wind += dw;
            rise += RiseSpeed * dt;
            Slide(dw, RiseSpeed * dt, 1f);
            frame++;
            var ph = Order[frame & 15];
            mat.SetVector(idWind, new Vector4(wind.x, wind.y, rise, frame & 1023));
            // A fresh texel replaces its history for the first turn after a
            // reset, then keeps a fifth of each new march (~9 samples: at a
            // third the march's jitter stayed as grain - owner, 2026-11-02,
            // "you can see the individual particles"). A texel is marched one
            // frame in 16, so it is 63% of the way to a change in ~1.2 s at
            // 60 fps (was 0.6 s); the eye's move and the wind are reprojected,
            // not waited for, and a reset re-marches every texel outright.
            mat.SetVector(idPhase, new Vector4(ph.x, ph.y, 0f, sinceReset < 16 ? 1f : HistoryBlend));
            // The clouds drift against the wind offset (the shader reads the
            // field at xz + wind), so last frame's cloud is a wind step back.
            mat.SetVector(idMove, new Vector4(move.x + dw.x, 0f, move.z + dw.y, reset ? 1f : 0f));
            Shader.SetGlobalVector(idEye, new Vector4(eye.x, eye.y, eye.z, 0f));
            if (Edged) Shader.SetGlobalVector(idDrift, new Vector4(eye.x + wind.x, rise, eye.z + wind.y, 0f));
            Graphics.ExecuteCommandBuffer(aCurrent ? cbIntoB : cbIntoA);
            aCurrent = !aCurrent;
            Show();
            sinceReset = reset ? 0 : sinceReset + 1;
            reset = false;
            lastEye = eye;
        }
    }
}

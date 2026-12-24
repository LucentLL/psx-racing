using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// THE SHOWERS, LAID OUT ROUND THE CAMERA (weatherlayers-1223; <see cref="Showers"/> is the field itself).
    ///
    ///  - THE WET MAP: 64 x 64 places, 64 m apart, round the camera: what the rain has left on the road and on the ground at
    ///    each. Sixty-four of them are worked out afresh a frame, so each is a second old at most; water comes and goes over
    ///    tens of seconds. The road shader and the tyres read this one map (<see cref="Water"/>, <see cref="Ground"/>).
    ///  - THE COVER: the height of the highest road over every 2 m of the 128 m round the camera (one ray a cell, a few a
    ///    frame, only while a shower's water lies near). What stands under it stays dry: the road under a bridge, the car and
    ///    the lens on it; roofs and tunnel bores as WeatherShelter says.
    ///  - both in the one small texture RAIN 2 had for its cover mask, so no shader has a sampler more;
    ///  - THE SKY: the six nearest live cells as two vectors each, for the clouds, their shadows and their shafts of rain.
    /// The clock is the race's (RaceReplay.SceneTime): it stands in a pause and runs with a replay, forward or back.
    /// Nothing here allocates in a frame, and with no showers about it is one test.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public sealed class ShowersDriver : MonoBehaviour
    {
        const int N = 64;
        /// <summary>The wet map's texel, and the cover's (m).</summary>
        const float WetM = 64f, CoverM = 2f;
        /// <summary>How far from the camera the wet map is read: the last stretch fades to the road's own state.</summary>
        const float WetReach = N * WetM * 0.5f - WetM * 1.5f;
        /// <summary>The cover's heights: 96 m of them in eight bits, from this far under the camera.</summary>
        const float HeightSpan = 96f, HeightUnder = 32f;
        /// <summary>A road this far over a place covers it (from, to).</summary>
        const float CoverFrom = 1.5f, CoverTo = 3.0f;
        const int Drawn = 6;

        static ShowersDriver me;
        static Showers.Plan plan;
        /// <summary>Showers are about in this scene now.</summary>
        public static bool Active { get; private set; }
        public static ref readonly Showers.Plan Plan => ref plan;
        /// <summary>The weather's own second: from the scene's start (a tape: from the race's).</summary>
        public static float T { get; private set; }
        /// <summary>The rain falling at the camera, 0..1 (precipRate), and the sun left there.</summary>
        public static float RainHere { get; private set; }
        public static float SunHere { get; private set; } = 1f;
        /// <summary>The hour's ambient under a shower's cloud, plain and an upward face's (TimeOfDay.ShadeUnderCloud).</summary>
        public static Color ShadeAmbient { get; private set; }
        public static Color ShadeSky { get; private set; }
        public static float ShadeShadow { get; private set; }
        public static void SetShade(Color ambient, Color sky, float shadow) { ShadeAmbient = ambient; ShadeSky = sky; ShadeShadow = shadow; }
        /// <summary>1 in the open .. 0 under a raining cloud: how far the light over the camera is the hour's own.</summary>
        public static float Open => plan.shade > 0f ? Mathf.Clamp01((SunHere - 1f + plan.shade) / plan.shade) : 1f;
        /// <summary>The most a shower has wetted any road of the map, eased: what tells the wet road's passes to run.</summary>
        public static float Wettest { get; private set; }

        /// <summary>The road's water at the camera, its own and the showers'.</summary>
        public static float WaterHere { get; private set; }

        /// <summary>The start of the weather's clock on the game's; and on a tape its plan, and that clock at its first frame.</summary>
        static double zero; static bool zeroSet;
        static Showers.Plan? taped; static float tapedFrom;

        readonly Showers.Cell[] near = new Showers.Cell[1024], alive = new Showers.Cell[96];
        int nearN, aliveN;
        float gathered = float.NegativeInfinity; Vector2 gatheredAt;
        readonly float[] road = new float[N * N], ground = new float[N * N], high = new float[N * N];
        readonly int[] wx = new int[N * N], wz = new int[N * N], hx = new int[N * N], hz = new int[N * N];
        readonly byte[] pix = new byte[N * N * 4];
        readonly int[] order = new int[N * N];
        readonly Vector4[] clouds = new Vector4[Drawn], shafts = new Vector4[Drawn];
        readonly float[] farAt = new float[Drawn + 1]; readonly int[] pick = new int[Drawn + 1];
        int drawnN, walk, cx, cz;
        float cycleMost, most, lastT = float.NaN, uploadAt;
        bool full = true, was, dirty;
        float sprayPoll;
        Texture2D tex;
        Vector3 eye;
        public static int Cells => me != null ? me.nearN : 0;
        public static int DrawnCells => me != null ? me.drawnN : 0;
        /// <summary>For the tools: the k-th nearest shower's rain - x, z, radius (m), strength now.</summary>
        public static Vector4 Shaft(int k) => me != null && k < me.drawnN ? me.shafts[k] : Vector4.zero;
        /// <summary>For the cost: ticks spent here, and frames.</summary>
        public static long Ticks; public static int Frames; public static bool Measure;

        static readonly int IdOn = Shader.PropertyToID("_PSXShower"), IdMap = Shader.PropertyToID("_PSXShowerMap"),
                            IdCover = Shader.PropertyToID("_PSXShowerCover"), IdSun = Shader.PropertyToID("_PSXShowerSun"),
                            IdSky = Shader.PropertyToID("_PSXShowerSky"), IdVol = Shader.PropertyToID("_PSXVolCells");
        static readonly int[] IdC = Ids("_PSXShowerC"), IdS = Ids("_PSXShowerS");
        static int[] Ids(string n) { var a = new int[Drawn]; for (int i = 0; i < Drawn; i++) a[i] = Shader.PropertyToID(n + i); return a; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Active = false; plan = default; zeroSet = false; EndTape(); T = 0f; RainHere = 0f; SunHere = 1f; Wettest = 0f;
            Clear();
            var go = new GameObject("Showers") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            me = go.AddComponent<ShowersDriver>();
            SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene s, LoadSceneMode m)
        {
            if (m != LoadSceneMode.Single) return;
            zero = Time.timeAsDouble; zeroSet = true;
            if (me != null) me.full = true;
            if (plan.kind != ShowerKind.None && !taped.HasValue) { plan.first = false; firstDue = Asked; }
        }

        static bool firstDue;
        /// <summary>Somebody chose this rain (the CONDITIONS page, the bench, a tool): then the first shower is on its way to the
        /// car. A calendar's showers come when they come.</summary>
        static bool Asked => RaceHandoff.Picks.ambient >= 0 || RaceHandoff.WeatherOverride == (int)Weather.Rain;

        // ---- the race's own showers -------------------------------------------------------------------------------------

        /// <summary>The weather was applied (TimeOfDay.Apply): the showers it has, if any. The same weather again (a row
        /// flipped, a page closed) keeps the ones that are up.</summary>
        public static void Apply(in WeatherNow w, Vector3 toSun)
        {
            if (!Application.isPlaying) return;
            Showers.Plan p;
            if (taped.HasValue) p = taped.Value;
            else
            {
                VolumetricClouds.CloudsFor(w, out _, out var slab, out Vector2 wind);
                p = Showers.PlanFor(w, RaceHandoff.Picks, -wind, toSun, Seed(w));
                p.cloudBase = Mathf.Max(600f, slab.x - 150f);
                if (p.Same(plan)) { p.first = plan.first; p.firstAt = plan.firstAt; p.firstT = plan.firstT; p.firstGo = plan.firstGo; p.way1 = plan.way1; p.way2 = plan.way2; p.way3 = plan.way3; }
                else { firstDue = p.kind != ShowerKind.None && Asked; if (me != null) me.full = true; }
            }
            plan = p;
            Active = p.kind != ShowerKind.None;
        }

        /// <summary>The seed: a calendar day's hour at a venue has its own; otherwise one for the drive, kept through a restart.</summary>
        static uint Seed(in WeatherNow w)
        {
            string e = System.Environment.GetEnvironmentVariable("PSX_SHOWER_SEED");
            if (!string.IsNullOrEmpty(e) && uint.TryParse(e, out uint s)) return s;
            if (RaceHandoff.CalendarDay > 0) return (uint)(RaceHandoff.CalendarDay * 7919 + Mathf.RoundToInt(w.clock * 10f) * 131 + Mathf.RoundToInt(w.elevM) * 17 + (int)w.region + 1);
            if (RaceHandoff.ShowerSeed == 0) RaceHandoff.ShowerSeed = (uint)System.Environment.TickCount | 1u;
            return RaceHandoff.ShowerSeed;
        }

        /// <summary>What a tape keeps, for a race whose first frame was at <paramref name="gameTime"/>: null without showers.</summary>
        public static float[] ForTape(double gameTime)
        {
            if (!Active) return null;
            var w = Seasons.Now; var f = plan.ToFloats();
            System.Array.Resize(ref f, TapeFloats);
            f[Showers.Plan.Floats] = (float)(gameTime - zero);
            f[Showers.Plan.Floats + 1] = w.road.water; f[Showers.Plan.Floats + 2] = w.bridge.water; f[Showers.Plan.Floats + 3] = w.groundWet;
            return f;
        }
        public const int TapeFloats = Showers.Plan.Floats + 4;
        /// <summary>A tape is about to be played: its showers and no new ones; null: it had none.</summary>
        public static void PlayTape(float[] f)
        {
            EndTape();
            if (f == null || f.Length < TapeFloats) { Showers.Taped = ShowerKind.None; return; }
            taped = Showers.Plan.Of(f); tapedFrom = f[Showers.Plan.Floats];
            Showers.Taped = taped.Value.kind;
            Showers.TapedRoad = f[Showers.Plan.Floats + 1]; Showers.TapedBridge = f[Showers.Plan.Floats + 2]; Showers.TapedGround = f[Showers.Plan.Floats + 3];
        }
        /// <summary>...and anything else is (RaceHandoff.ClearAll).</summary>
        public static void EndTape() { taped = null; Showers.Taped = null; firstDue = false; if (me != null) me.full = true; }

        // ---- a frame ------------------------------------------------------------------------------------------------------

        void Update()
        {
            // (a road wet with nothing falling throws its spray too; under rain WeatherFx hands it out)
            if (WeatherLayers.Separate && (sprayPoll -= Time.unscaledDeltaTime) <= 0f)
            {
                sprayPoll = 0.7f;
                if (!Active && !WeatherFx.Raining && WeatherFx.WetRoadNow) WeatherFx.AttachSpray();
            }
            if (!Active) { if (was) Off(); return; }
            long t0 = Measure ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            Step();
            if (Measure) { Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Frames++; }
        }

        void Off()
        {
            was = false; full = true; RainHere = 0f; SunHere = 1f; Wettest = 0f; WaterHere = 0f; most = 0f; nearN = aliveN = drawnN = 0;
            Clear();
            Rain2.PushCover(null, 1f);
        }

        static void Clear()
        {
            Shader.SetGlobalVector(IdOn, new Vector4(0f, 0f, 1f, 0f));
            Shader.SetGlobalVector(IdVol, Vector4.zero); Shader.SetGlobalVector(IdSky, Vector4.zero); Shader.SetGlobalVector(IdCover, Vector4.zero);
        }

        void OnDestroy() { if (tex != null) Destroy(tex); }

        void Step()
        {
            var cam = Camera.main;
            if (cam != null) eye = cam.transform.position;
            if (!zeroSet) { zero = Time.timeAsDouble; zeroSet = true; }
            T = taped.HasValue ? tapedFrom + (TapePlayback.Active ? (float)RaceReplay.SceneTime : 0f) : (float)(RaceReplay.SceneTime - zero);
            var at = new Vector2(eye.x, eye.z);
            if (firstDue && cam != null)
            {
                firstDue = false; plan.first = true;
                float inS = FirstIn; plan.firstT = T + inS;
                // (to the car and not to the camera, which may be at an intro's place or still on its way)
                var car = RaceManager.Instance != null ? RaceManager.Instance.playerCar : null;
                if (car == null && City.CityMode.Instance != null) car = City.CityMode.Instance.player;
                Vector3 wheel = car != null ? car.transform.position : eye;
                Ahead(inS, new Vector2(wheel.x, wheel.z), wheel.y);
                full = true;
            }
            was = true;
            bool stood = T == lastT, jumped = float.IsNaN(lastT) || Mathf.Abs(T - lastT) > 3f;
            float dt = stood || jumped ? 0f : Mathf.Abs(T - lastT);
            lastT = T;
            if (jumped) full = true;

            if (full || Mathf.Abs(T - gathered) > 1f || (at - gatheredAt).sqrMagnitude > 150f * 150f)
            {
                gathered = T; gatheredAt = at;
                nearN = Showers.Gather(plan, at, N * WetM * 0.71f + 200f, T - plan.groundDry, T + 1.5f, near);
                aliveN = Showers.Gather(plan, at, 7000f, T - Showers.CloudEarlyS, T + Showers.CloudEarlyS, alive);
            }
            Sky(at);
            RainHere = CoveredAt(eye) ? 0f : Showers.RainAt(plan, alive, aliveN, at, T);
            SunHere = Showers.SunAt(plan, clouds, drawnN, at);
            // (the water and the bridges' cover take turns: each is a walk that never hurries)
            bool turn = (Time.frameCount & 1) == 0;
            if (full || (!stood && turn)) Wet(at);
            Wettest = full || jumped ? most : Mathf.MoveTowards(Wettest, most, dt * 0.5f);
            if ((full || !turn) && (Wettest > 0.02f || RainHere > 0f)) Cover();
            full = false;
            Upload();

            WaterHere = Water(Seasons.Now.road.water, eye);

            Shader.SetGlobalVector(IdOn, new Vector4(1f, Wettest, 1f / SunHere, 0.6f + 0.4f * plan.peakHi));
            Shader.SetGlobalVector(IdMap, new Vector4(eye.x, eye.z, 1f / (N * WetM), WetReach));
            Shader.SetGlobalVector(IdSun, new Vector4(plan.shadow.x, plan.shadow.y, plan.shade, 1f - plan.shade));
        }

        /// <summary>Where the car will be in <paramref name="s"/> seconds, and how it goes on from there for the minute after: along the
        /// race's road at some 65 mph. In free roam nobody knows: where it is.</summary>
        static void Ahead(float s, Vector2 at, float y)
        {
            plan.firstAt = at; plan.firstGo = Vector2.zero; plan.WayStraight();
            var rm = RaceManager.Instance; var path = rm != null ? rm.path : null;
            if (path == null || path.Count < 50 || s <= 0f) return;
            float pace = 29f / path.spacing;
            if (rm.State == RaceManager.RaceState.Countdown) s = Mathf.Max(0f, s - 9f);
            int i = path.NearestIndex(new Vector3(at.x, y, at.y));
            Vector2 On(float t) { var q = path.GetPoint(i + Mathf.RoundToInt(pace * t)); return new Vector2(q.x, q.z); }
            plan.firstAt = On(s); plan.firstGo = (On(s + 60f) - plan.firstAt) / 60f;
            plan.way1 = On(s + Showers.WayS); plan.way2 = On(s + 2f * Showers.WayS); plan.way3 = On(s + 3f * Showers.WayS);
        }

        /// <summary>How long after the start the first shower's edge is there (s).</summary>
        static float FirstIn
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("PSX_SHOWER_FIRST");
                if (!string.IsNullOrEmpty(e) && float.TryParse(e, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s)) return s;
                return 18f + plan.seed % 25u;
            }
        }

        // ---- the sky's six ----------------------------------------------------------------------------------------------------

        void Sky(Vector2 at)
        {
            int n = 0;
            for (int i = 0; i < aliveN; i++)
            {
                ref var c = ref alive[i];
                if (Showers.CloudEnv(c, T) <= 0f) continue;
                float d = (c.at + plan.v * (T - c.t0) - at).magnitude;
                int k = Mathf.Min(n, Drawn);
                while (k > 0 && farAt[k - 1] > d) { if (k <= Drawn) { farAt[k] = farAt[k - 1]; pick[k] = pick[k - 1]; } k--; }
                if (k <= Drawn) { farAt[k] = d; pick[k] = i; }
                if (n <= Drawn) n++;
            }
            // the farthest fade into the haze, and before the next one would take their place: none comes or goes at once
            float rim = Mathf.Min(6800f, n > Drawn ? farAt[Drawn] : 6800f);
            drawnN = Mathf.Min(n, Drawn);
            for (int k = 0; k < Drawn; k++)
            {
                Vector4 cl = Vector4.zero, sh = Vector4.zero;
                if (k < drawnN)
                {
                    ref var c = ref alive[pick[k]];
                    Vector2 m = c.at + plan.v * (T - c.t0);
                    float fade = Mathf.Clamp01((rim - farAt[k]) / 1200f);
                    cl = new Vector4(m.x, m.y, 1f / Showers.CloudRadius(c.r), Showers.CloudEnv(c, T) * fade);
                    // (its curtain is seen from afar: near it the rain is the drops about the car, and no veil hangs over the open sky)
                    float outside = RoadSurface.SmoothStep01(1.3f, 2.5f, farAt[k] / c.r);
                    sh = new Vector4(m.x, m.y, c.r, Showers.RainEnv(c, T) * c.peak * fade * outside);
                }
                clouds[k] = cl; shafts[k] = sh;
                Shader.SetGlobalVector(IdC[k], cl); Shader.SetGlobalVector(IdS[k], sh);
            }
            Vector2 lean = plan.v * (0.16f / Mathf.Max(plan.v.magnitude, 0.1f));
            Shader.SetGlobalVector(IdSky, new Vector4(lean.x, lean.y, plan.cloudBase, plan.shade > 0f ? 2f : 1f));     // (w 2: a broken sky, its clouds are to be drawn too)
            // the clouds' own march (PSXVolClouds.cginc): how many, how much lower their base, how thick (m)
            Shader.SetGlobalVector(IdVol, new Vector4(plan.shade > 0f ? 1f : 0f, 150f, 3000f, 0f));
        }

        // ---- the wet map ------------------------------------------------------------------------------------------------------

        static int Wrap(int i) => i & (N - 1);

        void Wet(Vector2 at)
        {
            cx = Mathf.FloorToInt(at.x / WetM); cz = Mathf.FloorToInt(at.y / WetM);
            if (full) { most = 0f; cycleMost = 0f; for (int t = 0; t < N * N; t++) Place(t); most = cycleMost; cycleMost = 0f; walk = 0; dirty = true; return; }
            for (int i = 0; i < 64; i++)
            {
                walk = (walk + 1597) & (N * N - 1);
                Place(walk);
                if (walk == 0) { most = cycleMost; cycleMost = 0f; }
            }
            // a row that has just come into the window is not left with the row that went
            for (int i = 0; i < N; i++)
            {
                int r = Wrap(cz - N / 2) * N + i, s = Wrap(cz + N / 2 - 1) * N + i, u = i * N + Wrap(cx - N / 2), v = i * N + Wrap(cx + N / 2 - 1);
                if (Stale(r)) Place(r); if (Stale(s)) Place(s); if (Stale(u)) Place(u); if (Stale(v)) Place(v);
            }
            dirty = true;
        }

        /// <summary>The world cell a texel stands for: the one within half the map of the camera.</summary>
        void Cell(int t, out int x, out int z)
        {
            x = cx - N / 2 + Wrap((t & (N - 1)) - (cx - N / 2)); z = cz - N / 2 + Wrap((t >> 6) - (cz - N / 2));
        }
        bool Stale(int t) { Cell(t, out int x, out int z); return wx[t] != x || wz[t] != z; }

        void Place(int t)
        {
            Cell(t, out int x, out int z);
            wx[t] = x; wz[t] = z;
            Showers.WetAt(plan, near, nearN, new Vector2((x + 0.5f) * WetM, (z + 0.5f) * WetM), T, out float r, out float g);
            road[t] = r * plan.wetsRoad; ground[t] = plan.wetsGround ? g : 0f;
            pix[t * 4 + 1] = (byte)(road[t] * 255f + 0.5f); pix[t * 4 + 3] = (byte)(ground[t] * 255f + 0.5f);
            if (road[t] > cycleMost) cycleMost = road[t];
            if (cycleMost > most) most = cycleMost;
        }

        /// <summary>The map at a place as the shader reads it (between four of its places, nothing past its edge).</summary>
        static float Read(float[] of, float x, float z)
        {
            float far = Mathf.Max(Mathf.Abs(x - me.eye.x), Mathf.Abs(z - me.eye.z));
            float k = Mathf.Clamp01((WetReach - far) / 300f);
            if (k <= 0f) return 0f;
            float u = x / WetM - 0.5f, v = z / WetM - 0.5f;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v); u -= i; v -= j;
            int a = Wrap(j) * N, b = Wrap(j + 1) * N, c = Wrap(i), d = Wrap(i + 1);
            return k * Mathf.Lerp(Mathf.Lerp(of[a + c], of[a + d], u), Mathf.Lerp(of[b + c], of[b + d], u), v);
        }

        // ---- the cover ----------------------------------------------------------------------------------------------------------

        const int RoadMask = 1 << 8;

        void Cover()
        {
            if (order[1] == 0) BuildOrder();
            int ex = Mathf.FloorToInt(eye.x / CoverM), ez = Mathf.FloorToInt(eye.z / CoverM), left = full ? 200 : 20;
            for (int i = 0; i < order.Length && left > 0; i++)
            {
                int dx = (order[i] & 127) - 64, dz = (order[i] >> 7) - 64, x = ex + dx, z = ez + dz, t = Wrap(z) * N + Wrap(x);
                if (hx[t] == x && hz[t] == z && high[t] != 0f) continue;
                left--;
                hx[t] = x; hz[t] = z; high[t] = High((x + 0.5f) * CoverM, (z + 0.5f) * CoverM);
                dirty = true;
            }
        }

        /// <summary>The highest road over a place (world y), or the sky's own word: under a roof or in a bore everything is.</summary>
        float High(float x, float z)
        {
            if (!Physics.Raycast(new Vector3(x, eye.y + 60f, z), Vector3.down, out var hit, 110f, RoadMask, QueryTriggerInteraction.Ignore)) return -1e4f;
            if (hit.rigidbody != null) return -1e4f;
            return WeatherShelter.Contains(hit.point + Vector3.up * 0.4f) ? 1e4f : hit.point.y;
        }

        void BuildOrder()
        {
            // nearest first
            var d = new float[N * N];
            for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) { int i = z * N + x; order[i] = (x + 32) | (z + 32) << 7; d[i] = (x - 31.5f) * (x - 31.5f) + (z - 31.5f) * (z - 31.5f); }
            System.Array.Sort(d, order);
        }

        /// <summary>How open to the sky a place is, 0..1 (1 where it is not known).</summary>
        static float OpenAt(Vector3 p)
        {
            if (Mathf.Max(Mathf.Abs(p.x - me.eye.x), Mathf.Abs(p.z - me.eye.z)) > N * CoverM * 0.5f - 2f * CoverM) return 1f;
            float u = p.x / CoverM - 0.5f, v = p.z / CoverM - 0.5f;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v); u -= i; v -= j;
            float h = Mathf.Lerp(Mathf.Lerp(me.HighAt(i, j), me.HighAt(i + 1, j), u), Mathf.Lerp(me.HighAt(i, j + 1), me.HighAt(i + 1, j + 1), u), v);
            return 1f - RoadSurface.SmoothStep01(CoverFrom, CoverTo, h - p.y);
        }
        float HighAt(int x, int z)
        {
            int t = Wrap(z) * N + Wrap(x);
            float floor = HeightBase;
            return hx[t] != x || hz[t] != z || high[t] == 0f ? floor : Mathf.Clamp(high[t], floor, floor + HeightSpan);
        }
        float HeightBase => Mathf.Floor(eye.y) - HeightUnder;

        /// <summary>Is a place under a road deck (or a roof or a bore) while showers are about?</summary>
        public static bool CoveredAt(Vector3 p) => Active && me != null && (OpenAt(p) < 0.5f || WeatherShelter.Contains(p));

        // ---- the texture --------------------------------------------------------------------------------------------------------

        void Upload()
        {
            if (tex == null)
            {
                tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true) { name = "Showers", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
                dirty = true; uploadAt = 0f;
            }
            Shader.SetGlobalTexture(Rain2.CoverTexId, tex);
            if (!dirty || (Time.unscaledTime < uploadAt && Time.unscaledTime > uploadAt - 1f)) return;
            uploadAt = Time.unscaledTime + 0.1f; dirty = false;
            float floor = HeightBase, k = 255f / HeightSpan;
            int ex = Mathf.FloorToInt(eye.x / CoverM), ez = Mathf.FloorToInt(eye.z / CoverM);
            for (int t = 0; t < N * N; t++)
            {
                bool here = high[t] != 0f && Mathf.Abs(hx[t] - ex) < N / 2 && Mathf.Abs(hz[t] - ez) < N / 2;
                float h = here ? (high[t] - floor) * k : 0f;
                pix[t * 4] = h <= 0f ? (byte)0 : h >= 255f ? (byte)255 : (byte)(h + 0.5f);
                pix[t * 4 + 2] = 255;
            }
            tex.SetPixelData(pix, 0);
            tex.Apply(false, false);
            Shader.SetGlobalVector(IdCover, new Vector4(1f / (N * CoverM), floor, HeightSpan, N * CoverM * 0.5f - 2f * CoverM));
        }

        // ---- what the rest of the game asks ----------------------------------------------------------------------------------------

        /// <summary>The road's water at a place: its own state, and what the showers have left on it.</summary>
        public static float Water(float own, Vector3 p)
        {
            if (!Active || me == null || Wettest <= 0f) return own;
            float s = Read(me.road, p.x, p.z);
            return s <= 0f ? own : own + (1f - own) * s * OpenAt(p);
        }
        /// <summary>...and the ground's.</summary>
        public static float Ground(float own, Vector3 p)
        {
            if (!Active || me == null) return own;
            float s = Read(me.ground, p.x, p.z);
            return s <= 0f ? own : own + (1f - own) * s * OpenAt(p);
        }
        /// <summary>The standing water a shower leaves at a place, as RAIN 2 counts it (PSXRain2At's level).</summary>
        public static float Standing(Vector3 p) =>
            !Active || me == null ? 0f : (0.6f + 0.4f * plan.peakHi) * RoadSurface.SmoothStep01(0.45f, 1f, Read(me.road, p.x, p.z) * OpenAt(p));

        /// <summary>The rain falling at a place now, 0..1.</summary>
        public static float RainAt(Vector3 p) => !Active || me == null ? 0f : Showers.RainAt(plan, me.alive, me.aliveN, new Vector2(p.x, p.z), T);

        /// <summary>The weather as it is where the camera is: what a screen that tells the weather says in the middle of a drive
        /// (the road and the ground here; the air keeps the day's word, SHOWERS).</summary>
        public static WeatherNow Here(WeatherNow w)
        {
            if (!Active || me == null) return w;
            w.road.water = Water(w.road.water, me.eye); w.bridge.water = Water(w.bridge.water, me.eye);
            w.groundWet = Ground(w.groundWet, me.eye);
            if (w.scenery != SceneryKind.Snow) w.scenery = w.groundWet > 0.35f ? SceneryKind.Wet : SceneryKind.Dry;
            return w;
        }
    }
}

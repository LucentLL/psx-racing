using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A ROOM THE CAR STANDS IN (envpacks-1224, the owner's three modular environments of 12-24: the dealership showroom, the service
    /// garage, the underground garage). One prefab a room, built by Editor/EnvRoomBuilder from the pack's pieces to a plan of our own,
    /// with its light worked out ahead: what a white sky outside puts on every surface, and what its own lamps do. This component weighs
    /// the two by the hour and the weather, lets the sun in through the windows, mixes the panorama the car's paint mirrors, and gives
    /// the car the light of the spot it stands on.
    ///
    /// The packs are bought and the repository is public, so neither they nor the built rooms are in it (tools/env-rooms.ps1): a build
    /// without them finds no prefab, <see cref="Load"/> answers null and every page is what it was before.
    /// </summary>
    public class EnvRoom : MonoBehaviour
    {
        [System.Serializable]
        public struct SpotLight
        {
            /// <summary>Where most of it comes from, and that share's colour; the rest from all round, and from above.</summary>
            public Vector3 dir;
            public Vector3 key, side, up;
        }

        public string room;
        [Header("The room (local axes, metres; the car's spot is the origin)")]
        public Vector3 boxMin, boxMax, eye = new Vector3(0f, 1.1f, 0f);
        public float camYaw, camPitch = 5f, fov = 32f, camBack = 7f, lookUp = 0f;
        /// <summary>The wall with the windows: normal into the room, distance, horizontal axis, the openings on it (u0 y0 u1 y1).</summary>
        public Vector3 winN = Vector3.right, winU = Vector3.forward;
        public float winD;
        public Vector4[] wins;
        /// <summary>The panorama of the car's spot by the day light alone and by the lamps alone: sqrt(light / range).</summary>
        public Texture2D panoDay, panoLamp;
        public Vector2 panoRange = Vector2.one;
        public SpotLight dayAt, lampAt;
        /// <summary>Drawn by the camera but not by the floor's mirror (the floors themselves).</summary>
        public Renderer[] floors;
        public Renderer sky;
        /// <summary>The street across the way, its sky cut out (tools/env-rooms-street.py): Resources/EnvRooms/street_[set]_[season]_[hour], read
        /// when the hour asks for it. <see cref="street"/>: a kit of PC142 and before held all four hours itself, in the fall.</summary>
        public string streetSet = "main";
        public Texture2D[] street;
        /// <summary>Its picture: degrees across, the foot and the top over the horizon.</summary>
        public Vector3 streetSpan = new Vector3(180f, -14f, 22f);
        /// <summary>Degrees the street is turned, so that its best stretch stands in the door; past its ends it comes back mirrored.</summary>
        public float streetTurn = 0f;
        /// <summary>Where the middle of the street stands, in turns.</summary>
        public float StreetMiddle => Mathf.Atan2(-winN.x, -winN.z) / (2f * Mathf.PI) + 0.5f + streetTurn / 360f;
        /// <summary>How far before the door the street's picture was taken from: the lot's depth less its own seven metres.</summary>
        public float streetBack = 3f;
        /// <summary>The lamp on the lot (place in the room, .w how strong) and the street's row (metres across from the picture's place, apart,
        /// high; how strong), out by day; their colour; the lot's own colour and its height. PSXRoomOut.cginc.</summary>
        public Vector4 outLamp, outRow = new Vector4(15.5f, 34f, 8.5f, 95f);
        /// <summary>(fallback) The two shops as PC142 had them: a kit whose rooms hold their four street pictures themselves. Their lamps outside
        /// (place in the room, .w how strong) and PC142's own shaders (PSX/Room142, PSX/RoomSky142) come with them.</summary>
        public Vector4[] outLamps;
        public bool Of142 => street != null && street.Length == 4;
        public Color outLampCol = new Color(1f, 0.81f, 0.56f), outGround = new Color(0.28f, 0.28f, 0.285f, 0f);
        public float outGroundY = -0.02f;
        /// <summary>Mixes the two panoramas (held here so a build has it: nothing else names it).</summary>
        public Shader panoShader;
        public float ceiling = 4f;
        /// <summary>How much of the lamps burns by day (a windowless room: all of it).</summary>
        public float lampsByDay = 0.75f;
        /// <summary>How much more daylight comes in than the bake's plain white sky gives: a small room behind one wide open door is lit by
        /// a sunny drive as well as by the sky. The street outside keeps its own brightness.</summary>
        public float dayGain = 1f;
        /// <summary>The light on the car's spot the picture is exposed for.</summary>
        public float expose = 0.68f;
        /// <summary>The spots over the car's place: its own light beside the room's (a dealer lights the car, not the floor).</summary>
        public float carGain = 1.3f;
        /// <summary>... and what is added to it by day, when the window wins from the lamps and the side toward us stands in the shade.</summary>
        public float carDay = 0.4f;

        /// <summary>The LAB row (LabCatalog): the rooms where a build has them. PSX_ROOMS=0 / 1.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_ROOMS") != "0";

        public static EnvRoom Load(string name, Transform parent, int layer = 0)
        {
            if (!On || string.IsNullOrEmpty(name)) return null;
            var p = PSXTexDecode.LoadPrefab("EnvRooms/" + name);
            if (p == null) return null;
            var go = Instantiate(p, parent, false);
            go.name = "Room " + name;
            return go.GetComponent<EnvRoom>();
        }

        /// <summary>Did this build get the rooms (the LAB row says so)?</summary>
        public static bool InBuild => PSXTexDecode.LoadPrefab("EnvRooms/Showroom") != null || PSXTexDecode.LoadPrefab("EnvRooms/Service") != null;

        // ------------------------------------------------------------------
        //  The hour
        // ------------------------------------------------------------------

        /// <summary>What the sky puts through a window at each hour (DAWN MORNING NOON AFTERNOON SUNSET DUSK NIGHT), beside lamps of 1.</summary>
        static readonly Color[] SkyLight =
        {
            new Color(0.34f, 0.40f, 0.58f), new Color(2.1f, 2.2f, 2.35f), new Color(3.0f, 3.0f, 3.0f), new Color(2.6f, 2.5f, 2.3f),
            new Color(1.25f, 0.92f, 0.78f), new Color(0.26f, 0.32f, 0.54f), new Color(0.022f, 0.028f, 0.045f),
        };
        static readonly Color[] SunLight =
        {
            new Color(0f, 0f, 0f), new Color(2.4f, 2.1f, 1.65f), new Color(2.9f, 2.75f, 2.45f), new Color(2.7f, 2.35f, 1.85f),
            new Color(1.9f, 0.95f, 0.42f), new Color(0f, 0f, 0f), new Color(0f, 0f, 0f),
        };
        /// <summary>The sun's height, and how far round it stands from straight in through the windows (the room's own lot, not a map's).</summary>
        static readonly float[] SunEl = { 2f, 27f, 52f, 36f, 9f, 0f, 0f }, SunAz = { -60f, -48f, -20f, 14f, 36f, 0f, 0f };

        public struct Hour { public int index, season; public float cover, precip; public bool snow; }

        Color day, lamp, sun;
        Vector3 sunDir;
        Color carKey, carSide, carUp;
        Vector3 carDir = Vector3.up;
        RenderTexture pano;
        Material panoMat, skyMat;
        int panoKey = -1;
        Hour now;
        Color dayOut;
        float exposure = 1f, outGlow;

        public Texture Pano => pano;
        public Color CarKey => carKey; public Color CarSide => carSide; public Color CarUp => carUp; public Vector3 CarDir => carDir;
        public float Exposure => exposure;

        static Color Mul(Vector3 a, Color b) => new Color(a.x * b.r, a.y * b.g, a.z * b.b, 1f);
        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>The room at an hour: everything that does not change from frame to frame.</summary>
        public void SetHour(Hour h)
        {
            now = h;
            int i = Mathf.Clamp(h.index, 0, SkyLight.Length - 1);
            var s = SkyLight[i];
            float g = Lum(s), k = h.cover * 0.8f;
            // a closed sky is grey and about half as bright; rain takes a little more
            s = Color.Lerp(s, new Color(g, g, g * 1.04f), k) * (1f - 0.45f * h.cover) * (1f - 0.2f * h.precip);
            bool dark = i == 0 || i >= 5;
            var plain = s; s *= dark ? 1f : dayGain;
            float burn = dark ? 1f : Mathf.Lerp(lampsByDay, 1f, h.cover * 0.6f);
            // the eye settles on the car's spot: most of the way, so a night still reads darker than a noon
            float at = Lum(Mul(dayAt.key + dayAt.side, s)) + Lum(Mul(dayAt.up, s)) * 0.5f
                     + (Lum(Mul(lampAt.key + lampAt.side, Color.white)) + Lum(Mul(lampAt.up, Color.white)) * 0.5f) * burn;
            exposure = Mathf.Pow(expose / Mathf.Max(at, 0.02f), 0.86f);
            day = s * exposure; dayOut = plain * exposure;
            lamp = Color.white * burn * exposure;
            lamp.a = burn * Mathf.Lerp(1f, Mathf.Clamp(exposure, 0.6f, 1.6f), 0.5f);
            // a photocell: full at night, half at dusk and dawn, out by day
            outGlow = i == 6 ? 1f : dark ? 0.5f : 0f;
            sun = SunLight[i] * exposure * Mathf.Clamp01(1f - h.cover * 1.5f) * (h.precip > 0f ? 0f : 1f);
            float el = SunEl[i] * Mathf.Deg2Rad, az = SunAz[i];
            var outward = Quaternion.AngleAxis(az, Vector3.up) * -winN;
            sunDir = (outward * Mathf.Cos(el) + Vector3.up * Mathf.Sin(el)).normalized;

            carKey = Mul(dayAt.key, day) + Mul(lampAt.key, lamp);
            carSide = Mul(dayAt.side, day) + Mul(lampAt.side, lamp);
            carUp = Mul(dayAt.up, day) + Mul(lampAt.up, lamp);
            var d = dayAt.dir * Lum(Mul(dayAt.key, day)) + lampAt.dir * Lum(Mul(lampAt.key, lamp));
            carDir = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.up;
            float gain = carGain + (dark ? 0f : carDay);
            carKey *= gain; carSide *= gain; carUp *= gain;
            panoKey = -1;
            Sky(i, h);
        }

        static readonly int SkyTexId = Shader.PropertyToID("_SkyTex");

        void Sky(int i, Hour h)
        {
            if (sky == null) return;
            if (skyMat == null) { skyMat = new Material(sky.sharedMaterial) { name = "RoomSky" }; sky.sharedMaterial = skyMat; }
            var p = TimeOfDay.At(i);
            string t = h.cover > 0.6f && i < 6 ? "sky_overcast" : i == 6 ? "sky_night_nomoon" : p.skyTex;
            var tex = Resources.Load<Texture2D>("Sky/" + t);
            if (tex == null) tex = Resources.Load<Texture2D>("Sky/" + p.skyTex);
            skyMat.SetTexture(SkyTexId, tex);
            skyMat.SetFloat("_SkyOn", tex != null ? 1f : 0f);
            // the sun of the photograph stands where ours does
            float az = Mathf.Atan2(sunDir.x, sunDir.z) * Mathf.Rad2Deg;
            skyMat.SetFloat("_SkyTurn", (p.skyTexAzimuth - az) / 360f);
            float b = Mathf.Clamp(Lum(dayOut) * 0.55f, 0.012f, 1.35f);   // outside is brighter than in by day, black by night
            skyMat.SetVector("_SkyMul", new Vector4(b, b, b, 1f));
            skyMat.SetColor("_SkyTop", p.skyTop); skyMat.SetColor("_SkyHor", p.skyHorizon);
            skyMat.SetColor("_Trees", (h.snow ? new Color(0.35f, 0.37f, 0.40f) : new Color(0.055f, 0.075f, 0.04f)) * (dayOut * 0.5f) + new Color(0.002f, 0.002f, 0.003f));
            skyMat.SetFloat("_Lights", i == 0 || i >= 5 ? 1f : 0f);

            // the street at the nearest hour it was taken at: a morning and an afternoon are the noon's, the dusk is the dawn's
            int[] of = { 0, 1, 1, 1, 2, 0, 3 };
            var st = StreetPic(of[i], h.season);
            if (st == null) { skyMat.SetVector(StreetMulId, Vector4.zero); return; }
            skyMat.SetTexture(StreetTexId, st);
            if (outGlow > 0f) skyMat.SetTexture(StreetNoonId, StreetPic(1, h.season));
            skyMat.SetVector("_StreetAt", new Vector4(StreetMiddle, 360f / streetSpan.x, streetSpan.y / 180f, 180f / (streetSpan.z - streetSpan.y)));
            // (a photograph of its own hour: as bright as it was taken, less what a closed sky takes and what the eye in here gives up)
            float m = (i == 1 ? 0.92f : i == 3 ? 0.95f : 1f) * (1f - 0.40f * h.cover) * (i >= 5 || i == 0 ? 0.8f : 1.12f);
            var c = i == 1 ? new Color(1f, 0.97f, 0.92f) : i == 3 ? new Color(1f, 0.95f, 0.86f) : i == 5 ? new Color(0.9f, 0.92f, 1f) : Color.white;
            skyMat.SetVector(StreetMulId, new Vector4(c.r * m, c.g * m, c.b * m, 1f));
        }
        static readonly string[] StreetHours = { "dawn", "noon", "sunset", "night" }, StreetSeasons = { "winter", "summer", "summer", "fall" };

        /// <summary>The street at one of its four hours (dawn, noon, sunset, night) in a season; one that was not taken: the fall's.</summary>
        public Texture2D StreetPic(int hour, int season)
        {
            if (Of142) return street[hour];
            string at = "EnvRooms/street_" + streetSet + "_";
            var t = Resources.Load<Texture2D>(at + StreetSeasons[Mathf.Clamp(season, 0, 3)] + "_" + StreetHours[hour]);
            if (t == null) t = Resources.Load<Texture2D>(at + "fall_" + StreetHours[hour]);
            return t != null ? t : street != null && street.Length == 4 ? street[hour] : null;
        }

        static readonly int StreetNoonId = Shader.PropertyToID("_StreetNoon"), StreetTexId = Shader.PropertyToID("_StreetTex"), StreetMulId = Shader.PropertyToID("_StreetMul");

        /// <summary>How much of the room the paint mirrors: the share, the brightness it rises to one between, the floor's share of that.</summary>
        public Vector4 paintHolds = new Vector4(0.55f, 1.1f, 2.0f, 0.5f);

        // ------------------------------------------------------------------
        //  The frame
        // ------------------------------------------------------------------

        static readonly int DayId = Shader.PropertyToID("_RoomDay"), LampId = Shader.PropertyToID("_RoomLamp"),
            BoxMinId = Shader.PropertyToID("_RoomBoxMin"), BoxMaxId = Shader.PropertyToID("_RoomBoxMax"), EyeId = Shader.PropertyToID("_RoomEye"),
            SunDirId = Shader.PropertyToID("_RoomSunDir"), SunColId = Shader.PropertyToID("_RoomSunCol"),
            PlaneId = Shader.PropertyToID("_RoomWinPlane"), WinUId = Shader.PropertyToID("_RoomWinU"),
            CarId = Shader.PropertyToID("_RoomCar"), CarSizeId = Shader.PropertyToID("_RoomCarSize"), WheelId = Shader.PropertyToID("_RoomWheel"),
            PanoGainId = Shader.PropertyToID("_RoomPanoGain"),
            MirrorId = Shader.PropertyToID("_RoomMirror"), MirrorOnId = Shader.PropertyToID("_RoomMirrorOn");
        static readonly int[] WinIds =
        {
            Shader.PropertyToID("_RoomWin0"), Shader.PropertyToID("_RoomWin1"), Shader.PropertyToID("_RoomWin2"), Shader.PropertyToID("_RoomWin3"),
        };

        static Vector4 V(Vector3 v, float w) => new Vector4(v.x, v.y, v.z, w);

        /// <summary>The room's own globals, before its frame. The car as a box for its shadow in the sun: yaw in degrees, size in metres.</summary>
        /// <param name="wheels">Where its tires touch the floor: half the track, front axle, rear axle, half a tire's width (0: it has none on).</param>
        public void Push(float carYaw, Vector3 carSize, Vector4 wheels = default)
        {
            var o = transform.position;
            Shader.SetGlobalVector(DayId, day); Shader.SetGlobalVector(LampId, lamp);
            Shader.SetGlobalVector(BoxMinId, V(o + boxMin, 1f)); Shader.SetGlobalVector(BoxMaxId, V(o + boxMax, 1f));
            Shader.SetGlobalVector(EyeId, V(o + eye, 0f));
            Shader.SetGlobalFloat(PanoGainId, 1f / Mathf.Max(0.1f, paintHolds.x));
            Outside(outGlow);
            bool shines = wins != null && wins.Length > 0 && Lum(sun) > 0.01f;
            Shader.SetGlobalVector(SunDirId, sunDir);
            Shader.SetGlobalVector(SunColId, new Vector4(sun.r, sun.g, sun.b, shines ? 1f : 0f));
            Shader.SetGlobalVector(PlaneId, V(winN, winD + Vector3.Dot(o, winN)));
            Shader.SetGlobalVector(WinUId, V(winU, 0f));
            float along = Vector3.Dot(o, winU);
            for (int i = 0; i < 4; i++)
            {
                var w = wins != null && i < wins.Length ? wins[i] : Vector4.zero;
                if (w.z > w.x) w += new Vector4(along, o.y, along, o.y);
                Shader.SetGlobalVector(WinIds[i], w);
            }
            float a = carYaw * Mathf.Deg2Rad;
            Shader.SetGlobalVector(CarId, new Vector4(o.x, o.y, o.z, a));
            Shader.SetGlobalVector(WheelId, wheels);
            Shader.SetGlobalVector(CarSizeId, V(carSize * 0.5f, carSize.sqrMagnitude > 0.1f ? 1f : 0f));
        }

        /// <summary>What lies outside, its lamps at a share of their strength (0: out).</summary>
        public void Outside(float glow)
        {
            var o = transform.position;
            if (Of142)
            {
                Vector4 At(int i)
                {
                    if (outLamps == null || i >= outLamps.Length) return new Vector4(0f, 1f, 0f, 0f);
                    var l = outLamps[i]; return new Vector4(o.x + l.x, o.y + l.y, o.z + l.z, l.w);
                }
                Shader.SetGlobalVector(Out0Id, At(0)); Shader.SetGlobalVector(Out1Id, At(1));
                var c0 = outLampCol.linear * glow; var g0 = outGround.linear;
                Shader.SetGlobalVector(OutColId, new Vector4(c0.r, c0.g, c0.b, glow > 0f && outLamps != null && outLamps.Length > 0 ? 1f : 0f));
                Shader.SetGlobalVector(OutGroundId, new Vector4(g0.r, g0.g, g0.b, o.y + outGroundY));
                return;
            }
            Shader.SetGlobalVector(Out0Id, new Vector4(o.x + outLamp.x, o.y + outLamp.y, o.z + outLamp.z, outLamp.w));
            var c = outLampCol.linear * glow; var g = outGround.linear;
            Shader.SetGlobalVector(OutColId, new Vector4(c.r, c.g, c.b, glow > 0f ? 1f : 0f));
            Shader.SetGlobalVector(OutGroundId, new Vector4(g.r, g.g, g.b, o.y + outGroundY));
            // the picture's place: straight out from the middle of the windows, looking the way its own middle stands
            var at = o - winN * (Mathf.Abs(winD) + streetBack);
            float a = (StreetMiddle - 0.5f) * 2f * Mathf.PI;
            Shader.SetGlobalVector(StreetAtId, new Vector4(at.x, at.z, Mathf.Sin(a), Mathf.Cos(a)));
            Shader.SetGlobalVector(StreetRowId, outRow);
        }
        static readonly int Out0Id = Shader.PropertyToID("_RoomOut0"), Out1Id = Shader.PropertyToID("_RoomOut1"), OutColId = Shader.PropertyToID("_RoomOutCol"), OutGroundId = Shader.PropertyToID("_RoomOutGround"),
            StreetAtId = Shader.PropertyToID("_RoomStreetAt"), StreetRowId = Shader.PropertyToID("_RoomStreetRow");

        public static void MirrorOn(RenderTexture rt)
        {
            Shader.SetGlobalTexture(MirrorId, rt);
            Shader.SetGlobalFloat(MirrorOnId, rt != null ? 1f : 0f);
        }

        /// <summary>The share of the car standing in the sun that comes in (nine points of it), for the car's own light.</summary>
        public float CarInSun(float carYaw, Vector3 size)
        {
            if (wins == null || Lum(sun) < 0.01f) return 0f;
            float ln = Vector3.Dot(sunDir, winN);
            if (ln > -1e-3f) return 0f;
            int n = 0;
            var q = Quaternion.Euler(0f, carYaw, 0f);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var p = q * new Vector3(x * size.x * 0.4f, size.y * 0.6f, z * size.z * 0.4f);
                    float t = -(Vector3.Dot(p, winN) - winD) / ln;
                    var h = p + sunDir * t;
                    float u = Vector3.Dot(h, winU);
                    foreach (var w in wins) if (u > w.x && u < w.z && h.y > w.y && h.y < w.w) { n++; break; }
                }
            return n / 9f;
        }
        public Color SunColor => sun;
        public Vector3 SunDir => sunDir;

        /// <summary>The panorama the paint and the room's own polish mirror, mixed once an hour.</summary>
        public Texture MixPano()
        {
            if (panoDay == null || panoLamp == null) return null;
            int key = now.index * 1000 + Mathf.RoundToInt(now.cover * 50f) * 10 + Mathf.RoundToInt(now.precip * 9f);
            if (pano != null && panoKey == key && pano.IsCreated()) return pano;
            if (pano == null)
            {
                int to = PlatformProfile.PC || Application.isEditor ? 1 : 2;
                bool small = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float);
                pano = new RenderTexture(panoDay.width / to, panoDay.height / to, 0, small ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGBHalf)
                {
                    name = "RoomPano", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear,
                    wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp,
                };
                pano.Create();
            }
            if (panoMat == null) panoMat = new Material(panoShader != null ? panoShader : Shader.Find("Hidden/PSX/RoomPano"));
            panoMat.SetTexture("_Day", panoDay); panoMat.SetTexture("_Lamp", panoLamp);
            panoMat.SetVector("_WDay", (Vector4)(day * panoRange.x)); panoMat.SetVector("_WLamp", (Vector4)(new Color(lamp.r, lamp.g, lamp.b) * panoRange.y));
            panoMat.SetVector("_Hold", paintHolds);
            Graphics.Blit(null, pano, panoMat);
            panoKey = key;
            return pano;
        }

        void OnDestroy()
        {
            void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            if (pano != null) pano.Release();
            Kill(pano); Kill(panoMat); Kill(skyMat);
        }
    }
}

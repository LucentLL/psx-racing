using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE ROAD SURFACE (asphalt-1221, 2026-12-21; Shaders/PSXAsphalt.cginc says what is drawn and why).
    ///
    /// The HD tier's asphalt (the Windows build): a road's tone from the owner's own photographs, stones at a real
    /// stone's size in world metres, paler wheel paths and a darker oil line in every lane, older shoulders, tar-sealed
    /// cracks, utility cuts, a tone per paving job - instead of one flat, nearly black sheet. A LIVE switch: the LAB row
    /// "asphalt" (PSX_ASPHALT), no tile and no scene is built for it.
    ///
    /// What this class does: says which lanes a road texture was painted with (<see cref="LaneOf"/>: the city's profile
    /// table, a track's ladder), hands it to the material when TextureHD puts the road base on it (<see cref="Dress"/>),
    /// binds the two data sheets and pushes the one global (<see cref="Push"/>); which road a piece of the city's asphalt
    /// belongs to, and so its age, is <see cref="AsphaltRoads"/>'s. Off, _PSXAsph.x is 0 and PSX/Lit takes
    /// the path it always took; nothing runs per frame either way.
    ///
    /// THE MOUNTAIN STAGES AND THE CIRCUITS have no HD road of their own (256 texels across, 2.5 to 4 cm each, point
    /// sampled: "soft at 1080p in every season"). While the switch is on, their roads (city_road_track_*) are drawn on the
    /// same HD base with the paint cut from their own texture: EYES' row "trackroadhd" (TextureHD.TrackRoads), which this
    /// one brings with it; while both are off they keep the texture they had.
    /// </summary>
    public static class AsphaltLook
    {
        public const string EnvName = "PSX_ASPHALT";
        /// <summary>ON since PC137: the owner on it, 12-22: "New HD asphalt looks great, but a little repetitive".</summary>
        public static bool Default => true;

        static bool on = Start();
        static bool Start()
        {
            string e = System.Environment.GetEnvironmentVariable(EnvName);
            return string.IsNullOrEmpty(e) ? Default : e != "0";
        }

        /// <summary>The switch (the LAB row writes it).</summary>
        public static bool On
        {
            get => on;
            [UnityEngine.Scripting.Preserve]
            set { if (on == value) return; on = value; Apply(); }
        }

        /// <summary>THE AGES (12-22, his words: "New asphalt would be darker with fewer damages"): new, middle and old roads.
        /// Off: every road as its texture was laid (two tones). Live: the LAB row "asphalt_ages".</summary>
        public const string AgesEnv = "PSX_ASPHALT_AGES";
        static bool ages = Flag(AgesEnv);
        public static bool Ages
        {
            get => ages;
            [UnityEngine.Scripting.Preserve]
            set { if (ages == value) return; ages = value; Push(); }
        }

        /// <summary>NO BLOCK LIKE THE LAST (12-22: "a little repetitive"): cracks, cuts and stains count along the whole road.
        /// Off: every block counts from its own start, and so begins with the same ones. Live: the LAB row "asphalt_vary".</summary>
        public const string VaryEnv = "PSX_ASPHALT_VARY";
        static bool vary = Flag(VaryEnv);
        public static bool Vary
        {
            get => vary;
            [UnityEngine.Scripting.Preserve]
            set { if (vary == value) return; vary = value; Push(); }
        }

        static bool Flag(string env) => System.Environment.GetEnvironmentVariable(env) != "0";

        /// <summary>Tools: the tone and the grain's contrast against the shader's own numbers; 1 = the ages in flat colours.</summary>
        public static float ToneGain = 1f, GrainGain = 1f, AgeView = 0f;

        const string CracksRes = "AsphaltCracks", NoiseRes = "AsphaltNoise";
        static Texture2D cracks, noise;
        static bool tried;
        static readonly int AsphId = Shader.PropertyToID("_PSXAsph"), CracksId = Shader.PropertyToID("_PSXAsphCracks"), NoiseId = Shader.PropertyToID("_PSXAsphNoise"),
                            LaneId = Shader.PropertyToID("_RoadLane"), Lane2Id = Shader.PropertyToID("_RoadLane2");

        /// <summary>Flip: the global, and the tracks' roads on or off the HD base.</summary>
        public static void Apply()
        {
            Push();
            if (TextureHD.Want) TextureHD.RefreshTracks();
        }

        /// <summary>The two sheets (once, on the first road that wants them) and the global. Safe to call at any time;
        /// a missing sheet leaves the switch off.</summary>
        public static void Push()
        {
            bool want = on && TextureHD.Want && Sheets();
            if (want)
            {
                Shader.SetGlobalTexture(CracksId, cracks);
                Shader.SetGlobalTexture(NoiseId, noise);
            }
            AsphaltRoads.Want(want && (ages || vary));
            Shader.SetGlobalVector(AsphId, new Vector4(want ? 1f : 0f, ToneGain, GrainGain, (AgeView > 0.5f ? 1f : 0f) + (ages ? 0f : 2f) + (vary ? 0f : 4f)));
        }

        static bool Sheets()
        {
            if (cracks != null && noise != null) return true;
            if (tried) return false;
            tried = true;
            cracks = Read(CracksRes); noise = Read(NoiseRes);
            bool ok = cracks != null && noise != null;
            if (ok) Debug.Log($"[AsphaltLook] road surface on: cracks {cracks.width} x {cracks.height}, noise {noise.width}, {cracks.mipmapCount} mips");
            else Debug.LogWarning("[AsphaltLook] a sheet is missing: the road stays as it was");
            return ok;
        }

        /// <summary>A PNG kept as bytes (linear data, so no import setting of any project can bend it), with mips.</summary>
        static Texture2D Read(string res)
        {
            var ta = Resources.Load<TextAsset>(res);
            if (ta == null) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = res, hideFlags = HideFlags.DontSave };
            if (!t.LoadImage(ta.bytes, false)) { Object.Destroy(t); return null; }
            t.wrapMode = TextureWrapMode.Repeat; t.filterMode = FilterMode.Trilinear; t.anisoLevel = 8;
            t.Apply(true, true);
            Resources.UnloadAsset(ta);
            return t;
        }

        static readonly Dictionary<string, (Vector4 a, Vector4 b)> lanes = new Dictionary<string, (Vector4, Vector4)>();

        /// <summary>The two vectors PSX/Lit reads for a road drawn from <paramref name="tex"/> (zero: not asphalt).</summary>
        public static void VectorsFor(string tex, out Vector4 lane, out Vector4 lane2)
        {
            if (tex != null && lanes.TryGetValue(tex, out var v)) { lane = v.a; lane2 = v.b; return; }
            if (!LaneOf(tex, out lane, out lane2)) { lane = Vector4.zero; lane2 = new Vector4(0f, City.CityMeshes.RoadVTile, -1f, 0f); }
            if (tex != null) lanes[tex] = (lane, lane2);
        }

        /// <summary>
        /// The lanes a road texture is painted with. lane = (left shoulder m, a lane's width m, lanes, kind: 1 new
        /// asphalt, 2 old, 3 sun-bleached); lane2 = (the road's width m, metres a v unit, the centre turn lane's number
        /// or -1, a seed); lanes 0 = a plain slab, -1 = a stage's side road or lot, whose mesh says how wide it is, where its
        /// mouth is on the race road and where its own pavement begins (PSXRacingBuilder.StageSideRoads.SideAge; a scene
        /// built before 12-23 says nothing: a slab). The city's from RoadProfiles - every lane of a profile, the centre turn lane included, lies
        /// one LaneM after the next from the left shoulder - and a track's from the painter's own ladder.
        /// </summary>
        public static bool LaneOf(string tex, out Vector4 lane, out Vector4 lane2)
        {
            lane = Vector4.zero; lane2 = new Vector4(0f, City.CityMeshes.RoadVTile, -1f, 0f);
            const string Head = "city_road_", New = "_asphalt_new", Old = "_asphalt_old", Pale = "lurepale_";
            if (string.IsNullOrEmpty(tex) || !tex.StartsWith(Head)) return false;
            bool isNew = tex.EndsWith(New);
            if (!isNew && !tex.EndsWith(Old)) return false;
            string key = tex.Substring(Head.Length, tex.Length - Head.Length - New.Length);
            float kind = isNew ? 1f : 2f;
            if (key.StartsWith(Pale)) { key = key.Substring(Pale.Length); kind = 3f; }
            else if (key.StartsWith("track_" + Pale)) { key = "track_" + key.Substring(6 + Pale.Length); kind = 3f; }
            float seed = SeedOf(key);
            if (key == "junction")
            {
                // a plain slab: world metres / 12 both ways (Lake Lure's town streets / 6), no lanes
                float m = kind > 2.5f ? 6f : 12f;
                lane = new Vector4(0f, 1f, 0f, kind); lane2 = new Vector4(m, m, -1f, seed);
                return true;
            }
            if (key.StartsWith("track_" + SideKey))
            {
                // a side road's blacktop: the race road's surface without its paint, laid along it; and that road's seed, so
                // its mouth and a lot can ask how old the race road is beside them
                string of = key.Substring(6 + SideKey.Length);
                if (of.StartsWith(Pale)) { of = of.Substring(Pale.Length); kind = 3f; }
                lane = new Vector4(0f, 1f, -1f, kind); lane2 = new Vector4(SideWidthM, City.CityMeshes.RoadVTile, -1f, SeedOf("track_" + of) + StageSeed);
                return true;
            }
            if (key.StartsWith("track_"))
            {
                var part = key.Substring(6).Split('_');
                if (!int.TryParse(part[0], out int w10) || w10 < 30) return false;
                bool ow = System.Array.IndexOf(part, "ow") >= 0;
                float total = w10 * 0.1f;
                Ladder(total, ow, out int per, out float sh, out float lm);
                lane = new Vector4(sh, lm, ow ? per : per * 2, kind);
                lane2 = new Vector4(total, City.CityMeshes.RoadVTile, -1f, seed + StageSeed);
                return true;
            }
            foreach (var p in City.RoadProfiles.All)
                if (p.key == key)
                {
                    lane = new Vector4(p.shl, City.RoadProfiles.LaneM, p.lanes, kind);
                    lane2 = new Vector4(p.Width, City.CityMeshes.RoadVTile, p.turnLane ? (p.lanes - 1) / 2 : -1f, CitySeed);
                    return true;
                }
            return false;
        }

        /// <summary>A road's own seed, 0..60. A track's texture without edge lines is the same road's as the one with them (12-22: the
        /// two had a seed each, so a stage's age and cracks began anew wherever its edge lines stop).</summary>
        static float SeedOf(string key)
        {
            const string NoEdge = "_noedge";
            float seed = 0f;
            foreach (char ch in key.EndsWith(NoEdge) ? key.Substring(0, key.Length - NoEdge.Length) : key) seed = Mathf.Repeat(seed * 7f + ch, 61f);
            return seed;
        }

        /// <summary>A stage's side roads (PSXRacingBuilder.SidePlainTex, city_road_track_side_*): the texture's name after "track_", and the
        /// metres one repeat of it is laid across (its V is the race road's).</summary>
        public const string SideKey = "side_";
        public const float SideWidthM = 3.2f;

        /// <summary>A stage's or a circuit's seeds are past the city's (0..60): its road's vertices carry no number (AsphaltRoads.cs),
        /// and PSX/Lit reads none from them, whatever their colour holds.</summary>
        const float StageSeed = 100f;
        /// <summary>One seed for every road of the city, whatever its lanes: a street that widens for a turn lane is still the same
        /// paving (a seed per profile began a new age and new cracks at 2,089 such places). Which road it is, its number says.</summary>
        const float CitySeed = 23f;

        /// <summary>The track painter's lane ladder (PSXRacingBuilder.TrackLaneLadder, an editor file): as many 12 ft lanes
        /// as leave 0.4 m of shoulder or more; a road too narrow for them has none and its lanes fitted.</summary>
        static void Ladder(float total, bool oneWay, out int per, out float shoulder, out float laneM)
        {
            const float L = City.RoadProfiles.LaneM;
            per = 1;
            shoulder = Mathf.Max(0f, (total - (oneWay ? L : L * 2f)) * 0.5f);
            for (int n = 2; n <= 4; n++)
            {
                float sh = (total - n * (oneWay ? L : L * 2f)) * 0.5f;
                if (sh < 0.4f || sh >= shoulder) continue;
                per = n; shoulder = sh;
            }
            float fitted = (total - 2f * shoulder) / (oneWay ? per : per * 2);
            laneM = fitted < L - 1e-4f ? fitted : L;
        }

        /// <summary>The property ids, for TextureHD's writer (it keeps a material asset clean in the editor).</summary>
        internal static int LaneProp => LaneId;
        internal static int Lane2Prop => Lane2Id;
    }
}

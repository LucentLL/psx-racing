using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// The prefab side of the city's buildings: real models (houses, trailers,
    /// restaurants, mid-rise blocks) that stand where CityBuildings decides,
    /// streamed in and out with their tile.
    ///
    /// One table, used from three places, which is the point of it existing:
    /// CityBuildings reads the FOOTPRINTS so the corridor/occupancy tests use
    /// the real lot size, CityWorld reads the RESOURCE names to instantiate,
    /// and the editor prop baker asserts it baked a prefab for every row. A
    /// kind that is missing its prefab degrades to nothing at runtime — the
    /// lot stays empty rather than throwing — and the self-test is what makes
    /// that an error a build cannot ship with.
    /// </summary>
    public static class CityProps
    {
        public struct Def
        {
            public string res;          // Resources path
            public float w, d, h;       // FINAL metres, i.e. after scale
            public float sink;          // metres buried below GroundY
            public float yawOffsetDeg;  // model front → +Z correction
            /// <summary>Baked into the prefab by the prop baker. The house pack
            /// ships ~1.23x oversized — measured against its own interior doors,
            /// which are the one feature with a real-world size — and an
            /// oversized building next to a correctly-sized car makes the CAR
            /// look wrong. 0 means 1.</summary>
            public float scale;
            public float Scale => scale > 0.01f ? scale : 1f;
            /// <summary>Leftover item 6: the model's own lowest course over its
            /// pivot, as the prop baker measures it ("model base" in the scene
            /// build's log): the house 0.59 m, the trailers 0.24. The visible
            /// foundation of a seated prop runs from here down to the ground.</summary>
            public float baseM;
        }

        /// <summary>
        /// The house pack's own correction, from GarageSceneBuilder's door
        /// measurement: its interior doors are 2.51 m against a real 2.03.
        /// Applied to the residential models and to the single-storey
        /// restaurant, whose 6.5 m parapet was a storey and a half too tall.
        /// The multi-storey blocks are left alone — 13.5 m over four floors is
        /// already right, and scaling them would make their floors 2.7 m.
        /// </summary>
        public const float PackScale = 0.81f;

        /// <summary>
        /// THE FOUNDATION SKIRT (the prop baker's AddSkirt): a concrete band
        /// under every prop, from <see cref="SkirtTuckM"/> up inside the
        /// MODEL'S OWN LOWEST COURSE down to this far below the pivot.
        ///
        /// It used to run from 5 cm above the pivot, whatever the model: the
        /// house pack's house stands on a 0.6 m plinth above its pivot (0.74 m
        /// before PackScale), so every city house showed a 0.55 m slot of
        /// daylight between the top of its foundation and the bottom of its
        /// walls - and with its 0.30 m sink the foundation's top was BELOW the
        /// ground at the lot's high corner, so the house hovered 0.3 m over
        /// the grass there ("some houses are floating above their
        /// foundations", 2026-09-30). The trailers stood 0.19 m clear of theirs.
        ///
        /// A lot whose drawn ground falls further below its seat than the
        /// skirt reaches (its sink plus this, less a hand's breadth) is left
        /// empty (CityWorld): a house on stilts at one corner is worse than a
        /// bare yard.
        /// </summary>
        public const float SkirtDepthM = 3.0f;
        /// <summary>How far the skirt's top tucks up inside the model's lowest course.</summary>
        public const float SkirtTuckM = 0.08f;

        /// <summary>The most the drawn ground may fall below a prop's seat
        /// across its lot before the skirt stops reaching it.</summary>
        public static float MaxFallM(Def def) => def.sink + SkirtDepthM - 0.15f;

        public const byte House = 1;
        public const byte Trailer0 = 2;
        public const byte Trailer1 = 3;
        public const byte Trailer2 = 4;
        public const byte Block0 = 5;   // 5..12 are the eight mid-rise shells
        public const byte Burger = 20;
        public const byte Pizzeria = 21;
        /// <summary>30..47 are the skyscraper pack's eighteen towers — eight
        /// families, each in a tall and a short cut. Uptown Charlotte was
        /// procedural boxes wearing a photographed facade, which is fine at
        /// four storeys and reads as a painted slab at thirty.</summary>
        public const byte Tower0 = 30;
        public const int TowerCount = 18;

        public static bool IsFood(byte kind) => kind == Burger || kind == Pizzeria;
        /// <summary>One of the owner's pack towers on a real lot (CityBuildings.SubstituteTowers).</summary>
        public static bool IsTower(byte kind) => kind >= Tower0 && kind < Tower0 + TowerCount;
        /// <summary>A house or a trailer: a home on a yard (leftover item 6).</summary>
        public static bool IsHome(byte kind) => kind >= House && kind <= Trailer2;

        /// <summary>Shop sign, for the HUD's nearest-food cue and the order
        /// screen. Here rather than on DriveThru because the HUD has to name a
        /// restaurant it has not reached yet, which means naming it from the
        /// map rather than from the component standing in it.</summary>
        public static string FoodName(byte kind) =>
            kind == Burger ? "STACK BURGER" : kind == Pizzeria ? "SLICE HOUSE" : "";

        // yawOffsetDeg = 180 on every row: the whole pack models its fronts
        // toward Blender -Y, which lands at Unity -Z — and the placement code
        // points +Z at the road. Verified off the first preview pass, where
        // every restaurant politely showed the street its back.
        public static readonly Dictionary<byte, Def> Defs = new Dictionary<byte, Def>
        {
            [House]    = new Def { res = "CityProps/house_simple", w = 11.7f, d = 16.4f, h = 7.4f, sink = 0.30f, yawOffsetDeg = 180f, scale = PackScale, baseM = 0.59f },
            [Trailer0] = new Def { res = "CityProps/trailer_00", w = 4.9f, d = 12.2f, h = 3.2f, sink = 0.20f, yawOffsetDeg = 180f, scale = PackScale, baseM = 0.24f },
            [Trailer1] = new Def { res = "CityProps/trailer_02", w = 4.8f, d = 12.2f, h = 3.3f, sink = 0.20f, yawOffsetDeg = 180f, scale = PackScale, baseM = 0.24f },
            [Trailer2] = new Def { res = "CityProps/trailer_05", w = 4.8f, d = 12.3f, h = 3.2f, sink = 0.20f, yawOffsetDeg = 180f, scale = PackScale, baseM = 0.24f },
            [Block0 + 0] = new Def { res = "CityProps/city_building_03", w = 18.7f, d = 12.6f, h = 13.5f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 1] = new Def { res = "CityProps/city_building_05", w = 16.0f, d = 12.4f, h = 13.5f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 2] = new Def { res = "CityProps/city_building_08", w = 19.6f, d = 14.1f, h = 18.5f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 3] = new Def { res = "CityProps/city_building_11", w = 14.3f, d = 11.7f, h = 14.6f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 4] = new Def { res = "CityProps/city_building_15", w = 18.0f, d = 13.4f, h = 13.5f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 5] = new Def { res = "CityProps/city_building_16", w = 18.6f, d = 14.3f, h = 18.4f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 6] = new Def { res = "CityProps/city_building_17", w = 16.4f, d = 12.5f, h = 13.5f, sink = 0.45f, yawOffsetDeg = 180f },
            [Block0 + 7] = new Def { res = "CityProps/city_building_18", w = 17.7f, d = 12.8f, h = 13.0f, sink = 0.45f, yawOffsetDeg = 180f },
            [Burger]   = new Def { res = "CityProps/burger_drive", w = 21.7f, d = 36.3f, h = 5.6f, sink = 0.25f, yawOffsetDeg = 180f, scale = PackScale },
            [Pizzeria] = new Def { res = "CityProps/pizzeria", w = 21.4f, d = 10.8f, h = 11.5f, sink = 0.25f, yawOffsetDeg = 180f },

            // Measured, not guessed (PSX Racing/Measure Skyscrapers): the pack
            // is already at real-world scale — 33 m floorplates and a 125 m
            // tallest — so no PackScale correction, unlike the house pack.
            //
            // NEGATIVE sink, which looks like a typo and is not. Every model in
            // this pack pivots half a metre ABOVE its own base, so seating the
            // origin on GroundY would already bury it 0.5 m; -0.15 lifts it back
            // to a 0.35 m foundation, which is what the baked skirt is sized to
            // cover on the low corner of a slope.
            //
            // Square footprints, so yawOffsetDeg is moot and left at 0.
            [(byte)(Tower0 +  0)] = new Def { res = "CityProps/tower_01_1", w = 25f, d = 25f, h = 73f, sink = -0.15f },
            [(byte)(Tower0 +  1)] = new Def { res = "CityProps/tower_01_2", w = 25f, d = 25f, h = 37f, sink = -0.15f },
            [(byte)(Tower0 +  2)] = new Def { res = "CityProps/tower_01_3", w = 49f, d = 49f, h = 73f, sink = -0.15f },
            [(byte)(Tower0 +  3)] = new Def { res = "CityProps/tower_01_4", w = 49f, d = 49f, h = 37f, sink = -0.15f },
            [(byte)(Tower0 +  4)] = new Def { res = "CityProps/tower_02_1", w = 33f, d = 33f, h = 97f, sink = -0.15f },
            [(byte)(Tower0 +  5)] = new Def { res = "CityProps/tower_02_2", w = 33f, d = 33f, h = 49f, sink = -0.15f },
            [(byte)(Tower0 +  6)] = new Def { res = "CityProps/tower_03_1", w = 29f, d = 29f, h = 97f, sink = -0.15f },
            [(byte)(Tower0 +  7)] = new Def { res = "CityProps/tower_03_2", w = 29f, d = 29f, h = 49f, sink = -0.15f },
            [(byte)(Tower0 +  8)] = new Def { res = "CityProps/tower_04_1", w = 33f, d = 33f, h = 125f, sink = -0.15f },
            [(byte)(Tower0 +  9)] = new Def { res = "CityProps/tower_04_2", w = 33f, d = 33f, h = 63f, sink = -0.15f },
            [(byte)(Tower0 + 10)] = new Def { res = "CityProps/tower_05_1", w = 33f, d = 33f, h = 121f, sink = -0.15f },
            [(byte)(Tower0 + 11)] = new Def { res = "CityProps/tower_05_2", w = 33f, d = 33f, h = 61f, sink = -0.15f },
            [(byte)(Tower0 + 12)] = new Def { res = "CityProps/tower_06_1", w = 33f, d = 33f, h = 121f, sink = -0.15f },
            [(byte)(Tower0 + 13)] = new Def { res = "CityProps/tower_06_2", w = 33f, d = 33f, h = 61f, sink = -0.15f },
            [(byte)(Tower0 + 14)] = new Def { res = "CityProps/tower_07_1", w = 33f, d = 33f, h = 121f, sink = -0.15f },
            [(byte)(Tower0 + 15)] = new Def { res = "CityProps/tower_07_2", w = 33f, d = 33f, h = 61f, sink = -0.15f },
            [(byte)(Tower0 + 16)] = new Def { res = "CityProps/tower_08_1", w = 65f, d = 65f, h = 73f, sink = -0.15f },
            [(byte)(Tower0 + 17)] = new Def { res = "CityProps/tower_08_2", w = 65f, d = 65f, h = 37f, sink = -0.15f },
        };

        static readonly Dictionary<byte, GameObject> cache = new Dictionary<byte, GameObject>();
        static readonly HashSet<byte> warned = new HashSet<byte>();

        public static GameObject Prefab(byte kind)
        {
            if (cache.TryGetValue(kind, out var go)) return go;
            if (!Defs.TryGetValue(kind, out var def)) return null;
            go = PSXTexDecode.LoadPrefab(def.res);
            if (go == null && warned.Add(kind))
                Debug.LogWarning("[City] prop prefab missing: " + def.res +
                                 " — run the scene build to bake CityProps.");
            cache[kind] = go;
            return go;
        }

        // ---- the city variants (Charlotte WP-07) ------------------------
        //
        // The streamed city stands up a CHEAPER copy of the props that cost
        // it the most draw calls: the house (13 draws) and the trailers (9)
        // as one atlased mesh each, the two restaurants (about 350 and 400)
        // as a merged shell with the room drawn only from inside the building
        // or through an open door (CityPropInterior). Baked by CityPropBaker
        // beside the full prefabs.
        // Everywhere else - the Emerald Isle beach town, the house and town
        // scenes, which build from the FBXs or the full prefabs - is as it was.

        /// <summary>Resources folder of the city variants.</summary>
        public const string CityVariantDir = "CityProps/City/";

        /// <summary>The kinds that have a city variant.</summary>
        public static bool HasCityVariant(byte kind) =>
            kind == House || (kind >= Trailer0 && kind <= Trailer2) || IsFood(kind);

        /// <summary>The budget probe's A/B switch: false stands the full
        /// prefabs up in the city, as before WP-07.</summary>
        public static bool UseCityVariants = true;

        static readonly Dictionary<byte, GameObject> cityCache = new Dictionary<byte, GameObject>();

        /// <summary>
        /// City perf round 1 (2026-10-30): every model the city's lots stand,
        /// loaded at LOAD. A prefab loaded on the first tile that stands one
        /// (its meshes, its atlas and pack textures through PSXTexDecode) cost
        /// that tile's stand-up 316 ms in ONE frame in the editor
        /// (Editor/HitchProbe.cs: "props 316.2"); a browser pays more. Called by
        /// CityWorld.EnsureInit behind the loading screen; what loads is what
        /// the tiles would have loaded, once each.
        /// </summary>
        public static int WarmCity(Dictionary<long, List<CityBuildings.B>> buildings)
        {
            if (buildings == null) return 0;
            var kinds = new HashSet<byte>();
            foreach (var kv in buildings)
                foreach (var b in kv.Value)
                    if (b.kind != 0 && !b.gone) kinds.Add(b.kind);
            int n = 0;
            foreach (var k in kinds) if (CityPrefab(k) != null) n++;
            return n;
        }

        /// <summary>What a streamed city tile instantiates for a lot: the
        /// city variant where one exists, else (or when it is missing, said
        /// once) the full prefab.</summary>
        public static GameObject CityPrefab(byte kind)
        {
            if (!UseCityVariants || !HasCityVariant(kind)) return Prefab(kind);
            if (!cityCache.TryGetValue(kind, out var go))
            {
                if (!Defs.TryGetValue(kind, out var def)) return null;
                // Through the one door (PSXTexDecode.LoadPrefab), like Prefab:
                // the variant's atlas and pack textures are 16-bit set
                // textures the shader decodes only on a stamped material.
                go = PSXTexDecode.LoadPrefab(CityVariantDir + System.IO.Path.GetFileName(def.res));
                if (go == null && warned.Add((byte)(kind | 0x80)))
                    Debug.LogWarning("[City] city prop variant missing: " + CityVariantDir + System.IO.Path.GetFileName(def.res) +
                                     " - the full prefab stands in (run the scene build to bake the variants).");
                cityCache[kind] = go;
            }
            return go != null ? go : Prefab(kind);
        }
    }
}

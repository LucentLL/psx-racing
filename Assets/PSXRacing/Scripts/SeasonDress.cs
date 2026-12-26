using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The scene's seasonal wardrobe: every material the builder baked five
    /// ways, and the swap that puts the right one on when the scene loads.
    ///
    /// One component per scene, written by the builder. Each entry is a
    /// material as baked (the FALL one, which is what the meshes reference)
    /// and its five variants in <see cref="Seasons"/> order — winter, spring,
    /// summer, fall, snow. On Awake the component reads the calendar off
    /// <see cref="RaceHandoff.CalendarDay"/>, walks every renderer in the
    /// scene, and replaces any material it knows with that day's variant.
    ///
    /// SWAPPED, not tinted at runtime. Tinting a shared material in play
    /// mode edits the asset in the editor, and the materials here are shared
    /// across a thousand terrain chunks; five baked materials cost five
    /// assets and change nothing anywhere else. A swap is also the only way
    /// to change a TEXTURE — and the forest is a texture, not a colour: an
    /// orange maple tinted green is a brown maple.
    ///
    /// The city builds its tiles at runtime, after this has run, so it asks
    /// <see cref="Substitute"/> for each material as it goes rather than
    /// being swept.
    /// </summary>
    public class SeasonDress : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            /// <summary>What the meshes were baked with.</summary>
            public Material baseMat;
            /// <summary>Winter, Spring, Summer, Fall, Snow. Fall is normally
            /// the base itself. A null leaves the base on for that dress.</summary>
            public Material[] variants;
            /// <summary>What kind of thing this is, for the self-test and the
            /// log: "forest", "ground", "far", "grass", "edge".</summary>
            public string role;
            /// <summary>(winter 12-03) Per dress, the OLD look the LAB row "snowfloor" puts back (the flat snow turf in
            /// snow, the bare litter in winter); null = the variant either way.</summary>
            public Material[] oldVariants;
        }

        public Entry[] entries;
        /// <summary>Whether this scene wants rain and snow drawn. Off for
        /// interiors, on for anywhere with a sky.</summary>
        public bool weatherFx = true;

        /// <summary>The dress the most recent Awake put on, or -1: the PLANTS' (weatherlayers-1223: the forests and the far
        /// slopes wear the season's; before, the ground's too).</summary>
        public static int AppliedDress { get; private set; } = -1;
        /// <summary>What lies beside the road wears (the snow dress while the GROUND layer is snow), or -1.</summary>
        public static int AppliedGround { get; private set; } = -1;
        /// <summary>...with snow left on it in patches (PatchySnow).</summary>
        public static bool AppliedPatchy { get; private set; }
        /// <summary>All of it in one number, for whoever measures what is worn once a change.</summary>
        public static int Worn => (AppliedDress + 1) | (AppliedGround + 1) << 3 | (AppliedPatchy ? 64 : 0);

        /// <summary>Is this entry a plant (or slopes painted with them), and not the ground beside the road?</summary>
        static bool IsPlant(Entry e) => e.role == "forest" || e.role == "far";

        // Every material this scene knows about, base and variants alike,
        // to the entry that owns it — so a renderer already wearing a
        // variant (a second Apply) is recognised and re-dressed.
        static readonly Dictionary<Material, Entry> known = new Dictionary<Material, Entry>();

        /// <summary>The material as the scene was built with it, whatever the season, patchy or HD snow has put in its place (ground-1224).</summary>
        public static Material BaseOf(Material m)
        {
            m = SnowHD.Original(PatchySnow.Original(m));
            return m != null && known.TryGetValue(m, out var e) && e.baseMat != null ? e.baseMat : m;
        }

        static SeasonDress current;
        void Awake()
        {
            current = this;
            Register();
            ApplyNow();
            if (weatherFx) WeatherFx.Ensure(Seasons.FallWeather);
        }

        // (trees 12-01) a scene without a wardrobe after a snowy one must not keep the snow term on
        void OnDestroy() { Shader.SetGlobalFloat("_PSXSnowCover", 0f); if (current == this) FoliageLook.Dressed(true); }

        void Register()
        {
            // One scene at a time: the previous scene's materials are gone
            // with it and must not be answered for.
            known.Clear();
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (e == null || e.baseMat == null) continue;
                known[e.baseMat] = e;
                if (e.variants == null) continue;
                foreach (var v in e.variants)
                    if (v != null) known[v] = e;
                if (e.oldVariants != null)
                    foreach (var v in e.oldVariants)
                        if (v != null) known[v] = e;
            }
            // The whole wardrobe, worn or not: a dress put on later (the
            // bench, the city's tiles through Substitute) is then already
            // set to decode its 16-bit texels (PSXTexDecode).
            foreach (var m in known.Keys) PSXTexDecode.Stamp(m);
            PatchySnow.Drop();   // (weatherlayers-1223) the last scene's copies
            StageGrass.Scene(entries);   // (grass 5.6) the stage's mown verge, at the size the LAB row "stagegrass" says
            // (trees 12-01) the LAB row "snowfloor": what this scene's snow floor is
            WinterGroundBuilt = "FLAT WHITE (BUILD)";
            foreach (var e in entries)
                if (e != null && e.oldVariants != null && System.Array.Exists(e.oldVariants, v => v != null)) { WinterGroundBuilt = null; break; }
        }

        /// <summary>The plants in the season's dress, the ground in its own layer's (weatherlayers-1223).</summary>
        public void ApplyNow() => Apply(Seasons.CurrentDress, Seasons.GroundDress, Seasons.GroundPatchy);

        /// <summary>Put dress <paramref name="dress"/> on every renderer in
        /// the scene. Safe to call again with another index. Today's dress brings today's ground with it; a tool's own
        /// index goes on both.</summary>
        public void Apply(int dress)
        {
            if (dress == Seasons.CurrentDress) ApplyNow(); else Apply(dress, dress, false);
        }

        public void Apply(int plants, int ground, bool patchy)
        {
            AppliedDress = Mathf.Clamp(plants, 0, Seasons.DressCount - 1);
            AppliedGround = Mathf.Clamp(ground, 0, Seasons.DressCount - 1);
            AppliedPatchy = patchy && AppliedGround != Seasons.DressSnow;
            if (AppliedPatchy) PatchySnow.Refresh();
            PushSnowCover();
            SnowHD.PushGlobals();   // (snow 12-21) the road cover's near grain
            FarForest2.PushDress(AppliedDress);   // (lure-far 12-06) the far canopy's grade for this dress
            // FALL 2: early / peak / late fall on the leaves that carry _LeafFall (x 0: the peak as built)
            Shader.SetGlobalVector("_PSXFallPhase", new Vector4(Seasons.Fall2Live && AppliedDress == (int)Season.Fall ? 1f : 0f, Seasons.FallPhase(RaceHandoff.CalendarDay), 0f, 0f));
            FoliageLook.Dressed();   // (foliage-look 12-17)
            if (entries == null || entries.Length == 0) return;
            var renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int swapped = 0;
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    // (snow 12-21) an HD snow twin stands for its turf material: re-dress from that
                    var src = SnowHD.Original(PatchySnow.Original(m));
                    var want = Wear(src);
                    if (want != null && want != m) { mats[i] = want; changed = true; }
                }
                if (changed) { r.sharedMaterials = mats; swapped++; }
            }
            if (swapped > 0)
                Debug.Log("[SeasonDress] " + Seasons.DressNames[AppliedDress] + (AppliedGround != AppliedDress || AppliedPatchy
                          ? ", the ground " + (AppliedPatchy ? "PATCHY SNOW" : Seasons.DressNames[AppliedGround]) : "") + " on " + swapped + " renderers.");
            SnowHD.SyncWindrow(AppliedGround);   // (snow 12-21) the ploughed windrow on a stage's road edges
            FarCrowns.Sync();   // (foliage-look 12-17) the far mountains' crowns, in this dress
        }

        /// <summary>(trees 12-01, the LAB row "snowcover", live) SNOW ON TREES AND ROCKS: in the snow dress, PSX/Lit puts
        /// snow on what faces the sky on every material that carries _LeafSnow (the conifers' needles, the beeches'
        /// limbs and held leaves, the kit's barks, rocks, logs and rails) and on the road cuts' ledges. False = OLD (as
        /// PC89: no snow term). PSX_SNOW_COVER=0 at start = OLD.</summary>
        public static bool SnowCover
        {
            get => snowCover;
            set { snowCover = value; PushSnowCover(); }
        }
        /// <summary>(LAB "snowfloor") present in a build that can take the pack's snow floor; what the scene has.</summary>
        public static bool WinterGround => true;
        public static string WinterGroundBuilt;
        /// <summary>(winter 12-03) THE LAB ROW "snowfloor", LIVE: true = the pack's snow floor (snow weather: roots and
        /// litter under snow, the verges litter under snow; a clear winter day: the litter with snow lying in patches);
        /// false = OLD (the flat snow turf; the bare litter). Default <see cref="WinterGroundDefault"/>; PSX_WINTER_GROUND
        /// "0" / "1" at start holds it. A stage built without the pack's floor has nothing to flip.</summary>
        public static bool WinterGroundLive
        {
            get => winterGroundLive;
            set { winterGroundLive = value; Redress(); }
        }
        /// <summary>(winter 12-03) the row's default: ONE static (a player-only build flips it).</summary>
        public static readonly bool WinterGroundDefault = false;   // (winter 12-03: NOT MET - at dusk the snow is brighter than the sky between the crowns; see HANDOFF WINTER 12-03)
        static bool winterGroundLive = EnvOr("PSX_WINTER_GROUND", WinterGroundDefault);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }
        static bool snowCover =System.Environment.GetEnvironmentVariable("PSX_SNOW_COVER") != "0";

        /// <summary>The global the shader reads: 1 only while snow lies (the GROUND layer) with the row on. Barks, stones and
        /// ledges carry it in every season; leaves only where the snow dress's own needles are worn (MeshForest).</summary>
        public static void PushSnowCover() =>
            Shader.SetGlobalFloat("_PSXSnowCover", snowCover && AppliedGround == Seasons.DressSnow ? (SnowAll ? 2f : 1f) : 0f);
        /// <summary>(winter 12-03) THE LAB ROW "snowall", LIVE: in snow, snow on every plant of the kit (the beeches'
        /// limbs and held leaves, the barks, logs, stumps, stones and rails: PSX/Lit _LeafSnow.x &lt; 0) and on the road
        /// cuts' ledges and tops (2); false = OLD, the conifers only (1). Default <see cref="SnowAllDefault"/>;
        /// PSX_SNOW_ALL "0" / "1" at start holds it.</summary>
        public static bool SnowAll
        {
            get => snowAll;
            set { snowAll = value; PushSnowCover(); }
        }
        /// <summary>(winter 12-03) the row's default: ONE static (a player-only build flips it).</summary>
        public static readonly bool SnowAllDefault = true;
        static bool snowAll = EnvOr("PSX_SNOW_ALL", SnowAllDefault);

        /// <summary>What a material (never a twin) wears now: its own layer's variant, then the snow's twins.</summary>
        static Material Wear(Material src)
        {
            if (!known.TryGetValue(src, out var e)) return SnowHD.For(src, AppliedGround);
            bool plant = IsPlant(e);
            var want = VariantOf(e, plant ? AppliedDress : AppliedGround) ?? src;
            if (!plant && AppliedPatchy)
                return PatchySnow.For(want, e.variants != null && e.variants.Length > Seasons.DressSnow ? e.variants[Seasons.DressSnow] : null);
            return SnowHD.For(want, AppliedGround);
        }

        static Material VariantOf(Entry e, int dress)
        {
            // (HISROWS 12-21) IN SNOW THE PACK'S HD SNOW IS THE FLOOR, whatever "snowfloor" says: its own snow variant is mostly brown litter
            // with thin white patches, and with the row on it took the place of SNOW GROUND: PACK HD on every stage's floor and verge. The
            // row is then the clear winter day's patches alone (without the HD snow: both, as before).
            // (winter145) and with WINTER: BARE TREES, NATURAL GREEN a clear winter day has no snow of its own: what lies follows the
            // GROUND layer alone (PatchySnow, the snow dress), never the date
            bool flat = !winterGroundLive || (WinterLook.On && dress == (int)Season.Winter) || (dress == Seasons.DressSnow && SnowHD.Live && SnowHD.Built == null);
            if (flat && e.oldVariants != null && dress < e.oldVariants.Length && e.oldVariants[dress] != null)
                return e.oldVariants[dress];
            if (e.variants != null && dress < e.variants.Length && e.variants[dress] != null)
                return e.variants[dress];
            return e.baseMat;
        }

        /// <summary>(snowcar2-1222) The same ground on a bare winter day, or null: what lies under the snow (SnowHD).</summary>
        public static Material WinterOf(Material m)
        {
            if (m == null || !known.TryGetValue(m, out var e)) return null;
            int w = (int)Season.Winter;
            return e.variants != null && w < e.variants.Length && e.variants[w] != null ? e.variants[w] : null;
        }

        /// <summary>The material to use in place of <paramref name="m"/> for
        /// the dress currently applied — <paramref name="m"/> itself when it
        /// is not seasonal, or when no dress has been applied yet.</summary>
        public static Material Substitute(Material m)
        {
            if (m == null || AppliedDress < 0) return m;
            return Wear(m);   // (snow 12-21) and the pack's snow on the turf, LAB "snowhd"
        }

        /// <summary>(snow 12-21) put the applied dress on again (a live LAB row changed what it means).</summary>
        public static void Redress()
        {
            if (current != null && AppliedDress >= 0) current.Apply(AppliedDress, AppliedGround, AppliedPatchy);
        }
    }
}

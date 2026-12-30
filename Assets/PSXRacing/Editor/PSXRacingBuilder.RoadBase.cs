using System.IO;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE ROAD BASE'S PAINT MASKS (Charlotte texture batch 01, 2026-11-11).
    /// The HD tier draws a Charlotte carriageway as Codex's 4 m base surface
    /// (city_road_base_&lt;surface&gt;) with the lane paint laid over it, instead
    /// of the painter's 19 cm hash grain (TextureHD road path, PSX/Lit
    /// _RoadBaseOn). The paint comes from a mask cut here from the SHIPPED
    /// road PNG, texel by texel, by what the painter put there:
    ///   R  white paint (the painter's exact White)
    ///   G  yellow paint (its exact Yellow)
    ///   B  the shoulder rumble strip's factor / 2 (0.5 = plain pavement,
    ///      0.35 a groove, 0.7 a land: DrawProfileTex's 0.70 / 1.40)
    /// Every other texel must be Grain(x, y, surface) exactly; a texel that is
    /// none of these is counted (the import logs it) and drawn as pavement.
    /// Editor-only and reading the PNG, so the painter, Scripts/City and the
    /// tile bake's fingerprint are untouched.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal static Color PaintWhiteLinear => ((Color)White).linear;
        internal static Color PaintYellowLinear => ((Color)Yellow).linear;
        internal static Color PaintWhiteConcreteLinear => ((Color)new Color32(222, 216, 202, 255)).linear;

        /// <summary>A road texture's profile and surface from its basename
        /// (city_road_&lt;profile&gt;_&lt;surface&gt;). False for anything else
        /// (a circuit's city_road_track_*, an unknown profile).
        /// <paramref name="junction"/>: the unmarked junction slab.</summary>
        internal static bool RoadTexOf(string baseName, out int profile, out CityMeshes.Surface surf, out bool junction)
        {
            profile = -1; surf = CityMeshes.Surface.AsphaltOld; junction = false;
            if (baseName == null || !baseName.StartsWith("city_road_")) return false;
            for (int s = 0; s < CityMeshes.SurfaceCount; s++)
            {
                string sk = "_" + SurfaceKey((CityMeshes.Surface)s);
                if (!baseName.EndsWith(sk)) continue;
                string key = baseName.Substring("city_road_".Length, baseName.Length - "city_road_".Length - sk.Length);
                surf = (CityMeshes.Surface)s;
                if (key == "junction") { junction = true; return true; }
                for (int p = 0; p < RoadProfiles.Count; p++)
                    if (RoadProfiles.All[p].key == key) { profile = p; return true; }
                return false;
            }
            return false;
        }

        /// <summary>
        /// (eyes 12-21) A ROAD OUTSIDE THE CITY'S PROFILES: city_road_track_[lurepale_]&lt;width x 10&gt;[_ow][_noedge]_&lt;surface&gt;
        /// (<see cref="TrackRoadTexFile"/>, <see cref="LurePaleRoad"/>): every mountain stage, beach road and circuit. Its width in
        /// metres and its surface; <paramref name="pale"/>: Lake Lure's sun-bleached copy. False for anything else.
        /// </summary>
        internal static bool TrackTexOf(string baseName, out float widthM, out CityMeshes.Surface surf, out bool pale)
        {
            widthM = 0f; surf = CityMeshes.Surface.AsphaltOld; pale = false;
            const string pre = "city_road_track_", lure = "lurepale_";
            if (baseName == null || !baseName.StartsWith(pre)) return false;
            string rest = baseName.Substring(pre.Length);
            if (rest.StartsWith(lure)) { pale = true; rest = rest.Substring(lure.Length); }
            for (int s = 0; s < CityMeshes.SurfaceCount; s++)
            {
                string sk = "_" + SurfaceKey((CityMeshes.Surface)s);
                if (!rest.EndsWith(sk)) continue;
                int n = 0;
                while (n < rest.Length && char.IsDigit(rest[n])) n++;
                if (n == 0 || !int.TryParse(rest.Substring(0, n), out int tenths) || tenths < 20) return false;
                widthM = tenths * 0.1f; surf = (CityMeshes.Surface)s;
                return true;
            }
            return false;
        }

        /// <summary>A track road's paint mask: the painter's exact White in R and Yellow in G, every other texel plain pavement (B a
        /// half). These textures carry no rumble strip, and their grain's row count is the scene build's (PSX_ROADUV2), so it is not
        /// compared: a city mask's test would take some of it for a groove.</summary>
        internal static Texture2D TrackPaintMask(string pngPath, out int painted)
        {
            painted = 0;
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                src.LoadImage(File.ReadAllBytes(pngPath));
                var px = src.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    bool w = Same(px[i], White), y = Same(px[i], Yellow);
                    if (w || y) painted++;
                    px[i] = new Color32((byte)(w ? 255 : 0), (byte)(y ? 255 : 0), 128, 255);
                }
                var mask = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
                mask.SetPixels32(px);
                mask.Apply();
                return mask;
            }
            finally { Object.DestroyImmediate(src); }
        }

        internal static float RoadProfileWidth(int profile) => RoadProfiles.All[profile].Width;
        internal static string RoadSurfaceKey(CityMeshes.Surface s) => SurfaceKey(s);

        /// <summary>Does this profile run between curbs (a gutter pan inside
        /// each edge)? The city streets, two-way and one-way. Ramps, the
        /// divided expressway rows and motorways have shoulders, not gutters;
        /// a divided arterial drawn with an expressway row (Brookshire) gets
        /// none until the tiles say which edges are curbed.</summary>
        internal static bool RoadProfileCurbed(int profile)
        {
            var k = RoadProfiles.All[profile].kind;
            return k == RoadProfiles.Kind.Street || k == RoadProfiles.Kind.OneWayStreet;
        }

        /// <summary>The mask for one shipped road PNG (see the class comment).
        /// <paramref name="unknown"/>: texels that were neither paint, grain nor
        /// rumble.</summary>
        internal static Texture2D RoadPaintMask(string pngPath, CityMeshes.Surface surf, out int unknown, out int painted)
        {
            unknown = 0; painted = 0;
            if (!RoadTexOf(Path.GetFileNameWithoutExtension(pngPath), out int prof, out _, out _)) prof = -1;
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                src.LoadImage(File.ReadAllBytes(pngPath));
                int w = src.width, h = src.height;
                var px = src.GetPixels32();
                var o = new Color32[px.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[y * w + x];
                        byte r = 0, g = 0, b = 128;
                        if (Same(c, White)) { r = 255; painted++; }
                        else if (Same(c, Yellow)) { g = 255; painted++; }
                        else
                        {
                            var gr = Grain(x, y, surf);
                            // the rumble within 2 codes: on the concrete motorways
                            // ~1% of the band's texels round a code off this float
                            // arithmetic (measured offline over all 80 PNGs: 660 exact
                            // misses, 0 left within 2)
                            if (Same(c, gr)) b = ConcreteLane(prof, surf, x, w);
                            else if (Near(c, Scaled(gr, 0.70f), 2)) b = ConcreteLook && IsConcrete(surf) ? RumbleGrooveConc : (byte)89;
                            else if (Near(c, Scaled(gr, 1.40f), 2)) b = ConcreteLook && IsConcrete(surf) ? (byte)128 : (byte)179;
                            else unknown++;
                        }
                        o[y * w + x] = new Color32(r, g, b, 255);
                    }
                var mask = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                mask.SetPixels32(o);
                mask.Apply();
                return mask;
            }
            finally { Object.DestroyImmediate(src); }
        }

        /// <summary>(GROUND 12-29, BUILD TIME, off unless "1") A CONCRETE FREEWAY AS IN THE COUNTY'S PHOTOS, in the HD paint mask alone (its B
        /// channel already multiplies the base, so the graphics card has nothing more to do); the Classic textures stay untouched.
        ///  - The rumble strip was cream and dark bars like a crosswalk; on the photo one hardly sees it. Milled concrete keeps its
        ///    color: the land plain, the groove a little darker. Asphalt keeps its light and dark (there the milling shows the stones).
        ///  - One dark band down the middle of every lane, about 3 ft wide, 2 to 7 percent darker (278 lanes measured on the photos).
        ///  - The white lines are brighter on it (PaintWhiteConcreteLinear), or they vanish.
        /// </summary>
        internal static readonly bool ConcreteLook = System.Environment.GetEnvironmentVariable("PSX_CONCRETE_LOOK") == "1";
        const byte RumbleGrooveConc = 110;   // factor 0.86

        /// <summary>The mask's B for plain pavement at column x: 128, darker in the middle of a concrete freeway's lanes.</summary>
        static byte ConcreteLane(int profile, CityMeshes.Surface surf, int x, int w)
        {
            if (!ConcreteLook || profile < 0 || !IsConcrete(surf)) return 128;
            var pr = RoadProfiles.All[profile]; if (pr.kind != RoadProfiles.Kind.Motorway) return 128;
            float at = ((x + 0.5f) / w * pr.Width - pr.shl) / RoadProfiles.LaneM, end = (pr.Width - pr.shr - pr.shl) / RoadProfiles.LaneM;
            if (at <= 0f || at >= end) return 128;
            float d = (at - Mathf.Floor(at) - 0.5f) * RoadProfiles.LaneM / 0.55f;
            return (byte)Mathf.RoundToInt(128f * (1f - 0.09f * Mathf.Exp(-d * d)));
        }

        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;
        static bool Near(Color32 a, Color32 b, int d) =>
            Mathf.Abs(a.r - b.r) <= d && Mathf.Abs(a.g - b.g) <= d && Mathf.Abs(a.b - b.b) <= d;

        // exactly DrawProfileTex's rumble arithmetic
        static Color32 Scaled(Color32 px, float k) =>
            new Color32((byte)Mathf.Min(255f, px.r * k), (byte)Mathf.Min(255f, px.g * k), (byte)Mathf.Min(255f, px.b * k), 255);
    }
}

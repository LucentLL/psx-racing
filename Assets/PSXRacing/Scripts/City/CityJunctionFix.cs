using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND J (12-07, the owner on PC107's Uptown Loop: "still so many intersections that don't make any
    /// logical sense"): the junction LOGIC fixes, each judged by the city sanity check
    /// (Editor/CitySanity.Junctions.cs, J1-J4) over the whole city. PSX_CITY_JFIX=0: everything exactly as
    /// mountain-nm e1fcf3d7 drew it. The parts (each also off on its own with =0):
    ///   BARS    (J2, PSX_CITY_JFIX_BARS) a two-way approach's stop bar ends at the centre line AS DRAWN at the
    ///           bar (the yellow nearest its lanes: the line set's lane fit, a relay, a taper or a split's start
    ///           put it off the line set's nominal divider), never past it over the oncoming lanes
    ///           (CitySignals.MakeApproach).
    ///   STRIPS  (J3, PSX_CITY_JFIX_STRIPS) a SPLIT junction - one signalised junction over two or more nodes
    ///           (CitySignals' cluster: signal nodes joined by a road under 40 m) - is one box: the road of up
    ///           to <see cref="StripMaxM"/> between two of its junction nodes is plain pavement, no centre, lane
    ///           or edge line and no arrow, like a median crossing (CityMeshes.JunctionLinks.cs). The traffic
    ///           and the signals already ran it as one junction (no stop line, no head on that road).
    ///   HALOS   (J4, PSX_CITY_JFIX_HALOS, the LAB row "jhalos") a signal lens's halo is lit only toward the
    ///           approach it faces: full to 18 deg off its axis, half at 36, none past 46 (a 12 in lens with its
    ///           visor: ITE's intensity table falls to a few per cent by 27.5 deg); it was full to 53 and none
    ///           only past 87: a cross street's green, seen 45-70 deg off its axis from a red approach, glowed
    ///           at 0.5-1.0 - "a green facing me while mine is red". The lens itself still shows its colour.
    /// The game's tiles are BAKED: a change to BARS or STRIPS needs the city re-baked (the halos are a material
    /// value read at run time).
    /// </summary>
    public static class JunctionFix
    {
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k);
        static readonly bool barsEnv = Env("PSX_CITY_JFIX_BARS") != "0", stripsEnv = Env("PSX_CITY_JFIX_STRIPS") != "0",
                             halosEnv = Env("PSX_CITY_JFIX_HALOS") != "0", chainsEnv = Env("PSX_CITY_JFIX_CHAINS") != "0";

        /// <summary>The round's master switch (a field: a tool may flip it, then re-solve the trims).</summary>
        public static bool On = Env("PSX_CITY_JFIX") != "0";
        /// <summary>The halos' own live switch: the LAB row "jhalos" (Lights) writes it and
        /// <see cref="CitySignals.ApplyHaloCut"/> sets the material at once (no bake: a material value).</summary>
        public static bool Halos = halosEnv;

        /// <summary>ROUND J2 (12-07, PSX_CITY_JTHRU, the LAB row "jthru", built in): at every junction fan the
        /// straight-through road's centre line and lane lines run on across the box - each arm's cross-section
        /// shifted at the box by its share of the jog and eased back onto its own line beyond it over MUTCD's
        /// length (LineModel.Through.cs). Independent of <see cref="On"/>. =1 on, =0 off, unset: the default.
        /// A field: a tool may flip it, then re-solve the trims.</summary>
        public static bool Thru = Env("PSX_CITY_JTHRU") == "1" || (Env("PSX_CITY_JTHRU") != "0" && ThruDefault);
        /// <summary>The shipping default (OFF until J1, the line gate, the other SANITY classes and the pictures pass).</summary>
        public const bool ThruDefault = false;
        public static bool ThruOn => Thru;

        public static bool BarsOn => On && barsEnv;
        public static bool StripsOn => On && stripsEnv;
        /// <summary>STRIPS, fix round (review D4, PSX_CITY_JFIX_CHAINS): an inner road drawn as several edges
        /// through 2-arm joints (a bend point or a way split between the two junction nodes) is the same road
        /// and is plain pavement too; =0: single edges only (e193b579).</summary>
        public static bool ChainsOn => StripsOn && chainsEnv;
        public static bool HalosOn => On && Halos;

        /// <summary>STRIPS: the longest inner road of a split junction drawn as part of its box - the median
        /// crossing's limit (CityMeshes.JclMaxM). Two signals further apart than this (up to CitySignals'
        /// 40 m cluster) keep the paint between them: a short road between two boxes, as on the street.</summary>
        public const float StripMaxM = 25f;

        /// <summary>A signal lens's halo against the cosine of the angle between its axis and the eye: the old
        /// cut (smoothstep 0.05 .. 0.6: none past 87 deg, full within 53) and round J's (0.7 .. 0.95: none past
        /// 46 deg, half at 36, full within 18). PSX/Halo's _FaceCut carries the pair.</summary>
        public const float HaloLoOld = 0.05f, HaloHiOld = 0.6f, HaloLo = 0.7f, HaloHi = 0.95f;

        /// <summary>How lit a lens's halo reads from an eye at this cosine off its axis (0..1), as drawn.</summary>
        public static float HaloLit(float cos) => HalosOn ? Smooth(HaloLo, HaloHi, cos) : Smooth(HaloLoOld, HaloHiOld, cos);

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}

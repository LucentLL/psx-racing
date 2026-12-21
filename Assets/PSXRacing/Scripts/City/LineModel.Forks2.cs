using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// RAMP FORKS, ROUND 2 (12-06): THE ARROWS AND THE NOSE (owner 12-05: "I still see many incorrect road lines,
    /// especially where roads merge or split").
    ///
    /// What the switch changes:
    ///   ARROWS    a lane of a link or freeway that runs into a node where every road is a link or freeway (a ramp that
    ///             splits into two ramps, an exit-only lane at a freeway exit, a freeway split) turns nowhere: no turn
    ///             arrow and no ONLY there (MUTCD 3B.20 / 2E). Turn arrows and ONLY stay where the node has a surface
    ///             road or is signalised / stop-controlled (CityMeshes.TurnMarks, CityMeshes.ExitDropMarks).
    ///   NOSE      the outer pavement edge of a ramp / aux zone, and the edge line on it, no longer turns by the ramp's
    ///             angle at the nose N: a circular fillet of the ramp's own design radius (AASHTO minimum radius at its
    ///             design speed, or the branch's own tighter curve the same way, not under the 25 mph minimum) joins
    ///             the aux lane's edge to the ramp's outer edge, tangent to both - on the host the aux lane's profile
    ///             (Ease.auxFilR / auxFilT, <see cref="AuxFillet"/>; past a style G node a widen on the other arm), on
    ///             the ramp a pavement-only widen profile ease (<see cref="NoseFilletTag"/>); the edge line rides both
    ///             (AuxLineShift, LinesAt). Pavement only grows into the grass wedge outside the corner; no lane
    ///             centre or lane point moves (the zone lane point, AuxWidth and ExtentsNoAux never read it).
    ///             A zone is left as before where the host or branch is a surface street, a junction's paved area is
    ///             near, the curve would add over CityMeshes.FilMaxOffM at N, reach another road, a tunnel, kerbs and
    ///             walks or a measured edge, or run off the ramp's pieces (CityMeshes.NoseFillets says why, per zone).
    /// THE SWITCH (one variable, LAB row `forks2`): unset = the ARROWS RULE (default since the coordinator's merge of 12-06); 0 = as before; (with the nose fillet on, the whole-city
    /// line gate rises in SHIFT / SJOG - it reads the host's edge curving out at the nose as a lane taper steeper than 20:1 /
    /// 25:1 - and in SURFACE); PSX_CITY_FORKS2=1 = the arrows rule and the nose fillet; =arrows = the arrows rule alone.
    /// </summary>
    public static partial class LineModel
    {
        static string Forks2Env() => System.Environment.GetEnvironmentVariable("PSX_CITY_FORKS2");
        /// <summary>(forks2) the arrows rule: ON BY DEFAULT since the coordinator's merge of 12-06 (the whole-city
        /// line gate passes with it: ALL 17,271 against 17,279, no class raised); PSX_CITY_FORKS2=0 = as before;
        /// =1 adds the nose fillet below (still opt-in: it raises SHIFT / SJOG / SURFACE).</summary>
        public static bool Forks2On = Forks2Env() != "0";
        /// <summary>(forks2) the nose fillet: PSX_CITY_FORKS2 = 1.</summary>
        public static bool NoseFilletOn { get => noseFillet || CityMeshes.RampStripOn; set => noseFillet = value; }   // (RAMPS) part of the ramp strip: a real road's edge has no corner; the line gate reads the curve as a steep lane taper
        static bool noseFillet = Forks2Env() == "1";

        /// <summary>The tag of a ramp's nose fillet (a widen profile ease: pavement, and the edge line rides it).</summary>
        public const long NoseFilletTag = long.MaxValue - 9;

        /// <summary>A circular arc of radius R tangent to a straight line: its offset off that line u metres from
        /// the tangent point.</summary>
        public static float FilletOff(float R, float u)
        {
            u = Mathf.Clamp(u, 0f, R * 0.999f);
            return R - Mathf.Sqrt(R * R - u * u);
        }

        /// <summary>The host side of a nose fillet: the widening an aux ease adds at host-chain distance x (the last
        /// auxFilT before N).</summary>
        public static float AuxFillet(in Ease z, float x)
        {
            if (!NoseFilletOn || z.auxFilT <= 0f || x > z.auxD + 1e-3f || x <= z.auxD - z.auxFilT) return 0f;
            return FilletOff(z.auxFilR, Mathf.Min(x, z.auxD) - (z.auxD - z.auxFilT));
        }

        /// <summary>The host-side fillet on a side (+1 plus, -1 minus) at s (the most of its aux eases').</summary>
        public static float AuxFilletAt(CityMap.Edge e, float s, int side)
        {
            var ez = e.lmEase;
            if (ez == null || !NoseFilletOn) return 0f;
            float a = 0f;
            for (int i = 0; i < ez.Length; i++)
            {
                if (!ez[i].aux || ez[i].auxFilT <= 0f || (ez[i].side > 0) != (side > 0)) continue;
                float x = ez[i].auxArm * (ez[i].d0 + (ez[i].fromA ? s : e.length - s));
                a = Mathf.Max(a, AuxFillet(ez[i], x));
            }
            return a;
        }

        /// <summary>The ramp side of a nose fillet on a side (+1 plus, -1 minus) at s.</summary>
        public static float NoseFilletAt(CityMap.Edge e, float s, int side)
        {
            var ez = e.lmEase;
            if (ez == null || !NoseFilletOn) return 0f;
            float a = 0f;
            for (int i = 0; i < ez.Length; i++)
            {
                if (!ez[i].widen || ez[i].tag != NoseFilletTag || (ez[i].side > 0) != (side > 0)) continue;
                a = Mathf.Max(a, Reduction(e, ez[i], s));
            }
            return a;
        }

        /// <summary>AASHTO Green Book minimum radius (m) at a design speed (mph): R = V^2 / (15 (e + f)), e = 0.08,
        /// f the side friction factor of the speed.</summary>
        public static float DesignRadiusM(float mph)
        {
            float f = mph <= 30f ? 0.20f : mph <= 40f ? Mathf.Lerp(0.20f, 0.16f, (mph - 30f) / 10f) : mph <= 50f ? Mathf.Lerp(0.16f, 0.14f, (mph - 40f) / 10f)
                    : mph <= 70f ? Mathf.Lerp(0.14f, 0.10f, (mph - 50f) / 20f) : 0.10f;
            return mph * mph / (15f * (0.08f + f)) * 0.3048f;
        }
    }
}

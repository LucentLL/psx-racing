using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROAD FORKS 12-05: THE LINES WHERE ROADS MERGE AND SPLIT (owner 12-04 / 12-05: "I still see many incorrect road
    /// lines, especially where roads merge or split. I see solid lines overlaid on dashed lines.").
    ///
    /// What the switch changes (each a fault of the model, found at the owner's fork n236 and the places of 12-04):
    ///   GORE V      two solid lines that lie on each other at one end of a span and have parted by the other keep
    ///               their own columns from one shared point (CityMeshes.EmitMarked); their union filled the gore.
    ///   RAMP LINE   the gore's ramp-side line on the host is the ramp's OWN painted edge line (CityMeshes.GoreSample:
    ///               LinesAt), not an eased copy rebuilt from the pavement's extents; only a gap up to 0.5 m at the
    ///               nose is closed; the host paints it up to where it leaves the host's pavement (the marks end
    ///               there: a section), the ramp's ribbon from there. A gore whose ramp lanes stand further off at
    ///               the nose keeps both real lines (an open V; the zone's geometry is off there).
    ///   EDGE LINE   an aux lane's outer edge line follows the pavement out to a wider ramp's outer lane edge over the
    ///               last metres before the nose (AuxLineShift), where that ease is AuxLineRatio : 1 or flatter.
    ///   LANE LINES  an aux run of two or more lanes has the lane lines between its lanes (CityMeshes.AuxLaneLines).
    ///   MOUTHS      the host's edge line is dotted across every shallow mouth of a branch with no zone, city-wide
    ///               (CityMeshes.MouthMarks: before, only round Five Points).
    /// No pavement edge, lane centre or lane point moves (CityForkLinesProof prints one hash over them, off and on).
    ///
    /// ON by default (the coordinator's decision, 12-05: the gores, mouths and aux lanes it repaints pass and no pictured
    /// place is worse; the places that still fail are pavement or lane geometry - see HANDOFF.md).
    /// PSX_CITY_FORKLINES=0: the old paint (the LAB row `forklines`).
    /// </summary>
    public static partial class LineModel
    {
        public static bool ForkLinesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FORKLINES") != "0";
        /// <summary>The flattest ease (length : lateral move) over which an aux lane's outer edge line follows the
        /// pavement out to a wider ramp's outer lane edge (<see cref="AuxLineShift"/>).</summary>
        public const float AuxLineRatio = 12f;
    }
}

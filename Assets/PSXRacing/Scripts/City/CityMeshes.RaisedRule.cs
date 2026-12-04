using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ROAD KERBS AND MEDIANS 12-04: the final rule every raised piece passes (PSX_CITY_RAISED=0: the tiles as before).
    public static partial class CityMeshes
    {
        /// <summary>OPT-IN (PSX_CITY_RAISED=1): the proof did not hold this round (road kerbs 12-04, NOT MET), so the
        /// default is the tiles as before.</summary>
        public static bool RaisedOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED") == "1";
        /// <summary>E: a median's gap with nothing in it shorter than this is filled (was 8 m).</summary>
        public const float RaisedGapFillM = 12f;
        /// <summary>D: a curbed median run shorter than this is no median (was 3 m).</summary>
        public const float RaisedMinRunM = 6f;
        /// <summary>Totals since load: median runs dropped for being short, sections whose curb kind the run's set.</summary>
        public static int RaisedDroppedRuns, RaisedRunKinds;
        /// <summary>Where a median run the old 3 m rule kept was dropped (x, length, z): the inventory's pictures.</summary>
        public static readonly List<Vector3> RaisedDroppedAt = new List<Vector3>();

        // ---- BUILDER 1 (round 2): the ENDS of walls and barriers beside a carriageway ----
        /// <summary>A sloped end runs down over this length (was TaperLenM, 8 m) ...</summary>
        public const float RaisedTaperLenM = 6f;
        /// <summary>... to the road itself at its tip (was TaperFootM, a 12 cm stub with a square cap) ...</summary>
        public const float RaisedTaperFootM = 0.03f;
        /// <summary>... and a median Jersey's sloped end turns this far away from its lane at its tip (rails and cut walls
        /// already flare EndFlareRatio x FlareLenM = 0.8 m).</summary>
        public const float RaisedFlareM = 0.6f;
        /// <summary>Round 1's median-run joining (12 m fill, 6 m minimum, one curb kind a run): its own switch, OFF
        /// (PSX_CITY_RAISED_RUNS=1). It changed no picture and raised the island gate's SEETHRU on W T Harris Blvd.</summary>
        public static bool RaisedRunsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED_RUNS") == "1";
        /// <summary>Round 2's sloped ends (6 m, 3 cm foot, median Jersey flare): its own switch, OFF (PSX_CITY_RAISED_ENDS=1).</summary>
        public static bool RaisedEndsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAISED_ENDS") == "1";
        static float TaperLen => RaisedEndsOn ? RaisedTaperLenM : TaperLenM;
        static float TaperFoot => RaisedEndsOn ? RaisedTaperFootM : TaperFootM;
        /// <summary>Every sloped end this rule laid (world x, kind 'r' rail inside its run, 'g' a branch's gore start, 'm' a
        /// median Jersey; z): the proof's fixed pick of places. Editor reads it; cleared by the audit.</summary>
        public static readonly List<Vector3> RaisedEnds = new List<Vector3>();
        /// <summary>Census: curbed-median dips inside a run (under full height between two full-height sections under 30 m
        /// apart), counted per edge evaluation (an edge built in two tiles counts twice), [0] rule off, [1] on.</summary>
        public static readonly long[] RaisedMedianDips = new long[2];
        static void RaisedEndAt(Vector2 p, char kind)
        {
            if (!(RaisedOn || RaisedEndsOn || RaisedRunsOn) || !RaisedCensusOn) return;
            lock (RaisedEnds) RaisedEnds.Add(new Vector3(p.x, kind, p.y));
        }

        static void RaisedRule(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
        }
    }
}

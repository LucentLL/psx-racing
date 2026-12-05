using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROAD FORKS 12-05: THE LINES WHERE ROADS MERGE AND SPLIT (owner 12-04 / 12-05: "I still see many incorrect road
    /// lines, especially where roads merge or split. I see solid lines overlaid on dashed lines.").
    /// PSX_CITY_FORKLINES=0: as before.
    /// </summary>
    public static partial class LineModel
    {
        public static bool ForkLinesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FORKLINES") != "0";
    }
}

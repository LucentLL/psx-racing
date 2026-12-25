using System.Collections.Generic;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        /// <summary>A ROAD THAT GAINS TWO LANES AT ONCE HAS ITS LINES (LANES, 12-25). A lane that opens had its line only from where the whole widening is done. For one lane that is right;
        /// where two or three open together (Idlewild Road, Rocky River Road) up to 35 ft of road lay without a line. The line is there from where both lanes beside it are 10 ft wide. OFF until it is looked at.</summary>
        public static bool TaperLinesOn = Part143("PSX_CITY_TAPERLINES", false);
        const float TaperLineLaneM = 3.05f;
        [System.ThreadStatic] static List<LineAt> tlHid;
        static void TaperLinesIn(Layout lay, List<LineAt> into, List<LineAt> hid)
        {
            foreach (var h in hid)   // (lateral ascending, as the lines themselves)
            {
                if (lay.kind[h.k] != KWhiteDash) continue; int at = 0; while (at < into.Count && into[at].k > h.k) at++; if (at < into.Count && into[at].k == h.k) continue;
                if (at == 0 || at == into.Count || h.lat - into[at - 1].lat < TaperLineLaneM || into[at].lat - h.lat < TaperLineLaneM) continue;
                into.Insert(at, h);
            }
        }
    }
}

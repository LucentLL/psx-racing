using System.IO;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK, MERGES AND SPLITS (round A, 12-08; the owner on PC108's Uptown Loop, I-277 where US 74
    /// joins it: "wavy lines on merging highways"). Every node where one-way carriageways join or part, read AS BUILT
    /// from the drawn road meshes (CityAudit.Merges.cs has the reading and the rules):
    ///   Y1  the merge's outer pavement edge or outer solid line steps or S-jogs sideways through the node
    ///       (>= 0.3 m; also counted at >= 1 m and >= 1.8 m)
    ///   Y2  painted lanes that do not continue: Y2e into nothing, Y2w into / as a lane over 5.5 m wide with no taper,
    ///       Y2t a taper shorter than the speed's rate, Y2s squeezed out sideways
    ///   Y3  paint drawn twice inside one merge or split (6 m and more)
    /// PSX_SANITY_ONLY=Merges runs this part alone; PSX_MERGES_NODES / _BOX / _PART / _TAG narrow or name the run.
    /// Not in a default whole-sanity run's time budget: it builds every road tile round a merge or split.
    /// </summary>
    public static partial class CitySanity
    {
        public static void PartMerges()
        {
            CityAudit.MergeSanity(Line, Report, Root);
        }
    }
}

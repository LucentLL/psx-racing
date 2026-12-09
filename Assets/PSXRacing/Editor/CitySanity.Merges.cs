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
            // PSX_MERGES_PARTS=a-b/n: parts a..b of n in this one editor run (one start-up, one trims solve), each
            // part's CSVs written as it ends (tag {PSX_MERGES_TAG}_p{k}of{n}): a run cut off keeps what it finished
            string parts = System.Environment.GetEnvironmentVariable("PSX_MERGES_PARTS");
            var m = string.IsNullOrWhiteSpace(parts) ? null : System.Text.RegularExpressions.Regex.Match(parts.Trim(), @"^(\d+)-(\d+)/(\d+)$");
            if (m == null || !m.Success) { CityAudit.MergeSanity(Line, Report, Root); return; }
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value), n = int.Parse(m.Groups[3].Value);
            string tag = (System.Environment.GetEnvironmentVariable("PSX_MERGES_TAG") ?? "run").Trim();
            for (int k = a; k <= b && k < n; k++)
            {
                CityAudit.MergeSanity(Line, Report, Root, k + "/" + n, tag + "_p" + k + "of" + n);
                File.AppendAllText(Path.Combine(Root, "city_sanity_merges_progress.txt"), tag + " part " + k + "/" + n + " done " + System.DateTime.Now.ToString("HH:mm:ss") + System.Environment.NewLine);
            }
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>(MEDIANS-1224) One line a road: a hash over its solved station heights and one over its drawn heights, to compare two
        /// loads with a switch off and on (does a change to the walls or the decks move a road?). PSX_HD_OUT: the file.</summary>
        public static void HeightsDump()
        {
            int code = 0;
            try
            {
                var map = CityMap.Get(); _ = CityWorld.TrimsFor(map); var sb = new StringBuilder(); long st = 0, dr = 0;
                ulong H(float[] a) { if (a == null) return 0; ulong h = 14695981039346656037UL; foreach (float f in a) foreach (byte b in BitConverter.GetBytes(f)) { h ^= b; h *= 1099511628211UL; } return h; }
                foreach (var e in map.edges) { st += e.stY.Length; dr += e.vY?.Length ?? 0; sb.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1:x16}\t{2:x16}\n", e.index, H(e.stY), H(e.vY))); }
                File.WriteAllText(FcEnv("PSX_HD_OUT"), sb.ToString()); Debug.Log($"[HD] {map.edges.Length} roads, {st} stations, {dr} drawn knots");
            }
            catch (Exception ex) { Debug.LogError("[HD] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

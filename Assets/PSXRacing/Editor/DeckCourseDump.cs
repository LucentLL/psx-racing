using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The parking deck runs' courses, line to flag, as the game builds them (DeckRun.BuildPath), written to
    /// tools/deck_courses.json for tools/bake_track_pars.py: a deck has no road in a file, it is solved from the map.
    /// Needs no scene and no Unity:
    ///   tools\citysim.ps1 -Method PSXRacing.EditorTools.DeckCourseDump.Run      (PSX_DECK_COURSES = another file)
    /// (the map wants CityPlan/charlotte_patchplan.bytes beside Assets, as the bake leaves it).
    /// Run it again, and the bake after it, when a deck changes.
    /// </summary>
    public static class DeckCourseDump
    {
        public static void Run()
        {
            var inv = CultureInfo.InvariantCulture;
            var map = CityMap.Get();
            CityMeshes.HouseMixPrime(map);
            CityMeshes.NodeTrims(map);   // the city as a player has it by the time a deck is solved
            var rows = new List<string>();
            foreach (var t in TrackCatalog.All)
            {
                if (t == null || !t.IsDeckRun) continue;
                var d = DeckRun.Find(t.deckWay);
                if (d == null || !CityDecks.Solve(map, d)) { Debug.LogWarning("[DeckCourse] " + t.id + ": " + (d == null ? "not listed" : d.why)); continue; }
                var path = new GameObject("DeckCourse").AddComponent<TrackPath>();
                if (!DeckRun.BuildPath(map, d, path, out int line, t.deckLeg)) { Debug.LogWarning("[DeckCourse] " + t.id + ": no course"); continue; }
                var sb = new StringBuilder();
                sb.Append("{\"id\":\"").Append(t.id).Append("\",\"step\":").Append(path.spacing.ToString("0.###", inv)).Append(",\"xyz\":[");
                for (int i = line; i <= path.finishIndex; i++)
                {
                    var p = path.waypoints[i];
                    if (i > line) sb.Append(',');
                    sb.Append(p.x.ToString("0.00", inv)).Append(',').Append(p.y.ToString("0.00", inv)).Append(',').Append(p.z.ToString("0.00", inv));
                }
                rows.Add(sb.Append("]}").ToString());
                Debug.Log("[DeckCourse] " + t.id + ": " + (path.finishIndex - line + 1) + " stations, " + ((path.finishIndex - line) * path.spacing).ToString("0", inv) + " m");
            }
            string file = System.Environment.GetEnvironmentVariable("PSX_DECK_COURSES");
            if (string.IsNullOrEmpty(file)) file = Path.Combine(Application.dataPath, "../tools/deck_courses.json");
            File.WriteAllText(file, "{\"runs\":[\n" + string.Join(",\n", rows) + "\n]}\n");
            Debug.Log("[DeckCourse] " + rows.Count + " runs written to " + file);
        }
    }
}

using System.Globalization;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The listed parking decks' entrances (decks3-1224). Run: every listed deck, solved or why not, and whether its tile draws it as one you drive
    /// into. Sides: PSX_DECK_WAY's deck asked at the middle and the quarters of each of its four walls: which entrance would it have from there.
    /// Batch or CITYSIM: -executeMethod PSXRacing.EditorTools.DeckDoorProbe.Run / .Sides
    /// </summary>
    public static class DeckDoorProbe
    {
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        static void Say(string s) { System.Console.WriteLine(s); Debug.Log("[DeckDoor] " + s); }

        public static void Run()
        {
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            foreach (var d in CityDecks.All)
            {
                if (!d.Listed) continue;
                bool s = CityDecks.Solve(map, d); var c = map.footprints[d.bld].centre; byte front = map.footprints[d.bld].deck;
                int tx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                CityMeshes.Build(map, trims, proc, tx, tz);
                Say(string.Format(I, "DOOR {0} tile {1},{2} {3} levels: {4}; {5}; front {6}; {7}", d.way, tx, tz, d.levels, s ? "solved" : "not solved: " + d.why,
                                  d.built ? "DRAWN as a deck you drive into" : "a building" + (s ? ", " + d.why : ""), front, s ? At(map, d) : ""));
            }
        }

        static string At(CityMap map, CityDecks.Deck d)
        {
            var e = d.W(d.EntryP.x, d.EntryP.y);
            return string.Format(I, "opening at {0:0.0},{1:0.0} side {2}, driveway {3:0.0} m, street '{4}', floor {5:0.00} m over it, {6:0.0} m to climb in, lap {7} points", e.x, e.y, d.entrySide, d.driveLen,
                                 d.streetEdge >= 0 ? map.edges[d.streetEdge].name : "", d.y0 - d.roadY, d.ltot, d.lap != null ? d.lap.Length : 0);
        }

        public static void Sides()
        {
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); CityMeshes.NodeTrims(map);
            foreach (var w in (System.Environment.GetEnvironmentVariable("PSX_DECK_WAY") ?? "394430321 120628264").Split(' '))
            {
                CityDecks.Deck d = null; foreach (var q in CityDecks.All) if (q.way == uint.Parse(w)) d = q;
                if (d == null) continue;
                CityDecks.Solve(map, d); Say(string.Format(I, "WAY {0} at {1:0.0},{2:0.0}, {3:0.0} x {4:0.0} m, u {5:0.000},{6:0.000}: {7}", w, d.c.x, d.c.y, d.hu * 2f, d.hv * 2f, d.u.x, d.u.y, d.ok ? "solved, " + At(map, d) : d.why));
                var u = d.u; var v = new Vector2(-u.y, u.x);
                for (int side = 0; side < 4; side++)
                    foreach (float t in new[] { -0.7f, -0.35f, 0f, 0.35f, 0.7f })
                    {
                        var p = d.c + (side == 0 ? -u * (d.hu + 3f) + v * (t * d.hv) : side == 1 ? u * (d.hu + 3f) + v * (t * d.hv) : side == 2 ? -v * (d.hv + 3f) + u * (t * d.hu) : v * (d.hv + 3f) + u * (t * d.hu));
                        d.why = ""; bool ok = CityDecks.SolveAt(map, d, p);
                        Say(string.Format(I, "  from {0:0.0},{1:0.0} (side {2} {3:0.00}): {4}", p.x, p.y, side, t, ok ? "OK " + At(map, d) : d.why + (d.ltot > 0f ? string.Format(I, "; driveway {0:0.0} m", d.driveLen) : "")));
                    }
            }
        }
    }
}

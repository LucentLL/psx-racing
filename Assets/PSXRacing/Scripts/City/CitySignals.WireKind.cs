using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CitySignals
    {
        /// <summary>
        /// (MEDIANS, 12-28) THE KIND READ OFF THE PHOTO. Outside the freeway loop a junction hangs its lights on one wire between two far corners, and where that finds no corner it took
        /// steel arms. At these places the photo shows poles on the corners and wires between them, no arm: every approach that is short of two lights gets a wire of its own
        /// (CitySignals.OwnWire.cs), its poles right behind the curb as at every read place. wood: the poles are round timber, as the power poles beside them.
        /// Only with the foot rule on (PSX_CITY_POLEFOOT) and inside a place read off the photo (the paint plan's zones).
        /// </summary>
        static readonly (Vector2 at, bool wood)[] wirePlaces =
        {
            (new Vector2(-3373.3f, 3658.3f), true),    // South Tryon Street at Bland Street
            (new Vector2(-3048.6f, 4042.5f), false),   // South Tryon Street at Morehead Street
            (new Vector2(-3694.3f, 3419.3f), true),    // South Tryon Street at West Park Avenue (this one and the next three: 12-29, fourth ten)
            (new Vector2(-2970.6f, 3683.1f), true),    // South Boulevard at Carson Boulevard and Lexington Avenue
            (new Vector2(-3209.2f, 3459.3f), true),    // South Boulevard at Bland Street
            (new Vector2(-3354.1f, 3335.1f), true),    // South Boulevard at Rensselaer Avenue
            (new Vector2(-3448.7f, 3235.3f), true),    // South Boulevard at East Park Avenue (this one and the next five: 12-29, fifth ten)
            (new Vector2(-3542.7f, 3131.1f), true),    // South Boulevard at East Kingston Avenue (one wire corner to corner)
            (new Vector2(-3852.7f, 3346.3f), true),    // South Tryon Street at West Kingston Avenue (one wire corner to corner)
            (new Vector2(-4017.4f, 3270.4f), true),    // South Tryon Street at West Boulevard
            (new Vector2(-3833.0f, 2802.1f), true),    // South Boulevard at Tremont Avenue
            (new Vector2(-4444.3f, 2955.5f), true),    // South Tryon Street at West Tremont Avenue
        };
        /// <summary>0 no, 1 wires on steel poles, 2 wires on wooden poles.</summary>
        static int WirePlace(Junction j)
        {
            if (!CityMeshes.PoleFootOn || !CityMeshes.PpZoneAt(j.centre)) return 0;
            foreach (var q in wirePlaces) if ((q.at - j.centre).sqrMagnitude < 625f) return q.wood ? 2 : 1;
            return 0;
        }
        static void WirePlaceHang(Junction j, SignalTile st)
        {
            try
            {
                cornerInRunOff = true;
                for (int min = 2; min >= 1; min--) for (int round = 0; round < 4; round++)
                {
                    ownMin = min; runOffLess = round >= 2 ? CurbLessM : RunOffLessM;
                    for (int i = 0; i < j.approaches.Count; i++) if (furnishView[i] < min && OwnWire(j, i, st, (round & 1) == 1)) WiresRead++;
                }
            }
            finally { cornerInRunOff = false; runOffLess = RunOffLessM; ownMin = 1; }
        }
        public static int WiresRead;

        /// <summary>The wooden poles of the tile whose junctions were built last (foot, top): CityPoles draws them with its own wood.</summary>
        static readonly List<(Vector3 foot, float top)> woodPoles = new List<(Vector3, float)>();
        static (int x, int z) woodTile; static bool woodNow;
        static void WoodStart(int tx, int tz) { woodPoles.Clear(); woodTile = (tx, tz); woodNow = false; }
        public static List<(Vector3 foot, float top)> WoodPoles(int tx, int tz) => woodPoles.Count > 0 && woodTile == (tx, tz) ? woodPoles : null;
        /// <summary>A wire's pole from its foot up to its top.</summary>
        static void WirePole(Vector2 P, float foot, float top)
        {
            if (woodNow) { woodPoles.Add((new Vector3(P.x, foot, P.y), top)); return; }
            Box(new Vector3(P.x, (foot + top) * 0.5f, P.y), Vector3.right * (PoleW * 0.5f), Vector3.up * ((top - foot) * 0.5f), Vector3.forward * (PoleW * 0.5f), CellMetal, true);
        }
    }
}

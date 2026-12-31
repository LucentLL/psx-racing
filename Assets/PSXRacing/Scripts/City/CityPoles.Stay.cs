using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE POLES STAY (MEDIANS, 2026-12-30; with PSX_CITY_HOUSESTAY). A line of utility poles is numbered by its place among all lines of the city, and
    /// the number deals its side of the street, its distances and heights: one more side street renumbered every line behind it, and at the border of
    /// the tiles that are baked anew 12 of 19 lines had their wire end up to 50 m from the next pole. The streets that are not redone keep the poles of
    /// today's game, each as it stands there (the last section of charlotte_housestay.bytes; tools: polepack.py). A pole in the way of a new or wider
    /// street is left out.
    /// </summary>
    public static partial class CityPoles
    {
        const int StayChain = 1 << 20;   // a kept pole's line is today's number and this
        static HashSet<int> psEdges; static Dictionary<int, (int chain, int k0, int k1)> psRange; static Dictionary<long, Pole> psPole; public static int StayOut;

        internal static void StayRead(BinaryReader r)
        {
            var ed = new HashSet<int>(); for (int n = r.ReadInt32(); n > 0; n--) ed.Add(r.ReadInt32());
            var po = new Dictionary<long, Pole>(); var ra = new Dictionary<int, (int, int, int)>(); int two = 0;
            Vector3 V3r() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); Vector2 V2r() => new Vector2(r.ReadSingle(), r.ReadSingle());
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var p = new Pole { chain = r.ReadInt32() + StayChain, k = r.ReadInt32(), edge = r.ReadInt32(), s = r.ReadSingle(), foot = V3r(), top = r.ReadSingle(), outward = V2r(), along = V2r(), lens = V3r(), levels = r.ReadInt32(), roadY = r.ReadSingle() };
                po[Key(p.chain, p.k)] = p;
                if (!ra.TryGetValue(p.edge, out var q)) ra[p.edge] = (p.chain, p.k, p.k); else { if (q.Item1 != p.chain) two++; ra[p.edge] = (q.Item1, Mathf.Min(q.Item2, p.k), Mathf.Max(q.Item3, p.k)); }
            }
            if (two > 0) Debug.LogError($"[City] kept poles: {two} on a street of two lines");
            psRange = ra; psPole = po; psEdges = ed; Debug.Log($"[City] HOUSESTAY: {po.Count} of today's poles on {ed.Count} streets");
        }

        /// <summary>Does this street keep today's poles (also: none)?</summary>
        static bool StayEdge(int ei) { if (!CityHouses.HouseStayOn) return false; CityHouses.StayReady(); return psEdges != null && psEdges.Contains(ei); }

        /// <summary>A kept street's line and stations; false: a street whose poles are set anew.</summary>
        static bool StayRange(int ei, ref int chain, ref int k0, ref int k1)
        {
            if (!StayEdge(ei)) return false; if (psRange.TryGetValue(ei, out var q)) { chain = q.chain; k0 = q.k0; k1 = q.k1; } else { chain = StayChain; k0 = 0; k1 = -1; }
            return true;
        }

        static bool StayFoot(int chain, int k, int ei, out Vector2 f) { f = default; if (!psPole.TryGetValue(Key(chain, k), out var p) || p.edge != ei) return false; f = new Vector2(p.foot.x, p.foot.z); return true; }

        static Decision StayDecide(long key)
        {
            if (cache.TryGetValue(key, out var d)) return d; d = new Decision();
            if (psPole != null && psPole.TryGetValue(key, out var p))
            {
                var f = new Vector2(p.foot.x, p.foot.z); const byte solid = RoadsideOccupancy.Pavement | RoadsideOccupancy.Building;
                bool way = !CitySigns.RoadsClear(mapNow, trimsNow, f) && (RoadsideOccupancy.StaticAt(mapNow, trimsNow, buildingsNow, f) & solid) != 0;
                if (way) { d.why = RoadsideOccupancy.Pavement; StayOut++; Debug.Log($"[City] HOUSESTAY: the pole at ({f.x:0.0},{f.y:0.0}) stands in a street of now: left out"); } else { d.standing = true; d.pole = p; }
            }
            cache[key] = d; return d;
        }
    }
}

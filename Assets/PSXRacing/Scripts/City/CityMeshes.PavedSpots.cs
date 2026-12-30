using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ======================================================================
        //  PAVED SPOTS (GROUND, 12-28; South Tryon x Bland, the east corner). Farther than 1.1 km from the Square the ground between a walk and a
        //  building is lawn unless the survey draws something there, so a corner that is concrete from the curb to the wall got a wedge of grass.
        //  <project>/CityPlan/charlotte_pavespots.bytes ("PVSP" v1: count, then per spot its number of corners and x, z in city metres; written by
        //  tools/city/pave_spots.py from pave_spots.tsv) holds such places, each read on the State's overhead photo. Baking only.
        //  PSX_CITY_PAVESPOTS=1 (off: as before).
        // ======================================================================
        public static readonly bool PaveSpotsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAVESPOTS") == "1";
        static List<Vector2[]> paveSpots; static bool paveSpotsTried;

        /// <summary>(MEDIANS 12-30) Does a listed spot cover this point (city metres)?</summary>
        static bool PaveSpotAt(Vector3 v)
        {
            PaveSpotsLoad(); if (paveSpots == null) return false; bool any = false;   // (the medians are built before the ground asks for the list)
            foreach (var p in paveSpots) { bool c = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) if (p[i].y > v.z != p[j].y > v.z && v.x < (p[j].x - p[i].x) * (v.z - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c; any |= c; }
            return any;
        }
        /// <summary>Reads the list once.</summary>
        static void PaveSpotsLoad()
        {
            if (!PaveSpotsOn || paveSpotsTried) return;
            paveSpotsTried = true; var by = CityPlanBytes("charlotte_pavespots.bytes"); if (by == null) { Debug.LogWarning("[PaveSpots] CityPlan/charlotte_pavespots.bytes missing"); return; }
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "PVSP" || r.ReadInt32() != 1) { Debug.LogWarning("[PaveSpots] charlotte_pavespots.bytes is not PVSP v1"); return; }
                var l = new List<Vector2[]>(); for (int n = r.ReadInt32(); n > 0; n--) { var p = new Vector2[r.ReadInt32()]; for (int k = 0; k < p.Length; k++) p[k] = new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale; l.Add(p); }
                paveSpots = l; Debug.Log($"[PaveSpots] {l.Count} spots");
            }
        }
        /// <summary>The paved spots join the tile's paved outlines (PrepareGround2).</summary>
        static void G2PaveSpots(Vector2 lo, Vector2 hi)
        {
            if (!PaveSpotsOn) return;
            PaveSpotsLoad();
            if (paveSpots == null) return;
            foreach (var p in paveSpots)
            {
                bool near = false; foreach (var q in p) near |= q.x > lo.x - 20f && q.x < hi.x + 20f && q.y > lo.y - 20f && q.y < hi.y + 20f; if (near) G2AddPoly(p);
            }
        }
    }
}

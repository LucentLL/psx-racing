#if UNITY_EDITOR
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>HDBLDG (2026-12-21): for the texture round's pictures (Editor/CityRefSpots.HdBldg.cs) - which mapped building
    /// wears a given column of the facade atlas. Editor only; reads, builds nothing. (Not under Scripts/City: those sources are the baked
    /// tiles' fingerprint.)</summary>
    public static partial class CityMeshes
    {
        /// <summary>The building of facade column <paramref name="look"/> within <paramref name="r"/> m of
        /// <paramref name="p"/> that shows the most wall for its distance (a low or mid-rise one: 6 to 30 m tall, no house,
        /// no part, nothing a model replaced). Never call it while a tile is being built (it borrows the builder's statics).</summary>
        public static bool HbLookNear(CityMap map, Vector2 p, float r, int look, out CityMap.Footprint best)
        {
            best = null; float bs = 0f;
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f == null || f.hidden || f.part || f.replaced || f.propKind != 0 || f.style == 3 || f.h < 6f || f.h > 30f || f.hu < 7f) continue;
                float d = (f.centre - p).magnitude;
                if (d > r) continue;
                float score = Mathf.Min(f.hu, 30f) * Mathf.Min(f.h, 14f) / (150f + d);
                if (score <= bs || FootprintLook(map, i) != look) continue;
                if (!map.NearestRoadPoint(f.centre, f.hv + 45f, true, out _, out _, out _)) continue;   // a street in front of it
                bs = score; best = f;
            }
            return best != null;
        }

        static int FootprintLook(CityMap map, int fi)
        {
            var f = map.footprints[fi];
            FacadeArgs(map, fi, f, f, f.h, out byte pm, out Color32 pc, out byte pr, out float ph);
            PickFacade(f.centre, (byte)(f.style == 4 ? 2 : f.style), f.use, pm, pc, 0f, ph, pr);
            int look = facLook;
            EndFacade();
            return look;
        }
    }
}
#endif

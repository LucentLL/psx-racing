using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  PAVEMENT HAS DEPTH (ROADS-3, owner 2026-12-20, the third time: "many
        //  seams in the asphalt, especially parking lots ... have no depth.
        //  Just pixel thin ... Uneven surfaces are realistic. Razor thin asphalt
        //  that you can see under isnt." and "Roads had depth because I
        //  specifically requested it and I saw it in game. Was it removed?").
        //  Baked into the tiles, so an environment switch only:
        //  PSX_CITY_PAVEDEPTH=1 on, 0 = the picture of PC134. Settable (the
        //  editor's before / after rebuilds the tiles between).
        // =====================================================================

        /// <summary>PSX_CITY_PAVEDEPTH (0 = as PC134).</summary>
        public static bool PaveDepthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAVEDEPTH") == "1";

        /// <summary>A lot's asphalt over the land beside it: a real lot's course
        /// (40 mm, inside the 25-50 mm of an overlay's edge). Laid ON the
        /// lattice the lot was paint on the ground (flush, no edge); lifted, its
        /// edge against the grass, dirt or a walk is a step the road slab
        /// (RoadSlab.cs) closes with a face down into the land.</summary>
        public const float LotLiftM = 0.04f;
        /// <summary>A step no taller than this always takes the road slab's face (RoadSlab.cs).</summary>
        const float PaveStepFaceM = 0.06f;
        /// <summary>Within this of a road's drawn pavement, a junction fan or a
        /// lot entrance's apron the lift runs out to nothing (the lot stays
        /// flush where a car drives onto it: no lip a wheel can catch).</summary>
        static readonly float[] LotLiftR = { 0.3f, 0.6f, 1.0f, 1.5f };
        static readonly Dictionary<long, float> lotLiftAt = new Dictionary<long, float>();
        public static int lotLiftTapered, lotLiftFull;
        static Vector3 lotLiftTile = new Vector3(float.NaN, 0f, 0f);

        /// <summary>A lot piece (tile frame) into its bucket, lifted by
        /// <see cref="LotLiftM"/> under PSX_CITY_PAVEDEPTH (each vertex by
        /// how far it lies from the road, so pieces sharing a vertex agree).</summary>
        static void EmitLotFlat(Bucket bk, List<Vector3> piece, Vector3 o, bool stall) { liftNow = true; try { EmitFlat(bk, piece, o, stall); } finally { liftNow = false; } }
        /// <summary>Only a lot's pieces are lifted (a yard's asphalt, CityMeshes.Ground2, lies on the land: lifted, its
        /// edges against the tracks stood in the air).</summary>
        static bool liftNow;

        /// <summary>Every flat paved piece (lots, aisles, the gaps between lots, a yard's asphalt: all of
        /// <see cref="EmitFlat"/>) lifted alike, so two of them side by side stay flush.</summary>
        static void LiftFlatPiece(List<Vector3> piece, Vector3 o)
        {
            if (PaveDepthOn && liftNow && tileLots.Count > 0)   // (a tile with no lot has no bands to run the lift out against)
            {
                if (lotLiftAt.Count > 200000 || o != lotLiftTile) { lotLiftAt.Clear(); lotLiftTile = o; }   // per tile: the bands are this tile's
                for (int k = 0; k < piece.Count; k++)
                {
                    var p = piece[k];
                    piece[k] = new Vector3(p.x, p.y + LotLift(p.x + o.x, p.z + o.z), p.z);
                }
            }
        }

        static float LotLift(float x, float z)
        {
            long key = ((long)Mathf.RoundToInt(x * 1000f) << 32) ^ (uint)Mathf.RoundToInt(z * 1000f);
            if (lotLiftAt.TryGetValue(key, out float got)) return got;
            float f = 1f;
            if (RoadNearLot(x, z)) f = 0f;
            else
                for (int r = 0; r < LotLiftR.Length && f >= 1f; r++)
                    for (int a = 0; a < 8; a++)
                    {
                        float ang = a * Mathf.PI * 0.25f;
                        if (RoadNearLot(x + Mathf.Cos(ang) * LotLiftR[r], z + Mathf.Sin(ang) * LotLiftR[r])) { f = (float)r / LotLiftR.Length; break; }
                    }
            if (f < 1f) lotLiftTapered++; else lotLiftFull++;
            return lotLiftAt[key] = LotLiftM * f;
        }

        static bool RoadNearLot(float x, float z)
        {
            var q = new Vector2(x, z);
            return OnBand(q) || OnFan(q) || (lotMapFor != null && ApronAt(lotMapFor, x, z));
        }
    }
}

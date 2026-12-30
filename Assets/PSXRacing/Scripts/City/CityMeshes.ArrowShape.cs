using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE LANE ARROWS AS THEY LIE ON THE ROAD (LANES 145, 12-29)
    //  The game's turn arrow is a right-angled hook 12 ft long with a small head. The painted one is 8 ft long: a shaft a foot wide that bends into the
    //  middle of a broad head. The straight arrow is 9.5 ft, the straight arrow with a turning branch 12 ft, its heavy shaft 2 ft beside the lane's middle.
    //  The turn arrow and the branches are the shapes the traced places have (tools/city/roadpaint/paintplan.py, measured on the overhead photographs).
    //  Measured on the photographs (12-29): straight on with a branch 3.2 and 4.0 m long, 2.1 m across (Eastway Drive); left and right 2.6 to 2.9 m long, 2.9 to
    //  3.3 m across (Hickory Grove Road, Johnson and Wales Way); all three ways 4.0 m long, 2.9 to 3.7 m across (Shamrock Drive and two more). Here 3.6, 2.5 and
    //  3.6 m long and 2.8 m across, so that they fit the 12 ft the rules keep free and a lane of 9 to 10 ft.
    //  Each arrow lies in the middle of the 12 ft (ArrowH) the placing rules keep free, so no arrow moves and no test changes.
    //  Few faces: the pavement is cut once at every length at which an arrow has a corner. The corners share these lengths: 6 rows for a turn arrow (the
    //  hook had 5), 7 for one with a branch and 2 for a straight one (as before).
    //  Off unless PSX_CITY_ARROWSHAPE=1: then Arrow and LaneArrow are the old ones.
    // ======================================================================
    public static partial class CityMeshes
    {
        static readonly bool ArrowShapeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ARROWSHAPE") == "1";

        // pieces: (metres forward, metres to the left) for every corner, all of them convex, three or four corners; a left arrow
        static readonly float[][] AsTurn =
        {
            new[] { 0f, -0.93f, 0.66f, -0.915f, 0.66f, -0.615f, 0f, -0.63f },          // the shaft, straight
            new[] { 0.66f, -0.915f, 1.10f, -0.80f, 1.10f, -0.48f, 0.66f, -0.615f },    // ... bending
            new[] { 1.10f, -0.80f, 1.45f, -0.585f, 1.45f, 0.17f, 1.10f, -0.48f },
            new[] { 1.45f, -0.585f, 1.66f, -0.30f, 1.66f, 0.17f, 1.45f, 0.17f },
            new[] { 1.66f, -0.30f, 1.81f, 0.17f, 1.66f, 0.17f },                       // ... into the head's middle
            new[] { 0.66f, 0.17f, 2.56f, 0.17f, 1.66f, 1.05f },                        // the head
        };
        static readonly float[][] AsThrough =
        {
            new[] { 0f, -0.13f, 1.95f, -0.13f, 1.95f, 0.13f, 0f, 0.13f },
            new[] { 1.95f, -0.42f, 2.9f, 0f, 1.95f, 0.42f },
        };
        // a shaft shared with a branch: 0 = the shaft's middle
        static readonly float[][] AsStem =
        {
            new[] { 0f, -0.15f, 2.50f, -0.15f, 2.50f, 0.15f, 0f, 0.15f },
            new[] { 2.50f, -0.42f, 3.60f, 0f, 2.50f, 0.42f },
        };
        static readonly float[][] AsFork = { new[] { 0f, -0.15f, 1.27f, -0.15f, 1.27f, 0.15f, 0f, 0.15f } };   // left and right, no straight on
        static readonly float[][] AsBranch =
        {
            new[] { 0.85f, 0.15f, 1.27f, 0.15f, 1.27f, 0.52f },
            new[] { 1.27f, 0.15f, 1.52f, 0.35f, 1.52f, 0.87f, 1.27f, 0.52f },
            new[] { 1.52f, 0.35f, 1.70f, 0.58f, 1.70f, 0.87f, 1.52f, 0.87f },
            new[] { 1.70f, 0.58f, 1.83f, 0.87f, 1.70f, 0.87f },
            new[] { 0.85f, 0.87f, 2.50f, 0.87f, 1.70f, 1.65f },
        };

        /// <summary>Pieces into the glyphs' own frame (x to the driver's right, y forward): side -1 as written, +1 the mirror image; the shape's length in the middle of ArrowH;
        /// left: how far its middle line lies left of the glyph's (right of it for the mirror image).</summary>
        static void AsPut(List<Vector2[]> into, float[][] shape, float length, int side, float left = 0f)
        {
            float y0 = 0.5f * (ArrowH - length);
            foreach (var p in shape)
            {
                var q = new Vector2[p.Length / 2];
                for (int i = 0; i < q.Length; i++) q[i] = new Vector2(side * (left + p[2 * i + 1]), y0 + p[2 * i]);
                into.Add(q);
            }
        }

        static void ShapeTurn(List<Vector2[]> into, int turn) => AsPut(into, AsTurn, 2.56f, turn > 0 ? 1 : -1);

        static void ShapeLane(List<Vector2[]> into, bool left, bool through, bool right)
        {
            if (!left && !right) { AsPut(into, AsThrough, 2.9f, 1); return; }
            if (!through && left != right) { ShapeTurn(into, left ? -1 : 1); return; }
            bool both = left && right; float len = through ? 3.6f : 2.5f;
            // one branch: the shaft stands on the side away from it, the whole arrow about the lane's middle; two: the shaft in the middle, the branches a sixth shorter, 2.8 m across (3.1 m on the road, where they touch the lane lines)
            int one = left ? -1 : 1; float beside = both ? 0f : -0.6f;
            AsPut(into, through ? AsStem : AsFork, len, one, beside);
            if (left) AsBranches(into, len, -1, beside, both); if (right) AsBranches(into, len, 1, beside, both);
        }

        static void AsBranches(List<Vector2[]> into, float len, int side, float beside, bool both)
        {
            int k = into.Count; AsPut(into, AsBranch, len, side, beside);
            if (both) for (; k < into.Count; k++) { var q = into[k]; for (int i = 0; i < q.Length; i++) q[i].x = side * (0.15f + (side * q[i].x - 0.15f) * 0.83f); }
        }
    }
}

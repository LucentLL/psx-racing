using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND D (12-08), THE SMEARED STRIP (PSX_CITY_JOINTFIX; =0 for this part alone: PSX_CITY_JOINTFIX_STRIPS).
    /// The route sweep on PC108: "a thin solid white line crosses between the dashes of the right lane line at an
    /// angle, with a smeared strip of road texture beside it" (u03350, u03450), "the lane line is a dark, smooth
    /// stripe with a thin white line along its edge and the dashes painted on it" (u08050, u07650), "the dashed line
    /// reads as dashed plus solid" (u03050), "the gaps between dashes are filled by a smooth dark-grey strip with thin
    /// light borders" (u06950) - read as two road surfaces lying over each other. They are ONE surface: wherever a
    /// span is drawn as columns (a taper, a line set that is not its texture's, a broken line cut from a solid
    /// column, lane-use paint) each pavement strip was given ALL the texels of a paint-free band of the texture -
    /// a whole lane's 3.66 m of asphalt squeezed into the 12-24 cm between two dashes (the GPU then reads a small
    /// mip: no grain, a flat dark stripe; and the band's end texels, a quarter texel from the next painted column,
    /// show as a thin light border), or into the narrowing strip of a taper.
    ///
    /// Now a strip NARROWER than its band takes that band's texels at their own scale: as many metres of texture as
    /// the strip is wide, from the band's middle (a strip with a line on one side only - a shoulder - from the line's
    /// side, so the rumble strip stays beside its edge line). A strip as wide as its band or wider is drawn as
    /// before. No vertex moves, no quad is added, no line's own strip changes.
    /// </summary>
    public static partial class CityMeshes
    {
        static readonly bool jointStripsEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX_STRIPS") != "0";
        /// <summary>Pavement strips at their texels' own scale.</summary>
        public static bool JointStripsOn => LineModel.JointFixOn && jointStripsEnv;
        public static int JointStripsTrue;

        /// <summary>The U range a pavement strip of width <paramref name="w"/> (metres) takes from the paint-free
        /// band (uL at its L column .. uR at its R column, uL >= uR) of a texture <paramref name="texWm"/> metres
        /// wide: the band itself where the strip is as wide; else w metres of it - anchor 0 from its middle,
        /// -1 from its L column, +1 from its R column.</summary>
        static void TrueBand(float texWm, float uL, float uR, float w, int anchor, out float tL, out float tR)
        {
            tL = uL; tR = uR;
            if (!JointStripsOn || texWm <= 1e-3f) return;
            float band = (uL - uR) * texWm;
            if (band <= 1e-3f || !(w < band * 0.98f)) return;
            float du = Mathf.Max(0f, w) / texWm;
            if (anchor < 0) tR = uL - du;
            else if (anchor > 0) tL = uR + du;
            else { float mid = 0.5f * (uL + uR); tL = mid + 0.5f * du; tR = mid - 0.5f * du; }
            JointStripsTrue++;
        }

        /// <summary><see cref="Strip"/> with its own U at each section (a strip that narrows along the span).</summary>
        static void Strip4(Bucket bk, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                           float aL, float bL, float aR, float bR, float uLA, float uRA, float uLB, float uRB, float v0, float v1)
        {
            var along = B.P - A.P;
            along = along.sqrMagnitude > 1e-8f ? along.normalized * ColumnOverlapM : Vector2.zero;
            float aS = A.s;
            Vector3 At(in Section c, float lL, float lR, float lat)
            {
                float t = lR - lL > 1e-4f ? Mathf.Clamp01((lat - lL) / (lR - lL)) : 0.5f;
                if (c.zoneEnd) return Vector3.Lerp(c.L, c.R, t);
                var q = c.P + c.right * lat + (c.s <= aS ? -along : along);   // (ROADS-1C: the paint keeps its 2 mm reach, as PC133)
                float y = Mathf.Lerp(c.L.y, c.R.y, t);
                return new Vector3(q.x - tileOrigin.x, y, q.y - tileOrigin.z);
            }
            bk.Quad(At(A, lLA, lRA, aL), At(B, lLB, lRB, bL), At(B, lLB, lRB, bR), At(A, lLA, lRA, aR),
                new Vector2(uLA, v0), new Vector2(uLB, v1), new Vector2(uRB, v1), new Vector2(uRA, v0));
        }
    }
}

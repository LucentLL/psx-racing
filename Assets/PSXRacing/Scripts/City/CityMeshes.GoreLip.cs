namespace PSXRacing.City
{
    /// <summary>
    /// THE GORE LIES LEVEL WITH ITS ROADS (CROSSING 144, 2026-12-25). The strip of pavement between a ramp and its freeway was one straight quad from 0.3 m under the one road to 0.3 m under the other, an inch down and
    /// lower still by the strip's own fall over those 0.3 m. So it met both roads at a lip of 4 to 6 cm, along the wheel's path of everybody who cuts a gore (I-485's ramps, Independence, I-277).
    /// Now it has a point on each road's drawn edge, GoreLipM under it; only the 0.3 m under each pavement go down as before (they floor the slot where an edge bends between two samples).
    /// PSX_CITY_GORELIP=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool GoreLipOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GORELIP") != "0";
        /// <summary>Under the road's edge: enough that the two sheets do not flicker, too little to feel.</summary>
        const float GoreLipM = 0.012f;
        public static int GoreLipStrips;
        /// <summary>One to one with goreQuads: the strip's points on the two edges (host's before and here, branch's here and before). World space.</summary>
        static readonly System.Collections.Generic.List<(UnityEngine.Vector3 a, UnityEngine.Vector3 b, UnityEngine.Vector3 c, UnityEngine.Vector3 d)> goreLips = new System.Collections.Generic.List<(UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Vector3)>(64);
        /// <summary>One to one with them: the freeway and the ramp the strip lies between.</summary>
        static readonly System.Collections.Generic.List<(int host, int branch)> goreOf = new System.Collections.Generic.List<(int host, int branch)>(64);
        /// <summary>The six triangles a strip is drawn in: under the host's pavement, across the gore, under the branch's.</summary>
        static void GoreLipTri(int g, int tri, out UnityEngine.Vector3 A, out UnityEngine.Vector3 B, out UnityEngine.Vector3 C)
        {
            var (a, b, c, d) = goreQuads[g]; var (ma, mb, mc, md) = goreLips[g];
            if (tri < 2) { c = mb; d = ma; } else if (tri < 4) { a = ma; b = mb; c = mc; d = md; } else { a = md; b = mc; }
            A = a; B = (tri & 1) == 0 ? b : c; C = (tri & 1) == 0 ? c : d;
        }
    }
}

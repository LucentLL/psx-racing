using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CARS' POOL MAP, DRAWN WHEN IT CHANGES (round LAMPSTILL-1230, LAB row "poolonce", off until it is proven to matter).
    ///
    /// One map holds the light of every lit car without a place among the four full beams (CarLights.Pools.cs). It was cleared and
    /// drawn again twice in every frame, in a pause too: after the cars have moved, and once more for the camera that looks. In the
    /// owner's video of 12-30 the light of all of them is gone at once in some pictures while nothing in the scene moves. Whether a
    /// picture was taken between the clearing and the drawing is NOT PROVEN; but nothing needs that second drawing when the first
    /// one put the same lamps in the same places.
    ///
    /// With the row on: the same lamps, the same window = the map that hangs there stays. Anything new is drawn into a second map,
    /// and the finished one is what was shown until then. NIGHT 4 and LIGHTS STOP AT WALLS cut the pools with a texture that changes
    /// by itself: with either of them on every push draws, as before, but into the two maps in turn.
    /// </summary>
    public partial class CarLights
    {
        public const bool PoolOnceDefault = false;
        /// <summary>LAB "poolonce"; PSX_POOLONCE=1/0 holds it.</summary>
        public static bool PoolOnce = System.Environment.GetEnvironmentVariable("PSX_POOLONCE") is string v ? v != "0" : PoolOnceDefault;
        /// <summary>Drawings of the map since the start, and pushes that found it as it was (tests).</summary>
        public static int PoolDraws { get; private set; }
        public static int PoolStood { get; private set; }

        static RenderTexture poolTexOther;
        static Vector4[] poolWas = new Vector4[0];
        static int poolWasN = -1;
        static Vector4 poolWasWindow, poolWasBeam;

        static RenderTexture NewPoolMap()
        {
            var t = new RenderTexture(PoolRes, PoolRes, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "PSXCarPools", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.DontSave,
            };
            t.Create();
            return t;
        }

        /// <summary>True: the map that hangs there has these very lamps in this very window. False: it is to be drawn, and what it
        /// will hold is kept to be asked for next time.</summary>
        static bool PoolMapStands(Vector4 window, Vector4 beam)
        {
            int n = pU0.Count / 4;   // (a lamp's four corners carry the same numbers)
            bool same = !StreetLights.OccOn && n == poolWasN && poolTex != null && poolTex.IsCreated() && Same(window, poolWasWindow) && Same(beam, poolWasBeam);
            if (poolWas.Length < n * 4) { poolWas = new Vector4[Mathf.Max(n * 4, 64)]; same = false; }
            for (int i = 0; i < n; i++)
            {
                int k = i * 4;
                if (same && !(Same(poolWas[k], pU0[k]) && Same(poolWas[k + 1], pU1[k]) && Same(poolWas[k + 2], pU2[k]) && Same(poolWas[k + 3], pU3[k]))) same = false;
                poolWas[k] = pU0[k]; poolWas[k + 1] = pU1[k]; poolWas[k + 2] = pU2[k]; poolWas[k + 3] = pU3[k];
            }
            poolWasN = n; poolWasWindow = window; poolWasBeam = beam;
            if (same) PoolStood++;
            return same;
        }

        /// <summary>To the last bit (Vector4's own == lets a hundred-thousandth pass).</summary>
        static bool Same(Vector4 a, Vector4 b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
    }
}

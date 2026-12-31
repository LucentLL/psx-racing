using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CARS' POOL MAP, DRAWN WHEN IT CHANGES (round LAMPSTILL-1230, LAB row "poolonce", on since PC151).
    ///
    /// One map holds the light of every lit car without a place among the four full beams (CarLights.Pools.cs). It was cleared and
    /// drawn again twice in every frame, in a pause too: after the cars have moved, and once more for the camera that looks. In the
    /// owner's video of 12-30 the light of all of them is gone at once in some pictures while nothing in the scene moves. Whether a
    /// picture was taken between the clearing and the drawing is NOT PROVEN; but nothing needs that second drawing when the first
    /// one put the same lamps in the same places. On and off give the same picture (a standing moment, compared pixel by pixel).
    ///
    /// With the row on a map that a picture may still read is never touched:
    ///  - one drawing a picture at most, by the push of the camera that looks (<see cref="PushForView"/>). The push after the cars
    ///    have moved leaves the last picture's map where it is; only what is drawn before the view reads it then (the mirrors, the
    ///    paint's reflections), one picture late;
    ///  - into the map that does NOT hang there; then the two change places;
    ///  - the same lamps in the same window (a pause) = no drawing at all;
    ///  - no lamp at all while lit cars stand in reach = the last map stays and the log says so, once a second at most. NIGHT 4 and LIGHTS STOP AT WALLS cut the pools with a texture that changes
    /// by itself: with either of them on every push draws, as before, but into the two maps in turn.
    /// </summary>
    public partial class CarLights
    {
        public const bool PoolOnceDefault = true;
        /// <summary>LAB "poolonce"; PSX_POOLONCE=1/0 holds it.</summary>
        public static bool PoolOnce = System.Environment.GetEnvironmentVariable("PSX_POOLONCE") is string v ? v != "0" : PoolOnceDefault;
        /// <summary>Drawings of the map since the start, and pushes that found it as it was (tests).</summary>
        public static int PoolDraws { get; private set; }
        public static int PoolStood { get; private set; }

        static RenderTexture poolTexOther;
        static bool poolForView;
        static int poolViewFrame = -9;
        static float poolToldAt = -9f;

        /// <summary>The push as the camera that looks begins to draw (StreetLights.OnBeginCamera), after everything has moved.</summary>
        internal static void PushForView()
        {
            poolForView = true;
            try { PushGlobals(); }
            finally { poolForView = false; }
        }

        /// <summary>True: this push leaves the pools alone, the view's own is still to come in this picture (it was there in the last
        /// one). And a push that has no camera leaves the last map hanging.</summary>
        static bool PoolWaits(Camera cam)
        {
            if (!Application.isPlaying || MeterHold || !lightsOn || !StreetLights.Night3 || poolTex == null || !poolTex.IsCreated()) return false;
            if (!poolForView) return Time.frameCount - poolViewFrame <= 1;
            poolViewFrame = Time.frameCount;
            return cam == null && sorted.Count > 0 && PoolKeeps("no main camera, " + sorted.Count + " lit cars");
        }

        /// <summary>The last map stays, if it has lamps in it.</summary>
        static bool PoolKeeps(string why)
        {
            if (!Application.isPlaying || poolWasN <= 0 || poolTex == null || !poolTex.IsCreated()) return false;
            float t = Time.realtimeSinceStartup;   // (for the log only)
            if (t - poolToldAt >= 1f) { poolToldAt = t; Debug.LogWarning("[CarLights] the cars' pools: " + why + "; the last map stays"); }
            return true;
        }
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

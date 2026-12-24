using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NOTHING IS REWRITTEN WHILE A PICTURE OF THE SAME FRAME STILL NEEDS IT (GPUCRASH, 12-24).
    ///
    /// Twice the graphics card froze (nvlddmkm 153, "device hung"). The first time it was the signal heads' lamp texture (proven,
    /// SignalHeads.TickLamps): written in LateUpdate, after CarReflections had handed the paint's faces, with the lamps in them,
    /// to the card. The second time (PC139, a race of the University City course, behind the loading screen) that texture was
    /// cured, and the freeze came in the second in which the loading screen fits the trees of every tile of the course: each fit
    /// takes the shrubs' cards out of a mesh the faces drew a moment before. NOT PROVEN for this one; but the pattern is the
    /// same, and it stood in more than one place. So all three ways round it, each with a switch of its own, for one build to
    /// tell them apart:
    ///   PSX_SAFE_FACES=0  the faces are drawn where they were, in the middle of the LateUpdates (<see cref="FacesLast"/>)
    ///   PSX_SAFE_CARDS=0  a fitted tile's shrub cards leave their mesh at once, in LateUpdate (<see cref="CardsEarly"/>)
    ///   PSX_SAFE_RINGS=0  one texture or mesh is written over and over, not one that has rested (<see cref="Rings"/>)
    /// </summary>
    public static class GpuSafe
    {
        static bool Env(string name) => System.Environment.GetEnvironmentVariable(name) != "0";
        /// <summary>The paint's faces after every LateUpdate that writes (the city's layers, the trees, the cars' shade).</summary>
        public static readonly bool FacesLast = Env("PSX_SAFE_FACES");
        /// <summary>A tile's shrub cards leave their mesh in the next Update, before anything of that frame is drawn.</summary>
        public static readonly bool CardsEarly = Env("PSX_SAFE_CARDS");
        public static readonly bool Rings = Env("PSX_SAFE_RINGS");
    }

    /// <summary>
    /// Copies of one small texture or mesh that is written again and again: <see cref="Next"/> gives one that no picture of the
    /// last <see cref="RestFrames"/> frames has used, and makes another if none has rested that long (up to a limit, then the
    /// one that rested longest).
    /// </summary>
    public sealed class RestRing<T> where T : Object
    {
        public const int RestFrames = 4;
        readonly List<T> of = new List<T>();
        readonly List<int> until = new List<int>();   // the frame each was last the current one
        readonly System.Func<T> make;
        readonly int most;
        int cur = -1;

        public RestRing(int most, System.Func<T> make) { this.most = most; this.make = make; }

        public int Count => of.Count;

        public T Next()
        {
            int now = Time.frameCount;
            if (cur >= 0) until[cur] = now;   // (shown up to here: this frame's pictures may have it)
            int at = -1;
            if (!GpuSafe.Rings) at = of.Count > 0 ? 0 : -1;
            else
                for (int i = 0; i < of.Count; i++)
                    if (i != cur && (at < 0 || until[i] < until[at])) at = i;
            bool rested = at >= 0 && (!GpuSafe.Rings || now - until[at] >= RestFrames);
            if (!rested && of.Count < most) { at = of.Count; of.Add(null); until.Add(now); }
            if (of[at] == null) of[at] = make();
            cur = at;
            until[at] = now;
            return of[at];
        }

        public void Clear()
        {
            foreach (var o in of) if (o != null) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
            of.Clear(); until.Clear(); cur = -1;
        }
    }

    /// <summary>CarReflections' turn at the end of the LateUpdates (<see cref="GpuSafe.FacesLast"/>): after the city's layers
    /// (0), the cockpit (1000), the trees (1400, 1500), the shade under the cars (1450) and the lawn (1600); before the loading
    /// screen's overview takes the camera (10000).</summary>
    [DefaultExecutionOrder(9000)]
    sealed class CarReflectionsTurn : MonoBehaviour
    {
        internal CarReflections of;
        void LateUpdate() { if (GpuSafe.FacesLast && of != null && of.isActiveAndEnabled) of.Turn(); }
    }
}

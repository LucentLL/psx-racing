using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE FLICKER CHECK's view of a car's lamps (round FLICKER-1214, Editor/FlickerCheck.Lights.cs): what each
    /// part of them is doing this frame, read only. Nothing in the game calls it.
    /// </summary>
    public partial class CarLights
    {
        public struct LampProbe
        {
            public bool lit, braking;
            /// <summary>bit 0/1 head lens L/R drawn, 2/3 tail lens L/R drawn, 4/5 beam cone L/R drawn.</summary>
            public int parts;
            /// <summary>Its weight in the per-pixel beam table at the last push (0: its light is the road pool's).</summary>
            public float tableW;
            /// <summary>Its slot's rank in the table's score order (-1: not scored).</summary>
            public int rank;
            public float score;
            public Vector3 head0, head1, tail0, tail1;
        }

        /// <summary>Every live CarLights (the probe walks them).</summary>
        public static IReadOnlyList<CarLights> ProbeAll => all;
        /// <summary>The table's cut score at the last push, and how many cars it took.</summary>
        public static float ProbeCut => carCut;
        public static int ProbeTaken => scoredCount;
        /// <summary>The cost probe: the next push runs the hold again in this frame (no time passes: no weight moves).</summary>
        public static void ProbeHoldAgain() { if (holdFrame == Time.frameCount) holdFrame = Time.frameCount - 1; }

        public LampProbe ProbeNow()
        {
            var p = new LampProbe { lit = LitNow, braking = braking, tableW = tableW, rank = -1 };
            for (int i = 0; i < 2; i++)
            {
                if (headLens[i] != null && headLens[i].enabled && headLens[i].gameObject.activeInHierarchy) p.parts |= 1 << i;
                if (tailLens[i] != null && tailLens[i].enabled && tailLens[i].gameObject.activeInHierarchy) p.parts |= 4 << i;
                if (beams[i] != null && beams[i].enabled && beams[i].gameObject.activeInHierarchy) p.parts |= 16 << i;
            }
            p.head0 = headLens[0] != null ? headLens[0].transform.position : transform.position;
            p.head1 = headLens[1] != null ? headLens[1].transform.position : transform.position;
            p.tail0 = tailLens[0] != null ? tailLens[0].transform.position : transform.position;
            p.tail1 = tailLens[1] != null ? tailLens[1].transform.position : transform.position;
            for (int c = 0; c < scoredCount; c++)
                if (scoredIdx[c] < sorted.Count && sorted[scoredIdx[c]] == this) { p.rank = c; p.score = scoredScore[c]; }
            // (the held table: its slot, -1 none)
            if (HoldBeams && Application.isPlaying && StreetLights.NoPop) p.rank = HeldIndex(this);
            return p;
        }
    }
}

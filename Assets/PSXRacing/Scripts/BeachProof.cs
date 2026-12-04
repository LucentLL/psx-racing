using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE BEACH PROOF STRETCH (beach-proof, 2026-12-04; built by Editor/PSXRacingBuilder.BeachProof.cs). One 300 m
    /// stretch of Emerald Isle built the way the Coast &amp; Dunes pack builds its own demo scene - a fine ground with
    /// dunes and the pack's sands blended by a splat, its dune grass and scrub at the demo's density, the rope fence
    /// and the wrack - and, beside it in the same scene, the venue's own ground over the same stretch. The LAB row
    /// "beachproof" flips the two LIVE (<see cref="On"/>): one set is active, the other off (renderers and colliders).
    /// PC content only: a phone build has no stretch and the row is hidden.
    /// </summary>
    public static class BeachProof
    {
        /// <summary>The default (NEW = true). Left OFF: see HANDOFF "BEACH PROOF 12-04" for why.</summary>
        public const bool DefaultOn = false;

        static bool on = ReadEnv();
        static bool ReadEnv()
        {
            string e = System.Environment.GetEnvironmentVariable("PSX_BEACHPROOF");
            if (e == "1") return true;
            if (e == "0") return false;
            return DefaultOn;
        }

        /// <summary>NEW (the proof stretch) or OLD (the venue's ground as it was). Live: every stretch in the open
        /// scenes follows at once.</summary>
        public static bool On
        {
            get => on;
            set { on = value; ApplyAll(); }
        }

        /// <summary>What the loaded scene holds ("BUILT, NEW" ...) for the LAB page; null when no stretch.</summary>
        public static string Built
        {
            get
            {
                var s = Object.FindFirstObjectByType<BeachProofStretch>(FindObjectsInactive.Include);
                return s == null ? null : (on ? "NEW" : "OLD");
            }
        }

        public static void ApplyAll()
        {
            foreach (var s in Object.FindObjectsByType<BeachProofStretch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                s.Apply();
        }
    }
}

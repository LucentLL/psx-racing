using UnityEngine;

namespace PSXRacing
{
    /// <summary>THE BEACH PROOF STRETCH's two sets (BeachProof.cs): shows the one <see cref="BeachProof.On"/> asks
    /// for - renderers and colliders together.</summary>
    public sealed class BeachProofStretch : MonoBehaviour
    {
        public GameObject oldSet, newSet;
        /// <summary>The stretch along the route (m from the start line), for the probes and the tools.</summary>
        public float fromM, toM;

        void Awake() => Apply();

        public void Apply()
        {
            bool n = BeachProof.On;
            if (newSet != null && newSet.activeSelf != n) newSet.SetActive(n);
            if (oldSet != null && oldSet.activeSelf == n) oldSet.SetActive(!n);
        }
    }
}

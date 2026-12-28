using UnityEngine;

namespace PSXRacing
{
    // Inactive prefab, loaded only for close inspection. The imported car stays
    // the authority on paint, popup lights, opening parts and collision.
    public sealed class InspectionKit : MonoBehaviour
    {
        public TextAsset profile;
        public Mesh[] closed, cutaway;
        public GameObject engine;
        public float finalDrive = 4.083f;

        public Mesh Match(Mesh shell)
        {
            if (shell != null)
                for (int i = 0; i < closed.Length; ++i)
                    if (closed[i] == shell) return cutaway[i];
            return null;
        }
    }
}

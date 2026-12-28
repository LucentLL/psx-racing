using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>Reads wheel and hub at the very end of a frame, as the picture has them (the wheels move in the physics step, the kit in LateUpdate at 900).
    /// In a file of its own name: Unity keeps an execution order only for those.</summary>
    [DefaultExecutionOrder(32000)]
    sealed class GearDrawn : MonoBehaviour
    {
        public InspectionGear gear; public System.Func<int, float> ride;
        public float most = -1f, off; public int frames, past;
        void LateUpdate()
        {
            if (gear == null || !gear.Inspecting) return;
            frames++; bool over = false;
            for (int i = 0; i < 4; i++)
            {
                float h = ride(i);
                most = Mathf.Max(most, h); over |= h > gear.Motion.Rise + 0.0005f;
                off = Mathf.Max(off, Mathf.Abs(h - gear.Motion.GetWheel(i).travelM));
            }
            if (over) past++;
        }
    }
}

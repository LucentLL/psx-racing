using Unity.Collections;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// UNDER A PARKED CAR (people153, 2026-12-31): who pulls off the road onto the verge drives the grass flat. One plant of a stage's woods laid down on its own
    /// foot, for as long as the stage is loaded: its row of the drawn matrices, and nothing else of the forest. A streamed city's slots are filled anew all the time
    /// and are left alone.
    /// </summary>
    public partial class MeshForest
    {
        /// <summary>Plant <paramref name="i"/> pressed flat. False: it cannot be done here.</summary>
        public bool Press(int i)
        {
            if (pooled || inst == null || i < 0 || i >= inst.Length || variants == null) return false; var m = transform.localToWorldMatrix * LocalOf(i); m.m10 *= 0.05f; m.m11 *= 0.05f; m.m12 *= 0.05f;
            if (worldM != null && i < worldM.Length) worldM[i] = m;
            if (matBuf == null || !matBuf.IsValid()) return worldM != null;
            var rows = new NativeArray<Vector4>(3, Allocator.Temp); rows[0] = new Vector4(m.m00, m.m01, m.m02, m.m03); rows[1] = new Vector4(m.m10, m.m11, m.m12, m.m13); rows[2] = new Vector4(m.m20, m.m21, m.m22, m.m23); matBuf.SetData(rows, 0, i * 3, 3); rows.Dispose(); return true;
        }
    }
}

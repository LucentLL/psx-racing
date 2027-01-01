using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CABIN'S THREE PEDALS, taken out of the cabin's one mesh so that they can move (owner, 2026-12-31, PC152 slide 2: "I'd like to see them use pedals accurately
    /// matching inputs"). In the owner's model they are three little boxes on the footwell's wall, nothing holds them. Whoever shows the cabin draws them (People/CockpitBody.cs).
    /// </summary>
    public static partial class CockpitModel
    {
        /// <summary>Clutch, brake, gas: about its own middle, with the lever it hangs on.</summary>
        public static readonly Mesh[] PedalMesh = new Mesh[3];
        /// <summary>Where the middles are, from the eye across, from the cabin's floor line up, ahead.</summary>
        public static readonly Vector3[] PedalAt = { new Vector3(-0.145f, 0.151f, 0.775f), new Vector3(-0.040f, 0.151f, 0.775f), new Vector3(0.071f, 0.151f, 0.775f) };
        public static bool HasPedals => PedalMesh[0] != null && PedalMesh[1] != null && PedalMesh[2] != null;

        static void CutPedals(Mesh cabin, Vector3[] pos, Vector3[] nrm, Vector2[] uv, string[] mats, int[][] subs)
        {
            int trim = System.Array.IndexOf(mats, "trim"); if (trim < 0) return; float eyeX = L != null ? L.eye.x : -0.405f; var keep = new List<int>(subs[trim].Length); var got = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int t = 0; t < subs[trim].Length; t += 3)
            {
                int k = Which(pos[subs[trim][t]]); if (k >= 0 && (Which(pos[subs[trim][t + 1]]) != k || Which(pos[subs[trim][t + 2]]) != k)) k = -1; var to = k < 0 ? keep : got[k]; for (int i = 0; i < 3; i++) to.Add(subs[trim][t + i]);
            }
            int Which(Vector3 v) { if (v.y < 0.10f || v.y > 0.20f || v.z < 0.758f || v.z > 0.792f) return -1; for (int k = 0; k < 3; k++) if (Mathf.Abs(v.x - eyeX - PedalAt[k].x) < 0.036f) return k; return -1; }
            for (int k = 0; k < 3; k++) if (got[k].Count != 36) { Debug.LogWarning("[Cockpit] pedal " + k + " is not the box it was (" + got[k].Count / 3 + " triangles): the pedals stay as they are"); return; }
            subs[trim] = keep.ToArray(); cabin.SetTriangles(subs[trim], trim, false);
            for (int k = 0; k < 3; k++)
            {
                var mid = new Vector3(eyeX + PedalAt[k].x, PedalAt[k].y, PedalAt[k].z); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var f = new List<int>();
                foreach (int i in got[k]) { f.Add(v.Count); v.Add(pos[i] - mid); n.Add(nrm[i]); u.Add(uv[i]); }
                // the lever: a flat bar from behind the pad up under the dashboard
                var dark = u[0]; Vector3 a = new Vector3(0f, 0.01f, 0.018f), b = new Vector3(0f, 0.32f, 0.045f); float w = 0.007f, d = 0.010f; Vector3[] c = { new Vector3(-w, 0f, -d), new Vector3(w, 0f, -d), new Vector3(w, 0f, d), new Vector3(-w, 0f, d) }; Vector3[] face = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) & 3, o = v.Count; v.Add(a + c[i]); v.Add(b + c[i]); v.Add(b + c[j]); v.Add(a + c[j]); for (int z = 0; z < 4; z++) { n.Add(face[i]); u.Add(dark); } f.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
                }
                var m = new Mesh { name = "Cockpit_pedal_" + k, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, u); m.SetTriangles(f, 0); m.RecalculateBounds(); m.RecalculateTangents(); m.UploadMeshData(true); PedalMesh[k] = m;
            }
        }
    }
}

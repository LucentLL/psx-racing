using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHERE THE PLATES STAND, IN THE RUNNING GAME (12-26). PSX_PLATE_TELL=1: every two seconds one line in the log for each license
    /// plate within 15 m of the camera: how far the panel behind it is at nine places of the plate, which mesh and shader that panel
    /// is, and the camera's near and far plane. A plate sunk by its own transform reads differently here than one that only loses in
    /// the depth buffer. Without the word nothing of this exists.
    /// </summary>
    public sealed class PlateTell : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_PLATE_TELL") != "1") return;
            var go = new GameObject("PlateTell"); DontDestroyOnLoad(go); go.AddComponent<PlateTell>();
        }

        float next;
        readonly List<Vector3> pts = new List<Vector3>(); readonly List<int> tri = new List<int>();

        void LateUpdate()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 2f;
            var cam = Camera.main; if (cam == null) return;
            foreach (var l in FindObjectsByType<CarLights>(FindObjectsSortMode.None))
            {
                var seat = l.PlateFace; var face = seat != null ? seat.GetComponent<MeshRenderer>() : null; if (face == null || !face.enabled || !face.gameObject.activeInHierarchy) continue;
                float far = Vector3.Distance(cam.transform.position, face.transform.position); if (far > 15f) continue;
                Debug.Log(Line(cam, l, face, far));
            }
        }

        string Line(Camera cam, CarLights l, MeshRenderer face, float far)
        {
            var s = new StringBuilder("[Plate] ").Append(l.name).Append(" at ").Append(face.transform.position.ToString("F3")).Append(", ").Append(far.ToString("0.0")).Append(" m from ")
                .Append(cam.name).Append(" near ").Append(cam.nearClipPlane).Append(" far ").Append(cam.farClipPlane).Append(", pull ").Append(PlateLamps.Pull).Append(", queue ").Append(face.sharedMaterial.renderQueue)
                .Append(", offset ").Append(face.sharedMaterial.HasProperty("_ZOffU") ? face.sharedMaterial.GetFloat("_ZOffU") : 0f);
            // nine places of the plate, and at each what lies nearest behind it (or before it: minus)
            var best = new float[9]; var who = new string[9]; for (int i = 0; i < 9; i++) best[i] = float.MaxValue;
            float scale = face.transform.lossyScale.z == 0f ? 1f : face.transform.lossyScale.z;
            foreach (var mf in l.transform.root.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<MeshRenderer>(); var m = mf.sharedMesh;
                if (r == null || !r.enabled || m == null || mf.transform == face.transform || mf.name == "PlateHolder" || mf.name == "PlateLamp" || r.bounds.SqrDistance(face.transform.position) > 0.04f) continue;
                if (!m.isReadable) { s.Append(" | ").Append(mf.name).Append(" cannot be read"); continue; }
                var to = face.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix; m.GetVertices(pts);
                for (int k = 0; k < m.subMeshCount; k++)
                {
                    m.GetTriangles(tri, k);
                    for (int i = 0; i + 2 < tri.Count; i += 3)
                    {
                        Vector3 a = to.MultiplyPoint3x4(pts[tri[i]]), b = to.MultiplyPoint3x4(pts[tri[i + 1]]), c = to.MultiplyPoint3x4(pts[tri[i + 2]]);
                        if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < -0.45f || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > 0.45f || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < -0.45f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > 0.45f) continue;
                        float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(area) < 1e-9f) continue;
                        for (int q = 0; q < 9; q++)
                        {
                            float x = (q % 3 - 1) * 0.45f, y = (q / 3 - 1) * 0.45f;
                            float u = ((x - a.x) * (c.y - a.y) - (c.x - a.x) * (y - a.y)) / area, v = ((b.x - a.x) * (y - a.y) - (x - a.x) * (b.y - a.y)) / area;
                            if (u < 0f || v < 0f || u + v > 1f) continue;
                            // (the plate's own z looks into the car)
                            float z = (a.z + u * (b.z - a.z) + v * (c.z - a.z)) * scale;
                            if (z < -0.05f || z >= best[q]) continue;
                            best[q] = z; var mat = k < r.sharedMaterials.Length ? r.sharedMaterials[k] : r.sharedMaterial;
                            who[q] = mf.name + "/" + m.name + (mat != null ? " " + mat.shader.name + " queue " + mat.renderQueue : "");
                        }
                    }
                }
            }
            s.Append(" | behind it, mm:");
            string last = null;
            for (int q = 0; q < 9; q++) { s.Append(' ').Append(best[q] < 9f ? (best[q] * 1000f).ToString("0.0") : "-"); if (who[q] != null) last ??= who[q]; }
            s.Append(" | ").Append(last ?? "nothing").Append(" | plate in the car ").Append(l.transform.InverseTransformPoint(face.transform.position).ToString("F4")).Append(" tilt ").Append(l.transform.InverseTransformDirection(face.transform.forward).ToString("F4"));
            return s.ToString();
        }
    }
}

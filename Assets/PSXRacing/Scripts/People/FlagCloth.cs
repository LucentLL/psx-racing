using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>THE RACE FLAG'S CLOTH (owner, 2026-12-31, PC152 slide 14: "low frame rate, even when waving flag"): it was a bent board that turned with the pole.
    /// Now a small sheet hangs on the pole by its edge, trails behind the hand and flutters: 9 by 3 points on strings, moved every frame while somebody can see it.</summary>
    sealed class FlagCloth : MonoBehaviour
    {
        const int W = 9, H = 3; const float Long = 0.62f, High = 0.46f, Low = 0.26f; Mesh mesh; MeshRenderer r; readonly Vector3[] at = new Vector3[W * H], was = new Vector3[W * H]; Vector3[] v, n; Vector3[] rest, restN; bool laid; float left;
        /// <summary>The cloth's corners come first in the mesh, front side then back, column by column (Props.Flag); the pole's follow.</summary>
        internal void Take(Mesh like)
        {
            mesh = Instantiate(like); mesh.name = "Race flag, waved"; mesh.hideFlags = HideFlags.DontSave; mesh.MarkDynamic(); GetComponent<MeshFilter>().sharedMesh = mesh; r = GetComponent<MeshRenderer>(); rest = mesh.vertices; restN = mesh.normals; v = mesh.vertices; n = mesh.normals; mesh.bounds = new Bounds(new Vector3(0f, 0.4f, 0f), Vector3.one * 1.9f);
        }
        void OnDestroy() { if (mesh != null) Destroy(mesh); }
        static Vector3 Rest(int i, int j) => new Vector3(i * Long / (W - 1), Low + j * High / (H - 1), 0f);

        void LateUpdate()
        {
            if (mesh == null) return; if (!PeopleLife.Smooth) { if (laid) { mesh.vertices = rest; mesh.normals = restN; laid = false; } return; }
            var cam = Camera.main; if (!r.isVisible || cam == null || (cam.transform.position - transform.position).sqrMagnitude > 150f * 150f) { laid = false; return; }
            var m = transform.localToWorldMatrix; float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!laid) { laid = true; for (int i = 0; i < W; i++) for (int j = 0; j < H; j++) at[i * H + j] = was[i * H + j] = m.MultiplyPoint3x4(Rest(i, j)); }
            const float Step = 1f / 120f; left += dt; float t = Time.time; int steps = Mathf.Min(6, (int)(left / Step)); left = Mathf.Min(left - steps * Step, Step);
            for (int s = 0; s < steps; s++)
            {
                for (int i = 1; i < W; i++) for (int j = 0; j < H; j++)
                {
                    int k = i * H + j; Vector3 a = at[k], vel = a - was[k]; was[k] = a; float gust = Mathf.Sin(t * 9f - i * 1.1f + j * 0.7f) + 0.6f * Mathf.Sin(t * 15.7f - i * 1.9f);
                    at[k] = a + vel * 0.955f + (new Vector3(0f, -4.2f, 0f) + new Vector3(1.6f, 0.3f, 1.1f) * (0.8f + 0.5f * Mathf.Sin(t * 1.3f)) + new Vector3(-0.5f, 0.2f, 0.8f) * (gust * 2.6f * i / (W - 1))) * (Step * Step);
                }
                for (int go = 0; go < 4; go++)
                {
                    for (int j = 0; j < H; j++) at[j] = m.MultiplyPoint3x4(Rest(0, j));
                    for (int i = 0; i < W; i++) for (int j = 0; j < H; j++)
                    {
                        if (i > 0) Tie(i * H + j, (i - 1) * H + j, Long / (W - 1), i == 1); if (j > 0 && i > 0) Tie(i * H + j, i * H + j - 1, High / (H - 1), false); if (i > 1) Tie(i * H + j, (i - 2) * H + j, 2f * Long / (W - 1), i == 2, 0.12f);
                        if (i > 0 && j > 0) Tie(i * H + j, (i - 1) * H + j - 1, Diag, i == 1, 0.5f); if (i > 0 && j < H - 1) Tie(i * H + j, (i - 1) * H + j + 1, Diag, i == 1, 0.5f);
                    }
                }
            }
            var back = transform.worldToLocalMatrix;
            for (int i = 0; i < W; i++) for (int e = 0; e < 2; e++)
            {
                int j = e == 0 ? 0 : H - 1; Vector3 p = back.MultiplyPoint3x4(at[i * H + j]), along = back.MultiplyVector(at[Mathf.Min(i + 1, W - 1) * H + j] - at[Mathf.Max(i - 1, 0) * H + j]), up = back.MultiplyVector(at[i * H + H - 1] - at[i * H]); var nn = Vector3.Cross(along, up).normalized;
                int f = i * 2 + e, b = W * 2 + i * 2 + e; v[f] = p + nn * 0.002f; v[b] = p - nn * 0.002f; n[f] = nn; n[b] = -nn;
            }
            mesh.vertices = v; mesh.normals = n;
        }
        static readonly float Diag = new Vector2(Long / (W - 1), High / (H - 1)).magnitude;
        void Tie(int a, int b, float len, bool held, float stiff = 1f)
        {
            Vector3 d = at[a] - at[b]; float l = d.magnitude; if (l < 1e-5f) return; d *= (l - len) / l * stiff; if (held) at[a] -= d; else { at[a] -= d * 0.5f; at[b] += d * 0.5f; }
        }
    }
}

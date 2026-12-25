using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    // (dragstrip-1225) The drag strip's drives and its track on the round map: they are no streets of the city's graph, so the
    // streets' mesh knows nothing of them. Drawn with the live marks while the strip stands and is near: about sixty short lines.
    public partial class HudMinimap
    {
        internal void StripRoads(VertexHelper vh)
        {
            if (!DragStrip.Open || car == null) return;
            var site = DragStrip.Site; var here = site.Strip(car.position.x, car.position.z);
            float lim = half * CircleFrac, seen = lim * (1f + ArrowDrop) / Mathf.Max(1e-4f, lScale);
            if (here.x < -600f - seen || here.x > 1240f + seen || here.y < -230f - seen || here.y > 80f + seen) return;
            foreach (var p in site.Paths)
            {
                if (!p.name.StartsWith("map ", System.StringComparison.Ordinal)) continue;
                bool track = p.name == "map track";
                var col = track ? ColFwy : ColMajor; float width = (track ? 2.6f : 1.5f) * half / 72f, step = lim * 0.12f;
                for (int i = 1; i < p.stY.Length; i++)
                {
                    Vector3 a = site.World(p.stY[i - 1].x, p.stY[i - 1].y, 0f), b = site.World(p.stY[i].x, p.stY[i].y, 0f);
                    Vector2 q0 = LiveLocal(new Vector2(a.x, a.z)), q1 = LiveLocal(new Vector2(b.x, b.z));
                    // only what crosses the circle, in short lengths: each fades on the rim as the streets do
                    var d = q1 - q0; float len = d.magnitude; if (len < 1e-3f) continue; d /= len;
                    float mid = -Vector2.Dot(q0, d), off2 = (q0 + d * mid).sqrMagnitude; if (off2 >= lim * lim) continue;
                    float half2 = Mathf.Sqrt(lim * lim - off2), t0 = Mathf.Max(0f, mid - half2), t1 = Mathf.Min(len, mid + half2); if (t1 <= t0) continue;
                    int n = Mathf.Clamp(Mathf.CeilToInt((t1 - t0) / step), 1, 20); var u = q0 + d * t0; byte ua = Rim(u.magnitude, lim, col.a);
                    for (int k = 1; k <= n; k++)
                    {
                        var v = q0 + d * Mathf.Lerp(t0, t1, k / (float)n); byte va = Rim(v.magnitude, lim, col.a);
                        if (ua > 0 || va > 0) Quad(vh, u, v, width, col, ua, va, 0f);
                        u = v; ua = va;
                    }
                }
            }
        }
        static byte Rim(float r, float lim, byte a)
        {
            float k = Mathf.Clamp01((r - lim * FadeInFrac) / Mathf.Max(1e-3f, lim * (1f - FadeInFrac)));
            return (byte)Mathf.RoundToInt(a * (1f - k * k * (3f - 2f * k)));
        }
    }
}

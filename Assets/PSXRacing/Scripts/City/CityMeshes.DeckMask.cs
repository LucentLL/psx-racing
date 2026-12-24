using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace PSXRacing.City
{
    // (MEDIANS-1224, 12-24) A BRIDGE OVER A MEASURED JUNCTION KEEPS ITS DECK. While the roads are laid, RsMasked leaves out every
    // piece whose middle lies inside a solved junction's outline: the junction's own pavement is there. It looked from above only, so
    // a bridge that crosses OVER such a junction lost its road, its parapets and its slab (North Caldwell Street over I-277, 19 m; two
    // ramps, 15 and 14 m), and a road that passes UNDER a junction on a bridge would lose its pavement the same way. A piece more
    // than LevelM above or below the junction's own pavement belongs to another road and is laid. PSX_CITY_DECKMASK=0: as before.
    public static partial class CityMeshes
    {
        public static bool DeckMaskOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKMASK") != "0";
        /// <summary>The survey patch's own clearing keeps what lies this far over it (SpClearOverM): the same height here.</summary>
        public const float LevelM = 3.5f;
        /// <summary>(tools) how often a piece was kept by its height.</summary>
        public static int DeckMaskKept;
        sealed class LevelBox { public float lo, hi; }
        static readonly ConditionalWeakTable<List<float>, LevelBox> levelOf = new ConditionalWeakTable<List<float>, LevelBox>();

        /// <summary>A height (world) at a point inside a junction's outline (its own frame) lies on another level than its pavement.</summary>
        public static bool OtherLevel(JunctionSurfaces.Built b, Vector2 p, float y)
        {
            var r = b.res; int n = r.fillY != null ? r.fillY.Count : 0; if (n == 0 || n < r.fillVerts.Count) return false;
            if (!levelOf.TryGetValue(r.fillY, out var box))
            {
                box = new LevelBox { lo = float.MaxValue, hi = float.MinValue };
                for (int i = 0; i < n; i++) { float v = r.fillY[i]; if (v < box.lo) box.lo = v; if (v > box.hi) box.hi = v; }
                try { levelOf.Add(r.fillY, box); } catch (System.ArgumentException) { }   // (another worker was first)
            }
            if (y <= box.lo + LevelM && y >= box.hi - LevelM) return false;   // within reach of all of it: the junction's
            float s = SurfaceYIn(r, p); if (Mathf.Abs(y - s) <= LevelM) return false; DeckMaskKept++; return true;
        }

        /// <summary>The junction's pavement height at a point of its outline: on its triangle, or (an island) its nearest corner's.</summary>
        public static float SurfaceYIn(JunctionOutline.Result r, Vector2 p)
        {
            for (int t = 0; t + 2 < r.tris.Count; t += 3)
            {
                int i0 = r.tris[t], i1 = r.tris[t + 1], i2 = r.tris[t + 2]; Vector2 a = r.fillVerts[i0], b = r.fillVerts[i1], c = r.fillVerts[i2];
                float det = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(det) < 1e-6f) continue;
                float w1 = ((p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y)) / det, w2 = ((b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y)) / det;
                if (w1 >= -1e-4f && w2 >= -1e-4f && w1 + w2 <= 1.0001f) return r.fillY[i0] + w1 * (r.fillY[i1] - r.fillY[i0]) + w2 * (r.fillY[i2] - r.fillY[i0]);
            }
            float best = float.MaxValue, y = r.fillY[0];
            for (int i = 0; i < r.fillY.Count && i < r.fillVerts.Count; i++) { float d = (r.fillVerts[i] - p).sqrMagnitude; if (d < best) { best = d; y = r.fillY[i]; } }
            return y;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// The YIELD sign (PSX_CITY_ROUNDABOUT=1): the red and white triangle, 36 in, on the STOP sign's post, at every entry of a
    /// roundabout whose photo shows yield teeth (their places come with the ring's plan, CityMeshes.RbYields). No STOP sign and no
    /// stop bar stands at a ring's entry (<see cref="RingArm"/>).
    /// One sign is written in one go: the post (20 vertices), the face (<see cref="YieldFaceVerts"/>, the first ones after the post
    /// on the sheet's STOP cell) and the back (<see cref="YieldBackVerts"/>).
    /// </summary>
    public static partial class CitySignals
    {
        public const int YieldFaceVerts = 9 + 4 * 16, YieldBackVerts = 6;
        const float YieldSideM = 0.914f, YieldBorderM = 0.105f;
        // two plain spots of the sheet's STOP cell: its red and its white
        static readonly Vector2 YieldRed = new Vector2(0.301f, 0.879f), YieldWhite = new Vector2(0.957f, 0.066f);
        public static int YieldsStood, YieldsRefused, RingStops;

        static bool RingArm(Junction j, Approach a)
        {
            if (!CityMeshes.RoundaboutOn || !CityMeshes.RbAtRing(mapNow.nodes[a.node], 1f)) return false; RingStops++; return true;
        }

        static void RingYields(SignalTile st)
        {
            var l = CityMeshes.RoundaboutOn ? CityMeshes.RbYields(st.tx, st.tz) : null; if (l == null) return;
            foreach (var (at, up) in l)
            {
                // where the plan says, else a little farther from the ring or from the road
                var rgt = new Vector2(-up.y, up.x); bool ok = false;   // up looks away from the ring: the driver comes along -up, his right is this
                for (int k = 0; k < 15 && !ok; k++)
                {
                    var f = at + up * (1.5f * (k % 5)) + rgt * (0.5f * (k / 5)); if (!FootOk(f, 0.3f, 0.05f)) continue; float g = Ground(f); Claim(f, 0.6f); EmitYieldSign(new Vector3(f.x, g, f.y), up); st.yields.Add(new Stop { foot = new Vector3(f.x, g, f.y), face = up, edge = -1 }); ok = true;
                }
                if (ok) YieldsStood++; else { YieldsRefused++; Debug.Log($"[Roundabouts] no clear place for the yield sign at ({at.x:0.0}, {at.y:0.0})"); }
            }
        }

        static void EmitYieldSign(Vector3 foot, Vector2 look)
        {
            Vector3 n = new Vector3(look.x, 0f, look.y).normalized, up = Vector3.up, r = Vector3.Cross(n, up).normalized;   // r: the driver's right
            float H = YieldSideM * 0.8660254f, y0 = foot.y - FootSinkM, top = foot.y + SignBottomM + H, y1 = top - 0.06f;
            Box(new Vector3(foot.x, (y0 + y1) * 0.5f, foot.z), r * (PostW * 0.5f), up * ((y1 - y0) * 0.5f), n * (PostW * 0.5f), CellMetal, true);
            var c = new Vector3(foot.x, top, foot.z) + n * (PostW * 0.5f + 0.02f);   // the middle of the top edge
            // the red triangle, its corners cut round
            const float cut = 0.045f; float h = YieldSideM * 0.5f; var o = new[] { P(-h + cut, 0f), P(h - cut, 0f), P(h - cut * 0.5f, -cut * 0.866f), P(cut * 0.5f, -H + cut * 0.866f), P(-cut * 0.5f, -H + cut * 0.866f), P(-h + cut * 0.5f, -cut * 0.866f) };
            Vector3 P(float x, float y) => c + r * x + up * y;
            Poly(o, n, YieldRed, CellStop);
            // the white one in it, a hair in front
            float ih = h - YieldBorderM * 1.7320508f, iy = -YieldBorderM, id = 2f * ih * 0.8660254f; var fr = n * 0.003f; Poly(new[] { P(-ih, iy) + fr, P(ih, iy) + fr, P(0f, iy - id) + fr }, n, YieldWhite, CellStop);
            // YIELD in red
            const float lh = 0.088f, lw = 0.058f, sw = 0.017f, gap = 0.021f; float x = -0.5f * (4f * lw + sw + 4f * gap), yb = iy - 0.034f - lh; fr = n * 0.006f;
            void Q(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy) => Poly(new[] { P(x + ax, yb + ay) + fr, P(x + bx, yb + by) + fr, P(x + cx, yb + cy) + fr, P(x + dx, yb + dy) + fr }, n, YieldRed, CellStop);
            void R(float a, float b, float x2, float y2) => Q(a, y2, x2, y2, x2, b, a, b);
            float m = 0.5f * lw, s2 = 0.5f * sw;
            Q(0f, lh, sw * 1.15f, lh, m + s2, 0.45f * lh, m - s2, 0.40f * lh); Q(lw - sw * 1.15f, lh, lw, lh, m + s2, 0.40f * lh, m - s2, 0.45f * lh); R(m - s2, 0f, m + s2, 0.45f * lh); x += lw + gap;       // Y
            R(0f, 0f, sw, lh); x += sw + gap;                                                                                                                                                        // I
            R(0f, 0f, sw, lh); R(sw, lh - sw, lw, lh); R(sw, 0.5f * (lh - sw), lw * 0.85f, 0.5f * (lh + sw)); R(sw, 0f, lw, sw); x += lw + gap;                                                        // E
            R(0f, 0f, sw, lh); R(sw, 0f, lw, sw); x += lw + gap;                                                                                                                                     // L
            R(0f, 0f, sw, lh); R(sw, lh - sw, 0.62f * lw, lh); R(sw, 0f, 0.62f * lw, sw); R(lw - sw, 0.28f * lh, lw, 0.72f * lh); Q(0.62f * lw, lh, lw, 0.72f * lh, lw - sw, 0.72f * lh, 0.62f * lw, lh - sw); Q(0.62f * lw, sw, lw - sw, 0.28f * lh, lw, 0.28f * lh, 0.62f * lw, 0f);   // D
            void Poly(Vector3[] v, Vector3 nn, Vector2 uv, Color32 cell)
            {
                int i0 = vs.Count; foreach (var q in v) { vs.Add(q); ns.Add(nn); cols.Add(cell); uvs.Add(uv); wire.Add(Vector2.zero); }
                for (int k = 1; k + 1 < v.Length; k++) { bool f = Vector3.Dot(Vector3.Cross(vs[i0 + k] - vs[i0], vs[i0 + k + 1] - vs[i0]), nn) > 0f; tris.Add(i0); tris.Add(i0 + (f ? k : k + 1)); tris.Add(i0 + (f ? k + 1 : k)); }
            }
            // the back: bare metal
            var back = new Vector3[6]; for (int k = 0; k < 6; k++) back[k] = o[k] - n * 0.012f; Poly(back, -n, new Vector2(0.4f, 0.4f), CellMetal);
        }
    }
}

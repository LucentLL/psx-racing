using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  THE ROUND CORNERS OF A SIDE STREET WITHOUT A PIECE OF ITS OWN (GROUND 12-30)
        //
        //  An entry of kind 4 in Resources/charlotte_curbopen.bytes, next to the street's mouth (kind 3): four corners, the first two along the curb on the
        //  side of the asphalt, the other two behind them (from the second back to the first). A row of them is one corner as the photo shows it: a curb
        //  round the turn and concrete behind it, from the street's sidewalk to the curb of the drive. The curb ended in the open there, with a wedge of
        //  grass over the asphalt (the drive at 6672,12187). With PSX_CITY_STREETOPEN=1 only; off: such an entry is not read.
        // ==================================================================
        static readonly List<Vector2[]> copnCorner = new List<Vector2[]>();

        // An entry of kind 5: a way on a lot where the photo shows cars driving, a drive or the shopping center's own street. No stall lines there and no parked cars.
        static readonly List<Vector2[]> copnWay = new List<Vector2[]>();
        static bool WayHere(Vector2 p) { CurbOpenLoad(); foreach (var Q in copnWay) if (CoIn(Q, p)) return true; return false; }

        /// <summary>The driving surface one sees at a point as it is laid now: the top one of the sheets within two feet of the lowest (NaN: none). The lowest alone was the lot under the drive's lip, and the curb sank under the asphalt there.</summary>
        static readonly List<float> ccHere = new List<float>();
        static float CcRoadY(Vector2 w, Vector3 o)
        {
            float low = float.NaN, x = w.x - o.x, z = w.y - o.z; ccHere.Clear();
            for (int s = 0; s < buckets.Length; s++)
            {
                if (buckets[s] == null || !RoadSlot(s, out _, out _)) continue; var bk = buckets[s];
                for (int k = 0; k + 2 < bk.t.Count; k += 3)
                {
                    Vector3 a = bk.v[bk.t[k]], b = bk.v[bk.t[k + 1]], c = bk.v[bk.t[k + 2]]; if ((a.x < x && b.x < x && c.x < x) || (a.x > x && b.x > x && c.x > x) || (a.z < z && b.z < z && c.z < z) || (a.z > z && b.z > z && c.z > z)) continue;
                    float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue; float w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                    float h = a.y + (b.y - a.y) * w1 + (c.y - a.y) * w2; ccHere.Add(h); if (float.IsNaN(low) || h < low) low = h;
                }
            }
            float best = low; foreach (float h in ccHere) if (h > best && h < low + 0.6f) best = h; return best;
        }

        /// <summary>Asphalt in the strip before a corner's curb where none lies yet (the lawn stood there): cells of a foot, a hair under what lies beside them.</summary>
        static void CcFill(Vector2[] Q, float r0, float r1, Vector3 o)
        {
            Vector2 f0 = (Q[0] - Q[3]).normalized, f1 = (Q[1] - Q[2]).normalized; int n = Mathf.Max(1, Mathf.CeilToInt((Q[1] - Q[0]).magnitude / 0.3f)); const int M = 5; const float D = 0.3f;
            Vector2 P(float a, float b) => Vector2.Lerp(Q[0], Q[1], a / n) + Vector2.Lerp(f0, f1, a / n) * ((b - 1f) * D); var y = new float[n + 1, M + 1];
            for (int i = 0; i <= n; i++) for (int j = 0; j <= M; j++) y[i, j] = CcRoadY(P(i, j), o);
            Bucket ab = null; float Y(int i, int j) => (float.IsNaN(y[i, j]) ? Mathf.Lerp(r0, r1, i / (float)n) : y[i, j]) - 0.01f;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < M; j++)
                {
                    if (!float.IsNaN(y[i, j]) && !float.IsNaN(y[i + 1, j]) && !float.IsNaN(y[i, j + 1]) && !float.IsNaN(y[i + 1, j + 1]) && !float.IsNaN(CcRoadY(P(i + 0.5f, j + 0.5f), o))) continue;
                    if (ab == null) ab = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; Vector3 V(int a, int b) { var p = P(a, b); return new Vector3(p.x, Y(a, b), p.y) - o; } Vector2 T(int a, int b) => P(a, b) / 12f;
                    ab.Up(V(i, j), V(i + 1, j), V(i + 1, j + 1), V(i, j + 1), T(i, j), T(i + 1, j), T(i + 1, j + 1), T(i, j + 1));
                }
        }

        static void CurbCorners(TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (copnCorner.Count == 0) return; var o = tm.origin; var todo = new List<(Vector2[] Q, float r0, float r1, float g0, float g1, float s0, float s1, bool first, bool last, bool mouth)>(); float s = 0f; var dn = Vector3.down * 0.5f;
            Vector3 At(Vector2 q, float y) => new Vector3(q.x, y, q.y);
            float Road(Vector2 p, Vector2 back) { var u = (p - back).normalized; for (float a = 0.25f; a < 1.6f; a += 0.25f) { float y = CcRoadY(p + u * a, o); if (!float.IsNaN(y)) return y; } return float.NaN; }
            float Back(Vector2 p, Vector2 back, float r) { float want = r + CurbH + 0.02f * (back - p).magnitude, y = RbGroundY(back + (back - p).normalized * 0.15f, want, o); return float.IsNaN(y) ? want : Mathf.Clamp(y, want - 0.06f, want + 0.12f); }
            for (int k = 0; k < copnCorner.Count; k++)
            {
                var Q = copnCorner[k]; bool first = k == 0 || (copnCorner[k - 1][1] - Q[0]).sqrMagnitude > 1e-3f, last = k + 1 == copnCorner.Count || (copnCorner[k + 1][0] - Q[1]).sqrMagnitude > 1e-3f; if (first) s = 0f; float s1 = s + (Q[1] - Q[0]).magnitude, sWas = s; s = s1;
                var m = 0.25f * (Q[0] + Q[1] + Q[2] + Q[3]); if (m.x < min.x || m.y < min.y || m.x >= max.x || m.y >= max.y) continue;
                float r0 = Road(Q[0], Q[3]), r1 = Road(Q[1], Q[2]); if (float.IsNaN(r0) || float.IsNaN(r1)) { Debug.LogWarning($"[City] CURBCORNER: no asphalt before the corner at ({m.x:0.0}, {m.y:0.0}), left out"); continue; }
                bool mouth = false; var before = 0.5f * (Q[0] + Q[1]) + 0.6f * (Q[0] - Q[3]).normalized; for (int j = 0; j < copnFile.Count && !mouth; j++) mouth = copnFileBlack[j] && CoIn(copnFile[j], before);
                todo.Add((Q, r0, r1, Back(Q[0], Q[3], r0), Back(Q[1], Q[2], r1), sWas, s1, first, last, mouth));
            }
            if (todo.Count == 0) return; spTris.Clear(); foreach (var q in spGrid.Values) q.Clear();
            foreach (var u in todo) MsMask(At(u.Q[0], u.r0) + dn, At(u.Q[1], u.r1) + dn, At(u.Q[2], u.r1) + dn, At(u.Q[3], u.r0) + dn);
            foreach (var u in todo)   // and the strip before the curb, where the mouth's asphalt lies: what is left of the street's own curb, gutter or lawn there
            {
                Vector2 f0 = (u.Q[0] - u.Q[3]).normalized, f1 = (u.Q[1] - u.Q[2]).normalized;
                if (u.mouth) MsMask(At(u.Q[0] + f0 * 1.2f, u.r0) + dn, At(u.Q[1] + f1 * 1.2f, u.r1) + dn, At(u.Q[1], u.r1) + dn, At(u.Q[0], u.r0) + dn);
            }
            foreach (var sl in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) SpClearBucket(buckets[(int)sl], "curb corner " + sl); SpClearBucket(kerbBucket, "curb corner kerbs"); SpClearBucket(bankBucket, "curb corner banks"); SpClearBucket(structBucket, "curb corner gutters"); MsClearPlants(o);
            foreach (var u in todo) if (u.mouth) CcFill(u.Q, u.r0, u.r1, o);
            foreach (var u in todo)
            {
                Vector2 w0 = (u.Q[3] - u.Q[0]).normalized, w1 = (u.Q[2] - u.Q[1]).normalized; Vector3 A(float off, float up) => At(u.Q[0] + w0 * off, u.r0 + up); Vector3 B(float off, float up) => At(u.Q[1] + w1 * off, u.r1 + up); float drop = RoadsideRules.EdgeDropM;
                MsKerb(A(0f, -drop), A(CurbFaceOut, CurbFaceH), A(CurbNoseOut, CurbH), B(0f, -drop), B(CurbFaceOut, CurbFaceH), B(CurbNoseOut, CurbH), u.s0 / WalkTexM, u.s1 / WalkTexM, o);
                Vector3 a = A(CurbNoseOut, CurbH), b = B(CurbNoseOut, CurbH), c = At(u.Q[2], u.g1), d = At(u.Q[3], u.g0); RbWalkQuad(a, d, c, b, u.s0, u.s1, o); RbSkirt(d, c, o); if (u.first) RbSkirt(a, d, o); if (u.last) RbSkirt(b, c, o);
            }
            Debug.Log($"[City] CURBCORNER: {todo.Count} pieces of round corners laid");
        }
    }
}

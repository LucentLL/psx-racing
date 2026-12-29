using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A ROAD'S BRIDGE OVER THE RACE ROAD (mtnroads145-1226, Gillespie Gap: the Blue Ridge Parkway crosses NC 226 just past the T
    /// with NC 226A; in the game the crossing was missing). The laid piece (PSXRacingBuilder.WideRoad.cs, the file's "overs")
    /// names the centre line of the deck off the overhead photo, on survey heights, and where the abutments stand beside the
    /// race road; both roads behind it are side roads as any other. The Parkway's way of building it: a low arch of one span,
    /// parapets, wing walls and abutments in the stone of its guard walls. (The arch and the stone: the Parkway's usual
    /// bridge; the photo from above shows the parapets, the width and the length only.)
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>p: x, height of the deck, z along its middle; w: the pavement between the parapets; d0: from where the deck carries it
        /// (before that it lies on the laid piece); a0, a1: the abutments' faces along the middle line, tan: their skew.</summary>
        [Serializable] class WideOver { public string name; public float[] p; public float w, d0, a0, a1, tan; }

        const float OverParapetM = 0.45f, OverCrownM = 0.95f, OverRiseM = 0.9f, OverFootM = 8.5f;

        static void BuildWideOvers(Transform root, Material asphalt, Material paint)
        {
            if (wide.overs == null) return;
            var stone = MakeMat(MeshPrefix + "Wall", theme.wall, affine: 0f);
            for (int o = 0; o < wide.overs.Length; o++)
            {
                var r = wide.overs[o]; int n = r.p.Length / 3; if (n < 3) continue;
                var c = new Vector3[n]; var at = new float[n];
                for (int i = 0; i < n; i++) { c[i] = new Vector3(r.p[3 * i], r.p[3 * i + 1], r.p[3 * i + 2]); if (i > 0) at[i] = at[i - 1] + new Vector2(c[i].x - c[i - 1].x, c[i].z - c[i - 1].z).magnitude; }
                float len = at[n - 1], hw = r.w * 0.5f, mid = (r.a0 + r.a1) * 0.5f, span = (r.a1 - r.a0) * 0.5f;
                Vector3 C(float s) { int i = 0; while (i < n - 2 && at[i + 1] < s) i++; return Vector3.LerpUnclamped(c[i], c[i + 1], (s - at[i]) / Mathf.Max(0.01f, at[i + 1] - at[i])); }
                Vector3 Along(float s) { Vector3 d = C(Mathf.Min(s + 1f, len)) - C(Mathf.Max(s - 1f, 0f)); d.y = 0f; return d.normalized; }
                Vector3 Right(float s) { Vector3 d = Along(s); return new Vector3(d.z, 0f, -d.x); }
                // the abutments stand along the race road, the deck's ends square to its own
                float Skew(float s) => r.tan * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min((s - r.a0) / 6f, (r.a1 - s) / 6f) + 1f));
                Vector3 P(float s, float lat, float up) => C(Mathf.Clamp(s + Skew(s) * lat, 0f, len)) + Right(s) * lat + Vector3.up * up;
                float Soffit(float s) { float x = (s - mid) / span; return OverCrownM + OverRiseM * x * x; }

                var cut = new SortedSet<float>(); for (float s = 0f; s < len; s += 1f) cut.Add(s); cut.Add(len);
                foreach (float s in new[] { r.d0, r.a0, r.a1 }) { cut.RemoveWhere(q => Mathf.Abs(q - s) < 0.3f); cut.Add(s); }
                var row = new List<float>(cut);
                var wall = new SideBuf(); var deck = new SideBuf(); var line = new SideBuf();
                void Quad(SideBuf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 face, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
                {
                    int i = b.Add(p0, u0.x, u0.y); b.Add(p1, u1.x, u1.y); b.Add(p2, u2.x, u2.y); b.Add(p3, u3.x, u3.y);
                    Vector3 g = Vector3.Cross(p1 - p0, p2 - p0) + Vector3.Cross(p2 - p0, p3 - p0);
                    if (Vector3.Dot(g, face) >= 0f) b.t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); else b.t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                }
                const float tile = 2.4f;
                // a face of stone between two rows: u along the bridge, v up it
                void Face(float s0, float s1, float lat0, float lat1, float lo0, float hi0, float lo1, float hi1, Vector3 face)
                {
                    float a = Mathf.Abs(lat1 - lat0) / tile;
                    Quad(wall, P(s0, lat0, lo0), P(s0, lat1, hi0), P(s1, lat1, hi1), P(s1, lat0, lo1), face,
                        new Vector2(s0 / tile, lo0 / tile), new Vector2(s0 / tile, hi0 / tile + a), new Vector2(s1 / tile, hi1 / tile + a), new Vector2(s1 / tile, lo1 / tile));
                }
                float h = StageWallH, lw = hw + OverParapetM;
                for (int k = 0; k + 1 < row.Count; k++)
                {
                    float s0 = row[k], s1 = row[k + 1], m = (s0 + s1) * 0.5f; Vector3 right = Right(m); bool open = m > r.a0 && m < r.a1;
                    if (m > r.d0)
                    {
                        float v0 = s0 / TrackRoadVTile, v1 = s1 / TrackRoadVTile, ua = hw / SidePlainW;
                        Quad(deck, P(s0, -hw, 0f), P(s1, -hw, 0f), P(s1, hw, 0f), P(s0, hw, 0f), Vector3.up, new Vector2(-ua, v0), new Vector2(-ua, v1), new Vector2(ua, v1), new Vector2(ua, v0));
                        foreach (float y in new[] { -0.09f, 0.09f })
                            Quad(line, P(s0, y - 0.05f, 0.012f), P(s1, y - 0.05f, 0.012f), P(s1, y + 0.05f, 0.012f), P(s0, y + 0.05f, 0.012f), Vector3.up,
                                new Vector2(sideYellowU - 0.002f, v0), new Vector2(sideYellowU - 0.002f, v1), new Vector2(sideYellowU + 0.002f, v1), new Vector2(sideYellowU + 0.002f, v0));
                    }
                    foreach (float sg in new[] { -1f, 1f })
                    {
                        Face(s0, s1, sg * hw, sg * hw, -0.3f, h, -0.3f, h, -sg * right);
                        Face(s0, s1, sg * hw, sg * lw, h, h, h, h, Vector3.up);
                        Face(s0, s1, sg * lw, sg * lw, open ? -Soffit(s0) : -OverFootM, h, open ? -Soffit(s1) : -OverFootM, h, sg * right);
                    }
                    if (open) Face(s0, s1, -lw, lw, -Soffit(s0), -Soffit(s0), -Soffit(s1), -Soffit(s1), Vector3.down);
                }
                foreach (var (s, turn) in new[] { (r.a0, 1f), (r.a1, -1f) })
                {
                    float top = -Soffit(s), a = lw / tile;
                    Quad(wall, P(s, -lw, -OverFootM), P(s, -lw, top), P(s, lw, top), P(s, lw, -OverFootM), Along(s) * turn, new Vector2(-a, -OverFootM / tile), new Vector2(-a, top / tile), new Vector2(a, top / tile), new Vector2(a, -OverFootM / tile));
                }
                foreach (var (s, turn) in new[] { (0f, -1f), (len, 1f) })
                    foreach (float sg in new[] { -1f, 1f })
                        Quad(wall, P(s, sg * hw, -OverFootM), P(s, sg * hw, h), P(s, sg * lw, h), P(s, sg * lw, -OverFootM), Along(s) * turn, new Vector2(0f, -OverFootM / tile), new Vector2(0f, h / tile), new Vector2(OverParapetM / tile, h / tile), new Vector2(OverParapetM / tile, -OverFootM / tile));
                var go = SideGO(root, "SideRoadBridge_Over" + o, SolidLayer, (deck, asphalt), (line, paint), (wall, stone));
                var solid = new SideBuf(); Join(solid, deck); Join(solid, wall);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = SideMesh("SideRoadBridge_Over" + o + "Coll", solid); mc.sharedMaterial = GetOrCreatePhysMat("WallPhys", 0.05f, 0.05f);
                float clear = float.MaxValue; Vector3 low = Vector3.zero;
                foreach (float lat in new[] { -lw, 0f, lw }) for (float s = r.a0 + 1f; s < r.a1; s += 0.5f) { Vector3 q = P(s, lat, -Soffit(s)); if (!WideAt(q.x, q.z, out float sd, out float ry, out _) || sd > 0f) continue; if (q.y - ry < clear) { clear = q.y - ry; low = q; } }
                Log($"{(clear < 4.3f ? "FAIL" : "ok  ")} bridge over the race road ({r.name}): {len:0} m, opening {r.a1 - r.a0:0.0} m, least headroom over the pavement {clear:0.0} m at {low.x:0}, {low.z:0}.");
            }
        }
    }
}

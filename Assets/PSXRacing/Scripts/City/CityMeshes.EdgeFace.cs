using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  NO SIDEWALK ENDS AS A SHEET (the owner, 12-31, West 6th Street: "many poorly layered areas around the city that expose layers underneath, and
    //  can view pixel thin layers from the side").
    //  THE CAUSE. The pass that closes the open edges of the ground (CityMeshes.Skirts.cs) takes the grass, the pavement, the median beds and the roads.
    //  The sidewalks came later as a sheet of their own (Slot.Sidewalk) and were never on its list: where one stops over lower ground, at a bridge's
    //  wall, at a driveway, at a street's end, its edge stands in the air and one looks under it.
    //  THE RULE. After everything else is laid, every open side of a walk, a pad, a bed or the lawn that is on top there, beside which the next surface
    //  lies 4 in or more lower, and which has no upright face yet, gets one down to 2 in under that surface: concrete for walks and pads, earth
    //  for the lawn (only where a road lies within 10 ft on the open side). Drawn only (the curbs' and the banks' meshes), as the closing faces of a small step always were: nothing changes for a car.
    //  PSX_CITY_EDGEFACE=1 (anything else: OFF, nothing here runs).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool EdgeFaceOn = System.Environment.GetEnvironmentVariable("PSX_CITY_EDGEFACE") == "1";
        public static int EdgeFaces; public static float EdgeFaceM;
        const float EfLeastM = 0.10f, EfMostM = 2.5f, EfTuckM = 0.05f, EfPieceM = 0.5f;

        /// <summary>Called by SeamLap with its open sides (sealEdge) and its look-up of the highest surface at a point.</summary>
        static void EfClose(Vector3 org, int lawnAt, System.Func<float, float, float, float> top)
        {
            // the upright faces there are, by place
            var U = new List<(Vector3 a, Vector3 b, Vector3 c)>(16384); var bin = new List<int>[SlGrid * SlGrid]; int Bin(float x) => Mathf.Clamp(Mathf.FloorToInt(x / SlBin) + SlPad, 0, SlGrid - 1);
            void Ups(Bucket bk)
            {
                if (bk == null) return;
                for (int pass = 0; pass < 2; pass++)
                {
                    var t = pass == 0 ? bk.t : bk.tn; if (t == null) continue;
                    for (int k = 0; k + 2 < t.Count; k += 3)
                    {
                        Vector3 a = bk.v[t[k]], b = bk.v[t[k + 1]], c = bk.v[t[k + 2]]; var n = Vector3.Cross(b - a, c - a); float m = n.magnitude; if (m < 1e-6f || Mathf.Abs(n.y) > 0.5f * m) continue; int id = U.Count; U.Add((a, b, c));
                        int x0 = Bin(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 0.12f), x1 = Bin(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 0.12f), z0 = Bin(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - 0.12f), z1 = Bin(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + 0.12f);
                        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { var l = bin[z * SlGrid + x]; if (l == null) bin[z * SlGrid + x] = l = new List<int>(8); l.Add(id); }
                    }
                }
            }
            for (int s = 0; s < buckets.Length; s++) Ups(buckets[s]); Ups(kerbBucket); Ups(structBucket); Ups(bankBucket); Ups(barrierBucket);
            // (a face that runs away from the edge, a curb's own back at the curb's end, closes nothing; nor does a wall that ends an inch or more under the sheet)
            bool Closed(Vector3 p, float ex, float ez) { var l = bin[Bin(p.z) * SlGrid + Bin(p.x)]; if (l == null) return false; foreach (int id in l) { var (a, b, c) = U[id]; if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < p.y + 0.025f || EfDist2(p, a, b, c) >= 0.0144f) continue; var n = Vector3.Cross(b - a, c - a); if (Mathf.Abs(n.x * ex + n.z * ez) > 0.5f * n.magnitude) return true; } return false; }

            int here = 0; float hereM = 0f, tall = 0f;
            // kind: 0 a walk, a pad or a bed; 1 the lawn; 2 a road's own edge; 3 a curb's end or a wall's foot in the structures' mesh (low ones only: a deck's side is no open edge)
            void Side(Vector3 A, Vector3 C, Vector3 O, int kind)
            {
                float dx = C.x - A.x, dz = C.z - A.z, L = Mathf.Sqrt(dx * dx + dz * dz); if (L < 0.08f) return;
                var fn = Vector3.Cross(C - A, O - A); if (Mathf.Abs(fn.y) < 0.7f * fn.magnitude) return; float nx = dz / L, nz = -dx / L; if ((O.x - A.x) * nx + (O.z - A.z) * nz > 0f) { nx = -nx; nz = -nz; }   // away from its own triangle
                float most = kind < 2 ? EfMostM : kind == 2 ? 1f : 0.6f; int m = Mathf.Max(1, Mathf.CeilToInt(L / EfPieceM));
                for (int i = 0; i < m; i++)
                {
                    float f = (i + 0.5f) / m; var M = Vector3.Lerp(A, C, f); const float far = -1000f;   // (far: the look-up leaves no curb out)
                    float low = Mathf.Max(top(M.x + nx * 0.15f, M.z + nz * 0.15f, far), top(M.x + nx * 0.28f, M.z + nz * 0.28f, far)), drop = M.y - low; if (drop < EfLeastM || drop > most) continue;   // (over 8 ft: a deck's side, or nothing known there)
                    float ins = top(M.x - nx * 0.12f, M.z - nz * 0.12f, far); if (kind == 3 ? ins > M.y + 0.06f : Mathf.Abs(ins - M.y) > 0.06f) continue;   // something lies on it: not seen (the look-up does not know the structures)
                    if (kind == 1 && !EfRoadBeside(M, nx, nz)) continue;   // (the lawn's own steps in yards and lots stay as they are)
                    if (Closed(new Vector3(M.x, M.y - 0.05f, M.z), nx, nz)) continue;
                    Vector3 P = Vector3.Lerp(A, C, (float)i / m), Q = Vector3.Lerp(A, C, (i + 1f) / m); float yP = Mathf.Min(P.y - 0.05f, low - EfTuckM), yQ = Mathf.Min(Q.y - 0.05f, low - EfTuckM), k = kind == 1 ? 1f / BankTexM : 1f, u0 = (P.x + P.z) * 0.5f, u1 = u0 + L / m;
                    (kind == 1 ? bankBucket : kerbBucket).Face(new Vector3(P.x, yP, P.z), P, Q, new Vector3(Q.x, yQ, Q.z), new Vector3(nx, 0f, nz), new Vector2(u0, 0f) * k, new Vector2(u0, P.y - yP) * k, new Vector2(u1, Q.y - yQ) * k, new Vector2(u1, 0f) * k);
                    EdgeFaces++; EdgeFaceM += L / m; here++; hereM += L / m; tall = Mathf.Max(tall, drop);
                }
            }
            foreach (var kv in sealEdge) { var S = kv.Value; if (S.bk < 0) continue; var bk = sealBk[S.bk]; Side(bk.v[bk.t[S.tri + S.k]], bk.v[bk.t[S.tri + (S.k + 1) % 3]], bk.v[bk.t[S.tri + (S.k + 2) % 3]], S.bk == lawnAt ? 1 : EfWalk(bk) ? 0 : 2); }
            if (structBucket != null)
            {
                var open = new Dictionary<((int, int, int), (int, int, int)), (int, int)>(8192); (int, int, int) At(Vector3 p) => (Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.y * 100f), Mathf.RoundToInt(p.z * 100f));
                for (int pass = 0; pass < 2; pass++)
                {
                    var t = pass == 0 ? structBucket.t : structBucket.tn; if (t == null) continue;
                    for (int q = 0; q + 2 < t.Count; q += 3) for (int k = 0; k < 3; k++) { var a = At(structBucket.v[t[q + k]]); var c = At(structBucket.v[t[q + (k + 1) % 3]]); if (a.Equals(c)) continue; var key = a.CompareTo(c) < 0 ? (a, c) : (c, a); open[key] = open.ContainsKey(key) ? (-1, 0) : (q * 2 + pass, k); }
                }
                foreach (var kv in open) { if (kv.Value.Item1 < 0) continue; var t = (kv.Value.Item1 & 1) == 0 ? structBucket.t : structBucket.tn; int q = kv.Value.Item1 >> 1, k = kv.Value.Item2; Side(structBucket.v[t[q + k]], structBucket.v[t[q + (k + 1) % 3]], structBucket.v[t[q + (k + 2) % 3]], 3); }
            }
            if (here > 0) Debug.Log($"[EdgeFace] tile {Mathf.FloorToInt((org.x + 1f) / TileSize)}_{Mathf.FloorToInt((org.z + 1f) / TileSize)}: {here} faces, {hereM / 0.3048f:0} ft, up to {tall / 0.0254f:0} in tall");
        }
        /// <summary>Is there a road within 10 ft on the open side?</summary>
        static bool EfRoadBeside(Vector3 M, float nx, float nz) { for (float d = 0.3f; d < 3.1f; d += 0.675f) if (roadGrid.Between(M.x + nx * d, M.z + nz * d, M.y - EfMostM, M.y + 0.5f, true) > float.NegativeInfinity) return true; return false; }
        static bool EfWalk(Bucket bk) => ReferenceEquals(bk, buckets[(int)Slot.Sidewalk]) || ReferenceEquals(bk, buckets[(int)Slot.Pavement]) || ReferenceEquals(bk, buckets[(int)Slot.MedianBed]) || ReferenceEquals(bk, buckets[(int)Slot.WalkPaver]);

        /// <summary>The squared distance of a point from a triangle.</summary>
        static float EfDist2(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a); float nn = n.sqrMagnitude;
            if (nn > 1e-12f)
            {
                float w0 = Vector3.Dot(Vector3.Cross(b - a, p - a), n), w1 = Vector3.Dot(Vector3.Cross(c - b, p - b), n), w2 = Vector3.Dot(Vector3.Cross(a - c, p - c), n);
                if (w0 >= 0f && w1 >= 0f && w2 >= 0f) { float d = Vector3.Dot(p - a, n); return d * d / nn; }
            }
            float E(Vector3 u, Vector3 v) { var e = v - u; float t = Mathf.Clamp01(Vector3.Dot(p - u, e) / Mathf.Max(e.sqrMagnitude, 1e-12f)); return (u + e * t - p).sqrMagnitude; }
            return Mathf.Min(E(a, b), Mathf.Min(E(b, c), E(c, a)));
        }
    }
}

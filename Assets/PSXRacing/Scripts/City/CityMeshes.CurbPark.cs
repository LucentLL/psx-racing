using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CURB PARKING (LANES, 2026-12-28, PSX_CITY_CURBPARK=1; off: nothing here is reached). Where the overhead photo shows a marked parking
    //  lane, the traffic drove in it (Tryon at 4th, at 9th, south of Martin Luther King Jr. Boulevard). Resources/charlotte_curbpark.bytes
    //  ("CPRK" v1, tools/city/roadpaint/curbpark.py) holds the strips between their inner edge and the curb, and the cars that stand there:
    //    a strip is shut to the traffic (CityTraffic.LaneWidth: a lane that reaches 0.7 m from its middle into it has no width there, so cars leave it in time
    //    and never turn into it), and its inner edge ends the road for the rivals (CityMeshes.RaceLines.cs), whose line takes no lane in it;
    //    the cars are the parked cars of the lots (CityPropKit.ParkCar), one box each to hit, standing on the drawn road.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool CurbParkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CURBPARK") != "0";
        public static int CpCars, CpNoRoad;
        sealed class CpStrip { public Vector2[] p; public int inner; public float x0, x1, z0, z1; }
        static List<CpStrip> cpStrips; static readonly List<(Vector2 at, float yaw, byte pick)> cpCars = new List<(Vector2, float, byte)>();

        static bool CpLoad()
        {
            if (cpStrips != null) return cpStrips.Count > 0; cpStrips = new List<CpStrip>(); cpCars.Clear();
            var ta = Resources.Load<TextAsset>("charlotte_curbpark"); if (ta == null) return false;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x4B525043u || r.ReadInt32() != 1) throw new System.Exception("not a CPRK v1 file");
                    Vector2 V() => new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var s = new CpStrip { inner = r.ReadInt32(), p = new Vector2[r.ReadInt32()] }; s.x0 = s.z0 = float.MaxValue; s.x1 = s.z1 = float.MinValue;
                        for (int k = 0; k < s.p.Length; k++) { var q = s.p[k] = V(); s.x0 = Mathf.Min(s.x0, q.x); s.x1 = Mathf.Max(s.x1, q.x); s.z0 = Mathf.Min(s.z0, q.y); s.z1 = Mathf.Max(s.z1, q.y); }
                        cpStrips.Add(s);
                    }
                    for (int n = r.ReadInt32(); n > 0; n--) cpCars.Add((V(), r.ReadSingle(), r.ReadByte()));
                }
            }
            catch (System.Exception ex) { Debug.LogError("[City] charlotte_curbpark.bytes: " + ex.Message); cpStrips.Clear(); cpCars.Clear(); }
            Debug.Log($"[City] curb parking: {cpStrips.Count} strips, {cpCars.Count} cars");
            return cpStrips.Count > 0;
        }

        /// <summary>A place inside a parking strip.</summary>
        public static bool CurbParkAt(Vector2 p)
        {
            if (!CurbParkOn || !CpLoad()) return false;
            foreach (var s in cpStrips)
            {
                if (p.x < s.x0 || p.x > s.x1 || p.y < s.z0 || p.y > s.z1) continue; bool In = false; var q = s.p;
                for (int i = 0, j = q.Length - 1; i < q.Length; j = i++) if (q[i].y > p.y != q[j].y > p.y && p.x < (q[j].x - q[i].x) * (p.y - q[i].y) / (q[j].y - q[i].y) + q[i].x) In = !In;
                if (In) return true;
            }
            return false;
        }

        /// <summary>A parking strip that touches a box (the traffic asks once per road).</summary>
        public static bool CurbParkNear(float x0, float x1, float z0, float z1)
        {
            if (!CurbParkOn || !CpLoad()) return false; foreach (var s in cpStrips) if (s.x1 > x0 && s.x0 < x1 && s.z1 > z0 && s.z0 < z1) return true; return false;
        }

        /// <summary>The strips' edges on the road's side and at their ends, as pairs of points: where the road ends for a rival.</summary>
        static void CurbParkEdges(List<(Vector2 a, Vector2 b)> into)
        {
            into.Clear(); if (!CurbParkOn || !CpLoad()) return;
            foreach (var s in cpStrips) { for (int k = 0; k + 1 < s.inner; k++) into.Add((s.p[k], s.p[k + 1])); into.Add((s.p[s.inner - 1], s.p[s.inner])); into.Add((s.p[s.p.Length - 1], s.p[0])); }
        }

        /// <summary>The tile's parked cars, on the finished road.</summary>
        static void CurbParkTile(TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!CurbParkOn || !CpLoad()) return; var o = new Vector2(tm.origin.x, tm.origin.z);
            var P = new List<Vector2>(); var Y = new List<float>(); var mine = new List<int>();
            for (int i = 0; i < cpCars.Count; i++)
            {
                var c = cpCars[i].at; if (c.x < min.x || c.x >= max.x || c.y < min.y || c.y >= max.y) continue; mine.Add(i);
                float a = cpCars[i].yaw * Mathf.Deg2Rad; Vector2 f = new Vector2(Mathf.Sin(a), Mathf.Cos(a)), r = new Vector2(f.y, -f.x);
                P.Add(c + f * 1.35f - o); P.Add(c - f * 1.35f - o); P.Add(c + r * 0.78f - o); P.Add(c - r * 0.78f - o); for (int k = 0; k < 4; k++) Y.Add(float.MinValue);
            }
            if (mine.Count == 0) return;
            foreach (var sl in RoadAndStructureSlots)
            {
                if (sl == Slot.DeckFloor) continue; var bk = buckets[(int)sl];
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    Vector3 A = bk.v[bk.t[t]], B = bk.v[bk.t[t + 1]], C = bk.v[bk.t[t + 2]]; float d = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(d) < 1e-6f) continue;
                    float x0 = Mathf.Min(A.x, Mathf.Min(B.x, C.x)), x1 = Mathf.Max(A.x, Mathf.Max(B.x, C.x)), z0 = Mathf.Min(A.z, Mathf.Min(B.z, C.z)), z1 = Mathf.Max(A.z, Mathf.Max(B.z, C.z));
                    for (int k = 0; k < P.Count; k++)
                    {
                        var p = P[k]; if (p.x < x0 || p.x > x1 || p.y < z0 || p.y > z1) continue;
                        float u = ((p.x - A.x) * (C.z - A.z) - (C.x - A.x) * (p.y - A.z)) / d, v = ((B.x - A.x) * (p.y - A.z) - (p.x - A.x) * (B.z - A.z)) / d;
                        if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue; Y[k] = Mathf.Max(Y[k], A.y + u * (B.y - A.y) + v * (C.y - A.y));
                    }
                }
            }
            for (int m = 0; m < mine.Count; m++)
            {
                var c = cpCars[mine[m]]; float F = Y[4 * m], B = Y[4 * m + 1], R = Y[4 * m + 2], Lf = Y[4 * m + 3];
                if (F < -1e8f || B < -1e8f || R < -1e8f || Lf < -1e8f) { CpNoRoad++; Debug.LogWarning($"[City] curb parking: no road under the car at {c.at.x:0.0},{c.at.y:0.0}"); continue; }
                float pitch = -Mathf.Atan((F - B) / 2.7f) * Mathf.Rad2Deg, roll = Mathf.Atan((R - Lf) / 1.56f) * Mathf.Rad2Deg;
                CityPropKit.ParkCar(tm.props, c.pick, L(c.at, 0.25f * (F + B + R + Lf), tm), c.yaw + ((c.pick * 7 & 15) / 15f - 0.5f) * 2f, pitch, roll); CpCars++;
            }
        }
    }
}

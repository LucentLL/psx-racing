using System;
using System.Globalization;
using System.IO;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>WHAT A WHEEL STANDS ON in the finished tiles of one or more folders: PSX_TR_DIRS (folders, | between), PSX_TR_SPOTS (a file: name x z half),
        /// PSX_TR_STEP (metres). One file a spot and folder in PSX_HC_OUT: n, x0, z0, step, then n x n heights of the highest surface facing up (ground, roads,
        /// kerbs, barriers, banks), its mesh and its part.</summary>
        public static void TileRaster()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_HC_OUT") ?? ".", tag = FcEnv("PSX_HC_TAG") ?? "x"; float T = CityMeshes.TileSize, step = float.Parse(FcEnv("PSX_TR_STEP") ?? "0.25", inv);
            try
            {
                Directory.CreateDirectory(dir); string[] nm = { "ground", "roads", "kerbs", "barriers", "banks" }; var dirs = FcEnv("PSX_TR_DIRS").Split('|');
                foreach (var ln in File.ReadAllLines(FcEnv("PSX_TR_SPOTS")))
                {
                    var w = ln.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (w.Length < 4) continue; float cx = float.Parse(w[1], inv), cz = float.Parse(w[2], inv), half = float.Parse(w[3], inv); int n = Mathf.CeilToInt(2f * half / step); float x0 = cx - half, z0 = cz - half;
                    for (int di = 0; di < dirs.Length; di++)
                    {
                        var top = new float[n * n]; var mk = new byte[n * n]; var sk = new byte[n * n]; for (int i = 0; i < top.Length; i++) { top[i] = float.NaN; mk[i] = 255; }
                        for (int tx = Mathf.FloorToInt((x0 - 48f) / T); tx <= Mathf.FloorToInt((x0 + 2f * half + 48f) / T); tx++) for (int tz = Mathf.FloorToInt((z0 - 48f) / T); tz <= Mathf.FloorToInt((z0 + 2f * half + 48f) / T); tz++)
                        {
                            if (!File.Exists(CityTileCache.PathOf(dirs[di], tx, tz))) continue; var a = CityTileCache.Apply(CityTileCache.Read(dirs[di], tx, tz, false)); var o = a.origin;
                            for (int k = 0; k < nm.Length; k++)
                            {
                                var f = typeof(CityMeshes.TileMeshes).GetField(nm[k]); var m = f == null ? null : f.GetValue(a) as Mesh; if (m == null) continue; var v = m.vertices;
                                for (int s = 0; s < m.subMeshCount; s++)
                                {
                                    var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3)
                                    {
                                        Vector3 p = v[ix[i]] + o, q = v[ix[i + 1]] + o, r = v[ix[i + 2]] + o; float det = (q.x - p.x) * (r.z - p.z) - (r.x - p.x) * (q.z - p.z); if (Vector3.Cross(q - p, r - p).normalized.y < 0.2f || Mathf.Abs(det) < 1e-9f) continue;
                                        int i0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(p.x, Mathf.Min(q.x, r.x)) - x0) / step - 0.5f)), i1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(p.x, Mathf.Max(q.x, r.x)) - x0) / step - 0.5f));
                                        int j0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(p.z, Mathf.Min(q.z, r.z)) - z0) / step - 0.5f)), j1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(p.z, Mathf.Max(q.z, r.z)) - z0) / step - 0.5f));
                                        for (int j = j0; j <= j1; j++) for (int c = i0; c <= i1; c++)
                                        {
                                            float x = x0 + (c + 0.5f) * step, z = z0 + (j + 0.5f) * step, u = ((x - p.x) * (r.z - p.z) - (r.x - p.x) * (z - p.z)) / det, t = ((q.x - p.x) * (z - p.z) - (x - p.x) * (q.z - p.z)) / det; if (u < -1e-5f || t < -1e-5f || u + t > 1.00001f) continue;
                                            float y = p.y + u * (q.y - p.y) + t * (r.y - p.y); int at = j * n + c; if (!float.IsNaN(top[at]) && y <= top[at]) continue; top[at] = y; mk[at] = (byte)k; sk[at] = (byte)s;
                                        }
                                    }
                                }
                            }
                        }
                        using (var bw = new BinaryWriter(File.Create(Path.Combine(dir, "ras_" + w[0] + "_" + tag + di + ".bin")))) { bw.Write(n); bw.Write(x0); bw.Write(z0); bw.Write(step); foreach (var y in top) bw.Write(y); bw.Write(mk); bw.Write(sk); }
                        Console.WriteLine($"[TR] {w[0]} {dirs[di]}: {n} x {n}");
                    }
                }
            }
            catch (Exception ex) { Debug.LogError("[TR] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LANES (2026-12-22): THE CENSUS'S OWN PICTURE FROM ABOVE. With PSX_FC_PLAN=&lt;folder&gt; every place of the fault census is also
    /// written as the raster the counts are made from, one byte a cell of 0.10 m: 0 ground, 1 pavement, 2 white, 3 yellow, 4 a
    /// kerb, walk or median top standing over the pavement, 5 the same seen beside it, 255 outside the circle. Old and new side
    /// by side at 350 places in three minutes, without a player or an editor; tools/city/plan_pictures.py turns them into sheets.
    /// File: "FCP1", int cells, float cell, double x, double z of the middle, then the rows from south to north.
    /// </summary>
    public static partial class CityRefSpots
    {
        static void FcPlanPicture(FcPlace pl, int N, float half, float c)
        {
            string dir = FcEnv("PSX_FC_PLAN"); if (dir == null) return;
            Directory.CreateDirectory(dir);
            int k = Mathf.Max(1, Mathf.RoundToInt(0.10f / c)), M = N / k; var b = new byte[M * M]; float R2 = pl.r * pl.r;
            for (int j = 0; j < M; j++) for (int i = 0; i < M; i++)
            {
                int ci = i * k + k / 2, cj = j * k + k / 2, idx = cj * N + ci; float x = -half + (ci + 0.5f) * c, z = -half + (cj + 0.5f) * c;
                if (x * x + z * z > R2) { b[j * M + i] = 255; continue; }
                float up = fcRaised[idx]; bool over = !float.IsNaN(up);
                if (fcLay[idx] == 0) { b[j * M + i] = (byte)(over ? 5 : 0); continue; }
                if (over && up - fcTop[idx] >= 0.04f && up - fcTop[idx] <= 0.6f) { b[j * M + i] = 4; continue; }
                byte p = fcPaint[idx];
                for (int v = 0; v < k && p == 0; v++) for (int u = 0; u < k; u++) { int q = (j * k + v) * N + i * k + u; if (fcLay[q] != 0 && fcPaint[q] != 0) { p = fcPaint[q]; break; } }   // a 10 cm line may miss the middle cell
                b[j * M + i] = (byte)(p == 0 ? 1 : p == 1 ? 2 : 3);
            }
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, pl.id + "_" + (FcEnv("PSX_FC_TAG") ?? "X") + ".fcp"))))
            {
                w.Write(Encoding.ASCII.GetBytes("FCP1")); w.Write(M); w.Write(c * k); w.Write((double)pl.p.x); w.Write((double)pl.p.y); w.Write(b);
            }
        }
    }
}

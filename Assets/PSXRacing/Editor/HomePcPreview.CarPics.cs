using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENUS-1214 PART B: the car pictures of the dealer's site, measured
    /// both ways before choosing one - rendered at run time into a cache
    /// (CarPics: CarViewer.Snapshot, 320 x 200) against thumbnails baked at
    /// build time (the same picture as a PNG a build would carry).
    ///   HomePcPreview.MeasureCarPics -> PSXRacing_carpics_measure.txt
    /// Every catalog car: the time of its picture (the first of a shell loads
    /// the shell; the rest only fit and draw it), the PNG's bytes, and the time
    /// to decode that PNG back (what a baked file read at run time costs).
    /// Editor figures: the built game was not measured.
    /// </summary>
    public static partial class HomePcPreview
    {
        static double Median(List<double> v)
        {
            if (v.Count == 0) return 0.0;
            var s = new List<double>(v);
            s.Sort();
            return s[s.Count / 2];
        }

        static double Mean(List<double> v)
        {
            if (v.Count == 0) return 0.0;
            double t = 0.0;
            foreach (double d in v) t += d;
            return t / v.Count;
        }

        static double Max(List<double> v)
        {
            double m = 0.0;
            foreach (double d in v) if (d > m) m = d;
            return m;
        }

        /// <summary>The dealer's two pages and the paper's cards in the computer's DARK theme, at his size:
        /// HomePcPreview.CaptureDealerDark -> Screenshots/dealerdark (the frame check's rows in the log).</summary>
        public static void CaptureDealerDark()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "dealerdark");
            Directory.CreateDirectory(outDir);
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight, picsWas = DealerPics.On;
            var owner = new[] { FrameSizes[FrameSizes.Length - 1] };
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = true;
                DealerPics.On = true;
                var s = Computer2Career(false);
                for (int seed = 1214; seed < 1260; seed++)
                {
                    s.dealerLot.Clear();
                    Random.InitState(seed);
                    CarMarket.RefreshLot(s);
                    int lotNew = 0;
                    foreach (var dl in s.dealerLot) if (dl.isNew) lotNew++;
                    if (lotNew >= 1 && lotNew <= 3 && s.dealerLot.Count == CarMarket.LotSlots) break;
                }
                LifeSimManager.Save();
                frameRows.Clear();
                foreach (var page in new[] { ("dark_dealer_lineup", "dealer", -1), ("dark_dealer_car", "dealer", 0), ("dark_paper_cards", "herald", -1) })
                    LifeHomePreview.Shoot(outDir, page.Item1, "computer", sizes: owner,
                        fields: F(("pcView", "site"), ("pcPlace", page.Item2), ("pcCarShow", page.Item3)),
                        probe: (sc, w) => { NoScroll(sc, w); Contrast(sc, w); });
                Debug.Log("[DealerDark] DONE: off screen " + noScrollFails.Count + ", contrast " + contrastFails.Count);
                foreach (var l in contrastFails) Debug.Log("[DealerDark] CONTRAST " + l);
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                DealerPics.On = picsWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
        }

        public static void MeasureCarPics()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var viewer = new GameObject("PicViewer").AddComponent<CarViewer>();
            CarPics.Clear();
            var firstOfShell = new List<double>();
            var again = new List<double>();
            var decode = new List<double>();
            var shells = new HashSet<string>();
            long pngBytes = 0, jpgBytes = 0;
            int n = 0, none = 0;
            int w = 0, h = 0;
            var sw = new System.Diagnostics.Stopwatch();
            foreach (var spec in CarCatalog.All)
            {
                if (spec == null) continue;
                string key = CarModelLibrary.KeyFor(spec);
                bool first = shells.Add(key ?? "");
                sw.Restart();
                var def = CarModelLibrary.LoadFor(spec);
                RenderTexture rt = def != null ? viewer.Snapshot(spec) : null;
                sw.Stop();
                if (rt == null) { none++; continue; }
                (first ? firstOfShell : again).Add(sw.Elapsed.TotalMilliseconds);
                n++;
                w = rt.width; h = rt.height;
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                byte[] png = tex.EncodeToPNG();
                pngBytes += png.Length;
                jpgBytes += tex.EncodeToJPG(80).Length;
                var back = new Texture2D(2, 2, TextureFormat.RGB24, false);
                sw.Restart();
                back.LoadImage(png);
                sw.Stop();
                decode.Add(sw.Elapsed.TotalMilliseconds);
                Object.DestroyImmediate(back);
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            long each = (long)w * h * 4;
            var sb = new StringBuilder();
            sb.AppendLine("CAR PICTURES, measured in the editor (round MENUS-1214 part B)");
            sb.AppendLine("catalog cars with a picture: " + n + " (no model: " + none + "); shells behind them: " + shells.Count + "; picture " + w + " x " + h);
            sb.AppendLine("RUN TIME (CarViewer.Snapshot):");
            sb.AppendLine("  the first picture of a shell (loads the shell): n " + firstOfShell.Count + ", mean " + Mean(firstOfShell).ToString("0.0") +
                          " ms, median " + Median(firstOfShell).ToString("0.0") + " ms, max " + Max(firstOfShell).ToString("0.0") + " ms");
            sb.AppendLine("  a picture on a shell already loaded: n " + again.Count + ", mean " + Mean(again).ToString("0.0") +
                          " ms, median " + Median(again).ToString("0.0") + " ms, max " + Max(again).ToString("0.0") + " ms");
            sb.AppendLine("  memory: " + each + " bytes a picture kept; the cache holds " + CarPics.Cap + " = " + (each * CarPics.Cap / 1048576.0).ToString("0.0") +
                          " MB at most; all " + n + " kept would be " + (each * n / 1048576.0).ToString("0.0") + " MB");
            sb.AppendLine("  build size: 0 bytes");
            sb.AppendLine("BAKED (the same picture as a file in the build):");
            sb.AppendLine("  PNG: " + pngBytes + " bytes for " + n + " = " + (pngBytes / 1048576.0).ToString("0.00") + " MB (mean " + (n > 0 ? pngBytes / n : 0) +
                          "); JPG q80: " + (jpgBytes / 1048576.0).ToString("0.00") + " MB");
            sb.AppendLine("  as build textures: RGB24 " + ((long)w * h * 3 * n / 1048576.0).ToString("0.0") + " MB, DXT1 " + ((long)w * h / 2 * n / 1048576.0).ToString("0.0") + " MB");
            sb.AppendLine("  reading one back (PNG decode, Texture2D.LoadImage): mean " + Mean(decode).ToString("0.00") + " ms, max " + Max(decode).ToString("0.00") + " ms");
            sb.AppendLine("  memory: the same " + each + " bytes a picture shown (" + ((long)w * h * 3) + " as RGB24)");
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_carpics_measure.txt");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[CarPics] " + sb.ToString().Replace("\n", "\n[CarPics] "));
            Object.DestroyImmediate(viewer.gameObject);
        }
    }
}

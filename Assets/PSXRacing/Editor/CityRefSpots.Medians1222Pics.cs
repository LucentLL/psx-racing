using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-1222) Pictures of places in the PC tier (the recipe of CityRefSpots.LineFix56Pics), one switch state a launch: the
    /// switches are the environment's (PSX_CITY_MEDIANSOLID, PSX_CITY_KERBRETURN, PSX_CITY_RXRCLEAR ...).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunMedianPics  (no -nographics)
    ///     PSX_MP_LIST: a file, a place a line: "name edge s dir" (the driver's seat, 1.15 m over the lane's middle, dir 1 = along the edge)
    ///                  or "name x z height lookx lookz" (an eye anywhere, metres over the ground)
    ///     PSX_MP_DIR, PSX_MP_TAG: name_TAG.png and name_TAG_top.png (40 m plan); PSX_FC_SIZE=1920x1080</summary>
    public static partial class CityRefSpots
    {
        /// <summary>The height of the street nearest to a place.</summary>
        static float MpRoadY(CityMap map, float x, float z)
        {
            var p = new Vector2(x, z); float best = float.MaxValue, y = 0f; var segs = new System.Collections.Generic.HashSet<int>(); map.EdgeSegsInRect(p - Vector2.one * 80f, p + Vector2.one * 80f, segs);
            foreach (int pk in segs)
            {
                var e = map.edges[pk >> 12]; int i = pk & 0xFFF; if (i + 1 >= e.pts.Length || e.tunnel || e.bridge) continue; Vector2 a = e.pts[i], ab = e.pts[i + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2), d = (a + ab * u - p).sqrMagnitude; if (d < best) { best = d; y = e.YAt(e.s[i] + (e.s[i + 1] - e.s[i]) * u); }
            }
            return y;
        }

        public static void RunMedianPics()
        {
            var inv = CultureInfo.InvariantCulture; var log = new StringBuilder(); string dir = FcEnv("PSX_MP_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MP_TAG") ?? "x"; Directory.CreateDirectory(dir); int code = 0;
            int W = 1920, H = 1080; { var sz = (FcEnv("PSX_FC_SIZE") ?? "1920x1080").Split('x'); W = int.Parse(sz[0], inv); H = int.Parse(sz[1], inv); }
            foreach (var kv in new[] { ("PSX_PROFILE", "PC"), ("PSX_HD", "1"), ("PSX_CAR_HD", "1"), ("PSX_TEX", "enhanced"), ("PSX_PC_CONTENT", "1") }) Environment.SetEnvironmentVariable(kv.Item1, kv.Item2);
            var go = new GameObject("~cityMedianPics");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures(); TexturePrefs.Enhanced = true;
                string herr = TextureHDTool.Import(out int hsets); TextureHD.ResetMap();
                log.AppendLine($"HD import: {herr ?? hsets + " sets"}; {PlatformProfile.Describe()}; median solid {CityMeshes.MedianSolidOn}, kerb returns {CityMeshes.KerbReturnOn}, gates {CityRail.GateClearOn}");
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var blit = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/Blit.mat");
                log.AppendLine("occlusion: " + CarDotsShots.PlayerAO.Set(true) + "; display material " + (blit != null ? "found" : "MISSING: no FXAA, no grade")); Noon();
                foreach (var ln in File.ReadAllLines(FcEnv("PSX_MP_LIST")))
                {
                    var q = ln.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries); if (q.Length < 4 || q[0][0] == '#') continue; Vector3 eye; Quaternion rot; Vector2 at; float yaw;
                    if (q.Length == 4)
                    {
                        var e = map.edges[int.Parse(q[1], inv)]; float s = Mathf.Clamp(float.Parse(q[2], inv), 0f, e.length); int d = int.Parse(q[3], inv); var t = e.TangentAt(s) * d; var p = e.PointAt(s); if (!e.oneway) p += new Vector2(t.y, -t.x) * 1.8f;
                        eye = new Vector3(p.x, e.YAt(s) + 1.15f, p.y); var a = e.PointAt(Mathf.Clamp(s + 12f * d, 0f, e.length)); var look = new Vector3(eye.x + t.x * 12f, e.YAt(Mathf.Clamp(s + 12f * d, 0f, e.length)) + 0.75f, eye.z + t.y * 12f); rot = Quaternion.LookRotation(look - eye); at = p + t * 14f; yaw = rot.eulerAngles.y;
                    }
                    else
                    {
                        float x = float.Parse(q[1], inv), z = float.Parse(q[2], inv), h = float.Parse(q[3], inv), lx = float.Parse(q[4], inv), lz = float.Parse(q[5], inv); float g = MpRoadY(map, x, z), gl = MpRoadY(map, lx, lz);
                        eye = new Vector3(x, g + h, z); rot = Quaternion.LookRotation(new Vector3(lx, gl + 0.2f, lz) - eye); at = new Vector2(lx, lz); yaw = rot.eulerAngles.y;
                    }
                    var mt = CityMeshTrees.EnsureFor(world); world.EnsureRing(new Vector3(eye.x, 0f, eye.z), 1); if (mt != null) mt.Flush(); MeshForest.MeshTreesOn = true; int stamped = PSXTexDecode.StampAll();
                    Lf4Shot(dir, q[0] + "_" + tag, eye, rot, 0f, W, H, blit, mt); Lf4Shot(dir, q[0] + "_" + tag + "_top", new Vector3(at.x, eye.y + 120f, at.y), Quaternion.Euler(90f, yaw, 0f), 20f, W, H, null, null);
                    log.AppendLine(string.Format(inv, "{0}\teye {1:0.0},{2:0.00},{3:0.0}\tyaw {4:0}\tstamped {5}, trees {6}", q[0], eye.x, eye.y, eye.z, yaw, stamped, mt != null)); world.DropAll(); File.WriteAllText(Path.Combine(dir, "medianpics_" + tag + ".txt"), log.ToString());
                }
                log.AppendLine("MEDIANPICS OK");
            }
            catch (Exception ex) { log.AppendLine("MEDIANPICS FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { try { CarDotsShots.PlayerAO.Restore(); } catch (Exception) { } if (CityMeshTrees.Instance != null) UnityEngine.Object.DestroyImmediate(CityMeshTrees.Instance.gameObject); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "medianpics_" + tag + ".txt"), log.ToString()); Debug.Log("[MEDIANPICS]\n" + log); if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}

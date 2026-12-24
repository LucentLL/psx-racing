using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>LINEFIX-4's pictures: the driver's seat (1.15 m over the lane, 22 m or PSX_LF4_BACK m before the place) in the PC
    /// tier, by the by-hand steps of the fleet's PC_LOOK recipe: PC profile, HD road sets stamped, mesh trees drawn, the player's
    /// occlusion, the display material's FXAA and grade. States as the census (PSX_LF4_PICSTATES, default "P136,NEW4").
    /// PSX_LF4_PICS = file: "id [metres back] [x z to look at]" a line. Out: id_STATE_eye.png, id_STATE_top.png (plan, no post).
    /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFix4Pics</summary>
    public static partial class CityRefSpots
    {
        public static void RunLineFix4Pics() { Lf4Pics(FcEnv("PSX_LF4_PICS"), FcEnv("PSX_FC_DIR") ?? "fc"); if (Application.isBatchMode) EditorApplication.Exit(0); }

        static void Lf4Pics(string list, string dir)
        {
            var inv = CultureInfo.InvariantCulture; var log = new StringBuilder(); Directory.CreateDirectory(dir);
            var states = (FcEnv("PSX_LF4_PICSTATES") ?? "P136,NEW4").Split(',');
            int W = 1920, H = 1080; { var sz = (FcEnv("PSX_FC_SIZE") ?? "1920x1080").Split('x'); W = int.Parse(sz[0], inv); H = int.Parse(sz[1], inv); }
            foreach (var kv in new[] { ("PSX_PROFILE", "PC"), ("PSX_HD", "1"), ("PSX_CAR_HD", "1"), ("PSX_TEX", "enhanced"), ("PSX_PC_CONTENT", "1") }) Environment.SetEnvironmentVariable(kv.Item1, kv.Item2);
            var go = new GameObject("~cityLf4Pics");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures(); TexturePrefs.Enhanced = true;
                string herr = TextureHDTool.Import(out int hsets); TextureHD.ResetMap();
                log.AppendLine($"HD import: {herr ?? hsets + " sets"}; {PlatformProfile.Describe()}");
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var byId = FcPlaces(map).ToDictionary(p => p.id); var want = new List<(FcPlace p, float back, Vector2 look, bool has)>();
                foreach (var ln in File.ReadAllLines(list))
                {
                    var q = ln.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries); if (q.Length == 0 || !byId.TryGetValue(q[0], out var p)) continue;
                    float back = q.Length > 1 ? float.Parse(q[1], inv) : 22f; bool has = q.Length > 3; want.Add((p, back, has ? new Vector2(float.Parse(q[2], inv), float.Parse(q[3], inv)) : p.p, has));
                }
                var blit = AssetDatabase.LoadAssetAtPath<Material>("Assets/PSXRacing/Materials/Blit.mat");
                log.AppendLine("occlusion: " + CarDotsShots.PlayerAO.Set(true) + "; display material " + (blit != null ? "found" : "MISSING: no FXAA, no grade"));
                foreach (var st in states)
                {
                    Lf4State(st); Noon();
                    foreach (var (pl, back0, look2, has) in want)
                    {
                        FcArm arm = null; foreach (var a in pl.arms) if (arm == null || (a.through && !arm.through) || (a.through == arm.through && a.half > arm.half + 0.01f)) arm = a;
                        if (arm == null) continue;
                        // drive TOWARD the place: on a one-way road from its upstream side when there is one
                        if (pl.node >= 0) foreach (var a in pl.arms) { var ea = map.edges[a.edge]; if (ea.oneway && !a.fromA && (map.edges[arm.edge].oneway && arm.fromA)) { arm = a; break; } }
                        var e = map.edges[arm.edge]; float sAt, back = Mathf.Min(back0, Mathf.Max(3f, e.length - 1f));
                        if (pl.node >= 0) sAt = arm.fromA ? back : e.length - back; else { bool fwd = e.oneway || !arm.fromA; sAt = Mathf.Clamp(pl.s + (fwd ? -back0 : back0), 0f, e.length); }
                        var ep = e.PointAt(sAt); var toward = (pl.p - ep).sqrMagnitude > 1e-4f ? (pl.p - ep).normalized : -arm.dir; var right = new Vector2(toward.y, -toward.x);
                        ep += right * (e.oneway ? 0f : arm.half * 0.45f);
                        var eye = new Vector3(ep.x, e.YAt(sAt) + 1.15f, ep.y); var look = new Vector3(look2.x, pl.y + (has ? 0.05f : 0.2f), look2.y);
                        var mt = CityMeshTrees.EnsureFor(world);
                        world.EnsureRing(new Vector3(pl.p.x, 0f, pl.p.y), 1); if (mt != null) mt.Flush(); MeshForest.MeshTreesOn = true;
                        int stamped = PSXTexDecode.StampAll();
                        Lf4Shot(dir, pl.id + "_" + st + "_eye", eye, Quaternion.LookRotation(look - eye), 0f, W, H, blit, mt);
                        Lf4Shot(dir, pl.id + "_" + st + "_top", new Vector3(pl.p.x, pl.y + 150f, pl.p.y), Quaternion.Euler(90f, 0f, 0f), pl.r * 1.05f, W, H, null, null);
                        if (st == states[0]) log.AppendLine(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\teye {4:0.0},{5:0.00},{6:0.0}\t{7}\tHD live {8} (stamped {9}), mesh trees {10}", pl.id, pl.kind, pl.p.x, pl.p.y, eye.x, eye.y, eye.z, e.name, TextureHD.Applied, stamped, mt != null ? "on" : "OFF"));
                        world.DropAll();
                    }
                }
                log.AppendLine("LF4PICS OK");
            }
            catch (Exception ex) { log.AppendLine("LF4PICS FAILED " + ex); Debug.LogException(ex); }
            finally { try { CarDotsShots.PlayerAO.Restore(); } catch (Exception) { } if (CityMeshTrees.Instance != null) UnityEngine.Object.DestroyImmediate(CityMeshTrees.Instance.gameObject); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "lf4pics.txt"), log.ToString()); Debug.Log("[LF4PICS]\n" + log);
        }

        static void Lf4Shot(string dir, string name, Vector3 pos, Quaternion rot, float ortho, int W, int H, Material blit, CityMeshTrees mt)
        {
            var camGO = new GameObject("~lf4Cam"); var cam = camGO.AddComponent<Camera>(); cam.transform.SetPositionAndRotation(pos, rot);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f); cam.nearClipPlane = 0.3f; cam.farClipPlane = ortho > 0f ? 400f : FarM; cam.fieldOfView = FovDeg;
            if (ortho > 0f) { cam.orthographic = true; cam.orthographicSize = ortho; }
            var rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; rt.Create(); cam.targetTexture = rt;
            if (mt != null && mt.Forest != null) mt.Forest.DrawNow(cam);
            cam.Render(); var src = rt; RenderTexture dst = null; Material tmp = null;
            if (blit != null)
            {
                tmp = new Material(blit) { hideFlags = HideFlags.HideAndDontSave };
                foreach (var (p, v) in new[] { ("_ColorDepth", 8f), ("_DitherStrength", 1f), ("_Fxaa", 1f), ("_Grade", 1f) }) if (tmp.HasProperty(p)) tmp.SetFloat(p, v);
                dst = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point }; dst.Create(); Graphics.Blit(src, dst, tmp); src = dst;
            }
            RenderTexture.active = src; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            foreach (var o in new UnityEngine.Object[] { tex, tmp, camGO }) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            rt.Release(); UnityEngine.Object.DestroyImmediate(rt); if (dst != null) { dst.Release(); UnityEngine.Object.DestroyImmediate(dst); }
        }
    }
}

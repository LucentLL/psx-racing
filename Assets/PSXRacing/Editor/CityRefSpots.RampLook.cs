using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// RAMPS (12-21): LOOK AT RAMP ENDS, MERGES AND SPLITS. Batch:
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRampLook
    ///   PSX_RL_DIR out dir; PSX_RL_IDS=n236e8195,n9867,... (place ids or node ids, always shown); PSX_RL_PER=2 (how many more of
    ///   each category, by a fixed seed); PSX_RL_STATES=off,on (PSX_CITY_RAMPSTRIP; default off); PSX_RL_DUMP=0 no data dump;
    ///   PSX_RL_CENSUS=1 the fault census numbers at each place too.
    /// Per place: the plan from above turned so the travel runs left to right (everything over 5.5 m above the road cut away),
    /// and the driver's eye (1.2 m) on the road and on the ramp. The road collider's triangles round the place are written
    /// too (rl_mesh_ID_STATE.bin), for measuring against the survey outside Unity.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunRampLook()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_RL_DIR") ?? "rl"; Directory.CreateDirectory(dir);
            string ids = Environment.GetEnvironmentVariable("PSX_RL_IDS") ?? ""; int per = int.TryParse(Environment.GetEnvironmentVariable("PSX_RL_PER"), out int pv) ? pv : 2;
            var states = (Environment.GetEnvironmentVariable("PSX_RL_STATES") ?? "off").Split(',');
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Say(string s) { log.AppendLine(s); Debug.Log("[RL] " + s); File.WriteAllText(Path.Combine(dir, "rl_report.txt"), log.ToString()); }
            var go = new GameObject("~cityRL");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var cams = new StringBuilder("id\tstate\tname\tcat\tcx\tcz\tdx\tdz\thalfH\tW\tH\n");
                for (int st = 0; st < states.Length; st++)
                {
                    string state = states[st].Trim();
                    RampLookSwitch(state == "on");
                    var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                    var trims = world.NodeTrims;
                    var all = CityMeshes.RampLookPlaces(map, trims);
                    var byCat = all.GroupBy(p => p.cat).OrderByDescending(g => g.Count()).ToList();
                    Say($"state {state}: {all.Count} ramp ends, merges and splits; {CityMeshes.Zones.Count} zones; " + string.Join("; ", byCat.Select(g => g.Count() + " " + g.Key)));
                    if (st == 0 && Environment.GetEnvironmentVariable("PSX_RL_DUMP") != "0") Say(CityMeshes.RampLookDump(map, trims, dir, all));
                    var pick = new List<CityMeshes.RlPlace>(); var have = new HashSet<string>();
                    foreach (var id in ids.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string w = id.Trim(); int k = 0;
                        foreach (var p in all) if ((p.id == w || "n" + p.node == w) && have.Add(p.id)) { pick.Add(p); if (++k >= 3) break; }
                        if (k == 0 && w.StartsWith("n") && int.TryParse(w.Substring(1), out int nn) && nn < map.nodes.Length) { var g = CityMeshes.RampLookAt(map, trims, nn); if (g != null && have.Add(g.id)) { pick.Add(g); k++; } }
                        if (k == 0) Say("  no such place: " + w);
                    }
                    foreach (var g in byCat)
                    {
                        // a fixed order that does not follow the map's own numbering
                        int k = 0; foreach (var p in g.OrderBy(p => ((uint)(p.node * 2654435761u + p.branch * 40503u)) >> 3)) { if (k >= per) break; if (have.Add(p.id)) { pick.Add(p); k++; } }
                    }
                    Say($"  {pick.Count} places in this run");
                    Noon();
                    foreach (var pl in pick)
                    {
                        try
                        {
                            float y = map.nodeY != null ? map.nodeY[pl.node] : 0f;
                            world.EnsureRing(new Vector3(pl.c.x, y, pl.c.y), 1); Physics.SyncTransforms();
                            if (RoadYAt(pl.c, y + 5f, out float ry) && Mathf.Abs(ry - y) < 12f) y = ry;
                            const int W = 2000, H = 750;
                            float hh = Mathf.Max(24f, pl.len * 0.5f * H / W);
                            float hdg = Mathf.Atan2(pl.dir.x, pl.dir.y) * Mathf.Rad2Deg;   // the travel's compass heading
                            RlShoot(dir, pl.id + "_" + state + "_top", new Vector3(pl.c.x, y + 60f, pl.c.y), Quaternion.Euler(90f, hdg - 90f, 0f), hh, W, H, 60f - 5.4f, 90f);
                            cams.Append(string.Format(inv, "{0}\t{1}\ttop\t{2}\t{3:0.000}\t{4:0.000}\t{5:0.00000}\t{6:0.00000}\t{7:0.000}\t{8}\t{9}\n", pl.id, state, pl.cat, pl.c.x, pl.c.y, pl.dir.x, pl.dir.y, hh, W, H));
                            foreach (var ey in pl.eyes)
                            {
                                float y0 = y; if (RoadYAt(ey.eye, y + 5f, out float e0)) y0 = e0; float y1 = y0; if (RoadYAt(ey.look, y0 + 5f, out float l0)) y1 = l0;
                                var eye = new Vector3(ey.eye.x, y0 + 1.2f, ey.eye.y); var look = new Vector3(ey.look.x, y1 + 0.55f, ey.look.y);
                                RlShoot(dir, pl.id + "_" + state + "_eye_" + ey.name, eye, Quaternion.LookRotation(look - eye), 0f, 1920, 1080, 0.3f, FarM);
                            }
                            RlMesh(world, pl.c, pl.len * 0.5f + 15f, Path.Combine(dir, "rl_mesh_" + pl.id + "_" + state + ".bin"));
                            Say(string.Format(inv, "  {0} [{1}] at {2:0},{3:0} nose {4:0} m, gore end {5:0} m, {6:0} s", pl.id, pl.cat, pl.c.x, pl.c.y, pl.dNose, pl.dPhys, clock.Elapsed.TotalSeconds));
                        }
                        catch (Exception ex) { Say("  " + pl.id + " FAILED " + ex.GetType().Name + " " + ex.Message); }
                        world.DropAll();
                        File.WriteAllText(Path.Combine(dir, "rl_cams.tsv"), cams.ToString());
                    }
                    UnityEngine.Object.DestroyImmediate(world);
                    Say(CityMeshes.RampStripReport());
                }
                Say("RL OK");
            }
            catch (Exception ex) { Say("RL FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The state under test: PSX_CITY_RAMPSTRIP off | on, everything built under the other state thrown away.</summary>
        static void RampLookSwitch(bool on) { CityMeshes.RampStripReset(on); CityWorld.DropTrims(); CitySignals.Invalidate(); }

        static void RlShoot(string dir, string name, Vector3 pos, Quaternion rot, float ortho, int W, int H, float near, float far)
        {
            var camGO = new GameObject("~rlCam"); var cam = camGO.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(pos, rot); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f);
            cam.nearClipPlane = near; cam.farClipPlane = far; cam.fieldOfView = FovDeg;
            if (ortho > 0f) { cam.orthographic = true; cam.orthographicSize = ortho; }
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
            // the PC's trees are meshes drawn per camera, not scene objects: an edit-mode picture has to ask for them
            try { foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshForest>(FindObjectsInactive.Exclude)) mf.DrawNow(cam); } catch (Exception ex) { Debug.LogWarning("[RL] mesh trees: " + ex.Message); }
            cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(92));
            UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGO);
        }

        /// <summary>The road colliders' lying triangles within R of a point: int count; count x 9 floats (x y z, city metres).</summary>
        static void RlMesh(CityWorld world, Vector2 c, float R, string path)
        {
            var tris = new List<Vector3>(4096);
            foreach (var mc in world.GetComponentsInChildren<MeshCollider>())
            {
                if (mc.gameObject.layer != CityWorld.RoadLayer || mc.sharedMesh == null) continue;
                var m = mc.sharedMesh; var v = m.vertices; var tr = m.triangles; var x = mc.transform.localToWorldMatrix;
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    var p0 = x.MultiplyPoint3x4(v[tr[i]]); var p1 = x.MultiplyPoint3x4(v[tr[i + 1]]); var p2 = x.MultiplyPoint3x4(v[tr[i + 2]]);
                    var ce = (p0 + p1 + p2) / 3f; if ((new Vector2(ce.x, ce.z) - c).sqrMagnitude > R * R) continue;
                    var n = Vector3.Cross(p1 - p0, p2 - p0); if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;
                    tris.Add(p0); tris.Add(p1); tris.Add(p2);
                }
            }
            using (var f = new BinaryWriter(new BufferedStream(File.Create(path), 1 << 18))) { f.Write(tris.Count / 3); foreach (var p in tris) { f.Write(p.x); f.Write(p.y); f.Write(p.z); } }
        }
    }
}

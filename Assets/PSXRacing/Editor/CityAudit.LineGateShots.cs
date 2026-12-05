using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE LINE GATE'S PICTURES: for each place in a list, the tiles round it
    /// built as the game builds them (ground, roads, kerbs, barriers,
    /// buildings; the game's own materials) and two real editor frames:
    ///   _plan    straight down, the road running up the frame, 0.1 m a pixel
    ///            (128 x 72 m)
    ///   _drive   the driver's eye: 1.15 m over the lane the road's traffic
    ///            uses, 45 m before the place, looking along the road
    /// No trees, poles, signs or traffic are in these frames (they are not the
    /// road's paint); nothing is staged.
    ///   -executeMethod PSXRacing.EditorTools.CityAudit.RunLineGateShots   (no -nographics)
    ///   PSX_LG_SHOTS=file   rows "id x z edge s dir [half] [views]" (tab separated; dir +1 along a->b, -1
    ///                       against; 0 = the side of the road the place lies on; half = the plan's half
    ///                       height in metres, default 36; views = "plan" for the plan alone);
    ///                       default city_linegate_shots.tsv
    /// Writes Screenshots\City\linegate\&lt;id&gt;_plan.png / _drive.png and linegate_shots.txt.
    /// </summary>
    public static partial class CityAudit
    {
        public static void RunLineGateShots()
        {
            var inv = CultureInfo.InvariantCulture;
            var map = CityMap.Get();
            if (map == null) { Debug.LogError("[LineGate] no city data"); return; }
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(root, "Screenshots", "City", "linegate");
            Directory.CreateDirectory(dir);
            string list = Environment.GetEnvironmentVariable("PSX_LG_SHOTS");
            if (string.IsNullOrWhiteSpace(list)) list = Path.Combine(root, "city_linegate_shots.tsv");
            if (!File.Exists(list)) { Debug.LogError("[LineGate] no shots list " + list); return; }
            PSXRacingBuilder.EnsureCityTextures();
            var t = CityMeshes.ComputeTrims(map);
            // PSX_LG_NOBLD=1: no buildings (the sample sheets' plan frames: several times faster a place)
            var buildings = Environment.GetEnvironmentVariable("PSX_LG_NOBLD") == "1" ? new Dictionary<long, List<CityBuildings.B>>() : CityBuildings.Precompute(map);
            Shader.SetGlobalFloat("_PSXFogNear", 900f); Shader.SetGlobalFloat("_PSXFogFar", 2000f);
            Shader.SetGlobalColor("_PSXFogColor", new Color(0.72f, 0.78f, 0.86f)); Shader.SetGlobalFloat("_PSXSnap", 0f);
            Shader.SetGlobalColor("_PSXAmbient", new Color(0.55f, 0.55f, 0.6f));
            Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.4f, 0.8f, -0.3f, 0f).normalized);
            Shader.SetGlobalColor("_PSXLightColor", new Color(0.9f, 0.87f, 0.8f));
            var mats = PSXRacingBuilder.CityMaterials();
            var world = new GameObject("~LineGateShots");
            var said = new StringBuilder("id\tedge\troad\tlatlon\teye\tyaw\n");
            var live = new Dictionary<long, GameObject>();
            int done = 0;
            try
            {
                foreach (var row in File.ReadAllLines(list))
                {
                    var c = row.Split('\t');
                    if (c.Length < 5 || c[0] == "id") continue;
                    string id = c[0];
                    float x = float.Parse(c[1], inv), z = float.Parse(c[2], inv);
                    int ei = int.Parse(c[3], inv); float s = float.Parse(c[4], inv);
                    int dirWant = c.Length > 5 ? int.Parse(c[5], inv) : 0;
                    float half = c.Length > 6 && float.TryParse(c[6], System.Globalization.NumberStyles.Float, inv, out float hv) && hv > 1f ? hv : 36f;
                    string views = c.Length > 7 ? c[7].Trim() : "";
                    bool planOnly = views == "plan" || views == "plan+uv";
                    bool uvView = views.EndsWith("uv");
                    if (ei < 0 || ei >= map.edges.Length) continue;
                    var e = map.edges[ei];
                    s = Mathf.Clamp(s, 0f, e.length);
                    // the tiles: a 3 x 3 ring round the place (kept while the next place uses them)
                    int ptx = Mathf.FloorToInt(x / CityMeshes.TileSize), ptz = Mathf.FloorToInt(z / CityMeshes.TileSize);
                    var keep = new HashSet<long>();
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            long k = ((long)(ptx + dx) << 32) ^ (uint)(ptz + dz);
                            keep.Add(k);
                            if (live.ContainsKey(k)) continue;
                            var tm = CityMeshes.Build(map, t, buildings, ptx + dx, ptz + dz);
                            var go = new GameObject($"~tile_{ptx + dx}_{ptz + dz}");
                            go.transform.SetParent(world.transform, false);
                            if (tm != null)
                            {
                                go.transform.position = tm.origin;
                                LgWrap(go, tm.ground, mats, tm.groundSlots);
                                LgWrap(go, tm.roads, mats, tm.roadSlots);
                                LgWrap(go, tm.barriers, mats, new[] { CityMeshes.Slot.Concrete });
                                LgWrap(go, tm.kerbs, mats, new[] { CityMeshes.Slot.Concrete });
                                LgWrap(go, tm.buildings, mats, tm.buildingSlots);
                            }
                            live[k] = go;
                        }
                    var drop = new List<long>();
                    foreach (var kv in live) if (!keep.Contains(kv.Key)) drop.Add(kv.Key);
                    foreach (long k in drop)
                    {
                        foreach (var mf in live[k].GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) UnityEngine.Object.DestroyImmediate(mf.sharedMesh);
                        UnityEngine.Object.DestroyImmediate(live[k]); live.Remove(k);
                    }
                    // the direction: the side of the road the place lies on drives a->b on the right (minus) side
                    var tan = e.TangentAt(s); var pc = e.PointAt(s);
                    float latAt = (x - pc.x) * -tan.y + (z - pc.y) * tan.x;
                    int dirGo = dirWant != 0 ? dirWant : e.oneway ? 1 : latAt > 0.3f ? -1 : 1;
                    // walk 45 m back along the road (through mitred joints)
                    // (road forks 12-05) PSX_LG_BACK: metres before the place (default 45); PSX_LG_DRIVE1080=1: 1920 x 1080
                    float backM = float.TryParse(Environment.GetEnvironmentVariable("PSX_LG_BACK"), System.Globalization.NumberStyles.Float, inv, out float bkv) && bkv > 1f ? bkv : 45f;
                    if (c.Length > 11 && float.TryParse(c[11], System.Globalization.NumberStyles.Float, inv, out float bkr) && bkr > 1f) backM = bkr;   // column 12: this row's own
                    bool hd = Environment.GetEnvironmentVariable("PSX_LG_DRIVE1080") == "1";
                    var ce = e; float cs = s; int cd = dirGo; float left = backM;
                    for (int guard = 0; guard < 8 && left > 0.01f; guard++)
                    {
                        float room = cd > 0 ? cs : ce.length - cs;
                        if (room >= left) { cs += cd > 0 ? -left : left; left = 0f; break; }
                        left -= room; cs = cd > 0 ? 0f : ce.length;
                        int node = cd > 0 ? ce.a : ce.b;
                        if (!t.mitre[node]) break;
                        int o = t.throughA[node] == ce.index ? t.throughB[node] : t.throughB[node] == ce.index ? t.throughA[node] : -1;
                        if (o < 0 || o == ce.index) break;
                        var oe = map.edges[o];
                        // we arrive at the node; the travel direction on the next edge runs TOWARD this node
                        cd = oe.b == node ? 1 : -1; cs = oe.b == node ? oe.length : 0f; ce = oe;
                    }
                    var ct = ce.TangentAt(cs) * cd; var cp = ce.PointAt(cs);
                    // the lane the traffic uses: right of the centre on a two-way, the middle of a one-way
                    LineModel.Extents(ce, cs, out float eM, out float eP);
                    float lane = ce.oneway ? 0.5f * (eP - eM) : (cd > 0 ? -Mathf.Min(1.9f, 0.5f * eM) : Mathf.Min(1.9f, 0.5f * eP));
                    var leftN = new Vector2(-ce.TangentAt(cs).y, ce.TangentAt(cs).x);
                    var eye2 = cp + leftN * lane;
                    float ey = ce.YAt(cs) + 1.15f;
                    var eye = new Vector3(eye2.x, ey, eye2.y);
                    var fwd = new Vector3(ct.x, 0f, ct.y);
                    float ty = e.YAt(s);
                    var target = new Vector3(x, ty, z);
                    // look along the road, pitched to the place's height 45 m on
                    // column 13: this row's aim height over the place (default 0.6 m: a level look; lower = the hood view)
                    float aimY = c.Length > 12 && float.TryParse(c[12], System.Globalization.NumberStyles.Float, inv, out float ayr) ? ayr : 0.6f;
                    var aim = eye + fwd * backM; aim.y = ty + aimY;
                    if (!planOnly) LgShoot(dir, id + "_drive", eye, Quaternion.LookRotation(aim - eye), 0f, hd ? 1920 : 1280, hd ? 1080 : 720, 60f);
                    var upDir = new Vector3(tan.x * dirGo, 0f, tan.y * dirGo);
                    LgShoot(dir, id + "_plan", target + Vector3.up * 80f, Quaternion.LookRotation(Vector3.down, upDir), half, planOnly ? 640 : 1280, planOnly ? 360 : 720, 60f);
                    if (uvView)
                    {
                        // the pavement's texture coordinates as the HD road base reads them: a 1 m grid across
                        // (U), every quarter V along, on every driving-surface slot; then the materials back
                        var keepMats = new List<KeyValuePair<MeshRenderer, Material[]>>();
                        foreach (var mr in world.GetComponentsInChildren<MeshRenderer>())
                        {
                            var sm = mr.sharedMaterials; bool any = false;
                            var gm = new Material[sm.Length];
                            for (int q = 0; q < sm.Length; q++)
                            {
                                int slot = Array.IndexOf(mats, sm[q]);
                                Material g = slot >= 0 ? LgGridMat(mats, slot) : null;
                                gm[q] = g ?? sm[q]; any |= g != null;
                            }
                            if (!any) continue;
                            keepMats.Add(new KeyValuePair<MeshRenderer, Material[]>(mr, sm));
                            mr.sharedMaterials = gm;
                        }
                        LgShoot(dir, id + "_uv", target + Vector3.up * 80f, Quaternion.LookRotation(Vector3.down, upDir), half, planOnly ? 640 : 1280, planOnly ? 360 : 720, 60f);
                        foreach (var kv in keepMats) kv.Key.sharedMaterials = kv.Value;
                    }
                    said.AppendLine($"{id}\t{ei}\t{LgRoad(e)}\t{LatLon(x, z)}\t{eye.x.ToString("0.0", inv)},{eye.y.ToString("0.00", inv)},{eye.z.ToString("0.0", inv)}\t{(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg).ToString("0", inv)}");
                    done++;
                    if (done % 10 == 0) Debug.Log($"[LineGate] {done} places shot");
                }
            }
            finally
            {
                foreach (var kv in live)
                    foreach (var mf in kv.Value.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) UnityEngine.Object.DestroyImmediate(mf.sharedMesh);
                UnityEngine.Object.DestroyImmediate(world);
            }
            File.WriteAllText(Path.Combine(dir, "linegate_shots.txt"), said.ToString());
            Debug.Log($"[LineGate] DONE {done} places shot to {dir}");
        }

        static readonly Dictionary<int, Material> lgGridMats = new Dictionary<int, Material>();
        /// <summary>A driving-surface slot's material with its texture swapped for a grid in the slot's own
        /// metres: grey bands 1 m wide across (U = m / W), a dark line at every metre, a blue line every
        /// quarter of V, the paint columns white. Laid on the ribbon's UVs, a strip drawn with its texture
        /// stretched shows wide bands, one that tapers shows the bands running diagonally: what the HD
        /// road base (tiled through the same UVs) does there. Null for any other slot.</summary>
        static Material LgGridMat(Material[] mats, int slot)
        {
            int rel = slot - (int)CityMeshes.Slot.RoadFirst;
            if (rel < 0 || rel >= CityMeshes.RoadClassCount * CityMeshes.SurfaceCount || mats[slot] == null) return null;
            if (lgGridMats.TryGetValue(slot, out var have)) return have;
            int profile = rel / CityMeshes.SurfaceCount;
            const int TW = 1024, TH = 256;
            var px = new Color32[TW * TH];
            float W = 12f; LineModel.Layout tex = null;
            if (profile < RoadProfiles.ProfileCount) { tex = LineModel.LayoutOf(profile); W = Mathf.Max(1f, tex.W); }
            for (int x = 0; x < TW; x++)
            {
                float m = x / (float)TW * W;
                bool band = ((int)Mathf.Floor(m)) % 2 == 0, edge = m - Mathf.Floor(m) < W / TW * 2.5f;
                bool paint = false;
                if (tex != null)
                    for (int j = 0; j < tex.m.Length; j++)
                        if (x >= tex.x0[j] / (float)tex.texW * TW && x <= (tex.x1[j] + 1) / (float)tex.texW * TW) { paint = true; break; }
                for (int y = 0; y < TH; y++)
                {
                    Color32 c = band ? new Color32(150, 150, 150, 255) : new Color32(105, 105, 105, 255);
                    if (y % (TH / 4) < 3) c = new Color32(40, 70, 200, 255);
                    if (edge) c = new Color32(25, 25, 25, 255);
                    if (paint) c = new Color32(250, 250, 250, 255);
                    px[y * TW + x] = c;
                }
            }
            var t = new Texture2D(TW, TH, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 8 };
            t.SetPixels32(px); t.Apply(true);
            var g = new Material(mats[slot]) { mainTexture = t, name = mats[slot].name + "_uvgrid" };
            lgGridMats[slot] = g;
            return g;
        }

        static void LgWrap(GameObject parent, Mesh mesh, Material[] mats, CityMeshes.Slot[] slots)
        {
            if (mesh == null || slots == null) return;
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var use = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++) use[i] = mats[(int)slots[i]];
            mr.sharedMaterials = use;
        }

        static void LgShoot(string dir, string name, Vector3 pos, Quaternion rot, float ortho, int w, int h, float fov)
        {
            var camGO = new GameObject("~lgCam");
            var cam = camGO.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f);
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 3000f; cam.fieldOfView = fov;
            if (ortho > 0f) { cam.orthographic = true; cam.orthographicSize = ortho; }
            var rt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Bilinear, antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(camGO);
        }
    }
}

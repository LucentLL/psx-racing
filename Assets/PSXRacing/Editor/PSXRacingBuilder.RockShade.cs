using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (rockshade-1223) THE ROCK CUTS' SECOND LIGHT (LAB "rockshade", RockShade.cs; PSXLit.shader _RockShade).
    /// The relief of a cut is faceted: every triangle has its own normal, and its own baked sky share (BakedLight, vertex
    /// colour r). SkyVisAt measures a steep facet from 1.5 m in front of it, and everything else where it lies - and a ledge set
    /// back into the face lies INSIDE the cut's own 1 m cells: measured on the baked stages, ledges facing up held 0.26-0.31 of
    /// the sky and undersides 0.39-0.55, where the steep rock between them held 0.77. With the flat normals that drew the hard,
    /// near-black squares on every cut.
    /// The second light is made from the finished mesh alone and lies in the three free bytes of the same colour, so it costs no
    /// memory and the old look stays beside it: g = the sky's share of the STEEP facets round the vertex (which are measured
    /// right), less where the rock round it stands in front; b, a = the normal, smoothed over the relief (octahedral, +y the
    /// middle). The mesh holds the rock alone, so the crest and the foot, where it meets other ground, stay edges.
    /// Runs at the end of every sky bake; over meshes baked before it: RockShadePass (no scene is opened).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>PSX_ROCKSHADE_BAKE=0: leave the three bytes at 255 (the row then finds nothing).</summary>
        static bool RockShadeBake => System.Environment.GetEnvironmentVariable("PSX_ROCKSHADE_BAKE") != "0";
        /// <summary>How far the light's normal goes from the facet's own to the smoothed one.</summary>
        const float RockSmooth = 0.8f;
        /// <summary>The steep facets a vertex's sky is taken from: a bell this wide (m).</summary>
        const float RockSkyM = 2.5f;
        /// <summary>The rock a vertex's hollow is measured against (m), the depth of a full hollow, and what it takes.</summary>
        const float RockHollowM = 0.7f, RockHollowFull = 0.35f, RockHollowTake = 0.35f;
        /// <summary>g never reaches this (PSXLit.shader: 0.99 and over = never measured).</summary>
        const float RockShareMax = 0.97f;
        /// <summary>The most the alpha of a measured corner says: 255 is "never measured" (PSXLit), the mesh keeps 6 bits.</summary>
        const int RockMeasured = 250;

        static bool IsRockCutMesh(string meshName)
        {
            int at = meshName.LastIndexOf("StageBank", System.StringComparison.Ordinal);
            if (at < 0 || at + 9 >= meshName.Length) return false;
            for (int i = at + 9; i < meshName.Length; i++) if (!char.IsDigit(meshName[i])) return false;
            return true;
        }

        /// <summary>Writes g, b and a of <paramref name="cols"/> (r: the baked sky share, read). False: nothing to measure.</summary>
        static bool RockSecondLight(Vector3[] v, int[] idx, Color32[] cols)
        {
            if (v == null || idx == null || cols == null || cols.Length != v.Length || idx.Length < 3) return false;
            // the corners that are one point of the rock (two chords meet in the same column to a fraction of a millimetre)
            var weld = new int[v.Length];
            var q = new List<Vector3>();
            const float cell = 0.01f, near = 0.003f;
            var grid = new Dictionary<Vector3Int, int>();
            Vector3Int Cell(float x, float y, float z) => new Vector3Int(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(y / cell), Mathf.FloorToInt(z / cell));
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i]; int found = -1;
                for (int s = 0; s < 8 && found < 0; s++)
                    if (grid.TryGetValue(Cell(p.x + ((s & 1) == 0 ? -near : near), p.y + ((s & 2) == 0 ? -near : near), p.z + ((s & 4) == 0 ? -near : near)), out int w)
                        && (q[w] - p).sqrMagnitude < near * near) found = w;
                if (found < 0) { found = q.Count; q.Add(p); grid[Cell(p.x, p.y, p.z)] = found; }
                weld[i] = found;
            }
            // each point's smoothed normal: its facets by their area and their angle there
            int nt = idx.Length / 3, nq = q.Count;
            var fn = new Vector3[nt]; var fa = new float[nt]; var fc = new Vector3[nt]; var fs = new float[nt];
            var sn = new Vector3[nq]; var own = new float[nq]; var cnt = new int[nq];
            for (int t = 0; t < nt; t++)
            {
                int a = idx[t * 3], b = idx[t * 3 + 1], c = idx[t * 3 + 2];
                var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                float l = n.magnitude;
                fa[t] = l * 0.5f; fn[t] = l > 1e-9f ? n / l : Vector3.up; fc[t] = (v[a] + v[b] + v[c]) / 3f;
                fs[t] = (cols[a].r + cols[b].r + cols[c].r) / 765f;
                for (int k = 0; k < 3; k++)
                {
                    int i = idx[t * 3 + k], j = idx[t * 3 + (k + 1) % 3], m = idx[t * 3 + (k + 2) % 3];
                    sn[weld[i]] += fn[t] * (fa[t] * Vector3.Angle(v[j] - v[i], v[m] - v[i]) * Mathf.Deg2Rad);
                    own[weld[i]] += cols[i].r / 255f; cnt[weld[i]]++;
                }
            }
            for (int i = 0; i < nq; i++) sn[i] = sn[i].sqrMagnitude > 1e-12f ? sn[i].normalized : Vector3.up;

            // the steep facets and the points, by cells of the plan
            const float reach = 3f * RockSkyM, reachH = 3f * RockHollowM;
            var steep = new Dictionary<Vector2Int, List<int>>(); var pts = new Dictionary<Vector2Int, List<int>>();
            void Put(Dictionary<Vector2Int, List<int>> d, float size, Vector3 p, int i)
            {
                var c = new Vector2Int(Mathf.FloorToInt(p.x / size), Mathf.FloorToInt(p.z / size));
                if (!d.TryGetValue(c, out var l)) d[c] = l = new List<int>();
                l.Add(i);
            }
            for (int t = 0; t < nt; t++)
                if (fn[t].x * fn[t].x + fn[t].z * fn[t].z > 0.64f && fa[t] > 1e-6f) Put(steep, reach, fc[t], t);   // (SkyVisAt's own "upright")
            for (int i = 0; i < nq; i++) Put(pts, reachH, q[i], i);

            var share = new float[nq];
            Parallel.For(0, nq, i =>
            {
                Vector3 p = q[i];
                double sum = 0, wt = 0;
                int cx = Mathf.FloorToInt(p.x / reach), cz = Mathf.FloorToInt(p.z / reach);
                for (int gz = cz - 1; gz <= cz + 1; gz++)
                    for (int gx = cx - 1; gx <= cx + 1; gx++)
                        if (steep.TryGetValue(new Vector2Int(gx, gz), out var l))
                            foreach (int t in l)
                            {
                                float d2 = (fc[t] - p).sqrMagnitude;
                                if (d2 > reach * reach) continue;
                                double g = fa[t] * System.Math.Exp(-d2 / (2.0 * RockSkyM * RockSkyM));
                                sum += g * fs[t]; wt += g;
                            }
                float s = wt > 1e-6 ? (float)(sum / wt) : own[i] / Mathf.Max(1, cnt[i]);
                // a hollow: how far the points round it stand in front of it, along its normal
                double hs = 0, hw = 0;
                cx = Mathf.FloorToInt(p.x / reachH); cz = Mathf.FloorToInt(p.z / reachH);
                for (int gz = cz - 1; gz <= cz + 1; gz++)
                    for (int gx = cx - 1; gx <= cx + 1; gx++)
                        if (pts.TryGetValue(new Vector2Int(gx, gz), out var l))
                            foreach (int j in l)
                            {
                                Vector3 e = q[j] - p; float d2 = e.sqrMagnitude;
                                if (d2 > reachH * reachH || d2 < 1e-6f) continue;
                                double g = System.Math.Exp(-d2 / (2.0 * RockHollowM * RockHollowM));
                                hs += g * Vector3.Dot(e, sn[i]); hw += g;
                            }
                if (hw > 1e-9) s *= 1f - RockHollowTake * Mathf.Clamp01((float)(hs / hw) / RockHollowFull);
                share[i] = Mathf.Clamp(s, 0f, RockShareMax);
            });

            for (int t = 0; t < nt; t++)
                for (int k = 0; k < 3; k++)
                {
                    int i = idx[t * 3 + k], w = weld[i];
                    Vector3 n = Vector3.Lerp(fn[t], sn[w], RockSmooth);
                    n = n.sqrMagnitude > 1e-6f ? n.normalized : fn[t];
                    float l1 = Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z), ox = n.x / l1, oz = n.z / l1;
                    if (n.y < 0f)
                    {
                        float fx = (1f - Mathf.Abs(oz)) * (ox >= 0f ? 1f : -1f), fz = (1f - Mathf.Abs(ox)) * (oz >= 0f ? 1f : -1f);
                        ox = fx; oz = fz;
                    }
                    cols[i].g = (byte)Mathf.RoundToInt(share[w] * 255f);
                    cols[i].b = (byte)Mathf.RoundToInt(Mathf.Clamp01(ox * 0.5f + 0.5f) * 255f);
                    cols[i].a = (byte)Mathf.Min(RockMeasured, Mathf.RoundToInt(Mathf.Clamp01(oz * 0.5f + 0.5f) * 255f));
                }
            return true;
        }

        /// <summary>The second light on every rock cut mesh the baked stages DRAW, scenes untouched:
        /// -executeMethod PSXRacing.EditorTools.PSXRacingBuilder.RockShadePass
        /// A stage built with PSX_LAB_BUNDLE=1 (every PC build since 131) draws the meshes packed in LAB_&lt;stage&gt;_N.asset; its single
        /// files are left from an older bake and nothing draws them. So the scene is asked which it uses. At the end every such
        /// mesh must carry the light, or the pass throws (the editor ends with an error code: a stop for the list of build steps,
        /// before LAB could say NOT BAKED).</summary>
        [MenuItem("PSX Racing/Rock Cuts - Second Light On Baked Meshes")]
        public static void RockShadePass()
        {
            Log(RockTileImport.Apply());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // a mesh that has its second light is left alone (saving packs the bytes again): a second run changes nothing.
            // PSX_ROCKSHADE_REDO=1 measures them all again, for new numbers.
            bool redo = System.Environment.GetEnvironmentVariable("PSX_ROCKSHADE_REDO") == "1";
            int all = 0, dark = 0; long tris = 0; var without = new List<string>();
            var stages = new SortedSet<string>();
            foreach (var f in System.IO.Directory.GetFiles(GenDir, "*_StageBank*.asset"))
            {
                string n = System.IO.Path.GetFileNameWithoutExtension(f);
                if (IsRockCutMesh(n)) stages.Add(n.Substring(0, n.LastIndexOf("_StageBank", System.StringComparison.Ordinal)));
            }
            foreach (var f in System.IO.Directory.GetFiles(GenDir, "LAB_*.asset"))
            {
                string n = System.IO.Path.GetFileNameWithoutExtension(f);
                int cut = n.LastIndexOf('_'); if (cut > 4) stages.Add(n.Substring(4, cut - 4));
            }
            foreach (var id in stages)
            {
                string scene = Root + "/Scenes/" + id + ".unity", text = System.IO.File.Exists(scene) ? System.IO.File.ReadAllText(scene) : "";
                var files = new List<string>();
                foreach (var f in System.IO.Directory.GetFiles(GenDir, "LAB_" + id + "_*.asset"))
                {
                    string p = f.Replace('\\', '/'), guid = AssetDatabase.AssetPathToGUID(p);
                    if (!string.IsNullOrEmpty(guid) && text.Contains(guid)) files.Add(p);
                }
                bool packed = files.Count > 0;
                if (!packed)
                    foreach (var f in System.IO.Directory.GetFiles(GenDir, id + "_StageBank*.asset"))
                        if (IsRockCutMesh(System.IO.Path.GetFileNameWithoutExtension(f))) files.Add(f.Replace('\\', '/'));
                int done = 0, had = 0, empty = 0, bad = 0;
                foreach (var p in files)
                {
                    bool changed = false;
                    foreach (var o in packed ? AssetDatabase.LoadAllAssetsAtPath(p) : new Object[] { AssetDatabase.LoadAssetAtPath<Mesh>(p) })
                    {
                        var m = o as Mesh;
                        if (m == null || !IsRockCutMesh(m.name)) continue;
                        var idx = m.triangles;
                        if (idx.Length == 0) { empty++; continue; }
                        all++;
                        var cols = m.colors32;
                        if (cols == null || cols.Length != m.vertexCount) { bad++; without.Add(m.name + " (no baked sky)"); continue; }
                        if (!redo && RockShade.Measured(cols)) { had++; continue; }
                        if (!RockSecondLight(m.vertices, idx, cols) || !RockShade.Measured(cols)) { bad++; without.Add(m.name); continue; }
                        m.colors32 = cols;
                        EditorUtility.SetDirty(m);
                        changed = true; done++; tris += idx.Length / 3;
                    }
                    if (changed) AssetDatabase.SaveAssets();
                    if (packed) EditorUtility.UnloadUnusedAssetsImmediate();
                }
                dark += done;
                // (skybake-1223) and the ground and the rock have their baked sky at all (one unmeasured wearer keeps a material plain)
                if (done + had + bad > 0) foreach (var part in new[] { "Ground", "RoadEdge", "Bank" })
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + id + "_" + part + ".mat");
                    if (text != "" && mat != null && !mat.IsKeywordEnabled(SkyVisKeyword)) without.Add(mat.name + " (a material with no baked sky: PSXRacing_bakedlight_" + id + ".txt says who keeps it plain)");
                }
                if (done + had + empty + bad > 0)
                    Log($"ROCK SHADE {id}: {(packed ? files.Count + " packed files" : "single files")}, {done} measured, {had} had it, {empty} empty, {bad} WITHOUT{(text == "" ? " - no scene" : "")}");
            }
            Log($"ROCK SHADE: second light on {dark} of {all} rock cut meshes ({tris} triangles) in {clock.ElapsedMilliseconds} ms; " +
                (all == 0 ? "NOTHING FOUND" : without.Count == 0 ? "every cut a stage draws has it: OK" : "NOT BAKED on " + without.Count));
            if (all == 0 || without.Count > 0)
                throw new System.Exception("ROCK SHADE: NOT BAKED: " + (all == 0 ? "no rock cut mesh found" : string.Join(", ", without.GetRange(0, Mathf.Min(12, without.Count)))));
        }
    }
}

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SCANNED FOOT RUNS OVER INTO THE BARK ABOVE IT (trunkline-1224). The packs' scanned trunks (four beeches of the Forest pack,
    /// four poplars of Meadow) wear a scan of a real tree's foot up to 5 or 6 m; above it our copies wear the pack's tiling bark
    /// (<see cref="CTSplitFolded"/>, LoadMergedVariant's limbs slot), tinted to the scan. One colour, but two barks: the rough scan
    /// ended in one straight cut all round the trunk, on every such tree at one height (Lake Lure 8,694 m).
    ///
    /// Here a COPY of the scan's picture is written in which the last metre and a half or so under that cut (and round the roots of the limbs, which are cut
    /// the same way) goes over into the tiling bark, in uneven patches. The tiling bark is laid there by the very rule the part above
    /// is laid by - the point's own place on the tree, by the face's axis, 0.6 m by 2.4 m - so its pattern goes on across the cut.
    /// Nothing at run time: the same materials with another picture of the same size (it stands in for the scan's: no memory more).
    ///
    /// The copies are cut from the packs: written beside them (Assets/StoreAssets/.../Gen, gitignored, NEVER committed), by the PC content
    /// pass, when they are missing. PSX_BARK_RUNOVER=0 at build time = the scans as they are.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string RunOverMark = "_runover1";     // (change the number when the picture's rule changes: the old copy is then not used)
        const float RunOverM = 1.6f;                // how far under the cut the last patch of tiling bark can lie, at the model's own size ...
        const float RunOverFootM = 0.3f;            // ... and round a cut at the tree's foot (roots, 1.5 m up and less): the scanned foot stays
        static bool RunOverOn => System.Environment.GetEnvironmentVariable("PSX_BARK_RUNOVER") != "0";

        static string RunOverPath(string scanPath) =>
            scanPath == null ? null : Path.GetDirectoryName(scanPath).Replace('\\', '/') + "/Gen/" + Path.GetFileNameWithoutExtension(scanPath) + RunOverMark + ".png";

        /// <summary>The picture a scanned trunk's material wears: the copy that runs over, if it is there; else the scan's own (a name for NMLitMat).</summary>
        static string RunOverName(string dir, string bc) => RunOverOr(FindTex(dir, bc)) is string p && p.EndsWith(RunOverMark + ".png") ? "Gen/" + bc + RunOverMark : bc;
        /// <summary>... the same as a path.</summary>
        static string RunOverOr(string scanPath)
        {
            string p = RunOverPath(scanPath);
            return RunOverOn && p != null && AssetDatabase.LoadAssetAtPath<Texture2D>(p) != null ? p : scanPath;
        }

        /// <summary>Write (or find) the copy for a tree whose folded bark is already in its own slot, and put it on the trunk's material.
        /// <paramref name="to"/>: from the meshes' points to the space the limbs' bark was laid in.</summary>
        static bool RunOverBark(MeshForest.Variant v, Material trunk, int limbSlot, string scanPath, string limbPath, Color tint, Matrix4x4 to, bool force)
        {
            if (!RunOverOn || v == null || trunk == null || scanPath == null || limbPath == null) return false;
            string dst = RunOverPath(scanPath);
            var have = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            if (have == null || force)
            {
                if (!WriteRunOver(v, limbSlot, scanPath, limbPath, tint, to, dst)) return false;
                AssetDatabase.ImportAsset(dst);
                // the copy is read by the scan's own import settings
                if (AssetImporter.GetAtPath(scanPath) is TextureImporter si && AssetImporter.GetAtPath(dst) is TextureImporter di)
                {
                    var ts = new TextureImporterSettings(); si.ReadTextureSettings(ts); di.SetTextureSettings(ts);
                    di.maxTextureSize = si.maxTextureSize; di.textureCompression = si.textureCompression;
                    foreach (var pf in new[] { "Standalone", "Android" }) di.SetPlatformTextureSettings(si.GetPlatformTextureSettings(pf));
                    di.SaveAndReimport();
                }
                have = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            }
            if (have == null) return false;
            trunk.mainTexture = have;
            EditorUtility.SetDirty(trunk);
            return true;
        }

        /// <summary>Batch entry (no scene, no city tree kit): all eight copies made anew and put on the trunks' materials, which the stages'
        /// scenes and the city's kit share. The poplars' meshes are merged once more under a name of their own for it, and removed.
        ///   Unity -batchmode -nographics -executeMethod PSXRacing.EditorTools.PSXRacingBuilder.BuildBarkRunOver   (PSX_PC_CONTENT=1, PSX_PROFILE=PC)</summary>
        public static void BuildBarkRunOver()
        {
            int code = 1; log.Clear(); string prefix = WorldKit.MeshPrefix;
            try
            {
                int made = EnsureStageBeechLimbs(true) != null ? 1 : 0, n = 0;
                WorldKit.MeshPrefix = "RUNOVER_";
                string lbp = FindTex(CTPoplarDir, CTLimbBark);
                foreach (var (fbx, trunk, _) in CTPoplars)
                {
                    if (!CTLimbTint.TryGetValue(trunk, out var tint)) continue;
                    string tp = FindTex(CTPoplarDir, trunk); if (tp == null) continue;
                    var barkM = CTMat("CT_" + trunk, tp, null, false, Color.white);
                    var v = LoadMergedVariant(CTPoplarDir, fbx, barkM, CTLimbMatFor(trunk, lbp));
                    if (v != null && v.mats.Length == 3 && RunOverBark(v, barkM, 1, tp, lbp, tint, Matrix4x4.identity, true)) n++;
                }
                foreach (var g in AssetDatabase.FindAssets("RUNOVER_ t:Mesh")) { string p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p).StartsWith("RUNOVER_")) AssetDatabase.DeleteAsset(p); }
                AssetDatabase.SaveAssets();
                foreach (var b in StageLimbTint.Keys) if (RunOverOr(FindTex(NMTreeDir, b + "_BC")).EndsWith(RunOverMark + ".png")) n++;
                Log($"Bark run-over: {n} of 8 scanned trunks have their copy"); if (made == 1 && n == 8) code = 0;
            }
            catch (System.Exception e) { Debug.LogException(e); }
            finally { WorldKit.MeshPrefix = prefix; }
            EditorApplication.Exit(code);
        }

        // ---- the picture ---------------------------------------------------------------------------------------------

        /// <summary>A pack's colour picture (an uncompressed 24 or 32 bit .tga, or a .png) as rows from the bottom up, halved until no side is over <paramref name="max"/>.</summary>
        static Color[] RunOverRead(string path, int max, out int w, out int h)
        {
            w = h = 0;
            var b = File.ReadAllBytes(path);
            Color32[] px;
            if (path.EndsWith(".tga", System.StringComparison.OrdinalIgnoreCase))
            {
                int bpp = b[16];
                if (b[2] != 2 || (bpp != 24 && bpp != 32)) { Log($"WARN: bark run-over: {path} is not a plain .tga (type {b[2]}, {bpp} bit)"); return null; }
                w = b[12] + b[13] * 256; h = b[14] + b[15] * 256;
                int at = 18 + b[0], n = bpp / 8;
                bool top = (b[17] & 0x20) != 0;
                px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0, o = at + (top ? h - 1 - y : y) * w * n; x < w; x++, o += n) px[y * w + x] = new Color32(b[o + 2], b[o + 1], b[o], 255);
            }
            else
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!t.LoadImage(b)) { Object.DestroyImmediate(t); return null; }
                px = t.GetPixels32(); w = t.width; h = t.height; Object.DestroyImmediate(t);
            }
            int k = 1; while (Mathf.Max(w, h) / k > max) k *= 2;
            int W = w / k, H = h / k; var c = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float r = 0f, g = 0f, bl = 0f;
                    for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) { var q = px[(y * k + j) * w + x * k + i]; r += q.r; g += q.g; bl += q.b; }
                    float s = 1f / (255f * k * k); c[y * W + x] = new Color(r * s, g * s, bl * s, 1f);
                }
            w = W; h = H; return c;
        }

        static float RunOverHash(int x, int y, int z)
        {
            uint n = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
            n ^= n >> 13; n *= 0x5bd1e995u; n ^= n >> 15; n *= 0x27d4eb2du; n ^= n >> 13;
            return (n & 0xffffffu) / 16777215f;
        }
        static float RunOverNoise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float a = p.x - x, b = p.y - y, c = p.z - z;
            a = a * a * (3f - 2f * a); b = b * b * (3f - 2f * b); c = c * c * (3f - 2f * c);
            float r = 0f;
            for (int i = 0; i < 8; i++)
                r += RunOverHash(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2)) * ((i & 1) == 0 ? 1f - a : a) * ((i & 2) == 0 ? 1f - b : b) * ((i & 4) == 0 ? 1f - c : c);
            return r;
        }

        /// <summary>Where a point of the bark takes the tiling sheet from: CTSplitFolded's and LoadMergedVariant's own rule.</summary>
        static Vector2 LimbUv(Vector3 p, Vector3 fn) =>
            Mathf.Abs(fn.y) > 0.7f ? new Vector2(p.x / 0.6f, p.z / 2.4f)
            : Mathf.Abs(fn.x) > Mathf.Abs(fn.z) ? new Vector2(p.z / 0.6f, p.y / 2.4f) : new Vector2(p.x / 0.6f, p.y / 2.4f);

        static bool WriteRunOver(MeshForest.Variant v, int limbSlot, string scanPath, string limbPath, Color tint, Matrix4x4 to, string dst)
        {
            // THE CUT: every edge between a scanned and a folded triangle, on all three levels (each level's cut lies a little elsewhere,
            // and one picture serves them all). The vertices are apart there: matched by place.
            var cutA = new List<Vector3>(); var cutB = new List<Vector3>();
            var tris = new List<(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)>();
            var seen = new HashSet<Mesh>();
            for (int l = 0; l < 3; l++)
            {
                var m = v.lods[l];
                if (m == null || !seen.Add(m) || limbSlot >= m.subMeshCount) continue;
                var uv = ReadUV(m);
                if (uv == null || !TreeKit.Read(m, limbSlot, out var lv, out var lt) || lt.Length == 0) continue;
                Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 1000f);
                var edges = new HashSet<(Vector3Int, Vector3Int)>();
                for (int q = 0; q + 2 < lt.Length; q += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        var a = Key(to.MultiplyPoint3x4(lv[lt[q + k]])); var b = Key(to.MultiplyPoint3x4(lv[lt[q + (k + 1) % 3]]));
                        edges.Add((a, b)); edges.Add((b, a));
                    }
                bool first = tris.Count == 0;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    if (s == limbSlot || v.leafSub != null && s < v.leafSub.Length && v.leafSub[s]) continue;
                    if (!TreeKit.Read(m, s, out var vv, out var tt)) continue;
                    for (int q = 0; q + 2 < tt.Length; q += 3)
                    {
                        Vector3 a = to.MultiplyPoint3x4(vv[tt[q]]), b = to.MultiplyPoint3x4(vv[tt[q + 1]]), c = to.MultiplyPoint3x4(vv[tt[q + 2]]);
                        if (first) tris.Add((a, b, c, uv[tt[q]], uv[tt[q + 1]], uv[tt[q + 2]]));
                        if (edges.Contains((Key(a), Key(b)))) { cutA.Add(a); cutB.Add(b); }
                        if (edges.Contains((Key(b), Key(c)))) { cutA.Add(b); cutB.Add(c); }
                        if (edges.Contains((Key(c), Key(a)))) { cutA.Add(c); cutB.Add(a); }
                    }
                }
            }
            string name = Path.GetFileNameWithoutExtension(scanPath);
            if (cutA.Count == 0) { Log($"WARN: bark run-over: {name}: no cut found between the scan and the tiling bark - left as it is"); return false; }
            var scan = RunOverRead(scanPath, 2048, out int W, out int H);
            var limb = RunOverRead(limbPath, 1024, out int LW, out int LH);
            if (scan == null || limb == null) return false;

            Color Limb(Vector2 uv)
            {
                float x = uv.x * LW - 0.5f, y = uv.y * LH - 0.5f; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y); float fx = x - x0, fy = y - y0;
                int X(int i) => ((i % LW) + LW) % LW; int Y(int i) => ((i % LH) + LH) % LH;
                var c = Color.Lerp(Color.Lerp(limb[Y(y0) * LW + X(x0)], limb[Y(y0) * LW + X(x0 + 1)], fx), Color.Lerp(limb[Y(y0 + 1) * LW + X(x0)], limb[Y(y0 + 1) * LW + X(x0 + 1)], fx), fy);
                return new Color(Mathf.Clamp01(c.r * tint.r), Mathf.Clamp01(c.g * tint.g), Mathf.Clamp01(c.b * tint.b), 1f);
            }
            var reach = new float[cutA.Count];
            for (int k = 0; k < reach.Length; k++) reach[k] = Mathf.Lerp(RunOverFootM, RunOverM, Mathf.InverseLerp(1.5f, 4f, (cutA[k].y + cutB[k].y) * 0.5f));
            var lo = cutA[0]; var hi = cutA[0];
            foreach (var p in cutA) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            foreach (var p in cutB) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            lo -= Vector3.one * RunOverM; hi += Vector3.one * RunOverM;

            var state = new byte[W * H];   // 1 = bark, 2 = bark with some of the tiling sheet in it
            long mixed = 0; double share = 0;
            foreach (var t in tris)
            {
                Vector2 A = new Vector2(t.ua.x * W - 0.5f, t.ua.y * H - 0.5f), B = new Vector2(t.ub.x * W - 0.5f, t.ub.y * H - 0.5f), C = new Vector2(t.uc.x * W - 0.5f, t.uc.y * H - 0.5f);
                float den = (B.y - C.y) * (A.x - C.x) + (C.x - B.x) * (A.y - C.y);
                if (Mathf.Abs(den) < 1e-6f) continue;
                var tl = Vector3.Min(t.a, Vector3.Min(t.b, t.c)); var th = Vector3.Max(t.a, Vector3.Max(t.b, t.c));
                bool near = th.x >= lo.x && th.y >= lo.y && th.z >= lo.z && tl.x <= hi.x && tl.y <= hi.y && tl.z <= hi.z;
                var fn = Vector3.Cross(t.b - t.a, t.c - t.a).normalized;
                int x0 = Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x))), x1 = Mathf.CeilToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x)));
                int y0 = Mathf.FloorToInt(Mathf.Min(A.y, Mathf.Min(B.y, C.y))), y1 = Mathf.CeilToInt(Mathf.Max(A.y, Mathf.Max(B.y, C.y)));
                if (x1 - x0 > W || y1 - y0 > H) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float a = ((B.y - C.y) * (x - C.x) + (C.x - B.x) * (y - C.y)) / den, b = ((C.y - A.y) * (x - C.x) + (A.x - C.x) * (y - C.y)) / den, c = 1f - a - b;
                        if (a < -0.001f || b < -0.001f || c < -0.001f) continue;
                        int o = ((y % H) + H) % H * W + ((x % W) + W) % W;
                        if (state[o] == 0) state[o] = 1;
                        if (!near || state[o] == 2) continue;
                        var p = t.a * a + t.b * b + t.c * c;
                        float d2 = RunOverM * RunOverM, r2 = 1f;   // the nearest cut, and the nearest by its own reach
                        for (int k = 0; k < cutA.Count; k++)
                        {
                            Vector3 e = cutB[k] - cutA[k], f = p - cutA[k];
                            float s = Mathf.Clamp01(Vector3.Dot(e, f) / Mathf.Max(e.sqrMagnitude, 1e-9f)), dd = (f - e * s).sqrMagnitude;
                            if (dd < d2) d2 = dd;
                            dd /= reach[k] * reach[k]; if (dd < r2) r2 = dd;
                        }
                        if (r2 >= 1f) continue;
                        float d = Mathf.Sqrt(d2);
                        // patches three times as long as wide, as bark comes off; the noise is drawn out to the whole of 0..1, so that the
                        // edge wanders over the whole reach (a mean of three noises alone hardly leaves 0.5: a level edge, only lower)
                        // the two coarse ones lie aslant, one each way: level, the noise's own cells end a patch in a level line (seen at Lake Lure)
                        var q = new Vector3(p.x + p.y * 0.10f, p.y * 0.3f + p.x * 0.35f + p.z * 0.20f, p.z - p.y * 0.08f);
                        var r = new Vector3(p.x - p.y * 0.12f, p.y * 0.3f - p.x * 0.40f - p.z * 0.25f, p.z + p.y * 0.10f);
                        float n = RunOverNoise(q * 4.5f) * 0.5f + RunOverNoise(r * 12.2f + Vector3.one * 17f) * 0.3f + RunOverNoise(p * 21f + Vector3.one * 41f) * 0.2f;
                        n = Mathf.Clamp01((n - 0.5f) * 3f + 0.5f);
                        float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.58f, 1f - Mathf.Sqrt(r2) + (n - 0.5f) * 0.84f));
                        w = Mathf.Max(w, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.16f, d)));   // at the cut itself all of it is the tiling bark
                        if (w <= 0.002f) continue;
                        scan[o] = Color.Lerp(scan[o], Limb(LimbUv(p, fn)), w);
                        state[o] = 2; mixed++; share += w;
                    }
            }
            // the sheet's empty rim beside what was changed (the smaller mips read it): eight texels of its neighbours' colour
            for (int pass = 0; pass < 8; pass++)
            {
                var add = new List<(int, Color)>();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int o = y * W + x; if (state[o] != 0) continue;
                        float r = 0f, g = 0f, bl = 0f; int cnt = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            int xx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), yy = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                            if (xx < 0 || yy < 0 || xx >= W || yy >= H || state[yy * W + xx] != 2) continue;
                            var q = scan[yy * W + xx]; r += q.r; g += q.g; bl += q.b; cnt++;
                        }
                        if (cnt > 0) add.Add((o, new Color(r / cnt, g / cnt, bl / cnt, 1f)));
                    }
                foreach (var (o, c) in add) { scan[o] = c; state[o] = 2; }
            }
            var outT = new Texture2D(W, H, TextureFormat.RGB24, false);
            outT.SetPixels(scan); outT.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.WriteAllBytes(dst, outT.EncodeToPNG());
            Object.DestroyImmediate(outT);
            Log($"Bark run-over: {name}: cut of {cutA.Count} edges at {lo.y + RunOverM:0.0} to {hi.y - RunOverM:0.0} m, {mixed} of {(long)W * H} texels mixed ({share / System.Math.Max(1, mixed):0.00} on average) -> {dst} ({W} x {H})");
            return true;
        }
    }
}

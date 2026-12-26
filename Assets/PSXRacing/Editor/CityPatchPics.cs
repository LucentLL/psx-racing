using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PATCH-7: PICTURES OF THE CITY'S OWN MESHES WITHOUT A CAMERA: the tiles CityMeshes.Build makes (ground, roads, kerbs, barriers, drawn
    /// curbs) with their own textures, drawn by a small software rasteriser - so the no-Unity city program (tools\citysim) can show a
    /// junction OFF and ON in seconds. Geometry and paint are the game's; light is flat, no trees, no buildings, no HD tier: for LOOKING at
    /// the road's shape between Unity runs, never the owner's picture. PSXRacing.EditorTools.CityPatchPics.Run
    ///   P7P_DIR out; P7P_NODES comma list (a node, or a place x:z, x:z:metres wide: from above only); P7P_TOPM how wide the view from above (96 m); P7P_EYES=0 no driver's eyes; P7P_PLAN the patch plan; P7P_STATES off,on; P7P_EYE metres out of the driver's eye (22); P7P_TILES a build's CityTiles folder: its baked tiles are drawn, nothing is built.
    /// Out: n(node)_(off|on)_top.ppm (96 x 54 m, 6 cm a pixel, north up) and _eye(k).ppm (1.15 m up, in the inbound lane of arm k).
    /// </summary>
    public static class CityPatchPics
    {
        sealed class Tex { public int w, h; public List<Color32[]> mip = new List<Color32[]>(); }
        struct Tr { public Vector3 a, b, c; public Vector2 ua, ub, uc; public Tex tex; public Color32 flat; public float tpm; public string nm; }
        static readonly Dictionary<object, Tex> texOf = new Dictionary<object, Tex>();
        static Tex TexOf(Material m)
        {
            var t = m != null && m.HasProperty("_MainTex") ? m.mainTexture as Texture2D : null; if (t == null) return null;
            if (texOf.TryGetValue(t, out var x)) return x;
            try
            {
                Color32[] px = null; try { px = t.GetPixels32(); } catch { }
                if (px == null || px.Length == 0)
                {
                    var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(t, rt); var prev = RenderTexture.active; RenderTexture.active = rt;
                    var cpu = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false); cpu.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); cpu.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); px = cpu.GetPixels32();
                }
                x = new Tex { w = t.width, h = t.height }; x.mip.Add(px); int w = t.width, h = t.height;
                while (w > 1 || h > 1)
                {
                    int w2 = Mathf.Max(1, w / 2), h2 = Mathf.Max(1, h / 2); var s = x.mip[x.mip.Count - 1]; var d = new Color32[w2 * h2];
                    for (int y = 0; y < h2; y++) for (int q = 0; q < w2; q++)
                        {
                            int x0 = Mathf.Min(w - 1, q * 2), x1 = Mathf.Min(w - 1, q * 2 + 1), y0 = Mathf.Min(h - 1, y * 2), y1 = Mathf.Min(h - 1, y * 2 + 1); var a = s[y0 * w + x0]; var b = s[y0 * w + x1]; var c = s[y1 * w + x0]; var e = s[y1 * w + x1];
                            d[y * w2 + q] = new Color32((byte)((a.r + b.r + c.r + e.r) / 4), (byte)((a.g + b.g + c.g + e.g) / 4), (byte)((a.b + b.b + c.b + e.b) / 4), 255);
                        }
                    x.mip.Add(d); w = w2; h = h2;
                }
            }
            catch (Exception ex) { Debug.LogWarning("[P7P] texture " + t.name + ": " + ex.Message); x = null; }
            texOf[t] = x; return x;
        }
        static readonly List<Vector2> atPts = new List<Vector2>(); static readonly List<(int k, float y, string who)> atWho = new List<(int, float, string)>();
        /// <summary>P7P_FROM=150,60 : how far before the line the driver sits, metres (35 and 12 as in the picture job); far enough back is the middle of the block.</summary>
        static float[] EyesFrom()
        {
            var l = new List<float>();
            foreach (var t in (Environment.GetEnvironmentVariable("P7P_FROM") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) l.Add(float.Parse(t, System.Globalization.CultureInfo.InvariantCulture));
            return l.Count > 0 ? l.ToArray() : new[] { 35f, 12f };
        }
        /// <summary>P7P_AT: who laid a triangle over one of the points (the builder's call chain).</summary>
        static void AtHook(object bucket, List<int> tl, int t0)
        {
            var v = CityMeshes.ProvVerts(bucket); if (v == null || tl == null) return; var o = CityMeshes.ProvTileOrigin; string who = null;
            for (int i = t0; i + 2 < tl.Count; i += 3)
            {
                if (tl[i] >= v.Count || tl[i + 1] >= v.Count || tl[i + 2] >= v.Count) continue; var a = v[tl[i]] + o; var b = v[tl[i + 1]] + o; var c = v[tl[i + 2]] + o;
                for (int k = 0; k < atPts.Count; k++)
                {
                    var p = atPts[k]; float den = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    if (atWall > 0f && Mathf.Abs(den) < 0.4f * Vector3.Cross(b - a, c - a).magnitude && WallDist(a, b, c, p) < atWall)
                    { if (who == null) who = Caller(); atWho.Add((k, Mathf.Max(a.y, Mathf.Max(b.y, c.y)), string.Format(CultureInfo.InvariantCulture, "WALL {0:0.00} m deep ({1:0.00},{2:0.00})-({3:0.00},{4:0.00})-({5:0.00},{6:0.00}) ", Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y)), a.x - p.x, a.z - p.y, b.x - p.x, b.z - p.y, c.x - p.x, c.z - p.y) + who)); continue; }
                    if (Mathf.Abs(den) < 1e-9f) continue; float wb = ((p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.y - a.z)) / den, wc = ((b.x - a.x) * (p.y - a.z) - (p.x - a.x) * (b.z - a.z)) / den; if (wb < 0f || wc < 0f || wb + wc > 1f) continue;
                    if (who == null) who = Caller();
                    atWho.Add((k, a.y + wb * (b.y - a.y) + wc * (c.y - a.y), who));
                }
            }
        }
        static float atWall = 0f;   // (P7P_WALL: metres round the point within which standing faces are named too)
        static float WallDist(Vector3 a, Vector3 b, Vector3 c, Vector2 p)
        {
            float D(Vector3 u, Vector3 v) { var A = new Vector2(u.x, u.z); var d = new Vector2(v.x, v.z) - A; float l = d.sqrMagnitude; float t = l > 1e-9f ? Mathf.Clamp01(Vector2.Dot(p - A, d) / l) : 0f; return (A + d * t - p).magnitude; }
            return Mathf.Min(D(a, b), Mathf.Min(D(b, c), D(c, a)));
        }
        static string Caller() { var st = new System.Diagnostics.StackTrace(1, false); var sb = new StringBuilder(); int got = 0; for (int f = 0; f < st.FrameCount && got < 7; f++) { var m = st.GetFrame(f).GetMethod(); string tn = m?.DeclaringType?.Name ?? ""; if (tn == "Bucket" || tn == "CityPatchPics") continue; sb.Append(m?.Name ?? "?").Append(" < "); got++; } return sb.ToString(); }
        static void Take(List<Tr> into, Mesh m, int sub, Vector3 o, Tex tex, Color32 flat, string nm = "")
        {
            var v = m.vertices; var uv = m.uv; bool hu = uv != null && uv.Length == v.Length; var t = m.GetTriangles(sub);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var r = new Tr { a = v[t[i]] + o, b = v[t[i + 1]] + o, c = v[t[i + 2]] + o, tex = hu ? tex : null, flat = flat, nm = nm };
                if (r.tex != null)
                {
                    r.ua = uv[t[i]]; r.ub = uv[t[i + 1]]; r.uc = uv[t[i + 2]]; float aw = Vector3.Cross(r.b - r.a, r.c - r.a).magnitude, at = Mathf.Abs((r.ub.x - r.ua.x) * (r.uc.y - r.ua.y) - (r.uc.x - r.ua.x) * (r.ub.y - r.ua.y)) * tex.w * tex.h;
                    r.tpm = aw > 1e-6f ? Mathf.Sqrt(at / aw) : 0f;
                }
                into.Add(r);
            }
        }
        static Color32 Sample(Tex t, float u, float v, float texelsPerPixel)
        {
            int k = texelsPerPixel > 1f ? Mathf.Min(t.mip.Count - 1, Mathf.FloorToInt(Mathf.Log(texelsPerPixel, 2f))) : 0; int w = Mathf.Max(1, t.w >> k), h = Mathf.Max(1, t.h >> k);
            int x = Mathf.FloorToInt((u - Mathf.Floor(u)) * w), y = Mathf.FloorToInt((v - Mathf.Floor(v)) * h); return t.mip[k][Mathf.Clamp(y, 0, h - 1) * w + Mathf.Clamp(x, 0, w - 1)];
        }
        static void Save(string f, Color32[] px, int W, int H)
        {
            var b = new byte[W * H * 3]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { var c = px[(H - 1 - y) * W + x]; int i = (y * W + x) * 3; b[i] = c.r; b[i + 1] = c.g; b[i + 2] = c.b; }
            using (var s = File.Create(f)) { var h = Encoding.ASCII.GetBytes("P6\n" + W + " " + H + "\n255\n"); s.Write(h, 0, h.Length); s.Write(b, 0, b.Length); }
        }
        static Color32 Lit(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 255);

        static void Top(List<Tr> T, Vector2 c, float mpp, int W, int H, string f)
        {
            var px = new Color32[W * H]; var z = new float[W * H]; for (int i = 0; i < z.Length; i++) { z[i] = -1e9f; px[i] = new Color32(255, 0, 255, 255); }
            foreach (var t in T)
            {
                var n = Vector3.Cross(t.b - t.a, t.c - t.a); if (n.y <= 0f) continue; float k = 0.72f + 0.28f * n.normalized.y;
                float ax = (t.a.x - c.x) / mpp + W * 0.5f, ay = (t.a.z - c.y) / mpp + H * 0.5f, bx = (t.b.x - c.x) / mpp + W * 0.5f, by = (t.b.z - c.y) / mpp + H * 0.5f, cx = (t.c.x - c.x) / mpp + W * 0.5f, cy = (t.c.z - c.y) / mpp + H * 0.5f;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)))), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy)))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))));
                float den = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Mathf.Abs(den) < 1e-6f) continue;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        float pxx = x + 0.5f, pyy = y + 0.5f; float wb = ((pxx - ax) * (cy - ay) - (cx - ax) * (pyy - ay)) / den, wc = ((bx - ax) * (pyy - ay) - (pxx - ax) * (by - ay)) / den, wa = 1f - wb - wc;
                        if (wa < -1e-5f || wb < -1e-5f || wc < -1e-5f) continue; float h = wa * t.a.y + wb * t.b.y + wc * t.c.y; int i = y * W + x; if (h <= z[i]) continue; z[i] = h;
                        px[i] = Lit(t.tex != null ? Sample(t.tex, wa * t.ua.x + wb * t.ub.x + wc * t.uc.x, wa * t.ua.y + wb * t.ub.y + wc * t.uc.y, t.tpm * mpp) : t.flat, k);
                    }
            }
            Save(f, px, W, H);
        }
        struct CV { public Vector3 p; public Vector2 uv; }
        static void Eye(List<Tr> T, Vector3 eye, Vector3 look, float fov, int W, int H, string f)
        {
            var px = new Color32[W * H]; var z = new float[W * H]; for (int i = 0; i < z.Length; i++) { z[i] = 0f; px[i] = new Color32(184, 199, 219, 255); }
            var fw = (look - eye).normalized; var rt = Vector3.Cross(Vector3.up, fw).normalized; var up = Vector3.Cross(fw, rt); float foc = H * 0.5f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var poly = new List<CV>(4); var tmp = new List<CV>(5); bool hair = Environment.GetEnvironmentVariable("P7P_HAIR") != "0"; var own = hair ? new int[W * H] : null; int ti = -1;
            foreach (var t in T)
            {
                ti++;
                var n = Vector3.Cross(t.b - t.a, t.c - t.a); if (Vector3.Dot(n, eye - t.a) <= 0f) continue; float k = 0.66f + 0.34f * Mathf.Abs(n.normalized.y);
                Vector3 V(Vector3 p) { var d = p - eye; return new Vector3(Vector3.Dot(d, rt), Vector3.Dot(d, up), Vector3.Dot(d, fw)); }
                poly.Clear(); poly.Add(new CV { p = V(t.a), uv = t.ua }); poly.Add(new CV { p = V(t.b), uv = t.ub }); poly.Add(new CV { p = V(t.c), uv = t.uc });
                const float near = 0.3f; if (poly[0].p.z < near && poly[1].p.z < near && poly[2].p.z < near) continue; if (poly[0].p.z > 140f && poly[1].p.z > 140f && poly[2].p.z > 140f) continue;
                tmp.Clear(); for (int i = 0; i < 3; i++) { var u = poly[i]; var w = poly[(i + 1) % 3]; if (u.p.z >= near) tmp.Add(u); if ((u.p.z >= near) != (w.p.z >= near)) { float q = (near - u.p.z) / (w.p.z - u.p.z); tmp.Add(new CV { p = Vector3.Lerp(u.p, w.p, q), uv = Vector2.Lerp(u.uv, w.uv, q) }); } }
                for (int s = 1; s + 1 < tmp.Count; s++)
                {
                    var A = tmp[0]; var B = tmp[s]; var C = tmp[s + 1];
                    float ax = W * 0.5f + foc * A.p.x / A.p.z, ay = H * 0.5f + foc * A.p.y / A.p.z, bx = W * 0.5f + foc * B.p.x / B.p.z, by = H * 0.5f + foc * B.p.y / B.p.z, cx = W * 0.5f + foc * C.p.x / C.p.z, cy = H * 0.5f + foc * C.p.y / C.p.z;
                    float den = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Mathf.Abs(den) < 1e-6f) continue;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)))), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy)))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))));
                    float ia = 1f / A.p.z, ib = 1f / B.p.z, ic = 1f / C.p.z;
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                        {
                            float pxx = x + 0.5f, pyy = y + 0.5f; float wb = ((pxx - ax) * (cy - ay) - (cx - ax) * (pyy - ay)) / den, wc = ((bx - ax) * (pyy - ay) - (pxx - ax) * (by - ay)) / den, wa = 1f - wb - wc;
                            if (wa < 0f || wb < 0f || wc < 0f) continue; float iz = wa * ia + wb * ib + wc * ic; int i = y * W + x; if (iz <= z[i]) continue; z[i] = iz; if (hair) own[i] = ti;
                            Color32 col = t.flat;
                            if (t.tex != null) { float uu = (wa * ia * A.uv.x + wb * ib * B.uv.x + wc * ic * C.uv.x) / iz, vv = (wa * ia * A.uv.y + wb * ib * B.uv.y + wc * ic * C.uv.y) / iz; col = Sample(t.tex, uu, vv, t.tpm / (iz * foc) * 1.6f); }
                            px[i] = Lit(col, k);
                        }
                }
            }
            if (hair)
            {
                // A HAIR: sky seen through a crack, up to three pixels high, between two surfaces within 60 m (n1403's line in the grass, 12-23). One line per run of such pixels.
                Vector3 At(int x, int y) { float d = 1f / z[y * W + x]; return eye + fw * d + rt * ((x + 0.5f - W * 0.5f) * d / foc) + up * ((y + 0.5f - H * 0.5f) * d / foc); }
                var runs = new Dictionary<(int, int), (int n, Vector3 p, string who, int x, int y)>();
                for (int x = 0; x < W; x++) for (int y = 1; y + 1 < H; y++)
                    {
                        if (z[y * W + x] > 0f || z[(y - 1) * W + x] <= 0f) continue; int y1 = y; while (y1 < H && z[y1 * W + x] <= 0f) y1++; if (y1 >= H || y1 - y > 3) { y = y1; continue; }
                        var a = At(x, y - 1); var b = At(x, y1); if ((a - eye).magnitude > 60f || (b - eye).magnitude > 60f) { y = y1; continue; }
                        var key = (Mathf.FloorToInt(a.x / 4f), Mathf.FloorToInt(a.z / 4f)); runs.TryGetValue(key, out var r); if (r.n == 0) r = (0, a, T[own[(y - 1) * W + x]].nm + " | " + T[own[y1 * W + x]].nm + string.Format(CultureInfo.InvariantCulture, " far y {0:0.000} ({1:0.0},{2:0.0})", b.y, b.x, b.z), x, H - 1 - y); r.n++; runs[key] = r; y = y1;
                    }
                foreach (var r in runs.Values) HairLog.AppendLine(string.Format(CultureInfo.InvariantCulture, "HAIR {0} {1} px at {2},{3}: {4:0.00},{5:0.00} y {6:0.000} {7}", Path.GetFileNameWithoutExtension(f), r.n, r.x, r.y, r.p.x, r.p.z, r.p.y, r.who));
            }
            Save(f, px, W, H);
        }
        static readonly StringBuilder HairLog = new StringBuilder();

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("P7P_DIR") ?? "p7p"; Directory.CreateDirectory(dir); var log = new StringBuilder(); var inv = CultureInfo.InvariantCulture; int code = 0;
            try
            {
                string pf = Environment.GetEnvironmentVariable("P7P_PLAN"); if (!string.IsNullOrEmpty(pf)) CityMeshes.SpPlanSet(File.ReadAllBytes(pf));
                float back = float.TryParse(Environment.GetEnvironmentVariable("P7P_EYE"), NumberStyles.Float, inv, out float bk) ? bk : 22f;
                var map = CityMap.Get(); var go = new GameObject("~p7p"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var kit = CityKit.Get(); var none = new Dictionary<long, List<CityBuildings.B>>();
                string tilesDir = Environment.GetEnvironmentVariable("P7P_TILES"); if (string.IsNullOrEmpty(tilesDir)) tilesDir = null;   // (LANES 12-25) what the player has, not what this code would build
                Material Mat(int slot) => kit != null && kit.slots != null && slot >= 0 && slot < kit.slots.Length ? kit.slots[slot] : null;
                // P7P_NOSES=<file>: every median row at the patched junctions, as the medians' builder reads it (P7P_PART=k/n: a share of the tiles)
                string nf = Environment.GetEnvironmentVariable("P7P_NOSES");
                if (!string.IsNullOrEmpty(nf))
                {
                    CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); var kn = (Environment.GetEnvironmentVariable("P7P_PART") ?? "0/1").Split('/'); int pk = int.Parse(kn[0], inv), pn = int.Parse(kn[1], inv); float T = CityMeshes.TileSize;
                    using (var w = new StreamWriter(nf))
                    {
                        CityMeshes.MsTrace = s => w.WriteLine(s); var tiles = CityMeshes.SpNoseTiles(map); Debug.Log($"[P7P] {tiles.Count} tiles with medians at patched junctions");
                        for (int i = tiles.Count * pk / pn; i < tiles.Count * (pk + 1) / pn; i++) { var lo = new Vector2(tiles[i].x * T, tiles[i].y * T); w.WriteLine(string.Format(inv, "TILE {0} {1}", tiles[i].x, tiles[i].y)); CityMeshes.MsSolveForTools(map, trims, lo, lo + Vector2.one * T); }
                        CityMeshes.MsTrace = null;
                    }
                }
                // P7P_MSTRACE=<file>: every median station of the tiles drawn below, as the medians' builder reads it
                string mt = Environment.GetEnvironmentVariable("P7P_MSTRACE"); if (!string.IsNullOrEmpty(mt)) { var mw = new StreamWriter(mt) { AutoFlush = true }; CityMeshes.MsTrace = q => { lock (mw) mw.WriteLine(q); }; CityMeshes.SpSwingTrace = new StringBuilder(); }
                foreach (var stS in (Environment.GetEnvironmentVariable("P7P_STATES") ?? "off,on").Split(','))
                {
                    bool on = stS.Trim() == "on"; CityMeshes.SurveyPatchOn = on; CityMeshes.OnePaveReset(); var cache = new Dictionary<long, List<Tr>>();
                    List<Tr> Tile(int tx, int tz)
                    {
                        long key = ((long)tx << 32) ^ (uint)tz; if (cache.TryGetValue(key, out var l)) return l; l = new List<Tr>(); if (atPts.Count > 0) CityMeshes.ProvHook = AtHook; var tm = tilesDir != null ? CityTileCache.Apply(CityTileCache.Read(tilesDir, tx, tz, false)) : CityMeshes.Build(map, trims, none, tx, tz); CityMeshes.ProvHook = null;
                        if (tm != null)
                        {
                            if (tm.ground != null) for (int s = 0; s < tm.ground.subMeshCount && s < tm.groundSlots.Length; s++) Take(l, tm.ground, s, tm.origin, TexOf(Mat((int)tm.groundSlots[s])), tm.groundSlots[s] == CityMeshes.Slot.Ground ? new Color32(92, 112, 60, 255) : new Color32(150, 145, 130, 255), "ground " + tm.groundSlots[s]);
                            if (tm.roads != null && Environment.GetEnvironmentVariable("P7P_ROADDUMP") == "1") { var rv = tm.roads.vertices; using (var bw = new BinaryWriter(File.Create(Path.Combine(dir, $"rd{tx}_{tz}.f32")))) for (int s = 0; s < tm.roads.subMeshCount; s++) foreach (int vi in tm.roads.GetTriangles(s)) { var w = rv[vi] + tm.origin; bw.Write(w.x); bw.Write(w.y); bw.Write(w.z); } using (var bs = new BinaryWriter(File.Create(Path.Combine(dir, $"rs{tx}_{tz}.i32")))) for (int s = 0; s < tm.roads.subMeshCount; s++) for (int q = 0; q < (int)tm.roads.GetIndexCount(s) / 3; q++) bs.Write((int)tm.roadSlots[s]); }   // (LANES 145) P7P_ROADDUMP=1: the road mesh of every tile drawn, nine floats a triangle
                            if (tm.roads != null) for (int s = 0; s < tm.roads.subMeshCount && s < tm.roadSlots.Length; s++) Take(l, tm.roads, s, tm.origin, TexOf(Mat((int)tm.roadSlots[s])), new Color32(60, 60, 60, 255), "road " + tm.roadSlots[s]);
                            void Flat(Mesh m, Color32 c, string nm = "other") { if (m != null) for (int s = 0; s < m.subMeshCount; s++) Take(l, m, s, tm.origin, null, c, nm); }
                            var st9 = CitySignals.Build(map, trims, none, tm, null, tx, tz); var fu = st9.mesh; if (Environment.GetEnvironmentVariable("P7P_ROADDUMP") == "1") { var pl = new List<string>(); foreach (var p9 in st9.poles) pl.Add(FormattableString.Invariant($"pole {p9.foot.x:0.00} {p9.foot.z:0.00} {p9.top - p9.foot.y:0.0}")); foreach (var h9 in st9.heads) pl.Add(FormattableString.Invariant($"head {h9.pos.x:0.00} {h9.pos.z:0.00} {h9.face.x:0.00} {h9.face.y:0.00} {h9.group}")); File.WriteAllLines(Path.Combine(dir, $"signals{tx}_{tz}.txt"), pl); }
                            if (fu != null) { var fv = fu.vertices; var fc = fu.colors32; var ft = fu.triangles; for (int i = 0; i + 2 < ft.Length; i += 3) if (CitySignals.IsPaint(fc[ft[i]])) l.Add(new Tr { a = fv[ft[i]] + tm.origin, b = fv[ft[i + 1]] + tm.origin, c = fv[ft[i + 2]] + tm.origin, flat = new Color32(225, 225, 222, 255), nm = "junction paint" }); if (Environment.GetEnvironmentVariable("P7P_BACK") == "1") for (int i = l.Count - 1; i >= 0; i--) { var t = l[i]; if (t.nm != "junction paint" || Vector3.Cross(t.b - t.a, t.c - t.a).y >= 0f) continue; l.Add(new Tr { a = t.a, b = t.c, c = t.b, flat = new Color32(255, 60, 60, 255), nm = "paint upside down" }); } }
                            Flat(tm.kerbs, new Color32(186, 182, 172, 255), "kerb"); Flat(tm.barriers, new Color32(160, 160, 155, 255)); Flat(tm.structure, new Color32(172, 168, 158, 255)); Flat(tm.banks, new Color32(120, 104, 80, 255));
                        }
                        cache[key] = l; return l;
                    }
                    // P7P_THRU=n,n : why the old builder carries a road's lines past a node, or does not
                    foreach (var tn in (Environment.GetEnvironmentVariable("P7P_THRU") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { var pn = map.nodes[int.Parse(tn)]; Tile(Mathf.FloorToInt(pn.x / CityMeshes.TileSize), Mathf.FloorToInt(pn.y / CityMeshes.TileSize)); log.AppendLine("THRU n" + tn + " " + CityMeshes.ThroughWhy(map, trims, int.Parse(tn))); }
                    CityMeshes.PanTell = Environment.GetEnvironmentVariable("P7P_PAN") == "1" ? s => log.AppendLine(s) : (Action<string>)null;   // P7P_PAN=1: where the gutter pan is not laid
                    // P7P_MARKS=e,e : a road's lines, its width along it and every mark on it
                    foreach (var te in (Environment.GetEnvironmentVariable("P7P_MARKS") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var me = map.edges[int.Parse(te)]; var ml = LineModel.LayoutOf(me); var mp = me.PointAt(0.5f * me.length); Tile(Mathf.FloorToInt(mp.x / CityMeshes.TileSize), Mathf.FloorToInt(mp.y / CityMeshes.TileSize)); log.AppendLine($"MARKS e{te} {me.name} {me.length:0.0} m, lanes {me.lanes}, profile {RoadProfiles.All[me.profile].key}, bridge {me.bridge}, trims {trims.TrimAt(me, me.a):0.0} {trims.TrimAt(me, me.b):0.0}, " + (ml == null ? "no lines" : "lines " + string.Join(" ", ml.m.Select((m, i) => m.ToString("0.00") + "k" + ml.kind[i]))));
                        var tl = new List<LineModel.LineAt>(); for (int i = 0; i <= 8; i++) { float s = me.length * i / 8f; LineModel.Extents(me, s, out float xm, out float xp); LineModel.LinesAt(me, s, tl); log.AppendLine($"  s {s:0.0}: {xm:0.00} right, {xp:0.00} left; lines " + string.Join(" ", tl.Select(l => l.lat.ToString("0.00") + "k" + ml.kind[l.k]))); }
                        var mk = CityMeshes.MarksOf(me.index); if (mk != null) foreach (var m in mk) log.AppendLine($"  {CityMeshes.MarkNames[m.style]} s {m.s0:0.0}..{m.s1:0.0} line {m.k} zone {m.zone} {m.what}");
                    }
                    // P7P_AT=x,z;x,z : what lies there, from the top down (surface, height, the triangle's corners from the point), and a close picture
                    foreach (var at in (Environment.GetEnvironmentVariable("P7P_AT") ?? "").Split(new[] { ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var q = at.Split(','); var p = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); atPts.Clear(); float.TryParse(Environment.GetEnvironmentVariable("P7P_WALL") ?? "0", NumberStyles.Float, inv, out atWall); atWho.Clear(); atPts.Add(p); cache.Clear(); float T = CityMeshes.TileSize; var L = new List<Tr>();
                        for (int tz = Mathf.FloorToInt((p.y - 12f) / T); tz <= Mathf.FloorToInt((p.y + 12f) / T); tz++) for (int tx = Mathf.FloorToInt((p.x - 12f) / T); tx <= Mathf.FloorToInt((p.x + 12f) / T); tx++) L.AddRange(Tile(tx, tz));
                        Top(L, p, 0.012f, 1600, 900, Path.Combine(dir, string.Format(inv, "at_{0:0}_{1:0}.ppm", p.x, p.y))); { var tr = new List<(Vector2 a, Vector2 b)>(); CityRail.TracksNear(p - Vector2.one * 8f, p + Vector2.one * 8f, tr); float bd = 99f; foreach (var t in tr) { var ab = t.b - t.a; float u = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - t.a, ab) / ab.sqrMagnitude) : 0f; bd = Mathf.Min(bd, (t.a + ab * u - p).magnitude); } CityRail.NetReady(map, trims, none); log.AppendLine(string.Format(inv, "TRACK {0:0.0},{1:0.0}\t{2:0.0}\tstone {3:0.000}", p.x, p.y, bd, CityRail.StoneNear(p, 4f))); } var hit = new List<(float y, string s)>();
                        foreach (var t in L)
                        {
                            float den = (t.b.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (t.b.z - t.a.z); if (Mathf.Abs(den) < 1e-9f) continue; float wb = ((p.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (p.y - t.a.z)) / den, wc = ((t.b.x - t.a.x) * (p.y - t.a.z) - (p.x - t.a.x) * (t.b.z - t.a.z)) / den, wa = 1f - wb - wc;
                            if (wa < 0f || wb < 0f || wc < 0f) continue; float y = wa * t.a.y + wb * t.b.y + wc * t.c.y; hit.Add((y, string.Format(inv, "{0} {1} y {2:0.000} [({3:0.00},{4:0.00}) ({5:0.00},{6:0.00}) ({7:0.00},{8:0.00})] uv ({9:0.0000},{10:0.000}) ({11:0.0000},{12:0.000}) ({13:0.0000},{14:0.000})", t.nm, den < 0f ? "up" : "down", y, t.a.x - p.x, t.a.z - p.y, t.b.x - p.x, t.b.z - p.y, t.c.x - p.x, t.c.z - p.y, t.ua.x, t.ua.y, t.ub.x, t.ub.y, t.uc.x, t.uc.y)));
                        }
                        hit.Sort((x, y) => y.y.CompareTo(x.y)); log.AppendLine(string.Format(inv, "AT {0:0.0},{1:0.0}", p.x, p.y));
                        // the slivers of the road's sheets round it: over 0.5 m long, under 4.5 cm wide
                        foreach (var t in L)
                        {
                            if (!t.nm.StartsWith("road")) continue; var ma = new Vector2(t.a.x, t.a.z) - p; var mb = new Vector2(t.b.x, t.b.z) - p; var mc = new Vector2(t.c.x, t.c.z) - p; if (((ma + mb + mc) / 3f).magnitude > 6f) continue;
                            float ll = Mathf.Max((mb - ma).magnitude, Mathf.Max((mc - mb).magnitude, (ma - mc).magnitude)), cr = (mb.x - ma.x) * (mc.y - ma.y) - (mc.x - ma.x) * (mb.y - ma.y); if (ll < 0.5f || Mathf.Abs(cr) / ll > 0.045f || Mathf.Abs(cr) / ll < 0.001f) continue;
                            log.AppendLine(string.Format(inv, "  sliver {0} {1:0.000} m wide [({2:0.000},{3:0.000}) ({4:0.000},{5:0.000}) ({6:0.000},{7:0.000})] uv ({8:0.0000},{9:0.000}) ({10:0.0000},{11:0.000}) ({12:0.0000},{13:0.000})", t.nm, cr / ll, ma.x, ma.y, mb.x, mb.y, mc.x, mc.y, t.ua.x, t.ua.y, t.ub.x, t.ub.y, t.uc.x, t.uc.y));
                        }
                        if (float.TryParse(Environment.GetEnvironmentVariable("P7P_NEAR"), NumberStyles.Float, inv, out float near)) foreach (var t in L)   // (tools) every road triangle within P7P_NEAR metres
                        {
                            if (!t.nm.StartsWith("road") && Environment.GetEnvironmentVariable("P7P_NEARALL") != "1") continue; var ma = new Vector2(t.a.x, t.a.z) - p; var mb = new Vector2(t.b.x, t.b.z) - p; var mc = new Vector2(t.c.x, t.c.z) - p; if (((ma + mb + mc) / 3f).magnitude > near) continue;
                            log.AppendLine(string.Format(inv, "  near {0} [({1:0.00},{2:0.00}) ({3:0.00},{4:0.00}) ({5:0.00},{6:0.00})] uv ({7:0.0000},{8:0.000}) ({9:0.0000},{10:0.000}) ({11:0.0000},{12:0.000}) y {13:0.000}", t.nm, ma.x, ma.y, mb.x, mb.y, mc.x, mc.y, t.ua.x, t.ua.y, t.ub.x, t.ub.y, t.uc.x, t.uc.y, t.a.y));
                        }
                         foreach (var h in hit) log.AppendLine("  " + h.s); foreach (var w in atWho) log.AppendLine(string.Format(inv, "  laid y {0:0.000} by {1}", w.y, w.who)); atPts.Clear();
                    }
                    // P7P_VIEWS=name:x,z,lx,lz[,h];... : from a place at eye height h (1.15 m) over what lies there toward another (LANES 12-24)
                    // P7P_SEATS=name:edge,s,lane;... : from the driver's seat in a lane of a road, the way it is driven (+ lane: along a to b, - lane: the other way)
                    foreach (var vs in ((Environment.GetEnvironmentVariable("P7P_VIEWS") ?? "") + ";" + (Environment.GetEnvironmentVariable("P7P_SEATS") ?? "")).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int c0 = vs.IndexOf(':'); if (c0 < 0) continue; string vn = vs.Substring(0, c0).Trim(); var vq = vs.Substring(c0 + 1).Split(','); Vector3 eye, look; float T = CityMeshes.TileSize; var L = new List<Tr>();
                        void Around(Vector2 np) { for (int tz = Mathf.FloorToInt((np.y - 110f) / T); tz <= Mathf.FloorToInt((np.y + 110f) / T); tz++) for (int tx = Mathf.FloorToInt((np.x - 110f) / T); tx <= Mathf.FloorToInt((np.x + 110f) / T); tx++) L.AddRange(Tile(tx, tz)); }
                        float Ground(Vector2 p, float over)
                        {
                            float best = float.NaN; foreach (var t in L)
                            {
                                float den = (t.b.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (t.b.z - t.a.z); if (Mathf.Abs(den) < 1e-9f) continue; float wb = ((p.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (p.y - t.a.z)) / den, wc = ((t.b.x - t.a.x) * (p.y - t.a.z) - (p.x - t.a.x) * (t.b.z - t.a.z)) / den, wa = 1f - wb - wc;
                                if (wa < 0f || wb < 0f || wc < 0f) continue; float y = wa * t.a.y + wb * t.b.y + wc * t.c.y; if (y <= over && (float.IsNaN(best) || y > best)) best = y;
                            }
                            return float.IsNaN(best) ? 0f : best;
                        }
                        if (vq.Length >= 4)
                        {
                            var a = new Vector2(float.Parse(vq[0], inv), float.Parse(vq[1], inv)); var b = new Vector2(float.Parse(vq[2], inv), float.Parse(vq[3], inv)); float h = vq.Length > 4 ? float.Parse(vq[4], inv) : 1.15f; Around(a);
                            float ya = Ground(a, 1e6f), yb = Ground(b, ya + 4f); eye = new Vector3(a.x, ya + h, a.y); look = new Vector3(b.x, yb, b.y);
                        }
                        else
                        {
                            var e = map.edges[int.Parse(vq[0], inv)]; float s = float.Parse(vq[1], inv); int lane = int.Parse(vq[2], inv); if (s < 0f) s += e.length; bool fwd = lane > 0; var at = new List<LineModel.LineAt>(16); LineModel.LinesAt(e, s, at); var lay = LineModel.LayoutOf(e); var rs = new List<float>(); float mid = 0f; bool two = false;
                            foreach (var l in at) { rs.Add(-l.lat); byte k = lay.kind[l.k]; if (k == LineModel.KYellow || k == LineModel.KYellowDash) { mid = -l.lat; two = true; } } if (!fwd) for (int q = 0; q < rs.Count; q++) rs[q] = -rs[q]; if (!fwd) mid = -mid; rs.Sort(); if (two) rs.RemoveAll(q => q < mid - 0.05f); int ln = Mathf.Abs(lane);
                            float cen = rs.Count > ln ? 0.5f * (rs[ln - 1] + rs[ln]) : 0f; var d = e.TangentAt(s) * (fwd ? 1f : -1f); var r = new Vector2(d.y, -d.x); var c = e.PointAt(s) + r * cen; Around(c); eye = new Vector3(c.x, e.YAt(s) + 1.2f, c.y); float s2 = fwd ? Mathf.Min(e.length, s + 30f) : Mathf.Max(0f, s - 30f); look = new Vector3(c.x + d.x * 30f, e.YAt(s2) + 0.6f, c.y + d.y * 30f);
                        }
                        Eye(L, eye, look, 58f, 1600, 860, Path.Combine(dir, "view_" + vn + (on ? "_on" : "_off") + ".ppm"));
                    }
                    foreach (var ns in (Environment.GetEnvironmentVariable("P7P_NODES") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var xz = ns.Trim().Split(':'); int n = xz.Length > 1 ? -1 : int.Parse(xz[0].TrimStart('n'), inv); var np = n < 0 ? new Vector2(float.Parse(xz[0], inv), float.Parse(xz[1], inv)) : map.nodes[n]; /* (a place: x:z) */ float T = CityMeshes.TileSize; var L = new List<Tr>();
                        for (int tz = Mathf.FloorToInt((np.y - 75f) / T); tz <= Mathf.FloorToInt((np.y + 75f) / T); tz++) for (int tx = Mathf.FloorToInt((np.x - 75f) / T); tx <= Mathf.FloorToInt((np.x + 75f) / T); tx++) L.AddRange(Tile(tx, tz));
                        string stem = Path.Combine(dir, (n < 0 ? "p" + xz[0] + "_" + xz[1] : "n" + n) + (on ? "_on" : "_off")); float topM = float.TryParse(Environment.GetEnvironmentVariable("P7P_TOPM"), System.Globalization.NumberStyles.Float, inv, out var tw) ? tw : 96f; if (xz.Length > 2) topM = float.Parse(xz[2], inv); Top(L, np, topM / 1600f, 1600, 900, stem + "_top.ppm"); int k = 0; if (n < 0 || Environment.GetEnvironmentVariable("P7P_EYES") == "0") continue;
                        // P7P_EYES=driver: from the driver's seat, 35 m and 12 m before the line (as the picture job in Unity)
                        if (Environment.GetEnvironmentVariable("P7P_EYES") == "driver") { foreach (var dv in CityMeshes.SpDriverEyes(map, trims, n, EyesFrom(), 4)) Eye(L, dv.eye, dv.look, 58f, 1600, 860, stem + "_" + dv.name + ".ppm"); }
                        else foreach (int ei in map.nodeEdges[n])
                        {
                            var e = map.edges[ei]; if (e.a == e.b || e.length < 8f) continue; bool atA = e.a == n; float d = Mathf.Min(back, e.length - 1f), s = atA ? d : e.length - d; var tIn = atA ? -e.TangentAt(s) : e.TangentAt(s); var right = new Vector2(tIn.y, -tIn.x);
                            var p = e.PointAt(s) + right * (e.oneway ? 0f : Mathf.Min(1.8f, e.HalfMax * 0.5f)); float ny = map.nodeY != null ? map.nodeY[n] : e.YAt(atA ? 0f : e.length);
                            Eye(L, new Vector3(p.x, e.YAt(s) + 1.15f, p.y), new Vector3(np.x, ny + 0.2f, np.y), 58f, 1280, 720, stem + "_eye" + k + ".ppm"); k++;
                        }
                        if (on) log.AppendLine(CityMeshes.SpDescribePaint(map, trims, n));
                        foreach (var sj in CitySignals.All(map, trims.control ?? trims))   // the control the furniture and the bars stand by
                        {
                            if (System.Array.IndexOf(sj.nodes, n) < 0) continue; log.AppendLine(string.Format(inv, "  control ({0}): signal {1} all-way {2} warrant {3} nodes {4}", on ? "on" : "off", sj.signal, sj.allWay, sj.warrant, string.Join(" ", sj.nodes)));
                            foreach (var sa in sj.approaches) { var se = map.edges[sa.edge]; log.AppendLine(string.Format(inv, "    approach e{0} '{1}' at n{2}: bar {3:0.0} m from the node, trim {4:0.0}, ctl {5}, lanes in {6}, bar {7:0.0}..{8:0.0}", sa.edge, se.name, sa.node, se.a == sa.node ? sa.sStop : se.length - sa.sStop, trims.TrimAt(se, sa.node), sa.ctl, sa.lanesIn, sa.inL, sa.inR)); }
                        }
                        if (on) { var b = JunctionSurfaces.AtNode(n); if (CityMeshes.SpSwingTrace != null) { log.Append(CityMeshes.SpSwingTrace); CityMeshes.SpSwingTrace.Clear(); } log.AppendLine($"n{n}: {(b != null && b.survey ? "patched " + CityMeshes.SpKindOf(b.surveyKind) + " " + (CityMeshes.SpInfo.TryGetValue(n, out var inf) ? inf : "") : "old builder")}"); }
                    }
                }
                UnityEngine.Object.DestroyImmediate(go); log.Append(HairLog); HairLog.Clear(); if (Environment.GetEnvironmentVariable("P7P_PLACES") == "1") { File.WriteAllLines(Path.Combine(dir, "crosswalk_places.tsv"), new[] { "edge\tnode\troad\tphoto_m\tours_m\tmouth_m\tkind\tway\tlength\tx\tz" }.Concat(CitySignals.ScPlace)); File.WriteAllLines(Path.Combine(dir, "crosswalk_pairs.tsv"), new[] { "road\tedge1\tnode1\tphoto1\tours1\tmouth1\tedge2\tnode2\tphoto2\tours2\tmouth2\tgap\twide\tx\tz" }.Concat(CitySignals.ScPairs)); File.WriteAllLines(Path.Combine(dir, "stopbar_places.tsv"), new[] { "edge\tnode\troad\tphoto_m\tours_m\tmouth_m\tkind" }.Concat(CitySignals.ScBars)); File.WriteAllLines(Path.Combine(dir, "arrow_places.tsv"), new[] { "edge\tnode\troad\twhat\ts0\ts1\tbehind_bar\troom_left\troom_right\tline\tkind\tx\tz" }.Concat(CitySignals.ArrowPlaces(map))); File.WriteAllLines(Path.Combine(dir, "crosswalk_ends.tsv"), new[] { "edge\tnode\tsignal\troad\tend\tx\theight\tz\theading_across\twidth_m\tlength_m\tslip_lane" }.Concat(CitySignals.CrosswalkEnds(map, trims))); File.WriteAllLines(Path.Combine(dir, "asphalt_seams.tsv"), CityMeshes.SeamPlaces(map, trims)); if (Environment.GetEnvironmentVariable("P7P_SIGNALS") == "1") { CitySignals.GapTell = new List<string>(); File.WriteAllLines(Path.Combine(dir, "signal_places.tsv"), CitySignals.SignalPlaces(map, trims)); File.WriteAllLines(Path.Combine(dir, "crosswalk_gaps.tsv"), CitySignals.GapTell); CitySignals.GapTell = null; } } if (CitySignals.SlipCrossOn) { log.AppendLine(CitySignals.ScLine()); foreach (var sl in CitySignals.ScLog) log.AppendLine("  SC " + sl); } log.AppendLine("P7P OK");
            }
            catch (Exception ex) { log.AppendLine("P7P FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "p7p.txt"), log.ToString()); Debug.Log("[P7P]\n" + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}

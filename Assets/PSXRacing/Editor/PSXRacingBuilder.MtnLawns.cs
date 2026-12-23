using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A MOUNTAIN TOWN'S LAWNS (bldgmtn, 2026-12-23). TOWN 3 only; PSX_TOWNLAWN=0: as before.
    ///
    /// THE FAULT: flat mint green with a hard edge, a carpet on the brown leaves; on a bank it hung over the road with a doubled edge, and it
    /// was the same green in every season. NOW: one connected sheet in 1 m pieces that lies on the ground and thins to nothing over its last
    /// metre and a half. Every corner knows how far inside the lawn it stands (UV2.y: 0 inside, 0.5 at the edge, 1 outside), and PSX/Lit
    /// (_LawnRim) breaks the edge up into tufts over about a metre, with the fallen leaves lying thicker there. The picture is the mown grass
    /// of the stages' verges with its patches evened out and leaves, straw and worn turf on it (_LawnEven, _LawnKind: the grass round's own
    /// shader), dressed for each season. No lawn on a bank beside the road, none over a path, a walk or a forecourt.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static bool LwOn => Town3On && LawnFine && Environment.GetEnvironmentVariable("PSX_TOWNLAWN") != "0";
        /// <summary>The half width of the window the lawn mask is evened over (m): the edge runs from inside to outside within it.</summary>
        const float LwHalf = 2f;
        static readonly HashSet<long> lwTaken = new HashSet<long>();
        static readonly Dictionary<long, float> lwF = new Dictionary<long, float>(), lwR = new Dictionary<long, float>();
        static byte[] lwMask;

        static long LwKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Before the cells: the mask, and every 1 m corner that a path, a walk or a forecourt covers.</summary>
        static int LwBegin(byte[] lawn, byte[] beach, float halfW, bool own)
        {
            lwMask = lawn; lwF.Clear(); lwR.Clear(); lwTaken.Clear();
            foreach (var l in new[] { t3wPaved, t3wWalk })
                foreach (var r in l)
                {
                    float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; foreach (var q in r) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.z); z1 = Mathf.Max(z1, q.z); }
                    for (int gz = Mathf.FloorToInt((z0 - worldKeepZ0) / LawnStep) - 1; gz <= Mathf.CeilToInt((z1 - worldKeepZ0) / LawnStep) + 1; gz++)
                        for (int gx = Mathf.FloorToInt((x0 - worldKeepX0) / LawnStep) - 1; gx <= Mathf.CeilToInt((x1 - worldKeepX0) / LawnStep) + 1; gx++)
                        {
                            float x = worldKeepX0 + gx * LawnStep, z = worldKeepZ0 + gz * LawnStep; if (lwTaken.Contains(LwKey(gx, gz))) continue;
                            if (MsInRing(r, x, z)) lwTaken.Add(LwKey(gx, gz));
                        }
                }
            // THE YARDS CLOSE UP: a lawn stops at a house's wall, a walk or a path, not some metres before it (the cells kept clear of them left a
            // stray strip of green in the leaves, 7900 m right). Cells between a lawn and such a thing, or between two lawns, become lawn
            int cols = worldKeepCols, rows = worldKeepRows, grown = 0; bool In(int c, int r) => c >= 0 && r >= 0 && c < cols && r < rows;
            bool Thing(int c, int r) { if ((worldKeep[r * cols + c] & 2) != 0) return true; for (int j = 0; j <= LawnSub; j++) for (int i = 0; i <= LawnSub; i++) if (lwTaken.Contains(LwKey(c * LawnSub + i, r * LawnSub + j))) return true; return false; }
            var src = new Dictionary<int, bool>(); bool Src(int c, int r) { if (!In(c, r)) return false; int k = r * cols + c; if (src.TryGetValue(k, out bool v)) return v; return src[k] = lawn[k] == 1 || Thing(c, r); }
            bool Near(int c, int r) { for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) if (Src(c + i, r + j)) return true; return false; }
            bool Closed(int c, int r) { for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) if (!Near(c + i, r + j)) return false; return true; }
            bool May(int c, int r)
            {
                int k = r * cols + c; if ((worldKeep[k] & 5) != 0 || beach[k] != 0) return false; float x0 = worldKeepX0 + c * WorldKeepCell, z0 = worldKeepZ0 + r * WorldKeepCell, x = x0 + WorldKeepCell * 0.5f, z = z0 + WorldKeepCell * 0.5f;
                if (CliffKeepAt(x, z) || !own && NearStreet(x, z, 1.8f)) return false; if (StageCorridor(x, z, halfW + 6f, out RoadFoot f) && (f.d < halfW + 1f || BridgeAt(f.station) > 0f)) return false;
                return (worldKeep[k] & 2) != 0 || !T3LawnSteep(x0, z0) && !(own && (T3LawnFoot(x, z, halfW + 11f) || LwBank(x0, z0, halfW)));
            }
            var front = new List<int>(); for (int k = 0; k < lawn.Length; k++) if (lawn[k] == 1) front.Add(k);
            for (int round = 0; round < 4 && front.Count > 0; round++)
            {
                var next = new List<int>(); foreach (int k in front) for (int d = 0; d < 4; d++)
                {
                    int c = k % cols + (d == 0 ? 1 : d == 1 ? -1 : 0), r = k / cols + (d == 2 ? 1 : d == 3 ? -1 : 0); if (!In(c, r)) continue; int j = r * cols + c;
                    if (lawn[j] != 0 || !Closed(c, r) || !May(c, r)) continue; lawn[j] = 1; next.Add(j); grown++;
                }
                front = next;
            }
            return grown;
        }

        /// <summary>How much of the 4 m square round a 1 m corner is lawn: 1 well inside, 0.5 at a straight edge, 0 outside.</summary>
        static float LwCover(int gx, int gz, float halfW, bool own)
        {
            long k = LwKey(gx, gz); if (lwF.TryGetValue(k, out float f)) return f;
            f = LwRaw(gx, gz, halfW, own); if (f < 0.22f || !LwHollow(gx, gz)) return lwF[k] = f;
            // (12-23) near its edge a lawn does not span a hollow: at 11860 m right it stood a foot over the ditch, with a shadow under it
            for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) if (LwRaw(gx + dx, gz + dz, halfW, own) < 0.5f) return lwF[k] = 0.2f;
            return lwF[k] = f;
        }

        /// <summary>Does the ground sink away by more than a hand under one of the four 1 m pieces round this corner?</summary>
        static bool LwHollow(int gx, int gz)
        {
            for (int dz = -1; dz <= 0; dz++) for (int dx = -1; dx <= 0; dx++)
            {
                int hx = (gx + dx) * 2, hz = (gz + dz) * 2; float a = T3LawnG(hx, hz), b = T3LawnG(hx + 2, hz), c = T3LawnG(hx + 2, hz + 2), d = T3LawnG(hx, hz + 2), m = Mathf.Min((a + c) * 0.5f, (b + d) * 0.5f);
                if (m - T3LawnG(hx + 1, hz + 1) > 0.09f || (a + b) * 0.5f - T3LawnG(hx + 1, hz) > 0.09f || (c + d) * 0.5f - T3LawnG(hx + 1, hz + 2) > 0.09f
                    || (a + d) * 0.5f - T3LawnG(hx, hz + 1) > 0.09f || (b + c) * 0.5f - T3LawnG(hx + 2, hz + 1) > 0.09f) return true;
            }
            return false;
        }

        static float LwRaw(int gx, int gz, float halfW, bool own)
        {
            long k = LwKey(gx, gz); if (lwR.TryGetValue(k, out float f)) return f;
            float h = LwHalf / WorldKeepCell, cx = gx / (float)LawnSub, cz = gz / (float)LawnSub, sum = 0f;
            for (int r = Mathf.FloorToInt(cz - h); r <= Mathf.FloorToInt(cz + h); r++)
                for (int c = Mathf.FloorToInt(cx - h); c <= Mathf.FloorToInt(cx + h); c++)
                {
                    if (c < 0 || r < 0 || c >= worldKeepCols || r >= worldKeepRows || lwMask[r * worldKeepCols + c] == 0) continue;
                    sum += Mathf.Max(0f, Mathf.Min(cx + h, c + 1f) - Mathf.Max(cx - h, c)) * Mathf.Max(0f, Mathf.Min(cz + h, r + 1f) - Mathf.Max(cz - h, r));
                }
            f = sum / (4f * h * h);
            // it has thinned out where the gravel shoulder begins
            if (f > 0f && own && StageCorridor(worldKeepX0 + gx * LawnStep, worldKeepZ0 + gz * LawnStep, halfW + 3.5f, out RoadFoot rf)) f = Mathf.Min(f, Mathf.Clamp01((rf.d - halfW - 1.9f) / 0.9f));
            else if (f > 0f && !own && NearStreet(worldKeepX0 + gx * LawnStep, worldKeepZ0 + gz * LawnStep, 1.7f)) f = 0f;
            return lwR[k] = f;
        }

        /// <summary>The lawn over a 3 m cell (one that is lawn, or beside one).</summary>
        static bool LwCell(TownBuf buf, int c, int r, float halfW, bool own)
        {
            bool any = false;
            for (int j = 0; j < LawnSub; j++)
                for (int i = 0; i < LawnSub; i++)
                {
                    int gx = c * LawnSub + i, gz = r * LawnSub + j;
                    float a = LwCover(gx, gz, halfW, own), b = LwCover(gx + 1, gz, halfW, own), d = LwCover(gx + 1, gz + 1, halfW, own), e = LwCover(gx, gz + 1, halfW, own);
                    if (Mathf.Max(Mathf.Max(a, b), Mathf.Max(d, e)) < 0.22f) continue;   // (past the last tuft)
                    // over the ground at the corner, and over a ridge half way to a neighbour that is lawn too (over one toward its edge - the crest of the
                    // gravel shoulder - it stood up in humps); it runs in under the edge of a walk or a path, a hand below its top
                    Vector3 At(int hx, int hz, float f)
                    {
                        float y = T3LawnG(hx * 2, hz * 2), x = worldKeepX0 + hx * LawnStep, z = worldKeepZ0 + hz * LawnStep, up = 0f; if (lwTaken.Contains(LwKey(hx, hz))) return new Vector3(x, y - 0.01f, z);
                        // (12-23: only where all its neighbours are lawn; beside the edge a raised corner stood up to a foot over the verge)
                        bool inside = f > 0.55f; for (int dz = -1; dz <= 1 && inside; dz++) for (int dx = -1; dx <= 1 && inside; dx++) inside = LwCover(hx + dx, hz + dz, halfW, own) > 0.55f;
                        if (inside) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) if (dx != 0 || dz != 0) up = Mathf.Max(up, T3LawnG(hx * 2 + dx, hz * 2 + dz) - (y + T3LawnG(hx * 2 + 2 * dx, hz * 2 + 2 * dz)) * 0.5f);
                        return new Vector3(x, y + Mathf.Lerp(0.012f, 0.05f, Mathf.Clamp01((f - 0.25f) / 0.4f)) + Mathf.Min(up, 0.3f), z);
                    }
                    if (lwTaken.Contains(LwKey(gx, gz)) && lwTaken.Contains(LwKey(gx + 1, gz)) && lwTaken.Contains(LwKey(gx + 1, gz + 1)) && lwTaken.Contains(LwKey(gx, gz + 1))) continue;
                    Vector3 sw = At(gx, gz, a), se = At(gx + 1, gz, b), ne = At(gx + 1, gz + 1, d), nw = At(gx, gz + 1, e);
                    int v = buf.v.Count; Vector2 U(Vector3 p) => new Vector2(p.x / LwRepeat, p.z / LwRepeat);
                    // (cut along the diagonal whose ends stand nearer to one height: no fold across a slope)
                    if (Mathf.Abs(sw.y - ne.y) <= Mathf.Abs(se.y - nw.y)) buf.Quad("lawn", sw, se, ne, nw, U(sw), U(se), U(ne), U(nw)); else { buf.Quad("lawn", se, ne, nw, sw, U(se), U(ne), U(nw), U(sw)); (a, b, d, e) = (b, d, e, a); }
                    buf.cov ??= new List<Vector2>(); while (buf.cov.Count < v) buf.cov.Add(Vector2.zero);
                    buf.cov.Add(new Vector2(0f, 1f - a)); buf.cov.Add(new Vector2(0f, 1f - b)); buf.cov.Add(new Vector2(0f, 1f - d)); buf.cov.Add(new Vector2(0f, 1f - e)); any = true;
                }
            return any;
        }

        static int lwFrom, lwTo;
        /// <summary>
        /// (12-23) A lawn's 1 m pieces made larger where nothing asks for them: 8, 4 or 2 m squares where the ground is plane to 2 cm (the sheet lies 5 cm
        /// over it), well inside the lawn and out of the reach of a lit window or a lamp. A square keeps every 1 m corner on a side whose neighbour is
        /// not its equal, so no two pieces meet along different lines (no slit). And one corner for all the pieces that meet in it: their light runs on.
        /// </summary>
        static TownBuf LwMerge(TownBuf b)
        {
            if (!b.sub.TryGetValue("lawn", out var src) || Environment.GetEnvironmentVariable("PSX_LAWNMERGE") == "0") return b;
            int G(float x, float o) => Mathf.RoundToInt((x - o) / LawnStep); var y = new Dictionary<(int, int), (float y, float c)>(); var cell = new HashSet<(int, int)>();
            for (int i = 0; i + 5 < src.Count; i += 6)
            {
                int x0 = int.MaxValue, z0 = int.MaxValue;
                for (int q = 0; q < 6; q++) { Vector3 p = b.v[src[i + q]]; int gx = G(p.x, worldKeepX0), gz = G(p.z, worldKeepZ0); x0 = Mathf.Min(x0, gx); z0 = Mathf.Min(z0, gz); y[(gx, gz)] = (p.y, b.cov[src[i + q]].y); }
                cell.Add((x0, z0));
            }
            lwFrom += src.Count / 3; var size = new Dictionary<(int, int), int>(); var near = new List<int>(); var list = new List<(int, int, int)>();   // (each 1 m piece: the side of its square, negative = not its corner)
            Vector3 V(int gx, int gz) => new Vector3(worldKeepX0 + gx * LawnStep, y[(gx, gz)].y, worldKeepZ0 + gz * LawnStep);
            bool Fits(int gx, int gz, int S)
            {
                for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) if (!cell.Contains((gx + i, gz + j)) || size.ContainsKey((gx + i, gz + j))) return false;
                int h = S / 2; float m = y[(gx + h, gz + h)].y, a = y[(gx, gz)].y, c = y[(gx + S, gz)].y, d = y[(gx + S, gz + S)].y, e = y[(gx, gz + S)].y;
                for (int j = 0; j <= S; j++) for (int i = 0; i <= S; i++)
                {
                    var (yy, cv) = y[(gx + i, gz + j)]; if (cv > 0.002f) return false; float u = (i - h) / (float)h, v = (j - h) / (float)h, k = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)); float f = m;
                    if (k > 0f) { float t; float p, q; if (Mathf.Abs(u) >= Mathf.Abs(v)) { t = (v / k + 1f) * 0.5f; (p, q) = u > 0f ? (c, d) : (a, e); } else { t = (u / k + 1f) * 0.5f; (p, q) = v > 0f ? (e, d) : (a, c); } f = Mathf.Lerp(m, Mathf.Lerp(p, q, t), k); }
                    if (Mathf.Abs(f - yy) > 0.02f) return false;
                }
                if (TnOn && tnSrc.Count > 0) foreach (var p in new[] { V(gx + h, gz + h), V(gx, gz), V(gx + S, gz), V(gx + S, gz + S), V(gx, gz + S) }) { TnNear(p, near); if (near.Count > 0 && TnPast(near, p) > (S == 2 ? 0.05f : 0.015f)) return false; }
                return true;
            }
            foreach (int S in new[] { 8, 4, 2 })
                foreach (var (gx, gz) in cell)
                {
                    if ((gx & (S - 1)) != 0 || (gz & (S - 1)) != 0 || size.ContainsKey((gx, gz)) || !Fits(gx, gz, S)) continue;
                    for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) size[(gx + i, gz + j)] = S; list.Add((gx, gz, S));
                }
            var o = new TownBuf { cov = new List<Vector2>(), keyPrefix = b.keyPrefix }; var id = new Dictionary<(int, int), int>(); var to = o.Sub("lawn");
            int I(int gx, int gz) { if (id.TryGetValue((gx, gz), out int k)) return k; Vector3 p = V(gx, gz); id[(gx, gz)] = k = o.v.Count; o.v.Add(p); o.uv.Add(new Vector2(p.x / LwRepeat, p.z / LwRepeat)); o.cov.Add(new Vector2(0f, y[(gx, gz)].c)); return k; }
            void Up(int a, int c, int d) { Vector3 p = o.v[a]; if (Vector3.Cross(o.v[c] - p, o.v[d] - p).y < 0f) (c, d) = (d, c); to.Add(a); to.Add(c); to.Add(d); }
            foreach (var (gx, gz) in cell)
            {
                if (size.ContainsKey((gx, gz))) continue; int a = I(gx, gz), c = I(gx + 1, gz), d = I(gx + 1, gz + 1), e = I(gx, gz + 1);
                if (Mathf.Abs(o.v[a].y - o.v[d].y) <= Mathf.Abs(o.v[c].y - o.v[e].y)) { Up(a, c, d); Up(a, d, e); } else { Up(c, d, e); Up(c, e, a); }
            }
            foreach (var (gx, gz, S) in list)
            {
                int m = I(gx + S / 2, gz + S / 2); bool Same(int x, int z) => size.TryGetValue((x, z), out int s) && s == S;
                void Side(int x, int z, int dx, int dz, bool whole) { if (whole) { Up(m, I(x, z), I(x + dx * S, z + dz * S)); return; } for (int k = 0; k < S; k++) Up(m, I(x + dx * k, z + dz * k), I(x + dx * (k + 1), z + dz * (k + 1))); }
                Side(gx, gz, 1, 0, Same(gx, gz - 1)); Side(gx, gz + S, 1, 0, Same(gx, gz + S)); Side(gx, gz, 0, 1, Same(gx - 1, gz)); Side(gx + S, gz, 0, 1, Same(gx + S, gz));
            }
            lwTo += to.Count / 3;
            foreach (var kv in b.sub)
            {
                if (kv.Key == "lawn") continue; var l = o.Sub(kv.Key); var map = new Dictionary<int, int>();
                foreach (int ix in kv.Value) { if (!map.TryGetValue(ix, out int j)) { map[ix] = j = o.v.Count; o.v.Add(b.v[ix]); o.uv.Add(b.uv[ix]); o.cov.Add(b.cov != null && ix < b.cov.Count ? b.cov[ix] : Vector2.zero); } l.Add(j); }
            }
            return o;
        }

        /// <summary>Beside the road the lawn ends at the top of the bank (a mower does not go down it).</summary>
        static bool LwBank(float x0, float z0, float halfW)
        {
            if (!StageCorridor(x0 + WorldKeepCell * 0.5f, z0 + WorldKeepCell * 0.5f, halfW + 15f, out _)) return false; float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 9; i++) { float y = DrapeY(x0 + i % 3 * WorldKeepCell * 0.5f, z0 + i / 3 * WorldKeepCell * 0.5f); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
            return hi - lo > 0.8f;
        }

        /// <summary>The photograph's repeat (m), as on the stages' verge and the city's lawns.</summary>
        const float LwRepeat = 3.25f;
        /// <summary>
        /// A dressed grass: the owner's mown grass where it is staged (the public repo's own sheet elsewhere), a colour and what lies on it for each
        /// season. <paramref name="uvM"/>: the metres of one unit of the mesh's UVs. <paramref name="rim"/>: the mesh carries its edge in UV2.y.
        /// </summary>
        static Material LwGrass(string name, float uvM, bool rim)
        {
            var have = seasonEntries.Find(e => e.baseMat != null && e.baseMat.name == MeshPrefix + name); if (have != null) return have.baseMat;
            var big = AssetDatabase.LoadAssetAtPath<Texture2D>(OEGrassVerge); string path = big != null ? OEGrassVerge : Root + "/Art/City/Pack/grass_7_city.png";
            // winter: half gone to straw, few leaves left; spring: fresh, clover; summer: green, worn where people walk; fall: dull, yellowing, under the first leaves
            var look = new (Color tint, Vector4 kind)[]
            {
                (new Color(1.06f, 0.95f, 1.02f), new Vector4(0.60f, 0.14f, 0.55f, 0.12f)), (new Color(0.96f, 1.02f, 0.92f), new Vector4(0f, 0f, 0.28f, 0.45f)),
                (new Color(0.95f, 0.98f, 0.94f), new Vector4(0f, 0f, 0.42f, 0.36f)), (new Color(1.13f, 0.97f, 1.06f), new Vector4(0.07f, 0.40f, 0.42f, 0.20f)),
            };
            Material One(string n, int d)
            {
                bool snow = d == Seasons.DressSnow; var m = snow ? MakeMat(n, SnowTurfPath, tint: SnowGroundTint) : MakeMat(n, path, tint: look[d].tint);
                float rep = snow ? uvM / 4f : uvM / LwRepeat; m.mainTextureScale = new Vector2(rep, rep); m.DisableKeyword("PSX_HD"); m.DisableKeyword("PSX_GROUNDBLEND");
                if (!m.HasProperty("_LawnEven")) return m;
                var t = m.mainTexture; m.SetVector("_LawnSheet", new Vector4(1f / LwRepeat, t != null ? t.width : 4096f, 0.9f, 0f));
                m.SetVector("_LawnEven", snow ? Vector4.zero : new Vector4(0.88f, 0.02f, 0.65f, 0.28f)); m.SetVector("_LawnKind", snow ? Vector4.zero : look[d].kind);
                if (m.HasProperty("_LawnRim")) m.SetVector("_LawnRim", rim && !snow ? new Vector4(1f, 2f * LwHalf, d == (int)Season.Fall ? 0.55f : d == (int)Season.Winter ? 0.2f : 0f, 0f) : Vector4.zero);
                TnMat(m, rim && TnOn); EditorUtility.SetDirty(m); return m;
            }
            var fall = One(MeshPrefix + name, (int)Season.Fall); var all = new Material[Seasons.DressCount];
            for (int d = 0; d < all.Length; d++) all[d] = d == (int)Season.Fall ? fall : One(MeshPrefix + name + "_" + DressSuffix[d], d);
            RegisterSeasonal(fall, all, "townlawn");
            return fall;
        }
    }
}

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
        static readonly Dictionary<long, float> lwF = new Dictionary<long, float>();
        static byte[] lwMask;

        static long LwKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Before the cells: the mask, and every 1 m corner that a path, a walk or a forecourt covers.</summary>
        static int LwBegin(byte[] lawn, byte[] beach, float halfW, bool own)
        {
            lwMask = lawn; lwF.Clear(); lwTaken.Clear();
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
            float h = LwHalf / WorldKeepCell, cx = gx / (float)LawnSub, cz = gz / (float)LawnSub, sum = 0f;
            for (int r = Mathf.FloorToInt(cz - h); r <= Mathf.FloorToInt(cz + h); r++)
                for (int c = Mathf.FloorToInt(cx - h); c <= Mathf.FloorToInt(cx + h); c++)
                {
                    if (c < 0 || r < 0 || c >= worldKeepCols || r >= worldKeepRows || lwMask[r * worldKeepCols + c] == 0) continue;
                    sum += Mathf.Max(0f, Mathf.Min(cx + h, c + 1f) - Mathf.Max(cx - h, c)) * Mathf.Max(0f, Mathf.Min(cz + h, r + 1f) - Mathf.Max(cz - h, r));
                }
            f = sum / (4f * h * h);
            // it has thinned out where the gravel shoulder begins
            if (f > 0f && own && StageCorridor(worldKeepX0 + gx * LawnStep, worldKeepZ0 + gz * LawnStep, halfW + 3.5f, out RoadFoot rf)) f = Mathf.Min(f, Mathf.Clamp01((rf.d - halfW - 1.9f) / 1.6f));
            else if (f > 0f && !own && NearStreet(worldKeepX0 + gx * LawnStep, worldKeepZ0 + gz * LawnStep, 1.7f)) f = 0f;
            return lwF[k] = f;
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
                        if (f > 0.55f) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dz != 0) && LwCover(hx + dx, hz + dz, halfW, own) > 0.55f) up = Mathf.Max(up, T3LawnG(hx * 2 + dx, hz * 2 + dz) - (y + T3LawnG(hx * 2 + 2 * dx, hz * 2 + 2 * dz)) * 0.5f);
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

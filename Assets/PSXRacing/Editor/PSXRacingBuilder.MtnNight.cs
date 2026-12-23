using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A MOUNTAIN TOWN'S OWN LIGHT AFTER DARK (bldgmtn, 2026-12-22; PSX_TOWNNIGHT=0: none). THE FAULT: the shop windows and the porch
    /// lamps of the kit glow, and nothing round them was lit by it: a bright picture stood in a black wall over a black board walk.
    /// Now each shop window and each lamp glass is a source, and every corner of the town near one (walls, porch floors and ceilings,
    /// boards, steps, sidewalks) carries its share of their light in UV2.x, tried by rays against the town's own walls
    /// (BakedLight.cs, TnBake); PSX/Lit adds it at night in the lamps' colour (_NightVtx 2). Nothing is worked out in the game.
    /// Large faces near a source are cut into smaller ones first, or a 9 m wall would show one even tone.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        struct TnSrc { public Vector3 c, n; public float a; public bool lamp; }
        static readonly List<TnSrc> tnSrc = new List<TnSrc>();
        static readonly Dictionary<(int, int), List<int>> tnCells = new Dictionary<(int, int), List<int>>();
        static int tnCut, tnShop, tnLamps; internal static Dictionary<string, int> tnBy;
        const float TnReach = 9f, TnCell = 9f, TnLampGain = 0.32f, TnShopGain = 2.6f;
        const float TnCutAbs = 0.03f, TnCutRel = 0.2f;   // (how far the light on an edge may stand from the straight line)
        static bool TnOn => Town3On && Environment.GetEnvironmentVariable("PSX_TOWNNIGHT") != "0";
        static bool TnLitMesh(string n) => (n.Contains("LureTown2B") || n.Contains("LureStreetThings") || n.EndsWith("LureWalks") || LwOn && n.Contains("LureLawn_")) && !n.EndsWith("_O3");

        static void TnReset() { tnSrc.Clear(); tnCells.Clear(); tnCut = tnShop = tnLamps = tnPorch = 0; }

        /// <summary>The kit texture a merged key wears ("" for others).</summary>
        static string TnTex(string key)
        {
            string k = key.StartsWith("b2:") ? key.Substring(3) : key; int c = k.IndexOf(':'); if (c < 0 || !k.StartsWith("mk") || mkMats == null) return "";
            string spec = k.Substring(c + 1); int a = spec.IndexOf('@'); if (a >= 0) spec = spec.Substring(0, a);
            return mkMats.TryGetValue(spec, out var r) ? r.tex : "";
        }
        static bool TnShopTex(string t) => t.StartsWith("mk_stock") || t == "mk_display";

        /// <summary>The lit faces of a block: its shop windows (a source each 1.6 m of them) and its lamp glasses.</summary>
        static void TnCollect(TownBuf b)
        {
            var shop = new Dictionary<(int, int, int, int), (Vector3 c, Vector3 n, float a)>(); var lamps = new List<(Vector3 c, Vector3 n, float a)>();
            foreach (var kv in b.sub)
            {
                string tex = TnTex(kv.Key); bool s = TnShopTex(tex), l = tex == "mk_lampglass"; if (!s && !l) continue;
                for (int i = 0; i + 2 < kv.Value.Count; i += 3)
                {
                    Vector3 p = b.v[kv.Value[i]], q = b.v[kv.Value[i + 1]], r = b.v[kv.Value[i + 2]], x = Vector3.Cross(q - p, r - p), c = (p + q + r) / 3f; float a = x.magnitude * 0.5f; if (a < 1e-5f) continue; x /= a * 2f;
                    if (s)
                    {
                        var k = (Mathf.RoundToInt(c.x / 1.6f), Mathf.RoundToInt(c.y / 1.6f), Mathf.RoundToInt(c.z / 1.6f), Mathf.RoundToInt(Mathf.Atan2(x.z, x.x) * 4f));
                        shop.TryGetValue(k, out var o); shop[k] = (o.c + c * a, o.n + x * a, o.a + a);
                    }
                    else
                    {
                        int at = lamps.FindIndex(o => (o.c / o.a - c).sqrMagnitude < 0.36f);
                        if (at < 0) lamps.Add((c * a, x * a, a)); else { var o = lamps[at]; lamps[at] = (o.c + c * a, o.n + x * a, o.a + a); }
                    }
                }
            }
            void Add(TnSrc s)
            {
                var k = (Mathf.FloorToInt(s.c.x / TnCell), Mathf.FloorToInt(s.c.z / TnCell)); if (!tnCells.TryGetValue(k, out var l)) tnCells[k] = l = new List<int>(); l.Add(tnSrc.Count); tnSrc.Add(s);
            }
            // (a display stands in its recess: the light is taken from its opening, before the wall)
            foreach (var o in shop.Values) if (o.a > 0.12f) { Vector3 n = o.n.normalized; Add(new TnSrc { c = o.c / o.a + n * 0.35f, n = n, a = o.a }); tnShop++; }
            foreach (var o in lamps) { Add(new TnSrc { c = o.c / o.a, n = Vector3.down, a = o.a, lamp = true }); tnLamps++; }
        }

        /// <summary>The light of one source at a face, nothing between them.</summary>
        static float TnOne(in TnSrc s, Vector3 p, Vector3 n)
        {
            Vector3 d = s.c - p; float r2 = d.sqrMagnitude; if (r2 > TnReach * TnReach) return 0f; float r = Mathf.Sqrt(r2); Vector3 l = r > 1e-3f ? d / r : n;
            float f = 1f - r2 / (TnReach * TnReach), nl = Vector3.Dot(n, l), e;
            if (s.lamp) e = TnLampGain * Mathf.Clamp01((nl + 0.35f) / 1.35f) / (r2 + 0.14f);
            // (its own wall sees no part of a window; the lit floor before it gives a little back)
            else e = TnShopGain * s.a * (Mathf.Clamp01(-Vector3.Dot(s.n, l)) * Mathf.Clamp01((nl + 0.1f) / 1.1f) + 0.035f * (Vector3.Dot(n, s.n) * 0.5f + 0.5f)) / (Mathf.PI * r2 + s.a);
            return e * f * f;
        }
        static readonly List<int> tnNearBuf = new List<int>();
        static void TnNear(Vector3 p, List<int> o)
        {
            o.Clear(); int cx = Mathf.FloorToInt(p.x / TnCell), cz = Mathf.FloorToInt(p.z / TnCell);
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (tnCells.TryGetValue((cx + x, cz + z), out var l)) o.AddRange(l);
        }
        /// <summary>All of it at a face with nothing between (the offline preview; the build tries rays).</summary>
        internal static float TnOpen(Vector3 p, Vector3 n) { TnNear(p, tnNearBuf); float e = 0f; foreach (int i in tnNearBuf) e += TnOne(tnSrc[i], p, n); return Mathf.Min(e, 1.5f); }

        /// <summary>What comes past a place whichever way the face there looks (what decides whether an edge is cut may not know the face).</summary>
        static float TnPast(List<int> near, Vector3 p)
        {
            float e = 0f;
            foreach (int i in near)
            {
                var s = tnSrc[i]; Vector3 d = s.c - p; float r2 = d.sqrMagnitude; if (r2 > TnReach * TnReach) continue; float f = 1f - r2 / (TnReach * TnReach);
                e += f * f * (s.lamp ? TnLampGain / (r2 + 0.14f) : TnShopGain * s.a * Mathf.Clamp01(-Vector3.Dot(s.n, d) / Mathf.Sqrt(r2 + 1e-4f)) / (Mathf.PI * r2 + s.a));
            }
            return Mathf.Min(e, 1.5f);
        }

        /// <summary>Cuts the faces near a source to its falloff: where the light along an edge is not the straight line between its ends (12-23; by its
        /// distance alone every shop's own wall was cut too, which its window does not reach: a quarter of the town's triangles). The rule looks at an
        /// edge alone, so two faces that share one cut it at the same place.</summary>
        static void TnSplit(TownBuf b)
        {
            if (tnSrc.Count == 0) return; var near = new List<int>();
            bool Need(Vector3 p, Vector3 q)
            {
                float len = (q - p).magnitude; if (len < 1.1f) return false; TnNear((p + q) * 0.5f, near); if (near.Count == 0) return false;
                float a = TnPast(near, p), c = TnPast(near, q); for (int k = 1; k < 4; k++) { float t = k * 0.25f, e = TnPast(near, Vector3.Lerp(p, q, t)), l = Mathf.Lerp(a, c, t); if (Mathf.Abs(e - l) > Mathf.Max(TnCutAbs, TnCutRel * e)) return true; } return false;
            }
            foreach (var key in new List<string>(b.sub.Keys))
            {
                string tex = TnTex(key); if (tex == "mk_sash" || tex == "mk_lampglass" || TnShopTex(tex) || key.Contains("Charcoal") || key.Contains("Roof") || key.Contains("Shingle") || key.Contains("Clay")) continue;   // (glass, iron and roofs: nothing to see)
                var src = b.sub[key]; var o = new List<int>(src.Count); var mid = new Dictionary<(int, int), int>(); var st = new Stack<(int, int, int)>();
                int Mid(int i, int j)
                {
                    var k = i < j ? (i, j) : (j, i); if (mid.TryGetValue(k, out int m)) return m; m = b.v.Count; mid[k] = m;
                    b.v.Add((b.v[i] + b.v[j]) * 0.5f); b.uv.Add((b.uv[i] + b.uv[j]) * 0.5f); if (b.n != null) b.n.Add((b.n[i] + b.n[j]).normalized); return m;
                }
                for (int t = 0; t + 2 < src.Count; t += 3)
                {
                    st.Push((src[t], src[t + 1], src[t + 2]));
                    while (st.Count > 0)
                    {
                        var (i, j, k) = st.Pop(); Vector3 p = b.v[i], q = b.v[j], r = b.v[k]; float lg = Mathf.Max((q - p).magnitude, Mathf.Max((r - q).magnitude, (p - r).magnitude));
                        // (posts, rails and boards' edges stay whole)
                        if (lg < 1.1f || Vector3.Cross(q - p, r - p).magnitude / lg < 0.33f) { o.Add(i); o.Add(j); o.Add(k); continue; }
                        bool e0 = Need(p, q), e1 = Need(q, r), e2 = Need(r, p); int c = (e0 ? 1 : 0) + (e1 ? 1 : 0) + (e2 ? 1 : 0);
                        if (c == 0) { o.Add(i); o.Add(j); o.Add(k); continue; }
                        tnCut += c; if (tnBy != null) { tnBy.TryGetValue(key, out int w); tnBy[key] = w + c; }
                        if (c == 3) { int a = Mid(i, j), d = Mid(j, k), f = Mid(k, i); st.Push((i, a, f)); st.Push((a, j, d)); st.Push((f, d, k)); st.Push((a, d, f)); }
                        else
                        {
                            // turned so that the first edge is cut and, of two, the second as well
                            if (c == 1) { if (e1) (i, j, k) = (j, k, i); else if (e2) (i, j, k) = (k, i, j); int a = Mid(i, j); st.Push((i, a, k)); st.Push((a, j, k)); }
                            else { if (!e0) (i, j, k) = (j, k, i); else if (!e1) (i, j, k) = (k, i, j); int a = Mid(i, j), d = Mid(j, k); st.Push((a, j, d)); st.Push((i, a, d)); st.Push((i, d, k)); }
                        }
                    }
                }
                b.sub[key] = o;
            }
        }

        /// <summary>Every sash of the kit's window sheet its own number (UV2.y, 1 to 63 of 64) for PSX/Lit's choice of the lit ones: both triangles of a
        /// sash have one and the same box, so they get the same; so do two sashes that stand side by side in one opening (one room behind them).</summary>
        static int tnSash, tnRoom;
        static void TnSashes(MeshFilter mf, Mesh m, Vector3[] v, List<Vector2> uv)
        {
            var r = mf.GetComponent<MeshRenderer>(); if (r == null) return; var mats = r.sharedMaterials;
            for (int s = 0; s < m.subMeshCount && s < mats.Length; s++)
            {
                if (mats[s] == null || !mats[s].name.Contains("EMIT_windows")) continue; var t = m.GetTriangles(s);
                var box = new List<(Vector3 lo, Vector3 hi)>(); var own = new List<int>(); var at = new Dictionary<(int, int, int, int), int>(); var of = new int[t.Length / 3];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 lo = Vector3.Min(v[t[i]], Vector3.Min(v[t[i + 1]], v[t[i + 2]])), hi = Vector3.Max(v[t[i]], Vector3.Max(v[t[i + 1]], v[t[i + 2]])), c = lo + hi;
                    var key = (Mathf.RoundToInt(c.x * 8f), Mathf.RoundToInt(c.y * 8f), Mathf.RoundToInt(c.z * 8f), Mathf.RoundToInt((hi.y - lo.y) * 8f));
                    if (!at.TryGetValue(key, out int b)) { at[key] = b = box.Count; box.Add((lo, hi)); own.Add(b); } of[i / 3] = b;
                }
                int Root(int b) { while (own[b] != b) b = own[b]; return b; }
                tnSash += box.Count; tnRoom += box.Count;
                for (int a = 0; a < box.Count; a++)
                    for (int b = a + 1; b < box.Count; b++)
                    {
                        if (Mathf.Abs(box[a].lo.y - box[b].lo.y) > 0.08f || Mathf.Abs(box[a].hi.y - box[b].hi.y) > 0.08f) continue;
                        // (the gap between two mullioned sashes is under 0.3 m; between two windows there is wall)
                        Vector3 g = Vector3.Max(Vector3.Max(box[a].lo - box[b].hi, box[b].lo - box[a].hi), Vector3.zero); g.y = 0f; if (g.sqrMagnitude < 0.09f) { int ra = Root(a), rb = Root(b); if (ra != rb) { own[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb); tnRoom--; } }
                    }
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 c = box[Root(of[i / 3])].lo + box[Root(of[i / 3])].hi;
                    float k = (1 + Hash(Mathf.Round(c.x * 8f) + Mathf.Round(c.y * 8f) * 7.3f, Mathf.Round(c.z * 8f)) % 63) / 64f; for (int q = 0; q < 3; q++) uv[t[i + q]] = new Vector2(uv[t[i + q]].x, k);
                }
            }
        }

        /// <summary>The flag of <see cref="TnMat"/> stands on materials that other meshes and the older towns share. After the bake: a mesh that wears one
        /// and carries no light of its own gets a row of zeros (without UV2 the shader reads the first UVs: walls that glowed by their bricks'
        /// repeat); and when an older town is built, no material of the scene keeps the flag.</summary>
        static void TnSettle(MeshFilter[] all)
        {
            int zero = 0, off = 0; var had = new List<Vector2>(); var seen = new HashSet<Mesh>();
            foreach (var mf in all)
            {
                var r = mf.GetComponent<MeshRenderer>(); if (r == null || mf.sharedMesh == null) continue; bool on = false;
                foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_NightVtx") && m.GetFloat("_NightVtx") > 1.5f) { if (TnOn) on = true; else { TnMat(m, false); off++; } }
                if (!on || !seen.Add(mf.sharedMesh)) continue; mf.sharedMesh.GetUVs(2, had); if (had.Count == mf.sharedMesh.vertexCount) continue;
                mf.sharedMesh.SetUVs(2, new List<Vector2>(new Vector2[mf.sharedMesh.vertexCount])); EditorUtility.SetDirty(mf.sharedMesh); zero++;
            }
            Log($"BAKED LIGHT  the town's night flag: {(TnOn ? $"on; {zero} meshes that share its materials dark" : $"off; taken from {off} materials")}");
        }

        /// <summary>(12-23) A shop's own lamps on its goods by day, as a share of what they give after dark; and the night's own light on the town's
        /// walls (PSX/Lit reads it from the tint's alpha: this for a dark wall, a third of the gain for a white one).</summary>
        internal const float TnDayShare = 0.30f, TnWallLift = 3.0f;

        /// <summary>A material of the town takes its vertices' night light (or, for the older towns, takes none).</summary>
        static void TnMat(Material m, bool lit)
        {
            if (m == null || !m.HasProperty("_NightVtx")) return; float v = m.GetFloat("_NightVtx"), w = lit ? 2f : v > 1.5f ? 0f : v; if (lit) m.SetColor("_NightTint", new Color(1f, 0.84f, 0.60f, TnWallLift)); if (v == w) return;
            m.SetFloat("_NightVtx", w); EditorUtility.SetDirty(m);
        }

        /// <summary>The lamp beside a kit house's front door: a small lantern on its wall, its glass lit (a source as a shop's).</summary>
        static void TnPorchLamp(TownBuf buf, MkModel m, Matrix4x4 M)
        {
            var l = m.S("LOD0"); if (l == null) return; Vector3 lo = Vector3.one * 1e9f, hi = -lo; bool any = false; float below = m.name == MkFarm ? 2.95f : 2.6f;   // (the farmhouse's floor is 0.68 m up)
            foreach (var pr in l)
            {
                if (!pr.mat.StartsWith("Entry") && !pr.mat.StartsWith("Door")) continue;
                for (int i = 0; i < pr.p.Length; i++) if (pr.n[i].z > 0.7f && pr.p[i].y < below) { if (!any || pr.p[i].z > hi.z + 0.6f) { lo = hi = pr.p[i]; any = true; } else if (pr.p[i].z > hi.z - 0.6f) { lo = Vector3.Min(lo, pr.p[i]); hi = Vector3.Max(hi, pr.p[i]); } }
            }
            if (!any || hi.x - lo.x > 2.4f || hi.y - lo.y < 1.2f) return;
            // the latch side of the door is the lamp's: the side with more wall before the model's own edge
            float s = m.b.max.x - hi.x >= lo.x - m.b.min.x ? 1f : -1f; Vector3 at = new Vector3(s > 0f ? hi.x + 0.32f : lo.x - 0.32f, Mathf.Min(hi.y - 0.22f, Mathf.Max(0f, lo.y) + 1.95f), hi.z + 0.13f);
            TnWall(buf, M.MultiplyPoint3x4(at), M.MultiplyVector(Vector3.right).normalized, M.MultiplyVector(Vector3.forward).normalized);
        }
        /// <summary>The small lantern itself: its glass round <paramref name="c"/>, its plate 12 cm behind on the wall.</summary>
        static void TnWall(TownBuf buf, Vector3 c, Vector3 r, Vector3 f)
        {
            Vector3 u = Vector3.up; const string K = "mkm:Charcoal", G = "mkm:EMIT_soffit";
            buf.Box(K, c - f * 0.12f, r, u, f, 0.05f, 0.11f, 0.03f); buf.Box(K, c - f * 0.06f + u * 0.12f, r, u, f, 0.015f, 0.015f, 0.07f); buf.Box(K, c + u * 0.105f, r, u, f, 0.075f, 0.014f, 0.075f); buf.Box(K, c - u * 0.098f, r, u, f, 0.055f, 0.012f, 0.055f);
            buf.Box(G, c, r, u, f, 0.05f, 0.088f, 0.05f); tnPorch++;
        }
        /// <summary>A lantern hung from a ceiling (<paramref name="top"/>, the model's own metres).</summary>
        static void TnHung(TownBuf buf, Matrix4x4 M, Vector3 top)
        {
            Vector3 r = M.MultiplyVector(Vector3.right).normalized, f = M.MultiplyVector(Vector3.forward).normalized, u = Vector3.up, t = M.MultiplyPoint3x4(top), c = t - u * 0.62f;
            const string K = "mkm:Charcoal", G = "mkm:EMIT_soffit";
            buf.Box(K, t - u * 0.2f, r, u, f, 0.012f, 0.2f, 0.012f); buf.Box(K, c + u * 0.17f, r, u, f, 0.13f, 0.02f, 0.13f); buf.Box(K, c - u * 0.16f, r, u, f, 0.1f, 0.015f, 0.1f);
            foreach (float a in new[] { -0.1f, 0.1f }) foreach (float b in new[] { -0.1f, 0.1f }) buf.Box(K, c + r * a + f * b, r, u, f, 0.012f, 0.15f, 0.012f);
            buf.Box(G, c, r, u, f, 0.09f, 0.145f, 0.09f); tnPorch++;
        }
        static int tnPorch;

        // ---------------------------------------------------------------- where the street's own lamps stand
        /// <summary>A lantern's place on the sidewalk: clear of the buildings themselves, their porches, steps and doors. (The keep-out map holds
        /// a building with a margin that reaches the sidewalk, so the lanterns were missing exactly where the shops stand.)</summary>
        static bool T3LampClear(Vector3 p)
        {
            foreach (var s in t3wSteps) { Vector3 e = s - p; e.y = 0f; if (e.sqrMagnitude < 1.7f * 1.7f) return false; }
            foreach (var dr in t3wDoors) { Vector3 e = p - dr.p; e.y = 0f; float o = Vector3.Dot(e, dr.outN), x = Mathf.Abs(Vector3.Dot(e, dr.dir)); if (o > -0.6f && o < 3f && x < dr.w * 0.5f + 0.5f) return false; }
            foreach (var s in t3wThingAt) { Vector3 e = s - p; e.y = 0f; if (e.sqrMagnitude < 1.2f * 1.2f) return false; }
            foreach (var f in t3wFronts)
            {
                Vector3 d = f.c - f.a; d.y = 0f; float len = d.magnitude; if (len < 0.1f) continue; d /= len; Vector3 e = p - f.a; e.y = 0f; float s = Vector3.Dot(e, d), o = Vector3.Dot(e, f.outN);
                if (s > -0.4f && s < len + 0.4f && o > -0.5f && o < f.deck + 0.55f) return false;
            }
            return T3RingDist(p) > 0.55f;
        }
        /// <summary>How far the nearest building's walls are (0 inside one).</summary>
        static float T3RingDist(Vector3 p)
        {
            float best = 1e9f; if (msRings == null) return best;
            foreach (var (_, r) in msRings)
            {
                if (Mathf.Abs(r[0].x - p.x) > 140f || Mathf.Abs(r[0].z - p.z) > 140f) continue; if (MsInRing(r, p.x, p.z)) return 0f;
                for (int i = 0; i < r.Length; i++)
                {
                    Vector3 a = r[i], d = r[(i + 1) % r.Length] - a; d.y = 0f; Vector3 e = p - a; e.y = 0f; float q = d.sqrMagnitude; if (q < 1e-6f) continue; float t = Mathf.Clamp01(Vector3.Dot(e, d) / q), m = (e - d * t).magnitude; if (m < best) best = m;
                }
            }
            return best;
        }
        static readonly List<Vector3> t3wThingAt = new List<Vector3>();

        /// <summary>The power company's yard light on a utility pole: a pipe arm under the wires, a small drum, its glass below (the light a shop or
        /// a house on a mountain road has where the town has no lanterns). Returns the light's place.</summary>
        static Vector3 T3YardLight(TownBuf buf, Vector3 p, Vector3 toRoad)
        {
            const string K = "t2insulator", G = "t2lampglass"; Vector3 f = new Vector3(toRoad.x, 0, toRoad.z).normalized, at = p + f * 1.25f + Vector3.up * 6.45f;
            BeamBetween(buf, K, p + Vector3.up * 5.75f, p + f * 0.7f + Vector3.up * 6.5f, 0.024f); BeamBetween(buf, K, p + f * 0.7f + Vector3.up * 6.5f, at + Vector3.up * 0.06f, 0.024f);
            Prism(buf, K, at, 0.12f, 0.09f, 0.16f, 10, false); Prism(buf, K, at - Vector3.up * 0.05f, 0.17f, 0.15f, 0.05f, 10, false); Prism(buf, G, at - Vector3.up * 0.21f, 0.10f, 0.14f, 0.16f, 10, false);
            for (int i = 0; i < 10; i++)
            {
                float a0 = i * Mathf.PI / 5f, a1 = (i + 1) * Mathf.PI / 5f; Vector3 c = at - Vector3.up * 0.21f, q0 = c + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 0.10f, q1 = c + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 0.10f;
                { Vector2 g = new Vector2(0.5f, 0.5f); buf.Tri(G, c, q0, q1, g, g, g); buf.Tri(G, c, q1, q0, g, g, g); }
            }
            return at - Vector3.up * 0.12f;
        }
        /// <summary>Does this pole carry a yard light: a building within 26 m, no lanterns there, 80 m from the last one.</summary>
        static bool T3YardWanted(Vector3 p, float m, List<Vector3> heads)
        {
            if (!TnOn || (m > 5120f && m < 5980f) || (m > 6920f && m < 8010f)) return false;
            foreach (var h in heads) { Vector3 e = h - p; e.y = 0f; if (e.sqrMagnitude < 80f * 80f) return false; }
            return T3RingDist(p) < 26f;
        }
    }
}

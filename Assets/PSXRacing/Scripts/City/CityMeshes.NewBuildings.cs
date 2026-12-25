using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE MISSING BUILDINGS OF UPTOWN (bldg144-1225, agent BLDGCLT, 2026-12-25; PSX_CITY_NEWBLD=1, OFF). Twenty places inside and beside the
    /// freeway loop where the overhead photo shows a building and the footprint export has none: an office tower beside its twin, a big church's
    /// modern halls, offices by the light rail, the grain silos by the yard, a practice hall, an old shop row. charlotte_newbld.txt
    /// (tools/city/newbld.py: outlines, heights, looks) is read after the shipped footprints and the flats, so every other building keeps its
    /// number; lawns, trees, lamps, lots and the far copies ask the map for its buildings and make room by themselves.
    /// Most wear the facade atlas like any other. What the atlas cannot say has a kind of its own, drawn here near and far:
    /// 1 windowless stone or concrete (round silos: the wall's light runs on round the curve), 2 windowless sheet metal (equipment floors,
    /// galleries), 3 an open steel tower, 4 a cooling fan's ring, 5 an air-held hall, 6 a stone hall with tall windows.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool NewBldOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NEWBLD") == "1";
        public const string NewBldResName = "charlotte_newbld";
        /// <summary>The first of them in the last map read (-1: none).</summary>
        public static int NewBldFirst = -1;
        public static string NewBldReport = "";
        /// <summary>Those a street's pavement cut into when their tile was built: cuts, or -1 left out.</summary>
        public static readonly Dictionary<int, int> NewBldCut = new Dictionary<int, int>();
        const byte NbStone = 1, NbMetal = 2, NbFrame = 3, NbFan = 4, NbTent = 5, NbHall = 6;

        /// <summary>The map's footprints with the missing buildings after them (CityMap.ParseSteps, after the flats).</summary>
        public static CityMap.Footprint[] NewBldAppend(CityMap.Footprint[] have)
        {
            NewBldFirst = -1;
            if (!NewBldOn || have == null) return have;
            var ta = Resources.Load<TextAsset>(NewBldResName);
            if (ta == null) { Debug.LogError("[City] new buildings: " + NewBldResName + ".txt is not in Resources (tools/city/newbld.py)"); return have; }
            var all = new List<CityMap.Footprint>(have);
            int last = -1, parts = 0, restyled = 0;
            float Fl(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            Vector2 Pt(string s) { int c = s.IndexOf(','); return new Vector2(Fl(s.Substring(0, c)), Fl(s.Substring(c + 1))) * CityMap.LayoutScale; }
            Color32 Col(string s) => s == "-" ? default : new Color32(byte.Parse(s.Substring(0, 2), NumberStyles.HexNumber), byte.Parse(s.Substring(2, 2), NumberStyles.HexNumber), byte.Parse(s.Substring(4, 2), NumberStyles.HexNumber), 255);
            void Look(CityMap.Footprint f, string[] w, int i) { f.style = byte.Parse(w[i]); f.use = byte.Parse(w[i + 1]); f.mat = byte.Parse(w[i + 2]); f.rhythm = byte.Parse(w[i + 3]); f.colour = Col(w[i + 4]); f.wallLook = sbyte.Parse(w[i + 5], CultureInfo.InvariantCulture); }
            foreach (string line in ta.text.Split('\n'))
            {
                if (line.Length < 2 || line[1] != ' ' || line[0] == '#') continue;
                var w = line.Trim().Split(' ');
                if (w[0] == "R")
                {
                    // a shipped building beside a new one gets the look the pair has (its middle is given, not its number)
                    var p = Pt(w[1]); int best = -1; float bestA = float.MaxValue;
                    for (int i = 0; i < have.Length; i++)
                    {
                        var g = have[i];
                        if (g.part || g.hidden || g.pts == null || g.pts.Length < 3 || Mathf.Abs(g.centre.x - p.x) > 120f || Mathf.Abs(g.centre.y - p.y) > 120f || !InPoly(g.pts, p)) continue;
                        float a = g.hu * g.hv; if (a < bestA) { bestA = a; best = i; }
                    }
                    if (best < 0) { Debug.LogError($"[City] new buildings: no shipped building at {p.x:0},{p.y:0}"); continue; }
                    Look(have[best], w, 2); have[best].noSwap = true; have[best].gable = false; restyled++;
                    continue;
                }
                bool part = w[0] == "P"; int o = part ? 2 : 1;
                var f = new CityMap.Footprint { h = Fl(w[o]), part = part, minH = part ? Fl(w[1]) : 0f, outline = part ? last : -1, noSwap = true };
                Look(f, w, o + 1);
                f.shape = byte.Parse(w[o + 7]); f.roof = byte.Parse(w[o + 8]); f.roofH = Fl(w[o + 9]);
                f.pts = new Vector2[w.Length - o - 10];
                for (int i = 0; i < f.pts.Length; i++) f.pts[i] = Pt(w[o + 10 + i]);
                CityMap.BoxOf(f);
                if (part) parts++; else last = all.Count;
                all.Add(f);
            }
            NewBldFirst = have.Length;
            Resources.UnloadAsset(ta);
            NewBldReport = $"new buildings: {all.Count - have.Length - parts} with {parts} parts from number {have.Length} on, {restyled} neighbours restyled";
            Debug.Log("[City] " + NewBldReport);
            return all.ToArray();
        }

        /// <summary>After PickFacade: the atlas column the data names, in the building's own colour (its storeys are PickFacade's).</summary>
        static void NbLook(CityMap.Footprint f, float height)
        {
            if (f.wallLook < 0 || f.wallLook == facLook) return;
            facLook = f.wallLook;
            FacadeStructure(facLook, f.rhythm, FacadeHash(f.centre), height);
            Vector3 k;
            if (f.colour.a == 255)
            {
                var m = FacadeLooks[facLook].meanLin;
                k = new Vector3(SrgbToLin(f.colour.r) / Mathf.Max(m.x, 0.02f), SrgbToLin(f.colour.g) / Mathf.Max(m.y, 0.02f), SrgbToLin(f.colour.b) / Mathf.Max(m.z, 0.02f));
                float top = Mathf.Max(k.x, Mathf.Max(k.y, k.z)); if (top > 1.99f) k *= 1.99f / top;
            }
            else { var pal = LookPalette[facLook]; k = pal[(int)((FacadeHash(f.centre) >> 8) % (uint)pal.Length)]; }
            Bucket.Tint = new Color32(TintR(k.x, facLook), TintByte(k.y), TintByte(k.z), (byte)((facLook & 7) * 32 + (Bucket.Tint.a & 31)));
        }

        // ------------------------------------------------------------------
        //  THE KINDS (EmitFootprint, after the pavement's cut: poly)
        // ------------------------------------------------------------------
        static readonly List<Vector2> nbPoly = new List<Vector2>(160);

        /// <summary>Draws a building of a kind of its own; false: one of the atlas.</summary>
        static bool NbEmit(CityMap map, TileMeshes tm, CityMap.Footprint f, List<Vector2> poly, float y0, float floor, float top)
        {
            if (f.shape == 0 || poly.Count < 3) return false;
            gfTm = tm; gfMap = map; gfDarkUv = false;
            facBase = floor; gfUvFoot = floor; Bucket.FacOn = false;
            bool partBox = f.part && f.minH > 0.05f;
            float foot = partBox ? floor + f.minH : y0;
            // (a part of the roof stands into it a little, never on it: one height for two faces is a flicker)
            if (partBox) foot -= 0.15f;
            Vector3 k = f.colour.a == 255 ? new Vector3(SrgbToLin(f.colour.r), SrgbToLin(f.colour.g), SrgbToLin(f.colour.b)) * 2f : new Vector3(1f, 1f, 1f);
            nbPoly.Clear();
            if (f.shape == NbTent || f.shape == NbFrame) nbPoly.AddRange(f.pts); else nbPoly.AddRange(poly);   // (four corners or nothing)
            bool keepNc = Bucket.NoCollide; var keepPiece = Bucket.UptownPiece; float keepV0 = gfV0;
            Bucket.UptownPiece = Vector4.zero; gfV0 = floor;   // (its boxes and panes count their height from its own floor: CityMeshes.GroundFloors.cs, PART FOOT)
            try
            {
                if (partBox) Bucket.NoCollide = true;   // what stands on a roof nobody meets
                switch (f.shape)
                {
                    case NbStone: NbBox(tm, f, foot, top, k, false, false); break;
                    case NbMetal: NbBox(tm, f, foot, top, k, true, false); break;
                    case NbHall: NbBox(tm, f, foot, top, k, false, true); break;
                    case NbFrame: NbTower(tm, f, foot, floor, top, k); break;
                    case NbFan: NbFanRing(tm, f, foot, top, k); break;
                    case NbTent: NbAirHall(tm, f, foot, floor, top, k); break;
                }
            }
            finally { Bucket.NoCollide = keepNc; Bucket.UptownPiece = keepPiece; gfV0 = keepV0; gfUvFoot = float.NaN; }
            return true;
        }

        /// <summary>The outline's wall as one strip: corners of 40 degrees and less share their light, so a silo is round.</summary>
        static void NbStrip(TileMeshes tm, float ya, float yb, bool inward = false)
        {
            var bk = GfBk; int n = nbPoly.Count;
            float u = 0f, va = (ya - gfUvFoot) / 8f, vb = (yb - gfUvFoot) / 8f;
            var tl = Bucket.NoCollide ? (bk.tn ??= new List<int>(256)) : bk.t;
            Vector2 Dir(int i) => (nbPoly[(i + 1) % n] - nbPoly[i]).normalized;
            void Add(Vector2 p, float uu)
            {
                bk.v.Add(new Vector3(p.x - tm.origin.x, ya, p.y - tm.origin.z)); bk.v.Add(new Vector3(p.x - tm.origin.x, yb, p.y - tm.origin.z));
                bk.uv.Add(new Vector2(uu, va)); bk.uv.Add(new Vector2(uu, vb));
                bk.col.Add(Bucket.Tint); bk.col.Add(Bucket.Tint); bk.fac.Add(Bucket.UptownPiece); bk.fac.Add(Bucket.UptownPiece);
            }
            bool open = false;
            for (int i = 0; i < n; i++)
            {
                var a = nbPoly[i]; var c = nbPoly[(i + 1) % n]; float len = Vector2.Distance(a, c);
                if (len < 0.02f) continue;
                if (!open) Add(a, u);
                u += len * 0.5f;
                Add(c, u);
                int q = bk.v.Count - 4, t0 = tl.Count;   // a low, a high, c low, c high
                // (the outline runs counter-clockwise: outside is to the right of a -> c)
                if (!inward) { tl.Add(q); tl.Add(q + 1); tl.Add(q + 3); tl.Add(q); tl.Add(q + 3); tl.Add(q + 2); }
                else { tl.Add(q); tl.Add(q + 3); tl.Add(q + 1); tl.Add(q); tl.Add(q + 2); tl.Add(q + 3); }
                ProvHook?.Invoke(bk, tl, t0);
                open = Vector2.Dot(Dir(i), Dir((i + 1) % n)) > 0.766f;
            }
        }

        /// <summary>A windowless body (stone, concrete or sheet metal), or a stone hall with tall windows; roofs: flat, sunk behind its wall (roofH), or a pyramid.</summary>
        static void NbBox(TileMeshes tm, CityMap.Footprint f, float y0, float top, Vector3 k, bool metal, bool windows)
        {
            void Skin(float m) { if (metal) GfMetal(k * m); else GfStone(k * m); }
            float eave = f.roof == 1 ? top - f.roofH : top;
            float cap = Mathf.Min(0.45f, (eave - y0) * 0.1f);
            Skin(1f); NbStrip(tm, y0, eave - cap);
            Skin(metal ? 0.72f : 1.12f); NbStrip(tm, eave - cap, eave);   // the coping
            if (f.roof == 1)
            {
                // a slate pyramid from the eaves to one point over the middle
                Vector2 mid = Vector2.zero; foreach (var p in nbPoly) mid += p; mid /= nbPoly.Count;
                GfStone(new Vector3(0.36f, 0.39f, 0.44f));
                for (int i = 0; i < nbPoly.Count; i++)
                {
                    var a = nbPoly[i]; var c = nbPoly[(i + 1) % nbPoly.Count]; var d = c - a; if (d.sqrMagnitude < 0.01f) continue;
                    float slope = Mathf.Sqrt(Vector2.SqrMagnitude((a + c) * 0.5f - mid) + f.roofH * f.roofH);
                    Vector3 A = L(a, eave, tm), C = L(c, eave, tm), M = L(mid, top, tm); float u = d.magnitude * 0.5f;
                    var out3 = new Vector3(d.y, 0.7f * d.magnitude, -d.x);
                    if (Vector3.Dot(Vector3.Cross(M - A, C - A), out3) >= 0f) GfBk.Tri(A, C, M, new Vector2(0f, 0f), new Vector2(u, 0f), new Vector2(u * 0.5f, slope / 8f));
                    else GfBk.Tri(A, M, C, new Vector2(0f, 0f), new Vector2(u * 0.5f, slope / 8f), new Vector2(u, 0f));
                }
            }
            else
            {
                float roofY = eave - Mathf.Max(f.roofH, f.minH > 0.05f ? 0f : 0.35f);
                if (roofY < eave - 0.05f) { Skin(0.9f); NbStrip(tm, roofY, eave, true); }
                EarcutInto(buckets[(int)Slot.RoofFlat], nbPoly, roofY, tm.origin, RoofFlatM);
            }
            if (windows && !proxyBuild && !skylineBuild) NbHallWindows(f, eave);
        }

        /// <summary>Tall windows in a stone hall's straight walls, one every six or seven metres, each in a dark metal frame, and a door in the longest wall's middle bay.</summary>
        static void NbHallWindows(CityMap.Footprint f, float eave)
        {
            float F = facBase, H = eave - F; int n = nbPoly.Count, longest = 0; float best = 0f;
            for (int i = 0; i < n; i++) { float l = Vector2.Distance(nbPoly[i], nbPoly[(i + 1) % n]); if (l > best) { best = l; longest = i; } }
            float sill = H > 8f ? 2.4f : 1.1f, head = Mathf.Max(sill + 1.4f, H - (H > 8f ? 3.2f : 1.3f)), half = H > 8f ? 0.75f : 0.9f;
            bool keep = Bucket.NoCollide; Bucket.NoCollide = true;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    var a = nbPoly[i]; var c = nbPoly[(i + 1) % n]; float len = Vector2.Distance(a, c);
                    if (len < 7f) continue;
                    gfA = a; gfD = (c - a) / len; gfN = new Vector2(gfD.y, -gfD.x); gfLen = len;
                    int bays = Mathf.Max(1, Mathf.RoundToInt(len / 6.5f)); float w = len / bays;
                    for (int b = 0; b < bays; b++)
                    {
                        float s = (b + 0.5f) * w;
                        bool door = i == longest && b == bays / 2;
                        float lo = door ? 0.05f : sill, hi = door ? 2.6f : head, hw = door ? 1.1f : half;
                        if (door && H > 6f) { GfMetal(new Vector3(0.30f, 0.31f, 0.33f)); GfBox(s - 1.9f, s + 1.9f, 0f, 1.5f, F + 2.9f, F + 3.15f, 1 | 4 | 8 | 16 | 32); }
                        GfMetal(new Vector3(0.30f, 0.31f, 0.33f));
                        GfBox(s - hw - 0.09f, s + hw + 0.09f, 0f, 0.07f, F + lo - (door ? 0f : 0.09f), F + hi + 0.09f, 1 | 4 | 8 | 16 | 32);
                        GfGlass(s - hw, s + hw, 0.08f, F + lo, F + hi, LookBlue, new Vector3(1.05f, 1.10f, 1.20f), Mathf.Max(1f, (hi - lo) / 3.5f), hw);
                    }
                }
            }
            finally { Bucket.NoCollide = keep; }
        }

        /// <summary>A square steel bar between two points (map x, height, map z).</summary>
        static void NbBar(TileMeshes tm, Vector3 a, Vector3 b, float w)
        {
            var d = (b - a).normalized; var s = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var t = Vector3.Cross(d, s);
            float h = w * 0.5f, len = Vector3.Distance(a, b);
            Vector3 o = new Vector3(tm.origin.x, 0f, tm.origin.z);
            for (int i = 0; i < 4; i++)
            {
                Vector3 n = i == 0 ? s : i == 1 ? t : i == 2 ? -s : -t, m = i % 2 == 0 ? t : s;
                Vector3 p = n * h + m * h - o, q = n * h - m * h - o;
                GfBk.Face(a + p, b + p, b + q, a + q, n, new Vector2(0f, 0f), new Vector2(0f, len / 8f), new Vector2(w * 0.5f, len / 8f), new Vector2(w * 0.5f, 0f));
            }
        }

        /// <summary>The silos' head house: a steel tower of four corner posts, a floor of beams every five metres with a brace in each bay, the
        /// closed leg of the bucket lift up its middle, a stair up one side and a sheet-metal house on top.</summary>
        static void NbTower(TileMeshes tm, CityMap.Footprint f, float y0, float floor, float top, Vector3 k)
        {
            if (nbPoly.Count != 4) { NbBox(tm, f, y0, top, k, true, false); return; }
            float house = top - 5f; int fl = Mathf.Max(2, Mathf.RoundToInt((house - floor) / 5f)); float step = (house - floor) / fl;
            Vector2 mid = Vector2.zero; foreach (var p in nbPoly) mid += p; mid *= 0.25f;
            Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);
            Vector2 In(int i, float m) => Vector2.MoveTowards(nbPoly[i & 3], mid, m);
            GfMetal(k * 0.8f);
            for (int i = 0; i < 4; i++) NbBar(tm, At(In(i, 0.2f), y0), At(In(i, 0.2f), house), 0.34f);
            // the lift's leg
            var keepPoly = nbPoly.ToArray();
            nbPoly.Clear(); for (int i = 0; i < 4; i++) nbPoly.Add(Vector2.Lerp(mid, keepPoly[i], 0.30f));
            GfMetal(k * 1.05f); NbStrip(tm, y0, house);
            nbPoly.Clear(); nbPoly.AddRange(keepPoly);
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            for (int l = 1; l <= fl; l++)
            {
                float y = floor + step * l;
                GfMetal(k * 0.8f);
                for (int i = 0; i < 4; i++)
                {
                    NbBar(tm, At(In(i, 0.2f), y), At(In(i + 1, 0.2f), y), 0.26f);
                    if (skylineBuild) continue;
                    bool up = ((l + i) & 1) == 0;
                    NbBar(tm, At(In(up ? i : i + 1, 0.2f), y - step), At(In(up ? i + 1 : i, 0.2f), y), 0.14f);
                }
                if (skylineBuild) continue;
                // the floor's grating, and the stair: a flight along the first side, turning every floor
                GfMetal(k * 0.45f);
                Vector3 A = L(In(0, 0.3f), y, tm), B = L(In(1, 0.3f), y, tm), C = L(In(2, 0.3f), y, tm), D = L(In(3, 0.3f), y, tm);
                GfBk.Up(A, B, C, D, Vector2.zero, new Vector2(3f, 0f), new Vector2(3f, 1f), new Vector2(0f, 1f));
                Vector3 e = Vector3.down * 0.1f;
                GfBk.Down(A + e, B + e, C + e, D + e, Vector2.zero, new Vector2(3f, 0f), new Vector2(3f, 1f), new Vector2(0f, 1f));
                Vector2 s0 = In(0, 0.2f), s1 = In(1, 0.2f), side = (s1 - s0).normalized, outw = new Vector2(side.y, -side.x) * 0.55f;
                var lo = At(((l & 1) == 0 ? s0 : s1) + outw, y - step); var hi = At(((l & 1) == 0 ? s1 : s0) + outw, y);
                NbBar(tm, lo, hi, 0.30f);
                NbBar(tm, lo + Vector3.up * 1.05f, hi + Vector3.up * 1.05f, 0.07f);
            }
            Bucket.NoCollide = nc;
            // the house on top: closed, with a flat roof and a floor to be seen from below
            GfMetal(k); NbStrip(tm, house, top);
            EarcutInto(buckets[(int)Slot.RoofFlat], nbPoly, top, tm.origin, RoofFlatM);
            GfMetal(k * 0.5f);
            GfBk.Down(L(nbPoly[0], house, tm), L(nbPoly[1], house, tm), L(nbPoly[2], house, tm), L(nbPoly[3], house, tm), Vector2.zero, new Vector2(3f, 0f), new Vector2(3f, 1f), new Vector2(0f, 1f));
        }

        /// <summary>A cooling fan: its round shroud, the dark throat and five blades.</summary>
        static void NbFanRing(TileMeshes tm, CityMap.Footprint f, float y0, float top, Vector3 k)
        {
            GfStone(k); NbStrip(tm, y0, top);
            GfStone(k * 0.7f); NbStrip(tm, top - 0.5f, top, true);
            Vector2 c = f.centre; float r = f.hu * 0.94f;
            GfMetal(new Vector3(0.36f, 0.37f, 0.38f));
            var bk = GfBk; float y = top - 0.5f; int n = nbPoly.Count;
            for (int i = 0; i < n; i++) bk.Face(L(c, y, tm), L(nbPoly[i], y, tm), L((nbPoly[i] + nbPoly[(i + 1) % n]) * 0.5f, y, tm), L(nbPoly[(i + 1) % n], y, tm), Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            if (skylineBuild) return;
            GfMetal(new Vector3(1.1f, 1.1f, 1.08f));
            float turn = (FacadeHash(c) & 255) / 255f * Mathf.PI;
            for (int b = 0; b < 5; b++)
            {
                float a = turn + b * Mathf.PI * 0.4f; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var s = new Vector2(-d.y, d.x);
                bk.Up(L(c + d * 0.3f - s * 0.16f, y + 0.26f, tm), L(c + d * r - s * 0.34f, y + 0.18f, tm), L(c + d * r + s * 0.34f, y + 0.34f, tm), L(c + d * 0.3f + s * 0.16f, y + 0.30f, tm),
                      Vector2.zero, new Vector2(1f, 0f), new Vector2(1f, 0.1f), new Vector2(0f, 0.1f));
            }
        }

        /// <summary>The air-held hall: one white skin over the plan's four corners, steep at the foot and round over the top, its ridge from the
        /// middle of the first side to the middle of the third.</summary>
        static void NbAirHall(TileMeshes tm, CityMap.Footprint f, float y0, float floor, float top, Vector3 k)
        {
            if (nbPoly.Count != 4) { NbBox(tm, f, y0, top, k, false, false); return; }
            int N = skylineBuild ? 8 : 24; float H = top - floor;
            GfStone(k * 0.5f);
            NbStrip(tm, y0, floor + 0.25f);   // the concrete curb it is held down on
            GfStone(k);
            var bk = GfBk; int v0 = bk.v.Count;
            float Arc(float t, float p) { float x = Mathf.Abs(t * 2f - 1f); return Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(x, p)), 0.5f); }
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    float s = (float)i / N, t = (float)j / N;
                    // more rows at the foot, where it bends most
                    s = 0.5f - 0.5f * Mathf.Cos(s * Mathf.PI); t = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);
                    var p = Vector2.Lerp(Vector2.Lerp(nbPoly[0], nbPoly[1], s), Vector2.Lerp(nbPoly[3], nbPoly[2], s), t);
                    float y = floor + 0.25f + (H - 0.25f) * Arc(s, 2.2f) * Arc(t, 4.5f);
                    bk.v.Add(L(p, y, tm)); bk.uv.Add(new Vector2(s * 32f, t * 8f)); bk.col.Add(Bucket.Tint); bk.fac.Add(Vector4.zero);
                }
            var tl = Bucket.NoCollide ? (bk.tn ??= new List<int>(256)) : bk.t; int W = N + 1, from = tl.Count;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = v0 + j * W + i, b = a + 1, c = a + W, d = c + 1;   // counter-clockwise plan: a -> b along the first side, a -> c across
                    tl.Add(a); tl.Add(c); tl.Add(b); tl.Add(b); tl.Add(c); tl.Add(d);
                }
            ProvHook?.Invoke(bk, tl, from);
        }
    }
}

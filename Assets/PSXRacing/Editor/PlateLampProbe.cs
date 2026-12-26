using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CARS-1219 (owner 12-19, slides 2 and 10).
    ///
    /// <see cref="PopUpRoles"/>: for every shell with a lamp control map, which of its triangles the map lights as a REAR
    /// lamp (R running / G brake) while they stand in the front half of the car - the pop-up pods' red glow in the intro
    /// race. Read from the map at every triangle's own texels, both bodies (lamps down, lamps up).
    ///
    /// <see cref="Measure"/>: the licence plate's place on every shell's tail - the flat upright panel on the car's centre
    /// line nearest under the tail-lamp line - written to Scripts/PlateLamps.Table.cs (CarLights' plate lamp).
    /// </summary>
    public static class PlateLampProbe
    {
        const string MapDir = "Assets/PSXRacing/Resources/CarLights/";

        internal static Color32[] LoadMap(string key, out int w, out int h)
        {
            w = h = 0;
            string p = MapDir + key + "_lightmask.png";
            if (!File.Exists(p)) p = MapDir + key + "_lightmask_rg.png";
            if (!File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(p));
            w = t.width; h = t.height;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>The map's rear strength (max of R, G) over a triangle: its centroid and its three corners pulled a
        /// third of the way in.</summary>
        static float RearOn(Color32[] px, int w, int h, CarLampFinder.Tri t, out bool brake)
        {
            float best = 0f; brake = false;
            Vector2 c = (t.ua + t.ub + t.uc) / 3f;
            foreach (var uv in new[] { c, Vector2.Lerp(t.ua, c, 0.34f), Vector2.Lerp(t.ub, c, 0.34f), Vector2.Lerp(t.uc, c, 0.34f) })
            {
                int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * w), 0, w - 1);
                int y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * h), 0, h - 1);
                var p = px[y * w + x];
                float v = Mathf.Max(p.r, p.g) / 255f;
                if (p.g > 25) brake = true;
                best = Mathf.Max(best, v);
            }
            return best;
        }

        public static void PopUpRoles()
        {
            var sb = new StringBuilder("[PlateLampProbe] rear-lamp texels in the FRONT half (car frame z > 0):\n");
            int bad = 0;
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null) continue;
                var px = LoadMap(def.key, out int w, out int h);
                if (px == null) continue;
                foreach (var mesh in new[] { def.bodyMesh, def.lampsUpMesh })
                {
                    if (mesh == null) continue;
                    var tris = CarLampFinder.RigTris(def, mesh, null);
                    float area = 0f, brakeArea = 0f, totalRear = 0f; int n = 0;
                    var bb = new Bounds(); bool any = false;
                    foreach (var t in tris)
                    {
                        float on = RearOn(px, w, h, t, out bool brk);
                        if (on < 0.1f) continue;
                        totalRear += t.area;
                        Vector3 c = (t.a + t.b + t.c) / 3f;
                        if (c.z <= 0f) continue;
                        n++; area += t.area; if (brk) brakeArea += t.area;
                        if (!any) { bb = new Bounds(c, Vector3.zero); any = true; } else bb.Encapsulate(c);
                    }
                    string which = mesh == def.lampsUpMesh ? "UP  " : "DOWN";
                    sb.AppendLine($"  {def.key,-22} {which} rear-lit {totalRear * 1e4f,7:0} cm2, of it in front {area * 1e4f,6:0} cm2 ({n} tris, brake {brakeArea * 1e4f:0} cm2)" +
                                  (any ? $" at {bb.center.x:0.00},{bb.center.y:0.00},{bb.center.z:0.00} size {bb.size.x:0.00}x{bb.size.y:0.00}x{bb.size.z:0.00}" : ""));
                    if (area > 0f) bad++;
                }
            }
            sb.AppendLine($"  bodies with rear lamp texels in front: {bad}");
            Debug.Log(sb.ToString());
        }

        const string TablePath = "Assets/PSXRacing/Scripts/PlateLamps.Table.cs";

        /// <summary>The plate's place on one shell, in the car's frame: rays from behind along the centre line every
        /// centimetre; the plate is the flat upright run (facing back, depth steady) nearest the tail-lamp line from
        /// below, centred on it (a plate's 15 cm in a longer flat panel sits a hand under the lamps).</summary>
        static bool PlateOf(CarModelDef def, out Vector3 pos, out Vector3 nrm, out string how)
        {
            pos = nrm = Vector3.zero; how = "";
            var tris = CarLampFinder.RigTris(def, def.bodyMesh, null);
            if (tris.Count == 0) { how = "no mesh"; return false; }
            float tailY = def.tailLampSize.x > 0f ? def.tailLamp.y : 0.75f;
            const float Step = 0.01f;
            float lo = Mathf.Max(0.18f, tailY - 0.50f), hi = tailY + 0.12f;
            int n = Mathf.CeilToInt((hi - lo) / Step) + 1;
            var hz = new float[n]; var hn = new Vector3[n]; var ok = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float y = lo + i * Step;
                if (CarLampFinder.Raycast(tris, new Vector3(0f, y, -10f), Vector3.forward, out var hit, out var nn))
                { hz[i] = hit.z; hn[i] = nn; ok[i] = nn.z < -0.80f; }
            }
            // runs of facing samples whose depth changes under 7 mm a centimetre
            int bestA = -1, bestB = -1; float bestScore = float.MaxValue;
            int a = 0;
            while (a < n)
            {
                if (!ok[a]) { a++; continue; }
                int b = a;
                while (b + 1 < n && ok[b + 1] && Mathf.Abs(hz[b + 1] - hz[b]) < 0.007f) b++;
                float len = (b - a + 1) * Step;
                // (round 2) checked: the FD's plate recess IS the lower bumper face that leans to the ground (its dark
                // recess shows there by day), so a face turned down is kept
                if (len >= 0.10f)
                {
                    float mid = lo + (a + b) * 0.5f * Step;
                    float target = tailY - 0.06f;
                    float score = Mathf.Abs(mid - target) - Mathf.Min(len, 0.2f) * 0.5f;
                    if (score < bestScore) { bestScore = score; bestA = a; bestB = b; }
                }
                a = b + 1;
            }
            int c;
            if (bestA >= 0)
            {
                float runLo = lo + bestA * Step, runHi = lo + bestB * Step;
                float y = (runHi - runLo) > 0.22f ? Mathf.Clamp(tailY - 0.06f, runLo + 0.08f, runHi - 0.08f) : (runLo + runHi) * 0.5f;
                c = Mathf.Clamp(Mathf.RoundToInt((y - lo) / Step), bestA, bestB);
                how = $"flat run {runLo:0.00}..{runHi:0.00}";
            }
            else
            {
                c = Mathf.Clamp(Mathf.RoundToInt((tailY - 0.08f - lo) / Step), 0, n - 1);
                while (c > 0 && hz[c] == 0f) c--;
                if (hz[c] == 0f) { how = "no hit"; return false; }
                how = "NO FLAT RUN (under the lamps)";
            }
            pos = new Vector3(0f, lo + c * Step, hz[c]);
            nrm = hn[c]; nrm.x = 0f;
            if (nrm.sqrMagnitude < 1e-4f || nrm.z > -0.5f) nrm = Vector3.back;
            nrm.Normalize();
            return true;
        }

        /// <summary>Measure every shell's plate and write the table CarLights reads (PlateLamps.Table.cs).</summary>
        /// <summary>(round 3) The plate the shell's own ART shows, or its empty recess: rays from behind over the tail
        /// (every 1.2 cm, x within 0.45 m of the centre line), each hit's texel on the shell's first sheet. A plate is a
        /// connected patch of pale, unsaturated texels clearly lighter than the tail around it, of plate size and
        /// proportion, near the centre line; a recess the same in dark texels. Car frame; false when neither.</summary>
        static bool ArtPlateOf(CarModelDef def, out Vector3 pos, out Vector3 nrm, out Vector2 size, out string how)
            => ArtPlateOf(def, out pos, out nrm, out size, out _, out how);

        /// <summary>(PLATES-1220) ... and the holder: where the shell's own plate ART is bigger than a US plate (a
        /// European or Japanese plate drawn on the shell), the code plate is a US plate centred on it and a black
        /// plastic holder the art's size covers the art. Plate art may sit off the centre line (the van's on its left door).</summary>
        static bool ArtPlateOf(CarModelDef def, out Vector3 pos, out Vector3 nrm, out Vector2 size, out Vector2 holder, out string how)
        {
            pos = nrm = Vector3.zero; size = Vector2.zero; holder = Vector2.zero; how = "";
            var all = CarLampFinder.RigTris(def, def.bodyMesh, null);
            var sheets = CarLampFinder.LoadSheets(def);
            if (all.Count == 0 || sheets.Count == 0) { how = "no mesh/sheet"; return false; }
            float minZ = float.MaxValue; foreach (var t in all) minZ = Mathf.Min(minZ, Mathf.Min(t.a.z, Mathf.Min(t.b.z, t.c.z)));
            var tris = new List<CarLampFinder.Tri>();
            foreach (var t in all)
            {
                Vector3 c = (t.a + t.b + t.c) / 3f;
                if (c.z < minZ + 0.7f && Mathf.Abs(c.x) < 0.7f) tris.Add(t);
            }
            const float St = 0.012f, X0 = -0.70f, Y0 = 0.12f;
            int nx = Mathf.RoundToInt(1.4f / St) + 1, ny = Mathf.RoundToInt(1.25f / St) + 1;
            var hz = new float[nx, ny]; var hn = new Vector3[nx, ny]; var lum = new float[nx, ny]; var sat = new float[nx, ny]; var col = new Color[nx, ny];
            var ok = new bool[nx, ny];
            var lums = new List<float>();
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    var o = new Vector3(X0 + i * St, Y0 + j * St, minZ - 5f);
                    if (!RayUV(tris, o, Vector3.forward, out var hit, out var n, out var uv)) continue;
                    if (n.z > -0.45f || hit.z > minZ + 0.6f) continue;
                    var c = CarLampFinder.Texel(sheets[0], uv);
                    float hi = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), lo = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                    ok[i, j] = true; hz[i, j] = hit.z; hn[i, j] = n; col[i, j] = c;
                    lum[i, j] = 0.30f * c.r + 0.59f * c.g + 0.11f * c.b; sat[i, j] = hi > 0.02f ? (hi - lo) / hi : 0f;
                    lums.Add(lum[i, j]);
                }
            if (lums.Count < 50) { how = "tail not hit"; return false; }
            lums.Sort();
            float med = lums[lums.Count / 2];
            // the body's own colour: the median of every tail texel, per channel
            var rs = new List<float>(); var gs = new List<float>(); var bs = new List<float>();
            for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) if (ok[i, j]) { rs.Add(col[i, j].r); gs.Add(col[i, j].g); bs.Add(col[i, j].b); }
            rs.Sort(); gs.Sort(); bs.Sort();
            var bodyC = new Color(rs[rs.Count / 2], gs[gs.Count / 2], bs[bs.Count / 2]);
            float tailY = def.tailLampSize.x > 0f ? def.tailLamp.y : 0.75f;
            float Dist(Color x, Color y) => Mathf.Max(Mathf.Abs(x.r - y.r), Mathf.Max(Mathf.Abs(x.g - y.g), Mathf.Abs(x.b - y.b)));
            // (round 3) colour regions: a patch of one colour of plate size and proportion near the centre line, not the
            // body's colour. A pale unsaturated one (or a yellow / orange plate) is the shell's PLATE ART; any other
            // (dark, grey, a body-coloured frame's inside) its RECESS. Art wins; then the patch most unlike the body.
            var seen = new bool[nx, ny];
            float bestScore = 0f; bool bestArt = false; int bi0 = 0, bi1 = 0, bj0 = 0, bj1 = 0; float bestZ = 0f; Vector3 bestN = Vector3.zero; Color bestC = default;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    if (seen[i, j] || !ok[i, j]) continue;
                    var seed = col[i, j];
                    var stack = new Stack<(int, int)>(); stack.Push((i, j)); seen[i, j] = true;
                    int i0 = i, i1 = i, j0 = j, j1 = j, cnt = 0; float zMin = float.MaxValue; Vector3 ns = Vector3.zero;
                    float cr = 0f, cg = 0f, cb = 0f;
                    while (stack.Count > 0)
                    {
                        var (a2, b2) = stack.Pop(); cnt++; zMin = Mathf.Min(zMin, hz[a2, b2]); ns += hn[a2, b2];
                        cr += col[a2, b2].r; cg += col[a2, b2].g; cb += col[a2, b2].b;
                        i0 = Mathf.Min(i0, a2); i1 = Mathf.Max(i1, a2); j0 = Mathf.Min(j0, b2); j1 = Mathf.Max(j1, b2);
                        foreach (var (da, db) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int u = a2 + da, v = b2 + db;
                            if (u < 0 || v < 0 || u >= nx || v >= ny || seen[u, v] || !ok[u, v] || Dist(col[u, v], seed) > 0.075f) continue;
                            seen[u, v] = true; stack.Push((u, v));
                        }
                    }
                    var mc = new Color(cr / cnt, cg / cnt, cb / cnt);
                    float w = (i1 - i0 + 1) * St, h = (j1 - j0 + 1) * St, cxm = X0 + (i0 + i1) * 0.5f * St, cym = Y0 + (j0 + j1) * 0.5f * St;
                    float fill = cnt / (float)((i1 - i0 + 1) * (j1 - j0 + 1)), asp = w / h;
                    if (w < 0.17f || w > 0.62f || h < 0.07f || h > 0.27f || asp < 1.3f || asp > 5.4f || Mathf.Abs(cxm) > 0.50f || fill < 0.6f) continue;
                    if (cym > tailY + 0.10f || i0 == 0 || i1 == nx - 1) continue;
                    float diff = Dist(mc, bodyC);
                    if (diff < 0.08f) continue;
                    float hi = Mathf.Max(mc.r, Mathf.Max(mc.g, mc.b)), lo = Mathf.Min(mc.r, Mathf.Min(mc.g, mc.b));
                    float sat2 = hi > 0.02f ? (hi - lo) / hi : 0f, l = 0.30f * mc.r + 0.59f * mc.g + 0.11f * mc.b;
                    bool art = (l > 0.50f && sat2 < 0.25f) || (mc.r > 0.5f && mc.g > 0.38f && mc.b < 0.30f && sat2 > 0.4f);
                    if (!art && (Mathf.Abs(cxm) > 0.22f || asp > 4.2f)) continue;   // only plate ART may sit off the centre or be a long European plate (PLATES-1220)
                    if (art && (w < 0.22f || h < 0.09f)) continue;         // a lamp's amber or a badge is not a plate
                    if (art && asp > 4.2f && !(mc.r > 0.5f && mc.g > 0.38f && mc.b < 0.30f)) continue;   // only a YELLOW plate is that long (a pale strip on a bumper is not)
                    if (!art && Mathf.Abs(cxm) > 0.12f) continue;         // a recess sits on the centre line
                    float score = (art ? 10f : 0f) + diff + fill * 0.2f;
                    if (score > bestScore) { bestScore = score; bestArt = art; bi0 = i0; bi1 = i1; bj0 = j0; bj1 = j1; bestZ = zMin; bestN = ns / cnt; bestC = mc; }
                }
            if (bestScore <= 0f) { how = $"no plate art or recess (body {bodyC.r:0.00},{bodyC.g:0.00},{bodyC.b:0.00})"; return false; }
            {
                float cy = Y0 + (bj0 + bj1) * 0.5f * St, cx = X0 + (bi0 + bi1) * 0.5f * St;
                nrm = bestN; nrm.x = 0f; nrm.Normalize();
                pos = new Vector3(cx, cy, bestZ);
                size = new Vector2((bi1 - bi0 + 1) * St, (bj1 - bj0 + 1) * St);
                if (!bestArt) size = new Vector2(Mathf.Min(size.x * 0.92f, PlateLamps.PlateSize.x), Mathf.Min(size.y * 0.90f, PlateLamps.PlateSize.y));
                else
                {
                    // (PLATES-1220) always a US plate; a holder covers art bigger than one (edge texels too)
                    var art = size + new Vector2(0.02f, 0.02f);
                    if (art.x > PlateLamps.PlateSize.x + 0.012f || art.y > PlateLamps.PlateSize.y + 0.012f)
                        holder = new Vector2(Mathf.Max(art.x, PlateLamps.PlateSize.x + 0.02f), Mathf.Max(art.y, PlateLamps.PlateSize.y + 0.02f));
                    size = art.x < PlateLamps.PlateSize.x && art.y < PlateLamps.PlateSize.y ? art : PlateLamps.PlateSize;
                }
                how = (bestArt ? "PLATE ART " : "RECESS ") + $"{size.x:0.00}x{size.y:0.00} at x {cx:0.00} colour {bestC.r:0.00},{bestC.g:0.00},{bestC.b:0.00}";
                return true;
            }
        }

        internal static bool RayUV(List<CarLampFinder.Tri> tris, Vector3 o, Vector3 dir, out Vector3 hit, out Vector3 n, out Vector2 uv)
        {
            hit = n = Vector3.zero; uv = Vector2.zero;
            float best = float.MaxValue;
            foreach (var t in tris)
            {
                Vector3 e1 = t.b - t.a, e2 = t.c - t.a;
                Vector3 p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                Vector3 s0 = o - t.a;
                float u = Vector3.Dot(s0, p) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s0, e1);
                float v = Vector3.Dot(dir, q) * inv;
                if (v < 0f || u + v > 1f) continue;
                float d = Vector3.Dot(e2, q) * inv;
                if (d > 0f && d < best) { best = d; hit = o + dir * d; n = t.n; uv = t.ua * (1f - u - v) + t.ub * u + t.uc * v; }
            }
            return best < float.MaxValue;
        }

        /// <summary>(PLATES-1220) Shells whose plate the art and recess rules cannot find, placed where the real car
        /// carries it (height of the plate's centre in the car frame, on the centre line): the 97 liftback (Supra) in
        /// the wide black recess of its bumper, the 911-shape coupes on the bumper under the lamp bar (not on the bar),
        /// the bus on its engine lid at the lamps' height (not on the door glass line).</summary>
        static readonly Dictionary<string, float> HandY = new Dictionary<string, float>
        {
            { "gt_liftback_97", 0.52f },
            { "flatsix_coupe", 0.27f },
            { "flatsix_coupe_87", 0.27f },
            { "classic_van", 0.68f },
            { "gt_coupe_92", 0.456f },   // cars2-1222: the black plate recess in the bumper (the flat-panel rule took the red panel between the lamps)
            { "lux_coupe_97", 0.423f },  // cars2-1222: v13, the recess in the bumper (as v03; the rule took the boot lid)
            { "mustang_67", 0.40f },   // a 67 fastback: the cap in the lamp panel, the plate under the bumper (as pony_fastback_69)
        };

        /// <summary>(PLATES-1220) Shells whose own plate ART the colour rule cannot see (a European plate on a speckled or
        /// two-tone sheet): the art's centre x, y and its size, read off the day sheet. The code plate goes on its centre
        /// and a black holder its size covers it (US-market cars wore a US plate on an adapter there).</summary>
        static readonly Dictionary<string, Vector4> HandArt = new Dictionary<string, Vector4>
        {
            { "ford_transit", new Vector4(-0.35f, 0.73f, 0.50f, 0.15f) },
            { "volvo_estate", new Vector4(0.00f, 0.74f, 0.53f, 0.17f) },
            { "audi_saloon", new Vector4(0.00f, 0.66f, 0.44f, 0.16f) },
            { "euro_hatch", new Vector4(0.00f, 0.39f, 0.60f, 0.15f) },   // its pale European plate on the lower bumper (round 3 put ours above it)
        };

        /// <summary>The panel at height y on the centre line: the hit and the normal of the face there.</summary>
        static bool HandPlate(CarModelDef def, float y, out Vector3 pos, out Vector3 nrm, out string how) => HandPlate(def, 0f, y, out pos, out nrm, out how);
        static bool HandPlate(CarModelDef def, float x, float y, out Vector3 pos, out Vector3 nrm, out string how)
        {
            pos = nrm = Vector3.zero; how = "";
            var tris = CarLampFinder.RigTris(def, def.bodyMesh, null);
            if (tris.Count == 0 || !CarLampFinder.Raycast(tris, new Vector3(x, y, -10f), Vector3.forward, out var hit, out var n)) { how = "HAND: no hit"; return false; }
            // the plate's top and bottom edges must touch the panel too: the frontmost of the three
            float zMin = hit.z;
            foreach (float dy in new[] { -0.07f, 0.07f })
                if (CarLampFinder.Raycast(tris, new Vector3(x, y + dy, -10f), Vector3.forward, out var h2, out _)) zMin = Mathf.Min(zMin, h2.z);
            nrm = n; nrm.x = 0f;
            if (nrm.sqrMagnitude < 1e-4f || nrm.z > -0.5f) nrm = Vector3.back;
            nrm.Normalize();
            pos = new Vector3(x, y, zMin);
            how = $"HAND (the real car's place) y {y:0.00}";
            return true;
        }

        /// (cars3-1222) A shell that has rows keeps them: the owner's fleet was put into its seats offline, square on and from the
        /// chase camera, by tools/plate-check.py --place (the gate for every build; the rules here left 37 of 72 plates cut, small
        /// or beside their recess). For a new shell: measure here, then run the check, then --place where it fails. A row
        /// deleted from the table is measured anew.
        public static void Measure()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var rows = new StringBuilder();
            var log = new StringBuilder("[PlateLampProbe] plates:\n");
            int okN = 0, all = 0;
            PlateLamps.Measured = new Dictionary<string, Vector4>();
            PlateLamps.MeasuredB = new Dictionary<string, Vector4>();
            PlateLamps.MeasuredH = new Dictionary<string, Vector4>();
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null || def.bodyMesh == null) continue;
                all++;
                Vector3 p, nn; Vector2 sz, hold = Vector2.zero; string how;
                if (PlateLamps.For(def.key, out p, out nn, out sz, out hold)) how = "KEPT (tools/plate-check.py)";
                else if (HandY.TryGetValue(def.key, out float handY) && HandPlate(def, handY, out p, out nn, out how))
                    sz = PlateLamps.PlateSize;
                else if (HandArt.TryGetValue(def.key, out var ha) && HandPlate(def, ha.x, ha.y, out p, out nn, out how))
                {
                    sz = PlateLamps.PlateSize; hold = new Vector2(ha.z, ha.w);
                    how = $"HAND ART (its own European plate art, under a holder {ha.z:0.00}x{ha.w:0.00}) at x {ha.x:0.00} y {ha.y:0.00}";
                }
                else if (!ArtPlateOf(def, out p, out nn, out sz, out hold, out how))
                {
                    string why = how;
                    if (!PlateOf(def, out p, out nn, out how)) { log.AppendLine($"  {def.key,-24} -- {why}; {how}"); continue; }
                    sz = PlateLamps.PlateSize;
                    how = "FLAT PANEL rule (" + why + "): " + how;
                }
                okN++;
                PlateLamps.Measured[def.key] = new Vector4(p.y, p.z, nn.y, nn.z);
                PlateLamps.MeasuredB[def.key] = new Vector4(p.x, sz.x, sz.y, 0f);
                if (hold.x > 0f) PlateLamps.MeasuredH[def.key] = new Vector4(hold.x, hold.y, 0f, 0f);
                log.AppendLine($"  {def.key,-24} y {p.y:0.00} z {p.z:0.00} n {nn.y:0.00},{nn.z:0.00}  tail lamp y {def.tailLamp.y:0.00}  {how}");
                rows.AppendLine(string.Format(inv, "            {{ \"{0}\", new Vector4({1:0.000}f, {2:0.000}f, {3:0.000}f, {4:0.000}f) }},",
                    def.key, p.y, p.z, nn.y, nn.z));
                rows.AppendLine(string.Format(inv, "            {{ \"{0}#b\", new Vector4({1:0.000}f, {2:0.000}f, {3:0.000}f, 0f) }},",
                    def.key, p.x, sz.x, sz.y));
                if (hold.x > 0f)
                    rows.AppendLine(string.Format(inv, "            {{ \"{0}#h\", new Vector4({1:0.000}f, {2:0.000}f, 0f, 0f) }},", def.key, hold.x, hold.y));
            }
            log.AppendLine($"  measured {okN} of {all}");
            var src = new StringBuilder();
            src.AppendLine("// GENERATED by PSXRacing.EditorTools.PlateLampProbe.Measure (CARS-1219) and tools/plate-check.py --place (cars3-1222). Not by hand;");
            src.AppendLine("// before every build: py -I tools/plate-check.py");
            src.AppendLine("using System.Collections.Generic;");
            src.AppendLine("using UnityEngine;");
            src.AppendLine();
            src.AppendLine("namespace PSXRacing");
            src.AppendLine("{");
            src.AppendLine("    public static partial class PlateLamps");
            src.AppendLine("    {");
            src.AppendLine("        /// <summary>Per shell: the plate's centre on the tail (car frame): y, z, the panel's normal y, z; and under");
            src.AppendLine("        /// \"key#b\": x, width, height (the shell's own plate art or recess where it has one).</summary>");
            src.AppendLine("        static readonly Dictionary<string, Vector4> Table = new Dictionary<string, Vector4>");
            src.AppendLine("        {");
            src.Append(rows);
            src.AppendLine("        };");
            src.AppendLine("    }");
            src.AppendLine("}");
            File.WriteAllText(TablePath, src.ToString());
            Debug.Log(log.ToString());
        }

        /// <summary>Slide 14: MY CARS with a rear-engine 4WD (CTR2), mid-engine 4WD (205 T16, RS200), MR, RR and a
        /// front-engine 4WD, each on the stage, at the owner's window. Screenshots/cars1219/garage_*.</summary>
        public static void Garage()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            bool keep = PSXRacing.LifeSim.Showroom.On;
            try
            {
                PSXRacing.LifeSim.Showroom.On = true;
                PSXRacing.LifeSim.LifeSimManager.DeleteSave();
                PSXRacing.LifeSim.LifeSimManager.StartNewGame("VINCE", 25, PSXRacing.LifeSim.LifeRules.DefaultJobIndex);
                var st = PSXRacing.LifeSim.LifeSimManager.State;
                var ids = new[] { "ruf_ctr2__96", "peugeot_205_turbo_16__85", "ford_rs200__84", "honda_nsx__90",
                                  "alpine_a110_1600s__73", "subaru_impreza_sedan_wrx_sti__gc___94" };
                foreach (var id in ids)
                {
                    var spec = CarCatalog.Get(id);
                    if (spec == null) { Debug.LogWarning("[CARS1219] no row " + id); continue; }
                    PSXRacing.LifeSim.CarMarket.MakeOwnedCar(st, spec, 90, 1000f, spec.price);
                    Debug.Log($"[CARS1219] {id}: drv {spec.drv} engine {spec.EnginePos} words {PSXRacing.LifeSim.Showroom.DrvWords(spec.drv, spec.EnginePos)}");
                }
                PSXRacing.LifeSim.LifeSimManager.Save();
                foreach (var car in st.cars)
                {
                    if (System.Array.IndexOf(ids, car.specId) < 0) continue;
                    LifeHomePreview.Shoot(outDir, "garage_" + car.specId, "garage", sizes: new[] { ("owner", 2000, 1077) },
                        fields: new[] { ("garageShowId", (object)car.id) });
                }
            }
            catch (System.Exception e) { Debug.LogError("[CARS1219] garage threw " + e); }
            finally { PSXRacing.LifeSim.Showroom.On = keep; }
        }

        static readonly string[] EyeCars =
        {
            "rx7_fd_93", "midship_coupe", "roadster_na_popup", "fixed_roof_99", "hatch_83_popup", "civic_eg",
            "fullsize_taxi",
        };

        /// <summary>The player's car on the Lake Lure road as the game builds it (CarBody), each shell in turn: the
        /// HOOD eye at the intro's hour with lamps on and the brakes on (slide 2), and the CHASE eye at night with
        /// the plate lamps OFF and ON (slide 10). Screenshots/cars1219/eye_*.</summary>
        public static void Eyes()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            // the PC build draws the HD car tier (its mipped lamp maps); the editor only with PSX_CAR_HD=1
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
            CarLights.ForgetLampMaps();
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "LakeLure");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[CARS1219] LakeLure did not open"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cv.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var car = player.transform;
            const int W = 1600, H = 860;
            int kw = CarDotsShots.W, kh = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            bool keepPlate = PlateLamps.On;
            var log = new StringBuilder("[CARS1219] eyes\n");
            try
            {
                foreach (var key in EyeCars)
                {
                    var cdef = CarModelLibrary.Load(key);
                    if (cdef == null || body == null || lights == null) { log.AppendLine("  " + key + " missing"); continue; }
                    body.Apply(cdef, 0);
                    PSXTexDecode.StampTree(player);
                    CarMatMask.Apply(cdef);
                    { var lm = CarLights.LampMapFor(cdef.key); var bm = body.bodyFilter != null ? body.bodyFilter.GetComponent<Renderer>()?.sharedMaterial : null;
                      log.AppendLine($"  {key}: lamp map {(lm != null ? lm.width + "x" + lm.height + " mips " + lm.mipmapCount : "none")} HD {(bm != null ? CarHD.Diag(bm) : "-")}"); }
                    foreach (var (hour, view, brake, tag) in new[]
                    {
                        (TimeOfDay.Dusk, ChaseCamera.View.Hood, true, "hood_dusk_brake"),
                        (TimeOfDay.Night, ChaseCamera.View.Hood, true, "hood_night_brake"),
                        (TimeOfDay.Night, ChaseCamera.View.Chase, false, "chase_night"),
                    })
                    {
                        TimeOfDay.Apply(hour, sun);
                        NightGlow.PreviewAll(true);
                        if (globals != null) globals.Apply();
                        foreach (bool nu in new[] { false, true })
                        {
                            bool chase = view == ChaseCamera.View.Chase;
                            PlateLamps.On = !chase || nu;
                            StreetLights.AimedTailLamps = chase || nu;
                            CarLights.LampMapMip0 = chase || nu;
                            lights.PreviewBuild(true, brake);
                            Vector3 eye; Quaternion look; float fov, shift = 0f;
                            if (chase)
                            {
                                var frame = ChaseCamera.FrameOf(player);
                                ChaseCamera.SteadyPose(view, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, car, frame,
                                                       ChaseCamera.LiveDials(), out eye, out look, out fov, out shift);
                            }
                            else
                            {
                                var box = player.GetComponent<BoxCollider>();
                                var hood = ChaseCamera.HoodFor(box != null ? box.center : new Vector3(0f, 0.72f, 0.05f),
                                                               box != null ? box.size : new Vector3(1.72f, 1f, 4.1f), cdef, body.LengthScale, body.BodyLift);
                                eye = car.TransformPoint(hood.pos);
                                look = car.rotation * Quaternion.Euler(hood.pitch, 0f, 0f);
                                fov = ChaseCamera.ViewFOV(ChaseCamera.View.Hood, 58f);
                                if (hood.cut) CabinClip.Open(car, hood.cutZ, box.center, box.size);
                            }
                            bool plate = nu;
                            cam.transform.SetPositionAndRotation(eye, look);
                            cam.fieldOfView = fov;
                            cam.ResetProjectionMatrix();
                            cam.aspect = W / (float)H;
                            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                            if (globals != null) globals.Apply();
                            CarLights.PushGlobals();
                            SunShadows.RenderFor(cam);
                            var tex = CarDotsShots.Render(cam, output, true);
                            CabinClip.Close();
                            string stem = $"eye_{key}_{tag}" + (plate ? "_NEW" : "_OLD");
                            File.WriteAllBytes(Path.Combine(outDir, stem + ".png"), tex.EncodeToPNG());
                            Object.DestroyImmediate(tex);
                            log.AppendLine($"  {stem}: eye {car.InverseTransformPoint(eye)} lamps {Shader.GetGlobalFloat("_PSXLampCount"):0} points {Shader.GetGlobalFloat("_PSXLampPoints"):0}");
                        }
                    }
                    // what the lamps are, in the car's frame, for the record
                    foreach (var mr in player.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr.name.StartsWith("Headlight") || mr.name.StartsWith("Taillight") || mr.name == "PlateLamp")
                            log.AppendLine($"    {mr.name} at {car.InverseTransformPoint(mr.transform.position)} on {mr.enabled} mat {(mr.sharedMaterial != null ? mr.sharedMaterial.name : "-")}");
                }
            }
            catch (System.Exception e) { log.AppendLine("threw " + e); }
            finally
            {
                PlateLamps.On = keepPlate;
                StreetLights.AimedTailLamps = System.Environment.GetEnvironmentVariable("PSX_TAILLAMP_AIM") == "1";
                CarLights.LampMapMip0 = System.Environment.GetEnvironmentVariable("PSX_LAMPMAP_MIP0") == "1";
                CarDotsShots.W = kw; CarDotsShots.H = kh;
                cam.ResetProjectionMatrix();
            }
            Debug.Log(log.ToString());
        }

        /// <summary>The picture job: the garage (slide 14), then the eyes on the road (slides 2 and 10).
        /// The lamp bench (CarLampPreview, PSX_LAMP_EYES=1) has the same two eyes for every shell.</summary>
        public static void Shots()
        {
            Garage();
            Eyes();
            // the lamp bench (CarLampPreview with PSX_LAMP_EYES=1) is left out: the eyes on the road say more
        }

        /// <summary>Round 2 (coordinator 12-19): the plate and its lamp, chase eye, night and noon, plate lamps OFF and
        /// ON: civic_eg and rx7_fd_93 on the player's path (CarBody), fullsize_taxi and sedan_98 on the TRAFFIC path
        /// (CarShell + CarLights.shellDef, as TrafficSystem builds one). Measures first, so the table's new rule is used.
        /// Screenshots/cars1219/r2_*.</summary>
        public static void Round2()
        {
            Measure();
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
            CarLights.ForgetLampMaps();
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "LakeLure");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[CARS1219] LakeLure did not open"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cv.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var car = player.transform;
            const int W = 1600, H = 860;
            int kw = CarDotsShots.W, kh = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            bool keepPlate = PlateLamps.On;
            var log = new StringBuilder("[CARS1219] round 2\n");
            void Shoot(Transform target, GameObject frameOf, string stem)
            {
                var frame = ChaseCamera.FrameOf(frameOf);
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, target, frame,
                                       ChaseCamera.LiveDials(), out var eye, out var look, out var fov, out var shift);
                cam.transform.SetPositionAndRotation(eye, look);
                cam.fieldOfView = fov;
                cam.ResetProjectionMatrix();
                cam.aspect = W / (float)H;
                if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                if (globals != null) globals.Apply();
                CarLights.PushGlobals();
                SunShadows.RenderFor(cam);
                var tex = CarDotsShots.Render(cam, output, true);
                File.WriteAllBytes(Path.Combine(outDir, stem + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            try
            {
                foreach (var (hour, tag) in new[] { (TimeOfDay.Night, "night"), (TimeOfDay.Noon, "day") })
                {
                    TimeOfDay.Apply(hour, sun);
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                    if (globals != null) globals.Apply();
                    bool lit = TimeOfDay.At(hour).lightsOn;
                    foreach (var key in new[] { "civic_eg", "rx7_fd_93" })
                    {
                        var cdef = CarModelLibrary.Load(key);
                        if (cdef == null || body == null || lights == null) continue;
                        body.Apply(cdef, 0);
                        PSXTexDecode.StampTree(player);
                        CarMatMask.Apply(cdef);
                        foreach (bool on in new[] { false, true })
                        {
                            PlateLamps.On = on;
                            lights.PreviewBuild(lit, false);
                            Shoot(car, player, $"r2_{key}_{tag}_{(on ? "NEW" : "OLD")}");
                        }
                        foreach (var mr in player.GetComponentsInChildren<MeshRenderer>(true))
                            if (mr.name == "PlateLamp" || mr.name == "PlateFace")
                                log.AppendLine($"  {key} {tag} {mr.name} at {car.InverseTransformPoint(mr.transform.position)} on {mr.enabled} mat {(mr.sharedMaterial != null ? mr.sharedMaterial.name : "-")}");
                    }
                    // the traffic path, where the player's car stood
                    Vector3 at = car.position; Quaternion rot = car.rotation;
                    car.position = at + Vector3.down * 300f;   // out of the picture (still active: its frame is read)
                    foreach (var key in new[] { "fullsize_taxi", "sedan_98" })
                    {
                        var tdef = CarModelLibrary.Load(key);
                        if (tdef == null) continue;
                        var go = new GameObject("Traffic_" + key);
                        go.transform.SetPositionAndRotation(at, rot);
                        OnFoot.CarShell.Spawn(go.transform, tdef, 0, out _, solid: false);
                        var tl = go.AddComponent<CarLights>();
                        tl.shellDef = tdef;
                        tl.shellZ = -tdef.colliderCenter.z;
                        foreach (bool on in new[] { false, true })
                        {
                            PlateLamps.On = on;
                            tl.PreviewBuild(lit, false);
                            Shoot(go.transform, player, $"r2_traffic_{key}_{tag}_{(on ? "NEW" : "OLD")}");
                        }
                        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                            if (mr.name == "PlateLamp" || mr.name == "PlateFace")
                                log.AppendLine($"  traffic {key} {tag} {mr.name} at {go.transform.InverseTransformPoint(mr.transform.position)} on {mr.enabled}");
                        Object.DestroyImmediate(go);
                    }
                    car.SetPositionAndRotation(at, rot);
                }
            }
            catch (System.Exception e) { log.AppendLine("threw " + e); }
            finally
            {
                PlateLamps.On = keepPlate;
                CarDotsShots.W = kw; CarDotsShots.H = kh;
                cam.ResetProjectionMatrix();
            }
            Debug.Log(log.ToString());
        }

        /// <summary>Round 3 proof: every shell from behind on the bench, by day (and 12 by night), plate lamps ON,
        /// built as traffic builds one (CarShell + CarLights.shellDef), the same eye for each. Measures first.
        /// Screenshots/cars1219/sheet/&lt;key&gt;_day.png / _night.png; the tour's car alone as tourcar_*.png.</summary>
        public static void PlateSheet()
        {
            Measure();
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "plates1220", "sheet");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.0f;
            sun.transform.rotation = Quaternion.Euler(45f, 150f, 0f);   // from behind-left, onto the tails
            RenderSettings.fog = false;
            var globals = sun.gameObject.AddComponent<PSXGlobals>();
            globals.sun = sun;
            globals.fogNear = 400f; globals.fogFar = 900f;
            var floorShader = Shader.Find("PSX/Lit");
            if (floorShader != null)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.transform.localScale = new Vector3(4f, 1f, 4f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = new Material(floorShader) { color = new Color(0.36f, 0.36f, 0.37f) };
            }
            var cam = new GameObject("PlateCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.62f, 0.72f);
            cam.fieldOfView = 28f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 100f;
            bool keep = PlateLamps.On;
            PlateLamps.On = true;
            var log = new StringBuilder("[CARS1219] plate sheet\n");
            string tourKey = null;
            try { var ts = CarCatalog.Get(PerfTour.TourCarId); tourKey = ts != null ? PerfTour.TourCarBody : null; } catch { }
            log.AppendLine("  perf tour car " + PerfTour.TourCarId + " -> shell " + (tourKey ?? "?"));
            int idx = 0;
            // PLATES-1220: the face artwork itself, and a few cars from a chase camera at 6 and 10 m by night
            File.WriteAllBytes(Path.Combine(outDir, "face_ABC-1234.png"), PlateLamps.FaceTex("ABC-1234").EncodeToPNG());
            File.WriteAllBytes(Path.Combine(outDir, "face_PSX 99.png"), PlateLamps.FaceTex("PSX 99").EncodeToPNG());
            { var sw = System.Diagnostics.Stopwatch.StartNew(); for (int t = 0; t < 10; t++) PlateLamps.FaceTex("QQQ-000" + t); Debug.Log($"[PLATES1220] FaceTex: {sw.Elapsed.TotalMilliseconds / 10.0:0.0} ms a new face (editor, mean of 10)"); }
            var chase = new HashSet<string> { "skyline_r32", "civic_eg", "crown_victoria", "rx7_fd", "gt_liftback_97", "volvo_estate", "ford_transit", "flatsix_coupe" };
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null || def.bodyMesh == null) continue;
                idx++;
                var go = new GameObject("Shell_" + m.key);
                OnFoot.CarShell.Spawn(go.transform, def, 0, out _, solid: false);
                var lights = go.AddComponent<CarLights>();
                lights.shellDef = def;
                lights.shellZ = -def.colliderCenter.z;
                float zc = -def.colliderCenter.z;
                float tail = def.tailLamp.z + zc, ty = 0.62f;
                bool nightToo = true;
                foreach (bool night in new[] { false, true })
                {
                    if (night && !nightToo) continue;
                    globals.ambient = night ? new Color(0.012f, 0.013f, 0.020f) : new Color(0.42f, 0.42f, 0.46f);
                    sun.intensity = night ? 0.02f : 1.0f;
                    globals.night = night ? 1f : 0f;   // (PLATES-1220) Apply sets _PSXNight from this: the sheet's own SetGlobalFloat was undone, so round 3's "night" cells were lamps at day
                    Shader.SetGlobalFloat("_PSXNight", night ? 1f : 0f);
                    globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                    lights.PreviewBuild(lit: night, brake: false);
                    Shot(cam, Path.Combine(outDir, m.key + (night ? "_night" : "_day") + ".png"),
                         new Vector3(0f, 1.25f, tail - 4.2f), new Vector3(0f, ty, tail), 960, 720);
                    if (chase.Contains(m.key))
                        foreach (float dist in new[] { 6f, 10f })
                        {
                            cam.fieldOfView = 50f;   // a chase camera on his 2560 x 1440 screen
                            Shot(cam, Path.Combine(outDir, "chase_" + m.key + "_" + dist.ToString("0") + "m" + (night ? "_night" : "_day") + ".png"),
                                 new Vector3(0f, 1.45f, tail - dist), new Vector3(0f, 0.85f, tail + 1.5f), 2560, 1440);
                            cam.fieldOfView = 28f;
                        }
                    if (m.key == tourKey)
                        Shot(cam, Path.Combine(outDir, "tourcar_" + m.key + (night ? "_night" : "_day") + ".png"),
                             new Vector3(0.6f, 1.1f, tail - 2.6f), new Vector3(0f, ty - 0.05f, tail), 960, 720);
                }
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                    if (mr.name == "PlateFace")
                        log.AppendLine($"  {m.key,-22} face at {go.transform.InverseTransformPoint(mr.transform.position)} size {mr.transform.localScale.x:0.00}x{mr.transform.localScale.y:0.00}");
                Object.DestroyImmediate(go);
            }
            PlateLamps.On = keep;
            Debug.Log(log.ToString());
        }

        static void Shot(Camera cam, string path, Vector3 pos, Vector3 lookAt, int w, int h)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest();
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request))
            {
                request.destination = rt;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        /// <summary>Everything in one editor job: probe, measure (in memory for the shots), pictures.</summary>
        public static void All()
        {
            try { Run(); } catch (System.Exception e) { Debug.LogError("[CARS1219] run threw " + e); }
            Shots();
        }

        /// <summary>One job: the pop-up probe, then the plates.</summary>
        public static void Run()
        {
            PopUpRoles();
            Measure();
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE LAMP CONTROL MAPS (the owner's authored lamps, 2026-10-15/16),
    /// checked off the files and the meshes, no rendering:
    ///   * every map is Resources/CarLights/&lt;modelKey&gt;_lightmask.png (RGBA:
    ///     R running, G brake, B projector core, A lens scatter) or the legacy
    ///     &lt;modelKey&gt;_lightmask_rg.png (R/G only), for a model the library
    ///     knows, imported LINEAR, point, clamp, no mips, uncompressed (an RGBA
    ///     map keeps its alpha as DATA: from input, not transparency), and the
    ///     size of that model's atlas;
    ///   * a legacy map: B is 0 and A is 255 everywhere;
    ///   * every R/G texel lands only on the TAIL of its own body mesh, on
    ///     faces looking back - and the R32's lands on exactly its four round
    ///     lamps, two a side; every B/A texel only on the NOSE, on faces
    ///     looking forward, a lamp a side;
    ///   * a shell's LENS VARIANT (the clear covers, B): all three meshes, the
    ///     body the A body plus its cavity walls, both covers inside the A
    ///     body and on lamp texels of the map;
    ///   * the runtime loader agrees with the disk (a model without a file
    ///     gets no map), and PSX/CarPaint skips the lamp block unless an input
    ///     is set: a car without a map renders as it always did.
    /// Called by LifeSimSelfTest.TestLampControlMaps and by R32LightShots.
    /// </summary>
    public static class CarLampMapCheck
    {
        public const string Dir = "Assets/PSXRacing/Resources/CarLights";
        const string ShaderPath = "Assets/PSXRacing/Shaders/PSXCarPaint.shader";
        const string LensShaderPath = "Assets/PSXRacing/Shaders/PSXCarLens.shader";
        /// <summary>Lamps the owner authored per model (round lamps on the
        /// tail), where the count is known.</summary>
        static readonly Dictionary<string, int> LampsPerModel = new Dictionary<string, int> { { "gtr_89", 4 } };

        public static void Run(System.Action<bool, string, object> check)
        {
            LampsOnANewBody(check);
            string shader = File.Exists(ShaderPath) ? File.ReadAllText(ShaderPath) : "";
            check(Regex.IsMatch(shader, @"if \(_RunningLights > 0\.001 \|\| _Brake > 0\.001\)"),
                  "PSX/CarPaint lights the lamp map only when a lamp input is set (a car without a map is untouched)", null);
            string lens = File.Exists(LensShaderPath) ? File.ReadAllText(LensShaderPath) : "";
            check(lens.Contains("Blend One OneMinusSrcAlpha, Zero One") && lens.Contains("ZWrite Off") &&
                  lens.Contains("Cull Back") && lens.Contains("LENS_REAR_SHARE") && lens.Contains("LENS_HEAD_SHARE"),
                  "PSX/CarLens: premultiplied, keeps the emitter mask, no depth write, outward faces, emits only its share", null);

            var files = Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.png") : new string[0];
            check(files.Length > 0, "at least one lamp control map ships (gtr_89)", files.Length);
            var keysWithMap = new HashSet<string>();
            var keysWithHead = new HashSet<string>();
            foreach (var full in files)
            {
                string path = full.Replace('\\', '/');
                string name = Path.GetFileNameWithoutExtension(path);
                bool legacy = name.EndsWith(CarLights.LegacyLampMapSuffix);
                bool named = legacy || name.EndsWith(CarLights.LampMapSuffix);
                string suffix = legacy ? CarLights.LegacyLampMapSuffix : CarLights.LampMapSuffix;
                string key = named ? name.Substring(0, name.Length - suffix.Length) : name;
                var def = named ? CarModelLibrary.Load(key) : null;
                check(def != null && def.key == key, $"{name}.png names a model (<modelKey>{CarLights.LampMapSuffix}.png or {CarLights.LegacyLampMapSuffix}.png)", key);
                if (def == null || def.key != key) continue;
                check(keysWithMap.Add(key), $"{key}: one map per model (not both conventions)", null);
                if (!legacy) keysWithHead.Add(key);

                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                bool importOk = imp != null && !imp.sRGBTexture && !imp.mipmapEnabled &&
                                imp.filterMode == FilterMode.Point && imp.wrapMode == TextureWrapMode.Clamp &&
                                imp.textureCompression == TextureImporterCompression.Uncompressed &&
                                (legacy || (imp.alphaSource == TextureImporterAlphaSource.FromInput && !imp.alphaIsTransparency));
                check(importOk, $"{key}: map imported linear, point, clamp, no mips, uncompressed" + (legacy ? "" : ", alpha kept as data"),
                      imp == null ? "no importer" : $"sRGB {imp.sRGBTexture} mips {imp.mipmapEnabled} {imp.filterMode} {imp.wrapMode} {imp.textureCompression} alpha {imp.alphaSource}/{imp.alphaIsTransparency}");

                var png = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                png.LoadImage(File.ReadAllBytes(path));
                // THE HD CAR TIER (11-11) puts the 2048 sheet in the slot this reads. The game's own map belongs to the game's
                // own sheet (CarHD.OriginalOf), the tier's HD map (CarHD.LampMap, what CarLights lights with) to the HD one.
                var worn = def.SkinCount > 0 && def.skinMaterials[0] != null ? def.skinMaterials[0].mainTexture : null;
                var atlas = worn != null ? CarHD.OriginalOf(worn) : null;
                if (atlas != null) atlas = TextureTier.OriginalOf(atlas) ?? atlas;
                check(atlas == null || (atlas.width == png.width && atlas.height == png.height),
                      $"{key}: map is the atlas's size", $"{png.width}x{png.height} vs {(atlas != null ? atlas.width + "x" + atlas.height : "-")}");
                var hdMap = CarHD.LampMap(key);
                if (hdMap != null && worn != null && worn != atlas)
                    check(worn.width == hdMap.width && worn.height == hdMap.height,
                          $"{key}: the HD map is the HD sheet's size", $"{hdMap.width}x{hdMap.height} vs {worn.width}x{worn.height}");
                var px = png.GetPixels32();
                var lit = new List<Vector2>();
                var head = new List<Vector2>();
                int stray = 0, core = 0, scatter = 0;
                for (int y = 0; y < png.height; y++)
                    for (int x = 0; x < png.width; x++)
                    {
                        var c = px[y * png.width + x];
                        var at = new Vector2((x + 0.5f) / png.width, (y + 0.5f) / png.height);
                        if (legacy) { if (c.b != 0 || c.a != 255) stray++; }
                        else if (c.b > 0 || c.a > 0)
                        {
                            head.Add(at);
                            if (c.b > 0) core++;
                            if (c.a > 0) scatter++;
                        }
                        if (c.r > 0 || c.g > 0) lit.Add(at);
                    }
                if (legacy) check(stray == 0, $"{key}: B is 0 and A is 255 everywhere (R running, G brake)", stray);
                else check(core > 0 && scatter > 0, $"{key}: the RGBA map has a projector core (B) and a lens scatter (A)", $"{core} core, {scatter} scatter texels");
                check(lit.Count > 0, $"{key}: the map lights something", lit.Count);
                mapSize = new Vector2(png.width, png.height);
                Object.DestroyImmediate(png);
                CheckCoverage(def, def.bodyMesh, key, lit, check);
                if (!legacy) CheckHead(def, key, head, check);
                if (def.HasLensVariant) CheckLensVariant(def, key, lit, head, check);
            }

            // The loader's convention, from the game's side.
            int wrong = 0;
            string sample = "";
            foreach (var m in CarModelLibrary.Models)
            {
                bool has = CarLights.LampMapFor(m.key) != null;
                if (has != keysWithMap.Contains(m.key)) { wrong++; sample = m.key; }
            }
            check(wrong == 0, "CarLights.LampMapFor finds exactly the models with a map file", wrong > 0 ? sample : null);
            int wrongHead = 0;
            foreach (var m in CarModelLibrary.Models)
                if (CarLights.LampMapHasHead(m.key) != keysWithHead.Contains(m.key)) { wrongHead++; sample = m.key; }
            check(wrongHead == 0, "...and reads the headlamps (B/A) only off an RGBA map, never a legacy R/G one", wrongHead > 0 ? sample : null);
        }

        static Matrix4x4 ToCar(CarModelDef def) =>
            Matrix4x4.TRS(new Vector3(0f, def.bodyYOffset, def.bodyZOffset), Quaternion.Euler(0f, def.bodyYaw, 0f), Vector3.one);

        /// <summary>The headlamp channels (B core, A scatter): every triangle
        /// holding one is on the NOSE (front fifth) and faces forward, and the
        /// texels make one lamp a side.</summary>
        static void CheckHead(CarModelDef def, string key, List<Vector2> head, System.Action<bool, string, object> check)
        {
            // Headlamps only light with the lights on, which is the RAISED body
            // on a pop-up shell (CarLights.PopUps): closed, the same texels sit
            // on optics folded away under the lids.
            var mesh = def.BodyMeshFor(true);
            var v = mesh.vertices;
            var uv = mesh.uv;
            var nrm = mesh.normals;
            var tris = mesh.triangles;
            var toCar = ToCar(def);
            var cv = new Vector3[v.Length];
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < v.Length; i++) { cv[i] = toCar.MultiplyPoint3x4(v[i]); minZ = Mathf.Min(minZ, cv[i].z); maxZ = Mathf.Max(maxZ, cv[i].z); }
            float len = maxZ - minZ;
            var hit = new HashSet<int>();
            foreach (var p in head)
                for (int t = 0; t < tris.Length; t += 3)
                    if (InTri(p, uv[tris[t]], uv[tris[t + 1]], uv[tris[t + 2]])) hit.Add(t);
            int back = 0, rearward = 0, left = 0, right = 0;
            float area = 0f, rearArea = 0f;
            foreach (int t in hit)
            {
                Vector3 a = cv[tris[t]], b = cv[tris[t + 1]], c = cv[tris[t + 2]];
                Vector3 centre = (a + b + c) / 3f;
                Vector3 n = nrm != null && nrm.Length == v.Length
                    ? toCar.MultiplyVector(nrm[tris[t]] + nrm[tris[t + 1]] + nrm[tris[t + 2]]).normalized
                    : Vector3.Cross(b - a, c - a).normalized;
                if (centre.z < maxZ - 0.2f * len) back++;
                float cm2 = Vector3.Cross(b - a, c - a).magnitude * 0.5e4f;
                area += cm2;
                if (n.z <= 0f) { rearward++; rearArea += cm2; }
                if (centre.x < 0f) left++; else right++;
            }
            check(hit.Count > 0 && back == 0, $"{key}: every headlamp texel (B/A) lands on the nose (front fifth)", $"{hit.Count} tris, {back} behind it");
            check(rearArea <= WrongWayShare * area, $"{key}: ...on faces that look forward", $"{rearward} tris the other way, {rearArea:0.0} of {area:0} cm2");
            check(left > 0 && right > 0, $"{key}: ...on both headlamps", $"{left} left / {right} right tris");
        }

        /// <summary>A shell's lens variant (B): the body is A plus its cavity
        /// walls, the covers sit inside A's box, and each cover is UV'd onto
        /// its own lamps' texels (tail covers on R/G, head covers on B/A).</summary>
        static void CheckLensVariant(CarModelDef def, string key, List<Vector2> rear, List<Vector2> head, System.Action<bool, string, object> check)
        {
            int aTris = def.bodyMesh.triangles.Length / 3, bTris = def.lensBodyMesh.triangles.Length / 3;
            int hTris = def.lensHeadMesh.triangles.Length / 3, tTris = def.lensTailMesh.triangles.Length / 3;
            check(bTris > aTris && bTris - aTris < 400, $"{key}: lens body = the A body plus its cavity walls", $"A {aTris}, B {bTris} (+{bTris - aTris}), covers {hTris} + {tTris}");
            var box = def.bodyMesh.bounds;
            box.Expand(0.01f);
            int outside = 0;
            foreach (var m in new[] { def.lensBodyMesh, def.lensHeadMesh, def.lensTailMesh })
                foreach (var p in m.vertices) if (!box.Contains(p)) outside++;
            check(outside == 0, $"{key}: the lens body and both covers sit inside the A body's box (same frame, same scale)", outside);
            int OnTexels(Mesh m, List<Vector2> texels)
            {
                var uv = m.uv; var tris = m.triangles; int n = 0;
                foreach (var p in texels)
                    for (int t = 0; t < tris.Length; t += 3)
                        if (InTri(p, uv[tris[t]], uv[tris[t + 1]], uv[tris[t + 2]])) { n++; break; }
                return n;
            }
            int tailOn = OnTexels(def.lensTailMesh, rear), headOn = OnTexels(def.lensHeadMesh, head);
            check(tailOn > 0 && headOn > 0, $"{key}: tail covers lie on R/G texels, head covers on B/A texels", $"tail {tailOn}/{rear.Count}, head {headOn}/{head.Count}");
            var hm = def.lensHeadMaterial; var tm = def.lensTailMaterial;
            check(hm != null && tm != null && hm.shader != null && hm.shader.name == "PSX/CarLens" && tm.shader == hm.shader &&
                  Mathf.Abs(hm.GetFloat("_Opacity") - 0.06f) < 1e-4f && Mathf.Abs(tm.GetFloat("_Opacity") - 0.09f) < 1e-4f &&
                  Mathf.Abs(hm.GetFloat("_Smoothness") - 0.9f) < 1e-4f,
                  $"{key}: covers wear PSX/CarLens at his numbers (opacity 0.06 / 0.09, smoothness 0.90)",
                  hm != null && tm != null ? $"{hm.shader?.name} {hm.GetFloat("_Opacity")} / {tm.GetFloat("_Opacity")}" : "missing");
        }

        /// <summary>Where the lit texels land on the body: every triangle whose
        /// UV footprint holds one must be on the tail and face back; lamps =
        /// clusters of those triangles in the car's frame.</summary>
        static void CheckCoverage(CarModelDef def, Mesh mesh, string key, List<Vector2> lit, System.Action<bool, string, object> check)
        {
            if (mesh == null) { check(false, $"{key}: has a body mesh to check the map against", null); return; }
            var v = mesh.vertices;
            var nrm = mesh.normals;
            var uv = mesh.uv;
            var tris = mesh.triangles;
            var toCar = Matrix4x4.TRS(new Vector3(0f, def.bodyYOffset, def.bodyZOffset),
                                      Quaternion.Euler(0f, def.bodyYaw, 0f), Vector3.one);
            float minZ = float.MaxValue, maxZ = float.MinValue;
            Vector2 uvMin = Vector2.positiveInfinity, uvMax = Vector2.negativeInfinity;
            var cv = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                cv[i] = toCar.MultiplyPoint3x4(v[i]);
                minZ = Mathf.Min(minZ, cv[i].z); maxZ = Mathf.Max(maxZ, cv[i].z);
                uvMin = Vector2.Min(uvMin, uv[i]); uvMax = Vector2.Max(uvMax, uv[i]);
            }
            check(uvMin.x > -0.001f && uvMin.y > -0.001f && uvMax.x < 1.001f && uvMax.y < 1.001f,
                  $"{key}: body UVs inside 0..1 (the map clamps where the atlas repeats)", $"{uvMin}..{uvMax}");
            float len = maxZ - minZ;
            var hit = new HashSet<int>();
            // (cars-1214) where on each hit triangle its lit texels stand, in the car's frame: see BigFace
            var litSum = new Dictionary<int, Vector3>();
            var litN = new Dictionary<int, int>();
            int unmapped = 0;
            foreach (var p in lit)
            {
                bool any = false;
                for (int t = 0; t < tris.Length; t += 3)
                    if (InTri(p, uv[tris[t]], uv[tris[t + 1]], uv[tris[t + 2]], out Vector3 w))
                    {
                        hit.Add(t); any = true;
                        Vector3 at = w.x * cv[tris[t]] + w.y * cv[tris[t + 1]] + w.z * cv[tris[t + 2]];
                        litSum[t] = litSum.TryGetValue(t, out Vector3 s0) ? s0 + at : at;
                        litN[t] = litN.TryGetValue(t, out int n0) ? n0 + 1 : 1;
                    }
                if (!any) unmapped++;
            }
            int front = 0, sideways = 0;
            float area = 0f, sideArea = 0f;
            var faceAt = new Dictionary<Vector3, int>();
            var centres = new List<Vector3>();
            var onBigFace = new HashSet<Vector3>();
            foreach (int t in hit)
            {
                Vector3 a = cv[tris[t]], b = cv[tris[t + 1]], c = cv[tris[t + 2]];
                Vector3 centre = (a + b + c) / 3f;
                // The mesh's own normals (the exported ones), into the car's frame.
                Vector3 n = nrm != null && nrm.Length == v.Length
                    ? toCar.MultiplyVector(nrm[tris[t]] + nrm[tris[t + 1]] + nrm[tris[t + 2]]).normalized
                    : Vector3.Cross(b - a, c - a).normalized;
                if (centre.z > minZ + 0.2f * len) front++;
                float cm2 = Vector3.Cross(b - a, c - a).magnitude * 0.5e4f;
                area += cm2;
                if (n.z >= 0f) { sideways++; sideArea += cm2; }
                // A LAMP PAINTED ON A BIG, COARSELY MAPPED FACE STANDS WHERE ITS LIT TEXELS ARE (cars-1214, the
                // full-size sedan v11: its high stop lamp is painted at the foot of the opaque rear glass, where
                // four glass triangles 26 cm wide meet; the whole glass is a swatch 3.4 texels wide on the 512
                // map, one texel = 15.3 cm of glass, and the triangles' centres stand 17 to 25 cm apart and up to
                // 4 cm up the glass - so one lamp read as three, two left and one right). A hit triangle with an
                // edge over BigFace, on which one texel spans more than the 6 cm that joins two lamp triangles,
                // is placed at the mean of its own lit texels' points, not at its centre. Every face with a
                // lamp drawn on it at a lamp's texel density stays where it was.
                if (Mathf.Max((a - b).magnitude, Mathf.Max((b - c).magnitude, (c - a).magnitude)) > BigFace &&
                    Mathf.Max(TexelSpan(a, b, uv[tris[t]], uv[tris[t + 1]]), Mathf.Max(TexelSpan(b, c, uv[tris[t + 1]], uv[tris[t + 2]]),
                                                                                       TexelSpan(c, a, uv[tris[t + 2]], uv[tris[t]]))) > 0.06f)
                {
                    centre = litSum[t] / litN[t];
                    onBigFace.Add(centre);
                }
                centres.Add(centre);
                faceAt[centre] = t;
            }
            check(hit.Count > 0 && front == 0, $"{key}: every lit texel lands on the tail (rear fifth of the body)",
                  $"{hit.Count} tris, {front} forward, {unmapped} texels on no face");
            check(sideArea <= WrongWayShare * area, $"{key}: ...on faces that look back", $"{sideways} tris the other way, {sideArea:0.0} of {area:0} cm2");
            // Lamps = triangles closer than 6 cm, joined.
            var lamps = new List<List<Vector3>>();
            foreach (var c in centres)
            {
                List<Vector3> into = null;
                for (int i = lamps.Count - 1; i >= 0; i--)
                {
                    bool near = false;
                    foreach (var q in lamps[i]) if ((q - c).sqrMagnitude < 0.06f * 0.06f) { near = true; break; }
                    if (!near) continue;
                    if (into == null) { into = lamps[i]; into.Add(c); }
                    else { into.AddRange(lamps[i]); lamps.RemoveAt(i); }
                }
                if (into == null) lamps.Add(new List<Vector3> { c });
            }
            // A HIGH-MOUNT STOP STRIP IS ONE LAMP (cars-1213, the Supra v47: a strip 28 cm wide under the wing,
            // four long triangles whose centres stand 9-10 cm apart, so the 6 cm rule above read it as two side
            // lamps and two centre lamps). Three or more clusters in one row - the same height (3 cm) and depth
            // (5 cm), each no more than 15 cm from the next - that reaches across the car's axis and is centred
            // on it (5 cm) are joined into one lamp before the count. A plain pair is never a row of three, so
            // no pair of tail lamps is joined; a row that does not cross the axis (the Charger's panel) is left.
            // (cars-1214) Next to a cluster on a big, coarsely mapped face (see above) the row may stand 20 cm from
            // the next: one texel of the full-size sedan's glass is 15.3 cm of glass, so its stop lamp's three
            // columns stand that far apart.
            if (lamps.Count >= 3)
            {
                var means = new List<Vector3>();
                foreach (var l in lamps) { Vector3 m = Vector3.zero; foreach (var q in l) m += q; means.Add(m / l.Count); }
                var order = new List<int>();
                for (int i = 0; i < lamps.Count; i++) order.Add(i);
                order.Sort((i, j) => means[i].x.CompareTo(means[j].x));
                var big = new List<bool>();
                foreach (var l in lamps) big.Add(l.Exists(onBigFace.Contains));
                var joinInto = new Dictionary<int, int>();   // cluster -> the row's first cluster
                for (int s = 0; s < order.Count;)
                {
                    int e = s;
                    while (e + 1 < order.Count)
                    {
                        Vector3 p0 = means[order[e]], p1 = means[order[e + 1]], f0 = means[order[s]];
                        float gap = big[order[e]] || big[order[e + 1]] ? 0.20f : 0.15f;
                        if (p1.x - p0.x > gap || Mathf.Abs(p1.y - f0.y) > 0.03f || Mathf.Abs(p1.z - f0.z) > 0.05f) break;
                        e++;
                    }
                    int n = e - s + 1;
                    // (cars2-1222, the 92 GT coupe v11) ONE STOP LAMP DRAWN AS TWO MIRRORED HALVES: two clusters of one row
                    // with BOTH centres within 5 cm of the axis - each of them already "the centre lamp" by the rule below -
                    // are its left and right half (its wing's lamp: faces centred 4 cm either side), not two lamps.
                    bool halves = n == 2 && Mathf.Abs(means[order[s]].x) < 0.05f && Mathf.Abs(means[order[e]].x) < 0.05f;
                    if (n >= 3 || halves)
                    {
                        float mx = 0f;
                        for (int k = s; k <= e; k++) mx += means[order[k]].x;
                        mx /= n;
                        if (means[order[s]].x < 0f && means[order[e]].x > 0f && Mathf.Abs(mx) < 0.05f)
                            for (int k = s + 1; k <= e; k++) joinInto[order[k]] = order[s];
                    }
                    s = e + 1;
                }
                if (joinInto.Count > 0)
                {
                    foreach (var kv in joinInto) lamps[kv.Value].AddRange(lamps[kv.Key]);
                    var kept = new List<List<Vector3>>();
                    for (int i = 0; i < lamps.Count; i++) if (!joinInto.ContainsKey(i)) kept.Add(lamps[i]);
                    lamps = kept;
                }
            }
            // A lamp centred on the car's axis (within 5 cm) is the high-mount
            // third stop lamp (the FD's hatch strip, the R34's wing light): one
            // of it, not half of a pair.
            int left = 0, right = 0, onAxis = 0;
            var where = new List<string>();
            void Count()
            {
                left = right = onAxis = 0; where.Clear();
                foreach (var l in lamps)
                {
                    Vector3 m = Vector3.zero;
                    foreach (var q in l) m += q;
                    m /= l.Count;
                    if (Mathf.Abs(m.x) < 0.05f) onAxis++;
                    else if (m.x < 0f) left++; else right++;
                    where.Add($"({m.x:0.00},{m.y:0.00},{m.z:0.00})");
                }
            }
            Count();
            // ONE LENS CUT INTO BIG FACES (12-24, the Evo VI: the right lamp's seven large triangles stand up to 12 cm apart
            // between centres, the left one is cut another way, so one lamp read as three beside one). Where the sides do
            // not match, clusters whose faces meet at a corner on the body are one lens; a lamp that is really missing or
            // extra on one side still stands apart and still fails.
            if (left != right)
            {
                var corners = new List<HashSet<Vector3Int>>();
                foreach (var l in lamps)
                {
                    var set = new HashSet<Vector3Int>();
                    foreach (var q in l)
                        if (faceAt.TryGetValue(q, out int t))
                            for (int k = 0; k < 3; k++) set.Add(Vector3Int.RoundToInt(cv[tris[t + k]] * 1000f));
                    corners.Add(set);
                }
                for (int i = 0; i < lamps.Count; i++)
                    for (int j = lamps.Count - 1; j > i; j--)
                        if (corners[i].Overlaps(corners[j]))
                        {
                            lamps[i].AddRange(lamps[j]); corners[i].UnionWith(corners[j]);
                            lamps.RemoveAt(j); corners.RemoveAt(j);
                            j = lamps.Count;   // what it took in may touch one already passed
                        }
                Count();
            }
            string got = $"{lamps.Count} lamps, {left} left / {right} right / {onAxis} centre: " + string.Join(" ", where);
            if (LampsPerModel.TryGetValue(key, out int want))
                check(lamps.Count == want && left == right, $"{key}: the map lights its {want} tail lamps and nothing else", got);
            else
                check(lamps.Count > 0 && left == right && onAxis <= 1, $"{key}: the map's lamps come in pairs (plus at most one centre stop lamp)", got);
        }

        /// <summary>THE INTRO'S ORDER (owner 12-19, slide 2: red glows at his car's nose): the lamps are fitted to the scene's
        /// own car, his body comes, and the lamps are switched on BEFORE CarLights has looked at the shell again. A pop-up body
        /// changes its mesh at that moment, and its lamps used to keep the other car's places, turned round with the shell.</summary>
        static void LampsOnANewBody(System.Action<bool, string, object> check)
        {
            bool was = CarLights.AllOn;
            var go = new GameObject("lamps on a new body") { hideFlags = HideFlags.HideAndDontSave };
            var bad = new List<string>();
            int popUps = 0;
            try
            {
                var shell = new GameObject("body", typeof(MeshFilter), typeof(MeshRenderer));
                shell.transform.SetParent(go.transform, false);
                var body = go.AddComponent<CarBody>();
                body.bodyRoot = shell.transform;
                body.bodyFilter = shell.GetComponent<MeshFilter>();
                body.bodyRenderer = shell.GetComponent<MeshRenderer>();
                var lights = go.AddComponent<CarLights>();
                foreach (var m in CarModelLibrary.Models)
                {
                    var def = CarModelLibrary.Load(m.key);
                    if (def == null || def.lampsUpMesh == null) continue;
                    popUps++;
                    body.Apply(CarModelLibrary.Load(CarModelLibrary.Default), 0);
                    lights.PreviewBuild(false);
                    body.Apply(def, 0);
                    CarLights.SetAll(true);
                    lights.PreviewBuild(true);   // begins with LateUpdate's own line: a changed shell is fitted
                    var p = lights.ProbeNow();
                    if (p.head0.z < 0.5f || p.tail0.z > -0.5f) bad.Add($"{m.key} (head z {p.head0.z:0.00}, tail z {p.tail0.z:0.00})");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                CarLights.SetAll(was);
            }
            check(popUps > 0 && bad.Count == 0, "a pop-up body put on a car whose lamps were fitted to another: head lamps ahead, tail lamps behind",
                  $"{popUps} bodies" + (bad.Count > 0 ? ", wrong: " + string.Join(", ", bad) : ""));
        }

        /// <summary>How much of a lamp's lit area may look the other way: the bevel round a lens (the Evo VI: 0.1 % of its
        /// tail lamps, 0.5 % of its headlamps), never a lamp on the wrong side of a panel.</summary>
        const float WrongWayShare = 0.01f;
        /// <summary>A face "much bigger than a lamp triangle" (m, its longest edge): see CheckCoverage.</summary>
        const float BigFace = 0.20f;
        /// <summary>The lamp map's size in texels (set per model by Run).</summary>
        static Vector2 mapSize = new Vector2(512f, 256f);
        /// <summary>How much of an edge one map texel spans (m): the edge's length over its length in texels.</summary>
        static float TexelSpan(Vector3 p, Vector3 q, Vector2 up, Vector2 uq)
            => (q - p).magnitude / Mathf.Max(1e-4f, Vector2.Scale(uq - up, mapSize).magnitude);

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => InTri(p, a, b, c, out _);

        /// <summary>The same, with the point's weights on a, b, c (cars-1214: where on the face it stands).</summary>
        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c, out Vector3 w)
        {
            w = default;
            float d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
            if (Mathf.Abs(d) < 1e-12f) return false;
            float l1 = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / d;
            float l2 = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / d;
            float l3 = 1f - l1 - l2;
            w = new Vector3(l1, l2, l3);
            return l1 >= -1e-5f && l2 >= -1e-5f && l3 >= -1e-5f;
        }
    }
}

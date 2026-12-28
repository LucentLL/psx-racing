using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CODEX'S FINISHED ENGINES INTO THE GAME'S FORMAT (engines147-1228). Reads the deliveries' GLB files as they are
    /// (nothing is redrawn, thinned or moved) and writes, beside the stand-ins, Resources/EngineModels/&lt;KEY&gt;.prefab
    /// with an <see cref="EngineKitDef"/>: one named piece per object of the fault table, a mesh per tier.
    ///
    ///   ENG_I4_FR  Cars/TypeX_White_HD_v21/Powertrain/ENG_I4_*.glb          (SR20DET)
    ///   Bay_Kit_FR Cars/TypeX_White_HD_v21/Powertrain/Bay_Kit_*.glb         (at the places Assembly.json gives)
    ///   ENG_I4_FF  Cars/EG_Independent_Textured_v39/Inspection/Civic_B18*.glb: the reviewed _work/ENG_B18_Stock_v02,
    ///              22 of its pieces to the point, its front pipe and radiator hoses led to the Civic's radiator, its
    ///              mounts and header shield left off
    ///   Bay_Kit_FF the same file's bay pieces; radiator, fan and overflow in HD from _work/ENG_B18_Stock_v02/Candidate/B18_Bay_hd.glb
    ///   ENG_I6_FR  Cars/_work/ENG_I6_1JZ_HotSide_v01/Candidate/ENG_I6_*.glb  (1JZ)
    ///
    /// THE FRAME. GLB: metres, Y up, the timing end at -Z, the exhaust at +X. The engine frame of the game
    /// (EngineKitDef): +Y along the crank to the timing end, +Z up, x as an imported car has it, NEGATED. So
    /// (x, y, z) -> (-x, -z, y), a mirror, as it must be from a right-handed file into Unity; the winding turns round.
    /// The exhaust, +X in the file, is then at -X: exhaustSide -1 for all three. A kit piece stands in car terms (x right,
    /// y up, z ahead): (x, y, -z).
    ///
    /// SHADE. Vertex colour r = how much of the sky the point sees (PSX/Lit's PSX_SKYVIS): the delivery's own contact
    /// shade where it brings one (B18, 1JZ), else asked with rays here (SR20, its kit).
    ///
    ///   Batch: -executeMethod PSXRacing.EditorTools.EngineRealBaker.Bake   PSX_ENG_ART = the Cars folder
    /// </summary>
    public static class EngineRealBaker
    {
        const string OutDir = EngineStandInBaker.OutDir, GenDir = "Assets/PSXRacing/Generated/EngineModels/Real";
        static string Cars => Environment.GetEnvironmentVariable("PSX_ENG_ART") ?? @"C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Cars";

        // ---- the GLB, as far as these files use it ------------------------------------------------------------------
        [Serializable] class Gltf { public Acc[] accessors; public View[] bufferViews; public MeshJ[] meshes; public Node[] nodes; }
        [Serializable] class Acc { public int bufferView, byteOffset, componentType, count; public bool normalized; public string type; }
        [Serializable] class View { public int byteOffset, byteLength, byteStride; }
        [Serializable] class MeshJ { public Prim[] primitives; }
        [Serializable] class Prim { public Attr attributes; public int indices = -1; }
        [Serializable] class Attr { public int POSITION = -1, NORMAL = -1, TEXCOORD_0 = -1, COLOR_0 = -1; }
        [Serializable] class Node { public string name; public int mesh = -1; }

        class Part { public string name; public Vector3[] p, n; public Vector2[] uv; public float[] sky; public int[] tri; }

        static readonly Dictionary<string, List<Part>> read = new Dictionary<string, List<Part>>();

        /// <summary>Every Eng_ and Bay_ piece of a file, in the ENGINE frame (<paramref name="car"/>: in car terms).</summary>
        static List<Part> Read(string rel, bool car)
        {
            string key = rel + car;
            if (read.TryGetValue(key, out var have)) return have;
            var b = File.ReadAllBytes(Path.Combine(Cars, rel));
            if (BitConverter.ToUInt32(b, 0) != 0x46546C67) throw new Exception("not a GLB: " + rel);
            Gltf j = null; int bin = 0;
            for (int o = 12; o < b.Length;)
            {
                int len = BitConverter.ToInt32(b, o); uint kind = BitConverter.ToUInt32(b, o + 4);
                if (kind == 0x4E4F534A) j = JsonUtility.FromJson<Gltf>(Encoding.UTF8.GetString(b, o + 8, len)); else if (kind == 0x004E4942) bin = o + 8;
                o += 8 + len;
            }
            float[] F(int ai, out int n)
            {
                var a = j.accessors[ai]; var v = j.bufferViews[a.bufferView];
                n = a.type == "SCALAR" ? 1 : a.type == "VEC2" ? 2 : a.type == "VEC3" ? 3 : 4;
                int size = a.componentType == 5126 || a.componentType == 5125 ? 4 : a.componentType == 5123 || a.componentType == 5122 ? 2 : 1;
                int stride = v.byteStride > 0 ? v.byteStride : size * n, at = bin + v.byteOffset + a.byteOffset;
                var r = new float[a.count * n];
                for (int i = 0; i < a.count; i++)
                    for (int c = 0; c < n; c++)
                    {
                        int q = at + i * stride + c * size;
                        r[i * n + c] = a.componentType == 5126 ? BitConverter.ToSingle(b, q) : a.componentType == 5125 ? BitConverter.ToUInt32(b, q)
                                     : a.componentType == 5123 ? BitConverter.ToUInt16(b, q) / (a.normalized ? 65535f : 1f) : b[q] / (a.normalized ? 255f : 1f);
                    }
                return r;
            }
            Vector3 V(float x, float y, float z) => car ? new Vector3(x, y, -z) : new Vector3(-x, -z, y);
            var l = new List<Part>();
            foreach (var nd in j.nodes)
            {
                if (nd.mesh < 0 || !(nd.name.StartsWith("Eng_") || nd.name.StartsWith("Bay_"))) continue;
                var pr = j.meshes[nd.mesh].primitives;
                if (pr.Length != 1) throw new Exception(nd.name + ": more than one material");
                var a = pr[0].attributes;
                var p = F(a.POSITION, out _); var n = F(a.NORMAL, out _); var uv = F(a.TEXCOORD_0, out _); var ix = F(pr[0].indices, out _);
                int nv = p.Length / 3;
                var q = new Part { name = nd.name, p = new Vector3[nv], n = new Vector3[nv], uv = new Vector2[nv], tri = new int[ix.Length] };
                for (int i = 0; i < nv; i++)
                {
                    q.p[i] = V(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]); q.n[i] = V(n[i * 3], n[i * 3 + 1], n[i * 3 + 2]).normalized;
                    q.uv[i] = new Vector2(uv[i * 2], 1f - uv[i * 2 + 1]);
                }
                for (int t = 0; t < ix.Length; t += 3) { q.tri[t] = (int)ix[t]; q.tri[t + 1] = (int)ix[t + 2]; q.tri[t + 2] = (int)ix[t + 1]; }
                if (a.COLOR_0 >= 0)
                {
                    var c = F(a.COLOR_0, out int nc); q.sky = new float[nv];
                    for (int i = 0; i < nv; i++) q.sky[i] = 0.2126f * c[i * nc] + 0.7152f * c[i * nc + 1] + 0.0722f * c[i * nc + 2];
                }
                l.Add(q);
            }
            read[key] = l;
            return l;
        }

        // ---- what each delivery is ----------------------------------------------------------------------------------
        class Src { public string name, option; public string hd, low; public bool fit, onEngine; public Vector3 seat; }
        class Def { public string key, look, seatsFor; public bool kit, keepHand; public Vector3 fanPos, fanScale = Vector3.one; public List<Src> parts = new List<Src>(); }

        const string SR = "TypeX_White_HD_v21/Powertrain/", CV = "EG_Independent_Textured_v39/Inspection/Civic_B18", B18 = "_work/ENG_B18_Stock_v02/Candidate/",
                     JZ = "_work/ENG_I6_1JZ_HotSide_v01/Candidate/";
        // the block's fit box (EngineKitDef.Piece.inFit): what is bolted to it and cannot give way; not the gearbox, the hoses, the air path, the turbo
        static readonly HashSet<string> NotFit = new HashSet<string> { "Eng_Gearbox_Inline", "Eng_Gearbox_Transaxle", "Eng_Hoses", "Eng_AirBox", "Eng_Turbo", "Eng_TurboPipes", "Eng_Mounts",
                                                                       "Eng_Harness", "Eng_O2Sensor", "Eng_ExhaustManifold" };
        static string OptionOf(string n) => n == "Eng_Gearbox_Inline" ? "gearbox_inline" : n == "Eng_Gearbox_Transaxle" ? "gearbox_transaxle"
                                          : n == "Eng_Turbo" || n == "Eng_TurboPipes" ? "turbo1" : null;

        static List<Def> Defs()
        {
            var l = new List<Def>();
            Def Engine(string key, string look, string hd, string low)
            {
                var d = new Def { key = key, look = look };
                foreach (var p in Read(hd, false)) if (p.name.StartsWith("Eng_")) d.parts.Add(new Src { name = p.name, hd = hd, low = low, option = OptionOf(p.name), fit = !NotFit.Contains(p.name) });
                l.Add(d);
                return d;
            }
            Engine(EngineReal.I4FR, "I4L", SR + "ENG_I4_hd.glb", SR + "ENG_I4_lo.glb");
            Engine(EngineReal.I4FF, "I4T", CV + ".glb", CV + "_lo.glb").keepHand = true;
            // the longer block takes the same fan, its clutch pressed flat and moved on (the delivery's Assembly.json, fan_local_transform_glb)
            var six = Engine(EngineReal.I6FR, "I6", JZ + "ENG_I6_hd.glb", JZ + "ENG_I6_lo.glb"); six.keepHand = true;   // (its Assembly.json: "no X reflection"; the SR20's asks for one)
            six.fanPos = new Vector3(0f, 0.34681081f, 0f); six.fanScale = new Vector3(1f, 0.56756757f, 1f);

            // the Type X's kit: every place from the crank, as its Assembly.json (v21) puts them, so the hoses meet the engine
            var kr = new Def { key = EngineReal.KitFR, look = "I4L", kit = true, seatsFor = "fastback_96" };
            var crank = new Vector3(0f, 0.27700001f, -0.90600002f);
            void At(string n, float x, float y, float z, string opt = null) =>
                kr.parts.Add(new Src { name = n, hd = SR + "Bay_Kit_hd.glb", low = SR + "Bay_Kit_lo.glb", option = opt, seat = new Vector3(x - crank.x, y - crank.y, -(z - crank.z)) });
            At("Bay_Battery", 0.36400002f, 0.42100003f, -1.60500002f); At("Bay_BrakeMaster", 0.29600000f, 0.57300001f, -0.93100005f);
            At("Bay_FuseBox", 0.26700002f, 0.61000001f, -1.37200010f); At("Bay_Intercooler", 0f, 0.22700001f, -1.94000006f, "ic");
            At("Bay_Overflow", 0.36200002f, 0.52600002f, -1.36000001f); At("Bay_PSReservoir", -0.35500002f, 0.50900000f, -1.31700003f);
            At("Bay_Radiator", 0f, 0.19700001f, -1.74800003f); At("Bay_WasherBottle", 0.46100003f, 0.41500002f, -1.59400010f);
            kr.parts.Add(new Src { name = "Bay_Fan_Clutch", hd = SR + "Bay_Kit_hd.glb", low = SR + "Bay_Kit_lo.glb", option = "fanclutch", onEngine = true });
            l.Add(kr);

            // the front-drive kit: all of it modelled round the crank
            var kf = new Def { key = EngineReal.KitFF, look = "I4T", kit = true, seatsFor = "civic_eg" };
            foreach (var p in Read(CV + ".glb", false))
                if (p.name.StartsWith("Bay_"))
                    kf.parts.Add(new Src { name = p.name, hd = p.name == "Bay_Radiator" || p.name == "Bay_Fan" || p.name == "Bay_Overflow" ? B18 + "B18_Bay_hd.glb" : CV + ".glb", low = CV + "_lo.glb", onEngine = true });
            l.Add(kf);
            return l;
        }

        static readonly Dictionary<string, (string col, string nrm, string rough, string ao)> Looks = new Dictionary<string, (string, string, string, string)>
        {
            { "I4L", (SR + "ENG_I4_Sound_overhaul1_hd", "_normal", "_rough", "_ao") },
            { "I4T", (B18 + "ENG_I4_B18_overhaul1_hd", "_normal", "_rough", "_ao") },
            { "I6", (JZ + "ENG_I6_overhaul1_hd", "_normal", "_rough", "_ao") },
        };

        [MenuItem("PSX Racing/Cars/Bake Finished Engines")]
        public static void Bake()
        {
            var log = new List<string>();
            try
            {
                // (a box whose code was swapped can come up with scripts that have no class: every prefab would be empty)
                int all = 0, linked = 0;
                foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" })) { all++; var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g)); if (ms != null && ms.GetClass() != null) linked++; }
                log.Add($"scripts {all}, with a class {linked}");
                if (linked == 0) throw new Exception("no script has its class: import Assets/PSXRacing/Scripts again and start the editor once more");
                Directory.CreateDirectory(GenDir); Directory.CreateDirectory(OutDir);
                read.Clear();
                var mats = Looks.ToDictionary(k => k.Key, k => MakeMaterial(k.Key, k.Value.col, k.Value.nrm, k.Value.rough, k.Value.ao));
                var defs = Defs();
                SkyShare(defs[0], defs[3], log);
                foreach (var d in defs) log.Add(BakeOne(d, mats[d.look]));
                AssetDatabase.SaveAssets();
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(3); }
            finally
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_engine_real.txt"), string.Join("\n", log));
                Debug.Log("[EngineRealBaker]\n" + string.Join("\n", log));
            }
        }

        static Material MakeMaterial(string look, string col, string nrm, string rough, string ao)
        {
            Texture2D Tex(string src, string name, TextureImporterType type, bool srgb, int max, TextureImporterFormat f)
            {
                string to = GenDir + "/" + name + ".png";
                File.Copy(Path.Combine(Cars, src + ".png"), to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
                var ti = (TextureImporter)AssetImporter.GetAtPath(to);
                ti.textureType = type; ti.sRGBTexture = srgb; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8;
                ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = max; ti.isReadable = false; ti.alphaSource = TextureImporterAlphaSource.None;
                var ps = ti.GetPlatformTextureSettings("Standalone");
                ps.overridden = true; ps.maxTextureSize = max; ps.format = f;
                ti.SetPlatformTextureSettings(ps);
                // the row is the PC's alone: another player carries next to nothing of it
                foreach (var other in new[] { "WebGL", "Android" })
                {
                    var o = ti.GetPlatformTextureSettings(other); o.overridden = true; o.maxTextureSize = 64; o.format = TextureImporterFormat.Automatic; ti.SetPlatformTextureSettings(o);
                }
                ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
            }
            var c = Tex(col, "Engine_" + look, TextureImporterType.Default, true, 2048, TextureImporterFormat.BC7);
            var n = Tex(col + nrm, "Engine_" + look + "_normal", TextureImporterType.NormalMap, false, 2048, TextureImporterFormat.BC5);
            var r = Tex(col + rough, "Engine_" + look + "_rough", TextureImporterType.Default, false, 1024, TextureImporterFormat.BC4);
            var a = Tex(col + ao, "Engine_" + look + "_ao", TextureImporterType.Default, false, 1024, TextureImporterFormat.BC4);
            string mp = GenDir + "/Engine_" + look + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(Shader.Find("PSX/Lit")); AssetDatabase.CreateAsset(m, mp); }
            m.shader = Shader.Find("PSX/Lit");
            m.mainTexture = c; m.color = Color.white;
            if (m.HasProperty("_Affine")) m.SetFloat("_Affine", 0f);
            m.SetTexture("_HDNormal", n); m.SetTexture("_HDRough", r); m.SetTexture("_HDAO", a);
            m.EnableKeyword("PSX_SKYVIS");
            m.DisableKeyword(TextureHD.Keyword);   // (EngineReal.Dress puts it on at load)
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The share of the sky each point of the SR20 and its kit sees, all pieces standing together: 64 rays over the half
        /// space, nothing beyond 0.45 m, a near surface takes more than a far one.</summary>
        static void SkyShare(Def eng, Def kit, List<string> log)
        {
            float t0 = Time.realtimeSinceStartup;
            foreach (bool hd in new[] { true, false })
            {
                var root = new GameObject("SkyShare");
                var all = new List<(Part p, Transform t)>();
                void Add(Src s, bool kitPiece)
                {
                    var p = Read(hd ? s.hd : s.low, kitPiece && !s.onEngine).First(q => q.name == s.name);
                    var g = new GameObject(s.name); g.transform.SetParent(root.transform, false);
                    if (kitPiece && !s.onEngine) { g.transform.localPosition = new Vector3(-s.seat.x, s.seat.z, s.seat.y); g.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); }
                    var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.vertices = p.p; m.triangles = p.tri;
                    g.AddComponent<MeshCollider>().sharedMesh = m;
                    all.Add((p, g.transform));
                }
                foreach (var s in eng.parts) Add(s, false);
                foreach (var s in kit.parts) Add(s, true);
                Physics.SyncTransforms();
                bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
                var dirs = new Vector3[64];
                for (int i = 0; i < 64; i++) { float z = 1f - (i + 0.5f) / 64f, r = Mathf.Sqrt(1f - z * z), f = i * 2.39996323f; dirs[i] = new Vector3(r * Mathf.Cos(f), r * Mathf.Sin(f), z); }
                double sum = 0; int nv = 0;
                foreach (var (p, t) in all)
                {
                    p.sky = new float[p.p.Length];
                    for (int i = 0; i < p.p.Length; i++)
                    {
                        Vector3 n = t.TransformDirection(p.n[i]), at = t.TransformPoint(p.p[i]) + n * 0.003f; var q = Quaternion.FromToRotation(Vector3.forward, n);
                        float open = 0f, w = 0f;
                        foreach (var d in dirs)
                        {
                            float k = d.z + 0.15f; w += k;
                            open += k * (Physics.Raycast(at, q * d, out var h, 0.45f) ? 0.55f * h.distance / 0.45f : 1f);
                        }
                        p.sky[i] = Mathf.Lerp(0.18f, 1f, Mathf.Sqrt(open / w));   // (the root: as open on the whole as the shade the other two deliveries bring)
                        sum += p.sky[i]; nv++;
                    }
                }
                Physics.queriesHitBackfaces = back;
                foreach (var (_, t) in all) UnityEngine.Object.DestroyImmediate(t.GetComponent<MeshCollider>().sharedMesh);
                UnityEngine.Object.DestroyImmediate(root);
                log.Add($"sky share, SR20 and kit, {(hd ? "HD" : "low")}: {nv} points, mean {sum / nv:0.00}");
            }
            log.Add($"sky share took {Time.realtimeSinceStartup - t0:0.0} s");
        }

        static Mesh Build(Part p, string name)
        {
            var m = new Mesh { name = name };
            if (p.p.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = p.p; m.normals = p.n; m.uv = p.uv;
            var c = new Color32[p.p.Length];
            for (int i = 0; i < c.Length; i++) { byte s = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(p.sky != null ? p.sky[i] : 1f)); c[i] = new Color32(s, s, s, 255); }
            m.colors32 = c;
            m.triangles = p.tri;
            m.RecalculateBounds();
            return m;
        }

        static string BakeOne(Def d, Material mat)
        {
            string meshPath = GenDir + "/" + d.key + "_meshes.asset";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(meshPath) != null) AssetDatabase.DeleteAsset(meshPath);
            var go = new GameObject(d.key);
            var k = go.AddComponent<EngineKitDef>();
            k.key = d.key; k.standIn = false; k.isKit = d.kit; k.material = mat; k.exhaustSide = d.kit ? 0 : -1; k.keepHand = d.keepHand;
            k.seatsFor = d.seatsFor; k.fanPos = d.fanPos; k.fanScale = d.fanScale;
            var outP = new List<EngineKitDef.Piece>(); UnityEngine.Object box = null;
            int hdT = 0, loT = 0, inside = 0, turned = 0;
            foreach (var s in d.parts)
            {
                bool car = d.kit && !s.onEngine;
                var ph = Read(s.hd, car).First(q => q.name == s.name); var pl = Read(s.low, car).FirstOrDefault(q => q.name == s.name);
                if (pl == null) throw new Exception($"{d.key}: no light {s.name} in {s.low}");
                var hd = Build(ph, d.key + "_" + s.name + "_hd"); var low = Build(pl, d.key + "_" + s.name + "_low");
                if (box == null) { AssetDatabase.CreateAsset(hd, meshPath); box = hd; } else AssetDatabase.AddObjectToAsset(hd, meshPath);
                AssetDatabase.AddObjectToAsset(low, meshPath);
                // the winding against the authored normals: a face that looks inwards would be a hole in the engine
                for (int t = 0; t < ph.tri.Length; t += 3)
                {
                    var fn = Vector3.Cross(ph.p[ph.tri[t + 1]] - ph.p[ph.tri[t]], ph.p[ph.tri[t + 2]] - ph.p[ph.tri[t]]);
                    if (Vector3.Dot(fn, ph.n[ph.tri[t]] + ph.n[ph.tri[t + 1]] + ph.n[ph.tri[t + 2]]) < 0f) inside++; else turned++;
                }
                outP.Add(new EngineKitDef.Piece { name = s.name, option = s.option, hd = hd, low = low, min = hd.bounds.min, max = hd.bounds.max, inFit = s.fit && !d.kit, onEngine = s.onEngine,
                                                  defaultTransverse = s.seat, defaultLongitudinal = s.seat });
                hdT += ph.tri.Length / 3; loT += pl.tri.Length / 3;
            }
            k.pieces = outP.ToArray();
            string prefab = OutDir + "/" + d.key + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(go, prefab);
            UnityEngine.Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            var mn = Vector3.one * 9f; var mx = -mn; foreach (var p in outP) if (p.inFit) { mn = Vector3.Min(mn, p.min); mx = Vector3.Max(mx, p.max); }
            return $"{d.key,-11}: {outP.Count} pieces, {hdT} triangles HD / {loT} light, {inside} of {inside + turned} faces against their normals" +
                   (d.kit ? "" : $", needs from its mount: front {mx.y:0.000} back {-mn.y:0.000} car-left {mx.x:0.000} car-right {-mn.x:0.000} up {mx.z:0.000} down {-mn.z:0.000} (mount frame)") +
                   $", meshes {new FileInfo(meshPath).Length / 1024} KB";
        }
    }
}

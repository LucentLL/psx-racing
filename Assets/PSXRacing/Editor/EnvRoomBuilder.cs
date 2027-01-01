using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BUILDS THE ROOMS (envpacks-1224): a plan of our own (EnvRoomPlans.cs) set up from the pack's pieces, its light worked out by Unity's
    /// lightmapper twice (a white sky outside; the lamps), the pieces welded into one mesh a material, the panorama of the car's spot
    /// taken by each light, and the whole saved as Resources/EnvRooms/[name].prefab for <see cref="EnvRoom"/>.
    ///
    /// Everything it writes comes from a bought pack, so all of it is gitignored (Resources/EnvRooms and EnvRoomsBuilt); the packs are
    /// staged by tools/env-rooms.ps1. No pack: it says so and leaves.
    ///
    ///   -executeMethod PSXRacing.EditorTools.EnvRoomBuilder.Build   env PSX_ENV_ROOMS=Showroom,Service   PSX_ENV_DRAFT=1 (a quick bake)
    /// </summary>
    public static partial class EnvRoomBuilder
    {
        public const string Pack = "Assets/StoreAssets/FANNC", Built = "Assets/PSXRacing/EnvRoomsBuilt", Res = "Assets/PSXRacing/Resources/EnvRooms";

        /// <summary>One room's plan. Metres, the car's spot at the origin, y up, the floor at 0.</summary>
        public class Plan
        {
            public string name, pack;
            /// <summary>Whose street stands outside (Own/street_X_noon.png ...), when not a street of its own.</summary>
            public string street;
            public GameObject root;
            public EnvRoom room;
            public float texelsPerMetre = 34f, lampAtCar = 0.5f;
            /// <summary>Pack materials whose maps stay at 1024 (the rest: 512).</summary>
            public HashSet<string> big = new HashSet<string>();
            /// <summary>Pack materials that get a picture of ours for the pack's (a wall painted white): material name, picture under Own.</summary>
            public readonly Dictionary<string, string> repaint = new Dictionary<string, string>();
            /// <summary>Drawn plain in the picture the paint mirrors: names that begin so. A roof deck's ribs drew rings like a map's contour lines in
            /// every hood under it.</summary>
            public string plainInMirror;
            /// <summary>A last word on a material of the room, by its pack name.</summary>
            public System.Action<Material> tune;
            public readonly List<Light> lamps = new List<Light>();
            /// <summary>Lit only while the day is baked: the sky in a window the shell keeps shut.</summary>
            public readonly List<Light> dayLamps = new List<Light>();
            /// <summary>What no camera of the pages can see is left out of the saved room (<see cref="LeaveOut"/>). Not for a room with windows: the
            /// picture its paint mirrors is taken again when the street outside changes, and wants every wall.</summary>
            public bool leaveOut;
            /// <summary>Standing there for the bake only: the pieces are thin and end where they meet, and the white sky came in at every seam.</summary>
            public readonly List<GameObject> blocks = new List<GameObject>();

            /// <summary>A lid, a slab and walls round everything from <paramref name="a"/> to <paramref name="b"/>, open on the sides named
            /// ("-x" "+x" "-z" "+z"). For the bake only.</summary>
            public void Shell(Vector3 a, Vector3 b, string open = "")
            {
                Vector3 c = (a + b) * 0.5f, s = b - a; const float T = 0.5f;
                void B(Vector3 at, Vector3 size)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.name = "block"; go.transform.SetParent(root.transform.parent, false); go.transform.position = at; go.transform.localScale = size;
                    blocks.Add(go);
                }
                B(new Vector3(c.x, b.y + T * 0.5f, c.z), new Vector3(s.x + 2f * T, T, s.z + 2f * T));
                B(new Vector3(c.x, a.y - T * 0.5f, c.z), new Vector3(s.x + 2f * T, T, s.z + 2f * T));
                if (!open.Contains("-x")) B(new Vector3(a.x - T * 0.5f, c.y, c.z), new Vector3(T, s.y, s.z + 2f * T));
                if (!open.Contains("+x")) B(new Vector3(b.x + T * 0.5f, c.y, c.z), new Vector3(T, s.y, s.z + 2f * T));
                if (!open.Contains("-z")) B(new Vector3(c.x, c.y, a.z - T * 0.5f), new Vector3(s.x + 2f * T, s.y, T));
                if (!open.Contains("+z")) B(new Vector3(c.x, c.y, b.z + T * 0.5f), new Vector3(s.x + 2f * T, s.y, T));
            }
            readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

            /// <summary>What stays a thing of its own in the finished room (garage153: MY CARS lights it up, opens it or leaves it out): all that
            /// <paramref name="fill"/> puts down goes under "Thing_name". <paramref name="loose"/>: only there for who owns it, so it throws no
            /// baked shadow, is in no mirror and is saved switched off.</summary>
            public void Thing(string name, System.Action fill, bool loose = false)
            {
                var go = new GameObject("Thing_" + name); go.transform.SetParent(root.transform, false);
                into = go.transform; if (loose) this.loose.Add(name);
                try { fill(); } finally { into = null; }
            }
            Transform into;
            public readonly HashSet<string> loose = new HashSet<string>();
            public Transform Into => into != null ? into : root.transform;

            public GameObject Put(string piece, float x, float y, float z, float yaw = 0f, float s = 1f, Vector3? scale = null, float pitch = 0f, float roll = 0f)
            {
                if (!prefabs.TryGetValue(piece, out var p))
                {
                    // "Service/Lamp_01": a piece of another of the packs
                    int cut = piece.IndexOf('/'); string pack = cut > 0 ? piece.Substring(0, cut) : this.pack, key = piece;
                    if (cut > 0) piece = piece.Substring(cut + 1);
                    p = AssetDatabase.LoadAssetAtPath<GameObject>($"{Pack}/{pack}/Prefabs/{piece}.prefab");
                    if (p == null)
                        foreach (var g in AssetDatabase.FindAssets(piece + " t:Prefab", new[] { $"{Pack}/{pack}" }))
                        {
                            var path = AssetDatabase.GUIDToAssetPath(g);
                            if (Path.GetFileNameWithoutExtension(path) == piece) p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        }
                    if (p == null) throw new System.Exception("no piece " + piece);
                    prefabs[key] = p; piece = key;
                }
                var go = (GameObject)Object.Instantiate(p, Into);
                go.name = piece.Substring(piece.IndexOf('/') + 1);
                go.transform.localPosition = new Vector3(x, y, z);
                go.transform.localRotation = Quaternion.Euler(pitch, yaw, roll) * p.transform.localRotation;
                go.transform.localScale = Vector3.Scale(p.transform.localScale, scale ?? Vector3.one * s);
                FirstLod(go);
                return go;
            }

            static void FirstLod(GameObject go)
            {
                foreach (var lg in go.GetComponentsInChildren<LODGroup>(true))
                {
                    var lods = lg.GetLODs();
                    var keep = new HashSet<Renderer>(lods.Length > 0 ? lods[0].renderers : new Renderer[0]);
                    for (int i = 1; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null && !keep.Contains(r)) Object.DestroyImmediate(r.gameObject);
                    Object.DestroyImmediate(lg);
                }
                foreach (var a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
                foreach (var a in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(a);
            }

            /// <summary>A flat picture of ours on a wall, a stand or the ground: centre, size, facing yaw (pitch 90 = lying face up).</summary>
            public GameObject Card(string name, Material m, Vector3 at, Vector2 size, float yaw, float pitch = 0f, Vector2? tile = null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Into, false);
                go.transform.localPosition = at;
                go.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = CardMesh(size, tile ?? Vector2.one, name);
                go.AddComponent<MeshRenderer>().sharedMaterial = m;
                return go;
            }

            /// <summary>A plain box of ours (a plinth, a header, a wall's back).</summary>
            public GameObject Box(string name, Material m, Vector3 at, Vector3 size, float yaw = 0f)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.name = name; go.transform.SetParent(Into, false);
                go.transform.localPosition = at; go.transform.localScale = size; go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
                return go;
            }

            /// <summary>A lamp for the bake only: a lit rectangle looking down (or along <paramref name="dir"/>).</summary>
            public void Lamp(Vector3 at, Vector2 size, Color c, float power, Vector3? dir = null)
            {
                var go = new GameObject("lamp");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = at;
                var d = dir ?? Vector3.down;
                go.transform.localRotation = Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up);
                var l = go.AddComponent<Light>();
                l.type = LightType.Rectangle; l.areaSize = size; l.color = c; l.intensity = power; l.range = 40f;
                l.lightmapBakeType = LightmapBakeType.Baked; l.shadows = LightShadows.Soft;
                lamps.Add(l);
            }

            /// <summary>A round spot for the bake only.</summary>
            public void Spot(Vector3 at, Vector3 dir, float angle, Color c, float power)
            {
                var go = new GameObject("spot");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = at; go.transform.localRotation = Quaternion.LookRotation(dir);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = angle; l.innerSpotAngle = angle * 0.45f; l.color = c; l.intensity = power; l.range = 14f;
                l.lightmapBakeType = LightmapBakeType.Baked; l.shadows = LightShadows.Soft;
                lamps.Add(l);
            }
        }

        static Mesh CardMesh(Vector2 s, Vector2 tile, string name)
        {
            var m = new Mesh { name = name };
            float x = s.x * 0.5f, y = s.y * 0.5f;
            // faces -z at yaw 0: whoever looks along +z sees it the right way round
            m.vertices = new[] { new Vector3(-x, -y, 0), new Vector3(-x, y, 0), new Vector3(x, y, 0), new Vector3(x, -y, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, tile.y), new Vector2(tile.x, tile.y), new Vector2(tile.x, 0) };
            m.uv2 = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.normals = Enumerable.Repeat(Vector3.back, 4).ToArray();
            m.tangents = Enumerable.Repeat(new Vector4(1, 0, 0, -1), 4).ToArray();
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------

        /// <summary>PSX_ENV_DRAFT: 1 a quick bake to look at a plan, 2 between (minutes), else the full one.</summary>
        static bool Draft => System.Environment.GetEnvironmentVariable("PSX_ENV_DRAFT") == "1";
        static bool Fine => System.Environment.GetEnvironmentVariable("PSX_ENV_DRAFT") != "2";

        public static void Build()
        {
            var names = (System.Environment.GetEnvironmentVariable("PSX_ENV_ROOMS") ?? "Showroom").Split(',');
            foreach (var n in names)
            {
                try { BuildOne(n.Trim()); }
                catch (System.Exception e) { Debug.LogError("[EnvRooms] FAIL " + n + ": " + e); }
            }
            AssetDatabase.SaveAssets();
            Needs();
            Debug.Log("[EnvRooms] DONE");
        }

        /// <summary>The panoramas of rooms already baked (minutes less than a bake; needs the graphics card).</summary>
        public static void Panos()
        {
            foreach (var n in (System.Environment.GetEnvironmentVariable("PSX_ENV_ROOMS") ?? "Showroom").Split(','))
            {
                string name = n.Trim(), path = $"{Res}/{name}.prefab";
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (p == null) { Debug.LogError("[EnvRooms] FAIL no room " + path); continue; }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = (GameObject)Object.Instantiate(p);
                go.name = name;
                try { Panoramas(PlanOf(name), go.GetComponent<EnvRoom>(), $"{Built}/{name}"); PrefabUtility.SaveAsPrefabAsset(go, path); }
                catch (System.Exception e) { Debug.LogError("[EnvRooms] FAIL panos " + name + ": " + e); }
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            Needs();
        }

        /// <summary>
        /// The finished rooms with the plan's material settings of today and the window's cover bars, in seconds instead of a bake: a bar
        /// takes its light from the frame it stands on. A full Build bakes the same bars properly.
        /// </summary>
        public static void Retouch()
        {
            foreach (var n in (System.Environment.GetEnvironmentVariable("PSX_ENV_ROOMS") ?? "Showroom").Split(','))
            {
                string name = n.Trim(), path = $"{Res}/{name}.prefab", dir = $"{Built}/{name}";
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (p == null) { Debug.LogError("[EnvRooms] FAIL no room " + path); continue; }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = (GameObject)Object.Instantiate(p); go.name = name;
                var plan = PlanOf(name);
                plan.root = new GameObject("plan"); plan.room = plan.root.AddComponent<EnvRoom>();
                Fill(plan);
                var rs = go.GetComponentsInChildren<MeshRenderer>(true);
                int tuned = 0;
                foreach (var m in rs.Select(r => r.sharedMaterial).Where(m => m != null && m.shader.name == "PSX/Room").Distinct())
                {
                    string keep = m.name;
                    // (a finished room's materials are "<room> <plan's name>", then "floor" for what the mirror leaves out and the light map's number)
                    if (keep.StartsWith(name + " ")) m.name = keep.Substring(name.Length + 1);
                    m.name = System.Text.RegularExpressions.Regex.Replace(m.name, @"( floor)?( \d+)?$", "");
                    plan.tune?.Invoke(m);
                    m.name = keep; EditorUtility.SetDirty(m); tuned++;
                }
                var was = go.GetComponent<EnvRoom>();
                was.streetTurn = plan.room.streetTurn; was.streetBack = plan.room.streetBack; was.outLamp = plan.room.outLamp; was.outRow = plan.room.outRow;
                was.outLampCol = plan.room.outLampCol; was.outGround = plan.room.outGround; was.outGroundY = plan.room.outGroundY;
                was.streetSet = Streets(plan.street ?? name.ToLowerInvariant()); was.street = null;
                // (the lot is the street's own now: PSX/RoomSky)
                foreach (var r in rs.Where(r => IsOutside(r.sharedMaterial)).ToArray()) { was.floors = was.floors.Where(f => f != r).ToArray(); Object.DestroyImmediate(r.gameObject); }
                rs = go.GetComponentsInChildren<MeshRenderer>(true);
                int bars = 0;
                if (name == "Showroom")
                {
                    foreach (var old in rs.Where(r => r.name == "Bars").ToArray())
                    {
                        AssetDatabase.RemoveObjectFromAsset(old.GetComponent<MeshFilter>().sharedMesh);
                        Object.DestroyImmediate(old.gameObject);
                    }
                    rs = go.GetComponentsInChildren<MeshRenderer>(true);
                    CoverBars(plan);
                    var mat = rs.Select(r => r.sharedMaterial).First(m => m.name.Contains("Mullion"));
                    // one light for the whole bar: the middle one of all the frame's corners that face the room (a corner next to a seam is black)
                    var from = new List<(float l, Vector2 uv)>();
                    var lit = new[] { "day", "lamp" }.Select(k => { var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes($"{dir}/{name}_{k}0.png")); return t; }).ToArray();
                    foreach (var r in rs.Where(r => r.sharedMaterial.shader.name == "PSX/Room" && r.sharedMaterial.GetTexture("_LMDay") == mat.GetTexture("_LMDay")))
                    {
                        var m = r.GetComponent<MeshFilter>().sharedMesh; var mv = m.vertices; var mn = m.normals; var mu = m.uv2;
                        for (int i = 0; i < mv.Length; i++) if (Mathf.Abs(mv[i].x - plan.room.winD) < 0.25f && mv[i].y > 1f && mv[i].y < 3.6f && mn[i].x > 0.7f)
                                from.Add((lit.Sum(t => t.GetPixelBilinear(mu[i].x, mu[i].y).grayscale), mu[i]));
                    }
                    from.Sort((a, b) => a.l.CompareTo(b.l));
                    var one = from.Count > 0 ? from[from.Count * 3 / 5].uv : Vector2.zero;
                    Debug.Log($"[EnvRooms] bars: light of {from.Count} corners, darkest {(from.Count > 0 ? from[0].l : 0f):F2}, brightest {(from.Count > 0 ? from[from.Count - 1].l : 0f):F2}, taken {(from.Count > 0 ? from[from.Count * 3 / 5].l : 0f):F2}");
                    foreach (var t in lit) Object.DestroyImmediate(t);
                    var v = new List<Vector3>(); var nn = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var tri = new List<int>();
                    foreach (var b in plan.root.GetComponentsInChildren<MeshFilter>().Where(f => f.name == "Bar"))
                    {
                        var m = b.sharedMesh; var M = b.transform.localToWorldMatrix; int at = v.Count; var mv = m.vertices; var mn = m.normals;
                        for (int i = 0; i < mv.Length; i++)
                        {
                            var w = M.MultiplyPoint3x4(mv[i]); var wn = b.transform.rotation * mn[i];
                            v.Add(w); nn.Add(wn); uv.Add(Vector2.zero); uv2.Add(one);
                        }
                        tri.AddRange(m.triangles.Select(i => i + at)); bars++;
                    }
                    if (bars > 0)
                    {
                        var m = new Mesh { name = "Bars" };
                        m.SetVertices(v); m.SetNormals(nn); m.SetTangents(v.Select(_ => new Vector4(0, 0, 1, 1)).ToList()); m.SetUVs(0, uv); m.SetUVs(1, uv2); m.SetTriangles(tri, 0); m.RecalculateBounds();
                        AssetDatabase.AddObjectToAsset(m, $"{dir}/{name}_meshes.asset");
                        var c = new GameObject("Bars"); c.transform.SetParent(go.transform, false);
                        c.AddComponent<MeshFilter>().sharedMesh = m;
                        var mr = c.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                }
                foreach (var b in plan.blocks) if (b != null) Object.DestroyImmediate(b);
                foreach (var l in plan.lamps) if (l != null) Object.DestroyImmediate(l.gameObject);
                Object.DestroyImmediate(plan.root);
                PrefabUtility.SaveAsPrefabAsset(go, path);
                Object.DestroyImmediate(go);
                Debug.Log($"[EnvRooms] {name} retouched: {tuned} materials, {bars} bars");
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>What a project needs to have the rooms (tools/env-rooms.ps1 -Pack): the prefabs and every file they hold, no scripts.</summary>
        static void Needs()
        {
            if (!AssetDatabase.IsValidFolder(Res)) return;
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { Res }))
            {
                // one list a room, and only what is not in the repository: a kit must never bring an older file of ours over a newer one
                string at = AssetDatabase.GUIDToAssetPath(g);
                var all = new SortedSet<string>(AssetDatabase.GetDependencies(at, true).Where(d =>
                    d.StartsWith("Assets/StoreAssets/") || d.StartsWith(Built + "/") || d.StartsWith(Res + "/")).Where(d => !d.EndsWith(".cs") && !d.EndsWith(".shader")));
                // (its street is read by name)
                foreach (var f in Directory.GetFiles(Res, $"street_{AssetDatabase.LoadAssetAtPath<GameObject>(at).GetComponent<EnvRoom>().streetSet}_*.png")) all.Add(f.Replace('\\', '/'));
                foreach (var f in Directory.GetFiles(Res, Path.GetFileNameWithoutExtension(at) + "_things.txt")) all.Add(f.Replace('\\', '/'));   // (and its list of things)
                File.WriteAllLines($"{Built}/needs_{Path.GetFileNameWithoutExtension(at)}.txt", all);
            }
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        static void BuildOne(string name)
        {
            var t0 = System.DateTime.Now;
            var plan = PlanOf(name);
            if (plan == null) { Debug.LogError("[EnvRooms] no plan " + name); return; }
            if (!AssetDatabase.IsValidFolder($"{Pack}/{plan.pack}")) { Debug.LogError($"[EnvRooms] MISSING {Pack}/{plan.pack} (tools/env-rooms.ps1 stages it)"); return; }
            string dir = $"{Built}/{name}";
            AssetDatabase.DeleteAsset(dir);
            Folder(dir); Folder(Res);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, $"{dir}/Bake.unity");
            plan.root = new GameObject(name);
            plan.room = plan.root.AddComponent<EnvRoom>();
            plan.room.room = name;
            plan.room.panoShader = Shader.Find("Hidden/PSX/RoomPano");
            plan.room.streetSet = Streets(plan.street ?? name.ToLowerInvariant());
            Fill(plan);
            Imports(plan);
            Dress(plan);
            if (name == "Showroom") CoverBars(plan);
            OpenWindows(plan);

            // ---- the light, twice ----
            var rs = plan.root.GetComponentsInChildren<MeshRenderer>().ToList();
            var shown = new Dictionary<MeshRenderer, Material[]>();
            foreach (var r in rs)
            {
                shown[r] = r.sharedMaterials;
                bool lit = !Skip(r);
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, lit ? StaticEditorFlags.ContributeGI : 0);
                r.receiveGI = ReceiveGI.Lightmaps;
                r.shadowCastingMode = lit && !r.name.StartsWith("Sign") && !r.name.StartsWith("Line") && !plan.loose.Contains(ThingOf(r.transform)) ? ShadowCastingMode.TwoSided : ShadowCastingMode.Off;
                if (!lit) { r.enabled = false; continue; }
                r.sharedMaterials = r.sharedMaterials.Select(BakeMaterial).ToArray();
            }
            var dark = new Material(Shader.Find("Universal Render Pipeline/Lit")); dark.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.05f));
            foreach (var g in plan.blocks)
            {
                var br = g.GetComponent<MeshRenderer>();
                br.sharedMaterial = dark; br.shadowCastingMode = ShadowCastingMode.TwoSided;
                GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.ContributeGI);
                br.receiveGI = ReceiveGI.LightProbes;
            }
            var set = new LightingSettings
            {
                name = "RoomBake", bakedGI = true, realtimeGI = false, lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                lightmapResolution = Draft ? Mathf.Min(12f, plan.texelsPerMetre * 0.6f) : plan.texelsPerMetre * (Fine ? 1f : 0.7f), lightmapPadding = 4, lightmapMaxSize = Draft ? 1024 : 2048,
                directSampleCount = Draft ? 16 : Fine ? 64 : 32, indirectSampleCount = Draft ? 96 : Fine ? 512 : 256, environmentSampleCount = Draft ? 96 : Fine ? 768 : 256,
                maxBounces = 5, minBounces = 2, directionalityMode = LightmapsMode.NonDirectional, prioritizeView = false,
                filteringMode = LightingSettings.FilterMode.Auto, ao = false, lightmapCompression = LightmapCompression.None,
            };
            Lightmapping.lightingSettings = set;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = false;

            RenderSettings.ambientLight = Color.white;
            foreach (var l in plan.lamps) l.enabled = plan.dayLamps.Contains(l);
            // (a room without a window gets nothing from the sky: that bake only has to lay the pieces out like the next one)
            bool shut = plan.room.wins == null || plan.room.wins.Length == 0;
            var fine = (set.directSampleCount, set.indirectSampleCount, set.environmentSampleCount, set.maxBounces);
            if (shut) { set.directSampleCount = 1; set.indirectSampleCount = 8; set.environmentSampleCount = 8; set.minBounces = 1; set.maxBounces = 1; }
            var day = Bake(rs, dir, "day", out var dayAt);
            if (shut) { (set.directSampleCount, set.indirectSampleCount, set.environmentSampleCount, set.maxBounces) = fine; set.minBounces = 2; }
            RenderSettings.ambientLight = Color.black;
            foreach (var l in plan.lamps) l.enabled = !plan.dayLamps.Contains(l);
            var lamp = Bake(rs, dir, "lamp", out var lampAt);
            int moved = 0;
            foreach (var r in rs) if (!Skip(r) && (dayAt[r].index != lampAt[r].index || (dayAt[r].st - lampAt[r].st).sqrMagnitude > 1e-8f)) moved++;
            if (moved > 0) throw new System.Exception($"the two bakes laid {moved} pieces out differently");
            OneSheet(day, lamp, dayAt);
            Debug.Log($"[EnvRooms] {name} baked, {day.Count} map(s), {(System.DateTime.Now - t0).TotalMinutes:F1} min");

            foreach (var g in plan.blocks) Object.DestroyImmediate(g);
            // ---- weld ----
            foreach (var r in rs) { r.sharedMaterials = shown[r]; r.enabled = true; }
            var made = Weld(plan, rs, dayAt, day, lamp, dir);
            // ---- the panoramas: pictures, so they want the graphics card (the bake does not: run Build with -nographics, then Panos) ----
            bool card = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if (card) Panoramas(plan, made, dir);
            if (plan.leaveOut) LeaveOut(made);
            string path = $"{Res}/{name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(made.gameObject, path);
            // (what the game asks before it makes the page of this room's things: GarageRoom.InBuild)
            var things = made.transform.Cast<Transform>().Where(t => t.name.StartsWith("Thing_")).Select(t => t.name.Substring(6)).ToArray();
            if (things.Length > 0) { File.WriteAllLines($"{Res}/{name}_things.txt", things); AssetDatabase.ImportAsset($"{Res}/{name}_things.txt"); }
            AssetDatabase.SaveAssets();
            Report(name, path);
            if (!card) Debug.Log($"[EnvRooms] {name}: no graphics card in this run; EnvRoomBuilder.Panos takes its panoramas");
            Debug.Log($"[EnvRooms] {name} BUILT in {(System.DateTime.Now - t0).TotalMinutes:F1} min");
        }

        /// <summary>
        /// Leaves out every triangle no camera of the pages can see. The camera stands still on one line behind the car (CarViewer.PlaceRoomCamera)
        /// and the car turns, so the far side of a parked car, the backs of the columns and all that lies behind the camera are never drawn; the
        /// floor's mirror looks from the same places under the floor. Done last: the light and the picture the paint mirrors had all of it.
        /// </summary>
        static void LeaveOut(EnvRoom room)
        {
            const float Side = 50f;   // (the widest stage sees 37 degrees to each side)
            var turn = Quaternion.Euler(room.camPitch, room.camYaw, 0f); var flat = Quaternion.Euler(0f, room.camYaw, 0f) * Vector3.forward;
            var eyes = new List<Vector3>();
            foreach (float d in new[] { 3f, 5f, 7f, room.camBack }) foreach (float h in new[] { 0.45f, 1.1f })
            { var e = Vector3.up * h + turn * new Vector3(0f, 0f, -d); eyes.Add(e); eyes.Add(new Vector3(e.x, -e.y, e.z)); }
            long before = 0, after = 0;
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.GetComponent<MeshFilter>().sharedMesh; var mat = r.sharedMaterial;
                var tri = m.triangles; before += tri.Length / 3;
                if (IsSky(mat) || IsGlass(mat) || (mat.HasProperty("_Cull") && mat.GetFloat("_Cull") < 0.5f)) { after += tri.Length / 3; continue; }
                var v = m.vertices; var keep = new List<int>(tri.Length);
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    Vector3 a = v[tri[i]], b = v[tri[i + 1]], c = v[tri[i + 2]], n = Vector3.Cross(b - a, c - a).normalized, mid = (a + b + c) / 3f;
                    bool seen = false;
                    foreach (var e in eyes)
                    {
                        if (Vector3.Dot(n, (e - mid).normalized) < -0.03f && Vector3.Dot(n, (e - a).normalized) < -0.03f) continue;
                        // beside or behind the view with all three corners on one side of it
                        bool In(Vector3 p) { var q = p - e; q.y = 0f; return Vector3.Angle(flat, q) < Side; }
                        float Which(Vector3 p) { var q = p - e; return Mathf.Sign(flat.z * q.x - flat.x * q.z); }
                        if (In(a) || In(b) || In(c) || In(mid) || Which(a) != Which(b) || Which(b) != Which(c)) { seen = true; break; }
                    }
                    if (seen) { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                }
                if (keep.Count == 0) { Object.DestroyImmediate(r.gameObject); continue; }
                after += keep.Count / 3;
                if (keep.Count == tri.Length) continue;
                m.SetTriangles(keep, 0); MeshUtility.Optimize(m); m.RecalculateBounds(); EditorUtility.SetDirty(m);
            }
            room.floors = room.floors.Where(f => f != null).ToArray();
            Debug.Log($"[EnvRooms] {room.room}: {before - after} of {before} triangles no camera sees, left out");
        }

        /// <summary>The street's pictures as a build reads them (Resources/EnvRooms/street_[set]_[season]_[hour]), from the ones staged in Own: a
        /// set of the room's own, or "main", every other room's.</summary>
        static string Streets(string set)
        {
            // (Unity does not look into a folder whose name ends in ~: the pictures are imported once, as the build's own copies)
            string src = Directory.Exists(OwnArt + "/street~") ? OwnArt + "/street~" : OwnArt;
            if (!File.Exists($"{src}/street_{set}_fall_noon.png")) set = "main";
            Folder(Res);
            var all = Directory.GetFiles(src, $"street_{set}_*.png").Select(f => (from: f, to: $"{Res}/{Path.GetFileName(f)}")).ToArray();
            if (all.Length == 0) { Debug.LogWarning("[EnvRooms] no street pictures (tools/env-rooms-street.py): a tree line stands outside"); return set; }
            bool Right(string to) => AssetImporter.GetAtPath(to) is TextureImporter t && t.maxTextureSize == 4096 && t.wrapMode == TextureWrapMode.Clamp && t.alphaIsTransparency && !t.mipmapEnabled;
            void Set(string to)
            {
                if (!(AssetImporter.GetAtPath(to) is TextureImporter ti)) return;
                ti.maxTextureSize = 4096; ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
                var phone = ti.GetPlatformTextureSettings("Android"); phone.overridden = true; phone.maxTextureSize = 1024; phone.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(phone);
                ti.npotScale = TextureImporterNPOTScale.None; ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
            bool Same((string from, string to) f) => File.Exists(f.to) && new FileInfo(f.to).Length == new FileInfo(f.from).Length && File.ReadAllBytes(f.to).SequenceEqual(File.ReadAllBytes(f.from));
            var work = all.Where(f => !Same(f) || !Right(f.to)).ToList();
            if (work.Count > 0)
            {
                // One picture is set up by hand; the others are laid beside a copy of its settings and come in together, once each (one at a
                // time, twice each, they took ten minutes on a busy machine).
                string like = all.Select(f => f.to).FirstOrDefault(to => Right(to));
                if (like == null)
                {
                    like = work[0].to; File.Copy(work[0].from, like, true); AssetDatabase.ImportAsset(like); Set(like); work.RemoveAt(0);
                }
                string pattern = File.ReadAllText(like + ".meta");
                var id = new System.Text.RegularExpressions.Regex(@"(?m)^guid: [0-9a-f]{32}");
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var (from, to) in work)
                    {
                        string guid = File.Exists(to + ".meta") ? id.Match(File.ReadAllText(to + ".meta")).Value : "";
                        if (guid == "") guid = "guid: " + System.Guid.NewGuid().ToString("N");
                        File.Copy(from, to, true); File.WriteAllText(to + ".meta", id.Replace(pattern, guid, 1));
                        AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceUpdate);
                    }
                }
                finally { AssetDatabase.StopAssetEditing(); }
                foreach (var f in work) if (!Right(f.to)) { Debug.LogWarning($"[EnvRooms] {f.to} did not take its settings with it: set by hand"); Set(f.to); }
            }
            Debug.Log($"[EnvRooms] street '{set}': {all.Length} pictures, {work.Count} brought in together");
            return set;
        }

        static bool IsOutside(Material m) => m != null && m.HasProperty("_Outside") && m.GetFloat("_Outside") > 0.5f;
        static bool IsGlass(Material m) => m != null && (m.name.StartsWith("Glass") || m.shader.name == "PSX/RoomGlass");
        static bool IsSky(Material m) => m != null && m.shader.name == "PSX/RoomSky";
        /// <summary>The thing a piece belongs to (Plan.Thing), "" = the room itself.</summary>
        static string ThingOf(Transform t) { for (; t != null; t = t.parent) if (t.name.StartsWith("Thing_")) return t.name.Substring(6); return ""; }
        static bool Skip(MeshRenderer r) => r.sharedMaterials.All(m => IsGlass(m) || IsSky(m));

        /// <summary>The pack files the plan uses: a second uv set for the light, readable while we weld, and map sizes that suit a menu.</summary>
        static void Imports(Plan plan)
        {
            var meshes = new HashSet<string>();
            foreach (var mf in plan.root.GetComponentsInChildren<MeshFilter>())
            {
                var p = mf.sharedMesh != null ? AssetDatabase.GetAssetPath(mf.sharedMesh) : null;
                if (!string.IsNullOrEmpty(p) && p.StartsWith(Pack)) meshes.Add(p);
            }
            var mats = new HashSet<Material>(plan.root.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials).Where(m => m != null));
            int n = 0;
            AssetDatabase.StartAssetEditing();   // (every setting first, then one import for all of them)
            try
            {
                foreach (var p in meshes)
                    if (AssetImporter.GetAtPath(p) is ModelImporter mi && (!mi.isReadable || !mi.generateSecondaryUV))
                    {
                        mi.isReadable = true; mi.generateSecondaryUV = true;
                        mi.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
                        mi.secondaryUVMinLightmapResolution = 30f;
                        mi.SaveAndReimport();
                    }
                foreach (var m in mats)
                    foreach (var id in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                    {
                        var t = m.HasProperty(id) ? m.GetTexture(id) : null;
                        var p = t != null ? AssetDatabase.GetAssetPath(t) : null;
                        if (string.IsNullOrEmpty(p) || !p.StartsWith(Pack) || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                        int want = plan.big.Contains(m.name) ? 1024 : id == "_OcclusionMap" || id == "_MetallicGlossMap" ? 256 : 512;
                        if (ti.maxTextureSize == want && ti.textureCompression == TextureImporterCompression.Compressed) continue;
                        ti.maxTextureSize = want; ti.textureCompression = TextureImporterCompression.Compressed; ti.crunchedCompression = false;
                        ti.anisoLevel = 8; ti.SaveAndReimport(); n++;
                    }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Debug.Log($"[EnvRooms] {plan.name}: {meshes.Count} meshes, {mats.Count} materials, {n} maps resized");
        }

        /// <summary>The pack's materials as ours, repainted and tuned, before the bake: the light has to bounce off what will be seen.</summary>
        static void Dress(Plan plan)
        {
            var done = new Dictionary<Material, Material>();
            Material D(Material src)
            {
                if (src == null || IsGlass(src) || IsSky(src)) return src;
                if (done.TryGetValue(src, out var m)) return m;
                m = src.shader.name == "PSX/Room" ? new Material(src) : new Material(EnvRoomSurvey.Room(src));
                m.name = src.name;
                if (plan.repaint.TryGetValue(src.name, out var png)) m.SetTexture("_MainTex", OwnPicture(png, false));
                plan.tune?.Invoke(m);
                return done[src] = m;
            }
            foreach (var r in plan.root.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterials = r.sharedMaterials.Select(D).ToArray();
        }

        /// <summary>A frame and its pane are one piece in the packs; the pane would keep the day out of the bake, so it gets a piece of its own.</summary>
        static void OpenWindows(Plan plan)
        {
            foreach (var r in plan.root.GetComponentsInChildren<MeshRenderer>())
            {
                var ms = r.sharedMaterials;
                if (!ms.Any(IsGlass) || ms.All(IsGlass)) continue;
                var mf = r.GetComponent<MeshFilter>();
                var src = mf.sharedMesh;
                Mesh Part(bool glass)
                {
                    var m = Object.Instantiate(src);
                    var keep = Enumerable.Range(0, src.subMeshCount).Where(i => IsGlass(ms[Mathf.Min(i, ms.Length - 1)]) == glass).ToArray();
                    var tri = keep.Select(i => src.GetIndices(i)).ToArray();
                    m.subMeshCount = keep.Length;
                    for (int i = 0; i < keep.Length; i++) m.SetTriangles(tri[i], i);
                    m.name = src.name + (glass ? " glass" : " frame");
                    return m;
                }
                var pane = new GameObject(r.name + " pane");
                pane.transform.SetParent(r.transform, false);
                pane.AddComponent<MeshFilter>().sharedMesh = Part(true);
                pane.AddComponent<MeshRenderer>().sharedMaterials = ms.Where(IsGlass).ToArray();
                mf.sharedMesh = Part(false);
                r.sharedMaterials = ms.Where(m => !IsGlass(m)).ToArray();
            }
        }

        static readonly Dictionary<Material, Material> bakeMats = new Dictionary<Material, Material>();
        static Material BakeMaterial(Material src)
        {
            if (src == null) return null;
            if (bakeMats.TryGetValue(src, out var m) && m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = src.name + " bake" };
            var t = src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
            m.SetTexture("_BaseMap", t);
            if (src.HasProperty("_MainTex")) { m.SetTextureScale("_BaseMap", src.GetTextureScale("_MainTex")); m.SetTextureOffset("_BaseMap", src.GetTextureOffset("_MainTex")); }
            m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0f);
            if (IsGlass(src)) m.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f));
            if (src.HasProperty("_Cutoff") && src.GetFloat("_Cutoff") > 0f)
            {
                // cut out for the light too: painted letters cast no board's shadow on their wall
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", src.GetFloat("_Cutoff")); m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            bakeMats[src] = m;
            return m;
        }

        struct Seat { public int index; public Vector4 st; }
        class Map { public Color[] px; public int w, h; }

        static List<Map> Bake(List<MeshRenderer> rs, string dir, string tag, out Dictionary<MeshRenderer, Seat> seats)
        {
            Lightmapping.Clear();
            var t0 = System.DateTime.Now;
            if (!Lightmapping.Bake()) throw new System.Exception("the lightmapper said no (" + tag + ")");
            seats = new Dictionary<MeshRenderer, Seat>();
            foreach (var r in rs) seats[r] = new Seat { index = r.lightmapIndex, st = r.lightmapScaleOffset };
            var list = new List<Map>();
            foreach (var lm in LightmapSettings.lightmaps)
            {
                string from = AssetDatabase.GetAssetPath(lm.lightmapColor), to = $"{dir}/raw_{tag}_{list.Count}.exr";
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to);
                var ti = (TextureImporter)AssetImporter.GetAtPath(to);
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.isReadable = true; ti.mipmapEnabled = false; ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 4096;
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.RGBAFloat });
                ti.SaveAndReimport();
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(to);
                list.Add(new Map { px = t.GetPixels(), w = t.width, h = t.height });
                AssetDatabase.DeleteAsset(to);
            }
            if (list.Count == 0) throw new System.Exception("no light map came out of the bake (" + tag + ")");
            Debug.Log($"[EnvRooms] bake {tag}: {list.Count} map(s) {list[0].w}x{list[0].h}, brightest {list.Max(m => m.px.Max(c => c.maxColorComponent)):F2}, {(System.DateTime.Now - t0).TotalMinutes:F1} min");
            return list;
        }

        /// <summary>The lightmapper fills several small maps where one would do, and every material that has pieces in two of them is drawn twice:
        /// they are laid side by side as one.</summary>
        static void OneSheet(List<Map> day, List<Map> lamp, Dictionary<MeshRenderer, Seat> seats)
        {
            int n = day.Count, w = day.Sum(m => m.w), h = day.Max(m => m.h);
            if (n < 2 || w > 4096 || lamp.Count != n) return;
            for (int i = 0; i < n; i++) if (lamp[i].w != day[i].w || lamp[i].h != day[i].h) return;
            var x0 = new int[n]; for (int i = 1; i < n; i++) x0[i] = x0[i - 1] + day[i - 1].w;
            var sizes = day.Select(m => (m.w, m.h)).ToArray();
            foreach (var list in new[] { day, lamp })
            {
                var px = new Color[w * h];
                for (int i = 0; i < n; i++) for (int y = 0; y < list[i].h; y++) System.Array.Copy(list[i].px, y * list[i].w, px, y * w + x0[i], list[i].w);
                list.Clear(); list.Add(new Map { px = px, w = w, h = h });
            }
            foreach (var r in seats.Keys.ToArray())
            {
                var s = seats[r]; if (s.index < 0 || s.index >= n) continue;
                float kx = (float)sizes[s.index].w / w, ky = (float)sizes[s.index].h / h;
                seats[r] = new Seat { index = 0, st = new Vector4(s.st.x * kx, s.st.y * ky, s.st.z * kx + (float)x0[s.index] / w, s.st.w * ky) };
            }
            Debug.Log($"[EnvRooms] {n} light maps laid side by side: one of {w}x{h}");
        }

        /// <summary>sqrt(light / range), 8 bits a channel, read as plain numbers.</summary>
        static Texture2D Store(string path, Color[] px, int w, int h, float range, bool repeatU, int maxSize = 4096)
        {
            var t = new Texture2D(w, h, TextureFormat.RGB24, false, true);
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Clamp01(v / range)) * 255f), 0, 255);
                o[i] = new Color32(B(px[i].r), B(px[i].g), B(px[i].b), 255);
            }
            t.SetPixels32(o);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.npotScale = TextureImporterNPOTScale.None; ti.alphaSource = TextureImporterAlphaSource.None;
            ti.wrapModeU = repeatU ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; ti.wrapModeV = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = maxSize; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Range(IEnumerable<Color[]> maps)
        {
            // the brightest texel but one in five hundred: a tube's own glare does not set the scale
            var v = new List<float>();
            foreach (var m in maps) for (int i = 0; i < m.Length; i += 7) { float x = m[i].maxColorComponent; if (x > 1e-4f) v.Add(x); }
            if (v.Count == 0) return 1f;
            v.Sort();
            return Mathf.Max(0.05f, v[Mathf.Min(v.Count - 1, (int)(v.Count * 0.998f))] * 1.15f);
        }

        class Heap
        {
            public Material mat; public int map; public bool floor, glass, sky; public string thing;
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>();
            public readonly List<int> tri = new List<int>();
        }

        static EnvRoom Weld(Plan plan, List<MeshRenderer> rs, Dictionary<MeshRenderer, Seat> seats, List<Map> day, List<Map> lamp, string dir)
        {
            float rd = Range(day.Select(m => m.px)), rl = Range(lamp.Select(m => m.px));
            var td = day.Select((m, i) => Store($"{dir}/{plan.name}_day{i}.png", m.px, m.w, m.h, rd, false)).ToArray();
            var tl = lamp.Select((m, i) => Store($"{dir}/{plan.name}_lamp{i}.png", m.px, m.w, m.h, rl, false)).ToArray();
            var heaps = new Dictionary<(Material, int, bool, string), Heap>();
            var W2R = plan.root.transform.worldToLocalMatrix;
            foreach (var r in rs)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null) continue;
                var M = W2R * r.transform.localToWorldMatrix;
                bool flip = M.determinant < 0f;
                var N = M.inverse.transpose;
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.tangents; var uv = mesh.uv; var uv2 = mesh.uv2;
                if (uv2.Length != v.Length) uv2 = uv;
                if (t.Length != v.Length) t = null;
                var seat = seats[r];
                bool isFloor = IsFloor(r); string thing = ThingOf(r.transform);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var mat = r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)];
                    if (mat == null || IsOutside(mat)) continue;   // (the lot gave the bake its light; PSX/RoomSky draws it)
                    bool glass = IsGlass(mat), sky = IsSky(mat);
                    int map = glass || sky || seat.index < 0 || seat.index >= day.Count ? -1 : seat.index;
                    var key = (mat, map, isFloor, thing);
                    if (!heaps.TryGetValue(key, out var h)) heaps[key] = h = new Heap { mat = mat, map = map, floor = isFloor, glass = glass, sky = sky, thing = thing };
                    var at = new Dictionary<int, int>();
                    var idx = mesh.GetIndices(s);
                    int Take(int i)
                    {
                        if (at.TryGetValue(i, out int k)) return k;
                        k = h.v.Count; at[i] = k;
                        h.v.Add(M.MultiplyPoint3x4(v[i]));
                        h.n.Add(N.MultiplyVector(n[i]).normalized);
                        var tv = t != null ? t[i] : new Vector4(1, 0, 0, 1);
                        var td3 = M.MultiplyVector(tv).normalized;
                        h.t.Add(new Vector4(td3.x, td3.y, td3.z, flip ? -tv.w : tv.w));
                        h.uv.Add(uv.Length == v.Length ? uv[i] : Vector2.zero);
                        h.uv2.Add(new Vector2(uv2[i].x * seat.st.x + seat.st.z, uv2[i].y * seat.st.y + seat.st.w));
                        return k;
                    }
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        int a = Take(idx[i]), b = Take(idx[i + 1]), c = Take(idx[i + 2]);
                        if (flip) { h.tri.Add(a); h.tri.Add(c); h.tri.Add(b); } else { h.tri.Add(a); h.tri.Add(b); h.tri.Add(c); }
                    }
                }
            }

            var go = new GameObject(plan.name);
            var room = go.AddComponent<EnvRoom>();
            EditorUtility.CopySerialized(plan.room, room);
            var floors = new List<Renderer>();
            var mats = new Dictionary<(Material, int, bool), Material>();
            Mesh box = null;
            string meshPath = $"{dir}/{plan.name}_meshes.asset";
            var things = new Dictionary<string, Transform>();
            Transform Under(string thing)
            {
                if (thing == "") return go.transform;
                if (things.TryGetValue(thing, out var t)) return t;
                t = new GameObject("Thing_" + thing).transform; t.SetParent(go.transform, false);
                return things[thing] = t;
            }
            foreach (var kv in heaps.OrderBy(k => k.Key.Item1.name))
            {
                var h = kv.Value;
                var m = new Mesh { name = h.mat.name + (h.floor ? " floor" : "") + (h.map > 0 ? " " + h.map : ""), indexFormat = h.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(h.v); m.SetNormals(h.n); m.SetTangents(h.t); m.SetUVs(0, h.uv); m.SetUVs(1, h.uv2); m.SetTriangles(h.tri, 0);
                m.RecalculateBounds(); MeshUtility.Optimize(m); m.UploadMeshData(false);
                if (box == null) { box = m; AssetDatabase.CreateAsset(m, meshPath); } else AssetDatabase.AddObjectToAsset(m, meshPath);
                // (a thing shares its material with the rest of the room)
                if (!mats.TryGetValue((h.mat, h.map, h.floor), out var mat))
                {
                    mat = mats[(h.mat, h.map, h.floor)] = Final(h, td, tl, rd, rl);
                    AssetDatabase.CreateAsset(mat, AssetDatabase.GenerateUniqueAssetPath($"{dir}/{plan.name} {Clean(m.name)}.mat"));
                }
                var c = new GameObject(m.name);
                c.transform.SetParent(Under(h.thing), false);
                c.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = c.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (h.floor) floors.Add(mr);
                if (h.sky) room.sky = mr;
            }
            room.floors = floors.ToArray();
            foreach (var t in things) if (plan.loose.Contains(t.Key)) t.Value.gameObject.SetActive(false);
            Object.DestroyImmediate(plan.root);
            foreach (var l in plan.lamps) if (l != null) Object.DestroyImmediate(l.gameObject);
            return room;
        }

        static string Clean(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s; }

        static bool IsFloor(MeshRenderer r)
        {
            for (var t = r.transform; t != null; t = t.parent) if (t.name.StartsWith("Floor") || t.name.StartsWith("Ground") || t.name.Contains("Decal") || t.name.StartsWith("Line") || t.name.StartsWith("Cable")) return true;
            return false;
        }

        static Material Final(Heap h, Texture2D[] td, Texture2D[] tl, float rd, float rl)
        {
            Material m;
            if (h.sky) return new Material(h.mat) { name = h.mat.name };
            if (h.glass) return new Material(Shader.Find("PSX/RoomGlass")) { name = h.mat.name };
            m = h.mat.shader.name == "PSX/Room" ? new Material(h.mat) : new Material(EnvRoomSurvey.Room(h.mat));
            m.name = h.mat.name;
            if (h.map >= 0)
            {
                m.SetTexture("_LMDay", td[h.map]); m.SetTexture("_LMLamp", tl[h.map]);
                m.SetVector("_LMRange", new Vector4(rd, rl, 0, 0)); m.SetFloat("_LMOn", 1f);
            }
            return m;
        }

        // ------------------------------------------------------------------
        //  What the car's spot sees
        // ------------------------------------------------------------------

        static void Panoramas(Plan plan, EnvRoom room, string dir)
        {
            const int W = 2048, H = 1024, F = 1536;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Material sky = room.sky != null ? room.sky.sharedMaterial : null;
            if (sky != null) { sky.SetFloat("_SkyOn", 0f); sky.SetColor("_SkyTop", Color.white); sky.SetColor("_SkyHor", Color.white); sky.SetVector("_SkyMul", Vector4.one); sky.SetColor("_Trees", new Color(0.12f, 0.12f, 0.12f)); sky.SetFloat("_Lights", 0f); }
            var noon = sky != null ? room.StreetPic(1, (int)Season.Summer) : null;
            bool street = noon != null;
            if (street)
            {
                sky.SetTexture("_StreetTex", noon);
                sky.SetVector("_StreetAt", new Vector4(room.StreetMiddle, 360f / room.streetSpan.x, room.streetSpan.y / 180f, 180f / (room.streetSpan.z - room.streetSpan.y)));
            }
            Shader.SetGlobalFloat("_PSXEnvOn", 0f); Shader.SetGlobalFloat("_PSXEmitWrite", 0f); Shader.SetGlobalFloat("_PSXToneOn", 0f);
            room.Push(0f, Vector3.zero);
            room.Outside(0f);   // (the mirrored picture weighs its lamps by day too: the ones outside burn only at night)
            var plain = Plain(plan, room);
            Shader.SetGlobalFloat("_RoomPanoGain", 1f);
            EnvRoom.MirrorOn(null);
            Shader.SetGlobalVector("_RoomSunCol", Vector4.zero);
            Shader.SetGlobalFloat("_RoomRaw", 1f);
            var cgo = new GameObject("panocam"); var cam = cgo.AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 90f; cam.aspect = 1f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.allowHDR = true;
            cgo.transform.position = room.transform.position + room.eye;
            var px = new Color[3][];
            Vector3 floorLamp = FloorLight(cam);
            Shader.SetGlobalFloat("_RoomRaw", 1f);
            // the day; the light the lamps throw; the lamps' own faces
            for (int which = 0; which < 3; which++)
            {
                Shader.SetGlobalVector("_RoomDay", which == 0 ? new Vector4(1, 1, 1, 0) : Vector4.zero);
                Shader.SetGlobalVector("_RoomLamp", which == 0 ? Vector4.zero : which == 1 ? new Vector4(1, 1, 1, 0) : new Vector4(0, 0, 0, 1));
                if (sky != null) sky.SetVector("_SkyMul", which == 0 ? Vector4.one : Vector4.zero);
                if (sky != null) sky.SetColor("_Trees", which == 0 ? new Color(0.12f, 0.12f, 0.12f) : Color.black);
                if (street) sky.SetVector("_StreetMul", which == 0 ? new Vector4(0.8f, 0.8f, 0.8f, 1f) : new Vector4(0f, 0f, 0f, 1f));
                var face = new Color[6][]; var basis = new (Vector3 f, Vector3 r, Vector3 u)[6];
                var q = new[] { Quaternion.identity, Quaternion.Euler(0, 90, 0), Quaternion.Euler(0, 180, 0), Quaternion.Euler(0, 270, 0), Quaternion.Euler(-90, 0, 0), Quaternion.Euler(90, 0, 0) };
                var rt = new RenderTexture(F, F, 24, RenderTextureFormat.ARGBHalf); rt.Create();
                var tx = new Texture2D(F, F, TextureFormat.RGBAFloat, false, true);
                for (int i = 0; i < 6; i++)
                {
                    cgo.transform.rotation = q[i];
                    RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                    RenderTexture.active = rt; tx.ReadPixels(new Rect(0, 0, F, F), 0, 0); tx.Apply(); RenderTexture.active = null;
                    face[i] = tx.GetPixels();
                    basis[i] = (q[i] * Vector3.forward, q[i] * Vector3.right, q[i] * Vector3.up);
                }
                rt.Release();
                var o = new Color[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        // four looks a texel
                        Color c = Color.black;
                        for (int k = 0; k < 4; k++)
                        {
                            float lon = ((x + 0.25f + 0.5f * (k & 1)) / W - 0.5f) * 2f * Mathf.PI, lat = ((y + 0.25f + 0.5f * (k >> 1)) / H - 0.5f) * Mathf.PI;
                            var d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                            int b = 0; float best = -1f;
                            for (int i = 0; i < 6; i++) { float z = Vector3.Dot(d, basis[i].f); if (z > best) { best = z; b = i; } }
                            int fx = Mathf.Clamp((int)((0.5f + 0.5f * Vector3.Dot(d, basis[b].r) / best) * F), 0, F - 1), fy = Mathf.Clamp((int)((0.5f + 0.5f * Vector3.Dot(d, basis[b].u) / best) * F), 0, F - 1);
                            c += face[b][fy * F + fx];
                        }
                        o[y * W + x] = c * 0.25f;
                    }
                px[which] = o;
            }
            Object.DestroyImmediate(cgo);
            if (street) { sky.SetVector("_StreetMul", Vector4.zero); sky.SetTexture("_StreetTex", null); }
            foreach (var back in plain) back();
            Shader.SetGlobalFloat("_RoomRaw", 0f);

            room.dayAt = Spot(px[0], W, H);
            // The lamps' faces are drawn as bright as they should look, not as bright as the bake's lights are: for the car's light they
            // are raised until they and the room together give the floor under it what the bake gave it.
            float faces = Lum(Up(px[2], W, H)), gain = faces > 1e-5f ? Mathf.Max(0f, Lum(floorLamp) - Lum(Up(px[1], W, H))) / faces : 0f;
            var l = Spot(px[1].Select((c, i) => c + px[2][i] * gain).ToArray(), W, H);
            // the lamps' scale: this much light on the car's spot, whatever the bake's units gave
            float have = Lum(l.key) * Mathf.Max(0.3f, l.dir.y) + Lum(l.up), k0 = plan.lampAtCar / Mathf.Max(1e-4f, have);
            l.key *= k0; l.up *= k0; l.side *= k0;
            room.lampAt = l;
            foreach (var m in room.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).Distinct())
            {
                if (m.shader.name != "PSX/Room") continue;
                var rg = m.GetVector("_LMRange"); rg.y *= k0; m.SetVector("_LMRange", rg);
                EditorUtility.SetDirty(m);
            }
            // (taken a second time the lamps are already to scale, and k0 is 1)
            for (int i = 0; i < px[1].Length; i++)
            {
                // the light the walls throw scales with the lamps; a lamp's own face is as bright as its material says
                px[1][i] = px[1][i] * k0 + px[2][i];
            }
            float a = Mathf.Min(Range(new[] { px[0] }), 4f), bR = Mathf.Min(Mathf.Max(Range(new[] { px[1] }), 1f), 4f);
            room.panoDay = Store($"{dir}/{plan.name}_panoday.png", px[0], W, H, a, true);
            room.panoLamp = Store($"{dir}/{plan.name}_panolamp.png", px[1], W, H, bR, true);
            room.panoRange = new Vector2(a, bR);
            Debug.Log($"[EnvRooms] {plan.name} car's spot by day: key {room.dayAt.key} from {room.dayAt.dir} side {room.dayAt.side} up {room.dayAt.up}; lamps x{k0:F3}: key {l.key} from {l.dir} side {l.side} up {l.up}, floor under it {floorLamp}, faces x{gain:F1}; ranges {a:F2} {bR:F2}");
        }

        /// <summary>The plan's ribbed surfaces in one colour, the middle one of their picture, for the mirrored picture; gives what puts them back.</summary>
        static List<System.Action> Plain(Plan plan, EnvRoom room)
        {
            var back = new List<System.Action>();
            if (string.IsNullOrEmpty(plan.plainInMirror)) return back;
            foreach (var m in room.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.shader.name == "PSX/Room").Distinct())
            {
                string n = m.name.StartsWith(plan.name + " ") ? m.name.Substring(plan.name.Length + 1) : m.name;
                if (!n.StartsWith(plan.plainInMirror) || m.GetTexture("_MainTex") == null) continue;
                var tex = m.GetTexture("_MainTex"); var col = m.GetColor("_Color"); float bump = m.GetFloat("_BumpScale");
                var rt = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Graphics.Blit(tex, rt);
                var t = new Texture2D(256, 256, TextureFormat.RGBAFloat, false, true);
                RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); t.Apply(); RenderTexture.active = null;
                var sum = Vector3.zero; var px = t.GetPixels(); foreach (var c in px) sum += new Vector3(c.r, c.g, c.b);
                sum /= px.Length; Object.DestroyImmediate(t); RenderTexture.ReleaseTemporary(rt);
                var l = col.linear;
                m.SetTexture("_MainTex", null); m.SetFloat("_BumpScale", 0f); m.SetColor("_Color", new Color(l.r * sum.x, l.g * sum.y, l.b * sum.z, 1f).gamma);
                back.Add(() => { m.SetTexture("_MainTex", tex); m.SetFloat("_BumpScale", bump); m.SetColor("_Color", col); });
                Debug.Log($"[EnvRooms] {n} plain in the mirror picture: {sum}");
            }
            return back;
        }

        /// <summary>What the lamps' light map gives the floor round the car's spot.</summary>
        static Vector3 FloorLight(Camera cam)
        {
            const int N = 128;
            Shader.SetGlobalFloat("_RoomRaw", 2f);
            Shader.SetGlobalVector("_RoomDay", Vector4.zero); Shader.SetGlobalVector("_RoomLamp", new Vector4(1, 1, 1, 0));
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGBHalf); rt.Create();
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            var tx = new Texture2D(N, N, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = rt; tx.ReadPixels(new Rect(0, 0, N, N), 0, 0); tx.Apply(); RenderTexture.active = null;
            var s = Vector3.zero; var p = tx.GetPixels();
            foreach (var c in p) s += new Vector3(c.r, c.g, c.b);
            rt.Release(); Object.DestroyImmediate(tx);
            return s / p.Length;
        }

        static Vector3 Up(Color[] px, int W, int H)
        {
            var s = Vector3.zero;
            for (int y = H / 2; y < H; y += 2)
            {
                float lat = ((y + 0.5f) / H - 0.5f) * Mathf.PI, w = Mathf.Cos(lat) * Mathf.Sin(lat) / Mathf.PI * (Mathf.PI / H * 2f) * (2f * Mathf.PI / W * 2f);
                for (int x = 0; x < W; x += 2) { var c = px[y * W + x]; s += new Vector3(c.r, c.g, c.b) * w; }
            }
            return s;
        }

        static float Lum(Vector3 c) => 0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z;

        static EnvRoom.SpotLight Spot(Color[] px, int W, int H)
        {
            var axes = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.up, Vector3.down };
            var D = Vector3.zero;
            Vector3 E(Vector3 n)
            {
                var s = Vector3.zero;
                for (int y = 2; y < H; y += 4)
                {
                    float lat = ((y + 0.5f) / H - 0.5f) * Mathf.PI, cy = Mathf.Cos(lat), w = cy * (Mathf.PI / H * 4f) * (2f * Mathf.PI / W * 4f);
                    for (int x = 2; x < W; x += 4)
                    {
                        float lon = ((x + 0.5f) / W - 0.5f) * 2f * Mathf.PI;
                        float d = n.x * cy * Mathf.Cos(lon) + n.y * Mathf.Sin(lat) + n.z * cy * Mathf.Sin(lon);
                        if (d <= 0f) continue;
                        var c = px[y * W + x];
                        s += new Vector3(c.r, c.g, c.b) * (d * w / Mathf.PI);
                    }
                }
                return s;
            }
            var e = axes.Select(E).ToArray();
            for (int i = 0; i < 6; i++) D += axes[i] * Lum(e[i]);
            D = D.sqrMagnitude > 1e-9f ? D.normalized : Vector3.up;
            Vector3 hi = E(D), lo = E(-D), key = Vector3.Max(hi - lo, Vector3.zero) * 0.8f;
            Vector3 side = Vector3.zero;
            for (int i = 0; i < 4; i++) side += Vector3.Max(e[i] - key * Mathf.Max(0f, Vector3.Dot(axes[i], D)), Vector3.zero) * 0.25f;
            return new EnvRoom.SpotLight { dir = D, key = key, side = side, up = Vector3.Max(e[4] - key * Mathf.Max(0f, D.y), side) };
        }

        static void Report(string name, string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            long tris = 0, verts = 0; int draws = 0; var tex = new HashSet<Texture>();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.GetComponent<MeshFilter>().sharedMesh;
                tris += m.GetIndexCount(0) / 3; verts += m.vertexCount; draws++;
                foreach (var id in r.sharedMaterial.GetTexturePropertyNameIDs()) { var t = r.sharedMaterial.GetTexture(id); if (t != null) tex.Add(t); }
            }
            long bytes = 0;
            foreach (var t in tex) if (t is Texture2D t2) { int bpp = t2.format == TextureFormat.DXT1 || t2.format == TextureFormat.BC4 ? 4 : t2.format == TextureFormat.RGBA32 ? 32 : t2.format == TextureFormat.RGB24 ? 24 : 8; bytes += (long)t2.width * t2.height * bpp / 8 * (t2.mipmapCount > 1 ? 4 : 3) / 3; }
            Debug.Log($"[EnvRooms] WEIGHT {name}: {tris} triangles, {verts} vertices, {draws} draws, {tex.Count} maps {bytes / 1048576f:F1} MB on the card");
        }
    }
}

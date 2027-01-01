using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace PSXRacing
{
    /// <summary>
    /// THE OWNER'S COCKPIT v08 AS DATA (2026-10-16): the parts, the layout
    /// and the materials, loaded once from Resources/Cockpit and shared by
    /// every car's <see cref="CockpitInterior"/>.
    ///
    /// tools/cockpit/cockpit_v08.py converts his LHD .blend into
    /// v08_geo.bytes (every part quantized: positions and UVs to 16 bits over
    /// the part's box, normals to 8, the vertex colour that carries a flat
    /// material's colour and roughness) and v08_layout.json; the RHD model is
    /// the same parts under a -1 x scale (the two files are exact mirrors).
    /// cockpit_v08_tex.py packs his twelve 1024 textures into four 512
    /// surface tiles and the atlas. 1.25 MB of geometry + ~2.1 MB of GPU
    /// textures - and MAIN's WebGL.data is near GitHub's 100 MB wall, so
    /// none of it is in Resources: the geometry and the textures ship in
    /// StreamingAssets/cockpit.bundle (built by CockpitBundle.cs with the
    /// player, LZ4), fetched the first time the cockpit view is entered
    /// (<see cref="Request"/>) and kept. Until it is <see cref="Ready"/> the
    /// view is what it always was without a cabin: a camera in the seat with
    /// the 2D binnacle. Only the 4 KB layout is in Resources (the fit and the
    /// near plane need it before the bundle arrives). In the editor the
    /// assets load straight from CockpitSrc unless PSX_COCKPIT_BUNDLE=1.
    /// </summary>
    public static partial class CockpitModel
    {
        public const string Dir = "Cockpit/";
        public const string LayoutPath = Dir + "v08_layout";
        /// <summary>A Resources TextAsset holding the bundle's content hash
        /// (the URL's ?v=), written by CockpitBundle.Build.</summary>
        public const string VersionPath = Dir + "v08_bundle";
        public const string BundleFile = "cockpit.bundle";
        /// <summary>Where the bundle's assets live in the project (outside
        /// Resources, so the main data never carries them).</summary>
        public const string EditorSrc = "Assets/PSXRacing/CockpitSrc/";
        public const string GeoName = "v08_geo", AtlasName = "v08_atlas", SkinName = "hands_skin";
        /// <summary>Every asset the bundle carries (file names in CockpitSrc).</summary>
        public static readonly string[] BundleAssets =
            { "v08_geo.bytes", "v08_vinyl.png", "v08_abs.png", "v08_headliner.png", "v08_leather.png", "v08_atlas.png", "hands_skin.png",
              "arms_geo.bytes" };
        public static readonly string[] Surfaces = { "vinyl", "abs", "headliner", "leather" };

        // ------------------------------------------------------------------
        //  The layout (model frame: the owner's root, Unity axes, LHD)
        // ------------------------------------------------------------------

        [System.Serializable] public class WheelDef { public Vector3 pivot; public Quaternion rot; public float tiltDeg, rimRadius, rimZ, tube; }
        [System.Serializable] public class StackDef { public Vector3 centre, normal; public float squabZ; }
        [System.Serializable] public class RoomDef { public float floorY, firewallZ, doorX, consoleX; }
        [System.Serializable]
        public class GaugeDef
        {
            public string key, part;
            public Vector3 centre, normal;
            public float radius;
            /// <summary>+1 when the canvas's U runs to the driver's right (+x).</summary>
            public int uRight, vUp;
        }
        [System.Serializable]
        public class PaneDef
        {
            public string key, part;
            /// <summary>World up, rearward and +x as UV-space directions.</summary>
            public Vector2 up, rear, right;
            public float metresU, metresV;
            public Vector3 centre;
        }
        [System.Serializable] public class MirrorDef { public string part; public Vector3 centre; public int uRight, vUp; public float width, height; }
        [System.Serializable] public class SurfaceDef { public Color vinyl, abs, headliner, leather; }
        /// <summary>
        /// (rainglass 11-22) One modelled wiper of the v10 cockpit (Cockpit_Wipers_Codex_Brief_2026-11-22.md):
        /// the converter's reading of the Wiper_&lt;Side&gt;_Arm / _Blade nodes and the integration
        /// file's wipers block. Model frame (LHD, authored metres, Unity axes). The arm's part is
        /// written in its own pivot frame (origin on the spindle, <see cref="armRot"/> its rest
        /// rotation); the game turns it by <see cref="armSign"/> x s x <see cref="strokeDeg"/> about
        /// <see cref="armAxis"/> (a unit vector in that frame). The blade, when it has a part, rides
        /// the arm: rest pivot and rotation in the model frame, turned about its own local
        /// <see cref="bladeAxis"/> by the table (arm angle -&gt; hinge angle, degrees, linear).
        /// </summary>
        [System.Serializable]
        public class WiperDef
        {
            public string key, armPart, bladePart;
            public Vector3 armPivot, armAxis;
            public Quaternion armRot;
            public float strokeDeg, armSign = 1f;
            /// <summary>This arm's lag behind the stroke, as a share of the stroke's time (0 = in phase).</summary>
            public float phaseLag;
            public Vector3 bladePivot, bladeAxis;
            public Quaternion bladeRot;
            public float[] hingeArmDeg, hingeDeg;
            /// <summary>(cars-1127, cockpit v25) the blade in halves, each on its own hinge on the
            /// arm with its own table; empty for the one-blade form above.</summary>
            public BladeDef[] blades;
        }

        /// <summary>One blade half of a modelled wiper (v25): rest pivot and rotation in the model
        /// frame, turned about its own local <see cref="axis"/> by its table (arm angle -&gt; hinge angle).</summary>
        [System.Serializable]
        public class BladeDef
        {
            public string part;
            public Vector3 pivot, axis;
            public Quaternion rot;
            public float[] hingeArmDeg, hingeDeg;
        }

        [System.Serializable]
        public class Layout
        {
            public Vector3 eye, seatSurface, cargoSpawn, footwell, sodaSpawn;
            /// <summary>The owner's driver camera: pitch down (deg), vertical
            /// field (deg), near clip (authored m).</summary>
            public float camPitch, camVFov, camNear;
            public float dashFrontZ;
            /// <summary>The dash's top where the windscreen meets it, centre
            /// band, authored metres: the line from the eye over it is the one
            /// the game stands on the shell's cowl (CockpitInterior.SightDrop).</summary>
            public Vector3 screenBase;
            public GaugeDef[] gauges;
            public PaneDef[] glass;
            public MirrorDef mirror;
            public WheelDef wheel;
            public StackDef stack;
            public RoomDef room;
            /// <summary>Nearest visible surface from the eye, authored metres
            /// of camera depth, ahead and at full look either way.</summary>
            public float nearForward, nearLook;
            /// <summary>The same at full look toward the passenger seat
            /// (dipped) and toward the driver's door.</summary>
            public float nearPassenger, nearDoor;
            public SurfaceDef surfaces;
            /// <summary>(v10) The modelled wipers, driver first; empty or null before v10.</summary>
            public WiperDef[] wipers;

            /// <summary>The cargo's frame for an RHD cabin: the passenger seat
            /// mirrored to +x's other side (the cargo itself is never drawn
            /// mirrored - its motion is the car's).</summary>
            public Layout MirroredCargo()
            {
                var m = (Layout)MemberwiseClone();
                m.stack = new StackDef
                {
                    centre = new Vector3(-stack.centre.x, stack.centre.y, stack.centre.z),
                    normal = new Vector3(-stack.normal.x, stack.normal.y, stack.normal.z),
                    squabZ = stack.squabZ,
                };
                m.room = new RoomDef { floorY = room.floorY, firewallZ = room.firewallZ, doorX = -room.doorX, consoleX = -room.consoleX };
                return m;
            }
        }

        static Layout layout;
        static bool layoutTried;

        /// <summary>The converter's layout, or null if it is missing.</summary>
        public static Layout L
        {
            get
            {
                if (layout == null && !layoutTried)
                {
                    layoutTried = true;
                    var ta = Resources.Load<TextAsset>(LayoutPath);
                    if (ta != null) layout = JsonUtility.FromJson<Layout>(ta.text);
                    if (layout == null || layout.wheel == null || layout.stack == null || layout.room == null
                        || layout.gauges == null || layout.gauges.Length != 4 || layout.glass == null || layout.surfaces == null)
                    {
                        Debug.LogWarning("[Cockpit] Resources/" + LayoutPath + " missing or incomplete");
                        layout = null;
                    }
                }
                return layout;
            }
        }

        // ------------------------------------------------------------------
        //  The parts
        // ------------------------------------------------------------------

        /// <summary>The meshes keep a readable copy in the editor only, where the shot tools measure them; the player drops
        /// it after the upload. PSX_MESH_BLIND=1 drops it in the editor too: a test then sees what the player sees.</summary>
        public static readonly bool KeepCopy = Application.isEditor && System.Environment.GetEnvironmentVariable("PSX_MESH_BLIND") != "1";

        public class Part
        {
            public string name;
            public Mesh mesh;
            /// <summary>The game material of each submesh.</summary>
            public string[] mats;
            /// <summary>A glass part's least-squares plane (model space,
            /// authored metres): its centroid and unit normal, sign
            /// arbitrary. Measured while the vertices are in hand - the
            /// player's meshes are not readable after the upload.</summary>
            public Vector3 planePoint, planeNormal;
            /// <summary>A glass part's vertices (model space), for framing.</summary>
            public Vector3[] points;
            /// <summary>A glass part's triangles over <see cref="points"/> (DamageLook lays a crack on the pane).</summary>
            public int[] tris;
            /// <summary>(cockpit-1219) The cabin for an RHD car: its modelled white labels turned back (LabelsTurned); null for other parts.</summary>
            public Mesh rhdMesh;
        }

        /// <summary>The plane that best fits `pos` (Ernerfeldt's
        /// determinant pick over the covariance; fine for a broad pane).</summary>
        public static void FitPlane(Vector3[] pos, out Vector3 centroid, out Vector3 normal)
        {
            centroid = Vector3.zero;
            normal = Vector3.up;
            if (pos == null || pos.Length < 3) return;
            foreach (var p in pos) centroid += p;
            centroid /= pos.Length;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pos)
            {
                Vector3 r = p - centroid;
                xx += r.x * r.x; xy += r.x * r.y; xz += r.x * r.z;
                yy += r.y * r.y; yz += r.y * r.z; zz += r.z * r.z;
            }
            double dx = yy * zz - yz * yz, dy = xx * zz - xz * xz, dz = xx * yy - xy * xy;
            double m = System.Math.Max(dx, System.Math.Max(dy, dz));
            if (m <= 0) return;
            Vector3 n = m == dx ? new Vector3((float)dx, (float)(xz * yz - xy * zz), (float)(xy * yz - xz * yy))
                      : m == dy ? new Vector3((float)(xz * yz - xy * zz), (float)dy, (float)(xy * xz - yz * xx))
                      : new Vector3((float)(xy * yz - xz * yy), (float)(xy * xz - yz * xx), (float)dz);
            if (n.sqrMagnitude > 0f) normal = n.normalized;
        }

        // ------------------------------------------------------------------
        //  The on-demand bundle
        // ------------------------------------------------------------------

        enum Fetch { None, Loading, Ready, Failed }
        static Fetch fetch;
        static AssetBundle bundle;
        static bool failLogged;

        /// <summary>The model's assets are here (parts and materials can build).</summary>
        public static bool Ready => fetch == Fetch.Ready;
        public static string State => fetch.ToString();

#if UNITY_EDITOR
        static bool UseBundle => Application.isPlaying && System.Environment.GetEnvironmentVariable("PSX_COCKPIT_BUNDLE") == "1";
#else
        static bool UseBundle => true;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // Play mode without a domain reload: an editor fetch state must not
            // outlive its bundle.
            if (bundle == null && fetch != Fetch.Ready) fetch = Fetch.None;
        }

        public static string BundleUrl
        {
            get
            {
                string url = Application.streamingAssetsPath + "/" + BundleFile;
                if (url.Contains("://"))
                {
                    var v = Resources.Load<TextAsset>(VersionPath);
                    if (url.StartsWith("http") && v != null && v.text.Trim().Length > 0) url += "?v=" + v.text.Trim();
                    return url;
                }
                return "file:///" + url.TrimStart('/');
            }
        }

        /// <summary>Start loading the model: the bundle download in a player
        /// (once; the browser caches it under its version), the project files
        /// in the editor (at once). Safe to call every frame.</summary>
        public static void Request()
        {
            if (fetch != Fetch.None) return;
            if (!UseBundle)
            {
#if UNITY_EDITOR
                bool have = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(EditorSrc + GeoName + ".bytes") != null;
                if (have) fetch = Fetch.Ready; else Failed(EditorSrc, "v08_geo.bytes missing");
#endif
                return;
            }
            fetch = Fetch.Loading;
            string url = BundleUrl;
            float t0 = Time.realtimeSinceStartup;
            try
            {
                var req = UnityWebRequestAssetBundle.GetAssetBundle(url);
                req.SendWebRequest().completed += _ => OnBundle(req, url, t0);
                Debug.Log("[Cockpit] fetching the v08 cockpit: " + url);
            }
            catch (System.Exception e) { Failed(url, e.Message); }
        }

        static void OnBundle(UnityWebRequest req, string url, float t0)
        {
            AssetBundle b = null;
            string err = null;
            ulong bytes = req.downloadedBytes;
            try
            {
                if (req.result == UnityWebRequest.Result.Success) b = DownloadHandlerAssetBundle.GetContent(req);
                else err = req.error;
            }
            catch (System.Exception e) { err = e.Message; }
            finally { req.Dispose(); }
            if (b == null) { Failed(url, err ?? "not an AssetBundle"); return; }
            bundle = b;
            fetch = Fetch.Ready;
            Debug.Log($"[Cockpit] v08 cockpit ready: {bytes / 1048576f:F2} MB in {Time.realtimeSinceStartup - t0:F1} s");
        }

        static void Failed(string where, string why)
        {
            fetch = Fetch.Failed;
            if (failLogged) return;
            failLogged = true;
            Debug.LogWarning("[Cockpit] the v08 cockpit is unavailable (" + where + ": " + why + ") - the seat camera without a cabin");
        }

        /// <summary>One of the bundle's assets by name (no extension).</summary>
        static T Asset<T>(string name) where T : Object
        {
            if (bundle != null) return bundle.LoadAsset<T>(name);
#if UNITY_EDITOR
            string ext = typeof(T) == typeof(TextAsset) ? ".bytes" : ".png";
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(EditorSrc + name + ext);
#else
            return null;
#endif
        }

        static readonly Dictionary<string, AssetBundleRequest> later = new Dictionary<string, AssetBundleRequest>();
        /// <summary>The model did not come, or a piece asked for with <see cref="Later{T}"/> is not in it.</summary>
        internal static bool Missing { get; private set; }

        /// <summary>One of the bundle's assets, read beside the frame: null till it is there, ask again the next frame.</summary>
        internal static T Later<T>(string name) where T : Object
        {
            Request();
            if (!Ready) { Missing = fetch == Fetch.Failed; return null; }
            T found = null;
            if (bundle == null) found = Asset<T>(name);
            else
            {
                if (!later.TryGetValue(name, out var ask)) later[name] = ask = bundle.LoadAssetAsync<T>(name);
                if (!ask.isDone) return null;
                later.Remove(name); found = ask.asset as T;
            }
            Missing = found == null;
            return found;
        }

        /// <summary>The driver's arms (CockpitArms reads it), or null while
        /// the model is not <see cref="Ready"/>.</summary>
        public static TextAsset ArmsAsset()
        {
            Request();
            return Ready ? Asset<TextAsset>(CockpitArms.GeoName) : null;
        }

        static Dictionary<string, Part> parts;

        /// <summary>Every part by name, or null while the model is not
        /// <see cref="Ready"/> (this starts the load) or if it is broken.</summary>
        public static Dictionary<string, Part> Parts
        {
            get
            {
                if (parts != null) return parts.Count > 0 ? parts : null;
                Request();
                if (!Ready) return null;
                parts = new Dictionary<string, Part>();
                var ta = Asset<TextAsset>(GeoName);
                if (ta == null) { Debug.LogWarning("[Cockpit] " + GeoName + " missing from the cockpit bundle"); return null; }
                try { Read(ta.bytes, parts); }
                catch (System.Exception e) { Debug.LogWarning("[Cockpit] " + GeoName + " unreadable: " + e.Message); parts.Clear(); }
                return parts.Count > 0 ? parts : null;
            }
        }

        /// <summary>The geometry file's bytes (a copy), or null while the
        /// model is not <see cref="Ready"/> - for the reduced copies the
        /// broken-glass cabin draws at a distance (DamageCabin, CockpitLod).</summary>
        public static byte[] GeoBytes()
        {
            if (!Ready) return null;
            var ta = Asset<TextAsset>(GeoName);
            return ta != null ? ta.bytes : null;
        }

        /// <summary>One part's raw arrays, as the file holds them.</summary>
        public sealed class RawPart
        {
            public string name;
            public Vector3[] pos, nrm;
            public Vector2[] uv;
            public Color32[] col;
            public string[] mats;
            public int[][] subs;
        }

        /// <summary>The named parts of the geometry file as plain arrays (no
        /// Unity objects: safe off the main thread).</summary>
        public static Dictionary<string, RawPart> ReadRaw(byte[] bytes, ICollection<string> names)
        {
            var into = new Dictionary<string, RawPart>();
            using (var r = new BinaryReader(new MemoryStream(bytes), System.Text.Encoding.ASCII))
            {
                if (new string(r.ReadChars(4)) != "PSXC" || r.ReadInt32() != 1) throw new IOException("not a v1 PSXC file");
                int n = r.ReadInt32();
                for (int p = 0; p < n; p++)
                {
                    string name = Str(r);
                    int nv = r.ReadInt32(), ns = r.ReadInt32();
                    Vector3 pmin = V3(r), pspan = V3(r);
                    Vector2 umin = new Vector2(r.ReadSingle(), r.ReadSingle()), uspan = new Vector2(r.ReadSingle(), r.ReadSingle());
                    bool want = names.Contains(name);
                    var rp = want ? new RawPart { name = name, pos = new Vector3[nv], nrm = new Vector3[nv], uv = new Vector2[nv],
                                                  col = new Color32[nv], mats = new string[ns], subs = new int[ns][] } : null;
                    const float Q = 1f / 65535f;
                    if (want)
                    {
                        for (int i = 0; i < nv; i++)
                            rp.pos[i] = new Vector3(pmin.x + r.ReadUInt16() * Q * pspan.x, pmin.y + r.ReadUInt16() * Q * pspan.y, pmin.z + r.ReadUInt16() * Q * pspan.z);
                        for (int i = 0; i < nv; i++)
                            rp.nrm[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
                        for (int i = 0; i < nv; i++)
                            rp.uv[i] = new Vector2(umin.x + r.ReadUInt16() * Q * uspan.x, umin.y + r.ReadUInt16() * Q * uspan.y);
                        for (int i = 0; i < nv; i++)
                            rp.col[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                    }
                    else r.BaseStream.Seek(nv * (6 + 3 + 4 + 4), SeekOrigin.Current);
                    for (int s = 0; s < ns; s++)
                    {
                        string mat = Str(r);
                        int ni = r.ReadInt32();
                        if (!want) { r.BaseStream.Seek(ni * (nv > 65535 ? 4 : 2), SeekOrigin.Current); continue; }
                        var idx = new int[ni];
                        if (nv > 65535) for (int i = 0; i < ni; i++) idx[i] = (int)r.ReadUInt32();
                        else for (int i = 0; i < ni; i++) idx[i] = r.ReadUInt16();
                        rp.mats[s] = mat;
                        rp.subs[s] = idx;
                    }
                    if (want) into[name] = rp;
                }
            }
            return into;
        }

        static string Str(BinaryReader r) => new string(r.ReadChars(r.ReadByte()));
        static Vector3 V3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        /// <summary>The format is cockpit_v08.py's (its header says it).</summary>
        static void Read(byte[] bytes, Dictionary<string, Part> into)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes), System.Text.Encoding.ASCII))
            {
                if (new string(r.ReadChars(4)) != "PSXC" || r.ReadInt32() != 1) throw new IOException("not a v1 PSXC file");
                int n = r.ReadInt32();
                for (int p = 0; p < n; p++)
                {
                    string name = Str(r);
                    int nv = r.ReadInt32(), ns = r.ReadInt32();
                    Vector3 pmin = V3(r), pspan = V3(r);
                    Vector2 umin = new Vector2(r.ReadSingle(), r.ReadSingle()), uspan = new Vector2(r.ReadSingle(), r.ReadSingle());
                    var pos = new Vector3[nv];
                    var nrm = new Vector3[nv];
                    var uv = new Vector2[nv];
                    var col = new Color32[nv];
                    const float Q = 1f / 65535f;
                    for (int i = 0; i < nv; i++)
                        pos[i] = new Vector3(pmin.x + r.ReadUInt16() * Q * pspan.x, pmin.y + r.ReadUInt16() * Q * pspan.y, pmin.z + r.ReadUInt16() * Q * pspan.z);
                    for (int i = 0; i < nv; i++)
                        nrm[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
                    for (int i = 0; i < nv; i++)
                        uv[i] = new Vector2(umin.x + r.ReadUInt16() * Q * uspan.x, umin.y + r.ReadUInt16() * Q * uspan.y);
                    for (int i = 0; i < nv; i++)
                        col[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                    var mesh = new Mesh { name = "Cockpit_" + name, hideFlags = HideFlags.DontSave };
                    if (nv > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = pos;
                    mesh.normals = nrm;
                    mesh.uv = uv;
                    mesh.colors32 = col;
                    mesh.subMeshCount = ns;
                    var mats = new string[ns];
                    var subs = new int[ns][];
                    for (int s = 0; s < ns; s++)
                    {
                        mats[s] = Str(r);
                        int ni = r.ReadInt32();
                        var idx = new int[ni];
                        if (nv > 65535) for (int i = 0; i < ni; i++) idx[i] = (int)r.ReadUInt32();
                        else for (int i = 0; i < ni; i++) idx[i] = r.ReadUInt16();
                        subs[s] = idx;
                        mesh.SetTriangles(idx, s, false);
                    }
                    if (name == "cabin") CutPedals(mesh, pos, nrm, uv, mats, subs);   // (People/CockpitBody.cs draws them, moving)
                    mesh.RecalculateBounds();
                    // UV channel 0 is the UV each material's normal map uses.
                    mesh.RecalculateTangents();
                    mesh.UploadMeshData(!KeepCopy);
                    var part = new Part { name = name, mesh = mesh, mats = mats };
                    if (name == "cabin") part.rhdMesh = LabelsTurned(mesh.name + "_RHD", pos, nrm, uv, col, mats, subs);
                    if (name.StartsWith("glass_")) { FitPlane(pos, out part.planePoint, out part.planeNormal); part.points = pos; part.tris = ns == 1 ? subs[0] : System.Linq.Enumerable.ToArray(System.Linq.Enumerable.SelectMany(subs, x => x)); }
                    into[name] = part;
                }
            }
        }

        /// <summary>The cabin mesh for this drive side: the RHD one has its modelled labels turned back
        /// (LAB cabprint NEW), else the shared LHD mesh. Null while the model is not <see cref="Ready"/>.</summary>
        public static Mesh CabinMesh(bool rhd)
        {
            var p = Parts;
            if (p == null || !p.TryGetValue("cabin", out var cab)) return null;
            return rhd && PrintsReadRight && cab.rhdMesh != null ? cab.rhdMesh : cab.mesh;
        }

        /// <summary>Labels counted by the last <see cref="LabelsTurned"/> (the shot tool logs it).</summary>
        public static int LabelsTurnedCount;

        /// <summary>
        /// (cockpit-1219) The cabin's MODELLED white labels - "A/C", the radio's preset digits 1-6, the
        /// fan and recirculation marks, the door switch marks - are solid geometry (flat material, vertex
        /// colour white), so under the RHD -1 x scale they read backwards and no texture can turn them.
        /// This copy reflects each label about its own centre across x (normals too, triangle order
        /// reversed to keep the faces outward): drawn mirrored, it reads as on the LHD car and stays on
        /// its button. A label = the white triangles joined by shared vertices, then every such piece
        /// within 4 mm of another (the "A", "/" and "C" of one label). A piece sharing a vertex with
        /// other trim is left alone. Null when the cabin has no such labels.
        /// </summary>
        static Mesh LabelsTurned(string meshName, Vector3[] pos, Vector3[] nrm, Vector2[] uv, Color32[] col, string[] mats, int[][] subs)
        {
            LabelsTurnedCount = 0;
            int solid = System.Array.IndexOf(mats, "solid");
            if (solid < 0) return null;
            int nv = pos.Length;
            bool White(int v) => col[v].r > 150 && col[v].g > 150 && col[v].b > 150;
            var tri = subs[solid];
            var isLabelTri = new bool[tri.Length / 3];
            var usedElsewhere = new bool[nv];
            for (int s = 0; s < subs.Length; s++)
                for (int t = 0; t < subs[s].Length; t += 3)
                {
                    bool white = s == solid && White(subs[s][t]) && White(subs[s][t + 1]) && White(subs[s][t + 2]);
                    if (white) isLabelTri[t / 3] = true;
                    else for (int k = 0; k < 3; k++) usedElsewhere[subs[s][t + k]] = true;
                }
            // pieces: union-find over the label triangles' vertices
            var parent = new int[nv];
            for (int i = 0; i < nv; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int t = 0; t < isLabelTri.Length; t++)
                if (isLabelTri[t]) { int a = Find(tri[t * 3]); parent[Find(tri[t * 3 + 1])] = a; parent[Find(tri[t * 3 + 2])] = a; }
            var pieces = new Dictionary<int, Bounds>();
            var blocked = new HashSet<int>();
            for (int t = 0; t < isLabelTri.Length; t++)
            {
                if (!isLabelTri[t]) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = tri[t * 3 + k], root = Find(v);
                    if (usedElsewhere[v]) blocked.Add(root);
                    if (pieces.TryGetValue(root, out var b)) { b.Encapsulate(pos[v]); pieces[root] = b; }
                    else pieces[root] = new Bounds(pos[v], Vector3.zero);
                }
            }
            foreach (var root in blocked) pieces.Remove(root);
            if (pieces.Count == 0) return null;
            // labels: pieces within 4 mm of each other
            var keys = new List<int>(pieces.Keys);
            var group = new int[keys.Count];
            for (int i = 0; i < group.Length; i++) group[i] = i;
            int G(int x) { while (group[x] != x) x = group[x]; return x; }
            for (int i = 0; i < keys.Count; i++)
                for (int j = i + 1; j < keys.Count; j++)
                {
                    Bounds a = pieces[keys[i]], b = pieces[keys[j]];
                    Vector3 gap = Vector3.Max(Vector3.zero, Vector3.Max(a.min - b.max, b.min - a.max));
                    if (gap.magnitude < 0.004f) group[G(j)] = G(i);
                }
            var labelBox = new Dictionary<int, Bounds>();
            var labelOf = new Dictionary<int, int>();   // piece root -> label
            for (int i = 0; i < keys.Count; i++)
            {
                int g = G(i);
                labelOf[keys[i]] = g;
                if (labelBox.TryGetValue(g, out var b)) { b.Encapsulate(pieces[keys[i]]); labelBox[g] = b; }
                else labelBox[g] = pieces[keys[i]];
            }
            LabelsTurnedCount = labelBox.Count;
            // Each label lies on its own (often tilted) face: it is reflected across the plane through its
            // centre whose normal is the face's horizontal (model x laid into the face), so every letter
            // stays on the face - a plain x reflection sank the "A" of "A/C" into its sloping button.
            var faceN = new Dictionary<int, Vector3>();
            for (int t = 0; t < isLabelTri.Length; t++)
                if (isLabelTri[t] && labelOf.TryGetValue(Find(tri[t * 3]), out int lb))
                {
                    faceN.TryGetValue(lb, out var acc);
                    faceN[lb] = acc + nrm[tri[t * 3]] + nrm[tri[t * 3 + 1]] + nrm[tri[t * 3 + 2]];
                }
            var p2 = (Vector3[])pos.Clone();
            var n2 = (Vector3[])nrm.Clone();
            var done = new bool[nv];
            var tri2 = (int[])tri.Clone();
            for (int t = 0; t < isLabelTri.Length; t++)
            {
                if (!isLabelTri[t] || !labelOf.TryGetValue(Find(tri[t * 3]), out int label)) continue;
                Vector3 c = labelBox[label].center, fn = faceN[label].normalized;
                Vector3 h = Vector3.right - Vector3.Dot(Vector3.right, fn) * fn;
                h = h.sqrMagnitude > 1e-6f ? h.normalized : Vector3.right;
                for (int k = 0; k < 3; k++)
                {
                    int v = tri[t * 3 + k];
                    if (done[v]) continue;
                    done[v] = true;
                    p2[v] = pos[v] - 2f * Vector3.Dot(pos[v] - c, h) * h;
                    n2[v] = nrm[v] - 2f * Vector3.Dot(nrm[v], h) * h;
                }
                tri2[t * 3 + 1] = tri[t * 3 + 2];
                tri2[t * 3 + 2] = tri[t * 3 + 1];
            }
            var mesh = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
            if (nv > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = p2;
            mesh.normals = n2;
            mesh.uv = uv;
            mesh.colors32 = col;
            mesh.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(s == solid ? tri2 : subs[s], s, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(!KeepCopy);
            return mesh;
        }

        // ------------------------------------------------------------------
        //  The materials (PSX/Cabin; the gauges and glass are per instance)
        // ------------------------------------------------------------------

        static Dictionary<string, Material> mats;

        /// <summary>
        /// (cockpit-1219, owner's PC132 slide 15: "knob icons and radio channel are all inverted") An RHD
        /// cabin is the LHD one under a -1 x scale, so every print on the atlas read backwards: the mode
        /// knob's icons, the temperature ring (blue and red swapped), the fan numbers, the recirculation button and
        /// the radio's "FM 1 87.5 MHz". PSX/Cabin turns each print back on a mirrored draw
        /// (unity_WorldTransformParams.w &lt; 0), each about its OWN centre, so the print stays on its
        /// knob or panel and reads as on the LHD car, as the delivery's FD24_fascia_RHD.png draws them.
        /// Atlas pixels, lower-left origin (convert_v29.py's placements; the plate's elements measured
        /// on v08_atlas.png): centre x, y and half width, height; a negative half width is an ellipse
        /// (the knob discs, listed first: they win where a box overlaps them).
        /// </summary>
        public static readonly Vector4[] PrintBoxes =
        {
            new Vector4(227f, 362.5f, -41f, 23.5f),   // mode knob disc and its five icons
            new Vector4(347f, 340.5f, -43f, 24.5f),   // temperature knob disc, red to blue ring
            // the fan numbers 4 3 2 1 OFF ring the small fan knob: each turned in its place
            new Vector4(256.5f, 342.5f, 3f, 3f), new Vector4(269.5f, 344.5f, 3f, 3f), new Vector4(282.5f, 342f, 3f, 3.5f),
            new Vector4(291f, 335.5f, 2.5f, 3f), new Vector4(291f, 328.5f, 5.5f, 3f),
            new Vector4(54f, 294f, 34f, 11f),         // recirculation button print (Climate_Fascia_Print_LHD)
            new Vector4(721f, 463f, 155f, 30f),       // radio LCD (Radio_LCD_Replace)
        };
        public const float AtlasPx = 1024f;
        /// <summary>LAB `cabprint`: NEW = the prints read right in an RHD cabin; OLD = mirrored as before.</summary>
        public static bool PrintsReadRight = System.Environment.GetEnvironmentVariable("PSX_CABPRINT") != "0";

        /// <summary>Writes <see cref="PrintsReadRight"/> to the built trim material (the LAB row's apply).</summary>
        public static void PushPrints()
        {
            if (mats != null && mats.TryGetValue("trim", out var m) && m != null) m.SetFloat("_CabPrintFlip", PrintsReadRight ? 1f : 0f);
        }

        /// <summary>The shared material for a game material key, or null
        /// (also while the model is not <see cref="Ready"/>).</summary>
        public static Material Mat(string key)
        {
            if (mats == null)
            {
                Request();
                if (!Ready) return null;
                BuildMats();
            }
            return mats.TryGetValue(key, out var m) ? m : null;
        }

        static void BuildMats()
        {
            mats = new Dictionary<string, Material>();
            var sh = Shader.Find("PSX/Cabin");
            var lay = L;
            if (sh == null || lay == null) { Debug.LogWarning("[Cockpit] PSX/Cabin shader or layout missing"); return; }
            Material Make(string key, float mode)
            {
                var m = new Material(sh) { name = "Cockpit_" + key, hideFlags = HideFlags.HideAndDontSave };
                m.SetFloat("_Mode", mode);
                CarDots.CabinMark(m);
                mats[key] = m;
                return m;
            }
            var s = lay.surfaces;
            var cols = new[] { s.vinyl, s.abs, s.headliner, s.leather };
            for (int i = 0; i < Surfaces.Length; i++)
            {
                var m = Make(Surfaces[i], 0f);
                m.SetTexture("_SurfTex", Asset<Texture2D>("v08_" + Surfaces[i]));
                m.SetColor("_BaseColor", cols[i]);
            }
            var trim = Make("trim", 1f);
            trim.SetTexture("_AtlasTex", Asset<Texture2D>(AtlasName));
            trim.SetFloat("_Rough", 0.83f);
            var boxes = new Vector4[PrintBoxes.Length];
            for (int i = 0; i < boxes.Length; i++) boxes[i] = PrintBoxes[i] / AtlasPx;
            trim.SetVectorArray("_CabPrint", boxes);
            trim.SetFloat("_CabPrintN", boxes.Length);
            trim.SetFloat("_CabPrintFlip", PrintsReadRight ? 1f : 0f);
            var skin = Make("skin", 1f);
            skin.SetTexture("_AtlasTex", Asset<Texture2D>(SkinName));
            skin.SetFloat("_Rough", 0.6f);
            Make("solid", 2f);
        }
    }
}

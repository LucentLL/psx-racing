using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE ROOMS' PLANS (envpacks-1224): what stands where, in metres, the car's spot at the origin. The layouts, the signs and the light are
    /// ours; the pieces come from the owner's bought packs (EnvRoomBuilder). 1999: tubes and halogen spots, no screens, our own names on
    /// the walls.
    /// </summary>
    public static partial class EnvRoomBuilder
    {
        const string OwnArt = Pack + "/Own";

        static Plan PlanOf(string name)
        {
            switch (name)
            {
                case "Showroom": return new Plan { name = name, pack = "Showroom", texelsPerMetre = 30f, lampAtCar = 0.62f, big = { "Floor_01", "Floor_INT_02" } };
                case "Service": return new Plan { name = name, plainInMirror = "Ceiling_0", pack = "Service", texelsPerMetre = 26f, lampAtCar = 0.74f, big = { "Floor", "OutsideWall_Bottom_02", "OutsideWall_Bottom_02_01" } };
                case "Garage": return new Plan { name = name, plainInMirror = "Ceiling", pack = "Underground", texelsPerMetre = 18f, lampAtCar = 0.55f, big = { "Floor", "Wall_02", "Pillar_04" } };
                case "Home": return new Plan { name = name, street = "service", pack = "Service", texelsPerMetre = 40f, lampAtCar = 0.42f, big = { "Floor" } };
            }
            return null;
        }

        static void Fill(Plan p)
        {
            if (p.name == "Showroom") Showroom(p);
            else if (p.name == "Service") Service(p);
            else if (p.name == "Home") Home(p);
            else { Garage(p); return; }   // (no window: no sky)
            Sky(p);
        }

        // ---- shorthands ----

        static GameObject P(Plan p, string piece, float x, float y, float z, float yaw = 0f, float sx = 1f, float sy = 1f, float sz = 1f, float roll = 0f)
            => p.Put(piece, x, y, z, yaw, 1f, new Vector3(sx, sy, sz), 0f, roll);

        /// <summary>A field of square tiles whose own corner is at +x +z (the packs' floors and ceilings).</summary>
        static void Tiles(Plan p, string piece, float x0, float z0, int nx, int nz, float y, float step)
        {
            for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) p.Put(piece, x0 + (i + 1) * step, y, z0 + (k + 1) * step);
        }

        static readonly Dictionary<string, Material> own = new Dictionary<string, Material>();

        /// <summary>A material of our own: a picture from tools/env-rooms-art.py (null: a plain colour).</summary>
        static Material Own(string name, string png, Color c, float gloss = 0.2f, float cut = 0f, float glow = 0f)
        {
            if (own.TryGetValue(name, out var m) && m != null) return m;
            m = new Material(Shader.Find("PSX/Room")) { name = name };
            if (png != null)
            {
                var t = OwnPicture(png, cut > 0f);
                m.SetTexture("_MainTex", t);
                if (glow > 0f) m.SetTexture("_EmitTex", t);
            }
            m.SetColor("_Color", c); m.SetFloat("_Gloss", gloss); m.SetFloat("_Cutoff", cut);
            if (glow > 0f) m.SetVector("_EmitColor", new Vector4(glow, glow, glow, 1f));
            own[name] = m;
            return m;
        }

        static Texture2D OwnPicture(string png, bool cut)
        {
            string path = $"{OwnArt}/{png}.png";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) throw new System.Exception("no picture " + path + " (tools/env-rooms.ps1 -Stage draws it)");
            int max = png.StartsWith("floor_") ? 2048 : 1024;   // (a floor's wear lies over the whole room)
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.maxTextureSize != max || ti.anisoLevel != 8 || ti.alphaIsTransparency != cut))
            {
                ti.maxTextureSize = max; ti.anisoLevel = 8; ti.alphaIsTransparency = cut;
                if (max > 1024) { ti.wrapMode = TextureWrapMode.Clamp; var phone = ti.GetPlatformTextureSettings("Android"); phone.overridden = true; phone.maxTextureSize = 1024; phone.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(phone); }
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
                t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return t;
        }

        /// <summary>A material of a pack by its path under FANNC, as our shader (a floor of one pack in another's room).</summary>
        static Material FromPack(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{Pack}/{path}.mat");
            if (m == null) throw new System.Exception("no material " + path);
            return m;
        }

        /// <summary>A flat ring or disc on the floor.</summary>
        static GameObject Disc(Plan p, string name, Material m, float y, float r0, float r1, float uvPerMetre)
        {
            const int N = 96;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                foreach (float r in new[] { r0, r1 })
                {
                    var q = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    v.Add(q); uv.Add(new Vector2(q.x, q.z) * uvPerMetre); uv2.Add(new Vector2(q.x / r1 * 0.5f + 0.5f, q.z / r1 * 0.5f + 0.5f));
                }
                if (i < N) { int k = i * 2; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv2); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            if (mesh.normals[0].y < 0f) { tri.Reverse(); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); }
            var go = new GameObject(name);
            go.transform.SetParent(p.root.transform, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>The wear of a room's floor (tools/env-rooms-floors.py), once over the whole room: its corner and its size in metres.</summary>
        static void Wear(Material m, string png, float x0, float z0, float w, float d)
        {
            m.SetTexture("_WearTex", OwnPicture(png, false));
            m.SetVector("_WearMap", new Vector4(x0, z0, 1f / w, 1f / d));
        }

        /// <summary>A drum, a bottle, a tank: standing on <paramref name="at"/>, or lying along <paramref name="lie"/>.</summary>
        static GameObject Cyl(Plan p, string name, Material m, Vector3 at, float r, float h, Vector3? lie = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name; go.transform.SetParent(p.root.transform, false);
            var d = lie ?? Vector3.up;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d);
            go.transform.localPosition = at + d * (h * 0.5f); go.transform.localScale = new Vector3(2f * r, h * 0.5f, 2f * r);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>
        /// A shop light of the nineties: a plain white channel with two bare tubes under it, hung on two short chains (or flat on the ceiling
        /// when <paramref name="drop"/> is 0). It throws its light down and, bare as it is, to both sides. <paramref name="y"/> is the ceiling.
        /// </summary>
        static void Tubes(Plan p, float x, float y, float z, float length, bool alongX, float drop, Color light, float power, float side, bool burns = true)
        {
            var white = Own("LampWhite", null, new Color(0.88f, 0.88f, 0.86f), 0.35f); var steel = Own("LampChain", null, new Color(0.30f, 0.30f, 0.31f), 0.4f);
            var tube = burns ? Own("Tube", null, new Color(0.9f, 0.9f, 0.86f), 0.3f, 0f, 2f) : Own("TubeDead", null, new Color(0.62f, 0.62f, 0.60f), 0.3f);
            float yaw = alongX ? 90f : 0f; Vector3 along = alongX ? Vector3.right : Vector3.forward, across = alongX ? Vector3.forward : Vector3.right;
            var at = new Vector3(x, y - drop - 0.03f, z);
            void Small(GameObject g) => Light(g, 0.15f);
            Small(p.Box("Lamp channel", white, at, new Vector3(0.13f, 0.055f, length), yaw));
            foreach (float s in new[] { -1f, 1f })
            {
                Small(p.Box("Lamp end", white, at + along * (s * (length * 0.5f - 0.012f)) + Vector3.down * 0.05f, new Vector3(0.13f, 0.05f, 0.024f), yaw));
                Small(Cyl(p, "Lamp tube", tube, at + across * (s * 0.036f) + Vector3.down * 0.052f - along * (length * 0.5f - 0.025f), 0.0185f, length - 0.05f, along));
                if (drop > 0.02f) Small(p.Box("Lamp chain", steel, at + along * (s * length * 0.32f) + Vector3.up * (drop * 0.5f + 0.025f), new Vector3(0.008f, drop, 0.008f), yaw));
            }
            if (!burns) return;
            var low = at + Vector3.down * 0.085f;
            p.Lamp(low, alongX ? new Vector2(length, 0.12f) : new Vector2(0.12f, length), light, power);
            foreach (float s in new[] { -1f, 1f }) if (side > 0f) p.Lamp(at + across * (s * 0.075f) + Vector3.down * 0.05f, new Vector2(length, 0.05f), light, side, across * s);
        }

        /// <summary>A wall card with a hole in it, one piece: middle, size, the hole's corners from the wall's middle. Faces -z as a card does.</summary>
        static GameObject Holed(Plan p, string name, Material m, Vector3 at, Vector2 size, Vector2 a, Vector2 b)
        {
            var go = p.Card(name, m, at, size, 0f);
            var xs = new[] { -size.x * 0.5f, a.x, b.x, size.x * 0.5f }; var ys = new[] { -size.y * 0.5f, a.y, b.y, size.y * 0.5f };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            foreach (float y in ys) foreach (float x in xs) { v.Add(new Vector3(x, y, 0f)); uv.Add(new Vector2(x / size.x + 0.5f, y / size.y + 0.5f)); }
            for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++)
            {
                if (i == 1 && j == 1) continue;
                int k = j * 4 + i; t.AddRange(new[] { k, k + 4, k + 5, k, k + 5, k + 1 });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv); mesh.SetTriangles(t, 0);
            mesh.SetNormals(Enumerable.Repeat(Vector3.back, v.Count).ToArray()); mesh.SetTangents(Enumerable.Repeat(new Vector4(1, 0, 0, -1), v.Count).ToArray());
            mesh.RecalculateBounds(); go.GetComponent<MeshFilter>().sharedMesh = mesh;
            return go;
        }

        /// <summary>A 55 gallon drum: the body, its two rolled ribs, the rim and the bungs.</summary>
        static void Drum(Plan p, Material body, Material dark, float x, float z)
        {
            Cyl(p, "Drum", body, new Vector3(x, 0f, z), 0.286f, 0.86f);
            foreach (float y in new[] { 0.012f, 0.285f, 0.565f, 0.848f }) Cyl(p, "Drum rib", y > 0.8f || y < 0.1f ? dark : body, new Vector3(x, y, z), 0.297f, 0.022f);
            Cyl(p, "Drum bung", dark, new Vector3(x + 0.17f, 0.86f, z - 0.06f), 0.028f, 0.02f); Cyl(p, "Drum bung", dark, new Vector3(x - 0.19f, 0.86f, z + 0.05f), 0.016f, 0.02f);
        }

        /// <summary>A workbench against a back wall: a worn plank top on a steel frame, a shelf under it, a vise, what lies on it.</summary>
        static void Bench(Plan p, float x, float z, float w)
        {
            var wood = Own("BenchWood", null, new Color(0.27f, 0.185f, 0.11f), 0.18f); var steel = Own("BenchSteel", null, new Color(0.17f, 0.19f, 0.20f), 0.3f);
            var iron = Own("ViseBlue", null, new Color(0.05f, 0.10f, 0.19f), 0.35f); var card = Own("Carton", null, new Color(0.36f, 0.26f, 0.16f), 0.08f); var white = Own("BottleWhite", null, new Color(0.62f, 0.62f, 0.58f), 0.4f);
            const float D = 0.68f, H = 0.90f;
            p.Box("Bench top", wood, new Vector3(x, H - 0.03f, z), new Vector3(w, 0.06f, D));
            p.Box("Bench rail", steel, new Vector3(x, H - 0.10f, z - D * 0.5f + 0.04f), new Vector3(w - 0.08f, 0.08f, 0.04f));
            foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f }) p.Box("Bench leg", steel, new Vector3(x + sx * (w * 0.5f - 0.07f), (H - 0.06f) * 0.5f, z + sz * (D * 0.5f - 0.06f)), new Vector3(0.05f, H - 0.06f, 0.05f));
            p.Box("Bench shelf", steel, new Vector3(x, 0.24f, z + 0.03f), new Vector3(w - 0.12f, 0.025f, D - 0.14f));
            float vx = x - w * 0.5f + 0.24f, vz = z - D * 0.5f + 0.13f;
            p.Box("Vise", iron, new Vector3(vx, H + 0.04f, vz + 0.06f), new Vector3(0.13f, 0.08f, 0.20f)); p.Box("Vise jaw", iron, new Vector3(vx, H + 0.12f, vz + 0.06f), new Vector3(0.16f, 0.09f, 0.07f));
            p.Box("Vise jaw", iron, new Vector3(vx, H + 0.12f, vz - 0.05f), new Vector3(0.16f, 0.09f, 0.05f)); Cyl(p, "Vise bar", steel, new Vector3(vx - 0.13f, H + 0.05f, vz - 0.15f), 0.008f, 0.26f, Vector3.right);
            p.Box("Carton", card, new Vector3(x + w * 0.31f, H + 0.10f, z + 0.12f), new Vector3(0.38f, 0.20f, 0.26f), 7f); p.Box("Carton", card, new Vector3(x + w * 0.26f, 0.38f, z + 0.03f), new Vector3(0.44f, 0.25f, 0.34f), -4f);
            p.Box("Carton", card, new Vector3(x - w * 0.12f, 0.34f, z + 0.03f), new Vector3(0.32f, 0.18f, 0.30f), 9f);
            for (int i = 0; i < 5; i++) Cyl(p, "Bottle", i % 3 == 1 ? iron : white, new Vector3(x - 0.12f + i * 0.105f, H, z + 0.22f + 0.02f * (i % 2)), 0.042f, 0.21f + 0.03f * (i % 2));
        }

        /// <summary>A trolley jack, its nose toward -z, the handle leaned back against the wall behind it.</summary>
        static void Jack(Plan p, float x, float z)
        {
            var red = Own("JackRed", null, new Color(0.46f, 0.05f, 0.04f), 0.4f); var tin = Own("Tin", null, new Color(0.36f, 0.37f, 0.38f), 0.5f); var dark = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box("Jack side", red, new Vector3(x + s * 0.105f, 0.098f, z), new Vector3(0.018f, 0.085f, 0.58f));
                Cyl(p, "Jack wheel", dark, new Vector3(x + s * 0.125f, 0.045f, z - 0.25f), 0.045f, 0.045f, Vector3.right * s);
                Cyl(p, "Jack caster", dark, new Vector3(x + s * 0.09f, 0.032f, z + 0.25f), 0.032f, 0.03f, Vector3.right * s);
            }
            p.Box("Jack plate", red, new Vector3(x, 0.072f, z + 0.17f), new Vector3(0.20f, 0.02f, 0.24f)); p.Box("Jack arm", tin, new Vector3(x, 0.135f, z - 0.07f), new Vector3(0.075f, 0.045f, 0.36f));
            Cyl(p, "Jack saddle", dark, new Vector3(x, 0.155f, z - 0.23f), 0.055f, 0.022f);
            var up = new Vector3(0.05f, 1f, 0.24f).normalized; var from = new Vector3(x, 0.14f, z + 0.20f);
            Cyl(p, "Jack handle", tin, from, 0.014f, 0.98f, up); Cyl(p, "Jack grip", dark, from + up * 0.96f, 0.019f, 0.16f, up);
        }

        /// <summary>An axle stand: four legs, the notched post, its saddle.</summary>
        static void Stand(Plan p, float x, float z, float yaw)
        {
            var red = Own("JackRed", null, new Color(0.46f, 0.05f, 0.04f), 0.4f); var tin = Own("Tin", null, new Color(0.36f, 0.37f, 0.38f), 0.5f);
            var turn = Quaternion.Euler(0f, yaw, 0f); var at = new Vector3(x, 0f, z);
            foreach (float a in new[] { -1f, 1f })
            {
                foreach (float b in new[] { -1f, 1f })
                {
                    Vector3 foot = at + turn * new Vector3(a * 0.105f, 0f, b * 0.095f), top = at + turn * new Vector3(a * 0.026f, 0.265f, b * 0.022f);
                    Cyl(p, "Stand leg", red, foot, 0.012f, (top - foot).magnitude, (top - foot).normalized);
                }
                p.Box("Stand foot", red, at + turn * new Vector3(a * 0.105f, 0.008f, 0f), new Vector3(0.028f, 0.016f, 0.21f), yaw);
            }
            p.Box("Stand collar", red, at + Vector3.up * 0.265f, new Vector3(0.07f, 0.05f, 0.062f), yaw); p.Box("Stand post", tin, at + Vector3.up * 0.30f, new Vector3(0.026f, 0.13f, 0.026f), yaw);
            p.Box("Stand saddle", tin, at + Vector3.up * 0.37f, new Vector3(0.10f, 0.022f, 0.04f), yaw);
        }

        static readonly Dictionary<string, Mesh> lit = new Dictionary<string, Mesh>();

        /// <summary>
        /// One of the game's own cars, parked: body and wheels as the models are (Art/Car/Models), welded into the room and lit with it. Its nose
        /// points to -z at yaw 0. For company in the background: no lamps, no HD sheet, no shadow of its own beyond the bake's.
        /// </summary>
        static void Parked(Plan p, string key, float x, float z, float yaw, string sheet = null)
        {
            var rubber = Own("Parked tire", null, new Color(0.055f, 0.055f, 0.057f), 0.25f);
            foreach (var part in new[] { "", "_wheels_f", "_wheels_r" })
            {
                string path = $"Assets/PSXRacing/Art/Car/Models/{key}/{key}{part}.obj";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) throw new System.Exception("no car " + path);
                var folder = $"Assets/PSXRacing/Art/Car/Models/{key}/textures";
                // (not every car has a wheel sheet of its own: the others' wheels are on the car's)
                string png = part != "" && File.Exists($"{folder}/wheel.png") ? "wheel" : sheet;
                if (png == null) png = Path.GetFileNameWithoutExtension(Directory.GetFiles(folder, "*_512x256.png").OrderBy(f => f).First());
                var m = Own("Parked " + key + (part != "" ? " wheel" : " " + png), null, Color.white, part != "" ? 0.25f : 0.72f);
                m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{png}.png"));
                foreach (var f in model.GetComponentsInChildren<MeshFilter>())
                {
                    string id = path + "/" + f.sharedMesh.name;
                    if (!lit.TryGetValue(id, out var mesh) || mesh == null)
                    {
                        // a second uv set of its own for the light: the paint's shares its panels left and right
                        mesh = Object.Instantiate(f.sharedMesh); mesh.name = f.sharedMesh.name;
                        Unwrapping.GenerateSecondaryUVSet(mesh);
                        if (part != "") TreadApart(mesh);
                        lit[id] = mesh;
                    }
                    var go = new GameObject("Parked " + key + part);
                    go.transform.SetParent(p.root.transform, false);
                    go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * f.transform.localRotation;
                    go.transform.localPosition = new Vector3(x, 0f, z) + Quaternion.Euler(0f, yaw, 0f) * f.transform.localPosition;
                    go.transform.localScale = f.transform.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = part != "" ? new[] { m, rubber } : Enumerable.Repeat(m, mesh.subMeshCount).ToArray(); r.scaleInLightmap = 0.5f;
                }
            }
        }

        /// <summary>The tread and the tire's wall as a second piece of the wheel, so that they can be rubber: on the sheets they are a few pixels
        /// between light ones, and from across a garage every parked car stood on pale tires.</summary>
        static void TreadApart(Mesh mesh)
        {
            var v = mesh.vertices; var b = mesh.bounds; float R = b.extents.y;
            bool Out(int i) { float y = v[i].y - b.center.y, z = v[i].z - b.center.z; return y * y + z * z > 0.70f * 0.70f * R * R; }
            var rim = new List<int>(); var tire = new List<int>(); var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3) (Out(t[i]) && Out(t[i + 1]) && Out(t[i + 2]) ? tire : rim).AddRange(new[] { t[i], t[i + 1], t[i + 2] });
            mesh.subMeshCount = 2; mesh.SetTriangles(rim, 0); mesh.SetTriangles(tire, 1);
        }

        /// <summary>How finely the light is kept on this piece, beside the room's own texels a metre.</summary>
        static void Light(GameObject go, float share) { foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.scaleInLightmap = share; }

        static void Sky(Plan p)
        {
            var m = new Material(Shader.Find("PSX/RoomSky")) { name = "RoomSky" };
            var go = p.Box("Sky", m, new Vector3(0f, 0f, 0f), Vector3.one * 220f);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        // ------------------------------------------------------------------
        //  CRESTLINE MOTORS: the showroom
        // ------------------------------------------------------------------

        /// <summary>
        /// A cover bar over the cross bar of every window: the pack's own has a lip of a few millimetres, brighter than a pixel is wide,
        /// which drew as a row of dots from where the camera stands.
        /// </summary>
        public static void CoverBars(Plan p)
        {
            var mat = Own("Mullion", null, new Color(0.24f, 0.24f, 0.25f), 0.45f);
            foreach (var r in p.root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.Contains("Windows_01")).ToArray())
            {
                var at = r.transform.localToWorldMatrix; var b = r.bounds;
                var ms = r.sharedMaterials; var mesh = r.GetComponent<MeshFilter>().sharedMesh; var vs = mesh.vertices;
                var band = Enumerable.Range(0, mesh.subMeshCount).Where(i => !ms[Mathf.Min(i, ms.Length - 1)].name.StartsWith("Glass"))
                    .SelectMany(i => mesh.GetIndices(i)).Distinct().Select(i => at.MultiplyPoint3x4(vs[i]))
                    .Where(v => v.y > Mathf.Lerp(b.min.y, b.max.y, 0.3f) && v.y < Mathf.Lerp(b.min.y, b.max.y, 0.6f)).ToArray();
                if (band.Length == 0) { Debug.Log($"[EnvRooms] {r.name}: no cross bar"); continue; }
                float lo = band.Min(v => v.y), hi = band.Max(v => v.y), x0 = band.Min(v => v.x), x1 = band.Max(v => v.x);
                Debug.Log($"[EnvRooms] {r.name} z {b.min.z:F2}..{b.max.z:F2}: cross bar y {lo:F3}..{hi:F3}, x {x0:F3}..{x1:F3}, {band.Length} corners");
                if (hi - lo > 0.35f) continue;
                p.Box("Bar", mat, new Vector3((x0 + x1) * 0.5f, (lo + hi) * 0.5f, b.center.z), new Vector3(x1 - x0 + 0.012f, hi - lo + 0.012f, b.size.z));
            }
        }

        static void Showroom(Plan p)
        {
            var r = p.room;
            r.boxMin = new Vector3(-6.5f, 0f, -8.5f); r.boxMax = new Vector3(8.5f, 4f, 6.5f);
            r.eye = new Vector3(0f, 1.1f, 0f); r.ceiling = 4f;
            r.camYaw = -35f; r.camPitch = 5.5f; r.fov = 32f; r.camBack = 9.0f; r.lookUp = 0.22f;
            r.winN = Vector3.right; r.winU = Vector3.forward; r.winD = -6.59f;
            p.Shell(new Vector3(-6.85f, -0.12f, -8.75f), new Vector3(8.75f, 4.56f, 11.75f), "-x");
            r.wins = new[] { new Vector4(3.58f, 0.42f, 6.48f, 3.94f), new Vector4(0.58f, 0.42f, 3.48f, 3.94f), new Vector4(-2.42f, 0.42f, 0.48f, 3.94f), new Vector4(-5.42f, 0.42f, -2.52f, 3.94f) };
            r.lampsByDay = 0.8f;
            r.outLamp = new Vector4(-13.1f, 5.6f, 4.0f, 60f); r.outGroundY = -0.06f;   // the pole on the lot

            p.repaint["Poster"] = "car_sheet_uv"; p.repaint["Wall_INT"] = "wall_int"; p.repaint["Roof_Floor"] = "roof_floor"; p.repaint["Wall_INT_Door_Window"] = "wall_int_door_window";
            p.Card("Floor tiles", FromPack("Service/Materials/Floor_01"), new Vector3(1f, 0f, -1f), new Vector2(15f, 15f), 0f, 90f, new Vector2(7.5f, 7.5f));
            Tiles(p, "Roof_Floor_02_01", -6.5f, -8.5f, 3, 3, 4.5f, 5f);
            // the street side: four bays of glass, the fifth a wall (behind the camera)
            P(p, "Walls_EXT_Windows_01", -6.5f, 0f, 6.5f, 90f, 1f, 0.606f, 1f);
            P(p, "Walls_EXT_Windows_01", -6.5f, 0f, 3.5f, 90f, 1f, 0.606f, 1f);
            P(p, "Walls_EXT_Windows_01", -6.5f, 0f, 0.5f, 90f, 1f, 0.606f, 1f);
            P(p, "Walls_EXT_Windows_01", -6.5f, 0f, -2.5f, 90f, 1f, 0.606f, 1f);
            P(p, "Wall_INT_02_03", -6.5f, 0f, -8.5f, 90f);
            // the back wall: our name, the sales office behind its glass, posters
            P(p, "Wall_INT_01_03", -6.5f, 0f, 6.5f, 180f);
            P(p, "Wall_INT_Door_Window", -1.5f, 0f, 6.5f, 180f);
            P(p, "Wall_INT_01_03", 3.5f, 0f, 6.5f, 180f);
            // the side and the front
            P(p, "Wall_INT_01_03", 8.5f, 0f, 6.5f, 270f);
            P(p, "Wall_INT_01_03", 8.5f, 0f, 1.5f, 270f);
            P(p, "Wall_INT_01_03", 8.5f, 0f, -3.5f, 270f);
            P(p, "Wall_INT_01_03", -1.5f, 0f, -8.5f, 0f);
            P(p, "Wall_INT_01_03", 3.5f, 0f, -8.5f, 0f);
            P(p, "Wall_INT_01_03", 8.5f, 0f, -8.5f, 0f);
            // the office
            P(p, "Floor_INT_02_01", 3.5f, 0f, 11.5f);
            P(p, "Roof_Floor_02_01", 3.5f, 4.5f, 11.5f);
            P(p, "Wall_INT_01_01", -1.5f, 0f, 11.5f, 180f);
            P(p, "Wall_INT_01_01", -1.5f, 0f, 6.5f, 90f);
            P(p, "Wall_INT_01_01", 3.5f, 0f, 11.5f, 270f);
            P(p, "Office", 0.4f, 0f, 9.9f, 90f);
            P(p, "Chair_01", 1.7f, 0f, 10.4f, 190f);
            P(p, "Shelf_02", 3.1f, 0f, 9.4f, 180f);
            P(p, "WorldMap", 0.9f, 2.2f, 11.36f, 90f);
            // furniture: the desk by the glass, the waiting corner, the paper rack
            P(p, "Reception", -3.7f, 0f, 5.3f, 90f);
            P(p, "Chair_01", -4.3f, 0f, 5.95f, 160f);
            P(p, "Chair_03", -5.4f, 0f, 1.3f, 100f);
            P(p, "Chair_03", -5.4f, 0f, -0.2f, 80f);
            P(p, "Table_01", 5.6f, 0f, 4.4f, 90f);
            P(p, "Chair_03", 7.4f, 0f, 3.9f, 270f);
            P(p, "Chair_03", 7.4f, 0f, 5.1f, 270f);
            P(p, "Shelf_01", 8.2f, 0f, 0.4f, 0f);
            P(p, "Car_Spec_01", -2.9f, 0f, 2.9f, 145f);

            var white = Color.white;
            p.Card("Sign crestline", Own("SignCrestline", "crestline_wall", white, 0.35f, 0.5f), new Vector3(-4.0f, 2.95f, 6.482f), new Vector2(4.3f, 1.075f), 0f);
            // where walls and ceiling meet, and under the glass: the pack leaves a hair's gap there
            var trim = Own("Trim", null, new Color(0.78f, 0.78f, 0.76f), 0.25f);
            p.Box("Crown", trim, new Vector3(1f, 3.965f, 6.475f), new Vector3(15f, 0.07f, 0.05f));
            p.Box("Crown", trim, new Vector3(8.475f, 3.965f, -1f), new Vector3(0.05f, 0.07f, 15f));
            p.Box("Crown", trim, new Vector3(1f, 3.965f, -8.475f), new Vector3(15f, 0.07f, 0.05f));
            p.Box("Sill", trim, new Vector3(-6.42f, 0.43f, 0.5f), new Vector3(0.16f, 0.035f, 12f));
            // the last bay's post stops short of the wall: daylight stood in the corner
            p.Box("Post", Own("Mullion", null, new Color(0.24f, 0.24f, 0.25f), 0.45f), new Vector3(-6.50f, 2.2f, 6.47f), new Vector3(0.16f, 3.6f, 0.10f));

            var frame = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            Poster(p, frame, "poster_drive", -1.46f, 1.8f, 8.7f, 270f, 1.1f);
            Poster(p, frame, "poster_trade", 4.6f, 1.9f, 6.46f, 0f, 1f);
            Poster(p, frame, "poster_service", 6.6f, 1.9f, 6.46f, 0f, 1f);
            Poster(p, frame, "poster_drive", 8.46f, 1.9f, -2.0f, 90f, 1f);
            Poster(p, frame, "poster_trade", 8.46f, 1.9f, -5.0f, 90f, 1f);

            // the turning spot, flush with the floor: a dark polished disc in a metal ring
            Light(Disc(p, "Floor disc", FromPack("Showroom/Materials/Floor_INT_02"), 0.004f, 0f, 2.95f, 0.2f), 1f);
            Light(Disc(p, "Floor ring", Own("RingSteel", null, new Color(0.62f, 0.62f, 0.60f), 0.75f), 0.005f, 2.95f, 3.03f, 1f), 1f);

            // outside: the lot, and a strip of grass before the road
            var lot = p.Card("Ground lot", Own("LotAsphalt", null, new Color(0.115f, 0.115f, 0.12f), 0.15f), new Vector3(-11.6f, -0.06f, -1f), new Vector2(10f, 60f), 0f, 90f);
            Light(lot, 0.05f);
            P(p, "LightPole", -13.5f, -0.05f, 4.0f, 180f);

            // the light of 1999: fluorescent troffers in rows, and a pair of halogen spots at each place in the pack's ceiling
            var warm = new Color(1f, 0.84f, 0.62f); var cool = new Color(0.97f, 1f, 0.93f);
            var troffer = Own("Troffer", "troffer", new Color(0.5f, 0.5f, 0.5f), 0.3f, 0f, 2.1f);
            for (int i = 0; i < 3; i++)
                for (int k = 0; k < 6; k++)
                {
                    float x = -4f + i * 5f, z = -7.25f + k * 2.5f;
                    p.Card("Sign troffer", troffer, new Vector3(x, 3.982f, z), new Vector2(0.60f, 1.20f), 0f, -90f);
                    p.Lamp(new Vector3(x, 3.97f, z), new Vector2(0.58f, 1.18f), cool, 9f);
                }
            foreach (float z in new[] { 7.9f, 10.1f }) { p.Card("Sign troffer", troffer, new Vector3(1f, 3.982f, z), new Vector2(0.60f, 1.20f), 0f, -90f); p.Lamp(new Vector3(1f, 3.97f, z), new Vector2(0.58f, 1.18f), cool, 9f); }
            for (int i = 0; i < 3; i++)
                for (int k = 0; k < 3; k++)
                    foreach (float x in new[] { -3.85f, -1.05f })
                        foreach (float z in new[] { -3.8f, -1.2f })
                            p.Spot(new Vector3(-6.5f + (i + 1) * 5f + x, 3.97f, -8.5f + (k + 1) * 5f + z), Vector3.down, 118f, warm, 1.4f);
            foreach (float x in new[] { -3.85f, -1.05f }) foreach (float z in new[] { -3.8f, -1.2f }) p.Spot(new Vector3(3.5f + x, 3.97f, 11.5f + z), Vector3.down, 118f, warm, 2f);

            p.tune = m =>
            {
                if (m.name.StartsWith("Floor_01")) { m.SetColor("_Color", new Color(0.72f, 0.72f, 0.72f)); m.SetFloat("_MirrorK", 0.9f); m.SetFloat("_MirrorBlur", 1.6f); m.SetFloat("_Gloss", 0.78f); m.SetFloat("_MetalOn", 0f); m.SetFloat("_BumpScale", 0.35f); }
                if (m.name.StartsWith("Floor_INT_02")) { m.SetFloat("_MirrorK", 0.95f); m.SetFloat("_MirrorBlur", 0.8f); m.SetFloat("_Gloss", 0.88f); m.SetFloat("_MetalOn", 0f); m.SetFloat("_BumpScale", 0.25f); }
                if (m.name == "LotAsphalt") m.SetFloat("_Outside", 1f);
                if (m.name.StartsWith("RingSteel")) { m.SetFloat("_Metallic", 0.8f); m.SetFloat("_MirrorK", 0.6f); m.SetFloat("_MirrorBlur", 2.5f); }
                if (m.name.StartsWith("RoofLight")) m.SetVector("_EmitColor", new Vector4(2.2f, 1.75f, 1.25f, 1f));
                if (m.name.StartsWith("Roof_Floor")) { m.SetColor("_Color", new Color(1.22f, 1.22f, 1.2f)); m.SetFloat("_Fill", 0.2f); }
            };
        }

        /// <summary>A framed poster on a wall that faces yaw (0: a wall whose room lies toward -z).</summary>
        static void Poster(Plan p, Material frame, string png, float x, float y, float z, float yaw, float h)
        {
            float w = h * 1024f / 1448f * 1.15f; h *= 1.15f;
            var back = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            p.Box("Frame", frame, new Vector3(x, y, z) + back * 0.015f, new Vector3(w + 0.07f, h + 0.07f, 0.03f), yaw);
            p.Card("Sign " + png, Own("Poster " + png, png, Color.white, 0.45f), new Vector3(x, y, z) - back * 0.004f, new Vector2(w, h), yaw);
        }

        // ------------------------------------------------------------------
        //  DELMAR AUTO: the shop floor
        // ------------------------------------------------------------------

        static void Service(Plan p)
        {
            var r = p.room;
            r.boxMin = new Vector3(-7f, 0f, -9f); r.boxMax = new Vector3(11f, 4.5f, 9f);
            r.eye = new Vector3(0f, 1.1f, 0f); r.ceiling = 4.5f;
            r.camYaw = -35f; r.camPitch = 5.5f; r.fov = 32f; r.camBack = 8.6f; r.lookUp = 0.22f;
            r.winN = Vector3.right; r.winU = Vector3.forward; r.winD = -7.25f;
            r.wins = new[] { new Vector4(-2.5f, 0f, 2.5f, 3.35f) };
            r.lampsByDay = 1f; r.streetTurn = 26f;
            r.outLamp = new Vector4(-7.9f, 3.75f, 0f, 24f);   // over the door outside; the street has its own row (EnvRoom.outRow)
            p.repaint["Ceiling_01"] = "deck_service";
            p.Shell(new Vector3(-7.62f, -0.55f, -9.15f), new Vector3(11.65f, 4.54f, 9.65f), "-x");
            // the street side again round its open bay, a hand outside it
            foreach (float z in new[] { -6.25f, 6.45f }) { var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(b.GetComponent<Collider>()); b.name = "block"; b.transform.position = new Vector3(-7.9f, 2f, z); b.transform.localScale = new Vector3(0.4f, 5.4f, 6.4f); p.blocks.Add(b); }

            // the floor, a poured slab (the underground garage's), and the sheet roof
            p.Card("Floor slab", FromPack("Underground/Materials/Floor"), new Vector3(2f, 0f, 0f), new Vector2(18f, 18f), 0f, 90f, new Vector2(3.6f, 3.6f));
            for (int i = 0; i < 9; i++) for (int k = 0; k < 9; k++) p.Put("Ceiling_01", -7f + i * 2f, 4.5f, -9f + k * 2f, 0f, 1f, null, 0f, 180f);
            // the frame that carries the roof: a beam over every joint of the floor, a purlin between them
            var steel = Own("RoofSteel", null, new Color(0.44f, 0.47f, 0.46f), 0.25f);
            foreach (float z in new[] { -4.4f, 0f, 4.4f, 8.72f })
            {
                p.Box("Beam web", steel, new Vector3(2f, 4.33f, z), new Vector3(18f, 0.30f, 0.02f));
                p.Box("Beam foot", steel, new Vector3(2f, 4.175f, z), new Vector3(18f, 0.02f, 0.16f));
            }
            for (int i = 0; i < 8; i++) p.Box("Purlin", steel, new Vector3(-5.6f + i * 2.2f, 4.45f, 0f), new Vector3(0.07f, 0.10f, 18f));
            // the duct along the back
            for (int i = 0; i < 8; i++) P(p, "Tube_1M", -5f + i * 2f, 3.86f, 8.2f);
            for (int i = 0; i < 4; i++) P(p, "Tube_1M_Cap", -5f + i * 4f, 3.86f, 8.2f);
            // the street side: three bays, the car's own with its door up
            P(p, "OutsideWall_Bottom_02_01", -7f, -0.5f, 3f, 90f);
            P(p, "OutsideWall_Bottom_02_01", -7f, -0.5f, -3f, 90f);
            P(p, "OutsideWall_Bottom_02_01", -7f, -0.5f, -9f, 90f);
            P(p, "GarageDoor_02", -7.2f, 0f, 6f, 90f);
            P(p, "GarageDoor_02", -7.2f, 3.35f, 0f, 90f);
            P(p, "GarageDoor_02", -7.2f, 0f, -6f, 90f);
            // the back, the side and the front
            P(p, "OutsideWall_Bottom_02", -1f, -0.5f, 9.5f, 0f);
            P(p, "OutsideWall_Bottom_02", 5f, -0.5f, 9.5f, 0f);
            P(p, "OutsideWall_Bottom_02", 11f, -0.5f, 9.5f, 0f);
            P(p, "OutsideWall_Bottom_02", 11.5f, -0.5f, -9f, 90f);
            P(p, "OutsideWall_Bottom_02", 11.5f, -0.5f, -3f, 90f);
            P(p, "OutsideWall_Bottom_02", 11.5f, -0.5f, 3f, 90f);
            P(p, "OutsideWall_Bottom_02", -1f, -0.5f, -9f, 0f);
            P(p, "OutsideWall_Bottom_02", 5f, -0.5f, -9f, 0f);
            P(p, "OutsideWall_Bottom_02", 11f, -0.5f, -9f, 0f);

            // the next bay: a two-post lift standing empty
            P(p, "Machine_01", -3.6f, 0f, 4.35f, 90f);
            P(p, "Machine_01", -3.6f, 0f, 7.65f, 270f);
            P(p, "Machine_01_Floor", -3.6f, 0f, 6.0f, 90f);
            // along the back wall
            P(p, "Tirerack_01", -4.3f, 0f, 8.85f, 270f);
            P(p, "Drawer_01", -2.3f, 0f, 8.9f, 180f);
            P(p, "Drawer_01_Open", -1.0f, 0f, 8.9f, 180f);
            P(p, "Drawer_02", 0.0f, 0f, 8.9f, 180f);
            P(p, "Machine_02", 2.0f, 0f, 8.7f, 180f);
            P(p, "TirePile_01", 3.1f, 0f, 8.3f, 20f);
            P(p, "TirePile_01", 4.0f, 0f, 8.4f, 75f);
            P(p, "Tirerack_02", 10.9f, 0f, 2.0f, 0f);
            P(p, "Tirerack_01", 10.9f, 0f, -1.0f, 0f);
            // on the floor
            P(p, "Machine_03", -4.9f, 0f, 3.5f, 20f);
            P(p, "Tire_01", 3.1f, 0f, 4.4f, 0f);
            P(p, "TirePile_01", -6.3f, 0f, -3.1f, 40f);
            P(p, "Props__02", -6.2f, 0f, 3.1f, 0f);
            Bench(p, 6.3f, 8.62f, 2.5f);
            var pegFrame = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            p.Box("Pegboard back", pegFrame, new Vector3(6.3f, 1.80f, 8.985f), new Vector3(2.44f, 1.24f, 0.02f));
            p.Card("Sign pegboard", Own("Pegboard", "pegboard", Color.white, 0.15f), new Vector3(6.3f, 1.80f, 8.97f), new Vector2(2.4f, 1.2f), 0f);
            var drumBlue = Own("DrumBlue", null, new Color(0.045f, 0.10f, 0.22f), 0.42f); var drumRed = Own("DrumRed", null, new Color(0.30f, 0.045f, 0.035f), 0.42f); var dark = Own("DrumDark", null, new Color(0.09f, 0.09f, 0.09f), 0.35f);
            Drum(p, drumBlue, dark, -6.35f, 4.05f); Drum(p, drumBlue, dark, 8.3f, 8.55f); Drum(p, drumRed, dark, 8.95f, 8.45f);
            P(p, "Props__03", 9.9f, 0f, 8.5f, 180f);
            P(p, "Underground/Extinguisher", -6.88f, 1.0f, 2.75f, 90f);

            // tubes on their rods, four rows
            for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) p.Put("Lamp_01", -4.8f + i * 4.4f, 4.5f, -6.6f + k * 4.4f, 0f);
            var tube = new Color(0.97f, 1f, 1.0f);
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < 4; k++)
                {
                    p.Lamp(new Vector3(-4.8f + i * 4.4f, 3.52f, -6.6f + k * 4.4f), new Vector2(2.9f, 0.2f), tube, 6f);
                    p.Lamp(new Vector3(-4.8f + i * 4.4f, 3.68f, -6.6f + k * 4.4f), new Vector2(2.9f, 0.2f), tube, 1.5f, Vector3.up);   // open strips: a share of it goes to the roof
                }

            p.Card("Sign delmar", Own("SignDelmar", "delmar_wall", Color.white, 0.2f, 0.5f), new Vector3(-0.75f, 2.2f, 8.97f), new Vector2(4.6f, 1.15f), 0f);
            var frame = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            p.Box("Frame", frame, new Vector3(3.4f, 2.1f, 8.98f), new Vector3(1.36f, 1.03f, 0.04f));
            p.Card("Sign labor", Own("SignLabor", "labor_board", Color.white, 0.25f), new Vector3(3.4f, 2.1f, 8.95f), new Vector2(1.3f, 0.975f), 0f);
            var yellow = Own("LineYellow", null, new Color(0.72f, 0.50f, 0.06f), 0.25f);
            p.Card("Line a", yellow, new Vector3(0.5f, 0.004f, 3f), new Vector2(14.6f, 0.11f), 0f, 90f);
            p.Card("Line b", yellow, new Vector3(0.5f, 0.004f, -3f), new Vector2(14.6f, 0.11f), 0f, 90f);

            var lot = p.Card("Ground lot", Own("LotAsphalt", null, new Color(0.115f, 0.115f, 0.12f), 0.15f), new Vector3(-12.6f, -0.02f, 0f), new Vector2(10f, 60f), 0f, 90f);
            Light(lot, 0.2f);
            // (what comes in over the sill from the lamp outside; the lot itself takes it from r.outLamp)
            p.Lamp(new Vector3(-8.1f, 3.75f, 0f), new Vector2(0.3f, 0.5f), new Color(1f, 0.62f, 0.27f), 16f, new Vector3(-0.45f, -1f, 0f).normalized);

            p.tune = m =>
            {
                if (m.name == "Floor") { m.SetColor("_Color", new Color(0.86f, 0.85f, 0.82f)); m.SetFloat("_MirrorK", 0.6f); m.SetFloat("_MirrorBlur", 3.2f); m.SetFloat("_Gloss", 0.5f); m.SetFloat("_MetalOn", 0f); Wear(m, "floor_service", -7f, -9f, 18f, 18f); }
                // the pack's sheet steel is bare metal: it takes no light of its own and mirrored the dark roof in black dashes. Painted, as a shop's is.
                if (m.name.StartsWith("Ceiling_0")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.12f); m.SetFloat("_BumpScale", 0.5f); m.SetFloat("_Fill", 0.16f); }
                if (m.name.StartsWith("OutsideWall")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.28f); m.SetFloat("_Fill", 0.06f); m.SetColor("_Color", new Color(1.14f, 1.14f, 1.12f)); }
                if (m.name.StartsWith("Drawer") || m.name.StartsWith("Machine_") || m.name.StartsWith("Tirerack")) { m.SetFloat("_MetalOn", 0.25f); m.SetFloat("_Gloss", 0.45f); m.SetFloat("_Fill", 0.05f); }
                if (m.name == "Machine_01") m.SetColor("_Color", new Color(1.7f, 1.75f, 1.9f));
                if (m.name.StartsWith("GarageDoor")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.35f); }
                if (m.name.StartsWith("Tube_1M")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.4f); m.SetColor("_Color", new Color(0.82f, 0.84f, 0.85f)); m.SetFloat("_Fill", 0.14f); }
                if (m.name == "RoofSteel") m.SetFloat("_Fill", 0.16f);
                if (m.name == "LotAsphalt") m.SetFloat("_Outside", 1f);
                if (m.name.StartsWith("Lamp_01")) { m.SetVector("_EmitColor", new Vector4(2.0f, 2.15f, 1.94f, 1f)); m.SetFloat("_EmitDown", 1f); }
            };
        }

        // ------------------------------------------------------------------
        //  UNDER THE CITY: where they meet at night
        // ------------------------------------------------------------------

        static void Garage(Plan p)
        {
            var r = p.room;
            r.boxMin = new Vector3(-14f, 0f, -11f); r.boxMax = new Vector3(16f, 3.4f, 19f);
            r.eye = new Vector3(0f, 1.1f, 0f); r.ceiling = 3.4f;
            r.camYaw = -35f; r.camPitch = 5.0f; r.fov = 32f; r.camBack = 8.6f; r.lookUp = 0.16f;
            r.wins = null; r.lampsByDay = 1f; r.expose = 0.58f; p.leaveOut = true;
            p.Shell(new Vector3(-14.02f, -0.05f, -11.02f), new Vector3(16.02f, 3.42f, 19.02f));

            p.Card("Floor slab", FromPack("Underground/Materials/Floor"), new Vector3(1f, 0f, 4f), new Vector2(30f, 30f), 0f, 90f, new Vector2(6f, 6f));
            for (int i = 0; i < 6; i++) for (int k = 0; k < 6; k++) p.Put("Ceiling", -14f + i * 5f, 3.4f, -11f + k * 5f, 0f);
            // the walls all round
            P(p, "Wall_02", -14f, 0f, 9f, 180f, 1f, 0.68f, 1f);
            P(p, "Wall_02", -14f, 0f, -1f, 180f, 1f, 0.68f, 1f);
            P(p, "Wall_02", -14f, 0f, -11f, 180f, 1f, 0.68f, 1f);
            P(p, "Wall_02", -14f, 0f, 19f, 270f, 1f, 0.68f, 1f);
            P(p, "Wall_02", -4f, 0f, 19f, 270f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 6f, 0f, 19f, 270f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 16f, 0f, 19f, 0f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 16f, 0f, 9f, 0f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 16f, 0f, -1f, 0f, 1f, 0.68f, 1f);
            P(p, "Wall_02", -4f, 0f, -11f, 90f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 6f, 0f, -11f, 90f, 1f, 0.68f, 1f);
            P(p, "Wall_02", 16f, 0f, -11f, 90f, 1f, 0.68f, 1f);
            // columns and beams, 8.2 metres apart, two rows (the near one stands behind the camera: at 12 metres it cut into the left edge)
            for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++) p.Put("Pillar_04", -7.5f + i * 8.2f, 0f, -6.9f + k * 14.6f, 0f, 1f, new Vector3(1f, 0.68f, 1f), 0f, 0f);
            for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++) p.Put("Pillar_05", -7.5f + i * 8.2f, 0f, -6.9f + k * 14.6f, 0f, 1f, new Vector3(0.9f, 0.68f, 1f), 0f, 0f);
            // pipes under the slab
            for (int i = 0; i < 9; i++) for (int k = 0; k < 1; k++) p.Put("Pipe_01_3m", -11f + i * 3f, 3.05f, 9.6f + k * 1f, 0f);
            for (int i = 0; i < 9; i++) for (int k = 0; k < 2; k++) p.Put("Pipe_02_3m_01", -11f + i * 3f, 3.1f, 10.15f + k * 0.4f, 0f);
            // the bays along the back, their stops and lines
            for (int i = 0; i < 9; i++) for (int k = 0; k < 1; k++) p.Put("Wheel_Stooper_01", -11.6f + i * 2.9f, 0f, 17.9f + k * 1f, 90f);
            var white = Own("LineWhite", null, new Color(0.62f, 0.62f, 0.58f), 0.2f);
            for (int i = 0; i < 10; i++) p.Card("Line bay", white, new Vector3(-13.05f + i * 2.9f, 0.004f, 16.1f), new Vector2(0.1f, 5.2f), 0f, 90f);
            P(p, "Door_01", -13.95f, 0f, 5.5f, 90f);
            P(p, "Extinguisher", -7.0f, 0f, 7.0f, 180f);
            // who else came: our own cars, backed into their bays or nose in
            Parked(p, "gtr_99", -8.7f, 15.9f, 1.5f);
            Parked(p, "civic_eg", -5.8f, 15.7f, 181f);
            Parked(p, "pony_coupe_96", 0f, 15.9f, -1f);

            // tubes: a row over each lane, one in seven dead
            var tube = new Color(0.94f, 1f, 0.93f);
            for (int i = 0; i < 5; i++)
                for (int k = 0; k < 4; k++)
                    Tubes(p, -10.6f + i * 5.6f, 3.4f, -8f + k * 7.2f, 2.44f, true, 0.16f, tube, 9f, 5f, (i * 4 + k) % 7 != 5);

            p.tune = m =>
            {
                if (m.name == "Floor") { m.SetColor("_Color", new Color(0.58f, 0.58f, 0.57f)); m.SetFloat("_MirrorK", 0.75f); m.SetFloat("_MirrorBlur", 2.6f); m.SetFloat("_Gloss", 0.62f); m.SetFloat("_MetalOn", 0f); Wear(m, "floor_garage", -14f, -11f, 30f, 30f); }
                if (m.name.StartsWith("Ceiling")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.12f); m.SetColor("_Color", new Color(1.25f, 1.25f, 1.22f)); m.SetFloat("_Fill", 0.10f); }
                if (m.name.StartsWith("Pillar") || m.name.StartsWith("Wall_02")) { m.SetFloat("_MetalOn", 0f); m.SetFloat("_Gloss", 0.18f); m.SetFloat("_Fill", 0.05f); }
                if (m.name == "Tube") m.SetVector("_EmitColor", new Vector4(2.0f, 2.2f, 1.86f, 1f));
            };
        }

        // ------------------------------------------------------------------
        //  HOME: his own two-car garage, seen from the drive with the door up
        // ------------------------------------------------------------------

        static void Home(Plan p)
        {
            var r = p.room;
            r.boxMin = new Vector3(-4.2f, 0f, -4.4f); r.boxMax = new Vector3(4.2f, 2.75f, 4.1f);
            r.eye = new Vector3(0f, 1.1f, 0f); r.ceiling = 2.75f;
            r.camYaw = -35f; r.camPitch = 5.5f; r.fov = 32f; r.camBack = 7.2f; r.lookUp = 0.16f;
            r.winN = Vector3.forward; r.winU = Vector3.right; r.winD = -4.45f;
            r.wins = new[] { new Vector4(-3.9f, 0f, 3.9f, 2.3f) };
            r.lampsByDay = 0.5f; r.expose = 1.55f; r.dayGain = 2.25f; r.carGain = 1.05f; r.carDay = 0.3f;   // (white walls and two tubes: the room is bright, the car is not burnt out)
            // the houses across from him stand in the door; a bulb over it outside
            r.streetTurn = -27f; r.outLamp = new Vector4(0f, 2.65f, -4.95f, 4.5f);
            r.outLampCol = new Color(1f, 0.80f, 0.55f); r.outGround = new Color(0.54f, 0.53f, 0.505f, 0f); r.outGroundY = -0.03f;
            p.Shell(new Vector3(-4.36f, -0.06f, -4.62f), new Vector3(4.36f, 2.765f, 4.26f), "-z");

            p.repaint["Wall_INT"] = "wall_int";
            p.Card("Floor slab", FromPack("Underground/Materials/Floor"), new Vector3(0f, 0f, -0.15f), new Vector2(8.4f, 8.5f), 0f, 90f, new Vector2(1.68f, 1.7f));
            var paint = Own("CeilingPaint", null, new Color(0.80f, 0.79f, 0.76f), 0.1f);
            p.Card("Ceiling board", paint, new Vector3(0f, 2.75f, -0.15f), new Vector2(8.4f, 8.5f), 0f, -90f);
            // walls: the back, both sides, and the frame of the big door
            // (painted board, one piece a wall: the pack's wall panels met with a step in the light)
            var wall = Own("WallPaint", "wall_home", new Color(0.93f, 0.93f, 0.935f), 0.14f); var trimW = Own("TrimWhite", null, new Color(0.88f, 0.87f, 0.84f), 0.3f);
            // the back wall and its one window: the neighbour's trees in it, a deep sill, a sash bar
            var w0 = new Vector2(-3.28f, 1.34f); var w1 = new Vector2(-2.28f, 2.16f);
            Holed(p, "Wall back", wall, new Vector3(0f, 1.375f, 4.1f), new Vector2(8.4f, 2.75f), w0 - Vector2.up * 1.375f, w1 - Vector2.up * 1.375f);
            {
                Vector2 c = (w0 + w1) * 0.5f, s = w1 - w0;
                foreach (float e in new[] { -1f, 1f })
                {
                    p.Box("Window reveal", trimW, new Vector3(c.x + e * (s.x * 0.5f + 0.01f), c.y, 4.16f), new Vector3(0.02f, s.y, 0.12f)); p.Box("Window reveal", trimW, new Vector3(c.x, c.y + e * (s.y * 0.5f + 0.01f), 4.16f), new Vector3(s.x, 0.02f, 0.12f));
                    p.Box("Window trim", trimW, new Vector3(c.x + e * (s.x * 0.5f + 0.045f), c.y, 4.088f), new Vector3(0.09f, s.y + 0.18f, 0.024f));
                    p.Box("Window sash", trimW, new Vector3(c.x + e * (s.x * 0.5f - 0.02f), c.y, 4.17f), new Vector3(0.04f, s.y, 0.03f)); p.Box("Window sash", trimW, new Vector3(c.x, c.y + e * (s.y * 0.5f - 0.02f), 4.17f), new Vector3(s.x, 0.04f, 0.03f));
                }
                p.Box("Window trim", trimW, new Vector3(c.x, w1.y + 0.045f, 4.088f), new Vector3(s.x, 0.09f, 0.024f)); p.Box("Window sill", trimW, new Vector3(c.x, w0.y - 0.015f, 4.055f), new Vector3(s.x + 0.24f, 0.03f, 0.13f));
                p.Box("Window sash", trimW, new Vector3(c.x, c.y, 4.165f), new Vector3(s.x, 0.035f, 0.035f)); p.Box("Window sash", trimW, new Vector3(c.x, c.y, 4.17f), new Vector3(0.018f, s.y, 0.02f));
                p.Lamp(new Vector3(c.x, c.y, 4.07f), s - Vector2.one * 0.08f, new Color(0.90f, 0.96f, 1f), 3.2f, Vector3.back); p.dayLamps.Add(p.lamps[p.lamps.Count - 1]);
            }
            // what stands behind that window (the street's picture is taken for the big door and far too coarse for a pane): his fence, a house, pines;
            // by night it is dark but for one window upstairs across the way
            {
                var yard = Own("YardHome", "yard_home", new Color(0.50f, 0.50f, 0.52f), 0f); yard.SetTexture("_EmitTex", OwnPicture("yard_home_lit", false)); yard.SetVector("_EmitColor", new Vector4(0.5f, 0.5f, 0.5f, 2f));   // (2: only after dark)
                Light(p.Card("Yard", yard, new Vector3(-4.9f, 1.95f, 7.1f), new Vector2(5f, 3.4f), 0f), 0.1f);
            }
            p.Card("Wall left", wall, new Vector3(-4.2f, 1.375f, -0.15f), new Vector2(8.5f, 2.75f), -90f, 0f, new Vector2(-1f, 1f));   // (turned round: the back wall's scuffs do not come again beside it)
            p.Card("Wall right", wall, new Vector3(4.2f, 1.375f, -0.15f), new Vector2(8.5f, 2.75f), 90f);
            foreach (var (y, h) in new[] { (0.055f, 0.11f), (2.715f, 0.07f) })
            {
                p.Box("Trim", trimW, new Vector3(0f, y, 4.09f), new Vector3(8.4f, h, 0.025f));
                p.Box("Trim", trimW, new Vector3(-4.19f, y, -0.15f), new Vector3(0.025f, h, 8.5f)); p.Box("Trim", trimW, new Vector3(4.19f, y, -0.15f), new Vector3(0.025f, h, 8.5f));
            }
            p.Box("Header", paint, new Vector3(0f, 2.55f, -4.5f), new Vector3(8.8f, 0.5f, 0.2f));
            p.Box("Jamb a", paint, new Vector3(-4.1f, 1.2f, -4.5f), new Vector3(0.4f, 2.4f, 0.2f));
            p.Box("Jamb b", paint, new Vector3(4.1f, 1.2f, -4.5f), new Vector3(0.4f, 2.4f, 0.2f));
            // along the back wall: the bench end, the drawers, tires; shelves on the left
            P(p, "Drawer_01", -2.55f, 0f, 4.05f, 180f);
            Bench(p, -0.65f, 3.74f, 2.3f);
            Jack(p, 1.36f, 3.42f); Stand(p, 0.70f, 3.60f, 12f); Stand(p, 1.76f, 3.52f, -20f);   // (his tires have their rack; here stands what he lifts the car with. tools/env-rooms-floors.py paints where they touch the floor: move both)
            P(p, "Tirerack_01", -4.13f, 0f, 3.06f, 180f, 0.8f, 0.8f, 0.8f);   // (clear of the freezer and of the shelf over it)
            P(p, "Tirerack_02", 4.15f, 0f, 0.6f, 0f, 1f, 0.85f, 1f);
            P(p, "Props__03", 3.66f, 0f, 3.6f, 180f, 0.9f, 0.9f, 0.9f);
            // the water heater in the corner: the tank, its jacket's seams, the draft hood and flue, the two pipes
            var enamel = Own("Enamel", null, new Color(0.66f, 0.65f, 0.61f), 0.42f); var tin = Own("Tin", null, new Color(0.36f, 0.37f, 0.38f), 0.5f); var copper = Own("Copper", null, new Color(0.42f, 0.20f, 0.10f), 0.45f);
            Cyl(p, "Heater foot", tin, new Vector3(-3.76f, 0f, 3.64f), 0.25f, 0.08f); Cyl(p, "Heater", enamel, new Vector3(-3.76f, 0.08f, 3.64f), 0.27f, 1.44f);
            foreach (float y in new[] { 0.10f, 0.52f, 1.50f }) Cyl(p, "Heater band", tin, new Vector3(-3.76f, y, 3.64f), 0.274f, 0.012f);
            Cyl(p, "Heater hood", tin, new Vector3(-3.76f, 1.55f, 3.64f), 0.11f, 0.07f); Cyl(p, "Flue", tin, new Vector3(-3.76f, 1.60f, 3.64f), 0.052f, 1.15f);
            foreach (float x in new[] { -3.90f, -3.62f }) Cyl(p, "Pipe", copper, new Vector3(x, 1.50f, 3.72f), 0.012f, 1.25f);
            p.Box("Heater label", Own("LabelYellow", null, new Color(0.70f, 0.52f, 0.10f), 0.2f), new Vector3(-3.66f, 0.98f, 3.385f), new Vector3(0.12f, 0.16f, 0.012f), -22f);
            // the chest freezer, a plank over it with what the house does not want to see till next winter
            p.Box("Freezer", enamel, new Vector3(-3.84f, 0.44f, -0.35f), new Vector3(0.66f, 0.82f, 1.22f)); p.Box("Freezer lid", enamel, new Vector3(-3.83f, 0.885f, -0.35f), new Vector3(0.70f, 0.06f, 1.26f));
            p.Box("Freezer gap", tin, new Vector3(-3.84f, 0.852f, -0.35f), new Vector3(0.665f, 0.012f, 1.225f)); p.Box("Freezer handle", tin, new Vector3(-3.475f, 0.885f, -0.35f), new Vector3(0.02f, 0.03f, 0.22f));
            var plank = Own("BenchWood", null, new Color(0.27f, 0.185f, 0.11f), 0.18f); var xmas = Own("CartonXmas", "carton_xmas", Color.white, 0.08f); var card = Own("Carton", null, new Color(0.36f, 0.26f, 0.16f), 0.08f);
            p.Box("Shelf", plank, new Vector3(-4.0f, 1.72f, -0.30f), new Vector3(0.38f, 0.035f, 2.3f));
            foreach (float z in new[] { -1.25f, -0.30f, 0.65f }) { p.Box("Bracket", tin, new Vector3(-4.02f, 1.695f, z), new Vector3(0.30f, 0.015f, 0.03f)); p.Box("Bracket", tin, new Vector3(-4.18f, 1.60f, z), new Vector3(0.015f, 0.20f, 0.03f)); }
            // (a cube's side toward the room carries the word the right way round)
            p.Box("Carton", xmas, new Vector3(-3.99f, 1.90f, -0.92f), new Vector3(0.46f, 0.33f, 0.34f), 84f); p.Box("Carton", xmas, new Vector3(-4.0f, 1.88f, -0.36f), new Vector3(0.42f, 0.29f, 0.32f), 93f);
            p.Box("Carton", card, new Vector3(-4.0f, 1.85f, 0.14f), new Vector3(0.30f, 0.22f, 0.40f), 4f);
            var can = Own("BottleWhite", null, new Color(0.62f, 0.62f, 0.58f), 0.3f);
            for (int i = 0; i < 3; i++) Cyl(p, "Paint can", i == 1 ? tin : can, new Vector3(-4.0f, 1.738f, 0.46f + i * 0.17f), 0.078f, 0.18f);
            // the rack on the right is two tubes a shelf: boards on it, and what a garage keeps
            foreach (float y in new[] { 0.870f, 1.597f }) p.Box("Rack board", plank, new Vector3(3.83f, y + 0.009f, 1.84f), new Vector3(0.62f, 0.018f, 2.34f));
            p.Box("Carton", card, new Vector3(3.80f, 1.043f, 1.12f), new Vector3(0.44f, 0.31f, 0.42f), 6f); p.Box("Carton", card, new Vector3(3.84f, 1.003f, 1.74f), new Vector3(0.40f, 0.23f, 0.56f), -4f);
            p.Box("Carton", card, new Vector3(3.82f, 1.785f, 1.30f), new Vector3(0.46f, 0.34f, 0.60f), -3f); p.Box("Carton", xmas, new Vector3(3.83f, 1.760f, 2.62f), new Vector3(0.42f, 0.29f, 0.32f), 93f);
            for (int i = 0; i < 3; i++) Cyl(p, "Paint can", i == 1 ? tin : can, new Vector3(3.72f, 0.888f, 2.28f + i * 0.19f), 0.078f, 0.18f);
            // the stepladder on its hooks, over the tire rack
            var alu = Own("LadderYellow", null, new Color(0.62f, 0.44f, 0.07f), 0.3f);
            foreach (float y in new[] { 2.25f, 2.59f }) p.Box("Ladder rail", alu, new Vector3(-4.165f, y, 1.95f), new Vector3(0.03f, 0.07f, 1.75f));
            for (int i = 0; i < 6; i++) p.Box("Ladder step", tin, new Vector3(-4.16f, 2.42f, 1.22f + i * 0.29f), new Vector3(0.05f, 0.30f, 0.05f));
            // the door into the house, a step under it
            p.Box("House door frame", trimW, new Vector3(2.55f, 1.17f, 4.085f), new Vector3(1.02f, 2.14f, 0.035f)); p.Card("House door", Own("HouseDoor", "door_home", Color.white, 0.35f), new Vector3(2.55f, 1.165f, 4.062f), new Vector2(0.86f, 2.03f), 0f);
            Cyl(p, "Knob", Own("Brass", null, new Color(0.45f, 0.31f, 0.10f), 0.6f), new Vector3(2.90f, 1.10f, 4.06f), 0.032f, 0.06f, Vector3.back);
            p.Box("House step", Own("StepConcrete", null, new Color(0.34f, 0.335f, 0.32f), 0.15f), new Vector3(2.55f, 0.075f, 3.86f), new Vector3(1.2f, 0.15f, 0.46f));
            // a socket by the bench, the switch by the door into the house, the opener of the big door on its rail
            {
                var plate = Own("PlateIvory", null, new Color(0.70f, 0.66f, 0.55f), 0.45f); var slot = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f); var shell = Own("OpenerGrey", null, new Color(0.52f, 0.52f, 0.50f), 0.3f);
                p.Box("Socket", plate, new Vector3(1.03f, 0.42f, 4.096f), new Vector3(0.075f, 0.118f, 0.010f));
                foreach (float y in new[] { 0.395f, 0.445f }) p.Box("Socket face", slot, new Vector3(1.03f, y, 4.0895f), new Vector3(0.030f, 0.024f, 0.004f));
                p.Box("Switch", plate, new Vector3(1.90f, 1.20f, 4.096f), new Vector3(0.075f, 0.118f, 0.010f)); p.Box("Switch lever", plate, new Vector3(1.90f, 1.207f, 4.085f), new Vector3(0.010f, 0.026f, 0.016f));
                const float Z = 0.62f;
                p.Box("Opener", shell, new Vector3(0f, 2.475f, Z), new Vector3(0.30f, 0.17f, 0.42f)); p.Box("Opener lens", Own("LampWhite", null, new Color(0.88f, 0.88f, 0.86f), 0.3f), new Vector3(0f, 2.475f, Z - 0.225f), new Vector3(0.24f, 0.13f, 0.03f));
                p.Box("Opener rail", tin, new Vector3(0f, 2.545f, (Z - 0.21f - 4.38f) * 0.5f), new Vector3(0.035f, 0.045f, Z - 0.21f + 4.38f));
                foreach (float x in new[] { -0.13f, 0.13f }) p.Box("Opener strap", tin, new Vector3(x, 2.655f, Z + 0.05f), new Vector3(0.025f, 0.19f, 0.004f));
            }
            // where the breakers are
            p.Box("Breaker box", tin, new Vector3(-4.17f, 1.27f, 0.66f), new Vector3(0.06f, 0.56f, 0.36f));
            // two shop lights over the car, a third over the bench
            var tube = new Color(0.99f, 1f, 0.945f);
            foreach (float x in new[] { -1.8f, 1.8f }) Tubes(p, x, 2.75f, 0.2f, 2.44f, false, 0.10f, tube, 9f, 6f);
            Tubes(p, -0.65f, 2.75f, 3.20f, 1.22f, true, 0.10f, tube, 8f, 2.8f);   // (less to its sides: the wall is near)
            var frame = Own("Frame", null, new Color(0.10f, 0.10f, 0.11f), 0.4f);
            p.Box("Pegboard back", frame, new Vector3(-0.65f, 1.80f, 4.08f), new Vector3(2.44f, 1.24f, 0.02f));
            p.Card("Sign pegboard", Own("PegboardHome", "pegboard_home", Color.white, 0.15f), new Vector3(-0.65f, 1.80f, 4.06f), new Vector2(2.4f, 1.2f), 0f);

            var drive = p.Card("Ground drive", Own("DrivePaved", null, new Color(0.36f, 0.355f, 0.34f), 0.12f), new Vector3(0f, -0.03f, -14.4f), new Vector2(16f, 20f), 0f, 90f);
            Light(drive, 0.1f);

            p.tune = m =>
            {
                if (m.name == "Floor") { m.SetColor("_Color", new Color(0.66f, 0.65f, 0.62f)); m.SetFloat("_MirrorK", 0.45f); m.SetFloat("_MirrorBlur", 3.8f); m.SetFloat("_Gloss", 0.38f); m.SetFloat("_MetalOn", 0f); Wear(m, "floor_home", -4.2f, -4.4f, 8.4f, 8.5f); }
                if (m.name == "CeilingPaint") m.SetFloat("_Fill", 0.14f);
                if (m.name == "DrivePaved") m.SetFloat("_Outside", 1f);
                if (m.name == "Tube") m.SetVector("_EmitColor", new Vector4(2.05f, 2.15f, 1.84f, 1f));
            };
        }
    }
}

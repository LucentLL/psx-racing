using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// THE GARAGE'S OWN THINGS, AS THINGS (life148; the coordinator, 2026-12-28: "a box prop beside the garage door wears a scrambled
    /// mosaic texture"). The room's fridge, the boxes his parts come in and the tools on the wall were plain cubes, and a cube shows
    /// the whole picture on every side: the fridge the kitchen fridge's cutting sheet, the boxes the sheet of a store room, the tools
    /// a roller shutter. Here they are built like the hoist (<see cref="HoistLook.Shape"/>): each in its own paint, no sheet on it.
    /// Built where the room is filled, so the garage's own scene and the house on the street have them alike, and a scene baked
    /// before this does too.
    /// </summary>
    public sealed class GarageProps : MonoBehaviour
    {
        const int Paint = HoistLook.Paint, Steel = HoistLook.Steel, Black = HoistLook.Black, Plates = HoistLook.Plates;

        readonly List<Object> made = new List<Object>();
        readonly Dictionary<string, (Mesh mesh, Material[] mats)> kinds = new Dictionary<string, (Mesh, Material[])>();
        Material rig;

        /// <summary>The set of this room, its materials cut from the room's own paint.</summary>
        public static GarageProps Of(GameObject room, Material rig)
        {
            if (rig == null) return null;
            var g = room.GetComponent<GarageProps>();
            if (g == null) { g = room.AddComponent<GarageProps>(); g.rig = rig; }
            return g;
        }

        void OnDestroy() { foreach (var o in made) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); } }

        Material M(string name, Color c, Texture2D t = null)
        {
            var m = new Material(rig) { name = name, color = c, mainTexture = t };
            if (m.HasProperty("_Affine")) m.SetFloat("_Affine", 0f);
            PSXTexDecode.Stamp(m);
            made.Add(m);
            return m;
        }

        /// <summary>The seven materials a shape asks for: the paint as a face of it stands to the light, the metal, the black, the paper.</summary>
        Material[] Mats(string name, Color paint, Color metal, Color black, Color paper, bool bare = false)
        {
            var steel = bare ? null : Resources.Load<Texture2D>("Garage/hoist_steel");   // (bare: no metal on it, a box's tape)
            Color K(float k) => new Color(paint.r * k, paint.g * k, paint.b * k, 1f);
            return new[] { M(name, K(0.94f)), M(name + "Metal", metal, steel), M(name + "Black", black), M(name + "Paper", paper), M(name + "Shade", K(0.66f)), M(name + "Side", K(0.80f)), M(name + "Top", K(1.06f)) };
        }

        GameObject Put(string name, Transform parent, Vector3 at, Quaternion turn, (Mesh mesh, Material[] mats) kind)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn;
            go.layer = parent.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = kind.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = kind.mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        (Mesh, Material[]) Kind(string name, System.Action<HoistLook.Shape> build, System.Func<Material[]> mats)
        {
            if (kinds.TryGetValue(name, out var k)) return k;
            var b = new HoistLook.Shape { Name = name };
            build(b);
            var mesh = b.Done();
            made.Add(mesh);
            return kinds[name] = (mesh, mats());
        }

        // ---------------- the fridge ----------------

        /// <summary>The bar fridge by the door. The box it was stays as its body to walk against; what is seen is this. Its door looks
        /// at the car (+X: the wall is at its back).</summary>
        public void Fridge(Transform fridge)
        {
            var body = fridge != null ? fridge.Find("FridgeBody") : null;
            var was = body != null ? body.GetComponent<MeshRenderer>() : null;
            if (was == null || fridge.Find("FridgeLook") != null) return;
            was.enabled = false;
            var size = body.localScale;
            var go = Put("FridgeLook", fridge, body.localPosition - Vector3.up * (size.y * 0.5f), body.localRotation,
                Kind("Fridge", BuildFridge, () => Mats("Fridge", new Color(0.88f, 0.87f, 0.82f), new Color(0.80f, 0.80f, 0.79f), new Color(0.10f, 0.10f, 0.105f), new Color(0.93f, 0.90f, 0.70f))));
            go.transform.localScale = new Vector3(size.x / 0.58f, size.y / 0.88f, size.z / 0.58f);
        }

        static void BuildFridge(HoistLook.Shape b)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            b.Tube(Black, P(-0.02f, 0f, 0f), P(-0.02f, 0.06f, 0f), 0.47f, 0.54f, 0.004f);           // the foot, set back
            b.Tube(Paint, P(-0.035f, 0.05f, 0f), P(-0.035f, 0.858f, 0f), 0.51f, 0.576f, 0.010f);    // the cabinet
            b.Tube(Paint, P(-0.022f, 0.856f, 0f), P(-0.022f, 0.88f, 0f), 0.536f, 0.58f, 0.007f);    // its top
            b.Tube(Black, P(0.228f, 0.075f, 0f), P(0.228f, 0.845f, 0f), 0.022f, 0.552f, 0.002f);    // the seal, in the shadow of the door
            b.Tube(Paint, P(0.262f, 0.066f, 0f), P(0.262f, 0.852f, 0f), 0.052f, 0.578f, 0.013f);    // the door
            b.Tube(Black, P(0.262f, 0.852f, 0.245f), P(0.262f, 0.866f, 0.245f), 0.040f, 0.055f, 0.003f);   // the hinge's cap
            b.Tube(Black, P(0.262f, 0.052f, 0.245f), P(0.262f, 0.066f, 0.245f), 0.040f, 0.055f, 0.003f);
            // the handle: a bar on two feet, at the side away from the hinge
            b.Round(Steel, P(0.322f, 0.50f, -0.235f), P(0.322f, 0.775f, -0.235f), 0.0095f, 14, 0.003f);
            foreach (float y in new[] { 0.53f, 0.745f }) b.Round(Steel, P(0.284f, y, -0.235f), P(0.322f, y, -0.235f), 0.0075f, 10);
            // the maker's strip, no name on it; what is due, under a magnet
            b.Tube(Steel, P(0.2885f, 0.800f, -0.045f), P(0.2885f, 0.800f, 0.045f), 0.003f, 0.014f, 0.0008f);
            b.Plate(P(0.2890f, 0.600f, 0.075f), Vector3.back, new Vector3(0f, 0.9986f, 0.0523f), Vector3.right, 0.095f, 0.135f, new Rect(0f, 0f, 1f, 1f));
            foreach (float y in new[] { 0.622f, 0.604f, 0.586f, 0.568f }) b.Tube(Black, P(0.2893f, y, 0.045f), P(0.2893f, y, y < 0.58f ? 0.075f : 0.108f), 0.0006f, 0.0035f, 0.0001f);
            b.Round(Black, P(0.288f, 0.655f, 0.078f), P(0.294f, 0.655f, 0.078f), 0.012f, 16, 0.002f);
        }

        // ---------------- the floor ----------------

        /// <summary>
        /// THE FLOOR UP TO THE WALL (the coordinator, 12-29: "a light blue strip between floor and wall"). The house's concrete ends 42 cm
        /// short of the wall on the shelves' side, all the way from the big door to the small one, and the yard's grass lay there. The
        /// rest of the slab is poured here: from its edge to the wall, at its height, in its concrete, the picture running on.
        /// (LifePc148.FloorGaps looks at the floor of the whole room, wall to wall.)
        /// </summary>
        public void Floor(Transform corner)
        {
            if (corner == null || corner.Find("GarageFloor") != null) return;
            // this house's slab, not the neighbours': the one that lies in the middle of this room
            MeshRenderer slab = null;
            Vector3 middle = corner.TransformPoint(new Vector3(-1.4f, -0.04f, -1.1f));
            for (var t = corner.parent; t != null && slab == null; t = t.parent)
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                    if (r.name == "ConcreteBare" && Near(r.bounds, middle)) { slab = r; break; }
            if (slab == null || slab.sharedMaterial == null) return;

            const float Edge = -1.8137f, Wall = -1.37f, Door = -5.325f, Back = 4.557f, Top = 0.0112f;
            const int Rows = 10;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= Rows; i++)
            {
                float z = Mathf.Lerp(Door, Back, i / (float)Rows);
                // (the first point lies under the old slab, so that the two never part by a hair)
                foreach (var (x, y) in new[] { (Edge - 0.05f, Top - 0.005f), (Edge, Top), (Wall, Top) })
                {
                    v.Add(new Vector3(x, y, z));
                    uv.Add(new Vector2(0.9943f + (x + 1.898f) * 0.28867f, 1.6140f + (z - 4.557f) * 0.29033f));
                }
                if (i == 0) continue;
                for (int k = 0; k < 2; k++)
                {
                    int a = (i - 1) * 3 + k, b = i * 3 + k;
                    tri.Add(a); tri.Add(b); tri.Add(b + 1); tri.Add(a); tri.Add(b + 1); tri.Add(a + 1);
                }
            }
            var mesh = new Mesh { name = "GarageFloor" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            var up = new Vector3[v.Count]; for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
            mesh.normals = up; mesh.RecalculateTangents(); mesh.RecalculateBounds();
            made.Add(mesh);

            var go = new GameObject("GarageFloor") { layer = slab.gameObject.layer };
            go.transform.SetParent(corner, false);
            // from the corner back to the room's own zero, in which the numbers above are
            go.transform.localPosition = new Vector3(-4.81f, -0.05f, -1.09f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = slab.sharedMaterial;
            mr.shadowCastingMode = slab.shadowCastingMode;
            mr.receiveShadows = slab.receiveShadows;
            mr.lightProbeUsage = slab.lightProbeUsage;
        }

        static bool Near(Bounds b, Vector3 p) { b.Expand(0.3f); return b.Contains(p); }

        // ---------------- the boxes his parts come in ----------------

        static (float w, float h, float d) CartonSize(int i) => (i % 3) switch { 0 => (0.42f, 0.30f, 0.36f), 1 => (0.36f, 0.24f, 0.33f), _ => (0.40f, 0.19f, 0.34f) };

        /// <summary>The boxes, stacked on the bare wall behind the shelf, short of the small door: three beside each other, four high,
        /// the label into the room. (They stood in a row across the room, through the wall and under the car, the next row in the air
        /// above it. Under the hoses, beside the car, a solid stack left 27 cm to pass: LifePc148.RoomWay walks the room.)</summary>
        public const int Cartons = 12;
        /// <summary>Where the PARTS RACK prompt hangs, from the same corner: before the boxes and the shelf. (It hung under the hoses,
        /// half a meter from the workbench's.)</summary>
        public static readonly Vector3 RackAim = new Vector3(-2.71f, 0.85f, -3.19f);
        public void Stack(Transform corner, int count)
        {
            // the stack's own place, from the corner the room was built with: +X to the wall, +Z to the small door
            const float Wall = 0f, First = 0f, Step = 0.47f, Floor = -0.04f;
            if (count <= 0) return;
            var place = new GameObject("CratePlace") { layer = corner.gameObject.layer }.transform;
            place.SetParent(corner, false);
            place.localPosition = new Vector3(-3.20f, 0f, -3.44f);
            place.localRotation = Quaternion.Euler(0f, 180f, 0f);
            corner = place;
            var top = new float[3];
            for (int i = 0; i < Mathf.Min(count, Cartons); i++)
            {
                int col = i % 3, kind = (col + i / 3) % 3;
                float off = ((i * 7) % 5 - 2) * 0.008f;   // (stacked by hand)
                Carton(corner, new Vector3(Wall - Mathf.Abs(off), Floor + top[col], First + col * Step + off), Quaternion.Euler(0f, -90f + ((i * 5) % 7 - 3) * 1.3f, 0f), kind);
                top[col] += CartonSize(kind).h + 0.0015f;
            }
            // Solid as one block, or he walks through them. Not in the way of a look (Ignore Raycast): a hook behind them keeps
            // its prompt (FootInteractor.sightBlockers).
            int wide = Mathf.Min(3, count);
            var solid = new GameObject("CrateSolid") { layer = 2 };
            solid.transform.SetParent(corner, false);
            var box = solid.AddComponent<BoxCollider>();
            box.size = new Vector3(0.38f, Mathf.Max(top[0], top[1], top[2]), (wide - 1) * Step + 0.44f);
            box.center = new Vector3(Wall, Floor + box.size.y * 0.5f, First + (wide - 1) * Step * 0.5f);
        }

        /// <summary>One of the parts boxes: brown board, tape over the lid, a label. Three sizes. <paramref name="foot"/>: where it stands.</summary>
        GameObject Carton(Transform parent, Vector3 foot, Quaternion turn, int i)
        {
            var (w, h, d) = CartonSize(i);
            return Put("Crate", parent, foot, turn, Kind("Carton" + i % 3, b => BuildCarton(b, w, h, d),
                () => Mats("Carton", new Color(0.62f, 0.47f, 0.31f), new Color(0.72f, 0.61f, 0.42f), new Color(0.16f, 0.13f, 0.11f), new Color(0.90f, 0.90f, 0.87f), bare: true)));
        }

        static void BuildCarton(HoistLook.Shape b, float w, float h, float d)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            b.Tube(Paint, P(0f, 0f, 0f), P(0f, h, 0f), w, d, 0.003f);
            // the lid's two flaps meet under the tape, which runs over both ends
            foreach (float s in new[] { -1f, 1f }) b.Tube(Black, P(-w * 0.5f + 0.004f, h + 0.0002f, s * 0.0265f), P(w * 0.5f - 0.004f, h + 0.0002f, s * 0.0265f), 0.0012f, 0.0006f, 0.0001f);
            b.Tube(Steel, P(-w * 0.5f, h + 0.0006f, 0f), P(w * 0.5f, h + 0.0006f, 0f), 0.050f, 0.0012f, 0.0003f);
            foreach (float s in new[] { -1f, 1f }) b.Tube(Steel, P(s * (w * 0.5f + 0.0006f), h - 0.065f, 0f), P(s * (w * 0.5f + 0.0006f), h, 0f), 0.0012f, 0.050f, 0.0003f);
            // the label, on the side to the room and on one end
            float z = d * 0.5f, ly = h * 0.52f;
            b.Plate(P(w * 0.18f, ly, z + 0.0007f), Vector3.left, Vector3.up, Vector3.forward, 0.115f, 0.075f, new Rect(0f, 0f, 1f, 1f));
            for (int k = 0; k < 4; k++)
                b.Tube(Black, P(w * 0.18f - 0.046f, ly + 0.022f - k * 0.014f, z + 0.0010f), P(w * 0.18f + (k == 3 ? 0.005f : 0.046f), ly + 0.022f - k * 0.014f, z + 0.0010f), 0.0005f, k == 0 ? 0.007f : 0.003f, 0.0001f);
        }

        // ---------------- the tools he has bought ----------------

        /// <summary>A tool he owns, in its place on the rack - the cases on the top shelf, the lamp by its hook on the shelf's edge -
        /// or null: the jack and the lift stand in the room themselves. (They hung in the air before the bins.)</summary>
        public GameObject Tool(string id, Transform board)
        {
            // the board's own axes: +X along the rack to the back of the garage, +Z out to the car
            const float Shelf = 0.07f, Deep = -0.60f;
            if (id == LifeSim.Toolbox.Impact) return Put("Tool_" + id, board, new Vector3(-0.16f, Shelf + 0.135f, Deep), Quaternion.Euler(0f, 5f, 0f), Kind("ImpactCase", b => BuildCase(b, 0.36f, 0.27f, 0.095f), () => Mats("ImpactCase", new Color(0.66f, 0.13f, 0.10f), new Color(0.72f, 0.72f, 0.72f), new Color(0.09f, 0.09f, 0.095f), new Color(0.86f, 0.86f, 0.84f))));
            if (id == LifeSim.Toolbox.Scope) return Put("Tool_" + id, board, new Vector3(-0.63f, Shelf + 0.105f, Deep), Quaternion.Euler(0f, -7f, 0f), Kind("ScopeCase", b => BuildCase(b, 0.31f, 0.21f, 0.080f), () => Mats("ScopeCase", new Color(0.20f, 0.21f, 0.23f), new Color(0.72f, 0.72f, 0.72f), new Color(0.07f, 0.07f, 0.075f), new Color(0.88f, 0.80f, 0.32f))));
            if (id == LifeSim.Toolbox.Lamp) return Put("Tool_" + id, board, new Vector3(0.59f, Shelf - 0.222f, -0.385f), Quaternion.identity, Kind("WorkLamp", BuildLamp, () => Mats("WorkLamp", new Color(0.92f, 0.44f, 0.10f), new Color(0.80f, 0.80f, 0.79f), new Color(0.09f, 0.09f, 0.095f), new Color(0.96f, 0.95f, 0.88f))));
            return null;
        }

        /// <summary>A blow-molded case: two halves and the line between them, a handle, two latches, a plain label.</summary>
        static void BuildCase(HoistLook.Shape b, float w, float h, float d)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            float half = d * 0.5f - 0.0025f;
            b.Tube(Paint, P(-w * 0.5f, 0f, -half * 0.5f - 0.0025f), P(w * 0.5f, 0f, -half * 0.5f - 0.0025f), half, h, 0.010f);
            b.Tube(Paint, P(-w * 0.5f, 0f, half * 0.5f + 0.0025f), P(w * 0.5f, 0f, half * 0.5f + 0.0025f), half, h, 0.010f);
            b.Tube(Black, P(-w * 0.5f + 0.006f, 0f, 0f), P(w * 0.5f - 0.006f, 0f, 0f), 0.006f, h - 0.012f, 0.001f);
            b.Tube(Black, P(-0.055f, h * 0.5f + 0.030f, 0f), P(0.055f, h * 0.5f + 0.030f, 0f), 0.022f, 0.016f, 0.004f);
            foreach (float s in new[] { -1f, 1f })
            {
                b.Tube(Black, P(s * 0.050f, h * 0.5f - 0.004f, 0f), P(s * 0.050f, h * 0.5f + 0.032f, 0f), 0.014f, 0.020f, 0.003f);
                b.Tube(Steel, P(s * w * 0.32f, h * 0.5f - 0.045f, d * 0.5f + 0.002f), P(s * w * 0.32f, h * 0.5f + 0.003f, d * 0.5f + 0.002f), 0.026f, 0.005f, 0.0015f);
            }
            b.Tube(Paint, P(-w * 0.36f, -h * 0.06f, d * 0.5f + 0.001f), P(w * 0.36f, -h * 0.06f, d * 0.5f + 0.001f), 0.004f, h * 0.52f, 0.0015f);
            b.Plate(P(0f, -h * 0.06f, d * 0.5f + 0.0034f), Vector3.left, Vector3.up, Vector3.forward, w * 0.30f, h * 0.14f, new Rect(0f, 0f, 1f, 1f));
        }

        /// <summary>A trouble light: the hook it hangs by, the guard round its bulb, the grip, the cord in a coil.</summary>
        static void BuildLamp(HoistLook.Shape b)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            b.Ring(Steel, P(0f, 0.205f, 0f), Vector3.right, Vector3.up, 0.016f, 0.022f, 0.0025f, 14);
            b.Round(Black, P(0f, 0.160f, 0f), P(0f, 0.180f, 0f), 0.030f, 16, 0.004f);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f; var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                b.Along(Steel, new List<Vector3> { P(0f, 0.165f, 0f) + o * 0.028f, P(0f, 0.120f, 0f) + o * 0.044f, P(0f, 0.040f, 0f) + o * 0.044f, P(0f, 0.005f, 0f) + o * 0.026f }, _ => 0.0016f, 5);
            }
            foreach (float y in new[] { 0.120f, 0.080f, 0.040f }) b.Ring(Steel, P(0f, y, 0f), Vector3.right, Vector3.forward, 0.044f, 0.044f, 0.0016f, 18);
            // (the bulb is the paper's white: a disc to each side of a cross)
            foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left }) b.Plate(P(0f, 0.080f, 0f), Vector3.Cross(Vector3.up, n), Vector3.up, n, 0.040f, 0.070f, new Rect(0f, 0f, 1f, 1f));
            b.Round(Paint, P(0f, -0.130f, 0f), P(0f, 0.010f, 0f), 0.021f, 16, 0.005f);
            for (int k = 0; k < 3; k++) b.Ring(Paint, P(0f, -0.235f, 0.010f + k * 0.012f), Vector3.right, Vector3.up, 0.095f - k * 0.006f, 0.105f - k * 0.005f, 0.0048f, 26);
        }
    }
}

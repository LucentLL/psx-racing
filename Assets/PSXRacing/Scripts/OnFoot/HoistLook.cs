using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// THE ENGINE HOIST AS A MACHINE (LAB "hoistlook"; the coordinator, 2026-12-26: at arm's length it was a red post and a red plate
    /// with no picture). The scene's crane is eleven plain boxes in one color (GarageSceneBuilder.BuildEngineHoist); this puts a shop
    /// crane where they stand: square tubes with rounded edges in worn paint, a boom in two lengths with its pin, a ram, a pump
    /// handle, a chain of links, a hook, casters, and its plates. Same height, same reach, a hand's width further from the car, whose
    /// front wheel stood in its leg. What hangs on it: HoistLook.Engine.cs.
    /// Live: the boxes come back when the row is switched off. No scene is built again for it.
    /// And THE BLACK SURFACE beside the shelf: it is the frame of the door into the house, in the pack's dark wood, one centimetre a
    /// point; painted timber in its place, under a millimetre a point (tools/garage/frame_art.py). The front door wears the gas
    /// station's steel door (four packs name a picture "Door", one material scenery_Door_Door): the house's own black one, drawn anew (door_art.py).
    /// </summary>
    public sealed partial class HoistLook : MonoBehaviour
    {
        /// <summary>LAB row "hoistlook" (live).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_HOISTLOOK") != "0";

        readonly List<Renderer> boxes = new List<Renderer>();
        readonly List<Object> made = new List<Object>();
        readonly List<(Renderer r, Material[] was, Material[] now)> doors = new List<(Renderer, Material[], Material[])>();
        GameObject crane;
        bool tried;

        /// <summary>On the hoist of the garage this bay belongs to.</summary>
        public static void Find(Transform bay, Material rig)
        {
            var hoist = Of(bay);
            if (hoist == null || rig == null) return;
            var look = hoist.GetComponent<HoistLook>();
            if (look == null) look = hoist.gameObject.AddComponent<HoistLook>();
            look.rig = rig;
            // (with the room, not a frame after it)
            if (Application.isPlaying) { look.Dress(); look.Hang(true); }
        }

        /// <summary>The boxes' own material; none until the room is filled (its engine is made ready before: HoistLook.Engine.cs).</summary>
        Material rig;

        void Start() { if (rig != null) Dress(); Hang(); }
        void Update() { if (rig != null && (crane != null ? crane.activeSelf != On : On && !tried)) Dress(); Hang(); }
        void OnDestroy() { Drop(); foreach (var o in made) if (o != null) Destroy(o); }

        void Dress()
        {
            if (On && crane == null && !tried) { tried = true; Doors(); Build(); }
            if (crane == null) return;
            crane.SetActive(On);
            foreach (var r in boxes) if (r != null) r.enabled = !On;
            foreach (var d in doors) if (d.r != null) d.r.sharedMaterials = On ? d.now : d.was;
        }

        /// <summary>For the check: how many parts of the house wear the new door and the new frames.</summary>
        public string Wears = "";
        public readonly List<Renderer> NewDoors = new List<Renderer>(), NewFrames = new List<Renderer>();

        /// <summary>Every part of this house that wears the old door's picture, or the frames' wood.</summary>
        void Doors()
        {
            Texture2D door = Resources.Load<Texture2D>("Garage/house_door"), frame = Resources.Load<Texture2D>("Garage/house_frame");
            if (door == null || frame == null) { Wears = "the pictures are missing"; return; }
            // (the garage stands in a scene of its own and in the town, where the street's other houses hang beside it: this one's walls are round the hoist)
            for (var t = transform.parent; t != null && NewDoors.Count + NewFrames.Count == 0; t = t.parent) Doors(t, door, frame);
            Wears = NewDoors.Count + " doors, " + NewFrames.Count + " frames";
        }

        void Doors(Transform under, Texture2D door, Texture2D frame)
        {
            const float Far = 16f;
            var mast = transform.Find("HoistMast");   // (the hoist's own point is the lot's)
            Vector3 here = mast != null ? mast.position : transform.position;
            var copies = new Dictionary<Material, Material>();
            foreach (var r in under.GetComponentsInChildren<MeshRenderer>(true))
            {
                Vector3 off = r.bounds.center - here;
                if (off.x * off.x + off.z * off.z > Far * Far) continue;
                var was = r.sharedMaterials;
                Material[] now = null;
                for (int i = 0; i < was.Length; i++)
                {
                    var m = was[i];
                    if (m == null || !m.HasProperty("_MainTex") || m.mainTexture == null) continue;
                    string old = m.mainTexture.name;
                    if (old != "Door" && old != "Wood_06") continue;
                    (old == "Door" ? NewDoors : NewFrames).Add(r);
                    if (!copies.TryGetValue(m, out var c))
                    {
                        copies[m] = c = new Material(m) { name = old == "Door" ? "HouseDoor" : "HouseFrame", mainTexture = old == "Door" ? door : frame };
                        if (old != "Door") c.mainTextureScale = m.mainTextureScale * 3f;   // (a tile of 2.5 m was one of a third of that in life)
                        PSXTexDecode.Stamp(c);
                        made.Add(c);
                    }
                    now ??= (Material[])was.Clone();
                    now[i] = c;
                }
                if (now != null) doors.Add((r, was, now));
            }
        }

        // ---------------- the crane ----------------

        internal const int Paint = 0, Steel = 1, Black = 2, Plates = 3;

        void Build()
        {
            Transform mast = transform.Find("HoistMast"), chain = transform.Find("HoistChain");
            var paint = Resources.Load<Texture2D>("Garage/hoist_paint");
            var plates = Resources.Load<Texture2D>("Garage/hoist_plates");
            var steel = Resources.Load<Texture2D>("Garage/hoist_steel");
            if (mast == null || chain == null || paint == null || plates == null || steel == null) return;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Hoist", System.StringComparison.Ordinal)) boxes.Add(r);
            Vector3 foot = mast.localPosition; foot.y = 0f;
            Vector3 tip = chain.localPosition + Vector3.up * chain.localScale.y * 0.5f;
            float reach = foot.z - tip.z, hang = chain.localScale.y;
            crane = new GameObject("HoistCrane");
            crane.transform.SetParent(transform, false);
            crane.transform.localPosition = foot + Aside;
            crane.layer = mast.gameObject.layer;
            var b = new Shape();
            Crane(b, reach, tip.y, hang);
            var mesh = b.Done();
            made.Add(mesh);
            crane.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = crane.AddComponent<MeshRenderer>();
            var was = mast.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = was.shadowCastingMode;
            mr.receiveShadows = was.receiveShadows;
            Material M(string name, Texture2D t, Color c)
            {
                var m = new Material(rig) { name = name, color = c, mainTexture = t };
                if (m.HasProperty("_Affine")) m.SetFloat("_Affine", 0f);
                PSXTexDecode.Stamp(m);
                made.Add(m);
                return m;
            }
            // (a garage's light has no direction: how a face stands to the open door is in the mesh)
            Material Red(string name, float k) => M(name, paint, new Color(k, k, k));
            mr.sharedMaterials = new[]
            {
                Red("HoistPaint", 0.98f), M("HoistSteel", steel, new Color(0.86f, 0.86f, 0.85f)),
                M("HoistBlack", steel, new Color(0.17f, 0.17f, 0.18f)), M("HoistPlates", plates, Color.white),
                Red("HoistPaintShade", 0.62f), Red("HoistPaintSide", 0.80f), Red("HoistPaintTop", 1.14f),
            };
        }

        /// <summary>Metres from the mast's foot: x to the side, y up, and z along the boom (it points to -z in the room).</summary>
        static Vector3 P(float x, float y, float along) => new Vector3(x, y, -along);

        static void Crane(Shape b, float reach, float tipY, float hang)
        {
            const float MastTop = 1.86f, PinY = 1.875f, LegX = 0.215f;   // (its legs between the widest car there is and the shelf)
            // ---- the foot: a tube across, two legs with their pins, braces up to the mast, four casters ----
            b.Tube(Paint, P(-LegX - 0.05f, 0.11f, 0f), P(LegX + 0.05f, 0.11f, 0f), 0.075f, 0.075f, 0.010f);
            foreach (float s in new[] { -1f, 1f })
            {
                b.Tube(Paint, P(s * LegX, 0.105f, -0.055f), P(s * LegX, 0.105f, 1.27f), 0.060f, 0.070f, 0.009f, plug: true);
                b.Tube(Paint, P(s * (LegX - 0.03f), 0.13f, 0f), P(s * 0.03f, 0.62f, 0f), 0.036f, 0.036f, 0.006f);
                b.Round(Steel, P(s * LegX, 0.142f, 0.085f), P(s * LegX, 0.156f, 0.085f), 0.013f, 6);
                b.Round(Steel, P(s * LegX, 0.142f, -0.02f), P(s * LegX, 0.156f, -0.02f), 0.013f, 6);
                foreach (float z in new[] { 0.06f, 1.21f })
                {
                    b.Tube(Steel, P(s * LegX, 0.0665f, z - 0.034f), P(s * LegX, 0.0665f, z + 0.034f), 0.058f, 0.007f, 0.001f);
                    foreach (float e in new[] { -1f, 1f }) b.Tube(Steel, P(s * LegX + e * 0.022f, 0.066f, z + 0.004f), P(s * LegX + e * 0.022f, 0.022f, z + 0.012f), 0.004f, 0.030f, 0.0008f);
                    b.Round(Black, P(s * LegX - 0.016f, 0.031f, z + 0.012f), P(s * LegX + 0.016f, 0.031f, z + 0.012f), 0.031f, 18, 0.005f);
                    b.Round(Steel, P(s * LegX - 0.028f, 0.031f, z + 0.012f), P(s * LegX + 0.028f, 0.031f, z + 0.012f), 0.007f, 8);
                }
            }
            b.Tube(Steel, P(0f, 0.151f, -0.075f), P(0f, 0.151f, 0.075f), 0.15f, 0.008f, 0.001f);
            foreach (float x in new[] { -0.058f, 0.058f }) foreach (float z in new[] { -0.058f, 0.058f }) b.Round(Steel, P(x, 0.155f, z), P(x, 0.166f, z), 0.010f, 6);
            // ---- the mast, and the ears that carry the boom ----
            b.Tube(Paint, P(0f, 0.155f, 0f), P(0f, MastTop - 0.05f, 0f), 0.085f, 0.085f, 0.011f, plug: true);
            foreach (float s in new[] { -1f, 1f }) b.Tube(Paint, P(s * 0.0485f, MastTop - 0.20f, 0f), P(s * 0.0485f, MastTop + 0.055f, 0f), 0.010f, 0.080f, 0.002f);
            b.Round(Steel, P(-0.066f, PinY, 0f), P(0.066f, PinY, 0f), 0.013f, 10);
            foreach (float s in new[] { -1f, 1f }) b.Round(Steel, P(s * 0.054f, PinY, 0f), P(s * 0.063f, PinY, 0f), 0.022f, 6);
            // ---- the boom: an outer length, an inner one out to the hook, the pin that holds it ----
            float tilt = (PinY - (tipY + 0.012f)) / reach;
            Vector3 B(float along, float up = 0f, float x = 0f) => P(x, PinY - tilt * along + up, along);
            float joint = reach * 0.70f;
            b.Tube(Paint, B(-0.055f), B(joint), 0.080f, 0.086f, 0.010f, plug: true);
            b.Tube(Paint, B(joint - 0.05f), B(reach + 0.045f), 0.058f, 0.062f, 0.007f, plug: true);
            b.Tube(Steel, B(joint - 0.012f), B(joint + 0.004f), 0.086f, 0.092f, 0.010f);
            for (int i = 1; i <= 3; i++) foreach (float s in new[] { -1f, 1f }) b.Round(Black, B(joint + 0.07f * i, 0f, s * 0.0285f), B(joint + 0.07f * i, 0f, s * 0.0294f), 0.0085f, 10);
            b.Round(Steel, B(joint - 0.06f, 0f, -0.056f), B(joint - 0.06f, 0f, 0.056f), 0.008f, 8);
            b.Ring(Steel, B(joint - 0.06f, -0.018f, 0.054f), Vector3.right, Vector3.up, 0.018f, 0.018f, 0.0025f, 14);
            // ---- the ram: its body on the mast, the rod under the boom, the pump's handle ----
            Vector3 low = P(0f, 0.70f, 0.085f), high = B(reach * 0.43f, -0.062f), up1 = (high - low).normalized;
            float len = Vector3.Distance(low, high);
            b.Tube(Paint, P(-0.026f, 0.655f, 0.075f), P(-0.026f, 0.735f, 0.075f), 0.008f, 0.075f, 0.001f);
            b.Tube(Paint, P(0.026f, 0.655f, 0.075f), P(0.026f, 0.735f, 0.075f), 0.008f, 0.075f, 0.001f);
            b.Round(Steel, P(-0.038f, 0.70f, 0.085f), P(0.038f, 0.70f, 0.085f), 0.010f, 8);
            b.Round(Black, low + up1 * 0.03f, low + up1 * (len * 0.56f), 0.034f, 20, 0.004f);
            b.Round(Steel, low + up1 * (len * 0.56f), low + up1 * (len * 0.56f + 0.022f), 0.027f, 16, 0.003f);
            b.Round(Steel, low + up1 * (len * 0.56f), high, 0.0155f, 14);
            b.Round(Steel, high - new Vector3(0.036f, 0f, 0f), high + new Vector3(0.036f, 0f, 0f), 0.010f, 8);
            foreach (float s in new[] { -1f, 1f }) b.Tube(Paint, high + new Vector3(s * 0.026f, -0.022f, 0f), high + new Vector3(s * 0.026f, 0.040f, 0f), 0.007f, 0.050f, 0.001f);
            Vector3 pump = low + up1 * 0.10f + new Vector3(0.045f, 0f, 0f);
            b.Round(Steel, low + up1 * 0.10f, pump + new Vector3(0.012f, 0f, 0f), 0.014f, 10);
            b.Round(Steel, pump, pump + new Vector3(0.05f, 0.33f, -0.10f), 0.0085f, 10);
            b.Round(Black, pump + new Vector3(0.05f, 0.33f, -0.10f) * 0.72f, pump + new Vector3(0.05f, 0.33f, -0.10f) * 1.02f, 0.0125f, 12, 0.003f);
            // ---- the shackle at the tip, the chain, the hook ----
            Vector3 eye = B(reach);
            foreach (float s in new[] { -1f, 1f }) b.Tube(Steel, eye + new Vector3(s * 0.033f, 0.012f, 0f), eye + new Vector3(s * 0.033f, -0.052f, 0f), 0.005f, 0.030f, 0.001f);
            b.Round(Steel, eye + new Vector3(-0.042f, -0.043f, 0f), eye + new Vector3(0.042f, -0.043f, 0f), 0.007f, 8);
            float y = eye.y - 0.040f, hookTop = tipY - hang + 0.085f;
            const float Pitch = 0.030f;
            int links = Mathf.Max(2, Mathf.RoundToInt((y - hookTop) / Pitch));
            float pitch = (y - hookTop) / links;
            for (int i = 0; i < links; i++)
                b.Ring(Steel, new Vector3(eye.x, y - pitch * (i + 0.5f), eye.z), (i & 1) == 0 ? Vector3.right : Vector3.forward, Vector3.up, 0.0105f, pitch * 0.5f + 0.0065f, 0.0036f, 14);
            Hook(b, new Vector3(eye.x, hookTop, eye.z));
            // ---- its plates: on the boom's sides, and on the mast to both sides ----
            Rect wide = new Rect(0f, 0.5f, 0.75f, 0.5f), table = new Rect(0f, 0f, 0.75f, 0.5f), warn = new Rect(0.758f, 0f, 0.242f, 1f);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 n = Vector3.right * s, along = (B(1f) - B(0f)).normalized;
                Vector3 right = -Vector3.Cross(Vector3.up, n);
                if (Vector3.Dot(right, along) < 0f) along = -along;
                b.Plate(B(reach * 0.24f, 0f, s * 0.0408f), along, Vector3.Cross(n, along) * (Vector3.Cross(n, along).y < 0f ? -1f : 1f), n, 0.348f, 0.058f, wide);
                b.Plate(P(s * 0.0433f, 1.24f, 0f), right, Vector3.up, n, 0.058f, 0.060f, warn);
            }
            b.Plate(P(0f, 1.42f, -0.0433f), Vector3.left, Vector3.up, Vector3.forward, 0.060f, 0.062f, warn);
        }

        /// <summary>Where a ring lies in the hook (the crane's own metres; <see cref="Crane"/> and <see cref="Hook"/> put it there).</summary>
        static Vector3 Bowl(float reach, float tipY, float hang) => new Vector3(0f, tipY - hang + 0.085f - 0.075f - 0.028f + 0.0085f, -reach + 0.004f);

        static void Hook(Shape b, Vector3 top)
        {
            b.Ring(Steel, top + Vector3.down * 0.010f, Vector3.right, Vector3.up, 0.013f, 0.013f, 0.0050f, 14);
            var line = new List<Vector3> { top + new Vector3(0f, -0.022f, 0f), top + new Vector3(0f, -0.045f, 0f) };
            Vector3 mid = top + new Vector3(0f, -0.075f, 0.004f);
            for (int i = 0; i <= 12; i++)
            {
                float a = Mathf.Lerp(82f, -170f, i / 12f) * Mathf.Deg2Rad;
                line.Add(mid + new Vector3(0f, Mathf.Sin(a) * 0.028f, Mathf.Cos(a) * 0.026f));
            }
            b.Along(Steel, line, k => k > 0.9f ? 0.0055f : 0.0085f, 8);
        }

        /// <summary>The meshes of such a thing: tubes with cut edges, round bars, rings, lines and plates, a part of it for each material.</summary>
        internal sealed class Shape
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> t = new List<Vector2>();
            public string Name = "HoistCrane";
            readonly List<int>[] tris = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            float slide;

            /// <summary>From the open door and the ceiling.</summary>
            static readonly Vector3 Light = new Vector3(-0.35f, 0.80f, -0.48f).normalized;

            /// <summary>The paint of a face that stands so: shade, side, plain, top.</summary>
            static int Lit(int part, Vector3 o)
            {
                if (part != Paint) return part;
                float k = Vector3.Dot(o.normalized, Light);
                return k < -0.40f ? 4 : k < 0.20f ? 5 : k < 0.72f ? Paint : 6;
            }

            /// <summary>On bare metal: across, the light this way; along, the wear.</summary>
            static Vector2 Metal(Vector3 p, Vector3 o) => new Vector2(0.5f + 0.47f * Vector3.Dot(o.normalized, Light), (p.y + p.z * 0.71f + p.x * 0.37f) * 5f);

            void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td)
            {
                // (a, b over one end; d, c over the other; na at a and d, nb at b and c)
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                n.Add(na); n.Add(nb); n.Add(nb); n.Add(na);
                if (part == Steel || part == Black) { t.Add(Metal(a, na)); t.Add(Metal(b, nb)); t.Add(Metal(c, nb)); t.Add(Metal(d, na)); }
                else { t.Add(ta); t.Add(tb); t.Add(tc); t.Add(td); }
                part = Lit(part, na + nb);
                bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), na + nb) > 0f;
                if (front) tris[part].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else tris[part].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }

            static void Frame(Vector3 dir, out Vector3 side, out Vector3 up)
            {
                up = Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up;
                side = Vector3.Cross(up, dir).normalized;
                up = Vector3.Cross(dir, side).normalized;
            }

            /// <summary>A square tube from a to b, <paramref name="w"/> to the side and <paramref name="h"/> up (for an upright one: along the room), its edges cut.</summary>
            public void Tube(int part, Vector3 a, Vector3 b, float w, float h, float cut, bool plug = false)
            {
                Vector3 dir = (b - a).normalized;
                Frame(dir, out var side, out var up);
                float len = Vector3.Distance(a, b), hw = w * 0.5f, hh = h * 0.5f, from = slide;
                slide += 0.37f;
                var ring = new[]
                {
                    side * (hw - cut) + up * hh, side * -(hw - cut) + up * hh, side * -hw + up * (hh - cut), side * -hw - up * (hh - cut),
                    side * -(hw - cut) - up * hh, side * (hw - cut) - up * hh, side * hw - up * (hh - cut), side * hw + up * (hh - cut),
                };
                var face = new[] { up, -side, -up, side };
                float v0 = from, v1 = from + len / 0.5f;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 p = ring[k], q = ring[(k + 1) % 8];
                    bool flat = (k & 1) == 0;
                    Vector3 na = face[(k / 2) % 4], nb = flat ? na : face[(k / 2 + 1) % 4];
                    float u0 = flat ? 0.05f : 0.05f, u1 = flat ? 0.95f : 0.005f;
                    if (!flat) { Vector3 m = (p + q) * 0.5f; Quad(part, a + p, a + m, b + m, b + p, na, (na + nb).normalized, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                                 Quad(part, a + m, a + q, b + q, b + m, (na + nb).normalized, nb, new Vector2(u1, v0), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1)); continue; }
                    Quad(part, a + p, a + q, b + q, b + p, na, na, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                }
                Cap(part, a, ring, -dir, part == Paint);
                Cap(part, b, ring, dir, part == Paint);
                if (!plug) return;
                // (a tube's end: a black stopper in it)
                foreach (float s in new[] { -1f, 1f })
                {
                    var small = new Vector3[8];
                    for (int k = 0; k < 8; k++) small[k] = ring[k] - side * Mathf.Sign(Vector3.Dot(ring[k], side)) * 0.005f - up * Mathf.Sign(Vector3.Dot(ring[k], up)) * 0.005f;
                    Vector3 c = s < 0f ? a : b, o = dir * s;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = small[k], q = small[(k + 1) % 8], m = ((p + q) * 0.5f).normalized;
                        Quad(Black, c + p, c + q, c + q + o * 0.003f, c + p + o * 0.003f, m, m, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    }
                    Cap(Black, c + o * 0.003f, small, o, false);
                }
            }

            void Cap(int part, Vector3 c, Vector3[] ring, Vector3 o, bool worn)
            {
                int i = v.Count;
                foreach (var p in ring) { v.Add(c + p); n.Add(o); t.Add(worn ? new Vector2(0.5f + Vector3.Dot(p, Vector3.right + Vector3.forward) * 4f, 0.3f + p.y * 2f) : Metal(c + p, o)); }
                part = Lit(part, o);
                bool front = Vector3.Dot(Vector3.Cross(ring[1] - ring[0], ring[2] - ring[0]), o) > 0f;
                for (int k = 1; k + 1 < ring.Length; k++) tris[part].AddRange(front ? new[] { i, i + k, i + k + 1 } : new[] { i, i + k + 1, i + k });
            }

            /// <summary>The end of a turned part: the marks of the tool run round it.</summary>
            void Turned(int part, Vector3 c, Vector3[] ring, Vector3 o)
            {
                float u = 0.5f + 0.47f * Vector3.Dot(o, Light);
                bool front = Vector3.Dot(Vector3.Cross(ring[0], ring[1]), o) > 0f;
                for (int k = 0; k < ring.Length; k++)
                {
                    int i = v.Count;
                    Vector3 p = ring[k], q = ring[(k + 1) % ring.Length];
                    float a = u + 0.08f * Mathf.Cos(4f * Mathf.PI * k / ring.Length), b = u + 0.08f * Mathf.Cos(4f * Mathf.PI * (k + 1) / ring.Length);
                    v.Add(c); v.Add(c + p); v.Add(c + q);
                    n.Add(o); n.Add(o); n.Add(o);
                    t.Add(new Vector2((a + b) * 0.5f, 0f)); t.Add(new Vector2(a, p.magnitude * 5f)); t.Add(new Vector2(b, q.magnitude * 5f));
                    tris[part].AddRange(front ? new[] { i, i + 1, i + 2 } : new[] { i, i + 2, i + 1 });
                }
            }

            /// <summary>A round bar from a to b; with <paramref name="soft"/> its two rims are rounded off.</summary>
            public void Round(int part, Vector3 a, Vector3 b, float r, int seg, float soft = 0f, bool turned = false)
            {
                Vector3 dir = (b - a).normalized;
                Frame(dir, out var side, out var up);
                Vector3 O(int k) { float w = k * Mathf.PI * 2f / seg; return side * Mathf.Cos(w) + up * Mathf.Sin(w); }
                Vector3 a1 = a + dir * soft, b1 = b - dir * soft;
                float r1 = r - soft;
                bool nut = seg <= 6;
                var ringA = new Vector3[seg];
                for (int k = 0; k < seg; k++)
                {
                    Vector3 p = O(k), q = O(k + 1), m = nut ? (p + q).normalized : Vector3.zero;
                    Quad(part, a1 + p * r, a1 + q * r, b1 + q * r, b1 + p * r, nut ? m : p, nut ? m : q, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    if (soft > 0f)
                    {
                        Quad(part, a1 + p * r, a1 + q * r, a + q * r1, a + p * r1, (p - dir).normalized, (q - dir).normalized, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                        Quad(part, b1 + p * r, b1 + q * r, b + q * r1, b + p * r1, (p + dir).normalized, (q + dir).normalized, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    }
                    ringA[k] = p * r1;
                }
                if (turned) { Turned(part, a, ringA, -dir); Turned(part, b, ringA, dir); return; }
                Cap(part, a, ringA, -dir, false);
                Cap(part, b, ringA, dir, false);
            }

            /// <summary>A bent bar along a line.</summary>
            public void Along(int part, List<Vector3> line, System.Func<float, float> r, int seg, bool closed = false)
            {
                int c = line.Count;
                var rings = new Vector3[c][];
                Vector3 side = Vector3.zero;
                for (int i = 0; i < c; i++)
                {
                    Vector3 dir = (line[closed ? (i + 1) % c : Mathf.Min(i + 1, c - 1)] - line[closed ? (i + c - 1) % c : Mathf.Max(i - 1, 0)]).normalized;
                    if (i == 0) Frame(dir, out side, out _);
                    side = (side - dir * Vector3.Dot(side, dir)).normalized;
                    Vector3 up = Vector3.Cross(dir, side);
                    rings[i] = new Vector3[seg];
                    for (int k = 0; k < seg; k++) { float w = k * Mathf.PI * 2f / seg; rings[i][k] = side * Mathf.Cos(w) + up * Mathf.Sin(w); }
                }
                for (int i = 0; i + (closed ? 0 : 1) < c; i++)
                {
                    int j = (i + 1) % c;
                    float ra = r(i / (float)(c - 1)), rb = r(j / (float)(c - 1));
                    for (int k = 0; k < seg; k++)
                    {
                        int l = (k + 1) % seg;
                        Quad(part, line[i] + rings[i][k] * ra, line[i] + rings[i][l] * ra, line[j] + rings[j][l] * rb, line[j] + rings[j][k] * rb, rings[i][k], rings[i][l], Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    }
                }
                if (closed) return;
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : c - 1;
                    var cap = new Vector3[seg];
                    for (int k = 0; k < seg; k++) cap[k] = rings[i][k] * r(e);
                    Cap(part, line[i], cap, (line[i] - line[e == 0 ? 1 : c - 2]).normalized, false);
                }
            }

            /// <summary>A link: a closed bar, <paramref name="a"/> to the side and <paramref name="b"/> up from its middle.</summary>
            public void Ring(int part, Vector3 c, Vector3 side, Vector3 up, float a, float b, float r, int seg)
            {
                var line = new List<Vector3>();
                for (int i = 0; i < seg; i++)
                {
                    float w = i * Mathf.PI * 2f / seg, x = Mathf.Cos(w), y = Mathf.Sin(w), straight = Mathf.Max(0f, b - a);
                    line.Add(c + side * (x * a) + up * (y * a + Mathf.Sign(Mathf.Abs(y) < 0.01f ? 0f : y) * (Mathf.Abs(y) < 0.01f ? 0f : straight)));
                }
                Along(part, line, _ => r, 6, true);
            }

            public void Plate(Vector3 c, Vector3 right, Vector3 up, Vector3 o, float w, float h, Rect uv)
            {
                Vector3 x = right * (w * 0.5f), y = up * (h * 0.5f);
                Quad(Plates, c - x - y, c + x - y, c + x + y, c - x + y, o, o, new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax));
            }

            public Mesh Done()
            {
                var m = new Mesh { name = Name };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, t);
                m.subMeshCount = tris.Length;
                for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}

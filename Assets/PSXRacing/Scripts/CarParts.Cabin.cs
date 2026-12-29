using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE CABIN BEHIND AN OPEN DOOR (147b; the exe: a brown board stood out over the windshield). A shell is one skin that is
    /// seen from outside only, so an open door used to show a flat curtain in the doorway, as long and as high as the door's
    /// bounding box: at the slanted front pillar its corner stood outside the car. A car with doors that open has a floor, a
    /// bulkhead, pillar trim and door cards of its own; what it lacks is the back of the skin. So the cabin is lined with the
    /// skin itself: the faces of the body it wears that look away from the cabin, turned round, a hair further in, dark and
    /// matte. It has the car's own outline and nothing of it can stand outside. A bent body is lined from its bent mesh.
    /// The doors and the hatch are such skins too: the rubber lip of a shut door reaches past the door's own trim, and from
    /// the cabin one looked through it (a bright slit beside the pillar, PC147). Each of them wears its own mesh a second
    /// time with the backs drawn, so it moves, hangs and bends with its panel.
    /// The car's own floor, cargo floor and ledges are part of the painted body: under its roof they mirrored the open sky.
    /// They lie under the lining too, as a carpet.
    ///
    /// TWO SEATS stand in it (the padded seat of the cargo bay, its drawn meshes only: no collider ever comes onto a car). Their
    /// place is read off the car: on its floor, against the rear edge of the door, under its roof. No room: no seats.
    /// Both are there only while a door or the hatch is open, hangs or is gone. The dash before them: CarParts.Dash.cs.
    /// </summary>
    public partial class CarParts
    {
        /// <summary>For the pictures and the test, never switched in the game.</summary>
        public static bool Lining = true, Seats = true, Backs = true, Carpet = true;

        /// <summary>Dark, matte, no colour of its own.</summary>
        public static readonly Color LiningColor = new Color(0.070f, 0.070f, 0.075f);
        /// <summary>The carpet, charcoal: under the car's own roof a floor gets a tenth of the light the walls get.</summary>
        public static readonly Color CarpetColor = new Color(0.250f, 0.250f, 0.262f);
        /// <summary>How far inside the skin the lining lies, metres: it never shows past the car's outline.</summary>
        public const float LiningIn = 0.002f;
        /// <summary>A tenth of a float depth, in the units of Offset (2^-23 of it each).</summary>
        const float BackFurther = 0.1f * 8388608f;
        /// <summary>The car's underside is a floor only where it is one: up to so much over the floor of the cabin (a wheel arch is not).</summary>
        const float UnderOver = 0.05f;
        /// <summary>Trim lies on one spot of a car's sheet, all its shades beside each other: how far from the floor's own, uv.</summary>
        const float TrimSpot = 0.025f;
        /// <summary>The padded seat as modelled, metres, from the middle of its cushion's underside: to the back, the front, a side, the top.</summary>
        public const float SeatBack = 0.292f, SeatFront = 0.416f, SeatHalf = 0.270f, SeatTall = 0.944f;
        /// <summary>A hair over the carpet; the air over its headrest; from the door's rear edge to its back; to the door card beside it.</summary>
        const float SeatOver = 0.003f, SeatHeadroom = 0.06f, SeatFromPillar = 0.11f, SeatFromDoor = 0.03f, SeatLeast = 0.80f;

        /// <summary>What the front doors say about the cabin, body mesh frame.</summary>
        sealed class Room
        {
            /// <summary>-1 or 1: the way the nose looks along z.</summary>
            public float nose;
            public Vector3 mid;
            public float front, rear, low, half;
        }

        /// <summary>One body mesh's lining and where its seats stand.</summary>
        sealed class Cabin
        {
            public Mesh lining;
            public float size;
            public Vector3 seat;
            public bool Seats => size > 0f;
            public float SeatTop => seat.y + SeatTall * size;
        }

        static readonly Dictionary<CarModelDef, Room> rooms = new Dictionary<CarModelDef, Room>();
        static readonly Dictionary<Mesh, Cabin> cabins = new Dictionary<Mesh, Cabin>();
        static readonly List<Vector3> doorV = new List<Vector3>();

        static Material liningMat, backMat;
        static Mesh seatMesh;
        static Material seatMat;
        static ResourceRequest seatAsk;
        static bool seatNone;

        /// <summary>What the last lining cost beside the game and on its thread, and what the seat's mesh cost once (benches), ms.</summary>
        public static double LiningMs, LiningMainMs, SeatMs;

        MeshRenderer lining;
        MeshFilter liningF;
        readonly MeshRenderer[] seats = new MeshRenderer[2];
        /// <summary>The backs of the doors' and the hatch's own skins, each a child of its panel.</summary>
        struct PanelBack { public MeshRenderer r, front; public MeshFilter f, frontF; }
        PanelBack[] backs = new PanelBack[0];
        Mesh bentLining;
        Cabin cabin;
        /// <summary>The body mesh as it was built, of the one it wears.</summary>
        Mesh cabinRest;
        Mesh linedMesh;
        int linedVersion = -1;
        bool seatsFit, seatsPut;
        int cabinBits;

        // ---- made with the parts, before the body is swapped: the cockpit sorts a car's renderers then ----------------------

        void MakeCabin()
        {
            if (RoomOf(pdef) == null) return;
            foreach (var p in parts) if (IsDoorBit(p.bit) || p.src.name == "Hatch") cabinBits |= p.bit;
            lining = CabinNode("CabinLining");
            liningF = lining.GetComponent<MeshFilter>();
            seats[0] = CabinNode("Seat_L"); seats[1] = CabinNode("Seat_R");
            MakeDash();
            var made = new List<PanelBack>();
            foreach (var p in parts)
            {
                if ((p.bit & cabinBits) == 0) continue;
                var r = CabinNode("Back", p.part); r.sharedMaterial = BackMaterial;
                made.Add(new PanelBack { r = r, front = p.r, f = r.GetComponent<MeshFilter>(), frontF = p.part.GetComponent<MeshFilter>() });
            }
            backs = made.ToArray();
        }

        MeshRenderer CabinNode(string name, Transform on = null)
        {
            var t = NewNode(name, on != null ? on : root);
            t.gameObject.AddComponent<MeshFilter>();
            var r = t.gameObject.AddComponent<MeshRenderer>();
            CopyLook(bodyR, r);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterial = LiningMaterial;
            r.enabled = false;
            return r;
        }

        static Material LiningMaterial
        {
            get
            {
                if (liningMat != null) return liningMat;
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) return null;
                liningMat = new Material(sh) { name = "CarPartsCabinLining", hideFlags = HideFlags.HideAndDontSave };
                // (two texels, the lining's and the carpet's colour: one mesh, one draw)
                var two = new Texture2D(2, 1, TextureFormat.RGBA32, false) { name = "CarPartsCabinTones", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                two.SetPixels(new[] { LiningColor, CarpetColor }); two.Apply(false, true);
                liningMat.mainTexture = two;
                liningMat.SetColor("_Color", Color.white);
                if (liningMat.HasProperty("_Affine")) liningMat.SetFloat("_Affine", 0f);
                return liningMat;
            }
        }

        /// <summary>The same, of a skin's back faces.</summary>
        static Material BackMaterial
        {
            get
            {
                if (backMat != null || LiningMaterial == null) return backMat;
                backMat = new Material(liningMat) { name = "CarPartsPanelBack", hideFlags = HideFlags.HideAndDontSave };
                backMat.mainTexture = null; backMat.SetColor("_Color", LiningColor);
                backMat.SetFloat("_Cull", (float)CullMode.Front);
                // a skin's back is what shows where nothing else of the car does: it stands a tenth of the way further off, or it
                // came through its own door card where that is hollow (5 cm)
                backMat.SetFloat("_ZOffU", BackFurther);
                return backMat;
            }
        }

        // ---- every frame a part is up ----------------------------------------------------------------------------------------

        void ShowCabin(bool on)
        {
            if (lining == null) return;
            if (on) { FitCabin(); if (FitDash()) FitCabin(); }
            lining.enabled = on && Lining && liningF.sharedMesh != null;
            uint layers = bodyR.renderingLayerMask;
            if (lining.renderingLayerMask != layers) lining.renderingLayerMask = layers;
            foreach (var b in backs)
            {
                if (b.r == null) continue;
                bool up = on && Lining && Backs && b.front.enabled;
                if (up && b.f.sharedMesh != b.frontF.sharedMesh) b.f.sharedMesh = b.frontF.sharedMesh;   // (a dent gives the panel another mesh)
                if (b.r.enabled != up) b.r.enabled = up;
                if (b.r.renderingLayerMask != layers) b.r.renderingLayerMask = layers;
            }
            bool sit = on && Seats && seatsFit && cabin != null && SeatReady(!Application.isPlaying);
            foreach (var s in seats)
            {
                if (sit && !s.enabled)
                {
                    float side = s == seats[0] ? -1f : 1f;
                    s.GetComponent<MeshFilter>().sharedMesh = seatMesh;
                    s.sharedMaterial = seatMat; seatsPut = true;
                    var room = RoomOf(pdef);
                    s.transform.localPosition = new Vector3(room.mid.x + side * cabin.seat.x, cabin.seat.y, cabin.seat.z);
                    s.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 0f, room.nose), Vector3.up);
                    s.transform.localScale = Vector3.one * cabin.size;
                }
                s.enabled = sit;
                if (s.renderingLayerMask != layers) s.renderingLayerMask = layers;
            }
            ShowDash(on, layers);
        }

        /// <summary>The lining for the mesh the body wears now. In the game it is worked out beside the frame: the door is still
        /// on its way when it comes, and a new bent shape keeps the older lining till then, behind its skin where nobody sees it.</summary>
        void FitCabin()
        {
            if (work.owner == this)
            {
                if (!work.Done) return;
                work.owner = null;
                if (work.Failed) return;
                Put(work);
            }
            var worn = filter.sharedMesh;
            int v = CrashBody.VersionOf(filter);
            if (worn == linedMesh && v == linedVersion) return;
            var rest = v == 0 ? worn : CrashBody.Rest(worn);
            if (rest == null || !rest.isReadable || !worn.isReadable || CarPartsStandIn.IsStandIn(pdef) || !pdef.IsOpenBody(rest)) { linedMesh = worn; linedVersion = v; return; }
            if (!cabins.TryGetValue(rest, out var known) || known.lining == null) { Begin(rest, rest, 0, null); return; }
            if (cabinRest != rest) { cabinRest = rest; dash = null; }
            if (v == 0) { cabin = known; linedMesh = worn; linedVersion = 0; liningF.sharedMesh = known.lining; seatsFit = known.Seats; dashFits = true; return; }
            Begin(worn, rest, v, known);
        }

        void Begin(Mesh from, Mesh rest, int version, Cabin known)
        {
            // (one at a time: another car's is under way, this one's turn comes)
            if (!work.Done) return;
            double t0 = Time.realtimeSinceStartupAsDouble;
            var room = RoomOf(pdef);
            work.Read(from, room, known != null ? known.seat : FirstSeat(room), known != null && known.Seats ? known.size : 1f, known != null && dash != null && !dash.none ? dash.feel : null);
            if (work.feel != null) foreach (var p in parts) if ((p.bit & (DoorL | DoorR | Hood)) != 0 && p.part != null) work.AddPanel(p.part.GetComponent<MeshFilter>().sharedMesh, p.bit == Hood);
            work.owner = this; work.rest = rest; work.version = version; work.known = known;
            LiningMainMs = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0;
            if (Application.isPlaying) { work.task = Task.Run(work.Go); return; }
            work.Go(); work.owner = null;
            Put(work);
            FitCabin();      // (a bent body: its resting one was read first)
        }

        static Vector3 FirstSeat(Room room) => new Vector3(room.half - SeatFromDoor - SeatHalf, 0f, room.rear + room.nose * (SeatFromPillar + SeatBack));

        /// <summary>The lining of a body as it was built, and where its seats stand: kept for every car on it.</summary>
        static void PutRest(LiningWork w, string key)
        {
            var room = w.room;
            var c = new Cabin { lining = new Mesh { name = "CarPartsCabinLining_" + key, hideFlags = HideFlags.HideAndDontSave } };
            w.Into(c.lining);
            float tall = w.roof - w.floor - SeatOver - SeatHeadroom;
            c.size = room.half < 1f && w.floor > float.MinValue && w.roof < float.MaxValue ? Mathf.Min(1f, tall / SeatTall) : 0f;
            float across = room.half - SeatFromDoor - SeatHalf * c.size;
            if (c.size < SeatLeast || across < SeatHalf * c.size) c.size = 0f;
            else c.seat = new Vector3(across, w.floor + SeatOver, room.rear + room.nose * (SeatFromPillar + SeatBack * c.size));
            cabins[w.rest] = c;
        }

        void Put(LiningWork w)
        {
            double t0 = Time.realtimeSinceStartupAsDouble;
            LiningMs = w.ms;
            if (w.known == null) PutRest(w, pdef.key);
            else if (w.version == CrashBody.VersionOf(filter))      // (hit again meanwhile: the next shape's turn)
            {
                if (bentLining == null) bentLining = new Mesh { name = "CarPartsCabinLining_bent", hideFlags = HideFlags.HideAndDontSave };
                w.Into(bentLining);
                liningF.sharedMesh = bentLining; cabin = w.known; linedMesh = filter.sharedMesh; linedVersion = w.version;
                // (a car that lay on its roof: the headrests would stand in it)
                seatsFit = w.known.Seats && w.roof > w.known.SeatTop + 0.01f;
                dashFits = w.feel != null && w.dashFits;      // (not looked at yet: not shown yet)
            }
            LiningMainMs += (Time.realtimeSinceStartupAsDouble - t0) * 1000.0;
        }

        void DropCabin()
        {
            if (work.owner == this) work.owner = null;
            if (bentLining != null) Kill(bentLining);
            bentLining = null; lining = null; liningF = null; dashR = null; dashF = null; dash = null; seats[0] = seats[1] = null; backs = new PanelBack[0];
        }

        // ---- the car's own measures --------------------------------------------------------------------------------------------

        static Room RoomOf(CarModelDef p)
        {
            if (p == null) return null;
            if (rooms.TryGetValue(p, out var r)) return r;
            bool any = false; var box = new Bounds(); float pivot = 0f;
            foreach (var op in p.openingParts ?? new CarModelDef.OpeningPart[0])
            {
                if ((BitOf(op.name) & (DoorL | DoorR)) == 0 || op.mesh == null) continue;
                if (!any) { box = op.mesh.bounds; pivot = op.pivot.z; any = true; } else box.Encapsulate(op.mesh.bounds);
            }
            if (any)
            {
                r = new Room { nose = pivot < box.center.z ? -1f : 1f, low = box.min.y };
                r.front = r.nose < 0f ? box.min.z : box.max.z;
                r.rear = r.nose < 0f ? box.max.z : box.min.z;
                r.mid = new Vector3(p.bodyMesh != null ? p.bodyMesh.bounds.center.x : box.center.x, box.center.y, box.center.z);
                // how near the door cards come, at the height of a seat's cushion and back
                r.half = float.MaxValue;
                foreach (var op in p.openingParts)
                {
                    if ((BitOf(op.name) & (DoorL | DoorR)) == 0 || op.mesh == null || !op.mesh.isReadable) continue;
                    op.mesh.GetVertices(doorV);
                    foreach (var q in doorV) if (q.y < r.low + 0.55f) r.half = Mathf.Min(r.half, Mathf.Abs(q.x - r.mid.x));
                }
            }
            rooms[p] = r;
            return r;
        }

        static readonly LiningWork work = new LiningWork();

        /// <summary>
        /// The lining of a body mesh: every face of it, from a little ahead of the doors to the tail, that looks away from the
        /// middle of the cabin (its back is what the cabin would show); the underside at the height of the floor is among them, it
        /// is the floor where the car has none of its own. On the way: the highest floor at the points under a seat, the lowest roof at those over the
        /// headrests. Then the carpet: every face of the same trim as that floor that looks up inside the cabin, the lining a hair
        /// over it. Read and Into on the game's own thread, Go on any.
        /// </summary>
        sealed class LiningWork
        {
            public CarParts owner;
            public Mesh rest;
            public Cabin known;
            public int version;
            public Task task;
            public Room room;
            public float floor, roof;
            public double ms;
            readonly List<Vector3> readV = new List<Vector3>(), v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>(), readUV = new List<Vector2>();
            readonly List<List<int>> readT = new List<List<int>>();
            readonly List<int> t = new List<int>();
            int subs;
            int[] taken = new int[0];
            readonly Vector2[] overFloor = new Vector2[6], underRoof = new Vector2[6];
            readonly float[] floorAt = new float[6], roofAt = new float[6];
            float carpetAt; Vector2 carpetUV; int feeling;
            /// <summary>The outermost points of the dash in it, and whether the bent body still has room for them.</summary>
            public Vector3[] feel; public bool dashFits;
            readonly List<Vector3> panelV = new List<Vector3>(), oneV = new List<Vector3>(); readonly List<int> doorT = new List<int>(), hoodT = new List<int>(), oneT = new List<int>();
            readonly List<Vector2Int> flat = new List<Vector2Int>(), under = new List<Vector2Int>();

            public bool Done => task == null || task.IsCompleted;
            public bool Failed
            {
                get
                {
                    if (task == null || !task.IsFaulted) return false;
                    Debug.LogWarning("[CarParts] the cabin's lining: " + task.Exception);
                    return true;
                }
            }

            /// <summary><paramref name="seat"/>, <paramref name="k"/>: where a seat stands and its size, to feel for the floor under it and the roof over it.</summary>
            public void Read(Mesh from, Room r, Vector3 seat, float k, Vector3[] dashPoints)
            {
                room = r; task = null; feel = dashPoints; dashFits = false; panelV.Clear(); doorT.Clear(); hoodT.Clear();
                from.GetVertices(readV); from.GetUVs(0, readUV);
                subs = from.subMeshCount;
                while (readT.Count < subs) readT.Add(new List<int>());
                for (int i = 0; i < subs; i++) from.GetTriangles(readT[i], i);
                for (int i = 0; i < 6; i++)
                {
                    float side = i % 2 == 0 ? -1f : 1f; int row = i / 2;
                    overFloor[i] = new Vector2(r.mid.x + seat.x + side * 0.20f, seat.z + r.nose * k * (row == 0 ? -0.20f : row == 1 ? 0.05f : 0.30f));
                    underRoof[i] = new Vector2(r.mid.x + side * (seat.x + 0.10f), seat.z - r.nose * k * (row == 0 ? 0.02f : row == 1 ? 0.14f : 0.26f));
                }
            }

            /// <summary>A door or the hood as it is now, for the dash beside and behind it.</summary>
            public void AddPanel(Mesh m, bool hood)
            {
                if (m == null || !m.isReadable) return;
                int at = panelV.Count; m.GetVertices(oneV); panelV.AddRange(oneV); var into = hood ? hoodT : doorT;
                for (int s = 0; s < m.subMeshCount; s++) { m.GetTriangles(oneT, s); foreach (int i in oneT) into.Add(at + i); }
            }

            public void Go()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (taken.Length < readV.Count) taken = new int[readV.Count];
                for (int i = 0; i < readV.Count; i++) taken[i] = -1;
                v.Clear(); n.Clear(); t.Clear(); uv.Clear(); flat.Clear(); under.Clear(); carpetAt = float.MinValue;
                for (int i = 0; i < 6; i++) { floorAt[i] = float.MinValue; roofAt[i] = float.MaxValue; }
                float ahead = room.front * room.nose + 0.25f;
                Vector3 mid = room.mid;
                for (int sub = 0; sub < subs; sub++)
                {
                    var tri = readT[sub];
                    for (int i = 0; i + 2 < tri.Count; i += 3)
                    {
                        int ia = tri[i], ib = tri[i + 1], ic = tri[i + 2];
                        Vector3 a = readV[ia], b = readV[ib], c = readV[ic];
                        if ((a.z + b.z + c.z) * room.nose > 3f * ahead) continue;
                        Vector3 up = Vector3.Cross(b - a, c - a);
                        float len = up.magnitude;
                        if (len < 1e-9f) continue;
                        feeling = ia;
                        if (Mathf.Abs(up.y) > 0.1f * len) Feel(a, b, c, up.y > 0f, mid.y);
                        if (up.y > 0.7f * len && Vector3.Dot(up, mid - (a + b + c) / 3f) > 0.02f * len) { flat.Add(new Vector2Int(sub, i)); continue; }
                        if (Vector3.Dot(up, (a + b + c) / 3f - mid) < 0.02f * len) continue;
                        if (up.y < -0.5f * len) { under.Add(new Vector2Int(sub, i)); continue; }
                        int va = Take(ia, a, up, mid), vb = Take(ib, b, up, mid), vc = Take(ic, c, up, mid);
                        t.Add(va); t.Add(vc); t.Add(vb);
                    }
                }
                if (Backs && carpetAt > float.MinValue)
                    foreach (var f in under)
                    {
                        var tri = readT[f.x]; int ia = tri[f.y], ib = tri[f.y + 1], ic = tri[f.y + 2]; Vector3 a = readV[ia], b = readV[ib], c = readV[ic];
                        if (a.y + b.y + c.y > 3f * (carpetAt + UnderOver)) continue;
                        Vector3 up = Vector3.Cross(b - a, c - a); int va = Take(ia, a, up, mid), vb = Take(ib, b, up, mid), vc = Take(ic, c, up, mid);
                        t.Add(va); t.Add(vc); t.Add(vb);
                    }
                if (Carpet && carpetAt > float.MinValue && readUV.Count == readV.Count)
                    foreach (var f in flat)
                    {
                        var tri = readT[f.x]; int at = v.Count; bool same = true;
                        for (int k = 0; k < 3; k++) { var d = readUV[tri[f.y + k]] - carpetUV; same &= Mathf.Abs(d.x) < TrimSpot && Mathf.Abs(d.y) < TrimSpot; }
                        if (!same) continue;
                        Vector3 a = readV[tri[f.y]], b = readV[tri[f.y + 1]], c = readV[tri[f.y + 2]], up = Vector3.Cross(b - a, c - a).normalized, over = up * LiningIn;
                        v.Add(a + over); v.Add(b + over); v.Add(c + over);
                        for (int k = 0; k < 3; k++) { n.Add(up); uv.Add(new Vector2(0.75f, 0.5f)); t.Add(at + k); }
                    }
                for (int i = 0; i < n.Count; i++) n[i] = n[i].normalized;
                floor = float.MinValue; roof = float.MaxValue; bool all = true;
                for (int i = 0; i < 6; i++)
                {
                    if (floorAt[i] == float.MinValue) all = false;
                    floor = Mathf.Max(floor, floorAt[i]); roof = Mathf.Min(roof, roofAt[i]);
                }
                if (!all) floor = float.MinValue;      // (a hole in the floor: nothing to stand a seat on)
                if (feel != null && known != null)
                {
                    var hit = new bool[feel.Length]; float ahead0 = mid.z * room.nose, low = known.seat.y - SeatOver;
                    for (int ax = 1; ax < 3; ax++) { for (int s = 0; s < subs; s++) DashStruck(feel, hit, readV, readT[s], ax, room.nose, mid.x, ahead0, low); DashStruck(feel, hit, panelV, hoodT, ax, room.nose, mid.x, ahead0, low); }
                    DashStruck(feel, hit, panelV, doorT, 0, room.nose, mid.x, ahead0, low);
                    dashFits = System.Array.IndexOf(hit, true) < 0;
                }
                ms = clock.Elapsed.TotalMilliseconds;
            }

            public void Into(Mesh m)
            {
                m.Clear();
                if (v.Count > 65535) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
            }

            int Take(int i, Vector3 p, Vector3 face, Vector3 mid)
            {
                int at = taken[i];
                if (at < 0)
                {
                    taken[i] = at = v.Count;
                    v.Add(p + (mid - p).normalized * LiningIn);
                    n.Add(-face); uv.Add(new Vector2(0.25f, 0.5f));
                }
                else n[at] -= face;
                return at;
            }

            void Feel(Vector3 a, Vector3 b, Vector3 c, bool up, float middle)
            {
                float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                if (Mathf.Abs(d) < 1e-10f) return;
                float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                for (int k = 0; k < 12; k++)
                {
                    bool under = k < 6;
                    Vector2 q = under ? overFloor[k] : underRoof[k - 6];
                    if (q.x < x0 || q.x > x1 || q.y < z0 || q.y > z1) continue;
                    float r = ((q.x - a.x) * (c.z - a.z) - (c.x - a.x) * (q.y - a.z)) / d;
                    float w = ((b.x - a.x) * (q.y - a.z) - (q.x - a.x) * (b.z - a.z)) / d;
                    if (r < 0f || w < 0f || r + w > 1f) continue;
                    float y = a.y + r * (b.y - a.y) + w * (c.y - a.y);
                    if (under)
                    {
                        if (!up || y >= middle) continue;
                        floorAt[k] = Mathf.Max(floorAt[k], y);
                        if (y > carpetAt && readUV.Count == readV.Count) { carpetAt = y; carpetUV = readUV[feeling]; }
                    }
                    else if (y > middle) roofAt[k - 6] = Mathf.Min(roofAt[k - 6], y);
                }
            }
        }

        // ---- the seat ------------------------------------------------------------------------------------------------------------

        /// <summary>The cargo bay's padded seat as one mesh. In the game it is fetched beside the frame, never waited for: the
        /// door is still on its way when it comes.</summary>
        static bool SeatReady(bool now)
        {
            if (seatMesh != null && seatMat != null) return true;
            if (seatNone) return false;
            if (!now)
            {
                if (seatAsk == null) seatAsk = Resources.LoadAsync(PizzaCargoBakerNames.Seat, typeof(GameObject));
                if (!seatAsk.isDone) return false;
            }
            double t0 = Time.realtimeSinceStartupAsDouble;
            // (in memory by now: taken through the one door that also tells its materials how their pictures are packed)
            var go = PSXTexDecode.LoadPrefab(PizzaCargoBakerNames.Seat);
            seatAsk = null;
            if (go == null) { seatNone = true; return false; }
            var pieces = new List<CombineInstance>();
            var home = go.transform.worldToLocalMatrix;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) continue;
                if (!f.sharedMesh.isReadable) { seatNone = true; return false; }
                if (seatMat == null) seatMat = r.sharedMaterial;
                for (int s = 0; s < f.sharedMesh.subMeshCount; s++)
                    pieces.Add(new CombineInstance { mesh = f.sharedMesh, subMeshIndex = s, transform = home * f.transform.localToWorldMatrix });
            }
            if (pieces.Count == 0 || seatMat == null) { seatNone = true; return false; }
            seatMesh = new Mesh { name = "CarPartsSeat", hideFlags = HideFlags.HideAndDontSave };
            seatMesh.CombineMeshes(pieces.ToArray(), true, true);
            SeatMs = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0;
            return true;
        }
    }
}

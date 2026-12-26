using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE DESK AROUND THE HOME COMPUTER (LAB "pcroom", ON from PC143; desktop2-1224). In his slides 1
    /// and 2 of 2026-12-24 the monitor stands in a room, with notes stuck to it; ours stood in the dark. Here: a paneled
    /// wall with a poster, two small speakers, a city directory, camcorder tapes, and
    ///  - NOTES STUCK TO THE MONITOR, which are the player's own: the bills' day, the next race in the diary, what is known to
    ///    be wrong with the car, a car that is at the shop, an empty tank;
    ///  - THE WALL CALENDAR, today ringed, race days marked.
    /// The camera steps back a little (<see cref="MarginFor"/>), more on a high window than on a low one, so the type on the
    /// screen stays as large as it can. Own drawings (tools/pc-room-art.py) and boxes; lit and shown only while the computer is.
    /// </summary>
    public sealed partial class PcRoom
    {
        /// <summary>LAB row "pcroom" (live).</summary>
        public static bool On = Environment.GetEnvironmentVariable("PSX_PCROOM") != "0";

        /// <summary>Metres of room kept round the glass: the note's width beside it on a window of 1080 lines and more, less on a lower one.</summary>
        public static float MarginFor(int windowRows) => DeskSet.On   // (the most room that leaves the type no smaller than it was)
            ? Mathf.Lerp(0.0190f, 0.028f, Mathf.InverseLerp(700f, 1080f, windowRows))
            : Mathf.Lerp(0.007f, 0.022f, Mathf.InverseLerp(700f, 1080f, windowRows));

        const string Art = "Devices/PcRoom/";
        readonly GameObject root;
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        readonly List<GameObject> papers = new List<GameObject>();
        readonly Material lit;
        Material paper;
        readonly GameObject poster, posterTall;
        /// <summary>Half the width the window shows at the monitor's front and at the wall (Fit).</summary>
        float seenFront = 0.30f, seenWall = 0.70f, seenTop = 0.60f;

        /// <summary>Null when the pictures are not in this build.</summary>
        public static PcRoom Build(Transform parent, Material lit, bool shop = false)
        {
            if (lit == null || Resources.Load<Texture2D>(Art + (shop ? "shop" : "paneling")) == null) return null;
            return new PcRoom(parent, lit, shop);
        }

        PcRoom(Transform parent, Material plain, bool shop)
        {
            lit = plain;
            Shop = shop;
            Set = DeskSet.On || shop;
            root = new GameObject("PcRoom");
            root.transform.SetParent(parent, false);
            var wood = Mat(shop ? "shopcounter" : "desk", shop ? 0.44f : 0.30f); var wall = Mat(shop ? "shopwall" : "paneling", shop ? 0.58f : 0.22f); var things = shop ? null : Mat("things", 0.18f);
            if (shop) shopArt = Mat("shop", 0.20f);
            var print = shop ? shopArt : Mat("poster", 0.30f);
            paper = Mat(null, 0.05f);

            // the wall and the desk top run past the widest window on both sides
            Quad(root.transform, "Wall", new Vector3(0f, 0.72f, 0.66f), new Vector2(5.4f, 1.8f), wall, new Rect(0f, 0f, 4.5f, 1.5f));
            var top = Quad(root.transform, "Desk", new Vector3(0f, 0f, -0.10f), new Vector2(5.4f, 1.52f), wood, new Rect(0f, 0f, 5.4f, 3f));
            top.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            poster = Quad(root.transform, "Poster", new Vector3(-PosterX, PosterTop, WallZ), new Vector2(WideW, WideH), print, shop ? Px(1, 1, 510, 734) : new Rect(0f, 0f, 1f, 1f));
            posterTall = Quad(root.transform, "PosterTall", new Vector3(-PosterX, PosterTop, WallZ), new Vector2(TallW, TallH), shop ? shopArt : Mat("poster_tall", 0.30f), shop ? Px(257, 737, 126, 286) : new Rect(0f, 0f, 1f, 1f));
            poster.transform.localRotation = posterTall.transform.localRotation = Quaternion.Euler(0f, 0f, 0.7f);

            if (shop) BuildShop();
            else if (Set) BuildSet(things);
            else
            {
            Rect beige = Px(3, 300, 7, 300), dark = Px(985, 880, 30, 130), pages = Px(514, 714, 500, 140), spine = Px(514, 522, 506, 176), front = Px(0, 0, 511, 1023);
            Box("Directory", new Vector3(-0.322f, 0.0275f, 0.205f), new Vector3(0.225f, 0.055f, 0.275f), 5f, things, spine, pages, Px(514, 526, 500, 14));
            Box("SpeakerL", new Vector3(-0.318f, 0.055f + 0.1025f, 0.175f), new Vector3(0.102f, 0.205f, 0.120f), 11f, things, front, beige, beige);
            for (int i = 0; i < 3; i++) Tape(i, new Vector3(0.325f, 0.0125f + 0.0255f * i, 0.195f), i == 1 ? -4f : 2f + i, things, dark);
            Box("SpeakerR", new Vector3(0.318f, 0.0775f + 0.1025f, 0.175f), new Vector3(0.102f, 0.205f, 0.120f), -10f, things, front, beige, beige);
            float[] turn = { 1f, -3f, 4f, 0f, -6f, 3f, 8f, -2f, 5f, -9f };
            for (int i = 0; i < turn.Length; i++) Tape(i + 3, new Vector3(0.545f + 0.004f * (i % 3), 0.0125f + 0.0255f * i, 0.30f), turn[i], things, dark);
            }

            // a lamp out of the picture on the left: a warm bulb
            var go = new GameObject("DeskLamp");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(-0.74f, 0.78f, 0.22f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.79f, 0.52f); l.intensity = 0.34f; l.range = 1.9f; l.shadows = LightShadows.None;
            l.cullingMask = 1 << DeviceStage.Layer;
            l.GetUniversalAdditionalLightData().renderingLayers = DeviceStage.LightLayer;
            Mark(root);
        }

        /// <summary>The monitor's side hides the wall up to here (at 0.40 m); the poster in its two shapes, its upper edge and its place on a wide window.</summary>
        const float WallFrom = 0.398f, WallZ = 0.654f, WideW = 0.26f, WideH = 0.3656f, TallW = 0.1378f, TallH = 0.310f, PosterTop = 0.523f, PosterX = 0.556f;
        /// <summary>The height of the first note on the monitor's left side: clear of the poster's title and of its car (Fit).</summary>
        float leftNote = LeftNote;
        const float LeftNote = 0.448f;

        /// <summary>What hangs beside the monitor hangs where this window shows it: no calendar, note or poster is cut by the
        /// window's edge or the monitor's. The wide poster where all of it is seen, else the tall one, smaller on a squarer
        /// window, else none.</summary>
        public void Fit(Vector3 eye, Quaternion look, float tanH, float tanV)
        {
            // (the pose is the world's, the room stands inside the stage)
            eye = root.transform.InverseTransformPoint(eye);
            var fwd = root.transform.InverseTransformDirection(look * Vector3.forward);
            seenFront = tanH * Vector3.Dot(fwd, new Vector3(0f, 0.42f, BezelZ(0.42f)) - eye);
            seenWall = tanH * Vector3.Dot(fwd, new Vector3(0f, 0.40f, 0.652f) - eye);
            seenTop = TopOf(eye, look, tanV);
            FitSet(eye, fwd, tanH);
            // The camera looks down as much as the monitor leans back: its side stands upright in the picture and hides the wall
            // up to one angle, while an upright line on the wall leans inward as it goes down. So a poster is held by its upper
            // left corner (the window's edge) and by its lower right one (the monitor's).
            var from = eye;
            float Deep(float y) => Vector3.Dot(fwd, new Vector3(0f, y, WallZ) - from);
            float hidden = WallFrom / Deep(0.40f);
            float Hang(GameObject p, float w, float h, float least)
            {
                for (float s = Set && !Shop ? Mathf.Min(1f, (PosterTop - PaperTop - 0.04f) / (h - 0.04f)) : 1f; s >= least; s -= 0.01f)
                {
                    // (a small one hangs lower: the corner button is over it)
                    float top = PosterTop - 0.04f * (1f - s), left = tanH * Deep(top) - 0.006f, right = hidden * Deep(top - h * s) + 0.005f;
                    if (left - right < w * s) continue;
                    p.transform.localScale = Vector3.one * s;
                    p.transform.localPosition = new Vector3(-Mathf.Min(PosterX, left - w * s * 0.5f), top - h * s * 0.5f, WallZ);
                    p.SetActive(true);
                    return s;
                }
                p.SetActive(false);
                return 0f;
            }
            leftNote = LeftNote;
            if (Hang(poster, WideW, WideH, Set ? 0.60f : 0.95f) > 0f) posterTall.SetActive(false);
            else
            {
                float s = Hang(posterTall, TallW, TallH, 0.5f);
                if (s > 0f)
                {
                    // The note is stuck on the monitor, in front of the poster: its middle between the title and the car, and
                    // under the whole poster where that is too small to leave it room.
                    bool under = s < 0.75f;
                    float at = PosterTop - 0.04f * (1f - s) - TallH * s * (under ? 1f : 0.53f);
                    leftNote = from.y - (from.y - at) * (BezelZ(LeftNote) - from.z) / (WallZ - from.z) - (under ? 0.029f : 0f);
                }
            }
        }

        /// <summary>How high the wall is seen beside the monitor (the eye is the room's, the look the world's).</summary>
        float TopOf(Vector3 eye, Quaternion look, float tanV)
        {
            Vector3 fwd = root.transform.InverseTransformDirection(look * Vector3.forward), up = root.transform.InverseTransformDirection(look * Vector3.up);
            var beside = new Vector3(0.47f, eye.y, 0.652f) - eye;
            return eye.y + (tanV * Vector3.Dot(fwd, beside) - Vector3.Dot(up, beside)) / Mathf.Max(0.2f, up.y - tanV * fwd.y);
        }

        /// <summary>After Fit, with the leaned-back view: the calendar hangs where both views show all of it.</summary>
        public void Hang(Vector3 deskEye, Quaternion deskLook, float tanV)
        {
            if (Set) seenTop = Mathf.Min(seenTop, TopOf(root.transform.InverseTransformPoint(deskEye), deskLook, tanV));
            Write();
        }

        /// <summary>The notes on the monitor: no name may lie over one.</summary>
        internal readonly List<Transform> Stuck = new List<Transform>();

        public void Show(bool on) { if (root != null && root.activeSelf != on) root.SetActive(on); }

        public void Dispose()
        {
            DisposeSet();
            foreach (var o in made) Kill(o);
            made.Clear();
            Kill(root);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        static void Mark(GameObject g)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DeviceStage.Layer;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true)) { r.renderingLayerMask = DeviceStage.LightLayer; r.lightProbeUsage = LightProbeUsage.Off; }
        }

        // =================== boxes ===================

        /// <summary>A piece of things.png by its pixels from the top left.</summary>
        static Rect Px(float x, float y, float w, float h) => new Rect(x / 1024f, 1f - (y + h) / 1024f, w / 1024f, h / 1024f);

        Material Mat(string picture, float shine, Color? tint = null)
        {
            var m = new Material(lit) { name = "PcRoom_" + (picture ?? "paper") };
            var t = picture != null ? Resources.Load<Texture2D>(Art + picture) : null;
            var c = tint ?? Color.white;
            foreach (string n in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(n)) m.SetTexture(n, t);
            foreach (string n in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(n)) m.SetColor(n, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", shine);
            made.Add(m);
            return m;
        }

        GameObject Part(Transform parent, string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            made.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            // Its picture a second time, in a block of its own. The materials are one shader and one copy of the monitor's; drawn
            // as one batch, the first frame of a run gave every one of them the picture set last (the wall and the speakers wore
            // the poster, 12-25). A piece with a block is drawn by itself, with what the block says.
            var its = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
            if (its != null)
            {
                var own = new MaterialPropertyBlock();
                own.SetTexture("_BaseMap", its); own.SetTexture("_MainTex", its);
                r.SetPropertyBlock(own);
            }
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            return go;
        }

        /// <summary>A flat piece facing the reader (-z), its middle at <paramref name="at"/>.</summary>
        GameObject Quad(Transform parent, string name, Vector3 at, Vector2 size, Material m, Rect uv)
        {
            float x = size.x * 0.5f, y = size.y * 0.5f;
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.vertices = new[] { new Vector3(-x, -y, 0f), new Vector3(-x, y, 0f), new Vector3(x, y, 0f), new Vector3(x, -y, 0f) };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.uv = new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMin, uv.yMax), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMax, uv.yMin) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = Part(parent, name, mesh, m);
            go.transform.localPosition = at;
            return go;
        }

        GameObject Box(string name, Vector3 at, Vector3 size, float turn, Material m, Rect front, Rect side, Rect top, Transform on = null)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 o, Vector3 r, Vector3 up, Rect uv)   // o: the lower left corner as it is looked at
            {
                int i = v.Count;
                v.Add(o); v.Add(o + up); v.Add(o + up + r); v.Add(o + r);
                var nn = Vector3.Cross(up, r).normalized;
                for (int k = 0; k < 4; k++) n.Add(nn);
                u.Add(new Vector2(uv.xMin, uv.yMin)); u.Add(new Vector2(uv.xMin, uv.yMax)); u.Add(new Vector2(uv.xMax, uv.yMax)); u.Add(new Vector2(uv.xMax, uv.yMin));
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            Vector3 X = Vector3.right * size.x, Y = Vector3.up * size.y, Z = Vector3.forward * size.z;
            Face(new Vector3(-h.x, -h.y, -h.z), X, Y, front);
            Face(new Vector3(h.x, -h.y, -h.z), Z, Y, side);
            Face(new Vector3(-h.x, -h.y, h.z), -Z, Y, side);
            Face(new Vector3(h.x, -h.y, h.z), -X, Y, side);
            Face(new Vector3(-h.x, h.y, -h.z), X, Z, top);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            var go = Part(on != null ? on : root.transform, name, mesh, m);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            return go;
        }

        void Tape(int i, Vector3 at, float turn, Material m, Rect dark) =>
            Box("Tape" + i, at, new Vector3(0.188f, 0.0250f, 0.104f), turn, m, Px(514, 1 + (i % 6) * 85, 508, 82), dark, Px(514, 872, 508, 150));

        // =================== paper ===================

        /// <summary>The notes and the calendar, written anew: the stage asks each time the player sits down, and once a page is
        /// drawn with another day, sum or fault on it.</summary>
        static readonly Unity.Profiling.ProfilerMarker Written = new Unity.Profiling.ProfilerMarker("Desk.Paper");
        public void Write()
        {
            using var _ = Written.Auto();
            var s = LifeSimManager.Loaded;
            if (Shop) WriteShop(s); else WriteSet(s);
            string now = s == null ? "" : s.day + "|" + s.slotIndex + "|" + (s.bookings != null ? s.bookings.Count : 0) + "|" + s.activeCar + "|" + string.Join("/", Shop ? ShopNotes(s) : Notes(s)) + "|" + seenTop.ToString("0.000") + "|" + seenFront.ToString("0.000") + "|" + seenWall.ToString("0.000") + "|" + leftNote.ToString("0.000");
            if (now == written && papers.Count > 0) return;
            written = now;
            foreach (var p in papers) { if (p != null) p.SetActive(false); Kill(p); }   // (gone at once: the new ones hang in the same places)
            papers.Clear();
            Stuck.Clear();
            if (s == null) return;
            var notes = Shop ? ShopNotes(s) : Notes(s);
            // (the desk with its things: three notes, clear of the phone and the calendar on the right, under the poster and over the mail on the left)
            (float x, float y, float roll)[] spots = Set
                ? new[] { (0.1985f, 0.450f, -3.5f), (0.2005f, 0.392f, 2.5f), (-0.1995f, 0.384f, 4f) }
                : new[] { (0.1985f, 0.487f, -3.5f), (-0.1995f, leftNote, 4f), (0.2005f, 0.352f, 2.5f), (-0.1980f, 0.326f, -2.5f) };
            var inks = new[] { new Color(0.96f, 0.86f, 0.36f), new Color(0.97f, 0.62f, 0.66f), new Color(0.64f, 0.86f, 0.58f), new Color(0.96f, 0.86f, 0.36f) };
            for (int i = 0; i < notes.Count && i < spots.Length; i++) Note(notes[i], spots[i].x, spots[i].y, spots[i].roll, inks[i]);
            // The calendar: beside the notes where there is wall enough, between them and smaller on 16:9, not at all on 4:3.
            const float CalW = 0.16f;
            float Beside = Set ? 0.562f : 0.542f;
            float wall = seenWall - WallFrom;
            if (Shop)
            {
                if (seenWall >= Beside + CalW * 0.5f + 0.01f) DriversCard(new Vector3(Beside, 0.470f, 0.652f), 1f);
                else if (wall > 0.09f)
                {
                    float small = Mathf.Min(0.90f, (wall - 0.012f) / 0.17f);
                    DriversCard(new Vector3(WallFrom + wall * 0.5f, seenTop - 0.009f - 0.0478f * small, 0.652f), small);
                }
            }
            else if (seenWall >= Beside + CalW * 0.5f + 0.01f) Calendar(s, new Vector3(Beside, Set ? Mathf.Min(0.445f, seenTop - 0.009f - CalW * 392f / 320f * 0.5f) : 0.445f, 0.652f), 1f);
            else if (wall > 0.12f)
            {
                float small = Mathf.Min(Set ? 0.70f : 0.72f, (wall - 0.036f) / CalW);
                Calendar(s, new Vector3(WallFrom + wall * 0.5f, Set ? seenTop - 0.009f - CalW * 392f / 320f * 0.5f * small : 0.304f, 0.652f), small);
            }
            foreach (var p in papers) Mark(p);
        }
        string written = "";

        /// <summary>What the player would stick to his monitor, the nearest first; the last lines when little is on.</summary>
        internal static List<string> Notes(LifeState s)
        {
            var list = new List<string>();
            string Day(int d) => d == s.day ? "TODAY" : d == s.day + 1 ? "TOMORROW" : LifeRules.DowNames[LifeRules.Dow(d)] + ", " + LifeRules.MonthShort[LifeRules.MonthOf(d) - 1] + " " + LifeRules.DayOfMonth(d);
            RaceBooking next = null;
            if (s.bookings != null)
                foreach (var b in s.bookings)
                    if (b != null && (b.day > s.day || (b.day == s.day && b.slot >= s.slotIndex)) && (next == null || b.day < next.day || (b.day == next.day && b.slot < next.slot))) next = b;
            if (next != null) list.Add("RACE!\n" + Day(next.day) + "\n" + LifeRules.SlotNames[Mathf.Clamp(next.slot, 0, 5)] + "\n" + TrackCatalog.At(next.trackIndex).name);
            var car = s.ActiveCar;
            PendingPart job = null;
            if (s.pendingParts != null) foreach (var p in s.pendingParts) if (p != null && p.venue > 0 && (job == null || p.readyDay < job.readyDay)) job = p;
            if (job != null) list.Add("PICK UP\nTHE CAR\n" + (job.readyDay <= s.day ? "TODAY" : Day(job.readyDay)));
            CarFault worst = null;
            if (car != null && car.faults != null) foreach (var f in car.faults) if (f != null && !f.hidden && (worst == null || f.cost > worst.cost)) worst = f;
            if (worst != null) list.Add("FIX THIS!\n" + worst.label.ToUpperInvariant());
            int first = LifeRules.DaysInMonth(s.day) - LifeRules.DayOfMonth(s.day) + 1;
            list.Add("BILLS DUE\n" + LifeRules.MonthShort[LifeRules.MonthOf(s.day + first) - 1] + " 1\n" + (first == 1 ? "TOMORROW!" : first + " DAYS"));
            if (car != null && car.fuel < 20f) list.Add("GET GAS\nBEFORE\nWORK");
            if (DeskSet.On)   // (the coordinator, 12-25: "Either they carry something true or take two away")
            {
                if (list.Count < 3 && WorkSchedule.NextShift(s, out int day, out int slot)) list.Add("WORK\n" + Day(day) + "\n" + LifeRules.SlotStarts[Mathf.Clamp(slot, 0, 5)]);
                var tow = list.Count < 3 ? Places.ById("tow") : null;
                if (tow != null) list.Add("TOW TRUCK\n" + tow.phone);
                return list;
            }
            if (list.Count < 3) list.Add("CALL MOM");
            if (list.Count < 3) list.Add("MILK\nEGGS\nMOTOR OIL");
            return list;
        }

        /// <summary>The monitor's front is a plane that leans back 11.5 degrees: z of it at a height (measured on the model).</summary>
        static float BezelZ(float y) => -0.0115f + (y - 0.255f) * 0.21f;

        void Note(string words, float x, float y, float roll, Color ink)
        {
            const float Lift = 5f;
            // (its inner edge stays beside the glass; on a square window it is a smaller note)
            float inner = Mathf.Abs(x) - 0.025f, Side = Mathf.Clamp(seenFront - 0.003f - inner, 0.034f, 0.050f);
            x = Mathf.Sign(x) * (inner + Side * 0.5f);
            var go = new GameObject("StickyNote");
            go.transform.SetParent(root.transform, false);
            // (stuck along its upper edge, the lower one standing off a little)
            go.transform.localPosition = new Vector3(x, y, BezelZ(y) - 0.0012f - Mathf.Sin(Lift * Mathf.Deg2Rad) * Side * 0.5f);
            go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -0.2f, 0.98f)) * Quaternion.Euler(Lift, 0f, roll);
            papers.Add(go);
            var card = Quad(go.transform, "Card", Vector3.zero, new Vector2(Side, Side), paper, new Rect(0f, 0f, 1f, 1f));
            Stuck.Add(card.transform);
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", ink); tint.SetColor("_Color", ink);
            card.GetComponent<Renderer>().SetPropertyBlock(tint);
            var c = Sheet(go.transform, new Vector3(0f, 0f, -0.0006f), 100f, 100f, Side / 100f);
            var lines = new List<string>();
            foreach (string part in words.Split('\n')) Break(part, lines);
            while (lines.Count > 5) lines.RemoveAt(lines.Count - 1);
            float h = Mathf.Min(24f, 88f / lines.Count), top = 50f - (100f - h * lines.Count) * 0.5f;
            for (int i = 0; i < lines.Count; i++)
            {
                var t = Word(c, lines[i], Mathf.Min(19f, h * 0.86f), new Vector2(0f, top - h * (i + 0.5f)), 90f, new Color(0.10f, 0.13f, 0.38f), FontStyle.BoldAndItalic);
                t.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i % 2 == 0 ? 1.2f : -0.6f);
            }
        }

        /// <summary>A line for a note: up to 11 letters, the rest on the next.</summary>
        static void Break(string text, List<string> into)
        {
            string line = "";
            foreach (string w in text.Split(' '))
            {
                if (line.Length > 0 && line.Length + 1 + w.Length > 11) { into.Add(line); line = ""; }
                line += (line.Length > 0 ? " " : "") + w;
            }
            if (line.Length > 0) into.Add(line);
        }

        RectTransform Sheet(Transform parent, Vector3 at, float w, float h, float scale)
        {
            var go = new GameObject("Ink", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(w, h);
            rt.localScale = Vector3.one * scale;
            rt.localPosition = at;
            rt.localRotation = Quaternion.identity;
            return rt;
        }

        static Text Word(RectTransform on, string words, float size, Vector2 at, float most, Color ink, FontStyle style = FontStyle.Bold)
        {
            var go = new GameObject("Word", typeof(RectTransform));
            go.transform.SetParent(on, false);
            var t = go.AddComponent<Text>();
            t.font = MenuKit.Font; t.text = words; t.fontStyle = style; t.color = ink; t.raycastTarget = false;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.fontSize = Mathf.Max(6, Mathf.RoundToInt(size));
            while (t.fontSize > 7 && t.preferredWidth > most) t.fontSize--;
            t.rectTransform.sizeDelta = new Vector2(most, size * 1.3f);
            t.rectTransform.anchoredPosition = at;
            return t;
        }

        static void Fill(RectTransform on, Vector2 at, Vector2 size, Color c)
        {
            var go = new GameObject("Fill", typeof(RectTransform));
            go.transform.SetParent(on, false);
            var i = go.AddComponent<Image>();
            i.color = c; i.raycastTarget = false;
            i.rectTransform.sizeDelta = size;
            i.rectTransform.anchoredPosition = at;
        }

        /// <summary>This month on the wall: weeks from Sunday, what is over is struck out, today is ringed, race days are amber.</summary>
        void Calendar(LifeState s, Vector3 at, float scale)
        {
            const float W = 320f, H = 392f;
            var go = new GameObject("WallCalendar");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, -0.8f);
            go.transform.localScale = Vector3.one * scale;
            papers.Add(go);
            var card = Quad(go.transform, "Card", Vector3.zero, new Vector2(W, H) * 0.0005f, paper, new Rect(0f, 0f, 1f, 1f));
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", new Color(0.90f, 0.87f, 0.79f)); tint.SetColor("_Color", new Color(0.90f, 0.87f, 0.79f));
            card.GetComponent<Renderer>().SetPropertyBlock(tint);
            var c = Sheet(go.transform, new Vector3(0f, 0f, -0.0008f), W, H, 0.0005f);
            Color dark = new Color(0.13f, 0.11f, 0.10f), red = new Color(0.62f, 0.10f, 0.09f), dim = new Color(0.45f, 0.41f, 0.36f);
            Fill(c, new Vector2(0f, H * 0.5f - 36f), new Vector2(W - 12f, 60f), red);
            Word(c, LifeRules.MonthNames[LifeRules.MonthOf(s.day) - 1], 40f, new Vector2(0f, H * 0.5f - 36f), W - 40f, new Color(0.95f, 0.91f, 0.82f));
            float cw = (W - 20f) / 7f, ch = 47f, x0 = -W * 0.5f + 10f + cw * 0.5f, y0 = H * 0.5f - 86f;
            for (int k = 0; k < 7; k++) Word(c, "SMTWTFS"[k].ToString(), 21f, new Vector2(x0 + cw * k, y0), cw, k == 0 ? red : dim);
            int firstDay = s.day - LifeRules.DayOfMonth(s.day) + 1, n = LifeRules.DaysInMonth(s.day);
            int lead = (int)LifeRules.DateOf(firstDay).DayOfWeek;
            var races = new HashSet<int>();
            if (s.bookings != null) foreach (var b in s.bookings) if (b != null) races.Add(b.day);
            for (int d = 0; d < n; d++)
            {
                int day = firstDay + d, cell = lead + d;
                var p = new Vector2(x0 + cw * (cell % 7), y0 - 38f - ch * (cell / 7));
                if (races.Contains(day)) Fill(c, p, new Vector2(cw - 4f, ch - 6f), new Color(0.93f, 0.68f, 0.26f));
                if (day == s.day)
                {
                    foreach (var (a, z) in new[] { (new Vector2(0f, 19f), new Vector2(40f, 3.5f)), (new Vector2(0f, -19f), new Vector2(40f, 3.5f)), (new Vector2(19f, 0f), new Vector2(3.5f, 40f)), (new Vector2(-19f, 0f), new Vector2(3.5f, 40f)) })
                        Fill(c, p + a, z, red);
                }
                Word(c, (d + 1).ToString(), 25f, p, cw, day < s.day ? dim : cell % 7 == 0 ? red : dark);
                if (day < s.day) Word(c, "/", 34f, p, cw, new Color(0.45f, 0.10f, 0.09f, 0.75f), FontStyle.Normal);
            }
        }
    }
}

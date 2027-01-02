using System;
using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.People
{
    /// <summary>
    /// A PERSON THE PLAYER MADE (owner, 2026-12-31: "Can you add the Character Creator I made in Codex?"): his wardrobe Creator_v22 (18 faces, 34 heads
    /// of hair, tops, bottoms, shoes, hats, glasses and extras, two colors a piece, three frames, height, weight, skin) put together to ONE figure of the
    /// kit under the number <see cref="Id"/>. So everything that knows a ready figure knows this one: the page, the wheel, a meet; same bones, same
    /// movements, same skin shader. The wardrobe is made ready outside the project (people151 wearmaps.py, wearkit.py) and staged with the rest of the
    /// kit; without it <see cref="Ready"/> is false and he picks one of the ready people as before.
    ///
    /// WHAT IS READ. Nothing until somebody asks (<see cref="Come"/>): then the shapes (one file), the movements of 27 bodies (one file) and three
    /// pictures for each piece he wears. The pieces' colors are mixed by the graphics card (Hidden/PSX/Wear) into one picture for the whole person.
    /// </summary>
    public static partial class Wear
    {
        public const int Id = 1000, Slots = 8, Face = 0, Hair = 1, Top = 2, Bottom = 3, Shoes = 4, Hat = 5, Glasses = 6, Extra = 7;
        /// <summary>After the eight pieces he picks: his hands (bare or in the gloves that go with a top) and what is round a wrist.</summary>
        internal const int HandL = 8, HandR = 9, Wrist = 10, Parts = 11;
        public const int LowCm = 150, HighCm = 205, LeanBy = -65, HeavyBy = 100;
        const uint Magic = 0x52414557;
        const int Cell = 528, Rim = 8, WideCells = 4, HighCells = 2, Bodies = 27;
        static readonly int[] Heights = { 150, 175, 205 }, Weights = { -65, 0, 100 };

        /// <summary>A look as the wardrobe's own program writes it (format 6): the same names, so a file saved there can be read here.</summary>
        [Serializable]
        public sealed partial class Look
        {
            public int version = 6, frame, height = 175, weight;
            public string face = "", hair = "", top = "", bottom = "", shoes = "", hat = "", glasses = "", extra = "", beard = "";
            public string skinColor = "", hairColor = "", topColor = "", bottomColor = "", shoesColor = "", hatColor = "", glassesColor = "", extraColor = "", beardColor = "";
            public string topSecondary = "", bottomSecondary = "", shoesSecondary = "", hatSecondary = "", extraSecondary = "";

            public Look Copy() => (Look)MemberwiseClone();
            public string Json => JsonUtility.ToJson(this);
            public string Piece(int slot) { switch (slot) { case Face: return face; case Hair: return hair; case Top: return top; case Bottom: return bottom; case Shoes: return shoes; case Hat: return hat; case Glasses: return glasses; default: return extra; } }
            public void Piece(int slot, string id) { switch (slot) { case Face: face = id; break; case Hair: hair = id; break; case Top: top = id; break; case Bottom: bottom = id; break; case Shoes: shoes = id; break; case Hat: hat = id; break; case Glasses: glasses = id; break; default: extra = id; break; } }
            /// <summary>The color of a piece ("" = as it was sewn); the face's is the skin.</summary>
            public string Color(int slot, bool second)
            {
                if (second) switch (slot) { case Top: return topSecondary; case Bottom: return bottomSecondary; case Shoes: return shoesSecondary; case Hat: return hatSecondary; case Extra: return extraSecondary; default: return ""; }
                switch (slot) { case Face: return skinColor; case Hair: return hairColor; case Top: return topColor; case Bottom: return bottomColor; case Shoes: return shoesColor; case Hat: return hatColor; case Glasses: return glassesColor; default: return extraColor; }
            }
            public void Color(int slot, bool second, string c)
            {
                if (second) switch (slot) { case Top: topSecondary = c; return; case Bottom: bottomSecondary = c; return; case Shoes: shoesSecondary = c; return; case Hat: hatSecondary = c; return; case Extra: extraSecondary = c; return; default: return; }
                switch (slot) { case Face: skinColor = c; break; case Hair: hairColor = c; break; case Top: topColor = c; break; case Bottom: bottomColor = c; break; case Shoes: shoesColor = c; break; case Hat: hatColor = c; break; case Glasses: glassesColor = c; break; default: extraColor = c; break; }
            }
        }

        public sealed class Piece
        {
            public int slot, at, corners, turns, topAt = -1; public string id, name, first, second, firstDye, secondDye; public Vector3 tone; public float mid, mid2, bridge; public bool two, tucks, drapes, legs, gloves, sleeve; public string band; public float fabric;
            internal Vector3[] v, n, tuck; internal Vector2[] uv; internal float[] grow; internal BoneWeight[] w; internal ushort[] idx; internal float[][] drape; internal ushort[] weld; internal int solid, front, flags; internal Vector3[] mm; internal (int at, int hand, Vector3 mm)[] ring;
        }

        // ---- the wardrobe ----------------------------------------------------------------------------------------------------------------
        static byte[] shapes, moves; static ResourceRequest shapesCome, movesCome;
        static readonly List<Piece> pieces = new List<Piece>(); static readonly Dictionary<string, Piece> byId = new Dictionary<string, Piece>();
        static readonly List<Piece>[] rack = new List<Piece>[Parts];
        static Vector3[] boneAt; static float[] boneGrow; static int bones, neckBone, headBone, chestBone, hipBone; static float eyeAt;
        static (int kind, int frames, int fps)[] loops; static int frameSum;

        /// <summary>The wardrobe was staged into this build (kit.txt says so; the wardrobe itself is not read for it).</summary>
        public static bool Ready => PeopleKit.HasWear;

        /// <summary>All pieces of a slot, once the wardrobe is read (the page reads it).</summary>
        public static IReadOnlyList<Piece> Rack(int slot) => rack[slot];
        public static Piece Find(string id) => !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var p) ? p : null;

        /// <summary>One frame of the reading. True: shapes and movements are here.</summary>
        static bool Open(bool now)
        {
            if (shapes != null && moves != null) return true; if (!Ready) return false;
            if (now)
            {
                if (shapes == null) { var t = Resources.Load<TextAsset>("People/wear"); if (t == null) return false; shapes = t.bytes; Resources.UnloadAsset(t); Index(); }
                if (moves == null) { var t = Resources.Load<TextAsset>("People/wearmoves"); if (t == null) return false; moves = t.bytes; Resources.UnloadAsset(t); }
                return true;
            }
            if (shapesCome == null) { shapesCome = Resources.LoadAsync<TextAsset>("People/wear"); movesCome = Resources.LoadAsync<TextAsset>("People/wearmoves"); return false; }
            if (shapes == null) { if (!shapesCome.isDone) return false; if (shapesCome.asset is TextAsset t) { shapes = t.bytes; Resources.UnloadAsset(t); Index(); } return false; }
            if (moves == null && movesCome.isDone && movesCome.asset is TextAsset m) { moves = m.bytes; Resources.UnloadAsset(m); }
            return false;
        }

        static void Index()
        {
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(shapes)))
            {
                if (r.ReadUInt32() != Magic || r.ReadInt32() != 2) throw new Exception("not this build's wardrobe");
                bones = r.ReadInt32(); neckBone = r.ReadInt32(); headBone = r.ReadInt32(); chestBone = r.ReadInt32(); hipBone = r.ReadInt32(); eyeAt = r.ReadSingle();
                boneAt = new Vector3[bones]; boneGrow = new float[bones * 6]; for (int i = 0; i < bones; i++) { boneAt[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); for (int k = 0; k < 6; k++) boneGrow[i * 6 + k] = r.ReadSingle(); }
                loops = new (int, int, int)[r.ReadInt32()]; frameSum = 0; for (int i = 0; i < loops.Length; i++) { loops[i] = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32()); frameSum += loops[i].frames; }
                pieces.Clear(); byId.Clear(); for (int s = 0; s < Parts; s++) rack[s] = new List<Piece>(); int n = r.ReadInt32(), tops = 0;
                for (int i = 0; i < n; i++)
                {
                    var p = new Piece { slot = r.ReadInt32(), id = r.ReadString(), name = r.ReadString(), first = r.ReadString(), second = r.ReadString(), firstDye = r.ReadString(), secondDye = r.ReadString(), band = r.ReadString(), fabric = r.ReadSingle(), tone = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), mid = r.ReadSingle(), mid2 = r.ReadSingle(), bridge = r.ReadSingle(), corners = r.ReadInt32(), turns = r.ReadInt32() };
                    int flags = r.ReadInt32(); p.tucks = (flags & 1) != 0; p.drapes = (flags & 2) != 0; p.legs = (flags & 4) != 0; p.gloves = (flags & 64) != 0; p.sleeve = (flags & 128) != 0; p.flags = flags; p.two = p.mid2 > 0f; p.at = r.ReadInt32(); if (p.slot == Top) p.topAt = tops++;
                    pieces.Add(p); byId[p.id] = p; rack[p.slot].Add(p);
                }
                topCount = tops;
            }
        }
        static int topCount;

        static void Unpack(Piece p)
        {
            if (p.v != null) return;
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(shapes, p.at, shapes.Length - p.at)))
            {
                int n = p.corners; const float Small = 1f / 20000f; p.v = new Vector3[n]; p.n = new Vector3[n]; p.uv = new Vector2[n]; p.grow = new float[n * 6]; p.w = new BoneWeight[n];
                for (int i = 0; i < n; i++)
                {
                    p.v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); p.n[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()).normalized;
                    for (int k = 0; k < 6; k++) p.grow[i * 6 + k] = r.ReadInt16() * Small;
                    ref var w = ref p.w[i]; w.boneIndex0 = r.ReadByte(); w.boneIndex1 = r.ReadByte(); w.boneIndex2 = r.ReadByte(); w.boneIndex3 = r.ReadByte(); w.weight0 = r.ReadByte() / 255f; w.weight1 = r.ReadByte() / 255f; w.weight2 = r.ReadByte() / 255f; w.weight3 = r.ReadByte() / 255f;
                }
                p.idx = new ushort[p.turns]; for (int i = 0; i < p.turns; i++) p.idx[i] = r.ReadUInt16();
                if (p.tucks) { p.tuck = new Vector3[n]; for (int i = 0; i < n; i++) p.tuck[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * Small; }
                if (p.drapes) { p.drape = new float[topCount][]; for (int t = 0; t < topCount; t++) { p.drape[t] = new float[n]; for (int i = 0; i < n; i++) p.drape[t][i] = r.ReadInt16() * Small; } }
                p.front = n; if ((p.flags & 8) != 0) { p.solid = r.ReadInt32(); p.weld = new ushort[n]; for (int i = 0; i < n; i++) p.weld[i] = r.ReadUInt16(); p.front = 0; for (int i = 0; i < p.solid; i++) p.front = Math.Max(p.front, p.idx[i] + 1); }
                if ((p.flags & 16) != 0) { p.mm = new Vector3[n]; for (int i = 0; i < n; i++) p.mm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
                if ((p.flags & 32) != 0) { p.ring = new (int, int, Vector3)[r.ReadInt32()]; for (int i = 0; i < p.ring.Length; i++) p.ring[i] = (r.ReadInt32(), r.ReadInt32(), new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())); }
            }
        }

        // ---- a look that can always be worn ------------------------------------------------------------------------------------------------
        /// <summary>What stands in for a piece this build does not have (the 20-character pack's: the studio's own ones have their places since its version 7).</summary>
        static readonly Dictionary<string, string> instead = new Dictionary<string, string>
        {
            { "hair_NPC12", "hair_pit12" }, { "hair_NPC08", "hair_pit08" }, { "top_NPC01", "top_pit01" }, { "top_NPC04", "top_pit04" }, { "top_NPC08", "top_pit08" }, { "top_NPC13", "top_pit13" }, { "top_NPC15", "top_pit15" }, { "bottom_NPC08", "bottom_pit08" }, { "bottom_NPC13", "bottom_pit13" }, { "bottom_NPC04", "bottom_pit04" }, { "bottom_NPC01", "bottom_pit01" }, { "bottom_NPC07", "bottom_pit07" }, { "bottom_NPC09", "bottom_pit09" }, { "bottom_NPC12", "bottom_pit12" }, { "shoes_NPC13", "shoes_pit13" }, { "shoes_NPC08", "shoes_pit08" }, { "shoes_NPC04", "shoes_pit04" }, { "shoes_NPC09", "shoes_pit09" }, { "shoes_NPC11", "shoes_pit11" }, { "shoes_NPC12", "shoes_pit12" }, { "hat_NPC16", "hat_pit16" }, { "hat_NPC16back", "hat_pit16back" }, { "hat_NPC15", "hat_pit15" }, { "hat_NPC18", "hat_pit18" }, { "extra_NPC06", "extra_pit06" }, { "extra_NPC09", "extra_pit09" },
            { "face_NPC03", "face_058" }, { "face_NPC04", "face_008" }, { "face_NPC06", "face_067" }, { "face_NPC08", "face_016" }, { "face_NPC09", "face_037" }, { "face_NPC12", "face_038" },
        };
        /// <summary>The piece of this build for an id of any build.</summary>
        public static string Instead(string id) => id != null && instead.TryGetValue(id, out var q) ? q : id;
        public static readonly string[] Beards = { "", "stubble", "moustache", "goatee", "beard" }, BeardNames = { "CLEAN-SHAVEN", "STUBBLE", "MOUSTACHE", "GOATEE", "FULL BEARD" };

        /// <summary>Any text to a look that can be worn: what is missing, unknown or of another build becomes something this wardrobe has. Never throws.</summary>
        public static Look Read(string json)
        {
            Look l = null; if (!string.IsNullOrEmpty(json)) try { l = JsonUtility.FromJson<Look>(json); } catch (Exception) { l = null; }
            return Fit(l ?? ReadyLooks[0].look.Copy());
        }
        /// <summary>The same for a look already read; the pieces are checked once the wardrobe is (they are again when he is put together).</summary>
        static Look Fit(Look l)
        {
            // (looks from the wardrobe's older programs: a hat was a kind of hair, the first color was the cuffs')
            if (l.version == 3 || l.version == 4) { if (l.top == "top_079" && string.IsNullOrEmpty(l.topSecondary)) { l.topSecondary = l.topColor; l.topColor = ""; } }
            l.version = 6; l.figure = Mathf.Clamp(l.figure, 0, 2); if (l.bustSupport < 0 || l.bustSupport > 2) l.bustSupport = 0; for (int k = 0; k < Dials; k++) { int d = l.Dial(k); if (d < -100 || d > 100) l.Dial(k, Mathf.Clamp(d, -100, 100)); } if (l.hands != "bare" && l.hands != "glove") l.hands = ""; if (l.band != "watch.L" && l.band != "band.R" && l.band != "none") l.band = "";
            l.frame = Mathf.Clamp(l.frame, 0, 2); l.height = l.height <= 0 ? 175 : Mathf.Clamp(l.height, LowCm, HighCm); l.weight = Mathf.Clamp(l.weight, LeanBy, HeavyBy);
            if (pieces.Count > 0)
                for (int s = 0; s < Slots; s++)
                {
                    string id = l.Piece(s) ?? ""; if (s >= Hat && id == "") continue;
                    if (!byId.ContainsKey(id)) { if (instead.TryGetValue(id, out var q) && byId.ContainsKey(q)) id = q; else id = s >= Hat ? "" : rack[s].Count > 0 ? rack[s][0].id : ""; }
                    var p = Find(id); if (p != null && p.slot != s) id = s >= Hat ? "" : rack[s][0].id; l.Piece(s, id);
                }
            for (int s = 0; s < Slots; s++) { l.Color(s, false, Hex(l.Color(s, false))); l.Color(s, true, Hex(l.Color(s, true))); }
            l.beardColor = Hex(l.beardColor); if (l.hairColor == "") l.hairColor = "#292424"; if (l.beardColor == "") l.beardColor = l.hairColor; if (Array.IndexOf(Beards, l.beard) < 0) l.beard = "";
            if (l.skinColor == "") { var f = Find(l.face); l.skinColor = f != null ? Hex(f.tone) : Tones[2]; }
            return l;
        }
        static string Hex(string c) => !string.IsNullOrEmpty(c) && c.Length == 7 && c[0] == '#' && ColorUtility.TryParseHtmlString(c, out _) ? c.ToLowerInvariant() : "";
        static string Hex(Vector3 rgb) => "#" + ((int)rgb.x).ToString("x2") + ((int)rgb.y).ToString("x2") + ((int)rgb.z).ToString("x2");
        public static Color Ink(string hex, Color or) => !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : or;

        // ---- he comes --------------------------------------------------------------------------------------------------------------------
        sealed class Cloth { public string id; public ResourceRequest[] come; public Texture2D c, m, s; public int used; public bool Here => c != null && m != null && s != null; }
        static readonly Dictionary<string, Cloth> cloths = new Dictionary<string, Cloth>(); static int clock;
        /// <summary>How many pieces' pictures stay in memory while the page is up (0.8 MB each).</summary>
        const int KeepCloths = 26;

        static bool Fetch(string id, bool now)
        {
            if (!cloths.TryGetValue(id, out var c)) cloths[id] = c = new Cloth { id = id }; c.used = ++clock; if (c.Here) return true;
            if (now) { c.c = Resources.Load<Texture2D>("People/wc_" + id); c.m = Resources.Load<Texture2D>("People/wm_" + id); c.s = Resources.Load<Texture2D>("People/ws_" + id); c.come = null; return c.Here; }
            if (c.come == null) { c.come = new ResourceRequest[3]; for (int i = 0; i < 3; i++) c.come[i] = Resources.LoadAsync<Texture2D>("People/" + "wc_wm_ws_".Substring(i * 3, 3) + id); return false; }
            foreach (var q in c.come) if (!q.isDone) return false;
            c.c = c.come[0].asset as Texture2D; c.m = c.come[1].asset as Texture2D; c.s = c.come[2].asset as Texture2D; c.come = null; return c.Here;
        }

        static void Trim(Look l, int keep)
        {
            if (Shop || cloths.Count <= keep) return; var old = new List<Cloth>(cloths.Values); old.Sort((a, b) => a.used.CompareTo(b.used));
            foreach (var c in old)
            {
                if (cloths.Count <= keep) return; bool worn = false; if (l != null) for (int s = 0; s < Parts; s++) worn |= Part(l, s) == c.id; if (worn || c.come != null) continue;
                foreach (var t in new[] { c.c, c.m, c.s }) if (t != null) Resources.UnloadAsset(t); cloths.Remove(c.id);
            }
        }

        /// <summary>The look the page is working on; null: the career's own.</summary>
        public static Look Draft;
        /// <summary>What <see cref="Id"/> looks like now.</summary>
        static Look Now()
        {
            if (Draft != null) return Draft; var s = LifeSimManager.State; string j = s != null && s.person != null ? s.person.wear : null; if (j == null) j = "";
            if (careers == null || careersOf != j) { careers = Read(j); careersOf = j; }
            return careers;
        }
        static Look careers; static string careersOf;

        static PeopleKit.Figure fig; static Look on; static readonly RenderTexture[] sheet = new RenderTexture[4];
        /// <summary>He is put together as he is asked for now.</summary>
        public static bool Dressed => fig != null && on != null && Same(on, Now()) && Whole();
        static bool Whole() { foreach (var t in sheet) if (t == null || !t.IsCreated()) return false; return true; }
        static bool Same(Look a, Look b) => a == b || a.Json == b.Json;

        /// <summary>One frame of his coming (files in the background, then one frame of putting him together). True: he is in the kit as he is asked for.</summary>
        public static bool Come(bool now = false)
        {
            if (!Ready) return true; if (Dressed) return true;
            try
            {
                if (!Open(now)) return false; var l = Fit(Now()); bool all = true; for (int s = 0; s < Parts; s++) if (Part(l, s) != "") all &= Fetch(Part(l, s), now);
                if (!all && !now) return false; var w = System.Diagnostics.Stopwatch.StartNew(); Dress(l); DressMs = (float)w.Elapsed.TotalMilliseconds; Trim(l, Draft != null ? KeepCloths : 0); if (Draft == null) Shut(); return true;
            }
            catch (Exception e) { Debug.LogWarning("People: the made person cannot be put together (" + e.Message + ")"); PeopleKit.Give(Id, null); return true; }
        }

        /// <summary>For the pictures: somebody made of <paramref name="l"/> beside him, under an id of his own above <see cref="Id"/>; he stays as he is.</summary>
        public static PeopleKit.Figure Aside(Look l, int id)
        {
            var f0 = fig; var o0 = on; var s0 = (RenderTexture[])sheet.Clone(); fig = null; on = null; Array.Clear(sheet, 0, 4); Open(true); Fit(l); for (int s = 0; s < Parts; s++) if (Part(l, s) != "") Fetch(Part(l, s), true); Dress(l);
            var f = fig; f.id = id; fig = f0; on = o0; Array.Copy(s0, sheet, 4); PeopleKit.Give(Id, f0); PeopleKit.Give(id, f); return f;
        }

        /// <summary>The page has gone: the wardrobe is let go; what he wears was mixed into his own pictures.</summary>
        public static void Close() { Trim(null, 0); Shut(); }
        /// <summary>Stages that show him now.</summary>
        internal static int Users;
        static void Shut() { moves = null; movesCome = null; shapes = null; shapesCome = null; foreach (var p in pieces) { p.v = p.n = p.tuck = null; p.uv = null; p.grow = null; p.w = null; p.idx = null; p.drape = null; p.weld = null; p.mm = null; p.ring = null; } }

        /// <summary>The kit let go of him (a new scene).</summary>
        internal static void Gone(PeopleKit.Figure f) { if (f != fig) return; fig = null; on = null; for (int i = 0; i < 4; i++) { if (sheet[i] != null) { sheet[i].Release(); Kill(sheet[i]); } sheet[i] = null; } }
        static void Kill(UnityEngine.Object o) { if (o == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        // ---- putting him together ----------------------------------------------------------------------------------------------------------
        /// <summary>The piece in any of the eleven parts of the figure, "" for none.</summary>
        static string Part(Look l, int s)
        {
            if (s < Slots) return l.Piece(s); var top = Find(l.top); if (s < Wrist) return (l.hands == "glove" || l.hands != "bare" && top != null && top.gloves ? "glove_" : "hand_") + (s == HandL ? "L" : "R");
            string b = l.band == "" ? top != null ? top.band : "" : l.band == "none" ? "" : l.band.Replace('.', '_'); return b == "" || top != null && top.sleeve || Find(b) == null ? "" : b;
        }
        static string Tint(Look l, int s, bool second) => s < Slots ? l.Color(s, second) : "";
        static bool SameBody(Look a, Look b) { if (a.frame != b.frame || a.height != b.height || a.weight != b.weight || a.figure != b.figure || a.bustSupport != b.bustSupport) return false; for (int k = 0; k < Dials; k++) if (a.Dial(k) != b.Dial(k)) return false; return true; }
        /// <summary>Where a part's picture lies in his: 4 x 2 cells; the glasses (one plain color), the hands and the wrist share the glasses' cell.</summary>
        static Rect Spot(int s) { int c = s < Slots ? s : Glasses; var r = new Rect((c % WideCells) / (float)WideCells, (HighCells - 1 - c / WideCells) / (float)HighCells, 1f / WideCells, 1f / HighCells); if (c != Glasses) return r; int q = s < Slots ? 0 : s - HandL + 1; return new Rect(r.x + (q & 1) * r.width * 0.5f, r.y + (q >> 1) * r.height * 0.5f, r.width * 0.5f, r.height * 0.5f); }

        /// <summary>The bodies of the movements (made with the wardrobe's format 5): where their bones were.</summary>
        static float Wide5(Look l) => 0.875f * Mathf.Pow(l.height / 175f, 0.4f);
        static Vector3 Place5(Vector3 p, float[] grow, int g, Look l, float wide, float lift)
        {
            float x = p.x, y = p.y; if (l.frame != 0) { int j = g + (l.frame - 1) * 2; x += grow[j]; y += grow[j + 1]; }
            x += grow[g + 4] * l.weight * 0.01f; y += grow[g + 5] * l.weight * 0.01f; return new Vector3(-x * wide, High(p.z + lift, wide, l), -y * wide);
        }

        static void Dress(Look l)
        {
            bool shape = fig == null || on == null || !SameBody(on, l); for (int s = 0; s < Parts && !shape; s++) shape = Part(on, s) != Part(l, s);
            if (shape) Shape(l);
            Paint(l, fig.color == null || !Whole() ? null : on);
            fig.color = sheet[0]; fig.relief = sheet[1]; fig.rough = sheet[2]; fig.shade = sheet[3]; on = l.Copy(); PeopleKit.Give(Id, fig);
        }

        static void Shape(Look l)
        {
            float wide = Wide(l); var body = new Build(l); int nv = 0, ni = 0; var worn = new Piece[Parts]; for (int s = 0; s < Parts; s++) { var p = worn[s] = Find(Part(l, s)); if (p == null) continue; Unpack(p); nv += p.corners; ni += p.turns; }
            var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv]; var w = new BoneWeight[nv]; var tri = new int[ni]; int a = 0, t = 0; float top = 0f;
            var at = new Vector3[bones]; for (int i = 0; i < bones; i++) at[i] = i < Limbs.FingersL ? Place(boneAt[i], boneGrow, i * 6, l, body, false, 0f) : Metric(at, i == Limbs.FingersL ? Limbs.HandL : Limbs.HandR, boneAt[i], body);
            for (int s = 0; s < Parts; s++)
            {
                var p = worn[s]; if (p == null) continue; bool tuck = p.tuck != null && (s == Hair ? worn[Hat] != null : s == Shoes && worn[Bottom] != null && worn[Bottom].legs); var drape = p.drape != null && worn[Top] != null ? p.drape[worn[Top].topAt] : null; var spot = Spot(s); bool head = s == Hair || s == Hat || s == Glasses; float cloth = s == Extra ? worn[Top] != null ? worn[Top].fabric : 0f : s == Top && p.fabric >= 1f && worn[Bottom] != null && worn[Bottom].fabric < -1.5f ? 1.02f : p.fabric;
                for (int i = 0; i < p.corners; i++)
                {
                    var b = p.v[i]; if (tuck) b += p.tuck[i]; if (s == Glasses && worn[Face] != null) { b.y += worn[Face].bridge + 0.116f; b.x *= 0.94f; } if (drape != null) b.y += drape[i];
                    var q = p.mm != null ? Metric(at, s == HandL || s == Wrist && p.v[i].x > 0f ? Limbs.HandL : Limbs.HandR, p.mm[i], body) : Place(b, p.grow, i * 6, l, body, head, cloth);
                    v[a + i] = q; if (q.y > top) top = q.y; n[a + i] = new Vector3(-p.n[i].x, p.n[i].z, -p.n[i].y);
                    uv[a + i] = new Vector2(spot.x + spot.width * (Rim + p.uv[i].x * (Cell - 2 * Rim)) / Cell, spot.y + spot.height * (Rim + p.uv[i].y * (Cell - 2 * Rim)) / Cell); w[a + i] = p.w[i];
                }
                if (p.ring != null) foreach (var k in p.ring) v[a + k.at] = Metric(at, k.hand, k.mm, body);
                Relight(p, body, v, n, a);
                for (int i = 0; i < p.turns; i++) tri[t + i] = a + p.idx[i]; a += p.corners; t += p.turns;
            }
            var f = fig ?? new PeopleKit.Figure { id = Id }; fig = f; f.bones = bones; f.neck = neckBone; f.head = headBone; f.chest = chestBone; f.pelvis = hipBone; f.top = top; f.at = at;
            f.crown = Place(new Vector3(0f, 0.0627f, eyeAt), new float[6], 0, l, body, true, 0f).y + 0.118f * wide;
            if (f.loops == null || on == null || !SameBody(on, l)) f.loops = Blend(l, at);
            f.Renew(v, n, uv, w, tri);
        }

        /// <summary>The movements of his body out of those of the eight bodies round it (he is one of three frames, between three heights and three weights).</summary>
        static PeopleKit.Loop[] Blend(Look l, Vector3[] rest)
        {
            int hi = l.height < Heights[1] ? 0 : 1, wi = l.weight < Weights[1] ? 0 : 1; float kh = Mathf.InverseLerp(Heights[hi], Heights[hi + 1], l.height), kw = Mathf.InverseLerp(Weights[wi], Weights[wi + 1], l.weight);
            int one = frameSum * bones * 7; var from = new int[4]; var share = new[] { (1f - kh) * (1f - kw), (1f - kh) * kw, kh * (1f - kw), kh * kw };
            for (int c = 0; c < 4; c++) from[c] = (l.frame * 9 + (hi + (c >> 1)) * 3 + wi + (c & 1)) * one * 2;
            var o = new PeopleKit.Loop[loops.Length]; int at = 0; var sum = new float[7];
            for (int i = 0; i < loops.Length; i++)
            {
                var L = o[i] = new PeopleKit.Loop { kind = loops[i].kind, frames = loops[i].frames, fps = loops[i].fps, d = new short[loops[i].frames * bones * 7] };
                for (int b = 0; b < L.d.Length; b += 7, at += 14)
                {
                    float fx = 0f, fy = 0f, fz = 0f, fw = 0f; for (int k = 0; k < 7; k++) sum[k] = 0f;
                    for (int c = 0; c < 4; c++)
                    {
                        float s = share[c]; if (s <= 0f) continue; int p = from[c] + at; for (int k = 0; k < 3; k++) sum[k] += s * (short)(moves[p + k * 2] | moves[p + k * 2 + 1] << 8);
                        float x = (short)(moves[p + 6] | moves[p + 7] << 8), y = (short)(moves[p + 8] | moves[p + 9] << 8), z = (short)(moves[p + 10] | moves[p + 11] << 8), w = (short)(moves[p + 12] | moves[p + 13] << 8);
                        if (fx * x + fy * y + fz * z + fw * w < 0f) s = -s; fx += s * x; fy += s * y; fz += s * z; fw += s * w;
                    }
                    float m = 32767f / Mathf.Max(1f, Mathf.Sqrt(fx * fx + fy * fy + fz * fz + fw * fw)); for (int k = 0; k < 3; k++) L.d[b + k] = (short)Mathf.RoundToInt(sum[k]);
                    L.d[b + 3] = (short)Mathf.RoundToInt(fx * m); L.d[b + 4] = (short)Mathf.RoundToInt(fy * m); L.d[b + 5] = (short)Mathf.RoundToInt(fz * m); L.d[b + 6] = (short)Mathf.RoundToInt(fw * m);
                }
                Stand(L, l, rest);
            }
            return o;
        }

        /// <summary>A loop for these bones: every turn as it is, each bone on the one before it, and the soles as near the floor as they were.</summary>
        static void Stand(PeopleKit.Loop L, Look l, Vector3[] rest)
        {
            const float Unit = 14000f, Turn = 1f / 32767f; float wide = Wide5(l), was = 9f, now = 9f; var p = new Vector3[bones]; var q = new Quaternion[bones]; float FootWas(int b) => Place5(boneAt[b], boneGrow, b * 6, l, wide, 0f).y; float oldL = FootWas(Limbs.FootL), oldR = FootWas(Limbs.FootR);
            for (int pass = 0; pass < 2; pass++)
            {
                float lift = pass == 0 ? 0f : was - now;
                for (int f = 0, at = 0; f < L.frames; f++, at += bones * 7)
                {
                    if (pass == 0) was = Mathf.Min(was, Mathf.Min(L.d[at + Limbs.FootL * 7 + 1] / Unit - oldL, L.d[at + Limbs.FootR * 7 + 1] / Unit - oldR));
                    for (int b = 0; b < bones; b++)
                    {
                        int k = at + b * 7; q[b] = new Quaternion(L.d[k + 3] * Turn, L.d[k + 4] * Turn, L.d[k + 5] * Turn, L.d[k + 6] * Turn).normalized; int up = Limbs.Parent[b];
                        p[b] = up > 0 ? p[up] + q[up] * (rest[b] - rest[up]) : new Vector3(L.d[k], L.d[k + 1], L.d[k + 2]) / Unit + new Vector3(0f, lift, 0f);
                        if (pass == 1) for (int c = 0; c < 3; c++) L.d[k + c] = (short)Mathf.Clamp(Mathf.RoundToInt(p[b][c] * Unit), -32767, 32767);
                    }
                    now = Mathf.Min(now, Mathf.Min(p[Limbs.FootL].y - rest[Limbs.FootL].y, p[Limbs.FootR].y - rest[Limbs.FootR].y));
                }
            }
        }

        // ---- his one picture ---------------------------------------------------------------------------------------------------------------
        static Material mixer; static CommandBuffer orders; static MaterialPropertyBlock block;
        static readonly int CId = Shader.PropertyToID("_WearC"), MId = Shader.PropertyToID("_WearM"), SId = Shader.PropertyToID("_WearS"), CellId = Shader.PropertyToID("_Cell"), GutterId = Shader.PropertyToID("_Gutter"), ToneId = Shader.PropertyToID("_Tone"), SkinId = Shader.PropertyToID("_Skin"),
            DyeId = Shader.PropertyToID("_Dye"), Dye2Id = Shader.PropertyToID("_Dye2"), MidId = Shader.PropertyToID("_Mid"), BeardId = Shader.PropertyToID("_Beard"), BeardInkId = Shader.PropertyToID("_BeardInk"), KindId = Shader.PropertyToID("_Kind");

        static void Sheets()
        {
            if (Whole()) return; int w = Cell * WideCells, h = Cell * HighCells; var kinds = new[] { RenderTextureFormat.ARGB32, RenderTextureFormat.RG16, RenderTextureFormat.R8, RenderTextureFormat.R8 };
            for (int i = 0; i < 4; i++)
            {
                if (sheet[i] != null) { if (!sheet[i].IsCreated()) sheet[i].Create(); continue; }
                var kind = SystemInfo.SupportsRenderTextureFormat(kinds[i]) ? kinds[i] : RenderTextureFormat.ARGB32;
                sheet[i] = new RenderTexture(w, h, 0, kind, i == 0 ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear) { name = "Made person " + "cnro"[i], useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = i == 0 ? 4 : 1, hideFlags = HideFlags.DontSave }; sheet[i].Create();
            }
        }

        /// <summary>Only the cells that changed since <paramref name="was"/> are drawn (null: all).</summary>
        static void Paint(Look l, Look was)
        {
            if (mixer == null) { var sh = Shader.Find("Hidden/PSX/Wear"); if (sh == null) throw new Exception("no shader"); mixer = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; }
            Sheets(); if (orders == null) orders = new CommandBuffer { name = "Made person" }; if (block == null) block = new MaterialPropertyBlock(); orders.Clear(); bool skin = was == null || was.skinColor != l.skinColor, any = false, relief = false; int drawn = 0;
            for (int s = 0; s < Parts; s++)
            {
                var p = Find(Part(l, s)); if (p == null) continue; bool piece = was == null || Part(was, s) != Part(l, s), face = s == Face;
                bool dyes = piece || Tint(was, s, false) != Tint(l, s, false) || Tint(was, s, true) != Tint(l, s, true) || skin || face && (was.beard != l.beard || was.beardColor != l.beardColor || was.hairColor != l.hairColor); if (!dyes) continue; if (!Fetch(p.id, true)) continue; var c = cloths[p.id]; any = true; relief |= piece; drawn++;
                block.Clear(); block.SetTexture(CId, c.c); block.SetTexture(MId, c.m); block.SetTexture(SId, c.s); var spot = Spot(s); block.SetVector(CellId, new Vector4(spot.x, spot.y, spot.width, spot.height)); block.SetVector(GutterId, new Vector4(Cell / (float)(Cell - 2 * Rim), Rim / (float)(Cell - 2 * Rim), 0f, 0f));
                Color ink = Ink(Tint(l, s, false), Color.white), ink2 = Ink(Tint(l, s, true), Color.white), own = Ink(l.skinColor, Color.white); bool d1 = !face && Tint(l, s, false) != "", d2 = !face && Tint(l, s, true) != "" && p.two; if (face) { ink2 = Ink(l.hairColor, Color.black); d2 = l.hairColor != ""; }
                block.SetVector(ToneId, new Vector4(Mathf.Max(1f, p.tone.x), Mathf.Max(1f, p.tone.y), Mathf.Max(1f, p.tone.z), 0f) / 255f); block.SetVector(SkinId, new Vector4(own.r, own.g, own.b, p.tone.x > 0f ? 1f : 0f)); block.SetVector(DyeId, new Vector4(ink.r, ink.g, ink.b, d1 ? 1f : 0f)); block.SetVector(Dye2Id, new Vector4(ink2.r, ink2.g, ink2.b, d2 ? 1f : 0f));
                block.SetVector(MidId, new Vector4(Mathf.Max(1f, p.mid), Mathf.Max(1f, p.mid2), 0f, 0f) / 255f); var bi = Ink(l.beardColor, Color.black); block.SetVector(BeardInkId, new Vector4(bi.r, bi.g, bi.b, 1f));
                block.SetVector(BeardId, l.beard == "moustache" ? new Vector4(1f, 0f, 0f, 0f) : l.beard == "goatee" ? new Vector4(0f, 1f, 0f, 0f) : l.beard == "beard" ? new Vector4(0f, 0f, 1f, 0f) : l.beard == "stubble" ? new Vector4(0f, 0f, 0.46f, 0f) : Vector4.zero); block.SetFloat(KindId, face ? 1f : 0f);
                for (int k = 0; k < (piece ? 4 : 1); k++) { orders.SetRenderTarget(sheet[k], 0); orders.DrawProcedural(Matrix4x4.identity, mixer, k, MeshTopology.Triangles, 6, 1, block); }
            }
            if (!any) return; for (int k = 0; k < (relief ? 4 : 1); k++) orders.GenerateMips(sheet[k]); Graphics.ExecuteCommandBuffer(orders); Drawn = drawn;
        }
        /// <summary>For the checks: pieces drawn the last time.</summary>
        public static int Drawn;
        /// <summary>For the checks: how long this machine's processor took to put him together the last time (one frame of it).</summary>
        public static float DressMs;
        /// <summary>For the checks: his pictures in memory, MB.</summary>
        public static float PicturesMB { get { float b = 0f; foreach (var t in sheet) if (t != null) b += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t); return b / 1048576f; } }

        // ---- ready looks, shuffle, dyes (the wardrobe's own lists; a piece of the 20-character pack has its stand-in) ----------------------------
        public static readonly string[] Tones = { "#efc6aa", "#dca989", "#ca9070", "#b77c59", "#9c6648", "#855239", "#6a432f", "#56372b", "#40291f" };
        public static readonly (string name, string hex)[] Dyes =
        {
            ("ORIGINAL", ""), ("INK", "#242529"), ("GRAPHITE", "#53545b"), ("IVORY", "#e1d8c3"), ("SAND", "#ae8b66"), ("WINE", "#74303c"), ("SCARLET", "#b4473b"), ("OCHRE", "#b78035"), ("PINE", "#395646"), ("PETROL", "#286365"),
            ("NAVY", "#303f59"), ("DENIM", "#547192"), ("PLUM", "#67455d"), ("ROSE", "#b47179"), ("RUST", "#994e30"), ("OLIVE", "#696d48"), ("ICE", "#99acb4"), ("VIOLET", "#6d6087"), ("WHITE", "#efede6"),
        };
        public static readonly string[] HairDyes = { "#231e1f", "#563a32", "#a14d2d", "#d3aa6e", "#aaa090", "#efe1ba", "#52274b", "#a1263e", "#244359", "#395b51", "#d97e98", "#69539a" };
        static readonly string[][] Sets = { new[] { "#384962", "#242529", "#d8d4c9" }, new[] { "#a94134", "#343439", "#392c28" }, new[] { "#395646", "#948061", "#644632" }, new[] { "#437577", "#404e65", "#d9d5cb" }, new[] { "#72455f", "#43404a", "#bca88f" } };

        static Look Row(string f, string h, string t, string b, string s, int frame, int height, int weight, string hair, string hat = "", string glasses = "", string extra = "", string beard = "") => new Look
        {
            frame = frame, height = height, weight = weight, face = "face_" + f, hair = "hair_" + h, top = "top_" + t, bottom = "bottom_" + b, shoes = "shoes_" + s, hairColor = hair, beardColor = hair, beard = beard,
            hat = hat == "" ? "" : "hat_" + hat, glasses = glasses == "" ? "" : "glasses_" + glasses, extra = extra == "" ? "" : "extra_" + extra,
        };
        static readonly Look[] Outfits =
        {
            Row("001", "fade", "001", "001", "001", 0, 178, 4, "#292424"), Row("012", "043", "014", "001", "014", 1, 167, 0, "#3a2524", "", "014"), Row("043", "080", "011", "068", "015", 1, 171, 5, "#422922"), Row("048", "048", "005", "005", "020", 1, 174, -5, "#282427"),
            Row("029", "014", "019", "014", "019", 0, 182, 6, "#372824", "017", "", "", "goatee"), Row("038", "041", "011", "012", "001", 0, 180, 12, "#241e1c", "017", "", "", "beard"), Row("016", "016", "029", "036", "036", 1, 168, 6, "#65412d"), Row("052", "050", "029", "014", "014", 1, 171, -7, "#30262a", "", "", "087"),
            Row("008", "038", "008", "080", "001", 0, 179, 1, "#2c2220", "", "", "", "stubble"), Row("008", "041", "076", "012", "047", 0, 177, 2, "#32251e", "beanie", "", "", "stubble"), Row("009", "035", "045", "068", "052", 1, 168, 3, "#362727"), Row("023", "029", "023", "014", "019", 0, 176, 1, "#40302b", "", "014"),
            Row("050", "045", "005", "080", "020", 1, 173, -3, "#342428"), Row("036", "bald", "019", "001", "015", 0, 181, 27, "#655951", "", "", "", "moustache"), Row("009", "085", "014", "068", "001", 0, 172, 3, "#312522"), Row("001", "shaved", "076", "001", "047", 0, 180, -3, "#262023"),
            Row("012", "085long", "008", "001", "014", 1, 166, 2, "#4d3327"), Row("023", "041", "068", "068", "015", 0, 179, 5, "#302825", "", "", "", "goatee"), Row("067", "052", "011", "080", "036", 1, 166, 2, "#935f3b", "", "", "006"), Row("041", "014", "052", "025", "020", 0, 180, 1, "#463d37", "017", "", "", "stubble"),
            Row("067", "067", "011", "036", "001", 1, 171, -4, "#513428"), Row("048", "033", "045", "014", "014", 1, 170, -7, "#392827"), Row("052", "043", "068", "080", "052", 0, 174, 4, "#372727"), Row("038", "014", "001", "080", "001", 0, 182, 7, "#271f20"),
        };
        static readonly string[] Names = { "ARCADE", "CLUB", "GARAGE", "DOWNTOWN", "NIGHT", "PADDOCK", "OVERTIME", "COAST", "SUNDAY", "TRACKSIDE" };
        static (string name, Look look)[] readyLooks;
        /// <summary>The eleven ready looks, by name.</summary>
        public static (string name, Look look)[] ReadyLooks
        {
            get
            {
                if (readyLooks != null) return readyLooks; var l = new (string, Look)[Names.Length + 1]; for (int i = 0; i < Names.Length; i++) l[i] = (Names[i], Outfits[i]);
                var s = Row("048", "buzz", "008", "080", "036", 2, 185, 21, "#352924", "beanie"); s.skinColor = "#ab735c"; s.hatColor = "#37405b"; s.beardColor = "#342421"; l[Names.Length] = ("STREET", s); foreach (var q in l) Figure(q.Item2, q.Item2.frame == 1 ? 1 : 2); return readyLooks = l;
            }
        }

        static readonly List<Look> pool = new List<Look>();
        /// <summary>Somebody else out of the 24 sets that go together: size, weight and now and then hair and colors of their own (the wardrobe's own rule).</summary>
        public static Look Shuffle(Look was)
        {
            float R() => UnityEngine.Random.value; T Any<T>(T[] a) => a[Mathf.Min(a.Length - 1, (int)(R() * a.Length))];
            if (pool.Count == 0) pool.AddRange(Outfits); int k = Mathf.Min(pool.Count - 1, (int)(R() * pool.Count)); if (was != null && pool.Count > 1 && pool[k].face == was.face) k = Mathf.Max(0, pool.FindIndex(q => q.face != was.face));
            var l = pool[k].Copy(); pool.RemoveAt(k); Figure(l, l.frame == 1 ? 1 : 2); if (l.figure == 1) Shaped(l, Mathf.Min(4, (int)(R() * 5f))); if (R() < 0.12f) Shaped(l, l.figure == 1 ? 5 : 6); l.height = Mathf.Clamp(l.height + Mathf.RoundToInt(R() * 8f) - 4, LowCm, HighCm); l.weight = Mathf.Clamp(l.weight + Mathf.RoundToInt(R() * 14f) - 7, LeanBy, HeavyBy);
            if (R() < 0.48f && l.beard != "moustache") l.hairColor = l.beardColor = Any(new[] { "#2d2321", "#41312c", "#292428", "#473327" });
            if (R() < 0.33f && Array.IndexOf(new[] { "top_014", "top_011", "top_008", "top_029", "top_076", "top_068", "top_045" }, l.top) >= 0) { var c = Any(Sets); l.topColor = c[0]; l.bottomColor = c[1]; l.shoesColor = c[2]; }
            if (l.topColor == "" && R() < 0.3f && l.bottom == "bottom_001") l.bottomColor = Any(new[] { "#424954", "#34373e", "#3a4758" }); if (l.hat != "" && R() < 0.5f) l.hatColor = Any(new[] { "#323339", "#353f4e", "#563939" });
            return Fit(l);
        }
        /// <summary>A ready look, to be changed.</summary>
        public static Look Start(int n) => Fit(ReadyLooks[Mathf.Clamp(n, 0, ReadyLooks.Length - 1)].look.Copy());
    }
}

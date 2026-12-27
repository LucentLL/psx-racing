using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PSXRacing.LifeSim;

namespace PSXRacing.Devices
{
    /// <summary>
    /// WHAT STANDS ON THE DESK (LAB "deskset"; owner, 2026-12-25: "I would like for a phone to be to the right of the computer
    /// ... Left on the desk should be a printer and stack of mail (bills, notices, invites, etc). Right should be cordless phone
    /// and stack of CDs", and the same evening: "one phone, nokia that has a charging base").
    ///
    /// LEFT: an ink printer on a stand, a page in its tray while there are printed ones, and on its lid the mail: the stack is as
    /// high as there are letters not read, the top one shows what kind it is, a note says how many. RIGHT: the phone in its
    /// charging base on two books, turned to the chair, and the discs that wait for a buyer. All of it is to be picked
    /// (<see cref="Things"/>; DeviceStage makes the buttons). Printer and base: tools/desk-props.py, in the PC's own finish;
    /// letters and discs: tools/desk-papers.py.
    /// </summary>
    public sealed partial class PcRoom
    {
        /// <summary>Something on the desk that can be picked, and the box round it in its own space.</summary>
        public sealed class Thing
        {
            public string id;
            public Transform at;
            public Bounds box;
        }

        /// <summary>This room was built with the printer, the mail, the phone and the discs.</summary>
        public readonly bool Set;
        public readonly List<Thing> Things = new List<Thing>();
        /// <summary>The whole phone and its base are in the close view, beside the monitor.</summary>
        public bool PhoneWhole { get; private set; }

        Transform stand, mailRoot, cdRoot, phoneSeat;
        GameObject page;
        Renderer chargeLamp;
        PhoneHandset handset;
        PhoneLcd lcd;
        Thing mailThing, cdThing;
        Material sheets, glossy;
        readonly List<GameObject> mailBits = new List<GameObject>(), cdBits = new List<GameObject>();
        string mailWas = "", cdWas = "";
        float rangAt = -1f;
        string restTop = "", restWord = "";

        /// <summary>The stand's height, the lid the mail lies on, the two books' height.</summary>
        const float StandH = 0.054f, LidY = 0.0540f + 0.1505f, BooksY = 0.098f, PhoneZ = 0.47f;
        /// <summary>The monitor's side hides what stands beside it up to this much of its distance from the eye.</summary>
        const float SideHides = 0.3345f, BaseHalf = 0.040f;
        /// <summary>The paper standing in the printer hides the wall up to here.</summary>
        const float PaperTop = 0.262f;

        static Rect Px2(float x, float y, float w, float h) => new Rect(x / 2048f, 1f - (y + h) / 1024f, w / 2048f, h / 1024f);
        /// <summary>The kinds of letters on papers.png, by <see cref="HomeMail.Kind"/>.</summary>
        static Rect LetterPx(int kind) => Px2(kind % 2 * 514 + 1, kind / 2 * 288 + 1, 510, 284);

        void BuildSet(Material things)
        {
            sheets = Mat("papers", 0.16f);
            glossy = Mat("papers", 0.62f);
            var props = Pieces();
            var finish = Finish();

            // ---- left: the printer on its stand ----
            var printer = Spot("Printer", new Vector3(-0.462f, 0f, 0.115f), 1.5f);
            Piece(props, "Stand", printer, Vector3.zero, finish);
            Piece(props, "Printer", printer, Vector3.up * StandH, finish);
            Lamp(Piece(props, "PrinterLamp", printer, Vector3.up * StandH, finish), new Color(0.10f, 0.62f, 0.22f));
            page = Piece(props, "Page", printer, Vector3.up * StandH, finish);
            Things.Add(new Thing { id = "printer", at = printer, box = Between(-0.20f, 0f, -0.155f, 0.20f, 0.30f, 0.32f) });
            mailRoot = Spot("Mail", new Vector3(-0.352f, LidY, 0.272f), 0f);
            mailThing = new Thing { id = "mail", at = mailRoot, box = Between(-0.07f, 0f, -0.09f, 0.07f, 0.03f, 0.09f) };
            Things.Add(mailThing);

            // ---- right: two books, the base on them, the phone in the base ----
            stand = Spot("PhoneStand", new Vector3(0.44f, 0f, 0f), 0f);
            Rect pages = Px(514, 714, 500, 140), spine = Px(514, 522, 506, 176);
            Box("Directory", new Vector3(0.004f, 0.0275f, 0.487f), new Vector3(0.225f, 0.055f, 0.275f), 3f, things, spine, pages, Px(514, 526, 500, 14), stand);
            Box("Atlas", new Vector3(0f, 0.055f + 0.0215f, 0.489f), new Vector3(0.212f, 0.043f, 0.270f), -4f, sheets, Px2(1041, 771, 508, 80), Px2(1041, 861, 478, 38), Px2(1561, 825, 398, 198), stand);
            var foot = new GameObject("PhoneBase").transform;
            foot.SetParent(stand, false);
            foot.localPosition = new Vector3(0f, BooksY, PhoneZ);
            foot.localRotation = Quaternion.Euler(0f, 10f, 0f);
            var made3d = PSXTexDecode.LoadPrefab("Devices/PhoneBase/PhoneBase");   // (the finished pair, when it is delivered: the same names)
            if (made3d != null)
            {
                var go = UnityEngine.Object.Instantiate(made3d, foot, false);
                go.name = "PhoneBase";
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Seat") phoneSeat = t;
                    if (t.name == "ChargeLight") chargeLamp = t.GetComponent<Renderer>();
                }
            }
            else
            {
                Piece(props, "BaseBody", foot, Vector3.zero, finish);
                Piece(props, "Cable", foot, Vector3.zero, finish);
                var l = Piece(props, "ChargeLight", foot, Vector3.zero, finish);
                Lamp(l, new Color(0.16f, 0.95f, 0.34f));
                chargeLamp = l != null ? l.GetComponent<Renderer>() : null;
            }
            if (phoneSeat == null)
            {
                phoneSeat = new GameObject("Seat").transform;
                phoneSeat.SetParent(foot, false);
                phoneSeat.localPosition = new Vector3(0f, 0.0085f, -0.004f);
                phoneSeat.localRotation = Quaternion.Euler(12f, 0f, 0f);
            }
            handset = PhoneHandset.Make(phoneSeat);
            handset.SetLit(false);
            lcd = new PhoneLcd();
            handset.SetScreen(lcd.Picture);
            Things.Add(new Thing { id = "phone", at = foot, box = Between(-0.034f, 0f, -0.045f, 0.034f, 0.150f, 0.060f) });

            cdRoot = Spot("Discs", new Vector3(0.575f, 0f, 0.225f), 0f);
            cdThing = new Thing { id = "cds", at = cdRoot, box = Between(-0.08f, 0f, -0.07f, 0.08f, 0.03f, 0.07f) };
            Things.Add(cdThing);
            var disc = Disc(0.060f, 0.0075f, Px2(1540, 520, 300, 300));
            disc.transform.localPosition = new Vector3(-0.012f, 0.0012f, -0.150f);

            // the speakers stand out of the way of all of it
            Rect beige = Px(3, 300, 7, 300), front = Px(0, 0, 511, 1023);
            Box("SpeakerL", new Vector3(-0.800f, 0.1025f, 0.430f), new Vector3(0.102f, 0.205f, 0.120f), -16f, things, front, beige, beige);
            Box("SpeakerR", new Vector3(0.800f, 0.1025f, 0.430f), new Vector3(0.102f, 0.205f, 0.120f), 16f, things, front, beige, beige);
            Things.Add(new Thing { id = "pc", at = root.transform, box = Between(-0.23f, 0f, -0.25f, 0.23f, 0.587f, 0.10f) });
        }

        static Bounds Between(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
            return b;
        }

        Transform Spot(string name, Vector3 at, float turn)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            t.localPosition = at;
            t.localRotation = Quaternion.Euler(0f, turn, 0f);
            return t;
        }

        // =================== the modeled pieces ===================

        /// <summary>props.bytes: how many, then for each its name, vertices, normals, uv, triangles (tools/desk-props.py).</summary>
        Dictionary<string, Mesh> Pieces()
        {
            var all = new Dictionary<string, Mesh>();
            var file = Resources.Load<TextAsset>(Art + "props");
            if (file == null) return all;
            using (var r = new BinaryReader(new MemoryStream(file.bytes)))
            {
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    string name = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                    int nv = r.ReadInt32(), nt = r.ReadInt32();
                    var v = new Vector3[nv]; var m = new Vector3[nv]; var u = new Vector2[nv]; var t = new int[nt];
                    for (int k = 0; k < nv; k++) v[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int k = 0; k < nv; k++) m[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int k = 0; k < nv; k++) u[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    for (int k = 0; k < nt; k++) t[k] = r.ReadInt32();
                    var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, vertices = v, normals = m, uv = u };
                    if (nv > 65535) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.triangles = t;
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    all[name] = mesh;
                }
            }
            return all;
        }

        static readonly string[] Maps = { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" };

        /// <summary>The PC's own material (its shader and its switches) with the pictures of the printer and the base.</summary>
        Material Finish()
        {
            var pc = Resources.Load<Material>("Devices/RetroPC/Workstation");
            Texture2D color = Resources.Load<Texture2D>(Art + "props"), grain = Resources.Load<Texture2D>(Art + "props_grain"), surface = Resources.Load<Texture2D>(Art + "props_surface");
            if (pc == null || color == null || grain == null || surface == null) return Mat("props", 0.40f);
            var m = new Material(pc) { name = "PcRoom_props" };
            var its = new[] { color, color, grain, surface, surface };
            for (int i = 0; i < Maps.Length; i++) if (m.HasProperty(Maps[i])) m.SetTexture(Maps[i], its[i]);
            made.Add(m);
            return m;
        }

        GameObject Piece(Dictionary<string, Mesh> from, string name, Transform parent, Vector3 at, Material m)
        {
            if (!from.TryGetValue(name, out var mesh)) return null;
            var go = Part(parent, name, mesh, m);
            go.transform.localPosition = at;
            var own = new MaterialPropertyBlock();   // (see Part: a piece without a block of its own can wear another's pictures for a frame)
            foreach (string n in Maps) { var t = m.HasProperty(n) ? m.GetTexture(n) : null; if (t != null) own.SetTexture(n, t); }
            go.GetComponent<Renderer>().SetPropertyBlock(own);
            return go;
        }

        /// <summary>A small lamp: the PC's own lens shader, lit in this color.</summary>
        void Lamp(GameObject on, Color glow)
        {
            var lens = Resources.Load<Material>("Devices/RetroPC/Indicators");
            if (on == null || lens == null) return;
            var m = new Material(lens) { name = "PcRoom_lamp" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.blackTexture);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", glow);
            made.Add(m);
            var r = on.GetComponent<Renderer>();
            r.sharedMaterial = m;
            var own = new MaterialPropertyBlock();
            own.SetTexture("_BaseMap", Texture2D.blackTexture);
            r.SetPropertyBlock(own);
        }

        GameObject Disc(float outer, float hole, Rect uv)
        {
            const int N = 48;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= N; i++)
            {
                float a = i * Mathf.PI * 2f / N, c = Mathf.Cos(a), s = Mathf.Sin(a);
                foreach (float r in new[] { hole, outer })
                {
                    v.Add(new Vector3(c * r, 0f, s * r)); n.Add(Vector3.up);
                    float k = r / outer * 0.5f;
                    u.Add(new Vector2(uv.x + uv.width * (0.5f + c * k), uv.y + uv.height * (0.5f + s * k)));
                }
                if (i < N) { int b = i * 2; t.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); }
            }
            var mesh = new Mesh { name = "Disc", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return Part(cdRoot, "Disc", mesh, glossy);
        }

        // =================== what changes: the letters, the page, the discs ===================

        /// <summary>An envelope lying on its back: a little fuller in the middle than at its edges.</summary>
        Mesh Envelope(float w, float d, float thick, Rect uv)
        {
            const int NX = 8, NZ = 5;
            var v = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= NZ; j++)
                for (int i = 0; i <= NX; i++)
                {
                    float a = i / (float)NX, b = j / (float)NZ, x = a * 2f - 1f, z = b * 2f - 1f;
                    v.Add(new Vector3(x * w * 0.5f, thick * (0.30f + 0.70f * (1f - x * x * x * x) * (1f - z * z * z * z)), z * d * 0.5f));
                    u.Add(new Vector2(uv.x + uv.width * a, uv.y + uv.height * b));
                }
            for (int j = 0; j < NZ; j++)
                for (int i = 0; i < NX; i++)
                {
                    int k = j * (NX + 1) + i;
                    t.AddRange(new[] { k, k + NX + 1, k + NX + 2, k, k + NX + 2, k + 1 });
                }
            void Side(int from, int step, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    int p = from + i * step, q = p + step, s = v.Count;
                    foreach (int k in new[] { p, q }) { v.Add(v[k]); u.Add(u[k]); v.Add(new Vector3(v[k].x, 0f, v[k].z)); u.Add(u[k]); }
                    t.AddRange(new[] { s, s + 2, s + 3, s, s + 3, s + 1 });
                }
            }
            Side(0, 1, NX);
            Side(NX, NX + 1, NZ);
            Side((NX + 1) * (NZ + 1) - 1, -1, NX);
            Side(NZ * (NX + 1), -(NX + 1), NZ);
            var mesh = new Mesh { name = "Letter", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The stack of mail, the page in the printer, the discs: drawn anew when one of them has changed.</summary>
        /// <summary>What can be read on the desk and the wall: no sign may lie over any of it (the picture tool measures).</summary>
        public List<Transform> Readable()
        {
            var list = new List<Transform>(Stuck);
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == "Directory" || t.name == "Atlas" || t.name == "Poster" || t.name == "PosterTall" || t.name.StartsWith("Case") || t.parent != null && (t.parent.name == "MailTag" || t.parent.name == "WallCalendar") && t.name != "Sheet") list.Add(t);
            list.RemoveAll(t => t == null || !t.gameObject.activeInHierarchy || t.GetComponent<MeshFilter>() == null);
            return list;
        }

        void WriteSet(LifeState s)
        {
            if (!Set) return;
            if (page != null) page.SetActive(s != null && s.prints != null && s.prints.Count > 0);
            restTop = s != null ? LifeRules.LogDate(s.day).ToUpperInvariant() : "";
            restWord = s != null ? LifeRules.SlotNames[Mathf.Clamp(s.slotIndex, 0, 5)].ToUpperInvariant() : "";
            if (rangAt < 0f) lcd?.Show(restTop, new[] { restWord }, "", true, false);

            var kinds = s != null ? HomeMail.UnreadKinds(s) : new List<int>();
            string now = string.Join(",", kinds);
            if (now != mailWas || mailBits.Count == 0)
            {
                mailWas = now;
                Clear(mailBits);
                float y = 0f;
                Slip(mailBits, mailRoot, new Vector3(0.140f, 0.0050f, 0.183f), 4f, Px2(1342, 258, 187, 246), ref y);
                // (two that were read long ago lie under the new ones)
                Put(1, -83f, 0.004f, 0.0022f, ref y, 0.86f);
                Put(5, -98f, -0.003f, 0.0020f, ref y, 0.88f);
                int n = Mathf.Min(kinds.Count, 9);
                float[] turn = { -79f, -92f, -86f, -100f, -82f, -95f, -76f, -90f, -84f };
                for (int i = n - 1; i >= 0; i--) Put(kinds[i], turn[i], (i % 3 - 1) * 0.004f, 0.0040f, ref y, 1f);
                mailThing.box = Between(-0.062f, 0f, -0.092f, 0.062f, y + 0.012f, 0.092f);
                if (kinds.Count > 0) Tag(kinds.Count + (kinds.Count < 100 ? " NEW" : ""), y);
                foreach (var g in mailBits) Mark(g);
            }

            int wait = LifeHomeScreen.DiscsWaiting, own = Mathf.Min(LifeHomeScreen.DynoDiscsLying, 4);
            if (wait + "," + own == cdWas && cdBits.Count > 0) return;
            cdWas = wait + "," + own;
            Clear(cdBits);
            {
                float y = 0f;
                int Always = 5 + own;   // (the dyno's discs are plain ones)
                float[] turn = { 2f, -4f, 3f, -2f, 7f, -7f, 3f, 9f, -3f, 5f, -8f, 1f, 4f, -5f };
                int n = Mathf.Clamp(Always + wait, Always, turn.Length);
                for (int i = 0; i < n; i++)
                {
                    // (his own music at the bottom, four blank ones on it, always; what he burned and waits for a buyer on them)
                    int spine = i == 0 ? 4 : i < Always ? 5 : (i - Always) % 4;
                    Rect cover = i == 0 ? Px2(1041, 257, 282, 248) : i < Always ? Px2(1561, 257, 282, 248) : Px2(1041 + (i - Always) % 3 * 290, 1, 282, 248);
                    var go = Box("Case" + i, new Vector3((i % 3 - 1) * 0.003f, y + 0.0052f, (i % 2) * 0.003f), new Vector3(0.142f, 0.0104f, 0.125f), turn[i], glossy,
                        Px2(1041, 521 + spine * 40, 478, 34), Px2(1044, 521 + 5 * 40, 20, 34), cover, cdRoot);
                    cdBits.Add(go);
                    y += 0.0106f;
                }
                cdThing.box = Between(-0.085f, 0f, -0.215f, 0.085f, y + 0.004f, 0.075f);
                foreach (var g in cdBits) Mark(g);
            }

            void Put(int kind, float turn, float aside, float thick, ref float y, float size)
            {
                var go = Part(mailRoot, "Letter", Envelope(0.165f * size, 0.092f * size, thick, LetterPx(kind)), sheets);
                go.transform.localPosition = new Vector3(aside, y, 0f);
                go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
                mailBits.Add(go);
                y += thick * 0.82f;
            }
        }

        void Slip(List<GameObject> bits, Transform on, Vector3 size, float turn, Rect cover, ref float y)
        {
            bits.Add(Box("Catalog", new Vector3(0f, y + size.y * 0.5f, 0f), size, turn, sheets, Px2(1041, 861, 478, 38), Px2(1041, 861, 478, 38), cover, on));
            y += size.y;
        }

        static void Clear(List<GameObject> bits)
        {
            foreach (var g in bits) Kill(g);
            bits.Clear();
        }

        /// <summary>The note on the top letter: how many are not read.</summary>
        void Tag(string words, float y)
        {
            const float Side = 0.040f, Tall = 0.024f, Lean = 24f;
            var go = new GameObject("MailTag");
            go.transform.SetParent(mailRoot, false);
            go.transform.localPosition = new Vector3(0.004f, y + 0.0015f + Tall * 0.5f * Mathf.Sin(Lean * Mathf.Deg2Rad), -0.052f);
            go.transform.localRotation = Quaternion.Euler(90f - Lean, 0f, 0f) * Quaternion.Euler(0f, 0f, -4f);
            mailBits.Add(go);
            var card = Quad(go.transform, "Card", Vector3.zero, new Vector2(Side, Tall), paper, new Rect(0f, 0f, 1f, 1f));
            var tint = new MaterialPropertyBlock();
            var ink = new Color(0.98f, 0.88f, 0.34f);
            tint.SetColor("_BaseColor", ink); tint.SetColor("_Color", ink);
            card.GetComponent<Renderer>().SetPropertyBlock(tint);
            var c = Sheet(go.transform, new Vector3(0f, 0f, -0.0006f), 100f, 60f, Side / 100f);
            Word(c, words, 30f, Vector2.zero, 92f, new Color(0.62f, 0.08f, 0.07f), FontStyle.Bold);
        }

        // =================== the phone ===================

        /// <summary>The books stand where the window shows the whole phone beside the monitor, as near to it as they can.</summary>
        void FitSet(Vector3 eye, Vector3 fwd, float tanH)
        {
            if (!Set) return;
            var p = new Vector3(0f, BooksY + 0.06f, PhoneZ);
            float hides = SideHides * (PhoneZ - eye.z), sees = tanH * Vector3.Dot(fwd, p - eye), strip = sees - hides;
            float x = hides + BaseHalf + Mathf.Clamp((strip - 2f * BaseHalf) * 0.5f, 0.004f, 0.034f);
            PhoneWhole = strip >= 2f * BaseHalf + 0.004f;
            // (in front of a window that does not show it beside the monitor, it stands where the desk view does)
            if (!PhoneWhole) x = hides + BaseHalf + 0.020f;
            stand.localPosition = new Vector3(x, 0f, 0f);
        }

        /// <summary>Every frame the desk is on show: the phone is in its base or in the hand; while it rings it is lit and shakes.</summary>
        public void Tick() => Look(!PhoneOver.Out, PhoneLine.Ringing);

        public bool PhoneHome => handset != null && handset.gameObject.activeSelf;
        public bool PhoneRings => rangAt >= 0f;
        /// <summary>The base's light: it charges what stands in it.</summary>
        public bool ChargeLit => chargeLamp != null && chargeLamp.enabled;

        /// <summary>The phone as it is now: in its base or not, ringing or not (the picture tool asks for each).</summary>
        public void Look(bool home, bool ringing)
        {
            if (!Set || handset == null) return;
            if (handset.gameObject.activeSelf != home) handset.gameObject.SetActive(home);
            if (chargeLamp != null && chargeLamp.enabled != home) chargeLamp.enabled = home;
            bool rings = ringing && home;
            if (!rings)
            {
                if (rangAt >= 0f) { rangAt = -1f; handset.SetLit(false); lcd?.Show(restTop, new[] { restWord }, "", true, false); handset.transform.localRotation = Quaternion.identity; }
                return;
            }
            if (rangAt < 0f) { rangAt = Time.unscaledTime; handset.SetLit(true); lcd?.Show("", new[] { "PHONE", "CALL" }, "", true, true); }
            float t = Mathf.Repeat(Time.unscaledTime - rangAt, 2.0f);
            float shake = t < 1.1f ? Mathf.Sin(Time.unscaledTime * 95f) : 0f;
            handset.transform.localRotation = Quaternion.Euler(0f, shake * 1.4f, shake * 1.1f);
        }

        void DisposeSet() { lcd?.Free(); lcd = null; }
    }
}

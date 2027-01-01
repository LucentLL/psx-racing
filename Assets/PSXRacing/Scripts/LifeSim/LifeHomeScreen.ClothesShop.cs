using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// SECOND GEAR, the clothing shop, from the inside (owner, 2026-12-31, slide 15; PlaceShops.cs has the rules): one picture, no lists. Jackets and shirts
    /// on two rails, pants and shorts on a third, shoes on the shelf, caps, glasses and the bag on top of it, and a mirror with the player in it. What the
    /// cursor is on comes off the rail and he has it on in the mirror; its colors, its price and BUY stand under the picture. A press goes to BUY.
    /// Bought is worn. Who leaves has on what is his.
    /// </summary>
    public partial class LifeHomeScreen
    {
        void BuildClothesShop()
        {
            if (!PlaceShops.Up(PlaceShops.ClothesId)) { tab = "main"; BuildMain(); return; }
            if (!PlaceShops.Here(S, PlaceShops.ClothesId)) { ShopWays(Places.ById(PlaceShops.ClothesId)); return; }
            LockScroll(); float bar = CdTight ? 104f : 116f, up = CdTop - CdFloor - bar - CdGap;
            var frame = CdPanel("ShopPicture", ColL, CdTop, ColW, up, new Color(0.03f, 0.028f, 0.025f, 1f)); var glass = MenuKit.Stretch(frame, "View", Vector2.zero, Vector2.one, 3f, 3f, 3f, -3f); glass.gameObject.AddComponent<RawImage>().raycastTarget = false;
            CdPanel("ShopBar", ColL, CdTop - up - CdGap, ColW, bar); glass.gameObject.AddComponent<ClothesWall>().Open(this, glass, CdTop - up - CdGap, bar);
        }

        /// <summary>The counter's page while he is somewhere else: the two ways there.</summary>
        void ShopWays(Place p)
        {
            LockScroll(); const float pad = 18f; float w = Mathf.Min(760f, ColW), h = 230f, x = -w * 0.5f, y = CdTop - 20f, bw = (w - 2f * pad - 10f) * 0.5f; CdFrame("ShopWays", x, y, w, h, MenuKit.Accent, CdAmberBg); EvLine(p.name, 32, x + pad, y - 12f, w - 2f * pad, 40f, MenuKit.Accent);
            CdPara(null, p.blurb + " Open from morning to evening.", x + pad, y - 58f, w - 2f * pad, Color.white); string page = PlaceShops.PageOf(p.id), noDrive = DriveThereRefusal(S.ActiveCar), noCab = Town.TownReturn.Pending || HomeCalls.ByTaxi(S) ? "you are out" : HomeCalls.TaxiRefusal(S);
            CdAction("Btn_SHOP_DRIVE", "DRIVE THERE", noDrive?.ToUpperInvariant(), x + pad, y - h + pad + 66f, bw, 66f, MenuKit.Accent, noDrive != null ? (UnityEngine.Events.UnityAction)null : () => { Relations.DriveDest = p.id; tab = "drive"; Rebuild(); Toast("PICK " + p.name + " AT THE END OF THE STREET - ITS DOOR IS MARKED"); }, null, 24);
            CdAction("Btn_SHOP_CAB", "TAKE A CAB", noCab != null ? noCab.ToUpperInvariant() : MenuKit.Money(HomeCalls.TaxiReturnFare) + ", BOTH WAYS", x + pad + bw + 10f, y - h + pad + 66f, bw, 66f, new Color(0.20f, 0.36f, 0.55f, 1f), noCab != null ? (UnityEngine.Events.UnityAction)null : () => TalkCab(p, page), null, 24);
        }

        /// <summary>The page on the web: what they have and what it costs him.</summary>
        void SiteClothes(ref float y, float px, float pw)
        {
            var rows = new List<string[]>(); string[] heads = { null, null, "JACKETS AND SHIRTS", "JEANS, WORK PANTS, SHORTS", "SHOES AND BOOTS", "CAPS AND BEANIES", "GLASSES", "BAGS" };
            for (int slot = Wear.Top; slot <= Wear.Extra; slot++)
            {
                int lo = int.MaxValue, hi = 0; foreach (var id in PlaceShops.Stock) if (Closet.SlotOf(id) == slot && !PlaceShops.Rare(id)) { int p = PlaceShops.Price(S, id); lo = Mathf.Min(lo, p); hi = Mathf.Max(hi, p); }
                if (hi > 0) rows.Add(new[] { heads[slot], lo == hi ? MenuKit.Money(lo) : MenuKit.Money(lo) + " - " + MenuKit.Money(hi) });
            }
            PcTable(ref y, px, pw, new[] { "ON THE RACKS", "PRICE" }, new[] { 0.66f, 0.34f }, rows, new Color(0.36f, 0.13f, 0.17f, 1f), ""); PcPara("Most of it comes in six colors. There is a mirror, and nobody minds if you put it back.", 20, px, ref y, pw, PcInk);
        }

        /// <summary>The wall of goods, its buttons and the bar under it.</summary>
        public sealed class ClothesWall : MonoBehaviour
        {
            sealed class Thing { public string id, first = ""; public int slot, color; public Vector3 at; public float turn, out_, high, big = 1f; public List<(string hex, string name)> colors; public GameObject o; public Material m; public Mesh mesh; public Button b; public bool gone; }
            LifeHomeScreen home; ShopRoom room; PersonStage him; Wear.Look worn, tried; bool made; readonly List<Thing> things = new List<Thing>(); Thing cur; int loading; RectTransform words; Button buy; readonly List<Button> dyes = new List<Button>(); float top, barH, left, wide, dyesAt, buyAt, buyW; string said, just;
            /// <summary>For the checks.</summary>
            public ShopRoom Room => room; public PersonStage Him => him; public int Count => things.Count; public bool Loaded => loading >= things.Count;

            static readonly float[] RowY = { 2.80f, 1.99f, 1.20f };
            public void Open(LifeHomeScreen screen, RectTransform glass, float barTop, float barHigh)
            {
                home = screen; top = barTop; barH = barHigh; left = ColL; wide = ColW; var s = home.S; Wear.Shop = true; made = s.person != null && s.person.Made; room = gameObject.AddComponent<ShopRoom>();
                room.Open(7.24f, 3.06f, -0.14f, new Color(0.80f, 0.66f, 0.49f), new Color(0.60f, 0.40f, 0.26f), new Color(0.46f, 0.20f, 0.19f)); if (!room.Works) return; far = Mathf.Clamp(room.Shows * 0.97f / 7.24f, 1f, 1.25f); Furnish(); Hang(s);
                // ---- the mirror ----
                var inside = room.OnPage(new Vector3(MirrorL + 0.06f, 0.10f, -0.07f), new Vector3(MirrorR - 0.06f, 2.74f, -0.07f)); var m = MenuKit.Rect(glass, "Mirror", Vector2.zero, Vector2.zero, inside.position, inside.size, new Color(0.17f, 0.155f, 0.14f, 1f)); var v = MenuKit.Stretch(m, "View", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f); v.gameObject.AddComponent<RawImage>();
                him = v.gameObject.AddComponent<PersonStage>(); him.Ground(new Color(0.165f, 0.150f, 0.135f, 1f), new Color(0.33f, 0.30f, 0.27f, 1f)); him.Fill(true);
                if (made) { worn = Wear.Read(s.person.wear); Try(null); } else him.Ask(s.person != null ? s.person.Figure : PersonLook.Default);
                // ---- a button over each thing (nothing is drawn of it until the cursor is there) ----
                foreach (var t in things)
                {
                    var k = t; var r = room.OnPage(t.at + Near(t, false), t.at + Near(t, true)); var go = MenuKit.Rect(glass, "Btn_SHOP_" + t.id, Vector2.zero, Vector2.zero, r.position, r.size, Color.white); var img = go.GetComponent<Image>(); img.raycastTarget = true; var b = t.b = go.gameObject.AddComponent<Button>(); b.targetGraphic = img;
                    var c = b.colors; c.normalColor = new Color(1f, 1f, 1f, 0f); c.highlightedColor = new Color(1f, 1f, 1f, 0.08f); c.pressedColor = new Color(1f, 0.8f, 0.3f, 0.16f); c.selectedColor = new Color(1f, 0.78f, 0.30f, 0.10f); c.fadeDuration = 0.06f; b.colors = c;
                    b.onClick.AddListener(() => { Pick(k); MenuNav.Select(buy.interactable ? (Selectable)buy : dyes[0]); }); go.gameObject.AddComponent<OnCursor>().come = () => Pick(k);
                }
                // ---- the bar ----
                buyW = CdTight ? 170f : 210f; float dw = 46f, M = 14f, rowTop = top - barH + M + 50f; buyAt = left + wide - M - buyW; dyesAt = buyAt - 16f - 6f * (dw + 5f);
                for (int i = 0; i < 6; i++) { int k = i; var b = home.CdButton("Btn_SHOP_COLOR_" + i, dyesAt + i * (dw + 5f), rowTop, dw, 50f, CdPressBg, () => Dye(k), 8f); dyes.Add(b); var ink = MenuKit.Stretch(b.transform, "Dye", Vector2.zero, Vector2.one, 5f, 5f, 5f, -5f, Color.black); ink.GetComponent<Image>().raycastTarget = false; }
                buy = home.CdButton("Btn_SHOP_BUY", buyAt, rowTop, buyW, 50f, MenuKit.Accent, Buy, 10f); said = PlaceShops.Says(s, PlaceShops.ClothesId); if (!made) said = "\"Your clothes do not come off, so there is nothing to try on. Make a person of your own under OPTIONS, then come back.\""; Words();
            }

            // (a wide screen shows more wall: everything stands that much further apart)
            float far = 1f; float MirrorL => 2.95f * far - 0.61f; float MirrorR => 2.95f * far + 0.61f; float ShelfL => 1.65f * far - 0.49f; float ShelfR => 1.65f * far + 0.49f;
            static readonly float[] ShelfY = { 0.16f, 0.52f, 0.88f, 1.24f, 1.60f };

            void Furnish()
            {
                Color steel = new Color(0.72f, 0.73f, 0.75f), walnut = new Color(0.20f, 0.12f, 0.08f), white = new Color(0.84f, 0.82f, 0.78f);
                for (int r = 0; r < 3; r++) { float y = RowY[r] + 0.055f; room.Box(new Vector3(-1.26f * far, y, -0.20f), new Vector3(4.72f * far, 0.028f, 0.028f), ShopRoom.Chrome, steel, 0.8f); foreach (float x in new[] { -3.55f, -1.26f, 1.03f }) room.Box(new Vector3(x * far, y, -0.10f), new Vector3(0.022f, 0.022f, 0.20f), ShopRoom.Chrome, steel, 0.8f); }
                foreach (float y in ShelfY) room.Box(new Vector3((ShelfL + ShelfR) * 0.5f, y - 0.0125f, -0.19f), new Vector3(ShelfR - ShelfL, 0.025f, 0.38f), ShopRoom.Painted, white, 0.35f);
                foreach (float x in new[] { ShelfL, ShelfR }) room.Box(new Vector3(x, 0.80f, -0.19f), new Vector3(0.025f, 1.62f, 0.38f), ShopRoom.Painted, white, 0.35f); room.Box(new Vector3((ShelfL + ShelfR) * 0.5f, 0.80f, -0.012f), new Vector3(ShelfR - ShelfL, 1.60f, 0.02f), ShopRoom.Painted, white * 0.55f);
                room.Box(new Vector3((MirrorL + MirrorR) * 0.5f, 1.42f, -0.035f), new Vector3(MirrorR - MirrorL, 2.76f, 0.07f), ShopRoom.Painted, walnut, 0.5f);
            }

            /// <summary>What he sells, each in its place.</summary>
            void Hang(LifeState s)
            {
                var steel = new Color(0.72f, 0.73f, 0.75f); var by = new List<Thing>[Wear.Slots]; for (int i = 0; i < by.Length; i++) by[i] = new List<Thing>(); foreach (var id in PlaceShops.Stock) if (PlaceShops.Shown(s, id)) { int slot = Closet.SlotOf(id); by[slot].Add(new Thing { id = id, slot = slot, colors = PlaceShops.Colors(id) }); }
                // (the rare ones hang at the right end of the two rails)
                by[Wear.Top].Sort((a, b) => PlaceShops.Rare(a.id) != PlaceShops.Rare(b.id) ? (PlaceShops.Rare(a.id) ? 1 : -1) : 0); var tops = by[Wear.Top]; int half = (tops.Count + 1) / 2; if (tops.Count > 14) { var r = tops[tops.Count - 2]; tops.RemoveAt(tops.Count - 2); tops.Insert(half - 1, r); }
                void Row(List<Thing> l, int from, int n, float y, float z, float x0, float x1, float turn) { for (int i = 0; i < n; i++) { var t = l[from + i]; t.at = new Vector3((n == 1 ? (x0 + x1) * 0.5f : Mathf.Lerp(x0, x1, i / (n - 1f))) * far, y, z); room.Box(t.at + new Vector3(0f, 0.026f, 0f), new Vector3(0.007f, 0.066f, 0.007f), ShopRoom.Chrome, steel, 0.8f); if (t.slot == Wear.Bottom) room.Box(t.at + new Vector3(0f, -0.006f, 0f), new Vector3(0.28f, 0.022f, 0.02f), ShopRoom.Painted, new Color(0.10f, 0.10f, 0.11f), 0.4f); t.turn = turn + ((i * 37 + 11) % 7 - 3) * 1.5f; things.Add(t); } }
                Row(tops, 0, half, RowY[0], -0.20f, -3.28f, 0.76f, 18f); Row(tops, half, tops.Count - half, RowY[1], -0.20f, -3.28f, 0.76f, 18f); Row(by[Wear.Bottom], 0, by[Wear.Bottom].Count, RowY[2], -0.20f, -3.38f, 0.86f, 20f);
                for (int i = 0; i < by[Wear.Shoes].Count; i++) { var t = by[Wear.Shoes][i]; t.at = new Vector3(i % 2 == 0 ? ShelfL + 0.27f : ShelfR - 0.27f, ShelfY[3 - i / 2], -0.20f); t.turn = 52f; things.Add(t); }
                // (glasses at eye level, each on a small shelf of its own and drawn larger than they are)
                for (int i = 0; i < by[Wear.Glasses].Count; i++) { var t = by[Wear.Glasses][i]; t.at = new Vector3(ShelfL + 0.14f + i * 0.35f, 1.93f, -0.13f); t.turn = 10f; t.big = 1.9f; things.Add(t); room.Box(t.at + new Vector3(0f, -0.009f, 0f), new Vector3(0.30f, 0.016f, 0.24f), ShopRoom.Painted, new Color(0.84f, 0.82f, 0.78f), 0.35f); }
                for (int i = 0; i < by[Wear.Extra].Count; i++) { var t = by[Wear.Extra][i]; t.at = new Vector3((ShelfL + ShelfR) * 0.5f + i * 0.3f, ShelfY[4], -0.22f); t.turn = 14f; t.big = 1.25f; things.Add(t); }
                for (int i = 0; i < by[Wear.Hat].Count; i++) { var t = by[Wear.Hat][i]; t.at = new Vector3(ShelfL + 0.27f + i * 0.46f, 2.50f, -0.16f); t.turn = 24f; things.Add(t); foreach (float y in new[] { 2.52f }) room.Box(new Vector3(t.at.x, y, -0.06f), new Vector3(0.02f, 0.02f, 0.12f), ShopRoom.Chrome, new Color(0.72f, 0.73f, 0.75f), 0.8f); }
                Shades();
            }

            /// <summary>A thing's own room on the wall, from where it hangs or stands.</summary>
            static Vector3 Near(Thing t, bool high)
            {
                bool shorts = t.id == "bottom_008" || t.id == "bottom_066"; float w = t.slot == Wear.Top ? 0.285f : t.slot == Wear.Bottom ? 0.19f : t.slot == Wear.Shoes ? 0.215f : t.slot == Wear.Hat ? 0.20f : 0.16f, h = t.slot == Wear.Top ? 0.72f : t.slot == Wear.Bottom ? (shorts ? 0.60f : 1.04f) : t.slot == Wear.Shoes ? 0.26f : t.slot == Wear.Hat ? 0.26f : 0.18f;
                bool hangs = t.slot == Wear.Top || t.slot == Wear.Bottom || t.slot == Wear.Hat; return high ? new Vector3(w, hangs ? 0.03f : h, 0f) : new Vector3(-w, hangs ? -h : 0f, 0f);
            }
            void Shades()
            {
                var l = new List<Vector4>(); foreach (var t in things) if (t.slot == Wear.Top || t.slot == Wear.Bottom || t.slot == Wear.Hat) { Vector3 a = t.at + Near(t, false), b = t.at + Near(t, true); l.Add(new Vector4((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (b.x - a.x) * (t.slot == Wear.Top ? 0.40f : 0.42f), (b.y - a.y) * 0.46f)); }
                l.Add(new Vector4((ShelfL + ShelfR) * 0.5f, 0.80f, (ShelfR - ShelfL) * 0.5f, 0.82f)); l.Add(new Vector4((MirrorL + MirrorR) * 0.5f, 1.42f, (MirrorR - MirrorL) * 0.5f, 1.38f)); room.Shades(l);
            }

            // ---- they come, one after another ----
            void Update()
            {
                if (home == null || !room.Works) return; float until = Time.realtimeSinceStartup + 0.004f; while (loading < things.Count && Time.realtimeSinceStartup < until) if (!Load(things[loading], false)) break; else loading++;
                foreach (var t in things) { float want = t == cur ? 1f : 0f; if (t.out_ == want) continue; t.out_ = Mathf.MoveTowards(t.out_, want, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f) * 6f); Stand(t); }
            }
            bool Load(Thing t, bool now)
            {
                if (!Wear.Hang(t.id, now, out var h)) return false; if (h == null) { t.gone = true; if (t.b != null) t.b.interactable = false; return true; }
                t.mesh = h.mesh; var m = t.m = room.Stuff(ShopRoom.Garment, Color.white); m.mainTexture = h.color; m.SetTexture("_WearM", h.mask); m.SetTexture("_WearS", h.soft); m.SetVector("_Mid", new Vector4(Mathf.Max(1f, h.piece.mid), Mathf.Max(1f, h.piece.mid2), 0f, 0f) / 255f); t.o = room.Put(t.id, t.mesh, m, t.at, Quaternion.identity);
                t.high = h.size.y; t.first = h.piece.firstDye; Ink(t); Stand(t); if (t == cur) Words(); return true;
            }
            /// <summary>Where it hangs now: on the rail, or in front of it under the cursor.</summary>
            void Stand(Thing t)
            {
                if (t.o == null) return; float e = t.out_ * t.out_ * (3f - 2f * t.out_); bool stands = t.slot == Wear.Shoes || t.slot >= Wear.Glasses; var at = t.at + new Vector3(0f, stands ? t.high * t.big + 0.002f : 0f, 0f); t.o.transform.localScale = Vector3.one * t.big;
                t.o.transform.localPosition = at + new Vector3(0f, stands ? 0.03f * e : 0f, -0.34f * e); t.o.transform.localRotation = Quaternion.Euler(0f, 180f + t.turn * (1f - 0.7f * e), 0f); t.m.SetFloat("_Pick", e); room.Dirty = true;
            }
            void Ink(Thing t) { if (t.m == null) return; string hex = t.colors[t.color].hex; var c = Wear.Ink(hex, Color.white); t.m.SetVector("_Dye", new Vector4(c.r, c.g, c.b, hex != "" ? 1f : 0f)); room.Dirty = true; }

            // ---- what he does ----
            void Pick(Thing t) { if (t == cur || t.gone) return; cur = t; just = null; Try(t); Words(); }
            void Dye(int i) { if (cur == null) return; cur.color = i; just = null; Ink(cur); Try(cur); Words(); }

            /// <summary>The mirror: his own things, and this one.</summary>
            void Try(Thing t)
            {
                if (!made) return; tried = worn.Copy(); if (t != null) { tried.Piece(t.slot, t.id); tried.Color(t.slot, false, t.colors[t.color].hex); tried.Color(t.slot, true, ""); }
                Wear.Draft = tried; him.Dress(); him.Front(t == null || t.slot != Wear.Extra); him.Near(t != null && (t.slot == Wear.Hat || t.slot == Wear.Glasses));
            }

            void Buy()
            {
                if (cur == null) return; var s = home.S; string name = Name(cur), hex = cur.colors[cur.color].hex, no = PlaceShops.Buy(s, cur.id, hex, "", name); if (no != null) { home.Toast(no); return; }
                worn = tried.Copy(); s.person = PersonLook.Of(worn, s.person.ReadyFigure); LifeSimManager.Save(); home.moneyText.text = MenuKit.Money(s.money); just = cur.id; var back = cur.b; Words(); MenuNav.Select(back);
            }

            static string Name(Thing t) { var p = Wear.Find(t.id); return p != null ? p.name : ""; }

            /// <summary>The bar's words and what can be pressed, for the thing in his hand.</summary>
            void Words()
            {
                if (words != null) { words.gameObject.SetActive(false); Destroy(words.gameObject); } var s = home.S; words = PcRect(home.body, "ShopWords", left, top, wide, barH, Color.clear); words.GetComponent<Image>().raycastTarget = false; float M = 14f, x = -wide * 0.5f + M, row = -barH + M + 50f, w = dyesAt - left - 2f * M;
                Text Line(string t, int size, float lx, float y, float lw, float h, Color ink, bool bold) => home.EvLine(t, size, lx, y, lw, h, ink, TextAnchor.MiddleLeft, bold, words);
                string no = cur != null ? PlaceShops.No(s, cur.id, cur.colors[cur.color].hex, "") : null; Line(just != null ? "\"Good choice. You have it on already.\"" : said, 22, x, -6f, wide - 2f * M, 30f, EvSilver, false);
                if (cur == null) { Line("Take something off the rack.", 24, x, row, wide - 2f * M, 50f, Color.white, false); foreach (var d in dyes) d.gameObject.SetActive(false); buy.gameObject.SetActive(false); return; }
                int price = PlaceShops.Price(s, cur.id), tag = PlaceShops.Tag(cur.id); Line(Name(cur).ToUpperInvariant(), 28, x, row + 4f, w, 30f, Color.white, true);
                string under = no == "YOU HAVE THIS ONE" ? "IN YOUR CLOSET, " + cur.colors[cur.color].name : cur.colors[cur.color].name + "  ·  " + MenuKit.Money(price) + (price < tag ? " INSTEAD OF " + MenuKit.Money(tag) : ""); Line(under, 20, x, row - 26f, w, 26f, PlaceShops.Rare(cur.id) ? MenuKit.Accent : EvSilver, false);
                for (int i = 0; i < dyes.Count; i++) { bool on = i == cur.color; dyes[i].gameObject.SetActive(true); ((Image)dyes[i].targetGraphic).color = on ? Color.white : CdPressBg; var ink = dyes[i].transform.Find("Dye"); if (ink != null) ink.GetComponent<Image>().color = Wear.Ink(i == 0 ? cur.first : cur.colors[i].hex, new Color(0.4f, 0.4f, 0.4f)); }
                buy.gameObject.SetActive(true); buy.interactable = no == null; var old = buy.transform.Find("Says"); if (old != null) { old.name = "Gone"; old.gameObject.SetActive(false); Destroy(old.gameObject); }
                var l = home.EvLine(no == null ? "BUY  " + MenuKit.Money(price) : no, 26, -buyW * 0.5f + 8f, 0f, buyW - 16f, 50f, no == null ? EvInk : EvSilver, TextAnchor.MiddleCenter, true, buy.transform); l.name = "Says"; ((Image)buy.targetGraphic).color = no == null ? MenuKit.Accent : CdPressBg;
            }

            /// <summary>The editor's pictures: everything is here, this one in his hand.</summary>
            public void Now(string id)
            {
                while (loading < things.Count) { Load(things[loading], true); loading++; } foreach (var t in things) if (t.id == id) Pick(t); foreach (var t in things) { t.out_ = t == cur ? 1f : 0f; Stand(t); } Words(); room.Draw();
                if (made) { Wear.Come(true); him.Show(Wear.Id); } else him.Show(him.Asked); him.Draw();
            }

            static void Destroy(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else DestroyImmediate(o); }
            void OnDestroy() { if (Wear.Draft == tried) Wear.Draft = null; foreach (var t in things) Destroy(t.mesh); Wear.ShopShut(); }
        }

        /// <summary>The cursor has come to this control.</summary>
        public sealed class OnCursor : MonoBehaviour, ISelectHandler { public System.Action come; public void OnSelect(BaseEventData e) => come?.Invoke(); }
    }
}

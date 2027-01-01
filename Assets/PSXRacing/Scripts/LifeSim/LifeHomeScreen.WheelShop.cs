using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROLLING STOCK, the wheel shop, from the inside (owner, 2026-12-30 and 12-31; WheelKinds.cs has the wheels and what a set costs): the wheels on the
    /// wall, and beside it his car. His own sets out of the garage are a list over the same wall (SELL YOUR SETS): what each brings, sold or put on. What the cursor is on is on his car at once; the car turns with a
    /// drag or the stick. Colors, price and BUY stand under the picture, as in the clothing shop. LAB "wheelshop".
    /// </summary>
    public partial class LifeHomeScreen
    {
        void BuildWheelShop()
        {
            if (!PlaceShops.Up(PlaceShops.WheelsId)) { tab = "main"; BuildMain(); return; }
            var car = S.ActiveCar; var spec = car != null ? CarCatalog.Get(car) : null; if (!PlaceShops.Here(S, PlaceShops.WheelsId) || spec == null) { ShopWays(Places.ById(PlaceShops.WheelsId)); return; }
            LockScroll(); float bar = CdTight ? 104f : 116f, up = CdTop - CdFloor - bar - CdGap, lw = Mathf.Round(ColW * 0.56f), rw = ColW - lw - CdGap;
            var frame = CdPanel("ShopPicture", ColL, CdTop, lw, up, new Color(0.03f, 0.028f, 0.025f, 1f)); var glass = MenuKit.Stretch(frame, "View", Vector2.zero, Vector2.one, 3f, 3f, 3f, -3f); glass.gameObject.AddComponent<RawImage>().raycastTarget = false;
            Viewer.SetPose(CarViewer.ViewPose.Showroom); Viewer.Face(248f); CarViewPanel(spec, ColR - rw * 0.5f, CdTop, rw, up, null, car); CdPanel("ShopBar", ColL, CdTop - up - CdGap, ColW, bar);
            glass.gameObject.AddComponent<WheelWall>().Open(this, glass, car, spec, CdTop - up - CdGap, bar);
        }

        void SiteWheels(ref float y, float px, float pw)
        {
            var car = S.ActiveCar; var spec = car != null ? CarCatalog.Get(car) : null; var rows = new List<string[]>();
            if (spec != null) foreach (var k in WheelKinds.Stock(spec)) rows.Add(new[] { WheelKinds.Name(k), MenuKit.Money(WheelKinds.Price(S, car, spec, k)) });
            if (rows.Count > 0) PcTable(ref y, px, pw, new[] { "A SET FOR YOUR " + car.displayName.ToUpperInvariant(), "ON THE CAR" }, new[] { 0.66f, 0.34f }, rows, new Color(0.14f, 0.20f, 0.30f, 1f), "");
            PcPara("Six colors. We put them on it, you look, then you pay. The old set goes home with you, or we buy it.", 20, px, ref y, pw, PcInk);
        }

        public sealed partial class WheelWall : MonoBehaviour
        {
            sealed class Thing { public string key; public int color; public Vector3 at; public float r, out_; public GameObject o; public Material m; public Mesh mesh; public Button b; }
            LifeHomeScreen home; ShopRoom room; OwnedCar car, onIt; CarSpec spec; readonly List<Thing> things = new List<Thing>(); Thing cur; RectTransform words; Button buy, sets, fit; RectTransform shelf; readonly List<Button> rows = new List<Button>(); List<WheelKinds.Stored> mine = new List<WheelKinds.Stored>(); WheelKinds.Stored his, old; bool sure, open; readonly List<Button> dyes = new List<Button>(); Mesh tire; float top, barH, left, wide, buyW, buyAt, dyesAt; string said = ""; bool just;
            /// <summary>For the checks.</summary>
            public ShopRoom Room => room; public int Count => things.Count; public int Sets => mine.Count; 

            public void Open(LifeHomeScreen screen, RectTransform glass, OwnedCar his, CarSpec of, float barTop, float barHigh)
            {
                home = screen; car = his; spec = of; top = barTop; barH = barHigh; left = ColL; wide = ColW; var s = home.S; room = gameObject.AddComponent<ShopRoom>();
                room.Open(3.9f, 2.86f, -0.16f, new Color(0.66f, 0.66f, 0.64f), new Color(0.80f, 0.79f, 0.76f), new Color(0.40f, 0.46f, 0.55f)); if (!room.Works) return; size = WheelSize.Start(spec); Furnish(s);
                foreach (var t in things)
                {
                    var k = t; var r = room.OnPage(t.at - new Vector3(t.r, t.r, 0f), t.at + new Vector3(t.r, t.r, 0f)); var go = MenuKit.Rect(glass, "Btn_SHOP_" + t.key, Vector2.zero, Vector2.zero, r.position, r.size, Color.white); var img = go.GetComponent<Image>(); img.raycastTarget = true; var b = k.b = go.gameObject.AddComponent<Button>(); b.targetGraphic = img;
                    go.pivot = Vector2.zero; go.anchoredPosition = r.position; var c = b.colors; c.normalColor = new Color(1f, 1f, 1f, 0f); c.highlightedColor = new Color(1f, 1f, 1f, 0.08f); c.pressedColor = new Color(1f, 0.8f, 0.3f, 0.16f); c.selectedColor = new Color(1f, 0.78f, 0.30f, 0.12f); c.fadeDuration = 0.06f; b.colors = c;
                    b.onClick.AddListener(() => { Pick(k); MenuNav.Select(buy.interactable ? (Selectable)buy : dyes[0]); }); go.gameObject.AddComponent<OnCursor>().come = () => Pick(k);
                }
                buyW = CdTight ? 170f : 210f; int inks = WheelKinds.Shown(s); float dw = inks > 6 ? 39f : 46f, M = 14f, row = top - barH + M + 50f; buyAt = left + wide - M - buyW; dyesAt = buyAt - 16f - inks * (dw + 5f);
                for (int i = 0; i < inks; i++) { int k = i; var b = home.CdButton("Btn_SHOP_COLOR_" + i, dyesAt + i * (dw + 5f), row, dw, 50f, CdPressBg, () => Dye(k), 8f); dyes.Add(b); var ink = MenuKit.Stretch(b.transform, "Dye", Vector2.zero, Vector2.one, 5f, 5f, 5f, -5f, WheelKinds.Paints[i].chip); ink.GetComponent<Image>().raycastTarget = false; }
                buy = home.CdButton("Btn_SHOP_BUY", buyAt, row, buyW, 50f, MenuKit.Accent, Press, 10f); fit = home.CdButton("Btn_SHOP_FIT", buyAt - 12f - buyW, row, buyW, 50f, CdPressBg, PutOn, 10f); fit.gameObject.SetActive(false);
                sets = home.CdButton("Btn_SHOP_SETS", left + 12f, top + CdGap + 62f, SetsW, 50f, CdPressBg, () => Shelf(!open), 10f); sizes = home.CdButton("Btn_SHOP_SIZE", left + 12f + SetsW + 10f, top + CdGap + 62f, SizeW, 50f, CdPressBg, () => Sizes(!sizing), 10f); SetsWord(); SizeWord(); said = PlaceShops.Says(s, PlaceShops.WheelsId); Words();
            }

            void Furnish(LifeState s)
            {
                Color steel = new Color(0.72f, 0.73f, 0.75f), rubber = new Color(0.035f, 0.035f, 0.037f), counter = new Color(0.42f, 0.44f, 0.48f); float R = 0.31f; bool narrow = FrameW < 1.4f * (CdTop - top - CdGap); float x0 = narrow ? -1.44f : -1.30f, dx = narrow ? 1.00f : 1.18f, pile = narrow ? 1.46f : 1.62f;   // (a 4:3 screen shows less wall)
                var kinds = WheelKinds.Stock(spec);
                // six places on the wall: every kind in as many colors as there is room for
                const int places = 6; var each = new int[kinds.Count]; for (int i = 0; i < places; i++) each[i % kinds.Count]++;
                int n = 0; for (int k = 0; k < kinds.Count && n < places; k++) for (int c = 0; c < each[k]; c++, n++) Add(AsSized(WheelKinds.InPaint(kinds[k], c)), new Vector3(x0 + n % 3 * dx, n < 3 ? 2.16f : 1.38f, -0.17f), R);
                foreach (var t in things) { room.Box(new Vector3(t.at.x, t.at.y, -0.05f), new Vector3(0.05f, 0.05f, 0.10f), ShopRoom.Chrome, steel, 0.8f); }
                if (WheelKinds.Shown(s) > WheelKinds.RarePaint) Add(WheelKinds.InPaint(kinds[0], WheelKinds.RarePaint), new Vector3(pile, 0.755f + R, -0.62f), R);   // (the set they kept back, on the tires)
                // tires, for the look of it
                tire = Tire(); var black = room.Stuff(ShopRoom.Painted, rubber, 0.25f); for (int i = 0; i < 3; i++) room.Put("Tires", tire, black, new Vector3(pile + (i % 2) * 0.02f, 0.11f + i * 0.215f, -0.55f), Quaternion.Euler(0f, 0f, 90f));
                var l = new List<Vector4>(); foreach (var t in things) l.Add(new Vector4(t.at.x, t.at.y, t.r * 0.9f, t.r * 0.9f)); l.Add(new Vector4(pile, 0.33f, 0.32f, 0.33f)); room.Shades(l);
            }

            void Add(string key, Vector3 at, float r)
            {
                if (!WheelKinds.Cast(key, out var mesh, out var mat)) return; var t = new Thing { key = key, color = WheelKinds.PaintOf(key), at = at, r = r, mesh = mesh };
                t.m = room.Stuff(ShopRoom.Wheel, Color.white, 0.45f); t.m.mainTexture = mat.mainTexture; t.m.mainTextureScale = mat.mainTextureScale; t.m.mainTextureOffset = mat.mainTextureOffset; Ink(t); t.o = room.Put("Wheel", t.mesh, t.m, at, Quaternion.identity); things.Add(t); Stand(t);
            }
            void Ink(Thing t) { t.m.color = WheelKinds.Paints[t.color].ink; room.Dirty = true; }

            void Stand(Thing t)
            {
                if (t.o == null) return; var b = t.mesh.bounds; float k = t.r * 2f / Mathf.Max(0.05f, Mathf.Max(b.size.y, b.size.z)), e = t.out_ * t.out_ * (3f - 2f * t.out_); var turn = Quaternion.Euler(0f, 90f - 26f * e, 0f);
                t.o.transform.localScale = Vector3.one * k; t.o.transform.localRotation = turn; t.o.transform.localPosition = t.at + new Vector3(0f, 0f, -0.22f * e) - turn * (b.center * k); t.m.SetFloat("_Pick", e * 0.6f); room.Dirty = true;
            }
            void Update() { if (home == null || !room.Works) return; foreach (var t in things) { float want = t == cur ? 1f : 0f; if (t.out_ == want) continue; t.out_ = Mathf.MoveTowards(t.out_, want, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f) * 6f); Stand(t); } }

            void Pick(Thing t) { if (t == cur && old == null && !sure) return; cur = t; just = false; old = null; sure = false; OnCar(); Words(); SizeWord(); }

            // ---- his own sets, over the wall ---------------------------------------------------------------------------------------------------
            float SetsW => Mathf.Min(330f, Mathf.Round((FrameW - 34f) * 0.60f)); float FrameW => Mathf.Round(ColW * 0.56f);
            static string Says(Button b, string words, LifeHomeScreen home, float w, bool can, bool hot)
            {
                var was = b.transform.Find("Says"); if (was != null) { was.name = "Gone"; was.gameObject.SetActive(false); Kill(was.gameObject); }
                var l = home.EvLine(words, 26, -w * 0.5f + 8f, 0f, w - 16f, 50f, !can ? EvSilver : hot ? EvInk : Color.white, TextAnchor.MiddleCenter, true, b.transform); l.name = "Says"; b.interactable = can; ((Image)b.targetGraphic).color = can && hot ? MenuKit.Accent : CdPressBg; return words;
            }
            void SetsWord() { int n = home.S.wheelRack.Count; Says(sets, open ? "BACK TO THE WALL" : n == 0 ? "NO SETS TO SELL" : "SELL YOUR SETS (" + n + ")", home, SetsW, open || n > 0, false); }

            void Shelf(bool on)
            {
                open = on; sure = sureOn = false; old = null; just = false; his = null; cur = null; said = on ? "\"I buy used ones too, cash. What is on the car stays on it until another set is.\"" : PlaceShops.Says(home.S, PlaceShops.WheelsId); foreach (var t in things) if (t.b != null) t.b.gameObject.SetActive(!on); MakeList(); OnCar(); Words(); SetsWord(); SizeWord();
                if (on && rows.Count > 0) { Look(0); MenuNav.Select(rows[0]); } else MenuNav.Select(sets);
            }

            void MakeList()
            {
                if (shelf != null) { shelf.gameObject.SetActive(false); Kill(shelf.gameObject); shelf = null; } rows.Clear(); mine = WheelKinds.Mine(home.S); if (!open) return;
                float w = FrameW, up = CdTop - top - CdGap, G = 8f, foot = 74f, head = 38f; shelf = EvRound(home.body, "ShopSets", left, CdTop, w, up, new Color(0.075f, 0.075f, 0.080f, 1f), 4f); shelf.SetSiblingIndex(sets.transform.GetSiblingIndex());
                float room_ = up - foot - head; int n = mine.Count, cols = n * 54f > room_ ? 2 : 1, most = Mathf.Max(1, Mathf.FloorToInt((room_ + G) / 46f)) * cols, shown = Mathf.Min(n, most), lines = Mathf.Max(1, Mathf.CeilToInt(shown / (float)cols)); float cw = (w - 24f - (cols - 1) * G) / cols, ch = Mathf.Clamp((room_ + G) / lines - G, 38f, 58f);
                home.EvLine(shown < n ? "IN YOUR STORAGE  ·  " + shown + " OF " + n + " SETS" : "IN YOUR STORAGE", 22, -w * 0.5f + 14f, -6f, w - 28f, 28f, EvSilver, TextAnchor.MiddleLeft, true, shelf);
                for (int i = 0; i < shown; i++)
                {
                    int k = i; var t = mine[i]; var b = home.CdButton("Btn_SHOP_SET_" + i, left + 12f + (i % cols) * (cw + G), CdTop - head - (i / cols) * (ch + G), cw, ch, CdPressBg, () => { Look(k); MenuNav.Select(buy); }, 8f); rows.Add(b); b.transform.SetParent(shelf, true);
                    float pay = 84f; home.EvLine(WheelSets.Label(t.key), cols == 2 ? 20 : 24, -cw * 0.5f + 12f, 0f, cw - 36f - pay, ch, Color.white, TextAnchor.MiddleLeft, true, b.transform, 0.9f); home.EvLine(MenuKit.Money(t.offer), 24, cw * 0.5f - 12f - pay, 0f, pay, ch, MenuKit.Accent, TextAnchor.MiddleRight, true, b.transform);
                    b.gameObject.AddComponent<OnCursor>().come = () => Look(k);
                }
            }

            void Look(int i) { if (i >= mine.Count || his == mine[i]) return; his = mine[i]; sure = sureOn = false; OnCar(); Words(); }

            /// <summary>The big button: BUY on the wall, SELL on the list and for the set that has just come off. Nothing is sold on the first press.</summary>
            void Press()
            {
                var t = open ? his : old; if (t == null) { Buy(); return; } var s = home.S; string no = WheelKinds.NoSale(s, t); if (no != null) { home.Toast(no); return; } int p = WheelKinds.Offer(s, t);
                if (!sure) { sure = true; sureOn = false; var bare = WheelKinds.LeavesBare(s, t); said = bare != null ? "\"That leaves the " + bare.displayName + " on stands with nothing to put on it. " + MenuKit.Money(p) + ", and sold is sold?\"" : "\"" + MenuKit.Money(p) + " for the set, cash. Sold is sold?\""; Words(); return; }
                WheelKinds.Sell(s, t); LifeSimManager.Save(); home.moneyText.text = MenuKit.Money(s.money); said = "\"" + MenuKit.Money(p) + ". Good doing business with you.\""; sure = false; old = null;
                if (!open) { var back = cur != null ? cur.b : null; mine = WheelKinds.Mine(s); Words(); SetsWord(); MenuNav.Select(back != null ? back : sets); return; }
                his = null; if (s.wheelRack.Count == 0) { Shelf(false); SelectWall(); return; } MakeList(); SetsWord(); Look(0); MenuNav.Select(rows[0]);
            }
            void SelectWall() { if (things.Count > 0 && things[0].b != null) MenuNav.Select(things[0].b); }

            void PutOn()
            {
                if (his == null) return; var s = home.S; if (!sureOn && WheelKinds.No(s, car, spec, his.key, true) == null && Warned(his.key)) { sureOn = true; sure = false; Words(); return; } sureOn = false; string no = WheelKinds.Buy(s, car, spec, his.key, true); if (no != null) { home.Toast(no); return; }
                LifeSimManager.Save(); home.moneyText.text = MenuKit.Money(s.money); said = "\"They are on. The set that came off is on your list.\""; sure = false; his = null; MakeList(); SetsWord(); OnCar(); if (rows.Count > 0) { Look(0); MenuNav.Select(rows[0]); } else Words();
            }
            bool sureOn;
            /// <summary>A set that rubs is put on for him who wants it, after this (coordinator, 12-31).</summary>
            bool Warned(string key)
            {
                var v = WheelFit.Of(spec, key); if (v.result != WheelFit.Result.Rubs) return false; said = v.axle == 1 || v.lockDeg <= 0 ? "\"Fair warning: on this car it rubs over bumps. A noise, and the tires go sooner. Still want it?\"" : "\"Fair warning: on this car it rubs at full lock. It turns less, it makes a noise, and the tires go sooner. Still want it?\""; return true;
            }
            void Dye(int i) { if (cur == null) return; cur.color = i; cur.key = WheelKinds.InPaint(cur.key, i); just = false; old = null; sure = false; Ink(cur); OnCar(); Words(); }
            void OnCar() { onIt = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(car)); string key = open ? his?.key : cur?.key; if (key != null && (car.noWheels || open || key != WheelSets.Current(car, spec))) { onIt.noWheels = false; onIt.wheelKey = key; WheelSets.Rims(home.S, onIt, null, null, false); if (open && his.rash != null) WheelSets.Scratches(home.S, onIt, his.rash); } home.Viewer.ShowOwned(onIt, spec); }

            void Buy()
            {
                if (cur == null) return; var s = home.S; if (!sure && WheelKinds.No(s, car, spec, cur.key, false) == null && Warned(cur.key)) { sure = true; Words(); return; } bool here = WheelKinds.CarHere(s); string off = WheelSets.Current(car, spec), no = WheelKinds.Buy(s, car, spec, cur.key, false); if (no != null) { home.Toast(no); return; }
                LifeSimManager.Save(); home.moneyText.text = MenuKit.Money(s.money); just = true; sure = false; mine = WheelKinds.Mine(s); old = here ? mine.FindLast(x => x.key == off) : null; SetsWord(); said = old != null ? "\"They are on. The old set is in your trunk. I would give you " + MenuKit.Money(old.offer) + " for it.\"" : here ? "\"They are on. The old set is in your trunk.\"" : "\"They are yours. Bring the car, or put them on at home.\""; var back = sizing ? sizes : cur.b; Words(); MenuNav.Select(back);
            }

            void Words()
            {
                if (words != null) { words.gameObject.SetActive(false); Kill(words.gameObject); } var s = home.S; words = PcRect(home.body, "ShopWords", left, top, wide, barH, Color.clear); words.GetComponent<Image>().raycastTarget = false; float M = 14f, x = -wide * 0.5f + M, w = dyesAt - left - 2f * M, row = -barH + M + 50f;
                Text Line(string t, int size, float lx, float y, float lw, float h, Color ink, bool bold) => home.EvLine(t, size, lx, y, lw, h, ink, TextAnchor.MiddleLeft, bold, words); Line(said, 22, x, -6f, wide - 2f * M, 30f, EvSilver, false);
                if (open) { foreach (var d in dyes) d.gameObject.SetActive(false); buy.gameObject.SetActive(his != null); fit.gameObject.SetActive(his != null); float tw = buyAt - 12f - buyW - left - 2f * M;
                    if (his == null) { Line("Press a set to have it on your car.", 24, x, row, wide - 2f * M, 50f, Color.white, false); return; }
                    Line(WheelSets.Label(his.key), 28, x, row + 4f, tw, 30f, Color.white, true); int sc = his.Scratched; string what = !WheelSize.Has(his.key) ? "YOUR OWN SET" : WheelFit.Of(spec, his.key).why + "  ·  " + WheelSize.Words(WheelKinds.EffectOf(spec, his.key), WheelKinds.EffectOf(spec, WheelSets.Current(car, spec))); Line(what + (sc == 0 ? ", NO SCRATCHES" : ", " + (sc == 1 ? "ONE RIM" : sc + " RIMS") + " SCRATCHED"), 20, x, row - 26f, tw, 26f, EvSilver, false);
                    string none = WheelKinds.NoSale(s, his), not = WheelKinds.No(s, car, spec, his.key, true); int pay = WheelKinds.Offer(s, his); Says(buy, none ?? (sure ? "SURE?  " : "SELL  ") + MenuKit.Money(pay), home, buyW, none == null, true); Says(fit, not ?? (sureOn ? "SURE?  " : "PUT ON  ") + MenuKit.Money(WheelKinds.MountFee), home, buyW, not == null, false); return; }
                fit.gameObject.SetActive(false); if (cur == null) { Line("Every wheel you look at is on your car.", 24, x, row, wide - 2f * M, 50f, Color.white, false); foreach (var d in dyes) d.gameObject.SetActive(false); buy.gameObject.SetActive(false); return; }
                string no = just ? "ON YOUR CAR NOW" : WheelKinds.No(s, car, spec, cur.key, false); if (just && !WheelKinds.CarHere(s)) no = "IN YOUR GARAGE"; int price = WheelKinds.Price(s, car, spec, cur.key), tag = WheelKinds.Tag(s, car, spec, cur.key);
                Line(WheelKinds.Name(cur.key) + (WheelSize.Read(cur.key, out var at) ? "  ·  " + WheelSize.Short(at) : ""), 28, x, row + 4f, w, 30f, Color.white, true); bool sized = WheelSize.Read(cur.key, out var z); int kg = !sized && WheelKinds.Light(cur.key) ? spec.kg - CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels))) : 0;
                string under = old != null ? "ON YOUR CAR NOW  ·  THE OLD SET: " + WheelSets.Label(old.key) : WheelKinds.Paints[cur.color].name + "  ·  " + MenuKit.Money(price) + (price < tag ? " INSTEAD OF " + MenuKit.Money(tag) : "") + (kg > 0 ? "  ·  " + Mathf.RoundToInt(Upgrades.WeightIn(kg)) + " " + Upgrades.WeightUnit.ToUpperInvariant() + " LIGHTER" : "") + (sized && !sizing ? "  ·  " + WheelFit.Of(spec, z).why + "  ·  " + WheelSize.Words(WheelKinds.EffectOf(spec, cur.key), WheelKinds.EffectOf(spec, WheelSets.Current(car, spec))) : ""); Line(under, 20, x, row - 26f, w, 26f, EvSilver, false);
                for (int i = 0; i < dyes.Count; i++) { bool on = i == cur.color; dyes[i].gameObject.SetActive(true); ((Image)dyes[i].targetGraphic).color = on ? Color.white : CdPressBg; }
                buy.gameObject.SetActive(true); if (old != null) Says(buy, (sure ? "SURE?  " : "SELL OLD  ") + MenuKit.Money(WheelKinds.Offer(s, old)), home, buyW, true, true); else Says(buy, no ?? (sure ? "SURE?  " : "BUY  ") + MenuKit.Money(price), home, buyW, no == null, true);
            }

            /// <summary>The editor's pictures: this one in his hand (a part of its key).</summary>
            public void Now(string key) { if (key.StartsWith("%")) { foreach (var t in things) if (cur == null && InSizes(t.key)) Pick(t); if (WheelSize.Read("@w:x::" + key.Substring(1), out var z)) { size = z; foreach (var t in things) t.key = AsSized(t.key); } Sizes(true); foreach (var t in things) { t.out_ = t == cur ? 1f : 0f; Stand(t); } room.Draw(); return; } if (key.StartsWith("#")) { Shelf(true); if (key == "#sure") Press(); if (key == "#last") Look(mine.Count - 1); foreach (var r in rows) { ((Image)r.targetGraphic).color = r == rows[Mathf.Max(0, mine.IndexOf(his))] ? new Color(0.36f, 0.30f, 0.16f, 1f) : CdPressBg; } room.Draw(); return; } if (key.StartsWith("+")) { key = key.Substring(1); foreach (var t in things) if (t.key.Contains(key) && cur == null) Pick(t); Press(); key = ""; } foreach (var t in things) if (key != "" && t.key.Contains(key) && cur == null) Pick(t); foreach (var t in things) { t.out_ = t == cur ? 1f : 0f; Stand(t); } Words(); room.Draw(); }

            /// <summary>One tire, its axle along x.</summary>
            static Mesh Tire()
            {
                var v = new List<Vector3>(); var t = new List<int>(); var shape = new[] { (0.205f, -0.085f), (0.24f, -0.103f), (0.285f, -0.105f), (0.308f, -0.085f), (0.312f, 0f), (0.308f, 0.085f), (0.285f, 0.105f), (0.24f, 0.103f), (0.205f, 0.085f), (0.215f, 0f), (0.205f, -0.085f) }; const int N = 40; int m = shape.Length;
                for (int i = 0; i <= N; i++) { float a = i * Mathf.PI * 2f / N; foreach (var (r, x) in shape) v.Add(new Vector3(x, Mathf.Cos(a) * r, Mathf.Sin(a) * r)); }
                for (int i = 0; i < N; i++) for (int j = 0; j < m - 1; j++) { int a = i * m + j, b = a + m; t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b }); }
                var k = new Mesh { name = "Shop tire", hideFlags = HideFlags.DontSave }; k.SetVertices(v); k.SetTriangles(t, 0); k.RecalculateNormals(); k.RecalculateBounds(); return k;
            }
            static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else DestroyImmediate(o); }
            void OnDestroy() { Kill(tire); if (home != null && home.S != null) WheelKinds.Forget(home.S); }
        }
    }
}

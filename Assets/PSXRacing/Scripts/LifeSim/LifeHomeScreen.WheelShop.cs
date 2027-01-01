using System.Collections.Generic;
using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROLLING STOCK, the wheel shop, from the inside (owner, 2026-12-30 and 12-31; WheelKinds.cs has the wheels and what a set costs): the wheels on the
    /// wall, his own sets out of the garage on the floor under them, and beside it his car. What the cursor is on is on his car at once; the car turns with a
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
            PcPara("Six colors. We put them on it, you look, then you pay. The old set goes home with you.", 20, px, ref y, pw, PcInk);
        }

        public sealed class WheelWall : MonoBehaviour
        {
            sealed class Thing { public string key; public bool his; public int color; public Vector3 at; public float r, out_; public GameObject o; public Material m; public Mesh mesh; public Button b; }
            LifeHomeScreen home; ShopRoom room; OwnedCar car, onIt; CarSpec spec; readonly List<Thing> things = new List<Thing>(); Thing cur; RectTransform words; Button buy; readonly List<Button> dyes = new List<Button>(); Mesh tire; float top, barH, left, wide, buyW, buyAt, dyesAt; string said = ""; bool just;
            /// <summary>For the checks.</summary>
            public ShopRoom Room => room; public int Count => things.Count;

            public void Open(LifeHomeScreen screen, RectTransform glass, OwnedCar his, CarSpec of, float barTop, float barHigh)
            {
                home = screen; car = his; spec = of; top = barTop; barH = barHigh; left = ColL; wide = ColW; var s = home.S; room = gameObject.AddComponent<ShopRoom>();
                room.Open(3.9f, 2.86f, -0.16f, new Color(0.66f, 0.66f, 0.64f), new Color(0.80f, 0.79f, 0.76f), new Color(0.40f, 0.46f, 0.55f)); if (!room.Works) return; Furnish(s);
                foreach (var t in things)
                {
                    var k = t; var r = room.OnPage(t.at - new Vector3(t.r, t.r, 0f), t.at + new Vector3(t.r, t.r, 0f)); var go = MenuKit.Rect(glass, "Btn_SHOP_" + t.key, Vector2.zero, Vector2.zero, r.position, r.size, Color.white); var img = go.GetComponent<Image>(); img.raycastTarget = true; var b = k.b = go.gameObject.AddComponent<Button>(); b.targetGraphic = img;
                    go.pivot = Vector2.zero; go.anchoredPosition = r.position; var c = b.colors; c.normalColor = new Color(1f, 1f, 1f, 0f); c.highlightedColor = new Color(1f, 1f, 1f, 0.08f); c.pressedColor = new Color(1f, 0.8f, 0.3f, 0.16f); c.selectedColor = new Color(1f, 0.78f, 0.30f, 0.12f); c.fadeDuration = 0.06f; b.colors = c;
                    b.onClick.AddListener(() => { Pick(k); MenuNav.Select(buy.interactable || k.his ? (Selectable)buy : dyes[0]); }); go.gameObject.AddComponent<OnCursor>().come = () => Pick(k);
                }
                buyW = CdTight ? 170f : 210f; int inks = WheelKinds.Shown(s); float dw = inks > 6 ? 39f : 46f, M = 14f, row = top - barH + M + 50f; buyAt = left + wide - M - buyW; dyesAt = buyAt - 16f - inks * (dw + 5f);
                for (int i = 0; i < inks; i++) { int k = i; var b = home.CdButton("Btn_SHOP_COLOR_" + i, dyesAt + i * (dw + 5f), row, dw, 50f, CdPressBg, () => Dye(k), 8f); dyes.Add(b); var ink = MenuKit.Stretch(b.transform, "Dye", Vector2.zero, Vector2.one, 5f, 5f, 5f, -5f, WheelKinds.Paints[i].chip); ink.GetComponent<Image>().raycastTarget = false; }
                buy = home.CdButton("Btn_SHOP_BUY", buyAt, row, buyW, 50f, MenuKit.Accent, Buy, 10f); said = PlaceShops.Says(s, PlaceShops.WheelsId); Words();
            }

            void Furnish(LifeState s)
            {
                Color steel = new Color(0.72f, 0.73f, 0.75f), rubber = new Color(0.035f, 0.035f, 0.037f), counter = new Color(0.42f, 0.44f, 0.48f); float R = 0.31f; var kinds = WheelKinds.Stock(spec);
                // six places on the wall: every kind in as many colors as there is room for
                const int places = 6; var each = new int[kinds.Count]; for (int i = 0; i < places; i++) each[i % kinds.Count]++;
                int n = 0; for (int k = 0; k < kinds.Count && n < places; k++) for (int c = 0; c < each[k]; c++, n++) Add(WheelKinds.InPaint(kinds[k], c), false, new Vector3(-1.30f + n % 3 * 1.18f, n < 3 ? 2.16f : 1.38f, -0.17f), R);
                foreach (var t in things) { room.Box(new Vector3(t.at.x, t.at.y, -0.05f), new Vector3(0.05f, 0.05f, 0.10f), ShopRoom.Chrome, steel, 0.8f); }
                if (WheelKinds.Shown(s) > WheelKinds.RarePaint) Add(WheelKinds.InPaint(kinds[0], WheelKinds.RarePaint), false, new Vector3(1.62f, 0.755f + R, -0.62f), R);   // (the set they kept back, on the tires)
                // his own, out of the garage: on a low rack before the wall
                var mine = new List<string>(); foreach (var k in s.wheelRack) if (!mine.Contains(k) && mine.Count < 4) mine.Add(k);
                if (mine.Count > 0) { room.Box(new Vector3(-0.35f, 0.10f, -0.62f), new Vector3(2.95f, 0.05f, 0.50f), ShopRoom.Painted, counter, 0.5f); foreach (float x in new[] { -1.75f, 1.05f }) room.Box(new Vector3(x, 0.05f, -0.62f), new Vector3(0.05f, 0.10f, 0.46f), ShopRoom.Painted, counter, 0.5f); room.Box(new Vector3(-0.35f, 0.46f, -0.42f), new Vector3(2.95f, 0.035f, 0.035f), ShopRoom.Chrome, steel, 0.8f); }
                for (int i = 0; i < mine.Count; i++) Add(mine[i], true, new Vector3(-1.45f + i * 0.73f, 0.125f + R, -0.62f), R);
                // tires, for the look of it
                tire = Tire(); var black = room.Stuff(ShopRoom.Painted, rubber, 0.25f); for (int i = 0; i < 3; i++) room.Put("Tires", tire, black, new Vector3(1.62f + (i % 2) * 0.02f, 0.11f + i * 0.215f, -0.55f), Quaternion.Euler(0f, 0f, 90f));
                var l = new List<Vector4>(); foreach (var t in things) if (!t.his) l.Add(new Vector4(t.at.x, t.at.y, t.r * 0.9f, t.r * 0.9f)); l.Add(new Vector4(1.62f, 0.33f, 0.32f, 0.33f)); room.Shades(l);
            }

            void Add(string key, bool his, Vector3 at, float r)
            {
                if (!WheelKinds.Cast(key, out var mesh, out var mat)) return; var t = new Thing { key = key, his = his, color = WheelKinds.PaintOf(key), at = at, r = r, mesh = mesh };
                t.m = room.Stuff(ShopRoom.Wheel, Color.white, 0.45f); t.m.mainTexture = mat.mainTexture; t.m.mainTextureScale = mat.mainTextureScale; t.m.mainTextureOffset = mat.mainTextureOffset; Ink(t); t.o = room.Put("Wheel", t.mesh, t.m, at, Quaternion.identity); things.Add(t); Stand(t);
            }
            void Ink(Thing t) { t.m.color = WheelKinds.Paints[t.color].ink; room.Dirty = true; }

            void Stand(Thing t)
            {
                if (t.o == null) return; var b = t.mesh.bounds; float k = t.r * 2f / Mathf.Max(0.05f, Mathf.Max(b.size.y, b.size.z)), e = t.out_ * t.out_ * (3f - 2f * t.out_); var turn = Quaternion.Euler(t.his ? 8f : 0f, 90f - 26f * e, 0f);
                t.o.transform.localScale = Vector3.one * k; t.o.transform.localRotation = turn; t.o.transform.localPosition = t.at + new Vector3(0f, 0f, -0.22f * e) - turn * (b.center * k); t.m.SetFloat("_Pick", e * 0.6f); room.Dirty = true;
            }
            void Update() { if (home == null || !room.Works) return; foreach (var t in things) { float want = t == cur ? 1f : 0f; if (t.out_ == want) continue; t.out_ = Mathf.MoveTowards(t.out_, want, Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f) * 6f); Stand(t); } }

            void Pick(Thing t) { if (t == cur) return; cur = t; just = false; OnCar(); Words(); }
            void Dye(int i) { if (cur == null || cur.his) return; cur.color = i; cur.key = WheelKinds.InPaint(cur.key, i); just = false; Ink(cur); OnCar(); Words(); }
            void OnCar() { onIt = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(car)); if (cur != null && (car.noWheels || cur.key != WheelSets.Current(car, spec))) { onIt.noWheels = false; onIt.wheelKey = cur.key; WheelSets.Rims(home.S, onIt, null, cur.his ? cur.key : null, false); } home.Viewer.ShowOwned(onIt, spec); }

            void Buy()
            {
                if (cur == null) return; var s = home.S; bool here = WheelKinds.CarHere(s); string no = WheelKinds.Buy(s, car, spec, cur.key, cur.his); if (no != null) { home.Toast(no); return; }
                LifeSimManager.Save(); home.moneyText.text = MenuKit.Money(s.money); just = true; said = here ? "\"They are on. The old set is in your trunk.\"" : "\"They are yours. Bring the car, or put them on at home.\""; var back = cur.b; Words(); MenuNav.Select(back);
            }

            void Words()
            {
                if (words != null) { words.gameObject.SetActive(false); Kill(words.gameObject); } var s = home.S; words = PcRect(home.body, "ShopWords", left, top, wide, barH, Color.clear); words.GetComponent<Image>().raycastTarget = false; float M = 14f, x = -wide * 0.5f + M, w = dyesAt - left - 2f * M, row = -barH + M + 50f;
                Text Line(string t, int size, float lx, float y, float lw, float h, Color ink, bool bold) => home.EvLine(t, size, lx, y, lw, h, ink, TextAnchor.MiddleLeft, bold, words); Line(said, 22, x, -6f, wide - 2f * M, 30f, EvSilver, false);
                if (cur == null) { Line("Every wheel you look at is on your car.", 24, x, row, wide - 2f * M, 50f, Color.white, false); foreach (var d in dyes) d.gameObject.SetActive(false); buy.gameObject.SetActive(false); return; }
                string no = just ? "ON YOUR CAR NOW" : WheelKinds.No(s, car, spec, cur.key, cur.his); if (just && !WheelKinds.CarHere(s)) no = "IN YOUR GARAGE"; int price = cur.his ? WheelKinds.MountFee : WheelKinds.Price(s, car, spec, cur.key), tag = cur.his ? price : WheelKinds.Tag(s, car, spec, cur.key);
                Line(cur.his ? WheelSets.Label(cur.key) : WheelKinds.Name(cur.key), 28, x, row + 4f, w, 30f, Color.white, true); int kg = WheelKinds.Light(cur.key) ? spec.kg - CarTune.WeightAtStage(spec.kg, spec.minKg, CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels))) : 0;
                string under = cur.his ? "YOUR OWN SET, OUT OF YOUR GARAGE" : WheelKinds.Paints[cur.color].name + "  ·  " + MenuKit.Money(price) + (price < tag ? " INSTEAD OF " + MenuKit.Money(tag) : "") + (kg > 0 ? "  ·  " + Mathf.RoundToInt(Upgrades.WeightIn(kg)) + " " + Upgrades.WeightUnit.ToUpperInvariant() + " LIGHTER" : ""); Line(under, 20, x, row - 26f, w, 26f, EvSilver, false);
                for (int i = 0; i < dyes.Count; i++) { bool on = i == cur.color; dyes[i].gameObject.SetActive(!cur.his); ((Image)dyes[i].targetGraphic).color = on ? Color.white : CdPressBg; }
                buy.gameObject.SetActive(true); buy.interactable = no == null; var old = buy.transform.Find("Says"); if (old != null) { old.name = "Gone"; old.gameObject.SetActive(false); Kill(old.gameObject); }
                var l = home.EvLine(no ?? (cur.his ? "PUT ON  " : "BUY  ") + MenuKit.Money(price), 26, -buyW * 0.5f + 8f, 0f, buyW - 16f, 50f, no == null ? EvInk : EvSilver, TextAnchor.MiddleCenter, true, buy.transform); l.name = "Says"; ((Image)buy.targetGraphic).color = no == null ? MenuKit.Accent : CdPressBg;
            }

            /// <summary>The editor's pictures: this one in his hand (a part of its key).</summary>
            public void Now(string key) { foreach (var t in things) if (key != "" && t.key.Contains(key) && cur == null) Pick(t); foreach (var t in things) { t.out_ = t == cur ? 1f : 0f; Stand(t); } Words(); room.Draw(); }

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

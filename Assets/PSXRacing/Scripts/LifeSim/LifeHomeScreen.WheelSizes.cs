using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE SIZE OF THE SET HE LOOKS AT (owner, 2026-12-31: "different diameters, widths, and offsets"), over the wall: front and rear together or alone, three
    /// steps to press, and for somebody who does not know offsets one sentence and a cut through the wheel in its arch, drawn from the same measures that judge
    /// it (WheelFit). What it does on his car stands there in words before he pays. Only for the shop's own wheels; the track wheels are cast in the car's size.
    /// </summary>
    public partial class LifeHomeScreen
    {
        public sealed partial class WheelWall
        {
            const string Sentence = "\"A lower offset moves the wheel out toward the fender, a higher one in toward the strut.\"";
            static readonly Color StrutInk = new Color(0.55f, 0.57f, 0.60f), SheetInk = new Color(0.075f, 0.075f, 0.080f, 1f);
            WheelSize.Set size; bool sizing; int part; Button sizes; RectTransform sheet, facts; readonly List<Button> knobs = new List<Button>();
            static bool InSizes(string key) => WheelKinds.DesignOf(key) != null;
            string AsSized(string key) => InSizes(key) ? WheelSize.Sized(key, size) : key;
            float SizeW => FrameW - 24f - SetsW - 10f;

            void SizeWord() { bool can = !open && cur != null && InSizes(cur.key); sizes.gameObject.SetActive(sizing || can); if (sizing || can) Says(sizes, sizing ? "BACK TO THE WALL" : "CHOOSE A SIZE", home, SizeW, true, sizing); }

            void Sizes(bool on)
            {
                if (on && (open || cur == null || !InSizes(cur.key))) return; sizing = on; sure = sureOn = false; old = null; just = false; knobs.Clear(); if (sheet != null) { sheet.gameObject.SetActive(false); Kill(sheet.gameObject); sheet = facts = null; }
                foreach (var t in things) if (t.b != null) t.b.gameObject.SetActive(!on); sets.gameObject.SetActive(!on); if (on) { said = Sentence; Sheet(); } OnCar(); Words(); SizeWord(); MenuNav.Select(on ? knobs[4] : sizes);
            }

            /// <summary>Front and rear (0), front (1), rear (2): the axles a step is for.</summary>
            bool On(int axle) => part == 0 || part == axle + 1;
            static WheelSize.Axle Moved(WheelSize.Axle a, int what, int by) { if (what == 0) a.dia += by; else if (what == 1) a.half += by; else a.offset += by * WheelSize.OffsetStep; return a; }
            void Step(int what, int by)
            {
                var z = size; bool any = false; for (int i = 0; i < 2; i++) { if (!On(i)) continue; var a = Moved(z.Of(i), what, by); if (!WheelSize.Made(spec, i, a)) continue; z = z.With(i, a); any = true; }
                if (!any) { said = what == 0 ? by > 0 ? "\"Any bigger and there is no tire for it on this car.\"" : "\"Any smaller and it will not go over the brakes.\"" : "\"Nobody makes them any further than that.\""; Words(); return; }
                size = z; said = Sentence; sure = sureOn = false; old = null; just = false; foreach (var t in things) t.key = AsSized(t.key); OnCar(); Words(); Facts();
            }
            void Part(int p) { part = p; for (int i = 0; i < 3; i++) ((Image)knobs[i].targetGraphic).color = i == p ? new Color(0.36f, 0.30f, 0.16f, 1f) : CdPressBg; Facts(); }

            // ---- where things stand on the sheet: the steps left, the drawing and what it says right -----------------------------------------------------
            float stepW, rowH, rowsTop; const float Gap = 6f, Head = 36f, Foot = 74f;
            void Sheet()
            {
                float w = FrameW, up = CdTop - top - CdGap; stepW = Mathf.Round(w * (w < 600f ? 0.50f : 0.46f)) - 18f; rowsTop = -Head; rowH = Mathf.Clamp((up - Head - Foot - 3f * Gap) / 4f, 36f, 56f);
                sheet = EvRound(home.body, "ShopSize", left, CdTop, w, up, SheetInk, 4f); sheet.SetSiblingIndex(sets.transform.GetSiblingIndex());
                Button Knob(string name, float x, float y, float bw, string words, UnityEngine.Events.UnityAction act) { var b = home.CdButton(name, left + x, CdTop + y, bw, rowH, CdPressBg, act, 8f); b.transform.SetParent(sheet, true); home.EvLine(words, 24, -bw * 0.5f + 4f, 0f, bw - 8f, rowH, Color.white, TextAnchor.MiddleCenter, true, b.transform); knobs.Add(b); return b; }
                float tab = (stepW - 2f * Gap) / 3f; for (int i = 0; i < 3; i++) { int p = i; Knob("Btn_SHOP_SIZE_" + new[] { "BOTH", "FRONT", "REAR" }[i], 12f + i * (tab + Gap), rowsTop, tab, new[] { "BOTH", "FRONT", "REAR" }[i], () => Part(p)); }
                for (int i = 0; i < 3; i++) { int k = i; float y = rowsTop - (i + 1) * (rowH + Gap), b = Mathf.Min(64f, rowH + 8f); Knob("Btn_SHOP_LESS_" + i, 12f + stepW * 0.36f, y, b, "-", () => Step(k, -1)); Knob("Btn_SHOP_MORE_" + i, 12f + stepW - b, y, b, "+", () => Step(k, 1)); }
                Part(part);
            }

            static string Num(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            static string Inch(float mm) => Num(Mathf.Abs(mm) / 25.4f) + " IN";
            static Color Ink(WheelFit.Result r) => r == WheelFit.Result.Fits ? MenuKit.Good : r == WheelFit.Result.SticksOut ? MenuKit.Accent : MenuKit.Bad;
            void Facts()
            {
                if (sheet == null) return; if (facts != null) { facts.gameObject.SetActive(false); Kill(facts.gameObject); }
                float w = FrameW, up = CdTop - top - CdGap; facts = PcRect(sheet, "Facts", -w * 0.5f, 0f, w, up, Color.clear); facts.GetComponent<Image>().raycastTarget = false; facts.SetAsFirstSibling();
                void Line(string t, int s, float x, float y, float lw, float h, Color ink, TextAnchor at = TextAnchor.MiddleLeft, bool bold = true) => home.EvLine(t, s, -w * 0.5f + x, y, lw, h, ink, at, bold, facts);
                var stock = WheelSize.Stock(spec); Line("SIZE  ·  " + car.displayName.ToUpperInvariant() + "  ·  FROM THE FACTORY " + WheelSize.Short(stock), 22, 14f, -5f, w - 28f, 28f, EvSilver);
                for (int i = 0; i < 3; i++)
                {
                    float y = rowsTop - (i + 1) * (rowH + Gap), b = Mathf.Min(64f, rowH + 8f), x = 12f + stepW * 0.36f + b; string Of(WheelSize.Axle a) => i == 0 ? a.dia.ToString() : i == 1 ? Num(a.Inches) : (a.offset < 0 ? "-" : "+") + Mathf.Abs(a.offset); string f = Of(size.f), r = Of(size.r);
                    Line(new[] { "DIAMETER", "WIDTH", "OFFSET" }[i], 22, 14f, y, stepW * 0.36f - 8f, rowH, EvSilver); Line((part == 1 || part == 0 && f == r ? f : part == 2 ? r : f + " / " + r) + (i < 2 ? " IN" : " MM"), 26, x + 3f, y, 12f + stepW - b - x - 6f, rowH, i == 2 ? MenuKit.Accent : Color.white, TextAnchor.MiddleCenter);
                }
                // what it does, in words, and the cut through the axle it is about
                var all = WheelFit.Of(spec, size); int axle = part == 0 ? all.axle : part - 1; var v = WheelFit.At(spec, size, axle); var a = size.Of(axle); float rx = stepW + 30f, rw = w - rx - 14f, rt = -Head;
                Line(all.why, 28, rx, rt, rw, 32f, Ink(all.result)); Line(WheelSize.Words(WheelKinds.EffectOf(spec, cur != null ? cur.key : ""), WheelKinds.EffectOf(spec, WheelSets.Current(car, spec))), 20, rx, rt - 32f, rw, 24f, Color.white);
                float free = up - Head - Foot - 62f; bool beside = rw >= 330f; float fw = beside ? rw * 0.46f : rw, fh = 4f * 24f, pw = beside ? rw - fw - 10f : rw, ph = beside ? free : free - fh - 6f, fx = beside ? rx + pw + 10f : rx, fy = beside ? rt - 62f : rt - 62f - ph - 6f;
                Line(axle == 0 ? "FRONT TIRE " + WheelSize.Label(spec, 0, a) : "REAR TIRE " + WheelSize.Label(spec, 1, a), 20, fx, fy, fw, 24f, Color.white);
                Line(v.outMm > 3f ? Inch(v.outMm) + " PAST THE FENDER" : Inch(v.outMm) + " INSIDE THE FENDER", 20, fx, fy - 24f, fw, 24f, v.outMm > 3f ? MenuKit.Accent : EvSilver);
                Line(v.strutMm < 0f ? "HITS THE STRUT" : "ABOUT " + Inch(v.strutMm) + " TO THE STRUT", 20, fx, fy - 48f, fw, 24f, v.strutMm < 0f ? MenuKit.Bad : EvSilver);
                Line(v.lockDeg >= WheelSize.FullLock || axle == 1 ? "FREE OVER BUMPS" : v.lockDeg <= 0 ? "TOUCHES OVER BUMPS" : "TOUCHES FROM " + v.lockDeg + " DEGREES", 20, fx, fy - 72f, fw, 24f, v.result == WheelFit.Result.Rubs ? MenuKit.Bad : EvSilver);
                if (ph > 60f) Cut(rx, rt - 62f, pw, ph, axle, a, v);
            }

            /// <summary>The upper half of the wheel cut through its axle, seen from the front of the car, the outside to the right. Everything in millimeters from the
            /// fender's edge: the tire ends where WheelFit says it ends, the strut stands where it says the strut stands.</summary>
            void Cut(float x, float y, float w, float h, int axle, WheelSize.Axle a, WheelFit.Verdict v)
            {
                var p = EvRound(facts, "Cut", -FrameW * 0.5f + x, y, w, h, new Color(0.17f, 0.18f, 0.20f, 1f), 6f); p.gameObject.AddComponent<RectMask2D>();
                float t = WheelSize.Tire(spec, axle, a), wall = WheelSize.Sidewall(spec, axle, a), rim = a.dia * 12.7f, R = rim + wall, own = WheelSize.Tire(spec, axle, WheelSize.Stock(spec).Of(axle)); float high = R + 72f, inside = own + WheelSize.StrutRoom + 84f, outside = 84f, k = Mathf.Min(h / high, w / (inside + outside)), zero = w * 0.5f - outside * k - (w - (inside + outside) * k) * 0.5f;
                void Box(float x0, float x1, float y0, float y1, Color c, float round = 0f) { float bw = Mathf.Max(2f, (x1 - x0) * k), bh = Mathf.Max(2f, (y1 - y0) * k), l = zero + x0 * k, up = -(h - y1 * k); if (round > 0f) EvRound(p, "b", l, up, bw, bh, c, round); else PcRect(p, "b", l, up, bw, bh, c); }
                float o = v.outMm, c0 = o - t * 0.5f, hub = c0 + a.offset, strut = o - t - v.strutMm, half = a.Inches * 12.7f; Color metal = new Color(0.78f, 0.79f, 0.81f), body = new Color(0.36f, 0.45f, 0.56f), black = new Color(0.035f, 0.035f, 0.038f), iron = new Color(0.36f, 0.34f, 0.33f);
                Box(-inside, 0f, R + 52f, high, body); Box(-9f, 0f, R + 6f, high, body);                                                                      // the fender and its edge
                Box(strut - 44f, strut, R * 0.45f, high, v.strutMm < 0f ? MenuKit.Bad : StrutInk, 3f); Box(strut - 44f, hub - 20f, 0f, 34f, StrutInk);              // the strut, the axle
                Box(hub - 36f, hub - 2f, 0f, Mathf.Min(rim * 0.72f, 150f), iron);                                                                                   // the brake
                Box(o - t, o, rim - 8f, R, black, 5f); if (o > 3f) Box(0f, o, rim - 8f, R, new Color(MenuKit.Accent.r, MenuKit.Accent.g, MenuKit.Accent.b, 0.85f)); // the tire, and what of it stands past the fender
                Box(c0 - half, c0 + half, rim - 20f, rim - 8f, metal); Box(c0 - half - 4f, c0 - half + 5f, rim - 20f, rim + 9f, metal); Box(c0 + half - 5f, c0 + half + 4f, rim - 20f, rim + 9f, metal); Box(hub, hub + 16f, 0f, rim - 12f, metal);   // the rim
                Box(c0 - 1.5f, c0 + 1.5f, 0f, R, new Color(1f, 1f, 1f, 0.35f)); float m = R * 0.34f; Box(Mathf.Min(c0, hub), Mathf.Max(c0, hub), m, m + 9f, MenuKit.Accent);   // its middle, and the offset from there to the hub
            }
        }
    }
}

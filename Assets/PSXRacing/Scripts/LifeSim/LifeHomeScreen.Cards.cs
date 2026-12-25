using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222: the pieces the one-screen house pages are made of (THE JOB, BILLS, CHANGE PLATE, the NOW card, DRIVE):
    /// a panel to read, a card to press (lighter, with a chevron), a round icon, a status pill whose word and colour say
    /// the same thing, a big action button with a line under its caption, a bar and a row of dots. Every length comes
    /// from the page's own room (<see cref="CdFloor"/>), so a page fills the PC's column and a phone's without a pager.
    /// Built on the event pages' kit (LifeHomeScreen.EventLook.cs): the same rounded tiles and narrow letters.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The lowest a one-screen page may put anything.</summary>
        static float CdFloor => -(BodyH - 8f);
        const float CdTop = -10f, CdGap = 10f;
        /// <summary>The phone's short column (560 units high): a little less air everywhere.</summary>
        static bool CdTight => MenuKit.DesignHeight < 640f;

        static readonly Color CdPanelBg = new Color(0.075f, 0.075f, 0.080f, 0.96f);   // to read: darker than the page
        static readonly Color CdPressBg = new Color(0.215f, 0.215f, 0.225f, 1f);      // to press: lighter than the page
        static readonly Color CdAmberBg = new Color(0.235f, 0.180f, 0.070f, 1f);      // "now": the amber-tinted panel
        // A status: its fill and its ink.
        static readonly Color StGoodBg = new Color(0.10f, 0.40f, 0.20f, 1f), StWaitBg = new Color(0.17f, 0.31f, 0.47f, 1f),
            StSoonBg = MenuKit.Accent, StBadBg = new Color(0.76f, 0.17f, 0.13f, 1f), StNoneBg = new Color(0.30f, 0.30f, 0.32f, 1f);

        RectTransform CdPanel(string name, float left, float top, float w, float h, Color? bg = null) =>
            EvRound(body, name, left, top, w, h, bg ?? CdPanelBg, 12f);

        /// <summary>A panel with a coloured edge round it (what is on now).</summary>
        RectTransform CdFrame(string name, float left, float top, float w, float h, Color edge, Color bg)
        {
            EvRound(body, name + "Edge", left, top, w, h, edge, 13f);
            return EvRound(body, name, left + 2f, top - 2f, w - 4f, h - 4f, bg, 11f);
        }

        /// <summary>A card or a button with no words of its own yet; a null <paramref name="act"/> = it cannot be pressed.</summary>
        Button CdButton(string name, float left, float top, float w, float h, Color bg, UnityEngine.Events.UnityAction act, float radius = 12f)
        {
            var b = EvButton(name, left, top, w, h, radius, bg, act);
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.gameObject.SetActive(false);
            return b;
        }

        /// <summary>An icon on a round disc.</summary>
        void CdIcon(Transform parent, string icon, float left, float top, float d, Color disc, Color ink)
        {
            var p = parent != null ? parent : body;
            EvRound(p, "CdDisc", left, top, d, d, disc, d * 0.5f);
            CdGlyph(p, icon, left + d * 0.18f, top - d * 0.18f, d * 0.64f, ink);
        }

        void CdGlyph(Transform parent, string icon, float left, float top, float d, Color ink)
        {
            var rt = PcRect(parent != null ? parent : body, "CdIcon_" + icon, left, top, d, d, ink);
            var img = rt.GetComponent<Image>();
            img.sprite = MenuIcons.Get(icon);
            img.preserveAspect = true;
        }

        static float CdPillW(string s) => Mathf.Ceil(EvTextW(s, 20, true) * EvSq) + 24f;

        /// <summary>A status pill by its RIGHT edge; returns its width.</summary>
        float CdPill(Transform parent, string s, float right, float top, Color bg, float h = 28f, float maxW = 10000f)
        {
            float w = Mathf.Min(CdPillW(s), maxW);
            var p = parent != null ? parent : body;
            EvRound(p, "CdPill", right - w, top, w, h, bg, h * 0.5f);
            // dark letters on the amber, white on everything else
            Color ink = bg.r * 0.3f + bg.g * 0.59f + bg.b * 0.11f > 0.5f ? EvInk : Color.white;
            EvLine(s, 20, right - w + 11f, top, w - 22f, h, ink, TextAnchor.MiddleCenter, true, p);
            return w;
        }

        /// <summary>The mark of a card that opens something.</summary>
        void CdChevron(Transform parent, float right, float top, float h) =>
            EvLine(">", 26, right - 20f, top, 20f, h, MenuKit.Accent, TextAnchor.MiddleRight, true, parent, 1f);

        /// <summary>
        /// One big action: a caption in large letters and what it does under it. Amber = the thing to do now,
        /// anything else as given; grey letters when it cannot be pressed.
        /// </summary>
        Button CdAction(string name, string caption, string under, float left, float top, float w, float h, Color bg,
                        UnityEngine.Events.UnityAction act, string icon = null, int size = 30)
        {
            bool can = act != null;
            var b = CdButton(name, left, top, w, h, can ? bg : new Color(0.16f, 0.16f, 0.17f, 1f), act);
            Color ink = !can ? new Color(0.66f, 0.66f, 0.68f, 1f) : bg.r * 0.3f + bg.g * 0.59f + bg.b * 0.11f > 0.45f ? EvInk : Color.white;
            bool two = !string.IsNullOrEmpty(under);
            float x = -w * 0.5f + 12f, tw = w - 24f;
            if (icon != null)
            {
                float d = Mathf.Min(h - 20f, 44f);
                CdGlyph(b.transform, icon, x, -(h - d) * 0.5f, d, ink);
                x += d + 10f; tw -= d + 10f;
            }
            float cap = size * 1.2f, sub = 24f, all = two ? cap + sub : cap;
            float cy = -(h - all) * 0.5f;
            var al = icon != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            EvLine(caption, size, x, cy, tw, cap, ink, al, true, b.transform, 0.86f);
            if (two)
                EvLine(under, 20, x, cy - cap, tw, sub, new Color(ink.r, ink.g, ink.b, 0.86f), al, true, b.transform, 0.84f);
            return b;
        }

        /// <summary>A bar with a fill, 0..1.</summary>
        void CdBar(Transform parent, float left, float top, float w, float h, float share, Color fill)
        {
            var p = parent != null ? parent : body;
            EvRound(p, "CdBarBack", left, top, w, h, new Color(0.24f, 0.24f, 0.25f, 1f), h * 0.5f);
            share = Mathf.Clamp01(share);
            if (share > 0.01f) EvRound(p, "CdBarFill", left, top, Mathf.Max(h, w * share), h, fill, h * 0.5f);
        }

        /// <summary>A page's name on its first card or line: small amber capitals.</summary>
        void CdName(string s, float left, float top, float w, Transform parent = null) =>
            EvLine(s, 20, left, top, w, 24f, MenuKit.Accent, TextAnchor.MiddleLeft, true, parent, 0.9f);

        /// <summary>A wrapped paragraph in a box: drawn, and its height returned.</summary>
        float CdPara(Transform parent, string s, float left, float top, float w, Color ink, int size = 20)
        {
            var t = MenuKit.Para(parent != null ? parent : body, s, size, new Vector2(0.5f, 1f), new Vector2(left, top), out float used,
                TextAnchor.UpperLeft, ink, w);
            var ol = t.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
            return used;
        }

        // ---------------- which car ----------------

        /// <summary>Why this car cannot leave the house now, in a word or three; null = it can.</summary>
        string CarStays(OwnedCar car, float needFuel = DriveFuelPct)
        {
            if (car == null) return "NO CAR";
            if (!CarWhere.Available(S, car)) return "AT " + CarWhere.ShopName(CarWhere.PlaceOf(S, car));
            if (car.engineBlown) return "ENGINE IS GONE";
            if (car.noWheels) return "NO WHEELS ON IT";
            if (LifeRules.DriveRefusal(S, car) != null) return "CANNOT BE DRIVEN";
            if (car.fuel <= DriveFuelPct) return "TANK IS DRY";
            if (car.fuel <= needFuel) return "LOW FUEL";
            return null;
        }

        /// <summary>A car's name for a narrow line: without its maker where the whole of it would be squeezed.</summary>
        static string CarNameFor(string name, int size, float w)
        {
            if (string.IsNullOrEmpty(name) || EvTextW(name, size, true) * 0.82f <= w) return name;
            int cut = name.IndexOf(' ');
            return cut > 0 && cut < name.Length - 4 ? name.Substring(cut + 1) : name;
        }

        /// <summary>
        /// The car to take: its paint, name, fuel and whether it will do, with &lt; and &gt; through the cars at home.
        /// Stepping takes that car (it becomes the one the player drives), as a press on a car's row always did.
        /// </summary>
        void CarPicker(string name, float left, float top, float w, float h, System.Func<OwnedCar, string> refusal, string fits)
        {
            var home = S.cars.FindAll(c => c != null && CarWhere.Available(S, c));
            var car = S.ActiveCar;
            float aw = Mathf.Min(46f, w * 0.13f);
            // (at the zone line the player sits in the car he drove out: there it only names it)
            bool can = !raceFromLine && (home.Count > 1 || (home.Count == 1 && car != null && home[0] != car));
            void Step(int d)
            {
                int i = home.IndexOf(S.ActiveCar);
                i = i < 0 ? 0 : ((i + d) % home.Count + home.Count) % home.Count;
                S.activeCar = home[i].id;
                LifeSimManager.Save();
                Rebuild();
            }
            for (int k = 0; k < 2; k++)
            {
                int d = k == 0 ? -1 : 1;
                var b = CdButton("Btn_" + name + (k == 0 ? "_prev" : "_next"), k == 0 ? left : left + w - aw, top, aw, h,
                    can ? CdPressBg : new Color(0.13f, 0.13f, 0.135f, 1f), can ? (UnityEngine.Events.UnityAction)(() => Step(d)) : null, 10f);
                EvLine(k == 0 ? "<" : ">", 30, -aw * 0.5f, 0f, aw, h, can ? MenuKit.Accent : new Color(0.4f, 0.4f, 0.42f, 1f),
                    TextAnchor.MiddleCenter, true, b.transform, 1f);
            }
            float px = left + aw + 6f, pw = w - 2f * (aw + 6f);
            CdPanel("CarPicked", px, top, pw, h);
            if (car == null)
            {
                EvLine("NO CAR", 24, px + 14f, top, pw - 28f, h, MenuKit.Bad, TextAnchor.MiddleCenter);
                return;
            }
            string no = refusal != null ? refusal(car) : CarStays(car);
            string word = no ?? fits;
            Color bg = no == null ? StGoodBg : StBadBg;
            var spec = CarCatalog.Get(car.specId);
            float sw = 36f, tx = px + 12f + sw + 10f, tw = pw - sw - 34f;
            float line = Mathf.Min(30f, h * 0.36f);
            var sr = CarSwatch(body, "CarPaint", px + 12f, top - (h - 24f) * 0.5f, sw, 24f, PaintOf(spec, car), 6f);
            sr.gameObject.name = "CarPaint";
            float block = line + 30f, cy = top - (h - block) * 0.5f;
            EvLine(car.displayName, 24, tx, cy, tw, line, Color.white);
            float pillW = CdPillW(word);
            string facts = (spec != null ? CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) + " HP  ·  " : "") + "FUEL " + Mathf.RoundToInt(car.fuel) + "%";
            float py = cy - line - 1f;
            if (pillW + 130f <= tw)
            {
                CdPill(body, word, tx + pillW, py, bg, 26f);
                EvLine(facts, 20, tx + pillW + 12f, py, tw - pillW - 12f, 26f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
            }
            else CdPill(body, word, tx + Mathf.Min(pillW, tw), py, bg, 26f, tw);
        }
    }
}

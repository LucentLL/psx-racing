using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE PARTS SHOP (owner, 2026-12-22, slides 9 to 13: "Parts &amp; Tuning tab
    /// could use overhaul", with three levels as the model). Page ids:
    ///
    ///   "tune"      the car's numbers in a strip, a tile per group of parts with
    ///               what is fitted, and two doors: ADVANCED TUNING and REPAIRS.
    ///   "enginepaths" the engine's group: its ways to more power side by side (LifeHomeScreen.EnginePaths.cs).
    ///   "partgroup" any other group with more than one part: the parts beside a picture.
    ///               A group with ONE part (brakes, tires) skips it.
    ///   "partline"  the part (LifeHomeScreen.PartPage.cs).
    ///   "repairs"   the faults known on the car, with every way to mend them.
    ///
    /// Every rule is the old page's, asked of the same functions (Upgrades.Order,
    /// OrderMod, RevertEngine, CarWhere.RefuseWork, Spares.Fit). What there is to
    /// buy, its words and its pictures: <see cref="PartShop"/>. One screen each,
    /// nothing scrolls, and only a long list of faults turns pages.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Which group and which part the two deeper pages show.</summary>
        PartShop.Group partGroup;
        string partLine = "";
        /// <summary>The stage being looked at; 0 = the next one to buy.</summary>
        int partStage;
        /// <summary>How the part will be fitted: 0 yourself, 1 the shop, 2 off the shelf; -1 = the page picks.</summary>
        int partHow = -1;
        /// <summary>BACK TO STOCK asks twice.</summary>
        bool partRevertArmed;
        /// <summary>The page the shop was opened from when that was not the car's own ("service", "inspect").</summary>
        string partsFrom = "";

        static readonly Color PsTile = MenuKit.Accent;
        static readonly Color PsInk = new Color(0.07f, 0.06f, 0.05f, 1f);
        static readonly Color PsBox = new Color(0.115f, 0.115f, 0.12f, 1f);
        /// <summary>An arrow with nothing left in its direction.</summary>
        static readonly Color PsDead = new Color(1f, 1f, 1f, 0.18f);
        /// <summary>A card that can be pressed but is not the chosen one: well above the page's own black.</summary>
        static readonly Color PsCard = new Color(0.18f, 0.18f, 0.185f, 1f);
        static readonly Color PsBoxLit = new Color(0.27f, 0.20f, 0.07f, 1f);
        static readonly Color PsSlot = new Color(0.30f, 0.30f, 0.32f, 1f);
        static readonly Color PsGrey = new Color(0.56f, 0.56f, 0.59f, 1f);
        static readonly Color PsDeep = new Color(0.045f, 0.045f, 0.05f, 1f);

        /// <summary>The condensed letters of these pages (a little wider than the event cards').</summary>
        const float PsSq = 0.86f;

        /// <summary>The lowest a page's own content may reach.</summary>
        static float PsFloor => -(BodyH - (BodyH > 500f ? 14f : 5f));

        /// <summary>BACK from the shop's pages: one step at a time.</summary>
        string PartsParentOf(string t)
        {
            if (t == "partline")
            {
                if (partGroup == PartShop.Group.Engine) return "enginepaths";
                var spec = GarageCar != null ? CarCatalog.Get(GarageCar) : null;
                return PartShop.LinesOf(spec, partGroup).Count > 1 ? "partgroup" : "tune";
            }
            if (t == "workorder" && PartsPage(workFrom) && workFrom != "workorder" && workFrom != "workcar") return workFrom;
            if (t == "workcar") return workCarFrom;
            if (t == "tune" && partsFrom != "") return partsFrom;
            if (t == "repairs" && repairsFrom != "") return repairsFrom;   // MENUS-1222: opened at a counter
            if (t == "claim") return string.IsNullOrEmpty(claimBack) ? "garage" : claimBack;
            if (t == "market" && marketFrom != "") return marketFrom;      // ... and SELL / LIST AD on a car's page
            return null;
        }

        /// <summary>The door to the parts shop from a counter or the bench: BACK returns there.</summary>
        void OpenParts(OwnedCar car, string from)
        {
            if (car != null) garageCarId = car.id;
            partsFrom = from ?? "";
            tab = "tune";
            Rebuild();
        }

        // ---------------- pieces ----------------

        /// <summary>How much of a part's picture (Resources/PartPics) is the part, at the most, across and up; the rest is black
        /// all round. LifeSimSelfTest.TestPartPictures measures every file.</summary>
        public const float PartRoom = 0.88f;

        /// <summary>A picture by its left edge and top, in its own shape inside the box; "part": a part's picture, all of the part
        /// in the box whatever the box's shape, and the black round it runs on to the box's edges.</summary>
        static RawImage PsPicture(Transform parent, string name, Texture tex, float left, float top, float w, float h, Color tint, bool part)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            PsShow(img, tex, left, top, w, h, tint, part);
            return img;
        }

        /// <summary>Put a picture in its box (again).</summary>
        static void PsShow(RawImage img, Texture tex, float left, float top, float w, float h, Color tint, bool part)
        {
            img.texture = tex;
            img.color = tex != null ? tint : Color.clear;
            var uv = new Rect(0f, 0f, 1f, 1f);
            if (tex != null && w > 1f && h > 1f)
            {
                float box = w / h, pic = tex.width / (float)Mathf.Max(1, tex.height);
                if (part)
                {
                    // (owner's coordinator, 12-30: a part must lie fully inside its frame. Past its edge a picture repeats the
                    //  edge, which is black: they are imported clamped)
                    float u = PartRoom, v = PartRoom;
                    if (pic > box) v = u * pic / box; else u = v * box / pic;
                    uv = new Rect((1f - u) * 0.5f, (1f - v) * 0.5f, u, v);
                }
                else if (pic > box) { float ph = w / pic; top -= (h - ph) * 0.5f; h = ph; }
                else { float pw = h * pic; left += (w - pw) * 0.5f; w = pw; }
            }
            img.uvRect = uv;
            img.rectTransform.anchoredPosition = new Vector2(left, top);
            img.rectTransform.sizeDelta = new Vector2(w, h);
        }

        static RawImage PsIcon(Transform parent, string key, float left, float top, float size, Color c) =>
            PsPicture(parent, "PartIcon_" + key, PartShop.Icon(key), left, top, size, size, c, false);

        /// <summary>A rounded control with a white ring while the cursor is on it.</summary>
        Button PsButton(string name, float left, float top, float w, float h, float radius, Color bg,
                        UnityEngine.Events.UnityAction act, System.Action onFocus = null)
        {
            var ring = EvRound(body, "Ring", left - 4f, top + 4f, w + 8f, h + 8f, Color.white, radius + 4f);
            ring.gameObject.SetActive(false);
            var b = EvButton("Btn_" + name, left, top, w, h, radius, bg, act);
            var cap = b.GetComponentInChildren<Text>();
            if (cap != null) cap.gameObject.SetActive(false);
            // The ring says where the cursor is; the menu's amber tint would turn an amber tile yellow.
            var cb = b.colors;
            cb.selectedColor = cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f);
            cb.disabledColor = Color.white;
            b.colors = cb;
            var f = b.gameObject.AddComponent<PartFocus>();
            f.ring = ring.gameObject;
            f.onFocus = onFocus;
            return b;
        }

        /// <summary>The page's title: the way down to here, then this page's name on an amber pill; the car at the right. Returns the y under it.</summary>
        float PsTitle(string icon, string title, string trail, OwnedCar car, bool order = false)
        {
            const float H = 40f;
            float y = -4f;
            float tw = Mathf.Min(ColW * 0.5f, Mathf.Ceil(EvTextW(title, 26, true) * PsSq) + 78f);
            float way = string.IsNullOrEmpty(trail) ? 0f : Mathf.Min(ColW * 0.25f, EvTextW(trail, 20, false) * PsSq + 8f);
            float x = ColL + way + (way > 0f ? 10f : 0f);
            if (way > 0f) EvLine(trail, 20, ColL + 2f, y, way, H, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            EvRound(body, "PartTitle", x, y, tw, H, MenuKit.Active, H * 0.5f);
            PsIcon(body, icon, x + 16f, y - 5f, 30f, PsInk);
            EvLine(title, 26, x + 54f, y, tw - 70f, H, PsInk, TextAnchor.MiddleLeft, true, null, PsSq);
            float right = ColR - x - tw - 14f;
            if (order) right -= PsOrderKey(car, y, H, right * 0.62f) + 10f;
            if (right > 90f && car != null) EvLine(car.displayName, 22, x + tw + 14f, y, right, H, Color.white, TextAnchor.MiddleRight, true, null, PsSq);
            return y - H - 6f;
        }

        /// <summary>The page of a car that is not in the catalogue: nothing can be sold for it or tuned on it. True when drawn.</summary>
        bool PsNoCatalogue(OwnedCar car, CarSpec spec, string icon, string title)
        {
            if (spec != null) return false;
            float y = PsTitle(icon, title, "", car) - 10f;
            MenuKit.Para(body, "This car is not in the parts catalog, so there is nothing to sell for it and nothing to tune on it.", 22,
                new Vector2(0.5f, 1f), new Vector2(ColL, y), out float h, TextAnchor.UpperLeft, Color.white, ColW);
            y -= h + 16f;
            PsBig("BACK TO THE CAR", "", ColL, y, Mathf.Min(420f, ColW), 58f, () => { tab = "carmenu"; Rebuild(); }, false);
            return true;
        }

        /// <summary>The one big button of a page (or a quiet one of its size).</summary>
        Button PsBig(string title, string under, float x, float top, float w, float h, UnityEngine.Events.UnityAction act, bool buy, string name = null)
        {
            bool on = act != null;
            // Dead: still a button, with an edge, so that it is seen what is missing.
            if (!on) EvRound(body, "DeadEdge", x - 2f, top + 2f, w + 4f, h + 4f, PsSlot, h * 0.5f + 2f);
            var b = PsButton(name ?? (buy ? "BUY" : title), x, top, w, h, h * 0.5f, !on ? MenuKit.BtnBgDisabled : buy ? MenuKit.Accent : EvPill, act);
            Transform p = b.transform;
            Color ink = !on ? PsGrey : buy ? PsInk : Color.white;
            bool two = !string.IsNullOrEmpty(under);
            float block = two ? 54f : h, t = -(h - block) * 0.5f;
            EvLine(title, 28, 24f - w * 0.5f, t, w - 48f, two ? 32f : h, ink, TextAnchor.MiddleCenter, true, p, 0.88f);
            if (two) EvLine(under, 20, 24f - w * 0.5f, t - 30f, w - 48f, 24f, !on ? MenuKit.Bad : ink, TextAnchor.MiddleCenter, false, p, PsSq);
            return b;
        }

        /// <summary>A quiet panel: an icon, a line, and one more under it.</summary>
        void PsPanel(float x, float y, float w, float h, string icon, Color ink, string head, string more)
        {
            EvRound(body, "PartPanel", x, y, w, h, PsBox, 12f);
            float size = Mathf.Min(64f, h * 0.5f), ty = y - (h - 62f) * 0.5f;
            PsIcon(body, icon, x + 20f, y - (h - size) * 0.5f, size, ink);
            float tx = x + 36f + size, tw = w - 52f - size;
            EvLine(head, 26, tx, ty, tw, 32f, ink, TextAnchor.MiddleLeft, true, null, PsSq);
            EvLine(more, 20, tx, ty - 34f, tw, 26f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
        }

        string PsJobLine(PendingPart p) =>
            (p.venue > CarWhere.VenueDiy ? "AT " + CarWhere.ShopNameOf(p.venue) : "GOING ON AT HOME") + "  ·  READY " +
            CarWhere.WhenLabel(S, p.readyDay, p.readySlot).ToUpperInvariant();

        // ---------------- level 1: the car, the groups, the two doors ----------------

        void BuildTune()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car);
            tuneSnap = null;
            partRevertArmed = false;
            if (PsNoCatalogue(car, spec, "parts", "PARTS + TUNING")) return;

            float y = PsCarStrip(car, spec);
            var groups = PartShop.GroupsFor(spec);
            const float Gap = 12f;
            float room = y - PsFloor;
            float doorW = Mathf.Clamp(ColW * 0.23f, 200f, 280f);
            float gridW = ColW - doorW - Gap * 1.5f;

            if (spec.IsBuiltToTune) PsBuiltCar(car, spec, groups, y, gridW, room, Gap);
            else
            {
                // Two rows of tiles; the first takes the odd one. Every group has something in it.
                int top = (groups.Count + 1) / 2;
                float th = (room - Gap) * 0.5f;
                for (int i = 0; i < groups.Count; i++)
                {
                    bool first = i < top;
                    int n = first ? top : groups.Count - top, k = first ? i : i - top;
                    float tw = (gridW - Gap * (n - 1)) / n;
                    PsGroupTile(car, spec, groups[i], ColL + k * (tw + Gap), first ? y : y - th - Gap, tw, th);
                }
            }

            // The two doors, on the right: they are not things to buy, so they are dark tiles.
            float dx = ColR - doorW, dh = (room - Gap * 2f) / 3f;
            int open = CarSetupGate.UnlockedCount(car, spec), all = CarSetupGate.AdjustableCount(car, spec);
            PsDoor("ADVANCED TUNING", "tuning", open > 0 ? open + " OF " + all + " SETTINGS OPEN" : "PARTS OPEN ITS SETTINGS",
                open > 0 ? MenuKit.Good : MenuKit.Dim, dx, y, doorW, dh, () => OpenTuning(car, spec));
            int known = KnownFaults(car);
            PsDoor("REPAIRS", "repairs", known > 0 ? known + (known == 1 ? " KNOWN FAULT" : " KNOWN FAULTS") : "NOTHING FOUND YET",
                known > 0 ? MenuKit.Bad : MenuKit.Dim, dx, y - dh - Gap, doorW, dh, () => { tab = "repairs"; Rebuild(); });
            var items = WorkOrder.Items(S, car, spec);
            bool call = partsCall != "";
            PsDoor(items.Count == 0 && call ? "BACK TO THE CALL" : "WORK ORDER", "order", items.Count == 0 ? call ? "THEY ARE ON THE LINE" : "NOTHING ON IT YET"
                    : (call ? "TELL THEM: " : "") + PsJobs(items.Count) + ", " + PsOrderPrice(car, spec, items, call),
                items.Count > 0 || call ? MenuKit.Good : MenuKit.Dim, dx, y - (dh + Gap) * 2f, doorW, dh, () => { if (items.Count == 0 && call) PartsCallBack(false); else OpenWorkOrder(); });
        }

        /// <summary>The car: its name, and what it makes as it is built, with what the parts added. Returns the y under it.</summary>
        float PsCarStrip(OwnedCar car, CarSpec spec)
        {
            const float H = 62f;
            float y = -4f;
            EvRound(body, "PartStrip", ColL, y, ColW, H, EvCardBg, 12f);
            EnginePaths.Now(car, spec, out int hp, out int nm);   // (as the engine page has it: a blower counts)
            var fac = spec.Factory;
            EnginePaths.Peak(fac, 0, false, false, out int hp0, out int nm0, out _);
            int tq = Upgrades.TorqueIn(nm), tq0 = Upgrades.TorqueIn(nm0);
            int kg = Upgrades.EffectiveKg(car, spec), kg0 = spec.kg;
            int pt = Upgrades.PowerToWeightIn(hp, kg), pt0 = Upgrades.PowerToWeightIn(hp0, kg0);
            int vm = Mathf.RoundToInt(SpeedUnits.FromKmh(Upgrades.EffectiveTopSpeedMps(car, spec) * 3.6f));
            int vm0 = Mathf.RoundToInt(SpeedUnits.FromKmh(fac.topSpeedMps * 3.6f));
            var cells = new (string label, int now, int was, bool lessIsGood)[]
            {
                ("HP", hp, hp0, false), (Upgrades.TorqueUnit.ToUpperInvariant(), tq, tq0, false), (Upgrades.WeightUnit.ToUpperInvariant(), Upgrades.WeightIn(kg), Upgrades.WeightIn(kg0), true),
                (Upgrades.PowerToWeightUnit.ToUpperInvariant(), pt, pt0, false), ("TOP " + PartShop.SpeedUnit, vm, vm0, false),
            };
            float cw = Mathf.Clamp(ColW * 0.105f, 96f, 140f);
            float nameW = ColW - cells.Length * cw - 24f, nx = ColL + 14f;
            // life152: which car this is, to see and not only to read, and the way to another one
            if (nameW > 380f)
            {
                CarPhotoBox(body, car, ColL + 6f, y - 5f, 83f, H - 10f);
                nx += 84f; nameW -= 84f;
            }
            if (S.cars.Count > 1)
            {
                bool wide = nameW > 420f;
                float bw = wide ? 158f : 98f;
                var other = PsButton("othercar", nx + nameW - bw - 8f, y - 9f, bw, H - 18f, 10f, PsCard, () => OpenWorkCar("tune"));
                EvLine(wide ? "ANOTHER CAR" : "CHANGE", 20, 6f - bw * 0.5f, 0f, bw - 12f, H - 18f, MenuKit.Accent, TextAnchor.MiddleCenter, true, other.transform, PsSq);
                nameW -= bw + 14f;
            }
            EvLine(car.displayName, 26, nx, y - 4f, nameW - 8f, 32f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            string path = spec.IsBuiltToTune ? "BUILT FOR RACING" : spec.IsTurbo ? "FACTORY TURBO" : spec.IsSupercharged ? "FACTORY BLOWER"
                        : car.turbo ? "TURBO BUILD" : car.supercharged ? "NA + BLOWER" : spec.TurboOff ? "NA, TURBO OFF" : "NA";
            // A car that is not home says where it is: that decides who can work on it.
            bool away = CarWhere.Away(S, car);
            string line = partsCall != "" ? Places.ById(partsCall)?.name : null;   // (life151: the shop waits on the line while he picks)
            EvLine(line != null ? EvFit(nameW - 8f, 20, false, "ON THE PHONE: " + line + ". PICK THE WORK", "ON THE PHONE: " + line) : away ? "AT " + CarWhere.WhereName(S, car).ToUpperInvariant() + "  ·  " + CarWhere.ReadyLabel(S, car).ToUpperInvariant()
                        : EvFit(nameW - 8f, 20, false, "AT HOME  ·  " + spec.drv + "  ·  " + path + "  ·  YOUR SKILL " + Mathf.FloorToInt(S.mechSkill),
                                "AT HOME  ·  " + spec.drv + "  ·  YOUR SKILL " + Mathf.FloorToInt(S.mechSkill), "AT HOME  ·  " + spec.drv), 20, nx, y - 33f, nameW - 8f, 24f,
                line != null ? MenuKit.Good : away ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleLeft, false, null, PsSq);
            float x = ColR - cells.Length * cw - 6f;
            foreach (var c in cells)
            {
                int d = c.now - c.was;
                PsCell(body, x, y, cw, c.now.ToString("N0"), d == 0 ? "" : (d > 0 ? "+" : "") + d, c.label,
                    d == 0 ? Color.white : (d > 0) != c.lessIsGood ? MenuKit.Good : MenuKit.Bad);
                x += cw;
            }
            return y - H - 10f;
        }

        void PsCell(Transform parent, float x, float y, float w, string value, string delta, string label, Color ink)
        {
            float vw = EvTextW(value, 28, true) * PsSq, dw = delta == "" ? 0f : EvTextW(delta, 20, true) * PsSq + 6f;
            float left = x + Mathf.Max(2f, (w - vw - dw) * 0.5f);
            EvLine(value, 28, left, y - 4f, vw + 4f, 32f, ink, TextAnchor.MiddleLeft, true, parent, PsSq);
            if (delta != "") EvLine(delta, 20, left + vw + 6f, y - 6f, dw, 30f, ink, TextAnchor.MiddleLeft, true, parent, PsSq);
            EvLine(label, 20, x + 2f, y - 33f, w - 4f, 24f, MenuKit.Dim, TextAnchor.MiddleCenter, false, parent, PsSq);
        }

        void PsDoor(string title, string icon, string note, Color ink, float left, float top, float w, float h, UnityEngine.Events.UnityAction act)
        {
            var b = PsButton(title, left, top, w, h, 14f, EvCardBg, act);
            Transform p = b.transform;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            float size = Mathf.Min(h - 78f, w * 0.5f);
            PsIcon(p, icon, X((w - size) * 0.5f), -10f, size, MenuKit.Accent);
            EvLine(title, 24, X(10f), -(h - 62f), w - 20f, 28f, Color.white, TextAnchor.MiddleCenter, true, p, PsSq);
            EvLine(note, 20, X(10f), -(h - 34f), w - 20f, 24f, ink, TextAnchor.MiddleCenter, true, p, PsSq);
        }

        /// <summary>A group: icon, name, what is fitted in words and as a bar of its stages and parts.</summary>
        void PsGroupTile(OwnedCar car, CarSpec spec, PartShop.Group g, float left, float top, float w, float h)
        {
            var lines = PartShop.LinesOf(spec, g);
            string name = PartShop.GroupName(spec, g);
            var b = PsButton(name, left, top, w, h, 14f, PsTile, () => OpenPartGroup(spec, g));
            Transform p = b.transform;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            float size = Mathf.Min(h - 90f, w * 0.62f);
            // The drawings have a margin of a tenth all round: grown by that much, they fill the room the tile gives.
            var big = PartShop.TileIcon(PartShop.GroupIcon(g));
            if (big != null)
            {
                float full = size * 1.22f;
                PsPicture(p, "PartTile_" + PartShop.GroupIcon(g), big, X((w - full) * 0.5f), -8f + (full - size) * 0.5f, full, full, PsInk, false);
            }
            else PsIcon(p, PartShop.GroupIcon(g), X((w - size) * 0.5f), -8f, size, PsInk);
            EvLine(name, 24, X(8f), -(h - 80f), w - 16f, 28f, PsInk, TextAnchor.MiddleCenter, true, p, PsSq);

            // The dark foot: the words, then the bar.
            EvRound(p, "PartFoot", X(8f), -(h - 51f), w - 16f, 44f, PsInk, 9f);
            string words = PsFitted(car, spec, g, lines, out Color ink, out var pips);
            EvLine(words, 20, X(14f), -(h - 50f), w - 28f, 24f, ink, TextAnchor.MiddleCenter, true, p, 0.84f);
            PsPips(p, pips, X(18f), -(h - 26f), w - 36f, 11f);
        }

        /// <summary>1 = fitted, 2 = on its way, 3 = on the work order, 0 = empty; -1 is the gap between a ladder and the one-off parts.</summary>
        void PsPips(Transform parent, List<int> pips, float left, float top, float w, float h)
        {
            float units = 0f;
            foreach (int v in pips) units += v < 0 ? 0.35f : 1f;
            const float Gap = 4f;
            float u = (w - Gap * (pips.Count - 1)) / Mathf.Max(1f, units), x = left;
            foreach (int v in pips)
            {
                float cw = v < 0 ? u * 0.35f : u;
                if (v >= 0) EvRound(parent, "Pip", x, top, cw, h, v == 1 ? MenuKit.Accent : v == 2 ? MenuKit.Good : v == 3 ? Color.white : PsSlot, h * 0.45f);
                x += cw + Gap;
            }
        }

        string PsFitted(OwnedCar car, CarSpec spec, PartShop.Group g, List<PartShop.Line> lines, out Color ink, out List<int> pips)
        {
            if (g == PartShop.Group.Engine) return PsEngineFitted(car, spec, out ink, out pips);
            pips = new List<int>();
            ink = PsGrey;
            string words = null;
            int fitted = 0, ordered = 0;
            bool ladder = false, extra = false;
            PendingPart job = null;
            foreach (var l in lines)
            {
                int st = PartShop.StageOf(car, spec, l);
                var pend = PartShop.PendingOf(S, car, spec, l);
                if (pend != null) job = pend;
                int pick = WorkOrder.Picked(car, l), have = pend != null && !l.choice ? Mathf.Max(st, l.IsLadder ? pend.upgradeStage : 1) : st;
                if (l.choice ? pick > 0 && pick != st && pend == null : pick > have) ordered++;
                if (st > 0) { fitted++; words = words ?? (l.IsLadder ? PartShop.StageName(spec, l, st) : l.name); }
                if (l.IsLadder)
                {
                    ladder = true;
                    for (int i = 1; i <= Upgrades.MaxStage; i++)
                        pips.Add(l.choice ? i == st ? 1 : pend != null && i == pend.upgradeStage ? 2 : pend == null && i == pick ? 3 : 0
                                          : i <= st ? 1 : i <= have ? 2 : i <= pick ? 3 : 0);
                }
                else
                {
                    if (ladder && !extra) pips.Add(-1);
                    extra = true;
                    pips.Add(st > 0 ? 1 : pend != null ? 2 : pick > 0 ? 3 : 0);
                }
            }
            if (job != null) { ink = MenuKit.Good; return "READY " + CarWhere.WhenLabel(S, job.readyDay, job.readySlot).ToUpperInvariant(); }
            if (ordered > 0) { ink = Color.white; return "ON THE ORDER"; }
            if (fitted > 0) { ink = MenuKit.Accent; return fitted == 1 ? words : g == PartShop.Group.Weight ? fitted + " OF 4 JOBS DONE" : fitted + " PARTS INSTALLED"; }
            return g == PartShop.Group.Drivetrain && Upgrades.FactoryFitted(car, Upgrades.Mod.LimitedSlip) ? "FACTORY LSD" : "STOCK";
        }

        /// <summary>The engine's tile: the way it is on and how far, four stages and the blower's place where it takes one; a stock one says how many ways are open.</summary>
        string PsEngineFitted(OwnedCar car, CarSpec spec, out Color ink, out List<int> pips)
        {
            pips = new List<int>();
            int st = Upgrades.GetStage(car, Upgrades.Kind.Power);
            var job = Upgrades.PendingFor(S, car, Upgrades.Kind.Power);
            int pick = 0;
            foreach (var l in PartShop.LinesOf(spec, PartShop.Group.Engine)) if (l.IsLadder && !PartShop.OtherPath(car, spec, l)) pick = Mathf.Max(pick, WorkOrder.Picked(car, l));
            bool pickFan = WorkOrder.Picked(car, PartShop.Find("supercharger")) > 0;
            for (int i = 1; i <= Upgrades.MaxStage; i++) pips.Add(i <= st ? 1 : job != null && i <= job.upgradeStage ? 2 : i <= pick ? 3 : 0);
            var fan = Upgrades.ModJob(S, car, Upgrades.Mod.Supercharger);
            if (spec.Ways > 2 && !car.turbo) { pips.Add(-1); pips.Add(car.supercharged ? 1 : fan != null ? 2 : pickFan ? 3 : 0); }
            job = job ?? fan;
            if (job != null) { ink = MenuKit.Good; return "READY " + CarWhere.WhenLabel(S, job.readyDay, job.readySlot).ToUpperInvariant(); }
            if (pick > st || pickFan) { ink = Color.white; return "ON THE ORDER"; }
            ink = MenuKit.Accent;
            if (car.supercharged) return st > 0 ? "BLOWER + STAGE " + st : "ROOTS BLOWER";
            if (st > 0) return Upgrades.PowerStageName(spec, car.turbo, st);
            ink = PsGrey;
            return spec.IsTurbo ? spec.ThreeWays ? "TURBO: " + spec.Ways + " WAYS OPEN" : "STOCK TURBO" : spec.IsSupercharged ? "STOCK BLOWER" : car.turbo ? "ON THE TURBO WAY" : "STOCK: 3 WAYS OPEN";
        }

        /// <summary>A car built to race takes no parts: one tile (the pizza's seat), and why there are no others.</summary>
        void PsBuiltCar(OwnedCar car, CarSpec spec, List<PartShop.Group> groups, float y, float gridW, float room, float gap)
        {
            float tw = Mathf.Min(gridW * 0.36f, 300f);
            float th = (room - gap * (groups.Count - 1)) / Mathf.Max(1, groups.Count);
            for (int i = 0; i < groups.Count; i++) PsGroupTile(car, spec, groups[i], ColL, y - i * (th + gap), tw, th);
            float x = ColL + tw + gap, w = gridW - tw - gap;
            EvRound(body, "PartBuilt", x, y, w, room, EvCardBg, 14f);
            float size = Mathf.Min(110f, room * 0.3f);
            PsIcon(body, "check", x + (w - size) * 0.5f, y - 20f, size, MenuKit.Good);
            EvLine(Upgrades.AlreadyBuilt(spec), 26, x + 16f, y - 30f - size, w - 32f, 34f, MenuKit.Good, TextAnchor.MiddleCenter, true, null, PsSq);
            MenuKit.Para(body, "It runs the hardware on its own spec sheet, and every setting on the tuning page is open. There is nothing to buy for it but a seat for the pizza.",
                22, new Vector2(0.5f, 1f), new Vector2(x + 24f, y - 76f - size), out _, TextAnchor.UpperLeft, Color.white, w - 48f);
        }

        void OpenPartGroup(CarSpec spec, PartShop.Group g)
        {
            if (g == PartShop.Group.Engine)
            {
                partGroup = g;
                var on = EnginePaths.On(GarageCar, spec);   // the cursor starts on the way the engine is on
                focusAfterRebuild = EpKey(on ?? EnginePaths.Path.Natural);
                tab = "enginepaths";
                Rebuild();
                return;
            }
            var lines = PartShop.LinesOf(spec, g);
            if (lines.Count == 1) { OpenPartLine(lines[0]); return; }
            partGroup = g;
            tab = "partgroup";
            Rebuild();
        }

        void OpenPartLine(PartShop.Line l, int stage = 0)
        {
            partGroup = l.group;
            partLine = l.key;
            partStage = stage;
            partHow = -1;
            partRevertArmed = false;
            // The cursor starts on the stage shown, not on the button that spends the money.
            var car = GarageCar;
            if (l.IsLadder && car != null)
            {
                int have = WorkOrder.Have(S, car, CarCatalog.Get(car), l), picked = WorkOrder.Picked(car, l);
                if (l.choice) focusAfterRebuild = "stage" + (stage > 0 ? stage : PsChoice(l, have, picked, PartShop.PendingOf(S, car, CarCatalog.Get(car), l)));
                else focusAfterRebuild = "stage" + (stage > 0 ? stage : Mathf.Min(picked > have ? picked : have + 1, PartShop.MaxStage(l)));
            }
            else if (l.mod == Upgrades.Mod.Supercharger) focusAfterRebuild = "stage0";
            else if (l.mod == Upgrades.Mod.LowPistons) focusAfterRebuild = "stage5";
            tab = "partline";
            Rebuild();
        }

        // ---------------- level 2: the parts of a group ----------------

        void BuildPartGroup()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car);
            var lines = PartShop.LinesOf(spec, partGroup);
            if (spec == null || lines.Count == 0) { tab = "tune"; Rebuild(); return; }
            if (partGroup == PartShop.Group.Engine) { tab = "enginepaths"; Rebuild(); return; }

            string icon = PartShop.GroupIcon(partGroup);
            float y = PsTitle(icon, PartShop.GroupName(spec, partGroup), "PARTS  >", car, true);
            float room = y - PsFloor;
            float picW = Mathf.Min(ColW * 0.52f, room * 1.6f);
            EvRound(body, "PartPicBack", ColL, y, picW, room, PsDeep, 14f);
            var pic = PsPicture(body, "PartPic", null, ColL + 6f, y - 6f, picW - 12f, room - 12f, Color.white, true);
            var fallback = PsIcon(body, icon, ColL + picW * 0.3f, y - (room - picW * 0.4f) * 0.5f, picW * 0.4f, PsSlot);

            void Show(PartShop.Line l)
            {
                if (pic == null) return;
                var t = PartShop.Pic(l, Mathf.Clamp(PartShop.StageOf(car, spec, l) + 1, 1, PartShop.MaxStage(l)));
                PsShow(pic, t, ColL + 6f, y - 6f, picW - 12f, room - 12f, Color.white, true);
                fallback.gameObject.SetActive(t == null);
            }

            const float Gap = 10f;
            float x = ColL + picW + 14f, w = ColR - x;
            float h = Mathf.Min(104f, (room - Gap * (lines.Count - 1)) / lines.Count);
            float ly = y - (room - (h * lines.Count + Gap * (lines.Count - 1))) * 0.5f;
            foreach (var l in lines)
            {
                var line = l;
                var b = PsButton("part_" + l.key, x, ly, w, h, 12f, PsCard, () => OpenPartLine(line), () => Show(line));
                Transform p = b.transform;
                float X(float fromLeft) => fromLeft - w * 0.5f;
                PsLineState(car, spec, l, out string state, out Color ink, out string chip, out Color chipBg);
                float cw = EvChipW(chip);
                EvLine(l.name, 26, X(18f), -(h * 0.5f - 34f), w - 46f - cw, 32f, Color.white, TextAnchor.MiddleLeft, true, p, PsSq);
                EvChip(p, chip, X(w - cw - 14f), -(h * 0.5f - 32f), chipBg, chipBg == PsSlot ? Color.white : PsInk, 28f);
                EvLine(state, 20, X(18f), -(h * 0.5f + 3f), w - 36f, 26f, ink, TextAnchor.MiddleLeft, false, p, PsSq);
                ly -= h + Gap;
            }
            Show(lines[0]);
        }

        /// <summary>One line of a group in a sentence and a chip: fitted, on its way, its price, or why not.</summary>
        void PsLineState(OwnedCar car, CarSpec spec, PartShop.Line l, out string state, out Color ink, out string chip, out Color chipBg)
        {
            chipBg = PsSlot; ink = MenuKit.Dim;
            int st = PartShop.StageOf(car, spec, l);
            var pend = PartShop.PendingOf(S, car, spec, l);
            if (pend != null) { state = PsJobLine(pend); ink = MenuKit.Good; chip = "ON ITS WAY"; chipBg = MenuKit.Good; return; }
            int picked = WorkOrder.Picked(car, l);
            if (picked > st) { state = "ON THE WORK ORDER" + (l.IsLadder ? ": TO STAGE " + picked : ""); ink = MenuKit.Accent; chip = "ON THE ORDER"; chipBg = Color.white; return; }
            if (l.IsLadder)
            {
                string no = PartShop.PathRefusal(S, car, spec, l);
                if (no != null) { state = no; chip = "CLOSED"; return; }
                chip = "STAGE " + st + " / " + Upgrades.MaxStage;
                if (st > 0) chipBg = MenuKit.Accent;
                if (st >= Upgrades.MaxStage) { state = "FULLY BUILT  ·  " + PartShop.StageName(spec, l, st); ink = MenuKit.Good; return; }
                string next = PartShop.StageName(spec, l, st + 1);
                state = (next == l.name ? "" : (st > 0 ? "NEXT: " : "FIRST: ") + next + "  ·  ") + "FROM " +
                        MenuKit.Money(PartShop.PlanTo(S, car, spec, l, st + 1).diyPrice);
                return;
            }
            var o = Upgrades.OfferFor(S, car, spec, l.mod.Value);
            state = o.effect.ToUpperInvariant();
            if (o.owned) { ink = MenuKit.Good; chip = "INSTALLED"; chipBg = MenuKit.Accent; return; }
            if (!o.available) { state = o.blockedReason; chip = "CLOSED"; return; }
            chip = PsMoney(o.price);
        }

        // ---------------- repairs ----------------

        /// <summary>
        /// What is known to be wrong with the car, and every way to mend it: the bench, the
        /// mechanic, the dealer, a spare. The same rows the car's own page lists under its notes
        /// (DrawFaultRow), on a page a player looks for: PARTS + TUNING, REPAIRS.
        /// </summary>
        void BuildRepairs()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            float y = PsTitle("repairs", "REPAIRS", "PARTS  >", car);
            FrameEndsAt(y + 2f);
            y -= 4f;
            bool away = CarWhere.Away(S, car);
            if (away)
            {
                EvLine("THE CAR IS AT " + CarWhere.WhereName(S, car).ToUpperInvariant() + "  ·  " + CarWhere.ReadyLabel(S, car).ToUpperInvariant(), 22,
                    ColL, y, ColW, 28f, MenuKit.Bad, TextAnchor.MiddleLeft, true, null, PsSq);
                y -= 34f;
            }
            if (KnownFaults(car) > 0)
            {
                if (HomeMenu.On && CarWhere.HerePlace(S) == null)
                {
                    MenuKit.Para(body, "A shop's repair is ordered at its counter with the car there: MECH is " + CarWhere.MechanicName +
                        (FaultView.KnownList(car).Exists(x => BodyShop.Sends(x.id)) ? ", BODY is " + CarWhere.PaintName : "") + ", DLR is " + CarWhere.DealerName + ".", 20, new Vector2(0.5f, 1f), new Vector2(ColL, y),
                        out float h, TextAnchor.UpperLeft, MenuKit.Accent, ColW);
                    y -= h + 14f;
                }
                y -= 6f;
                foreach (var f in FaultView.KnownList(car))
                {
                    // A card a fault: its name, the three ways, and the spare on the shelf that mends it.
                    int under = body.childCount;
                    float top = y;
                    DrawFaultRow(car, f, ref y);
                    EvRound(body, "FaultCard", ColL - 10f, top + 8f, ColW + 20f, top - y + 8f, EvCardBg, 10f).transform.SetSiblingIndex(under);
                    y -= 10f;
                }
                return;
            }
            const float Bh = 64f;
            float ph = Mathf.Min(y - PsFloor - Bh - 14f, 200f);
            // (the page's own wrench in silver: a green tick here read as a pass, also after CALL IT DONE)
            PsPanel(ColL, y, ColW, ph, "repairs", EvSilver, "NOTHING FOUND", "That is not the same as nothing wrong: only an inspection says more.");
            bool openToday = Inspection.OpenToday(S, car);
            PsBig(away ? "THE CAR IS NOT HERE" : openToday ? "CONTINUE THE INSPECTION" : "INSPECT THE CAR", away || openToday ? "" : "It takes one block of the day",
                ColL, y - ph - 14f, ColW, Bh, away ? (UnityEngine.Events.UnityAction)null : TimedInspect(car, () =>
                {
                    bool wasOpen = Inspection.OpenToday(S, car);
                    Inspection.Enter(S, car);
                    inspectComp = Inspection.Comp.Engine;
                    inspectLine = null;
                    inspectCarId = car.id;
                    InspectReturnScene = -1;
                    tab = "inspect";
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(wasOpen ? "back under " + Clip(car.displayName, 30) : "inspecting " + Clip(car.displayName, 30));
                }), true, "INSPECT");
        }
    }
}

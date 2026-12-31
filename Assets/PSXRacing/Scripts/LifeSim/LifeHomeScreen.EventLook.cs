using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE EVENTS BOARD AND AN EVENT'S PAGE, AS GRAPHIC CARDS (owner,
    /// 2026-12-13, on the table the pages were: "Signing up for events looks
    /// like a spreadsheet. I'd like it to be more like the GT2 references I
    /// shared").
    ///
    /// The STRUCTURE of his references, drawn from this game's own shapes and
    /// its own amber-on-black palette and font: the board is a grid of cards -
    /// a round badge, the name in large condensed letters, a dark rounded bar
    /// with the entry's chips at the left and one mark per race at the right;
    /// an event's page is a wide amber banner with the badge and the name,
    /// one big round SIGN UP, then a block per race - the day on a chip, the
    /// road on a dark pill, the field's rough power, six numbered prize
    /// tiles - and a status bar at the foot (back, the date, the money, the
    /// car). No rows and columns, no column heads.
    ///
    /// Nothing an event IS changes here: every word and number is read from
    /// <see cref="Events"/>, and SIGN UP / WITHDRAW are the events' own calls
    /// (EventSignUp, Events.Withdraw). The old table pages are gone (no LAB
    /// row: the owner turned that look down, and it would be a second copy).
    /// </summary>
    public partial class LifeHomeScreen
    {
        static readonly Color EvPage = new Color(0.078f, 0.078f, 0.078f, 1f);
        static readonly Color EvCardBg = new Color(0.135f, 0.135f, 0.14f, 1f);
        static readonly Color EvPill = new Color(0.235f, 0.235f, 0.245f, 1f);
        static readonly Color EvInk = new Color(0.07f, 0.07f, 0.07f, 1f);
        static readonly Color EvSilver = new Color(0.72f, 0.72f, 0.74f, 1f);
        /// <summary>The condensed look: the game's own font, drawn narrower.</summary>
        const float EvSq = 0.80f;

        // ---------------- shapes ----------------

        static Sprite evRound;

        /// <summary>A white disc, sliced: every pill, rounded bar and circle is
        /// this one sprite (drawn here, no art file).</summary>
        static Sprite EvRoundSprite()
        {
            if (evRound != null) return evRound;
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[N * N];
            float c = (N - 1) * 0.5f, r = N * 0.5f - 1f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            evRound = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(31, 31, 31, 31));
            evRound.hideFlags = HideFlags.HideAndDontSave;
            return evRound;
        }

        static void EvRounded(Image img, float radius)
        {
            img.sprite = EvRoundSprite();
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 31f / Mathf.Max(1f, radius);
        }

        /// <summary>A rounded rect (a circle when the radius is half its side), by its left edge and top.</summary>
        static RectTransform EvRound(Transform parent, string name, float left, float top, float w, float h, Color c, float radius)
        {
            var rt = PcRect(parent, name, left, top, w, h, c);
            EvRounded(rt.GetComponent<Image>(), radius);
            return rt;
        }

        /// <summary>The thin light line round every patch of a car's color: a black car's could not be told from its dark row.</summary>
        internal static readonly Color SwatchRim = new Color(0.62f, 0.62f, 0.65f, 1f);

        /// <summary>A car's color: a rounded patch with the light line round it.</summary>
        static RectTransform CarSwatch(Transform parent, string name, float left, float top, float w, float h, Color c, float radius)
        {
            const float Rim = 1.5f;
            EvRound(parent, name + "Rim", left - Rim, top + Rim, w + Rim * 2f, h + Rim * 2f, SwatchRim, radius + Rim);
            return EvRound(parent, name, left, top, w, h, c, radius);
        }

        /// <summary>The same for the square patches of the older rows (left middle to left middle).</summary>
        static RectTransform CarSwatchSquare(Transform parent, string name, Vector2 pos, Vector2 size, Color c)
        {
            var at = new Vector2(0f, 0.5f);
            MenuKit.Rect(parent, name + "Rim", at, at, pos - new Vector2(1.5f, 0f), size + new Vector2(3f, 3f), SwatchRim).GetComponent<Image>().raycastTarget = false;
            var rt = MenuKit.Rect(parent, name, at, at, pos, size, c);
            rt.GetComponent<Image>().raycastTarget = false;
            return rt;
        }

        static TextGenerator evGen;

        /// <summary>How wide a line will be drawn, before it is made (so chips can be laid out).</summary>
        /// <summary>A line of facts with dots between them, wider than its place: turned at a dot, which goes. (Left to
        /// the wrap, "· RHD" stood on a line of its own and "cond" at the end of one with its number on the next.)</summary>
        internal static string BreakAtDots(string text, int size, float w)
        {
            const string Dot = "  ·  ";
            if (string.IsNullOrEmpty(text) || text.IndexOf(Dot, System.StringComparison.Ordinal) < 0) return text;
            var outLines = new System.Collections.Generic.List<string>();
            foreach (string line in text.Split('\n'))
            {
                if (EvTextW(line, size, false) <= w) { outLines.Add(line); continue; }
                string now = "";
                foreach (string part in line.Split(new[] { Dot }, System.StringSplitOptions.None))
                {
                    string longer = now.Length > 0 ? now + Dot + part : part;
                    if (now.Length > 0 && EvTextW(longer, size, false) > w) { outLines.Add(now); now = part; }
                    else now = longer;
                }
                outLines.Add(now);
            }
            return string.Join("\n", outLines);
        }

        static readonly Dictionary<(string, int, bool), float> evWide = new Dictionary<(string, int, bool), float>();

        static float EvTextW(string s, int size, bool bold)
        {
            // (a page asks for the same words' width many times, and again every time it is drawn)
            var key = (s ?? "", Mathf.Max(size, MenuKit.MinLabelSize), bold);
            if (evWide.TryGetValue(key, out float known)) return known;
            if (evWide.Count > 6000) evWide.Clear();
            using var _ = KitMeasure.Auto();
            return evWide[key] = EvTextMeasured(s, size, bold);
        }

        /// <summary>How many lines a wrapped paragraph of this size takes in a width, word by word as the text box breaks it.</summary>
        static int EvLines(string s, int size, float w)
        {
            int lines = 0;
            foreach (var part in (s ?? "").Split('\n'))
            {
                string now = "";
                lines++;
                foreach (var word in part.Split(' '))
                {
                    string longer = now.Length > 0 ? now + " " + word : word;
                    if (now.Length > 0 && EvTextW(longer, size, false) > w - 1f) { lines++; now = word; } else now = longer;
                }
            }
            return lines;
        }

        static readonly Unity.Profiling.ProfilerMarker KitMeasure = new Unity.Profiling.ProfilerMarker("Kit.Measure");

        static float EvTextMeasured(string s, int size, bool bold)
        {
            if (evGen == null) evGen = new TextGenerator();
            var st = new TextGenerationSettings
            {
                font = MenuKit.Font, fontSize = Mathf.Max(size, MenuKit.MinLabelSize), fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                scaleFactor = 1f, color = Color.white, richText = false, lineSpacing = 1f, textAnchor = TextAnchor.UpperLeft,
                horizontalOverflow = HorizontalWrapMode.Overflow, verticalOverflow = VerticalWrapMode.Overflow,
                generationExtents = new Vector2(8000f, 200f), pivot = Vector2.zero, generateOutOfBounds = true,
            };
            return evGen.GetPreferredWidth(Glyphs.Safe(s ?? ""), st);
        }

        /// <summary>
        /// One line of type, drawn narrow (<paramref name="squeeze"/>) and made to
        /// FIT its width: the size comes down to the floor first, then the
        /// letters are drawn narrower still. Never cut, never an ellipsis.
        /// </summary>
        Text EvLine(string s, int size, float left, float top, float w, float h, Color ink, TextAnchor align = TextAnchor.MiddleLeft,
                    bool bold = true, Transform parent = null, float squeeze = EvSq, int minSize = MenuKit.MinLabelSize)
        {
            int fs = Mathf.Max(size, MenuKit.MinLabelSize);
            float need = EvTextW(s, fs, bold);
            while (fs > minSize && need * squeeze > w) { fs -= 2; need = EvTextW(s, fs, bold); }
            // A LINE OF FACTS LOSES ITS LAST FACT before it is pressed under six tenths of its width: at half it was past reading, and
            // what was still too long ran over its neighbor (a 4:3 screen, 2026-12-25).
            while (need * 0.60f > w)
            {
                int cut = s.LastIndexOf("  ·  ", System.StringComparison.Ordinal);
                if (cut <= 0 && s.IndexOf('(') < 0) cut = s.LastIndexOf(", ", System.StringComparison.Ordinal);
                if (cut <= 0) break;
                s = s.Substring(0, cut); need = EvTextW(s, fs, bold);
            }
            float k = need * squeeze > w ? Mathf.Max(0.5f, w / Mathf.Max(1f, need) * 0.98f) : squeeze;
            var t = PcText(s, fs, left, top, w, h, ink, align, bold, parent);
            t.rectTransform.sizeDelta = new Vector2(w / k, h);
            t.rectTransform.localScale = new Vector3(k, 1f, 1f);
            return t;
        }

        /// <summary>The first of these wordings that goes into a width without being squeezed past reading (EvLine draws nothing
        /// narrower than half); the last one if none does. The fullest first.</summary>
        static string EvFit(float w, int size, bool bold, params string[] words)
        {
            foreach (string s in words) if (EvTextW(s, Mathf.Min(size, 20), bold) * 0.72f <= w) return s;
            return words[words.Length - 1];
        }

        /// <summary>A chip's width for its letters.</summary>
        static float EvChipW(string text) => Mathf.Ceil(EvTextW(text, 20, true) * EvSq) + 18f;

        /// <summary>A chip: a few letters on a small rounded tile.</summary>
        void EvChip(Transform parent, string text, float left, float top, Color bg, Color ink, float h = 26f)
        {
            float w = EvChipW(text);
            EvRound(parent, "EvChip", left, top, w, h, bg, 6f);
            EvLine(text, 20, left + 9f, top, w - 16f, h, ink, TextAnchor.MiddleLeft, true, parent);
        }

        struct EvChipDef
        {
            public string text;
            public Color bg, ink;
            public EvChipDef(string t, Color b, Color i) { text = t; bg = b; ink = i; }
        }

        static readonly Color ChipDrive = new Color(0.16f, 0.38f, 0.86f, 1f), ChipPower = new Color(0.80f, 0.17f, 0.13f, 1f),
            ChipEra = new Color(0.56f, 0.38f, 0.14f, 1f), ChipNew = new Color(0.08f, 0.50f, 0.54f, 1f),
            ChipOrigin = new Color(0.93f, 0.93f, 0.90f, 1f), ChipOpen = new Color(0.14f, 0.55f, 0.26f, 1f),
            ChipClub = new Color(0.48f, 0.26f, 0.66f, 1f), ChipRep = new Color(0.32f, 0.32f, 0.36f, 1f);

        /// <summary>The entry as chips, one per kind of restriction the events
        /// have: the fee, a drivetrain, a power cap, an era, where it was built,
        /// a club's own night, open to all, and the rep it needs.</summary>
        List<EvChipDef> EvEntryChips(EventDef ev, bool feeWord)
        {
            int fee = Events.FeeFor(S, ev, out int home);
            var c = new List<EvChipDef> { new EvChipDef((feeWord ? "ENTRY " : "") + (fee == 0 && home > 0 ? "FREE" : MenuKit.Money(fee)), MenuKit.Accent, EvInk) };
            if (home > 0) c.Add(new EvChipDef(home == ev.races.Length ? "YOUR CLUB'S ROAD" : home + " OF " + ev.races.Length + " ON YOUR CLUB'S ROADS", ChipClub, Color.white));
            int rules = 0;
            if (!string.IsNullOrEmpty(ev.drv)) { c.Add(new EvChipDef(ev.drv, ChipDrive, Color.white)); rules++; }
            if (ev.maxHp > 0) { c.Add(new EvChipDef("MAX " + ev.maxHp + " HP", ChipPower, Color.white)); rules++; }
            if (ev.maxYear > 0) { c.Add(new EvChipDef(ev.maxYear + " OR OLDER", ChipEra, Color.white)); rules++; }
            if (ev.minYear > 0) { c.Add(new EvChipDef(ev.minYear + " OR NEWER", ChipNew, Color.white)); rules++; }
            if (!string.IsNullOrEmpty(ev.origin)) { c.Add(new EvChipDef(Events.OriginWord(ev.origin), ChipOrigin, EvInk)); rules++; }
            if (rules == 0) c.Add(new EvChipDef("OPEN TO ALL", ChipOpen, Color.white));
            var club = !string.IsNullOrEmpty(ev.club) ? Clubs.ById(ev.club) : null;
            if (club != null) c.Add(new EvChipDef(club.shortName + " CLUB", ChipClub, Color.white));
            if (ev.repNeed > 0) c.Add(new EvChipDef((ev.street ? "STREET" : "RACING") + " REP " + ev.repNeed, ChipRep, Color.white));
            return c;
        }

        /// <summary>Lay chips out left to right, onto a new row when one will not
        /// fit. Returns the rows it took; draws when <paramref name="parent"/> is given.</summary>
        int EvChipFlow(Transform parent, List<EvChipDef> chips, float left, float top, float width, float firstRowWidth)
        {
            const float RowH = 30f, Gap = 6f;
            int row = 0;
            float x = 0f;
            foreach (var chip in chips)
            {
                float w = EvChipW(chip.text);
                float room = row == 0 ? firstRowWidth : width;
                if (x > 0f && x + w > room) { row++; x = 0f; }
                if (parent != null) EvChip(parent, chip.text, left + x, top - row * RowH, chip.bg, chip.ink);
                x += w + Gap;
            }
            return row + 1;
        }

        /// <summary>The main restriction in two to four letters, for the foot of the badge.</summary>
        static string EvBadgeTag(EventDef ev) =>
            !string.IsNullOrEmpty(ev.drv) ? ev.drv
            : ev.maxHp > 0 ? ev.maxHp.ToString()
            : ev.maxYear > 0 ? "-" + (ev.maxYear % 100).ToString("00")
            : ev.minYear > 0 ? (ev.minYear % 100).ToString("00") + "+"
            : !string.IsNullOrEmpty(ev.origin) ? (ev.origin == "euro" ? "EUR" : ev.origin.ToUpperInvariant())
            : "ALL";

        /// <summary>The round badge: a white ring, the event's colour, its
        /// letters, and its main restriction on a dark tab at the foot.</summary>
        void EvBadge(Transform parent, EventDef ev, float left, float top, float d, bool tag = true)
        {
            EvRound(parent, "EvBadgeRing", left, top, d, d, new Color(0.95f, 0.95f, 0.95f, 1f), d * 0.5f);
            EvRound(parent, "EvBadgeDisc", left + 4f, top - 4f, d - 8f, d - 8f, EvInk, (d - 8f) * 0.5f);
            EvRound(parent, "EvBadgeFill", left + 7f, top - 7f, d - 14f, d - 14f, ev.color, (d - 14f) * 0.5f);
            if (!tag)   // a small badge: its letters only, the restriction is a chip beside it
            {
                EvLine(ev.mono ?? "", 22, left + 8f, top, d - 16f, d, Color.white, TextAnchor.MiddleCenter, true, parent, 0.9f);
                return;
            }
            EvLine(ev.mono ?? "", Mathf.RoundToInt(d * 0.36f), left + 10f, top - d * 0.14f, d - 20f, d * 0.44f, Color.white,
                TextAnchor.MiddleCenter, true, parent, 0.9f);
            float tw = d * 0.62f, th = Mathf.Max(22f, d * 0.26f);
            EvRound(parent, "EvBadgeTab", left + (d - tw) * 0.5f, top - d + th + 5f, tw, th, EvInk, 6f);
            EvLine(EvBadgeTag(ev), 20, left + (d - tw) * 0.5f + 3f, top - d + th + 5f, tw - 6f, th, Color.white,
                TextAnchor.MiddleCenter, true, parent, 0.85f);
        }

        /// <summary>The player's best finish in race r of this event, any
        /// running: 1..8, 0 = never run, -1 = entered and not finished.</summary>
        int EvBestPlace(EventDef ev, int r)
        {
            int best = 0;
            if (S.evEntries == null) return 0;
            foreach (var e in S.evEntries)
            {
                if (e == null || e.id != ev.id) continue;
                int p = Events.PlaceOf(e, r);
                if (p >= 1) best = best >= 1 ? Mathf.Min(best, p) : p;
                else if (p != Events.Pending && p != Events.Withdrawn && best == 0) best = -1;
            }
            return best;
        }

        /// <summary>One mark for a race: dark = not run, silver with the place =
        /// run, amber with a 1 = won.</summary>
        void EvMark(Transform parent, EventDef ev, int r, float left, float top, float d)
        {
            int p = EvBestPlace(ev, r);
            EvRound(parent, "EvMarkRing", left, top, d, d, p == 1 ? new Color(1f, 0.92f, 0.55f, 1f) : new Color(0.42f, 0.42f, 0.45f, 1f), d * 0.5f);
            EvRound(parent, "EvMark_" + (p == 1 ? "won" : p != 0 ? "run" : "not"), left + 2f, top - 2f, d - 4f, d - 4f,
                p == 1 ? MenuKit.Accent : p != 0 ? EvSilver : new Color(0.05f, 0.05f, 0.05f, 1f), (d - 4f) * 0.5f);
            if (p != 0)
                EvLine(p > 0 ? p.ToString() : "-", 20, left, top, d, d, EvInk, TextAnchor.MiddleCenter, true, parent, 0.9f);
        }

        /// <summary>A rounded button in the page's own look (the game's button
        /// under it: the pad's cursor, the pointer, the click).</summary>
        Button EvButton(string name, float left, float top, float w, float h, float radius, Color bg,
                        UnityEngine.Events.UnityAction act)
        {
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, w), top), new Vector2(w, h), act, 20, bg);
            b.gameObject.name = name;
            EvRounded(b.GetComponent<Image>(), radius);
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            return b;
        }

        // ---------------- the board ----------------

        /// <summary>The state of an event for the player, as one short line.</summary>
        string EvStateLine(EventDef ev, out Color ink)
        {
            var e = Events.ActiveEntry(S, ev);
            if (e != null)
            {
                int r = Events.NextPending(e, ev);
                ink = MenuKit.Good;
                return r >= 0 ? "SIGNED UP  ·  NEXT " + Events.WhenLine(ev, e.edition, r) : "SIGNED UP";
            }
            string no = Events.SignUpRefusal(S, ev);
            if (no != null) { ink = MenuKit.Bad; return "CLOSED  ·  " + no.ToUpperInvariant(); }
            ink = MenuKit.Accent;
            return "OPEN  ·  RUNS " + Events.WhenLine(ev, Events.ShownEdition(S, ev), 0);
        }

        /// <summary>
        /// One event as a card: the badge, the name, the bar with the entry's
        /// chips and a mark per race, and where the player stands with it. The
        /// whole card is the button. Returns its height.
        /// </summary>
        float EvCard(EventDef ev, float left, float top, float w, string name, UnityEngine.Events.UnityAction act, bool draw = true, float h = 0f)
        {
            const float Badge = 78f, Mark = 24f;
            var chips = EvEntryChips(ev, false);
            float chipL = 6f + Badge + 8f;
            float marksW = ev.races.Length * (Mark + 4f) + 10f;
            float full = w - chipL - 12f;
            int rows = EvChipFlow(null, chips, 0f, 0f, full, full - marksW);
            float barTop = -50f, barH = rows * 30f + 8f;
            h = Mathf.Max(h, Mathf.Max(6f + Badge + 6f, -barTop + barH + 6f + 26f + 8f));   // a row's cards share the taller height
            if (!draw) return h;

            var b = EvButton(name, left, top, w, h, 12f, EvCardBg, act);
            Transform p = b.transform;
            float X(float fromLeft) => fromLeft - w * 0.5f;
            EvRound(p, "EvBar", X(34f), barTop, w - 40f, barH, EvPill, 17f);
            EvBadge(p, ev, X(6f), -6f, Badge);
            EvLine(ev.name, 34, X(chipL), -6f, w - chipL - 10f, 42f, Color.white, TextAnchor.MiddleLeft, true, p);
            EvChipFlow(p, chips, X(chipL), barTop - 6f, full, full - marksW);
            for (int r = 0; r < ev.races.Length; r++)
                EvMark(p, ev, r, X(w - 12f - (ev.races.Length - r) * (Mark + 4f)), barTop - 7f, Mark);
            string state = EvStateLine(ev, out Color ink);
            EvLine(state, 20, X(chipL), barTop - barH - 4f, w - chipL - 10f, 26f, ink, TextAnchor.MiddleLeft, true, p, 0.86f);
            return h;
        }

        /// <summary>THE BOARD: every sanctioned event as a card, two across where the window is wide enough.</summary>
        void EvBoard(float px, ref float y, float pw, float floor = float.NegativeInfinity)
        {
            // The header: what these are, and that they run with NO TRAFFIC.
            float headTop = y;
            float hw = EvChipW("SANCTIONED EVENTS") + 26f; bool strip = DragVisit.InMenu, drags = strip && evBoardDrag;
            if (!strip)
            {
                EvRound(body, "EvHead", px, y, hw, 36f, MenuKit.Active, 18f);
                EvLine("SANCTIONED EVENTS", 22, px + 14f, y, hw - 28f, 36f, EvInk, TextAnchor.MiddleCenter);
                EvChip(body, "NO TRAFFIC  ·  ROADS CLOSED", px + hw + 10f, y - 5f, ChipOpen, Color.white);
            }
            else
            {
                // (two sheets of the one board, dragevent-1230: the road races, and the days at the drag strip)
                float dw = EvChipW("DRAG STRIP") + 26f, cx = px + hw + dw + 20f, yh = y;
                void Sheet(string id, string word, float x, float w, bool on)
                {
                    var b = EvButton(id, x, yh, w, 36f, 18f, on ? MenuKit.Active : new Color(0.24f, 0.24f, 0.26f, 1f), () => { evBoardDrag = id == "Btn_board_drag"; evCardPage = 0; Rebuild(); });
                    var l = b.GetComponentInChildren<Text>(); if (l != null) l.gameObject.SetActive(false);
                    EvLine(word, 22, -w * 0.5f + 14f, 0f, w - 28f, 36f, on ? EvInk : Color.white, TextAnchor.MiddleCenter, true, b.transform);
                }
                Sheet("Btn_board_road", "SANCTIONED EVENTS", px, hw, !drags); Sheet("Btn_board_drag", "DRAG STRIP", px + hw + 10f, dw, drags);
                string says = drags ? "NO RUNS IN RAIN" : "ROADS CLOSED"; if (float.IsNegativeInfinity(floor) || cx + EvChipW(says) < px + pw - 310f) EvChip(body, says, cx, y - 5f, ChipOpen, Color.white);
            }
            y -= 48f;

            EvCardGrid(Events.OfKind(false, drags), px, ref y, pw, "Btn_board_", id =>
            {
                pcPlace = "event:" + id;
                pcFromBoard = true;
                evConfirmWithdraw = false;
                Rebuild();
            }, floor, float.IsNegativeInfinity(floor) ? float.NaN : headTop);
        }

        /// <summary>Events as a grid of cards: two across where the width allows,
        /// one on a narrow column; a row is as tall as its taller card.</summary>
        void EvCardGrid(List<EventDef> evs, float px, ref float y, float pw, string namePrefix, System.Action<string> open,
                        float floor = float.NegativeInfinity, float moreTop = float.NaN)
        {
            bool two = pw >= 800f;
            float gap = 14f, cw = two ? (pw - gap) * 0.5f : pw;
            int per = two ? 2 : 1;
            float RowH(int i)
            {
                float rh = EvCard(evs[i], px, 0f, cw, "", null, draw: false);
                if (two && i + 1 < evs.Count) rh = Mathf.Max(rh, EvCard(evs[i + 1], px, 0f, cw, "", null, draw: false));
                return rh;
            }
            // ROUND COMPUTER 3 (the owner's rule: no option below the fold; layout only, the cards
            // are as they were): given a floor, the grid shows the rows that fit above it and one
            // MORE EVENTS button that turns to the next; without one it is the whole list, as before.
            int start = 0, end = evs.Count, pages = 1;
            const float MoreH = 42f;
            if (!float.IsNegativeInfinity(floor))
            {
                float total = 0f;
                for (int i = 0; i < evs.Count; i += per) total += RowH(i) + 12f;
                if (y - (total - 12f) < floor)
                {
                    if (EvSmallGrid(evs, px, ref y, pw, floor, namePrefix, open)) return;   // MENUS-1222: all of them, in smaller cards
                    if (EvRowPages(evs, px, ref y, pw, floor, namePrefix, open, moreTop)) return;
                    // (MORE EVENTS stands on the heading's line when the caller has one: the cards keep the room.)
                    float room = y - floor - (float.IsNaN(moreTop) ? MoreH + 10f : 0f);
                    var starts = new List<int> { 0 };
                    float used = 0f;
                    for (int i = 0; i < evs.Count; i += per)
                    {
                        float rh = RowH(i);
                        if (used > 0f && used + rh > room) { starts.Add(i); used = 0f; }
                        used += rh + 12f;
                    }
                    pages = starts.Count;
                    evCardPage = ((evCardPage % pages) + pages) % pages;
                    start = starts[evCardPage];
                    end = evCardPage + 1 < pages ? starts[evCardPage + 1] : evs.Count;
                }
            }
            for (int i = start; i < end; i += per)
            {
                float h = RowH(i);
                for (int k = 0; k < per && i + k < evs.Count; k++)
                {
                    string id = evs[i + k].id;
                    EvCard(evs[i + k], px + k * (cw + gap), y, cw, namePrefix + id, () => open(id), h: h);
                }
                y -= h + 12f;
            }
            if (pages > 1)
            {
                float mw = float.IsNaN(moreTop) ? Mathf.Min(360f, pw) : 300f;
                float mh = float.IsNaN(moreTop) ? MoreH : 36f;
                var more = EvButton(namePrefix + "more", px + pw - mw, float.IsNaN(moreTop) ? floor + MoreH : moreTop, mw, mh, 12f, MenuKit.Accent, () => { evCardPage++; Rebuild(); });
                var ml = more.GetComponentInChildren<Text>();
                if (ml != null) ml.gameObject.SetActive(false);
                EvLine("MORE EVENTS   " + (evCardPage + 1) + " / " + pages, 22, -mw * 0.5f + 10f, 0f, mw - 20f, mh, EvInk, TextAnchor.MiddleCenter, true, more.transform);
                if (float.IsNaN(moreTop)) y = floor;
            }
        }

        /// <summary>The board's second sheet is up: the drag events.</summary>
        bool evBoardDrag;
        /// <summary>Which screen of a card grid that has a floor (MORE EVENTS turns it).</summary>
        int evCardPage;

        // ---------------- one event's page ----------------

        /// <summary>The banner: the badge, and the name in large letters on amber.</summary>
        void EvBanner(EventDef ev, float px, float y, float pw, float rightRoom, float badge = 100f, List<EvChipDef> chips = null)
        {
            float bar = badge * 0.76f, by = y - badge * 0.12f;
            EvRound(body, "EvBanner", px + 36f, by, pw - 36f - rightRoom * 0.5f, bar, MenuKit.Accent, 14f);
            EvRound(body, "EvBannerLine", px + 40f, by - 4f, pw - 44f - rightRoom * 0.5f, bar - 8f, new Color(0.90f, 0.56f, 0.06f, 1f), 11f);
            EvRound(body, "EvBannerFace", px + 43f, by - 7f, pw - 50f - rightRoom * 0.5f, bar - 14f, MenuKit.Accent, 9f);
            EvBadge(body, ev, px, y, badge);
            float x = px + badge + 12f, w = pw - badge - 12f - rightRoom - 10f;
            if (chips != null)
            {
                // the entry's chips in the banner itself, on a dark strip after the name (a page with little height)
                float cw = EvChipsW(chips) + 16f;
                EvRound(body, "EvEntryBar", x + w - cw, by - (bar - 36f) * 0.5f, cw, 36f, EvInk, 10f);
                EvChipFlow(body, chips, x + w - cw + 8f, by - (bar - 26f) * 0.5f, cw, cw);
                w -= cw + 14f;
            }
            EvLine(ev.name, badge < 90f ? 36 : 46, x, by, w, bar, EvInk);
        }

        /// <summary>Chips in one row: how wide.</summary>
        static float EvChipsW(List<EvChipDef> chips)
        {
            float w = -6f;
            foreach (var c in chips) w += EvChipW(c.text) + 6f;
            return w;
        }

        /// <summary>The six prize tiles of a race: 1 2 3 over 4 5 6, each number on its own tile.</summary>
        void EvPrizes(EventDef ev, float left, ref float y, float w)
        {
            int n = ev.prizes != null ? Mathf.Min(6, ev.prizes.Length) : 0;
            float cell = w / 3f;
            for (int i = 0; i < n; i++)
            {
                float x = left + (i % 3) * cell, ty = y - (i / 3) * 36f;
                EvRound(body, "EvPrize_" + (i + 1), x, ty, 30f, 30f, MenuKit.Accent, 5f);
                EvRound(body, "EvPrizeFace", x + 3f, ty - 3f, 24f, 24f, new Color(0.20f, 0.20f, 0.21f, 1f), 3f);
                EvLine((i + 1).ToString(), 20, x, ty, 30f, 30f, MenuKit.Accent, TextAnchor.MiddleCenter, true, null, 0.9f);
                EvLine(MenuKit.Money(ev.prizes[i]), 26, x + 40f, ty, Mathf.Min(150f, cell - 52f), 30f, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            }
            y -= ((n + 2) / 3) * 36f;
        }

        /// <summary>The prizes in one row, for a race that shares the width with another.</summary>
        void EvPrizeRow(EventDef ev, float left, ref float y, float w)
        {
            int n = ev.prizes != null ? Mathf.Min(6, ev.prizes.Length) : 0;
            float cell = n > 0 ? w / n : w;
            for (int i = 0; i < n; i++)
            {
                float x = left + i * cell;
                EvRound(body, "EvPrize_" + (i + 1), x, y, 26f, 30f, MenuKit.Accent, 5f);
                EvRound(body, "EvPrizeFace", x + 2f, y - 2f, 22f, 26f, new Color(0.20f, 0.20f, 0.21f, 1f), 3f);
                EvLine((i + 1).ToString(), 20, x, y, 26f, 30f, MenuKit.Accent, TextAnchor.MiddleCenter, true, null, 0.9f);
                EvLine(MenuKit.Money(ev.prizes[i]), 24, x + 30f, y, cell - 36f, 30f, Color.white, TextAnchor.MiddleLeft, true, null, 0.82f);
            }
            y -= 36f;
        }

        /// <summary>One race: when on a chip, the road on a dark pill with its
        /// mark, the field's rough power, and the prizes as six tiles.</summary>
        void EvRaceBlock(EventDef ev, int edition, EventEntry entry, int r, float px, ref float y, float pw, bool half = false)
        {
            string when = Events.WhenLine(ev, edition, r);
            int venue = Events.VenueOf(ev, r);
            var track = venue >= 0 ? TrackCatalog.At(venue) : null;
            string road = track != null ? track.name : "TO BE ANNOUNCED";
            var fieldOf = Events.FieldFor(ev, edition, r);
            int hp = fieldOf.roughHp;
            string field = hp > 0 ? "~" + hp + " HP" : "FREE";
            float whenW = EvChipW(when) + 4f, hpW = Mathf.Ceil(EvTextW(field, 26, true) * 0.9f) + 8f;
            // On a narrow window the chip sits on its own line above the pill.
            bool stack = half || pw - whenW - hpW - 24f < 330f;
            if (stack)
            {
                EvChip(body, when, px, y - 2f, MenuKit.Accent, EvInk, 28f);
                y -= half ? 34f : 36f;
            }
            else EvChip(body, when, px, y - 6f, MenuKit.Accent, EvInk, 28f);
            float pillL = stack ? px : px + whenW + 8f, pillW = px + pw - hpW - 12f - pillL;
            EvRound(body, "EvRoad_" + r, pillL, y, pillW, 40f, EvPill, 20f);
            EvLine(road, 28, pillL + 18f, y, pillW - 18f - 40f, 40f, Color.white);
            EvMark(body, ev, r, pillL + pillW - 34f, y - 6f, 28f);
            EvRound(body, "EvRoadLine", pillL + pillW, y - 19f, 10f, 3f, EvPill, 1f);
            EvLine(field, 26, px + pw - hpW, y, hpW, 40f, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            y -= 48f;
            // How this race stands for a signed-up player (the events' own word), on a chip beside the prizes.
            var (word, ink) = RaceState(ev, edition, entry, r);
            float stateW = word.Length > 0 ? EvChipW(word) + 12f : 0f;
            if (half)
            {
                // Beside another race: the state on the day's own line, the six prizes in one row.
                if (word.Length > 0) EvChip(body, word, px + pw - stateW + 12f, y + 48f + 34f - 2f, new Color(0.13f, 0.13f, 0.14f, 1f), ink, 28f);
                EvPrizeRow(ev, px + 4f, ref y, pw - 8f);
            }
            else
            {
                if (word.Length > 0) EvChip(body, word, px + pw - stateW + 12f, y - 2f, new Color(0.13f, 0.13f, 0.14f, 1f), ink);
                EvPrizes(ev, px + 4f, ref y, Mathf.Min(pw - 8f - stateW, 760f));
            }
            // The start hour, the size of the field and the road, small, under the amounts.
            int hour = Events.HourFor(ev, edition, r);
            string facts = TimeOfDay.ClockWords(hour) + "  ·  " + (fieldOf.cars != null ? fieldOf.cars.Count + 1 : 0) + " CARS" +
                           (ev.drag ? "  ·  " + DragFacts(ev, edition) : track != null ? "  ·  " + VenueNumbers(track).ToUpperInvariant() : "");
            EvLine(facts, 20, px + 6f, y, pw - 12f, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= half ? 28f : 24f + 12f;
        }

        /// <summary>One race in 90 units: its day and how it stands for the player, the road with its mark, the hour, the field and the length.</summary>
        void EvRaceShort(EventDef ev, int edition, EventEntry entry, int r, float px, float y, float w)
        {
            int venue = Events.VenueOf(ev, r);
            var track = venue >= 0 ? TrackCatalog.At(venue) : null;
            var field = Events.FieldFor(ev, edition, r);
            EvChip(body, Events.WhenLine(ev, edition, r), px, y, MenuKit.Accent, EvInk);
            var (word, ink) = RaceState(ev, edition, entry, r);
            if (word.Length > 0) EvChip(body, word, px + w - EvChipW(word), y, new Color(0.13f, 0.13f, 0.14f, 1f), ink);
            y -= 30f;
            EvRound(body, "EvRoad_" + r, px, y, w, 36f, EvPill, 18f);
            EvLine(track != null ? track.name : "TO BE ANNOUNCED", 26, px + 16f, y, w - 16f - 40f, 36f, Color.white);
            EvMark(body, ev, r, px + w - 33f, y - 4f, 28f);
            y -= 38f;
            var road = track != null ? VenueNumbers(track).ToUpperInvariant().Split('·') : new string[0];
            // (the road's nickname is on its page: here how long it is, and laps or point to point)
            string facts = TimeOfDay.ClockWords(Events.HourFor(ev, edition, r)) + "  ·  " + (field.cars != null ? field.cars.Count + 1 : 0) + " CARS  ·  " +
                           (field.roughHp > 0 ? "~" + field.roughHp + " HP" : "ANY POWER") +
                           (ev.drag ? "  ·  " + DragFacts(ev, edition) : road.Length > 0 ? "  ·  " + road[0].Trim() : "") + (!ev.drag && road.Length > 1 ? "  ·  " + road[road.Length - 1].Trim() : "");
            EvLine(facts, 20, px + 6f, y, w - 12f, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
        }

        /// <summary>A drag event's own facts: how it is run, and why it is not on its written day.</summary>
        static string DragFacts(EventDef ev, int edition) => "1/4 MILE, 3 ROUNDS, THE LOSER IS OUT" + (Events.RainDate(ev, edition) is string rain ? "  ·  " + rain : "");

        /// <summary>His car is over the limit by its blower, which did not count when he signed up: the entry stands. Null = nothing to say.</summary>
        static string EvStandsLine(EventDef ev, OwnedCar car, EventEntry entry) =>
            !Events.StandsBlown(ev, car, entry) ? null
                : Events.HpOf(car, CarCatalog.Get(car)) + " HP WITH ITS BLOWER, OVER " + ev.maxHp + ": THIS ENTRY STANDS TO ITS END";

        /// <summary>
        /// AN EVENT'S PAGE: the banner, one big round SIGN UP with the fee on it
        /// (a stamp once signed up, and WITHDRAW while the game allows it), the
        /// entry's chips, then a block per race.
        /// </summary>
        void EvEventPage(EventDef ev, float px, ref float y, float pw, float room = 0f)
        {
            int n = Events.ShownEdition(S, ev);
            var entry = Events.ActiveEntry(S, ev);
            string shut = entry == null ? Events.SignUpRefusal(S, ev) : null;
            var cev = ev;
            var chips = EvEntryChips(ev, true);
            chips.Add(ev.street ? new EvChipDef("NIGHT TRAFFIC ON THE ROAD", new Color(0.62f, 0.30f, 0.05f, 1f), Color.white)
                                : new EvChipDef("NO TRAFFIC", ChipOpen, Color.white));
            if (ev.bonus > 0) chips.Add(new EvChipDef("WIN ALL " + ev.races.Length + ": +" + MenuKit.Money(ev.bonus), new Color(0.20f, 0.20f, 0.21f, 1f), MenuKit.Accent));

            // MENUS-1222: with a race of it on now (or signed up for) the page is one card longer; where the room is too
            // short for all of it (the computer's window) the banner is lower and carries the entry's chips itself.
            var dueNow = Events.DueNow(S);
            bool nowHere = dueNow.Valid && dueNow.ev == ev;
            string stands = EvStandsLine(ev, S.ActiveCar, entry);
            float need = -y + (CdTight ? 102f : 118f) + 48f + (nowHere ? NowCardH(pw) + CdGap : entry != null ? 64f : 0f) + (nowHere && stands == null ? 0f : 38f) +
                         (pw < 1000f ? 230f * ev.races.Length : 146f * ((ev.races.Length + 1) / 2));
            bool low = room > 0f && need > room && EvChipsW(chips) + 16f < pw - 84f - 168f - 10f - 200f;
            float Round = low ? 72f : CdTight ? 96f : 112f, Wide = low ? 168f : Round;   // the button's height and width

            EvBanner(ev, px, y, pw, Wide, low ? 72f : 100f, low ? chips : null);

            // ---- the one big round button ----
            float bx = px + pw - Wide, by = y + 4f;
            // (a street event that has never heard of him, when he has something to say about that: he can call and ask)
            bool ask = OverOn && entry == null && shut != null && PhoneTalk.EventMayAsk(S, ev), open = entry == null && (shut == null || ask);
            EvRound(body, "EvGoRing", bx, by, Wide, Round, EvInk, Round * 0.5f);
            var go = EvButton("Btn_SIGNUP " + ev.id, bx + 5f, by - 5f, Wide - 10f, Round - 10f, (Round - 10f) * 0.5f,
                open ? MenuKit.Active : entry != null ? new Color(0.10f, 0.30f, 0.16f, 1f) : new Color(0.24f, 0.24f, 0.26f, 1f),
                open ? (UnityEngine.Events.UnityAction)(() => EventSignUp(cev)) : null);
            var goLabel = go.GetComponentInChildren<Text>();
            if (goLabel != null) goLabel.gameObject.SetActive(false);
            Transform gp = go.transform;
            float gw = Wide - 10f, gh = Round - 10f;
            if (open)
            {
                float t0 = -(gh - 58f) * 0.5f;
                EvLine(ask ? "CALL THEM" : "SIGN UP", 24, -gw * 0.5f + 8f, t0, gw - 16f, 30f, EvInk, TextAnchor.MiddleCenter, true, gp);
                EvLine(MenuKit.Money(Events.FeeFor(S, ev)), 28, -gw * 0.5f + 10f, t0 - 28f, gw - 20f, 34f, Color.white, TextAnchor.MiddleCenter, true, gp, 0.9f);
            }
            else if (entry != null)
            {
                // The stamp: a ring and the words, set at a slant.
                var ring = EvRound(gp, "EvStampRing", -gw * 0.5f + 6f, -6f, gw - 12f, gh - 12f, MenuKit.Good, (gh - 12f) * 0.5f);
                EvRound(gp, "EvStampFace", -gw * 0.5f + 10f, -10f, gw - 20f, gh - 20f, new Color(0.10f, 0.30f, 0.16f, 1f), (gh - 20f) * 0.5f);
                ring.SetAsFirstSibling();
                var st = EvLine("SIGNED UP", 20, -gw * 0.5f + 20f, -gh * 0.5f + 16f, gw - 40f, 32f, MenuKit.Good, TextAnchor.MiddleCenter, true, gp);
                st.rectTransform.localRotation = Quaternion.Euler(0f, 0f, low ? 0f : 12f);
            }
            else
            {
                float t0 = -(gh - 54f) * 0.5f;
                EvLine("CAN'T", 22, -gw * 0.5f + 10f, t0, gw - 20f, 28f, EvSilver, TextAnchor.MiddleCenter, true, gp);
                EvLine("SIGN UP", 22, -gw * 0.5f + 10f, t0 - 26f, gw - 20f, 28f, EvSilver, TextAnchor.MiddleCenter, true, gp);
            }
            y -= Round + 6f;

            // ---- the entry, as chips on a bar ----
            if (!low)
            {
                int rows = EvChipFlow(null, chips, 0f, 0f, pw - 28f, pw - 28f);
                EvRound(body, "EvEntryBar", px, y, pw, rows * 30f + 10f, EvPill, 18f);
                EvChipFlow(body, chips, px + 14f, y - 7f, pw - 28f, pw - 28f);
                y -= rows * 30f + 10f + 8f;
            }

            // ---- MENUS-1222 (owner 12-22, slide 18): GO TO EVENT / DRIVE THERE when a race of it is on now, else
            // the next one's day in the same place (LifeHomeScreen.GoNow.cs) ----
            bool carShown = nowHere;
            bool dayShown = EventNowBlock(ev, entry, px, ref y, pw) > 0f;

            // ---- where the player stands with it: chips, not sentences ----
            Color youBg = new Color(0.13f, 0.13f, 0.14f, 1f);
            var you = new List<EvChipDef>();
            if (entry != null) { if (!dayShown) you.Add(new EvChipDef("IN YOUR CALENDAR", youBg, MenuKit.Good)); }
            else if (shut != null) you.Add(new EvChipDef("SIGN-UP IS CLOSED  ·  " + shut.ToUpperInvariant(), youBg, MenuKit.Bad));
            else if (Events.NoEligibleCarLine(S, ev) != null)
                you.Add(new EvChipDef("NO CAR OF YOURS FITS TODAY  ·  YOU CAN STILL SIGN UP", youBg, MenuKit.Accent));
            var myCar = S.ActiveCar;
            string wrong = Events.CarRefusal(ev, myCar, entry);
            if (!carShown)
                you.Add(new EvChipDef(myCar == null ? "NO CAR" : "YOUR CAR  ·  " + LifeRules.ShortName(myCar).ToUpperInvariant() + "  ·  " + (wrong == null ? "QUALIFIES" : wrong),
                    youBg, wrong == null ? MenuKit.Good : MenuKit.Bad));
            if (stands != null) you.Add(new EvChipDef(stands, youBg, MenuKit.Accent));
            if (ev.repNeed > 0 && entry == null)
            {
                float rep = Events.RepFor(S, ev);
                you.Add(new EvChipDef("YOUR REP " + Mathf.FloorToInt(rep) + " OF " + ev.repNeed, youBg, rep >= ev.repNeed ? MenuKit.Good : MenuKit.Bad));
            }
            string noW = entry != null ? Events.WithdrawRefusal(S, ev) : "not signed up";
            float youW = pw - (noW == null ? Mathf.Min(300f, pw * 0.38f) + 12f : 0f);
            int youRows = EvChipFlow(body, you, px, y - 6f, youW, youW);
            if (entry != null)
            {
                string no = noW;
                float bwid = no == null ? Mathf.Min(300f, pw * 0.38f) : 0f;
                if (no == null)
                {
                    var wb = EvButton("Btn_WITHDRAW " + ev.id, px + pw - bwid, y, bwid, 40f, 20f,
                        evConfirmWithdraw ? new Color(0.62f, 0.16f, 0.12f, 1f) : new Color(0.30f, 0.30f, 0.33f, 1f), () =>
                        {
                            if (!evConfirmWithdraw) { evConfirmWithdraw = true; Rebuild(); return; }
                            evConfirmWithdraw = false;
                            Events.Withdraw(S, cev, out string said);
                            LifeSimManager.Save();
                            Rebuild();
                            Toast(said);
                        });
                    var wl = wb.GetComponentInChildren<Text>();
                    if (wl != null) wl.gameObject.SetActive(false);
                    EvLine(evConfirmWithdraw ? "PRESS AGAIN: NOTHING BACK" : "WITHDRAW", 20, -bwid * 0.5f + 12f, 0f, bwid - 24f, 40f, Color.white,
                        TextAnchor.MiddleCenter, true, wb.transform, 0.86f);
                }
            }
            y -= Mathf.Max(you.Count > 0 ? youRows * 30f + 8f : 0f, noW == null ? 46f : 0f) + (you.Count > 0 || noW == null ? 6f : 0f);

            // MENUS-1222: too little height left for the races in full (a phone's computer, three races of one event):
            // the prizes once for all of them, then each race short, side by side. The whole event stays on one screen.
            int count = ev.races.Length;
            float inFull = pw < 1000f ? 230f * count : 146f * ((count + 1) / 2);
            if (room > 0f && inFull > y + room)
            {
                const float Gut = 18f;
                int cols = Mathf.Clamp(Mathf.FloorToInt((pw + Gut) / (330f + Gut)), 1, count);
                if (36f + 94f * Mathf.CeilToInt(count / (float)cols) <= y + room + 8f)
                {
                    float lab = Mathf.Min(190f, pw * 0.2f), rw = (pw - (cols - 1) * Gut) / cols;
                    EvLine("EACH RACE PAYS", 20, px + 4f, y, lab, 30f, EvSilver, TextAnchor.MiddleLeft, true, null, 0.86f);
                    EvPrizeRow(ev, px + lab, ref y, pw - lab);
                    for (int r = 0; r < count; r++) EvRaceShort(ev, n, entry, r, px + (r % cols) * (rw + Gut), y - (r / cols) * 94f, rw);
                    y -= 94f * Mathf.CeilToInt(count / (float)cols);
                    return;
                }
            }

            // Two races stand side by side where the page is wide enough: the whole event on one screen.
            if (pw < 1000f)
            {
                for (int r = 0; r < ev.races.Length; r++) EvRaceBlock(ev, n, entry, r, px, ref y, pw);
                return;
            }
            const float Between = 26f;
            float half = (pw - Between) * 0.5f;
            for (int r = 0; r < ev.races.Length; r += 2)
            {
                float yl = y, yr = y;
                EvRaceBlock(ev, n, entry, r, px, ref yl, half, true);
                if (r + 1 < ev.races.Length) EvRaceBlock(ev, n, entry, r + 1, px + half + Between, ref yr, half, true);
                y = Mathf.Min(yl, yr);
            }
            // The roads from above, with their words, where the page has the height left (one row of races, the house's page).
            float left = y + room - 6f;
            if (room > 0f && ev.races.Length <= 2 && left >= 150f)
            {
                if (ev.drag) { y -= 4f; DragWords(ev, px, ref y, pw, left - 4f); return; }
                float map = Mathf.Min(left, 210f);
                for (int r = 0; r < ev.races.Length; r++)
                {
                    int venue = Events.VenueOf(ev, r);
                    if (venue < 0) continue;
                    var t = TrackCatalog.At(venue);
                    float mx = px + r * (half + Between);
                    RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(mx, y - 4f), map);
                    RoadWords(t, mx + map + 14f, y - 6f, half - map - 14f, y - 4f - map);
                }
                y -= map + 8f;
            }
        }

        // ---------------- the status bar, and the page ----------------

        /// <summary>The bar at the foot: back, the date, the money, the car.</summary>
        void EvStatusBar(float px, float top, float pw, UnityEngine.Events.UnityAction back, string backWord)
        {
            const float H = 44f;
            EvRound(body, "EvStatus", px, top, pw, H, new Color(0.04f, 0.04f, 0.04f, 1f), 10f);
            float bw = EvChipW(backWord) + 30f;
            var b = EvButton("Btn_EvBack", px, top, bw, H, 12f, MenuKit.Accent, back);
            var bl = b.GetComponentInChildren<Text>();
            if (bl != null) bl.gameObject.SetActive(false);
            EvLine(backWord, 22, -bw * 0.5f + 10f, 0f, bw - 20f, H, EvInk, TextAnchor.MiddleCenter, true, b.transform);
            string date = LifeRules.DateLabel(S.day).ToUpperInvariant() + "  ·  " + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)];
            string money = MenuKit.Money(S.money);
            var car = S.ActiveCar;
            string carName = car != null ? car.displayName.ToUpperInvariant() : "NO CAR";
            float room = pw - bw - 16f;
            float dw = Mathf.Min(room * 0.36f, Mathf.Ceil(EvTextW(date, 22, true) * EvSq) + 8f);
            float mw = Mathf.Ceil(EvTextW(money, 24, true) * 0.9f) + 8f;
            float x = px + bw + 16f;
            EvLine(date, 22, x, top, dw, H, Color.white);
            x += dw + 14f;
            EvLine(money, 24, x, top, mw, H, MenuKit.Good, TextAnchor.MiddleLeft, true, null, 0.9f);
            x += mw + 14f;
            float carPill = 54f;
            EvRound(body, "EvCarPill", x, top - 9f, carPill, H - 18f, MenuKit.Accent, (H - 18f) * 0.5f);
            EvLine("CAR", 20, x + 4f, top - 9f, carPill - 8f, H - 18f, EvInk, TextAnchor.MiddleCenter, true, null, 0.85f);
            x += carPill + 8f;
            EvLine(carName, 22, x, top, px + pw - 10f - x, H, Color.white);
        }

        /// <summary>
        /// The board or an event's page, inside the browser window under its
        /// bar: dark, edge to edge, the status bar at the window's foot (or
        /// after the page, when the page is the longer).
        /// </summary>
        RectTransform BuildPcEventLook(Place p, float x0, float y, float cw, float winBottom, UnityEngine.Events.UnityAction back, bool offBoard,
                                       out float viewH)
        {
            // ROUND COMPUTER 3 (the owner's rule: no option below the fold; layout only): the status
            // bar is FIXED at the window's foot. The board shows the cards that fit above it and MORE
            // EVENTS; an event's page is in its own box between the browser's bar and the status bar
            // (its SIGN UP is at the box's top; the rounds under it scroll there, PAGE UP / PAGE DOWN
            // on the bar). Returns that box's content, for those buttons; null for the board.
            const float BarH = 44f;
            float barTop = winBottom + 8f + 6f + BarH;
            float boxBottom = barTop + 6f;
            pcPaper = PcRect(body, "EvPage", x0, y, cw, y - (winBottom + 8f), EvPage);
            float px = x0 + 12f, pw = cw - 24f;
            RectTransform inner = null;
            viewH = y - boxBottom;
            if (p.kind == PlaceKind.EventBoard)
            {
                float by = y - 10f;
                EvBoard(px, ref by, pw, boxBottom);
            }
            else if (p.ev != null)
            {
                var box = PcRect(body, "EvPageBox", x0, y, cw, viewH, new Color(0f, 0f, 0f, 0f));
                var view = MenuKit.Stretch(box, "EvPageView", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f);
                var outer = body;
                inner = MenuKit.ScrollBody(view);
                body = inner;
                float iy = pcCompact ? -7f : -10f;
                EvEventPage(p.ev, -pw * 0.5f, ref iy, pw, viewH - 8f);   // (from the middle of its own box)
                body = outer;
                MenuKit.FitScrollContent(inner, viewH, 8f);
            }
            EvStatusBar(px, barTop, pw, back, offBoard ? "< EVENTS" : "< MAP");
            return inner;
        }
    }
}

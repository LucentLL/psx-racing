using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// THE RESULTS (owner, 2026-12-31, slide 6). The finish line's own words stay as they are, with the choice about the recording: watch it, save it, or go
    /// on. Going on opens this page over the race, and the next press goes home. On the left the finishing order (driver, car, time, gap), which goes on
    /// filling while the last cars come in; on the right the standing the race counted for, if it counted for one, and what it paid, line by line, down to
    /// the new balance (LifeSim.RaceSheet, asked on a copy of the career). An arcade race has the left half alone.
    ///
    /// Switch: PSX_RACERESULTS=1 / 0 (LAB "raceresults"). Off = straight home, as before.
    /// </summary>
    public sealed class RaceResults : MonoBehaviour
    {
        public const bool StartsOn = true;
        static int on = -1;
        public static bool On
        {
            get
            {
                if (on < 0) on = (System.Environment.GetEnvironmentVariable("PSX_RACERESULTS") is string v && v.Length > 0 ? v == "1" : StartsOn) ? 1 : 0;
                return on == 1;
            }
            set => on = value ? 1 : 0;
        }

        static RaceResults now;
        public static bool Open => now != null;
        /// <summary>GO ON was pressed on the page itself (mouse or finger) since the last look.</summary>
        public static bool TakePress() { bool p = pressed; pressed = false; return p; }
        static bool pressed;

        const float Guard = 0.35f;
        float openedAt, nextLook;
        RaceManager rm;
        RaceSheet sheet;
        Canvas canvas;
        RectTransform page;
        string drawn = "";

        /// <summary>The finished race is to be left. True: the page takes this press (it opens, or has only just opened); false: go.</summary>
        public static bool Holds(RaceManager race)
        {
            if (now != null) return Time.unscaledTime - now.openedAt < Guard;
            if (!On || race == null || RaceHandoff.Delivery || RaceHandoff.TestDrive || RaceHandoff.FreeRoam || TapePlayback.Active) return false;
            pressed = false;
            now = new GameObject("RaceResults").AddComponent<RaceResults>();
            now.Show(race);
            return true;
        }

        public void Show(RaceManager race)
        {
            rm = race;
            openedAt = Time.unscaledTime;
            bool career = RaceHandoff.FromLifeSim && !ArcadeMode.Active && Edition.HasCareer && RaceHandoff.ResultReady;
            sheet = career ? RaceSheet.Of(LifeSimManager.State) : null;
            MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "ResultsCanvas", Layer);   // over the touch controls, under the pause menu
            HideHud();
            Draw(Order());
        }

        const int Layer = 150;
        readonly List<Canvas> hidden = new List<Canvas>();

        /// <summary>The road where the race ended stays in the picture; its dials, its map and its words would only be read through the page.</summary>
        void HideHud()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c == canvas || !c.enabled || !c.isRootCanvas || c.renderMode == RenderMode.WorldSpace || c.sortingOrder >= Layer || GamePicture(c)) continue;
                c.enabled = false;
                hidden.Add(c);
            }
        }

        /// <summary>The canvas that shows the race itself (PSXCameraOutput's picture) is not a dial.</summary>
        static bool GamePicture(Canvas c)
        {
            foreach (var r in c.GetComponentsInChildren<RawImage>())
                if (r.texture is RenderTexture && r.rectTransform.rect.width * c.scaleFactor > Screen.width * 0.6f) return true;
            return false;
        }

        void OnDestroy()
        {
            foreach (var c in hidden) if (c != null) c.enabled = true;
            if (now == this) now = null;
        }

        void LateUpdate()
        {
            if (canvas == null || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 0.4f;
            if (sheet != null && TeamRace.On && stagedOrder == null)
            {   // the match is counted by who came in where: a mate still on the road can lose or win a place
                var places = TeamRace.Places(rm);
                if (RaceHandoff.ClubPlaces == null || !System.Linq.Enumerable.SequenceEqual(places, RaceHandoff.ClubPlaces)) { RaceHandoff.ClubPlaces = places; sheet = RaceSheet.Of(LifeSimManager.State); drawn = ""; }
            }
            Draw(Order());
        }

        // =================== who came in when ===================

        /// <summary>One car of the field; in a race of two clubs also whose it is (1 = his club's, -1 = the other's) and what the place is worth.</summary>
        public sealed class Came { public string place, driver, car, time, gap, club = "", points = ""; public bool you, outOf; public int side; }

        /// <summary>Two clubs in one race: every row gets its club and its points.</summary>
        public static void Clubs(List<Came> list, RaceSheet sheet)
        {
            if (sheet == null || sheet.team.Count == 0) return;
            foreach (var c in list)
                if (sheet.team.TryGetValue(c.driver, out var t)) { c.club = t.club; c.side = t.ours ? 1 : -1; c.points = c.outOf ? "0" : t.points.ToString(); }
        }

        static readonly string[] Drivers =
        {
            "M. ALLEN", "J. BARNES", "R. COLE", "T. DAVIS", "S. ELLIS", "K. FORD", "D. GRANT", "L. HAYES", "P. IRWIN", "C. JONES", "W. KNOX", "B. LANE",
            "E. MOORE", "N. NASH", "G. OWENS", "H. PRICE", "A. QUINN", "V. REED", "F. STONE", "O. TATE", "I. VANCE", "J. WEBB", "R. YORK", "T. ZIMMER",
        };

        /// <summary>Who drives this car: the one he was called out by or lined up against, his club's or theirs, else a name that stays with the seat.</summary>
        static string DriverOf(RaceManager rm, CarController c, int seat)
        {
            string tag = TeamRace.Tag(c);
            if (tag.Length > 0)
            {
                int cut = tag.LastIndexOf(" - ", System.StringComparison.Ordinal), from = tag.StartsWith("[") ? tag.IndexOf("] ", System.StringComparison.Ordinal) + 2 : 0;   // "[E] STEFAN - "
                return cut > from ? tag.Substring(from, cut - from) : tag;
            }
            foreach (string one in new[] { RaceHandoff.RivalAlias, RaceHandoff.MeetRace ? RaceHandoff.MeetAlias : null, RaceHandoff.ClubRace ? RaceHandoff.ClubOpponent : null })
                if (!string.IsNullOrEmpty(one)) return one;
            int at = Mathf.Abs(RaceHandoff.TrackIndex * 31 + RaceHandoff.CalendarDay * 7);
            return Drivers[(at + seat * 5) % Drivers.Length];
        }

        /// <summary>1'23.456, or 12.345 for a quarter mile.</summary>
        static string Clock(float t)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (t <= 0f) return "-";
            int m = (int)(t / 60f);
            return m > 0 ? m + ":" + (t - m * 60).ToString("00.000", inv) : t.ToString("0.000", inv);
        }

        static string Trap(RaceManager.CarProgress p) => Mathf.RoundToInt(SpeedUnits.FromKmh(p.trapSpeedKmh)) + " " + SpeedUnits.Suffix.Trim();

        List<Came> Order()
        {
            if (stagedOrder != null) return stagedOrder;
            var list = new List<Came>();
            var field = new List<RaceManager.CarProgress>();
            foreach (var p in rm.Progress.Values) if (p.car != null) field.Add(p);
            // who has come in stands before who is still on the road, and who is out stands last
            int Kind(RaceManager.CarProgress p) => p.retired || p.car == rm.playerCar && rm.PlayerOut ? 2 : p.finished ? 0 : 1;
            field.Sort((a, b) =>
            {
                int ka = Kind(a), kb = Kind(b);
                if (ka != kb) return ka.CompareTo(kb);
                return ka == 0 && a.finishTime != b.finishTime ? a.finishTime.CompareTo(b.finishTime) : rm.GetPosition(a.car).CompareTo(rm.GetPosition(b.car));
            });
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float first = 0f;
            foreach (var p in field) if (p.finished && !p.retired && (first <= 0f || p.finishTime < first)) first = p.finishTime;
            bool strip = rm.path != null && rm.path.HasEnds && rm.playerCar != null && rm.GetProgress(rm.playerCar)?.trapSpeedKmh > 1f;
            for (int i = 0; i < field.Count; i++)
            {
                var p = field[i];
                bool you = p.car == rm.playerCar, dnf = p.retired || you && rm.PlayerOut;
                int seat = rm.allCars.IndexOf(p.car);
                float behind = p.finished ? p.finishTime - first : 0f;
                list.Add(new Came
                {
                    you = you, outOf = dnf, place = dnf ? "-" : (i + 1).ToString(),
                    driver = you ? "YOU" : DriverOf(rm, p.car, seat), car = RaceFlow.NameOfCar(p.car),
                    time = dnf ? "DNF" : p.finished ? Clock(p.finishTime) : "ON THE ROAD",
                    gap = dnf || !p.finished ? "" : strip ? Trap(p) : behind > 0.0005f ? "+" + (behind < 60f ? behind.ToString("0.000", inv) : Clock(behind)) : "",
                });
            }
            Clubs(list, sheet);
            return list;
        }

        // =================== the page ===================

        static readonly Color Back = new Color(0.02f, 0.02f, 0.025f, 0.55f), Box = new Color(0.055f, 0.055f, 0.062f, 0.93f), His = new Color(0.30f, 0.23f, 0.08f, 1f), Silver = new Color(0.80f, 0.80f, 0.82f, 1f),
            Ours = new Color(1f, 0.74f, 0.25f, 1f), Theirs = new Color(0.52f, 0.78f, 1f, 1f);

        static Color Of(int sign) => sign > 0 ? MenuKit.Good : sign < 0 ? MenuKit.Bad : Color.white;

        void Draw(List<Came> order)
        {
            float half = MenuKit.HalfWidth, high = MenuKit.DesignHeight;
            var key = new System.Text.StringBuilder().Append((int)half).Append('/').Append((int)high);
            foreach (var c in order) key.Append('|').Append(c.driver).Append(c.time).Append(c.gap).Append(c.points);
            if (key.ToString() == drawn && page != null) return;
            drawn = key.ToString();
            if (page != null) { if (Application.isPlaying) Destroy(page.gameObject); else DestroyImmediate(page.gameObject); }
            page = MenuKit.Stretch(canvas.transform, "Results", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, Back);
            page.GetComponent<Image>().raycastTarget = true;
            Text Line(string s, int size, float x, float y, float w, float h, Color ink, TextAnchor a = TextAnchor.MiddleLeft, bool bold = true) => LifeHomeScreen.SheetKit.Line(page, s, size, x, y, w, h, ink, a, bold);

            bool tight = high < 640f, money = sheet != null;
            float side = Mathf.Max(28f, half - 640f), W = 2f * (half - side), top = tight ? -14f : -24f, foot = tight ? 14f : 24f, btn = tight ? 50f : 56f;
            if (!money) W = Mathf.Min(W, 900f);
            float left = -W * 0.5f;

            // ---- the head: how it ended, and where ----
            var me = order.Find(c => c.you);
            int cars = order.Count;
            string head = me == null ? "RESULTS" : me.outOf ? "YOU DID NOT FINISH" : cars < 2 ? "FINISHED" : order.IndexOf(me) == 0 ? "YOU WON" : cars == 2 ? "YOU LOST" : "YOU CAME " + RaceLedger.Place(order.IndexOf(me) + 1) + " OF " + cars;
            var t = TrackCatalog.At(RaceHandoff.TrackIndex);
            float hh = tight ? 46f : 58f;
            LifeHomeScreen.SheetKit.Round(page, "Head", left, top, W, hh, Box, 10f);
            Line(head, tight ? 34 : 42, left + 14f, top, W * 0.5f - 14f, hh, me != null && !me.outOf && order.IndexOf(me) == 0 && cars > 1 ? MenuKit.Accent : Color.white);
            if (t != null) Line(t.name.Replace(" \u2014 ", ", "), 24, left + W * 0.5f, top, W * 0.5f - 14f, hh, Silver, TextAnchor.MiddleRight);
            float y0 = top - hh - 10f, room = high + y0 - foot - btn - 12f, lw = money ? Mathf.Round(W * 0.57f) : W;

            // ---- 1. the finishing order ----
            const float Cap = 34f;
            float rh = Mathf.Min(cars <= 3 ? (tight ? 64f : 84f) : tight ? 48f : 62f, (room - Cap - 8f) / Mathf.Max(1, cars));
            LifeHomeScreen.SheetKit.Round(page, "Order", left, y0, lw, Mathf.Min(room, Cap + cars * rh + 6f), Box, 10f);
            Line("FINISHING ORDER", 20, left + 14f, y0 - 4f, lw * 0.5f, Cap - 4f, MenuKit.Accent);
            bool laps = stagedLap > 0f || rm != null && t != null && !rm.Sprint && rm.path != null && !rm.path.HasEnds && me != null && !me.outOf;
            float best = rm == null ? stagedLap : rm.playerCar != null ? rm.GetProgress(rm.playerCar)?.bestLapTime ?? 0f : 0f;
            if (laps && best > 0f) Line("YOUR BEST LAP  " + Clock(best), 20, left + lw * 0.5f, y0 - 4f, lw * 0.5f - 14f, Cap - 4f, Silver, TextAnchor.MiddleRight);
            bool two = rh >= 47f && lw < 760f;
            float tw = 118f, gw = 96f;
            bool clubs = order.Exists(c => c.side != 0);
            for (int i = 0; i < cars; i++)
            {
                var c = order[i];
                float y = y0 - Cap - i * rh, x = left + 8f, w = lw - 16f;
                LifeHomeScreen.SheetKit.Round(page, "Row_" + i, x, y, w, rh - 4f, c.you ? His : new Color(0.145f, 0.145f, 0.155f, 1f), 7f);
                Color ink = c.outOf ? new Color(0.62f, 0.62f, 0.64f, 1f) : Color.white;
                float rowH = rh - 4f, nx = x + 46f, nw = w - 46f - 14f;
                Line(c.place, 26, x + 4f, y, 38f, rowH, c.you ? MenuKit.Accent : i == 0 && !c.outOf ? MenuKit.Accent : Silver, TextAnchor.MiddleCenter);
                if (two)
                {
                    float h = (rowH - 4f) * 0.5f, pw = clubs ? 100f : 0f;
                    nw -= pw;
                    float dn = nw - tw - 4f;
                    if (c.side != 0)
                    {
                        Color of = c.side > 0 ? Ours : Theirs;
                        LifeHomeScreen.SheetKit.Round(page, "Side_" + i, x, y, 5f, rowH, of, 2f);
                        float cw = LifeHomeScreen.SheetKit.Wide(c.club, 20, true) + 6f, name = Mathf.Min(LifeHomeScreen.SheetKit.Wide(c.driver, 24, true) + 14f, dn - cw);
                        Line(c.club, 20, nx + name, y - 3f, cw, h, of);
                        dn = name;
                        float px = x + w - 12f - tw - pw;
                        Line(c.points, 30, px, y, 36f, rowH, of, TextAnchor.MiddleRight);
                        Line(c.points == "1" ? "POINT" : "POINTS", 20, px + 41f, y, 48f, rowH, Silver, TextAnchor.MiddleLeft, false);
                    }
                    Line(c.driver, 24, nx, y - 2f, dn, h, ink);
                    Line(LifeHomeScreen.ShortCar(c.car), 20, nx, y - 2f - h, nw - tw - 4f, h, Silver, TextAnchor.MiddleLeft, false);
                    Line(c.time, 24, x + w - 12f - tw, y - 2f, tw, h, ink, TextAnchor.MiddleRight);
                    Line(c.gap, 20, x + w - 12f - tw, y - 2f - h, tw, h, Silver, TextAnchor.MiddleRight, false);
                }
                else
                {
                    float names = nw - tw - gw - 10f, dw = Mathf.Min(names * (clubs ? 0.55f : 0.42f), clubs ? 300f : 230f), dn = dw - 8f;
                    if (c.side != 0)
                    {
                        Color of = c.side > 0 ? Ours : Theirs;
                        LifeHomeScreen.SheetKit.Round(page, "Side_" + i, x, y, 5f, rowH, of, 2f);
                        float cw = LifeHomeScreen.SheetKit.Wide(c.club, 20, true) + 6f, name = Mathf.Min(LifeHomeScreen.SheetKit.Wide(c.driver, 24, true) + 12f, dn - cw);
                        Line(c.club, 20, nx + name, y, cw, rowH, of);
                        dn = name;
                    }
                    Line(c.driver, 24, nx, y, dn, rowH, ink);
                    Line(LifeHomeScreen.ShortCar(c.car), 22, nx + dw, y, names - dw, rowH, Silver, TextAnchor.MiddleLeft, false);
                    Line(c.time, 24, x + w - 12f - gw - 10f - tw, y, tw, rowH, ink, TextAnchor.MiddleRight);
                    if (c.side != 0) Line(c.points + (c.points == "1" ? " POINT" : " POINTS"), 22, x + w - 12f - gw, y, gw, rowH, c.side > 0 ? Ours : Theirs, TextAnchor.MiddleRight);   // (a short screen: the points stand where the gap would)
                    else Line(c.gap, 20, x + w - 12f - gw, y, gw, rowH, Silver, TextAnchor.MiddleRight, false);
                }
            }

            if (money) Right(left + lw + 12f, y0, W - lw - 12f, room, tight);

            // ---- the one way on ----
            string keyName = TouchControls.Showing ? "" : UnityEngine.InputSystem.Gamepad.current != null ? "   A / CROSS" : "   ENTER";
            string says = (!RaceHandoff.FromLifeSim ? "RACE AGAIN" : money ? "GO HOME" : "GO ON") + keyName;
            float bw = Mathf.Min(420f, W * 0.6f);
            var b = MenuKit.Button(page, says, new Vector2(0.5f, 0f), new Vector2(0f, foot), new Vector2(bw, btn), () => pressed = true, 26, MenuKit.Accent);
            b.gameObject.name = "Btn_results_on";
            var rt = (RectTransform)b.transform;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, foot);
            var word = b.GetComponentInChildren<Text>();
            if (word != null) { word.color = new Color(0.08f, 0.07f, 0.05f, 1f); var ol = word.GetComponent<Outline>(); if (ol != null) ol.enabled = false; }
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;   // (the pad's A is RaceManager's: pressed twice it would go twice)
        }

        /// <summary>2. the standing the race counted for; 3. what it paid.</summary>
        void Right(float x, float y, float w, float room, bool tight)
        {
            Text Line(string s, int size, float lx, float ly, float lw, float h, Color ink, TextAnchor a = TextAnchor.MiddleLeft, bool bold = true) => LifeHomeScreen.SheetKit.Line(page, s, size, lx, ly, lw, h, ink, a, bold);
            const float Cap = 34f, M = 14f;
            if (sheet.team.Count > 0)
            {   // a race of two clubs: the score, large, and what became of the road
                float bh = Cap + (tight ? 74f : 92f) + (sheet.note.Length > 0 ? 34f : 8f), mid = x + w * 0.5f, sy = y - Cap - 2f, sz = tight ? 40f : 50f;
                LifeHomeScreen.SheetKit.Round(page, "Stand", x, y, w, bh, Box, 10f);
                Line(sheet.title, 20, x + M, y - 4f, w - 2f * M, Cap - 4f, MenuKit.Accent);
                Line(sheet.us.ToString(), tight ? 40 : 52, x + M, sy, w * 0.5f - M - 18f, sz, Ours, TextAnchor.MiddleCenter);
                Line("-", tight ? 34 : 44, mid - 18f, sy, 36f, sz, Color.white, TextAnchor.MiddleCenter);
                Line(sheet.them.ToString(), tight ? 40 : 52, mid + 18f, sy, w * 0.5f - M - 18f, sz, Theirs, TextAnchor.MiddleCenter);
                Line(sheet.ourName, 22, x + M, sy - sz, w * 0.5f - M - 18f, 28f, Ours, TextAnchor.MiddleCenter);
                Line(sheet.theirName, 22, mid + 18f, sy - sz, w * 0.5f - M - 18f, 28f, Theirs, TextAnchor.MiddleCenter);
                if (sheet.note.Length > 0) Line(sheet.note, 20, x + M, y - bh + 32f, w - 2f * M, 26f, Color.white, TextAnchor.MiddleCenter);
                y -= bh + 12f;
            }
            float ph = tight ? 25f : 30f, bal = tight ? 38f : 46f, payH = Cap + sheet.pay.Count * ph + 10f + bal + 6f;
            float rowH = tight ? 25f : 30f, noteH = sheet.team.Count == 0 && sheet.note.Length > 0 ? 28f : 0f;
            int fit = 0;
            if (sheet.rows.Count > 0 || noteH > 0f)
            {
                fit = Mathf.Clamp(Mathf.FloorToInt((room - payH - 12f - Cap - noteH - 8f) / rowH), 0, sheet.rows.Count);
                float sh = Cap + fit * rowH + noteH + 8f;
                LifeHomeScreen.SheetKit.Round(page, "Stand", x, y, w, sh, Box, 10f);
                Line(sheet.title.Length > 0 ? sheet.title : "THE RUN", 20, x + M, y - 4f, w - 2f * M, Cap - 4f, MenuKit.Accent);
                int you = sheet.rows.FindIndex(r => r.you), from = Mathf.Clamp(you - fit / 2, 0, Mathf.Max(0, sheet.rows.Count - fit));
                for (int i = 0; i < fit; i++)
                {
                    var r = sheet.rows[from + i];
                    float ry = y - Cap - i * rowH, vw = Mathf.Min(w * 0.42f, LifeHomeScreen.SheetKit.Wide(r.value, 20, true) + 8f);
                    if (r.you) LifeHomeScreen.SheetKit.Round(page, "Mine", x + 6f, ry, w - 12f, rowH - 2f, His, 6f);
                    Line(r.place, 20, x + M, ry, 40f, rowH - 2f, r.you ? MenuKit.Accent : Silver);
                    Line(r.name, 20, x + M + 42f, ry, w - 2f * M - 42f - vw - 6f, rowH - 2f, Color.white, TextAnchor.MiddleLeft, r.you);
                    Line(r.value, 20, x + w - M - vw, ry, vw, rowH - 2f, Of(r.sign), TextAnchor.MiddleRight);
                }
                if (noteH > 0f) Line(sheet.note, 20, x + M, y - Cap - fit * rowH - 2f, w - 2f * M, 26f, Color.white);
                y -= sh + 12f;
            }
            LifeHomeScreen.SheetKit.Round(page, "Pay", x, y, w, payH, Box, 10f);
            Line("PAYOUT", 20, x + M, y - 4f, w - 2f * M, Cap - 4f, MenuKit.Accent);
            for (int i = 0; i < sheet.pay.Count; i++)
            {
                var p = sheet.pay[i];
                float py = y - Cap - i * ph, vw = Mathf.Min(w * 0.45f, LifeHomeScreen.SheetKit.Wide(p.value, 22, true) + 8f);
                Line(p.what, 20, x + M, py, w - 2f * M - vw - 6f, ph, Color.white, TextAnchor.MiddleLeft, false);
                Line(p.value, 22, x + w - M - vw, py, vw, ph, Of(p.sign), TextAnchor.MiddleRight);
            }
            float by = y - Cap - sheet.pay.Count * ph - 6f;
            LifeHomeScreen.SheetKit.Round(page, "Rule", x + M, by, w - 2f * M, 2f, new Color(1f, 1f, 1f, 0.16f), 1f);
            Line("NEW BALANCE", 22, x + M, by - 4f, w * 0.5f, bal, Color.white);
            Line(MenuKit.Money(sheet.after), tight ? 28 : 32, x + w * 0.5f, by - 4f, w * 0.5f - M, bal, sheet.after < sheet.before ? MenuKit.Bad : Color.white, TextAnchor.MiddleRight);
        }

        // =================== tools ===================

        List<Came> stagedOrder;
        float stagedLap;

        /// <summary>TOOLS: the page over whatever is there, with this order and this sheet (the editor's pictures).</summary>
        public static RaceResults Staged(List<Came> order, RaceSheet with, bool lap)
        {
            var r = new GameObject("RaceResults").AddComponent<RaceResults>();
            r.stagedOrder = order;
            r.stagedLap = lap ? 97.412f : 0f;
            r.sheet = with;
            r.canvas = MenuKit.Canvas(r.transform, "ResultsCanvas", Layer);
            r.Draw(r.Order());
            return r;
        }
    }
}

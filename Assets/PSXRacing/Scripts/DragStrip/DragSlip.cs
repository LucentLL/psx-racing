using System;
using System.Globalization;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE TIME SLIP (dragtree-1225): the paper from the booth, both lanes side by side, and where to from here. One page, nothing
    /// scrolls; keys, pad and touch by the menu kit as every other page.
    /// </summary>
    public sealed class DragSlip : MonoBehaviour
    {
        /// <summary>A run as it was printed.</summary>
        public sealed class Sheet
        {
            public int lane = 1, mine; public string[] car = { "", "" }; public string[][] row = { new string[Rows.Length], new string[Rows.Length] };
            public string Verdict = "", OneLine = ""; public bool won; public double et = double.NaN, mph = double.NaN, reaction = double.NaN;
        }
        static readonly string[] Rows = { "REACTION", "60 FT", "330 FT", "1/8 MILE", "MPH", "1000 FT", "1/4 MILE", "MPH" };
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        /// <summary>The other lane was empty (DragRun.solo).</summary>
        public const string Nobody = "NOBODY";

        public static Sheet Print(DragClock c, int mine, CarSpec me, CarSpec him, int lane)
        {
            var s = new Sheet { lane = lane, mine = mine };
            string N(double v, string f) => double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString(f, CI);
            for (int i = 0; i < 2; i++)
            {
                var l = c.lane[i]; var spec = i == mine ? me : him; s.car[i] = spec != null && !string.IsNullOrEmpty(spec.name) ? spec.name.ToUpperInvariant() : i == mine ? "YOUR CAR" : "-";
                var r = s.row[i]; r[0] = l.Gone ? N(c.Reaction(i), "0.000") + (l.Red ? " RED" : "") : "-";
                r[1] = N(l.Et(DragClock.B60), "0.000"); r[2] = N(l.Et(DragClock.B330), "0.000"); r[3] = N(l.Et(DragClock.B660), "0.000"); r[4] = N(l.EighthMph, "0.00");
                r[5] = N(l.Et(DragClock.B1000), "0.000"); r[6] = N(l.Et(DragClock.B1320), "0.000"); r[7] = N(l.QuarterMph, "0.00");
            }
            var a = c.lane[mine]; var b = c.lane[1 - mine]; int w = c.Winner; s.won = w == mine; s.et = a.Finished ? a.Et(DragClock.B1320) : double.NaN; s.mph = a.Finished ? a.QuarterMph : double.NaN; s.reaction = a.Gone ? c.Reaction(mine) : double.NaN;
            string mineTime = a.Finished ? N(s.et, "0.000") + " AT " + N(s.mph, "0.0") + " MPH" : null;
            string why = a.Red ? "RED LIGHT" : a.Out ?? (b.Red ? "RED LIGHT IN THE OTHER LANE" : b.Out != null ? (b.Out.StartsWith("CROSSED") ? "THE OTHER CAR LEFT ITS LANE" : "THE OTHER CAR STOPPED") : null);
            if (b.Out == Nobody) { s.won = false; s.Verdict = (mineTime != null ? mineTime + "\n" : "") + "A RUN ALONE, NOBODY IN THE OTHER LANE" + (a.Red ? " - RED LIGHT" : a.Out != null ? " - " + a.Out : ""); s.OneLine = $"{s.car[0]} alone | reaction {s.row[mine][0]} | quarter {s.row[mine][6]} at {s.row[mine][7]}{(a.Red ? ", RED LIGHT" : a.Out != null ? ", " + a.Out : "")}"; return s; }
            string by = a.Finished && b.Finished && why == null ? " BY " + N(c.Margin, "0.000") + " SECONDS" : "";
            string end = w < 0 ? "NO WINNER" : s.won ? "YOU WIN" + by : "YOU LOSE" + by;
            s.Verdict = (mineTime != null ? mineTime + "\n" : "") + end + (why != null ? " - " + why : "");
            s.OneLine = $"{s.car[0]} | {s.car[1]} | reaction {s.row[0][0]} | {s.row[1][0]} | 60 ft {s.row[0][1]} | {s.row[1][1]} | quarter {s.row[0][6]} at {s.row[0][7]} | {s.row[1][6]} at {s.row[1][7]} | player in the {(mine == 0 ? "left" : "right")}: {end}{(why != null ? ", " + why : "")}";
            return s;
        }

        // ---- the page -------------------------------------------------------------------------------------------------------
        public Action onClosed, again, toLine, toPits;
        /// <summary>He came by the menu: LEAVE ends the drive. null = he drove here, and drives on.</summary>
        public Action leave;
        /// <summary>Opened from the ladder of an event: back to it is the only way from here.</summary>
        public Action back;
        public bool IsOpen { get; private set; }
        Canvas canvas;
        static readonly Color Paper = new Color(0.93f, 0.92f, 0.86f, 1f), Ink = new Color(0.13f, 0.13f, 0.16f), Pale = new Color(0.42f, 0.42f, 0.44f), RedInk = new Color(0.70f, 0.10f, 0.08f);

        public void Open(Sheet s)
        {
            if (IsOpen || s == null) return;
            IsOpen = true; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "DragSlipCanvas", 140);
            MenuKit.Panel(canvas.transform, "Backdrop", new Color(0.05f, 0.05f, 0.05f, 0.72f));
            float wide = Mathf.Min(760f, MenuKit.HalfWidth * 2f - 60f);
            var sheet = MenuKit.Rect(canvas.transform, "Slip", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(wide, 500f), Paper);
            var top = new Vector2(0.5f, 1f); float y = -30f, col = wide * 0.36f, c0 = -wide * 0.5f + wide * 0.28f + col * 0.5f, c1 = c0 + col;
            MenuKit.Label(sheet, DragRun.Place, 28, top, new Vector2(0f, y), TextAnchor.MiddleCenter, Ink, wide - 40f, 36f, true); y -= 34f;
            MenuKit.Label(sheet, "QUARTER MILE", 20, top, new Vector2(0f, y), TextAnchor.MiddleCenter, Pale, wide - 40f, 26f); y -= 40f;
            for (int i = 0; i < 2; i++)
                MenuKit.Label(sheet, (i == 0 ? "LEFT" : "RIGHT") + (i == s.mine ? " - YOU" : ""), 22, top, new Vector2(i == 0 ? c0 : c1, y), TextAnchor.MiddleCenter, Ink, col - 12f, 28f, true);
            y -= 28f;
            // (a long name goes on a second line, it is never cut)
            float names = 0f; for (int i = 0; i < 2; i++) { MenuKit.Para(sheet, s.car[i], 19, top, new Vector2(i == 0 ? c0 : c1, y + 3f), out float nh, TextAnchor.UpperCenter, Pale, col - 12f); names = Mathf.Max(names, nh); }
            y -= Mathf.Max(34f, names + 14f);
            for (int k = 0; k < Rows.Length; k++)
            {
                bool big = k == 6;
                MenuKit.Label(sheet, Rows[k], 20, top, new Vector2(-wide * 0.5f + wide * 0.15f, y), TextAnchor.MiddleLeft, Pale, wide * 0.24f, 28f);
                for (int i = 0; i < 2; i++) MenuKit.Label(sheet, s.row[i][k], big ? 26 : 22, top, new Vector2(i == 0 ? c0 : c1, y), TextAnchor.MiddleCenter, s.row[i][k].EndsWith("RED") ? RedInk : Ink, col - 12f, 30f, big);
                y -= big ? 34f : 30f;
            }
            y -= 4f; string verdict = s.Verdict; int cut = verdict.IndexOf('\n'); if (cut >= 0) verdict = verdict.Substring(cut + 1);
            MenuKit.Para(sheet, verdict, 24, top, new Vector2(0f, y), out float vh, TextAnchor.UpperCenter, s.won ? new Color(0.06f, 0.36f, 0.14f) : Ink, wide - 40f, true);
            // (the paper ends where the print ends; it and the buttons under it share the screen's height: on a phone the paper is a little smaller)
            float tall = -y + vh + 24f, high = MenuKit.DesignHeight, k0 = Mathf.Min(1f, (high - 56f - 40f) / tall), gap = Mathf.Max(12f, (high - tall * k0 - 56f - 14f) * 0.5f);
            sheet.sizeDelta = new Vector2(wide, tall); sheet.anchoredPosition = new Vector2(0f, high * 0.5f - gap - tall * k0 * 0.5f); sheet.localScale = new Vector3(k0, k0, 1f);
            foreach (var o in sheet.GetComponentsInChildren<UnityEngine.UI.Outline>(true)) o.enabled = false;   // (print on paper has no dark edge)
            float bw = Mathf.Min(230f, (MenuKit.HalfWidth * 2f - 60f) / 4f - 10f), bx = bw + 10f; var bottom = new Vector2(0.5f, 0.5f); float by = high * 0.5f - gap - tall * k0 - 14f - 28f;
            if (back != null) MenuKit.Button(canvas.transform, "BACK TO THE LADDER", bottom, new Vector2(0f, by), new Vector2(Mathf.Min(340f, bw * 2f), 56f), () => Leave(back), 21, new Color(0.20f, 0.30f, 0.24f, 1f));
            else {
            MenuKit.Button(canvas.transform, "RUN AGAIN", bottom, new Vector2(-1.5f * bx, by), new Vector2(bw, 56f), () => Leave(again), 21, new Color(0.20f, 0.30f, 0.24f, 1f));
            MenuKit.Button(canvas.transform, "BACK IN LINE", bottom, new Vector2(-0.5f * bx, by), new Vector2(bw, 56f), () => Leave(toLine), 21);
            MenuKit.Button(canvas.transform, "PITS", bottom, new Vector2(0.5f * bx, by), new Vector2(bw, 56f), () => Leave(toPits), 21);
            MenuKit.Button(canvas.transform, leave != null ? "LEAVE" : "DRIVE ON", bottom, new Vector2(1.5f * bx, by), new Vector2(bw, 56f), () => Leave(leave), 21); }
            var rows = MenuNav.Collect(canvas.transform as RectTransform); MenuNav.Row(rows);
            if (rows.Count > 0) { MenuNav.Select(rows[0]); MenuNav.Watch(gameObject, rows[0]); }
        }
        void Leave(Action then)
        {
            if (!IsOpen) return; IsOpen = false; if (canvas != null) Destroy(canvas.gameObject); canvas = null; onClosed?.Invoke(); then?.Invoke();
        }
        public void ToolClose() => Leave(null);
        void Update()
        {
            if (!IsOpen) return; var kb = UnityEngine.InputSystem.Keyboard.current; var pad = UnityEngine.InputSystem.Gamepad.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame || pad != null && pad.buttonEast.wasPressedThisFrame) Leave(back);
        }
        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
    }
}

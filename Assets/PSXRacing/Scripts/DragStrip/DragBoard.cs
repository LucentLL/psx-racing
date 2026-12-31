using System;
using System.Globalization;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE LADDER SHEET of a drag event (dragevent-1230): the paper on the tower's window with the eight names, who has beaten whom in what time, and whom he
    /// meets next. It comes up when he arrives and after each of his runs. One page, nothing scrolls; keys, pad and touch by the menu kit as the time slip.
    /// </summary>
    public sealed partial class DragBoard : MonoBehaviour
    {
        public Action onClosed, next, slip, home, stay;
        public bool IsOpen { get; private set; }
        Canvas canvas;
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static readonly Color Paper = new Color(0.93f, 0.92f, 0.86f, 1f), Ink = new Color(0.13f, 0.13f, 0.16f), Pale = new Color(0.40f, 0.40f, 0.42f), RedInk = new Color(0.70f, 0.10f, 0.08f), GreenInk = new Color(0.06f, 0.36f, 0.14f),
                              Mark = new Color(0.98f, 0.80f, 0.30f, 1f), Rule = new Color(0.55f, 0.54f, 0.50f, 1f);

        public void Open(DragMeet m)
        {
            if (IsOpen || m == null) return;
            IsOpen = true; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; MenuKit.EnsureEventSystem();
            Show(m);
        }
        /// <summary>The page, fresh; the cursor on what leads on.</summary>
        void Show(DragMeet m)
        {
            if (canvas != null) { canvas.gameObject.SetActive(false); Destroy(canvas.gameObject); }
            canvas = MenuKit.Canvas(transform, "DragBoardCanvas", 140); if (m is DragNight n) DrawNight(canvas, n, this, home != null); else Draw(canvas, m, this, home != null);
            var rows = MenuNav.Collect(canvas.transform as RectTransform); if (m is DragNight) MenuNav.Grid(rows); else MenuNav.Row(rows); if (rows.Count == 0) return;
            var first = rows.Find(x => x.name.StartsWith("Btn_RUN") || x.name == "Btn_OK") ?? rows[rows.Count > 3 ? rows.Count - 3 : 0]; MenuNav.Select(first); MenuNav.Watch(gameObject, first);
        }

        /// <summary>The page itself; the picture tools draw it without a strip.</summary>
        public static void Draw(Canvas canvas, DragMeet m, DragBoard on, bool visit)
        {
            const float Bh = 56f; float high = MenuKit.DesignHeight, room = MenuKit.HalfWidth * 2f, wide = Mathf.Min(1180f, room - 40f), tall = high - Bh - 44f; var top = new Vector2(0.5f, 1f);
            MenuKit.Panel(canvas.transform, "Backdrop", new Color(0.05f, 0.05f, 0.05f, 0.80f));
            var sheet = MenuKit.Rect(canvas.transform, "Ladder", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, (Bh + 16f) * 0.5f), new Vector2(wide, tall), Paper);
            float x0 = -wide * 0.5f + 18f, w = wide - 36f;
            void T(string s, int size, float x, float y, float tw, float th, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false) => Print(sheet, s, size, x, y, tw, th, c, a, bold);
            void Bar(string name, float x, float y, float bw, float bh, Color c) => MenuKit.Rect(sheet, name, top, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(bw, bh), c);
            var l = m.ladder; bool live = m.Live; int place = Events.PlaceOf(m.entry, 0), shown = live ? m.Round : place == 1 ? DragLadder.Rounds : Mathf.Min(DragLadder.Rounds, m.Round + 1);

            // the head: the event, and what is next for him, or what it came to
            T(m.ev.name, 30, x0, -8f, w * 0.52f, 36f, Ink, bold: true);
            T(DragRun.Place + "  -  QUARTER MILE, FIRST TO THE LINE", 20, x0, -44f, w * 0.60f, 24f, Pale);
            string head = live ? m.RoundName + (m.Next != null ? ": YOU AGAINST " + m.Next.name : "") : m.PlaceName, under = live ? "WINNER " + MenuKit.Money(m.ev.prizes[0]) : m.Prize > 0 ? MenuKit.Money(m.Prize) + " PRIZE" : "NO PRIZE";
            T(head, 26, x0 + w * 0.46f, -8f, w * 0.54f, 36f, live ? Ink : place == 1 ? GreenInk : Ink, TextAnchor.MiddleRight, true);
            T(under, 20, x0 + w * 0.62f, -44f, w * 0.38f, 24f, Pale, TextAnchor.MiddleRight);
            Bar("HeadRule", x0, -72f, w, 2f, Ink);

            // the four columns: eight, four, two, one
            float body = tall - 84f - 30f, pitch = body / DragLadder.Cars, y0 = -106f; float[] cx = { x0, x0 + w * 0.40f, x0 + w * 0.62f, x0 + w * 0.82f }, cw = { w * 0.36f, w * 0.18f, w * 0.18f, w * 0.18f }; string[] cap = { "ROUND 1", "SEMIFINAL", "FINAL", "WINNER" };
            for (int c = 0; c < 4; c++) T(cap[c], 18, cx[c], -78f, cw[c], 24f, Pale, bold: true);
            float Mid(int c, int i) => y0 - (i + 0.5f) * (1 << c) * pitch;
            string Time(float et, bool red) => red ? "RED" : et > 0f ? et.ToString("0.00", CI) : "";
            for (int c = 0; c < 4; c++) for (int i = 0; i < DragLadder.Cars >> c; i++)
            {
                DragLadder.Racer r; string et = ""; bool red = false, lost = false;
                if (c < 3) { var p = l.round[c][i / 2]; bool a = (i & 1) == 0; r = p != null && c <= shown ? a ? p.a : p.b : null; if (r != null && c < shown) { red = a ? p.redA : p.redB; et = Time(a ? p.etA : p.etB, red); lost = p.won >= 0 && p.Winner != r; } }
                else r = shown >= DragLadder.Rounds ? l.Champion : null;
                float y = Mid(c, i), h = c == 0 ? Mathf.Min(pitch - 4f, 54f) : 34f, x = cx[c], tw = cw[c];
                if (r != null && r.you) Bar("Mine", x - 6f, y + h * 0.5f, tw + 8f, h, Mark);
                Bar("Line", x - 6f, y - (c == 0 ? h * 0.5f : 17f), tw + 8f, 2f, Rule);
                if (r != null)
                {
                    var ink = lost ? Pale : Ink; float etW = et.Length > 0 ? 70f : 0f; bool two = c == 0 && h >= 46f; string who = c == 0 ? r.seed + "  " + r.name : r.name; bool car = c == 0 && !two;
                    float ly = two ? y + h * 0.5f - 1f : y + 14f; T(who, 22, x, ly, car ? 122f : tw - etW, 26f, ink, bold: !lost || r.you);
                    if (etW > 0f) T(et, 20, x + tw - etW, ly, etW, 26f, red ? RedInk : ink, TextAnchor.MiddleRight);
                    if (two && r.spec != null) T(r.spec.name.ToUpperInvariant(), 18, x + 26f, ly - 25f, tw - 26f, 22f, Pale);
                    else if (c == 0 && r.spec != null) T(LifeHomeScreen.ShortCar(r.spec.name).ToUpperInvariant(), 18, x + 128f, ly, tw - etW - 134f, 26f, Pale);
                }
                // the bracket to the next column
                if (c < 3 && (i & 1) == 0)
                {
                    float ex = x + tw + 2f, gap = cx[c + 1] - 6f - ex, ya = y - (c == 0 ? h * 0.5f : 17f), yb = Mid(c, i + 1) - (c == 0 ? h * 0.5f : 17f), ym = Mid(c + 1, i / 2) - 17f, half = gap * 0.5f;
                    Bar("Tie", ex, ya, half, 2f, Rule); Bar("Tie", ex, yb, half, 2f, Rule); Bar("Tie", ex + half - 2f, ya, 2f, ya - yb + 2f, Rule); Bar("Tie", ex + half, ym, gap - half, 2f, Rule);
                }
            }
            foreach (var o in sheet.GetComponentsInChildren<UnityEngine.UI.Outline>(true)) o.enabled = false;   // (print on paper has no dark edge)

            // where to from here
            var acts = new System.Collections.Generic.List<(string, Action, Color?)>(); var gold = new Color(0.20f, 0.30f, 0.24f, 1f); string leave = visit ? "GO HOME" : "DRIVE ON"; Action go = visit ? on?.home : null;
            if (live) { acts.Add((m.swap || on == null || on.next != null ? "RUN " + (m.Round == 0 ? "ROUND 1" : "THE " + m.RoundName) : "OK", on?.next, gold)); if (on == null || on.slip != null) acts.Add(("TIME SLIP", on?.slip, null)); acts.Add((leave, go, null)); }
            else { acts.Add((leave, go, gold)); if (on == null || on.slip != null) acts.Add(("TIME SLIP", on?.slip, null)); acts.Add(("STAY AND RUN", on?.stay, null)); }
            Row(canvas, on, acts, room, high, Bh);
        }
        static void Row(Canvas canvas, DragBoard on, System.Collections.Generic.List<(string, Action, Color?)> acts, float room, float high, float Bh)
        {
            float bw = Mathf.Min(300f, (room - 60f) / acts.Count - 10f), by = -high * 0.5f + 12f + Bh * 0.5f;
            for (int i = 0; i < acts.Count; i++) { var a = acts[i]; MenuKit.Button(canvas.transform, a.Item1, new Vector2(0.5f, 0.5f), new Vector2((i - (acts.Count - 1) * 0.5f) * (bw + 10f), by), new Vector2(bw, Bh), () => on?.Leave(a.Item2), 21, a.Item3); }
        }
        /// <summary>A line of print on the paper: set narrower when it is too long, never cut.</summary>
        static void Print(Transform on, string s, int size, float x, float y, float tw, float th, Color c, TextAnchor a, bool bold)
        {
            var t = MenuKit.Label(on, s, size, new Vector2(0.5f, 1f), new Vector2(a == TextAnchor.MiddleRight ? x + tw : a == TextAnchor.MiddleCenter ? x + tw * 0.5f : x, y), a, c, tw, th, bold); float need = t.preferredWidth; t.raycastTarget = false;
            if (need > tw) { t.rectTransform.sizeDelta = new Vector2(need, th); t.rectTransform.localScale = new Vector3(tw / need, 1f, 1f); }
        }
        void Leave(Action then) { if (!IsOpen) return; IsOpen = false; if (canvas != null) Destroy(canvas.gameObject); canvas = null; onClosed?.Invoke(); then?.Invoke(); }
        public void ToolClose() => Leave(null);
        /// <summary>For the tools: the first button.</summary>
        public void ToolNext() => Leave(next);
        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
    }
}

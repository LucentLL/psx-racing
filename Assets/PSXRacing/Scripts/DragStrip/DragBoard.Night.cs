using System;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CLUB'S SHEET at the strip (dragnight-1230). An ordinary week: the ten of the board, each a button until he has run him; pressing one makes him the
    /// next. A match week: the five pairs with what they ran, the score between them, his own last.
    /// </summary>
    public sealed partial class DragBoard
    {
        static void DrawNight(Canvas canvas, DragNight m, DragBoard on, bool visit)
        {
            const float Bh = 56f; float high = MenuKit.DesignHeight, room = MenuKit.HalfWidth * 2f, wide = Mathf.Min(1180f, room - 40f), tall = high - Bh - 44f; var top = new Vector2(0.5f, 1f); var s = m.s; var c = m.club; var n = m.night;
            MenuKit.Panel(canvas.transform, "Backdrop", new Color(0.05f, 0.05f, 0.05f, 0.80f));
            var sheet = MenuKit.Rect(canvas.transform, "ClubSheet", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, (Bh + 16f) * 0.5f), new Vector2(wide, tall), Paper); float x0 = -wide * 0.5f + 18f, w = wide - 36f; bool live = m.Live;
            void T(string t, int size, float x, float y, float tw, float th, Color ink, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false) => Print(sheet, t, size, x, y, tw, th, ink, a, bold);
            void Bar(string name, float x, float y, float bw, float bh, Color ink) => MenuKit.Rect(sheet, name, top, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(bw, bh), ink);

            // the head: the club, and how it stands for him
            T(c.name + (n.match ? " MATCH" : " AT THE STRIP"), 30, x0, -8f, w * 0.45f, 36f, Ink, bold: true);
            T(DragRun.Place + (n.match ? "  -  FIVE PAIRS, THREE TAKE THE MATCH" : "  -  PICK WHOM YOU RUN, THREE RUNS"), 20, x0, -44f, w * 0.60f, 24f, Pale);
            string purse = MenuKit.Money(Clubs.PurseFor(c, n.day)), head, under; int wins = n.won.FindAll(x => x).Count;
            if (n.match) { var at = Clubs.MatchStands(m.pairs); head = c.shortName + "  " + at.us + " - " + at.them + "  " + Clubs.FixtureOpponent(c, n.day).shortName; under = live ? "YOUR PAIR IS THE LAST: " + purse + " IF YOU WIN IT" : n.money > 0 ? MenuKit.Money(n.money) + " FOR YOUR PAIR" : "YOUR PAIR IS LOST"; }
            else { head = live ? m.RoundName + ": YOU AGAINST " + m.Next.name : wins + " OF " + n.who.Count + " WON"; under = n.money > 0 ? MenuKit.Money(n.money) + " WON" : live ? purse + " FOR THE PLACE ABOVE YOU" : "NO PURSE"; }
            T(head, 26, x0 + w * 0.48f, -8f, w * 0.52f, 36f, Ink, TextAnchor.MiddleRight, true); T(under, 20, x0 + w * 0.62f, -44f, w * 0.38f, 24f, Pale, TextAnchor.MiddleRight); Bar("HeadRule", x0, -72f, w, 2f, Ink);
            float body = tall - 84f - 12f, y0 = -84f; string Sec(float et) => et > 0f ? et.ToString("0.00", CI) : "";
            string Car(CarSpec spec) => spec == null ? "" : LifeHomeScreen.ShortCar(spec.name).ToUpperInvariant();

            if (n.match)
            {
                float pitch = body / m.pairs.Count, side = w * 0.5f - 60f;
                for (int i = 0; i < m.pairs.Count; i++)
                {
                    var p = m.pairs[i]; float y = y0 - i * pitch, h = Mathf.Min(pitch - 8f, 84f), mid = y - (pitch - h) * 0.5f; bool his = p.a.you, run = p.won >= 0; if (his) Bar("Mine", x0 - 6f, mid, w + 12f, h, Mark);
                    float l1 = mid - (h - 58f) * 0.5f; Color a = run && p.won != 0 ? Pale : Ink, b = run && p.won != 1 ? Pale : Ink;
                    T(p.a.name, 24, x0, l1, side - 90f, 32f, a, TextAnchor.MiddleLeft, p.won != 1); T(Car(p.a.spec), 18, x0, l1 - 30f, side - 90f, 26f, Pale); T(p.redA ? "RED" : run ? Sec(p.etA) : "", 24, x0 + side - 86f, l1 - 14f, 86f, 32f, p.redA ? RedInk : a, TextAnchor.MiddleRight);
                    float rx = x0 + w - side; T(p.b.name, 24, rx + 90f, l1, side - 90f, 32f, b, TextAnchor.MiddleRight, p.won != 0); T(Car(p.b.spec), 18, rx + 90f, l1 - 30f, side - 90f, 26f, Pale, TextAnchor.MiddleRight); T(p.redB ? "RED" : run ? Sec(p.etB) : "", 24, rx, l1 - 14f, 86f, 32f, p.redB ? RedInk : b);
                    T(run ? p.won == 0 ? "1 - 0" : "0 - 1" : "NEXT", 24, x0 + side + 6f, l1 - 14f, w - 2f * side - 12f, 32f, run ? p.won == 0 ? GreenInk : RedInk : Ink, TextAnchor.MiddleCenter, true);
                    if (i > 0) Bar("Line", x0, y + 1f, w, 2f, Rule);
                }
            }
            else
            {
                var board = Clubs.Board(s, c); int half = Mathf.CeilToInt(board.Count / 2f), me = Clubs.PlayerRank(s, c); float cw = (w - 24f) * 0.5f, pitch = body / half, h = Mathf.Min(pitch - 8f, 92f); string target = live && !n.paid ? Clubs.Target(s, c) : null;
                for (int i = 0; i < board.Count; i++)
                {
                    var e = board[i]; bool you = e.IsPlayer, next = live && !you && e.alias == n.pick, can = Clubs.CanPick(s, c, n, e.alias); int ran = n.who.IndexOf(e.alias); float x = x0 + i / half * (cw + 24f), y = y0 - i % half * pitch; string alias = e.alias;
                    var bg = you || next ? Mark : can ? new Color(0.86f, 0.85f, 0.77f, 1f) : Paper; Transform cell; if (can) cell = MenuKit.Button(sheet, "", top, new Vector2(x + cw * 0.5f, y), new Vector2(cw, h), () => on?.Pick(m, alias), 20, bg).transform; else cell = MenuKit.Rect(sheet, "Member", top, top, new Vector2(x + cw * 0.5f, y), new Vector2(cw, h), bg);
                    if (can) cell.name = "Btn_PICK_" + alias; float lx = -cw * 0.5f + 12f, l1 = -(h - 56f) * 0.5f; Color ink = ran >= 0 ? Pale : Ink;
                    void P(string t, int size, float px, float py, float tw, Color k, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false) => Print(cell, t, size, px, py, tw, 28f, k, a, bold);
                    P("#" + (i + 1) + "  " + (you ? "YOU" : alias), 22, lx, l1, cw * 0.42f, ink, bold: true); P(Car(you ? CarCatalog.Get(s.ActiveCar) : Clubs.MemberCar(c, alias)), 18, lx, l1 - 28f, cw * 0.58f, Pale);
                    string state = you ? "" : ran >= 0 ? n.won[ran] ? "BEATEN" : "LOST TO" : next ? "RUNS YOU NEXT" : alias == target ? "FOR " + (me == 1 ? "YOUR PLACE" : "THE PLACE") : ""; P(state, 18, 0f, l1, cw * 0.5f - 12f, ran >= 0 ? n.won[ran] ? GreenInk : RedInk : Ink, TextAnchor.MiddleRight, true);
                    P(ran >= 0 ? Sec(n.et[ran]) + (n.et[ran] > 0f && n.his[ran] > 0f ? " / " : "") + Sec(n.his[ran]) : e.wins + " WON, " + e.losses + " LOST", 18, cw * 0.14f, l1 - 28f, cw * 0.36f - 12f, Pale, TextAnchor.MiddleRight);
                }
            }
            foreach (var o in sheet.GetComponentsInChildren<UnityEngine.UI.Outline>(true)) o.enabled = false;

            var acts = new System.Collections.Generic.List<(string, Action, Color?)>(); var gold = new Color(0.20f, 0.30f, 0.24f, 1f); string leave = visit ? "GO HOME" : "DRIVE ON"; Action go = visit ? on?.home : null;
            if (live) acts.Add((n.match ? "RUN YOUR PAIR" : "RUN AGAINST " + m.Next.name, on?.next, gold)); else acts.Add((leave, go, gold)); if (on == null || on.slip != null) acts.Add(("TIME SLIP", on?.slip, null)); acts.Add(live ? (leave, go, null) : ("STAY AND RUN", on?.stay, null));
            Row(canvas, on, acts, room, high, Bh);
        }
        void Pick(DragNight m, string alias) { if (!IsOpen) return; m.Pick(alias); Show(m); }
        /// <summary>For the tools: a member's button.</summary>
        public void ToolPick(DragNight m, string alias) => Pick(m, alias);
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: EVERY EVENT ON ONE SCREEN. The board showed two of ten events at a time in the owner's window
    /// (MORE EVENTS 1 / 5) and the list at home was four pages. When the large cards do not all fit, the grid takes smaller
    /// ones: three or four across, the same badge, chips, race marks and state on each. If even those do not fit, the large
    /// cards and MORE EVENTS stay.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>One event as a small card: badge, name and state beside it, the entry's chips and the race marks under them. Returns the height it needs.</summary>
        float EvSmallCard(EventDef ev, float left, float top, float w, float h, string name, UnityEngine.Events.UnityAction act, bool draw)
        {
            const float Mark = 22f, Pad = 8f;
            float Badge = CdTight ? 46f : 50f;
            // (the rep it needs is no chip here: one the player has is no news, and one he has not is in the state line)
            var chips = EvEntryChips(ev, false);
            chips.RemoveAll(c => c.bg == ChipRep);
            float full = w - 2f * Pad, marks = ev.races.Length * (Mark + 3f) + 4f;
            int rows = EvChipFlow(null, chips, 0f, 0f, full, full - marks);
            float need = 5f + Badge + 5f + rows * 30f - 4f + 6f;
            if (!draw) return need;
            var b = EvButton(name, left, top, w, h, 10f, EvCardBg, act);
            var p = b.transform;
            float l = -w * 0.5f, slack = Mathf.Min((h - need) * 0.5f, 10f), cy = -5f - slack;
            EvBadge(p, ev, l + Pad, cy, Badge, tag: false);
            float tx = l + Pad + Badge + 10f, tw = w - 2f * Pad - Badge - 10f;
            EvLine(ev.name, 26, tx, cy + 1f, tw, 30f, Color.white, TextAnchor.MiddleLeft, true, p);
            // (short: the page has the whole line; amber = open, green = signed up, red = shut and why)
            string state = EvStateLine(ev, out Color ink).Replace("OPEN  ·  RUNS ", "").Replace("CLOSED  ·  ", "").Replace("  ·  NEXT ", ": ");
            int have = state.IndexOf(" - YOU HAVE ");
            if (have > 0) state = state.Substring(0, have);
            EvLine(state, 20, tx, cy - 27f, tw, 24f, ink, TextAnchor.MiddleLeft, true, p, 0.86f);
            float chipTop = -h + slack + 6f + rows * 30f - 4f;
            EvRound(p, "EvBar", l + 4f, chipTop + 4f, w - 8f, rows * 30f + 4f, EvPill, 9f);
            EvChipFlow(p, chips, l + Pad, chipTop, full, full - marks);
            for (int r = 0; r < ev.races.Length; r++)
                EvMark(p, ev, r, l + w - Pad - (ev.races.Length - r) * (Mark + 3f) + 3f, chipTop - 2f, Mark);
            return need;
        }

        /// <summary>One event as a two-line row where there is little height: name and date over the chips and the race marks.</summary>
        void EvRowCard(EventDef ev, float left, float top, float w, float h, string name, UnityEngine.Events.UnityAction act)
        {
            const float Badge = 46f, Mark = 18f;
            var b = EvButton(name, left, top, w, h, 10f, EvCardBg, act);
            var p = b.transform;
            float l = -w * 0.5f, cy = -(h - 60f) * 0.5f, tx = l + 8f + Badge + 9f, right = l + w - 9f;
            EvBadge(p, ev, l + 8f, -(h - Badge) * 0.5f, Badge, tag: false);
            var e = Events.ActiveEntry(S, ev);
            string full = EvStateLine(ev, out Color ink), when;
            int r = e != null ? Events.NextPending(e, ev) : 0;
            if (e != null) when = "IN: " + (r >= 0 ? EvShortDate(Events.WhenLine(ev, e.edition, r)) : "DONE");
            else if (full.StartsWith("CLOSED")) when = RepShort(ev) ?? "CLOSED";
            else when = EvShortDate(Events.WhenLine(ev, Events.ShownEdition(S, ev), 0));
            float dw = Mathf.Ceil(EvTextW(when, 20, true) * EvSq) + 6f;
            EvLine(when, 20, right - dw, cy - 1f, dw, 28f, ink, TextAnchor.MiddleRight, true, p, EvSq);
            EvLine(ev.name, 24, tx, cy - 1f, right - dw - 10f - tx, 28f, Color.white, TextAnchor.MiddleLeft, true, p);
            float marks = ev.races.Length * (Mark + 2f) + 4f, room = right - tx - marks;
            EvRound(p, "EvBar", tx - 5f, cy - 28f, right - tx + 9f, 30f, EvPill, 8f);
            var chips = EvEntryChips(ev, false);
            chips.RemoveAll(c => c.bg == ChipRep);
            // (the club of a street event is on its page when the chips are too many for one line)
            while (chips.Count > 2 && EvChipsW(chips) > room) chips.RemoveAt(chips.Count - 1);
            EvChipFlow(p, chips, tx, cy - 30f, 10000f, 10000f);
            for (int i = 0; i < ev.races.Length; i++)
                EvMark(p, ev, i, right - (ev.races.Length - i) * (Mark + 2f) + 4f, cy - 34f, Mark);
        }

        /// <summary>"SAT 30 JAN · MORNING" as "SAT 30 JAN".</summary>
        static string EvShortDate(string when)
        {
            int cut = when.IndexOf('·');
            return cut > 0 ? when.Substring(0, cut).Trim() : when;
        }

        string RepShort(EventDef ev) => (ev.street ? S.streetRep : S.racingRep) < ev.repNeed ? "NEEDS REP " + ev.repNeed : null;

        /// <summary>All of them at once in small cards, if they fit above the floor; false = nothing drawn.</summary>
        bool EvSmallGrid(List<EventDef> evs, float px, ref float y, float pw, float floor, string namePrefix, System.Action<string> open)
        {
            const float G = 10f;
            if (!HomeMenu.On || evs.Count == 0) return false;
            for (int cols = 2; cols <= 5; cols++)
            {
                float w = (pw - (cols - 1) * G) / cols;
                if (w < 262f) break;
                int rows = Mathf.CeilToInt(evs.Count / (float)cols);
                float h = (y - floor + G) / rows - G, need = 0f;
                foreach (var ev in evs) need = Mathf.Max(need, EvSmallCard(ev, 0f, 0f, w, 0f, "", null, false));
                if (h < need) continue;
                h = Mathf.Min(h, need + 24f);
                for (int i = 0; i < evs.Count; i++)
                {
                    string id = evs[i].id;
                    EvSmallCard(evs[i], px + (i % cols) * (w + G), y - (i / cols) * (h + G), w, h, namePrefix + id, () => open(id), true);
                }
                y -= rows * (h + G);
                return true;
            }
            const float R = 7f;
            for (int cols = 2; cols <= 3; cols++)
            {
                float w = (pw - (cols - 1) * R) / cols;
                if (w < 340f) break;
                int rows = Mathf.CeilToInt(evs.Count / (float)cols);
                float h = Mathf.Min((y - floor + R) / rows - R, 78f);
                if (h < 60f) continue;
                for (int i = 0; i < evs.Count; i++)
                {
                    string id = evs[i].id;
                    EvRowCard(evs[i], px + (i % cols) * (w + R), y - (i / cols) * (h + R), w, h, namePrefix + id, () => open(id));
                }
                y -= rows * (h + R);
                return true;
            }
            return false;
        }

        /// <summary>Too little height even for all the rows (a phone's computer): as many rows as fit, MORE EVENTS turns to the rest.</summary>
        bool EvRowPages(List<EventDef> evs, float px, ref float y, float pw, float floor, string namePrefix, System.Action<string> open, float moreTop)
        {
            const float R = 7f;
            int cols = (pw - 2f * R) / 3f >= 340f ? 3 : 2;
            if (!HomeMenu.On || float.IsNaN(moreTop) || evs.Count == 0) return false;
            float w = (pw - (cols - 1) * R) / cols;
            int rows = Mathf.FloorToInt((y - floor + R) / (62f + R)), per = rows * cols;
            if (rows < 1 || w < 340f) return false;
            int pages = Mathf.CeilToInt(evs.Count / (float)per);
            evCardPage = ((evCardPage % pages) + pages) % pages;
            float h = Mathf.Min((y - floor + R) / rows - R, 78f);
            for (int k = 0; k < per && evCardPage * per + k < evs.Count; k++)
            {
                var ev = evs[evCardPage * per + k];
                string id = ev.id;
                EvRowCard(ev, px + (k % cols) * (w + R), y - (k / cols) * (h + R), w, h, namePrefix + id, () => open(id));
            }
            y -= rows * (h + R);
            const float mw = 300f, mh = 36f;
            var more = EvButton(namePrefix + "more", px + pw - mw, moreTop, mw, mh, 12f, MenuKit.Accent, () => { evCardPage++; Rebuild(); });
            var ml = more.GetComponentInChildren<UnityEngine.UI.Text>();
            if (ml != null) ml.gameObject.SetActive(false);
            EvLine("MORE EVENTS   " + (evCardPage + 1) + " / " + pages, 22, -mw * 0.5f + 10f, 0f, mw - 20f, mh, EvInk, TextAnchor.MiddleCenter, true, more.transform);
            return true;
        }

        /// <summary>EVENTS at home: the two lists and the results as three tabs on one line, the events under them.</summary>
        void BuildEventListCards()
        {
            const float G = 8f;
            evConfirmWithdraw = false;
            bool named = StripName("EVENTS");
            float y = CdTop, th = CdTight ? 44f : 48f, tw = Mathf.Min(230f, ColW * (DragVisit.InMenu ? 0.15f : 0.2f));
            if (!named) { CdName("EVENTS", ColL, y, ColW); y -= 28f; }
            bool street = evList == "street", results = evList == "results", drags = evList == "drag" && DragVisit.InMenu;
            var news = S.evNews;
            int n = news != null ? news.Count : 0;
            void Tab(int i, string id, string label, bool on)
            {
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + i * (tw + G), tw), y), new Vector2(tw, th),
                    () => { evList = id; Rebuild(); }, 20);
                MenuKit.MarkTab(b, on);
            }
            int tabs = 0; Tab(tabs++, "sanctioned", "SANCTIONED", !street && !results && !drags);
            if (DragVisit.InMenu) Tab(tabs++, "drag", "DRAG STRIP", drags);
            Tab(tabs++, "street", "STREET", street);
            Tab(tabs++, "results", "RESULTS", results);
            float rx = ColL + tabs * (tw + G) + 10f, rw = ColR - rx;
            EvLine("SIGNED UP FOR " + Events.SignedUpCount(S) + "  ·  RACING REP " + LifeRules.RepShown(S.racingRep) + "  ·  STREET REP " + LifeRules.RepShown(S.streetRep), 22,
                rx, y, rw, th * 0.5f, Color.white, TextAnchor.MiddleRight);
            EvLine(results ? "WHAT YOUR ENTRIES CAME TO" : drags ? "THE QUARTER MILE  ·  EIGHT CARS, THE LOSER IS OUT  ·  NO RUNS IN RAIN" : street ? "FRI TO SUN AT NIGHT, IN TRAFFIC  ·  THE POT IS THE BUY-INS" : "SAT AND SUN, ROADS CLOSED, NO TRAFFIC  ·  PLACES 1 TO 6 PAY", 20,
                rx, y - th * 0.5f, rw, th * 0.5f, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
            y -= th + 12f;

            if (results)
            {
                if (n == 0) { CdPanel("NoResults", ColL, y, ColW, 90f); CdPara(null, "Nothing yet. Every race of an event you entered is written up here.", ColL + 20f, y - 28f, ColW - 40f, Color.white, 22); return; }
                int lines = Mathf.Min(n, Mathf.FloorToInt((y - CdFloor - 20f) / 36f));
                CdPanel("Results", ColL, y, ColW, lines * 36f + 20f);
                for (int i = 0; i < lines; i++)
                {
                    if (i > 0) CdRule(ColL + 14f, y - 10f - i * 36f, ColW - 28f);
                    EvLine(news[n - 1 - i], 22, ColL + 20f, y - 10f - i * 36f, ColW - 40f, 36f, i == 0 ? Color.white : EvSilver, TextAnchor.MiddleLeft, false);
                }
                return;
            }

            int hidden = 0;
            var cards = new List<EventDef>();
            foreach (var ev in Events.OfKind(street, drags)) if (Events.Visible(S, ev)) cards.Add(ev); else hidden++;
            string word = !street || hidden == 0 ? null
                : cards.Count == 0 ? "Nobody has told you where they run yet. Street rep " + Events.StreetListRep + " puts you on the lists; car meets and your clubs pass the word on."
                : hidden + " more run that nobody has told you about. Car meets and your clubs pass them on; street rep " + Events.StreetListRep + " puts you on the lists.";
            if (cards.Count == 0)
            {
                CdPanel("NoEvents", ColL, y, ColW, 100f);
                CdPara(null, word ?? "No event is posted.", ColL + 20f, y - 24f, ColW - 40f, Color.white, 22);
                return;
            }
            EvCardGrid(cards, ColL, ref y, ColW, "Btn_EVENT_", id => { evView = id; evFromCalendar = false; evConfirmWithdraw = false; Rebuild(); }, CdFloor + (word != null ? 34f : 0f));
            if (word != null) EvLine(word, 20, ColL + 4f, y - 4f, ColW - 8f, 26f, MenuKit.Accent, TextAnchor.MiddleLeft, false, null, 0.86f);
        }
    }
}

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
            EvBadge(p, ev, l + Pad, cy, Badge);
            float tx = l + Pad + Badge + 10f, tw = w - 2f * Pad - Badge - 10f;
            EvLine(ev.name, 26, tx, cy + 1f, tw, 30f, Color.white, TextAnchor.MiddleLeft, true, p);
            // (short: the page has the whole line; amber = open, green = signed up, red = shut and why)
            string state = EvStateLine(ev, out Color ink).Replace("OPEN  ·  RUNS ", "").Replace("SHUT  ·  ", "").Replace("  ·  NEXT ", ": ");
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

        /// <summary>All of them at once in small cards, if they fit above the floor; false = nothing drawn.</summary>
        bool EvSmallGrid(List<EventDef> evs, float px, ref float y, float pw, float floor, string namePrefix, System.Action<string> open)
        {
            const float G = 10f;
            if (!HomeMenu.On || evs.Count == 0) return false;
            for (int cols = 2; cols <= 5; cols++)
            {
                float w = (pw - (cols - 1) * G) / cols;
                if (w < 262f) return false;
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
            return false;
        }

        /// <summary>EVENTS at home: the two lists and the results as three tabs on one line, the events under them.</summary>
        void BuildEventListCards()
        {
            const float G = 8f;
            evConfirmWithdraw = false;
            bool named = StripName("EVENTS");
            float y = CdTop, th = CdTight ? 44f : 48f, tw = Mathf.Min(230f, ColW * 0.2f);
            if (!named) { CdName("EVENTS", ColL, y, ColW); y -= 28f; }
            bool street = evList == "street", results = evList == "results";
            var news = S.evNews;
            int n = news != null ? news.Count : 0;
            void Tab(int i, string id, string label, bool on)
            {
                var b = MenuKit.Button(body, label, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + i * (tw + G), tw), y), new Vector2(tw, th),
                    () => { evList = id; Rebuild(); }, 20);
                MenuKit.MarkTab(b, on);
            }
            Tab(0, "sanctioned", "SANCTIONED", !street && !results);
            Tab(1, "street", "STREET", street);
            Tab(2, "results", "RESULTS", results);
            float rx = ColL + 3f * (tw + G) + 10f, rw = ColR - rx;
            EvLine("SIGNED UP FOR " + Events.SignedUpCount(S) + "  ·  RACING REP " + Mathf.FloorToInt(S.racingRep) + "  ·  STREET REP " + Mathf.FloorToInt(S.streetRep), 22,
                rx, y, rw, th * 0.5f, Color.white, TextAnchor.MiddleRight);
            EvLine(results ? "WHAT YOUR ENTRIES CAME TO" : street ? "FRI TO SUN AT NIGHT, IN TRAFFIC  ·  THE POT IS THE BUY-INS" : "SAT AND SUN, ROADS CLOSED, NO TRAFFIC  ·  PLACES 1 TO 6 PAY", 20,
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
            foreach (var ev in Events.OfKind(street)) if (Events.Visible(S, ev)) cards.Add(ev); else hidden++;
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

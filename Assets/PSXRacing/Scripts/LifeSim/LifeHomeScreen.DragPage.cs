using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DRAG STRIP ON THE HOME PC (dragvisit-1226; the owner, 2026-12-26: "I didn't see the drag strip in game to race on from
    /// the race track menu. You can also add it to the Charlotte Map"). Its slip in TRACK FILES (the DRAG tab, first row) and its page
    /// behind its mark on the city map. Going there takes this block of the day as any drive does; nothing is won, his best time is kept.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Out to the strip: set down in its line or at its tree, or (route) from home with the way there on the round map.</summary>
        void GoDrag(int seat, bool route)
        {
            if (!DragVisit.InMenu) { Toast("the strip is not in this build"); return; }
            if (S.ActiveCar != null && S.ActiveCar.fuel <= 1f) { Toast("tank is dry — you are not driving anywhere"); return; }
            if (AskTime("THE STRIP", "GO ANYWAY", () => GoDrag(seat, route), "drive")) return;
            int hour = PreRaceHour(); var shut = StripShut(out string next);
            if (shut != DragWeather.Shut.No) { Toast("the strip is closed: " + DragWeather.Word(shut).ToLowerInvariant() + (next != null ? ". next runs " + next.ToLowerInvariant() : "")); return; }   // (12-30: no sanctioned runs in the rain)
            StartFreeRoam(() => { RaceHandoff.TimeOfDayIndex = hour; DragVisit.Ask(seat, route); });
        }

        /// <summary>Does the weather of this block shut the strip, and when are the next runs ("TOMORROW, NOON"; null = none in sight)?</summary>
        DragWeather.Shut StripShut(out string next)
        {
            int hour = PreRaceHour(); var shut = DragWeather.At(S.day, hour); next = shut != DragWeather.Shut.No ? DragWeather.NextWords(S.day, S.slotIndex, hour) : null; return shut;
        }

        /// <summary>The slip of TRACK FILES when the strip is picked: no booking, no purse, two ways in.</summary>
        void StripSlip(TrackCatalog.TrackDef t, float x, float y, float w, float foot)
        {
            float bh = pcCompact ? 40f : 42f, by = foot + bh, half = (w - 5f) * 0.5f, line = Mathf.Min(26f, (y - by - 58f) / 3f);
            void Line(string k, string v)
            {
                float kw = Mathf.Ceil(EvTextW(k, 20, false)) + 4f;
                PcText(k, 20, x + 2f, y, kw, line, PcDim);
                FitNoCut(PcText(v, 20, x + kw + 8f, y, w - kw - 12f, line, PcInk, TextAnchor.MiddleRight, true), w - kw - 12f);
                y -= line;
            }
            FitNoCut(PcText(t.name, 20, x + 2f, y, w - 8f, line, PcAccentInk, bold: true), w - 8f);
            y -= line; var shut = StripShut(out string next); bool closed = shut != DragWeather.Shut.No;
            Line(closed ? "NOW" : "TODAY", closed ? "CLOSED: " + DragWeather.Word(shut) : "TEST AND TUNE");
            if (closed) Line("NEXT RUNS", next ?? "CALL AHEAD"); else Line("YOUR BEST", DragVisit.Best(S) ?? "NO TIME YET");
            y -= 4f;
            var due = LifeRules.BookingAt(S, S.day, S.slotIndex);
            float sh = Mathf.Min(50f, y - by - 5f);
            int hour = PreRaceHour();
            bool more = due == null && TimeOfDay.HoursIn(S.slotIndex).Length > 1;
            PcStepper("Btn_strip_time", TimeOfDay.At(hour).name, TimeOfDay.ClockWords(hour), x, y, half, sh, more ? () => { raceHourPick = TimeOfDay.StepHour(S.slotIndex, hour); Rebuild(); } : null);
            PcStepper("Btn_strip_from_home", "FROM HOME", "DRIVE THERE", x + half + 5f, y, half, sh, due == null && !closed ? () => GoDrag(0, true) : null);
            if (due != null)
            {
                PcButton("A RACE IS IN THIS BLOCK", x, by, w, bh, null).gameObject.name = "Btn_strip_line";
                return;
            }
            if (closed)
            {
                var no = PcButton("NO RUNS: " + DragWeather.Word(shut), x, by, w, bh, null); no.gameObject.name = "Btn_strip_line"; FitNoCut(no.GetComponentInChildren<Text>(), w - 10f);
                return;
            }
            var gold = new Color(1f, 0.86f, 0.30f, 1f);
            var a = PcButton("GET IN LINE", x, by, half, bh, () => GoDrag(DragVisit.InLine, false), 20, gold, PcOnBright);
            a.gameObject.name = "Btn_strip_line";
            var b = PcButton("TO THE TREE", x + half + 5f, by, half, bh, () => GoDrag(DragVisit.AtTree, false), 20, gold, PcOnBright);
            b.gameObject.name = "Btn_strip_tree";
            FitNoCut(a.GetComponentInChildren<Text>(), half - 10f);
            FitNoCut(b.GetComponentInChildren<Text>(), half - 10f);
        }

        /// <summary>Tools only: TRACK FILES, open at the strip.</summary>
        internal void TourStrip() => PcOpenTracks(DragVisit.InMenu ? TrackCatalog.StripIndex : 0);

        /// <summary>The strip's name beside its number on the city map, to the left: the city's edge is on its right.</summary>
        void StripMark(RectTransform sq, Vector2 at, float mark, Place p)
        {
            var shut = StripShut(out string next); bool closed = shut != DragWeather.Shut.No;
            float H = closed ? 50f : 28f; var plate = MenuKit.Rect(sq, "PcMarkerName_" + p.id, new Vector2(0.5f, 0.5f), new Vector2(1f, closed ? 1f : 0.5f), at + new Vector2(-(mark * 0.5f + 4f), closed ? mark * 0.5f : 0f), new Vector2(200f, H), new Color(0.05f, 0.06f, 0.07f, 0.88f));
            var t = MenuKit.Label(plate, p.name + (closed ? ": CLOSED, " + DragWeather.Word(shut) + "\nNEXT RUNS " + (next ?? "WHEN IT IS DRY") : ""), closed ? 18 : 20, new Vector2(0.5f, 0.5f), Vector2.zero, TextAnchor.MiddleCenter, new Color(1f, 0.72f, 0.20f, 1f), 600f, H, bold: true); var ol = t.GetComponent<Outline>(); if (ol != null) ol.enabled = false;
            // (a narrow map, as on a 4:3 screen, has no room for the long line to the left of the mark: three short ones, and smaller letters if even they are too long)
            float room = sq.rect.width * 0.5f + at.x - (mark * 0.5f + 4f) - 4f;
            if (closed && room > 60f && t.preferredWidth + 16f > room) { H = 72f; t.text = p.name + "\nCLOSED, " + DragWeather.Word(shut) + "\nNEXT RUNS " + (next ?? "WHEN IT IS DRY"); }
            while (room > 60f && t.fontSize > 12 && t.preferredWidth + 16f > room) t.fontSize--;
            float w = Mathf.Ceil(t.preferredWidth) + 4f; plate.sizeDelta = new Vector2(w + 12f, H); t.rectTransform.sizeDelta = new Vector2(w, H);
            plate.gameObject.AddComponent<PcClick>().act = () => OpenSite(p);
        }

        /// <summary>Its page on the web, behind its mark on the map.</summary>
        void SiteDragStrip(ref float cy, float px, float pw)
        {
            var shut = StripShut(out string next); bool closed = shut != DragWeather.Shut.No;
            PcPara(closed ? "CLOSED NOW: " + DragWeather.Word(shut) + (next != null ? ". NEXT RUNS: " + next : "") + "." : "TODAY: TEST AND TUNE", 20, px, ref cy, pw, PcAccentInk, bold: true);
            PcPara("Turn off the boulevard at the sign, take the drive past the fence, and get in line by the tower. Warm your tires in the water box, " +
                   "roll into the beams and watch the tree. Your slip is at the booth on the return road. No runs in rain or on a wet track.", 20, px, ref cy, pw, PcInk);
            PcPara("YOUR BEST HERE:  " + (DragVisit.Best(S) is string best ? best + (string.IsNullOrEmpty(S.dragBestCar) ? "" : ", " + S.dragBestCar + ", " + LifeRules.DateLabel(S.dragBestDay)) : "no time yet"),
                20, px, ref cy, pw, PcInk, bold: true);
            cy -= 6f;
            bool booked = LifeRules.BookingAt(S, S.day, S.slotIndex) != null;
            if (booked) PcPara("You have a race in this block of the day.", 20, px, ref cy, pw, PcInk);
            float bw = Mathf.Min((pw - 12f) / 3f, 250f), top = cy;
            void B(int i, string word, string name, UnityEngine.Events.UnityAction act)
            {
                var b = PcButton(word, px + i * (bw + 6f), top, bw, 42f, (booked || closed) && i < 2 ? null : act);
                b.gameObject.name = name;
                FitNoCut(b.GetComponentInChildren<Text>(), bw - 12f);
            }
            B(0, "DRIVE THERE", "Btn_strip_from_home", () => GoDrag(0, true));
            B(1, "START IN THE LINE", "Btn_strip_line", () => GoDrag(DragVisit.InLine, false));
            B(2, "TRACK FILE", "Btn_strip_file", () => PcOpenTracks(TrackCatalog.StripIndex));
            cy -= 52f;
        }
    }
}

using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: the BLACKLIST as a board and one panel. Left: the ladder, a row a name, the player's own in
    /// amber. Right: what can be done now - the call-out that runs (its races, the days left, RACE and WALK AWAY) or the
    /// name above with its car and the CHALLENGE button - with the car to take and the word on the street under it.
    /// The old table stays for the old menu (LAB).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The two cars, between the words and the car picker: theirs on the stage where there is the height for it, and the figures that decide the race.</summary>
        void BoardMatch(BlacklistRival who, OwnedCar me, float x, float y, float w, float foot)
        {
            const float RowH = 25f, Head = 24f;
            var them = Blacklist.ResolveCar(who);
            var mine = me != null ? CarCatalog.Get(me) : null;
            float free = y - foot, table = Head + 3f * RowH;
            if (them == null || free < table) return;
            float stage = free - table - 8f;
            if (stage >= 90f)
            {
                var p = CdPanel("RivalCar", x, y, w, stage);
                Viewer.Show(them);
                if (Viewer.Shown != null) Viewer.AttachStudio(p);
                y -= stage + 6f;
            }
            else y -= (free - table) * 0.5f;
            float a = x + w * 0.30f, b = x + w * 0.65f, cw = w * 0.35f - 6f;
            EvLine(who.alias, 20, a, y, cw, Head, MenuKit.Accent);
            EvLine("YOU", 20, b, y, cw, Head, MenuKit.Accent);
            y -= Head;
            int hp = CarSpec.ToHp(them.hp), kg = them.kg;
            int myHp = mine != null ? CarSpec.ToHp(Upgrades.EffectiveHp(me, mine)) : 0, myKg = mine != null ? Upgrades.EffectiveKg(me, mine) : 0;
            void Row(string what, string theirs, string yours, bool better)
            {
                EvLine(what, 20, x, y, w * 0.30f, RowH, EvSilver, TextAnchor.MiddleLeft, false);
                EvLine(theirs, 22, a, y, cw, RowH, Color.white);
                EvLine(mine != null ? yours : "NO CAR", 22, b, y, cw, RowH, mine != null && better ? MenuKit.Good : Color.white);
                y -= RowH;
            }
            Row("POWER", hp + " HP", myHp + " HP", myHp > hp);
            Row("WEIGHT", Upgrades.WeightText(kg).ToUpperInvariant(), Upgrades.WeightText(myKg).ToUpperInvariant(), myKg < kg);
            Row("DRIVE", them.drv, mine != null ? mine.drv : "", false);
        }

        const string SkipIsLoss = "Every race you skip is one you lose.";

        void BuildRivalCards()
        {
            const float G = 14f, R = 5f;
            var ch = S.blChallenge;
            bool live = ch != null && ch.Live;
            var opponent = Blacklist.Opponent(S);
            var above = Blacklist.Above(S);
            int myRank = Blacklist.PlayerRank(S);
            var board = Blacklist.Board(S);
            var mine = Blacklist.EntryOf(S, Blacklist.PlayerKey);
            bool named = StripName("BLACKLIST");
            float y = CdTop, lw = Mathf.Round((ColW - G) * 0.54f), rx = ColL + lw + G, rw = ColW - G - lw;

            // ---- the ladder ----
            CdName((named ? "" : "BLACKLIST  ·  ") + "YOU ARE #" + myRank + " OF " + board.Count + "  ·  " + (mine != null ? mine.wins + "W " + mine.losses + "L" : "0W 0L") +
                   "  ·  STREET REP " + LifeRules.RepShown(S.streetRep), ColL, y, lw);
            float ry = y - 28f, rh = Mathf.Min((ry - CdFloor + R) / Mathf.Max(1, board.Count) - R, 54f);
            for (int rank = 1; rank <= board.Count; rank++)
            {
                var entry = board[rank - 1];
                bool isYou = entry.IsPlayer, inSeries = live && entry.alias == ch.alias, next = !live && above != null && entry.alias == above.alias;
                bool climbs = !isYou && !inSeries && rank == myRank + 1;
                var car = S.ActiveCar;
                string carName = isYou ? (car != null ? car.displayName : "NO CAR") : Blacklist.CarName(Blacklist.ByAlias(entry.alias));
                Color bg = isYou ? new Color(0.42f, 0.33f, 0.10f, 1f) : inSeries && ch.incoming ? new Color(0.34f, 0.12f, 0.11f, 1f) : inSeries || next ? CdAmberBg : CdPanelBg;
                Color ink = isYou || rank < myRank || inSeries ? Color.white : EvSilver;
                EvRound(body, "Rung_" + rank, ColL, ry, lw, rh, bg, 8f);
                float d = Mathf.Min(rh - 6f, 34f);
                EvRound(body, "Rank", ColL + 8f, ry - (rh - d) * 0.5f, d * 1.25f, d, isYou || next || inSeries ? MenuKit.Accent : StNoneBg, 6f);
                EvLine(rank.ToString(), 22, ColL + 8f, ry - (rh - d) * 0.5f, d * 1.25f, d, isYou || next || inSeries ? EvInk : Color.white, TextAnchor.MiddleCenter);
                float nx = ColL + 18f + d * 1.25f, nw = lw * 0.27f, recW = 78f, right = ColL + lw - 12f;
                EvLine(isYou ? Clip(S.playerName, 11).ToUpperInvariant() + "  (YOU)" : entry.alias, 22, nx, ry, nw, rh, ink);
                EvLine(entry.wins + "W " + entry.losses + "L", 20, right - recW, ry, recW, rh, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
                float cx = nx + nw + 8f, cw = right - recW - 8f - cx;
                if (climbs)
                {
                    float pw = CdPillW("CAN CALL YOU OUT");
                    if (pw < cw * 0.6f) { CdPill(null, "CAN CALL YOU OUT", cx + cw, ry - (rh - 24f) * 0.5f, StNoneBg, 24f); cw -= pw + 8f; }
                }
                EvLine(EvFit(cw, 20, false, CarNameFor(carName, 20, cw), ShortCar(carName), CarNameFor(ShortCar(carName), 20, 1f)), 20, cx, ry, cw, rh, ink, TextAnchor.MiddleLeft, false, null, 0.90f);
                ry -= rh + R;
            }

            // ---- what can be done now ----
            var me = S.ActiveCar;
            var road = TrackCatalog.At(live ? Blacklist.SeriesTrack(S) : Mathf.Clamp(S.trackIndex, 0, TrackCatalog.Count - 1));
            string stays = CarStays(me, me != null ? LifeRules.RequiredFuelPct(road, me) : DriveFuelPct);
            float bh = CdTight ? 58f : 70f, pickH = CdTight ? 62f : 74f, py = y, foot = CdFloor;
            var news = S.blNews;
            // the word on the street gets the bottom, the panel the rest
            int lines = news == null ? 0 : Mathf.Min(news.Count, CdTight ? 2 : 4);
            // (the name's own words come first: the street says a line or two less where they need the height)
            string words = live && ch.incoming ? SkipIsLoss : live ? TauntFor(opponent) : above == null ? null : Blacklist.ChallengeRefusal(S) ?? TauntFor(above);
            float full = words == null ? 0f : 12f + 34f + 36f + (live ? 56f + bh * 0.8f + 8f : 0f) + 4f + EvLines(words, 20, rw - 32f) * 24f + 6f + pickH + 10f + bh + 12f;
            while (lines > 0 && py - foot - (44f + lines * 24f) < full) lines--;
            float newsH = lines > 0 ? 34f + lines * 24f : 0f;
            float ph = py - foot - (newsH > 0f ? newsH + 10f : 0f);
            if (!live && above == null)
            {
                CdPanel("Now", rx, py, rw, ph);
                CdGlyph(body, "flag", rx + 16f, py - 16f, 40f, MenuKit.Accent);
                EvLine("THE WHOLE BOARD IS YOURS", 26, rx + 70f, py - 16f, rw - 86f, 40f, MenuKit.Good);
                CdPara(null, "Nobody left to call out.", rx + 18f, py - 72f, rw - 36f, EvSilver);
            }
            else
            {
                var who = live ? opponent : above;
                CdFrame("Now", rx, py, rw, ph, live && ch.incoming ? MenuKit.Bad : MenuKit.Accent, live && ch.incoming ? new Color(0.24f, 0.09f, 0.08f, 1f) : CdAmberBg);
                float ty = py - 12f, ix = rx + 16f, iw = rw - 32f;
                int days = live ? ch.deadlineDay - S.day : Blacklist.ChallengeDays;
                string left = live ? (days <= 0 ? "LAST DAY" : days + (days == 1 ? " DAY LEFT" : " DAYS LEFT")) : "BEST OF " + Blacklist.SeriesRaces + ", " + days + " DAYS";
                float pillW = CdPill(null, left, rx + rw - 14f, ty, live && days <= 0 ? StBadBg : StWaitBg);
                EvLine(live ? (ch.incoming ? "DEFEND #" : "TAKING #") + Blacklist.StakeRank(S) : "THE NEXT NAME UP", 22, ix, ty, iw - pillW - 8f, 28f, live && ch.incoming ? MenuKit.Bad : MenuKit.Accent);
                ty -= 34f;
                EvLine(who.alias + "  ·  " + Blacklist.CarName(who), 26, ix, ty, iw, 34f, Color.white);
                ty -= 36f;
                if (live)
                {
                    EvLine(Blacklist.SeriesLine(S), 22, ix, ty, iw, 28f, Color.white);
                    ty -= 28f;
                    EvLine(Blacklist.PickerLine(S) + "  ·  " + MenuKit.Money(Blacklist.Purse(Blacklist.StakeRank(S))) + " A RACE", 20, ix, ty, iw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                    ty -= 28f;
                }
                string no = live ? null : Blacklist.ChallengeRefusal(S);
                string said = words;
                float bottom = py - ph + 12f;
                float by = bottom + bh;                                        // the button's top
                float buttons = live ? bh * 0.8f + 8f : 0f;                    // WALK AWAY under it
                by += buttons;
                float pickTop = by + 10f + pickH;
                // THE SENTENCE NEEDS ITS OWN HEIGHT (12-30: two lines were drawn where there was room for one, and the second ran
                // under the car picker). Without that height it is in narrower letters on one line, or not there.
                float room = ty - 4f - (pickTop + 6f);
                int saidLines = EvLines(said, 20, iw);
                if (room >= saidLines * 24f)
                {
                    CdPara(null, said, ix, ty - 4f, iw, no != null ? EvSilver : MenuKit.Accent);
                    BoardMatch(who, me, ix, ty - 10f - saidLines * 24f, iw, pickTop + 10f);
                }
                else if (room >= 24f && EvTextW(said, 20, false) * 0.72f <= iw)
                    EvLine(said, 20, ix, ty - 4f, iw, 24f, no != null ? EvSilver : MenuKit.Accent, TextAnchor.MiddleLeft, false, null, 1f);
                CarPicker("bl_car", ix, pickTop, iw, pickH, c => CarStays(c, LifeRules.RequiredFuelPct(road, c)), "READY");
                if (live)
                {
                    bool toPick = Blacklist.AwaitingYourPick(S);   // (naming the road needs no car and no fuel)
                    CdAction("Btn_BL_RACE", toPick ? "PICK RACE " + ch.LegNumber + "'S ROAD" : "RACE " + ch.LegNumber + " OF " + Blacklist.SeriesRaces, toPick || stays == null ? null : stays,
                        ix, by, iw, bh, MenuKit.Accent, toPick ? () => { tab = "rivalroad"; Rebuild(); } : stays != null ? (UnityEngine.Events.UnityAction)null : () => StartRace(false, opponent));
                    CdAction("Btn_BL_WALK", confirmDecline ? "SURE? THAT IS A LOSS" : "WALK AWAY", null, ix, by - bh - 8f, iw, bh * 0.8f, confirmDecline ? StBadBg : CdPressBg, () =>
                    {
                        if (!confirmDecline)
                        {
                            confirmDecline = true; Rebuild();
                            Toast("walking away forfeits every race left");
                            return;
                        }
                        confirmDecline = false;
                        string line = Blacklist.Decline(S);
                        LifeSimManager.Save(); Rebuild();
                        Toast(line ?? "call-out withdrawn");
                    }, null, 22);
                }
                else
                {
                    string stop = !Blacklist.CanChallengeUp(S) ? "NOT TAKING CALLS" : stays;
                    CdAction("Btn_CHALLENGE", "CHALLENGE", stop, ix, by, iw, bh, MenuKit.Accent, stop != null ? (UnityEngine.Events.UnityAction)null : () =>
                    {
                        Blacklist.ChallengeUp(S);
                        LifeSimManager.Save();
                        confirmDecline = false;
                        Rebuild();
                        Toast("BEST OF " + Blacklist.SeriesRaces + " vs " + above.alias + " — " + Blacklist.ChallengeDays + " DAYS");
                    });
                }
            }
            if (lines <= 0) return;
            float wy = foot + newsH;
            CdPanel("Street", rx, wy, rw, newsH);
            CdName("WORD ON THE STREET", rx + 16f, wy - 5f, rw - 32f);
            wy -= 30f;
            for (int i = news.Count - lines; i < news.Count; i++, wy -= 24f)
                EvLine(news[i], 20, rx + 16f, wy, rw - 32f, 24f, Color.white, TextAnchor.MiddleLeft, false, null, 0.86f);
        }
    }
}

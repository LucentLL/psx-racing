using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENUS-1217: the layout check (overlaps, no scroll, one pager, the frame never moving, clipped
    /// words) and the input check (the pad's reach, the smallest target) of PCMODEL-1215, over the round's
    /// pages, OLD (LAB pcsites off) and NEW, on the CRT's canvas (1280 x 960) and in a 2000 x 1077 window:
    ///   -executeMethod PSXRacing.EditorTools.HomePcPreview.CaptureMenus1217
    ///   -> Screenshots/menus1217/menu_*.png, the log's [M1217] SUMMARY line.
    /// The career is the check's own (EDITOR): a few event results are written into it so the race-type
    /// pages have rows; in the game those rows come from the player's own entries.
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] Win2000 = { ("win_2000x1077", 2000, 1077) };

        static int cutFails;

        public static void CaptureMenus1217()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "menus1217");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            Directory.CreateDirectory(Path.Combine(root, "Screenshots", "noscroll3"));
            Debug.Log("[M1217] BEGIN");
            fails = 0;
            noScrollFails.Clear();
            frameRows.Clear();
            crtMinText = crtMinTarget = float.MaxValue;
            crtMinTextOf = crtMinTargetOf = "";
            int pages = 0;
            cutFails = 0;
            var threw = new List<string>();
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight, sitesWas = PcSites.On;
            bool modelWas = PcModel.On, layoutWas = PcModel.LayoutOnly, stageWas = PcModel.EditStage;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = false;
                PcModel.EditStage = false;
                void Shot(string label, string tab, (string, object)[] f, bool both)
                {
                    foreach (bool crt in both ? new[] { true, false } : new[] { false })
                    {
                        pages++;
                        PcModel.On = crt;
                        PcModel.LayoutOnly = crt;
                        string lab = label + (crt ? "_crt" : "");
                        try
                        {
                            LifeHomePreview.Shoot(outDir, lab, tab, scrollTo: 0f, sizes: crt ? CrtSizes : Win2000, fields: f,
                                probe: (sc, w) =>
                                {
                                    Overlaps(sc, w); FrameProbe(sc, w); CrtProbe(sc, w);
                                    // r2: no word may be cut - an ellipsis on a NEW page is a failure
                                    if (w.StartsWith("old_")) return;
                                    foreach (var t in Object.FindObjectsByType<UnityEngine.UI.Text>())
                                        if (t != null && t.isActiveAndEnabled && t.text != null && (t.text.EndsWith("\u2026") || t.text.EndsWith("...")))
                                        { cutFails++; Debug.Log("[M1217] CUT " + w + " '" + t.text + "'"); }
                                    // The probes turn the page; the picture shows it as it opens, on its first screen.
                                    const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                                    typeof(LifeHomeScreen).GetField("pcPageScroll", NP).SetValue(sc, 0f);
                                    typeof(LifeHomeScreen).GetMethod("Rebuild", NP, null, System.Type.EmptyTypes, null).Invoke(sc, null);
                                });
                        }
                        catch (System.Exception ex)
                        {
                            threw.Add(lab);
                            Debug.LogError("[M1217] THREW " + lab + ": " + (ex.InnerException != null ? ex.InnerException.ToString() : ex.ToString()));
                        }
                    }
                }

                var s = Computer2Career(true);
                s.racingRep = 100f;
                s.blInvited = true;
                // A second car, low on fuel, so WHICH CAR? has two rows and one in trouble.
                var first = s.ActiveCar;
                if (first != null)
                {
                    var two = CarMarket.MakeOwnedCar(s, CarCatalog.Get(first.specId), 70, 9000f, 4000);
                    two.fuel = 4f;
                }
                // Results for the race-type pages (EDITOR): every event whose road ships, its races placed 1..4.
                int k = 0;
                foreach (var ev in Events.All)
                {
                    if (Events.VenueOf(ev, 0) < 0) continue;
                    var e = new EventEntry { id = ev.id, edition = 0, signedDay = 1, fee = ev.fee, closed = true };
                    for (int r = 0; r < ev.races.Length; r++) { e.place.Add(1 + (k + r) % 4); e.prize.Add(ev.prizes != null && ev.prizes.Length > 0 ? ev.prizes[(k + r) % 4 % ev.prizes.Length] : 0); }
                    s.evEntries.Add(e);
                    if (++k >= 10) break;
                }
                // Two printed sheets, as PRINT and a sign-up leave them.
                var rank = new Printout { kind = "rank", title = "THE BLACKLIST  -  WEEK OF " + LifeRules.DateLabel(LifeRules.WeekStart(s.day)).ToUpperInvariant(), day = s.day };
                var board = Blacklist.Board(s);
                for (int i = 0; i < board.Count; i++)
                    rank.lines.Add("#" + (i + 1) + "  " + (board[i].IsPlayer ? s.playerName + " (YOU)" : board[i].alias) + "|" +
                                   LifeHomeScreen.ShortCar(board[i].IsPlayer ? (s.ActiveCar != null ? s.ActiveCar.displayName : "no car") : Blacklist.CarName(Blacklist.ByAlias(board[i].alias))) +
                                   "|" + board[i].wins + "W " + board[i].losses + "L");   // the lines PRINT PAGE writes (RankLines)
                s.prints.Add(rank);
                // r3: the TRYON STREET SPRINT's map (a race with numbered gates), so the gates, the ends and the street names are proven
                bool printed = false;
                foreach (var ev in Events.All)
                {
                    for (int r = 0; r < ev.races.Length && !printed; r++)
                    {
                        int vi = Events.VenueOf(ev, r);
                        if (vi < 0 || TrackCatalog.At(vi).id != "TryonSprint") continue;
                        s.prints.Add(new Printout { kind = "map", title = ev.name + "  -  RACE " + (r + 1) + " OF " + ev.races.Length, day = s.day, ev = ev.id, edition = 0, race = r });
                        printed = true;
                    }
                    if (printed) break;
                }
                Debug.Log("[M1217] TRYON MAP " + (printed ? "printed" : "NOT FOUND (no event races TryonSprint in this build)"));
                LifeSimManager.Save();

                // ---- OLD (PC128) ----
                PcSites.On = false;
                Shot("old_desktop", "computer", F(("pcView", "desktop")), true);
                Shot("old_rivals", "rivals", F(), false);
                Shot("old_inventory", "inventory", F(), false);
                // ---- NEW ----
                PcSites.On = true;
                Shot("new_desktop", "computer", F(("pcView", "desktop")), true);
                Shot("new_start", "computer", F(("pcView", "desktop"), ("pcStart", true)), true);
                Shot("new_ranks_ladder", "computer", F(("pcView", "ranks"), ("pcPageScroll", 0f), ("pcRankPage", "ladder")), true);
                Shot("new_ranks_club", "computer", F(("pcView", "ranks"), ("pcPageScroll", 0f), ("pcRankPage", "club:japanese")), true);
                Shot("new_ranks_type", "computer", F(("pcView", "ranks"), ("pcPageScroll", 0f), ("pcRankPage", "type:mountain")), true);
                Shot("new_ranks_city", "computer", F(("pcView", "ranks"), ("pcPageScroll", 0f), ("pcRankPage", "type:city")), true);
                LifeHomeScreen.PcNight = true;
                Shot("new_dark_desktop", "computer", F(("pcView", "desktop")), true);
                LifeHomeScreen.PcNight = false;
                Shot("new_inventory", "inventory", F(), false);
                Shot("new_prints", "prints", F(("invDoor", "prints")), false);
                Shot("new_print_rank", "print", F(("invDoor", "print"), ("printOpen", 0)), false);
                if (s.prints.Count > 1) Shot("new_print_map", "print", F(("invDoor", "print"), ("printOpen", 1)), false);
                string car = s.cars.Count > 1 ? s.cars[1].id : (first != null ? first.id : "");
                Shot("new_tow_1_which_car", "phone", F(("phonePlace", "tow"), ("towStep", 0), ("phoneSaid", "")), false);
                Shot("new_tow_2_where_to", "phone", F(("phonePlace", "tow"), ("towStep", 1), ("towCarId", car), ("phoneSaid", "")), false);
                Shot("new_tow_3_send", "phone", F(("phonePlace", "tow"), ("towStep", 2), ("towCarId", car), ("towDest", "#fuel"), ("phoneSaid", "")), false);
                Shot("new_insurer_1_which_car", "phone", F(("phonePlace", "insurer"), ("towStep", 0), ("phoneSaid", "")), false);
                // The 3D CRT (slide 6 was taken there): the dark theme and the light, the desktop and the site.
                PcModel.EditStage = true;
                LifeHomeScreen.PcNight = true;
                PcModelShots.Stage1217(outDir, "dark_desktop", F(("pcView", "desktop")));
                PcModelShots.Stage1217(outDir, "dark_ranks", F(("pcView", "ranks"), ("pcPageScroll", 0f), ("pcRankPage", "ladder")));
                LifeHomeScreen.PcNight = false;
                PcModelShots.Stage1217(outDir, "light_desktop", F(("pcView", "desktop")));
                PcModel.EditStage = false;
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                PcSites.On = sitesWas;
                PcModel.On = modelWas;
                PcModel.LayoutOnly = layoutWas;
                PcModel.EditStage = stageWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }

            int scroll = 0, twoPagers = 0, moved = 0, reachBad = 0, clipped = 0, ellipses = 0;
            foreach (var r in frameRows)
            {
                if (r.range > 0.5f) scroll++;
                if (r.pagers > 1) twoPagers++;
                if (r.moved != null) moved++;
                if (r.reachBad) reachBad++;
                clipped += r.clipped;
                ellipses += r.ellipses;
            }
            Debug.Log("[M1217] SUMMARY pages=" + pages + " measured=" + frameRows.Count + " SCROLL>0=" + scroll + " TWO_PAGERS=" + twoPagers +
                      " FRAME_MOVED=" + moved + " REACH_SHORT=" + reachBad + " OFF_SCREEN_AT_REST=" + noScrollFails.Count + " TEXT_CLIPPED=" + clipped +
                      " ELLIPSES=" + ellipses + " CUT_WORDS=" + cutFails + " OVERLAP_OR_RULE_FAILS=" + fails + " THREW=" + threw.Count + (threw.Count > 0 ? " (" + string.Join(", ", threw.ToArray()) + ")" : ""));
            Debug.Log("[M1217] MIN text " + crtMinText.ToString("0.#") + " units (" + crtMinTextOf + "); target " + crtMinTarget.ToString("0.#") + " units (" + crtMinTargetOf + ")");
            foreach (var l in noScrollFails) Debug.Log("[M1217] OFF_SCREEN " + l);
            Debug.Log("[M1217] END");
        }
    }
}

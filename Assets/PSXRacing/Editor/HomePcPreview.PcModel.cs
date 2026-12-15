using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND PCMODEL-1215: THE LAYOUT CHECK ON THE CRT'S CANVAS. The computer
    /// on the modelled PC is drawn as ONE canvas, 1280 x 960 pixels (960 x 720
    /// units), whatever the window's shape. This runs round MENUS-1214's
    /// measures (HomePcPreview.Frame.cs: a view that can scroll, two pagers,
    /// the frame moving on a page turn, an item NEXT does not reach, clipped
    /// words) with COMPUTER 3's (a control off screen at rest), the overlap
    /// check and the pad's reach, over every page of the computer on that
    /// canvas:
    ///   -executeMethod PSXRacing.EditorTools.HomePcPreview.CaptureCrt1215
    ///   PSX_CRT_MODE = new (default: laid out for the CRT, no header, no strip)
    ///                | old (the computer filling a 1280 x 960 window, as before)
    ///   -> Screenshots/pcmodel_crt_new|old (menu_*.png = the canvas as the CRT is fed it);
    ///      the log's [Crt] SUMMARY line, and [Crt] MIN (the smallest type and target, in units).
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] CrtSizes = { ("crt_1280x960", 1280, 960) };
        static float crtMinText, crtMinTarget;
        static string crtMinTextOf, crtMinTargetOf;

        /// <summary>The smallest type and the smallest thing to press on this page, in canvas units.</summary>
        static void CrtProbe(LifeHomeScreen screen, string where)
        {
            foreach (var t in Object.FindObjectsByType<Text>())
            {
                if (t == null || !t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f) continue;
                if (t.text.EndsWith("\u2026") || t.text.EndsWith("...")) Debug.Log("[Crt] ELLIPSIS " + where + " '" + t.text.Replace('\n', ' ') + "'");
                if (t.fontSize < crtMinText) { crtMinText = t.fontSize; crtMinTextOf = where + " '" + (t.text.Length > 24 ? t.text.Substring(0, 24) : t.text).Replace('\n', ' ') + "'"; }
            }
            var targets = new List<RectTransform>();
            foreach (var s in Object.FindObjectsByType<Selectable>())
                if (s != null && s.isActiveAndEnabled && s.IsInteractable()) targets.Add((RectTransform)s.transform);
            foreach (var c in Object.FindObjectsByType<PcClick>())
                if (c != null && c.isActiveAndEnabled) targets.Add((RectTransform)c.transform);
            foreach (var rt in targets)
            {
                Vector2 size = rt.rect.size;
                var img = rt.GetComponent<Image>();
                if (img != null) { var p = img.raycastPadding; size.x -= p.x + p.z; size.y -= p.y + p.w; }
                float least = Mathf.Min(size.x, size.y);
                if (least < crtMinTarget) { crtMinTarget = least; crtMinTargetOf = where + " " + rt.gameObject.name + " " + size.x.ToString("0") + " x " + size.y.ToString("0"); }
            }
        }

        /// <summary>The check's day-one career, for the stage's pictures too (PcModelShots): the same lot in every run.</summary>
        internal static LifeState PcModelCareer()
        {
            var s = Computer2Career(false);
            for (int seed = 1214; seed < 1260; seed++)
            {
                s.dealerLot.Clear();
                Random.InitState(seed);
                CarMarket.RefreshLot(s);
                int lotNew = 0;
                foreach (var dl in s.dealerLot) if (dl.isNew) lotNew++;
                if (lotNew >= 1 && lotNew <= 3 && s.dealerLot.Count == CarMarket.LotSlots) break;
            }
            s.racingRep = 100f;   // every cup open: the board's pages show their SIGN UP
            LifeSimManager.Save();
            return s;
        }

        public static void CaptureCrt1215()
        {
            string mode = System.Environment.GetEnvironmentVariable("PSX_CRT_MODE");
            bool onCrt = mode != "old";
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", onCrt ? "pcmodel_crt_new" : "pcmodel_crt_old");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            Directory.CreateDirectory(Path.Combine(root, "Screenshots", "noscroll3"));   // (FrameProbe's own pictures)
            Debug.Log("[Crt] BEGIN mode=" + (onCrt ? "new" : "old"));
            fails = 0;
            noScrollFails.Clear();
            frameRows.Clear();
            crtMinText = crtMinTarget = float.MaxValue;
            crtMinTextOf = crtMinTargetOf = "";
            int pages = 0;
            var threw = new List<string>();
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight, picsWas = DealerPics.On;
            bool modelWas = PcModel.On, layoutWas = PcModel.LayoutOnly, stageWas = PcModel.EditStage;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = false;
                DealerPics.On = true;
                PcModel.On = onCrt;
                PcModel.LayoutOnly = onCrt;
                PcModel.EditStage = false;
                void P(string label, (string, object)[] f)
                {
                    pages++;
                    try
                    {
                        LifeHomePreview.Shoot(outDir, label, "computer", sizes: CrtSizes, fields: f,
                            probe: (sc, w) => { Overlaps(sc, w); FrameProbe(sc, w); CrtProbe(sc, w); });
                    }
                    catch (System.Exception ex)
                    {
                        threw.Add(label);
                        Debug.LogError("[Crt] THREW " + label + ": " + (ex.InnerException != null ? ex.InnerException.ToString() : ex.ToString()));
                    }
                }
                (string, object)[] Site(string id) => F(("pcView", "site"), ("pcPlace", id));

                // ---- a day-one career ----
                var s = PcModelCareer();
                P("desktop", F(("pcView", "desktop")));
                P("start", F(("pcView", "desktop"), ("pcStart", true)));
                P("start_programs", F(("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "programs")));
                P("start_places", F(("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "places")));
                P("start_settings", F(("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "settings")));
                P("start_over_a_page", F(("pcView", "site"), ("pcPlace", "junkyard"), ("pcStart", true)));
                LifeHomeScreen.PcOnline = false;
                P("dial_up", F(("pcView", "map"), ("pcDialStep", 1)));
                LifeHomeScreen.PcOnline = true;
                P("map", F(("pcView", "map")));
                foreach (string id in new[] { "junkyard", "mechanic", "paint", "tow", "taxi", "insurer", "club:japanese" })
                    P("site_" + id.Replace(":", "_"), Site(id));
                DealerPics.On = false;
                P("dealer_table_switch_off", Site("dealer"));
                P("paper_table_switch_off", Site("herald"));
                DealerPics.On = true;
                P("dealer_lineup", Site("dealer"));
                P("dealer_car", F(("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0)));
                P("paper_cards", Site("herald"));
                if (s.newspaper.Count > 0) P("paper_car", F(("pcView", "site"), ("pcPlace", "herald"), ("pcCarShow", 0)));
                P("events_board", Site(Places.BoardId));
                P("event_page", Site("event:rookie"));
                P("event_page_no_car", Site("event:eucup"));
                P("popup_no_eligible_car", F(("pcView", "site"), ("pcPlace", "event:eucup"), ("popupPreviewEvent", "eucup")));
                // ... the dark theme of the same windows
                LifeHomeScreen.PcNight = true;
                P("dark_desktop", F(("pcView", "desktop")));
                P("dark_start", F(("pcView", "desktop"), ("pcStart", true)));
                P("dark_map", F(("pcView", "map")));
                P("dark_dealer_lineup", Site("dealer"));
                P("dark_site_mechanic", Site("mechanic"));
                LifeHomeScreen.PcNight = false;

                // ---- a career that knows every place: the lists that grow ----
                s = Computer2Career(true);
                s.racingRep = 100f;
                LifeSimManager.Save();
                P("long_desktop", F(("pcView", "desktop")));
                P("long_map_all_known", F(("pcView", "map")));
                P("long_start_places_all_known", F(("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "places")));
                P("long_events_board", Site(Places.BoardId));
                foreach (var pl in Places.Listed(s))
                {
                    if (pl.kind != PlaceKind.Club && pl.kind != PlaceKind.Hidden && pl.kind != PlaceKind.Event) continue;
                    P("long_site_" + pl.id.Replace(":", "_"), Site(pl.id));
                }
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                DealerPics.On = picsWas;
                PcModel.On = modelWas;
                PcModel.LayoutOnly = layoutWas;
                PcModel.EditStage = stageWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }

            int scroll = 0, twoPagers = 0, moved = 0, reachBad = 0, turned = 0, clippedPairs = 0, clippedTexts = 0, ellipses = 0;
            long texts = 0;
            foreach (var r in frameRows)
            {
                if (r.range > 0.5f) scroll++;
                if (r.pagers > 1) twoPagers++;
                if (r.moved != null) moved++;
                if (r.reachBad) reachBad++;
                if (r.screens > 1) turned++;
                if (r.clipped > 0) clippedPairs++;
                clippedTexts += r.clipped;
                ellipses += r.ellipses;
                texts += r.texts;
            }
            Debug.Log("[Crt] SUMMARY mode=" + (onCrt ? "new" : "old") + " pages=" + pages + " measured=" + frameRows.Count +
                      " SCROLL>0=" + scroll + " TWO_PAGERS=" + twoPagers + " FRAME_MOVED=" + moved + " REACH_SHORT=" + reachBad +
                      " pages_with_more_than_one_screen=" + turned + " OFF_SCREEN_AT_REST=" + noScrollFails.Count +
                      " TEXT_CLIPPED_PAGES=" + clippedPairs + " (texts " + clippedTexts + " of " + texts + " measured) ELLIPSES=" + ellipses +
                      " OVERLAP_OR_RULE_FAILS=" + fails + " THREW=" + threw.Count + (threw.Count > 0 ? " (" + string.Join(", ", threw.ToArray()) + ")" : ""));
            Debug.Log("[Crt] MIN mode=" + (onCrt ? "new" : "old") + " text " + crtMinText.ToString("0.#") + " units (" + crtMinTextOf + "); target " +
                      crtMinTarget.ToString("0.#") + " units (" + crtMinTargetOf + ")");
            foreach (var l in noScrollFails) Debug.Log("[Crt] OFF_SCREEN " + l);
            Debug.Log("[Crt] END mode=" + (onCrt ? "new" : "old"));
        }
    }
}

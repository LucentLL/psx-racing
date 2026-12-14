using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND COMPUTER 2 (2026-12-13): the desktop, the Start menu, the two
    /// themes and the redrawn phone, and THE OWNER'S RULE as a check - "player
    /// should never have to scroll down to see options off screen". A page
    /// FAILS when any control a player can press is outside the visible area
    /// with the page at rest (NoScroll); being reachable by a pad is no longer
    /// enough. On the computer's own pages every text is also measured for
    /// contrast against the pixels it is drawn on (Contrast), light and dark.
    ///   HomePcPreview.CaptureComputer2 -> Screenshots/computer2   (the proof pictures)
    ///   HomePcPreview.CaptureNoScroll  -> Screenshots/noscroll    (every house-menu page, the rule only)
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly List<string> noScrollFails = new List<string>();
        static readonly List<string> contrastFails = new List<string>();

        static Rect ScreenRect(Camera cam, RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 a = cam.WorldToScreenPoint(c[0]), b = cam.WorldToScreenPoint(c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>What of the screen a thing under these masks can show in.</summary>
        static Rect VisibleArea(Camera cam, Transform t)
        {
            var area = new Rect(0f, 0f, cam.pixelWidth, cam.pixelHeight);
            for (var p = t.parent; p != null; p = p.parent)
            {
                if (p.GetComponent<RectMask2D>() == null) continue;
                var m = ScreenRect(cam, (RectTransform)p);
                area = Rect.MinMaxRect(Mathf.Max(area.xMin, m.xMin), Mathf.Max(area.yMin, m.yMin),
                                       Mathf.Min(area.xMax, m.xMax), Mathf.Min(area.yMax, m.yMax));
            }
            return area;
        }

        /// <summary>
        /// THE RULE: every control a player can press is wholly on screen with
        /// the page at rest. Buttons (interactable ones) and click targets (the
        /// map's markers, START). Returns how many are not; names them.
        /// </summary>
        static int NoScroll(LifeHomeScreen screen, string where)
        {
            var camGo = GameObject.Find("PreviewCam");
            var cam = camGo != null ? camGo.GetComponent<Camera>() : null;
            if (cam == null) { Fail(where + " no preview camera"); return 0; }
            Canvas.ForceUpdateCanvases();
            var off = new List<string>();
            var targets = new List<RectTransform>();
            foreach (var s in Object.FindObjectsByType<Selectable>())
                if (s != null && s.isActiveAndEnabled && s.IsInteractable()) targets.Add((RectTransform)s.transform);
            foreach (var c in Object.FindObjectsByType<PcClick>())
                if (c != null && c.isActiveAndEnabled) targets.Add((RectTransform)c.transform);
            foreach (var rt in targets)
            {
                var r = ScreenRect(cam, rt);
                var area = VisibleArea(cam, rt);
                const float Tol = 2f;
                if (r.xMin < area.xMin - Tol || r.xMax > area.xMax + Tol || r.yMin < area.yMin - Tol || r.yMax > area.yMax + Tol)
                    off.Add(rt.gameObject.name);
            }
            if (off.Count > 0)
            {
                string line = where + ": " + off.Count + " of " + targets.Count + " controls off screen at rest: " +
                              string.Join(", ", off.GetRange(0, Mathf.Min(6, off.Count)).ToArray()) + (off.Count > 6 ? ", ..." : "");
                noScrollFails.Add(line);
                Debug.LogError("[NoScroll] FAIL " + line);
            }
            else Debug.Log("[NoScroll] ok " + where + ": " + targets.Count + " controls, all on screen");
            return off.Count;
        }

        static float Lum(Color c)
        {
            float L(float v) => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            return 0.2126f * L(c.r) + 0.7152f * L(c.g) + 0.0722f * L(c.b);
        }

        /// <summary>
        /// Every text of the computer (the type with no outline) against the
        /// pixels behind it: 4.5 to 1, or 3 to 1 for large bold type. The
        /// background is read off the rendered picture at the text box's
        /// corners; a greyed (unpressable) button's caption is not counted.
        /// </summary>
        static int Contrast(LifeHomeScreen screen, string where)
        {
            var camGo = GameObject.Find("PreviewCam");
            var cam = camGo != null ? camGo.GetComponent<Camera>() : null;
            if (cam == null || cam.targetTexture == null) return 0;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var rtex = cam.targetTexture;
            var prev = RenderTexture.active;
            RenderTexture.active = rtex;
            var tex = new Texture2D(rtex.width, rtex.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rtex.width, rtex.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            int bad = 0;
            foreach (var t in Object.FindObjectsByType<Text>())
            {
                if (t == null || !t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                var ol = t.GetComponent<Outline>();
                if (ol != null && ol.enabled) continue;   // the game's outlined type carries its own edge
                var btn = t.GetComponentInParent<Button>();
                if (btn != null && !btn.IsInteractable()) continue;
                var r = ScreenRect(cam, t.rectTransform);
                var area = VisibleArea(cam, t.transform);
                if (r.xMax < area.xMin || r.xMin > area.xMax || r.yMax < area.yMin || r.yMin > area.yMax) continue;
                // The page behind the glyphs: a grid of points over the text's box, the glyphs' own
                // pixels left out, and the commonest tone of the rest (a neighbour under one corner
                // of the box, or the edge of a mask, is then outvoted).
                float inkL = Lum(t.color);
                var count = new Dictionary<int, int>();
                var sum = new Dictionary<int, float>();
                for (int gy = 0; gy < 5; gy++)
                    for (int gx = 0; gx < 9; gx++)
                    {
                        int x = Mathf.RoundToInt(Mathf.Lerp(r.xMin + 3f, r.xMax - 3f, gx / 8f)), y = Mathf.RoundToInt(Mathf.Lerp(r.yMin + 3f, r.yMax - 3f, gy / 4f));
                        if (x < area.xMin + 5f || x > area.xMax - 5f || y < area.yMin + 5f || y > area.yMax - 5f) continue;
                        if (x < 0 || y < 0 || x >= tex.width || y >= tex.height) continue;
                        float l = Lum(tex.GetPixel(x, y));
                        if (Mathf.Abs(l - inkL) < 0.05f) continue;
                        int k = Mathf.RoundToInt(l * 20f);
                        count[k] = (count.TryGetValue(k, out int c0) ? c0 : 0) + 1;
                        sum[k] = (sum.TryGetValue(k, out float s0) ? s0 : 0f) + l;
                    }
                if (count.Count == 0) continue;
                int best = -1;
                foreach (var kv in count) if (best < 0 || kv.Value > count[best]) best = kv.Key;
                float bgL = sum[best] / count[best];
                float ratio = (Mathf.Max(bgL, inkL) + 0.05f) / (Mathf.Min(bgL, inkL) + 0.05f);
                bool large = t.fontSize >= 26 || (t.fontStyle == FontStyle.Bold && t.fontSize >= 20);
                float need = large ? 3f : 4.5f;
                if (ratio >= need) continue;
                bad++;
                string s = t.text.Length > 34 ? t.text.Substring(0, 34) + "~" : t.text;
                string line = where + ": \"" + s.Replace("\n", " ") + "\" #" + ColorUtility.ToHtmlStringRGB(t.color) + " = " + ratio.ToString("0.0") +
                              " to 1 (needs " + need.ToString("0.0") + ")";
                contrastFails.Add(line);
                Debug.LogError("[Contrast] FAIL " + line);
            }
            Object.DestroyImmediate(tex);
            if (bad == 0) Debug.Log("[Contrast] ok " + where);
            return bad;
        }

        /// <summary>Overlaps and the no-scroll rule (Overlaps holds every picture to both).</summary>
        static void Strict(LifeHomeScreen screen, string where) => Overlaps(screen, where);

        /// <summary>The computer's own pages: those, and every text's contrast.</summary>
        static void StrictPc(LifeHomeScreen screen, string where)
        {
            Overlaps(screen, where);
            if (Contrast(screen, where) > 0) Fail(where + " a text under 4.5 to 1 (3 to 1 large) against its page");
        }

        /// <summary>A career with a lot in it: a car, stock everywhere, every club and both hidden shops known, a standing or two.</summary>
        static LifeState Computer2Career(bool crowded)
        {
            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            CarSpec spec = null;
            foreach (var c in CarCatalog.All)
                if (!c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarSpec.ToHp(c.hp) <= 170 &&
                    PSXRacing.OnFoot.CarShell.DefFor(c) != null) { spec = c; break; }
            s.cars.Clear();
            if (spec != null)
            {
                var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price);
                car.fuel = 40f;
                s.activeCar = car.id;
            }
            s.money = 9000;
            s.racingRep = 30f;
            s.streetRep = 30f;
            s.blInvited = false;
            Junkyard.RefreshStock(s);
            CarMarket.RefreshListings(s);
            CarMarket.RefreshLot(s);
            Clubs.Invite(s, Clubs.ById("japanese"), "preview");
            if (crowded)
            {
                foreach (var c in Clubs.All) Places.Learn(s, c, "preview");
                foreach (var p in Places.All)
                    if (!p.isPublic && p.kind != PlaceKind.Club) Places.Learn(s, p.id, "preview");
                foreach (var e in Events.All) if (e.street && !Events.Heard(s, e)) s.evHeard.Add(e.id);
            }
            Events.Post(s, 1, "US74 R1: BUCK (AMERICAN) WINS");
            Clubs.Post(s, 1, "JAPANESE CLUB: KENJI TAKES THE BOARD");
            Duty.lastNotice = null;
            Places.lastHeard = null;
            LifeSimManager.Save();
            return s;
        }

        static (string, object)[] F(params (string, object)[] f) => f;

        [MenuItem("PSX Racing/Preview Computer 2")]
        public static void CaptureComputer2()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "computer2");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            noScrollFails.Clear();
            contrastFails.Clear();
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight;
            try
            {
                HomeMenu.On = true;
                foreach (bool crowded in new[] { false, true })
                {
                    var s = Computer2Career(crowded);
                    string cz = crowded ? "full_" : "";
                    Debug.Log("[HomePcPreview] computer 2, " + (crowded ? "EVERY place known: " : "day one: ") + Places.Listed(s).Count + " places listed");
                    foreach (bool night in new[] { false, true })
                    {
                        LifeHomeScreen.PcNight = night;
                        string th = cz + (night ? "dark_" : "light_");
                        void Pc(string label, params (string, object)[] f) =>
                            LifeHomePreview.Shoot(outDir, th + label, "computer", sizes: Sizes, fields: f, probe: StrictPc);
                        LifeHomeScreen.PcOnline = true;
                        Pc("desktop", ("pcView", "desktop"));
                        Pc("start", ("pcView", "desktop"), ("pcStart", true));
                        Pc("start_programs", ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "programs"));
                        Pc("start_places", ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "places"));
                        Pc("start_settings", ("pcView", "desktop"), ("pcStart", true), ("pcStartSub", "settings"));
                        Pc("map", ("pcView", "map"));
                        if (crowded) Pc("map_page2", ("pcView", "map"), ("pcListPage", 1));
                        foreach (var id in new[] { "junkyard", "herald", "dealer", "mechanic", "paint", "tow", "taxi", "insurer", "club:japanese" })
                        {
                            if (crowded && id != "junkyard" && id != "herald") continue;
                            if (Places.ById(id) == null) continue;
                            Pc("site_" + id.Replace(":", "_"), ("pcView", "site"), ("pcPlace", id));
                        }
                        if (crowded && Relations.On) Pc("site_" + Relations.NightShiftId, ("pcView", "site"), ("pcPlace", Relations.NightShiftId));
                        LifeHomeScreen.PcOnline = false;
                        if (!crowded) Pc("dial", ("pcView", "map"), ("pcDialStep", 1));
                        LifeHomeScreen.PcOnline = true;
                    }
                    LifeHomeScreen.PcNight = false;
                    // The events pages keep their own dark look (round EVENTS-LOOK): the rule is checked, not the contrast.
                    if (!crowded)
                    {
                        LifeHomePreview.Shoot(outDir, "events_board", "computer", sizes: Sizes,
                            fields: F(("pcView", "site"), ("pcPlace", Places.BoardId)), probe: Strict);
                        LifeHomePreview.Shoot(outDir, "event_page", "computer", sizes: Sizes,
                            fields: F(("pcView", "site"), ("pcPlace", "event:rookie")), probe: Strict);
                    }
                    // The phone (the game's look: one theme).
                    void Ph(string label, params (string, object)[] f) =>
                        LifeHomePreview.Shoot(outDir, cz + label, "phone", sizes: Sizes, fields: f, probe: Strict);
                    Ph("phone_grid");
                    if (crowded) Ph("phone_grid_page2", ("phoneListPage", 1));
                    foreach (var id in new[] { "tow", "herald", "taxi", "junkyard", "insurer", "mechanic" })
                    {
                        if (crowded && id != "tow" && id != "taxi") continue;
                        if (Places.ById(id) == null) continue;
                        Ph("call_" + id, ("phonePlace", id));
                    }
                    if (!crowded) Ph("call_junkyard_from_page", ("phonePlace", "junkyard"), ("phoneFrom", "computer"));
                    if (crowded) Ph("call_tow_page2", ("phonePlace", "tow"), ("phoneOptPage", 1));
                    // The advert (the owner's third screenshot).
                    if (!crowded && s.newspaper.Count > 0)
                        LifeHomePreview.Shoot(outDir, "advert", "buy", sizes: Sizes,
                            fields: F(("buyTarget", s.newspaper[0]), ("phoneDoor", "market")), probe: Strict);
                }
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] COMPUTER 2 DONE, " + fails + " FAIL(s), NO-SCROLL " + noScrollFails.Count + ", CONTRAST " + contrastFails.Count);
            foreach (var l in noScrollFails) Debug.Log("[NoScroll] LIST " + l);
            foreach (var l in contrastFails) Debug.Log("[Contrast] LIST " + l);
        }

        /// <summary>
        /// The rule alone, over every house-menu page that can be opened from a
        /// plain career, at the four sizes. The log's [NoScroll] LIST lines are
        /// the pages that still need scrolling to reach a control.
        /// </summary>
        public static void CaptureNoScroll()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "noscroll");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            noScrollFails.Clear();
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, nightWas = LifeHomeScreen.PcNight;
            try
            {
                HomeMenu.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeHomeScreen.PcNight = false;
                var s = Computer2Career(false);
                var gc = s.ActiveCar != null ? F(("garageCarId", s.ActiveCar.id)) : null;
                void P(string label, string tab, (string, object)[] f = null, string calView = null) =>
                    LifeHomePreview.Shoot(outDir, label, tab, sizes: Sizes, fields: f, calView: calView, probe: (sc, w) => NoScroll(sc, w));
                P("main", "main");
                P("main_week", "main", null, "Week");
                P("main_month", "main", null, "Month");
                P("mycars", "garage");
                P("inventory", "inventory");
                P("computer_desktop", "computer", F(("pcView", "desktop")));
                P("computer_map", "computer", F(("pcView", "map")));
                P("computer_site_junkyard", "computer", F(("pcView", "site"), ("pcPlace", "junkyard")));
                P("computer_events_board", "computer", F(("pcView", "site"), ("pcPlace", Places.BoardId)));
                P("computer_event_page", "computer", F(("pcView", "site"), ("pcPlace", "event:rookie")));
                P("popup_no_eligible_car", "computer", F(("pcView", "site"), ("pcPlace", "event:eucup"), ("popupPreviewEvent", "eucup")));
                P("phone", "phone");
                P("phone_call_tow", "phone", F(("phonePlace", "tow")));
                if (s.newspaper.Count > 0) P("advert", "buy", F(("buyTarget", s.newspaper[0]), ("buyFrom", "market"), ("phoneDoor", "market")));
                P("classifieds", "market", F(("phoneDoor", "market")));
                P("car_menu", "carmenu", gc);
                P("car_specs", "specs", gc);
                P("car_service", "service", gc);
                P("car_paint", "paint", gc);
                P("car_tune", "tune", gc);
                P("car_setup", "setup", gc);
                P("car_inspect", "inspect", s.ActiveCar != null ? F(("inspectCarId", s.ActiveCar.id)) : null);
                P("toolbox", "toolbox", gc);
                P("stored_parts", "parts");
                P("stored_wheels", "wheels");
                P("tape_shelf", "tapes");
                P("eat", "eat");
                P("bills", "bills");
                P("job", "jobs");
                P("options", "options");
                P("rivals", "rivals");
                P("calendar", "calendar");
                P("video_store", "videostore");
                P("drive", "drive");
                P("book_a_race", "prerace");
                P("events", "events");
                P("event", "events", F(("evView", "rookie")));
                P("clubs", "club", F(("clubView", "")));
                P("club", "club", F(("clubView", "japanese")));
                HomeCalls.TaxiTo(s, "dealer", CarWhere.DealerName);
                P("dealer_by_cab", "dealer", F(("phoneDoor", "dealer")));
                P("yard_by_cab", "junkyard", F(("phoneDoor", "junkyard")));
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                LifeHomeScreen.PcNight = nightWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] NO-SCROLL DONE: " + noScrollFails.Count + " page/size failures");
            foreach (var l in noScrollFails) Debug.Log("[NoScroll] LIST " + l);
        }
    }
}

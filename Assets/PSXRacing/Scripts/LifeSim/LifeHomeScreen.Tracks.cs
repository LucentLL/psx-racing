using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// TRACK FILES (desktop-1224; the owner's slide 2 of 2026-12-24): the choice of a road on the home PC, in four windows that
    /// stand open together - the LIST of roads by kind, a PICTURE taken on the road, its SHAPE turning in space with the climbs
    /// on it, and the RACE SLIP that writes a race into this block of the diary. Picking a road opens its picture and its shape.
    ///
    /// The booking is the house page's own (LifeHomeScreen.RacePage.cs): the same hour, traffic, purse and rules; nothing here
    /// has a rule of its own. A road that can be raced both ways is one row, and WAY on its shape turns it round; a parking
    /// deck's three runs are one row the same way.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The road picked in the list (a row's own course), and which of its ways (0 = as listed).</summary>
        int trkAt = -1, trkWay, trkTab;
        static float trkYaw = 32f;
        TrackModel trkModel;
        bool trkHeld;
        static readonly string[] TrkPanes = { "trk:pic", "trk:map", "trk:slip", "trk:list" };

        static readonly (string label, System.Func<TrackCatalog.TrackDef, bool> takes)[] TrkKinds =
        {
            ("MOUNTAIN", t => t.stage && !t.IsDragEvent && !t.IsSprintVariant),
            ("SPRINTS", t => t.stage && !t.IsDragEvent && t.IsSprintVariant),
            ("DRAG", t => t.IsDragEvent),
            ("CITY", t => t.IsCityRace && !t.IsDeckRun && !t.IsDragEvent),
            ("DECKS", t => t.IsDeckRun),
        };

        /// <summary>One row a road: its other way, and a deck's other runs, are WAY.</summary>
        static bool TrkListed(int i)
        {
            if (!TrackCatalog.Offered(i)) return false;
            var t = TrackCatalog.At(i);
            if (t.IsRoam || t.Reversed) return false;
            if (t.IsSprintVariant && t.id.EndsWith("Rev") && TrackCatalog.TryIndexOf(t.id.Substring(0, t.id.Length - 3), out int f) && TrackCatalog.Offered(f)) return false;
            if (t.IsDeckRun)
                for (int k = 0; k < i; k++) if (TrackCatalog.Offered(k) && TrackCatalog.At(k).deckWay == t.deckWay) return false;
            return true;
        }

        static int TrkKindOf(TrackCatalog.TrackDef t)
        {
            for (int k = 0; k < TrkKinds.Length; k++) if (TrkKinds[k].takes(t)) return k;
            return 0;
        }

        static List<int> TrkOfKind(int kind)
        {
            var list = new List<int>();
            if (DragVisit.InMenu && TrkKindOf(TrackCatalog.Strip) == kind) list.Add(TrackCatalog.StripIndex);   // (first of its kind: LifeHomeScreen.DragPage.cs)
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrkListed(i) && TrkKindOf(TrackCatalog.At(i)) == kind) list.Add(i);
            return list;
        }

        /// <summary>The ways the road of a row can be raced, the row's own first.</summary>
        static List<int> TrkWays(int i)
        {
            var list = new List<int> { i };
            var t = TrackCatalog.At(i);
            if (t.IsDeckRun)
            {
                for (int k = 0; k < TrackCatalog.Count; k++) if (k != i && TrackCatalog.Offered(k) && TrackCatalog.At(k).deckWay == t.deckWay) list.Add(k);
                return list;
            }
            int twin = -1;
            if (t.IsSprintVariant) { if (TrackCatalog.TryIndexOf(t.id + "Rev", out int r) && TrackCatalog.Offered(r)) twin = r; }
            else twin = Blacklist.TwinOf(i);
            if (twin >= 0 && twin != i) list.Add(twin);
            return list;
        }

        static string TrkWayWord(int venue, int at)
        {
            var t = TrackCatalog.At(venue);
            if (t.IsDeckRun) return t.deckLeg == 1 ? "UP" : t.deckLeg == 2 ? "DOWN" : "UP & DOWN";
            return at == 0 ? "FORWARD" : "REVERSE";
        }

        /// <summary>The course on show: the row's, the way it is turned.</summary>
        int TrkVenue
        {
            get
            {
                var ways = TrkWays(trkAt);
                return ways[Mathf.Clamp(trkWay, 0, ways.Count - 1)];
            }
        }

        /// <summary>Point the list at a course: its row, its way and its kind.</summary>
        void TrkSeek(int venue)
        {
            if (venue == TrackCatalog.StripIndex && DragVisit.InMenu) { trkAt = venue; trkWay = 0; trkTab = TrkKindOf(TrackCatalog.Strip); return; }
            if (!TrackCatalog.Offered(venue)) venue = TrackCatalog.FirstOffered();
            trkAt = venue;
            trkWay = 0;
            if (!TrkListed(venue))
                for (int i = 0; i < TrackCatalog.Count; i++)
                {
                    if (!TrkListed(i)) continue;
                    int at = TrkWays(i).IndexOf(venue);
                    if (at < 0) continue;
                    trkAt = i;
                    trkWay = at;
                    break;
                }
            trkTab = TrkKindOf(TrackCatalog.At(trkAt));
        }

        /// <summary>The desk with TRACK FILES open and in front. <paramref name="venue"/> below 0 = the road it last showed.</summary>
        void PcOpenTracks(int venue)
        {
            if (venue >= 0 || trkAt < 0) TrkSeek(venue >= 0 ? venue : S.trackIndex);
            TrkOpen("trk:list");
            pcStart = false;
            pcView = "win";
            pcWinKey = "trk:list";
            tab = "computer";
            focusAfterRebuild = "trk_" + TrackCatalog.At(trkAt).id;
            Rebuild();
        }

        /// <summary>Its windows, those that were closed opened again; the one named in front.</summary>
        void TrkOpen(string front)
        {
            if (trkAt < 0 || trkAt == TrackCatalog.StripIndex && !DragVisit.InMenu) TrkSeek(S.trackIndex);
            foreach (string key in TrkPanes)
                if (pcWins.Find(k => k.key == key) == null)
                    pcWins.Add(new PcWin { key = key, group = "trk", icon = "tracks16", title = "Track Files", born = ++pcBorn });
            var f = pcWins.Find(k => k.key == front);
            PcRaise(f);
            PcWinsTrim(f);
        }

        void TrkPick(int row)
        {
            if (trkAt != row) trkWay = 0;
            trkAt = row;
            foreach (var k in new[] { "trk:pic", "trk:map", "trk:slip" })
                if (pcWins.Find(w => w.key == k) == null) { TrkOpen("trk:list"); break; }
            Rebuild();
        }

        void TrackPanePlace(PcWin k)
        {
            float dl = pcDeskR.x, dt = pcDeskR.y, dw = pcDeskR.width, dh = pcDeskR.height;
            void Put(float l, float t, float w, float h) { k.l = l; k.t = t; k.w = w; k.h = h; }
            if (dw < 1000f && !pcCompact)
            {
                // the CRT: the picture and the list at the left, clear of the icons; the shape and the slip at the right
                float r = dl + dw, split = r - 356f, li = dl + 138f;
                float picH = Mathf.Min((split - li - 6f) * 9f / 16f + 47f, dh - 384f);
                switch (k.key)
                {
                    case "trk:pic": Put(li, dt - 2f, split - li + 5f, picH); break;
                    case "trk:list": Put(li + 6f, dt - picH - 1f, split - li - 6f, Mathf.Min(436f, dh - picH - 1f)); break;   // (edge to edge: nothing of the desk in a hair's gap)
                    case "trk:map": Put(split, dt - 30f, r - split - 2f, dh * 0.5f - 24f); break;
                    default: Put(split + 4f, dt - dh * 0.5f - 10f, r - split - 8f, 248f); break;   // (the Scrap Bin stays in view under it)
                }
                return;
            }
            // a wide desk or a phone: three columns, nothing over anything
            float g = pcCompact ? 0f : 8f, a = Mathf.Floor(dw * 0.325f), b = Mathf.Floor(dw * 0.385f), c = dw - a - b - 2f * g;
            float slip = Mathf.Max(pcCompact ? 206f : 232f, dh * 0.45f);
            if (pcCompact)   // a phone's desk is low: the slip stands under the picture, the shape has the third column to itself
                switch (k.key)
                {
                    case "trk:list": Put(dl, dt, a, dh); return;
                    case "trk:pic": Put(dl + a + g, dt, b, dh - slip - g); return;
                    case "trk:map": Put(dl + a + b + 2f * g, dt, c, dh); return;
                    default: Put(dl + a + g, dt - dh + slip, b, slip); return;
                }
            switch (k.key)
            {
                case "trk:list": Put(dl, dt, a, dh); break;
                case "trk:pic": Put(dl + a + g, dt, b, dh); break;
                case "trk:map": Put(dl + a + b + 2f * g, dt, c, dh - slip - g); break;
                default: Put(dl + a + b + 2f * g, dt - dh + slip, c, slip); break;
            }
        }

        void BuildTrackPane(PcWin k)
        {
            if (trkAt < 0 || trkAt == TrackCatalog.StripIndex && !DragVisit.InMenu) TrkSeek(S.trackIndex);
            int venue = TrkVenue;
            var t = TrackCatalog.At(venue);
            const float Bar = 28f;
            string title = k.key == "trk:list" ? "Track Files" : k.key == "trk:pic" ? (EvTextW("Picture:  " + t.name, 20, true) * 0.87f <= k.w - 98f ? "Picture:  " : "") + t.name :   // (a long name stands without the word)
                           k.key == "trk:map" ? "Road Shape" : "Race Slip";
            float y = PcDeskFrame(title, k.l, k.t, k.w, k.h, Bar);
            k.drawn = k.h;
            float x = k.l + 9f, w = k.w - 18f, foot = k.t - k.h + 9f;
            switch (k.key)
            {
                case "trk:list": TrkList(x, y, w, foot); break;
                case "trk:pic": TrkPicture(t, x, y, w, foot); break;
                case "trk:map": TrkShape(venue, t, x, y, w, foot); break;
                default: TrkSlip(venue, t, x, y, w, foot); break;
            }
        }

        // =================== the list ===================

        void TrkList(float x, float y, float w, float foot)
        {
            const float TabH = 32f, G = 3f;
            // a tab is as wide as its word needs, so five stand in one row at one size
            float sum = 0f;
            var need = new float[TrkKinds.Length];
            for (int i = 0; i < need.Length; i++) { need[i] = EvTextW(TrkKinds[i].label, 20, true) + 6f; sum += need[i]; }
            float cx = x, spare = w - G * (need.Length - 1);
            for (int i = 0; i < need.Length; i++)
            {
                int kind = i;
                bool on = i == trkTab;
                float tw = spare * need[i] / sum;
                var b = PcButton("", cx, y, tw, TabH, on ? null : (UnityEngine.Events.UnityAction)(() => { trkTab = kind; focusAfterRebuild = "trkkind_" + kind; Rebuild(); }), 20,
                    on ? new Color(1f, 0.86f, 0.30f, 1f) : (Color?)null);
                b.gameObject.name = "Btn_trkkind_" + i;
                FitNoCut(PcText(TrkKinds[i].label, 20, -tw * 0.5f + 2f, 0f, tw - 4f, TabH, on ? PcOnBright : PcInk, TextAnchor.MiddleCenter, true, b.transform), tw - 10f);
                if (on) PcChosen(b);
                cx += tw + G;
            }
            y -= TabH + 6f;
            float boxH = y - foot;
            var box = PcRect(body, "TrkListBox", x, y, w, boxH, PcField);
            var rows = TrkOfKind(trkTab);
            int most = 1;
            for (int i = 0; i < TrkKinds.Length; i++) most = Mathf.Max(most, TrkOfKind(i).Count);   // (the rows do not change height from kind to kind)
            float rowH = Mathf.Clamp((boxH - 4f) / most, 24f, 38f);
            // the lengths stand in the list only where every name of the kind has the room beside them (the picture's window says them too)
            bool lens = true;
            foreach (int row in rows)
            {
                var t = TrackCatalog.At(row);
                if (EvTextW(TrkRowName(t), 17, true) + EvTextW(TrkLength(t), 20, false) + 36f > w) lens = false;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                int row = rows[i];
                var t = TrackCatalog.At(row); bool shut = t.strip && StripShut(out _) != DragWeather.Shut.No;   // (the drag strip in the rain)
                bool sel = row == trkAt;
                float ry = y - 2f - i * rowH, rw = w - 4f;
                Color face = sel ? PcNavy : PcNight ? (i % 2 == 0 ? PcFace : PcRowAlt) : i % 2 == 0 ? PcField : PcRowAlt;
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x + 2f, rw), ry), new Vector2(rw, rowH), () => TrkPick(row), 20, face);
                b.gameObject.name = "Btn_trk_" + t.id;
                var edge = b.transform.Find("Edge");
                if (edge != null) edge.gameObject.SetActive(false);
                Color ink = sel ? Color.white : PcInk;
                string len = !lens ? "" : shut ? "CLOSED" : TrkLength(t);
                float lw = lens ? Mathf.Ceil(EvTextW(len, 20, false)) + 4f : -12f;
                if (lens) PcText(len, 20, rw * 0.5f - lw - 6f, 0f, lw, rowH, sel ? Color.white : PcDim, TextAnchor.MiddleRight, false, b.transform);
                float nw = rw - lw - 26f;
                FitNoCut(PcText(TrkRowName(t) + (shut && !lens ? " (CLOSED)" : ""), 20, -rw * 0.5f + 8f, 0f, nw, rowH, ink, TextAnchor.MiddleLeft, sel, b.transform), nw);
            }
            PcBevel(box, false);
        }

        static string TrkLength(TrackCatalog.TrackDef t) => t.strip ? t.dragLabel : SpeedUnits.Distance(t.stage || t.IsCityRace || t.IsDragEvent ? t.RaceMeters : t.LengthM);

        /// <summary>The road's name as a row prints it: a deck's without the run it happens to be listed by.</summary>
        static string TrkRowName(TrackCatalog.TrackDef t)
        {
            int c = t.IsDeckRun ? t.name.LastIndexOf(':') : -1;
            return c > 0 ? t.name.Substring(0, c) : t.name;
        }

        // =================== the picture ===================

        /// <summary>The picture taken on the road (Resources/TrackPics, Editor/TrackPicShots), or null: a course's own, else its road's.</summary>
        static Texture2D TrkPhoto(TrackCatalog.TrackDef t)
        {
            foreach (string id in new[] { t.id, t.Reversed ? t.reverseOf : null, t.IsSprintVariant ? t.sprintOf : null })
            {
                if (string.IsNullOrEmpty(id)) continue;
                var tex = Resources.Load<Texture2D>("TrackPics/" + id);
                if (tex != null) return tex;
            }
            return null;
        }

        void TrkPicture(TrackCatalog.TrackDef t, float x, float y, float w, float foot)
        {
            float h = Mathf.Min(w * 9f / 16f, y - foot);
            var photo = TrkPhoto(t);
            float pw = pcCompact || photo == null ? w : Mathf.Min(w, h * 16f / 9f), px = x + (w - pw) * 0.5f;   // (a low window takes a strip out of the picture's middle; a map with its facts beside it needs the width)
            var frame = PcRect(body, "TrkPic", px, y, pw, h, new Color(0.03f, 0.04f, 0.06f, 1f));
            if (photo != null)
            {
                var go = new GameObject("TrkPhoto", typeof(RectTransform));
                go.transform.SetParent(frame, false);
                var ri = go.AddComponent<RawImage>();
                ri.texture = photo;
                ri.raycastTarget = false;
                var rt = ri.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(2f, 2f); rt.offsetMax = new Vector2(-2f, -2f);
                // the picture fills its frame: what is over at the sides or at the top is left off, nothing is stretched
                float want = (pw - 4f) / (h - 4f), has = photo.width / (float)photo.height;
                ri.uvRect = has > want ? new Rect((1f - want / has) * 0.5f, 0f, want / has, 1f) : new Rect(0f, (1f - has / want) * 0.5f, 1f, has / want);
            }
            else
            {
                // a city road has its map for a picture, and what it is beside it
                float side = h - 8f;
                RouteMap.Build(body, t, new Vector2(0.5f, 1f), new Vector2(px + 4f, y - 4f), side);
                float fx = px + side + 14f, fw = pw - side - 22f, fy = y - 8f;
                Color lab = new Color(0.62f, 0.78f, 0.80f, 1f);
                foreach (var kv in TrkFacts(t))
                {
                    if (fy - 48f < y - h) break;
                    FitNoCut(PcText(kv.Key, 20, fx, fy, fw, 22f, lab), fw);
                    FitNoCut(PcText(kv.Value, 20, fx, fy - 21f, fw, 24f, Color.white, bold: true), fw);
                    fy -= 50f;
                }
            }
            PcBevel(frame, false);
            y -= h + 8f;
            // Under it, where the window is tall enough: the road's facts, and its own words as far as whole lines go.
            if (photo != null && y - 24f >= foot)
            {
                var bits = new List<string>();
                foreach (var kv in TrkFacts(t)) bits.Add(kv.Value);
                FitNoCut(PcText(string.Join("   ·   ", bits.ToArray()), 20, x + 2f, y, w - 4f, 24f, PcInk, bold: true), w - 4f);
                y -= 28f;
            }
            if (y - 24f >= foot && !string.IsNullOrEmpty(t.blurb))
            {
                string words = t.blurb;
                while (words.Length > 0)
                {
                    var p = MenuKit.Para(body, words, 20, new Vector2(0.5f, 1f), new Vector2(x + 2f, y), out float used, TextAnchor.UpperLeft, PcDim, w - 4f);
                    var ol = p.GetComponent<Outline>();
                    if (ol != null) ol.enabled = false;
                    if (y - used >= foot) break;
                    KillNow(p);
                    int cut = words.TrimEnd('.', ' ').LastIndexOf(". ", System.StringComparison.Ordinal);   // whole sentences only
                    words = cut > 0 ? words.Substring(0, cut + 1) : "";
                }
            }
        }

        /// <summary>What a road is, in three short facts: the kind of race, how far, and the climb or the laps.</summary>
        static List<KeyValuePair<string, string>> TrkFacts(TrackCatalog.TrackDef t)
        {
            var list = new List<KeyValuePair<string, string>>();
            void Add(string k, string v) => list.Add(new KeyValuePair<string, string>(k, v));
            Add("KIND", RouteGeo.KindOf(t));
            Add("LENGTH", TrkLength(t));
            if (t.strip) Add("LANES", "FOUR LANES");
            if (t.loop && !t.IsDeckRun) Add("LAPS", t.laps + (t.laps == 1 ? " LAP" : " LAPS"));
            float climb = TrkClimbM(t);
            if (climb >= 8f) Add("CLIMB", SpeedUnits.Mph ? Mathf.RoundToInt(climb * 3.28084f / 10f) * 10 + " FT UP" : Mathf.RoundToInt(climb) + " M UP");
            return list;
        }

        static readonly Dictionary<string, float> trkClimbs = new Dictionary<string, float>();

        /// <summary>Highest less lowest of the part that is raced, metres (a city course's menu line is flat: 0).</summary>
        static float TrkClimbM(TrackCatalog.TrackDef t)
        {
            if (!t.stage) return 0f;
            if (trkClimbs.TryGetValue(t.id, out float v)) return v;
            var line = TrkLine(t, out _, out _);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in line) { lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); }
            v = line.Count > 1 ? hi - lo : 0f;
            trkClimbs[t.id] = v;
            return v;
        }

        /// <summary>The raced part of the road in the order it is driven, start to finish.</summary>
        static List<Vector3> TrkLine(TrackCatalog.TrackDef t, out bool loop, out int levels)
        {
            var pts = TrackCatalog.Sample(t, TrackCatalog.Spacing);
            levels = 0;
            loop = false;
            var run = new List<Vector3>();
            if (pts == null || pts.Count < 3) return run;
            if (t.IsDeckRun)
            {
                int at = 0;
                while (at < t.name.Length && char.IsDigit(t.name[at])) at++;
                int.TryParse(t.name.Substring(0, at), out levels);
                loop = true;
                return pts;
            }
            var e = RouteGeo.EndsOf(t, pts);
            loop = e.loop;
            if (e.loop) { if (e.dir < 0) pts.Reverse(); return pts; }
            for (int i = e.start; i != e.finish; i += e.dir) run.Add(pts[i]);
            run.Add(pts[e.finish]);
            return run;
        }

        // =================== the shape ===================

        void TrkShape(int venue, TrackCatalog.TrackDef t, float x, float y, float w, float foot)
        {
            float bh = pcCompact ? 38f : 34f;
            var ways = TrkWays(trkAt);
            bool times = TrackRecords.On && TrackRecords.HasBoard(t.id);
            float h = y - foot - bh - 5f;
            var field = PcRect(body, "TrkShape", x, y, w, h, new Color(0.02f, 0.05f, 0.09f, 1f));
            field.GetComponent<Image>().raycastTarget = true;
            var go = new GameObject("TrkModel", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(field, false);
            go.AddComponent<Canvas>();   // it is drawn anew every frame: the page around it is not
            trkModel = go.AddComponent<TrackModel>();
            trkModel.raycastTarget = false;
            var rt = trkModel.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w - 6f, h - 6f);
            trkModel.Set(TrkLine(t, out bool loop, out int levels), loop, levels, t.IsDeckRun && t.deckLeg == 2, w - 6f, h - 6f);
            trkModel.yaw = trkYaw;
            PcBevel(field, false);
            if (pcDrawFront)
            {
                var d = field.gameObject.AddComponent<PcDrag>();
                Vector2 last = default;
                d.begin = p => trkHeld = PcPoint(p, out last);
                d.move = p => { if (PcPoint(p, out var at)) { trkYaw -= (at.x - last.x) * 0.55f; last = at; } };
                d.end = () => trkHeld = false;
            }
            float half = times ? (w - 4f) * 0.5f : w, by = foot + bh;
            var b = PcButton("", x, by, half, bh, ways.Count > 1 ? (UnityEngine.Events.UnityAction)(() => { trkWay = (trkWay + 1) % ways.Count; Rebuild(); }) : null);
            b.gameObject.name = "Btn_trk_way";
            FitNoCut(PcText(ways.Count > 1 ? "WAY: " + TrkWayWord(venue, trkWay) : "ONE WAY ONLY", 20, -half * 0.5f + 4f, 0f, half - 8f, bh, ways.Count > 1 ? PcInk : PcDim,
                TextAnchor.MiddleCenter, true, b.transform), half - 8f);
            if (times)
            {
                var r = PcButton("", x + half + 4f, by, half, bh, () => OpenRecords(t.id, "computer"));
                r.gameObject.name = "Btn_trk_times";
                FitNoCut(PcText("TRACK TIMES", 20, -half * 0.5f + 4f, 0f, half - 8f, bh, PcInk, TextAnchor.MiddleCenter, true, r.transform), half - 8f);
            }
        }

        /// <summary>TRACK FILES is in front: the right stick turns the shape, it does not move a window.</summary>
        bool TrackHasStick => pcLive != null && pcLive.group == "trk" && trkModel != null;

        void TrackTick()
        {
            if (trkModel == null) return;
            float dt = Time.unscaledDeltaTime;
            var pad = Gamepad.current;
            float st = pad != null && TrackHasStick && !pcStart ? pad.rightStick.ReadValue().x : 0f;
            if (Mathf.Abs(st) > 0.25f) trkYaw -= st * 130f * dt;
            else if (!trkHeld) trkYaw += 14f * dt;
            trkYaw = Mathf.Repeat(trkYaw, 360f);
            trkModel.yaw = trkYaw;
            trkModel.run = Mathf.Repeat(trkModel.run + dt / 9f, 1f);
            trkModel.SetVerticesDirty();
        }

        // =================== the slip ===================

        void TrkSlip(int venue, TrackCatalog.TrackDef t, float x, float y, float w, float foot)
        {
            if (t.strip) { StripSlip(t, x, y, w, foot); return; }   // no booking and no purse: LifeHomeScreen.DragPage.cs
            float bh = pcCompact ? 40f : 42f, by = foot + bh;
            float room = y - by, name = EvTextW(t.name, 20, true) * 0.87f, line;   // (0.87: down to 17, the smallest letter)
            int cut = name > w - 8f ? t.name.IndexOf(" - ") : -1;   // a name too long for the slip stands on two lines
            string held = Clubs.HeldLine(S, venue);   // (clubs152: whose road it is)
            line = Mathf.Min(26f, (room - 48f - 10f) / ((cut > 0 ? 4f : 3f) + (held != null ? 1f : 0f)));
            var bookedNow = LifeRules.BookingAt(S, S.day, S.slotIndex);
            int hour = PreRaceHour(), traffic = PreRaceTraffic();
            int carry = TrafficLevels.VenueHasTraffic(t) ? traffic : -1;
            void Line(string k, string v, Color ink)
            {
                float kw = Mathf.Ceil(EvTextW(k, 20, false)) + 4f;
                PcText(k, 20, x + 2f, y, kw, line, PcDim);
                FitNoCut(PcText(v, 20, x + kw + 8f, y, w - kw - 12f, line, ink, TextAnchor.MiddleRight, true), w - kw - 12f);
                y -= line;
            }
            foreach (var part in cut > 0 ? new[] { t.name.Substring(0, cut), t.name.Substring(cut + 3) } : new[] { t.name })
            {
                FitNoCut(PcText(part, 20, x + 2f, y, w - 8f, line, PcAccentInk, bold: true), w - 8f);
                y -= line;
            }
            var tier = LifeRules.StreetTier(S.streetRep);
            Line("A WIN PAYS", MenuKit.Money(LifeRules.WinPrize[tier.idx]) + "  " + tier.name.ToUpperInvariant() + " TIER", PcInk);
            var beat = TrackRecords.On && TrackRecords.HasBoard(t.id) ? TrackRecords.ToBeat(S, t.id, TrackRecords.ClassOf(S.ActiveCar), out _) : null;
            if (beat != null) Line(beat.player ? "YOUR TIME" : "TO BEAT", TrackRecords.Clock(beat.ms) + (beat.player ? "" : "  " + beat.name), PcInk);
            else Line("ROAD", VenueNumbers(t).ToUpperInvariant(), PcInk);
            if (held != null) Line("HELD BY", held.Substring("HELD BY THE ".Length).Replace(" CLUB SINCE", ", SINCE"), Clubs.IsMember(S, Clubs.HolderOf(S, venue)) ? PcAccentInk : PcInk);
            y -= 4f;

            float half = (w - 5f) * 0.5f, sh = Mathf.Min(50f, y - by - 5f);
            if (bookedNow == null)
            {
                bool more = TimeOfDay.HoursIn(S.slotIndex).Length > 1;
                PcStepper("Btn_trk_time", TimeOfDay.At(hour).name, TimeOfDay.ClockWords(hour), x, y, half, sh, more ? () => { raceHourPick = TimeOfDay.StepHour(S.slotIndex, hour); Rebuild(); } : null);
                bool has = TrafficLevels.VenueHasTraffic(t);
                PcStepper("Btn_trk_traffic", "TRAFFIC", has ? TrafficLevels.Name(traffic) : "ROAD CLOSED", x + half + 5f, y, half, sh,
                    has ? () => { raceTrafficPick = TrafficLevels.Step(traffic); Rebuild(); } : null);
                bool raced = LifeRules.RacedToday(S), can = !raced && LifeRules.CanBookAt(S, S.day, S.slotIndex);
                PcButton(can ? "PUT IT ON THE CALENDAR" : raced ? "RACED TODAY, BACK TOMORROW" : "THIS BLOCK IS TAKEN", x, by, w, bh, can ? (UnityEngine.Events.UnityAction)(() =>
                {
                    S.trackIndex = venue;
                    LifeRules.Book(S, S.day, S.slotIndex, venue, false, hour, carry);
                    LifeSimManager.Save();
                    focusAfterRebuild = "trk_go";
                    Rebuild();
                    Toast("on the calendar for this block");
                }) : null, 20, can ? new Color(1f, 0.86f, 0.30f, 1f) : (Color?)null, can ? PcOnBright : (Color?)null).gameObject.name = "Btn_trk_book";
                return;
            }
            // a race is in this block already: which one, and the two things to do about it
            var due = PcRect(body, "TrkDue", x, y, w, sh, PcField);
            PcBevel(due, false);
            float dy = (sh - 44f) * 0.5f;
            FitNoCut(PcText("ON THE CALENDAR, " + TimeOfDay.Label(LifeRules.BookingHour(bookedNow)), 20, x + 8f, y - dy, w - 16f, 22f, PcDim), w - 16f);
            FitNoCut(PcText(TrackCatalog.At(bookedNow.trackIndex).name, 20, x + 8f, y - dy - 22f, w - 16f, 22f, PcInk, bold: true), w - 16f);
            PcButton("GO RACE IT", x, by, half, bh, () => { tab = "prerace"; Rebuild(); }, 20, new Color(1f, 0.86f, 0.30f, 1f), PcOnBright).gameObject.name = "Btn_trk_go";
            PcButton("CANCEL IT", x + half + 5f, by, half, bh, () =>
            {
                LifeRules.Unbook(S, S.day);
                LifeSimManager.Save();
                Rebuild();
                Toast("off the calendar");
            }).gameObject.name = "Btn_trk_strike";
        }

        /// <summary>A setting stepped by a press, in the desk's grey: its name small over its value.</summary>
        void PcStepper(string name, string caption, string value, float x, float y, float w, float h, System.Action act)
        {
            var b = PcButton("", x, y, w, h, act != null ? (UnityEngine.Events.UnityAction)(() => act()) : null);
            b.gameObject.name = name;
            float lh = Mathf.Min(23f, (h - 2f) * 0.5f), top = -(h - lh * 2f) * 0.5f;
            FitNoCut(PcText(caption, 20, -w * 0.5f + 4f, top, w - 8f, lh, PcDim, TextAnchor.MiddleCenter, false, b.transform), w - 8f);
            FitNoCut(PcText(value, 20, -w * 0.5f + 4f, top - lh, w - 8f, lh, act != null ? PcInk : PcDim, TextAnchor.MiddleCenter, true, b.transform), w - 8f);
        }
    }

    /// <summary>
    /// A road's shape in space: its line over a grid, a curtain from the road down to the ground where it climbs, the start, the
    /// finish and a dot that drives it the way it is raced. Drawn as one mesh of flat strips in the canvas; no camera, no model.
    /// A parking deck is its floor plan once a level, one over the other.
    /// </summary>
    public sealed class TrackModel : MaskableGraphic
    {
        /// <summary>Degrees it is turned, and where the dot is (0 to 1 of the way).</summary>
        public float yaw, run;
        readonly List<Vector3> pts = new List<Vector3>();
        readonly List<float> along = new List<float>();
        bool loop, deck;
        float w, h, top;

        const int Most = 200;

        public void Set(List<Vector3> line, bool isLoop, int levels, bool down, float width, float height)
        {
            Shape(line, isLoop, levels, down, width, height);
            SetVerticesDirty();
        }

        void Shape(List<Vector3> line, bool isLoop, int levels, bool down, float width, float height)
        {
            pts.Clear();
            along.Clear();
            w = width; h = height;
            loop = isLoop && levels == 0;
            deck = levels > 1;
            if (line == null || line.Count < 2) return;
            Vector3 lo = line[0], hi = line[0];
            foreach (var p in line) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            Vector3 mid = (lo + hi) * 0.5f;
            float r = 1f;
            foreach (var p in line) r = Mathf.Max(r, new Vector2(p.x - mid.x, p.z - mid.z).magnitude);
            float rise = hi.y - lo.y;
            // the climbs are drawn taller than they are, so a road that rises reads as one, but never as a wall
            float ky = rise > 2f ? Mathf.Min(6f, 0.42f * r / rise) / r : 0f;
            int copies = Mathf.Max(1, levels);
            int step = Mathf.Max(1, Mathf.CeilToInt(line.Count * copies / (float)Most));
            for (int c = 0; c < copies; c++)
                for (int i = 0; i < line.Count; i += step)
                {
                    float y = (line[i].y - lo.y) * ky;
                    if (levels > 1) y = (c + i / (float)line.Count) / levels * 0.7f;   // the ramp climbs a level a lap
                    pts.Add(new Vector3((line[i].x - mid.x) / r, y, (line[i].z - mid.z) / r));
                }
            if (levels == 0) pts.Add(new Vector3((line[line.Count - 1].x - mid.x) / r, (line[line.Count - 1].y - lo.y) * ky, (line[line.Count - 1].z - mid.z) / r));
            if (down) pts.Reverse();
            top = 0f;
            float sum = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) sum += Vector3.Distance(pts[i], pts[i - 1]);
                along.Add(sum);
                top = Mathf.Max(top, pts[i].y);
            }
        }

        const float Far = 3.6f;
        float cy, sy, ct, st, size, lift;

        Vector2 P(Vector3 p)
        {
            float x = p.x * cy + p.z * sy, z = p.z * cy - p.x * sy;
            float up = p.y * ct + z * st, depth = z * ct - p.y * st;
            float f = Far / (Far + depth);
            return new Vector2(x * f * size, up * f * size - lift);
        }

        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 near, Color32 low)
        {
            int n = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = near; v.position = a; vh.AddVert(v); v.position = b; vh.AddVert(v);
            v.color = low; v.position = c; vh.AddVert(v); v.position = d; vh.AddVert(v);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }

        static void Strip(VertexHelper vh, Vector2 a, Vector2 b, float t, Color32 c)
        {
            var d = b - a;
            float l = d.magnitude;
            if (l < 0.01f) return;
            d /= l;
            var s = new Vector2(-d.y, d.x) * (t * 0.5f);
            var e = d * (t * 0.35f);   // (a little over the joint, so a bend has no gaps)
            Quad(vh, a - e - s, b + e - s, b + e + s, a - e + s, c, c);
        }

        static void Mark(VertexHelper vh, Vector2 at, float half, Color32 c)
        {
            Quad(vh, at + new Vector2(-half - 2f, -half - 2f), at + new Vector2(half + 2f, -half - 2f), at + new Vector2(half + 2f, half + 2f), at + new Vector2(-half - 2f, half + 2f),
                new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255));
            Quad(vh, at + new Vector2(-half, -half), at + new Vector2(half, -half), at + new Vector2(half, half), at + new Vector2(-half, half), c, c);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (pts.Count < 2) return;
            float a = yaw * Mathf.Deg2Rad;
            cy = Mathf.Cos(a); sy = Mathf.Sin(a);
            float tilt = (top > 0.02f ? 30f : 46f) * Mathf.Deg2Rad;   // a flat road is looked at more from above
            ct = Mathf.Cos(tilt); st = Mathf.Sin(tilt);
            // The road turns inside a circle of 1: sized so that circle, at its nearest and with the highest point at its
            // farthest, stays inside the frame at every angle.
            float near = Far / (Far - ct), back = Far / (Far + ct);
            float below = st * near, above = Mathf.Max(st * back + top * ct * 0.95f, top * ct * near * 0.9f);
            size = Mathf.Min((w * 0.5f - 7f) / 1.09f, (h - 16f) / (below + above));
            if (deck) size *= 0.93f;   // (its corners stand high over the ground's circle, so nearer)
            lift = (above - below) * 0.5f * size;

            // the ground's grid, a disc's worth of it
            Color32 grid = new Color32(28, 110, 112, 150);
            const int N = 5;
            for (int i = -N; i <= N; i++)
            {
                float c = i / (float)N, half = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                if (half < 0.05f) continue;
                Strip(vh, P(new Vector3(c, 0f, -half)), P(new Vector3(c, 0f, half)), 1.2f, grid);
                Strip(vh, P(new Vector3(-half, 0f, c)), P(new Vector3(half, 0f, c)), 1.2f, grid);
            }
            int segs = pts.Count - 1;
            Color32 hiC = new Color32(60, 200, 190, 120), loC = new Color32(30, 90, 110, 40);
            if (top > 0.02f && !deck)
                for (int i = 0; i < segs; i++)
                {
                    var p = pts[i]; var q = pts[i + 1];
                    Quad(vh, P(p), P(q), P(new Vector3(q.x, 0f, q.z)), P(new Vector3(p.x, 0f, p.z)), hiC, loC);
                }
            Color32 dark = new Color32(0, 0, 0, 200), road = new Color32(255, 200, 60, 255);
            for (int i = 0; i < segs; i++) Strip(vh, P(pts[i]), P(pts[i + 1]), 6.5f, dark);
            for (int i = 0; i < segs; i++) Strip(vh, P(pts[i]), P(pts[i + 1]), 3.2f, road);
            if (loop) { Strip(vh, P(pts[segs]), P(pts[0]), 6.5f, dark); Strip(vh, P(pts[segs]), P(pts[0]), 3.2f, road); }
            if (!loop) Mark(vh, P(pts[segs]), 4.5f, new Color32(235, 50, 40, 255));
            Mark(vh, P(pts[0]), 4.5f, new Color32(255, 255, 255, 255));

            float want = run * along[segs];
            int k = 0;
            while (k < segs - 1 && along[k + 1] < want) k++;
            float t = Mathf.InverseLerp(along[k], along[k + 1], want);
            Mark(vh, P(Vector3.Lerp(pts[k], pts[k + 1], t)), 3f, new Color32(90, 255, 120, 255));
        }
    }
}

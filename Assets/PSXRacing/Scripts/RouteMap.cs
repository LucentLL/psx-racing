using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// Where a race starts, which way it runs and where it ends, read off the
    /// same centreline the picker's thumbnail and the race HUD's map draw. One
    /// answer for the menu's overhead map (<see cref="RouteMap"/>) and the
    /// start lines standing in Charlotte's free roam (City.CityRaceStarts), so
    /// the white dot on the map and the gate on the road are one place.
    /// </summary>
    public static class RouteGeo
    {
        public struct Ends
        {
            /// <summary>Index of the start line in the sampled list, -1 for
            /// a deck (a footprint, not a line).</summary>
            public int start;
            /// <summary>Index of the finish, -1 on a loop (the start is the
            /// finish).</summary>
            public int finish;
            /// <summary>+1 when the race runs up the list, -1 when it runs
            /// down it (a reverse twin borrows its forward twin's points).</summary>
            public int dir;
            public bool loop;
        }

        /// <summary>
        /// The ends of a venue on <paramref name="pts"/>
        /// (<c>TrackCatalog.Sample(def, Spacing)</c>). The same rules as the
        /// thumbnail's markers, except that a route with ends starts on its
        /// LINE rather than at the far end of the lead-in: a 60 m lead-in is
        /// a pixel on a map and a whole block on the street.
        /// </summary>
        public static Ends EndsOf(TrackCatalog.TrackDef def, List<Vector3> pts)
        {
            var e = new Ends { start = 0, finish = -1, dir = def.TurnedRound ? -1 : 1 };
            int n = pts.Count;
            if (n < 2) return e;
            if (def.IsDeckRun) { e.start = -1; e.loop = true; e.dir = 1; return e; }
            float sp = TrackCatalog.Spacing;
            if (def.IsSprintVariant)
            {
                e.start = Mathf.Clamp(Mathf.RoundToInt(def.sprintStartM / sp), 0, n - 1);
                e.finish = Mathf.Clamp(Mathf.RoundToInt(def.sprintFinishM / sp), 0, n - 1);
                e.dir = e.finish >= e.start ? 1 : -1;
                return e;
            }
            bool ends = def.drag || (def.stage && !def.loop) || (def.IsCityRace && !def.loop);
            if (!ends) { e.loop = true; return e; }
            int line = (def.stage || def.IsCityRace)
                ? Mathf.Clamp(Mathf.RoundToInt(def.stageStartLineM / sp), 0, n - 1) : 0;
            int fin = def.FinishIndex > 0 && def.FinishIndex < n ? def.FinishIndex : n - 1;
            if (def.TurnedRound) { e.start = fin; e.finish = line; e.dir = -1; }
            else { e.start = line; e.finish = fin; e.dir = 1; }
            return e;
        }

        /// <summary>
        /// The square of the world a map of this venue shows: centred on the
        /// route's bounding box, a little wider than its longer side (so the
        /// start dot is never on the frame) and never under 420 m (a parking
        /// deck is a 90 m rectangle; what a player wants to see is the blocks
        /// round it). The street bake (Editor/RouteMapBake) frames the same
        /// square, which is what lets the route be drawn over it.
        /// </summary>
        public static void Frame(TrackCatalog.TrackDef def, List<Vector3> pts, out Vector2 centre, out float spanM)
        {
            // A twin on its own road is drawn over its forward twin's baked picture (StreetKey, PhotoKey): that square.
            // The other carriageway is a block away at most, inside the frame's margin.
            if (def != null && def.ownRoad)
            {
                var f = TrackCatalog.At(TrackCatalog.IndexOf(def.reverseOf));
                if (f.id == def.reverseOf) pts = TrackCatalog.Sample(f, TrackCatalog.Spacing);
            }
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in pts)
            {
                lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                hi = Vector2.Max(hi, new Vector2(p.x, p.z));
            }
            centre = (lo + hi) * 0.5f;
            float side = Mathf.Max(hi.x - lo.x, hi.y - lo.y);
            spanM = Mathf.Max(side * 1.14f + 60f, 420f);
        }

        /// <summary>The key a venue's baked street picture is stored under
        /// (Resources/RouteMaps/key), or null for a venue with no streets
        /// round it (every MAIN venue: a stage has no city graph).</summary>
        public static string StreetKey(TrackCatalog.TrackDef def)
        {
            if (def == null || !def.IsCityRace) return null;
            if (def.IsDeckRun) return "deck_" + def.deckWay;
            return CheckpointFile.FileId(def.cityRoute);   // a twin on its own road shares its forward twin's picture
        }

        /// <summary>The key a venue's photograph from above is stored under
        /// (StreamingAssets/TrackMaps/key.jpg, Editor/TrackMapShots): the
        /// streets' key for a city race, else its scene's id - a reverse twin
        /// and a sprint cut from a loop share the loop's picture.</summary>
        public static string PhotoKey(TrackCatalog.TrackDef def)
        {
            if (def == null || def.IsRoam) return null;
            string street = StreetKey(def);
            if (street != null) return street;
            if (def.Reversed) return def.reverseOf;
            if (def.IsSprintVariant) return def.sprintOf;
            return def.id;
        }

        /// <summary>
        /// The start line in plan (x, z metres) and the way the race leaves
        /// it. False for a deck run (its line is inside the deck) and for a
        /// venue this edition does not carry.
        /// </summary>
        public static bool StartPose(TrackCatalog.TrackDef def, out Vector2 plan, out Vector2 heading)
        {
            plan = Vector2.zero; heading = Vector2.up;
            if (def == null || def.IsDeckRun || !Edition.Ships(def)) return false;
            var pts = TrackCatalog.Sample(def, TrackCatalog.Spacing);
            if (pts.Count < 4) return false;
            var e = EndsOf(def, pts);
            if (e.start < 0) return false;
            int n = pts.Count;
            int ahead = e.start + e.dir * 4;
            ahead = e.loop ? ((ahead % n) + n) % n : Mathf.Clamp(ahead, 0, n - 1);
            var a = pts[e.start];
            var b = pts[ahead];
            plan = new Vector2(a.x, a.z);
            var d = new Vector2(b.x - a.x, b.z - a.z);
            if (d.sqrMagnitude < 1e-4f) return false;
            heading = d.normalized;
            return true;
        }

        /// <summary>What kind of race this is, the way the card says it.</summary>
        public static string KindOf(TrackCatalog.TrackDef def)
        {
            if (def.IsDeckRun) return "DECK RUN";
            if (def.strip) return "DRAG STRIP";
            if (def.drag) return "DRAG";
            if (def.IsSprintVariant) return "SPRINT";
            if (def.loop) return "CIRCUIT RACE";
            return def.stage ? "STAGE" : "SPRINT";
        }
    }

    /// <summary>
    /// THE VIEW FROM ABOVE (owner, 2026-10-19: "When selecting races, I want it
    /// to show a view from above"). A square map of one venue for the menus:
    /// a dark ground under a faint grid at the scale bar's step, the streets
    /// round a city race (a picture baked once per route by
    /// Editor/RouteMapBake, because the menu must never parse the city), and
    /// over them the route itself as vector geometry - amber with a dark
    /// halo, arrows along it the way it is driven, a white start and a red
    /// finish - so it stays sharp at any picture height.
    /// </summary>
    public static class RouteMap
    {
        /// <summary>
        /// Build the map at <paramref name="topLeft"/> (anchored at
        /// <paramref name="anchor"/>), <paramref name="size"/> units square.
        /// Returns its frame. Never measures a rect (the stale-rect rule):
        /// everything inside is anchored to the frame's edges.
        /// </summary>
        public static RectTransform Build(Transform parent, TrackCatalog.TrackDef def, Vector2 anchor,
                                          Vector2 topLeft, float size)
            => Build(parent, def, null, anchor, topLeft, size);

        /// <summary>The same map for a route given as points (x, z metres in the city's frame) rather
        /// than read from the catalog: a course that is not a venue yet (the candidates' previews).</summary>
        public static RectTransform Build(Transform parent, TrackCatalog.TrackDef def, List<Vector3> given,
                                          Vector2 anchor, Vector2 topLeft, float size)
        {
            var frame = MenuKit.Rect(parent, "RouteMap", anchor, new Vector2(0f, 1f), topLeft,
                new Vector2(size, size), new Color(MenuKit.Accent.r, MenuKit.Accent.g, MenuKit.Accent.b, 0.85f));
            // Opaque: the amber frame behind it would tint a translucent
            // ground brown.
            var ground = MenuKit.Stretch(frame, "Ground", Vector2.zero, Vector2.one, 2f, 2f, 2f, -2f,
                new Color(0.050f, 0.056f, 0.072f, 1f));
            ground.gameObject.AddComponent<RectMask2D>();
            if (def == null || (given == null && !Edition.Ships(def))) return frame;

            var pts = given ?? TrackCatalog.Sample(def, TrackCatalog.Spacing);
            RouteGeo.Frame(def, pts, out var centre, out float span);

            // THE WHOLE CITY UNDER IT (owner, 2026-11-16: "It should be a
            // picture of the entire city, the track drawn over it, then zoomed
            // in to fit the track on screen"): every Charlotte venue - the
            // routes and the deck runs - is drawn on one map of the city
            // (CityMapTiles), framed on its route as sharp as the card is big.
            // Stages keep their photographs; PSX_TRACKMAP_CITY=0 is the
            // per-venue picture again.
            bool cityMap = def.IsCityRace && CityMapTiles.Enabled;
            if (cityMap) CityMapTiles.BeginCard();
            // Everything that zooms (the map, the grid and the route) sits in
            // one square stretched over the ground; the north and the scale
            // stay put over it.
            RectTransform content = ground;
            bool zoomIn = false;
            Vector2 wideCentre = centre;
            float wideSpan = span;
            if (cityMap)
            {
                var zgo = new GameObject("Zoom", typeof(RectTransform));
                zgo.transform.SetParent(ground, false);
                content = (RectTransform)zgo.transform;
                content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one;
                content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
                float screenH = MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride.y : Screen.height;
                float pxPerUnit = screenH / Mathf.Max(1f, MenuKit.DesignHeight);
                // THE ZOOM IN: the card opens on the whole city with the route
                // drawn on it and flies down to the route (RouteMapZoom), once
                // per venue - a page rebuilt by a button press shows it framed.
                zoomIn = RouteMapZoom.ShouldPlay(def.id + "/" + size.ToString("0"));
                if (zoomIn)
                {
                    wideCentre = CityMapTiles.CityCentre;
                    wideSpan = Mathf.Max(span * 4f, CityMapTiles.CitySpan * 0.75f);
                    // the city under the whole flight, each level where it is sharp
                    CityMapTiles.PlaceFlight(content, centre, span, wideCentre, wideSpan, (size - 4f) * pxPerUnit);
                }
                CityMapTiles.Place(content, centre, span, (size - 4f) * pxPerUnit);
            }

            // THE COURSE FROM ABOVE (owner, 2026-11-04: "Selecting/Previewing
            // track should display the actual top-down view of the map"): the
            // venue photographed straight down from the game's own world
            // (Editor/TrackMapShots), fetched the first time a card shows it.
            // Until it lands, and where a venue has none, the streets below.
            bool photo = !cityMap && Photo(ground, RouteGeo.PhotoKey(def), centre, span);

            // The streets: one baked picture per route, in this frame.
            string key = cityMap ? null : RouteGeo.StreetKey(def);
            var streets = key != null && !photo ? Resources.Load<Texture2D>("RouteMaps/" + key) : null;
            if (streets != null)
            {
                var go = new GameObject("Streets", typeof(RectTransform));
                go.transform.SetParent(ground, false);
                var img = go.AddComponent<RawImage>();
                img.texture = streets;
                img.color = StreetTint;
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }

            // On the city map the grid is a layer of its own under the route
            // (over the tiles), so the zoom can bring it in at the end.
            RouteMapGraphic grid = null;
            if (cityMap)
            {
                grid = Layer(content, "Grid", def, pts, centre, span, size - 4f);
                grid.drawRoute = false;
            }
            var g = Layer(content, "Route", def, pts, centre, span, size - 4f);
            if (cityMap)
            {
                g.drawGrid = false;
                if (zoomIn)
                {
                    // the route as the whole city's view draws it, faded out on the way down
                    var wide = Layer(ground, "RouteWide", def, pts, wideCentre, wideSpan, size - 4f);
                    wide.drawGrid = false;
                    var z = content.gameObject.AddComponent<RouteMapZoom>();
                    z.Begin(content, centre, span, wideCentre, wideSpan, size - 4f, wide, grid);
                }
            }

            // North, and how far a step of the grid is. Labels at the type
            // floor, inside the frame's corners.
            float step = RouteMapGraphic.GridStep(span);
            MenuKit.Label(ground, "N", MenuKit.MinLabelSize, new Vector2(1f, 1f), new Vector2(-10f, -6f),
                TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.9f), 30f, height: 26f, bold: true)
                .rectTransform.pivot = new Vector2(1f, 1f);
            if (size < 130f) return frame;   // a thumbnail: the words would be cut at its edge
            var scale = MenuKit.Label(ground, "GRID " + (SpeedUnits.Mph ? (step / 1609.344f).ToString("0.##") + " MI"
                                                         : step >= 1000f ? (step / 1000f).ToString("0.#") + " KM"
                                                                          : step.ToString("0") + " M"),
                MenuKit.MinLabelSize, new Vector2(0f, 0f), new Vector2(10f, 6f), TextAnchor.MiddleLeft,
                new Color(0.80f, 0.82f, 0.88f, 0.95f), size - 20f, height: 26f);
            scale.rectTransform.pivot = new Vector2(0f, 0f);
            return frame;
        }

        /// <summary>The baked streets are white with the class in the alpha;
        /// this is the grey they are shown in.</summary>
        static readonly Color StreetTint = new Color(0.62f, 0.64f, 0.70f, 1f);

        /// <summary>One RouteMapGraphic stretched over <paramref name="parent"/>, drawn in the square
        /// (centre, span) at <paramref name="units"/> across.</summary>
        static RouteMapGraphic Layer(RectTransform parent, string name, TrackCatalog.TrackDef def, List<Vector3> pts,
                                     Vector2 centre, float span, float units)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var g = go.AddComponent<RouteMapGraphic>();
            g.raycastTarget = false;
            g.Set(def, pts, centre, span, units);
            return g;
        }

        // ---- the photographs ------------------------------------------------

        /// <summary>Where the photographs live under StreamingAssets: files
        /// beside the player, not in its data file (the web one sits near
        /// GitHub's 100 MB limit), so a card fetches only its own.</summary>
        public const string PhotoFolder = "TrackMaps";
        /// <summary>Resources text: "key cx cz span" a line, the square each
        /// photograph frames, so a venue drawn in another venue's picture is
        /// drawn in register with it.</summary>
        public const string FramesResource = "TrackMapFrames";
        /// <summary>The photograph a shade under full, so the amber line
        /// over it is the brightest thing on the map.</summary>
        static readonly Color PhotoTint = new Color(0.86f, 0.86f, 0.86f, 1f);

        static Dictionary<string, Vector3> frames;
        static readonly Dictionary<string, Texture2D> photos = new Dictionary<string, Texture2D>();
        static readonly HashSet<string> fetching = new HashSet<string>();
        static readonly List<(string key, RawImage img)> waiting = new List<(string, RawImage)>();

        /// <summary>The square each photograph frames, or false when the
        /// venue has none.</summary>
        static bool FrameOf(string key, out Vector3 frame)
        {
            frame = default;
            if (frames == null)
            {
                frames = new Dictionary<string, Vector3>();
                var txt = Resources.Load<TextAsset>(FramesResource);
                if (txt != null)
                    foreach (var line in txt.text.Split('\n'))
                    {
                        var f = line.Trim().Split(' ');
                        if (f.Length < 4) continue;
                        var ci = System.Globalization.CultureInfo.InvariantCulture;
                        if (float.TryParse(f[1], System.Globalization.NumberStyles.Float, ci, out float cx) &&
                            float.TryParse(f[2], System.Globalization.NumberStyles.Float, ci, out float cz) &&
                            float.TryParse(f[3], System.Globalization.NumberStyles.Float, ci, out float sp) && sp > 1f)
                            frames[f[0]] = new Vector3(cx, cz, sp);
                    }
            }
            return key != null && frames.TryGetValue(key, out frame);
        }

        /// <summary>
        /// The photograph under <paramref name="ground"/>, cropped to this
        /// venue's square (centre, span) out of the one it was taken in.
        /// True when there is one to show - at once where the file is on
        /// disk (the PC player, the editor), when it lands in a browser.
        /// </summary>
        static bool Photo(RectTransform ground, string key, Vector2 centre, float span)
        {
            if (!FrameOf(key, out var f)) return false;
            var go = new GameObject("Photo", typeof(RectTransform));
            go.transform.SetParent(ground, false);
            var img = go.AddComponent<RawImage>();
            img.color = PhotoTint;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            // the venue's square inside the photograph's, in its 0..1
            float s = span / f.z;
            img.uvRect = new Rect((centre.x - span * 0.5f - (f.x - f.z * 0.5f)) / f.z,
                                  (centre.y - span * 0.5f - (f.y - f.z * 0.5f)) / f.z, s, s);
            var tex = PhotoTexture(key, img);
            img.texture = tex;
            img.enabled = tex != null;
            return true;
        }

        static string PhotoPath(string key) =>
            Application.streamingAssetsPath + "/" + PhotoFolder + "/" + key + ".jpg";

        /// <summary>
        /// The mountains' pictures were taken in the fall: orange ground with a dot of noise in every pixel, and the
        /// amber line of the road drowned in it. Half the size (each pixel the mean of four), under half the colour,
        /// darker, and with mips, so the line, the start and the finish are what the eye finds first.
        /// </summary>
        static Texture2D Calm(Texture2D t)
        {
            const float sat = 0.45f, dark = 0.80f;
            int w = t.width / 2, h = t.height / 2;
            if (w < 64 || h < 64) return t;
            var a = t.GetPixels32();
            var b = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * 2 * t.width + x * 2;
                    Color32 p = a[i], q = a[i + 1], r = a[i + t.width], s = a[i + t.width + 1];
                    float cr = (p.r + q.r + r.r + s.r) * 0.25f, cg = (p.g + q.g + r.g + s.g) * 0.25f, cb = (p.b + q.b + r.b + s.b) * 0.25f;
                    float l = 0.30f * cr + 0.59f * cg + 0.11f * cb;
                    b[y * w + x] = new Color32((byte)((l + (cr - l) * sat) * dark), (byte)((l + (cg - l) * sat) * dark),
                                               (byte)((l + (cb - l) * sat) * dark), 255);
                }
            var c = new Texture2D(w, h, TextureFormat.RGB24, true) { name = t.name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            c.SetPixels32(b);
            c.Apply(true, true);
            if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
            return c;
        }

        /// <summary>The picture, or null while a browser fetches it (the
        /// image is filled in when it lands, if its card is still up).</summary>
        static Texture2D PhotoTexture(string key, RawImage img)
        {
            if (photos.TryGetValue(key, out var have) && have != null) return have;
            string path = PhotoPath(key);
            if (!path.Contains("://"))
            {
                // a file on disk: read it now
                if (!System.IO.File.Exists(path)) return null;
                var t = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "TrackMap " + key, wrapMode = TextureWrapMode.Clamp };
                if (!t.LoadImage(System.IO.File.ReadAllBytes(path)))
                {
                    if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
                    return null;
                }
                t = Calm(t);
                photos[key] = t;
                return t;
            }
            waiting.Add((key, img));
            if (fetching.Add(key))
            {
                var req = UnityEngine.Networking.UnityWebRequestTexture.GetTexture(path, true);
                req.SendWebRequest().completed += _ =>
                {
                    Texture2D got = null;
                    try
                    {
                        if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                            got = UnityEngine.Networking.DownloadHandlerTexture.GetContent(req);
                        else Debug.LogWarning("[RouteMap] no photograph for " + key + ": " + req.error);
                    }
                    finally { req.Dispose(); fetching.Remove(key); }
                    if (got == null) return;
                    got.wrapMode = TextureWrapMode.Clamp;
                    photos[key] = got;
                    for (int i = waiting.Count - 1; i >= 0; i--)
                    {
                        if (waiting[i].key != key) continue;
                        var w = waiting[i].img;
                        waiting.RemoveAt(i);
                        if (w == null) continue;   // its card has gone
                        w.texture = got;
                        w.enabled = true;
                    }
                };
            }
            return null;
        }

        /// <summary>The line under a map, saying what the marks are.</summary>
        public static string LegendFor(TrackCatalog.TrackDef def)
        {
            if (def.IsDeckRun) return "AMBER: THE DECK";
            var e = RouteGeo.EndsOf(def, TrackCatalog.Sample(def, TrackCatalog.Spacing));
            return e.loop ? "START / FINISH: WHITE" : "START: WHITE  ·  FINISH: RED";
        }
    }

    /// <summary>
    /// The route, drawn as UI geometry inside its map's square: grid, halo,
    /// line, direction arrows, start and finish. Built once per page (the
    /// menu rebuilds on every press; the mesh is a few thousand quads).
    /// ExecuteAlways so the menu preview, which never enters play mode, sees
    /// it as the game does.
    /// </summary>
    [ExecuteAlways]
    public class RouteMapGraphic : MaskableGraphic
    {
        TrackCatalog.TrackDef def;
        List<Vector3> pts;
        /// <summary>The faint grid at the scale bar's step, and the route with its arrows and ends:
        /// both by default; the whole-city map draws them as two layers (the route zooms with the
        /// map, the grid stays over it).</summary>
        public bool drawGrid = true, drawRoute = true;
        Vector2 centre;
        float span = 1f, sizeUnits = 100f;

        static readonly Color32 Halo = new Color32(0, 0, 0, 230);
        static readonly Color32 Line = new Color32(247, 166, 35, 255);       // MenuKit.Accent
        static readonly Color32 Unraced = new Color32(247, 166, 35, 90);
        static readonly Color32 Arrow = new Color32(255, 246, 220, 255);
        static readonly Color32 StartCol = new Color32(255, 255, 255, 255);
        static readonly Color32 FinishCol = new Color32(255, 90, 70, 255);
        static readonly Color32 Grid = new Color32(120, 140, 170, 34);
        static readonly Color32 DeckFill = new Color32(247, 166, 35, 70);

        public void Set(TrackCatalog.TrackDef d, List<Vector3> p, Vector2 c, float s, float size)
        {
            def = d; pts = p; centre = c; span = Mathf.Max(1f, s); sizeUnits = size;
            SetVerticesDirty();
        }

        /// <summary>A round grid step: about a sixth of the map.</summary>
        public static float GridStep(float span)
        {
            float want = span / 6f;
            if (SpeedUnits.Mph)   // round parts of a mile
            {
                foreach (float s in new[] { 0.05f, 0.1f, 0.25f, 0.5f, 1f, 2f, 5f })
                    if (s * 1609.344f >= want) return s * 1609.344f;
                return 10f * 1609.344f;
            }
            foreach (float s in new[] { 50f, 100f, 200f, 250f, 500f, 1000f, 2000f, 2500f, 5000f })
                if (s >= want) return s;
            return 10000f;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (def == null || pts == null || pts.Count < 2) return;
            // Sized off what Set was told, not off rect (the stale-rect rule):
            // the graphic is stretched over a frame of exactly that size.
            float w = sizeUnits;
            float k = w / 400f;                 // line widths are written for a 400-unit map
            float half = w * 0.5f;
            Vector2 L(Vector3 p) => new Vector2((p.x - centre.x) / span * w, (p.z - centre.y) / span * w);

            // The grid, at round metres, through the world's own origin so it
            // does not slide when the frame does.
            float step = GridStep(span);
            if (drawGrid)
            {
                float x0 = Mathf.Ceil((centre.x - span * 0.5f) / step) * step;
                for (float gx = x0; gx < centre.x + span * 0.5f; gx += step)
                {
                    float lx = (gx - centre.x) / span * w;
                    Quad(vh, new Vector2(lx, -half), new Vector2(lx, half), 1f * k, Grid);
                }
                float z0 = Mathf.Ceil((centre.y - span * 0.5f) / step) * step;
                for (float gz = z0; gz < centre.y + span * 0.5f; gz += step)
                {
                    float lz = (gz - centre.y) / span * w;
                    Quad(vh, new Vector2(-half, lz), new Vector2(half, lz), 1f * k, Grid);
                }
            }
            if (!drawRoute) return;

            var e = RouteGeo.EndsOf(def, pts);
            int n = pts.Count;

            // A deck: its footprint, filled, outlined. No line to follow.
            if (def.IsDeckRun)
            {
                var poly = new List<Vector2>();
                foreach (var p in pts) poly.Add(L(p));
                var mid = Vector2.zero;
                foreach (var p in poly) mid += p;
                mid /= poly.Count;
                for (int i = 0; i + 1 < poly.Count; i++) Tri(vh, mid, poly[i], poly[i + 1], DeckFill);
                Polyline(vh, poly, 7f * k, Halo, closed: true);
                Polyline(vh, poly, 3f * k, Line, closed: true);
                return;
            }

            // The raced stretch, in the order it is driven.
            var raced = new List<Vector2>();
            var rest = new List<Vector2>();
            if (e.loop)
            {
                for (int i = 0; i <= n; i++)
                {
                    int idx = ((e.start + e.dir * i) % n + n) % n;
                    raced.Add(L(pts[idx]));
                }
            }
            else
            {
                for (int i = e.start; ; i += e.dir)
                {
                    raced.Add(L(pts[i]));
                    if (i == e.finish || i + e.dir < 0 || i + e.dir >= n) break;
                }
                // A sprint cut from a loop: the rest of the loop, faint, so
                // the cut reads as part of a circuit the player knows.
                if (def.IsSprintVariant)
                    foreach (var p in pts) rest.Add(L(p));
            }
            raced = Thin(raced, 1.2f * k);
            if (rest.Count > 1) { rest = Thin(rest, 1.2f * k); Polyline(vh, rest, 2f * k, Unraced, closed: true); }

            Polyline(vh, raced, 8f * k, Halo, closed: false);
            Polyline(vh, raced, 3.6f * k, Line, closed: false);

            // Arrows the way it is driven, evenly along the drawn length,
            // clear of the start and the finish marks.
            float total = 0f;
            for (int i = 1; i < raced.Count; i++) total += Vector2.Distance(raced[i - 1], raced[i]);
            float gap = Mathf.Max(46f * k, total / 14f);
            float nextAt = gap * 0.75f, run = 0f;
            for (int i = 1; i < raced.Count; i++)
            {
                Vector2 a = raced[i - 1], b = raced[i];
                float seg = Vector2.Distance(a, b);
                while (seg > 1e-4f && run + seg >= nextAt)
                {
                    float t = (nextAt - run) / seg;
                    if (nextAt < total - gap * 0.5f)
                        Chevron(vh, Vector2.Lerp(a, b, t), (b - a) / seg, 6.5f * k);
                    nextAt += gap;
                }
                run += seg;
            }

            // The ends: white start (red-ringed on a loop, where it is the
            // finish too), red finish.
            // A CHECKPOINT RACE (its route has a checkpoint file and PSX_CP_RACES is on): the gates as white dots with
            // a dark halo on the suggested line (the file's plan points: no city parse in the menu). A loop's lap line
            // is the start disc below.
            if (def.IsCityRace && !def.IsDeckRun && CheckpointFile.RacesOn && CheckpointFile.VenueAllowed(def.id))
            {
                var cpf = CheckpointFile.Load(def.cityRoute);
                var ch = CheckpointFile.ChainFor(cpf, def.Reversed);
                if (ch != null)
                    for (int g = 1; g < ch.cps.Length; g++)
                    {
                        var gp = L(new Vector3(ch.cps[g].x, 0f, ch.cps[g].z));
                        Disc(vh, gp, 5.2f * k, Halo); Disc(vh, gp, 3.4f * k, StartCol);
                    }
            }
            var s0 = raced[0];
            if (e.loop) { Disc(vh, s0, 9.5f * k, Halo); Disc(vh, s0, 8f * k, FinishCol); Disc(vh, s0, 5f * k, StartCol); }
            else
            {
                var f0 = raced[raced.Count - 1];
                Disc(vh, f0, 9f * k, Halo); Disc(vh, f0, 7f * k, FinishCol);
                Disc(vh, s0, 9f * k, Halo); Disc(vh, s0, 7f * k, StartCol);
            }
        }

        /// <summary>Drop points closer than <paramref name="minGap"/> to the
        /// last kept one: a 7 km stage at 4 m is 1,750 points on a 400-unit
        /// map, most of them on top of each other.</summary>
        static List<Vector2> Thin(List<Vector2> src, float minGap)
        {
            if (src.Count < 3) return src;
            var o = new List<Vector2>(src.Count / 2) { src[0] };
            for (int i = 1; i < src.Count - 1; i++)
                if ((src[i] - o[o.Count - 1]).sqrMagnitude >= minGap * minGap) o.Add(src[i]);
            o.Add(src[src.Count - 1]);
            return o;
        }

        static void Polyline(VertexHelper vh, List<Vector2> p, float width, Color32 col, bool closed)
        {
            int segs = closed ? p.Count : p.Count - 1;
            for (int i = 0; i < segs; i++) Quad(vh, p[i], p[(i + 1) % p.Count], width, col, cap: true);
        }

        /// <summary>One segment as a quad; <paramref name="cap"/> pushes both
        /// ends out by half the width so consecutive segments overlap at the
        /// joints instead of notching on a bend.</summary>
        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 col, bool cap = false)
        {
            var d = b - a;
            float m = d.magnitude;
            if (m < 1e-4f) return;
            d /= m;
            var nrm = new Vector2(-d.y, d.x) * (width * 0.5f);
            if (cap) { a -= d * (width * 0.5f); b += d * (width * 0.5f); }
            int i = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = a - nrm; vh.AddVert(v);
            v.position = a + nrm; vh.AddVert(v);
            v.position = b + nrm; vh.AddVert(v);
            v.position = b - nrm; vh.AddVert(v);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        static void Tri(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color32 col)
        {
            int i = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = a; vh.AddVert(v);
            v.position = b; vh.AddVert(v);
            v.position = c; vh.AddVert(v);
            vh.AddTriangle(i, i + 1, i + 2);
        }

        static void Disc(VertexHelper vh, Vector2 c, float r, Color32 col)
        {
            const int Sides = 16;
            int i0 = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = c; vh.AddVert(v);
            for (int s = 0; s <= Sides; s++)
            {
                float a = s * Mathf.PI * 2f / Sides;
                v.position = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                vh.AddVert(v);
            }
            for (int s = 0; s < Sides; s++) vh.AddTriangle(i0, i0 + 1 + s, i0 + 2 + s);
        }

        /// <summary>An arrowhead pointing along <paramref name="dir"/>, on a
        /// dark outline so it reads on the amber line.
        /// THE DRAG CARDS' ARROWS (tier1 11-23; the owner's batch-1 sheet: "the arrows point the wrong way" on CltD1 and
        /// CltD3): the head was drawn the right way, but 1.7 long on a 2.0 base it was all but equilateral, and on a
        /// diagonal line the eye read one of its back corners as the point - against the run. Now it is a slender
        /// head with a notch cut in its back (2.0 long, 1.5 wide), which has only one way to point.
        /// PSX_MAP_ARROW_OLD=1: the old head.</summary>
        static bool OldArrow = System.Environment.GetEnvironmentVariable("PSX_MAP_ARROW_OLD") == "1";
        static void Chevron(VertexHelper vh, Vector2 at, Vector2 dir, float size)
        {
            var side = new Vector2(-dir.y, dir.x);
            float o = size * 0.35f;
            if (OldArrow)
            {
                Tri(vh, at + dir * (size + o), at - dir * (size * 0.7f + o) + side * (size + o),
                    at - dir * (size * 0.7f + o) - side * (size + o), Halo);
                Tri(vh, at + dir * size, at - dir * size * 0.7f + side * size,
                    at - dir * size * 0.7f - side * size, Arrow);
                return;
            }
            void Head(float grow, Color32 col)
            {
                Vector2 tip = at + dir * (size * 1.1f + grow * 1.4f);
                Vector2 back = at - dir * (size * 0.9f + grow);
                Vector2 notch = at - dir * (size * 0.3f - grow * 0.4f);
                Vector2 l = back + side * (size * 0.75f + grow), r = back - side * (size * 0.75f + grow);
                Tri(vh, tip, l, notch, col);
                Tri(vh, tip, notch, r, col);
            }
            Head(o, Halo);
            Head(0f, Arrow);
        }
    }

    /// <summary>
    /// THE ZOOM IN (owner, 2026-11-16: "a picture of the entire city, the track drawn over it, then
    /// zoomed in to fit the track on screen"). A city venue's card opens on the whole of Charlotte with
    /// the route drawn on it, holds a beat, and flies down to the route's own frame in about a second:
    /// the scale eases in log space (so every halving of the view takes the same time), the centre
    /// glides from the city's middle to the route's. The route drawn for the wide view fades out as the
    /// zooming one grows into it; the grid fades in at the end. Plays once per venue and card size
    /// within a minute (the menus rebuild a page on every press, and a car stepped past must not
    /// replay it), never outside play mode (the preview tools photograph the framed card), and not
    /// with PSX_TRACKMAP_ZOOM=0.
    /// </summary>
    public class RouteMapZoom : MonoBehaviour
    {
        const float Hold = 0.25f, Fly = 1.1f;
        static readonly Dictionary<string, float> shown = new Dictionary<string, float>();

        RectTransform content;
        Vector2 centre, wideCentre;
        float span, wideSpan, units, t0;
        RouteMapGraphic wide, grid;
        bool done;

        /// <summary>The preview tools set this to build a card that opens on the whole city outside play
        /// mode, and pose it by hand (<see cref="Pose"/>).</summary>
        public static bool PreviewForce;

        /// <summary>The zoom at <paramref name="t"/> (0 = the whole city, 1 = the route framed).</summary>
        public void Pose(float t) => Apply(Mathf.Clamp01(t));

        public static bool ShouldPlay(string key)
        {
            if (PreviewForce) return true;
            if (!Application.isPlaying) return false;
            if (System.Environment.GetEnvironmentVariable("PSX_TRACKMAP_ZOOM") == "0") return false;
            float now = Time.unscaledTime;
            if (shown.TryGetValue(key, out float last) && now - last < 60f) { shown[key] = now; return false; }
            shown[key] = now;
            return true;
        }

        public void Begin(RectTransform c, Vector2 frameCentre, float frameSpan, Vector2 cityCentre, float citySpan,
                          float sizeUnits, RouteMapGraphic wideRoute, RouteMapGraphic gridLayer)
        {
            content = c; centre = frameCentre; span = Mathf.Max(1f, frameSpan);
            wideCentre = cityCentre; wideSpan = Mathf.Max(span, citySpan); units = sizeUnits;
            wide = wideRoute; grid = gridLayer;
            t0 = Time.unscaledTime;
            Apply(0f);
        }

        void Update()
        {
            if (done || content == null) return;
            float t = (Time.unscaledTime - t0 - Hold) / Fly;
            if (t >= 1f) { Apply(1f); done = true; return; }
            Apply(Mathf.Clamp01(t));
        }

        void Apply(float t)
        {
            float e = t * t * (3f - 2f * t);                      // smoothstep
            float viewSpan = Mathf.Exp(Mathf.Lerp(Mathf.Log(wideSpan), Mathf.Log(span), e));
            float k = span / viewSpan;
            content.localScale = new Vector3(k, k, 1f);
            // the route's own middle slides from where the whole city has it to the card's middle in a
            // straight line, so it never leaves the view on the way down
            content.anchoredPosition = (1f - e) * ((centre - wideCentre) / wideSpan * units);
            if (wide != null) wide.canvasRenderer.SetAlpha(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.75f, e)));
            if (grid != null) grid.canvasRenderer.SetAlpha(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1f, e)));
            if (t >= 1f)
            {
                content.localScale = Vector3.one;
                content.anchoredPosition = Vector2.zero;
                if (wide != null)
                {
                    if (Application.isPlaying) Destroy(wide.gameObject); else DestroyImmediate(wide.gameObject);
                    wide = null;
                }
                if (grid != null) grid.canvasRenderer.SetAlpha(1f);
            }
        }
    }
}

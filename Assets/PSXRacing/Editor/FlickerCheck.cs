using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE FLICKER CHECK (round FLICKER-1214, 2026-12-14; the owner on PC122: "This building texture is
    /// flickering." and "Lights flicker during races (mostly headlights of cars)").
    ///
    ///   -executeMethod PSXRacing.EditorTools.FlickerCheck.Find   (edit mode, -nographics)
    ///     where he stood: every point of the roads named PSX_FLK_ROAD (default "485") whose nearest restaurant
    ///     is a STACK BURGER PSX_FLK_KM (4.87) km off by the minimap's own GPS route, and the long buildings
    ///     within PSX_FLK_NEAR (220) m of those points. Out: city_flickfind.txt, city_flicktargets.txt.
    ///   -executeMethod PSXRacing.EditorTools.FlickerCheck.Run    (play mode, batch WITH graphics, silent)
    ///     PSX_FLK_MODE=bld: free roam at night in rain, the car parked at PSX_FLK_POSE ("x,z,hdg"), the chase
    ///     view; PSX_FLK_SECS game seconds at 30 frames a second. Every frame is drawn as the game draws it (A)
    ///     and again with the far buildings switched off (P); the box PSX_FLK_BOX ("cx,cz,ux,uz,hu,hv,h") is
    ///     projected and its pixels' mean colour logged for both, with the fade table's shares of the box's
    ///     tile, the far buildings' counters, the far plane and the edge band. A LOOK CHANGE is a frame whose
    ///     box colour moved by PSX_FLK_STEP (10) levels from the frame before.
    ///     Out: PSX_FLK_OUT (frames f_*.jpg, state.csv, summary.txt).
    /// </summary>
    public static class FlickerCheck
    {
        internal static StringBuilder log = new StringBuilder();
        internal static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }
        internal static float EnvF(string n, float d) => float.TryParse(Env(n, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : d;
        internal static string ProjectDir => Path.GetDirectoryName(Application.dataPath);
        internal static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[Flicker] " + s); }

        // the offline tools' projection (tools/city/lib/canopygrid.mjs)
        const double Lat0 = 35.18456015184093, Lon0 = -80.81770185962013, MLat = 111132.0;
        static string LatLon(Vector2 p)
        {
            double mLon = 111320.0 * System.Math.Cos(Lat0 * System.Math.PI / 180.0);
            return (Lat0 + p.y / MLat).ToString("0.000000", Inv) + "," + (Lon0 + p.x / mLon).ToString("0.000000", Inv);
        }

        internal static float BoxDist(Vector2 p, Vector2 c, Vector2 u, float hu, float hv) => DistToBox(p, c, u, hu, hv);

        static float DistToBox(Vector2 p, Vector2 c, Vector2 u, float hu, float hv)
        {
            var v = new Vector2(-u.y, u.x);
            var d = p - c;
            float a = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, u)) - hu), b = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, v)) - hv);
            return Mathf.Sqrt(a * a + b * b);
        }

        public static void Find()
        {
            log = new StringBuilder();
            var map = CityMap.Get();
            if (map == null) { Line("FAIL charlotte_city.bytes missing"); WriteFind(); return; }
            string road = Env("PSX_FLK_ROAD", "485");
            float km = EnvF("PSX_FLK_KM", 4.87f), tol = EnvF("PSX_FLK_TOL", 90f), near = EnvF("PSX_FLK_NEAR", 220f);
            float minLong = EnvF("PSX_FLK_LONG", 100f);
            var buildings = CityBuildings.Precompute(map);
            var food = new List<(byte kind, Vector2 pos)>();
            int lots = 0;
            foreach (var kv in buildings) foreach (var b in kv.Value) { lots++; if (CityProps.IsFood(b.kind)) food.Add((b.kind, b.pos)); }
            var names = new SortedDictionary<string, float>();
            var roadEdges = new List<CityMap.Edge>();
            foreach (var e in map.edges)
            {
                if (e.name == null || e.name.IndexOf(road, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                names[e.name + (e.link ? " (link)" : "") + " cls " + e.cls] = (names.TryGetValue(e.name + (e.link ? " (link)" : "") + " cls " + e.cls, out float l) ? l : 0f) + e.length;
                if (!e.link) roadEdges.Add(e);
            }
            Line($"FLICKER FIND: roads named *{road}*, nearest restaurant a STACK BURGER {km:0.00} km by the GPS route (+/- {tol:0} m); graph {map.graphHash:x8}; {map.footprints.Length} footprints, {lots} lots, {food.Count} restaurants; core (footprintBounds) x {map.footprintBounds.xMin:0}..{map.footprintBounds.xMax:0} z {map.footprintBounds.yMin:0}..{map.footprintBounds.yMax:0}");
            foreach (var kv in names) Line($"  road '{kv.Key}': {kv.Value / 1000f:0.0} km");
            // CITY-WIDE: the buildings with two drawings (a shed's tile draws its own walls; its far proxy was the atlas's)
            CityMeshes.ShedCensus(map, out int sheds, out int storeyed, out int outsideCore);
            Line($"CITY-WIDE: {sheds} sheds draw their own walls in their tile (LOW-RISE CLASSES); {storeyed} of them carry a brick or mid style (the far proxy's atlas look is storeys and night windows), {sheds - storeyed} a curtain-wall style (the proxy's is the stone column); {outsideCore} stand outside the core (their tile's copy never steps out for the proxy). The far proxy wears the shed's own walls: {(CityMeshes.ProxyShedLook ? "YES (PSX_CITY_PROXYSHED on): 0 buildings with two drawings" : "NO (PSX_CITY_PROXYSHED=0): " + sheds + " buildings with two drawings")}");
            var gps = new MinimapGps();
            var spots = new List<(CityMap.Edge e, float s, Vector2 p, float total, Vector2 food)>();
            foreach (var e in roadEdges)
                for (float s = 0f; s <= e.length; s += 20f)
                {
                    var p = e.PointAt(s);
                    float best = float.MaxValue; int bi = -1;
                    for (int i = 0; i < food.Count; i++) { float d = (food[i].pos - p).sqrMagnitude; if (d < best) { best = d; bi = i; } }
                    if (bi < 0 || food[bi].kind != CityProps.Burger) continue;
                    float straight = Mathf.Sqrt(best);
                    if (straight > km * 1000f + tol || straight < 800f) continue;
                    var tg = e.TangentAt(s); var right = new Vector2(tg.y, -tg.x);
                    // the car stood on the grass beside the road: either side
                    foreach (float off in new[] { 0f, e.HalfMax + 8f, -(e.HalfMax + 8f) })
                    {
                        if (!gps.Solve(map, p + right * off, food[bi].pos) || !gps.Valid) continue;
                        if (Mathf.Abs(gps.Total - km * 1000f) > tol) continue;
                        spots.Add((e, s, p + right * off, gps.Total, food[bi].pos));
                        break;
                    }
                }
            Line($"{spots.Count} points on {roadEdges.Count} edges fit the GPS distance");
            // the long buildings near them
            var seenF = new HashSet<int>(); var seenL = new HashSet<long>();
            var cands = new List<string>();
            var targets = new StringBuilder();
            float DRoad(Vector2 c, Vector2 u, float hu, float hv, out Vector2 atRoad, out CityMap.Edge on, out float onS)
            {
                float bd = float.MaxValue; atRoad = c; on = null; onS = 0f;
                foreach (var e in roadEdges)
                    for (float s = 0f; s <= e.length; s += 10f)
                    {
                        var q = e.PointAt(s);
                        if (Mathf.Abs(q.x - c.x) > 600f || Mathf.Abs(q.y - c.y) > 600f) continue;
                        float d = DistToBox(q, c, u, hu, hv) - e.HalfMax;
                        if (d < bd) { bd = d; atRoad = q; on = e; onS = s; }
                    }
                return bd;
            }
            void Target(string id, Vector2 c, Vector2 u, float hu, float hv, float h, float dRoad, Vector2 atRoad, Vector2 spot)
            {
                // his view: the car on the grass on the FAR side of the road from the building, square to it, the
                // building's end a little right of the middle of the frame
                var v = new Vector2(-u.y, u.x);
                var toSpot = spot - c;
                float side = Vector2.Dot(toSpot, v) >= 0f ? 1f : -1f;
                var n = v * side;                                   // from the building toward the road and the car
                float along = Mathf.Clamp(Vector2.Dot(toSpot, u), -hu + 25f, hu - 25f);
                float standOff = hv + Mathf.Max(60f, Vector2.Dot(toSpot, n) - hv);
                var car = c + u * along + n * standOff;
                float hdg = Mathf.Repeat(Mathf.Atan2(-n.x, -n.y) * Mathf.Rad2Deg, 360f);
                targets.AppendLine(string.Format(Inv, "{0}\tpose={1:0.0},{2:0.0},{3:0.0}\tbox={4:0.0},{5:0.0},{6:0.0000},{7:0.0000},{8:0.0},{9:0.0},{10:0.0}\tdroad={11:0}\tspot={12:0.0},{13:0.0}",
                    id, car.x, car.y, hdg, c.x, c.y, u.x, u.y, hu, hv, h, dRoad, spot.x, spot.y));
            }
            foreach (var sp in spots)
            {
                int tx0 = Mathf.FloorToInt((sp.p.x - near) / CityMap.FootCell), tx1 = Mathf.FloorToInt((sp.p.x + near) / CityMap.FootCell);
                int tz0 = Mathf.FloorToInt((sp.p.y - near) / CityMap.FootCell), tz1 = Mathf.FloorToInt((sp.p.y + near) / CityMap.FootCell);
                for (int tz = tz0 - 1; tz <= tz1 + 1; tz++)
                    for (int tx = tx0 - 1; tx <= tx1 + 1; tx++)
                    {
                        var list = map.FootprintsInTile(tx, tz);
                        if (list != null)
                            foreach (int fi in list)
                            {
                                var f = map.footprints[fi];
                                if (f.pts == null || f.pts.Length < 3 || seenF.Contains(fi)) continue;
                                if (2f * f.hu < minLong) continue;
                                if (DistToBox(sp.p, f.centre, f.u, f.hu, f.hv) > near) continue;
                                seenF.Add(fi);
                                float dr = DRoad(f.centre, f.u, f.hu, f.hv, out var atRoad, out var on, out float onS);
                                int ftx = Mathf.FloorToInt(f.centre.x / CityMeshes.TileSize), ftz = Mathf.FloorToInt(f.centre.y / CityMeshes.TileSize);
                                bool core = map.footprintBounds.Contains(new Vector2(ftx * CityMeshes.TileSize, ftz * CityMeshes.TileSize)) && map.footprintBounds.Contains(new Vector2((ftx + 1) * CityMeshes.TileSize, (ftz + 1) * CityMeshes.TileSize));
                                cands.Add($"  FOOTPRINT f{fi}: {2f * f.hu:0} x {2f * f.hv:0} m, h {f.h:0.0}, style {f.style} use {f.use} mat {f.mat} gable {f.gable} hidden {f.hidden} part {f.part} outline {f.outline} prop {f.propKind} replaced {f.replaced}; centre ({f.centre.x:0.0},{f.centre.y:0.0}) lat/lon {LatLon(f.centre)}; tile {ftx},{ftz} ({(core ? "in the core: covered" : "outside the core: NOT covered")}); {dr:0} m from the carriageway of e{(on != null ? on.index : -1)} '{(on != null ? on.name : "")}' at s {onS:0}; GPS spot ({sp.p.x:0},{sp.p.y:0}) {sp.total:0} m");
                                if (!f.hidden) Target("f" + fi, f.centre, f.u, f.hu, f.hv, f.h, dr, atRoad, sp.p);
                            }
                        if (buildings.TryGetValue(((long)tx << 24) ^ (tz & 0xFFFFFF), out var ll))
                            for (int li = 0; li < ll.Count; li++)
                            {
                                var b = ll[li];
                                long lk = ((long)tx << 40) ^ ((long)(tz & 0xFFFFF) << 20) ^ (long)li;
                                if (Mathf.Max(b.w, b.d) < minLong * 0.5f || seenL.Contains(lk)) continue;
                                var u = new Vector2(Mathf.Cos(b.yaw), -Mathf.Sin(b.yaw));
                                if (DistToBox(sp.p, b.pos, u, b.w * 0.5f, b.d * 0.5f) > near) continue;
                                seenL.Add(lk);
                                float dr = DRoad(b.pos, u, b.w * 0.5f, b.d * 0.5f, out var atRoad, out var on, out float onS);
                                cands.Add($"  LOT tile {tx},{tz} #{li}: {b.w:0} x {b.d:0} m, h {b.h:0.0}, style {b.style} kind {b.kind} gable {b.gable}; centre ({b.pos.x:0.0},{b.pos.y:0.0}) lat/lon {LatLon(b.pos)}; {dr:0} m from the carriageway of e{(on != null ? on.index : -1)}; GPS spot ({sp.p.x:0},{sp.p.y:0}) {sp.total:0} m");
                                Target("lot" + tx + "_" + tz + "_" + li, b.pos, u, b.w * 0.5f, b.d * 0.5f, b.h, dr, atRoad, sp.p);
                            }
                    }
            }
            Line($"{cands.Count} long buildings (footprints of {minLong:0} m or more, lots of {minLong * 0.5f:0} m or more) within {near:0} m of those points:");
            foreach (var c in cands) Line(c);
            // the stretches, for the record
            int shown = 0;
            foreach (var sp in spots) { if (shown++ % 6 == 0) Line($"  spot e{sp.e.index} '{sp.e.name}' s {sp.s:0} at ({sp.p.x:0},{sp.p.y:0}) lat/lon {LatLon(sp.p)}: GPS {sp.total:0} m to the burger at ({sp.food.x:0},{sp.food.y:0})"); }
            File.WriteAllText(Path.Combine(ProjectDir, "city_flicktargets.txt"), targets.ToString());
            WriteFind();
        }

        static void WriteFind() => File.WriteAllText(Path.Combine(ProjectDir, "city_flickfind.txt"), log.ToString());

        // ------------------------------------------------------------------
        public static void Run()
        {
            log = new StringBuilder();
            EditionParking.RecoverIfNeeded();
            TitleScreen.Skip = true;
            ToolWatchdog.Arm("FlickerCheck", 40f, Path.Combine(ProjectDir, "PSXRacing_flicker.txt"));
            // PSX_FLK_MIP=3: every texture three steps smaller, for a card that holds other programs too (no lamp reads one)
            float mip = EnvF("PSX_FLK_MIP", 0f); if (mip > 0f) QualitySettings.globalTextureMipmapLimit = Mathf.RoundToInt(mip);
            string mode = Env("PSX_FLK_MODE", "bld");
            bool raced = mode == "race" || mode == "still";
            string venue = raced ? Env("PSX_FLK_VENUE", "UptownLoop") : "Charlotte";
            if (!TrackCatalog.TryIndexOf(venue, out int v)) { Line("FAIL no venue " + venue); Finish(1); return; }
            int s = TrackCatalog.SceneIndex(v);
            var scenes = EditorBuildSettings.scenes;
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path)) { Line("FAIL scene not built: " + venue); Finish(1); return; }
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = v;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Night;
            RaceHandoff.WeatherOverride = System.Enum.TryParse(Env("PSX_FLK_WEATHER", "Rain"), true, out Weather wx) ? (int)wx : (int)Weather.Rain;
            RaceHandoff.StartFuelPct = 100f;
            RaceHandoff.CalendarDay = Mathf.RoundToInt(EnvF("PSX_FLK_DAY", 348f));
            var cars = CarCatalog.All;
            if (raced)
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(EnvF("PSX_FLK_RIVALS", 5f)), 1, 7);
                if (cars.Count > n + 1)
                {
                    RaceHandoff.CarSpecId = cars[0].id;
                    var ids = new List<string>(); var sk = new List<string>();
                    for (int i = 1; i <= n; i++) { ids.Add(cars[i].id); sk.Add((1.0f - 0.01f * i).ToString("0.00", Inv)); }
                    RaceHandoff.OpponentSpecIds = string.Join(";", ids);
                    RaceHandoff.OpponentSkills = string.Join(";", sk);
                }
            }
            else
            {
                RaceHandoff.FreeRoam = true;
                if (cars.Count > 0) RaceHandoff.CarSpecId = cars[0].id;
            }
            // PSX_FLK_BAKE=<a built game's StreamingAssets\CityTiles>: the city off THAT bake, as the game he played
            // loads it (with PSX_TILECACHE=1 and PSX_TILECACHE_DIR set to the same folder): the bake's own stamp
            // is taken as this editor's, so the tiles are the build's whatever this checkout would bake
            string bake = Env("PSX_FLK_BAKE", "");
            if (bake.Length > 0 && File.Exists(Path.Combine(bake, "manifest.txt")))
            {
                string fp = null;
                foreach (var ln in File.ReadLines(Path.Combine(bake, "manifest.txt"))) { if (ln.StartsWith("fingerprint=")) { fp = ln.Substring(12).Trim(); break; } }
                if (fp != null) { CityTileCache.EditorFingerprint = () => fp; CityTileCache.Reset(); Line("bake " + bake + " taken as this editor's (stamp " + fp.Substring(0, 12) + ")"); }
            }
            Rows();
            // PSX_FLK_GUARD=0: the fade table's guard off for this run (the OLD side of the long-jump test)
            if (Env("PSX_FLK_GUARD", "1") == "0") CityTileFade.Guard = false;
            FlickerCheckRunner.OutDir = Env("PSX_FLK_OUT", Path.Combine(ProjectDir, "Flicker", mode));
            try { if (Directory.Exists(FlickerCheckRunner.OutDir)) Directory.Delete(FlickerCheckRunner.OutDir, true); } catch (System.Exception) { }
            Directory.CreateDirectory(FlickerCheckRunner.OutDir);
            Line("FLICKER " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " mode " + mode + " venue " + venue + " weather " + (Weather)RaceHandoff.WeatherOverride +
                 (Application.isBatchMode ? " (hidden)" : " (watched)") + " profile " + (PlatformProfile.PC ? "PC" : "not PC") + " tile cache " + (CityTileCache.On ? "ON" : "off"));
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>PSX_FLK_ROWS="lampstreak:1 roadeven:1": the owner's LAB rows as his log names them, put in before play
        /// (a test run reads no saved row); the load's own "[Lab] ... rows are not at their default" line says what stands.</summary>
        static void Rows()
        {
            string spec = Env("PSX_FLK_ROWS", "");
            if (spec.Length == 0) return;
            LabSwitches.Boot(true);
            int set = 0; var odd = new StringBuilder();
            foreach (var one in spec.Split(new[] { ' ', ',' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = one.Split(':');
                var row = LabSwitches.Find(kv[0]);
                if (row != null && LabSwitches.Set(row, kv.Length < 2 || kv[1] != "0", false)) set++; else odd.Append(' ').Append(kv[0]);
            }
            LabSwitches.ApplyPending();
            Line("LAB rows put in: " + set + (odd.Length > 0 ? "; not taken:" + odd : ""));
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("FlickerCheckRunner").AddComponent<FlickerCheckRunner>();
        }

        internal static void Finish(int code)
        {
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_flicker.txt"), log.ToString());
            if (FlickerCheckRunner.OutDir != null)
                try { File.WriteAllText(Path.Combine(FlickerCheckRunner.OutDir, "summary.txt"), log.ToString()); } catch (System.Exception) { }
            EditorApplication.Exit(code);
        }
    }

    [DefaultExecutionOrder(32000)]
    public partial class FlickerCheckRunner : MonoBehaviour
    {
        public static string OutDir;
        const float HangSeconds = 2200f;
        float bornAt;
        string stage = "start";
        int W = 1280, H = 720;
        RenderTexture rt, rtShown;
        Material shownMat;
        Texture2D read;
        byte[] pix;

        static string Env(string n, string d) => FlickerCheck.Env(n, d);
        static float EnvF(string n, float d) => FlickerCheck.EnvF(n, d);
        static CultureInfo Inv => FlickerCheck.Inv;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }

        void Update()
        {
            if (Application.isBatchMode) AudioListener.pause = true;
            if (Time.realtimeSinceStartup - bornAt < HangSeconds) return;
            FlickerCheck.Line("FAIL HUNG in " + stage);
            FlickerCheck.Finish(2);
            enabled = false;
        }

        IEnumerator Start()
        {
            yield return null;
            W = Mathf.RoundToInt(EnvF("PSX_FLK_W", 1280f)); H = Mathf.RoundToInt(EnvF("PSX_FLK_H", 720f));
            string mode = Env("PSX_FLK_MODE", "bld");
            if (mode == "race") yield return Race();
            else if (mode == "still") yield return StillCheck();
            else yield return Building();
            FlickerCheck.Line("FLICKER DONE.");
            FlickerCheck.Finish(0);
        }

        // the frame hook: a coroutine asks for work in LateUpdate (after every camera rig has placed its camera)
        System.Action lateWork;
        void LateUpdate() { var w = lateWork; lateWork = null; w?.Invoke(); }

        void EnsureTargets(Camera cam)
        {
            if (rt != null) return;
            rt = new RenderTexture(W, H, 32, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            rtShown = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rtShown.Create();
            var output = FindFirstObjectByType<PSXCameraOutput>();
            var m = output != null && output.display != null ? output.display.material : null;
            if (m != null && m.HasProperty("_ColorDepth"))
            {
                shownMat = new Material(m) { hideFlags = HideFlags.HideAndDontSave };
                shownMat.SetFloat("_ColorDepth", 8f);
                shownMat.SetFloat("_DitherStrength", 0f);
            }
            read = new Texture2D(W, H, TextureFormat.RGBA32, false);
        }

        /// <summary>The main camera's picture as the player gets it, into <see cref="pix"/> (RGBA, bottom row first).</summary>
        void Render(Camera cam)
        {
            EnsureTargets(cam);
            if (LightLookShots.ShotForest) LightLookShots.QueueForest(cam);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (!RenderPipeline.SupportsRenderRequest(cam, request)) return;
            RenderPipeline.SubmitRenderRequest(cam, request);
            var src = rt;
            if (shownMat != null)
            {
                var glow = Halation.Wanted(shownMat) ? Halation.BuildNow(rt) : null;
                Halation.Apply(shownMat, glow);
                Graphics.Blit(rt, rtShown, shownMat);
                Halation.Release(ref glow);
                src = rtShown;
            }
            var prev = RenderTexture.active;
            RenderTexture.active = src;
            read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            RenderTexture.active = prev;
            var raw = read.GetRawTextureData<byte>();
            if (pix == null || pix.Length != raw.Length) pix = new byte[raw.Length];
            raw.CopyTo(pix);
        }

        void SaveJpg(string name, int q = 90)
        {
            read.Apply(false);
            try { File.WriteAllBytes(Path.Combine(OutDir, name + ".jpg"), read.EncodeToJPG(q)); } catch (System.Exception) { }
        }

        /// <summary>The mean colour of a viewport rectangle of <see cref="pix"/> (y up).</summary>
        Vector3 Mean(Rect r)
        {
            int x0 = Mathf.Clamp(Mathf.RoundToInt(r.xMin * W), 0, W - 1), x1 = Mathf.Clamp(Mathf.RoundToInt(r.xMax * W), x0 + 1, W);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(r.yMin * H), 0, H - 1), y1 = Mathf.Clamp(Mathf.RoundToInt(r.yMax * H), y0 + 1, H);
            double sr = 0, sg = 0, sb = 0; int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * W + x) * 4;
                    sr += pix[i]; sg += pix[i + 1]; sb += pix[i + 2]; n++;
                }
            return n > 0 ? new Vector3((float)(sr / n), (float)(sg / n), (float)(sb / n)) : Vector3.zero;
        }

        static readonly int FogNearId = Shader.PropertyToID("_PSXFogNear"), FadeOnId = Shader.PropertyToID("_PSXTileFadeOn");

        // ------------------------------------------------------------------
        IEnumerator Building()
        {
            stage = "free roam coming up";
            float t0 = Time.realtimeSinceStartup;
            CityMode mode = null;
            while (Time.realtimeSinceStartup - t0 < 300f)
            {
                mode = CityMode.Instance;
                if (mode != null && mode.player != null && mode.world != null && mode.world.Map != null && mode.Live) break;
                yield return null;
            }
            if (mode == null || mode.player == null || !mode.Live) { FlickerCheck.Line("FAIL free roam never came up"); yield break; }
            var world = mode.world; var map = world.Map; var car = mode.player;
            FlickerCheck.Line("free roam up in " + (Time.realtimeSinceStartup - t0).ToString("0") + " s; hour " + TimeOfDay.All[RaceHandoff.TimeOfDayIndex].name + " weather " + Seasons.CurrentWeather);
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            // the targets: the finder's file (id, pose, box, droad, spot per line), PSX_FLK_IDS picks some
            string tf = Env("PSX_FLK_TARGETS", Path.Combine(FlickerCheck.ProjectDir, "city_flicktargets.txt"));
            var want = new HashSet<string>(Env("PSX_FLK_IDS", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
            if (!File.Exists(tf)) { FlickerCheck.Line("FAIL no targets file " + tf); yield break; }
            string rootOut = OutDir;
            foreach (var row in File.ReadAllLines(tf))
            {
                var cols = row.Split('\t');
                if (cols.Length < 3 || (want.Count > 0 && !want.Contains(cols[0]))) continue;
                string box = null, spot = null;
                foreach (var c in cols) { if (c.StartsWith("box=")) box = c.Substring(4); else if (c.StartsWith("spot=")) spot = c.Substring(5); }
                if (box == null || spot == null) continue;
                OutDir = Path.Combine(rootOut, cols[0]);
                Directory.CreateDirectory(OutDir);
                yield return BuildingAt(mode, cols[0], box.Split(','), spot.Split(','));
            }
            OutDir = rootOut;
        }

        IEnumerator BuildingAt(CityMode mode, string id, string[] box, string[] spot)
        {
            var world = mode.world; var map = world.Map; var car = mode.player;
            float F(string[] a, int i) => float.Parse(a[i], Inv);
            var C = new Vector2(F(box, 0), F(box, 1)); var U = new Vector2(F(box, 2), F(box, 3)); float hu = F(box, 4), hv = F(box, 5), bh = F(box, 6);
            var Vv = new Vector2(-U.y, U.x);
            var S = new Vector2(F(spot, 0), F(spot, 1));
            // HIS VIEW: the car on the grass beyond the road from the building (both carriageways between), square to
            // it, the building's right-hand end about 35 m right of the car's nose
            float sd = Vector2.Dot(S - C, Vv) >= 0f ? 1f : -1f;
            var n = Vv * sd;
            var fw = -n; var r2 = new Vector2(fw.y, -fw.x);
            float sg = Vector2.Dot(U, r2) >= 0f ? 1f : -1f;
            float alongM = EnvF("PSX_FLK_ALONG", 35f);
            var foot = C + U * (sg * (hu - alongM)) + n * hv;
            float lastRoad = -1f;
            for (float d = 4f; d <= 420f; d += 2f)
            {
                var q = foot + n * d;
                if (map.NearestRoadPoint(q, 40f, true, out int ei, out _, out float dist) && map.edges[ei].name != null && map.edges[ei].name.Contains("485") && dist <= map.edges[ei].HalfMax) lastRoad = d;
                else if (lastRoad > 0f && d - lastRoad > 90f) break;
            }
            float stand = lastRoad > 0f ? lastRoad + EnvF("PSX_FLK_VERGE", 9f) : 120f;
            var P = foot + n * stand;
            float hdg = Mathf.Repeat(Mathf.Atan2(fw.x, fw.y) * Mathf.Rad2Deg, 360f);
            float secs = EnvF("PSX_FLK_SECS", 5f), step = EnvF("PSX_FLK_STEP", 10f), warm = EnvF("PSX_FLK_WARM", 6f);
            int saveEvery = Mathf.Max(1, Mathf.RoundToInt(EnvF("PSX_FLK_SAVEEVERY", 1f)));
            // PSX_FLK_ALIAS=1: he gets here by THE DEBUG MAP'S OWN TELEPORT from 32 tiles (8,192 m) east - the tile
            // fade table's wrap. Not staged: CityMode.DebugTeleport, twice, and the game's own streaming.
            if (Env("PSX_FLK_ALIAS", "0") == "1")
            {
                stage = "the long jump";
                Time.captureFramerate = 0;
                bool ok1 = mode.DebugTeleport(new Vector2(P.x + 32f * CityMeshes.TileSize, P.y), out string w1);
                float a0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - a0 < 120f)
                {
                    if (world.LiveTiles >= 60 && world.TreesPending == 0 && !world.TreeJobOpen && Time.realtimeSinceStartup - a0 > 10f) break;
                    yield return null;
                }
                var from = car.transform.position; int liveFrom = world.LiveTiles;
                bool ok2 = mode.DebugTeleport(P, out string w2);
                for (int k = 0; k < 300; k++) yield return null;   // the old ring dropped, the new one streamed in
                var down = new List<Vector2Int>();
                int nd = world.LiveTilesSaidDown(down);
                int jtx = Mathf.FloorToInt(C.x / CityMeshes.TileSize), jtz = Mathf.FloorToInt(C.y / CityMeshes.TileSize);
                var sbd = new StringBuilder();
                foreach (var t in down) sbd.Append(' ').Append(t.x).Append(',').Append(t.y);
                FlickerCheck.Line(string.Format(Inv, "LONG JUMP {0} (the debug map's own teleport, twice): from {1} on {2} ({3} live tiles) 32 tiles west to {4} on {5}; live tiles now {6}, of them the fade table calls DOWN {7}{8}; the building's tile {9},{10} is {11}; guard {12}; drops of another tile's entry refused {13}",
                    id, ok1 ? from.ToString("F0") : "(no road there)", w1, liveFrom, car.transform.position.ToString("F0"), ok2 ? w2 : "(no road)", world.LiveTiles, nd, nd > 0 ? " [" + sbd.ToString().Trim() + "]" : "",
                    jtx, jtz, down.Contains(new Vector2Int(jtx, jtz)) ? "AMONG THEM: its far copy is drawn over its own" : "not among them", CityTileFade.Guard ? "ON" : "off (PSX_CITY_FADEGUARD=0)", CityTileFade.RefusedAlias));
            }
            float gy = CityElevation.GroundY(map, P.x, P.y);
            var pos = new Vector3(P.x, gy + 0.45f, P.y);
            var rot = Quaternion.Euler(0f, hdg, 0f);
            Time.captureFramerate = 0;
            world.EnsureRing(pos, 1);
            car.ResetTo(pos, rot, seated: true);
            stage = "the ring";
            float s0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - s0 < 120f)
            {
                if (world.TreesPending == 0 && !world.TreeJobOpen && Time.realtimeSinceStartup - s0 > 8f) break;
                car.ResetTo(pos, rot, seated: true);
                yield return null;
            }
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            Random.InitState(4242);
            Time.captureFramerate = 30;
            stage = "parked";
            for (int k = 0; k < Mathf.RoundToInt(warm * 30f); k++) yield return null;   // the car settles, the camera behind it
            // he had been parked for minutes: every far-building chunk in range is built and shown first
            if (world.Proxies != null)
            {
                int lastBuilt = -1, lastReb = -1, still = 0;
                for (int k = 0; k < 6000 && still < 120; k++)
                {
                    if (world.Proxies.BuiltChunks == lastBuilt && world.Proxies.Rebuilds == lastReb) still++; else still = 0;
                    lastBuilt = world.Proxies.BuiltChunks; lastReb = world.Proxies.Rebuilds;
                    yield return null;
                }
            }
            var cam = Camera.main;
            int btx = Mathf.FloorToInt(C.x / CityMeshes.TileSize), btz = Mathf.FloorToInt(C.y / CityMeshes.TileSize);
            float by = CityElevation.GroundY(map, C.x, C.y);
            float faceD = FlickerCheck.BoxDist(new Vector2(cam.transform.position.x, cam.transform.position.z), C, U, hu, hv);
            FlickerCheck.Line(string.Format(Inv, "--- {15}: parked at ({0:0.0},{1:0.0}) hdg {2:0} ({16:0} m out of the building's face, the road's far edge at {17:0} m); car {3}; eye {4}; box centre ({5:0.0},{6:0.0}) {7:0} x {8:0} x {9:0} m, tile {10},{11}, its face {12:0} m from the eye; far plane {13:0} m; proxies {14}",
                P.x, P.y, hdg, car.transform.position.ToString("F1"), cam.transform.position.ToString("F1"), C.x, C.y, 2f * hu, 2f * hv, bh, btx, btz,
                faceD, cam.farClipPlane, world.Proxies != null ? world.Proxies.Summary : "none", id, stand, lastRoad) +
                "; HD tier " + (TextureHD.Want ? "on, " + TextureHD.Applied + " sets live" : "off") + "; live tiles " + world.LiveTiles);
            var csv = new StringBuilder("frame,t,rect,A_r,A_g,A_b,P_r,P_g,P_b,proxy_seen,dA,tf_r,tf_g,tf_b,tf_a,tile_live,rebuilds,shown_chunks,built_chunks,far,fog_near,fade_on,live_tiles_changed\n");
            int frames = Mathf.RoundToInt(secs * 30f), changes = 0, proxyFrames = 0, measured = 0;
            Vector3 prevA = Vector3.zero; bool have = false;
            var changeAt = new List<int>();
            for (int f = 0; f < frames; f++)
            {
                bool done = false;
                Vector3 mA = Vector3.zero, mP = Vector3.zero; Rect rect = default; bool vis = false;
                int ff = f;
                lateWork = () =>
                {
                    cam = Camera.main;
                    // the box on screen: its wall toward the eye, between 25 % and 75 % of its height
                    var eye2 = new Vector2(cam.transform.position.x, cam.transform.position.z);
                    float side = Vector2.Dot(eye2 - C, Vv) >= 0f ? 1f : -1f;
                    float xmin = 1f, xmax = 0f, ymin = 1f, ymax = 0f; int inFront = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i & 1) == 0 ? -0.8f : 0.8f, yy = (i & 2) == 0 ? 0.3f : 0.7f;
                        var w2 = C + U * (hu * a) + Vv * (hv * side);
                        var vp = cam.WorldToViewportPoint(new Vector3(w2.x, by + bh * yy, w2.y));
                        if (vp.z <= 0f) continue;
                        inFront++;
                        xmin = Mathf.Min(xmin, vp.x); xmax = Mathf.Max(xmax, vp.x); ymin = Mathf.Min(ymin, vp.y); ymax = Mathf.Max(ymax, vp.y);
                    }
                    xmin = Mathf.Clamp01(xmin); xmax = Mathf.Clamp01(xmax); ymin = Mathf.Clamp01(ymin); ymax = Mathf.Clamp01(ymax);
                    vis = inFront >= 2 && xmax - xmin > 0.02f && ymax - ymin > 0.004f;
                    rect = Rect.MinMaxRect(xmin, ymin, xmax, ymax);
                    // PSX_FLK_JITTER (metres): the eye moved that little each frame, as a chase camera behind an
                    // idling car never stands exactly still (a hidden run's does: two coplanar drawings then tie
                    // the same way every frame and the fight never shows)
                    // PSX_FLK_STAGE=1 (STAGED): the box's tile tells the far-building layer it is not up on alternate
                    // half seconds, so the far proxy stands with the tile's own copy as in his second screenshot
                    if (Env("PSX_FLK_STAGE", "0") == "1")
                    {
                        CityTileFade.Set(btx, btz, CityTileFade.R, (ff / 15) % 2 == 0 ? 1f : 0f);
                        world.RefreshSkyline(cam);
                    }
                    float jit = EnvF("PSX_FLK_JITTER", 0f);
                    Vector3 camWas = cam.transform.position;
                    if (jit > 0f)
                    {
                        var rnd = new System.Random(977 + ff * 31);
                        cam.transform.position = camWas + new Vector3((float)(rnd.NextDouble() - 0.5), (float)(rnd.NextDouble() - 0.5), (float)(rnd.NextDouble() - 0.5)) * (2f * jit);
                        world.RefreshSkyline(cam);
                    }
                    Render(cam);            // warm-up (the speed blur's history)
                    Render(cam);
                    mA = Mean(rect);
                    if (ff % saveEvery == 0) SaveJpg("f_" + ff.ToString("0000"), 88);
                    if (world.Proxies != null)
                    {
                        CityProxies.Suppress = true; world.RefreshSkyline(cam);
                        Render(cam);
                        mP = Mean(rect);
                        if (ff == 0) SaveJpg("noproxy_" + ff.ToString("0000"), 88);
                        CityProxies.Suppress = false; world.RefreshSkyline(cam);
                    }
                    else mP = mA;
                    // PSX_FLK_DIAG=1, the first frame: the same view with every live tile's own buildings switched
                    // off - whatever still stands on the box is the far building (proxy) drawn NEAR, under the
                    // tile's copy or fighting it in depth
                    if (ff == 0 && Env("PSX_FLK_DIAG", "0") == "1")
                    {
                        var off = new List<Renderer>();
                        foreach (var r in world.GetComponentsInChildren<MeshRenderer>(false))
                            if (r.enabled && r.gameObject.name == "Buildings" && r.transform.parent != null && r.transform.parent.name.StartsWith("Tile_")) { r.enabled = false; off.Add(r); }
                        Render(cam);
                        var mN = Mean(rect);
                        SaveJpg("nobuildings_" + ff.ToString("0000"), 88);
                        foreach (var r in off) r.enabled = true;
                        CityProxies.Suppress = true; world.RefreshSkyline(cam);
                        foreach (var r in off) r.enabled = false;
                        Render(cam);
                        var mNN = Mean(rect);
                        foreach (var r in off) r.enabled = true;
                        CityProxies.Suppress = false; world.RefreshSkyline(cam);
                        FlickerCheck.Line(string.Format(Inv, "DIAG {0}: the box's colour as drawn {1}; far buildings off {2}; the tiles' own buildings off ({3} renderers) {4}; both off {5} => the far building is {6} here, under the tile's own copy",
                            id, mA.ToString("F1"), mP.ToString("F1"), off.Count, mN.ToString("F1"), mNN.ToString("F1"), (mN - mNN).magnitude > 4f ? "DRAWN" : "NOT drawn"));
                        // THE TWO DRAWINGS, one at a time (STAGED: the box's tile told the far-building layer it is not up):
                        // the far proxy alone, then the proxy with the tile's own copy (his second screenshot's state)
                        CityTileFade.Set(btx, btz, CityTileFade.R, 0f); CityTileFade.Tick(); world.RefreshSkyline(cam);
                        foreach (var r in off) r.enabled = false;
                        Render(cam); var mPA = Mean(rect); SaveJpg("proxyalone_" + ff.ToString("0000"), 90);
                        foreach (var r in off) r.enabled = true;
                        Render(cam); var mBoth = Mean(rect); SaveJpg("proxyandtile_" + ff.ToString("0000"), 90);
                        CityTileFade.Set(btx, btz, CityTileFade.R, 1f); CityTileFade.Tick(); world.RefreshSkyline(cam);
                        Render(cam); SaveJpg("tileonly_" + ff.ToString("0000"), 90);
                        FlickerCheck.Line(string.Format(Inv, "DIAG {0} (staged): the box's colour with the far proxy ALONE {1}; the proxy AND the tile's copy {2}; the tile's copy alone {3}; proxy-with-tile against tile alone differs by {4:0.0} levels",
                            id, mPA.ToString("F1"), mBoth.ToString("F1"), mA.ToString("F1"), Mathf.Max(Mathf.Abs(mBoth.x - mA.x), Mathf.Max(Mathf.Abs(mBoth.y - mA.y), Mathf.Abs(mBoth.z - mA.z)))));
                    }
                    if (jit > 0f) cam.transform.position = camWas;
                    done = true;
                };
                yield return null;
                while (!done) yield return null;
                measured++;
                float dA = have ? Mathf.Max(Mathf.Abs(mA.x - prevA.x), Mathf.Max(Mathf.Abs(mA.y - prevA.y), Mathf.Abs(mA.z - prevA.z))) : 0f;
                float dP = Mathf.Max(Mathf.Abs(mA.x - mP.x), Mathf.Max(Mathf.Abs(mA.y - mP.y), Mathf.Abs(mA.z - mP.z)));
                bool proxySeen = dP >= step * 0.5f;
                if (proxySeen) proxyFrames++;
                if (have && dA >= step) { changes++; changeAt.Add(f); }
                prevA = mA; have = true;
                csv.Append(f).Append(',').Append((f / 30f).ToString("0.000", Inv)).Append(',')
                   .Append(string.Format(Inv, "{0:0.000}:{1:0.000}:{2:0.000}:{3:0.000}", rect.xMin, rect.yMin, rect.xMax, rect.yMax)).Append(',')
                   .Append(mA.x.ToString("0.0", Inv)).Append(',').Append(mA.y.ToString("0.0", Inv)).Append(',').Append(mA.z.ToString("0.0", Inv)).Append(',')
                   .Append(mP.x.ToString("0.0", Inv)).Append(',').Append(mP.y.ToString("0.0", Inv)).Append(',').Append(mP.z.ToString("0.0", Inv)).Append(',')
                   .Append(proxySeen ? 1 : 0).Append(',').Append(dA.ToString("0.0", Inv)).Append(',')
                   .Append(CityTileFade.Get(btx, btz, CityTileFade.R).ToString("0.000", Inv)).Append(',').Append(CityTileFade.Get(btx, btz, CityTileFade.G).ToString("0.000", Inv)).Append(',')
                   .Append(CityTileFade.Get(btx, btz, CityTileFade.B).ToString("0.000", Inv)).Append(',').Append(CityTileFade.Get(btx, btz, CityTileFade.A).ToString("0.000", Inv)).Append(',')
                   .Append(world.TileLive(C) ? 1 : 0).Append(',')
                   .Append(world.Proxies != null ? world.Proxies.Rebuilds : 0).Append(',').Append(world.Proxies != null ? world.Proxies.ShownChunks : 0).Append(',').Append(world.Proxies != null ? world.Proxies.BuiltChunks : 0).Append(',')
                   .Append(cam.farClipPlane.ToString("0.0", Inv)).Append(',').Append(Shader.GetGlobalFloat(FogNearId).ToString("0.0", Inv)).Append(',')
                   .Append(Shader.GetGlobalVector(FadeOnId).x.ToString("0", Inv)).Append(',').Append(vis ? 1 : 0).Append('\n');
            }
            Time.captureFramerate = 0;
            if (Env("PSX_FLK_STAGE", "0") == "1") CityTileFade.Set(btx, btz, CityTileFade.R, 1f);
            try { File.WriteAllText(Path.Combine(OutDir, "state.csv"), csv.ToString()); } catch (System.Exception) { }
            FlickerCheck.Line(string.Format(Inv, "BUILDING {6}: {0} frames ({1:0.0} s at 30 a second), parked; LOOK CHANGES {2} (the box's mean colour moved {3:0} levels or more from the frame before); frames where the far building (proxy) is what shows on the box: {4} of {0}; changes at frames {5}",
                measured, measured / 30f, changes, step, proxyFrames, changeAt.Count > 0 ? string.Join(" ", changeAt.GetRange(0, Mathf.Min(40, changeAt.Count))) : "-", id));
            FlickerCheck.Line("proxies at the end: " + (world.Proxies != null ? world.Proxies.Summary : "none") + "; the far proxy wears a shed's own walls: " + (CityMeshes.ProxyShedLook ? "yes" : "NO (PSX_CITY_PROXYSHED=0)") +
                              "; live tiles the fade table calls DOWN: " + world.LiveTilesSaidDown());
            // PSX_FLK_COST=1: this view drawn at the owner's size and waited for, 90 frames (one process, one side:
            // the far layer's triangles are the cost that differs)
            if (Env("PSX_FLK_COST", "0") == "1")
            {
                const int CW = 3832, CH = 2054;
                var crt = new RenderTexture(CW, CH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "FlickerCost" };
                crt.Create();
                var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                var ms = new List<float>();
                var sw = new System.Diagnostics.Stopwatch();
                for (int k = 0; k < 110; k++)
                {
                    yield return null;
                    cam = Camera.main;
                    sw.Restart();
                    var request = new RenderPipeline.StandardRequest { destination = crt };
                    if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                    var prev = RenderTexture.active; RenderTexture.active = crt;
                    one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                    RenderTexture.active = prev;
                    sw.Stop();
                    if (k >= 20) ms.Add((float)sw.Elapsed.TotalMilliseconds);
                }
                crt.Release(); Destroy(crt); Destroy(one);
                ms.Sort();
                FlickerCheck.Line(string.Format(Inv, "COST {0}: the main view {1}x{2} drawn and waited for, {3} frames: median {4:0.000} ms, p10 {5:0.000}, p90 {6:0.000}", id, CW, CH, ms.Count, ms[ms.Count / 2], ms[ms.Count / 10], ms[ms.Count * 9 / 10]));
            }
        }

        IEnumerator Race()
        {
            yield return RaceLights();
        }
    }
}

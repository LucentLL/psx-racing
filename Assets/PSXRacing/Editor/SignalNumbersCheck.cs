using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DO THE BAKED TRAFFIC LIGHTS SHOW WHAT THE TRAFFIC OBEYS (REVIEW136, 2026-12-22)? Reads every baked tile that holds a
    /// signal (PSX_SN_TILES: the bake's folder, e.g. a player's StreamingAssets/CityTiles; only read), works the game's own
    /// signal table out and compares, head by head, the number baked into the lenses with the number the same head gets from
    /// the game's table: first as baked, then after SignalNumbers.Renumber. The truth is CitySignals.Build run here on that
    /// table: the head it hangs at the same place, facing the same way.
    /// Counts: heads with another number; heads whose light is ever another one than their traffic obeys, and for how much of the
    /// time; junctions where one head shows green while a head of a crossing phase does. A bake that is right has none.
    /// No play mode: it runs in the console city too. Writes signal_numbers.txt to PSX_SN_OUT. PSX_SN_N: at most so many tiles.
    /// </summary>
    public static class SignalNumbersCheck
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static string Env(string k, string d) { var e = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(e) ? d : e; }

        sealed class Tally
        {
            public int heads, noTruth, number, light, greenOnRed;
            public double wrongShare, greenShare;
            /// <summary>Junctions where heads of two phases are green at once, whatever their numbers (a head read as its neighbour junction's
            /// counts too: the row after the correction is that floor).</summary>
            public int crossing;
            public readonly Dictionary<int, (int heads, float wrong, Vector2 at, bool both)> junctions = new Dictionary<int, (int, float, Vector2, bool)>();
        }

        public static void Run()
        {
            string dir = Env("PSX_SN_TILES", CityTileCache.DefaultDir()), outDir = Env("PSX_SN_OUT", Path.GetDirectoryName(Application.dataPath));
            int most = int.Parse(Env("PSX_SN_N", "100000"), CI);
            Directory.CreateDirectory(outDir);
            var map = CityMap.Get();
            if (map == null) { Debug.LogError("[SignalNumbersCheck] no city data"); return; }
            var trims = CityWorld.TrimsFor(map);
            var bld = CityBuildings.Precompute(map);
            var all = CitySignals.All(map, trims);
            int channels = CitySignals.Counts.channels, plans = CitySignals.Counts.plans, rows = Mathf.NextPowerOfTwo(Mathf.Max(2, channels));
            var tiles = CitySignals.Tiles(map, trims);
            var sb = new StringBuilder();
            sb.AppendLine("The traffic lights of the baked city against the game's own signal table");
            sb.AppendLine("bake: " + dir);
            sb.AppendLine("the game's table: " + plans + " plans, " + channels + " channels, " + rows + " rows; " + all.Count(j => j.signal) + " signal junctions; " + tiles.Count + " tiles with junctions");
            Tally asBaked = new Tally(), now = new Tally();
            int read = 0, unread = 0, renumbered = 0, lost = 0, maxCode = 0;
            double ms = 0, worst = 0;
            foreach (var t in tiles)
            {
                if (read >= most) break;
                if (!File.Exists(CityTileCache.PathOf(dir, t.x, t.y))) { unread++; continue; }
                var d = CityTileCache.Read(dir, t.x, t.y);
                if (d.error != null || d.trees == null) { unread++; if (unread < 5) Debug.LogWarning("[SignalNumbersCheck] tile " + t.x + "," + t.y + ": " + (d.error ?? "no tree frame")); continue; }
                var tt = CityTileCache.MakeTrees(d.trees);
                var st = tt != null ? tt.signals : null;
                if (st == null || st.lamps == null) continue;
                read++;
                var origin = new Vector3(t.x * CityMeshes.TileSize, 0f, t.y * CityMeshes.TileSize);
                var truth = CitySignals.Build(map, trims, bld, null, null, t.x, t.y).heads;
                if (st.haloLens != null) foreach (var c in st.haloLens) maxCode = Mathf.Max(maxCode, c >> 2);
                Judge(st, origin, truth, all, asBaked);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                renumbered += SignalNumbers.Renumber(st, origin, map, trims, rows, out _, out int l);
                double took = clock.Elapsed.TotalMilliseconds; if (read > 1) { ms += took; worst = System.Math.Max(worst, took); }
                lost += l;
                Judge(st, origin, truth, all, now);
            }
            if (!ReferenceEquals(all, CitySignals.All(map, trims))) sb.AppendLine("CAUTION: the table was worked out again during the check");
            sb.AppendLine("tiles read " + read + " (not there or unreadable " + unread + "); the highest channel number in the bake " + maxCode);
            Print(sb, "AS BAKED", asBaked);
            Print(sb, "AFTER SignalNumbers", now);
            sb.AppendLine("renumbered " + renumbered + " heads, approach not found " + lost + "; " + (ms / Mathf.Max(1, read - 1)).ToString("0.000", CI) + " ms a tile, worst " + worst.ToString("0.00", CI) + " ms");
            sb.AppendLine();
            sb.AppendLine("the junctions as baked, worst first (share of the time a head of it shows another light; x, z)");
            foreach (var kv in asBaked.junctions.OrderByDescending(k => k.Value.both).ThenByDescending(k => k.Value.wrong).ThenBy(k => k.Key).Take(60))
                sb.AppendLine("  j" + kv.Key + "  " + (kv.Value.wrong * 100f).ToString("0", CI) + " %  " + kv.Value.heads + " heads  (" + kv.Value.at.x.ToString("0", CI) + ", " + kv.Value.at.y.ToString("0", CI) + ")" + (kv.Value.both ? "  crossing ways green together" : ""));
            File.WriteAllText(Path.Combine(outDir, "signal_numbers.txt"), sb.ToString());
            Debug.Log("[SignalNumbersCheck]\n" + sb);
        }

        static void Print(StringBuilder sb, string name, Tally t)
        {
            double n = System.Math.Max(1, t.heads);
            sb.AppendLine(name + ": " + t.heads + " heads (" + t.noTruth + " more have no counterpart here)");
            sb.AppendLine("  another number " + t.number + " (" + (100.0 * t.number / n).ToString("0.0", CI) + " %); a light that differs at some time " + t.light + " (" + (100.0 * t.light / n).ToString("0.0", CI) + " %), on average " +
                          (100.0 * t.wrongShare / System.Math.Max(1, t.light)).ToString("0", CI) + " % of the time; green while its traffic has red " + t.greenOnRed + " heads, " + (100.0 * t.greenShare / System.Math.Max(1, t.greenOnRed)).ToString("0", CI) + " % of the time");
            sb.AppendLine("  junctions with such a head " + t.junctions.Count + "; with crossing ways green together " + t.junctions.Values.Count(j => j.both) + " (over all junctions " + t.crossing + ")");
        }

        static readonly List<Vector3> v = new List<Vector3>(), nrm = new List<Vector3>();
        const double StepS = 0.5, SpanS = 600;

        static void Judge(CitySignals.SignalTile st, Vector3 origin, List<CitySignals.Head> truth, IReadOnlyList<CitySignals.Junction> all, Tally t)
        {
            st.lamps.GetVertices(v); st.lamps.GetNormals(nrm);
            int heads = v.Count / 12;
            if (st.haloLens == null || st.haloLens.Length != heads * 3) { t.noTruth += heads; return; }
            var shown = new List<(int junction, byte group, int channel, Vector2 at)>();
            for (int h = 0; h < heads; h++)
            {
                var p = origin + (v[h * 12 + 4] + v[h * 12 + 6]) * 0.5f; var f = new Vector2(nrm[h * 12].x, nrm[h * 12].z);
                // the same head built here: the nearest facing the same way (a pole may stand a step aside: its lamps' and trees' cells differ)
                int best = -1; float bd = 6f * 6f;
                for (int i = 0; i < truth.Count; i++)
                {
                    if ((truth[i].face - f).sqrMagnitude > 0.02f * 0.02f) continue;
                    float d2 = (truth[i].pos.x - p.x) * (truth[i].pos.x - p.x) + (truth[i].pos.z - p.z) * (truth[i].pos.z - p.z);
                    if (d2 < bd) { bd = d2; best = i; }
                }
                if (best < 0) { t.noTruth++; continue; }
                int baked = st.haloLens[h * 3] >> 2, right = truth[best].channel;
                t.heads++;
                int j = JunctionOf(all, new Vector2(p.x, p.z));
                shown.Add((j, truth[best].group, baked, new Vector2(p.x, p.z)));
                if (baked == right) continue;
                t.number++;
                int n = 0, wrong = 0, green = 0;
                for (double s = 0; s < SpanS; s += StepS)
                {
                    n++;
                    var a = CitySignals.AspectOf(baked, s); var b = CitySignals.AspectOf(right, s);
                    if (a != b) wrong++;
                    if (a == CitySignals.Aspect.Green && b == CitySignals.Aspect.Red) green++;
                }
                if (wrong == 0) continue;
                t.light++; t.wrongShare += wrong / (double)n;
                if (green > 0) { t.greenOnRed++; t.greenShare += green / (double)n; }
                t.junctions.TryGetValue(j, out var row);
                t.junctions[j] = (row.heads + 1, Mathf.Max(row.wrong, wrong / (float)n), j >= 0 ? all[j].centre : new Vector2(p.x, p.z), row.both);
            }
            // crossing ways green together, by what the heads show
            foreach (var g in shown.GroupBy(s => s.junction))
            {
                var ways = g.Select(s => (s.group, s.channel)).Distinct().ToList();
                bool both = false;
                for (int a = 0; a < ways.Count && !both; a++)
                    for (int b = a + 1; b < ways.Count && !both; b++)
                    {
                        if (ways[a].group == ways[b].group) continue;
                        for (double s = 0; s < SpanS && !both; s += StepS)
                            both = CitySignals.AspectOf(ways[a].channel, s) == CitySignals.Aspect.Green && CitySignals.AspectOf(ways[b].channel, s) == CitySignals.Aspect.Green;
                    }
                if (!both) continue;
                t.crossing++;
                if (t.junctions.TryGetValue(g.Key, out var row)) t.junctions[g.Key] = (row.heads, row.wrong, row.at, true);
            }
        }

        static int JunctionOf(IReadOnlyList<CitySignals.Junction> all, Vector2 p)
        {
            int best = -1; float bd = 90f * 90f;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].signal) continue;
                float d = (all[i].centre - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------
        //  IN THE RUNNING GAME: one silent play run of Charlotte free roam (a parked, invisible car), the spots of PSX_SN_SPOTS
        //  ("x,z;x,z"), each with SignalNumbers off and then on: which lens of every standing head is LIT on the lamp texture the
        //  tile draws with, and which halo, against the light its approach obeys, every second for PSX_SN_SECONDS. Writes
        //  signal_play.txt and four pictures a spot to PSX_SN_OUT: night and noon, off and on, from the corner between two crossing
        //  ways, all at the same second of the signals' clock: one where the baked numbers show both ways green.
        // ------------------------------------------------------------------
        internal static StringBuilder playLog; internal static bool playOk;
        public static void RunPlay()
        {
            EditionParking.RecoverIfNeeded();
            playLog = new StringBuilder(); playOk = true;
            int roam = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int si = roam >= 0 ? TrackCatalog.SceneIndex(roam) : -1;
            if (si < 0 || si >= scenes.Length || !File.Exists(scenes[si].path)) { playLog.AppendLine("FAIL Charlotte scene not built"); playOk = false; EndPlay(); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = roam;
            var cars = CarCatalog.All; if (cars.Count > 0) RaceHandoff.CarSpecId = cars[0].id;
            RaceHandoff.StartFuelPct = 100f; RaceHandoff.TimeOfDayIndex = TimeOfDay.Night;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlay;
            EditorApplication.EnterPlaymode();
        }
        static void OnPlay(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnPlay;
            new GameObject("SignalNumbersPlay").AddComponent<SignalNumbersPlay>();
        }
        internal static string OutDir => Env("PSX_SN_OUT", Path.GetDirectoryName(Application.dataPath));
        internal static void EndPlay()
        {
            playLog.AppendLine(playOk ? "SIGNAL PLAY OK" : "SIGNAL PLAY FAILED");
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "signal_play.txt"), playLog.ToString());
            Debug.Log("[SIGNALPLAY]\n" + playLog);
            EditorApplication.Exit(playOk ? 0 : 1);
        }
    }

    public class SignalNumbersPlay : MonoBehaviour
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        float born; bool done;
        void Awake() { born = Time.realtimeSinceStartup; }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - born < 900f) return;
            End("FAIL hung");
        }
        void End(string why) { if (done) return; done = true; if (why != null) { SignalNumbersCheck.playOk = false; SignalNumbersCheck.playLog.AppendLine(why); } SignalNumbersCheck.EndPlay(); }

        sealed class HeadNow { public Vector3 at; public Vector2 face; public float[] u = new float[3]; public float v; public Texture2D tex; public Mesh halos; public int halo; public int channel, baked; public byte group; public int junction; }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            AudioListener.volume = 0f;
            for (int i = 0; i < 600 && (CityMode.Instance == null || CityMode.Instance.world == null); i++) yield return null;
            var mode = CityMode.Instance; var L = SignalNumbersCheck.playLog;
            if (mode == null || mode.world == null || mode.world.Map == null) { End("FAIL no free-roam session"); yield break; }
            var world = mode.world; var map = world.Map; var trims = world.NodeTrims; var player = mode.player;
            foreach (var mb in player.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;
            player.enabled = false;
            foreach (var c in player.GetComponentsInChildren<Collider>()) c.enabled = false;
            foreach (var r in player.GetComponentsInChildren<Renderer>()) r.enabled = false;
            player.Body.isKinematic = true;
            var cam = Camera.main; var output = FindAnyObjectByType<PSXCameraOutput>();
            foreach (var mb in cam.GetComponents<MonoBehaviour>()) if (mb.GetType().Name.EndsWith("Camera") || mb is ChaseCamera) mb.enabled = false;
            Light sun = RenderSettings.sun; if (sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            string spots = System.Environment.GetEnvironmentVariable("PSX_SN_SPOTS"); if (string.IsNullOrEmpty(spots)) spots = "-800,3069;5401,-64;-1777,2893";
            float secs = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SN_SECONDS") ?? "", NumberStyles.Float, CI, out float sv) ? sv : 45f;
            L.AppendLine("the baked city " + (CityTileCache.On ? "ON" : "OFF: " + CityTileCache.Why) + "; night " + NightGlow.On);
            if (!CityTileCache.On) SignalNumbersCheck.playOk = false;
            foreach (var sp in spots.Split(';'))
            {
                var f = sp.Split(','); var at = new Vector2(float.Parse(f[0], CI), float.Parse(f[1], CI));
                var all = CitySignals.All(map, trims);
                CitySignals.Junction j = null; int ji = -1; float bd = 60f;
                for (int i = 0; i < all.Count; i++) { float d = Vector2.Distance(all[i].centre, at); if (all[i].signal && d < bd) { bd = d; j = all[i]; ji = i; } }
                if (j == null) { L.AppendLine("(" + sp + "): no signalised junction here"); continue; }
                foreach (bool on in new[] { false, true })
                {
                    SignalNumbers.On = on; SignalNumbers.Tiles = SignalNumbers.Heads = SignalNumbers.Changed = SignalNumbers.Lost = 0; SignalNumbers.WorstMs = 0f;
                    var p = new Vector3(j.centre.x, j.roadY + 30f, j.centre.y);
                    player.Body.position = p; player.transform.position = p;
                    world.DropAll();
                    float t0 = Time.realtimeSinceStartup; int calm = 0, was = -1;
                    // its nine tiles and their signals: until the count of standing signal tiles has not moved for 3 s
                    while (Time.realtimeSinceStartup - t0 < 90f && calm < 6)
                    {
                        yield return new WaitForSeconds(0.5f);
                        int n = 0; foreach (var _ in world.LiveSignals) n++;
                        calm = n == was && n > 0 ? calm + 1 : 0; was = n;
                    }
                    var heads = Gather(world, map, trims, all);
                    int samples = 0, wrong = 0, dark = 0, halo = 0, crossing = 0; var ever = new HashSet<HeadNow>();
                    for (float t1 = Time.time; Time.time - t1 < secs;)
                    {
                        yield return new WaitForSeconds(1f);
                        yield return new WaitForEndOfFrame();
                        var greens = new Dictionary<int, HeadNow>(); HeadNow ga = null, gb = null;
                        foreach (var h in heads)
                        {
                            if (h.tex == null) continue;
                            int lit = -1, count = 0;
                            for (int k = 0; k < 3; k++) { var c = h.tex.GetPixel((int)(h.u[k] * h.tex.width), (int)(h.v * h.tex.height)); if (Mathf.Max(c.r, c.g, c.b) > 0.6f) { lit = (int)(h.u[k] * 4f); count++; } }
                            samples++;
                            var want = CitySignals.AspectOf(h.channel, CitySignals.Now);
                            if (count != 1) { dark++; continue; }
                            if (lit != (int)want) { wrong++; ever.Add(h); }
                            if (h.halos != null && NightGlow.On)
                            {
                                var hc = h.halos.colors32; int on3 = -1;
                                for (int k = 0; k < 3; k++) { var c = hc[(h.halo + k) * 4]; if (c.r + c.g + c.b > 60) on3 = k; }
                                if (on3 != (want == CitySignals.Aspect.Red ? 0 : want == CitySignals.Aspect.Yellow ? 1 : 2)) halo++;
                            }
                            if (h.junction == ji && lit == (int)CitySignals.Aspect.Green)
                                foreach (var o in greens.Values) if (o.group != h.group && Mathf.Abs(Vector2.Dot(o.face, h.face)) < 0.5f) { ga = o; gb = h; }
                            if (h.junction == ji && lit == (int)CitySignals.Aspect.Green && !greens.ContainsKey(h.group)) greens[h.group] = h;
                        }
                        if (ga != null) crossing++;
                    }
                    L.AppendLine(string.Format(CI, "j{0} ({1:0}, {2:0}) {3}: {4} heads on {5} signal tiles; {6} readings: {7} show another light than the traffic obeys ({8:0.0} %), on {9} heads; {10} halos with another light; not one lens lit {11}; seconds with crossing ways green at this junction {12}",
                        j.id, j.centre.x, j.centre.y, on ? "corrected" : "as baked", heads.Count, was, samples, wrong, 100f * wrong / Mathf.Max(1, samples), ever.Count, halo, dark, crossing));
                    L.AppendLine(string.Format(CI, "    SignalNumbers: tiles {0}, heads {1}, changed {2}, not found {3}, longest {4:0.00} ms", SignalNumbers.Tiles, SignalNumbers.Heads, SignalNumbers.Changed, SignalNumbers.Lost, SignalNumbers.WorstMs));
                    // the pictures: at one second of the clock, where the baked numbers show two crossing ways green (found once, off)
                    if (!on) { when = -1; float bestD = -1f; for (int i = 0; i < heads.Count; i++) for (int k = i + 1; k < heads.Count; k++)
                        {
                            var x = heads[i]; var y = heads[k];
                            if (x.junction != ji || y.junction != ji || x.group == y.group || Mathf.Abs(Vector2.Dot(x.face, y.face)) > 0.5f) continue;
                            for (double t = 0; t < 300; t += 0.5)
                                if (CitySignals.AspectOf(x.baked, t) == CitySignals.Aspect.Green && CitySignals.AspectOf(y.baked, t) == CitySignals.Aspect.Green && CitySignals.AspectOf(x.baked, t + 2) == CitySignals.Aspect.Green && CitySignals.AspectOf(y.baked, t + 2) == CitySignals.Aspect.Green)
                                { float d = -Vector2.Distance(new Vector2(x.at.x, x.at.z), new Vector2(y.at.x, y.at.z)); if (when < 0 || d > bestD) { when = t + 1; bestD = d; viewA = x; viewB = y; } break; }
                        }
                        L.AppendLine(when < 0 ? "    no second with crossing ways green by the baked numbers" : string.Format(CI, "    pictures at second {0:0.0} of the clock: by the baked numbers both ways green, the traffic obeys {1} and {2}", when, CitySignals.AspectOf(viewA.channel, when), CitySignals.AspectOf(viewB.channel, when))); }
                    if (when >= 0)
                        foreach (int hour in new[] { TimeOfDay.Night, TimeOfDay.Noon })
                        {
                            if (sun != null) TimeOfDay.Apply(hour, sun);
                            var d = (viewA.face + viewB.face).normalized; var c = (viewA.at + viewB.at) * 0.5f;
                            var eye = c + new Vector3(d.x, 0f, d.y) * 26f; eye.y = j.roadY + 1.8f;
                            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c + Vector3.down * 0.8f - eye)); cam.fieldOfView = 48f;
                            for (int w = 0; w < 40; w++) yield return null;
                            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c + Vector3.down * 0.8f - eye));
                            yield return new WaitForEndOfFrame();
                            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c + Vector3.down * 0.8f - eye));   // (after every rig's LateUpdate)
                            CitySignals.Tick(when);
                            Shot(cam, output, Path.Combine(SignalNumbersCheck.OutDir, "j" + j.id + (hour == TimeOfDay.Night ? "_night" : "_noon") + (on ? "_on" : "_off") + ".png"), heads, ji);
                        }
                    if (sun != null) TimeOfDay.Apply(TimeOfDay.Night, sun);
                    if (heads.Count == 0 || (on && (wrong > samples / 100 || halo > samples / 100))) SignalNumbersCheck.playOk = false;
                }
            }
            End(null);
        }
        HeadNow viewA, viewB; double when;

        /// <summary>Every standing head: its lenses' places on the lamp texture, its halos, and the channel its approach has in the game's table
        /// (CitySignals.Build run on it: the head at the same place facing the same way).</summary>
        static List<HeadNow> Gather(CityWorld world, CityMap map, CityMeshes.Trims trims, IReadOnlyList<CitySignals.Junction> all)
        {
            var list = new List<HeadNow>(); var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            foreach (var st in new List<CitySignals.SignalTile>(world.LiveSignals))
            {
                if (st == null || st.lamps == null) continue;
                var tile = world.transform.Find("Tile_" + st.tx + "_" + st.tz); if (tile == null) continue;
                var lens = tile.Find("SignalLenses"); var hal = tile.Find("SignalHalos");
                var tex = lens != null ? lens.GetComponent<Renderer>().sharedMaterial.mainTexture as Texture2D : null;
                var truth = CitySignals.Build(map, trims, world.Buildings, null, null, st.tx, st.tz);
                foreach (var m in new[] { truth.mesh, truth.lamps, truth.halos }) if (m != null) Destroy(m);
                st.lamps.GetVertices(v); st.lamps.GetNormals(n); st.lamps.GetUVs(0, uv);
                for (int h = 0; h * 12 < v.Count; h++)
                {
                    var p = tile.position + (v[h * 12 + 4] + v[h * 12 + 6]) * 0.5f; var f = new Vector2(n[h * 12].x, n[h * 12].z);
                    int best = -1; float bd = 36f;
                    for (int i = 0; i < truth.heads.Count; i++)
                    {
                        if ((truth.heads[i].face - f).sqrMagnitude > 0.0004f) continue;
                        float d2 = new Vector2(truth.heads[i].pos.x - p.x, truth.heads[i].pos.z - p.z).sqrMagnitude;
                        if (d2 < bd) { bd = d2; best = i; }
                    }
                    if (best < 0) continue;
                    var hn = new HeadNow { at = p, face = f, tex = tex, v = uv[h * 12].y, halos = hal != null ? hal.GetComponent<MeshFilter>().sharedMesh : null, halo = h * 3, channel = truth.heads[best].channel, baked = st.haloLens != null && st.haloLens.Length > h * 3 ? st.haloLens[h * 3] >> 2 : -1, group = truth.heads[best].group, junction = -1 };
                    for (int k = 0; k < 3; k++) hn.u[k] = uv[h * 12 + k * 4].x;
                    float jd = 90f;
                    for (int i = 0; i < all.Count; i++) { if (!all[i].signal) continue; float d = Vector2.Distance(all[i].centre, new Vector2(p.x, p.z)); if (d < jd) { jd = d; hn.junction = i; } }
                    list.Add(hn);
                }
            }
            return list;
        }

        /// <summary>The game's own camera and picture (CarDotsShots.Render: all eight bits, its grade, its occlusion), and which head shows
        /// what on it, by name of the light.</summary>
        static void Shot(Camera cam, PSXCameraOutput output, string path, List<HeadNow> heads, int ji)
        {
            int w = CarDotsShots.W, h = CarDotsShots.H; float aspect = cam.aspect;
            try
            {
                CarDotsShots.W = 1916; CarDotsShots.H = 1027; cam.aspect = 1916f / 1027f;
                CarDotsShots.PlayerAO.Set(true);
                var tex = CarDotsShots.Render(cam, output, true);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
                var sb = new StringBuilder("    " + Path.GetFileName(path) + ":");
                foreach (var x in heads)
                {
                    if (x.junction != ji || Vector3.Dot(x.at - cam.transform.position, new Vector3(x.face.x, 0f, x.face.y)) > 0f) continue;
                    var q = cam.WorldToScreenPoint(x.at); if (q.z <= 0f) continue;
                    var vp = cam.WorldToViewportPoint(x.at); if (vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;
                    int lit = -1; for (int k = 0; k < 3; k++) { var c = x.tex.GetPixel((int)(x.u[k] * x.tex.width), (int)(x.v * x.tex.height)); if (Mathf.Max(c.r, c.g, c.b) > 0.6f) lit = (int)(x.u[k] * 4f); }
                    sb.Append(string.Format(CI, " [{0:0},{1:0} way {2}: shows {3}, traffic obeys {4}]", vp.x * 1916f, (1f - vp.y) * 1027f, x.group, lit < 0 ? "nothing" : ((CitySignals.Aspect)lit).ToString(), CitySignals.AspectOf(x.channel, CitySignals.Now)));
                }
                SignalNumbersCheck.playLog.AppendLine(sb.ToString());
            }
            catch (System.Exception ex) { SignalNumbersCheck.playLog.AppendLine("picture failed: " + ex.Message); SignalNumbersCheck.playOk = false; }
            finally { CarDotsShots.PlayerAO.Restore(); CarDotsShots.W = w; CarDotsShots.H = h; cam.aspect = aspect; }
        }
    }
}

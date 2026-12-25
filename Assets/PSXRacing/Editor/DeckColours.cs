using System.Collections;
using System.Collections.Generic;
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
    /// A DRIVABLE DECK IN THE GAME'S OWN CHAIN (12-25, the owner's picture of 7 LEVELS: everything striped yellow and black): Charlotte played, the
    /// deck's tile out of a shipped pack, the HD tier, the road ages on, the car on its place of the deck run's grid, the game's chase view.
    /// Four states of the same tile in one run:
    ///   plain  no road ages: the colours as the pack holds them (the measure for the others)
    ///   old    AsphaltRoads.KeepOwn off, as shipped until PC142; the faces' lost kind (255) is written 10, which is what the shader made of it then
    ///   belt   the same loss, the shader left alone with it
    ///   new    KeepOwn on: every colour of the deck's faces must be the pack's
    /// It counts what each face is told to be, on the mesh the renderer draws, and photographs it if there is a card.
    ///   PSX_DL_PACK a build's CityTiles folder (PSX_DL_PACK2 a second one, for the states named "new@2"); PSX_DL_DECK way (255159816: 7 LEVELS, UPTOWN); PSX_DL_OUT folder; PSX_DL_TAG; PSX_DL_STATES; PSX_DL_HOURS "night,noon"
    ///   PSX_PROFILE=PC PSX_HD=1 PSX_CAR_HD=1 PSX_TEX=enhanced, no PSX_CITY_ / PSX_DECK_ switch (the pack would be refused)
    ///   Unity -batchmode [-nographics: the count alone] -executeMethod PSXRacing.EditorTools.DeckColours.Run   (no -quit)
    /// </summary>
    public static class DeckColours
    {
        internal static readonly StringBuilder log = new StringBuilder(); internal static int failures; internal static string dir;
        internal static string Env(string k, string d = "") { var s = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(s) ? d : s; }
        internal static void Say(string s) { log.AppendLine(s); Debug.Log("[DeckColours] " + s); Save(); }
        internal static void Fail(string s) { failures++; Say("FAIL " + s); }
        internal static void Save() => File.WriteAllText(Path.Combine(dir, "deck_colours_" + Env("PSX_DL_TAG", "run") + ".txt"), log.ToString());
        internal static void Finish() { Say(failures == 0 ? "ALL PASS" : failures + " FAILED"); EditorApplication.Exit(failures == 0 ? 0 : 1); }

        public static void Run()
        {
            dir = Env("PSX_DL_OUT", "Screenshots"); Directory.CreateDirectory(dir);
            try
            {
                CityMeshes.PlayerViewForTools = true;
                Pack(Env("PSX_DL_PACK"));
                foreach (var lt in new[] { LogType.Log, LogType.Warning, LogType.Error, LogType.Assert }) Application.SetStackTraceLogType(lt, StackTraceLogType.None);
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) CityMeshTrees.Enabled = false;
                EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(TrackCatalog.IndexOf("Charlotte"))].path);
                if (!PSXRacing.LifeSim.CityFrontEnd.FillFreeRoam(PSXRacing.LifeSim.CityFrontEnd.DefaultCarId(), TimeOfDay.Night, 0, out _)) throw new System.Exception("free roam refused");
                EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
            }
            catch (System.Exception e) { Debug.LogException(e); Fail(e.Message); Finish(); }
        }
        /// <summary>Another build's tiles, taken as this one's while they are opened (RaceStartCheck's way); the heights keep this project's own stamp.</summary>
        internal static void Pack(string pack)
        {
            string own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            var m = CityTileCache.Manifest.Load(pack) ?? throw new System.Exception("no pack at " + pack);
            System.Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", pack);
            CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Enabled = CityTileCache.Force = true; CityTileCache.Reset();
            bool on = CityTileCache.On; Say((on ? "tiles read: " : "NO PACK: ") + CityTileCache.Why); CityTileCache.EditorFingerprint = () => own;
            if (!on) throw new System.Exception("the pack was refused");
        }
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState; new GameObject("DeckColoursRunner").AddComponent<DeckColoursRunner>();
        }
    }

    public class DeckColoursRunner : MonoBehaviour
    {
        void Awake()
        {
            // (no card: no camera draws, the log stays small)
            if (!Card) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind;
        }
        void OnDestroy() { UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext c, List<Camera> cams) { foreach (var k in cams) if (k != null) k.cullingMask = 0; }
        static bool Card => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Start()
        {
            float t0 = Time.realtimeSinceStartup; CityMode mode = null;
            while (Time.realtimeSinceStartup - t0 < 1500f) { mode = CityMode.Instance; if (mode != null && mode.Live && mode.player != null && mode.world != null && mode.world.Map != null) break; yield return null; }
            if (mode == null || !mode.Live) { DeckColours.Fail("free roam did not start"); DeckColours.Finish(); yield break; }
            DeckColours.Say($"free roam after {Time.realtimeSinceStartup - t0:0} s, {SystemInfo.graphicsDeviceName}");
            var world = mode.world; var map = world.Map; var car = mode.player; var rb = car.GetComponent<Rigidbody>();
            foreach (var mb in car.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;
            uint way = uint.Parse(DeckColours.Env("PSX_DL_DECK", "255159816")); var d = CityDecks.All.FirstOrDefault(k => k.way == way);
            if (d == null || !CityDecks.Solve(map, d)) { DeckColours.Fail("deck " + way + " is not drivable: " + d?.why); DeckColours.Finish(); yield break; }
            if (Card) PCLook.On(DeckColours.log);
            AsphaltLook.On = true; AsphaltLook.Push();
            // the last place of the run's grid (CityMode.SetupDeckRun: 9 m before the line, 6.5 m a row, four cars)
            var go = new GameObject("DeckColoursPath"); var path = go.AddComponent<TrackPath>();
            if (!DeckRun.BuildPath(map, d, path, out int line)) { DeckColours.Fail("no run on " + way); DeckColours.Finish(); yield break; }
            int i0 = Mathf.Clamp(line - Mathf.RoundToInt((9f + 3 * 6.5f) / path.spacing), 0, path.Count - 2);
            var at = path.GetPoint(i0) + Vector3.up * 0.35f; var fwd = path.GetTangent(i0); fwd.y = 0f; var rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            Destroy(go);
            var mid = d.W3(0f, 0f, 0f); int tx = Mathf.FloorToInt(mid.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(mid.z / CityMeshes.TileSize);
            DeckColours.Say($"deck {way} ({d.Label}), tile {tx},{tz}; car at {at}");
            string plain = null;
            foreach (var word in DeckColours.Env("PSX_DL_STATES", "plain,old,belt,new").Split(','))
            {
                // ("new@2": the same out of PSX_DL_PACK2, from there on)
                string state = word.Split('@')[0], name = word.Replace('@', '_');
                if (word.EndsWith("@2") && CityTileCache.Dir != DeckColours.Env("PSX_DL_PACK2")) { world.DropAll(); DeckColours.Pack(DeckColours.Env("PSX_DL_PACK2")); plain = null; }
                AsphaltRoads.KeepOwn = state == "new" || state == "plain"; AsphaltLook.On = state != "plain";
                rb.isKinematic = true; car.TeleportTo(at, rot);
                world.DropAll(); yield return null; world.EnsureRing(at, 1); world.EnsureRing(mid, 1);
                // (stood, and - with the road ages on - its lanes numbered: a worker's job, seconds behind the tile)
                Transform roads = null; float t1 = Time.realtimeSinceStartup; bool there = false;
                while (Time.realtimeSinceStartup - t1 < 60f && !there)
                {
                    var tile = world.transform.Find("Tile_" + tx + "_" + tz); roads = tile != null ? tile.Find("Roads") : null;
                    there = roads != null && (state == "plain" || Numbered(roads));
                    if (!there) yield return new WaitForSecondsRealtime(0.5f);
                }
                if (roads == null) { DeckColours.Fail(state + ": the deck's tile never stood"); continue; }
                DeckColours.Say($"  {name}: ready after {Time.realtimeSinceStartup - t1:0.0} s");
                if (!there) { DeckColours.Fail($"{state}: the lanes never got their numbers (asked for {roads.GetComponent<AsphaltRoadStream>() != null}, {AsphaltRoads.Tiles} tiles have them, {AsphaltRoads.Changed} changed)"); Count(roads, state, out _, out _, out _); continue; }
                string hash = Count(roads, state, out var mesh, out int slot, out int lost);
                if (state == "plain") plain = hash;
                if (state == "new" && plain != null) { if (hash == plain) DeckColours.Say("PASS new: every face of the deck has the pack's own colour"); else DeckColours.Fail("new: the deck's colours are not the pack's"); }
                if ((state == "old" || state == "belt") && lost == 0) DeckColours.Fail(state + ": nothing was lost, so this run does not show the fault");
                if (state == "old" && slot >= 0)
                {
                    var c = mesh.colors32; foreach (int v in mesh.GetTriangles(slot)) if (c[v].a == 255) c[v].a = 10;
                    mesh.colors32 = c;
                }
                if (Card) yield return Shots(d, car, rb, name, world);
            }
            DeckColours.Finish();
        }

        static bool Numbered(Transform roads)
        {
            var second = roads.GetComponent<MeshRenderer>().additionalVertexStreams; var mesh = roads.GetComponent<MeshFilter>().sharedMesh;
            var c = second != null ? second.colors32 : mesh.colors32; if (c.Length == 0) return false;
            // (any lane of the tile: they are all written in one go, and a two-lane street alone may have found no road)
            var mats = roads.GetComponent<MeshRenderer>().sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                if (mats[s] != null && mats[s].shader.name != "PSX/DeckRoom") foreach (int v in mesh.GetTriangles(s)) if (c[v].a < 128) return true;
            return false;
        }

        /// <summary>What the faces of the deck's slot are told to be, on the mesh the renderer draws (its second stream first, if it has one), and the colours of every other slot.</summary>
        static string Count(Transform roads, string state, out Mesh mesh, out int slot, out int lost)
        {
            var mr = roads.GetComponent<MeshRenderer>(); mesh = roads.GetComponent<MeshFilter>().sharedMesh; slot = -1; lost = 0; string hash = "";
            var second = mr.additionalVertexStreams; var cols = second != null && second.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) ? second.colors32 : mesh.colors32;
            DeckColours.Say($"{state}: roads' mesh {mesh.vertexCount} vertices, readable {mesh.isReadable}, colours {cols.Length}{(second != null ? " (second stream)" : "")}, road ages on {AsphaltRoads.Tiles} tiles since load");
            var mats = mr.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var used = new HashSet<int>(mesh.GetTriangles(s)); if (used.Count == 0) continue;
                string sh = s < mats.Length && mats[s] != null ? mats[s].shader.name : "?";
                if (cols.Length == 0) { DeckColours.Say($"    {s} {mats[s]?.name} [{sh}] {used.Count}: no colours"); continue; }
                if (sh == "PSX/DeckRoom")
                {
                    slot = s; ulong h = 14695981039346656037UL; foreach (int v in used.OrderBy(v => v)) { var c = cols[v]; h = (h ^ (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24)) * 1099511628211UL; if (c.a > 12) lost++; }
                    hash = h.ToString("x16");
                    DeckColours.Say($"    {s} {mats[s].name} [{sh}] {used.Count} vertices by kind: " + string.Join(", ", used.GroupBy(v => cols[v].a).OrderBy(g => g.Key).Select(g => g.Key + ": " + g.Count())) + "; hash " + hash);
                }
                else DeckColours.Say($"    {s} {mats[s]?.name} [{sh}] {used.Count}: white {used.Count(v => cols[v].r == 255 && cols[v].g == 255 && cols[v].b == 255 && cols[v].a == 255)}");
            }
            return hash;
        }

        IEnumerator Shots(CityDecks.Deck d, CarController car, Rigidbody rb, string state, CityWorld world)
        {
            var cam = Camera.main; var chase = cam.GetComponent<ChaseCamera>(); var sun = NightLookShots.FindSun();
            foreach (var hour in DeckColours.Env("PSX_DL_HOURS", "night,noon").Split(','))
            {
                TimeOfDay.Apply(hour == "noon" ? TimeOfDay.Noon : TimeOfDay.Night, sun); var g = FindAnyObjectByType<PSXGlobals>(); if (g != null) g.Apply(); NightGlow.PreviewAll(false); CarLights.PushGlobals();
                // his view: the car on its wheels, the game's own chase camera behind it
                if (chase != null) chase.enabled = true; rb.isKinematic = false; for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
                for (int i = 0; i < 60; i++) yield return null;
                yield return One(cam, world, $"{state}_{hour}_1_chase");
                if (chase != null) { chase.enabled = false; cam.transform.position += car.transform.forward * 24f; for (int i = 0; i < 15; i++) yield return null; yield return One(cam, world, $"{state}_{hour}_1b_his_place"); }
                // the deck seen from the street beside it, then inside: an aisle and the stalls
                if (chase != null) chase.enabled = false; rb.isKinematic = true;
                float xi = d.x0 + 3f, hz = d.hv * 0.5f; Vector2 E = d.EntryP, nL = d.EntryN; var dr = E + nL * (d.driveLen + 4f);
                var views = new List<(string n, Vector3 eye, Vector3 to)>
                {
                    ("2_entrance", new Vector3(d.W(dr.x, dr.y).x, d.roadY + 1.5f, d.W(dr.x, dr.y).y), d.W3(E.x - nL.x * 12f, 1.0f, E.y - nL.y * 12f)),
                    ("3_inside", d.W3(xi, CityDecks.BayA(d, 1, xi) + 1.3f, -hz - 1.2f), d.W3(d.x1, CityDecks.BayA(d, 1, d.x1) + 1.0f, -hz)),
                    ("4_stalls", d.W3(-4f, CityDecks.BayA(d, 1, -4f) + 1.6f, -hz + 1.5f), d.W3(2f, CityDecks.BayA(d, 1, 2f) + 0.2f, -d.hv + 0.5f)),
                };
                foreach (var v in views)
                {
                    cam.transform.SetPositionAndRotation(v.eye, Quaternion.LookRotation(v.to - v.eye, Vector3.up)); for (int i = 0; i < 15; i++) yield return null;
                    yield return One(cam, world, $"{state}_{hour}_{v.n}");
                }
            }
            if (chase != null) chase.enabled = true;
        }

        static IEnumerator One(Camera cam, CityWorld world, string name)
        {
            PCLook.Also = c => { CityPropKit.DrawBldg(c); CityPropKit.DrawProps(c); };
            PCLook.Trees(cam, world); SunShadows.RenderFor(cam);
            var t = PCLook.Shot(cam); File.WriteAllBytes(Path.Combine(DeckColours.dir, name + ".png"), t.EncodeToPNG()); Destroy(t);
            DeckColours.Say("    picture " + name); yield return null;
        }
    }
}

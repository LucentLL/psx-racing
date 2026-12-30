using System;
using System.Collections.Generic;
using System.Diagnostics;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace PSXRacing
{
    /// <summary>
    /// THE DRAG STRIP (dragstrip-1225; the owner, 2026-12-25: a drag event as a player lives it - drive to the strip, wait in
    /// line, race). This class stands the place up in the streamed city: the site's own meshes (<see cref="DragSite"/>, made
    /// offline) over the ground <see cref="DragCut"/> cleared for them.
    ///
    /// WHEN. LAB "dragstrip" (PSX_DRAGSTRIP), default ON since PC148 (=0: off); a flip takes effect with the next load of the city, never in a standing
    /// one. While no city stands (behind the loading screen) the hook on the tiles is armed, the few buildings of the map that stand
    /// on the site are taken out of the far city's lists, and the meshes are made and their colliders cooked, a few ms a frame. When
    /// the city is there everything is at hand: a piece is drawn while one of the city tiles under it stands.
    ///
    /// NEVER HOUSES ON THE TRACK. If a tile of the site cannot be cleared (a file that cannot be read, a city built live instead of
    /// from its files), the strip is not opened: every tile is read again uncut, the city stands as it always did, and the log says
    /// why (<see cref="Why"/>). It stays closed until the game is started again.
    /// </summary>
    public sealed partial class DragStrip : MonoBehaviour
    {
        /// <summary>LAB "dragstrip": the choice as of the last load.</summary>
        [UnityEngine.Scripting.Preserve]
        public static bool On = Environment.GetEnvironmentVariable("PSX_DRAGSTRIP") != "0";
        public const string RowId = "dragstrip";

        /// <summary>The strip stands in this city.</summary>
        public static bool Open => armed && root != null;
        /// <summary>What stands in the city, for the tools (null while the strip is not open).</summary>
        public static GameObject Root => root;
        /// <summary>Its frame, heights and paths (null until it was first read).</summary>
        public static DragSite Site => site;
        /// <summary>The strip's name while this car is on its grounds, else null (the boulevard before it is a street).</summary>
        public static string NameAt(CarController car)
        {
            if (!Open || site == null || car == null) return null; var p = car.transform.position; var q = site.Strip(p.x, p.z);
            return q.x > -578f && q.x < 1260f && Mathf.Abs(q.y) < 260f && site.Dist(q.x, q.y) < 25f ? DragRun.Place : null;
        }
        /// <summary>He holds it there with a brake: gas against it in the water box, a wait at the lanes, a stand in the pits. Gas alone that
        /// moves nothing is still a car that is stuck.</summary>
        public static bool Held(CarController car) => Open && car != null && (car.brakeInput > 0.15f || car.handbrakeInput) && NameAt(car) != null;
        /// <summary>Why the strip is not open (the log, the tools).</summary>
        public static string Why { get; private set; } = "the row is off";

        static DragSite site;
        static bool armed, broken;
        static CityMap clearedMap; static Dictionary<long, List<CityBuildings.B>> clearedLots;

        /// <summary>The row's choice, a pending one too: the city is prepared before the row's own switch is written.</summary>
        /// <summary>The row as it is chosen now, before the city it takes effect in is loaded (menus).</summary>
        public static bool Chosen => Wanted;
        static bool Wanted
        {
            get
            {
                if (broken || !PlatformProfile.PC) return false;
                var r = LabSwitches.Find(RowId);
                return r != null && r.Present ? r.Chosen : On;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("DragStrip"); DontDestroyOnLoad(go); go.AddComponent<DragStrip>();
            SceneManager.sceneUnloaded += _ => { try { if (CityWorld.Active == null) Sync(); } catch (Exception e) { Fell(e); } };
        }

        static void Fell(Exception e) { Debug.LogException(e); Close("it failed: " + e.Message); }

        // ---- before the city -----------------------------------------------------------------------------------------
        void Update()
        {
            var w = CityWorld.Active;
            try
            {
                if (w != null) { if (armed && root == null) Stand(w); return; }
                if (SceneGate.Waiting || CityMap.Loaded != null) Sync();
                if (armed && SceneGate.Waiting) Make(6.0);
            }
            catch (Exception e) { Fell(e); }
        }

        /// <summary>No city stands: the row's choice is put in place. Nothing to do costs a few compares.</summary>
        static void Sync()
        {
            if (!Wanted) { if (armed) { Disarm(); Why = "the row is off"; } return; }
            var map = CityMap.Loaded; var lots = CityWorld.SharedBuildings;
            if (armed && !DragCut.Failed && ReferenceEquals(map, clearedMap) && ReferenceEquals(lots, clearedLots)) return;
            var clock = Stopwatch.StartNew();
            if (site == null)
            {
                var t = Resources.Load<TextAsset>(DragSite.ResourcePath);
                if (t == null) { broken = true; Why = "its file is not in this build"; Debug.LogWarning("[DragStrip] " + Why); return; }
                var s = DragSite.Read(t.bytes); Resources.UnloadAsset(t); s.ReadPieces(); site = s;
            }
            PutBack();
            DragCut.Arm(site); armed = true; Why = "";
            clearedMap = map; clearedLots = lots;
            if (map != null && lots != null) TakeOut(map, lots);
            readMs += clock.Elapsed.TotalMilliseconds;
        }

        static void Disarm() { StreetLights.FieldWhiteOverride = null; PutBack(); DragCut.Arm(null); armed = false; clearedMap = null; clearedLots = null; }

        // the far city draws its buildings from these two lists (CityProxies, CityFar): what stands on the site leaves them
        static readonly List<CityMap.Footprint> hid = new List<CityMap.Footprint>();
        static readonly List<(List<CityBuildings.B> from, int at, CityBuildings.B lot)> took = new List<(List<CityBuildings.B>, int, CityBuildings.B)>();
        static void TakeOut(CityMap map, Dictionary<long, List<CityBuildings.B>> lots)
        {
            DragCut.Settle();   // (the tiles' cut reads the same lists: first)
            foreach (var f in map.footprints)
                if (!f.hidden && DragCut.FootprintOnSite(site, f)) { f.hidden = true; hid.Add(f); }
            foreach (var kv in lots)
                for (int i = kv.Value.Count - 1; i >= 0; i--)
                    if (DragCut.LotOnSite(site, kv.Value[i])) { took.Add((kv.Value, i, kv.Value[i])); kv.Value.RemoveAt(i); }
            Debug.Log($"[DragStrip] the site is cleared: {hid.Count} footprints and {took.Count} lots of the map stand aside");
        }
        /// <summary>Buildings of the map that stand aside for the site (0 while the row is off).</summary>
        public static int Aside => hid.Count + took.Count;
        static void PutBack()
        {
            foreach (var f in hid) f.hidden = false;
            for (int i = took.Count - 1; i >= 0; i--) took[i].from.Insert(took[i].at, took[i].lot);
            hid.Clear(); took.Clear();
        }

        /// <summary>For what is made anew with every city: not saved, and gone with the next scene once nothing shows it (DontSave alone keeps it for good, a load at a time).</summary>
        internal const HideFlags WithCity = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        // ---- the meshes: made once, kept for every load after ----------------------------------------------------------
        static Mesh[] meshes; static int madeN; static double madeMs, readMs;
        static bool Collides(DragSite.Kind k) => k == DragSite.Kind.Paving || k == DragSite.Kind.Solid;

        static void Make(double ms)
        {
            var P = site.Pieces; if (meshes == null) meshes = new Mesh[P.Length];
            int all = P.Length + (InOne ? Kinds.Length : 0); if (madeN >= all) return;
            var clock = Stopwatch.StartNew();
            while (madeN < all && clock.Elapsed.TotalMilliseconds < ms)
            {
                if (madeN >= P.Length) { MakeWhole(madeN++ - P.Length); continue; }
                var p = P[madeN];
                var m = new Mesh { name = "DragStrip " + p.kind + " " + madeN, hideFlags = HideFlags.DontSave };
                if (p.v.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(p.v); m.SetNormals(p.n); m.SetUVs(0, p.uv);
                m.subMeshCount = p.subs.Length;
                for (int i = 0; i < p.subs.Length; i++) m.SetIndices(p.idx, p.subs[i].start, p.subs[i].count, MeshTopology.Triangles, i, false);
                m.RecalculateBounds();
                if (p.kind == DragSite.Kind.Paint) { var white = new Color32[p.v.Length]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255); m.colors32 = white; }   // (the rubber's shader reads it)
                if (Collides(p.kind)) Physics.BakeMesh(m.GetEntityId(), false, CityMeshes.CookOptions);
                if (p.kind != DragSite.Kind.Solid) m.UploadMeshData(false);
                meshes[madeN++] = m;
            }
            madeMs += clock.Elapsed.TotalMilliseconds;
        }

        // ---- in the city ---------------------------------------------------------------------------------------------
        static GameObject root;
        static GameObject[] stood; static int[] under;      // each piece, and the site's tiles beneath it (a bit each)
        static int shown;
        static int worn;

        static void Stand(CityWorld w)
        {
            var clock = Stopwatch.StartNew();
            string no = !CityTileCache.On ? "the city is built live (" + CityTileCache.Why + ")" : !CityTileCache.TreesOn ? "the city's trees are planted live" : null;
            if (no == null) foreach (var q in site.Tiles) if (!CityTileCache.Has(q.x, q.y)) { no = $"tile {q.x},{q.y} is not among the city's files"; break; }
            if (no != null) { Close(no); return; }
            int made = madeN; Make(double.MaxValue);
            double late = clock.Elapsed.TotalMilliseconds;
            root = new GameObject("DragStrip"); root.transform.SetParent(w.transform, false); root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Dress(); worn = SeasonDress.Worn;
            var P = site.Pieces; stood = new GameObject[P.Length]; under = new int[P.Length]; shown = 0;
            for (int i = 0; i < P.Length; i++) { stood[i] = StandPiece(P[i], meshes[i], i); under[i] = TilesUnder(P[i].at, meshes[i].bounds); }
            StandWhole(); StandShade();
            StandBoxes(); StandLamps(); StandGate(); StandDrive(); StandAhead(); StandPits(); StandLoose();
            SunShadows.Register(root);   // (it takes what is switched on)
            foreach (var go in stood) go.SetActive(false); if (gate != null) gate.SetActive(false);
            Show(w);
            DragRun.Begin(site, root.transform, mats[(int)DragSite.Mat.Lens], mats[(int)DragSite.Mat.Black]);
            Debug.Log($"[DragStrip] stands: {P.Length} pieces, {site.Lamps.Length} lamps in {clock.Elapsed.TotalMilliseconds:0.0} ms (before that {readMs:0} ms for its file and the lots that stand aside, {madeMs:0} ms of meshes made ahead, {Mathf.Max(0, P.Length - made)} of them only now, {late:0.0} ms), {wholes.Count} wholes; "
                      + $"tiles cut so far {DragCut.Cuts}, the longest {DragCut.WorstMs:0.0} ms on its worker");
        }

        static GameObject StandPiece(DragSite.Piece p, Mesh m, int i)
        {
            var go = new GameObject("Drag " + p.kind + " " + i); go.SetActive(false);
            go.transform.SetParent(root.transform, false); go.transform.position = p.at;
            go.layer = p.kind == DragSite.Kind.Paving || p.kind == DragSite.Kind.Paint ? CityWorld.RoadLayer : p.kind == DragSite.Kind.Solid ? CityWorld.SolidLayer : 0;
            if (p.kind != DragSite.Kind.Solid)
            {
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = MaterialsOf(p);
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                if (p.kind != DragSite.Kind.Thing) SunShadows.Exclude(go);   // (nothing lies under the paving to be shaded by it)
            }
            if (Collides(p.kind))
            {
                var c = go.AddComponent<MeshCollider>(); c.cookingOptions = CityMeshes.CookOptions; c.sharedMesh = m;
            }
            go.SetActive(true);
            return go;
        }

        static void StandBoxes()
        {
            // (the masts and the trees' posts: too thin for a mesh's faces at speed)
            var go = new GameObject("Drag posts") { layer = CityWorld.SolidLayer }; go.transform.SetParent(root.transform, false);
            foreach (var b in site.Boxes)
            {
                var one = new GameObject("post") { layer = CityWorld.SolidLayer }; one.transform.SetParent(go.transform, false);
                one.transform.SetPositionAndRotation(site.World(b.s, b.t, b.y), Quaternion.LookRotation(site.Down, Vector3.up));
                one.AddComponent<BoxCollider>().size = new Vector3(b.d, b.h, b.w);
            }
        }

        static int TilesUnder(Vector3 at, Bounds b)
        {
            float ts = CityMeshes.TileSize; int bits = 0; var T = site.Tiles;
            int x0 = Mathf.FloorToInt((at.x + b.min.x) / ts), x1 = Mathf.FloorToInt((at.x + b.max.x) / ts), z0 = Mathf.FloorToInt((at.z + b.min.z) / ts), z1 = Mathf.FloorToInt((at.z + b.max.z) / ts);
            for (int i = 0; i < T.Length; i++) if (T[i].x >= x0 && T[i].x <= x1 && T[i].y >= z0 && T[i].y <= z1) bits |= 1 << i;
            return bits;
        }

        void LateUpdate()
        {
            if (root == null) return;
            var w = CityWorld.Active; if (w == null) return;
            try { Show(w); } catch (Exception e) { Fell(e); }
        }

        /// <summary>The pieces over standing tiles. Every frame: a table lookup a tile.</summary>
        static void Show(CityWorld w)
        {
            if (DragCut.Failed) { Close(DragCut.FailWhy); return; }
            Windows(); var eye = Camera.main; if (eye != null) { Hue(eye.transform.position); Sheets(eye.transform.position); }
            float ts = CityMeshes.TileSize; int now = 0; var T = site.Tiles;
            for (int i = 0; i < T.Length; i++) if (w.TileLive(new Vector2((T[i].x + 0.5f) * ts, (T[i].y + 0.5f) * ts))) now |= 1 << i;
            if (worn != SeasonDress.Worn) { worn = SeasonDress.Worn; Dress(); for (int i = 0; i < site.Pieces.Length; i++) { var r = stood[i].GetComponent<MeshRenderer>(); if (r != null) r.sharedMaterials = MaterialsOf(site.Pieces[i]); } DressWholes(); }
            foreach (var (go, on) in ahead) { bool up = w.TileLive(on); if (go != null && go.activeSelf != up) go.SetActive(up); }   // (they stand off the site: by their own tile)
            if (now == shown) { PickWholes(now, false); return; }
            for (int i = 0; i < T.Length; i++)
                if ((now & ~shown & (1 << i)) != 0 && !DragCut.IsCut(T[i].x, T[i].y)) { Close($"tile {T[i].x},{T[i].y} stands uncleared"); return; }
            var clock = DragPace.Begin(); shown = now;
            for (int i = 0; i < stood.Length; i++) { bool up = (under[i] & now) != 0; if (stood[i].activeSelf != up) stood[i].SetActive(up); }
            DragPace.End("the pieces over a tile", clock); if (SceneGate.Waiting) PickWholes(now, true);
            if (gate != null) { bool up = (gateUnder & now) != 0; if (gate.activeSelf != up) gate.SetActive(up); }
        }

        /// <summary>The strip cannot stand: away with it, and the city's own tiles back.</summary>
        static void Close(string why)
        {
            broken = true; Why = why;
            Debug.LogError("[DragStrip] closed: " + why);
            bool cut = DragCut.AnyCut;
            if (root != null) Destroy(root);
            root = null; stood = null; gate = null;
            if (armed) Disarm();
            if (cut && CityWorld.Active != null) CityWorld.Active.DropAll();
        }
    }
}

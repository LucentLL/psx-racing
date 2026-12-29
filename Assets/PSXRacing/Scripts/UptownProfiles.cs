using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// THE TOWERS' MODELLED PROFILES (uptown4 12-29; the shapes by Codex, Charlotte_PC146_Uptown_R4: TowerRelief.cs): fins, belts,
    /// parapets and roof plant on Uptown's towers. They belong to LAB "UPTOWN LOOK": no object, mesh or draw of them exists with it off.
    ///
    /// NEAR (<see cref="Put"/>): a child of its tile, read from the tile's own wall mesh, in the walls' own material and fade.
    /// FAR (<see cref="UptownFarProfiles"/>): the coarse ones on the far skyline's towers.
    /// Both outside Scripts/City, so that no baked tile is made stale by them.
    /// </summary>
    public sealed class UptownProfiles : MonoBehaviour
    {
        public const string ChildName = "TowerProfiles";
        /// <summary>PSX_UPTOWNPROFILES=0: the look without them (the pictures, the cost).</summary>
        public static bool Wanted = System.Environment.GetEnvironmentVariable("PSX_UPTOWNPROFILES") != "0";
        /// <summary>Tiles that got theirs since load, their triangles, and the dearest one's milliseconds (the logs).</summary>
        public static int Made { get; private set; }
        public static int Triangles { get; private set; }
        public static double WorstMs { get; private set; }

        Mesh mesh;

        /// <summary>The profiles of a dressed Uptown tile, if it has a tower and has none yet. True when it did the work.</summary>
        public static bool Put(Transform tile, MeshRenderer walls)
        {
            if (!Wanted || walls == null || tile.Find(ChildName) != null || !walls.TryGetComponent<MeshFilter>(out var f) || f.sharedMesh == null) return false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var mats = walls.sharedMaterials; int slot = System.Array.FindIndex(mats, m => m != null && m.IsKeywordEnabled(UptownWear.Keyword));
            if (slot < 0) return false;
            var mesh = TowerRelief.Build(f.sharedMesh, slot);
            // (an empty child says "looked at": a tile with no tower is asked once)
            var go = new GameObject(ChildName) { layer = walls.gameObject.layer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(tile, false);
            if (mesh == null) return clock.Elapsed.TotalMilliseconds > 0.5;
            mesh.hideFlags = HideFlags.DontSave;
            go.AddComponent<UptownProfiles>().mesh = mesh;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mats[slot];
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = walls.receiveShadows;
            r.lightProbeUsage = walls.lightProbeUsage; r.reflectionProbeUsage = walls.reflectionProbeUsage;
            CityTileFade.Mark(r, CityTileFade.ModeBuildings);
            SunShadows.Exclude(go);
            Made++; Triangles += (int)(mesh.GetIndexCount(0) / 3); WorstMs = System.Math.Max(WorstMs, clock.Elapsed.TotalMilliseconds);
            return true;
        }

        /// <summary>The look is off: the tile's profiles go, and their mesh.</summary>
        public static void Drop(Transform tile)
        {
            var c = tile.Find(ChildName); if (c == null) return;
            if (c.TryGetComponent<UptownProfiles>(out var p)) p.Free();
            c.name = ChildName + " (gone)"; Kill(c.gameObject);
        }
        void Free() { if (mesh != null) Kill(mesh); mesh = null; }
        void OnDestroy() => Free();
        internal static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }

    /// <summary>The profiles on the far skyline (CitySkyline): one mesh, its three draws, in the skyline's own materials, bounds and hours,
    /// a tower's part left out exactly where the skyline leaves the tower to its tile.</summary>
    public sealed class UptownFarProfiles : MonoBehaviour
    {
        CityWorld city; CitySkyline sky; Mesh mesh;
        int[] all; int[] from, many, element; Vector2[] centre; float[] reach; bool[] mid, hidden;
        MeshRenderer[] rs, skyRs; readonly List<Material> own = new List<Material>(); readonly List<int> idx = new List<int>();
        public int Towers => from != null ? from.Length : 0;
        public int Triangles => all != null ? all.Length / 3 : 0;

        static CitySkyline of; static UptownFarProfiles now;
        /// <summary>Every frame of the look: made with the city's skyline, hidden with it, gone with the look.</summary>
        public static void Tick(CityWorld city, bool on, Camera cam)
        {
            var sky = city != null ? city.Skyline : null;
            if (!on || sky == null || !UptownProfiles.Wanted) { if (now != null) { UptownProfiles.Kill(now.gameObject); } now = null; of = null; return; }
            if (of != sky) { of = sky; now = Create(city, sky); }   // (asked once a skyline)
            if (now != null) now.Refresh(cam);
        }

        static UptownFarProfiles Create(CityWorld city, CitySkyline sky)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var sm = sky.MeshData; if (sm == null || sm.mesh == null || !sm.mesh.isReadable || sm.slots[0] != CityMeshes.Slot.FacadeGlass || city.Map == null) return null;
            var v = new List<Vector3>(); var u = new List<Vector2>(); var d = new List<Vector4>(); var c = new List<Color32>();
            sm.mesh.GetVertices(v); sm.mesh.GetUVs(0, u); sm.mesh.GetUVs(1, d); sm.mesh.GetColors(c);
            var ov = new List<Vector3>(); var ou = new List<Vector2>(); var od = new List<Vector4>(); var oc = new List<Color32>(); var ot = new List<int>(); var tile = new List<Vector2>();
            var relief = new TowerRelief(true, ov, ou, od, oc, ot);
            var from = new List<int>(); var many = new List<int>(); var element = new List<int>(); var centre = new List<Vector2>(); var reach = new List<float>(); var mid = new List<bool>();
            var fs = city.Map.footprints; float least = Least(city.Map, sky.TowerCount);
            for (int e = 0; e < sky.Elements.Count; e++)
            {
                int a = sm.ranges[0][e * 2], n = sm.ranges[0][e * 2 + 1], t0 = ot.Count;
                if (n < 3 || sm.bounds[e].max.y < 203f) continue;
                relief.Collect(v, u, d, c, sm.indices[0], a, a + n);
                if (ot.Count == t0) continue;
                var f = fs[sky.Elements[e]]; float r2 = 0f; foreach (var p in f.pts) r2 = Mathf.Max(r2, (p - f.centre).sqrMagnitude);
                from.Add(t0); many.Add(ot.Count - t0); element.Add(e); centre.Add(f.centre); reach.Add(Mathf.Sqrt(r2));
                mid.Add(Tall(city.Map, f.part && f.outline >= 0 ? f.outline : sky.Elements[e]) < least);
                var at = new Vector2(Mathf.Floor(f.centre.x / CityMeshes.TileSize), Mathf.Floor(f.centre.y / CityMeshes.TileSize)); while (tile.Count < ov.Count) tile.Add(at);
            }
            if (ot.Count == 0) { Debug.Log("[UptownProfiles] no tower on the skyline takes a profile"); return null; }
            var skyRs = sky.GetComponentsInChildren<MeshRenderer>(true); int draws = CitySkyline.DrawCount;
            var rs = new MeshRenderer[draws];
            var main = new MeshRenderer[draws];
            foreach (var r in skyRs) { var m = r.sharedMaterials; if (m.Length == 0 || m[0] == null || !m[0].HasProperty(PassId)) continue; int k = Mathf.RoundToInt(m[0].GetFloat(PassId)) - 1; if (k >= 0 && k < draws && main[k] == null && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh == sm.mesh) main[k] = r; }
            if (System.Array.IndexOf(main, null) >= 0) return null;

            var mesh = new Mesh { name = "Uptown | skyline profiles", hideFlags = HideFlags.DontSave };
            if (ov.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(ov); mesh.SetUVs(0, ou); mesh.SetUVs(1, od); mesh.SetUVs(2, tile); mesh.SetColors(oc); mesh.SetTriangles(ot, 0); mesh.RecalculateNormals(); mesh.MarkDynamic();
            var root = new GameObject("UptownFarProfiles") { hideFlags = HideFlags.DontSave }; root.transform.SetParent(sky.transform, false);
            var it = root.AddComponent<UptownFarProfiles>();
            it.city = city; it.sky = sky; it.mesh = mesh; it.all = ot.ToArray(); it.from = from.ToArray(); it.many = many.ToArray(); it.element = element.ToArray(); it.centre = centre.ToArray(); it.reach = reach.ToArray(); it.mid = mid.ToArray(); it.hidden = new bool[from.Count];
            it.skyRs = main; it.rs = rs;
            for (int k = 0; k < draws; k++)
            {
                var g = new GameObject("draw " + (k + 1)) { hideFlags = HideFlags.DontSave }; g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = rs[k] = g.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                SunShadows.Exclude(g);
                // the color draw in the skyline's own material (UptownWear puts the look on it); the depth draws in copies that wear it
                // too: without the keyword a profile's corners are a rib's, drawn in to nothing
                var m = main[k].sharedMaterials[0];
                if (k > 0) { m = new Material(m) { name = m.name + " (profiles)", hideFlags = HideFlags.DontSave }; m.DisableKeyword(CharlotteAir.Keyword); m.EnableKeyword(UptownWear.Keyword); it.own.Add(m); }
                r.sharedMaterial = m; r.enabled = false;
            }
            Debug.Log($"[UptownProfiles] the skyline: {from.Count} towers and parts, {it.Triangles} triangles, made in {clock.ElapsedMilliseconds} ms");
            return it;
        }
        static readonly int PassId = Shader.PropertyToID("_SkylinePass"), FogNearId = Shader.PropertyToID("_PSXFogNear");

        /// <summary>A building's height with its parts, and the least of the skyline's towers (CitySkyline.Pick: past them it is a mid-rise,
        /// drawn to MidDrawM only).</summary>
        static float Tall(CityMap map, int i) { if (tallFor != map) { tallFor = map; tall.Clear(); foreach (var p in map.footprints) if (p.part && p.outline >= 0 && (!tall.TryGetValue(p.outline, out float t) || p.h > t)) tall[p.outline] = p.h; } return tall.TryGetValue(i, out float h) ? Mathf.Max(h, map.footprints[i].h) : map.footprints[i].h; }
        static CityMap tallFor; static readonly Dictionary<int, float> tall = new Dictionary<int, float>();
        static float Least(CityMap map, int towers)
        {
            var h = new List<float>(); var fs = map.footprints;
            for (int i = 0; i < fs.Length; i++) { var f = fs[i]; if (f.part || f.gable || f.style == 3 || f.propKind != 0 || f.h < 20f && !f.hidden || (f.centre - map.uptown).sqrMagnitude > CitySkyline.CoreRadiusM * CitySkyline.CoreRadiusM) continue; h.Add(Tall(map, i)); }
            h.Sort(); return towers > 0 && h.Count >= towers ? h[h.Count - towers] : 0f;
        }

        void Refresh(Camera cam)
        {
            bool on = cam != null && skyRs[0] != null && skyRs[0].enabled;
            for (int k = 0; k < rs.Length; k++) if (rs[k].enabled != on) rs[k].enabled = on;
            if (!on) return;
            for (int k = 0; k < rs.Length; k++) rs[k].bounds = skyRs[k].bounds;   // (the squeezed towers' own, 60 m wider than they stand)
            // CitySkyline.Refresh's rule, tower for tower
            float fadeEnd = cam.farClipPlane * 0.997f, fadeStart = Mathf.Min(Shader.GetGlobalFloat(FogNearId), fadeEnd - 30f);
            if (fadeStart < 50f) fadeStart = Mathf.Min(50f, fadeEnd * 0.5f);
            var eye = cam.transform.position; var e2 = new Vector2(eye.x, eye.z); bool dirty = false; float midM = CitySkyline.MidDrawM;
            for (int e = 0; e < hidden.Length; e++)
            {
                float d2 = (e2 - centre[e]).sqrMagnitude, near = fadeStart - reach[e], farM = midM + reach[e];
                bool hide = near > 0f && d2 < near * near && city.TileLive(centre[e]) || mid[e] && d2 > farM * farM;
                if (hide != hidden[e]) { hidden[e] = hide; dirty = true; }
            }
            if (!dirty) return;
            idx.Clear();
            for (int e = 0; e < hidden.Length; e++) if (!hidden[e]) for (int k = from[e], end = from[e] + many[e]; k < end; k++) idx.Add(all[k]);
            mesh.SetTriangles(idx, 0, false);
        }

#if UNITY_EDITOR
        /// <summary>Tools: every tower of the far profiles as it stands now - its tile's own there, the far one drawn, the eye inside the line
        /// where the tile takes the tower over. (CityRefSpots.RunUptown4: never twice, never not at all.)</summary>
        public static IEnumerable<(int tower, float metres, bool inside, bool near, bool far)> Census(Camera cam)
        {
            if (now == null) yield break;
            float fadeEnd = cam.farClipPlane * 0.997f, line = Mathf.Min(Shader.GetGlobalFloat(FogNearId), fadeEnd - 30f); if (line < 50f) line = Mathf.Min(50f, fadeEnd * 0.5f);
            var eye = new Vector2(cam.transform.position.x, cam.transform.position.z);
            for (int e = 0; e < now.hidden.Length; e++)
            {
                float d = (eye - now.centre[e]).magnitude; if (now.mid[e] && d > CitySkyline.MidDrawM + now.reach[e]) continue;
                var t = now.city.transform.Find($"Tile_{Mathf.FloorToInt(now.centre[e].x / CityMeshes.TileSize)}_{Mathf.FloorToInt(now.centre[e].y / CityMeshes.TileSize)}/{UptownProfiles.ChildName}");
                yield return (now.sky.Elements[now.element[e]], d, d < line - now.reach[e], t != null && t.TryGetComponent<MeshRenderer>(out var r) && r.enabled, now.rs[0].enabled && !now.hidden[e]);
            }
        }
#endif

        void OnDestroy() { if (mesh != null) UptownProfiles.Kill(mesh); foreach (var m in own) if (m != null) UptownProfiles.Kill(m); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { of = null; now = null; tallFor = null; tall.Clear(); }
    }
}

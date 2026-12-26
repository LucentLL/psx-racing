using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    // The shade of the cars parked at the strip. The city draws its parked cars with no object of their own, so neither the sun's map nor the shade
    // under a car knows them, and they hang in the air. Here: one soft dark sheet under each, laid on the paving (the material every car's own has),
    // and for the sun a plain body of a dozen faces inside each car, which is never drawn, only casts. Both a mesh for every sixty meters of the pits, the sheets only
    // as far as the city draws the cars.
    public sealed partial class DragStrip
    {
        static Material shadeMat;
        static readonly List<(MeshRenderer r, Vector3 mid)> sheets = new List<(MeshRenderer, Vector3)>();
        const float SheetFarM = 295f;   // (CityPropKit: a parked car is drawn to 320 m)
        static void Sheets(Vector3 eye) { foreach (var (r, mid) in sheets) { if (r == null) continue; bool on = (mid - eye).sqrMagnitude < SheetFarM * SheetFarM; if (r.enabled != on) r.enabled = on; } }

        static void StandShade()
        {
            sheets.Clear(); var cars = DragCut.AllParked(site); if (cars.Count == 0) return;
            Material like = null; foreach (var b in Object.FindObjectsByType<CarBody>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var r = b.blobShadow != null ? b.blobShadow.GetComponent<MeshRenderer>() : null; if (r != null && r.sharedMaterial != null) { like = r.sharedMaterial; break; } }
            if (shadeMat == null && like != null) { shadeMat = new Material(like) { name = "DragStrip shade", hideFlags = HideFlags.DontSave }; shadeMat.SetFloat("_Ground", 1f); }
            var groups = new SortedDictionary<int, List<int>>(); var keys = CityPropKit.ParkedNow;
            for (int i = 0; i < cars.Count; i++) { var q = site.Strip(cars[i].at.x, cars[i].at.z); int k = Mathf.FloorToInt((q.x + 100f) / 60f) * 4 + (q.y > -147f ? 1 : 0); if (!groups.TryGetValue(k, out var l)) groups[k] = l = new List<int>(); l.Add(i); }
            foreach (var g in groups.Values)
            {
                var at = cars[g[0]].at; var v = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color32>(); var idx = new List<int>(); var bv = new List<Vector3>(); var bi = new List<int>();
                foreach (int i in g)
                {
                    var p = cars[i]; string key = keys[p.car]; var def = CarModelLibrary.Load(key) ?? CarModelLibrary.Load(CarModelLibrary.Default); if (def == null) continue;
                    var turn = Quaternion.Euler(0f, p.yaw, 0f); Vector3 r = turn * Vector3.right, f = turn * Vector3.forward; float hw = def.blobSize.x * 0.5f * 1.15f, hl = def.blobSize.y * 0.5f * 1.15f; int n = v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        float x = k == 0 || k == 3 ? -1f : 1f, z = k < 2 ? -1f : 1f; var w = p.at + r * (x * hw) + f * (z * hl); var q = site.Strip(w.x, w.z); w.y = DragTree.Foot(site, q.x, q.y) + 0.012f;
                        v.Add(w - at); uv.Add(new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f)); c.Add(new Color32(255, 255, 255, 255));
                    }
                    idx.Add(n); idx.Add(n + 2); idx.Add(n + 1); idx.Add(n); idx.Add(n + 3); idx.Add(n + 2);
                    Body(def, key, p.at - at, r, f, bv, bi);
                }
                if (v.Count == 0) continue;
                if (shadeMat != null) { var m = new Mesh { name = "Drag shade", hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(idx, 0); Put("Drag shade", at, m, shadeMat, false); }
                var bm = new Mesh { name = "Drag parked casters", hideFlags = HideFlags.DontSave }; bm.SetVertices(bv); bm.SetTriangles(bi, 0); bm.RecalculateNormals(); Put("Drag parked casters", at, bm, mats[(int)DragSite.Mat.Black], true);
            }
        }

        static void Put(string name, Vector3 at, Mesh m, Material mat, bool cast)
        {
            m.RecalculateBounds(); var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.position = at; go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (cast) { r.enabled = false; SunShadows.ShadowStandIns.Add(r); } else { SunShadows.Exclude(go); sheets.Add((r, at + m.bounds.center)); }
            go.AddComponent<DragShade>().mesh = m;
            int n = stood.Length; System.Array.Resize(ref stood, n + 1); System.Array.Resize(ref under, n + 1); stood[n] = go; under[n] = TilesUnder(at, m.bounds);
        }

        /// <summary>A car as a shadow sees it: hood, cabin and tail cut out of one side view and drawn across its width, a hand inside the real one.</summary>
        static void Body(CarModelDef def, string key, Vector3 at, Vector3 r, Vector3 f, List<Vector3> v, List<int> idx)
        {
            bool box = key.Contains("van"), estate = box || key.Contains("estate") || key.Contains("rover"), truck = key.Contains("pickup");
            float l = def.colliderSize.z * 0.5f - 0.08f, w = def.colliderSize.x * 0.5f - 0.07f, top = box ? 1.85f : key.Contains("rover") ? 1.75f : truck ? 1.55f : 1.33f, waist = box ? 1.0f : truck || estate ? 0.92f : 0.80f;
            float back = truck ? -0.10f : estate ? -0.96f : -0.62f, roofB = truck ? -0.02f : estate ? -0.86f : -0.36f, roofF = box ? 0.62f : 0.14f, front = box ? 0.86f : 0.42f;
            var side = new[] { new Vector2(-l, 0.24f), new Vector2(-l, waist), new Vector2(back * l, waist), new Vector2(roofB * l, top), new Vector2(roofF * l, top), new Vector2(front * l, waist), new Vector2(l, waist - 0.12f), new Vector2(l, 0.24f) };
            int n = v.Count, m = side.Length;
            for (int s = -1; s <= 1; s += 2) foreach (var p in side) v.Add(at + f * p.x + Vector3.up * p.y + r * (s * (p.y > waist + 0.01f ? w * 0.82f : w)));
            for (int i = 0; i < m; i++) { int j = (i + 1) % m; idx.Add(n + i); idx.Add(n + j); idx.Add(n + m + j); idx.Add(n + i); idx.Add(n + m + j); idx.Add(n + m + i); }
            for (int s = 0; s < 2; s++) { int o = n + s * m; foreach (var t in new[] { (0, 1, 6), (0, 6, 7), (1, 2, 5), (1, 5, 6), (2, 3, 4), (2, 4, 5) }) { idx.Add(o + t.Item1); idx.Add(o + (s == 0 ? t.Item2 : t.Item3)); idx.Add(o + (s == 0 ? t.Item3 : t.Item2)); } }
        }
    }

    /// <summary>Gone with the city: the mesh, and the renderer's place among the casters.</summary>
    sealed class DragShade : MonoBehaviour
    {
        public Mesh mesh;
        void OnDestroy() { var r = GetComponent<Renderer>(); if (r != null) SunShadows.ShadowStandIns.Remove(r); if (mesh != null) Destroy(mesh); }
    }
}

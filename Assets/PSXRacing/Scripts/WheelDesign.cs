using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A WHEEL MADE FOR THE SHOP, one model for all its sizes (Resources/Wheels/ID.prefab, written by Editor/WheelImport from a WHL_ folder). The rim comes in a
    /// front and a wide one with the same points in the same order: only lip and barrel move along the axle. So every width is a mix of the two with the face
    /// untouched; the diameter scales the two other axes; the offset is the car's business (WheelFit.Sized). The tire is ours, made for the size and for the
    /// car's own tire height, on the same sheet: one mesh, one material, one draw.
    /// Frame: meters, axle along X, +X outboard, the origin halfway between the flanges, as every wheel of the game.
    /// </summary>
    public sealed class WheelDesign : MonoBehaviour
    {
        public string id;
        public Mesh front, wide, frontLow, wideLow;
        public Material hd, low;
        /// <summary>Where the color goes (1) and where it stays metal or rubber (0).</summary>
        public Texture2D maskHd, maskLow;
        /// <summary>What the two rims measure: over the flanges, and across.</summary>
        public float frontMm, wideMm, acrossMm;
        /// <summary>The strip of the sheet with the tire on it (V, from and to).</summary>
        public Vector2 rubber;

        static readonly Dictionary<string, WheelDesign> read = new Dictionary<string, WheelDesign>();
        public static WheelDesign Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null; if (read.TryGetValue(id, out var d) && d != null) return d;
            var go = PSXTexDecode.LoadPrefab("Wheels/" + id); d = go != null ? go.GetComponent<WheelDesign>() : null; if (d != null) { PSXTexDecode.Stamp(d.hd); PSXTexDecode.Stamp(d.low); } read[id] = d; return d;   // (its sheets hang on no renderer: stamped by name)
        }

        static readonly Dictionary<string, Mesh> built = new Dictionary<string, Mesh>();
        /// <summary>The rim in this size with its tire, ready to hang on a hub at scale one. Kept; the caller does not destroy it.</summary>
        public Mesh Build(WheelSize.Axle a, int tireMm, float tallMm, bool light)
        {
            string key = id + "|" + a.dia + "|" + a.half + "|" + tireMm + "|" + Mathf.RoundToInt(tallMm) + (light ? "|low" : ""); if (built.TryGetValue(key, out var have) && have != null) return have;
            Mesh f = light ? frontLow : front, w = light ? wideLow : wide; var p0 = f.vertices; var p1 = w.vertices; var n0 = f.normals; var n1 = w.normals; var t0 = f.uv; var i0 = f.triangles; int n = p0.Length;
            // wider than the front rim: more lip and more barrel. Narrower: the whole rim is pressed together, or the lip would end up behind the face
            float mm = a.Inches * 25.4f, k = Mathf.Max(0f, (mm - frontMm) / (wideMm - frontMm)), sx = Mathf.Min(1f, mm / frontMm), r = a.dia * 25.4f / acrossMm;
            var v = new List<Vector3>(n + 900); var nn = new List<Vector3>(n + 900); var uv = new List<Vector2>(n + 900); var tri = new List<int>(i0.Length + 4500);
            for (int i = 0; i < n; i++)
            {
                var p = Vector3.LerpUnclamped(p0[i], p1[i], k); v.Add(new Vector3(p.x * sx, p.y * r, p.z * r)); var m = Vector3.Lerp(n0[i], n1[i], k); nn.Add(new Vector3(m.x / sx, m.y / r, m.z / r).normalized); uv.Add(t0[i]);
            }
            tri.AddRange(i0); Tire(a, tireMm, tallMm, light, v, nn, uv, tri);
            var o = new Mesh { name = "Wheel " + key, hideFlags = HideFlags.HideAndDontSave }; o.SetVertices(v); o.SetNormals(nn); o.SetUVs(0, uv); o.SetTriangles(tri, 0); o.RecalculateBounds(); o.RecalculateTangents(); built[key] = o; return o;
        }

        /// <summary>The tire: a ring of strips from the outer bead over the tread to the inner one. Light: 32 steps of 3 strips, 192 triangles.</summary>
        void Tire(WheelSize.Axle a, int tireMm, float tallMm, bool light, List<Vector3> v, List<Vector3> nn, List<Vector2> uv, List<int> tri)
        {
            float R = tallMm * 0.0005f, bead = a.dia * 0.0127f - 0.004f, wall = R - a.dia * 0.0127f, half = tireMm * 0.0005f, rim = a.Inches * 0.0127f - 0.006f;
            // (x from the middle outward, radius, where on the strip), the outer half; the inner one mirrors it
            var side = light
                ? new[] { new Vector3(rim, bead, 0.02f), new Vector3(half - 0.004f, R - Mathf.Min(0.010f, wall * 0.12f), 0.24f), new Vector3(half - 0.020f, R, 0.30f) }
                : new[] { new Vector3(rim, bead, 0.02f), new Vector3(rim + 0.005f, bead + 0.012f, 0.06f), new Vector3(half, bead + 0.004f + wall * 0.50f, 0.13f), new Vector3(half - 0.003f, R - wall * 0.24f, 0.19f), new Vector3(half - 0.011f, R - 0.007f, 0.25f), new Vector3(half - 0.024f, R - 0.001f, 0.30f), new Vector3(half * 0.45f, R, 0.40f) };
            int s = side.Length; var prof = new Vector3[s * 2]; for (int i = 0; i < s; i++) { prof[i] = side[i]; prof[s * 2 - 1 - i] = new Vector3(-side[i].x, side[i].y, 1f - side[i].z); }
            if (light) { var q = new List<Vector3>(prof); q.RemoveAt(3); q.RemoveAt(2); q[1] = new Vector3(half - 0.006f, R, 0.28f); q[2] = new Vector3(-half + 0.006f, R, 0.72f); prof = q.ToArray(); }
            int rows = prof.Length, steps = light ? 32 : 72;
            for (int j = 0; j < rows - 1; j++)
            {
                // every strip has its own points, its light turns smoothly into the next one's where the two are nearly one surface
                Vector2 A = new Vector2(prof[j].x, prof[j].y), B = new Vector2(prof[j + 1].x, prof[j + 1].y), flat = N(A, B), na = flat, nb = flat;
                if (j > 0) { var m = N(new Vector2(prof[j - 1].x, prof[j - 1].y), A); if (Vector2.Dot(m, flat) > (light ? 0.2f : 0.6f)) na = (light ? flat * 2f + m : flat + m).normalized; }
                if (j < rows - 2) { var m = N(B, new Vector2(prof[j + 2].x, prof[j + 2].y)); if (Vector2.Dot(m, flat) > (light ? 0.2f : 0.6f)) nb = (light ? flat * 2f + m : flat + m).normalized; }
                int at = v.Count; for (int c = 0; c <= steps; c++)
                {
                    float w = c * 2f * Mathf.PI / steps, cy = Mathf.Cos(w), cz = Mathf.Sin(w), t = (c & 1) == 0 ? rubber.x : rubber.y;
                    v.Add(new Vector3(A.x, A.y * cy, A.y * cz)); nn.Add(new Vector3(na.x, na.y * cy, na.y * cz)); uv.Add(new Vector2(prof[j].z, t)); v.Add(new Vector3(B.x, B.y * cy, B.y * cz)); nn.Add(new Vector3(nb.x, nb.y * cy, nb.y * cz)); uv.Add(new Vector2(prof[j + 1].z, t));
                    if (c == steps) break; int o = at + c * 2; Face(v, nn, tri, o, o + 1, o + 2); Face(v, nn, tri, o + 1, o + 3, o + 2);
                }
            }
        }
        /// <summary>Out of the rubber: the profile runs from the outer bead over the top to the inner one.</summary>
        static Vector2 N(Vector2 a, Vector2 b) { var d = b - a; return new Vector2(d.y, -d.x).normalized; }
        static void Face(List<Vector3> v, List<Vector3> n, List<int> tri, int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n[a] + n[b] + n[c]) < 0f) (b, c) = (c, b); tri.Add(a); tri.Add(b); tri.Add(c);
        }

        /// <summary>He has left the shop: sizes he only looked at go, those on a car or in <paramref name="used"/> stay.</summary>
        public static void Forget(HashSet<Mesh> used)
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<MeshFilter>()) if (m.sharedMesh != null) used.Add(m.sharedMesh);
            foreach (var k in new List<string>(built.Keys)) { var m = built[k]; if (m != null && used.Contains(m)) continue; built.Remove(k); if (m == null) continue; if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
        }
    }

    /// <summary>The one answer to "what hangs on this hub" for the three places that draw a car (CarBody, CarViewer, CarShell).</summary>
    public static class WheelDraw
    {
        /// <summary>The fit with the size of the set that is on the car; a set without a size leaves it as it is.</summary>
        public static CarModelLibrary.ShellFit Size(CarModelLibrary.ShellFit f, CarModelLibrary.SpecGeometry g, string wheelKey) => WheelSize.Read(wheelKey, out var z) ? WheelFit.Sized(f, g, z) : f;

        /// <summary>A wheel of the shop's own for wheel <paramref name="i"/>, at scale one. False: this set is another shell's wheels, drawn as ever.</summary>
        public static bool Own(string wheelKey, CarModelLibrary.ShellFit f, CarModelLibrary.SpecGeometry g, int i, bool light, out Mesh mesh, out Material mat)
        {
            mesh = null; mat = null; var d = WheelKinds.DesignOf(wheelKey); if (d == null) return false; int axle = i < 2 ? 0 : 1, own = axle == 0 || g.tyreRWidthMm <= 0 ? g.tyreFWidthMm : g.tyreRWidthMm; if (own <= 0) own = 205; float tall = f.Radius(i) * 2000f;
            var a = WheelSize.Read(wheelKey, out var z) ? z.Of(axle) : new WheelSize.Axle(Mathf.Clamp(Mathf.RoundToInt(tall * 0.68f / 25.4f), WheelSize.MinDia, WheelSize.MaxDia), WheelSize.HalfFor(own), 0);
            mesh = d.Build(a, WheelSize.TireOn(own, a), tall, light); mat = WheelKinds.Sheet(wheelKey, light); return mesh != null && mat != null;
        }
    }
}

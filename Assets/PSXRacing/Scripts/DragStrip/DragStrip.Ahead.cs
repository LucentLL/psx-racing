using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    // ======================================================================
    //  TURN AHEAD (strip148, 2026-12-28). At 45 mph the tall sign and the low one at the drive are read too late, and from the east the pole line
    //  crosses them. So the road says it first, as roads do: a green panel on two posts 600 ft before the drive, on the driver's own side, one for
    //  each way (tools/dragstrip/ahead.py draws both faces). One mesh and one material each; its face sends the headlights back like the city's
    //  guide signs; a car knocks it down like them (KnockWorld). No collider.
    // ======================================================================
    public sealed partial class DragStrip
    {
        static readonly List<(GameObject go, Vector2 on)> ahead = new List<(GameObject, Vector2)>(); static Material aheadFace;
        public const float AheadM = 189f;
        const float AheadWide = 5.02f, AheadHigh = 2.20f, AheadClear = 2.13f, AheadOff = 1.9f;   // (16 inch letters: read from 330 ft on his screen)

        static void StandAhead()
        {
            ahead.Clear(); var tex = Resources.Load<Texture2D>("DragStrip/drag_ahead"); var map = CityMap.Loaded; if (tex == null || map == null) { Debug.LogWarning("[DragStrip] no picture for the signs ahead of the turn"); return; }
            if (aheadFace == null) aheadFace = new Material(mats[(int)DragSite.Mat.Fascia]) { name = "DragStrip ahead", hideFlags = HideFlags.DontSave, mainTexture = tex, mainTextureScale = Vector2.one };
            aheadFace.SetColor("_Color", Color.white); aheadFace.SetFloat("_NightVtx", 1f);   // (sheeting above the picture's lowest eighth)
            float gate = DriveMid(-582f); StandOne(map, gate + AheadM, -1); StandOne(map, gate - AheadM, 1);
        }

        /// <summary>The boulevard abreast of t, out of the map: the road, its middle, the direction of who drives the way asked for.</summary>
        /// <param name="way">1: for who drives toward +t (the strip on his left), -1: for who comes the other way (on his right).</param>
        public static bool Boulevard(CityMap map, float t, int way, out CityMap.Edge edge, out Vector2 mid, out Vector2 dir)
        {
            var p = DragVisit.Plan(-591.5f, t); mid = p; dir = Vector2.right; edge = default; if (!map.NearestRoadPoint(p, 40f, true, out int e, out _, out _)) return false; edge = map.edges[e];
            var go2 = site.Right * way; var to = new Vector2(go2.x, go2.z); Nearest(edge, p, out mid, out dir); if (Vector2.Dot(dir, to) >= 0f) return true; if (!edge.oneway) { dir = -dir; return true; }
            // (where the boulevard runs in two halves with grass between them, the nearest may be the half that comes toward him: his own is the one that runs his way)
            float best = 90f * 90f; string name = edge.name; bool found = false;
            foreach (var o in map.edges) { if (!o.oneway || o.link || o.name != name) continue; float far = Nearest(o, p, out var q, out var d); if (far < best && Vector2.Dot(d, to) > 0.5f) { best = far; mid = q; dir = d; edge = o; found = true; } }
            return found;
        }
        /// <summary>The point of the edge nearest to p, the way its points run there; the square of the distance.</summary>
        static float Nearest(CityMap.Edge edge, Vector2 p, out Vector2 mid, out Vector2 dir)
        {
            float best = float.MaxValue; mid = p; dir = Vector2.right;
            for (int i = 1; i < edge.pts.Length; i++)
            {
                Vector2 a = edge.pts[i - 1], d = edge.pts[i] - a; float len = d.magnitude; if (len < 0.01f) continue; d /= len; var q = a + d * Mathf.Clamp(Vector2.Dot(p - a, d), 0f, len); float far = (p - q).sqrMagnitude;
                if (far < best) { best = far; mid = q; dir = d; }
            }
            return best;
        }

        static void StandOne(CityMap map, float t, int way)
        {
            if (!Boulevard(map, t, way, out var edge, out var mid, out var dir)) return; var right = new Vector2(dir.y, -dir.x); var at2 = mid + right * (0.5f * edge.width + AheadOff + 0.5f * AheadWide);
            var at = new Vector3(at2.x, CityElevation.GroundY(map, at2.x, at2.y), at2.y); Vector3 f = -new Vector3(dir.x, 0f, dir.y), r = new Vector3(right.x, 0f, right.y), up = Vector3.up; float y0 = AheadClear, y1 = AheadClear + AheadHigh;
            var form = new Form(); for (int i = -1; i <= 1; i += 2) form.Pole(r * (1.5f * i) - up * 0.8f - f * 0.07f, r * (1.5f * i) + up * (y1 - 0.05f) - f * 0.07f, 0.052f);
            form.Block(up * (0.5f * (y0 + y1)) - f * 0.008f, r * (0.5f * AheadWide), up * (0.5f * AheadHigh), f * 0.006f); for (int i = 0; i < form.uv.Count; i++) form.uv[i] = new Vector2(0.5f, 0.05f);   // (bare metal)
            int k = form.v.Count; float v0 = way < 0 ? 0.5625f : 0.125f, v1 = v0 + 0.4375f; var x = r * (0.5f * AheadWide);
            form.v.Add(up * y0 - x); form.v.Add(up * y1 - x); form.v.Add(up * y1 + x); form.v.Add(up * y0 + x); form.uv.Add(new Vector2(0f, v0)); form.uv.Add(new Vector2(0f, v1)); form.uv.Add(new Vector2(1f, v1)); form.uv.Add(new Vector2(1f, v0));
            for (int q = 0; q < 4; q++) form.n.Add(f); form.t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            var m = new Mesh { name = "Drag ahead sign", hideFlags = HideFlags.DontSave }; m.SetVertices(form.v); m.SetNormals(form.n); m.SetUVs(0, form.uv); m.SetTriangles(form.t, 0); m.RecalculateBounds();   // (readable: it may be knocked down)
            var go = new GameObject("Drag ahead sign"); go.transform.SetParent(root.transform, false); go.transform.position = at; go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = aheadFace;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off; go.SetActive(false); ahead.Add((go, at2)); KnockWorld.StandOwn(mr, at - r * 1.5f, at + r * 1.5f, y1);
            var st = site.Strip(at.x, at.z); Debug.Log($"[DragStrip] sign ahead of the turn at s {st.x:0.0} t {st.y:0.0} on {edge.name} ({edge.width:0.0} m wide, its middle at s {site.Strip(mid.x, mid.y).x:0.0}), ground {at.y:0.00} (the site's file {site.CityGround(st.x, st.y):0.00})");
        }
    }
}

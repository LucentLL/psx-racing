using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ------------------------------------------------------------------
        //  THE FAR SKYLINE'S MESH (Uptown B4, 2026-10-04). The buildings the
        //  skyline shows are emitted by the tile builder's own EmitFootprint -
        //  parts, roof shapes, crowns, the B3 massing, the facade look and
        //  tint - with skylineBuild on: one panel a wall (the tile splits a
        //  wall into panels no wider than 9 m; far off that is triangles for
        //  nothing), no cut off the pavement and no shopfront. So the copy on
        //  the horizon is the building the tile stands up, in the same atlas
        //  column and tint, and swapping one for the other changes nothing
        //  but the triangle count.
        // ------------------------------------------------------------------
        /// <summary>True while the skyline is being emitted.</summary>
        static bool skylineBuild;
        /// <summary>A skyline building's outline keeps no corner that moves
        /// it less than this (metres): a round tower's forty points are a
        /// dozen at 400 m and more, where a metre is half a pixel.</summary>
        const float SkylineSimplifyM = 1.5f;
        /// <summary>How far a skyline building's walls run on below its
        /// ground (owner, 2026-10-04: "I see buildings floating in the sky"
        /// - from I-77 the land under uptown is past the drawn world, so a
        /// base above the visible horizon hung in the sky). 300 m is the
        /// horizon's drop at 5 km past three degrees.</summary>
        const float SkylineSkirtM = 300f;

        /// <summary>Drop, one at a time, the corner nearest the line between
        /// its neighbours while that is under <paramref name="tol"/> metres,
        /// keeping at least four.</summary>
        static void SimplifyPoly(List<Vector2> poly, float tol)
        {
            float tol2 = tol * tol;
            while (poly.Count > 4)
            {
                int n = poly.Count, best = -1;
                float bestD = tol2;
                for (int i = 0; i < n; i++)
                {
                    float d = PtSegDist2(poly[i], poly[(i + n - 1) % n], poly[(i + 1) % n]);
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (best < 0) break;
                poly.RemoveAt(best);
            }
        }

        /// <summary>The merged skyline: one mesh, a submesh per material
        /// (the facade atlas, the flat roofs, the landmark crowns when there
        /// are any), and where each building's
        /// triangles sit in each submesh's index list, so the skyline can
        /// leave out the buildings the live tiles are drawing.</summary>
        public sealed class SkylineMesh
        {
            public Mesh mesh;
            public Slot[] slots;
            /// <summary>Per submesh: every index, in element order.</summary>
            public int[][] indices;
            /// <summary>Per submesh: element e's indices are
            /// [start[2e], start[2e] + start[2e+1]).</summary>
            public int[][] ranges;
            /// <summary>Per element: its bounds (world space).</summary>
            public Bounds[] bounds;
            public int triangles;
        }

        /// <summary>
        /// Emit the footprints <paramref name="elems"/> (each an outline or a
        /// part, as the tiles draw them) into one mesh in world coordinates.
        /// Finishes any tile job still running first: the builder's scratch
        /// is one build's. Null when nothing was emitted.
        /// </summary>
        public static SkylineMesh BuildSkyline(CityMap map, Trims trims, List<int> elems)
        {
            var sm = new SkylineMesh[1];
            var parts = BuildSkylineSteps(map, trims, elems, sm);
            while (parts.MoveNext()) { }
            return sm[0];
        }

        /// <summary>(skyline 12-24) <see cref="BuildSkyline"/> in parts, for a loading screen: the same work in the same order.
        /// The builder's scratch is one build's: if another build ran in between two parts, <paramref name="result"/> stays
        /// null, and whoever wants the mesh builds it in one go.</summary>
        public static System.Collections.IEnumerator BuildSkylineSteps(CityMap map, Trims trims, List<int> elems, SkylineMesh[] result)
        {
            result[0] = null;
            if (activeJob != null) activeJob.Finish();
            foreach (var b in buckets) b.Clear();
            var tm = new TileMeshes { origin = Vector3.zero };
            var fac = buckets[(int)Slot.FacadeGlass];
            var roof = buckets[(int)Slot.RoofFlat];
            // the landmark crowns (2026-11-01): the owner's crown models, a third submesh
            var crown = buckets[(int)Slot.Crown];
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            // Append the coarse profiles before recording each element's ranges.
            // They inherit the same depth passes, bounds, tile key and hand-off.
            TowerRelief profiles = TextureHD.Want && UptownFacades.Baked
                ? new TowerRelief(true,fac.v,fac.uv,fac.fac,fac.col,fac.t) : null;
#endif
            int n = elems.Count;
            var rf = new int[n * 2];
            var rr = new int[n * 2];
            var rc = new int[n * 2];
            var vf = new int[n * 2];
            var vr = new int[n * 2];
            var vc = new int[n * 2];
            skylineBuild = true;
            var elemSet = skylineElemSet = new HashSet<int>(elems);
            var slice = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                for (int e = 0; e < n; e++)
                {
                    if (slice.ElapsedMilliseconds > SkylineSliceMs)
                    {
                        int nf = fac.Count, nr = roof.Count, nc = crown.Count;
                        skylineBuild = false; skylineElemSet = null;
                        CityHeights.Say(0.86f + 0.04f * e / n, CityHeights.Doing);
                        yield return null;
                        if (activeJob != null || fac.Count != nf || roof.Count != nr || crown.Count != nc) yield break;   // (another build took the scratch)
                        skylineBuild = true; skylineElemSet = elemSet;
                        slice.Restart();
                    }
                    int t0 = fac.t.Count, t1 = roof.t.Count, v0 = fac.Count, v1 = roof.Count;
                    int t2 = crown.t.Count, v2 = crown.Count;
                    EmitFootprint(map, trims, tm, elems[e]);
                    EndFacade();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                    if (profiles != null && fac.Count > v0)
                        profiles.Collect(fac.v,fac.uv,fac.fac,fac.col,fac.t,t0);
#endif
                    rf[e * 2] = t0; rf[e * 2 + 1] = fac.t.Count - t0;
                    rr[e * 2] = t1; rr[e * 2 + 1] = roof.t.Count - t1;
                    vf[e * 2] = v0; vf[e * 2 + 1] = fac.Count - v0;
                    vr[e * 2] = v1; vr[e * 2 + 1] = roof.Count - v1;
                    rc[e * 2] = t2; rc[e * 2 + 1] = crown.t.Count - t2;
                    vc[e * 2] = v2; vc[e * 2 + 1] = crown.Count - v2;
                }
            }
            finally { skylineBuild = false; skylineElemSet = null; EndFacade(); }

            SkylineMesh sm = null;
            int total = fac.Count + roof.Count + crown.Count;
            if (total > 0)
            {
                var mesh = new Mesh { name = "CitySkyline" };
                if (total > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                var verts = new List<Vector3>(total);
                verts.AddRange(fac.v); verts.AddRange(roof.v); verts.AddRange(crown.v);
                var uvs = new List<Vector2>(total);
                uvs.AddRange(fac.uv); uvs.AddRange(roof.uv); uvs.AddRange(crown.uv);
                var cols = new List<Color32>(total);
                if (fac.col != null && fac.col.Count == fac.Count) cols.AddRange(fac.col);
                else for (int k = 0; k < fac.Count; k++) cols.Add(new Color32(128, 128, 128, 0));
                for (int k = 0; k < roof.Count + crown.Count; k++) cols.Add(new Color32(128, 128, 128, 0));
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(cols);
                // the walls (facade structure, UV1): the far skyline wears its bands too
                var facs = new List<Vector4>(total);
                if (fac.fac != null && fac.fac.Count == fac.Count) facs.AddRange(fac.fac);
                else for (int k = 0; k < fac.Count; k++) facs.Add(Vector4.zero);
                for (int k = 0; k < roof.Count + crown.Count; k++) facs.Add(Vector4.zero);
                mesh.SetUVs(1, facs);
                // city-popin: each building's tile (UV2), for PSX/Lit's tile
                // fade - a live tile's copy and this one hand its pixels over
                var tiles = new List<Vector2>(total);
                for (int k = 0; k < total; k++) tiles.Add(Vector2.zero);
                for (int e = 0; e < n; e++)
                {
                    var fc = map.footprints[elems[e]].centre;
                    var tl = new Vector2(Mathf.Floor(fc.x / TileSize), Mathf.Floor(fc.y / TileSize));
                    for (int k = vf[e * 2]; k < vf[e * 2] + vf[e * 2 + 1]; k++) tiles[k] = tl;
                    for (int k = vr[e * 2]; k < vr[e * 2] + vr[e * 2 + 1]; k++) tiles[fac.Count + k] = tl;
                    for (int k = vc[e * 2]; k < vc[e * 2] + vc[e * 2 + 1]; k++) tiles[fac.Count + roof.Count + k] = tl;
                }
                mesh.SetUVs(2, tiles);
                var idxF = fac.t.ToArray();
                var idxR = new int[roof.t.Count];
                for (int k = 0; k < idxR.Length; k++) idxR[k] = roof.t[k] + fac.Count;
                var idxC = new int[crown.t.Count];
                for (int k = 0; k < idxC.Length; k++) idxC[k] = crown.t[k] + fac.Count + roof.Count;
                bool crowns = idxC.Length > 0;
                mesh.subMeshCount = crowns ? 3 : 2;
                mesh.SetTriangles(idxF, 0, false);
                mesh.SetTriangles(idxR, 1, false);
                if (crowns) mesh.SetTriangles(idxC, 2, false);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh.MarkDynamic();
                var bounds = new Bounds[n];
                for (int e = 0; e < n; e++)
                {
                    bool any = false; var b = new Bounds();
                    for (int k = vf[e * 2]; k < vf[e * 2] + vf[e * 2 + 1]; k++) { if (!any) { b = new Bounds(fac.v[k], Vector3.zero); any = true; } else b.Encapsulate(fac.v[k]); }
                    for (int k = vr[e * 2]; k < vr[e * 2] + vr[e * 2 + 1]; k++) { if (!any) { b = new Bounds(roof.v[k], Vector3.zero); any = true; } else b.Encapsulate(roof.v[k]); }
                    for (int k = vc[e * 2]; k < vc[e * 2] + vc[e * 2 + 1]; k++) { if (!any) { b = new Bounds(crown.v[k], Vector3.zero); any = true; } else b.Encapsulate(crown.v[k]); }
                    bounds[e] = b;
                }
                sm = new SkylineMesh
                {
                    mesh = mesh,
                    slots = crowns ? new[] { Slot.FacadeGlass, Slot.RoofFlat, Slot.Crown } : new[] { Slot.FacadeGlass, Slot.RoofFlat },
                    indices = crowns ? new[] { idxF, idxR, idxC } : new[] { idxF, idxR },
                    ranges = crowns ? new[] { rf, rr, rc } : new[] { rf, rr },
                    bounds = bounds,
                    triangles = (idxF.Length + idxR.Length + idxC.Length) / 3,
                };
            }
            int stray = 0;
            for (int s = 0; s < buckets.Length; s++)
                if (s != (int)Slot.FacadeGlass && s != (int)Slot.RoofFlat && s != (int)Slot.Crown) stray += buckets[s].Count;
            if (sm != null)
            {
                // the heaviest buildings, for the triangle budget
                var order = new List<int>(n);
                for (int e = 0; e < n; e++) order.Add(e);
                order.Sort((a, b) => (rf[b * 2 + 1] + rr[b * 2 + 1]).CompareTo(rf[a * 2 + 1] + rr[a * 2 + 1]));
                var sb = new System.Text.StringBuilder("[CitySkyline] heaviest:");
                for (int k = 0; k < Mathf.Min(8, n); k++)
                {
                    int e = order[k]; var f = map.footprints[elems[e]];
                    sb.Append($" #{elems[e]} {(rf[e * 2 + 1] + rr[e * 2 + 1] + rc[e * 2 + 1]) / 3} tris ({f.pts.Length} pts, {f.h:0} m, roof {f.roof}{(f.part ? ", part" : "")})");
                }
                Debug.Log(sb.ToString());
            }
            if (stray > 0) Debug.LogWarning($"[CitySkyline] {stray} vertices landed in other slots and are not drawn");
            foreach (var b in buckets) b.Clear();
            result[0] = sm;
        }
        /// <summary>The longest one part of <see cref="BuildSkylineSteps"/> runs before a frame may be drawn (one building more).</summary>
        const int SkylineSliceMs = 150;
    }
}

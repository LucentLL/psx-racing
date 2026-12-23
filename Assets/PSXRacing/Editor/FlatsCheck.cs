using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>SMALL BUILDINGS 11, letter a (CityMeshes.Flats.cs): do the missing blocks of flats stand clear of everything, what made room for
    /// them, and what do they cost? The map without them against the map with them, over every tile that gets one.
    /// Screenshots/bldg/flats_check.txt.</summary>
    public static class FlatsCheck
    {
        struct Box { public Vector2 c, u; public float hu, hv; public string what; }

        static float Clear(Box a, CityMap.Footprint f)
        {
            // the least way from the box's edge (a point each half metre) to the block's plan: 0 = they meet
            float best = float.MaxValue; var v = new Vector2(-a.u.y, a.u.x);
            int nu = Mathf.Max(2, Mathf.CeilToInt(a.hu * 4f)), nv = Mathf.Max(2, Mathf.CeilToInt(a.hv * 4f));
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    if (i > 0 && i < nu && j > 0 && j < nv) continue;
                    var p = a.c + a.u * (a.hu * (2f * i / nu - 1f)) + v * (a.hv * (2f * j / nv - 1f));
                    best = Mathf.Min(best, ToPoly(f.pts, p));
                }
            foreach (var p in f.pts) { var d = p - a.c; if (Mathf.Abs(Vector2.Dot(d, a.u)) < a.hu && Mathf.Abs(Vector2.Dot(d, v)) < a.hv) return 0f; }
            return best;
        }

        static float ToPoly(Vector2[] q, Vector2 p)
        {
            bool inside = false; float best = float.MaxValue;
            for (int a = q.Length - 1, b = 0; b < q.Length; a = b++)
            {
                var d = q[b] - q[a]; float t = d.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - q[a], d) / d.sqrMagnitude) : 0f;
                best = Mathf.Min(best, (q[a] + d * t - p).magnitude);
                if ((q[a].y > p.y) != (q[b].y > p.y) && p.x < (q[a].x - q[b].x) * (p.y - q[b].y) / (q[a].y - q[b].y) + q[b].x) inside = !inside;
            }
            return inside ? 0f : best;
        }

        static IEnumerable<Box> Made(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, HashSet<(int, int)> tiles)
        {
            foreach (var l in proc.Values)
                foreach (var b in l)
                {
                    if (!tiles.Contains((Mathf.FloorToInt(b.pos.x / 256f), Mathf.FloorToInt(b.pos.y / 256f)))) continue;
                    yield return new Box { c = b.pos, u = new Vector2(Mathf.Cos(b.yaw), -Mathf.Sin(b.yaw)), hu = b.w * 0.5f, hv = b.d * 0.5f, what = b.gable || CityProps.IsHome(b.kind) ? "house on the street" : b.kind == 0 ? "shop box" : "model of kind " + b.kind };
                }
            CityHouses.Bind(map, trims, proc);
            foreach (var (tx, tz) in tiles)
                foreach (var h in CityHouses.FillOf(map, tx, tz)) yield return new Box { c = h.c, u = h.u, hu = h.hu, hv = h.hv, what = "house of the fill" };
        }

        public static string Run(CityMap was, CityMap map)
        {
            var I = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            int first = CityMeshes.FlatsFirst; var fs = map.footprints;
            if (first < 0) return "FLATS CHECK: letter a added nothing";
            var tiles = new HashSet<(int, int)>(); var hit = new HashSet<(int, int)>();
            for (int i = first; i < fs.Length; i++)
            {
                int tx = Mathf.FloorToInt(fs[i].centre.x / 256f), tz = Mathf.FloorToInt(fs[i].centre.y / 256f); hit.Add((tx, tz));
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) tiles.Add((tx + dx, tz + dz));
            }
            // what stood there and does not any more; what stands too near now
            CityMeshes.SmallBldg3Flats = false;
            var t0 = CityMeshes.NodeTrims(was); var p0 = CityBuildings.Precompute(was); var old = Made(was, t0, p0, tiles).ToList();
            CityMeshes.SmallBldg3Flats = true;
            var t1 = CityMeshes.NodeTrims(map); var p1 = CityBuildings.Precompute(map); var now = Made(map, t1, p1, tiles).ToList();
            var still = new HashSet<(int, int)>(now.Select(b => (Mathf.RoundToInt(b.c.x * 10f), Mathf.RoundToInt(b.c.y * 10f))));
            int met = 0; var gone = new Dictionary<string, int>(); var rows = new StringBuilder();
            for (int i = first; i < fs.Length; i++)
            {
                var f = fs[i]; float reach = f.hu + f.hv + 45f; string at = string.Format(I, "{0:0.00000},{1:0.00000}", 35.18456015184093 + f.centre.y / 111132.0, -80.81770185962013 + f.centre.x / (111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0)));
                foreach (var b in now) if ((b.c - f.centre).sqrMagnitude < reach * reach) { float d = Clear(b, f); if (d < 1.0f) { met++; rows.AppendLine(string.Format(I, "  MEETS  block {0} at {1}: a {2}, {3:0.0} m", i, at, b.what, d)); } }
                foreach (var b in old) if ((b.c - f.centre).sqrMagnitude < reach * reach && !still.Contains((Mathf.RoundToInt(b.c.x * 10f), Mathf.RoundToInt(b.c.y * 10f))))
                    {
                        float d = Clear(b, f); if (d > 12f) continue;
                        rows.AppendLine(string.Format(I, "  made room  block {0} at {1}: a {2} that stood {3}", i, at, b.what, d <= 0f ? "in it" : d.ToString("0.0", I) + " m off"));
                        gone[b.what] = (gone.TryGetValue(b.what, out int g) ? g : 0) + 1;
                    }
            }
            // built: is anything of the block cut away by a road, is it drawn at its height; triangles and draws of its tile, without and with
            var meshes = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            (long tris, int draws, int cut, int left) One(CityMap m, CityMeshes.Trims tr, Dictionary<long, List<CityBuildings.B>> pr, int tx, int tz)
            {
                var tm = CityMeshes.Build(m, tr, pr, tx, tz); long n = 0; int d = 0;
                foreach (var fd in meshes) { var q = fd.GetValue(tm) as Mesh; if (q == null) continue; if (!fd.Name.ToLowerInvariant().Contains("collider")) for (int k = 0; k < q.subMeshCount; k++) if (q.GetIndexCount(k) > 0) { n += q.GetIndexCount(k) / 3; d++; } Object.DestroyImmediate(q); }
                return (n, d, tm.footprintsCut, tm.footprintsLeftOut);
            }
            var pick = hit.OrderByDescending(k => Enumerable.Range(first, fs.Length - first).Count(i => Mathf.FloorToInt(fs[i].centre.x / 256f) == k.Item1 && Mathf.FloorToInt(fs[i].centre.y / 256f) == k.Item2)).ThenBy(k => k.Item1).ThenBy(k => k.Item2).Take(24).ToList();
            CityMeshes.SmallBldg3Flats = false; var a0 = pick.Select(k => One(was, t0, p0, k.Item1, k.Item2)).ToList();
            CityMeshes.SmallBldg3Flats = true; var a1 = pick.Select(k => One(map, t1, p1, k.Item1, k.Item2)).ToList();
            sb.AppendLine($"FLATS CHECK: {fs.Length - first} blocks added in {hit.Count} tiles; {met} within 1 m of a generated building; made room: {(gone.Count == 0 ? "nothing" : string.Join(", ", gone.Select(g => g.Value + " x " + g.Key)))}");
            sb.AppendLine(CityMeshes.FlatsReportText);
            sb.AppendLine($"the {pick.Count} tiles with the most of them: triangles {a0.Average(q => (double)q.tris):N0} -> {a1.Average(q => (double)q.tris):N0} a tile (the most added {pick.Select((k, i) => a1[i].tris - a0[i].tris).Max():N0}; the densest {a0.Max(q => q.tris):N0} -> {a1.Max(q => q.tris):N0}), draws {a0.Average(q => q.draws):0.0} -> {a1.Average(q => q.draws):0.0} a tile; footprints cut back by a road {a0.Sum(q => q.cut)} -> {a1.Sum(q => q.cut)}, left out {a0.Sum(q => q.left)} -> {a1.Sum(q => q.left)}");
            for (int i = 0; i < pick.Count; i++) sb.AppendLine($"  tile {pick[i].Item1},{pick[i].Item2}: triangles {a0[i].tris:N0} -> {a1[i].tris:N0}, draws {a0[i].draws} -> {a1[i].draws}");
            sb.Append(rows);
            return sb.ToString();
        }
    }
}

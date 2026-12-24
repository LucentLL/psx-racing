using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>SMALL BUILDINGS 10, letter f: does everything that has the building's height follow it? Some of the footprints FeetApply changed
    /// are built and measured: the top of the drawn walls and roof, of the collision mesh and of the far copy over the ground at the
    /// building, and the storey its window rows are fitted to. Screenshots/bldg/feet_check.txt.</summary>
    public static class FeetCheck
    {
        static float Top(IEnumerable<Vector3> v, Vector2 o, Vector2 c, Vector2 u, float hu, float hv)
        {
            float top = float.NaN; var w = new Vector2(-u.y, u.x);
            foreach (var p in v)
            {
                var d = new Vector2(p.x + o.x, p.z + o.y) - c;
                if (Mathf.Abs(Vector2.Dot(d, u)) > hu + 0.4f || Mathf.Abs(Vector2.Dot(d, w)) > hv + 0.4f) continue;
                if (float.IsNaN(top) || p.y > top) top = p.y;
            }
            return top;
        }

        public static string Run(CityMap map, int most = 60)
        {
            var I = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(CityMeshes.FeetReportText + "\nfootprint  plan m2  style  height  drawn top  collision top  far copy top (all over the ground at its middle)  storeys x m\n");
            var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var pick = new List<int>(); var all = CityMeshes.FeetSet;
            for (int i = 0; i < most && all.Count > 0; i++) pick.Add(all[(int)((long)i * all.Count / most)]);
            int bad = 0, n = 0, none = 0;
            foreach (var g in pick.Distinct().GroupBy(fi => (Mathf.FloorToInt(map.footprints[fi].centre.x / CityMeshes.TileSize), Mathf.FloorToInt(map.footprints[fi].centre.y / CityMeshes.TileSize))))
            {
                var tm = CityMeshes.Build(map, trims, proc, g.Key.Item1, g.Key.Item2);
                var o = new Vector2(tm.origin.x, tm.origin.z);
                var draw = tm.buildings != null ? tm.buildings.vertices : new Vector3[0]; var hit = tm.buildingCollider != null ? tm.buildingCollider.vertices : new Vector3[0];
                foreach (int fi in g)
                {
                    var f = map.footprints[fi];
                    float y = CityMeshes.LatticeAt(map, f.centre.x, f.centre.y);
                    var px = new CityMeshes.ProxyOut(); CityMeshes.EmitProxy(map, trims, fi, px, Vector2.zero);
                    float a = Top(draw, o, f.centre, f.u, f.hu, f.hv) - y, b = Top(hit, o, f.centre, f.u, f.hu, f.hv) - y, c = Top(px.v.Select(v => v.pos), Vector2.zero, f.centre, f.u, f.hu, f.hv) - y;
                    float fl = Mathf.Max(1f, Mathf.Round(f.h / 3.1f));
                    // (a parapet, a roof unit, a chimney or 2 m of slope may stand over the height; four metres and more may not)
                    bool off = a > f.h + 4f || b > f.h + 4f || c > f.h + 4f;
                    if (float.IsNaN(a)) none++; else { n++; if (off) bad++; }
                    sb.AppendLine(string.Format(I, "{0}  {1:0}  {2}  {3:0.0}  {4:0.0}  {5:0.0}  {6:0.0}  {7:0} x {8:0.0}{9}  {10:0.00000},{11:0.00000}", fi, 4f * f.hu * f.hv, f.style, f.h, a, b, c, fl, f.h / fl, off ? "  <-- OFF" : "",
                        35.18456015184093 + f.centre.y / 111132.0, -80.81770185962013 + f.centre.x / (111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0))));
                }
                foreach (var fd in typeof(CityMeshes.TileMeshes).GetFields()) if (fd.FieldType == typeof(Mesh) && fd.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
            }
            sb.Insert(0, $"FEET CHECK: {n} measured, {bad} with a wall, a collision box or a far copy over their height, {none} with nothing drawn on them\n");
            return sb.ToString();
        }
    }
}

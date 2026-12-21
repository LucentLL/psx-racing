using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>SMALL BUILDINGS 2 (2026-12-21): PSX_HM_CHURCH = "id|lat|lon;..." - the church
        /// (LowRise class) nearest each point within 1.5 km, from the street in front of its long
        /// side, 1.6 m eye, 22 m out, and three-quarter from its street end. Trees as they stand.</summary>
        static int Sb2ChurchShots(Camera cam, Light sun, CityWorld world, CityMap map, string[] tiers, string tag, StringBuilder log)
        {
            var I = CultureInfo.InvariantCulture;
            string spec = System.Environment.GetEnvironmentVariable("PSX_HM_CHURCH") ?? "";
            int n = 0;
            foreach (var item in spec.Split(';'))
            {
                var p = item.Split('|');
                if (p.Length < 3) continue;
                if (!CityMeshes.Sb2ChurchNear(map, LL(double.Parse(p[1], I), double.Parse(p[2], I)), 1500f, out var f)) { log.Append($"{p[0]}: no church within 1.5 km\n"); continue; }
                Vector2 u = f.u.normalized, v = new Vector2(-u.y, u.x);
                // the long side nearer a street
                Vector2 side = v;
                if (map.NearestRoadPoint(f.centre, 150f, true, out int ei, out float s, out _) && Vector2.Dot(map.edges[ei].PointAt(s) - f.centre, v) < 0f) side = -v;
                Vector2 e2 = f.centre + side * (f.hv + 22f);
                float g = CityElevation.GroundY(map, e2.x, e2.y), gc = CityElevation.GroundY(map, f.centre.x, f.centre.y);
                Vector3 eye = new Vector3(e2.x, g + 1.6f, e2.y), at = new Vector3(f.centre.x, gc + 4f, f.centre.y);
                Vector2 e3 = f.centre + side * (f.hv + 14f) + u * (f.hu + 14f);
                Vector3 eye3 = new Vector3(e3.x, CityElevation.GroundY(map, e3.x, e3.y) + 1.6f, e3.y);
                world.EnsureRing(new Vector3(f.centre.x, gc, f.centre.y), 1);
                var poses = new List<(string name, Vector3 eye, Quaternion r)>
                {
                    ("side", eye, Quaternion.LookRotation(at - eye)),
                    ("three", eye3, Quaternion.LookRotation(at - eye3)),
                };
                log.Append(string.Format(I, "{0}: church at ({1:0.0}, {2:0.0}) {3}, {4:0} x {5:0} m\n", p[0], f.centre.x, f.centre.y, LatLonOf(f.centre.x, f.centre.y), f.hu * 2f, f.hv * 2f));
                n += HmShoot(cam, sun, "hm_" + p[0], poses, new[] { "noon", "night" }, tiers, tag, log);
                world.DropAll();
            }
            return n;
        }
    }
}

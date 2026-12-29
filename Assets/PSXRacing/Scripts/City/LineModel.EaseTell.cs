using UnityEngine;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        /// <summary>Reading only: PSX_CITY_EASETELL=9424,1422 writes into the log what makes those pieces as wide as they are, every 6 m: the pavement each way, then every widening, taper and shift that counts there.</summary>
        internal static void EaseTell(CityMap map)
        {
            var list = System.Environment.GetEnvironmentVariable("PSX_CITY_EASETELL"); if (string.IsNullOrEmpty(list)) return; var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var one in list.Split(','))
            {
                if (!int.TryParse(one, out int ei) || ei < 0 || ei >= map.edges.Length) continue; var e = map.edges[ei]; var t = new System.Text.StringBuilder(); t.Append(string.Format(inv, "[EaseTell] {0} {1} length {2:0.0} class {3} rule + {4:0.00} - {5:0.00} planned {6}", ei, e.name, e.length, e.cls, e.lmPlus, e.lmMinus, e.plan != null));
                for (float s = 0f; ; s = Mathf.Min(s + 6f, e.length))
                {
                    Extents(e, s, out float m, out float p); t.Append(string.Format(inv, "\n  s {0:0.0}  + {1:0.00}  - {2:0.00}  shift {3:0.00}  split {4:0.00} {5:0.00}  branch {6:0.00} {7:0.00} |", s, p, m, ShiftAt(e, s), SplitTaperAt(e, s, 1), SplitTaperAt(e, s, -1), BeExtra(e, s, 1), BeExtra(e, s, -1)));
                    if (e.lmEase != null) for (int i = 0; i < e.lmEase.Length; i++) { var z = e.lmEase[i]; float w = z.aux ? AuxAt(e, z, s) : Reduction(e, z, s); if (Mathf.Abs(w) > 0.004f) t.Append(string.Format(inv, " [{0}{1}{2}{3}{4}{5} tag {6} {7:0.00}]", z.side > 0 ? "+" : "-", z.shift ? " shift" : "", z.aux ? " aux" : "", z.widen ? " widen" : "", z.measure ? " survey" : "", z.relay ? " relay" : "", z.tag, w)); }
                    if (s >= e.length) break;
                }
                Debug.Log(t.ToString());
            }
        }

        /// <summary>Reading only, the same list: the height of those pieces every 3 m, as the map has it and as it is drawn, and every place where one of them is tied to another road's height.</summary>
        internal static void HeightTell(CityMap map)
        {
            var list = System.Environment.GetEnvironmentVariable("PSX_CITY_EASETELL"); if (string.IsNullOrEmpty(list)) return; var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var one in list.Split(','))
            {
                if (!int.TryParse(one, out int ei) || ei < 0 || ei >= map.edges.Length) continue; var e = map.edges[ei]; var t = new System.Text.StringBuilder(); t.Append(string.Format(inv, "[HeightTell] {0} {1} nodes {2} {3} |", ei, e.name, e.a, e.b));
                for (float s = 0f; ; s = Mathf.Min(s + 3f, e.length)) { t.Append(string.Format(inv, " s {0:0.0} {1:0.000}", s, e.YAt(s))); if (s >= e.length) break; }
                foreach (var c in CityElevation.JlContacts) if (c.e == ei || c.h == ei) t.Append(string.Format(inv, "\n  {0} {1} at {2:0.0} on {3} at {4:0.0}: off {5:0.000} allowed {6:0.000}{7}", c.kind, c.e, c.s, c.h, c.hs, c.off, c.allow, c.change ? " by change" : ""));
                Debug.Log(t.ToString());
            }
        }
    }
}

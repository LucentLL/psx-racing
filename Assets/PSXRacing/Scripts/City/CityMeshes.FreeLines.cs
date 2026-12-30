using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A WHITE LINE THAT BELONGS TO NO LANE OF THE PIECE (MEDIANS 145, 12-30). A turn lane often begins to open before the joint where the map gives the road its lane: its dotted line begins there, and the piece before
    /// has no lane line to paint it with (Eastway Drive, before e10579: 50 ft of dots were missing). A wide shoulder is closed off by a slanted white line in the same way. Rows of kind 35 in the lane plan: the piece, the
    /// style (0 solid, 1 broken, 2 dots), a number that keeps lines apart, a place along the piece and the line's place there in metres left of the piece's own line. No row: nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        static readonly List<(int edge, int style, int id, float s, float lat)> flAt = new List<(int, int, int, float, float)>(16);
        const float FlHalfW = 0.05f, FlDotM = 0.9f, FlDotEveryM = 3.66f, FlDashM = 3.05f, FlDashEveryM = 12.19f, FlPieceM = 4f;
        public static int FreeLineCount;
        static void FreeLines(CityMap map, Trims t)
        {
            FreeLineCount = 0; if (flAt.Count == 0) return; var by = new SortedDictionary<int, List<Vector2>>(); var style = new Dictionary<int, int>();
            foreach (var r in flAt) { int key = r.edge * 256 + r.id; if (!by.TryGetValue(key, out var l)) by[key] = l = new List<Vector2>(8); l.Add(new Vector2(r.s, r.lat)); style[key] = r.style; }
            foreach (var q in by)
            {
                var e = map.edges[q.Key / 256]; var l = q.Value; l.Sort((a, b) => a.x.CompareTo(b.x)); if (e.a == e.b || l.Count < 2) continue;
                float s0 = Mathf.Max(l[0].x, t.TrimAt(e, e.a)), s1 = Mathf.Min(l[l.Count - 1].x, e.length - t.TrimAt(e, e.b)), on = style[q.Key] == 0 ? FlPieceM : style[q.Key] == 1 ? FlDashM : FlDotM, every = style[q.Key] == 0 ? FlPieceM : style[q.Key] == 1 ? FlDashEveryM : FlDotEveryM;
                float At(float s) { for (int k = 1; k < l.Count; k++) if (s <= l[k].x) return Mathf.Lerp(l[k - 1].y, l[k].y, Mathf.InverseLerp(l[k - 1].x, l[k].x, s)); return l[l.Count - 1].y; }
                var pieces = new List<Vector2[]>(16); var bps = new List<float>(64);
                for (float y = s0; y < s1 - 0.3f; y += every)
                {
                    float to = Mathf.Min(y + on, s1), a = At(y), b = At(to); pieces.Add(new[] { new Vector2(a - FlHalfW, y), new Vector2(a + FlHalfW, y), new Vector2(b + FlHalfW, to), new Vector2(b - FlHalfW, to) }); bps.Add(y); bps.Add(to);
                }
                if (pieces.Count == 0) continue; bps.Sort(); var uq = new List<float>(bps.Count); foreach (float v in bps) if (uq.Count == 0 || v - uq[uq.Count - 1] > 1e-3f) uq.Add(v); var tg = e.TangentAt(0.5f * (s0 + s1));
                AddMark(new PaintMark { style = MkGlyph, edge = e.index, s0 = s0, s1 = s1, pieces = pieces, bps = uq.ToArray(), side = 0, yellow = false, what = "free line", hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) }); FreeLineCount++;
            }
        }
    }
}

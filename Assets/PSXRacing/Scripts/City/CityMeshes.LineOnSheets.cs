using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A STREET'S LINES GO ON WHEREVER THERE IS ASPHALT (MEDIANS 145, 12-30, PSX_CITY_LINESHEETS=1; off: the tiles as before). A line of a street's profile was painted on the street's own ribbon and on the patch of a crossing.
    /// Beside a median that is drawn from the profile lies a third sheet, the plain asphalt between the ribbon's old edge and the new curb: nothing was painted there, so the yellow line of University City Boulevard ended at
    /// every side street and the one along the left turn lanes of West W.T. Harris Boulevard was missing for 117 m. Here the lines are cut into that plain asphalt too, the way the paint plan cuts its figures (CityMeshes.PaintPlan.cs):
    /// only where plain asphalt is what a car drives on, at the street's own height, never in a crossing whose paint was read from the photograph.
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool LineSheetsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINESHEETS") == "1"; public static int LsBits, LsLaid;
        const float LsBitM = 1f, LsLevelM = 1f, LsCellM = 8f;
        static readonly List<PpShape> lsAll = new List<PpShape>(), lsNow = new List<PpShape>(); static readonly List<(int edge, Vector2[] p, bool yellow)> lsOff = new List<(int, Vector2[], bool)>();   // lsOff: what lay beyond the ribbon's edge and was left out

        /// <summary>Every profile line of the map in bits of a metre, on the map's own coordinates.</summary>
        static void LsGather(CityMap map)
        {
            lsAll.Clear(); if (!LineSheetsOn || pwPhase.Count == 0) { lsOff.Clear(); return; } OpStrokes(map);
            void Bit(CityMap.Edge e, Vector2[] p, bool yellow)
            {
                if (p == null || p.Length != 4) return; float s0 = p[0].y, s1 = p[2].y; if (s1 - s0 < 0.05f) return; int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / LsBitM));
                Vector2 W(float lat, float s) { s = Mathf.Clamp(s, 0f, e.length); var t = e.TangentAt(s); return e.PointAt(s) + new Vector2(-t.y, t.x) * lat; }
                for (int i = 0; i < n; i++)
                {
                    float u = (float)i / n, v = (float)(i + 1) / n, a = Mathf.Lerp(s0, s1, u), b = Mathf.Lerp(s0, s1, v);
                    var q = new PpShape { p = new[] { W(Mathf.Lerp(p[0].x, p[3].x, u), a), W(Mathf.Lerp(p[1].x, p[2].x, u), a), W(Mathf.Lerp(p[1].x, p[2].x, v), b), W(Mathf.Lerp(p[0].x, p[3].x, v), b) }, yellow = yellow };
                    q.at = 0.25f * (q.p[0] + q.p[1] + q.p[2] + q.p[3]); if (PpZoneAt(q.at)) continue; var d = 0.5f * (q.p[2] + q.p[3] - q.p[0] - q.p[1]); if (d.sqrMagnitude < 1e-6f) continue; q.dir = d.normalized; q.half = Mathf.Max(0.02f, 0.5f * Vector2.Distance(q.p[0], q.p[1]));
                    float ar = 0f; for (int k = 1; k < 3; k++) { var g = q.p[k] - q.p[0]; var h = q.p[k + 1] - q.p[0]; ar += g.x * h.y - h.x * g.y; } if (ar < 0f) System.Array.Reverse(q.p);
                    q.v0 = (e.vOff + e.vDir * 0.5f * (a + b)) / RoadVTile; q.y = e.YAt(0.5f * (a + b)); q.leveled = true; q.x0 = q.z0 = float.MaxValue; q.x1 = q.z1 = float.MinValue; foreach (var c in q.p) { q.x0 = Mathf.Min(q.x0, c.x); q.x1 = Mathf.Max(q.x1, c.x); q.z0 = Mathf.Min(q.z0, c.y); q.z1 = Mathf.Max(q.z1, c.y); }
                    lsAll.Add(q);
                }
            }
            var ids = new List<int>(pwPhase.Keys); ids.Sort(); PpLoad();
            foreach (int ei in ids) { if (ei < 0 || ei >= map.edges.Length || !Marks.TryGetValue(ei, out var ms)) continue; foreach (var m in ms) if (m.style == MkGlyph && m.what == ProfileLine && m.pieces != null) foreach (var p in m.pieces) Bit(map.edges[ei], p, m.yellow); }
            foreach (var q in lsOff) Bit(map.edges[q.edge], q.p, q.yellow); LsBits = lsAll.Count;
            Debug.Log($"[City] lines of the profiles for the plain asphalt beside a ribbon: {LsBits} bits of {LsBitM:0} m, {lsOff.Count} pieces of them lay beyond their ribbon's edge"); lsOff.Clear();
        }

        /// <summary>The bits of this tile under which plain asphalt is the road's surface.</summary>
        static void LsPick(Vector2 o)
        {
            lsNow.Clear(); if (!LineSheetsOn || lsAll.Count == 0) return; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var sl in RoadAndStructureSlots) foreach (var q in buckets[(int)sl].v) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.z); z1 = Mathf.Max(z1, q.z); }
            if (x0 > x1) return; var near = new List<PpShape>(); foreach (var s in lsAll) if (s.x1 > x0 + o.x && s.x0 < x1 + o.x && s.z1 > z0 + o.y && s.z0 < z1 + o.y) near.Add(s); if (near.Count == 0) return;
            long Cell(float x, float z) => ((long)Mathf.FloorToInt(x / LsCellM) << 32) ^ (uint)Mathf.FloorToInt(z / LsCellM);
            var grid = new Dictionary<long, List<(int slot, int t)>>(); void Key(Vector2 q) { long k = Cell(q.x, q.y); if (!grid.ContainsKey(k)) grid[k] = new List<(int, int)>(16); } foreach (var s in near) { foreach (var q in s.p) Key(q); Key(s.at); }   // a stroke has three corners or more, not always four
            var plain = new HashSet<int>();
            foreach (var sl in RoadAndStructureSlots)
            {
                var bk = buckets[(int)sl]; if (sl != Slot.Concrete && sl != Slot.DeckFloor && bk.col == null && RoadSlot((int)sl, out int prof, out _) && prof == JunctionProfile) plain.Add((int)sl);
                for (int t = 0; t + 2 < bk.t.Count; t += 3)
                {
                    Vector3 A = bk.v[bk.t[t]], B = bk.v[bk.t[t + 1]], C = bk.v[bk.t[t + 2]]; if (RaUnseen(A, B, C)) continue;
                    int a = Mathf.FloorToInt((Mathf.Min(A.x, Mathf.Min(B.x, C.x)) + o.x) / LsCellM), b = Mathf.FloorToInt((Mathf.Max(A.x, Mathf.Max(B.x, C.x)) + o.x) / LsCellM), c = Mathf.FloorToInt((Mathf.Min(A.z, Mathf.Min(B.z, C.z)) + o.y) / LsCellM), d = Mathf.FloorToInt((Mathf.Max(A.z, Mathf.Max(B.z, C.z)) + o.y) / LsCellM);
                    for (int i = a; i <= b; i++) for (int j = c; j <= d; j++) if (grid.TryGetValue(((long)i << 32) ^ (uint)j, out var l)) l.Add(((int)sl, t));
                }
            }
            foreach (var s in near)
            {
                bool need = false;
                for (int k = 0; k < 3 && !need; k++)
                {
                    var q = s.at + s.dir * ((k - 1) * 0.4f * LsBitM); if (k != 1 && Vector2.Dot(s.p[0] - s.at, s.dir) is float ext && Mathf.Abs(ext) < 0.4f * LsBitM) q = s.at + s.dir * ((k - 1) * 0.8f * Mathf.Abs(ext)); if (!grid.TryGetValue(Cell(q.x, q.y), out var l)) continue;
                    float top = float.MinValue; int on = -1; var p = new Vector3(q.x - o.x, 0f, q.y - o.y);
                    foreach (var (slot, t) in l)
                    {
                        var bk = buckets[slot]; Vector3 A = bk.v[bk.t[t]], B = bk.v[bk.t[t + 1]], C = bk.v[bk.t[t + 2]]; float dd = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(dd) < 1e-6f) continue;
                        PpBary(p, A, B, C, out float wa, out float wb, out float wc); if (wa < -1e-4f || wb < -1e-4f || wc < -1e-4f) continue; float y = A.y * wa + B.y * wb + C.y * wc; if (Mathf.Abs(y - s.y) > LsLevelM || y <= top) continue; top = y; on = slot;
                    }
                    need = on >= 0 && (s.stroke || plain.Contains(on));
                }
                if (need) lsNow.Add(s);
            }
            LsLaid += lsNow.Count;
        }
        /// <summary>Is this triangle at the height of the street whose line is to be cut into it?</summary>
        static bool LsLevel(PpShape s, Vector3 A, Vector3 B, Vector3 C, Vector2 o)
        {
            if (!s.leveled) return true; PpBary(new Vector3(s.at.x - o.x, 0f, s.at.y - o.y), A, B, C, out float wa, out float wb, out float wc); return Mathf.Abs(A.y * wa + B.y * wb + C.y * wc - s.y) <= LsLevelM;
        }
    }
}

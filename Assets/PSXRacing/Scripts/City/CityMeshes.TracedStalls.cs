using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  PARKING ROWS WHERE THE PHOTO HAS THEM (GROUND 12-31; the owner on Albemarle Road: "parking spots are randomly placed and not like image").
    //  The game lays its rows by rule: along the lot's aisle, in front of a shop, and on asphalt that is bare yet. Beside a street that is
    //  traced from the photo they stand beside the real ones for everyone to see.
    //  THE LIST   <project>/CityPlan/charlotte_stallplan.bytes ("STAL" v1), baking only, never committed, never in a player:
    //             zones: count, then x, z, radius (city meters). In a zone no row is made up: not the lots' own, not the shop fronts', not the filler's.
    //             rows:  count, then foot x, z (the first line's end at the aisle's far side or wherever the trace began), step x, z (from one line
    //             to the next), line x, z (one line, from its foot to its head), and the number of lines, one byte. Slanted rows and any spacing are possible.
    //  HOW        a zone without rows leaves the lot's asphalt plain. The rows' lines are cut into the lot's own asphalt as the game's are.
    //             The first drive's lesson in parking (FirstDrive) still knows the old rows: the list is not in a player. No traced street lies near it.
    //  PSX_CITY_TRACEDSTALLS=1: on. Anything else: off, the tiles as before.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool TracedStallsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TRACEDSTALLS") == "1";
        public static int TsRowsOut, TsLots;
        struct TsRow { public Vector2 foot, step, line, lo, hi; public int n; }
        static List<TsRow> tsRows; static List<(Vector2 c, float r)> tsZones; static Dictionary<long, List<int>> tsZoneAt; static bool tsTried; static float stallPitch = StallW;
        static readonly Dictionary<CityMap.Lot, (Vector2[] foot, byte[] n, Vector2[] u)> tsWas = new Dictionary<CityMap.Lot, (Vector2[], byte[], Vector2[])>();
        const float TsCell = 64f;

        static bool TsReady()
        {
            if (!TracedStallsOn) return false; if (tsTried) return tsRows != null; tsTried = true;
            var by = CityPlanBytes("charlotte_stallplan.bytes"); if (by == null) { Debug.LogWarning("[TracedStalls] CityPlan/charlotte_stallplan.bytes missing: the rows as before"); return false; }
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "STAL" || r.ReadInt32() != 1) { Debug.LogWarning("[TracedStalls] charlotte_stallplan.bytes is not STAL v1: the rows as before"); return false; }
                Vector2 V() => new Vector2(r.ReadSingle(), r.ReadSingle());
                tsZones = new List<(Vector2, float)>(); tsZoneAt = new Dictionary<long, List<int>>(); var rows = new List<TsRow>();
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var c = V(); float q = r.ReadSingle(); int id = tsZones.Count; tsZones.Add((c, q));
                    for (int x = Mathf.FloorToInt((c.x - q) / TsCell); x <= Mathf.FloorToInt((c.x + q) / TsCell); x++) for (int z = Mathf.FloorToInt((c.y - q) / TsCell); z <= Mathf.FloorToInt((c.y + q) / TsCell); z++)
                        { long k = LKey(x, z); if (!tsZoneAt.TryGetValue(k, out var l)) tsZoneAt[k] = l = new List<int>(4); l.Add(id); }
                }
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var w = new TsRow { foot = V(), step = V(), line = V(), n = r.ReadByte() }; if (w.n < 1 || w.line.sqrMagnitude < 1f) continue;
                    // (the lines lie to the left of the way the row runs: turned round otherwise)
                    if (w.step.x * w.line.y - w.step.y * w.line.x < 0f) { w.foot += w.step * (w.n - 1); w.step = -w.step; }
                    if (w.step.x * w.line.y - w.step.y * w.line.x < 0.5f * w.line.magnitude) { Debug.LogWarning(System.FormattableString.Invariant($"[TracedStalls] row at ({w.foot.x:0.0}, {w.foot.y:0.0}): its lines run along the row, left out")); continue; }
                    var a = w.foot; var b = a + w.step * (w.n - 1); w.lo = Vector2.Min(Vector2.Min(a, b), Vector2.Min(a + w.line, b + w.line)) - Vector2.one; w.hi = Vector2.Max(Vector2.Max(a, b), Vector2.Max(a + w.line, b + w.line)) + Vector2.one; rows.Add(w);
                }
                tsRows = rows;
            }
            Debug.Log($"[TracedStalls] on: {tsRows.Count} rows, {tsZones.Count} zones"); return true;
        }

        /// <summary>No parking row is made up here.</summary>
        static bool TsZone(Vector2 p)
        {
            if (!TsReady() || !tsZoneAt.TryGetValue(LKey(Mathf.FloorToInt(p.x / TsCell), Mathf.FloorToInt(p.y / TsCell)), out var l)) return false;
            foreach (int i in l) if ((p - tsZones[i].c).sqrMagnitude < tsZones[i].r * tsZones[i].r) return true; return false;
        }

        /// <summary>The lots' own rows inside a zone go (CityMap.Parse, after the last lots have joined the map).</summary>
        public static void TsInstall(CityMap map)
        {
            foreach (var kv in tsWas) { kv.Key.runFoot = kv.Value.foot; kv.Key.runN = kv.Value.n; kv.Key.runU = kv.Value.u; }
            tsWas.Clear(); TsRowsOut = TsLots = 0; if (!TsReady() || map.lots == null) return;
            foreach (var lot in map.lots)
            {
                if (lot.runFoot == null || lot.runFoot.Length == 0) continue; var f = new List<Vector2>(); var c = new List<byte>(); var d = new List<Vector2>();
                for (int r = 0; r < lot.runFoot.Length; r++)
                {
                    var u = lot.runU != null && lot.runU.Length > r ? lot.runU[r] : lot.u; if (TsZone(lot.runFoot[r] + u * (0.5f * lot.runN[r] * StallW) + new Vector2(-u.y, u.x) * (0.5f * StallD))) continue;
                    f.Add(lot.runFoot[r]); c.Add(lot.runN[r]); d.Add(u);
                }
                if (f.Count == lot.runFoot.Length) continue; tsWas[lot] = (lot.runFoot, lot.runN, lot.runU); TsRowsOut += lot.runFoot.Length - f.Count; TsLots++; lot.runFoot = f.ToArray(); lot.runN = c.ToArray(); lot.runU = d.ToArray();
            }
            Debug.Log($"[TracedStalls] {TsRowsOut} made-up rows out of {TsLots} lots");
        }

        /// <summary>The traced lines out of one cell of a lot's asphalt (LotCellBody), painted; what is left stays in the list.</summary>
        static void TsCut(List<List<Vector3>> acc, Bucket paint, Vector3 o, Vector3 p00, Vector3 p11)
        {
            if (acc.Count == 0 || !TsReady()) return; var o2 = new Vector2(o.x, o.z); float x0 = p00.x + o.x, z0 = p00.z + o.z, x1 = p11.x + o.x, z1 = p11.z + o.z;
            foreach (var w in tsRows)
            {
                if (w.hi.x < x0 || w.lo.x > x1 || w.hi.y < z0 || w.lo.y > z1) continue;
                Vector2 foot = w.foot - o2, u = w.step.normalized, v = new Vector2(-u.y, u.x), l = w.line.normalized, m = new Vector2(l.y, -l.x);   // v: across the row; m: across a line
                float v0 = Vector2.Dot(foot, v), v1 = v0 + Vector2.Dot(w.line, v), c0 = Vector2.Dot(foot, m), pitch = Vector2.Dot(w.step, m), h = Mathf.Min(StallCutHalf, 0.45f * pitch);
                lotStallIn.Clear(); lotStallRest.Clear();
                foreach (var piece in acc)
                {
                    float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
                    foreach (var p in piece) { var q = new Vector2(p.x, p.z); float a = Vector2.Dot(q, m), b = Vector2.Dot(q, v); a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b); }
                    if (b1 <= v0 || b0 >= v1 || a1 <= c0 - h || a0 >= c0 + (w.n - 1) * pitch + h) { lotStallRest.Add(piece); continue; }
                    void Keep(List<Vector3> part, List<List<Vector3>> into) { if (part.Count >= 3 && Mathf.Abs(PolyArea(part)) > 1e-6f) { var q = NewPoly(); q.AddRange(part); into.Add(q); } }
                    var cur = NewPoly(); cur.AddRange(piece); FreePoly(piece);
                    SplitByLine(cur, v, v0, cutLo, cutHi); Keep(cutLo, lotStallRest); cur.Clear(); cur.AddRange(cutHi);
                    if (cur.Count >= 3) { SplitByLine(cur, v, v1, cutLo, cutHi); Keep(cutHi, lotStallRest); cur.Clear(); cur.AddRange(cutLo); }
                    for (int k = 0; k < w.n && cur.Count >= 3; k++)
                    {
                        float c = c0 + k * pitch; if (c + h <= a0 || c - h >= a1) continue;
                        SplitByLine(cur, m, c - h, cutLo, cutHi); Keep(cutLo, lotStallRest); cur.Clear(); cur.AddRange(cutHi); if (cur.Count < 3) break;
                        SplitByLine(cur, m, c + h, cutLo, cutHi); Keep(cutLo, lotStallIn); cur.Clear(); cur.AddRange(cutHi);
                    }
                    Keep(cur, lotStallRest); FreePoly(cur);
                }
                acc.Clear(); acc.AddRange(lotStallRest); stallFoot = foot; stallAlong = m; stallPitch = pitch;
                foreach (var piece in lotStallIn) { EmitFlat(paint, piece, o, true); LotStats.stallPieces++; LotStats.stallM2 += PolyArea(piece); FreePoly(piece); }
                stallPitch = StallW;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ISLANDS BY THEIR OUTLINE (PC145). The builder knew a median only as the strip its own two carriageways leave between them, cut off by a
    //  rule at the junction. Measured over the city, half of the medians' edges near a junction lay 9 ft or more from the real ones, and there was
    //  room for one island beside another nowhere (the owner, 12-26: "many of these NEW roads look nothing like the aerial images").
    //  THE RULE    where the island plan speaks, nothing is measured here any more. The land between the two carriageways is asphalt, and every
    //              island stands on it as ONE closed solid on the outline the plan gives: any number of them, each of its own kind.
    //  THE PLAN    <project>/CityPlan/charlotte_islandplan.bytes ("IPLN" v3 = "photo shift: applied", tools/city/island_plan.py: the county survey's outlines of planted
    //              ground, and concrete islands read from photos). Baking only, like the patch plan: never committed, never in the player.
    //              An island comes cut along a fixed 32 m grid, so every piece belongs to one tile and is laid once.
    //  PSX_CITY_ISLANDPLAN=1 (OFF: the tiles as before), with PSX_CITY_MEDIANSOLID=1.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>Where the lane plan has the middle of all lanes here, metres left of the map's line; NaN where it does not say (LineModel.LaneRoom.cs).</summary>
        internal static float PlanMiddle(int e, float s, float len) => slN == null || e < 0 || e >= slN.Length ? float.NaN : SlAt(slSh, e, s, len);
        public static bool IslandPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ISLANDPLAN") == "1";
        const string IpFile = "charlotte_islandplan.bytes"; const float IpHoldM = 0.12f;
        public static int IpLaid, IpTris; public static float IpAreaM2;
        /// <summary>A corner of a piece: the kerb's foot, the way in (a mitre), how much of the full height (a concrete nose slopes down), metres along the outline. curb: the line on to the
        /// next corner is the island's own edge (else a cut of the grid). A corner inside the island has its height from two places of the outline.</summary>
        struct IpV { public Vector2 p, w, a, b; public float k, s, t; public bool curb, inner; }
        /// <summary>A walk through an island (a flat piece) lies this much above the road, its edge going down below the pavement: laid flush it was hidden wherever the junction's own asphalt goes on beneath it (Mallard Creek, 12-26).</summary>
        static float IpFlatUp => OnePaintOn ? 0.03f : 0.01f;   // (12-30) 1 cm: between two corners of the plate the crossing's asphalt came up through it (6949,12462; 5494,11803), and the crosswalk's stripes lay in the same plane as the concrete. On the photograph the concrete is bare there
        sealed class IpPiece { public int id, tx, tz; public byte kind, src; public bool flat; public IpV[] v; public Vector2 lo, hi; public int[] tri; public Vector3[] foot; }
        static List<IpPiece> ipAll; static readonly Dictionary<long, List<IpPiece>> ipOf = new Dictionary<long, List<IpPiece>>(); static readonly List<(Vector2 c, float r, Vector2 along)> ipZones = new List<(Vector2, float, Vector2)>(); static readonly Dictionary<long, List<int>> ipZoneAt = new Dictionary<long, List<int>>(); static bool ipEverywhere; static readonly List<(Vector2 marker, Vector2 sign, Vector2 look, int edge)> ipSigns = new List<(Vector2, Vector2, Vector2, int)>(); static bool ipTried; static List<IpPiece> ipNow = new List<IpPiece>();
        const byte IpGrass = 0, IpConcrete = 1, IpMulch = 2, IpPaint = 3;

        static bool IpReady()
        {
            if (!IslandPlanOn || !MedianSolidOn) return false; if (ipTried) return ipAll != null; ipTried = true; var bytes = CityPlanBytes(IpFile); if (bytes == null) { Debug.LogWarning("[Islands] CityPlan/" + IpFile + " missing: the medians' own rule everywhere"); return false; }
            if (bytes.Length > 8 && System.BitConverter.ToInt32(bytes, 4) < 3) throw new System.InvalidOperationException("[Islands] " + IpFile + ": photo shift: not applied. Its places from photos lie 2.3 ft west and 4.1 ft north of the survey: write it again with tools/city/island_plan.py");
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(bytes)))
                {
                    if (new string(r.ReadChars(4)) != "IPLN") throw new System.Exception("not IPLN"); int ver = r.ReadInt32(); if (ver != 3) throw new System.Exception("IPLN v" + ver); int nz = r.ReadInt32(), np = r.ReadInt32(), ns = r.ReadInt32(); var l = new List<IpPiece>(np); Vector2 V2() => new Vector2(r.ReadSingle(), r.ReadSingle());
                    for (int i = 0; i < nz; i++) { var c = V2(); float zr = r.ReadSingle(); IpZone(c, zr, V2()); }
                    for (int i = 0; i < np; i++)
                    {
                        var p = new IpPiece { id = r.ReadInt32(), tx = r.ReadInt16(), tz = r.ReadInt16(), kind = r.ReadByte(), src = r.ReadByte(), flat = r.ReadByte() != 0 }; int n = r.ReadUInt16(); p.v = new IpV[n]; p.lo = Vector2.one * 1e9f; p.hi = -p.lo;
                        for (int k = 0; k < n; k++)
                        {
                            byte f = r.ReadByte(); var v = new IpV { curb = (f & 1) != 0, inner = (f & 2) != 0, p = V2(), k = r.ReadByte() / 255f }; if (v.inner) { v.a = V2(); v.b = V2(); v.t = r.ReadSingle(); } else { v.w = V2(); v.s = r.ReadSingle(); }
                            p.v[k] = v; p.lo = Vector2.Min(p.lo, v.p); p.hi = Vector2.Max(p.hi, v.p);
                        }
                        var ring = new List<Vector2>(n); foreach (var v in p.v) ring.Add(v.p); var t = new List<int>(); if (!CiEars(ring, t)) { Debug.LogWarning($"[Islands] piece {i} of island {p.id} at {p.v[0].p} has no triangles"); continue; } p.tri = t.ToArray(); l.Add(p);
                        long key = LKey(p.tx, p.tz); if (!ipOf.TryGetValue(key, out var m)) ipOf[key] = m = new List<IpPiece>(); m.Add(p);
                    }
                    for (int i = 0; i < ns; i++) { var m = V2(); var q = V2(); var look = V2(); ipSigns.Add((m, q, look, r.ReadInt32())); }
                    ipAll = l;
                }
                Debug.Log($"[Islands] island plan loaded: {ipAll.Count} pieces, {ipZones.Count} places, {ipSigns.Count} ends with a sign");
            }
            catch (System.Exception ex) { ipAll = null; ipOf.Clear(); ipZones.Clear(); ipZoneAt.Clear(); ipSigns.Clear(); Debug.LogWarning("[Islands] " + IpFile + " unreadable (" + ex.Message + ")"); }
            return ipAll != null;
        }
        /// <summary>Does the plan speak for the land between the carriageways here?</summary>
        /// <remarks>along: the plan speaks only for a median that runs this way (the crossing street's stays with its own rule); zero = whatever runs there.</remarks>
        static bool IpRules(Vector2 p, Vector2 along)
        {
            if (ipEverywhere) return true; if (!ipZoneAt.TryGetValue(LKey(Mathf.FloorToInt(p.x / IpCell), Mathf.FloorToInt(p.y / IpCell)), out var l)) return false;
            foreach (int i in l) { var (c, r, u) = ipZones[i]; if ((p - c).sqrMagnitude < r * r && (u == Vector2.zero || along == Vector2.zero || Mathf.Abs(Vector2.Dot(u, along)) > 0.82f)) return true; }
            return false;
        }
        const float IpCell = 64f;
        static void IpZone(Vector2 c, float r, Vector2 u)
        {
            if (r <= 0f) { ipEverywhere = true; return; } int id = ipZones.Count; ipZones.Add((c, r, u));
            for (int x = Mathf.FloorToInt((c.x - r) / IpCell); x <= Mathf.FloorToInt((c.x + r) / IpCell); x++) for (int z = Mathf.FloorToInt((c.y - r) / IpCell); z <= Mathf.FloorToInt((c.y + r) / IpCell); z++)
                { long k = LKey(x, z); if (!ipZoneAt.TryGetValue(k, out var l)) ipZoneAt[k] = l = new List<int>(4); l.Add(id); }
        }

        /// <summary>A turn lane through the median the plan speaks for, from one half of a street to its other half: its land is the road's own asphalt, and no give-way teeth, stop bar or STOP sign
        /// end it (University City Boulevard, main 12-26: a gray lane cut off square, with teeth, in the middle of the black road; the photo has a dotted line there, or nothing).</summary>
        public static bool IpTurnBay(CityMap map, CityMap.Edge e)
        {
            if (!IslandPlanOn || !e.link || !e.oneway || e.a == e.b || e.length > IpBayM || !IpReady() || !IpRules(e.PointAt(0.5f * e.length), Vector2.zero)) return false; if (ipBay.TryGetValue(e.index, out bool is_)) return is_;
            foreach (int i in map.nodeEdges[e.a])
            {
                var h = map.edges[i]; if (h.link || !h.oneway || string.IsNullOrEmpty(h.name)) continue; var u = h.TangentAt(h.a == e.a ? 0f : h.length);
                foreach (int k in map.nodeEdges[e.b]) { var g = map.edges[k]; if (!g.link && g.oneway && g.name == h.name && Vector2.Dot(u, g.TangentAt(g.a == e.b ? 0f : g.length)) < -0.7f) is_ = true; }
            }
            return ipBay[e.index] = is_;
        }
        /// <summary>The height of such a turn lane: it is a lane painted on the asphalt between the two halves, so it lies in the plane between them. On its own curve from half to half it stood up to
        /// 14 cm off that plane, and the asphalt beside it, laid from the lane's edge up to its end and from half to half after it, had a step there (University City Boulevard, 12-26).</summary>
        internal static void IpBayHeights(CityMap map)
        {
            if (!IpReady()) return; int n = 0; float worst = 0f; Dictionary<string, List<CityMap.Edge>> by = null;
            foreach (var e in map.edges)
            {
                if (!e.link || e.bridge || e.tunnel || e.stY == null || !IpTurnBay(map, e)) continue;
                if (by == null) { by = new Dictionary<string, List<CityMap.Edge>>(); foreach (var q in map.edges) if (q.oneway && !q.link && !string.IsNullOrEmpty(q.name)) { if (!by.TryGetValue(q.name, out var l)) by[q.name] = l = new List<CityMap.Edge>(); l.Add(q); } }
                CityMap.Edge h = null; foreach (int i in map.nodeEdges[e.a]) { var q = map.edges[i]; if (!q.link && q.oneway && !string.IsNullOrEmpty(q.name) && (h == null || q.length > h.length)) h = q; } if (h == null) continue;
                var u = h.TangentAt(h.a == e.a ? 0f : h.length); int m = Mathf.Max(2, Mathf.CeilToInt(e.length / 2f)); var S = new float[m + 1]; var Y = new float[m + 1]; bool ok = true; float most = 0f;
                for (int i = 0; i <= m && ok; i++)
                {
                    float s = S[i] = e.length * i / m, own = e.YAt(s), dA = 60f, dB = 60f, yA = 0f, yB = 0f; var p = e.PointAt(s);
                    foreach (var q in by[h.name])
                    {
                        if (q.bridge || q.tunnel || (q.pts[0] - p).sqrMagnitude > (q.length + 60f) * (q.length + 60f)) continue; float at = CityRail.ArcAt(q, p), y = q.YAt(at); if (Mathf.Abs(y - own) > 2.5f) continue; float along = Vector2.Dot(q.TangentAt(at), u); if (Mathf.Abs(along) < 0.6f) continue;
                        float d = Mathf.Max(0f, (q.PointAt(at) - p).magnitude - q.PaveHalfAt(at)); if (along > 0f ? d < dA : d < dB) { if (along > 0f) { dA = d; yA = y; } else { dB = d; yB = y; } }
                    }
                    ok = dA < 60f && dB < 60f; Y[i] = Mathf.Lerp(yA, yB, dA / Mathf.Max(0.01f, dA + dB)); most = Mathf.Max(most, Mathf.Abs(Y[i] - own));
                }
                if (!ok) continue; e.vS = S; e.vY = Y; n++; worst = Mathf.Max(worst, most);
            }
            Debug.Log($"[Islands] {n} turn lanes through a median lie in the plane between its halves (moved up to {worst:0.00} m)");
        }
        const float IpBayM = 200f; static readonly Dictionary<int, bool> ipBay = new Dictionary<int, bool>();
        /// <summary>Is there a junction with a surveyed outline here: the point on its pavement, or within 12 m of the pavement's edge?</summary>
        static bool OlNear(Vector2 p)
        {
            if (olAll == null) return false; if (OlPaved(p)) return true;
            foreach (var x in olAll)
            {
                if (!olOf.TryGetValue(x.b.ownerNode, out var y) || y != x) continue; var q = p - x.b.origin; if (q.x < x.b.min.x - 12f || q.y < x.b.min.y - 12f || q.x > x.b.max.x + 12f || q.y > x.b.max.y + 12f) continue; var o = x.b.res.outline;
                for (int i = 0; i < o.Count; i++) if (PvSeg(q, o[i], o[(i + 1) % o.Count]) < 12f) return true;
            }
            return false;
        }
        /// <summary>A strip the plan speaks for is asphalt from one carriageway to the other; its islands stand on it.</summary>
        static void IpOpen(MsRun R, byte[] rail, ref List<Vector4>[] gp, string[] why)
        {
            if (!IpReady()) return; bool left = false;
            for (int i = 0; i < R.n; i++)
            {
                bool mine = R.tw[i] >= 0 && (rail == null || rail[i] == 0) && (R.ra[i] != 0f || R.rb[i] != 0f) && IpRules(R.P[i] + R.N[i] * (0.5f * R.D[i]), new Vector2(R.N[i].y, -R.N[i].x));
                if (mine && MsRail(R.P[i] + R.N[i] * R.ra[i], R.P[i] + R.N[i] * R.rb[i], new Vector2(R.N[i].y, -R.N[i].x)) == 2) mine = false;   // (a track on the ground along it: its own bed)
                // (12-26) the light rail on its viaduct in it: the land under it, with a curb, and up to the outline's own edge where the junction has one (University City at North Tryon was paved to 50 ft behind the nose)
                var mid = R.P[i] + R.N[i] * (0.5f * (R.ra[i] + R.rb[i]));
                if (R.tw[i] >= 0 && MsRailIn(mid, 0.5f * Mathf.Max(0f, R.rb[i] - R.ra[i])))
                {
                    mine = false; bool bed = rail != null && rail[i] == MsOpen;   // (bed: paved beside a track, kept apart from the strip itself)
                    if ((R.st[i] == MsOpen || bed) && Outline145On && OlNear(mid) && !OlPaved(mid)) { R.st[i] = MsNone; R.wide[i] = true; if (bed) rail[i] = 0; if (R.meet != null) R.meet[i] = false; if (gp != null) gp[i] = null; if (why != null) why[i] += " land under the viaduct"; }
                }
                if (!mine) { left |= gp != null && gp[i] != null; continue; }
                if (R.rb[i] - R.ra[i] >= 0.02f) R.st[i] = MsOpen; else R.st[i] = MsShut; R.wide[i] = false; if (R.meet != null) R.meet[i] = false; if (R.seam != null) R.seam[i] = false; if (gp != null) gp[i] = null; if (why != null) why[i] += " island plan";
            }
            if (!left) gp = null;
        }

        /// <summary>The islands that reach into this window, each on the pavement it stands on (MsSolve, after the strips).</summary>
        static void IpSolve(CityMap map, Trims trims, Vector2 min, Vector2 max, bool lay)
        {
            ipNow = new List<IpPiece>(); if (!IpReady()) return; const float Pad = 8f;
            for (int x = Mathf.FloorToInt((min.x - Pad) / TileSize); x <= Mathf.FloorToInt((max.x + Pad) / TileSize); x++) for (int z = Mathf.FloorToInt((min.y - Pad) / TileSize); z <= Mathf.FloorToInt((max.y + Pad) / TileSize); z++)
                if (ipOf.TryGetValue(LKey(x, z), out var l)) foreach (var p in l) if (p.kind != IpPaint && p.hi.x > min.x - Pad && p.lo.x < max.x + Pad && p.hi.y > min.y - Pad && p.lo.y < max.y + Pad) ipNow.Add(p);
            if (!lay) return;   // (the foot rule asks only where they lie)
            foreach (var p in ipNow)
            {
                if (p.foot != null) continue; MsGather(map, trims, p.lo - Vector2.one * 3f, p.hi + Vector2.one * 3f); int n = p.v.Length; var y = new float[n]; bool any = false;
                for (int k = 0; k < n; k++) { var v = p.v[k]; y[k] = v.inner ? Mathf.Lerp(IpY(v.a, Vector2.zero), IpY(v.b, Vector2.zero), v.t) : IpY(v.p, -v.w); any |= !float.IsNaN(y[k]); }
                // (12-29) an island on a bridge: the deck's own height. Where a part of it stands on the ground only a deck that goes on from there, never one overhead
                { float gy = float.NaN; int on = 0; for (int k = 0; k < n; k++) if (!float.IsNaN(y[k])) gy = float.IsNaN(gy) ? y[k] : Mathf.Max(gy, y[k]); for (int k = 0; k < n; k++) { if (!float.IsNaN(y[k])) continue; float d = IpDeckY(map, trims, p.v[k].p); if (float.IsNaN(d) || (!float.IsNaN(gy) && Mathf.Abs(d - gy) > 1.5f)) continue; y[k] = d; on++; } if (on > 0) { any = true; if (ipDecks.Add(p.id)) Debug.Log($"[Islands] island {p.id} at {p.v[0].p}: {on} of {n} points on a bridge deck"); } }
                if (!any) { if (MsTrace != null) MsTrace($"island {p.id} at {p.v[0].p}: no pavement beside it"); p.foot = new Vector3[0]; continue; }
                for (int k = 0; k < n; k++)
                {
                    if (!float.IsNaN(y[k])) continue; int a = 1, b = 1; while (float.IsNaN(y[(k + n - a) % n])) a++; while (float.IsNaN(y[(k + b) % n])) b++; y[k] = Mathf.Lerp(y[(k + n - a) % n], y[(k + b) % n], a / (float)(a + b));
                }
                var f = new Vector3[n]; for (int k = 0; k < n; k++) f[k] = new Vector3(p.v[k].p.x, y[k], p.v[k].p.y); p.foot = f;
            }
            ipNow.RemoveAll(p => p.foot.Length == 0);
        }
        static readonly HashSet<int> ipDecks = new HashSet<int>();
        /// <summary>The height of a bridge's roadway at a point (the roads near the last MsGather box), NaN beside every deck.</summary>
        static float IpDeckY(CityMap map, Trims trims, Vector2 q)
        {
            float best = float.NaN;
            for (int j = 0; j < nearEdges.Count; j++)
            {
                var ol = OutlineOf(map, trims, nearEdges[j]); if (ol.L == null) continue;
                for (int i = 1; i < ol.L.Length; i++)
                {
                    if (!ol.deck[i]) continue; Vector3 a = ol.L[i - 1], b = ol.L[i], c = ol.R[i], d = ol.R[i - 1];
                    if (q.x < Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) || q.x > Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) || q.y < Mathf.Min(Mathf.Min(a.z, b.z), Mathf.Min(c.z, d.z)) || q.y > Mathf.Max(Mathf.Max(a.z, b.z), Mathf.Max(c.z, d.z))) continue;
                    float y = InTri2(q, a, b, c) ? PfY(q, a, b, c, c) : InTri2(q, a, c, d) ? PfY(q, a, c, d, d) : float.NaN; if (!float.IsNaN(y) && (float.IsNaN(best) || y > best)) best = y;
                }
            }
            return best;
        }
        /// <summary>The pavement's height beside an outline: a road's own, or the asphalt laid between the carriageways.</summary>
        static float IpY(Vector2 q, Vector2 outw)
        {
            for (float d = 0.05f; d <= 1.3f; d += 0.4f) { float y = CiRoadY(q + outw * d); if (!float.IsNaN(y)) return y; if (outw == Vector2.zero) break; }
            float best = float.NaN, bd = 1.2f;
            foreach (var R in msRuns)
            {
                if (R.sub) continue;
                for (int i = 0; i < R.n; i++)
                {
                    if (R.st[i] == MsNone) continue; var v = q - R.P[i]; if (v.sqrMagnitude > 3600f) { i += Mathf.Max(0, (int)((v.magnitude - 60f) * 0.8f)); continue; } float d = Vector2.Dot(v, R.N[i]), al = Mathf.Abs(Vector2.Dot(v, new Vector2(R.N[i].y, -R.N[i].x))); if (al >= bd || d < R.ra[i] - 2f || d > R.rb[i] + 2f) continue; bd = al; best = R.Y(i, d);
                }
            }
            return best;
        }

        /// <summary>Under the islands nothing of the other builders is left.</summary>
        static void IpMasks() { foreach (var p in ipNow) for (int q = 0; q + 2 < p.tri.Length; q += 3) { Vector3 dn = Vector3.down * RoadsideRules.EdgeDropM; MsMask3(p.foot[p.tri[q]] + dn, p.foot[p.tri[q + 1]] + dn, p.foot[p.tri[q + 2]] + dn); } }
        /// <summary>The asphalt's piece in msA less the islands: it runs on a hand's breadth under their kerbs.</summary>
        static void IpLess(Vector3 a, Vector3 b, Vector3 c)
        {
            if (ipNow.Count == 0) return; float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            foreach (var p in ipNow)
            {
                if (p.lo.x > x1 || p.hi.x < x0 || p.lo.y > z1 || p.hi.y < z0 || Mathf.Abs(p.foot[0].y - a.y) > 4f) continue; int n = p.v.Length;
                for (int q = 0; q + 2 < p.tri.Length; q += 3)
                {
                    int t = q; bool Own(int k) { int i = p.tri[t + k], j = p.tri[t + (k + 1) % 3]; return j == (i + 1) % n && p.v[i].curb; } MsLess(3, k => p.v[p.tri[t + k]].p, k => Own(k) ? IpHoldM : 0f); if (msA.Count == 0) return;
                }
            }
        }
        /// <summary>The island a point lies in: 0 none, 1 well inside, 2 on its kerb.</summary>
        static byte IpAt(Vector2 q, List<IpPiece> l, float keep = CurbNoseOut)
        {
            foreach (var p in l)
            {
                if (q.x < p.lo.x || q.x > p.hi.x || q.y < p.lo.y || q.y > p.hi.y) continue; bool on = false; for (int j = 0; j + 2 < p.tri.Length && !on; j += 3) { int t = j; Vector3 G(int i) { var v = p.v[p.tri[t + i]].p; return new Vector3(v.x, 0f, v.y); } on = InTri2(q, G(0), G(1), G(2)); }; if (!on) continue;
                for (int k = 0; k < p.v.Length; k++) if (p.v[k].curb && PcSeg(q, p.v[k].p, p.v[(k + 1) % p.v.Length].p) < keep) return 2; return 1;
            }
            return 0;
        }

        /// <summary>The height of an island's top at a point, NaN beside it.</summary>
        static float IpTopY(Vector2 w)
        {
            foreach (var p in ipNow)
            {
                if (w.x < p.lo.x || w.x > p.hi.x || w.y < p.lo.y || w.y > p.hi.y) continue;
                for (int j = 0; j + 2 < p.tri.Length; j += 3) { Vector3 a = p.foot[p.tri[j]], b = p.foot[p.tri[j + 1]], c = p.foot[p.tri[j + 2]]; if (InTri2(w, a, b, c)) return PfY(w, a, b, c, c) + (p.flat ? IpFlatUp : CurbH); }
            }
            return float.NaN;
        }
        /// <summary>The keep-right signs on the islands' ends: the plan names the ends whose left side is the oncoming traffic's (none where a turn lane of the same direction passes on the left).</summary>
        static void IpSigns(int tx, int tz)
        {
            foreach (var (marker, sign, look, edge) in ipSigns)
            {
                if (Mathf.FloorToInt(sign.x / TileSize) != tx || Mathf.FloorToInt(sign.y / TileSize) != tz) continue; float ym = IpTopY(marker), ys = IpTopY(sign); if (float.IsNaN(ym) || float.IsNaN(ys)) continue;
                long key = ((long)tx << 32) ^ (uint)tz; if (!msSigns.TryGetValue(key, out var l)) { if (msSigns.Count > 256) msSigns.Clear(); msSigns[key] = l = new List<MedianSignAt>(); }
                l.Add(new MedianSignAt { marker = new Vector3(marker.x, ym, marker.y), sign = new Vector3(sign.x, ys, sign.y), look = look, edge = edge }); MsgStood++;
            }
        }
        /// <summary>A median's tree on an island: it stands on its top. False: it goes.</summary>
        static bool IpTree(Vector2 w, Vector3 o, ref StreetTree t)
        {
            foreach (var p in ipNow)
            {
                if (p.kind == IpConcrete || w.x < p.lo.x || w.x > p.hi.x || w.y < p.lo.y || w.y > p.hi.y) continue;
                for (int j = 0; j + 2 < p.tri.Length; j += 3) { Vector3 a = p.foot[p.tri[j]], b = p.foot[p.tri[j + 1]], c = p.foot[p.tri[j + 2]]; if (!InTri2(w, a, b, c)) continue; if (IpAt(w, ipNow, 0.8f) != 1) return false; t.foot = new Vector3(t.foot.x, PfY(w, a, b, c, c) + (p.flat ? IpFlatUp : CurbH) - o.y, t.foot.z); return true; }
            }
            return false;
        }

        /// <summary>The planting of a mulch bed, as on the medians' strips: grasses and low shrubs in stretches, clear of the kerb. By place, so that a tile bakes the same whatever is baked beside it.</summary>
        static void IpPlants(IpPiece p, Vector3[] top, Vector3 o)
        {
            const float inMin = CurbNoseOut + MedianPlantInM; float density = CityUnderstory.Density; var kerb = new List<(Vector2 a, Vector2 b)>();
            foreach (var q in ipNow) if (q.id == p.id) for (int k = 0; k < q.v.Length; k++) if (q.v[k].curb) kerb.Add((q.v[k].p, q.v[(k + 1) % q.v.Length].p));
            for (int gx = Mathf.FloorToInt(p.lo.x / MedianPlantStepM); gx * MedianPlantStepM < p.hi.x; gx++) for (int gz = Mathf.FloorToInt(p.lo.y / MedianPlantStepM); gz * MedianPlantStepM < p.hi.y; gz++)
            {
                float H(int salt) => CityTrees.Hash01(gx, gz, salt); var f = new Vector2((gx + 0.15f + 0.7f * H(711)) * MedianPlantStepM, (gz + 0.15f + 0.7f * H(712)) * MedianPlantStepM);
                float bt = CityTrees.Hash01(Mathf.FloorToInt(f.x / MedianBlockM), Mathf.FloorToInt(f.y / MedianBlockM), 700); int kind = bt < 0.55f ? 0 : bt < 0.80f ? 1 : 2; if (kind == 2 || (kind == 1 && ((gx + gz) & 1) != 0) || H(710) >= (kind == 0 ? 0.92f : 0.8f) * density) continue;
                float y = float.NaN;
                for (int q = 0; q + 2 < p.tri.Length && float.IsNaN(y); q += 3)
                {
                    int i = p.tri[q], j = p.tri[q + 1], k = p.tri[q + 2]; Vector2 A = new Vector2(top[i].x, top[i].z), B = new Vector2(top[j].x, top[j].z), C = new Vector2(top[k].x, top[k].z); float d = Cross2(B - A, C - A); if (Mathf.Abs(d) < 1e-5f) continue;
                    float u = Cross2(f - A, C - A) / d, v = Cross2(B - A, f - A) / d; if (u < 0f || v < 0f || u + v > 1f) continue; if ((1f - u - v) * p.v[i].k + u * p.v[j].k + v * p.v[k].k < 0.98f) break; y = (1f - u - v) * top[i].y + u * top[j].y + v * top[k].y;
                }
                if (float.IsNaN(y)) continue; bool near = false; foreach (var (a, b) in kerb) { var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(f - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); if ((a + ab * t - f).sqrMagnitude < inMin * inMin) { near = true; break; } } if (near) continue;
                float h2 = H(713), h3 = H(714); int cell; float scale; if (kind == 0) { cell = h2 < 0.7f ? CityUnderstory.CellSwitchgrass : CityUnderstory.CellFescue; scale = 0.95f + 0.4f * h3; } else { cell = h2 < 0.6f ? CityUnderstory.CellInkberry : CityUnderstory.CellAzalea; scale = 0.5f + 0.2f * h3; }
                CityUnderstory.Card(mpV, mpN, mpUV, mpT, new Vector3(f.x, y, f.y) - o, cell, scale, H(715) * 180f); MedianPlantCount++;
            }
        }

        /// <summary>Each island's piece of this tile: its kerb, its top.</summary>
        static void IpLay(Vector3 o, Vector2 min)
        {
            int tx = Mathf.FloorToInt(min.x / TileSize + 0.5f), tz = Mathf.FloorToInt(min.y / TileSize + 0.5f);
            if (MedianSignOn) IpSigns(tx, tz);
            foreach (var p in ipNow)
            {
                if (p.tx != tx || p.tz != tz) continue; int n = p.v.Length; var p0 = new Vector3[n]; var p1 = new Vector3[n]; var p2 = new Vector3[n]; int top = p.kind == IpConcrete ? MedianTopConcrete : p.kind == IpMulch ? MedianTopBed : MedianTopGrass; var tb = MedianTopBucket(top); IpLaid++;
                for (int k = 0; k < n; k++)
                {
                    var v = p.v[k]; float h = p.flat ? 0f : v.k; Vector3 b = p.foot[k]; float U(float full) => Mathf.Lerp(-RoadsideRules.EdgeDropM, full, h);
                    p0[k] = b + Vector3.down * 0.06f; p1[k] = b + new Vector3(v.w.x * CurbFaceOut, U(CurbFaceH), v.w.y * CurbFaceOut); p2[k] = p.flat ? b + Vector3.up * IpFlatUp : b + new Vector3(v.w.x * CurbNoseOut, U(CurbH), v.w.y * CurbNoseOut);
                }
                if (!p.flat) for (int k = 0; k < n; k++) { if (!p.v[k].curb) continue; int m = (k + 1) % n; float s0 = p.v[k].s, s1 = s0 + Vector2.Distance(p.v[k].p, p.v[m].p); MsKerb(p0[k], p1[k], p2[k], p0[m], p1[m], p2[m], s0 / WalkTexM, s1 / WalkTexM, o); IpTris += 4; }
                else for (int k = 0; k < n; k++) { if (!p.v[k].curb) continue; int m = (k + 1) % n; Vector3 a = p2[k], b = p2[m], c = b + Vector3.down * 0.10f, d = a + Vector3.down * 0.10f; CurbFaceQuad(WalkBucket, d - o, a - o, b - o, c - o, p.v[k].s / WalkTexM, (p.v[k].s + Vector2.Distance(p.v[k].p, p.v[m].p)) / WalkTexM); IpTris += 2; }
                for (int q = 0; q + 2 < p.tri.Length; q += 3)
                {
                    Vector3 a = p2[p.tri[q]], b = p2[p.tri[q + 1]], c = p2[p.tri[q + 2]]; float ar = MsArea(a, b, c); if (ar < 1e-4f) continue; IpAreaM2 += ar; tb.Tri(a - o, b - o, c - o, MedianTopUV(top, a.x, a.z), MedianTopUV(top, b.x, b.z), MedianTopUV(top, c.x, c.z)); IpTris++;
                    if (groundLog != null) groundLog.Add((groundTag + " island plan", a, b, c));
                }
                if (p.kind == IpMulch && !p.flat && MedianPlantsOn) IpPlants(p, p2, o);
            }
        }
    }
}

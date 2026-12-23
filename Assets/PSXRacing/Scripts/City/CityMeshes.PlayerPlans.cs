using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ----------------------------------------------------------------------
    //  WHICH PLAN GOES WHERE (ROADSALL, PC139, 2026-12-23)
    //
    //  Bake only, in <project>/CityPlan/ (outside Assets, so no player packs them; the tile fingerprint covers the folder, so they
    //  lie there at the bake AND at the player build): charlotte_patchplan, charlotte_lotplan, charlotte_mend.
    //  Bake and player, in Resources/: lane plan, walk plan, median plan, crosswalks, mouths, lot mask - and
    //  charlotte_patchnodes.bytes ("PNOD" v2), made from the patch plan: the node numbers that carry a surveyed patch, which 4 m
    //  cells its paving covers (cells, no outline), and how far from the node each arm's mouth lies there (9,442 of them stand 8 m
    //  nearer than the rule puts them: the stop lines and the traffic's stop places stand by them). A player works out signals, stop lines, traffic and race lines from the road
    //  graph while it runs. The mouth plan and the crosswalk plan leave a patched junction alone; a player that did not know which
    //  junctions those are would stop its traffic metres from the painted line.
    // ----------------------------------------------------------------------
    public static partial class CityMeshes
    {
        /// <summary>(tools) See the city as a player does: no bake-only plan (PSX_CITY_PLAYERVIEW=1).</summary>
        public static bool PlayerViewForTools = System.Environment.GetEnvironmentVariable("PSX_CITY_PLAYERVIEW") == "1";
        internal static bool CityPlayerView => PlayerViewForTools || !Application.isEditor;
        /// <summary>A bake-only plan of &lt;project&gt;/CityPlan (null: not staged, or a player).</summary>
        internal static byte[] CityPlanBytes(string file)
        {
            if (CityPlayerView) return null;
            string p = Path.Combine(Path.GetDirectoryName(Application.dataPath), "CityPlan", file);
            return File.Exists(p) ? File.ReadAllBytes(p) : null;
        }

        const string SpNodesRes = "charlotte_patchnodes";
        static bool spNodesTried; static HashSet<int> spNodes; static int spNodesEdges, spNodesNodes; static float spCell = 4f; static int spBC = 16; static Dictionary<long, byte[]> spCells;
        static List<(int e, bool atA, float m)> spMouths;
        static bool SpNodesPresent()
        {
            if (spNodesTried) return spNodes != null; spNodesTried = true;
            var ta = Resources.Load<TextAsset>(SpNodesRes); if (ta == null) return false;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PNOD" || r.ReadInt32() != 2) throw new InvalidDataException("not PNOD v2");
                    spNodesEdges = r.ReadInt32(); spNodesNodes = r.ReadInt32(); int n = r.ReadInt32(); var s = new HashSet<int>(); for (int i = 0; i < n; i++) s.Add(r.ReadInt32());
                    spCell = r.ReadSingle(); spBC = r.ReadInt32(); int m = r.ReadInt32(), nb = (spBC * spBC + 7) / 8; var c = new Dictionary<long, byte[]>(m);
                    for (int i = 0; i < m; i++) { int bx = r.ReadInt32(), bz = r.ReadInt32(); c[((long)bx << 32) ^ (uint)bz] = r.ReadBytes(nb); }
                    int k = r.ReadInt32(); var mo = new List<(int e, bool atA, float m)>(k); for (int i = 0; i < k; i++) { int key = r.ReadInt32(); mo.Add((key >> 1, (key & 1) == 0, r.ReadSingle())); }
                    spNodes = s; spCells = c; spMouths = mo; Debug.Log($"[SurveyPatch] {n} nodes of patched junctions, {k} mouths, their paving in {m} blocks (Resources/charlotte_patchnodes.bytes)");
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[SurveyPatch] charlotte_patchnodes.bytes not used: " + ex.Message); spNodes = null; }
            finally { Resources.UnloadAsset(ta); }
            return spNodes != null;
        }
        static bool SpNodeListed(CityMap map, int n)
        {
            if (SpSolveFromSurvey || !SpNodesPresent()) return false;
            if (spNodesEdges != map.edges.Length || spNodesNodes != map.nodes.Length) return false;   // another map's
            return n < 0 || spNodes.Contains(n);   // (-1: is the list there and this map's?)
        }
        static void SpNodesMark(RoadsideOccupancy o, Vector2 min, Vector2 max)
        {
            if (!SurveyPatchOn || SpPlanPresent() || SpSolveFromSurvey || !SpNodesPresent()) return;
            int ix0 = Mathf.FloorToInt(min.x / spCell), ix1 = Mathf.FloorToInt(max.x / spCell), iz0 = Mathf.FloorToInt(min.y / spCell), iz1 = Mathf.FloorToInt(max.y / spCell);
            for (int iz = iz0; iz <= iz1; iz++) for (int ix = ix0; ix <= ix1; ix++)
                {
                    int bx = Mathf.FloorToInt((float)ix / spBC), bz = Mathf.FloorToInt((float)iz / spBC); if (!spCells.TryGetValue(((long)bx << 32) ^ (uint)bz, out var bits)) { ix = (bx + 1) * spBC - 1; continue; }
                    int i = (iz - bz * spBC) * spBC + (ix - bx * spBC); if ((bits[i >> 3] & (1 << (i & 7))) != 0) o.MarkDisc(new Vector2((ix + 0.5f) * spCell, (iz + 0.5f) * spCell), 2.9f, RoadsideOccupancy.Pavement);
                }
        }
        /// <summary>(tools) Does the tile draw a surveyed patch at this node?</summary>
        public static bool PvPatched(int n) { var b = JunctionSurfaces.AtNode(n); return b != null && b.survey && b.Solved; }
        /// <summary>(tools) Metres from a point to the nearest pavement drawn at or beside node n: the patch (or the rule's fan) and the ribbons of the roads that
        /// meet there and at the next nodes (0: on it).</summary>
        public static float PvOff(CityMap map, Trims rule, int n, Vector2 q)
        {
            float best = 99f; var seen = pvSeen; seen.Clear();
            void Node(int m)
            {
                if (best <= 0f || !seen.Add(m)) return; var b = JunctionSurfaces.AtNode(m);
                if (b != null && b.Solved) { var pts = b.res.outline; if (JunctionOutline.InPoly(pts, q - b.origin)) { best = 0f; return; } for (int i = 0; i < pts.Count; i++) best = Mathf.Min(best, PvSeg(q - b.origin, pts[i], pts[(i + 1) % pts.Count])); return; }
                var ring = FanRingOf(map, rule, m); if (ring != null) best = Mathf.Min(best, RingDistance(ring, q));
            }
            Node(n);
            foreach (int ei in map.nodeEdges[n])
            {
                if (best <= 0f) return 0f; var e = map.edges[ei]; if (e.a == e.b) continue; CityElevation.ProjectOn(e, q, out float s); if (s > 0.01f && s < e.length - 0.01f) { var t = e.TangentAt(s); float lat = Vector2.Dot(q - e.PointAt(s), new Vector2(t.y, -t.x)); float o = lat > 0f ? lat - e.PaveEdgeM(s, 1) : -lat - e.PaveEdgeM(s, -1); best = Mathf.Min(best, Mathf.Max(0f, o)); }
                Node(e.a == n ? e.b : e.a);
            }
            return best;
        }
        static readonly HashSet<int> pvSeen = new HashSet<int>();
        public static bool PvInRing(Vector2[] ring, Vector2 q) => RingDistance(ring, q) <= 0f;
        public static float PvSeg(Vector2 q, Vector2 a, Vector2 b) { var d = b - a; float l = d.sqrMagnitude, t = l > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, d) / l) : 0f; return (q - (a + d * t)).magnitude; }

        /// <summary>(tools) charlotte_patchnodes.bytes of the patch plan that is loaded (null: none).</summary>
        public static byte[] SpNodesWrite(CityMap map)
        {
            SpPlanEnsure(map); if (spPlan == null) return null; const float cell = 4f; const int bc = 16; NodeTrims(map);   // (spMouths: the mouths it moved)
            var ids = new SortedSet<int>(); var cells = new SortedDictionary<(int, int), byte[]>();
            foreach (var b in spPlan.Values)
            {
                if (SpPlanExclude.Contains(b.ownerNode)) continue; foreach (int n in b.nodes) ids.Add(n);
                var lo = b.min + b.origin; var hi = b.max + b.origin;
                for (int iz = Mathf.FloorToInt(lo.y / cell); iz <= Mathf.FloorToInt(hi.y / cell); iz++) for (int ix = Mathf.FloorToInt(lo.x / cell); ix <= Mathf.FloorToInt(hi.x / cell); ix++)
                    {
                        if (!JunctionOutline.InPoly(b.res.outline, new Vector2((ix + 0.5f) * cell, (iz + 0.5f) * cell) - b.origin)) continue;
                        int bx = Mathf.FloorToInt((float)ix / bc), bz = Mathf.FloorToInt((float)iz / bc); if (!cells.TryGetValue((bx, bz), out var bits)) cells[(bx, bz)] = bits = new byte[(bc * bc + 7) / 8];
                        int i = (iz - bz * bc) * bc + (ix - bx * bc); bits[i >> 3] |= (byte)(1 << (i & 7));
                    }
            }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
            {
                w.Write("PNOD".ToCharArray()); w.Write(2); w.Write(map.edges.Length); w.Write(map.nodes.Length); w.Write(ids.Count); foreach (int n in ids) w.Write(n);
                w.Write(cell); w.Write(bc); w.Write(cells.Count); foreach (var kv in cells) { w.Write(kv.Key.Item1); w.Write(kv.Key.Item2); w.Write(kv.Value); }
                w.Write(spMouths.Count); foreach (var x in spMouths) { w.Write((x.e << 1) | (x.atA ? 0 : 1)); w.Write(x.m); }
                w.Flush(); return ms.ToArray();
            }
        }
    }
}

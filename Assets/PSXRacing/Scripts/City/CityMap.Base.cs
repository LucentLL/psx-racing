using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SIDE STREETS (2026-12-21): THE NUMBERS OF THE MAP BEFORE THE RING. tools/city/graft_ring.mjs lays the
    /// wider street map the owner chose on 11-02 into the shipped one without renumbering it: every node and
    /// edge the old map had keeps its number, a road a side street now meets between two junctions keeps it for
    /// its first piece, and the further pieces and the new streets come after the last old one. Section BASE says
    /// which old road each further piece came from.
    ///
    /// Everything in the game that speaks in road numbers was made on the old map (graph b2aa3453): the race
    /// files, the checkpoints, the walk plan, the accepted refuges, the drawn-profile order, a dozen lists of
    /// checked spots. They ask HERE instead of comparing the graph hash or the edge count themselves:
    ///   * <see cref="MadeFor"/>  may data stamped with this graph hash be used on this map;
    ///   * <see cref="Edge.baseIndex"/>  an edge's number on the old map (-1: a new street), for a list of edges;
    ///   * <see cref="FromBase"/>  where the old map's (edge, metre) lies now;
    ///   * <see cref="ExpandBase"/>  a chain of old edges as a chain of today's;
    ///   * <see cref="ArmOfBase"/>  the piece of an old edge that touches a node.
    /// On a map without the section (every map until this one) all of them are the identity.
    /// </summary>
    public partial class CityMap
    {
        /// <summary>The graph hash of the map this one was grafted onto; 0 on a plain export.</summary>
        public uint baseHash;
        /// <summary>The edge and node counts data made on the old map knows (a plain export: its own).</summary>
        public int baseEdgeCount, baseNodeCount;
        /// <summary>Old edge -> its pieces' edge numbers in order along it (only the edges that were cut).</summary>
        Dictionary<int, int[]> basePieces;

        /// <summary>Is data made for graph <paramref name="hash"/> good on this map - this very graph, or the one it was
        /// grafted onto (then its edges and arcs go through <see cref="FromBase"/> or <see cref="Edge.baseIndex"/>)?</summary>
        public bool MadeFor(uint hash) => hash == graphHash || (baseHash != 0u && hash == baseHash);

        /// <summary>The same question for a list stamped with its map's edge and node counts.</summary>
        public bool MadeFor(int edgeCount, int nodeCount) =>
            (edgeCount == edges.Length && nodeCount == nodes.Length) || (edgeCount == baseEdgeCount && nodeCount == baseNodeCount);

        /// <summary>An edge's number as a list stamped with <paramref name="edgeCount"/> edges knows it (-1: not in it).</summary>
        public int NumberIn(int edgeCount, int edge) => edgeCount == edges.Length ? edge : edges[edge].baseIndex;

        /// <summary>Was the data made on the old map, so that its edges need finding?</summary>
        public bool NeedsRemap(uint hash) => baseHash != 0u && hash == baseHash && hash != graphHash;

        /// <summary>Section BASE (layout: tools/city/graft_ring.mjs), or a plain export's identity.</summary>
        void ReadBase(BinaryReader r)
        {
            int ne = edges.Length;
            baseHash = 0u; baseEdgeCount = ne; baseNodeCount = nodes.Length; basePieces = null;
            if (r == null) { for (int i = 0; i < ne; i++) { edges[i].baseIndex = i; edges[i].baseS0 = 0f; } return; }
            baseHash = r.ReadUInt32(); baseNodeCount = r.ReadInt32(); baseEdgeCount = r.ReadInt32();
            int n = r.ReadInt32();
            if (baseNodeCount > nodes.Length || (long)baseEdgeCount + n > ne) throw new System.Exception("charlotte_city.bytes: section BASE does not fit the graph");
            for (int i = 0; i < ne; i++) { edges[i].baseIndex = i < baseEdgeCount ? i : -1; edges[i].baseS0 = 0f; }
            var rows = new Dictionary<int, List<int>>(n);
            for (int i = 0; i < n; i++)
            {
                int e = r.ReadInt32(), b = r.ReadInt32(); float s0 = r.ReadSingle() * LayoutScale;
                if (e < baseEdgeCount || e >= ne || b < 0 || b >= baseEdgeCount) throw new System.Exception("charlotte_city.bytes: section BASE names an edge out of range");
                edges[e].baseIndex = b; edges[e].baseS0 = s0;
                if (!rows.TryGetValue(b, out var l)) rows[b] = l = new List<int> { b };
                l.Add(e);
            }
            basePieces = new Dictionary<int, int[]>(rows.Count);
            foreach (var kv in rows)
            {
                kv.Value.Sort((p, q) => edges[p].baseS0.CompareTo(edges[q].baseS0));
                basePieces[kv.Key] = kv.Value.ToArray();
            }
        }

        /// <summary>The pieces of an old edge, in order along it (null: it is whole).</summary>
        public int[] PiecesOfBase(int baseEdge) => basePieces != null && basePieces.TryGetValue(baseEdge, out var p) ? p : null;

        /// <summary>Where arc <paramref name="s"/> of the old map's edge lies on this one.</summary>
        public void FromBase(int baseEdge, float s, out int edge, out float at)
        {
            edge = baseEdge; at = s;
            var p = PiecesOfBase(baseEdge);
            if (p == null) return;
            int k = p.Length - 1;
            while (k > 0 && s < edges[p[k]].baseS0) k--;
            edge = p[k];
            at = Mathf.Clamp(s - edges[edge].baseS0, 0f, edges[edge].length);
        }

        /// <summary>The piece of an old edge that ends at <paramref name="node"/> (the edge itself when it is whole;
        /// -1 when none does).</summary>
        public int ArmOfBase(int baseEdge, int node)
        {
            var p = PiecesOfBase(baseEdge);
            if (p == null) return baseEdge;
            foreach (int e in p) if (edges[e].a == node || edges[e].b == node) return e;
            return -1;
        }

        /// <summary>A chain of the old map's edges (with directions) as this map's.</summary>
        public void ExpandBase(int[] chain, int[] dirs, List<int> outEdges, List<int> outDirs)
        {
            for (int i = 0; i < chain.Length; i++)
            {
                var p = PiecesOfBase(chain[i]);
                int d = dirs[i] < 0 ? -1 : 1;
                if (p == null) { outEdges.Add(chain[i]); outDirs.Add(d); continue; }
                for (int k = 0; k < p.Length; k++) { outEdges.Add(p[d < 0 ? p.Length - 1 - k : k]); outDirs.Add(d); }
            }
        }
    }
}

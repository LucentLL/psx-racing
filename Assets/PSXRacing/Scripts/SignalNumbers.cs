using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// A BAKED TRAFFIC LIGHT SHOWS THE LIGHT ITS TRAFFIC OBEYS (REVIEW136, 2026-12-22).
    ///
    /// A signal's lenses carry the number of their channel (a phase of a timing plan at an offset) in their UV, and their
    /// halos the same number. The number is a place in a table that CitySignals works out, in the order it meets the
    /// junctions. The bake worked its table out from the tile build's trims once the junctions were solved (913 channels in
    /// PC136's logs), the game works its own out from the control trims (904), and nothing told a baked lens so: the plans
    /// between the two lists' first difference and their end have other numbers, and the lens showed another junction's
    /// phase. The traffic reads the game's own table, so it was the traffic that was right.
    ///
    /// Here each baked head gets its number from the game's table as its tile stands up. A head faces its approach exactly
    /// (CitySignals.EmitHead: face = -the approach's direction), so its approach is the one it faces, the nearest across.
    /// Only the numbers change; no vertex moves. Nothing per frame.
    ///
    /// A bake whose tables agree (FIXNEXT 3: CitySignals.Ensure always takes the control trims) leaves nothing to change
    /// here, and this then costs the look-up only. Outside Scripts/City on purpose: that folder is part of the bake's
    /// fingerprint. PSX_SIGNALNUMBERS=0: the numbers stay as baked.
    /// </summary>
    public static class SignalNumbers
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SIGNALNUMBERS") != "0";
        /// <summary>Tools: since the game started: tiles looked at, heads on them, heads given another number, heads whose
        /// approach was not found (they keep theirs), the longest tile's ms.</summary>
        public static int Tiles, Heads, Changed, Lost;
        public static float WorstMs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            CityWorld.TileBuilt -= OnTile;
            CityWorld.TileBuilt += OnTile;
        }

        static void OnTile(CityWorld.TileTiming t)
        {
            // (a tile built live has the numbers of the table that stands: asking for the other one would work the city's out again)
            if (!On || !t.treeFrame || !CityTileCache.On || !CityTileCache.Has(t.tx, t.tz)) return;
            var w = CityWorld.Active;
            if (w == null || w.Map == null || w.NodeTrims == null) return;
            CitySignals.SignalTile st = null;
            foreach (var s in w.LiveSignals) if (s != null && s.tx == t.tx && s.tz == t.tz) { st = s; break; }
            if (st == null || st.lamps == null || !st.lamps.isReadable) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var tile = w.transform.Find("Tile_" + t.tx + "_" + t.tz);
                var lens = tile != null ? tile.Find("SignalLenses") : null;
                var lr = lens != null ? lens.GetComponent<Renderer>() : null;
                var tex = lr != null && lr.sharedMaterial != null ? lr.sharedMaterial.mainTexture : null;
                if (tex == null) return;
                int n = Renumber(st, tile.position, w.Map, w.NodeTrims, tex.height, out int heads, out int lost);
                Tiles++; Heads += heads; Changed += n; Lost += lost;
                if (n > 0) StandHalos(tile, st);
            }
            catch (System.Exception e) { Debug.LogWarning("[SignalNumbers] tile " + t.tx + "," + t.tz + ": its lights keep their baked numbers (" + e.GetType().Name + ": " + e.Message + ")"); }
            WorstMs = Mathf.Max(WorstMs, (float)clock.Elapsed.TotalMilliseconds);
        }

        /// <summary>The halos stand up again: CitySignals notes which channels a tile's halos follow as they are attached.</summary>
        static void StandHalos(Transform tile, CitySignals.SignalTile st)
        {
            var old = tile.Find("SignalHalos");
            if (old == null || st.halos == null) return;
            MaterialPropertyBlock block = null;
            var or = old.GetComponent<Renderer>();
            if (or != null && or.HasPropertyBlock()) { block = new MaterialPropertyBlock(); or.GetPropertyBlock(block); }   // (the tile's fade)
            uint bits = or != null ? RendererBits.Get(or) : 0u;   // (the same with the SRP batcher on: the tile's number)
            Object.DestroyImmediate(old.gameObject);
            CitySignals.Attach(tile.gameObject, new CitySignals.SignalTile { tx = st.tx, tz = st.tz, halos = st.halos, haloLens = st.haloLens });
            var now = tile.Find("SignalHalos");
            if (now == null) return;
            var nr = now.GetComponent<Renderer>();
            if (block != null) nr.SetPropertyBlock(block);
            RendererBits.Copy(bits, nr);
        }

        static readonly List<Vector3> v = new List<Vector3>(), nrm = new List<Vector3>();
        static readonly List<Vector2> uv = new List<Vector2>();

        /// <summary>Gives each head of a baked tile (its lens mesh: three squares of four a head; its halos' codes) its approach's
        /// number in the table that stands. <paramref name="rows"/>: the lens texture's height. Returns the heads changed.</summary>
        public static int Renumber(CitySignals.SignalTile st, Vector3 origin, CityMap map, CityMeshes.Trims trims, int rows, out int heads, out int lost)
        {
            st.lamps.GetVertices(v); st.lamps.GetNormals(nrm); st.lamps.GetUVs(0, uv);
            heads = v.Count / 12; lost = 0;
            int changed = 0;
            bool codes = st.haloLens != null && st.haloLens.Length == heads * 3;
            Table(map, trims);
            for (int h = 0; h < heads; h++)
            {
                int i0 = h * 12;
                var at = origin + (v[i0 + 4] + v[i0 + 6]) * 0.5f;            // the yellow lens's middle
                int ch = ChannelAt(new Vector2(at.x, at.z), new Vector2(nrm[i0].x, nrm[i0].z), out _);
                if (ch < 0) { lost++; continue; }
                float y = (ch + 0.5f) / rows;
                bool other = Mathf.Abs(uv[i0].y - y) > 0.25f / rows || (codes && st.haloLens[h * 3] >> 2 != ch);
                if (!other) continue;
                changed++;
                for (int i = i0; i < i0 + 12; i++) uv[i] = new Vector2(uv[i].x, y);
                if (codes) for (int k = 0; k < 3; k++) st.haloLens[h * 3 + k] = (ushort)(ch << 2 | st.haloLens[h * 3 + k] & 3);
            }
            if (changed > 0) st.lamps.SetUVs(0, uv);
            return changed;
        }

        // ---- the approaches of the table that stands, by place ----
        struct App { public Vector2 at, u; public int channel; }
        const float CellM = 128f, ReachM = 110f;
        static object tableOf;
        static readonly Dictionary<long, List<App>> grid = new Dictionary<long, List<App>>();
        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        static void Table(CityMap map, CityMeshes.Trims trims)
        {
            var all = CitySignals.All(map, trims);
            if (ReferenceEquals(all, tableOf)) return;
            tableOf = all;
            grid.Clear();
            foreach (var j in all)
            {
                if (!j.signal) continue;
                foreach (var a in j.approaches)
                {
                    long k = Key(Mathf.FloorToInt(a.at.x / CellM), Mathf.FloorToInt(a.at.y / CellM));
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<App>();
                    l.Add(new App { at = a.at, u = a.u, channel = a.channel });
                }
            }
        }

        /// <summary>The channel of the approach a head at <paramref name="p"/> facing <paramref name="face"/> belongs to (-1: none);
        /// <paramref name="off"/>: how far its facing is from the approach's (0: the same line). After <see cref="Renumber"/>.</summary>
        public static int ChannelAt(Vector2 p, Vector2 face, out float off)
        {
            int ch = -1; float best = float.MaxValue; off = 9f;
            int cx = Mathf.FloorToInt(p.x / CellM), cy = Mathf.FloorToInt(p.y / CellM);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int y = cy - 1; y <= cy + 1; y++)
                {
                    if (!grid.TryGetValue(Key(x, y), out var l)) continue;
                    foreach (var a in l)
                    {
                        float d = (face + a.u).magnitude;
                        if (d > 0.2f) continue;
                        var q = p - a.at;
                        float along = Vector2.Dot(q, a.u), across = Mathf.Abs(q.x * a.u.y - q.y * a.u.x);
                        if (along < -12f || along > ReachM || across > 45f) continue;
                        // its facing first (a hundredth is 0.6 degrees: 5 m), then across its lanes, then the nearer bar
                        float cost = d * 500f + across + Mathf.Abs(along) * 0.2f;
                        if (cost < best) { best = cost; ch = a.channel; off = d; }
                    }
                }
            return ch;
        }
    }
}

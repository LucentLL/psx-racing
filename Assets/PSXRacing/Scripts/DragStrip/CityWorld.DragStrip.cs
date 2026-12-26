using System;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE DRAG STRIP'S GROUND (dragstrip-1225). The city's files stay as they were baked, and nothing in Scripts/City knows of the strip.
    /// The 18 tiles it stands on are read by the strip itself, cleared on a worker (<see cref="DragCut"/>) and laid into <c>baked</c>, the
    /// list the city takes its read tiles from; from there they are made, cooked and stood up like any other tile, in the same shares of a
    /// frame. A tile that had to stand at once (a car set down on it, the ring at the start) stands as the city has it for as long as its
    /// cleared one is not ready, then the two change places within a frame, before it is drawn.
    /// Nothing here runs while the strip's row is off.
    /// </summary>
    public partial class CityWorld
    {
        internal sealed class OwnTile
        {
            public int tx, tz;
            internal long key;
            internal object hand;                       // the BakedLoad of it that lies in the city's list
            internal CityTileCache.Decoded ready;       // read and cleared, not handed over yet
            internal bool reading;
            internal GameObject stood;                  // what stands of it, as last seen
            /// <summary>The cleared tile stands.</summary>
            public bool ours;
            /// <summary>Seconds it has stood uncleared.</summary>
            public float wrong;
        }

        internal static OwnTile[] OwnTiles(Vector2Int[] at)
        {
            var T = new OwnTile[at.Length];
            for (int i = 0; i < T.Length; i++) T[i] = new OwnTile { tx = at[i].x, tz = at[i].y, key = Key(at[i].x, at[i].y) };
            return T;
        }

        /// <summary>Tiles further out than the city's ring at which a cleared tile is made ready.</summary>
        const int OwnAhead = 5;
        /// <summary>Tiles that changed places with their cleared one since the start (the tools).</summary>
        internal static int OwnSwaps;

        /// <summary>Before the city's own Update: a site tile the city is about to read is there already.</summary>
        internal void HandTiles(OwnTile[] T)
        {
            if (player == null || Map == null) return;
            var p = player.position; float ts = CityMeshes.TileSize;
            int ptx = Mathf.FloorToInt(p.x / ts), ptz = Mathf.FloorToInt(p.z / ts);
            foreach (var t in T)
            {
                if (live.ContainsKey(t.key)) continue;
                int r = Mathf.Max(Mathf.Abs(t.tx - ptx), Mathf.Abs(t.tz - ptz));
                if (baked.TryGetValue(t.key, out var bl)) { if (ReferenceEquals(bl, t.hand)) continue; Cancel(t.key, bl); }
                else if (r > ring) { t.hand = null; if (r <= ring + OwnAhead) ReadOwn(t); else if (t.ready != null) { t.ready.Release(); t.ready = null; } continue; }
                float cx = (t.tx + 0.5f) * ts - p.x, cz = (t.tz + 0.5f) * ts - p.z;
                Hand(t, BuildAhead ? Mathf.Sqrt(cx * cx + cz * cz) / 50f : cx * cx + cz * cz);
            }
        }

        void Hand(OwnTile t, float need)
        {
            var bl = new BakedLoad { tx = t.tx, tz = t.tz, need = need, stage = t.ready != null ? 1 : 0, dec = t.ready };
            baked[t.key] = bl; t.hand = bl; t.ready = null;
            if (bl.stage == 0) ReadOwn(t);
        }

        void ReadOwn(OwnTile t)
        {
            if (t.reading || t.ready != null) return;
            t.reading = true;
            string folder = CityTileCache.Dir; bool trees = BakedTrees && CityTileCache.TreesOn; int gen = DragCut.Generation;
            CityTileCache.Decoded dec = null;
            CityWorker.Run(() => dec = DragCut.Read(folder, t.tx, t.tz, trees), () =>
            {
                t.reading = false;
                if (dec == null || dec.error != null || gen != DragCut.Generation || this == null) { dec?.Release(); return; }   // (DragCut says why, and the strip closes)
                if (t.hand is BakedLoad bl && !bl.dropped && bl.stage == 0) { bl.dec = dec; bl.stage = 1; }
                else { t.ready?.Release(); t.ready = dec; }
            });
        }

        /// <summary>After the city's Update, before the picture: which site tiles stand cleared; one that does not changes places. True when
        /// all that stand are cleared.</summary>
        internal bool SettleTiles(OwnTile[] T, float dt)
        {
            bool all = true;
            foreach (var t in T)
            {
                if (!live.TryGetValue(t.key, out var tile) || tile.go == null) { t.stood = null; t.ours = false; t.wrong = 0f; continue; }
                if (t.stood != tile.go)
                {
                    t.stood = tile.go; t.wrong = 0f;
                    t.ours = t.hand is BakedLoad bl && !bl.dropped && bl.stage == 3 && !baked.ContainsKey(t.key);
                    t.hand = null;
                }
                if (t.ours) continue;
                if (t.ready == null) { ReadOwn(t); t.wrong += dt; all = false; continue; }
                DropTile(t.key);
                Hand(t, 0f);
                EnsureTile(t.tx, t.tz); PlantTrees(t.key);
                t.hand = null; OwnSwaps++;
                if (live.TryGetValue(t.key, out tile)) { t.stood = tile.go; t.ours = true; t.wrong = 0f; }
            }
            return all;
        }

        /// <summary>The strip closes or another city comes: what is in hand goes back.</summary>
        internal static void ForgetTiles(OwnTile[] T)
        {
            if (T == null) return;
            foreach (var t in T) { t.ready?.Release(); t.ready = null; t.hand = null; t.stood = null; t.ours = false; t.wrong = 0f; }
        }
    }
}

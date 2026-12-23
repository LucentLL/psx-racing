using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CITY POP-IN (city-popin, 2026-10-28; owner, with NFS 2015 frames as the
    /// bar: "Buildings pop into existence slowly as you approach"). One small
    /// table every city draw reads in PSX/Lit (<c>_TileFade</c>, the
    /// <c>_PSXTileFadeTex</c> global): a texel per 256 m tile, 32 x 32 tiles
    /// wrapped (8 km - the live ring and the far buildings round it never span
    /// half of it), four shares:
    ///   r  a LIVE tile's buildings in (its far-building proxies out): 0 while
    ///      the tile is not built, up to 1 over <see cref="FadeSeconds"/> once
    ///      it stands up;
    ///   g  its other objects in (ground, roads, props, lamps): 1 while it is
    ///      not built (a stray object reads it whole), 0 to 1 as it stands up;
    ///   b  its tree frame in (trees, signs, poles, signals: planted a frame or
    ///      more after it stood up);
    ///   a  its far-building proxies in (CityProxies): 0 where no proxy layer
    ///      draws it, up to 1 as one enters range.
    /// The shader's dither is one pattern for both sides of each hand-over, so
    /// the proxy and the tile's own copy of a building share its pixels and
    /// never fight in depth while they swap. Edit mode (the tools' shots) never
    /// fades: every share is set whole at once.
    /// </summary>
    public static class CityTileFade
    {
        public const int N = 32;
        /// <summary>A tile, a tree frame or a proxy chunk fades in over this.</summary>
        public const float FadeSeconds = 0.5f;
        /// <summary>PSX_CITY_FADE=0 in a tool's environment: every share is set
        /// whole at once in play too (the A/B: the old pop).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CITY_FADE") != "0";

        public const int R = 0, G = 1, B = 2, A = 3;
        /// <summary>The _TileFade modes (PSX/Lit).</summary>
        public const float ModeObject = 1f, ModeProxy = 2f, ModeTreeFrame = 3f, ModeBuildings = 4f, ModeSkyline = 5f;

        public static readonly int TexId = Shader.PropertyToID("_PSXTileFadeTex");
        public static readonly int OnId = Shader.PropertyToID("_PSXTileFadeOn");
        public static readonly int ModeId = Shader.PropertyToID("_TileFade");

        static Texture2D tex;
        static Color32[] px;
        static bool dirty;
        struct Ramp { public int i, ch; public float t0; }
        static readonly List<Ramp> ramps = new List<Ramp>(64);
        /// <summary>Bumped whenever a tile's buildings share (r) reaches 1:
        /// the skyline re-reads which towers its live tiles draw then.</summary>
        public static int BuildingsVersion { get; private set; }

        static int Index(int tx, int tz) => ((tz % N + N) % N) * N + ((tx % N + N) % N);

        // ---- ONE WORLD'S TABLE, ONE TILE AN ENTRY (round FLICKER-1214, 2026-12-14) ----
        // The table is static and wrapped: an entry is shared by every tile 32 tiles apart, and by every world
        // the process ever makes. An entry that says DOWN (r 0, g 1: "its far proxies draw it near") under a tile
        // that is UP has the far copy of every building in it drawn on top of the tile's own, the two tied in
        // depth, for as long as the tile lives (the owner's flickering shed on I-485 is that state: his second
        // screenshot holds the far copy and the tile's own office corner in one frame).
        //   * THE WRAP: a tile dropped AFTER a tile 32 tiles from it stood up wrote DOWN into that tile's entry -
        //     a jump of about 8.2 km (the debug map's teleport stands the new 3 x 3 up, and the next frame
        //     drops the old ring over it; a rival's ring in a long race). Each entry now remembers the tile it
        //     stands for, and a drop of any other tile leaves it alone.
        //   * TWO WORLDS: a world that is not the latest writes nothing (Begin gives each its GENERATION and a
        //     clean table). On a race RETRY the old world was measured to go before the new one began (no write
        //     refused): this half is a guard, not a fault seen.
        // PSX_CITY_FADEGUARD=0: as before.
        public static bool Guard = System.Environment.GetEnvironmentVariable("PSX_CITY_FADEGUARD") != "0";
        const long NoTile = long.MinValue;
        static long[] keyAt;
        static long KeyOf(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);
        /// <summary>The latest world's stamp (0: none yet).</summary>
        public static int Generation { get; private set; }
        /// <summary>Writes refused since load: a stale world's, and a drop of a tile that does not own its entry.</summary>
        public static int RefusedStale { get; private set; }
        public static int RefusedAlias { get; private set; }

        /// <summary>A new city world: the table clean, whatever an earlier one left in it. Returns its stamp,
        /// which it hands back with every write (<see cref="Mine"/>).</summary>
        public static int Begin()
        {
            Ensure();
            Generation++;
            if (!Guard) return Generation;
            for (int k = 0; k < px.Length; k++) { px[k] = new Color32(0, 255, 255, 0); keyAt[k] = NoTile; }
            ramps.Clear();
            dirty = true;
            Flush();
            return Generation;
        }

        /// <summary>Is <paramref name="gen"/> the latest world (or the guard off)? A world asks before it writes.</summary>
        public static bool Mine(int gen)
        {
            if (!Guard || gen == Generation) return true;
            RefusedStale++;
            return false;
        }

        /// <summary>The table, made once and handed to every shader.</summary>
        public static void Ensure()
        {
            if (tex == null)
            {
                tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true)
                {
                    name = "CityTileFade", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat,
                    hideFlags = HideFlags.HideAndDontSave, anisoLevel = 0,
                };
                px = new Color32[N * N];
                keyAt = new long[N * N];
                for (int k = 0; k < px.Length; k++) { px[k] = new Color32(0, 255, 255, 0); keyAt[k] = NoTile; }
                ramps.Clear();
                dirty = true;
            }
            Shader.SetGlobalTexture(TexId, tex);
            Flush();
        }

        static bool Fades => On && Application.isPlaying;

        static void Put(int i, int ch, byte v)
        {
            var c = px[i];
            byte old = ch == R ? c.r : ch == G ? c.g : ch == B ? c.b : c.a;
            if (old == v) return;
            if (ch == R) c.r = v; else if (ch == G) c.g = v; else if (ch == B) c.b = v; else c.a = v;
            px[i] = c;
            dirty = true;
        }

        static void Cancel(int i, int ch)
        {
            for (int k = ramps.Count - 1; k >= 0; k--)
                if (ramps[k].i == i && ramps[k].ch == ch) ramps.RemoveAt(k);
        }

        /// <summary>Set a share whole (no fade).</summary>
        public static void Set(int tx, int tz, int ch, float v)
        {
            if (px == null) Ensure();
            int i = Index(tx, tz);
            Cancel(i, ch);
            Put(i, ch, (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f));
            if (ch == R && v >= 1f) BuildingsVersion++;
        }

        /// <summary>Fade a share in from 0 (whole at once in edit mode, or
        /// with PSX_CITY_FADE=0).</summary>
        public static void FadeIn(int tx, int tz, int ch)
        {
            if (px == null) Ensure();
            if (!Fades) { Set(tx, tz, ch, 1f); return; }
            int i = Index(tx, tz);
            Cancel(i, ch);
            Put(i, ch, 0);
            ramps.Add(new Ramp { i = i, ch = ch, t0 = PictureClock.Arrivals });
        }

        public static float Get(int tx, int tz, int ch)
        {
            if (px == null) return ch == R || ch == A ? 0f : 1f;
            var c = px[Index(tx, tz)];
            return (ch == R ? c.r : ch == G ? c.g : ch == B ? c.b : c.a) / 255f;
        }

        /// <summary>A tile stood up: its buildings and objects fade in
        /// (<paramref name="fade"/> false: whole now - the tile under a car,
        /// a tool's ring).</summary>
        public static void TileUp(int tx, int tz, bool fade)
        {
            if (px == null) Ensure();
            keyAt[Index(tx, tz)] = KeyOf(tx, tz);   // (FLICKER-1214) the entry is this tile's
            if (fade) { FadeIn(tx, tz, R); FadeIn(tx, tz, G); }
            else { Set(tx, tz, R, 1f); Set(tx, tz, G, 1f); }
        }

        /// <summary>(FLICKER-1214) Another tile owns this tile's entry (the wrap): a write for it is refused.</summary>
        static bool Foreign(int tx, int tz)
        {
            if (!Guard || keyAt == null) return false;
            long k = keyAt[Index(tx, tz)];
            if (k == NoTile || k == KeyOf(tx, tz)) return false;
            RefusedAlias++;
            return true;
        }

        /// <summary>Its tree frame was planted.</summary>
        public static void TreesUp(int tx, int tz, bool fade)
        {
            if (Foreign(tx, tz)) return;
            if (fade) FadeIn(tx, tz, B); else Set(tx, tz, B, 1f);
        }

        /// <summary>A tile dropped: its proxies draw it near again.</summary>
        public static void TileDown(int tx, int tz)
        {
            if (Foreign(tx, tz)) return;
            if (keyAt != null) keyAt[Index(tx, tz)] = NoTile;
            Set(tx, tz, R, 0f); Set(tx, tz, G, 1f); Set(tx, tz, B, 1f);
        }

        /// <summary>(FLICKER-1214, the flicker check) The entry of a tile says DOWN (no building share, no fade running).</summary>
        public static bool SaysDown(int tx, int tz)
        {
            if (px == null) return true;
            int i = Index(tx, tz);
            if (px[i].r != 0) return false;
            foreach (var rp in ramps) if (rp.i == i && rp.ch == R) return false;
            return true;
        }

        /// <summary>Advance the fades and upload what changed (once a frame).</summary>
        public static void Tick()
        {
            if (px == null) return;
            if (ramps.Count > 0)
            {
                float now = PictureClock.Arrivals;
                for (int k = ramps.Count - 1; k >= 0; k--)
                {
                    var rp = ramps[k];
                    float t = Fades ? (now - rp.t0) / FadeSeconds : 1f;
                    if (t >= 1f)
                    {
                        Put(rp.i, rp.ch, 255);
                        if (rp.ch == R) BuildingsVersion++;
                        ramps.RemoveAt(k);
                    }
                    else Put(rp.i, rp.ch, (byte)Mathf.Clamp(Mathf.RoundToInt(t * 255f), 1, 254));
                }
            }
            Flush();
        }

        static void Flush()
        {
            if (!dirty || tex == null) return;
            dirty = false;
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }

        /// <summary>The proxies draw (1) or not (0: fog, off): a tile's own
        /// buildings then run out to the far plane wherever they are.</summary>
        public static void SetProxiesOn(bool on) => Shader.SetGlobalVector(OnId, new Vector4(on ? 1f : 0f, 0f, 0f, 0f));

        // ---- the per-renderer switch ----
        static MaterialPropertyBlock mpb;
        /// <summary>Put <paramref name="r"/> in a fade mode, keeping whatever else it says about itself. A mesh says it
        /// with a number of its own while the SRP batcher is on (RendererBits: per-draw data): a block takes the renderer
        /// off the batcher, and this is every renderer of the city. Batcher off, the phone, or not a mesh: the block.</summary>
        public static void Mark(Renderer r, float mode)
        {
            if (r == null) return;
            if (RendererBits.Set(r, RendererBits.FadeMask, (uint)Mathf.RoundToInt(mode))) return;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetFloat(ModeId, mode);
            RendererBits.SetBlock(r, mpb);
        }

        /// <summary>The fade mode of a renderer (0: none of its own).</summary>
        public static float ModeOf(Renderer r)
        {
            if (r == null) return 0f;
            uint b = RendererBits.Get(r) & RendererBits.FadeMask;
            if (b != 0u || !r.HasPropertyBlock()) return b;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            return mpb.GetFloat(ModeId);
        }

        /// <summary>Every renderer under <paramref name="root"/> not yet in a
        /// mode: <paramref name="mode"/> (the buildings' child its own).</summary>
        public static void MarkTile(GameObject root, float mode, string buildingsChild)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (ModeOf(r) > 0.5f) continue;
                Mark(r, buildingsChild != null && r.gameObject.name == buildingsChild ? ModeBuildings : mode);
            }
        }
    }
}

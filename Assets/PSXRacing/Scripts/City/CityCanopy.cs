using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// How much of the ground is under tree canopy, everywhere in Charlotte
    /// (plan WP-08): the USDA Forest Service's NLCD Tree Canopy Cover for 2024
    /// (public domain), averaged onto the DEM's own 60 m lattice by
    /// tools/city/canopy.mjs into Resources/charlotte_canopy.bytes. The owner
    /// chose PRESENT DAY for everything but the cars, so it is the latest full
    /// year, not a 1999 band.
    ///
    /// Its own file rather than a section of charlotte_city.bytes: the road
    /// export is rewritten by the lines release, and this is not derived from
    /// the roads. PCAN v1: u32 'PCAN' | i32 1 | u32 nx, nz | f32 x0, z0, cell
    /// | u16 year | u16 steps | nx*nz u8 (row z0 first); a value v is canopy
    /// v / steps. A cell is centred on its lattice node, as a DEM cell is.
    /// </summary>
    public static class CityCanopy
    {
        const uint Magic = 0x4E414350;   // "PCAN"
        static bool tried;
        static int nx, nz, steps = 100;
        static float x0, z0, cell = 60f;
        static byte[] grid;

        /// <summary>The survey year the grid holds (0 without one).</summary>
        public static int Year { get; private set; }
        public static bool Loaded { get { Ensure(); return grid != null; } }
        public static float CellM { get { Ensure(); return cell; } }

        static void Ensure()
        {
            if (tried) return;
            if (!CharlotteData.Ready) return;   // not yet downloaded: try again later, never cache the miss
            tried = true;
            var ta = CharlotteData.Load("charlotte_canopy");
            if (ta == null) { Debug.LogWarning("[City] charlotte_canopy.bytes missing - no canopy trees (tools/city/canopy.mjs --out Assets/PSXRacing/Resources)"); return; }
            byte[] bytes = ta.bytes;
            Resources.UnloadAsset(ta);
            Load(bytes);
        }

        /// <summary>Install a grid from PCAN bytes (Resources today, a
        /// separately downloaded Charlotte file later). False on a bad file.</summary>
        public static bool Load(byte[] bytes)
        {
            tried = true;
            if (bytes == null || bytes.Length < 32) { Debug.LogError("[City] charlotte_canopy.bytes: too short"); return false; }
            int w, h, st, yr;
            float ox, oz, c;
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadUInt32() != Magic) { Debug.LogError("[City] charlotte_canopy.bytes: bad magic"); return false; }
                if (r.ReadInt32() != 1) { Debug.LogError("[City] charlotte_canopy.bytes: not version 1"); return false; }
                w = r.ReadInt32(); h = r.ReadInt32();
                ox = r.ReadSingle(); oz = r.ReadSingle(); c = r.ReadSingle();
                yr = r.ReadUInt16(); st = r.ReadUInt16();
            }
            if (w < 2 || h < 2 || !(c > 0f) || st <= 0 || 32 + (long)w * h != bytes.Length)
            {
                Debug.LogError($"[City] charlotte_canopy.bytes: header says {w} x {h} but holds {bytes.Length - 32} bytes");
                return false;
            }
            var g = new byte[w * h];
            System.Buffer.BlockCopy(bytes, 32, g, 0, g.Length);
            nx = w; nz = h; x0 = ox; z0 = oz; cell = c; steps = st; Year = yr;
            grid = g;
            return true;
        }

        /// <summary>The canopy fraction (0..1) of the 60 m cell a world point
        /// is in: the nearest lattice node's value, so every point of one cell
        /// reads the same number (what the tree pass plants against). 0 off
        /// the grid or without it.</summary>
        public static float CellFraction(float x, float z)
        {
            Ensure();
            if (grid == null) return 0f;
            x /= CityMap.LayoutScale; z /= CityMap.LayoutScale;
            int ix = Mathf.RoundToInt((x - x0) / cell), iz = Mathf.RoundToInt((z - z0) / cell);
            if (ix < 0 || iz < 0 || ix >= nx || iz >= nz) return 0f;
            return grid[iz * nx + ix] / (float)steps;
        }

        // ------------------------------------------------------------------
        //  THE FOREST CLASS (trees-1214 round 2; owner 12-14: "Yes download
        //  tree map data"): what kind of wood stands in a canopy cell, from
        //  the USGS NLCD 2021 land cover on the same 60 m lattice
        //  (Resources/charlotte_landclass.bytes, 2 bits a cell, 186 kB):
        //  0 no forest, 1 deciduous (and woody wetland), 2 evergreen, 3 mixed.
        //  A cell is forest when 4 of 9 points in it are. The planting reads
        //  it for the pine share and for where a wood meets a road's edge.
        //  Credit: Tree canopy and land cover data: USDA Forest Service and
        //  U.S. Geological Survey (MRLC). Public domain.
        //  PLCL v1: u32 'PLCL' | i32 1 | u32 nx, nz | f32 x0, z0, cell |
        //  u16 year | u16 bits (2) | ceil(nx*nz/4) bytes, cell i in byte
        //  i >> 2 at bit (i & 3) * 2.
        // ------------------------------------------------------------------
        static bool clsTried;
        static byte[] cls;
        static int cnx, cnz;
        static float cx0, cz0, ccell = 60f;
        public const int ClassNone = 0, ClassDeciduous = 1, ClassEvergreen = 2, ClassMixed = 3;

        /// <summary>The forest class layer is there (without it every cell reads <see cref="ClassNone"/>).</summary>
        public static bool ClassLoaded { get { EnsureClass(); return cls != null; } }

        static void EnsureClass()
        {
            if (clsTried) return;
            if (!CharlotteData.Ready) return;
            clsTried = true;
            var ta = CharlotteData.Load("charlotte_landclass");
            if (ta == null) return;
            byte[] b = ta.bytes;
            Resources.UnloadAsset(ta);
            if (b == null || b.Length < 32 || System.BitConverter.ToUInt32(b, 0) != 0x4C434C50 || System.BitConverter.ToInt32(b, 4) != 1) { Debug.LogError("[City] charlotte_landclass.bytes: bad header"); return; }
            int w = System.BitConverter.ToInt32(b, 8), h = System.BitConverter.ToInt32(b, 12);
            if (w < 2 || h < 2 || 32 + ((long)w * h + 3) / 4 != b.Length) { Debug.LogError("[City] charlotte_landclass.bytes: its size is not its header's"); return; }
            cnx = w; cnz = h; cx0 = System.BitConverter.ToSingle(b, 16); cz0 = System.BitConverter.ToSingle(b, 20); ccell = System.BitConverter.ToSingle(b, 24);
            var g = new byte[b.Length - 32];
            System.Buffer.BlockCopy(b, 32, g, 0, g.Length);
            cls = g;
        }

        /// <summary>The forest class of the cell a world point is in (0 none, 1 deciduous, 2 evergreen, 3 mixed).</summary>
        public static int ForestClass(float x, float z)
        {
            EnsureClass();
            if (cls == null) return ClassNone;
            x /= CityMap.LayoutScale; z /= CityMap.LayoutScale;
            int ix = Mathf.RoundToInt((x - cx0) / ccell), iz = Mathf.RoundToInt((z - cz0) / ccell);
            if (ix < 0 || iz < 0 || ix >= cnx || iz >= cnz) return ClassNone;
            int i = iz * cnx + ix;
            return (cls[i >> 2] >> ((i & 3) * 2)) & 3;
        }

        /// <summary>The canopy fraction at a point, bilinear between the
        /// lattice nodes (for the audit's truth along a road).</summary>
        public static float Fraction(float x, float z)
        {
            Ensure();
            if (grid == null) return 0f;
            x /= CityMap.LayoutScale; z /= CityMap.LayoutScale;
            float fx = (x - x0) / cell, fz = (z - z0) / cell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, nx - 2), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, nz - 2);
            float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
            float a = grid[iz * nx + ix], b = grid[iz * nx + ix + 1], c = grid[(iz + 1) * nx + ix], d = grid[(iz + 1) * nx + ix + 1];
            return ((a * (1f - tx) + b * tx) * (1f - tz) + (c * (1f - tx) + d * tx) * tz) / steps;
        }
    }
}

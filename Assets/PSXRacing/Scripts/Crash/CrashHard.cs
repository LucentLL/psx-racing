using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT OF A CAR'S SHEET IS NO SHEET METAL (owner, 12-28: "Unrealistic damage stretching, especially of lights"). Most shells
    /// are one welded skin, lamps and plate and all; the mesh cannot tell a lamp from the panel round it, the paint mask can.
    /// Resources/CrashHard.bytes, written by tools/carmodels/crashhard.py from the masks the paint shader reads (those textures
    /// are not readable in a player). Read once, on the main thread; a sheet is asked on the crash's worker.
    /// </summary>
    public sealed class CrashHard
    {
        public const byte Metal = 0, Piece = 1, Trim = 2, Pane = 3;
        const byte Lamp = 4;      // (a Piece that lights up)
        int w, h;
        byte[] kind;

        /// <summary>What lies at this place of the sheet.</summary>
        public byte At(Vector2 uv) { byte k = Raw(uv); return k == Lamp ? Piece : k; }
        /// <summary>...and is there a bulb behind it.</summary>
        public bool Lit(Vector2 uv) => Raw(uv) == Lamp;

        byte Raw(Vector2 uv)
        {
            int x = (int)((uv.x - Mathf.Floor(uv.x)) * w), y = (int)((uv.y - Mathf.Floor(uv.y)) * h);
            return kind[Mathf.Min(y, h - 1) * w + Mathf.Min(x, w - 1)];
        }

        static byte[] file;
        static Dictionary<string, int> where;      // a shell's name -> its first run in the file
        static string lastKey; static CrashHard last;
        /// <summary>This shell's sheet, or null (no mask: nothing on it is known to be hard).</summary>
        public static CrashHard For(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key == lastKey) return last;
            if (file == null) { var t = Resources.Load<TextAsset>("CrashHard"); Read(t != null ? t.bytes : Array.Empty<byte>()); if (t != null) Resources.UnloadAsset(t); }
            lastKey = key; last = where.TryGetValue(key, out int at) ? new CrashHard(at) : null;      // (one kept: a car's meshes are read one after the other)
            return last;
        }

        CrashHard(int i)
        {
            w = BitConverter.ToUInt16(file, i); h = BitConverter.ToUInt16(file, i + 2);
            int end = i + 8 + BitConverter.ToInt32(file, i + 4);
            kind = new byte[w * h];
            i += 8;
            for (int at = 0; i < end; i += 2)
            {
                int v = BitConverter.ToUInt16(file, i); byte q = (byte)(v >> 13);
                for (int left = (v & 0x1fff) + 1; left > 0 && at < kind.Length; left--) kind[at++] = q;
            }
        }

        /// <summary>The table's bytes (a bench reads the file itself).</summary>
        public static void Read(byte[] b)
        {
            file = b; where = new Dictionary<string, int>(); lastKey = null;
            if (b.Length < 8 || b[0] != 'H' || b[1] != 'A' || b[2] != 'R' || b[3] != 'D' || BitConverter.ToUInt16(b, 4) != 2) return;
            int n = BitConverter.ToUInt16(b, 6), i = 8;
            for (int c = 0; c < n; c++)
            {
                int l = b[i++]; var name = new char[l];
                for (int q = 0; q < l; q++) name[q] = (char)b[i++];
                where[new string(name)] = i;
                i += 8 + BitConverter.ToInt32(b, i + 4);
            }
        }
    }
}

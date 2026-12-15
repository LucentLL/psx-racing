using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ROUND MENUS-1214 PART B (owner, 2026-12-14: "Dealership websites should
    /// have visuals and information of cars"; after PC122: "I don't see
    /// previews of the cars like the Gran Turismo screenshot reference on
    /// dealership web pages"). One switch, a LAB row ("dealerpics"): ON = the
    /// dealer's site is a line-up of cards with a picture of each car, and a
    /// page for one car at a time; OFF = the text table.
    /// </summary>
    public static class DealerPics
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_DEALERPICS") != "0";
    }

    /// <summary>
    /// A still picture of a catalog car: the model the game gives the player
    /// for it (CarModelLibrary.LoadFor), in its factory paint, at the
    /// showroom's three-quarter on its dark floor - CarViewer.Snapshot, the
    /// picture NEW GAME's three lanes already use (320 x 200).
    ///
    /// RENDERED WHEN FIRST ASKED FOR AND KEPT, not baked at build time: the
    /// model behind a catalog row changes with every car delivery, and a baked
    /// sheet would show last week's stand-in. A picture is one render of one
    /// shell; a page asks for one a frame (LifeHomeScreen.DealerSite.cs), so a
    /// page opens at once and its pictures arrive like a 1999 page's do.
    /// The cache holds the last <see cref="Cap"/> (256 KB each).
    /// </summary>
    public static class CarPics
    {
        public const int Cap = 48;
        static readonly Dictionary<string, RenderTexture> cache = new Dictionary<string, RenderTexture>();
        static readonly List<string> order = new List<string>();   // oldest first

        /// <summary>For the checks: pictures rendered since the last Clear, and what they cost.</summary>
        public static int Rendered;
        public static double LastMs, MaxMs, TotalMs;
        public static int Count => cache.Count;

        /// <summary>The picture if it is already made, else null (nothing is rendered).</summary>
        public static Texture Cached(CarSpec spec)
        {
            if (spec == null || spec.id == null) return null;
            if (!cache.TryGetValue(spec.id, out var rt)) return null;
            if (rt == null || !rt.IsCreated()) { cache.Remove(spec.id); order.Remove(spec.id); return null; }
            order.Remove(spec.id);
            order.Add(spec.id);
            return rt;
        }

        /// <summary>The picture, rendered now if it has to be. Null when the car has no model.</summary>
        public static Texture Get(CarViewer viewer, CarSpec spec)
        {
            var have = Cached(spec);
            if (have != null) return have;
            if (viewer == null || spec == null || spec.id == null) return null;
            if (CarModelLibrary.LoadFor(spec) == null) return null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rt = viewer.Snapshot(spec);
            sw.Stop();
            if (rt == null) return null;
            LastMs = sw.Elapsed.TotalMilliseconds;
            MaxMs = Math.Max(MaxMs, LastMs);
            TotalMs += LastMs;
            Rendered++;
            rt.name = "CarPic_" + spec.id;
            cache[spec.id] = rt;
            order.Add(spec.id);
            while (order.Count > Cap)
            {
                string old = order[0];
                order.RemoveAt(0);
                if (cache.TryGetValue(old, out var dead)) { cache.Remove(old); Kill(dead); }
            }
            return rt;
        }

        public static void Clear()
        {
            foreach (var kv in cache) Kill(kv.Value);
            cache.Clear();
            order.Clear();
            Rendered = 0;
            LastMs = MaxMs = TotalMs = 0.0;
        }

        static void Kill(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(rt); else UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}

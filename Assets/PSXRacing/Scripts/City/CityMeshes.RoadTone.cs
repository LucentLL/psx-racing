using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  A ROAD'S SURFACE IS NO LOTTERY (GROUND, 2026-12-29)
        //
        //  Old or new asphalt was drawn from the coordinates of a road's westernmost point, so every new street file drew the whole
        //  city again: I-485 turned black in the bakes of 12-28 without anybody asking for it. Resources/charlotte_roadtone.bytes
        //  ("RTON" v2, tools/city/road_tone.py) holds
        //   - every street's surface as it stands in the game today, by name and place: a road takes the age of the pieces of its
        //     own name nearest to it (the longer length wins, one road one age); a road that is new to the city draws from its name;
        //   - the freeways and their ramps as the county's overhead photos show them: pale concrete, worn gray asphalt, new dark
        //     asphalt. That surface is set on the piece itself: an age drawn at a merge has no say in it (an asphalt ramp beside
        //     a concrete freeway would have turned black).
        //  Off unless PSX_CITY_ROADTONE=1. PSX_ROADTONE_DUMP=file writes today's list.
        // ==================================================================
        static readonly bool RoadToneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ROADTONE") == "1";
        static readonly string RoadToneDump = System.Environment.GetEnvironmentVariable("PSX_ROADTONE_DUMP");
        const float RtNear = 400f, RtNearLink = 60f, RtFree = 80f, RtRamp = 25f; const byte RtIsRamp = 16;
        static readonly Dictionary<int, Surface> rtSurface = new Dictionary<int, Surface>();   // freeway and ramp pieces: the surface of the photo

        static uint RtKey(CityMap.Edge e)
        {
            string k = e.link ? "#ramp" : string.IsNullOrEmpty(e.name) ? "#none" : RoadKey(e.name);
            unchecked { uint h = 2166136261u; foreach (char c in k) { h ^= c; h *= 16777619u; } return h; }
        }
        static Vector2 RtMid(CityMap.Edge e) => e.PointAt(e.length * 0.5f);

        /// <summary>A seed near the given one that draws the wanted age.</summary>
        static Vector2 RtSeed(Vector2 s, bool fresh) { for (int k = 0; k < 400 && IsFresh(s) != fresh; k++) s.x += 0.01f + 0.001f * k; return s; }

        /// <summary>After the groups of one age are formed: gives every group the age its road has today, the freeways the surface of the photos.</summary>
        static void RtApply(CityMap map, Vector2[] seed)
        {
            rtSurface.Clear();
            if (!string.IsNullOrEmpty(RoadToneDump))
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture; var o = new System.Text.StringBuilder("piece\tkey\tx\tz\tclass\tramp\tfresh\tfeet\tname\n");
                foreach (var e in map.edges) { if (!e.hasAgeSeed) continue; var p = RtMid(e); o.Append(string.Format(inv, "{0}\t{1}\t{2:0.00}\t{3:0.00}\t{4}\t{5}\t{6}\t{7:0}\t{8}\n", e.index, RtKey(e), p.x, p.y, e.cls, e.link ? 1 : 0, IsFresh(seed[e.index]) ? 1 : 0, e.length * 3.28084f, e.name)); }
                System.IO.File.WriteAllText(RoadToneDump, o.ToString());
            }
            if (!RoadToneOn) return; var ta = Resources.Load<TextAsset>("charlotte_roadtone"); if (ta == null) { Debug.LogWarning("[City] charlotte_roadtone.bytes is missing: the surfaces are drawn as before"); return; }
            var by = new Dictionary<uint, List<Vector3>>(); var free = new List<(Vector2 p, float hdg, byte kind)>();
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
            {
                if (r.ReadUInt32() != 0x4E4F5452u || r.ReadInt32() != 2) { Debug.LogWarning("[City] charlotte_roadtone.bytes not used: not a RTON v2 file"); return; }
                for (int n = r.ReadInt32(); n > 0; n--) { uint k = r.ReadUInt32(); float x = r.ReadSingle(), z = r.ReadSingle(); byte f = r.ReadByte(); if (!by.TryGetValue(k, out var l)) by[k] = l = new List<Vector3>(); l.Add(new Vector3(x, z, f)); }
                for (int n = r.ReadInt32(); n > 0; n--) { float x = r.ReadSingle(), z = r.ReadSingle(); float h = r.ReadByte() * (360f / 256f); free.Add((new Vector2(x, z), h, r.ReadByte())); }
            }
            foreach (var l in by.Values) l.Sort((a, b) => a.x.CompareTo(b.x)); free.Sort((a, b) => a.p.x.CompareTo(b.p.x));
            // the streets: each piece asks the nearest piece of its own name of today; the group takes the age of the longer length
            var vote = new Dictionary<Vector2, Vector2>(); var name = new Dictionary<Vector2, uint>(); int fromName = 0, turned = 0;
            foreach (var e in map.edges)
            {
                if (!e.hasAgeSeed) continue; var s = seed[e.index]; vote.TryGetValue(s, out var v); if (!name.ContainsKey(s) || !e.link) name[s] = RtKey(e);
                if (by.TryGetValue(RtKey(e), out var l))
                {
                    var p = RtMid(e); float near = e.link || string.IsNullOrEmpty(e.name) ? RtNearLink : RtNear, best = near * near; int at = -1, lo = 0, hi = l.Count; while (lo < hi) { int m = (lo + hi) >> 1; if (l[m].x < p.x - near) lo = m + 1; else hi = m; }
                    for (int i = lo; i < l.Count && l[i].x <= p.x + near; i++) { float dx = l[i].x - p.x, dz = l[i].y - p.y, d = dx * dx + dz * dz; if (d < best) { best = d; at = i; } }
                    if (at >= 0) { if (l[at].z > 0.5f) v.x += e.length; else v.y += e.length; }
                }
                vote[s] = v;
            }
            var to = new Dictionary<Vector2, Vector2>();
            foreach (var kv in vote)
            {
                bool f; if (kv.Value.x + kv.Value.y > 0f) f = kv.Value.x > kv.Value.y; else { f = name[kv.Key] % 100u < 40u; fromName++; }
                if (f != IsFresh(kv.Key)) turned++; to[kv.Key] = RtSeed(kv.Key, f);
            }
            for (int i = 0; i < seed.Length; i++) if (to.TryGetValue(seed[i], out var t)) seed[i] = t;
            // the freeways and their ramps: the photo's surface, piece by piece
            int nc = 0, na = 0, no = 0, rc = 0, ra = 0;
            foreach (var e in map.edges)
            {
                if (!e.hasAgeSeed || (e.cls < 5 && !e.link)) continue; int c = 0, g = 0, d = 0, n = e.link ? Mathf.Clamp(Mathf.CeilToInt(e.length / 20f), 1, 9) : 5; float reach = e.link ? RtRamp : RtFree;
                for (int k = 1; k <= n; k++)
                {
                    float s = e.length * k / (n + 1f); var p = e.PointAt(s); var tg = e.TangentAt(s); float h = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f), best = reach * reach; int kind = 0;
                    int lo = 0, hi = free.Count; while (lo < hi) { int m = (lo + hi) >> 1; if (free[m].p.x < p.x - reach) lo = m + 1; else hi = m; }
                    for (int i = lo; i < free.Count && free[i].p.x <= p.x + reach; i++) { var q = free[i]; if ((q.kind & RtIsRamp) != 0 != e.link) continue; float dd = (q.p - p).sqrMagnitude; if (dd < best && Mathf.Abs(Mathf.DeltaAngle(q.hdg, h)) < (e.link ? 30f : 60f)) { best = dd; kind = q.kind & 15; } }
                    if (kind == 3) c++; else if (kind == 2) g++; else if (kind == 1) d++;
                }
                if (c + g + d == 0) { if (!e.link) no++; continue; }
                bool conc = c > g + d; if (e.link) { if (conc) rc++; else ra++; } else if (conc) nc++; else na++;
                rtSurface[e.index] = conc ? Surface.ConcreteNew : d > g ? Surface.AsphaltNew : Surface.AsphaltOld;
                if (!e.link) seed[e.index] = RtSeed(e.pts[0], !conc && d > g);   // what asks for its age alone (a junction, a merge) sees worn gray beside concrete
            }
            Debug.Log($"[City] road surfaces: {vote.Count} roads, {turned} of them back to today's age, {fromName} new ones drawn from their name; freeway pieces: {nc} concrete, {na} asphalt, {no} without a photo; ramp pieces: {rc} concrete, {ra} asphalt");
        }
    }
}

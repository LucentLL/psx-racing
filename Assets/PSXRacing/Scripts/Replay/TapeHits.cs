using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// THE DAMAGE ON A TAPE (2026-12-30). A tape kept where the cars were and nothing of what had happened to them, so every
    /// car on it was whole from the first frame to the last. This is what a replay of the race just run reads out of the
    /// scene (<see cref="DamageLook"/>), written down: per car the state it came out in (the rows and the dents that can be
    /// seen, the paint, the dirt) and the hits of the race with their times; with them how warm a leaking engine was and the
    /// way of each panel that flew off. On the deck the same cars get a book filled from it, which banks nothing, acts on
    /// nothing and is asked by the tape's clock: forward, back, scanned, paused.
    ///
    /// IN THE FILE it stands behind the last sample, inside the packed samples: a build that does not know it reads its samples
    /// and stops before it, and copies it along whenever it writes the footage block anew. (As one more block at the file's end it
    /// would have hidden that block from PC149 once PC149 had written it anew behind it.) A tape from before has none and plays as it did.
    /// A montage has none either: its cars are whole.
    /// </summary>
    public sealed class TapeHits
    {
        const string Magic = "HITS";
        const byte Known = 1;
        const int MostBytes = 1 << 20;

        public sealed class Car
        {
            /// <summary>Which car of the tape's field.</summary>
            public int index;
            /// <summary>The player's car as it came out, only what can be seen of it; null: a rival, which came out whole.</summary>
            public OwnedCar before;
            /// <summary>The numbers of its own its marks are drawn by (DamageLook.Seed).</summary>
            public float seed = DamageLook.Seed("");
            /// <summary>The dents and the glass alone (a rival: DamageLook.Attach).</summary>
            public bool bodyOnly;
            public readonly List<Incident> hits = new List<Incident>();
            public readonly List<DamageLook.Warm> heat = new List<DamageLook.Warm>();
            public readonly List<CrashDebris.Flight> flights = new List<CrashDebris.Flight>();
        }

        public readonly List<Car> cars = new List<Car>();
        public int Hits { get { int n = 0; foreach (var c in cars) n += c.hits.Count; return n; } }

        // ================= off the race just run =================
        /// <summary>What the cars of this recording show and when they came by it, on the tape's clock. Never throws: a recording is
        /// worth more than its dents.</summary>
        public static TapeHits Take(RaceReplay rp)
        {
            try
            {
                var times = rp != null ? rp.SampleTimes : null;
                if (times == null || times.Count < 2 || rp.RecordStartFixedTime < 0f) return null;
                float t0 = rp.RecordStartFixedTime + times[0], end = times[times.Count - 1] - times[0];
                var all = new TapeHits();
                for (int i = 0; i < rp.TrackCount; i++)
                {
                    var look = rp.TrackCar(i) != null ? rp.TrackCar(i).GetComponent<DamageLook>() : null;
                    if (look == null) continue;
                    var c = new Car { index = i };
                    look.ForTape(c);
                    c.hits.RemoveAll(h => !h.outcome.Any || h.t0 - t0 > end);
                    Shift(c, t0);
                    Thin(c.heat);
                    c.flights.RemoveAll(f => f.way[0].t > end);
                    if (c.before != null || c.hits.Count > 0) all.cars.Add(c);
                }
                return all.cars.Count > 0 ? all : null;
            }
            catch (System.Exception e) { Debug.LogWarning("[Tapes] the damage is not on it: " + e.GetType().Name + ": " + e.Message); return null; }
        }

        /// <summary>Copies, on a clock that starts at <paramref name="t0"/> (the drive's own book stays as it is).</summary>
        static void Shift(Car c, float t0)
        {
            for (int i = 0; i < c.hits.Count; i++) c.hits[i] = Copy(c.hits[i], t0);
            for (int i = 0; i < c.heat.Count; i++) { var w = c.heat[i]; w.t -= t0; c.heat[i] = w; }
            foreach (var f in c.flights)
            {
                f.until -= t0;
                for (int i = 0; i < f.way.Count; i++) { var p = f.way[i]; p.t -= t0; f.way[i] = p; }
            }
        }

        static Incident Copy(Incident h, float t0)
        {
            var c = new Incident { t0 = h.t0 - t0, hitId = h.hitId, kind = h.kind, zone = h.zone, side = h.side, corner = h.corner, dv = h.dv, look = h.look, reported = true };
            c.outcome.paintLoss = 1f;      // (it did something: that is all the drawing asks of it, Outcome.Any)
            c.outcome.rows.AddRange(h.outcome.rows);
            if (h.dents != null && h.dents.Count > 0) c.dents = new List<Dent>(h.dents);
            return c;
        }

        /// <summary>The part of an owned car that the drawing of it reads (DamageLook.Read, CrashShape.DentsOf, PaintGloss.Of).</summary>
        internal static OwnedCar Seen(OwnedCar car)
        {
            if (car == null) return null;
            var c = new OwnedCar { paint = car.paint, dirt = car.dirt };
            if (car.faults != null) foreach (var f in car.faults) if (f != null && Shows(f)) c.faults.Add(f);
            if (car.history != null) foreach (var e in car.history) if (e != null && e.dents != null && e.dents.Count > 0 && CrashShape.Stands(car, e)) c.history.Add(e);
            return c;
        }

        static bool Shows(CarFault f)
        {
            string id = VisualOnly.BaseOf(f.id);
            return id == DamageModel.PanelId || id == DamageModel.BarId || id == DamageModel.LampId || id == DamageModel.RadiatorId || id == DamageModel.GlassId ||
                   id == SrsBag.Id || WheelScuff.Is(id) || PaintGloss.Dulls(f);
        }

        /// <summary>The warmth in the steps the steam goes by (DamageLook.Steam), not twice a second.</summary>
        static void Thin(List<DamageLook.Warm> l)
        {
            int Step(DamageLook.Warm w) => w.coolant < 0f ? -2 : w.celsius < DamageLook.HoleSteamC ? -1 :
                                           Mathf.FloorToInt((w.celsius - DamageLook.HoleSteamC) / 3.25f) * 2 + (w.coolant < 5f ? 1 : 0);
            for (int i = 1; i < l.Count;) if (Step(l[i]) == Step(l[i - 1])) l.RemoveAt(i); else i++;
        }

        // ================= onto the deck =================
        /// <summary>The cars of the scene take their books. Never throws. <paramref name="cut"/>: seconds of the tape's start that are not played.</summary>
        public void PutOn(List<CarController> field, float cut)
        {
            foreach (var c in cars)
            {
                var car = c.index < field.Count ? field[c.index] : null;
                if (car == null) continue;
                try
                {
                    if (cut != 0f) Shift(c, cut);
                    var L = new DamageLedger(car, null, false, 1);
                    L.incidents.AddRange(c.hits);
                    DamageLook.Attach(car, L, c);
                    var body = car.GetComponent<CarBody>();
                    if (body != null) foreach (var f in c.flights) CrashDebris.Expect(body.bodyFilter, f);
                }
                catch (System.Exception e) { Debug.LogWarning("[Tapes] car " + c.index + " plays without its damage: " + e.GetType().Name + ": " + e.Message); }      // (the tape plays)
            }
        }

        // ================= the file =================
        static void Name(BinaryWriter w, List<string> names, string s)
        {
            int i = names.IndexOf(s ?? "");
            w.Write((byte)(i < 0 ? names.Count : i));
            if (i < 0) { names.Add(s ?? ""); w.Write(s ?? ""); }
        }
        static string Name(BinaryReader r, List<string> names)
        {
            int i = r.ReadByte();
            if (i == names.Count) names.Add(r.ReadString());
            return names[i];
        }

        static sbyte S(int v) => (sbyte)Mathf.Clamp(v, -100, 100);
        static void Put(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 Get(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        /// <summary>As they are, to the last digit: the metal folds by these numbers, and the tape shows the very body the race left.</summary>
        static void Put(BinaryWriter w, List<Dent> l)
        {
            int n = l != null ? Mathf.Min(l.Count, 255) : 0;
            w.Write((byte)n);
            for (int i = 0; i < n; i++)
            {
                var d = l[i];
                Put(w, d.p); Put(w, d.d);
                w.Write(d.depth); w.Write(d.a); w.Write(d.b); w.Write(d.reach); w.Write(d.seed);
                w.Write((byte)d.kind); w.Write(d.tint);
            }
        }
        static List<Dent> Dents(BinaryReader r)
        {
            int n = r.ReadByte();
            var l = new List<Dent>(n);
            for (int i = 0; i < n; i++)
                l.Add(new Dent
                {
                    p = Get(r), d = Get(r), depth = r.ReadSingle(), a = r.ReadSingle(), b = r.ReadSingle(), reach = r.ReadSingle(), seed = r.ReadSingle(),
                    kind = r.ReadByte(), tint = r.ReadInt32(),
                });
            return l;
        }

        static void Put(BinaryWriter w, OwnedCar car, List<string> names)
        {
            w.Write(car.paint); w.Write(car.dirt);
            w.Write((ushort)car.faults.Count);
            foreach (var f in car.faults)
            {
                Name(w, names, f.id);
                w.Write(f.stage); w.Write(f.severity); w.Write(f.mag); w.Write(f.hitMps); w.Write(f.hitId);
                w.Write(S(f.zone1)); w.Write(S(f.hitSide)); w.Write(S(f.corner1)); w.Write((byte)Mathf.Clamp(f.bar, 0, 255));
                w.Write((byte)((f.patched ? 1 : 0) | (f.botched ? 2 : 0) | (f.hidden ? 4 : 0)));
                int n = f.glassWas != null ? Mathf.Min(f.glassWas.Count, 255) : 0;
                w.Write((byte)n);
                for (int i = 0; i < n; i++) { var g = f.glassWas[i] ?? new GlassWas(); w.Write(S(g.stage)); w.Write(S(g.side)); w.Write(g.hitId); w.Write(g.dv); }
            }
            w.Write((ushort)car.history.Count);
            foreach (var e in car.history) { w.Write(S(e.zone1)); w.Write(S(e.corner1)); w.Write(e.hitId); Put(w, e.dents); }
        }
        static OwnedCar Owned(BinaryReader r, List<string> names)
        {
            var car = new OwnedCar { paint = r.ReadSingle(), dirt = r.ReadSingle() };
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                var f = new CarFault { id = Name(r, names), stage = r.ReadSingle(), severity = r.ReadSingle(), mag = r.ReadSingle(), hitMps = r.ReadSingle(), hitId = r.ReadInt32() };
                f.zone1 = r.ReadSByte(); f.hitSide = r.ReadSByte(); f.corner1 = r.ReadSByte(); f.bar = r.ReadByte();
                int b = r.ReadByte();
                f.patched = (b & 1) != 0; f.botched = (b & 2) != 0; f.hidden = (b & 4) != 0;
                for (int g = r.ReadByte(); g > 0; g--) f.glassWas.Add(new GlassWas { stage = r.ReadSByte(), side = r.ReadSByte(), hitId = r.ReadInt32(), dv = r.ReadSingle() });
                car.faults.Add(f);
            }
            for (int n = r.ReadUInt16(); n > 0; n--) car.history.Add(new CarEvent { zone1 = r.ReadSByte(), corner1 = r.ReadSByte(), hitId = r.ReadInt32(), dents = Dents(r) });
            return car;
        }

        static void Put(BinaryWriter w, Incident h, List<string> names)
        {
            w.Write(h.t0); w.Write(h.hitId); w.Write(h.dv);
            w.Write((byte)h.kind); w.Write(S(h.zone)); w.Write(S(h.side)); w.Write(S(h.corner)); w.Write(h.look);
            w.Write((byte)Mathf.Min(h.outcome.rows.Count, 255));
            for (int i = 0; i < h.outcome.rows.Count && i < 255; i++)
            {
                var o = h.outcome.rows[i];
                Name(w, names, o.id);
                w.Write(S(o.stage)); w.Write(S(o.zone)); w.Write(S(o.side)); w.Write(S(o.corner)); w.Write(S(o.bar)); w.Write(o.mag);
            }
            Put(w, h.dents);
        }
        static Incident Hit(BinaryReader r, List<string> names)
        {
            var h = new Incident { t0 = r.ReadSingle(), hitId = r.ReadInt32(), dv = r.ReadSingle(), kind = r.ReadByte(), reported = true };
            h.zone = r.ReadSByte(); h.side = r.ReadSByte(); h.corner = r.ReadSByte(); h.look = r.ReadBoolean();
            h.outcome.paintLoss = 1f;
            for (int n = r.ReadByte(); n > 0; n--)
                h.outcome.rows.Add(new Row { id = Name(r, names), stage = r.ReadSByte(), zone = r.ReadSByte(), side = r.ReadSByte(), corner = r.ReadSByte(), bar = r.ReadSByte(), mag = r.ReadSingle() });
            h.dents = Dents(r);
            if (h.dents.Count == 0) h.dents = null;
            return h;
        }

        /// <summary>A panel's way: where it was thrown, then to the centimetre and the hundredth of a second; the points a straight line between
        /// its neighbours does not give.</summary>
        static void Put(BinaryWriter w, CrashDebris.Flight f)
        {
            var way = new List<CrashDebris.Pose> { f.way[0] };
            for (int i = 1, from = 0; i < f.way.Count; i++)
                if (i == f.way.Count - 1 || !Straight(f.way, from, i + 1)) { way.Add(f.way[i]); from = i; }
            int n = Mathf.Min(way.Count, 1000);
            var o = way[0];
            w.Write(f.bit); w.Write(o.t); w.Write(f.until); Put(w, o.p);
            w.Write((ushort)n);
            for (int i = 0; i < n; i++)
            {
                w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt((way[i].t - o.t) * 100f), 0, 65535));
                Vector3 d = (way[i].p - o.p) * 100f;
                w.Write(Q(d.x)); w.Write(Q(d.y)); w.Write(Q(d.z));
                var q = way[i].q;
                w.Write(Q(q.x * 32767f)); w.Write(Q(q.y * 32767f)); w.Write(Q(q.z * 32767f)); w.Write(Q(q.w * 32767f));
            }
        }
        static short Q(float v) => (short)Mathf.Clamp(Mathf.RoundToInt(v), short.MinValue, short.MaxValue);
        static bool Straight(List<CrashDebris.Pose> way, int a, int b)
        {
            for (int i = a + 1; i < b; i++)
            {
                float u = Mathf.InverseLerp(way[a].t, way[b].t, way[i].t);
                if ((Vector3.Lerp(way[a].p, way[b].p, u) - way[i].p).sqrMagnitude > 0.03f * 0.03f || Quaternion.Angle(Quaternion.Slerp(way[a].q, way[b].q, u), way[i].q) > 4f) return false;
            }
            return true;
        }
        static CrashDebris.Flight Way(BinaryReader r)
        {
            var f = new CrashDebris.Flight { bit = r.ReadInt32() };
            float t = r.ReadSingle(); f.until = r.ReadSingle();
            Vector3 o = Get(r);
            for (int n = r.ReadUInt16(); n > 0; n--)
            {
                var p = new CrashDebris.Pose { t = t + r.ReadUInt16() / 100f, p = o + new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 100f };
                var q = new Quaternion(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
                p.q = Quaternion.Normalize(q);
                f.way.Add(p);
            }
            return f;
        }

        /// <summary>Behind the samples. How many bytes, 0: nothing was written.</summary>
        public static int Write(BinaryWriter w, TapeHits t)
        {
            if (t == null || t.cars.Count == 0) return 0;
            byte[] all;
            try
            {
                using (var ms = new MemoryStream())
                {
                    using (var b = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                    {
                        var names = new List<string>();
                        b.Write((byte)t.cars.Count);
                        foreach (var c in t.cars)
                        {
                            b.Write((byte)c.index);
                            b.Write((byte)((c.before != null ? 1 : 0) | (c.bodyOnly ? 2 : 0)));
                            if (c.before != null) { b.Write(c.seed); Put(b, c.before, names); }
                            b.Write((ushort)c.hits.Count);
                            foreach (var h in c.hits) Put(b, h, names);
                            b.Write((ushort)c.heat.Count);
                            foreach (var x in c.heat)
                            {
                                b.Write(x.t);
                                b.Write((byte)Mathf.Clamp(Mathf.RoundToInt(x.celsius), 0, 255));
                                b.Write((byte)(x.coolant < 0f ? 255 : Mathf.Clamp(Mathf.RoundToInt(x.coolant), 0, 100)));
                            }
                            b.Write((byte)Mathf.Min(c.flights.Count, 255));
                            for (int i = 0; i < c.flights.Count && i < 255; i++) Put(b, c.flights[i]);
                        }
                    }
                    all = ms.ToArray();
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Tapes] the damage is not on it: " + e.GetType().Name + ": " + e.Message); return 0; }
            w.Write(System.Text.Encoding.ASCII.GetBytes(Magic));
            w.Write(Known);
            w.Write(all.Length);
            w.Write(all);
            return all.Length + 9;
        }

        /// <summary>Behind the last sample: null on a tape from before, and one that does not read leaves the tape as it is without it.</summary>
        public static TapeHits Read(BinaryReader r, int field)
        {
            try
            {
                var m = r.ReadBytes(4);
                if (m.Length != 4 || System.Text.Encoding.ASCII.GetString(m) != Magic || r.ReadByte() != Known) return null;
                int len = r.ReadInt32();
                if (len < 1 || len > MostBytes) return null;
                var all = r.ReadBytes(len);
                if (all.Length != len) return null;
                var t = new TapeHits();
                using (var ms = new MemoryStream(all))
                using (var b = new BinaryReader(ms, System.Text.Encoding.UTF8))
                {
                    var names = new List<string>();
                    for (int n = b.ReadByte(); n > 0; n--)
                    {
                        var c = new Car { index = b.ReadByte() };
                        int is1 = b.ReadByte();
                        c.bodyOnly = (is1 & 2) != 0;
                        if ((is1 & 1) != 0) { c.seed = b.ReadSingle(); c.before = Owned(b, names); }
                        for (int k = b.ReadUInt16(); k > 0; k--) c.hits.Add(Hit(b, names));
                        for (int k = b.ReadUInt16(); k > 0; k--)
                        {
                            var x = new DamageLook.Warm { t = b.ReadSingle(), celsius = b.ReadByte() };
                            int cool = b.ReadByte();
                            x.coolant = cool == 255 ? -1f : cool;
                            c.heat.Add(x);
                        }
                        for (int k = b.ReadByte(); k > 0; k--) { var f = Way(b); if (f.way.Count > 0) c.flights.Add(f); }
                        if (c.index < field) t.cars.Add(c);
                    }
                }
                return t.cars.Count > 0 ? t : null;
            }
            catch (System.Exception e) { Debug.LogWarning("[Tapes] the damage on it does not read: " + e.GetType().Name); return null; }
        }
    }
}

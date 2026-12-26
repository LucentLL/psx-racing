using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// (knock-1226) The few private things of the city, the traffic and the damage book that KnockWorld has to reach. Outside Scripts/City on
// purpose: every file in there is part of the baked city's number, and nothing here shapes a tile.
namespace PSXRacing.City
{
    public partial class CityWorld
    {
        /// <summary>The standing tile's root, or null.</summary>
        public GameObject KnockTile(long key) => live.TryGetValue(key, out var t) ? t.go : null;
        public void KnockKeys(List<long> into) { into.Clear(); foreach (var k in live.Keys) into.Add(k); }
        public CitySignals.SignalTile KnockSignals(long key) => liveSignals.TryGetValue(key, out var s) ? s : null;
        public CitySigns.SignTile KnockSigns(long key) => liveSigns.TryGetValue(key, out var s) ? s : null;
        public static long KnockKey(int tx, int tz) => Key(tx, tz);
    }

    public partial class CityTraffic
    {
        /// <summary>The cars that left their lane (wrecked, pushed): only they can meet something beside the road. While something slides or
        /// lies about, also those in their lanes near it (<paramref name="near"/>, <paramref name="reach"/>): they push it, and feel nothing.</summary>
        public void KnockLoose(System.Action<Rigidbody, BoxCollider, bool> each, Vector3 near, float reach)
        {
            for (int i = 0; i < live.Count; i++)
            {
                var c = live[i];
                if (!c.active || c.rb == null) continue;
                if (c.wrecked && !c.rb.isKinematic) each(c.rb, c.box, true);
                else if (reach > 0f && (c.rb.position - near).sqrMagnitude < reach * reach) each(c.rb, c.box, false);
            }
        }
    }

    public static partial class CityPropKit
    {
        static FieldInfo knockList, knockAt, knockM, knockKind;

        /// <summary>A tile's mailboxes and litter bins as they stand.</summary>
        public static void KnockPieces(GameObject tile, System.Action<byte, Matrix4x4, Vector3> each)
        {
            var g = tile != null ? tile.transform.Find("Props") : null;
            if (g == null) return;
            var b = g.GetComponent<BldgTileDraw>();
            if (b != null) for (int i = 0; i < b.inst.Count; i++) if (b.inst[i].kind == Mailbox) each(Mailbox, b.inst[i].m, b.inst[i].at);
            var d = g.GetComponent<PropTileDraw>();
            if (d == null || !KnockFields()) return;
            var l = (System.Collections.IList)knockList.GetValue(d);
            for (int i = 0; i < l.Count; i++) { var o = l[i]; if ((byte)knockKind.GetValue(o) == LitterBin) each(LitterBin, (Matrix4x4)knockM.GetValue(o), (Vector3)knockAt.GetValue(o)); }
        }
        public const byte LitterBin = 1;

        /// <summary>The bins' drawer keeps its list to itself: asked by name, only when a tile with bins stands up and when one is hit.</summary>
        static bool KnockFields()
        {
            if (knockList != null) return true;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var inst = typeof(PropTileDraw).GetNestedType("Inst", BindingFlags.NonPublic | BindingFlags.Public);
            var list = typeof(PropTileDraw).GetField("inst", F);
            if (inst == null || list == null) return false;
            knockAt = inst.GetField("at", F); knockM = inst.GetField("m", F); knockKind = inst.GetField("kind", F);
            if (knockAt == null || knockM == null || knockKind == null) return false;
            knockList = list;
            return true;
        }

        /// <summary>One piece out of its tile's list (or back into it). True when it was there.</summary>
        public static bool KnockTake(GameObject tile, byte kind, Matrix4x4 m, Vector3 at, bool back)
        {
            var g = tile != null ? tile.transform.Find("Props") : null;
            if (g == null) return false;
            if (kind == Mailbox)
            {
                var b = g.GetComponent<BldgTileDraw>();
                if (b == null) return false;
                if (back) { b.inst.Add(new BldgTileDraw.Inst { kind = kind, m = m, at = at }); bldgDirty = true; return true; }
                for (int i = 0; i < b.inst.Count; i++)
                    if (b.inst[i].kind == kind && (b.inst[i].at - at).sqrMagnitude < 0.01f) { b.inst.RemoveAt(i); bldgDirty = true; return true; }
                return false;
            }
            var d = g.GetComponent<PropTileDraw>();
            if (d == null || !KnockFields()) return false;
            if (back) { d.Add(kind, m, new Color32(0, 0, 0, 0), at); return true; }
            var l = (System.Collections.IList)knockList.GetValue(d);
            for (int i = 0; i < l.Count; i++)
                if ((byte)knockKind.GetValue(l[i]) == kind && ((Vector3)knockAt.GetValue(l[i]) - at).sqrMagnitude < 0.01f) { l.RemoveAt(i); return true; }
            return false;
        }

        /// <summary>The nearest-level mesh and materials of a piece.</summary>
        public static bool KnockMesh(byte kind, out Mesh mesh, out Material[] mats)
        {
            mesh = null; mats = null;
            if (kits == null || kind >= kits.Length || kits[kind] == null) return false;
            mesh = kits[kind].lod[0]; mats = kits[kind].mats[0];
            return mesh != null;
        }
    }
}

namespace PSXRacing
{
    public partial class TrafficSystem
    {
        /// <summary>The cars that left their lane.</summary>
        public void KnockLoose(System.Action<Rigidbody, BoxCollider, bool> each, Vector3 near, float reach)
        {
            for (int i = 0; i < live.Count; i++)
            {
                var c = live[i];
                if (!c.active || c.rb == null) continue;
                if (c.wrecked && !c.rb.isKinematic) each(c.rb, c.box, true);
                else if (reach > 0f && (c.rb.position - near).sqrMagnitude < reach * reach) each(c.rb, c.box, false);
            }
        }
    }

    public sealed partial class DamageLedger
    {
        /// <summary>The most paint all the signs of one drive can take off (points of 100).</summary>
        public const float KnockPaintMost = 6f;
        float knockPaint;

        /// <summary>
        /// (knock-1226) A SIGN, A MAILBOX: a scuff where it struck and, now and then at speed, the lamp there. Booked as any hit is
        /// (one incident for hits close together; the test rule, VISUAL ONLY and the saved file as for a wall), but nothing that a
        /// wall would do: no bar, no radiator, no alignment, no injury, no race lost. Where the post struck stays a crease one to three
        /// centimetres deep, drawn by the same worker as every dent (<see cref="CrashShape"/>); it has no row of its own to be put
        /// right, so it is there for this drive and gone in the next.
        /// </summary>
        public Incident Knock(int zone, int side, bool lamp, float now, string what, Vector3 at, Vector3 into, float deep)
        {
            if (car == null && !stands) return null;   // (stands: the rehearsal's book, a box without a car)
            if (Banks && LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State)) return null;
            var inc = JoinOrOpen(DamageModel.KHit, zone, side, -1, now, false, true, what);
            inc.tLast = now;
            var o = inc.outcome;
            float want = inc.draws != null && inc.draws.Length > 0 ? Mathf.Lerp(0.4f, 1.2f, inc.draws[0]) : 0.8f;
            if (want > o.paintLoss && knockPaint < KnockPaintMost) { knockPaint += want - o.paintLoss; o.paintLoss = want; }
            if (lamp && (zone == DamageModel.ZFront || zone == DamageModel.ZRear) && side != 0)
            {
                bool had = false;
                foreach (var r in o.rows) if (r.id == DamageModel.LampId && r.zone == zone && r.side == side) had = true;
                if (!had) o.rows.Add(new Row { id = DamageModel.LampId, stage = 1, mag = 0f, zone = zone, side = side, corner = -1 });
            }
            if (inc.band < 1) inc.band = 1;
            if (CrashShape.On && deep > 0f)
            {
                var k = new CrashShape.Blow { on = true, ix = -1, p = at, d = into, a = 0.15f, b = 0.24f, tint = 0x1A8A8A4 };   // (zinc grey: the post's own colour)
                if (CrashShape.Put(inc, ref k, deep, 0f, 0)) ShapeVersion++;
            }
            if (LookOnly) VisualOnly.Strip(inc);
            ApplyLive();
            return inc;
        }
    }
}

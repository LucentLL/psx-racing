using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY CAR HE CAN OWN, CRASHED FOR REAL (DAMAGE-1224, coordinator 12-25 09:06). Each one bought, dressed and driven by the
    /// game's own way; only the place it starts from is set by hand:
    ///   fleet    PSX_CB_KEYS (shell keys) at PSX_CB_SPEEDS (n30 = nose into a wall at 30 mph, t30 = the saloon into its tail);
    ///            from the front corner, from the chase camera's place, from behind
    ///   saloon   the traffic saloon's nose into the wall at 20, 30, 45 mph
    ///   night    PSX_CB_KEYS at n30 and t30, then the hour goes to night with the lamps on
    ///   seat     the driver's own view after one hit at 45 mph and after a second
    ///   wall60   60 mph, 8 degrees off, along a long wall
    ///   keep     n45, towed (the car is built anew from the save), then every row repaired by the shop's own routine
    /// Each says what it cost the main thread and how much memory the bent bodies hold.
    /// </summary>
    public partial class CrashRealRunner
    {
        static string EnvOr(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        IEnumerator FleetCases()
        {
            if (!new[] { "fleet", "saloon", "night", "seat", "wall60", "keep" }.Any(WantOff)) yield break;
            if (WantOff("saloon")) yield return SaloonNose();
            var keys = EnvOr("PSX_CB_KEYS", "viper_gts,coupe_88,fastback_96,gtr_97").Split(',');
            foreach (var key in keys)
            {
                yield return Own(key);
                if (body.Def.key != key) continue;
                if (WantOff("fleet")) foreach (var how in EnvOr("PSX_CB_SPEEDS", "n20,n30,n45,t30,t40").Split(',')) yield return Hit(key, how, true);
                if (WantOff("night")) yield return Night(key);
                if (WantOff("seat")) yield return Seat(key);
                if (WantOff("wall60")) yield return Wall60(key);
                if (WantOff("keep")) yield return Keep(key);
            }
        }

        /// <summary>He owns this car and drives it.</summary>
        IEnumerator Own(string key)
        {
            Clear();
            var s = LifeSimManager.State;
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == key);
            if (spec == null) { Check(false, key + ": no car wears this shell"); yield break; }
            var owned = CarMarket.MakeOwnedCar(s, spec, 92, 40000f, spec.price);
            owned.id = "fleet#" + key + System.DateTime.Now.ToString("HHmmss"); owned.faults.Clear();
            s.activeCar = owned.id;
            RaceHandoff.CarSpecId = spec.id; RaceHandoff.CarId = owned.id;
            DebugCarOps.LiveApplier().SwapCar();
            for (int f = 0; f < 6; f++) yield return null;
            Bind();
            foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            Say($"=== {key}: {spec.name}, {rb.mass:0} kg; on the list {CrashSource.Fits(key)}; body readable {CrashBody.Rest(body.bodyFilter.sharedMesh).isReadable}");
            Check(body.Def.key == key, key + ": he drives it" + (body.Def.key == key ? "" : " - NO: " + body.Def.key));
        }

        static readonly Vector3 F1 = new Vector3(2.35f, 1.35f, 4.7f), F1At = new Vector3(0.15f, 0.62f, 1.1f), C1 = new Vector3(0f, 1.95f, -6.4f), C1At = new Vector3(0f, 0.85f, 0f), B1 = new Vector3(-2.35f, 1.45f, -4.7f), B1At = new Vector3(-0.1f, 0.68f, -1.0f), S1 = new Vector3(4.6f, 1.2f, 0.6f), S1At = new Vector3(0f, 0.65f, 0.3f);
        readonly HashSet<string> seenWhole = new HashSet<string>();

        IEnumerator Hit(string key, string how, bool shots)
        {
            Clear();
            bool tail = how[0] == 't'; float v = float.Parse(how.Substring(1)) * 0.44704f;
            if (tail) { yield return Stand(P, F); Saloon(P - F * 9.5f + R * 0.25f, F); for (int i = 0; i < 10; i++) yield return null; }
            else { Block(P + F * 0.3f, R); yield return Stand(P - F * 14f, F); }
            if (shots && seenWhole.Add(key))
            {
                Picture(key + "_none_front", car.transform, F1, F1At, 38f, block, other); Picture(key + "_none_back", car.transform, B1, B1At, 38f, block, other);
                Picture(key + "_none_chase", car.transform, C1, C1At, 50f, block, other);
            }
            if (tail) orb.linearVelocity = F * v; else rb.linearVelocity = F * v;
            CarParts.Told = new List<string>();
            yield return Run(tail ? 2.4f : 2.0f, tail ? 0f : v, F);
            CarParts.Told = null;
            Say($"{key} {how}:");
            Report(key + " " + how, tail);
            Memory();
            for (int i = 0; i < 30; i++) yield return null;
            if (!shots) yield break;
            string to = key + "_" + how;
            if (!tail) { Picture(to + "_front", car.transform, F1, F1At, 38f, block); Picture(to + "_side", car.transform, S1, S1At, 40f, block); }
            else Picture(to + "_back", car.transform, B1, B1At, 38f, other);
            Picture(to + "_chase", car.transform, C1, C1At, 50f, block, other);
        }

        /// <summary>What the bent copies hold on the graphics card and beside it.</summary>
        void Memory()
        {
            long gpu = 0; int n = 0; var seen = new HashSet<Mesh>();
            foreach (var cb in FindObjectsByType<CrashBody>(FindObjectsSortMode.None))
                foreach (var mf in cb.transform.root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = mf.sharedMesh;
                    if (m == null || CrashBody.Rest(m) == m || !seen.Add(m)) continue;
                    long b = 0; for (int s = 0; s < m.vertexBufferCount; s++) b += (long)m.vertexCount * m.GetVertexBufferStride(s);
                    for (int s = 0; s < m.subMeshCount; s++) b += (long)m.GetIndexCount(s) * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2 : 4);
                    gpu += b; n++;
                }
            Say($"  bent meshes: {n}, {gpu / 1048576f:0.00} MB on the card");
        }

        IEnumerator SaloonNose()
        {
            foreach (float mph in new[] { 20f, 30f, 45f })
            {
                Clear();
                yield return Stand(P - F * 20f, F);
                Block(P + F * 0.3f, R);
                Saloon(P - F * 9f, F);
                for (int i = 0; i < 10; i++) yield return null;
                if (mph == 20f) { Picture("saloon_none_front", other.transform, F1, F1At, 38f, block, car.gameObject); }
                float v = mph * 0.44704f;
                orb.linearVelocity = F * v;
                yield return Run(2.0f, 0f, F);
                var ct = other.GetComponent<CrashTraffic>();
                var ob = ct != null && ct.Body != null ? ct.Body.GetComponent<CrashBody>() : null;
                Say($"saloon n{mph}: met at {wreck.closing:0.0} m/s; " + (ct != null ? string.Join("; ", ct.Incidents.Select(Show)) : "no book") + $"; bent {(ob != null && ob.Showing ? ob.Work.deepest : 0f):0.00} m; worst frame {CrashCost.WorstCpu:0.00} ms of its own");
                Check(ob != null && ob.Showing, $"the saloon's nose is bent at {mph:0} mph");
                for (int i = 0; i < 30; i++) yield return null;
                Picture($"saloon_n{mph}_front", other.transform, F1, F1At, 38f, block, car.gameObject);
                Picture($"saloon_n{mph}_chase", other.transform, C1, C1At, 50f, block, car.gameObject);
            }
        }

        IEnumerator Night(string key)
        {
            yield return Hit(key, "t30", false);
            var had = RaceHandoff.TimeOfDayIndex;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Night;
            DebugCarOps.LiveApplier().ReapplyWorld();
            for (int i = 0; i < 60; i++) yield return null;
            Picture(key + "_night_t30_back", car.transform, B1, B1At, 38f, other); Picture(key + "_night_t30_chase", car.transform, C1, C1At, 50f, other);
            yield return Hit(key, "n30", false);
            Picture(key + "_night_n30_front", car.transform, F1, F1At, 38f, block); Picture(key + "_night_n30_chase", car.transform, C1, C1At, 50f, block);
            RaceHandoff.TimeOfDayIndex = had;
            DebugCarOps.LiveApplier().ReapplyWorld();
            for (int i = 0; i < 60; i++) yield return null;
        }

        IEnumerator Seat(string key)
        {
            yield return Hit(key, "n45", false);
            if (block != null) DestroyImmediate(block);
            yield return Driver(key + "_seat_1hit");
            Say("  the windscreen after one hit: " + car.GetComponent<DamageLook>().Now.panes);
            foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            Block(P + F * 0.3f, R);
            yield return Stand(P - F * 14f, F, false);
            rb.linearVelocity = F * 45f * 0.44704f;
            yield return Run(2.0f, 45f * 0.44704f, F);
            Say(key + " a second time at 45 mph:"); Report(key + " again", false);
            if (block != null) DestroyImmediate(block);
            for (int i = 0; i < 30; i++) yield return null;
            Picture(key + "_seat_2hits_outside", car.transform, F1, F1At, 38f);
            yield return Driver(key + "_seat_2hits");
            Say("  the windscreen after two: " + car.GetComponent<DamageLook>().Now.panes);
            foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
        }

        IEnumerator Wall60(string key)
        {
            Clear();
            Block(P + R * 0.9f + F * 8f, F, 28f);
            var go = Quaternion.AngleAxis(8f, Vector3.up) * F; var rg = Vector3.Cross(Vector3.up, go);
            yield return Stand(P + R * 0.6f - F * 2f - go * (box.size.z * 0.5f + 4f) - rg * (box.size.x * 0.5f), go);
            rb.linearVelocity = go * 26.8f;
            yield return Run(1.4f, 26.8f, go);
            Say($"{key} along a wall at 60 mph, 8 degrees: it goes on at {rb.linearVelocity.magnitude:0.0} m/s"); Report(key + " wall60", false);
            Clear();
            yield return Stand(P - F * 3f, F, false);
            for (int i = 0; i < 30; i++) yield return null;
            Picture(key + "_wall60_corner", car.transform, new Vector3(3.4f, 1.35f, 4.2f), new Vector3(0.3f, 0.62f, 0.9f), 38f);
            Picture(key + "_wall60_flank", car.transform, new Vector3(4.6f, 1.1f, 0f), new Vector3(0f, 0.65f, 0f), 44f);
            Picture(key + "_wall60_chase", car.transform, C1, C1At, 50f);
        }

        IEnumerator Keep(string key)
        {
            yield return Hit(key, "n45", false);
            var s = LifeSimManager.State; var own = s.cars.First(c => c.id == RaceHandoff.CarId);
            if (resp.Damage != null) DamageLedger.FoldNow(resp.Damage);
            int dents = own.history != null ? own.history.Sum(e => e.dents != null ? e.dents.Count : 0) : 0;
            string saved = JsonUtility.ToJson(own);
            Say($"  towed home: rows {string.Join(", ", own.faults.Select(f => f.id + " s" + f.stage))}; dents in the save {dents}; the car's save {saved.Length} letters");
            float before = body.bodyFilter.GetComponent<CrashBody>() != null ? body.bodyFilter.GetComponent<CrashBody>().Work.deepest : 0f;
            Clear();
            DebugCarOps.LiveApplier().SwapCar();
            for (int i = 0; i < 6; i++) yield return null;
            Bind();
            yield return Stand(P, F, false);
            for (int i = 0; i < 60; i++) yield return null;
            var cb = body.bodyFilter.GetComponent<CrashBody>();
            Check(cb != null && cb.Showing && Mathf.Abs(cb.Work.deepest - before) < 0.02f, $"{key}: the next drive after the tow, it is bent as it was ({before:0.00} m, now {(cb != null && cb.Showing ? cb.Work.deepest : 0f):0.00} m)");
            Picture(key + "_keep_towed", car.transform, F1, F1At, 38f);
            foreach (var f in own.faults.ToList()) LifeRules.FinishFaultRepair(s, own, f);
            CrashShape.Prune(own);
            DebugCarOps.LiveApplier().SwapCar();
            for (int i = 0; i < 6; i++) yield return null;
            Bind();
            yield return Stand(P, F, false);
            for (int i = 0; i < 60; i++) yield return null;
            Check(CrashBody.VersionOf(body.bodyFilter) == 0, $"{key}: every row repaired, the body is whole ({CrashBody.Tell(body.bodyFilter)})");
            Picture(key + "_keep_repaired", car.transform, F1, F1At, 38f);
        }
    }
}

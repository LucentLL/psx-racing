using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY CAR HE CAN OWN, CRASHED FOR REAL (DAMAGE-1224, coordinator 12-25 09:06). Each one bought, dressed and driven by the
    /// game's own way; only the place it starts from is set by hand:
    ///   fleet    PSX_CB_KEYS (shell keys) at PSX_CB_SPEEDS (n30 = nose into a wall at 30 mph, t30 = the saloon into its tail,
    ///            l30 = only its left 40 percent meets the block, p30 = a tree in its middle, d30 = the saloon into its left door);
    ///            from the front corner, from the chase camera's place, from behind
    ///   saloon   the traffic saloon's nose into the wall at 20, 30, 45 mph
    ///   night    PSX_CB_KEYS at n30 and t30, then the hour goes to night with the lamps on
    ///   seat     the driver's own view after one hit at 45 mph and after a second
    ///   wall60   60 mph, 8 degrees off, along a long wall
    ///   keep     n45, towed (the car is built anew from the save), then every row repaired by the shop's own routine
    ///   door     d30 with the door bending the new way (CrashBody.SidesBend on, whatever the game's setting is)
    ///   mix      SidesBend off: d30 alone (the old dents), loaded again, then n30 on the same car, saved and loaded, repaired; and
    ///            the other way round: no dent may be gone, none drawn twice
    ///   home     l45 and t30, then as MY CARS and the showroom stage draw it (CarViewer), then the garage scene itself (last: the race is gone)
    /// Each says what it cost the main thread and how much memory the bent bodies hold.
    /// </summary>
    public partial class CrashRealRunner
    {
        static string EnvOr(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        IEnumerator FleetCases()
        {
            if (!new[] { "fleet", "saloon", "night", "seat", "wall60", "keep", "door", "mix", "home" }.Any(WantOff)) yield break;
            if (WantOff("saloon")) yield return SaloonNose();
            var keys = EnvOr("PSX_CB_KEYS", "viper_gts,coupe_88,fastback_96,gtr_97").Split(',');
            foreach (var key in keys)
            {
                // (PSX_CB_FULL: these cars get every case asked for; the rest one straight hit at 30, in white, where dark splinters show)
                bool full = EnvOr("PSX_CB_FULL", string.Join(",", keys)).Split(',').Contains(key);
                yield return Own(key, full ? null : "#ECECEA");
                if (body.Def.key != key) continue;
                if (!full) { yield return Hit(key, "n30", true); continue; }
                if (WantOff("fleet")) foreach (var how in EnvOr("PSX_CB_SPEEDS", "n20,n30,n45,t30,t40").Split(',')) yield return Hit(key, how, true);
                if (WantOff("night")) yield return Night(key);
                if (WantOff("seat")) yield return Seat(key);
                if (WantOff("wall60")) yield return Wall60(key);
                if (WantOff("keep")) yield return Keep(key);
                if (WantOff("door")) { bool had = CrashBody.SidesBend; CrashBody.SidesBend = true; yield return Hit(key, "d30", true); CrashBody.SidesBend = had; }
                if (WantOff("mix") && key == keys[keys.Length - 1]) yield return Mix(key);
                if (WantOff("home")) yield return Home(key, key == keys[keys.Length - 1]);
            }
        }

        /// <summary>He owns this car and drives it.</summary>
        IEnumerator Own(string key, string paint = null)
        {
            Clear();
            var s = LifeSimManager.State;
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == key);
            if (spec == null) { Check(false, key + ": no car wears this shell"); yield break; }
            var owned = CarMarket.MakeOwnedCar(s, spec, 92, 40000f, spec.price);
            owned.id = "fleet#" + key + System.DateTime.Now.ToString("HHmmss"); owned.faults.Clear();
            if (paint != null) owned.paintSkin = paint;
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
        static Vector3 M(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        readonly HashSet<string> seenWhole = new HashSet<string>();

        IEnumerator Hit(string key, string how, bool shots, bool whole = true)
        {
            Clear();
            bool tail = how[0] == 't', left = how[0] == 'l', pole = how[0] == 'p', door = how[0] == 'd', saloon = tail || door; float v = float.Parse(how.Substring(1).TrimEnd('+')) * 0.44704f;
            CrashShape.Front = how.EndsWith("+") || EnvOr("PSX_FRONTPUSH", "0") == "1";      // ("l45+": with the row FRONT HIT on)
            if (door)
            {
                // (it comes level, square on, its nose at the middle of the door)
                yield return Stand(P, F, whole); Saloon(P - R * ((sedan.colliderSize.z + box.size.x) * 0.5f + 6f) + F * 0.1f, R); for (int i = 0; i < 10; i++) yield return null;
            }
            else if (left || pole)
            {
                yield return Stand(P - F * 14f, F);
                Block(P + F * 0.3f - R * (left ? 0.10f * box.size.x + 1.2f : 0f), R, left ? 2.4f : 0.34f);
                if (pole) block.transform.localScale = new Vector3(0.34f, 3f, 0.34f);
            }
            else if (tail) { yield return Stand(P, F); Saloon(P - F * 9.5f + R * 0.25f, F); for (int i = 0; i < 10; i++) yield return null; }
            else { Block(P + F * 0.3f, R); yield return Stand(P - F * 14f, F, whole); }
            if (shots && seenWhole.Add(key))
            {
                Picture(key + "_none_front", car.transform, F1, F1At, 38f, block, other); Picture(key + "_none_back", car.transform, B1, B1At, 38f, block, other);
                Picture(key + "_none_chase", car.transform, C1, C1At, 50f, block, other);
            }
            if (door) orb.linearVelocity = R * v; else if (tail) orb.linearVelocity = F * v; else rb.linearVelocity = F * v;
            CarParts.Told = new List<string>();
            yield return Run(saloon ? 2.4f : 2.0f, saloon ? 0f : v, F);
            var told = CarParts.Told.Distinct().ToList(); CarParts.Told = null;
            Say($"{key} {how}:");
            foreach (var t in told) Say("    " + t);
            var cp = CarParts.Find(body.bodyFilter);
            if (cp != null && body.Def.openingParts != null)
            {
                string Which(int m) => string.Join(", ", body.Def.openingParts.Concat(body.Def.looseParts ?? new CarModelDef.OpeningPart[0]).Where(p => (CarParts.BitOf(p.name) & m) != 0).Select(p => p.name));
                Say($"    hanging: {Which(cp.Hanging)}; gone: {Which(cp.Gone)}");
                if (!saloon) Check(((cp.Hanging | cp.Gone) & CarParts.Doors) == 0, $"{key} {how}: a blow on the nose opens no door");
            }
            Report(key + " " + how, saloon);
            Memory();
            for (int i = 0; i < 30; i++) yield return null;
            if (!shots) yield break;
            string to = key + "_" + how.Replace('+', 'F');
            if (left || door)
            {
                Picture(to + "_front", car.transform, M(F1), M(F1At), 38f, block, other); Picture(to + "_side", car.transform, M(S1), M(S1At), 40f, block, other);
                Picture(to + "_far", car.transform, F1, F1At, 38f, block, other);
            }
            else if (!tail) { Picture(to + "_front", car.transform, F1, F1At, 38f, block); Picture(to + "_side", car.transform, S1, S1At, 40f, block); }
            else Picture(to + "_back", car.transform, B1, B1At, 38f, other);
            Picture(to + "_chase", car.transform, C1, C1At, 50f, block, other);
        }

        /// <summary>What this car shows at its left door and its nose, and which way of drawing shows it: exactly one of the two.</summary>
        void Shows(string id, bool? door, bool nose, bool bentWay)
        {
            var f = body.bodyFilter; var r = f.GetComponent<Renderer>(); var cb = f.GetComponent<CrashBody>();
            var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b);
            bool mesh = cb != null && cb.Showing, told = b.GetFloat("_PSXDentOn") > 0.5f, old = b.GetFloat("_PSXDmgOn") > 0.5f && !told;
            var z = car.GetComponent<DamageLook>().Now.zones;
            CrashBody.On(f, out var toBox, out _); var fromBox = toBox.inverse;   // (the places are the dents' own, in the box's frame)
            float atDoor = mesh ? CrashBody.MoveAt(f, fromBox.MultiplyPoint3x4(doorAt)).magnitude : 0f, atNose = mesh ? CrashBody.MoveAt(f, fromBox.MultiplyPoint3x4(noseAt)).magnitude : 0f;
            Say($"  {id}: bent mesh {mesh}, the paint knows it {told}, old dents drawn {old}; zones front {z.x:0.00} rear {z.y:0.00} left {z.z:0.00} right {z.w:0.00}; moved at the door {atDoor:0.00} m, at the nose {atNose:0.00} m; {CrashBody.Tell(f)}");
            Check(mesh == told, id + ": drawn one way, not two (a bent mesh and the paint's word for it go together)");
            Check(mesh == bentWay, id + (bentWay ? ": the body bends" : ": the old dents"));
            bool seenDoor = mesh ? atDoor > 0.08f : old && z.z > 0.05f, seenNose = mesh ? atNose > 0.05f : old && z.x > 0.05f;
            if (door != null) Check(seenDoor == door, id + (door == true ? ": the door's dent is there" : ": nothing at the door"));
            Check(seenNose == nose, id + (nose ? ": the nose's dent is there" : ": nothing at the nose"));
        }
        Vector3 doorAt, noseAt;

        IEnumerator Mix(string key)
        {
            bool had = CrashBody.SidesBend; CrashBody.SidesBend = false;
            var s = LifeSimManager.State; string carId = RaceHandoff.CarId;
            IEnumerator Again(bool repaired)
            {
                Clear();
                if (resp.Damage != null) DamageLedger.FoldNow(resp.Damage);
                int at = s.cars.FindIndex(c => c.id == carId);
                if (repaired) { foreach (var f in s.cars[at].faults.ToList()) LifeRules.FinishFaultRepair(s, s.cars[at], f); CrashShape.Prune(s.cars[at]); }
                // (through the save's own text and back; written nowhere)
                s.cars[at] = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s)).cars[at];
                DebugCarOps.LiveApplier().SwapCar();
                for (int i = 0; i < 6; i++) yield return null;
                Bind();
                if (resp.Damage == null) CrashStopGap.Arm(car);
                if (resp.Damage != null) resp.Damage.DrawOverride = () => { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; };
                yield return Stand(P, F, false);
                for (int i = 0; i < 60; i++) yield return null;
            }
            void Shot(string n) { Picture(key + "_mix_" + n, car.transform, M(F1), M(F1At), 38f, block, other); Picture(key + "_mix_" + n + "_side", car.transform, M(S1), M(S1At), 40f, block, other); }
            Vector3 PlaceOf(bool side) { foreach (var i in resp.Damage.incidents) if (i.dents != null) foreach (var d in i.dents) if (d.kind == 0 && Mathf.Abs(d.d.x) > 0.7f == side) return d.p; return Vector3.zero; }

            yield return Hit(key, "d30", false);
            doorAt = PlaceOf(true); noseAt = new Vector3(0f, -0.1f, box.size.z * 0.5f);
            Shows("door alone", true, false, false); Shot("a1_door");
            yield return Again(false);
            Shows("door alone, loaded again", true, false, false); Shot("a2_door_loaded");
            yield return Hit(key, "n30", false, false);
            noseAt = PlaceOf(false);
            Shows("then the nose", true, true, true); Shot("a3_door_nose");
            yield return Again(false);
            Shows("both, loaded again", true, true, true); Shot("a4_both_loaded");
            yield return Again(true);
            Shows("repaired", false, false, false); Shot("a5_repaired");
            Check(CrashBody.VersionOf(body.bodyFilter) == 0, "repaired: the body is the shell's own again");

            yield return Hit(key, "n30", false);
            noseAt = PlaceOf(false);
            Shows("nose alone", null, true, true);   // (a nose crushed this far reaches the door's front edge) Shot("b1_nose");
            yield return Hit(key, "d30", false, false);
            doorAt = PlaceOf(true);
            Shows("then the door", true, true, true); Shot("b2_nose_door");
            yield return Again(false);
            Shows("nose and door, loaded again", true, true, true); Shot("b3_both_loaded");
            yield return Again(true);
            Shows("repaired again", false, false, false); Shot("b4_repaired");
            CrashBody.SidesBend = had;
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
            string[] todo = EnvOr("PSX_CB_NIGHT", "t30,n30,l30").Split(',');
            if (todo.Contains("t30")) yield return Hit(key, "t30", false);
            var had = RaceHandoff.TimeOfDayIndex;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Night;
            DebugCarOps.LiveApplier().ReapplyWorld();
            for (int i = 0; i < 60; i++) yield return null;
            if (todo.Contains("t30")) { Picture(key + "_night_t30_back", car.transform, B1, B1At, 38f, other); Picture(key + "_night_t30_chase", car.transform, C1, C1At, 50f, other); }
            if (todo.Contains("n30")) { yield return Hit(key, "n30", false); Picture(key + "_night_n30_front", car.transform, F1, F1At, 38f, block); Picture(key + "_night_n30_chase", car.transform, C1, C1At, 50f, block); }
            // (a corner hit leaves the far lamp burning)
            if (todo.Contains("l30")) { yield return Hit(key, "l30", false); Picture(key + "_night_l30_front", car.transform, M(F1), M(F1At), 38f, block); Picture(key + "_night_l30_chase", car.transform, C1, C1At, 50f, block); }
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

        IEnumerator Home(string key, bool garage)
        {
            yield return Hit(key, "l45", false);
            var s = LifeSimManager.State; var own = s.cars.First(c => c.id == RaceHandoff.CarId); var spec = CarCatalog.Get(own.specId);
            if (resp.Damage != null) DamageLedger.FoldNow(resp.Damage);
            Clear();
            var ui = new GameObject("HomeCanvas", typeof(Canvas)); ui.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>(); panel.SetParent(ui.transform, false); panel.sizeDelta = new Vector2(1600f, 900f);
            var viewer = ui.AddComponent<CarViewer>();
            viewer.AttachStudio(panel); viewer.ShowOwned(own, spec);
            for (int turn = 0; turn < 2; turn++)
            {
                for (int i = 0; i < 40; i++) yield return null;
                viewer.RenderNow();
                Save(viewer.StudioTexture, key + "_home_showroom" + (turn == 0 ? "" : "_turned"));
                viewer.TurnBy(180f);
            }
            DestroyImmediate(ui);
            if (!garage) yield break;
            LifeSimManager.Save();
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode("Assets/PSXRacing/Scenes/Garage.unity", new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            for (int i = 0; i < 240; i++) yield return null;
            var eye = Camera.main;
            Check(eye != null, "the garage has a camera"); if (eye == null) yield break;
            Save2(eye, key + "_home_garage_walk");
            int n = 0;
            foreach (var cb in FindObjectsByType<CrashBody>(FindObjectsSortMode.None))
            {
                if (!cb.Showing) continue;
                var t = cb.transform.parent != null ? cb.transform.parent : cb.transform; var q = Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized, Vector3.up);
                Vector3 at = cb.GetComponent<Renderer>().bounds.center;
                foreach (var (name, off) in new[] { ("corner", new Vector3(-2.2f, 0.9f, 4.0f)), ("far", new Vector3(2.2f, 0.9f, 4.0f)) })
                {
                    eye.transform.SetPositionAndRotation(at + q * off, Quaternion.LookRotation(at + q * new Vector3(0f, 0f, 0.9f) - (at + q * off), Vector3.up)); eye.fieldOfView = 50f;
                    Save2(eye, key + "_home_garage_" + name);
                }
                n++; break;
            }
            Check(n > 0, "the car in the garage is bent");
        }
        void Save2(Camera c, string name) { if (Blind) return; var tex = PCLook.Shot(c, W, H); File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG()); DestroyImmediate(tex); }
        void Save(RenderTexture rt, string name)
        {
            if (Blind || rt == null) { Say("  (no stage picture for " + name + ")"); return; }
            var had = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = had; File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG()); DestroyImmediate(tex);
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

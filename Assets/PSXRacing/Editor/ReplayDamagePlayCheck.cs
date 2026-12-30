using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A REPLAY SHOWS THE DAMAGE AS IT CAME, ALSO WHEN THE RACE IS BOOKED (owner, 2026-12-30, PC148B: "In replays, cars start
    /// race with damage that they ended the race with."; VIEW-1220's cure read the car's own list, and the booking at the
    /// finish line writes the race's hits into that list). Run through CrashPlayCheck.Run with PSX_REPLAY_DAMAGE_CHECK=1.
    ///
    /// A career race under way in a car that comes with an old scrape on the nose and a dent in the left door. Hit 1: its nose
    /// into a wall. Two traffic cars are rammed; one is then put away by the pool and comes back whole, as it does behind the
    /// field. Hit 2: a rival runs into its tail. The race is BOOKED. What every car showed is written down at the start, after
    /// each hit and at the end; the replay has to show the same at the same moments: at 0 s, after hit 1, after hit 2, back at
    /// 0 s, and the end again when it is left. Watching books nothing.
    ///
    /// PSX_RD_MODE: full | visual (the owner's DAMAGE option). PSX_RD_PICS=1: on the road of the stage, with pictures of the
    /// four moments into PSX_CB_OUT (needs a device that draws).
    /// </summary>
    public class ReplayDamagePlayCheckRunner : MonoBehaviour
    {
        public static bool Visual => System.Environment.GetEnvironmentVariable("PSX_RD_MODE") == "visual";
        /// <summary>PSX_RD_FLY=1 (with PSX_RD_KEY=civic_eg): a lid's hinges give way early, so that a panel flies off: the hatch, in hit 2.</summary>
        static bool Flies => System.Environment.GetEnvironmentVariable("PSX_RD_FLY") == "1";
        static bool Pics => System.Environment.GetEnvironmentVariable("PSX_RD_PICS") == "1";

        /// <summary>The race this check drives: the owner's 240SX to look at, a car with air bags for FULL, one rival.</summary>
        public static void Setup()
        {
            string key = System.Environment.GetEnvironmentVariable("PSX_RD_KEY");
            if (string.IsNullOrEmpty(key)) key = Visual ? "fastback_96" : "fixed_roof_99";
            var wears = CarCatalog.All.Where(x => CarModelLibrary.KeyFor(x) == key).ToList();
            var spec = wears.FirstOrDefault(x => !Visual && CarFacts.Get(x)?.HasAirbag == true) ?? wears.FirstOrDefault() ?? CarCatalog.All[0];
            RaceHandoff.CarSpecId = spec.id;
            RaceHandoff.Solo = false;
            RaceHandoff.OpponentSpecIds = CarCatalog.All.First(x => CarModelLibrary.KeyFor(x) == "sedan_98").id;
            RaceHandoff.OpponentSkills = "1.0";
            RaceHandoff.TrafficLevel = 0;
        }

        CarController car, rival;
        CollisionResponder resp;
        Rigidbody rb;
        EngineTemp temp;
        OwnedCar owned;
        bool hot;
        Camera eye;
        string dir;
        Vector3 roadAt; Quaternion roadRot = Quaternion.identity;
        float zNext = -14000f;
        MaterialPropertyBlock block;

        static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
        static void Note(string what) => CrashPlayCheck.Note(what);
        static float[] Low() { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; }

        void Update()
        {
            CrashPlayCheck.Unseen();
            if (!Pics) return;
            Time.captureDeltaTime = 1f / 30f;
            foreach (var c in Camera.allCameras) c.enabled = false;
        }

        void FixedUpdate()
        {
            if (car == null || RaceReplay.Playing) return;
            car.throttleInput = 0f; car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
            if (rival != null) { rival.throttleInput = 0f; rival.brakeInput = 0f; rival.steerInput = 0f; rival.handbrakeInput = false; }
            if (hot && temp != null) temp.celsius = 100f;      // (a warm engine: what leaks boils)
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            bool hurtWas = CrashFates.InjuryOn;
            CrashFates.InjuryOn = false;      // (the car is judged, not the driver)
            yield return Guarded(Body());
            CrashFates.InjuryOn = hurtWas;
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator Guarded(IEnumerator body)
        {
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; Check(false, "THREW: " + e.GetType().Name + " - " + e.Message); Debug.LogException(e); }
                if (!more) yield break;
                if (cur is IEnumerator nested) yield return Guarded(nested); else yield return cur;
            }
        }

        IEnumerator Fixed(float seconds)
        {
            int n = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (int i = 0; i < n; i++) yield return new WaitForFixedUpdate();
        }

        // ================= what is seen =================
        /// <summary>The dents, whatever order they are kept in (a booking puts the race's before those of a bought car).</summary>
        static int Print(List<Dent> d)
        {
            int sum = 0; var one = new List<Dent> { default };
            foreach (var x in d) { one[0] = x; sum += CrashBody.Signature(one) & 0xfffff; }
            return sum;
        }

        /// <summary>One body: the marks as its renderer draws them, its dents, its panels.</summary>
        string Metal(MeshFilter f)
        {
            if (f == null) return "no body";
            if (block == null) block = new MaterialPropertyBlock();
            var r = f.GetComponent<Renderer>();
            r.GetPropertyBlock(block);
            var d = CrashBody.On(f, out _, out _);
            var cp = CarParts.Find(f);
            Vector4 a = block.GetVector(DamageLook.AId), l = block.GetVector(DamageLook.LampOutId);
            return $"marks {a.x:0.00} {a.y:0.00} {a.z:0.00} {a.w:0.00}, lamps {l.x:0.0} {l.y:0.0} {l.z:0.0} {l.w:0.0}, dents {(d != null ? d.Count + "#" + Print(d) : "none")}, " +
                   $"metal {(CrashBody.Rest(f.sharedMesh) != f.sharedMesh ? "bent" : "straight")}, panels loose {(cp != null ? cp.Hanging : 0)} gone {(cp != null ? cp.Gone : 0)}";
        }

        string OfCar(CarController c)
        {
            var look = c.GetComponent<DamageLook>();
            var n = look != null ? look.Now : default;
            string s = Metal(c.GetComponent<CarBody>().bodyFilter) + $", glass {n.panes.x:0.00} {n.panes.y:0.00} {n.panes.z:0.00} {n.panes.w:0.00}, rims {n.rash.x:0.0} {n.rash.y:0.0} {n.rash.z:0.0} {n.rash.w:0.0}";
            if (c != car) return s;
            var st = c.GetComponentsInChildren<ParticleSystem>(true).FirstOrDefault(p => p.name == "RadiatorSteam");
            return s + $", bags {n.bags}, radiator {n.radStage}, steam {(st != null && st.emission.rateOverTime.constant > 0f ? "yes" : "no")}";
        }

        static List<Vector3> Pieces() =>
            FindObjectsByType<CrashDebris>(FindObjectsInactive.Exclude).Where(d => d.GetComponent<Renderer>().enabled).Select(d => d.transform.TransformPoint(d.middle)).OrderBy(p => p.x).ThenBy(p => p.z).ToList();

        sealed class Moment { public string name; public float at; public string own, rival, near, far; public List<Vector3> pieces; }

        Moment See(string name) => new Moment
        {
            name = name, at = Time.time, own = OfCar(car), rival = OfCar(rival), near = Metal(BodyOf(standing)), far = Metal(BodyOf(recycled)), pieces = Pieces(),
        };

        void Same(Moment now, Moment then, string what, bool everybody = true)
        {
            Check(now.own == then.own, what + ": his car as it was", now.own == then.own ? now.own : "SHOWS " + now.own + "   WAS " + then.own);
            Check(now.rival == then.rival, what + ": the rival as it was", now.rival == then.rival ? now.rival : "SHOWS " + now.rival + "   WAS " + then.rival);
            if (everybody) Check(now.near == then.near, what + ": the traffic car as it was", now.near == then.near ? now.near : "SHOWS " + now.near + "   WAS " + then.near);
            if (everybody) Check(now.far == then.far, what + ": the traffic car the pool used again, as it was", now.far == then.far ? now.far : "SHOWS " + now.far + "   WAS " + then.far);
            float off = 0f;
            if (now.pieces.Count == then.pieces.Count) for (int i = 0; i < now.pieces.Count; i++) off = Mathf.Max(off, (now.pieces[i] - then.pieces[i]).magnitude);
            Check(now.pieces.Count == then.pieces.Count && off < 0.10f, what + ": the panels that came off, where they were", $"{now.pieces.Count} seen, {then.pieces.Count} then, off by {off:0.00} m");
        }

        // ================= traffic =================
        GameObject standing, recycled;

        static MeshFilter BodyOf(GameObject go)
        {
            var l = go != null ? go.GetComponent<CarLights>() : null;
            if (l == null) return null;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (l.shellDef.IsBodyOf(mf.sharedMesh) || l.shellDef.IsBodyOf(CrashBody.Rest(mf.sharedMesh))) return mf;
            return null;
        }

        /// <summary>As TrafficSystem.Build makes one (CrashBench).</summary>
        GameObject Traffic(Vector3 at)
        {
            var def = CarModelLibrary.Load("sedan_98");
            var go = new GameObject("CheckTraffic") { layer = 2 };
            go.transform.position = at;
            PSXRacing.OnFoot.CarShell.Spawn(go.transform, def, 0, out _, solid: false);
            var b = go.AddComponent<BoxCollider>();
            b.center = new Vector3(0f, def.colliderCenter.y + 0.05f, 0f); b.size = new Vector3(def.colliderSize.x * CarModelLibrary.WidthScale(def, 0), def.colliderSize.y, def.colliderSize.z);
            var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.useGravity = false;
            r.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            var l = go.AddComponent<CarLights>(); l.box = b; l.shellDef = def; l.shellZ = -def.colliderCenter.z;
            CrashContact.For(l);
            return go;
        }

        static GameObject Ram(Vector3 at, Vector3 v)
        {
            var go = new GameObject("Ram");
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(v.normalized, Vector3.up));
            go.AddComponent<BoxCollider>().size = new Vector3(1.7f, 0.9f, 4.2f);
            var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.useGravity = false; r.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            r.linearVelocity = v;
            return go;
        }

        // ================= the race =================
        /// <summary>The next free place: a new one on the strip high over the stage, or the one straight piece of road.</summary>
        Vector3 Place() { if (Pics) return roadAt + Vector3.up * 0.3f; var p = new Vector3(-600f, 4001.6f, zNext); zNext += 400f; return p; }

        IEnumerator Body()
        {
            dir = System.Environment.GetEnvironmentVariable("PSX_CB_OUT");
            for (int i = 0; i < 25; i++) yield return null;
            var rm = RaceManager.Instance; var rp = RaceReplay.Instance;
            car = rm != null ? rm.playerCar : null;
            var ai = FindObjectsByType<AIDriver>(FindObjectsSortMode.None).FirstOrDefault(a => a.GetComponent<CarController>() != car);
            rival = ai != null ? ai.GetComponent<CarController>() : null;
            Check(car != null && rp != null && rival != null, "a race with a recorder and a rival");
            if (car == null || rp == null || rival == null) yield break;
            resp = car.GetComponent<CollisionResponder>(); rb = car.GetComponent<Rigidbody>(); temp = car.GetComponent<EngineTemp>();
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            car.manualMode = false;
            float until = Time.realtimeSinceStartup + 400f;
            while (rm.State != RaceManager.RaceState.Racing && Time.realtimeSinceStartup < until) yield return null;
            ai.enabled = false;
            foreach (var c in new[] { car, rival }) foreach (var sr in c.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            Check(rm.State == RaceManager.RaceState.Racing && rp.RecordStartFixedTime >= 0f, "it is under way and recorded", rm.State);
            if (Pics)
            {
                eye = new GameObject("ReplayDamageEye").AddComponent<Camera>();
                var main = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("MainCamera"));
                if (main != null) eye.CopyFrom(main);
                eye.enabled = false; eye.nearClipPlane = 0.05f;
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                PCLook.On(null);
                Straight(rm.path);
            }
            else
            {
                var strip = new GameObject("DamageStrip") { layer = car.roadLayer };
                strip.transform.position = new Vector3(0f, 4000f, 0f);
                strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            }
            // ---- the car, with what it brought along
            var s = LifeSimManager.State;
            s.damageVisualOnly = Visual;
            var spec = CarCatalog.Get(RaceHandoff.CarSpecId) ?? CarCatalog.All[0];
            foreach (var p in DamageBank.Files()) File.Delete(p);
            owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "replay#" + System.DateTime.Now.ToString("HHmmss"); owned.faults.Clear(); if (owned.history != null) owned.history.Clear();
            // (the race raises this very row when it is booked, and leaves the other alone)
            string panel = Visual ? VisualOnly.PanelId : DamageModel.PanelId;
            owned.faults.Add(new CarFault { id = panel, label = "old scrape", zone1 = DamageModel.ZFront, stage = 1f, hitId = 71, hitMps = 2f });
            // (...and has the dent of its own hit with it, as a booking leaves it; the door's is one of a bought car, told by its row alone)
            if (owned.history == null) owned.history = new List<CarEvent>();
            owned.history.Add(new CarEvent { hitId = 71, zone1 = DamageModel.ZFront, dents = new List<Dent> { CrashShape.FromRow(owned.faults[0], new Vector3(0.87f, 0.6f, 2.2f)) } });
            owned.faults.Add(new CarFault { id = panel, label = "old dent", zone1 = DamageModel.ZSide, hitSide = -1, stage = 2f, hitId = 72, hitMps = 3f });
            s.activeCar = owned.id; RaceHandoff.CarId = owned.id;
            resp.Damage = null; resp.Ledger = null; resp.ResetDamage();
            CrashStopGap.Arm(car);
            var L = resp.Damage;
            Check(L != null && L.Banks && L.LookOnly == Visual, (Visual ? "VISUAL ONLY" : "FULL") + ": the " + spec.name + " is armed, body " + car.GetComponent<CarBody>().Def.key);
            if (L == null) yield break;
            L.DrawOverride = Low;
            Vector3 far = Pics ? new Vector3(-600f, 4001f, 0f) : new Vector3(-500f, 4001f, -14000f);
            standing = Traffic(far); recycled = Traffic(far + Vector3.right * 20f);

            var at = Place();
            car.TeleportTo(at, roadRot);
            rival.TeleportTo(at - roadRot * Vector3.forward * 60f, roadRot);
            yield return Fixed(1.5f);
            yield return Settled();
            var whole = See("before the hits");
            Note("before the hits: " + whole.own);

            // ---- hit 1: the nose into a wall
            float lidOff = CarParts.LidOff; if (Flies) CarParts.LidOff = 0.02f;
            float mps = Visual ? 15.6f : 9f;
            var wall = new GameObject("Wall");
            wall.transform.SetPositionAndRotation(at + roadRot * new Vector3(0f, 0.6f, 14f), roadRot);
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 2.4f, 1f);
            car.SetRolling(mps);
            float t = 0f;
            while (t < 4f && L.incidents.Count == 0) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            hot = !Visual;
            yield return Fixed(0.8f);
            Destroy(wall);
            yield return Fixed(1.7f);
            yield return Settled();
            var one = See("after hit 1");
            int hits1 = L.incidents.Count;
            Check(hits1 > 0 && one.own != whole.own, "hit 1: the nose into a wall at " + (mps / 0.44704f).ToString("0") + " mph", one.own);
            if (!Visual && CarFacts.Get(spec)?.HasAirbag == true) Check(car.GetComponent<DamageLook>().Now.bags > 0, "the air bags went off in hit 1", car.GetComponent<DamageLook>().Now.bags);
            yield return Fixed(1f);

            // ---- the traffic, each rammed on the nose; the pool puts one of the two away and uses it again
            foreach (var g in new[] { standing, recycled })
            {
                var b = g.GetComponent<BoxCollider>();
                Ram(g.transform.position + new Vector3(0.3f, 0.7f, b.size.z * 0.5f + 5f), Vector3.back * 16f).name = "Ram for " + g.name;
            }
            yield return Fixed(1.2f);
            foreach (var r in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) if (r.name.StartsWith("Ram")) Destroy(r.gameObject);
            yield return Fixed(1f);
            yield return Settled();
            var met = See("after the traffic was hit");
            Check(met.near != one.near && met.far != one.far, "the two traffic cars are dented", met.near);
            yield return Fixed(0.5f);
            recycled.SetActive(false); yield return null; recycled.SetActive(true);
            yield return Fixed(0.5f);

            // ---- hit 2: the rival into his tail
            at = Place();
            car.TeleportTo(at, roadRot);
            rival.TeleportTo(at - roadRot * Vector3.forward * 14f, roadRot);
            yield return Fixed(0.4f);
            rival.SetRolling(Visual ? 20f : 14f);
            t = 0f;
            while (t < 4f && L.incidents.Count == hits1) { t += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            yield return Fixed(1.5f);
            rival.TeleportTo(at - roadRot * Vector3.forward * 60f, roadRot);
            car.TeleportTo(at, roadRot);
            yield return Fixed(1.5f);
            yield return Settled();
            var two = See("after hit 2");
            Check(L.incidents.Count > hits1 && two.own != one.own && two.rival != one.rival, "hit 2: the rival into his tail", two.own + "   RIVAL " + two.rival);
            if (Flies) Check(two.pieces.Count > one.pieces.Count, "a panel flew off in hit 2", one.pieces.Count + " on the road before it, " + two.pieces.Count + " after");
            Check(two.far == whole.far, "the traffic car the pool used again is whole", two.far);
            Check(L.Failed == DamageRules.FailNone, "the car still runs", L.Failed);
            yield return Fixed(1f);

            // ---- the finish: booked
            int booked = DamageLedger.FoldNow(L);
            var nose = owned.faults.FirstOrDefault(f => f.zone1 == DamageModel.ZFront && VisualOnly.BaseOf(f.id) == DamageModel.PanelId);
            Check(booked > 0 && owned.history.Count(e => e.dents != null && e.dents.Count > 0) > 0 && nose != null && nose.stage > 1f,
                  "the race is booked: its hits stand on the car, the old scrape's row is raised", $"{booked} booked, rows " + string.Join(" ", owned.faults.Select(f => f.id + " s" + f.stage.ToString("0") + " z" + f.zone1)));
            yield return Fixed(0.5f);
            yield return Settled();
            var end = See("the end");
            Check(end.own == two.own, "booking changes nothing on the car", end.own == two.own ? null : "SHOWS " + end.own + "   WAS " + two.own);
            string saved = JsonUtility.ToJson(owned); int files = DamageBank.Files().Length, had = L.incidents.Count;

            // ---- the replay
            float t0 = rp.RecordStartFixedTime;
            rp.Begin();
            Check(RaceReplay.Playing, "the replay runs", $"{rp.Duration:0.0} s, hits at {string.Join(", ", L.incidents.Where(i => i.outcome.Any).Select(i => (i.t0 - t0).ToString("0.0")))} s");
            if (!RaceReplay.Playing) yield break;
            // (it opens on the camcorder, which cuts from clip to clip and moves the clock itself: this stands behind the car)
            rp.ToolLens(RaceReplay.CamMode.Chase);
            yield return Stop(rp, 0f);
            Same(See(""), whole, "REPLAY AT 0 s"); Picture("1_at_0s");
            // (the pool parks a car that the recording has not on the road yet, TrafficSystem.ShowReplay)
            standing.SetActive(false); recycled.SetActive(false); yield return null; standing.SetActive(true); recycled.SetActive(true);
            // (something loose runs into the parked car while he watches)
            var stray = Ram(car.transform.TransformPoint(new Vector3(0f, 0.6f, 6f)), -car.transform.forward * 12f);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Destroy(stray);
            Check(L.incidents.Count == had, "what touches a car in a replay is no hit", L.incidents.Count - had + " new");
            yield return Stop(rp, one.at - t0);
            Same(See(""), one, "REPLAY AFTER HIT 1"); Picture("2_after_hit_1");
            yield return Stop(rp, met.at - t0);
            Same(See(""), met, "REPLAY AFTER THE TRAFFIC WAS HIT");
            // (this one with the replay paused: the game's clock stands)
            Pause(rp, true);
            yield return Stop(rp, two.at - t0);
            Same(See(""), two, "REPLAY AFTER HIT 2 (paused)"); Picture("3_after_hit_2");
            Pause(rp, false);
            yield return Stop(rp, 0f);
            Same(See(""), whole, "REPLAY BACK AT 0 s"); Picture("4_back_at_0s");
            // (and running, from just before hit 1 over it)
            float first = L.incidents.Where(i => i.outcome.Any).Min(i => i.t0) - t0;
            yield return Stop(rp, first - 0.5f);
            bool before = See("").own == whole.own;
            rp.Hold = false;
            for (int i = 0; i < 75; i++) yield return new WaitForFixedUpdate();
            rp.Hold = true; yield return Settled();
            string over = Metal(car.GetComponent<CarBody>().bodyFilter);
            Check(before && one.own.StartsWith(over), "REPLAY RUNNING over hit 1: whole half a second before it, struck a second after", over);
            rp.Hold = false;
            rp.End();
            yield return Fixed(1f);
            yield return Settled();
            Same(See(""), end, "THE REPLAY LEFT");
            CarParts.LidOff = lidOff;
            Check(JsonUtility.ToJson(owned) == saved && DamageBank.Files().Length == files && L.incidents.Count == had, "nothing of his car was changed by watching", $"{L.incidents.Count} hits, {DamageBank.Files().Length} files");
        }

        static void Pause(RaceReplay rp, bool on) => typeof(RaceReplay).GetField("paused", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rp, on);

        /// <summary>The replay's clock at <paramref name="t"/>, held there until every body shows what it was given.</summary>
        IEnumerator Stop(RaceReplay rp, float t)
        {
            rp.Hold = true;
            rp.Seek(t, hard: true);
            yield return Settled();
            Check(Mathf.Abs(rp.ReplayTime - t) < 0.05f, $"the replay stands at {t:0.0} s", $"at {rp.ReplayTime:0.00}");
        }

        IEnumerator Settled()
        {
            float from = Time.realtimeSinceStartup, until = from + 20f;
            for (int still = 0; still < 20 && Time.realtimeSinceStartup < until || Time.realtimeSinceStartup < from + 0.7f;)
            {
                yield return null;
                bool ready = true;
                foreach (var f in new[] { car.GetComponent<CarBody>().bodyFilter, rival.GetComponent<CarBody>().bodyFilter, BodyOf(standing), BodyOf(recycled) }) ready &= f == null || CrashBody.Ready(f);
                still = ready ? still + 1 : 0;
            }
        }

        // ================= pictures =================
        /// <summary>The straightest, most level 70 m of the road (CrashReal).</summary>
        void Straight(TrackPath path)
        {
            float best = float.MaxValue; int at = -1, n = Mathf.CeilToInt(35f / path.spacing);
            for (int i = n; i < path.Count - n; i++)
            {
                Vector3 a = path.GetPoint(i - n), m = path.GetPoint(i), b = path.GetPoint(i + n);
                float bad = Vector3.Cross((b - a).normalized, m - a).magnitude + 1.5f * Mathf.Abs(b.y - a.y) + Mathf.Abs(m.y - (a.y + b.y) * 0.5f);
                if (bad < best) { best = bad; at = i; }
            }
            if (at < 0) return;
            Vector3 f = path.GetPoint(at + n) - path.GetPoint(at - n); f.y = 0f;
            roadAt = path.GetPoint(at); roadRot = Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        void Picture(string name)
        {
            if (!Pics || string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var o = car.transform;
            foreach (var (say, from, at) in new[] { ("front", new Vector3(-3.0f, 1.45f, 4.7f), new Vector3(0f, 0.55f, 0.6f)), ("rear", new Vector3(3.0f, 1.5f, -4.9f), new Vector3(0f, 0.6f, -0.6f)) })
            {
                Vector3 p = o.TransformPoint(from);
                eye.fieldOfView = 44f;
                eye.transform.SetPositionAndRotation(p, Quaternion.LookRotation(o.TransformPoint(at) - p, Vector3.up));
                PCLook.Trees(eye);
                var tex = PCLook.Shot(eye, 1600, 900);
                File.WriteAllBytes(Path.Combine(dir, name + "_" + say + ".png"), tex.EncodeToPNG());
                DestroyImmediate(tex);
            }
        }
    }

    // Named as the file, so the file's MonoScript binds this class and the runner above has none (as DamagePlayCheck).
    public static class ReplayDamagePlayCheck { }
}

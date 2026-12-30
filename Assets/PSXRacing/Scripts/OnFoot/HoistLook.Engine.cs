using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// THE ENGINE ON THE HOIST (coordinator, 2026-12-29: "a flat coarse picture in the game"). The scene hangs a photograph on the
    /// chain; where the game has a finished model of the engine (<see cref="EngineReal"/>, LAB "realengines", PC) that hangs there in
    /// its true size: a spare of the kind the car with the keys has. It hangs level from two brackets bolted to its head, one at the
    /// front and one at the rear on the other side, by a two-legged chain sling on the crane's hook. What stays in a car when an engine
    /// is pulled is not on it (its mounts, air box, hoses, wiring, gearbox, turbo): so it also hangs clear between the car and the
    /// shelf, which are 71 cm apart (LifePc148.HoistRoom measures it). An engine without a model keeps the picture.
    /// The model is loaded beside the game from the moment the place opens, before the room is filled (<see cref="Expect"/>); the
    /// photograph is put away then, so the one is never seen turning into the other.
    /// </summary>
    public sealed partial class HoistLook
    {
        /// <summary>The crane stands this much further from the car than its boxes: with its legs beside the front wheel, not in it, and room for an engine.</summary>
        internal static readonly Vector3 Aside = new Vector3(0.20f, 0f, 0f);

        /// <summary>Where the sling is made fast, in the engine's own frame (x across, y along the crank from the flywheel, z up): the
        /// eyes of the front and the rear bracket, how low each reaches on the head, and how far over them the two chains meet.</summary>
        struct Sling { public Vector3 front, rear; public float footFront, footRear, drop; }
        static readonly Dictionary<string, Sling> Slings = new Dictionary<string, Sling>
        {
            { EngineReal.I4FR, new Sling { front = new Vector3(-0.163f, 0.525f, 0.468f), footFront = 0.265f, rear = new Vector3(0.163f, 0.060f, 0.468f), footRear = 0.265f, drop = 0.25f } },
            { EngineReal.I4FF, new Sling { front = new Vector3(-0.128f, 0.385f, 0.381f), footFront = 0.236f, rear = new Vector3(0.128f, 0.012f, 0.381f), footRear = 0.262f, drop = 0.21f } },
            { EngineReal.I6FR, new Sling { front = new Vector3(-0.124f, 0.524f, 0.458f), footFront = 0.266f, rear = new Vector3(0.124f, 0.104f, 0.458f), footRear = 0.266f, drop = 0.23f } },
        };

        /// <summary>What stays in the car.</summary>
        static bool Stays(string key, string piece) =>
            piece == "Eng_AirBox" || piece == "Eng_Hoses" || piece == "Eng_TurboPipes" || piece == "Eng_Harness" || piece == "Eng_Mounts" ||
            key == EngineReal.I4FF && piece == "Eng_Starter" ||                                    // (bolted to the gearbox)
            key == EngineReal.I4FR && (piece == "Eng_PSPump" || piece == "Eng_DriveBelt");         // (tied up in the bay on its hoses, the belt off)

        static EngineLibrary.Choice kind;
        static bool known;

        /// <summary>The model that belongs on the chain now; null: the picture.</summary>
        static string Wanted()
        {
            if (!On || !known || !EngineReal.Active) return null;
            string k = EngineReal.Engine(kind);
            return k != null && Slings.ContainsKey(k) ? k : null;
        }

        /// <summary>The place has opened: its engine is asked for now and made ready while the room is still empty, its photograph put
        /// away if a model is on its way. It stands there with the crane (<see cref="Find"/>).</summary>
        public static void Expect(Transform bay, LifeState s)
        {
            known = false;
            var cars = s != null ? CarWhere.HomeOrder(s) : null;
            var car = s == null ? null : s.ActiveCar ?? (cars.Count > 0 ? cars[0] : null);
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            if (spec == null) return;
            kind = EngineLibrary.Choose(spec, CarParts.PartsDef(CarModelLibrary.LoadFor(spec)));
            known = true;
            string key = Wanted();
            if (key == null) return;
            asked = Time.realtimeSinceStartup;
            CarEngineBay.EngineAssets.Get(key);
            var hoist = Of(bay);
            if (hoist == null) return;
            var pic = hoist.Find("EngineSprite");
            if (pic != null) pic.gameObject.SetActive(false);
            if (hoist.GetComponent<HoistLook>() == null) hoist.gameObject.AddComponent<HoistLook>();
        }

        static Transform Of(Transform bay)
        {
            for (var t = bay; t != null; t = t.parent) { var h = t.Find("EngineHoist"); if (h != null) return h; }
            return null;
        }

        static float asked = -1f;
        string hung, held;
        float since = -1f;
        int step;
        GameObject engine;
        Mesh engineMesh, sling;
        /// <summary>For the check: the longest one step of the hanging took, milliseconds, and what came of it.</summary>
        public static float HangMs;
        public static string HangSteps = "";
        /// <summary>For the check: when (Time.realtimeSinceStartup) this place's engine was asked for.</summary>
        public static float Asked => asked;
        public GameObject Hung => hung != null ? engine : null;
        public string HungKey => hung;

        /// <summary>Every frame: what hangs is what should hang. With the room (<paramref name="now"/>) what is left of the work is done at once.</summary>
        void Hang(bool now = false)
        {
            string key = tried && crane == null || !Measured() ? null : Wanted();
            if (key == hung) { since = -1f; Picture(key == null); return; }
            if (hung != null || held != key) Drop();
            if (key == null) { since = -1f; Picture(true); return; }
            if (since < 0f) since = Time.realtimeSinceStartup;
            var def = CarEngineBay.EngineAssets.Get(key);
            // (nothing hangs while it is on its way; a model that never comes leaves the picture)
            if (def == null) { Picture(Time.realtimeSinceStartup - since > 10f); return; }
            Picture(false);
            if (held == null)
            {
                held = key; step = 0; CarEngineBay.EngineAssets.Use(key, 1);
                // (the sling's lines are worked out beside the game)
                slinging = Application.isPlaying ? System.Threading.Tasks.Task.Run(() => Slung(key)) : null;
            }
            // (a step a frame: its mesh, its sling, and once the crane stands the two on it)
            do
            {
                if (step == 1 && slinging != null && !slinging.IsCompleted && !now || step == 2 && crane == null) return;
                var t = System.Diagnostics.Stopwatch.StartNew();
                if (step == 0) engineMesh = Pulled(def, key);
                else if (step == 1) { var lines = slinging; slinging = null; sling = Meshed(lines != null ? lines.Result : Slung(key)); }
                else { Place(def, key); hung = key; since = -1f; }
                HangMs = step == 0 ? 0f : HangMs;
                HangSteps = (step == 0 ? "" : HangSteps + " + ") + t.Elapsed.TotalMilliseconds.ToString("0.0");
                HangMs = Mathf.Max(HangMs, (float)t.Elapsed.TotalMilliseconds);
                step++;
            } while (hung == null && (now || !Application.isPlaying));
            if (hung != null && Application.isPlaying) Debug.Log($"[HoistLook] {key} on the hoist {(asked >= 0f ? Time.realtimeSinceStartup - asked : 0f):0.00} s after the place opened, in steps of {HangSteps} ms");
        }

        void Picture(bool on)
        {
            if (picture == null) picture = transform.Find("EngineSprite");
            if (picture == null) return;
            if (picture.gameObject.activeSelf != on) picture.gameObject.SetActive(on);
            // (it hangs from the crane that is drawn)
            if (!pictureKnown) { pictureKnown = true; pictureAt = picture.localPosition; }
            Vector3 at = pictureAt + (crane != null && On ? Aside : Vector3.zero);
            if (picture.localPosition != at) picture.localPosition = at;
        }
        Transform picture; Vector3 pictureAt; bool pictureKnown;

        void Drop()
        {
            if (held != null) CarEngineBay.EngineAssets.Use(held, -1);
            hung = held = null;
            foreach (var o in new Object[] { engine, engineMesh, sling })
                if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            engine = null; engineMesh = null; sling = null; slinging = null;
        }

        /// <summary>The engine as it is pulled: one mesh, one draw, in the material every engine of this kind wears.</summary>
        static Mesh Pulled(EngineKitDef def, string key)
        {
            var parts = new List<CombineInstance>();
            foreach (var p in def.pieces)
            {
                if (p.hd == null || Stays(key, p.name) || !string.IsNullOrEmpty(p.option)) continue;   // (the options: a gearbox, a turbo)
                parts.Add(new CombineInstance { mesh = p.hd, transform = Matrix4x4.identity });
            }
            var m = new Mesh { name = "HoistEngine_" + key, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, false);
            return m;
        }

        /// <summary>In the crane's metres: its timing end to the mast, its narrower side, the inlet's, to the car.</summary>
        static readonly Quaternion Turn = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        /// <summary>Where the chains meet: the bottom of the ring in the hook.</summary>
        static Vector3 Meet => HookBowl + new Vector3(0f, RingWire - 2f * RingR, 0f);
        /// <summary>Where the ring of the sling lies in the hook, the crane's own metres (off the scene's boxes, as the crane is built).</summary>
        public static Vector3 HookBowl;
        bool Measured()
        {
            if (measured) return true;
            Transform mast = transform.Find("HoistMast"), chain = transform.Find("HoistChain");
            if (mast == null || chain == null) return false;
            float hang = chain.localScale.y;
            HookBowl = Bowl(mast.localPosition.z - chain.localPosition.z, chain.localPosition.y + hang * 0.5f, hang);
            return measured = true;
        }
        bool measured;
        /// <summary>Level, its two eyes under the hook.</summary>
        static Vector3 Seat(Sling s) => Meet + Vector3.down * s.drop - Turn * ((s.front + s.rear) * 0.5f);

        System.Threading.Tasks.Task<Shape> slinging;
        static Shape Slung(string key)
        {
            var s = Slings[key];
            var b = new Shape { Name = "HoistSling" };
            b.Ring(Steel, HookBowl + new Vector3(0f, RingWire - RingR, 0f), Vector3.right, Vector3.up, RingR, RingR, RingWire, 20);
            Leg(b, Seat(s), s.front, s.footFront);
            Leg(b, Seat(s), s.rear, s.footRear);
            Flywheel(b, Seat(s), key);
            return b;
        }

        static Mesh Meshed(Shape b)
        {
            var m = b.Done();
            var steel = m.GetTriangles(Steel);
            m.subMeshCount = 1;
            m.SetTriangles(steel, 0);
            return m;
        }

        /// <summary>Where the gearbox was: the plate over the block's open end, the flywheel on the crank with its ring gear, its bolts and
        /// the pins the clutch sat on.</summary>
        static void Flywheel(Shape b, Vector3 seat, string key)
        {
            Vector3 E(float x, float y, float z) => seat + Turn * new Vector3(x, y, z);
            float face = key == EngineReal.I4FR ? 0.041f : 0.0045f, r = key == EngineReal.I4FF ? 0.132f : 0.142f;
            if (key != EngineReal.I4FR)   // (the SR20's block is closed)
            {
                bool six = key == EngineReal.I6FR;
                float wide = six ? 0.181f : 0.147f, low = six ? -0.051f : -0.090f, high = six ? 0.093f : -0.045f;
                b.Tube(Steel, E(0f, face - 0.001f, low), E(0f, face - 0.001f, high), wide, 0.005f, 0.001f, plug: false);
            }
            float at = face - 0.005f;
            b.Round(Steel, E(0f, face, 0f), E(0f, at, 0f), 0.045f, 20);
            b.Round(Steel, E(0f, at, 0f), E(0f, at - 0.011f, 0f), r, 48, 0.0015f, true);                  // the ring gear
            b.Round(Steel, E(0f, at - 0.011f, 0f), E(0f, at - 0.024f, 0f), r - 0.010f, 40, 0.002f, true); // the face the clutch ran on
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f, c = Mathf.Cos(a), n = Mathf.Sin(a);
                b.Round(Steel, E(c * 0.032f, at - 0.024f, n * 0.032f), E(c * 0.032f, at - 0.031f, n * 0.032f), 0.0085f, 6);
                b.Round(Steel, E(c * (r - 0.022f), at - 0.024f, n * (r - 0.022f)), E(c * (r - 0.022f), at - 0.032f, n * (r - 0.022f)), 0.004f, 6);
            }
        }

        void Place(EngineKitDef def, string key)
        {
            engine = new GameObject("HoistEngine") { layer = crane.layer };
            engine.transform.SetParent(crane.transform, false);
            engine.transform.localRotation = Turn;
            engine.transform.localPosition = Seat(Slings[key]);
            engine.AddComponent<MeshFilter>().sharedMesh = engineMesh;
            Dress(engine.AddComponent<MeshRenderer>(), def.material);
            var go = new GameObject("HoistSling") { layer = crane.layer };
            go.transform.SetParent(engine.transform, false);
            go.transform.SetPositionAndRotation(crane.transform.position, crane.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = sling;
            Dress(go.AddComponent<MeshRenderer>(), crane.GetComponent<MeshRenderer>().sharedMaterials[Steel]);
        }

        void Dress(MeshRenderer r, Material m)
        {
            r.sharedMaterial = m;
            r.shadowCastingMode = PlatformProfile.PCShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.renderingLayerMask = crane.GetComponent<MeshRenderer>().renderingLayerMask;
        }

        const float RingR = 0.032f, RingWire = 0.0058f;

        /// <summary>One leg of the sling, in the crane's own metres: a flat bracket on the head's side with its two bolts, a shackle through its eye, a chain up to the ring.</summary>
        static void Leg(Shape b, Vector3 seat, Vector3 eye, float foot)
        {
            Vector3 E(Vector3 p) => seat + Turn * p;
            Vector3 meet = Meet;
            Vector3 at = E(eye), low = E(new Vector3(eye.x, eye.y, foot)), up = Vector3.up, o = (E(new Vector3(eye.x + Mathf.Sign(eye.x) * 0.01f, eye.y, eye.z)) - at).normalized;
            const float Thick = 0.006f;
            b.Tube(Steel, low, at + up * 0.012f, Thick, 0.032f, 0.0012f);
            foreach (float y in new[] { 0.013f, 0.034f }) b.Round(Steel, low + up * y + o * (Thick * 0.5f - 0.001f), low + up * y + o * (Thick * 0.5f + 0.0065f), 0.0095f, 6);
            Vector3 dir = (meet - at).normalized, side = Vector3.Cross(dir, Vector3.forward).normalized, other = Vector3.Cross(dir, side);
            // the shackle stands through the plate, along the pull
            const float Bow = 0.017f;
            b.Ring(Steel, at + dir * (Bow - 0.004f), side, dir, 0.012f, Bow, 0.0036f, 14);
            Vector3 from = at + dir * (2f * Bow - 0.008f);
            float len = Vector3.Distance(from, meet) - 0.002f;
            int links = Mathf.Max(2, Mathf.RoundToInt(len / 0.027f));
            float pitch = len / links;
            for (int i = 0; i < links; i++) b.Ring(Steel, from + dir * (pitch * (i + 0.5f)), (i & 1) == 0 ? other : side, dir, 0.0092f, pitch * 0.5f + 0.0050f, 0.0030f, 12);
        }
    }
}

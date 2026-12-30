using UnityEngine;
using PSX.RunningGearHD;

namespace PSXRacing
{
    // One bridge for a moving car, a garage shell or the viewer. The spring
    // solver and the kit are both absent until an inspection is requested.
    [DefaultExecutionOrder(900), DisallowMultipleComponent]
    public sealed class InspectionGear : MonoBehaviour
    {
        /// <summary>LAB row "undercar", live: OFF is the painted floor and the bare hubs as they were.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_UNDERCAR") == "1";

        /// <summary>INSPECT (pc149): the inspection page shows these parts whatever the LAB row says; set by the viewer while its page
        /// is up, for its own car only.</summary>
        public bool ForPage;
        bool Wanted => On || ForPage;
        /// <summary>Is there a set of these parts for this shell, here and now?</summary>
        public static bool HasParts(CarModelDef def) => Application.isPlaying && Supported(def) && CarHD.Want;

        static bool Supported(CarModelDef model) => model && model.key == "fastback_96";
        const string Directory = "RunningGearHD/";
        MeshFilter body, cut;
        MeshRenderer original, skin;
        Renderer[] wheels;
        int damageVersion;
        CarController live;
        CarModelDef model;
        InspectionKit kit;
        ResourceRequest request;
        AsyncInstantiateOperation<InspectionKit> making;
        int madeAt;
        // Reuse an already loaded kit across shells without pinning it in memory.
        static System.WeakReference<InspectionKit> recent;
        MaterialPropertyBlock paint;
        readonly Vector3[] rest = new Vector3[4];
        readonly float[] roll = new float[4];
        bool raised, tipped, unavailable, shifted, wasHidden, blobHidden;
        int missing;
        float height;
        Renderer shadow;
        public bool Inspecting { get; private set; }
        public GearMotion Motion { get; private set; }

        public static bool SupportsInspection(CarModelDef def) =>
            On && Application.isPlaying && Supported(def) && CarHD.Want;

        public static void BindLive(CarBody car, CarModelDef def)
        {
            if (!Application.isPlaying || !car || !car.bodyFilter) return;
            Bind(car.transform, car.bodyFilter, def, car.wheelRenderers, car.car, car.blobShadow, 0);
        }

        public static InspectionGear BindParked(MeshFilter body, CarModelDef def, Renderer[] wheels, int missing)
        {
            if (!Application.isPlaying || !body) return null;
            return Bind(body.transform.parent, body, def, wheels, null, null, missing);
        }

        static InspectionGear Bind(Transform root, MeshFilter body, CarModelDef def, Renderer[] wheels,
                                   CarController live, Transform blob, int missing)
        {
            if (!root) return null;
            root.TryGetComponent<InspectionGear>(out var gear);
            if (gear && gear.model == def && gear.body == body && gear.wheels == wheels &&
                gear.enabled && CarHD.Want)
            {
                // Scene cars have these at Awake. Runtime builders can finish
                // wiring the controller and blob before the later Apply.
                var currentShadow = blob ? blob.GetComponent<Renderer>() : null;
                if (gear.live != live || gear.shadow != currentShadow)
                {
                    gear.Close();
                    gear.live = live;
                    gear.shadow = currentShadow;
                    gear.tipped = false;
                }
                gear.WheelsOff(missing);
                return gear;
            }
            if (gear) gear.Release();
            if (!Supported(def) || !CarHD.Want || wheels == null || wheels.Length != 4) return null;
            if (!gear) gear = root.gameObject.AddComponent<InspectionGear>();
            gear.body = body;
            gear.original = body.GetComponent<MeshRenderer>();
            gear.wheels = wheels;
            gear.model = def;
            gear.live = live;
            gear.shadow = blob ? blob.GetComponent<Renderer>() : null;
            gear.enabled = true;
            gear.WheelsOff(missing);
            return gear;
        }

        public void Raise(bool up, float metres)
        {
            raised = up;
            height = Mathf.Max(0f, metres);
            Refresh();
        }

        public bool WheelsOff(int mask)
        {
            missing = mask & 15;
            Refresh();
            return Inspecting;
        }

        /// <summary>The kit, a step a frame: the file, the 114 parts, the joints. The painted floor and the plain
        /// brakes stay until the last step, so nothing blinks and no frame carries all of it (a car on its roof
        /// asks for it in the middle of a race).</summary>
        bool Prepare()
        {
            if (kit) return Time.frameCount != madeAt;
            if (unavailable) return false;
            if (making != null)
            {
                if (!making.isDone) return false;
                var made = making.Result;
                making = null;
                if (made == null || made.Length == 0 || !made[0]) { unavailable = true; return false; }
                Fit(made[0]);
                madeAt = Time.frameCount;
                return false;
            }
            InspectionKit source;
            if (recent == null || !recent.TryGetTarget(out source) || !source || source.name != model.key)
            {
                request ??= Resources.LoadAsync<GameObject>(Directory + model.key);
                if (!request.isDone) return false;
                var asset = request.asset as GameObject;
                request = null;
                if (!asset || !asset.TryGetComponent(out source))
                {
                    unavailable = true;
                    return false;
                }
                // (No PSXTexDecode.LoadPrefab: the parts wear the car's own shader with their own HD maps, whose sheets are not 16-bit
                // codes. CarHD.KeepOwn switches those maps on, in Refresh. They came in URP/Lit, which takes its ambient light from
                // the scene's daytime settings: at night, in a dark garage, the whole underside glowed.)
                recent = new System.WeakReference<InspectionKit>(source);
            }
            making = InstantiateAsync(source, body.transform);
            return false;
        }

        void Fit(InspectionKit made)
        {
            unavailable = true;
            kit = made;
            try
            {
                var frame = kit.transform;
                frame.localPosition = Vector3.zero;
                frame.localRotation = Quaternion.identity;
                frame.localScale = Vector3.one;
                Motion = new GearMotion(frame, kit.profile, false);
                frame.localRotation = Quaternion.Euler(0, -model.bodyYaw, 0);
                frame.localScale = Vector3.one * (model.wheelbase / (Motion.Socket(0).z - Motion.Socket(2).z));

                // Keep the game renderer and mesh binding for lamps, damage
                // and hood logic. Draw the matching open floor in its place.
                var go = new GameObject("InspectionShell");
                go.transform.SetParent(body.transform, false);
                cut = go.AddComponent<MeshFilter>();
                skin = go.AddComponent<MeshRenderer>();
                skin.shadowCastingMode = original.shadowCastingMode;
                skin.receiveShadows = original.receiveShadows;
                skin.sharedMaterial = original.sharedMaterial;
                foreach (var r in kit.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m && !looks.Contains(m)) looks.Add(m);
                paint = new MaterialPropertyBlock();
                go.SetActive(false);

                // The body's layer, and its rendering layers with it: the speed blur keeps a car sharp by them.
                kit.GetComponentsInChildren(true, parts);
                parts.Add(skin);
                foreach (var r in parts)
                {
                    r.gameObject.layer = body.gameObject.layer;
                    r.renderingLayerMask = original.renderingLayerMask;
                }
                parts.Clear();
                // The driver's camera hides what it knows of the car: tell it of the new parts (as CarParts does).
                var seat = live ? live.GetComponentInChildren<CockpitInterior>(true) : null;
                if (seat) seat.BodyChanged();
                unavailable = false;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Inspection disabled for " + model.key + " " + e.Message);
                Discard();
            }
        }

        readonly System.Collections.Generic.List<Material> looks = new System.Collections.Generic.List<Material>(4);
        static readonly System.Collections.Generic.List<Renderer> parts = new System.Collections.Generic.List<Renderer>(128);

        void LateUpdate() => Refresh();

        static bool HDEnabled
        {
            get
            {
#if UNITY_EDITOR
                // The editor's opt-in environment is read once at bind. The
                // debug override remains live without allocating per frame.
                return !CarHD.ForceOff;
#else
                return CarHD.Want;
#endif
            }
        }

        public void Refresh()
        {
            if (!Wanted || !isActiveAndEnabled || !original)
            {
                Close();
                if (!Wanted && (kit || making != null)) { Discard(); recent = null; }   // (off: nothing of it is kept)
                return;
            }
            if (live) tipped = transform.up.y < (tipped ? .5f : .25f);
            if ((!raised && !tipped && missing == 0) || !HDEnabled || !original.enabled)
            {
                Close();
                return;
            }
            if (!Prepare()) return;
            var mesh = kit.Match(CrashBody.Rest(body.sharedMesh));
            if (!mesh) { Close(); return; }
            if (!Inspecting)
            {
                wasHidden = original.forceRenderingOff;
                if (wasHidden) return;
                if (shadow) blobHidden = shadow.forceRenderingOff;
                for (int i = 0; i < 4; ++i)
                {
                    roll[i] = Spin(i);
                }
                original.forceRenderingOff = true;
                if (shadow) shadow.forceRenderingOff = true;
                foreach (var m in looks) { CarHD.KeepOwn(m); PSXTexDecode.Stamp(m); }   // (Stamp: CarDots' mark, as on the paint)
                cut.gameObject.SetActive(true);
                kit.gameObject.SetActive(true);
                Inspecting = true;
            }
            // The importer and cutaway bake both require one material slot.
            // Mirror a dent only when the game publishes a new shape.
            int version = CrashBody.VersionOf(body);
            if (damageVersion != version || CrashBody.Rest(cut.sharedMesh) != mesh)
            {
                if (CrashBody.Rest(cut.sharedMesh) != mesh) CrashBody.Swap(cut, mesh, model, true);
                if (version != 0 || damageVersion != 0)
                {
                    var dents = CrashBody.On(body, out var box, out var mine);
                    CrashBody.Apply(cut, box, dents, mine, true, model);
                }
                damageVersion = version;
            }
            if (skin.sharedMaterial != original.sharedMaterial) skin.sharedMaterial = original.sharedMaterial;
            original.GetPropertyBlock(paint);
            skin.SetPropertyBlock(paint);
            var bay = CarEngineBay.Of(body);
            bool ownEngine = !bay || !bay.Shown;
            if (kit.engine && kit.engine.activeSelf != ownEngine) kit.engine.SetActive(ownEngine);
            Pose();
        }

        float Spin(int i)
        {
            if (!live || !live.wheelMeshes[i]) return 0;
            Quaternion q = live.wheelMeshes[i].localRotation;
            return ((i & 1) == 0 ? -2f : 2f) * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg;
        }

        void Pose()
        {
            var frame = kit.transform;
            if (!raised) RestoreWheels();
            if (!shifted)
                for (int i = 0; i < 4; ++i)
                    if (wheels[i]) rest[i] = wheels[i].transform.localPosition;
            float drop = Mathf.Min(Motion.Drop, height / frame.TransformVector(Vector3.up).magnitude);
            for (int i = 0; i < 4; ++i)
            {
                Transform hub = live ? live.wheelHubs[i] : null;
                var wheel = wheels[i] ? wheels[i].transform : null;
                float travel = 0, steer = 0;
                if (hub)
                {
                    travel = frame.InverseTransformPoint(hub.position).y - Motion.Socket(i).y;
                    Vector3 f = frame.InverseTransformDirection(hub.forward);
                    steer = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                }
                // In a tumble the shell shifts on its wheels: one in the air hangs further out than the parts reach. Its picture
                // stops with its hub (only a hanging wheel; one on the ground stays where the ground has it).
                bool past = !raised && hub && travel < -Motion.Drop;
                if (raised || past || (missing & (1 << i)) != 0)
                {
                    travel = past || (missing & (1 << i)) != 0 ? -Motion.Drop :
                        -drop;
                    if ((raised || past) && wheel)
                    {
                        // Only slide the art. Never write a physics hub, mount,
                        // compression value, wheel rotation or rigidbody.
                        Vector3 p = wheel.parent.TransformPoint(rest[i]);
                        float y = frame.InverseTransformPoint(p).y;
                        wheel.position = p + frame.TransformVector(Vector3.up * (Motion.Socket(i).y + travel - y));
                        shifted = true;
                    }
                }
                float spin = Spin(i);
                if (i >= 2) Motion.ShaftDegrees = (Motion.ShaftDegrees +
                    Mathf.DeltaAngle(roll[i], spin) * (live ? live.finalDrive : kit.finalDrive) * .5f) % 360f;
                roll[i] = spin;
                Motion.SetWheel(i, new WheelPose(travel, steer, spin));
            }
            Motion.Apply(true);
        }

        void RestoreWheels()
        {
            if (!shifted) return;
            for (int i = 0; i < 4; ++i)
                if (wheels[i]) wheels[i].transform.localPosition = rest[i];
            shifted = false;
        }

        void Close()
        {
            request = null;
            if (!Inspecting) return;
            RestoreWheels();
            if (original) original.forceRenderingOff = wasHidden;
            if (shadow) shadow.forceRenderingOff = blobHidden;
            if (cut) cut.gameObject.SetActive(false);
            if (kit) kit.gameObject.SetActive(false);
            Inspecting = false;
        }

        void Discard()
        {
            if (making != null)
            {
                if (making.isDone) { foreach (var made in making.Result) if (made) Destroy(made.gameObject); }
                else making.Cancel();
                making = null;
            }
            if (cut) Destroy(cut.gameObject);
            if (kit) Destroy(kit.gameObject);
            cut = null;
            kit = null;
            looks.Clear();
            Motion = null;
        }

        void Release()
        {
            enabled = false;
            Close();
            Discard();
            raised = tipped = unavailable = false;
            missing = damageVersion = 0;
            live = null;
            original = null;
            wheels = null;
        }

        void OnDisable() => Close();
        void OnDestroy() => Discard();
    }
}

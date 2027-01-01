using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Puts a <see cref="CarModelDef"/> on a car: swaps the body and wheel
    /// meshes, picks a livery, and re-fits the parts of the rig that are the
    /// car's SHAPE rather than its tune - collider, blob shadow, wheelbase,
    /// track and tyre radius.
    ///
    /// The builder wires the references once and calls this at bake time, so a
    /// scene opened in the editor already shows the right cars with no runtime
    /// work. RaceHandoffApplier calls it again when the LifeSim hands over a
    /// grid, BEFORE ApplySpec: gearing is anchored to wheel radius, so the
    /// wheels have to be the new car's before the gearbox is built off them.
    ///
    /// Geometry is applied through <see cref="CarController.RebuildGeometry"/>
    /// rather than by writing the fields and hoping. Those fields are read once
    /// in Awake into a suspension-mount table; setting wheelbase afterwards and
    /// not rebuilding leaves a Charger driving on an RX-7's footprint.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarBody : MonoBehaviour
    {
        [Header("Wired by the builder")]
        public CarController car;
        public BoxCollider box;
        public Transform bodyRoot;
        public MeshFilter bodyFilter;
        public MeshRenderer bodyRenderer;
        /// <summary>Per wheel: the holder that carries the model scale and the
        /// left/right flip. Child of the steering hub.</summary>
        public Transform[] wheelHolders = new Transform[4];
        /// <summary>Per wheel: the spinning mesh under the holder.</summary>
        public MeshFilter[] wheelFilters = new MeshFilter[4];
        public MeshRenderer[] wheelRenderers = new MeshRenderer[4];
        public Transform blobShadow;

        [Header("State")]
        public string modelKey = CarModelLibrary.Default;
        public int skinIndex;
        /// <summary>The real width this car is scaled across to, mm
        /// (CarSpec.widthMm); 0 = the model's reference car. Kept, so a
        /// respray (Apply with the same shell) keeps the car's width.</summary>
        public int widthMm;
        /// <summary>The car's spec-sheet geometry (wheelbase, track, tyres),
        /// kept for the same reason as <see cref="widthMm"/>. Empty for a car
        /// with no catalog row.</summary>
        public CarModelLibrary.SpecGeometry specGeometry;

        /// <summary>
        /// THE FIT this car wears (CarModelLibrary.Fit): body stretch, chassis
        /// to spec, each tyre's size and camber. Re-solved from the key and the
        /// kept spec when read before Apply has run in this session (a baked
        /// scene keeps the key and the spec, not the struct).
        /// </summary>
        public CarModelLibrary.ShellFit Fit
        {
            get
            {
                if (!fitSolved) { fit = SolveFit(Def); fitSolved = true; }
                return fit;
            }
        }
        CarModelLibrary.ShellFit fit;
        bool fitSolved;

        /// <summary>The across-scale last applied (CarModelLibrary.WidthScale).</summary>
        public float WidthScale => applyGeometry ? Fit.sx : 1f;
        /// <summary>The along-scale: the shell's axles onto the spec wheelbase.</summary>
        public float LengthScale => applyGeometry ? Fit.sz : 1f;
        /// <summary>How far the body sits above its baked height (the tyres
        /// grew or shrank to spec, and the seat on the hubs - see
        /// <see cref="Lifted"/>); every baked Y measurement moves with it.</summary>
        public float BodyLift => applyGeometry ? Applied.dy : 0f;

        CarModelLibrary.ShellFit SolveFit(CarModelDef def)
        {
            // Someone set widthMm alone (a tool fitting a shell at its own
            // reference width): honour it and drop the rest of the sheet.
            var g = specGeometry.widthMm == widthMm ? specGeometry
                  : CarModelLibrary.SpecGeometry.WidthOnly(widthMm);
            return WheelDraw.Size(CarModelLibrary.Fit(def, g), g, wheelKey);
        }

        /// <summary>The fit as Apply puts it on the car: <see cref="Fit"/>
        /// seated on the hubs (<see cref="Lifted"/>), or with the chassis left
        /// alone the shell at its own size and offsets.</summary>
        CarModelLibrary.ShellFit AppliedFit(CarModelDef def)
        {
            var f = applyGeometry ? Fit : CarModelLibrary.Fit(def, default(CarModelLibrary.SpecGeometry));
            if (!applyGeometry) { f.sx = 1f; f.sz = 1f; f.bodyY = def.bodyYOffset; f.bodyZ = def.bodyZOffset; f.dy = 0f; return f; }
            // With the stops switched off (a harness's BEFORE), the car as it was.
            return CarController.BumpStopsEnabled ? Lifted(f) : f;
        }

        CarModelLibrary.ShellFit Applied
        {
            get
            {
                if (!appliedSolved) { applied = AppliedFit(Def); appliedSolved = true; }
                return applied;
            }
        }
        [System.NonSerialized] CarModelLibrary.ShellFit applied;
        [System.NonSerialized] bool appliedSolved;

        /// <summary>
        /// SEAT THE SHELL ON THE HUBS (2026-10-19). The fit places a body for
        /// hubs at the tyre radius over a road at y = 0, which is how a parked
        /// car, the turntable and the previews stand. A DRIVEN car's suspension
        /// does not: it hangs every hub at CarController.StockHubRest (0.328 m)
        /// whatever the tyre, and moves the road instead - so the road sat
        /// (0.328 - mean radius) above the car's origin and every tyre stood
        /// that far up its arch: 1.8 cm on the FD, 4.8 cm on a 0.28 m tyre. On
        /// shells with 4-6 cm over the tyre that alone put tyres through the
        /// arches the moment a corner loaded them. This lifts the body (and the
        /// collider, which stood on the same false ground) onto the hubs; the
        /// physics does not move, and the blob shadow stays a few cm over the
        /// real road where it was. A lowered car still drops its body toward
        /// its tyres - the lift is taken at STOCK ride.
        /// </summary>
        public static CarModelLibrary.ShellFit Lifted(CarModelLibrary.ShellFit f)
        {
            float lift = CarController.StockHubRest - 0.5f * (f.radiusF + f.radiusR);
            f.bodyY += lift;
            f.dy += lift;
            return f;
        }

        /// <summary>Half wheel <paramref name="i"/>'s drawn section width (m).</summary>
        public float TyreHalfWidth(int i)
        {
            var def = Def;
            if (def == null || def.wheelMesh == null) return 0.1f;
            return Applied.WheelScale(i).x * def.wheelMesh.bounds.size.x * 0.5f;
        }

        /// <summary>The body root's resting local position (CarBodyLean seats
        /// the shell on its tyres from here).</summary>
        public Vector3 SeatPosition { get { var f = Applied; return new Vector3(0f, f.bodyY, f.bodyZ); } }

        /// <summary>A baked scene holds the body where its bake put it; seat it
        /// on today's fit before anything reads it (Apply does the same for a
        /// car handed a spec).</summary>
        void Awake()
        {
            if (!Application.isPlaying || !applyGeometry) return;
            var def = Def;
            if (def == null) return;
            var f = Applied;
            if (bodyRoot != null) bodyRoot.localPosition = new Vector3(0f, f.bodyY, f.bodyZ);
            if (box != null && car != null) box.center = f.P(def.colliderCenter);
            ArchFlare.Stamp(bodyRenderer, def, f);
            InspectionGear.BindLive(this, def);
        }

        // ------------------------------------------------------------------
        //  THE ARCHES (owner, 2026-10-19: "tires clipping up through fenders
        //  and hood ... This should never happen. A tire should bottom out
        //  when hitting the body"). ArchCeilings holds the bodywork over each
        //  wheel; this is where a car's own tyres meet it.
        // ------------------------------------------------------------------

        /// <summary>
        /// Wheel <paramref name="i"/>'s highest hub, car frame (m): where its
        /// tyre, as drawn on this car, meets the bodywork over it (see
        /// <see cref="ArchCeilings.HubMax"/>). +inf on a shell with no
        /// measured arches, and with applyGeometry off (the wheels then stand
        /// on the car's own footprint, not the fit's). CarBodyLean keeps every
        /// drawn tyre under it; CarController's jounce bumper is met 2 cm short
        /// of here or CarController.BumperTravel above the settled ride,
        /// whichever is higher, and goes solid (the hard stop) BumpRubberLen on.
        ///
        /// Not serialized: a baked scene keeps the key and the spec, and this
        /// is re-solved from them the first time it is asked - like
        /// <see cref="Fit"/> - so it can never be a stale number in a scene.
        /// </summary>
        public float HubMax(int i)
        {
            if (hubMax == null) hubMax = SolveHubMax(Def, Applied);
            return hubMax[i];
        }
        [System.NonSerialized] float[] hubMax;

        /// <summary>Straight wheels: a bump stop is about the wheel RISING. A
        /// steered tyre's corner swinging out through the side of its arch is
        /// a sideways fit (camber/track), and no stop height can cure it.</summary>
        float[] SolveHubMax(CarModelDef def, CarModelLibrary.ShellFit f)
        {
            var r = new float[4];
            for (int i = 0; i < 4; i++)
                r[i] = def == null || !applyGeometry ? float.PositiveInfinity : ArchCeilings.HubMax(def, f, i);
            return r;
        }

        CarModelDef cachedDef;
        /// <summary>
        /// The shell currently fitted. Anything needing a MEASUREMENT off this
        /// car — the bonnet camera wants the base of the windscreen — asks the
        /// model rather than guessing from the collider, which only knows the
        /// bounding box.
        ///
        /// Resolved from <see cref="modelKey"/> when it has not been set
        /// directly. Apply() runs at BAKE time for a scene's own grid, and a
        /// plain object reference would not survive the save — so on a
        /// standalone editor race the reference would be null and every
        /// measurement would silently fall back. The key does survive.
        /// </summary>
        public CarModelDef Def =>
            cachedDef != null ? cachedDef : cachedDef = CarModelLibrary.Load(modelKey);

        // ------------------------------------------------------------------
        //  LAMP LENSES A / B (owner, 2026-10-16: "I want to test out
        //  headlight/taillight lenses"). A = the shell's body, its lamps
        //  painted on opaque; B = its lens variant (CarModelDef.lensBodyMesh:
        //  the optics recessed behind separate clear covers). B swaps the
        //  body's MESH only - same livery, same frame, same wheels, collider
        //  and lamps - and shows the two covers as children of the body's
        //  filter, so it is safe on a moving car (the debug bench flips it
        //  mid-drive). A shell without a variant always shows A.
        // ------------------------------------------------------------------
        /// <summary>True when the debug bench picked B for this car.</summary>
        [System.NonSerialized] public bool lensCovers;
        readonly MeshRenderer[] lensRenderers = new MeshRenderer[2];

        /// <summary>The cover renderers (0 head, 1 tail) while B is shown,
        /// else null - CarLights lights them with the body.</summary>
        public MeshRenderer LensRenderer(int i) =>
            LensCoversShown && i >= 0 && i < 2 ? lensRenderers[i] : null;

        /// <summary>B is on the car right now.</summary>
        public bool LensCoversShown
        {
            get
            {
                var def = cachedDef;
                return def != null && def.HasLensVariant && bodyFilter != null &&
                       bodyFilter.sharedMesh == def.lensBodyMesh;
            }
        }

        /// <summary>Show B (true) or A on this car, now.</summary>
        public void SetLensCovers(bool on)
        {
            lensCovers = on;
            var def = Def;
            if (def == null) return;
            // B is refused with parts open (CarParts.Allowed): every part shuts first
            if (on) CarParts.TearDown(bodyFilter);
            Debug.Assert(!on || CarParts.Find(bodyFilter) == null, "[CarParts] lens B with parts open");
            if (bodyFilter != null && !on && bodyFilter.sharedMesh == def.lensBodyMesh)
                bodyFilter.sharedMesh = def.bodyMesh;
            DressLenses(def);
            CarCovers.Dress(bodyFilter, def);
        }

        /// <summary>
        /// Put B on (or A back). The two cover objects are made the first time
        /// a shell WITH a variant is applied in play, picked or not, and then
        /// only switched: the cockpit (CockpitInterior.CollectShell) and the
        /// car's own reflection (CarReflections) gather the car's renderers
        /// once, and a cover made after that would float in the cockpit view
        /// and show in the car's own reflection. Never made at bake time
        /// (nothing picks B in a saved scene).
        /// </summary>
        void DressLenses(CarModelDef def)
        {
            bool has = def != null && def.HasLensVariant && bodyFilter != null;
            bool on = has && lensCovers;
            if (!has || (!on && lensRenderers[0] == null && !Application.isPlaying))
            {
                for (int i = 0; i < 2; i++) if (lensRenderers[i] != null) lensRenderers[i].enabled = false;
                return;
            }
            if (on) bodyFilter.sharedMesh = def.lensBodyMesh;
            for (int i = 0; i < 2; i++)
            {
                var r = lensRenderers[i];
                if (r == null)
                {
                    var go = new GameObject(i == 0 ? "LensCoverHead" : "LensCoverTail");
                    go.layer = bodyFilter.gameObject.layer;
                    go.transform.SetParent(bodyFilter.transform, false);
                    go.AddComponent<MeshFilter>();
                    r = go.AddComponent<MeshRenderer>();
                    // A clear cover throws no shadow (and PSX/CarLens is not a
                    // caster SunShadows knows anyway), and takes none on itself.
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    lensRenderers[i] = r;
                }
                // The body's rendering layers (SpeedBlur's car mask) and layer.
                if (bodyRenderer != null) r.renderingLayerMask = bodyRenderer.renderingLayerMask;
                r.gameObject.layer = bodyFilter.gameObject.layer;
                r.GetComponent<MeshFilter>().sharedMesh = i == 0 ? def.lensHeadMesh : def.lensTailMesh;
                var m = i == 0 ? def.lensHeadMaterial : def.lensTailMaterial;
                PSXTexDecode.Stamp(m);
                r.sharedMaterial = m;
                r.enabled = on;
            }
        }

        /// <summary>
        /// Fit the chassis to the shell as well as re-skinning it. On by
        /// default: a 1969 Charger is 60 cm longer in the wheelbase than the FD
        /// this game was tuned around, and having it turn in like an FD is a
        /// bigger lie than the mesh swap fixes. Turn it off to get the old
        /// behaviour - every car on the FD's exact footprint - if a handling
        /// change ever needs to be isolated from the body.
        /// </summary>
        public bool applyGeometry = true;

        /// <summary>Give this car the shell its catalog entry deserves.</summary>
        public void ApplySpec(CarSpec spec)
        {
            if (spec == null) return;
            var def = CarModelLibrary.LoadFor(spec);
            if (def == null) return;
            // Salt the livery with the id so two identical opponents are not
            // guaranteed to be the same colour when the catalog colour is
            // missing or when several liveries tie.
            widthMm = spec.widthMm;
            specGeometry = CarModelLibrary.SpecGeometry.Of(spec);
            if (specIdForBay != spec.id) CarEngineBay.Release(bodyFilter);   // another row: perhaps another engine
            specIdForBay = spec.id;
            CarEngineBay.Note(bodyFilter, spec);   // carparts: the engine's shape
            Apply(def, def.SkinFor(spec.color, Mathf.Abs(spec.id != null ? spec.id.GetHashCode() : 0) % 97));
        }

        CarModelDef cachedDefForBay;
        string specIdForBay;

        public void ApplyKey(string key, int skin)
        {
            widthMm = 0;
            specGeometry = default;
            Apply(CarModelLibrary.Load(key), skin);
        }

        /// <summary>Another shell's wheels on this car (WheelSets), kept here so
        /// a repaint's Apply cannot lose them; empty for its own.</summary>
        public string wheelKey = "";

        void ApplyWheelDonor(CarModelDef def)
        {
            if (string.IsNullOrEmpty(wheelKey) || wheelKey == def.key) return;
            var donor = CarModelLibrary.Load(wheelKey);
            if (donor == null || donor.wheelMesh == null) return;
            var ratio = CarModelLibrary.WheelRatio(def, donor);
            var mat = CarModelLibrary.WheelMaterial(donor);
            PSXTexDecode.Stamp(mat);
            if (LifeSim.WheelKinds.DesignOf(wheelKey) != null)   // (a wheel of the shop's own: made for this car in its size, the light one on the road)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (!WheelDraw.Own(wheelKey, Applied, specGeometry, i, true, out var mesh, out var sheet)) continue; if (wheelFilters[i] != null) wheelFilters[i].sharedMesh = mesh;
                    if (wheelRenderers[i] != null) wheelRenderers[i].sharedMaterial = sheet; CarPaint.DullWheels(wheelRenderers[i]); if (wheelHolders[i] != null) wheelHolders[i].localScale = Vector3.one;
                }
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                if (wheelFilters[i] != null) wheelFilters[i].sharedMesh = donor.wheelMesh;
                if (wheelRenderers[i] != null && mat != null) wheelRenderers[i].sharedMaterial = mat;
                CarPaint.DullWheels(wheelRenderers[i]);
                if (wheelHolders[i] != null)
                    wheelHolders[i].localScale = Vector3.Scale(wheelHolders[i].localScale, ratio);
            }
        }

        public void Apply(CarModelDef def, int skin)
        {
            if (def == null) return;
            modelKey = def.key;
            cachedDef = def;
            // ONE fit (CarModelLibrary.Fit) for the body, the wheels and the
            // chassis - the same one the garage, the props and the previews
            // draw. With the chassis left alone (applyGeometry off) the wheels
            // stay on the model's track, so the body keeps its shape too.
            fit = SolveFit(def);
            fitSolved = true;
            var f = AppliedFit(def);
            applied = f;
            appliedSolved = true;
            hubMax = SolveHubMax(def, f);

            var mat = PaintMix.MaterialFor(def, skin);   // a baked livery, or a mixed colour (paint-1224)
            skinIndex = PaintMix.Worn(def, skin);

            // a re-dress always starts shut (CarParts: the closed body back, parts gone)
            CarParts.TearDown(bodyFilter);
            if (cachedDefForBay != def) CarEngineBay.Release(bodyFilter);   // another shell: another engine
            cachedDefForBay = def;
            if (bodyFilter != null) bodyFilter.sharedMesh = def.bodyMesh;
            PSXTexDecode.Stamp(mat);   // a livery's 16-bit sheet is decoded in the shader
            if (bodyRenderer != null && mat != null) bodyRenderer.sharedMaterial = mat;
            // The arches raised to take the sheet's tyres where this shell is a
            // stand-in too small for them (ArchFlare; 0 = untouched).
            ArchFlare.Stamp(bodyRenderer, def, f);
            // The lens variant (B), when picked and when this shell has one;
            // A otherwise, covers put away.
            DressLenses(def);
            // The clear lamp covers over the body (CarCovers; none on B).
            CarCovers.Dress(bodyFilter, def);
            CrashBody.Warm(def, TryGetComponent<AIDriver>(out _) ? CrashWorker.Grid : CrashWorker.Player);   // DAMAGE-1224 (LAB "crashbody"): ready to bend long before it is hit
            if (bodyRoot != null)
            {
                bodyRoot.localRotation = Quaternion.Euler(0f, def.bodyYaw, 0f);
                // Z as well as Y. The rig's wheels are symmetric about its own
                // origin and the pack's models are not symmetric about theirs —
                // leaving this at zero is what put a GTO's wheels a quarter of a
                // metre behind its arches.
                // Slid with the stretch, so the axle midpoint stays on the origin;
                // lifted with the tyres, so the hubs stay in the arches.
                bodyRoot.localPosition = new Vector3(0f, f.bodyY, f.bodyZ);
                // As wide and as long as the real car (the lamps hang off this
                // root and move with it).
                bodyRoot.localScale = f.BodyScale(def.bodyYaw);
            }

            // Wheels ride on the body's livery: the pack draws them on a neutral
            // patch of the same sheet, so they stay grey while the paint changes.
            // The FD is the exception and carries its own wheel material.
            var wheelMat = def.wheelMaterial != null ? def.wheelMaterial : mat;
            PSXTexDecode.Stamp(wheelMat);
            for (int i = 0; i < 4; i++)
            {
                if (wheelFilters[i] != null) wheelFilters[i].sharedMesh = def.wheelMesh;
                if (wheelRenderers[i] != null && wheelMat != null) wheelRenderers[i].sharedMaterial = wheelMat;
                CarPaint.DullWheels(wheelRenderers[i]);
                // Each tyre at the sheet's size, cambered in where it would
                // stand out past the arch.
                f.PlaceHolder(wheelHolders[i], i);
            }
            ApplyWheelDonor(def);
            InspectionGear.BindLive(this, def);

            if (blobShadow != null)
            {
                blobShadow.localScale = new Vector3(def.blobSize.x * f.sx, def.blobSize.y * f.sz, 1f);
                // Under the BODY, which is no longer over the rig's origin.
                var bs = blobShadow.localPosition;
                blobShadow.localPosition = new Vector3(0f, bs.y, f.bodyZ);
            }

            if (!applyGeometry || car == null) return;

            if (box != null)
            {
                box.center = f.P(def.colliderCenter);
                box.size = new Vector3(def.colliderSize.x * f.sx, def.colliderSize.y, def.colliderSize.z * f.sz);
            }
            // TO SPEC: the sheet's wheelbase, each axle's track and tyre; the
            // gearbox turns through the DRIVEN axle's tyre.
            car.wheelbase = f.wheelbase;
            car.trackWidth = f.trackF;
            car.trackWidthRear = f.trackR;
            car.wheelRadiusFront = f.radiusF;
            car.wheelRadiusRear = f.radiusR;
            car.wheelRadius = f.driveRadius;
            car.RebuildGeometry();
        }
    }
}

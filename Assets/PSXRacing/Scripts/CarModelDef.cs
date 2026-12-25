using UnityEngine;

namespace PSXRacing
{
    /// <summary>How the engine sits in the bay (5A `Engine_Mount.layout`).</summary>
    public enum EngineLayout { Unknown, Longitudinal, Transverse }

    /// <summary>
    /// One drivable body shell: the meshes, the liveries, and the handful of
    /// measurements the chassis needs to wear it.
    ///
    /// Everything here is MEASURED at bake time from the imported OBJ (see
    /// CarModelBaker) rather than typed in. The pack ships its models in metres
    /// with the wheels as named sub-objects, so the axles, the track, the tyre
    /// radius and the body box are all readable off the mesh - and reading them
    /// is the only way to be sure which way round Unity's OBJ importer put the
    /// car. A hand-written table would be four numbers per model that quietly
    /// disagree with the geometry the moment the pack updates.
    ///
    /// One prefab per model lives under Resources/CarModels, so a race loads the
    /// two or three shells its grid actually needs rather than all sixteen.
    /// </summary>
    public class CarModelDef : MonoBehaviour
    {
        [Tooltip("Library key, e.g. skyline_r32.")]
        public string key;
        [Tooltip("Human-readable, for the mapping report and debugging.")]
        public string displayName;

        public Mesh bodyMesh;
        /// <summary>One wheel, re-centred on its own axle so the car can spin
        /// it. Taken from the model's right-hand wheel: the rig mirrors it onto
        /// the left with a 180 degree yaw, the same as the built-in FD.</summary>
        public Mesh wheelMesh;

        /// <summary>One shared material per livery. Baked as assets rather than
        /// instanced at runtime: two opponents in the same shell and the same
        /// colour should be one draw material, and WebGL should not be building
        /// materials on the frame a race starts.</summary>
        public Material[] skinMaterials;
        public string[] skinNames;
        /// <summary>The far level (key_far.obj), where the delivery has one: body and standing wheels in one mesh, the body's
        /// frame and sheet. Traffic and parked cars wear it past 80 m (TrafficModels.OwnFarM) or 28 m (CityPropKit).</summary>
        public Mesh farMesh;
        /// <summary>Overrides the body livery on the wheels. Only the built-in
        /// FD needs one: its wheel UVs sit ON the painted part of the sheet, so
        /// a red car would otherwise get red wheels. Every model in the pack
        /// paints its wheels on a neutral patch and leaves this null.</summary>
        public Material wheelMaterial;
        /// <summary>Mean colour of each livery, baked so a car can be given the
        /// one nearest the colour its catalog entry claims.</summary>
        public Color[] skinColors;

        /// <summary>Yaw that turns the model to face +Z.</summary>
        public float bodyYaw;
        /// <summary>Lift that puts the model's own wheel CENTRE on the height
        /// the rig hangs its hubs at, which is wheelRadius - i.e. the tyre
        /// scale is folded in here too. Putting the model's contact patch on
        /// y = 0 instead looks right until you notice the hub sitting a
        /// centimetre or two below the middle of the arch, because the drawn
        /// tyre is 7% smaller than the one the arch was modelled around.</summary>
        public float bodyYOffset;

        /// <summary>
        /// Slide along the car that puts the model's own axle midpoint on the
        /// rig's origin.
        ///
        /// The rig hangs its four wheels symmetrically about that origin, at
        /// +/- wheelbase/2. Almost nothing in the pack is modelled that way:
        /// a '66 GTO's axles straddle a point 25 cm ahead of its mesh origin,
        /// a '69 Charger's 20 cm, and with the body pinned at the origin every
        /// one of those centimetres is a wheel sitting behind its own arch.
        /// MEASURED from the two axle OBJs, so it costs nothing to be right.
        /// </summary>
        public float bodyZOffset;

        public float wheelbase = 2.425f;
        public float trackWidth = 1.46f;
        public float wheelRadius = 0.31f;
        /// <summary>Scale on the wheel mesh. The project has always run the FD's
        /// tyre at 0.93 so it sits in the arch rather than proud of it; the same
        /// factor is folded into wheelRadius above, so the visible tyre is the
        /// one the physics is using.</summary>
        public float wheelMeshScale = 0.93f;

        /// <summary>
        /// THE REAR AXLE, MEASURED (2026-10-07, "everything to spec"): the
        /// model's own rear track, and its rear tyre's radius and section
        /// width, all as modelled (no 0.93). Several shells are staggered or
        /// carry a wider rear track, and CarModelLibrary.Fit compares the spec
        /// tyre against the wheel the model drew at EACH axle. Zero = never
        /// measured (a prefab baked before these existed, or the built-in FD):
        /// the front axle stands in.
        /// </summary>
        public float trackRear;
        public float tyreRadiusRear;
        public float tyreWidthRear;
        /// <summary>
        /// The LOWER body's width (bottom 55% of its height, so no mirrors),
        /// in the car's frame, measured at bake time. The across-scale is
        /// meant to set exactly this to the real car's width - but the pack's
        /// OBJs import unreadable, so measuring at runtime fell back to the
        /// mesh BOUNDS, mirrors and all, and every shell came out 5-10% too
        /// narrow (an FD at 1.65 m for its 1.76). Zero = never baked.
        /// </summary>
        public float lowerBodyWidth;

        /// <summary>
        /// Base of the windscreen, in the same car-local frame as the collider:
        /// Z along the car with +Z out of the nose, Y with the tyre contact
        /// patch at zero. MEASURED off the body mesh by CarModelBaker.
        ///
        /// This exists for the bonnet camera. Placing that camera at a fixed
        /// FRACTION of the car's length is wrong in the way that matters most —
        /// a Superbird's bonnet is nearly two metres long and a 1970s Civic's is
        /// barely half of that, so one fraction puts the lens inside the cabin
        /// on one car and out over the front bumper on the other.
        /// </summary>
        public float cowlZ;
        /// <summary>
        /// Height of the bodywork at <see cref="cowlZ"/> — or anywhere ahead of
        /// it, whichever is higher. The bonnet camera has to clear the whole
        /// bonnet, not just the slice it stands on, and a scoop or a raised
        /// centre crest would otherwise be modelled as thin air.
        /// </summary>
        public float cowlY = 0.9f;

        /// <summary>Front-most point of the bodywork, in the same frame as
        /// <see cref="cowlZ"/>. The bumper camera is placed from this rather
        /// than from the collider: the box is a SHRUNK fit, so its front face
        /// sits a good 10 cm inside the nose of the mesh and a camera set just
        /// ahead of the box ends up inside the car's own bodywork.</summary>
        public float noseZ = 2.15f;
        /// <summary>Top of the bodywork, measured. The collider box is a
        /// SHRUNK fit (ColliderFit), so deriving a roofline from it puts a roof
        /// camera inside the cabin on anything tall.</summary>
        public float roofY = 1.25f;

        /// <summary>
        /// THE LAMPS, MEASURED (owner, 2026-09-26: "headlights and taillights
        /// are not correctly seated on models... off of the car, in the car, in
        /// front of or behind"). The RIGHT-hand head and tail lamp in the same
        /// frame as <see cref="cowlZ"/> (the left is the mirror), seated ON the
        /// outer surface of the shell; the surface's outward normal there; and
        /// the lens's width and height. Found by CarLampFinder from the sheet's
        /// lamp texels, else a surface probe at the usual lamp line. A zero
        /// size means never measured: CarLights falls back to the bounds.
        /// </summary>
        public Vector3 headLamp;
        public Vector3 headLampNormal = Vector3.forward;
        public Vector2 headLampSize;
        public Vector3 tailLamp;
        public Vector3 tailLampNormal = Vector3.back;
        public Vector2 tailLampSize;
        public bool LampsMeasured => headLampSize.x > 0f && tailLampSize.x > 0f;

        /// <summary>
        /// POP-UP LAMPS (owner, 2026-10-03: "There should be two models for
        /// NSX. One with headlights down and one with headlights flipped-up").
        /// The same body with its lamps raised, in <see cref="bodyMesh"/>'s
        /// own frame and scale, so it wears the same yaw and offsets and the
        /// two coincide everywhere but the lamps; the wheels are shared. Null
        /// for a car with fixed lamps. CarLights puts it on the body's
        /// MeshFilter while the running lights are on and puts
        /// <see cref="bodyMesh"/> back when they go off - one mesh either
        /// way, so no extra draw. Everything else (collider, cowl, the chase
        /// silhouette) is measured off the DOWN body.
        /// </summary>
        public Mesh lampsUpMesh;
        /// <summary>The head lamp on the RAISED pods, measured off
        /// <see cref="lampsUpMesh"/> as <see cref="headLamp"/> is off the
        /// body. The head lenses and beams are only ever lit with the pods
        /// up, so CarLights seats them here whenever this was measured.</summary>
        public Vector3 headLampUp;
        public Vector3 headLampUpNormal = Vector3.forward;
        public Vector2 headLampUpSize;
        public bool HasPopUps => lampsUpMesh != null;
        public bool PopUpLampsMeasured => lampsUpMesh != null && headLampUpSize.x > 0f;

        /// <summary>The body to show with the running lights on or off.</summary>
        public Mesh BodyMeshFor(bool lightsOn) => lightsOn && lampsUpMesh != null ? lampsUpMesh : bodyMesh;

        /// <summary>
        /// THE LENS VARIANT ("B", the owner's R32 lens test v04, 2026-10-16):
        /// the same body with its lamp optics RECESSED (headlamp backings 22 mm
        /// deep, rear 12 mm, dark cavity walls) behind separate CLEAR COVERS,
        /// against the opaque painted lamps of <see cref="bodyMesh"/> ("A").
        /// All three meshes are in the body's own frame and scale, on the same
        /// atlas UVs, so they wear the same yaw, offsets and livery and the two
        /// bodies coincide everywhere but the lamps; collider, cowl, lamps and
        /// the chase silhouette stay measured off A. Null for a shell without
        /// one. CarBody puts <see cref="lensBodyMesh"/> on the body's filter
        /// and the covers on two children of it (PSX/CarLens, no shadow) when
        /// the debug bench picks B (CarBody.SetLensCovers).
        /// </summary>
        public Mesh lensBodyMesh;
        public Mesh lensHeadMesh;
        public Mesh lensTailMesh;
        /// <summary>The covers' materials (PSX/CarLens), front and rear: his
        /// opacity / tint / smoothness per cover, the body atlas as the tint.</summary>
        public Material lensHeadMaterial;
        public Material lensTailMaterial;
        public bool HasLensVariant => lensBodyMesh != null && lensHeadMesh != null && lensTailMesh != null &&
                                      lensHeadMaterial != null && lensTailMaterial != null;

        /// <summary>THE CLEAR LAMP COVERS over the ordinary body (owner,
        /// 2026-11-11: "Why don't I see the headlight lens on cars?"): every
        /// clear cover the delivery carries, head and tail in one mesh, in the
        /// body's own frame (export_models.mjs `_covers.obj`), and the same over
        /// the lamps-up body for a pop-up shell. Drawn by CarCovers with
        /// <see cref="coverMaterial"/> (PSX/CarLens). Null for a shell whose
        /// source has none.</summary>
        public Mesh coverMesh;
        public Mesh coverUpMesh;
        public Material coverMaterial;

        /// <summary>
        /// OPENING PARTS (carparts, vehicle spec 5A; owner 2026-11-26: "rigged
        /// cars (hood, doors, trunk)", "engine models in engine bay"). All
        /// optional: null or empty = today's car, and a prefab baked before
        /// these existed loads unchanged. <see cref="bodyMesh"/> stays the
        /// CLOSED car (Body and its outer panels merged), so a shut car draws
        /// exactly as before; <see cref="bodyOpenMesh"/> (Body with its
        /// apertures, Jamb_L, Jamb_R, Bay, TrunkWell) goes on the body's
        /// filter only while a part is open, and each open panel is then drawn
        /// on its own (CarParts). Every mesh and point here is in the body
        /// OBJ's frame after the converter's scale, i.e. <see cref="bodyMesh"/>'s.
        /// </summary>
        public Mesh bodyOpenMesh;
        /// <summary>DAMAGE-1224: <see cref="bodyOpenMesh"/> with the pop-up lamps RAISED (a pop-up car's second
        /// body, cut along the same lines: its panels are the same objects). Null for a car with fixed lamps.</summary>
        public Mesh bodyOpenUpMesh;
        /// <summary>One per outer panel present (Hood, Trunk or Hatch, Door_L,
        /// Door_R, Door_RL, Door_RR).</summary>
        public OpeningPart[] openingParts;
        /// <summary>DAMAGE-1224, THE LOOSE PANELS (Bumper_F, Bumper_R, Fender_L, Fender_R; parts.json `loose`): cut
        /// out of <see cref="bodyOpenMesh"/> like the ones that open, but they open for nobody (openDeg 0): they
        /// hang from one of their two mounts, or are gone.</summary>
        public OpeningPart[] looseParts;

        [System.Serializable]
        public struct OpeningPart
        {
            /// <summary>Hood | Trunk | Hatch | Door_L | Door_R | Door_RL | Door_RR</summary>
            public string name;
            /// <summary>The outer skin + its _Inner + what it carries (lenses,
            /// mirror inserts, a spoiler), merged; body mesh space.</summary>
            public Mesh mesh;
            /// <summary>A point on the hinge line, body mesh space.</summary>
            public Vector3 pivot;
            /// <summary>Unit hinge axis, body mesh space; a positive angle opens.</summary>
            public Vector3 axis;
            /// <summary>How far it opens, positive degrees (0 = a loose panel).</summary>
            public float openDeg;
            /// <summary>A loose panel's two end mounts, body mesh space (a fender's: the rear bolt, the front one).</summary>
            public Vector3 mountA, mountB;
            /// <summary>A clear cover the panel carries (a lid's lamp cover),
            /// drawn with <see cref="coverMaterial"/> on the moving part; null
            /// for none.</summary>
            public Mesh coverMesh;
        }

        /// <summary>The clear covers that sit on Body (no lid's), drawn over
        /// <see cref="bodyOpenMesh"/>; <see cref="coverMesh"/> (every cover)
        /// stays the closed body's.</summary>
        public Mesh coverOpenMesh;
        /// <summary>...and over <see cref="bodyOpenUpMesh"/> (the raised lamps' own).</summary>
        public Mesh coverOpenUpMesh;

        /// <summary>The engine's seat (5A `Engine_Mount`): origin on the crank
        /// centreline at the flywheel face, +Y along the crank to the timing
        /// end, +Z up the bore (or the banks' bisector). Body mesh space.
        ///
        /// STAGE 4, READ THIS FIRST - THE MIRROR. Unity's OBJ importer negates x,
        /// so the imported frame is the source (GLB) frame mirrored. The baker
        /// (CarModelBaker.BakeOpeningParts) keeps +Y and +Z as authored (x
        /// negated) and builds the rotation from them, so the imported mount's
        /// +X is the SOURCE's -X. Hence: <see cref="engineDownpipeSide"/> is
        /// measured in the imported frame (the source's "+X" reads -1 here), and
        /// a Kit_ empty's yaw is stored as Euler(0, -yaw, 0). An engine model
        /// imported the same way (OBJ) is mirrored the same way, so its own
        /// exhaust_side must be read in ITS imported frame too before the two
        /// are compared (reflect when they differ); never mix a source-frame side
        /// with an imported-frame one.</summary>
        public bool hasEngineMount;
        public Vector3 engineMountPos;
        public Quaternion engineMountRot = Quaternion.identity;
        public EngineLayout engineLayout;
        /// <summary>Six distances in the mount's frame (front, back, left,
        /// right, up, down), metres, from the origin to the nearest bay surface.</summary>
        public float[] engineClearBox;
        /// <summary>Where the downpipe leaves the bay, body mesh space.</summary>
        public Vector3 engineDownpipe;
        /// <summary>+1 = the mount's +X side, -1 = its -X side; 0 = unknown.</summary>
        public sbyte engineDownpipeSide;
        /// <summary>The bay kit's seats on Bay (`Kit_Battery`, `Kit_Radiator`...).</summary>
        public KitMount[] kitMounts;

        [System.Serializable]
        public struct KitMount
        {
            public string name;
            public Vector3 pos;
            public Quaternion rot;
        }

        /// <summary>This shell has panels that open (5A art, or the test stand-in).</summary>
        public bool HasParts => openingParts != null && openingParts.Length > 0;
        /// <summary>...and panels that can only come off.</summary>
        public bool HasLoose => looseParts != null && looseParts.Length > 0;

        /// <summary>The def this shell's parts come from while it is not the shell itself (the test stand-in sets it).</summary>
        [System.NonSerialized] public CarModelDef partsFrom;
        CarModelDef Parts => partsFrom != null ? partsFrom : this;

        /// <summary>The open body with the lamps up or down (null: no open body).</summary>
        public Mesh OpenBodyFor(bool lightsOn) => lightsOn && bodyOpenUpMesh != null ? bodyOpenUpMesh : bodyOpenMesh;
        /// <summary>Is <paramref name="m"/> this shell's open body, lamps down or up?</summary>
        public bool IsOpenBody(Mesh m)
        {
            m = CrashBody.Rest(m);
            var p = Parts;
            return m != null && (m == p.bodyOpenMesh || m == p.bodyOpenUpMesh);
        }

        /// <summary>Is <paramref name="m"/> one of THIS shell's bodies (closed,
        /// lamps-up or open)? The one test every reader that finds the body by
        /// mesh identity uses, so the open body is never taken for a new shell.
        /// The lens body B is deliberately not one of them (CarBody owns it).</summary>
        public bool IsBodyOf(Mesh m)
        {
            m = CrashBody.Rest(m);   // DAMAGE-1224: a car's bent body is still this shell's
            return m != null && (m == bodyMesh || m == lampsUpMesh || IsOpenBody(m));
        }

        /// <summary><see cref="IsBodyOf(Mesh)"/> for a def that may be null.</summary>
        public static bool IsBodyOf(CarModelDef def, Mesh m) => def != null && def.IsBodyOf(m);

        public Vector3 colliderCenter = new Vector3(0f, 0.72f, 0.05f);
        public Vector3 colliderSize = new Vector3(1.72f, 1.0f, 4.1f);
        /// <summary>Width/length of the blob shadow quad.</summary>
        public Vector2 blobSize = new Vector2(2.3f, 4.6f);

        public int SkinCount => skinMaterials != null ? skinMaterials.Length : 0;

        /// <summary>
        /// Pick the livery closest to a catalog colour, falling back to a
        /// salted index when the entry has no usable colour.
        /// </summary>
        public int SkinFor(string hexColor, int salt)
        {
            int n = SkinCount;
            if (n == 0) return -1;
            if (skinColors == null || skinColors.Length != n ||
                string.IsNullOrEmpty(hexColor) ||
                !ColorUtility.TryParseHtmlString(hexColor, out var want))
                return (salt % n + n) % n;

            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = skinColors[i];
                // Weighted RGB: the eye separates liveries mostly on hue, and
                // plain Euclidean RGB keeps handing a dark red car a dark green
                // one on the grounds that both are simply dark.
                float dr = (c.r - want.r) * 1.2f, dg = (c.g - want.g) * 1.4f, db = (c.b - want.b) * 0.9f;
                float d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }
}

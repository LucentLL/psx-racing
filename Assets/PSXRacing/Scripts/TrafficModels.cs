using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHICH MODEL A TRAFFIC CAR WEARS, AND ON WHICH ROAD (2026-11-15).
    ///
    /// The owner bought "UAA - City Props - Vehicles" on 11-07 and asked for
    /// its cars "to REPLACE the placeholder Sketchfab traffic models (vans
    /// etc.), not the generated ones". The placeholders were two keys of
    /// <see cref="TrafficSystem.Keys"/>: camry_2001 (a ripped PS1 saloon) and
    /// ford_transit (a Sketchfab van), each dealt twice in every nineteen
    /// cars. With the kit (<see cref="TrafficKit"/>) present they are gone
    /// from every traffic list, and the pack's seventeen vehicles are dealt
    /// with the owner's own models and the catalogue shells:
    ///
    ///   RaceMix    the race tracks, the mountain stages, the title screen
    ///              (TrafficSystem): cars, wagons, the SUV, vans - nothing
    ///              longer than a van on a two-lane road.
    ///   CityMix    Charlotte (CityTraffic), forty-eight pool slots: the same
    ///              cars plus the box truck, the bus, the rig, the taxis and
    ///              the police car, each held to the roads it belongs on
    ///              (<see cref="Fits"/>).
    ///   ParkedMix  the parked cars the builder places (race-track streets,
    ///              the neighbourhood).
    ///
    /// No kit (a checkout without the store files, a web or phone pass), or
    /// PSX_TRAFFIC_UAA=0: every list is today's, model for model, and Fits
    /// answers yes to everything.
    /// </summary>
    public static class TrafficModels
    {
        public const int Car = 0, Van = 1, Taxi = 2, Police = 3, Truck = 4, Bus = 5, Rig = 6;
        public static readonly string[] KindNames = { "car", "van", "taxi", "police", "truck", "bus", "rig" };

        /// <summary>PSX_TRAFFIC_UAA=0: the traffic as it was.</summary>
        public static bool SwitchOn = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_UAA") != "0";

        static TrafficKit kit;
        static bool looked;
        static readonly Dictionary<string, TrafficKit.Entry> byKey = new Dictionary<string, TrafficKit.Entry>();
        static string[] raceKeys, cityKeys, parkedKeys;

        /// <summary>Forget what was loaded (a tool that re-bakes the kit or
        /// flips the switch inside one editor session; every play start).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            looked = false; kit = null; byKey.Clear();
            raceKeys = cityKeys = parkedKeys = null;
            heldCap = -1;
        }

        static void Look()
        {
            if (looked) return;
            looked = true;
            byKey.Clear();
            kit = SwitchOn ? Resources.Load<TrafficKit>(TrafficKit.ResourcePath) : null;
            if (kit == null || kit.entries == null) { kit = null; return; }
            foreach (var e in kit.entries)
            {
                if (e == null || string.IsNullOrEmpty(e.key) || e.def == null || e.def.bodyMesh == null || e.def.wheelMesh == null) continue;
                byKey[e.key] = e;
                // What it wears, stamped before anything draws it (PSXTexDecode).
                if (e.def.skinMaterials != null) foreach (var m in e.def.skinMaterials) PSXTexDecode.Stamp(m);
                PSXTexDecode.Stamp(e.def.wheelMaterial);
            }
            if (byKey.Count == 0) kit = null;
        }

        /// <summary>Is the pack in this build, and switched on?</summary>
        public static bool On { get { Look(); return kit != null; } }
        public static int KitCount { get { Look(); return byKey.Count; } }

        public static TrafficKit.Entry Entry(string key)
        {
            Look();
            return key != null && byKey.TryGetValue(key, out var e) ? e : null;
        }

        public static bool IsKitKey(string key) => key != null && key.StartsWith("uaa_");

        // ---- who has left ----------------------------------------------------
        /// <summary>
        /// OLD BODIES AND THE MODEL THAT TOOK THEIR PLACE (owner, 2026-12-24, slide 5, under a picture of uaa_sedan_mid: "Old crown
        /// vic should not be in game after adding updated models. Old traffic cars will also soon be replaced with overhauled models").
        ///
        /// THE ONE PLACE TO EDIT when his next traffic car arrives: bake it (CarModelLibrary.Models, export_models.mjs with `far`), then
        /// add a line "old key -> new key" here. Every list below, the parked cars (CityPropKit, the builder's) and the lists of a
        /// build without the pack go through <see cref="Current"/>; the pack's baker leaves the old body out of the kit altogether.
        /// </summary>
        static readonly Dictionary<string, string> TakenOver = new Dictionary<string, string>
        {
            { "uaa_sedan_mid", "crown_victoria" },    // the pack's full-size sedan of the nineties: the car in his picture
            { "uaa_sedan_box", "crown_victoria" },    // ...and of the eighties
            { "uaa_taxi", "fullsize_taxi" },          // the same two bodies as cabs and as the police car
            { "uaa_taxi_box", "fullsize_taxi" },
            { "uaa_police", "fullsize_police" },
            { "uaa_sedan_96", "sedan_98" },           // the pack's mid-size sedan of the nineties (130 triangles)
            { "camry_2001", "sedan_98" },             // the first mid-size placeholder (parking lots, a build without the pack)
        };
        /// <summary>The table, for the self-test (LifeSimSelfTest.Traffic.cs).</summary>
        public static IReadOnlyDictionary<string, string> Successors => TakenOver;
        /// <summary>A picture job sets this to show an old body beside its successor; never on in the game.</summary>
        public static bool ShowOld;
        /// <summary>The body that stands for this key today.</summary>
        public static string Current(string key) => !ShowOld && key != null && TakenOver.TryGetValue(key, out var now) ? now : key;
        /// <summary>Has a newer model taken this body's place?</summary>
        public static bool Retired(string key) => Current(key) != key;
        /// <summary>A list with every retired body as its successor.</summary>
        public static string[] Current(string[] keys) => System.Array.ConvertAll(keys, Current);

        // ---- the lists ------------------------------------------------------
        // uaa_* = the pack; crown_victoria, sedan_98, fullsize_* = the owner's
        // own models; the rest = the catalogue's everyday shells.
        static readonly string[] RaceMix =
        {
            "crown_victoria", "uaa_van_cargo", "sedan_98", "uaa_wagon_box", "uaa_suv",
            "uaa_sedan_old", "jdm_pickup", "crown_victoria", "uaa_sedan_lux", "uaa_van_pass",
            "volvo_estate", "sedan_98", "uaa_sedan_small", "fullsize_taxi", "uaa_wagon_wood",
            "bmw_e30", "crown_victoria", "audi_saloon", "fullsize_police", "sedan_98",
            "euro_hatch", "landrover", "fullsize_trooper", "citroen_cx", "classic_van",
        };

        /// <summary>Forty-eight pool slots (the desktop cap once, the PC's 96
        /// twice, a phone's 24 the first half): 17 of the pack's everyday
        /// cars, 5 of its trucks and its bus, 18 of the owner's own (his
        /// full-size and his mid-size sedan six times each in six paints
        /// each, three taxis, two police cars, a trooper) and 8 catalogue
        /// shells once each. (2026-12-24: nine slots of the pack's older
        /// full-size and mid-size sedans went to his, <see cref="TakenOver"/>.)</summary>
        static readonly string[] CityMix =
        {
            "crown_victoria", "uaa_van_cargo", "uaa_sedan_old", "sedan_98", "uaa_suv", "uaa_wagon_box", "crown_victoria", "uaa_truck_box",
            "uaa_sedan_lux", "fullsize_taxi", "sedan_98", "uaa_van_pass", "uaa_bus", "uaa_sedan_small", "volvo_estate", "uaa_wagon_wood",
            "fullsize_police", "crown_victoria", "jdm_pickup", "sedan_98", "uaa_rig", "uaa_van_cargo", "bmw_e30", "uaa_sedan_old",
            "fullsize_taxi", "uaa_suv", "crown_victoria", "uaa_sedan_small", "audi_saloon", "uaa_wagon_box", "uaa_truck_box", "sedan_98",
            "uaa_sedan_lux", "crown_victoria", "uaa_van_pass", "fullsize_trooper", "landrover", "sedan_98", "fullsize_taxi", "uaa_wagon_wood",
            "euro_hatch", "uaa_van_cargo", "fullsize_police", "uaa_rig", "citroen_cx", "crown_victoria", "classic_van", "sedan_98",
        };

        static readonly string[] ParkedMix =
        {
            "crown_victoria", "uaa_sedan_old", "uaa_van_cargo", "jdm_pickup", "sedan_98", "uaa_suv",
            "classic_van", "uaa_wagon_wood", "volvo_estate", "uaa_sedan_small", "crown_victoria", "landrover",
            "sedan_98", "bmw_e30", "uaa_van_pass", "euro_hatch", "uaa_wagon_box", "citroen_cx",
            "uaa_sedan_lux", "audi_saloon", "fullsize_police",
        };

        /// <summary>A list with the kit keys this kit does not carry dropped
        /// (a partial bake still deals what it has).</summary>
        static string[] Present(string[] mix, string[] without)
        {
            Look();
            if (kit == null) return Current(without);
            var l = new List<string>(mix.Length);
            foreach (var k0 in mix) { var k = Current(k0); if (!IsKitKey(k) || byKey.ContainsKey(k)) l.Add(k); }
            return l.Count > 0 ? l.ToArray() : Current(without);
        }

        static string At(string[] a, int i) => a[((i % a.Length) + a.Length) % a.Length];

        /// <summary>The i-th car of a race's pool (TrafficSystem).</summary>
        public static string RaceKey(int i) => At(raceKeys ?? (raceKeys = Present(RaceMix, TrafficSystem.Keys)), i);
        /// <summary>The i-th car of the city's pool (CityTraffic).</summary>
        public static string CityKey(int i) => At(cityKeys ?? (cityKeys = Present(CityMix, TrafficSystem.Keys)), i);
        /// <summary>PSX_TRAFFIC_UAA_PARKED=1 (read when a scene is BUILT): the
        /// builders' parked cars dealt from the pack too. Default OFF
        /// (2026-11-16): no venue's theme places PlaceParkedCars' cars today,
        /// the neighbourhood's list has no placeholder in it, and no rebuilt
        /// scene with the pack's cars parked has been looked at yet.</summary>
        public static bool ParkedOn => System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_UAA_PARKED") == "1";

        /// <summary>The parked cars a builder deals, in order; <paramref name="was"/>
        /// = its own list, kept when there is no kit or PSX_TRAFFIC_UAA_PARKED is not 1.</summary>
        public static string[] ParkedKeys(string[] was) => !ParkedOn ? Current(was) : parkedKeys ?? (parkedKeys = Present(ParkedMix, was));
        public static int CityMixLength => (cityKeys ?? (cityKeys = Present(CityMix, TrafficSystem.Keys))).Length;

        /// <summary>The shell for a key: the kit's, else the car library's.</summary>
        public static CarModelDef Load(string key)
        {
            key = Current(key);
            var e = Entry(key);
            if (e != null) return e.def;
            if (IsKitKey(key)) key = "crown_victoria";   // a kit key with no kit: the owner's own saloon
            return CarModelLibrary.Load(key) ?? CarModelLibrary.Load(CarModelLibrary.Default);
        }

        public static int KindOf(string key)
        {
            var e = Entry(key);
            if (e != null) return e.kind;
            switch (key)
            {
                case "fullsize_taxi": return Taxi;
                case "fullsize_police": case "fullsize_trooper": return Police;
                case "ford_transit": case "classic_van": return Van;
                default: return Car;
            }
        }

        static readonly Dictionary<string, int> dealt = new Dictionary<string, int>();
        /// <summary>The next car's paint: a model's paints in turn, so the six full-size sedans of a city are six colours and two
        /// alike never drive together before every paint is out (it was a roll of the dice a car).</summary>
        public static int NextPaint(CarModelDef def)
        {
            int n = def != null ? def.SkinCount : 0;
            if (n <= 1) return 0;
            if (!dealt.TryGetValue(def.key, out int i)) i = dealt.Count;   // each model starts one paint further on: every first paint is white or silver, and so was the front of every queue
            dealt[def.key] = i + 1;
            return i % n;
        }

        /// <summary>A long body (the box truck, the bus, the rig): it keeps
        /// straight on where the road lets it (CityTraffic.Extend).</summary>
        public static bool Heavy(int kind) => kind >= Truck;

        static int heldCap = -1, heldN;
        /// <summary>How many of the city pool's first <paramref name="cap"/>
        /// slots <see cref="Fits"/> holds to roads of their own (the rig, the
        /// bus, the box trucks, the cabs). CityTraffic lets its pool grow past
        /// the cap by this many - idle, they are not drawn - so the cars that
        /// may go anywhere can still fill the cap in a suburb. 0 without the pack.</summary>
        public static int HeldSlots(int cap)
        {
            if (!On) return 0;
            if (cap != heldCap)
            {
                heldCap = cap; heldN = 0;
                for (int i = 0; i < cap; i++) { int k = KindOf(CityKey(i)); if (Heavy(k) || k == Taxi) heldN++; }
            }
            return heldN;
        }

        // Trade and Tryon, the middle of Uptown, in the city's metres
        // (x = (lon + 80.8177) * 111320 * cos 35.18456, z = (lat - 35.18456) * 111132).
        const float UptownX = -2311f, UptownZ = 4739f;
        /// <summary>How far from Trade and Tryon a cab still cruises (3.2 km, 11-16: at 4.5 km three cabs stood on Queens Road West): Uptown,
        /// South End, the inner wards. Past it a cab is on a freeway (the
        /// airport run) or is not there.</summary>
        public const float TaxiRadiusM = 3200f;

        /// <summary>
        /// THE RIGHT VEHICLE ON THE RIGHT ROAD: may a car of this kind be born
        /// on a road of this class (CityMap.Edge.cls: 0 local street .. 5
        /// motorway; link = a ramp or slip road) at this spot? Rigs on the
        /// freeways and the trunks' main lines; buses on the arterials; box
        /// trucks on anything but a residential street; cabs in and near
        /// Uptown and on the freeways; cars, vans and the police anywhere.
        /// </summary>
        public static bool Fits(int kind, int cls, bool link, float x, float z)
        {
            if (!On) return true;
            switch (kind)
            {
                case Rig: return cls >= 4 && !link;
                case Bus: return (cls == 2 || cls == 3) && !link;
                case Truck: return cls >= 1;
                case Taxi:
                {
                    if (cls >= 4) return true;
                    float dx = x - UptownX, dz = z - UptownZ;
                    return dx * dx + dz * dz < TaxiRadiusM * TaxiRadiusM;
                }
                default: return true;
            }
        }

        // ---- the shell ------------------------------------------------------
        /// <summary>LOD0 (the body and its turning wheels) gives way to the
        /// one-mesh far level under this share of the screen's height: about
        /// 95 m for a five-metre car at a 60 degree view.</summary>
        const float FarAt = 0.045f;

        /// <summary>
        /// What a kit vehicle has that CarShell's four-wheel shell does not:
        /// its dual rear wheels on their own track, the axles past the second
        /// (they turn with the rear pair), dulled wheels, and the far level.
        /// Called right after CarShell.Spawn by both traffic systems. Of the
        /// other shells the owner's traffic models have a far level of their
        /// own (CarModelDef.farMesh, 2026-12-24: 2,800 triangles in one draw
        /// for 9,500 in five or six); the rest are left exactly as they were.
        /// </summary>
        public static void Dress(Transform shell, CarModelDef def)
        {
            var e = def != null ? Entry(def.key) : null;
            if (shell == null || def == null) return;
            var body = shell.Find("Body");
            if (e == null)
            {
                if (def.farMesh == null || !OwnFar || body == null) return;
                AddFar(shell, body, def.farMesh, new List<Renderer>(shell.GetComponentsInChildren<Renderer>(true)), null, OwnFarM);
                SpeedBlur.MarkOtherCar(shell);
                return;
            }
            Transform wl = shell.Find("Wheel2"), wr = shell.Find("Wheel3");
            var near = new List<Renderer>();
            if (body != null) near.AddRange(body.GetComponentsInChildren<Renderer>(true));
            Material wheelMat = null;
            for (int i = 0; i < 4; i++)
            {
                var w = shell.Find("Wheel" + i);
                if (w == null) continue;
                var r = w.GetComponent<MeshRenderer>();
                if (r == null) continue;
                if (wheelMat == null) wheelMat = r.sharedMaterial;
                if (i >= 2)
                {
                    if (e.rearWheelMesh != null) w.GetComponent<MeshFilter>().sharedMesh = e.rearWheelMesh;
                    if (e.rearHalfTrack > 0.1f)
                    {
                        var p = w.localPosition;
                        p.x = (i % 2 == 0 ? -1f : 1f) * e.rearHalfTrack;
                        w.localPosition = p;
                    }
                }
                CarPaint.DullWheels(r);
                near.Add(r);
            }
            if (e.extraWheels != null && e.extraWheels.Length > 0 && wl != null && wr != null)
            {
                // CarShell slid the shell so its box is centred on the root:
                // the same slide for the extra axles, read off a wheel it placed.
                float slideZ = wl.localPosition.z + def.wheelbase * 0.5f;
                var extra = new Transform[e.extraWheels.Length];
                var left = new bool[extra.Length];
                for (int i = 0; i < extra.Length; i++)
                {
                    var p = e.extraWheels[i];
                    left[i] = p.x < 0f;
                    var from = left[i] ? wl : wr;
                    var g = new GameObject("WheelX" + i);
                    g.layer = from.gameObject.layer;
                    g.transform.SetParent(shell, false);
                    g.transform.localPosition = new Vector3(p.x, p.y, p.z + slideZ);
                    g.transform.localRotation = from.localRotation;
                    g.transform.localScale = from.localScale;
                    g.AddComponent<MeshFilter>().sharedMesh = e.rearWheelMesh != null ? e.rearWheelMesh : def.wheelMesh;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = wheelMat;
                    CarPaint.DullWheels(r);
                    near.Add(r);
                    extra[i] = g.transform;
                }
                var follow = shell.gameObject.AddComponent<TrafficExtraWheels>();
                follow.left = wl; follow.right = wr; follow.wheels = extra; follow.isLeft = left;
            }
            if (e.farMesh != null && body != null && near.Count > 0) AddFar(shell, body, e.farMesh, near, wheelMat, 0f);
            // The renderers added here are a car's too (SPEED BLUR's mask).
            SpeedBlur.MarkOtherCar(shell);
        }

        /// <summary>PSX_TRAFFIC_OWN_FAR=0: the owner's traffic models whole at any distance, as before 2026-12-24.</summary>
        public static bool OwnFar = System.Environment.GetEnvironmentVariable("PSX_TRAFFIC_OWN_FAR") != "0";
        public const string FarName = "Far";

        /// <summary>From this distance (60 degree view) his own models are their far level, whatever the quality level's LOD bias: the
        /// PC's is 2, so the pack's cars above change at about 200 m and not at 95. His carry ten times the pack's triangles
        /// near by, so they change sooner; the delivered far mesh is as long, wide and high as the body to 7 mm.</summary>
        public const float OwnFarM = 80f;

        /// <summary>The one-mesh far level over the shell's own renderers (<paramref name="fromM"/> 0: at <see cref="FarAt"/>).</summary>
        static void AddFar(Transform shell, Transform body, Mesh mesh, List<Renderer> near, Material orElse, float fromM)
        {
            var far = new GameObject(FarName);
            far.layer = body.gameObject.layer;
            far.transform.SetParent(shell, false);
            far.transform.localPosition = body.localPosition;
            far.transform.localRotation = body.localRotation;
            far.transform.localScale = body.localScale;
            far.AddComponent<MeshFilter>().sharedMesh = mesh;
            var fr = far.AddComponent<MeshRenderer>();
            var br = body.GetComponent<MeshRenderer>();
            fr.sharedMaterial = br != null ? br.sharedMaterial : orElse;
            var lod = shell.gameObject.AddComponent<LODGroup>();
            lod.fadeMode = LODFadeMode.None;
            var levels = new[] { new LOD(FarAt, near.ToArray()), new LOD(0.0004f, new Renderer[] { fr }) };
            lod.SetLODs(levels);
            lod.RecalculateBounds();
            if (fromM <= 0f) return;
            levels[0].screenRelativeTransitionHeight = Mathf.Clamp(lod.size * QualitySettings.lodBias / (2f * fromM * Mathf.Tan(30f * Mathf.Deg2Rad)), 0.02f, 0.6f);
            lod.SetLODs(levels);
        }
    }

    /// <summary>The axles past a kit vehicle's second turn with its rear
    /// wheels: whichever traffic system drives the car turns Wheel2 and
    /// Wheel3, and these copy them.</summary>
    public class TrafficExtraWheels : MonoBehaviour
    {
        public Transform left, right;
        public Transform[] wheels;
        public bool[] isLeft;

        void LateUpdate()
        {
            if (wheels == null || left == null || right == null) return;
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i] != null) wheels[i].localRotation = (isLeft[i] ? left : right).localRotation;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE STREET-PROP KIT: one socket per kind of Uptown street prop
    //  (cars-props-1217; the owner's slide 19: "Street lights and 'statues'
    //  and building entrance covers are all extremely low quality").
    //
    //  The generator (CityMeshes.StreetFurniture / GroundFloors, CityPoles'
    //  ornamental lamps) records every prop it stands as a Placement: kind,
    //  tile-local foot, yaw (the model's +Z = the prop's front), the length it
    //  spans where it stretches (awnings), a tint, and flags. A kind with a
    //  model in the kit (Resources/CityProps/<name>.prefab) is DRAWN BY THE KIT
    //  and its boxes are not written; a kind without one keeps today's boxes
    //  exactly (flag Boxed), so nothing changes until a model lands.
    //
    //  The model contract (Charlotte_Street_Props_Model_Brief_2026-12-17.md):
    //  metres, Y up, foot at the origin, front +Z (awnings and canopies: the
    //  origin on the wall at the middle of the top edge, reaching out along +Z);
    //  children <name>_LOD0, _LOD1, _LOD2 (25 m / 70 m), <name>_COL* boxes (at
    //  most 12; none for awnings and canopies); lit parts in a material whose
    //  name starts EMIT_ (EMIT_lamp warm, EMIT_red / _amber / _green).
    //  A delivered FBX becomes a kit prefab with the editor menu
    //  PSX Racing > City > Import street props (Editor/CityPropKitImport.cs),
    //  or -executeMethod PSXRacing.EditorTools.CityPropKitImport.ImportAll.
    //
    //  Drawing: per tile, instanced by kind, level and tint
    //  (Graphics.RenderMeshInstanced), no GameObject per prop. Colliders: the
    //  model's _COL boxes on the Solid layer, none where the boxes were drawn
    //  only (a race route's run-off: flag NoCollide), as the boxes behaved.
    //  PSX_CITY_PROPKIT=0: the kit is ignored (the boxes everywhere).
    // ======================================================================
    public static partial class CityPropKit
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CITY_PROPKIT") != "0";

        public static readonly string[] Names =
        {
            "SM_BenchUptown_A", "SM_LitterBin_A", "SM_PlanterSquare_A", "SM_PlanterHotel_A",
            "SM_LampTwinGlobe_A", "SM_LampAcorn_A",
            "SM_StatueSquare_A", "SM_StatueSquare_B", "SM_StatueSquare_C", "SM_StatueSquare_D",
            "SM_Awning_300", "SM_Awning_450", "SM_Awning_600",
            "SM_EntranceCanopyMetal_A", "SM_EntranceCanopyGlass_A",
            "SM_SignalHead3_A", "SM_SignalHeadPed_A",
            // (RAIL-1219) a level crossing's hardware (Railroad_Crossing_Parts_Model_Brief_2026-12-19.md). CityRail stands the gate
            // assembly today (one per approach, its front toward the driver); the others have their names and numbers kept for them.
            "SM_RxrGateMast_A", "SM_RxrSignalMast_A", "SM_RxrCrossbuckPost_A", "SM_RxrCantilever_A", "SM_RxrRelayCabinet_A", "SM_RxrGateMastDown_A",
            // (BLDG KIT 12-21) the building pieces, from BldgFirst on (CityPropKit.Bldg.cs)
            "house_porch_post_square", "house_porch_post_turned", "house_porch_pier", "house_porch_rail",
            "house_steps_concrete", "house_steps_concrete_rail", "house_steps_concrete_5", "house_steps_concrete_5_rail",
            "house_steps_brick", "house_steps_brick_rail", "house_steps_brick_5", "house_steps_brick_5_rail",
            "house_hvac_condenser", "house_window_ac", "house_mailbox_post", "house_roof_vent", "house_satellite_dish", "garage_detached_1car",
            "church_entry_portico", "church_steeple_small", "church_steeple_medium", "stripcentre_canopy_bay", "stripcentre_rtu",
            "clt_elizabeth_shops_3", "clt_elizabeth_shops_4", "fastfood_shell_generic", "fastfood_menu_board",
            // (tools/city/strip_signs.py) the strip centres' shop signs, StripSign0 on
            "strip_sign_00", "strip_sign_01", "strip_sign_02", "strip_sign_03", "strip_sign_04", "strip_sign_05", "strip_sign_06", "strip_sign_07",
            "strip_sign_08", "strip_sign_09", "strip_sign_10", "strip_sign_11", "strip_sign_12", "strip_sign_13", "strip_sign_14", "strip_sign_15",
            "strip_sign_16", "strip_sign_17", "strip_sign_18", "strip_sign_19", "strip_sign_20", "strip_sign_21", "strip_sign_22", "strip_sign_23",
            // (tools/city/shop_views.py) the rooms behind their glass, StripShop0 on
            "shop_view_00", "shop_view_01", "shop_view_02", "shop_view_03", "shop_view_04", "shop_view_05", "shop_view_06", "shop_view_07", "shop_view_08", "shop_view_09", "shop_view_10", "shop_view_11",
            // (decks2-1224; tools/deck-kit.ps1) the parking decks' pieces, DeckLight on (CityMeshes.DeckInside.cs)
            "deck_light", "deck_light_dead", "deck_stop", "deck_riser", "deck_door", "deck_exit", "deck_cabinet",
        };
        public const byte Bench = 0, Bin = 1, PlanterSquare = 2, PlanterHotel = 3, LampTwin = 4, LampAcorn = 5,
                          StatueA = 6, Awning300 = 10, Awning450 = 11, Awning600 = 12, CanopyMetal = 13, CanopyGlass = 14,
                          SignalHead3 = 15, SignalHeadPed = 16,
                          RxrGate = 17, RxrSignalMast = 18, RxrCrossbuckPost = 19, RxrCantilever = 20, RxrCabinet = 21, RxrGateDown = 22;
        /// <summary>Placement flags: drawn only (a race run-off: no collider); the boxes were written (no model then).</summary>
        public const byte NoCollide = 1, Boxed = 2;
        /// <summary>(MEDIANS-145) The prop leans with the ground under its feet (PSX_CITY_FURNFEET): the ground's slope along the model's own x and z stands in the tint's red and green bytes, a quarter of
        /// a percent a step round 128 (a bench, a bin and a planter have no tint; alpha 0 draws white, so a build without this rule draws them upright as ever).</summary>
        public const byte Tilted = 4;
        public static Color32 TiltOf(float slopeX, float slopeZ) => new Color32(TiltByte(slopeX), TiltByte(slopeZ), 0, 0);
        static byte TiltByte(float k) => (byte)Mathf.Clamp(128 + Mathf.RoundToInt(k * 400f), 1, 255);
        /// <summary>How a prop is turned: its yaw, and with the ground where it is marked so.</summary>
        public static Quaternion RotOf(in Placement q) => (q.flags & Tilted) == 0 ? Quaternion.Euler(0f, q.yaw, 0f)
            : Quaternion.Euler(0f, q.yaw, 0f) * Quaternion.FromToRotation(Vector3.up, new Vector3((128 - q.tint.r) / 400f, 1f, (128 - q.tint.g) / 400f));

        public struct Placement
        {
            public byte kind;
            /// <summary>Tile-local foot (awnings, canopies: the wall's top-middle point).</summary>
            public Vector3 pos;
            /// <summary>Degrees about +Y; the model's +Z points along the prop's front.</summary>
            public float yaw;
            /// <summary>The span it stretches to (awnings), 0 = the model's own size.</summary>
            public float length;
            public Color32 tint;
            public byte flags;
        }

        public const string ResourceDir = "CityProps/";
        public const float Lod1M = 25f, Lod2M = 70f, CullM = 260f;

        sealed class Kit
        {
            public Mesh[] lod = new Mesh[3];
            public Material[][] mats = new Material[3][];
            public bool[][] emit = new bool[3][];
            public readonly List<(Vector3 c, Vector3 size)> col = new List<(Vector3, Vector3)>();
            public float width = 1f;
        }

        static Kit[] kits;
        static bool primed;

        /// <summary>Load the kit (main thread, once, before tiles are built). Kinds with no prefab stay boxes.</summary>
        public static void Prime()
        {
            if (primed) return;
            primed = true;
            kits = new Kit[Names.Length];
            if (!On) return;
            int n = 0;
            for (int k = 0; k < Names.Length; k++)
            {
                if (k >= BldgFirst && !BldgOn) continue;
                var go = PSXTexDecode.LoadPrefab(ResourceDir + Names[k]);
                if (go == null) continue;
                var kit = new Kit();
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    string nm = mf.gameObject.name;
                    if (nm.Contains("_COL"))
                    {
                        var b = mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds();
                        var t = mf.transform;
                        kit.col.Add((go.transform.InverseTransformPoint(t.TransformPoint(b.center)), Vector3.Scale(b.size, t.lossyScale)));
                        continue;
                    }
                    int li = nm.EndsWith("_LOD1") ? 1 : nm.EndsWith("_LOD2") ? 2 : nm.EndsWith("_LOD0") ? 0 : -1;
                    if (li < 0 || mf.sharedMesh == null) continue;
                    var mr = mf.GetComponent<MeshRenderer>();
                    kit.lod[li] = mf.sharedMesh;
                    kit.mats[li] = mr != null ? mr.sharedMaterials : new Material[0];
                    kit.emit[li] = new bool[kit.mats[li].Length];
                    for (int m = 0; m < kit.mats[li].Length; m++)
                    {
                        var mat = kit.mats[li][m];
                        if (mat == null) continue;
                        mat.enableInstancing = true;
                        kit.emit[li][m] = mat.name.StartsWith("EMIT_");
                    }
                }
                foreach (var bc in go.GetComponentsInChildren<BoxCollider>(true))
                    kit.col.Add((go.transform.InverseTransformPoint(bc.transform.TransformPoint(bc.center)), Vector3.Scale(bc.size, bc.transform.lossyScale)));
                if (kit.lod[0] == null) continue;
                if (kit.lod[1] == null) { kit.lod[1] = kit.lod[0]; kit.mats[1] = kit.mats[0]; kit.emit[1] = kit.emit[0]; }
                if (kit.lod[2] == null) { kit.lod[2] = kit.lod[1]; kit.mats[2] = kit.mats[1]; kit.emit[2] = kit.emit[1]; }
                kit.width = Mathf.Max(0.1f, kit.lod[0].bounds.size.x);
                kits[k] = kit; n++;
            }
            Debug.Log($"[CityPropKit] {n} of {Names.Length} street-prop models in the kit (Resources/{ResourceDir}); the rest stay boxes");
            if (BldgLoaded > 0) BldgMaps();
            if (CityMeshes.SmallBldg3StripOn && CityMeshes.Sb10ParkOn && BldgLoaded > 0) ParkedPrime();
        }

        /// <summary>The kit has a model for this kind: the generator writes no boxes for it. Thread-safe after Prime.</summary>
        public static bool Has(byte kind) => (On && primed && kits != null && kind < kits.Length && kits[kind] != null) || (BldgAssume && kind >= BldgFirst) || (ToolsKit && kind < SignalHead3 && kind != CanopyMetal) || (SimKit && (kind < SignalHead3 || kind >= BldgFirst) && kind < Names.Length);
        /// <summary>tools/citysim loads no model: it takes those as there that the project holds (the street's to the metal canopy, all the building pieces), so that a tile comes out as the editor bakes it.</summary>
        static readonly bool SimKit = System.Environment.GetEnvironmentVariable("CITYSIM_KIT") == "1";
        /// <summary>Tools (tools/citysim, which loads no model): the bake writes its sockets as the editor does, with every street prop's model there.</summary>
        static readonly bool ToolsKit = System.Environment.GetEnvironmentVariable("PSX_TOOLS_KIT") == "1";

        /// <summary>VERGE-1217: an ornamental lamp post the kit draws (Attach): the street's own post must not stand there too.</summary>
        public static bool DrawsLamp(in Placement q) => (q.kind == LampTwin || q.kind == LampAcorn) && (q.flags & Boxed) == 0 && kits != null && kits[q.kind] != null;

        /// <summary>The awning model nearest this span (3.0 / 4.5 / 6.0 m); the kit stretches it to the span.</summary>
        public static byte AwningFor(float len) => len < 3.75f ? Awning300 : len < 5.25f ? Awning450 : Awning600;

        /// <summary>Yaw (degrees) that turns the model's +Z onto this world XZ direction.</summary>
        public static float YawOf(Vector2 front) => Mathf.Atan2(front.x, front.y) * Mathf.Rad2Deg;

        /// <summary>Record a prop; true when the kit draws it (the caller writes no boxes).</summary>
        public static bool Socket(List<Placement> into, byte kind, Vector3 localFoot, Vector2 front, float length, Color32 tint, bool noCollide)
        {
            bool has = Has(kind);
            into?.Add(new Placement
            {
                kind = kind, pos = localFoot, yaw = YawOf(front), length = length, tint = tint,
                flags = (byte)((noCollide ? NoCollide : 0) | (has ? 0 : Boxed)),
            });
            return has;
        }

        /// <summary>The night's share for EMIT_ slots (0 day .. 1 night): the sun's light gone.</summary>
        public static float Glow
        {
            get
            {
                var sun = RenderSettings.sun;
                return sun == null ? 0f : Mathf.Clamp01(1f - sun.intensity * sun.color.maxColorComponent);
            }
        }

        /// <summary>The tile's kit-drawn props: a drawer and their colliders, under <paramref name="root"/>.</summary>
        public static void Attach(GameObject root, List<Placement> list, int solidLayer)
        {
            if (list == null || list.Count == 0 || kits == null) return;
            List<Placement> drawn = null;
            foreach (var q in list) if ((q.flags & Boxed) == 0 && (IsParked(q.kind) || (q.kind < kits.Length && kits[q.kind] != null))) (drawn ??= new List<Placement>()).Add(q);
            if (drawn == null) return;
            var g = new GameObject("Props");
            g.transform.SetParent(root.transform, false);
            PropTileDraw d = null; BldgTileDraw bd = null;
            var origin = root.transform.position;
            GameObject colRoot = null;
            foreach (var q in drawn)
            {
                if (IsParked(q.kind))   // (SMALL BUILDINGS 10: a parked car, one box to hit)
                {
                    var cm = ParkedMatrix(origin, q);
                    if (bd == null) bd = g.AddComponent<BldgTileDraw>();
                    bd.AddCar(new ParkedInst { car = q.kind - ParkedFirst, paint = q.tint.b, m = cm, at = origin + q.pos });
                    if (colRoot == null) { colRoot = new GameObject("PropColliders"); colRoot.layer = solidLayer; colRoot.transform.SetParent(root.transform, false); }
                    var pg = new GameObject("car"); pg.layer = solidLayer; pg.transform.SetParent(colRoot.transform, false);
                    pg.transform.SetPositionAndRotation(cm.MultiplyPoint3x4(new Vector3(0f, 0.78f, 0f)), cm.rotation);
                    pg.AddComponent<BoxCollider>().size = new Vector3(1.76f, 1.2f, 4.5f);
                    continue;
                }
                var kit = kits[q.kind];
                var m = Matrix(origin, q, kit);
                if (q.kind >= BldgFirst) { if (bd == null) bd = g.AddComponent<BldgTileDraw>(); bd.Add(q.kind, m, origin + q.pos); }   // (BLDG KIT) the shared driver
                else { if (d == null) d = g.AddComponent<PropTileDraw>(); d.Add(q.kind, m, (q.flags & Tilted) != 0 ? default : q.tint, origin + q.pos); }
                if ((q.flags & NoCollide) != 0 || kit.col.Count == 0) continue;
                if (colRoot == null) { colRoot = new GameObject("PropColliders"); colRoot.layer = solidLayer; colRoot.transform.SetParent(root.transform, false); }
                foreach (var (c, size) in kit.col)
                {
                    var cg = new GameObject("c"); cg.layer = solidLayer;
                    cg.transform.SetParent(colRoot.transform, false);
                    cg.transform.position = m.MultiplyPoint3x4(c);
                    cg.transform.rotation = RotOf(q);
                    var bc = cg.AddComponent<BoxCollider>();
                    bc.size = Vector3.Scale(size, new Vector3(m.GetColumn(0).magnitude, m.GetColumn(1).magnitude, m.GetColumn(2).magnitude));
                }
            }
        }

        static Matrix4x4 Matrix(Vector3 origin, in Placement q, Kit kit)
        {
            if (q.kind >= BldgFirst) return BldgMatrix(origin, q, kit.width);
            float sx = q.length > 0f ? q.length / kit.width : 1f;
            return Matrix4x4.TRS(origin + q.pos, RotOf(q), new Vector3(sx, 1f, 1f));
        }

        /// <summary>(uptown-1224) an editor picture's street props - lamp posts, benches, bins, awnings: edit mode runs no LateUpdate,
        /// so every such picture of the city showed the lamps' light and no lamp. Never in play (it would draw them twice).</summary>
        public static void DrawProps(Camera cam)
        {
            if (Application.isPlaying) return;
            foreach (var d in Object.FindObjectsByType<PropTileDraw>(FindObjectsInactive.Exclude)) d.Draw(cam);
        }

        // ---- the per-tile drawer ----
        sealed class PropTileDraw : MonoBehaviour
        {
            struct Inst { public byte kind; public Matrix4x4 m; public Color32 tint; public Vector3 at; }
            readonly List<Inst> inst = new List<Inst>();
            readonly Dictionary<long, List<Matrix4x4>> batch = new Dictionary<long, List<Matrix4x4>>();
            readonly Dictionary<long, Color32> batchTint = new Dictionary<long, Color32>();
            static MaterialPropertyBlock mpb;
            static readonly int TintId = Shader.PropertyToID("_Color"), BaseId = Shader.PropertyToID("_BaseColor"), EmitId = Shader.PropertyToID("_EmissionColor");

            public void Add(byte kind, Matrix4x4 m, Color32 tint, Vector3 at) => inst.Add(new Inst { kind = kind, m = m, tint = tint, at = at });

            void LateUpdate() => Draw(Camera.main);

            public void Draw(Camera cam)
            {
                if (cam == null || inst.Count == 0) return;
                var eye = cam.transform.position;
                foreach (var l in batch.Values) l.Clear();
                foreach (var i in inst)
                {
                    float dd = (i.at - eye).sqrMagnitude;
                    if (dd > CullM * CullM) continue;
                    int lod = dd < Lod1M * Lod1M ? 0 : dd < Lod2M * Lod2M ? 1 : 2;
                    long key = ((long)i.kind << 40) | ((long)lod << 32) | (uint)(i.tint.r | (i.tint.g << 8) | (i.tint.b << 16) | (i.tint.a << 24));
                    if (!batch.TryGetValue(key, out var list)) { list = new List<Matrix4x4>(); batch[key] = list; batchTint[key] = i.tint; }
                    list.Add(i.m);
                }
                mpb ??= new MaterialPropertyBlock();
                float glow = Glow;
                foreach (var kv in batch)
                {
                    if (kv.Value.Count == 0) continue;
                    var kit = kits[(int)(kv.Key >> 40)];
                    int lod = (int)((kv.Key >> 32) & 0xFF);
                    var mesh = kit.lod[lod]; var mats = kit.mats[lod];
                    var t = batchTint[kv.Key];
                    Color tint = t.a == 0 ? Color.white : (Color)t;
                    for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                    {
                        var mat = mats[s];
                        if (mat == null) continue;
                        mpb.Clear();
                        if (kit.emit[lod][s]) mpb.SetColor(EmitId, new Color(1.0f, 0.82f, 0.55f) * (2.5f * glow));
                        else { mpb.SetColor(TintId, tint); mpb.SetColor(BaseId, tint); }
                        var rp = new RenderParams(mat) { matProps = mpb, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true, layer = gameObject.layer };
                        if (mat.enableInstancing) Graphics.RenderMeshInstanced(rp, mesh, s, kv.Value);
                        else foreach (var m in kv.Value) Graphics.RenderMesh(rp, mesh, s, m);
                    }
                }
            }
        }
    }
}

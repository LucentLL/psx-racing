using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.City
{
    // ======================================================================
    //  PARKED CARS (SMALL BUILDINGS 10c, agent BLDGCLT, 2026-12-22): the traffic's own shells standing in the stalls before a strip
    //  centre. Placements of the tile like the building pieces (the cache's format unchanged; a player without this file skips the
    //  kinds): kind = ParkedFirst + the car, the tint's bytes its tilt on the lot's slope and its paint. Drawn by the building
    //  pieces' one driver with no GameObject a car. Within 28 m a car is the traffic's own: its paint shader, lamp covers, wheels
    //  (that shader has no instancing: Graphics.RenderMesh a part). Beyond (SMALL BUILDINGS 13) every car's body and wheels go out in
    //  instanced draws, one a model and livery over the whole lot, in a plain lit copy of the livery; wheels to 140 m, bodies to 320 m,
    //  shadows to 60 m. One box a car to hit.
    // ======================================================================
    public static partial class CityPropKit
    {
        public const byte ParkedFirst = 100;
        /// <summary>Ordinary cars a Charlotte lot held; a key that is not in this build falls back to the owner's saloon.</summary>
        static readonly string[] ParkedKeys =
        {
            // (a lot holds a hundred: 200 to 260 faces a body, and his own saloons, three in twelve, in their far level beyond 28 m)
            // (12-24, his slide 5: the two camry_2001 gave way to his newer cars. The PLACE in this list is what a tile keeps: change a
            // name, never the order or the count, and no city has to be baked again)
            "sedan_98", "crown_victoria", "volvo_estate", "jdm_pickup", "audi_saloon", "euro_hatch", "landrover", "sedan_98",
            "audi_saloon", "volvo_estate", "classic_van", "bmw_e30",
        };
        static string ParkedKey(int car) => TrafficModels.Current(ParkedKeys[car]);
        /// <summary>The twelve places as they stand today, for the self-test.</summary>
        public static string[] ParkedNow => TrafficModels.Current(ParkedKeys);
        const float ParkedNearM = 60f, ParkedFarM = 320f, ParkedPaintM = 28f, ParkedWheelM = 140f;
        /// <summary>Liveries a model in the lots: each is a draw of its own.</summary>
        const int ParkedPaints = 4;
        /// <summary>(round 15) The four liveries of a model by name: the colours of a 1999 car park - white, silver, grey, black, dark blue, dark
        /// red, beige, a dark green. The shells' first four by the alphabet put a bright green car in every third stall. A model not named
        /// here has one livery.</summary>
        static readonly Dictionary<string, string[]> ParkedLiveries = new Dictionary<string, string[]>
        {
            { "sedan_98", new[] { "sedan_98_white_512x256", "sedan_98_silver_512x256", "sedan_98_512x256", "sedan_98_blue_512x256" } },
            { "crown_victoria", new[] { "fullsize_01_512x256", "fullsize_01_charcoal_512x256", "fullsize_01_cream_512x256", "fullsize_01_dark_red_512x256" } },
            { "volvo_estate", new[] { "polar_white", "silver_grey", "onyx_black", "ocean_night" } },
            { "jdm_pickup", new[] { "white", "misty_grey", "sand", "white" } },
            { "audi_saloon", new[] { "glacier_white", "graphite", "gomera", "indigo" } },
            { "euro_hatch", new[] { "pearl_white", "midnight_blue", "cranberry_red", "pearl_white" } },
            { "landrover", new[] { "sandstone_beige", "navy_blue_metallic", "moorland_green", "sandstone_beige" } },
            { "classic_van", new[] { "snow_white", "silver_birch", "cream", "dark_brown" } },
            { "bmw_e30", new[] { "ash_mist", "crimson_blaze", "storm_chaser", "shadow_oak" } },
        };

        /// <summary>Record a parked car: <paramref name="pick"/> 0-255 chooses car and paint; pitch and roll in degrees (up to 15).</summary>
        public static void ParkCar(List<Placement> into, int pick, Vector3 localFoot, float yaw, float pitch, float roll)
        {
            byte T(float deg) => (byte)Mathf.Clamp(Mathf.RoundToInt(128f + deg * 8f), 0, 255);
            into.Add(new Placement { kind = (byte)(ParkedFirst + pick % ParkedKeys.Length), pos = localFoot, yaw = yaw, length = 0f, tint = new Color32(T(pitch), T(roll), (byte)(pick / ParkedKeys.Length % ParkedPaints), 255), flags = 0 });
        }

        static bool IsParked(byte kind) => kind >= ParkedFirst && kind < ParkedFirst + ParkedKeys.Length;

        static Matrix4x4 ParkedMatrix(Vector3 origin, in Placement q) =>
            Matrix4x4.TRS(origin + q.pos, Quaternion.Euler(0f, q.yaw, 0f) * Quaternion.Euler((q.tint.r - 128) / 8f, 0f, (q.tint.g - 128) / 8f), Vector3.one);

        sealed class ParkedPart { public Mesh mesh; public Material[] mats; public Matrix4x4 m; public MaterialPropertyBlock mpb; public bool body, wheel, far; }
        static readonly Dictionary<int, List<ParkedPart>> parkedModels = new Dictionary<int, List<ParkedPart>>();

        /// <summary>The car's meshes and where they stand, read off a shell built once and thrown away.</summary>
        static List<ParkedPart> ParkedModel(int car, int paint)
        {
            int key = car * 256 + paint;
            if (parkedModels.TryGetValue(key, out var l)) return l;
            l = new List<ParkedPart>(); parkedModels[key] = l;
            var def = CarModelLibrary.Load(ParkedKey(car)) ?? CarModelLibrary.Load(CarModelLibrary.Default);
            if (def == null) return l;
            int skins = Mathf.Max(1, def.SkinCount), skin = paint;
            if (def.skinNames != null && ParkedLiveries.TryGetValue(ParkedKey(car), out var named))
            {
                skin = System.Array.IndexOf(def.skinNames, named[paint % named.Length]);
                if (skin < 0 || skin >= skins) skin = paint % skins;
                int first = System.Array.IndexOf(named, named[paint % named.Length]);
                if (paint != first) { l = ParkedModel(car, first); parkedModels[key] = l; return l; }   // (one draw for a livery named twice)
            }
            else
            if (paint >= skins) { l = ParkedModel(car, paint % skins); parkedModels[key] = l; return l; }
            var go = new GameObject("ParkedCarTemplate") { hideFlags = HideFlags.HideAndDontSave };
            var shell = OnFoot.CarShell.Spawn(go.transform, def, skin, out _, solid: false);
            if (shell != null)
                foreach (var r in shell.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    MaterialPropertyBlock mpb = null;
                    if (r.HasPropertyBlock()) { mpb = new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); }
                    l.Add(new ParkedPart { mesh = mf.sharedMesh, mats = r.sharedMaterials, m = go.transform.worldToLocalMatrix * r.transform.localToWorldMatrix, mpb = mpb, body = r.gameObject.name == "Body", wheel = r.gameObject.name.StartsWith("Wheel") });
                }
            // the model's far level, body and wheels in one, where it has one: what a car beyond ParkedPaintM is drawn as
            var b = shell != null && def.farMesh != null ? shell.Find("Body") : null;
            if (b != null) l.Add(new ParkedPart { mesh = def.farMesh, mats = b.GetComponent<MeshRenderer>().sharedMaterials, m = go.transform.worldToLocalMatrix * b.localToWorldMatrix, far = true });
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
            return l;
        }

        /// <summary>At the city's load: the cars' models, so none is read while driving.</summary>
        static void ParkedPrime()
        {
            for (int c = 0; c < ParkedKeys.Length; c++)
            {
                var def = CarModelLibrary.Load(ParkedKey(c));
                for (int p = 0; p < (def != null ? Mathf.Clamp(def.SkinCount, 1, ParkedPaints) : 1); p++) ParkedModel(c, p);
            }
        }

        struct ParkedInst { public int car, paint; public Matrix4x4 m; public Vector3 at; }

        /// <summary>The last frame's parked cars: drawn, and their draws and triangles (the frame-cost probe).</summary>
        public static int ParkedCars, ParkedDraws, ParkedTris;
        /// <summary>The fullest frame so far (the picture jobs' log).</summary>
        public static int ParkedPeakTris;
        public static string ParkedPeak = "";

        // ---- the instanced ones --------------------------------------------
        sealed class ParkedBatch { public Mesh mesh; public int sub; public Material mat; public readonly List<Matrix4x4> near = new List<Matrix4x4>(32), far = new List<Matrix4x4>(64); }
        static readonly Dictionary<(Mesh, int, Material), ParkedBatch> parkedBatches = new Dictionary<(Mesh, int, Material), ParkedBatch>();
        static readonly Dictionary<Material, Material> parkedFlat = new Dictionary<Material, Material>();
        static readonly List<ParkedInst> parkedClose = new List<ParkedInst>(32);
        static Vector3 parkedEye = new Vector3(float.NaN, 0f, 0f);
        static int parkedFarCars;

        /// <summary>The livery in the shader the building pieces are drawn with, which takes instancing (its variant is in the player with
        /// theirs). Null where that shader is not there: such a car is drawn part by part as before.</summary>
        static Material ParkedFlat(Material src)
        {
            if (src == null) return null;
            if (parkedFlat.TryGetValue(src, out var m)) return m;
            Shader sh = null;
            foreach (var k in kits)
            {
                if (k == null) continue;
                foreach (var l in k.mats) foreach (var q in l) if (sh == null && q != null && q.enableInstancing && q.shader != null && q.shader.name == "PSX/Lit") sh = q.shader;
                if (sh != null) break;
            }
            if (sh != null)
            {
                m = new Material(sh) { name = src.name + "_parked", enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
                m.mainTexture = src.mainTexture;
                if (src.HasProperty("_Color")) m.SetColor("_Color", src.GetColor("_Color"));
                PSXTexDecode.Stamp(m);
            }
            parkedFlat[src] = m;
            return m;
        }

        static void ParkedGather(Vector3 eye)
        {
            foreach (var b in parkedBatches.Values) { b.near.Clear(); b.far.Clear(); }
            parkedClose.Clear(); parkedFarCars = 0;
            foreach (var t in bldgLive)
            {
                if (t == null || t.cars.Count == 0 || t.box.SqrDistance(eye) > ParkedFarM * ParkedFarM) continue;
                foreach (var i in t.cars)
                {
                    float dd = (i.at - eye).sqrMagnitude;
                    if (dd > ParkedFarM * ParkedFarM) continue;
                    var model = ParkedModel(i.car, i.paint); bool flat = dd > ParkedPaintM * ParkedPaintM;
                    foreach (var p in model) if (flat && p.body && p.mats.Length > 0 && ParkedFlat(p.mats[0]) == null) flat = false;
                    if (!flat) { parkedClose.Add(i); continue; }
                    parkedFarCars++;
                    bool one = false; foreach (var p in model) one |= p.far;
                    foreach (var p in model)
                    {
                        if (one ? !p.far : !p.body && !(p.wheel && dd < ParkedWheelM * ParkedWheelM)) continue;
                        for (int s = 0; s < p.mesh.subMeshCount && s < p.mats.Length; s++)
                        {
                            var mat = ParkedFlat(p.mats[s]);
                            if (mat == null) continue;
                            if (!parkedBatches.TryGetValue((p.mesh, s, mat), out var b)) parkedBatches[(p.mesh, s, mat)] = b = new ParkedBatch { mesh = p.mesh, sub = s, mat = mat };
                            (dd < ParkedNearM * ParkedNearM ? b.near : b.far).Add(i.m * p.m);
                        }
                    }
                }
            }
        }

        static void DrawParked(Vector3 eye)
        {
            if (bldgDirty || !((eye - parkedEye).sqrMagnitude < 1.5f * 1.5f)) { parkedEye = eye; ParkedGather(eye); }
            ParkedDraws = ParkedTris = 0; ParkedCars = parkedFarCars + parkedClose.Count;
            foreach (var i in parkedClose)
            {
                bool near = (i.at - eye).sqrMagnitude < ParkedNearM * ParkedNearM;
                var b = new Bounds(i.at + Vector3.up * 0.8f, new Vector3(6.5f, 3.5f, 6.5f));
                foreach (var p in ParkedModel(i.car, i.paint))
                {
                    if (p.far || !near && !p.body) continue;
                    for (int s = 0; s < p.mesh.subMeshCount && s < p.mats.Length; s++)
                    {
                        if (p.mats[s] == null) continue;
                        var rp = new RenderParams(p.mats[s]) { matProps = p.mpb, shadowCastingMode = near && p.body ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = b };
                        Graphics.RenderMesh(rp, p.mesh, s, i.m * p.m);
                        ParkedDraws++; ParkedTris += (int)(p.mesh.GetIndexCount(s) / 3);
                    }
                }
            }
            var all = new Bounds(eye, Vector3.one * 2f * ParkedFarM);
            foreach (var b in parkedBatches.Values)
                for (int far = 0; far < 2; far++)
                {
                    var l = far == 0 ? b.near : b.far;
                    if (l.Count == 0) continue;
                    var rp = new RenderParams(b.mat) { shadowCastingMode = far == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = all };
                    for (int at = 0; at < l.Count; at += 480)
                    {
                        int n = Mathf.Min(480, l.Count - at);
                        Graphics.RenderMeshInstanced(rp, b.mesh, b.sub, l, n, at);
                        ParkedDraws++; ParkedTris += (int)(b.mesh.GetIndexCount(b.sub) / 3) * n;
                    }
                }
            if (ParkedTris > ParkedPeakTris) { ParkedPeakTris = ParkedTris; ParkedPeak = $"{ParkedCars} cars ({parkedClose.Count} in full paint) in {ParkedDraws} draws, {ParkedTris} triangles"; }
        }
    }
}

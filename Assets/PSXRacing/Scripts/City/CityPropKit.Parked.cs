using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.City
{
    // ======================================================================
    //  PARKED CARS (SMALL BUILDINGS 10c, agent BLDGCLT, 2026-12-22): the traffic's own shells standing in the stalls before a strip
    //  centre. Placements of the tile like the building pieces (the cache's format unchanged; a player without this file skips the
    //  kinds): kind = ParkedFirst + the car, the tint's bytes its tilt on the lot's slope and its paint. Drawn by the building
    //  pieces' one driver with no GameObject a car (the car paint's shader has no instancing: Graphics.RenderMesh a part), wheels and
    //  lamp covers to 60 m, the body alone from there to 320 m; one box a car to hit.
    // ======================================================================
    public static partial class CityPropKit
    {
        public const byte ParkedFirst = 100;
        /// <summary>Ordinary cars a Charlotte lot held; a key that is not in this build falls back to the owner's saloon.</summary>
        static readonly string[] ParkedKeys =
        {
            "sedan_98", "camry_2001", "volvo_estate", "jdm_pickup", "crown_victoria", "euro_hatch", "landrover", "camry_2001",
            "audi_saloon", "sedan_98", "classic_van", "bmw_e30",
        };
        const float ParkedNearM = 60f, ParkedFarM = 320f;

        /// <summary>Record a parked car: <paramref name="pick"/> 0-255 chooses car and paint; pitch and roll in degrees (up to 15).</summary>
        public static void ParkCar(List<Placement> into, int pick, Vector3 localFoot, float yaw, float pitch, float roll)
        {
            byte T(float deg) => (byte)Mathf.Clamp(Mathf.RoundToInt(128f + deg * 8f), 0, 255);
            into.Add(new Placement { kind = (byte)(ParkedFirst + pick % ParkedKeys.Length), pos = localFoot, yaw = yaw, length = 0f, tint = new Color32(T(pitch), T(roll), (byte)(pick / ParkedKeys.Length), 255), flags = 0 });
        }

        static bool IsParked(byte kind) => kind >= ParkedFirst && kind < ParkedFirst + ParkedKeys.Length;

        static Matrix4x4 ParkedMatrix(Vector3 origin, in Placement q) =>
            Matrix4x4.TRS(origin + q.pos, Quaternion.Euler(0f, q.yaw, 0f) * Quaternion.Euler((q.tint.r - 128) / 8f, 0f, (q.tint.g - 128) / 8f), Vector3.one);

        sealed class ParkedPart { public Mesh mesh; public Material[] mats; public Matrix4x4 m; public MaterialPropertyBlock mpb; public bool body; }
        static readonly Dictionary<int, List<ParkedPart>> parkedModels = new Dictionary<int, List<ParkedPart>>();

        /// <summary>The car's meshes and where they stand, read off a shell built once and thrown away.</summary>
        static List<ParkedPart> ParkedModel(int car, int paint)
        {
            int key = car * 256 + paint;
            if (parkedModels.TryGetValue(key, out var l)) return l;
            l = new List<ParkedPart>(); parkedModels[key] = l;
            var def = CarModelLibrary.Load(ParkedKeys[car]) ?? CarModelLibrary.Load(CarModelLibrary.Default);
            if (def == null) return l;
            int skins = Mathf.Max(1, def.SkinCount);
            if (paint >= skins) { l = ParkedModel(car, paint % skins); parkedModels[key] = l; return l; }
            var go = new GameObject("ParkedCarTemplate") { hideFlags = HideFlags.HideAndDontSave };
            var shell = OnFoot.CarShell.Spawn(go.transform, def, paint, out _, solid: false);
            if (shell != null)
                foreach (var r in shell.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    MaterialPropertyBlock mpb = null;
                    if (r.HasPropertyBlock()) { mpb = new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); }
                    l.Add(new ParkedPart { mesh = mf.sharedMesh, mats = r.sharedMaterials, m = go.transform.worldToLocalMatrix * r.transform.localToWorldMatrix, mpb = mpb, body = r.gameObject.name == "Body" });
                }
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
            return l;
        }

        /// <summary>At the city's load: the cars' models, so none is read while driving.</summary>
        static void ParkedPrime()
        {
            for (int c = 0; c < ParkedKeys.Length; c++)
            {
                var def = CarModelLibrary.Load(ParkedKeys[c]);
                for (int p = 0; p < (def != null ? Mathf.Max(1, def.SkinCount) : 1); p++) ParkedModel(c, p);
            }
        }

        struct ParkedInst { public int car, paint; public Matrix4x4 m; public Vector3 at; }

        /// <summary>The last frame's parked cars: drawn, and their draws and triangles (the frame-cost probe).</summary>
        public static int ParkedCars, ParkedDraws, ParkedTris;

        static void DrawParked(Vector3 eye)
        {
            ParkedCars = ParkedDraws = ParkedTris = 0;
            foreach (var t in bldgLive)
            {
                if (t == null || t.cars.Count == 0 || t.box.SqrDistance(eye) > ParkedFarM * ParkedFarM) continue;
                foreach (var i in t.cars)
                {
                    float dd = (i.at - eye).sqrMagnitude;
                    if (dd > ParkedFarM * ParkedFarM) continue;
                    bool near = dd < ParkedNearM * ParkedNearM;
                    var b = new Bounds(i.at + Vector3.up * 0.8f, new Vector3(6.5f, 3.5f, 6.5f));
                    ParkedCars++;
                    foreach (var p in ParkedModel(i.car, i.paint))
                    {
                        if (!near && !p.body) continue;
                        for (int s = 0; s < p.mesh.subMeshCount && s < p.mats.Length; s++)
                        {
                            if (p.mats[s] == null) continue;
                            var rp = new RenderParams(p.mats[s]) { matProps = p.mpb, shadowCastingMode = near && p.body ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = b };
                            Graphics.RenderMesh(rp, p.mesh, s, i.m * p.m);
                            ParkedDraws++; ParkedTris += (int)(p.mesh.GetIndexCount(s) / 3);
                        }
                    }
                }
            }
        }
    }
}

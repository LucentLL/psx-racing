using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// THE CARS BEHIND A PARKING DECK'S OPENINGS (deckcars148; the owner, 2026-12-28, under a picture of a deck at night: "Not a fan of these
    /// lowpoly cars in the parking garage. Should be traffic cars, or just empty"). PSX/DeckRoom works out what the eye sees behind an opening,
    /// pixel by pixel, and until PC147 it drew two boxes for a car. Here the traffic's own cars are drawn once, while the city loads, from
    /// nineteen sides each, small, into one sheet (_PSXDeckCars); the shader stands these pictures in the stalls (PSXDeckRoom.cginc,
    /// DrCarRow). No mesh, no draw and no object a car, and the city's baked tiles are as they were: the stalls that were taken are taken.
    /// Without the sheet (a phone draws no rooms; no card; a car that is not in the build) the stalls stand empty.
    /// PSX_DECKCARS=0: empty stalls everywhere.
    /// </summary>
    public static class DeckCars
    {
        /// <summary>Pictures of cars in the stalls (false: empty stalls).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_DECKCARS") != "0";

        /// <summary>A lot of 1999: model, livery (CityPropKit's names; one that is not there gives the model's first).</summary>
        static readonly (string key, string skin)[] Lot =
        {
            ("sedan_98", "sedan_98_white_512x256"), ("crown_victoria", "fullsize_01_charcoal_512x256"), ("euro_hatch", "midnight_blue"),
            ("volvo_estate", "silver_grey"), ("audi_saloon", "gomera"), ("sedan_98", "sedan_98_silver_512x256"),
            ("bmw_e30", "ash_mist"), ("jdm_pickup", "white"), ("crown_victoria", "fullsize_01_dark_red_512x256"),
            ("sedan_98", "sedan_98_blue_512x256"), ("landrover", "moorland_green"), ("volvo_estate", "onyx_black"),
        };
        public const int Sides = 19, CellW = 304, CellH = 114;
        const float WideM = 6.20f, HighM = 2.325f, MidM = 1.0625f;   // (PSXDeckRoom.cginc: DR_CAR_W, _H, _Y)
        const int Mips = 5;                                          // (a cell of the smallest is 19 x 7)

        static readonly int SheetId = Shader.PropertyToID("_PSXDeckCars"), OnId = Shader.PropertyToID("_PSXDeckCarsOn"), SkinId = Shader.PropertyToID("_DeckCarSkin"),
            TintId = Shader.PropertyToID("_DeckCarTint"), CellId = Shader.PropertyToID("_DeckCarCell"), SizeId = Shader.PropertyToID("_DeckCarSize");
        static RenderTexture sheet;
        static int cars;

        /// <summary>The sheet, for the picture jobs; null = empty stalls.</summary>
        public static RenderTexture Sheet => sheet;
        /// <summary>What the last making took on this side, ms, and what is in it.</summary>
        public static string Said = "not made";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { sheet = null; cars = 0; Said = "not made"; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; Push(); }

        // (behind the loading screen, before the first frame of a scene with the city in it)
        static void Loaded(Scene s, LoadSceneMode m) { if (Object.FindAnyObjectByType<City.CityWorld>() != null) Make(); }

        /// <summary>The sheet is made if it is not there, and the shader is told.</summary>
        public static void Make()
        {
            if (On && PlatformProfile.PC && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && (sheet == null || !sheet.IsCreated()))
            {
                float t0 = Time.realtimeSinceStartup;
                try { Draw(); Said = $"{cars} cars from {Sides} sides in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms"; }
                catch (System.Exception e) { Drop(); Said = "failed: " + e.Message; Debug.LogWarning("[DeckCars] the stalls stay empty: " + e); }
                Debug.Log("[DeckCars] " + Said);
            }
            Push();
        }

        /// <summary>What the shader knows; also after <see cref="On"/> has changed.</summary>
        public static void Push()
        {
            bool there = On && sheet != null && sheet.IsCreated() && cars > 0;
            Shader.SetGlobalTexture(SheetId, there ? (Texture)sheet : Texture2D.blackTexture);
            Shader.SetGlobalVector(OnId, new Vector4(there ? 1f : 0f, Mathf.Max(1, cars), Sides, Mips - 1));
        }

        static void Drop() { if (sheet != null) { sheet.Release(); if (Application.isPlaying) Object.Destroy(sheet); else Object.DestroyImmediate(sheet); } sheet = null; cars = 0; }

        static void Draw()
        {
            Drop();
            var shader = Shader.Find("PSX/DeckRoom"); if (shader == null) return;
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave }; int pass = mat.FindPass("DeckCar"); if (pass < 0) { Object.DestroyImmediate(mat); return; }
            var shells = new List<Transform>(); var root = new GameObject("DeckCars (made and thrown away)") { hideFlags = HideFlags.HideAndDontSave };
            var cb = new CommandBuffer { name = "DeckCars" };
            try
            {
                foreach (var (key, skin) in Lot)
                {
                    var def = CarModelLibrary.Load(TrafficModels.Current(key)); if (def == null) continue;
                    int at = def.skinNames != null ? Mathf.Max(0, System.Array.IndexOf(def.skinNames, skin)) : 0;
                    var place = new GameObject(def.key).transform; place.SetParent(root.transform, false);
                    if (OnFoot.CarShell.Spawn(place, def, at, out _, solid: false) != null) shells.Add(place);
                }
                if (shells.Count == 0) return;
                sheet = new RenderTexture(CellW * Sides, CellH * shells.Count, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = "PSXDeckCars", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0, antiAliasing = 1, hideFlags = HideFlags.HideAndDontSave };
                sheet.Create();
                // (a car's row is drawn at twice the size with four samples a point and made small: a car 12 ft before the eye had its outline in steps)
                int big = Shader.PropertyToID("_DeckCarBig"), row = Shader.PropertyToID("_DeckCarRow");
                cb.GetTemporaryRT(big, CellW * Sides * 2, CellH * 2, 24, FilterMode.Bilinear, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
                cb.GetTemporaryRT(row, CellW * Sides, CellH, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 1);
                void Sides19(Mesh mesh, Matrix4x4 m, int sub, Texture tex, Color tint)
                {
                    cb.SetGlobalTexture(SkinId, tex != null ? tex : Texture2D.whiteTexture); cb.SetGlobalVector(TintId, new Vector4(tint.r, tint.g, tint.b, PSXTexDecode.FlagFor(tex)));
                    for (int a = 0; a < Sides; a++)
                    {
                        cb.SetGlobalVector(CellId, new Vector4(a, 0, Sides, 1)); cb.SetGlobalVector(SizeId, new Vector4(WideM, HighM, MidM, a * Mathf.PI / (Sides - 1)));
                        cb.DrawMesh(mesh, m, mat, sub, pass);
                    }
                }
                for (int c = 0; c < shells.Count; c++)
                {
                    var into = shells[c].worldToLocalMatrix; cb.SetRenderTarget(big); cb.ClearRenderTarget(true, true, Color.clear);
                    foreach (var r in shells[c].GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var mesh = r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null; if (mesh == null || !Part(r.name)) continue;
                        var mats = r.sharedMaterials; var m = into * r.transform.localToWorldMatrix;
                        for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                        {
                            var q = mats[s]; if (q == null) continue;
                            var tex = q.HasProperty("_MainTex") ? q.mainTexture : null; Color tint = q.HasProperty("_Color") ? q.GetColor("_Color").linear : Color.white;
                            Sides19(mesh, m, s, tex, tint);
                        }
                    }
                    // the plate every car of the traffic wears at the back (PlateLamps), over what the model has there
                    if (PlateLamps.On && PlateLamps.For(shells[c].name, out var at, out var n, out var size, out var holder))
                    {
                        var turn = Quaternion.LookRotation(-n, Vector3.up);
                        if (holder.x > size.x + 0.01f || holder.y > size.y + 0.01f) Sides19(PlateLamps.PlateMesh, Matrix4x4.TRS(at + n * 0.010f, turn, new Vector3(Mathf.Max(holder.x, size.x) + 0.06f, Mathf.Max(holder.y, size.y) + 0.02f, 1f)), 0, null, new Color(0.004f, 0.004f, 0.005f));
                        Sides19(PlateLamps.PlateMesh, Matrix4x4.TRS(at + n * 0.016f, turn, new Vector3(size.x, size.y, 1f)), 0, PlateLamps.FaceTex(PlateLamps.NumberFor(c * 7907 + 31)), Color.white);
                    }
                    cb.Blit(big, row); cb.CopyTexture(row, 0, 0, 0, 0, CellW * Sides, CellH, sheet, 0, 0, 0, c * CellH);
                }
                cb.ReleaseTemporaryRT(big); cb.ReleaseTemporaryRT(row); cb.GenerateMips(sheet); Graphics.ExecuteCommandBuffer(cb); cars = shells.Count;
            }
            finally
            {
                cb.Release();
                if (Application.isPlaying) { Object.Destroy(root); Object.Destroy(mat); } else { Object.DestroyImmediate(root); Object.DestroyImmediate(mat); }
            }
        }

        /// <summary>What of a car makes its picture: the body and the wheels (no lamp covers, no shadow card).</summary>
        static bool Part(string name) => name == "Body" || name.StartsWith("Wheel");
    }
}

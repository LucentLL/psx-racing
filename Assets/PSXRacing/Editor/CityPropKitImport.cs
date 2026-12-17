using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// cars-props-1217: a delivered street prop into the kit (CityPropKit). For every socket name
    /// (CityPropKit.Names) whose <c>&lt;name&gt;.fbx</c> is in the delivery folder (the owner's
    /// <c>Charlotte_Models\Street_Props\</c>, or PSX_PROPS_SRC), its FBX and the PNGs beside it whose names start
    /// with the prop's name are copied to <c>Assets/PSXRacing/Art/CityProps/&lt;name&gt;/</c>, imported (metres,
    /// axis conversion baked, materials kept), and saved as <c>Resources/CityProps/&lt;name&gt;.prefab</c>, which the
    /// game's kit loads. A GLB-only delivery: export it to FBX in Blender first (File &gt; Export &gt; FBX, Apply
    /// Transform on). Then the city needs a re-bake (the boxes of that kind leave the baked tiles); the lamp posts
    /// do not (they are built at run time).
    /// Menu: PSX Racing &gt; City &gt; Import street props. Batch:
    /// <c>-executeMethod PSXRacing.EditorTools.CityPropKitImport.ImportAll</c>.
    /// </summary>
    public static class CityPropKitImport
    {
        const string DefaultSrc = @"C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Charlotte_Models\Street_Props";
        const string ArtDir = "Assets/PSXRacing/Art/CityProps";
        const string PrefabDir = "Assets/PSXRacing/Resources/CityProps";

        [MenuItem("PSX Racing/City/Import street props")]
        public static void ImportAll()
        {
            string src = System.Environment.GetEnvironmentVariable("PSX_PROPS_SRC");
            if (string.IsNullOrEmpty(src)) src = DefaultSrc;
            if (!Directory.Exists(src)) { Debug.LogWarning("[CityPropKit] no delivery folder: " + src); return; }
            Directory.CreateDirectory(PrefabDir);
            int n = 0;
            foreach (var name in CityPropKit.Names)
            {
                var hits = Directory.GetFiles(src, name + ".fbx", SearchOption.AllDirectories);
                string fbx = hits.Length > 0 ? hits[0] : null;
                if (fbx == null) continue;
                string dir = ArtDir + "/" + name;
                Directory.CreateDirectory(dir);
                File.Copy(fbx, dir + "/" + name + ".fbx", true);
                foreach (var png in Directory.GetFiles(Path.GetDirectoryName(fbx), name + "*.png"))
                    File.Copy(png, dir + "/" + Path.GetFileName(png), true);
                AssetDatabase.Refresh();
                string asset = dir + "/" + name + ".fbx";
                if (AssetImporter.GetAtPath(asset) is ModelImporter mi)
                {
                    mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = true;
                    mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
                    mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    mi.SaveAndReimport();
                }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                if (model == null) { Debug.LogWarning("[CityPropKit] could not import " + asset); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                int lods = 0, cols = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name.Contains("_LOD")) lods++;
                    if (mf.name.Contains("_COL")) { cols++; var r = mf.GetComponent<MeshRenderer>(); if (r != null) r.enabled = false; }
                }
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/" + name + ".prefab");
                Object.DestroyImmediate(go);
                Debug.Log($"[CityPropKit] {name}: {lods} levels, {cols} collision boxes -> {PrefabDir}/{name}.prefab");
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[CityPropKit] imported {n} street prop(s) from {src}. The city needs a re-bake for them to replace the boxes.");
        }
    }
}

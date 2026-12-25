using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    // Build from the previous handoff. Do not pass the variants directory to the regular HD importer.
    public static class UptownArrayTool
    {
        const string Folder = "Assets/PSXRacing/Resources/UptownR2";
        static readonly string[] Dirs = {"Default","Default","Variants/Truist_Piers","Variants/Legacy_Corners",
            "Default","Variants/College_Rose","Variants/Vue_Balconies","Default","Default","Default",
            "Charlotte","Charlotte","Charlotte","Charlotte","Charlotte","Charlotte","Charlotte",
            "Charlotte","Charlotte","Charlotte","Charlotte","Charlotte"};
        static readonly int[] Col = {5,1,5,1,2,5,2,15,6,0,3,4,5,6,8,9,10,11,12,13,14,15};

        static Texture2D Read(string path, int w, bool data)
        {
            var t = new Texture2D(2,2,TextureFormat.RGBA32,true,data);
            if (!t.LoadImage(File.ReadAllBytes(path)) || t.width != w || t.height != 2*w)
                throw new InvalidDataException(path);
            return t;
        }
        static Color32[] Single(string stem, int w)
        {
            var t = Read(stem+".png", w, true);
            var a = t.GetPixels32();
            Object.DestroyImmediate(t);
            return a;
        }
        static Texture2D Surface(string stem, int w)
        {
            var a = Single(stem+"_rough", w);
            var b = Single(stem+"_ao", w);
            var c = Single(stem+"_glass", w);
            for(int j=0;j<a.Length;j++) a[j] = new Color32(a[j].r,b[j].r,c[j].r,255);
            var t = new Texture2D(w,w*2,TextureFormat.RGBA32,true,true);
            t.SetPixels32(a);
            t.Apply(true);
            return t;
        }

        static Texture2D Column(string path,int col)
        {
            var sheet = new Texture2D(2,2,TextureFormat.RGBA32,false,false);
            if(!sheet.LoadImage(File.ReadAllBytes(path)) || sheet.width!=4096 || sheet.height!=512)throw new InvalidDataException(path);
            var t = new Texture2D(256,512,TextureFormat.RGBA32,true,false);
            t.SetPixels(sheet.GetPixels(col*256,0,256,512)); t.Apply(true);
            Object.DestroyImmediate(sheet);
            return t;
        }
        public static void Build()
        {
            string root = Environment.GetEnvironmentVariable("UPTOWN_SOURCE");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException("Set UPTOWN_SOURCE to Uptown_1224.");
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources","UptownR2");
            foreach (var key in new[]{"Enhanced","Colour","Normal","Surface"})
            {
                bool hd = key != "Enhanced", data = key == "Normal" || key == "Surface";
                int w = hd ? 1024 : 256;
                var format = key == "Normal" ? TextureFormat.BC5 : TextureFormat.BC7;
                var array = new Texture2DArray(w,w*2,Col.Length,format,true,data) {
                    name = key, filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Repeat, anisoLevel=8
                };
                for(int i=0;i<Dirs.Length;i++)
                {
                    string stem = Path.Combine(root,Dirs[i],hd?"HD_4x":"Enhanced_Slices",
                        $"city_facade_c{Col[i]:00}_overhaul1"+(hd?"_hd":""));
                    if (i>=10) stem=Path.Combine(root,"..","Buildings_1221","Charlotte",$"city_facade_c{Col[i]:00}_overhaul1_hd");
                    var t = (!hd && i>=10) ? Column(Environment.GetEnvironmentVariable("UPTOWN_ATLAS"),Col[i]) : key == "Surface" ? Surface(stem,w) : Read(stem+(data?"_normal":"")+".png",w,data);
                    // Raw tangent +Y RG for BC5. The shader reconstructs Z on D3D.
                    EditorUtility.CompressTexture(t,format,TextureCompressionQuality.Normal);
                    if (array.mipmapCount != t.mipmapCount || t.format != format)
                        throw new InvalidDataException($"T{i+1} {key} {t.format} mip count {t.mipmapCount}");
                    for(int mip=0;mip<t.mipmapCount;mip++) array.SetPixelData(t.GetPixelData<byte>(mip),mip,i);
                    Object.DestroyImmediate(t);
                    Debug.Log($"UPTOWN {key} T{i+1}: {Dirs[i]} c{Col[i]:00}");
                }
                array.Apply(false,false);
                string path = $"{Folder}/{key}.asset";
                var old = AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
                if(old != null) { EditorUtility.CopySerialized(array,old); EditorUtility.SetDirty(old); Object.DestroyImmediate(array); }
                else AssetDatabase.CreateAsset(array,path);
                AssetDatabase.SaveAssets();
            }
            Debug.Log("UPTOWN ARRAYS OK");
        }
    }
}

using UnityEngine;
using System.Collections.Generic;

namespace PSXRacing.City
{
    // Opt-in PC candidate. Assets are built once by UptownArrayTool, outside the standard
    // texture registry. A missing or partial set always leaves the existing facade intact.
    public static class UptownFacades
    {
        public const int Count = 9;
        public const int Stride = 4096; // wall codes 0..2305, exact in the runtime Float32 channel
        static readonly int mode = Shader.PropertyToID("_UptownOn");
        static readonly int wear = Shader.PropertyToID("_UptownWear");
        static Texture2DArray color, normal, surface;
        static int bound = -1;
        static string Folder => "UptownR2/";

        // The parent is shared by the shaft's nested OSM parts. Vivian is untagged.
        // Identify its footprint by position AND height, independent of OSM record order.
        public static int Profile(CityMap.Footprint parent)
        {
            switch (parent.landmark)
            {
                case 1: return 1;  // Corporate Center
                case 2: return 2;  // 550 S Tryon
                case 3: return 3;  // Truist
                case 15: return 4; // Legacy Union
                case 16: return 5; // Duke Energy Plaza
                case 4: return 6;  // 301 S College
                case 9: return 7;  // The Vue
                case 10: return 9; // One South at The Plaza
                case 0:
                    if (parent.h > 166 && parent.h < 174 &&
                       (parent.centre - new Vector2(-3128,3885)).sqrMagnitude < 18*18) return 8;
                    break;
            }
            return 0;
        }

        // One entry per outline, shared by all its parts. The mesh worker only
        // reads this immutable table. Do not depend on tile streaming order.
        sealed class District
        {
            internal readonly CityMap Map;
            internal readonly List<CityMap.Footprint> Hosts = new List<CityMap.Footprint>();
            internal readonly Dictionary<CityMap.Footprint,int> Rows = new Dictionary<CityMap.Footprint,int>();
            internal District(CityMap map)
            {
                Map = map;
                for(int i=0;i<=Count;i++) Hosts.Add(null);
                foreach (var f in map.footprints)
                {
                    if (f.part && f.outline >= 0) continue;
                    int index = Profile(f);
                    if (index == 0)
                    {
                        if (f.h < 5 || (f.centre - new Vector2(-2400,4650)).sqrMagnitude > 1250*1250) continue;
                        index = Hosts.Count;
                        Hosts.Add(f);
                    }
                    else Hosts[index] = f;
                    Rows[f] = index;
                }
            }
        }
        static volatile District district;
        static readonly object gate = new object();
        static District Get(CityMap map)
        {
            var d = district;
            if (d != null && d.Map == map) return d;
            lock (gate)
            {
                if (district == null || district.Map != map) district = new District(map);
                return district;
            }
        }
        public static int Host(CityMap map, CityMap.Footprint f) =>
            Get(map).Rows.TryGetValue(f,out int row) ? row : 0;
        static Texture2D blocks;
        static District uploaded;
        static void Massing(District d)
        {
            if (uploaded == d && blocks) return;
            const int sectors = 8;
            var data = new Color[d.Hosts.Count * sectors * 2];
            var scores = new float[sectors];
            for(int i = 1; i < d.Hosts.Count; i++)
            {
                var host = d.Hosts[i];
                if (host == null) continue;
                System.Array.Clear(scores,0,sectors);
                foreach (var f in d.Hosts)
                {
                    if (f == null || f == host || f.h < 9 || f.hu < 4 || f.hv < 3) continue;
                    var v = f.centre - host.centre;
                    float r = v.sqrMagnitude;
                    if (r < 23*23 || r > 320*320) continue;
                    int k = (Mathf.RoundToInt(Mathf.Atan2(v.y,v.x) * (sectors/(2*Mathf.PI))) + sectors) % sectors;
                    float score = Mathf.Min(42,Mathf.Sqrt(f.hu*f.hv)) * Mathf.Min(f.h,190) / r;
                    if (score <= scores[k]) continue;
                    scores[k] = score;
                    int at = (i*sectors+k)*2;
                    data[at] = new Color(f.centre.x,f.centre.y,f.h,f.mat);
                    data[at+1] = new Color(f.u.x,f.u.y,f.hu,f.hv);
                }
            }
            if (blocks)
            {
                if (Application.isPlaying) Object.Destroy(blocks);
                else Object.DestroyImmediate(blocks);
            }
            blocks = new Texture2D(16,d.Hosts.Count,TextureFormat.RGBAFloat,false,true)
                {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            blocks.SetPixels(data);
            blocks.Apply(false,true);
            Shader.SetGlobalTexture("_CLTMassing",blocks);
            uploaded = d;
        }

        static bool Valid(Texture2DArray a, int size) =>
            a && a.depth == 22 && a.width == size && a.height == size * 2 && a.mipmapCount >= 9;

        // Select nearby masses once from the same city data as the live walls. Each
        // azimuth sector keeps one occluder. Empty sectors have zero width.
        static void Reflectors(CityMap map)
        {
            const int Sectors = 8;
            var p = new Vector2[Count + 1];
            var score = new float[Sectors * Count];
            var hit = new Vector4[score.Length];
            foreach (var f in map.footprints)
            {
                if (f.part) continue;
                int id = Profile(f);
                if (id != 0) p[id] = f.centre;
            }
            foreach (var f in map.footprints)
            {
                if (f.part || f.h < 16 || f.hu < 4 || f.hv < 3) continue;
                for (int k = 0; k < Count; k++)
                {
                    var v = f.centre - p[k+1];
                    float d2 = v.sqrMagnitude;
                    if (d2 < 34*34 || d2 > 330*330 || Profile(f) == k+1) continue;
                    float a = Mathf.Atan2(v.y,v.x) * (Sectors/(2*Mathf.PI));
                    int slot = k*Sectors + ((Mathf.RoundToInt(a) + Sectors) % Sectors);
                    float width = Mathf.Min(Mathf.Sqrt(f.hu*f.hv), 42);
                    float weight = width * Mathf.Min(f.h,160) / d2;
                    if(weight <= score[slot]) continue;
                    score[slot] = weight;
                    hit[slot] = new Vector4(f.centre.x, f.centre.y, width, f.h);
                }
            }
            Shader.SetGlobalVectorArray("_UptownBlocks",hit);
        }

        public static void Sync()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            var map = CityMap.Loaded;
            if (map == null)
            {
                Shader.SetGlobalFloat("_CLTMode",0);
                Shader.SetGlobalFloat(mode,0);
                bound = -1;
                return;
            }
            int target = !PlatformProfile.PC || !TexturePrefs.Enhanced || !SystemInfo.supports2DArrayTextures ||
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D12
                ? 0 : TextureHD.Want ? 2 : 1;
            if (bound == target && (target == 0 || (uploaded != null && uploaded.Map == map && blocks))) return;
            Shader.SetGlobalFloat("_CLTMode",0);
            bound = target;
            Shader.SetGlobalFloat(mode, 0);
            color = normal = surface = null;
            Shader.SetGlobalTexture("_UptownColour", (Texture)null);
            Shader.SetGlobalTexture("_UptownNormal", (Texture)null);
            Shader.SetGlobalTexture("_UptownSurface", (Texture)null);
            if (target == 0) return;
            bool hd = target == 2;
            color = Resources.Load<Texture2DArray>(Folder + (hd ? "Colour" : "Enhanced"));
            if (hd)
            {
                normal = Resources.Load<Texture2DArray>(Folder + "Normal");
                surface = Resources.Load<Texture2DArray>(Folder + "Surface");
            }
            if (!Valid(color, hd ? 1024 : 256) || (hd && (!Valid(normal,1024) || !Valid(surface,1024))))
                return;
            Reflectors(map);
            Massing(Get(map));
            Shader.SetGlobalFloat("_CLTMode",2);
            Shader.SetGlobalTexture("_UptownColour", color);
            Shader.SetGlobalTexture("_UptownNormal", normal);
            Shader.SetGlobalTexture("_UptownSurface", surface);
            Shader.SetGlobalFloat(wear, 1);
            Shader.SetGlobalFloat(mode, target);
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { bound = -1; district = null; Shader.SetGlobalFloat("_CLTMode",0); Shader.SetGlobalFloat(mode, 0); }
    }
}

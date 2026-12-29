using PSXRacing.City;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// CHARLOTTE'S GALVANIZED STEEL ON A SHEET OF ITS OWN (uptown4 12-29): the guardrails, their posts, the high masts and the bars on
    /// the bridge parapets. The cell they were drawn from (city_structure.png) was cut from a corrugated roof sheet, 64 pixels a metre
    /// and not smoothed: beside West 5th's bridge a steel rail read as grey planks. The cell shares its sheet with concrete, so
    /// smoothing it there would bleed; Resources/CitySteel.png (tools/city/steel_sheet.py) has 264 a metre, mipmaps and no direction.
    ///
    /// NO BAKE: the tiles keep their meshes. When a tile stands, a worker sorts the structure mesh's triangles by their place on the
    /// sheet, and the steel ones become a second submesh with this material: one draw more on a tile that has steel, none on the
    /// others. Every other cell is drawn as it was. The PC profile only.
    /// </summary>
    public static class CitySteel
    {
        /// <summary>PSX_CITYSTEEL=0: the old cell (the picture tools' "before"). Live for tiles that stand.</summary>
        public static bool On
        {
            get => on;
            set { if (on == value) return; on = value; var w = CityWorld.Active; if (w != null) Rewear(w.transform); }
        }
        static bool on = System.Environment.GetEnvironmentVariable("PSX_CITYSTEEL") != "0";

        // CityMeshes.Bridges: CellGalv0, CellGalv1, BandMisc0, BandMisc1
        const float U0 = 0.504f, U1 = 0.746f, V0 = 0.006f, V1 = 0.119f;
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        /// <summary>For the tools and the log: tiles that have steel, and the longest the main thread took for one, ms.</summary>
        public static int Tiles { get; private set; }
        public static double WorstMs { get; private set; }

        static Material steel, plain; static int state;

        /// <summary>The structure sheet's material with the steel on it, or itself where there is none.</summary>
        static Material Steel(Material structure)
        {
            if (!on || structure == null) return structure;
            if (steel != null && plain == structure && state == structure.ComputeCRC()) return steel;
            var tex = Resources.Load<Texture2D>("CitySteel"); if (tex == null) return structure;
            if (steel == null) steel = new Material(structure) { name = structure.name + " (steel)", hideFlags = HideFlags.HideAndDontSave };
            else steel.CopyPropertiesFromMaterial(structure);
            steel.mainTexture = tex;
            steel.mainTextureScale = new Vector2(1f / (U1 - U0), 1f / (V1 - V0));
            steel.mainTextureOffset = new Vector2(-U0 / (U1 - U0), -V0 / (V1 - V0));
            PSXTexDecode.Stamp(steel); plain = structure; state = structure.ComputeCRC();
            return steel;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            CityWorld.TileBuilt -= OnTile; Tiles = 0; WorstMs = 0;
            if (PlatformProfile.PC) CityWorld.TileBuilt += OnTile;
        }

        static void OnTile(CityWorld.TileTiming tt)
        {
            var w = CityWorld.Active; if (w == null) return;
            var t = w.transform.Find("Tile_" + tt.tx + "_" + tt.tz); if (t != null) Tile(t);
        }

        /// <summary>One standing tile: its steel sorted out (once).</summary>
        public static void Tile(Transform tile)
        {
            var g = tile.Find("Structure"); if (g == null || g.TryGetComponent<CitySteelPart>(out _)) return;
            if (!g.TryGetComponent<MeshFilter>(out var mf) || !g.TryGetComponent<MeshRenderer>(out var mr)) return;
            var mesh = mf.sharedMesh; if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1) return;
            var mark = g.gameObject.AddComponent<CitySteelPart>();   // (done, or on its way)
            int n = mesh.vertexCount, total = (int)mesh.GetIndexCount(0); bool wide = mesh.indexFormat == IndexFormat.UInt32;
            var data = Mesh.AcquireReadOnlyMeshData(mesh); int rest = total; ushort[] small = null; int[] big = null;
            CityWorker.Run(() =>
            {
                using (var uv = new NativeArray<Vector2>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory))
                using (var idx = new NativeArray<int>(total, Allocator.Persistent, NativeArrayOptions.UninitializedMemory))
                {
                    data[0].GetUVs(0, uv); data[0].GetIndices(idx, 0);
                    bool Is(int i) { var c = (uv[idx[i]] + uv[idx[i + 1]] + uv[idx[i + 2]]) / 3f; return c.x > U0 && c.x < U1 && c.y > V0 && c.y < V1; }
                    int cut = 0; for (int i = 0; i + 2 < total; i += 3) if (Is(i)) cut += 3;
                    if (cut == 0) return;
                    int a = 0, b = total - cut; if (wide) big = new int[total]; else small = new ushort[total];
                    for (int i = 0; i + 2 < total; i += 3)
                    {
                        bool s = Is(i);
                        for (int k = 0; k < 3; k++) { int at = s ? b++ : a++; if (wide) big[at] = idx[i + k]; else small[at] = (ushort)idx[i + k]; }
                    }
                    rest = total - cut;
                }
            }, () =>
            {
                data.Dispose();
                if (rest == total || mark == null || mf == null || mr == null || mesh == null || mf.sharedMesh != mesh || mesh.subMeshCount != 1 || mesh.GetIndexCount(0) != total) return;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (wide) mesh.SetIndexBufferData(big, 0, 0, total, Quiet); else mesh.SetIndexBufferData(small, 0, 0, total, Quiet);
                var box = mesh.bounds; mesh.subMeshCount = 2;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, rest) { bounds = box, firstVertex = 0, vertexCount = n }, Quiet);
                mesh.SetSubMesh(1, new SubMeshDescriptor(rest, total - rest) { bounds = box, firstVertex = 0, vertexCount = n }, Quiet);
                mesh.bounds = box;
                mark.steel = true; Wear(mr); Tiles++;
                WorstMs = System.Math.Max(WorstMs, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            });
        }

        static void Wear(MeshRenderer mr) { var s = mr.sharedMaterial; mr.sharedMaterials = new[] { s, Steel(s) }; }

        /// <summary>Every tile under the city sorted and dressed as <see cref="On"/> says (the picture tools, where nothing ticks).</summary>
        public static void Rewear(Transform city)
        {
            foreach (Transform t in city)
            {
                Tile(t);
                var g = t.Find("Structure"); if (g != null && g.TryGetComponent<CitySteelPart>(out var p) && p.steel) Wear(g.GetComponent<MeshRenderer>());
            }
        }
    }

    /// <summary>On a tile's Structure object: it has been looked through (<see cref="CitySteel"/>); steel: it has some.</summary>
    public sealed class CitySteelPart : MonoBehaviour
    {
        [System.NonSerialized] public bool steel;
    }
}

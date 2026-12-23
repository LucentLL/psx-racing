using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// (grass 12-22) The drawing half of <see cref="LawnBlades"/>: the lawn round a camera from above (height and mask), the
    /// cells of blades in its view, the draws. It knows no game object by name (the bench uses it as it is).
    /// </summary>
    public sealed class LawnBladesDraw
    {
        // ---- the look (one place) ----
        /// <summary>A cell's side (m); the field's side (m) and texels.</summary>
        public const float Cell = 2f, Window = 64f;
        public const int Texels = 1024;
        /// <summary>Blades a square metre by the car; full density to this far (m); none past this far (m).</summary>
        public static float Density = 3200f, Full = 3.8f, Range = 26f;
        /// <summary>Shortest and tallest blade, its width (m), the least width on the screen (pixels).</summary>
        public static Vector4 Size = new Vector4(0.040f, 0.085f, 0.0038f, 0.9f);
        /// <summary>Root and tip against the ground's own colour, the share of that left on a blade far thinner than a pixel, blade to blade.</summary>
        public static Vector4 Tone = new Vector4(0.64f, 1.32f, 0.15f, 0.40f);
        public static float Wind = 0.07f;
        /// <summary>The field is made again when the eye has gone this far (m).</summary>
        const float Step = 4f;
        const int Lists = 9;   // each 0.71 of the blades of the one before
        /// <summary>From this list on (2: 5 m, 4: 8 m) a blade is one triangle: there it is a pixel wide.</summary>
        public static int PlainFrom = 4;
        const int CellsAcross = (int)(Window / Cell), TexelsACell = Texels / CellsAcross;

        static readonly int IdCells = Shader.PropertyToID("_LawnCells"), IdTex = Shader.PropertyToID("_LawnTex"), IdField = Shader.PropertyToID("_LawnField"),
            IdBase = Shader.PropertyToID("_LawnBase"), IdGrid = Shader.PropertyToID("_LawnGrid"), IdSize = Shader.PropertyToID("_LawnSize"),
            IdTone = Shader.PropertyToID("_LawnTone"), IdWind = Shader.PropertyToID("_LawnWind");

        readonly Material fieldMat, bladeMat;
        RenderTexture field;
        RenderTexture any;               // one texel a cell: is there lawn in it?
        byte[] lawnCells; bool lawnKnown; Vector2Int lawnFrom; int asked;
        CommandBuffer cb;
        GraphicsBuffer index, indexPlain, cells;
        NativeArray<Vector2Int> cellData;
        readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[Lists];
        readonly List<Vector2Int>[] lists = new List<Vector2Int>[Lists];
        int perCell;
        Vector4 fieldAt, fieldBase;
        Vector2 centre = new Vector2(1e9f, 1e9f);

        /// <summary>What the last field held and the last frame drew (the log and the tools).</summary>
        public int LawnParts { get; private set; }
        public int OtherParts { get; private set; }
        public int CellsDrawn { get; private set; }
        public int BladesDrawn { get; private set; }
        public int Fields { get; private set; }

        public LawnBladesDraw(Shader fieldShader, Shader bladeShader)
        {
            fieldMat = new Material(fieldShader) { hideFlags = HideFlags.HideAndDontSave };
            bladeMat = new Material(bladeShader) { hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < Lists; i++) { props[i] = new MaterialPropertyBlock(); lists[i] = new List<Vector2Int>(256); }
        }

        public void Dispose()
        {
            if (field != null) { field.Release(); Object.DestroyImmediate(field); field = null; }
            asked++;   // (an answer still on its way is for nobody)
            if (any != null) { any.Release(); Object.DestroyImmediate(any); any = null; }
            index?.Release(); indexPlain?.Release(); cells?.Release(); index = indexPlain = cells = null;
            if (cellData.IsCreated) cellData.Dispose();
            cb?.Release(); cb = null;
            Object.DestroyImmediate(fieldMat); Object.DestroyImmediate(bladeMat);
        }

        /// <summary>Is the field too old for an eye here?</summary>
        public bool FieldStale(Vector3 eye) => field == null || !field.IsCreated() || Mathf.Abs(eye.x - centre.x) > Step || Mathf.Abs(eye.z - centre.y) > Step
                                               || Mathf.Abs(eye.y - fieldBase.y) > 25f;
        /// <summary>The window's half side as the caller must gather ground for it (m).</summary>
        public const float Half = Window * 0.5f;

        readonly List<(Renderer r, int sub, int kind)> parts = new List<(Renderer, int, int)>();
        public void Begin() => parts.Clear();
        public void Add(Renderer r, int submesh, bool lawn) => parts.Add((r, submesh, lawn ? 0 : 1));
        /// <summary>A gravel shoulder the verge creeps in over (its uv.y runs 0 at the tarmac to 1 at the grass, <paramref name="width"/> m).</summary>
        public void AddShoulder(Renderer r, int submesh, float width) { parts.Add((r, submesh, 3)); fieldMat.SetVector(IdFringe, new Vector4(0f, 0f, 0f, width)); }
        static readonly int IdFringe = Shader.PropertyToID("_LawnFringe");

        /// <summary>The ground given since <see cref="Begin"/> drawn from above round this eye.</summary>
        public void MakeField(Vector3 eye)
        {
            if (field == null)
                field = new RenderTexture(Texels, Texels, 32, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear) { name = "LawnField", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, useMipMap = false, hideFlags = HideFlags.HideAndDontSave };
            if (!field.IsCreated()) field.Create();
            float per = Texels / Window;
            centre = new Vector2(Mathf.Round(eye.x / Cell) * Cell, Mathf.Round(eye.z / Cell) * Cell);   // (on the cells' own grid)
            fieldAt = new Vector4(centre.x - Half, centre.y - Half, per, Texels);
            fieldBase = new Vector4(0f, eye.y, 80f, 0f);
            if (cb == null) cb = new CommandBuffer { name = "LawnField" };
            cb.Clear();
            cb.SetRenderTarget(field);
            cb.ClearRenderTarget(true, true, Color.clear);
            fieldMat.SetVector(IdField, fieldAt); fieldMat.SetVector(IdBase, fieldBase);
            int n = 0;
            foreach (var (r, sub, kind) in parts) { if (r == null) continue; cb.DrawRenderer(r, fieldMat, sub, kind); if (kind != 1) n++; }
            LawnParts = n; OtherParts = parts.Count - n;
            // which cells have any lawn: the answer comes a few frames later, until then every cell is drawn
            if (any == null) any = new RenderTexture(CellsAcross, CellsAcross, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear) { name = "LawnCells", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            if (!any.IsCreated()) any.Create();
            fieldMat.SetTexture(IdTex, field);
            var p2 = props[0]; p2.Clear(); p2.SetVector(IdBase, new Vector4(0f, 0f, 0f, TexelsACell));
            cb.SetRenderTarget(any);
            cb.DrawProcedural(Matrix4x4.identity, fieldMat, 2, MeshTopology.Triangles, 3, 1, p2);
            Graphics.ExecuteCommandBuffer(cb);
            Fields++;
            lawnKnown = false;
            int ask = ++asked; var from = new Vector2Int(Mathf.RoundToInt((centre.x - Half) / Cell), Mathf.RoundToInt((centre.y - Half) / Cell));
            if (SystemInfo.supportsAsyncGPUReadback)
                AsyncGPUReadback.Request(any, 0, r =>
                {
                    if (ask != asked || r.hasError) return;
                    var d = r.GetData<byte>();
                    if (d.Length < CellsAcross * CellsAcross) return;
                    if (lawnCells == null) lawnCells = new byte[CellsAcross * CellsAcross];
                    NativeArray<byte>.Copy(d, lawnCells, lawnCells.Length);
                    lawnFrom = from; lawnKnown = true;
                });
        }

        bool NoLawn(int x, int z)
        {
            x -= lawnFrom.x; z -= lawnFrom.y;
            return (uint)x < CellsAcross && (uint)z < CellsAcross && lawnCells[z * CellsAcross + x] < 128;
        }

        void Buffers()
        {
            int want = Mathf.Min(13000, Mathf.RoundToInt(Density * Cell * Cell));   // (five vertices a blade under 65,536)
            if (index != null && perCell == want) return;
            index?.Release(); indexPlain?.Release(); cells?.Release(); if (cellData.IsCreated) cellData.Dispose();
            perCell = want;
            var ix = new ushort[perCell * 9];
            for (int b = 0; b < perCell; b++)
            {
                int v = b * 5, i = b * 9;
                ix[i] = (ushort)v; ix[i + 1] = (ushort)(v + 2); ix[i + 2] = (ushort)(v + 1);
                ix[i + 3] = (ushort)(v + 1); ix[i + 4] = (ushort)(v + 2); ix[i + 5] = (ushort)(v + 3);
                ix[i + 6] = (ushort)(v + 2); ix[i + 7] = (ushort)(v + 4); ix[i + 8] = (ushort)(v + 3);
            }
            index = new GraphicsBuffer(GraphicsBuffer.Target.Index, ix.Length, 2); index.SetData(ix);
            ix = new ushort[perCell * 3];
            for (int i = 0; i < ix.Length; i += 3) { ix[i] = (ushort)i; ix[i + 1] = (ushort)(i + 2); ix[i + 2] = (ushort)(i + 1); }
            indexPlain = new GraphicsBuffer(GraphicsBuffer.Target.Index, ix.Length, 2); indexPlain.SetData(ix);
            int side = Mathf.CeilToInt(40f * 2f / Cell) + 2;
            cells = new GraphicsBuffer(GraphicsBuffer.Target.Structured, side * side, 8);
            cellData = new NativeArray<Vector2Int>(side * side, Allocator.Persistent);
        }

        /// <summary>This frame's blades, queued for one camera. False: nothing to draw.</summary>
        public bool Draw(Camera cam, int layer)
        {
            CellsDrawn = BladesDrawn = 0;
            if (field == null || LawnParts == 0) return false;
            Buffers();
            for (int i = 0; i < Lists; i++) lists[i].Clear();
            var t = cam.transform; Vector3 eye = t.position, fwd = t.forward;
            // the view's cone on the ground; looking down steeply it is the whole round
            float hor = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
            float half = Mathf.Atan(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Sqrt(1f + cam.aspect * cam.aspect));
            bool all = hor < 0.5f || half > 1.45f;
            Vector2 f2 = all ? Vector2.up : new Vector2(fwd.x / hor, fwd.z / hor);
            // (pitched or rolled, the picture's corners reach past its middle row's angle: the half diagonal covers them)
            float sin = Mathf.Sin(Mathf.Min(half, 1.45f)), cos = Mathf.Cos(Mathf.Min(half, 1.45f));
            float rad = Cell * 0.7072f;
            int cx = Mathf.FloorToInt(eye.x / Cell), cz = Mathf.FloorToInt(eye.z / Cell), n = Mathf.CeilToInt(Range / Cell);
            for (int z = cz - n; z <= cz + n; z++)
                for (int x = cx - n; x <= cx + n; x++)
                {
                    float dx = (x + 0.5f) * Cell - eye.x, dz = (z + 0.5f) * Cell - eye.z;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d - rad > Range) continue;
                    if (!all && d > rad)
                    {
                        float along = dx * f2.x + dz * f2.y, across = Mathf.Abs(dx * f2.y - dz * f2.x);
                        if (across * cos - along * sin > rad) continue;   // outside the cone's side
                    }
                    if (lawnKnown && NoLawn(x, z)) continue;
                    float near = Mathf.Max(d - rad, 0f), u = near <= Full ? 1f : Full * Full / (near * near);
                    int l = 0; while (l < Lists - 1 && u <= 0.70710678f) { u *= 1.41421356f; l++; }
                    lists[l].Add(new Vector2Int(x, z));
                }
            int at = 0;
            for (int l = 0; l < Lists; l++) foreach (var c in lists[l]) if (at < cellData.Length) cellData[at++] = c;
            if (at == 0) return false;
            cells.SetData(cellData, 0, 0, at);
            CellsDrawn = at;
            var b = new Bounds(eye, new Vector3(Range * 2f + 4f, 120f, Range * 2f + 4f));
            int first = 0;
            for (int l = 0; l < Lists; l++)
            {
                int cnt = lists[l].Count;
                if (cnt > 0)
                {
                    int blades = Mathf.Clamp(Mathf.CeilToInt(perCell * Mathf.Pow(2f, -0.5f * l)), 1, perCell);
                    var p = props[l];
                    p.SetBuffer(IdCells, cells); p.SetTexture(IdTex, field); p.SetVector(IdField, fieldAt);
                    bool plain = l >= PlainFrom;
                    p.SetVector(IdBase, new Vector4(plain ? 3f : 5f, fieldBase.y, 0f, first));
                    p.SetVector(IdGrid, new Vector4(Cell, perCell, Full, Range));
                    p.SetVector(IdSize, Size); p.SetVector(IdTone, Tone); p.SetVector(IdWind, new Vector4(0.8f, 0.6f, Wind, Time.time));
                    var rp = new RenderParams(bladeMat) { camera = cam, layer = layer, worldBounds = b, matProps = p, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
                    Graphics.RenderPrimitivesIndexed(rp, MeshTopology.Triangles, plain ? indexPlain : index, blades * (plain ? 3 : 9), 0, cnt);
                    BladesDrawn += blades * cnt;
                }
                first += cnt;
            }
            return true;
        }
    }
}

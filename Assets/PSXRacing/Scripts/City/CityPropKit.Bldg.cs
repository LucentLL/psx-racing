using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE BUILDING PIECES (BLDG KIT, 2026-12-21): Codex's 27 hand-made
    //  Charlotte pieces on the street-prop kit - porch posts, piers and
    //  rails, brick and concrete steps, a window unit, a condenser, a
    //  mailbox, a roof vent, a dish, a one-car garage, a church's portico
    //  and steeples, a strip centre's canopy bay and roof unit, two shop
    //  blocks, a drive-through shell and its menu board.
    //
    //  They are Placements of the tile like the street props (the tile cache
    //  and its format unchanged), so they need a city bake; with no model
    //  staged (tools/bldg-kit.ps1) Has() is false and the generator draws
    //  what it drew before.
    //
    //  Two things differ from the street props:
    //   * the flags' upper six bits carry a HEIGHT SCALE (a post on a low
    //     porch, steps to a deck's own height) or, on a roof vent, the
    //     roof's PITCH in degrees; a steeple's length scales its plan both ways;
    //   * one driver draws every live tile's pieces together (a post in ten
    //     tiles is one batch, not ten): kinds x levels x materials calls in
    //     all, whatever the street holds. The lists are rebuilt when the eye
    //     has moved 1.5 m. Shadows from the first two levels only.
    // ======================================================================
    public static partial class CityPropKit
    {
        public const byte BldgFirst = 23;
        public const byte PostSquare = 23, PostTurned = 24, PorchPier = 25, PorchRail = 26,
                          StepsConcrete = 27, StepsConcreteRail = 28, StepsConcrete5 = 29, StepsConcrete5Rail = 30,
                          StepsBrick = 31, StepsBrickRail = 32, StepsBrick5 = 33, StepsBrick5Rail = 34,
                          HvacCondenser = 35, WindowAC = 36, Mailbox = 37, RoofVent = 38, SatDish = 39, Garage1Car = 40,
                          ChurchPortico = 41, SteepleSmall = 42, SteepleMedium = 43, StripCanopy = 44, StripRtu = 45,
                          ShopBlock3 = 46, ShopBlock4 = 47, FastFoodShell = 48, MenuBoard = 49, StripSign0 = 50, StripShop0 = 74,
                          DeckLight = 86, DeckLightDead = 87, DeckStop = 88, DeckRiser = 89, DeckDoor = 90, DeckExit = 91, DeckCabinet = 92;
        public const int StripSigns = 24, StripShops = 12, DeckPieces = 7;
        /// <summary>How many kinds of building piece there are (their names are the last of Names: one table, so no static
        /// of this file is read before it is made).</summary>
        public const int BldgKinds = 27 + StripSigns + StripShops + DeckPieces;

        /// <summary>PSX_CITY_BLDGKIT=0: the building pieces are not loaded (the generator draws its own shapes).</summary>
        public static bool BldgOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BLDGKIT") != "0";
        /// <summary>A tool with no prefabs (Editor/BldgSimDump.cs in CITYSIM) wants the placements all the same. Never set by the game.</summary>
        public static bool BldgAssume;

        /// <summary>Level distances and the last metre a piece is drawn at, per kind (from BldgFirst). A steeple, a shop block and a
        /// restaurant go as far as their tile does.</summary>
        static readonly Vector3[] BldgRange =
        {
            new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(20, 60, 260),
            new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(22, 60, 260),
            new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(22, 60, 260), new Vector3(22, 60, 260),
            new Vector3(18, 50, 240), new Vector3(18, 50, 240), new Vector3(16, 45, 240), new Vector3(18, 45, 220), new Vector3(18, 45, 220), new Vector3(40, 110, 900),
            new Vector3(45, 120, 1200), new Vector3(70, 200, 4000), new Vector3(70, 200, 4000), new Vector3(45, 120, 900), new Vector3(35, 90, 700),
            new Vector3(60, 160, 4000), new Vector3(60, 160, 4000), new Vector3(60, 160, 4000), new Vector3(25, 70, 400),
        };

        static readonly Vector3 SignRange = new Vector3(60, 160, 700);
        /// <summary>The decks' pieces hang inside a deck: none is worth a draw past a street's width of it (its openings show PSX/DeckRoom's own
        /// tubes and columns from farther out).</summary>
        static readonly Vector3 DeckLightRange = new Vector3(14, 34, 150), DeckRange = new Vector3(10, 24, 70);
        static Vector3 RangeOf(int k) => k < BldgRange.Length ? BldgRange[k] : k < DeckLight - BldgFirst ? SignRange : k <= DeckLightDead - BldgFirst ? DeckLightRange : DeckRange;

        /// <summary>The height scale as the flags' upper six bits (0 = the model's own height): 0.40 to 1.975 in steps of 0.025.</summary>
        public static byte HeightCode(float sy) =>
            Mathf.Abs(sy - 1f) < 0.0125f ? (byte)0 : (byte)(Mathf.Clamp(Mathf.RoundToInt((sy - 0.40f) / 0.025f), 1, 63) << 2);
        static float HeightOf(int code) => code == 0 ? 1f : 0.40f + 0.025f * code;
        /// <summary>A roof's pitch (degrees, 0-63) in the same bits (RoofVent).</summary>
        public static byte PitchCode(float deg) => (byte)(Mathf.Clamp(Mathf.RoundToInt(deg), 0, 63) << 2);

        /// <summary>Record a building piece (the caller has asked Has(kind)): <paramref name="length"/> stretches it along its front
        /// (a rail to its bay, a canopy to its share of the wall; a steeple in plan), <paramref name="code"/> HeightCode or PitchCode.</summary>
        public static void Piece(List<Placement> into, byte kind, Vector3 localFoot, Vector2 front, float length = 0f, byte code = 0, bool noCollide = false, Color32 tint = default)
        {
            into.Add(new Placement { kind = kind, pos = localFoot, yaw = YawOf(front), length = length, tint = tint, flags = (byte)((noCollide ? NoCollide : 0) | (code & 0xFC)) });
        }

        static Matrix4x4 BldgMatrix(Vector3 origin, in Placement q, float width)
        {
            float sx = q.length > 0f ? q.length / width : 1f;
            int code = q.flags >> 2;
            var r = Quaternion.Euler(0f, q.yaw, 0f);
            float sy = 1f, sz = 1f;
            if (q.kind == RoofVent) r = r * Quaternion.Euler(code, 0f, 0f);
            else sy = HeightOf(code);
            if (q.kind == SteepleSmall || q.kind == SteepleMedium || q.kind == ChurchPortico) sz = sx;
            // a deck's piece carries the light at its place (CityMeshes.DkPiece) in the third decimal of its scale: the drawers hand over matrices alone (PSX/DeckPiece)
            if (q.kind >= DeckLight && q.kind <= DeckCabinet && q.tint.a == 255)
            {
                const float S = 0.01f / 263f;
                sx *= 1f + (q.tint.r + 8) * S; sy *= 1f + (q.tint.g + 8) * S; sz *= 1f + (q.tint.b + 8) * S;
            }
            return Matrix4x4.TRS(origin + q.pos, r, new Vector3(sx, sy, sz));
        }

        /// <summary>A tile's building pieces (its share of the one driver's batches). In edit mode too (a picture tool stands
        /// tiles there: without ExecuteAlways OnEnable never ran and nothing was drawn).</summary>
        [ExecuteAlways]
        sealed class BldgTileDraw : MonoBehaviour
        {
            public struct Inst { public byte kind; public Matrix4x4 m; public Vector3 at; }
            public readonly List<Inst> inst = new List<Inst>();
            public readonly List<ParkedInst> cars = new List<ParkedInst>();
            public Bounds box; public float reach;
            public void AddCar(in ParkedInst c)
            {
                if (inst.Count + cars.Count == 0) box = new Bounds(c.at, Vector3.one); else box.Encapsulate(c.at);
                cars.Add(c);
            }
            public void Add(byte kind, Matrix4x4 m, Vector3 at)
            {
                if (inst.Count + cars.Count == 0) box = new Bounds(at, Vector3.one); else box.Encapsulate(at);
                inst.Add(new Inst { kind = kind, m = m, at = at });
                reach = Mathf.Max(reach, RangeOf(kind - BldgFirst).z);
                bldgDirty = true;
            }
            void OnEnable() { bldgLive.Add(this); bldgDirty = true; }
            void OnDisable() { bldgLive.Remove(this); bldgDirty = true; }
            void LateUpdate() { if (bldgLive.Count > 0 && bldgLive[0] == this) DrawBldg(Camera.main); }
        }
        static readonly List<BldgTileDraw> bldgLive = new List<BldgTileDraw>();
        /// <summary>The pictures' helper: the standing piece of this kind nearest <paramref name="at"/> within <paramref name="r"/> m.</summary>
        public static bool BldgNear(byte kind, Vector3 at, float r, out Matrix4x4 m)
        {
            m = Matrix4x4.identity; float best = r * r; bool got = false;
            foreach (var t in bldgLive)
                if (t != null) foreach (var i in t.inst) { float d = (i.at - at).sqrMagnitude; if (i.kind == kind && d < best) { best = d; m = i.m; got = true; } }
            return got;
        }
        static bool bldgDirty = true;
        static Vector3 bldgEye = new Vector3(float.NaN, 0f, 0f);
        static List<Matrix4x4>[] bldgBatch;
        static MaterialPropertyBlock bldgGlow;
        static readonly int BldgEmitId = Shader.PropertyToID("_EmissionColor");
        /// <summary>The last frame's draws, instances and triangles (the frame-cost probe).</summary>
        public static int BldgDraws, BldgInstances, BldgTris;
        /// <summary>The draws' box round the eye (a timing tool makes it small, so that what it queued at one place is not drawn at the next).</summary>
        public static float BldgBoundsM = 9000f;

        /// <summary>Draw every live tile's building pieces for this frame (edit mode runs no LateUpdate: a picture tool calls it
        /// before each render).</summary>
        public static void DrawBldg(Camera cam)
        {
            if (cam == null || kits == null || bldgLive.Count == 0) return;
            var eye = cam.transform.position;
            DrawParked(eye);
            const int nk = BldgKinds;
            bldgBatch ??= new List<Matrix4x4>[nk * 3];
            if (bldgDirty || !((eye - bldgEye).sqrMagnitude < 1.5f * 1.5f))
            {
                bldgDirty = false; bldgEye = eye;
                foreach (var l in bldgBatch) l?.Clear();
                BldgInstances = 0;
                foreach (var t in bldgLive)
                {
                    if (t == null || t.inst.Count == 0 || t.box.SqrDistance(eye) > t.reach * t.reach) continue;
                    foreach (var i in t.inst)
                    {
                        int k = i.kind - BldgFirst;
                        var rg = RangeOf(k);
                        float dd = (i.at - eye).sqrMagnitude;
                        if (dd > rg.z * rg.z) continue;
                        int lod = dd < rg.x * rg.x ? 0 : dd < rg.y * rg.y ? 1 : 2;
                        (bldgBatch[k * 3 + lod] ??= new List<Matrix4x4>(64)).Add(i.m);
                        BldgInstances++;
                    }
                }
            }
            bldgGlow ??= new MaterialPropertyBlock();
            float glow = Glow;
            BldgDraws = 0; BldgTris = 0;
            var all = new Bounds(eye, Vector3.one * BldgBoundsM);
            for (int b = 0; b < bldgBatch.Length; b++)
            {
                var list = bldgBatch[b];
                if (list == null || list.Count == 0) continue;
                var kit = kits[BldgFirst + b / 3];
                if (kit == null) continue;
                int lod = b % 3;
                var mesh = kit.lod[lod]; var mats = kit.mats[lod];
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    var mat = mats[s];
                    if (mat == null) continue;
                    var rp = new RenderParams(mat)
                    {
                        shadowCastingMode = lod < 2 && b / 3 < 27 + StripSigns ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = all,
                    };
                    if (kit.emit[lod][s])
                    {
                        bldgGlow.Clear(); int gk = b / 3 + BldgFirst;
                        if (gk >= DeckLight) bldgGlow.SetColor(BldgEmitId, (gk == DeckExit ? new Color(1.0f, 0.10f, 0.06f) : new Color(0.92f, 1.06f, 1.16f)) * (1.3f * Mathf.Max(glow, 0.45f)));   // (a deck's tubes and its red EXIT signs burn all day: it is dim inside)
                        else bldgGlow.SetColor(BldgEmitId, (b / 3 == StripCanopy - BldgFirst ? new Color(0.76f, 0.88f, 1.0f) : new Color(1.0f, 0.82f, 0.55f)) * (1.6f * glow));   // (the covered walk's tubes are fluorescent: PSX/PropEmit warms what it is given)
                        rp.matProps = bldgGlow;
                    }
                    for (int at = 0; at < list.Count; at += 480)
                    {
                        int n = Mathf.Min(480, list.Count - at);
                        Graphics.RenderMeshInstanced(rp, mesh, s, list, n, at);
                        BldgDraws++; BldgTris += (int)(mesh.GetIndexCount(s) / 3) * n;
                    }
                }
            }
        }

        /// <summary>How many building pieces have a model (the job's log).</summary>
        public static int BldgLoaded { get { int n = 0; for (int k = BldgFirst; k < Names.Length; k++) if (Has((byte)k)) n++; return n; } }
        /// <summary>The model's own size (the placement code's sockets), zero without one.</summary>
        public static Vector3 SizeOf(byte kind) => Has(kind) ? kits[kind].lod[0].bounds.size : Vector3.zero;

        /// <summary>The PC's HD tier (TextureHD): the pieces' normal and roughness maps on their own materials, the sun per pixel. The
        /// maps are held by one asset only the PC loads.</summary>
        static void BldgMaps()
        {
            if (!TextureHD.Want) return;
            var a = Resources.Load<BldgKitMaps>(ResourceDir + "BldgKitMaps");
            if (a == null || a.mats == null) return;
            int n = 0;
            for (int i = 0; i < a.mats.Length; i++)
            {
                var m = a.mats[i];
                if (m == null || !m.HasProperty("_HDNormal") || i >= a.nrm.Length || a.nrm[i] == null) continue;
                m.SetTexture("_HDNormal", a.nrm[i]);
                if (i < a.rough.Length && a.rough[i] != null) m.SetTexture("_HDRough", a.rough[i]);
                m.EnableKeyword(TextureHD.Keyword);
                n++;
            }
            Debug.Log($"[CityPropKit] building pieces: {n} materials with their normal and roughness maps (HD tier)");
        }
    }
}

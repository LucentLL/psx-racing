using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND C, BRIDGES (12-08; the owner on PC108's Uptown Loop: "seeing through gaps in bridges while
    /// driving under them"). Every fix here is judged by the city sanity check's S1
    /// (Editor/CitySanity.Bridges.cs: sight lines from the roads' lanes into the drawn bridge) over the
    /// whole city. DEFAULT OFF (12-08, the round stopped early: S1 fell 2,183 -> 339 stretches but is not at
    /// zero, and ground kept more than 3 m over a road rose 57 -> 267 m2 on 21 tiles, not yet looked at; HANDOFF.md,
    /// round C): PSX_CITY_BRIDGEFIX=1 at the bake turns it on. Off, every structure is exactly as mountain-nm
    /// b755fe4c drew it.
    ///
    ///   1. THE LANE CLIP HAS A CEILING (CityMeshes.LaneClip.cs, LaneClipOver). The cause of the owner's
    ///      report: since 11-25 "nothing raised or laid inside a lane" cut every ground-level bucket's
    ///      triangles inside a drawn arm's travelled way that stand "at or above its pavement" - with no
    ///      upper bound, so a bridge's SOFFIT and FASCIAS (the Concrete bucket), the strip floored between
    ///      two decks and a union's slab were cut away over every road that passes under them. A box girder
    ///      hid the hole but for the deck's overhangs (the slit "between the parapet and the beam": South
    ///      Tryon Street over I-277); between plate girders the whole deck was open to the sky.
    ///   2. THE BACKWALL CLOSES A HAND OF AIR (CityMeshes.Bridges.cs, EmitAbutments). Where another road's
    ///      corridor holds the lattice down under an approach, the land at the deck's end line stands near
    ///      the slab and the road past it lies over a hollow: no backwall was drawn there (under 0.5 m),
    ///      and the eye looked in under the approach.
    ///   3. A RETAINING FACE FOLLOWS THE GROUND (<see cref="EmitRetainFace"/>): one quad a span, its foot
    ///      read at the span's two ends only, stood open over ground that falls away between them (the
    ///      wedge of sky between a deck's end and the wall beside its approach).
    ///   4. AN ABUTMENT HAS RETURN WALLS (<see cref="EmitWingWalls"/>): the backwall is as wide as the deck. Past
    ///      its two ends, under the approach's edges, the lattice may fall away under the road (the same hollow)
    ///      with the verge sheet and the rail standing over it: from the lanes below, beside the abutment, the eye
    ///      looked in under the approach's edge. A wall along each approach edge closes it, only where the land
    ///      under or beside the edge stands low.
    ///   5. A PARAPET'S END AT ITS EDGE'S END IS CLOSED (CityMeshes.cs, EmitSide): a deck or approach rail ran on
    ///      uncapped into the road beyond wherever that road draws its edge within 0.75 m (EdgeContinueM); out of
    ///      line by up to that much, or with no rail beyond, both open ends showed the rail's inside.
    /// The tiles are BAKED: the fix needs the city re-baked.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>The round's switch (a field: a picture tool flips it and drops the tiles).</summary>
        public static bool BridgeFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRIDGEFIX") == "1";

        /// <summary>A retaining face is laid in pieces no longer than this (the closing pass's own step:
        /// the lattice under it bends at its 8 m corners and along its diagonals).</summary>
        const float RetainStepM = 2f;
        /// <summary>How far under the lowest ground beside it a piece's foot is tucked.</summary>
        const float RetainTuckM = 0.1f;
        static readonly List<float> retainFoot = new List<float>(64);

        /// <summary>
        /// The face under a retained edge from <paramref name="eA"/> to <paramref name="eB"/> (tile-local, at
        /// the tarmac's height), in pieces of <see cref="RetainStepM"/>: each piece's foot is the lowest
        /// lattice within half a step either way along the face's line (RailOverhangM outside it, where the
        /// old face read it at the span's two ends), less the corridor's sink and a tuck. The old face was
        /// one quad a span - up to ten metres - with a straight foot between two samples: where the ground
        /// fell away between them (the first span past a deck's end, a hollow another road's corridor
        /// holds) the wall stood open over it.
        /// </summary>
        static void EmitRetainFace(CityMap map, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float v0, float v1)
        {
            float len = Vector2.Distance(new Vector2(eA.x, eA.z), new Vector2(eB.x, eB.z));
            int pieces = Mathf.Clamp(Mathf.CeilToInt(len / RetainStepM), 1, 24);
            int n = 2 * pieces;
            retainFoot.Clear();
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n;
                var p = Vector3.Lerp(eA, eB, t);
                var o2 = Vector2.Lerp(outA, outB, t);
                o2 = o2.sqrMagnitude > 1e-8f ? o2.normalized : outA;
                var q = new Vector2(p.x + tileOrigin.x, p.z + tileOrigin.z) + o2 * RailOverhangM;
                retainFoot.Add(LatticeY(map, q.x, q.y));
            }
            for (int j = 0; j < pieces; j++)
            {
                float t0 = (float)j / pieces, t1 = (float)(j + 1) / pieces;
                var p0 = Vector3.Lerp(eA, eB, t0); var p1 = Vector3.Lerp(eA, eB, t1);
                float f0 = RetainFootAt(2 * j), f1 = RetainFootAt(2 * j + 2);
                barrierBucket.WallSloped(p0, p1, Mathf.Min(f0, p0.y - KerbFaceM), p0.y, Mathf.Min(f1, p1.y - KerbFaceM), p1.y,
                                         outA, Mathf.Lerp(v0, v1, t0), Mathf.Lerp(v0, v1, t1), 0f, 0.15f);
            }
        }

        /// <summary>An abutment's return walls: how far back along the approach they look, their step, where
        /// they stand (4 cm behind the plane of the approach rail's outer face, inside its solid: no two faces in one depth),
        /// their top under the edge (under a rail: inside its solid; else just under the verge's first inch) and
        /// how low the land must stand under the edge for a piece to be laid.</summary>
        const float WingLenM = 10f, WingStepM = 2f, WingOutM = RailOverhangM - 0.04f, WingTopRailM = 0.2f, WingTopBareM = 0.06f, WingNeedM = 0.3f;
        public static int WingWallPieces;

        /// <summary>
        /// The return walls of the abutment at arc <paramref name="s"/> of the current edge (its sections and
        /// span flags are the tile's own, as EmitAbutments reads them); <paramref name="dir"/>: which way the
        /// bridge is. Along each edge of the approach, from the end line back: a wall from under the land up
        /// to under the edge, facing out, wherever the lattice 0.3 m outside it, under it or 0.8 m in under the
        /// road stands more than <see cref="WingNeedM"/> below the edge. Not on a side another surface owns or
        /// shares (a gore, a union, a squeeze strip), nor on a retained one (its own face closes it).
        /// </summary>
        static void EmitWingWalls(CityMap map, TileMeshes tm, float s, int dir)
        {
            int n = sections.Count;
            if (n < 2) return;
            var o = tm.origin;
            for (int side = -1; side <= 1; side += 2)
            {
                bool have = false, prevNeed = false; Vector3 prevW = default; float prevTop = 0f, prevBot = 0f, prevU = 0f;
                for (float u = 0f; u <= WingLenM + 1e-3f; u += WingStepM)
                {
                    float su = s - dir * u;   // back along the approach
                    if (su < sections[0].s || su > sections[n - 1].s) break;
                    if (!SectionAt(su, out var L, out var R, out var right)) break;
                    // the span it stands beside
                    // (read 5 cm further back: the end line itself is a section, with the deck's span on its other side)
                    int k = 1;
                    float sk = su - dir * 0.05f;
                    while (k < n - 1 && sections[k].s < sk) k++;
                    var f = spanFlags[k]; var sf = f[side];
                    if (f.elev || f.skip || f.wedge || sf.gap || sf.union || sf.retain || sf.cut || sf.median) break;
                    if (sections[k - 1].Strip(side) >= 0f || sections[k].Strip(side) >= 0f) break;
                    var ed = side < 0 ? L : R;
                    var outw = new Vector3(right.x, 0f, right.y) * (side < 0 ? -1f : 1f);
                    var w = ed + outw * WingOutM;
                    float gOut = LatticeY(map, w.x + o.x + outw.x * 0.3f, w.z + o.z + outw.z * 0.3f);
                    float gAt = LatticeY(map, w.x + o.x, w.z + o.z);
                    float gIn = LatticeY(map, ed.x + o.x - outw.x * 0.8f, ed.z + o.z - outw.z * 0.8f);
                    float gLow = Mathf.Min(gOut, Mathf.Min(gAt, gIn));
                    bool need = ed.y - gLow > WingNeedM;
                    float top = ed.y - (sf.rail ? WingTopRailM : WingTopBareM), bot = gLow - 0.8f;
                    if (have && (need || prevNeed))
                    {
                        structBucket.WallSloped(prevW, w, prevBot, prevTop, bot, top, new Vector2(outw.x, outw.z),
                                                prevU / StructRepeatM, u / StructRepeatM, BandWall0, BandWall1);
                        WingWallPieces++;
                    }
                    have = true; prevW = w; prevTop = top; prevBot = bot; prevU = u; prevNeed = need;
                    if (!need && u >= 4f) break;   // the land is back under the road
                }
            }
        }

        static float RetainFootAt(int k)
        {
            float y = retainFoot[k];
            if (k > 0) y = Mathf.Min(y, retainFoot[k - 1]);
            if (k < retainFoot.Count - 1) y = Mathf.Min(y, retainFoot[k + 1]);
            return y - CityElevation.CorridorSink - RetainTuckM;
        }
    }
}

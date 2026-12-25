using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // THE UPTOWN WALLS' DEPTH (uptown-1224, by Codex): ribs, slab edges and copings that stand out of a tower's or a neighbour's
        // wall, so that it has a profile along the street. Solid strip (column 7), never a window tile; near tiles only (the far
        // copies have none). Each vertex says in UV1 how it stands to its bar's middle line on the wall, and PSX/Lit draws the bar in
        // as it falls under a pixel and half: gone before the near tile gives way to the far copy, and gone while the look is off.
        const float TrimUpright = -8192f, TrimLevel = -8200f;
        static Vector3 trimMid, trimAcross, trimOut;
        static float trimKind, trimBearing;
        static Vector4 UptownTrimFac(Vector3 p) => new Vector4(Vector3.Dot(p - trimMid, trimAcross), Vector3.Dot(p - trimMid, trimOut), trimKind, trimBearing);

        static void UptownTrim(TileMeshes tm, Vector2 a, Vector2 b, float y0, float y1, Vector2 outward)
        {
            int id = Bucket.UptownWall;
            float span = Bucket.FacLen;
            if (id == 0 || !Bucket.FacOn || span < 6f || y1 - y0 < 6f || skylineBuild || proxyBuild ||
                facFloorH < 1f || (Bucket.Tint.a & FacadeMetalBit) != 0 || facLook == 7) return;
            bool nearby = id > UptownFacades.Towers;
            if (nearby && (y1 - y0 < 11f || span < 10f || span > 120f)) return;
            float bottom = Mathf.Max(y0 + 0.04f, facBase + facFloorH * 1.1f);
            if (bottom >= y1 - 0.4f) return;
            bool slab = id == 2 || id == 7 || id == 8 || id == 9, fin = id == 3 || id == 5;
            var keep = Bucket.Tint; bool keepNc = Bucket.NoCollide, keepOn = Bucket.FacOn;
            Vector2 dir = (b - a) / span;
            bool roundA = facCornerA == 1, roundB = facCornerB == 1;   // an outer corner: the two walls' bars meet in a mitre
            trimOut = new Vector3(outward.x, 0f, outward.y);
            trimBearing = Mathf.Atan2(outward.y, outward.x);
            try
            {
                Bucket.NoCollide = true; Bucket.FacOn = false; Bucket.UptownTrimOn = true;
                // (an even red byte keeps column 7)
                Bucket.Tint = id == 6 ? new Color32(144, 101, 92, 224) : fin || slab ? new Color32(154, 159, 163, 240)
                            : nearby ? new Color32(98, 93, 86, 224) : new Color32(164, 158, 144, 224);
                if (slab)
                {
                    int every = id == 8 ? 2 : 1;
                    float t = id == 9 ? 0.40f : id == 7 ? 0.26f : 0.17f, deep = id == 7 ? 0.94f : id == 8 ? 0.53f : 0.30f;
                    for (int j = Mathf.CeilToInt((bottom - facBase) / facFloorH); j < 100; j += every)
                    {
                        float y = facBase + facFloorH * j;
                        if (y + t >= y1) break;
                        TrimBand(tm, a, dir, span, y, y + t, deep, roundA, roundB);
                    }
                }
                else if (!nearby)
                {
                    int col = id == 4 ? LookBlue : id == 5 ? LookTeal : LookGranite;
                    int bays = Mathf.Max(2, Mathf.RoundToInt(FacadeReps(span, col) * 8f)), step = id == 3 ? 1 : id == 4 || id == 5 ? 3 : 2;
                    float half = id == 4 ? 0.40f : id == 1 ? 0.31f : id == 6 ? 0.22f : 0.11f, deep = fin ? 0.53f : id == 1 ? 0.64f : 0.40f;
                    for (int k = 0; k <= bays; k += step)
                        TrimRib(tm, a, dir, Mathf.Clamp(k * span / bays, half + 0.05f, span - half - 0.05f), half, bottom, y1 - 0.08f, deep);
                }
                else
                {
                    // a neighbour: its coping, and a lintel over the street floors
                    TrimBand(tm, a, dir, span, y1 - 0.32f, y1 - 0.04f, 0.28f, roundA, roundB);
                    float belt = facBase + facFloorH * 2f;
                    if (belt > bottom && belt + 0.7f < y1) TrimBand(tm, a, dir, span, belt, belt + 0.24f, 0.43f, roundA, roundB);
                }
            }
            finally { Bucket.Tint = keep; Bucket.NoCollide = keepNc; Bucket.FacOn = keepOn; Bucket.UptownTrimOn = false; }
        }

        static void TrimFace(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 facing)
        {
            float u = (q - p).magnitude / 2f, v = (s - p).magnitude / 8f;
            buckets[(int)Slot.FacadeGlass].Face(p, s, r, q, facing, Vector2.zero, new Vector2(0f, v), new Vector2(u, v), new Vector2(u, 0f));
        }

        /// <summary>An upright bar: its front, two sides and foot (a street never sees its top).</summary>
        static void TrimRib(TileMeshes tm, Vector2 a, Vector2 dir, float at, float half, float y0, float y1, float deep)
        {
            var e = new Vector3(dir.x, 0f, dir.y);
            trimKind = TrimUpright; trimAcross = e; trimMid = L(a + dir * at, y0, tm);
            Vector3 A = trimMid - e * half, B = trimMid + e * half, D = trimOut * deep, H = Vector3.up * (y1 - y0);
            TrimFace(A + D, B + D, B + D + H, A + D + H, trimOut);
            TrimFace(A, A + D, A + D + H, A + H, -e);
            TrimFace(B, B + D, B + D + H, B + H, e);
            TrimFace(A, B, B + D, A + D, Vector3.down);
        }

        /// <summary>A level bar along the whole wall: front, top and underside, mitred at an outer corner, closed at any other.</summary>
        static void TrimBand(TileMeshes tm, Vector2 a, Vector2 dir, float span, float y0, float y1, float deep, bool mitreA, bool mitreB)
        {
            var e = new Vector3(dir.x, 0f, dir.y);
            float ym = (y0 + y1) * 0.5f;
            trimKind = TrimLevel; trimAcross = Vector3.up; trimMid = L(a, ym, tm);
            Vector3 A = L(a, y0, tm), B = L(a + dir * span, y0, tm), D = trimOut * deep, H = Vector3.up * (y1 - y0);
            Vector3 Af = A + D - (mitreA ? e * deep : Vector3.zero), Bf = B + D + (mitreB ? e * deep : Vector3.zero);
            TrimFace(Af, Bf, Bf + H, Af + H, trimOut);
            TrimFace(A + H, B + H, Bf + H, Af + H, Vector3.up);
            TrimFace(A, B, Bf, Af, Vector3.down);
            if (!mitreA) TrimFace(A, Af, Af + H, A + H, -e);
            if (!mitreB) TrimFace(B, Bf, Bf + H, B + H, e);
        }
    }
}

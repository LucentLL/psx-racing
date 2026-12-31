using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 10c (agent BLDGCLT, 2026-12-22; PSX_CITY_SMALLBLDG3's letter s): the lot before a strip centre. The street
    /// photos have it full of painted stalls and cars; ours was an empty sheet of asphalt, or a mapped lot with lines and no car.
    ///   - on the asphalt before a covered walk (a yard, or a lot without lines of its own): a row of head-in stalls along the walk,
    ///     a 24 ft aisle, a double row, the next aisle - as deep as the asphalt goes. The lots' own paint, stall size and slot;
    ///   - parked cars in them and in the mapped lots' stalls near the shops: the traffic's own shells, standing (CityPropKit.Parked.cs).
    /// A stall stands only where every part of it, and the aisle it is entered from, is this tile's drawn asphalt, off the streets,
    /// the driveways, the kerbs and the buildings.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_PARKED=0: the stalls without cars.</summary>
        public static bool Sb10ParkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PARKED") != "0";
        public static int Sb10StallCount, Sb10LotCars, Sb10YardCars, Sb10Fronts;
        const float Sb10NoseM = Sb9WalkDeepM + 0.35f, Sb10AisleM = 7.3f, Sb10LiftM = 0.018f;
        const int Sb10FrontCars = 16, Sb10TileCars = 30;

        /// <summary>Asphalt to park on at p: a yard's or a lot's (not a lot's own stalls), flat, clear of everything; its height.</summary>
        static bool Sb10Asphalt(CityMap map, Vector2 p, bool ownStalls, out float y)
        {
            y = Sb12D(map, p, out bool drawn);
            if (!drawn || y > LatticeY(map, p.x, p.y) + 0.06f) return false;   // (outside the tile; a walk, an island)
            int li = LotPavementAt(map, p);
            if (li < 0) { if (G2ClassAt(p) != 2) return false; }
            else if (OutlineProfileOn && map.lots[li].survey == 3) return false;   // (no stall and no car on a plaza)
            else if (!ownStalls && map.lots[li].runFoot != null && InStallBand(map.lots[li], p)) return false;
            if (!map.FootprintClear(p, 0.9f) || LotEntOnWay(map, p, 0.6f) || OnDriveway(p, 0.8f)) return false;
            if (CityRail.NearLine(p, 4.5f)) return false;   // no stall and no car on a siding (the rails lie on the pavement drawn there: the paint lifted them 10 to 45 mm)
            return !(map.NearestRoadPoint(p, 40f, false, out int ei, out _, out float rd) && rd < map.edges[ei].width * 0.5f + 3.0f);
        }

        static readonly List<Vector4> sb10At = new List<Vector4>();   // the fronts of this tile: a, c

        /// <summary>From <see cref="Sb9FlushWalks"/>, before its list is cleared: the runs of one wall are one front.</summary>
        static void Sb10Lots(CityMap map, TileMeshes tm)
        {
            sb10At.Clear(); Sb15Begin();
            int cars = 0;
            for (int i = 0; i < sb9Walks.Count;)
            {
                Vector2 a = sb9Walks[i].a, c = sb9Walks[i].c, n = sb9Walks[i].n; i++;
                while (i < sb9Walks.Count && Vector2.Dot(sb9Walks[i].n, n) > 0.999f && (sb9Walks[i].a - c).sqrMagnitude < 0.01f) { c = sb9Walks[i].c; i++; }
                sb10At.Add(new Vector4(a.x, a.y, c.x, c.y));
                if (Vector2.Distance(a, c) >= 3f * StallW + 1f) { Sb10Fronts++; Sb10Rows(map, tm, a, c, n, ref cars); }
            }
            if (Sb10ParkOn) Sb12LotCars(map, tm, ref cars);   // SMALL BUILDINGS 12: every mapped lot's stalls
            Sb15Fill(map, tm);   // SMALL BUILDINGS 15: what is bare yet
        }

        static void Sb10Rows(CityMap map, TileMeshes tm, Vector2 a, Vector2 c, Vector2 n, ref int cars)
        {
            float len = Vector2.Distance(a, c); Vector2 dir = (c - a) / len;
            int N = Mathf.Min(120, Mathf.FloorToInt(len / StallW));
            float x0 = 0.5f * (len - N * StallW);
            var ok = new bool[N];
            float d = Sb10NoseM; int here = 0;
            Bucket paint = null; float u = 0.5f * (stallU0 + stallU1);
            for (int row = 0; row < 5; row++)
            {
                // row 0 and the even ones: noses to the shops, entered from the far side; the odd ones the other way round
                bool nose = (row & 1) == 0; float aisle = nose ? d + StallD + 3.6f : d - 3.6f;
                int any = 0;
                for (int i = 0; i < N; i++)
                {
                    Vector2 m = a + dir * (x0 + (i + 0.5f) * StallW);
                    ok[i] = !(TracedStallsOn && TsZone(m)) && Sb10Asphalt(map, m + n * aisle, false, out _);
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < 6 && ok[i]; k++)
                    {
                        ok[i] = Sb10Asphalt(map, m + dir * ((k & 1) == 0 ? -1.3f : 1.3f) + n * (d + 0.15f + (k >> 1) * 2.55f), false, out float y);
                        lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
                    }
                    if (hi - lo > 0.5f) ok[i] = false;
                }
                for (int i = 0; i < N;)   // (no row of one or two)
                {
                    int j = i; while (j < N && ok[j]) j++;
                    if (j - i < 3) for (int k = i; k < j; k++) ok[k] = false; else any += j - i;
                    i = Mathf.Max(j, i + 1);
                }
                if (any > 0 && paint == null)
                {
                    EnsureLots(map);
                    if (stallSlot < 0) return;
                    var worn = buckets[(int)SlotOf(stallSlot, Surface.AsphaltOld)]; var fresh = buckets[(int)SlotOf(stallSlot, Surface.AsphaltNew)];
                    paint = worn.Count > 0 || fresh.Count == 0 ? worn : fresh;   // (a slot the tile draws already, where there is one)
                }
                bool keep = Bucket.NoCollide; Bucket.NoCollide = true;
                for (int i = 0; i <= N; i++)
                    if ((i > 0 && ok[i - 1]) || (i < N && ok[i])) Sb10Line(map, tm, paint, a + dir * (x0 + i * StallW) + n * (d + 0.05f), n, dir, StallD - 0.1f, u);
                Bucket.NoCollide = keep;
                for (int i = 0; i < N; i++)
                {
                    if (!ok[i]) continue;
                    Sb10StallCount++; Sb15Take(a + dir * (x0 + (i + 0.5f) * StallW) + n * (d + StallD * 0.5f), nose ? -n : n);
                    if (!Sb10ParkOn || here >= Sb10FrontCars || cars >= Sb10TileCars) continue;
                    Vector2 m = a + dir * (x0 + (i + 0.5f) * StallW) + n * (d + StallD * 0.5f);
                    if ((Sb4Hash(m, 1013u) & 1023u) >= (row == 0 ? 430u : row == 1 ? 230u : 110u)) continue;
                    if (Sb10Park(map, tm, m, nose ? -n : n)) { here++; cars++; Sb10YardCars++; }
                }
                if (row > 0 && any == 0 && nose) break;
                d += nose ? StallD + Sb10AisleM : StallD;
            }
        }

        // ---- (round 15) a stall line wider than its paint, as the road's lines are. A quad of the paint's own 10 cm fell under a pixel from
        // 30 m on and broke into white dots that crawl as one drives (the owner's complaint about the road lines too). The strip is now up
        // to 0.9 m wide and carries the piece of the road texture the line stands in, asphalt either side: far away the texture's own mips
        // thin the paint out instead of the rasteriser dropping it. Letter s; the mapped lots' lines and the strips' own alike.
        static float stallM, stallPerM, stallHalf;
        static Vector2 stallFoot, stallAlong;
        public static bool StallWide => SmallBldg3StripOn && SmallBldg2On && stallHalf > 0.2f;
        static float StallCutHalf => StallWide ? stallHalf : 0.5f * StallLineW;
        public static float StallStripW => 2f * StallCutHalf;
        static void StallStripOf(LineModel.Layout lay, int k)
        {
            float m = lay.m[k], h = Mathf.Min(0.45f, Mathf.Min(m, lay.W - m) - 0.04f);
            for (int j = 0; j < lay.m.Length; j++) if (j != k) h = Mathf.Min(h, Mathf.Abs(lay.m[j] - m) - lay.half - 0.12f);
            stallHalf = h; stallPerM = 1f / lay.W; stallM = m * stallPerM;
        }

        /// <summary>A mapped lot's stall strip: across it the texture round the line, along it the road's own 12 m.</summary>
        static void StallStripUv(Bucket bk, List<Vector3> piece, Vector3 o)
        {
            Vector2 v = new Vector2(-stallAlong.y, stallAlong.x); float mid = 0f;
            foreach (var p in piece) mid += (p.x - stallFoot.x) * stallAlong.x + (p.z - stallFoot.y) * stallAlong.y;
            mid = Mathf.Round(mid / piece.Count / stallPitch) * stallPitch;
            foreach (var p in piece)
            {
                float a = (p.x - stallFoot.x) * stallAlong.x + (p.z - stallFoot.y) * stallAlong.y - mid;
                bk.v.Add(p);
                bk.uv.Add(new Vector2(stallM + a * stallPerM, ((p.x + o.x) * v.x + (p.z + o.z) * v.y) / 12f));
            }
        }

        /// <summary>One painted line, on the ground's own slope.</summary>
        static void Sb10Line(CityMap map, TileMeshes tm, Bucket bk, Vector2 p, Vector2 along, Vector2 side, float len, float u)
        {
            const int K = 4; Vector2 h = side * StallCutHalf; float uL = u, uR = u;
            if (StallWide) { uL = stallM - StallCutHalf * stallPerM; uR = stallM + StallCutHalf * stallPerM; }
            float y0 = Sb12D(map, p) + Sb10LiftM;
            for (int k = 1; k <= K; k++)
            {
                Vector2 p0 = p + along * (len * (k - 1) / K), p1 = p + along * (len * k / K);
                float y1 = Sb12D(map, p1) + Sb10LiftM;
                float t0 = StallWide ? Vector2.Dot(p0, along) / 12f : (p0.x + p0.y) / 12f, t1 = StallWide ? Vector2.Dot(p1, along) / 12f : (p1.x + p1.y) / 12f;
                bk.Up(L(p0 - h, y0, tm), L(p1 - h, y1, tm), L(p1 + h, y1, tm), L(p0 + h, y0, tm), new Vector2(uL, t0), new Vector2(uL, t1), new Vector2(uR, t1), new Vector2(uR, t0));
                y0 = y1;
            }
        }

        /// <summary>A car standing at p, its nose toward <paramref name="nose"/> (one in six backed in), on the ground's slope.</summary>
        static bool Sb10Park(CityMap map, TileMeshes tm, Vector2 p, Vector2 nose, int car = -1)
        {
            uint h = Sb4Hash(p, 1021u);
            Vector2 f = (h >> 4 & 15u) < 3u ? -nose : nose, r = new Vector2(f.y, -f.x);
            p += r * (((h >> 8 & 15u) / 15f - 0.5f) * 0.3f) + f * (((h >> 12 & 15u) / 15f - 0.5f) * 0.4f);
            float F = Sb12D(map, p + f * 1.35f, out bool d0), B = Sb12D(map, p - f * 1.35f, out bool d1), R = Sb12D(map, p + r * 0.78f, out bool d2), Lf = Sb12D(map, p - r * 0.78f, out bool d3);
            if (!(d0 && d1 && d2 && d3)) return false;
            float pitch = -Mathf.Atan((F - B) / 2.7f) * Mathf.Rad2Deg, roll = Mathf.Atan((R - Lf) / 1.56f) * Mathf.Rad2Deg;
            if (Mathf.Abs(pitch) > 7f || Mathf.Abs(roll) > 7f) return false;
            CityPropKit.ParkCar(tm.props, car >= 0 ? car + 12 * (int)(h >> 16 & 3u) : (int)(h >> 16 & 255u), L(p, 0.25f * (F + B + R + Lf), tm), CityPropKit.YawOf(f) + ((h >> 24 & 15u) / 15f - 0.5f) * 3f, pitch, roll);
            return true;
        }

        /// <summary>The parapet steps up over some of the shops (the street photos: one in four or so, a bay or two wide, nearly always one
        /// near an end): the wall's own masonry or paint, 12 cm proud, with a coping. A strip under three shops keeps its straight top.</summary>
        static void Sb10Parapets(TileMeshes tm, Vector2 a, Vector2 dir, float W, float y1, Vector2 n, int seed, float floor, Color32 panel, Color32 accent, Color32 brickT, bool brick)
        {
            int shops = Mathf.RoundToInt(W / CovBayM);
            if (shops < 3) return;
            float bw = W / shops; uint h = HouseHash(seed, shops, 1031u); int step = 4 + (int)(h % 3u);
            Color32 back = new Color32((byte)(panel.r * 0.8f), (byte)(panel.g * 0.8f), (byte)(panel.b * 0.8f), 0);
            for (int i = (int)((h >> 4) % 2u), k = 0; i < shops; i += step, k++)
            {
                int wide = shops > 6 && ((h >> (8 + k % 12)) & 1u) != 0u && i + 2 <= shops ? 2 : 1;
                float x0 = i * bw + 0.15f, x1 = (i + wide) * bw - 0.15f, up = y1 + 0.80f + 0.15f * ((h >> (20 + k % 8)) & 3u);
                Vector2 p = a + dir * x0, q = a + dir * x1, f = n * 0.12f, b = n * -0.40f; Vector3 N = new Vector3(n.x, 0f, n.y), D = new Vector3(dir.x, 0f, dir.y);
                float lo = y1 - 0.24f;
                if (brick)
                {
                    Bucket.Tint = brickT; bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
                    HmPlain(tm, HmNew, p + f, q + f, lo, up, n, floor, x0); HmPlain(tm, HmNew, p + b, p + f, lo, up, -dir, floor, 0f); HmPlain(tm, HmNew, q + f, q + b, lo, up, dir, floor, 0f);
                    Bucket.NoCollide = nc;
                }
                else
                {
                    Bucket.Tint = panel;
                    Sb2Trim(tm, L(p + f, lo, tm), L(q + f, lo, tm), L(q + f, up, tm), L(p + f, up, tm), N);
                    Sb2Trim(tm, L(p + b, lo, tm), L(p + f, lo, tm), L(p + f, up, tm), L(p + b, up, tm), -D);
                    Sb2Trim(tm, L(q + f, lo, tm), L(q + b, lo, tm), L(q + b, up, tm), L(q + f, up, tm), D);
                }
                Bucket.Tint = back;
                Sb2Trim(tm, L(q + b, lo, tm), L(p + b, lo, tm), L(p + b, up, tm), L(q + b, up, tm), -N);
                Bucket.Tint = accent; Vector2 e = dir * 0.05f;
                Sb2Board(tm, p + f - e, q + f + e, up - 0.18f, up + 0.03f, n, 0.07f, true, true);
                Sb2Trim(tm, L(p + b - e, up + 0.03f, tm), L(p + f - e, up + 0.03f, tm), L(q + f + e, up + 0.03f, tm), L(q + b + e, up + 0.03f, tm), Vector3.up);
                Sb10Steps++;
            }
        }
        public static int Sb10Steps;

        public static string Sb10LotCounts => $"strip fronts {Sb10Fronts}, stalls painted {Sb10StallCount}, cars in them {Sb10YardCars}, in mapped stalls {Sb10LotCars}, a line's strip {StallStripW:0.00} m, raised parapets {Sb10Steps}";
    }
}

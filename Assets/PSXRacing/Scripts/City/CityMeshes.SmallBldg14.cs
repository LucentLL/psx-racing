using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>PATIOS AND BALCONIES (SMALL BUILDINGS 22, 2026-12-23, letter p of PSX_CITY_SMALLBLDG3; agent BLDGCLT). A block of flats' wall toward a
    /// street was two rows of windows and nothing else (Farm Pond Lane). Between the two windows of every second pair of bays there is now a
    /// sliding glass door on a concrete slab, and over it a balcony with its own; in a narrow recess of the front the stairs' door under a small roof.
    /// The rules: only walls toward a street; nothing on a street, a walk, a driveway, a car park or before a neighbour's wall (the place is left out);
    /// slab and deck are solids; the slab goes down into the ground on a slope, gets a rail where it stands high, and is left out where the lawn would
    /// bury the door. The glass is the house sheet's own sash, so a door is lit at night as the windows beside it are, each by its own number.</summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg3Patio = Sb3Letter('p');
        public static int PtDoors, PtSlabs, PtDecks, PtEntrances, PtNoRoom, PtBuried;
        public static string PtCounts => $"patios {PtSlabs} balconies {PtDecks} glass doors {PtDoors} stair doors in a recess {PtEntrances}; left out: {PtNoRoom} for room, {PtBuried} for the slope";
        /// <summary>For the tools: when set, every patio's outer corners (world, the slab's top) and in w how far the slab stands over the ground.</summary>
        public static List<Vector4> PtKeep;
        const float PtSlabOut = 1.9f, PtDeckOut = 1.5f;
        static bool ptIn;

        /// <summary>The wall itself, then what hangs on it. False: not a flats' wall toward a street (HouseWall goes on).</summary>
        static bool PatioWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n)
        {
            if (!SmallBldg3Patio || ptIn || flatNow == null || houseUnitInner || !houseUnitRow || !Sb2Here || hwMap == null || float.IsNaN(houseFloorY)) return false;
            float W = Vector2.Distance(a, c), F = houseFloorY;
            if (W < 1.9f || W >= LgWalkMinM) return false;   // (a longer wall: LgFlatWall's stairs and stacks)
            int st = FlatsStoreys(flatNow.h); float pitch = Mathf.Min((y1 - F) / Mathf.Max(1, st), 3.4f);
            if (pitch < 2.35f) return false;
            Vector2 dir = (c - a) / W, mid = (a + c) * 0.5f;
            if (!PtStreet(mid, n)) return false;
            var tint = Bucket.Tint;
            ptIn = true;
            try { HouseWall(tm, a, c, y0, y1, n); } finally { ptIn = false; }
            Bucket.Tint = tint;
            if (W < 4.2f)
            {
                if (InPoly(flatNow.pts, a - dir * 0.35f + n * 0.7f) && InPoly(flatNow.pts, c + dir * 0.35f + n * 0.7f) && PtClear(mid, n, dir, 1.3f, Mathf.Min(0.8f, W * 0.4f), false)) PtEntrance(tm, mid, n, dir, W, y0, F, y1);
            }
            else if (W < UnitMinWallM) { if (Mathf.RoundToInt(W / HouseBayM) == 2) PtStack(tm, mid, n, dir, F, pitch, st, W); }
            else
            {
                int nu = Mathf.Max(2, Mathf.RoundToInt(W / UnitM)); float wu = W / nu;   // (HouseUnitWall's units; every second one may stand half a metre forward)
                for (int k = 0; k < nu; k += 2) PtStack(tm, a + dir * ((k + 0.5f) * wu), n, dir, F, pitch, st, wu);
            }
            Bucket.Tint = tint;
            return true;
        }

        static bool PtStreet(Vector2 mid, Vector2 n)
        {
            if (Sb5StreetBefore(mid, n)) return true;
            if (!hwMap.NearestRoadPoint(mid, 45f, true, out int ei, out float s, out _)) return false;
            return Vector2.Dot((hwMap.edges[ei].PointAt(s) - mid).normalized, n) > 0.6f;
        }

        /// <summary>Room for something <paramref name="out_"/> m deep and 2 x <paramref name="hw"/> wide before the wall?</summary>
        static bool PtClear(Vector2 m, Vector2 n, Vector2 dir, float out_, float hw, bool walls)
        {
            for (int i = -1; i <= 1; i++)
                for (int j = 1; j <= 2; j++)
                {
                    Vector2 p = m + dir * (hw * i) + n * (out_ * 0.5f * j);
                    if (Sb4OnStreet(hwMap, p, 0.35f) || OnDriveway(p, 0.3f) || Sb4OnAsphalt(hwMap, p, 0.3f)) return false;
                }
            return !walls || hwMap.FootprintClear(m + n * (out_ + 1.1f), 0.9f) && hwMap.FootprintClear(m + n * out_ + dir * hw, 0.6f) && hwMap.FootprintClear(m + n * out_ - dir * hw, 0.6f);
        }

        static void PtStack(TileMeshes tm, Vector2 m, Vector2 n, Vector2 dir, float F, float pitch, int st, float wu)
        {
            // the door fits between the unit's two windows (each three eighths of its bay wide)
            float dw = Mathf.Min(1.83f, 0.3125f * wu - 0.40f), hw = Mathf.Min(1.5f, wu * 0.5f - 0.3f);
            if (dw < 1.15f) return;
            if (!PtClear(m, n, dir, PtSlabOut, hw, true)) { PtNoRoom++; return; }
            var keep = Bucket.Tint; var white = Sb2White;
            bool solid = (LrHash(flatNow.flatsAt, 61) & 1u) == 0u;   // (one complex: boarded guards, the next: rails)
            float lo = float.MaxValue, hi = float.MinValue, front = float.MaxValue;
            for (int i = -2; i <= 2; i++)
                for (int j = 0; j <= 2; j++)
                {
                    Vector2 p = m + dir * (hw * 0.5f * i) + n * (PtSlabOut * 0.5f * j); float g = LatticeY(hwMap, p.x, p.y);
                    lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g); if (j == 2) front = Mathf.Min(front, g);
                }
            // (the lawn may climb a hand's breadth over the floor before the wall: the slab goes over it and the door stands on the slab, as long as it fits under the deck)
            float foot = Mathf.Max(F, hi + 0.04f), top = foot - 0.03f, posts = lo - 0.2f;
            if (foot > F + 0.45f || (st > 1 && foot + 2.17f > F + pitch - 0.25f) || top - lo > 1.5f) PtBuried++;
            else
            {
                Bucket.Tint = new Color32(134, 131, 124, 0);
                Sb2Board(tm, m - dir * hw, m + dir * hw, lo - 0.3f, top, n, PtSlabOut, true, false);
                PtGlassDoor(tm, m, n, dir, foot, dw);
                posts = top; PtSlabs++;
                float drop = top - front;
                if (drop > 0.55f) PtGuard(tm, m, n, dir, hw, PtSlabOut, top, false);
                else if (drop > 0.24f && PtClear(m, n, dir, PtSlabOut + 0.4f, 0.7f, false))
                {
                    Bucket.Tint = new Color32(128, 125, 118, 0); Vector2 q = m + n * PtSlabOut;
                    Sb2Board(tm, q - dir * 0.7f, q + dir * 0.7f, lo - 0.3f, top - drop * 0.5f, n, 0.34f, true, false);
                }
                if (PtKeep != null) for (int i = -1; i <= 1; i += 2) { Vector2 p = m + dir * (hw * i) + n * PtSlabOut; PtKeep.Add(new Vector4(p.x, top, p.y, top - lo)); }
            }
            for (int j = 1; j < st; j++)
            {
                float f = F + j * pitch;
                PtGlassDoor(tm, m, n, dir, f, dw);
                Bucket.Tint = white;
                Sb2Board(tm, m - dir * hw, m + dir * hw, f - 0.24f, f - 0.02f, n, PtDeckOut, true, true);
                PtGuard(tm, m, n, dir, hw, PtDeckOut, f - 0.02f, solid);
                PtDecks++;
            }
            if (st > 1)
            {
                Bucket.Tint = white; float pt = F + (st - 1) * pitch - 0.22f;
                for (int s = -1; s <= 1; s += 2) { Vector2 p = m + dir * (s * (hw - 0.08f)) + n * (PtDeckOut - 0.18f); Sb2Board(tm, p - dir * 0.07f, p + dir * 0.07f, posts, pt, n, 0.14f, false, false); }
            }
            Bucket.Tint = keep;
        }

        /// <summary>The guard round a deck: boarded (6 cm thick), or the porches' rail.</summary>
        static void PtGuard(TileMeshes tm, Vector2 m, Vector2 n, Vector2 dir, float hw, float D, float y, bool solid)
        {
            Bucket.Tint = Sb2White;
            if (!solid && Sb4Has(CityPropKit.PorchRail))
            {
                CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(m + n * (D - 0.07f), y, tm), n, 2f * hw - 0.1f, 0, true);
                for (int s = -1; s <= 1; s += 2) CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(m + dir * (s * (hw - 0.06f)) + n * (D * 0.5f - 0.03f), y, tm), dir * s, D - 0.14f, 0, true);
                Sb4Rails += 3; return;
            }
            float r0 = solid ? y + 0.06f : y + 0.90f, r1 = y + 1.02f;
            Vector2 l = m - dir * hw, r = m + dir * hw, o = n * (D - 0.06f);
            Sb2Board(tm, l + o, r + o, r0, r1, n, 0.06f, true, true);
            Sb2Board(tm, l, l + dir * 0.06f, r0, r1, n, D - 0.06f, true, true); Sb2Board(tm, r - dir * 0.06f, r, r0, r1, n, D - 0.06f, true, true);
            Sb2Trim(tm, L(l + o, r0, tm), L(r + o, r0, tm), L(r + o, r1, tm), L(l + o, r1, tm), new Vector3(-n.x, 0f, -n.y));   // (its inner face: seen over the side)
        }

        /// <summary>A sliding door of two leaves in a white frame: each leaf the lower pane of the sheet's plain sash (one in three doors: a leaf with its
        /// blind half down, the upper pane), 1.5 cm one behind the other; its number for the night is its own.</summary>
        static void PtGlassDoor(TileMeshes tm, Vector2 m, Vector2 n, Vector2 dir, float foot, float w)
        {
            const float H = 2.05f, cw = 0.09f; float hw = w * 0.5f; Vector3 N = new Vector3(n.x, 0f, n.y);
            var keep = Bucket.Tint; float key = Sb5Key(m, foot), u0 = Sb2CellU0(Sb2Sash11) + key, u1 = Sb2CellU1(Sb2Sash11) + key;
            uint h = Sb4Hash(m, 401u + (uint)Mathf.Max(0, Mathf.RoundToInt(foot + 500f)));
            Bucket.Tint = Sb2Sash;
            for (int k = 0; k < 2; k++)
            {
                bool blind = (h % 3u) == 0u && k == (int)((h >> 8) & 1u);
                float v0 = blind ? 0.2090f : 0.0085f, v1 = blind ? 0.4085f : 0.2130f, z = k == 0 ? 0.040f : 0.055f;
                Vector2 p = m + dir * (k == 0 ? -hw : 0f) + n * z, q = m + dir * (k == 0 ? 0.03f : hw) + n * z;
                Sb2Face(Sb2B, L(p, foot, tm), L(q, foot, tm), L(q, foot + H, tm), L(p, foot + H, tm), N, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
            }
            Bucket.Tint = Sb2White;
            Sb2Board(tm, m - dir * (hw + cw), m - dir * hw, foot, foot + H, n, 0.10f, false, false);
            Sb2Board(tm, m + dir * hw, m + dir * (hw + cw), foot, foot + H, n, 0.10f, false, false);
            Sb2Board(tm, m - dir * (hw + cw), m + dir * (hw + cw), foot + H, foot + H + 0.12f, n, 0.11f, true, true);
            PtDoors++; Bucket.Tint = keep;
        }

        /// <summary>The stairs' way in, in a recess of the front: a panelled door with its steps, a small roof across the recess and a lamp under it.</summary>
        static void PtEntrance(TileMeshes tm, Vector2 m, Vector2 n, Vector2 dir, float W, float y0, float F, float y1)
        {
            if (y1 - F < 2.7f) return;
            int before = Sb2Doors;
            HouseDoorAt(tm, m, n, dir, y0, F, y1);
            if (Sb2Doors == before) { PtBuried++; return; }
            var keep = Bucket.Tint; Bucket.Tint = Sb2White; float cy = F + 2.42f, half = W * 0.5f - 0.03f;
            Sb2Board(tm, m - dir * half, m + dir * half, cy, cy + 0.16f, n, 0.85f, true, true);
            Bucket.Tint = keep;
            var hd = L(m + n * 0.45f, cy - 0.04f, tm);
            tm.lamps.Add(new Lamp { foot = new Vector3(hd.x, F, hd.z), head = hd, height = cy - 0.04f - F, kind = LampDeck, breakaway = true });
            PtEntrances++;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// ROOM TO LEAVE IN (12-25, part of LAB row "launchrevs"). The grid has stood two abreast in rows of 6.5 m, two meters
    /// from bumper to bumper. With the pedals live a player who leaves well is on the car ahead inside a second (measured:
    /// 4 m/s into the Viper). The front row stands five meters further on, its noses 1.7 m short of the line, and the rows
    /// are 8.5 m: four meters of air. Measured on the road itself, along each car's own lane, never in waypoints: they are
    /// 4 m apart by name and 3.7 on Mount Mitchell's bend, and an inside lane is shorter still. The last row is one meter
    /// further back than before. Where the road ends too soon for that (NC 226A, 32 m) the rows give up up to 0.4 m each,
    /// then the front row moves up to 0.8 m nearer to its line (<see cref="Tight"/>).
    ///
    /// Every car keeps its place, its side and its seat on the road and only moves along it, once, before anything steps.
    /// For the standing grid of three cars or more. Not for a drag strip, a duel side by side, a rolling start, a delivery; a
    /// city race finds the room itself, clear of junctions and crosswalks (RoadSide.PlanGrid). A deck run from the street
    /// stands single file: wide rows where that street has the room (<see cref="StreetRoom"/>), else the old rows, as on every roof.
    /// Whatever the venue, a start is won by the revs only where nobody stands closer behind another than these rows
    /// (<see cref="Room"/>); on any other grid everybody leaves alike (LaunchGrid.Even).
    /// </summary>
    public static class LaunchRows
    {
        public const float FrontM = 4f, RowM = 8.5f;
        const float OldFrontM = 9f, OldRowM = 6.5f;   // the grid as laid: the builder, StageReversedGrid, CityMode
        const float HalfCarM = 2.9f;                  // half of the longest car, and a little

        public static bool Wide => LaunchGrid.Enabled && RaceHandoff.RollingStartKmh <= 0f && !RaceHandoff.Delivery &&
                                   !RaceHandoff.TitleScreen && !RaceHandoff.Solo && !Duel;
        static bool Duel => !string.IsNullOrEmpty(RaceHandoff.OpponentSpecIds) && RaceHandoff.OpponentSpecIds.Trim(';').IndexOf(';') < 0;

        /// <summary>The decks (TrackDef.deckWay) whose street is clear for the 32 m behind the line: no junction, no crosswalk, no
        /// mouth of a driveway or a lot. Measured on the map, all five (LifeSimSelfTest.RunLaunchCity, 12-25): West 1st Street has it.
        /// Not South Tryon's (the fourth car stands on a crosswalk), nor nine levels' (round a corner), nor the university's two
        /// (junctions).</summary>
        static readonly uint[] StreetRoom = { 255159816u };
        public static bool HasStreetRoom(TrackCatalog.TrackDef venue) => venue != null && venue.IsDeckRun && System.Array.IndexOf(StreetRoom, venue.deckWay) >= 0;

        /// <summary>A venue whose grid stays in the old rows, and so everybody leaves alike: a deck's roof (rows of 5.6 m, a wall behind
        /// them) and a deck's street without the room.</summary>
        public static bool OldRows(TrackCatalog.TrackDef venue) =>
            venue != null && venue.IsDeckRun && (venue.deckLeg == City.DeckRun.Down || !HasStreetRoom(venue));

        /// <summary>Does everybody on this grid have a wide row to the next car in his own lane? Measured along the heading halfway between
        /// the two: on a bend the car ahead in the same lane stands neither straight ahead nor on his own line, but exactly there.</summary>
        public static bool Room(List<(Vector3 pos, Vector3 fwd)> grid, out float least)
        {
            least = float.MaxValue;
            foreach (var a in grid)
                foreach (var b in grid)
                {
                    Vector3 o = b.pos - a.pos; o.y = 0f;
                    Vector3 way = Between(a.fwd, b.fwd);
                    float ahead = Vector3.Dot(o, way);
                    if (ahead > 1f && Mathf.Abs(Vector3.Dot(o, Vector3.Cross(Vector3.up, way))) < 1.6f) least = Mathf.Min(least, ahead);
                }
            return least > RowM - 0.7f;
        }

        static Vector3 Between(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            Vector3 way = a.normalized + b.normalized;
            return way.sqrMagnitude > 0.01f ? way.normalized : a.normalized;
        }

        /// <summary>What a grid tries, one after the other, until the road is long enough: the front row's meters behind the line and
        /// the row. The last pair still has air to what <see cref="Room"/> asks for.</summary>
        static readonly (float front, float row)[] Tight = { (FrontM, RowM), (FrontM, 8.3f), (FrontM, 8.1f), (3.6f, 8.1f), (3.2f, 8.1f) };

        /// <summary>The field of a race just laid out: the rivals in list order, the player last. All of the grid or none.
        /// Returns the cars moved.</summary>
        public static int Spread(TrackPath path, TrackCatalog.TrackDef venue, List<CarController> rivals, CarController player)
        {
            if (!Wide || path == null || path.drag || path.Count < 20 || venue == null || (venue.IsCityRace && !venue.IsDeckRun) || OldRows(venue)) return 0;
            var field = new List<CarController>();
            if (rivals != null) foreach (var c in rivals) if (c != null && c.gameObject.activeSelf) field.Add(c);
            if (player != null) field.Add(player);
            var poses = Poses(path, field.ConvertAll(c => c.transform.position), venue.IsDeckRun, out string why);
            if (poses == null) { Debug.Log("[LaunchRows] the grid stays as laid: " + why); return 0; }
            for (int slot = 0; slot < field.Count; slot++)
            {
                field[slot].TeleportTo(poses[slot].pos, poses[slot].rot);
                field[slot].GetComponent<AIDriver>()?.ReseedPath();
            }
            Debug.Log("[LaunchRows] " + field.Count + " cars in wide rows");
            return field.Count;
        }

        /// <summary>Where the cars of a grid as laid (slot by slot) stand in the wider rows; null, with the reason, where they
        /// are not that grid or the road behind the line is too short. <paramref name="single"/>: a deck run's single file.</summary>
        public static List<(Vector3 pos, Quaternion rot)> Poses(TrackPath path, List<Vector3> laid, bool single, out string why)
        {
            why = null;
            if (laid.Count < 3 || laid.Count > RaceField.MaxCars) { why = laid.Count + " cars"; return null; }
            int abreast = single ? 1 : 2;
            for (int slot = abreast; slot < laid.Count; slot++)
            {
                float gap = Vector3.Distance(laid[slot], laid[slot - abreast]);
                if (Mathf.Abs(gap - OldRowM) > 1.2f) { why = "slot " + slot + " stands " + gap.ToString("0.0") + " m behind the one ahead"; return null; }
            }
            int rows = (laid.Count - 1) / abreast + 1;
            float[] lat = new float[laid.Count], lift = new float[laid.Count];
            float line = 0f;
            for (int slot = 0; slot < laid.Count; slot++)
            {
                float at = Along(path, laid[slot], single);
                Frame(path, at, out Vector3 c0, out Vector3 f0);
                lat[slot] = Vector3.Dot(laid[slot] - c0, Vector3.Cross(Vector3.up, f0));
                lift[slot] = laid[slot].y - c0.y - path.CrossSlopeRight(Mathf.RoundToInt(at), lat[slot]) * lat[slot];
                if (slot == 0) line = at + OldFrontM / path.spacing;   // the grid as laid counts in waypoints
            }
            foreach (var (front, row) in Tight)
            {
                why = null;
                var places = new float[rows];
                places[0] = Back(path, line, front);
                for (int r = 1; r < rows && why == null; r++)
                    if (!Behind(path, places[r - 1], lat, r, abreast, row, out places[r])) why = "the road ends behind row " + r;
                if (why != null || path.HasEnds && (RoadBehind(path, places[rows - 1]) < HalfCarM || places[0] > path.Count - 2)) { why = "the road is too short behind the line"; continue; }

                var poses = new List<(Vector3 pos, Quaternion rot)>(laid.Count);
                for (int slot = 0; slot < laid.Count; slot++)
                {
                    float to = places[slot / abreast];
                    Frame(path, to, out Vector3 c1, out Vector3 f1);
                    Vector3 pos = c1 + Vector3.Cross(Vector3.up, f1) * lat[slot] + Vector3.up * lift[slot];
                    Quaternion rot = Quaternion.LookRotation(f1, Vector3.up);
                    RaceHandoffApplier.SeatOnBank(path, Mathf.RoundToInt(to), lat[slot], ref pos, ref rot);
                    // a circuit counts its first lap from the last waypoints: the front row must still stand before the line
                    if (!path.HasEnds && path.NearestIndex(pos) < path.Count - 12) { why = "slot " + slot + " would stand over the line"; return null; }
                    poses.Add((pos, rot));
                }
                if (Room(poses.ConvertAll(p => (p.pos, p.rot * Vector3.forward)), out float least)) return poses;
                why = "somebody would still have only " + least.ToString("0.0") + " m";
                return null;
            }
            return null;
        }

        /// <summary>The place whose cars all have <paramref name="row"/> meters to the car ahead in their own lane, as
        /// <see cref="Room"/> measures it. The row stays abreast: the shorter lane decides.</summary>
        static bool Behind(TrackPath path, float ahead, float[] lat, int r, int abreast, float row, out float place)
        {
            Frame(path, ahead, out Vector3 ca, out Vector3 fa);
            Vector3 ra = Vector3.Cross(Vector3.up, fa);
            float Gap(float at)
            {
                Frame(path, at, out Vector3 c, out Vector3 f);
                Vector3 side = Vector3.Cross(Vector3.up, f);
                float least = float.MaxValue;
                for (int slot = r * abreast; slot < lat.Length && slot < (r + 1) * abreast; slot++)
                    least = Mathf.Min(least, Vector3.Dot(ca + ra * lat[slot - abreast] - c - side * lat[slot], Between(f, fa)));
                return least;
            }
            float near = ahead, far = ahead;
            place = ahead;
            for (int i = 0; i < 100 && Gap(far) < row; i++)
            {
                if (path.HasEnds && far <= 0f) return false;
                near = far; far -= 0.25f;
                if (path.HasEnds) far = Mathf.Max(far, 0f);
            }
            if (Gap(far) < row) return false;
            for (int i = 0; i < 12; i++) { float mid = 0.5f * (near + far); if (Gap(mid) < row) near = mid; else far = mid; }
            place = far;
            return true;
        }

        /// <summary>The place so many meters back along the road.</summary>
        static float Back(TrackPath path, float from, float meters)
        {
            Vector3 last = At(path, from);
            for (float at = from; ;)
            {
                float next = Mathf.Ceil(at) - 1f;
                Vector3 p = At(path, next);
                float step = Flat(p - last);
                if (step >= meters || path.HasEnds && next <= 0f || from - next > 50f) return Mathf.Lerp(at, next, Mathf.Clamp01(meters / Mathf.Max(step, 0.01f)));
                meters -= step; last = p; at = next;
            }
        }

        /// <summary>Meters of road behind a place on a route with ends.</summary>
        static float RoadBehind(TrackPath path, float at)
        {
            if (at > 30f) return float.MaxValue;
            float m = 0f;
            for (int i = 0; i < at; i++) m += Flat(At(path, Mathf.Min(at, i + 1f)) - path.GetPoint(i));
            return m;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static Vector3 At(TrackPath path, float at) { int i = Mathf.FloorToInt(at); return Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), at - i); }

        /// <summary>The place along the path under a car, in waypoints (between two of them).</summary>
        static float Along(TrackPath path, Vector3 p, bool atTheStart)
        {
            // (a deck run comes back past its own start, on some streets in the same lane: only the first stations)
            int i = atTheStart ? path.NearestIndex(p, 10, 14) : path.NearestIndex(p);
            Vector3 t = path.GetTangent(i); t.y = 0f;
            Vector3 d = p - path.GetPoint(i); d.y = 0f;
            float m = Vector3.Dot(d, t.normalized), step = Flat(m < 0f ? path.GetPoint(i) - path.GetPoint(i - 1) : path.GetPoint(i + 1) - path.GetPoint(i));
            return i + Mathf.Clamp(m / Mathf.Max(step, 0.5f), -1f, 1f);
        }

        /// <summary>The middle of the road there and the way it runs, turning steadily from waypoint to waypoint (they are up to 12 degrees
        /// apart at Little Switzerland's start).</summary>
        static void Frame(TrackPath path, float at, out Vector3 centre, out Vector3 fwd)
        {
            int i = Mathf.FloorToInt(at);
            Vector3 a = path.GetPoint(i), b = path.GetPoint(i + 1);
            centre = Vector3.Lerp(a, b, at - i);
            Vector3 f0 = b - path.GetPoint(i - 1), f1 = path.GetPoint(i + 2) - a;
            f0.y = 0f; f1.y = 0f;
            fwd = Vector3.Lerp(f0.normalized, f1.normalized, at - i);
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        }
    }
}

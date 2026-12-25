using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// ROOM TO LEAVE IN (12-25, part of LAB row "launchrevs"). The grid has stood two abreast in rows of 6.5 m, two meters
    /// from bumper to bumper. With the pedals live a player who leaves well is on the car ahead inside a second (measured:
    /// 4 m/s into the Viper). The front row stands five meters further on, its noses 1.7 m short of the line, and the rows
    /// are 8.5 m: four meters of air. The last row is one meter further back than before, so the grid still fits the
    /// shortest road any start has behind its line (SwissNC226A, 33.3 m; the last tail stands at about 31.8).
    ///
    /// Every car keeps its place, its side and its seat on the road and only moves along it, once, before anything steps.
    /// For the standing grid of three cars or more. Not for a drag strip, a deck, a duel side by side, a rolling start, a
    /// delivery; a city race finds the room itself, clear of junctions and crosswalks (RoadSide.PlanGrid).
    /// </summary>
    public static class LaunchRows
    {
        public const float FrontM = 4f, RowM = 8.5f;
        const float OldFrontM = 9f, OldRowM = 6.5f;   // the grid as laid: the builder, StageReversedGrid, CityMode
        const float HalfCarM = 3f;                    // half of the longest car, and a little

        public static bool Wide => LaunchGrid.Enabled && RaceHandoff.RollingStartKmh <= 0f && !RaceHandoff.Delivery &&
                                   !RaceHandoff.TitleScreen && !RaceHandoff.Solo && !Duel;
        static bool Duel => !string.IsNullOrEmpty(RaceHandoff.OpponentSpecIds) && RaceHandoff.OpponentSpecIds.Trim(';').IndexOf(';') < 0;

        /// <summary>Meters a car of this row moves on (minus: back).</summary>
        public static float Shift(int row) => OldFrontM + row * OldRowM - (FrontM + row * RowM);

        /// <summary>The field of a race just laid out: the rivals in list order, the player last. All of the grid or none.
        /// Returns the cars moved.</summary>
        public static int Spread(TrackPath path, TrackCatalog.TrackDef venue, List<CarController> rivals, CarController player)
        {
            if (!Wide || path == null || path.drag || path.Count < 20 || venue == null || venue.IsCityRace || venue.IsDeckRun) return 0;
            var field = new List<CarController>();
            if (rivals != null) foreach (var c in rivals) if (c != null && c.gameObject.activeSelf) field.Add(c);
            if (player != null) field.Add(player);
            var poses = Poses(path, field.ConvertAll(c => c.transform.position), out string why);
            if (poses == null) { Debug.Log("[LaunchRows] the grid stays as laid: " + why); return 0; }
            for (int slot = 0; slot < field.Count; slot++)
            {
                field[slot].TeleportTo(poses[slot].pos, poses[slot].rot);
                field[slot].GetComponent<AIDriver>()?.ReseedPath();
            }
            Debug.Log("[LaunchRows] " + field.Count + " cars, rows " + RowM.ToString("0.0") + " m, the front row " + FrontM.ToString("0") + " m behind the line");
            return field.Count;
        }

        /// <summary>Where the cars of a grid as laid (slot by slot) stand in the wider rows; null, with the reason, where they
        /// are not that grid or the road behind the line is too short.</summary>
        public static List<(Vector3 pos, Quaternion rot)> Poses(TrackPath path, List<Vector3> laid, out string why)
        {
            why = null;
            if (laid.Count < 3 || laid.Count > RaceField.MaxCars) { why = laid.Count + " cars"; return null; }
            for (int slot = 2; slot < laid.Count; slot++)
            {
                float gap = Vector3.Distance(laid[slot], laid[slot - 2]);
                if (Mathf.Abs(gap - OldRowM) > 1.2f) { why = "slot " + slot + " stands " + gap.ToString("0.0") + " m behind the one ahead"; return null; }
            }
            var poses = new List<(Vector3, Quaternion)>(laid.Count);
            for (int slot = 0; slot < laid.Count; slot++)
            {
                float at = Along(path, laid[slot]);
                Frame(path, at, out Vector3 c0, out Vector3 f0);
                Vector3 r0 = Vector3.Cross(Vector3.up, f0);
                float lat = Vector3.Dot(laid[slot] - c0, r0);
                float lift = laid[slot].y - c0.y - path.CrossSlopeRight(Mathf.RoundToInt(at), lat) * lat;

                float to = at + Shift(RaceField.Row(slot)) / path.spacing;
                if (path.HasEnds && (to * path.spacing < HalfCarM || to > path.Count - 2)) { why = "the road ends behind slot " + slot; return null; }
                Frame(path, to, out Vector3 c1, out Vector3 f1);
                Vector3 pos = c1 + Vector3.Cross(Vector3.up, f1) * lat + Vector3.up * lift;
                Quaternion rot = Quaternion.LookRotation(f1, Vector3.up);
                RaceHandoffApplier.SeatOnBank(path, Mathf.RoundToInt(to), lat, ref pos, ref rot);
                // a circuit counts its first lap from the last waypoints: the front row must still stand before the line
                if (!path.HasEnds && path.NearestIndex(pos) < path.Count - 12) { why = "slot " + slot + " would stand over the line"; return null; }
                poses.Add((pos, rot));
            }
            return poses;
        }

        /// <summary>The place along the path under a car, in waypoints (between two of them).</summary>
        static float Along(TrackPath path, Vector3 p)
        {
            int i = path.NearestIndex(p);
            Vector3 t = path.GetTangent(i); t.y = 0f;
            Vector3 d = p - path.GetPoint(i); d.y = 0f;
            return i + Mathf.Clamp(Vector3.Dot(d, t.normalized) / Mathf.Max(path.spacing, 0.5f), -1f, 1f);
        }

        static void Frame(TrackPath path, float at, out Vector3 centre, out Vector3 fwd)
        {
            int i = Mathf.FloorToInt(at);
            Vector3 a = path.GetPoint(i), b = path.GetPoint(i + 1);
            centre = Vector3.Lerp(a, b, at - i);
            fwd = b - a; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        }
    }
}

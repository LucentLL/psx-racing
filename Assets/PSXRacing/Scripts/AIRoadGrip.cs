using System.Runtime.CompilerServices;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE GRIP OF THE ROAD UP AHEAD, WAYPOINT BY WAYPOINT (STARTSIDE 12-22; owner: "rivals wreck too often", three in 31 s
    /// on Blue Ridge in snow). The weather lies on the road in patches about 40 m long (RoadSurface.Patch: a crown that
    /// is dry, a low spot that keeps its snow), and bridge decks have a state of their own. The planner
    /// (AIDriver.PlanSpeed) took ONE grip for the whole look ahead: the road under the car, or a second in front of it
    /// (CarController.SurfaceGripAhead). On a dry patch it planned the bend 200 m on for a dry road and braked for it on
    /// dry-road brakes, and found the snow there. Every waypoint now has the road's own patch (the slipperiest across
    /// the lanes), read once per path, so a bend is planned on the grip it has and a dry one is not slowed for.
    /// PSX_AI_PATCHGRIP: 1 = this, 0 = the one grip, as before; not set = Default.
    /// </summary>
    public static class AIRoadGrip
    {
        /// <summary>The three rival rules of STARTSIDE (PSX_AI_PATCHGRIP here; PSX_AI_SIDE and PSX_AI_TRACTION in AIDriver)
        /// where nothing is set: OFF until the race table says otherwise, rule by rule (coordinator, 12-22).</summary>
        public const bool DefaultPatchGrip = false, DefaultSideBySide = false, DefaultTraction = false;
        internal static bool Switch(string name, bool dflt)
        {
            string s = System.Environment.GetEnvironmentVariable(name);
            return s == "1" || (s != "0" && dflt);
        }
        public static bool On = Switch("PSX_AI_PATCHGRIP", DefaultPatchGrip);

        /// <summary>Metres either side of the path the patch is read at as well.</summary>
        const float AcrossM = 3f;

        class Facts { public Vector3[] of; public float[] patch, field; public byte[] bridge; }
        static readonly ConditionalWeakTable<TrackPath, Facts> known = new ConditionalWeakTable<TrackPath, Facts>();

        /// <summary>Does the road differ from dry anywhere today (else there is nothing to read)?</summary>
        public static bool Matters(in WeatherNow w) => Any(w.road) || Any(w.bridge) || ShowersDriver.Wettest > 0.05f;
        static bool Any(in DeckState d) => d.water > 0.01f || d.slush > 0.01f || d.snow > 0.01f || d.frost || d.ice;

        /// <summary>The road's grip (1 = dry tarmac) at a waypoint. <paramref name="mask"/>: the layers a wheel stands on.</summary>
        public static float At(TrackPath path, int wi, in WeatherNow w, bool decksDiffer, int mask)
        {
            var f = known.GetValue(path, _ => new Facts());
            if (!ReferenceEquals(f.of, path.waypoints))
            {
                f.of = path.waypoints;
                f.patch = new float[path.Count]; f.field = new float[path.Count]; f.bridge = new byte[path.Count];
                for (int i = 0; i < f.patch.Length; i++) f.patch[i] = -1f;
            }
            float p = f.patch[wi];
            if (p < 0f)
            {
                Vector3 c = path.GetPoint(wi), r = Vector3.Cross(Vector3.up, path.GetTangent(wi)).normalized * AcrossM;
                p = Mathf.Max(RoadSurface.Patch(c.x, c.z), Mathf.Max(RoadSurface.Patch(c.x + r.x, c.z + r.z), RoadSurface.Patch(c.x - r.x, c.z - r.z)));
                f.patch[wi] = p;
                f.field[wi] = Mathf.Max(RoadSurface.Field(c.x, c.z), Mathf.Max(RoadSurface.Field(c.x + r.x, c.z + r.z), RoadSurface.Field(c.x - r.x, c.z - r.z)));
            }
            bool wetted = ShowersDriver.Active;
            float g = RoadSurface.OfDeck(wetted ? RoadSurface.Under(w.road, path.GetPoint(wi)) : w.road, p, f.field[wi], 0f).grip;
            if (decksDiffer)
            {
                if (f.bridge[wi] == 0)
                {
                    bool deck = Physics.Raycast(path.GetPoint(wi) + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, mask, QueryTriggerInteraction.Ignore)
                                && RoadSurface.IsBridge(hit.point, hit.normal, hit.collider, mask);
                    f.bridge[wi] = (byte)(deck ? 2 : 1);
                }
                if (f.bridge[wi] == 2) g = RoadSurface.OfDeck(wetted ? RoadSurface.Under(w.bridge, path.GetPoint(wi)) : w.bridge, p, f.field[wi], 0f).grip;
            }
            return g;
        }
    }
}

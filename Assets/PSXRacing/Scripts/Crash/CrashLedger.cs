using UnityEngine;

namespace PSXRacing
{
    /// <summary>DAMAGE-1224: the drive's ledger as the crush reader's book (CrashShape.Press): a crush opens or joins an
    /// incident of this ledger and raises its delta-V, so its band, its rows, their price and the saved file follow as
    /// they do for any hit.</summary>
    public sealed partial class DamageLedger
    {
        readonly CrashShape.Press press = new CrashShape.Press();
        /// <summary>Moves when a dent is made or grows (DamageLook reads the car again at once).</summary>
        public int ShapeVersion { get; private set; }
        /// <summary>Crushes between two things this drive.</summary>
        public int Crushes => press.Count;

        // ---- the rehearsal behind the loading screen (CrashWarm): a book of a box, with no car; it acts on nothing and saves nothing
        readonly bool stands;
        Transform Own => car != null ? car.transform : rb.transform;
        DamageLedger(Rigidbody box, Vector3 half)
        {
            rb = box; stands = true;
            rng = new System.Random(1);
            shell.half = half;
        }
        internal static DamageLedger ForRehearsal(Rigidbody box, Vector3 half) => new DamageLedger(box, half);

        public DamageModel.Shell BookShell => shell;
        public Transform BookFrame(out Vector3 centre)
        {
            var f = Frame(out centre);
            Hubs(f, centre);
            return f;
        }
        public float BookMass => rb != null ? Mathf.Max(1f, rb.mass) : DamageModel.TrafficKg;
        public Vector3 BookPlace => car != null ? car.transform.position : Vector3.zero;
        public bool BookUpright => car == null || Vector3.Dot(car.transform.up, Vector3.up) > 0.25f;
        public Incident BookOpen(int zone, int side, int corner, float now, bool narrow, bool glancing, string what, bool rub = false) =>
            car == null && !stands ? null : JoinOrOpen(DamageModel.KHit, zone, side, corner, now, narrow, glancing, what, rub);
        public void BookHit(Incident inc, float dv, float now) => GrowInc(inc, dv, 0f, now);
        public void BookShape() => ShapeVersion++;
    }
}

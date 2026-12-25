using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A TRAFFIC CAR DRIVEN OVER A DRAWN-UP ROAD PAST THE DISTANCES WHERE ITS RULES CHANGE (2026-12-25, traffic4; the owner:
    /// "traffic cars driving on two wheels, then the drop on four wheels as I approach").
    ///
    /// The roads are formulas, the car is TrafficStance itself, given what the two traffic systems give it; the player comes the
    /// other way from 420 m to alongside. After every step the drawn soles are held against the road's own height under them, near
    /// level and far, and the car's pose against the step before. No scene, no drawing: LifeSimSelfTest.TrafficStance.cs casts the
    /// rays on a real collider made from the formula, a plain C# program outside Unity on the formula itself (the notes of 12-25).
    /// </summary>
    public sealed class TrafficStanceDrive
    {
        public const float Step = 1f / 60f, Lat = 1.83f;
        public enum Road { Crown, CrownLaneChange, Bank, GradeBreak, Slant, Joint, Gutter, RampOver, Crest, CornerCut, Ledge, Turnabout }
        public static readonly string[] Names =
        {
            "crowned 2 %", "a lane change over the crown", "a bend banked 12 %", "a street's climb ends in a junction", "a junction met at a slant",
            "a bridge joint of 1.5 cm", "the right wheels in an 8 % gutter pan", "a ramp 1 m over the lane's edge", "a crest of 600 m radius",
            "a corner cut: the right wheels over the pavement's edge", "a street that steps up 45 cm, the grass still under it", "a turn on the spot at a street's end, on a slope of 6 %",
        };
        public readonly Road road;
        public TrafficStanceDrive(Road r) { road = r; }

        // ---- the road: along s from 0, across lat (+ right), height ------------
        public const float Length = 260f, HalfW = 6f, ArcFrom = 60f, ArcR = 110f, ArcLen = 120f;
        bool Bends => road == Road.Bank;
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public void Centre(float s, out float x, out float z, out float hx, out float hz)
        {
            if (!Bends || s < ArcFrom) { x = 0f; z = s; hx = 0f; hz = 1f; return; }
            float a = Mathf.Min(s - ArcFrom, ArcLen) / ArcR;
            hx = Mathf.Sin(a); hz = Mathf.Cos(a);
            x = ArcR * (1f - hz); z = ArcFrom + ArcR * hx;
            float on = s - ArcFrom - ArcLen;
            if (on > 0f) { x += hx * on; z += hz * on; }
        }
        void Inverse(float x, float z, out float s, out float lat)
        {
            s = z; lat = x;
            if (!Bends || z < ArcFrom) return;
            float dx = ArcR - x, dz = z - ArcFrom, a = Mathf.Atan2(dz, dx), end = ArcLen / ArcR;
            if (a <= end) { s = ArcFrom + a * ArcR; lat = ArcR - Mathf.Sqrt(dx * dx + dz * dz); return; }
            Centre(ArcFrom + ArcLen, out float x0, out float z0, out float hx, out float hz);
            s = ArcFrom + ArcLen + (x - x0) * hx + (z - z0) * hz; lat = (x - x0) * hz - (z - z0) * hx;
        }
        /// <summary>The road the car is on.</summary>
        public float Height(float s, float lat)
        {
            switch (road)
            {
                case Road.Crown: case Road.CrownLaneChange: return -0.02f * Mathf.Abs(lat);
                case Road.Bank:
                {
                    float on = Smooth((s - ArcFrom + 20f) / 30f) * (1f - Smooth((s - ArcFrom - ArcLen + 10f) / 30f));
                    return Mathf.Lerp(-0.02f * Mathf.Abs(lat), -0.12f * lat, on) + 0.04f * s;
                }
                case Road.GradeBreak: return Climb(s);
                case Road.Slant:
                {
                    // another street's crown, met at thirty degrees: 7 cm over eight metres, washed out at its gutters
                    float d = Mathf.Abs((s - 130f) * 0.5f + lat * 0.866f);
                    return 0.07f * (1f - Smooth(d / 4f)) - 0.02f * Mathf.Abs(lat) * Smooth((d - 2f) / 6f);
                }
                case Road.Joint: return 0.015f * (Mathf.Clamp01((s - 90f) * 2f) - Mathf.Clamp01((s - 170f) * 2f));
                case Road.Gutter: return lat > 2f ? -0.08f * (lat - 2f) : 0f;
                case Road.Crest: return -Mathf.Max(0f, Mathf.Abs(s - 130f) < 40f ? (s - 90f) * (s - 90f) / 1200f : s < 90f ? 0f : 80f * 80f / 1200f + (s - 170f) * 80f / 600f);
                case Road.CornerCut: return OffRoad(s, lat) && s < CutGrassTo ? CutGrass : 0f;
                case Road.Ledge: return LedgeUp * Mathf.Clamp01((s - LedgeS) * 2f);
                case Road.Turnabout: return 0.06f * s - 0.02f * Mathf.Abs(lat);
                default: return 0f;
            }
        }
        /// <summary>A step no wheel can follow: where it is and for three quarters of a second past it nothing is measured. After that the
        /// car is on the upper road, not on the ground it hides.</summary>
        public const float LedgeS = 110f, LedgeUp = 0.45f, LedgeBlindM = 10f;
        bool Blind(float s) => road == Road.Ledge && s > LedgeS - 8f && s < LedgeS + LedgeBlindM;
        /// <summary>The car faces the other way from here on, from one step to the next (the city's turn at a street's end has next to no
        /// length); the last metres before it the lane's line knows nothing of the slope.</summary>
        public const float AboutS = 130f, AboutFlatM = 15f;
        /// <summary>Where the right wheels leave the pavement: over grass drawn 1.5 cm lower as far as <see cref="CutGrassTo"/>, then over
        /// nothing at all (a bridge's edge). The lane's line passes over it all 16 cm up, as it does over the city's corners.</summary>
        public const float CutS0 = 90f, CutS1 = 170f, CutGrassTo = 130f, CutLat = 2f, CutGrass = -0.015f, CutLine = 0.16f;
        bool OffRoad(float s, float lat) => road == Road.CornerCut && s > CutS0 && s < CutS1 && lat > CutLat;
        /// <summary>8 % up to the junction, 1 % beyond, eased over four metres (the junction's own surface).</summary>
        static float Climb(float s)
        {
            float a = 124f, b = 128f;
            if (s < a) return 0.08f * s;
            float u = Mathf.Min(s, b) - a;
            return 0.08f * a + 0.08f * u - 0.07f * u * u / (2f * (b - a)) + (s > b ? 0.01f * (s - b) : 0f);
        }
        /// <summary>The other road, one metre up, whose edge reaches over this one's lane.</summary>
        public const float RampS0 = 90f, RampS1 = 140f, RampLat = 2.3f, RampUp = 1f;
        /// <summary>The whole ground stands this high (m), clear of whatever scene is open.</summary>
        public float up;

        /// <summary>The road as one mesh, a point every half metre, and the ramp over it where there is one.</summary>
        public Mesh Ground(bool ramp, bool grass = false)
        {
            float s0 = ramp ? RampS0 : grass ? road == Road.Ledge ? LedgeS : CutS0 : -20f, s1 = ramp ? RampS1 : grass && road != Road.Ledge ? CutGrassTo : Length + 20f, l0 = ramp ? RampLat : grass && road != Road.Ledge ? CutLat : -HalfW;
            int ns = Mathf.RoundToInt((s1 - s0) * 2f), nl = ramp ? 1 : Mathf.RoundToInt((HalfW - l0) * 2f);
            var v = new Vector3[(ns + 1) * (nl + 1)]; var t = new int[ns * nl * 6]; int q = 0;
            for (int i = 0; i <= ns; i++)
                for (int j = 0; j <= nl; j++)
                {
                    float s = s0 + i * 0.5f, lat = Mathf.Lerp(l0, HalfW, (float)j / nl);
                    Centre(s, out float x, out float z, out float hx, out float hz);
                    v[i * (nl + 1) + j] = new Vector3(x + hz * lat, up + (ramp ? RampUp : grass ? road == Road.Ledge ? 0f : CutGrass : road == Road.CornerCut ? 0f : Height(s, lat)), z - hx * lat);
                    if (i == ns || j == nl || !grass && OffRoad(s + 0.25f, lat + 0.25f)) continue;
                    int k = i * (nl + 1) + j;
                    t[q++] = k; t[q++] = k + nl + 1; t[q++] = k + 1; t[q++] = k + 1; t[q++] = k + nl + 1; t[q++] = k + nl + 2;
                }
            System.Array.Resize(ref t, q);
            var m = new Mesh { name = "StanceRoad", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.vertices = v; m.triangles = t; m.RecalculateBounds();
            return m;
        }

        public float HeightAt(float x, float z) { Inverse(x, z, out float s, out float lat); return up + Height(s, lat); }
        /// <summary>The topmost road under a point (m), for a caster without colliders.</summary>
        public bool Cast(Vector3 from, float reach, bool grass, out float y)
        {
            Inverse(from.x, from.z, out float s, out float lat);
            y = 0f;
            if (grass && road == Road.Ledge) { y = up; return s > LedgeS && y <= from.y && from.y - y <= reach; }
            if (OffRoad(s, lat) != grass || grass && s >= CutGrassTo) return false;
            if (s < -20f || s > Length + 20f || Mathf.Abs(lat) > HalfW) return false;
            if (road == Road.RampOver && s > RampS0 && s < RampS1 && lat > RampLat && up + RampUp <= from.y) { y = up + RampUp; return from.y - y <= reach; }
            y = up + Height(s, lat);
            return y <= from.y && from.y - y <= reach;
        }

        /// <summary>What the traffic system hands TrafficStance at s: the lane's own line, which knows no crown and no bank, and runs
        /// straight from the street's end to the next one's through a junction (CityTraffic's turn).</summary>
        void Line(float s, out float y, out float grade)
        {
            grade = 0f; y = 0f;
            if (road == Road.Bank) { y = 0.04f * s; grade = 0.04f; }
            else if (road == Road.CornerCut)
            {
                // it rises off the road on the way in and stays up: the turn's straight line
                y = CutLine * Smooth((s - 60f) / 25f); grade = CutLine * (Smooth((s - 58.5f) / 25f) - Smooth((s - 61.5f) / 25f)) / 3f;
            }
            else if (road == Road.Turnabout) { y = 0.06f * s; grade = s > AboutS - AboutFlatM && s < AboutS ? 0f : 0.06f; }
            else if (road == Road.Crest) { y = Height(s, 0f); grade = (Height(s + 1.5f, 0f) - Height(s - 1.5f, 0f)) / 3f; }
            else if (road == Road.GradeBreak)
            {
                const float A = 118f, B = 140f;
                if (s > A && s < B) { grade = (Climb(B) - Climb(A)) / (B - A); y = Climb(A) + grade * (s - A); }
                else { y = Climb(s); grade = (Climb(s + 1.5f) - Climb(s - 1.5f)) / 3f; }
            }
        }

        // ---- the run -----------------------------------------------------------
        public struct Result
        {
            /// <summary>The highest and lowest any drawn sole stood over the road (m), and the greatest from one step to the next.</summary>
            public float gap, gapJump, roll, pitch, drop, rollSwap; public string at;
            /// <summary>Of the axles past the second.</summary>
            public float hind;
            public long rays; public int steps;
            public override string ToString() => $"wheel off the road {gap * 100f:0.0} cm at most, hind axles {hind * 100f:0.0}; in one step: wheel {gapJump * 100f:0.0} cm, height {drop * 100f:0.0} cm, pitch {pitch:0.00}, roll {roll:0.00} deg, at the far level's swap {rollSwap:0.00} deg; {(float)rays / Mathf.Max(1, steps):0.0} rays a step ({at})";
        }

        /// <summary>The car goes <paramref name="mps"/>, the player comes at <paramref name="player"/>: he is alongside at the road's middle.
        /// <paramref name="r"/>: the drawn tyres' radius.</summary>
        public Result Drive(TrafficStance stance, Transform shell, float r, float mps, float player, float leanDeg, System.Func<float, bool> farAt)
        {
            var o = new Result { at = "-" };
            var w = new Transform[4]; for (int i = 0; i < 4; i++) w[i] = shell.Find("Wheel" + i);
            var rest = new Vector3[4]; for (int i = 0; i < 4; i++) { var p = w[i].localPosition; rest[i] = new Vector3(p.x, r, p.z); }
            Transform body = shell.Find("Body"); var hind = new System.Collections.Generic.List<Transform>();
            for (Transform t; (t = shell.Find("WheelX" + hind.Count)) != null;) hind.Add(t);
            var gapWas = new float[4]; float pitchWas = 0f, rollWas = 0f, bodyWas = 0f, yWas = 0f; bool have = false, farWas = false;
            long rays0 = TrafficStance.Rays;
            float lat = Lat, middle = 0.5f * Length; bool about = false;
            for (float s = 20f; s < Length - 20f; s += mps * Step)
            {
                float latV = 0f;
                if (road == Road.CrownLaneChange)
                {
                    float t = Mathf.Clamp01((s - 90f) / (mps * 3f));
                    lat = Mathf.Lerp(Lat, -Lat, Smooth(t)); latV = -2f * Lat * 6f * t * (1f - t) / 3f;
                }
                Centre(s, out float cx, out float cz, out float hx, out float hz);
                Line(s, out float y, out float grade);
                var head = new Vector3(hx * mps + hz * latV, 0f, hz * mps - hx * latV).normalized;
                var at = new Vector3(cx + hz * lat, up + y, cz - hx * lat);
                bool flip = road == Road.Turnabout && s >= AboutS && !about; about |= flip;
                if (about) { head *= -1f; grade = -grade; }
                float dist = Mathf.Abs(middle - s) / mps * (mps + player);
                TrafficStance.HoldEye(at + head * dist, 60f);
                at.y = stance.Stand(at, head, head, grade, 0f, 0f, float.PositiveInfinity, 0f, Step, !have, TrafficStance.Every(dist * dist), out Quaternion rot);
                float bend = Bends ? Smooth((s - ArcFrom) / 20f) * (1f - Smooth((s - ArcFrom - ArcLen) / 20f)) : 0f;
                stance.Body(0f, leanDeg * bend);
                bool far = farAt != null && farAt(dist);
                o.steps++;
                float worst = 0f;
                for (int i = 0; i < 4; i++)
                {
                    float g = Sole(at, rot, far ? rest[i] : w[i].localPosition, r);
                    if (Mathf.Abs(g) > o.gap && !Blind(s)) { o.gap = Mathf.Abs(g); o.at = $"worst at {dist:0} m"; }
                    if (have && !flip) worst = Mathf.Max(worst, Mathf.Abs(g - gapWas[i]));
                    gapWas[i] = g;
                }
                if (!far && !Blind(s)) foreach (var h in hind) o.hind = Mathf.Max(o.hind, Mathf.Abs(Sole(at, rot, h.localPosition, r)));
                Vector3 f = rot * Vector3.forward, rt = rot * Vector3.right;
                float pitch = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, roll = Mathf.Asin(Mathf.Clamp(rt.y, -1f, 1f)) * Mathf.Rad2Deg;
                Vector3 side = body.localRotation * Vector3.right;
                float drawn = roll + (far ? 0f : Mathf.Asin(Mathf.Clamp(side.y, -1f, 1f)) * Mathf.Rad2Deg);
                if (have && !Blind(s) && !flip)   // (turned about, the slope is the other way round: that is no snap)
                {
                    o.gapJump = Mathf.Max(o.gapJump, worst);
                    o.pitch = Mathf.Max(o.pitch, Mathf.Abs(pitch - pitchWas)); o.roll = Mathf.Max(o.roll, Mathf.Abs(roll - rollWas));
                    o.drop = Mathf.Max(o.drop, Mathf.Abs(at.y - yWas - (Height(s, lat) - Height(s - mps * Step, lat))));
                    if (far != farWas) o.rollSwap = Mathf.Max(o.rollSwap, Mathf.Abs(drawn - bodyWas));
                }
                pitchWas = pitch; rollWas = roll; bodyWas = drawn; yWas = at.y; farWas = far; have = true;
            }
            TrafficStance.FreeEye();
            o.rays = TrafficStance.Rays - rays0;
            return o;
        }

        /// <summary>A tyre's lowest point over the road under it (as TrafficWheelProbe measures it).</summary>
        float Sole(Vector3 at, Quaternion rot, Vector3 hub, float r)
        {
            Vector3 p = at + rot * hub, axle = rot * Vector3.right, d = Vector3.down - axle * Vector3.Dot(Vector3.down, axle);
            p += d.normalized * r;
            return p.y - HeightAt(p.x, p.z);
        }
    }
}

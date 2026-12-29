import sys
f=sys.argv[1]; raw=open(f,'rb').read().decode('utf-8'); bom=raw.startswith('\ufeff'); crlf='\r\n' in raw; s=raw.lstrip('\ufeff').replace('\r\n','\n')
def rep(a,b):
    global s
    assert s.count(a)==1,(s.count(a),a[:80]); s=s.replace(a,b)
rep("""            float want = endNear ? 0f : FinishCruiseMps;
            float plan = PlanSpeed""","""            float want = endNear ? 0f : FinishCruiseMps;
            float parkBias = 0f; bool parks = FinishParkOn && path.HasEnds && FinisherParks(rolling, out want, out parkBias);
            float plan = PlanSpeed""")
rep("""                    if (f < 1f || f > 40f || Mathf.Abs(Vector3.Dot(d, right)) > 2.6f) continue;
                    float theirs = o.Body != null ? Mathf.Max(0f, Vector3.Dot(o.Body.linearVelocity, fwd)) : 0f;
                    want = Mathf.Min(want, theirs + Mathf.Sqrt(2f * 4f * Mathf.Max(0f, f - 8f)));
""","""                    var oai = FinishParkOn && path.HasEnds ? o.GetComponent<AIDriver>() : null; bool atRest = oai != null && oai.FinishParked;
                    if (f < 1f || f > 40f || Mathf.Abs(Vector3.Dot(d, right)) > (atRest ? MyHalfW + oai.MyHalfW + 0.25f : 2.6f)) continue;
                    float theirs = o.Body != null ? Mathf.Max(0f, Vector3.Dot(o.Body.linearVelocity, fwd)) : 0f;
                    want = Mathf.Min(want, theirs + Mathf.Sqrt(2f * 4f * Mathf.Max(0f, f - (atRest ? 6.5f : 8f))));
""")
rep("""            float biasTo = endNear ? RoadHalfHere(1) + RetiredVergeM - lineOffset : 0f;
""","""            float biasTo = parks ? parkBias : endNear ? RoadHalfHere(1) + RetiredVergeM - lineOffset : 0f;
""")
rep("""        public static bool FinishRunOutOn = """,'''        // ---- (finishclear 12-29) A FINISHER PARKS OFF THE ROAD ------------------------------------------------------------
        // Where the last 70 m began it braked at once, from 12 m/s to a stand in 8 m, and its swing onto the verge (2.5 m/s across) had
        // hardly begun: on Gillespie Gap seven of seven stood in the lane, 20 to 50 m past the line. Traffic ran into the back of them or
        // stood behind them, and the later rivals behind that (64 s in one race). Now it looks for a PLACE beside the road - ground under all four
        // wheels, nothing solid on it or on the way to it, the whole car off the pavement, nobody else's - and goes there at a walk. The
        // first one home takes the place nearest the end of the road, the next the one before it, so nobody has to pass a parked car. No
        // place on the right (a rail, a wall, a bridge, a drop): on the left, when nobody is coming. None at all: on to the end of the road.
        /// <summary>PSX_AI_FINISH_PARK=0: as before.</summary>
        public static bool FinishParkOn = System.Environment.GetEnvironmentVariable("PSX_AI_FINISH_PARK") != "0";
        /// <summary>Its place: a waypoint (-1 none) and metres right of the path; and it stands there.</summary>
        public int FinishPlace { get; private set; } = -1;
        public float FinishPlaceLat { get; private set; }
        public bool FinishParked { get; private set; }
        /// <summary>For the check: no place was found on this road, it went to the end of it.</summary>
        public bool FinishNoPlace { get; private set; }
        float finishLookAt; bool finishSeenAgain;
        const float ParkAirM = 0.25f, ParkGapM = 8f, ParkTailM = 12f, ParkPastLineM = 16f, ParkSwingM = 24f, ParkSwingMps = 5f, ParkWalkMps = 1.8f;
        static readonly RaycastHit[] parkHits = new RaycastHit[1];
        static readonly Collider[] parkCols = new Collider[16];

        /// <summary>Drives a finisher to its place. False: it has none (yet), the caller drives on as before.</summary>
        bool FinisherParks(float rolling, out float want, out float bias)
        {
            float sp = path.spacing; Vector3 tan = path.GetTangent(nearestIdx), rgt = Vector3.Cross(Vector3.up, tan).normalized, off = transform.position - path.GetPoint(nearestIdx);
            float myS = nearestIdx * sp + Vector3.Dot(off, tan), lat = Vector3.Dot(off, rgt), dEnd = (path.Count - 1) * sp - myS;
            want = FinishCruiseMps; bias = 0f;
            if (FinishParked) { want = 0f; bias = FinishPlaceLat - lineOffset; return true; }
            if (FinishPlace >= 0)
            {
                float go = FinishPlace * sp - myS;
                // looked at once more on the way: another car may stand there by now, and far from the player the ground was not loaded yet
                if (!finishSeenAgain && go < 45f && go > 10f) { finishSeenAgain = true; if (!ParkRoom(FinishPlace, Mathf.Sign(FinishPlaceLat), out _)) FinishPlace = -1; }
                if (go < -10f) FinishPlace = -1;
            }
            if (FinishPlace < 0)
            {
                if (Time.time >= finishLookAt) { finishLookAt = Time.time + 0.5f; FindPlace(rolling, myS); }
                if (FinishPlace < 0)
                {
                    // none: on in its lane at the finishers' pace, to the end of the road
                    if (dEnd < ParkTailM + 14f) { FinishNoPlace = true; want = dEnd > ParkTailM + 2f ? 3f : 0f; bias = SideHug() - lineOffset; if (rolling < 0.5f && want <= 0f) FinishParked = true; }
                    return true;
                }
            }
            float left = FinishPlace * sp - myS; bool swing = left < ParkSwingM, across = Mathf.Abs(FinishPlaceLat - lat) < 0.3f;
            if (swing && FinishPlaceLat < 0f && lat > FinishPlaceLat * 0.5f && !NobodyComes()) { want = Mathf.Min(ParkSwingMps, Mathf.Sqrt(2f * 2f * Mathf.Max(0f, left - 10f))); return true; }
            if (swing)
            {
                bias = FinishPlaceLat - lineOffset;
                want = Mathf.Min(ParkSwingMps, Mathf.Sqrt(2f * 1.5f * Mathf.Max(0f, left)));
                if (!across) want = Mathf.Max(want, ParkWalkMps);      // never at rest before it is off the road
                else if (left < 0.6f) { want = 0f; if (rolling < 0.5f) FinishParked = true; }
            }
            else want = Mathf.Min(FinishCruiseMps, Mathf.Sqrt(ParkSwingMps * ParkSwingMps + 2f * 2.5f * (left - ParkSwingM)));
            return true;
        }

        void FindPlace(float rolling, float myS)
        {
            float sp = path.spacing; int to = path.Count - 1 - Mathf.CeilToInt(ParkTailM / sp);
            int from = Mathf.CeilToInt((myS + rolling * rolling / (2f * 2.5f) + 10f) / sp);
            if (path.finishIndex > 0) from = Mathf.Max(from, path.finishIndex + Mathf.CeilToInt(ParkPastLineM / sp));
            finishSeenAgain = false;
            for (int side = 1; side >= -1; side -= 2)
                for (int i = to; i >= from; i--)
                    if (!PlaceTaken(i, side) && ParkRoom(i, side, out float lat)) { FinishPlace = i; FinishPlaceLat = lat; return; }
        }

        bool PlaceTaken(int i, int side)
        {
            var rmF = RaceManager.Instance; if (rmF == null || rmF.allCars == null) return false;
            Vector3 p = path.GetPoint(i);
            foreach (var o in rmF.allCars)
            {
                if (o == null || o == car || !o.gameObject.activeInHierarchy) continue;
                var ai = o.GetComponent<AIDriver>();
                if (ai != null && ai.ShuttingDown && ai.path == path && ai.FinishPlace >= 0) { if (ai.FinishPlaceLat * side > 0f && Mathf.Abs(ai.FinishPlace - i) * path.spacing < ParkGapM - 0.1f) return true; continue; }
                Vector3 d = o.transform.position - p; d.y = 0f; float a = Vector3.Dot(d, path.GetTangent(i));
                if (Mathf.Abs(a) < 6f && (o.Body == null || o.Body.linearVelocity.sqrMagnitude < 1f) && Vector3.Dot(d, Vector3.Cross(Vector3.up, path.GetTangent(i))) * side > path.HalfAt(i, side) - 0.5f && d.sqrMagnitude < 900f) return true;
            }
            return false;
        }

        /// <summary>Room for the whole car beside the pavement at a waypoint, and over the last 4 m it comes in: ground under the four wheels and
        /// the middle, no more than a verge's fall across it, and nothing solid from the road's edge to its far side.</summary>
        bool ParkRoom(int i, float side, out float lat)
        {
            float hw = MyHalfW, half = path.Routed ? (side > 0f ? path.halfR[path.Wrap(i)] : path.halfL[path.Wrap(i)]) : path.HalfAt(i, side); lat = side * (half + hw + ParkAirM);
            for (int k = 0; k < 2; k++)
            {
                int j = Mathf.Clamp(i - k, 0, path.Count - 1); Vector3 t = path.GetTangent(j), r = Vector3.Cross(Vector3.up, t).normalized, p = path.GetPoint(j); float lo = 1e9f, hi = -1e9f;
                for (int q = 0; q < 5; q++)
                {
                    float a = q == 4 ? 0f : q < 2 ? 1.4f : -1.4f, b = q == 4 ? 0f : (q & 1) == 0 ? hw - 0.1f : 0.1f - hw;
                    if (Physics.RaycastNonAlloc(p + r * (lat + b) + t * a + Vector3.up * 2.5f, Vector3.down, parkHits, 4f, car.SuspensionMask, QueryTriggerInteraction.Ignore) == 0) return false;
                    if (parkHits[0].normal.y < 0.88f) return false; lo = Mathf.Min(lo, parkHits[0].point.y); hi = Mathf.Max(hi, parkHits[0].point.y);
                }
                if (hi - lo > 0.6f || hi - p.y > 0.8f || p.y - lo > 0.8f) return false;
                Quaternion rot = Quaternion.LookRotation(t, Vector3.up); float a0 = half - 0.4f, a1 = half + ParkAirM + 2f * hw + 0.15f; float y = Mathf.Max(hi, p.y) + 0.65f;
                Vector3 c = p + r * (side * (a0 + a1) * 0.5f); c.y = y;
                if (Physics.CheckBox(c, new Vector3((a1 - a0) * 0.5f, 0.4f, 2.4f), rot, SolidMask, QueryTriggerInteraction.Ignore)) return false;
                // whatever else stands on the place itself (a parked car, a sign): anything with a body of its own, this car left out
                c = p + r * lat; c.y = y; int n = Physics.OverlapBoxNonAlloc(c, new Vector3(hw, 0.4f, 2.4f), parkCols, rot, ~car.SuspensionMask, QueryTriggerInteraction.Ignore);
                for (int q = 0; q < n; q++) if (!parkCols[q].transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        /// <summary>No place anywhere: as far to the right as the rail or the wall leaves it.</summary>
        float SideHug()
        {
            Vector3 t = path.GetTangent(nearestIdx), r = Vector3.Cross(Vector3.up, t).normalized, p = path.GetPoint(nearestIdx) + Vector3.up * 0.9f; float half = RoadHalfHere(1), hw = MyHalfW;
            for (float x = half + hw + ParkAirM; x > half - hw; x -= 0.2f)
                if (!Physics.CheckBox(p + r * x, new Vector3(hw + 0.1f, 0.4f, 2.4f), Quaternion.LookRotation(t, Vector3.up), SolidMask, QueryTriggerInteraction.Ignore)
                    && Physics.RaycastNonAlloc(p + r * (x + hw - 0.2f) + Vector3.up, Vector3.down, parkHits, 2.6f, car.SuspensionMask, QueryTriggerInteraction.Ignore) > 0) return x;
            return half - hw - 0.1f;
        }

        /// <summary>Nobody comes the other way within the time it takes to cross his lane.</summary>
        bool NobodyComes()
        {
            var ts = TrafficSystem.Instance; if (ts == null) return true; float myS = nearestIdx * path.spacing;
            for (int i = 0; i < ts.Obstacles.Count && i < ts.ObstacleS.Count && i < ts.ObstacleDir.Count; i++)
            {
                if (ts.ObstacleDir[i] > 0 || ts.Obstacles[i] == null) continue; float a = AheadOnRoad(ts, i, myS);
                if (a > -6f && a < 110f) return false;
            }
            return true;
        }

        public static bool FinishRunOutOn = ''')
rep("""            driving = true;
            ShuttingDown = false;
            ReseedPath();
""","""            driving = true;
            ShuttingDown = false; FinishPlace = -1; FinishParked = false; FinishNoPlace = false;
            ReseedPath();
""")
o=s.replace('\n','\r\n') if crlf else s
open(f,'wb').write(((('\ufeff' if bom else '')+o)).encode('utf-8')); print('ok',crlf,bom)

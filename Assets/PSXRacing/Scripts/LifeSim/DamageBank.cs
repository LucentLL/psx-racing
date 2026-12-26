using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// R1a: DAMAGE IS BANKED THE MOMENT IT HAPPENS (Fault_System_Design §2
    /// "Size and timing", §3.1 "Banking"). A hit never runs a full Save():
    /// the career car's DamageLedger writes a small per-car file beside the
    /// save's own copies (named by the save manager's DamageFilePath; 2 KB or
    /// less), and this folds it into the career by hitId - at the
    /// exit stamps (finish line, QUIT / the tow, the city exits), at RESTART,
    /// at the apply-back and at the next Load - so folding twice changes
    /// nothing. A folded file is deleted only after the save that carries it
    /// (AfterSave). A file names its car; a car that is not in the career
    /// banks nothing and never falls through to the active car.
    /// Every row it writes is HIDDEN (FaultCatalog.MakeById) and carries its
    /// cause: impact, zone, side, delta-V, hitId.
    /// </summary>
    public static class DamageBank
    {
        [Serializable] public class RowRec
        {
            public string id;
            public int stage, zone, side, corner;
            public float mag;
            /// <summary>VisualOnly: the bar behind the cover, for its picture.</summary>
            public int bar;
        }

        [Serializable] public class IncidentRec
        {
            public int hitId, kind, zone, side, corner, band, alignSide, alignSeverity, quarters;
            public float dv, paint, body, radiator, leak;
            public bool flood, hydrolock, narrow;
            /// <summary>R1c-A: the structural FAIL (DamageRules) and the driver's injury (CrashFates).</summary>
            public int fail, inj;
            public float injScore;
            public string what = "";
            /// <summary>VisualOnly: driven with DAMAGE: VISUAL ONLY; its rows are the look's own.</summary>
            public bool look;
            public List<RowRec> rows = new List<RowRec>();
            /// <summary>DAMAGE-1224: the shape of its blows (CrashShape); empty in an older file.</summary>
            public List<Dent> dents = new List<Dent>();
        }

        [Serializable] public class DamageFile
        {
            public int v = 1;
            public string carId, drive;
            public int day;
            public float odo;
            public List<IncidentRec> incidents = new List<IncidentRec>();
        }

        public const string Tag = ".dmg.";
        /// <summary>History kept per car (design: 48).</summary>
        public const int HistoryMax = 48;

        /// <summary>False once a scan found no files (cleared by a write), so
        /// the apply-back's fold costs nothing on the thousands of legs a
        /// self-test banks.</summary>
        static bool maybeFiles = true;
        static readonly List<string> folded = new List<string>();
        static LifeState foldedInto;
        /// <summary>DAMAGE-1224: what this career has been given since it was loaded, "car/hit". The car's own history is the
        /// rule; this holds where a history was wiped or is full (HistoryMax) while the file still waits for the next save.</summary>
        static readonly HashSet<string> booked = new HashSet<string>();
        static LifeState bookedIn;
        static readonly HashSet<string> told = new HashSet<string>();
        static void Dropped(string key, string why) { if (told.Add(key)) Debug.Log("[DamageBank] damage dropped: " + why); }
        static readonly Dictionary<string, float> legBody = new Dictionary<string, float>();

        static string Safe(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s ?? "")
                sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            return sb.ToString();
        }

        public static string PathFor(string carId, string drive) => LifeSimManager.DamageFilePath(Safe(carId), Safe(drive));

        public static IncidentRec Record(Incident inc)
        {
            var o = inc.outcome;
            var r = new IncidentRec
            {
                hitId = inc.hitId, kind = inc.kind, zone = inc.zone, side = inc.side, corner = inc.corner,
                band = inc.band, dv = inc.dv, paint = o.paintLoss, body = o.bodyLoss, radiator = o.radiatorLoss,
                leak = o.leakPctMin, alignSide = o.alignSide, alignSeverity = o.alignSeverity, quarters = inc.quarters,
                flood = o.flood, hydrolock = o.hydrolock, what = inc.what ?? "",
                narrow = inc.narrow, fail = inc.fail, inj = inc.injury, injScore = inc.injScore, look = inc.look,
            };
            foreach (var row in o.rows)
                r.rows.Add(new RowRec { id = row.id, stage = row.stage, mag = row.mag, zone = row.zone, side = row.side, corner = row.corner, bar = row.bar });
            if (inc.dents != null) foreach (var d in inc.dents) if (d.Solid) r.dents.Add(d);
            return r;
        }

        /// <summary>Write one drive's file (replaces its previous write). Never
        /// throws; nothing in an edition with no career. <paramref name="beside"/>
        /// (DAMAGE-1224): the disk is written beside the game - the step after
        /// every first contact stood still for the disk and the virus scanner,
        /// in the middle of the crash. The text is made here, on the caller's
        /// thread: the writer has two strings and nothing alive. One writer,
        /// and of a file only the newest text waits for it, so an older one can
        /// never land on a newer one. Not beside: true = it is on the disk.</summary>
        public static bool Write(DamageFile f, bool beside = false)
        {
            if (f == null || string.IsNullOrEmpty(f.carId) || !LifeSimManager.Persists) return false;
            string p, json;
            try { p = PathFor(f.carId, f.drive); json = JsonUtility.ToJson(f); }
            catch (Exception e) { Debug.LogWarning("[DamageBank] could not write the damage file: " + e.Message); return false; }
            maybeFiles = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            return Put(p, json);      // (no threads there)
#else
            if (!quits) { quits = true; Application.quitting += () => Settle("the game closes"); }
            lock (gate)
            {
                waiting[p] = json;
                failed.Remove(p);
                if (!running)
                {
                    running = true; Step("its thread has not begun");
                    if (hand == null || !hand.IsAlive) { hand = new System.Threading.Thread(Hand) { IsBackground = true, Name = "DamageFile" }; hand.Start(); }
                    else System.Threading.Monitor.PulseAll(gate);
                }
            }
            if (beside) return true;
            if (!Settle("a write that is waited for")) return false;
            lock (gate) return !failed.Contains(p);
#endif
        }

        static readonly object gate = new object();
        static readonly Dictionary<string, string> waiting = new Dictionary<string, string>();      // file -> its newest text
        static readonly HashSet<string> failed = new HashSet<string>();
        static bool running, quits;
        /// <summary>Where the writer stands and since when, for the log line of a wait that ran out (12-25: on a PC at 100 % four
        /// waits of 3 s did, and the log could not say whether it was the disk or the processor).</summary>
        static volatile string step = "";
        static long stepAt;
        static void Step(string s) { System.Threading.Interlocked.Exchange(ref stepAt, System.Diagnostics.Stopwatch.GetTimestamp()); step = s; }
        static string Stands() => step + " since " + (System.Diagnostics.Stopwatch.GetTimestamp() - System.Threading.Interlocked.Read(ref stepAt)) * 1000L / System.Diagnostics.Stopwatch.Frequency + " ms";
        /// <summary>Nobody waits for the disk longer than this (ms).</summary>
        public const int LimitMs = 3000;
        /// <summary>For the self-tests: called on the writer's thread with the finished .tmp, before it becomes the file.</summary>
        public static Action<string> BeforeReplace;
        public static int LimitForTest;

        /// <summary>The writer's own thread, asleep between hits. (Until 12-26 it was borrowed from the shared pool: with the pool busy a
        /// hit waited more than 3.5 s for it, the wait at the game's end ran out, and the file was not there for the next start.)</summary>
        static System.Threading.Thread hand;
        static void Hand()
        {
            while (true)
            {
                lock (gate) while (!running) System.Threading.Monitor.Wait(gate);
                Writer();
            }
        }

        static void Writer()
        {
            while (true)
            {
                string p = null, json = null;
                lock (gate)
                {
                    foreach (var w in waiting) { p = w.Key; json = w.Value; break; }
                    if (p == null) { running = false; System.Threading.Monitor.PulseAll(gate); return; }
                    waiting.Remove(p);
                }
                bool ok = false;
                try { ok = Put(p, json); }
                catch (Exception e) { Debug.LogWarning("[DamageBank] " + e); }
                if (!ok) lock (gate) failed.Add(p);
            }
        }

        /// <summary>The whole text to a .tmp beside it, down to the disk, and only then in the old file's place: a power cut
        /// leaves the old file or the new one, never a half. When it cannot be done the old file stays, and the log says so.</summary>
        static bool Put(string p, string json)
        {
            string tmp = p + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                var bytes = new System.Text.UTF8Encoding(false).GetBytes(json);
                Step("writing to the disk");
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                Step("a test's slow disk");
                BeforeReplace?.Invoke(tmp);
                Step("putting it in the old one's place");
                for (int again = 0; ; again++)
                    try
                    {
                        if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
                        return true;
                    }
                    // (a virus scanner has the old file open for a moment)
                    catch (IOException) when (again < 4) { System.Threading.Thread.Sleep(40); }
                    // (a system without the exchange in one step)
                    catch (NotSupportedException) { File.Delete(p); File.Move(tmp, p); return true; }
                    catch (NotImplementedException) { File.Delete(p); File.Move(tmp, p); return true; }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DamageBank] could not write the damage file, the one before it stays: " + e.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        /// <summary>Everything given to <see cref="Write"/> is on the disk when this returns true. It waits at most
        /// <see cref="LimitMs"/>; then the log says so, the game goes on, and the writer goes on beside it.</summary>
        public static bool Settle(string why = null)
        {
            lock (gate)
            {
                if (!running) return true;
                int limit = LimitForTest > 0 ? LimitForTest : LimitMs;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (running)
                {
                    int left = limit - (int)sw.ElapsedMilliseconds;
                    if (left <= 0 || !System.Threading.Monitor.Wait(gate, left))
                    {
                        if (!running) break;
                        Debug.LogWarning($"[DamageBank] the damage file is still being written after {limit} ms ({why ?? "its reader"}): not waited for any longer; {Stands()}");
                        return false;
                    }
                }
                if (sw.ElapsedMilliseconds >= 100) Debug.Log($"[DamageBank] waited {sw.ElapsedMilliseconds} ms for the damage file ({why ?? "its reader"})");
                return true;
            }
        }

        /// <summary>The damage files of the career's key on disk.</summary>
        public static string[] Files() { Settle("the files are read"); return LifeSimManager.DamageFiles(); }

        /// <summary>Fix pass 1 (the debug bench's CLEAR ALL FAULTS): every damage
        /// file of this car not yet folded goes, so nothing folds back at the
        /// drive's end. Returns the files removed. Never throws.</summary>
        public static int DropFiles(string carId)
        {
            if (string.IsNullOrEmpty(carId)) return 0;
            int n = 0;
            foreach (var p in Files())
            {
                try
                {
                    var f = JsonUtility.FromJson<DamageFile>(File.ReadAllText(p));
                    if (f == null || f.carId != carId) continue;
                    File.Delete(p);
                    n++;
                }
                catch (Exception e) { Debug.LogWarning("[DamageBank] could not drop " + p + ": " + e.Message); }
            }
            return n;
        }

        /// <summary>Fix pass 1 (the debug bench's ON THIS CAR list): the rows one
        /// incident WOULD put on the car, or raise, when it banks - built as the
        /// fold builds them, the car untouched.</summary>
        public static List<CarFault> Preview(OwnedCar car, IncidentRec r, int day)
        {
            var list = new List<CarFault>();
            if (car == null || r == null) return list;
            string family = FaultCatalog.FamilyOf(car);
            string kind = DamageModel.KindName(r.kind);
            if (r.rows != null)
                foreach (var row in r.rows)
                {
                    if (row == null || string.IsNullOrEmpty(row.id)) continue;
                    var have = car.faults != null ? car.faults.Find(f => SameRow(f, row)) : null;
                    if (have != null && row.stage <= StageOf(have)) continue;
                    var nf = FaultCatalog.MakeById(row.id, family);
                    if (nf == null) continue;
                    list.Add(Stamp(FaultCause.StampImpact(nf, day, car.odoMiles, row.zone, row.side, r.dv), row, r, kind));
                }
            if (r.alignSeverity > 0)
            {
                var a = FaultCatalog.MakeById(FaultCatalog.AlignmentId, family);
                if (a != null)
                {
                    FaultCause.StampImpact(a, day, car.odoMiles, r.zone, r.alignSide, r.dv);
                    a.stage = r.alignSeverity >= 2 ? 3f : 2f;
                    list.Add(a);
                }
            }
            if (CrashFates.FailStaysOn && r.fail != DamageRules.FailNone)
            {
                var ff = FaultCatalog.MakeById(CrashFates.FailRowFor(r.fail, r.zone), family);
                if (ff != null) { FaultCause.StampImpact(ff, day, car.odoMiles, r.zone, r.side, r.dv); ff.stage = 3f; list.Add(ff); }
            }
            return list;
        }

        /// <summary>A row's stage: its own, or (a row from before v26, or one an
        /// older path rolled) its legacy severity read as 1 -> 2, 2 -> 3.</summary>
        public static float StageOf(CarFault f) =>
            f == null ? 0f : f.stage > 0f ? f.stage : f.botched ? 0f : f.severity >= 1.5f ? 3f : 2f;   // HIDDEN-1222: what could be seen of a repair of his own was put right

        /// <summary>
        /// Fold every damage file of this career's key into <paramref name="s"/>,
        /// once per hitId. Returns the incidents newly banked. The files go
        /// after the next save of this state (AfterSave). Never throws.
        /// </summary>
        public static int FoldFiles(LifeState s)
        {
            if (s == null || !LifeSimManager.Persists || !maybeFiles) return 0;
            var paths = Files();
            if (paths.Length == 0) { NoFiles(); return 0; }
            int merged = 0;
            foreach (var p in paths)
            {
                DamageFile f = null;
                try { f = JsonUtility.FromJson<DamageFile>(File.ReadAllText(p)); }
                catch (Exception e) { Debug.LogWarning("[DamageBank] unreadable damage file " + p + ": " + e.Message); }
                if (f == null) continue;
                var car = s.FindCar(f.carId);
                if (bookedIn != s) { booked.Clear(); bookedIn = s; }
                if (car == null) Dropped(p, $"{f.carId} is no longer in this career ({(f.incidents != null ? f.incidents.Count : 0)} hits)");
                else if (f.incidents != null)
                    foreach (var r in f.incidents)
                    {
                        if (r == null) continue;
                        string key = f.carId + "/" + r.hitId;
                        if (booked.Contains(key))
                        {
                            if (car.history == null || !car.history.Exists(e => e != null && e.hitId == r.hitId))
                                Dropped(key, $"hit {r.hitId} was already booked onto {f.carId}");
                            continue;
                        }
                        if (ApplyIncident(s, car, r)) { merged++; booked.Add(key); }
                    }
                if (!folded.Contains(p)) folded.Add(p);
                foldedInto = s;
            }
            return merged;
        }

        /// <summary>A scan found nothing: none is looked for again until the next write - unless one is still on its way.</summary>
        static void NoFiles() { lock (gate) if (!running) maybeFiles = false; }

        /// <summary>A car that has just come into being has no crash behind it: a damage file that waits under its id is an
        /// earlier car's (another career's, a test run's) and goes, or the new car would stand there with that one's dents.</summary>
        public static void NewCar(LifeState s, string id)
        {
            if (!maybeFiles || !LifeSimManager.Persists || string.IsNullOrEmpty(id) || s != null && s.FindCar(id) != null) return;
            if (Files().Length == 0) { NoFiles(); return; }
            int n = DropFiles(id);
            if (n > 0) Dropped("new/" + id + "/" + n, $"{n} file(s) of an earlier car waited for the new {id}");
        }

        /// <summary>LifeSimManager.Save, once the career is on disk: the files
        /// folded into it are no longer needed.</summary>
        public static void AfterSave(LifeState saved)
        {
            if (folded.Count == 0 || saved == null || saved != foldedInto) return;
            Settle("the career was saved");
            foreach (var p in folded)
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            folded.Clear();
            foldedInto = null;
        }

        /// <summary>The body the damage files took off this car since the last
        /// apply-back (its body-lane wear roll reads the body from before the
        /// leg's crash, as R0a's did).</summary>
        public static float TakeLegBody(OwnedCar car)
        {
            if (car == null || car.id == null || !legBody.TryGetValue(car.id, out float b)) return 0f;
            legBody.Remove(car.id);
            return b;
        }

        static bool SameRow(CarFault f, RowRec r)
        {
            if (f == null || f.id != r.id) return false;
            if (f.botched && f.hidden) return false;   // HIDDEN-1222: a new hit is a new row, known like any; the old one stays hidden behind it
            string id = VisualOnly.BaseOf(r.id);       // (a look's rows go by the same places, among themselves)
            if (id == DamageModel.LampId) return f.zone1 == r.zone && f.hitSide == r.side;
            // R1a part 2 (PSX_FAULT_CRUSH): one nose (tail) panel row whichever side
            // took it - a harder hit raises its stage; a door per side
            if (id == DamageModel.PanelId)
            {
                // DAMAGE-1219 (DamageSides): a corner's wing is that corner's row
                if (DamageSides.On && r.zone == DamageModel.ZCorner) return f.zone1 == r.zone && f.corner1 == r.corner + 1;
                return f.zone1 == r.zone && ((DamageRules.CrushOn && r.zone != DamageModel.ZSide) || f.hitSide == r.side);
            }
            if (r.id == DamageModel.BarId) return f.zone1 == r.zone;
            return true;   // (a wheel's rash: one id per wheel)
        }

        /// <summary>
        /// One incident onto one car - exactly once (its hitId goes into the
        /// car's history; a hitId already there is skipped). Lanes, then rows
        /// (a row the car already carries is raised to the new stage, never
        /// doubled), the alignment by R0a's one rule, a flood title, the event.
        /// </summary>
        public static bool ApplyIncident(LifeState s, OwnedCar car, IncidentRec r)
        {
            if (car == null || r == null || r.hitId == 0) return false;
            if (car.history == null) car.history = new List<CarEvent>();
            if (car.faults == null) car.faults = new List<CarFault>();
            if (car.history.Exists(e => e != null && e.hitId == r.hitId)) return false;
            CrashShape.Prune(car);   // DAMAGE-1224: what was repaired since stays straight
            int valueBefore = CrashFates.WriteOffOn ? CarMarket.CarValue(car) : 0;   // R1c-A: what it was worth before
            int day = s != null ? s.day : 0;
            float odo = car.odoMiles;
            if (r.paint > 0f) car.paint = Mathf.Max(0f, car.paint - r.paint);
            if (r.body > 0f)
            {
                car.carHP = Mathf.Max(0f, car.carHP - r.body);
                legBody[car.id ?? ""] = (legBody.TryGetValue(car.id ?? "", out float lb) ? lb : 0f) + r.body;
            }
            if (r.radiator > 0f) car.radiator = Mathf.Max(0f, car.radiator - r.radiator);
            string family = FaultCatalog.FamilyOf(car);
            string kind = DamageModel.KindName(r.kind);
            if (r.rows != null)
                foreach (var row in r.rows)
                {
                    if (row == null || string.IsNullOrEmpty(row.id)) continue;
                    bool look = VisualOnly.Is(row.id), panel = VisualOnly.BaseOf(row.id) == DamageModel.PanelId;
                    if (row.id == VisualOnly.LampId && car.faults.Exists(f => f != null && f.id == DamageModel.LampId && f.zone1 == row.zone && f.hitSide == row.side)) continue;   // that lamp is out already
                    var have = car.faults.Find(f => SameRow(f, row));
                    if (have != null)
                    {
                        RememberGlass(have, row, r);
                        // DAMAGE-1219 (DamageSides): a nose (tail) struck on its other side as well shows across the end
                        if (DamageSides.On && panel && (row.zone == DamageModel.ZFront || row.zone == DamageModel.ZRear) &&
                            have.hitSide != 0 && row.side != have.hitSide)
                            have.hitSide = 0;
                        if (look) have.bar = Mathf.Max(have.bar, row.bar);
                        if (row.stage <= StageOf(have)) continue;
                        bool wholeEnd = DamageSides.On && panel && have.hitSide == 0 && have.zone1 == row.zone &&
                                        (row.zone == DamageModel.ZFront || row.zone == DamageModel.ZRear);
                        Stamp(FaultCause.StampImpact(have, day, odo, row.zone, row.side, r.dv), row, r, kind);
                        if (wholeEnd) have.hitSide = 0;
                        continue;
                    }
                    var nf = FaultCatalog.MakeById(row.id, family);
                    if (nf == null) continue;
                    car.faults.Add(Stamp(FaultCause.StampImpact(nf, day, odo, row.zone, row.side, r.dv), row, r, kind));
                    nf.bar = row.bar;
                    if (r.look) VisualOnly.Tell(nf);        // (seen at once: no hidden fault comes from such a hit)
                }
            if (r.alignSeverity > 0)
            {
                CrashBank.ApplyOutcome(car, new CrashStopGap.Outcome
                {
                    classes = CrashStopGap.Cls.Alignment, alignSide = r.alignSide, alignSeverity = r.alignSeverity,
                }, day, r.zone, r.alignSide, r.dv);
                var a = car.faults.Find(f => f != null && f.id == FaultCatalog.AlignmentId);
                if (a != null && a.bornDay == day && Mathf.Approximately(a.hitMps, Mathf.Max(0f, r.dv)))
                {
                    a.hitId = r.hitId;
                    if (r.corner >= 0) a.corner1 = r.corner + 1;
                    if (a.stage <= 0f) a.stage = a.severity >= 1.5f ? 3f : 2f;
                }
            }
            CrashFates.AfterIncident(s, car, r, valueBefore);   // R1c-A: the FAIL stays, the driver, the write-off
            if (r.flood) car.title = OwnedCar.TitleFlood;
            car.history.Add(new CarEvent
            {
                day = day, odo = odo, kind = r.kind, zone1 = r.zone, corner1 = r.corner + 1, dv = r.dv, hitId = r.hitId,
                dents = r.dents != null ? new List<Dent>(r.dents) : new List<Dent>(),
            });
            while (car.history.Count > HistoryMax) car.history.RemoveAt(0);
            return true;
        }

        /// <summary>
        /// DAMAGE-1224 (a crack never heals): one row keeps one hit, the strongest, and the windscreen is drawn from the rows - so
        /// what an earlier hit cracked would be whole again the moment a later one is booked. The one that gives way goes on the
        /// row's list, three at most. For a crumpled end only the side it was struck on first: that corner's crack stands.
        /// </summary>
        static void RememberGlass(CarFault have, RowRec row, IncidentRec r)
        {
            if (!DamageGlass.ByTouch) return;
            int stood = Mathf.RoundToInt(StageOf(have));
            string id = VisualOnly.BaseOf(row.id);
            bool roof = id == DamageModel.GlassId || id == DamageModel.PanelId && row.zone == DamageModel.ZRoof;
            bool end = id == DamageModel.PanelId && (row.zone == DamageModel.ZFront || row.zone == DamageModel.ZRear) && stood >= 3 &&
                       have.hitSide != 0 && row.side != have.hitSide;
            if (!roof && !end) return;
            if (have.glassWas == null) have.glassWas = new List<GlassWas>();
            var g = end || row.stage > stood ? new GlassWas { stage = stood, side = have.hitSide, hitId = have.hitId, dv = have.hitMps }
                                             : new GlassWas { stage = row.stage, side = row.side, hitId = r.hitId, dv = r.dv };
            if (g.stage <= 0) return;
            if (have.glassWas.Count >= DamageGlass.OldMarks)
            {
                int least = 0;
                for (int i = 1; i < have.glassWas.Count; i++) if (have.glassWas[i].stage < have.glassWas[least].stage) least = i;
                if (have.glassWas[least].stage >= g.stage) return;
                have.glassWas.RemoveAt(least);
            }
            have.glassWas.Add(g);
        }

        /// <summary>The rest of a hit row's cause, after FaultCause.StampImpact:
        /// what kind of incident, the corner, hitId, stage, size.</summary>
        static CarFault Stamp(CarFault f, RowRec row, IncidentRec r, string kind)
        {
            if (f == null) return null;
            if (r.kind != DamageModel.KHit) f.causeNote = kind + " " + f.causeNote;
            if (row.corner >= 0) f.causeNote += " " + DamageModel.CornerNames[Mathf.Clamp(row.corner, 0, 3)];
            f.hitId = r.hitId;
            string id = VisualOnly.BaseOf(row.id);
            if (id == DamageModel.GlassId) f.cost = DamageHomes.GlassCost(f.cost, f.stage, row.stage);   // R1c-A: priced by stage
            else if (id == DamageModel.PanelId) f.cost = DamageHomes.PanelCost(f.cost, f.stage, row.stage);   // fix pass 1
            else if (WheelScuff.Is(row.id))
            {
                // damage round 2: a wheel's rash - priced by stage, named by wheel, its cause the strike and the place
                f.cost = WheelScuff.Cost(f.cost, f.stage, row.stage);
                f.label = WheelScuff.Label(row.corner, row.stage);
                f.causeNote = WheelScuff.CauseNote(row.corner, r.what);
            }
            f.stage = row.stage;
            f.mag = row.mag;
            f.corner1 = row.corner + 1;
            // the legacy effect path reads severity: stage 3 is "severe"
            f.severity = row.stage >= 3 ? 2f : 1f;
            return f;
        }

        /// <summary>The v26 step for one car: an event list. A row's stage is
        /// read through <see cref="StageOf"/> (legacy severity 1 -> 2, 2 -> 3;
        /// design §2), never written here, so the step re-runs as a no-op.</summary>
        public static void MigrateCar(OwnedCar car)
        {
            if (car == null) return;
            if (car.history == null) car.history = new List<CarEvent>();
        }
    }
}

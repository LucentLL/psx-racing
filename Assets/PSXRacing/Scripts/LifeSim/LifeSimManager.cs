using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Owns the LifeState: load, save, new game. Pure state — no UI.
    ///
    /// Persistence is PlayerPrefs carrying one JSON blob, which is the direct
    /// equivalent of what RG2 shipped (a JSON blob in localStorage under
    /// 'driverCitySave'). On WebGL, PlayerPrefs is backed by browser storage
    /// and Unity handles the async IndexedDB flush; raw File IO there needs a
    /// manual JS_FileSystem_Sync and loses data on tab close if you forget it,
    /// so PlayerPrefs is deliberately the boring, safe choice.
    /// </summary>
    public static class LifeSimManager
    {
        const string CareerKey = "psxRacingLifeSave";

        /// <summary>The PlayerPrefs key the career lives under: the player's
        /// own, unless a test run moved it aside (<see cref="UseScratchSave"/>).</summary>
        static string saveKey = CareerKey;

        static LifeState state;

        /// <summary>What <see cref="State"/> hands out in an edition with no
        /// career - see there.</summary>
        static LifeState noCareerScratch;
        static bool warnedNoCareer;

        /// <summary>The live state. Loads (or creates) lazily so any scene can
        /// run first in the editor without a boot ceremony.
        ///
        /// NOT IN THE CITY EDITION. The Charlotte test page has no career
        /// (Edition.HasCareer) and promises never to create one: its only
        /// memory is the car, hour and weather picks (CityFrontEnd). Every
        /// career surface there is closed at its door - the drive-thru windows
        /// (DriveThru.Serves), the food signpost, the fuel truck, the pumps,
        /// the debug bench - and this is the net under all of them: a CITY
        /// build that still asks gets a blank, THROWAWAY state that is never
        /// loaded from and never saved (Save() is a no-op there), with one
        /// warning in the log naming the leak, so nothing reaches the test
        /// page's save database and nothing shows a career's pocket.</summary>
        public static LifeState State
        {
            get
            {
                if (!Edition.HasCareer)
                {
                    if (!warnedNoCareer)
                    {
                        warnedNoCareer = true;
                        Debug.LogWarning("[LifeSim] the " + Edition.Name(Edition.Current) +
                                         " edition has no career, but something asked for one - handing it a " +
                                         "throwaway state that is never saved\n" + System.Environment.StackTrace);
                    }
                    return noCareerScratch ??= new LifeState();
                }
                if (state == null)
                {
                    state = Load();
                    // R1a: a drive that never reached its exit (the game shut
                    // mid-drive) left its damage file: bank it now, once.
                    if (state != null && DamageModel.Live && !(Guard && (readOnly || holdWrites)) &&
                        DamageBank.FoldFiles(state) > 0)
                        Save();
                    if (state == null) state = NewGame();
                }
                return state;
            }
        }

        /// <summary>Does this build keep a career on disk at all? False in the
        /// CITY edition, where <see cref="Save"/> writes nothing.</summary>
        public static bool Persists => Edition.HasCareer;

        /// <summary>The career in memory, or null: never loads or starts one
        /// (a price rule asking "for whom" must not open the save).</summary>
        public static LifeState Loaded => Edition.HasCareer ? state : null;

        public static bool HasSave => Persists && PlayerPrefs.HasKey(saveKey);

        /// <summary>
        /// A TEST RUN'S OWN CAREER (2026-11-04). The perf tour drives a seeded
        /// career, and a Windows player's PlayerPrefs are the owner's own (one
        /// registry key that every PC build shares): a tour on the owner's PC
        /// loaded THEIR career, refuelled its car and saved it back. A test
        /// calls this before anything loads; its career then lives under its
        /// own key, emptied first so every run starts from the same new game,
        /// and the owner's save is never read or written.
        /// </summary>
        public static void UseScratchSave(string name)
        {
            saveKey = CareerKey + "." + name;
            // The scratch career's own copies go with it (never the career's:
            // DeleteCopies refuses the real key).
            DeleteCopies();
            PlayerPrefs.DeleteKey(saveKey);
            state = null;
            ResetGuard();
        }

        /// <summary>Back onto the player's own key after a test run's
        /// <see cref="UseScratchSave"/>. Reads nothing and writes nothing:
        /// the career loads lazily, as at boot.</summary>
        public static void UseCareerSave()
        {
            saveKey = CareerKey;
            state = null;
            ResetGuard();
        }

        /// <summary>The PlayerPrefs key the career is under right now (the
        /// player's own, or a test's scratch key).</summary>
        public static string SaveKey => saveKey;

        /// <summary>Drop the live career and load it from disk again, as a
        /// fresh boot would (the save guard's verdict included). For tools
        /// and the self-test.</summary>
        public static LifeState Reload()
        {
            state = null;
            return State;
        }

        static readonly Unity.Profiling.ProfilerMarker SaveCost = new Unity.Profiling.ProfilerMarker("Life.Save"), JsonCost = new Unity.Profiling.ProfilerMarker("Life.Json"), DiskCost = new Unity.Profiling.ProfilerMarker("Life.Disk");
        public static void Save()
        {
            using var _ = SaveCost.Auto();
            if (!Persists) return;   // CITY: no career, nothing written (see State)
            if (state == null) return;
            DamageBank.Settle("the career is saved");      // (a hit's file is written beside the game, DAMAGE-1224)
            // (spray-fix2) the water on each car as it is now (it dries while the game runs)
            if (state.cars != null) foreach (var c in state.cars) CarWater.Bank(state, c);
            // R1c-A: a career that ended in death is written once more, then locked
            if (state.fate != null && state.fate.dead)
            {
                if (state.fate.deathLocked) return;
                state.fate.deathLocked = true;
            }
            // SAVE SAFETY: a newer build's career (read-only) and a career this
            // build could not load (held until an explicit NEW GAME) are never
            // written over. Every caller that saves comes through here.
            if (Guard && (readOnly || holdWrites))
            {
                if (!warnedHeld)
                {
                    warnedHeld = true;
                    Debug.LogWarning("[LifeSim] not saving: " + (readOnly
                        ? "the career on disk was saved by a newer build (v" + TroubleVersion + "); this build (v" +
                          CodeVersion + ") plays it read-only"
                        : "the career on disk could not be loaded; it is kept as it is until NEW GAME"));
                }
                return;
            }
            // The writer stamp, always (even with the guard off: a build that
            // writes back a version it does not know is then caught by the
            // next one that does - see LifeState.writerVersion).
            state.writerVersion = CodeVersion;
            JsonCost.Begin();
            string json = JsonUtility.ToJson(state);
            JsonCost.End();
            DiskCost.Begin();
            PlayerPrefs.SetString(saveKey, json);
            PlayerPrefs.Save();
            DiskCost.End();
            // R1a: damage files folded into this career are on disk now.
            DamageBank.AfterSave(state);
            // The first save after a daily rollover (and a new career's very
            // first): this build's own copy, a file with the date beside it,
            // for the day an older exe writes over the career. Written after
            // the save is on disk, and a copy that cannot be written never
            // costs the save itself (WriteLast catches).
            if (lastDue && Guard) WriteLast(json);
            lastDue = false;
        }

        public static LifeState Load()
        {
            ResetGuard();
            if (!PlayerPrefs.HasKey(saveKey)) return null;
            return Guard ? LoadGuarded() : LoadUnguarded();
        }

        /// <summary>Load as it was before R0a (PSX_SAVE_GUARD=0): no backup,
        /// a newer save is migrated and written back like any other, and any
        /// throw falls through to a new game that the next save writes over
        /// the career.</summary>
        static LifeState LoadUnguarded()
        {
            try
            {
                var s = JsonUtility.FromJson<LifeState>(PlayerPrefs.GetString(saveKey));
                if (s == null || s.saveVersion < 1) return null;
                Migrate(s);
                // After the migration, never inside it: this is not a save
                // version (the editions remove nothing from the catalog) but a
                // question asked of THIS build on every load.
                EditionSanitize(s);
                StripBuiltCars(s);
                return s;
            }
            catch { return null; }   // corrupt save: fall through to new game
        }

        // =================== SAVE SAFETY (R0a, 2026-11-12) ===================
        //
        // Every PC build shares ONE registry key (UseScratchSave above), and
        // more than one build is usually on disk (Win64_PC29 and Win64_PC30 on
        // 11-11). Before R0a, Load() had no guard:
        //   * an older exe drops the fields it does not know, and its next
        //     Save() writes the stripped career back with the NEWER version
        //     number still on it, so the newer build never re-seeds them;
        //   * any throw in Load or Migrate returned null and started a new
        //     game, which the next save wrote over the career.
        // So, before any round changes the save (Fault_System_Design §2):
        //   * BACKUP: before Migrate, the raw string is copied to
        //     <key>.bak.v<old>.<date>.<n>.json; the last three are kept.
        //   * EVERY CAREER'S LAST SAVE: <key>.career.<id>.json, never removed (12-30).
        //   * A NEWER SAVE IS READ-ONLY: Save() writes nothing and the title
        //     says so. Never migrated, never written back.
        //   * WRITER STAMP: every Save() stamps LifeState.writerVersion, and
        //     a new career's first save and the first save after each daily
        //     rollover also write <key>.last.json. A save at v25+ whose
        //     writerVersion is below its version was written back by a build
        //     that did not know that version - one from before R0a (stamp 0),
        //     or a later one run with PSX_SAVE_GUARD=0 (its own version). The
        //     steps above the version it knew run again (they must be safe to
        //     re-run: that build dropped their fields) and the title offers
        //     <key>.last, this build's own copy, instead.
        //   * NO NEW GAME OVER A CAREER: a load or upgrade that throws keeps
        //     the raw string as <key>.failed.v<old>.<date>.<n>.json, leaves
        //     the main key alone, and the title says so. Only an explicit,
        //     confirmed NEW GAME (StartNewGame / DeleteSave) writes it again.
        //   * THE COPIES ARE FILES (CopyDir), never PlayerPrefs - see there.
        // Version steps themselves are untouched: one per shipped round,
        // numbered at merge (LifeSimSelfTest.TestSaveVersionLadder).

        /// <summary>PSX_SAVE_GUARD=0 is the save as it was before R0a: no
        /// backup, no read-only newer saves, no .last, and a failed load
        /// starts a new game. The writer stamp stays (it is only a number in
        /// the save). Public for the self-test.</summary>
        public static bool Guard = System.Environment.GetEnvironmentVariable("PSX_SAVE_GUARD") != "0";

        /// <summary>The newest save version a build from before R0a can have
        /// written. Those builds never stamp writerVersion, so a save above
        /// this whose stamp is below its version was rewritten by one.</summary>
        public const int LastUnstampedVersion = 24;

        /// <summary>The last three pre-migration copies are kept.</summary>
        public const int BackupKeep = 3;
        /// <summary>Failed loads keep up to five copies (each is a career
        /// nothing else holds; trimmed only past this).</summary>
        public const int FailedKeep = 5;

        const string BakTag = ".bak.v", FailTag = ".failed.v", CopyExt = ".json";
        const string LastFile = ".last.json";

        /// <summary>What the last load found wrong with the career on disk.</summary>
        public enum SaveTrouble
        {
            None,
            /// <summary>Saved by a NEWER build: loaded read-only, never written back.</summary>
            Newer,
            /// <summary>A v25+ save written back by a build that did not know
            /// its version (writerVersion below it: 0 from before R0a, or a
            /// later build's own with the guard off). The steps above the
            /// version that build knew ran again; the title offers this
            /// build's own .last copy.</summary>
            Rewritten,
            /// <summary>Reading or upgrading it threw. Kept untouched; nothing
            /// is saved until an explicit NEW GAME.</summary>
            Failed,
        }

        /// <summary>What the last <see cref="Load"/> found (None when nothing
        /// was wrong, or no save). Read by the title screen.</summary>
        public static SaveTrouble Trouble { get; private set; }
        /// <summary>The stored save's own version when <see cref="Trouble"/>
        /// was set (0 when it could not be read).</summary>
        public static int TroubleVersion { get; private set; }
        /// <summary>A newer build's career, played without saving.</summary>
        public static bool ReadOnly => Guard && readOnly;
        /// <summary>Where the last failed load's raw string was kept.</summary>
        public static string FailedCopyKey { get; private set; }

        static bool readOnly, holdWrites, lastDue, warnedHeld, readOnlyNoteDue;
        /// <summary>This run tried the .last copy and it would not load
        /// (UseLastCopy's trial): it is not offered again until the next boot.</summary>
        static bool lastRefused;

        /// <summary>The save version THIS build writes (a new career's).</summary>
        public static int CodeVersion => simulatedCodeVersion > 0 ? simulatedCodeVersion : BuiltVersion;
        static int builtVersion;
        static int BuiltVersion => builtVersion > 0 ? builtVersion : (builtVersion = new LifeState().saveVersion);
        static int simulatedCodeVersion;

        /// <summary>SELF-TEST ONLY: pretend this build writes version
        /// <paramref name="v"/> (0 = the real one), so the guard can be driven
        /// against a v25 save before any round ships v25.</summary>
        public static void SimulateCodeVersion(int v)
        {
            simulatedCodeVersion = Mathf.Max(0, v);
        }

        /// <summary>SELF-TEST ONLY: called by a guarded load after the backup
        /// is written and before the first migration step runs - to look at
        /// the backup at that moment, or to throw as a broken step would.</summary>
        public static System.Action<LifeState> BeforeMigrateHook;

        static void ResetGuard()
        {
            Trouble = SaveTrouble.None;
            TroubleVersion = 0;
            FailedCopyKey = null;
            readOnly = holdWrites = lastDue = warnedHeld = readOnlyNoteDue = lastRefused = false;
        }

        static LifeState LoadGuarded()
        {
            string raw = PlayerPrefs.GetString(saveKey);
            KeepCareersOfBackups();
            KeepCareer(raw);
            int code = CodeVersion;
            LifeState s;
            try { s = JsonUtility.FromJson<LifeState>(raw); }
            catch (System.Exception e) { return Fail(raw, PeekVersion(raw), "it could not be read (" + e.GetType().Name + ": " + e.Message + ")"); }
            if (s == null || s.saveVersion < 1) return Fail(raw, PeekVersion(raw), "it holds no save version");

            int stored = s.saveVersion;
            if (stored > code)
            {
                // A NEWER BUILD'S CAREER. Nothing this build knows how to do to
                // it is safe to write back: shown, played, never saved.
                readOnly = true;
                readOnlyNoteDue = true;
                Trouble = SaveTrouble.Newer;
                TroubleVersion = stored;
                Debug.LogWarning("[LifeSim] the career was saved by a newer build (v" + stored + "; this build is v" +
                                 code + ") - loaded READ-ONLY, nothing will be saved");
                // In memory only (never written back): what this build cannot
                // show, it does not try to - a booking at a venue it lacks
                // would otherwise load a scene that is not there.
                try { EditionSanitize(s); StripBuiltCars(s); }
                catch (System.Exception e) { Debug.LogWarning("[LifeSim] read-only career: sanitize threw " + e.Message); }
                return s;
            }

            // WRITTEN BACK BY A BUILD THAT DID NOT KNOW THIS VERSION. Its stamp
            // is the version it did know: 0 from an exe before R0a (which knew
            // at most v24), or its own from a later build run with
            // PSX_SAVE_GUARD=0. That build kept every field up to its version,
            // so only the steps above it run again - a step it knew would act
            // on live data, not on fields it dropped.
            bool rewritten = stored > LastUnstampedVersion && s.writerVersion < stored;
            if (rewritten) s.saveVersion = Mathf.Max(LastUnstampedVersion, s.writerVersion);
            int rerunFrom = s.saveVersion;

            // THE BACKUP, before the first step can touch anything.
            if (s.saveVersion < code) KeepCopy(raw, stored, BakTag, BackupKeep);
            try
            {
                BeforeMigrateHook?.Invoke(s);
                Migrate(s);
                // After the migration, never inside it: this is not a save
                // version (the editions remove nothing from the catalog) but a
                // question asked of THIS build on every load.
                EditionSanitize(s);
                StripBuiltCars(s);
            }
            catch (System.Exception e)
            {
                return Fail(raw, stored, "the upgrade from v" + stored + " threw (" + e.GetType().Name + ": " + e.Message + ")");
            }

            if (rewritten)
            {
                Trouble = SaveTrouble.Rewritten;
                TroubleVersion = stored;
                Debug.LogWarning("[LifeSim] the v" + stored + " career was written back by a build that did not know " +
                                 "v" + stored + " (writerVersion " + s.writerVersion + "); its v" + (rerunFrom + 1) +
                                 "+ steps ran again" + (HasLastCopy ? ", and this build's own last copy is offered" : ""));
            }
            return s;
        }

        /// <summary>NO NEW GAME OVER A CAREER: the raw string is kept, the
        /// main key is not touched, and nothing is saved until an explicit
        /// NEW GAME. Returns null, so State hands out a blank career that
        /// <see cref="Save"/> refuses to write.</summary>
        static LifeState Fail(string raw, int version, string why)
        {
            holdWrites = true;
            Trouble = SaveTrouble.Failed;
            TroubleVersion = version;
            try { FailedCopyKey = KeepCopy(raw, version, FailTag, FailedKeep); }
            catch (System.Exception e) { Debug.LogError("[LifeSim] could not keep a copy of the failed save: " + e.Message); }
            Debug.LogError("[LifeSim] the career could not be loaded: " + why + ". The save is untouched (a copy is kept as " +
                           (FailedCopyKey ?? "nothing") + ") and nothing is written over it until NEW GAME.");
            return null;
        }

        static readonly System.Text.RegularExpressions.Regex VersionRx =
            new System.Text.RegularExpressions.Regex("\"saveVersion\"\\s*:\\s*(-?\\d+)");

        /// <summary>The saveVersion written in a raw save string, without
        /// parsing the rest (0 when there is none).</summary>
        public static int PeekVersion(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            var m = VersionRx.Match(raw);
            return m.Success && int.TryParse(m.Groups[1].Value, out int v) ? v : 0;
        }

        // ------------- WHERE THE COPIES LIVE (R0a review, 11-12) -------------
        // FILES, never PlayerPrefs. On Android PlayerPrefs is one XML file
        // (SharedPreferences) that every PlayerPrefs.Save() rewrites whole, so
        // each copy kept there would ride along with every save the career
        // makes - up to ten careers' worth with .last, three backups and five
        // failed copies - and WebGL caps all of PlayerPrefs at 1 MB, where the
        // copies could crowd out the save itself. As files they are written
        // only when a copy is made, and PlayerPrefs carries the career alone,
        // as it did before R0a.
        //   * A PLAYER keeps them in persistentDataPath/saves (on Windows
        //     %USERPROFILE%\AppData\LocalLow\<company>\<product>\saves):
        //     shared by every PC build, as the registry key is.
        //   * The EDITOR keeps them in its own project's Library. An editor's
        //     persistentDataPath IS the player's folder (same company and
        //     product), and a sandbox's tests and tools must never add to,
        //     trim or replace the owner's copies.
        //   * WebGL (frozen since 11-10): its files are not synced to
        //     IndexedDB, so a copy there lasts as long as the tab.
        // Names: <key>.bak.v<old>.<yyyyMMdd-HHmmss>.<n>.json (n counts up per
        // kind, so a trimmed name is never reused and the newest is the
        // highest), <key>.failed.v<old>....json and <key>.last.json, whose
        // own write time is the date the title shows (one file per rollover:
        // a second file for the date doubled that save's cost, 8.7 ms against
        // about 4 in the editor, 11-12).

        static string copyDir;

        /// <summary>The folder the copies are files in (made by the first
        /// copy): an absolute path, see the note above.</summary>
        public static string CopyDir => copyDir ??= Application.isEditor
            ? System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Library", "PSXSaveCopies"))
            : System.IO.Path.Combine(Application.persistentDataPath, "saves");

        static string CopyPath(string name) => System.IO.Path.Combine(CopyDir, name);

        /// <summary>A copy's text by its name (as <see cref="BackupKeys"/>
        /// lists it), or null when there is none or it cannot be read.</summary>
        public static string ReadCopy(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            try
            {
                string p = CopyPath(name);
                return System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p) : null;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LifeSim] could not read the copy " + name + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Is there a copy by this name?</summary>
        public static bool CopyExists(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            try { return System.IO.File.Exists(CopyPath(name)); }
            catch { return false; }
        }

        /// <summary>Write a copy whole or not at all: to a .tmp beside it,
        /// then moved onto the name. Throws; every caller catches.</summary>
        static void WriteCopyFile(string name, string text)
        {
            System.IO.Directory.CreateDirectory(CopyDir);
            string p = CopyPath(name), tmp = p + ".tmp";
            System.IO.File.WriteAllText(tmp, text ?? "");
            if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
            System.IO.File.Move(tmp, p);
        }

        static void DeleteCopyFile(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                string p = CopyPath(name);
                if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
                if (System.IO.File.Exists(p + ".tmp")) System.IO.File.Delete(p + ".tmp");
            }
            catch (System.Exception e) { Debug.LogWarning("[LifeSim] could not delete the copy " + name + ": " + e.Message); }
        }

        /// <summary>The copies of one kind for the current key, oldest first
        /// (by their count, n).</summary>
        static System.Collections.Generic.List<string> ListCopies(string tag)
        {
            var found = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<int, string>>();
            try
            {
                if (System.IO.Directory.Exists(CopyDir))
                {
                    var rx = new System.Text.RegularExpressions.Regex(
                        "^" + System.Text.RegularExpressions.Regex.Escape(saveKey + tag) + @"-?\d+\.\d{8}-\d{6}\.(\d+)" +
                        System.Text.RegularExpressions.Regex.Escape(CopyExt) + "$");
                    foreach (var path in System.IO.Directory.GetFiles(CopyDir, saveKey + tag + "*" + CopyExt))
                    {
                        string name = System.IO.Path.GetFileName(path);
                        var m = rx.Match(name);
                        if (m.Success && int.TryParse(m.Groups[1].Value, out int n))
                            found.Add(new System.Collections.Generic.KeyValuePair<int, string>(n, name));
                    }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[LifeSim] could not list the copies: " + e.Message); }
            found.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : string.CompareOrdinal(a.Value, b.Value));
            var list = new System.Collections.Generic.List<string>(found.Count);
            foreach (var f in found) list.Add(f.Value);
            return list;
        }

        /// <summary>A copy's n (the number before .json).</summary>
        static int CountOf(string name)
        {
            string stem = name.EndsWith(CopyExt) ? name.Substring(0, name.Length - CopyExt.Length) : name;
            int dot = stem.LastIndexOf('.');
            return dot >= 0 && int.TryParse(stem.Substring(dot + 1), out int n) ? n : 0;
        }

        /// <summary>Copy a raw save to a file named
        /// <c>&lt;key&gt;&lt;tag&gt;&lt;version&gt;.&lt;yyyyMMdd-HHmmss&gt;.&lt;n&gt;.json</c>
        /// in <see cref="CopyDir"/> (n counts up within the kind, so a trimmed
        /// name is never reused), keeping the newest <paramref name="keep"/>.
        /// A string identical to the newest copy is not copied twice (a career
        /// that loads and quits without saving is backed up once, not on every
        /// boot). Returns the copy's name, or null when it could not be
        /// written - the load or erase then carries on as before the guard.</summary>
        static string KeepCopy(string raw, int version, string tag, int keep)
        {
            var names = ListCopies(tag);
            int seq = 1;
            if (names.Count > 0)
            {
                string newest = names[names.Count - 1];
                if (ReadCopy(newest) == raw) return newest;
                seq = CountOf(newest) + 1;
            }
            string stamp = System.DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string name = saveKey + tag + version + "." + stamp + "." + seq + CopyExt;
            while (CopyExists(name)) name = saveKey + tag + version + "." + stamp + "." + (++seq) + CopyExt;
            try
            {
                WriteCopyFile(name, raw ?? "");
                names.Add(name);
                while (names.Count > keep)
                {
                    DeleteCopyFile(names[0]);
                    names.RemoveAt(0);
                }
                return name;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LifeSim] could not keep a copy of the save as " + name + ": " + e.Message);
                DeleteCopyFile(name);
                return null;
            }
        }

        // ------------- EVERY CAREER'S LAST SAVE (owner's night of 12-30) -------------
        // The backups are a ring of three, and every NEW GAME puts one more into it: two new games in an evening, and the
        // career with four cars was the next to go. So each career also has a file of its own beside them,
        // <key>.career.<its id>.json: the raw save as it was, written when it is loaded and again when a NEW GAME replaces
        // it. Nothing in the game removes one (a career weighs a few hundred KB). The save itself does not change.
        //   * What the backups already hold is taken over at the first load, each with its own date.
        //   * Two old careers of one name have one id (RaceFootage.MarkOfOld): the diary's first line tells them apart, the
        //     second goes to <id>~2.
        //   * A save that is behind its own file (an older copy was carried on) does not write over it: the further one
        //     moves aside to the next free ~n.
        const string CareerTag = ".career.";

        /// <summary>The few fields a kept career is known by (JsonUtility skips the rest).</summary>
        [System.Serializable]
        class CareerHead
        {
            public int saveVersion, day, slotIndex;
            public string careerId = "", playerName = "";
            public System.Collections.Generic.List<string> calendarLog = new System.Collections.Generic.List<string>();
            public string Id => string.IsNullOrEmpty(careerId) ? RaceFootage.MarkOfOld(playerName) : careerId;
            public string Began => calendarLog != null && calendarLog.Count > 0 ? calendarLog[0] ?? "" : "";
            public int At => day * LifeRules.SlotCount + slotIndex;
        }

        static CareerHead HeadOf(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var h = JsonUtility.FromJson<CareerHead>(raw);
                return h == null || h.saveVersion < 1 || string.IsNullOrEmpty(h.playerName) ? null : h;
            }
            catch { return null; }
        }

        /// <summary>Every kept career's file (names in <see cref="CopyDir"/>), the last written first.</summary>
        public static System.Collections.Generic.List<string> CareerKeys()
        {
            var list = new System.Collections.Generic.List<System.IO.FileInfo>();
            try
            {
                if (System.IO.Directory.Exists(CopyDir))
                    foreach (var path in System.IO.Directory.GetFiles(CopyDir, saveKey + CareerTag + "*" + CopyExt))
                        list.Add(new System.IO.FileInfo(path));
            }
            catch (System.Exception e) { Debug.LogWarning("[LifeSim] could not list the careers: " + e.Message); }
            list.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            return list.ConvertAll(f => f.Name);
        }

        /// <summary>Keep a raw save as its own career's last one. <paramref name="from"/> = the backup it is taken from (it only
        /// fills a gap or moves a career on, and keeps its date), null = the career on the main key. The file's name, or null.</summary>
        static string KeepCareer(string raw, string from = null)
        {
            var h = HeadOf(raw);
            if (h == null) return null;
            var id = new System.Text.StringBuilder();
            foreach (char c in h.Id) id.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '_');
            string stem = saveKey + CareerTag + id;
            string Named(int k) => stem + (k > 1 ? "~" + k : "") + CopyExt;
            try
            {
                int n = 1;
                CareerHead was = null;
                for (; CopyExists(Named(n)); n++)
                {
                    string there = ReadCopy(Named(n));
                    if (there == raw) return Named(n);
                    was = HeadOf(there);
                    if (was == null || was.Began == h.Began || was.Began == "" || h.Began == "") break;
                    was = null;   // (another career of the same old name)
                }
                string name = Named(n);
                if (was != null && was.At >= h.At)
                {
                    if (from != null) return name;
                    if (was.At > h.At)
                    {
                        int free = n + 1;
                        while (CopyExists(Named(free))) free++;
                        System.IO.File.Move(CopyPath(name), CopyPath(Named(free)));
                    }
                }
                WriteCopyFile(name, raw);
                if (from != null) System.IO.File.SetLastWriteTimeUtc(CopyPath(name), System.IO.File.GetLastWriteTimeUtc(CopyPath(from)));
                return name;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LifeSim] could not keep the career of " + h.playerName + ": " + e.Message);
                return null;
            }
        }

        /// <summary>The careers the backups hold (from before there were career files, or put there by an older exe's NEW GAME)
        /// get their files. Read only when a backup is newer than every career file: once, as a rule.</summary>
        static void KeepCareersOfBackups()
        {
            try
            {
                var copies = FailedKeys();
                copies.AddRange(BackupKeys());
                if (CopyExists(saveKey + LastFile)) copies.Add(saveKey + LastFile);
                if (copies.Count == 0) return;
                var kept = CareerKeys();
                var upTo = kept.Count > 0 ? System.IO.File.GetLastWriteTimeUtc(CopyPath(kept[0])) : System.DateTime.MinValue;
                if (!copies.Exists(c => System.IO.File.GetLastWriteTimeUtc(CopyPath(c)) > upTo)) return;
                foreach (var c in copies) KeepCareer(ReadCopy(c), c);
            }
            catch (System.Exception e) { Debug.LogWarning("[LifeSim] could not go through the backups: " + e.Message); }
        }

        /// <summary>The pre-migration copies, oldest first (their names in
        /// <see cref="CopyDir"/>; read one with <see cref="ReadCopy"/>).</summary>
        public static System.Collections.Generic.List<string> BackupKeys() => ListCopies(BakTag);

        /// <summary>The kept copies of saves that failed to load, oldest first.</summary>
        public static System.Collections.Generic.List<string> FailedKeys() => ListCopies(FailTag);

        /// <summary>The name of this build's own last copy
        /// (<c>&lt;key&gt;.last.json</c> in <see cref="CopyDir"/>), whether or
        /// not there is one.</summary>
        public static string LastCopyName => saveKey + LastFile;

        /// <summary>A scratch career's copies (backups, failed copies, .last).
        /// Never the player's own: refused on the career key.</summary>
        static void DeleteCopies()
        {
            if (saveKey == CareerKey) return;
            foreach (var k in BackupKeys()) DeleteCopyFile(k);
            foreach (var k in CareerKeys()) DeleteCopyFile(k);
            foreach (var k in FailedKeys()) DeleteCopyFile(k);
            DeleteCopyFile(saveKey + LastFile);
        }

        /// <summary>The live career's daily rollover (LifeRules.Rollover): the
        /// next <see cref="Save"/> also writes <c>&lt;key&gt;.last.json</c>.
        /// Any other state (a test's, the CITY throwaway) is ignored.</summary>
        public static void NoteRollover(LifeState s)
        {
            if (s != null && ReferenceEquals(s, state)) lastDue = true;
        }

        /// <summary>This build's own copy of the career just saved (the file's
        /// write time is its real date). Never throws: a copy that cannot be
        /// written costs nothing but the copy.</summary>
        static void WriteLast(string json)
        {
            try { WriteCopyFile(saveKey + LastFile, json); }
            catch (System.Exception e) { Debug.LogWarning("[LifeSim] could not write the .last copy: " + e.Message); }
        }

        /// <summary>This build's own last copy (<c>&lt;key&gt;.last.json</c>),
        /// when there is one this build can load: written by a guarded build
        /// that knew its version, no newer than this build, and not refused
        /// by a trial load this run (<see cref="UseLastCopy"/>).</summary>
        public static bool HasLastCopy => LastCopy(out _, out _);

        /// <summary>The day the <c>.last</c> copy stands on and when it was
        /// written ("yyyy-MM-dd HH:mm", local time: the file's own write
        /// time). False when there is none usable.</summary>
        public static bool LastCopy(out int day, out string when)
        {
            day = 0;
            when = "";
            if (lastRefused) return false;
            string last = ReadCopy(saveKey + LastFile);
            if (string.IsNullOrEmpty(last)) return false;
            try
            {
                when = System.IO.File.GetLastWriteTime(CopyPath(saveKey + LastFile))
                    .ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { when = ""; }
            try
            {
                var s = JsonUtility.FromJson<LifeState>(last);
                if (s == null || s.saveVersion < 1 || s.saveVersion > CodeVersion || s.writerVersion < s.saveVersion ||
                    string.IsNullOrEmpty(s.playerName)) return false;
                day = s.day;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// The title's answer to <see cref="SaveTrouble.Rewritten"/>: carry on
        /// from THIS build's own last copy. It is upgraded IN MEMORY first -
        /// the steps, the edition and built-car passes a load runs - so the
        /// main key is only ever replaced by a copy that has already loaded.
        /// One that throws is refused for the rest of this run and nothing
        /// changes: the older build's copy, already loaded, stays the career.
        /// On success the career on disk (the older build's) is backed up, and
        /// .last itself too when it is older than this build (the backup any
        /// load makes before its steps); then .last becomes the career. False
        /// (nothing changed) when there is no such copy or it was refused.
        /// </summary>
        public static bool UseLastCopy()
        {
            if (Trouble != SaveTrouble.Rewritten || !LastCopy(out _, out _)) return false;
            string last = ReadCopy(saveKey + LastFile);
            string noteWas = editionNote;
            editionNote = null;
            LifeState s = null;
            string why = null;
            try
            {
                s = JsonUtility.FromJson<LifeState>(last);
                if (s == null || s.saveVersion < 1) why = "it holds no save version";
                else
                {
                    BeforeMigrateHook?.Invoke(s);
                    Migrate(s);
                    EditionSanitize(s);
                    StripBuiltCars(s);
                }
            }
            catch (System.Exception e) { why = e.GetType().Name + ": " + e.Message; }
            if (why != null)
            {
                editionNote = noteWas;
                lastRefused = true;
                Debug.LogWarning("[LifeSim] this build's own last copy would not load (" + why + "): the career stays " +
                                 "the older build's copy, and the last copy is not offered again this run");
                return false;
            }
            string onDisk = PlayerPrefs.GetString(saveKey, null);
            if (!string.IsNullOrEmpty(onDisk)) KeepCopy(onDisk, PeekVersion(onDisk), BakTag, BackupKeep);
            int from = PeekVersion(last);
            if (from < CodeVersion) KeepCopy(last, from, BakTag, BackupKeep);
            PlayerPrefs.SetString(saveKey, last);
            PlayerPrefs.Save();
            ResetGuard();
            state = s;
            Debug.Log("[LifeSim] carried on from this build's own last copy (day " + s.day + ")");
            return true;
        }

        /// <summary>The title's other answer: keep the older build's career
        /// (its dropped fields already seeded again by the load), and save it
        /// now so the question is not asked again.</summary>
        public static void KeepStoredCopy()
        {
            if (Trouble != SaveTrouble.Rewritten) return;
            Trouble = SaveTrouble.None;
            Save();
        }

        /// <summary>
        /// WHAT A SAVE COSTS on this machine (design §2 "Size and timing":
        /// PerfTour reports it, on PC now and on the phone once an APK runs).
        /// Only on a SCRATCH career - a tour's or a test's own key - because it
        /// really saves: <paramref name="n"/> plain Save() calls and as many
        /// first saves after a rollover (each also writes the .last file),
        /// medians reported. Never the player's own career. One line: the
        /// career's bytes in PlayerPrefs, the two times, and the copies kept
        /// beside it as files. Never throws.
        /// </summary>
        public static string MeasureSaveCost(int n = 10)
        {
            try
            {
                if (saveKey == CareerKey) return "not measured (the player's own career is never timed)";
                if (!Persists || state == null) return "not measured (no career)";
                if (Guard && (readOnly || holdWrites)) return "not measured (this career is not saved)";
                n = Mathf.Max(1, n);
                var sw = new System.Diagnostics.Stopwatch();
                var plain = new double[n];
                var roll = new double[n];
                Save();   // warm
                for (int i = 0; i < n; i++)
                {
                    sw.Restart();
                    Save();
                    sw.Stop();
                    plain[i] = sw.Elapsed.TotalMilliseconds;
                    NoteRollover(state);
                    sw.Restart();
                    Save();
                    sw.Stop();
                    roll[i] = sw.Elapsed.TotalMilliseconds;
                }
                System.Array.Sort(plain);
                System.Array.Sort(roll);
                int bytes = System.Text.Encoding.UTF8.GetByteCount(PlayerPrefs.GetString(saveKey, ""));
                int files = 0;
                long copyBytes = 0;
                var names = BackupKeys();
                names.AddRange(FailedKeys());
                names.AddRange(CareerKeys());
                names.Add(saveKey + LastFile);
                foreach (var name in names)
                {
                    var fi = new System.IO.FileInfo(CopyPath(name));
                    if (!fi.Exists) continue;
                    files++;
                    copyBytes += fi.Length;
                }
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                return "career " + bytes + " bytes in PlayerPrefs (the copies are files); Save() median " +
                       plain[n / 2].ToString("0.00", inv) + " ms, first save after a rollover (+ the .last file) " +
                       roll[n / 2].ToString("0.00", inv) + " ms (" + n + " each); copies beside it: " + files +
                       " files, " + (copyBytes / 1024.0).ToString("0.0", inv) + " KB" +
                       (Guard ? "" : " (PSX_SAVE_GUARD=0)");
            }
            catch (System.Exception e) { return "not measured (" + e.GetType().Name + ": " + e.Message + ")"; }
        }

        /// <summary>
        /// What the title says about the career on disk, or null when the
        /// load found nothing wrong. Plain words: the player does not know
        /// what a save version is.
        /// </summary>
        public static string TroubleTitle()
        {
            switch (Trouble)
            {
                case SaveTrouble.Newer:
                    return "THIS CAREER WAS SAVED BY A NEWER BUILD OF THE GAME. THIS BUILD WILL NOT SAVE OVER IT: " +
                           "WHAT YOU DO HERE IS NOT KEPT.";
                case SaveTrouble.Rewritten:
                    if (LastCopy(out int day, out string when))
                    {
                        // Two lines on a phone's title (SaveNote): the game
                        // dates without the year, the real one as written.
                        string older = state != null ? " THE OLDER BUILD'S: " + DayNoYear(state.day) + "." : "";
                        return "AN OLDER BUILD SAVED OVER THIS CAREER. THIS BUILD'S COPY: " + DayNoYear(day) +
                               (string.IsNullOrEmpty(when) ? "" : ", SAVED " + when) + "." + older;
                    }
                    if (lastRefused)
                        return "AN OLDER BUILD SAVED OVER THIS CAREER. THIS BUILD'S OWN COPY WOULD NOT LOAD, SO THE " +
                               "OLDER BUILD'S CARRIES ON.";
                    return "AN OLDER BUILD SAVED OVER THIS CAREER. WHAT IT LEFT OUT HAS BEEN SET UP AGAIN.";
                case SaveTrouble.Failed:
                    // Only what is true: the career is whole on the main key,
                    // where a fixed build will load it, and NEW GAME (after its
                    // own confirm) is what replaces it.
                    return "THIS BUILD COULD NOT LOAD YOUR CAREER. IT IS LEFT AS IT WAS, FOR A FIXED BUILD TO LOAD. " +
                           "NEW GAME REPLACES IT.";
            }
            return null;
        }

        /// <summary>The title's NEW GAME confirm over a career this build could
        /// not load (TitleScreen.Confirm). That career is whole on disk, where
        /// a fixed build would load it; replacing it is the one step that
        /// loses it, so the confirm says so.</summary>
        public const string FailedEraseLine =
            "REPLACE THE CAREER THIS BUILD COULD NOT LOAD? A fixed build would load it. After this, only a copy " +
            "that no build loads is kept.";

        /// <summary>"WED 10 FEB": <see cref="LifeRules.DateLabel"/> without the
        /// year. Public for the self-test.</summary>
        public static string DayNoYear(int day)
        {
            string d = LifeRules.DateLabel(day);
            int sp = d.LastIndexOf(' ');
            return sp > 0 ? d.Substring(0, sp) : d;
        }

        static string editionNote;

        /// <summary>The last load's edition note, once — see
        /// <see cref="EditionSanitize"/>. The home screen toasts it. A
        /// newer build's career (read-only) says so here first, once.</summary>
        public static string TakeEditionNote()
        {
            string n = editionNote;
            editionNote = null;
            if (readOnlyNoteDue && ReadOnly)
            {
                readOnlyNoteDue = false;
                return ReadOnlyNote;
            }
            return n;
        }

        /// <summary>The home screen's toast for a read-only career (at most
        /// <see cref="NoteMax"/> characters).</summary>
        public const string ReadOnlyNote = "READ-ONLY: A NEWER BUILD'S SAVE";

        /// <summary>
        /// A SAVE FROM BEFORE THE EDITIONS, loaded by one of them.
        ///
        /// Saves store venues by catalog INDEX, and the catalog is the same in
        /// every edition (nothing is ever deleted — see Edition), so an old
        /// career loads in MAIN pointing at Charlotte venues MAIN has no scene
        /// for: a race booked on Tryon, a blacklist series opened on the 277,
        /// the pre-race page's own default. Left alone, the booked block's RACE
        /// button would load a scene that is not there — a black screen.
        ///
        /// So, on every load (idempotent; nothing to do in ALL):
        ///   * a BOOKING at a venue this build does not carry is CANCELLED, with
        ///     a line in the log naming it. Bookings are free, so nothing is
        ///     owed back; the block is simply open again.
        ///   * a live blacklist SERIES on such a road moves to one of the
        ///     rival's roads that this build has (legs already run stand).
        ///   * the pre-race DEFAULT venue goes back to the first one offered.
        /// The first screen then says so in a toast (<see cref="TakeEditionNote"/>).
        /// Public for the self-test (TestEditions).
        /// </summary>
        public static string EditionSanitize(LifeState s)
        {
            if (s == null || Edition.Current == EditionKind.All) return null;
            var said = new System.Collections.Generic.List<string>();

            if (s.bookings != null)
            {
                for (int i = s.bookings.Count - 1; i >= 0; i--)
                {
                    var b = s.bookings[i];
                    if (b == null || TrackCatalog.Offered(b.trackIndex)) continue;
                    string name = b.trackIndex >= 0 && b.trackIndex < TrackCatalog.Count
                        ? TrackCatalog.At(b.trackIndex).name : "a venue";
                    // The verb FIRST: RECENTLY cuts a long line short, and
                    // "the race booked at TRYON STREET SPRI..." never got
                    // as far as saying what happened to it.
                    s.calendarLog.Add(LifeRules.LogDate(b.day) + ": canceled, the race at " + name +
                                      " (not in this edition of the game)");
                    s.bookings.RemoveAt(i);
                    said.Add(name);
                }
            }

            string seriesWas = Blacklist.RepointSeries(s);
            if (seriesWas != null)
            {
                string now = TrackCatalog.At(Blacklist.SeriesTrack(s)).name;
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": series moved to " + now + ", off " +
                                  seriesWas + " (not in this edition of the game)");
            }

            if (!TrackCatalog.Offered(s.trackIndex)) s.trackIndex = TrackCatalog.FirstOffered();

            if (said.Count > 0 || seriesWas != null)
            {
                // ONE SHORT toast line; RECENTLY has the whole story. At most
                // NoteMax characters: the toast is centred over the bottom of
                // the page, and on a 19.5:9 phone a 51-character one ran over
                // the WEEK button's label (menu preview, main_oldsave). Only
                // MAIN ever gets here (CITY has no career to load), and the
                // only venues MAIN leaves out are Charlotte's.
                string what = Edition.Current == EditionKind.Main ? "CHARLOTTE " : "";
                string note =
                    said.Count > 0 && seriesWas != null ? what + "RACES OFF, SERIES MOVED"
                    : said.Count > 1 ? said.Count + " " + what + "RACES CANCELED"
                    : said.Count == 1 ? what + "RACE CANCELED"
                    : "SERIES MOVED OFF " + (what.Length > 0 ? what.Trim() : "ITS ROAD");
                if (note.Length > NoteMax) note = Short(note, NoteMax);
                editionNote = note;
                return note;
            }
            return null;
        }

        /// <summary>The longest edition toast (see EditionSanitize).</summary>
        public const int NoteMax = 34;

        static string Short(string s, int max) =>
            string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max - 3).TrimEnd() + "...";

        /// <summary>
        /// Forward-migrate an older save in place. Added fields need nothing —
        /// JsonUtility leaves them at their initializer defaults — so this only
        /// handles cases where an old value would be WRONG rather than absent.
        /// </summary>
        /// <summary>
        /// A BUILT car (CarSpec.IsBuiltToTune: race, rally, touring) takes no
        /// shop part (2026-10-07, the owner: race and rally cars "can't receive
        /// different parts"). Race cars were stripped at v16; a rally or
        /// touring car could still buy stages, the weld, the blower and a
        /// turbo kit until this build. Every load rather than a save version,
        /// like EditionSanitize: idempotent, a stripped car refunds nothing.
        /// Returns the money handed back. Public for the self-test.
        /// </summary>
        public static int StripBuiltCars(LifeState s)
        {
            if (s == null || s.cars == null) return 0;
            int refunded = 0, cars = 0;
            foreach (var car in s.cars)
            {
                var spec = car != null ? CarCatalog.Get(car) : null;
                if (spec == null || !spec.IsBuiltToTune) continue;
                bool had = car.turbo;
                int back = Upgrades.StripRaceCar(s, car, spec);
                if (back <= 0 && !had) continue;
                refunded += back;
                cars++;
            }
            if (cars > 0 && s.calendarLog != null)
                s.calendarLog.Add(LifeRules.LogDate(s.day) +
                    ": race and rally cars come built — the parts on " + cars +
                    (cars == 1 ? " car" : " cars") + " went back (" + MenuKit.Money(refunded) + ")");
            return refunded;
        }

        /// <summary>Bring an older save forward. PUBLIC rather than private
        /// because the self-test lives in the editor assembly, which cannot
        /// see internals of this one - and the v7 rule is the only thing
        /// between an old career and a fault list it never earned, which makes
        /// it exactly the code that has to be pinned rather than assumed.
        /// Idempotent: it runs on every load.</summary>
        public static void Migrate(LifeState s)
        {
            // A save written before v22 has its venues read across BY ID onto today's list by the v22 step
            // (RetireFictionalVenues); only a v22..v29 save still holds the v29 layout the v30 step reads.
            int writtenAt = s.saveVersion;
            if (s.saveVersion < 2)
            {
                // v1 wrote synthetic faults ("worn-engine") with no catalog
                // backing: no cost, no repair time, no effect entry. They cannot
                // be quoted or repaired, so retire them and let the next race
                // re-roll a real catalogued fault from the same worn stat.
                foreach (var car in s.cars)
                    car.faults.RemoveAll(f => f.id != null &&
                                              (f.id.StartsWith("worn-") || f.id.StartsWith("severe-")));
                s.saveVersion = 2;
            }
            if (s.saveVersion < 3)
            {
                // v3 added the catalog link. Existing cars were all the built-in
                // RX-7, so give them its MSRP as a value base — leaving
                // catalogPrice at 0 would make every owned car worthless.
                foreach (var car in s.cars)
                {
                    if (car.catalogPrice <= 0) car.catalogPrice = 36000;
                    if (car.specId == null) car.specId = "";
                }
                s.saveVersion = 3;
            }
            if (s.saveVersion < 4)
            {
                // v4 added the blacklist ladder. The lists are ADDED fields, so
                // JsonUtility already left them at their empty initializers — but
                // a save from before the ladder existed has a race history the
                // ladder would read as unclaimed progress. That is the intended
                // reading: an existing career walks into an open bottom rung
                // (or several) rather than having to re-earn wins it already has.
                if (s.blDefeated == null) s.blDefeated = new System.Collections.Generic.List<int>();
                if (s.blPaged == null) s.blPaged = new System.Collections.Generic.List<int>();
                // Rep decay moved off lastRaceDay onto lastAnyRaceDay. Left at 0
                // an existing save reads as "never raced", and the first rollover
                // would decay rep for a 300-day inactivity that never happened.
                if (s.lastAnyRaceDay == 0) s.lastAnyRaceDay = s.lastRaceDay;
                s.saveVersion = 4;
            }

            if (s.saveVersion < 5)
            {
                // v5 added the toolbox and per-car inspection latches. Every
                // field is ADDED, so JsonUtility has already left them at their
                // initializers — except the per-car ones, which JsonUtility
                // fills with 0 rather than the -1 they default to. Day 0 is
                // before the game starts, so a 0 would read as "inspected on
                // day 0" and silently eat the first inspection of every car
                // the player already owns.
                if (s.tools == null) s.tools = new System.Collections.Generic.List<string>();
                foreach (var car in s.cars)
                {
                    if (car.inspectedSubs == null)
                        car.inspectedSubs = new System.Collections.Generic.List<string>();
                    if (car.inspectDay == 0) car.inspectDay = -1;
                    if (car.floorCheckedDay == 0) car.floorCheckedDay = -1;
                }
                s.saveVersion = 5;
            }

            if (s.saveVersion < 6)
            {
                // v6 turned the apartment ladder into houses (the player now
                // starts in the small house the walk-in scene builds). Same
                // rents, same slots — only the KEY and the label change, so an
                // old save is renamed onto the new rung rather than left with
                // a housingType no table row can label.
                s.housingType = s.housingType switch
                {
                    "apt1br" => "house1g",
                    "apt2br" => "house2g",
                    "rentHouse" => "house3g",
                    _ => string.IsNullOrEmpty(s.housingType) ? "house1g" : s.housingType,
                };
                s.saveVersion = 6;
            }

            if (s.saveVersion < 7)
            {
                // v7 is the save-side half of "nothing diagnoses itself". Until
                // 2026-08-28 RollWearFault stamped every wear, threshold and
                // impact fault hidden=false/diagnosed=true, so a career carried
                // over from before that change lists parts by name on the MAIN
                // and GARAGE screens that nobody ever inspected for - reported
                // exactly that way, as fault pop-ups after a race.
                //
                // The save records WHAT was found, never WHO found it, so the
                // discriminator has to be the car's own inspection history: a
                // car nobody has ever had a lamp under is a car nobody has
                // found anything on. Faults on a car the player HAS inspected
                // stay visible, because that reading is at least as likely to
                // be the true one and taking knowledge back is the worse error.
                //
                // BookPro was the one hole - it revealed without stamping the
                // car - so it stamps proInspectDay now. That cannot be
                // recovered for an existing save, and under the old rules it
                // had nothing to reveal anyway: every fault was born visible,
                // so its `if (!f.hidden) continue` skipped the lot. Under-
                // revealing is the safe direction regardless - the fault is
                // still on the car and still slowing it down, and one
                // inspection finds it again.
                foreach (var car in s.cars)
                {
                    if (car == null) continue;
                    // proInspectDay is an ADDED field, so JsonUtility hands it
                    // back as 0 rather than the -1 it initialises to - and 0 is
                    // a day BEFORE the game starts, so left alone it would read
                    // as "a dealer looked at this car" for every car in the
                    // save and re-hide nothing at all. Same trap v5 hit with
                    // inspectDay; normalise before anything reads it.
                    if (car.proInspectDay == 0) car.proInspectDay = -1;
                    if (car.faults == null) continue;
                    bool everLooked = car.inspectDay >= 0 || car.floorCheckedDay >= 0 ||
                                      car.proInspectDay >= 0 ||
                                      (car.inspectedSubs != null && car.inspectedSubs.Count > 0);
                    if (everLooked) continue;
                    foreach (var f in car.faults)
                    {
                        if (f == null) continue;
                        f.hidden = true;
                        f.diagnosed = false;
                    }
                }
                s.saveVersion = 7;
            }

            if (s.saveVersion < 8)
            {
                // v8 closed the job book down to the one job the game is about.
                // A career carried over from the old book is holding a job title
                // that no longer exists in LifeRules.Jobs — and nothing in the
                // game can pay, rate or fire a job that is not in the table, so
                // it would silently become an unpaid title with an attendance
                // ladder still ticking underneath it.
                //
                // Moved across rather than cleared: taking the job away would
                // drop the player onto the JOBS tab with a 55% roll to get any
                // work at all, which is a punishment for a change they did not
                // make. Standing carries too — work rep and attendance are what
                // the player earned, whoever they earned it from. Only the pay
                // rate is rewritten, because a tanker driver's $231 salary
                // against a tip roll is two different economies at once.
                if (!string.IsNullOrEmpty(s.playerJob))
                {
                    bool known = false;
                    foreach (var j in LifeRules.Jobs) if (j.name == s.playerJob) known = true;
                    if (!known)
                    {
                        s.calendarLog.Add(LifeRules.LogDate(s.day) + ": the shop took you on — " +
                                          LifeRules.DeliveryJobName);
                        s.playerJob = LifeRules.DeliveryJobName;
                        s.basePay = LifeRules.DeliveryBasePay;
                    }
                }

                // NOBODY IS FIRED ANY MORE, and a save that was is taken back
                // on. There is one job and it is the player's; the old ladder
                // sacked the owner mid-test and left the pizzeria's counter
                // able to sell and nothing else. Standing is kept — the rep
                // the ladder took is not given back, it simply stops mattering.
                if (string.IsNullOrEmpty(s.playerJob) || s.fired)
                {
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": back on the roster at " +
                                      LifeRules.DeliveryJobName + " — nobody gets fired");
                    s.playerJob = LifeRules.DeliveryJobName;
                    s.basePay = LifeRules.DeliveryBasePay;
                    if (s.workRep <= 0f) s.workRep = LifeRules.NewHireWorkRep;
                    s.fired = false;
                    s.consecutiveAbsences = 0;
                }

                // The absence counter meant something different yesterday: it
                // only ever counted weekdays, because the weekend was free. It
                // now counts every day, so a save that came in mid-weekend with
                // two strikes on it would be one rollover from being fired by
                // the rule change alone. Everyone starts the new roster clean.
                s.consecutiveAbsences = 0;
                s.saveVersion = 8;
            }

            if (s.saveVersion < 9)
            {
                // v9 added the salvage yard. The list itself needs nothing —
                // JsonUtility leaves an added field at its initializer — but an
                // EMPTY yard is not the same as a yard nobody has looked at:
                // the shelves only fill on a rollover, so a career that came in
                // from before this would open the advert onto three empty
                // shelves and have to sleep to find out the page works at all.
                // Stock it here so it is a yard the first time it is opened.
                if (s.junkyard == null)
                    s.junkyard = new System.Collections.Generic.List<YardPart>();
                Junkyard.RefreshStock(s);
                s.saveVersion = 9;
            }

            if (s.saveVersion < 10)
            {
                // v10 added the town: dealerLot and viewings are both ADDED
                // fields and need nothing. The lot is stocked here for the same
                // reason the yard was — a forecourt you drive to should have
                // cars on it the first time you arrive, not after a sleep.
                if (s.dealerLot == null)
                    s.dealerLot = new System.Collections.Generic.List<CarListing>();
                if (s.viewings == null)
                    s.viewings = new System.Collections.Generic.List<Viewing>();
                CarMarket.RefreshLot(s);

                // The one thing in this version that is NOT free.
                //
                // ADJUSTABLE AERO became a race-car-only part. A road car in an
                // existing save can therefore be carrying a kit that the shop
                // will no longer sell and the gate will no longer honour: two
                // padlocked rows where two sliders used to be, and money spent
                // on nothing. Unfit it and hand the money back, at the price
                // the part would cost on THAT car — the kit is priced per car,
                // so a flat refund would be wrong in both directions.
                int refunded = 0, cars = 0;
                foreach (var car in s.cars)
                {
                    if (!car.aeroKit) continue;
                    var spec = CarCatalog.Get(car);
                    if (Upgrades.AeroKitAllowed(spec)) continue;
                    car.aeroKit = false;
                    var setup = car.setup;
                    if (setup != null)
                    {
                        setup.Set(SetupParam.AeroLevel, 0f);
                        setup.Set(SetupParam.AeroBalance, 0f);
                    }
                    int back = Upgrades.OfferFor(s, car, spec, Upgrades.Mod.AeroKit).price;
                    s.money += back;
                    refunded += back;
                    cars++;
                }
                if (cars > 0)
                    s.calendarLog.Add(LifeRules.LogDate(s.day) +
                        ": returned the adjustable aero on " + cars +
                        (cars == 1 ? " car" : " cars") + " — race parts only (" +
                        MenuKit.Money(refunded) + " back)");
                s.saveVersion = 10;
            }

            // VENUE INDICES ARE REMAPPED ONCE, from the layout the save was
            // written against straight to the V21 LAYOUT (the list from v20
            // to v21, frozen in TrackCatalog.V21Ids). Each RemapV<n>Index
            // lands there (it counts twins from where the twins start in it),
            // so running v10's remap and then v11's on the same save would
            // move a twin twice: a v10 RIDGE PASS II came out as BLUE RIDGE
            // PARKWAY II that way on 2026-09-11. v22 then carries every
            // stored venue from the V21 layout onto today's list BY ID.
            int written = s.saveVersion;
            if (s.saveVersion < 11)
            {
                // v11 appended three Charlotte venues to the AUTHORED list.
                // Appending is the rule precisely because a save stores its
                // venue by index — but the reverse twins live AFTER the
                // authored list, so three more authored entries move every
                // twin three places along, and a career that remembered
                // RIDGE PASS II now points at UPTOWN LOOP. The twins keep their
                // ORDER (they are generated in authored order and the new
                // venues sit at the end), so a twin's new home is "the same
                // twin, counted from wherever the twins start now".
                s.trackIndex = TrackCatalog.RemapV10Index(s.trackIndex);
                if (s.bookings != null)
                    foreach (var b in s.bookings)
                        if (b != null) b.trackIndex = TrackCatalog.RemapV10Index(b.trackIndex);
                s.saveVersion = 11;
            }

            if (s.saveVersion < 12)
            {
                // v12 appended the two Parkway loops to the authored list,
                // and the twins moved two places along again. Same remap,
                // one layout later -- for a save WRITTEN under v11. A v10
                // save has already landed on today's list above.
                if (written >= 11)
                {
                    s.trackIndex = TrackCatalog.RemapV11Index(s.trackIndex);
                    if (s.bookings != null)
                        foreach (var b in s.bookings)
                            if (b != null) b.trackIndex = TrackCatalog.RemapV11Index(b.trackIndex);
                }
                s.saveVersion = 12;
            }

            if (s.saveVersion < 13)
            {
                // v13 put every booking into a BLOCK of its day. A booking
                // written before blocks existed meant "some time that day",
                // and JsonUtility hands the new field back as 0 — the
                // morning — which would draw a race booked for "Friday" over
                // Friday breakfast and offer the RACE button at dawn. The
                // night is what the old booking meant in practice: it is
                // when the street runs, and it is the block a race made from
                // the old launch screen usually landed in.
                // (Index 2: the night of the THREE-block day this save was
                // written in. v21 below moves it onto the six.)
                if (s.bookings != null)
                    foreach (var b in s.bookings)
                        if (b != null) b.slot = 2;
                // The day's record starts empty rather than absent, so the
                // first sleep can stamp it without growing a list. Three
                // words, for the same reason.
                if (s.slotActs == null) s.slotActs = new System.Collections.Generic.List<string>();
                while (s.slotActs.Count < 3) s.slotActs.Add("");
                if (s.dayLog == null) s.dayLog = new System.Collections.Generic.List<DayRecord>();
                s.saveVersion = 13;
            }

            if (s.saveVersion < 14)
            {
                // v14 PUT THE PLAYER ON THE BOARD. The blacklist used to be ten
                // fixed rungs the career walked past, remembered as a list of
                // ranks beaten; it is an ORDER now, with the player standing in
                // it, and the order is the only place a rank is written down.
                //
                // Where does an existing career stand? Exactly where it had
                // fought to: above every name it had beaten and below every
                // name it had not. So the old list is read once — the highest
                // rank ever taken — and the player is slotted in directly above
                // that name. A career that had beaten nobody starts at the
                // bottom, which is where a new one starts too.
                //
                // Records start empty on purpose. A win-loss column invented
                // out of blDefeated would be a scoreboard for races that were
                // never run on these rules.
                Blacklist.SeedBoard(s);
                int highestTaken = 11;   // nothing taken: stay at the bottom
                if (s.blDefeated != null)
                    foreach (int r in s.blDefeated)
                        if (r >= 1 && r <= 10 && r < highestTaken) highestTaken = r;
                if (highestTaken <= 10)
                {
                    // Move the player's row from the bottom to just above the
                    // best name they had taken — the board is still in start
                    // order here, so that name is standing on its own rank.
                    var board = s.blBoard;
                    var me = board[board.Count - 1];
                    board.RemoveAt(board.Count - 1);
                    board.Insert(highestTaken - 1, me);
                    s.calendarLog.Add(LifeRules.LogDate(s.day) +
                        ": the board reshuffled — you are #" + highestTaken +
                        ", and the names below you want it back");
                }
                s.blChallenge = new RankChallenge();
                if (s.blNews == null) s.blNews = new System.Collections.Generic.List<string>();
                // A career mid-ladder should not be called out on its first
                // morning back: give it the usual quiet gap first.
                s.blIncomingReadyDay = s.day + Blacklist.IncomingGapDays;
                s.saveVersion = 14;
            }

            if (s.saveVersion < 15)
            {
                // v15 GAVE EVERY CAR A COOLING SYSTEM — a radiator, a fan, a set
                // of hoses and something in them (see CoolingModel), because the
                // temperature gauge now reads a real one.
                //
                // The ADDED fields come back as 100, which would hand a car with
                // a 12% engine and 180,000 miles on it a radiator off the
                // showroom floor. So they are SEEDED from what the save does
                // know: the engine lane, which is the one number that already
                // says how hard this car's life has been, and the cooling_fail
                // fault, which is literally the catalog's "Radiator & Hoses"
                // row and has to mean something about the parts it names.
                //
                // Through CoolingModel.Seed, which is the same call the
                // classifieds, a seller's driveway and the starting lane make.
                // One definition of "what cooling system does this car have,
                // given the life it has had" — a migration with its own copy is
                // a migration that drifts from the game the day either moves.
                foreach (var c in s.cars) CoolingModel.Seed(c, c != null ? c.engine : 100f);
                s.saveVersion = 15;
            }

            if (s.saveVersion < 16)
            {
                // v16: A RACE CAR IS ALREADY BUILT (the owner, 2026-09-21:
                // "Race cars are assumed to already be maxed out by default so
                // they don't get upgrades"). The shop used to sell them stages
                // and parts at a 1.5x premium; the physics now ignores those
                // stages and gives the car race hardware instead, so anything a
                // career bought for one is money spent on nothing. Take it off
                // and hand the money back, stage by stage at this car's own
                // prices — the same shape as v10's aero refund. The driver's
                // tune is left as it is: every row of it is open on a race car
                // now, so none of it is lost.
                int refunded = 0, cars = 0;
                foreach (var car in s.cars)
                {
                    var spec = car != null ? CarCatalog.Get(car) : null;
                    if (spec == null || !spec.IsRaceCar) continue;
                    int back = Upgrades.StripRaceCar(s, car, spec);
                    if (back <= 0) continue;
                    refunded += back;
                    cars++;
                }
                if (cars > 0)
                    s.calendarLog.Add(LifeRules.LogDate(s.day) +
                        ": race cars come built — the parts on " + cars +
                        (cars == 1 ? " race car" : " race cars") + " went back (" +
                        MenuKit.Money(refunded) + ")");
                s.saveVersion = 16;
            }

            if (s.saveVersion < 17)
            {
                // v17: TWO POWER PATHS (the owner, 2026-09-25: "cars need
                // options for turbos ... an alternate power path than NA
                // builds"). The old single ladder was a turbo build in all but
                // name - "ECU + BOOST", "TURBO / CAMS", up to the engine's
                // turbo ceiling - so an NA car that bought stages on it is put
                // on the TURBO path and keeps every horsepower it paid for.
                // A car with the blower was building NA: it stays NA, whose
                // ceiling is lower, and the difference comes back as money at
                // the price the shop charged for it.
                int moved = 0, refunded = 0;
                foreach (var car in s.cars)
                {
                    var spec = car != null ? CarCatalog.Get(car) : null;
                    if (spec == null || !spec.CanFitTurboKit) continue;
                    bool pendingPower = s.pendingParts.Exists(p => p.carId == car.id && p.upgradeKind == "power");
                    if (car.upPower <= 0 && !pendingPower) continue;
                    if (!car.supercharged) { car.turbo = true; moved++; continue; }
                    int lost = spec.HpAtStage(car.upPower, true) - spec.HpAtStage(car.upPower, false);
                    if (lost > 0) { int back = lost * Upgrades.PerHp; s.money += back; refunded += back; }
                }
                if (moved > 0)
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + moved +
                        (moved == 1 ? " power build is" : " power builds are") + " TURBO builds now");
                if (refunded > 0)
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": blown NA builds top out lower — " +
                        MenuKit.Money(refunded) + " back for the difference");
                s.saveVersion = 17;
            }

            if (s.saveVersion < 18)
            {
                // v18 appended NC 226A (down from Little Switzerland) to the
                // authored list and every twin moved one place along. (The
                // Blowing Rock Parkway sprint races on the loop's own scene
                // and is appended after the twins, so it moves nothing.) Only for a save WRITTEN
                // under v12..v17: older ones were remapped onto today's list
                // above. Every stored venue: the last one picked, the diary's
                // bookings, and a blacklist series' road.
                if (written >= 12)
                {
                    s.trackIndex = TrackCatalog.RemapV17Index(s.trackIndex);
                    if (s.bookings != null)
                        foreach (var b in s.bookings)
                            if (b != null) b.trackIndex = TrackCatalog.RemapV17Index(b.trackIndex);
                    if (s.blChallenge != null && s.blChallenge.trackIndex >= 0)
                        s.blChallenge.trackIndex = TrackCatalog.RemapV17Index(s.blChallenge.trackIndex);
                }
                s.saveVersion = 18;
            }

            if (s.saveVersion < 19)
            {
                // v19 appended Gillespie Gap (NC 226) to the authored list: its
                // twin went in after the other twins and every sprint section
                // moved two places. Only for a save WRITTEN under v18; older ones
                // were mapped straight onto today's list above.
                if (written >= 18)
                {
                    s.trackIndex = TrackCatalog.RemapV18Index(s.trackIndex);
                    if (s.bookings != null)
                        foreach (var b in s.bookings)
                            if (b != null) b.trackIndex = TrackCatalog.RemapV18Index(b.trackIndex);
                    if (s.blChallenge != null && s.blChallenge.trackIndex >= 0)
                        s.blChallenge.trackIndex = TrackCatalog.RemapV18Index(s.blChallenge.trackIndex);
                }
                s.saveVersion = 19;
            }

            if (s.saveVersion < 20)
            {
                // v20 appended Chimney Rock's park road to the authored list
                // after Gillespie Gap: its twin went in at the end of the
                // twins, Gillespie's twin moved one place and every sprint
                // section two. Only for a save WRITTEN under v19; older ones
                // were mapped straight onto today's list above (RemapV18Index
                // leaves Chimney Rock out of the v18 list for that reason).
                // The three venue indices a save stores: the last one picked,
                // the diary's bookings, and a blacklist series' road.
                if (written >= 19)
                {
                    s.trackIndex = TrackCatalog.RemapV19Index(s.trackIndex);
                    if (s.bookings != null)
                        foreach (var b in s.bookings)
                            if (b != null) b.trackIndex = TrackCatalog.RemapV19Index(b.trackIndex);
                    if (s.blChallenge != null && s.blChallenge.trackIndex >= 0)
                        s.blChallenge.trackIndex = TrackCatalog.RemapV19Index(s.blChallenge.trackIndex);
                }
                s.saveVersion = 20;
            }

            if (s.saveVersion < 21)
            {
                MigrateToSixBlocks(s);
                s.saveVersion = 21;
            }

            if (s.saveVersion < 22)
            {
                // v22 REMOVED THE FICTIONAL VENUES (owner, 2026-10-25: "Current
                // fictional circuits to be removed from the game. New ones may
                // be made in the future."). Every save, whatever it was written
                // at, holds V21-layout indices by now (the remaps above), so
                // this one step reads them all across by id.
                RetireFictionalVenues(s);
                s.saveVersion = 22;
            }

            if (s.saveVersion < 23) MigrateToEnforcedWeek(s);
            if (s.saveVersion < 24) MigrateToPartsShelf(s);
            if (s.saveVersion < 25) MigrateToFaultIds(s);
            if (s.saveVersion < 26) MigrateToDamageBank(s);
            if (s.saveVersion < 27) MigrateToCrashFates(s);
            if (s.saveVersion < 28) MigrateToInsurance(s);
            if (s.saveVersion < 29) MigrateToEvents(s);
            if (s.saveVersion < 30) MigrateToLakeLure(s, writtenAt >= 22);
            if (s.saveVersion < 31) MigrateToHouseMenu(s);
            if (s.saveVersion < 32) MigrateToShops(s);
            if (s.saveVersion < 33) MigrateToRelations(s);
            if (s.saveVersion < 34) MigrateToYardHold(s);
            if (s.saveVersion < 35) MigrateToTrackRecords(s);
            if (s.saveVersion < 36) MigrateToPhone(s);
            if (s.saveVersion < 37) MigrateToFootage(s);
            if (s.saveVersion < 38) MigrateToTrunk(s);
            if (s.saveVersion < 39) MigrateToPistons(s);
            if (s.saveVersion < 40) MigrateToShells(s);
            if (s.saveVersion < 41) MigrateToWear(s);
            if (s.saveVersion < 42) MigrateToDriverFile(s);
            if (s.saveVersion < 43) MigrateToCloset(s);
            RepairPreCareerMisses(s);
        }

        /// <summary>
        /// A career seeded before the 2026-12-19 fix (slide 9) owed its shifts "since day 1", so one born on 1 June
        /// (<see cref="LifeRules.NewGameDay"/>) was warned and laid off for 25 and 26 May before it began. Such a
        /// career is recognisable: both duty clocks still 0 and nothing it lived through dated before 1 June (its
        /// diary of days starts there or later). Its clocks move to 1 June's first block, every duty record from
        /// before it goes, and a lay-off those records alone caused is taken back. Idempotent: once a clock is set
        /// it never runs again. A day-1 career (the tools) is left alone.
        /// </summary>
        public static void RepairPreCareerMisses(LifeState s)
        {
            if (s == null || s.dutyFrom != 0 || s.jobFrom != 0) return;
            int start = LifeRules.NewGameDay;
            if (s.day < start) return;
            if (s.dayLog != null)
                foreach (var d in s.dayLog) if (d != null && d.day < start) return;   // it lived before 1 June
            s.dutyFrom = s.jobFrom = Duty.Ord(start, 0);
            int removed = s.dutyLog != null ? s.dutyLog.RemoveAll(r => r == null || r.day < start) : 0;
            if (removed == 0) return;
            if (s.laidOff && WorkSchedule.MissesInWindow(s, s.day) < WorkSchedule.LayoffMisses)
            {
                s.laidOff = false;
                s.callBackOffered = false;
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": tony's took the lay-off back - the shifts it was for " +
                                  "were before you moved in");
            }
        }

        /// <summary>
        /// v32, THE SHOPS (2026-12-13): a car has a place it stands
        /// (OwnedCar.standAt) and the insurer counts its free roadside call-outs
        /// (LifeState.roadsideMonth / roadsideUsed). Every car starts at home -
        /// a car in a shop's workshop is still there by its open job, as before
        /// - and no call-out is used. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToShops(LifeState s)
        {
            if (s == null || CodeVersion < 32) return;
            if (s.cars != null)
                foreach (var c in s.cars) if (c != null) c.standAt = "";
            s.roadsideMonth = 0;
            s.roadsideUsed = 0;
            s.saveVersion = 32;
        }

        /// <summary>
        /// v43, THE CLOTHING SHOP (2026-12-31, PlaceShops.cs): what he owns to wear is a list. Somebody who made his person before keeps all he has on, and gets
        /// the basics; with a ready person it stays empty until he makes one. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToCloset(LifeState s)
        {
            if (s == null || CodeVersion < 43) return;
            if (s.closet == null) s.closet = new System.Collections.Generic.List<ClosetPiece>();
            if (s.person != null && s.person.Made) Closet.Begin(s, People.Wear.Read(s.person.wear));
            s.saveVersion = 43;
        }

        /// <summary>
        /// v42, PC153 (2026-12-31): a magazine's answer that is on its way (FootageUse), what the player's page counts from now on
        /// (DriverFile) and where his icons stand on the computer. An older career has none of them; what it knows itself is read
        /// when the page is opened. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToDriverFile(LifeState s)
        {
            if (s == null || CodeVersion < 42) return;
            if (s.file == null) s.file = new DriverFile();
            if (s.pcIcons == null) s.pcIcons = new System.Collections.Generic.List<string>();
            DriverFile.Begin(s, true);   // (counts on the road from today; what the calendar knows is read now)
            // The floor jack and its stands are bought from this version on (the owner, 2026-12-31); a career from before has had them all along and keeps them.
            if (s.tools == null) s.tools = new System.Collections.Generic.List<string>();
            if (!s.tools.Contains(Toolbox.Jack)) s.tools.Add(Toolbox.Jack);
            s.saveVersion = 42;
        }

        /// <summary>
        /// v41, THE PERSON HE MADE (2026-12-31, PersonLook.wear): one new text, empty in an older career, which keeps its ready figure. An older
        /// build would drop it without a word, hence the number. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToWear(LifeState s)
        {
            if (s == null || CodeVersion < 41) return;
            if (s.person != null && s.person.wear == null) s.person.wear = "";
            s.saveVersion = 41;
        }

        /// <summary>
        /// v40, PC152 (2026-12-31): new lists and marks only (Shells; the clubs' holders and matches), all of them empty in an older
        /// career. The number is what the step is for: an older build would drop them without a word and write the career back
        /// (<see cref="SaveTrouble.Newer"/>). Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToShells(LifeState s)
        {
            if (s == null || CodeVersion < 40) return;
            if (s.yardShells == null) s.yardShells = new System.Collections.Generic.List<CarListing>();
            s.saveVersion = 40;
        }

        /// <summary>
        /// v39, BOOST AND COMPRESSION (2026-12-30, CarTune): from now on an engine built to breathe by itself takes only so much of a
        /// blower. A car that has one, or has one booked, was bought with all of its power, so its engine has the low-compression
        /// pistons in it, for nothing. The weight reduction keeps its number: 0 to 4 reads as before. Depends on no other step;
        /// idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToPistons(LifeState s)
        {
            if (s == null || CodeVersion < 39) return;
            if (s.cars != null)
                foreach (var c in s.cars)
                    if (c != null && c.pistons == 0 && (c.supercharged || Upgrades.ModJob(s, c, Upgrades.Mod.Supercharger) != null)) c.pistons = 2;
            s.saveVersion = 39;
        }

        /// <summary>
        /// v38, BETWEEN THE RACES (2026-12-28, see EventGap): the trunk has a list of what lies in it. An older career has the floor
        /// jack, the hand tools and the tape with it, as every car has, and is at home. Depends on no other step; idempotent (a
        /// trunk that is loaded stays loaded); throws nothing on a null.
        /// </summary>
        public static void MigrateToTrunk(LifeState s)
        {
            if (s == null || CodeVersion < 38) return;
            if (s.evPacked == null) s.evPacked = new System.Collections.Generic.List<string>();
            if (s.evTrack == null) s.evTrack = "";
            if (s.evEntries != null)
                foreach (var e in s.evEntries) if (e != null && e.plan == null) e.plan = new System.Collections.Generic.List<string>();
            s.saveVersion = 38;
        }

        /// <summary>
        /// v37, RACE FOOTAGE (2026-12-25): the recordings are files beside the save and stay as they are; the career gets the
        /// mark they are told apart by (RaceFootage). It comes from the player's name, so the same save read twice, or a
        /// backup of it, is the same career. Depends on no other step; idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToFootage(LifeState s)
        {
            if (s == null || CodeVersion < 37) return;
            if (string.IsNullOrEmpty(s.careerId)) s.careerId = RaceFootage.MarkOfOld(s.playerName);
            if (s.footage == null) s.footage = new System.Collections.Generic.List<FootageUse>();
            if (s.discs == null) s.discs = new System.Collections.Generic.List<FootageDisc>();
            s.saveVersion = 37;
        }

        /// <summary>
        /// v36, THE PHONE (2026-12-24): the shops' cases, bills and counts and the answering machine (see ShopTalk). An older
        /// career has none; a car of his that stands at a shop is taken up by the next block (ShopTalk.Tick). Depends on no
        /// other step; idempotent (a career with a bill keeps it); throws nothing on a null.
        /// </summary>
        public static void MigrateToPhone(LifeState s)
        {
            if (s == null || CodeVersion < 36) return;
            ShopTalk.Book(s);
            s.saveVersion = 36;
        }

        /// <summary>
        /// v35, TRACK RECORDS (2026-12-23): the player's track times (see TrackRecords). An older career has none; its
        /// month begins on the day the save is found on, so nothing is settled for the time before. Depends on no other
        /// step; idempotent (a career with times keeps them); throws nothing on a null.
        /// </summary>
        public static void MigrateToTrackRecords(LifeState s)
        {
            if (s == null || CodeVersion < 35) return;
            if (s.recBoards == null) s.recBoards = new System.Collections.Generic.List<TrackBoard>();
            if (s.recResults == null) s.recResults = new System.Collections.Generic.List<BoardResult>();
            if (s.recMonth == 0) { s.recMonth = TrackRecords.MonthKey(s.day); s.recDay = s.day; }
            s.saveVersion = 35;
        }

        /// <summary>
        /// v34, THE YARD'S HOLD (round MENU-OPEN, 2026-12-13): YardPart.heldUntil
        /// (see Junkyard.Hold). An older career has no hold; a missing field
        /// reads 0 = not held, so the step only stamps the version. Depends on
        /// no other step; idempotent (a career with a hold keeps it); throws
        /// nothing on a null.
        /// </summary>
        public static void MigrateToYardHold(LifeState s)
        {
            if (s == null || CodeVersion < 34) return;
            if (s.junkyard == null) s.junkyard = new System.Collections.Generic.List<YardPart>();
            s.saveVersion = 34;
        }

        /// <summary>
        /// v33, RELATIONS (2026-12-13): the standing with each business and the
        /// delivery record (LifeState.relations, see Relations). An old career
        /// gets an empty one: every place neutral, nothing delivered, no hidden
        /// shop known (they did not exist before this, so none can be in
        /// knownPlaces). Depends on no other step. Idempotent - a second run
        /// changes nothing, and a career that has standings keeps them; throws
        /// nothing on a null.
        /// </summary>
        public static void MigrateToRelations(LifeState s)
        {
            if (s == null || CodeVersion < 33) return;
            if (s.relations == null) s.relations = new RelationsState();
            if (s.relations.standing == null) s.relations.standing = new System.Collections.Generic.List<PlaceStanding>();
            if (s.relations.forceBusiness == null) s.relations.forceBusiness = "";
            s.saveVersion = 33;
        }

        /// <summary>
        /// v31, THE HOUSE MENU (2026-12-13): the saved set of places the player
        /// was told about (LifeState.knownPlaces, see Places). The paper printed
        /// every ordinary club before this, so an old career knows them all; the
        /// elite club keeps its own rule. A career BORN at v31 knows no club and
        /// is marked (LifeState.placesSeededAt, set by SeedNewGame), so the step
        /// run again on it (the save guard's re-run) hands it nothing; a
        /// write-back by a build from before v31 drops the mark with the set,
        /// and the re-run then gives the clubs back. Idempotent; throws nothing
        /// on a null.
        /// </summary>
        public static void MigrateToHouseMenu(LifeState s)
        {
            if (s == null || CodeVersion < 31) return;
            if (s.knownPlaces == null) s.knownPlaces = new System.Collections.Generic.List<KnownPlace>();
            if (s.placesSeededAt == 0)
            {
                Places.MigrateOldCareer(s);
                s.placesSeededAt = 31;
            }
            s.saveVersion = 31;
        }

        /// <summary>
        /// v30, LAKE LURE (2026-11-16): US 64/74A appended to the catalog with
        /// its twin and four sections, which moved every twin, sprint section
        /// and deck run along. Every stored venue index is read across by id
        /// (TrackCatalog.RemapV29Index); nothing was removed, so nothing is
        /// cancelled. A save from before v22 came through the v22 step, which
        /// already read its venues onto today's list by id: only stamped.
        /// Idempotent by its stamp; throws nothing on a null.
        /// </summary>
        public static void MigrateToLakeLure(LifeState s, bool remap = true)
        {
            if (s == null || CodeVersion < 30) return;
            int Map(int i) { int now = TrackCatalog.RemapV29Index(i); return now >= 0 ? now : i; }
            if (remap)
            {
                if (s.trackIndex >= 0) s.trackIndex = Map(s.trackIndex);
                if (s.bookings != null) foreach (var b in s.bookings) if (b != null && b.trackIndex >= 0) b.trackIndex = Map(b.trackIndex);
                if (s.blChallenge != null && s.blChallenge.trackIndex >= 0) s.blChallenge.trackIndex = Map(s.blChallenge.trackIndex);
            }
            s.saveVersion = 30;
        }

        /// <summary>
        /// v29, EVENTS (2026-11-15): an old career has signed up for nothing,
        /// heard of no street event, no racing rep and no club event points -
        /// what JsonUtility already reads for the ADDED fields; the step makes
        /// sure the lists exist and stamps. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToEvents(LifeState s)
        {
            if (s == null || CodeVersion < 29) return;
            if (s.evEntries == null) s.evEntries = new System.Collections.Generic.List<EventEntry>();
            if (s.evHeard == null) s.evHeard = new System.Collections.Generic.List<string>();
            if (s.evClubScores == null) s.evClubScores = new System.Collections.Generic.List<ClubScore>();
            if (s.evNews == null) s.evNews = new System.Collections.Generic.List<string>();
            s.saveVersion = 29;
        }

        /// <summary>
        /// v28, R1c-B INSURANCE: every car is insured at the NC minimum
        /// (insCover 0, the default) with a $500 deductible on file, a car with a
        /// loan is held at full coverage (the lender's rule), the record starts
        /// empty and the health plan is unanswered (THE JOB page asks it).
        /// Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToInsurance(LifeState s)
        {
            if (s == null || CodeVersion < 28) return;
            Insurance.Sync(s);
            s.saveVersion = 28;
        }

        /// <summary>R1a: this career's damage files (DamageBank), beside its
        /// copies in <see cref="CopyDir"/>; the names come from here so no other
        /// file spells out the key or reaches the copies.</summary>
        public static string DamageFilePath(string car, string drive) =>
            System.IO.Path.Combine(CopyDir, saveKey + ".dmg." + car + "." + drive + ".json");

        public static string[] DamageFiles()
        {
            try
            {
                if (!System.IO.Directory.Exists(CopyDir)) return new string[0];
                return System.IO.Directory.GetFiles(CopyDir, saveKey + ".dmg.*.json");
            }
            catch { return new string[0]; }
        }

        /// <summary>
        /// v26, R1a "HITS LAND WHERE YOU HIT": every car (owned, and every
        /// viewing's) gets an event history (empty) and a clean title (0, right
        /// for every car a career owns today). A row's stage is not written:
        /// 0 reads as its legacy severity (DamageBank.StageOf: 1 -> 2, 2 -> 3),
        /// so rows rolled later by older paths read the same and a re-run of
        /// this step changes nothing. Idempotent; throws nothing on a null.
        /// </summary>
        public static void MigrateToDamageBank(LifeState s)
        {
            // A simulated older build (SimulateCodeVersion, the save-safety
            // tests) has no step above its own version.
            if (s == null || CodeVersion < 26) return;
            if (s.cars != null)
                foreach (var car in s.cars) DamageBank.MigrateCar(car);
            if (s.viewings != null)
                foreach (var v in s.viewings) if (v != null) DamageBank.MigrateCar(v.car);
            s.saveVersion = 26;
        }

        /// <summary>v27, R1c-A: the career's crash fate (belt on, nobody hurt, no
        /// write-off pending); every car's wreck mark reads 0. Idempotent.</summary>
        public static void MigrateToCrashFates(LifeState s)
        {
            if (s == null || CodeVersion < 27) return;
            if (s.fate == null) s.fate = new CrashFate();
            s.saveVersion = 27;
        }

        /// <summary>
        /// v25, R0b "STOP THE LEAKS": the two used-car rows onto their own ids
        /// ("Engine Rebuild Needed" / "Engine Replacement" carried trans_slip,
        /// "Fluid Top-Off Needed" carried oil_leak), on every owned car, every
        /// viewing's car and every booked repair of one; hidden and diagnosed
        /// never change (the v7 lesson). Every row gets a CAUSE: an old one is
        /// "legacy" (unknown day and odometer). A visit's new NAME WHAT YOU
        /// FELT fields start empty (no drive measured). Idempotent - a moved
        /// row or a stamped cause is left alone - and it throws nothing on a
        /// null. Public for the self-test.
        /// </summary>
        public static void MigrateToFaultIds(LifeState s)
        {
            if (s == null) return;
            if (s.cars != null)
                foreach (var car in s.cars) FaultIds.MigrateCar(car);
            if (s.viewings != null)
            {
                s.viewings.RemoveAll(v => v == null);
                foreach (var v in s.viewings)
                {
                    FaultIds.MigrateCar(v.car);
                    if (v.felt == null) v.felt = new System.Collections.Generic.List<string>();
                }
            }
            if (s.pendingParts != null)
                foreach (var p in s.pendingParts) FaultIds.MigrateJob(p);
            s.saveVersion = 25;
        }

        /// <summary>
        /// v24, THE PARTS SHELF: a pulled part became a thing you own (see
        /// Spares). Nothing an old career did is re-read: every part it ever
        /// pulled was fitted the day it was paid for, so the shelf starts
        /// empty. The fields are ADDED; this only makes sure the list is a
        /// list. Public for the self-test.
        /// </summary>
        public static void MigrateToPartsShelf(LifeState s)
        {
            if (s == null) return;
            if (s.partsShelf == null) s.partsShelf = new System.Collections.Generic.List<SparePart>();
            s.partsShelf.RemoveAll(p => p == null);
            if (s.spareSeq < s.partsShelf.Count) s.spareSeq = s.partsShelf.Count;
            s.saveVersion = 24;
        }

        /// <summary>
        /// v23, THE ENFORCED WEEK: the job onto its schedule, no club, and
        /// NOTHING missed retroactively - obligations are owed from the block
        /// the save is standing in. The fields are all ADDED, so JsonUtility
        /// has already left them at their defaults; this writes the clock in
        /// and makes the nested ones non-null (the empty-alias pattern: no
        /// club is "", never a null object). Public for the self-test.
        /// </summary>
        public static void MigrateToEnforcedWeek(LifeState s)
        {
            if (s == null) return;
            int now = Duty.NowOrd(s);
            s.dutyFrom = now;
            s.jobFrom = now;
            if (s.dutyLog == null) s.dutyLog = new System.Collections.Generic.List<DutyRecord>();
            s.dutyLog.Clear();
            s.laidOff = false;
            s.callBackOffered = false;
            if (s.clubs == null) s.clubs = new System.Collections.Generic.List<ClubStanding>();
            s.clubs.Clear();
            if (s.clubNews == null) s.clubNews = new System.Collections.Generic.List<string>();
            // The old absence ladder is retired for a scheduled job; its
            // counter means nothing now.
            s.consecutiveAbsences = 0;
            if (!string.IsNullOrEmpty(s.playerJob) && WorkSchedule.HasSchedule(s.playerJob))
            {
                if (s.calendarLog == null) s.calendarLog = new System.Collections.Generic.List<string>();
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": Tony's put you on a schedule - " +
                                  WorkSchedule.RosterShort(s.playerJob).ToLowerInvariant());
            }
            s.saveVersion = 23;
        }

        /// <summary>
        /// v22: the six fictional venues (Sunset City GP, Harbor Point, Ridge
        /// Pass, Airfield Sprint, the 1/4 and 1/8 mile strips) and their four
        /// twins left the catalog, and every index after them moved. The three
        /// venues a save stores are read from the V21 layout by id
        /// (<see cref="TrackCatalog.RemapV21Index"/>), and one on a venue that
        /// is gone is dealt with the way the editions deal with a venue a
        /// build lacks:
        ///  - a BOOKING there is CANCELLED, with a diary line naming it (a
        ///    booking is free, so nothing is owed back; the block is open);
        ///  - a blacklist SERIES there moves to one of the rival's own roads
        ///    (<see cref="Blacklist.RehomeSeries"/>; legs already run stand),
        ///    and a dead series' road is simply "none";
        ///  - the pre-race page's own venue goes to the first one offered.
        /// The toast says so once. Best times are kept per deck (by way, not
        /// by index) and no deck moved, so nothing else is stored by venue.
        /// Public for the self-test, which pins it.
        /// </summary>
        public static void RetireFictionalVenues(LifeState s)
        {
            if (s == null) return;
            int cancelled = 0;
            if (s.bookings != null)
            {
                for (int i = s.bookings.Count - 1; i >= 0; i--)
                {
                    var b = s.bookings[i];
                    if (b == null) continue;
                    int now = TrackCatalog.RemapV21Index(b.trackIndex);
                    if (now >= 0) { b.trackIndex = now; continue; }
                    if (s.calendarLog == null) s.calendarLog = new System.Collections.Generic.List<string>();
                    s.calendarLog.Add(LifeRules.LogDate(b.day) + ": canceled, the race at " +
                                      TrackCatalog.V21NameAt(b.trackIndex) + " (the circuit has closed)");
                    s.bookings.RemoveAt(i);
                    cancelled++;
                }
            }

            bool moved = false;
            var ch = s.blChallenge;
            if (ch != null && ch.trackIndex >= 0)
            {
                int was = ch.trackIndex;
                int now = TrackCatalog.RemapV21Index(was);
                if (now >= 0) ch.trackIndex = now;
                else if (ch.Live)
                {
                    Blacklist.RehomeSeries(s);
                    if (s.calendarLog == null) s.calendarLog = new System.Collections.Generic.List<string>();
                    s.calendarLog.Add(LifeRules.LogDate(s.day) + ": series moved to " +
                                      TrackCatalog.At(ch.trackIndex).name + ", off " +
                                      TrackCatalog.V21NameAt(was) + " (the circuit has closed)");
                    moved = true;
                }
                else ch.trackIndex = -1;
            }

            int own = TrackCatalog.RemapV21Index(s.trackIndex);
            s.trackIndex = own >= 0 && TrackCatalog.Offered(own) ? own : TrackCatalog.FirstOffered();

            if (cancelled > 0 || moved)
            {
                string note = cancelled > 0 && moved ? "RACES OFF, SERIES MOVED"
                            : cancelled > 1 ? cancelled + " RACES CANCELED"
                            : cancelled == 1 ? "RACE CANCELED" : "SERIES MOVED";
                editionNote = note.Length > NoteMax ? Short(note, NoteMax) : note;
            }
        }

        /// <summary>
        /// v21: the three-block day (MORNING 4-12, DAY 12-20, NIGHT 20-4)
        /// becomes six (DAWN, MORNING, NOON, AFTERNOON, EVENING, NIGHT).
        /// Each old block is two new ones, in order, so:
        ///  - the clock moves to the FIRST of its two (old k -> new 2k): a
        ///    career standing in the old NIGHT is at EVENING, with the whole
        ///    of the night still ahead of it — nothing it had is lost;
        ///  - today's record and the day log spread each old word over both
        ///    of its blocks, so a worked DAY reads as a worked NOON and
        ///    AFTERNOON and nothing turns into SHIFT SKIPPED;
        ///  - a booking moves to the block that holds the HOUR it was going
        ///    to run at (its chosen hour, or the old block's own pick for its
        ///    day) and the hour is written in, so the race runs under the sky
        ///    it was booked for. Still one race a day: each moves within its
        ///    own day, so nothing can be double-booked;
        ///  - a job's ready block: the old MORNING (what every shop promises,
        ///    "first thing") is MORNING, when the shops open; DAY is NOON;
        ///    NIGHT is EVENING, its first block.
        /// Public for the self-test, which pins it.
        /// </summary>
        public static void MigrateToSixBlocks(LifeState s)
        {
            if (s == null) return;
            int oldSlot = Mathf.Clamp(s.slotIndex, 0, 2);
            var oldActs = s.slotActs ?? new System.Collections.Generic.List<string>();
            s.slotIndex = oldSlot * 2;
            s.slotActs = new System.Collections.Generic.List<string>();
            for (int k = 0; k < LifeRules.SlotCount; k++)
            {
                int ok = k / 2;
                s.slotActs.Add(k < s.slotIndex && ok < oldActs.Count ? oldActs[ok] ?? "" : "");
            }

            if (s.dayLog != null)
                foreach (var r in s.dayLog)
                {
                    if (r == null) continue;
                    r.acts = new System.Collections.Generic.List<string>
                        { r.morning ?? "", r.morning ?? "", r.afternoon ?? "", r.afternoon ?? "",
                          r.night ?? "", r.night ?? "" };
                    r.morning = r.afternoon = r.night = "";
                }

            if (s.bookings != null)
                foreach (var b in s.bookings)
                {
                    if (b == null) continue;
                    int hour = OldBookingHour(b);
                    b.slot = LifeRules.SlotOfHour(hour);
                    b.hourPick = hour + 1;
                }

            if (s.pendingParts != null)
                foreach (var p in s.pendingParts)
                    if (p != null)
                    {
                        int r = Mathf.Clamp(p.readySlot, 0, 2);
                        p.readySlot = r == 0 ? LifeRules.MorningSlot : r == 1 ? LifeRules.NoonSlot
                                                                      : LifeRules.EveningSlot;
                    }
        }

        /// <summary>The hour a booking ran at under the three-block rules
        /// (TimeOfDay as it stood at v20): its chosen hour when that sat in
        /// its block, else the block's own pick for the day. Frozen here
        /// because TimeOfDay itself now answers for six blocks.</summary>
        static int OldBookingHour(RaceBooking b)
        {
            int slot = Mathf.Clamp(b.slot, 0, 2);
            int[][] hoursIn =
            {
                new[] { TimeOfDay.Dawn, TimeOfDay.Morning },
                new[] { TimeOfDay.Noon, TimeOfDay.Afternoon, TimeOfDay.Sunset },
                new[] { TimeOfDay.Dusk, TimeOfDay.Night },
            };
            int[][] bands =
            {
                new[] { TimeOfDay.Morning, TimeOfDay.Dawn, TimeOfDay.Morning },
                new[] { TimeOfDay.Noon, TimeOfDay.Afternoon, TimeOfDay.Sunset },
                new[] { TimeOfDay.Night },
            };
            int picked = b.hourPick - 1;
            if (System.Array.IndexOf(hoursIn[slot], picked) >= 0) return picked;
            var band = bands[slot];
            return band[Mathf.Abs(b.day * 7 + slot * 3) % band.Length];
        }

        /// <summary>An explicit NEW GAME (the title's, START OVER) erases the
        /// career. One this build could not vouch for - a newer build's, or
        /// one it could not load - keeps a copy first (save safety).</summary>
        public static void DeleteSave()
        {
            ReleaseForNewGame();
            PlayerPrefs.DeleteKey(saveKey);
            PlayerPrefs.Save();
            state = null;
        }

        /// <summary>
        /// The one door past the save guard: an explicit NEW GAME. A newer
        /// build's career is copied into the backups first, and a failed
        /// load's raw string was already kept by the load - so nothing this
        /// build could not vouch for is ever lost to the new career.
        ///
        /// The .last copy belongs to the career being replaced: it goes into
        /// the backups too (for a career that would not load it may be the
        /// best copy there is) and off the .last name, so an older exe that
        /// writes the NEW career back is never answered with the erased one.
        /// </summary>
        static void ReleaseForNewGame()
        {
            if (Guard)
            {
                if (PlayerPrefs.HasKey(saveKey))
                {
                    string raw = PlayerPrefs.GetString(saveKey);
                    KeepCareer(raw);   // (as it stands now: .last below is the last morning's)
                    int v = PeekVersion(raw);
                    if (readOnly || v > CodeVersion) KeepCopy(raw, v, BakTag, BackupKeep);
                    else if (holdWrites && FailedCopyKey == null) KeepCopy(raw, v, FailTag, FailedKeep);
                }
                string last = ReadCopy(saveKey + LastFile);
                // Off its name only once it is kept (a full disk leaves it
                // where it is, and the new career's first save writes over it).
                if (string.IsNullOrEmpty(last) || KeepCopy(last, PeekVersion(last), BakTag, BackupKeep) != null)
                    DeleteCopyFile(saveKey + LastFile);
            }
            ResetGuard();
        }

        /// <summary>Fresh anonymous state — the home screen sees the empty
        /// player name and routes into the new-game wizard.</summary>
        public static LifeState NewGame()
        {
            state = new LifeState();
            return state;   // deliberately unsaved: the wizard commits
        }

        /// <summary>Commit the wizard: named character, chosen job, rolled
        /// starting savings (applyStartingConditions bands). The explicit
        /// NEW GAME: the only thing that writes over a career the save guard
        /// was holding (see <see cref="ReleaseForNewGame"/>).</summary>
        /// <param name="startDay">The career's first day (LifeRules.SeedNewGame):
        /// the wizard passes LifeRules.NewGameDay, 1 June; the tools keep day 1.</param>
        public static void StartNewGame(string name, int age, int jobIdx, int startDay = 1)
        {
            ReleaseForNewGame();
            state = LifeRules.SeedNewGame(name, age, jobIdx, startDay);
            // Its first save writes this build's own .last at once: from here
            // on .last only ever holds the career on the main key.
            lastDue = true;
            Save();
        }
    }
}

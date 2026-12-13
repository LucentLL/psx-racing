using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HOUSE MENU's known places (2026-12-13, <see cref="Places"/>, save
    /// v31): what is public from day one, what is only there once learned, the
    /// saved set and its toast, and the v31 step for a career from before it.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestPlaces()
        {
            Line("house menu - known places (v31):");
            string heardWas = Places.lastHeard;
            string noticeWas = Duty.lastNotice;
            try
            {
                Places.lastHeard = null;
                var s = new LifeState { day = 3, slotIndex = LifeRules.NoonSlot };

                // ---- the catalog ----
                var ids = new HashSet<string>();
                var phones = new HashSet<string>();
                bool spotsOk = true, namesOk = true;
                foreach (var p in Places.All)
                {
                    ids.Add(p.id);
                    phones.Add(p.phone);
                    if (p.at.x < 0.05f || p.at.x > 0.95f || p.at.y < 0.34f || p.at.y > 0.66f) spotsOk = false;
                    if (string.IsNullOrEmpty(p.name) || string.IsNullOrEmpty(p.site) || string.IsNullOrEmpty(p.phone) ||
                        !p.phone.StartsWith("555-01")) namesOk = false;
                }
                Check(ids.Count == Places.All.Length && phones.Count == Places.All.Length,
                      "every place has its own id and its own number", ids.Count + "/" + phones.Count + " of " + Places.All.Length);
                Check(namesOk, "every place has a name, a web address and a 555-01xx number");
                Check(spotsOk, "every spot is inside the band of the city the widest phone shows (0.34 to 0.66 north-south)");
                // No two markers touch: the spots are 6% of the map apart or more, a marker 5.5% across at most.
                float worst = 999f;
                string worstPair = "";
                for (int i = 0; i < Places.All.Length; i++)
                    for (int j = i + 1; j < Places.All.Length; j++)
                    {
                        var d = Places.All[i].at - Places.All[j].at;
                        float gap = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
                        if (gap < worst) { worst = gap; worstPair = Places.All[i].id + " / " + Places.All[j].id; }
                    }
                Check(worst >= 0.06f, "no two markers touch (spots 6% of the map apart or more)", worst.ToString("0.000") + ", " + worstPair);
                Check(Places.All.Length == 5 + Clubs.All.Length + Events.All.Length + 1,
                      "the paper, the dealer, the yard, the mechanic, the paint shop, every club, every event and one test place",
                      Places.All.Length);

                // ---- day one: what is public ----
                foreach (var id in new[] { "herald", "dealer", "junkyard", "mechanic", "paint" })
                    Check(Places.IsKnown(s, id), id + " is public from the start");
                int sanctioned = 0, sanctionedKnown = 0, streetKnown = 0, clubsKnown = 0;
                foreach (var p in Places.All)
                {
                    if (p.kind == PlaceKind.Event && !p.ev.street) { sanctioned++; if (Places.IsKnown(s, p)) sanctionedKnown++; }
                    if (p.kind == PlaceKind.Event && p.ev.street && Places.IsKnown(s, p)) streetKnown++;
                    if (p.kind == PlaceKind.Club && Places.IsKnown(s, p)) clubsKnown++;
                }
                Check(sanctioned > 0 && sanctionedKnown == sanctioned, "every sanctioned event is public from the start", sanctionedKnown + "/" + sanctioned);
                Check(streetKnown == 0, "no street event is known on day one", streetKnown);
                Check(clubsKnown == 0, "no car club is known on day one", clubsKnown);
                Check(!Places.IsKnown(s, Places.TestPlaceId), "the hidden test place is not known");
                Check(Places.Known(s).Count == 5 + sanctioned, "the map and the phone list hold the public places only", Places.Known(s).Count);

                // ---- the game's own ways of passing things on are read, not copied ----
                var listed = System.Array.Find(Events.All, e => e.street && e.listed);
                var whisper = System.Array.Find(Events.All, e => e.street && !e.listed);
                if (listed != null)
                {
                    s.streetRep = Events.StreetListRep;
                    Check(Places.IsKnown(s, Places.Of(listed)), "a listed street event appears with the street rep, as on the EVENTS page", listed.id);
                    s.streetRep = 0f;
                }
                if (whisper != null)
                {
                    Check(!Places.IsKnown(s, Places.Of(whisper)), "a word-of-mouth event is not known before it is passed on", whisper.id);
                    Events.Hear(s, whisper, "the self-test");
                    Check(Places.IsKnown(s, Places.Of(whisper)), "and is known once the game passes it on (Events.Hear)");
                }
                var jp = Clubs.ById("japanese");
                Clubs.Invite(s, jp, "self-test");
                Check(Places.IsKnown(s, Places.Of(jp)), "a club that asked the player in is known");
                Check(!Places.Learned(s, "club:japanese"), "and that came from the club's own state, not from the saved set");

                // ---- the saved set ----
                Places.lastHeard = null;
                int logWas = s.calendarLog.Count;
                Check(Places.Learn(s, Places.TestPlaceId, "a friend"), "learning the hidden place says it was new");
                Check(Places.IsKnown(s, Places.TestPlaceId) && Places.Learned(s, Places.TestPlaceId), "it is known, and in the saved set");
                Check(Places.lastHeard == "YOU HEARD ABOUT THE BACK ROOM", "the toast line is waiting", Places.lastHeard);
                Check(s.calendarLog.Count == logWas + 1 && s.calendarLog[s.calendarLog.Count - 1].Contains("a friend"),
                      "the diary has the line, with who said it");
                var rec = s.knownPlaces.Find(k => k.id == Places.TestPlaceId);
                Check(rec != null && rec.day == 3 && rec.reason == "a friend", "saved with the day and the reason");
                int n = s.knownPlaces.Count;
                Check(!Places.Learn(s, Places.TestPlaceId, "again") && s.knownPlaces.Count == n, "learning it twice writes nothing");
                Check(!Places.Learn(s, "dealer", "x") && s.knownPlaces.Count == n, "a public place is never written to the set");
                Check(!Places.Learn(s, "no-such-place", "x") && s.knownPlaces.Count == n, "an unknown id is refused");
                Check(!Places.Learn(null, Places.TestPlaceId, "x"), "a null career is refused, nothing thrown");
                var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                Check(Places.IsKnown(back, Places.TestPlaceId) && back.knownPlaces.Count == n, "the set survives a save and a load", back.knownPlaces.Count);

                // ---- at the lot ----
                var lot = new LifeState { day = 1, slotIndex = LifeRules.NightSlot };
                for (int d = 1; d <= 7 && Clubs.MeetingAt(lot.day, lot.slotIndex).Count == 0; d++) lot.day = d;
                var meeting = Clubs.MeetingAt(lot.day, lot.slotIndex);
                if (meeting.Count > 0)
                {
                    Places.lastHeard = null;
                    Clubs.ArrivedAtLot(lot);
                    bool all = true;
                    foreach (var c in meeting) if (!c.elite && !Places.IsKnown(lot, Places.Of(c))) all = false;
                    Check(all, "a club seen meeting at the lot is known from then on", meeting[0].id);
                    int was = lot.knownPlaces.Count;
                    Clubs.ArrivedAtLot(lot);
                    Check(lot.knownPlaces.Count == was, "a second arrival the same night adds nothing", lot.knownPlaces.Count);
                }
                else Check(false, "a club meets on a night of the first week");

                // ---- v31: a career from before the house menu ----
                var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":30,\"day\":50}");
                Places.lastHeard = null;
                LifeSimManager.Migrate(old);
                int ordinary = 0, ordinaryKnown = 0;
                bool eliteKnown = false;
                foreach (var c in Clubs.All)
                {
                    if (c.elite) { eliteKnown |= Places.IsKnown(old, Places.Of(c)); continue; }
                    ordinary++;
                    if (Places.IsKnown(old, Places.Of(c))) ordinaryKnown++;
                }
                Check(old.saveVersion == 31 && old.saveVersion == new LifeState().saveVersion, "a v30 save is stamped v31, the current version", old.saveVersion);
                Check(ordinaryKnown == ordinary && !eliteKnown,
                      "it knows every ordinary club (the paper printed them) and not the elite one", ordinaryKnown + "/" + ordinary);
                Check(Places.lastHeard == null, "and nothing is toasted for it");
                string once = JsonUtility.ToJson(old);
                LifeSimManager.Migrate(old);
                Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing");
                var born = new LifeState();
                Check(born.saveVersion == 31 && born.knownPlaces != null && born.knownPlaces.Count == 0,
                      "a new career is born at v31 with nothing learned", born.saveVersion);
                LifeSimManager.MigrateToHouseMenu(null);
                Check(true, "the step throws nothing on a null");

                // ---- the switch ----
                var row = LabSwitches.Rows().Find(r => r.id == "homemenu");
                Check(row != null && row.Present && row.Default, "LAB has the HOUSE MENU row, NEW by default", row != null ? row.name : "none");
            }
            finally
            {
                Places.lastHeard = heardWas;
                Duty.lastNotice = noticeWas;
            }
        }
    }
}

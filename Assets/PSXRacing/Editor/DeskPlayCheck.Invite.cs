using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>FROM THE INVITATION TO THE RACE (owner, 12-30: "I received a Blacklist invitation, but could not find a website to see
    /// rankings or call for challenges"), walked as a player walks it, once with a pad, once with the keys and once with a finger on the
    /// modelled computer: the house, the desk, the mail, the letter, the dial-up, the list, CHALLENGE, TO THE RACE, and with the pad the
    /// race itself up to GO. PSX_DESKSHOTS_PLAYONLY=invite, started by LifePc148.PlayInvite.</summary>
    public partial class DeskPlayRunner
    {
        /// <summary>The arrow keys, Enter, Esc and Tab in place of the pad's cross, A, B and Y.</summary>
        bool byKeys;
        static Key KeyFor(GamepadButton b) => b switch
        {
            GamepadButton.DpadUp => Key.UpArrow, GamepadButton.DpadDown => Key.DownArrow, GamepadButton.DpadLeft => Key.LeftArrow, GamepadButton.DpadRight => Key.RightArrow,
            GamepadButton.South => Key.Enter, GamepadButton.East => Key.Escape, _ => Key.Tab,
        };

        static void Invited()
        {
            S.playerJob = ""; S.clubs.Clear(); S.evEntries.Clear(); S.bookings.Clear(); S.dutyLog.Clear(); S.mail.Clear();
            S.blChallenge = null; S.blInvited = false; S.blNews?.Clear();
            Blacklist.SeedBoard(S);
            S.streetRep = Blacklist.InviteRep + 1f; S.slotIndex = LifeRules.AfternoonSlot; S.lastRaceDay = 0;
            if (S.ActiveCar != null) { S.ActiveCar.fuel = 100f; S.ActiveCar.faults.Clear(); }
            S.pcVisited.Clear(); S.pcVisited.Add("web"); S.pcVisited.Add("dealer"); S.pcVisited.Add("ranks");
            S.pcBootDay = 0;
            Ok(Blacklist.CheckInvite(S) == Blacklist.InviteHead, "(the invitation is in the mail)");
            Duty.lastNotice = null;
            LifeSimManager.Save();
        }

        IEnumerator Invite()
        {
            DontDestroyOnLoad(gameObject);
            if (keys == null) keys = InputSystem.AddDevice<Keyboard>();
            hardStop = Time.realtimeSinceStartup + 1500f;
            foreach (string hand in new[] { "keys", "finger", "pad" })
            {
                bool finger = hand == "finger"; byKeys = hand == "keys";
                DeskShots.Say("-- the invitation, " + (finger ? "a finger" : byKeys ? "the keys" : "a pad"));
                Call("PcShutDown"); yield return Frames(4);
                Invited();
                LifeHomeScreen.PcOnline = false; DeskSet.Boots = true; PcModel.On = true;
                Call("LookAtNow"); Go("main"); yield return Frames(8);
                IEnumerator Do(string name, bool onScreen)
                {
                    if (!finger) { navFrom = Sel(); yield return PadPress(name); yield break; }
                    if (onScreen) yield return Tap(OnGlass(null, name, 0.5f)); else yield return TapOn(name);
                    yield return Frames(4);
                }
                Devices.DeviceStage stage = null;
                IEnumerator Still() { yield return null; for (int i = 0; i < 400 && stage != null && stage.Moving; i++) yield return null; yield return Frames(4); }

                // 1. the house: COMPUTER
                yield return Do("Btn_COMPUTER", false);
                yield return Until(() => Get<bool>("deviceUp") && Find("PcBoot") == null, 20f);
                stage = Get<Devices.DeviceStage>("deviceStage");
                Ok(Get<string>("tab") == "computer" && stage != null, "1. COMPUTER: he sits at it, it has booted", Get<string>("tab"));
                yield return Still();
                // 2. lean back, the mail
                if (finger)
                {
                    // (a finger has no B: the letters beside the monitor, or the mail's own small button where they are out of the picture)
                    yield return Until(() => Find("Btn_desk_mail") != null || Find("Btn_device_mail") != null, 3f);
                    string mail = Find("Btn_desk_mail") != null ? "Btn_desk_mail" : "Btn_device_mail";
                    Ok(Find(mail) != null, "   the mail can be tapped from the screen", mail);
                    yield return Do(mail, false);
                }
                else
                {
                    if (stage != null && !stage.Leaned) { yield return Press(GamepadButton.East); yield return Still(); }
                    yield return Do("Btn_desk_mail", false);
                }
                yield return Frames(4);
                var letter = Get<MailItem>("mailOpen");
                Ok(Get<string>("tab") == "mail" && letter != null && letter.subject == Blacklist.InviteHead, "2. MAIL: the invitation lies on top", letter != null ? letter.subject : Get<string>("tab"));
                Ok(TextUp(t => t.Contains(Blacklist.SiteName) && t.Contains(Blacklist.SiteShort) && t.Contains(KolNet.Name)), "   it names the page, its address and the way there");
                Ok(TextUp(t => t == "OPEN THE SITE"), "   and has OPEN THE SITE");
                if (!finger) EveryButton("   the letter");
                // 3. the page, by itself: dial-up and all
                yield return Do("Btn_mail_act", false);
                float t0 = Time.realtimeSinceStartup;
                yield return Until(() => Get<bool>("deviceUp") && TextUp(t => t.StartsWith("Connect To ")), 12f);
                Ok(!LifeHomeScreen.PcOnline && TextUp(t => t == "Connect To " + KolNet.Name), "3. OPEN THE SITE: the computer, it dials");
                yield return Until(() => LifeHomeScreen.PcOnline && Up() == "ranks", 15f);
                yield return Still();
                Ok(LifeHomeScreen.PcOnline && Up() == "ranks" && S.pcVisited[0] == "ranks", "   and the list comes up", Up() + ", " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " s");
                Ok(TextUp(t => t.StartsWith("You are #" + Blacklist.PlayerRank(S) + ". Next up: ")) && Find("Btn_rank_challenge") != null, "   he is on it, over the names it says who is next, with CHALLENGE");
                Picture(stage, "invite_list_" + hand);
                // 4. the challenge
                string above = Blacklist.Above(S).alias;
                yield return Do("Btn_rank_challenge", true);
                yield return Frames(6);
                Ok(S.blChallenge != null && S.blChallenge.Live && S.blChallenge.alias == above && !S.blChallenge.incoming, "4. CHALLENGE: the series is on", above);
                Ok(Find("Btn_rank_race") != null && TextUp(t => t.Contains("YOUR SERIES WITH " + above)), "   TO THE RACE stands there now", Up());
                if (!finger) Ok(Sel() == "Btn_rank_race", "   and the cursor stands on it", Sel());
                // 5. its page, and back the way he came
                yield return Do("Btn_rank_race", true);
                yield return Frames(6);
                Ok(Get<string>("tab") == "rivals" && Find("Btn_BL_RACE") != null, "5. TO THE RACE: the race's page", Get<string>("tab"));
                if (!finger) EveryButton("   the race's page");
                if (finger) { var back = Find("Btn_<  BACK"); Ok(back != null, "   it has a BACK"); if (back != null) yield return Tap(At(back)); }
                else yield return Press(GamepadButton.East);
                yield return Until(() => Get<bool>("deviceUp"), 10f); yield return Still();
                Ok(Get<string>("tab") == "computer" && Up() == "ranks", "   BACK is the computer, the list on it", Get<string>("tab") + ", " + Up());
                yield return Do("Btn_rank_race", true);
                yield return Frames(6);
                // from the house too
                Go("main"); yield return Frames(6);
                Ok(TextUp(t => Dash(t).Contains("CALL-OUT") && t.Contains(above)), "   MAIN has the call-out as well");
                Go("rivals"); yield return Frames(6);
                if (Blacklist.AwaitingYourPick(S))
                {
                    yield return Do("Btn_BL_RACE", false); yield return Frames(4);
                    var road = FindObjectsByType<Button>().Where(b => b.isActiveAndEnabled && b.name.StartsWith("Btn_ROAD_")).Select(b => b.name).FirstOrDefault();
                    Ok(Get<string>("tab") == "rivalroad" && road != null, "   PICK THE ROAD", Get<string>("tab"));
                    if (road != null) yield return Do(road, false);
                    yield return Frames(4);
                }
                Ok(Get<string>("tab") == "rivals" && !Blacklist.AwaitingYourPick(S) && Find("Btn_BL_RACE") != null && Find("Btn_BL_RACE").GetComponent<Button>().interactable,
                   "6. RACE 1 OF " + Blacklist.SeriesRaces + " can be pressed", TrackCatalog.At(Blacklist.SeriesTrack(S)).name);
                if (hand != "pad") continue;

                // (without a graphics device the first frame a race draws hangs the editor: no camera is on when it starts)
                bool dark = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
                void Off(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
                { foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false; }
                if (dark) UnityEngine.SceneManagement.SceneManager.sceneLoaded += Off;
                yield return Do("Btn_BL_RACE", false);
                if (Asks) SkipPrompt.Up.Answer(true);
                RaceManager rm = null;
                float until = Time.realtimeSinceStartup + 300f;
                while (Time.realtimeSinceStartup < until && (rm == null || rm.playerCar == null))
                { rm = FindFirstObjectByType<RaceManager>(); if (dark && rm != null) Off(default, default); yield return null; }
                if (dark) UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Off;
                Ok(rm != null && rm.playerCar != null && RaceHandoff.RivalAlias == above, "   the race's scene is up, one against one", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ", against " + RaceHandoff.RivalAlias);
                if (rm == null) continue;
                if (dark) StartCoroutine(NoCameras());
                until = Time.realtimeSinceStartup + 300f;
                while (rm != null && rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
                Ok(rm != null && rm.State == RaceManager.RaceState.Racing, "   GO", rm != null ? rm.State.ToString() : "gone");
            }
            byKeys = false;
        }
    }
}

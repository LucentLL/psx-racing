using UnityEngine;
using PSXRacing.Devices;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// LAB "pcmodel", COMPUTER: ON THE MODEL (owner, 2026-12-15: "I generated
    /// a PC on Codex. I'd like to use the model as the interface for the
    /// Computer in-game."). NEW: the house menu's COMPUTER is shown on the
    /// modelled PC's CRT and used there. OLD: the computer fills the window,
    /// as before. Env PSX_PCMODEL=0 / 1.
    /// </summary>
    public static class PcModel
    {
        /// <summary>
        /// NEW wherever the game is played with a mouse, a keyboard or a pad.
        /// OLD on a handheld: the CRT's picture is 4:3 inside a wide phone
        /// screen (about three quarters of its height), and measured there the
        /// computer's buttons come out under a finger's width (round
        /// PCMODEL-1215's table). The row is still there to flip.
        /// </summary>
        public static bool DefaultOn => !Application.isMobilePlatform;

        static int on = -1;

        /// <summary>A property, not a field with an initialiser: the default asks the engine what it runs
        /// on, which is only allowed once the engine is up (the LAB reads this at boot, on the main thread).</summary>
        public static bool On
        {
            get
            {
                if (on < 0)
                {
                    string e = System.Environment.GetEnvironmentVariable("PSX_PCMODEL");
                    on = e == "1" || (e != "0" && DefaultOn) ? 1 : 0;
                }
                return on == 1;
            }
            set { on = value ? 1 : 0; }
        }

        /// <summary>Tools, outside play mode: lay the computer out for the CRT's canvas without building
        /// the stage (the layout check measures the canvas the CRT is fed).</summary>
        public static bool LayoutOnly;
        /// <summary>Tools, outside play mode: build the stage itself (the pictures, the size table).
        /// Without either flag a preview outside play mode keeps the full-window computer, so the
        /// existing previews go on measuring the OLD side.</summary>
        public static bool EditStage;
    }

    /// <summary>
    /// ROUND PCMODEL-1215: the COMPUTER tab on a modelled device.
    ///
    /// While the page is the computer's (or a pop-up the computer raised) and
    /// the LAB row is NEW, the house menu's canvas is on the PC's CRT
    /// (<see cref="DeviceStage"/>, <see cref="IScreenDevice"/>): the page is
    /// laid out for the CRT's 1280 x 960 feed (MenuKit.ScreenSizeOverride for
    /// the length of the rebuild, as the delivery's guide says), the house's
    /// header and tab strip are hidden (the CRT shows the computer and nothing
    /// else) and every other page puts all of it back exactly as it was.
    ///
    /// LEAVING: B / Escape walks back a level and from the desktop leaves, as
    /// before; the shoulders still walk the strip; START > SHUT DOWN; and the
    /// corner button outside the screen (a click or a tap) is the strip's MAIN.
    ///
    /// A SECOND DEVICE (the phone) is a second <see cref="IScreenDevice"/> and
    /// its own line in <see cref="DeviceFor"/>.
    /// </summary>
    public partial class LifeHomeScreen
    {
        DeviceStage deviceStage;
        /// <summary>The page on screen was laid out for the device (and, in the game, is on it).</summary>
        bool deviceUp;
        /// <summary>The prefab is not in this build: the full-window computer, said once in the log.</summary>
        bool deviceMissing;
        /// <summary>Inside a rebuild that lays the page out for the device: no header, no strip.</summary>
        static bool deviceLayout;
        Vector2 deviceOverrideWas;
        /// <summary>The computer was left for a call it made itself: coming back needs no move in.</summary>
        bool deviceQuickBack;

        /// <summary>Which device a page is shown on, or null for the window. One line a device.</summary>
        string DeviceFor(string page)
        {
            if (page == "computer" || (page == "popup" && popupReturn == "computer")) return PcModel.On ? "pc" : null;
            // "phone": the 90s mobile phone, when its model is delivered (its own LAB row).
            return null;
        }

        bool DeviceWanted()
        {
            if (canvas == null || wizard || deviceMissing || !HomeMenu.On) return false;
            if (!Application.isPlaying && !PcModel.LayoutOnly && !PcModel.EditStage) return false;
            return DeviceFor(tab) != null;
        }

        /// <summary>At the top of every rebuild, once the page is known. True when it is laid out for the device.</summary>
        bool DeviceBegin()
        {
            bool want = DeviceWanted();
            if (want) DeskFresh();
            if (want && deviceUp && deviceStage != null && deviceStage.Device != null && deviceStage.Device.Stale) DeviceLeave();
            if (want && !deviceUp) want = DeviceEnter();
            else if (!want && deviceUp) DeviceLeave();
            if (!want) { deviceQuickBack = tab == "phone" && phoneFrom == "computer" || tab == "mail"; if (tab == "main") pcLean = false; }
            deviceOverrideWas = MenuKit.ScreenSizeOverride;
            if (want)
            {
                var feed = DeviceFeed();
                MenuKit.ScreenSizeOverride = new Vector2(feed.x, feed.y);
                MenuKit.DesignHeightOverride = RetroPcDevice.DesignHeight;
                deviceLayout = true;
            }
            DeviceHouseChrome(!want);
            return want;
        }

        /// <summary>At the end of that rebuild, whatever it threw.</summary>
        void DeviceEnd(bool on)
        {
            deviceLayout = false;
            MenuKit.DesignHeightOverride = 0f;
            MenuKit.ScreenSizeOverride = deviceOverrideWas;
            if (on && deviceStage != null && deviceStage.Device != null) deviceStage.Device.Activity();
        }

        Vector2Int DeviceFeed() =>
            deviceStage != null && deviceStage.Device != null ? deviceStage.Device.FeedPixels
                                                              : RetroPcDevice.Feed;

        bool DeviceEnter()
        {
            if (PcModel.LayoutOnly)
            {
                // (tools) The canvas at the scale the CRT gives it, BEFORE the page is built: a measured
                // paragraph's height follows the canvas's scale, as it does in the game once connected.
                var was = MenuKit.ScreenSizeOverride;
                var size = RetroPcDevice.Feed;
                MenuKit.ScreenSizeOverride = new Vector2(size.x, size.y);
                MenuKit.DesignHeightOverride = RetroPcDevice.DesignHeight;
                float scale = size.y / MenuKit.DesignHeight;
                MenuKit.DesignHeightOverride = 0f;
                MenuKit.ScreenSizeOverride = was;
                var cs = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                if (cs != null) { cs.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = scale; }
                canvas.scaleFactor = scale;
            }
            else
            {
                if (deviceStage == null) deviceStage = DeviceStage.Build(transform, DeviceFor(tab));
                if (deviceStage == null)
                {
                    deviceMissing = true;
                    Debug.LogWarning("[PcModel] the PC's prefab is not in this build (Resources/" + RetroPcDevice.ResourcePath +
                                     "): the computer fills the window");
                    return false;
                }
                // The canvas's column on the CRT: the menu's own for a screen of the feed's size.
                var feed = deviceStage.Device.FeedPixels;
                var was = MenuKit.ScreenSizeOverride;
                MenuKit.ScreenSizeOverride = new Vector2(feed.x, feed.y);
                MenuKit.DesignHeightOverride = RetroPcDevice.DesignHeight;
                float column = MenuKit.DesignHeight;
                MenuKit.DesignHeightOverride = 0f;
                MenuKit.ScreenSizeOverride = was;
                // (the stage's own corner button is built for the window as it is: the override is back first)
                deviceStage.Caption = DeskCaption;
                deviceStage.Picked = DeskPicked;
                deviceStage.Arrived = DeskArrived;
                deviceStage.Enter(canvas, column, !deviceQuickBack, "<  HOUSE", DeviceBackToHouse, PcSetOn && (pcLean || PcBooting));
            }
            deviceUp = true;
            return true;
        }

        void DeviceLeave()
        {
            if (deviceStage != null) deviceStage.Leave();
            deviceUp = false;
        }

        /// <summary>The house's own chrome: on a device's screen there is only the device's page.</summary>
        void DeviceHouseChrome(bool show)
        {
            if (canvas == null) return;
            foreach (string name in new[] { "Header", "Tabs", "Scanlines" })
            {
                var t = canvas.transform.Find(name);
                if (t != null && t.gameObject.activeSelf != show) t.gameObject.SetActive(show);
            }
        }

        /// <summary>The corner button: a pop-up is answered NO, anything else is the strip's MAIN.</summary>
        void DeviceBackToHouse()
        {
            if (tab == "popup") { ClosePopup(false); return; }
            pcStart = false;
            pcStartSub = "";
            pcLean = false;
            buyTarget = null;
            confirmNewGame = false;
            tab = "main";
            Rebuild();
        }

        /// <summary>Every frame: the LAB row flipped under the page.</summary>
        void TickDevice()
        {
            if (canvas == null || wizard || tabButtons.Count == 0 || OverUp) return;
            if (DeviceWanted() != deviceUp) Rebuild();
        }
    }
}

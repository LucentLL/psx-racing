using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.Devices
{
    /// <summary>
    /// A MODELLED DEVICE WITH A SCREEN that one of the game's menus is shown
    /// on and used through (owner, 2026-12-15: "I generated a PC on Codex. I'd
    /// like to use the model as the interface for the Computer in-game. I plan
    /// to make a 90s mobile phone as well.").
    ///
    /// This is everything the stage (<see cref="DeviceStage"/>) and a menu
    /// need to know about a device: its prefab's root, how big its picture is
    /// in pixels, where the camera stands, how the canvas is put on its screen
    /// and taken off, where a ray meets the screen, and its own way back. The
    /// home computer is <see cref="RetroPcDevice"/>; a phone is a second class
    /// like it and a second line in <see cref="ScreenDevices.Create"/>.
    /// </summary>
    public interface IScreenDevice
    {
        /// <summary>"pc", "phone".</summary>
        string Id { get; }
        /// <summary>The instantiated prefab.</summary>
        GameObject Root { get; }
        /// <summary>The feed: the menu's canvas is drawn at this many pixels and shown on the screen mesh.</summary>
        Vector2Int FeedPixels { get; }
        /// <summary>Where the camera starts its move in from (the whole device on the desk), for a window of this shape.</summary>
        void RestPose(float aspect, out Vector3 position, out Quaternion rotation, out float verticalFov);
        /// <summary>Where the camera stands while the screen is used. The stage sets the field of view (the screen as large as the window allows).</summary>
        void UsePose(out Vector3 position, out Quaternion rotation);
        /// <summary>World points that must all stay in the frame while the screen is used: the screen's whole face.</summary>
        void FacePoints(List<Vector3> into);
        /// <summary>Metres of the housing kept in view round the face on every side (the bezel).</summary>
        float BezelMargin { get; }
        bool Connected { get; }
        /// <summary>The picture's shape was changed under the connected canvas (a LAB row): leave and enter again.</summary>
        bool Stale { get; }
        /// <summary>The camera that draws the canvas for the screen while connected, when the device uses one
        /// (outside play mode a tool renders it by hand). Null otherwise.</summary>
        Camera FeedCamera { get; }
        /// <summary>Show this root canvas on the screen and map pointers on the screen into it.</summary>
        void Connect(Canvas canvas, Camera viewer, float designHeight);
        /// <summary>Give the canvas back as it was and switch the screen off.</summary>
        void Disconnect();
        /// <summary>Where a ray meets the screen, in the picture's own coordinates (0 to 1 from the bottom left;
        /// outside that range the ray is on the glass round the picture). False when it misses the screen.</summary>
        bool ScreenUV(Ray ray, out Vector2 uv);
        /// <summary>A page was drawn (a disk lamp, a backlight).</summary>
        void Activity();
        /// <summary>The device's own modelled controls (keys, buttons) listen, or not.</summary>
        void SetControls(bool on);
        /// <summary>The device's own way back was used (a power switch, a hang-up key). The menu decides what it does.</summary>
        event System.Action BackPressed;
        /// <summary>A plain lit material from the device's own set, for the stage's desk top: its shader
        /// variant is in the build because the prefab wears it (no shader looked up by name at run time).</summary>
        Material PlainLit { get; }
    }

    /// <summary>The devices the game has. One line a device.</summary>
    public static class ScreenDevices
    {
        /// <summary>Instantiate a device's prefab under <paramref name="parent"/>. Null when its prefab is not in this build.</summary>
        public static IScreenDevice Create(string id, Transform parent)
        {
            switch (id)
            {
                case "pc": return RetroPcDevice.Create(parent);
                // case "phone": return RetroPhoneDevice.Create(parent);   // the 90s mobile phone, when its model is delivered
                default: return null;
            }
        }
    }
}

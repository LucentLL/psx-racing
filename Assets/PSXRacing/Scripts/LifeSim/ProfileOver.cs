using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>The player's own page over the pause menu (owner, 2026-12-31, slide 7: "accessible from main menu, pause menu, or computer"): the house's page
    /// alone, on a canvas over the menu it was opened from, which waits under it. BACK, B and ESC go back to that menu.</summary>
    public sealed class ProfileOver : MonoBehaviour, ISpotHost
    {
        static ProfileOver now;
        LifeHomeScreen page;
        System.Action after;
        int shut = -1;

        public static bool IsOpen => now != null && now.page != null;
        /// <summary>The frame it closed in: the press that closed it is not the pause menu's as well.</summary>
        public static bool HasKeys => now != null && (now.page != null || now.shut == Time.frameCount);
        /// <summary>A career, and the page is on.</summary>
        public static bool Offered => LifeHomeScreen.ProfileOn && Edition.HasCareer && !ArcadeMode.Active && RaceHandoff.FromLifeSim && LifeSimManager.HasSave;

        public static void Open(Transform on, int order, System.Action back)
        {
            if (now == null) now = new GameObject("ProfileOver").AddComponent<ProfileOver>();
            if (now.page != null) return;
            now.after = back;
            now.page = LifeHomeScreen.AtSpot(now, now.transform, order, "profile", null, null);
        }

        public static void Shut() { if (IsOpen) now.Close("main"); }

        public void Close(string to)
        {
            if (page != null) Destroy(page.gameObject);
            page = null;
            shut = Time.frameCount;
            after?.Invoke();
        }
        public void TestDrive(Viewing v) { }
        public void Say(string line) { }
    }
}

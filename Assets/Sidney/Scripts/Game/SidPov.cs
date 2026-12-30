using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The point of view update: how the game is played and seen.
    ///
    /// The game is played with point and click: the cursor stays free while you play.  A click on the ground walks you
    /// there (SidClickMove finds the way round walls and furniture), a click on a person or a thing walks up to it and
    /// uses it, holding the button down keeps you walking after the pointer.  The keyboard still works: W A S D walk,
    /// E uses, Space jumps.
    ///
    /// There are exactly two camera views (<see cref="ViewMode"/>), switched with C, the HUD's View button or
    /// Settings ▸ Controls ▸ Camera view:
    /// * <b>Follow</b> (the HUD offers "Town view"): the everyday camera.  It looks down on you from above, from the
    ///   front as you come out of a door, and keeps you in plain view as you walk and drive: it looks over or round
    ///   houses and trees rather than through them (SidCamera.ClickView, SidCameraSight).
    /// * <b>Town Overview</b>: a free camera high over the town (SidTownOverview).  Pan, turn and zoom to look round
    ///   Sidney Harbour while your character stands still where you left it; going back to Follow brings the camera
    ///   back down to you.
    ///
    /// (Automated runs — tours and audits written before this update — keep the old keyboard and mouse-look camera
    /// unless they ask for point and click with -sidneyClickMove; players never see it.)</summary>
    public static class SidPov
    {
        /// <summary>The look of the Follow view.</summary>
        public sealed class View
        {
            public string name, about;
            /// <summary>Degrees the camera looks down, metres it stands back from the player, its lens.</summary>
            public float pitch, distance, fov;
        }

        /// <summary>The two camera views, in the order C and the View button step through them.</summary>
        public enum ViewMode { Follow, TownOverview }

        /// <summary>Follow: from a little above, keeping you in plain view as you walk.</summary>
        public static readonly View Follow = new View { name = "Follow", about = "Follows you as you walk", pitch = 26, distance = 6.5f, fov = 55 };
        /// <summary>The names the HUD, the controls list and Settings show, by <see cref="ViewMode"/>.</summary>
        public static readonly string[] ViewNames = { "Follow", "Town Overview" };
        /// <summary>The wheel's zoom on the Follow view (Settings.viewZoom).</summary>
        public const float MinZoom = 0.6f, MaxZoom = 1.6f;

        static int forced = -1;       // -1 not looked at yet, 0 the player (point and click), 1 classic (automated runs), 2 point and click (asked for)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { forced = -1; useFrame = -1; ViewChanged = null; }

        /// <summary>Point and click play (the cursor free, the camera overhead).  Always true for players; only automated
        /// runs written for the old controls get the classic mouse-look camera (see the class summary).</summary>
        public static bool Click
        {
            get
            {
                if (forced < 0)
                {
                    var args = Environment.GetCommandLineArgs();
                    forced = args.Contains("-sidneyTutorialAudit") || args.Contains("-sidneySlideTourAudit") || args.Contains("-sidneyClickMove") || args.Contains("-sidneyClickMoveAudit") || args.Contains("-sidneyTownOverviewAudit") || args.Contains("-sidneyCameraSightAudit") || args.Contains("-sidneyShopSignAudit") ? 2 : SidAccount.Automated ? 1 : 0;
                }
                return forced != 1;
            }
        }

        /// <summary>The cursor for a game mode: locked and hidden only for the automated runs' classic camera.</summary>
        public static void ApplyCursor(SidGame.GameMode mode)
        {
            bool locked = mode == SidGame.GameMode.Play && !Click;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ------------------------------------------------------------ the two camera views
        /// <summary>The view on screen now.</summary>
        public static ViewMode Current => SidTownOverview.Active ? ViewMode.TownOverview : ViewMode.Follow;
        public static string CurrentName => ViewNames[(int)Current];
        /// <summary>Raised when the view changes (the HUD's View button shows its name).</summary>
        public static event Action ViewChanged;
        internal static void RaiseViewChanged() => ViewChanged?.Invoke();

        /// <summary>Show this view.  Town Overview only opens from play, on foot and outdoors (SidTownOverview.Blocked
        /// says why not, as a notification); Follow brings the camera back to the player.  False when it couldn't.</summary>
        public static bool SetView(ViewMode view, bool announce = true)
        {
            if (view == Current) return true;
            bool ok = view == ViewMode.TownOverview ? SidTownOverview.Enter() : SidTownOverview.Exit();
            if (ok && announce) SidHUD.I?.Toast("Camera view: " + CurrentName, SidUI.Sea, 2f);
            return ok;
        }
        /// <summary>C, or the HUD's View button: the other view.</summary>
        public static void CycleView() => SetView(Current == ViewMode.Follow ? ViewMode.TownOverview : ViewMode.Follow);

        // ------------------------------------------------------------ "use" without the E key
        static int useFrame = -1;
        /// <summary>A click on the HUD's prompt stands in for the E key during the whole of the next frame, so every
        /// script that listens for E (the player, a car, the boat, a taxi) hears it the same way whatever order they run in.</summary>
        public static void PressUse() { if (Click) useFrame = Time.frameCount + 1; }
        public static bool UsePulse => Time.frameCount == useFrame;

        /// <summary>Wording for hints that name the controls: one way to say it for point and click ("click on it"),
        /// one for the classic controls ("press E").</summary>
        public static string Text(string pointing, string classic) => Click ? pointing : classic;

        /// <summary>The pointer is over a button or panel: a click there is for the interface, not for walking.</summary>
        public static bool PointerOverUI => EventSystem.current && EventSystem.current.IsPointerOverGameObject() || SidPhone.PointerOver;
    }
}

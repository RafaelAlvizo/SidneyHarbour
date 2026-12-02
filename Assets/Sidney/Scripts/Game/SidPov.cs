using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>The point of view update: how the game is played and seen.
    ///
    /// Point and click (the default): the cursor stays free while you play.  A click on the ground walks you there
    /// (SidClickMove finds the way round walls and furniture), a click on a person or a thing walks up to it and uses
    /// it, holding the button down keeps you walking after the pointer, and the camera looks down on you from above in
    /// one of the <see cref="Views"/> (C, the HUD's View button or Settings ▸ Controls switch between them, so they can
    /// be compared while playing).  The keyboard still works: W A S D walk, E uses, Space jumps.
    ///
    /// Classic: the keyboard and mouse controls from before this update (mouse look with the cursor locked, the camera
    /// behind your shoulder, first person with C), one switch away in Settings ▸ Controls.
    ///
    /// Automated runs (tours and audits) keep the classic controls they were written for unless they ask for the new
    /// ones with -sidneyClickMove (the click-move audit does).</summary>
    public static class SidPov
    {
        /// <summary>One way of looking down on the player in point and click play.</summary>
        public sealed class View
        {
            public string name, about;
            /// <summary>Degrees the camera looks down, metres it stands back from the player, its lens.</summary>
            public float pitch, distance, fov;
            /// <summary>The view glides round behind the way you walk instead of keeping its compass direction.</summary>
            public bool follow;
            /// <summary>Compass directions the view settles to when it is chosen (0 = any; 90 = the four diagonals).</summary>
            public float corner;
        }

        public static readonly View[] Views =
        {
            new View { name = "Overhead", about = "From above, not too high: the easiest to follow", pitch = 48, distance = 11.5f, fov = 50 },
            new View { name = "Bird's eye", about = "Higher and steeper: more of the street around you", pitch = 64, distance = 15.5f, fov = 50 },
            new View { name = "Low angle", about = "Closer and lower: more of the town ahead of you", pitch = 34, distance = 8.5f, fov = 52 },
            new View { name = "Follow", about = "Glides round behind you as you walk", pitch = 26, distance = 6.5f, fov = 55, follow = true },
            new View { name = "Storybook", about = "A flat model-village look from a corner", pitch = 42, distance = 22f, fov = 28, corner = 90 },
        };
        public const float MinZoom = 0.6f, MaxZoom = 1.6f;

        static int forced = -1;       // -1 not looked at yet, 0 the player's setting, 1 classic (automated runs), 2 point and click (asked for)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { forced = -1; useFrame = -1; ViewChanged = null; }

        /// <summary>Point and click play (the cursor free, the camera overhead) rather than the classic controls.</summary>
        public static bool Click
        {
            get
            {
                if (forced < 0)
                {
                    var args = Environment.GetCommandLineArgs();
                    forced = args.Contains("-sidneyClickMove") || args.Contains("-sidneyClickMoveAudit") ? 2 : SidAccount.Automated ? 1 : 0;
                }
                return forced == 2 || (forced == 0 && SidSave.Settings.clickMove);
            }
        }

        /// <summary>Settings: play with point and click (true) or the classic keyboard and mouse controls.</summary>
        public static void SetClick(bool on)
        {
            SidSave.Settings.clickMove = on;
            if (forced > 0) forced = on ? 2 : 1;          // (an automated run that switches mode means it)
            if (SidPlayer.I) SidPlayer.I.Click.Stop();
            if (SidGame.I) ApplyCursor(SidGame.I.Mode);
            if (SidCamera.I)
            {
                // back to the classic controls: the camera goes back behind your shoulder (the mouse takes it from there)
                if (!on) { SidCamera.I.pitch = 14; SidCamera.I.distance = 4.2f; }
                SidCamera.I.Snap();
            }
        }

        /// <summary>The cursor for a game mode: locked and hidden only while playing with the classic controls.</summary>
        public static void ApplyCursor(SidGame.GameMode mode)
        {
            bool locked = mode == SidGame.GameMode.Play && !Click;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ------------------------------------------------------------ camera views
        public static int ViewIndex => Mathf.Clamp(SidSave.Settings.cameraView, 0, Views.Length - 1);
        public static View Current => Views[ViewIndex];
        /// <summary>Raised when another view is chosen (the HUD's View button shows its name).</summary>
        public static event Action ViewChanged;

        public static void SetView(int index, bool announce = true)
        {
            index = ((index % Views.Length) + Views.Length) % Views.Length;
            SidSave.Settings.cameraView = index;
            var v = Views[index];
            // a corner view settles on the nearest diagonal, so streets run across the screen corner to corner
            if (v.corner > 0 && SidCamera.I) SidCamera.I.TurnTo(Mathf.Round((SidCamera.I.yaw - v.corner / 2) / v.corner) * v.corner + v.corner / 2);
            if (announce) SidHUD.I?.Toast("Camera view: " + v.name + "  ·  " + v.about, SidUI.Sea, 2.5f);
            ViewChanged?.Invoke();
        }
        /// <summary>C, or the HUD's View button: the next view (remembered with the other settings).</summary>
        public static void CycleView() { SetView(ViewIndex + 1); SidSave.SaveSettings(); }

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
        public static bool PointerOverUI => EventSystem.current && EventSystem.current.IsPointerOverGameObject();
    }
}

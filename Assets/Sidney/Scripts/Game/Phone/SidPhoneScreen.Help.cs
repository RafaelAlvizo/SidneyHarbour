using System.Collections.Generic;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>Help, inside the phone: two buttons, drawn as the home screen's apps are and on the same grid.  Command controls
    /// opens the controls window; Play game tutorial plays Summer's slides from the first (SidSlideTour.StartFromTown).</summary>
    public sealed partial class SidPhoneScreen
    {
        // (their pictures are in Firebase Storage; the last name is the game's own picture that stands in until one has arrived)
        internal static readonly (string id, string label, string color, string picture, string standIn)[] HelpItems =
        {
            ("controls", "Command controls", "blue", "images/ui/phone/img-controls.png", "help"),
            ("tutorial", "Play game tutorial", "yellow", "images/ui/phone/img-tutorial.png", "wave"),
        };

        List<VisualElement> BuildHelpApp(VisualElement screen)
        {
            var parts = new List<VisualElement> { T("Help", "t-h5 help__title", screen) };
            var grid = E("help__grid", screen, "Help buttons");
            for (int i = 0; i < HelpItems.Length; i++)
            {
                var (id, label, color, picture, standIn) = HelpItems[i];
                var slot = E("app-slot", grid, "Help " + id);
                slot.style.left = i * 155.5f;
                var app = AppTile(slot, color, out _, out var art);
                StoredPic(picture, standIn, art, "ph-pic ph-pic--contain app__art-pic");
                T(label, "t-p-lg-bold app__label app__label--two", app);
                Pressable(app, () => TapHelp(id));
                Reg("help:" + id, () => TapHelp(id));
                parts.Add(slot);
            }
            return parts;
        }

        void TapHelp(string id)
        {
            if (!open || suspended || phoneApp != "help") return;
            if (id == "controls")
            {
                // everything you can press, in one window
                CloseAll(true);
                SidWindows.Controls();
                return;
            }
            string wait = SidSlideTour.WhyNotNow();
            if (wait != null) { PhoneNote("blue", "help", "The tutorial has to wait", wait); return; }
            CloseAll(true);
            SidSlideTour.StartFromTown();
        }
    }
}

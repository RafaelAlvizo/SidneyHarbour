using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Sitting at a Harbor Arcade cabinet (Part 1 placeholder): a full-screen black screen that says
    /// "Coming soon", with a big Exit button (Esc works too).  Exit closes it, stands you up from the stool and gives
    /// the controls back.  Part 2 replaces the placeholder with the shared minigame selection menu; it keeps this
    /// entry point (<see cref="Open"/>) and the way out (<see cref="Quit"/>).</summary>
    public class SidArcadeMachine : SidMini
    {
        SidInteractable machine;
        Button exit;

        public static SidArcadeMachine Current => Active as SidArcadeMachine;
        public static bool IsOpen => Current;

        public static SidArcadeMachine Open(SidInteractable machine)
        {
            if (Active) return null;
            var go = new GameObject("Arcade machine");
            var m = go.AddComponent<SidArcadeMachine>();
            m.Show(machine);
            return m;
        }

        void Show(SidInteractable at)
        {
            machine = at;
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            var bg = SidUI.Panel(SidUI.RootRT, Color.black, null, "Arcade machine screen");
            bg.sprite = null; bg.raycastTarget = true;
            root = ((RectTransform)bg.transform).Fill();
            root.SetAsLastSibling();
            // the words, in the middle of the dark screen
            titleT = SidUI.Label(root, "Coming soon", 96, SidUI.Title, Color.white, TextAnchor.MiddleCenter, "Coming soon");
            titleT.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(40, -30), new Vector2(-40, 120));
            var glow = titleT.gameObject.AddComponent<Shadow>(); glow.effectColor = new Color(1f, 0.35f, 0.85f, 0.55f); glow.effectDistance = new Vector2(0, -4);
            subT = SidUI.Label(root, "New games are on their way to Harbor Arcade.", 30, SidUI.Bold, new Color(1, 1, 1, 0.62f), TextAnchor.MiddleCenter, "Subtitle");
            subT.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(40, -110), new Vector2(-40, -40));
            // the way out: always visible, bottom centre
            exit = SidUI.Button(root, "Exit", Quit, SidUI.Style.Primary, 32, 300, 76);
            ((RectTransform)exit.transform).At(new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(300, 76));
            var hint = SidUI.Label(root, "or press Esc", 22, SidUI.Body, new Color(1, 1, 1, 0.45f), TextAnchor.MiddleCenter, "Esc hint");
            hint.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 52), new Vector2(400, 32));
            running = true;
        }

        void Update()
        {
            // stood up some other way (a teleport, the session ending...): nothing left to show
            if (running && (!machine || !SidPlayer.I || SidPlayer.I.SeatedOn != machine)) Close();
        }

        /// <summary>Exit / Esc: close the screen, get up from the stool, walk again.</summary>
        public override void Quit()
        {
            if (!running) return;
            var player = SidPlayer.I;
            var at = machine;
            Close();
            if (player && at && player.SeatedOn == at) player.Stand();
        }

        /// <summary>Automated checks: press the Exit button as a player would.</summary>
        internal void TestExit() { if (exit) exit.onClick.Invoke(); }
        internal Button ExitButton => exit;
    }
}

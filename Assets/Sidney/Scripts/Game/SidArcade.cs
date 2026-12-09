using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbor Arcade on Beacon Avenue.  Lives on the arcade's store root, which stays active while the room
    /// below the town is switched off, and owns the <see cref="SidKind.Arcade"/> interaction: E at a cabinet seats you on
    /// its stool and opens the machine (<see cref="SidArcadeMachine"/>: the shared minigame selection menu, the same
    /// collection on every cabinet).  A machine with someone on its stool, a townsperson here or a friend online, is busy.
    /// Inside, the room is seen from its fixed view (SidLocationView, built by SidneyArcade): the cabinets themselves
    /// are clickable (SidClickProxy): a "Play" bubble floats over the one under the pointer, and a click walks you to it.</summary>
    public class SidArcade : MonoBehaviour
    {
        public static SidArcade I;
        public const string MachineId = "arcade_machine";
        public SidStore store;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Arcade] = Use;
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Arcade, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Arcade);
        }

        /// <summary>E at a machine.</summary>
        public static void Use(SidInteractable machine)
        {
            var player = SidPlayer.I;
            if (!machine || !machine.seat || !player || SidMini.Active) return;
            if (Busy(machine))
            {
                SidHUD.I?.Toast("Someone's already playing this one. Try the machine next to it!", SidUI.Coral, 3);
                return;
            }
            player.SitOn(machine);
            if (player.SeatedOn != machine) return;
            SidAudio.Play("coin", 0.6f);
            SidArcadeMachine.Open(machine);
        }

        /// <summary>The stool is taken: by us, by a townsperson, or by another player (online avatars are drawn where
        /// they sit, so anyone within a hand's width of the seat point is on it).</summary>
        public static bool Busy(SidInteractable machine)
        {
            if (machine.occupied && SidPlayer.I && SidPlayer.I.SeatedOn != machine) return true;
            var seat = machine.seat.position;
            bool Near(Vector3 p) => Vector3.ProjectOnPlane(p - seat, Vector3.up).sqrMagnitude < 0.45f * 0.45f && Mathf.Abs(p.y - seat.y) < 1.2f;
            foreach (var p in SidNetPlayer.All)
                if (p && p != SidNetPlayer.Local && p.isActiveAndEnabled && Near(p.transform.position)) return true;
            return SidNet.RemotePositions.Any(Near);
        }
    }
}

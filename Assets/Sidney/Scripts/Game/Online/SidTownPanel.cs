using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Tab: who is in your town.  It replaces the old badge at the top of the screen: the kind of town (public,
    /// private, same network), how full it is, its code with a copy button (a same-network town has none: it shows up in
    /// friends' lobbies by itself), and the players in it.  Who hosts the town
    /// is never shown (towns pass from player to player, see SidOnline's host migration).  Tab, Esc or the cross close it.</summary>
    public class SidTownPanel : MonoBehaviour
    {
        static SidTownPanel I;
        GameObject root;
        int openedFrame;
        string shown;

        public static bool IsOpen => I && I.root;

        public static void Open()
        {
            if (!I) { I = new GameObject("Sidney Town Panel").AddComponent<SidTownPanel>(); DontDestroyOnLoad(I.gameObject); }
            if (IsOpen) return;
            I.Build();
        }

        void Build()
        {
            var players = SidOnline.InSession ? SidNetPlayer.All.Where(p => p && p.IsSpawned).OrderBy(p => p.IsOwner ? 0 : 1).ThenBy(p => p.PlayerName).ToList() : null;
            string title = !SidOnline.InSession ? "Playing on your own"
                : SidOnline.IsPublic ? "Public town" : SidOnline.Kind == SidOnline.Link.Relay ? "Private town" : "Same-network town";
            string sub = SidOnline.InSession ? players.Count + " of " + SidOnline.MaxPlayers + " here" : "Nobody else is in your town";
            var body = SidUI.Modal(title, out root, 760, SidOnline.InSession ? 640 : 420, sub, SidWindows.CloseTop);
            SidWindows.Track(root);
            openedFrame = Time.frameCount;
            shown = Signature();
            var col = SidUI.VStack(body, 12); col.Fill();
            if (!SidOnline.InSession)
            {
                SidUI.Label(col, "Choose Play on the title screen to meet other players, or press P to see which friends are online and join them.", 23, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 120);
            }
            else
            {
                if (SidOnline.Kind != SidOnline.Link.Relay)
                {
                    // a same-network town announces itself (SidLanBeacon): there is no address to pass on
                    SidUI.Label(col, "Friends on your Wi-Fi or LAN see this town under Play → Same network on the title screen.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft).rectTransform.Size(0, 58);
                }
                else if (!string.IsNullOrEmpty(SidOnline.Code))
                {
                    var row = SidUI.HStack(col, 12); row.Size(0, 58);
                    var codeLabel = SidUI.Label(row, "Town code  " + SidOnline.Code, 26, SidUI.Heavy, SidUI.Sea);
                    codeLabel.rectTransform.Size(0, 56).Flex(1);
                    SidUI.Button(row, "Copy code", () =>
                    {
                        GUIUtility.systemCopyBuffer = SidOnline.Code ?? "";
                        SidHUD.I?.Toast("Copied " + SidOnline.Code + ". Friends join with it from Play on the title screen.", SidUI.Sea, 3);
                    }, SidUI.Style.Secondary, 22, 200, 56);
                }
                var view = SidUI.Scroll(col, out var list); view.Size(0, 300).Flex(0, 1);
                var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.spacing = 8; layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
                SidUI.Fit(list);
                foreach (var p in players)
                {
                    var item = SidUI.Panel(list, SidUI.Cream, SidUI.Round, "Player " + p.PlayerName);
                    ((RectTransform)item.transform).Size(0, 54);
                    var where = p.IsOwner ? "you" : !p.Visible ? "in a car or taxi" : p.Current.Has(SidNetPlayer.Interior) ? "indoors" : "in town";
                    var t = SidUI.Label(item.transform, p.PlayerName + "   ·   " + where, 23, SidUI.Bold, p.IsOwner ? SidUI.Sea : SidUI.Ink);
                    t.supportRichText = false; t.rectTransform.Fill(14);
                }
            }
            var buttons = SidUI.HStack(col, 12, 0, TextAnchor.MiddleRight); buttons.Size(0, 62);
            // friends join a Relay town by invitation, no code to pass on (SidInvites)
            bool invite = SidOnline.InSession && SidOnline.Kind == SidOnline.Link.Relay;
            if (invite) SidUI.Button(buttons, "Invite friends", () => { SidWindows.CloseTop(); SidInviteView.OpenPicker(); }, SidUI.Style.Primary, 22, 200, 60).name = "Button Invite friends";
            SidUI.Button(buttons, "People & friends · P", () => { SidWindows.CloseTop(); SidPeople.Open(); }, SidUI.Style.Secondary, 22, invite ? 250 : 300, 60);
            SidUI.Button(buttons, "Close · Tab", SidWindows.CloseTop, invite ? SidUI.Style.Secondary : SidUI.Style.Primary, 22, invite ? 170 : 200, 60);
        }

        /// <summary>What the list shows, to redraw it when someone arrives or leaves while it is open.</summary>
        static string Signature() => SidOnline.InSession
            ? SidOnline.Code + "|" + string.Join(",", SidNetPlayer.All.Where(p => p && p.IsSpawned).Select(p => p.PlayerName + (p.Visible ? "" : "~") + (p.Current.Has(SidNetPlayer.Interior) ? "^" : "")))
            : "";

        void Update()
        {
            if (!root) return;
            if (Input.GetKeyDown(KeyCode.Tab) && Time.frameCount != openedFrame && SidWindows.IsTracked(root)) { SidWindows.CloseTop(); return; }
            if (Time.frameCount % 30 == 0 && Signature() != shown && SidWindows.IsTracked(root))
            {
                SidWindows.CloseTop();
                Build();
            }
        }
    }
}

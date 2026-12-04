using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The phone's Mystery tab: the case file (team, roles, evidence), quick messages and a map ping for the
    /// team, taking over a lead whose investigator has gone, leaving; and the badges earned.</summary>
    public static class SidMysteryPhone
    {
        public static void Page(RectTransform content)
        {
            var view = SidUI.Scroll(content, out var col); view.Fill();
            var v = col.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 14; v.padding = new RectOffset(4, 4, 4, 4);
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandHeight = false; v.childForceExpandWidth = true;
            SidUI.Fit(col);
            var t = SidMystery.Team; var cs = SidMystery.Showing;

            if (t == null || t.Phase == MysPhase.Lobby || t.Phase == MysPhase.Complete)
            {
                Card(col, cs != null ? "This week: " + cs.title : "The Mystery Club", (cs != null ? cs.tagline + "\n\n" : "") +
                    (t == null ? "Maria runs the Mystery Club from the Sidney Library. Make or join a team of 2 or 3 at the club board, or right here." :
                     t.Phase == MysPhase.Lobby ? "Your team: " + string.Join(", ", t.members.Select(m => m.name + (m.ready ? " (ready)" : ""))) + "." : "Your team solved the case!"),
                    SidUI.Hex("#DCEEF0"));
                var row = SidUI.HStack(col, 12); ((RectTransform)row).Size(0, 70);
                SidUI.Button(row, t == null ? "Open the club board" : "Team and case", () => { SidPhone.Close(); MysScreens.Club(); }, SidUI.Style.Primary, 24, 340, 64);
                var lib = SidMysteryWorld.Library;
                if (lib) SidUI.Button(row, "Route to the library", () => { SidPhone.Close(); SidRoute.Start(lib.DoorPosition, "Sidney Library"); }, SidUI.Style.Secondary, 24, 340, 64);
            }
            else
            {
                Card(col, (cs != null ? cs.title : "The case") + " · " + SidMystery.PhaseLabel(t.Phase) + " · Clues " + t.ClueCount + "/3",
                    SidMystery.Goal().text ?? "", SidUI.Hex("#FFF4C9"));
                foreach (var m in t.members)
                {
                    var r = SidUI.HStack(col, 12); ((RectTransform)r).Size(0, 56);
                    var role = MysRoles.Order.FirstOrDefault(x => MysRoles.Has(m.roles, x));
                    var dot = SidUI.Icon(r, SidUI.Circle, m.roles == 0 ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(role), 40);
                    var l = SidUI.Label(r, "<b>" + MysRoles.Names(m.roles) + "</b> · " + m.name + (m.key == SidMystery.MyKey ? " (you)" : "") + (m.connected ? "" : " · away"), 24, SidUI.Body);
                    ((RectTransform)l.transform).Flex(1);
                    if (!m.connected && m.roles != 0 && m.key != SidMystery.MyKey)
                        foreach (var rr in MysRoles.Order.Where(x => MysRoles.Has(m.roles, x)))
                        { var k = (int)rr; SidUI.Button(r, "Take over " + MysRoles.Name(rr), () => SidMystery.Request(MysOp.Reassign, k), SidUI.Style.Secondary, 20, 280, 52); }
                }
                if (t.orphanRoles != 0)
                {
                    var r = SidUI.HStack(col, 12); ((RectTransform)r).Size(0, 56);
                    SidUI.Label(r, "Nobody holds the " + MysRoles.Names(t.orphanRoles) + " lead now.", 24, SidUI.Body).rectTransform.Flex(1);
                    foreach (var rr in MysRoles.Order.Where(x => MysRoles.Has(t.orphanRoles, x)))
                    { var k = (int)rr; SidUI.Button(r, "Take " + MysRoles.Name(rr), () => SidMystery.Request(MysOp.Reassign, k), SidUI.Style.Secondary, 20, 240, 52); }
                }
                if (cs != null)
                {
                    var ev = string.Join("\n", MysRoles.Order.Select(r => MysRoles.Name(r) + ": " + (MysRoles.Has(t.clues, r) ? cs.Lead(r).evidence + ". " + cs.Lead(r).evidenceNote : "not found yet")));
                    Card(col, "Evidence", ev, SidUI.Cream);
                }
                SidUI.Label(col, "Send the team a message", 24, SidUI.Title);
                var q = SidUI.HStack(col, 10); ((RectTransform)q).Size(0, 60);
                for (int i = 0; i < SidMystery.QuickLines.Length; i++) { int k = i; SidUI.Button(q, SidMystery.QuickLines[i], () => { SidMystery.Request(MysOp.Say, k); SidHUD.I?.Toast("Sent: " + SidMystery.QuickLines[k], SidUI.Lilac, 2); }, SidUI.Style.Secondary, 19, 0, 56).GetComponent<RectTransform>().Flex(1); }
                var a = SidUI.HStack(col, 12); ((RectTransform)a).Size(0, 70);
                SidUI.Button(a, "Ping my spot on their maps", () => { if (SidPlayer.I) SidNetPlayer.MysteryPing(SidPlayer.I.transform.position); SidHUD.I?.Toast("Pinged!", SidUI.Lilac, 2); }, SidUI.Style.Secondary, 22, 420, 64);
                SidUI.Button(a, "Leave the case", () => { SidMystery.Request(MysOp.Leave); SidPhone.Close(); }, SidUI.Style.Danger, 22, 280, 64);
            }
            var s = SidSave.State;
            if (s != null)
                Card(col, "Badges", s.badges.Count == 0 ? "Solve a case with the Mystery Club to earn its badge." : string.Join(" · ", s.badges) + "\nCases solved: " + s.mysteriesSolved, SidUI.Cream);
        }

        static void Card(Transform parent, string title, string text, Color c)
        {
            var p = SidUI.Panel(parent, c, SidUI.RoundLg, "Card");
            var v = p.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 8; v.padding = new RectOffset(20, 20, 16, 16);
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandHeight = false;
            var f = p.gameObject.AddComponent<ContentSizeFitter>(); f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            SidUI.Label(p.transform, title, 26, SidUI.Title);
            var l = SidUI.Label(p.transform, text, 22, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft); l.horizontalOverflow = HorizontalWrapMode.Wrap;
        }
    }
}

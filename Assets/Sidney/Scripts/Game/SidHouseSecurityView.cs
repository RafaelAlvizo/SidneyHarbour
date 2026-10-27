using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The dedicated door panel. All sections participate in layout; long player lists scroll.</summary>
    public sealed class SidHouseSecurityView : MonoBehaviour
    {
        static readonly (SidHouseAccess mode, string label, string about)[] modes =
        {
            (SidHouseAccess.Public, "Public (everyone)", "Everyone in this server can visit your home."),
            (SidHouseAccess.Friends, "Friends only", "Only players on your friends list can enter."),
            (SidHouseAccess.Selected, "Selected players", "Only the players you allow below can enter."),
            (SidHouseAccess.Private, "Private (owner only)", "Your home is just for you. Visitors cannot enter.")
        };
        readonly List<Button> options = new List<Button>();
        readonly List<(Button button, Func<SidHousePolicy, bool> read)> toggles = new List<(Button, Func<SidHousePolicy, bool>)>();
        RectTransform playerPanel;
        Text about, listTitle;
        string signature;
        float timer;

        public void Build(RectTransform body)
        {
            var col = SidUI.VStack(body, 10); col.Fill();
            Heading(col, "Privacy / access");
            for (int r = 0; r < 2; r++)
            {
                var row = SidUI.HStack(col, 12); row.Size(0, 56);
                for (int j = 0; j < 2; j++)
                {
                    var choice = modes[r * 2 + j];
                    var b = SidUI.Button(row, choice.label, () => Edit(p => p.access = choice.mode), SidUI.Style.Secondary, 23, 0, 54);
                    ((RectTransform)b.transform).Flex(1); options.Add(b);
                }
            }
            about = SidUI.Label(col, "", 21, SidUI.Body, SidUI.InkSoft); about.rectTransform.Size(0, 32);
            Heading(col, "Visitor permissions");
            var first = SidUI.HStack(col, 12); first.Size(0, 58);
            Permission(first, "Decorate", p => p.decorate, (p, v) => p.decorate = v);
            Permission(first, "Do chores", p => p.chores, (p, v) => p.chores = v);
            var second = SidUI.HStack(col, 12); second.Size(0, 58);
            Permission(second, "Use closet", p => p.closet, (p, v) => p.closet = v);
            Permission(second, "Other house interactions", p => p.other, (p, v) => p.other = v);
            var help = SidUI.Label(col, "These permissions apply to visitors. You always have full access.", 19, SidUI.Body, SidUI.InkSoft);
            help.rectTransform.Size(0, 26);
            listTitle = SidUI.Label(col, "Allowed players", 20, SidUI.Heavy, SidUI.Sage); listTitle.rectTransform.Size(0, 28);
            var panel = SidUI.Panel(col, SidUI.PaperDark, SidUI.RoundLg, "Allowed players");
            playerPanel = ((RectTransform)panel.transform).Size(0, 110).Flex(1, 1);
            var footer = SidUI.HStack(col, 14); footer.Size(0, 54);
            var saved = SidUI.Label(footer, "Saved automatically with your house.", 20, SidUI.Body, SidUI.InkSoft);
            saved.rectTransform.Flex(1); saved.GetComponent<LayoutElement>().preferredWidth = 0;
            SidUI.Button(footer, "Done", SidWindows.CloseTop, SidUI.Style.Primary, 24, 180, 52);
            Paint();
        }
        static void Heading(Transform parent, string title) => SidUI.Label(parent, title, 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 28);

        void Permission(RectTransform row, string label, Func<SidHousePolicy, bool> read, Action<SidHousePolicy, bool> write)
        {
            var card = SidUI.Panel(row, SidUI.Cream, SidUI.RoundLg, label);
            ((RectTransform)card.transform).Flex(1);
            var content = SidUI.HStack(card.transform, 10, 10); content.Fill();
            var text = SidUI.Label(content, label, 21, SidUI.Bold, SidUI.Ink);
            text.rectTransform.Flex(1); text.GetComponent<LayoutElement>().preferredWidth = 0;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 17; text.resizeTextMaxSize = 21;
            var button = SidUI.Button(content, "Off", () => Edit(p => write(p, !read(p))), SidUI.Style.Secondary, 21, 96, 40);
            toggles.Add((button, read));
        }
        void Edit(Action<SidHousePolicy> edit)
        {
            var p = SidHouseSecurity.Policy; if (p == null) return;
            p = JsonUtility.FromJson<SidHousePolicy>(JsonUtility.ToJson(p));
            edit(p); SidHouseSecurity.ChangePolicy(p); Paint();
        }
        void OnEnable() => SidHouseSecurity.Changed += Paint;
        void OnDisable() => SidHouseSecurity.Changed -= Paint;
        void Update() { if ((timer -= Time.unscaledDeltaTime) <= 0) { timer = .5f; Paint(); } }

        void Paint()
        {
            var p = SidHouseSecurity.Policy; if (p == null || !about) return;
            for (int i = 0; i < options.Count; i++) { SidUI.SetChoice(options[i], modes[i].mode == p.access); options[i].interactable = !SidHouseSecurity.Busy; }
            about.text = modes.First(m => m.mode == p.access).about;
            foreach (var t in toggles)
            {
                bool on = t.read(p); SidUI.SetChoice(t.button, on);
                t.button.interactable = !SidHouseSecurity.Busy;
                t.button.GetComponentInChildren<Text>().text = on ? "On" : "Off";
            }
            var people = SidHouseSecurity.PlayerList();
            var key = p.access + "|" + string.Join(";", people.Select(e => e.id + e.name + p.allowed.Exists(a => a.id == e.id)));
            if (key == signature) return;
            signature = key; SidUI.Clear(playerPanel);
            listTitle.text = p.access == SidHouseAccess.Selected ? "Allowed players" : "Your welcome list";
            if (p.access != SidHouseAccess.Selected || people.Count == 0)
            {
                var t = SidUI.Label(playerPanel, p.access != SidHouseAccess.Selected
                    ? "Choose Selected players to manage individual visitors. Your list is remembered when you change privacy."
                    : "Friends and players in this server appear here. Your choices stay saved when they leave.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter);
                t.rectTransform.Fill(20); return;
            }
            var scroll = SidUI.Scroll(playerPanel, out var content); scroll.Fill(10);
            var stack = content.gameObject.AddComponent<VerticalLayoutGroup>(); stack.spacing = 8;
            stack.childControlWidth = stack.childControlHeight = true; stack.childForceExpandWidth = true; stack.childForceExpandHeight = false;
            SidUI.Fit(content);
            foreach (var person in people)
            {
                var entry = person; bool allowed = p.allowed.Exists(a => a.id == entry.id);
                var row = SidUI.HStack(content, 12, 8); row.Size(0, 58);
                SidUI.Monogram(row, entry.name, 40, SidUI.SoftTint(entry.id));
                var n = SidUI.Label(row, entry.name, 23, SidUI.Bold, SidUI.Ink); n.supportRichText = false;
                n.rectTransform.Flex(1); n.GetComponent<LayoutElement>().preferredWidth = 0;
                n.resizeTextForBestFit = true; n.resizeTextMinSize = 17; n.resizeTextMaxSize = 23;
                var b = SidUI.Button(row, allowed ? "Allowed" : "Allow", () => Edit(policy =>
                {
                    policy.allowed.RemoveAll(a => a.id == entry.id);
                    if (!allowed) policy.allowed.Add(new SidPlayerRef { id = entry.id, name = entry.name });
                }), SidUI.Style.Secondary, 21, 144, 44);
                SidUI.SetChoice(b, allowed);
            }
        }
    }
}

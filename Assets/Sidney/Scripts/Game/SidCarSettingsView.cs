using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Car security window (SidCarSettings.Open): access choices and the player list, kept current
    /// while players come and go.</summary>
    public sealed class SidCarSettingsView : MonoBehaviour
    {
        readonly List<Button> choices = new List<Button>();
        Text about, listTitle;
        RectTransform listArea;
        string shown;
        float refresh;

        public void Build(RectTransform body)
        {
            var col = SidUI.VStack(body, 14); col.Fill();
            SidUI.Label(col, "Driving access", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            var row = SidUI.HStack(col, 12); row.Size(0, 66);
            foreach (var o in SidCarSettings.Options)
            {
                var access = o.access;
                var b = SidUI.Button(row, o.name, () => { SidCarSettings.SetAccess(access); Paint(); }, SidUI.Style.Secondary, 23, 0, 62);
                ((RectTransform)b.transform).Flex(1);
                choices.Add(b);
            }
            about = SidUI.Label(col, "", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            about.rectTransform.Size(0, 34);
            listTitle = SidUI.Label(col, "", 20, SidUI.Heavy, SidUI.Sage);
            listTitle.rectTransform.Size(0, 30);
            var panel = SidUI.Panel(col, SidUI.PaperDark, SidUI.RoundLg, "Players");
            listArea = ((RectTransform)panel.transform).Size(0, 120).Flex(1, 1);
            var foot = SidUI.HStack(col, 16); foot.Size(0, 64);
            var note = SidUI.Label(foot, "Changes are saved straight away.  Passengers are always welcome.", 20, SidUI.Body, SidUI.InkSoft);
            note.rectTransform.Size(0, 60).Flex(1);
            note.GetComponent<LayoutElement>().preferredWidth = 0;
            SidUI.Button(foot, "Done", SidWindows.CloseTop, SidUI.Style.Primary, 26, 240, 60);
            Paint();
        }

        void Paint()
        {
            var access = painted = SidSave.State.carAccess;
            for (int i = 0; i < choices.Count; i++) SidUI.SetChoice(choices[i], SidCarSettings.Options[i].access == access);
            about.text = SidCarSettings.Options.First(o => o.access == access).about;
            shown = null;
            RebuildList();
        }
        SidCarAccess painted;

        void Update()
        {
            if (SidSave.State.carAccess != painted) { Paint(); return; }
            if ((refresh -= Time.unscaledDeltaTime) > 0) return;
            refresh = 0.5f;
            RebuildList();                                  // players arrive and leave while it's open
        }

        /// <summary>The player list for Friends only / Selected players (rebuilt only when it would look different).</summary>
        void RebuildList()
        {
            var s = SidSave.State; var access = s.carAccess;
            bool friends = access == SidCarAccess.Friends, selected = access == SidCarAccess.Selected;
            var entries = friends ? SidCarSettings.Roster(SidSave.Settings.playerFriends) : selected ? SidCarSettings.Roster(s.carDrivers) : new List<SidCarSettings.Entry>();
            bool On(SidCarSettings.Entry e) => friends ? SidSave.Settings.IsFriend(e.id) : s.carDrivers.Exists(d => d.id == e.id);
            string key = access + "|" + string.Join(";", entries.Select(e => e.id + e.name + e.here + On(e)));
            if (key == shown) return;
            shown = key;
            SidUI.Clear(listArea);
            listTitle.text = friends ? "Your friends" : selected ? "Allowed drivers" : "Who can drive";
            if (!friends && !selected)
            {
                Message(access == SidCarAccess.Everyone
                    ? "Anyone in your town can drive your car while they're here."
                    : "Only you can drive your car. Friends can still ride along as passengers.");
                return;
            }
            if (entries.Count == 0)
            {
                Message((SidOnline.InSession ? "No one else is in town right now." : "You're playing on your own right now.")
                    + "\nPlayers who visit appear here, so you can " + (friends ? "add them as friends." : "let them drive.")
                    + (SidOnline.InSession ? "" : "\nOpen Play together from the pause menu to invite friends."));
                return;
            }
            var view = SidUI.Scroll(listArea, out var content); view.Fill(14);
            var stack = content.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.spacing = 10; stack.childControlWidth = stack.childControlHeight = true; stack.childForceExpandWidth = true; stack.childForceExpandHeight = false;
            SidUI.Fit(content);
            foreach (var e in entries) Row(content, e, On(e), friends);
        }

        void Message(string text)
        {
            var t = SidUI.Label(listArea, text, 23, SidUI.Body, SidUI.Ink, TextAnchor.MiddleCenter);
            t.rectTransform.Fill(30);
        }

        void Row(RectTransform parent, SidCarSettings.Entry e, bool on, bool friends)
        {
            var card = SidUI.Panel(parent, SidUI.Cream, SidUI.RoundLg, "Player " + e.name);
            ((RectTransform)card.transform).Size(0, 78);
            var h = SidUI.HStack(card.transform, 16, 14); h.Fill();
            SidUI.Monogram(h, e.name, 50, SidUI.SoftTint(e.id));
            var texts = SidUI.VStack(h, 0); texts.Flex(1);
            texts.GetComponent<LayoutElement>().preferredWidth = 0;
            var n = SidUI.Label(texts, e.name, 24, SidUI.Heavy, SidUI.Ink); n.rectTransform.Size(0, 28);
            n.horizontalOverflow = HorizontalWrapMode.Overflow;
            string status = (e.here ? "In town now" : "Not in town right now") + (on ? friends ? "  ·  friend" : "  ·  can drive" : "");
            SidUI.Label(texts, status, 18, SidUI.Body, on ? SidUI.SageDark : SidUI.InkSoft).rectTransform.Size(0, 22);
            var id = e.id; var name = e.name;
            var b = SidUI.Button(h, on ? friends ? "Friend ♥" : "Can drive" : friends ? "Add friend" : "Allow to drive", () =>
            {
                if (friends) SidCarSettings.SetFriend(id, name, !on); else SidCarSettings.SetDriver(id, name, !on);
                RebuildList();
            }, SidUI.Style.Secondary, 22, 250, 50);
            SidUI.SetChoice(b, on);
        }
    }
}

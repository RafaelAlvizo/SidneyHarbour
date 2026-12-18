using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The service window for a townsperson at work: a portrait, a short greeting and the shop or
    /// counter they run. No names, roles or story.</summary>
    public class SidDialogue : MonoBehaviour
    {
        static SidDialogue I;
        SidNPC npc; SidPerson person;
        GameObject root; Text body; RectTransform options; Image portrait;
        string full; float shown; bool typing;

        public static void Open(SidNPC n)
        {
            if (!HasServices(n)) return;
            if (!I) { var go = new GameObject("Dialogue"); I = go.AddComponent<SidDialogue>(); I.Build(); }
            I.Begin(n);
        }

        /// <summary>Whether this person is at work running something the player can use right now.</summary>
        public static bool HasServices(SidNPC n)
        {
            if (!n || n.person == null) return false;
            return n.CurrentSlot().act == Act.Work && (n.person.shop != null || n.person.id == "rosa" || n.person.id == "evelyn");
        }

        void Build()
        {
            var r = SidUI.New("Dialogue", SidUI.RootRT); r.Fill(); root = r.gameObject;
            var grad = SidUI.Panel(r, new Color(0, 0, 0, 0.0f), null, "Dim"); ((RectTransform)grad.transform).Fill(); grad.raycastTarget = true;
            var card = SidUI.Panel(r, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-760, 40), new Vector2(760, 360));
            var frame = SidUI.Panel(cr, SidUI.PaperDark, SidUI.RoundLg, "PortraitFrame");
            ((RectTransform)frame.transform).Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(26, 26), new Vector2(286, -26));
            portrait = SidUI.Icon(frame.transform, null, Color.white, 250); ((RectTransform)portrait.transform).Fill(8); portrait.preserveAspect = true;
            body = SidUI.Label(cr, "", 29, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft); ((RectTransform)body.transform).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(318, 104), new Vector2(-40, -40));
            options = SidUI.HStack(cr, 12, 0, TextAnchor.MiddleLeft); options.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(316, 24), new Vector2(-30, 88));
            root.SetActive(false);
        }

        void Begin(SidNPC n)
        {
            npc = n; person = n.person;
            SidGame.I.SetMode(SidGame.GameMode.Dialogue);
            var pl = SidPlayer.I;
            if (pl && !pl.IsSeated)
            {
                var to = Vector3.ProjectOnPlane(n.transform.position - pl.transform.position, Vector3.up);
                if (to.sqrMagnitude > 0.01f) pl.transform.rotation = Quaternion.LookRotation(to);
                // standing nose to nose the two heads overlap in the conversation shot: step back a little
                var cc = pl.GetComponent<CharacterController>();
                if (cc && cc.enabled && !pl.InVehicle && to.magnitude < 1.2f) cc.Move(-to.normalized * (1.2f - to.magnitude));
            }
            n.BeginTalk();
            SidCamera.I.talkPartner = n.transform; SidCamera.I.mode = SidCamera.CamMode.Dialogue;
            root.SetActive(true);
            var face = SidUI.Portrait(person.id);       // cached; a new Sprite per conversation used to leak
            portrait.sprite = face ? face : SidUI.Circle;
            portrait.color = face ? Color.white : SidUI.Sage;
            Menu(n.Greeting(true));
        }

        // ------------------------------------------------------------ menu
        void Menu(string line)
        {
            var opts = new List<(string, Action)>();
            bool working = npc.CurrentSlot().act == Act.Work;
            if (working && person.shop != null) opts.Add(("Browse the shop", () => { Close(); SidWindows.Shop(person.shop, npc); }));
            if (person.id == "rosa" && working) opts.Add(("Help behind the counter", () => { Close(); SidJobs.Start(SidJob.Cashier, SidCoffeeShop.StoreId); }));      // the coffee bar (SidCoffeeBar)
            if (person.id == "evelyn" && working) opts.Add(("Arrange a bouquet", () => { Close(); SidFlowers.Open(); }));
            if (person.id == "hal" && working)
                opts.Add((SidPlayerBoat.Unlocked ? "Ask about my boat" : "Ask about boats", () => Say(SidPlayerBoat.Unlocked
                    ? "Your boat's tied up by the wharf, {name}. W and S for the throttle, A and D to steer, E to climb out. Mind the shallows and the pier!"
                    : "Boats? Aye, {name}, the strait's no good to anyone standing on the shore. Tell you what: there's a little boat tied up by my wharf with your name on it. She's yours to take out, so long as you keep her in the water. Off you go.",
                    new (string, Action)[] { ("Thanks, Hal!", Close), ("Goodbye", Close) })));
            opts.Add(("Goodbye", Close));
            Say(line, opts.ToArray());
        }

        // ------------------------------------------------------------ presentation
        void Say(string text, (string label, Action act)[] opts)
        {
            full = text.Replace("{name}", SidSave.Settings.playerName); shown = 0; typing = true; body.text = "";
            SidUI.Clear(options);
            foreach (var (label, act) in opts)
            {
                var b = SidUI.Button(options, label, act, label == "Goodbye" ? SidUI.Style.Secondary : SidUI.Style.Primary, 23, 0, 58);
                ((RectTransform)b.transform).Size(Mathf.Max(150, label.Length * 13 + 50), 58);
            }
            SidAudio.Play("voice_" + (person.id.Length % 3), 0.35f);
        }

        void Update()
        {
            if (!root || !root.activeSelf) return;
            if (typing)
            {
                shown += Time.unscaledDeltaTime * 55f;
                int n = Mathf.Min(full.Length, Mathf.FloorToInt(shown));
                body.text = full.Substring(0, n);
                if (n >= full.Length) typing = false;
                if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space)) { shown = full.Length; }
            }
        }

        public static void Close()
        {
            if (!I || !I.root.activeSelf) return;
            SyncMode(SidGame.GameMode.Play);
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }
        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (mode == SidGame.GameMode.Dialogue || !IsOpen) return;
            I.root.SetActive(false);
            if (I.npc) I.npc.EndTalk();
            // the chat is over: Hal hands the boat over (once; talking again never makes a second one)
            if (I.npc && I.npc.person != null && I.npc.person.id == "hal") SidPlayerBoat.Unlock();
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.talkPartner = null;
        }
        public static bool IsOpen => I && I.root.activeSelf;
    }
}

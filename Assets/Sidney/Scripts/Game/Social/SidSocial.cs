using System;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What you have decided about other players: their voice or chat muted, how loud they are (kept on this
    /// computer, SidSettings.socialMutes) and blocks (also on the server when you have an account, so they follow you
    /// to other computers: SidFriends).  A blocked player is never heard, their chat is hidden and they can't send you
    /// friend requests.  Players are remembered by <see cref="SidNetPlayer.SocialId"/>: their account id, or their
    /// player id when they play without an account.  Also the player card (click a name) that offers all of this.</summary>
    public static class SidSocial
    {
        /// <summary>A mute, volume or block changed.</summary>
        public static event Action Changed;
        static GameObject card; static RectTransform cardBody; static SidNetPlayer cardFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Changed = null; card = null; cardBody = null; cardFor = null; }

        static SidSocialMute Find(string id) => string.IsNullOrEmpty(id) ? null : SidSave.Settings.socialMutes.Find(m => m.id == id);
        static SidSocialMute Get(string id, string name)
        {
            var m = Find(id);
            if (m == null) { m = new SidSocialMute { id = id }; SidSave.Settings.socialMutes.Add(m); }
            if (!string.IsNullOrEmpty(name)) m.name = name;
            return m;
        }
        static void Save(SidSocialMute m, bool redraw = true)
        {
            if (m != null && m.Default) SidSave.Settings.socialMutes.Remove(m);
            SidSave.SaveSettings();
            if (redraw) Raise();
        }
        internal static void Raise()
        {
            try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            SidChat.Raise();
            if (card && cardFor) Rebuild();
        }

        // ------------------------------------------------------------ questions
        public static bool IsBlocked(string id) => !string.IsNullOrEmpty(id) && ((Find(id)?.blocked ?? false) || SidFriends.IsBlocked(id));
        public static bool HidesChat(string id) => IsBlocked(id) || (Find(id)?.chat ?? false);
        public static bool MutesVoice(string id) => IsBlocked(id) || (Find(id)?.voice ?? false);
        /// <summary>Your volume for this player's voice (0..2).</summary>
        public static float VolumeOf(string id) => Find(id)?.volume ?? 1f;

        // ------------------------------------------------------------ choices
        public static void SetVoiceMuted(string id, string name, bool on) { if (string.IsNullOrEmpty(id)) return; var m = Get(id, name); m.voice = on; Save(m); }
        public static void SetChatMuted(string id, string name, bool on) { if (string.IsNullOrEmpty(id)) return; var m = Get(id, name); m.chat = on; Save(m); }
        /// <summary>Their voice volume (0..2); nothing is redrawn, so a slider can call it while it is dragged.</summary>
        public static void SetVolume(string id, string name, float volume) { if (string.IsNullOrEmpty(id)) return; var m = Get(id, name); m.volume = Mathf.Clamp(volume, 0, 2); if (m.Default) SidSave.Settings.socialMutes.Remove(m); }

        /// <summary>Block a player: on this computer right away, and on your account when they have one too.</summary>
        public static void Block(string id, string name)
        {
            if (string.IsNullOrEmpty(id) || id == MyId) return;
            var m = Get(id, name); m.blocked = true; Save(m);
            if (SidFriends.Available && IsAccountId(id))
                SidFriends.Block(id, name, err => { if (err != null) SidHUD.I?.Toast("Blocked here, but not on your account yet: " + err, SidUI.Coral, 5); });
            SidHUD.I?.Toast("You blocked " + Name(name) + ". You won't hear or see their messages.", SidUI.Sea, 4);
        }

        public static void Unblock(string id, string name)
        {
            if (string.IsNullOrEmpty(id)) return;
            var m = Find(id); if (m != null) { m.blocked = false; Save(m); }
            if (SidFriends.IsBlocked(id)) SidFriends.Unblock(id, err => { if (err != null) SidHUD.I?.Toast(err, SidUI.Coral, 5); });
            else Raise();
        }

        /// <summary>Your own social id (the account id when signed in).</summary>
        public static string MyId => SidAccount.SignedIn && !string.IsNullOrEmpty(SidAccount.Uid) ? SidAccount.Uid : SidSave.Settings.PlayerId;
        /// <summary>Player ids are 32 hex digits; anything else came from an account.</summary>
        static bool IsAccountId(string id) => !(id.Length == 32 && System.Text.RegularExpressions.Regex.IsMatch(id, "^[0-9a-f]{32}$"));
        static string Name(string n) => string.IsNullOrEmpty(n) ? "that player" : n;

        // ------------------------------------------------------------ the player card
        /// <summary>Click a player's name (chat, the people list): mute, volume, block, add friend.</summary>
        public static void ShowCard(SidNetPlayer p)
        {
            if (!p || p.IsOwner || !SidGame.I) return;
            cardFor = p;
            if (!card)
            {
                cardBody = SidUI.Modal(p.PlayerName, out card, 900, 700, "Playing in this town", SidWindows.CloseTop);
                card.name = "Player card";
                SidWindows.Push(card, () => { card = null; cardBody = null; cardFor = null; SidSave.SaveSettings(); });
            }
            Rebuild();
            SidAudio.Play("ui_open", 0.5f, true);
        }

        static void Rebuild()
        {
            if (!card || !cardFor) { if (card) SidWindows.CloseTop(); return; }
            var body = cardBody;
            if (!body) return;
            SidUI.Clear(body);
            var title = card.GetComponentInChildren<Text>(); if (title && title.name == "Title") title.text = cardFor.PlayerName;
            var p = cardFor; string id = p.SocialId, name = p.PlayerName;
            var col = SidUI.VStack(body, 14); col.Fill();
            var status = SidUI.Label(col, Status(p), 24, SidUI.Body, SidUI.InkSoft); status.rectTransform.Size(0, 64); status.name = "Card status";
            var m = Find(id);
            SidUI.Label(col, "Voice", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            SidMenu.Slider(col, "Their volume", VolumeOf(id) / 2f, v => SetVolume(id, name, v * 2f));
            var row = SidUI.HStack(col, 14); row.Size(0, 66);
            bool voiceOff = m != null && m.voice, chatOff = m != null && m.chat, blocked = IsBlocked(id);
            var mv = SidUI.Button(row, voiceOff ? "Unmute voice" : "Mute voice", () => SetVoiceMuted(id, name, !voiceOff), SidUI.Style.Secondary, 22, 0, 62); ((RectTransform)mv.transform).Flex(1);
            var mc = SidUI.Button(row, chatOff ? "Show their chat" : "Mute chat", () => SetChatMuted(id, name, !chatOff), SidUI.Style.Secondary, 22, 0, 62); ((RectTransform)mc.transform).Flex(1);
            SidUI.SetChoice(mv, voiceOff); SidUI.SetChoice(mc, chatOff);
            mv.interactable = mc.interactable = !blocked;
            SidUI.Label(col, "Friends & safety", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            var row2 = SidUI.HStack(col, 14); row2.Size(0, 66);
            FriendButton(row2, p);
            var bl = SidUI.Button(row2, blocked ? "Unblock" : "Block", () =>
            {
                if (blocked) Unblock(id, name);
                else SidWindows.Confirm("Block " + name + "?", "You won't hear them or see their chat, they can't send you friend requests, and if you're friends that ends too. You can unblock them later from People & friends (Tab).", "Block", () => Block(id, name));
            }, blocked ? SidUI.Style.Secondary : SidUI.Style.Danger, 22, 0, 62);
            ((RectTransform)bl.transform).Flex(1);
            var hint = SidFriends.Available ? "" : SidAccount.Automated || !SidAccount.SignedIn ? "Sign in with an account to keep friends between sessions." : SidFriends.Problem;
            if (!string.IsNullOrEmpty(hint)) SidUI.Label(col, hint, 19, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 44);
        }

        static void FriendButton(Transform row, SidNetPlayer p)
        {
            string uid = p.AccountId, name = p.PlayerName;
            var rel = string.IsNullOrEmpty(uid) ? SidFriends.Relation.None : SidFriends.RelationTo(uid);
            string label; Action act = null;
            switch (rel)
            {
                case SidFriends.Relation.Friend: label = "Friends ♥"; break;
                case SidFriends.Relation.Sent: label = "Request sent"; break;
                case SidFriends.Relation.Received: label = "Accept friend request"; act = () => SidFriends.Accept(uid, Report); break;
                default: label = "Add friend"; act = () => SidFriends.SendRequest(uid, name, Report); break;
            }
            var b = SidUI.Button(row, label, act, act != null ? SidUI.Style.Primary : SidUI.Style.Secondary, 22, 0, 62);
            ((RectTransform)b.transform).Flex(1);
            b.interactable = act != null && SidFriends.Available && !string.IsNullOrEmpty(uid) && !IsBlocked(p.SocialId);
            if (rel == SidFriends.Relation.Friend) SidUI.SetChoice(b, true);
        }

        static void Report(string err)
        {
            if (err != null) SidHUD.I?.Toast(err, SidUI.Coral, 5);
            Raise();
        }

        /// <summary>One line about a player in town: how far, talking, mic, friend.</summary>
        public static string Status(SidNetPlayer p)
        {
            var bits = new System.Collections.Generic.List<string>();
            if (SidPlayer.I && p.Visible) bits.Add(Mathf.RoundToInt(Vector3.Distance(SidPlayer.I.transform.position, p.transform.position)) + " m away");
            else if (p.Current.Has(SidNetPlayer.Interior)) bits.Add("Indoors");
            if (IsBlocked(p.SocialId)) bits.Add("Blocked");
            else
            {
                if (SidVoice.IsTalking(p)) bits.Add(MutesVoice(p.SocialId) ? "Talking (muted by you)" : "Talking");
                else if (!p.VoiceAvailable) bits.Add("No voice chat");
                else if (p.MicMuted) bits.Add("Mic muted");
                else bits.Add(p.OpenMic ? "Open mic" : "Push-to-talk");
            }
            if (SidFriends.IsFriend(p.AccountId)) bits.Add("Your friend");
            return string.Join(" · ", bits);
        }
    }
}

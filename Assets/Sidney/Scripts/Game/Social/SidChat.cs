using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Text chat for online sessions: one log for everyone in the session.  Every line goes through the host
    /// (SidNetPlayerSocial), which cleans and rate-limits it and sends it back to everyone with the sender attached, so
    /// the name beside a line is always the sender's own nametag.  Lines from players you muted or blocked stay hidden
    /// (SidSocial decides); unmuting someone shows what they said again.  SidChatView draws it; T opens the box.</summary>
    public static class SidChat
    {
        public enum Kind { Player, Me, Note }
        public sealed class Line
        {
            public Kind kind;
            public string name = "", text = "", socialId = "";
            public SidNetPlayer from;           // null for notes, and once the sender has gone
            public DateTime at;
            public float time;                  // Time.unscaledTime it arrived (the HUD fades old lines)
        }

        public const int MaxLength = 200;
        const int Keep = 150;
        static readonly List<Line> lines = new List<Line>();
        public static IReadOnlyList<Line> Lines => lines;
        /// <summary>A line arrived, or what is shown changed (a mute): the view redraws.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { lines.Clear(); Changed = null; }

        /// <summary>Text as it is sent and shown: no control characters, single spaces, at most <see cref="MaxLength"/>.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(Mathf.Min(text.Length, MaxLength));
            bool space = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = sb.Length > 0; continue; }
                if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;   // zero-width tricks
                if (space) { sb.Append(' '); space = false; }
                sb.Append(c);
                if (sb.Length >= MaxLength) break;
            }
            return sb.ToString();
        }

        /// <summary>Should this line be on screen (not from someone you muted or blocked)?</summary>
        public static bool Shown(Line l) => l.kind != Kind.Player || !SidSocial.HidesChat(l.socialId);

        /// <summary>T: open the chat box (or say why there's no one to chat with).  Harbour Office admins can open it
        /// alone in their town too, for chat commands (SidChatCommands).</summary>
        public static void Open()
        {
            if (!SidOnline.InSession || !SidNetPlayer.Local)
            {
                if (SidChatCommands.Available) { SidChatView.OpenInput(); return; }
                SidHUD.I?.Toast("Chat works when friends are in your town: choose Play on the title screen.", SidUI.Sea, 4);
                return;
            }
            SidChatView.OpenInput();
        }

        /// <summary>Send a line (false if there was nothing to send).  It shows once the host passes it back.</summary>
        public static bool Send(string text)
        {
            text = Clean(text);
            if (text.Length == 0 || !SidNetPlayer.Local) return false;
            SidNetPlayer.Local.SendChat(text);
            return true;
        }

        internal static void Received(SidNetPlayer from, string text)
        {
            text = Clean(text);
            if (!from || text.Length == 0) return;
            bool mine = from.IsOwner;
            var line = new Line { kind = mine ? Kind.Me : Kind.Player, name = mine ? SidSave.Settings.playerName : from.PlayerName, text = text, socialId = from.SocialId, from = from };
            SidOnline.Log("chat from " + line.name + ": " + text);
            Add(line);
            if (!Shown(line)) return;
            if (mine) { if (SidPlayer.I) SidHUD.I?.Bark(SidPlayer.I.transform, text, 6); }
            else
            {
                if (from.Avatar && from.Visible) SidHUD.I?.Bark(from.transform, text, 6);
                SidAudio.Play("chat", 0.4f, true);
            }
        }

        /// <summary>Something said in a Mystery Club team's own chat (SidMystery passes it on, already cleaned and only to
        /// the team): it shows in the feed too, marked as the team's, so it is seen while walking around town.</summary>
        internal static void Team(SidNetPlayer from, string name, string text, bool mine)
        {
            text = Clean(text);
            if (text.Length == 0) return;
            Add(new Line { kind = mine ? Kind.Me : Kind.Player, name = (mine ? SidSave.Settings.playerName : name) + " (team)", text = text, socialId = from ? from.SocialId : "", from = from });
        }

        internal static void Refused(SidNetPlayer.ChatRefusal why)
            => Note(why == SidNetPlayer.ChatRefusal.TooFast ? "Slow down a little: wait a moment, then send that again." : "That message was empty.");

        /// <summary>A line from the game itself (someone arrived, the session ended...).</summary>
        public static void Note(string text) => Add(new Line { kind = Kind.Note, text = text });

        internal static void Arrived(SidNetPlayer p) => Note(p.PlayerName + " arrived in town.");
        internal static void Departed(SidNetPlayer p) => Note(p.PlayerName + " went home.");

        static void Add(Line line)
        {
            line.at = DateTime.Now; line.time = Time.unscaledTime;
            lines.Add(line);
            if (lines.Count > Keep) lines.RemoveRange(0, lines.Count - Keep);
            Raise();
        }

        /// <summary>Mutes changed: redraw with the new filter.</summary>
        internal static void Raise()
        {
            try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            SidChatView.Ensure();
        }
    }
}

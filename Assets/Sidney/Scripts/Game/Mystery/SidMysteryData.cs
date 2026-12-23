using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    // =====================================================================================================================
    // The Sidney Harbour Mystery Club (Docs/MYSTERY_CLUB.md).  A cooperative case for two or three players, run by Maria
    // from the Sidney Library.  This file holds the shared data: the roles, the phases of a case, a team's state (kept by
    // the host and sent to everyone as JSON) and the case files (Resources/MysteryClub/Cases/*.json).
    // =====================================================================================================================

    /// <summary>The three investigator roles (also their bit in <see cref="MysTeam.clues"/>, pins and role masks).</summary>
    public enum MysRole { Observer = 0, Interviewer = 1, Analyst = 2 }

    /// <summary>A case from the club board to the badge.</summary>
    public enum MysPhase { Lobby = 0, Briefing = 1, Investigate = 2, Board = 3, Recover = 4, Return = 5, Complete = 6 }

    /// <summary>Requests a player sends to the host (SidNetPlayerMystery.cs).  Append only: the byte goes over the network.</summary>
    public enum MysOp : byte
    {
        Hello = 1, Create = 2, Join = 3, Leave = 4, Ready = 5, Start = 6, Briefed = 7, Clue = 8, Slip = 9, Pin = 10, Pick = 11,
        Agree = 12, Crate = 13, Check = 14, Wave = 15, Deliver = 16, Say = 17, Reassign = 18, Replay = 19,
    }

    /// <summary>What the host tells a team (shown as a toast, a Maria line or an animation).</summary>
    public enum MysNote : byte { Joined = 1, Left = 2, Lost = 3, Back = 4, Started = 5, Clue = 6, Solved = 7, Wrong = 8, Opened = 9, Recovered = 10, Done = 11, Say = 12, Ping = 13, Reassigned = 14, Slip = 15, CheckOk = 16, CheckBad = 17 }

    public static class MysRoles
    {
        public const int All = 7;
        public static int Bit(MysRole r) => 1 << (int)r;
        public static bool Has(int mask, MysRole r) => (mask & Bit(r)) != 0;
        public static readonly MysRole[] Order = { MysRole.Observer, MysRole.Interviewer, MysRole.Analyst };
        public static string Name(MysRole r) => r == MysRole.Observer ? "Observer" : r == MysRole.Interviewer ? "Interviewer" : "Analyst";
        /// <summary>The colour of a role (always shown with its name, never by colour alone).</summary>
        public static Color Tint(MysRole r) => r == MysRole.Observer ? SidUI.Hex("#4BA3C3") : r == MysRole.Interviewer ? SidUI.Hex("#E9788F") : SidUI.Hex("#4FB38E");
        public static Color Soft(MysRole r) => r == MysRole.Observer ? SidUI.Hex("#DFF0F7") : r == MysRole.Interviewer ? SidUI.Hex("#FBE4E8") : SidUI.Hex("#DDF2E8");
        public static string Emoji(MysRole r) => r == MysRole.Observer ? "magnifier" : r == MysRole.Interviewer ? "note" : "puzzle";
        public static string Kind(MysRole r) => r == MysRole.Observer ? "Physical evidence" : r == MysRole.Interviewer ? "Witness evidence" : "Records and deductions";
        public static string Names(int mask)
        {
            var list = Order.Where(r => Has(mask, r)).Select(Name).ToList();
            return list.Count == 0 ? "no role" : string.Join(" + ", list);
        }
    }

    // ------------------------------------------------------------------------------------------- a team (host state)
    [Serializable]
    public class MysMember
    {
        public string key, name;
        public long client;            // the Netcode client id while connected (it changes when they reconnect)
        public int roles;              // role bits (two-player teams share the Analyst)
        public bool connected = true, ready, briefed, agree;
    }

    [Serializable]
    public class MysTeam
    {
        public string id, caseId, leader;
        public int phase;              // MysPhase
        public List<MysMember> members = new List<MysMember>();
        public int orphanRoles;        // roles nobody holds (their player left): paused until someone takes them over
        public int clues;              // role bits: evidence shared
        public int slips;              // dispatch grid cells filled (bit per cell, row-major)
        public int pins;               // role bits: evidence pinned on the case board
        public int pick = -1;          // the grid cell the team is pointing at on the case board
        public int tries;              // wrong answers on the case board (no penalty: Maria just helps more)
        public int crate = -1;         // the crate the team is looking at on the wharf
        public int checks;             // role bits: checks passed on that crate
        public bool opened, wave;      // the crate is open; the engraved wave matched the exhibition photo
        public int revision;
        public long started, updated;  // unix seconds

        public MysPhase Phase => (MysPhase)phase;
        public MysMember Member(string key) => members.Find(m => m.key == key);
        public MysMember Holder(MysRole r) => members.Find(m => MysRoles.Has(m.roles, r));
        public int Connected => members.Count(m => m.connected);
        public bool Two => members.Count(m => m.roles != 0) == 2 && members.Count(m => MysRoles.Has(m.roles, MysRole.Analyst)) == 2;
        public int ClueCount => (clues & 1) + ((clues >> 1) & 1) + ((clues >> 2) & 1);
        public int SlipCount => (slips & 1) + ((slips >> 1) & 1) + ((slips >> 2) & 1) + ((slips >> 3) & 1);

        /// <summary>Who places this slip of the dispatch grid: the Analyst, or in a two-player team each player places two.
        /// Only investigators who are here count, so a partner who dropped out leaves their slips to the other.</summary>
        public MysMember SlipOwner(int cell)
        {
            var analysts = members.Where(m => MysRoles.Has(m.roles, MysRole.Analyst) && m.connected).ToList();
            if (analysts.Count == 0) return null;
            if (analysts.Count == 1) return analysts[0];
            return analysts[Mathf.Clamp(cell * analysts.Count / 4, 0, analysts.Count - 1)];
        }
    }

    [Serializable]
    public class MysTown { public int revision; public List<MysTeam> teams = new List<MysTeam>(); }

    // ------------------------------------------------------------------------------------------- the case files
    /// <summary>One lead: where a role goes, who they meet there and the evidence they bring back.</summary>
    [Serializable]
    public class MysLead
    {
        public string place;           // library | market | plaza | wharf (SidMysteryWorld anchors)
        public string placeName;       // as players read it
        public string placeShort;      // the place in a word or two, for the next-step card ("Fresh Market")
        public string Short => string.IsNullOrEmpty(placeShort) ? placeName : placeShort;
        public string npc, npcModel, npcRole;
        public string goal;            // the goal card while this lead is open
        public string task;            // the same in a few words, for the role card ("Interview the delivery worker")
        public string Task => string.IsNullOrEmpty(task) ? goal : task;
        public string evidence, evidenceNote;
        public string hint;            // Maria's nudge
    }
    [Serializable] public class MysQuestion { public string ask, reply; }
    /// <summary>Something the Observer notices in a close look: its name and what it tells us.</summary>
    [Serializable] public class MysFind { public string label, note; }
    [Serializable] public class MysCell { public string place, placeName; public int crate; }
    [Serializable] public class MysCrate { public string bird, time; public int number; }

    [Serializable]
    public class MysCase
    {
        public string id, number, title, tagline, item, itemNote, theory;
        public int coins = SidEconomy.MysteryCase;
        public string badge, badgeNote, nextTeaser;
        public string[] briefing, boardIntro, solved, wrongHint, finale;
        public MysLead observer, interviewer, analyst;
        // observer: the torn label
        public string[] birds; public int rightBird; public string labelHint;
        public string displayNote, tableNote;
        public MysFind[] displayFinds, tableFinds;      // three things to notice at the display case and the packing table
        // interviewer: three questions, one right
        public string interviewIntro; public MysQuestion[] questions; public int rightQuestion; public string slipText;
        // analyst: the dispatch grid (rows = times, columns = birds, row-major cells)
        public string[] times, cols; public MysCell[] cells; public int answer;
        // recovery
        public string recoverPlaceName, attendant, attendantModel, attendantLine, attendantExplain;
        public MysCrate[] crates; public string[] engravings; public int rightEngraving;

        public MysLead Lead(MysRole r) => r == MysRole.Observer ? observer : r == MysRole.Interviewer ? interviewer : analyst;
        public int RightCrate => Array.FindIndex(crates ?? new MysCrate[0], c => c.number == cells[answer].crate && c.bird == cols[answer % 2] && c.time == times[answer / 2]);
        public string AnswerBird => cols[answer % 2];
        public string AnswerTime => times[answer / 2];
        public int AnswerCrate => cells[answer].crate;
    }

    /// <summary>The case files.  A new case is a new JSON file; the case of the week is picked by the date, so the club
    /// board changes on its own (with one file it is always that one).</summary>
    public static class SidMysteryCases
    {
        static List<MysCase> cases;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cases = null; }

        public static List<MysCase> All
        {
            get
            {
                if (cases != null) return cases;
                cases = new List<MysCase>();
                foreach (var t in Resources.LoadAll<TextAsset>("MysteryClub/Cases").OrderBy(x => x.name))
                {
                    try
                    {
                        var c = JsonUtility.FromJson<MysCase>(t.text);
                        string why = Validate(c);
                        if (why == null) cases.Add(c); else Debug.LogWarning("mystery: case " + t.name + " skipped: " + why);
                    }
                    catch (Exception e) { Debug.LogWarning("mystery: case " + t.name + " unreadable: " + e.Message); }
                }
                return cases;
            }
        }

        public static MysCase Get(string id) => All.FirstOrDefault(c => c.id == id);

        /// <summary>This week's case (ISO-like week number of the real date, so every town agrees).</summary>
        public static MysCase Current
        {
            get
            {
                var all = All; if (all.Count == 0) return null;
                var now = DateTime.UtcNow;
                int week = (int)((now - new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc)).TotalDays / 7);
                return all[((week % all.Count) + all.Count) % all.Count];
            }
        }

        static string Validate(MysCase c)
        {
            if (c == null || string.IsNullOrEmpty(c.id)) return "no id";
            if (c.observer == null || c.interviewer == null || c.analyst == null) return "a role's lead is missing";
            if (c.birds == null || c.birds.Length < 2 || c.rightBird < 0 || c.rightBird >= c.birds.Length) return "birds";
            if (c.questions == null || c.questions.Length != 3 || c.rightQuestion < 0 || c.rightQuestion > 2) return "questions (three, one right)";
            if (c.times == null || c.times.Length != 2 || c.cols == null || c.cols.Length != 2 || c.cells == null || c.cells.Length != 4) return "the dispatch grid (2 x 2)";
            if (c.answer < 0 || c.answer > 3) return "answer";
            if (c.crates == null || c.crates.Length < 2) return "crates";
            if (c.RightCrate < 0) return "no crate matches the answer";
            if (c.engravings == null || c.rightEngraving < 0 || c.rightEngraving >= c.engravings.Length) return "engravings";
            return null;
        }
    }
}

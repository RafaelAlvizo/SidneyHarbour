using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club's rules, run by the host only (plain C#, no networking: SidNetPlayerMystery.cs passes the
    /// requests in and sends the town's teams and the notes out).  Every request is checked against the sender's team,
    /// role and the case's phase, so a player can only ever finish their own role's work, and the answers are checked
    /// against the case file here, never trusted from a client.
    /// Players are known by their persistent key (SidSave.Settings.PlayerId), not their connection, so a player who drops
    /// and comes back takes their place again; a player who leaves for good frees their roles for a teammate to take over.</summary>
    public static class SidMysteryHost
    {
        public const int MaxMembers = 3, MinMembers = 2;
        /// <summary>Review mode (-sidneyMysterySolo on the host, and the audit): one player may start a case alone and
        /// holds all three roles, to look at every screen without company.  Never on in a normal game: the club's rule
        /// is that nobody solves a case alone.</summary>
        public static bool Solo;
        public static int MinTeam => Solo ? 1 : MinMembers;
        /// <summary>A team nobody is connected to is kept this long for its players to come back.</summary>
        const long KeepEmptySeconds = 20 * 60;

        public struct Note { public string team; public MysNote kind; public string who, key; public string text; public int arg; }
        static string sender;       // the key of the player whose request is being applied (notes name them)

        static readonly List<MysTeam> teams = new List<MysTeam>();
        static int revision;
        static readonly System.Random rng = new System.Random();

        public static IReadOnlyList<MysTeam> Teams => teams;

        /// <summary>A line of team chat is at most this long.</summary>
        public const int MaxSay = 140;
        // chat: four lines at once, then one every second and a half
        static readonly Dictionary<string, (float tokens, long ticks)> speakers = new Dictionary<string, (float, long)>();
        static bool MaySpeak(string key)
        {
            long now = DateTime.UtcNow.Ticks;
            speakers.TryGetValue(key, out var sp);
            float tokens = sp.ticks == 0 ? 4 : Mathf.Min(4, sp.tokens + (float)((now - sp.ticks) / (double)TimeSpan.TicksPerSecond) / 1.5f);
            bool ok = tokens >= 1;
            speakers[key] = (ok ? tokens - 1 : tokens, now);
            return ok;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { teams.Clear(); revision = 0; speakers.Clear(); }

        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public static string Json()
        {
            var town = new MysTown { revision = ++revision, teams = teams };
            return JsonUtility.ToJson(town);
        }

        static MysTeam TeamOf(string key) => teams.FirstOrDefault(t => t.Member(key) != null);

        static void Touch(MysTeam t) { t.revision++; t.updated = Now; }

        static void Say(List<Note> notes, MysTeam t, MysNote kind, string who, string text = "", int arg = 0, string key = null) =>
            notes?.Add(new Note { team = t.id, kind = kind, who = who ?? "", key = key ?? sender ?? "", text = text ?? "", arg = arg });

        // ------------------------------------------------------------------------------------------------- requests
        /// <summary>Apply one request.  Returns null when it was accepted (or there was nothing to do), otherwise why not
        /// (shown to the sender).  <paramref name="changed"/>: the town's teams must be sent out again.</summary>
        public static string Apply(MysOp op, ulong client, string key, string name, int a, string s, List<Note> notes, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(key)) key = "client:" + client;
            sender = key;
            name = string.IsNullOrEmpty(name) ? "Friend" : name;
            var team = TeamOf(key);
            var me = team?.Member(key);
            var cs = team != null ? SidMysteryCases.Get(team.caseId) : null;

            switch (op)
            {
                case MysOp.Hello: return Hello(client, key, name, s, notes, ref changed);
                case MysOp.Create:
                {
                    if (team != null)
                    {
                        if (team.Phase != MysPhase.Lobby && team.Phase != MysPhase.Complete) return "You're already on a case. Leave it first from the phone's Mystery tab.";
                        Remove(team, me, notes);
                    }
                    var current = SidMysteryCases.Current;
                    if (current == null) return "There's no case on the board right now.";
                    var t = new MysTeam { id = Guid.NewGuid().ToString("N").Substring(0, 12), caseId = current.id, leader = key, started = Now, updated = Now };
                    t.members.Add(new MysMember { key = key, name = name, client = (long)client, connected = true });
                    teams.Add(t);
                    changed = true;
                    return null;
                }
                case MysOp.Join:
                {
                    var t = teams.FirstOrDefault(x => x.id == s);
                    if (t == null) return "That team has gone.";
                    if (t == team) return null;
                    bool lobby = t.Phase == MysPhase.Lobby, helping = t.Phase > MysPhase.Lobby && t.Phase < MysPhase.Complete && t.orphanRoles != 0;
                    if (!lobby && !helping) return "That team has already started its case.";
                    if (t.members.Count >= MaxMembers) return "That team is full (three investigators).";
                    if (team != null)
                    {
                        if (team.Phase != MysPhase.Lobby && team.Phase != MysPhase.Complete) return "You're already on a case. Leave it first.";
                        Remove(team, me, notes);
                    }
                    var m = new MysMember { key = key, name = name, client = (long)client, connected = true, briefed = !lobby };
                    if (helping) { m.roles = t.orphanRoles; t.orphanRoles = 0; }
                    t.members.Add(m);
                    Touch(t);
                    Say(notes, t, MysNote.Joined, name, helping ? MysRoles.Names(m.roles) : "", m.roles);
                    changed = true;
                    return null;
                }
                case MysOp.Leave:
                    if (team == null) return null;
                    Remove(team, me, notes);
                    changed = true;
                    return null;
                case MysOp.Say:
                {
                    // the team's own chat: one of the quick lines (a >= 0), or a typed line
                    if (team == null) return null;
                    if (!MaySpeak(key)) return "Slow down a little: wait a moment, then send that again.";
                    if (a >= 0) { if (a < SidMystery.QuickLines.Length) Say(notes, team, MysNote.Say, name, "", a); return null; }
                    string line = SidChat.Clean(s);
                    if (line.Length > MaxSay) line = line.Substring(0, MaxSay);
                    if (line.Length > 0) Say(notes, team, MysNote.Say, name, line, -1);
                    return null;
                }
            }

            if (team == null || me == null) return "You're not on a Mystery Club team.";
            if (cs == null) return "This case file is missing from your game.";
            var phase = team.Phase;
            switch (op)
            {
                case MysOp.Ready:
                    if (phase != MysPhase.Lobby) return null;
                    me.ready = a != 0; Touch(team); changed = true; return null;

                case MysOp.Start:
                {
                    if (phase != MysPhase.Lobby) return null;
                    if (team.leader != key) return "The team leader starts the case.";
                    var here = team.members.Where(m => m.connected).ToList();
                    if (here.Count < MinTeam) return "A case needs at least two investigators.";
                    if (here.Any(m => !m.ready)) return "Everyone needs to be ready first.";
                    team.members.RemoveAll(m => !m.connected);
                    AssignRoles(team);
                    team.phase = (int)MysPhase.Briefing;
                    team.started = Now;
                    foreach (var m in team.members) { m.briefed = false; m.agree = false; }
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Started, name);
                    return null;
                }

                case MysOp.Briefed:
                    if (phase != MysPhase.Briefing) return null;
                    me.briefed = true; Touch(team); changed = true;
                    Advance(team, notes);
                    return null;

                case MysOp.Clue:
                {
                    if (phase != MysPhase.Investigate) return null;
                    if (a < 0 || a > 2) return null;
                    var role = (MysRole)a;
                    if (!MysRoles.Has(me.roles, role)) return "That's the " + MysRoles.Name(role) + "'s clue to share.";
                    if (role == MysRole.Analyst && team.slips != 15) return "The dispatch grid isn't finished yet.";
                    // the clue comes with the answer that found it (the bird on the label, the question asked)
                    if (role == MysRole.Observer && s != cs.rightBird.ToString()) return "That's not the bird on the label.";
                    if (role == MysRole.Interviewer && s != cs.rightQuestion.ToString()) return "That answer doesn't tell us when the parcel left.";
                    if (MysRoles.Has(team.clues, role)) return null;
                    team.clues |= MysRoles.Bit(role);
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Clue, name, MysRoles.Name(role), a);
                    Advance(team, notes);
                    return null;
                }

                case MysOp.Slip:
                {
                    if (phase != MysPhase.Investigate || a < 0 || a > 3) return null;
                    var owner = team.SlipOwner(a);
                    if (owner != me) return owner != null ? owner.name + " places that slip." : "Only the Analyst places the dispatch slips.";
                    if ((team.slips & (1 << a)) != 0) return null;
                    team.slips |= 1 << a;
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Slip, name, "", a);
                    return null;
                }

                case MysOp.Pin:
                {
                    if (phase != MysPhase.Board || a < 0 || a > 2) return null;
                    var role = (MysRole)a;
                    if (!MysRoles.Has(me.roles, role)) return "The " + MysRoles.Name(role) + " pins that clue.";
                    team.pins |= MysRoles.Bit(role);
                    Touch(team); changed = true;
                    return null;
                }

                case MysOp.Pick:
                    if (phase != MysPhase.Board || a < -1 || a > 3) return null;
                    if (team.pins != MysRoles.All) return "Pin all three clues on the board first.";
                    team.pick = a;
                    foreach (var m in team.members) m.agree = false;
                    Touch(team); changed = true;
                    return null;

                case MysOp.Agree:
                {
                    if (phase != MysPhase.Board) return null;
                    if (team.pick < 0) return "Choose a destination on the grid first.";
                    me.agree = a != 0;
                    Touch(team); changed = true;
                    Advance(team, notes);
                    return null;
                }

                case MysOp.Crate:
                    if (phase != MysPhase.Recover || team.opened || a < 0 || a >= cs.crates.Length) return null;
                    if (team.crate == a) return null;
                    team.crate = a; team.checks = 0;
                    Touch(team); changed = true;
                    return null;

                case MysOp.Check:
                {
                    if (phase != MysPhase.Recover || team.opened || a < 0 || a > 2) return null;
                    var role = (MysRole)a;
                    if (!MysRoles.Has(me.roles, role)) return "That's the " + MysRoles.Name(role) + "'s check.";
                    if (team.crate < 0) return "Choose a crate first.";
                    var c = cs.crates[team.crate];
                    string bad = role == MysRole.Observer ? (c.bird != cs.AnswerBird ? "This crate's label shows a " + Cap(c.bird) + ", not a " + Cap(cs.AnswerBird) + "." : null)
                        : role == MysRole.Interviewer ? (c.time != cs.AnswerTime ? "This crate is stamped " + c.time + ", not " + cs.AnswerTime + "." : null)
                        : (c.number != cs.AnswerCrate ? "This is crate " + c.number + ". The dispatch record says crate " + cs.AnswerCrate + "." : null);
                    if (bad != null) { Say(notes, team, MysNote.CheckBad, name, bad, a); return null; }
                    team.checks |= MysRoles.Bit(role);
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.CheckOk, name, MysRoles.Name(role), a);
                    if (team.checks == MysRoles.All) { team.opened = true; Say(notes, team, MysNote.Opened, name); }
                    return null;
                }

                case MysOp.Wave:
                    if (phase != MysPhase.Recover || !team.opened || team.wave) return null;
                    if (a != cs.rightEngraving) return "That's not the mark in the exhibition photo. Look again.";
                    team.wave = true; team.phase = (int)MysPhase.Return;
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Recovered, name);
                    return null;

                case MysOp.Deliver:
                    if (phase != MysPhase.Return) return null;
                    team.phase = (int)MysPhase.Complete;
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Done, name);
                    return null;

                case MysOp.Reassign:
                {
                    if (phase <= MysPhase.Lobby || phase >= MysPhase.Complete || a < 0 || a > 2) return null;
                    var role = (MysRole)a; int bit = MysRoles.Bit(role);
                    // take the role from whoever is away with it (two-player teams share the Analyst: then it is only
                    // taken from the partner who dropped out, and their slips come to us)
                    var away = team.members.Where(m => m != me && !m.connected && MysRoles.Has(m.roles, role)).ToList();
                    bool orphan = (team.orphanRoles & bit) != 0;
                    if (MysRoles.Has(me.roles, role) && away.Count == 0 && !orphan) return null;
                    if (!MysRoles.Has(me.roles, role) && !orphan && away.Count == 0)
                    {
                        var holder = team.Holder(role);
                        if (holder != null && holder.connected) return holder.name + " is still on that lead.";
                    }
                    team.orphanRoles &= ~bit;
                    foreach (var m in away) m.roles &= ~bit;
                    me.roles |= bit;
                    Touch(team); changed = true;
                    Say(notes, team, MysNote.Reassigned, name, MysRoles.Name(role), a);
                    return null;
                }

                case MysOp.Replay:
                    if (phase != MysPhase.Complete) return null;
                    if (team.leader != key && team.members.Any(m => m.key == team.leader && m.connected)) return "The team leader starts the case again.";
                    team.leader = key;
                    ResetCase(team, SidMysteryCases.Current?.id ?? team.caseId);
                    team.members.RemoveAll(m => !m.connected);
                    Touch(team); changed = true;
                    return null;
            }
            return null;
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        static void ResetCase(MysTeam t, string caseId)
        {
            t.caseId = caseId; t.phase = (int)MysPhase.Lobby; t.orphanRoles = 0; t.clues = t.slips = t.pins = t.checks = t.tries = 0;
            t.pick = -1; t.crate = -1; t.opened = t.wave = false;
            foreach (var m in t.members) { m.roles = 0; m.ready = m.briefed = m.agree = false; }
        }

        /// <summary>Roles at random: one each for three players; two players share the Analyst's dispatch grid.</summary>
        static void AssignRoles(MysTeam t)
        {
            var order = t.members.OrderBy(_ => rng.Next()).ToList();
            foreach (var m in t.members) m.roles = 0;
            if (order.Count >= 3)
            {
                for (int i = 0; i < order.Count; i++) order[i].roles = i < 3 ? MysRoles.Bit((MysRole)i) : 0;
            }
            else if (order.Count == 2)
            {
                order[0].roles = MysRoles.Bit(MysRole.Observer) | MysRoles.Bit(MysRole.Analyst);
                order[1].roles = MysRoles.Bit(MysRole.Interviewer) | MysRoles.Bit(MysRole.Analyst);
            }
            else if (order.Count == 1 && Solo) order[0].roles = MysRoles.All;
            // keep the members listed in role order (the board and the tracker read better that way)
            t.members = t.members.OrderBy(m => m.roles == 0 ? 9 : (int)MysRoles.Order.First(r => MysRoles.Has(m.roles, r))).ToList();
            t.orphanRoles = 0;
        }

        /// <summary>The phase moves on when the team has done what it needs.</summary>
        static void Advance(MysTeam t, List<Note> notes)
        {
            if (t.Phase == MysPhase.Briefing && t.members.Where(m => m.connected).All(m => m.briefed))
            {
                t.phase = (int)MysPhase.Investigate;
                Touch(t);
            }
            if (t.Phase == MysPhase.Investigate && t.clues == MysRoles.All)
            {
                t.phase = (int)MysPhase.Board; t.pick = -1; t.pins = 0;
                foreach (var m in t.members) m.agree = false;
                Touch(t);
            }
            // the case board: everyone here agrees on a square (also when the last one still thinking drops out)
            var here = t.members.Where(m => m.connected).ToList();
            if (t.Phase == MysPhase.Board && t.pick >= 0 && here.Count > 0 && here.All(m => m.agree))
            {
                var cs = SidMysteryCases.Get(t.caseId); if (cs == null) return;
                if (t.pick == cs.answer)
                {
                    t.phase = (int)MysPhase.Recover; t.crate = -1; t.checks = 0;
                    Say(notes, t, MysNote.Solved, "", "", t.pick);
                }
                else
                {
                    t.tries++;
                    Say(notes, t, MysNote.Wrong, "", "", t.pick);
                    t.pick = -1;
                    foreach (var m in t.members) m.agree = false;
                }
                Touch(t);
            }
        }

        static void Remove(MysTeam t, MysMember m, List<Note> notes)
        {
            if (t == null || m == null) return;
            t.members.Remove(m);
            if (t.members.Count == 0) { teams.Remove(t); return; }
            if (t.Phase > MysPhase.Lobby && t.Phase < MysPhase.Complete)
            {
                int held = 0; foreach (var x in t.members) held |= x.roles;
                t.orphanRoles |= m.roles & ~held;      // a shared Analyst stays with the partner who is still here
            }
            if (t.leader == m.key) t.leader = (t.members.FirstOrDefault(x => x.connected) ?? t.members[0]).key;
            Touch(t);
            Say(notes, t, MysNote.Left, m.name, MysRoles.Names(m.roles), m.roles, m.key);
            Advance(t, notes);
        }

        // ------------------------------------------------------------------------------------------------ connections
        /// <summary>A player says hello (on arriving in town, after a reconnect or a new host): they take their place in
        /// their team again; if the host doesn't know their team (the town restarted or passed to a new host) the copy
        /// they saved brings it back.</summary>
        static string Hello(ulong client, string key, string name, string saved, List<Note> notes, ref bool changed)
        {
            changed = true;     // always answer with the town's teams
            var team = TeamOf(key);
            if (team != null)
            {
                var m = team.Member(key);
                bool was = m.connected;
                m.client = (long)client; m.connected = true; m.name = name;
                Touch(team);
                if (!was) Say(notes, team, MysNote.Back, name, MysRoles.Names(m.roles), m.roles);
                Advance(team, notes);
                return null;
            }
            if (string.IsNullOrEmpty(saved) || saved.Length > 20000) return null;
            MysTeam t;
            try { t = JsonUtility.FromJson<MysTeam>(saved); } catch { return null; }
            if (!Sane(t, key)) return null;
            if (teams.Any(x => x.id == t.id)) return null;
            if (Now - t.updated > 24 * 3600) return null;              // a day-old case starts over
            foreach (var m in t.members) { m.connected = m.key == key; m.client = m.key == key ? (long)client : 0; m.agree = false; if (m.key == key) m.name = name; }
            if (t.members.All(m => m.key != t.leader)) t.leader = key;
            t.updated = Now;
            teams.Add(t);
            Debug.Log("mystery: restored team " + t.id + " (" + (MysPhase)t.phase + ") from " + name + "'s saved copy");
            return null;
        }

        /// <summary>A saved copy of a team is only taken back when it is well formed and includes the sender.</summary>
        static bool Sane(MysTeam t, string key)
        {
            if (t == null || string.IsNullOrEmpty(t.id) || t.id.Length > 40 || t.members == null || t.members.Count == 0 || t.members.Count > MaxMembers) return false;
            if (t.Member(key) == null || SidMysteryCases.Get(t.caseId) == null) return false;
            if (t.phase < (int)MysPhase.Briefing || t.phase >= (int)MysPhase.Complete) return false;
            if (t.members.Any(m => m == null || string.IsNullOrEmpty(m.key) || m.key.Length > 80 || (m.name ?? "").Length > 64 || m.roles < 0 || m.roles > MysRoles.All)) return false;
            if (t.members.Select(m => m.key).Distinct().Count() != t.members.Count) return false;
            t.clues &= MysRoles.All; t.pins &= MysRoles.All; t.checks &= MysRoles.All; t.slips &= 15; t.orphanRoles &= MysRoles.All;
            if (t.pick < -1 || t.pick > 3) t.pick = -1;
            var cs = SidMysteryCases.Get(t.caseId);
            if (t.crate < -1 || t.crate >= cs.crates.Length) t.crate = -1;
            // every role is held by someone or waiting to be taken over
            int held = t.orphanRoles; foreach (var m in t.members) held |= m.roles;
            if (t.phase >= (int)MysPhase.Investigate && held != MysRoles.All) t.orphanRoles |= MysRoles.All & ~held;
            return true;
        }

        /// <summary>A player's connection went away (they left the town or dropped).  In the lobby they leave the team;
        /// on a case their place is kept for them, and their role's work waits until they are back or a teammate takes it.</summary>
        public static bool Disconnected(ulong client, List<Note> notes)
        {
            sender = null;
            bool changed = false;
            foreach (var t in teams.ToList())
            {
                var m = t.members.FirstOrDefault(x => x.connected && x.client == (long)client);
                if (m == null) continue;
                changed = true;
                if (t.Phase == MysPhase.Lobby || t.Phase == MysPhase.Complete) { Remove(t, m, notes); continue; }
                m.connected = false; m.agree = false;
                Touch(t);
                Say(notes, t, MysNote.Lost, m.name, MysRoles.Names(m.roles), m.roles, m.key);
                Advance(t, notes);
            }
            return changed;
        }

        /// <summary>Host housekeeping (about once a second): forget teams nobody has come back to.</summary>
        public static bool Tick()
        {
            long now = Now; bool changed = false;
            for (int i = teams.Count - 1; i >= 0; i--)
            {
                var t = teams[i];
                if (t.members.Count == 0 || (t.Connected == 0 && now - t.updated > KeepEmptySeconds)) { teams.RemoveAt(i); changed = true; }
            }
            return changed;
        }
    }
}

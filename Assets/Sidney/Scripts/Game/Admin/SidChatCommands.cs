using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>Chat commands for Harbour Office admins while they play.  Type them in the chat box (T); they never
    /// reach other players, and the answers appear as chat notes only for you.  Admins can open the chat box alone
    /// in their own town too.
    ///  - <c>/weather sunny</c>, <c>/weather rain low</c>, <c>/weather storm 30m now</c>, <c>/weather auto</c>: the same
    ///    weather override as the website's Weather page, for every player, through the weatherControl Cloud Function
    ///    (which checks the admin role again, rate-limits and writes the audit log);
    ///  - <c>/timeset night</c>, <c>/timeset 7:30pm</c>: the time of day in this game, and for everyone in your town
    ///    when you host it (visitors follow their host's clock, so they can't);
    ///  - <c>/time</c> and <c>/help</c>.
    /// Admin means the admin or owner role (SidLiveLink.StaffLevel ≥ 3).  Everyone else's lines that start with one of
    /// these commands are answered with a refusal instead of being sent; other lines starting with "/" are ordinary chat.</summary>
    public static class SidChatCommands
    {
        public const int AdminLevel = 3;
        static readonly string[] Verbs = { "help", "?", "commands", "weather", "timeset", "settime", "time" };

        /// <summary>The signed-in account may use commands (as far as this game knows; the server checks weather again).</summary>
        public static bool Available => SidLiveLink.Running && SidLiveLink.StaffLevel >= AdminLevel;
        /// <summary>The last answer a command gave (tests read it).</summary>
        public static string LastReply { get; private set; } = "";
        public static int Replies { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { LastReply = ""; Replies = 0; }

        static string Verb(string text)
        {
            var t = (text ?? "").TrimStart();
            if (!t.StartsWith("/")) return null;
            var w = t.Substring(1).Split(new[] { ' ' }, 2)[0].ToLowerInvariant();
            return w;
        }

        /// <summary>Is this line a command (rather than chat)?  Admins: anything starting with "/".  Others: only the
        /// command words, so "/shrug" and the like still reach the town.</summary>
        public static bool IsCommand(string text)
        {
            var v = Verb(text);
            return v != null && (Available || Verbs.Contains(v));
        }

        /// <summary>Run a command line.  True when the chat box should stay open to show a longer answer (/help).</summary>
        public static bool Run(string text)
        {
            text = SidChat.Clean(text);
            var verb = Verb(text) ?? "";
            SidChat.Note("› " + text);
            if (!SidLiveLink.I) { Reply("Commands are for Harbour Office admins: sign in with your admin account first."); return false; }
            SidLiveLink.I.StartCoroutine(RunRoutine(verb, Args(text)));
            return verb == "help" || verb == "?" || verb == "commands";
        }

        static List<string> Args(string text) =>
            text.TrimStart().Substring(1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(a => a.ToLowerInvariant()).ToList();

        static void Reply(string text)
        {
            LastReply = text; Replies++;
            SidChat.Note(text);
        }

        static IEnumerator RunRoutine(string verb, List<string> args)
        {
            if (!SidLiveLink.Running) { Reply("Commands are for Harbour Office admins: sign in with your admin account first."); yield break; }
            // a role granted (or removed) while playing: ask the database again before saying no
            if (SidLiveLink.StaffLevel < AdminLevel) yield return SidLiveLink.RefreshStaffLevel();
            if (SidLiveLink.StaffLevel < AdminLevel) { Reply("Commands are for Harbour Office admins."); yield break; }
            switch (verb)
            {
                case "help": case "?": case "commands": Help(); break;
                case "weather": yield return Weather(args); break;
                case "timeset": case "settime": TimeSet(args); break;
                case "time": Reply(TimeNow()); break;
                default: Reply("There's no command /" + verb + ". Type /help for the list."); break;
            }
        }

        static void Help()
        {
            Reply("/weather sunny · rain · rain low · rain high · storm · auto (add now for an instant change, 30m / 2h / 1d for how long). Changes the weather for every player.");
            if (!SidWorld.UsesSidneyTime || (SidWorld.I && !SidWorld.I.clockRunning))
                Reply("/timeset morning · noon · afternoon · evening · sunset · night · midnight · sunrise, or a time like 21:30 or 7pm. Changes the time in your town.");
            Reply("/time shows the day and time. Commands are only seen by you.");
        }

        // ------------------------------------------------------------ /weather
        /// <summary>What a /weather line asks for: set (choice 1-3, rain strength or -1 for the preset's own) or clear.</summary>
        public struct WeatherOrder { public bool clear; public int choice; public float rain; public bool instant; public int minutes; public string error; }

        public static WeatherOrder ParseWeather(IList<string> args)
        {
            var o = new WeatherOrder { rain = -1 };
            var words = new List<string>();
            foreach (var a in args)
            {
                var m = Regex.Match(a, @"^(\d+)(m|min|mins|h|hr|hrs|d|day|days)$");
                if (a == "now" || a == "instant" || a == "snap") o.instant = true;
                else if (a == "gradual" || a == "slow") o.instant = false;
                else if (m.Success)
                {
                    int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    char u = m.Groups[2].Value[0];
                    o.minutes = u == 'd' ? n * 1440 : u == 'h' ? n * 60 : n;
                    if (o.minutes < 5 || o.minutes > 7 * 1440) { o.error = "A weather duration is 5 minutes to 7 days (e.g. 30m, 2h, 1d)."; return o; }
                }
                else words.Add(a.TrimEnd('%'));
            }
            if (words.Count == 0) { o.error = "Which weather? Try /weather sunny, /weather rain low or /weather auto."; return o; }
            string w = words[0], level = words.Count > 1 ? words[1] : null;
            if (words.Count > 2 || (level != null && w != "rain" && w != "rainy")) { o.error = "I don't understand \"" + string.Join(" ", words) + "\". Type /help for examples."; return o; }
            switch (w)
            {
                case "sunny": case "sun": case "clear": case "dry": o.choice = 1; return o;
                case "auto": case "forecast": case "reset": case "off": case "normal": case "default": o.clear = true; return o;
                case "drizzle": o.choice = 2; o.rain = 0.15f; return o;
                case "light": o.choice = 2; return o;
                case "heavy": case "downpour": o.choice = 3; return o;
                case "storm": case "stormy": case "pouring": o.choice = 3; o.rain = 1f; return o;
                case "rain": case "rainy": break;
                default: o.error = "I don't know the weather \"" + w + "\". Try sunny, rain low, rain, rain high, storm or auto."; return o;
            }
            switch (level)
            {
                case null: case "medium": case "moderate": case "light": o.choice = 2; return o;
                case "low": case "little": case "soft": o.choice = 2; o.rain = 0.2f; return o;
                case "drizzle": o.choice = 2; o.rain = 0.15f; return o;
                case "high": case "heavy": case "hard": case "lots": o.choice = 3; return o;
                case "storm": case "max": o.choice = 3; o.rain = 1f; return o;
            }
            if (int.TryParse(level, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct) && pct >= 0 && pct <= 100)
            {
                // a strength in percent: light rain covers 15-55 %, heavy rain 60-100 %
                if (pct <= 57) { o.choice = 2; o.rain = Mathf.Clamp(pct, 15, 55) / 100f; }
                else { o.choice = 3; o.rain = Mathf.Clamp(pct, 60, 100) / 100f; }
                return o;
            }
            o.error = "Rain can be low, medium, high, storm or a strength from 0 to 100."; return o;
        }

        static IEnumerator Weather(List<string> args)
        {
            if (args.Count == 0) { Reply(WeatherNow() + " Try /weather sunny, /weather rain low or /weather auto."); yield break; }
            var o = ParseWeather(args);
            if (o.error != null) { Reply(o.error); yield break; }
            string token = null;
            yield return SidAccount.Token((t, e) => token = t);
            if (token == null) { Reply("Couldn't check your sign-in. Try again in a moment."); yield break; }
            var data = new D { { "requestId", Guid.NewGuid().ToString("N") }, { "op", o.clear ? "clear" : "set" }, { "transition", o.instant ? "instant" : "gradual" } };
            if (!o.clear)
            {
                data["choice"] = o.choice;
                if (o.rain >= 0) data["intensity"] = Math.Round(o.rain, 2);
                if (o.minutes > 0) data["durationMinutes"] = o.minutes;
            }
            SidFirebase.Reply r = null;
            yield return SidFirebase.Call("weatherControl", data, token, x => r = x);
            if (r == null || !r.Ok) { Reply("The weather didn't change: " + ServerProblem(r)); yield break; }
            var how = (o.instant ? "instant" : "gradual") + (o.minutes > 0 ? ", for " + Minutes(o.minutes) : o.clear ? "" : ", until cleared");
            Reply(o.clear
                ? "Weather override cleared (" + how + "): every game goes back to its own forecast."
                : "Weather for everyone: " + SidWorld.WeatherNames[o.choice] + (o.rain >= 0 ? " at " + Mathf.RoundToInt(o.rain * 100) + "% strength" : "") + " (" + how + ").");
            yield return SidLiveLink.RefreshAll();          // don't wait for the stream: the sky starts changing now
        }

        static string ServerProblem(SidFirebase.Reply r)
        {
            if (r == null) return "no answer from the Harbour Office server.";
            if (r.error == "NETWORK" || r.status == 404 || r.status >= 500 && string.IsNullOrEmpty(r.message))
                return "can't reach the Harbour Office server (its Cloud Functions may not be deployed yet).";
            if (!string.IsNullOrEmpty(r.message)) return r.message;
            return SidFirebase.Friendly(r);
        }

        static string Minutes(int m) => m % 1440 == 0 ? m / 1440 + (m == 1440 ? " day" : " days") : m % 60 == 0 ? m / 60 + (m == 60 ? " hour" : " hours") : m + " minutes";

        static string WeatherNow()
        {
            var w = SidWorld.I;
            if (!w) return "The weather shows once you're in town.";
            return w.AdminWeather > 0 ? "Weather now: " + SidWorld.WeatherNames[w.AdminWeather] + " (set by the Harbour Office)." : "Weather now: each game's own forecast (no override).";
        }

        // ------------------------------------------------------------ /timeset
        static readonly Dictionary<string, float> Named = new Dictionary<string, float>
        {
            { "sunrise", SidneyDayCycle.Sunrise }, { "dawn", SidneyDayCycle.Sunrise }, { "morning", 8 }, { "day", 12 }, { "noon", 12 }, { "midday", 12 }, { "afternoon", 15 },
            { "evening", 18 }, { "sunset", SidneyDayCycle.Sunset }, { "dusk", SidneyDayCycle.Sunset }, { "night", 22 }, { "midnight", 0 },
        };

        /// <summary>Clock minutes for a /timeset argument ("night", "21:30", "7pm", "7:15 am", "19"), as the town day
        /// counts them: it runs from 7 am through the night, so 1 am is 25:00.  -1 when it isn't a time.</summary>
        public static float ParseTime(IList<string> args)
        {
            var t = string.Join("", args).Replace(".", ":");
            if (t.Length == 0) return -1;
            float hours;
            if (Named.TryGetValue(t, out var h)) hours = h;
            else
            {
                var m = Regex.Match(t, @"^(\d{1,2})(?::(\d{2}))?(am|pm|a|p)?$");
                if (!m.Success) return -1;
                int hh = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), mm = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
                string ap = m.Groups[3].Value;
                if (mm > 59) return -1;
                if (ap.Length > 0) { if (hh < 1 || hh > 12) return -1; hh = hh % 12 + (ap[0] == 'p' ? 12 : 0); }
                else if (hh > 24) return -1;
                hours = (hh % 24) + mm / 60f;
            }
            float minutes = hours * 60;
            if (minutes < 7 * 60) minutes += 24 * 60;          // before 7 am: the night at the end of this town day
            return minutes;
        }

        static void TimeSet(List<string> args)
        {
            var g = SidGame.I; var w = SidWorld.I;
            if (!(g && g.Started && w)) { Reply("Start playing first: the time belongs to your town."); return; }
            if (SidWorld.UsesSidneyTime && w.clockRunning) { Reply(TimeNow() + " This town follows Sidney's real-time clock."); return; }
            if (args.Count == 0) { Reply(TimeNow() + " Try /timeset night or /timeset 7:30am."); return; }
            if ((SidOnline.InSession || SidOnline.Migrating) && !SidOnline.IsHost) { Reply("Only the town's host can change the time: everyone here follows their clock."); return; }
            float minutes = ParseTime(args);
            if (minutes < 0) { Reply("I don't know the time \"" + string.Join(" ", args) + "\". Try morning, noon, evening, night, midnight, 21:30 or 7pm."); return; }
            w.SetClock(minutes);
            Reply("Time set to " + SidSave.State.Clock + (SidOnline.InSession ? " for everyone in your town." : " in your town."));
        }

        static string TimeNow()
        {
            var g = SidGame.I;
            if (!(g && g.Started)) return "The clock runs once you're in town.";
            var s = SidSave.State;
            return "It's " + s.TownDate + ", " + s.Clock + ".";
        }
    }
}

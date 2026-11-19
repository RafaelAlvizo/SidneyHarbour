using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>What the Harbour Office sets for everyone, applied in this game (from sidneyHarbor/live):
    ///  - <b>weather</b>: an override of the sky for every player (SidWorld.SetAdminWeather); the player's own choice
    ///    is kept and comes back when the override ends.  Visitors in an online town follow their host as before;
    ///  - <b>announcements</b>: shown once as a toast and a chat line while they last;
    ///  - <b>maintenance</b>: nobody but staff starts or joins a game; players already in town get the warning time the
    ///    office chose, then the game saves and goes back to the title.  The database also refuses join tickets;
    ///  - <b>houses</b>: which houses players can buy, see but not buy, or not see at all (SidHouseOffers).
    /// Each change is reported back in the session heartbeat (SidLiveLink) so the office sees what games applied.</summary>
    public class SidHarbourOffice : MonoBehaviour
    {
        public static SidHarbourOffice I;

        static D Maint => SidLiveLink.Live.D("maintenance");
        public static bool MaintenanceOn => SidLiveLink.Running && Maint != null && Maint.B("enabled");
        public static string MaintenanceText { get { var m = Maint.S("message"); return "Sidney Harbour is closed for maintenance" + (string.IsNullOrEmpty(m) ? "." : ": " + m); } }
        /// <summary>Maintenance keeps this account out (staff can still play).</summary>
        public static bool MaintenanceBlocks => MaintenanceOn && SidLiveLink.StaffLevel < 1;
        /// <summary>The oldest game version the office still lets into online towns (sidneyHarbor/live/minVersion,
        /// for example "0.3.1"; absent or unreadable = no minimum).  Playing alone is never blocked by it.</summary>
        public static bool UpdateRequired
        {
            get
            {
                if (!SidLiveLink.Running) return false;
                return Version.TryParse(SidLiveLink.Live.S("minVersion"), out var min) && Version.TryParse(Application.version, out var mine) && mine < min;
            }
        }
        public static string UpdateText => "A newer version of Sidney Harbour is out (you have " + Application.version + "). Close the game and update it to visit towns online. You can keep playing on your own.";
        /// <summary>Seconds until maintenance sends this player to the title (-1 = not counting down).</summary>
        public static float MaintenanceCountdown => I && I.kickAt > 0 ? Mathf.Max(0, I.kickAt - Time.unscaledTime) : -1;
        /// <summary>The last announcement shown in this game (tests read it).</summary>
        public static string LastAnnouncement { get; private set; } = "";

        int weatherRev = -2;
        bool officeWeather;
        string shownAnnouncement, pendingAnnouncement; bool pendingImportant;
        float kickAt = -1, nextTick;
        GameObject notice; string noticeFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; }

        void Awake() { I = this; SidLiveLink.LiveChanged += OnLive; }
        void OnDestroy() { SidLiveLink.LiveChanged -= OnLive; if (I == this) I = null; }

        void OnLive()
        {
            ApplyWeather(false);
            Announcement();
            Maintenance();
            SidHouseOffers.OnLive();
        }

        // ------------------------------------------------------------ weather
        void ApplyWeather(bool expiredOnly)
        {
            var w = SidLiveLink.Live.D("weather");
            int rev = w != null ? w.I("rev", -1) : -1;
            int choice = w != null ? w.I("choice", 0) : 0;
            bool wanted = SidLiveLink.Running && w != null && w.S("mode") == "override" && choice >= 1 && choice <= 3 && !Expired(w);
            if (expiredOnly && wanted == officeWeather) return;
            bool changed = rev != weatherRev || wanted != officeWeather;
            weatherRev = rev;
            var world = SidWorld.I;
            if (world && changed)
            {
                float rain = w != null && w.TryGetValue("intensity", out var v) && v is double d ? (float)d : -1;
                bool snap = w != null && w.S("transition") == "instant";
                world.SetAdminWeather(wanted ? choice : 0, rain, snap);
                var g = SidGame.I;
                if (g && g.Started && rev >= 0 && (wanted || officeWeather))
                    SidHUD.I?.Toast(wanted ? "The Harbour Office has set the weather for everyone: " + SidWorld.WeatherNames[choice] + "." : "The Harbour Office's weather has ended: back to your own forecast.", SidUI.Sea, 5);
            }
            officeWeather = wanted;
            Report();
        }

        static bool Expired(D w) => w.TryGetValue("until", out var u) && u is double until && until <= SidFirebase.ServerNow;

        void Report()
        {
            var world = SidWorld.I;
            if (weatherRev < 0 || !world) { SidLiveLink.WeatherReport = null; return; }
            bool following = SidWeather.I && SidWeather.I.FollowingHost;
            int effective = following ? SidWeather.I.HostChoice : world.WeatherChoice;
            SidLiveLink.WeatherReport = new D { { "rev", weatherRev }, { "choice", Mathf.Clamp(effective, 0, 3) }, { "override", world.AdminWeather > 0 }, { "following", following } };
            SidLiveLink.Nudge();
        }

        // ------------------------------------------------------------ announcements
        void Announcement()
        {
            var a = SidLiveLink.Live.D("announcement");
            if (a == null) { pendingAnnouncement = null; return; }
            var id = a.S("id");
            if (id == shownAnnouncement || (a.TryGetValue("until", out var u) && u is double until && until <= SidFirebase.ServerNow)) return;
            pendingAnnouncement = id; pendingImportant = a.S("level") == "important";
        }

        void ShowAnnouncement()
        {
            var a = SidLiveLink.Live.D("announcement");
            if (a == null || a.S("id") != pendingAnnouncement) { pendingAnnouncement = null; return; }
            shownAnnouncement = pendingAnnouncement; pendingAnnouncement = null;
            var text = a.S("text");
            LastAnnouncement = text;
            SidHUD.I?.Toast("Harbour Office: " + text, pendingImportant ? SidUI.Coral : SidUI.Sea, pendingImportant ? 10 : 7);
            SidChat.Note("Harbour Office: " + text);
            SidAudio.Play("bell", 0.5f, true);
        }

        // ------------------------------------------------------------ maintenance
        void Maintenance()
        {
            var m = Maint;
            bool on = MaintenanceBlocks;
            var g = SidGame.I;
            if (on && kickAt < 0 && g && g.Started)
            {
                float grace = Mathf.Clamp(m.F("graceSec", 120), 0, 600);
                kickAt = Time.unscaledTime + grace; nextTick = 0;
                if (grace > 0) SidHUD.I?.Toast(MaintenanceText + " Your game will save and return to the title in " + Mathf.CeilToInt(grace) + " seconds.", SidUI.Coral, 10);
            }
            if (!on && kickAt > 0) { kickAt = -1; if (g && g.Started) SidHUD.I?.Toast("Maintenance was called off. Carry on!", SidUI.Sea, 5); }
            SidLiveLink.Nudge();
        }

        void Update()
        {
            var g = SidGame.I;
            if (!SidLiveLink.Running) { if (officeWeather && SidWorld.I) { SidWorld.I.SetAdminWeather(0, -1, false); officeWeather = false; } kickAt = -1; }
            // a timed override ends on the server clock even before the office's sweep updates the record
            if (officeWeather && Time.frameCount % 60 == 0) ApplyWeather(true);
            if (pendingAnnouncement != null && g && g.Started && g.Mode == SidGame.GameMode.Play) ShowAnnouncement();
            if (kickAt > 0)
            {
                if (!(g && g.Started)) kickAt = -1;
                else if (Time.unscaledTime >= kickAt)
                {
                    kickAt = -1;
                    StartCoroutine(SidModeration.ToTitle("Closed for maintenance", MaintenanceText + "\n\nYour game was saved. You can come back as soon as the harbour reopens.", null));
                }
                else if (Time.unscaledTime >= nextTick)
                {
                    float left = kickAt - Time.unscaledTime;
                    nextTick = Time.unscaledTime + (left > 35 ? 30 : left > 12 ? 10 : 100);
                    if (left > 1) SidHUD.I?.Toast("Maintenance: the game saves and returns to the title in " + Mathf.CeilToInt(left) + " s.", SidUI.Coral, 4);
                }
            }
            TitleNotice();
        }

        // ------------------------------------------------------------ the title screen's notice
        /// <summary>On the title screen: why play is closed (maintenance, a ban or a timeout), bottom left.</summary>
        void TitleNotice()
        {
            var g = SidGame.I;
            string text = null;
            if (g && !g.Started && g.Mode == SidGame.GameMode.Menu && SidUI.RootRT)
                text = SidModeration.Blocked ? SidModeration.BlockedMessage : MaintenanceBlocks ? MaintenanceText : UpdateRequired ? UpdateText : null;
            if (text == noticeFor && (notice != null) == (text != null)) return;
            if (notice) Destroy(notice);
            notice = null; noticeFor = text;
            if (text == null) return;
            var card = SidUI.Panel(SidUI.RootRT, SidUI.Cream, SidUI.RoundLg, "Harbour Office notice", true);
            var r = ((RectTransform)card.transform).At(new Vector2(0, 0), new Vector2(84, 110), new Vector2(760, 150));
            r.pivot = new Vector2(0, 0); r.anchoredPosition = new Vector2(84, 96);
            var col = SidUI.VStack(r, 4, 22); col.Fill();
            SidUI.Label(col, "From the Harbour Office", 20, SidUI.Heavy, SidUI.Coral).rectTransform.Size(0, 28);
            var t = SidUI.Label(col, text, 21, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft); t.supportRichText = false;
            t.rectTransform.Size(0, 90);
            card.raycastTarget = false;
            notice = card.gameObject;
        }
    }
}

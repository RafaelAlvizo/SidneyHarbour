using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The jobs a player can take on in town.  The byte values travel in SidNetPlayer.JobDuty: never renumber.</summary>
    public enum SidJob : byte { None = 0, Taxi = 1, Delivery = 2, Cashier = 3 }

    /// <summary>Jobs in town (Jobs update): <b>taxi driver</b> (<see cref="SidJobTaxi"/>), <b>delivery worker</b>
    /// (<see cref="SidJobDelivery"/>) and <b>store cashier</b> (<see cref="SidJobCashier"/>).  One shift at a time, started and
    /// ended on the phone's Jobs page (or, for a cashier, at the register itself).  Every finished task pays coins:
    /// <list type="bullet">
    /// <item>the pay per task is adjustable without code: <c>Resources/sidney_jobs.json</c> for the build, and the Harbour
    /// Office's <c>sidneyHarbor/live/jobs</c> (<c>{ "taxi": 20, "delivery": 20, "cashier": 10 }</c>) for every linked game at
    /// once (see <see cref="PayFor"/>);</item>
    /// <item>pay is awarded once per task: every task has an id, and <see cref="Award"/> refuses an id it has paid before.
    /// Tasks for another player (a ride, a delivery, a checkout) are also checked by the host, which pays each one once
    /// (SidNetPlayerJobs.cs).</item>
    /// </list>
    /// What to do next is always on screen: the goal card under the minimap (<see cref="Goal"/>, through SidQuests), the goal
    /// flag on the minimap and, out in town, a route on the minimap to the next stop.  Townsfolk play the customers, so every
    /// job works alone; online, other players can be customers too (<see cref="SidJobCustomer"/>).</summary>
    public class SidJobs : MonoBehaviour
    {
        public static SidJobs I;
        /// <summary>The job of the shift in progress (None between shifts).</summary>
        public static SidJob Current { get; private set; }
        public static int ShiftEarned { get; private set; }
        public static int ShiftTasks { get; private set; }
        /// <summary>Tasks paid in this run of the game (tests read it).</summary>
        public static int Paid { get; private set; }
        /// <summary>A shift started or ended, or a task was paid (the phone's Jobs page refreshes).</summary>
        public static event Action Changed;

        internal SidJobTaxi taxi;
        internal SidJobDelivery delivery;
        internal SidJobCashier cashier;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Current = SidJob.None; ShiftEarned = ShiftTasks = Paid = 0; Changed = null; paid.Clear(); table = null; nextTask = 0; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I || !SidGame.I) return;           // only in the town scene
            new GameObject("Sidney Jobs").AddComponent<SidJobs>();
        }

        void Awake()
        {
            I = this;
            taxi = gameObject.AddComponent<SidJobTaxi>();
            delivery = gameObject.AddComponent<SidJobDelivery>();
            cashier = gameObject.AddComponent<SidJobCashier>();
            gameObject.AddComponent<SidJobCustomer>();
            SidGame.Handlers[SidKind.Job] = Use;
            SidGame.OnModeChanged += ModeChanged;
        }

        void OnDestroy()
        {
            SidGame.OnModeChanged -= ModeChanged;
            if (SidGame.Handlers.TryGetValue(SidKind.Job, out var h) && h == (Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Job);
            if (I == this) I = null;
        }

        /// <summary>Back to the title screen ends the shift (and any order or ride you were waiting for).</summary>
        void ModeChanged(SidGame.GameMode was, SidGame.GameMode now)
        {
            if (now != SidGame.GameMode.Menu) return;
            Stop(null, true);
            SidJobCustomer.CancelAll(true);
        }

        // ------------------------------------------------------------ pay
        [Serializable] class PayTable { public int taxi = SidEconomy.TaxiPay, delivery = SidEconomy.DeliveryPay, cashier = SidEconomy.OrderPay; }
        static PayTable table;
        /// <summary>The most one task may pay, whatever the settings say.</summary>
        public const int MaxPay = 1000;

        public static string Key(SidJob j) => j == SidJob.Taxi ? "taxi" : j == SidJob.Delivery ? "delivery" : j == SidJob.Cashier ? "cashier" : "";
        public static string Title(SidJob j) => j == SidJob.Taxi ? "Taxi driver" : j == SidJob.Delivery ? "Delivery worker" : j == SidJob.Cashier ? "Store cashier" : "";

        /// <summary>Coins for one finished task: the Harbour Office's live value when it sets one (sidneyHarbor/live/jobs), else
        /// Resources/sidney_jobs.json, else SidEconomy's (150 a ride, 120 a delivery and 45 a department store checkout; the other counters pay their share of
        /// the cashier pay: <see cref="CounterPay"/>).</summary>
        public static int PayFor(SidJob job)
        {
            if (job == SidJob.None) return 0;
            int live = SidLiveLink.Running ? SidLiveLink.Live.D("jobs").I(Key(job), -1) : -1;
            if (live >= 0) return Mathf.Min(live, MaxPay);
            if (table == null)
            {
                table = new PayTable();
                var ta = Resources.Load<TextAsset>("sidney_jobs");
                if (ta)
                {
                    try { JsonUtility.FromJsonOverwrite(ta.text, table); }
                    catch (Exception e) { Debug.LogWarning("jobs: Resources/sidney_jobs.json could not be read (" + e.Message + "); using the default pay"); }
                }
            }
            int v = job == SidJob.Taxi ? table.taxi : job == SidJob.Delivery ? table.delivery : table.cashier;
            return Mathf.Clamp(v, 0, MaxPay);
        }
        /// <summary>Coins for one customer at a counter (a venue id): the cashier pay times the counter's share
        /// (SidEconomy.CounterShare: the checkout all of it, the coffee bar, the library desk and the E tills less).</summary>
        public static int CounterPay(string venueId) => Mathf.Clamp(Mathf.RoundToInt(PayFor(SidJob.Cashier) * SidEconomy.CounterShare(venueId)), 0, MaxPay);
        /// <summary>"150 coins per ride"; the cashier job names the range of its counters ("15-45 coins per customer").</summary>
        public static string PayText(SidJob job) => job == SidJob.Cashier
            ? CounterPay("") + "-" + CounterPay(SidDepartmentStore.StoreId) + " coins per customer"
            : PayFor(job) + " coins " + (job == SidJob.Taxi ? "per ride" : job == SidJob.Delivery ? "per delivery" : "per task");

        static readonly HashSet<string> paid = new HashSet<string>();
        static readonly string RunId = Guid.NewGuid().ToString("N").Substring(0, 8);
        static uint nextTask;
        /// <summary>A task id no other task of this run has (tasks for another player use the host's ids instead).</summary>
        public static string NewTaskId(string prefix) => prefix + "-" + RunId + "-" + (++nextTask);
        public static bool WasPaid(SidJob job, string task) => paid.Contains(Key(job) + ":" + task);

        /// <summary>Pay one finished task into the purse, once: a task id that was paid before pays nothing.  Returns the coins
        /// paid.  <paramref name="what"/> names the task on the toast ("Ride to the marina").</summary>
        public static int Award(SidJob job, string task, string what, bool toast = true, string venue = null)
        {
            var s = SidSave.State; var g = SidGame.I;
            if (job == SidJob.None || string.IsNullOrEmpty(task) || s == null || !(g && g.Started)) return 0;
            if (!paid.Add(Key(job) + ":" + task)) { Debug.LogWarning("jobs: task " + task + " was already paid"); return 0; }
            int pay = job == SidJob.Cashier && venue != null ? CounterPay(venue) : PayFor(job);
            s.coins += pay; s.jobEarned += pay;
            if (job == SidJob.Taxi) s.jobRides++; else if (job == SidJob.Delivery) s.jobDeliveries++; else s.jobCheckouts++;
            ShiftEarned += pay; ShiftTasks++; Paid++;
            SidTasks.Count(SidTasks.Job);
            SidSave.Save();
            if (toast)
            {
                SidAudio.Play("coin", 0.7f);
                SidHUD.I?.Toast("+" + pay + " coins · " + what, SidUI.Gold, 4);
            }
            Debug.Log("jobs: paid " + pay + " coins for " + Key(job) + " task " + task + " (" + what + ")");
            Raise();
            return pay;
        }

        /// <summary>A tip on top of a task's pay (a happy café customer): into the purse and the shift's earnings, but not a
        /// task of its own.  Returns the coins added.</summary>
        public static int Tip(SidJob job, int coins, string what)
        {
            var s = SidSave.State; var g = SidGame.I;
            if (job == SidJob.None || coins <= 0 || s == null || !(g && g.Started)) return 0;
            coins = Mathf.Min(coins, MaxPay);
            s.coins += coins; s.jobEarned += coins;
            ShiftEarned += coins;
            SidSave.Save();
            Debug.Log("jobs: tip of " + coins + " coins for " + Key(job) + " (" + what + ")");
            Raise();
            return coins;
        }

        internal static void Raise() { try { Changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }

        // ------------------------------------------------------------ shifts
        /// <summary>Start a shift (a cashier names the venue: <see cref="SidJobCashier.Venues"/>).  A shift already running ends
        /// first.  False (with a note on screen) when the job can't start here.</summary>
        public static bool Start(SidJob job, string venue = null)
        {
            var g = SidGame.I;
            if (!I || job == SidJob.None || !(g && g.Started)) return false;
            if (job == SidJob.Cashier && !I.cashier.CanStart(venue, out var why)) { SidHUD.I?.Toast(why, SidUI.Coral, 4); return false; }
            if (Current == job && job != SidJob.Cashier) { SidHUD.I?.Toast("You're already on a " + Title(job).ToLowerInvariant() + " shift.", SidUI.Sea, 3); return false; }
            if (Current != SidJob.None) Stop(null, true);
            Current = job; ShiftEarned = 0; ShiftTasks = 0;
            switch (job)
            {
                case SidJob.Taxi: I.taxi.Begin(); break;
                case SidJob.Delivery: I.delivery.Begin(); break;
                case SidJob.Cashier: I.cashier.Begin(venue); break;
            }
            SidAudio.Play("chime_soft", 0.5f, true);
            Raise();
            return true;
        }

        /// <summary>End the shift.  <paramref name="why"/> replaces the usual summary toast; quiet shows none.</summary>
        public static void Stop(string why = null, bool quiet = false)
        {
            if (Current == SidJob.None || !I) return;
            var was = Current; string role = ShiftTitle(was); Current = SidJob.None;
            switch (was)
            {
                case SidJob.Taxi: I.taxi.End(); break;
                case SidJob.Delivery: I.delivery.End(); break;
                case SidJob.Cashier: I.cashier.End(); break;
            }
            I.Unguide();
            if (!quiet)
                SidHUD.I?.Toast(why ?? (ShiftTasks == 0 ? "Your " + role.ToLowerInvariant() + " shift is over."
                    : "Shift over: " + ShiftTasks + (ShiftTasks == 1 ? " task, " : " tasks, ") + ShiftEarned + " coins earned. Thanks!"), SidUI.Sea, 5);
            Raise();
        }

        // ------------------------------------------------------------ what to do next
        /// <summary>The goal card's job line (SidQuests.Current): the shift's next step, or what you're waiting for as a customer.</summary>
        public static SidQuests.Goal Goal()
        {
            if (!I || !(SidGame.I && SidGame.I.Started)) return default;
            SidQuests.Goal g = default;
            switch (Current)
            {
                case SidJob.Taxi: g = I.taxi.Goal(); break;
                case SidJob.Delivery: g = I.delivery.Goal(); break;
                case SidJob.Cashier: g = I.cashier.Goal(); break;
            }
            if (!g.Has) g = SidJobCustomer.Goal();
            return g;
        }

        /// <summary>The shift's heading on the goal card: "Taxi driver · 300 coins this shift".</summary>
        static string ShiftTitle(SidJob job) => job == SidJob.Cashier && I && I.cashier && I.cashier.CurrentVenue?.id == SidLibrary.StoreId
            ? "Librarian" : Title(job);
        internal static string Heading(SidJob job) => ShiftTitle(job) + (ShiftEarned > 0 ? " · " + ShiftEarned + " coins this shift" : " · " + (job == SidJob.Cashier ? PayText(job) : PayFor(job) + " coins a task"));

        Vector3? guided; string guidedLabel; bool routeMine;
        /// <summary>Directions on the minimap to the shift's next stop (null: none).  A route is only planned again when the stop
        /// moves more than <paramref name="tolerance"/> metres or the step changes, so a route you finish stays finished.</summary>
        internal void Guide(Vector3? to, string label, float tolerance = 12f)
        {
            if (!to.HasValue) { Unguide(); return; }
            if (guided.HasValue && guidedLabel == label && Flat(guided.Value - to.Value).magnitude < tolerance) return;
            guided = to; guidedLabel = label;
            if (SidPlayer.I && SidPlayer.I.InInterior) { routeMine = false; return; }     // below the town: the goal flag points the way
            SidRoute.Start(to.Value, label);
            routeMine = true;
        }

        internal void Unguide()
        {
            if (routeMine && SidRoute.Active && SidRoute.Label == guidedLabel) SidRoute.End();
            guided = null; guidedLabel = null; routeMine = false;
        }

        // ------------------------------------------------------------ online (SidNetPlayerJobs.cs)
        /// <summary>The shift as published to everyone (SidNetPlayer.JobDuty).</summary>
        internal static SidNetPlayer.JobDuty NetDuty()
        {
            if (!I || Current == SidJob.None) return default;
            switch (Current)
            {
                case SidJob.Taxi: return new SidNetPlayer.JobDuty { job = (byte)SidJob.Taxi, busy = (byte)(I.taxi.HasFare ? 1 : 0) };
                case SidJob.Delivery: return new SidNetPlayer.JobDuty { job = (byte)SidJob.Delivery, busy = (byte)(I.delivery.HasOrder ? 1 : 0) };
                default: return I.cashier.Duty();
            }
        }

        /// <summary>The host gave us a player customer.</summary>
        internal static void NetAssigned(SidNetPlayer.JobKind kind, ulong customer, uint serial, byte place)
        {
            if (I && kind == SidNetPlayer.JobKind.Ride) I.taxi.Assigned(customer, serial, place);
            else if (I && kind == SidNetPlayer.JobKind.Delivery) I.delivery.Assigned(customer, serial, place);
            else SidNetPlayer.JobRelease(kind, customer, serial);
        }

        internal static void NetCancelled(SidNetPlayer.JobKind kind, ulong customer, uint serial)
        {
            if (!I) return;
            if (kind == SidNetPlayer.JobKind.Ride) I.taxi.Cancelled(customer, serial);
            else if (kind == SidNetPlayer.JobKind.Delivery) I.delivery.Cancelled(customer, serial);
        }

        /// <summary>The host checked a task for a player customer and it's done: pay it (once).</summary>
        internal static void NetPaid(SidNetPlayer.JobKind kind, ulong customer, uint serial)
        {
            if (!I) return;
            switch (kind)
            {
                case SidNetPlayer.JobKind.Ride: I.taxi.Paid(customer, serial); break;
                case SidNetPlayer.JobKind.Delivery: I.delivery.Paid(customer, serial); break;
                case SidNetPlayer.JobKind.Checkout: I.cashier.NetPaid(customer, serial); break;
            }
        }

        internal static void NetRefused(SidNetPlayer.JobKind kind, ulong customer, uint serial)
        {
            if (!I) return;
            switch (kind)
            {
                case SidNetPlayer.JobKind.Ride: I.taxi.Refused(customer, serial); break;
                case SidNetPlayer.JobKind.Delivery: I.delivery.Refused(customer, serial); break;
                case SidNetPlayer.JobKind.Checkout: I.cashier.NetRefused(customer, serial); break;
            }
        }

        // ------------------------------------------------------------ interaction (SidKind.Job)
        static void Use(SidInteractable it)
        {
            if (!it || !I) return;
            var id = it.id ?? "";
            if (id.StartsWith("cashier:", StringComparison.Ordinal)) I.cashier.Use(it);
            else if (id.StartsWith("counter:", StringComparison.Ordinal)) I.cashier.UseCounter(it);
            else if (id.StartsWith("delivery:", StringComparison.Ordinal)) I.delivery.Use(it);
        }

        /// <summary>A job interaction point (kind <see cref="SidKind.Job"/>), parented and placed.</summary>
        internal static SidInteractable Point(string id, string verb, string label, Transform parent, Vector3 world, float radius, Func<bool> available = null)
        {
            var go = new GameObject("Job point " + id);
            if (parent) go.transform.SetParent(parent, true);
            go.transform.position = world;
            var it = go.AddComponent<SidInteractable>();
            it.kind = SidKind.Job; it.id = id; it.verb = verb; it.label = label; it.radius = radius; it.available = available;
            return it;
        }

        internal static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        internal static float FlatDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;

        static readonly string[] Names = {
            "Maya", "Oliver", "Priyanka", "Ben", "Sofia", "Liam", "Hannah", "Noah", "Aiko", "Mateo", "Chloe", "Ethan", "Zara", "Lucas",
            "Ivy", "Owen", "Leah", "Felix", "Nadia", "Theo", "Ruby", "Kai", "Elena", "Jonah", "Mila", "Arjun", "Clara", "Sam" };
        /// <summary>A townsperson's first name for a customer, from a seed (the same seed gives the same name everywhere).</summary>
        internal static string NameFor(int seed) => Names[(int)((uint)seed % (uint)Names.Length)];

        // ------------------------------------------------------------ the phone's Jobs page
        /// <summary>SidPhone's "Jobs" tab: the three jobs, their pay, your totals and the shift buttons; online, ordering a
        /// delivery from another player.</summary>
        public static void PhonePage(RectTransform content)
        {
            var s = SidSave.State;
            var page = SidUI.VStack(content, 18, 0, TextAnchor.UpperLeft, true); page.Fill();
            var head = SidUI.Label(page, "Work in town", 40, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft); head.rectTransform.Size(0, 52);
            string status = Current == SidJob.None ? "You're off duty. Pick a job: every finished task pays straight into your purse."
                : "On shift: " + ShiftTitle(Current) + (Current == SidJob.Cashier && I ? " at " + I.cashier.CurrentVenueLabel : "") + " · " + ShiftTasks + (ShiftTasks == 1 ? " task · " : " tasks · ") + ShiftEarned + " coins so far.";
            var st = SidUI.Label(page, status, 23, SidUI.Bold, Current == SidJob.None ? SidUI.InkSoft : SidUI.SageDark, TextAnchor.UpperLeft); st.rectTransform.Size(0, 34);
            var row = SidUI.HStack(page, 22, 0, TextAnchor.UpperLeft, true); row.Size(0, 560);
            JobCard(row, SidJob.Taxi, "Pick up townsfolk waiting by the road (and players who ask for a player taxi at a taxi stand) and drive them where they're going. Any car you can drive will do.",
                s != null ? s.jobRides + (s.jobRides == 1 ? " ride given" : " rides given") : "");
            JobCard(row, SidJob.Delivery, "Collect an order at a shop's door, then hand it to the customer or leave it on the doorstep of the right neighbour's house. Walk, or take your car.",
                s != null ? s.jobDeliveries + (s.jobDeliveries == 1 ? " delivery made" : " deliveries made") : "");
            CashierCard(row, s != null ? s.jobCheckouts + (s.jobCheckouts == 1 ? " customer checked out" : " customers checked out") : "");
            var foot = SidUI.HStack(page, 16, 0, TextAnchor.MiddleLeft); foot.Size(0, 66);
            var total = SidUI.Label(foot, s != null ? "Earned from jobs so far: " + s.jobEarned.ToString("N0") + " coins" : "", 22, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft);
            total.rectTransform.Size(560, 60);
            SidJobCustomer.PhoneButtons(foot);
        }

        static void JobCard(RectTransform row, SidJob job, string blurb, string tally)
        {
            var card = Card(row, job);
            Line(card, blurb, 21, SidUI.Body, SidUI.Ink, 190);
            Line(card, tally, 20, SidUI.Bold, SidUI.InkSoft, 30);
            bool on = Current == job;
            var b = SidUI.Button(card, on ? "End shift" : "Start shift", () =>
            {
                if (Current == job) Stop(); else Start(job);
                SidPhone.Close();
            }, on ? SidUI.Style.Danger : SidUI.Style.Primary, 24, 0, 62);
            ((RectTransform)b.transform).Size(0, 62);
        }

        static void CashierCard(RectTransform row, string tally)
        {
            var card = Card(row, SidJob.Cashier);
            Line(card, "Work the register: scan each item with E, then take payment. Walk away and a townsperson takes over the till again.", 20, SidUI.Body, SidUI.Ink, 112);
            Line(card, tally, 20, SidUI.Bold, SidUI.InkSoft, 28);
            var grid = SidUI.Grid(card, new Vector2(214, 46), new Vector2(8, 8), 2); grid.Size(0, 4 * 54);
            if (I)
                foreach (var v in I.cashier.Venues)
                {
                    var venue = v;
                    string who = SidJobCashier.CashierName(v);
                    bool mine = Current == SidJob.Cashier && I.cashier.CurrentVenue == v;
                    bool here = I.cashier.PlayerInside(v);
                    string label = mine ? v.shortLabel + " · end" : who != null ? v.shortLabel + " · " + who : here ? v.shortLabel + " · work here" : v.shortLabel;
                    var b = SidUI.Button(grid, label, () =>
                    {
                        if (Current == SidJob.Cashier && I.cashier.CurrentVenue == venue) { Stop(); SidPhone.Close(); return; }
                        if (I.cashier.PlayerInside(venue)) { SidPhone.Close(); Start(SidJob.Cashier, venue.id); return; }
                        I.cashier.HeadTo(venue);
                        SidPhone.Close();
                    }, mine ? SidUI.Style.Danger : SidUI.Style.Secondary, 18, 214, 46);
                    b.interactable = mine || who == null;
                }
        }

        static RectTransform Card(RectTransform row, SidJob job)
        {
            var panel = SidUI.Panel(row, SidUI.Cream, SidUI.RoundLg, "Job " + Key(job), true);
            var r = (RectTransform)panel.transform; r.Flex(1, 1);
            var stack = SidUI.VStack(r, 10, 22, TextAnchor.UpperLeft, true); stack.Fill();
            var t = SidUI.Label(stack, Title(job), 30, SidUI.Title, Current == job ? SidUI.SageDark : SidUI.Ink, TextAnchor.UpperLeft); t.rectTransform.Size(0, 40);
            var p = SidUI.Label(stack, PayText(job), 22, SidUI.Heavy, SidUI.Gold, TextAnchor.UpperLeft);
            p.rectTransform.Size(0, 32);
            return stack;
        }

        static void Line(RectTransform parent, string text, int size, Font font, Color color, float height)
        {
            var l = SidUI.Label(parent, text, size, font, color, TextAnchor.UpperLeft);
            l.rectTransform.Size(0, height);
        }
    }
}

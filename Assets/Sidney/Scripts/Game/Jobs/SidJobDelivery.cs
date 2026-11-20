using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The delivery worker job (SidJobs).  Orders come in one at a time: pick the order up at a shop's door (E at
    /// "Pick up the order" on the pavement), then either hand it to the customer (E at them: a townsperson waiting in town, a
    /// neighbour going about their day, or online a player who ordered from their phone) or leave it on the doorstep of the
    /// right house (E at the door of a house no player lives in: the NPC houses and the residents' houses).  Walk or drive.
    /// SidJobs pays each delivery once; a delivery to a player is confirmed by the host first (the courier must be beside
    /// them), and the player receives what they ordered.</summary>
    public class SidJobDelivery : MonoBehaviour
    {
        /// <summary>Where orders are picked up.  The index travels with a player's order (SidNetPlayer.JobAsk.place): never reorder.</summary>
        public static readonly (string store, string[] goods)[] Pickups =
        {
            ("cafe", new[] { "a box of scones", "two coffees to go", "a bag of croissants" }),
            ("restaurant", new[] { "a fish and chips dinner", "a pot of chowder", "a lemon tart" }),
            ("market", new[] { "a bag of groceries", "a crate of apples", "a box of fresh eggs" }),
            ("flowers", new[] { "a bouquet of sweet peas", "a potted fern", "a bunch of dahlias" }),
            ("dept", new[] { "a parcel", "a new kettle", "a box of light bulbs" }),
            ("supplies", new[] { "a roll of fabric", "a sewing kit", "a bundle of thread" }),
            ("books", new[] { "a stack of books", "a parcel of maps", "a new cookbook" }),
        };

        enum To { House, Person, Neighbour, Player }
        sealed class Order
        {
            public string task, item, who;
            public int pickup; public SidStore store; public Vector3 pickupAt;
            public To to; public Vector3 dropAt;
            public SidJobActor actor; public SidNPC neighbour;
            public ulong client; public uint serial; public bool doneSent; public float doneAt;
            public bool carrying;
            public SidInteractable pickPoint, dropPoint;
        }
        Order order;
        float nextOrderAt;
        GameObject parcel;
        static Material cardboard;

        public bool HasOrder => order != null;

        internal void Begin()
        {
            SidCozyData.Load();
            nextOrderAt = Time.time + 1.5f;
            SidHUD.I?.Toast("Delivery shift started! Your first order is coming in.", SidUI.Gold, 4);
        }

        internal void End()
        {
            if (order != null)
            {
                if (order.to == To.Player && !order.doneSent) SidNetPlayer.JobRelease(SidNetPlayer.JobKind.Delivery, order.client, order.serial);
                Clear(order, true);
            }
            order = null;
            DropParcel();
        }

        void Clear(Order o, bool customerLeaves)
        {
            if (o.pickPoint) Destroy(o.pickPoint.gameObject);
            if (o.dropPoint) Destroy(o.dropPoint.gameObject);
            if (o.actor && customerLeaves) o.actor.Leave(o.actor.transform.forward, 4f);
        }

        // ------------------------------------------------------------ orders
        static SidStore Store(int i) => i >= 0 && i < Pickups.Length ? SidStore.Get(Pickups[i].store) : null;
        static Vector3 Ground(Vector3 p) { p.y = SidCozyData.Ground(p, 0.2f) + 0.02f; return p; }

        void NewNpcOrder()
        {
            var options = Enumerable.Range(0, Pickups.Length).Where(i => Store(i) && Store(i).outside).ToList();
            if (options.Count == 0) return;
            var pl = SidPlayer.I; var here = pl ? pl.transform.position : Vector3.zero;
            // a shop not right where you're standing, if there is one
            var far = options.Where(i => SidJobs.FlatDistance(Store(i).DoorPosition, here) > 25f).ToList();
            int pick = (far.Count > 0 ? far : options)[Random.Range(0, (far.Count > 0 ? far : options).Count)];
            var store = Store(pick);
            var goods = Pickups[pick].goods;
            var o = new Order { task = SidJobs.NewTaskId("delivery"), item = goods[Random.Range(0, goods.Length)], pickup = pick, store = store, pickupAt = Ground(store.DoorPosition) };
            if (!PickCustomer(o)) return;
            Offer(o);
            SidHUD.I?.Toast("New order: " + o.item + " from " + store.label + " for " + o.who + ".", SidUI.Gold, 5);
        }

        /// <summary>Who the order is for: a house no player lives in, a neighbour out and about, or a townsperson waiting.</summary>
        bool PickCustomer(Order o)
        {
            var from = o.pickupAt;
            if (Random.value < 0.55f && SidHousing.I)
            {
                var doors = SidHousing.I.ResidentDoors().Where(d => d.door && SidJobs.FlatDistance(d.door.position, from) > 50f && SidJobs.FlatDistance(d.door.position, from) < 420f).ToList();
                if (doors.Count > 0)
                {
                    var d = doors[Random.Range(0, doors.Count)];
                    o.to = To.House; o.who = d.plot.label;
                    o.dropAt = Ground(d.door.position + d.plot.Forward * 1.4f);
                    return true;
                }
            }
            if (Random.value < 0.4f)
            {
                var out_ = SidNPC.All.Where(n => n && !n.atHome && !n.InsideStore && !n.talking && n.person != null && SidJobs.FlatDistance(n.transform.position, from) > 40f && n.transform.position.y > -5f).ToList();
                if (out_.Count > 0)
                {
                    var n = out_[Random.Range(0, out_.Count)];
                    o.to = To.Neighbour; o.neighbour = n; o.who = n.person.first;
                    return true;
                }
            }
            // a townsperson waiting at one of the town's stops or favourite spots
            var spots = new List<Vector3>();
            foreach (var p in SidCozyData.Places) spots.Add(p.stand);
            foreach (var a in SidSpots.Anchors.Values) spots.Add(a);
            spots = spots.Where(s => SidJobs.FlatDistance(s, from) > 50f).ToList();
            if (spots.Count == 0) return false;
            int seed = Random.Range(1, int.MaxValue);
            var at = Ground(spots[Random.Range(0, spots.Count)] + new Vector3(Random.Range(-1.5f, 1.5f), 0, Random.Range(-1.5f, 1.5f)));
            o.to = To.Person; o.who = SidJobs.NameFor(seed); o.dropAt = at;
            o.actor = SidJobActor.Spawn(seed, o.who, at, Random.Range(0f, 360f));
            return o.actor;
        }

        void Offer(Order o)
        {
            order = o;
            o.pickPoint = SidJobs.Point("delivery:pickup", "Pick up the order", o.item, null, o.pickupAt + Vector3.up * 1.0f, 2.4f);
            SidAudio.Play("phone", 0.4f, true);
        }

        /// <summary>The host gave us a player's order.</summary>
        internal void Assigned(ulong customer, uint serial, byte place)
        {
            var store = Store(place);
            if (SidJobs.Current != SidJob.Delivery || !store || (order != null && (order.carrying || order.to == To.Player)))
            {
                SidNetPlayer.JobRelease(SidNetPlayer.JobKind.Delivery, customer, serial);
                return;
            }
            if (order != null) { Clear(order, true); order = null; }
            var p = SidNetPlayer.ById(customer);
            string what = p && !string.IsNullOrEmpty(p.AskNote) ? p.AskNote : Pickups[place].goods[0];
            var o = new Order { item = what, pickup = place, store = store, pickupAt = Ground(store.DoorPosition), to = To.Player, client = customer, serial = serial, who = p ? p.PlayerName : "a friend" };
            Offer(o);
            SidHUD.I?.Toast(o.who + " ordered " + o.item + "! Pick it up at " + store.label + ".", SidUI.Gold, 5);
        }

        internal void Cancelled(ulong customer, uint serial)
        {
            if (order == null || order.to != To.Player || order.client != customer || order.serial != serial) return;
            SidHUD.I?.Toast(order.who + " cancelled their order.", SidUI.Coral, 4);
            Clear(order, false); order = null; DropParcel(); nextOrderAt = Time.time + 4f;
        }

        internal void Paid(ulong customer, uint serial)
        {
            var p = SidNetPlayer.ById(customer);
            bool ours = order != null && order.to == To.Player && order.client == customer && order.serial == serial;
            SidJobs.Award(SidJob.Delivery, "delivery-" + (p ? p.Key : customer.ToString()) + "-" + serial, "Delivered " + (ours ? order.item : "an order") + " to " + (p ? p.PlayerName : "a friend"));
            if (ours) { Clear(order, false); order = null; DropParcel(); nextOrderAt = Time.time + Random.Range(4f, 8f); }
        }

        internal void Refused(ulong customer, uint serial)
        {
            if (order == null || order.to != To.Player || order.client != customer || order.serial != serial) return;
            order.doneSent = false;
            SidHUD.I?.Toast("Stand right beside " + order.who + " to hand the order over.", SidUI.Coral, 4);
        }

        // ------------------------------------------------------------ E at the shop or the customer
        internal void Use(SidInteractable it)
        {
            var o = order;
            if (o == null || SidJobs.Current != SidJob.Delivery) return;
            if (it.id == "delivery:pickup" && !o.carrying)
            {
                o.carrying = true;
                if (o.pickPoint) Destroy(o.pickPoint.gameObject);
                SidAudio.Play("pickup", 0.6f);
                var pl = SidPlayer.I; if (pl && pl.body) pl.body.Do(SidCharacter.Action.PickUp);
                HoldParcel();
                o.dropPoint = MakeDropPoint(o);
                SidHUD.I?.Toast("Picked up " + o.item + ". Now " + (o.to == To.House ? "take it to " + o.who + "." : "find " + o.who + ": they're on your minimap."), SidUI.Sage, 4);
                return;
            }
            if (it.id == "delivery:drop" && o.carrying) Deliver(o);
        }

        SidInteractable MakeDropPoint(Order o)
        {
            switch (o.to)
            {
                case To.House: return SidJobs.Point("delivery:drop", "Leave the parcel", o.who, null, o.dropAt + Vector3.up * 0.9f, 2.0f);
                case To.Person: return o.actor ? SidJobs.Point("delivery:drop", "Hand over the order", o.who, o.actor.transform, o.actor.transform.position + Vector3.up * 1.0f, 2.0f) : null;
                case To.Neighbour: return o.neighbour ? SidJobs.Point("delivery:drop", "Hand over the order", o.who, o.neighbour.transform, o.neighbour.transform.position + Vector3.up * 1.1f, 2.0f) : null;
                case To.Player:
                {
                    var p = SidNetPlayer.ById(o.client);
                    return p ? SidJobs.Point("delivery:drop", "Hand over the order", o.who, p.transform, p.transform.position + Vector3.up * 1.0f, 2.2f) : null;
                }
            }
            return null;
        }

        void Deliver(Order o)
        {
            var pl = SidPlayer.I; if (pl && pl.body) pl.body.Do(SidCharacter.Action.Interact);
            if (o.to == To.Player)
            {
                if (o.doneSent) return;
                o.doneSent = true; o.doneAt = Time.time;
                SidNetPlayer.JobDone(SidNetPlayer.JobKind.Delivery, o.client, o.serial);
                return;
            }
            SidAudio.Play("pickup", 0.6f);
            DropParcel();
            if (o.to == To.House) LeaveOnDoorstep(o.dropAt);
            else if (o.actor) { o.actor.Face(pl ? pl.transform.position : o.actor.transform.position); o.actor.Say("Oh, wonderful, thank you!"); o.actor.Gesture(SidCharacter.Action.PickUp); }
            else if (o.neighbour && SidGame.I) SidGame.I.Bark(o.neighbour, "For me? Thank you!");
            SidJobs.Award(SidJob.Delivery, o.task, "Delivered " + o.item + " to " + o.who);
            if (o.dropPoint) Destroy(o.dropPoint.gameObject);
            if (o.actor) { var a = o.actor; StartCoroutine(Later(2.5f, () => { if (a) a.Leave(a.transform.forward, 5f); })); }
            order = null; nextOrderAt = Time.time + Random.Range(4f, 8f);
        }

        static System.Collections.IEnumerator Later(float s, System.Action then) { yield return new WaitForSeconds(s); then(); }

        // ------------------------------------------------------------ the parcel
        static Material Cardboard()
        {
            if (cardboard) return cardboard;
            var sh = Shader.Find("Sidney/Toy"); if (!sh) sh = Shader.Find("Standard");
            cardboard = new Material(sh) { name = "Delivery parcel", color = new Color(0.78f, 0.6f, 0.4f) };
            return cardboard;
        }
        static GameObject Box(string name)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.name = name; box.transform.localScale = new Vector3(0.34f, 0.24f, 0.28f);
            box.GetComponent<MeshRenderer>().sharedMaterial = Cardboard();
            return box;
        }

        void HoldParcel()
        {
            DropParcel();
            var pl = SidPlayer.I; var an = pl && pl.body ? pl.body.animator : null;
            var hand = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.RightHand) : null;
            parcel = Box("Delivery parcel");
            if (hand) { parcel.transform.SetParent(hand, false); parcel.transform.localPosition = new Vector3(0, -0.08f, 0.12f); }
            else if (pl) { parcel.transform.SetParent(pl.transform, false); parcel.transform.localPosition = new Vector3(0.25f, 0.95f, 0.3f); }
        }

        void DropParcel() { if (parcel) Destroy(parcel); parcel = null; }

        static void LeaveOnDoorstep(Vector3 at)
        {
            var box = Box("Parcel on the doorstep");
            box.transform.position = at + Vector3.up * 0.12f;
            box.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            Destroy(box, 45f);
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            var g = SidGame.I;
            if (!g || !g.Started || SidJobs.Current != SidJob.Delivery) return;
            if (order == null)
            {
                SidJobs.I.Guide(null, null);
                if (Time.time > nextOrderAt) { NewNpcOrder(); nextOrderAt = Time.time + 3f; }
                return;
            }
            var o = order;
            if (o.carrying && !parcel) HoldParcel();                 // a new outfit took the old hand with it
            // the customer can go away: a townsperson's body, a neighbour heading home, a player leaving town
            if (o.to == To.Person && !o.actor) { order = null; DropParcel(); return; }
            if (o.to == To.Neighbour && (!o.neighbour || o.neighbour.atHome || o.neighbour.InsideStore))
            {
                // nobody about: their own front door will do
                o.to = To.House; o.dropAt = Ground(o.neighbour ? o.neighbour.homeDoor : o.pickupAt);
                o.who = (o.who ?? "their") + "'s house";
                if (o.dropPoint) Destroy(o.dropPoint.gameObject);
                if (o.carrying) o.dropPoint = MakeDropPoint(o);
                SidHUD.I?.Toast("Nobody's about: leave it at " + o.who + ".", SidUI.Sea, 4);
            }
            if (o.to == To.Player && !SidNetPlayer.ById(o.client)) { Clear(o, false); order = null; DropParcel(); return; }
            if (o.to == To.Player && o.carrying && !o.dropPoint) o.dropPoint = MakeDropPoint(o);
            if (o.doneSent && Time.time - o.doneAt > 6f) o.doneSent = false;
            var where = Target(o);
            SidJobs.I.Guide(where, o.carrying ? "Deliver to " + o.who : "Pick up at " + o.store.label, o.to == To.House || !o.carrying ? 12f : 20f);
            if (o.to == To.Person && o.actor && o.carrying)
            {
                var pl = SidPlayer.I;
                if (pl && SidJobs.FlatDistance(pl.transform.position, o.actor.transform.position) < 12f && !o.actor.Walking) o.actor.Face(pl.transform.position);
            }
        }

        static Vector3 Target(Order o)
        {
            if (!o.carrying) return o.pickupAt;
            switch (o.to)
            {
                case To.Person: return o.actor ? o.actor.transform.position : o.dropAt;
                case To.Neighbour: return o.neighbour ? o.neighbour.transform.position : o.dropAt;
                case To.Player: { var p = SidNetPlayer.ById(o.client); return p ? p.transform.position : o.dropAt; }
                default: return o.dropAt;
            }
        }

        internal SidQuests.Goal Goal()
        {
            string title = SidJobs.Heading(SidJob.Delivery);
            var o = order;
            if (o == null) return new SidQuests.Goal { title = title, text = "Waiting for the next order: it'll come in any moment." };
            if (!o.carrying) return new SidQuests.Goal { title = title, text = "Pick up " + o.item + " at " + o.store.label + "'s door (E).", where = o.pickupAt };
            switch (o.to)
            {
                case To.House: return new SidQuests.Goal { title = title, text = "Leave " + o.item + " on the doorstep of " + o.who + " (E at the door).", where = o.dropAt };
                case To.Player: return new SidQuests.Goal { title = title, text = "Hand " + o.item + " to " + o.who + " (a player): walk up to them and press E.", where = Target(o) };
                default: return new SidQuests.Goal { title = title, text = "Hand " + o.item + " to " + o.who + ": walk up to them and press E.", where = Target(o) };
            }
        }
    }
}
